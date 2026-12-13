using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace BbEeArchipelagoMod.Tests;

/// <summary>
/// Guards the #185 wiring. The pure
/// <see cref="BbEeArchipelagoMod.Difficulty.ApDifficultyForcedPolicy"/> matrix is unit-tested
/// in <c>ApDifficultyForcedPolicyTests</c>, but the Unity-bound
/// <c>Difficulty/ApDifficultyService.cs</c> is deliberately not compiled into this test
/// project, so nothing else fails if a BuildPlan branch stops calling the policy. This
/// guard pins the source contract instead: both the connected and the cached plan must
/// gate the forced preset on <c>ApItemApplier.LedgerLoaded</c>, and the plan signature must
/// carry the gate so the module re-arms when the ledger finally loads.
/// </summary>
[TestClass]
public sealed class DifficultyWiringGuardTests
{
    [TestMethod]
    public void BothBuildPlanBranchesGateTheForcedPresetOnTheLedger()
    {
        var source = ReadSource("Difficulty", "ApDifficultyService.cs");

        var calls = Regex.Matches(source, @"ApDifficultyForcedPolicy\.Allow\(");
        Assert.IsTrue(
            calls.Count >= 2,
            "ApDifficultyService must call ApDifficultyForcedPolicy.Allow in both the connected " +
            $"and the cached BuildPlan branches; found {calls.Count}.");

        foreach (Match call in calls)
        {
            var closing = source.IndexOf(')', call.Index);
            Assert.IsTrue(
                closing > call.Index,
                "the Allow call is not closed in the scanned source.");

            StringAssert.Contains(
                source.Substring(call.Index, closing - call.Index + 1),
                "ApItemApplier.LedgerLoaded",
                "every Allow call must pass the ledger-loaded state; without it the #185 hold " +
                "lets the null-ledger 0-regulator preset replace a valid composition again.");
        }
    }

    [TestMethod]
    public void ThePlanSignatureCarriesTheForcedGateAndRegulators()
    {
        var source = ReadSource("Difficulty", "ApDifficultyBridge.cs");

        var signature = Regex.Match(
            source,
            @"public string Signature\s*=>(.*?);",
            RegexOptions.Singleline);
        Assert.IsTrue(signature.Success, "ApDifficultyBridge must define the plan Signature.");

        StringAssert.Contains(
            signature.Value,
            "AllowForced",
            "the signature must change when the ledger hold lifts so the JS module re-arms.");
        StringAssert.Contains(
            signature.Value,
            "HeatRegulators",
            "the signature must change when the ledger count loads so the JS module re-arms.");
    }

    private static string ReadSource(params string[] relative)
    {
        var root = FindRepositoryRoot();
        var parts = new[] { root }.Concat(relative).ToArray();
        var path = Path.Combine(parts);
        Assert.IsTrue(
            File.Exists(path),
            $"missing source file {string.Join("/", relative)}; the guard cannot scan it.");
        return File.ReadAllText(path);
    }

    private static string FindRepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory != null)
        {
            if (File.Exists(Path.Combine(directory.FullName, "BbEeArchipelagoMod.slnx")))
                return directory.FullName;
            directory = directory.Parent;
        }

        Assert.Fail("Could not locate the repository root (BbEeArchipelagoMod.slnx).");
        return string.Empty;
    }
}
