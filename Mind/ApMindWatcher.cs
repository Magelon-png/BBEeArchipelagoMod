using System;
using System.Collections.Generic;
using System.Linq;
using BbEeArchipelagoMod.Client;
using BbEeArchipelagoMod.Config;
using BbEeArchipelagoMod.Items;
using BbEeArchipelagoMod.Runtime;

namespace BbEeArchipelagoMod.Mind;

/// <summary>
/// 1 Hz watcher for the V1 mind contract (#77). It pushes the ledger-owned cap and
/// crystal set into <c>js/bbee_mind.js</c>, reads the save's raw level and owned
/// crystals, and sends the 49 mind-level + 39 crystal locations in order. The game
/// mutation lives in JS; this class is the scheduler and location sender.
/// </summary>
public sealed class ApMindWatcher : WatcherBase
{
    private string _lastPlanSignature = string.Empty;
    private readonly HashSet<string> _unknownKeys = new(StringComparer.Ordinal);
    private readonly HashSet<int> _skippedQuestGranted = new();
    private Dictionary<string, long>? _keyIds;
    private string _keyMapSignature = string.Empty;
    private int _sentLevels;
    private int _sentCrystals;
    private long _nextTablesRetryAt;

    public ApMindWatcher()
        : base("mind", 1.0)
    {
        Sentinel = this;
    }

    public static ApMindSnapshot? LastSnapshot { get; private set; }
    public static int SentLevels => Sentinel?.SentLevelsValue ?? 0;
    public static int SentCrystals => Sentinel?.SentCrystalsValue ?? 0;
    public static int SkippedQuestGranted => Sentinel?.SkippedQuestGrantedValue ?? 0;
    private static ApMindWatcher? Sentinel { get; set; }

    private int SentLevelsValue => _sentLevels;
    private int SentCrystalsValue => _sentCrystals;
    private int SkippedQuestGrantedValue => _skippedQuestGranted.Count;

    public override IEnumerable<string> HandledLocationKeys => ApMindCatalog.LocationKeys();

    public static string Describe()
    {
        var snapshot = LastSnapshot;
        var state = snapshot == null ? "state=unavailable" : snapshot.Describe();
        return $"{state} questGranted={ApMindCatalog.QuestGrantedCrystalIds.Count} " +
               $"skipped={SkippedQuestGranted} sent=levels:{SentLevels}/crystals:{SentCrystals}";
    }

    protected override void OnSaveLoadedCore(bool isNew)
    {
        _lastPlanSignature = string.Empty;
        _keyMapSignature = string.Empty;
        _keyIds = null;
        _unknownKeys.Clear();
        _skippedQuestGranted.Clear();
        _sentLevels = 0;
        _sentCrystals = 0;
        _nextTablesRetryAt = 0;
        LastSnapshot = null;
    }

    protected override void OnSaveUnloadedCore()
    {
        _lastPlanSignature = string.Empty;
        _keyMapSignature = string.Empty;
        _keyIds = null;
        _unknownKeys.Clear();
        _skippedQuestGranted.Clear();
        _sentLevels = 0;
        _sentCrystals = 0;
        _nextTablesRetryAt = 0;
        LastSnapshot = null;
    }

    protected override void OnPoll()
    {
        if (!ApJsBridge.IsReady)
            return;

        if (!ApMode.Enabled)
        {
            LastSnapshot = null;
            SyncPlan(enabled: false, 0, Array.Empty<int>());
            return;
        }

        if (!GameGate.IsSaveLoaded || !ApItemApplier.LedgerLoaded)
            return;

        var copies = ApItemApplier.MindUpgradeCopies;
        var crystals = ApItemApplier.MindCrystals;
        if (!SyncPlan(enabled: true, copies, crystals))
            return;

        var snapshot = ApMindBridge.State();
        if (snapshot == null)
            return;

        LastSnapshot = snapshot;
        UpdateQuestGrantedSkips(snapshot);
        if (!snapshot.Armed || !snapshot.Patched)
            return;

        // The game's Xlsx tables can still be empty when the save loads; the first arm
        // then pushes empty costs/pool data and leaves F2 and the story-task prefill
        // inert. Re-apply once the tables are visible.
        if (snapshot.PoolCrystals.Count == 0 || snapshot.ConfCrystals.Count == 0)
        {
            var now = Environment.TickCount64;
            if (now >= _nextTablesRetryAt)
            {
                _nextTablesRetryAt = now + 2000;
                ApLog.RateLimited(
                    "mind-tables",
                    TimeSpan.FromSeconds(30),
                    "Mind",
                    $"waiting for conscious tables (conf={snapshot.ConfRows} " +
                    $"pool={snapshot.PoolRows} level={snapshot.LevelRows} poolId={snapshot.PoolId})");
                ApMindBridge.Apply(copies, crystals);
            }
            return;
        }

        var client = ApClient.Current;
        if (client == null)
            return;

        var session = client.Session;
        if (!session.IsConnected || session.SlotDataModel == null)
            return;

        if (!GameGate.IsSafeForApState)
            return;

        // Locations follow the raw in-game mind level. The AP cap only decides
        // which level the game actually applies (attrs/slots/effects). Level 1 is the
        // save's start value and fires nothing, so the warning only applies from 2 up.
        var effective = ApMindPolicy.EffectiveLevel(snapshot.RawLevel, copies);
        if (effective == 0 && snapshot.RawLevel >= ApMindPolicy.FirstMilestoneLevel)
        {
            ApLog.RateLimited(
                "mind-zero-copies",
                TimeSpan.FromSeconds(60),
                "Mind",
                $"mind raw level is {snapshot.RawLevel}: raw-level locations " +
                $"{ApMindPolicy.FirstMilestoneLevel}..{snapshot.RawLevel} still fire, " +
                $"but effective=0 so attrs/slots/effects stay off " +
                $"(copies={copies}; each Progressive Mind Upgrade unlocks 5 effective levels)");
        }

        var sentLevels = SendLevels(client, session.SlotDataModel, snapshot.RawLevel);
        if (sentLevels > 0)
        {
            ApLog.Info(
                "Mind",
                $"sent {sentLevels} raw mind level location(s) up to raw={snapshot.RawLevel} " +
                $"(effective={effective}, copies={copies})");
        }

        var sentCrystals = SendCrystals(client, session.SlotDataModel, snapshot.OwnedCrystals);
        if (sentCrystals > 0)
            ApLog.Info("Mind", $"sent {sentCrystals} mind crystal location(s)");

        if (snapshot.PoolMismatch.Count > 0 || snapshot.OutsidePool.Count > 0)
        {
            ApLog.RateLimited(
                "mind-pool-mismatch",
                TimeSpan.FromSeconds(30),
                "Mind",
                $"crystal pool mismatch: pool={snapshot.PoolCrystals.Count} " +
                $"conf={snapshot.ConfCrystals.Count} outside={snapshot.OutsidePool.Count} " +
                $"mismatch={snapshot.PoolMismatch.Count}");
        }
    }

    private bool SyncPlan(bool enabled, int copies, IReadOnlyCollection<int> crystals)
    {
        var ordered = crystals.OrderBy(id => id).ToArray();
        var signature = enabled ? $"{copies}|{string.Join(",", ordered)}" : "disabled";
        if (string.Equals(signature, _lastPlanSignature, StringComparison.Ordinal))
            return enabled;

        if (!ApMindBridge.Arm(enabled, enabled ? copies : 0, enabled ? ordered : Array.Empty<int>()))
        {
            ApLog.RateLimited(
                "mind-arm",
                TimeSpan.FromSeconds(10),
                "Mind",
                "mind module is not ready to arm; retrying");
            return false;
        }

        _lastPlanSignature = signature;
        ApLog.Info(
            "Mind",
            enabled
                ? $"mind armed copies={copies} crystals={ordered.Length}"
                : "mind disarmed (Archipelago inactive)");
        return enabled;
    }

    /// <summary>
    /// The three NPC quest-granted crystals are free at login and have no location (#115).
    /// Their items still gate equipping, so they are owned but must not emit a check.
    /// </summary>
    private void UpdateQuestGrantedSkips(ApMindSnapshot snapshot)
    {
        _skippedQuestGranted.Clear();
        foreach (var crystal in snapshot.OwnedCrystals)
        {
            if (ApMindCatalog.IsQuestGrantedCrystal(crystal.Id))
                _skippedQuestGranted.Add(crystal.Id);
        }
    }

    private int SendLevels(IApClient client, ApSlotData slotData, int rawLevel)
    {
        var keys = new List<string>();
        for (var level = ApMindPolicy.FirstMilestoneLevel;
             level <= Math.Min(rawLevel, ApMindPolicy.LevelCap);
             level++)
        {
            var key = ApMindPolicy.LevelKey(level);
            if (!HasClaimed(key))
                keys.Add(key);
        }

        var sent = SendKeys(client, slotData, keys);
        _sentLevels += sent;
        return sent;
    }

    private int SendCrystals(IApClient client, ApSlotData slotData, IReadOnlyList<ApMindCrystal> owned)
    {
        var keys = new List<string>();
        foreach (var crystal in owned)
        {
            if (!ApMindCatalog.IsKnownCrystal(crystal.Id))
                continue;

            // Quest-granted crystals are free at login and have no location (#115).
            // They are skipped silently: their items still gate equipping.
            if (ApMindCatalog.IsQuestGrantedCrystal(crystal.Id))
                continue;

            var key = ApMindPolicy.CrystalKey(crystal.Id);
            if (!HasClaimed(key))
                keys.Add(key);
        }

        var sent = SendKeys(client, slotData, keys);
        _sentCrystals += sent;
        return sent;
    }

    private int SendKeys(IApClient client, ApSlotData slotData, IReadOnlyList<string> keys)
    {
        if (keys.Count == 0)
            return 0;

        var map = KeyIdMap(slotData);
        var ids = new List<long>();
        var acceptedKeys = new List<string>();
        foreach (var key in keys)
        {
            if (!map.TryGetValue(key, out var id))
            {
                if (_unknownKeys.Add(key))
                {
                    ApLog.Warn("Mind", $"location key '{key}' is not in slot_data.location_ids");
                }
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

        // The client dedupes already-checked and pending ids locally. Once connected
        // and validated, a false answer means "already known", not "retry forever".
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
