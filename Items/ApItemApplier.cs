using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using BbEeArchipelagoMod.Adoption;
using BbEeArchipelagoMod.Bosses;
using BbEeArchipelagoMod.Client;
using BbEeArchipelagoMod.Fillers;
using BbEeArchipelagoMod.Potential;
using BbEeArchipelagoMod.Runtime;
using BbEeArchipelagoMod.Saves;
using BbEeArchipelagoMod.Traps;
using BbEeArchipelagoMod.UI;

namespace BbEeArchipelagoMod.Items;

/// <summary>
/// Main-thread item applier (issue #74). It owns the exactly-once contract between the
/// server stream, the save-resident ledger and the game mutation:
///
/// <list type="number">
/// <item>the stream is rebuilt from packet indexes (never persisted);</item>
/// <item>the ledger is read from <c>ModelClientCustomData.customData["bbee_ap"]</c>;</item>
/// <item>identity, cursor and prefix hash are verified before any item is touched;</item>
/// <item>the tail is applied in order; a failed item leaves the cursor before it;</item>
/// <item>the ledger and the game mutation are committed in one JS turn and saved once
/// at the batch boundary (<c>ManualSave</c>).</item>
/// </list>
///
/// The applier never runs on the socket thread: <see cref="ApClient"/> copies packets
/// and <see cref="ApRuntimeHost"/> drains them on the Unity thread.
/// </summary>
public static class ApItemApplier
{
    public const string CustomDataKey = ApItemLedger.CustomDataKey;

    private const int ReadTimeoutMs = 1500;
    private const int CommitTimeoutMs = 2500;
    private const int RetryMilliseconds = 1000;
    private const int ReadFailureTimeoutMs = 15000;
    private const int CommitFailureTimeoutMs = 15000;
    private const string MirrorMissingReason =
        "the game's client-custom-data mirror (DataBinding.DB.ClientCustomData) is unavailable; " +
        "the item ledger cannot be saved safely";

    private static readonly object Sync = new();

    private static ApItemApplierState _state = ApItemApplierState.Idle;
    private static ApItemLedger? _ledger;
    private static string _loadToken = string.Empty;
    private static string _lastError = string.Empty;
    private static bool _loaded;
    private static bool _loadAttempted;
    private static bool _needsNewIdentity;
    private static bool _identityValidated;
    private static long _identityGeneration = -1;
    private static bool _dirty;
    private static bool _refreshNeeded;
    private static bool _blocked;
    private static bool _adoptionRequired;
    private static bool _noticeShown;
    private static long _nextCommitAt;
    private static long _nextReadAt;
    private static long _readFailedAt;
    private static long _commitFailedAt;
    private static string _mirrorState = "unknown";
    private static int _lastReplaySkipCursor = -1;
    private static int _lastStreamCount;
    private static int _appliedThisSession;
    private static int _unmappedThisSession;
    private static bool _tickQueued;
    private static ApAdoptionPlan? _pendingAdoptionPlan;
    private static ApAdoptionSummary? _pendingAdoptionSummary;
    private static bool _unmappedWarningShown;

    public static ApItemApplierState State => _state;
    public static bool RequiresAdoption => _adoptionRequired;
    public static bool IsBlocked => _blocked;
    public static string LastError => _lastError;
    public static int AppliedThisSession => _appliedThisSession;

    /// <summary>The save ledger's one-time starting actor (0 when no ledger is loaded).</summary>
    public static int StartingCharacter => _ledger?.StartingCharacter ?? 0;

    /// <summary>True once the save ledger is loaded (not merely awaited).</summary>
    public static bool LedgerLoaded => _ledger != null;

    /// <summary>Applied Progressive Mind Upgrade copies (0..10; #77).</summary>
    public static int MindUpgradeCopies => _ledger?.MindUpgradeCopies ?? 0;

    /// <summary>AP-granted mind crystal ids (the usability set; #77).</summary>
    public static IReadOnlyList<int> MindCrystals
        => _ledger == null ? Array.Empty<int>() : _ledger.MindCrystals;

    /// <summary>AP-granted potential lines (the Breed offer pool; #76).</summary>
    public static IReadOnlyList<ApLedgerPotentialLine> PotentialLines
        => _ledger == null ? Array.Empty<ApLedgerPotentialLine>() : _ledger.PotentialLines;

    /// <summary>The seed's persisted Potential mode (#138); defaults to offers.</summary>
    public static string PotentialHandling
        => _ledger?.PotentialHandling ?? ApPotentialMode.AddToPool;

    /// <summary>
    /// Records the seed's <c>potential_handling</c> mode in the save ledger (#138) so an
    /// offline restart keeps the behaviour. Returns true when the stored value changed.
    /// </summary>
    public static bool RecordPotentialHandling(string? mode)
    {
        if (!ApPotentialMode.IsKnown(mode))
            return false;

        lock (Sync)
        {
            if (_ledger == null)
                return false;

            var normalized = ApPotentialMode.Normalize(mode);
            if (string.Equals(_ledger.PotentialHandling, normalized, StringComparison.Ordinal))
                return false;

            _ledger.PotentialHandling = normalized;
            _ledger.Touch();
            _dirty = true;
            return true;
        }
    }

    /// <summary>AP-granted shared zone-access zones (#78; 2..6, zone 1 is implicit).</summary>
    public static IReadOnlyList<int> ZoneAccess
        => _ledger == null ? Array.Empty<int>() : _ledger.ZoneAccess;

    /// <summary>Heat Regulator copies received (#108), 0..10.</summary>
    public static int HeatRegulators => _ledger?.HeatRegulators ?? 0;

    /// <summary>True when Advanced Mode was received (#108 optional mode ladder).</summary>
    public static bool AdvancedModeUnlocked => _ledger?.AdvancedModeUnlocked == true;

    /// <summary>True when Normal Mode was received (#108 optional mode ladder).</summary>
    public static bool NormalModeUnlocked => _ledger?.NormalModeUnlocked == true;

    /// <summary>Escape death copies received (#162), 0..3; never consumed.</summary>
    public static int RebornLives => _ledger?.RebornLives ?? 0;

    /// <summary>Progressive Tactic Rarity copies received (#163), 0..3.</summary>
    public static int TacticRarity => _ledger?.TacticRarity ?? 0;

    /// <summary>The tactic rarity floor derived from the copy count (#163).</summary>
    public static int TacticRarityFloor => _ledger?.TacticRarityFloor ?? 1;

    /// <summary>Queued trap receipts (#79); applied by the JS room-finish boundary.</summary>
    public static IReadOnlyList<ApLedgerTrap> PendingTraps
        => _ledger == null ? Array.Empty<ApLedgerTrap>() : _ledger.PendingTraps;

    /// <summary>AP-owned active run debuffs (#79).</summary>
    public static IReadOnlyList<ApLedgerTrap> ActiveTraps
        => _ledger == null ? Array.Empty<ApLedgerTrap>() : _ledger.ActiveTraps;

    /// <summary>The per-run zone 1–4 boss route (#186); null before the first armed session.</summary>
    public static ApLedgerBossRoute? BossRoute => _ledger?.BossRoute;

    /// <summary>Queued filler receipts (#80); applied by the JS boundary module.</summary>
    public static IReadOnlyList<ApLedgerFiller> PendingFillers
        => _ledger == null ? Array.Empty<ApLedgerFiller>() : _ledger.BufferedFillers;

    /// <summary>Permanent EP/Repair Kit received counts (#165).</summary>
    public static ApLedgerFillerReceived FillerReceived
        => _ledger?.FillerReceived ?? new ApLedgerFillerReceived();

    /// <summary>True once the permanent filler counts cover the applied prefix (#165).</summary>
    public static bool FillerReceivedMigrated => _ledger?.FillerReceivedMigrated ?? false;

    /// <summary>Distinct characters that cleared a run in this seed+slot (#83).</summary>
    public static IReadOnlyList<int> ClearedActors
        => _ledger == null ? Array.Empty<int>() : _ledger.ClearedActors;

    /// <summary>True once the Archipelago goal was queued for this seed+slot (#83).</summary>
    public static bool VictorySent => _ledger?.VictorySent ?? false;

    /// <summary>Distinct characters whose clear qualified for the goal (#149).</summary>
    public static IReadOnlyList<int> QualifiedActors
        => _ledger == null ? Array.Empty<int>() : _ledger.QualifiedActors;

    /// <summary>Monotonic qualified clear count for <c>total_clears</c> (#149).</summary>
    public static int QualifiedClears => _ledger?.QualifiedClears ?? 0;

    /// <summary>Clears still waiting for the goal-filter decision (#149).</summary>
    public static IReadOnlyList<ApLedgerGoalClear> PendingGoalClears
        => _ledger == null
            ? Array.Empty<ApLedgerGoalClear>()
            : _ledger.PendingGoalClears.ToArray();

    /// <summary>
    /// Queues one clear for the goal filter (#149). The caller must be on the
    /// Unity thread; the next applier tick commits/saves the ledger.
    /// </summary>
    public static bool QueueGoalClear(
        int actorId, int dungeonMode, int heat, string? runId, bool adopted)
    {
        if (_ledger == null || actorId <= 0)
            return false;

        if (!_ledger.QueueGoalClear(actorId, dungeonMode, heat, runId, adopted))
            return false;

        _dirty = true;
        return true;
    }

    /// <summary>Records one qualified clear in the save ledger (#149).</summary>
    public static bool RecordQualifiedClear(int actorId, string? runId, bool adopted)
    {
        if (_ledger == null || !_ledger.RecordQualifiedClear(actorId, runId, adopted))
            return false;

        _dirty = true;
        return true;
    }

    /// <summary>
    /// Raises the monotonic qualified-clear counter to a lower bound recovered from the
    /// qualified actor set (#149 follow-up). Returns true when the ledger changed.
    /// </summary>
    public static bool RaiseQualifiedClears(int minimum)
    {
        if (_ledger == null || !_ledger.RaiseQualifiedClears(minimum))
            return false;

        _dirty = true;
        return true;
    }

    /// <summary>Removes one evaluated goal-clear entry (#149).</summary>
    public static bool RemoveGoalClear(ApLedgerGoalClear? entry)
    {
        if (_ledger == null || !_ledger.RemoveGoalClear(entry))
            return false;

        _dirty = true;
        return true;
    }

    /// <summary>Filler receipt counters for F1 (derived from <see cref="PendingFillers"/>).</summary>
    public static ApLedgerFillerBalances? FillerBalances => _ledger?.FillerBalances;

    /// <summary>Monotonic room counter owned by the trap lifecycle (#79).</summary>
    public static int TrapRoomCounter => _ledger?.RoomCounter ?? 0;

    /// <summary>Last room key counted by the trap lifecycle (#79).</summary>
    public static string TrapRoomKey => _ledger?.TrapRoomKey ?? string.Empty;

    /// <summary>
    /// Applies the trap state returned by <c>js/bbee_traps.js</c> after the model mutation.
    /// Pending traps are removed by stream index only, so a receipt that arrived after the
    /// policy call survives; the active list is the AP-owned replacement. The caller must
    /// be on the Unity thread and the next applier tick commits/saves the ledger.
    /// </summary>
    public static bool ApplyTrapState(string? json, out string error)
    {
        error = string.Empty;

        if (!ApRuntimeHost.IsMainThread)
        {
            error = "the trap state update was not on the Unity thread";
            return false;
        }

        if (!ApTrapStateUpdate.TryParse(json, out var update, out error))
            return false;

        lock (Sync)
        {
            if (_ledger == null)
            {
                error = "the trap state arrived before the save ledger was loaded";
                return false;
            }

            foreach (var index in update.Consumed)
                _ledger.PendingTraps.RemoveAll(trap => trap.StreamIndex == index);

            _ledger.ActiveTraps = update.Active
                .Select(trap => new ApLedgerTrap
                {
                    StreamIndex = trap.StreamIndex,
                    TrapId = trap.TrapId,
                    Tier = trap.Tier,
                    State = "active",
                    BuffId = trap.BuffId,
                    ExpiresAt = trap.ExpiresAt,
                    Severity = trap.Severity,
                    Display = trap.Display
                })
                .ToList();
            _ledger.RoomCounter = Math.Max(0, update.RoomCounter);
            _ledger.TrapRoomKey = update.LastRoomKey ?? string.Empty;
            _ledger.Touch();
            _dirty = true;
            return true;
        }
    }

    /// <summary>
    /// Persists the zone 1–4 boss route computed by <c>js/bbee_bosses.js</c> at session start
    /// (#186). The parser validates every range; a new run replaces the previous route. The
    /// caller must be on the Unity thread and the next applier tick commits/saves the ledger.
    /// </summary>
    public static bool ApplyBossRoute(string? json, out string error)
    {
        error = string.Empty;

        if (!ApRuntimeHost.IsMainThread)
        {
            error = "the boss route update was not on the Unity thread";
            return false;
        }

        if (!ApBossRouteUpdate.TryParse(json, out var route, out error))
            return false;

        lock (Sync)
        {
            if (_ledger == null)
            {
                error = "the boss route arrived before the save ledger was loaded";
                return false;
            }

            _ledger.BossRoute = route;
            _ledger.Touch();
            _dirty = true;
            return true;
        }
    }

    /// <summary>
    /// Records one distinct character clear in the save ledger (#83). The caller must be
    /// on the Unity thread; the next applier tick commits/saves the ledger.
    /// </summary>
    public static bool RecordClearActor(int actorId)
    {
        if (_ledger == null || actorId <= 0)
            return false;

        if (!_ledger.TryAddClearedActor(actorId))
            return false;

        _dirty = true;
        return true;
    }

    /// <summary>Marks the Archipelago goal as sent in the save ledger (#83).</summary>
    public static bool MarkVictorySent()
    {
        if (_ledger == null || !_ledger.TryMarkVictorySent())
            return false;

        _dirty = true;
        return true;
    }

    /// <summary>
    /// Applies the filler consumption reported by <c>js/bbee_filler.js</c> after the game
    /// effect (EP, repair, AP, Fragmented Mind) succeeded. Only the reported stream indexes
    /// are removed, so a receipt that arrived after the boundary survives; the next applier
    /// tick commits/saves the ledger. The caller must be on the Unity thread.
    /// </summary>
    public static bool ApplyFillerState(string? json, out string error)
    {
        error = string.Empty;

        if (!ApRuntimeHost.IsMainThread)
        {
            error = "the filler state update was not on the Unity thread";
            return false;
        }

        if (!ApFillerStateUpdate.TryParse(json, out var update, out error))
            return false;

        if (update.Consumed.Count == 0)
            return true;

        lock (Sync)
        {
            if (_ledger == null)
            {
                error = "the filler state arrived before the save ledger was loaded";
                return false;
            }

            var removed = _ledger.ConsumeFillers(update.Consumed);
            if (removed <= 0)
                return true;

            _dirty = true;
            ApLog.Info(
                "Fillers",
                $"consumed {removed} filler receipt(s) " +
                $"{(update.Action.Length == 0 ? string.Empty : $"({update.Action}) ")}" +
                $"pending={_ledger.BufferedFillers.Count} " +
                $"ep={_ledger.FillerBalances.ExchangePoints} " +
                $"heal={_ledger.FillerBalances.RepairKits} " +
                $"ap={_ledger.FillerBalances.AbilityPoints} " +
                $"frag={_ledger.FillerBalances.Fragments}");
            return true;
        }
    }

    /// <summary>
    /// Diagnostics-only (#78 restore probe): removes one zone from the live ledger so a
    /// restored run in that zone exercises the forced loss. The next applier tick commits
    /// the change. Returns true when an entry was actually removed.
    /// </summary>
    public static bool RemoveZoneForDiagnostics(int zone)
    {
        if (zone is < 2 or > 6)
            return false;

        if (!ApRuntimeHost.IsMainThread)
        {
            ApRuntimeHost.Post(() => RemoveZoneForDiagnostics(zone));
            return false;
        }

        lock (Sync)
        {
            if (_ledger == null)
                return false;

            // Lock the zone by lowering the progressive copy count to zone - 2
            // (zone N needs N-1 copies, #140).
            var target = Math.Clamp(zone - 2, 0, ApItemLedger.ProgressiveZoneAccessCap);
            if (_ledger.ProgressiveZoneAccess <= target)
                return false;

            _ledger.ProgressiveZoneAccess = target;

            // Desired state is not part of the cursor/hash; committing it is enough for
            // the next login/restore to see the zone as locked.
            _dirty = true;
            return true;
        }
    }

    /// <summary>Unity main-thread pump; called once per frame by <see cref="ApRuntimeHost"/>.</summary>
    public static void Tick()
    {
        if (!ApRuntimeHost.IsMainThread)
        {
            ApRuntimeHost.Post(Tick);
            return;
        }

        try
        {
            TickCore();
        }
        catch (Exception exception)
        {
            _lastError = $"item applier failed: {exception.GetType().Name}: {exception.Message}";
            ApLog.Exception("Items", "item applier tick failed", exception);
        }
    }

    /// <summary>Drops all process state (plugin unload / client restart).</summary>
    public static void Reset()
    {
        lock (Sync)
        {
            _state = ApItemApplierState.Idle;
            _ledger = null;
            _loadToken = string.Empty;
            _lastError = string.Empty;
            _loaded = false;
            _loadAttempted = false;
            _needsNewIdentity = false;
            _identityValidated = false;
            _identityGeneration = -1;
            _dirty = false;
            _refreshNeeded = false;
            _blocked = false;
            _adoptionRequired = false;
            _noticeShown = false;
            _nextCommitAt = 0;
            _nextReadAt = 0;
            _readFailedAt = 0;
            _commitFailedAt = 0;
            _mirrorState = "unknown";
            _lastReplaySkipCursor = -1;
            _lastStreamCount = 0;
            _appliedThisSession = 0;
            _unmappedThisSession = 0;
            _tickQueued = false;
            _pendingAdoptionPlan = null;
            _pendingAdoptionSummary = null;
            _unmappedWarningShown = false;
            ApAdoptionService.Reset();
        }
    }

    public static void Shutdown() => Reset();

    /// <summary>Called by the client when a new <c>ReceivedItems</c> batch was copied.</summary>
    public static void NotifyItemsAvailable()
    {
        // Queue the hint instead of applying synchronously: on the first connect the
        // client is still finishing OnConnectSuccess (identity/drift) when the replay
        // arrives. Coalesce a burst (a full replay can be hundreds of packets) into
        // one extra tick; the normal per-frame Tick is the fallback.
        if (_tickQueued)
            return;

        _tickQueued = true;
        ApRuntimeHost.Post(() =>
        {
            _tickQueued = false;
            Tick();
        });
    }

    public static string Describe()
    {
        var stream = ApClient.Current?.ItemStream;
        var count = stream?.Count ?? _lastStreamCount;
        var ledger = _ledger;
        var cursor = ledger?.LastAppliedIndex ?? 0;
        var sets = ledger == null
            ? "none"
            : $"c{ledger.Characters.Count} p{ledger.PotentialLines.Count} " +
              $"x{ledger.MindCrystals.Count} z{ledger.ProgressiveZoneAccess} " +
              $"heat{ledger.HeatRegulators} " +
              $"m{ledger.MindUpgradeCopies} t{ledger.PendingTraps.Count}/{ledger.ActiveTraps.Count} " +
              $"f{ledger.BufferedFillers.Count} u{ledger.UnmappedItems.Count} " +
              $"reborn{ledger.RebornLives} rarity{ledger.TacticRarity}";

        return $"state={_state} cursor={cursor}/{count} applied={_appliedThisSession} " +
               $"unmapped={_unmappedThisSession} sets={sets} dirty={_dirty} " +
               $"mirror={_mirrorState} adopted={ledger?.Adopted ?? false} " +
               $"error={(_lastError.Length == 0 ? "none" : _lastError)}";
    }

    /// <summary>Filler totals for the F1 panel (#80).</summary>
    public static string FillerSummary()
    {
        var ledger = _ledger;
        if (ledger == null)
            return string.Empty;

        return $"EP received {ledger.FillerBalances.ExchangePoints} | " +
               $"Repair Kits received {ledger.FillerBalances.RepairKits} | " +
               $"AP pending {ledger.FillerBalances.AbilityPoints} | " +
               $"Fragmented Mind pending {ledger.FillerBalances.Fragments}";
    }

    // ---------------------------------------------------------------- scheduler

    private static void TickCore()
    {
        if (!ApJsBridge.IsReady)
            return;

        if (!GameGate.IsSaveLoaded)
        {
            if (_loaded)
                ResetForUnload();
            return;
        }

        var token = $"{GameGate.SaveSlot}|{GameGate.IsNewSave}";
        if (!_loaded || !string.Equals(token, _loadToken, StringComparison.Ordinal))
            ResetForLoad(token);

        if (_ledger == null)
        {
            if (!_adoptionRequired)
            {
                TryLoadLedgerOnce();
                if (_ledger == null)
                    return;
            }
        }

        if (_ledger == null)
        {
            // Existing save without a ledger: the adoption flow owns the consent, the
            // save read and the ledger rebuild. It needs the connected session because
            // the cursor is set to the end of the server replay (#90).
            var adoptionClient = ApClient.Current;
            if (adoptionClient == null)
            {
                _state = ApItemApplierState.WaitingForClient;
                return;
            }

            var adoptionSession = adoptionClient.Session;
            if (!adoptionSession.IsConnected || adoptionSession.SlotDataModel == null)
            {
                _state = ApItemApplierState.WaitingForClient;
                return;
            }

            ApAdoptionService.Tick(
                adoptionClient,
                adoptionSession,
                adoptionClient.ItemStream,
                adoptionSession.SlotDataModel);

            if (ApAdoptionService.IsBlocked)
            {
                Block(ApAdoptionService.BlockedReason, adoptionMismatch: true);
                return;
            }

            if (!ApAdoptionService.TryTakeLedger(out var adoptedLedger, out var adoptedPlan, out var adoptedSummary))
            {
                _state = ApItemApplierState.AdoptionRequired;
                return;
            }

            _ledger = adoptedLedger;
            _adoptionRequired = false;
            _identityValidated = true;
            _identityGeneration = adoptionSession.Generation;
            _dirty = true;
            _pendingAdoptionPlan = adoptedPlan;
            _pendingAdoptionSummary = adoptedSummary;
            _state = ApItemApplierState.Ready;
            ApLog.Info("Items", $"adoption created ledger {_ledger.Describe()}");
        }

        if (_blocked)
            return;

        var client = ApClient.Current;
        if (client == null)
        {
            _state = ApItemApplierState.WaitingForClient;
            return;
        }

        var session = client.Session;
        if (!session.IsConnected || session.SlotDataModel == null)
        {
            _state = ApItemApplierState.WaitingForClient;
            return;
        }

        if (!_identityValidated || _identityGeneration != session.Generation)
        {
            if (!ValidateIdentity(session))
                return;

            _identityGeneration = session.Generation;
        }

        // The namespace/JS/save gate is the same one every other feature uses. It is
        // deliberately after the ledger/identity read so a blocked save can still show
        // its error instead of silently doing nothing.
        if (!GameGate.IsSafeForApState)
        {
            _state = ApItemApplierState.WaitingForSave;
            return;
        }

        // Adoption corroborated locations are queued once and retried across a
        // disconnect; the outbox is independent from the item cursor (#90).
        ApAdoptionService.DrainPendingLocations(client, session.SlotDataModel!);

        // A reconnecting client resets the in-memory stream before the index-0 replay
        // arrives. Do not mistake that empty view for a shorter server stream. A slow
        // replay is a warning, never a permanent block: only a ready stream that is
        // actually shorter than the cursor may block (ApItemApplyEngine).
        if (_ledger.LastAppliedIndex > 0 && !client.ItemStreamReady)
        {
            var connectedAt = session.ConnectedAt;
            if (connectedAt.HasValue
                && (DateTimeOffset.UtcNow - connectedAt.Value).TotalSeconds >= 10)
            {
                ApLog.RateLimited(
                    "items-stream-wait",
                    TimeSpan.FromSeconds(30),
                    "Items",
                    "waiting for the server item replay; the saved cursor is not validated yet");
            }

            _state = ApItemApplierState.WaitingForStream;
            return;
        }

        _state = ApItemApplierState.Ready;
        RepairUnmapped(client.ItemStream, session.SlotDataModel!);
        ApplyToStream(client.ItemStream, session.SlotDataModel!);
        if (!_blocked)
            MigrateFillerReceived(client.ItemStream, session.SlotDataModel!);
        CommitIfDirty();
    }

    // ---------------------------------------------------------------- unmapped repair

    /// <summary>
    /// Applies/prunes the recorded <see cref="ApItemLedger.UnmappedItems"/> queue once the
    /// slot data learns an id (#74/#90). Adoption recorded the ids that were unknown at
    /// that time; a later mod version can apply them from their recorded stream position.
    /// One-shot effects are pruned without replaying a historical trap/filler.
    /// </summary>
    private static void RepairUnmapped(ApItemStream stream, ApSlotData slotData)
    {
        var ledger = _ledger;
        if (ledger == null || ledger.UnmappedItems.Count == 0)
            return;

        var plan = ApUnmappedRepairPolicy.Plan(ledger, stream, slotData);
        if (!plan.Changed)
            return;

        var resolved = new HashSet<(int Index, long ItemId)>();
        var repaired = 0;

        foreach (var repair in plan.Prune)
            resolved.Add((repair.StreamIndex, repair.Item.ItemId));

        foreach (var repair in plan.Apply)
        {
            var handler = ApItemHandlers.Resolve(repair.Key.Family);
            if (handler == null)
                continue;

            ApItemHandlerResult result;
            try
            {
                result = handler.Apply(new ApItemContext(
                    repair.Item,
                    repair.Key,
                    repair.StreamIndex,
                    ledger,
                    ResolveItemName(repair.Item.ItemId)));
            }
            catch (Exception exception)
            {
                result = ApItemHandlerResult.Retry(
                    $"handler {handler.Name} threw {exception.GetType().Name}: {exception.Message}");
            }

            if (result.Status == ApItemApplyStatus.Reject)
            {
                // Deterministic refusal (for example an uninstalled DLC actor): the
                // receipt is known but cannot ever apply, so drop it instead of
                // retrying it every tick.
                resolved.Add((repair.StreamIndex, repair.Item.ItemId));
                ApLog.Warn(
                    "Items",
                    $"unmapped repair for item {repair.Item.ItemId} at index " +
                    $"{repair.StreamIndex} rejected: {result.Reason}");
                continue;
            }

            if (result.Status != ApItemApplyStatus.Applied)
            {
                ApLog.Warn(
                    "Items",
                    $"unmapped repair for item {repair.Item.ItemId} at index " +
                    $"{repair.StreamIndex} deferred: {result.Reason}");
                continue;
            }

            ledger.ApplyDesiredState(repair.Key, repair.StreamIndex);
            _refreshNeeded |= result.Refresh;
            resolved.Add((repair.StreamIndex, repair.Item.ItemId));
            repaired++;
        }

        if (resolved.Count == 0)
            return;

        var removed = ledger.UnmappedItems.RemoveAll(
            entry => entry != null && resolved.Contains((entry.FirstStreamIndex, entry.ItemId)));
        if (removed <= 0)
            return;

        ledger.Touch();
        _dirty = true;
        ApLog.Info(
            "Items",
            $"unmapped repair resolved={removed} applied={repaired} " +
            $"remaining={ledger.UnmappedItems.Count}");
    }

    /// <summary>
    /// Seeds a pre-#165 ledger's permanent EP/Repair Kit counts from the full applied
    /// stream prefix (#165). The cursor/hash gate has already validated the stream, so
    /// every item before <see cref="ApItemLedger.LastAppliedIndex"/> was applied to this
    /// save. The migration runs once; an offline load keeps the pending-derived lower
    /// bound and retries when a session is connected.
    /// </summary>
    private static void MigrateFillerReceived(ApItemStream stream, ApSlotData slotData)
    {
        var ledger = _ledger;
        if (ledger == null || ledger.FillerReceivedMigrated)
            return;

        var client = ApClient.Current;
        if (client == null || !client.ItemStreamReady)
            return;

        var count = Math.Clamp(ledger.LastAppliedIndex, 0, stream.Count);
        var counts = ApFillerPolicy.CountReceivedInPrefix(stream.Items, slotData, count);

        if (!ledger.SetFillerReceivedFromStream(counts.ExchangePoints, counts.RepairKits))
            return;

        _dirty = true;
        ApLog.Info(
            "Fillers",
            $"permanent filler counts migrated from the stream prefix " +
            $"ep={ledger.FillerReceived?.ExchangePoints ?? 0} " +
            $"heal={ledger.FillerReceived?.RepairKits ?? 0} cursor={count}");
    }

    private static void ResetForLoad(string token)
    {        _loaded = true;
        _loadToken = token;
        _loadAttempted = false;
        _ledger = null;
        _needsNewIdentity = false;
        _identityValidated = false;
        _identityGeneration = -1;
        _dirty = false;
        _refreshNeeded = false;
        _blocked = false;
        _adoptionRequired = false;
        _noticeShown = false;
        _lastError = string.Empty;
        _nextCommitAt = 0;
        _nextReadAt = 0;
        _readFailedAt = 0;
        _commitFailedAt = 0;
        _mirrorState = "unknown";
        _lastReplaySkipCursor = -1;
        _lastStreamCount = 0;
        _appliedThisSession = 0;
        _unmappedThisSession = 0;
        _state = ApItemApplierState.WaitingForLedger;
        _pendingAdoptionPlan = null;
        _pendingAdoptionSummary = null;
        _unmappedWarningShown = false;
        ApAdoptionService.Reset();
        ApUiEvents.SetReplay(false);
    }

    private static void ResetForUnload()
    {
        _loaded = false;
        _loadToken = string.Empty;
        _loadAttempted = false;
        _ledger = null;
        _needsNewIdentity = false;
        _identityValidated = false;
        _identityGeneration = -1;
        _dirty = false;
        _refreshNeeded = false;
        _blocked = false;
        _adoptionRequired = false;
        _noticeShown = false;
        _lastError = string.Empty;
        _readFailedAt = 0;
        _commitFailedAt = 0;
        _mirrorState = "unknown";
        _lastReplaySkipCursor = -1;
        _lastStreamCount = 0;
        _state = ApItemApplierState.Idle;
        _pendingAdoptionPlan = null;
        _pendingAdoptionSummary = null;
        _unmappedWarningShown = false;
        ApAdoptionService.Reset();
        ApUiEvents.SetReplay(false);
        ApUiEvents.SetFillerBuffer(string.Empty);
    }

    private static void TryLoadLedgerOnce()
    {
        var now = Environment.TickCount64;
        if (_loadAttempted && now < _nextReadAt)
            return;

        _loadAttempted = true;
        _nextReadAt = now + RetryMilliseconds;

        var payloads = ApJsBridge.RequestAll("items.ledger.read", null, ReadTimeoutMs);
        var read = ApLedgerReadResult.Parse(payloads);
        _mirrorState = read.Mirror;

        switch (read.Status)
        {
            case ApLedgerReadStatus.Corrupt:
                Block($"the saved item ledger is corrupted: {read.Error}", adoptionMismatch: true);
                return;

            case ApLedgerReadStatus.Retry:
                if (read.Mirror == "missing")
                {
                    Block(MirrorMissingReason);
                    return;
                }

                if (_readFailedAt == 0)
                    _readFailedAt = now;

                ApLog.RateLimited(
                    "items-ledger-read",
                    TimeSpan.FromSeconds(10),
                    "Items",
                    $"ledger read failed: {read.Error}");

                if (now - _readFailedAt >= ReadFailureTimeoutMs)
                {
                    Block($"the item ledger could not be read: {read.Error}");
                    return;
                }

                _state = ApItemApplierState.WaitingForLedger;
                return;

            case ApLedgerReadStatus.Found:
                _readFailedAt = 0;
                if (read.Mirror == "missing")
                {
                    Block(MirrorMissingReason);
                    return;
                }

                _ledger = read.Ledger;
                _state = ApItemApplierState.WaitingForClient;
                ApLog.Info("Items", $"ledger read {_ledger!.Describe()} mirror={_mirrorState}");
                return;

            case ApLedgerReadStatus.Missing:
                _readFailedAt = 0;
                if (read.Mirror == "missing")
                {
                    Block(MirrorMissingReason);
                    return;
                }

                ApplyStartPolicy();
                return;

            default:
                Block($"unknown ledger read status {read.Status}");
                return;
        }
    }

    private static void ApplyStartPolicy()
    {
        var action = ApLedgerStartPolicy.Decide(
            ledgerFound: false,
            isNewSave: GameGate.IsNewSave,
            lateInstall: ApJsBridge.LateInstall,
            namespaceState: MapNamespaceState(ApSaveIsolation.State));

        switch (action)
        {
            case ApLedgerStartAction.NewSave:
                _ledger = new ApItemLedger
                {
                    SchemaVersion = ApItemLedger.CurrentSchemaVersion,
                    LastAppliedIndex = 0,
                    AppliedHash = ApItemHash.EmptyHashText,
                    FillerReceived = new ApLedgerFillerReceived(),
                    FillerReceivedMigrated = true
                };
                _needsNewIdentity = true;
                _state = ApItemApplierState.WaitingForClient;
                ApLog.Info(
                    "Items",
                    "new save: no ledger yet; the full stream will be applied after login");
                return;

            case ApLedgerStartAction.Adoption:
                _adoptionRequired = true;
                _state = ApItemApplierState.AdoptionRequired;
                ApLog.Warn(
                    "Items",
                    "existing save without an item ledger; adoption (#90) is required, " +
                    "the stream is not replayed");
                ApAdoptionService.Begin("existing save without an item ledger");
                return;

            case ApLedgerStartAction.Block:
                Block(
                    $"the AP save namespace is {ApSaveIsolation.State}; " +
                    "the item ledger will not be created");
                return;

            case ApLedgerStartAction.Wait:
                _state = ApItemApplierState.WaitingForLedger;
                ApLog.RateLimited(
                    "items-ledger-start-wait",
                    TimeSpan.FromSeconds(10),
                    "Items",
                    $"waiting for the AP save namespace (state={ApSaveIsolation.State})");
                return;

            default:
                Block($"the ledger start policy returned an unexpected action {action}");
                return;
        }
    }

    private static ApLedgerNamespaceState MapNamespaceState(ApSaveState state)
        => state switch
        {
            ApSaveState.Ready => ApLedgerNamespaceState.Ready,
            ApSaveState.Foreign => ApLedgerNamespaceState.Foreign,
            ApSaveState.Blocked => ApLedgerNamespaceState.Blocked,
            ApSaveState.Pending => ApLedgerNamespaceState.Pending,
            _ => ApLedgerNamespaceState.Disabled
        };

    private static bool ValidateIdentity(ISessionInfo session)
    {
        var ledger = _ledger;
        if (ledger == null)
            return false;

        var slot = session.SlotDataModel;
        var current = new ApItemLedgerIdentity(
            session.Seed,
            session.Team,
            session.Slot,
            session.SlotName,
            slot?.StartingCharacter ?? 0);

        if (_needsNewIdentity)
        {
            if (!ledger.TryFillIdentity(current))
            {
                Block("the new save ledger identity could not be initialized");
                return false;
            }

            _needsNewIdentity = false;
            _identityValidated = true;
            _dirty = true;
            ApLog.Info("Items", $"ledger identity created {current}");
            return true;
        }

        if (!ledger.TryValidateIdentity(current, out var reason))
        {
            Block(reason, adoptionMismatch: true);
            return false;
        }

        _identityValidated = true;
        return true;
    }

    // ---------------------------------------------------------------- apply

    private static void ApplyToStream(ApItemStream? stream, ApSlotData slotData)
    {
        if (stream == null || _ledger == null)
            return;

        var ledger = _ledger;
        _lastStreamCount = stream.Count;

        // The client already marks the server's initial/Sync replay on every
        // ItemReceived event (ApClient._streamReplayOpen). Do not re-derive replay
        // from "cursor == 0": in a room whose stream was empty at login, the first
        // genuinely live item is also index 0 and would lose its toast (#75).
        var outcome = ApItemApplyEngine.Apply(
            ledger,
            stream,
            slotData,
            ApItemHandlers.Resolve,
            ResolveItemName,
            (index, item, key, handler) =>
            {
                ApLog.Info(
                    "Items",
                    $"applied index={index} item={item.ItemId} key={key.Key} " +
                    $"family={key.Family} handler={handler.Name}");

                if (key.Family == ApItemFamily.Trap)
                {
                    var name = ResolveItemName(item.ItemId) ?? key.Key;
                    ApEventBus.Publish(
                        ApEventType.TrapQueued,
                        "items",
                        $"Trap queued: {name}",
                        key: $"trap-queued:{index}",
                        json: JsonSerializer.Serialize(new
                        {
                            trap = name,
                            tier = key.TrapTier,
                            rooms = 0
                        }));
                }
            });

        _appliedThisSession += outcome.AppliedCount;
        _dirty |= outcome.Changed;
        _refreshNeeded |= outcome.Refresh;

        switch (outcome.Kind)
        {
            case ApItemApplyOutcomeKind.BlockedAhead:
                ApLog.Error("Items", $"BLOCK_AHEAD {outcome.Error}");
                Block(outcome.Error, adoptionMismatch: true);
                break;

            case ApItemApplyOutcomeKind.BlockedHash:
                ApLog.Error("Items", $"BLOCK_HASH {outcome.Error}");
                Block(outcome.Error, adoptionMismatch: true);
                break;

            case ApItemApplyOutcomeKind.StoppedReject:
                ApLog.Error("Items", $"BLOCK_REJECT {outcome.Error}");
                Block(outcome.Error);
                break;

            case ApItemApplyOutcomeKind.StoppedUnmapped:
                _lastError = outcome.Error;
                if (outcome.UnmappedRecorded)
                {
                    _unmappedThisSession++;
                    ApLog.Error("Items", outcome.Error);
                    if (!_unmappedWarningShown)
                    {
                        _unmappedWarningShown = true;
                        ApUiEvents.ShowUnmappedItems(_unmappedThisSession);
                    }
                }

                break;

            case ApItemApplyOutcomeKind.StoppedRetry:
                _lastError = outcome.Error;
                ApLog.RateLimited(
                    $"items-retry:{outcome.StopItemId?.ToString() ?? "unknown"}",
                    TimeSpan.FromSeconds(5),
                    "Items",
                    $"item {outcome.StopItemId?.ToString() ?? "unknown"} at index " +
                    $"{outcome.StopIndex?.ToString() ?? "?"} will retry: {outcome.Error}");
                break;

            case ApItemApplyOutcomeKind.UpToDate:
                if (outcome.Cursor > 0 && _lastReplaySkipCursor != outcome.Cursor)
                {
                    _lastReplaySkipCursor = outcome.Cursor;
                    ApLog.Info("Items", $"replay skipped cursor={outcome.Cursor}/{stream.Count}");
                }

                _lastError = string.Empty;
                break;

            case ApItemApplyOutcomeKind.Applied:
                _lastError = string.Empty;
                break;
        }

        UpdateFillerSummary();
    }

    // ---------------------------------------------------------------- commit

    private static void CommitIfDirty()
    {
        if (!_dirty || _ledger == null)
            return;

        var now = Environment.TickCount64;
        if (now < _nextCommitAt)
            return;

        var ledger = _ledger;
        var refresh = _refreshNeeded;
        if (!TryCommitToJs(ledger, refresh, out var detail, out var env))
        {
            _nextCommitAt = now + RetryMilliseconds;
            if (_commitFailedAt == 0)
                _commitFailedAt = now;

            ApLog.RateLimited(
                "items-ledger-commit",
                TimeSpan.FromSeconds(10),
                "Items",
                $"ledger commit deferred: {detail}");

            if (now - _commitFailedAt >= CommitFailureTimeoutMs)
                Block($"the item ledger could not be saved: {detail}");

            return;
        }

        _commitFailedAt = 0;
        _dirty = false;
        _refreshNeeded = false;
        _nextCommitAt = 0;
        UpdateSidecarMirror(ledger);
        UpdateFillerSummary();

        ApLog.Info(
            "Items",
            $"ledger saved cursor={ledger.LastAppliedIndex} hash={ledger.AppliedHash} " +
            $"mirror={_mirrorState} env={env} refresh={refresh} {ledger.Describe()}");

        if (_pendingAdoptionPlan != null)
        {
            var plan = _pendingAdoptionPlan;
            _pendingAdoptionPlan = null;
            ApAdoptionService.QueuePlan(plan);

            var client = ApClient.Current;
            if (client != null && client.Session.SlotDataModel != null)
                ApAdoptionService.DrainPendingLocations(client, client.Session.SlotDataModel);
        }

        if (_pendingAdoptionSummary != null)
        {
            var summary = _pendingAdoptionSummary;
            _pendingAdoptionSummary = null;
            ApAdoptionService.NotifyAdopted(summary);
        }
    }

    private static void UpdateFillerSummary()
    {
        var ledger = _ledger;
        if (ledger == null)
        {
            ApUiEvents.SetFillerBuffer(string.Empty);
            return;
        }

        ApUiEvents.SetFillerBuffer(
            ledger.FillerBalances.ExchangePoints,
            ledger.FillerBalances.RepairKits,
            ledger.FillerBalances.AbilityPoints,
            ledger.FillerBalances.Fragments);
    }

    private static void UpdateSidecarMirror(ApItemLedger ledger)
    {
        if (ApSaveIsolation.State != ApSaveState.Ready)
            return;

        ApSaveIsolation.RecordLedgerMirror(
            GameGate.SaveSlot,
            ledger.LastAppliedIndex,
            ledger.AppliedHash,
            ledger.Adopted);
    }

    // ---------------------------------------------------------------- JS bridge

    private static bool TryCommitToJs(
        ApItemLedger ledger,
        bool refresh,
        out string detail,
        out int env)
    {
        detail = string.Empty;
        env = -1;
        var args =
            "{\"ledger\":" + ledger.Serialize() +
            ",\"refresh\":" + (refresh ? "true" : "false") + "}";

        var accepted = ApJsBridge.TryRequestAny(
            "items.commit",
            args,
            payload => IsCommitSuccess(payload, out _),
            out var raw,
            out env,
            CommitTimeoutMs);

        if (!accepted)
        {
            detail = !string.IsNullOrEmpty(raw) && !IsCommitSuccess(raw, out var reason)
                ? reason
                : "the JS ledger writer did not answer";
            return false;
        }

        if (!IsCommitSuccess(raw, out detail))
            return false;

        return true;
    }

    private static bool IsCommitSuccess(string? raw, out string detail)
    {
        detail = string.Empty;
        if (string.IsNullOrEmpty(raw))
        {
            detail = "the JS ledger writer did not answer";
            return false;
        }

        try
        {
            using var document = JsonDocument.Parse(raw);
            var root = document.RootElement;
            if (!root.TryGetProperty("ok", out var ok)
                || ok.ValueKind != JsonValueKind.True)
            {
                detail = GetString(root, "reason")
                         ?? GetString(root, "error")
                         ?? "the JS ledger writer returned ok=false";
                return false;
            }

            var mirror = GetString(root, "mirror");
            if (!string.Equals(mirror, "ok", StringComparison.Ordinal))
            {
                detail =
                    "the JS ledger writer did not confirm the client-custom-data mirror " +
                    $"(mirror={mirror ?? "missing"})";
                return false;
            }

            return true;
        }
        catch (Exception exception)
        {
            detail = $"invalid ledger-commit JSON: {exception.GetType().Name}: {exception.Message}";
            return false;
        }
    }

    private static string? GetString(JsonElement element, string property)
        => element.TryGetProperty(property, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;

    // ---------------------------------------------------------------- errors/notices

    private static void Block(string reason, bool adoptionMismatch = false)
    {
        if (_blocked)
            return;

        _blocked = true;
        _adoptionRequired = false;
        _lastError = string.IsNullOrWhiteSpace(reason) ? "item ledger blocked" : reason;
        _state = ApItemApplierState.Blocked;
        ApLog.Error("Items", $"BLOCKED: {_lastError}");

        if (!_noticeShown)
        {
            _noticeShown = true;
            if (adoptionMismatch)
                ApUiEvents.ShowAdoptionMismatch(_lastError);
            else
                ApUiEvents.ShowFatalError(_lastError);
        }

        ApEventBus.Publish(
            ApEventType.Error,
            "items",
            _lastError,
            key: "item-ledger-block",
            json: JsonSerializer.Serialize(new { fatal = true, reason = _lastError }));
    }

    private static string? ResolveItemName(long itemId)
    {
        // #73 already records the display name for the drift banner. Reuse it instead
        // of resolving the library item table from this main-thread path.
        var known = ApDrift.GetUnmappedItems().FirstOrDefault(entry => entry.ItemId == itemId);
        if (known.ItemId == itemId)
            return known.Name;

        // slot_data.item_keys is name -> canonical key. It is the only player-facing
        // name source available without the library item table.
        var slot = ApClient.Current?.Session.SlotDataModel;
        if (slot != null && slot.TryGetItemKey(itemId, out var key))
        {
            foreach (var pair in slot.ItemKeys)
            {
                if (string.Equals(pair.Value, key, StringComparison.Ordinal))
                    return pair.Key;
            }
        }

        return null;
    }
}

/// <summary>Lifecycle state exposed to F1 and diagnostics.</summary>
public enum ApItemApplierState
{
    Idle,
    WaitingForLedger,
    WaitingForClient,
    WaitingForStream,
    WaitingForSave,
    Ready,
    AdoptionRequired,
    Blocked
}
