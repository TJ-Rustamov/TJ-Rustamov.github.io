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

    /// <exception cref="InvalidOperationException">With a message for the player.</exception>
    Task Set(string keyboardId, bool on);

    /// <summary>A state may have changed. Raised on any thread.</summary>
    event Action? Changed;
}
