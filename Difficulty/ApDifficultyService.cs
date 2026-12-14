using System;
using BbEeArchipelagoMod.Client;
using BbEeArchipelagoMod.Config;
using BbEeArchipelagoMod.Items;
using BbEeArchipelagoMod.Runtime;

namespace BbEeArchipelagoMod.Difficulty;

/// <summary>
/// Main-thread owner of the difficulty contract. It pushes the AP plan into
/// <c>js/bbee_difficulty.js</c> before the first login, polls the mode/expert/heat
/// diagnostics, and runs the post-login ensure pass that covers a late JS install or a
/// session that connected after the save was loaded. The 2.0.0 availability pass is
/// shared; a <c>progressive_entropy</c> seed additionally forces the heat preset and the
/// default mode (#108) inside the JS module.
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

    // The validated slot_data is cleared on a disconnect, but the seed's model still
    // owns the pedestal/save guards while the client plays offline. Keep the last
    // connected model for its seed; a different seed never reuses it.
    private static string _lastDifficultyModel = string.Empty;
    private static string _lastDifficultyModelSeed = string.Empty;
    private static bool _lastModeLadder;
    private static int _lastStartingMinimumEntropy = 100;
    private static int _lastEntropyStep = 10;
    private static int _lastRegulatorMax = 10;

    public static ApDifficultyPlan Plan => _plan;
    public static string LastError => _lastError;

    public static void Initialize()
    {
        _initialized = true;
        Reset();
        ApLog.Info("Difficulty", "difficulty service ready (modes, Expert buffs, progressive Entropy)");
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
        _lastDifficultyModel = string.Empty;
        _lastDifficultyModelSeed = string.Empty;
        _lastModeLadder = false;
        _lastStartingMinimumEntropy = 100;
        _lastEntropyStep = 10;
        _lastRegulatorMax = 10;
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
            $"{GameGate.SaveSlot}|{GameGate.IsNewSave}|{ApItemApplier.LedgerLoaded}|{_plan.Signature}|{snapshot.SessionKey}|" +
            $"{snapshot.Applied}|{snapshot.LoginSeen}|{string.Join(",", snapshot.AvailableModes)}|" +
            $"{string.Join(",", snapshot.DbAvailableModes)}|{snapshot.MissingModel}|{snapshot.MissingDb}|" +
            $"{snapshot.PlayerMode}|{snapshot.DbMode}|{string.Join(",", snapshot.UnlockedModes)}|{snapshot.ExtremeMode}|" +
            $"{snapshot.HeatLevel}|{snapshot.HeatLevelUi}|{snapshot.HeatLevelMax}|{snapshot.HeatLevelAdded}|" +
            $"{snapshot.ExpertUnlocked}|{snapshot.ExpertTotal}|{snapshot.ExpertLocked}|{snapshot.ExpertAdded}|" +
            $"{snapshot.DifficultyModel}|{snapshot.AllowForced}|{snapshot.Forced}|{snapshot.SelectedMaster}|{snapshot.SelectedExpert}|" +
            $"{snapshot.HeatRegulators}|{snapshot.FloorTarget}|" +
            $"{snapshot.ModeLadder}|{snapshot.AdvancedUnlocked}|{snapshot.NormalUnlocked}|" +
            $"{snapshot.HeatMenuOpen}|{snapshot.DungeonActive}|{snapshot.ModeSeeded}|{snapshot.ModeDecision}|" +
            $"{snapshot.ModeSource}|{snapshot.PresetApplied}|" +
            $"{snapshot.SavePending}|{snapshot.Errors}";
        if (string.Equals(key, _lastEnsureKey, StringComparison.Ordinal)
            && !snapshot.SavePending)
            return;

        if (now < _nextEnsureAt)
            return;

        var modeDecision = DecideMode(snapshot);
        var outcome = ApDifficultyBridge.Ensure(modeDecision);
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
                $"model={(outcome.Model.Length == 0 ? "<unknown>" : outcome.Model)} " +
                $"forced={outcome.Forced} preset=master:{outcome.PresetMaster}/expert:{outcome.PresetExpert} " +
                $"selected=master:{outcome.SelectedMaster}/expert:{outcome.SelectedExpert} " +
                $"cap={outcome.Cap} menu={outcome.HeatMenuOpen} modeSeeded={outcome.ModeSeeded} " +
                $"modeChoice={outcome.ModeDecision} modeSource={outcome.ModeSource} " +
                $"regulators={outcome.HeatRegulators} floor={outcome.FloorTarget} " +
                $"modeLadder={outcome.ModeLadder} advanced={outcome.AdvancedUnlocked} " +
                $"normal={outcome.NormalUnlocked} " +
                $"saved={outcome.Saved}");
        }
    }

    private static ApDifficultyModeDecision? DecideMode(ApDifficultySnapshot snapshot)
    {
        // Only a progressive_entropy seed that may force state owns a default mode. A
        // `normal` seed keeps the game's saved mode and never writes it.
        if (!_plan.Enabled
            || !_plan.AllowForced
            || !string.Equals(
                _plan.DifficultyModel,
                "progressive_entropy",
                StringComparison.Ordinal))
        {
            return null;
        }

        // With the mode ladder the unlocked set comes from the item ledger. On an
        // existing save, wait for the persisted ledger so a received Normal/Advanced
        // Mode item is not mistaken for a locked mode and downgraded to Extreme. A new
        // save has no ledger yet by definition and starts on Extreme.
        if (GameGate.IsNewSave != true
            && _plan.ModeLadder
            && !ApItemApplier.LedgerLoaded)
        {
            return null;
        }

        return ApDifficultyModePolicy.Decide(
            GameGate.IsNewSave,
            snapshot.PlayerMode,
            snapshot.DbMode,
            snapshot.UnlockedModes,
            snapshot.ExtremeMode);
    }

    private static ApDifficultyPlan BuildPlan()
    {
        if (!ApMode.Enabled)
            return new ApDifficultyPlan(
                false, string.Empty, -1, -1, string.Empty, string.Empty, false, 0,
                false, false, false, 100, 10, 10);

        var regulators = ApItemApplier.HeatRegulators;
        var session = ApClient.Current?.Session;
        if (session is { IsConnected: true })
        {
            var options = session.SlotDataModel?.Options;
            var model = options?.DifficultyModel ?? string.Empty;
            var allowForced = ApDifficultyForcedPolicy.Allow(
                GameGate.IsSafeForApState,
                model,
                GameGate.IsNewSave == true,
                ApItemApplier.LedgerLoaded);
            LogForcedWait(model, allowForced);
            var advancedUnlocked = ApItemApplier.AdvancedModeUnlocked;
            var normalUnlocked = ApItemApplier.NormalModeUnlocked;
            var starting = options?.StartingMinimumEntropy ?? 100;
            var step = options?.ProgressiveEntropyStep ?? 10;
            var regulatorMax = options?.ProgressiveEntropyItems ?? 10;
            if (!string.IsNullOrEmpty(session.Seed))
            {
                _lastDifficultyModel = model;
                _lastDifficultyModelSeed = session.Seed;
                _lastModeLadder = options?.IsModeLadder == true;
                _lastStartingMinimumEntropy = starting;
                _lastEntropyStep = step;
                _lastRegulatorMax = regulatorMax;
            }

            return new ApDifficultyPlan(
                true,
                session.Seed ?? string.Empty,
                session.Team,
                session.Slot,
                session.SlotName ?? string.Empty,
                model,
                allowForced,
                regulators,
                _lastModeLadder,
                advancedUnlocked,
                normalUnlocked,
                starting,
                step,
                regulatorMax);
        }

        var seed = ApMode.IsPendingSeed ? string.Empty : ApMode.Seed;
        var sameSeed = !string.IsNullOrEmpty(seed)
                       && !string.IsNullOrEmpty(_lastDifficultyModelSeed)
                       && string.Equals(seed, _lastDifficultyModelSeed, StringComparison.Ordinal);
        var cached = sameSeed ? _lastDifficultyModel : string.Empty;
        var cachedLadder = sameSeed && _lastModeLadder;
        var cachedAllowForced = ApDifficultyForcedPolicy.Allow(
            GameGate.IsSafeForApState,
            cached,
            GameGate.IsNewSave == true,
            ApItemApplier.LedgerLoaded);
        LogForcedWait(cached, cachedAllowForced);
        return new ApDifficultyPlan(
            true, seed, -1, -1, string.Empty, cached, cachedAllowForced, regulators,
            cachedLadder, ApItemApplier.AdvancedModeUnlocked,
            ApItemApplier.NormalModeUnlocked,
            sameSeed ? _lastStartingMinimumEntropy : 100,
            sameSeed ? _lastEntropyStep : 10,
            sameSeed ? _lastRegulatorMax : 10);
    }

    /// <summary>
    /// #185: one rate-limited line while an existing progressive save waits for the item
    /// ledger before the forced Entropy path is armed.
    /// </summary>
    private static void LogForcedWait(string? model, bool allowForced)
    {
        if (allowForced
            || !string.Equals(model, "progressive_entropy", StringComparison.Ordinal)
            || GameGate.IsNewSave == true
            || ApItemApplier.LedgerLoaded)
        {
            return;
        }

        ApLog.RateLimited(
            "difficulty-ledger-wait",
            TimeSpan.FromSeconds(30),
            "Difficulty",
            "waiting for the item ledger before the progressive Entropy preset " +
            "(model=progressive_entropy)");
    }
}
