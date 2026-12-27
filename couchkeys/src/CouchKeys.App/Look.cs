using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Styling;

namespace CouchKeys.App;

internal static class Look
{
    public static readonly IBrush Room = Brush.Parse("#10201D");
    public static readonly IBrush Card = Brush.Parse("#19302B");
    public static readonly IBrush Raised = Brush.Parse("#284840");
    public static readonly IBrush Hover = Brush.Parse("#345B51");
    public static readonly IBrush Text = Brush.Parse("#F5ECDC");
    public static readonly IBrush Muted = Brush.Parse("#A9BDB4");

    public static readonly IBrush[] Players =
        [Brush.Parse("#F4714F"), Brush.Parse("#F3B73E"), Brush.Parse("#63CFA6"), Brush.Parse("#7DB9EE")];

    public static TextBlock Label(string text, double size = 14, IBrush? color = null, FontWeight weight = FontWeight.Normal) =>
        new() { Text = text, FontSize = size, Foreground = color ?? Text, FontWeight = weight, TextWrapping = TextWrapping.Wrap };

    public static Button Button(string text, Action click, bool primary = false)
    {
        var button = new Button { Content = text };
        if (primary) button.Classes.Add("primary");
        button.Click += (_, _) => click();
        return button;
    }

    public static Styles Styles()
    {
        var styles = new Styles
        {
            new Style(x => x.OfType<Button>())
            {
                Setters =
                {
                    new Setter(Avalonia.Controls.Button.BackgroundProperty, Raised),
                    new Setter(Avalonia.Controls.Button.ForegroundProperty, Text),
                    new Setter(Avalonia.Controls.Button.PaddingProperty, new Thickness(14, 9)),
                    new Setter(Avalonia.Controls.Button.CornerRadiusProperty, new CornerRadius(8)),
                    new Setter(Avalonia.Controls.Button.VerticalAlignmentProperty, VerticalAlignment.Center),
                    // Player keys are swallowed by the window, so buttons are mouse and touch only.
                    new Setter(InputElementFocusable, false),
                },
            },
        };
        Paint("", ":pointerover", Hover, Text);
        Paint("", ":pressed", Hover, Text);
        Paint("primary", null, Text, Room);
        Paint("primary", ":pointerover", Brushes.White, Room);
        Paint("primary", ":pressed", Brushes.White, Room);
        return styles;

        void Paint(string @class, string? state, IBrush background, IBrush foreground)
        {
            styles.Add(new Style(x =>
            {
                var button = x.OfType<Button>();
                if (@class != "") button = button.Class(@class);
                if (state != null) button = button.Class(state);
                return button.Template().OfType<ContentPresenter>();
            })
            {
                Setters =
                {
                    new Setter(ContentPresenter.BackgroundProperty, background),
                    new Setter(ContentPresenter.ForegroundProperty, foreground),
                },
            });
        }
    }

    private static readonly AvaloniaProperty InputElementFocusable = Avalonia.Input.InputElement.FocusableProperty;
}
