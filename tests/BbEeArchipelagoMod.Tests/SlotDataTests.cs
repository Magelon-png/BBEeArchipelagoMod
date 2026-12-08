using System;
using System.Collections.Generic;
using System.Linq;
using BbEeArchipelagoMod.Client;
using BbEeArchipelagoMod.Items;
using BbEeArchipelagoMod.Potential;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Newtonsoft.Json.Linq;

namespace BbEeArchipelagoMod.Tests;

[TestClass]
public sealed class SlotDataTests
{
    private static readonly ApWorldVersion ContractWorld =
        ApSlotDataContract.InstalledWorldVersion;

    [DataTestMethod]
    [DataRow("slot_data.json", 16, 4)]
    [DataRow("slot_data-n16.json", 15, 3)]
    [DataRow("slot_data-n13.json", 12, 0)]
    public void EveryShippedShapeParses(string file, int characterCount, int dlcCount)
    {
        var slot = TestFixtures.ParseFixture(file);

        Assert.AreEqual(characterCount, slot.Characters.Count);
        Assert.AreEqual(dlcCount, slot.DlcCharacters.Count);
        Assert.AreEqual(17, slot.KnownActors.Count);
        Assert.AreEqual(244, slot.ItemIds.Count);
        Assert.AreEqual(356, slot.LocationIds.Count);
        Assert.IsFalse(slot.Characters.Contains(slot.StartingCharacter));
    }

    [TestMethod]
    public void ShippedFixtureParsesAndValidates()
    {
        Assert.IsTrue(TestFixtures.TryParseFixture(out var slot, out var error, out var warning), error.ToString());

        Assert.AreEqual(ApSlotDataContract.SchemaVersion, slot.SchemaVersion);
        Assert.AreEqual(ApSlotDataContract.CatalogVersion, slot.CatalogVersion);
        Assert.AreEqual(ContractWorld, slot.WorldVersion);
        Assert.IsNull(warning);
        Assert.AreEqual(244, slot.ItemIds.Count);
        Assert.AreEqual(356, slot.LocationIds.Count);
        Assert.AreEqual(17, slot.KnownActors.Count);
        Assert.AreEqual(16, slot.Characters.Count);
        Assert.IsFalse(slot.Characters.Contains(slot.StartingCharacter));
        Assert.AreEqual(4, slot.DlcCharacters.Count);
        Assert.IsFalse(slot.DeathLink);
        Assert.IsFalse(slot.Options.DeathLink);
        Assert.AreEqual(ApPotentialMode.AutoGrant, slot.Options.PotentialHandling);
        Assert.IsTrue(slot.Options.IsAutoGrant);
        Assert.AreEqual(5, slot.ZoneAccessItems.Count);
        Assert.AreEqual(3, slot.TrapItems.Count);
        Assert.IsTrue(slot.TryGetItemKey(6200001, out var ragna));
        Assert.AreEqual("bbee_item_character_100101", ragna);
        Assert.IsTrue(slot.TryGetItemKey(6207001, out var regulator));
        Assert.AreEqual("bbee_item_heat_regulator", regulator);
        Assert.IsTrue(slot.TryGetLocationKey(6300001, out var zone));
        Assert.AreEqual("bbee_100101_zone_1", zone);
        Assert.IsFalse(slot.ContainsLocation(9999999));
    }

    [TestMethod]
    public void QuestGrantedCrystalsKeepTheirItemsButHaveNoLocation()
    {
        var slot = TestFixtures.ParseFixture();
        var locationKeys = slot.LocationIds.Values.ToArray();
        var itemKeys = slot.ItemIds.Values.ToArray();

        foreach (var crystalId in new[] { 24, 33, 45 })
        {
            CollectionAssert.DoesNotContain(locationKeys, $"bbee_mind_crystal_{crystalId}");
            CollectionAssert.Contains(itemKeys, $"bbee_item_mind_crystal_{crystalId}");
        }

        Assert.AreEqual(
            39,
            locationKeys.Count(key => key.StartsWith("bbee_mind_crystal_", System.StringComparison.Ordinal)));
        Assert.AreEqual(
            49,
            locationKeys.Count(key => key.StartsWith("bbee_mind_level_", System.StringComparison.Ordinal)));
        CollectionAssert.DoesNotContain(locationKeys, "bbee_mind_level_1");
    }

    [TestMethod]
    public void MindLevelOneLocationIsRejectedAsRetired()
    {
        var root = TestFixtures.Slot();
        var ids = (JObject)root["location_ids"]!;
        var keys = (JObject)root["location_keys"]!;
        var levelTwo = ids.Properties()
            .First(property => property.Value.Value<string>() == "bbee_mind_level_2");
        ids[levelTwo.Name] = "bbee_mind_level_1";
        var levelTwoKey = keys.Properties()
            .First(property => property.Value.Value<string>() == "bbee_mind_level_2");
        keys[levelTwoKey.Name] = "bbee_mind_level_1";

        AssertRejected(root, "retired");
    }

    [TestMethod]
    public void CatalogTwelveRemovedLocationsAreRetired()
    {
        foreach (var id in new long[] { 6304001, 6306019, 6306022, 6306033 })
            Assert.IsTrue(ApSlotDataContract.RetiredLocationIds.Contains(id), id.ToString());

        foreach (var key in new[]
                 {
                     "bbee_mind_level_1", "bbee_mind_crystal_24",
                     "bbee_mind_crystal_33", "bbee_mind_crystal_45"
                 })
        {
            Assert.IsTrue(ApSlotDataContract.RetiredLocationKeys.Contains(key), key);
        }
    }

    [TestMethod]
    public void CrystalLocationWithoutACrystalItemIsRejected()
    {
        var root = TestFixtures.Slot();
        var ids = (JObject)root["location_ids"]!;
        var keys = (JObject)root["location_keys"]!;
        var crystalTwo = ids.Properties()
            .First(property => property.Value.Value<string>() == "bbee_mind_crystal_2");
        ids[crystalTwo.Name] = "bbee_mind_crystal_1";
        var crystalTwoKey = keys.Properties()
            .First(property => property.Value.Value<string>() == "bbee_mind_crystal_2");
        keys[crystalTwoKey.Name] = "bbee_mind_crystal_1";

        AssertRejected(root, "location_ids");
    }

    [TestMethod]
    public void SeedMissingAFillerItemIsRejected()
    {
        // Catalog 2.0.0 made the item catalog exact again: the #140 zone-item
        // retirement changed catalog_version, so a pre-2.0.0 item set is blocked
        // instead of silently lacking ids.
        var root = TestFixtures.Slot();
        var itemIds = (JObject)root["item_ids"]!;
        var itemKeys = (JObject)root["item_keys"]!;
        itemIds.Remove("6205003");
        itemKeys.Remove("Filler: AP");

        AssertRejected(root, "item_ids");
    }

    [TestMethod]
    public void ShippedFixtureParsesFromPlainClrValues()
    {
        var root = TestFixtures.Slot();
        var raw = root.Properties().ToDictionary(
            property => property.Name,
            property => ToClr(property.Value));

        Assert.IsTrue(
            ApSlotData.TryParse(raw, TestFixtures.Dlc, out var slot, out var error, out _),
            error.ToString());
        Assert.AreEqual(244, slot.ItemIds.Count);
        Assert.IsFalse(slot.DeathLink);
    }

    [TestMethod]
    public void MissingSlotDataIsRejected()
    {
        Assert.IsFalse(
            ApSlotData.TryParse(
                (IReadOnlyDictionary<string, object>?)null,
                TestFixtures.Dlc,
                out _,
                out var error,
                out _));
        Assert.AreEqual("missing", error.Code);
    }

    [TestMethod]
    public void MissingFieldIsRejected()
    {
        var root = TestFixtures.Slot();
        root.Remove("location_ids");
        AssertRejected(root, "location_ids");
    }

    [TestMethod]
    public void ExtraFieldIsRejected()
    {
        var root = TestFixtures.Slot();
        root["unexpected"] = 1;
        AssertRejected(root, "slot_data");
    }

    [TestMethod]
    public void SchemaVersionMismatchIsRejected()
    {
        var root = TestFixtures.Slot();
        root["schema_version"] = ApSlotDataContract.SchemaVersion + 1;
        AssertRejected(root, "schema_version");
    }

    [TestMethod]
    public void CatalogVersionMismatchIsRejected()
    {
        var root = TestFixtures.Slot();
        root["catalog_version"] = ApSlotDataContract.CatalogVersion + 1;
        AssertRejected(root, "catalog_version");
    }

    /// <summary>The server payload with a different world_version, parsed by the contract client.</summary>
    private static bool TryParseServerVersion(
        ApWorldVersion server,
        out ApSlotData slot,
        out ApSlotDataError error,
        out string? warning)
    {
        var root = TestFixtures.Slot();
        root["world_version"] = server.ToString();
        return TestFixtures.TryParse(root, ContractWorld, out slot, out error, out warning);
    }

    [TestMethod]
    public void WorldMajorMismatchIsRejectedWithBothVersions()
    {
        var server = new ApWorldVersion(
            ContractWorld.Major + 1, ContractWorld.Minor, ContractWorld.Patch);
        Assert.IsFalse(TryParseServerVersion(server, out _, out var error, out _));
        Assert.AreEqual("world_version", error.Code);
        StringAssert.Contains(error.Message, server.ToString());
        StringAssert.Contains(error.Message, ContractWorld.ToString());
        StringAssert.Contains(error.Message, "Major versions must match");
    }

    [TestMethod]
    public void WorldMinorOlderThanClientConnectsWithoutWarning()
    {
        var server = new ApWorldVersion(
            ContractWorld.Major, Math.Max(0, ContractWorld.Minor - 1), ContractWorld.Patch);
        Assert.IsTrue(
            TryParseServerVersion(server, out var slot, out var error, out var warning),
            error.ToString());
        Assert.IsNull(warning);
        Assert.AreEqual(server, slot.WorldVersion);
    }

    [TestMethod]
    public void WorldMinorNewerThanClientWarnsAndPasses()
    {
        var server = new ApWorldVersion(
            ContractWorld.Major, ContractWorld.Minor + 1, ContractWorld.Patch);
        Assert.IsTrue(
            TryParseServerVersion(server, out var slot, out var error, out var warning),
            error.ToString());
        Assert.IsNotNull(warning);
        StringAssert.Contains(warning, server.ToString());
        StringAssert.Contains(warning, ContractWorld.ToString());
        StringAssert.Contains(warning.ToLowerInvariant(), "newer");
        Assert.AreEqual(server, slot.WorldVersion);
    }

    [TestMethod]
    public void WorldPatchOlderThanClientConnectsWithoutWarning()
    {
        // The payload stays on the contract version; only the installed client patch differs.
        Assert.IsTrue(
            TestFixtures.TryParse(
                TestFixtures.Slot(),
                new ApWorldVersion(
                    ContractWorld.Major,
                    ContractWorld.Minor,
                    ContractWorld.Patch + 1),
                out _,
                out var error,
                out var warning),
            error.ToString());
        Assert.IsNull(warning);
    }

    [TestMethod]
    public void WorldPatchNewerThanClientConnectsWithoutWarning()
    {
        var server = new ApWorldVersion(
            ContractWorld.Major, ContractWorld.Minor, ContractWorld.Patch + 1);
        Assert.IsTrue(
            TryParseServerVersion(server, out _, out var error, out var warning),
            error.ToString());
        Assert.IsNull(warning);
    }

    [TestMethod]
    public void EqualWorldVersionConnectsCleanly()
    {
        Assert.IsTrue(
            TestFixtures.TryParse(
                TestFixtures.Slot(),
                ContractWorld,
                out _,
                out var error,
                out var warning),
            error.ToString());
        Assert.IsNull(warning);
    }

    [TestMethod]
    public void MalformedWorldVersionIsRejected()
    {
        var root = TestFixtures.Slot();
        root["world_version"] = "1.2";

        Assert.IsFalse(
            TestFixtures.TryParse(root, ContractWorld, out _, out var error, out _));
        Assert.AreEqual("world_version", error.Code);
        StringAssert.Contains(error.Message, "semantic version");
    }

    [TestMethod]
    public void StartingCharacterMustNotBeInCharacters()
    {
        var root = TestFixtures.Slot();
        var starting = root["starting_character"]!.Value<int>();
        var characters = (JArray)root["characters"]!;
        characters[0] = starting;

        AssertRejected(root, "starting_character");
    }

    [TestMethod]
    public void UnknownActorInCharactersIsRejected()
    {
        var root = TestFixtures.Slot();
        var characters = (JArray)root["characters"]!;
        characters[0] = 999999;

        AssertRejected(root, "characters");
    }

    [TestMethod]
    public void ItemIdOutsideTheCatalogRangeIsRejected()
    {
        var root = TestFixtures.Slot();
        var ids = (JObject)root["item_ids"]!;
        ids["6299999"] = "bbee_item_trap_short";

        AssertRejected(root, "item_ids");
    }

    [TestMethod]
    public void ItemKeyFamilyMismatchIsRejected()
    {
        var root = TestFixtures.Slot();
        var ids = (JObject)root["item_ids"]!;
        var characterKey = ids["6200001"]!.Value<string>();
        var fillerKey = ids["6205001"]!.Value<string>();
        ids["6200001"] = fillerKey;
        ids["6205001"] = characterKey;

        AssertRejected(root, "item_ids");
    }

    [DataTestMethod]
    [DataRow(6202001, ApItemKey.MindUpgradeKey)]
    [DataRow(6203001, ApItemKey.MindCrystalPrefix)]
    [DataRow(6204001, ApItemKey.TrapPrefix)]
    [DataRow(6205001, ApItemKey.FillerPrefix)]
    [DataRow(6206006, ApItemKey.ProgressiveZoneAccessKey)]
    [DataRow(6207001, ApItemKey.HeatRegulatorKey)]
    [DataRow(6207002, ApItemKey.AdvancedModeKey)]
    [DataRow(6207003, ApItemKey.NormalModeKey)]
    [DataRow(6208001, ApItemKey.RebornLifeKey)]
    [DataRow(6208002, ApItemKey.TacticRarityKey)]
    public void FixedFamilyKeysUseTheCanonicalItemKeyConstants(int itemId, string expected)
    {
        // ApSlotData validates against ApItemKey (#169 follow-up); this pins the fixture
        // side so a key rename cannot pass because both sides moved independently.
        var itemIds = (JObject)TestFixtures.Slot()["item_ids"]!;
        var actual = itemIds[itemId.ToString(System.Globalization.CultureInfo.InvariantCulture)]!
            .Value<string>();

        if (expected.EndsWith('_'))
            StringAssert.StartsWith(actual, expected, $"item {itemId}");
        else
            Assert.AreEqual(expected, actual, $"item {itemId}");
    }

    [TestMethod]
    public void DuplicateItemKeyIsRejected()
    {
        var root = TestFixtures.Slot();
        var ids = (JObject)root["item_ids"]!;
        var duplicate = ids["6200002"]!.Value<string>();
        ids["6200003"] = duplicate;

        AssertRejected(root, "item_ids");
    }

    [TestMethod]
    public void RetiredItemIdIsRejected()
    {
        var root = TestFixtures.Slot();
        var ids = (JObject)root["item_ids"]!;
        var key = ids["6200001"]!.Value<string>();
        ids.Remove("6200001");
        ids["6200018"] = key;

        AssertRejected(root, "retired");
    }

    [TestMethod]
    public void LocationIdOutsideTheCatalogRangeIsRejected()
    {
        var root = TestFixtures.Slot();
        var ids = (JObject)root["location_ids"]!;
        ids["6399999"] = "bbee_boss_503301";

        AssertRejected(root, "location_ids");
    }

    [TestMethod]
    public void DuplicateLocationKeyIsRejected()
    {
        var root = TestFixtures.Slot();
        var ids = (JObject)root["location_ids"]!;
        ids["6300001"] = "bbee_boss_503301";

        AssertRejected(root, "location_ids");
    }

    [TestMethod]
    public void LocationKeyFamilyMismatchIsRejected()
    {
        var root = TestFixtures.Slot();
        var ids = (JObject)root["location_ids"]!;
        var zoneKey = ids["6300001"]!.Value<string>();
        var bossKey = ids["6303001"]!.Value<string>();
        ids["6300001"] = bossKey;
        ids["6303001"] = zoneKey;

        AssertRejected(root, "location_ids");
    }

    [TestMethod]
    public void ItemKeysMustMatchItemIds()
    {
        var root = TestFixtures.Slot();
        var keys = (JObject)root["item_keys"]!;
        keys.Remove(keys.Properties().First().Name);

        AssertRejected(root, "item_keys");
    }

    [TestMethod]
    public void LocationKeysMustMatchLocationIds()
    {
        var root = TestFixtures.Slot();
        var keys = (JObject)root["location_keys"]!;
        keys.Remove(keys.Properties().First().Name);

        AssertRejected(root, "location_keys");
    }

    [TestMethod]
    public void UnknownDlcTagIsRejected()
    {
        var root = TestFixtures.Slot();
        var owned = (JArray)root["options"]!["dlc_owned"]!;
        owned.Add("Tsubaki");

        AssertRejected(root, "options.dlc_owned");
    }

    [TestMethod]
    public void StartingCharacterAsAnUnownedDlcActorIsRejected()
    {
        var root = TestFixtures.Slot();
        var dlcCharacters = (JArray)root["dlc_characters"]!;
        var unlucky = dlcCharacters[0]!.Value<int>();
        var tag = TestFixtures.Dlc.Packs.First(pack => pack.ActorId == unlucky).Tag;

        root["starting_character"] = unlucky;
        var characters = (JArray)root["characters"]!;
        var entry = characters.First(item => item.Value<int>() == unlucky);
        characters.Remove(entry);
        dlcCharacters.Remove(dlcCharacters.First(item => item.Value<int>() == unlucky));

        var owned = (JArray)root["options"]!["dlc_owned"]!;
        owned.Remove(owned.First(item => item.Value<string>() == tag));

        AssertRejected(root, "starting_character");
    }

    [TestMethod]
    public void DlcCharactersMustMatchDeclaredTags()
    {
        var root = TestFixtures.Slot();
        var dlc = (JArray)root["dlc_characters"]!;
        dlc.RemoveAt(0);

        AssertRejected(root, "dlc_characters");
    }

    [TestMethod]
    public void CollabOptionMustMatchEntitledSet()
    {
        var root = TestFixtures.Slot();
        root["options"]!["include_collab_characters"] = false;

        AssertRejected(root, "characters");
    }

    [TestMethod]
    public void TrapItemsMustMatchTheCatalog()
    {
        var root = TestFixtures.Slot();
        var traps = (JObject)root["trap_items"]!;
        traps.Remove(traps.Properties().First().Name);

        AssertRejected(root, "trap_items");
    }

    [TestMethod]
    public void ZoneAccessItemsMustCoverZones2To6()
    {
        var root = TestFixtures.Slot();
        var zones = (JObject)root["zone_access_items"]!;
        zones.Remove("6");

        AssertRejected(root, "zone_access_items");
    }

    [TestMethod]
    public void ZoneAccessItemsAllMapToTheProgressiveKey()
    {
        var root = TestFixtures.Slot();
        var zones = (JObject)root["zone_access_items"]!;

        Assert.AreEqual(5, zones.Count);
        foreach (var property in zones.Properties())
        {
            Assert.AreEqual(
                "bbee_item_progressive_zone_access",
                property.Value.Value<string>(),
                $"zone {property.Name}");
        }
    }

    [TestMethod]
    public void LegacyPerZoneAccessKeyIsRejected()
    {
        var root = TestFixtures.Slot();
        var zones = (JObject)root["zone_access_items"]!;
        zones["2"] = "bbee_item_zone_access_2";

        AssertRejected(root, "zone_access_items");
    }

    [TestMethod]
    public void MissingDeathLinkDefaultsToFalse()
    {
        var root = TestFixtures.Slot();
        root.Remove("death_link");
        ((JObject)root["options"]!).Remove("death_link");

        Assert.IsTrue(
            TestFixtures.TryParse(root, ContractWorld, out var slot, out var error, out _),
            error.ToString());
        Assert.IsFalse(slot.DeathLink);
        Assert.IsFalse(slot.Options.DeathLink);
    }

    [TestMethod]
    public void MissingPotentialHandlingDefaultsToAddToPool()
    {
        var root = TestFixtures.Slot();
        ((JObject)root["options"]!).Remove("potential_handling");

        Assert.IsTrue(
            TestFixtures.TryParse(root, ContractWorld, out var slot, out var error, out _),
            error.ToString());
        Assert.AreEqual(ApPotentialMode.AddToPool, slot.Options.PotentialHandling);
        Assert.IsFalse(slot.Options.IsAutoGrant);
    }

    [TestMethod]
    public void PreMajorSeedIsBlockedByTheMajorGate()
    {
        // 2.0.0 is a breaking release: a 1.4.x seed is refused before any option
        // default is applied, whatever fields it is missing.
        var root = TestFixtures.Slot();
        root["world_version"] = "1.4.0";
        ((JObject)root["options"]!).Remove("potential_handling");

        Assert.IsFalse(
            TestFixtures.TryParse(root, ContractWorld, out _, out var error, out _));
        Assert.AreEqual("world_version", error.Code);
        StringAssert.Contains(error.Message, "Major versions must match");
    }

    [TestMethod]
    public void MissingDifficultyUnlocksDefaultsOff()
    {
        var root = TestFixtures.Slot();
        ((JObject)root["options"]!).Remove("difficulty_unlocks");

        Assert.IsTrue(
            TestFixtures.TryParse(root, ContractWorld, out var slot, out var error, out _),
            error.ToString());
        Assert.IsFalse(slot.Options.DifficultyUnlocks);
        Assert.IsFalse(slot.Options.IsModeLadder);
    }

    [TestMethod]
    public void DifficultyUnlocksTrueEnablesTheModeLadder()
    {
        var root = TestFixtures.Slot();
        root["options"]!["difficulty_unlocks"] = true;

        Assert.IsTrue(
            TestFixtures.TryParse(root, ContractWorld, out var slot, out var error, out _),
            error.ToString());
        Assert.IsTrue(slot.Options.DifficultyUnlocks);
        Assert.IsTrue(slot.Options.IsModeLadder);
    }

    [TestMethod]
    public void NonBooleanDifficultyUnlocksIsRejected()
    {
        var root = TestFixtures.Slot();
        root["options"]!["difficulty_unlocks"] = "yes";

        AssertRejected(root, "options.difficulty_unlocks");
    }

    [TestMethod]
    public void ProgressiveEntropySettingsDefaultTo100By10AndZeroItemsForNormal()
    {
        var root = TestFixtures.Slot();
        var options = (JObject)root["options"]!;
        options.Remove("starting_minimum_entropy");
        options.Remove("progressive_entropy_step");
        options.Remove("progressive_entropy_items");

        Assert.IsTrue(
            TestFixtures.TryParse(root, ContractWorld, out var slot, out var error, out _),
            error.ToString());
        Assert.AreEqual(100, slot.Options.StartingMinimumEntropy);
        Assert.AreEqual(10, slot.Options.ProgressiveEntropyStep);
        Assert.AreEqual(0, slot.Options.ProgressiveEntropyItems, "#170: normal places no regulator.");
    }

    [TestMethod]
    public void ProgressiveEntropySettingsParseCustomValues()
    {
        var root = TestFixtures.Slot();
        root["options"]!["difficulty_model"] = "progressive_entropy";
        root["options"]!["starting_minimum_entropy"] = 50;
        root["options"]!["progressive_entropy_step"] = 5;
        root["options"]!["progressive_entropy_items"] = 10;

        Assert.IsTrue(
            TestFixtures.TryParse(root, ContractWorld, out var slot, out var error, out _),
            error.ToString());
        Assert.AreEqual(50, slot.Options.StartingMinimumEntropy);
        Assert.AreEqual(5, slot.Options.ProgressiveEntropyStep);
        Assert.AreEqual(10, slot.Options.ProgressiveEntropyItems);
    }

    [TestMethod]
    public void NormalEntropyItemCountAcceptsZeroAndTheLegacyTen()
    {
        foreach (var count in new[] { 0, 10 })
        {
            var root = TestFixtures.Slot();
            root["options"]!["progressive_entropy_items"] = count;

            Assert.IsTrue(
                TestFixtures.TryParse(root, ContractWorld, out var slot, out var error, out _),
                error.ToString());
            Assert.AreEqual(
                0,
                slot.Options.ProgressiveEntropyItems,
                "#170: a normal seed never applies a regulator, even in a legacy payload.");
        }

        var invalid = TestFixtures.Slot();
        invalid["options"]!["progressive_entropy_items"] = 4;
        AssertRejected(invalid, "options.progressive_entropy_items");
    }

    [TestMethod]
    public void ProgressiveEntropyItemCountMustMatch()
    {
        var root = TestFixtures.Slot();
        root["options"]!["difficulty_model"] = "progressive_entropy";
        root["options"]!["starting_minimum_entropy"] = 50;
        root["options"]!["progressive_entropy_step"] = 10;
        root["options"]!["progressive_entropy_items"] = 4;

        AssertRejected(root, "options.progressive_entropy_items");
    }

    [TestMethod]
    public void ProgressiveEntropyStepMustBeFiveOrTen()
    {
        var root = TestFixtures.Slot();
        root["options"]!["progressive_entropy_step"] = 7;

        AssertRejected(root, "options.progressive_entropy_step");
    }

    [TestMethod]
    public void UnknownPotentialHandlingIsRejected()
    {
        var root = TestFixtures.Slot();
        root["options"]!["potential_handling"] = "automatic";

        AssertRejected(root, "options.potential_handling");
    }

    [TestMethod]
    public void MissingGoalOptionsDefaultToTheHistoricalGoal()
    {
        var root = TestFixtures.Slot();
        var options = (JObject)root["options"]!;
        foreach (var key in new[]
                 {
                     "victory_condition", "goal_character_count",
                     "goal_specific_character", "goal_clear_count",
                     "goal_minimum_difficulty", "goal_minimum_heat"
                 })
        {
            options.Remove(key);
        }

        Assert.IsTrue(
            TestFixtures.TryParse(root, ContractWorld, out var slot, out var error, out _),
            error.ToString());
        Assert.AreEqual(
            ApSlotOptions.GoalConditionDistinctCharacters,
            slot.Options.VictoryCondition);
        Assert.AreEqual(3, slot.Options.GoalCharacterCount);
        Assert.AreEqual(0, slot.Options.GoalSpecificCharacter);
        Assert.AreEqual(3, slot.Options.GoalClearCount);
        Assert.AreEqual(
            ApSlotOptions.GoalDifficultyAny, slot.Options.GoalMinimumDifficulty);
        Assert.AreEqual(0, slot.Options.GoalMinimumHeat);
    }

    [TestMethod]
    public void GoalOptionsParseCustomValues()
    {
        var root = TestFixtures.Slot();
        root["options"]!["victory_condition"] =
            ApSlotOptions.GoalConditionSpecificCharacter;
        root["options"]!["goal_character_count"] = 2;
        root["options"]!["goal_specific_character"] = 103501;
        root["options"]!["goal_clear_count"] = 5;
        root["options"]!["goal_minimum_difficulty"] =
            ApSlotOptions.GoalDifficultyExtreme;
        root["options"]!["goal_minimum_heat"] = 60;

        Assert.IsTrue(
            TestFixtures.TryParse(root, ContractWorld, out var slot, out var error, out _),
            error.ToString());
        Assert.AreEqual(
            ApSlotOptions.GoalConditionSpecificCharacter,
            slot.Options.VictoryCondition);
        Assert.AreEqual(2, slot.Options.GoalCharacterCount);
        Assert.AreEqual(103501, slot.Options.GoalSpecificCharacter);
        Assert.AreEqual(5, slot.Options.GoalClearCount);
        Assert.AreEqual(
            ApSlotOptions.GoalDifficultyExtreme, slot.Options.GoalMinimumDifficulty);
        Assert.AreEqual(60, slot.Options.GoalMinimumHeat);
    }

    [TestMethod]
    public void UnknownVictoryConditionIsRejected()
    {
        var root = TestFixtures.Slot();
        root["options"]!["victory_condition"] = "race";
        AssertRejected(root, "options.victory_condition");
    }

    [TestMethod]
    public void UnknownGoalDifficultyIsRejected()
    {
        var root = TestFixtures.Slot();
        root["options"]!["goal_minimum_difficulty"] = "nightmare";
        AssertRejected(root, "options.goal_minimum_difficulty");
    }

    [TestMethod]
    public void GoalSpecificCharacterMustBeEntitled()
    {
        var root = TestFixtures.Slot();
        root["options"]!["victory_condition"] =
            ApSlotOptions.GoalConditionSpecificCharacter;
        root["options"]!["goal_specific_character"] = 999999;
        AssertRejected(root, "options.goal_specific_character");
    }

    [TestMethod]
    public void GoalSpecificCharacterMustBeZeroForOtherConditions()
    {
        var root = TestFixtures.Slot();
        root["options"]!["goal_specific_character"] = 100101;
        AssertRejected(root, "options.goal_specific_character");
    }

    [TestMethod]
    public void GoalCharacterCountAboveTheEntitledSetIsRejected()
    {
        // slot_data-n16.json omits Naoto, so its entitled set is 16.
        var root = JObject.Parse(
            System.IO.File.ReadAllText(
                System.IO.Path.Combine(TestFixtures.Directory, "slot_data-n16.json")));
        root["options"]!["goal_character_count"] = 17;
        AssertRejected(root, "options.goal_character_count");
    }

    [TestMethod]
    public void GoalRangesAreValidated()
    {
        var cases = new (string Field, int Value)[]
        {
            ("goal_character_count", 0),
            ("goal_character_count", 18),
            ("goal_clear_count", 0),
            ("goal_clear_count", 100),
            ("goal_minimum_heat", -1),
            ("goal_minimum_heat", 101)
        };

        foreach (var (field, value) in cases)
        {
            var root = TestFixtures.Slot();
            root["options"]![field] = value;
            AssertRejected(root, $"options.{field}");
        }
    }

    [TestMethod]
    public void UnknownOptionsFieldWarnsInsteadOfBlockingTheMinorUpgrade()
    {
        // #138 owner decision: an additive options.* field from a newer minor connects
        // with a warning and keeps this client's default behaviour.
        var root = TestFixtures.Slot();
        root["options"]!["future_option"] = true;

        Assert.IsTrue(
            TestFixtures.TryParse(root, ContractWorld, out var slot, out var error, out var warning),
            error.ToString());
        Assert.IsNotNull(warning);
        StringAssert.Contains(warning, "future_option");
        Assert.AreEqual(ApPotentialMode.AutoGrant, slot.Options.PotentialHandling);
    }

    [TestMethod]
    public void OptionsDeathLinkAloneIsAccepted()
    {
        var root = TestFixtures.Slot();
        root["options"]!["death_link"] = true;
        root.Remove("death_link");

        Assert.IsTrue(
            TestFixtures.TryParse(root, ContractWorld, out var slot, out var error, out _),
            error.ToString());
        Assert.IsTrue(slot.DeathLink);
    }

    [TestMethod]
    public void DeathLinkAndOptionsMustAgree()
    {
        var root = TestFixtures.Slot();
        var value = root["death_link"]!.Value<bool>();
        root["options"]!["death_link"] = !value;

        AssertRejected(root, "death_link");
    }

    [TestMethod]
    public void WrongDeathLinkTypeIsRejected()
    {
        var root = TestFixtures.Slot();
        root["death_link"] = 1;

        AssertRejected(root, "death_link");
    }

    [TestMethod]
    public void WrongZoneAccessKeyIsRejected()
    {
        var root = TestFixtures.Slot();
        var zones = (JObject)root["zone_access_items"]!;
        zones["6"] = "bbee_item_mind_crystal_2";

        AssertRejected(root, "zone_access_items");
    }

    [TestMethod]
    public void MissingMindUpgradeKeyIsRejected()
    {
        var root = TestFixtures.Slot();
        var ids = (JObject)root["item_ids"]!;
        var mindId = ids.Properties().First(property => property.Value.Value<string>() == "bbee_item_mind_upgrade").Name;
        ids[mindId] = "bbee_item_mind_crystal_2";

        AssertRejected(root, "item_ids");
    }

    [TestMethod]
    public void RetiredNativeHeatDifficultyIsRejected()
    {
        var root = TestFixtures.Slot();
        root["options"]!["difficulty_model"] = "native_heat";

        AssertRejected(root, "difficulty_model");
    }

    [TestMethod]
    public void ForcedMaxDifficultyIsRejected()
    {
        var root = TestFixtures.Slot();
        root["options"]!["difficulty_model"] = "forced_max";

        AssertRejected(root, "difficulty_model");
    }

    [TestMethod]
    public void ProgressiveEntropyDifficultyIsAccepted()
    {
        var root = TestFixtures.Slot();
        root["options"]!["difficulty_model"] = "progressive_entropy";
        root["options"]!["progressive_entropy_items"] = 10;

        Assert.IsTrue(
            TestFixtures.TryParse(root, ContractWorld, out var slot, out var error, out _),
            $"the 2.1.0 difficulty model was rejected: {error}");
        Assert.IsTrue(slot.Options.IsProgressiveEntropy);
        Assert.IsFalse(slot.Options.IsNormalDifficulty);
    }

    private static void AssertRejected(JObject root, string expectedField)
    {
        Assert.IsFalse(
            TestFixtures.TryParse(root, ContractWorld, out _, out var error, out _),
            "the payload was accepted but should have been rejected");
        StringAssert.Contains(error.ToString().ToLowerInvariant(), expectedField.ToLowerInvariant());
    }

    /// <summary>Converts JTokens to the plain CLR shapes a JSON serializer may produce.</summary>
    private static object ToClr(JToken token)
        => token.Type switch
        {
            JTokenType.Object => ((JObject)token).Properties()
                .ToDictionary(property => property.Name, property => ToClr(property.Value)),
            JTokenType.Array => ((JArray)token).Select(ToClr).ToArray(),
            JTokenType.Integer => token.Value<long>(),
            JTokenType.Boolean => token.Value<bool>(),
            JTokenType.String => token.Value<string>()!,
            JTokenType.Null => null!,
            _ => token
        };
}
