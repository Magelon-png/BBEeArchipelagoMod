using System;
using System.Collections.Generic;
using BbEeArchipelagoMod.Client;
using BbEeArchipelagoMod.Config;
using BbEeArchipelagoMod.Items;
using BbEeArchipelagoMod.Runtime;

namespace BbEeArchipelagoMod.Tactics;

/// <summary>
/// 1 Hz watcher for the V1 tactics-collected contract (#84). It pushes the frozen threshold
/// list into <c>js/bbee_tactics.js</c>, reads the save-global valid/collected count, and
/// sends every fixed threshold the count crosses. The game read lives in JavaScript; this
/// class is the scheduler and location sender.
///
/// The collection is pure game-save progression and does not depend on the item ledger
/// for its value, but since #90 the watcher waits for the save ledger to be loaded before
/// sending: a pending or declined adoption must not apply any AP item or check state. A
/// new save creates its ledger on the first applier tick, and an adopted save loads it
/// during the adoption batch.
///
/// Dedupe is the per-save claim set plus the AP client's checked/pending sets, so a reload,
/// a reconnect or the 1 Hz poll cannot duplicate a check. While disconnected nothing is
/// claimed, so the next connected poll sends the prefix once.
/// </summary>
public sealed class ApTacticsWatcher : WatcherBase
{
    private const string LogCategory = "Tactics";

    private string _lastPlanSignature = string.Empty;
    private readonly HashSet<string> _unknownKeys = new(StringComparer.Ordinal);
    private Dictionary<string, long>? _keyIds;
    private string _keyMapSignature = string.Empty;
    private int _sent;
    private int _lastCollected = -1;
    private int _lastValidTotal = -1;
    private static ApTacticsWatcher? Sentinel { get; set; }

    public ApTacticsWatcher()
        : base("tactics", 1.0)
    {
        Sentinel = this;
    }

    public static ApTacticsSnapshot? LastSnapshot { get; private set; }

    public static int Sent => Sentinel?._sent ?? 0;

    public override IEnumerable<string> HandledLocationKeys => ApTacticsCatalog.LocationKeys();

    public static string Describe()
    {
        var snapshot = LastSnapshot;
        var state = snapshot == null ? "state=unavailable" : snapshot.Describe();
        return $"{state} sent={Sent}";
    }

    protected override void OnSaveLoadedCore(bool isNew)
    {
        ResetState();
    }

    protected override void OnSaveUnloadedCore()
    {
        ResetState();
    }

    private void ResetState()
    {
        _lastPlanSignature = string.Empty;
        _keyMapSignature = string.Empty;
        _keyIds = null;
        _unknownKeys.Clear();
        _sent = 0;
        _lastCollected = -1;
        _lastValidTotal = -1;
        LastSnapshot = null;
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

        // Since #90 a missing/declined adoption ledger must not send tactic checks.
        // The adopted or existing ledger is loaded before any check is queued (a new
        // save creates its ledger on the first applier tick).
        if (!GameGate.IsSaveLoaded || !ApItemApplier.LedgerLoaded)
            return;

        if (!SyncPlan(enabled: true))
            return;

        var snapshot = ApTacticsBridge.State();
        if (snapshot == null)
            return;

        LastSnapshot = snapshot;
        if (!snapshot.Armed)
            return;

        // The wrappers are only an immediacy optimisation; the 1 Hz read below is the
        // fallback and must still adopt a save when a wrapper is unavailable.
        if (!snapshot.Patched)
        {
            ApLog.RateLimited(
                "tactics-unpatched",
                TimeSpan.FromSeconds(30),
                LogCategory,
                "tactics wrappers are not installed; using the 1 Hz poll read");
        }

        // The Xlsx tables can still be empty when the save loads. The valid set is
        // computed live from BlessConf.All, never from the offline dump's 298.
        if (snapshot.ValidTotal <= 0)
        {
            ApLog.RateLimited(
                "tactics-tables",
                TimeSpan.FromSeconds(30),
                LogCategory,
                "waiting for the live BlessConf valid set (0 rows)");
            return;
        }

        if (snapshot.Collected != _lastCollected || snapshot.ValidTotal != _lastValidTotal)
        {
            _lastCollected = snapshot.Collected;
            _lastValidTotal = snapshot.ValidTotal;
            var crossed = ApTacticsPolicy.ThresholdsCrossed(snapshot.Collected);
            ApLog.Info(
                LogCategory,
                $"tactics count collected={snapshot.Collected} valid={snapshot.ValidTotal} " +
                $"crossed=[{string.Join(",", crossed)}] source={snapshot.RefreshSource}");
        }

        var client = ApClient.Current;
        if (client == null)
            return;

        var session = client.Session;
        if (!session.IsConnected || session.SlotDataModel == null)
            return;

        if (!GameGate.IsSafeForApState)
            return;

        var keys = new List<string>();
        foreach (var threshold in ApTacticsPolicy.ThresholdsCrossed(snapshot.Collected))
        {
            var key = ApTacticsCatalog.LocationKey(threshold);
            if (!HasClaimed(key))
                keys.Add(key);
        }

        if (keys.Count == 0)
            return;

        var sent = SendKeys(client, session.SlotDataModel, keys);
        if (sent > 0)
        {
            _sent += sent;
            ApLog.Info(
                LogCategory,
                $"sent {sent} tactics threshold location(s) up to count={snapshot.Collected} " +
                $"(valid={snapshot.ValidTotal}, source={snapshot.RefreshSource})");
        }
    }

    private bool SyncPlan(bool enabled)
    {
        var signature = ApTacticsPolicy.PlanSignature(enabled);
        if (string.Equals(signature, _lastPlanSignature, StringComparison.Ordinal))
            return enabled;

        var armed = enabled
            ? ApTacticsBridge.Arm(true, ApTacticsCatalog.Thresholds)
            : ApTacticsBridge.Arm(false, Array.Empty<int>());

        if (!armed)
        {
            ApLog.RateLimited(
                "tactics-arm",
                TimeSpan.FromSeconds(10),
                LogCategory,
                "tactics module is not ready to arm; retrying");
            return false;
        }

        _lastPlanSignature = signature;
        ApLog.Info(
            LogCategory,
            enabled
                ? $"tactics armed thresholds=[{string.Join(",", ApTacticsCatalog.Thresholds)}]"
                : "tactics disarmed (Archipelago inactive)");
        return enabled;
    }

    private int SendKeys(
        IApClient client,
        ApSlotData slotData,
        IReadOnlyList<string> keys)
    {
        var map = KeyIdMap(slotData);
        var ids = new List<long>(keys.Count);
        var acceptedKeys = new List<string>(keys.Count);
        foreach (var key in keys)
        {
            if (!map.TryGetValue(key, out var id))
            {
                if (_unknownKeys.Add(key))
                    ApLog.Warn(LogCategory, $"location key '{key}' is not in slot_data.location_ids");
                continue;
            }

            ids.Add(id);
            acceptedKeys.Add(key);
        }

        if (ids.Count == 0)
            return 0;

        var queued = client.CheckLocations(ids);
        if (queued)
        {
            foreach (var key in acceptedKeys)
                TryClaim(key);
            return acceptedKeys.Count;
        }

        // The client dedupes already-checked and pending ids locally. Once connected and
        // validated, a false answer means "already known", not "retry forever".
        if (client.Session.IsConnected)
        {
            foreach (var key in acceptedKeys)
                TryClaim(key);
        }

        return 0;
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
}
