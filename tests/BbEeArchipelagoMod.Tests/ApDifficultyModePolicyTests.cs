using System.Collections.Generic;
using BbEeArchipelagoMod.Difficulty;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace BbEeArchipelagoMod.Tests;

[TestClass]
public sealed class ApDifficultyModePolicyTests
{
    // The game modes a seed can restore; values come from the shared DungeonMode table.
    private static readonly int[] AllModes =
    {
        DungeonMode.Normal,
        DungeonMode.Advanced,
        DungeonMode.Extreme
    };

    private static readonly int[] LadderStart = { DungeonMode.Extreme };

    [TestMethod]
    public void NewSaveSeedsExtremeEvenWithAValidSavedMode()
    {
        var decision = Require(ApDifficultyModePolicy.Decide(
            isNewSave: true,
            playerMode: DungeonMode.Advanced,
            dbMode: DungeonMode.Advanced,
            AllModes,
            DungeonMode.Extreme));

        Assert.AreEqual(DungeonMode.Extreme, decision.Mode);
        Assert.AreEqual(ApDifficultyModeSource.NewSave, decision.Source);
        Assert.AreEqual("new-save", decision.SourceText);
    }

    [TestMethod]
    public void ExistingSaveRestoresAdvanced()
    {
        var decision = Require(ApDifficultyModePolicy.Decide(
            isNewSave: false,
            playerMode: DungeonMode.Advanced,
            dbMode: DungeonMode.Advanced,
            AllModes,
            DungeonMode.Extreme));

        Assert.AreEqual(DungeonMode.Advanced, decision.Mode);
        Assert.AreEqual(ApDifficultyModeSource.Saved, decision.Source);
        Assert.AreEqual("saved", decision.SourceText);
    }

    [TestMethod]
    public void ExistingSaveRestoresNormalAndExtreme()
    {
        Assert.AreEqual(
            DungeonMode.Normal,
            Require(ApDifficultyModePolicy.Decide(
                false, DungeonMode.Normal, DungeonMode.Normal, AllModes, DungeonMode.Extreme)).Mode);
        Assert.AreEqual(
            DungeonMode.Extreme,
            Require(ApDifficultyModePolicy.Decide(
                false, DungeonMode.Extreme, DungeonMode.Extreme, AllModes, DungeonMode.Extreme)).Mode);
    }

    [TestMethod]
    public void PlayerModeWinsOverTheDbMirror()
    {
        var decision = Require(ApDifficultyModePolicy.Decide(
            false, DungeonMode.Advanced, DungeonMode.Normal, AllModes, DungeonMode.Extreme));

        Assert.AreEqual(DungeonMode.Advanced, decision.Mode);
        Assert.AreEqual(ApDifficultyModeSource.Saved, decision.Source);
    }

    [TestMethod]
    public void DbMirrorCoversAnUninitializedPlayerModel()
    {
        var decision = Require(ApDifficultyModePolicy.Decide(
            false, playerMode: -1, DungeonMode.Advanced, AllModes, DungeonMode.Extreme));

        Assert.AreEqual(DungeonMode.Advanced, decision.Mode);
        Assert.AreEqual(ApDifficultyModeSource.Saved, decision.Source);
    }

    [TestMethod]
    public void InvalidSavedModeFallsBackToExtreme()
    {
        foreach (var invalid in new[] { DungeonMode.None, DungeonMode.Easy, 99 })
        {
            var decision = Require(ApDifficultyModePolicy.Decide(
                false, invalid, invalid, AllModes, DungeonMode.Extreme));

            Assert.AreEqual(
                DungeonMode.Extreme, decision.Mode, $"saved mode {invalid}");
            Assert.AreEqual(ApDifficultyModeSource.Fallback, decision.Source);
            Assert.AreEqual("fallback", decision.SourceText);
        }
    }

    [TestMethod]
    public void UnreadableModeMirrorsWaitInsteadOfSeeding()
    {
        // The player/DB modules are not ready yet: an existing save must not be
        // overwritten just because the mode could not be read on this pass.
        Assert.IsNull(ApDifficultyModePolicy.Decide(
            false, playerMode: -1, dbMode: -1, AllModes, DungeonMode.Extreme));
        Assert.IsNull(ApDifficultyModePolicy.Decide(
            null, playerMode: -1, dbMode: -1, AllModes, DungeonMode.Extreme));

        // A new save is known, so it can still take the default.
        Assert.AreEqual(
            DungeonMode.Extreme,
            Require(ApDifficultyModePolicy.Decide(
                true, playerMode: -1, dbMode: -1, AllModes, DungeonMode.Extreme)).Mode);
    }

    [TestMethod]
    public void UnknownLoadStateRestoresAValidSavedMode()
    {
        // A late JS install missed the load event; never guess "new".
        var decision = Require(ApDifficultyModePolicy.Decide(
            null, DungeonMode.Advanced, DungeonMode.Advanced, AllModes, DungeonMode.Extreme));

        Assert.AreEqual(DungeonMode.Advanced, decision.Mode);
        Assert.AreEqual(ApDifficultyModeSource.Saved, decision.Source);
    }

    [TestMethod]
    public void UnknownLoadStateFallsBackWhenNothingIsValid()
    {
        var decision = Require(ApDifficultyModePolicy.Decide(
            null, playerMode: -1, DungeonMode.None, AllModes, DungeonMode.Extreme));

        Assert.AreEqual(DungeonMode.Extreme, decision.Mode);
        Assert.AreEqual(ApDifficultyModeSource.Fallback, decision.Source);
    }

    [TestMethod]
    public void ModeLadderDoesNotRestoreALockedMode()
    {
        var advancedLocked = Require(ApDifficultyModePolicy.Decide(
            false, DungeonMode.Advanced, DungeonMode.Advanced, LadderStart, DungeonMode.Extreme));
        Assert.AreEqual(DungeonMode.Extreme, advancedLocked.Mode);
        Assert.AreEqual(ApDifficultyModeSource.Fallback, advancedLocked.Source);

        var normalLocked = Require(ApDifficultyModePolicy.Decide(
            false, DungeonMode.Normal, DungeonMode.Normal, LadderStart, DungeonMode.Extreme));
        Assert.AreEqual(DungeonMode.Extreme, normalLocked.Mode);
    }

    [TestMethod]
    public void ModeLadderRestoresAnUnlockedMode()
    {
        var advanced = Require(ApDifficultyModePolicy.Decide(
            false,
            DungeonMode.Advanced,
            DungeonMode.Advanced,
            new[] { DungeonMode.Advanced, DungeonMode.Extreme },
            DungeonMode.Extreme));
        Assert.AreEqual(DungeonMode.Advanced, advanced.Mode);
        Assert.AreEqual(ApDifficultyModeSource.Saved, advanced.Source);

        var normal = Require(ApDifficultyModePolicy.Decide(
            false,
            DungeonMode.Normal,
            DungeonMode.Normal,
            new[] { DungeonMode.Normal, DungeonMode.Extreme },
            DungeonMode.Extreme));
        Assert.AreEqual(DungeonMode.Normal, normal.Mode);
        Assert.AreEqual(ApDifficultyModeSource.Saved, normal.Source);
    }

    [TestMethod]
    public void MissingTablesProduceNoDecision()
    {
        Assert.IsNull(ApDifficultyModePolicy.Decide(
            false, DungeonMode.Advanced, DungeonMode.Advanced, null, DungeonMode.Extreme));
        Assert.IsNull(ApDifficultyModePolicy.Decide(
            false, DungeonMode.Advanced, DungeonMode.Advanced, new List<int>(), DungeonMode.Extreme));
        Assert.IsNull(ApDifficultyModePolicy.Decide(
            false,
            DungeonMode.Advanced,
            DungeonMode.Advanced,
            new[] { DungeonMode.Normal, DungeonMode.Advanced },
            DungeonMode.Extreme));
        Assert.IsNull(ApDifficultyModePolicy.Decide(
            false, DungeonMode.Advanced, DungeonMode.Advanced, AllModes, extremeMode: -1));
    }

    private static ApDifficultyModeDecision Require(ApDifficultyModeDecision? decision)
    {
        Assert.IsTrue(decision.HasValue, "the policy should have produced a decision");
        return decision!.Value;
    }
}
