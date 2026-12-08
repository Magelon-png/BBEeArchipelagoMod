using System;
using BbEeArchipelagoMod.Config;
using BbEeArchipelagoMod.Runtime;

namespace BbEeArchipelagoMod.Colours;

/// <summary>
/// 1 Hz owner of the non-DLC character-colour grant (#176). It arms
/// <c>js/bbee_colours.js</c> when a slot is configured, runs the idempotent post-login
/// ensure pass when a save is loaded, and exposes the module diagnostics in F1.
///
/// The game-table read, the non-DLC filter and the native grant are JavaScript. This
/// class never mutates the game and never sends an AP packet; colours are not AP state.
/// </summary>
public sealed class ApColoursWatcher : WatcherBase
{
    private const string LogCategory = "Colours";

    private string _lastArmSignature = string.Empty;
    private int _lastGranted = -1;
    private int _lastErrors = -1;
    private static ApColoursWatcher? Sentinel { get; set; }

    public ApColoursWatcher()
        : base("colours", 1.0)
    {
        Sentinel = this;
    }

    public static ApColoursSnapshot? LastSnapshot { get; private set; }

    public static string Describe()
    {
        var snapshot = LastSnapshot;
        return snapshot == null ? "state=unavailable" : snapshot.Describe();
    }

    protected override void OnSaveUnloadedCore()
    {
        // The JS module keeps its own counters; only the C# arming memo is scoped to a
        // save so a reload re-reads the snapshot.
        _lastGranted = -1;
        _lastErrors = -1;
        LastSnapshot = null;
    }

    protected override void OnPoll()
    {
        if (!ApJsBridge.IsReady)
            return;

        if (!ApMode.Enabled)
        {
            // Keep one diagnostic snapshot while AP is disabled so F1 shows the module
            // as installed-but-inert on a vanilla save.
            SyncArm(false);
            if (LastSnapshot == null)
            {
                LastSnapshot = ApColoursBridge.Snapshot();
            }

            return;
        }

        if (!SyncArm(true))
            return;

        if (!GameGate.IsSaveLoaded)
        {
            LastSnapshot = ApColoursBridge.Snapshot() ?? LastSnapshot;
            return;
        }

        // The module self-guards on save/owned-actor changes; a second call in the same
        // scope is a cheap no-op. It covers a login that ran before the JS install and a
        // character acquired later in the same session.
        var outcome = ApColoursBridge.Ensure();
        var snapshot = ApColoursBridge.Snapshot() ?? LastSnapshot;
        if (snapshot == null)
            return;

        LastSnapshot = snapshot;

        if (snapshot.Granted != _lastGranted)
        {
            _lastGranted = snapshot.Granted;
            ApLog.Info(
                LogCategory,
                $"non-DLC colours granted={snapshot.Granted} owned={snapshot.Owned}/{snapshot.Grantable} " +
                $"total={snapshot.Total} skippedDlc={snapshot.SkippedDlc} " +
                $"skippedPlatform={snapshot.SkippedPlatform} " +
                $"skippedActor={snapshot.SkippedActor} skippedGate={snapshot.SkippedGate}");
        }

        if (snapshot.Errors != _lastErrors)
        {
            _lastErrors = snapshot.Errors;
            if (snapshot.Errors > 0)
            {
                ApLog.RateLimited(
                    "colours-errors",
                    TimeSpan.FromSeconds(10),
                    LogCategory,
                    $"colour ensure reported {snapshot.Errors} error(s): {snapshot.LastError}");
            }
        }

        if (!outcome.Ok && outcome.Reason.Length > 0)
        {
            ApLog.RateLimited(
                "colours-ensure",
                TimeSpan.FromSeconds(30),
                LogCategory,
                $"colour ensure deferred ({outcome.Decision}): {outcome.Reason}");
        }
    }

    private bool SyncArm(bool enabled)
    {
        var signature = enabled ? "1" : "0";
        if (string.Equals(signature, _lastArmSignature, StringComparison.Ordinal))
            return enabled;

        if (!ApColoursBridge.Arm(enabled, out var detail))
        {
            ApLog.RateLimited(
                "colours-arm",
                TimeSpan.FromSeconds(10),
                LogCategory,
                $"colour module is not ready to arm; retrying: {detail}");
            return false;
        }

        _lastArmSignature = signature;
        ApLog.Info(
            LogCategory,
            enabled
                ? "non-DLC colour grant armed (durable rows only, owned actors)"
                : "non-DLC colour grant disarmed (Archipelago inactive)");
        return enabled;
    }
}
