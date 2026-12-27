using System.Diagnostics;
using System.Runtime.Versioning;
using System.Security.Cryptography;
using CouchKeys.Core;
using Nefarius.ViGEm.Client;
using Nefarius.ViGEm.Client.Exceptions;
using Nefarius.ViGEm.Client.Targets;
using Nefarius.ViGEm.Client.Targets.Xbox360;

namespace CouchKeys.App.Windows;

/// <summary>Virtual Xbox 360 controllers, through the ViGEmBus driver.</summary>
[SupportedOSPlatform("windows")]
public sealed class ViGEmPads : IPadFactory, IDisposable
{
    private ViGEmClient? _client;

    public static bool DriverInstalled()
    {
        try
        {
            using var client = new ViGEmClient();
            return true;
        }
        catch (VigemBusNotFoundException)
        {
            return false;
        }
    }

    public IVirtualPad Connect()
    {
        _client ??= new ViGEmClient();
        var pad = _client.CreateXbox360Controller();
        pad.AutoSubmitReport = false;
        pad.Connect();
        return new Pad(pad);
    }

    public void Dispose() => _client?.Dispose();

    private sealed class Pad(IXbox360Controller pad) : IVirtualPad
    {
        private static readonly (PadControl Control, Xbox360Button Button)[] Buttons =
        [
            (PadControl.A, Xbox360Button.A), (PadControl.B, Xbox360Button.B),
            (PadControl.X, Xbox360Button.X), (PadControl.Y, Xbox360Button.Y),
            (PadControl.LB, Xbox360Button.LeftShoulder), (PadControl.RB, Xbox360Button.RightShoulder),
            (PadControl.LeftClick, Xbox360Button.LeftThumb), (PadControl.RightClick, Xbox360Button.RightThumb),
            (PadControl.DpadUp, Xbox360Button.Up), (PadControl.DpadDown, Xbox360Button.Down),
            (PadControl.DpadLeft, Xbox360Button.Left), (PadControl.DpadRight, Xbox360Button.Right),
            (PadControl.Back, Xbox360Button.Back), (PadControl.Start, Xbox360Button.Start),
            (PadControl.Guide, Xbox360Button.Guide),
        ];

        public void Submit(PadState state)
        {
            foreach (var (control, button) in Buttons) pad.SetButtonState(button, state.Has(control));
            pad.SetSliderValue(Xbox360Slider.LeftTrigger, state.Has(PadControl.LT) ? byte.MaxValue : (byte)0);
            pad.SetSliderValue(Xbox360Slider.RightTrigger, state.Has(PadControl.RT) ? byte.MaxValue : (byte)0);
            pad.SetAxisValue(Xbox360Axis.LeftThumbX, Axis(state.LeftX));
            pad.SetAxisValue(Xbox360Axis.LeftThumbY, Axis(state.LeftY));
            pad.SetAxisValue(Xbox360Axis.RightThumbX, Axis(state.RightX));
            pad.SetAxisValue(Xbox360Axis.RightThumbY, Axis(state.RightY));
            pad.SubmitReport();
        }

        public void Dispose() => pad.Disconnect();

        private static short Axis(float value) => (short)(value * short.MaxValue);
    }
}

/// <summary>Downloads the official driver installer, checks it, and runs it.</summary>
[SupportedOSPlatform("windows")]
public static class DriverSetup
{
    private const string Url =
        "https://github.com/nefarius/ViGEmBus/releases/download/v1.22.0/ViGEmBus_1.22.0_x64_x86_arm64.exe";
    private const string Sha256 = "89220A7865076B342892F98865F3499FB7C4CFD673159E89D352C360FD014C6A";

    public static async Task Install()
    {
        using var http = new HttpClient();
        var installer = await http.GetByteArrayAsync(Url);
        if (Convert.ToHexString(SHA256.HashData(installer)) != Sha256)
            throw new InvalidDataException("The driver download was damaged. Try again.");

        var folder = Directory.CreateTempSubdirectory("CouchKeys");
        try
        {
            var path = Path.Combine(folder.FullName, "ViGEmBus.exe");
            await File.WriteAllBytesAsync(path, installer);
            using var process = Process.Start(new ProcessStartInfo(path, "/exenoui /qn /norestart")
            {
                UseShellExecute = true,
                Verb = "runas",
            }) ?? throw new InvalidOperationException("Windows did not start the driver installer.");
            await process.WaitForExitAsync();
            // 3010 and 1641 mean "installed, restart needed".
            if (process.ExitCode is 3010 or 1641)
                throw new InvalidOperationException("The driver is installed. Restart your PC to finish.");
            if (process.ExitCode != 0)
                throw new InvalidOperationException($"The driver installer failed (code {process.ExitCode}).");
        }
        finally
        {
            try { folder.Delete(recursive: true); }
            catch (IOException) { } // still in use; Windows clears its temp folder itself
            catch (UnauthorizedAccessException) { }
        }
    }
}
