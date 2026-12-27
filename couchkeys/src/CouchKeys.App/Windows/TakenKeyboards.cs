using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using CouchKeys.Core;
using Microsoft.Win32.SafeHandles;

namespace CouchKeys.App.Windows;

/// <summary>Reads the keyboards that were taken from Windows, straight from USB, and switches keyboards in and out.</summary>
[SupportedOSPlatform("windows")]
public sealed class TakenKeyboards : IControllerOnly, IDisposable
{
    private readonly Session _session;
    private readonly InputListener _listener;
    private readonly Dictionary<string, Reader> _readers = []; // by device path
    private readonly Timer _scan;
    private readonly HashSet<string> _leaving = []; // being given back, so not to be reopened
    private readonly Dictionary<string, BorrowedKeyboard> _loans = []; // by USB instance
    private bool _disposed;

    public TakenKeyboards(Session session, InputListener listener)
    {
        _session = session;
        _listener = listener;
        _scan = new Timer(_ => Scan(), null, 0, 1000);
    }

    public event Action? Changed;

    public ControllerOnlyState StateOf(string keyboardId)
    {
        lock (_readers)
            if (_readers.Values.Any(r => r.Keyboard.Id == keyboardId)) return ControllerOnlyState.On;
        return _listener.UsbInstanceOf(keyboardId) is null ? ControllerOnlyState.Unavailable : ControllerOnlyState.Off;
    }

    public bool IsBorrowed(string keyboardId)
    {
        lock (_readers)
            return _readers.Values.FirstOrDefault(r => r.Keyboard.Id == keyboardId) is { } reader
                && LoanOf(reader.Instance) is { Held: true };
    }

    private BorrowedKeyboard? LoanOf(string instance) => _loans.GetValueOrDefault(instance) is { Active: true } loan ? loan : null;

    public Task Set(string keyboardId, bool on) =>
        on ? Take(keyboardId, forGood: _listener.AnotherKeyboardTypes(keyboardId)) : GiveBack(keyboardId);

    public async Task SwitchByKey(string keyboardId)
    {
        switch (StateOf(keyboardId))
        {
            case ControllerOnlyState.Unavailable:
                throw new InvalidOperationException("Only USB keyboards can be controller-only.");
            case ControllerOnlyState.On when !IsBorrowed(keyboardId):
                return;
            case ControllerOnlyState.On:
                await GiveBack(keyboardId);
                Beep(500, 150);
                return;
            default:
                await Take(keyboardId, forGood: false);
                Beep(1000, 150); // the app can't be seen during a game
                return;
        }
    }

    private async Task Take(string keyboardId, bool forGood)
    {
        if (_listener.UsbInstanceOf(keyboardId) is not { } usb) return;
        BorrowedKeyboard? loan, ended;
        lock (_readers)
        {
            loan = LoanOf(usb);
            if (loan is null && _loans.Remove(usb, out ended)) ended.Dispose();
        }
        if (loan is not null) await loan.Switch();
        else if (forGood) await DriverSwap.RunElevated(DriverSwap.TakeArgument, usb);
        else
        {
            loan = await BorrowedKeyboard.Take(usb);
            bool late;
            lock (_readers)
            {
                late = _disposed;
                if (!late) _loans[usb] = loan;
            }
            if (late) loan.Dispose(); // the app closed meanwhile
        }
    }

    private async Task GiveBack(string keyboardId)
    {
        string? instance;
        BorrowedKeyboard? loan = null;
        lock (_readers)
        {
            var reader = _readers.Values.FirstOrDefault(r => r.Keyboard.Id == keyboardId);
            instance = reader?.Instance;
            if (instance is not null)
            {
                _leaving.Add(instance);
                loan = LoanOf(instance);
            }
            reader?.Dispose(); // Windows can't change the driver while it is in use
        }
        if (instance is null) return;
        try
        {
            if (loan is { Held: true }) await loan.Switch();
            else await DriverSwap.RunElevated(DriverSwap.GiveBackArgument, instance);
        }
        finally { lock (_readers) _leaving.Remove(instance); }
    }

    private void Scan()
    {
        var changed = false;
        lock (_readers)
        {
            if (_disposed) return;
            foreach (var (path, reader) in _readers.Where(r => r.Value.Ended).ToArray())
            {
                _readers.Remove(path);
                changed = true;
            }
            foreach (var path in DeviceInfo.PathsOf(DriverSwap.InterfaceId))
            {
                if (_readers.ContainsKey(path) || DeviceInfo.InstanceOf(path) is not { } instance || _leaving.Contains(instance)
                    || Reader.Open(path, _session) is not { } reader) continue;
                _readers[path] = reader;
                changed = true;
            }
        }
        if (changed) Changed?.Invoke();
    }

    public void Dispose()
    {
        _scan.Dispose();
        lock (_readers)
        {
            _disposed = true;
            foreach (var reader in _readers.Values) reader.Dispose();
        }
        foreach (var loan in _loans.Values) loan.Dispose();
    }

    private sealed class Reader : IDisposable
    {
        private readonly SafeFileHandle _file;
        private readonly nint _usb;
        private readonly byte _pipe;
        private readonly Session _session;
        private readonly Thread _thread;
        private volatile bool _stopping, _ended;

        private Reader(SafeFileHandle file, nint usb, byte pipe, int packet, InputDevice keyboard, string instance, Session session)
        {
            (_file, _usb, _pipe, _session, Keyboard, Instance) = (file, usb, pipe, session, keyboard, instance);
            _thread = new Thread(() => Run(packet)) { IsBackground = true, Name = keyboard.Name, Priority = ThreadPriority.AboveNormal };
            _thread.Start();
        }

        public InputDevice Keyboard { get; }
        public string Instance { get; }
        public bool Ended => _ended;

        public static Reader? Open(string path, Session session)
        {
            var instance = DeviceInfo.InstanceOf(path);
            if (instance is null || DeviceInfo.DescribeUsb(instance) is not { } keyboard) return null;
            var file = CreateFile(path, GENERIC_READ | GENERIC_WRITE, FILE_SHARE_READ | FILE_SHARE_WRITE, 0,
                OPEN_EXISTING, FILE_FLAG_OVERLAPPED, 0);
            if (file.IsInvalid) return null;
            if (!WinUsb_Initialize(file, out var usb))
            {
                file.Dispose();
                return null;
            }
            if (Prepare(usb) is { } pipe) return new Reader(file, usb, pipe.PipeId, pipe.MaximumPacketSize, keyboard, instance, session);
            WinUsb_Free(usb);
            file.Dispose();
            return null;
        }

        /// <summary>Puts the keyboard in boot protocol and finds the pipe its keys arrive on.</summary>
        private static WINUSB_PIPE_INFORMATION? Prepare(nint usb)
        {
            if (!WinUsb_QueryInterfaceSettings(usb, 0, out var settings)) return null;
            var setProtocol = new WINUSB_SETUP_PACKET { RequestType = 0x21, Request = 0x0B, Value = 0, Index = settings.InterfaceNumber };
            // A few keyboards refuse this because boot protocol is all they speak, which is just as good.
            WinUsb_ControlTransfer(usb, setProtocol, 0, 0, out _, 0);
            for (byte i = 0; i < settings.NumEndpoints; i++)
                if (WinUsb_QueryPipe(usb, 0, i, out var pipe) && pipe.PipeType == UsbdPipeTypeInterrupt && (pipe.PipeId & 0x80) != 0)
                    return pipe;
            return null;
        }

        private void Run(int packet)
        {
            _session.KeyboardFound(Keyboard.Id);
            var decoder = new BootKeyboard();
            var buffer = new byte[Math.Max(packet, BootKeyboard.ReportLength)];
            while (!_stopping && WinUsb_ReadPipe(_usb, _pipe, buffer, (uint)buffer.Length, out var length, 0))
                foreach (var (key, down) in decoder.Read(buffer.AsSpan(0, (int)length)))
                    _session.Key(Keyboard, key, down, mayJoin: true, taken: true); // it can't type, so every key is meant for a game
            lock (_file)
            {
                _ended = true;
                WinUsb_Free(_usb);
                _file.Dispose();
            }
            _session.KeyboardLost(Keyboard.Id);
        }

        public void Dispose()
        {
            _stopping = true;
            // Repeated, because an abort just before a read starts would miss it.
            do
            {
                lock (_file)
                    if (!_ended) WinUsb_AbortPipe(_usb, _pipe);
            } while (!_thread.Join(20));
        }
    }

    private const uint GENERIC_READ = 0x80000000, GENERIC_WRITE = 0x40000000, FILE_SHARE_READ = 1, FILE_SHARE_WRITE = 2;
    private const uint OPEN_EXISTING = 3, FILE_FLAG_OVERLAPPED = 0x40000000;
    private const int UsbdPipeTypeInterrupt = 3;

    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    public struct USB_INTERFACE_DESCRIPTOR
    {
        public byte Length, DescriptorType, InterfaceNumber, AlternateSetting, NumEndpoints, Class, SubClass, Protocol, Name;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct WINUSB_PIPE_INFORMATION
    {
        public int PipeType;
        public byte PipeId;
        public ushort MaximumPacketSize;
        public byte Interval;
    }

    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    public struct WINUSB_SETUP_PACKET
    {
        public byte RequestType, Request;
        public ushort Value, Index, Length;
    }

    [DllImport("kernel32")] private static extern bool Beep(uint frequency, uint milliseconds);
    [DllImport("kernel32", EntryPoint = "CreateFileW", CharSet = CharSet.Unicode)]
    private static extern SafeFileHandle CreateFile(string path, uint access, uint share, nint security, uint disposition, uint flags, nint template);
    [DllImport("winusb")] private static extern bool WinUsb_Initialize(SafeFileHandle file, out nint usb);
    [DllImport("winusb")] private static extern bool WinUsb_Free(nint usb);
    [DllImport("winusb")] private static extern bool WinUsb_QueryInterfaceSettings(nint usb, byte alternate, out USB_INTERFACE_DESCRIPTOR settings);
    [DllImport("winusb")] private static extern bool WinUsb_QueryPipe(nint usb, byte alternate, byte index, out WINUSB_PIPE_INFORMATION pipe);
    [DllImport("winusb")] private static extern bool WinUsb_ControlTransfer(nint usb, WINUSB_SETUP_PACKET setup, nint buffer, uint length, out uint sent, nint overlapped);
    [DllImport("winusb")] private static extern bool WinUsb_ReadPipe(nint usb, byte pipe, [Out] byte[] buffer, uint length, out uint read, nint overlapped);
    [DllImport("winusb")] private static extern bool WinUsb_AbortPipe(nint usb, byte pipe);
}
