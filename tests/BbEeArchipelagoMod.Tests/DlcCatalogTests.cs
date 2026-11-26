using System.Linq;
using BbEeArchipelagoMod.Dlc;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace BbEeArchipelagoMod.Tests;
[TestClass]
public sealed class DlcCatalogTests
{
    [TestMethod]
    public void ShippedCatalogParses()
    {
        var catalog = TestFixtures.Dlc;

        Assert.AreEqual(1, catalog.Version);
        Assert.AreEqual(4, catalog.Packs.Count);
        CollectionAssert.AreEquivalent(
            new[] { "Bullet", "Hazama", "Naoto", "Rachel" },
            catalog.Tags.ToArray());
        CollectionAssert.AreEquivalent(new[] { 100401, 101401, 102201, 103101 }, catalog.Actors.ToArray());
    }

    [TestMethod]
    public void PackAndActorLookupsAgree()
    {
        var catalog = TestFixtures.Dlc;

        Assert.IsTrue(catalog.TryGetByTag("Naoto", out var byTag));
        Assert.IsTrue(catalog.TryGetByActor(103101, out var byActor));
        Assert.AreSame(byTag, byActor);
        Assert.AreEqual("Naoto Kurogane", byTag.Character);
        Assert.AreEqual("BlazBlue Entropy Effect - Naoto Character Pack", byTag.PackName);
    }

    [TestMethod]
    public void SteamChinaUsesTheSteamId()
    {
        Assert.IsTrue(TestFixtures.Dlc.TryGetByTag("Naoto", out var pack));
        Assert.IsTrue(pack.TryGetStoreId(ApDlcPlatform.Steam, out var steam));
        Assert.IsTrue(pack.TryGetStoreId(ApDlcPlatform.SteamChina, out var steamChina));
        Assert.AreEqual(4212180UL, steam);
        Assert.AreEqual(steam, steamChina);
    }

    [TestMethod]
    public void WegameAndTaptapUseTheirOwnIds()
    {
        Assert.IsTrue(TestFixtures.Dlc.TryGetByTag("Rachel", out var pack));
        Assert.IsTrue(pack.TryGetStoreId(ApDlcPlatform.Wegame, out var wegame));
        Assert.IsTrue(pack.TryGetStoreId(ApDlcPlatform.TaptapPc, out var taptap));
        Assert.AreEqual(2002208UL, wegame);
        Assert.AreEqual(552UL, taptap);
    }

    [TestMethod]
    public void ConsolePlatformsHaveNoStoreId()
    {
        Assert.IsTrue(TestFixtures.Dlc.TryGetByTag("Bullet", out var pack));
        Assert.IsFalse(pack.TryGetStoreId(ApDlcPlatform.PlayStation, out _));
        Assert.IsFalse(pack.TryGetStoreId(ApDlcPlatform.NintendoSwitch, out _));
        Assert.IsFalse(pack.TryGetStoreId(ApDlcPlatform.Xbox, out _));
        Assert.IsFalse(pack.TryGetStoreId(ApDlcPlatform.Unknown, out _));
    }

    [TestMethod]
    public void DuplicateTagIsRejected()
    {
        const string json = """
            {
              "version": 1,
              "packs": [
                { "tag": "A", "actorId": 1, "character": "A", "pack": "P", "storeIds": { "steam": 1 } },
                { "tag": "A", "actorId": 2, "character": "B", "pack": "P", "storeIds": { "steam": 2 } }
              ]
            }
            """;

        Assert.IsFalse(ApDlcCatalog.TryParse(json, out _, out var error));
        StringAssert.Contains(error, "duplicate tag");
    }

    [TestMethod]
    public void UnsupportedVersionIsRejected()
    {
        const string json = """{ "version": 99, "packs": [] }""";
        Assert.IsFalse(ApDlcCatalog.TryParse(json, out _, out var error));
        StringAssert.Contains(error, "unsupported version");
    }

    [TestMethod]
    public void UnknownPlatformIsRejected()
    {
        const string json = """
            {
              "version": 1,
              "packs": [
                { "tag": "A", "actorId": 1, "character": "A", "pack": "P", "storeIds": { "stadia": 1 } }
              ]
            }
            """;

        Assert.IsFalse(ApDlcCatalog.TryParse(json, out _, out var error));
        StringAssert.Contains(error, "unknown platform");
    }

    [TestMethod]
    public void InvalidJsonIsRejected()
    {
        Assert.IsFalse(ApDlcCatalog.TryParse("{", out _, out var error));
        StringAssert.Contains(error, "not valid JSON");
    }
}
