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

/// <summary>A snapshot of one player, safe to read on any thread.</summary>
public sealed record PlayerView(
    int Number, InputDevice Keyboard, bool Connected, string Profile, PadState State, InputDevice? Mouse);

/// <summary>
/// Owns the four player slots. Input arrives on one thread and UI commands on another, so all
/// state is behind one lock; <see cref="Changed"/> is always raised outside it.
/// </summary>
public sealed class Session : IDisposable
{
    public const int MaxPlayers = 4; // XInput exposes four controllers

    private sealed class Player(InputDevice keyboard, IVirtualPad pad, GameProfile profile, InputDevice? mouse)
    {
        public InputDevice Keyboard = keyboard;
        public readonly IVirtualPad Pad = pad;
        public readonly PadMapper Mapper = new(profile.Layout);
        public readonly MouseStick Stick = new();
        public GameProfile Profile = profile;
        public InputDevice? Mouse = mouse;
        public bool Connected = true;
        public bool Taken;
    }

    private readonly IPadFactory _pads;
    private readonly IProfileStore _store;
    private readonly object _lock = new();
    private readonly List<GameProfile> _profiles;
    private readonly Dictionary<string, KeyboardSettings> _keyboards;
    private string _current;
    private (string Profile, PadControl Control)? _capturing;
    private bool _typing, _keysHidden;
    private readonly Player?[] _players = new Player?[MaxPlayers];
    private InputDevice? _lastMouse;
    private bool _paused;
    private readonly HashSet<uint> _entered = []; // games the leader is past the title screen of
    private (string Keyboard, uint Game)? _waitingFor;
    private bool _leaderStarted;
    private string? _error;

    public Session(IPadFactory pads, IProfileStore store)
    {
        (_pads, _store) = (pads, store);
        var saved = store.Load();
        (_profiles, _keyboards, _current) = ([.. saved.Profiles], new(saved.Keyboards), saved.Current);
    }

    public event Action? Changed;

    public IReadOnlyList<GameProfile> Profiles { get { lock (_lock) return [.. _profiles]; } }

    /// <summary>The profile everyone uses unless they picked their own.</summary>
    public string CurrentProfile { get { lock (_lock) return _current; } }

    /// <summary>The control waiting for a new key, and the profile it is for.</summary>
    public (string Profile, PadControl Control)? Capturing { get { lock (_lock) return _capturing; } }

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
                    i + 1, p.Keyboard, p.Connected, p.Profile.Name, p.Mapper.State, p.Mouse)).ToArray();
        }
    }

    /// <param name="mayJoin">Whether a key press from an unknown keyboard claims a free slot.</param>
    /// <param name="taken">The keyboard was taken from Windows, so games can't see its keys.</param>
    public void Key(InputDevice keyboard, int key, bool down, bool mayJoin, bool taken = false)
    {
        bool changed;
        lock (_lock) changed = Guard(() => HandleKey(keyboard, key, down, mayJoin, taken));
        if (changed) Changed?.Invoke();
    }

    private bool HandleKey(InputDevice keyboard, int key, bool down, bool mayJoin, bool taken)
    {
        if (_typing) return false;
        var player = Find(keyboard.Id);
        // Any keyboard may choose the new key, but not one that is being typed on in another window.
        if (_capturing is not null && (player is not null || mayJoin))
        {
            if (down) Assign(key);
            return down;
        }
        if (player is null) return down && mayJoin && Join(keyboard);

        var woke = !player.Connected;
        player.Connected = true;
        player.Taken = taken;
        return Press(player, key, down) || woke;
    }

    private bool Press(Player player, int key, bool down)
    {
        player.Mapper.MenuKeys = player.Profile.MenuKeys && (player.Taken || _keysHidden);
        if (_paused || (down && MustWait(player)) || !player.Mapper.Key(key, down)) return false;
        player.Pad.Submit(player.Mapper.State);
        Follow(player);
        return true;
    }

    /// <summary>
    /// Games make the first controller that presses a button the main player. So in a game that just started, the others
    /// do nothing until the leader has started it (A or Start) and then moved in its menu.
    /// </summary>
    /// <param name="keyboard">The leader's, or null when no game is in front.</param>
    /// <param name="game">Tells one run of a game from another.</param>
    public void LetLeaderInFirst(string? keyboard, uint game)
    {
        lock (_lock)
        {
            (string, uint)? wanted = keyboard is null || _entered.Contains(game) ? null : (keyboard, game);
            if (wanted == _waitingFor) return;
            // A look at another window halfway through the title screen starts this over, which is harmless.
            (_waitingFor, _leaderStarted) = (wanted, false);
            foreach (var player in _players)
                if (player is not null && MustWait(player)) Guard(() => { Release(player); return true; });
        }
        Changed?.Invoke();
    }

    /// <summary>
    /// Whether the first keyboard's key goes to the game as a normal key: Esc and F1 to F12, unless the profile uses them.
    /// The rest stay hidden, because games have keys of their own for driving.
    /// </summary>
    public bool StaysNormal(string keyboardId, int key)
    {
        if (key is not (Keys.Esc or (>= Keys.F1 and <= Keys.F10) or Keys.F11 or Keys.F12)) return false;
        lock (_lock) return Find(keyboardId)?.Profile.Layout.TryGet(key, out _) != true;
    }

    private bool MustWait(Player player) => _waitingFor is { } wait && wait.Keyboard != player.Keyboard.Id;

    private void Follow(Player player)
    {
        if (_waitingFor is not { } wait || wait.Keyboard != player.Keyboard.Id) return;
        var state = player.Mapper.State;
        if (state.Has(PadControl.A) || state.Has(PadControl.Start)) _leaderStarted = true;
        else if (_leaderStarted && (state.Has(PadControl.DpadUp) || state.Has(PadControl.DpadDown) || state.Has(PadControl.DpadLeft)
            || state.Has(PadControl.DpadRight) || state.LeftX != 0 || state.LeftY != 0))
        {
            _entered.Add(wait.Game);
            _waitingFor = null;
        }
    }

    private bool Join(InputDevice keyboard)
    {
        var slot = Array.IndexOf(_players, null);
        if (slot < 0) return false;
        var settings = SettingsOf(keyboard.Id);
        var mouse = settings.Mouse is { } known && OwnerOf(known.Id) is null ? known : null;
        _players[slot] = new Player(keyboard, _pads.Connect(), Profile(settings.Profile ?? _current), mouse);
        _error = null;
        return true;
    }

    public void MouseButton(InputDevice mouse, int button, bool down)
    {
        bool changed;
        lock (_lock)
        {
            if (down) _lastMouse = mouse;
            if (_typing) return;
            changed = Guard(() =>
            {
                if (_capturing is null) return OwnerOf(mouse.Id) is { } player && Press(player, button, down);
                // A left click may be aimed at this app's own buttons, so the editor assigns that one itself.
                if (!down || button == Keys.MouseLeft || OwnerOf(mouse.Id) is null) return false;
                Assign(button);
                return true;
            });
        }
        if (changed) Changed?.Invoke();
    }

    public void MouseMove(InputDevice mouse, int dx, int dy)
    {
        lock (_lock)
            if (!_paused && OwnerOf(mouse.Id) is { } player && !MustWait(player)) player.Stick.Move(dx, dy);
    }

    /// <summary>Advances mouse sticks and held keys. Call it about 60 times a second or more.</summary>
    public void Tick(double seconds)
    {
        var changed = false;
        lock (_lock)
            foreach (var player in _players)
            {
                if (player is null || _paused) continue;
                changed |= Guard(() =>
                {
                    var moved = player.Mapper.Tick(seconds);
                    if (player.Mouse is not null)
                    {
                        player.Stick.Tick(seconds, player.Profile.MouseSpeed);
                        moved |= player.Mapper.Mouse(player.Stick.Position);
                    }
                    if (!moved) return false;
                    player.Pad.Submit(player.Mapper.State);
                    Follow(player);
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

    /// <summary>Switches every player, and everyone who joins later, to a profile.</summary>
    public void UseForEveryone(string name) => Change(() =>
    {
        _current = Profile(name).Name;
        foreach (var (id, settings) in _keyboards.ToArray()) _keyboards[id] = settings with { Profile = null };
        foreach (var player in _players) if (player is not null) Use(player, Profile(_current));
        Save();
    });

    /// <summary>Gives one player their own choice of profile, until <see cref="UseForEveryone"/>.</summary>
    public void UseFor(int number, string name) => Change(() =>
    {
        if (_players[number - 1] is not { } player) return;
        var profile = Profile(name);
        var id = player.Keyboard.Id;
        _keyboards[id] = SettingsOf(id) with { Profile = profile.Name == _current ? null : profile.Name };
        Use(player, profile);
        Save();
    });

    /// <summary>Adds a copy of a profile.</summary>
    /// <returns>Its name.</returns>
    public string AddProfile(string copyFrom)
    {
        var name = "";
        Change(() =>
        {
            name = Names.Unique("New profile", _profiles.Select(p => p.Name));
            _profiles.Add(Profile(copyFrom) with { Name = name });
            Save();
        });
        return name;
    }

    /// <summary>Gives one player their own copy of the profile they use, so changing it leaves the others alone.</summary>
    /// <returns>The copy's name.</returns>
    public string SplitProfile(int number)
    {
        var name = "";
        Change(() =>
        {
            if (_players[number - 1] is not { } player) return;
            var ending = $" - player {number}";
            var start = player.Profile.Name;
            // Room for the ending, and for a number after it.
            start = start[..Math.Min(start.Length, GameProfile.MaxNameLength - ending.Length - 3)].TrimEnd();
            name = Names.Unique(start + ending, _profiles.Select(p => p.Name));
            var copy = player.Profile with { Name = name };
            _profiles.Add(copy);
            _keyboards[player.Keyboard.Id] = SettingsOf(player.Keyboard.Id) with { Profile = name };
            Use(player, copy);
            Save();
        });
        return name;
    }

    /// <returns>Why the name can't be used, or null when it was changed.</returns>
    public string? RenameProfile(string name, string newName)
    {
        newName = newName.Trim();
        if (newName == "") return "A profile needs a name.";
        if (newName.Length > GameProfile.MaxNameLength) return $"Use at most {GameProfile.MaxNameLength} characters.";
        string? problem = null;
        Change(() =>
        {
            if (_profiles.Any(p => p.Name != name && string.Equals(p.Name, newName, StringComparison.OrdinalIgnoreCase)))
            {
                problem = $"There is already a profile called {newName}.";
                return;
            }
            var profile = Profile(name);
            if (profile.Name != name) return;
            foreach (var (id, settings) in _keyboards.ToArray())
                if (settings.Profile == name) _keyboards[id] = settings with { Profile = newName };
            if (_current == name) _current = newName;
            if (_capturing is { } capture && capture.Profile == name) _capturing = (newName, capture.Control);
            Replace(profile, profile with { Name = newName });
        });
        return problem;
    }

    /// <summary>Deletes a profile. Its players move to the current one. The last profile stays.</summary>
    public void DeleteProfile(string name) => Change(() =>
    {
        if (_profiles.Count < 2 || _profiles.RemoveAll(p => p.Name == name) == 0) return;
        _capturing = null;
        if (_current == name) _current = _profiles[0].Name;
        foreach (var (id, settings) in _keyboards.ToArray())
            if (settings.Profile == name) _keyboards[id] = settings with { Profile = null };
        foreach (var player in _players) if (player?.Profile.Name == name) Use(player, Profile(_current));
        Save();
    });

    public void SetMenuKeys(string name, bool on) => Change(() =>
    {
        var profile = Profile(name);
        Replace(profile, profile with { MenuKeys = on });
    });

    /// <summary>Tells the session that no keyboard's normal keys reach the game for now.</summary>
    public void SetKeysHidden(bool hidden) => Change(() =>
    {
        _keysHidden = hidden;
        foreach (var player in _players) if (player is not null) Release(player);
    });

    public void SetMouseSpeed(string name, int speed) => Change(() =>
    {
        var profile = Profile(name);
        Replace(profile, profile with { MouseSpeed = Math.Clamp(speed, MouseStick.MinSpeed, MouseStick.MaxSpeed) });
    });

    /// <summary>The next key pressed on any keyboard is assigned to a control. Null cancels.</summary>
    public void Capture(string profile, PadControl? control) => Change(() =>
    {
        _capturing = control is { } wanted ? (profile, wanted) : null;
        foreach (var player in _players) if (player is not null) Release(player);
    });

    /// <summary>Finishes a capture with a key chosen in the editor.</summary>
    public void AssignCaptured(int key) => Change(() => Assign(key));

    /// <summary>While someone types a name, keys are only text: they move nothing and nobody joins.</summary>
    public void SetTyping(bool typing) => Change(() =>
    {
        _typing = typing;
        foreach (var player in _players) if (player is not null) Release(player);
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

    /// <summary>The named profile, or the first one if it no longer exists.</summary>
    private GameProfile Profile(string name) => _profiles.Find(p => p.Name == name) ?? _profiles[0];

    private KeyboardSettings SettingsOf(string id) => _keyboards.GetValueOrDefault(id) ?? new KeyboardSettings();

    private void Assign(int key)
    {
        if (_capturing is not { } capture) return;
        _capturing = null;
        var profile = Profile(capture.Profile);
        Replace(profile, profile with { Layout = profile.Layout.Rebind(capture.Control, key) });
    }

    private void Replace(GameProfile old, GameProfile updated)
    {
        _profiles[_profiles.IndexOf(old)] = updated;
        foreach (var player in _players) if (player?.Profile == old) Use(player, updated);
        Save();
    }

    private static void Use(Player player, GameProfile profile)
    {
        player.Profile = profile;
        player.Stick.Reset();
        player.Mapper.UseLayout(profile.Layout);
        player.Pad.Submit(player.Mapper.State);
    }

    private void SetMouse(Player player, InputDevice? mouse)
    {
        Release(player);
        player.Mouse = mouse;
        _keyboards[player.Keyboard.Id] = SettingsOf(player.Keyboard.Id) with { Mouse = mouse };
        Save();
    }

    private void Save() => _store.Save(new SavedData(_current, [.. _profiles], new Dictionary<string, KeyboardSettings>(_keyboards)));

    private static void Release(Player player)
    {
        player.Stick.Reset();
        if (player.Mapper.Clear()) player.Pad.Submit(player.Mapper.State);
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
