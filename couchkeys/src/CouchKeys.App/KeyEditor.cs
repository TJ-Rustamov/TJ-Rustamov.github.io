using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using CouchKeys.App.Windows;
using CouchKeys.Core;

namespace CouchKeys.App;

/// <summary>Click a control, press a key. Changes apply and save immediately.</summary>
internal sealed class KeyEditor : Border
{
    private static readonly (string Title, (PadControl Control, string Name)[] Controls)[] Groups =
    [
        ("Left stick", [(PadControl.LeftUp, "Up"), (PadControl.LeftDown, "Down"), (PadControl.LeftLeft, "Left"),
            (PadControl.LeftRight, "Right"), (PadControl.LeftClick, "Click (L3)")]),
        ("Buttons", [(PadControl.A, "A"), (PadControl.B, "B"), (PadControl.X, "X"), (PadControl.Y, "Y")]),
        ("Right stick", [(PadControl.RightUp, "Up"), (PadControl.RightDown, "Down"), (PadControl.RightLeft, "Left"),
            (PadControl.RightRight, "Right"), (PadControl.RightClick, "Click (R3)")]),
        ("D-pad", [(PadControl.DpadUp, "Up"), (PadControl.DpadDown, "Down"), (PadControl.DpadLeft, "Left"),
            (PadControl.DpadRight, "Right")]),
        ("Shoulders", [(PadControl.LB, "Left bumper"), (PadControl.RB, "Right bumper"),
            (PadControl.LT, "Left trigger"), (PadControl.RT, "Right trigger")]),
        ("Menu", [(PadControl.Start, "Start"), (PadControl.Back, "Back"), (PadControl.Guide, "Xbox button")]),
    ];

    private readonly Session _session;
    private readonly TextBlock _title = Look.Label("", 22, weight: FontWeight.Bold);
    private readonly TextBlock _hint = Look.Label("", 14, Look.Muted);
    private readonly Dictionary<PadControl, Button> _keys = [];
    private readonly Dictionary<string, Button> _presets = [];
    private readonly TextBlock _speed = Look.Label("");
    private readonly Control _speedRow;
    private PlayerView? _player;

    public KeyEditor(Session session)
    {
        _session = session;
        Background = Look.Card;
        CornerRadius = new CornerRadius(14);
        Padding = new Thickness(26, 20);
        IsVisible = false;

        var presets = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        foreach (var preset in Core.Layout.Presets)
        {
            var button = Look.Button(preset.Name, () => Act(p =>
            {
                _session.Capture(p.Number, null);
                _session.UseLayout(p.Number, preset);
            }));
            _presets[preset.Name] = button;
            presets.Children.Add(button);
        }

        _speed.VerticalAlignment = VerticalAlignment.Center;
        _speedRow = new StackPanel
        {
            Orientation = Orientation.Horizontal, Spacing = 8,
            Children =
            {
                _speed,
                Look.Button("Slower", () => Act(p => _session.SetMouseSpeed(p.Number, p.MouseSpeed - 1))),
                Look.Button("Faster", () => Act(p => _session.SetMouseSpeed(p.Number, p.MouseSpeed + 1))),
            },
        };
        DockPanel.SetDock(_speedRow, Dock.Right);
        var options = new DockPanel { Children = { _speedRow, presets } };

        var groups = new Grid { ColumnDefinitions = new("*,*,*"), RowDefinitions = new("Auto,Auto"), ColumnSpacing = 36, RowSpacing = 18 };
        for (var i = 0; i < Groups.Length; i++)
        {
            var group = GroupPanel(Groups[i].Title, Groups[i].Controls);
            Grid.SetColumn(group, i % 3);
            Grid.SetRow(group, i / 3);
            groups.Children.Add(group);
        }

        var done = Look.Button("Done", Close, primary: true);
        done.VerticalAlignment = VerticalAlignment.Top;
        DockPanel.SetDock(done, Dock.Right);
        var head = new DockPanel { Children = { done, new StackPanel { Spacing = 3, Children = { _title, _hint } } } };
        Child = new ScrollViewer
        {
            Content = new StackPanel { Spacing = 18, Children = { head, options, groups } },
        };
    }

    // Buttons handle their own clicks, so only a click on empty space gets here.
    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (_player is { Capturing: not null, Mouse: not null } player
            && e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
            _session.Assign(player.Number, Keys.MouseLeft);
    }

    public void Open(PlayerView player)
    {
        IsVisible = true;
        Show(player);
    }

    public void Close()
    {
        Act(p => _session.Capture(p.Number, null));
        IsVisible = false;
        _player = null;
    }

    /// <summary>Follows the player being edited; closes if they were removed.</summary>
    public void Refresh(IReadOnlyList<PlayerView?> players)
    {
        if (_player is null) return;
        if (players[_player.Number - 1] is { } player && player.Keyboard.Id == _player.Keyboard.Id) Show(player);
        else { IsVisible = false; _player = null; }
    }

    private void Show(PlayerView player)
    {
        _player = player;
        var accent = Look.Players[player.Number - 1];
        _title.Text = $"Player {player.Number} keys";
        _title.Foreground = accent;
        _hint.Text = player.Capturing is null
            ? "Pick a layout, or click a key to change it."
            : $"Press the new key on {player.Keyboard.Name}"
                + (player.Mouse is null ? "." : ", or click a mouse button over an empty spot here.");
        _speedRow.IsVisible = player.Mouse is not null;
        _speed.Text = $"Mouse speed {player.MouseSpeed}";
        foreach (var (name, button) in _presets) button.Classes.Set("primary", player.Layout.Name == name);
        foreach (var (control, button) in _keys)
        {
            var names = string.Join("  or  ", player.Layout.KeysFor(control)
                .Where(k => player.Mouse is not null || !Keys.IsMouse(k)).Select(ScanCodes.Name));
            var capturing = player.Capturing == control;
            button.Content = capturing ? "Press a key" : names == "" ? "Not set" : names;
            button.Classes.Set("primary", capturing);
        }
    }

    private Control GroupPanel(string title, (PadControl Control, string Name)[] controls)
    {
        var panel = new StackPanel { Spacing = 5, Children = { Look.Label(title, 15, weight: FontWeight.SemiBold) } };
        foreach (var (control, name) in controls)
        {
            var key = Look.Button("", () => Act(p =>
                _session.Capture(p.Number, p.Capturing == control ? null : control)));
            key.MinWidth = 128;
            key.Padding = new Thickness(10, 5);
            key.HorizontalContentAlignment = HorizontalAlignment.Center;
            DockPanel.SetDock(key, Dock.Right);
            _keys[control] = key;
            var label = Look.Label(name, 14, Look.Muted);
            label.VerticalAlignment = VerticalAlignment.Center;
            panel.Children.Add(new DockPanel { Children = { key, label } });
        }
        return panel;
    }

    private void Act(Action<PlayerView> action)
    {
        if (_player is { } player) action(player);
    }
}
