using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace CouchKeys.App.Windows;

[SupportedOSPlatform("windows")]
internal static class GameWindow
{
    // Parts of Windows that cover the screen: the desktop, Alt+Tab, Start and the lock screen.
    private static readonly HashSet<string> Shell =
    [
        "Progman", "WorkerW", "XamlExplorerHostIslandWindow", "MultitaskingViewFrame", "ForegroundStaging",
        "Windows.UI.Core.CoreWindow", "Shell_TrayWnd",
    ];

    /// <summary>The process that fills a whole screen and has the keyboard, or null. Never this app.</summary>
    public static uint? InFront()
    {
        var window = GetForegroundWindow();
        if (window == 0 || GetWindowThreadProcessId(window, out var process) == 0 || process == Environment.ProcessId) return null;
        var info = new MONITORINFO { Size = (uint)Marshal.SizeOf<MONITORINFO>() };
        if (!GetWindowRect(window, out var area) || !GetMonitorInfo(MonitorFromWindow(window, 2), ref info)) return null;
        var screen = info.Monitor;
        if (area.Left > screen.Left || area.Top > screen.Top || area.Right < screen.Right || area.Bottom < screen.Bottom) return null;
        var name = new char[64];
        var length = GetClassName(window, name, name.Length);
        return Shell.Contains(new string(name, 0, length)) ? null : process;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct RECT { public int Left, Top, Right, Bottom; }

    [StructLayout(LayoutKind.Sequential)]
    private struct MONITORINFO
    {
        public uint Size;
        public RECT Monitor, Work;
        public uint Flags;
    }

    [DllImport("user32")] private static extern nint GetForegroundWindow();
    [DllImport("user32")] private static extern uint GetWindowThreadProcessId(nint window, out uint process);
    [DllImport("user32")] private static extern bool GetWindowRect(nint window, out RECT area);
    [DllImport("user32")] private static extern nint MonitorFromWindow(nint window, uint flags);
    [DllImport("user32", EntryPoint = "GetMonitorInfoW")] private static extern bool GetMonitorInfo(nint monitor, ref MONITORINFO info);
    [DllImport("user32", EntryPoint = "GetClassNameW", CharSet = CharSet.Unicode)]
    private static extern int GetClassName(nint window, [Out] char[] name, int size);
}
