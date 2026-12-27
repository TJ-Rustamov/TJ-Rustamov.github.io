using System.Runtime.Versioning;
using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Styling;
using Avalonia.Themes.Fluent;
using CouchKeys.App.Windows;
using CouchKeys.Core;

namespace CouchKeys.App;

public static class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
        if (!OperatingSystem.IsWindows())
        {
            Console.Error.WriteLine("CouchKeys needs Windows 10 or 11.");
            return 1;
        }
        if (args is [DriverSwap.TakeArgument or DriverSwap.GiveBackArgument, var usb]) return DriverSwap.Run(args[0], usb);
        if (args is [DriverSwap.BorrowArgument, var borrowed, var app, var name] && int.TryParse(app, out var appId))
            return DriverSwap.RunBorrow(borrowed, appId, name);
        // A second copy would give every keyboard a second controller.
        using var single = new Mutex(true, "CouchKeys.SingleInstance", out var first);
        return first ? BuildAvaloniaApp().StartWithClassicDesktopLifetime(args) : 0;
    }

    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure<CouchKeysApp>().UsePlatformDetect().WithInterFont();
}

public sealed class CouchKeysApp : Application
{
    public override void Initialize()
    {
        RequestedThemeVariant = ThemeVariant.Dark;
        Styles.Add(new FluentTheme());
        Styles.Add(Look.Styles());
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (OperatingSystem.IsWindows() && ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
            Start(desktop);
        base.OnFrameworkInitializationCompleted();
    }

    [SupportedOSPlatform("windows")]
    private static void Start(IClassicDesktopStyleApplicationLifetime desktop)
    {
        var folder = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "CouchKeys");
        var pads = new ViGEmPads();
        var session = new Session(pads, new ProfileStore(Path.Combine(folder, "profiles.json"), oldPath: Path.Combine(folder, "keyboards.json")));
        var listener = new InputListener(session);
        var taken = new TakenKeyboards(session, listener);
        var popups = new ShortcutPopups();

        var window = new MainWindow(session, ViGEmPads.DriverInstalled(), DriverSetup.Install, taken);
        window.Activated += (_, _) => listener.MayJoin = window.DriverReady;
        window.Deactivated += (_, _) => listener.MayJoin = false;
        window.DriverBecameReady += () => listener.MayJoin = window.IsActive;
        window.BlockWindowsKeyChanged += block => listener.BlockWindowsKey = block;
        desktop.MainWindow = window;
        desktop.Exit += (_, _) =>
        {
            taken.Dispose();
            listener.Dispose();
            session.Dispose();
            pads.Dispose();
            popups.Dispose();
        };
    }
}
