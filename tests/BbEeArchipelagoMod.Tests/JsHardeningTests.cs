using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace BbEeArchipelagoMod.Tests;

/// <summary>
/// Static hardening guards for the external game-override scripts (#149 follow-up).
///
/// These tests do not run the game or Node. They pin the contracts that silently degrade
/// when a JavaScript field is renamed, a game object is read from the wrong copy, or a
/// new game module is required without verification. The behavioural harness in
/// <c>tools/js-tests</c> covers the runtime side; this file covers what a string scan can
/// prove on every <c>dotnet test</c> run (including CI without a game install).
/// </summary>
[TestClass]
public sealed class JsHardeningTests
{
    private static readonly string FixturesDir = Path.Combine(AppContext.BaseDirectory, "Fixtures");
    private static readonly string JsDir = Path.Combine(FixturesDir, "js");
    private static readonly string RepoRoot = Path.GetFullPath(
        Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", ".."));

    private static readonly Regex VersionHeader = new(@"// @version (\d+)");
    private static readonly Regex StateVersion = new(@"version: ""(\d+)""");
    private static readonly Regex RuntimeVersion = new(@"var RUNTIME_VERSION = ""(\d+)""");
    private static readonly Regex RequireCall = new(@"tryRequire\(""([^""]+)""\)");
    private static readonly Regex DirectRequire = new(@"\brequire\s*\(");
    private static readonly Regex RegisterCall = new(@"ap\.register\(""([a-z_]+)""");
    private static readonly Regex BridgeField = new(
        @"Get(?:Int|String|Bool|Long|Double)\(\s*[A-Za-z_][A-Za-z0-9_]*\s*,\s*""([A-Za-z0-9_]+)""");
    private static readonly Regex RuntimeFileConstant = new(
        @"public const string \w+ = ""(bbee_[a-z_]+\.js)"";");
    private static readonly Regex TryCallModule = new(@"TryCall\(""([a-z_]+)\.");
    private static readonly Regex LiteralPushType = new(@"runtime\.push\(""([A-Za-z0-9_]+)""");

    private static IEnumerable<string> JsFiles()
        => Directory.GetFiles(JsDir, "*.js").OrderBy(path => path, StringComparer.Ordinal);

    private static string Read(string path) => File.ReadAllText(path);

    private static string Js(string name) => Read(Path.Combine(JsDir, name));

    private static string SourceFile(string relative)
        => Read(Path.Combine(RepoRoot, relative));

    [TestMethod]
    public void EveryShippedScriptIsRegisteredUnderItsFileName()
    {
        var names = new List<string>();

        foreach (var file in JsFiles())
        {
            var name = Path.GetFileName(file);
            var text = Read(file);

            if (name == "foundation.js")
            {
                StringAssert.Contains(text, "globalThis.bbeeApFoundation");
                continue;
            }

            if (name == "bbee_runtime.js")
            {
                StringAssert.Contains(text, "runtime.register = function");
                continue;
            }

            var expected = name.Substring("bbee_".Length, name.Length - "bbee_".Length - ".js".Length);
            StringAssert.Contains(text, $"ap.register(\"{expected}\"", $"{name} must register '{expected}'");
            names.Add(expected);
        }

        CollectionAssert.AllItemsAreUnique(names, "two scripts register the same module name");
        Assert.AreEqual(16, names.Count, "registered feature module count");
    }

    [TestMethod]
    public void EveryScriptVersionHeaderMatchesItsReportedVersion()
    {
        foreach (var file in JsFiles())
        {
            var name = Path.GetFileName(file);
            var text = Read(file);
            var header = VersionHeader.Match(text);
            Assert.IsTrue(header.Success, $"{name} has no // @version header");

            if (name == "foundation.js")
            {
                continue;
            }

            var reported = name == "bbee_runtime.js"
                ? RuntimeVersion.Match(text)
                : StateVersion.Match(text);

            Assert.IsTrue(reported.Success, $"{name} reports no version in its snapshot");
            Assert.AreEqual(header.Groups[1].Value, reported.Groups[1].Value,
                $"{name} header version and reported version diverge");
        }
    }

    [TestMethod]
    public void EveryScriptIsInstalledByTheCSharpBridge()
    {
        var installed = RuntimeFileConstant.Matches(SourceFile("Runtime/ApJsBridge.cs"))
            .Select(match => match.Groups[1].Value)
            .ToHashSet(StringComparer.Ordinal);

        var shipped = JsFiles()
            .Select(file => Path.GetFileName(file) ?? string.Empty)
            .Where(name => name.StartsWith("bbee_", StringComparison.Ordinal))
            .ToHashSet(StringComparer.Ordinal);

        // foundation.js is installed by ApRuntimeHost, not by an ApJsBridge constant.
        CollectionAssert.AreEquivalent(
            shipped.ToList(),
            installed.ToList(),
            "a shipped bbee_*.js is not installed by ApJsBridge, or a constant names a missing file");
    }

    [TestMethod]
    public void CSharpModuleCallsResolveToARegisteredScript()
    {
        var registered = JsFiles()
            .Where(file => Path.GetFileName(file).StartsWith("bbee_", StringComparison.Ordinal))
            .Select(file => RegisterCall.Match(Read(file)))
            .Where(match => match.Success)
            .Select(match => match.Groups[1].Value)
            .ToHashSet(StringComparer.Ordinal);

        var calls = Directory
            .EnumerateFiles(RepoRoot, "*.cs", SearchOption.AllDirectories)
            .Where(path => !IsGenerated(path))
            .SelectMany(path => TryCallModule.Matches(Read(path)))
            .Select(match => match.Groups[1].Value)
            .Distinct(StringComparer.Ordinal)
            .OrderBy(name => name, StringComparer.Ordinal)
            .ToList();

        Assert.IsTrue(calls.Count >= 12, "the TryCall scan lost the C# module calls");
        foreach (var module in calls)
        {
            CollectionAssert.Contains(registered.ToList(), module,
                $"C# calls '{module}.*' but no script registers that module");
        }
    }

    [TestMethod]
    public void GameModulesRequiredByScriptsAreAllVerified()
    {
        var fixture = LoadFixture();
        var allowed = fixture.GameModules
            .Concat(fixture.Injected)
            .ToHashSet(StringComparer.Ordinal);

        var used = new List<string>();
        foreach (var file in JsFiles())
        {
            foreach (Match match in RequireCall.Matches(Read(file)))
            {
                used.Add(match.Groups[1].Value);
                CollectionAssert.Contains(allowed.ToList(), match.Groups[1].Value,
                    $"{Path.GetFileName(file)} requires an unverified game module");
            }
        }

        Assert.IsTrue(used.Count > 0, "no game module require was found");
        Assert.IsTrue(allowed.Contains("csharp"), "the injected csharp module must stay allowed");
    }

    [TestMethod]
    public void OnlyOneGuardedRequireCallExistsPerScript()
    {
        foreach (var file in JsFiles())
        {
            var name = Path.GetFileName(file);
            var text = Read(file);
            var count = DirectRequire.Matches(text).Count;

            if (name == "foundation.js")
            {
                Assert.AreEqual(0, count, $"{name} must not require game modules");
                continue;
            }

            Assert.AreEqual(1, count,
                $"{name} must call require() once, inside its guarded tryRequire helper");
            StringAssert.Contains(text, "function tryRequire(name)");
        }
    }

    [TestMethod]
    public void DangerousGameDataReadsAreClassifiedWithTheirFallback()
    {
        var fixture = LoadFixture();

        foreach (var pattern in fixture.DataSourcePatterns)
        {
            var regex = new Regex(pattern.Pattern);
            var matched = new List<string>();

            foreach (var file in JsFiles())
            {
                var name = Path.GetFileName(file);
                var text = Read(file);
                if (!regex.IsMatch(text))
                {
                    continue;
                }

                matched.Add(name);
                CollectionAssert.Contains(pattern.AllowedFiles, name,
                    $"{name} reads '{pattern.Pattern}' but is not classified: {pattern.Reason}");

                foreach (var sibling in pattern.RequiredSiblings)
                {
                    StringAssert.Contains(text, sibling,
                        $"{name} reads '{pattern.Pattern}' without the required fallback '{sibling}': {pattern.SiblingReason}");
                }
            }

            foreach (var allowed in pattern.AllowedFiles)
            {
                Assert.IsTrue(matched.Contains(allowed),
                    $"the registry still allows '{pattern.Pattern}' in {allowed}, but it no longer occurs");
            }
        }
    }

    [TestMethod]
    public void CSharpParsedFieldsExistInTheirJavaScriptModule()
    {
        var mapping = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["ApAdoptionBridge"] = "bbee_adoption.js",
            ["ApBootstrapBridge"] = "bbee_bootstrap.js",
            ["ApBossesBridge"] = "bbee_bosses.js",
            ["ApCharacterBridge"] = "bbee_characters.js",
            ["ApClearBridge"] = "bbee_clear.js",
            ["ApColoursBridge"] = "bbee_colours.js",
            ["ApDeathLinkBridge"] = "bbee_deathlink.js",
            ["ApDifficultyBridge"] = "bbee_difficulty.js",
            ["ApFillerBridge"] = "bbee_filler.js",
            ["ApMindBridge"] = "bbee_mind.js",
            ["ApPotentialBridge"] = "bbee_potential.js",
            ["ApRebornBridge"] = "bbee_reborn.js",
            ["ApTacticRarityBridge"] = "bbee_tactic_rarity.js",
            ["ApJsBridge"] = "bbee_runtime.js",
            ["ApTacticsBridge"] = "bbee_tactics.js",
            ["ApTrapsBridge"] = "bbee_traps.js",
            ["ApUiBridge"] = "bbee_runtime.js",
            ["ApZonesBridge"] = "bbee_zones.js"
        };

        // Fields read from the shared host envelope (ApJsBridge failure path), not the
        // module snapshot.
        var envelopeFields = new HashSet<string>(StringComparer.Ordinal) { "reason" };

        foreach (var (bridge, jsFile) in mapping)
        {
            var path = Directory
                .EnumerateFiles(RepoRoot, bridge + ".cs", SearchOption.AllDirectories)
                .FirstOrDefault();
            Assert.IsNotNull(path, $"missing {bridge}.cs");

            var fields = BridgeField.Matches(Read(path))
                .Select(match => match.Groups[1].Value)
                .Where(field => !envelopeFields.Contains(field))
                .Distinct(StringComparer.Ordinal);

            var js = Js(jsFile);
            foreach (var field in fields)
            {
                var key = new Regex(@"\b" + Regex.Escape(field) + @"\s*:");
                Assert.IsTrue(key.IsMatch(js) || js.Contains("\"" + field + "\"", StringComparison.Ordinal),
                    $"{bridge} reads '{field}' but {jsFile} never publishes it");
            }
        }
    }

    [TestMethod]
    public void LiteralRuntimePushTypesAreKnownEventTypes()
    {
        var enumText = SourceFile("Runtime/ApEventBus.cs");
        var enumBlock = new Regex(@"enum ApEventType\s*\{(?<body>[^}]*)\}").Match(enumText);
        Assert.IsTrue(enumBlock.Success, "ApEventType enum not found");

        var known = enumBlock.Groups["body"].Value
            .Split(new[] { ',', '\r', '\n', ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries)
            .ToHashSet(StringComparer.Ordinal);

        foreach (var file in JsFiles())
        {
            foreach (Match match in LiteralPushType.Matches(Read(file)))
            {
                CollectionAssert.Contains(known.ToList(), match.Groups[1].Value,
                    $"{Path.GetFileName(file)} pushes an event type the C# bus cannot map");
            }
        }
    }

    [TestMethod]
    public void NoGameOverrideJavaScriptIsEmbeddedInCSharp()
    {
        var offenders = new List<string>();
        foreach (var path in Directory.EnumerateFiles(RepoRoot, "*.cs", SearchOption.AllDirectories))
        {
            if (IsGenerated(path) || path.Contains(Path.DirectorySeparatorChar + "tests" + Path.DirectorySeparatorChar,
                    StringComparison.Ordinal))
            {
                continue;
            }

            var text = Read(path);
            if (text.Contains("ap.register(", StringComparison.Ordinal)
                || text.Contains("function tryRequire(", StringComparison.Ordinal))
            {
                offenders.Add(Path.GetRelativePath(RepoRoot, path));
            }
        }

        Assert.AreEqual(0, offenders.Count,
            "game-override JavaScript must live in js/, not in C#: " + string.Join(", ", offenders));
    }

    private static bool IsGenerated(string path)
        => path.Contains(Path.DirectorySeparatorChar + "bin" + Path.DirectorySeparatorChar, StringComparison.Ordinal)
           || path.Contains(Path.DirectorySeparatorChar + "obj" + Path.DirectorySeparatorChar, StringComparison.Ordinal);

    private static JsFixture LoadFixture()
    {
        var path = Path.Combine(FixturesDir, "js-game-modules.json");
        var fixture = JsonSerializer.Deserialize<JsFixture>(File.ReadAllText(path));
        Assert.IsNotNull(fixture, "js-game-modules.json did not deserialize");
        return fixture;
    }

    private sealed class JsFixture
    {
        [JsonPropertyName("injected")]
        public List<string> Injected { get; set; } = new();

        [JsonPropertyName("gameModules")]
        public List<string> GameModules { get; set; } = new();

        [JsonPropertyName("dataSourcePatterns")]
        public List<SourcePattern> DataSourcePatterns { get; set; } = new();
    }

    private sealed class SourcePattern
    {
        [JsonPropertyName("id")]
        public string Id { get; set; } = string.Empty;

        [JsonPropertyName("regex")]
        public string Pattern { get; set; } = string.Empty;

        [JsonPropertyName("reason")]
        public string Reason { get; set; } = string.Empty;

        [JsonPropertyName("allowedFiles")]
        public List<string> AllowedFiles { get; set; } = new();

        [JsonPropertyName("requiredSiblings")]
        public List<string> RequiredSiblings { get; set; } = new();

        [JsonPropertyName("siblingReason")]
        public string SiblingReason { get; set; } = string.Empty;
    }
}
