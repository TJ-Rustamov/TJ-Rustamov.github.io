using Avalonia;
using Avalonia.Controls;
using CouchKeys.Core;

namespace CouchKeys.App;

/// <summary>A drop-down of profiles, with "New profile" at the end.</summary>
internal sealed class ProfilePicker : ComboBox
{
    public const string NewItem = "+ New profile";

    private string[] _names = [];
    private bool _showing;

    public ProfilePicker(double width, Action<string> choose, Action create)
    {
        Width = width;
        Focusable = false; // player keys must not change it
        Background = Look.Raised;
        Foreground = Look.Text;
        PlaceholderForeground = Look.Text;
        BorderThickness = new Thickness(0);
        CornerRadius = new CornerRadius(8);
        Padding = new Thickness(14, 0, 0, 0);
        MaxDropDownHeight = 420;
        Height = 36; // like the buttons beside it
        SelectionChanged += (_, _) =>
        {
            if (_showing || SelectedItem is not string name) return;
            if (name == NewItem) create();
            else choose(name);
        };
    }

    protected override Type StyleKeyOverride => typeof(ComboBox);

    /// <param name="selected">Null shows the placeholder.</param>
    public void Show(IReadOnlyList<GameProfile> profiles, string? selected)
    {
        var names = profiles.Select(p => p.Name).ToArray();
        // Setting these again would disturb an open list, and refreshes come many times a second.
        if (names.SequenceEqual(_names) && SelectedItem as string == selected) return;
        _showing = true;
        if (!names.SequenceEqual(_names)) ItemsSource = (_names = names).Append(NewItem).ToArray();
        SelectedItem = selected;
        _showing = false;
    }
}
