using System;
using System.Collections.Generic;
using System.Linq;
using BbEeArchipelagoMod.Config;
using BbEeArchipelagoMod.Items;
using BbEeArchipelagoMod.Runtime;

namespace BbEeArchipelagoMod.Traps;

/// <summary>
/// 1 Hz scheduler for the V1 trap module (#79). It pushes the catalog and the
/// ledger-owned pending/active trap state into <c>js/bbee_traps.js</c>; the room-finish
/// and stage-init hooks do the mutation and commit the resulting state synchronously.
/// There is no location sender: traps are effect items.
/// </summary>
public sealed class ApTrapsWatcher : WatcherBase
{
    private string _lastPlanSignature = string.Empty;
    private string _lastInvalidIds = string.Empty;

    public ApTrapsWatcher()
        : base("traps", 1.0)
    {
    }

    public static ApTrapsSnapshot? LastSnapshot { get; private set; }

    /// <summary>
    /// Main-thread delivery of a trap state event. The JS module owns the live model
    /// mutation; C# owns the ledger, so the state is committed here in the same drain as
    /// the room-finish edge. The next applier tick saves it through <c>items.commit</c>.
    /// </summary>
    public static void HandleEvent(ApEvent apEvent)
    {
        if (apEvent == null
            || apEvent.Type != ApEventType.TrapState
            || string.IsNullOrEmpty(apEvent.Json))
        {
            return;
        }

        if (!ApItemApplier.ApplyTrapState(apEvent.Json, out var error))
        {
            ApLog.RateLimited(
                "traps-state-event",
                TimeSpan.FromSeconds(10),
                "Traps",
                $"trap state was not committed: {error}");
        }
    }

    public static string Describe()
    {
        var snapshot = LastSnapshot;
        var catalog = ApTrapCatalogRuntime.Current;
        var state = snapshot == null ? "state=unavailable" : snapshot.Describe();
        var catalogText = catalog == null
            ? $"catalogUnavailable=({ApTrapCatalogRuntime.LastError})"
            : $"catalog={catalog.Traps.Count}";
        return $"{state} {catalogText}";
    }

    protected override void OnSaveLoadedCore(bool isNew)
    {
        _lastPlanSignature = string.Empty;
        _lastInvalidIds = string.Empty;
        LastSnapshot = null;
    }

    protected override void OnSaveUnloadedCore()
    {
        _lastPlanSignature = string.Empty;
        _lastInvalidIds = string.Empty;
        LastSnapshot = null;
    }

    protected override void OnPoll()
    {
        if (!ApJsBridge.IsReady)
            return;

        if (!ApMode.Enabled)
        {
            LastSnapshot = null;
            SyncPlan(enabled: false, string.Empty, null, Array.Empty<ApLedgerTrap>(), Array.Empty<ApLedgerTrap>(), 0, string.Empty);
            return;
        }

        if (!GameGate.IsSaveLoaded || !ApItemApplier.LedgerLoaded)
            return;

        var catalog = ApTrapCatalogRuntime.EnsureLoaded();
        if (catalog == null)
            return;

        var pending = ApItemApplier.PendingTraps.ToArray();
        var active = ApItemApplier.ActiveTraps.ToArray();
        var roomCounter = ApItemApplier.TrapRoomCounter;
        var roomKey = ApItemApplier.TrapRoomKey;
        var scope = $"{ApMode.Seed}|{GameGate.SaveSlot}|{GameGate.SaveGeneration}";

        if (!SyncPlan(enabled: true, scope, catalog, pending, active, roomCounter, roomKey))
            return;

        LastSnapshot = ApTrapsBridge.State();
        var invalidIds = LastSnapshot?.InvalidIds ?? string.Empty;
        if (!string.Equals(invalidIds, _lastInvalidIds, StringComparison.Ordinal))
        {
            _lastInvalidIds = invalidIds;
            if (invalidIds.Length > 0)
            {
                ApLog.Warn(
                    "Traps",
                    $"trap catalog entries skipped by the live table/localization check: {invalidIds}");
            }
        }
    }

    private bool SyncPlan(
        bool enabled,
        string scope,
        ApTrapCatalog? catalog,
        IReadOnlyList<ApLedgerTrap> pending,
        IReadOnlyList<ApLedgerTrap> active,
        int roomCounter,
        string roomKey)
    {
        var pendingModels = pending
            .Select(trap => new ApTrapPending
            {
                StreamIndex = trap.StreamIndex,
                TrapId = trap.TrapId,
                Tier = trap.Tier
            })
            .ToArray();
        var activeModels = active
            .Select(trap => new ApTrapActive
            {
                StreamIndex = trap.StreamIndex,
                TrapId = trap.TrapId,
                Tier = trap.Tier,
                BuffId = trap.BuffId ?? 0,
                ExpiresAt = trap.ExpiresAt ?? 0,
                Severity = trap.Severity ?? 0,
                Display = trap.Display
            })
            .ToArray();

        var signature = ApTrapPolicy.PlanSignature(enabled, roomCounter, roomKey, pendingModels, activeModels);
        if (string.Equals(signature, _lastPlanSignature, StringComparison.Ordinal))
            return enabled;

        if (!ApTrapsBridge.Arm(
                enabled,
                enabled ? scope : string.Empty,
                enabled ? catalog : null,
                enabled ? pending : Array.Empty<ApLedgerTrap>(),
                enabled ? active : Array.Empty<ApLedgerTrap>(),
                enabled ? roomCounter : 0,
                enabled ? roomKey : string.Empty))
        {
            ApLog.RateLimited(
                "traps-arm",
                TimeSpan.FromSeconds(10),
                "Traps",
                "the traps module is not ready to arm; retrying");
            return false;
        }

        _lastPlanSignature = signature;
        ApLog.Info(
            "Traps",
            enabled
                ? $"traps armed catalog={catalog?.Traps.Count ?? 0} pending={pending.Count} " +
                  $"active={active.Count} roomCounter={roomCounter}"
                : "traps disarmed (Archipelago inactive)");
        return enabled;
    }
}
