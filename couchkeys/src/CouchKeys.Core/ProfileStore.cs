using System.Text.Json;
using System.Text.Json.Serialization;

namespace CouchKeys.Core;

/// <summary>Remembers each keyboard's layout and mouse in a JSON file.</summary>
public sealed class ProfileStore : IProfileStore
{
    private sealed record Entry(
        string Layout, Dictionary<int, PadControl>? Bindings, InputDevice? Mouse, int MouseSpeed = MouseStick.DefaultSpeed);

    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() },
    };

    private readonly string _path;
    private readonly Dictionary<string, Entry> _entries;

    public ProfileStore(string path)
    {
        _path = path;
        _entries = Read(path);
    }

    public Profile? Load(string keyboardId)
    {
        if (!_entries.TryGetValue(keyboardId, out var entry)) return null;
        var layout = entry.Bindings is { } bindings
            ? new Layout(Layout.CustomName, bindings)
            : Layout.Presets.FirstOrDefault(p => p.Name == entry.Layout) ?? Layout.Standard;
        return new Profile(layout, entry.Mouse,
            Math.Clamp(entry.MouseSpeed, MouseStick.MinSpeed, MouseStick.MaxSpeed));
    }

    public void Save(string keyboardId, Profile profile)
    {
        var layout = profile.Layout;
        _entries[keyboardId] = new Entry(layout.Name,
            layout.Name == Layout.CustomName ? new Dictionary<int, PadControl>(layout.Bindings) : null,
            profile.Mouse, profile.MouseSpeed);
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(_path))!);
        var temp = _path + ".tmp";
        File.WriteAllText(temp, JsonSerializer.Serialize(_entries, Options));
        File.Move(temp, _path, overwrite: true);
    }

    private static Dictionary<string, Entry> Read(string path)
    {
        if (!File.Exists(path)) return [];
        try
        {
            return JsonSerializer.Deserialize<Dictionary<string, Entry>>(File.ReadAllText(path), Options) ?? [];
        }
        catch (JsonException)
        {
            // Don't let a damaged file stop the app; keep it so nothing is lost.
            File.Move(path, path + ".broken", overwrite: true);
            return [];
        }
    }
}
