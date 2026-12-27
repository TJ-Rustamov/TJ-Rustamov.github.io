using System.Diagnostics;
using System.Runtime.Versioning;

namespace CouchKeys.App.Windows;

/// <summary>
/// A keyboard that is taken only while the app runs. An elevated copy of the app stays in the background, so Windows asks
/// for permission once. It switches the keyboard when asked, and gives it back when the app closes or crashes.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class BorrowedKeyboard : IDisposable
{
    private readonly Process _helper;
    private readonly EventWaitHandle _done, _switch, _quit;

    private BorrowedKeyboard(string name, Func<string, Process> start)
    {
        _done = new EventWaitHandle(false, EventResetMode.AutoReset, name + ".done");
        _switch = new EventWaitHandle(false, EventResetMode.AutoReset, name + ".switch");
        _quit = new EventWaitHandle(false, EventResetMode.ManualReset, name + ".quit");
        try { _helper = start(name); }
        catch
        {
            CloseEvents();
            throw;
        }
    }

    /// <summary>Whether the app has the keyboard now, rather than Windows.</summary>
    public bool Held { get; private set; }

    /// <summary>Whether the copy that switches it is still there.</summary>
    public bool Active => !_helper.HasExited;

    public static Task<BorrowedKeyboard> Take(string instance) =>
        Take(name => DriverSwap.StartElevated(DriverSwap.BorrowArgument, instance, Environment.ProcessId.ToString(), name));

    public static async Task<BorrowedKeyboard> Take(Func<string, Process> start)
    {
        var keyboard = new BorrowedKeyboard($"CouchKeys.{Guid.NewGuid():N}", start);
        try { await keyboard.Finish(); }
        catch
        {
            keyboard.Dispose();
            throw;
        }
        return keyboard;
    }

    /// <summary>Takes it again, or gives it back.</summary>
    public Task Switch()
    {
        _switch.Set();
        return Finish();
    }

    private async Task Finish()
    {
        while (!_done.WaitOne(0))
        {
            if (_helper.HasExited)
            {
                Held = false;
                DriverSwap.ThrowIfFailed(_helper.ExitCode);
                throw new InvalidOperationException("Windows did not switch that keyboard.");
            }
            await Task.Delay(50);
        }
        Held = !Held;
    }

    public void Dispose()
    {
        _quit.Set();
        _helper.WaitForExit(5000); // so it is done before Windows shuts down
        _helper.Dispose();
        CloseEvents();
    }

    private void CloseEvents()
    {
        _done.Dispose();
        _switch.Dispose();
        _quit.Dispose();
    }
}
