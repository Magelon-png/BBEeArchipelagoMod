using System;
using System.Linq;
using BbEeArchipelagoMod.Clear;
using BbEeArchipelagoMod.Client;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace BbEeArchipelagoMod.Tests;

/// <summary>
/// #149: the pure victory-condition and qualified-clear policy. The world cannot see
/// a run's mode or Entropy, so these rules are the client authority.
/// </summary>
[TestClass]
public sealed class ApGoalPolicyTests
{
    private static ApGoalSettings Settings(
        ApGoalCondition condition = ApGoalCondition.DistinctCharacters,
        int characters = 3,
        int actor = 0,
        int clears = 3,
        ApGoalDifficulty difficulty = ApGoalDifficulty.Any,
        int heat = 0)
        => new(condition, characters, actor, clears, difficulty, heat);

    [TestMethod]
    public void DefaultSettingsMatchTheHistoricalGoal()
    {
        var settings = ApGoalSettings.Default;

        Assert.AreEqual(ApGoalCondition.DistinctCharacters, settings.Condition);
        Assert.AreEqual(3, settings.CharacterCount);
        Assert.AreEqual(0, settings.SpecificActor);
        Assert.AreEqual(3, settings.ClearCount);
        Assert.AreEqual(ApGoalDifficulty.Any, settings.MinimumDifficulty);
        Assert.AreEqual(0, settings.MinimumHeat);
        Assert.AreEqual(3, settings.RequiredProgress);
        Assert.IsTrue(settings.AcceptsEveryClear);
    }

    [TestMethod]
    public void DifficultyRankFollowsTheGameLadder()
    {
        // DungeonMode values are game mode ids; ApGoalDifficulty values are ordered ranks.
        Assert.AreEqual(
            (int)ApGoalDifficulty.Normal,
            ApClearPolicy.DifficultyRank(DungeonMode.Normal));
        Assert.AreEqual(
            (int)ApGoalDifficulty.Advanced,
            ApClearPolicy.DifficultyRank(DungeonMode.Advanced));
        Assert.AreEqual(
            (int)ApGoalDifficulty.Extreme,
            ApClearPolicy.DifficultyRank(DungeonMode.Extreme));

        // Easy is in the game enum but is not a goal tier; an unknown/negative or
        // missing mode only qualifies for an "any" goal.
        Assert.AreEqual(
            (int)ApGoalDifficulty.Any,
            ApClearPolicy.DifficultyRank(DungeonMode.None));
        Assert.AreEqual(
            (int)ApGoalDifficulty.Any,
            ApClearPolicy.DifficultyRank(DungeonMode.Easy));
        Assert.AreEqual(
            (int)ApGoalDifficulty.Any,
            ApClearPolicy.DifficultyRank(99));
        Assert.AreEqual(
            (int)ApGoalDifficulty.Any,
            ApClearPolicy.DifficultyRank(-1));
    }

    [TestMethod]
    public void AnyAcceptsEveryClear()
    {
        Assert.IsTrue(ApClearPolicy.IsQualified(
            DungeonMode.Normal, heat: 0, ApGoalDifficulty.Any, minimumHeat: 0));
        Assert.IsTrue(ApClearPolicy.IsQualified(
            DungeonMode.Extreme, heat: 100, ApGoalDifficulty.Any, minimumHeat: 0));
        Assert.IsTrue(ApClearPolicy.IsQualified(
            DungeonMode.None, heat: 0, ApGoalDifficulty.Any, minimumHeat: 0));
        Assert.IsTrue(ApClearPolicy.IsQualified(
            DungeonMode.Easy, heat: 0, ApGoalDifficulty.Any, minimumHeat: 0));
    }

    [TestMethod]
    public void MinimumDifficultyFiltersByTier()
    {
        // Each game mode qualifies at its own tier and every lower tier, never a higher
        // one. Values are DungeonMode constants, not ApGoalDifficulty ranks.
        Assert.IsTrue(ApClearPolicy.IsQualified(
            DungeonMode.Normal, heat: 0, ApGoalDifficulty.Normal, minimumHeat: 0));
        Assert.IsFalse(ApClearPolicy.IsQualified(
            DungeonMode.Normal, heat: 100, ApGoalDifficulty.Advanced, minimumHeat: 0));
        Assert.IsFalse(ApClearPolicy.IsQualified(
            DungeonMode.Normal, heat: 100, ApGoalDifficulty.Extreme, minimumHeat: 0));

        Assert.IsTrue(ApClearPolicy.IsQualified(
            DungeonMode.Advanced, heat: 0, ApGoalDifficulty.Any, minimumHeat: 0));
        Assert.IsTrue(ApClearPolicy.IsQualified(
            DungeonMode.Advanced, heat: 0, ApGoalDifficulty.Normal, minimumHeat: 0));
        Assert.IsTrue(ApClearPolicy.IsQualified(
            DungeonMode.Advanced, heat: 0, ApGoalDifficulty.Advanced, minimumHeat: 0));
        Assert.IsFalse(ApClearPolicy.IsQualified(
            DungeonMode.Advanced, heat: 100, ApGoalDifficulty.Extreme, minimumHeat: 0));

        Assert.IsTrue(ApClearPolicy.IsQualified(
            DungeonMode.Extreme, heat: 0, ApGoalDifficulty.Advanced, minimumHeat: 0));
        Assert.IsTrue(ApClearPolicy.IsQualified(
            DungeonMode.Extreme, heat: 0, ApGoalDifficulty.Extreme, minimumHeat: 0));

        // Easy and an unknown mode are not goal tiers: not even a Normal goal accepts
        // them, while an Any goal accepts every clear.
        Assert.IsFalse(ApClearPolicy.IsQualified(
            DungeonMode.Easy, heat: 100, ApGoalDifficulty.Normal, minimumHeat: 0));
        Assert.IsFalse(ApClearPolicy.IsQualified(
            DungeonMode.None, heat: 100, ApGoalDifficulty.Normal, minimumHeat: 0));
        Assert.IsFalse(ApClearPolicy.IsQualified(
            99, heat: 100, ApGoalDifficulty.Normal, minimumHeat: 0));
    }

    [TestMethod]
    public void MinimumHeatComparesTheRunEntropyTotal()
    {
        Assert.IsFalse(ApClearPolicy.IsQualified(
            DungeonMode.Extreme, heat: 49, ApGoalDifficulty.Any, minimumHeat: 50));
        Assert.IsTrue(ApClearPolicy.IsQualified(
            DungeonMode.Extreme, heat: 50, ApGoalDifficulty.Any, minimumHeat: 50));
        Assert.IsTrue(ApClearPolicy.IsQualified(
            DungeonMode.Extreme, heat: 100, ApGoalDifficulty.Any, minimumHeat: 50));
        Assert.IsTrue(ApClearPolicy.IsQualified(
            DungeonMode.Extreme, heat: 0, ApGoalDifficulty.Any, minimumHeat: 0));

        // Both sides clamp at zero: a negative run total or filter never rejects.
        Assert.IsTrue(ApClearPolicy.IsQualified(
            DungeonMode.Extreme, heat: -5, ApGoalDifficulty.Any, minimumHeat: 0));
        Assert.IsTrue(ApClearPolicy.IsQualified(
            DungeonMode.Extreme, heat: 10, ApGoalDifficulty.Any, minimumHeat: -5));
    }

    [TestMethod]
    public void EffectiveQualifiedActorsOnlyUnionsForTheDefaultFilters()
    {
        var cleared = new[] { 100101, 100201 };
        var qualified = new[] { 100301 };

        var migrated = ApClearPolicy.EffectiveQualifiedActors(
            Settings(), qualified, cleared);
        CollectionAssert.AreEquivalent(
            new[] { 100101, 100201, 100301 }, migrated.ToArray());

        var filtered = ApClearPolicy.EffectiveQualifiedActors(
            Settings(difficulty: ApGoalDifficulty.Advanced), qualified, cleared);
        CollectionAssert.AreEquivalent(new[] { 100301 }, filtered.ToArray());
    }

    [TestMethod]
    public void QualifiedProgressFollowsTheSelectedCondition()
    {
        var actors = new[] { 100101, 100201 };

        Assert.AreEqual(
            2,
            ApClearPolicy.QualifiedProgress(
                Settings(), actors, qualifiedClears: 7));

        Assert.AreEqual(
            1,
            ApClearPolicy.QualifiedProgress(
                Settings(ApGoalCondition.SpecificCharacter, actor: 100201),
                actors,
                qualifiedClears: 0));
        Assert.AreEqual(
            0,
            ApClearPolicy.QualifiedProgress(
                Settings(ApGoalCondition.SpecificCharacter, actor: 100301),
                actors,
                qualifiedClears: 0));

        Assert.AreEqual(
            7,
            ApClearPolicy.QualifiedProgress(
                Settings(ApGoalCondition.TotalClears, clears: 10),
                actors,
                qualifiedClears: 7));
    }

    [TestMethod]
    public void RequiredProgressFollowsTheCondition()
    {
        Assert.AreEqual(3, Settings(characters: 3).RequiredProgress);
        Assert.AreEqual(5, Settings(characters: 5).RequiredProgress);
        Assert.AreEqual(1, Settings(ApGoalCondition.SpecificCharacter).RequiredProgress);
        Assert.AreEqual(10, Settings(ApGoalCondition.TotalClears, clears: 10).RequiredProgress);
    }

    [TestMethod]
    public void FromOptionsParsesAndDefaultsUnknownValues()
    {
        var parsed = ApGoalSettings.FromOptions(
            ApSlotOptions.GoalConditionSpecificCharacter,
            3,
            103501,
            3,
            ApSlotOptions.GoalDifficultyAdvanced,
            50);
        Assert.AreEqual(ApGoalCondition.SpecificCharacter, parsed.Condition);
        Assert.AreEqual(103501, parsed.SpecificActor);
        Assert.AreEqual(ApGoalDifficulty.Advanced, parsed.MinimumDifficulty);
        Assert.AreEqual(50, parsed.MinimumHeat);

        var fallback = ApGoalSettings.FromOptions(
            "race", 0, 0, 0, "nightmare", -5);
        Assert.AreEqual(ApGoalCondition.DistinctCharacters, fallback.Condition);
        Assert.AreEqual(3, fallback.CharacterCount);
        Assert.AreEqual(3, fallback.ClearCount);
        Assert.AreEqual(ApGoalDifficulty.Any, fallback.MinimumDifficulty);
        Assert.AreEqual(0, fallback.MinimumHeat);

        Assert.IsFalse(ApGoalSettings.TryParseCondition("race", out _));
        Assert.IsFalse(ApGoalSettings.TryParseDifficulty("nightmare", out _));
        Assert.IsTrue(ApGoalSettings.IsKnownCondition("total_clears"));
        Assert.IsTrue(ApGoalSettings.IsKnownDifficulty("extreme"));
    }

    [TestMethod]
    public void GoalReachedRequiresTheConditionAndTheFourCopyBaseline()
    {
        var settings = Settings(ApGoalCondition.TotalClears, clears: 2);
        Assert.IsFalse(ApClearPolicy.GoalReached(settings, Array.Empty<int>(), 1, 5));
        Assert.IsFalse(ApClearPolicy.GoalReached(settings, Array.Empty<int>(), 2, 3));
        Assert.IsTrue(ApClearPolicy.GoalReached(settings, Array.Empty<int>(), 2, 4));
    }

    [TestMethod]
    public void SingleClearGoalCountsTheFirstAdoptedClear()
    {
        // In-game 2026-12-06: Hakumen (101101), Advanced, Entropy 51, 5/5, the 1 Hz
        // poll tagged the completion adopted, the seed required one total clear and
        // four zone copies. The first adopted clear must count and send the goal.
        var settings = Settings(ApGoalCondition.TotalClears, clears: 1);
        var qualified = new[] { 101101 };

        Assert.AreEqual(
            1,
            ApClearPolicy.QualifiedProgress(
                settings, qualified, qualifiedClears: 1));
        Assert.IsTrue(ApClearPolicy.GoalReached(settings, qualified, 1, 4));
        Assert.IsTrue(ApClearPolicy.ShouldSendGoal(
            connected: true,
            safe: true,
            serverGoalAchieved: false,
            victorySent: false,
            settings,
            qualified,
            qualifiedClears: 1,
            zoneAccessCopies: 4));

        // Without the counted clear the same state must wait.
        Assert.IsFalse(ApClearPolicy.GoalReached(settings, qualified, 0, 4));
        Assert.IsFalse(ApClearPolicy.ShouldSendGoal(
            true, true, false, false, settings, qualified, 0, 4));

        // A pre-3.2.3 ledger has the actor in qualifiedActors but qualifiedClears=0;
        // the repair raises the counter to the distinct-actor lower bound and unblocks.
        var repaired = ApClearPolicy.RepairedQualifiedClears(
            settings, qualifiedActors: 1, qualifiedClears: 0);
        Assert.AreEqual(1, repaired);
        Assert.IsTrue(ApClearPolicy.GoalReached(settings, qualified, repaired, 4));
    }

    [TestMethod]
    public void QualifiedClearRepairUsesDistinctActorsAsALowerBound()
    {
        var total = Settings(ApGoalCondition.TotalClears, clears: 3);
        Assert.AreEqual(1, ApClearPolicy.RepairedQualifiedClears(total, 1, 0));
        Assert.AreEqual(3, ApClearPolicy.RepairedQualifiedClears(total, 3, 1));
        Assert.AreEqual(4, ApClearPolicy.RepairedQualifiedClears(total, 3, 4));

        var distinct = Settings();
        Assert.AreEqual(0, ApClearPolicy.RepairedQualifiedClears(distinct, 3, 0));

        var specific = Settings(ApGoalCondition.SpecificCharacter, actor: 100101);
        Assert.AreEqual(0, ApClearPolicy.RepairedQualifiedClears(specific, 1, 0));
    }

    [TestMethod]
    public void DefaultGoalStillNeedsThreeDistinctCharacters()
    {
        var settings = ApGoalSettings.Default;
        Assert.IsFalse(ApClearPolicy.GoalReached(
            settings, new[] { 100101, 100201 }, 2, 5));
        Assert.IsTrue(ApClearPolicy.GoalReached(
            settings, new[] { 100101, 100201, 100301 }, 3, 4));
    }

    [TestMethod]
    public void SpecificActorComesFromTheResolvedSlotData()
    {
        var settings = ApGoalSettings.FromOptions(
            ApSlotOptions.GoalConditionSpecificCharacter,
            3,
            103501,
            3,
            ApSlotOptions.GoalDifficultyAny,
            0);

        Assert.AreEqual(1, settings.RequiredProgress);
        Assert.AreEqual(
            1,
            ApClearPolicy.QualifiedProgress(
                settings, new[] { 103501 }, 0));
    }

    [TestMethod]
    public void BelowFilterClearsDoNotSendTheGoalWhileTheBaseRuleIsMet()
    {
        // The server/world base rule sees three distinct clear locations, but only
        // one of them was an Advanced-or-harder clear. The mod must keep waiting.
        var settings = Settings(
            ApGoalCondition.DistinctCharacters,
            characters: 3,
            difficulty: ApGoalDifficulty.Advanced);

        var cleared = new[] { 100101, 100201, 100301 };
        var qualified = new[] { 100101 };
        var effective = ApClearPolicy.EffectiveQualifiedActors(
            settings, qualified, cleared);

        Assert.AreEqual(
            1,
            effective.Count,
            "a filtered seed must not reuse clearedActors as qualified progress");
        Assert.IsFalse(ApClearPolicy.GoalReached(settings, effective, 3, 5));
        Assert.IsFalse(ApClearPolicy.ShouldSendGoal(
            connected: true,
            safe: true,
            serverGoalAchieved: false,
            victorySent: false,
            settings,
            effective,
            qualifiedClears: 3,
            zoneAccessCopies: 5));
    }
}
