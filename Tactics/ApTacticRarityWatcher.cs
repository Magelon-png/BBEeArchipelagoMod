using System;
using BbEeArchipelagoMod.Config;
using BbEeArchipelagoMod.Items;
using BbEeArchipelagoMod.Runtime;

namespace BbEeArchipelagoMod.Tactics;

/// <summary>
/// 1 Hz owner of the progressive Tactic Rarity override (#163). It arms
/// <c>js/bbee_tactic_rarity.js</c> with the received copy count and the derived floor
/// (<c>min(4, copies + 1)</c>); the module raises every selectable card of the next
/// <c>PreferedBless</c> offer. This class never mutates the game and never sends an AP
/// packet.
/// </summary>
public sealed class ApTacticRarityWatcher : WatcherBase
{
    private const string LogCategory = "TacticRarity";

    private string _lastArmSignature = string.Empty;
    private int _lastRaisedCards = -1;
    private int _lastErrors = -1;
    private static ApTacticRarityWatcher? Sentinel { get; set; }

    public ApTacticRarityWatcher()
        : base("tactic_rarity", 1.0)
    {
        Sentinel = this;
    }

    public static ApTacticRaritySnapshot? LastSnapshot { get; private set; }

    public static string Describe()
    {
        var snapshot = LastSnapshot;
        return snapshot == null ? "state=unavailable" : snapshot.Describe();
    }

    protected override void OnSaveUnloadedCore()
    {
        _lastArmSignature = string.Empty;
        _lastRaisedCards = -1;
        _lastErrors = -1;
        LastSnapshot = null;
    }

    protected override void OnPoll()
    {
        if (!ApJsBridge.IsReady)
            return;

        if (!ApMode.Enabled)
        {
            SyncArm(false, 0, 1);
            if (LastSnapshot == null)
                LastSnapshot = ApTacticRarityBridge.State();
            return;
        }

        if (!GameGate.IsSaveLoaded || !ApItemApplier.LedgerLoaded)
        {
            LastSnapshot = ApTacticRarityBridge.State() ?? LastSnapshot;
            return;
        }

        var copies = ApItemApplier.TacticRarity;
        var floor = ApItemApplier.TacticRarityFloor;
        if (!SyncArm(true, copies, floor))
            return;

        var snapshot = ApTacticRarityBridge.State() ?? LastSnapshot;
        if (snapshot == null)
            return;

        LastSnapshot = snapshot;

        if (snapshot.RaisedCards != _lastRaisedCards)
        {
            _lastRaisedCards = snapshot.RaisedCards;
            ApLog.Info(
                LogCategory,
                $"tactic rarity floor={snapshot.Floor} copies={snapshot.Copies}/3 " +
                $"offers={snapshot.Offers} raisedOffers={snapshot.RaisedOffers} " +
                $"raisedCards={snapshot.RaisedCards} last={snapshot.Last}");
        }

        if (snapshot.Errors != _lastErrors)
        {
            _lastErrors = snapshot.Errors;
            if (snapshot.Errors > 0)
            {
                ApLog.RateLimited(
                    "tactic-rarity-errors",
                    TimeSpan.FromSeconds(10),
                    LogCategory,
                    $"tactic rarity reported {snapshot.Errors} error(s): {snapshot.LastError}");
            }
        }
    }

    private bool SyncArm(bool enabled, int copies, int floor)
    {
        var signature = enabled ? $"1|{copies}|{floor}" : "0";
        if (string.Equals(signature, _lastArmSignature, StringComparison.Ordinal))
            return enabled;

        if (!ApTacticRarityBridge.Arm(enabled, string.Empty, copies, floor, out var detail))
        {
            ApLog.RateLimited(
                "tactic-rarity-arm",
                TimeSpan.FromSeconds(10),
                LogCategory,
                $"tactic-rarity module is not ready to arm; retrying: {detail}");
            return false;
        }

        _lastArmSignature = signature;
        ApLog.Info(
            LogCategory,
            enabled
                ? $"tactic rarity armed floor={floor} copies={copies}/3"
                : "tactic rarity disarmed (Archipelago inactive)");
        return enabled;
    }
}
