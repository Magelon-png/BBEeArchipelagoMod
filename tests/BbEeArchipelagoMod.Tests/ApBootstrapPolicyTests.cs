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
