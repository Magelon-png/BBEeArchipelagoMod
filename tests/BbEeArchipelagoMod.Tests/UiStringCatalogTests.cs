using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Newtonsoft.Json.Linq;

namespace BbEeArchipelagoMod.Tests;

/// <summary>
/// Every literal <c>Strings.Get</c>/<c>Strings.Format</c> key must exist in the shipped
/// catalog. The reverse direction (a catalog key nobody reads) is a cleanup concern, not
/// a runtime failure, and keys composed by a helper are covered by the helper's own test.
/// </summary>
[TestClass]
public sealed class UiStringCatalogTests
{
    private static readonly Regex LiteralKey = new(
        @"\.(?:Get|Format)\(""([a-z0-9_.]+)""",
        RegexOptions.CultureInvariant);

    private static readonly string RepoRoot = Path.GetFullPath(
        Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", ".."));

    [TestMethod]
    public void EveryLiteralStringKeyExists()
    {
        var catalog = (JObject)JObject.Parse(
            File.ReadAllText(Path.Combine(RepoRoot, "Data", "ui_strings.json")))
            ["strings"]!["en"]!;

        var keys = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var directory in new[] { "UI", "Runtime", "Saves" })
        {
            foreach (var file in Directory.GetFiles(
                         Path.Combine(RepoRoot, directory), "*.cs", SearchOption.AllDirectories))
            {
                foreach (Match match in LiteralKey.Matches(File.ReadAllText(file)))
                    keys.Add(match.Groups[1].Value);
            }
        }

        Assert.AreNotEqual(0, keys.Count, "no literal string keys found");
        var missing = new List<string>();
        foreach (var key in keys)
        {
            if (catalog[key] == null)
                missing.Add(key);
        }

        Assert.AreEqual(
            0,
            missing.Count,
            "literal UI string keys missing from Data/ui_strings.json: " + string.Join(", ", missing));
    }
}
