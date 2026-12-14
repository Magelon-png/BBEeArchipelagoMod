using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using BbEeArchipelagoMod.Clear;
using BbEeArchipelagoMod.Client;
using BbEeArchipelagoMod.Items;
using BbEeArchipelagoMod.Potential;
using BbEeArchipelagoMod.Tactics;
using BbEeArchipelagoMod.UI;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace BbEeArchipelagoMod.Tests;

/// <summary>
/// #131: the pure progress model must derive every total from the seed, group the four
/// per-actor families, keep the shared families separate, and never hardcode a catalog
/// count. The potential mismatch is the only flagged direction (history without the item).
/// </summary>
[TestClass]
public sealed class ApProgressPolicyTests
{
    private const int Ragna = 100101;

    [TestMethod]
    public void GroupsPerActorFamiliesFromSlotData()
    {
        var slot = TestFixtures.ParseFixture();
        var checkedIds = new HashSet<long>
        {
            slot.LocationIds.First(pair => pair.Value == "bbee_100101_zone_1").Key,
            slot.LocationIds.First(pair => pair.Value == "bbee_100101_zoneboss_350601").Key
        };
        var pendingIds = new HashSet<long>
        {
            slot.LocationIds.First(pair => pair.Value == "bbee_100101_zone_2").Key
        };

        var model = Build(slot, checkedIds, pendingIds);
        var ragna = model.Actors.Single(actor => actor.ActorId == Ragna);

        Assert.IsTrue(ragna.InSeed, "Ragna has zone locations in the seed.");
        Assert.AreEqual("Ragna the Bloodedge", ragna.Name);
        Assert.AreEqual(6, ragna.Zones.Count);
        Assert.AreEqual(8, ragna.ZoneBosses.Count);
        Assert.IsNotNull(ragna.Clear);
        Assert.AreEqual(15, ragna.LocationTotal);
        Assert.AreEqual(2, ragna.LocationChecked);
        Assert.AreEqual(1, ragna.LocationPending);

        Assert.AreEqual(ApProgressStatus.Checked, ragna.Zones.Single(row => row.Key.EndsWith("_zone_1")).Status);
        Assert.AreEqual(ApProgressStatus.Pending, ragna.Zones.Single(row => row.Key.EndsWith("_zone_2")).Status);
        Assert.AreEqual(ApProgressStatus.Missing, ragna.Zones.Single(row => row.Key.EndsWith("_zone_3")).Status);
        Assert.AreEqual(
            "Ragna the Bloodedge - Zone 1",
            ragna.Zones.Single(row => row.Key.EndsWith("_zone_1")).Name);

        // Bosses are ordered by zone and then boss id, and carry the seed display name.
        Assert.AreEqual(1, ZoneOfBoss(ragna.ZoneBosses[0].Key));
        Assert.AreEqual(1, ZoneOfBoss(ragna.ZoneBosses[1].Key));
        Assert.AreEqual(2, ZoneOfBoss(ragna.ZoneBosses[2].Key));
    }

    [TestMethod]
    public void ZoneAccessTracksCopiesUnlockedZonesAndTheClearRequirement()
    {
        var slot = TestFixtures.ParseFixture();

        var none = ApProgressPolicy.Build(new ApProgressInput
        {
            LocationIds = slot.LocationIds,
            LocationKeys = slot.LocationKeys,
            ItemIds = slot.ItemIds,
            ItemKeys = slot.ItemKeys,
            ZoneAccessCopies = 0,
            ZoneAccessMaxCopies = 5,
            ZoneAccessRequiredCopies = 4,
            Live = true
        });
        Assert.AreEqual(0, none.ZoneAccess.Copies);
        Assert.AreEqual(0, none.ZoneAccess.UnlockedZones.Count);
        Assert.IsFalse(none.ZoneAccess.ClearReady);

        var three = ApProgressPolicy.Build(new ApProgressInput
        {
            LocationIds = slot.LocationIds,
            LocationKeys = slot.LocationKeys,
            ItemIds = slot.ItemIds,
            ItemKeys = slot.ItemKeys,
            ZoneAccessCopies = 3,
            ZoneAccessMaxCopies = 5,
            ZoneAccessRequiredCopies = 4,
            Live = true
        });
        CollectionAssert.AreEqual(new[] { 2, 3, 4 }, three.ZoneAccess.UnlockedZones.ToArray());
        Assert.IsFalse(three.ZoneAccess.ClearReady, "the clear needs the fourth copy");

        var four = ApProgressPolicy.Build(new ApProgressInput
        {
            LocationIds = slot.LocationIds,
            LocationKeys = slot.LocationKeys,
            ItemIds = slot.ItemIds,
            ItemKeys = slot.ItemKeys,
            ZoneAccessCopies = 4,
            ZoneAccessMaxCopies = 5,
            ZoneAccessRequiredCopies = 4,
            Live = true
        });
        CollectionAssert.AreEqual(new[] { 2, 3, 4, 5 }, four.ZoneAccess.UnlockedZones.ToArray());
        Assert.IsTrue(four.ZoneAccess.ClearReady);
    }

    [TestMethod]
    public void TotalsComeFromTheSeedAndNotFromFrozenCounts()
    {
        var model = Build(TestFixtures.ParseFixture());

        Assert.AreEqual(17, model.Actors.Count);
        Assert.AreEqual(255, model.ActorTotal, "17 actors x (6 zones + 8 bosses + 1 clear).");
        Assert.AreEqual(49, model.MindLevels.Total);
        Assert.AreEqual(39, model.MindCrystals.Total);
        Assert.AreEqual(10, model.Tactics.Total);
        Assert.AreEqual(3, model.SharedBosses.Total);
        Assert.AreEqual(101, model.SharedTotal);
        Assert.AreEqual(356, model.LocationTotal);
        Assert.IsTrue(model.HasSlotData);
        Assert.AreEqual(0, model.UnknownKeys);
    }

    [TestMethod]
    public void SubsetSeedListsOnlyIncludedCharactersInTheListAndTotals()
    {
        // #171: the F2 actor list is the included set (starting_character + characters),
        // never the full catalog item map. The n13 fixture excludes the four unowned DLC
        // actors; its full item maps still contain all 17 character/potential keys.
        var subset = TestFixtures.ParseFixture("slot_data-n13.json");
        var full = TestFixtures.ParseFixture();
        var excluded = new[] { 100401, 101401, 102201, 103101 };
        var included = new[] { subset.StartingCharacter }.Concat(subset.Characters).ToHashSet();

        Assert.AreEqual(13, included.Count);
        foreach (var actor in excluded)
            Assert.IsFalse(included.Contains(actor), $"actor {actor} must be excluded by the n13 fixture");

        var model = ApProgressPolicy.Build(new ApProgressInput
        {
            LocationIds = subset.LocationIds,
            LocationKeys = subset.LocationKeys,
            ItemIds = subset.ItemIds,
            ItemKeys = subset.ItemKeys,
            IncludedCharacters = included,
            // A received line for an excluded actor must not resurrect its row.
            ReceivedPotentials = excluded.Select(actor => new ApPotentialLine(actor, 1)).ToArray(),
            Live = true
        });

        Assert.AreEqual(13, model.Actors.Count, "one row per included character");
        Assert.AreEqual(195, model.ActorTotal, "13 included actors x (6 zones + 8 bosses + 1 clear)");
        Assert.IsTrue(model.Actors.Any(actor => actor.ActorId == subset.StartingCharacter));
        foreach (var actor in excluded)
            Assert.IsFalse(model.Actors.Any(row => row.ActorId == actor), $"actor {actor} is not in this seed");
        Assert.IsTrue(model.Actors.All(actor => actor.InSeed));

        var fullModel = ApProgressPolicy.Build(new ApProgressInput
        {
            LocationIds = full.LocationIds,
            LocationKeys = full.LocationKeys,
            ItemIds = full.ItemIds,
            ItemKeys = full.ItemKeys,
            IncludedCharacters = new[] { full.StartingCharacter }.Concat(full.Characters).ToHashSet(),
            Live = true
        });

        // Totals only count included actors.
        var excludedPotentialTotal = fullModel.Actors
            .Where(actor => excluded.Contains(actor.ActorId))
            .Sum(actor => actor.PotentialTotal);
        Assert.AreEqual(fullModel.PotentialTotal - excludedPotentialTotal, model.PotentialTotal);
        Assert.AreEqual(model.Actors.Sum(actor => actor.PotentialTotal), model.PotentialTotal);
        Assert.AreEqual(model.Actors.Sum(actor => actor.PotentialReceived), model.PotentialReceived);
    }

    [TestMethod]
    public void FullSeedStillListsEveryCharacterWhenTheIncludedSetIsTheEntitledSet()
    {
        var slot = TestFixtures.ParseFixture();
        var included = new[] { slot.StartingCharacter }.Concat(slot.Characters).ToHashSet();

        var model = ApProgressPolicy.Build(new ApProgressInput
        {
            LocationIds = slot.LocationIds,
            LocationKeys = slot.LocationKeys,
            ItemIds = slot.ItemIds,
            ItemKeys = slot.ItemKeys,
            IncludedCharacters = included,
            Live = true
        });

        Assert.AreEqual(17, model.Actors.Count);
        Assert.AreEqual(255, model.ActorTotal);
    }

    [TestMethod]
    public void RetiredLocationKeysAreAbsent()
    {
        var model = Build(TestFixtures.ParseFixture());
        var keys = AllKeys(model);

        Assert.IsFalse(keys.Contains("bbee_mind_level_1"), "Mind level 1 is retired by catalog 1.2.0.");
        Assert.IsFalse(keys.Contains("bbee_mind_crystal_24"));
        Assert.IsFalse(keys.Contains("bbee_mind_crystal_33"));
        Assert.IsFalse(keys.Contains("bbee_mind_crystal_45"));
        Assert.IsFalse(keys.Contains("bbee_start"));
    }

    [TestMethod]
    public void ActorWithoutZoneLocationsIsNotInTheSeedButKeepsPotentialLines()
    {
        // A future seed can omit an actor from the location map while its character and
        // potential items stay in the pool (the DLC/option case).
        var locationIds = new Dictionary<long, string> { [1] = "bbee_100201_zone_1" };
        var locationKeys = new Dictionary<string, string>
        {
            ["Jin Kisaragi - Zone 1"] = "bbee_100201_zone_1"
        };
        var itemIds = new Dictionary<long, string>
        {
            [6200001] = "bbee_item_character_100101",
            [6200002] = "bbee_item_character_100201",
            [6201001] = "bbee_item_potential_100101_1",
            [6201002] = "bbee_item_potential_100201_2"
        };
        var itemKeys = new Dictionary<string, string>
        {
            ["Character: Ragna the Bloodedge"] = "bbee_item_character_100101",
            ["Character: Jin Kisaragi"] = "bbee_item_character_100201",
            ["Ragna the Bloodedge - Attack"] = "bbee_item_potential_100101_1",
            ["Jin Kisaragi - Inferno Divider"] = "bbee_item_potential_100201_2"
        };

        var model = ApProgressPolicy.Build(new ApProgressInput
        {
            LocationIds = locationIds,
            LocationKeys = locationKeys,
            ItemIds = itemIds,
            ItemKeys = itemKeys,
            ReceivedPotentials = new[] { new ApPotentialLine(Ragna, 1) }
        });

        var ragna = model.Actors.Single(actor => actor.ActorId == Ragna);
        Assert.IsFalse(ragna.InSeed, "Ragna has no zone location in this synthetic seed.");
        Assert.AreEqual(0, ragna.LocationTotal);
        Assert.AreEqual(1, ragna.PotentialTotal);
        Assert.AreEqual(1, ragna.PotentialReceived);

        var jin = model.Actors.Single(actor => actor.ActorId == 100201);
        Assert.IsTrue(jin.InSeed);
        Assert.AreEqual(1, jin.LocationTotal);
    }

    [TestMethod]
    public void MismatchIsOnlyHistoryWithoutTheReceivedItem()
    {
        var slot = TestFixtures.ParseFixture();
        var received = new[]
        {
            new ApPotentialLine(Ragna, 1),
            new ApPotentialLine(Ragna, 4)
        };
        var history = new Dictionary<int, IReadOnlyCollection<int>>
        {
            // order 1 is owned and in history (normal), order 2 is history-only (mismatch),
            // order 7 is neither. Order 4 is received but not taken yet (normal).
            [Ragna] = new[] { 1, 2 }
        };

        var model = ApProgressPolicy.Build(new ApProgressInput
        {
            LocationIds = slot.LocationIds,
            LocationKeys = slot.LocationKeys,
            ItemIds = slot.ItemIds,
            ItemKeys = slot.ItemKeys,
            ReceivedPotentials = received,
            HistoryPotentials = history,
            Live = true
        });

        var ragna = model.Actors.Single(actor => actor.ActorId == Ragna);
        var owned = ragna.Potentials.Single(line => line.OrderId == 1);
        var historyOnly = ragna.Potentials.Single(line => line.OrderId == 2);
        var takenButNotOwned = ragna.Potentials.Single(line => line.OrderId == 4);
        var missing = ragna.Potentials.Single(line => line.OrderId == 7);

        Assert.IsTrue(owned.Received);
        Assert.IsTrue(owned.InHistory);
        Assert.IsFalse(owned.Mismatch);

        Assert.IsFalse(historyOnly.Received);
        Assert.IsTrue(historyOnly.InHistory);
        Assert.IsTrue(historyOnly.Mismatch);

        Assert.IsTrue(takenButNotOwned.Received);
        Assert.IsFalse(takenButNotOwned.InHistory);
        Assert.IsFalse(takenButNotOwned.Mismatch, "Received-but-not-taken is the normal state.");

        Assert.IsFalse(missing.Mismatch);
        Assert.AreEqual(1, model.PotentialMismatches);
        Assert.AreEqual(2, ragna.PotentialReceived);

        Assert.AreEqual("Ragna the Bloodedge - Attack", owned.Name);
    }

    [TestMethod]
    public void ActorNameFallbackSplitsOnTheAsciiSeparator()
    {
        // #155: without a Character item name, the display name comes from a zone
        // location shaped "<Character> - Zone N"; the separator is the spaced ASCII hyphen.
        var model = ApProgressPolicy.Build(new ApProgressInput
        {
            LocationIds = new Dictionary<long, string> { [1] = "bbee_100101_zone_1" },
            LocationKeys = new Dictionary<string, string>
            {
                ["Ragna the Bloodedge - Zone 1"] = "bbee_100101_zone_1"
            },
            ItemIds = new Dictionary<long, string> { [6201001] = "bbee_item_potential_100101_1" },
            ItemKeys = new Dictionary<string, string>
            {
                ["Ragna the Bloodedge - Attack"] = "bbee_item_potential_100101_1"
            }
        });

        var ragna = model.Actors.Single();
        Assert.AreEqual(Ragna, ragna.ActorId);
        Assert.AreEqual("Ragna the Bloodedge", ragna.Name);
    }

    [TestMethod]
    public void UnknownKeysAreIgnoredAndCounted()
    {
        var model = ApProgressPolicy.Build(new ApProgressInput
        {
            LocationIds = new Dictionary<long, string>
            {
                [1] = "bbee_100101_zone_1",
                [2] = "bbee_unknown_family_1"
            },
            LocationKeys = new Dictionary<string, string>
            {
                ["Ragna - Zone 1"] = "bbee_100101_zone_1",
                ["Mystery"] = "bbee_unknown_family_1"
            },
            ItemIds = new Dictionary<long, string>
            {
                [6200001] = "bbee_item_character_100101"
            },
            ItemKeys = new Dictionary<string, string>
            {
                ["Character: Ragna the Bloodedge"] = "bbee_item_character_100101"
            }
        });

        Assert.AreEqual(1, model.UnknownKeys);
        var ragna = model.Actors.Single();
        Assert.AreEqual(1, ragna.Zones.Count);
        Assert.AreEqual(1, model.LocationTotal);
    }

    [TestMethod]
    public void CheckedWinsOverPending()
    {
        var model = ApProgressPolicy.Build(new ApProgressInput
        {
            LocationIds = new Dictionary<long, string> { [1] = "bbee_mind_level_2" },
            LocationKeys = new Dictionary<string, string> { ["Mind Upgrade - Level 2"] = "bbee_mind_level_2" },
            IsChecked = id => id == 1,
            IsPending = id => id == 1
        });

        var entry = model.MindLevels.Entries.Single();
        Assert.AreEqual(ApProgressStatus.Checked, entry.Status);
        Assert.AreEqual(0, model.MindLevels.Pending);
    }

    [TestMethod]
    public void GoalUsesTheLedgerFacts()
    {
        var model = ApProgressPolicy.Build(new ApProgressInput
        {
            ClearedActors = new[] { 100101, 100201, 100101 },
            VictorySent = true,
            GoalCharacterCount = 3
        });

        Assert.AreEqual(2, model.Goal.Cleared);
        Assert.AreEqual(3, model.Goal.Required);
        Assert.AreEqual(ApGoalCondition.DistinctCharacters, model.Goal.Condition);
        Assert.IsTrue(model.Goal.UsesAnyDifficultyFilter);
        Assert.IsTrue(model.Goal.VictorySent);
    }

    [TestMethod]
    public void GoalUsesQualifiedProgressForNonDefaultConditions()
    {
        var specific = ApProgressPolicy.Build(new ApProgressInput
        {
            QualifiedActors = new[] { 103501 },
            GoalCondition = ApGoalCondition.SpecificCharacter,
            GoalSpecificActor = 103501,
            GoalMinimumDifficulty = ApGoalDifficulty.Advanced,
            GoalMinimumHeat = 50
        });
        Assert.AreEqual(1, specific.Goal.Cleared);
        Assert.AreEqual(1, specific.Goal.Required);
        Assert.IsFalse(specific.Goal.UsesAnyDifficultyFilter);

        var total = ApProgressPolicy.Build(new ApProgressInput
        {
            QualifiedClears = 2,
            GoalCondition = ApGoalCondition.TotalClears,
            GoalClearCount = 5
        });
        Assert.AreEqual(2, total.Goal.Cleared);
        Assert.AreEqual(5, total.Goal.Required);
    }

    [TestMethod]
    public void AnyDifficultyAlwaysUsesTheAnyFilterTemplate()
    {
        // #149 follow-up: `goal_minimum_difficulty: any` with a minimum Entropy is a legal
        // seed; its F2 line must use the "Any difficulty" template and never render
        // "Minimum Any".
        var hot = ApProgressPolicy.Build(new ApProgressInput
        {
            GoalCondition = ApGoalCondition.TotalClears,
            GoalClearCount = 2,
            GoalMinimumDifficulty = ApGoalDifficulty.Any,
            GoalMinimumHeat = 50
        });
        Assert.IsTrue(hot.Goal.UsesAnyDifficultyFilter);
        Assert.AreEqual(50, hot.Goal.MinimumHeat);

        var cold = ApProgressPolicy.Build(new ApProgressInput
        {
            GoalMinimumDifficulty = ApGoalDifficulty.Any,
            GoalMinimumHeat = 0
        });
        Assert.IsTrue(cold.Goal.UsesAnyDifficultyFilter);

        var tiered = ApProgressPolicy.Build(new ApProgressInput
        {
            GoalMinimumDifficulty = ApGoalDifficulty.Advanced,
            GoalMinimumHeat = 10
        });
        Assert.IsFalse(tiered.Goal.UsesAnyDifficultyFilter);
    }

    [TestMethod]
    public void NoSlotDataProducesAnEmptyModel()
    {
        var model = ApProgressPolicy.Build(new ApProgressInput
        {
            ReceivedPotentials = new[] { new ApPotentialLine(Ragna, 1) }
        });

        Assert.IsFalse(model.HasSlotData);
        Assert.AreEqual(0, model.LocationTotal);
        Assert.AreEqual(1, model.Actors.Count, "A received line still names its actor.");
        Assert.AreEqual(1, model.Actors[0].PotentialTotal);
    }

    [TestMethod]
    public void CacheKeepsTheSnapshotAcrossADisconnectKeyedByIdentity()
    {
        var cache = new ApProgressCache();
        var model = ApProgressPolicy.Build(new ApProgressInput
        {
            Live = true,
            CapturedAt = DateTimeOffset.UtcNow
        });

        var key = ApProgressCache.KeyOf("12345", 1, 2);
        cache.Store(key, generation: 7, model);

        Assert.IsTrue(cache.TryGet(ApProgressCache.KeyOf("12345", 1, 2), out var cached));
        Assert.AreSame(model, cached);
        Assert.IsTrue(cached.Live);
        Assert.AreEqual(7, cache.Generation);

        Assert.IsFalse(cache.TryGet(ApProgressCache.KeyOf("54321", 1, 2), out _), "Another seed must not reuse the snapshot.");
        Assert.IsFalse(cache.TryGet(ApProgressCache.KeyOf("12345", 1, 3), out _), "Another slot must not reuse the snapshot.");

        cache.Reset();
        Assert.IsFalse(cache.TryGet(key, out _));
    }

    [TestMethod]
    public void CachedLiveSnapshotIsRebasedToOfflineWhenServed()
    {
        // The cache stores the snapshot built while connected, so its Live flag is true.
        // The service rebases it on read; the model itself never promotes an offline copy.
        var live = ApProgressPolicy.Build(new ApProgressInput { Live = true });
        var cache = new ApProgressCache();
        cache.Store("seed|1|1", 1, live);

        Assert.IsTrue(cache.TryGet("seed|1|1", out var restored));
        Assert.IsTrue(restored.Live, "the stored snapshot keeps the capture-time flag");

        var offlineView = restored.WithLive(false);
        Assert.IsFalse(offlineView.Live);
        Assert.IsFalse(offlineView.WithLive(false).Live);
        Assert.IsTrue(offlineView.WithLive(true).Live);
    }

    [TestMethod]
    public void WithLiveRebasesOnlyTheSourceFlag()
    {
        var slot = TestFixtures.ParseFixture();
        var live = Build(slot);
        Assert.IsTrue(live.Live);

        var offline = live.WithLive(false);

        Assert.IsFalse(offline.Live);
        Assert.AreSame(live.Actors, offline.Actors);
        Assert.AreSame(live.Goal, offline.Goal);
        Assert.AreSame(live.ZoneAccess, offline.ZoneAccess);
        Assert.AreSame(live.MindProgress, offline.MindProgress);
        Assert.AreSame(live.MindLevels, offline.MindLevels);
        Assert.AreEqual(live.SharedSections.Count, offline.SharedSections.Count);
        for (var index = 0; index < live.SharedSections.Count; index++)
            Assert.AreSame(live.SharedSections[index], offline.SharedSections[index]);
        Assert.AreEqual(live.LocationTotal, offline.LocationTotal);
        Assert.AreEqual(live.PotentialMismatches, offline.PotentialMismatches);
        Assert.AreEqual(live.CapturedAt, offline.CapturedAt);
        Assert.IsTrue(live.Live, "the live snapshot must stay untouched");
        Assert.AreSame(offline, offline.WithLive(false), "rebasing to the same value is a no-op");
    }

    [TestMethod]
    public void HeatRegulatorDerivesTheSharedEntropyFloor()
    {
        Assert.AreEqual(100, BuildLadder(0).HeatRegulator.Floor);
        Assert.AreEqual(70, BuildLadder(3).HeatRegulator.Floor);
        Assert.AreEqual(0, BuildLadder(10).HeatRegulator.Floor);

        var authored = BuildLadder(12);
        Assert.AreEqual(10, authored.HeatRegulator.Copies, "copies clamp at 10");
        Assert.AreEqual(0, authored.HeatRegulator.Floor);

        var custom = ApProgressPolicy.Build(new ApProgressInput
        {
            ProgressiveEntropy = true,
            HeatRegulatorCopies = 4,
            HeatRegulatorMaxCopies = 10,
            HeatStartingMinimumEntropy = 50,
            HeatStep = 5
        });
        Assert.AreEqual(30, custom.HeatRegulator.Floor);

        var zero = ApProgressPolicy.Build(new ApProgressInput
        {
            ProgressiveEntropy = true,
            HeatRegulatorCopies = 3,
            HeatRegulatorMaxCopies = 0,
            HeatStartingMinimumEntropy = 50,
            HeatStep = 5
        });
        Assert.AreEqual(0, zero.HeatRegulator.Copies);
        Assert.AreEqual(50, zero.HeatRegulator.Floor);
    }

    [TestMethod]
    public void NormalSeedHasNoEntropyFloor()
    {
        var normal = Build(TestFixtures.ParseFixture());
        Assert.IsFalse(normal.HeatRegulator.Applies);
        Assert.AreEqual(0, normal.HeatRegulator.Floor, "a normal seed has no AP minimum Entropy");

        var explicitNormal = ApProgressPolicy.Build(new ApProgressInput
        {
            ProgressiveEntropy = false,
            HeatRegulatorCopies = 0,
            HeatRegulatorMaxCopies = 0,
            HeatStartingMinimumEntropy = 100,
            HeatStep = 10
        });
        Assert.IsFalse(explicitNormal.HeatRegulator.Applies);
        Assert.AreEqual(0, explicitNormal.HeatRegulator.Floor);

        Assert.IsTrue(BuildLadder(0).HeatRegulator.Applies);
    }

    [TestMethod]
    public void DifficultiesFollowTheModeLadderFlag()
    {
        var open = ApProgressPolicy.Build(new ApProgressInput());
        Assert.IsFalse(open.Difficulties.ModeLadder);
        Assert.IsTrue(open.Difficulties.NormalUnlocked);
        Assert.IsTrue(open.Difficulties.AdvancedUnlocked);
        Assert.IsTrue(open.Difficulties.ExtremeUnlocked);

        var locked = ApProgressPolicy.Build(new ApProgressInput { ModeLadder = true });
        Assert.IsTrue(locked.Difficulties.ModeLadder);
        Assert.IsFalse(locked.Difficulties.NormalUnlocked);
        Assert.IsFalse(locked.Difficulties.AdvancedUnlocked);
        Assert.IsTrue(locked.Difficulties.ExtremeUnlocked);

        var unlocked = ApProgressPolicy.Build(new ApProgressInput
        {
            ModeLadder = true,
            AdvancedModeUnlocked = true,
            NormalModeUnlocked = true
        });
        Assert.IsTrue(unlocked.Difficulties.NormalUnlocked);
        Assert.IsTrue(unlocked.Difficulties.AdvancedUnlocked);
    }

    [TestMethod]
    public void RebornLifeAndTacticRarityRowsFollowTheLedgerCounts()
    {
        var empty = ApProgressPolicy.Build(new ApProgressInput());
        Assert.AreEqual(0, empty.RebornLife.Copies);
        Assert.AreEqual(3, empty.RebornLife.MaxCopies);
        Assert.AreEqual(0, empty.RebornLife.Grant);
        Assert.AreEqual(0, empty.TacticRarity.Copies);
        Assert.AreEqual(3, empty.TacticRarity.MaxCopies);
        Assert.AreEqual(1, empty.TacticRarity.Floor, "0 copies is inert");

        var partial = ApProgressPolicy.Build(new ApProgressInput
        {
            RebornLifeCopies = 2,
            RebornLifeMaxCopies = 3,
            TacticRarityCopies = 2,
            TacticRarityMaxCopies = 3
        });
        Assert.AreEqual(2, partial.RebornLife.Grant);
        Assert.AreEqual(3, partial.TacticRarity.Floor);

        var capped = ApProgressPolicy.Build(new ApProgressInput
        {
            RebornLifeCopies = 9,
            RebornLifeMaxCopies = 3,
            TacticRarityCopies = 9,
            TacticRarityMaxCopies = 3
        });
        Assert.AreEqual(3, capped.RebornLife.Copies);
        Assert.AreEqual(3, capped.TacticRarity.Copies);
        Assert.AreEqual(4, capped.TacticRarity.Floor);

        var offline = capped.WithLive(false);
        Assert.AreSame(capped.RebornLife, offline.RebornLife);
        Assert.AreSame(capped.TacticRarity, offline.TacticRarity);
    }

    [DataTestMethod]
    [DataRow(0, ApTacticRarityTier.White)]
    [DataRow(1, ApTacticRarityTier.Blue)]
    [DataRow(2, ApTacticRarityTier.Purple)]
    [DataRow(3, ApTacticRarityTier.Gold)]
    [DataRow(9, ApTacticRarityTier.Gold)]
    public void TacticRarityFloorNamesTheGuaranteedTier(int copies, ApTacticRarityTier tier)
    {
        var progress = ApProgressPolicy.Build(new ApProgressInput
        {
            TacticRarityCopies = copies,
            TacticRarityMaxCopies = 3
        });

        Assert.AreEqual(tier, progress.TacticRarity.FloorTier);
    }

    [TestMethod]
    public void TacticRarityFloorIsSingleSourced()
    {
        // The floor formula lives in ApTacticRarity; the ledger and this screen delegate,
        // and JsParityTests pins the JS mirror to the same constants.
        CollectionAssert.AreEqual(
            new[] { 1, 2, 3, 4 },
            new[]
            {
                ApTacticRarity.Floor(0),
                ApTacticRarity.Floor(1),
                ApTacticRarity.Floor(2),
                ApTacticRarity.Floor(3)
            });
        Assert.AreEqual(ApTacticRarity.MaxFloor, ApTacticRarity.Floor(9));
        Assert.AreEqual(1, ApTacticRarity.Floor(-5));
        Assert.AreEqual(ApTacticRarity.MaxCopies, ApItemLedger.TacticRarityCap);

        var ledger = new ApItemLedger { TacticRarity = 2 };
        Assert.AreEqual(ApTacticRarity.Floor(2), ledger.TacticRarityFloor);
    }

    [TestMethod]
    public void FillerRowFollowsThePermanentReceivedCounts()
    {
        var empty = ApProgressPolicy.Build(new ApProgressInput());
        Assert.AreEqual(0, empty.Filler.ExchangePoints);
        Assert.AreEqual(0, empty.Filler.RepairKits);
        Assert.AreEqual(0, empty.Filler.SessionExchangePoints);
        Assert.AreEqual(0, empty.Filler.SessionRepairKits);

        var received = ApProgressPolicy.Build(new ApProgressInput
        {
            FillerExchangePoints = 3,
            FillerRepairKits = 2,
            FillerSessionExchangePoints = 600,
            FillerSessionRepairKits = 2
        });
        Assert.AreEqual(3, received.Filler.ExchangePoints);
        Assert.AreEqual(2, received.Filler.RepairKits);
        Assert.AreEqual(600, received.Filler.SessionExchangePoints);
        Assert.AreEqual(2, received.Filler.SessionRepairKits);

        var offline = received.WithLive(false);
        Assert.AreSame(received.Filler, offline.Filler);
    }

    [TestMethod]
    public void RebasedSnapshotKeepsTheSharedDifficultyRows()
    {
        var live = BuildLadder(4);
        var offline = live.WithLive(false);
        Assert.AreEqual(60, offline.HeatRegulator.Floor);
        Assert.AreSame(live.HeatRegulator, offline.HeatRegulator);
        Assert.AreSame(live.Difficulties, offline.Difficulties);
    }

    [TestMethod]
    public void MindProgressFollowsRawLevelAndCopies()
    {
        // #177: effective = min(raw, 5 x copies, 50), and the UI never derives it from
        // the checked Mind-level location count.
        AssertMind(expectedEffective: 0, raw: 0, copies: 0, expectedCap: 0);
        AssertMind(expectedEffective: 3, raw: 3, copies: 1, expectedCap: 5);
        AssertMind(expectedEffective: 5, raw: 10, copies: 1, expectedCap: 5);
        AssertMind(expectedEffective: 10, raw: 10, copies: 2, expectedCap: 10);
        AssertMind(expectedEffective: 50, raw: 50, copies: 10, expectedCap: 50);
        AssertMind(expectedEffective: 0, raw: 52, copies: 0, expectedCap: 0);
        AssertMind(expectedEffective: 50, raw: 52, copies: 10, expectedCap: 50);
        AssertMind(expectedEffective: 50, raw: 91, copies: 99, expectedCap: 50, expectedCopies: 10);

        var unavailable = ApProgressPolicy.Build(new ApProgressInput
        {
            MindRawLevel = null,
            MindCopies = 2
        }).MindProgress;
        Assert.IsFalse(unavailable.Available);
        Assert.AreEqual(0, unavailable.EffectiveLevel, "no snapshot is not level 0");
        Assert.AreEqual(2, unavailable.Copies);
        Assert.AreEqual(10, unavailable.EffectiveCap);
    }

    [TestMethod]
    public void MindProgressIsIndependentOfTheCheckedMindLevelLocations()
    {
        var locationIds = new Dictionary<long, string>();
        var locationKeys = new Dictionary<string, string>();
        for (var level = 2; level <= 10; level++)
        {
            var key = $"bbee_mind_level_{level}";
            locationIds[level] = key;
            locationKeys[$"Mind Upgrade - Level {level}"] = key;
        }

        var allChecked = ApProgressPolicy.Build(new ApProgressInput
        {
            LocationIds = locationIds,
            LocationKeys = locationKeys,
            IsChecked = _ => true,
            MindRawLevel = 10,
            MindCopies = 1,
            Live = true
        });
        var noneChecked = ApProgressPolicy.Build(new ApProgressInput
        {
            LocationIds = locationIds,
            LocationKeys = locationKeys,
            IsChecked = _ => false,
            MindRawLevel = 10,
            MindCopies = 1,
            Live = true
        });

        Assert.AreEqual(9, allChecked.MindLevels.Checked);
        Assert.AreEqual(0, noneChecked.MindLevels.Checked);
        Assert.AreEqual(5, allChecked.MindProgress.EffectiveLevel);
        Assert.AreEqual(5, noneChecked.MindProgress.EffectiveLevel);
        Assert.AreEqual(10, allChecked.MindProgress.RawLevel);
        Assert.AreEqual(10, noneChecked.MindProgress.RawLevel);
    }

    [TestMethod]
    public void ProgressTabsAreCharactersSharedBossesProgression()
    {
        CollectionAssert.AreEqual(
            new[]
            {
                ApProgressTab.Characters,
                ApProgressTab.Shared,
                ApProgressTab.Bosses,
                ApProgressTab.Progression
            },
            ApProgressTabs.Order.ToArray());
        Assert.AreEqual(4, ApProgressTabs.Count);
        Assert.AreEqual(ApProgressTab.Shared, ApProgressTabs.Next(ApProgressTab.Characters));
        Assert.AreEqual(ApProgressTab.Bosses, ApProgressTabs.Next(ApProgressTab.Shared));
        Assert.AreEqual(ApProgressTab.Progression, ApProgressTabs.Next(ApProgressTab.Bosses));
        Assert.AreEqual(ApProgressTab.Characters, ApProgressTabs.Next(ApProgressTab.Progression));
        Assert.AreEqual(ApProgressTab.Progression, ApProgressTabs.Previous(ApProgressTab.Characters));
        Assert.AreEqual(ApProgressTab.Characters, ApProgressTabs.Previous(ApProgressTab.Shared));
        Assert.AreEqual("progress.tab.characters", ApProgressTabs.NameKey(ApProgressTab.Characters));
        Assert.AreEqual("progress.tab.shared", ApProgressTabs.NameKey(ApProgressTab.Shared));
        Assert.AreEqual("progress.tab.bosses", ApProgressTabs.NameKey(ApProgressTab.Bosses));
        Assert.AreEqual("progress.tab.progression", ApProgressTabs.NameKey(ApProgressTab.Progression));
    }

    [TestMethod]
    public void ProgressionRowsHaveUiStrings()
    {
        var path = Path.Combine(TestFixtures.Directory, "ui_strings.json");
        Assert.IsTrue(File.Exists(path), "ui_strings.json is not copied to the test output");

        using var document = JsonDocument.Parse(File.ReadAllText(path));
        var english = document.RootElement
            .GetProperty("strings")
            .GetProperty("en");

        var keys = new List<string>
        {
            ApProgressUiKeys.TabCharacters,
            ApProgressUiKeys.TabShared,
            ApProgressUiKeys.TabProgression
        };
        keys.AddRange(ApProgressUiKeys.ProgressionRows);
        keys.Add(ApProgressUiKeys.TabBosses);
        keys.AddRange(ApProgressUiKeys.BossRows);
        foreach (var key in keys)
        {
            Assert.IsTrue(
                english.TryGetProperty(key, out var value),
                $"missing UI string {key}");
            Assert.IsFalse(
                string.IsNullOrWhiteSpace(value.GetString()),
                $"empty UI string {key}");
        }
    }

    private static void AssertMind(
        int expectedEffective,
        int raw,
        int copies,
        int expectedCap,
        int expectedCopies = -1)
    {
        var progress = ApProgressPolicy.Build(new ApProgressInput
        {
            MindRawLevel = raw,
            MindCopies = copies
        }).MindProgress;

        Assert.IsTrue(progress.Available);
        Assert.AreEqual(raw, progress.RawLevel);
        Assert.AreEqual(expectedCopies < 0 ? copies : expectedCopies, progress.Copies);
        Assert.AreEqual(expectedEffective, progress.EffectiveLevel);
        Assert.AreEqual(expectedCap, progress.EffectiveCap);
        Assert.AreEqual(10, progress.MaxCopies);
        Assert.AreEqual(50, progress.LevelCap);
    }

    private static ApProgressModel BuildLadder(int copies)
        => ApProgressPolicy.Build(new ApProgressInput
        {
            ProgressiveEntropy = true,
            HeatRegulatorCopies = copies,
            HeatRegulatorMaxCopies = 10,
            HeatStartingMinimumEntropy = 100,
            HeatStep = 10,
            ModeLadder = true,
            Live = true
        });

    private static ApProgressModel Build(
        ApSlotData slot,
        IReadOnlySet<long>? checkedIds = null,
        IReadOnlySet<long>? pendingIds = null)
        => ApProgressPolicy.Build(new ApProgressInput
        {
            LocationIds = slot.LocationIds,
            LocationKeys = slot.LocationKeys,
            ItemIds = slot.ItemIds,
            ItemKeys = slot.ItemKeys,
            IsChecked = id => checkedIds != null && checkedIds.Contains(id),
            IsPending = id => pendingIds != null && pendingIds.Contains(id),
            ClearedActors = Array.Empty<int>(),
            ProgressiveEntropy = slot.Options.IsProgressiveEntropy,
            Live = true
        });

    private static HashSet<string> AllKeys(ApProgressModel model)
    {
        var keys = new HashSet<string>(StringComparer.Ordinal);

        foreach (var section in model.SharedSections)
        {
            foreach (var entry in section.Entries)
                keys.Add(entry.Key);
        }

        foreach (var actor in model.Actors)
        {
            foreach (var entry in actor.Locations)
                keys.Add(entry.Key);
        }

        return keys;
    }

    private static int ZoneOfBoss(string key)
    {
        const string marker = "_zoneboss_";
        var index = key.IndexOf(marker, StringComparison.Ordinal);
        var bossId = int.Parse(key[(index + marker.Length)..]);
        return BbEeArchipelagoMod.Bosses.ApBossCatalog.TryZoneOfBoss(bossId, out var zone) ? zone : -1;
    }
}
