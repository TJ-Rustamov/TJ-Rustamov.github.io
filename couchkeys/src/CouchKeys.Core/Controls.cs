namespace CouchKeys.Core;

/// <summary>Everything on an Xbox 360 pad that a key can drive.</summary>
public enum PadControl
{
    LeftUp, LeftDown, LeftLeft, LeftRight, LeftClick,
    RightUp, RightDown, RightLeft, RightRight, RightClick,
    DpadUp, DpadDown, DpadLeft, DpadRight,
    A, B, X, Y,
    LB, RB, LT, RT,
    Back, Start, Guide,
}

/// <summary>A complete pad report. Sticks use -1..1 with up and right positive.</summary>
public readonly record struct PadState(
    uint Pressed, float LeftX, float LeftY, float RightX, float RightY)
{
    public bool Has(PadControl control) => (Pressed & (1u << (int)control)) != 0;
}
