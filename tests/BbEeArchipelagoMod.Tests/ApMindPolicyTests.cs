using System.Linq;
using BbEeArchipelagoMod.Mind;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace BbEeArchipelagoMod.Tests;

[TestClass]
public sealed class ApMindPolicyTests
{
    [TestMethod]
    public void ZeroCopiesHasNoEffectiveLevel()
    {
        Assert.AreEqual(0, ApMindPolicy.EffectiveLevel(rawLevel: 0, copies: 0));
        Assert.AreEqual(0, ApMindPolicy.EffectiveLevel(rawLevel: 52, copies: 0));
        Assert.AreEqual(0, ApMindPolicy.RawLevelMilestones(0).Count);
    }

    [TestMethod]
    public void OneCopyIsCappedAtFiveThenUsesTheRawLevel()
    {
        Assert.AreEqual(3, ApMindPolicy.EffectiveLevel(rawLevel: 3, copies: 1));
        Assert.AreEqual(5, ApMindPolicy.EffectiveLevel(rawLevel: 10, copies: 1));
        CollectionAssert.AreEqual(
            new[] { 1, 2, 3, 4, 5 },
            ApMindPolicy.RawLevelMilestones(5).ToArray());
    }

    [TestMethod]
    public void TwoCopiesCatchUpToTen()
    {
        Assert.AreEqual(10, ApMindPolicy.EffectiveLevel(rawLevel: 10, copies: 2));
        CollectionAssert.AreEqual(
            Enumerable.Range(1, 10).ToArray(),
            ApMindPolicy.RawLevelMilestones(10).ToArray());
    }

    [TestMethod]
    public void TenCopiesReachTheFiftyCapAndNeverFiftyOneOrFiftyTwo()
    {
        Assert.AreEqual(50, ApMindPolicy.EffectiveLevel(rawLevel: 50, copies: 10));
        Assert.AreEqual(50, ApMindPolicy.EffectiveLevel(rawLevel: 52, copies: 10));
        Assert.AreEqual(50, ApMindPolicy.RawLevelMilestones(52).Count);
    }

    [TestMethod]
    public void RawMilestonesDoNotDependOnTheEffectiveCap()
    {
        // Locations follow the raw level; copies only cap the level the game applies.
        Assert.AreEqual(0, ApMindPolicy.EffectiveLevel(rawLevel: 11, copies: 0));
        CollectionAssert.AreEqual(
            Enumerable.Range(1, 11).ToArray(),
            ApMindPolicy.RawLevelMilestones(11).ToArray());

        Assert.AreEqual(5, ApMindPolicy.EffectiveLevel(rawLevel: 11, copies: 1));
        CollectionAssert.AreEqual(
            Enumerable.Range(1, 11).ToArray(),
            ApMindPolicy.RawLevelMilestones(11).ToArray());
    }

    [TestMethod]
    public void RawLevelAndCopiesAreClamped()
    {
        Assert.AreEqual(0, ApMindPolicy.EffectiveLevel(rawLevel: -3, copies: 2));
        Assert.AreEqual(50, ApMindPolicy.EffectiveLevel(rawLevel: 91, copies: 99));
        Assert.AreEqual(0, ApMindPolicy.EffectiveLevel(rawLevel: 10, copies: -1));
    }

    [TestMethod]
    public void LevelAndCrystalKeysAreStable()
    {
        Assert.AreEqual("bbee_mind_level_1", ApMindPolicy.LevelKey(1));
        Assert.AreEqual("bbee_mind_level_50", ApMindPolicy.LevelKey(50));
        Assert.AreEqual("bbee_mind_crystal_56", ApMindPolicy.CrystalKey(56));
        Assert.IsTrue(ApMindPolicy.IsLevelKey(50));
        Assert.IsFalse(ApMindPolicy.IsLevelKey(51));
    }

    [TestMethod]
    public void CatalogHasTheFrozenFortyTwoCrystals()
    {
        Assert.AreEqual(42, ApMindCatalog.CrystalIds.Count);
        Assert.AreEqual(42, ApMindCatalog.CrystalIds.Distinct().Count());
        Assert.AreEqual(42, ApMindCatalog.CrystalIdSet.Count);
        Assert.IsTrue(ApMindCatalog.IsKnownCrystal(2));
        Assert.IsTrue(ApMindCatalog.IsKnownCrystal(56));
        Assert.IsFalse(ApMindCatalog.IsKnownCrystal(1));
        Assert.IsFalse(ApMindCatalog.IsKnownCrystal(9));
        Assert.IsFalse(ApMindCatalog.IsKnownCrystal(57));
    }

    [TestMethod]
    public void HandledKeysCoverFiftyLevelsAndFortyTwoCrystals()
    {
        var keys = ApMindCatalog.LocationKeys().ToArray();
        Assert.AreEqual(92, keys.Length);
        Assert.AreEqual(92, keys.Distinct().Count());
        CollectionAssert.Contains(keys, "bbee_mind_level_1");
        CollectionAssert.Contains(keys, "bbee_mind_level_50");
        CollectionAssert.Contains(keys, "bbee_mind_crystal_2");
        CollectionAssert.Contains(keys, "bbee_mind_crystal_56");
    }
}
