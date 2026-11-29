using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace BbEeArchipelagoMod.Tests;

/// <summary>
/// Guards the #122 Release contract: diagnostics probes, cheats and self-tests must not
/// exist in a Release build. The plugin project removes them from the compilation, so
/// this test checks that the exclusion is still present and that no diagnostics hotkey
/// slipped into a file that Release keeps.
/// </summary>
[TestClass]
public sealed class DiagnosticsReleaseGuardTests
{
    private static readonly string[] SourceTreeSkips =
    {
        ".git", "bin", "obj", "dist", "tools", "worlds", "tests"
    };

    /// <summary>
    /// The only production files allowed to register a hotkey. Diagnostics registers live
    /// in files excluded from Release. A new production hotkey must be added here on
    /// purpose so a probe cannot quietly ship.
    /// </summary>
    private static readonly HashSet<string> ProductionHotkeyFiles = new(StringComparer.Ordinal)
    {
        "Plugin.cs",
        "UI/ApUiHost.cs"
    };

    [TestMethod]
    public void ReleaseBuildExcludesDiagnosticsSources()
    {
        var root = FindRepositoryRoot();
        var csproj = File.ReadAllText(Path.Combine(root, "BbEeArchipelagoMod.csproj"));

        StringAssert.Contains(
            csproj,
            "<BbeeEnableDiagnostics Condition=\"'$(BbeeEnableDiagnostics)' == '' and '$(Configuration)' == 'Debug'\">true</BbeeEnableDiagnostics>",
            "The diagnostics compile switch must default to Debug only.");
        StringAssert.Contains(csproj, "<DefineConstants>$(DefineConstants);BBEE_DIAGNOSTICS</DefineConstants>");
        StringAssert.Contains(csproj, "<Compile Remove=\"Diagnostics/**/*.cs\"/>");
        StringAssert.Contains(csproj, "<Compile Remove=\"**/*Probe.cs\"/>");
        StringAssert.Contains(csproj, "<Compile Remove=\"**/*SelfTest.cs\"/>");

        var diagnosticsFiles = EnumeratePluginSources(root)
            .Where(relative => IsDiagnosticsSource(root, relative))
            .ToList();

        Assert.AreNotEqual(0, diagnosticsFiles.Count, "The guard found no diagnostics sources; the scan is broken.");

        foreach (var relative in diagnosticsFiles)
        {
            Assert.IsTrue(
                IsExcludedFromRelease(relative),
                $"{relative} is diagnostics-only but does not match the Release exclusion " +
                "(Diagnostics/, *Probe.cs or *SelfTest.cs). Move it or extend the exclusion.");
        }
    }

    [TestMethod]
    public void DiagnosticsConfigBindingsAreInsideTheDebugGuard()
    {
        var root = FindRepositoryRoot();
        var path = Path.Combine(root, "Config", "ApConfig.cs");
        var lines = File.ReadAllLines(path);
        var bindings = 0;

        for (var i = 0; i < lines.Length; i++)
        {
            if (!Regex.IsMatch(lines[i], "^\\s*\"Diagnostics\",\\s*$"))
                continue;

            bindings++;
            Assert.IsTrue(
                IsWithinDebugGuard(lines, i),
                $"Config/ApConfig.cs line {i + 1} binds a Diagnostics entry outside " +
                "#if BBEE_DIAGNOSTICS; a Release build would advertise it.");
        }

        Assert.IsTrue(bindings >= 20, $"Only {bindings} Diagnostics bindings were found; the scan is broken.");
    }

    [TestMethod]
    public void ReleaseHotkeyRegistrationsAreProductionOnly()
    {
        var root = FindRepositoryRoot();
        var offenders = new List<string>();

        foreach (var relative in EnumeratePluginSources(root))
        {
            if (IsExcludedFromRelease(relative) || ProductionHotkeyFiles.Contains(relative))
                continue;

            var text = File.ReadAllText(Path.Combine(root, relative));
            if (text.Contains("ApHotkeys.Register", StringComparison.Ordinal))
                offenders.Add(relative);
        }

        Assert.AreEqual(
            0,
            offenders.Count,
            "A hotkey registration exists in a file kept by Release. Diagnostics hotkeys " +
            "must stay in an excluded file; intentional production hotkeys must be added " +
            "to ProductionHotkeyFiles: " + string.Join(", ", offenders));
    }

    /// <summary>
    /// #131: the progress screen key is production, and the Debug-only mind-currency probe
    /// must no longer default to F2. A probe that keeps F2 would register two actions on
    /// one key in Debug and trip a misleading collision migration.
    /// </summary>
    [TestMethod]
    public void ProgressHotkeyIsProductionOnlyAndDebugProbeLeftF2()
    {
        var root = FindRepositoryRoot();
        var config = File.ReadAllText(Path.Combine(root, "Config", "ApConfig.cs"));

        var progress = Regex.Match(
            config,
            "ProgressHotkey = file\\.Bind\\(\\s*\"UI\",\\s*\"ProgressHotkey\",\\s*\"([^\"]+)\"");
        Assert.IsTrue(progress.Success, "Config/ApConfig.cs must bind UI/ProgressHotkey.");
        Assert.AreEqual("F2", progress.Groups[1].Value, "The progress screen default is F2.");

        var probe = Regex.Match(
            config,
            "MindCurrencyProbeKey = file\\.Bind\\(\\s*\"Diagnostics\",\\s*\"MindCurrencyProbeKey\",\\s*\"([^\"]+)\"");
        Assert.IsTrue(probe.Success, "Config/ApConfig.cs must bind Diagnostics/MindCurrencyProbeKey.");
        Assert.AreNotEqual(
            "F2",
            probe.Groups[1].Value,
            "The Debug-only mind-currency probe must not default to the progress key.");

        var registrarFiles = EnumeratePluginSources(root)
            .Where(relative => !IsExcludedFromRelease(relative))
            .Where(relative =>
            {
                var text = File.ReadAllText(Path.Combine(root, relative));
                return text.Contains("\"ui.progress\"", StringComparison.Ordinal)
                       && text.Contains("ApHotkeys.Register", StringComparison.Ordinal);
            })
            .ToList();

        Assert.AreEqual(
            1,
            registrarFiles.Count,
            "The progress hotkey must be registered by exactly one production file: " +
            string.Join(", ", registrarFiles));
        Assert.AreEqual("UI/ApUiHost.cs", registrarFiles[0]);
    }

    private static IEnumerable<string> EnumeratePluginSources(string root)
        => Directory
            .EnumerateFiles(root, "*.cs", SearchOption.AllDirectories)
            .Select(file => Path.GetRelativePath(root, file).Replace('\\', '/'))
            .Where(relative => !SourceTreeSkips.Any(skip =>
                relative.StartsWith(skip + "/", StringComparison.Ordinal)));

    private static bool IsDiagnosticsSource(string root, string relative)
    {
        var fileName = Path.GetFileName(relative);
        if (relative.StartsWith("Diagnostics/", StringComparison.Ordinal))
            return true;
        if (fileName.EndsWith("Probe.cs", StringComparison.Ordinal)
            || fileName.EndsWith("SelfTest.cs", StringComparison.Ordinal))
            return true;

        var text = File.ReadAllText(Path.Combine(root, relative));
        return text.Contains("namespace BbEeArchipelagoMod.Diagnostics", StringComparison.Ordinal)
               || Regex.IsMatch(text, @"class\s+\w+(Probe|SelfTest)\b");
    }

    private static bool IsExcludedFromRelease(string relative)
    {
        var fileName = Path.GetFileName(relative);
        return relative.StartsWith("Diagnostics/", StringComparison.Ordinal)
               || fileName.EndsWith("Probe.cs", StringComparison.Ordinal)
               || fileName.EndsWith("SelfTest.cs", StringComparison.Ordinal);
    }

    private static bool IsWithinDebugGuard(IReadOnlyList<string> lines, int index)
    {
        var depth = 0;
        var inDebug = false;

        for (var i = 0; i <= index; i++)
        {
            var trimmed = lines[i].Trim();

            if (trimmed.StartsWith("#if", StringComparison.Ordinal))
            {
                depth++;
                if (trimmed == "#if BBEE_DIAGNOSTICS")
                    inDebug = true;
            }
            else if (trimmed == "#else")
            {
                if (inDebug)
                    inDebug = false;
            }
            else if (trimmed == "#endif")
            {
                if (depth > 0)
                    depth--;
                if (depth == 0)
                    inDebug = false;
            }
        }

        return inDebug;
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
