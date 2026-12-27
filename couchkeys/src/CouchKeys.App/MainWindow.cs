using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using CouchKeys.Core;

namespace CouchKeys.App;

public sealed class MainWindow : Window
{
    private readonly Session _session;
    private readonly Func<Task> _installDriver;
    private readonly PlayerCard[] _cards;
    private readonly KeyEditor _editor;
    private readonly ProfilePicker _profile;
    private readonly IControllerOnly? _controllerOnly;
    private readonly Border _banner;
    private readonly TextBlock _bannerText = Look.Label("", 15, Look.Room, FontWeight.SemiBold);
    private readonly Button _install, _pause, _hide;
    private int _refreshQueued;
    private string? _setupProblem;
    private string? _keyboardProblem;
    private bool _installing, _switching;

    public MainWindow(Session session, bool driverReady, Func<Task> installDriver, IControllerOnly? controllerOnly = null)
    {
        _session = session;
        _installDriver = installDriver;
        _controllerOnly = controllerOnly;
        DriverReady = driverReady;

        Title = "CouchKeys";
        Width = 1040;
        Height = 800;
        MinWidth = 940;
        MinHeight = 600;
        Background = Look.Room;

        _pause = Look.Button("", () => _session.SetPaused(!_session.Paused));
        _hide = Look.Button("Hide keys from game", HideKeys);
        ToolTip.SetTip(_hide, "Use this when the game treats a player's keys as someone else's.");
        var block = new CheckBox { Content = "Block Windows key while playing", IsChecked = true, Focusable = false, Foreground = Look.Muted };
        block.IsCheckedChanged += (_, _) => BlockWindowsKeyChanged?.Invoke(block.IsChecked == true);
        var tools = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 18, Children = { _hide, _pause } };
        DockPanel.SetDock(tools, Dock.Right);
        _profile = new ProfilePicker(200, ChooseForEveryone, () => CreateProfile(null)) { PlaceholderText = "Different profiles" };
        ToolTip.SetTip(_profile, "The game you are playing. This changes everybody's keys.");
        var profileLabel = Look.Label("Profile", 14, Look.Muted);
        profileLabel.VerticalAlignment = VerticalAlignment.Center;
        var name = Look.Label("CouchKeys", 26, weight: FontWeight.Bold);
        name.Margin = new Thickness(0, 0, 18, 0);
        var header = new DockPanel
        {
            Children =
            {
                tools,
                new StackPanel
                {
                    Orientation = Orientation.Horizontal, Spacing = 10,
                    Children = { name, profileLabel, _profile, Look.Button("Edit", () => _editor!.Open(_session.CurrentProfile)) },
                },
            },
        };

        _install = new Button { Content = "Install driver" };
        _install.Click += async (_, _) => await Install();
        DockPanel.SetDock(_install, Dock.Right);
        _bannerText.VerticalAlignment = VerticalAlignment.Center;
        _banner = new Border
        {
            Background = Look.Players[1], CornerRadius = new CornerRadius(10), Padding = new Thickness(18, 12),
            Child = new DockPanel { Children = { _install, _bannerText } },
        };

        var grid = new Grid { ColumnDefinitions = new("*,*"), RowDefinitions = new("*,*"), ColumnSpacing = 16, RowSpacing = 16 };
        _cards = new PlayerCard[Session.MaxPlayers];
        for (var i = 0; i < _cards.Length; i++)
        {
            var index = i;
            _cards[i] = new PlayerCard(i + 1, choice => _session.UseFor(index + 1, choice), () => CreateProfile(index + 1), () => Edit(index), () => ToggleMouse(index + 1),
                async () => await ToggleControllerOnly(index), () => _session.Remove(index + 1));
            Grid.SetColumn(_cards[i], i % 2);
            Grid.SetRow(_cards[i], i / 2);
            grid.Children.Add(_cards[i]);
        }
        _editor = new KeyEditor(session);
        Grid.SetColumnSpan(_editor, 2);
        Grid.SetRowSpan(_editor, 2);
        grid.Children.Add(_editor);

        var tip = Look.Label("To give a player a mouse, click Add mouse with that mouse. If one player's keys also move another player, " +
            "click Controller-only on their card, or press Ctrl+F1 on your own keyboard to switch it back and forth. " +
            "No such button there? Set the game to windowed and use Hide keys from game.", 13, Look.Muted);

        var root = new Grid { RowDefinitions = new("Auto,Auto,*,Auto"), RowSpacing = 16, Margin = new Thickness(28, 22) };
        DockPanel.SetDock(block, Dock.Right);
        block.VerticalAlignment = VerticalAlignment.Top;
        tip.Margin = new Thickness(0, 6, 24, 0);
        var footer = new DockPanel { Children = { block, tip } };
        Control[] rows = [header, _banner, grid, footer];
        for (var i = 0; i < rows.Length; i++)
        {
            Grid.SetRow(rows[i], i);
            root.Children.Add(rows[i]);
        }
        Content = root;

        // Players press keys while this window is in front; none of them should click buttons or scroll.
        AddHandler(KeyDownEvent, Swallow, RoutingStrategies.Tunnel);
        AddHandler(KeyUpEvent, Swallow, RoutingStrategies.Tunnel);
        AddHandler(PointerPressedEvent, (_, e) =>
        {
            if (!_editor.IsTypingIn(e.Source)) _editor.StopTyping();
        }, RoutingStrategies.Tunnel);
        Deactivated += (_, _) =>
        {
            _editor.StopTyping();
            _editor.CancelCapture();
        };
        _session.Changed += QueueRefresh;
        _session.SwitchPressed += OnSwitchPressed;
        if (_controllerOnly is not null) _controllerOnly.Changed += QueueRefresh;
        Closed += (_, _) =>
        {
            _session.Changed -= QueueRefresh;
            _session.SwitchPressed -= OnSwitchPressed;
            if (_controllerOnly is not null) _controllerOnly.Changed -= QueueRefresh;
        };
        Refresh();
    }

    public bool DriverReady { get; private set; }
    public event Action? DriverBecameReady;
    public event Action<bool>? BlockWindowsKeyChanged;

    private void Swallow(object? sender, KeyEventArgs e) =>
        e.Handled = !(e.Key == Key.F4 && e.KeyModifiers.HasFlag(KeyModifiers.Alt)) && !_editor.IsTypingIn(e.Source);

    private void Edit(int index)
    {
        if (_session.Players[index] is { } player) _editor.Open(player.Profile, number: index + 1);
    }

    private void ChooseForEveryone(string name)
    {
        _session.UseForEveryone(name);
        if (_editor.IsVisible) _editor.Open(name);
    }

    /// <summary>Copies the profile in use, puts the player (or everyone) on the copy, and asks for its name.</summary>
    private void CreateProfile(int? number)
    {
        var from = number is { } n && _session.Players[n - 1] is { } player ? player.Profile : _session.CurrentProfile;
        var name = _session.AddProfile(from);
        if (number is { } only) _session.UseFor(only, name);
        else _session.UseForEveryone(name);
        // After the drop-down has closed, or it would take the focus back from the name.
        Dispatcher.UIThread.Post(() => _editor.Open(name, rename: true), DispatcherPriority.Background);
    }

    private Task ToggleControllerOnly(int index) =>
        _controllerOnly is null || _session.Players[index] is not { } player ? Task.CompletedTask
            : Switch(() => _controllerOnly.Set(player.Keyboard.Id, _controllerOnly.StateOf(player.Keyboard.Id) != ControllerOnlyState.On));

    private async Task Switch(Func<Task> change)
    {
        if (_switching) return;
        _switching = true;
        _keyboardProblem = null;
        Refresh();
        try { await change(); }
        catch (Exception e) { _keyboardProblem = e.Message; }
        _switching = false;
        Refresh();
    }

    private void OnSwitchPressed(string keyboardId) => Dispatcher.UIThread.Post(async () =>
    {
        if (_controllerOnly is not null) await Switch(() => _controllerOnly.SwitchByKey(keyboardId));
    });

    private void HideKeys()
    {
        var shield = new Shield(Screens.ScreenFromWindow(this) ?? Screens.Primary);
        _session.SetKeysHidden(true);
        shield.Closed += (_, _) =>
        {
            _session.SetKeysHidden(false);
            if (!shield.Stopped) return;
            WindowState = WindowState.Normal;
            Activate();
        };
        // The shield comes first: minimizing a window in front would hand the keyboard to the game.
        shield.Show();
        shield.Activate();
        WindowState = WindowState.Minimized;
    }

    private void ToggleMouse(int number)
    {
        if (_session.Players[number - 1] is not { } player) return;
        if (player.Mouse is null) _session.AddClickedMouse(number);
        else _session.RemoveMouse(number);
    }

    private async Task Install()
    {
        _installing = true;
        _setupProblem = null;
        Refresh();
        try
        {
            await _installDriver();
            DriverReady = true;
            DriverBecameReady?.Invoke();
        }
        catch (Exception e)
        {
            _setupProblem = e.Message;
        }
        _installing = false;
        Refresh();
    }

    // Fast typing on four keyboards must not flood the UI thread, so only one refresh waits at a time.
    private void QueueRefresh()
    {
        if (Interlocked.Exchange(ref _refreshQueued, 1) == 0)
            Dispatcher.UIThread.Post(() =>
            {
                Interlocked.Exchange(ref _refreshQueued, 0);
                Refresh();
            }, DispatcherPriority.Render);
    }

    private void Refresh()
    {
        var players = _session.Players;
        var profiles = _session.Profiles;
        var current = _session.CurrentProfile;
        _profile.Show(profiles, players.All(p => p is null || p.Profile == current) ? current : null);
        var next = DriverReady ? Array.FindIndex(players.ToArray(), p => p is null) : -1;
        var states = players.Select(p => p is not null && _controllerOnly is not null
            ? _controllerOnly.StateOf(p.Keyboard.Id) : ControllerOnlyState.Unavailable).ToArray();
        var normalKeyboards = 0;
        for (var i = 0; i < _cards.Length; i++)
        {
            var only = states[i];
            string? warning = null;
            // Games give every normal keyboard to one player, and use their own keys for it on top of the controller.
            if (players[i] is not null && only != ControllerOnlyState.On)
                warning = normalKeyboards++ > 0 ? "These keys may also move player 1."
                    : states.Contains(ControllerOnlyState.On) ? "The game may also use its own keys here." : null;
            if (warning is not null && only == ControllerOnlyState.Off) warning += " Click Controller-only.";
            var borrowed = players[i] is { } player && _controllerOnly?.IsBorrowed(player.Keyboard.Id) == true;
            _cards[i].Show(players[i], i == next, only, borrowed, warning, profiles);
        }
        _editor.Refresh();

        var paused = _session.Paused;
        _pause.Content = paused ? "Resume" : "Pause controllers";
        _pause.Classes.Set("primary", paused);
        _hide.IsEnabled = _session.Playing;

        _install.IsVisible = !DriverReady && !_installing;
        _bannerText.Text = _installing ? "Installing the controller driver. Windows will ask for permission."
            : _setupProblem ?? (!DriverReady ? "One-time setup: CouchKeys needs a free driver that adds virtual Xbox controllers."
            : _switching ? "Switching that keyboard. Windows may ask for permission."
            : _keyboardProblem is not null ? _keyboardProblem
            : _session.Error is { } error ? $"Something went wrong: {error}"
            : paused ? "Controllers are paused. Keyboards and mice work normally." : null);
        _banner.IsVisible = _bannerText.Text is not null;
    }
}
