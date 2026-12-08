using System;
using System.IO;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace BbEeArchipelagoMod.Tests;

/// <summary>
/// #179 follow-up: player-facing text uses the confirmed <c>LEXICON.md</c> names. The
/// DeathLink cause is shown to other games' players, the BepInEx config descriptions are
/// shown in the mod settings UI, and the world README is shown on GitHub. Internal
/// reference documents may keep the internal game terms; these surfaces may not.
/// </summary>
[TestClass]
public sealed class PlayerTextLexiconTests
{
    private static readonly string RepoRoot = Path.GetFullPath(
        Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", ".."));

    private static string RepoFile(params string[] parts)
        => Path.Combine(RepoRoot, Path.Combine(parts));

    [DataTestMethod]
    [DataRow("Config/ApConfig.cs")]
    [DataRow("DeathLink/ApDeathLinkPolicy.cs")]
    [DataRow("Data/ui_strings.json")]
    [DataRow("worlds/bbee/README.md")]
    public void PlayerFacingSurfacesUseMindTrainingSession(string relativePath)
    {
        var text = File.ReadAllText(RepoFile(relativePath.Split('/')));
        Assert.IsFalse(
            text.Contains("Breed run", StringComparison.OrdinalIgnoreCase),
            $"{relativePath} still says 'Breed run'; use 'Mind Training session'");
    }

    [TestMethod]
    public void WorldReadmeDocumentsTheProgressiveZoneAccessFamily()
    {
        var text = File.ReadAllText(RepoFile("worlds", "bbee", "README.md"));
        Assert.IsFalse(
            text.Contains("Zone 2..6 Access", StringComparison.Ordinal),
            "the five per-zone items were retired in 2.0.0");
        StringAssert.Contains(text, "Progressive Zone Access");
    }
}
