using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using CouchKeys.App;
using CouchKeys.Core;

[assembly: AvaloniaTestApplication(typeof(CouchKeys.Tests.HeadlessApp))]

namespace CouchKeys.Tests;

public static class HeadlessApp
{
    public static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<CouchKeysApp>()
        .UseSkia().WithInterFont().UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false });
}

/// <summary>Drives the real window with fake keyboards and pads. Set COUCHKEYS_SHOTS to a folder to keep screenshots.</summary>
public sealed class WindowTests
{
    private static readonly InputDevice Red = new("red", "Logitech K380"), Blue = new("blue", "Keychron K3");
    private readonly Session _session = new(new FakePads(), new FakeStore());

    private sealed class FakeControllerOnly : IControllerOnly
    {
        public ControllerOnlyState State = ControllerOnlyState.Off;
        public string? Problem;
        public event Action? Changed;
        public ControllerOnlyState StateOf(string id) => id == "red" ? State : ControllerOnlyState.Unavailable;
        public Task Set(string id, bool on)
        {
            if (Problem is not null) throw new InvalidOperationException(Problem);
            State = on ? ControllerOnlyState.On : ControllerOnlyState.Off;
            Changed?.Invoke();
            return Task.CompletedTask;
        }
    }

    private MainWindow Open(bool driver = true, Func<Task>? install = null, IControllerOnly? only = null)
    {
        var window = new MainWindow(_session, driver, install ?? (() => Task.CompletedTask), only);
        window.Show();
        return window;
    }

    private static string[] Texts(Window window)
    {
        Dispatcher.UIThread.RunJobs();
        return window.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible)
            .Select(t => t.Text ?? "").ToArray();
    }

    private static void Click(Window window, string text)
    {
        Dispatcher.UIThread.RunJobs();
        var button = window.GetVisualDescendants().OfType<Button>()
            .First(b => b.IsEffectivelyVisible && b.Content as string == text);
        var at = button.TranslatePoint(new Point(button.Bounds.Width / 2, button.Bounds.Height / 2), window)!.Value;
        window.MouseMove(at);
        window.MouseDown(at, MouseButton.Left);
        window.MouseUp(at, MouseButton.Left);
        window.MouseMove(new Point(1, 1));
        Dispatcher.UIThread.RunJobs();
    }

    private static void Shot(Window window, string name)
    {
        if (Environment.GetEnvironmentVariable("COUCHKEYS_SHOTS") is not { } folder) return;
        Dispatcher.UIThread.RunJobs();
        window.CaptureRenderedFrame()!.Save(Path.Combine(folder, name + ".png"));
    }

    private void Tap(InputDevice keyboard, int key)
    {
        _session.Key(keyboard, key, true, true);
        _session.Key(keyboard, key, false, true);
    }

    [AvaloniaFact]
    public void Pressing_a_key_fills_the_next_slot()
    {
        var window = Open();
        Assert.Contains("Press any key on a keyboard to join.", Texts(window));
        Shot(window, "1-empty");
        Tap(Red, Keys.Space);
        Tap(Blue, Keys.Space);
        _session.Key(Red, Keys.W, true, true);
        _session.Key(Red, Keys.D, true, true);
        _session.Key(Red, Keys.K, true, true);
        _session.KeyboardLost("blue");
        var texts = Texts(window);
        Assert.Contains("Logitech K380", texts);
        Assert.Contains("Keyboard is asleep or off. Press a key to wake it.", texts);
        Shot(window, "2-playing");
        window.Close();
    }

    [AvaloniaFact]
    public void A_key_can_be_changed_with_one_click_and_one_press()
    {
        var window = Open();
        Tap(Red, Keys.Space);
        Click(window, "Change keys");
        Click(window, "L");
        Assert.Contains("Press the new key on Logitech K380.", Texts(window));
        Shot(window, "3-editing");
        Tap(Red, Keys.Z);
        Assert.Equal([Keys.Z], _session.Players[0]!.Layout.KeysFor(PadControl.B));
        Click(window, "Second player");
        Shot(window, "7-second");
        Click(window, "Racing");
        Assert.Equal("Racing", _session.Players[0]!.Layout.Name);
        Click(window, "Done");
        Assert.Contains("Racing layout", Texts(window));
        Click(window, "Remove player");
        Assert.Null(_session.Players[0]);
        window.Close();
    }

    [AvaloniaFact]
    public void A_mouse_is_added_and_mapped_from_the_window()
    {
        var mouse = new InputDevice("m", "MX Anywhere 3");
        var window = Open();
        Tap(Red, Keys.Space);
        _session.MouseButton(mouse, Keys.MouseLeft, true);
        Click(window, "Add mouse");
        Assert.Contains("Logitech K380  +  MX Anywhere 3", Texts(window));
        Shot(window, "5-mouse");
        Click(window, "Change keys");
        Click(window, "Faster");
        Assert.Contains("Mouse speed 6", Texts(window));
        Click(window, "L"); // the B button
        Shot(window, "6-mouse-editing");
        window.MouseDown(new Point(500, 660), MouseButton.Left);
        window.MouseUp(new Point(500, 660), MouseButton.Left);
        Assert.Equal([Keys.L, Keys.MouseLeft], _session.Players[0]!.Layout.KeysFor(PadControl.B).Order());
        window.Close();
    }

    [AvaloniaFact]
    public void A_usb_keyboard_can_become_controller_only_and_be_given_back()
    {
        var only = new FakeControllerOnly { Problem = "Press a key on another keyboard first." };
        var window = Open(only: only);
        Tap(Blue, Keys.Space);
        Assert.DoesNotContain("Controller-only", Texts(window)); // Bluetooth
        Tap(Red, Keys.Space);
        Click(window, "Controller-only");
        Assert.Contains("Press a key on another keyboard first.", Texts(window));
        only.Problem = null;
        Click(window, "Controller-only");
        Assert.Contains("Standard layout. Controller-only: it can't type.", Texts(window));
        Shot(window, "8-only");
        Click(window, "Give back");
        Assert.Contains("Controller-only", Texts(window));
        window.Close();
    }

    [AvaloniaFact]
    public void Hiding_keys_puts_a_window_in_front_until_Esc()
    {
        var window = Open();
        Tap(Red, Keys.Space);
        Click(window, "Hide keys from game");
        Assert.Equal(WindowState.Minimized, window.WindowState);
        var shield = Shield.Current!;
        shield.KeyPressQwerty(PhysicalKey.W, RawInputModifiers.None);
        Assert.True(shield.IsVisible);
        shield.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None);
        Assert.Null(Shield.Current);
        Assert.Equal(WindowState.Normal, window.WindowState);
        window.Close();
    }

    [AvaloniaFact]
    public void Player_keys_never_press_buttons_in_the_window()
    {
        var window = Open();
        Tap(Red, Keys.Space);
        Click(window, "Pause controllers");
        window.KeyPressQwerty(PhysicalKey.Space, RawInputModifiers.None);
        window.KeyReleaseQwerty(PhysicalKey.Space, RawInputModifiers.None);
        Dispatcher.UIThread.RunJobs();
        Assert.True(_session.Paused);
        window.Close();
    }

    [AvaloniaFact]
    public void Driver_setup_reports_failure_then_succeeds()
    {
        var fail = true;
        var window = Open(driver: false, () => fail ? throw new InvalidOperationException("No internet.") : Task.CompletedTask);
        Shot(window, "4-setup");
        Click(window, "Install driver");
        Assert.Contains("No internet.", Texts(window));
        fail = false;
        Click(window, "Install driver");
        Assert.True(window.DriverReady);
        Assert.Contains("Press any key on a keyboard to join.", Texts(window));
        window.Close();
    }
}
