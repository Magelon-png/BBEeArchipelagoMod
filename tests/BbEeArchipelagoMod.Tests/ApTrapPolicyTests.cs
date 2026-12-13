using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using BbEeArchipelagoMod.Traps;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace BbEeArchipelagoMod.Tests;

[TestClass]
public sealed class ApTrapPolicyTests
{
    private static ApTrapCatalog LoadCatalog()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "Fixtures", "traps.json");
        var catalog = ApTrapCatalog.Parse(File.ReadAllText(path), out var warnings);
        Assert.AreEqual(0, warnings.Count, string.Join("; ", warnings));
        Assert.AreEqual(15, catalog.Traps.Count);
        return catalog;
    }

    private static int[] AllBuffIds(ApTrapCatalog catalog)
        => catalog.Traps.Select(trap => trap.BuffId).ToArray();

    private static ApTrapDecision Evaluate(ApTrapCatalog catalog, string json)
        => JsonSerializer.Deserialize<ApTrapDecision>(
               ApTrapPolicy.Evaluate(json, catalog),
               new JsonSerializerOptions { PropertyNameCaseInsensitive = true })!;

    private static string Request(
        string eventName,
        int roomCounter = 0,
        string lastRoomKey = "",
        object[]? pending = null,
        object[]? active = null,
        int[]? valid = null,
        int[]? foreign = null,
        bool inRun = true,
        bool finished = false,
        int phaseIndex = 1,
        int stageIndex = 1,
        string battleClass = "BattleBreed",
        int seed = 7)
        => JsonSerializer.Serialize(new
        {
            enabled = true,
            @event = eventName,
            seed,
            run = new
            {
                inRun,
                actorId = 100201,
                dungeonId = 1002,
                phaseIndex,
                stageIndex,
                maxPhase = 4,
                finished,
                battleClass
            },
            roomCounter,
            lastRoomKey,
            pending = pending ?? Array.Empty<object>(),
            active = active ?? Array.Empty<object>(),
            validBuffIds = valid ?? Array.Empty<int>(),
            foreignBuffIds = foreign ?? Array.Empty<int>()
        });

    [TestMethod]
    public void CatalogLoadsTheFifteenPoolOneDebuffs()
    {
        var catalog = LoadCatalog();

        Assert.AreEqual(8002, catalog.Traps.Single(trap => trap.Id == "mp_drought").BuffId);
        Assert.AreEqual(3, catalog.Traps.Single(trap => trap.Id == "glass_frame").Severity);
        Assert.IsTrue(catalog.Traps.Single(trap => trap.Id == "glass_frame").Allows(ApTrapTier.Short));
        Assert.IsTrue(catalog.Traps.Single(trap => trap.Id == "glass_frame").Allows(ApTrapTier.Burst));
        Assert.IsFalse(catalog.Traps.Single(trap => trap.Id == "glass_frame").Allows(ApTrapTier.Zone));
        Assert.IsTrue(catalog.TryGet("mp_drought", out var trap));
        Assert.IsTrue(trap.Allows(ApTrapTier.Run));
        Assert.IsTrue(catalog.TryGet("intermittent_butterflies", out var butterflies));
        Assert.IsFalse(butterflies.Disabled);
        Assert.IsFalse(catalog.Traps.Any(trap => trap.Disabled));
        Assert.IsFalse(catalog.TryGet("unknown", out _));
        Assert.AreEqual("for 5 rooms", ApTrapCatalog.DurationText(ApTrapTier.Burst));
        Assert.AreEqual(ApTrapTier.Burst, ApTrapCatalog.ParseTier("burst"));
        Assert.AreEqual(ApTrapTier.Zone, ApTrapCatalog.ParseTier("zone"));
    }

    [TestMethod]
    public void DisabledTrapIsNeverSelectedAndIsRemovedFromActive()
    {
        const string json = """
        {
          "version": 1,
          "traps": [
            { "id": "enabled_trap", "display": "Enabled", "severity": 1, "tiers": ["short", "run"], "effects": [{ "kind": "san_debuff", "buffId": 9101 }] },
            { "id": "disabled_trap", "display": "Disabled", "severity": 1, "tiers": ["short", "run"], "disabled": true, "effects": [{ "kind": "san_debuff", "buffId": 9102 }] }
          ]
        }
        """;
        var catalog = ApTrapCatalog.Parse(json, out var warnings);
        Assert.AreEqual(0, warnings.Count, string.Join("; ", warnings));

        var pending = new object[]
        {
            new { streamIndex = 30, trapId = "bbee_item_trap_short", tier = "short" }
        };
        var noSelection = Evaluate(catalog, Request(
            "roomFinish",
            pending: pending,
            valid: new[] { 9102 }));
        Assert.AreEqual(0, noSelection.Active.Count);
        Assert.AreEqual(0, noSelection.Consumed.Count);

        var active = new object[]
        {
            new
            {
                streamIndex = 31,
                trapId = "disabled_trap",
                tier = "run",
                buffId = 9102,
                expiresAt = 0,
                severity = 1,
                display = "Disabled"
            }
        };
        var stage = Evaluate(catalog, Request(
            "stageInit",
            active: active,
            valid: AllBuffIds(catalog),
            phaseIndex: 2));

        Assert.AreEqual(0, stage.Active.Count);
        CollectionAssert.Contains(stage.RemoveBuffIds, 9102);
        Assert.AreEqual("expired", stage.Notices.Single().Kind);
    }

    [TestMethod]
    public void CatalogSkipsInvalidEntriesInsteadOfLosingTheWholeFile()
    {
        const string json = """
        {
          "version": 1,
          "traps": [
            { "id": "good", "display": "Good", "severity": 1, "tiers": ["short"], "message": "{duration}", "effects": [{ "kind": "san_debuff", "buffId": 8002 }] },
            { "id": "bad_severity", "display": "Bad", "severity": 4, "tiers": ["short"], "effects": [{ "kind": "san_debuff", "buffId": 8003 }] },
            { "id": "bad_tier", "display": "Bad", "severity": 1, "tiers": ["forever"], "effects": [{ "kind": "san_debuff", "buffId": 8009 }] },
            { "id": "bad_kind", "display": "Bad", "severity": 1, "tiers": ["short"], "effects": [{ "kind": "coin_loss" }] },
            { "id": "duplicate_buff", "display": "Bad", "severity": 1, "tiers": ["short"], "effects": [{ "kind": "san_debuff", "buffId": 8002 }] }
          ]
        }
        """;

        var catalog = ApTrapCatalog.Parse(json, out var warnings);

        Assert.AreEqual(1, catalog.Traps.Count);
        Assert.AreEqual("good", catalog.Traps[0].Id);
        Assert.AreEqual(4, warnings.Count);
    }

    [TestMethod]
    public void ShortTrapAppliesAtRoomEndAndExpiresAfterFiveRooms()
    {
        var catalog = LoadCatalog();
        var valid = AllBuffIds(catalog);
        var pending = new object[] { new { streamIndex = 4, trapId = "bbee_item_trap_short", tier = "short" } };

        var applied = Evaluate(catalog, Request("roomFinish", pending: pending, valid: valid));
        Assert.IsTrue(applied.Ok, string.Join("; ", applied.Errors));
        Assert.AreEqual(1, applied.RoomCounter);
        Assert.AreEqual(1, applied.Active.Count);
        Assert.AreEqual(1, applied.Add.Count);
        Assert.AreEqual(5, applied.Add[0].ExpiresAt - applied.RoomCounter);
        Assert.AreEqual(6, applied.Active[0].ExpiresAt);
        CollectionAssert.AreEqual(new[] { 4 }, applied.Consumed);
        Assert.AreEqual("applied", applied.Notices.Single().Kind);

        var appliedBuffId = applied.Active[0].BuffId;
        var active = applied.Active
            .Select(trap => (object)new
            {
                streamIndex = trap.StreamIndex,
                trapId = trap.TrapId,
                tier = trap.Tier,
                buffId = trap.BuffId,
                expiresAt = trap.ExpiresAt,
                severity = trap.Severity,
                display = trap.Display
            })
            .ToArray();
        var counter = applied.RoomCounter;

        for (var room = 2; room <= 5; room++)
        {
            var decision = Evaluate(catalog, Request(
                "roomFinish",
                roomCounter: counter,
                lastRoomKey: $"{counter}:{room - 1}",
                active: active,
                valid: valid,
                phaseIndex: 1,
                stageIndex: room));
            Assert.AreEqual(0, decision.RemoveBuffIds.Count, $"room {room}");
            counter = decision.RoomCounter;
        }

        var expired = Evaluate(catalog, Request(
            "roomFinish",
            roomCounter: counter,
            lastRoomKey: $"{counter}:5",
            active: active,
            valid: valid,
            phaseIndex: 1,
            stageIndex: 6));
        Assert.AreEqual(6, expired.RoomCounter);
        Assert.AreEqual(0, expired.Active.Count);
        CollectionAssert.Contains(expired.RemoveBuffIds, appliedBuffId);
    }

    [TestMethod]
    public void ZoneTrapExpiresBeforeTheNextPhaseStartsWithNoLeak()
    {
        var catalog = LoadCatalog();
        var valid = AllBuffIds(catalog);
        var pending = new object[] { new { streamIndex = 9, trapId = "bbee_item_trap_zone", tier = "zone" } };

        var applied = Evaluate(catalog, Request("roomFinish", pending: pending, valid: valid, phaseIndex: 2));
        Assert.AreEqual(1, applied.Active.Count);
        Assert.AreEqual(2, applied.Active[0].ExpiresAt);

        var nextPhase = Evaluate(catalog, Request(
            "stageInit",
            roomCounter: applied.RoomCounter,
            lastRoomKey: applied.LastRoomKey,
            active: new object[]
            {
                new
                {
                    streamIndex = applied.Active[0].StreamIndex,
                    trapId = applied.Active[0].TrapId,
                    tier = applied.Active[0].Tier,
                    buffId = applied.Active[0].BuffId,
                    expiresAt = applied.Active[0].ExpiresAt,
                    severity = applied.Active[0].Severity,
                    display = applied.Active[0].Display
                }
            },
            valid: valid,
            phaseIndex: 3));

        Assert.AreEqual(0, nextPhase.Active.Count);
        CollectionAssert.Contains(nextPhase.RemoveBuffIds, applied.Active[0].BuffId);
        Assert.AreEqual("expired", nextPhase.Notices.Single().Kind);
    }

    [TestMethod]
    public void RunTrapSurvivesPhaseChangesAndClearsAtRunEnd()
    {
        var catalog = LoadCatalog();
        var valid = AllBuffIds(catalog);
        var pending = new object[] { new { streamIndex = 12, trapId = "bbee_item_trap_run", tier = "run" } };

        var applied = Evaluate(catalog, Request("roomFinish", pending: pending, valid: valid, phaseIndex: 1));
        Assert.AreEqual("run", applied.Active[0].Tier);

        var stage = Evaluate(catalog, Request(
            "stageInit",
            roomCounter: applied.RoomCounter,
            active: new object[]
            {
                new
                {
                    streamIndex = applied.Active[0].StreamIndex,
                    trapId = applied.Active[0].TrapId,
                    tier = applied.Active[0].Tier,
                    buffId = applied.Active[0].BuffId,
                    expiresAt = applied.Active[0].ExpiresAt,
                    severity = applied.Active[0].Severity,
                    display = applied.Active[0].Display
                }
            },
            valid: valid,
            phaseIndex: 3));
        Assert.AreEqual(1, stage.Active.Count);
        Assert.AreEqual(0, stage.RemoveBuffIds.Count);

        var runEnd = Evaluate(catalog, Request(
            "runEnd",
            roomCounter: stage.RoomCounter,
            active: new object[]
            {
                new
                {
                    streamIndex = stage.Active[0].StreamIndex,
                    trapId = stage.Active[0].TrapId,
                    tier = stage.Active[0].Tier,
                    buffId = stage.Active[0].BuffId,
                    expiresAt = stage.Active[0].ExpiresAt,
                    severity = stage.Active[0].Severity,
                    display = stage.Active[0].Display
                }
            },
            valid: valid,
            phaseIndex: 3,
            inRun: false));
        Assert.AreEqual(0, runEnd.Active.Count);
        Assert.AreEqual(0, runEnd.RoomCounter);
    }

    [TestMethod]
    public void ZoneAndRunTiersCannotPickASeverityThreeTrap()
    {
        var catalog = LoadCatalog();
        var glassFrame = catalog.Traps.Single(trap => trap.Id == "glass_frame");
        foreach (var tier in new[] { "zone", "run" })
        {
            var decision = Evaluate(catalog, Request(
                "roomFinish",
                pending: new object[] { new { streamIndex = 20, trapId = "bbee_item_trap_" + tier, tier } },
                valid: new[] { glassFrame.BuffId }));
            Assert.AreEqual(0, decision.Active.Count, tier);
            Assert.AreEqual(0, decision.Consumed.Count, tier);
            Assert.IsTrue(decision.Errors.Count > 0, tier);
        }
    }

    [TestMethod]
    public void MultiplePendingTrapsApplyInTheSameRoomWhenTheyFit()
    {
        var catalog = LoadCatalog();
        var pending = new object[]
        {
            new { streamIndex = 41, trapId = "bbee_item_trap_short", tier = "short" },
            new { streamIndex = 42, trapId = "bbee_item_trap_short", tier = "short" }
        };

        var decision = Evaluate(catalog, Request(
            "roomFinish",
            pending: pending,
            valid: new[] { 8002, 8003 }));

        CollectionAssert.AreEquivalent(new[] { 41, 42 }, decision.Consumed);
        Assert.AreEqual(2, decision.Add.Count);
        Assert.AreEqual(2, decision.Active.Count);
        StringAssert.Contains(decision.Action, "applied 2 trap(s)");
    }

    [TestMethod]
    public void NoActiveCountOrSeverityBudget()
    {
        var catalog = LoadCatalog();
        var active = new object[]
        {
            new { streamIndex = 1, trapId = "a", tier = "run", buffId = 9101, expiresAt = 0, severity = 3, display = "A" },
            new { streamIndex = 2, trapId = "b", tier = "run", buffId = 9102, expiresAt = 0, severity = 3, display = "B" },
            new { streamIndex = 3, trapId = "c", tier = "run", buffId = 9103, expiresAt = 0, severity = 3, display = "C" }
        };
        var pending = new object[] { new { streamIndex = 21, trapId = "bbee_item_trap_short", tier = "short" } };

        var decision = Evaluate(catalog, Request(
            "roomFinish",
            active: active,
            pending: pending,
            valid: new[] { 8002 }));

        Assert.AreEqual(4, decision.Active.Count);
        Assert.AreEqual(1, decision.Consumed.Count);
        Assert.AreEqual(1, decision.Add.Count);
    }

    [TestMethod]
    public void DuplicateBuffIsRerolledToAFreshTrap()
    {
        var catalog = LoadCatalog();
        var active = new object[]
        {
            new { streamIndex = 1, trapId = "mp_drought", tier = "short", buffId = 8002, expiresAt = 6, severity = 1, display = "MP Recovery Down" }
        };
        var pending = new object[] { new { streamIndex = 22, trapId = "bbee_item_trap_short", tier = "short" } };

        var decision = Evaluate(catalog, Request(
            "roomFinish",
            roomCounter: 2,
            lastRoomKey: "1:1",
            active: active,
            pending: pending,
            valid: new[] { 8002, 8003 }));

        Assert.AreEqual(2, decision.Active.Count);
        Assert.AreEqual(1, decision.Add.Count);
        Assert.AreEqual(8003, decision.Add[0].BuffId);
        CollectionAssert.AreEqual(new[] { 22 }, decision.Consumed);
        Assert.AreEqual("applied", decision.Notices.Single().Kind);
    }

    [TestMethod]
    public void AllUsableDebuffsActiveKeepsTheReceiptQueued()
    {
        var catalog = LoadCatalog();
        var active = new object[]
        {
            new { streamIndex = 1, trapId = "mp_drought", tier = "short", buffId = 8002, expiresAt = 6, severity = 1, display = "MP Recovery Down" }
        };
        var pending = new object[] { new { streamIndex = 23, trapId = "bbee_item_trap_short", tier = "short" } };

        var decision = Evaluate(catalog, Request(
            "roomFinish",
            roomCounter: 2,
            lastRoomKey: "1:1",
            active: active,
            pending: pending,
            valid: new[] { 8002 }));

        Assert.AreEqual(1, decision.Active.Count);
        Assert.AreEqual(0, decision.Consumed.Count);
        Assert.AreEqual(0, decision.Add.Count);
        Assert.IsTrue(decision.Errors.Count > 0);
    }

    [TestMethod]
    public void ForeignModelDebuffIsNeverAdoptedOrRemoved()
    {
        var catalog = LoadCatalog();
        var pending = new object[] { new { streamIndex = 23, trapId = "bbee_item_trap_short", tier = "short" } };

        var decision = Evaluate(catalog, Request(
            "roomFinish",
            pending: pending,
            valid: new[] { 8002 },
            foreign: new[] { 8002 }));

        Assert.AreEqual(0, decision.Active.Count);
        Assert.AreEqual(0, decision.Add.Count);
        Assert.AreEqual(0, decision.Consumed.Count);
    }

    [TestMethod]
    public void NoTrapWhileTheRunIsFinished()
    {
        var catalog = LoadCatalog();
        var pending = new object[] { new { streamIndex = 24, trapId = "bbee_item_trap_short", tier = "short" } };
        var decision = Evaluate(catalog, Request("roomFinish", pending: pending, valid: AllBuffIds(catalog), finished: true));

        Assert.AreEqual(0, decision.Active.Count);
        Assert.AreEqual(0, decision.Consumed.Count);
    }

    [TestMethod]
    public void WaitingOutsideAnIndividualBreedRunNeverApplies()
    {
        var catalog = LoadCatalog();
        var pending = new object[] { new { streamIndex = 25, trapId = "bbee_item_trap_short", tier = "short" } };

        var noRun = Evaluate(catalog, Request("roomFinish", pending: pending, valid: AllBuffIds(catalog), inRun: false));
        var otherMode = Evaluate(catalog, Request("roomFinish", pending: pending, valid: AllBuffIds(catalog), battleClass: "BattleTeam"));

        Assert.AreEqual(0, noRun.Active.Count);
        Assert.AreEqual(0, noRun.Consumed.Count);
        Assert.AreEqual(0, otherMode.Active.Count);
        Assert.AreEqual(0, otherMode.Consumed.Count);
    }

    [TestMethod]
    public void EmptyEnabledPlanHasANonEmptySignature()
    {
        Assert.AreEqual("disabled", ApTrapPolicy.PlanSignature(false, 0, "", null, null));
        var signature = ApTrapPolicy.PlanSignature(true, 0, "", Array.Empty<ApTrapPending>(), Array.Empty<ApTrapActive>());
        Assert.IsFalse(string.IsNullOrEmpty(signature));
        StringAssert.StartsWith(signature, "traps:");
        StringAssert.Contains(signature, "p[]");
        StringAssert.Contains(signature, "a[]");
    }

    [TestMethod]
    public void TrapStateUpdateParsesTheDeltaAndActiveList()
    {
        const string json = """
        {
          "roomCounter": 8,
          "lastRoomKey": "2:3",
          "consumed": [4, 7],
          "active": [
            { "streamIndex": 4, "trapId": "mp_drought", "tier": "short", "buffId": 8002, "expiresAt": 13, "severity": 1, "display": "MP Recovery Down" }
          ]
        }
        """;

        Assert.IsTrue(ApTrapStateUpdate.TryParse(json, out var update, out var error), error);
        Assert.AreEqual(8, update.RoomCounter);
        Assert.AreEqual("2:3", update.LastRoomKey);
        CollectionAssert.AreEqual(new[] { 4, 7 }, update.Consumed.ToArray());
        Assert.AreEqual(8002, update.Active.Single().BuffId);
        Assert.AreEqual(13, update.Active.Single().ExpiresAt);
    }

    [TestMethod]
    public void BurstTrapAppliesOneToFiveDistinctDebuffsWithTheShortBudget()
    {
        var catalog = LoadCatalog();
        var pending = new object[] { new { streamIndex = 31, trapId = "bbee_item_trap_burst", tier = "burst" } };

        var decision = Evaluate(catalog, Request(
            "roomFinish",
            pending: pending,
            valid: AllBuffIds(catalog)));

        Assert.IsTrue(decision.Ok, string.Join("; ", decision.Errors));
        Assert.AreEqual(1, decision.RoomCounter);
        Assert.IsTrue(decision.Add.Count >= 1 && decision.Add.Count <= 5,
            $"burst count {decision.Add.Count}");
        Assert.AreEqual(decision.Add.Count, decision.Active.Count);
        CollectionAssert.AreEqual(
            decision.Active.Select(trap => trap.BuffId).Distinct().ToArray(),
            decision.Active.Select(trap => trap.BuffId).ToArray());
        foreach (var trap in decision.Active)
        {
            Assert.AreEqual("burst", trap.Tier);
            Assert.AreEqual(decision.RoomCounter + ApTrapPolicy.ShortRooms, trap.ExpiresAt);
            Assert.AreEqual(31, trap.StreamIndex, "one receipt shares its stream index");
        }

        var notice = decision.Notices.Single();
        Assert.AreEqual("applied", notice.Kind);
        Assert.AreEqual("burst", notice.Tier);
        Assert.AreEqual(ApTrapPolicy.ShortRooms, notice.Rooms);
        Assert.AreEqual(decision.Add.Count, notice.Count);
        StringAssert.Contains(notice.Message, "Debuff Burst");
        StringAssert.Contains(notice.Message, "5 rooms");
        CollectionAssert.AreEqual(new[] { 31 }, decision.Consumed);
    }

    [TestMethod]
    public void BurstTrapIsDeterministicForTheSameSeedAndRoom()
    {
        var catalog = LoadCatalog();
        var pending = new object[] { new { streamIndex = 32, trapId = "bbee_item_trap_burst", tier = "burst" } };

        var first = Evaluate(catalog, Request("roomFinish", pending: pending, valid: AllBuffIds(catalog), seed: 99));
        var second = Evaluate(catalog, Request("roomFinish", pending: pending, valid: AllBuffIds(catalog), seed: 99));

        CollectionAssert.AreEqual(
            first.Active.Select(trap => trap.BuffId).ToArray(),
            second.Active.Select(trap => trap.BuffId).ToArray());
    }

    [TestMethod]
    public void BurstTrapAppliesFewerThanRequestedWhenThePoolIsSmall()
    {
        var catalog = LoadCatalog();
        var pending = new object[] { new { streamIndex = 33, trapId = "bbee_item_trap_burst", tier = "burst" } };

        var decision = Evaluate(catalog, Request(
            "roomFinish",
            pending: pending,
            valid: new[] { 8002, 8003 }));

        Assert.IsTrue(decision.Add.Count is >= 1 and <= 2, $"burst count {decision.Add.Count}");
        CollectionAssert.AreEqual(new[] { 33 }, decision.Consumed);
        Assert.AreEqual(decision.Add.Count, decision.Notices.Single().Count);
    }

    [TestMethod]
    public void BurstTrapWithZeroFreshDebuffsKeepsTheReceiptQueued()
    {
        var catalog = LoadCatalog();
        var active = new object[]
        {
            new { streamIndex = 1, trapId = "mp_drought", tier = "short", buffId = 8002, expiresAt = 6, severity = 1, display = "MP Recovery Down" },
            new { streamIndex = 2, trapId = "enemy_vigor", tier = "short", buffId = 8003, expiresAt = 6, severity = 1, display = "Enemy HP Up" }
        };
        var pending = new object[] { new { streamIndex = 34, trapId = "bbee_item_trap_burst", tier = "burst" } };

        var decision = Evaluate(catalog, Request(
            "roomFinish",
            roomCounter: 2,
            lastRoomKey: "1:1",
            active: active,
            pending: pending,
            valid: new[] { 8002, 8003 }));

        Assert.AreEqual(2, decision.Active.Count);
        Assert.AreEqual(0, decision.Add.Count);
        Assert.AreEqual(0, decision.Consumed.Count);
        Assert.IsTrue(decision.Errors.Count > 0);
    }

    [TestMethod]
    public void BurstTrapAcceptsTheSeverityThreeGlassFrame()
    {
        var catalog = LoadCatalog();
        var glassFrame = catalog.Traps.Single(trap => trap.Id == "glass_frame");
        var pending = new object[] { new { streamIndex = 35, trapId = "bbee_item_trap_burst", tier = "burst" } };

        var decision = Evaluate(catalog, Request(
            "roomFinish",
            pending: pending,
            valid: new[] { glassFrame.BuffId }));

        Assert.AreEqual(1, decision.Active.Count);
        Assert.AreEqual(3, decision.Active[0].Severity);
        Assert.AreEqual(glassFrame.BuffId, decision.Active[0].BuffId);
    }

    [TestMethod]
    public void BurstTrapExpiresOnTheFifthLaterRoom()
    {
        var catalog = LoadCatalog();
        var valid = AllBuffIds(catalog);
        var pending = new object[] { new { streamIndex = 36, trapId = "bbee_item_trap_burst", tier = "burst" } };

        var applied = Evaluate(catalog, Request("roomFinish", pending: pending, valid: valid));
        var active = applied.Active
            .Select(trap => (object)new
            {
                streamIndex = trap.StreamIndex,
                trapId = trap.TrapId,
                tier = trap.Tier,
                buffId = trap.BuffId,
                expiresAt = trap.ExpiresAt,
                severity = trap.Severity,
                display = trap.Display
            })
            .ToArray();
        var counter = applied.RoomCounter;

        for (var room = 2; room <= 5; room++)
        {
            var decision = Evaluate(catalog, Request(
                "roomFinish",
                roomCounter: counter,
                lastRoomKey: $"{counter}:{room - 1}",
                active: active,
                valid: valid,
                phaseIndex: 1,
                stageIndex: room));
            Assert.AreEqual(0, decision.RemoveBuffIds.Count, $"room {room}");
            counter = decision.RoomCounter;
        }

        var expired = Evaluate(catalog, Request(
            "roomFinish",
            roomCounter: counter,
            lastRoomKey: $"{counter}:5",
            active: active,
            valid: valid,
            phaseIndex: 1,
            stageIndex: 6));

        Assert.AreEqual(6, expired.RoomCounter);
        Assert.AreEqual(0, expired.Active.Count);
        CollectionAssert.AreEquivalent(
            applied.Active.Select(trap => trap.BuffId).ToArray(),
            expired.RemoveBuffIds.ToArray());

        // The burst's rows expire as ONE aggregated notice naming the trap, not one
        // notice per debuff (#159 follow-up).
        Assert.AreEqual(1, expired.Notices.Count, "one aggregated expiry notice");
        var notice = expired.Notices.Single();
        Assert.AreEqual("expired", notice.Kind);
        Assert.AreEqual(applied.Active.Count, notice.Count);
        Assert.AreEqual("Trap: Debuff Burst", notice.Trap);
        StringAssert.Contains(notice.Message, "Trap expired: Trap: Debuff Burst");
        StringAssert.Contains(notice.Message, $"- {applied.Active.Count} debuffs");
    }

    [TestMethod]
    public void ASingleExpiredRowKeepsThePerDebuffNotice()
    {
        var catalog = LoadCatalog();
        var active = new object[]
        {
            new { streamIndex = 1, trapId = "mp_drought", tier = "short", buffId = 8002, expiresAt = 1, severity = 1, display = "MP Recovery Down" }
        };

        var expired = Evaluate(catalog, Request(
            "roomFinish",
            roomCounter: 1,
            lastRoomKey: "1:1",
            active: active,
            valid: new[] { 8002 },
            phaseIndex: 1,
            stageIndex: 2));

        Assert.AreEqual(0, expired.Active.Count);
        Assert.AreEqual(1, expired.Notices.Count);
        var notice = expired.Notices.Single();
        Assert.AreEqual("MP Recovery Down", notice.Trap);
        Assert.AreEqual(8002, notice.BuffId);
        Assert.AreEqual(1, notice.Count);
        Assert.AreEqual("Trap expired: MP Recovery Down", notice.Message);
    }

    [TestMethod]
    public void CatalogParseFailsClosedOnBrokenPayloads()
    {
        // The runtime loader retries every poll; every failure mode must throw a
        // readable FormatException so the watcher stays disarmed instead of guessing.
        string[] broken =
        {
            "",
            "[]",
            "{\"version\": 0, \"traps\": []}",
            "{\"version\": 1}",
            "{\"version\": 1, \"traps\": []}"
        };
        string[] expected =
        {
            "empty",
            "not a JSON object",
            "not supported",
            "no traps array",
            "no valid trap entries"
        };

        for (var index = 0; index < broken.Length; index++)
        {
            var threw = false;
            try
            {
                ApTrapCatalog.Parse(broken[index], out _);
            }
            catch (FormatException exception)
            {
                threw = true;
                StringAssert.Contains(exception.Message, expected[index]);
            }

            Assert.IsTrue(threw, $"payload {index} must fail closed");
        }
    }
}
