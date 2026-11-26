using BepInEx.Configuration;
using BbEeArchipelagoMod.Runtime;

namespace BbEeArchipelagoMod.Config;

/// <summary>
/// BepInEx configuration for the mod. This is the only supported editor for the
/// connection settings at boot; the in-game screen (#89) writes this same file.
/// </summary>
/// <remarks>
/// The password is a plain string entry because the AP protocol needs it. It is
/// deliberately absent from <see cref="Summary"/> and every log helper.
/// </remarks>
public sealed class ApConfig
{
    public const string DefaultGame = "BlazBlue Entropy Effect";

    public ApConfig(ConfigFile file)
    {
        File = file;

        EnableArchipelago = file.Bind(
            "General",
            "EnableArchipelago",
            false,
            "Enable Archipelago mode. Requires a valid seed before launch; see the discovery 06 save-isolation rules.");

        Seed = file.Bind(
            "General",
            "Seed",
            string.Empty,
            "Archipelago room seed name as reported by the server (Connected.seed), not the generator's --seed value. Becomes the Ap/<seed>/ save folder. Must be a single safe path segment; changing it requires a game restart.");

        AutoConnect = file.Bind(
            "General",
            "AutoConnect",
            true,
            "Connect and log in automatically after the plugin and save system are ready.");

        Host = file.Bind(
            "Client",
            "Host",
            "archipelago.gg",
            "Archipelago server host name or IP address.");

        Port = file.Bind(
            "Client",
            "Port",
            38281,
            new ConfigDescription(
                "Archipelago server port.",
                new AcceptableValueRange<int>(1, 65535)));

        UseTls = file.Bind(
            "Client",
            "UseTls",
            false,
            "Use wss:// instead of ws://. Required behind a TLS reverse proxy.");

        SlotName = file.Bind(
            "Client",
            "SlotName",
            string.Empty,
            "Archipelago slot name (the player name in the room).");

        Password = file.Bind(
            "Client",
            "Password",
            string.Empty,
            "Optional Archipelago room password. Stored in plain text in this file; never written to logs, the session sidecar or the save.");

        Game = file.Bind(
            "Client",
            "Game",
            DefaultGame,
            "Archipelago game name. Must match the AP world; a typo is a terminal InvalidGame. Only change it for local testing.");

        DeathLink = file.Bind(
            "Client",
            "DeathLink",
            false,
            "Enable the DeathLink tag. The world option still decides whether the seed uses it.");

        ConnectTimeoutSeconds = file.Bind(
            "Client",
            "ConnectTimeoutSeconds",
            10,
            new ConfigDescription(
                "Outer watchdog around the library's blocking connect/login call.",
                new AcceptableValueRange<int>(1, 120)));

        SendTimeoutSeconds = file.Bind(
            "Client",
            "SendTimeoutSeconds",
            3,
            new ConfigDescription(
                "How long a sender packet may block before the session is invalidated.",
                new AcceptableValueRange<int>(1, 60)));

        ReconnectInitialSeconds = file.Bind(
            "Client",
            "ReconnectInitialSeconds",
            1,
            new ConfigDescription(
                "First reconnect backoff delay.",
                new AcceptableValueRange<int>(1, 60)));

        ReconnectMaxSeconds = file.Bind(
            "Client",
            "ReconnectMaxSeconds",
            30,
            new ConfigDescription(
                "Maximum reconnect backoff delay.",
                new AcceptableValueRange<int>(1, 300)));

        MaxPacketsPerFrame = file.Bind(
            "Client",
            "MaxPacketsPerFrame",
            100,
            new ConfigDescription(
                "Per-frame budget for the main-thread packet pump.",
                new AcceptableValueRange<int>(1, 10_000)));

        ClientDebug = file.Bind(
            "Client",
            "Debug",
            false,
            "Verbose client diagnostics. Prefer the narrower Diagnostics switches below.");

        UiEnabled = file.Bind(
            "UI",
            "Enabled",
            true,
            "Enable the in-game Archipelago surface.");

        ShowStatusChip = file.Bind(
            "UI",
            "ShowStatusChip",
            true,
            "Show the status chip outside a run.");

        ShowInRunChip = file.Bind(
            "UI",
            "ShowInRunChip",
            false,
            "Show the text status chip during an individual Breed run. The in-run dot remains available.");

        Hotkey = file.Bind(
            "UI",
            "Hotkey",
            "F1",
            "Details-panel hotkey (UnityEngine.KeyCode name, for example F1 or F9).");

        Scale = file.Bind(
            "UI",
            "Scale",
            1.0f,
            new ConfigDescription(
                "Overlay scale multiplier.",
                new AcceptableValueRange<float>(0.5f, 2.0f)));

        Anchor = file.Bind(
            "UI",
            "Anchor",
            "top-right",
            "Overlay anchor: top-left, top-right, bottom-left, bottom-right.");

        NativeToasts = file.Bind(
            "UI",
            "NativeToasts",
            true,
            "Use the game's native MessageRoller for transient notifications.");

        ShowLocationToasts = file.Bind(
            "UI",
            "ShowLocationToasts",
            false,
            "Toast every local location check. Off by default; the F1 panel always records recent checks.");

        ToastDurationItem = file.Bind(
            "UI",
            "ToastDurationItem",
            2.0f,
            new ConfigDescription(
                "Native toast duration for item messages, in seconds.",
                new AcceptableValueRange<float>(1f, 10f)));

        ToastDurationEvent = file.Bind(
            "UI",
            "ToastDurationEvent",
            3.0f,
            new ConfigDescription(
                "Native toast duration for connection, trap, DeathLink and error messages, in seconds.",
                new AcceptableValueRange<float>(1f, 10f)));

        MaxQueuedEvents = file.Bind(
            "UI",
            "MaxQueuedEvents",
            64,
            new ConfigDescription(
                "Maximum queued UI notices. Routine toasts are dropped first when the queue is full.",
                new AcceptableValueRange<int>(8, 512)));

        VerbosePacketLog = file.Bind(
            "Diagnostics",
            "VerbosePacketLog",
            false,
            "Log every Archipelago packet type and length. Never logs payloads containing a password.");

        VerboseJsLog = file.Bind(
            "Diagnostics",
            "VerboseJsLog",
            false,
            "Log JS install/eval results and failures.");

        LogItemStream = file.Bind(
            "Diagnostics",
            "LogItemStream",
            false,
            "Log the ordered item-stream cursor and item keys. Avoid in normal play.");

        UiSelfTest = file.Bind(
            "Diagnostics",
            "UiSelfTest",
            false,
            "Diagnostics only: enable a hotkey that publishes synthetic UI events (toasts/dialogs).");

        UiSelfTestKey = file.Bind(
            "Diagnostics",
            "UiSelfTestKey",
            "F10",
            "Hotkey for the diagnostics-only UI event injector (UnityEngine.KeyCode name).");

        ClientSelfTest = file.Bind(
            "Diagnostics",
            "ClientSelfTest",
            false,
            "Diagnostics only: enable a hotkey that queues a numeric AP location check to exercise the client sender, pending-check and timeout paths.");

        ClientSelfTestKey = file.Bind(
            "Diagnostics",
            "ClientSelfTestKey",
            "F9",
            "Hotkey for the diagnostics-only client location check (UnityEngine.KeyCode name).");

        ClientSelfTestTimeoutKey = file.Bind(
            "Diagnostics",
            "ClientSelfTestTimeoutKey",
            "F8",
            "Hotkey for the diagnostics-only send-timeout probe (a large Say packet through the bounded sender).");

        ClientSelfTestLocationId = file.Bind(
            "Diagnostics",
            "ClientSelfTestLocationId",
            6300001L,
            "First numeric AP location id sent by the diagnostics-only client hotkey; each press increments by one. The ChecksFinder test room uses 81000+, for example 81002 for Tile 3.");

        ApplyLoggingFlags();
    }

    public ConfigFile File { get; }

    // General
    public ConfigEntry<bool> EnableArchipelago { get; }
    public ConfigEntry<string> Seed { get; }
    public ConfigEntry<bool> AutoConnect { get; }

    // Client
    public ConfigEntry<string> Host { get; }
    public ConfigEntry<int> Port { get; }
    public ConfigEntry<bool> UseTls { get; }
    public ConfigEntry<string> SlotName { get; }
    public ConfigEntry<string> Password { get; }
    public ConfigEntry<string> Game { get; }
    public ConfigEntry<bool> DeathLink { get; }
    public ConfigEntry<int> ConnectTimeoutSeconds { get; }
    public ConfigEntry<int> SendTimeoutSeconds { get; }
    public ConfigEntry<int> ReconnectInitialSeconds { get; }
    public ConfigEntry<int> ReconnectMaxSeconds { get; }
    public ConfigEntry<int> MaxPacketsPerFrame { get; }
    public ConfigEntry<bool> ClientDebug { get; }

    // UI
    public ConfigEntry<bool> UiEnabled { get; }
    public ConfigEntry<bool> ShowStatusChip { get; }
    public ConfigEntry<bool> ShowInRunChip { get; }
    public ConfigEntry<string> Hotkey { get; }
    public ConfigEntry<float> Scale { get; }
    public ConfigEntry<string> Anchor { get; }
    public ConfigEntry<bool> NativeToasts { get; }
    public ConfigEntry<bool> ShowLocationToasts { get; }
    public ConfigEntry<float> ToastDurationItem { get; }
    public ConfigEntry<float> ToastDurationEvent { get; }
    public ConfigEntry<int> MaxQueuedEvents { get; }

    // Diagnostics
    public ConfigEntry<bool> VerbosePacketLog { get; }
    public ConfigEntry<bool> VerboseJsLog { get; }
    public ConfigEntry<bool> LogItemStream { get; }
    public ConfigEntry<bool> UiSelfTest { get; }
    public ConfigEntry<string> UiSelfTestKey { get; }
    public ConfigEntry<bool> ClientSelfTest { get; }
    public ConfigEntry<string> ClientSelfTestKey { get; }
    public ConfigEntry<string> ClientSelfTestTimeoutKey { get; }
    public ConfigEntry<long> ClientSelfTestLocationId { get; }

    /// <summary>
    /// Reloads the BepInEx file and re-applies the diagnostics switches. Returns
    /// false (and logs) instead of throwing when the file is malformed.
    /// </summary>
    public bool Reload()
    {
        try
        {
            File.Reload();
            ApplyLoggingFlags();
            ApLog.Info("Config", $"reloaded {File.ConfigFilePath}");
            ApLog.Info("Config", Summary());
            return true;
        }
        catch (System.Exception exception)
        {
            ApLog.Exception("Config", "reload failed; keeping the previous values", exception);
            return false;
        }
    }

    /// <summary>Config summary that never contains the password or any secret value.</summary>
    public string Summary()
        => $"enabled={EnableArchipelago.Value} " +
           $"seed={(string.IsNullOrWhiteSpace(Seed.Value) ? "<unset>" : Seed.Value)} " +
           $"autoConnect={AutoConnect.Value} " +
           $"host={Host.Value}:{Port.Value} tls={UseTls.Value} " +
           $"slot={(string.IsNullOrWhiteSpace(SlotName.Value) ? "<unset>" : SlotName.Value)} " +
           $"password={ApLog.MaskSecret(Password.Value)} " +
           $"deathLink={DeathLink.Value} game={Game.Value} " +
           $"ui={UiEnabled.Value} hotkey={Hotkey.Value} " +
           $"showChip={ShowStatusChip.Value} showInRun={ShowInRunChip.Value} " +
           $"locationToasts={ShowLocationToasts.Value} nativeToasts={NativeToasts.Value} " +
           $"toastItem={ToastDurationItem.Value:0.#}s toastEvent={ToastDurationEvent.Value:0.#}s " +
           $"maxUiQueue={MaxQueuedEvents.Value} " +
           $"verbosePacket={VerbosePacketLog.Value} verboseJs={VerboseJsLog.Value} " +
           $"logItems={LogItemStream.Value} uiSelfTest={UiSelfTest.Value} " +
           $"clientSelfTest={ClientSelfTest.Value}";

    private void ApplyLoggingFlags()
    {
        ApLog.VerbosePacketLog = VerbosePacketLog.Value;
        ApLog.VerboseJsLog = VerboseJsLog.Value;
        ApLog.LogItemStream = LogItemStream.Value;
    }
}
