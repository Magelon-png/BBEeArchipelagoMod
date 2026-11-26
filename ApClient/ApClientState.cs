namespace BbEeArchipelagoMod.Client;

/// <summary>
/// Connection state of the Archipelago facade (issue #72, discovery 22 §5.1).
/// It is ephemeral: a launch always starts from <see cref="Disabled"/> or
/// <see cref="Idle"/> and never restores a previous socket.
/// </summary>
public enum ApClientState
{
    /// <summary>AP mode is off; no socket and no retry.</summary>
    Disabled,

    /// <summary>AP mode is on, waiting for a usable save namespace or a manual connect.</summary>
    Idle,

    /// <summary>A connect worker is running; one attempt under the outer watchdog.</summary>
    Connecting,

    /// <summary>The session is alive and packets may flow.</summary>
    Connected,

    /// <summary>A transient failure; a retry is scheduled after the backoff delay.</summary>
    Backoff,

    /// <summary>A terminal identity/config error; no retry until the player acts.</summary>
    Blocked
}
