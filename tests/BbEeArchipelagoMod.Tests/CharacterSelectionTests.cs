using System;
using System.Collections.Generic;
using System.Linq;
using BbEeArchipelagoMod.Client;
using BbEeArchipelagoMod.UI;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Newtonsoft.Json.Linq;

namespace BbEeArchipelagoMod.Tests;

/// <summary>
/// #153: the seed's included characters are a subset of the options-eligible set.
/// The mod must accept the subset, keep the full catalog maps, and bound the goal
/// and progress screen by the included set.
/// </summary>
[TestClass]
public sealed class CharacterSelectionTests
{
    [TestMethod]
    public void RandomSubsetIsAccepted()
    {
        var root = SubsetRoot(
            new[] { 100101, 100401, 103701 },
            selection: "random",
            count: 3,
            goalCharacterCount: 3);

        Assert.IsTrue(TryParse(root, out var slot, out var error), error.ToString());
        Assert.AreEqual(2, slot.Characters.Count);
        Assert.AreEqual(100101, slot.StartingCharacter);
        Assert.AreEqual(17, slot.EligibleCharacters);
        Assert.AreEqual(17, slot.KnownActors.Count);
        Assert.AreEqual(242, slot.ItemIds.Count);
        Assert.AreEqual(356, slot.LocationIds.Count);
        Assert.AreEqual(ApSlotOptions.CharacterSelectionRandom, slot.Options.CharacterSelection);
        Assert.AreEqual(3, slot.Options.CharacterCount);
        Assert.AreEqual(0, slot.Options.CharacterList.Count);
        CollectionAssert.AreEqual(new[] { 100401 }, slot.DlcCharacters.ToArray());
    }

    [TestMethod]
    public void EligibleButExcludedActorsAreAccepted()
    {
        var root = SubsetRoot(
            new[] { 100101, 100301, 103701 },
            selection: "random",
            count: 3,
            goalCharacterCount: 3);

        Assert.IsTrue(TryParse(root, out var slot, out var error), error.ToString());
        foreach (var actor in slot.KnownActors)
        {
            if (actor is 100101 or 100301 or 103701)
                continue;

            Assert.IsFalse(slot.Characters.Contains(actor), actor.ToString());
        }
    }

    [TestMethod]
    public void NonEligibleActorIsRejected()
    {
        var root = SubsetRoot(
            new[] { 100101, 100401, 103701 },
            selection: "random",
            count: 3,
            goalCharacterCount: 3);
        ((JArray)root["options"]!["dlc_owned"]!).Remove(
            ((JArray)root["options"]!["dlc_owned"]!)
                .Single(token => token.Value<string>() == "Rachel"));

        Assert.IsFalse(TryParse(root, out _, out var error));
        StringAssert.Contains(error.ToString(), "not eligible");
    }

    [TestMethod]
    public void CollabFlagMismatchIsRejected()
    {
        var root = SubsetRoot(
            new[] { 100101, 100301, 103701 },
            selection: "random",
            count: 3,
            goalCharacterCount: 3);
        root["options"]!["include_collab_characters"] = false;

        Assert.IsFalse(TryParse(root, out _, out var error));
        StringAssert.Contains(error.ToString(), "not eligible");
    }

    [TestMethod]
    public void DlcCharactersMustMatchTheIncludedSubset()
    {
        var root = SubsetRoot(
            new[] { 100101, 100401 },
            selection: "random",
            count: 2,
            goalCharacterCount: 2);

        root["dlc_characters"] = new JArray();
        Assert.IsFalse(TryParse(root, out _, out var error));
        StringAssert.Contains(error.ToString(), "dlc_characters");

        root["dlc_characters"] = new JArray(100401);
        Assert.IsTrue(TryParse(root, out var slot, out error), error.ToString());
        CollectionAssert.AreEqual(new[] { 100401 }, slot.DlcCharacters.ToArray());
    }

    [TestMethod]
    public void GoalCountUsesTheIncludedSet()
    {
        var root = SubsetRoot(
            new[] { 100101, 100301, 103701 },
            selection: "random",
            count: 3,
            goalCharacterCount: 3);
        root["options"]!["goal_character_count"] = 4;

        Assert.IsFalse(TryParse(root, out _, out var error));
        StringAssert.Contains(error.ToString(), "included characters");
    }

    [TestMethod]
    public void GoalSpecificCharacterUsesTheIncludedSet()
    {
        var root = SubsetRoot(
            new[] { 100101, 100301, 103701 },
            selection: "random",
            count: 3,
            goalCharacterCount: 3);
        root["options"]!["victory_condition"] = ApSlotOptions.GoalConditionSpecificCharacter;
        root["options"]!["goal_specific_character"] = 100201;

        Assert.IsFalse(TryParse(root, out _, out var error));
        StringAssert.Contains(error.ToString(), "not an included character");

        root["options"]!["goal_specific_character"] = 100301;
        Assert.IsTrue(TryParse(root, out var slot, out error), error.ToString());
        Assert.AreEqual(100301, slot.Options.GoalSpecificCharacter);
    }

    [TestMethod]
    public void ManualListMustMatchTheIncludedSet()
    {
        var root = SubsetRoot(
            new[] { 100101, 100301, 103701 },
            selection: "manual",
            list: new[] { "ragna", "noel", "icey" },
            goalCharacterCount: 3);

        Assert.IsTrue(TryParse(root, out var slot, out var error), error.ToString());
        CollectionAssert.AreEqual(
            new[] { "icey", "noel", "ragna" },
            slot.Options.CharacterList.OrderBy(key => key, StringComparer.Ordinal).ToArray());

        root["options"]!["character_list"] = new JArray("ragna", "noel");
        Assert.IsFalse(TryParse(root, out _, out error));
        StringAssert.Contains(error.ToString(), "character_list");
    }

    [TestMethod]
    public void DescribeReportsTheSelectionCounts()
    {
        var root = SubsetRoot(
            new[] { 100101, 100401, 103701 },
            selection: "random",
            count: 3,
            goalCharacterCount: 3);

        Assert.IsTrue(TryParse(root, out var slot, out var error), error.ToString());
        StringAssert.Contains(
            slot.Describe(),
            "starting=100101 characters=2 dlc=1 deathLink=False selection=random " +
            "eligible=17 included=3 excluded=14");
    }

    [TestMethod]
    public void ProgressScreenListsOnlyIncludedActors()
    {
        var root = SubsetRoot(
            new[] { 100101, 100301, 103701 },
            selection: "random",
            count: 3,
            goalCharacterCount: 3);
        Assert.IsTrue(TryParse(root, out var slot, out var error), error.ToString());

        var model = ApProgressPolicy.Build(new ApProgressInput
        {
            LocationIds = slot.LocationIds,
            LocationKeys = slot.LocationKeys,
            ItemIds = slot.ItemIds,
            ItemKeys = slot.ItemKeys,
            IncludedCharacters = new[] { slot.StartingCharacter }.Concat(slot.Characters).ToArray(),
            Live = true
        });

        Assert.AreEqual(3, model.Actors.Count, "only the included characters are listed");
        var ragna = model.Actors.Single(actor => actor.ActorId == 100101);
        Assert.IsTrue(ragna.InSeed);
        Assert.AreEqual(6, ragna.Zones.Count);

        Assert.IsFalse(
            model.Actors.Any(actor => actor.ActorId == 100201),
            "Jin is eligible but excluded from this seed (#171).");
        Assert.IsFalse(model.Actors.Any(actor => actor.ActorId == 103401));
        Assert.IsFalse(model.Actors.Any(actor => actor.ActorId == 103501));
    }

    private static JObject SubsetRoot(
        int[] included,
        string selection,
        int? count = null,
        string[]? list = null,
        int goalCharacterCount = 3)
    {
        var root = TestFixtures.Slot();
        var options = (JObject)root["options"]!;
        var starting = included[0];
        var characters = included.Skip(1).ToArray();

        root["starting_character"] = starting;
        root["characters"] = new JArray(characters);
        root["dlc_characters"] = new JArray(
            characters.Where(actor => TestFixtures.Dlc.Actors.Contains(actor)));

        options["character_selection"] = selection;
        options["character_count"] = count ?? included.Length;
        options["character_list"] = new JArray(list ?? Array.Empty<string>());
        options["goal_character_count"] = goalCharacterCount;
        options["victory_condition"] = ApSlotOptions.GoalConditionDistinctCharacters;
        options["goal_specific_character"] = 0;
        return root;
    }

    private static bool TryParse(JObject root, out ApSlotData slot, out ApSlotDataError error)
        => ApSlotData.TryParse(
            TestFixtures.ToRaw(root),
            TestFixtures.Dlc,
            ApSlotDataContract.InstalledWorldVersion,
            out slot,
            out error,
            out _);
}
