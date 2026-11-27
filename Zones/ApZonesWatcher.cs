using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using BbEeArchipelagoMod.Client;
using BbEeArchipelagoMod.Config;
using BbEeArchipelagoMod.Items;
using BbEeArchipelagoMod.Runtime;

namespace BbEeArchipelagoMod.Zones;

/// <summary>
/// 1 Hz watcher for the V1 zone contract (#81 observer + #78 gate). It pushes the
/// ledger-owned shared zone set into <c>js/bbee_zones.js</c>, sends the zone locations the
/// JS observer emits, and exposes the gate diagnostics. The game mutation (completion
/// edge detection, adoption and the forced loss) is JavaScript; this class is the
/// scheduler and the only location sender.
///
/// The same <c>Zone</c> event family carries both a completion and a forced loss. The
/// completion event is handled on the main-thread event drain (same frame as the edge);
/// the 1 Hz <c>zones.state</c> poll is the fallback when the JS outbox is stranded.
/// </summary>
public sealed class ApZonesWatcher : WatcherBase
{
    private string _lastPlanSignature = string.Empty;
    private readonly HashSet<string> _unknownKeys = new(StringComparer.Ordinal);
    private Dictionary<string, long>? _keyIds;
    private string _keyMapSignature = string.Empty;
    private int _sent;
    private static ApZonesWatcher? Sentinel { get; set; }

    public ApZonesWatcher()
        : base("zones", 1.0)
    {
        Sentinel = this;
    }

    public static ApZonesSnapshot? LastSnapshot { get; private set; }

    public static int Sent => Sentinel?._sent ?? 0;

    public override IEnumerable<string> HandledLocationKeys => ApZoneCatalog.LocationKeys();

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
    /// Main-thread delivery of a <c>Zone</c> event. A completion is sent immediately so
    /// the finished zone's check is queued before the forced loss; a forced-loss event
    /// carries no location (it is UI/diagnostics only).
    /// </summary>
    public static void HandleEvent(ApEvent apEvent)
    {
        if (apEvent == null || apEvent.Type != ApEventType.Zone)
            return;

        var watcher = Sentinel;
        if (watcher == null || string.IsNullOrEmpty(apEvent.Json))
            return;

        try
        {
            using var document = JsonDocument.Parse(apEvent.Json);
            watcher.HandleZoneEvent(document.RootElement);
        }
        catch (JsonException exception)
        {
            ApLog.RateLimited(
                "zones-event-json",
                TimeSpan.FromSeconds(10),
                "Zones",
                $"ignoring a malformed Zone event: {exception.Message}");
        }
    }

    private void HandleZoneEvent(JsonElement root)
    {
        var outcome = GetString(root, "outcome");
        if (string.Equals(outcome, "forced-loss", StringComparison.Ordinal))
            return;

        SendZone(
            GetInt(root, "actorId"),
            GetInt(root, "phaseIndex"),
            GetString(root, "source"));
    }

    protected override void OnPoll()
    {
        if (!ApJsBridge.IsReady)
            return;

        if (!ApMode.Enabled)
        {
            LastSnapshot = null;
            SyncPlan(enabled: false, Array.Empty<int>());
            return;
        }

        if (!GameGate.IsSaveLoaded || !ApItemApplier.LedgerLoaded)
            return;

        var zones = ApZonePolicy.Normalize(ApItemApplier.ZoneAccess);
        if (!SyncPlan(enabled: true, zones))
            return;

        var snapshot = ApZonesBridge.State();
        if (snapshot == null)
            return;

        LastSnapshot = snapshot;
        if (!snapshot.Armed || !snapshot.Patched)
            return;

        // The JS observer pushes each completion as an event. Re-send anything the event
        // path did not deliver (stranded outbox, late install, a check that raced the
        // connection) from the module's own completion list.
        foreach (var completion in snapshot.Completed)
            SendZone(completion.ActorId, completion.PhaseIndex, completion.Source + ":poll");
    }

    private bool SyncPlan(bool enabled, IReadOnlyCollection<int> zones)
    {
        var signature = ApZonePolicy.PlanSignature(enabled, zones);
        if (string.Equals(signature, _lastPlanSignature, StringComparison.Ordinal))
            return enabled;

        if (!ApZonesBridge.Arm(enabled, enabled ? zones : Array.Empty<int>()))
        {
            ApLog.RateLimited(
                "zones-arm",
                TimeSpan.FromSeconds(10),
                "Zones",
                "zones module is not ready to arm; retrying");
            return false;
        }

        _lastPlanSignature = signature;
        ApLog.Info(
            "Zones",
            enabled
                ? $"zones armed unlocked=[{string.Join(",", zones)}]"
                : "zones disarmed (Archipelago inactive)");
        return enabled;
    }

    private void SendZone(int actorId, int phaseIndex, string source)
    {
        if (actorId <= 0 || !ApZoneCatalog.IsValidZone(phaseIndex))
            return;

        var key = ApZoneCatalog.LocationKey(actorId, phaseIndex);
        if (HasClaimed(key))
            return;

        var client = ApClient.Current;
        if (client == null)
            return;

        var session = client.Session;
        if (!session.IsConnected || session.SlotDataModel == null)
            return;

        if (!GameGate.IsSafeForApState)
            return;

        if (!TryGetLocationId(session.SlotDataModel, key, out var locationId))
            return;

        var queued = client.CheckLocation(locationId);
        if (queued)
        {
            TryClaim(key);
            _sent++;
            var snapshot = LastSnapshot;
            ApLog.Info(
                "Zones",
                $"zone check queued actor={actorId} phase={phaseIndex} " +
                $"location={locationId} source={(source.Length == 0 ? "edge" : source)} " +
                $"dungeon={snapshot?.DungeonId ?? 0} theme={snapshot?.Theme ?? 0} " +
                $"maxPhase={snapshot?.MaxPhase ?? 0}");
            return;
        }

        // The client dedupes already-checked and pending ids locally. Once connected,
        // a false answer means "already known", not "retry forever".
        if (session.IsConnected)
            TryClaim(key);
    }

    private bool TryGetLocationId(ApSlotData slotData, string key, out long locationId)
    {
        var map = KeyIdMap(slotData);
        if (map.TryGetValue(key, out locationId))
            return true;

        if (_unknownKeys.Add(key))
        {
            ApLog.Warn("Zones", $"location key '{key}' is not in slot_data.location_ids");
        }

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
}
