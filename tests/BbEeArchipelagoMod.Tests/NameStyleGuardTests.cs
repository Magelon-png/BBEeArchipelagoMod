using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Newtonsoft.Json.Linq;

namespace BbEeArchipelagoMod.Tests;

/// <summary>
/// #179: AP-authored item and location names use one consistent title style. The world
/// suite owns the catalog-level audit; this guard keeps the shipped <c>slot_data</c>
/// fixtures honest, because a regenerated fixture is where a renamed or newly added
/// name first reaches the client. Game-provided names (actors, Potential lines, Mind
/// Crystals, bosses) are excluded: their spelling is the game's localization.
/// </summary>
[TestClass]
public sealed class NameStyleGuardTests
{
    private static readonly string[] ApItemPrefixes =
    {
        "Character: ",
        "Filler: ",
        "Trap: "
    };

    private static readonly HashSet<string> ApItemNames = new(StringComparer.Ordinal)
    {
        "Progressive Mind Upgrade",
        "Progressive Zone Access",
        "Progressive Entropy Reduction",
        "Advanced Mode",
        "Normal Mode",
        "Escape death",
        "Tactic Rarity"
    };

    private static readonly Regex[] ApLocationPatterns =
    {
        new(@"^Mind Upgrade - Level \d+$", RegexOptions.CultureInvariant),
        new(@"^Tactics Collected - \d+$", RegexOptions.CultureInvariant),
        new(@"^Mind Crystal - .+$", RegexOptions.CultureInvariant),
        new(@"^.+ - Zone \d+$", RegexOptions.CultureInvariant),
        new(@"^.+ - Zone \d+: .+$", RegexOptions.CultureInvariant),
        new(@"^.+ - Clear$", RegexOptions.CultureInvariant)
    };

    private static readonly Regex Wrapper = new(
        @"^.+ - (Zone \d+(: .+)?|Clear)$|^Mind Crystal - .+$",
        RegexOptions.CultureInvariant);

    private static readonly string[] GameProvidedExamples =
    {
        "Character: Λ-No.11-",
        "Jin Kisaragi - Fubuki /Sekkajin",
        "Noel Vermillion - Zero-gun: Fenrir/Bullet Rain",
        "Jin Kisaragi - Universal Enhancement Ⅰ",
        "Jin Kisaragi - Universal Enhancement Ⅱ",
        "Es - Type:Assaulter \"Tristan",
        "Mind Crystal - Curse to Boon"
    };

    [TestMethod]
    public void SlotDataFixturesUseTheApNameStyle()
    {
        var fixtures = Directory.GetFiles(TestFixtures.Directory, "slot_data*.json");
        Assert.AreNotEqual(0, fixtures.Length, "the shipped slot_data fixtures are missing");

        foreach (var fixture in fixtures)
        {
            var label = Path.GetFileName(fixture);
            var root = JObject.Parse(File.ReadAllText(fixture));

            foreach (var mapName in new[] { "item_keys", "location_keys" })
            {
                Assert.IsInstanceOfType(root[mapName], typeof(JObject), $"{label} has no {mapName}");
                var map = (JObject)root[mapName]!;

                foreach (var entry in map.Properties())
                {
                    var name = entry.Name;
                    var isItem = mapName == "item_keys";

                    if (isItem ? !IsApItem(name) : !IsApLocation(name))
                        continue;

                    AssertApStyle(name, $"{label} {mapName}");
                }
            }
        }
    }

    [TestMethod]
    public void SlotDataFixturesCarryTheConfirmedApItemNames()
    {
        foreach (var fixture in Directory.GetFiles(TestFixtures.Directory, "slot_data*.json"))
        {
            var label = Path.GetFileName(fixture);
            var itemKeys = (JObject)JObject.Parse(File.ReadAllText(fixture))["item_keys"]!;

            foreach (var name in ApItemNames)
            {
                Assert.IsTrue(
                    itemKeys.ContainsKey(name),
                    $"{label} lacks the confirmed AP item name '{name}'");
            }

            Assert.IsFalse(
                itemKeys.ContainsKey("Progressive entropy reduction"),
                $"{label} still ships the old sentence-case name");
            Assert.IsFalse(
                itemKeys.ContainsKey("Reborn Life"),
                $"{label} still ships the old Reborn Life name (use Escape death)");
        }
    }

    [TestMethod]
    public void SlotDataFixturesKeepTheGameProvidedExceptions()
    {
        foreach (var fixture in Directory.GetFiles(TestFixtures.Directory, "slot_data*.json"))
        {
            var label = Path.GetFileName(fixture);
            var root = JObject.Parse(File.ReadAllText(fixture));
            var itemKeys = (JObject)root["item_keys"]!;
            var locationKeys = (JObject)root["location_keys"]!;

            foreach (var name in GameProvidedExamples)
            {
                var present = itemKeys.ContainsKey(name) || locationKeys.ContainsKey(name);
                Assert.IsTrue(
                    present,
                    $"{label} lost the game-provided name '{name}'");
            }
        }
    }

    private static bool IsApItem(string name)
        => ApItemPrefixes.Any(prefix => name.StartsWith(prefix, StringComparison.Ordinal))
           || ApItemNames.Contains(name);

    private static bool IsApLocation(string name)
        => ApLocationPatterns.Any(pattern => pattern.IsMatch(name));

    private static void AssertApStyle(string name, string label)
    {
        Assert.IsFalse(string.IsNullOrEmpty(name), $"{label} has an empty name");
        Assert.IsTrue(char.IsUpper(name[0]), $"{label} must start with a capital: '{name}'");
        Assert.IsFalse(name.Contains("  ", StringComparison.Ordinal), $"{label} has a double space: '{name}'");
        Assert.AreEqual(name, name.Trim(), $"{label} has surrounding whitespace: '{name}'");
        Assert.IsFalse(
            name[^1] is '.' or ',' or ';' or ':',
            $"{label} has trailing punctuation: '{name}'");

        if (Wrapper.IsMatch(name))
        {
            Assert.AreEqual(
                1,
                CountOccurrences(name, " - "),
                $"{label} must use exactly one ' - ' separator: '{name}'");
        }
        else
        {
            Assert.IsFalse(name.Contains('"'), $"{label} contains a double quote: '{name}'");
        }
    }

    private static int CountOccurrences(string text, string value)
    {
        var count = 0;
        var index = 0;
        while ((index = text.IndexOf(value, index, StringComparison.Ordinal)) >= 0)
        {
            count++;
            index += value.Length;
        }

        return count;
    }
}
