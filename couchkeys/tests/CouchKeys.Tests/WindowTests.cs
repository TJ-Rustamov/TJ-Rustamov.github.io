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
        public bool Borrowed;
        public bool IsBorrowed(string id) => Borrowed && State == ControllerOnlyState.On && id == "red";
        public Task SwitchByKey(string id)
        {
            Borrowed = true;
            return Set(id, State != ControllerOnlyState.On);
        }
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

    /// <summary>Opens the first (top) or a later drop-down and picks an item, with the mouse.</summary>
    private static void Pick(Window window, string item, int dropDown = 0)
    {
        Dispatcher.UIThread.RunJobs();
        var box = window.GetVisualDescendants().OfType<ComboBox>().Where(b => b.IsEffectivelyVisible).ElementAt(dropDown);
        var at = box.TranslatePoint(new Point(20, box.Bounds.Height / 2), window)!.Value;
        window.MouseDown(at, MouseButton.Left);
        window.MouseUp(at, MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
        Assert.True(box.IsDropDownOpen);
        if (dropDown == 0) Shot(window, "9-open");
        var choice = (Control)box.ContainerFromItem(item)!;
        var root = (TopLevel)choice.GetVisualRoot()!;
        var spot = choice.TranslatePoint(new Point(10, choice.Bounds.Height / 2), root)!.Value;
        root.MouseDown(spot, MouseButton.Left);
        root.MouseUp(spot, MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
        Assert.False(box.IsDropDownOpen);
    }

    private Layout LayoutOf(string profile) => _session.Profiles.Single(p => p.Name == profile).Layout;

    [AvaloniaFact]
    public void A_key_can_be_changed_with_one_click_and_one_press()
    {
        var window = Open();
        Tap(Red, Keys.Space);
        Click(window, "Edit");
        Click(window, "L");
        Assert.Contains("Press the new key on any keyboard.", Texts(window));
        Shot(window, "3-editing");
        Tap(Red, Keys.Z);
        Assert.Equal([Keys.Z], LayoutOf("Standard").KeysFor(PadControl.B));
        Click(window, "Save and close");
        Assert.DoesNotContain("Left stick", Texts(window));
        Click(window, "Remove player");
        Assert.Null(_session.Players[0]);
        window.Close();
    }

    [AvaloniaFact]
    public void The_top_drop_down_switches_everyone_and_a_card_switches_one_player()
    {
        var window = Open();
        Tap(Red, Keys.Space);
        Tap(Blue, Keys.Space);
        Pick(window, "Blur");
        Assert.All(_session.Players.Take(2), p => Assert.Equal("Blur", p!.Profile));
        Pick(window, "WRC", dropDown: 2);
        Assert.Equal(["Blur", "WRC"], _session.Players.Take(2).Select(p => p!.Profile));
        Assert.Contains("Different profiles", Texts(window));
        Shot(window, "10-different");
        Pick(window, "Blur"); // the current one again brings everybody back
        Assert.All(_session.Players.Take(2), p => Assert.Equal("Blur", p!.Profile));
        window.Close();
    }

    [AvaloniaFact]
    public void A_new_profile_is_named_by_typing_and_can_be_deleted()
    {
        var window = Open();
        Tap(Red, Keys.Space);
        Pick(window, "Blur");
        Pick(window, "+ New profile");
        Assert.Equal("New profile", _session.Players[0]!.Profile);
        _session.Key(Blue, Keys.D, true, true); // typing must not add a player
        window.KeyPressQwerty(PhysicalKey.D, RawInputModifiers.None);
        window.KeyTextInput("Dirt 5");
        Shot(window, "11-naming");
        window.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);
        Texts(window);
        Assert.Equal("Dirt 5", _session.CurrentProfile);
        Assert.Null(_session.Players[1]);
        Tap(Blue, Keys.D); // typing is over
        Assert.NotNull(_session.Players[1]);
        Click(window, "Delete");
        Assert.Contains(_session.Profiles, p => p.Name == "Dirt 5");
        Click(window, "Really delete?");
        Assert.DoesNotContain(_session.Profiles, p => p.Name == "Dirt 5");
        window.Close();
    }

    [AvaloniaFact]
    public void A_name_is_kept_by_clicking_save_and_a_taken_name_is_refused()
    {
        var window = Open();
        void Rename(string to)
        {
            Click(window, "Edit");
            var box = window.GetVisualDescendants().OfType<TextBox>().Single(b => b.IsEffectivelyVisible);
            var at = box.TranslatePoint(new Point(20, 15), window)!.Value;
            window.MouseDown(at, MouseButton.Left);
            window.MouseUp(at, MouseButton.Left);
            box.SelectAll();
            window.KeyTextInput(to);
            Click(window, "Save and close");
        }
        Rename("My game");
        Assert.Equal("My game", _session.CurrentProfile);
        Assert.DoesNotContain("Left stick", Texts(window));
        Rename("wrc");
        Assert.Equal("My game", _session.CurrentProfile);
        Assert.Contains("There is already a profile called wrc.", Texts(window));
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
        Click(window, "Edit");
        Click(window, "Faster");
        Assert.Contains("Mouse speed 6", Texts(window));
        Click(window, "L"); // the B button
        Shot(window, "6-mouse-editing");
        window.MouseDown(new Point(500, 690), MouseButton.Left);
        window.MouseUp(new Point(500, 690), MouseButton.Left);
        Assert.Equal([Keys.L, Keys.MouseLeft], LayoutOf("Standard").KeysFor(PadControl.B).Order());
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
        Assert.Contains("Controller-only: it can't type.", Texts(window));
        Shot(window, "8-only");
        Click(window, "Give back");
        Assert.Contains("Controller-only", Texts(window));
        window.Close();
    }

    [AvaloniaFact]
    public void A_second_normal_keyboard_gets_a_warning_until_it_is_controller_only()
    {
        const string warning = "These keys may also move player 1. Click Controller-only.";
        var window = Open(only: new FakeControllerOnly());
        Tap(Blue, Keys.Space);
        Assert.DoesNotContain(warning, Texts(window));
        Tap(Red, Keys.Space);
        Assert.Contains(warning, Texts(window));
        Shot(window, "12-warning");
        Click(window, "Controller-only");
        Assert.DoesNotContain(warning, Texts(window));
        Assert.Contains("The game may also use its own keys here.", Texts(window)); // the one left, a Bluetooth one
        window.Close();
    }

    [AvaloniaFact]
    public void The_last_typing_keyboard_says_it_comes_back()
    {
        var window = Open(only: new FakeControllerOnly { Borrowed = true });
        Tap(Red, Keys.Space);
        void Shortcut()
        {
            foreach (var down in new[] { true, false })
                foreach (var key in new[] { Keys.LeftCtrl, Keys.F1 }) _session.Key(Red, key, down, true);
        }
        Shortcut();
        Assert.Contains("Controller-only. Ctrl+F1 to type again.", Texts(window));
        Shot(window, "14-borrowed");
        Shortcut();
        Assert.DoesNotContain("Controller-only. Ctrl+F1 to type again.", Texts(window));
        window.Close();
    }

    [AvaloniaFact]
    public void One_player_can_get_their_own_keys()
    {
        var window = Open();
        Tap(Red, Keys.Space);
        Tap(Blue, Keys.Space);
        Texts(window);
        var edit = window.GetVisualDescendants().OfType<Button>().Where(b => b.IsEffectivelyVisible && b.Content as string == "Edit").ElementAt(1);
        var at = edit.TranslatePoint(new Point(10, 10), window)!.Value;
        window.MouseDown(at, MouseButton.Left);
        window.MouseUp(at, MouseButton.Left);
        Assert.Contains("Click a key to change it. Changes are saved for all 2 players using this profile.", Texts(window));
        Shot(window, "15-split");
        Click(window, "Change only player 1");
        Assert.DoesNotContain("Change only player 1", Texts(window));
        Assert.Equal(["Standard - player 1", "Standard"], _session.Players.Take(2).Select(p => p!.Profile));
        _session.Capture("Standard - player 1", PadControl.B);
        Tap(Red, Keys.Z);
        Assert.Equal([Keys.Z], LayoutOf("Standard - player 1").KeysFor(PadControl.B));
        Assert.DoesNotContain(Keys.Z, LayoutOf("Standard").KeysFor(PadControl.B));
        window.Close();
    }

    [AvaloniaFact]
    public void Menu_arrows_can_be_switched_in_the_editor()
    {
        var window = Open();
        Pick(window, "Blur");
        Click(window, "Edit");
        var box = window.GetVisualDescendants().OfType<CheckBox>().First(b => b.IsEffectivelyVisible && $"{b.Content}".StartsWith("Normal menu"));
        Assert.True(box.IsChecked);
        Shot(window, "13-arrows");
        var at = box.TranslatePoint(new Point(10, box.Bounds.Height / 2), window)!.Value;
        window.MouseDown(at, MouseButton.Left);
        window.MouseUp(at, MouseButton.Left);
        Texts(window);
        Assert.False(_session.Profiles.Single(p => p.Name == "Blur").MenuKeys);
        Assert.False(box.IsChecked);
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
