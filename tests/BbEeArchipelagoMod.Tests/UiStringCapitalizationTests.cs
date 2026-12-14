using System;
using System.IO;
using System.Text.RegularExpressions;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Newtonsoft.Json.Linq;

namespace BbEeArchipelagoMod.Tests;

/// <summary>
/// The UI copy treats the spaced ASCII hyphen and the pipe as section separators: a
/// lowercase letter directly after either reads as a missing sentence capital in the F2
/// rows, the legend and the footer bars. This guard covers the shipped English table.
/// </summary>
[TestClass]
public sealed class UiStringCapitalizationTests
{
    private static readonly Regex LowercaseSectionStart = new(
        @"(?: - | \| )([a-z])",
        RegexOptions.CultureInvariant);

    private static readonly string RepoRoot = Path.GetFullPath(
        Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", ".."));

    [TestMethod]
    public void SectionsAfterDashAndPipeStartWithACapital()
    {
        var path = Path.Combine(RepoRoot, "Data", "ui_strings.json");
        Assert.IsTrue(File.Exists(path), "Data/ui_strings.json is missing");

        var english = (JObject)JObject.Parse(File.ReadAllText(path))["strings"]!["en"]!;
        foreach (var entry in english.Properties())
        {
            var value = entry.Value.Value<string>() ?? string.Empty;
            var match = LowercaseSectionStart.Match(value);

            Assert.IsFalse(
                match.Success,
                $"{entry.Name} starts a section with a lowercase letter: {value}");
        }
    }
}
