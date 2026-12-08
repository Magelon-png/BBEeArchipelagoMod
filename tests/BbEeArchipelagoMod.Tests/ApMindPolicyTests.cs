using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using BbEeArchipelagoMod.Mind;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace BbEeArchipelagoMod.Tests;

[TestClass]
public sealed class ApMindPolicyTests
{
    [TestMethod]
    public void EffectiveCapIsFivePerCopyAndCapsAtFifty()
    {
        Assert.AreEqual(0, ApMindPolicy.EffectiveCap(0));
        Assert.AreEqual(5, ApMindPolicy.EffectiveCap(1));
        Assert.AreEqual(10, ApMindPolicy.EffectiveCap(2));
        Assert.AreEqual(50, ApMindPolicy.EffectiveCap(10));
        Assert.AreEqual(50, ApMindPolicy.EffectiveCap(99));
        Assert.AreEqual(0, ApMindPolicy.EffectiveCap(-1));
    }

    [TestMethod]
    public void ZeroCopiesHasNoEffectiveLevel()
    {
        Assert.AreEqual(0, ApMindPolicy.EffectiveLevel(rawLevel: 0, copies: 0));
        Assert.AreEqual(0, ApMindPolicy.EffectiveLevel(rawLevel: 52, copies: 0));
        Assert.AreEqual(0, ApMindPolicy.RawLevelMilestones(0).Count);
    }

    [TestMethod]
    public void LevelOneIsTheSaveStartValueAndNeverAMilestone()
    {
        // ModelPlayer.Login sets consciousInfo.level = 1 on a new save (#116).
        Assert.AreEqual(0, ApMindPolicy.RawLevelMilestones(1).Count);
        CollectionAssert.AreEqual(
            new[] { 2 },
            ApMindPolicy.RawLevelMilestones(2).ToArray());

        foreach (var raw in Enumerable.Range(0, 53))
        {
            CollectionAssert.DoesNotContain(
                ApMindPolicy.RawLevelMilestones(raw).ToArray(),
                1);
        }
    }

    [TestMethod]
    public void OneCopyIsCappedAtFiveThenUsesTheRawLevel()
    {
        Assert.AreEqual(3, ApMindPolicy.EffectiveLevel(rawLevel: 3, copies: 1));
        Assert.AreEqual(5, ApMindPolicy.EffectiveLevel(rawLevel: 10, copies: 1));
        CollectionAssert.AreEqual(
            new[] { 2, 3, 4, 5 },
            ApMindPolicy.RawLevelMilestones(5).ToArray());
    }

    [TestMethod]
    public void TwoCopiesCatchUpToTen()
    {
        Assert.AreEqual(10, ApMindPolicy.EffectiveLevel(rawLevel: 10, copies: 2));
        CollectionAssert.AreEqual(
            Enumerable.Range(2, 9).ToArray(),
            ApMindPolicy.RawLevelMilestones(10).ToArray());
    }

    [TestMethod]
    public void TenCopiesReachTheFiftyCapAndNeverFiftyOneOrFiftyTwo()
    {
        Assert.AreEqual(50, ApMindPolicy.EffectiveLevel(rawLevel: 50, copies: 10));
        Assert.AreEqual(50, ApMindPolicy.EffectiveLevel(rawLevel: 52, copies: 10));

        var milestones = ApMindPolicy.RawLevelMilestones(52);
        Assert.AreEqual(49, milestones.Count);
        Assert.AreEqual(2, milestones[0]);
        Assert.AreEqual(50, milestones[^1]);
    }

    [TestMethod]
    public void RawMilestonesDoNotDependOnTheEffectiveCap()
    {
        // Locations follow the raw level; copies only cap the level the game applies.
        Assert.AreEqual(0, ApMindPolicy.EffectiveLevel(rawLevel: 11, copies: 0));
        CollectionAssert.AreEqual(
            Enumerable.Range(2, 10).ToArray(),
            ApMindPolicy.RawLevelMilestones(11).ToArray());

        Assert.AreEqual(5, ApMindPolicy.EffectiveLevel(rawLevel: 11, copies: 1));
        CollectionAssert.AreEqual(
            Enumerable.Range(2, 10).ToArray(),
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
        Assert.AreEqual("bbee_mind_level_2", ApMindPolicy.LevelKey(2));
        Assert.AreEqual("bbee_mind_level_50", ApMindPolicy.LevelKey(50));
        Assert.AreEqual("bbee_mind_crystal_56", ApMindPolicy.CrystalKey(56));

        // The key format is stable, but level 1 is not a location anymore (#116).
        Assert.IsFalse(ApMindPolicy.IsLevelKey(1));
        Assert.IsTrue(ApMindPolicy.IsLevelKey(2));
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
    public void QuestGrantedCrystalsStayItemsButHaveNoLocation()
    {
        CollectionAssert.AreEqual(new[] { 24, 33, 45 }, ApMindCatalog.QuestGrantedCrystalIds.ToArray());

        foreach (var crystalId in ApMindCatalog.QuestGrantedCrystalIds)
        {
            Assert.IsTrue(ApMindCatalog.IsKnownCrystal(crystalId));
            Assert.IsTrue(ApMindCatalog.IsQuestGrantedCrystal(crystalId));
            Assert.IsFalse(ApMindCatalog.HasLocation(crystalId));
        }

        Assert.IsFalse(ApMindCatalog.IsQuestGrantedCrystal(2));
        Assert.IsTrue(ApMindCatalog.HasLocation(2));
        Assert.IsFalse(ApMindCatalog.HasLocation(1));

        Assert.AreEqual(39, ApMindCatalog.LocatedCrystalIds.Count);
        CollectionAssert.DoesNotContain(ApMindCatalog.LocatedCrystalIds.ToArray(), 24);
        CollectionAssert.DoesNotContain(ApMindCatalog.LocatedCrystalIds.ToArray(), 33);
        CollectionAssert.DoesNotContain(ApMindCatalog.LocatedCrystalIds.ToArray(), 45);
    }

    [TestMethod]
    public void DominationIsTheOnlySuppressedQuestGrant()
    {
        CollectionAssert.AreEqual(
            new[] { 23 },
            ApMindCatalog.QuestGrantSuppressedCrystalIds.ToArray());

        Assert.IsTrue(ApMindCatalog.IsKnownCrystal(23));
        Assert.IsTrue(ApMindCatalog.IsQuestGrantSuppressedCrystal(23));
        // It keeps its location and is not one of the #115 no-location grants.
        Assert.IsTrue(ApMindCatalog.HasLocation(23));
        Assert.IsFalse(ApMindCatalog.IsQuestGrantedCrystal(23));
        Assert.IsFalse(ApMindCatalog.IsQuestGrantSuppressedCrystal(24));
        Assert.IsFalse(ApMindCatalog.IsQuestGrantSuppressedCrystal(2));
    }

    [TestMethod]
    public void AdvancedBossTaskCrystalsMatchTheRuleModeMasterRows()
    {
        // #152: the frozen set pushed with mind.arm must stay the CSV's authoritative
        // `rule_mode = Master` rows. The JS module resolves the same set from the live
        // ConsciousCrystalConf tables and reports a mismatch in F1.
        var path = Path.Combine(TestFixtures.Directory, "23-mind_crystals.csv");
        using var reader = new StreamReader(path);
        var header = reader.ReadLine()!.Split(',');
        var idColumn = Array.IndexOf(header, "crystalId");
        var modeColumn = Array.IndexOf(header, "rule_mode");
        Assert.IsTrue(idColumn >= 0 && modeColumn >= 0, "the CSV header changed");

        var ids = new List<int>();
        string? line;
        while ((line = reader.ReadLine()) != null)
        {
            var columns = line.Split(',');
            if (columns.Length > modeColumn && columns[modeColumn] == "Master")
                ids.Add(int.Parse(columns[idColumn]));
        }

        CollectionAssert.AreEquivalent(
            ApMindCatalog.AdvancedBossTaskCrystalIds.ToArray(),
            ids.ToArray());
        Assert.AreEqual(11, ApMindCatalog.AdvancedBossTaskCrystalIdSet.Count);
        CollectionAssert.AreEquivalent(
            new[] { 3, 5, 6, 10, 16, 20, 21, 22, 25, 47, 51 },
            ApMindCatalog.AdvancedBossTaskCrystalIds.ToArray());
        foreach (var crystalId in ApMindCatalog.AdvancedBossTaskCrystalIds)
        {
            Assert.IsTrue(ApMindCatalog.IsKnownCrystal(crystalId));
            Assert.IsTrue(ApMindCatalog.HasLocation(crystalId));
        }
    }

    [TestMethod]
    public void HandledKeysCoverFortyNineLevelsAndThirtyNineCrystals()
    {
        var keys = ApMindCatalog.LocationKeys().ToArray();
        Assert.AreEqual(88, keys.Length);
        Assert.AreEqual(88, keys.Distinct().Count());
        CollectionAssert.DoesNotContain(keys, "bbee_mind_level_1");
        CollectionAssert.Contains(keys, "bbee_mind_level_2");
        CollectionAssert.Contains(keys, "bbee_mind_level_50");
        CollectionAssert.Contains(keys, "bbee_mind_crystal_2");
        CollectionAssert.Contains(keys, "bbee_mind_crystal_56");
        CollectionAssert.DoesNotContain(keys, "bbee_mind_crystal_24");
        CollectionAssert.DoesNotContain(keys, "bbee_mind_crystal_33");
        CollectionAssert.DoesNotContain(keys, "bbee_mind_crystal_45");
    }
}
