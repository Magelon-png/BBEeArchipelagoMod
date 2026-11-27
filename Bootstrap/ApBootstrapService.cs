using System;
using BbEeArchipelagoMod.Client;
using BbEeArchipelagoMod.Config;
using BbEeArchipelagoMod.Runtime;
using BbEeArchipelagoMod.UI;

namespace BbEeArchipelagoMod.Bootstrap;

/// <summary>
/// Main-thread owner of the story-free bootstrap contract (#86). It pushes the AP plan
/// into <c>js/bbee_bootstrap.js</c> before the first login, polls the gameplay
/// diagnostics, and runs the post-login ensure pass that covers a late JS install or a
/// session that connected after the save was loaded. It never mutates the game itself:
/// the JS module performs the tutorial/lobby/pedestal work.
/// </summary>
public static class ApBootstrapService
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
    private static string _lastDiagnosticsKey = string.Empty;
    private static string _lastEnsureKey = string.Empty;
    private static string _lastError = string.Empty;
    private static int _ensureFailures;
    private static int _lastPrepBlocked;
    private static string _lastPrepSessionKey = string.Empty;
    private static ApBootstrapSnapshot? _snapshot;
    private static ApBootstrapPlan _plan;

    public static ApBootstrapPlan Plan => _plan;
    public static string LastError => _lastError;

    public static void Initialize()
    {
        _initialized = true;
        Reset();
        ApLog.Info("Bootstrap", "story bootstrap service ready (tutorial skip, open lobby, pedestal)");
    }

    /// <summary>Drops the pushed-plan signature so the next tick arms the module again.</summary>
    public static void Reset()
    {
        _nextArmAt = 0;
        _nextPollAt = 0;
        _nextEnsureAt = 0;
        _lastArmSignature = string.Empty;
        _lastDiagnosticsKey = string.Empty;
        _lastEnsureKey = string.Empty;
        _lastError = string.Empty;
        _ensureFailures = 0;
        _lastPrepBlocked = 0;
        _lastPrepSessionKey = string.Empty;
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
            if (ApBootstrapBridge.Arm(_plan, out var detail))
            {
                _lastArmSignature = _plan.Signature;
                _nextArmAt = 0;
                _lastError = string.Empty;
                ApLog.Info("Bootstrap", $"bootstrap armed plan={{{_plan}}}");
            }
            else
            {
                _nextArmAt = now + ArmRetryMilliseconds;
                _lastError = detail;
                ApLog.RateLimited(
                    "bootstrap-arm",
                    TimeSpan.FromSeconds(10),
                    "Bootstrap",
                    $"bootstrap module not armed yet: {detail}");
                return;
            }
        }

        var snapshot = ApBootstrapBridge.Snapshot();
        if (snapshot == null)
        {
            _lastError = "the bootstrap module did not answer bootstrap.state";
            return;
        }

        _snapshot = snapshot;
        ReportDiagnostics(snapshot);
        ReportPrepBlock(snapshot);

        if (!_plan.Enabled)
            return;

        if (!snapshot.Patched)
        {
            _lastError = "the bootstrap patches are not installed yet";
            ApLog.RateLimited(
                "bootstrap-patch",
                TimeSpan.FromSeconds(30),
                "Bootstrap",
                "bootstrap patches are not installed; retrying");
            return;
        }

        TryEnsure(now, snapshot);
    }

    private static void ReportDiagnostics(ApBootstrapSnapshot snapshot)
    {
        var key = $"{GameGate.SaveSlot}|{GameGate.IsNewSave}|{snapshot.DiagnosticsKey}";
        if (string.Equals(key, _lastDiagnosticsKey, StringComparison.Ordinal))
            return;

        _lastDiagnosticsKey = key;
        ApLog.Info("Bootstrap", $"state {snapshot.Describe()}");
    }

    private static void ReportPrepBlock(ApBootstrapSnapshot snapshot)
    {
        if (!string.Equals(snapshot.SessionKey, _lastPrepSessionKey, StringComparison.Ordinal))
        {
            _lastPrepSessionKey = snapshot.SessionKey;
            _lastPrepBlocked = 0;
        }

        if (snapshot.PrepBlocked <= _lastPrepBlocked)
            return;

        _lastPrepBlocked = snapshot.PrepBlocked;
        ApLog.Warn(
            "Bootstrap",
            $"prep room entry blocked: no base actor is owned (total={snapshot.PrepBlocked}); " +
            "waiting for the #75 starting-character grant");
        ApUiEvents.ShowCharacterWaiting();
    }

    /// <summary>
    /// Runs once per save/plan/diagnostic combination. The JS module serializes the
    /// actual pass; this only schedules it when something is actionable.
    /// </summary>
    private static void TryEnsure(long now, ApBootstrapSnapshot snapshot)
    {
        if (!GameGate.IsSaveLoaded || snapshot.Busy)
            return;

        var key =
            $"{GameGate.SaveSlot}|{GameGate.IsNewSave}|{_plan.Signature}|{snapshot.EnsureKey}";
        if (string.Equals(key, _lastEnsureKey, StringComparison.Ordinal))
            return;

        if (now < _nextEnsureAt)
            return;

        var outcome = ApBootstrapBridge.Ensure();
        if (!outcome.Ok)
        {
            _ensureFailures++;
            var backoff = EnsureRetryMilliseconds * (1 << Math.Min(_ensureFailures - 1, 4));
            _nextEnsureAt = now + Math.Min(backoff, EnsureMaxBackoffMilliseconds);
            _lastError = outcome.Reason;
            ApLog.RateLimited(
                "bootstrap-ensure",
                TimeSpan.FromSeconds(10),
                "Bootstrap",
                $"bootstrap ensure failed (attempt {_ensureFailures}): {outcome.Reason}");
            return;
        }

        _ensureFailures = 0;
        _nextEnsureAt = 0;
        _lastEnsureKey = key;
        _lastError = string.Empty;

        if (outcome.Started)
        {
            ApLog.Info(
                "Bootstrap",
                $"ensure started decision={outcome.Decision} tutorial={outcome.SkipTutorial} " +
                $"lateBattle={outcome.SkipActiveBattle} lobby={outcome.OpenLobby} " +
                $"blockPrep={outcome.BlockPrep} savePending={outcome.SavePending}");
        }
    }

    private static ApBootstrapPlan BuildPlan()
    {
        var enabled = ApMode.Enabled;
        if (!enabled)
            return new ApBootstrapPlan(false, string.Empty, -1, -1, string.Empty, 0);

        var session = ApClient.Current?.Session;
        if (session is { IsConnected: true })
        {
            var slot = session.SlotDataModel;
            return new ApBootstrapPlan(
                true,
                session.Seed ?? string.Empty,
                session.Team,
                session.Slot,
                session.SlotName ?? string.Empty,
                slot?.StartingCharacter ?? 0);
        }

        // Offline: the cached seed is still the namespace identity; the pending staging
        // tree has no committed seed yet.
        var seed = ApMode.IsPendingSeed ? string.Empty : ApMode.Seed;
        return new ApBootstrapPlan(true, seed, -1, -1, string.Empty, 0);
    }
}
