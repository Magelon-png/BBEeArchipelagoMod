using System.Linq;
using System.Text.Json;
using BbEeArchipelagoMod.Bootstrap;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace BbEeArchipelagoMod.Tests;

[TestClass]
public sealed class ApBootstrapPolicyTests
{
    [TestMethod]
    public void DisabledTouchesNothing()
    {
        var decision = ApBootstrapPolicy.Decide(Input(armed: false));

        Assert.IsFalse(decision.SkipTutorial);
        Assert.IsFalse(decision.SkipActiveTutorialBattle);
        Assert.IsFalse(decision.OpenLobby);
        Assert.IsFalse(decision.BlockPrepRoom);
        Assert.AreEqual(ApBootstrapPolicy.LabelDisabled, decision.Label);
        Assert.IsFalse(decision.ShouldAct);
    }

    [TestMethod]
    public void DisabledIgnoresAnActiveTutorialBattle()
    {
        var decision = ApBootstrapPolicy.Decide(Input(
            armed: false,
            tutorialBattleActive: true,
            ownedActorCount: 0));

        Assert.IsFalse(decision.SkipActiveTutorialBattle);
        Assert.IsFalse(decision.BlockPrepRoom);
        Assert.AreEqual(ApBootstrapPolicy.LabelDisabled, decision.Label);
    }

    [TestMethod]
    public void SaveNotLoadedWaits()
    {
        var decision = ApBootstrapPolicy.Decide(Input(saveLoaded: false));

        Assert.AreEqual(ApBootstrapPolicy.LabelWaitForSave, decision.Label);
        Assert.IsFalse(decision.ShouldAct);
        Assert.IsFalse(decision.BlockPrepRoom);
    }

    [TestMethod]
    public void LoginNotSeenWaitsForTheGuideMap()
    {
        var decision = ApBootstrapPolicy.Decide(Input(loginSeen: false));

        Assert.AreEqual(ApBootstrapPolicy.LabelWaitForLogin, decision.Label);
        Assert.IsFalse(decision.SkipTutorial);
        Assert.IsFalse(decision.OpenLobby);
        Assert.IsFalse(decision.BlockPrepRoom);
    }

    [TestMethod]
    public void AFreshTutorialAndLobbySaveDoesBoth()
    {
        var decision = ApBootstrapPolicy.Decide(Input());

        Assert.IsTrue(decision.SkipTutorial);
        Assert.IsTrue(decision.OpenLobby);
        Assert.AreEqual(ApBootstrapPolicy.LabelTutorialAndLobby, decision.Label);
        Assert.IsTrue(decision.ShouldAct);
    }

    [TestMethod]
    public void AnAlreadySkippedTutorialStillOpensTheFreshLobby()
    {
        var decision = ApBootstrapPolicy.Decide(Input(guideNewbie: 1));

        Assert.IsFalse(decision.SkipTutorial);
        Assert.IsTrue(decision.OpenLobby);
        Assert.AreEqual(ApBootstrapPolicy.LabelLobby, decision.Label);
    }

    [TestMethod]
    public void AnAlreadyBootstrapSaveDoesNothing()
    {
        var decision = ApBootstrapPolicy.Decide(Input(
            guideNewbie: 1,
            lobbyApplied: true));

        Assert.IsFalse(decision.ShouldAct);
        Assert.AreEqual(ApBootstrapPolicy.LabelReady, decision.Label);
    }

    [TestMethod]
    public void AProgressedSaveIsNeverReopened()
    {
        var decision = ApBootstrapPolicy.Decide(Input(
            guideNewbie: 1,
            normalTryTimes: 1));

        Assert.IsFalse(decision.OpenLobby);
        Assert.AreEqual(ApBootstrapPolicy.LabelReady, decision.Label);
    }

    [TestMethod]
    public void NoBaseActorBlocksThePrepRoom()
    {
        var decision = ApBootstrapPolicy.Decide(Input(
            guideNewbie: 1,
            ownedActorCount: 0,
            lobbyApplied: true));

        Assert.IsTrue(decision.BlockPrepRoom);
        Assert.AreEqual(ApBootstrapPolicy.LabelPrepBlocked, decision.Label);
    }

    [TestMethod]
    public void NoBaseActorDoesNotPreventTheTutorialSkipOrLobby()
    {
        var decision = ApBootstrapPolicy.Decide(Input(
            guideNewbie: 0,
            ownedActorCount: 0));

        Assert.IsTrue(decision.SkipTutorial);
        Assert.IsTrue(decision.OpenLobby);
        Assert.IsTrue(decision.BlockPrepRoom);
    }

    [TestMethod]
    public void AnActiveTutorialBattleUsesTheLateFallbackBeforeLoginSeen()
    {
        var decision = ApBootstrapPolicy.Decide(Input(
            loginSeen: false,
            tutorialBattleActive: true,
            ownedActorCount: 1));

        Assert.IsTrue(decision.SkipActiveTutorialBattle);
        Assert.IsFalse(decision.SkipTutorial);
        Assert.IsFalse(decision.OpenLobby);
        Assert.AreEqual(ApBootstrapPolicy.LabelLateTutorial, decision.Label);
    }

    [TestMethod]
    public void TheLateFallbackDoesNotOverrideThePrepGuard()
    {
        var decision = ApBootstrapPolicy.Decide(Input(
            loginSeen: false,
            tutorialBattleActive: true,
            ownedActorCount: 0));

        Assert.IsTrue(decision.SkipActiveTutorialBattle);
        Assert.IsTrue(decision.BlockPrepRoom);
    }

    [TestMethod]
    public void EvaluateReturnsTheActionBooleans()
    {
        var json = ApBootstrapPolicy.Evaluate(JsonSerializer.Serialize(new
        {
            enabled = true,
            saveLoaded = true,
            loginSeen = true,
            tutorialBattleActive = false,
            guideNewbie = 0,
            normalTryTimes = 0,
            ownedActorCount = 1,
            lobbyApplied = false
        }));

        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;

        Assert.IsTrue(root.GetProperty("ok").GetBoolean());
        Assert.AreEqual(ApBootstrapPolicy.LabelTutorialAndLobby, root.GetProperty("decision").GetString());
        Assert.IsTrue(root.GetProperty("skipTutorial").GetBoolean());
        Assert.IsTrue(root.GetProperty("openLobby").GetBoolean());
        Assert.IsFalse(root.GetProperty("blockPrep").GetBoolean());
    }

    [TestMethod]
    public void AMalformedRequestNeverEnablesAnAction()
    {
        foreach (var request in new[] { null, "", "{", "[]", "{\"enabled\":\"yes\"}" })
        {
            var json = ApBootstrapPolicy.Evaluate(request);
            using var document = JsonDocument.Parse(json);
            var root = document.RootElement;

            Assert.IsFalse(root.GetProperty("skipTutorial").GetBoolean(), request);
            Assert.IsFalse(root.GetProperty("skipActiveBattle").GetBoolean(), request);
            Assert.IsFalse(root.GetProperty("openLobby").GetBoolean(), request);
        }
    }

    [TestMethod]
    public void TheGuidePlanIsEveryPcCompletionFlag()
    {
        var guides = ApBootstrapPolicy.GuidePlan;

        Assert.AreEqual(54, guides.Count);
        Assert.AreEqual(54, guides.Select(guide => guide.Key).Distinct().Count());
        Assert.IsTrue(guides.All(guide => guide.Value > 0));
        Assert.AreEqual(1, guides.Single(guide => guide.Key == "GuideNewbie").Value);
        Assert.AreEqual(4, guides.Single(guide => guide.Key == "GuideBreed").Value);
        Assert.AreEqual(3, guides.Single(guide => guide.Key == "TipChangeHeat").Value);
        Assert.AreEqual(3, guides.Single(guide => guide.Key == "TipJumpDown").Value);
        Assert.AreEqual(3, guides.Single(guide => guide.Key == "TipJumpDownEx").Value);

        // The 19 non-PC keys and the zero-value row are excluded.
        foreach (var excluded in new[]
                 {
                     "BreedResult", "ConsoleFinalBossPrepare", "ConsoleTipCellsFinished",
                     "ConsoleTipDBSGuideOpen", "ConsoleTipIceyFinished", "FirstLobbyEnter",
                     "GuideBreedConsole", "LargeScreen", "PlotConsole", "TipChangeHeatConsole",
                     "TipChipOpen", "TipCoopBreedConsole", "TipCrossOverOpenConsole",
                     "TipDoubleBless", "TipHeatOpenConsole", "TipOverload",
                     "TipShowStage3BUnlockTipArcPlot", "TipToGetPlotConsole", "UnlockFirstActor",
                     "TeamPvePhaseFiveFinalBossSelectTip"
                 })
        {
            Assert.IsFalse(guides.Any(guide => guide.Key == excluded), excluded);
        }
    }

    [TestMethod]
    public void TheQuestPlanIsTheSafeThirtyFiveQuestSubset()
    {
        var plan = ApBootstrapPolicy.QuestPlan;

        Assert.AreEqual(35, plan.Count);
        Assert.AreEqual(35, plan.Distinct().Count());
        CollectionAssert.AreEqual(
            new[] { 1, 2, 3, 4, 5, 6, 61, 7, 8, 9, 10, 11, 12 },
            plan.Take(13).ToArray(),
            "main quests must follow MainQuestList order");
        CollectionAssert.IsSubsetOf(
            new[] { 1001, 1002, 1003, 1004, 1005, 1006, 1007, 1008, 1009, 1010, 1011, 1012 },
            plan.ToArray());
        CollectionAssert.IsSubsetOf(
            new[] { 2000, 2001, 2002, 2003, 2004, 2005, 2006, 2007 },
            plan.ToArray());
        CollectionAssert.IsSubsetOf(new[] { 3100, 3101 }, plan.ToArray());

        foreach (var excluded in new[]
                 {
                     14, 15, 16, 17, 18, 19, 20, 21, 22, 23, 24, 25, 26, 27,
                     28, 29, 30, 31, 32, 231, 271, 3000, 3001, 3002, 3003,
                     6001, 6002, 6003, 6004, 6005, 6006, 6007, 6008, 6009, 6010, 6011
                 })
        {
            Assert.IsFalse(plan.Contains(excluded), excluded.ToString());
        }
    }

    [TestMethod]
    public void TheQuestAuditAndOmittedSetsAreConsistent()
    {
        Assert.AreEqual(71, ApBootstrapPolicy.PcQuestIds.Count);
        Assert.AreEqual(71, ApBootstrapPolicy.PcQuestIds.Distinct().Count());
        Assert.AreEqual(36, ApBootstrapPolicy.OmittedQuestIds.Count);
        Assert.AreEqual(
            71,
            ApBootstrapPolicy.QuestPlan.Concat(ApBootstrapPolicy.OmittedQuestIds).Distinct().Count());
        CollectionAssert.IsSubsetOf(
            ApBootstrapPolicy.QuestPlan.ToArray(),
            ApBootstrapPolicy.PcQuestIds.ToArray());
    }

    [TestMethod]
    public void TheDialoguePlanIncludesTheLobbyScreenDialogues()
    {
        CollectionAssert.AreEqual(
            new[] { 30000, 90200, 90301 },
            ApBootstrapPolicy.DialogueIds.ToArray());
    }

    private static ApBootstrapInput Input(
        bool armed = true,
        bool saveLoaded = true,
        bool loginSeen = true,
        bool tutorialBattleActive = false,
        int guideNewbie = 0,
        int normalTryTimes = 0,
        int ownedActorCount = 1,
        bool lobbyApplied = false)
        => new(
            Armed: armed,
            SaveLoaded: saveLoaded,
            LoginSeen: loginSeen,
            TutorialBattleActive: tutorialBattleActive,
            GuideNewbie: guideNewbie,
            NormalTryTimes: normalTryTimes,
            OwnedActorCount: ownedActorCount,
            LobbyApplied: lobbyApplied);
}
