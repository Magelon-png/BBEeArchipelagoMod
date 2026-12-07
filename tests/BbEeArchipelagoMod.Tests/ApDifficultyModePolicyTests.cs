using System.Collections.Generic;
using BbEeArchipelagoMod.Difficulty;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace BbEeArchipelagoMod.Tests;

[TestClass]
public sealed class ApDifficultyModePolicyTests
{
    // EBreedDungeonMode: Normal = 1, Advanced/internal Master = 2, Extreme/internal Expert = 4.
    private static readonly int[] AllModes = { 1, 2, 4 };
    private static readonly int[] LadderStart = { 4 };

    [TestMethod]
    public void NewSaveSeedsExtremeEvenWithAValidSavedMode()
    {
        var decision = Require(ApDifficultyModePolicy.Decide(true, 2, 2, AllModes, 4));

        Assert.AreEqual(4, decision.Mode);
        Assert.AreEqual(ApDifficultyModeSource.NewSave, decision.Source);
        Assert.AreEqual("new-save", decision.SourceText);
    }

    [TestMethod]
    public void ExistingSaveRestoresAdvanced()
    {
        var decision = Require(ApDifficultyModePolicy.Decide(false, 2, 2, AllModes, 4));

        Assert.AreEqual(2, decision.Mode);
        Assert.AreEqual(ApDifficultyModeSource.Saved, decision.Source);
        Assert.AreEqual("saved", decision.SourceText);
    }

    [TestMethod]
    public void ExistingSaveRestoresNormalAndExtreme()
    {
        Assert.AreEqual(1, Require(ApDifficultyModePolicy.Decide(false, 1, 1, AllModes, 4)).Mode);
        Assert.AreEqual(4, Require(ApDifficultyModePolicy.Decide(false, 4, 4, AllModes, 4)).Mode);
    }

    [TestMethod]
    public void PlayerModeWinsOverTheDbMirror()
    {
        var decision = Require(ApDifficultyModePolicy.Decide(false, 2, 1, AllModes, 4));

        Assert.AreEqual(2, decision.Mode);
        Assert.AreEqual(ApDifficultyModeSource.Saved, decision.Source);
    }

    [TestMethod]
    public void DbMirrorCoversAnUninitializedPlayerModel()
    {
        var decision = Require(ApDifficultyModePolicy.Decide(false, -1, 2, AllModes, 4));

        Assert.AreEqual(2, decision.Mode);
        Assert.AreEqual(ApDifficultyModeSource.Saved, decision.Source);
    }

    [TestMethod]
    public void InvalidSavedModeFallsBackToExtreme()
    {
        foreach (var invalid in new[] { 0, 3, 99 })
        {
            var decision = Require(
                ApDifficultyModePolicy.Decide(false, invalid, invalid, AllModes, 4));

            Assert.AreEqual(4, decision.Mode, $"saved mode {invalid}");
            Assert.AreEqual(ApDifficultyModeSource.Fallback, decision.Source);
            Assert.AreEqual("fallback", decision.SourceText);
        }
    }

    [TestMethod]
    public void UnreadableModeMirrorsWaitInsteadOfSeeding()
    {
        // The player/DB modules are not ready yet: an existing save must not be
        // overwritten just because the mode could not be read on this pass.
        Assert.IsNull(ApDifficultyModePolicy.Decide(false, -1, -1, AllModes, 4));
        Assert.IsNull(ApDifficultyModePolicy.Decide(null, -1, -1, AllModes, 4));

        // A new save is known, so it can still take the default.
        Assert.AreEqual(
            4,
            Require(ApDifficultyModePolicy.Decide(true, -1, -1, AllModes, 4)).Mode);
    }

    [TestMethod]
    public void UnknownLoadStateRestoresAValidSavedMode()
    {
        // A late JS install missed the load event; never guess "new".
        var decision = Require(ApDifficultyModePolicy.Decide(null, 2, 2, AllModes, 4));

        Assert.AreEqual(2, decision.Mode);
        Assert.AreEqual(ApDifficultyModeSource.Saved, decision.Source);
    }

    [TestMethod]
    public void UnknownLoadStateFallsBackWhenNothingIsValid()
    {
        var decision = Require(ApDifficultyModePolicy.Decide(null, -1, 0, AllModes, 4));

        Assert.AreEqual(4, decision.Mode);
        Assert.AreEqual(ApDifficultyModeSource.Fallback, decision.Source);
    }

    [TestMethod]
    public void ModeLadderDoesNotRestoreALockedMode()
    {
        var advancedLocked = Require(ApDifficultyModePolicy.Decide(false, 2, 2, LadderStart, 4));
        Assert.AreEqual(4, advancedLocked.Mode);
        Assert.AreEqual(ApDifficultyModeSource.Fallback, advancedLocked.Source);

        var normalLocked = Require(ApDifficultyModePolicy.Decide(false, 1, 1, LadderStart, 4));
        Assert.AreEqual(4, normalLocked.Mode);
    }

    [TestMethod]
    public void ModeLadderRestoresAnUnlockedMode()
    {
        var advanced = Require(
            ApDifficultyModePolicy.Decide(false, 2, 2, new[] { 2, 4 }, 4));
        Assert.AreEqual(2, advanced.Mode);
        Assert.AreEqual(ApDifficultyModeSource.Saved, advanced.Source);

        var normal = Require(
            ApDifficultyModePolicy.Decide(false, 1, 1, new[] { 1, 4 }, 4));
        Assert.AreEqual(1, normal.Mode);
        Assert.AreEqual(ApDifficultyModeSource.Saved, normal.Source);
    }

    [TestMethod]
    public void MissingTablesProduceNoDecision()
    {
        Assert.IsNull(ApDifficultyModePolicy.Decide(false, 2, 2, null, 4));
        Assert.IsNull(ApDifficultyModePolicy.Decide(false, 2, 2, new List<int>(), 4));
        Assert.IsNull(ApDifficultyModePolicy.Decide(false, 2, 2, new[] { 1, 2 }, 4));
        Assert.IsNull(ApDifficultyModePolicy.Decide(false, 2, 2, AllModes, -1));
    }

    private static ApDifficultyModeDecision Require(ApDifficultyModeDecision? decision)
    {
        Assert.IsTrue(decision.HasValue, "the policy should have produced a decision");
        return decision!.Value;
    }
}
