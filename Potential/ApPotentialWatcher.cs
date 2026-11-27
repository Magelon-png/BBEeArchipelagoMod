using System;
using System.Collections.Generic;
using System.Linq;
using BbEeArchipelagoMod.Config;
using BbEeArchipelagoMod.Items;
using BbEeArchipelagoMod.Runtime;

namespace BbEeArchipelagoMod.Potential;

/// <summary>
/// 1 Hz watcher for the V1 potential-line gate (#76). It pushes the ledger-owned
/// <c>actorId → orderId</c> set into <c>js/bbee_potential.js</c>. There is no location
/// sender: potential lines are useful items, not checks.
/// </summary>
public sealed class ApPotentialWatcher : WatcherBase
{
    private string _lastPlanSignature = string.Empty;

    public ApPotentialWatcher()
        : base("potential", 1.0)
    {
    }

    public static ApPotentialSnapshot? LastSnapshot { get; private set; }

    public static string Describe()
    {
        var snapshot = LastSnapshot;
        return snapshot == null ? "state=unavailable" : snapshot.Describe();
    }

    protected override void OnSaveLoadedCore(bool isNew)
    {
        _lastPlanSignature = string.Empty;
        LastSnapshot = null;
    }

    protected override void OnSaveUnloadedCore()
    {
        _lastPlanSignature = string.Empty;
        LastSnapshot = null;
    }

    protected override void OnPoll()
    {
        if (!ApJsBridge.IsReady)
            return;

        if (!ApMode.Enabled)
        {
            LastSnapshot = null;
            SyncPlan(enabled: false, Array.Empty<ApPotentialLine>());
            return;
        }

        if (!GameGate.IsSaveLoaded || !ApItemApplier.LedgerLoaded)
            return;

        var lines = ApItemApplier.PotentialLines
            .Where(line => line.ActorId > 0 && line.OrderId > 0)
            .Select(line => new ApPotentialLine(line.ActorId, line.OrderId))
            .OrderBy(line => line.ActorId)
            .ThenBy(line => line.OrderId)
            .ToArray();

        if (!SyncPlan(enabled: true, lines))
            return;

        LastSnapshot = ApPotentialBridge.State();
    }

    private bool SyncPlan(bool enabled, IReadOnlyCollection<ApPotentialLine> lines)
    {
        var signature = ApPotentialPolicy.PlanSignature(enabled, lines);
        if (string.Equals(signature, _lastPlanSignature, StringComparison.Ordinal))
            return enabled;

        if (!ApPotentialBridge.Arm(enabled, enabled ? lines : Array.Empty<ApPotentialLine>()))
        {
            ApLog.RateLimited(
                "potential-arm",
                TimeSpan.FromSeconds(10),
                "Potential",
                "potential module is not ready to arm; retrying");
            return false;
        }

        _lastPlanSignature = signature;
        ApLog.Info(
            "Potential",
            enabled
                ? $"potential lines armed raw={lines.Count}"
                : "potential lines disarmed (Archipelago inactive)");
        return enabled;
    }
}
