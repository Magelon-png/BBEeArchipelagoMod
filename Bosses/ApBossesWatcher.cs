using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using BbEeArchipelagoMod.Client;
using BbEeArchipelagoMod.Config;
using BbEeArchipelagoMod.Items;
using BbEeArchipelagoMod.Runtime;

namespace BbEeArchipelagoMod.Bosses;

/// <summary>
/// 1 Hz watcher for the V1 boss contract (#82). It pushes the frozen shared/zone boss
/// whitelists into <c>js/bbee_bosses.js</c>, sends the boss locations the JS observer
/// reports, and exposes the observer diagnostics. The game mutation (finished-room
/// detection and adoption) is JavaScript; this class is the scheduler and the only
/// location sender.
///
/// A boss event is handled on the main-thread event drain (same frame as the room-finish
/// edge); the 1 Hz <c>bosses.state</c> poll re-sends the module's completion list when the
/// JS outbox is stranded, which is also the restore/adoption path.
/// </summary>
public sealed class ApBossesWatcher : WatcherBase
{
    private const string LogCategory = "Bosses";

    private string _lastPlanSignature = string.Empty;
    private readonly HashSet<string> _unknownKeys = new(StringComparer.Ordinal);
    private readonly Dictionary<string, int> _lastSeq = new(StringComparer.Ordinal);
    private Dictionary<string, long>? _keyIds;
    private string _keyMapSignature = string.Empty;
    private int _sent;
    private int _siblings;
    private string _lastSibling = string.Empty;
    private int _combined;
    private string _lastCombined = string.Empty;
    private static ApBossesWatcher? Sentinel { get; set; }

    public ApBossesWatcher()
        : base("bosses", 1.0)
    {
        Sentinel = this;
    }

    public static ApBossesSnapshot? LastSnapshot { get; private set; }

    public static int Sent => Sentinel?._sent ?? 0;

    public static int SiblingsSent => Sentinel?._siblings ?? 0;

    public static string LastSibling => Sentinel?._lastSibling ?? string.Empty;

    public static int CombinedSent => Sentinel?._combined ?? 0;

    public static string LastCombined => Sentinel?._lastCombined ?? string.Empty;

    public override IEnumerable<string> HandledLocationKeys => ApBossCatalog.LocationKeys();

    public static string Describe()
    {
        var snapshot = LastSnapshot;
        var state = snapshot == null ? "state=unavailable" : snapshot.Describe();
        var lastSibling = LastSibling;
        var lastCombined = LastCombined;
        return $"{state} {ApBossRoutePolicy.Describe(ApItemApplier.BossRoute)} " +
               $"sent={Sent} siblings={SiblingsSent} " +
               $"lastSibling={(lastSibling.Length == 0 ? "none" : lastSibling)} " +
               $"combined={CombinedSent} " +
               $"lastCombined={(lastCombined.Length == 0 ? "none" : lastCombined)}";
    }

    protected override void OnSaveLoadedCore(bool isNew)
    {
        _lastPlanSignature = string.Empty;
        _keyMapSignature = string.Empty;
        _keyIds = null;
        _unknownKeys.Clear();
        _lastSeq.Clear();
        _sent = 0;
        _siblings = 0;
        _lastSibling = string.Empty;
        _combined = 0;
        _lastCombined = string.Empty;
        LastSnapshot = null;
    }

    protected override void OnSaveUnloadedCore()
    {
        _lastPlanSignature = string.Empty;
        _keyMapSignature = string.Empty;
        _keyIds = null;
        _unknownKeys.Clear();
        _lastSeq.Clear();
        _sent = 0;
        _siblings = 0;
        _lastSibling = string.Empty;
        _combined = 0;
        _lastCombined = string.Empty;
        LastSnapshot = null;
    }

    /// <summary>
    /// Main-thread delivery of a <c>Boss</c> event from the JS observer. The event is
    /// re-validated against the frozen catalog; the JS whitelist is only an optimisation.
    /// </summary>
    public static void HandleEvent(ApEvent apEvent)
    {
        if (apEvent == null
            || (apEvent.Type != ApEventType.Boss && apEvent.Type != ApEventType.BossRoute)
            || string.IsNullOrEmpty(apEvent.Json))
        {
            return;
        }

        var watcher = Sentinel;
        if (watcher == null)
            return;

        if (apEvent.Type == ApEventType.BossRoute)
        {
            // Fallback for an environment where the synchronous bridge type is not visible.
            // The range checks live in ApBossRouteUpdate, not in the event payload.
            if (!ApItemApplier.ApplyBossRoute(apEvent.Json, out var routeError))
            {
                ApLog.RateLimited(
                    "bosses-route-event",
                    TimeSpan.FromSeconds(10),
                    LogCategory,
                    $"the boss route event was not committed: {routeError}");
            }

            return;
        }

        try
        {
            using var document = JsonDocument.Parse(apEvent.Json);
            watcher.HandleBossEvent(document.RootElement);
        }
        catch (JsonException exception)
        {
            ApLog.RateLimited(
                "bosses-event-json",
                TimeSpan.FromSeconds(10),
                LogCategory,
                $"ignoring a malformed Boss event: {exception.Message}");
        }
    }

    private void HandleBossEvent(JsonElement root)
    {
        var completion = new ApBossCompletion
        {
            ActorId = GetInt(root, "actorId"),
            DungeonId = GetInt(root, "dungeonId"),
            PhaseIndex = GetInt(root, "phaseIndex"),
            MaxPhase = GetInt(root, "maxPhase"),
            RoomType = GetInt(root, "roomType"),
            BossId = GetInt(root, "bossId"),
            Family = GetInt(root, "family"),
            ModeId = GetInt(root, "modeId"),
            Seq = GetInt(root, "seq"),
            Repeat = GetBool(root, "repeat"),
            RunId = GetString(root, "runId"),
            BattleClass = GetString(root, "battleClass"),
            StageIdx = GetString(root, "stageIdx"),
            Key = GetString(root, "key"),
            Finished = GetBool(root, "finished"),
            Source = GetString(root, "source")
        };

        SendBoss(completion, completion.Source);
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

        var snapshot = ApBossesBridge.State();
        if (snapshot == null)
            return;

        LastSnapshot = snapshot;
        if (!snapshot.Armed || !snapshot.Patched)
            return;

        // The JS observer pushes each defeat as an event. Re-send anything the event path
        // did not deliver (stranded outbox, late install, a restore whose boss room is
        // already finished) from the module's own completion list.
        foreach (var completion in snapshot.Completed)
        {
            var source = string.IsNullOrEmpty(completion.Source)
                ? "poll"
                : completion.Source + ":poll";
            SendBoss(completion, source);
        }
    }

    private bool SyncPlan(bool enabled)
    {
        var route = enabled ? ApItemApplier.BossRoute : null;
        var scope = $"{ApMode.Seed}|{GameGate.SaveSlot}|{GameGate.SaveGeneration}";
        var signature = ApBossPolicy.PlanSignature(enabled, route);
        if (string.Equals(signature, _lastPlanSignature, StringComparison.Ordinal))
            return enabled;

        var armed = enabled
            ? ApBossesBridge.Arm(
                true,
                ApBossCatalog.SharedBossIds,
                ApBossCatalog.ZoneBossEntries,
                ApBossCatalog.CombinedBossEntries,
                route,
                scope)
            : ApBossesBridge.Arm(
                false,
                Array.Empty<int>(),
                Array.Empty<ApZoneBossEntry>(),
                Array.Empty<ApCombinedBossEntry>());

        if (!armed)
        {
            ApLog.RateLimited(
                "bosses-arm",
                TimeSpan.FromSeconds(10),
                LogCategory,
                "bosses module is not ready to arm; retrying");
            return false;
        }

        _lastPlanSignature = signature;
        ApLog.Info(
            LogCategory,
            enabled
                ? $"bosses armed shared=[{string.Join(",", ApBossCatalog.SharedBossIds)}] " +
                  $"zoneBosses={ApBossCatalog.ZoneBossIds.Count} " +
                  $"combined={ApBossCatalog.CombinedBossEntries.Count} " +
                  (route == null ? "route=none" : $"route={route.RunId}/{route.Entries.Count}")
                : "bosses disarmed (Archipelago inactive)");
        return enabled;
    }

    private void SendBoss(ApBossCompletion? completion, string source)
    {
        if (completion == null || !completion.Finished)
            return;

        var resolution = ApBossPolicy.Resolve(
            completion.ActorId,
            completion.PhaseIndex,
            completion.RoomType,
            completion.BossId);

        if (!resolution.IsBoss)
            return;

        var client = ApClient.Current;
        if (client == null)
            return;

        var session = client.Session;
        if (!session.IsConnected || session.SlotDataModel == null)
            return;

        if (!GameGate.IsSafeForApState)
            return;

        // The 1 Hz poll re-sends the module's completion list. A sequence number marks a
        // genuine new kill, so the replay never re-evaluates the #146 sibling rule.
        if (!IsNewCompletion(completion))
            return;

        // #154: the Gearhulk replaces the zone-3 bosses. It has no own location; it credits
        // both zone-3 keys and never reaches the own-check/#146 path.
        if (resolution.Family == ApBossFamily.CombinedZoneBoss)
        {
            // Only a v3 module emits the combined boss with a sequence number. Requiring it
            // keeps a 1 Hz replay of one kill from sending the set twice.
            if (completion.Seq <= 0)
                return;

            SendCombinedChecks(completion, resolution, source, client, session);
            return;
        }

        if (!TryGetLocationId(session.SlotDataModel, resolution.Key, out var ownLocationId))
            return;

        var ownCollected = HasClaimed(resolution.Key)
                           || client.IsLocationChecked(ownLocationId)
                           || client.IsLocationPending(ownLocationId);

        if (!ownCollected)
        {
            SendOwnCheck(completion, resolution, source, client, ownLocationId);
            return;
        }

        // #146: a repeat of an already-collected zone boss in Advanced/Extreme credits the
        // sibling. The module must be v2 (a sequence number) so a poll replay of the kill
        // that granted the own check can never be mistaken for a repeat.
        if (completion.Seq <= 0)
            return;

        SendSiblingCheck(completion, resolution, source, client, session);
    }

    private void SendOwnCheck(
        ApBossCompletion completion,
        ApBossResolution resolution,
        string source,
        IApClient client,
        long locationId)
    {
        var queued = client.CheckLocation(locationId);
        if (queued)
        {
            TryClaim(resolution.Key);
            _sent++;
            ApLog.Info(
                LogCategory,
                $"boss check queued actor={completion.ActorId} dungeon={completion.DungeonId} " +
                $"phase={completion.PhaseIndex} maxPhase={completion.MaxPhase} " +
                $"stageIdx={completion.StageIdx} bossId={completion.BossId} " +
                $"family={ApBossCatalog.FamilyOf(completion.BossId)} " +
                $"roomType={completion.RoomType} mode={completion.ModeId} finished=True " +
                $"familyKind={resolution.Family} location={locationId} " +
                $"source={(string.IsNullOrEmpty(source) ? "edge" : source)} key={resolution.Key}");
            return;
        }

        // The client dedupes already-checked and pending ids locally. Once connected,
        // a false answer means "already known", not "retry forever".
        if (client.Session.IsConnected)
            TryClaim(resolution.Key);
    }

    private void SendSiblingCheck(
        ApBossCompletion completion,
        ApBossResolution resolution,
        string source,
        IApClient client,
        ISessionInfo session)
    {
        if (!ApBossCatalog.TrySiblingOf(completion.BossId, out var siblingBossId))
            return;

        var siblingKey = ApBossCatalog.ZoneBossLocationKey(completion.ActorId, siblingBossId);
        if (HasClaimed(siblingKey))
            return;

        var siblingInSeed = TryGetLocationId(
            session.SlotDataModel!,
            siblingKey,
            out var siblingLocationId);

        var siblingCollectedOrPending = siblingInSeed
                                        && (client.IsLocationChecked(siblingLocationId)
                                            || client.IsLocationPending(siblingLocationId));

        var credit = ApBossPolicy.ResolveSiblingCredit(
            resolution,
            completion.ModeId,
            completion.BattleClass,
            ownCollected: true,
            siblingInSeed: siblingInSeed,
            siblingCollectedOrPending: siblingCollectedOrPending);

        if (!credit.Credit)
            return;

        var queued = client.CheckLocation(siblingLocationId);
        if (!queued)
        {
            if (session.IsConnected)
                TryClaim(siblingKey);
            return;
        }

        TryClaim(siblingKey);
        _siblings++;
        _lastSibling = $"actor:{credit.ActorId}/zone:{credit.Zone}/" +
                       $"from:{credit.FromBossId}/to:{credit.ToBossId}/" +
                       $"source:{credit.Source}";
        ApLog.Info(
            LogCategory,
            $"boss sibling check queued actor={credit.ActorId} dungeon={completion.DungeonId} " +
            $"phase={completion.PhaseIndex} zone={credit.Zone} mode={completion.ModeId} " +
            $"from={credit.FromBossId} to={credit.ToBossId} location={siblingLocationId} " +
            $"source={credit.Source} key={credit.Key} " +
            $"trigger={(string.IsNullOrEmpty(source) ? "edge" : source)}");
    }

    /// <summary>
    /// #154: credit every zone-3 boss the Gearhulk replaced for the current character. The
    /// policy filters to the seed and the AP checked/pending/claimed state, so a re-arm, a
    /// reconnect or a restored run never sends a key twice.
    /// </summary>
    private void SendCombinedChecks(
        ApBossCompletion completion,
        ApBossResolution resolution,
        string source,
        IApClient client,
        ISessionInfo session)
    {
        var credit = ApBossPolicy.ResolveCombinedCredit(
            resolution,
            completion.BattleClass,
            bossId => IsCreditBossMissing(session, client, resolution.ActorId, bossId));

        if (!credit.Credit)
            return;

        var sentBossIds = new List<int>(credit.BossIds.Count);
        var sentKeys = new List<string>(credit.Keys.Count);
        var sentLocations = new List<long>(credit.Keys.Count);

        for (var index = 0; index < credit.Keys.Count; index++)
        {
            var key = credit.Keys[index];
            if (HasClaimed(key))
                continue;

            if (!TryGetLocationId(session.SlotDataModel!, key, out var locationId))
                continue;

            var queued = client.CheckLocation(locationId);
            if (!queued)
            {
                if (session.IsConnected)
                    TryClaim(key);
                continue;
            }

            TryClaim(key);
            sentBossIds.Add(credit.BossIds[index]);
            sentKeys.Add(key);
            sentLocations.Add(locationId);
        }

        if (sentKeys.Count == 0)
            return;

        _combined++;
        _lastCombined =
            $"actor:{credit.ActorId}/zone:{credit.Zone}/boss:{credit.BossId}/" +
            $"to:{string.Join(",", sentBossIds)}/source:{credit.Source}";

        ApLog.Info(
            LogCategory,
            $"boss combined check queued actor={credit.ActorId} dungeon={completion.DungeonId} " +
            $"phase={completion.PhaseIndex} zone={credit.Zone} bossId={credit.BossId} " +
            $"to={string.Join(",", sentBossIds)} " +
            $"location={string.Join(",", sentLocations)} " +
            $"keys={string.Join(",", sentKeys)} source={credit.Source} " +
            $"trigger={(string.IsNullOrEmpty(source) ? "edge" : source)}");
    }

    private bool IsCreditBossMissing(
        ISessionInfo session,
        IApClient client,
        int actorId,
        int bossId)
    {
        var key = ApBossCatalog.ZoneBossLocationKey(actorId, bossId);
        if (HasClaimed(key))
            return false;

        if (!TryGetLocationId(session.SlotDataModel!, key, out var locationId))
            return false;

        return !client.IsLocationChecked(locationId)
               && !client.IsLocationPending(locationId);
    }

    /// <summary>
    /// True for a new kill sequence. A pre-v2 module has no sequence number and keeps the
    /// historical claim-set-only dedupe (and never credits a sibling).
    /// </summary>
    private bool IsNewCompletion(ApBossCompletion completion)
    {
        if (completion.Seq <= 0)
            return true;

        if (_lastSeq.TryGetValue(completion.Key, out var last) && completion.Seq <= last)
            return false;

        _lastSeq[completion.Key] = completion.Seq;
        return true;
    }

    private bool TryGetLocationId(ApSlotData slotData, string key, out long locationId)
    {
        var map = KeyIdMap(slotData);
        if (map.TryGetValue(key, out locationId))
            return true;

        if (_unknownKeys.Add(key))
            ApLog.Warn(LogCategory, $"location key '{key}' is not in slot_data.location_ids");

        locationId = 0;
        return false;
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
