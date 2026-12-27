using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace CouchKeys.App.Windows;

/// <summary>
/// Turns off the Sticky, Toggle and Filter Keys shortcuts while the app runs, because tapping Shift
/// five times mid-game opens a dialog. The change is never written to the user profile.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class ShortcutPopups : IDisposable
{
    private const uint HotkeyActive = 4;
    // Get action (set is the next one) and struct length in 32-bit fields; field 0 is the size, field 1 the flags.
    private static readonly (uint Get, int Fields)[] Features = [(0x3A, 2), (0x34, 2), (0x32, 6)];

    private readonly List<(uint Set, uint[] Original)> _changed = [];

    public ShortcutPopups()
    {
        foreach (var (get, fields) in Features)
        {
            var value = new uint[fields];
            value[0] = (uint)fields * sizeof(uint);
            if (!SystemParametersInfo(get, value[0], value, 0) || (value[1] & HotkeyActive) == 0) continue;
            var original = (uint[])value.Clone();
            value[1] &= ~HotkeyActive;
            if (SystemParametersInfo(get + 1, value[0], value, 0)) _changed.Add((get + 1, original));
        }
    }

    public void Dispose()
    {
        foreach (var (set, original) in _changed) SystemParametersInfo(set, original[0], original, 0);
    }

    [DllImport("user32", EntryPoint = "SystemParametersInfoW")]
    private static extern bool SystemParametersInfo(uint action, uint size, [In, Out] uint[] value, uint flags);
}
