using System.Collections.Concurrent;
using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using CouchKeys.Core;

namespace CouchKeys.App.Windows;

/// <summary>
/// Reads every keyboard and mouse separately through Raw Input, on its own thread. Raw Input is the only
/// Windows API that says which device an event came from without installing a filter driver.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class InputListener : IDisposable
{
    private readonly Session _session;
    private readonly Thread _thread;
    private readonly TaskCompletionSource _started = new();
    private readonly Dictionary<nint, (InputDevice Device, bool IsMouse)> _devices = [];
    private readonly ConcurrentDictionary<string, string> _usb = []; // keyboards that can be taken, by id
    private readonly ConcurrentDictionary<string, ConcurrentDictionary<int, bool>> _down = []; // keys, by keyboard
    private readonly KeyCatcher _catcher = new();
    // Native code holds these, so they must not be collected.
    private readonly WndProc _wndProc;
    private readonly HookProc _hookProc;
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private readonly Timer _timer;
    private nint _window, _hook;
    private volatile InputDevice? _catchFor; // the typist, while a game is in front
    private InputDevice? _lastTypist; // so that keys held while leaving the game are let go
    private int _ticks;

    public InputListener(Session session)
    {
        _session = session;
        _wndProc = OnMessage;
        _hookProc = OnHook;
        _thread = new Thread(Run) { IsBackground = true, Name = "Input", Priority = ThreadPriority.AboveNormal };
        _thread.Start();
        _started.Task.GetAwaiter().GetResult();
        _timer = new Timer(_ => Tick(), null, 8, 8);
    }

    /// <summary>New keyboards may join only while the app is in front, so typing elsewhere never adds a player.</summary>
    public volatile bool MayJoin;

    /// <summary>Swallow the Windows key while playing, so it can't throw everyone out of the game.</summary>
    public volatile bool BlockWindowsKey = true;

    /// <summary>The USB interface of a connected keyboard that can be taken from Windows, or null.</summary>
    public string? UsbInstanceOf(string keyboardId) => _usb.GetValueOrDefault(keyboardId);

    /// <summary>No key of this keyboard is down. Taking it with a key down would leave that key stuck in Windows.</summary>
    public bool IsIdle(string keyboardId) => !_down.TryGetValue(keyboardId, out var keys) || keys.IsEmpty;

    /// <summary>Finds the player whose keys Windows can see, when there is exactly one.</summary>
    public Func<InputDevice?>? FindTypist { get; set; }

    public void Dispose()
    {
        _timer.Dispose();
        PostMessage(_window, WM_CLOSE, 0, 0);
        _thread.Join(TimeSpan.FromSeconds(2));
    }

    private void Run()
    {
        try
        {
            var module = GetModuleHandle(null);
            var windowClass = new WNDCLASS
            {
                lpfnWndProc = Marshal.GetFunctionPointerForDelegate(_wndProc),
                hInstance = module,
                lpszClassName = "CouchKeysInput",
            };
            if (RegisterClass(ref windowClass) == 0) throw new Win32Exception();
            _window = CreateWindowEx(0, windowClass.lpszClassName, "", 0, 0, 0, 0, 0, HWND_MESSAGE, 0, module, 0);
            if (_window == 0) throw new Win32Exception();

            RAWINPUTDEVICE Listen(ushort usage) => new()
            {
                UsagePage = 1, Usage = usage, Flags = RIDEV_INPUTSINK | RIDEV_DEVNOTIFY, Target = _window,
            };
            if (!RegisterRawInputDevices([Listen(MouseUsage), Listen(KeyboardUsage)], 2, (uint)Marshal.SizeOf<RAWINPUTDEVICE>()))
                throw new Win32Exception();

            // Only a convenience: carry on if Windows refuses it.
            _hook = SetWindowsHookEx(WH_KEYBOARD_LL, _hookProc, module, 0);
            _started.SetResult();
        }
        catch (Exception e)
        {
            _started.SetException(e);
            return;
        }

        while (GetMessage(out var message, 0, 0, 0) > 0) DispatchMessage(ref message);
        if (_hook != 0) UnhookWindowsHookEx(_hook);
    }

    private nint OnMessage(nint window, uint message, nint wParam, nint lParam)
    {
        switch (message)
        {
            case WM_INPUT:
                OnInput(lParam);
                break; // DefWindowProc must still clean up
            case WM_INPUT_DEVICE_CHANGE:
                if (wParam == GIDC_ARRIVAL) OnArrival(lParam);
                else OnRemoval(lParam);
                return 0;
            case WM_REHOOK:
                var old = _hook;
                _hook = SetWindowsHookEx(WH_KEYBOARD_LL, _hookProc, GetModuleHandle(null), 0);
                if (_hook == 0) _hook = old;
                else if (old != 0) UnhookWindowsHookEx(old);
                return 0;
            case WM_CLOSE:
                DestroyWindow(window);
                return 0;
            case WM_DESTROY:
                PostQuitMessage(0);
                return 0;
        }
        return DefWindowProc(window, message, wParam, lParam);
    }

    private void OnInput(nint handle)
    {
        var size = (uint)Marshal.SizeOf<RAWINPUT>();
        if (GetRawInputData(handle, RID_INPUT, out var input, ref size, (uint)Marshal.SizeOf<RAWINPUTHEADER>()) == uint.MaxValue)
            return;
        var handleId = input.Header.Device;
        if (handleId == 0) return; // injected by software
        var isMouse = input.Header.Type == RIM_TYPEMOUSE;
        if (!_devices.TryGetValue(handleId, out var known))
        {
            if (DeviceInfo.Describe(handleId, isMouse) is not { } found) return;
            _devices[handleId] = known = (found, isMouse);
            if (!isMouse) NoteUsb(handleId, found);
        }
        if (isMouse) OnMouse(known.Device, input.Data.Mouse);
        else OnKeyboard(known.Device, input.Data.Keyboard);
    }

    private void OnKeyboard(InputDevice device, RAWKEYBOARD input)
    {
        if (ScanCodes.Decode(input.MakeCode, input.Flags, input.VKey) is not { } key) return;
        var down = (input.Flags & RI_KEY_BREAK) == 0;
        var keys = _down.GetOrAdd(device.Id, _ => []);
        if (down) keys[key] = true;
        else keys.TryRemove(key, out _);
        // While a game is in front, the hook handles this keyboard. What still arrives here is a normal key, for the game only.
        if (down && _catchFor?.Id == device.Id) return;
        // In front of this app no game is listening, so all keyboards show the same thing there.
        _session.Key(device, key, down, MayJoin, taken: MayJoin);
    }

    private void OnMouse(InputDevice device, RAWMOUSE input)
    {
        // Each button has a down bit followed by an up bit, in the same order as Keys.MouseLeft onwards.
        for (var i = 0; i < 5; i++)
        {
            if ((input.ButtonFlags & (1 << (2 * i))) != 0) _session.MouseButton(device, Keys.MouseLeft + i, true);
            if ((input.ButtonFlags & (2 << (2 * i))) != 0) _session.MouseButton(device, Keys.MouseLeft + i, false);
        }
        if ((input.Flags & MOUSE_MOVE_ABSOLUTE) == 0 && (input.X | input.Y) != 0)
            _session.MouseMove(device, input.X, input.Y);
    }

    private void OnArrival(nint handle)
    {
        if (DeviceInfo.TypeOf(handle) is not { } type || type is not (RIM_TYPEMOUSE or RIM_TYPEKEYBOARD)) return;
        var isMouse = type == RIM_TYPEMOUSE;
        if (DeviceInfo.Describe(handle, isMouse) is not { } device) return;
        _devices[handle] = (device, isMouse);
        if (isMouse) return;
        NoteUsb(handle, device);
        _session.KeyboardFound(device.Id);
    }

    private void NoteUsb(nint handle, InputDevice keyboard)
    {
        if (DeviceInfo.UsbKeyboardBehind(handle) is { } usb) _usb[keyboard.Id] = usb;
    }

    private void OnRemoval(nint handle)
    {
        // One keyboard can expose several devices; it is gone when the last one is.
        if (!_devices.Remove(handle, out var gone) || _devices.ContainsValue(gone)) return;
        if (gone.IsMouse) _session.MouseLost(gone.Device.Id);
        else
        {
            _usb.TryRemove(gone.Device.Id, out _);
            _down.TryRemove(gone.Device.Id, out _);
            _session.KeyboardLost(gone.Device.Id);
        }
    }

    private void Tick()
    {
        // Timer callbacks may overlap when the PC is busy; the next one covers the time skipped here.
        if (!Monitor.TryEnter(_clock)) return;
        try
        {
            var seconds = _clock.Elapsed.TotalSeconds;
            _clock.Restart();
            _session.Tick(seconds);
            if (_ticks++ % 12 != 0) return;
            var game = _session.Playing ? GameWindow.InFront() : null;
            var typist = game is null ? null : FindTypist?.Invoke();
            _session.LetLeaderInFirst(typist?.Id, game ?? 0);
            // The newest hook is asked first. A game may add its own at any time, so this one is renewed now and then,
            // which also brings it back if Windows dropped it.
            if (typist is not null && (_catchFor is null || _ticks % 240 == 1)) PostMessage(_window, WM_REHOOK, 0, 0);
            _catchFor = typist;
        }
        finally { Monitor.Exit(_clock); }
    }

    private nint OnHook(int code, nint wParam, nint lParam)
    {
        if (code == 0)
        {
            var input = Marshal.PtrToStructure<KBDLLHOOKSTRUCT>(lParam);
            var down = wParam is WM_KEYDOWN or WM_SYSKEYDOWN;
            if (input.VKey is VK_LWIN or VK_RWIN)
            {
                if (BlockWindowsKey && down && _session.Playing) return 1;
            }
            else if (CatchKey(input, down)) return 1;
        }
        return CallNextHookEx(0, code, wParam, lParam);
    }

    /// <summary>Sends the typist's key to their controller instead of the game. A blocked key makes no Raw Input either.</summary>
    private bool CatchKey(KBDLLHOOKSTRUCT input, bool down)
    {
        var isMedia = input.VKey is >= 0xA6 and <= 0xB7;
        if ((input.Flags & LLKHF_INJECTED) != 0 || isMedia || input.VKey == VK_SNAPSHOT || input.ScanCode is 0 or > 0xFF) return false;
        // Hooks mark these two as extended keys, unlike Raw Input.
        var extended = (input.Flags & LLKHF_EXTENDED) != 0 && input.VKey is not (VK_RSHIFT or VK_NUMLOCK);
        if (ScanCodes.Decode((ushort)input.ScanCode, (ushort)(extended ? 2 : 0), (ushort)input.VKey) is not { } key) return false;
        var typist = _catchFor;
        // Asked twice, because Alt+Tab is the way out of a game: the flag is not set in every case.
        var alt = (input.Flags & LLKHF_ALTDOWN) != 0 || GetAsyncKeyState(VK_MENU) < 0;
        var catching = typist is not null && !_session.StaysNormal(typist.Id, key);
        if (!_catcher.Catch(key, down, catching, alt)) return false;
        if (typist is not null) _lastTypist = typist;
        if (_lastTypist is not null) _session.Key(_lastTypist, key, down, mayJoin: false, taken: true);
        return true;
    }

    private const uint WM_REHOOK = 0x8001, LLKHF_EXTENDED = 1, LLKHF_INJECTED = 0x10, LLKHF_ALTDOWN = 0x20;
    private const uint VK_RSHIFT = 0xA1, VK_MENU = 0x12, VK_NUMLOCK = 0x90, VK_SNAPSHOT = 0x2C;
    private const uint WM_DESTROY = 0x0002, WM_CLOSE = 0x0010, WM_INPUT_DEVICE_CHANGE = 0x00FE, WM_INPUT = 0x00FF;
    private const nint WM_KEYDOWN = 0x0100, WM_SYSKEYDOWN = 0x0104;
    private const nint GIDC_ARRIVAL = 1, HWND_MESSAGE = -3;
    private const uint RIDEV_INPUTSINK = 0x100, RIDEV_DEVNOTIFY = 0x2000, RID_INPUT = 0x10000003;
    private const uint RIM_TYPEMOUSE = 0, RIM_TYPEKEYBOARD = 1, VK_LWIN = 0x5B, VK_RWIN = 0x5C;
    private const ushort RI_KEY_BREAK = 1, MOUSE_MOVE_ABSOLUTE = 1, MouseUsage = 2, KeyboardUsage = 6;
    private const int WH_KEYBOARD_LL = 13;

    private delegate nint WndProc(nint window, uint message, nint wParam, nint lParam);
    private delegate nint HookProc(int code, nint wParam, nint lParam);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct WNDCLASS
    {
        public uint style;
        public nint lpfnWndProc;
        public int cbClsExtra, cbWndExtra;
        public nint hInstance, hIcon, hCursor, hbrBackground;
        public string? lpszMenuName;
        public string lpszClassName;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct RAWINPUTDEVICE
    {
        public ushort UsagePage, Usage;
        public uint Flags;
        public nint Target;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct RAWINPUTHEADER
    {
        public uint Type, Size;
        public nint Device, WParam;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct RAWKEYBOARD
    {
        public ushort MakeCode, Flags, Reserved, VKey;
        public uint Message, ExtraInformation;
    }

    [StructLayout(LayoutKind.Explicit, Size = 24)]
    private struct RAWMOUSE
    {
        [FieldOffset(0)] public ushort Flags;
        [FieldOffset(4)] public ushort ButtonFlags;
        [FieldOffset(12)] public int X;
        [FieldOffset(16)] public int Y;
    }

    [StructLayout(LayoutKind.Explicit)]
    private struct RAWDATA
    {
        [FieldOffset(0)] public RAWMOUSE Mouse;
        [FieldOffset(0)] public RAWKEYBOARD Keyboard;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct RAWINPUT
    {
        public RAWINPUTHEADER Header;
        public RAWDATA Data;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct KBDLLHOOKSTRUCT
    {
        public uint VKey, ScanCode, Flags, Time;
        public nint ExtraInfo;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MSG
    {
        public nint Window;
        public uint Message;
        public nint WParam, LParam;
        public uint Time;
        public int X, Y;
        public uint Private;
    }

    [DllImport("kernel32", CharSet = CharSet.Unicode)] private static extern nint GetModuleHandle(string? name);
    [DllImport("user32", CharSet = CharSet.Unicode, SetLastError = true)] private static extern ushort RegisterClass(ref WNDCLASS windowClass);
    [DllImport("user32", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern nint CreateWindowEx(uint exStyle, string className, string title, uint style,
        int x, int y, int width, int height, nint parent, nint menu, nint instance, nint param);
    [DllImport("user32")] private static extern bool DestroyWindow(nint window);
    [DllImport("user32", CharSet = CharSet.Unicode)] private static extern nint DefWindowProc(nint window, uint message, nint wParam, nint lParam);
    [DllImport("user32", CharSet = CharSet.Unicode)] private static extern int GetMessage(out MSG message, nint window, uint min, uint max);
    [DllImport("user32", CharSet = CharSet.Unicode)] private static extern nint DispatchMessage(ref MSG message);
    [DllImport("user32", CharSet = CharSet.Unicode)] private static extern bool PostMessage(nint window, uint message, nint wParam, nint lParam);
    [DllImport("user32")] private static extern void PostQuitMessage(int code);
    [DllImport("user32", SetLastError = true)] private static extern bool RegisterRawInputDevices(RAWINPUTDEVICE[] devices, uint count, uint size);
    [DllImport("user32")] private static extern uint GetRawInputData(nint handle, uint command, out RAWINPUT data, ref uint size, uint headerSize);
    [DllImport("user32", CharSet = CharSet.Unicode)] private static extern nint SetWindowsHookEx(int id, HookProc proc, nint module, uint thread);
    [DllImport("user32")] private static extern short GetAsyncKeyState(uint key);
    [DllImport("user32")] private static extern bool UnhookWindowsHookEx(nint hook);
    [DllImport("user32")] private static extern nint CallNextHookEx(nint hook, int code, nint wParam, nint lParam);
}
