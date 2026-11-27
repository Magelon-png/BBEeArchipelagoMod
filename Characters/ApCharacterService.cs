using System;
using BbEeArchipelagoMod.Client;
using BbEeArchipelagoMod.Config;
using BbEeArchipelagoMod.Runtime;
using BbEeArchipelagoMod.UI;

namespace BbEeArchipelagoMod.Characters;

/// <summary>
/// Main-thread owner of the character firewall/grant contract (#75). It pushes the
/// session plan into <c>js/bbee_characters.js</c> before the first login, keeps it in
/// sync with the client, and runs the post-login repair/ensure path when the login seam
/// could not grant (a session that connects after the save was loaded). It never
/// mutates the game itself: the JS module performs the grant through the vanilla
/// resource API.
/// </summary>
public static class ApCharacterService
{
    private const int ArmRetryMilliseconds = 2000;
    private const int PollMilliseconds = 1000;
    private const int EnsureRetryMilliseconds = 2000;
    private const int EnsureMaxBackoffMilliseconds = 30000;

    private static bool _initialized;
    private static long _nextArmAt;
    private static long _nextPollAt;
    private static long _nextEnsureAt;
    private static string _lastArmSignature = string.Empty;
    private static string _lastDecisionKey = string.Empty;
    private static string _lastEnsureKey = string.Empty;
    private static string _lastEnsureFailureKey = string.Empty;
    private static string _lastError = string.Empty;
    private static int _ensureFailures;
    private static int _lastBlockedConversions;
    private static ApCharacterSnapshot? _snapshot;
    private static ApCharacterPlan _plan;

    public static ApCharacterPlan Plan => _plan;
    public static string LastError => _lastError;

    public static void Initialize()
    {
        _initialized = true;
        Reset();
        ApLog.Info("Characters", "character firewall service ready (starting-character grant enabled)");
    }

    /// <summary>Drops the pushed-plan signature so the next tick arms the module again.</summary>
    public static void Reset()
    {
        _nextArmAt = 0;
        _nextPollAt = 0;
        _nextEnsureAt = 0;
        _lastArmSignature = string.Empty;
        _lastDecisionKey = string.Empty;
        _lastEnsureKey = string.Empty;
        _lastEnsureFailureKey = string.Empty;
        _lastError = string.Empty;
        _ensureFailures = 0;
        _lastBlockedConversions = 0;
        _snapshot = null;
    }

    public static void Shutdown()
    {
        _initialized = false;
        Reset();
    }

    public static string Describe()
    {
        var snapshot = _snapshot;
        var state = snapshot == null ? "state=unavailable" : snapshot.Describe();
        return $"{state} plan={{{_plan}}} error={(_lastError.Length == 0 ? "none" : _lastError)}";
    }

    /// <summary>Unity main-thread pump; called once per frame by <see cref="ApRuntimeHost"/>.</summary>
    public static void Tick()
    {
        if (!_initialized)
            return;

        if (!ApRuntimeHost.IsMainThread)
        {
            ApRuntimeHost.Post(Tick);
            return;
        }

        if (!ApJsBridge.IsReady)
            return;

        var now = Environment.TickCount64;
        _plan = BuildPlan();

        if (now >= _nextPollAt)
        {
            _nextPollAt = now + PollMilliseconds;
            Poll(now);
        }
    }

    private static void Poll(long now)
    {
        if (!string.Equals(_plan.Signature, _lastArmSignature, StringComparison.Ordinal)
            && now >= _nextArmAt)
        {
            if (ApCharacterBridge.Arm(_plan, out var detail))
            {
                _lastArmSignature = _plan.Signature;
                _nextArmAt = 0;
                _lastError = string.Empty;
                ApLog.Info("Characters", $"firewall armed plan={{{_plan}}}");
            }
            else
            {
                _nextArmAt = now + ArmRetryMilliseconds;
                _lastError = detail;
                ApLog.RateLimited(
                    "characters-arm",
                    TimeSpan.FromSeconds(10),
                    "Characters",
                    $"character module not armed yet: {detail}");
                return;
            }
        }

        if (!_plan.Enabled)
        {
            // Keep one diagnostic snapshot while AP is disabled so F1 can show the
            // firewall as installed-but-inert (`armed=False`) on a vanilla save.
            var disabled = ApCharacterBridge.Snapshot();
            if (disabled != null)
                _snapshot = disabled;
            return;
        }

        var snapshot = ApCharacterBridge.Snapshot();
        if (snapshot == null)
        {
            _lastError = "the character module did not answer characters.state";
            return;
        }

        _snapshot = snapshot;
        ReportDecision(snapshot);

        if (snapshot.BlockedConversions > _lastBlockedConversions)
        {
            _lastBlockedConversions = snapshot.BlockedConversions;
            ApLog.Info(
                "Characters",
                $"hero-select conversion blocked (not cost, not granted); " +
                $"total={snapshot.BlockedConversions}");
            ApUiEvents.ShowCharacterBlocked();
        }

        if (!snapshot.Patched)
        {
            _lastError = "the character firewall patches are not installed yet";
            ApLog.RateLimited(
                "characters-patch",
                TimeSpan.FromSeconds(30),
                "Characters",
                "character firewall patches are not installed; retrying");
            return;
        }

        TryEnsureStarting(snapshot);
    }

    private static void ReportDecision(ApCharacterSnapshot snapshot)
    {
        if (string.IsNullOrEmpty(snapshot.Decision))
            return;

        var key = snapshot.DecisionKey;
        if (string.Equals(key, _lastDecisionKey, StringComparison.Ordinal))
            return;

        _lastDecisionKey = key;

        switch (snapshot.Decision)
        {
            case "grant":
            case "repair":
                ApLog.Info(
                    "Characters",
                    $"starting character {snapshot.Decision} actor={snapshot.DecisionActorId} " +
                    $"({snapshot.DecisionReason})");
                break;

            case "refuse-different-character":
            case "refuse-identity":
            case "refuse-not-entitled":
                ApLog.Error(
                    "Characters",
                    $"starting-character grant refused ({snapshot.Decision}): " +
                    snapshot.DecisionReason);
                break;

            case "wait-for-archipelago":
                ApLog.Info("Characters", $"starting-character grant deferred: {snapshot.DecisionReason}");
                if (snapshot.LoginSeen && GameGate.IsSaveLoaded)
                    ApUiEvents.ShowCharacterWaiting();
                break;
        }
    }

    /// <summary>
    /// Runs once per save/plan/owned-count combination. It repairs a lost starting
    /// character and covers a session that connected after the save was loaded; the
    /// grant itself is idempotent, so a normal login seam run is a no-op here.
    /// </summary>
    private static void TryEnsureStarting(ApCharacterSnapshot snapshot)
    {
        if (!snapshot.LoginSeen || !GameGate.IsSaveLoaded)
            return;

        var now = Environment.TickCount64;
        if (now < _nextEnsureAt)
            return;

        var key =
            $"{GameGate.SaveSlot}|{GameGate.IsNewSave}|{_plan.Signature}|{snapshot.OwnedCount}";
        if (string.Equals(key, _lastEnsureKey, StringComparison.Ordinal))
            return;

        var outcome = ApCharacterBridge.EnsureStarting();
        if (!outcome.Ok)
        {
            if (!string.Equals(key, _lastEnsureFailureKey, StringComparison.Ordinal))
            {
                _lastEnsureFailureKey = key;
                _ensureFailures = 0;
            }

            _ensureFailures++;
            var backoff = EnsureRetryMilliseconds * (1 << Math.Min(_ensureFailures - 1, 4));
            _nextEnsureAt = now + Math.Min(backoff, EnsureMaxBackoffMilliseconds);
            _lastError = outcome.Reason;
            ApLog.RateLimited(
                "characters-ensure",
                TimeSpan.FromSeconds(10),
                "Characters",
                $"starting-character ensure failed (attempt {_ensureFailures}): {outcome.Reason}");
            return;
        }

        _ensureFailures = 0;
        _nextEnsureAt = 0;
        _lastEnsureKey = key;
        _lastError = string.Empty;

        if (outcome.Granted || outcome.Repaired)
        {
            ApLog.Info(
                "Characters",
                $"post-login grant actor={outcome.ActorId} repaired={outcome.Repaired} " +
                $"decision={outcome.Decision}");
        }
    }

    private static ApCharacterPlan BuildPlan()
    {
        var enabled = ApMode.Enabled;
        if (!enabled)
            return new ApCharacterPlan(false, string.Empty, -1, -1, string.Empty, 0);

        var session = ApClient.Current?.Session;
        if (session is { IsConnected: true })
        {
            var slot = session.SlotDataModel;
            return new ApCharacterPlan(
                true,
                session.Seed ?? string.Empty,
                session.Team,
                session.Slot,
                session.SlotName ?? string.Empty,
                slot?.StartingCharacter ?? 0);
        }

        // Offline: the ledger is the only authority. The cached seed is still useful for
        // the identity comparison, but the pending staging namespace carries none.
        var seed = ApMode.IsPendingSeed ? string.Empty : ApMode.Seed;
        return new ApCharacterPlan(true, seed, -1, -1, string.Empty, 0);
    }
}
