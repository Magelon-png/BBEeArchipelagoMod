using System.Collections.Generic;
using System.Linq;
using BbEeArchipelagoMod.Adoption;
using BbEeArchipelagoMod.Client;
using BbEeArchipelagoMod.Items;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace BbEeArchipelagoMod.Tests;

[TestClass]
public sealed class ApAdoptionPolicyTests
{
    private static readonly ApItemLedgerIdentity Identity = new(
        "76353725874627961854", 0, 2, "BBEETest", 100101);

    [TestMethod]
    public void PlanCountsOnlyTheFamiliesTheSaveCanProve()
    {
        var plan = ApAdoptionPolicy.Plan(new ApAdoptionSnapshot
        {
            Ok = true,
            RawMindLevel = 52, // #77/#116: the raw prefix 2..50, capped at 50
            OwnedCrystals = new[] { 2, 99, 2, 42, 24 }, // 99 is out of the pool, 24 is quest-granted
            CollectedTactics = 50,
            ValidTactics = 297,
            BossIds = new[] { 503301, 503301, 350601, 503401 }, // 350601 is a zone boss
            Clears = new[]
            {
                new ApAdoptionClearRecord(100101, 2),
                new ApAdoptionClearRecord(100301, 0)
            }
        });

        Assert.AreEqual(49, plan.Summary.MindLevels);
        Assert.AreEqual(2, plan.Summary.Crystals);
        Assert.AreEqual(1, plan.Summary.QuestGrantedCrystals);
        Assert.AreEqual(3, plan.Summary.Tactics);
        Assert.AreEqual(2, plan.Summary.Bosses);
        Assert.AreEqual(1, plan.Summary.ClearCorroborations);
        CollectionAssert.AreEqual(new[] { 99 }, plan.IgnoredCrystals.ToArray());
        Assert.AreEqual(56, plan.Summary.Locations);
        Assert.AreEqual(56, plan.LocationKeys.Count);
        CollectionAssert.DoesNotContain(plan.LocationKeys.ToList(), "bbee_mind_level_1");
        CollectionAssert.Contains(plan.LocationKeys.ToList(), "bbee_mind_level_2");
        CollectionAssert.Contains(plan.LocationKeys.ToList(), "bbee_mind_level_50");
        CollectionAssert.DoesNotContain(plan.LocationKeys.ToList(), "bbee_mind_level_51");
        CollectionAssert.Contains(plan.LocationKeys.ToList(), "bbee_mind_crystal_2");
        CollectionAssert.DoesNotContain(plan.LocationKeys.ToList(), "bbee_mind_crystal_24");
        CollectionAssert.Contains(plan.LocationKeys.ToList(), "bbee_tactics_45");
        CollectionAssert.DoesNotContain(plan.LocationKeys.ToList(), "bbee_tactics_60");
        CollectionAssert.Contains(plan.LocationKeys.ToList(), "bbee_boss_503301");
        CollectionAssert.DoesNotContain(plan.LocationKeys.ToList(), "bbee_100101_zoneboss_350601");
    }

    [TestMethod]
    public void ClearAggregatesNeverCreateAClearOrZoneLocation()
    {
        var plan = ApAdoptionPolicy.Plan(new ApAdoptionSnapshot
        {
            Ok = true,
            RawMindLevel = 0,
            CollectedTactics = 0,
            Clears = new[] { new ApAdoptionClearRecord(100101, 3) }
        });

        Assert.AreEqual(1, plan.Summary.ClearCorroborations);
        Assert.AreEqual(0, plan.LocationKeys.Count);
        Assert.IsFalse(plan.LocationKeys.Any(key => key.Contains("_clear", System.StringComparison.Ordinal)));
        Assert.IsFalse(plan.LocationKeys.Any(key => key.Contains("_zone_", System.StringComparison.Ordinal)));
    }

    [TestMethod]
    public void ZeroFinishTimesIsNeverCorroborated()
    {
        var plan = ApAdoptionPolicy.Plan(new ApAdoptionSnapshot
        {
            Ok = true,
            Clears = new[]
            {
                new ApAdoptionClearRecord(100101, 0),
                new ApAdoptionClearRecord(100201, 1)
            }
        });

        CollectionAssert.AreEqual(new[] { 100201 }, plan.CorroboratedClearActors.ToArray());
    }

    [TestMethod]
    public void BuildLedgerRebuildsDesiredStateAndSkipsOneShotEffects()
    {
        var slot = TestFixtures.ParseFixture();
        var stream = StreamOf(slot, 6200001, 6202001, 6203001, 6206006, 6201001, 6204001, 6205001);
        var plan = ApAdoptionPolicy.Plan(new ApAdoptionSnapshot
        {
            Ok = true,
            OwnedActors = new[] { 100101, 100201 }
        });

        var result = ApAdoptionPolicy.BuildLedger(Identity, stream, slot, plan);

        CollectionAssert.Contains(result.Ledger.Characters.ToList(), 100101);
        CollectionAssert.Contains(result.Ledger.Characters.ToList(), 100201);
        Assert.AreEqual(1, result.Ledger.PotentialLines.Count);
        Assert.AreEqual(1, result.Ledger.MindUpgradeCopies);
        CollectionAssert.Contains(result.Ledger.MindCrystals.ToList(), 2);
        Assert.AreEqual(1, result.Ledger.ProgressiveZoneAccess);
        CollectionAssert.Contains(result.Ledger.ZoneAccess.ToList(), 2);
        Assert.AreEqual(0, result.Ledger.PendingTraps.Count);
        Assert.AreEqual(0, result.Ledger.BufferedFillers.Count);
        Assert.AreEqual(1, result.Ledger.FillerReceived!.ExchangePoints);
        Assert.IsTrue(result.Ledger.FillerReceivedMigrated);
        Assert.AreEqual(1, result.Summary.Effects);
        Assert.AreEqual(7, result.Ledger.LastAppliedIndex);
        Assert.AreEqual(stream.PrefixHashText(7), result.Ledger.AppliedHash);
        Assert.IsTrue(result.Ledger.Adopted);
        Assert.AreEqual(Identity.Seed, result.Ledger.Seed);
        Assert.AreEqual(Identity.Team, result.Ledger.Team);
        Assert.AreEqual(Identity.Slot, result.Ledger.Slot);
        Assert.AreEqual(Identity.SlotName, result.Ledger.SlotName);
        Assert.AreEqual(Identity.StartingCharacter, result.Ledger.StartingCharacter);
    }

    [TestMethod]
    public void BuildLedgerRecordsUnknownItemsForTheRepairQueue()
    {
        var slot = TestFixtures.ParseFixture();
        var stream = StreamOf(slot, 6200001, 9999999);
        var plan = ApAdoptionPolicy.Plan(new ApAdoptionSnapshot { Ok = true });

        var result = ApAdoptionPolicy.BuildLedger(Identity, stream, slot, plan);

        Assert.AreEqual(1, result.Summary.UnknownItems);
        Assert.AreEqual(1, result.Ledger.UnmappedItems.Count);
        Assert.AreEqual(9999999, result.Ledger.UnmappedItems[0].ItemId);
        Assert.AreEqual(1, result.Ledger.UnmappedItems[0].FirstStreamIndex);
        Assert.AreEqual(2, result.Ledger.LastAppliedIndex);
    }

    [TestMethod]
    public void FrozenPrefixLeavesTheLiveTailForTheNormalApplier()
    {
        var slot = TestFixtures.ParseFixture();
        var stream = StreamOf(slot, 6200001, 6204001, 6205001);
        var plan = ApAdoptionPolicy.Plan(new ApAdoptionSnapshot { Ok = true });

        var result = ApAdoptionPolicy.BuildLedger(Identity, stream, slot, plan, adoptCount: 2);

        Assert.AreEqual(2, result.Ledger.LastAppliedIndex);
        Assert.AreEqual(stream.PrefixHashText(2), result.Ledger.AppliedHash);
        Assert.AreEqual(1, result.Summary.Effects); // the trap at index 1
        Assert.AreEqual(0, result.Ledger.BufferedFillers.Count); // the filler at index 2 is the live tail
    }

    [TestMethod]
    public void EmptyStreamAdoptionIsAnEmptyAdoptedLedger()
    {
        var slot = TestFixtures.ParseFixture();
        var stream = new ApItemStream();
        var plan = ApAdoptionPolicy.Plan(new ApAdoptionSnapshot { Ok = true });

        var result = ApAdoptionPolicy.BuildLedger(Identity, stream, slot, plan);

        Assert.AreEqual(0, result.Ledger.LastAppliedIndex);
        Assert.AreEqual(ApItemHash.EmptyHashText, result.Ledger.AppliedHash);
        Assert.IsTrue(result.Ledger.Adopted);
        Assert.AreEqual(0, result.Summary.Effects);
        Assert.AreEqual(0, result.Summary.UnknownItems);
    }

    [TestMethod]
    public void SnapshotParsesTheRuntimePayload()
    {
        const string json =
            "{\"ok\":true,\"rawMindLevel\":\"32\",\"collectedTactics\":\"51\"," +
            "\"ownedActors\":[\"100101\",\"100201\",100101]," +
            "\"clears\":[{\"actorId\":\"100101\",\"finishTimes\":\"2\"}]," +
            "\"tablesReady\":true}";

        Assert.IsTrue(ApAdoptionSnapshot.TryParse(json, out var snapshot, out var error), error);

        Assert.IsTrue(snapshot.Ok);
        Assert.AreEqual(32, snapshot.RawMindLevel);
        Assert.AreEqual(51, snapshot.CollectedTactics);
        CollectionAssert.AreEqual(new[] { 100101, 100201, 100101 }, snapshot.OwnedActors.ToArray());
        Assert.AreEqual(1, snapshot.Clears.Count);
        Assert.AreEqual(100101, snapshot.Clears[0].ActorId);
        Assert.AreEqual(2, snapshot.Clears[0].FinishTimes);
        Assert.IsTrue(snapshot.TablesReady);
    }

    [TestMethod]
    public void SnapshotKeepsAnOkFalseReasonForRetry()
    {
        Assert.IsFalse(
            ApAdoptionSnapshot.TryParse(
                "{\"ok\":false,\"reason\":\"player-model-unavailable\"}",
                out var snapshot,
                out var error));
        Assert.IsFalse(snapshot.Ok);
        Assert.AreEqual("player-model-unavailable", snapshot.Reason);
        Assert.AreEqual("player-model-unavailable", error);
    }

    [TestMethod]
    public void SnapshotRejectsNonJson()
    {
        Assert.IsFalse(ApAdoptionSnapshot.TryParse("not-json", out _, out var error));
        Assert.IsTrue(error.Length > 0);
    }

    private static ApItemStream StreamOf(ApSlotData slot, params long[] itemIds)
    {
        var records = new List<ApItemRecord>();
        var locationId = 1L;
        foreach (var itemId in itemIds)
        {
            records.Add(new ApItemRecord(itemId, locationId++, 1, 0));
        }

        var stream = new ApItemStream();
        Assert.AreEqual(
            ApItemStreamUpdate.Replaced,
            stream.Accept(0, records));
        return stream;
    }
}
