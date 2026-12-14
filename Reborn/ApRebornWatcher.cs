using System;
using BbEeArchipelagoMod.Config;
using BbEeArchipelagoMod.Items;
using BbEeArchipelagoMod.Runtime;

namespace BbEeArchipelagoMod.Reborn;

/// <summary>
/// 1 Hz owner of the Escape death grant (#162). It arms <c>js/bbee_reborn.js</c> with the
/// permanent received copy count; the module grants the count at every individual Mind
/// Training session start. This class never mutates the game and never sends an AP packet.
///
/// The arm signature includes the count, so a copy received mid-run re-arms the module and
/// applies at the next room (the seam sets, never adds).
/// </summary>
public sealed class ApRebornWatcher : WatcherBase
{
    private const string LogCategory = "Reborn";

    private string _lastArmSignature = string.Empty;
    private int _lastGrants = -1;
    private int _lastErrors = -1;
    private static ApRebornWatcher? Sentinel { get; set; }

    public ApRebornWatcher()
        : base("reborn", 1.0)
    {
        Sentinel = this;
    }

    public static ApRebornSnapshot? LastSnapshot { get; private set; }

    public static string Describe()
    {
        var snapshot = LastSnapshot;
        return snapshot == null ? "state=unavailable" : snapshot.Describe();
    }

    protected override void OnSaveUnloadedCore()
    {
        _lastArmSignature = string.Empty;
        _lastGrants = -1;
        _lastErrors = -1;
        LastSnapshot = null;
    }

    protected override void OnPoll()
    {
        if (!ApJsBridge.IsReady)
            return;

        if (!ApMode.Enabled)
        {
            SyncArm(false, 0);
            if (LastSnapshot == null)
                LastSnapshot = ApRebornBridge.State();
            return;
        }

        // The permanent count lives in the save ledger; wait for it so a pending adoption
        // never applies AP state to a foreign save (#90).
        if (!GameGate.IsSaveLoaded || !ApItemApplier.LedgerLoaded)
        {
            LastSnapshot = ApRebornBridge.State() ?? LastSnapshot;
            return;
        }

        var lives = ApItemApplier.RebornLives;
        var scope = $"{GameGate.SaveSlot}|{lives}";
        if (!SyncArm(true, lives, scope))
            return;

        var snapshot = ApRebornBridge.State() ?? LastSnapshot;
        if (snapshot == null)
            return;

        LastSnapshot = snapshot;

        if (snapshot.Grants != _lastGrants)
        {
            _lastGrants = snapshot.Grants;
            ApLog.Info(
                LogCategory,
                $"reborn session grant lives={snapshot.Lives} grants={snapshot.Grants} " +
                $"rooms={snapshot.Rooms} fes={snapshot.LastFes} player={snapshot.LastPlayer}");
        }

        if (snapshot.Errors != _lastErrors)
        {
            _lastErrors = snapshot.Errors;
            if (snapshot.Errors > 0)
            {
                ApLog.RateLimited(
                    "reborn-errors",
                    TimeSpan.FromSeconds(10),
                    LogCategory,
                    $"reborn grant reported {snapshot.Errors} error(s): {snapshot.LastError}");
            }
        }
    }

    private bool SyncArm(bool enabled, int lives, string? scope = null)
    {
        var signature = enabled ? $"1|{lives}" : "0";
        if (string.Equals(signature, _lastArmSignature, StringComparison.Ordinal))
            return enabled;

        if (!ApRebornBridge.Arm(enabled, scope ?? string.Empty, lives, out var detail))
        {
            ApLog.RateLimited(
                "reborn-arm",
                TimeSpan.FromSeconds(10),
                LogCategory,
                $"reborn module is not ready to arm; retrying: {detail}");
            return false;
        }

        _lastArmSignature = signature;
        ApLog.Info(
            LogCategory,
            enabled
                ? $"reborn grant armed lives={lives}"
                : "reborn grant disarmed (Archipelago inactive)");
        return enabled;
    }
}
