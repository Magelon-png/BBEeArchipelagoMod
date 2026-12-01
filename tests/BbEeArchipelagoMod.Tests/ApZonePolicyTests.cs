using System;
using System.Linq;
using BbEeArchipelagoMod.Items;
using BbEeArchipelagoMod.Potential;
using BbEeArchipelagoMod.Zones;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace BbEeArchipelagoMod.Tests;

[TestClass]
public sealed class ApZonePolicyTests
{
    [TestMethod]
    public void CatalogHasSixZonesForSeventeenActors()
    {
        Assert.AreEqual(17, ApZoneCatalog.ActorIds.Count);
        CollectionAssert.AreEquivalent(
            ApPotentialCatalog.ActorIds.ToArray(),
            ApZoneCatalog.ActorIds.ToArray());

        var keys = ApZoneCatalog.LocationKeys().ToArray();
        Assert.AreEqual(102, keys.Length);
        Assert.AreEqual(102, keys.Distinct(StringComparer.Ordinal).Count());
        CollectionAssert.Contains(keys, "bbee_100101_zone_1");
        CollectionAssert.Contains(keys, "bbee_103801_zone_6");
    }

    [TestMethod]
    public void LocationKeyFormatAndKnownKeys()
    {
        Assert.AreEqual("bbee_100101_zone_1", ApZoneCatalog.LocationKey(100101, 1));
        Assert.IsTrue(ApZoneCatalog.IsKnownLocationKey("bbee_100201_zone_6"));
        Assert.IsFalse(ApZoneCatalog.IsKnownLocationKey("bbee_100201_zone_7"));
        Assert.IsFalse(ApZoneCatalog.IsKnownLocationKey("bbee_999999_zone_1"));
        Assert.IsFalse(ApZoneCatalog.IsKnownLocationKey(""));
        Assert.IsFalse(ApZoneCatalog.IsKnownLocationKey(null));
    }

    [TestMethod]
    public void ZoneOneIsAlwaysFree()
    {
        Assert.IsTrue(ApZonePolicy.IsZoneUnlocked(1, Array.Empty<int>()));
        Assert.IsTrue(ApZonePolicy.IsZoneUnlocked(1, new[] { 2 }));
        Assert.IsFalse(ApZonePolicy.IsZoneUnlocked(2, Array.Empty<int>()));
        Assert.IsTrue(ApZonePolicy.IsZoneUnlocked(2, new[] { 2, 3 }));
        Assert.IsFalse(ApZonePolicy.IsZoneUnlocked(0, Array.Empty<int>()));
        Assert.IsFalse(ApZonePolicy.IsZoneUnlocked(7, new[] { 7 }));
    }

    [TestMethod]
    public void TransitionNeedsTheNextZonesItem()
    {
        Assert.AreEqual(
            ApZoneTransitionDecision.Locked,
            ApZonePolicy.EvaluateTransition(1, 4, Array.Empty<int>()));
        Assert.AreEqual(
            ApZoneTransitionDecision.Allow,
            ApZonePolicy.EvaluateTransition(1, 4, new[] { 2 }));
        Assert.AreEqual(
            ApZoneTransitionDecision.Locked,
            ApZonePolicy.EvaluateTransition(3, 4, Array.Empty<int>()));
        Assert.AreEqual(
            ApZoneTransitionDecision.Allow,
            ApZonePolicy.EvaluateTransition(3, 4, new[] { 4 }));
    }

    [TestMethod]
    public void NormalFinalPhaseIsAClearAndDoesNotNeedZoneFive()
    {
        Assert.AreEqual(
            ApZoneTransitionDecision.Clear,
            ApZonePolicy.EvaluateTransition(4, 4, Array.Empty<int>()));
        Assert.AreEqual(
            ApZoneTransitionDecision.Clear,
            ApZonePolicy.EvaluateTransition(4, 4, new[] { 2, 3, 4 }));
    }

    [TestMethod]
    public void MasterNeedsZoneFiveButFinishingFiveIsAClear()
    {
        Assert.AreEqual(
            ApZoneTransitionDecision.Locked,
            ApZonePolicy.EvaluateTransition(4, 5, new[] { 2, 3, 4 }));
        Assert.AreEqual(
            ApZoneTransitionDecision.Allow,
            ApZonePolicy.EvaluateTransition(4, 5, new[] { 2, 3, 4, 5 }));
        Assert.AreEqual(
            ApZoneTransitionDecision.Clear,
            ApZonePolicy.EvaluateTransition(5, 5, new[] { 2, 3, 4, 5 }));
    }

    [TestMethod]
    public void ExtremeNeedsZonesFiveAndSix()
    {
        Assert.AreEqual(
            ApZoneTransitionDecision.Locked,
            ApZonePolicy.EvaluateTransition(5, 6, new[] { 2, 3, 4, 5 }));
        Assert.AreEqual(
            ApZoneTransitionDecision.Allow,
            ApZonePolicy.EvaluateTransition(5, 6, new[] { 2, 3, 4, 5, 6 }));
        Assert.AreEqual(
            ApZoneTransitionDecision.Clear,
            ApZonePolicy.EvaluateTransition(6, 6, new[] { 2, 3, 4, 5, 6 }));
    }

    [TestMethod]
    public void SequenceDoesNotBypassTheFirstMissingZone()
    {
        // Zone 4 without zone 3: zone 2 is enterable, but finishing zone 2 ends the run
        // at the zone-3 transition; zone 4 is never reached.
        var unlocked = new[] { 2, 4 };
        Assert.AreEqual(
            ApZoneTransitionDecision.Allow,
            ApZonePolicy.EvaluateTransition(1, 4, unlocked));
        Assert.AreEqual(
            ApZoneTransitionDecision.Locked,
            ApZonePolicy.EvaluateTransition(2, 4, unlocked));
    }

    [TestMethod]
    public void UnknownRunFactsNeverForceALoss()
    {
        Assert.AreEqual(
            ApZoneTransitionDecision.Allow,
            ApZonePolicy.EvaluateTransition(0, 4, Array.Empty<int>()));
        Assert.AreEqual(
            ApZoneTransitionDecision.Allow,
            ApZonePolicy.EvaluateTransition(1, 0, Array.Empty<int>()));
    }

    [TestMethod]
    public void RestoreGateUsesTheCurrentZoneAndNeverTheSave()
    {
        Assert.AreEqual(
            ApZoneRestoreDecision.Allow,
            ApZonePolicy.EvaluateRestore(1, Array.Empty<int>()));
        Assert.AreEqual(
            ApZoneRestoreDecision.Locked,
            ApZonePolicy.EvaluateRestore(2, Array.Empty<int>()));
        Assert.AreEqual(
            ApZoneRestoreDecision.Locked,
            ApZonePolicy.EvaluateRestore(3, new[] { 2 }));
        Assert.AreEqual(
            ApZoneRestoreDecision.Allow,
            ApZonePolicy.EvaluateRestore(3, new[] { 2, 3 }));
        Assert.AreEqual(
            ApZoneRestoreDecision.Allow,
            ApZonePolicy.EvaluateRestore(0, Array.Empty<int>()));
    }

    [TestMethod]
    public void ZoneSetIsNormalizedAndOrdered()
    {
        CollectionAssert.AreEqual(
            new[] { 2, 3, 6 },
            ApZonePolicy.Normalize(new[] { 6, 1, 3, 2, 3, 9 }).ToArray());
        Assert.AreEqual(0, ApZonePolicy.Normalize(null).Count);
        Assert.AreEqual(0, ApZonePolicy.Normalize(new[] { 1, 9 }).Count);
    }

    [TestMethod]
    public void EmptyEnabledSignatureIsNotTheEmptyString()
    {
        // Regression from #76: an empty enabled plan used to produce "", matching the
        // watcher's initial signature and skipping the arm call.
        var signature = ApZonePolicy.PlanSignature(true, Array.Empty<int>());
        Assert.AreEqual("zones:", signature);
        Assert.AreNotEqual(string.Empty, signature);
        Assert.AreEqual("disabled", ApZonePolicy.PlanSignature(false, Array.Empty<int>()));
    }

    [TestMethod]
    public void PlanSignatureIsDeterministicAndOrdered()
    {
        Assert.AreEqual(
            ApZonePolicy.PlanSignature(true, new[] { 3, 2 }),
            ApZonePolicy.PlanSignature(true, new[] { 2, 3, 3 }));
        Assert.AreEqual("zones:2,3,4,5,6", ApZonePolicy.PlanSignature(true, new[] { 5, 4, 3, 2, 6 }));
    }

    [TestMethod]
    public void ProgressiveCopyCountDerivesTheContiguousZoneChain()
    {
        var ledger = new ApItemLedger();
        Assert.AreEqual(0, ledger.ZoneAccess.Count, "0 copies unlock no zone above 1");

        for (var copies = 1; copies <= ApItemLedger.ProgressiveZoneAccessCap; copies++)
        {
            ledger.ProgressiveZoneAccess = copies;
            CollectionAssert.AreEqual(
                Enumerable.Range(2, copies).ToArray(),
                ledger.ZoneAccess.ToArray(),
                $"{copies} copies must unlock zones 2..{copies + 1}");
        }

        ledger.ProgressiveZoneAccess = ApItemLedger.ProgressiveZoneAccessCap + 3;
        Assert.AreEqual(
            ApItemLedger.ProgressiveZoneAccessCap,
            ledger.ZoneAccess.Count,
            "the derived chain clamps to the catalog cap");
    }

    [TestMethod]
    public void HandlerAcceptsEveryCatalogCopyCountWithoutMutatingTheLedger()
    {
        var handler = new ApZoneAccessItemHandler();
        for (var copies = 0; copies <= ApItemLedger.ProgressiveZoneAccessCap; copies++)
        {
            var ledger = new ApItemLedger { ProgressiveZoneAccess = copies };
            var result = handler.Apply(ProgressiveContext(ledger));
            Assert.AreEqual(ApItemApplyStatus.Applied, result.Status);
            Assert.IsFalse(result.Refresh);
            Assert.AreEqual(copies, ledger.ProgressiveZoneAccess);
        }
    }

    [TestMethod]
    public void HandlerRejectsACopyCountOutsideTheCatalog()
    {
        var handler = new ApZoneAccessItemHandler();
        var over = new ApItemLedger
        {
            ProgressiveZoneAccess = ApItemLedger.ProgressiveZoneAccessCap + 1
        };

        Assert.AreEqual(
            ApItemApplyStatus.Reject,
            handler.Apply(ProgressiveContext(over)).Status);
    }

    private static ApItemContext ProgressiveContext(ApItemLedger ledger)
    {
        var key = new ApItemKey(
            "bbee_item_progressive_zone_access",
            ApItemFamily.ProgressiveZoneAccess,
            0,
            0,
            0,
            0,
            string.Empty,
            string.Empty);
        return new ApItemContext(
            new ApItemRecord(6206006, 1, 1, 0),
            key,
            0,
            ledger,
            "Progressive Zone Access");
    }
}
