using System;
using System.Linq;
using BbEeArchipelagoMod.Items;
using BbEeArchipelagoMod.Potential;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace BbEeArchipelagoMod.Tests;

[TestClass]
public sealed class ItemLedgerTests
{
    [TestMethod]
    public void NewLedgerRoundTripsWithSchemaOne()
    {
        var ledger = ApItemLedger.Create("seed", 0, 1, "Player", 100101);
        ledger.PotentialHandling = ApPotentialMode.AutoGrant;
        ledger.Characters.Add(100201);
        ledger.PotentialLines.Add(new ApLedgerPotentialLine { ActorId = 100101, OrderId = 5303 });
        ledger.MindCrystals.Add(2);
        ledger.ProgressiveZoneAccess = 2;
        ledger.MindUpgradeCopies = 3;
        ledger.HeatRegulators = 4;
        ledger.AdvancedModeUnlocked = true;
        ledger.NormalModeUnlocked = true;
        ledger.RebornLives = 2;
        ledger.TacticRarity = 3;
        ledger.BossRoute = new ApLedgerBossRoute
        {
            RunId = "1700000000",
            ActorId = 100101,
            DungeonId = 1001,
            ModeId = 1,
            Seed = 12345,
            Entries =
            {
                new ApLedgerBossRouteEntry
                {
                    Phase = 1,
                    StageIndex = 5,
                    RoomType = 6,
                    Theme = 111,
                    StageIdx = "Stage01/boss_mountain",
                    BossId = 350601,
                    Name = "Watcher"
                }
            }
        };
        ledger.PendingTraps.Add(new ApLedgerTrap
        {
            StreamIndex = 4,
            TrapId = "bbee_item_trap_short",
            Tier = "short"
        });
        // A pre-4.0.0 save can still hold a pending row of the retired zone tier; it must
        // survive the round-trip so the client can apply its legacy phase-boundary expiry
        // (#159: the tier is parseable and never regenerated).
        ledger.PendingTraps.Add(new ApLedgerTrap
        {
            StreamIndex = 9,
            TrapId = "bbee_item_trap_zone",
            Tier = "zone"
        });
        ledger.BufferedFillers.Add(new ApLedgerFiller { StreamIndex = 1, Kind = "ap" });
        ledger.FillerReceived = new ApLedgerFillerReceived { ExchangePoints = 2, RepairKits = 1 };
        ledger.RecomputeFillerBalances();
        ledger.SetCursor(6, ApItemHash.Format(123));

        var json = ledger.Serialize();
        Assert.IsTrue(ApItemLedger.TryParse(json, out var parsed, out var error), error);

        Assert.AreEqual(1, parsed.SchemaVersion);
        Assert.AreEqual("seed", parsed.Seed);
        Assert.AreEqual(1, parsed.Slot);
        Assert.AreEqual("Player", parsed.SlotName);
        Assert.AreEqual(100101, parsed.StartingCharacter);
        Assert.AreEqual(ApPotentialMode.AutoGrant, parsed.PotentialHandling);
        Assert.AreEqual(6, parsed.LastAppliedIndex);
        Assert.AreEqual(ApItemHash.Format(123), parsed.AppliedHash);
        Assert.AreEqual(100201, parsed.Characters.Single());
        Assert.AreEqual(5303, parsed.PotentialLines.Single().OrderId);
        Assert.AreEqual(2, parsed.MindCrystals.Single());
        Assert.AreEqual(2, parsed.ProgressiveZoneAccess);
        CollectionAssert.AreEqual(new[] { 2, 3 }, parsed.ZoneAccess.ToArray());
        Assert.AreEqual(3, parsed.MindUpgradeCopies);
        Assert.AreEqual(4, parsed.HeatRegulators);
        Assert.IsTrue(parsed.AdvancedModeUnlocked);
        Assert.IsTrue(parsed.NormalModeUnlocked);
        Assert.AreEqual(2, parsed.RebornLives);
        Assert.AreEqual(3, parsed.TacticRarity);
        Assert.AreEqual(4, parsed.TacticRarityFloor);
        Assert.AreEqual("1700000000", parsed.BossRoute!.RunId);
        Assert.AreEqual(12345, parsed.BossRoute.Seed);
        Assert.AreEqual(350601, parsed.BossRoute.Entries.Single().BossId);
        Assert.AreEqual(2, parsed.FillerBalances.ExchangePoints);
        Assert.AreEqual(1, parsed.FillerBalances.RepairKits);
        Assert.AreEqual(2, parsed.FillerReceived!.ExchangePoints);
        Assert.AreEqual(1, parsed.FillerReceived.RepairKits);
        Assert.IsTrue(parsed.FillerReceivedMigrated);
        Assert.AreEqual(2, parsed.PendingTraps.Count);
        var zoneRow = parsed.PendingTraps.Single(trap => trap.Tier == "zone");
        Assert.AreEqual("bbee_item_trap_zone", zoneRow.TrapId);
        Assert.AreEqual(9, zoneRow.StreamIndex);
        Assert.AreEqual(1, parsed.BufferedFillers.Count);
    }

    [TestMethod]
    public void HeatRegulatorDesiredStateCapsAtTwenty()
    {
        var ledger = ApItemLedger.Create("seed", 0, 1, "Player", 100101);
        Assert.IsTrue(ApItemKey.TryParse("bbee_item_heat_regulator", out var key));
        for (var index = 0; index < ApItemLedger.HeatRegulatorCap + 2; index++)
            ledger.ApplyDesiredState(key, index);
        Assert.AreEqual(ApItemLedger.HeatRegulatorCap, ledger.HeatRegulators);
    }

    [TestMethod]
    public void RebornLifeAndTacticRarityCountsCapAndDefaultToZero()
    {
        var ledger = ApItemLedger.Create("seed", 0, 1, "Player", 100101);
        Assert.AreEqual(0, ledger.RebornLives);
        Assert.AreEqual(0, ledger.TacticRarity);
        Assert.AreEqual(1, ledger.TacticRarityFloor);

        Assert.IsTrue(ApItemKey.TryParse("bbee_item_reborn_life", out var reborn));
        Assert.IsTrue(ApItemKey.TryParse("bbee_item_tactic_rarity", out var rarity));
        for (var index = 0; index < ApItemLedger.RebornLifeCap + 2; index++)
            ledger.ApplyDesiredState(reborn, index);
        for (var index = 0; index < ApItemLedger.TacticRarityCap + 2; index++)
            ledger.ApplyDesiredState(rarity, 100 + index);

        Assert.AreEqual(ApItemLedger.RebornLifeCap, ledger.RebornLives);
        Assert.AreEqual(ApItemLedger.TacticRarityCap, ledger.TacticRarity);
        Assert.AreEqual(4, ledger.TacticRarityFloor);

        var json = ledger.Serialize();
        Assert.IsTrue(ApItemLedger.TryParse(json, out var loaded, out var error), error);
        Assert.AreEqual(3, loaded.RebornLives);
        Assert.AreEqual(3, loaded.TacticRarity);
    }

    [TestMethod]
    public void PreFeatureLedgerLoadsWithZeroRebornAndRarity()
    {
        var json = """
        {
          "schemaVersion": 1,
          "seed": "seed",
          "team": 0,
          "slot": 1,
          "slotName": "Player",
          "startingCharacter": 100101,
          "lastAppliedIndex": 3,
          "appliedHash": "fnv1a64:cbf29ce484222325"
        }
        """;

        Assert.IsTrue(ApItemLedger.TryParse(json, out var ledger, out var error), error);
        Assert.AreEqual(0, ledger.RebornLives);
        Assert.AreEqual(0, ledger.TacticRarity);
        Assert.AreEqual(1, ledger.TacticRarityFloor);
    }

    [TestMethod]
    public void OutOfRangeCountsAreClampedOnLoad()
    {
        var json = """
        {
          "schemaVersion": 1,
          "seed": "seed",
          "team": 0,
          "slot": 1,
          "slotName": "Player",
          "startingCharacter": 100101,
          "lastAppliedIndex": 3,
          "appliedHash": "fnv1a64:cbf29ce484222325",
          "rebornLives": 9,
          "tacticRarity": 9
        }
        """;

        Assert.IsTrue(ApItemLedger.TryParse(json, out var ledger, out var error), error);
        Assert.AreEqual(ApItemLedger.RebornLifeCap, ledger.RebornLives);
        Assert.AreEqual(ApItemLedger.TacticRarityCap, ledger.TacticRarity);
        Assert.AreEqual(4, ledger.TacticRarityFloor);
    }

    [TestMethod]
    public void ModeUnlockDesiredStateIsOneShot()
    {
        var ledger = ApItemLedger.Create("seed", 0, 1, "Player", 100101);
        Assert.IsTrue(ApItemKey.TryParse("bbee_item_advanced_mode", out var advanced));
        Assert.IsTrue(ApItemKey.TryParse("bbee_item_normal_mode", out var normal));

        Assert.IsFalse(ledger.AdvancedModeUnlocked);
        Assert.IsFalse(ledger.NormalModeUnlocked);
        ledger.ApplyDesiredState(advanced, 1);
        ledger.ApplyDesiredState(normal, 1);
        Assert.IsTrue(ledger.AdvancedModeUnlocked);
        Assert.IsTrue(ledger.NormalModeUnlocked);

        // A second copy is ignored rather than toggling the flag off.
        ledger.ApplyDesiredState(advanced, 2);
        Assert.IsTrue(ledger.AdvancedModeUnlocked);
    }

    [TestMethod]
    public void ClearStateRoundTripsAndDeduplicatesActors()
    {
        var ledger = ApItemLedger.Create("seed", 0, 1, "Player", 100101);

        Assert.IsTrue(ledger.TryAddClearedActor(100101));
        Assert.IsFalse(ledger.TryAddClearedActor(100101));
        Assert.IsTrue(ledger.TryAddClearedActor(100201));
        Assert.IsFalse(ledger.TryAddClearedActor(0));
        Assert.IsFalse(ledger.VictorySent);
        Assert.IsTrue(ledger.TryMarkVictorySent());
        Assert.IsFalse(ledger.TryMarkVictorySent());

        Assert.IsTrue(ApItemLedger.TryParse(ledger.Serialize(), out var parsed, out var error), error);
        CollectionAssert.AreEqual(new[] { 100101, 100201 }, parsed.ClearedActors.ToArray());
        Assert.IsTrue(parsed.VictorySent);
    }

    [TestMethod]
    public void LegacyLedgerWithoutClearStateStartsEmpty()
    {
        var json = "{\"schema\":1,\"seed\":\"s\",\"team\":0,\"slot\":0,\"slotName\":\"n\"," +
                   "\"startingCharacter\":100101,\"lastAppliedIndex\":0," +
                   "\"appliedHash\":\"fnv1a64:cbf29ce484222325\"}";

        Assert.IsTrue(ApItemLedger.TryParse(json, out var ledger, out var error), error);
        Assert.IsNotNull(ledger.ClearedActors);
        Assert.AreEqual(0, ledger.ClearedActors.Count);
        Assert.IsFalse(ledger.VictorySent);
        Assert.AreEqual(ApPotentialMode.AddToPool, ledger.PotentialHandling);
    }

    [TestMethod]
    public void LedgerRejectsAnUnknownPotentialHandling()
    {
        var ledger = ApItemLedger.Create("seed", 0, 1, "Player", 100101);
        var json = ledger.Serialize().Replace(
            "\"potentialHandling\":\"add_to_pool\"",
            "\"potentialHandling\":\"automatic\"");
        StringAssert.Contains(json, "automatic");

        Assert.IsFalse(ApItemLedger.TryParse(json, out _, out var error));
        StringAssert.Contains(error, "potentialHandling");
    }

    [TestMethod]
    public void LedgerTreatsAnEmptyPotentialHandlingAsAddToPool()
    {
        var ledger = ApItemLedger.Create("seed", 0, 1, "Player", 100101);
        var json = ledger.Serialize().Replace(
            "\"potentialHandling\":\"add_to_pool\"",
            "\"potentialHandling\":\"\"");

        Assert.IsTrue(ApItemLedger.TryParse(json, out var parsed, out var error), error);
        Assert.AreEqual(ApPotentialMode.AddToPool, parsed.PotentialHandling);
    }

    [TestMethod]
    public void LegacySchemaFieldIsAccepted()
    {
        var json = "{\"schema\":1,\"seed\":\"s\",\"team\":0,\"slot\":0,\"slotName\":\"n\"," +
                   "\"startingCharacter\":100101,\"lastAppliedIndex\":0," +
                   "\"appliedHash\":\"fnv1a64:cbf29ce484222325\"}";

        Assert.IsTrue(ApItemLedger.TryParse(json, out var ledger, out var error), error);
        Assert.AreEqual(1, ledger.SchemaVersion);
        Assert.IsNotNull(ledger.Characters);
    }

    [TestMethod]
    public void NewerLedgerSchemaIsRejected()
    {
        var json = "{\"schemaVersion\":2,\"seed\":\"s\",\"slotName\":\"n\",\"appliedHash\":\"fnv1a64:cbf29ce484222325\"}";

        Assert.IsFalse(ApItemLedger.TryParse(json, out _, out var error));
        StringAssert.Contains(error, "schema");
    }

    [TestMethod]
    public void MissingSchemaIsRejected()
    {
        var json = "{\"seed\":\"s\",\"slotName\":\"n\"}";

        Assert.IsFalse(ApItemLedger.TryParse(json, out _, out var error));
        StringAssert.Contains(error, "schemaVersion");
    }

    [TestMethod]
    public void IdentityMismatchIsReportedBeforeAnyItem()
    {
        var ledger = ApItemLedger.Create("seed-a", 0, 1, "Player", 100101);

        Assert.IsTrue(ledger.TryValidateIdentity(
            new ApItemLedgerIdentity("seed-a", 0, 1, "Player", 100101),
            out var matching));
        Assert.AreEqual(string.Empty, matching);

        Assert.IsFalse(ledger.TryValidateIdentity(
            new ApItemLedgerIdentity("seed-b", 0, 1, "Player", 100101),
            out var seedMismatch));
        StringAssert.Contains(seedMismatch, "seed-b");

        Assert.IsFalse(ledger.TryValidateIdentity(
            new ApItemLedgerIdentity("seed-a", 0, 2, "Player", 100101),
            out var slotMismatch));
        StringAssert.Contains(slotMismatch, "slot");

        Assert.IsFalse(ledger.TryValidateIdentity(
            new ApItemLedgerIdentity("seed-a", 0, 1, "Other", 100101),
            out var nameMismatch));
        StringAssert.Contains(nameMismatch, "Other");

        Assert.IsFalse(ledger.TryValidateIdentity(
            new ApItemLedgerIdentity("seed-a", 0, 1, "Player", 100201),
            out var startMismatch));
        StringAssert.Contains(startMismatch, "starting character");
    }

    [TestMethod]
    public void NewIdentityIsFilledOnce()
    {
        var ledger = new ApItemLedger();
        var identity = new ApItemLedgerIdentity("seed", 1, 2, "Player", 100101);

        Assert.IsTrue(ledger.TryFillIdentity(identity));
        Assert.IsFalse(ledger.TryFillIdentity(new ApItemLedgerIdentity("other", 9, 9, "Other", 1)));

        Assert.AreEqual("seed", ledger.Seed);
        Assert.AreEqual(1, ledger.Team);
        Assert.AreEqual(2, ledger.Slot);
        Assert.AreEqual("Player", ledger.SlotName);
        Assert.AreEqual(100101, ledger.StartingCharacter);
    }

    [TestMethod]
    public void UnmappedItemIsRecordedOncePerStreamPosition()
    {
        var ledger = ApItemLedger.Create("seed", 0, 1, "Player", 100101);

        Assert.IsTrue(ledger.RecordUnmapped(6209999, "Mystery", 4));
        Assert.IsFalse(ledger.RecordUnmapped(6209999, "Mystery", 4));
        Assert.IsTrue(ledger.RecordUnmapped(6209999, "Mystery", 8));

        var entry = ledger.UnmappedItems.Single();
        Assert.AreEqual(6209999, entry.ItemId);
        Assert.AreEqual(4, entry.FirstStreamIndex);
        Assert.AreEqual(2, entry.Count);
    }

    [TestMethod]
    public void MindCopiesAreClampedToTen()
    {
        var ledger = ApItemLedger.Create("seed", 0, 1, "Player", 100101);
        ledger.MindUpgradeCopies = 99;

        var parsedJson = ledger.Serialize();
        Assert.IsTrue(ApItemLedger.TryParse(parsedJson, out var parsed, out var error), error);
        Assert.AreEqual(ApItemLedger.MindUpgradeCap, parsed.MindUpgradeCopies);
    }

    [TestMethod]
    public void DesiredStateSetsAndCountersAreIdempotent()
    {
        var ledger = ApItemLedger.Create("seed", 0, 1, "Player", 100101);

        Assert.IsTrue(Apply(ledger, "bbee_item_character_100201", 0));
        Assert.IsFalse(Apply(ledger, "bbee_item_character_100201", 1));
        Assert.AreEqual(100201, ledger.Characters.Single());

        Assert.IsTrue(Apply(ledger, "bbee_item_potential_100101_5303", 2));
        Assert.IsFalse(Apply(ledger, "bbee_item_potential_100101_5303", 3));
        Assert.AreEqual(1, ledger.PotentialLines.Count);

        Assert.IsTrue(Apply(ledger, "bbee_item_mind_crystal_2", 4));
        Assert.IsFalse(Apply(ledger, "bbee_item_mind_crystal_2", 5));

        Assert.IsTrue(Apply(ledger, "bbee_item_progressive_zone_access", 6));
        Assert.AreEqual(1, ledger.ProgressiveZoneAccess);
        Assert.IsTrue(Apply(ledger, "bbee_item_progressive_zone_access", 7));
        Assert.AreEqual(2, ledger.ProgressiveZoneAccess);
        CollectionAssert.AreEqual(new[] { 2, 3 }, ledger.ZoneAccess.ToArray());
    }

    [TestMethod]
    public void ProgressiveZoneAccessStopsAtTheCatalogCap()
    {
        var ledger = ApItemLedger.Create("seed", 0, 1, "Player", 100101);

        for (var index = 0; index < ApItemLedger.ProgressiveZoneAccessCap; index++)
            Assert.IsTrue(Apply(ledger, "bbee_item_progressive_zone_access", index));

        Assert.IsFalse(
            Apply(ledger, "bbee_item_progressive_zone_access", ApItemLedger.ProgressiveZoneAccessCap));
        Assert.AreEqual(
            ApItemLedger.ProgressiveZoneAccessCap,
            ledger.ProgressiveZoneAccess);
    }

    [TestMethod]
    public void LegacyPerZoneReceiptMapsOntoTheProgressiveCount()
    {
        var ledger = ApItemLedger.Create("seed", 0, 1, "Player", 100101);

        Assert.IsTrue(Apply(ledger, "bbee_item_zone_access_4", 0));
        Assert.AreEqual(3, ledger.ProgressiveZoneAccess, "zone 4 needed 3 copies");
        Assert.IsFalse(
            Apply(ledger, "bbee_item_zone_access_2", 1),
            "an earlier zone must never lower the contiguous count");
    }

    [TestMethod]
    public void LegacyZoneAccessSetMigratesToTheProgressiveCountOnLoad()
    {
        var json = "{\"schemaVersion\":1,\"seed\":\"seed\",\"team\":0,\"slot\":1," +
                   "\"slotName\":\"Player\",\"startingCharacter\":100101," +
                   "\"zoneAccess\":[2,3,4],\"appliedHash\":\"fnv1a64:cbf29ce484222325\"}";

        Assert.IsTrue(ApItemLedger.TryParse(json, out var parsed, out var error), error);
        Assert.AreEqual(3, parsed.ProgressiveZoneAccess);
        CollectionAssert.AreEqual(new[] { 2, 3, 4 }, parsed.ZoneAccess.ToArray());

        var serialized = parsed.Serialize();
        Assert.IsFalse(
            serialized.Contains("\"zoneAccess\"", StringComparison.Ordinal),
            "the legacy field must not be written back");
        Assert.IsTrue(serialized.Contains("\"progressiveZoneAccess\":3", StringComparison.Ordinal));
    }

    [TestMethod]
    public void MindUpgradeStopsAtTenCopies()
    {
        var ledger = ApItemLedger.Create("seed", 0, 1, "Player", 100101);
        var key = "bbee_item_mind_upgrade";

        for (var index = 0; index < 12; index++)
            Apply(ledger, key, index);

        Assert.AreEqual(10, ledger.MindUpgradeCopies);
    }

    [TestMethod]
    public void TrapAndFillerQueuesAreKeyedByStreamIndex()
    {
        var ledger = ApItemLedger.Create("seed", 0, 1, "Player", 100101);

        Assert.IsTrue(Apply(ledger, "bbee_item_trap_short", 3));
        Assert.IsFalse(Apply(ledger, "bbee_item_trap_short", 3));
        Assert.IsTrue(Apply(ledger, "bbee_item_trap_short", 4));
        Assert.AreEqual(2, ledger.PendingTraps.Count);

        Assert.IsTrue(Apply(ledger, "bbee_item_filler_ep", 5));
        Assert.IsTrue(Apply(ledger, "bbee_item_filler_heal", 6));
        Assert.IsTrue(Apply(ledger, "bbee_item_filler_ap", 7));
        Assert.IsTrue(Apply(ledger, "bbee_item_filler_frag", 8));

        Assert.AreEqual(1, ledger.FillerBalances.ExchangePoints);
        Assert.AreEqual(1, ledger.FillerBalances.RepairKits);
        Assert.AreEqual(1, ledger.FillerBalances.AbilityPoints);
        Assert.AreEqual(1, ledger.FillerBalances.Fragments);
        Assert.AreEqual(1, ledger.FillerReceived!.ExchangePoints);
        Assert.AreEqual(1, ledger.FillerReceived.RepairKits);
        Assert.AreEqual(2, ledger.BufferedFillers.Count);
    }

    [TestMethod]
    public void FillerConsumptionRemovesOnlyTheReportedReceipts()
    {
        var ledger = ApItemLedger.Create("seed", 0, 1, "Player", 100101);

        Assert.IsTrue(Apply(ledger, "bbee_item_filler_ep", 1));
        Assert.IsTrue(Apply(ledger, "bbee_item_filler_ep", 2));
        Assert.IsTrue(Apply(ledger, "bbee_item_filler_heal", 3));
        Assert.IsTrue(Apply(ledger, "bbee_item_filler_ap", 4));

        Assert.AreEqual(1, ledger.ConsumeFillers(new[] { 1, 3, 4, 99 }));
        Assert.AreEqual(0, ledger.BufferedFillers.Count);
        Assert.AreEqual(2, ledger.FillerBalances.ExchangePoints);
        Assert.AreEqual(1, ledger.FillerBalances.RepairKits);
        Assert.AreEqual(0, ledger.FillerBalances.AbilityPoints);
        Assert.AreEqual(0, ledger.FillerBalances.Fragments);

        // A duplicate/stale report is a no-op and never re-applies a charge. The
        // permanent EP/Repair counts are never decremented by a consumption.
        Assert.AreEqual(0, ledger.ConsumeFillers(new[] { 1, 3, 4 }));
        Assert.AreEqual(2, ledger.FillerReceived!.ExchangePoints);
        Assert.AreEqual(1, ledger.FillerReceived.RepairKits);
    }

    [TestMethod]
    public void FillerBalancesAreDerivedOnLoad()
    {
        var ledger = ApItemLedger.Create("seed", 0, 1, "Player", 100101);
        Assert.IsTrue(Apply(ledger, "bbee_item_filler_ep", 0));
        Assert.IsTrue(Apply(ledger, "bbee_item_filler_heal", 1));
        Assert.IsTrue(Apply(ledger, "bbee_item_filler_ap", 2));
        Assert.IsTrue(Apply(ledger, "bbee_item_filler_frag", 3));

        var json = ledger.Serialize();
        Assert.IsTrue(ApItemLedger.TryParse(json, out var loaded, out var error), error);

        Assert.AreEqual(1, loaded.FillerBalances.ExchangePoints);
        Assert.AreEqual(1, loaded.FillerBalances.RepairKits);
        Assert.AreEqual(1, loaded.FillerBalances.AbilityPoints);
        Assert.AreEqual(1, loaded.FillerBalances.Fragments);
        Assert.AreEqual(2, loaded.BufferedFillers.Count);
    }

    [TestMethod]
    public void PreFeatureLedgerMigratesPendingFillerReceiptsOffline()
    {
        var json = """
        {
          "schemaVersion": 1,
          "seed": "seed",
          "team": 0,
          "slot": 1,
          "slotName": "Player",
          "startingCharacter": 100101,
          "lastAppliedIndex": 4,
          "appliedHash": "fnv1a64:cbf29ce484222325",
          "bufferedFillers": [
            { "streamIndex": 1, "kind": "ep", "amount": 1, "state": "buffered" },
            { "streamIndex": 2, "kind": "ep", "amount": 1, "state": "buffered" },
            { "streamIndex": 3, "kind": "heal", "amount": 1, "state": "buffered" },
            { "streamIndex": 4, "kind": "ap", "amount": 1, "state": "buffered" }
          ]
        }
        """;

        Assert.IsTrue(ApItemLedger.TryParse(json, out var ledger, out var error), error);
        Assert.AreEqual(2, ledger.FillerReceived!.ExchangePoints);
        Assert.AreEqual(1, ledger.FillerReceived.RepairKits);
        Assert.IsFalse(ledger.FillerReceivedMigrated, "the stream scan must still run online");
        Assert.AreEqual(1, ledger.BufferedFillers.Count);
        Assert.AreEqual(ApItemKey.FillerAbilityPoints, ledger.BufferedFillers[0].Kind);
    }

    [TestMethod]
    public void StreamMigrationOnlyMovesThePermanentCountsForward()
    {
        var ledger = ApItemLedger.Create("seed", 0, 1, "Player", 100101);
        ledger.FillerReceived = new ApLedgerFillerReceived { ExchangePoints = 1, RepairKits = 1 };
        ledger.FillerReceivedMigrated = false;

        Assert.IsTrue(ledger.SetFillerReceivedFromStream(3, 0));
        Assert.AreEqual(3, ledger.FillerReceived.ExchangePoints);
        Assert.AreEqual(1, ledger.FillerReceived.RepairKits);
        Assert.IsTrue(ledger.FillerReceivedMigrated);

        Assert.IsFalse(ledger.SetFillerReceivedFromStream(2, 0));
        Assert.AreEqual(3, ledger.FillerReceived.ExchangePoints);
    }

    [TestMethod]
    public void CursorNeverGoesNegative()
    {
        var ledger = ApItemLedger.Create("seed", 0, 1, "Player", 100101);
        ledger.SetCursor(-3, string.Empty);

        Assert.AreEqual(0, ledger.LastAppliedIndex);
        Assert.AreEqual(ApItemHash.EmptyHashText, ledger.AppliedHash);
    }

    private static bool Apply(ApItemLedger ledger, string key, int streamIndex)
    {
        Assert.IsTrue(ApItemKey.TryParse(key, out var parsed), key);
        return ledger.ApplyDesiredState(parsed, streamIndex);
    }
}
