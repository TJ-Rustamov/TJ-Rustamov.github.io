namespace CouchKeys.Core;

/// <summary>Turns one keyboard's key presses into a pad state.</summary>
public sealed class PadMapper(Layout layout)
{
    // Press order matters: when opposite directions are held, the newest one wins.
    private readonly List<int> _held = [];
    // How long Enter, Esc and Backspace have been down, for telling a tap from a hold.
    private readonly Dictionary<int, double> _heldFor = [];
    // Arrow keys that are being used to drive, so they stay off the D-pad until they are pressed again.
    private readonly HashSet<int> _driving = [];
    private (float X, float Y) _mouse;

    public Layout Layout { get; private set; } = layout;
    public PadState State { get; private set; }

    /// <summary>How long a menu key is held before it becomes the button the layout gives it.</summary>
    public const double HoldSeconds = 0.6;

    /// <summary>Whether the arrow keys, Enter, Esc and Backspace work in menus. See <see cref="GameProfile"/>.</summary>
    public bool MenuKeys { get; set; }

    /// <returns>True when the pad state changed.</returns>
    public bool Key(int key, bool down)
    {
        if (down)
        {
            if (_held.Contains(key)) return false; // auto-repeat
            _held.Add(key);
            _heldFor[key] = 0;
            // Menus are used one key at a time. With another key down this is driving, where an extra D-pad direction
            // would do harm: accelerating with the up arrow would cancel D-pad down.
            if (_held.Any(k => Arrow(k) is null)) _driving.UnionWith(_held);
        }
        else
        {
            if (!_held.Remove(key)) return false;
            _driving.Remove(key);
        }
        return Update();
    }

    /// <summary>Lets time pass, for keys that do something else when held.</summary>
    public bool Tick(double seconds)
    {
        if (!MenuKeys || _held.Count == 0) return false;
        foreach (var key in _held) _heldFor[key] += seconds;
        return Update();
    }

    /// <summary>The mouse's stick position. Right stick keys win over it while held.</summary>
    public bool Mouse((float X, float Y) position)
    {
        _mouse = position;
        return Update();
    }

    public bool Clear()
    {
        _held.Clear();
        _driving.Clear();
        _mouse = default;
        return Update();
    }

    public void UseLayout(Layout layout)
    {
        Layout = layout;
        Clear();
    }

    private bool Update()
    {
        uint pressed = 0;
        int lx = 0, ly = 0, rx = 0, ry = 0;
        foreach (var key in _held)
        {
            if (MenuKeys && !_driving.Contains(key) && Arrow(key) is { } arrow) pressed |= 1u << (int)arrow;
            var bound = Layout.TryGet(key, out var control);
            // Enter and Back keys the player gave to another button, such as an accelerator, are left alone.
            if (MenuKeys && MenuButton(key) is { } button && (!bound
                || (control is PadControl.Start or PadControl.Back && _heldFor[key] < HoldSeconds)))
                (bound, control) = (true, button);
            if (!bound) continue;
            pressed |= 1u << (int)control;
            switch (control)
            {
                case PadControl.LeftLeft: lx = -1; break;
                case PadControl.LeftRight: lx = 1; break;
                case PadControl.LeftUp: ly = 1; break;
                case PadControl.LeftDown: ly = -1; break;
                case PadControl.RightLeft: rx = -1; break;
                case PadControl.RightRight: rx = 1; break;
                case PadControl.RightUp: ry = 1; break;
                case PadControl.RightDown: ry = -1; break;
            }
        }
        var l = Diagonal(lx, ly);
        var r = Diagonal(rx, ry);
        var next = new PadState(pressed, lx * l, ly * l, rx * r, ry * r);
        if (rx == 0 && ry == 0) next = next with { RightX = _mouse.X, RightY = _mouse.Y };
        if (next == State) return false;
        State = next;
        return true;
    }

    private static PadControl? Arrow(int key) => key switch
    {
        Keys.Up => PadControl.DpadUp, Keys.Down => PadControl.DpadDown,
        Keys.Left => PadControl.DpadLeft, Keys.Right => PadControl.DpadRight,
        _ => null,
    };

    private static PadControl? MenuButton(int key) => key switch
    {
        Keys.Enter or Keys.NumEnter => PadControl.A,
        Keys.Esc or Keys.Backspace => PadControl.B,
        _ => null,
    };

    // A real stick moves in a circle, so a diagonal is about 0.71 on each axis.
    private static float Diagonal(int x, int y) => x != 0 && y != 0 ? 0.70710678f : 1f;
}
