using System;
using System.Collections.Generic;
using System.Text.Json;
using BbEeArchipelagoMod.Adoption;
using BbEeArchipelagoMod.Client;
using BbEeArchipelagoMod.Config;
using BbEeArchipelagoMod.Items;
using BbEeArchipelagoMod.Runtime;
using BbEeArchipelagoMod.Saves;
using UnityEngine;

namespace BbEeArchipelagoMod.UI;

/// <summary>Connection state shown by the status chip and the F1 details panel.</summary>
public enum ApUiConnectionState
{
    Disabled,
    Idle,
    Connecting,
    Connected,
    Backoff,
    Blocked
}

/// <summary>One queued UI instruction; the host renders it on the Unity thread.</summary>
public enum ApUiNoticeKind
{
    Toast,
    DialogOk,
    DialogYesNo
}

/// <summary>Consecutive notices in one group are collapsed into a single toast.</summary>
public enum ApUiBatchGroup
{
    None,
    Item,
    Location
}

public sealed class ApUiRecentItem
{
    public ApUiRecentItem(string name, ApUiItemType type, string detail)
    {
        Name = name;
        Type = type;
        Detail = detail;
    }

    public string Name { get; }
    public ApUiItemType Type { get; }
    public string Detail { get; }
}

public sealed class ApUiRecentCheck
{
    public ApUiRecentCheck(string name, string detail)
    {
        Name = name;
        Detail = detail;
    }

    public string Name { get; }
    public string Detail { get; }
}

public sealed class ApUiTrap
{
    public ApUiTrap(string name, string status, int rooms)
    {
        Name = name;
        Status = status;
        Rooms = rooms;
    }

    public string Name { get; }
    public string Status { get; set; }
    public int Rooms { get; set; }
}

/// <summary>
/// Mutable UI snapshot. It is written and read on the Unity main thread; producers
/// publish <see cref="ApEvent"/>s through <see cref="ApEventBus"/> instead of touching
/// this object directly. <see cref="Version"/> changes on every mutation so the
/// overlay can repaint only on state changes.
/// </summary>
public sealed class ApUiState
{
    public ApUiConnectionState Connection { get; internal set; } = ApUiConnectionState.Idle;
    public string Seed { get; internal set; } = string.Empty;
    public string Slot { get; internal set; } = string.Empty;
    public int Team { get; internal set; }
    public string Host { get; internal set; } = string.Empty;
    public int Port { get; internal set; }
    public bool Tls { get; internal set; }
    public string Game { get; internal set; } = string.Empty;
    public int BackoffSeconds { get; internal set; } = -1;
    public int ItemsReceived { get; internal set; }
    public int LocationsChecked { get; internal set; }
    public bool SaveLoaded { get; internal set; }
    public string SaveSlot { get; internal set; } = string.Empty;
    public ApSaveState SaveState { get; internal set; } = ApSaveState.Disabled;
    public string SaveBlockReason { get; internal set; } = string.Empty;
    public string ApPath { get; internal set; } = string.Empty;
    public string LastError { get; internal set; } = string.Empty;
    public bool Replay { get; internal set; }
    public string FillerBuffer { get; internal set; } = string.Empty;
    public List<ApUiRecentItem> RecentItems { get; } = new();
    public List<ApUiRecentCheck> RecentChecks { get; } = new();
    public List<ApUiTrap> Traps { get; } = new();

    /// <summary>Increments on every visible state change.</summary>
    public int Version { get; private set; }

    internal void Touch() => Version++;
}

/// <summary>One formatted UI instruction queued by the event processor.</summary>
public sealed class ApUiNotice
{
    private ApUiNotice(
        ApUiNoticeKind kind,
        string text,
        string subject,
        string detail,
        float duration,
        bool force,
        ApUiBatchGroup group,
        ApUiItemType itemType,
        string key,
        bool fatal,
        bool persistent,
        Action<bool>? onDialogResult)
    {
        Kind = kind;
        Text = text ?? string.Empty;
        Subject = subject ?? string.Empty;
        Detail = detail ?? string.Empty;
        Duration = duration;
        Force = force;
        Group = group;
        ItemType = itemType;
        Key = key ?? string.Empty;
        Fatal = fatal;
        Persistent = persistent;
        OnDialogResult = onDialogResult;
    }

    public ApUiNoticeKind Kind { get; }
    public string Text { get; }
    public string Subject { get; }
    public string Detail { get; }
    public float Duration { get; }
    public bool Force { get; }
    public ApUiBatchGroup Group { get; }
    public ApUiItemType ItemType { get; }
    public string Key { get; }
    public bool Fatal { get; }

    /// <summary>True when the dialog should be re-queued after a scene unload.</summary>
    public bool Persistent { get; }
    public Action<bool>? OnDialogResult { get; }

    public static ApUiNotice Toast(
        string text,
        float duration,
        bool force = false,
        ApUiBatchGroup group = ApUiBatchGroup.None,
        string? subject = null,
        string? detail = null,
        ApUiItemType itemType = ApUiItemType.Unknown,
        string? key = null)
        => new(
            ApUiNoticeKind.Toast,
            text,
            subject ?? string.Empty,
            detail ?? string.Empty,
            duration,
            force,
            group,
            itemType,
            key ?? string.Empty,
            false,
            false,
            null);

    public static ApUiNotice Dialog(
        string text,
        bool yesNo,
        Action<bool>? onResult = null,
        string? key = null,
        bool fatal = false,
        bool persistent = false)
        => new(
            yesNo ? ApUiNoticeKind.DialogYesNo : ApUiNoticeKind.DialogOk,
            text,
            string.Empty,
            string.Empty,
            0f,
            false,
            ApUiBatchGroup.None,
            ApUiItemType.Unknown,
            key ?? string.Empty,
            fatal,
            persistent,
            onResult);
}

/// <summary>
/// Unity-thread event processor and UI notice queue (#88). The runtime host drains
/// <see cref="ApEventBus"/> and forwards each event here. The processor owns the
/// display rules (replay suppression, batching groups, dedupe keys, adoption/error
/// prompts) so later feature issues only publish events; they never touch uGUI.
/// </summary>
public static class ApUiEvents
{
    private static readonly object Sync = new();
    private static readonly Queue<ApUiNotice> Notices = new();
    private static readonly ApChatLog ChatLog = new();

    private static ApConfig? _config;
    private static ApUiStrings? _strings;
    private static bool _replay;
    private static bool _foreignPrompted;
    private static bool _saveBlockDialogShown;
    private static bool _connectionExplicit;
    private static bool _reconnecting;
    private static string _lastSeed = string.Empty;
    private static DateTimeOffset _lastLocalCommandAt = DateTimeOffset.MinValue;

    /// <summary>Current UI snapshot. Read on the Unity main thread only.</summary>
    public static ApUiState State { get; private set; } = new();

    /// <summary>Chat transcript shared by the chat panel and the Server events tab (#103).</summary>
    public static ApChatLog Chat => ChatLog;

    public static void Configure(ApConfig config, ApUiStrings strings)
    {
        _config = config;
        _strings = strings;
        ChatLog.SetMaxLines(config.ChatMaxLines.Value);
    }

    /// <summary>
    /// Records a line the player sent to the server and adds it to the Server events tab.
    /// Kept for the 30 s CommandResult toast while the chat is closed (#103).
    /// </summary>
    public static void NoteLocalCommand(string line, string label)
    {
        if (!ApRuntimeHost.IsMainThread)
        {
            ApRuntimeHost.Post(() => NoteLocalCommand(line, label));
            return;
        }

        _lastLocalCommandAt = DateTimeOffset.UtcNow;
        var text = string.IsNullOrEmpty(label) ? line : label + ": " + line;
        ApUiLog.AddEvent("Command", text, ApLogEventSeverity.Info);
    }

    /// <summary>Enables or disables replay mode for the live item stream (#74).</summary>
    public static void SetReplay(bool replay)
    {
        if (!ApRuntimeHost.IsMainThread)
        {
            ApRuntimeHost.Post(() => SetReplay(replay));
            return;
        }

        if (_replay == replay)
            return;

        _replay = replay;
        State.Replay = replay;
        State.Touch();
    }

    /// <summary>Sets the filler buffer text shown in F1 (#78/#79).</summary>
    public static void SetFillerBuffer(string? text)
    {
        if (!ApRuntimeHost.IsMainThread)
        {
            ApRuntimeHost.Post(() => SetFillerBuffer(text));
            return;
        }

        var value = text ?? string.Empty;
        if (string.Equals(State.FillerBuffer, value, StringComparison.Ordinal))
            return;

        State.FillerBuffer = value;
        State.Touch();
    }

    /// <summary>Filler totals from the save ledger (#80).</summary>
    public static void SetFillerBuffer(int exchangePoints, int repairKits, int abilityPoints, int fragments)
    {
        var text = _strings?.Format(
                       "panel.filler_value",
                       ("ep", Math.Max(0, exchangePoints)),
                       ("repair", Math.Max(0, repairKits)),
                       ("ap", Math.Max(0, abilityPoints)),
                       ("frag", Math.Max(0, fragments)))
                   ?? $"EP received {exchangePoints} | Repair Kits received {repairKits} | " +
                      $"AP pending {abilityPoints} | Fragmented Mind pending {fragments}";

        SetFillerBuffer(text);
    }

    /// <summary>
    /// Applies one event. Safe to call from any thread: an off-thread call is queued
    /// to the Unity main thread, matching the #70 bus contract.
    /// </summary>
    public static void Apply(ApEvent apEvent)
    {
        if (apEvent == null)
            return;

        if (!ApRuntimeHost.IsMainThread)
        {
            ApRuntimeHost.Post(() => Apply(apEvent));
            return;
        }

        try
        {
            using var document = Parse(apEvent);
            if (document == null)
                ApplyCore(apEvent, default, false);
            else
                ApplyCore(apEvent, document.RootElement, true);
        }
        catch (Exception exception)
        {
            ApLog.Exception("UI", $"event handling failed for {apEvent.Type}", exception);
        }
    }

    /// <summary>
    /// Merges the boot/config environment into the snapshot and raises the one-time
    /// save-isolation/adoption prompts. Called at build time and once per second.
    /// </summary>
    public static void SyncEnvironment()
    {
        if (!ApRuntimeHost.IsMainThread)
        {
            ApRuntimeHost.Post(SyncEnvironment);
            return;
        }

        var config = _config;
        if (config == null)
            return;

        var state = State;
        var changed = false;

        if (!_connectionExplicit
            && !string.Equals(state.Seed, ApMode.Seed, StringComparison.Ordinal))
        {
            state.Seed = ApMode.Seed;
            changed = true;
        }

        if (!_connectionExplicit
            && !string.Equals(state.Slot, config.SlotName.Value ?? string.Empty, StringComparison.Ordinal))
        {
            state.Slot = config.SlotName.Value ?? string.Empty;
            changed = true;
        }

        if (!string.Equals(state.Host, config.Host.Value, StringComparison.Ordinal))
        {
            state.Host = config.Host.Value;
            changed = true;
        }

        if (state.Port != config.Port.Value)
        {
            state.Port = config.Port.Value;
            changed = true;
        }

        if (state.Tls != config.UseTls.Value)
        {
            state.Tls = config.UseTls.Value;
            changed = true;
        }

        if (!string.Equals(state.Game, config.Game.Value, StringComparison.Ordinal))
        {
            state.Game = config.Game.Value;
            changed = true;
        }

        // The facade is the authority for connection state once it exists. Reading the
        // snapshot also repairs a startup event that arrived before the UI strings were
        // loaded (#72).
        var client = ApClient.Current;
        if (client != null)
        {
            var session = client.Session;
            var connection = Map(session.State);
            if (state.Connection != connection)
            {
                state.Connection = connection;
                changed = true;
            }

            if (state.BackoffSeconds != session.BackoffSeconds)
            {
                state.BackoffSeconds = session.BackoffSeconds;
                changed = true;
            }

            if (!string.IsNullOrEmpty(session.Seed)
                && !string.Equals(state.Seed, session.Seed, StringComparison.Ordinal))
            {
                state.Seed = session.Seed;
                changed = true;
            }

            if (!string.IsNullOrEmpty(session.SlotName)
                && !string.Equals(state.Slot, session.SlotName, StringComparison.Ordinal))
            {
                state.Slot = session.SlotName;
                changed = true;
            }

            if (session.Team >= 0 && state.Team != session.Team)
            {
                state.Team = session.Team;
                changed = true;
            }

            if (session.ItemsReceived > 0 && state.ItemsReceived != session.ItemsReceived)
            {
                state.ItemsReceived = session.ItemsReceived;
                changed = true;
            }

            if (session.LocationsChecked >= 0 && state.LocationsChecked != session.LocationsChecked)
            {
                state.LocationsChecked = session.LocationsChecked;
                changed = true;
            }

            if (!string.IsNullOrEmpty(session.LastError)
                && !string.Equals(state.LastError, session.LastError, StringComparison.Ordinal))
            {
                state.LastError = session.LastError;
                changed = true;
            }
            else if (string.IsNullOrEmpty(session.LastError)
                     && connection is ApUiConnectionState.Connected or ApUiConnectionState.Connecting
                     && !string.IsNullOrEmpty(state.LastError))
            {
                state.LastError = string.Empty;
                changed = true;
            }

            _connectionExplicit = true;
        }

        if (state.SaveState != ApSaveIsolation.State)
        {
            state.SaveState = ApSaveIsolation.State;
            changed = true;
        }

        var apPath = ApSaveIsolation.ApRoot ?? string.Empty;
        if (!string.Equals(state.ApPath, apPath, StringComparison.Ordinal))
        {
            state.ApPath = apPath;
            changed = true;
        }

        var saveLoaded = GameGate.IsSaveLoaded;
        if (state.SaveLoaded != saveLoaded)
        {
            state.SaveLoaded = saveLoaded;
            changed = true;
        }

        var saveSlot = saveLoaded ? GameGate.SaveSlot ?? string.Empty : string.Empty;
        if (!string.Equals(state.SaveSlot, saveSlot, StringComparison.Ordinal))
        {
            state.SaveSlot = saveSlot;
            changed = true;
        }

        if (!_connectionExplicit)
        {
            var desired = !ApMode.Enabled
                ? ApUiConnectionState.Disabled
                : ApSaveIsolation.State == ApSaveState.Blocked
                    ? ApUiConnectionState.Blocked
                    : ApUiConnectionState.Idle;

            if (state.Connection != desired)
            {
                state.Connection = desired;
                changed = true;
            }
        }

        if (ApSaveIsolation.State == ApSaveState.Blocked)
        {
            var reason = ApSaveIsolation.BlockReason ?? string.Empty;
            if (!string.Equals(state.SaveBlockReason, reason, StringComparison.Ordinal))
            {
                state.SaveBlockReason = reason;
                changed = true;
            }

            if (!string.IsNullOrEmpty(reason)
                && !string.Equals(state.LastError, reason, StringComparison.Ordinal))
            {
                state.LastError = reason;
                changed = true;
            }

            if (!_saveBlockDialogShown && _strings != null)
            {
                _saveBlockDialogShown = true;
                Enqueue(ApUiNotice.Dialog(
                    _strings.Format("dialog.save_blocked", ("reason", reason)),
                    yesNo: false,
                    key: "save-blocked",
                    fatal: true,
                    persistent: true));
            }
        }
        else if (!string.IsNullOrEmpty(state.SaveBlockReason))
        {
            if (string.Equals(state.LastError, state.SaveBlockReason, StringComparison.Ordinal))
                state.LastError = string.Empty;

            state.SaveBlockReason = string.Empty;
            changed = true;
        }

        if (ApSaveIsolation.State == ApSaveState.Foreign && !_foreignPrompted && _strings != null)
        {
            _foreignPrompted = true;
            Enqueue(ApUiNotice.Dialog(
                _strings.Get("dialog.adopt_foreign"),
                yesNo: true,
                key: "adopt-foreign",
                fatal: true,
                persistent: true,
                onResult: OnForeignSaveDecision));
        }

        if (changed)
            state.Touch();
    }

    public static bool TryDequeue(out ApUiNotice? notice)
    {
        lock (Sync)
            return Notices.TryDequeue(out notice);
    }

    /// <summary>
    /// Drops queued notices with one key. Used when a reconnect makes an earlier fatal
    /// disconnect/error dialog stale.
    /// </summary>
    public static void ClearNoticeKey(string key)
    {
        if (string.IsNullOrEmpty(key))
            return;

        if (!ApRuntimeHost.IsMainThread)
        {
            ApRuntimeHost.Post(() => ClearNoticeKey(key));
            return;
        }

        lock (Sync)
        {
            if (Notices.Count == 0)
                return;

            var kept = new List<ApUiNotice>(Notices.Count);
            while (Notices.Count > 0)
            {
                var notice = Notices.Dequeue();
                if (!string.Equals(notice.Key, key, StringComparison.Ordinal))
                    kept.Add(notice);
            }

            foreach (var notice in kept)
                Notices.Enqueue(notice);
        }
    }

    public static int PendingCount
    {
        get
        {
            lock (Sync)
                return Notices.Count;
        }
    }

    /// <summary>DLC entitlement failure: a blocking native dialog (#21/#73).</summary>
    public static void ShowDlcMissing(string details, Action<bool>? onResult = null)
    {
        if (!ApRuntimeHost.IsMainThread)
        {
            ApRuntimeHost.Post(() => ShowDlcMissing(details, onResult));
            return;
        }

        if (_strings == null)
            return;

        _connectionExplicit = true;
        State.Connection = ApUiConnectionState.Blocked;
        State.LastError = string.IsNullOrWhiteSpace(details)
            ? "Missing character DLC"
            : "Missing character DLC: " + details.Replace('\n', ' ').Trim();
        State.Touch();

        ApUiLog.AddEvent(
            KindLabel("log.label.dlc"),
            _strings.Format("dialog.dlc", ("details", details ?? string.Empty)),
            ApLogEventSeverity.Error);

        Enqueue(ApUiNotice.Dialog(
            _strings.Format("dialog.dlc", ("details", details ?? string.Empty)),
            yesNo: onResult != null,
            onResult: onResult,
            key: "dlc:" + (details ?? string.Empty),
            fatal: true,
            persistent: true));
    }

    /// <summary>A declared DLC pack is missing but the seed does not use it (warning only).</summary>
    public static void ShowDlcDeclaredMissing(string packs)
    {
        if (!ApRuntimeHost.IsMainThread)
        {
            ApRuntimeHost.Post(() => ShowDlcDeclaredMissing(packs));
            return;
        }

        if (_strings == null)
            return;

        ApUiLog.AddEvent(
            KindLabel("log.label.dlc"),
            _strings.Format("toast.dlc_missing", ("packs", packs ?? string.Empty)),
            ApLogEventSeverity.Warning);

        Enqueue(ApUiNotice.Toast(
            _strings.Format("toast.dlc_missing", ("packs", packs ?? string.Empty)),
            EventDuration(),
            force: true,
            key: "dlc-declared"));
    }

    /// <summary>
    /// The starting-character grant is waiting for the AP session (#75). Informational:
    /// nothing is fabricated and the hero select will stay locked until a character is
    /// available.
    /// </summary>
    public static void ShowCharacterWaiting()
    {
        if (!ApRuntimeHost.IsMainThread)
        {
            ApRuntimeHost.Post(ShowCharacterWaiting);
            return;
        }

        if (_strings == null)
            return;

        var text = _strings.Format("toast.character_wait");

        ApUiLog.AddEvent(KindLabel("log.label.character"), text, ApLogEventSeverity.Warning);

        Enqueue(ApUiNotice.Toast(text, EventDuration(), force: true, key: "character-wait"));
    }

    /// <summary>Feedback after a blocked hero-select conversion (#75).</summary>
    public static void ShowCharacterBlocked()
    {
        if (!ApRuntimeHost.IsMainThread)
        {
            ApRuntimeHost.Post(ShowCharacterBlocked);
            return;
        }

        if (_strings == null)
            return;

        var text = _strings.Get("toast.character_blocked");

        ApUiLog.AddEvent(KindLabel("log.label.character"), text, ApLogEventSeverity.Warning);

        Enqueue(ApUiNotice.Toast(text, EventDuration(), key: "character-blocked"));
    }

    /// <summary>slot_data contract rejection: a distinct blocking dialog (#73).</summary>
    public static void ShowSlotDataError(string message)
    {
        if (!ApRuntimeHost.IsMainThread)
        {
            ApRuntimeHost.Post(() => ShowSlotDataError(message));
            return;
        }

        if (_strings == null)
            return;

        _connectionExplicit = true;
        State.Connection = ApUiConnectionState.Blocked;
        State.LastError = message ?? string.Empty;
        State.Touch();

        ApUiLog.AddEvent(
            KindLabel("log.label.error"),
            _strings.Format("dialog.slot_data", ("message", message ?? string.Empty)),
            ApLogEventSeverity.Error);

        Enqueue(ApUiNotice.Dialog(
            _strings.Format("dialog.slot_data", ("message", message ?? string.Empty)),
            yesNo: false,
            key: "slot-data:" + (message ?? string.Empty),
            fatal: true,
            persistent: true));
    }

    /// <summary>
    /// Same-major, newer-server-minor world_version mismatch: visible but non-blocking
    /// (#73, policy in docs/reference/versioning.md).
    /// </summary>
    public static void ShowWorldVersionWarning(string server, string installed)
    {
        if (!ApRuntimeHost.IsMainThread)
        {
            ApRuntimeHost.Post(() => ShowWorldVersionWarning(server, installed));
            return;
        }

        if (_strings == null)
            return;

        ApUiLog.AddEvent(
            KindLabel("log.label.warning"),
            _strings.Format(
                "toast.world_version",
                ("server", server ?? string.Empty),
                ("installed", installed ?? string.Empty)),
            ApLogEventSeverity.Warning);

        Enqueue(ApUiNotice.Toast(
            _strings.Format(
                "toast.world_version",
                ("server", server ?? string.Empty),
                ("installed", installed ?? string.Empty)),
            EventDuration(),
            force: true,
            key: "world-version"));
    }

    /// <summary>Unknown server locations: log + visible banner; checks stay disabled (#73).</summary>
    public static void ShowDriftWarning(int unknownLocations)
    {
        if (unknownLocations <= 0)
            return;

        if (!ApRuntimeHost.IsMainThread)
        {
            ApRuntimeHost.Post(() => ShowDriftWarning(unknownLocations));
            return;
        }

        if (_strings == null)
            return;

        ApUiLog.AddEvent(
            KindLabel("log.label.warning"),
            _strings.Format("toast.drift_locations", ("count", unknownLocations)),
            ApLogEventSeverity.Warning);

        Enqueue(ApUiNotice.Toast(
            _strings.Format("toast.drift_locations", ("count", unknownLocations)),
            EventDuration(),
            force: true,
            key: "drift-locations"));
    }

    /// <summary>Fatal connection/identity error: a blocking native dialog.</summary>
    public static void ShowFatalError(string message)
    {
        if (!ApRuntimeHost.IsMainThread)
        {
            ApRuntimeHost.Post(() => ShowFatalError(message));
            return;
        }

        if (_strings == null)
            return;

        _connectionExplicit = true;
        State.Connection = ApUiConnectionState.Blocked;
        State.LastError = message ?? string.Empty;
        State.Touch();
        ApUiLog.AddEvent(KindLabel("log.label.error"), message ?? string.Empty, ApLogEventSeverity.Error);

        Enqueue(ApUiNotice.Dialog(
            _strings.Format("dialog.error", ("message", message ?? string.Empty)),
            yesNo: false,
            key: "error:" + message,
            fatal: true,
            persistent: true));
    }

    /// <summary>Session identity mismatch dialog (#72).</summary>
    public static void ShowIdentityMismatch(string saveSeed, string saveSlot, string seed, string slot)
    {
        if (!ApRuntimeHost.IsMainThread)
        {
            ApRuntimeHost.Post(() => ShowIdentityMismatch(saveSeed, saveSlot, seed, slot));
            return;
        }

        if (_strings == null)
            return;

        var text = _strings.Format(
            "dialog.identity_mismatch",
            ("save_seed", saveSeed),
            ("save_slot", saveSlot),
            ("seed", seed),
            ("slot", slot));

        _connectionExplicit = true;
        State.Connection = ApUiConnectionState.Blocked;
        State.LastError = text;
        State.Touch();
        ApUiLog.AddEvent(KindLabel("log.label.error"), text, ApLogEventSeverity.Error);

        Enqueue(ApUiNotice.Dialog(
            text,
            yesNo: false,
            key: "identity-mismatch",
            fatal: true,
            persistent: true));
    }

    /// <summary>Generic informational dialog for a future feature owner.</summary>
    public static void ShowInfo(string text, string? key = null)
    {
        if (!ApRuntimeHost.IsMainThread)
        {
            ApRuntimeHost.Post(() => ShowInfo(text, key));
            return;
        }

        Enqueue(ApUiNotice.Dialog(text, yesNo: false, key: key ?? "info:" + text));
    }

    /// <summary>Generic yes/no dialog; the callback runs on the Unity thread.</summary>
    public static void ShowDecision(string text, Action<bool>? onResult, string? key = null)
    {
        if (!ApRuntimeHost.IsMainThread)
        {
            ApRuntimeHost.Post(() => ShowDecision(text, onResult, key));
            return;
        }

        Enqueue(ApUiNotice.Dialog(
            text,
            yesNo: true,
            onResult: onResult,
            key: key ?? "decision:" + text));
    }

    /// <summary>Generic toast; the normal batching/dedupe/lifetime rules apply.</summary>
    public static void ShowToast(string text, bool force = false)
    {
        if (!ApRuntimeHost.IsMainThread)
        {
            ApRuntimeHost.Post(() => ShowToast(text, force));
            return;
        }

        Enqueue(ApUiNotice.Toast(text, EventDuration(), force));
    }

    /// <summary>Victory dialog (#83).</summary>
    public static void ShowVictory(int count)
    {
        if (!ApRuntimeHost.IsMainThread)
        {
            ApRuntimeHost.Post(() => ShowVictory(count));
            return;
        }

        if (_strings == null)
            return;

        ApUiLog.AddEvent(
            KindLabel("log.label.victory"),
            _strings.Format("dialog.victory", ("count", count)),
            ApLogEventSeverity.Success);

        Enqueue(ApUiNotice.Dialog(
            _strings.Format("dialog.victory", ("count", count)),
            yesNo: false,
            key: "victory",
            fatal: true,
            persistent: true));
    }

    /// <summary>Adoption summary dialog (#90).</summary>
    public static void ShowAdoptionSummary(int locations, int effects)
    {
        if (!ApRuntimeHost.IsMainThread)
        {
            ApRuntimeHost.Post(() => ShowAdoptionSummary(locations, effects));
            return;
        }

        if (_strings == null)
            return;

        ApUiLog.AddEvent(
            KindLabel("log.label.adoption"),
            _strings.Format(
                "dialog.adopt_summary",
                ("locations", locations),
                ("effects", effects)),
            ApLogEventSeverity.Success);

        Enqueue(ApUiNotice.Dialog(
            _strings.Format(
                "dialog.adopt_summary",
                ("locations", locations),
                ("effects", effects)),
            yesNo: false,
            key: "adopted",
            persistent: true));
    }

    /// <summary>
    /// One-time native Yes/No prompt for the existing-save adoption flow (#90). Returns
    /// false while the UI strings are not loaded so the caller can retry.
    /// </summary>
    public static bool ShowAdoptionPrompt()
    {
        if (!ApRuntimeHost.IsMainThread)
        {
            ApRuntimeHost.Post(() => ShowAdoptionPrompt());
            return false;
        }

        if (_strings == null || _config == null)
            return false;

        ApUiLog.AddEvent(
            KindLabel("log.label.adoption"),
            _strings.Get("dialog.adopt"),
            ApLogEventSeverity.Warning);
        Enqueue(ApUiNotice.Dialog(
            _strings.Get("dialog.adopt"),
            yesNo: true,
            key: $"adopt-save:{GameGate.SaveGeneration}",
            fatal: true,
            persistent: true,
            onResult: OnAdoptionDecision));
        return true;
    }

    /// <summary>Blocking adoption mismatch dialog (seed/slot/team, hash, stream or schema).</summary>
    public static void ShowAdoptionMismatch(string reason)
    {
        if (!ApRuntimeHost.IsMainThread)
        {
            ApRuntimeHost.Post(() => ShowAdoptionMismatch(reason));
            return;
        }

        if (_strings == null)
            return;

        var text = _strings.Format("dialog.adopt_mismatch", ("reason", reason));
        ApUiLog.AddEvent(KindLabel("log.label.adoption"), text, ApLogEventSeverity.Error);
        Enqueue(ApUiNotice.Dialog(
            text,
            yesNo: false,
            key: "adopt-mismatch",
            fatal: true,
            persistent: true));
    }

    /// <summary>
    /// Warning for unknown item ids recorded during adoption or a live batch (#90). The
    /// repair queue is applied by a later mod version.
    /// </summary>
    public static void ShowAdoptionUnknown(int count)
    {
        if (!ApRuntimeHost.IsMainThread)
        {
            ApRuntimeHost.Post(() => ShowAdoptionUnknown(count));
            return;
        }

        if (_strings == null || count <= 0)
            return;

        var text = _strings.Format("toast.adopt_unknown", ("count", count));
        ApUiLog.AddEvent(KindLabel("log.label.adoption"), text, ApLogEventSeverity.Warning);
        Enqueue(ApUiNotice.Toast(text, EventDuration(), force: true, key: "adopt-unknown"));
    }

    /// <summary>Warning for an item id that is not in this seed's catalog (#73/#90).</summary>
    public static void ShowUnmappedItems(int count)
    {
        if (!ApRuntimeHost.IsMainThread)
        {
            ApRuntimeHost.Post(() => ShowUnmappedItems(count));
            return;
        }

        if (_strings == null || count <= 0)
            return;

        var text = _strings.Format("toast.unmapped_item", ("count", count));
        ApUiLog.AddEvent(KindLabel("log.label.adoption"), text, ApLogEventSeverity.Warning);
        Enqueue(ApUiNotice.Toast(text, EventDuration(), force: true, key: "unmapped-item"));
    }

    /// <summary>Zone lock feedback (#80).</summary>
    public static void ShowZoneLocked(int zone)
    {
        if (!ApRuntimeHost.IsMainThread)
        {
            ApRuntimeHost.Post(() => ShowZoneLocked(zone));
            return;
        }

        if (_strings == null)
            return;

        ApUiLog.AddEvent(
            KindLabel("log.label.zone"),
            _strings.Format("toast.zone_locked", ("zone", zone)),
            ApLogEventSeverity.Warning);

        Enqueue(ApUiNotice.Toast(
            _strings.Format("toast.zone_locked", ("zone", zone)),
            EventDuration(),
            key: "zone-locked:" + zone));
    }

    public static void Reset()
    {
        lock (Sync)
            Notices.Clear();

        State = new ApUiState();
        _replay = false;
        _foreignPrompted = false;
        _saveBlockDialogShown = false;
        _connectionExplicit = false;
        _reconnecting = false;
        _lastSeed = string.Empty;
        _lastLocalCommandAt = DateTimeOffset.MinValue;
        ChatLog.Clear();
        ApUiLog.ClearAll();
    }

    /// <summary>
    /// Applies one structured server message to the Server events tab and, for chat /
    /// command kinds, to the chat transcript (#101/#103). The own-chat echo is dropped:
    /// the local line already exists and a <c>!command</c> must not appear twice before
    /// its CommandResult.
    /// </summary>
    private static void ApplyServerMessage(
        ApEvent apEvent,
        JsonElement root,
        bool hasRoot,
        ApUiStrings strings)
    {
        if (!hasRoot || !ApServerMessage.TryParse(root, out var message))
        {
            var fallback = String(root, hasRoot, "text") ?? apEvent.Message;
            if (!string.IsNullOrEmpty(fallback))
                ApUiLog.AddEvent(KindLabel("log.label.server"), fallback, ApLogEventSeverity.Info);

            return;
        }

        var ownSlot = ApClient.Current?.Session.Slot ?? -1;
        var isOwnEcho = message.Kind == ApServerMessageKind.Chat
                        && ownSlot >= 0
                        && message.SenderSlot == ownSlot
                        && ChatLog.TryConsumeEcho(
                            message.SenderSlot,
                            ownSlot,
                            message.Message,
                            Time.unscaledTimeAsDouble);

        if (isOwnEcho)
            return;

        ApUiLog.AddEvent(
            KindLabel(KindKey(message.Kind)),
            ServerMessageText(message),
            KindSeverity(message.Kind));

        switch (message.Kind)
        {
            case ApServerMessageKind.Chat:
            {
                var own = ownSlot >= 0 && message.SenderSlot == ownSlot;
                ChatLog.Add(new ApChatEntry(
                    ApChatLog.TimeText(),
                    ApChatEntryKind.Chat,
                    message.Sender,
                    message.Message,
                    own,
                    MessageColor(message)));
                break;
            }

            case ApServerMessageKind.ServerChat:
                ChatLog.Add(new ApChatEntry(
                    ApChatLog.TimeText(),
                    ApChatEntryKind.ServerChat,
                    string.Empty,
                    message.Message,
                    color: "#C8A2FF"));
                break;

            case ApServerMessageKind.CommandResult:
            case ApServerMessageKind.AdminCommandResult:
            {
                ChatLog.Add(new ApChatEntry(
                    ApChatLog.TimeText(),
                    ApChatEntryKind.CommandResult,
                    string.Empty,
                    message.Text,
                    color: "#6BE08A"));

                if (!ApUiHost.IsChatOpen)
                {
                    var age = DateTimeOffset.UtcNow - _lastLocalCommandAt;
                    if (age >= TimeSpan.Zero && age <= TimeSpan.FromSeconds(30))
                    {
                        Enqueue(ApUiNotice.Toast(
                            strings.Format(
                                "toast.command_result",
                                ("text", ApUiTheme.Truncate(message.Text, 120))),
                            EventDuration(),
                            force: true,
                            key: "command-result"));
                    }
                }

                break;
            }

            default:
                ChatLog.Add(new ApChatEntry(
                    ApChatLog.TimeText(),
                    ApChatEntryKind.System,
                    string.Empty,
                    message.Text,
                    color: "#8C97A8"));
                break;
        }
    }

    private static string KindKey(ApServerMessageKind kind)
        => kind switch
        {
            ApServerMessageKind.Chat => "log.label.chat",
            ApServerMessageKind.ServerChat => "log.label.server_chat",
            ApServerMessageKind.CommandResult => "log.label.command_result",
            ApServerMessageKind.AdminCommandResult => "log.label.command_result",
            ApServerMessageKind.Hint => "log.label.hint",
            ApServerMessageKind.Tutorial => "log.label.tutorial",
            ApServerMessageKind.ItemSend => "log.label.item_send",
            ApServerMessageKind.ItemCheat => "log.label.item_cheat",
            ApServerMessageKind.Join => "log.label.join",
            ApServerMessageKind.Leave => "log.label.leave",
            ApServerMessageKind.Release => "log.label.release",
            ApServerMessageKind.Collect => "log.label.collect",
            ApServerMessageKind.Goal => "log.label.goal",
            ApServerMessageKind.Countdown => "log.label.countdown",
            ApServerMessageKind.TagsChanged => "log.label.tags",
            _ => "log.label.server"
        };

    private static ApLogEventSeverity KindSeverity(ApServerMessageKind kind)
        => kind switch
        {
            ApServerMessageKind.Chat => ApLogEventSeverity.Chat,
            ApServerMessageKind.Goal => ApLogEventSeverity.Success,
            ApServerMessageKind.AdminCommandResult => ApLogEventSeverity.Warning,
            _ => ApLogEventSeverity.Info
        };

    private static string ServerMessageText(ApServerMessage message)
        => message.Kind switch
        {
            ApServerMessageKind.Chat when !string.IsNullOrEmpty(message.Sender)
                => message.Sender + ": " + message.Message,
            ApServerMessageKind.Chat => message.Message,
            ApServerMessageKind.ServerChat => "Server: " + message.Message,
            ApServerMessageKind.CommandResult or ApServerMessageKind.AdminCommandResult
                => "AP: " + message.Text,
            _ => message.Text
        };

    private static string MessageColor(ApServerMessage message)
    {
        foreach (var span in message.Spans)
        {
            if (span.Color == ApMessageColor.Default)
                continue;

            return ApUiLog.MessageColor(span.Color);
        }

        return "#B9C4D4";
    }

    private static string KindLabel(string key)
    {
        var value = _strings?.Get(key);
        if (!string.IsNullOrEmpty(value) && !string.Equals(value, key, StringComparison.Ordinal))
            return value;

        const string prefix = "log.label.";
        var fallback = key.StartsWith(prefix, StringComparison.Ordinal) ? key[prefix.Length..] : key;
        if (fallback.Length == 0)
            return key;

        return char.ToUpperInvariant(fallback[0]) + fallback[1..];
    }

    private static void ApplyCore(ApEvent apEvent, JsonElement root, bool hasRoot)
    {
        var state = State;
        var strings = _strings;
        if (strings == null)
            return;

        switch (apEvent.Type)
        {
            case ApEventType.Connecting:
            {
                _connectionExplicit = true;
                state.Connection = ApUiConnectionState.Connecting;
                state.BackoffSeconds = -1;
                ApplySessionFields(state, root, hasRoot);
                state.Touch();
                ApUiLog.ClearHints(loading: true);
                ApUiLog.AddEvent(
                    KindLabel("log.label.connection"),
                    strings.Format("log.event.connecting", ("host", Value(state.Host)), ("port", state.Port)),
                    ApLogEventSeverity.Info);
                break;
            }

            case ApEventType.Connected:
            {
                var wasBackoff = state.Connection == ApUiConnectionState.Backoff || _reconnecting;
                _reconnecting = false;
                _connectionExplicit = true;
                state.Connection = ApUiConnectionState.Connected;
                state.BackoffSeconds = -1;
                state.LastError = string.Empty;
                ApplySessionFields(state, root, hasRoot);
                state.Touch();

                var seed = state.Seed ?? string.Empty;
                if (_lastSeed.Length > 0
                    && !string.Equals(_lastSeed, seed, StringComparison.Ordinal))
                {
                    // A seed switch is a new AP lineage: old item-stream indices and
                    // location ids must not suppress the new seed's rows.
                    ApUiLog.ClearAll();
                    ChatLog.Clear();
                    ApLog.Info("UI", $"log cleared for a seed switch {_lastSeed} -> {seed}");
                }

                _lastSeed = seed;

                ApUiLog.AddEvent(
                    KindLabel("log.label.connection"),
                    strings.Format(
                        "log.event.connected",
                        ("seed", Value(state.Seed)),
                        ("slot", Value(state.Slot))),
                    ApLogEventSeverity.Success);

                var text = wasBackoff
                    ? strings.Get("toast.reconnected")
                    : strings.Format(
                        "toast.connected",
                        ("seed", Value(state.Seed)),
                        ("slot", Value(state.Slot)));

                Enqueue(ApUiNotice.Toast(
                    text,
                    EventDuration(),
                    key: "connection"));
                break;
            }

            case ApEventType.Disconnected:
            {
                _connectionExplicit = true;
                var connection = ParseConnection(root, hasRoot) ?? ApUiConnectionState.Backoff;
                var reason = String(root, hasRoot, "reason") ?? apEvent.Message;
                state.Connection = connection;
                state.BackoffSeconds = Int(root, hasRoot, "seconds") ?? -1;
                state.LastError = reason ?? string.Empty;
                _reconnecting = connection == ApUiConnectionState.Backoff;
                state.Touch();

                ApUiLog.ClearHints(loading: false);
                ApUiLog.AddEvent(
                    KindLabel("log.label.connection"),
                    strings.Format("log.event.disconnected", ("reason", Value(reason))),
                    Bool(root, hasRoot, "fatal") == true
                        ? ApLogEventSeverity.Error
                        : ApLogEventSeverity.Warning);

                Enqueue(ApUiNotice.Toast(
                    strings.Format("toast.disconnected", ("reason", Value(reason))),
                    EventDuration(),
                    force: true,
                    key: "disconnected"));

                if (Bool(root, hasRoot, "fatal") == true)
                {
                    Enqueue(ApUiNotice.Dialog(
                        strings.Format("dialog.error", ("message", Value(reason))),
                        yesNo: false,
                        key: "disconnected-fatal",
                        fatal: true));
                }

                break;
            }

            case ApEventType.ItemReceived:
            {
                var replayFlag = Bool(root, hasRoot, "replay");
                var index = Int(root, hasRoot, "index");
                // While the ledger is not loaded (new save replay) or adoption is
                // pending/active, the pre-existing inventory must not toast; the
                // adoption summary is the only notice for it (#74/#90).
                var adoptionPending = !ApItemApplier.LedgerLoaded
                                      || ApItemApplier.RequiresAdoption
                                      || ApItemApplier.IsBlocked
                                      || ApAdoptionService.IsActive;
                var replay = replayFlag == true
                             || _replay
                             || adoptionPending
                             || (index == 0 && replayFlag == null);
                var item = String(root, hasRoot, "item") ?? apEvent.Message;
                var player = String(root, hasRoot, "player") ?? string.Empty;
                var type = ParseItemType(String(root, hasRoot, "classification"));
                state.Replay = replay;

                var total = Int(root, hasRoot, "total");
                if (total.HasValue)
                    state.ItemsReceived = total.Value;
                else if (!replay)
                    state.ItemsReceived++;

                AddRecentItem(state, item, type, player);
                ApUiLog.AddReceived(item, player, type, index ?? -1, replay);
                ApUiLog.NoteItemLocation(Long(root, hasRoot, "locationId") ?? -1, item);

                if (!replay)
                {
                    ApLog.Info(
                        "UI",
                        $"item toast queued item='{ApUiTheme.Truncate(item, 80)}' index={index?.ToString() ?? "?"} " +
                        $"player='{player}'");

                    var text = string.IsNullOrEmpty(player)
                        ? strings.Format("toast.item", ("item", Value(item)))
                        : strings.Format("toast.item_from", ("item", Value(item)), ("player", Value(player)));

                    Enqueue(ApUiNotice.Toast(
                        text,
                        ItemDuration(),
                        group: ApUiBatchGroup.Item,
                        subject: item,
                        detail: player,
                        itemType: type,
                        key: "item:" + item));
                }

                state.Touch();
                break;
            }

            case ApEventType.LocationChecked:
            {
                var location = String(root, hasRoot, "location") ?? apEvent.Message;
                var detail = String(root, hasRoot, "item") ?? string.Empty;
                var local = Bool(root, hasRoot, "local") ?? true;
                var count = Int(root, hasRoot, "count");
                if (count.HasValue)
                    state.LocationsChecked = count.Value;
                else
                    state.LocationsChecked++;

                AddRecentCheck(state, location, detail);
                var sentLocationId = Long(root, hasRoot, "locationId") ?? -1;
                ApUiLog.AddSent(location, detail, sentLocationId);

                if (local && (_config?.ShowLocationToasts.Value ?? false))
                {
                    Enqueue(ApUiNotice.Toast(
                        strings.Format("toast.location", ("location", Value(location))),
                        EventDuration(),
                        group: ApUiBatchGroup.Location,
                        subject: location,
                        detail: detail,
                        key: "location:" + location));
                }

                state.Touch();
                break;
            }

            case ApEventType.Zone:
            {
                // The completion itself is reported by the LocationChecked event when
                // the check is queued. This event only carries the #78 forced loss, so
                // the player sees which zone access was missing.
                var outcome = String(root, hasRoot, "outcome") ?? string.Empty;
                if (!string.Equals(outcome, "forced-loss", StringComparison.Ordinal))
                    break;

                var lockedZone = Int(root, hasRoot, "zone") ?? 0;
                if (lockedZone > 0)
                    ShowZoneLocked(lockedZone);
                break;
            }

            case ApEventType.TrapQueued:
            {
                var trap = String(root, hasRoot, "trap") ?? apEvent.Message;
                var rooms = Int(root, hasRoot, "rooms") ?? 0;
                UpsertTrap(state, trap, "queued", rooms);
                state.Touch();
                ApUiLog.AddEvent(
                    KindLabel("log.label.trap"),
                    strings.Format("toast.trap_queued", ("trap", Value(trap))),
                    ApLogEventSeverity.Warning);

                Enqueue(ApUiNotice.Toast(
                    strings.Format("toast.trap_queued", ("trap", Value(trap))),
                    EventDuration(),
                    key: "trap-queued:" + trap));
                break;
            }

            case ApEventType.TrapApplied:
            {
                var trap = String(root, hasRoot, "trap") ?? apEvent.Message;
                var rooms = Int(root, hasRoot, "rooms") ?? 0;
                var expired = Bool(root, hasRoot, "expired") == true;

                if (expired)
                {
                    state.Traps.RemoveAll(item => string.Equals(item.Name, trap, StringComparison.Ordinal));
                    state.Touch();
                    ApUiLog.AddEvent(
                        KindLabel("log.label.trap"),
                        strings.Format("toast.trap_expired", ("trap", Value(trap))),
                        ApLogEventSeverity.Info);
                    Enqueue(ApUiNotice.Toast(
                        strings.Format("toast.trap_expired", ("trap", Value(trap))),
                        EventDuration(),
                        key: "trap-expired:" + trap));
                }
                else
                {
                    var detail = String(root, hasRoot, "message");
                    UpsertTrap(state, trap, "applied", rooms);
                    state.Touch();
                    var text = !string.IsNullOrEmpty(detail)
                        ? detail
                        : rooms > 0
                            ? strings.Format("toast.trap", ("trap", Value(trap)), ("rooms", rooms))
                            : strings.Format("toast.trap_active", ("trap", Value(trap)));
                    ApUiLog.AddEvent(
                        KindLabel("log.label.trap"),
                        text,
                        ApLogEventSeverity.Warning);
                    Enqueue(ApUiNotice.Toast(text, EventDuration(), key: "trap:" + trap));
                }

                break;
            }

            case ApEventType.DeathLink:
            {
                // A local death is emitted by the JS NotifyPlayerDie wrapper with
                // direction=outgoing so the watcher can send it. It is not a received
                // DeathLink and must not show the sender's own "received from" toast.
                var direction = String(root, hasRoot, "direction");
                if (string.Equals(direction, "outgoing", StringComparison.Ordinal))
                    break;

                var source = String(root, hasRoot, "source")
                             ?? String(root, hasRoot, "player")
                             ?? apEvent.Message;
                ApUiLog.AddEvent(
                    KindLabel("log.label.deathlink"),
                    strings.Format("toast.deathlink", ("source", Value(source))),
                    ApLogEventSeverity.Warning);
                Enqueue(ApUiNotice.Toast(
                    strings.Format("toast.deathlink", ("source", Value(source))),
                    EventDuration(),
                    force: true,
                    key: "deathlink"));
                break;
            }

            case ApEventType.Victory:
            {
                var count = Int(root, hasRoot, "count") ?? Int(root, hasRoot, "characters") ?? 0;
                var condition = String(root, hasRoot, "condition") ?? string.Empty;
                var message = condition switch
                {
                    "total_clears" => strings.Format(
                        "dialog.victory.clears",
                        ("count", Int(root, hasRoot, "progress") ?? count)),
                    "specific_character" => strings.Get("dialog.victory.specific"),
                    _ => strings.Format("dialog.victory", ("count", count))
                };
                ApUiLog.AddEvent(
                    KindLabel("log.label.victory"),
                    message,
                    ApLogEventSeverity.Success);
                Enqueue(ApUiNotice.Dialog(
                    message,
                    yesNo: false,
                    key: "victory",
                    fatal: true,
                    persistent: !IsSelfTest(apEvent)));
                break;
            }

            case ApEventType.Error:
            {
                var message = String(root, hasRoot, "message") ?? apEvent.Message;
                var fatal = Bool(root, hasRoot, "fatal") == true;
                _connectionExplicit = true;
                state.LastError = message ?? string.Empty;
                if (fatal)
                    state.Connection = ApUiConnectionState.Blocked;
                state.Touch();
                ApUiLog.AddEvent(
                    KindLabel("log.label.error"),
                    Value(message),
                    ApLogEventSeverity.Error);

                if (fatal)
                {
                    Enqueue(ApUiNotice.Dialog(
                        strings.Format("dialog.error", ("message", Value(message))),
                        yesNo: false,
                        key: "error:" + message,
                        fatal: true,
                        persistent: !IsSelfTest(apEvent)));
                }
                else
                {
                    Enqueue(ApUiNotice.Toast(
                        strings.Format("toast.error", ("message", Value(message))),
                        EventDuration(),
                        force: true,
                        key: "error:" + message));
                }

                break;
            }

            case ApEventType.Adopted:
            {
                var locations = Int(root, hasRoot, "locations");
                var effects = Int(root, hasRoot, "effects");

                if (!locations.HasValue && !effects.HasValue)
                {
                    // The JS runtime uses Adopted for "late install, adoption is
                    // required"; it is not a completed adoption summary.
                    state.LastError = apEvent.Message;
                    state.Touch();
                    ApUiLog.AddEvent(
                        KindLabel("log.label.adoption"),
                        Value(apEvent.Message),
                        ApLogEventSeverity.Warning);
                    Enqueue(ApUiNotice.Toast(
                        strings.Get("toast.adoption_required"),
                        EventDuration(),
                        force: true,
                        key: "adoption-required"));
                    break;
                }

                ApUiLog.AddEvent(
                    KindLabel("log.label.adoption"),
                    strings.Format(
                        "dialog.adopt_summary",
                        ("locations", locations ?? 0),
                        ("effects", effects ?? 0)),
                    ApLogEventSeverity.Success);
                Enqueue(ApUiNotice.Dialog(
                    strings.Format(
                        "dialog.adopt_summary",
                        ("locations", locations ?? 0),
                        ("effects", effects ?? 0)),
                    yesNo: false,
                    key: "adopted",
                    persistent: !IsSelfTest(apEvent)));
                break;
            }

            case ApEventType.PrintJson:
            {
                ApplyServerMessage(apEvent, root, hasRoot, strings);
                break;
            }

            case ApEventType.HintsChanged:
            {
                var rows = new List<ApHintRow>();
                if (hasRoot
                    && root.ValueKind == JsonValueKind.Object
                    && root.TryGetProperty("hints", out var hints)
                    && hints.ValueKind == JsonValueKind.Array)
                {
                    foreach (var hint in hints.EnumerateArray())
                    {
                        if (hint.ValueKind != JsonValueKind.Object)
                            continue;

                        var statusText = String(hint, true, "status");
                        var status = !string.IsNullOrEmpty(statusText)
                                     && Enum.TryParse<ApHintStatus>(statusText, true, out var parsed)
                            ? parsed
                            : ApHintStatus.Unspecified;

                        rows.Add(new ApHintRow(
                            ApUiLog.TimeText(),
                            String(hint, true, "item") ?? string.Empty,
                            String(hint, true, "location") ?? string.Empty,
                            String(hint, true, "receivingPlayer") ?? string.Empty,
                            status,
                            Bool(hint, true, "found") == true,
                            ParseItemType(String(hint, true, "classification"))));
                    }
                }

                ApUiLog.SetHints(rows);
                ApUiLog.AddEvent(
                    KindLabel("log.label.hints"),
                    strings.Format("log.event.hints", ("count", rows.Count)),
                    ApLogEventSeverity.Info);
                break;
            }

            case ApEventType.SaveLoaded:
            {
                _replay = false;
                state.SaveLoaded = true;
                state.SaveSlot = String(root, hasRoot, "slot") ?? state.SaveSlot;
                state.Replay = false;
                state.Touch();
                break;
            }

            case ApEventType.SaveUnloaded:
            {
                _replay = false;
                state.SaveLoaded = false;
                state.SaveSlot = string.Empty;
                state.Replay = false;
                state.Touch();
                break;
            }
        }
    }

    private static void ApplySessionFields(ApUiState state, JsonElement root, bool hasRoot)
    {
        state.Seed = String(root, hasRoot, "seed") ?? state.Seed;
        state.Slot = String(root, hasRoot, "slot") ?? state.Slot;
        state.Team = Int(root, hasRoot, "team") ?? state.Team;
        state.ItemsReceived = Int(root, hasRoot, "items") ?? state.ItemsReceived;
        state.LocationsChecked = Int(root, hasRoot, "checks") ?? state.LocationsChecked;
        state.Host = String(root, hasRoot, "host") ?? state.Host;
        state.Port = Int(root, hasRoot, "port") ?? state.Port;
        state.Tls = Bool(root, hasRoot, "tls") ?? state.Tls;
        state.Game = String(root, hasRoot, "game") ?? state.Game;
    }

    private static void AddRecentItem(ApUiState state, string name, ApUiItemType type, string detail)
    {
        state.RecentItems.Insert(0, new ApUiRecentItem(name, type, detail));
        if (state.RecentItems.Count > 8)
            state.RecentItems.RemoveAt(state.RecentItems.Count - 1);
    }

    private static void AddRecentCheck(ApUiState state, string name, string detail)
    {
        state.RecentChecks.Insert(0, new ApUiRecentCheck(name, detail));
        if (state.RecentChecks.Count > 8)
            state.RecentChecks.RemoveAt(state.RecentChecks.Count - 1);
    }

    private static void UpsertTrap(ApUiState state, string name, string status, int rooms)
    {
        foreach (var trap in state.Traps)
        {
            if (!string.Equals(trap.Name, name, StringComparison.Ordinal))
                continue;

            trap.Status = status;
            trap.Rooms = rooms;
            return;
        }

        state.Traps.Insert(0, new ApUiTrap(name, status, rooms));
        if (state.Traps.Count > 8)
            state.Traps.RemoveAt(state.Traps.Count - 1);
    }

    private static void OnAdoptionDecision(bool accepted)
    {
        var strings = _strings;
        if (strings == null)
            return;

        if (!accepted)
        {
            ApAdoptionService.SetConsent(false);
            Enqueue(ApUiNotice.Toast(
                strings.Get("toast.adopt_declined"),
                EventDuration(),
                force: true,
                key: "adopt-declined"));
            return;
        }

        // #90 owns the rebuild, the one save and the summary; the prompt only records
        // consent here.
        ApAdoptionService.SetConsent(true);
        Enqueue(ApUiNotice.Toast(
            strings.Get("toast.adopt_pending"),
            EventDuration(),
            force: true,
            key: "adopt-pending"));
    }

    private static void OnForeignSaveDecision(bool accepted)
    {
        var strings = _strings;
        if (strings == null)
            return;

        if (!accepted)
        {
            Enqueue(ApUiNotice.Toast(
                strings.Get("toast.adopt_declined"),
                EventDuration(),
                force: true,
                key: "adopt-declined"));
            return;
        }

        if (!ApSaveIsolation.AcceptForeignNamespace())
        {
            ApLog.Warn("UI", "the foreign save namespace could not be adopted");
            return;
        }

        Enqueue(ApUiNotice.Toast(
            strings.Get("toast.adopt_accepted"),
            EventDuration(),
            force: true,
            key: "adopt-accepted"));
    }

    private static void Enqueue(ApUiNotice notice)
    {
        var max = Math.Max(8, _config?.MaxQueuedEvents.Value ?? 64);

        lock (Sync)
        {
            Notices.Enqueue(notice);

            while (Notices.Count > max)
            {
                var items = Notices.ToArray();
                Notices.Clear();
                var dropped = false;

                foreach (var item in items)
                {
                    if (!dropped && item.Kind == ApUiNoticeKind.Toast && !item.Force)
                    {
                        dropped = true;
                        continue;
                    }

                    Notices.Enqueue(item);
                }

                if (!dropped)
                    break;
            }
        }
    }

    private static float ItemDuration()
        => _config?.ToastDurationItem.Value ?? 2f;

    private static float EventDuration()
        => _config?.ToastDurationEvent.Value ?? 3f;

    private static ApUiConnectionState Map(ApClientState state)
        => state switch
        {
            ApClientState.Disabled => ApUiConnectionState.Disabled,
            ApClientState.Idle => ApUiConnectionState.Idle,
            ApClientState.Connecting => ApUiConnectionState.Connecting,
            ApClientState.Connected => ApUiConnectionState.Connected,
            ApClientState.Backoff => ApUiConnectionState.Backoff,
            _ => ApUiConnectionState.Blocked
        };

    private static ApUiConnectionState? ParseConnection(JsonElement root, bool hasRoot)
    {
        var value = String(root, hasRoot, "state");
        if (string.IsNullOrEmpty(value))
            return null;

        return value.Trim().ToLowerInvariant() switch
        {
            "disabled" => ApUiConnectionState.Disabled,
            "idle" => ApUiConnectionState.Idle,
            "connecting" => ApUiConnectionState.Connecting,
            "connected" => ApUiConnectionState.Connected,
            "backoff" => ApUiConnectionState.Backoff,
            "blocked" => ApUiConnectionState.Blocked,
            _ => null
        };
    }

    private static ApUiItemType ParseItemType(string? value)
    {
        var text = value ?? string.Empty;

        if (text.Contains("trap", StringComparison.OrdinalIgnoreCase))
            return ApUiItemType.Trap;
        if (text.Contains("progression", StringComparison.OrdinalIgnoreCase))
            return ApUiItemType.Progression;
        if (text.Contains("useful", StringComparison.OrdinalIgnoreCase))
            return ApUiItemType.Useful;
        if (text.Contains("filler", StringComparison.OrdinalIgnoreCase))
            return ApUiItemType.Filler;

        return ApUiItemType.Unknown;
    }

    private static bool IsSelfTest(ApEvent apEvent)
        => string.Equals(apEvent.Source, "self-test", StringComparison.Ordinal);

    private static JsonDocument? Parse(ApEvent apEvent)
    {        if (string.IsNullOrEmpty(apEvent.Json))
            return null;

        try
        {
            return JsonDocument.Parse(apEvent.Json);
        }
        catch (Exception exception)
        {
            ApLog.RateLimited(
                "ui-json:" + apEvent.Type,
                TimeSpan.FromSeconds(10),
                "UI",
                $"invalid {apEvent.Type} payload: {exception.GetType().Name}: {exception.Message}");
            return null;
        }
    }

    private static string? String(JsonElement root, bool hasRoot, string property)
        => hasRoot
           && root.ValueKind == JsonValueKind.Object
           && root.TryGetProperty(property, out var value)
           && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;

    private static int? Int(JsonElement root, bool hasRoot, string property)
        => hasRoot
           && root.ValueKind == JsonValueKind.Object
           && root.TryGetProperty(property, out var value)
           && value.TryGetInt32(out var number)
            ? number
            : null;

    private static long? Long(JsonElement root, bool hasRoot, string property)
        => hasRoot
           && root.ValueKind == JsonValueKind.Object
           && root.TryGetProperty(property, out var value)
           && value.TryGetInt64(out var number)
            ? number
            : null;

    private static bool? Bool(JsonElement root, bool hasRoot, string property)
    {
        if (!hasRoot || root.ValueKind != JsonValueKind.Object || !root.TryGetProperty(property, out var value))
            return null;

        if (value.ValueKind == JsonValueKind.True)
            return true;
        if (value.ValueKind == JsonValueKind.False)
            return false;
        return null;
    }

    private static string Value(string? text) => string.IsNullOrEmpty(text) ? "<unset>" : text;
}
