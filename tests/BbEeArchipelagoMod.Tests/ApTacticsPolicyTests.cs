using System;
using System.Collections.Generic;
using System.Linq;
using BbEeArchipelagoMod.Tactics;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace BbEeArchipelagoMod.Tests;

[TestClass]
public sealed class ApTacticsPolicyTests
{
    [TestMethod]
    public void CatalogHasTenFixedThresholds()
    {
        Assert.AreEqual(10, ApTacticsCatalog.Thresholds.Count);
        Assert.AreEqual(15, ApTacticsCatalog.FirstThreshold);
        Assert.AreEqual(150, ApTacticsCatalog.LastThreshold);
        Assert.AreEqual(15, ApTacticsCatalog.ThresholdStep);

        for (var index = 0; index < ApTacticsCatalog.Thresholds.Count; index++)
        {
            Assert.AreEqual(
                (index + 1) * ApTacticsCatalog.ThresholdStep,
                ApTacticsCatalog.Thresholds[index]);
        }

        CollectionAssert.AreEqual(
            new[] { 15, 30, 45, 60, 75, 90, 105, 120, 135, 150 },
            ApTacticsCatalog.Thresholds.ToArray());
    }

    [TestMethod]
    public void EveryLocationKeyIsStableAndUnique()
    {
        var keys = ApTacticsCatalog.LocationKeys().ToArray();

        Assert.AreEqual(10, keys.Length);
        Assert.AreEqual(keys.Length, keys.Distinct(StringComparer.Ordinal).Count());
        CollectionAssert.Contains(keys, "bbee_tactics_15");
        CollectionAssert.Contains(keys, "bbee_tactics_105");
        CollectionAssert.Contains(keys, "bbee_tactics_150");
    }

    [TestMethod]
    public void KnownLocationKeyFormatIsValidated()
    {
        Assert.IsTrue(ApTacticsCatalog.IsKnownLocationKey("bbee_tactics_15"));
        Assert.IsTrue(ApTacticsCatalog.IsKnownLocationKey("bbee_tactics_150"));
        Assert.IsFalse(ApTacticsCatalog.IsKnownLocationKey("bbee_tactics_16"));
        Assert.IsFalse(ApTacticsCatalog.IsKnownLocationKey("bbee_tactics_165"));
        Assert.IsFalse(ApTacticsCatalog.IsKnownLocationKey("bbee_tactics_0"));
        Assert.IsFalse(ApTacticsCatalog.IsKnownLocationKey("bbee_tactics_all"));
        Assert.IsFalse(ApTacticsCatalog.IsKnownLocationKey("bbee_boss_503301"));
        Assert.IsFalse(ApTacticsCatalog.IsKnownLocationKey(""));
        Assert.IsFalse(ApTacticsCatalog.IsKnownLocationKey(null));
    }

    [TestMethod]
    public void CountValidIgnoresInvalidRowsAndZeroQuality()
    {
        var validIds = new[] { 100, 200, 300, 400 };
        var blessSelect = new Dictionary<int, int>
        {
            [100] = 3, // collected
            [200] = 0, // legacy key, not collected
            [300] = -1, // malformed/legacy, not collected
            [400] = 4, // collected
            [999] = 4  // not in the live valid set (invalid row), never counts
        };

        Assert.AreEqual(2, ApTacticsPolicy.CountValid(validIds, blessSelect));
    }

    [TestMethod]
    public void CountValidDeduplicatesTheValidIdList()
    {
        var validIds = new[] { 100, 100, 200 };
        var blessSelect = new Dictionary<int, int>
        {
            [100] = 1,
            [200] = 2
        };

        Assert.AreEqual(2, ApTacticsPolicy.CountValid(validIds, blessSelect));
    }

    [TestMethod]
    public void CountValidHandlesMissingInputs()
    {
        Assert.AreEqual(0, ApTacticsPolicy.CountValid(null, null));
        Assert.AreEqual(
            0,
            ApTacticsPolicy.CountValid(Array.Empty<int>(), new Dictionary<int, int>()));
        Assert.AreEqual(
            0,
            ApTacticsPolicy.CountValid(new[] { 100 }, null));
    }

    [TestMethod]
    public void ARepeatedTacticDoesNotChangeTheCount()
    {
        var validIds = new[] { 100, 200, 300 };
        var before = new Dictionary<int, int>
        {
            [100] = 1,
            [200] = 2,
            [300] = 0
        };
        var after = new Dictionary<int, int>
        {
            [100] = 4, // same tactic at a higher quality
            [200] = 2, // duplicate selection
            [300] = 0
        };

        Assert.AreEqual(2, ApTacticsPolicy.CountValid(validIds, before));
        Assert.AreEqual(2, ApTacticsPolicy.CountValid(validIds, after));
    }

    [TestMethod]
    public void ThresholdsCrossedFollowTheFixedPrefix()
    {
        CollectionAssert.AreEqual(Array.Empty<int>(), ApTacticsPolicy.ThresholdsCrossed(0).ToArray());
        CollectionAssert.AreEqual(Array.Empty<int>(), ApTacticsPolicy.ThresholdsCrossed(14).ToArray());

        CollectionAssert.AreEqual(new[] { 15 }, ApTacticsPolicy.ThresholdsCrossed(15).ToArray());
        CollectionAssert.AreEqual(new[] { 15 }, ApTacticsPolicy.ThresholdsCrossed(29).ToArray());
        CollectionAssert.AreEqual(
            new[] { 15, 30, 45 },
            ApTacticsPolicy.ThresholdsCrossed(50).ToArray());

        // A new tactic at 51 sends nothing until 60; 60 sends the next threshold.
        CollectionAssert.AreEqual(
            new[] { 15, 30, 45 },
            ApTacticsPolicy.ThresholdsCrossed(51).ToArray());
        CollectionAssert.AreEqual(
            new[] { 15, 30, 45, 60 },
            ApTacticsPolicy.ThresholdsCrossed(60).ToArray());

        CollectionAssert.AreEqual(
            new[] { 15, 30, 45, 60, 75, 90, 105, 120 },
            ApTacticsPolicy.ThresholdsCrossed(121).ToArray());
        CollectionAssert.AreEqual(
            new[] { 15, 30, 45, 60, 75, 90, 105, 120 },
            ApTacticsPolicy.ThresholdsCrossed(134).ToArray());
        CollectionAssert.AreEqual(
            new[] { 15, 30, 45, 60, 75, 90, 105, 120, 135 },
            ApTacticsPolicy.ThresholdsCrossed(135).ToArray());
    }

    [TestMethod]
    public void NoCheckFiresAboveOneHundredFifty()
    {
        var at150 = ApTacticsPolicy.ThresholdsCrossed(150).ToArray();
        var above = ApTacticsPolicy.ThresholdsCrossed(297).ToArray();

        Assert.AreEqual(10, at150.Length);
        CollectionAssert.AreEqual(at150, above);
        Assert.AreEqual(150, above[^1]);
    }

    [TestMethod]
    public void EnabledPlanSignatureNeverCollapsesToEmpty()
    {
        var enabled = ApTacticsPolicy.PlanSignature(true);

        Assert.AreNotEqual(string.Empty, enabled);
        Assert.AreNotEqual("disabled", enabled);
        Assert.IsTrue(enabled.StartsWith("tactics:", StringComparison.Ordinal));
        Assert.IsTrue(enabled.Contains("15", StringComparison.Ordinal));
        Assert.IsTrue(enabled.Contains("150", StringComparison.Ordinal));
        Assert.AreEqual("disabled", ApTacticsPolicy.PlanSignature(false));
    }
}
