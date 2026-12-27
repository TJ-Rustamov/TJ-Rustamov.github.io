using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.VisualTree;
using CouchKeys.App.Windows;
using CouchKeys.Core;

namespace CouchKeys.App;

/// <summary>Edits one profile: its name and its keys. Click a control, press a key. Changes save immediately.</summary>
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
    private readonly TextBox _name;
    private readonly TextBlock _hint = Look.Label("", 14, Look.Muted);
    private readonly TextBlock _speed = Look.Label("");
    private readonly Control _speedRow;
    private readonly CheckBox _menuKeys;
    private readonly Button _delete, _split;
    private readonly Dictionary<PadControl, Button> _keys = [];
    private string? _profile, _problem;
    private int? _number;
    private bool _confirmDelete;

    public KeyEditor(Session session)
    {
        _session = session;
        Background = Look.Card;
        CornerRadius = new CornerRadius(14);
        Padding = new Thickness(26, 20);
        IsVisible = false;

        _name = new TextBox
        {
            FontSize = 20, FontWeight = FontWeight.Bold, Width = 300, MaxLength = GameProfile.MaxNameLength,
            HorizontalAlignment = HorizontalAlignment.Left, CornerRadius = new CornerRadius(8),
        };
        ToolTip.SetTip(_name, "Click to rename this profile.");
        _name.GotFocus += (_, _) => _session.SetTyping(true);
        _name.LostFocus += (_, _) => FinishName();
        _name.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape) _name.Text = _profile;
            if (e.Key is Key.Enter or Key.Escape) StopTyping();
        };

        _speed.VerticalAlignment = VerticalAlignment.Center;
        _speedRow = new StackPanel
        {
            Orientation = Orientation.Horizontal, Spacing = 8,
            Children = { _speed, Look.Button("Slower", () => ChangeSpeed(-1)), Look.Button("Faster", () => ChangeSpeed(1)) },
        };

        DockPanel.SetDock(_speedRow, Dock.Right);
        _menuKeys = new CheckBox { Content = "Normal menu keys: arrows move, Enter selects, Esc or Backspace goes back", Focusable = false, Foreground = Look.Text };
        ToolTip.SetTip(_menuKeys, "For controller-only keyboards. Hold Enter for Start, or Backspace for Back, if those are the keys you gave them.\nTurn this off if the arrow keys do something unwanted while driving.");
        _menuKeys.Click += (_, _) =>
        {
            if (_profile is not null) _session.SetMenuKeys(_profile, _menuKeys.IsChecked == true);
        };
        var options = new DockPanel { Children = { _speedRow, _menuKeys } };

        var groups = new Grid { ColumnDefinitions = new("*,*,*"), RowDefinitions = new("Auto,Auto"), ColumnSpacing = 36, RowSpacing = 18 };
        for (var i = 0; i < Groups.Length; i++)
        {
            var group = GroupPanel(Groups[i].Title, Groups[i].Controls);
            Grid.SetColumn(group, i % 3);
            Grid.SetRow(group, i / 3);
            groups.Children.Add(group);
        }

        _delete = Look.Button("", Delete);
        _split = Look.Button("", () =>
        {
            if (_number is { } number) Open(_session.SplitProfile(number), number: number);
        });
        ToolTip.SetTip(_split, "Makes a copy of these keys for this player. The others keep theirs.");
        var actions = new StackPanel
        {
            Orientation = Orientation.Horizontal, Spacing = 8, VerticalAlignment = VerticalAlignment.Top,
            Children = { _split, _delete, Look.Button("Save and close", Close, primary: true) },
        };
        DockPanel.SetDock(actions, Dock.Right);
        var head = new DockPanel { Children = { actions, new StackPanel { Spacing = 6, Children = { _name, _hint } } } };
        Child = new ScrollViewer
        {
            Content = new StackPanel { Spacing = 18, Children = { head, options, groups } },
        };
    }

    // Buttons handle their own clicks, so only a click on empty space gets here.
    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (_session.Capturing is not null && SomeoneHasMouse && e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
            _session.AssignCaptured(Keys.MouseLeft);
    }

    private bool SomeoneHasMouse => _session.Players.Any(p => p?.Mouse is not null);

    /// <param name="number">The player whose card this was opened from.</param>
    public void Open(string profile, bool rename = false, int? number = null)
    {
        StopTyping();
        _session.Capture(profile, null);
        (_profile, _problem, _confirmDelete, _number) = (profile, null, false, number);
        _name.Text = profile;
        IsVisible = true;
        Refresh();
        if (!rename) return;
        UpdateLayout(); // the box can't take the focus until it has been laid out
        _name.Focus();
        _name.SelectAll();
    }

    public void Close()
    {
        if (_profile is null) return;
        StopTyping();
        _session.Capture(_profile, null);
        // A name that was refused keeps the editor open, so the reason can be read.
        if (_problem is null) Hide();
    }

    private void Hide()
    {
        IsVisible = false;
        _profile = null;
    }

    /// <summary>Accepts the name that was being typed. Buttons never take the focus, so clicking one needs this.</summary>
    public void StopTyping()
    {
        if (_name.IsFocused) TopLevel.GetTopLevel(this)?.FocusManager?.ClearFocus();
    }

    public bool IsTypingIn(object? source) => source is Visual visual && (visual == _name || _name.IsVisualAncestorOf(visual));

    /// <summary>Stops waiting for a key, for when the window goes to the back.</summary>
    public void CancelCapture()
    {
        if (_profile is not null) _session.Capture(_profile, null);
    }

    private void FinishName()
    {
        _session.SetTyping(false);
        if (_profile is null) return;
        var wanted = (_name.Text ?? "").Trim();
        _problem = wanted == _profile ? null : _session.RenameProfile(_profile, wanted);
        if (_problem is null) _profile = wanted;
        _name.Text = _profile;
        Refresh();
    }

    private void Delete()
    {
        if (_profile is null) return;
        if (_confirmDelete)
        {
            _session.DeleteProfile(_profile);
            Hide();
            return;
        }
        _confirmDelete = true;
        Refresh();
    }

    private void ChangeSpeed(int by)
    {
        if (Current is { } profile) _session.SetMouseSpeed(profile.Name, profile.MouseSpeed + by);
    }

    private GameProfile? Current => _session.Profiles.FirstOrDefault(p => p.Name == _profile);

    public void Refresh()
    {
        if (_profile is null || Current is not { } profile) return;
        var mouse = SomeoneHasMouse;
        var capturing = _session.Capturing?.Control;
        if (capturing is not null) _confirmDelete = false;
        var players = _session.Players;
        var users = players.Count(p => p?.Profile == _profile);
        _hint.Text = _problem ?? (capturing is null
            ? "Click a key to change it. Changes are saved" + (users > 1 ? $" for all {users} players using this profile." : ".")
            : "Press the new key on any keyboard" + (mouse ? ", or click a mouse button over an empty spot here." : "."));
        _hint.Foreground = _problem is null ? Look.Muted : Look.Players[1];
        _delete.Content = _confirmDelete ? "Really delete?" : "Delete";
        _split.IsVisible = _number is { } number && players[number - 1]?.Profile == _profile && users > 1;
        _split.Content = $"Change only player {_number}";
        _delete.IsVisible = _session.Profiles.Count > 1;
        _menuKeys.IsChecked = profile.MenuKeys;
        _speedRow.IsVisible = mouse;
        _speed.Text = $"Mouse speed {profile.MouseSpeed}";
        foreach (var (control, button) in _keys)
        {
            var names = string.Join("  or  ", profile.Layout.KeysFor(control)
                .Where(k => mouse || !Keys.IsMouse(k)).Select(ScanCodes.Name));
            button.Content = capturing == control ? "Press a key" : names == "" ? "Not set" : names;
            button.Classes.Set("primary", capturing == control);
        }
    }

    private Control GroupPanel(string title, (PadControl Control, string Name)[] controls)
    {
        var panel = new StackPanel { Spacing = 5, Children = { Look.Label(title, 15, weight: FontWeight.SemiBold) } };
        foreach (var (control, name) in controls)
        {
            var key = Look.Button("", () =>
            {
                _problem = null;
                if (_profile is not null) _session.Capture(_profile, _session.Capturing?.Control == control ? null : control);
            });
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
}
