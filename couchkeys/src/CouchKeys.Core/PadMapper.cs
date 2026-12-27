namespace CouchKeys.Core;

/// <summary>Turns one keyboard's key presses into a pad state.</summary>
public sealed class PadMapper(Layout layout)
{
    // Press order matters: when opposite directions are held, the newest one wins.
    private readonly List<int> _held = [];
    private (float X, float Y) _mouse;

    public Layout Layout { get; private set; } = layout;
    public PadState State { get; private set; }

    /// <summary>Whether the arrow keys press the D-pad too, on top of what the layout gives them.</summary>
    public bool MenuArrows { get; set; }

    /// <returns>True when the pad state changed.</returns>
    public bool Key(int key, bool down)
    {
        if (down)
        {
            if (_held.Contains(key)) return false; // auto-repeat
            _held.Add(key);
        }
        else if (!_held.Remove(key)) return false;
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
            if (MenuArrows && Arrow(key) is { } arrow) pressed |= 1u << (int)arrow;
            if (!Layout.TryGet(key, out var control)) continue;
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

    // A real stick moves in a circle, so a diagonal is about 0.71 on each axis.
    private static float Diagonal(int x, int y) => x != 0 && y != 0 ? 0.70710678f : 1f;
}
