using System.Linq;
using BbEeArchipelagoMod.Fillers;
using BbEeArchipelagoMod.Items;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace BbEeArchipelagoMod.Tests;

[TestClass]
public sealed class ApFillerPolicyTests
{
    private static ApFillerDecision Decide(string? json, ApFillerAmounts? amounts = null)
        => ApFillerPolicy.EvaluateRequest(json, amounts);

    private static string Request(
        string boundary,
        string pending,
        bool inRun = true,
        string battleClass = "BattleBreed",
        bool finished = false,
        bool lobby = false,
        int flaskRemain = 2,
        int flaskMax = 3)
        => $"{{\"boundary\":\"{boundary}\"," +
           $"\"lobby\":{(lobby ? "true" : "false")}," +
           $"\"flaskRemain\":{flaskRemain}," +
           $"\"flaskMax\":{flaskMax}," +
           $"\"run\":{{\"inRun\":{(inRun ? "true" : "false")}," +
           $"\"battleClass\":\"{battleClass}\"," +
           $"\"finished\":{(finished ? "true" : "false")}}}," +
           $"\"pending\":[{pending}]}}";

    [TestMethod]
    public void RunTickAppliesExchangePointsAndOneRepairKit()
    {
        var decision = Decide(Request(
            ApFillerPolicy.RunTickBoundary,
            "{\"streamIndex\":2,\"kind\":\"ep\"},{\"streamIndex\":3,\"kind\":\"heal\"}," +
            "{\"streamIndex\":4,\"kind\":\"heal\"}"));

        Assert.IsTrue(decision.Ok);
        Assert.AreEqual(2, decision.Consumed.Count);
        Assert.IsTrue(decision.Effects.Any(e => e.Kind == ApItemKey.FillerExchangePoints));
        Assert.AreEqual(1, decision.Effects.Count(e => e.Kind == ApItemKey.FillerRepairKit));
        StringAssert.Contains(decision.Action, "ep at run tick");
        StringAssert.Contains(decision.Action, "repair kit at run tick");
    }

    [TestMethod]
    public void RunTickKeepsTheRepairKitWhileFlasksAreFull()
    {
        var decision = Decide(Request(
            ApFillerPolicy.RunTickBoundary,
            "{\"streamIndex\":3,\"kind\":\"heal\"}",
            flaskRemain: 3,
            flaskMax: 3));

        Assert.AreEqual(0, decision.Consumed.Count);
        StringAssert.Contains(decision.Action, "full");

        // Once a flask is used (remain < max) the same tick grants the queued kit.
        var refill = Decide(Request(
            ApFillerPolicy.RunTickBoundary,
            "{\"streamIndex\":3,\"kind\":\"heal\"}",
            flaskRemain: 2,
            flaskMax: 3));
        Assert.AreEqual(1, refill.Consumed.Count);
        Assert.AreEqual(3, refill.Consumed[0].StreamIndex);
    }

    [TestMethod]
    public void RoomLoadAddsOneRepairKitWhenFlasksAreNotFull()
    {
        var decision = Decide(Request(
            ApFillerPolicy.RunLoadBoundary,
            "{\"streamIndex\":3,\"kind\":\"heal\"},{\"streamIndex\":4,\"kind\":\"heal\"}"));

        Assert.IsTrue(decision.Ok);
        Assert.AreEqual(1, decision.Consumed.Count);
        Assert.AreEqual(3, decision.Consumed[0].StreamIndex);
        var effect = decision.Effects.Single();
        Assert.AreEqual(ApItemKey.FillerRepairKit, effect.Kind);
        Assert.AreEqual(1, effect.Charges);
        Assert.AreEqual(1, effect.Amount);
    }

    [TestMethod]
    public void RoomLoadKeepsTheRepairKitQueuedWhenFlasksAreFull()
    {
        var decision = Decide(Request(
            ApFillerPolicy.RunLoadBoundary,
            "{\"streamIndex\":7,\"kind\":\"heal\"}",
            flaskRemain: 3,
            flaskMax: 3));

        Assert.AreEqual(0, decision.Consumed.Count);
        Assert.AreEqual(0, decision.Effects.Count);
        StringAssert.Contains(decision.Action, "full");
    }

    [TestMethod]
    public void RoomLoadKeepsTheRepairKitQueuedWhenFactsAreUnavailable()
    {
        var decision = Decide(Request(
            ApFillerPolicy.RunLoadBoundary,
            "{\"streamIndex\":7,\"kind\":\"heal\"}",
            flaskRemain: -1,
            flaskMax: -1));

        Assert.AreEqual(0, decision.Consumed.Count);
        StringAssert.Contains(decision.Action, "unavailable");
    }

    [TestMethod]
    public void RoomLoadDoesNotConsumeExchangePointsOrMindCurrencies()
    {
        var decision = Decide(Request(
            ApFillerPolicy.RunLoadBoundary,
            "{\"streamIndex\":1,\"kind\":\"ep\"},{\"streamIndex\":2,\"kind\":\"ap\"}," +
            "{\"streamIndex\":3,\"kind\":\"frag\"}"));

        Assert.AreEqual(0, decision.Consumed.Count);
        Assert.AreEqual(0, decision.Effects.Count);
    }

    [TestMethod]
    public void RoomStartSumsEveryQueuedExchangePointsReceipt()
    {
        var decision = Decide(Request(
            ApFillerPolicy.StageInitBoundary,
            "{\"streamIndex\":3,\"kind\":\"ep\"},{\"streamIndex\":5,\"kind\":\"ep\"}"));

        Assert.IsTrue(decision.Ok);
        Assert.AreEqual(2, decision.Consumed.Count);
        CollectionAssert.AreEquivalent(new[] { 3, 5 }, decision.Consumed.Select(c => c.StreamIndex).ToArray());
        var effect = decision.Effects.Single(e => e.Kind == ApItemKey.FillerExchangePoints);
        Assert.AreEqual(2, effect.Charges);
        Assert.AreEqual(400, effect.Amount);
    }

    [TestMethod]
    public void RoomStartDoesNotConsumeTheRepairKitOrMindCurrencies()
    {
        var decision = Decide(Request(
            ApFillerPolicy.StageInitBoundary,
            "{\"streamIndex\":1,\"kind\":\"heal\"},{\"streamIndex\":2,\"kind\":\"ap\"}," +
            "{\"streamIndex\":3,\"kind\":\"frag\"}"));

        Assert.AreEqual(0, decision.Consumed.Count);
        Assert.AreEqual(0, decision.Effects.Count);
    }

    [TestMethod]
    public void LobbyTickSumsAbilityPointsAndFragments()
    {
        var decision = Decide(Request(
            ApFillerPolicy.MetaBoundary,
            "{\"streamIndex\":1,\"kind\":\"ap\"},{\"streamIndex\":2,\"kind\":\"ap\"}," +
            "{\"streamIndex\":3,\"kind\":\"frag\"}",
            inRun: false,
            battleClass: "BattleLobby",
            lobby: true));

        Assert.IsTrue(decision.Ok);
        Assert.AreEqual(3, decision.Consumed.Count);
        Assert.AreEqual(20000, decision.Effects.Single(e => e.Kind == ApItemKey.FillerAbilityPoints).Amount);
        Assert.AreEqual(2, decision.Effects.Single(e => e.Kind == ApItemKey.FillerFragments).Amount);
    }

    [TestMethod]
    public void LobbyTickNeverConsumesRunScopedFillers()
    {
        var decision = Decide(Request(
            ApFillerPolicy.MetaBoundary,
            "{\"streamIndex\":1,\"kind\":\"ep\"},{\"streamIndex\":2,\"kind\":\"heal\"}",
            inRun: false,
            battleClass: "BattleLobby",
            lobby: true));

        Assert.AreEqual(0, decision.Consumed.Count);
        Assert.AreEqual(0, decision.Effects.Count);
    }

    [TestMethod]
    public void MindCurrenciesWaitOutsideTheLobby()
    {
        var inRun = Decide(Request(
            ApFillerPolicy.MetaBoundary,
            "{\"streamIndex\":1,\"kind\":\"ap\"}",
            inRun: true,
            lobby: true));
        Assert.AreEqual(0, inRun.Consumed.Count);

        var notLobby = Decide(Request(
            ApFillerPolicy.MetaBoundary,
            "{\"streamIndex\":1,\"kind\":\"ap\"}",
            inRun: false,
            battleClass: "BattleLobby",
            lobby: false));
        Assert.AreEqual(0, notLobby.Consumed.Count);
    }

    [TestMethod]
    public void RunBoundariesRequireAnIndividualBreedRun()
    {
        var notRun = Decide(Request(
            ApFillerPolicy.RunLoadBoundary,
            "{\"streamIndex\":1,\"kind\":\"heal\"}",
            inRun: false,
            battleClass: "BattleLobby"));
        Assert.AreEqual(0, notRun.Consumed.Count);

        var wrongMode = Decide(Request(
            ApFillerPolicy.RunLoadBoundary,
            "{\"streamIndex\":1,\"kind\":\"heal\"}",
            battleClass: "BattleTeamBreed"));
        Assert.AreEqual(0, wrongMode.Consumed.Count);

        var finished = Decide(Request(
            ApFillerPolicy.RunLoadBoundary,
            "{\"streamIndex\":1,\"kind\":\"heal\"}",
            finished: true));
        Assert.AreEqual(0, finished.Consumed.Count);

        var epFinished = Decide(Request(
            ApFillerPolicy.StageInitBoundary,
            "{\"streamIndex\":1,\"kind\":\"ep\"}",
            finished: true));
        Assert.AreEqual(0, epFinished.Consumed.Count);
    }

    [TestMethod]
    public void UnknownBoundaryFailsClosed()
    {
        var decision = Decide(Request("results", "{\"streamIndex\":1,\"kind\":\"ep\"}"));
        Assert.IsFalse(decision.Ok);
        Assert.IsTrue(decision.Errors.Count > 0);
    }

    [TestMethod]
    public void UnknownKindIsDroppedWithAnError()
    {
        var decision = Decide(Request(
            ApFillerPolicy.StageInitBoundary,
            "{\"streamIndex\":4,\"kind\":\"coin\"}"));

        Assert.AreEqual(1, decision.Consumed.Count);
        Assert.AreEqual(4, decision.Consumed[0].StreamIndex);
        Assert.AreEqual(0, decision.Effects.Count);
        Assert.IsTrue(decision.Errors.Count > 0);
    }

    [TestMethod]
    public void ConfiguredAmountsAreUsed()
    {
        var amounts = new ApFillerAmounts { Ep = 7, Ap = 11, Frag = 13 };
        var ep = Decide(
            Request(ApFillerPolicy.StageInitBoundary, "{\"streamIndex\":1,\"kind\":\"ep\"}"),
            amounts);
        Assert.AreEqual(7, ep.Effects.Single().Amount);

        var meta = Decide(
            Request(
                ApFillerPolicy.MetaBoundary,
                "{\"streamIndex\":2,\"kind\":\"ap\"},{\"streamIndex\":3,\"kind\":\"frag\"}",
                inRun: false,
                battleClass: "BattleLobby",
                lobby: true),
            amounts);
        Assert.AreEqual(11, meta.Effects.Single(e => e.Kind == ApItemKey.FillerAbilityPoints).Amount);
        Assert.AreEqual(13, meta.Effects.Single(e => e.Kind == ApItemKey.FillerFragments).Amount);
    }

    [TestMethod]
    public void HugeReceiptCountsDoNotOverflow()
    {
        var pending = string.Join(",", Enumerable.Range(0, 5000)
            .Select(index => $"{{\"streamIndex\":{index},\"kind\":\"ap\"}}"));

        var decision = Decide(Request(
            ApFillerPolicy.MetaBoundary,
            pending,
            inRun: false,
            battleClass: "BattleLobby",
            lobby: true));

        Assert.AreEqual(5000, decision.Consumed.Count);
        var effect = decision.Effects.Single();
        Assert.AreEqual(50_000_000, effect.Amount);
        Assert.AreEqual(0, decision.Errors.Count);
    }

    [TestMethod]
    public void EvaluateSerializesCamelCase()
    {
        var json = ApFillerPolicy.Evaluate(
            Request(ApFillerPolicy.RunLoadBoundary, "{\"streamIndex\":1,\"kind\":\"heal\"}"),
            null);

        StringAssert.Contains(json, "\"ok\":true");
        StringAssert.Contains(json, "\"consumed\":[{\"streamIndex\":1,\"kind\":\"heal\"}]");
        StringAssert.Contains(json, "\"effects\":[{\"kind\":\"heal\",\"charges\":1,\"amount\":1}]");
    }

    [TestMethod]
    public void FillerStateUpdateParsesConsumedIndexes()
    {
        Assert.IsTrue(ApFillerStateUpdate.TryParse(
            "{\"consumed\":[3,7,7,-1],\"action\":\"room load\"}",
            out var update,
            out _));

        CollectionAssert.AreEqual(new[] { 3, 7 }, update.Consumed.ToArray());
        Assert.AreEqual("room load", update.Action);

        Assert.IsTrue(ApFillerStateUpdate.TryParse("{}", out var empty, out _));
        Assert.AreEqual(0, empty.Consumed.Count);

        Assert.IsFalse(ApFillerStateUpdate.TryParse("{\"consumed\":\"x\"}", out _, out var error));
        StringAssert.Contains(error, "consumed");
    }

    [TestMethod]
    public void FillerHandlerRejectsAnUnknownKind()
    {
        var handler = new ApFillerItemHandler();
        var ledger = ApItemLedger.Create("seed", 0, 1, "Player", 100101);

        Assert.IsTrue(ApItemKey.TryParse("bbee_item_filler_ap", out var parsed));
        var accepted = handler.Apply(new ApItemContext(
            new ApItemRecord(6205003, 1, 1, 0),
            parsed,
            1,
            ledger,
            "Filler: AP"));
        Assert.AreEqual(ApItemApplyStatus.Applied, accepted.Status);

        var unknown = parsed with { FillerKind = "coin" };
        var rejected = handler.Apply(new ApItemContext(
            new ApItemRecord(6205003, 1, 1, 0),
            unknown,
            2,
            ledger,
            "Filler: coin"));
        Assert.AreEqual(ApItemApplyStatus.Reject, rejected.Status);
    }
}
