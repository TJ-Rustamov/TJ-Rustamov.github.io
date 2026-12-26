using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using CouchKeys.Core;

namespace CouchKeys.App;

internal sealed class PlayerCard : Border
{
    private readonly PadPicture _pad;
    private readonly TextBlock _title, _keyboard, _status;
    private readonly Control _actions;
    private readonly Button _mouse;
    private readonly IBrush _accent;

    public PlayerCard(int number, Action edit, Action toggleMouse, Action remove)
    {
        _accent = Look.Players[number - 1];
        _pad = new PadPicture(_accent) { MaxHeight = 170, Margin = new Thickness(0, 10), HorizontalAlignment = HorizontalAlignment.Center };
        _title = Look.Label($"Player {number}", 22, _accent, FontWeight.Bold);
        _keyboard = Look.Label("", 14);
        _keyboard.TextWrapping = TextWrapping.NoWrap;
        _keyboard.TextTrimming = TextTrimming.CharacterEllipsis;
        _status = Look.Label("", 14, Look.Muted);
        _mouse = Look.Button("", toggleMouse);
        _actions = new StackPanel
        {
            Orientation = Orientation.Horizontal, Spacing = 8,
            Children = { Look.Button("Change keys", edit), _mouse, Look.Button("Remove player", remove) },
        };

        CornerRadius = new CornerRadius(14);
        Padding = new Thickness(22, 18);
        BorderThickness = new Thickness(2);
        var text = new StackPanel { Spacing = 3, Children = { _title, _keyboard, _status } };
        DockPanel.SetDock(text, Dock.Top);
        DockPanel.SetDock(_actions, Dock.Bottom);
        Child = new DockPanel { Children = { text, _actions, _pad } };
    }

    /// <param name="next">This is the slot the next keyboard will take.</param>
    public void Show(PlayerView? player, bool next)
    {
        var joined = player is not null;
        Background = joined || next ? Look.Card : Brushes.Transparent;
        BorderBrush = joined ? _accent : Look.Raised;
        _pad.State = player?.State ?? default;
        _pad.Opacity = player is { Connected: true } ? 1 : 0.35;
        _pad.IsVisible = joined || next;
        _actions.IsVisible = joined;
        _keyboard.IsVisible = joined;
        _keyboard.Text = player?.Mouse is { } mouse ? $"{player.Keyboard.Name}  +  {mouse.Name}" : player?.Keyboard.Name;
        _mouse.Content = player?.Mouse is null ? "Add mouse" : "Remove mouse";
        ToolTip.SetTip(_mouse, player?.Mouse is null ? "Click this with the mouse this player will use." : null);
        _title.Foreground = joined || next ? _accent : Look.Muted;
        _status.Text = player switch
        {
            { Connected: false } => "Keyboard is asleep or off. Press a key to wake it.",
            { } p => $"{p.Layout.Name} layout",
            null => next ? "Press any key on a keyboard to join." : "Open",
        };
    }
}
