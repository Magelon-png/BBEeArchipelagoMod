using System;
using System.Collections.Generic;
using System.Linq;
using BbEeArchipelagoMod.Config;
using BbEeArchipelagoMod.Items;
using BbEeArchipelagoMod.Runtime;

namespace BbEeArchipelagoMod.Fillers;

/// <summary>
/// 1 Hz scheduler for the filler module (#80/#165). It pushes the permanent received
/// counts, the per-item amounts and the AP/Fragmented Mind receipts into
/// <c>js/bbee_filler.js</c> and asks the module to apply them on every safe main-thread
/// tick. The run-start seam grants EP/Repair once per session; in the lobby the tick
/// applies AP/Fragmented Mind.
/// </summary>
public sealed class ApFillerWatcher : WatcherBase
{
    private readonly ApFillerAmounts _amounts = ApFillerAmountsShared.Current;
    private string _lastPlanSignature = string.Empty;
    private bool _armedOnce;

    public ApFillerWatcher()
        : base("fillers", 1.0)
    {
    }

    public static ApFillerSnapshot? LastSnapshot { get; private set; }

    /// <summary>
    /// Main-thread delivery of a <c>FillerState</c> event. The JS module already applied
    /// the game effect; C# removes exactly the reported receipts and lets the next applier
    /// tick save the ledger.
    /// </summary>
    public static void HandleEvent(ApEvent apEvent)
    {
        if (apEvent == null
            || apEvent.Type != ApEventType.FillerState
            || string.IsNullOrEmpty(apEvent.Json))
        {
            return;
        }

        if (!ApItemApplier.ApplyFillerState(apEvent.Json, out var error))
        {
            ApLog.RateLimited(
                "fillers-state-event",
                TimeSpan.FromSeconds(10),
                "Fillers",
                $"filler state was not committed: {error}");
        }
    }

    public static string Describe()
    {
        var snapshot = LastSnapshot;
        return snapshot == null ? "state=unavailable" : snapshot.Describe();
    }

    protected override void OnSaveLoadedCore(bool isNew)
    {
        _lastPlanSignature = string.Empty;
        _armedOnce = false;
        LastSnapshot = null;
    }

    protected override void OnSaveUnloadedCore()
    {
        _lastPlanSignature = string.Empty;
        _armedOnce = false;
        LastSnapshot = null;
    }

    protected override void OnPoll()
    {
        if (!ApJsBridge.IsReady)
            return;

        if (!ApMode.Enabled)
        {
            if (_armedOnce)
            {
                _armedOnce = false;
                _lastPlanSignature = string.Empty;
                ApFillerBridge.Arm(
                    false,
                    string.Empty,
                    _amounts,
                    new ApLedgerFillerReceived(),
                    Array.Empty<ApLedgerFiller>());
            }

            // Keep F1 useful on a vanilla save: the module reports armed=False.
            LastSnapshot = ApFillerBridge.State();
            return;
        }

        if (!GameGate.IsSaveLoaded || !ApItemApplier.LedgerLoaded)
            return;

        var pending = ApItemApplier.PendingFillers.ToArray();
        var received = ApItemApplier.FillerReceived;
        var scope = $"{ApMode.Seed}|{GameGate.SaveSlot}|{GameGate.SaveGeneration}";
        var signature = BuildSignature(scope, received, pending);

        if (!_armedOnce || !string.Equals(signature, _lastPlanSignature, StringComparison.Ordinal))
        {
            if (!ApFillerBridge.Arm(true, scope, _amounts, received, pending))
            {
                // Keep the signature empty so a late module install is retried.
                _lastPlanSignature = string.Empty;
                return;
            }

            _armedOnce = true;
            _lastPlanSignature = signature;
        }

        // The tick is cheap: it applies the lobby AP/Fragmented Mind receipts and retries a
        // session-start grant that could not run at the first room. The module gates both
        // on the live game state. Skip the call when this save has nothing to apply.
        if (pending.Length > 0 || received.ExchangePoints > 0 || received.RepairKits > 0)
        {
            var update = ApFillerBridge.Apply();
            if (update != null && update.Consumed.Count > 0)
            {
                if (!ApItemApplier.ApplyFillerState(update.ToJson(), out var error))
                {
                    ApLog.RateLimited(
                        "fillers-apply-commit",
                        TimeSpan.FromSeconds(10),
                        "Fillers",
                        $"lobby filler consumption was not committed: {error}");
                }
            }
        }

        LastSnapshot = ApFillerBridge.State();
    }

    private static string BuildSignature(
        string scope,
        ApLedgerFillerReceived received,
        IReadOnlyList<ApLedgerFiller> pending)
    {
        var receipts = pending
            .OrderBy(filler => filler.StreamIndex)
            .Select(filler => $"{filler.StreamIndex}:{filler.Kind}");

        return $"{scope}|r{received.ExchangePoints}/{received.RepairKits}|{string.Join(",", receipts)}";
    }
}
