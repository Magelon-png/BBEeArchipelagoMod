using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Newtonsoft.Json.Linq;

namespace BbEeArchipelagoMod.Tests;

/// <summary>
/// #164: trap names and trap player-facing copy say <c>debuff</c>, never <c>curse</c>.
/// The game-provided Mind Crystal <c>Curse to Boon</c> is the explicit exception and must
/// stay unchanged. This guard covers the committed catalog, the shipped slot_data
/// fixtures and the UI strings, so a regenerated file cannot reintroduce the old word.
/// </summary>
[TestClass]
public sealed class TrapWordingGuardTests
{
    private static readonly Regex TrapCurse = new(
        @"\bTrap:[^""\r\n]*\bcurse\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly string RepoRoot = Path.GetFullPath(
        Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", ".."));

    [TestMethod]
    public void CommittedCatalogHasNoCurseTrapName()
    {
        var path = Path.Combine(RepoRoot, "docs", "data", "23-item_catalog.csv");
        Assert.IsTrue(File.Exists(path), "the committed item catalog is missing");

        var lines = File.ReadAllLines(path);
        var trapNames = new List<string>();
        var hasCurseToBoon = false;

        foreach (var line in lines.Skip(1))
        {
            if (string.IsNullOrWhiteSpace(line))
                continue;

            // itemId,key,itemName,category,maxCopies,poolRole,... — the name may contain
            // commas only inside the quoted field, which this catalog does not use.
            var columns = line.Split(',');
            if (columns.Length < 3)
                continue;

            var name = columns[2];
            if (name.StartsWith("Trap:", StringComparison.Ordinal))
            {
                trapNames.Add(name);
                Assert.IsFalse(
                    name.Contains("curse", StringComparison.OrdinalIgnoreCase),
                    $"trap item name still says curse: {name}");
            }

            if (string.Equals(name, "Curse to Boon", StringComparison.Ordinal))
                hasCurseToBoon = true;
        }

        CollectionAssert.Contains(trapNames, "Trap: Short Debuff");
        CollectionAssert.Contains(trapNames, "Trap: Debuff Burst");
        CollectionAssert.Contains(trapNames, "Trap: Run Debuff");
        Assert.IsTrue(hasCurseToBoon, "the Curse to Boon crystal name must stay unchanged");
    }

    [TestMethod]
    public void SlotDataFixturesShipOnlyDebuffTrapNames()
    {
        var fixtures = Directory.GetFiles(TestFixtures.Directory, "slot_data*.json");
        Assert.AreNotEqual(0, fixtures.Length, "the shipped slot_data fixtures are missing");

        foreach (var fixture in fixtures)
        {
            var label = Path.GetFileName(fixture);
            var root = JObject.Parse(File.ReadAllText(fixture));
            var itemKeys = (JObject)root["item_keys"]!;

            foreach (var entry in itemKeys.Properties())
            {
                Assert.IsFalse(
                    TrapCurse.IsMatch(entry.Name),
                    $"{label} still ships a curse trap name: {entry.Name}");
            }

            Assert.IsTrue(itemKeys.ContainsKey("Trap: Debuff Burst"), $"{label} lacks the burst trap");
            Assert.IsTrue(itemKeys.ContainsKey("Curse to Boon"), $"{label} lost the crystal exception");
        }
    }

    [TestMethod]
    public void PlayerFacingUiStringsHaveNoCurseTrapCopy()
    {
        var path = Path.Combine(TestFixtures.Directory, "ui_strings.json");
        Assert.IsTrue(File.Exists(path), "ui_strings.json is not copied to the test output");

        var text = File.ReadAllText(path);
        var match = TrapCurse.Match(text);
        Assert.IsFalse(match.Success, $"ui_strings.json still says: {match.Value}");
    }
}
