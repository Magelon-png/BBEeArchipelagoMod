using System.Linq;
using BbEeArchipelagoMod.Bosses;
using BbEeArchipelagoMod.Items;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace BbEeArchipelagoMod.Tests;

[TestClass]
public sealed class BossRoutePolicyTests
{
    private const string ValidRoute = """
    {
      "outcome": "route",
      "runId": "1700000000",
      "actorId": 100101,
      "dungeonId": 1001,
      "modeId": 1,
      "seed": 12345,
      "entries": [
        { "phase": 1, "stageIndex": 5, "roomType": 6, "theme": 111, "stageIdx": "Stage01/boss_mountain", "bossId": 350601, "name": "Watcher" },
        { "phase": 2, "stageIndex": 5, "roomType": 6, "theme": 123, "stageIdx": "Stage03/boss_gss", "bossId": 353101, "name": "Sand Serpent" }
      ]
    }
    """;

    [TestMethod]
    public void ValidPayloadParsesAndSortsEntries()
    {
        Assert.IsTrue(ApBossRouteUpdate.TryParse(ValidRoute, out var route, out var error), error);

        Assert.AreEqual("1700000000", route!.RunId);
        Assert.AreEqual(100101, route.ActorId);
        Assert.AreEqual(1001, route.DungeonId);
        Assert.AreEqual(1, route.ModeId);
        Assert.AreEqual(12345, route.Seed);
        Assert.AreEqual(2, route.Entries.Count);
        Assert.AreEqual(1, route.Entries[0].Phase);
        Assert.AreEqual("Stage03/boss_gss", route.Entries[1].StageIdx);
    }

    [TestMethod]
    public void PhaseFiveAndSixAreRejected()
    {
        foreach (var phase in new[] { 0, 5, 6 })
        {
            var json = ValidRoute.Replace(
                "\"phase\": 1, \"stageIndex\": 5",
                $"\"phase\": {phase}, \"stageIndex\": 5");
            Assert.IsFalse(ApBossRouteUpdate.TryParse(json, out _, out var error), phase.ToString());
            StringAssert.Contains(error, "phase");
        }
    }

    [TestMethod]
    public void NonBossRoomAndDuplicateEntriesAreRejected()
    {
        var fight = ValidRoute.Replace("\"roomType\": 6", "\"roomType\": 1");
        Assert.IsFalse(ApBossRouteUpdate.TryParse(fight, out _, out var roomError));
        StringAssert.Contains(roomError, "room type");

        var duplicate = ValidRoute.Replace(
            "\"phase\": 2, \"stageIndex\": 5, \"roomType\": 6, \"theme\": 123, \"stageIdx\": \"Stage03/boss_gss\", \"bossId\": 353101, \"name\": \"Sand Serpent\"",
            "\"phase\": 1, \"stageIndex\": 5, \"roomType\": 6, \"theme\": 111, \"stageIdx\": \"Stage01/boss_mountain\", \"bossId\": 350601, \"name\": \"Watcher\"");
        Assert.IsFalse(ApBossRouteUpdate.TryParse(duplicate, out _, out var duplicateError));
        StringAssert.Contains(duplicateError, "repeats");
    }

    [TestMethod]
    public void MissingRunIdAndEmptyEntriesAreRejected()
    {
        Assert.IsFalse(ApBossRouteUpdate.TryParse("{}", out _, out var runError));
        StringAssert.Contains(runError, "runId");

        Assert.IsFalse(ApBossRouteUpdate.TryParse(
            "{\"runId\":\"1\",\"entries\":[]}",
            out _,
            out var emptyError));
        StringAssert.Contains(emptyError, "no valid entries");
    }

    [TestMethod]
    public void PlanSignatureChangesOnlyWhenTheRouteChanges()
    {
        Assert.AreEqual("disabled", ApBossPolicy.PlanSignature(false));
        Assert.AreEqual("bosses:route:none", ApBossRoutePolicy.PlanSignature(true, null));
        Assert.IsTrue(ApBossRouteUpdate.TryParse(ValidRoute, out var route, out var error), error);
        var first = ApBossRoutePolicy.PlanSignature(true, route);
        var second = ApBossRoutePolicy.PlanSignature(true, route);
        Assert.AreEqual(first, second);
        StringAssert.Contains(first, "1700000000");

        route!.Entries.RemoveAt(1);
        Assert.AreNotEqual(first, ApBossRoutePolicy.PlanSignature(true, route));
    }

    [TestMethod]
    public void RowsGroupDistinctThemeNamesPerZone()
    {
        Assert.IsTrue(ApBossRouteUpdate.TryParse(ValidRoute, out var route, out var error), error);
        route!.Entries.Add(new ApLedgerBossRouteEntry
        {
            Phase = 2,
            StageIndex = 5,
            RoomType = 6,
            Theme = 124,
            StageIdx = "Stage03/boss_bigtree",
            BossId = 353001,
            Name = "Tree of Origin"
        });

        var rows = ApBossRoutePolicy.Rows(route);
        Assert.AreEqual(2, rows.Count);
        Assert.AreEqual("Watcher", rows[0].Bosses);
        Assert.AreEqual("Sand Serpent / Tree of Origin", rows[1].Bosses);
    }

    [TestMethod]
    public void IsCurrentRunComparesTheReloadStableIdentity()
    {
        Assert.IsTrue(ApBossRouteUpdate.TryParse(ValidRoute, out var route, out var error), error);
        Assert.IsTrue(ApBossRoutePolicy.IsCurrentRun(route, "1700000000"));
        Assert.IsFalse(ApBossRoutePolicy.IsCurrentRun(route, "1700000001"));
    }
}
