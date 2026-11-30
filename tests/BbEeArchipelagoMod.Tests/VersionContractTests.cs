using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using BbEeArchipelagoMod.Client;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Newtonsoft.Json.Linq;

namespace BbEeArchipelagoMod.Tests;

/// <summary>
/// Issue #128: the world is the single source of truth for the version numbers. The
/// client contract is generated from <c>worlds/bbee/version.py</c>; these tests fail
/// when the generated file, the manifest, the CHANGELOG or any shipped fixture drifts
/// from it.
/// </summary>
[TestClass]
public sealed class VersionContractTests
{
    [TestMethod]
    public void WorldSourcesAgreeWithTheCompiledContract()
    {
        var root = FindRepositoryRoot();
        var world = Path.Combine(root, "worlds", "bbee");

        var versionText = File.ReadAllText(Path.Combine(world, "version.py"));
        var worldVersion = Regex.Match(
            versionText,
            "^WORLD_VERSION\\s*=\\s*\"([^\"]+)\"",
            RegexOptions.Multiline).Groups[1].Value;
        var schemaVersion = Regex.Match(
            versionText,
            "^SCHEMA_VERSION\\s*=\\s*(\\d+)",
            RegexOptions.Multiline).Groups[1].Value;
        var catalogVersion = Regex.Match(
            versionText,
            "^CATALOG_VERSION\\s*=\\s*(\\d+)",
            RegexOptions.Multiline).Groups[1].Value;

        Assert.IsFalse(string.IsNullOrEmpty(worldVersion), "version.py has no WORLD_VERSION");
        Assert.AreEqual(schemaVersion, ApSlotDataContract.SchemaVersion.ToString());
        Assert.AreEqual(catalogVersion, ApSlotDataContract.CatalogVersion.ToString());
        Assert.AreEqual(worldVersion, ApSlotDataContract.WorldVersion);

        var generated = File.ReadAllText(
            Path.Combine(root, "ApClient", "Generated", "ApClientVersions.g.cs"));
        StringAssert.Contains(generated, $"public const int SchemaVersion = {schemaVersion};");
        StringAssert.Contains(generated, $"public const int CatalogVersion = {catalogVersion};");
        StringAssert.Contains(generated, $"public const string WorldVersion = \"{worldVersion}\";");

        var manifest = JObject.Parse(File.ReadAllText(Path.Combine(world, "archipelago.json")));
        Assert.AreEqual(worldVersion, manifest["world_version"]?.Value<string>());
        Assert.AreEqual(
            Regex.Match(
                versionText,
                "^MINIMUM_AP_VERSION\\s*=\\s*\"([^\"]+)\"",
                RegexOptions.Multiline).Groups[1].Value,
            manifest["minimum_ap_version"]?.Value<string>());

        var changelog = File.ReadAllText(Path.Combine(world, "CHANGELOG.md"));
        Assert.IsTrue(
            Regex.IsMatch(changelog, $"^##\\s+{Regex.Escape(worldVersion)}(?:\\s|$)", RegexOptions.Multiline),
            $"CHANGELOG.md has no '## {worldVersion}' entry");
    }

    [TestMethod]
    public void ShippedFixturesMatchTheCompiledContract()
    {
        var files = Directory.GetFiles(TestFixtures.Directory, "slot_data*.json");
        Assert.AreEqual(3, files.Length, "the three shipped slot_data fixtures are required");

        foreach (var file in files)
        {
            var root = JObject.Parse(File.ReadAllText(file));
            var name = Path.GetFileName(file);

            Assert.AreEqual(ApSlotDataContract.SchemaVersion, root["schema_version"]!.Value<int>(), name);
            Assert.AreEqual(ApSlotDataContract.CatalogVersion, root["catalog_version"]!.Value<int>(), name);
            Assert.AreEqual(ApSlotDataContract.WorldVersion, root["world_version"]!.Value<string>(), name);
            Assert.AreEqual(ApSlotDataContract.ItemCount, ((JObject)root["item_ids"]!).Count, name);
            Assert.AreEqual(ApSlotDataContract.LocationCount, ((JObject)root["location_ids"]!).Count, name);
        }
    }

    [TestMethod]
    public void WorldVersionParsingAndMajorCompatibility()
    {
        Assert.IsTrue(ApWorldVersion.TryParse("1.2.1", out var version));
        Assert.AreEqual(new ApWorldVersion(1, 2, 1), version);
        Assert.AreEqual("1.2.1", version.ToString());
        Assert.IsTrue(version.IsCompatibleWith(new ApWorldVersion(1, 0, 0)));
        Assert.IsTrue(version.IsCompatibleWith(new ApWorldVersion(1, 9, 9)));
        Assert.IsFalse(version.IsCompatibleWith(new ApWorldVersion(2, 2, 1)));
        Assert.IsTrue(version.CompareTo(new ApWorldVersion(1, 2, 0)) > 0);
        Assert.IsTrue(version.CompareTo(new ApWorldVersion(1, 3, 0)) < 0);

        foreach (var malformed in new[] { null, "", "1", "1.2", "1.2.1.0", "a.b.c", "-1.2.3", "1.2.x" })
        {
            Assert.IsFalse(
                ApWorldVersion.TryParse(malformed, out _),
                $"'{malformed}' should not parse as a world version");
        }
    }

    /// <summary>
    /// #91 owner decision: from the V1 release the plugin version mirrors the world
    /// version. The number stays informational for connect compatibility, but a release
    /// must not claim a plugin version that disagrees with the world it ships against.
    /// </summary>
    [TestMethod]
    public void PluginVersionMirrorsTheWorldVersion()
    {
        var root = FindRepositoryRoot();

        var versionText = File.ReadAllText(Path.Combine(root, "worlds", "bbee", "version.py"));
        var worldVersion = Regex.Match(
            versionText,
            "^WORLD_VERSION\\s*=\\s*\"([^\"]+)\"",
            RegexOptions.Multiline).Groups[1].Value;

        var project = File.ReadAllText(Path.Combine(root, "BbEeArchipelagoMod.csproj"));
        var pluginVersion = Regex.Match(
            project,
            "<Version>([^<]+)</Version>").Groups[1].Value;

        Assert.IsFalse(string.IsNullOrEmpty(worldVersion), "version.py has no WORLD_VERSION");
        Assert.IsFalse(string.IsNullOrEmpty(pluginVersion), "the csproj has no <Version>");
        Assert.AreEqual(
            worldVersion,
            pluginVersion,
            "the plugin version must mirror WORLD_VERSION (docs/reference/versioning.md)");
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
