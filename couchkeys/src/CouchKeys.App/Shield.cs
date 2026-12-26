using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform;
using Avalonia.Threading;

namespace CouchKeys.App;

/// <summary>
/// An invisible window over the game. Windows sends normal keys and clicks only to the window in front, so this
/// one absorbs them, while Raw Input still reaches CouchKeys and the controllers still reach the game.
/// It works with games that accept controllers in the background and needs no driver.
/// </summary>
public sealed class Shield : Window
{
    private bool _closing;

    /// <summary>The shield that is up now, if any.</summary>
    public static Shield? Current { get; private set; }

    public Shield(Screen? screen)
    {
        Title = "CouchKeys is hiding keys";
        SystemDecorations = SystemDecorations.None;
        ShowInTaskbar = false;
        Topmost = true;
        CanResize = false;
        TransparencyLevelHint = [WindowTransparencyLevel.Transparent];
        // Not fully transparent, so it still counts as a window that can be clicked.
        Background = new SolidColorBrush(Colors.Black, 1 / 255.0);
        Cursor = new Cursor(StandardCursorType.None);
        WindowStartupLocation = WindowStartupLocation.Manual;
        if (screen is not null)
        {
            Position = screen.Bounds.Position;
            Width = screen.Bounds.Width / screen.Scaling;
            Height = screen.Bounds.Height / screen.Scaling;
        }

        var hint = new Border
        {
            Background = Look.Card, CornerRadius = new CornerRadius(10), Padding = new Thickness(20, 12),
            Margin = new Thickness(24), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Top,
            Child = Look.Label("Keys are hidden from the game. Press Esc to stop.", 16),
        };
        Content = hint;
        DispatcherTimer.RunOnce(() => hint.IsVisible = false, TimeSpan.FromSeconds(5));

        AddHandler(KeyDownEvent, OnKey, RoutingStrategies.Tunnel);
        // Alt+Tab, or anything else that comes to the front, ends it: nobody gets stuck behind an invisible window.
        Deactivated += (_, _) => Finish();
        Closing += (_, _) => _closing = true;
        Closed += (_, _) => Current = null;
        Current = this;
    }

    /// <summary>True when the player ended it with Esc, rather than by switching to another window.</summary>
    public bool Stopped { get; private set; }

    private void OnKey(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.F4 && e.KeyModifiers.HasFlag(KeyModifiers.Alt)) return;
        e.Handled = true;
        if (e.Key != Key.Escape) return;
        Stopped = true;
        Finish();
    }

    private void Finish()
    {
        if (!_closing) Close();
    }
}
