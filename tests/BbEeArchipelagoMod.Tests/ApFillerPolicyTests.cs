using System.Linq;
using BbEeArchipelagoMod.Client;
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
        string pending = "",
        bool inRun = true,
        string battleClass = "BattleBreed",
        bool finished = false,
        bool lobby = false,
        bool restored = false,
        bool granted = false,
        int receivedEp = 0,
        int receivedHeal = 0)
        => $"{{\"boundary\":\"{boundary}\"," +
           $"\"lobby\":{(lobby ? "true" : "false")}," +
           $"\"received\":{{\"ep\":{receivedEp},\"heal\":{receivedHeal}}}," +
           $"\"run\":{{\"inRun\":{(inRun ? "true" : "false")}," +
           $"\"battleClass\":\"{battleClass}\"," +
           $"\"finished\":{(finished ? "true" : "false")}," +
           $"\"restored\":{(restored ? "true" : "false")}," +
           $"\"granted\":{(granted ? "true" : "false")}}}," +
           $"\"pending\":[{pending}]}}";

    [TestMethod]
    public void SessionStartGrantsTheReceivedAmountsWithoutConsuming()
    {
        var decision = Decide(Request(
            ApFillerPolicy.RunStartBoundary,
            receivedEp: 3,
            receivedHeal: 2));

        Assert.IsTrue(decision.Ok);
        Assert.AreEqual(0, decision.Consumed.Count);
        Assert.AreEqual(2, decision.Effects.Count);
        var ep = decision.Effects.Single(e => e.Kind == ApItemKey.FillerExchangePoints);
        Assert.AreEqual(3, ep.Charges);
        Assert.AreEqual(600, ep.Amount);
        var heal = decision.Effects.Single(e => e.Kind == ApItemKey.FillerRepairKit);
        Assert.AreEqual(2, heal.Charges);
        Assert.AreEqual(2, heal.Amount);
        StringAssert.Contains(decision.Action, "ep at session start");
        StringAssert.Contains(decision.Action, "repair kits at session start");
    }

    [TestMethod]
    public void ZeroReceivedIsANoOp()
    {
        var decision = Decide(Request(ApFillerPolicy.RunStartBoundary));

        Assert.IsTrue(decision.Ok);
        Assert.AreEqual(0, decision.Consumed.Count);
        Assert.AreEqual(0, decision.Effects.Count);
        StringAssert.Contains(decision.Action, "no permanent filler received");
    }

    [TestMethod]
    public void RestoredSessionIsSkipped()
    {
        var decision = Decide(Request(
            ApFillerPolicy.RunStartBoundary,
            restored: true,
            receivedEp: 3,
            receivedHeal: 2));

        Assert.IsTrue(decision.Ok);
        Assert.AreEqual(0, decision.Effects.Count);
        StringAssert.Contains(decision.Action, "restored");
    }

    [TestMethod]
    public void AlreadyGrantedSessionIsSkipped()
    {
        var decision = Decide(Request(
            ApFillerPolicy.RunStartBoundary,
            granted: true,
            receivedEp: 3));

        Assert.IsTrue(decision.Ok);
        Assert.AreEqual(0, decision.Effects.Count);
        StringAssert.Contains(decision.Action, "already applied");
    }

    [TestMethod]
    public void SessionBoundariesRequireAnIndividualRun()
    {
        var notRun = Decide(Request(ApFillerPolicy.RunStartBoundary, inRun: false));
        Assert.AreEqual(0, notRun.Effects.Count);

        var wrongMode = Decide(Request(
            ApFillerPolicy.RunStartBoundary,
            battleClass: "BattleTeamBreed",
            receivedEp: 1));
        Assert.AreEqual(0, wrongMode.Effects.Count);

        var finished = Decide(Request(
            ApFillerPolicy.RunStartBoundary,
            finished: true,
            receivedEp: 1));
        Assert.AreEqual(0, finished.Effects.Count);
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
    public void LobbyTickNeverConsumesPermanentFillers()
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
            ApFillerPolicy.MetaBoundary,
            "{\"streamIndex\":4,\"kind\":\"coin\"}",
            inRun: false,
            battleClass: "BattleLobby",
            lobby: true));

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
            Request(ApFillerPolicy.RunStartBoundary, receivedEp: 2),
            amounts);
        Assert.AreEqual(14, ep.Effects.Single().Amount);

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
    public void HugeReceivedCountsDoNotOverflow()
    {
        var decision = Decide(Request(
            ApFillerPolicy.RunStartBoundary,
            receivedEp: 2_000_000_000));

        Assert.AreEqual(0, decision.Consumed.Count);
        var effect = decision.Effects.Single();
        Assert.AreEqual(2_000_000_000, effect.Charges);
        Assert.AreEqual(400_000_000_000, effect.Amount);
        Assert.AreEqual(0, decision.Errors.Count);
    }

    [TestMethod]
    public void CountReceivedInPrefixCountsOnlyPermanentFillers()
    {
        var slot = TestFixtures.ParseFixture();
        var stream = new ApItemStream();
        Assert.AreEqual(
            ApItemStreamUpdate.Replaced,
            stream.Accept(0, new[]
            {
                new ApItemRecord(6205001, 1, 1, 0), // ep
                new ApItemRecord(6205002, 1, 1, 0), // heal
                new ApItemRecord(6205003, 1, 1, 0), // ap
                new ApItemRecord(6205001, 1, 1, 0)  // ep
            }));

        var all = ApFillerPolicy.CountReceivedInPrefix(stream.Items, slot, 4);
        Assert.AreEqual(2, all.ExchangePoints);
        Assert.AreEqual(1, all.RepairKits);

        var prefix = ApFillerPolicy.CountReceivedInPrefix(stream.Items, slot, 2);
        Assert.AreEqual(1, prefix.ExchangePoints);
        Assert.AreEqual(1, prefix.RepairKits);

        var none = ApFillerPolicy.CountReceivedInPrefix(stream.Items, slot, 0);
        Assert.AreEqual(0, none.ExchangePoints);
        Assert.AreEqual(0, none.RepairKits);
    }

    [TestMethod]
    public void EvaluateSerializesCamelCase()
    {
        var json = ApFillerPolicy.Evaluate(
            Request(ApFillerPolicy.RunStartBoundary, receivedEp: 1),
            null);

        StringAssert.Contains(json, "\"ok\":true");
        StringAssert.Contains(json, "\"consumed\":[]");
        StringAssert.Contains(json, "\"effects\":[{\"kind\":\"ep\",\"charges\":1,\"amount\":200}]");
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
