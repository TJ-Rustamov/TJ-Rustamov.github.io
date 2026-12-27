namespace CouchKeys.Core;

/// <summary>A named set of keys for one game. Anyone can use any profile; changing it changes it for everyone using it.</summary>
/// <param name="MenuArrows">
/// The arrow keys also press the D-pad, because many games ignore the stick in menus. Only for keyboards the game
/// can't see: from the others it already gets the arrow keys themselves, and would move two steps at a time.
/// </param>
public sealed record GameProfile(
    string Name, Layout Layout, int MouseSpeed = MouseStick.DefaultSpeed, bool MenuArrows = false)
{
    public const int MaxNameLength = 30;

    /// <summary>What a new installation starts with. They are ordinary profiles: rename, change or delete them.</summary>
    public static IReadOnlyList<GameProfile> Starters { get; } =
    [
        new("Standard", Layout.Standard), new("Blur", Layout.Driving, MenuArrows: true),
        // F1 games change the on-screen display with the D-pad, which would happen on every use of the pedals.
        new("WRC", Layout.Driving, MenuArrows: true), new("F1", Layout.Driving),
    ];

    /// <summary>What <see cref="MenuArrows"/> should be for a profile saved before it existed.</summary>
    internal static bool DefaultMenuArrows(string name, Layout layout) =>
        Starters.FirstOrDefault(p => p.Name == name)?.MenuArrows
        ?? (layout.TryGet(Keys.Left, out var left) && left == PadControl.LeftLeft);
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
