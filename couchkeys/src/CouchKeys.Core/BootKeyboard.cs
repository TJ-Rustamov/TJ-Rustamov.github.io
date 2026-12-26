namespace CouchKeys.Core;

/// <summary>Decodes the 8-byte "boot protocol" reports that every standard USB keyboard can send.</summary>
public sealed class BootKeyboard
{
    public const int ReportLength = 8;
    private const byte TooManyKeys = 0x01;

    private static readonly int[] Modifiers = [0x1D, Keys.LeftShift, 0x38, 0x15B, 0x11D, 0x36, 0x138, 0x15C];
    private static readonly int[] Usages = BuildUsages();

    private HashSet<int> _held = [];

    /// <returns>The keys that changed since the last report, releases first.</returns>
    public IReadOnlyList<(int Key, bool Down)> Read(ReadOnlySpan<byte> report)
    {
        if (report.Length < ReportLength || report[2] == TooManyKeys) return [];
        var now = new HashSet<int>();
        for (var i = 0; i < Modifiers.Length; i++)
            if ((report[0] & (1 << i)) != 0) now.Add(Modifiers[i]);
        foreach (var usage in report[2..ReportLength])
            if (usage < Usages.Length && Usages[usage] != 0) now.Add(Usages[usage]);

        var changes = _held.Except(now).Select(k => (k, false)).Concat(now.Except(_held).Select(k => (k, true))).ToArray();
        _held = now;
        return changes;
    }

    // Index: HID usage. Value: the same key codes that Raw Input gives.
    private static int[] BuildUsages()
    {
        var map = new int[0x66];
        Set(0x04, 0x1E, 0x30, 0x2E, 0x20, 0x12, 0x21, 0x22, 0x23, 0x17, 0x24, 0x25, 0x26, 0x32, // A-M
            0x31, 0x18, 0x19, 0x10, 0x13, 0x1F, 0x14, 0x16, 0x2F, 0x11, 0x2D, 0x15, 0x2C); // N-Z
        Set(0x1E, 0x02, 0x03, 0x04, 0x05, 0x06, 0x07, 0x08, 0x09, 0x0A, 0x0B); // 1-0
        Set(0x28, Keys.Enter, Keys.Esc, Keys.Backspace, Keys.Tab, Keys.Space);
        Set(0x2D, 0x0C, 0x0D, 0x1A, 0x1B, 0x2B, 0x2B, 0x27, 0x28, 0x29, 0x33, 0x34, 0x35, 0x3A); // - = [ ] \ # ; ' ` , . / Caps
        Set(0x3A, 0x3B, 0x3C, 0x3D, 0x3E, 0x3F, 0x40, 0x41, 0x42, 0x43, 0x44, 0x57, 0x58); // F1-F12
        Set(0x46, 0x137, 0x46, 0); // Print Screen, Scroll Lock, Pause
        Set(0x49, 0x152, Keys.Home, 0x149, 0x153, 0x14F, 0x151); // Insert, Home, Page Up, Delete, End, Page Down
        Set(0x4F, Keys.Right, Keys.Left, Keys.Down, Keys.Up);
        Set(0x53, 0x45, 0x135, 0x37, 0x4A, 0x4E, 0x11C); // Num Lock / * - + Enter
        Set(0x59, 0x4F, 0x50, 0x51, 0x4B, 0x4C, 0x4D, 0x47, 0x48, 0x49, 0x52, 0x53); // Num 1-9, 0, .
        Set(0x64, 0x56, 0x15D); // extra \, Menu
        return map;

        void Set(int first, params int[] keys) => keys.CopyTo(map, first);
    }
}
