using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using CouchKeys.Core;

namespace CouchKeys.App;

/// <summary>A live drawing of a controller: whatever the game sees pressed lights up.</summary>
internal sealed class PadPicture(IBrush accent) : Control
{
    private static readonly Size Design = new(300, 190);
    private static readonly Geometry Body = Geometry.Parse(
        "M 82,30 C 105,24 125,34 150,34 C 175,34 195,24 218,30 C 252,36 270,82 280,130 " +
        "C 288,172 262,186 240,166 C 222,148 212,138 192,138 L 108,138 C 88,138 78,148 60,166 " +
        "C 38,186 12,172 20,130 C 30,82 48,36 82,30 Z");

    private PadState _state;

    public PadState State
    {
        get => _state;
        set
        {
            if (_state == value) return;
            _state = value;
            InvalidateVisual();
        }
    }

    protected override Size MeasureOverride(Size available)
    {
        var scale = Math.Min(available.Width / Design.Width, available.Height / Design.Height);
        return double.IsFinite(scale) ? Design * scale : Design;
    }

    public override void Render(DrawingContext context)
    {
        var scale = Math.Min(Bounds.Width / Design.Width, Bounds.Height / Design.Height);
        using var _ = context.PushTransform(Matrix.CreateScale(scale, scale));

        Bar(PadControl.LT, 66, 2, 36, 14);
        Bar(PadControl.RT, 198, 2, 36, 14);
        Bar(PadControl.LB, 58, 19, 56, 12);
        Bar(PadControl.RB, 186, 19, 56, 12);
        context.DrawGeometry(Look.Raised, null, Body);

        Stick(PadControl.LeftClick, 84, 74, State.LeftX, State.LeftY);
        Stick(PadControl.RightClick, 182, 108, State.RightX, State.RightY);

        context.DrawRectangle(Look.Room, null, new Rect(109, 87, 14, 42), 3, 3);
        context.DrawRectangle(Look.Room, null, new Rect(95, 101, 42, 14), 3, 3);
        Lit(PadControl.DpadUp, 109, 87);
        Lit(PadControl.DpadDown, 109, 115);
        Lit(PadControl.DpadLeft, 95, 101);
        Lit(PadControl.DpadRight, 123, 101);

        Dot(PadControl.Y, 218, 54, 10, "Y");
        Dot(PadControl.A, 218, 94, 10, "A");
        Dot(PadControl.X, 198, 74, 10, "X");
        Dot(PadControl.B, 238, 74, 10, "B");
        Dot(PadControl.Back, 129, 74, 6);
        Dot(PadControl.Guide, 150, 54, 10);
        Dot(PadControl.Start, 171, 74, 6);

        void Bar(PadControl control, double x, double y, double w, double h) =>
            context.DrawRectangle(State.Has(control) ? accent : Look.Raised, null, new Rect(x, y, w, h), 5, 5);

        void Lit(PadControl control, double x, double y)
        {
            if (State.Has(control)) context.DrawRectangle(accent, null, new Rect(x, y, 14, 14), 3, 3);
        }

        void Dot(PadControl control, double x, double y, double r, string? text = null)
        {
            var on = State.Has(control);
            context.DrawEllipse(on ? accent : Look.Room, null, new Point(x, y), r, r);
            if (text is null) return;
            var label = new FormattedText(text, System.Globalization.CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                new Typeface("Inter", weight: FontWeight.Bold), 11, on ? Look.Room : Look.Muted);
            context.DrawText(label, new Point(x - label.Width / 2, y - label.Height / 2));
        }

        void Stick(PadControl click, double x, double y, float dx, float dy)
        {
            context.DrawEllipse(Look.Room, null, new Point(x, y), 20, 20);
            var moved = dx != 0 || dy != 0 || State.Has(click);
            context.DrawEllipse(moved ? accent : Look.Hover, null, new Point(x + dx * 9, y - dy * 9), 12, 12);
        }
    }
}
