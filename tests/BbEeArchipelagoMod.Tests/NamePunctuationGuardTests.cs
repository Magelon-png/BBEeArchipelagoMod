using System;
using System.IO;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Newtonsoft.Json.Linq;

namespace BbEeArchipelagoMod.Tests;

/// <summary>
/// #155: item and location names are a stable public surface. The separator is the
/// spaced ASCII hyphen (<c>" - "</c>); the em dash (U+2014) is not allowed. This guard
/// covers the shipped <c>slot_data</c> fixtures and the player-facing UI strings so a
/// regenerated fixture or a new string cannot silently reintroduce it.
/// </summary>
[TestClass]
public sealed class NamePunctuationGuardTests
{
    private const char EmDash = '\u2014';

    [TestMethod]
    public void SlotDataFixturesHaveNoEmDashInItemOrLocationNames()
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
                    Assert.IsFalse(
                        entry.Name.Contains(EmDash),
                        $"{label} {mapName} name contains U+2014: {entry.Name}");
                    var key = entry.Value.Value<string>() ?? string.Empty;
                    Assert.IsFalse(
                        key.Contains(EmDash),
                        $"{label} {mapName} key contains U+2014: {key}");
                }
            }
        }
    }

    [TestMethod]
    public void PlayerFacingUiStringsHaveNoEmDash()
    {
        var path = Path.Combine(TestFixtures.Directory, "ui_strings.json");
        Assert.IsTrue(File.Exists(path), "ui_strings.json is not copied to the test output");

        var text = File.ReadAllText(path);
        var index = text.IndexOf(EmDash, StringComparison.Ordinal);
        Assert.AreEqual(
            -1,
            index,
            $"ui_strings.json contains U+2014: {text.Substring(Math.Max(0, index - 40), 81)}");
    }
}
