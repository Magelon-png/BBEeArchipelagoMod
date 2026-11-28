using System;
using System.Text.Json;
using BbEeArchipelagoMod.Client;
using BbEeArchipelagoMod.Config;
using BbEeArchipelagoMod.Runtime;

namespace BbEeArchipelagoMod.DeathLink;

/// <summary>
/// 1 Hz watcher for V1 DeathLink (#85). It pushes the session gate into
/// <c>js/bbee_deathlink.js</c>, sends exactly one link per natural run-ending death, and
/// forwards each received link to the JS apply path exactly once.
///
/// The send hook is <c>BattleBreed.NotifyPlayerDie</c> only: <c>Quit(LoseQuit)</c> is also
/// the API-error and forced-loss path and must never send (discovery 12 §1.3). The receive
/// path never calls <c>SendDeathLink</c>, so a link can never be forwarded.
///
/// No link is queued across a disconnect. A local death is captured only while the module
/// is armed for the current AP generation; a disconnect/generation change re-arms and
/// clears the JS outbox, and a send that cannot happen is acknowledged and dropped.
/// </summary>
public sealed class ApDeathLinkWatcher : WatcherBase
{
    private const string LogCategory = "DeathLink";

    private string _lastPlanSignature = string.Empty;
    private long _armedGeneration = -1;
    private int _sent;
    private int _received;
    private int _applied;
    private int _dropped;
    private static ApDeathLinkWatcher? Sentinel { get; set; }

    public ApDeathLinkWatcher()
        : base("deathlink", 1.0)
    {
        Sentinel = this;
    }

    public static ApDeathLinkSnapshot? LastSnapshot { get; private set; }

    public override System.Collections.Generic.IEnumerable<string> HandledLocationKeys
        => Array.Empty<string>();

    public static string Describe()
    {
        var watcher = Sentinel;
        var snapshot = LastSnapshot;
        var state = snapshot == null ? "state=unavailable" : snapshot.Describe();
        return $"{state} sent={watcher?._sent ?? 0} received={watcher?._received ?? 0} " +
               $"applied={watcher?._applied ?? 0} dropped={watcher?._dropped ?? 0}" +
               (watcher != null && watcher._armedGeneration >= 0
                   ? $" armedGen={watcher._armedGeneration}"
                   : string.Empty);
    }

    protected override void OnSaveLoadedCore(bool isNew) => ResetState();

    protected override void OnSaveUnloadedCore() => ResetState();

    private void ResetState()
    {
        _lastPlanSignature = string.Empty;
        _armedGeneration = -1;
        _sent = 0;
        _received = 0;
        _applied = 0;
        _dropped = 0;
        LastSnapshot = null;
    }

    /// <summary>
    /// Main-thread delivery of a <c>DeathLink</c> event. A <c>js</c> event is a local death
    /// captured by the <c>NotifyPlayerDie</c> wrapper; a <c>client</c> event is a received
    /// bounce. The self-test probe only drives the UI toast and is ignored here.
    /// </summary>
    public static void HandleEvent(ApEvent apEvent)
    {
        if (apEvent == null || apEvent.Type != ApEventType.DeathLink)
            return;

        if (string.Equals(apEvent.Source, "self-test", StringComparison.Ordinal))
            return;

        var watcher = Sentinel;
        if (watcher == null || string.IsNullOrEmpty(apEvent.Json))
            return;

        try
        {
            using var document = JsonDocument.Parse(apEvent.Json);
            if (string.Equals(apEvent.Source, "js", StringComparison.Ordinal))
                watcher.HandleLocalDeath(document.RootElement);
            else if (string.Equals(apEvent.Source, "client", StringComparison.Ordinal))
                watcher.HandleIncoming(document.RootElement);
        }
        catch (JsonException exception)
        {
            ApLog.RateLimited(
                "deathlink-event-json",
                TimeSpan.FromSeconds(10),
                LogCategory,
                $"ignoring a malformed DeathLink event: {exception.Message}");
        }
    }

    private void HandleLocalDeath(JsonElement root)
    {
        var direction = GetString(root, "direction");
        if (!string.Equals(direction, "outgoing", StringComparison.Ordinal))
            return;

        var entry = new ApDeathLinkOutgoing
        {
            RunSeq = GetInt(root, "runSeq"),
            ActorId = GetInt(root, "actorId"),
            DungeonId = GetInt(root, "dungeonId"),
            PhaseIndex = GetInt(root, "phaseIndex"),
            ModeId = GetInt(root, "modeId"),
            Killer = GetInt(root, "killer"),
            DungeonFinished = GetBool(root, "dungeonFinished"),
            Generation = GetLong(root, "generation"),
            Source = GetString(root, "source")
        };

        var client = ApClient.Current;
        if (client == null)
        {
            DropOutgoing(entry, "the AP client is unavailable");
            ApDeathLinkBridge.Ack(entry.RunSeq);
            return;
        }

        var session = client.Session;
        var enabled = ApDeathLinkPolicy.IsEnabled(session.IsConnected, session.SlotDataModel);

        // A plugin reload or a reconnect can deliver the JS event before the next 1 Hz
        // poll re-arms. Arm for the current generation first so a live death is not
        // silently dropped.
        if (enabled && !ApDeathLinkPolicy.IsCurrentGeneration(session.Generation, _armedGeneration))
            SyncPlan(true, session.Generation);

        SendOutgoing(client, session, entry, "edge");
    }

    private void HandleIncoming(JsonElement root)
    {
        var source = GetString(root, "source");
        var cause = GetString(root, "cause");
        _received++;

        var client = ApClient.Current;
        if (client == null)
        {
            DropIncoming(source, "the AP client is unavailable");
            return;
        }

        var session = client.Session;
        var enabled = ApDeathLinkPolicy.IsEnabled(session.IsConnected, session.SlotDataModel);

        // A bounce can arrive before the first 1 Hz poll after login. Arm for the
        // current generation first so the apply is not refused as "disabled".
        if (enabled && !ApDeathLinkPolicy.IsCurrentGeneration(session.Generation, _armedGeneration))
            SyncPlan(true, session.Generation);

        var decision = ApDeathLinkPolicy.EvaluateIncoming(
            enabled,
            session.IsConnected,
            GameGate.IsSafeForApState,
            source,
            session.SlotName);

        if (decision != ApDeathLinkIncomingDecision.Deliver)
        {
            DropIncoming(source, decision.ToString());
            return;
        }

        var result = ApDeathLinkBridge.Apply(source, cause, out var detail);
        if (result.Ok && result.Applied)
        {
            _applied++;
            ApLog.Info(
                LogCategory,
                $"applied DeathLink source='{source}' kind='{result.Kind}' " +
                $"cause='{Truncate(cause, 160)}'");
            return;
        }

        var reason = !string.IsNullOrEmpty(result.Reason)
            ? result.Reason
            : !string.IsNullOrEmpty(detail)
                ? detail
                : "the JS deathlink module refused the link";
        DropIncoming(source, reason);
    }

    private void DropIncoming(string source, string reason)
    {
        _dropped++;
        ApLog.Info(
            LogCategory,
            $"DeathLink from '{source}' dropped: {reason} (never queued for a later run)");
    }

    private void DropOutgoing(ApDeathLinkOutgoing entry, string reason)
    {
        _dropped++;
        ApLog.Info(
            LogCategory,
            $"local death run={entry.RunSeq} actor={entry.ActorId} " +
            $"phase={entry.PhaseIndex} dropped: {reason} (never queued across a disconnect)");
    }

    protected override void OnPoll()
    {
        if (!ApJsBridge.IsReady)
            return;

        var client = ApClient.Current;
        if (client == null)
        {
            SyncPlan(false, 0);
            return;
        }

        var session = client.Session;
        var enabled = ApMode.Enabled
                      && ApDeathLinkPolicy.IsEnabled(session.IsConnected, session.SlotDataModel);

        if (!SyncPlan(enabled, session.Generation))
            return;

        var snapshot = ApDeathLinkBridge.State();
        if (snapshot == null)
            return;

        LastSnapshot = snapshot;
        if (!enabled)
            return;

        if (!snapshot.Armed)
            return;

        if (!snapshot.Patched)
        {
            ApLog.RateLimited(
                "deathlink-unpatched",
                TimeSpan.FromSeconds(30),
                LogCategory,
                "the NotifyPlayerDie wrapper is not installed; local deaths will not send");
        }

        // The event path is the primary sender. This outbox drain recovers a local death
        // whose event was stranded or lost; a claimed/acked entry is never replayed.
        foreach (var entry in snapshot.Outbox)
            SendOutgoing(client, session, entry, "poll");
    }

    private bool SyncPlan(bool enabled, long generation)
    {
        var signature = ApDeathLinkPolicy.PlanSignature(enabled, generation);
        if (string.Equals(signature, _lastPlanSignature, StringComparison.Ordinal))
            return enabled;

        var armed = enabled
            ? ApDeathLinkBridge.Arm(true, generation)
            : ApDeathLinkBridge.Arm(false, generation);

        if (!armed)
        {
            ApLog.RateLimited(
                "deathlink-arm",
                TimeSpan.FromSeconds(10),
                LogCategory,
                "deathlink module is not ready to arm; retrying");
            return false;
        }

        _lastPlanSignature = signature;
        _armedGeneration = enabled ? generation : -1;

        ApLog.Info(
            LogCategory,
            enabled
                ? $"armed generation={generation} (send on a natural run-ending death only)"
                : "disarmed (Archipelago inactive or slot_data.death_link is false)");
        return enabled;
    }

    private void SendOutgoing(
        IApClient client,
        ISessionInfo session,
        ApDeathLinkOutgoing entry,
        string source)
    {
        var key = ApDeathLinkPolicy.SendKey(entry.RunSeq);
        if (string.IsNullOrEmpty(key))
        {
            ApDeathLinkBridge.Ack(entry.RunSeq);
            return;
        }

        // The event path may have already sent this run, or a previous poll may have
        // handled it. Acknowledge the JS entry even when the check is a duplicate.
        if (HasClaimed(key))
        {
            ApDeathLinkBridge.Ack(entry.RunSeq);
            return;
        }

        // A death captured under an older AP generation is from the pre-disconnect
        // session and must not be delivered on reconnect.
        if (entry.Generation > 0 && entry.Generation != session.Generation)
        {
            DropOutgoing(entry, $"stale generation {entry.Generation} (current {session.Generation})");
            ApDeathLinkBridge.Ack(entry.RunSeq);
            return;
        }

        var enabled = ApDeathLinkPolicy.IsEnabled(session.IsConnected, session.SlotDataModel);
        var canSend = ApDeathLinkPolicy.CanSend(
            enabled,
            session.IsConnected,
            GameGate.IsSafeForApState,
            session.Generation,
            _armedGeneration,
            entry.RunSeq,
            entry.DungeonFinished,
            alreadyClaimed: false);

        if (!canSend)
        {
            var reason = !enabled
                ? "DeathLink is disabled/disconnected"
                : !GameGate.IsSafeForApState
                    ? "the save/AP state is not safe"
                    : !ApDeathLinkPolicy.IsCurrentGeneration(session.Generation, _armedGeneration)
                        ? "the armed generation does not match the session"
                        : entry.DungeonFinished
                            ? "the run was already finished"
                            : "the run id is invalid";
            DropOutgoing(entry, reason);
            ApDeathLinkBridge.Ack(entry.RunSeq);
            return;
        }

        var cause = ApDeathLinkPolicy.BuildCause(session.SlotName, entry.PhaseIndex, entry.ModeId);
        var queued = client.SendDeathLink(cause);

        // One attempt is final: a death is ephemeral and must never be replayed after a
        // disconnect. Claim and acknowledge even when the sender refused it.
        TryClaim(key);
        ApDeathLinkBridge.Ack(entry.RunSeq);

        if (!queued)
        {
            _dropped++;
            ApLog.Info(
                LogCategory,
                $"local death run={entry.RunSeq} actor={entry.ActorId} was not sent " +
                "(disconnected/disabled); it is not queued for reconnect");
            return;
        }

        _sent++;
        ApLog.Info(
            LogCategory,
            $"sent DeathLink source='{session.SlotName}' cause='{cause}' " +
            $"actor={entry.ActorId} dungeon={entry.DungeonId} phase={entry.PhaseIndex} " +
            $"mode={entry.ModeId} killer={entry.Killer} run={entry.RunSeq} " +
            $"source={(source.Length == 0 ? "edge" : source)}");
    }

    private static string GetString(JsonElement root, string property)
        => root.ValueKind == JsonValueKind.Object
           && root.TryGetProperty(property, out var value)
           && value.ValueKind == JsonValueKind.String
            ? value.GetString() ?? string.Empty
            : string.Empty;

    private static int GetInt(JsonElement root, string property)
        => root.ValueKind == JsonValueKind.Object
           && root.TryGetProperty(property, out var value)
           && value.TryGetInt32(out var number)
            ? number
            : 0;

    private static long GetLong(JsonElement root, string property)
        => root.ValueKind == JsonValueKind.Object
           && root.TryGetProperty(property, out var value)
           && value.TryGetInt64(out var number)
            ? number
            : 0;

    private static bool GetBool(JsonElement root, string property)
        => root.ValueKind == JsonValueKind.Object
           && root.TryGetProperty(property, out var value)
           && value.ValueKind == JsonValueKind.True;

    private static string Truncate(string value, int max)
        => value.Length <= max ? value : value[..max] + "...";
}
