using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using CouchKeys.Core;

namespace CouchKeys.App;

internal enum CardWarning { None, MovesAnother, PressesTwice }

internal sealed class PlayerCard : Border
{
    private readonly PadPicture _pad;
    private readonly TextBlock _title, _keyboard, _status;
    private readonly Control _actions;
    private readonly Button _mouse, _only, _keyboardOnly, _remove;
    private readonly ProfilePicker _profile;
    private readonly Control _profileRow;
    private readonly IBrush _accent;

    public PlayerCard(int number, Action<string> choose, Action create, Action edit, Action toggleMouse, Action toggleControllerOnly, Action toggleKeyboardOnly, Action remove)
    {
        _accent = Look.Players[number - 1];
        _pad = new PadPicture(_accent) { MaxHeight = 170, Margin = new Thickness(0, 10), HorizontalAlignment = HorizontalAlignment.Center };
        _title = Look.Label($"Player {number}", 22, _accent, FontWeight.Bold);
        _keyboard = Look.Label("", 14);
        _keyboard.TextWrapping = TextWrapping.NoWrap;
        _keyboard.TextTrimming = TextTrimming.CharacterEllipsis;
        _status = Look.Label("", 14, Look.Muted);
        _mouse = Look.Button("", toggleMouse);
        _profile = new ProfilePicker(170, choose, create);
        ToolTip.SetTip(_profile, "This player's profile. The one at the top changes everybody's.");
        _profileRow = new StackPanel
        {
            Orientation = Orientation.Horizontal, Spacing = 8, Margin = new Thickness(0, 6, 0, 0),
            Children = { _profile, Look.Button("Edit", edit) },
        };
        _only = Look.Button("", toggleControllerOnly);
        _keyboardOnly = Look.Button("", toggleKeyboardOnly);
        _remove = Look.Button("Remove player", remove);
        _remove.VerticalAlignment = VerticalAlignment.Top;
        _actions = new StackPanel
        {
            Orientation = Orientation.Horizontal, Spacing = 8,
            Children = { _mouse, _only, _keyboardOnly },
        };

        CornerRadius = new CornerRadius(14);
        Padding = new Thickness(22, 18);
        BorderThickness = new Thickness(2);
        var text = new StackPanel { Spacing = 3, Children = { _title, _keyboard, _status } };
        DockPanel.SetDock(_remove, Dock.Right);
        var top = new DockPanel { Children = { _remove, text } };
        DockPanel.SetDock(top, Dock.Top);
        DockPanel.SetDock(_profileRow, Dock.Top);
        DockPanel.SetDock(_actions, Dock.Bottom);
        Child = new DockPanel { Children = { top, _profileRow, _actions, _pad } };
    }

    /// <param name="next">This is the slot the next keyboard will take.</param>
    public void Show(PlayerView? player, bool next, ControllerOnlyState only, CardWarning warning, IReadOnlyList<GameProfile> profiles)
    {
        var joined = player is not null;
        var taken = only == ControllerOnlyState.On;
        var typing = joined && !taken && player!.KeyboardOnly;
        Background = joined || next ? Look.Card : Brushes.Transparent;
        BorderBrush = joined ? _accent : Look.Raised;
        _pad.State = player?.State ?? default;
        _pad.Opacity = player is { Connected: true } && !typing ? 1 : 0.35;
        _pad.IsVisible = joined || next;
        _actions.IsVisible = _remove.IsVisible = joined;
        _profileRow.IsVisible = _mouse.IsVisible = joined && !typing;
        if (player is not null) _profile.Show(profiles, player.Profile);
        _only.IsVisible = only != ControllerOnlyState.Unavailable && !typing;
        _keyboardOnly.IsVisible = !taken;
        _keyboardOnly.Content = typing ? "Use as controller" : "Keyboard only";
        _keyboardOnly.Classes.Set("primary", warning == CardWarning.PressesTwice);
        ToolTip.SetTip(_keyboardOnly, typing ? null
            : "For the one player whose normal keyboard the game reads itself. CouchKeys then presses nothing for them.");
        _only.Content = only == ControllerOnlyState.On ? "Give back" : "Controller-only";
        ToolTip.SetTip(_only, only == ControllerOnlyState.On
            ? "Make this a normal keyboard again, so it can type."
            : "Hide this keyboard from Windows, so games see only its controller. It can't type until you give it back.");
        _keyboard.IsVisible = joined;
        _keyboard.Text = player?.Mouse is { } mouse ? $"{player.Keyboard.Name}  +  {mouse.Name}" : player?.Keyboard.Name;
        _mouse.Content = player?.Mouse is null ? "Add mouse" : "Remove mouse";
        ToolTip.SetTip(_mouse, player?.Mouse is null ? "Click this with the mouse this player will use." : null);
        _status.IsVisible = player is not { Connected: true } || only == ControllerOnlyState.On || typing || warning != CardWarning.None;
        _status.Foreground = player is { Connected: true } && warning != CardWarning.None ? Look.Players[1] : Look.Muted;
        _only.Classes.Set("primary", warning == CardWarning.MovesAnother);
        _title.Foreground = joined || next ? _accent : Look.Muted;
        _status.Text = player switch
        {
            { Connected: true } when only == ControllerOnlyState.On => "Controller-only: it can't type.",
            { Connected: false } => "Keyboard is asleep or off. Press a key to wake it.",
            { } when typing => "Normal keyboard. Its keys are set in the game.",
            { } when warning == CardWarning.PressesTwice => "Keys may do two things. Click Keyboard only.",
            { } when warning == CardWarning.MovesAnother => only == ControllerOnlyState.Off
                ? "These keys may also move player 1. Click Controller-only." : "These keys may also move player 1.",
            { } => "",
            null => next ? "Press any key on a keyboard to join." : "Open",
        };
    }
}
