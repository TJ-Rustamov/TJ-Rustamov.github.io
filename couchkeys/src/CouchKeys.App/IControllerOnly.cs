namespace CouchKeys.App;

/// <summary>
/// Takes USB keyboards away from Windows, so no game can see them as keyboards and they exist only as controllers. It does
/// so by itself, for everyone who joins except the one player who keeps a normal keyboard.
/// </summary>
public interface IControllerOnly
{
    bool IsTaken(string keyboardId);

    /// <summary>A keyboard is being switched right now.</summary>
    bool Busy { get; }

    /// <summary>Why the last switch failed, for the players.</summary>
    string? Problem { get; }

    /// <summary>Makes every keyboard normal again and takes no more. For when the app closes.</summary>
    /// <exception cref="InvalidOperationException">With a message for the player.</exception>
    Task GiveAllBack();

    /// <summary>Something may have changed. Raised on any thread.</summary>
    event Action? Changed;
}
