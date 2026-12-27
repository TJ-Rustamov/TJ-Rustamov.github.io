namespace CouchKeys.App;

public enum ControllerOnlyState
{
    /// <summary>Bluetooth, built in, or not a standard USB keyboard.</summary>
    Unavailable,
    Off,
    On,
}

/// <summary>
/// Takes a USB keyboard away from Windows, so no game can see it as a keyboard and it exists only as its controller.
/// </summary>
public interface IControllerOnly
{
    ControllerOnlyState StateOf(string keyboardId);

    /// <summary>
    /// For the keyboard someone also types on: switches it back and forth. Does nothing on a keyboard that was taken for
    /// good, so other players can't leave their controllers by accident.
    /// </summary>
    Task SwitchByKey(string keyboardId);

    /// <summary>It is given back when the app closes, or with Ctrl+F1.</summary>
    bool IsBorrowed(string keyboardId) => false;

    /// <exception cref="InvalidOperationException">With a message for the player.</exception>
    Task Set(string keyboardId, bool on);

    /// <summary>A state may have changed. Raised on any thread.</summary>
    event Action? Changed;
}
