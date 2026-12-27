using System.Text.Json;
using System.Text.Json.Serialization;

namespace CouchKeys.Core;

/// <summary>Keeps profiles and keyboards in a JSON file.</summary>
/// <param name="oldPath">The file from before profiles existed. It is read once, and never changed.</param>
public sealed class ProfileStore(string path, string? oldPath = null) : IProfileStore
{
    private sealed record FileProfile(string Name, Dictionary<int, PadControl> Keys, int MouseSpeed,
        [property: JsonPropertyName("MenuArrows")] bool? MenuKeys = null); // the name version 6 saved it under
    private sealed record FileData(string Current, List<FileProfile> Profiles, Dictionary<string, KeyboardSettings> Keyboards);
    private sealed record OldKeyboard(string Layout, Dictionary<int, PadControl>? Bindings, InputDevice? Mouse, int MouseSpeed = 0);

    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() },
    };

    public SavedData Load()
    {
        if (Read<FileData>(path) is { } file) return Clean(file);
        return oldPath is not null && Read<Dictionary<string, OldKeyboard>>(oldPath) is { } old ? Upgrade(old) : SavedData.New;
    }

    public void Save(SavedData data)
    {
        var file = new FileData(data.Current,
            data.Profiles.Select(p => new FileProfile(p.Name, new(p.Layout.Bindings), p.MouseSpeed, p.MenuKeys)).ToList(),
            new(data.Keyboards));
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        var temp = path + ".tmp";
        File.WriteAllText(temp, JsonSerializer.Serialize(file, Options));
        File.Move(temp, path, overwrite: true);
    }

    // The file can be edited by hand, so nothing in it is taken for granted.
    private static SavedData Clean(FileData file)
    {
        var profiles = (file.Profiles ?? [])
            .Where(p => !string.IsNullOrWhiteSpace(p?.Name) && p.Keys is not null)
            .DistinctBy(p => p.Name, StringComparer.OrdinalIgnoreCase)
            .Select(p =>
            {
                var layout = new Layout(p.Keys);
                return new GameProfile(p.Name, layout, Speed(p.MouseSpeed),
                    p.MenuKeys ?? GameProfile.DefaultMenuKeys(p.Name, layout));
            })
            .ToArray();
        if (profiles.Length == 0) return SavedData.New;
        bool Exists(string? name) => profiles.Any(p => p.Name == name);
        return new SavedData(
            Exists(file.Current) ? file.Current : profiles[0].Name,
            profiles,
            (file.Keyboards ?? []).Where(k => k.Value is not null)
                .ToDictionary(k => k.Key, k => Exists(k.Value.Profile) ? k.Value : k.Value with { Profile = null }));
    }

    /// <summary>Turns each layout that was in use, custom ones included, into a profile, so nobody loses their keys.</summary>
    private static SavedData Upgrade(Dictionary<string, OldKeyboard> old)
    {
        var profiles = GameProfile.Starters.ToList();
        var used = new Dictionary<string, string>();
        foreach (var (id, keyboard) in old)
        {
            var layout = keyboard.Bindings is { } keys ? new Layout(keys) : Layout.Old(keyboard.Layout);
            var name = keyboard.Bindings is null ? keyboard.Layout : "My keys";
            var same = profiles.FirstOrDefault(p => p.Layout.SameAs(layout));
            if (same is null)
            {
                same = new GameProfile(Names.Unique(name, profiles.Select(p => p.Name)), layout, Speed(keyboard.MouseSpeed),
                    GameProfile.DefaultMenuKeys(name, layout));
                profiles.Add(same);
            }
            used[id] = same.Name;
        }
        var shared = used.Values.Distinct().Count() == 1 ? used.Values.First() : null;
        return new SavedData(shared ?? profiles[0].Name, profiles,
            old.ToDictionary(k => k.Key, k => new KeyboardSettings(shared is null ? used[k.Key] : null, k.Value.Mouse)));
    }

    private static int Speed(int speed) =>
        speed is >= MouseStick.MinSpeed and <= MouseStick.MaxSpeed ? speed : MouseStick.DefaultSpeed;

    private static T? Read<T>(string file) where T : class
    {
        if (!File.Exists(file)) return null;
        try
        {
            return JsonSerializer.Deserialize<T>(File.ReadAllText(file), Options);
        }
        catch (JsonException)
        {
            // Don't let a damaged file stop the app; keep a copy so nothing is lost.
            File.Copy(file, file + ".broken", overwrite: true);
            return null;
        }
    }
}

internal static class Names
{
    /// <summary>The name itself, or with the first free number after it.</summary>
    public static string Unique(string name, IEnumerable<string> taken)
    {
        var used = taken.ToHashSet(StringComparer.OrdinalIgnoreCase);
        var result = name;
        for (var i = 2; used.Contains(result); i++) result = $"{name} {i}";
        return result;
    }
}
