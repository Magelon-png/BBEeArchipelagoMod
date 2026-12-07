using System;
using System.Linq;
using BbEeArchipelagoMod.Clear;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace BbEeArchipelagoMod.Tests;

[TestClass]
public sealed class ApClearPolicyTests
{
    [TestMethod]
    public void CatalogHasTheSeventeenUniqueCharactersAndCanonicalKeys()
    {
        Assert.AreEqual(17, ApClearCatalog.ActorIds.Count);
        Assert.AreEqual(17, ApClearCatalog.ActorIds.Distinct().Count());

        foreach (var actorId in ApClearCatalog.ActorIds)
        {
            Assert.IsTrue(ApClearCatalog.IsKnownActor(actorId));
            Assert.AreEqual($"bbee_{actorId}_clear", ApClearCatalog.LocationKey(actorId));
        }

        Assert.AreEqual(17, ApClearCatalog.LocationKeys().Distinct().Count());
        Assert.IsFalse(ApClearCatalog.IsKnownActor(0));
        Assert.IsFalse(ApClearCatalog.IsKnownActor(999999));
        Assert.AreEqual(string.Empty, ApClearCatalog.LocationKey(0));
        Assert.AreEqual("bbee_100101_clear", ApClearCatalog.LocationKey(100101));
        Assert.AreEqual("bbee_103801_clear", ApClearCatalog.LocationKey(103801));
    }

    [TestMethod]
    public void OnlyWinningQuitModesAreClears()
    {
        Assert.IsTrue(ApClearPolicy.IsWinningQuitMode(ApClearPolicy.WinQuit));
        Assert.IsTrue(ApClearPolicy.IsWinningQuitMode(ApClearPolicy.Phase6FinalQuit));
        Assert.IsFalse(ApClearPolicy.IsWinningQuitMode(ApClearPolicy.MenuQuit));
        Assert.IsFalse(ApClearPolicy.IsWinningQuitMode(ApClearPolicy.LoseQuit));
        Assert.IsFalse(ApClearPolicy.IsWinningQuitMode(-1));
        Assert.IsFalse(ApClearPolicy.IsWinningQuitMode(99));
    }

    [TestMethod]
    public void ResolvedAcceptsDungeonFinishedOrTheFinalPhaseFallback()
    {
        // dungeon.finished is authoritative.
        Assert.IsTrue(ApClearPolicy.IsResolved(true, 1, 4, false));

        // The client's dungeon.finished can be false at the Quit edge; the final phase
        // finished is the discovery-09 fallback.
        Assert.IsTrue(ApClearPolicy.IsResolved(false, 4, 4, true));
        Assert.IsTrue(ApClearPolicy.IsResolved(false, 6, 6, true));

        // An earlier phase, an unfinished final phase or a missing maxPhase is not a clear.
        Assert.IsFalse(ApClearPolicy.IsResolved(false, 3, 4, true));
        Assert.IsFalse(ApClearPolicy.IsResolved(false, 4, 4, false));
        Assert.IsFalse(ApClearPolicy.IsResolved(false, 4, 0, true));
        Assert.IsFalse(ApClearPolicy.IsResolved(false, 0, 0, true));
    }

    [TestMethod]
    public void IsClearRequiresAKnownActorAWinningModeAndAResolvedRun()
    {
        Assert.IsTrue(ApClearPolicy.IsClear(100101, ApClearPolicy.WinQuit, false, true, 4, 4, true));
        Assert.IsTrue(ApClearPolicy.IsClear(100101, ApClearPolicy.Phase6FinalQuit, false, false, 6, 6, true));
        Assert.IsTrue(ApClearPolicy.IsClear(100101, 0, true, false, 4, 4, true));

        // Death, manual quit, timeout and the results screen are never clears.
        Assert.IsFalse(ApClearPolicy.IsClear(100101, ApClearPolicy.LoseQuit, false, false, 4, 4, true));
        Assert.IsFalse(ApClearPolicy.IsClear(100101, ApClearPolicy.MenuQuit, false, true, 4, 4, true));

        // A winning quit without a resolved final phase (for example a debug path) is not a clear.
        Assert.IsFalse(ApClearPolicy.IsClear(100101, ApClearPolicy.WinQuit, false, false, 3, 4, true));

        // An unknown actor never maps to a location.
        Assert.IsFalse(ApClearPolicy.IsClear(999999, ApClearPolicy.WinQuit, false, true, 4, 4, true));
    }

    [TestMethod]
    public void DefaultGoalNeedsThreeDistinctCharactersAndFourCopies()
    {
        var settings = ApGoalSettings.Default;
        var none = Array.Empty<int>();
        var two = new[] { 100101, 100201 };
        var three = new[] { 100101, 100201, 100301 };

        Assert.IsFalse(ApClearPolicy.GoalReached(settings, none, 0, 5));
        Assert.IsFalse(ApClearPolicy.GoalReached(settings, two, 2, 5));
        Assert.IsFalse(
            ApClearPolicy.GoalReached(settings, three, 3, 3),
            "three clears with three zone copies must wait for the fourth copy");
        Assert.IsTrue(ApClearPolicy.GoalReached(settings, three, 3, 4));
        Assert.IsTrue(ApClearPolicy.GoalReached(settings, three, 5, 4));
        Assert.IsTrue(ApClearPolicy.GoalReached(settings, ApClearCatalog.ActorIds, 17, 5));
    }

    [TestMethod]
    public void ShouldSendGoalRequiresConnectionSafetyAndNoPriorSend()
    {
        var settings = ApGoalSettings.Default;
        var two = new[] { 100101, 100201 };
        var three = new[] { 100101, 100201, 100301 };
        var four = new[] { 100101, 100201, 100301, 100401 };

        Assert.IsTrue(ApClearPolicy.ShouldSendGoal(true, true, false, false, settings, three, 3, 4));
        Assert.IsTrue(ApClearPolicy.ShouldSendGoal(true, true, false, false, settings, four, 4, 5));

        Assert.IsFalse(ApClearPolicy.ShouldSendGoal(true, true, false, false, settings, two, 2, 5));
        Assert.IsFalse(
            ApClearPolicy.ShouldSendGoal(true, true, false, false, settings, three, 3, 3),
            "the fourth zone copy gates the clear condition");
        Assert.IsFalse(ApClearPolicy.ShouldSendGoal(false, true, false, false, settings, three, 3, 4));
        Assert.IsFalse(ApClearPolicy.ShouldSendGoal(true, false, false, false, settings, three, 3, 4));
        Assert.IsFalse(ApClearPolicy.ShouldSendGoal(true, true, true, false, settings, three, 3, 4));
        Assert.IsFalse(ApClearPolicy.ShouldSendGoal(true, true, false, true, settings, three, 3, 4));
        Assert.IsFalse(ApClearPolicy.ShouldSendGoal(true, true, true, true, settings, three, 3, 4));
    }

    [TestMethod]
    public void PlanSignatureIsNeverEmptyAndChangesWithTheArmState()
    {
        Assert.AreEqual("clear:enabled", ApClearPolicy.PlanSignature(true));
        Assert.AreEqual("clear:disabled", ApClearPolicy.PlanSignature(false));
        Assert.IsFalse(string.IsNullOrEmpty(ApClearPolicy.PlanSignature(true)));
        Assert.AreNotEqual(
            ApClearPolicy.PlanSignature(true),
            ApClearPolicy.PlanSignature(false));
    }

    [TestMethod]
    public void NextUnclearedActorFollowsTheCatalogOrder()
    {
        Assert.AreEqual(100101, ApClearPolicy.NextUnclearedActor(Array.Empty<int>()));
        Assert.AreEqual(100201, ApClearPolicy.NextUnclearedActor(new[] { 100101 }));
        Assert.AreEqual(
            100301,
            ApClearPolicy.NextUnclearedActor(new[] { 100201, 100101 }));
        Assert.AreEqual(
            0,
            ApClearPolicy.NextUnclearedActor(ApClearCatalog.ActorIds));
        Assert.AreEqual(100101, ApClearPolicy.NextUnclearedActor(null));
    }

    [TestMethod]
    public void CompletionKeyPrefersTheStableRunIdThenTheRunSequence()
    {
        Assert.AreEqual("run:4985232", ApClearPolicy.CompletionKey("4985232", 7));
        Assert.AreEqual("seq:7", ApClearPolicy.CompletionKey(string.Empty, 7));
        Assert.AreEqual("seq:7", ApClearPolicy.CompletionKey(null, 7));
        Assert.AreEqual(string.Empty, ApClearPolicy.CompletionKey(string.Empty, 0));
        Assert.AreEqual(string.Empty, ApClearPolicy.CompletionKey(null, -1));

        // The same run sequence dedupes the poll snapshot and the drained event; a new
        // run object gets a new sequence and must not be suppressed.
        Assert.AreEqual(
            ApClearPolicy.CompletionKey(string.Empty, 4),
            ApClearPolicy.CompletionKey(string.Empty, 4));
        Assert.AreNotEqual(
            ApClearPolicy.CompletionKey(string.Empty, 4),
            ApClearPolicy.CompletionKey(string.Empty, 5));
    }

    [TestMethod]
    public void GoalClearReplayOnlyDiscardsAnAlreadyRecordedRestoredClear()
    {
        // The 1 Hz poll tags a live final-phase finish adopted. It was first observed
        // mid-run, so it is not restored and must advance total_clears even for a repeat.
        Assert.IsFalse(ApClearPolicy.GoalClearIsReplay(restored: false, actorWasAlreadyRecorded: false));
        Assert.IsFalse(ApClearPolicy.GoalClearIsReplay(restored: false, actorWasAlreadyRecorded: true));

        // A restored run (already resolved at its first observation) is a replay only
        // when this actor's clear was already recorded; its first-ever clear still counts.
        Assert.IsFalse(ApClearPolicy.GoalClearIsReplay(restored: true, actorWasAlreadyRecorded: false));
        Assert.IsTrue(ApClearPolicy.GoalClearIsReplay(restored: true, actorWasAlreadyRecorded: true));
    }
}
