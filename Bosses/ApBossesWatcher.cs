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
    private Dictionary<string, long>? _keyIds;
    private string _keyMapSignature = string.Empty;
    private int _sent;
    private static ApBossesWatcher? Sentinel { get; set; }

    public ApBossesWatcher()
        : base("bosses", 1.0)
    {
        Sentinel = this;
    }

    public static ApBossesSnapshot? LastSnapshot { get; private set; }

    public static int Sent => Sentinel?._sent ?? 0;

    public override IEnumerable<string> HandledLocationKeys => ApBossCatalog.LocationKeys();

    public static string Describe()
    {
        var snapshot = LastSnapshot;
        var state = snapshot == null ? "state=unavailable" : snapshot.Describe();
        return $"{state} sent={Sent}";
    }

    protected override void OnSaveLoadedCore(bool isNew)
    {
        _lastPlanSignature = string.Empty;
        _keyMapSignature = string.Empty;
        _keyIds = null;
        _unknownKeys.Clear();
        _sent = 0;
        LastSnapshot = null;
    }

    protected override void OnSaveUnloadedCore()
    {
        _lastPlanSignature = string.Empty;
        _keyMapSignature = string.Empty;
        _keyIds = null;
        _unknownKeys.Clear();
        _sent = 0;
        LastSnapshot = null;
    }

    /// <summary>
    /// Main-thread delivery of a <c>Boss</c> event from the JS observer. The event is
    /// re-validated against the frozen catalog; the JS whitelist is only an optimisation.
    /// </summary>
    public static void HandleEvent(ApEvent apEvent)
    {
        if (apEvent == null || apEvent.Type != ApEventType.Boss)
            return;

        var watcher = Sentinel;
        if (watcher == null || string.IsNullOrEmpty(apEvent.Json))
            return;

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
        var signature = ApBossPolicy.PlanSignature(enabled);
        if (string.Equals(signature, _lastPlanSignature, StringComparison.Ordinal))
            return enabled;

        var armed = enabled
            ? ApBossesBridge.Arm(true, ApBossCatalog.SharedBossIds, ApBossCatalog.ZoneBossEntries)
            : ApBossesBridge.Arm(false, Array.Empty<int>(), Array.Empty<ApZoneBossEntry>());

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
                  $"zoneBosses={ApBossCatalog.ZoneBossIds.Count}"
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

        if (!resolution.IsBoss || HasClaimed(resolution.Key))
            return;

        var client = ApClient.Current;
        if (client == null)
            return;

        var session = client.Session;
        if (!session.IsConnected || session.SlotDataModel == null)
            return;

        if (!GameGate.IsSafeForApState)
            return;

        if (!TryGetLocationId(session.SlotDataModel, resolution.Key, out var locationId))
            return;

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
        if (session.IsConnected)
            TryClaim(resolution.Key);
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
