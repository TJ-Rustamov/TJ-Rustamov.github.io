using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Text;
using CouchKeys.Core;

namespace CouchKeys.App.Windows;

/// <summary>Finds a stable identity and the human name ("Logitech K380") behind a Raw Input device.</summary>
[SupportedOSPlatform("windows")]
internal static class DeviceInfo
{
    // Shared by everything built into the PC, so it can't tell keyboards apart.
    private static readonly Guid ThisPc = new("00000000-0000-0000-ffff-ffffffffffff");

    public static InputDevice? Describe(nint device, bool isMouse)
    {
        var fallback = isMouse ? "Mouse" : "Keyboard";
        if (PathOf(device) is not { } path) return null;
        if (InstanceOf(path) is not { } instance || CM_Locate_DevNode(out var node, instance, 0) != 0)
            return new InputDevice(path, fallback);
        return DescribeExternal(node, fallback) ?? new InputDevice(path, $"Built-in {fallback.ToLowerInvariant()}");
    }

    /// <summary>Describes a taken keyboard. Its identity is the same as when Windows was using it.</summary>
    public static InputDevice? DescribeUsb(string instance) =>
        CM_Locate_DevNode(out var node, instance, 0) == 0 ? DescribeExternal(node, "Keyboard") : null;

    // Grouping by container joins the several devices that one keyboard can expose.
    private static InputDevice? DescribeExternal(uint node, string fallback)
    {
        var container = Property(node, ContainerId) is { Length: 16 } bytes ? new Guid(bytes) : Guid.Empty;
        return container == Guid.Empty || container == ThisPc ? null : new InputDevice(container.ToString(), NameOf(node) ?? fallback);
    }

    /// <summary>\\?\HID#VID_046D&amp;PID_C31C#7&amp;1a2b#{class} is device instance HID\VID_046D&amp;PID_C31C\7&amp;1a2b.</summary>
    public static string? InstanceOf(string path)
    {
        var parts = path.Split('#');
        return parts.Length < 3 ? null : $@"{parts[0][(parts[0].LastIndexOf('\\') + 1)..]}\{parts[1]}\{parts[2]}";
    }

    /// <summary>The USB interface behind a Raw Input keyboard, if it is one that can be taken.</summary>
    public static string? UsbKeyboardBehind(nint device)
    {
        if (PathOf(device) is not { } path || InstanceOf(path) is not { } instance
            || CM_Locate_DevNode(out var node, instance, 0) != 0 || CM_Get_Parent(out var parent, node, 0) != 0
            || Text(parent, InstanceId) is not { } usb) return null;
        return IsUsbBootKeyboard(usb) && DescribeExternal(parent, "") is not null ? usb : null;
    }

    public static bool IsUsbBootKeyboard(string instance) =>
        instance.StartsWith(@"USB\", StringComparison.OrdinalIgnoreCase)
        && CM_Locate_DevNode(out var node, instance, 0) == 0
        && Text(node, CompatibleIds)?.Contains("Class_03&SubClass_01&Prot_01", StringComparison.OrdinalIgnoreCase) == true;

    /// <summary>The connected devices that offer an interface.</summary>
    public static string[] PathsOf(Guid interfaceId)
    {
        if (CM_Get_Device_Interface_List_Size(out var length, ref interfaceId, null, 0) != 0 || length < 2) return [];
        var buffer = new char[length];
        return CM_Get_Device_Interface_List(ref interfaceId, null, buffer, length, 0) == 0
            ? new string(buffer).Split('\0', StringSplitOptions.RemoveEmptyEntries) : [];
    }

    private static string? PathOf(nint device)
    {
        uint length = 0;
        GetRawInputDeviceInfo(device, RIDI_DEVICENAME, (char[]?)null, ref length);
        if (length == 0) return null;
        var buffer = new char[length];
        return GetRawInputDeviceInfo(device, RIDI_DEVICENAME, buffer, ref length) is 0 or uint.MaxValue
            ? null : new string(buffer).TrimEnd('\0');
    }

    /// <summary>The device's RIM_TYPE value.</summary>
    public static uint? TypeOf(nint device)
    {
        var info = new uint[8]; // RID_DEVICE_INFO: size, type, then details we don't need
        info[0] = (uint)info.Length * sizeof(uint);
        var size = info[0];
        return GetRawInputDeviceInfo(device, RIDI_DEVICEINFO, info, ref size) is 0 or uint.MaxValue ? null : info[1];
    }

    private static string? NameOf(uint node)
    {
        // The device itself is only ever "HID Keyboard Device" or similar; the product name is on a parent.
        for (var depth = 0; depth < 6; depth++)
        {
            if (Text(node, InstanceId) is not { } id) break;
            var name = id.StartsWith(@"BTHENUM\DEV_", StringComparison.OrdinalIgnoreCase)
                    || id.StartsWith(@"BTHLE\DEV_", StringComparison.OrdinalIgnoreCase)
                ? Text(node, FriendlyName)
                : id.StartsWith(@"USB\", StringComparison.OrdinalIgnoreCase) ? Text(node, BusReportedName) : null;
            if (!string.IsNullOrWhiteSpace(name)) return name.Trim();
            if (CM_Get_Parent(out node, node, 0) != 0) break;
        }
        return null;
    }

    private static string? Text(uint node, PropertyKey key) =>
        Property(node, key) is { } bytes ? Encoding.Unicode.GetString(bytes).TrimEnd('\0') : null;

    private static byte[]? Property(uint node, PropertyKey key)
    {
        uint size = 0;
        CM_Get_DevNode_Property(node, ref key, out _, null, ref size, 0);
        if (size == 0) return null;
        var buffer = new byte[size];
        return CM_Get_DevNode_Property(node, ref key, out _, buffer, ref size, 0) == 0 ? buffer : null;
    }

    private const uint RIDI_DEVICENAME = 0x20000007, RIDI_DEVICEINFO = 0x2000000B;

    private static readonly PropertyKey ContainerId = new("8c7ed206-3f8a-4827-b3ab-ae9e1faefc6c", 2);
    private static readonly PropertyKey InstanceId = new("78c34fc8-104a-4aca-9ea4-524d52996e57", 256);
    private static readonly PropertyKey CompatibleIds = new("a45c254e-df1c-4efd-8020-67d146a850e0", 4);
    private static readonly PropertyKey FriendlyName = new("a45c254e-df1c-4efd-8020-67d146a850e0", 14);
    private static readonly PropertyKey BusReportedName = new("540b947e-8b40-45bc-a8a2-6a0b894cbda2", 4);

    [StructLayout(LayoutKind.Sequential)]
    private struct PropertyKey(string category, uint id)
    {
        public Guid Category = new(category);
        public uint Id = id;
    }

    [DllImport("user32", EntryPoint = "GetRawInputDeviceInfoW", CharSet = CharSet.Unicode)]
    private static extern uint GetRawInputDeviceInfo(nint device, uint command, [Out] char[]? data, ref uint size);
    [DllImport("user32", EntryPoint = "GetRawInputDeviceInfoW")]
    private static extern uint GetRawInputDeviceInfo(nint device, uint command, [In, Out] uint[] data, ref uint size);
    [DllImport("cfgmgr32", EntryPoint = "CM_Locate_DevNodeW", CharSet = CharSet.Unicode)]
    private static extern int CM_Locate_DevNode(out uint node, string instance, uint flags);
    [DllImport("cfgmgr32", EntryPoint = "CM_Get_Device_Interface_List_SizeW", CharSet = CharSet.Unicode)]
    private static extern int CM_Get_Device_Interface_List_Size(out uint length, ref Guid interfaceId, string? device, uint flags);
    [DllImport("cfgmgr32", EntryPoint = "CM_Get_Device_Interface_ListW", CharSet = CharSet.Unicode)]
    private static extern int CM_Get_Device_Interface_List(ref Guid interfaceId, string? device, [Out] char[] buffer, uint length, uint flags);
    [DllImport("cfgmgr32")] private static extern int CM_Get_Parent(out uint parent, uint node, uint flags);
    [DllImport("cfgmgr32", EntryPoint = "CM_Get_DevNode_PropertyW")]
    private static extern int CM_Get_DevNode_Property(uint node, ref PropertyKey key, out uint type, [Out] byte[]? data, ref uint size, uint flags);
}
