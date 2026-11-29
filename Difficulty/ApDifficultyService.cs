using System;
using BbEeArchipelagoMod.Client;
using BbEeArchipelagoMod.Config;
using BbEeArchipelagoMod.Runtime;

namespace BbEeArchipelagoMod.Difficulty;

/// <summary>
/// Main-thread owner of the V1 difficulty-availability contract (#87). It pushes the AP
/// plan into <c>js/bbee_difficulty.js</c> before the first login, polls the mode/expert
/// diagnostics, and runs the post-login ensure pass that covers a late JS install or a
/// session that connected after the save was loaded. Heat-level and mode forcing remain
/// V1.1 and are not done here.
/// </summary>
public static class ApDifficultyService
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
    private static ApDifficultySnapshot? _snapshot;
    private static ApDifficultyPlan _plan;

    public static ApDifficultyPlan Plan => _plan;
    public static string LastError => _lastError;

    public static void Initialize()
    {
        _initialized = true;
        Reset();
        ApLog.Info("Difficulty", "difficulty availability service ready (modes + Expert buffs)");
    }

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
            if (ApDifficultyBridge.Arm(_plan, out var detail))
            {
                _lastArmSignature = _plan.Signature;
                _nextArmAt = 0;
                _lastError = string.Empty;
                ApLog.Info("Difficulty", $"difficulty armed plan={{{_plan}}}");
            }
            else
            {
                _nextArmAt = now + ArmRetryMilliseconds;
                _lastError = detail;
                ApLog.RateLimited(
                    "difficulty-arm",
                    TimeSpan.FromSeconds(10),
                    "Difficulty",
                    $"difficulty module not armed yet: {detail}");
                return;
            }
        }

        var snapshot = ApDifficultyBridge.Snapshot();
        if (snapshot == null)
        {
            _lastError = "the difficulty module did not answer difficulty.state";
            return;
        }

        _snapshot = snapshot;
        ReportDiagnostics(snapshot);

        if (!_plan.Enabled)
            return;

        if (!snapshot.Patched)
        {
            _lastError = "the difficulty login patch is not installed yet";
            ApLog.RateLimited(
                "difficulty-patch",
                TimeSpan.FromSeconds(30),
                "Difficulty",
                "the difficulty login patch is not installed; retrying");
            return;
        }

        TryEnsure(now, snapshot);
    }

    private static void ReportDiagnostics(ApDifficultySnapshot snapshot)
    {
        var key = $"{GameGate.SaveSlot}|{GameGate.IsNewSave}|{snapshot.DiagnosticsKey}";
        if (string.Equals(key, _lastDiagnosticsKey, StringComparison.Ordinal))
            return;

        _lastDiagnosticsKey = key;
        ApLog.Info("Difficulty", $"state {snapshot.Describe()}");
    }

    private static void TryEnsure(long now, ApDifficultySnapshot snapshot)
    {
        if (!GameGate.IsSaveLoaded || snapshot.Busy)
            return;

        var key =
            $"{GameGate.SaveSlot}|{GameGate.IsNewSave}|{_plan.Signature}|{snapshot.SessionKey}|" +
            $"{snapshot.Applied}|{snapshot.LoginSeen}|{string.Join(",", snapshot.AvailableModes)}|" +
            $"{string.Join(",", snapshot.DbAvailableModes)}|{snapshot.MissingModel}|{snapshot.MissingDb}|" +
            $"{snapshot.HeatLevel}|{snapshot.HeatLevelUi}|{snapshot.HeatLevelMax}|{snapshot.HeatLevelAdded}|" +
            $"{snapshot.ExpertUnlocked}|{snapshot.ExpertTotal}|{snapshot.ExpertLocked}|{snapshot.ExpertAdded}|" +
            $"{snapshot.SavePending}|{snapshot.Errors}";
        if (string.Equals(key, _lastEnsureKey, StringComparison.Ordinal)
            && !snapshot.SavePending)
            return;

        if (now < _nextEnsureAt)
            return;

        var outcome = ApDifficultyBridge.Ensure();
        if (!outcome.Ok)
        {
            _ensureFailures++;
            var backoff = EnsureRetryMilliseconds * (1 << Math.Min(_ensureFailures - 1, 4));
            _nextEnsureAt = now + Math.Min(backoff, EnsureMaxBackoffMilliseconds);
            _lastError = outcome.Reason;
            ApLog.RateLimited(
                "difficulty-ensure",
                TimeSpan.FromSeconds(10),
                "Difficulty",
                $"difficulty ensure failed (attempt {_ensureFailures}): {outcome.Reason}");
            return;
        }

        _ensureFailures = 0;
        _lastError = string.Empty;

        if (outcome.SavePending)
        {
            // The modes are in memory but the game refused the save (for example
            // _isSaving); retry until the batch is flushed.
            _lastEnsureKey = key;
            _nextEnsureAt = now + EnsureRetryMilliseconds;
            ApLog.RateLimited(
                "difficulty-save-pending",
                TimeSpan.FromSeconds(10),
                "Difficulty",
                "the difficulty batch is waiting for a save retry");
            return;
        }

        _nextEnsureAt = 0;
        _lastEnsureKey = key;

        if (outcome.Applied)
        {
            ApLog.Info(
                "Difficulty",
                $"ensure applied decision={outcome.Decision} mode={outcome.Mode} " +
                $"missingModel={outcome.MissingModel} missingDb={outcome.MissingDb} " +
                $"expert={outcome.ExpertUnlocked}/{outcome.ExpertTotal} " +
                $"expertAdded={outcome.ExpertAdded} " +
                $"heat={outcome.HeatLevel}/{outcome.HeatLevelMax} heatAdded={outcome.HeatLevelAdded} " +
                $"saved={outcome.Saved}");
        }
    }

    private static ApDifficultyPlan BuildPlan()
    {
        if (!ApMode.Enabled)
            return new ApDifficultyPlan(false, string.Empty, -1, -1, string.Empty);

        var session = ApClient.Current?.Session;
        if (session is { IsConnected: true })
        {
            return new ApDifficultyPlan(
                true,
                session.Seed ?? string.Empty,
                session.Team,
                session.Slot,
                session.SlotName ?? string.Empty);
        }

        var seed = ApMode.IsPendingSeed ? string.Empty : ApMode.Seed;
        return new ApDifficultyPlan(true, seed, -1, -1, string.Empty);
    }
}
