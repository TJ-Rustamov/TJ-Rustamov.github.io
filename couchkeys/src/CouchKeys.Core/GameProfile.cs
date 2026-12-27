namespace CouchKeys.Core;

/// <summary>A named set of keys for one game. Anyone can use any profile; changing it changes it for everyone using it.</summary>
public sealed record GameProfile(string Name, Layout Layout, int MouseSpeed = MouseStick.DefaultSpeed)
{
    public const int MaxNameLength = 30;

    /// <summary>What a new installation starts with. They are ordinary profiles: rename, change or delete them.</summary>
    public static IReadOnlyList<GameProfile> Starters { get; } =
    [
        new("Standard", Layout.Standard), new("Blur", Layout.Driving),
        new("WRC", Layout.Driving), new("F1", Layout.Driving),
    ];
}

/// <param name="Profile">Set only when this keyboard uses a different profile from everyone else.</param>
public sealed record KeyboardSettings(string? Profile = null, InputDevice? Mouse = null);

/// <summary>Everything that is remembered between runs.</summary>
/// <param name="Current">The profile players use unless their keyboard has its own.</param>
public sealed record SavedData(
    string Current, IReadOnlyList<GameProfile> Profiles, IReadOnlyDictionary<string, KeyboardSettings> Keyboards)
{
    public static SavedData New { get; } =
        new(GameProfile.Starters[0].Name, GameProfile.Starters, new Dictionary<string, KeyboardSettings>());
}

public interface IProfileStore
{
    SavedData Load();
    void Save(SavedData data);
}
