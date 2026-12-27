namespace CouchKeys.Core;

/// <summary>A named set of keys for one game. Anyone can use any profile; changing it changes it for everyone using it.</summary>
/// <param name="MenuKeys">
/// Menus work like on a normal keyboard: the arrow keys also press the D-pad, because many games ignore the stick in
/// menus, Enter selects and Esc or Backspace goes back. Only for keyboards the game can't see: from the others it
/// already gets those keys themselves, and would do everything twice.
/// </param>
public sealed record GameProfile(
    string Name, Layout Layout, int MouseSpeed = MouseStick.DefaultSpeed, bool MenuKeys = false)
{
    public const int MaxNameLength = 30;

    /// <summary>What a new installation starts with. They are ordinary profiles: rename, change or delete them.</summary>
    public static IReadOnlyList<GameProfile> Starters { get; } =
    [
        new("Standard", Layout.Standard), new("Blur", Layout.Driving, MenuKeys: true),
        // F1 games change the on-screen display with the D-pad, which would happen on every use of the pedals.
        new("WRC", Layout.Driving, MenuKeys: true), new("F1", Layout.Driving),
    ];

    /// <summary>What <see cref="MenuKeys"/> should be for a profile saved before it existed.</summary>
    internal static bool DefaultMenuKeys(string name, Layout layout) =>
        Starters.FirstOrDefault(p => p.Name == name)?.MenuKeys
        ?? (layout.TryGet(Keys.Left, out var left) && left == PadControl.LeftLeft);
}

/// <param name="Profile">Set only when this keyboard uses a different profile from everyone else.</param>
/// <param name="KeyboardOnly">The game reads this keyboard itself, so its controller presses nothing.</param>
public sealed record KeyboardSettings(string? Profile = null, InputDevice? Mouse = null, bool KeyboardOnly = false);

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
