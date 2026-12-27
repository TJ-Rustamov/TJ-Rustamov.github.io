using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace CouchKeys.App.Windows;

/// <summary>
/// Moves one USB keyboard interface between Windows' keyboard driver and WinUSB. Both ship with Windows, so nothing is
/// added to the PC. This part needs administrator rights, so the app starts a second copy of itself just for it.
/// </summary>
[SupportedOSPlatform("windows")]
public static class DriverSwap
{
    public const string TakeArgument = "--take-keyboard", GiveBackArgument = "--give-back-keyboard", BorrowArgument = "--borrow-keyboard";

    /// <summary>Marks the keyboards this app has taken, so it finds only its own.</summary>
    public static readonly Guid InterfaceId = new("5b0c2d9e-3f0a-4c0e-9d52-7f6a1c8e4b31");

    private const int RestartNeeded = 3010, NotAKeyboard = 87, Cancelled = 1223, NotFinished = 1;
    private static readonly Guid UsbDeviceClass = new("88bae032-5a81-49f0-bc3d-a4ff138216d6");

    /// <summary>Asks Windows for permission and runs the swap.</summary>
    public static async Task RunElevated(string argument, string usbInstance)
    {
        using var process = StartElevated(argument, usbInstance);
        await process.WaitForExitAsync();
        ThrowIfFailed(process.ExitCode);
    }

    internal static Process StartElevated(params string[] arguments)
    {
        var start = new ProcessStartInfo(Environment.ProcessPath!) { UseShellExecute = true, Verb = "runas" };
        foreach (var argument in arguments) start.ArgumentList.Add(argument);
        try
        {
            return Process.Start(start) ?? throw new InvalidOperationException("Windows did not start the change.");
        }
        catch (Win32Exception e) when (e.NativeErrorCode == Cancelled)
        {
            throw new InvalidOperationException("Nothing changed: Windows was not given permission.");
        }
    }

    internal static void ThrowIfFailed(int code)
    {
        if (code == RestartNeeded) throw new InvalidOperationException("Unplug that keyboard and plug it back in to finish.");
        if (code != 0) throw new InvalidOperationException($"Windows could not switch that keyboard (code 0x{code:X}).");
    }

    /// <summary>Runs in the elevated copy. Returns its exit code.</summary>
    public static int Run(string argument, string usbInstance)
    {
        // This copy has administrator rights, so it checks for itself that it was handed a keyboard.
        if (!DeviceInfo.IsUsbBootKeyboard(usbInstance)) return NotAKeyboard;
        try
        {
            return argument == TakeArgument ? Take(usbInstance) : GiveBack(usbInstance);
        }
        catch (Win32Exception e)
        {
            return e.NativeErrorCode;
        }
    }

    /// <summary>Runs in the elevated copy: takes a keyboard, and gives it back when the app asks or is gone.</summary>
    public static int RunBorrow(string usbInstance, int appId, string name)
    {
        if (!DeviceInfo.IsUsbBootKeyboard(usbInstance)) return NotAKeyboard;
        SetProcessShutdownParameters(0x100, 0); // when Windows shuts down, close this after the app
        return Borrow(appId, name, () => Run(TakeArgument, usbInstance), () => Run(GiveBackArgument, usbInstance));
    }

    /// <summary>Takes the keyboard, then switches it each time the app asks, and always ends with it given back.</summary>
    public static int Borrow(int appId, string name, Func<int> take, Func<int> giveBack)
    {
        // Everything that can fail comes before the keyboard is touched.
        using var done = EventWaitHandle.OpenExisting(name + ".done");
        using var switchNow = EventWaitHandle.OpenExisting(name + ".switch");
        using var quit = EventWaitHandle.OpenExisting(name + ".quit");
        using var app = Process.GetProcessById(appId);
        _ = app.SafeHandle; // keeps this process apart from a later one with the same number
        WaitHandle[] requests = [quit, switchNow];
        for (var taken = false; ;)
        {
            var code = taken ? giveBack() : take();
            if (!taken && code == RestartNeeded)
            {
                giveBack();
                return NotFinished;
            }
            if (code != 0) return code;
            taken = !taken;
            done.Set();
            int request;
            while ((request = WaitHandle.WaitAny(requests, 300)) == WaitHandle.WaitTimeout && !app.HasExited) { }
            if (request != 1) return taken ? giveBack() : 0;
        }
    }

    private static int Take(string usbInstance)
    {
        using var device = new Device(usbInstance);
        device.WriteInterfaceId();
        try
        {
            return device.InstallWinUsb() ? RestartNeeded : 0;
        }
        catch (Win32Exception)
        {
            GiveBack(usbInstance); // never leave the keyboard half way
            throw;
        }
    }

    /// <summary>Forgets the device and lets Windows find it again, which picks the normal keyboard driver.</summary>
    private static int GiveBack(string usbInstance)
    {
        using var device = new Device(usbInstance);
        var hasParent = CM_Get_Parent(out var parent, device.Node, 0) == 0;
        Check(DiUninstallDevice(0, device.Set, ref device.Data, 0, out var restart));
        if (!hasParent || CM_Reenumerate_DevNode(parent, CM_REENUMERATE_SYNCHRONOUS) != 0) return RestartNeeded;
        return restart ? RestartNeeded : 0;
    }

    private static void Check(bool ok)
    {
        if (!ok) throw new Win32Exception();
    }

    private sealed class Device : IDisposable
    {
        public readonly nint Set;
        public SP_DEVINFO_DATA Data = new() { Size = (uint)Marshal.SizeOf<SP_DEVINFO_DATA>() };

        public Device(string instance)
        {
            Set = SetupDiCreateDeviceInfoList(0, 0);
            if (Set == -1) throw new Win32Exception();
            if (SetupDiOpenDeviceInfo(Set, instance, 0, 0, ref Data)) return;
            var error = Marshal.GetLastWin32Error();
            Dispose();
            throw new Win32Exception(error);
        }

        public uint Node => Data.DevInst;

        public void Dispose() => SetupDiDestroyDeviceInfoList(Set);

        public void WriteInterfaceId()
        {
            var key = SetupDiCreateDevRegKey(Set, ref Data, DICS_FLAG_GLOBAL, 0, DIREG_DEV, 0, 0);
            if (key == -1) throw new Win32Exception();
            try
            {
                var value = $"{InterfaceId:B}\0\0";
                var error = RegSetValueEx(key, "DeviceInterfaceGUIDs", 0, REG_MULTI_SZ, value, (uint)value.Length * 2);
                if (error != 0) throw new Win32Exception(error);
            }
            finally { RegCloseKey(key); }
        }

        /// <returns>True when Windows needs a restart to finish.</returns>
        public bool InstallWinUsb()
        {
            // The same as choosing "Universal Serial Bus devices > WinUsb Device" by hand in Device Manager.
            var wanted = $"{UsbDeviceClass:B}\0";
            Check(SetupDiSetDeviceRegistryProperty(Set, ref Data, SPDRP_CLASSGUID, wanted, (uint)wanted.Length * 2));

            var options = new SP_DEVINSTALL_PARAMS { Size = (uint)Marshal.SizeOf<SP_DEVINSTALL_PARAMS>() };
            Check(SetupDiGetDeviceInstallParams(Set, ref Data, ref options));
            options.Flags |= DI_ENUMSINGLEINF;
            options.FlagsEx |= DI_FLAGSEX_ALLOWEXCLUDEDDRVS;
            options.DriverPath = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.Windows), "INF", "winusb.inf");
            Check(SetupDiSetDeviceInstallParams(Set, ref Data, ref options));
            Check(SetupDiBuildDriverInfoList(Set, ref Data, SPDIT_CLASSDRIVER));
            var driver = new SP_DRVINFO_DATA { Size = (uint)Marshal.SizeOf<SP_DRVINFO_DATA>() };
            Check(SetupDiEnumDriverInfo(Set, ref Data, SPDIT_CLASSDRIVER, 0, ref driver));
            Check(DiInstallDevice(0, Set, ref Data, ref driver, 0, out var restart));
            return restart;
        }
    }

    private const uint DICS_FLAG_GLOBAL = 1, DIREG_DEV = 1, REG_MULTI_SZ = 7, SPDRP_CLASSGUID = 8, SPDIT_CLASSDRIVER = 1;
    private const uint DI_ENUMSINGLEINF = 0x00010000, DI_FLAGSEX_ALLOWEXCLUDEDDRVS = 0x00000800;
    private const uint CM_REENUMERATE_SYNCHRONOUS = 1;

    [StructLayout(LayoutKind.Sequential)]
    public struct SP_DEVINFO_DATA
    {
        public uint Size;
        public Guid ClassGuid;
        public uint DevInst;
        public nint Reserved;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    public struct SP_DEVINSTALL_PARAMS
    {
        public uint Size, Flags, FlagsEx;
        public nint Parent, MessageHandler, MessageHandlerContext, FileQueue, ClassInstallReserved;
        public uint Reserved;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string DriverPath;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    public struct SP_DRVINFO_DATA
    {
        public uint Size, DriverType;
        public nint Reserved;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string Description;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string Manufacturer;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string Provider;
        public long DriverDate;
        public ulong DriverVersion;
    }

    [DllImport("setupapi", SetLastError = true)] private static extern nint SetupDiCreateDeviceInfoList(nint classGuid, nint parent);
    [DllImport("setupapi")] private static extern bool SetupDiDestroyDeviceInfoList(nint set);
    [DllImport("setupapi", EntryPoint = "SetupDiOpenDeviceInfoW", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool SetupDiOpenDeviceInfo(nint set, string instance, nint parent, uint flags, ref SP_DEVINFO_DATA data);
    [DllImport("setupapi", EntryPoint = "SetupDiCreateDevRegKeyW", SetLastError = true)]
    private static extern nint SetupDiCreateDevRegKey(nint set, ref SP_DEVINFO_DATA data, uint scope, uint profile, uint type, nint inf, nint section);
    [DllImport("setupapi", EntryPoint = "SetupDiSetDeviceRegistryPropertyW", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool SetupDiSetDeviceRegistryProperty(nint set, ref SP_DEVINFO_DATA data, uint property, string value, uint bytes);
    [DllImport("setupapi", EntryPoint = "SetupDiGetDeviceInstallParamsW", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool SetupDiGetDeviceInstallParams(nint set, ref SP_DEVINFO_DATA data, ref SP_DEVINSTALL_PARAMS options);
    [DllImport("setupapi", EntryPoint = "SetupDiSetDeviceInstallParamsW", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool SetupDiSetDeviceInstallParams(nint set, ref SP_DEVINFO_DATA data, ref SP_DEVINSTALL_PARAMS options);
    [DllImport("setupapi", SetLastError = true)]
    private static extern bool SetupDiBuildDriverInfoList(nint set, ref SP_DEVINFO_DATA data, uint type);
    [DllImport("setupapi", EntryPoint = "SetupDiEnumDriverInfoW", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool SetupDiEnumDriverInfo(nint set, ref SP_DEVINFO_DATA data, uint type, uint index, ref SP_DRVINFO_DATA driver);
    [DllImport("newdev", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool DiInstallDevice(nint parent, nint set, ref SP_DEVINFO_DATA data, ref SP_DRVINFO_DATA driver, uint flags, out bool restart);
    [DllImport("newdev", SetLastError = true)]
    private static extern bool DiUninstallDevice(nint parent, nint set, ref SP_DEVINFO_DATA data, uint flags, out bool restart);
    [DllImport("kernel32")] private static extern bool SetProcessShutdownParameters(uint level, uint flags);
    [DllImport("cfgmgr32")] private static extern int CM_Get_Parent(out uint parent, uint node, uint flags);
    [DllImport("cfgmgr32")] private static extern int CM_Reenumerate_DevNode(uint node, uint flags);
    [DllImport("advapi32", EntryPoint = "RegSetValueExW", CharSet = CharSet.Unicode)]
    private static extern int RegSetValueEx(nint key, string name, uint reserved, uint type, string value, uint bytes);
    [DllImport("advapi32")] private static extern int RegCloseKey(nint key);
}
