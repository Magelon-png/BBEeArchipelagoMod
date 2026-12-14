using System;
using System.IO;
using System.Text.RegularExpressions;
using BbEeArchipelagoMod.Mind;
using BbEeArchipelagoMod.Tactics;
using BbEeArchipelagoMod.Traps;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace BbEeArchipelagoMod.Tests;

/// <summary>
/// #169 follow-up: the trap table lives in C# and a fail-safe mirror lives in
/// <c>js/bbee_traps.js</c>. The two copies must agree on the room budget, the burst
/// count, the severity caps and the native <c>effectRound</c> sentinel. The bridge
/// retry timeout is likewise repeated by every module; it must match the C# install
/// retry. These checks read the shipped sources, so a value change on one side fails
/// the suite even though neither language can import the other.
/// </summary>
[TestClass]
public sealed class JsParityTests
{
    private static readonly string RepoRoot = Path.GetFullPath(
        Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", ".."));

    private static string RepoFile(params string[] parts)
        => Path.Combine(RepoRoot, Path.Combine(parts));

    [TestMethod]
    public void TrapConstantsMatchTheJavaScriptMirror()
    {
        var text = File.ReadAllText(RepoFile("js", "bbee_traps.js"));

        Assert.AreEqual(ApTrapPolicy.ShortRooms, ReadInt(text, "SHORT_ROOMS"));
        Assert.AreEqual(ApTrapPolicy.BurstMaxCount, ReadInt(text, "BURST_MAX"));
        Assert.AreEqual(
            ApTrapPolicy.ShortAndBurstMaxSeverity,
            ReadInt(text, "SHORT_BURST_MAX_SEVERITY"));
        Assert.AreEqual(
            ApTrapPolicy.ZoneAndRunMaxSeverity,
            ReadInt(text, "LONG_LIVED_MAX_SEVERITY"));
        Assert.AreEqual(
            ApTrapPolicy.EffectRoundNeverExpires,
            ReadInt(text, "TRAP_EFFECT_ROUND"));

        // The catalog accepts every severity the short/burst budget can draw.
        Assert.AreEqual(ApTrapCatalog.MaxSeverity, ApTrapPolicy.ShortAndBurstMaxSeverity);
        Assert.AreEqual(ApTrapCatalog.MinSeverity, 1);
    }

    [TestMethod]
    public void TacticRarityConstantsMatchTheJavaScriptMirror()
    {
        var text = File.ReadAllText(RepoFile("js", "bbee_tactic_rarity.js"));

        Assert.AreEqual(ApTacticRarity.MaxFloor, ReadInt(text, "MAX_FLOOR"));

        // floorOf clamps the copies before the +1; the clamp literal is the C# copy cap.
        var clamp = Regex.Match(
            text,
            @"Math\.min\((\d+),\s*asInt\(copies",
            RegexOptions.CultureInvariant);
        Assert.IsTrue(clamp.Success, "could not find the floorOf copies clamp");
        Assert.AreEqual(
            ApTacticRarity.MaxCopies,
            int.Parse(clamp.Groups[1].Value),
            "the JS copies clamp must match the C# Tactic Rarity cap");
    }

    [TestMethod]
    public void MindConstantsMatchTheJavaScriptMirror()
    {
        // #177: the effective mind level `min(raw, 5 x copies, 50)` is enforced twice —
        // once in the pure policy and once in `bbee_mind.js` (the JS mirror gates the
        // live slot/effect writes). The constants must not drift.
        var text = File.ReadAllText(RepoFile("js", "bbee_mind.js"));

        Assert.AreEqual(ApMindPolicy.LevelsPerCopy, ReadInt(text, "LEVELS_PER_COPY"));
        Assert.AreEqual(ApMindPolicy.LevelCap, ReadInt(text, "LEVEL_CAP"));
        Assert.AreEqual(ApMindPolicy.MaxCopies, ReadInt(text, "MAX_COPIES"));
    }

    [TestMethod]
    public void EveryModuleUsesTheCsharpBridgeRetryTimeout()
    {
        var bridgeSource = File.ReadAllText(RepoFile("Runtime", "ApJsBridge.cs"));
        var expected = ReadInt(bridgeSource, "FailedEnvRetryMs");

        var modules = Directory.GetFiles(RepoFile("js"), "bbee_*.js");
        Assert.AreNotEqual(0, modules.Length, "no shipped JS modules found");

        var matches = 0;
        foreach (var module in modules)
        {
            var name = Path.GetFileName(module);
            var text = File.ReadAllText(module);
            foreach (Match match in Regex.Matches(
                         text,
                         @"BridgeFailedAt\s*<\s*(\d+)",
                         RegexOptions.IgnoreCase | RegexOptions.CultureInvariant))
            {
                matches++;
                Assert.AreEqual(
                    expected,
                    int.Parse(match.Groups[1].Value),
                    $"{name} uses its own bridge retry timeout");
            }
        }

        Assert.IsTrue(matches >= 10, $"expected the retry guard in every module, found {matches}");
    }

    private static int ReadInt(string text, string name)
    {
        var match = Regex.Match(
            text,
            @"\b" + Regex.Escape(name) + @"\s*[:=]\s*(?:const\s+int\s+)?(\d+)\b",
            RegexOptions.CultureInvariant);
        Assert.IsTrue(match.Success, $"could not find the '{name}' value");
        return int.Parse(match.Groups[1].Value);
    }
}
