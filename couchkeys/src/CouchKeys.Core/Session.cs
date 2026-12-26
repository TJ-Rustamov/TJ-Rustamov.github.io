namespace CouchKeys.Core;

/// <param name="Id">Stable across reconnects and restarts.</param>
public sealed record InputDevice(string Id, string Name);

public interface IVirtualPad : IDisposable
{
    void Submit(PadState state);
}

public interface IPadFactory
{
    /// <summary>Plugs in a new virtual controller.</summary>
    IVirtualPad Connect();
}

/// <summary>What is remembered for a keyboard, including the mouse that goes with it.</summary>
public sealed record Profile(Layout Layout, InputDevice? Mouse = null, int MouseSpeed = MouseStick.DefaultSpeed);

public interface IProfileStore
{
    Profile? Load(string keyboardId);
    void Save(string keyboardId, Profile profile);
}

/// <summary>A snapshot of one player, safe to read on any thread.</summary>
public sealed record PlayerView(
    int Number, InputDevice Keyboard, bool Connected, Layout Layout, PadState State, PadControl? Capturing,
    InputDevice? Mouse, int MouseSpeed);

/// <summary>
/// Owns the four player slots. Input arrives on one thread and UI commands on another, so all
/// state is behind one lock; <see cref="Changed"/> is always raised outside it.
/// </summary>
public sealed class Session(IPadFactory pads, IProfileStore store) : IDisposable
{
    public const int MaxPlayers = 4; // XInput exposes four controllers

    private sealed class Player(InputDevice keyboard, IVirtualPad pad, Profile profile)
    {
        public InputDevice Keyboard = keyboard;
        public readonly IVirtualPad Pad = pad;
        public readonly PadMapper Mapper = new(profile.Layout);
        public readonly MouseStick Stick = new();
        public InputDevice? Mouse = profile.Mouse;
        public int MouseSpeed = profile.MouseSpeed;
        public bool Connected = true;
        public PadControl? Capturing;
    }

    private readonly object _lock = new();
    private readonly Player?[] _players = new Player?[MaxPlayers];
    private InputDevice? _lastMouse;
    private bool _paused;
    private string? _error;

    public event Action? Changed;

    public bool Paused { get { lock (_lock) return _paused; } }

    /// <summary>The last pad or storage failure, or null.</summary>
    public string? Error { get { lock (_lock) return _error; } }

    public bool Playing { get { lock (_lock) return !_paused && _players.Any(p => p is not null); } }

    public IReadOnlyList<PlayerView?> Players
    {
        get
        {
            lock (_lock)
                return _players.Select((p, i) => p is null ? null : new PlayerView(
                    i + 1, p.Keyboard, p.Connected, p.Mapper.Layout, p.Mapper.State, p.Capturing, p.Mouse, p.MouseSpeed)).ToArray();
        }
    }

    /// <param name="mayJoin">Whether a key press from an unknown keyboard claims a free slot.</param>
    public void Key(InputDevice keyboard, int key, bool down, bool mayJoin)
    {
        bool changed;
        lock (_lock) changed = Guard(() => HandleKey(keyboard, key, down, mayJoin));
        if (changed) Changed?.Invoke();
    }

    private bool HandleKey(InputDevice keyboard, int key, bool down, bool mayJoin)
    {
        var player = Find(keyboard.Id);
        if (player is null) return down && mayJoin && Join(keyboard);

        var woke = !player.Connected;
        player.Connected = true;
        return Press(player, key, down) || woke;
    }

    private bool Press(Player player, int key, bool down)
    {
        if (player.Capturing is { } control)
        {
            // A left click may be aimed at this app's own buttons, so the editor assigns that one itself.
            if (!down || key == Keys.MouseLeft) return false;
            Assign(player, control, key);
            return true;
        }
        if (_paused || !player.Mapper.Key(key, down)) return false;
        player.Pad.Submit(player.Mapper.State);
        return true;
    }

    private bool Join(InputDevice keyboard)
    {
        var slot = Array.IndexOf(_players, null);
        if (slot < 0) return false;
        var profile = store.Load(keyboard.Id) ?? new Profile(Layout.Standard);
        if (profile.Mouse is { } mouse && OwnerOf(mouse.Id) is not null) profile = profile with { Mouse = null };
        _players[slot] = new Player(keyboard, pads.Connect(), profile);
        _error = null;
        return true;
    }

    public void MouseButton(InputDevice mouse, int button, bool down)
    {
        bool changed;
        lock (_lock)
        {
            if (down) _lastMouse = mouse;
            changed = Guard(() => OwnerOf(mouse.Id) is { } player && Press(player, button, down));
        }
        if (changed) Changed?.Invoke();
    }

    public void MouseMove(InputDevice mouse, int dx, int dy)
    {
        lock (_lock)
            if (!_paused) OwnerOf(mouse.Id)?.Stick.Move(dx, dy);
    }

    /// <summary>Advances mouse sticks. Call it about 60 times a second or more.</summary>
    public void Tick(double seconds)
    {
        var changed = false;
        lock (_lock)
            foreach (var player in _players)
            {
                if (player?.Mouse is null || _paused) continue;
                changed |= Guard(() =>
                {
                    player.Stick.Tick(seconds, player.MouseSpeed);
                    if (!player.Mapper.Mouse(player.Stick.Position)) return false;
                    player.Pad.Submit(player.Mapper.State);
                    return true;
                });
            }
        if (changed) Changed?.Invoke();
    }

    /// <summary>
    /// Gives this player the mouse that was clicked last. Called from a button, that is the mouse that clicked it.
    /// </summary>
    public void AddClickedMouse(int number) => Change(() =>
    {
        if (_players[number - 1] is not { } player || _lastMouse is not { } mouse) return;
        if (OwnerOf(mouse.Id) is { } previous) SetMouse(previous, null);
        SetMouse(player, mouse);
    });

    public void RemoveMouse(int number) => Change(() =>
    {
        if (_players[number - 1] is { } player) SetMouse(player, null);
    });

    public void SetMouseSpeed(int number, int speed) => Change(() =>
    {
        if (_players[number - 1] is not { } player) return;
        player.MouseSpeed = Math.Clamp(speed, MouseStick.MinSpeed, MouseStick.MaxSpeed);
        Save(player);
    });

    public void MouseLost(string id) => Change(() =>
    {
        if (OwnerOf(id) is { } player) Release(player);
    });

    /// <summary>The keyboard slept or was switched off. Its pad stays plugged in so the game keeps the player.</summary>
    public void KeyboardLost(string id) => Change(() =>
    {
        if (Find(id) is not { } player) return;
        player.Connected = false;
        Release(player);
    });

    public void KeyboardFound(string id) => Change(() =>
    {
        if (Find(id) is { } player) player.Connected = true;
    });

    public void Remove(int number) => Change(() =>
    {
        if (_players[number - 1] is not { } player) return;
        _players[number - 1] = null;
        player.Pad.Dispose();
    });

    public void SetPaused(bool paused) => Change(() =>
    {
        _paused = paused;
        foreach (var player in _players) if (player is not null) Release(player);
    });

    public void UseLayout(int number, Layout layout) => Change(() =>
    {
        if (_players[number - 1] is { } player) SetLayout(player, layout);
    });

    /// <summary>The next key on this player's keyboard is assigned to <paramref name="control"/>. Null cancels.</summary>
    public void Capture(int number, PadControl? control) => Change(() =>
    {
        if (_players[number - 1] is not { } player) return;
        player.Capturing = control;
        Release(player);
    });

    /// <summary>Finishes a capture with a key chosen in the editor.</summary>
    public void Assign(int number, int key) => Change(() =>
    {
        if (_players[number - 1] is { Capturing: { } control } player) Assign(player, control, key);
    });

    public void Dispose()
    {
        lock (_lock)
        {
            for (var i = 0; i < _players.Length; i++)
            {
                var player = _players[i];
                _players[i] = null;
                Guard(() => { player?.Pad.Dispose(); return true; });
            }
        }
    }

    private Player? Find(string id) => _players.FirstOrDefault(p => p?.Keyboard.Id == id);

    private Player? OwnerOf(string mouseId) => _players.FirstOrDefault(p => p?.Mouse?.Id == mouseId);

    private void Assign(Player player, PadControl control, int key)
    {
        player.Capturing = null;
        SetLayout(player, player.Mapper.Layout.Rebind(control, key));
    }

    private void SetMouse(Player player, InputDevice? mouse)
    {
        Release(player);
        player.Mouse = mouse;
        Save(player);
    }

    private void Save(Player player) =>
        store.Save(player.Keyboard.Id, new Profile(player.Mapper.Layout, player.Mouse, player.MouseSpeed));

    private static void Release(Player player)
    {
        player.Stick.Reset();
        if (player.Mapper.Clear()) player.Pad.Submit(player.Mapper.State);
    }

    private void SetLayout(Player player, Layout layout)
    {
        player.Mapper.UseLayout(layout);
        player.Pad.Submit(player.Mapper.State);
        Save(player);
    }

    private void Change(Action action)
    {
        lock (_lock) Guard(() => { action(); return true; });
        Changed?.Invoke();
    }

    // Input is called from a native callback, where an escaping exception would kill the app mid-game.
    private bool Guard(Func<bool> action)
    {
        try { return action(); }
        catch (Exception e)
        {
            _error = e.Message;
            return true;
        }
    }
}
