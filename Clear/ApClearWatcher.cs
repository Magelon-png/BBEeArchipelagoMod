using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using BbEeArchipelagoMod.Client;
using BbEeArchipelagoMod.Config;
using BbEeArchipelagoMod.Items;
using BbEeArchipelagoMod.Runtime;

namespace BbEeArchipelagoMod.Clear;

/// <summary>
/// 1 Hz watcher for the V1 run-clear and victory contract (#83). It arms
/// <c>js/bbee_clear.js</c>, sends one <c>bbee_&lt;actorId&gt;_clear</c> location per distinct
/// character clear, and reports the Archipelago goal exactly once after three distinct
/// clears in the same seed+slot.
///
/// The game-side clear detection and adoption are JavaScript. The save ledger is the AP
/// state: it persists the cleared actors and the goal-sent marker, so a reload/reconnect
/// cannot resend either. The goal is evaluated on the 1 Hz poll, never inside the game's
/// <c>Quit</c> path and never from the socket callback.
/// </summary>
public sealed class ApClearWatcher : WatcherBase
{
    private const string LogCategory = "Clear";

    private readonly IVictoryReporter _victoryReporter;
    private readonly HashSet<int> _pendingActors = new();
    private readonly HashSet<string> _unknownKeys = new(StringComparer.Ordinal);
    private string _lastPlanSignature = string.Empty;
    private Dictionary<string, long>? _keyIds;
    private string _keyMapSignature = string.Empty;
    private int _sent;
    private int _lastClearedCount = -1;
    private int _lastZoneCopyCount = -1;
    private bool _goalPending;
    private bool _goalSent;
    private static ApClearWatcher? Sentinel { get; set; }

    public ApClearWatcher(IVictoryReporter? victoryReporter = null)
        : base("clear", 1.0)
    {
        _victoryReporter = victoryReporter ?? new ApVictoryReporter();
        Sentinel = this;
    }

    public static ApClearSnapshot? LastSnapshot { get; private set; }
    public static int Sent => Sentinel?._sent ?? 0;
    public static bool GoalSent => Sentinel?._goalSent ?? false;

    public override IEnumerable<string> HandledLocationKeys => ApClearCatalog.LocationKeys();

    public static string Describe()
    {
        var snapshot = LastSnapshot;
        var watcher = Sentinel;
        var state = snapshot == null ? "state=unavailable" : snapshot.Describe();
        var ledgerActors = ApItemApplier.ClearedActors;
        var goalActors = CountGoalActors(ApClient.Current?.Session.SlotDataModel, ledgerActors);
        var victory = ApItemApplier.VictorySent ? "sent" : watcher?._goalPending == true ? "pending" : "no";
        var copies = ApItemApplier.ZoneAccess.Count;
        return $"{state} sent={Sent} cleared={goalActors.Count}/{ApClearCatalog.GoalCharacterCount} " +
               $"copies={copies}/{ApClearCatalog.RequiredZoneAccessCopies} " +
               $"ledgerClears={ledgerActors.Count} victory={victory}";
    }

    protected override void OnSaveLoadedCore(bool isNew) => ResetState();

    protected override void OnSaveUnloadedCore() => ResetState();

    private void ResetState()
    {
        _lastPlanSignature = string.Empty;
        _keyMapSignature = string.Empty;
        _keyIds = null;
        _unknownKeys.Clear();
        _pendingActors.Clear();
        _sent = 0;
        _lastClearedCount = -1;
        _lastZoneCopyCount = -1;
        _goalPending = false;
        _goalSent = false;
        LastSnapshot = null;
    }

    /// <summary>
    /// Main-thread delivery of a <c>Clear</c> event from <c>js/bbee_clear.js</c>. The JS
    /// already filtered the quit mode; the catalog/policy re-validates every event so a
    /// loss, a manual quit or a wrong actor can never queue a clear.
    /// </summary>
    public static void HandleEvent(ApEvent apEvent)
    {
        if (apEvent == null || apEvent.Type != ApEventType.Clear)
            return;

        var watcher = Sentinel;
        if (watcher == null || string.IsNullOrEmpty(apEvent.Json))
            return;

        try
        {
            using var document = JsonDocument.Parse(apEvent.Json);
            watcher.HandleClear(ParseCompletion(document.RootElement));
        }
        catch (JsonException exception)
        {
            ApLog.RateLimited(
                "clear-event-json",
                TimeSpan.FromSeconds(10),
                LogCategory,
                $"ignoring a malformed Clear event: {exception.Message}");
        }
    }

    private void HandleClear(ApClearCompletion completion, string? sourceOverride = null)
    {
        if (!ApClearPolicy.IsClear(
                completion.ActorId,
                completion.QuitMode,
                completion.Adopted,
                completion.DungeonFinished,
                completion.CurrentPhase,
                completion.MaxPhase,
                completion.PhaseFinished))
        {
            return;
        }

        var source = string.IsNullOrEmpty(sourceOverride) ? completion.Source : sourceOverride!;

        if (!GameGate.IsSaveLoaded)
            return;

        // The ledger can still be loading during the first seconds of a save. Keep the
        // actor in memory so a clear is never lost; the poll drains it once the ledger is
        // ready and sends its location before any goal packet.
        if (!ApItemApplier.LedgerLoaded)
        {
            _pendingActors.Add(completion.ActorId);
            ApLog.Info(
                LogCategory,
                $"clear actor={completion.ActorId} dungeon={completion.DungeonId} " +
                $"phase={completion.CurrentPhase}/{completion.MaxPhase} mode={completion.ModeId} " +
                $"quit={completion.QuitMode} source={source} " +
                "queued until the item ledger is loaded");
            return;
        }

        var client = ApClient.Current;
        if (client == null)
        {
            RecordActor(completion, "the AP client is unavailable", source);
            return;
        }

        var session = client.Session;
        if (!session.IsConnected || session.SlotDataModel == null || !GameGate.IsSafeForApState)
        {
            RecordActor(completion, "Archipelago is not connected/safe", source);
            return;
        }

        // Ordering (#83): the clear location is queued before the actor is added to the
        // AP state. The goal itself is only evaluated on the next poll, so the location
        // packet is already ahead of the StatusUpdate in the sender queue.
        SendClearForActor(client, session.SlotDataModel, completion.ActorId, source);
        RecordActor(completion, string.Empty, source);
        _goalPending = true;
    }

    private void RecordActor(ApClearCompletion completion, string reason, string source)
    {
        var added = ApItemApplier.RecordClearActor(completion.ActorId);
        ApLog.Info(
            LogCategory,
            $"clear actor={completion.ActorId} dungeon={completion.DungeonId} " +
            $"phase={completion.CurrentPhase}/{completion.MaxPhase} mode={completion.ModeId} " +
            $"quit={completion.QuitMode} adopted={completion.Adopted} " +
            $"source={source} " +
            $"{(added ? "recorded" : "already recorded")}" +
            (string.IsNullOrEmpty(reason) ? string.Empty : $" ({reason})"));
    }

    protected override void OnPoll()
    {
        if (!ApJsBridge.IsReady)
            return;

        if (!ApMode.Enabled)
        {
            LastSnapshot = null;
            SyncPlan(enabled: false);
            return;
        }

        if (!GameGate.IsSaveLoaded || !ApItemApplier.LedgerLoaded)
            return;

        if (!SyncPlan(enabled: true))
            return;

        var snapshot = ApClearBridge.State();
        if (snapshot != null)
        {
            LastSnapshot = snapshot;

            // The event is the primary path; this recovers a completion whose event was
            // stranded (late install, reconnect, a restored final phase). An actor that is
            // already in the ledger needs nothing from the outbox.
            foreach (var completion in snapshot.Completed)
            {
                if (ApItemApplier.ClearedActors.Contains(completion.ActorId))
                    continue;

                var source = string.IsNullOrEmpty(completion.Source)
                    ? "poll"
                    : completion.Source + ":poll";
                HandleClear(completion, source);
            }
        }

        DrainPendingActors();

        var client = ApClient.Current;
        if (client == null)
            return;

        var session = client.Session;
        if (!session.IsConnected || session.SlotDataModel == null)
            return;

        if (!GameGate.IsSafeForApState)
            return;

        // A clear check the server already has is AP state too. Merging it covers a
        // crash between the check send and the ledger save, and a save reload.
        MergeServerActors(client, session.SlotDataModel);
        SendPendingClearLocations(client, session.SlotDataModel);
        EvaluateGoal(client, session, session.SlotDataModel);
    }

    private void DrainPendingActors()
    {
        if (_pendingActors.Count == 0)
            return;

        foreach (var actorId in _pendingActors.ToArray())
        {
            if (!ApItemApplier.RecordClearActor(actorId))
            {
                _pendingActors.Remove(actorId);
                continue;
            }

            _pendingActors.Remove(actorId);
            ApLog.Info(LogCategory, $"clear actor={actorId} recorded from the pending queue");
        }
    }

    private void MergeServerActors(IApClient client, ApSlotData slotData)
    {
        var map = KeyIdMap(slotData);
        foreach (var actorId in ApClearCatalog.ActorIds)
        {
            if (ApItemApplier.ClearedActors.Contains(actorId))
                continue;

            var key = ApClearCatalog.LocationKey(actorId);
            if (!map.TryGetValue(key, out var locationId))
            {
                WarnUnknownKey(key);
                continue;
            }

            if (!client.IsLocationChecked(locationId))
                continue;

            if (ApItemApplier.RecordClearActor(actorId))
            {
                ApLog.Info(
                    LogCategory,
                    $"clear actor={actorId} adopted from the AP server checked set " +
                    $"location={locationId} key={key}");
            }
        }
    }

    private void SendPendingClearLocations(IApClient client, ApSlotData slotData)
    {
        var map = KeyIdMap(slotData);
        foreach (var actorId in ApItemApplier.ClearedActors.OrderBy(value => value))
            SendClearForActor(client, slotData, actorId, "state", map);
    }

    private void SendClearForActor(
        IApClient client,
        ApSlotData slotData,
        int actorId,
        string source,
        Dictionary<string, long>? map = null)
    {
        if (!ApClearCatalog.IsKnownActor(actorId))
            return;

        var key = ApClearCatalog.LocationKey(actorId);
        if (HasClaimed(key))
            return;

        map ??= KeyIdMap(slotData);
        if (!map.TryGetValue(key, out var locationId))
        {
            WarnUnknownKey(key);
            return;
        }

        var session = client.Session;
        if (client.IsLocationChecked(locationId))
        {
            TryClaim(key);
            return;
        }

        var queued = client.CheckLocation(locationId);
        if (queued)
        {
            TryClaim(key);
            _sent++;
            ApLog.Info(
                LogCategory,
                $"clear check queued actor={actorId} location={locationId} key={key} " +
                $"source={(string.IsNullOrEmpty(source) ? "edge" : source)}");
            return;
        }

        // This server is authoritative here: the client already knows the check or has
        // it pending locally. Once connected, a false answer is final, not a retry loop.
        if (session.IsConnected)
            TryClaim(key);
    }

    private void EvaluateGoal(IApClient client, ISessionInfo session, ApSlotData slotData)
    {
        var ledgerActors = ApItemApplier.ClearedActors;
        var actors = CountGoalActors(slotData, ledgerActors);
        var count = actors.Count;
        var zoneCopies = ApItemApplier.ZoneAccess.Count;
        if (count != _lastClearedCount || zoneCopies != _lastZoneCopyCount)
        {
            _lastClearedCount = count;
            _lastZoneCopyCount = zoneCopies;
            ApLog.Info(
                LogCategory,
                $"cleared {count}/{ApClearCatalog.GoalCharacterCount} distinct character(s) " +
                $"[{string.Join(",", actors)}] " +
                $"copies={zoneCopies}/{ApClearCatalog.RequiredZoneAccessCopies}" +
                (ledgerActors.Count != count ? $" (ledger={ledgerActors.Count})" : string.Empty));
        }

        if (!ApClearPolicy.GoalReached(count, zoneCopies))
        {
            _goalPending = false;
            return;
        }

        if (ApItemApplier.VictorySent)
        {
            _goalSent = true;
            _goalPending = false;
            return;
        }

        // The server status is the authoritative "already won" signal. Mark the ledger
        // so a reload with a fresh socket does not resend.
        if (session.ServerGoalAchieved)
        {
            if (ApItemApplier.MarkVictorySent())
                ApLog.Info(LogCategory, "server client status is ClientGoal; goal marked sent");

            _goalSent = true;
            _goalPending = false;
            return;
        }

        if (!ApClearPolicy.ShouldSendGoal(
                session.IsConnected,
                GameGate.IsSafeForApState,
                session.ServerGoalAchieved,
                ApItemApplier.VictorySent,
                count,
                zoneCopies))
        {
            return;
        }

        // One poll of delay keeps the goal off the game's Quit/result path and lets the
        // clear location enter the sender queue first.
        if (!_goalPending)
        {
            _goalPending = true;
            ApLog.Info(
                LogCategory,
                $"goal pending: {count} distinct clears, " +
                $"copies={zoneCopies}/{ApClearCatalog.RequiredZoneAccessCopies}; " +
                "sending on the next poll");
            return;
        }

        if (!_victoryReporter.ReportGoal())
        {
            ApLog.RateLimited(
                "clear-goal-send",
                TimeSpan.FromSeconds(10),
                LogCategory,
                "the goal status could not be queued; retrying on the next poll");
            return;
        }

        ApItemApplier.MarkVictorySent();
        _goalSent = true;
        _goalPending = false;

        var publishedActors = actors.ToArray();
        ApEventBus.Publish(
            ApEventType.Victory,
            "watcher:clear",
            $"Victory: {count} distinct characters cleared",
            key: "victory",
            json: JsonSerializer.Serialize(new { count, actors = publishedActors }));

        ApLog.Info(
            LogCategory,
            $"sent goal achieved after {count} distinct clears " +
            $"[{string.Join(",", publishedActors)}] (one StatusUpdate ClientGoal)");
    }

    private bool SyncPlan(bool enabled)
    {
        var signature = ApClearPolicy.PlanSignature(enabled);
        if (string.Equals(signature, _lastPlanSignature, StringComparison.Ordinal))
            return enabled;

        if (!ApClearBridge.Arm(enabled))
        {
            ApLog.RateLimited(
                "clear-arm",
                TimeSpan.FromSeconds(10),
                LogCategory,
                "clear module is not ready to arm; retrying");
            return false;
        }

        _lastPlanSignature = signature;
        ApLog.Info(
            LogCategory,
            enabled
                ? "clear armed (Quit WinQuit/Phase6FinalQuit + restore adoption)"
                : "clear disarmed (Archipelago inactive)");
        return enabled;
    }

    /// <summary>
    /// The goal counts only characters whose clear key is declared by this seed. A
    /// non-entitled DLC actor cannot be played (the character firewall), and no location
    /// would exist for it, so it must not count toward the world's 3-clear completion.
    /// </summary>
    private static List<int> CountGoalActors(ApSlotData? slotData, IReadOnlyList<int> actors)
    {
        if (slotData == null)
            return actors.OrderBy(value => value).ToList();

        var declared = new HashSet<string>(StringComparer.Ordinal);
        foreach (var key in slotData.LocationIds.Values)
        {
            if (!string.IsNullOrEmpty(key))
                declared.Add(key);
        }

        return actors
            .Where(actor => declared.Contains(ApClearCatalog.LocationKey(actor)))
            .OrderBy(actor => actor)
            .ToList();
    }

    private void WarnUnknownKey(string key)
    {
        if (_unknownKeys.Add(key))
            ApLog.Warn(LogCategory, $"location key '{key}' is not in slot_data.location_ids");
    }

    private Dictionary<string, long> KeyIdMap(ApSlotData slotData)
    {
        var signature = $"{slotData.WorldVersion}|{slotData.LocationIds.Count}";
        if (_keyIds != null && string.Equals(signature, _keyMapSignature, StringComparison.Ordinal))
            return _keyIds;

        var map = new Dictionary<string, long>(StringComparer.Ordinal);
        foreach (var pair in slotData.LocationIds)
        {
            if (!string.IsNullOrEmpty(pair.Value))
                map[pair.Value] = pair.Key;
        }

        _keyIds = map;
        _keyMapSignature = signature;
        return map;
    }

    private static ApClearCompletion ParseCompletion(JsonElement root)
        => new()
        {
            ActorId = GetInt(root, "actorId"),
            DungeonId = GetInt(root, "dungeonId"),
            CurrentPhase = GetInt(root, "currentPhase"),
            MaxPhase = GetInt(root, "maxPhase"),
            ModeId = GetInt(root, "modeId"),
            QuitMode = GetInt(root, "quitMode"),
            DungeonFinished = GetBool(root, "dungeonFinished"),
            PhaseFinished = GetBool(root, "phaseFinished"),
            Adopted = GetBool(root, "adopted"),
            Source = GetString(root, "source")
        };

    private static int GetInt(JsonElement root, string property)
        => root.ValueKind == JsonValueKind.Object
           && root.TryGetProperty(property, out var value)
           && value.TryGetInt32(out var number)
            ? number
            : 0;

    private static string GetString(JsonElement root, string property)
        => root.ValueKind == JsonValueKind.Object
           && root.TryGetProperty(property, out var value)
           && value.ValueKind == JsonValueKind.String
            ? value.GetString() ?? string.Empty
            : string.Empty;

    private static bool GetBool(JsonElement root, string property)
        => root.ValueKind == JsonValueKind.Object
           && root.TryGetProperty(property, out var value)
           && value.ValueKind == JsonValueKind.True;
}
