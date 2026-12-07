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
/// character clear, and reports the Archipelago goal exactly once when the seed's
/// victory condition (#149) is met in the same seed+slot.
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
    private readonly List<ApClearCompletion> _pendingCompletions = new();
    private readonly HashSet<string> _processedRuns = new(StringComparer.Ordinal);
    private readonly HashSet<string> _unknownKeys = new(StringComparer.Ordinal);
    private string _lastPlanSignature = string.Empty;
    private Dictionary<string, long>? _keyIds;
    private string _keyMapSignature = string.Empty;
    private int _sent;
    private int _lastGoalProgress = -1;
    private int _lastZoneCopyCount = -1;
    private string _lastClearDecision = string.Empty;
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
        var slot = ApClient.Current?.Session.SlotDataModel;
        var settings = slot == null
            ? ApGoalSettings.Default
            : ApGoalSettings.FromOptions(
                slot.Options.VictoryCondition,
                slot.Options.GoalCharacterCount,
                slot.Options.GoalSpecificCharacter,
                slot.Options.GoalClearCount,
                slot.Options.GoalMinimumDifficulty,
                slot.Options.GoalMinimumHeat);
        var qualified = ApClearPolicy.EffectiveQualifiedActors(
            settings, ApItemApplier.QualifiedActors, ledgerActors);
        var progress = ApClearPolicy.QualifiedProgress(
            settings, qualified, ApItemApplier.QualifiedClears);
        var goalActors = CountGoalActors(slot, ledgerActors);
        var victory = ApItemApplier.VictorySent
            ? "sent"
            : watcher?._goalPending == true ? "pending" : "no";
        var copies = ApItemApplier.ZoneAccess.Count;
        var lastDecision = watcher == null || watcher._lastClearDecision.Length == 0
            ? "none"
            : watcher._lastClearDecision;
        return $"{state} sent={Sent} cleared={goalActors.Count} " +
               $"qualified={qualified.Count}/{ApItemApplier.QualifiedClears} " +
               $"goal={settings.ConditionName}:{progress}/{settings.RequiredProgress} " +
               $"min={settings.DifficultyName} minHeat={settings.MinimumHeat} " +
               $"copies={copies}/{ApClearCatalog.RequiredZoneAccessCopies} " +
               $"victory={victory} lastClear={lastDecision}";
    }

    protected override void OnSaveLoadedCore(bool isNew) => ResetState();

    protected override void OnSaveUnloadedCore() => ResetState();

    private void ResetState()
    {
        _lastPlanSignature = string.Empty;
        _keyMapSignature = string.Empty;
        _keyIds = null;
        _unknownKeys.Clear();
        _pendingCompletions.Clear();
        _processedRuns.Clear();
        _sent = 0;
        _lastGoalProgress = -1;
        _lastZoneCopyCount = -1;
        _lastClearDecision = string.Empty;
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

        // One completion per run per session. The poll snapshot and the drained JS event
        // can both see the same completion; without this, an empty run id would be
        // recorded twice. The key is the stable run id when the game exposes one, else
        // the JS run-object sequence (stable across a re-arm).
        if (IsDuplicateCompletion(completion))
            return;

        // The ledger can still be loading during the first seconds of a save. Keep the
        // whole completion in memory so a clear is never lost; the poll drains it once
        // the ledger is ready and sends its location before any goal packet.
        if (!ApItemApplier.LedgerLoaded)
        {
            QueuePendingCompletion(completion);
            ApLog.Info(
                LogCategory,
                $"clear actor={completion.ActorId} dungeon={completion.DungeonId} " +
                $"phase={completion.CurrentPhase}/{completion.MaxPhase} mode={completion.ModeId} " +
                $"heat={completion.Heat} heatSrc={completion.HeatSource} quit={completion.QuitMode} runSeq={completion.RunSeq} " +
                $"restored={completion.Restored} source={source} " +
                "queued until the item ledger is loaded");
            return;
        }

        var client = ApClient.Current;
        if (client == null)
        {
            RecordCompletion(completion, "the AP client is unavailable", source);
            return;
        }

        var session = client.Session;
        if (!session.IsConnected || session.SlotDataModel == null || !GameGate.IsSafeForApState)
        {
            RecordCompletion(completion, "Archipelago is not connected/safe", source);
            return;
        }

        // Ordering (#83): the clear location is queued before the actor is added to the
        // AP state. The goal itself is only evaluated on the next poll, so the location
        // packet is already ahead of the StatusUpdate in the sender queue.
        SendClearForActor(client, session.SlotDataModel, completion.ActorId, source);
        RecordCompletion(completion, string.Empty, source);
        _goalPending = true;
    }

    private void QueuePendingCompletion(ApClearCompletion completion)
    {
        var key = ApClearPolicy.CompletionKey(completion.RunId, completion.RunSeq);
        if (key.Length > 0)
        {
            if (_pendingCompletions.Any(entry =>
                    ApClearPolicy.CompletionKey(entry.RunId, entry.RunSeq) == key))
            {
                return;
            }
        }
        else if (_pendingCompletions.Any(entry => entry.ActorId == completion.ActorId))
        {
            return;
        }

        _pendingCompletions.Add(completion);
    }

    /// <summary>
    /// One completion per run per session. The stable run id wins when the game exposes
    /// one; otherwise the JS run-object sequence dedupes the poll snapshot against the
    /// drained event and across a re-arm. A completion with neither falls back to the
    /// saved cleared-actor set, which is the pre-runSeq conservative behaviour.
    /// </summary>
    private bool IsDuplicateCompletion(ApClearCompletion completion)
    {
        var key = ApClearPolicy.CompletionKey(completion.RunId, completion.RunSeq);
        if (key.Length > 0)
            return !_processedRuns.Add(key);

        return ApItemApplier.ClearedActors.Contains(completion.ActorId);
    }

    private void RecordCompletion(ApClearCompletion completion, string reason, string source)
    {
        var added = ApItemApplier.RecordClearActor(completion.ActorId);
        var replay = ApClearPolicy.GoalClearIsReplay(
            completion.Restored, actorWasAlreadyRecorded: !added);
        var goalQueued = ApItemApplier.QueueGoalClear(
            completion.ActorId,
            completion.ModeId,
            completion.Heat,
            completion.RunId,
            replay);

        ApLog.Info(
            LogCategory,
            $"clear actor={completion.ActorId} dungeon={completion.DungeonId} " +
            $"phase={completion.CurrentPhase}/{completion.MaxPhase} mode={completion.ModeId} " +
            $"heat={completion.Heat} heatSrc={completion.HeatSource} quit={completion.QuitMode} adopted={completion.Adopted} " +
            $"restored={completion.Restored} " +
            $"runId={(string.IsNullOrEmpty(completion.RunId) ? "-" : completion.RunId)} " +
            $"runSeq={completion.RunSeq} replay={replay} " +
            $"source={source} " +
            $"{(added ? "recorded" : "already recorded")} " +
            $"goalQueued={goalQueued}" +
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
            // stranded (late install, reconnect, a restored final phase). HandleClear
            // dedupes the poll snapshot against the drained event with the run identity
            // (run id, else the JS run-object sequence).
            foreach (var completion in snapshot.Completed)
            {
                var source = string.IsNullOrEmpty(completion.Source)
                    ? "poll"
                    : completion.Source + ":poll";
                HandleClear(completion, source);
            }
        }

        DrainPendingCompletions();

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

    private void DrainPendingCompletions()
    {
        if (_pendingCompletions.Count == 0)
            return;

        foreach (var completion in _pendingCompletions.ToArray())
        {
            if (!ApItemApplier.LedgerLoaded)
                return;

            RecordCompletion(completion, "from the pending queue", "queued");
            _pendingCompletions.Remove(completion);
            _goalPending = true;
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
        var settings = ApGoalSettings.FromOptions(
            slotData.Options.VictoryCondition,
            slotData.Options.GoalCharacterCount,
            slotData.Options.GoalSpecificCharacter,
            slotData.Options.GoalClearCount,
            slotData.Options.GoalMinimumDifficulty,
            slotData.Options.GoalMinimumHeat);

        // Evaluate every clear earned since the last poll. A below-filter clear is
        // dropped here only; its clear location was already sent above.
        DrainGoalClears(settings);
        RepairQualifiedClearCount(settings, slotData);

        var ledgerActors = ApItemApplier.ClearedActors;
        var qualifiedClears = ApItemApplier.QualifiedClears;
        var qualified = ApClearPolicy.EffectiveQualifiedActors(
            settings, ApItemApplier.QualifiedActors, ledgerActors);
        var progress = ApClearPolicy.QualifiedProgress(settings, qualified, qualifiedClears);
        var required = settings.RequiredProgress;
        var zoneCopies = ApItemApplier.ZoneAccess.Count;
        if (progress != _lastGoalProgress || zoneCopies != _lastZoneCopyCount)
        {
            _lastGoalProgress = progress;
            _lastZoneCopyCount = zoneCopies;
            ApLog.Info(
                LogCategory,
                $"goal {settings.ConditionName} {progress}/{required} " +
                $"qualified=[{string.Join(",", qualified.OrderBy(value => value))}] " +
                $"clears={qualifiedClears} min={settings.DifficultyName} " +
                $"minHeat={settings.MinimumHeat} " +
                $"copies={zoneCopies}/{ApClearCatalog.RequiredZoneAccessCopies}" +
                (ledgerActors.Count != qualified.Count
                    ? $" (ledger={ledgerActors.Count})"
                    : string.Empty));
        }

        if (!ApClearPolicy.GoalReached(
                settings, qualified, qualifiedClears, zoneCopies))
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
                settings,
                qualified,
                qualifiedClears,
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
                $"goal pending: {settings.ConditionName} {progress}/{required}, " +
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

        var publishedActors = qualified.OrderBy(value => value).ToArray();
        ApEventBus.Publish(
            ApEventType.Victory,
            "watcher:clear",
            $"Victory: {settings.ConditionName} goal reached",
            key: "victory",
            json: JsonSerializer.Serialize(new
            {
                condition = settings.ConditionName,
                progress,
                required,
                count = publishedActors.Length,
                actors = publishedActors,
                clears = qualifiedClears
            }));
        ApLog.Info(
            LogCategory,
            $"sent goal achieved after {settings.ConditionName} {progress}/{required} " +
            $"[{string.Join(",", publishedActors)}] (one StatusUpdate ClientGoal)");
    }

    /// <summary>
    /// Pre-3.2.3 ledgers can contain a qualified actor whose adopted first clear was never
    /// counted (#149 follow-up). For <c>total_clears</c>, each distinct qualified actor is
    /// a lower bound (it had at least one qualified clear), so raise the monotonic counter
    /// once. The declared-actor filter keeps a non-entitled/foreign actor out of the repair.
    /// </summary>
    private static void RepairQualifiedClearCount(ApGoalSettings settings, ApSlotData slotData)
    {
        if (settings.Condition != ApGoalCondition.TotalClears)
            return;

        var actors = CountGoalActors(slotData, ApItemApplier.QualifiedActors).Count;
        var clears = ApItemApplier.QualifiedClears;
        var repaired = ApClearPolicy.RepairedQualifiedClears(settings, actors, clears);
        if (repaired <= clears || !ApItemApplier.RaiseQualifiedClears(repaired))
            return;

        ApLog.Info(
            LogCategory,
            $"goal repaired qualifiedClears {clears}->{repaired} from {actors} qualified " +
            "actor(s) (pre-3.2.3 adopted-clear count)");
    }

    /// <summary>
    /// Evaluates the queued clears against the seed's difficulty/Entropy filters.
    /// A qualified clear advances the qualified set/counter; a below-filter clear is
    /// dropped without touching the goal progress (#149).
    /// </summary>
    private void DrainGoalClears(ApGoalSettings settings)
    {
        foreach (var pending in ApItemApplier.PendingGoalClears)
        {
            var qualified = ApClearPolicy.IsQualified(
                pending.ModeId,
                pending.Heat,
                settings.MinimumDifficulty,
                settings.MinimumHeat);

            if (qualified)
                ApItemApplier.RecordQualifiedClear(
                    pending.ActorId, pending.RunId, pending.Adopted);

            _lastClearDecision =
                $"actor={pending.ActorId} mode={pending.ModeId} heat={pending.Heat} " +
                $"qualified={qualified} replay={pending.Adopted}";
            ApLog.Info(
                LogCategory,
                $"goal clear {_lastClearDecision} " +
                $"(goal {settings.ConditionName}, min={settings.DifficultyName}, " +
                $"minHeat={settings.MinimumHeat})");

            ApItemApplier.RemoveGoalClear(pending);
        }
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
            Heat = GetInt(root, "heat"),
            RunId = GetString(root, "runId"),
            RunSeq = GetInt(root, "runSeq"),
            QuitMode = GetInt(root, "quitMode"),
            DungeonFinished = GetBool(root, "dungeonFinished"),
            PhaseFinished = GetBool(root, "phaseFinished"),
            Adopted = GetBool(root, "adopted"),
            Restored = GetBool(root, "restored"),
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
