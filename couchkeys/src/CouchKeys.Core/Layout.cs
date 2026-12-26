namespace CouchKeys.Core;

/// <summary>An immutable set of key-to-control assignments. A key drives one control; a control may have several keys.</summary>
public sealed class Layout
{
    public const string CustomName = "Custom";

    private readonly Dictionary<int, PadControl> _bindings;

    public Layout(string name, IEnumerable<KeyValuePair<int, PadControl>> bindings)
    {
        Name = name;
        _bindings = new Dictionary<int, PadControl>(bindings);
    }

    public string Name { get; }
    public IReadOnlyDictionary<int, PadControl> Bindings => _bindings;

    public bool TryGet(int key, out PadControl control) => _bindings.TryGetValue(key, out control);

    public IEnumerable<int> KeysFor(PadControl control) =>
        _bindings.Where(b => b.Value == control).Select(b => b.Key);

    /// <summary>
    /// Makes <paramref name="key"/> the only key for <paramref name="control"/>, taking it from any other control.
    /// Keyboard and mouse are separate: a new key leaves the control's mouse button alone, and the reverse.
    /// </summary>
    public Layout Rebind(PadControl control, int key)
    {
        var next = _bindings.Where(b => b.Key != key && (b.Value != control || Keys.IsMouse(b.Key) != Keys.IsMouse(key)))
            .Append(new KeyValuePair<int, PadControl>(key, control));
        return new Layout(CustomName, next);
    }

    public static Layout Standard { get; } = new("Standard", new Dictionary<int, PadControl>
    {
        [Keys.W] = PadControl.LeftUp, [Keys.S] = PadControl.LeftDown,
        [Keys.A] = PadControl.LeftLeft, [Keys.D] = PadControl.LeftRight,
        // I J K L sit in the same diamond as Y X A B.
        [Keys.Space] = PadControl.A, [Keys.K] = PadControl.A,
        [Keys.L] = PadControl.B, [Keys.J] = PadControl.X, [Keys.I] = PadControl.Y,
        [Keys.U] = PadControl.LB, [Keys.O] = PadControl.RB, [Keys.Q] = PadControl.LT, [Keys.E] = PadControl.RT,
        [Keys.Up] = PadControl.RightUp, [Keys.Down] = PadControl.RightDown,
        [Keys.Left] = PadControl.RightLeft, [Keys.Right] = PadControl.RightRight,
        [Keys.T] = PadControl.DpadUp, [Keys.G] = PadControl.DpadDown,
        [Keys.F] = PadControl.DpadLeft, [Keys.H] = PadControl.DpadRight,
        [Keys.LeftShift] = PadControl.LeftClick, [Keys.V] = PadControl.RightClick,
        [Keys.Enter] = PadControl.Start, [Keys.Backspace] = PadControl.Back, [Keys.Home] = PadControl.Guide,
        [Keys.MouseLeft] = PadControl.RT, [Keys.MouseRight] = PadControl.LT, [Keys.MouseMiddle] = PadControl.RightClick,
        [Keys.MouseBack] = PadControl.LB, [Keys.MouseForward] = PadControl.RB,
    });

    public static Layout Arrows { get; } = new("Arrow keys", new Dictionary<int, PadControl>
    {
        [Keys.Up] = PadControl.LeftUp, [Keys.Down] = PadControl.LeftDown,
        [Keys.Left] = PadControl.LeftLeft, [Keys.Right] = PadControl.LeftRight,
        [Keys.Space] = PadControl.A, [Keys.Z] = PadControl.A, [Keys.X] = PadControl.B,
        [Keys.A] = PadControl.X, [Keys.S] = PadControl.Y,
        [Keys.Q] = PadControl.LB, [Keys.W] = PadControl.RB, [Keys.D] = PadControl.LT, [Keys.C] = PadControl.RT,
        [Keys.I] = PadControl.RightUp, [Keys.K] = PadControl.RightDown,
        [Keys.J] = PadControl.RightLeft, [Keys.L] = PadControl.RightRight,
        [Keys.T] = PadControl.DpadUp, [Keys.G] = PadControl.DpadDown,
        [Keys.F] = PadControl.DpadLeft, [Keys.H] = PadControl.DpadRight,
        [Keys.LeftShift] = PadControl.LeftClick, [Keys.V] = PadControl.RightClick,
        [Keys.Enter] = PadControl.Start, [Keys.Backspace] = PadControl.Back, [Keys.Home] = PadControl.Guide,
        [Keys.MouseLeft] = PadControl.RT, [Keys.MouseRight] = PadControl.LT, [Keys.MouseMiddle] = PadControl.RightClick,
        [Keys.MouseBack] = PadControl.LB, [Keys.MouseForward] = PadControl.RB,
    });

    /// <summary>Standard, with W and S as throttle and brake.</summary>
    public static Layout Racing { get; } = new("Racing", Standard.Bindings
        .Where(b => b.Key is not (Keys.W or Keys.S or Keys.Q or Keys.E))
        .Concat(new Dictionary<int, PadControl>
        {
            [Keys.W] = PadControl.RT, [Keys.S] = PadControl.LT,
            [Keys.Q] = PadControl.LeftDown, [Keys.E] = PadControl.LeftUp,
        }));

    /// <summary>
    /// For a player whose normal key presses also reach the game. It avoids the keys that games usually
    /// give the keyboard player, so those presses do nothing there: I J K L steers, the left hand has the rest.
    /// </summary>
    public static Layout SecondPlayer { get; } = new("Second player", new Dictionary<int, PadControl>
    {
        [Keys.I] = PadControl.LeftUp, [Keys.K] = PadControl.LeftDown,
        [Keys.J] = PadControl.LeftLeft, [Keys.L] = PadControl.LeftRight,
        [Keys.T] = PadControl.RT, [Keys.G] = PadControl.LT,
        [Keys.F] = PadControl.A, [Keys.R] = PadControl.B, [Keys.V] = PadControl.X, [Keys.B] = PadControl.Y,
        [Keys.Digit5] = PadControl.LB, [Keys.Digit6] = PadControl.RB,
        [Keys.P] = PadControl.RightUp, [Keys.Semicolon] = PadControl.RightDown,
        [Keys.O] = PadControl.RightLeft, [Keys.LeftBracket] = PadControl.RightRight,
        [Keys.Digit7] = PadControl.DpadUp, [Keys.Digit8] = PadControl.DpadDown,
        [Keys.Digit9] = PadControl.DpadLeft, [Keys.Digit0] = PadControl.DpadRight,
        [Keys.N] = PadControl.LeftClick, [Keys.M] = PadControl.RightClick,
        [Keys.Y] = PadControl.Start, [Keys.H] = PadControl.Back, [Keys.EqualsSign] = PadControl.Guide,
        [Keys.MouseLeft] = PadControl.RT, [Keys.MouseRight] = PadControl.LT, [Keys.MouseMiddle] = PadControl.RightClick,
        [Keys.MouseBack] = PadControl.LB, [Keys.MouseForward] = PadControl.RB,
    });

    public static IReadOnlyList<Layout> Presets { get; } = [Standard, Arrows, Racing, SecondPlayer];
}
