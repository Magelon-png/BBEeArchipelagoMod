namespace BbEeArchipelagoMod.Config;

/// <summary>
/// Process-only secrets for the Archipelago connection (#89). The room password is
/// deliberately never written to the BepInEx config, the session sidecar, the save or
/// the log; the settings screen fills it for the current session only, and the AP
/// client (#72) reads it from here when it connects.
/// </summary>
public static class ApSecrets
{
    private static readonly object Sync = new();
    private static string _password = string.Empty;

    public static string Password
    {
        get
        {
            lock (Sync)
                return _password;
        }
    }

    public static bool HasPassword => Password.Length > 0;

    public static void SetPassword(string? password)
    {
        lock (Sync)
            _password = password ?? string.Empty;
    }

    public static void Clear()
    {
        lock (Sync)
            _password = string.Empty;
    }
}
