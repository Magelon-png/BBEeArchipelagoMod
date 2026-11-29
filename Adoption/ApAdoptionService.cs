using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using BbEeArchipelagoMod.Client;
using BbEeArchipelagoMod.Items;
using BbEeArchipelagoMod.Runtime;
using BbEeArchipelagoMod.Saves;
using BbEeArchipelagoMod.UI;

namespace BbEeArchipelagoMod.Adoption;

/// <summary>Adoption lifecycle shown by F1 and the status chip.</summary>
public enum ApAdoptionPhase
{
    Idle,
    WaitingForClient,
    WaitingForConsent,
    Reading,
    Ready,
    Completed,
    Declined,
    Blocked
}

/// <summary>
/// Main-thread existing-save adoption flow (#90). It detects that the save has no item
/// ledger (the decision is <see cref="Items.ApLedgerStartPolicy"/>), asks for explicit
/// consent, reads the save through <c>js/bbee_adoption.js</c>, rebuilds the ledger from
/// the AP stream prefix, skips one-shot effects, sets the cursor to the stream end, and
/// hands the ledger to <see cref="Items.ApItemApplier"/>, which performs the one
/// <c>ManualSave</c> and opens the single summary dialog.
///
/// <para>
/// Adoption never mutates the game during the rebuild: owned characters are recorded as
/// data (no grant, no revoke), and the desired-state item sets are rebuilt from the stream
/// that was already received. The location checks the save corroborates (mind levels,
/// crystals, tactics, shared bosses) are queued once after the ledger commits. Zones and
/// clears are not adopted from the save; their live edges remain the only source.
/// </para>
/// </summary>
public static class ApAdoptionService
{
    private const int ReadTimeoutMs = 15000;
    private const int RetryMilliseconds = 1000;
    private const int StreamWaitSeconds = 10;
    private const int TablesWaitMilliseconds = 3000;
    private const int ReplayQuietMilliseconds = 3000;

    private static readonly object Sync = new();
    private static readonly HashSet<string> Claimed = new(StringComparer.Ordinal);
    private static readonly HashSet<string> WarnedKeys = new(StringComparer.Ordinal);

    private static ApAdoptionPhase _phase = ApAdoptionPhase.Idle;
    private static string _reason = string.Empty;
    private static string _lastError = string.Empty;
    private static bool _promptShown;
    private static bool _consentAccepted;
    private static bool _consentDeclined;
    private static long _nextReadAt;
    private static long _readStartedAt;
    private static long _firstReadAt;
    private static int _lastStreamCount = -1;
    private static long _streamStableSince;
    private static long _syncRequestedGeneration = -1;
    private static long _nextSyncRequestAt;
    private static ApAdoptionSnapshot? _snapshot;
    private static ApAdoptionPlan? _plan;
    private static readonly List<string> PendingKeys = new();
    private static int _sentLocations;

    public static ApAdoptionPhase Phase
    {
        get { lock (Sync) return _phase; }
    }

    public static bool IsBlocked
    {
        get { lock (Sync) return _phase == ApAdoptionPhase.Blocked; }
    }

    public static bool IsDeclined
    {
        get { lock (Sync) return _phase == ApAdoptionPhase.Declined; }
    }

    public static string BlockedReason
    {
        get { lock (Sync) return _lastError; }
    }

    public static bool IsActive
        => Phase is not (ApAdoptionPhase.Idle
            or ApAdoptionPhase.Completed
            or ApAdoptionPhase.Declined
            or ApAdoptionPhase.Blocked);

    /// <summary>
    /// Starts the flow once for the current save. Called by the item applier when the
    /// missing-ledger policy returns <c>Adoption</c>.
    /// </summary>
    public static void Begin(string reason)
    {
        lock (Sync)
        {
            if (_phase != ApAdoptionPhase.Idle)
                return;

            _reason = string.IsNullOrWhiteSpace(reason)
                ? "the save has no item ledger"
                : reason;
            _phase = ApAdoptionPhase.WaitingForClient;
            _lastError = string.Empty;
            ApLog.Warn(
                "Adoption",
                $"adoption required ({_reason}); the item stream is not replayed");
        }
    }

    /// <summary>Called by the native Yes/No prompt (#88).</summary>
    public static void SetConsent(bool accepted)
    {
        lock (Sync)
        {
            if (_phase is ApAdoptionPhase.Completed or ApAdoptionPhase.Blocked)
                return;

            _consentAccepted = accepted;
            _consentDeclined = !accepted;
            _promptShown = true;

            if (!accepted)
            {
                _phase = ApAdoptionPhase.Declined;
                _lastError = "the player declined adoption";
                ApLog.Warn(
                    "Adoption",
                    "adoption declined; no AP item or check will be applied to this save");
                return;
            }

            ApLog.Info("Adoption", "adoption consent recorded");
            if (_phase == ApAdoptionPhase.WaitingForConsent)
                _phase = ApAdoptionPhase.Reading;
        }
    }

    /// <summary>
    /// Main-thread pump. The caller supplies the connected session and the live item
    /// stream; the service never reads the socket itself.
    /// </summary>
    public static void Tick(
        IApClient client,
        ISessionInfo session,
        ApItemStream stream,
        ApSlotData slotData)
    {
        if (!ApRuntimeHost.IsMainThread)
            return;

        lock (Sync)
        {
            if (_phase is ApAdoptionPhase.Idle
                or ApAdoptionPhase.Completed
                or ApAdoptionPhase.Declined
                or ApAdoptionPhase.Blocked)
            {
                return;
            }

            if (!GameGate.IsSafeForApState)
            {
                _phase = ApAdoptionPhase.WaitingForClient;
                return;
            }

            if (!_consentAccepted)
            {
                _phase = ApAdoptionPhase.WaitingForConsent;
                if (!_promptShown && ApUiEvents.ShowAdoptionPrompt())
                    _promptShown = true;
                return;
            }

            // Ask for the authoritative full inventory before reading the save. The
            // server's login replay can start with the starting-inventory packet; a Sync
            // forces one index-0 packet with the complete list (#90).
            var now = Environment.TickCount64;
            if (_syncRequestedGeneration != session.Generation && now >= _nextSyncRequestAt)
            {
                _nextSyncRequestAt = now + 2000;
                if (client.RequestItemSync())
                {
                    _syncRequestedGeneration = session.Generation;
                    _nextSyncRequestAt = 0;
                    _lastStreamCount = -1;
                    _streamStableSince = 0;
                    ApLog.Info("Adoption", "requested a full item Sync before adoption");
                }
                else
                {
                    ApLog.RateLimited(
                        "adoption-sync",
                        TimeSpan.FromSeconds(10),
                        "Adoption",
                        "could not request the full item Sync; retrying");
                }
            }

            if (!client.ItemStreamReady)
            {
                // AP sends no ReceivedItems packet for a genuinely empty stream. Wait a
                // generous grace window before accepting the empty view, otherwise a slow
                // replay would be mistaken for "nothing was ever applied" and replayed.
                if (stream.Count > 0 || !StreamWaitedOut(session))
                {
                    _phase = ApAdoptionPhase.WaitingForClient;
                    return;
                }
            }

            // The replay can arrive in more than one packet (starting inventory first,
            // then the full list). Wait until the stream count has been stable for a
            // few seconds; otherwise adoption freezes a partial prefix and the rest is
            // applied as a live tail, re-granting characters and re-applying effects.
            if (!StreamSettled(stream))
            {
                _phase = ApAdoptionPhase.WaitingForClient;
                return;
            }

            _phase = ApAdoptionPhase.Reading;
            ReadAndBuild(session, stream, slotData);
        }
    }

    /// <summary>
    /// Hands the rebuilt ledger to the applier. The applier owns the commit and calls
    /// <see cref="NotifyAdopted"/> after the single <c>ManualSave</c>.
    /// </summary>
    public static bool TryTakeLedger(out ApItemLedger ledger, out ApAdoptionPlan plan, out ApAdoptionSummary summary)
    {
        lock (Sync)
        {
            if (_phase != ApAdoptionPhase.Ready || _plan == null || _stream == null || _slotData == null)
            {
                ledger = null!;
                plan = null!;
                summary = null!;
                return false;
            }

            var built = ApAdoptionPolicy.BuildLedger(
                new ApItemLedgerIdentity(
                    _identitySeed,
                    _identityTeam,
                    _identitySlot,
                    _identitySlotName,
                    _identityStartingCharacter),
                _stream,
                _slotData,
                _plan,
                _streamCountAtRead);

            ledger = built.Ledger;
            plan = _plan;
            summary = built.Summary;

            _phase = ApAdoptionPhase.Completed;
            return true;
        }
    }

    /// <summary>Queues the plan's corroborated locations after the ledger commit.</summary>
    public static void QueuePlan(ApAdoptionPlan plan)
    {
        if (plan == null)
            return;

        lock (Sync)
        {
            PendingKeys.Clear();
            foreach (var key in plan.LocationKeys)
            {
                if (!string.IsNullOrEmpty(key) && !PendingKeys.Contains(key))
                    PendingKeys.Add(key);
            }
        }

        ApLog.Info(
            "Adoption",
            $"adoption location outbox queued keys={PendingKeys.Count} " +
            $"{plan.Describe()}");
    }

    /// <summary>Drains queued adoption locations; safe to call every poll.</summary>
    public static void DrainPendingLocations(IApClient client, ApSlotData slotData)
    {
        if (client == null || slotData == null)
            return;

        string[] pending;
        lock (Sync)
        {
            if (PendingKeys.Count == 0)
                return;

            if (!client.Session.IsConnected || !GameGate.IsSafeForApState)
                return;

            pending = PendingKeys.ToArray();
        }

        var ids = new List<long>();
        var accepted = new List<string>();
        var keyIds = new Dictionary<string, long>(StringComparer.Ordinal);
        foreach (var pair in slotData.LocationIds)
        {
            if (!string.IsNullOrEmpty(pair.Value))
                keyIds[pair.Value] = pair.Key;
        }

        foreach (var key in pending)
        {
            if (Claimed.Contains(key))
            {
                RemovePending(key);
                continue;
            }

            if (!keyIds.TryGetValue(key, out var id))
            {
                if (WarnedKeys.Add(key))
                {
                    ApLog.Warn(
                        "Adoption",
                        $"adoption location key '{key}' is not in slot_data.location_ids; skipped");
                }

                RemovePending(key);
                continue;
            }

            if (client.IsLocationChecked(id))
            {
                Claimed.Add(key);
                RemovePending(key);
                continue;
            }

            ids.Add(id);
            accepted.Add(key);
        }

        if (ids.Count == 0)
            return;

        var queued = client.CheckLocations(ids);
        if (queued)
        {
            foreach (var key in accepted)
            {
                Claimed.Add(key);
                RemovePending(key);
            }

            _sentLocations += accepted.Count;
            ApLog.Info(
                "Adoption",
                $"queued {accepted.Count} adoption location(s) " +
                $"[{string.Join(",", accepted)}] total={_sentLocations}");
            return;
        }

        // Connected: a false answer means the client already knows these checks.
        if (client.Session.IsConnected)
        {
            foreach (var key in accepted)
            {
                Claimed.Add(key);
                RemovePending(key);
            }
        }
    }

    /// <summary>
    /// Publishes the single adoption summary after the ledger commit. Unknown items are
    /// additionally surfaced as a warning, because they are recorded for a later repair.
    /// </summary>
    public static void NotifyAdopted(ApAdoptionSummary summary)
    {
        if (summary == null)
            return;

        ApEventBus.Publish(
            ApEventType.Adopted,
            "adoption",
            $"Save adopted: {summary.Locations} location(s), {summary.Effects} effect(s) skipped.",
            key: "adopted",
            json: JsonSerializer.Serialize(new
            {
                locations = summary.Locations,
                effects = summary.Effects,
                characters = summary.Characters,
                mind = summary.MindLevels,
                crystals = summary.Crystals,
                tactics = summary.Tactics,
                bosses = summary.Bosses,
                clears = summary.ClearCorroborations,
                unknown = summary.UnknownItems
            }));

        ApLog.Info("Adoption", $"adoption completed {summary.Describe()}");

        if (summary.UnknownItems > 0)
            ApUiEvents.ShowAdoptionUnknown(summary.UnknownItems);
    }

    public static string Describe()
    {
        lock (Sync)
        {
            var snapshot = _snapshot == null ? "none" : _snapshot.Describe();
            var plan = _plan == null ? "none" : _plan.Describe();
            return $"phase={_phase} reason={(_reason.Length == 0 ? "none" : _reason)} " +
                   $"consent={(_consentDeclined ? "declined" : _consentAccepted ? "accepted" : "none")} " +
                   $"prompt={_promptShown} snapshot={snapshot} plan={plan} " +
                   $"pendingKeys={PendingKeys.Count} sent={_sentLocations} " +
                   $"error={(_lastError.Length == 0 ? "none" : _lastError)}";
        }
    }

    public static void Reset()
    {
        lock (Sync)
        {
            _phase = ApAdoptionPhase.Idle;
            _reason = string.Empty;
            _lastError = string.Empty;
            _promptShown = false;
            _consentAccepted = false;
            _consentDeclined = false;
            _nextReadAt = 0;
            _readStartedAt = 0;
            _firstReadAt = 0;
            _lastStreamCount = -1;
            _streamStableSince = 0;
            _syncRequestedGeneration = -1;
            _nextSyncRequestAt = 0;
            _snapshot = null;
            _plan = null;
            _stream = null;
            _slotData = null;
            _streamCountAtRead = 0;
            _identitySeed = string.Empty;
            _identityTeam = 0;
            _identitySlot = 0;
            _identitySlotName = string.Empty;
            _identityStartingCharacter = 0;
            PendingKeys.Clear();
            Claimed.Clear();
            WarnedKeys.Clear();
            _sentLocations = 0;
        }
    }

    // ---------------------------------------------------------------- internals

    private static string _identitySeed = string.Empty;
    private static int _identityTeam;
    private static int _identitySlot;
    private static string _identitySlotName = string.Empty;
    private static int _identityStartingCharacter;
    private static ApItemStream? _stream;
    private static ApSlotData? _slotData;
    private static int _streamCountAtRead;

    private static bool StreamWaitedOut(ISessionInfo session)
    {
        var connectedAt = session.ConnectedAt;
        return connectedAt.HasValue
               && (DateTimeOffset.UtcNow - connectedAt.Value).TotalSeconds >= StreamWaitSeconds;
    }

    /// <summary>
    /// True once the in-memory stream count has been unchanged for the quiet window.
    /// The server's replay can be delivered in multiple contiguous packets; adopting a
    /// partial prefix would let the remaining pre-existing items run as a live tail.
    /// </summary>
    private static bool StreamSettled(ApItemStream stream)
    {
        var now = Environment.TickCount64;
        if (stream.Count != _lastStreamCount)
        {
            _lastStreamCount = stream.Count;
            _streamStableSince = now;
            ApLog.Info(
                "Adoption",
                $"waiting for the item replay to settle count={stream.Count} " +
                $"quiet={ReplayQuietMilliseconds}ms");
            return false;
        }

        return _streamStableSince != 0
               && now - _streamStableSince >= ReplayQuietMilliseconds;
    }

    private static void ReadAndBuild(
        ISessionInfo session,
        ApItemStream stream,
        ApSlotData slotData)
    {
        var now = Environment.TickCount64;

        if (now < _nextReadAt)
            return;

        _nextReadAt = now + RetryMilliseconds;
        if (_readStartedAt == 0)
            _readStartedAt = now;

        if (!ApAdoptionBridge.TryRead(out var snapshot, out var detail))
        {
            ApLog.RateLimited(
                "adoption-read",
                TimeSpan.FromSeconds(10),
                "Adoption",
                $"waiting for the save snapshot: {detail}");

            if (now - _readStartedAt >= ReadTimeoutMs)
            {
                Block($"the adoption save snapshot could not be read: {detail}");
                return;
            }

            return;
        }

        // The boss table and the tactics table can still be loading on the first frames.
        // Give them a short grace window before accepting a partial plan.
        if (_firstReadAt == 0)
            _firstReadAt = now;

        if (!snapshot.TablesReady
            && now - _firstReadAt < TablesWaitMilliseconds)
        {
            _phase = ApAdoptionPhase.Reading;
            return;
        }

        _snapshot = snapshot;
        _stream = stream;
        _slotData = slotData;
        _streamCountAtRead = stream.Count;
        _identitySeed = session.Seed ?? string.Empty;
        _identityTeam = session.Team;
        _identitySlot = session.Slot;
        _identitySlotName = session.SlotName ?? string.Empty;
        _identityStartingCharacter = session.SlotDataModel?.StartingCharacter ?? 0;

        var plan = ApAdoptionPolicy.Plan(snapshot);
        _plan = plan;

        if (plan.IgnoredCrystals.Count > 0)
        {
            ApLog.Warn(
                "Adoption",
                $"owned mind crystal(s) outside the PC pool are not locations: " +
                $"[{string.Join(",", plan.IgnoredCrystals)}]");
        }

        _phase = ApAdoptionPhase.Ready;

        ApLog.Info(
            "Adoption",
            $"adoption plan ready {plan.Describe()} {snapshot.Describe()}");
    }

    private static void Block(string reason)
    {
        if (_phase == ApAdoptionPhase.Blocked)
            return;

        _phase = ApAdoptionPhase.Blocked;
        _lastError = string.IsNullOrWhiteSpace(reason) ? "adoption failed" : reason;
        ApLog.Error("Adoption", $"BLOCKED: {_lastError}");
    }

    private static void RemovePending(string key)
    {
        lock (Sync)
            PendingKeys.Remove(key);
    }
}
