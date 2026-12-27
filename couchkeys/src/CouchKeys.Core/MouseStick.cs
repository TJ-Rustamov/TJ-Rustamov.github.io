namespace CouchKeys.Core;

/// <summary>
/// Turns mouse movement into a stick position: the faster the mouse moves, the further the stick tilts.
/// The response curve and time-based smoothing come from the author's Hand Control project.
/// </summary>
public sealed class MouseStick
{
    public const int MinSpeed = 1, MaxSpeed = 10, DefaultSpeed = 5;

    // Games ignore small stick tilts (XInput suggests 0.27), so slow movement starts just past that.
    private const double GameDeadzone = 0.25;
    private const double Curve = 1.25;
    private const double SmoothingSeconds = 0.030;
    // Mouse counts per second for a full tilt at speed 1.
    private const double FullTilt = 7500;

    private double _dx, _dy, _x, _y;

    public (float X, float Y) Position { get; private set; }

    public void Move(int dx, int dy)
    {
        _dx += dx;
        _dy -= dy; // the mouse counts down as positive, sticks count up
    }

    public void Reset()
    {
        _dx = _dy = _x = _y = 0;
        Position = default;
    }

    public void Tick(double seconds, int speed)
    {
        if (seconds <= 0) return;
        var alpha = 1 - Math.Exp(-seconds / SmoothingSeconds);
        var scale = speed / (FullTilt * seconds);
        _x += (_dx * scale - _x) * alpha;
        _y += (_dy * scale - _y) * alpha;
        _dx = _dy = 0;

        var length = Math.Sqrt(_x * _x + _y * _y);
        if (length < 0.01)
        {
            Position = default;
            return;
        }
        var tilt = GameDeadzone + (1 - GameDeadzone) * Math.Pow(Math.Min(length, 1), Curve);
        Position = ((float)(_x / length * tilt), (float)(_y / length * tilt));
    }
}
