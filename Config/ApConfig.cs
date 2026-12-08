using System;
using System.Collections.Generic;
using System.Text;
using BepInEx.Configuration;
using BbEeArchipelagoMod.Runtime;

namespace BbEeArchipelagoMod.Config;

/// <summary>
/// BepInEx configuration for the mod. This is the only supported editor for the
/// connection settings at boot; the in-game screen (#89) writes this same file.
/// </summary>
/// <remarks>
/// The password is not a config entry: it lives in <see cref="ApSecrets"/> for the
/// session only. The server-provided seed is a hidden cache written after login.
/// </remarks>
public sealed class ApConfig
{
    public const string DefaultGame = "BlazBlue Entropy Effect";

    public ApConfig(ConfigFile file)
    {
        File = file;

        // Hidden cache written by the AP client after login. The server is the seed
        // authority; the login screen does not edit this.
        Seed = file.Bind(
            "General",
            "Seed",
            string.Empty,
            "Cached Archipelago room seed name as reported by the server (Connected.seed). Not edited by the login screen.");

        PasswordRequired = file.Bind(
            "General",
            "PasswordRequired",
            false,
            "Reminder that the room needs a session password. The password itself is never persisted; the login screen opens when this is set and no session password is present.");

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
            true,
            "Use wss:// instead of ws://. The login screen defaults to wss:// and accepts an explicit ws:// prefix for local servers.");

        SlotName = file.Bind(
            "Client",
            "SlotName",
            string.Empty,
            "Archipelago slot name (the player name in the room).");

        Game = file.Bind(
            "Client",
            "Game",
            DefaultGame,
            "Archipelago game name. Must match the AP world; a typo is a terminal InvalidGame. Only change it for local testing.");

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
            "Show the text status chip during an individual Mind Training session. The in-run dot remains available.");

        Hotkey = file.Bind(
            "UI",
            "Hotkey",
            "F1",
            "Details-panel hotkey (UnityEngine.KeyCode name, for example F1 or F9).");

        SettingsHotkey = file.Bind(
            "UI",
            "SettingsHotkey",
            "F9",
            "Login hotkey. It also opens automatically on the title when the login is not configured.");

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

        LogHotkey = file.Bind(
            "UI",
            "LogHotkey",
            "F3",
            "AP log panel hotkey (UnityEngine.KeyCode name). It opens a modal Received/Sent/Server events/Hints panel.");

        LogTabHotkey = file.Bind(
            "UI",
            "LogTabHotkey",
            "F11",
            "Cycle the AP log panel tabs while the panel is open.");

        ChatHotkey = file.Bind(
            "UI",
            "ChatHotkey",
            "F4",
            "Chat and command panel hotkey (UnityEngine.KeyCode name).");

        ProgressHotkey = file.Bind(
            "UI",
            "ProgressHotkey",
            "F2",
            "Per-character Archipelago progress screen hotkey (UnityEngine.KeyCode name). " +
            "It opens a read-only view of the per-character checks, potential lines and shared progress.");

        ChatMaxLines = file.Bind(
            "UI",
            "ChatMaxLines",
            200,
            new ConfigDescription(
                "Chat transcript lines kept in memory.",
                new AcceptableValueRange<int>(50, 1000)));

        ChatHistory = file.Bind(
            "UI",
            "ChatHistory",
            20,
            new ConfigDescription(
                "Sent chat lines recalled with Up/Down.",
                new AcceptableValueRange<int>(5, 50)));

#if BBEE_DIAGNOSTICS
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
            "F12",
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

        ClobberProbe = file.Bind(
            "Diagnostics",
            "ClobberProbe",
            false,
            "Diagnostics only: enable a hotkey that writes a harmless ClientCustomData field and calls ManualSave, to verify that the item ledger survives a later U.SetClientData whole-object write.");

        ClobberProbeKey = file.Bind(
            "Diagnostics",
            "ClobberProbeKey",
            "F7",
            "Hotkey for the diagnostics-only ledger clobber probe (UnityEngine.KeyCode name).");

        CharacterRepairProbe = file.Bind(
            "Diagnostics",
            "CharacterRepairProbe",
            false,
            "Diagnostics only: enable a hotkey that removes the save ledger's starting character from the live pack so the #75 repair grant can be exercised. Never enable in normal play.");

        CharacterRepairProbeKey = file.Bind(
            "Diagnostics",
            "CharacterRepairProbeKey",
            "F6",
            "Hotkey for the diagnostics-only character repair probe (UnityEngine.KeyCode name).");

        CharacterTokenProbe = file.Bind(
            "Diagnostics",
            "CharacterTokenProbe",
            false,
            "Diagnostics only: enable a hotkey that grants one character unlock token (Item 4001) through the mod's allow flag, so the hero-select conversion block can be tested. Never enable in normal play.");

        CharacterTokenProbeKey = file.Bind(
            "Diagnostics",
            "CharacterTokenProbeKey",
            "F5",
            "Hotkey for the diagnostics-only character token probe (UnityEngine.KeyCode name).");

        MindCurrencyProbe = file.Bind(
            "Diagnostics",
            "MindCurrencyProbe",
            false,
            "Diagnostics only: enable a hotkey that grants the mind level-up/crystal currency so the #77 crystal gate can be tested. Never enable in normal play.");

        MindCurrencyProbeKey = file.Bind(
            "Diagnostics",
            "MindCurrencyProbeKey",
            "Home",
            "Hotkey for the diagnostics-only mind currency probe (UnityEngine.KeyCode name).");

        MindCurrencyAmount = file.Bind(
            "Diagnostics",
            "MindCurrencyAmount",
            10000,
            "Amount granted by the diagnostics-only mind currency probe for each currency resource.");

        GodMode = file.Bind(
            "Diagnostics",
            "GodMode",
            false,
            "Diagnostics only: Breed God mode for testing long runs (no player HP loss, scaled monster damage). Never enable in normal play. An empty godmode.off file in BepInEx/config/BbEeArchipelagoMod/ disables it instantly.");

        GodModeKey = file.Bind(
            "Diagnostics",
            "GodModeKey",
            "F8",
            "Hotkey toggling the diagnostics-only Breed God mode (UnityEngine.KeyCode name).");

        GodModeDamageMultiplier = file.Bind(
            "Diagnostics",
            "GodModeDamageMultiplier",
            5,
            new ConfigDescription(
                "Monster HP/shield loss multiplier while the diagnostics-only Breed God mode is active.",
                new AcceptableValueRange<int>(1, 100)));

        RoomFinishProbe = file.Bind(
            "Diagnostics",
            "RoomFinishProbe",
            false,
            "Diagnostics only: enable a hotkey that calls the vanilla Breed FinishStage() for the current room. Use it to recover a room that did not complete. Never enable in normal play.");

        RoomFinishProbeKey = file.Bind(
            "Diagnostics",
            "RoomFinishProbeKey",
            "F6",
            "Hotkey for the diagnostics-only current-room finish probe (UnityEngine.KeyCode name).");

        RebornProbe = file.Bind(
            "Diagnostics",
            "RebornProbe",
            false,
            "Diagnostics only: enable a hotkey that adds one reborn stack to the current individual Breed player. Use it for the DeathLink reborn test (#85). Never enable in normal play. Do not enable together with CharacterTokenProbe, which also defaults to F5.");

        RebornProbeKey = file.Bind(
            "Diagnostics",
            "RebornProbeKey",
            "F5",
            "Hotkey for the diagnostics-only reborn stack probe (UnityEngine.KeyCode name).");

        ZoneRepairProbe = file.Bind(
            "Diagnostics",
            "ZoneRepairProbe",
            false,
            "Diagnostics only: enable a hotkey that removes one zone from the ledger so the #78 restore gate can be tested. Never enable in normal play.");

        ZoneRepairProbeKey = file.Bind(
            "Diagnostics",
            "ZoneRepairProbeKey",
            "F7",
            "Hotkey for the diagnostics-only zone repair probe (UnityEngine.KeyCode name). Do not enable together with ClobberProbe, which also defaults to F7.");

        ZoneRepairZone = file.Bind(
            "Diagnostics",
            "ZoneRepairZone",
            0,
            "Zone removed by the diagnostics-only repair probe; 0 removes the highest unlocked zone.");

        ClearProbe = file.Bind(
            "Diagnostics",
            "ClearProbe",
            false,
            "Diagnostics only: enable a hotkey that adds one completed clear to the save ledger, for the #83 disconnected-goal test. Never enable in normal play.");

        ClearProbeKey = file.Bind(
            "Diagnostics",
            "ClearProbeKey",
            "Insert",
            "Hotkey for the diagnostics-only clear probe (UnityEngine.KeyCode name).");

        ClearProbeActor = file.Bind(
            "Diagnostics",
            "ClearProbeActor",
            0,
            "Actor id added by the diagnostics-only clear probe; 0 selects the first catalog actor without a clear.");
#else
        // Release builds do not bind the Diagnostics section at all (#122); a stale
        // section left by a Debug build is removed from the file so it cannot advertise
        // or re-enable a probe.
        RemoveDiagnosticsEntries();
#endif

        ApplyLoggingFlags();
#if BBEE_DIAGNOSTICS
        MigrateClientSelfTestKey();
        MigrateMindCurrencyProbeKey();
#endif
        ValidateUiHotkeys();
        RemoveLegacyEntries();
    }

    public ConfigFile File { get; }

    // General
    public ConfigEntry<string> Seed { get; }
    public ConfigEntry<bool> PasswordRequired { get; }

    // Client
    public ConfigEntry<string> Host { get; }
    public ConfigEntry<int> Port { get; }
    public ConfigEntry<bool> UseTls { get; }
    public ConfigEntry<string> SlotName { get; }
    public ConfigEntry<string> Game { get; }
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
    public ConfigEntry<string> SettingsHotkey { get; }
    public ConfigEntry<float> Scale { get; }
    public ConfigEntry<string> Anchor { get; }
    public ConfigEntry<bool> NativeToasts { get; }
    public ConfigEntry<bool> ShowLocationToasts { get; }
    public ConfigEntry<float> ToastDurationItem { get; }
    public ConfigEntry<float> ToastDurationEvent { get; }
    public ConfigEntry<int> MaxQueuedEvents { get; }
    public ConfigEntry<string> LogHotkey { get; }
    public ConfigEntry<string> LogTabHotkey { get; }
    public ConfigEntry<string> ChatHotkey { get; }
    public ConfigEntry<string> ProgressHotkey { get; }
    public ConfigEntry<int> ChatMaxLines { get; }
    public ConfigEntry<int> ChatHistory { get; }

#if BBEE_DIAGNOSTICS
    // Diagnostics (Debug builds only)
    public ConfigEntry<bool> VerbosePacketLog { get; }
    public ConfigEntry<bool> VerboseJsLog { get; }
    public ConfigEntry<bool> LogItemStream { get; }
    public ConfigEntry<bool> UiSelfTest { get; }
    public ConfigEntry<string> UiSelfTestKey { get; }
    public ConfigEntry<bool> ClientSelfTest { get; }
    public ConfigEntry<string> ClientSelfTestKey { get; }
    public ConfigEntry<string> ClientSelfTestTimeoutKey { get; }
    public ConfigEntry<long> ClientSelfTestLocationId { get; }
    public ConfigEntry<bool> ClobberProbe { get; }
    public ConfigEntry<string> ClobberProbeKey { get; }
    public ConfigEntry<bool> CharacterRepairProbe { get; }
    public ConfigEntry<string> CharacterRepairProbeKey { get; }
    public ConfigEntry<bool> CharacterTokenProbe { get; }
    public ConfigEntry<string> CharacterTokenProbeKey { get; }
    public ConfigEntry<bool> MindCurrencyProbe { get; }
    public ConfigEntry<string> MindCurrencyProbeKey { get; }
    public ConfigEntry<int> MindCurrencyAmount { get; }
    public ConfigEntry<bool> GodMode { get; }
    public ConfigEntry<string> GodModeKey { get; }
    public ConfigEntry<int> GodModeDamageMultiplier { get; }
    public ConfigEntry<bool> RoomFinishProbe { get; }
    public ConfigEntry<string> RoomFinishProbeKey { get; }
    public ConfigEntry<bool> RebornProbe { get; }
    public ConfigEntry<string> RebornProbeKey { get; }
    public ConfigEntry<bool> ZoneRepairProbe { get; }
    public ConfigEntry<string> ZoneRepairProbeKey { get; }
    public ConfigEntry<int> ZoneRepairZone { get; }
    public ConfigEntry<bool> ClearProbe { get; }
    public ConfigEntry<string> ClearProbeKey { get; }
    public ConfigEntry<int> ClearProbeActor { get; }
#endif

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

    public ApLoginSettings ReadLoginSettings() => ApLoginSettings.FromConfig(this);

    /// <summary>
    /// Writes the login fields edited by the in-game screen. The seed is a hidden
    /// server-provided cache; a connection identity change clears it so the next boot
    /// uses <c>Ap/_pending/</c> until the AP client learns the new seed. The password
    /// lives in <see cref="ApSecrets"/> only.
    /// </summary>
    public bool TryApplyLoginSettings(ApLoginSettings settings, out string error)
        => WriteLoginSettings(settings, validate: true, out error);

    /// <summary>Restores a previous login draft without re-validating it (rollback).</summary>
    public bool RestoreLoginSettings(ApLoginSettings settings, out string error)
        => WriteLoginSettings(settings, validate: false, out error);

    private bool WriteLoginSettings(ApLoginSettings settings, bool validate, out string error)
    {
        if (validate && !settings.TryValidate(out var validation))
        {
            error = validation?.StringKey ?? "login.error.invalid";
            return false;
        }

        var previous = ApLoginSettings.FromConfig(this);
        var previousSeed = Seed.Value ?? string.Empty;
        var previousPasswordRequired = PasswordRequired.Value;
        var previousSaveOnSet = File.SaveOnConfigSet;
        var identityChanged = !string.Equals(settings.NormalizedHost, previous.NormalizedHost, StringComparison.Ordinal)
                              || settings.Port != previous.Port
                              || settings.UseTls != previous.UseTls
                              || !string.Equals(settings.NormalizedSlot, previous.NormalizedSlot, StringComparison.Ordinal);

        try
        {
            File.SaveOnConfigSet = false;

            Host.Value = settings.NormalizedHost;
            Port.Value = settings.Port;
            UseTls.Value = settings.UseTls;
            SlotName.Value = settings.NormalizedSlot;
            PasswordRequired.Value = !string.IsNullOrEmpty(settings.Password);

            if (identityChanged)
                Seed.Value = string.Empty;

            File.Save();
            ScrubLegacyEntriesFile(File.ConfigFilePath, out _);
            ReloadQuietly();
            ApSecrets.SetPassword(settings.Password);

            ApLog.Info("Config", $"login settings saved: {Summary()}");
            if (identityChanged)
                ApLog.Info("Config", "connection identity changed; the cached server seed was cleared.");

            error = string.Empty;
            return true;
        }
        catch (Exception exception)
        {
            error = "login.error.config_save";
            ApLog.Exception("Config", "login settings could not be saved", exception);

            try
            {
                File.SaveOnConfigSet = false;
                Host.Value = previous.Host;
                Port.Value = previous.Port;
                UseTls.Value = previous.UseTls;
                SlotName.Value = previous.SlotName;
                Seed.Value = previousSeed;
                PasswordRequired.Value = previousPasswordRequired;
                File.Save();
                ReloadQuietly();
                ApSecrets.SetPassword(previous.Password);
            }
            catch (Exception restoreException)
            {
                ApLog.Exception("Config", "failed to restore the previous login settings", restoreException);
            }

            return false;
        }
        finally
        {
            File.SaveOnConfigSet = previousSaveOnSet;
        }
    }

    /// <summary>
    /// Stores the server-provided seed after login (#72). The client owns the
    /// in-process namespace switch and game reload; this is the next-boot cache.
    /// </summary>
    public bool SetCachedSeed(string? seed, out string error)
    {
        var normalized = (seed ?? string.Empty).Trim();

        if (string.Equals(normalized, ApMode.PendingSeed, StringComparison.Ordinal))
        {
            error = "the staging seed is reserved";
            return false;
        }

        if (normalized.Length > 0 && !ApMode.IsValidSeed(normalized, out var reason))
        {
            error = $"invalid seed ({reason})";
            return false;
        }

        var previous = Seed.Value ?? string.Empty;
        var previousSaveOnSet = File.SaveOnConfigSet;

        try
        {
            File.SaveOnConfigSet = false;
            Seed.Value = normalized;
            File.Save();
            ReloadQuietly();
            error = string.Empty;
            ApLog.Info("Config", $"cached server seed={(normalized.Length == 0 ? "<cleared>" : normalized)}");
            return true;
        }
        catch (Exception exception)
        {
            Seed.Value = previous;
            error = "login.error.config_save";
            ApLog.Exception("Config", "cached server seed could not be saved", exception);
            return false;
        }
        finally
        {
            File.SaveOnConfigSet = previousSaveOnSet;
        }
    }

    /// <summary>
    /// Remembers only that the room needs a password (never the password itself). The
    /// first-run gate uses it to reopen the login screen when the session secret is
    /// missing.
    /// </summary>
    public bool SetPasswordRequired(bool required, out string error)
    {
        if (PasswordRequired.Value == required)
        {
            error = string.Empty;
            return true;
        }

        var previous = PasswordRequired.Value;
        var previousSaveOnSet = File.SaveOnConfigSet;

        try
        {
            File.SaveOnConfigSet = false;
            PasswordRequired.Value = required;
            File.Save();
            error = string.Empty;
            return true;
        }
        catch (Exception exception)
        {
            PasswordRequired.Value = previous;
            error = "login.error.config_save";
            ApLog.Exception("Config", "password-required flag could not be saved", exception);
            return false;
        }
        finally
        {
            File.SaveOnConfigSet = previousSaveOnSet;
        }
    }

    /// <summary>Config summary that never contains the password or any secret value.</summary>
    public string Summary()
        => $"active={!string.IsNullOrWhiteSpace(SlotName.Value)} " +
           $"seed={(string.IsNullOrWhiteSpace(Seed.Value) ? "<none>" : Seed.Value)} " +
           $"host={Host.Value}:{Port.Value} tls={UseTls.Value} " +
           $"slot={(string.IsNullOrWhiteSpace(SlotName.Value) ? "<unset>" : SlotName.Value)} " +
           $"password=<not persisted set={ApSecrets.HasPassword}> required={PasswordRequired.Value} " +
           $"game={Game.Value} " +
           $"ui={UiEnabled.Value} hotkey={Hotkey.Value} settingsHotkey={SettingsHotkey.Value} " +
           $"logHotkey={LogHotkey.Value} logTabHotkey={LogTabHotkey.Value} chatHotkey={ChatHotkey.Value} " +
           $"progressHotkey={ProgressHotkey.Value} " +
           $"showChip={ShowStatusChip.Value} showInRun={ShowInRunChip.Value} " +
           $"locationToasts={ShowLocationToasts.Value} nativeToasts={NativeToasts.Value} " +
           $"toastItem={ToastDurationItem.Value:0.#}s toastEvent={ToastDurationEvent.Value:0.#}s " +
           $"maxUiQueue={MaxQueuedEvents.Value} " +
#if BBEE_DIAGNOSTICS
           $"verbosePacket={VerbosePacketLog.Value} verboseJs={VerboseJsLog.Value} " +
           $"logItems={LogItemStream.Value} uiSelfTest={UiSelfTest.Value} " +
           $"clientSelfTest={ClientSelfTest.Value} godmode={GodMode.Value} " +
           $"zoneRepair={ZoneRepairProbe.Value} " +
#endif
           $"build={ApVersion.BuildConfiguration.ToLowerInvariant()}";

    // Keys from the pre-#89 model. The password is session-only, AP is active when the
    // slot is set, auto-connect is always on, and DeathLink comes from slot_data.
    private static readonly Dictionary<string, HashSet<string>> LegacyEntries =
        new(StringComparer.OrdinalIgnoreCase)
        {
            ["General"] = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            {
                "EnableArchipelago",
                "AutoConnect"
            },
            ["Client"] = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            {
                "Password",
                "DeathLink"
            }
        };

    private void RemoveLegacyEntries()
    {
        try
        {
            if (!ScrubLegacyEntriesFile(File.ConfigFilePath, out var legacyPassword))
                return;

            ReloadQuietly();
            ApLog.Info("Config", "removed legacy connection keys; login is now host:port + password + slot.");

            if (legacyPassword && !PasswordRequired.Value)
            {
                // The old plaintext password is gone, but remember that the room needs
                // one so the login screen auto-opens on the next launch.
                PasswordRequired.Value = true;
                File.Save();
                ApLog.Info("Config", "marked the room as password-required after removing the legacy password.");
            }
        }
        catch (Exception exception)
        {
            ApLog.Warn("Config", $"could not clean the legacy connection keys: {exception.Message}");
        }
    }

#if BBEE_DIAGNOSTICS
    /// <summary>
    /// F9 is the #89 login hotkey. #72's diagnostics-only self-test previously
    /// defaulted to F9; move an old value out of the way so both cannot fire.
    /// </summary>
    private void MigrateClientSelfTestKey()
    {
        if (!string.Equals(ClientSelfTestKey.Value?.Trim(), "F9", StringComparison.OrdinalIgnoreCase))
            return;

        try
        {
            ClientSelfTestKey.Value = "F12";
            File.Save();
            ApLog.Info("Config", "migrated Diagnostics/ClientSelfTestKey from F9 to F12 (F9 is the login hotkey).");
        }
        catch (Exception exception)
        {
            ApLog.Warn("Config", $"could not migrate Diagnostics/ClientSelfTestKey: {exception.Message}");
        }
    }

    /// <summary>
    /// F2 is the #131 progress screen in both build configurations. The #77 currency
    /// probe used to default to F2; move a value left by an older Debug build so one key
    /// never has two actions.
    /// </summary>
    private void MigrateMindCurrencyProbeKey()
    {
        if (!string.Equals(MindCurrencyProbeKey.Value?.Trim(), "F2", StringComparison.OrdinalIgnoreCase))
            return;

        try
        {
            MindCurrencyProbeKey.Value = "Home";
            File.Save();
            ApLog.Info("Config", "migrated Diagnostics/MindCurrencyProbeKey from F2 to Home (F2 is the progress screen).");
        }
        catch (Exception exception)
        {
            ApLog.Warn("Config", $"could not migrate Diagnostics/MindCurrencyProbeKey: {exception.Message}");
        }
    }
#endif

    /// <summary>
    /// Rejects or migrates a UI log/chat hotkey that collides with another mod binding
    /// (the #89 login/details keys, the diagnostics injectors, or another new key).
    /// Each conflict is logged and the conflicting entry falls back to an unused key.
    /// </summary>
    private void ValidateUiHotkeys()
    {
        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        AddHotkey(used, Hotkey);
        AddHotkey(used, SettingsHotkey);
#if BBEE_DIAGNOSTICS
        AddHotkey(used, UiSelfTestKey);
        AddHotkey(used, ClientSelfTestKey);
        AddHotkey(used, ClientSelfTestTimeoutKey);
        AddHotkey(used, ClobberProbeKey);
        AddHotkey(used, MindCurrencyProbeKey);
#endif

        var changed = false;
        changed |= EnsureHotkey(LogHotkey, "F3", "UI/LogHotkey", used);
        changed |= EnsureHotkey(ChatHotkey, "F4", "UI/ChatHotkey", used);
        changed |= EnsureHotkey(LogTabHotkey, "F11", "UI/LogTabHotkey", used);
        changed |= EnsureHotkey(ProgressHotkey, "F2", "UI/ProgressHotkey", used);

        if (!changed)
            return;

        try
        {
            File.Save();
        }
        catch (Exception exception)
        {
            ApLog.Warn("Config", $"could not save the repaired UI hotkeys: {exception.Message}");
        }
    }

    private static void AddHotkey(HashSet<string> used, ConfigEntry<string>? entry)
    {
        var value = entry?.Value?.Trim();
        if (!string.IsNullOrEmpty(value))
            used.Add(value!);
    }

    private static bool EnsureHotkey(
        ConfigEntry<string> entry,
        string fallback,
        string label,
        HashSet<string> used)
    {
        var previous = entry.Value?.Trim() ?? string.Empty;
        if (!ApHotkeys.TryParse(previous, out _))
        {
            var replacement = PickUnusedHotkey(fallback, used);
            entry.Value = replacement;
            used.Add(replacement);
            ApLog.Warn("Config", $"invalid {label} '{previous}'; using {replacement}.");
            return true;
        }

        if (!used.Contains(previous))
        {
            used.Add(previous);
            return false;
        }

        var next = PickUnusedHotkey(fallback, used);
        entry.Value = next;
        used.Add(next);
        ApLog.Warn(
            "Config",
            $"UI hotkey conflict: {label}={previous} is already bound; using {next}.");
        return true;
    }

    private static string PickUnusedHotkey(string preferred, HashSet<string> used)
    {
        foreach (var candidate in new[] { preferred, "F3", "F4", "F5", "F6", "F11" })
        {
            if (!used.Contains(candidate))
                return candidate;
        }

        return preferred;
    }

    private void ReloadQuietly()
    {
        try
        {
            File.Reload();
            ApplyLoggingFlags();
        }
        catch (Exception exception)
        {
            ApLog.Exception("Config", "config reload after save failed", exception);
        }
    }

    private static bool ScrubLegacyEntriesFile(string path, out bool passwordPresent)
    {
        passwordPresent = false;

        if (string.IsNullOrEmpty(path) || !System.IO.File.Exists(path))
            return false;

        var lines = System.IO.File.ReadAllLines(path);
        var output = new List<string>(lines.Length);
        var section = string.Empty;
        var changed = false;

        foreach (var line in lines)
        {
            var trimmed = line.Trim();

            if (trimmed.StartsWith('[') && trimmed.EndsWith(']'))
            {
                section = trimmed[1..^1].Trim();
                output.Add(line);
                continue;
            }

            var separator = trimmed.IndexOf('=');
            if (separator > 0
                && LegacyEntries.TryGetValue(section, out var keys))
            {
                var key = trimmed[..separator].Trim();
                if (keys.Contains(key))
                {
                    if (string.Equals(section, "Client", StringComparison.OrdinalIgnoreCase)
                        && string.Equals(key, "Password", StringComparison.OrdinalIgnoreCase)
                        && separator + 1 < trimmed.Length
                        && !string.IsNullOrWhiteSpace(trimmed[(separator + 1)..]))
                    {
                        passwordPresent = true;
                    }

                    changed = true;
                    continue;
                }
            }

            output.Add(line);
        }

        if (!changed)
            return false;

        var temporary = path + ".ap-tmp";
        System.IO.File.WriteAllLines(temporary, output, new UTF8Encoding(false));

        try
        {
            System.IO.File.Replace(temporary, path, null);
        }
        catch
        {
            System.IO.File.Copy(temporary, path, true);
            System.IO.File.Delete(temporary);
        }

        return true;
    }

    private void ApplyLoggingFlags()
    {
#if BBEE_DIAGNOSTICS
        ApLog.VerbosePacketLog = VerbosePacketLog.Value;
        ApLog.VerboseJsLog = VerboseJsLog.Value;
        ApLog.LogItemStream = LogItemStream.Value;
#else
        // The Diagnostics section is not bound in a Release build (#122).
        ApLog.VerbosePacketLog = false;
        ApLog.VerboseJsLog = false;
        ApLog.LogItemStream = false;
#endif
    }

#if !BBEE_DIAGNOSTICS
    /// <summary>
    /// Drops a stale [Diagnostics] section left behind by a Debug build. The entries are
    /// not bound in Release, so keeping them would only confuse a user into thinking a
    /// probe can still be enabled there (#122).
    /// </summary>
    private void RemoveDiagnosticsEntries()
    {
        try
        {
            if (!ScrubSectionFile(File.ConfigFilePath, "Diagnostics"))
                return;

            ReloadQuietly();
            ApLog.Info("Config", "diagnostics entries are Debug-only; removed the [Diagnostics] section.");
        }
        catch (Exception exception)
        {
            ApLog.Warn("Config", $"could not remove the Debug-only diagnostics entries: {exception.Message}");
        }
    }

    private static bool ScrubSectionFile(string path, string sectionName)
    {
        if (string.IsNullOrEmpty(path) || !System.IO.File.Exists(path))
            return false;

        var lines = System.IO.File.ReadAllLines(path);
        var output = new List<string>(lines.Length);
        var inSection = false;
        var changed = false;

        foreach (var line in lines)
        {
            var trimmed = line.Trim();

            if (trimmed.StartsWith('[') && trimmed.EndsWith(']'))
            {
                inSection = string.Equals(trimmed[1..^1].Trim(), sectionName, StringComparison.OrdinalIgnoreCase);
                if (inSection)
                {
                    changed = true;
                    continue;
                }

                output.Add(line);
                continue;
            }

            if (inSection)
            {
                changed = true;
                continue;
            }

            output.Add(line);
        }

        if (!changed)
            return false;

        var temporary = path + ".ap-tmp";
        System.IO.File.WriteAllLines(temporary, output, new UTF8Encoding(false));

        try
        {
            System.IO.File.Replace(temporary, path, null);
        }
        catch
        {
            System.IO.File.Copy(temporary, path, true);
            System.IO.File.Delete(temporary);
        }

        return true;
    }
#endif
}
