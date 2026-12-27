using System.Runtime.InteropServices;
using CouchKeys.Core;

namespace CouchKeys.App.Windows;

public static class ScanCodes
{
    private const int E0 = 2, E1 = 4;

    /// <summary>Turns a RAWKEYBOARD into a <see cref="Keys"/> code, or null for the noise some keyboards send.</summary>
    public static int? Decode(ushort makeCode, ushort flags, ushort virtualKey)
    {
        if (makeCode == 0xFF || virtualKey == 0xFF || (flags & E1) != 0) return null;
        var extended = (flags & E0) != 0;
        if (makeCode == 0)
        {
            // Some Bluetooth keyboards leave out the scan code for media keys.
            var mapped = MapVirtualKey(virtualKey, MAPVK_VK_TO_VSC_EX);
            if (mapped == 0) return null;
            makeCode = (ushort)(mapped & 0x7F);
            extended = (mapped & 0xFF00) == 0xE000;
        }
        // Extended shifts are fake: they wrap arrow and navigation keys when Num Lock is on.
        if (extended && makeCode is 0x2A or 0x36) return null;
        return makeCode | (extended ? Keys.Extended : 0);
    }

    /// <summary>The key's name on the current keyboard language.</summary>
    public static string Name(int key)
    {
        if (OperatingSystem.IsWindows() && Keys.IsCharacter(key)
            && MapVirtualKey((uint)key, MAPVK_VSC_TO_VK) is var vk and (>= 'A' and <= 'Z' or >= '0' and <= '9'))
            return ((char)vk).ToString();
        return Keys.Name(key);
    }

    private const uint MAPVK_VSC_TO_VK = 1, MAPVK_VK_TO_VSC_EX = 4;

    [DllImport("user32", EntryPoint = "MapVirtualKeyW")] private static extern uint MapVirtualKey(uint code, uint type);
}
