using System.Diagnostics;
using System.Runtime.Versioning;

namespace CouchKeys.App.Windows;

/// <summary>
/// The PC's last typing keyboard, taken only while the app runs. An elevated copy of the app stays in the background and
/// gives it back when asked, and also when the app closes or crashes.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class BorrowedKeyboard : IDisposable
{
    private readonly Process _helper;
    private readonly EventWaitHandle _return;

    private BorrowedKeyboard(string instance, Process helper, EventWaitHandle giveBack) =>
        (Instance, _helper, _return) = (instance, helper, giveBack);

    public string Instance { get; }

    /// <summary>Whether the copy that will give it back is still there.</summary>
    public bool Active => !_helper.HasExited;

    public static Task<BorrowedKeyboard> Take(string instance) =>
        Take(instance, name => DriverSwap.StartElevated(
            DriverSwap.BorrowArgument, instance, Environment.ProcessId.ToString(), name));

    public static async Task<BorrowedKeyboard> Take(string instance, Func<string, Process> start)
    {
        var name = $"CouchKeys.{Guid.NewGuid():N}";
        using var taken = new EventWaitHandle(false, EventResetMode.ManualReset, name + ".taken");
        var giveBack = new EventWaitHandle(false, EventResetMode.ManualReset, name + ".return");
        Process? helper = null;
        try
        {
            helper = start(name);
            while (!taken.WaitOne(0))
            {
                if (helper.HasExited)
                {
                    DriverSwap.ThrowIfFailed(helper.ExitCode);
                    throw new InvalidOperationException("Windows did not switch that keyboard.");
                }
                await Task.Delay(50);
            }
            return new BorrowedKeyboard(instance, helper, giveBack);
        }
        catch
        {
            helper?.Dispose();
            giveBack.Dispose();
            throw;
        }
    }

    public async Task GiveBack()
    {
        _return.Set();
        await _helper.WaitForExitAsync();
        DriverSwap.ThrowIfFailed(_helper.ExitCode);
    }

    public void Dispose()
    {
        _return.Set();
        _helper.WaitForExit(5000); // so it is done before Windows shuts down
        _helper.Dispose();
        _return.Dispose();
    }
}
