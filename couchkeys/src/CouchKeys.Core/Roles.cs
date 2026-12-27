namespace CouchKeys.Core;

/// <summary>
/// Decides who keeps a keyboard Windows can see. Exactly one player does, normally the first to join: Windows can't tell
/// games apart keyboards it can see, but with just one left, all its keys are known to be that player's.
/// </summary>
public static class Roles
{
    /// <summary>The next keyboard to take away from Windows, or null when nothing needs to change.</summary>
    public static string? NextToTake(IReadOnlyList<PlayerView?> players, Func<string, bool> isTaken, Func<string, bool> canTake)
    {
        var normal = Normal(players, isTaken);
        // A Bluetooth keyboard can't be taken, so if there is one, it is the one to keep.
        var keep = normal.FirstOrDefault(id => !canTake(id)) ?? normal.FirstOrDefault();
        return normal.FirstOrDefault(id => id != keep && canTake(id));
    }

    /// <summary>The player whose keyboard Windows can see, or null when there is none or more than one.</summary>
    public static InputDevice? Typist(IReadOnlyList<PlayerView?> players, Func<string, bool> isTaken) =>
        Normal(players, isTaken) is [var only] ? players.First(p => p?.Keyboard.Id == only)!.Keyboard : null;

    public static IReadOnlyList<string> Normal(IReadOnlyList<PlayerView?> players, Func<string, bool> isTaken) =>
        [.. players.Where(p => p is { Connected: true } && !isTaken(p.Keyboard.Id)).Select(p => p!.Keyboard.Id)];
}

/// <summary>Decides which of the typist's keys a game may not see. A key always ends the way it began.</summary>
public sealed class KeyCatcher
{
    private readonly HashSet<int> _caught = [], _passed = [];

    /// <param name="catching">A game is in front and controllers are on.</param>
    /// <param name="alt">Alt is down. Its shortcuts always work, so nobody is ever stuck in a game.</param>
    /// <returns>True when the key is for the controller only.</returns>
    public bool Catch(int key, bool down, bool catching, bool alt)
    {
        if (!down)
        {
            _passed.Remove(key);
            return _caught.Remove(key);
        }
        if (_caught.Contains(key)) return true;
        if (!catching || alt || key is Keys.LeftAlt or Keys.RightAlt || _passed.Contains(key))
        {
            _passed.Add(key);
            return false;
        }
        return _caught.Add(key);
    }
}
