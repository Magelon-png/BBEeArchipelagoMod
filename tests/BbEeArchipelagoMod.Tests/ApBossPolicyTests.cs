using System;
using System.Linq;
using BbEeArchipelagoMod.Bosses;
using BbEeArchipelagoMod.Zones;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace BbEeArchipelagoMod.Tests;

[TestClass]
public sealed class ApBossPolicyTests
{
    [TestMethod]
    public void CatalogHasThreeSharedAndEightZoneBosses()
    {
        CollectionAssert.AreEquivalent(
            new[] { 503301, 503601, 503401 },
            ApBossCatalog.SharedBossIds.ToArray());

        Assert.AreEqual(8, ApBossCatalog.ZoneBossEntries.Count);
        Assert.AreEqual(8, ApBossCatalog.ZoneBossIds.Count);
        Assert.AreEqual(8, ApBossCatalog.ZoneBossIds.Distinct().Count());
        CollectionAssert.AreEquivalent(
            ApZoneCatalog.ActorIds.ToArray(),
            ApBossCatalog.ActorIds.ToArray());
    }

    [TestMethod]
    public void EveryLocationKeyIsStableAndUnique()
    {
        var keys = ApBossCatalog.LocationKeys().ToArray();

        Assert.AreEqual(3 + (17 * 8), keys.Length);
        Assert.AreEqual(keys.Length, keys.Distinct(StringComparer.Ordinal).Count());
        CollectionAssert.Contains(keys, "bbee_boss_503301");
        CollectionAssert.Contains(keys, "bbee_100101_zoneboss_350601");
        CollectionAssert.Contains(keys, "bbee_103801_zoneboss_356801");
    }

    [TestMethod]
    public void ZoneBossLayoutMatchesDiscovery()
    {
        Assert.AreEqual(1, ZoneOf(350601)); // Watcher
        Assert.AreEqual(1, ZoneOf(355202)); // Sweeper
        Assert.AreEqual(2, ZoneOf(353101)); // Sand Serpent
        Assert.AreEqual(2, ZoneOf(353001)); // Tree of Origin
        Assert.AreEqual(3, ZoneOf(351601)); // Defiling Eye
        Assert.AreEqual(3, ZoneOf(352101)); // Arakune
        Assert.AreEqual(4, ZoneOf(356801)); // Nan-Fire Bite
        Assert.AreEqual(4, ZoneOf(356201)); // Oread
    }

    [TestMethod]
    public void SharedBossResolvesForAnyActorAndBossRoomType()
    {
        var susanoo = ApBossPolicy.Resolve(
            100101,
            5,
            ApBossCatalog.FinalBossRoomType,
            503301);
        Assert.AreEqual(ApBossFamily.Shared, susanoo.Family);
        Assert.AreEqual("bbee_boss_503301", susanoo.Key);
        Assert.AreEqual(0, susanoo.Zone);

        var takeMikazuchi = ApBossPolicy.Resolve(
            103801,
            6,
            ApBossCatalog.BossRoomType,
            503601);
        Assert.AreEqual(ApBossFamily.Shared, takeMikazuchi.Family);
        Assert.AreEqual("bbee_boss_503601", takeMikazuchi.Key);

        var izanami = ApBossPolicy.Resolve(
            100201,
            6,
            ApBossCatalog.FinalBossRoomType,
            503401);
        Assert.AreEqual(ApBossFamily.Shared, izanami.Family);
        Assert.AreEqual("bbee_boss_503401", izanami.Key);
    }

    [TestMethod]
    public void ZoneBossResolvesOnlyInItsOwnZone()
    {
        var watcher = ApBossPolicy.Resolve(
            100101,
            1,
            ApBossCatalog.BossRoomType,
            350601);
        Assert.AreEqual(ApBossFamily.ZoneBoss, watcher.Family);
        Assert.AreEqual("bbee_100101_zoneboss_350601", watcher.Key);
        Assert.AreEqual(1, watcher.Zone);

        Assert.AreEqual(
            ApBossFamily.None,
            ApBossPolicy.Resolve(100101, 2, ApBossCatalog.BossRoomType, 350601).Family);
        Assert.AreEqual(
            ApBossFamily.None,
            ApBossPolicy.Resolve(100101, 5, ApBossCatalog.BossRoomType, 350601).Family);
        Assert.AreEqual(
            ApBossFamily.None,
            ApBossPolicy.Resolve(
                100101,
                1,
                ApBossCatalog.FinalBossRoomType,
                350601).Family);
        Assert.AreEqual(
            ApBossFamily.None,
            ApBossPolicy.Resolve(999999, 1, ApBossCatalog.BossRoomType, 350601).Family);
    }

    [TestMethod]
    public void ZoneBossKeysArePerCharacter()
    {
        var first = ApBossPolicy.Resolve(
            100101,
            4,
            ApBossCatalog.BossRoomType,
            356801);
        var second = ApBossPolicy.Resolve(
            100201,
            4,
            ApBossCatalog.BossRoomType,
            356801);

        Assert.AreEqual(ApBossFamily.ZoneBoss, first.Family);
        Assert.AreEqual(ApBossFamily.ZoneBoss, second.Family);
        Assert.AreEqual("bbee_100101_zoneboss_356801", first.Key);
        Assert.AreEqual("bbee_100201_zoneboss_356801", second.Key);
        Assert.AreNotEqual(first.Key, second.Key);
    }

    [TestMethod]
    public void OrdinaryPhaseBossesAreNeverShared()
    {
        // Sweeper, Nan-Fire Bite, Reki and Nine the Phantom are not shared bosses. The
        // zone-1/4 ones may only resolve as their own zone boss (when the phase matches).
        foreach (var bossId in new[] { 355202, 356801, 353201, 503701 })
        {
            var resolution = ApBossPolicy.Resolve(
                100101,
                4,
                ApBossCatalog.BossRoomType,
                bossId);

            Assert.AreNotEqual(ApBossFamily.Shared, resolution.Family);
        }

        Assert.AreEqual(
            ApBossFamily.ZoneBoss,
            ApBossPolicy.Resolve(100101, 1, ApBossCatalog.BossRoomType, 355202).Family);
        Assert.AreEqual(
            ApBossFamily.None,
            ApBossPolicy.Resolve(100101, 4, ApBossCatalog.BossRoomType, 355202).Family);
    }

    [TestMethod]
    public void UnknownOrInvalidFactsResolveToNone()
    {
        Assert.AreEqual(
            ApBossFamily.None,
            ApBossPolicy.Resolve(0, 1, ApBossCatalog.BossRoomType, 350601).Family);
        Assert.AreEqual(
            ApBossFamily.None,
            ApBossPolicy.Resolve(100101, 1, ApBossCatalog.BossRoomType, 0).Family);
        Assert.AreEqual(
            ApBossFamily.None,
            ApBossPolicy.Resolve(100101, 1, 0, 350601).Family);
        Assert.AreEqual(
            ApBossFamily.None,
            ApBossPolicy.Resolve(100101, 1, 9, 350601).Family);
        Assert.AreEqual(
            ApBossFamily.None,
            ApBossPolicy.Resolve(100101, 1, ApBossCatalog.BossRoomType, 999999).Family);
    }

    [TestMethod]
    public void KnownLocationKeyFormatIsValidated()
    {
        Assert.IsTrue(ApBossCatalog.IsKnownLocationKey("bbee_boss_503301"));
        Assert.IsTrue(ApBossCatalog.IsKnownLocationKey("bbee_100101_zoneboss_350601"));
        Assert.IsFalse(ApBossCatalog.IsKnownLocationKey("bbee_boss_350601"));
        Assert.IsFalse(ApBossCatalog.IsKnownLocationKey("bbee_100101_zoneboss_503301"));
        Assert.IsFalse(ApBossCatalog.IsKnownLocationKey("bbee_999999_zoneboss_350601"));
        Assert.IsFalse(ApBossCatalog.IsKnownLocationKey("bbee_100101_zone_1"));
        Assert.IsFalse(ApBossCatalog.IsKnownLocationKey(""));
        Assert.IsFalse(ApBossCatalog.IsKnownLocationKey(null));
    }

    [TestMethod]
    public void FamilyIsTheBestiaryGrouping()
    {
        Assert.AreEqual(5033, ApBossCatalog.FamilyOf(503301));
        Assert.AreEqual(5036, ApBossCatalog.FamilyOf(503601));
        Assert.AreEqual(5034, ApBossCatalog.FamilyOf(503401));
        Assert.AreEqual(3506, ApBossCatalog.FamilyOf(350601));
    }

    [TestMethod]
    public void EnabledPlanSignatureNeverCollapsesToEmpty()
    {
        var enabled = ApBossPolicy.PlanSignature(true);

        Assert.AreNotEqual(string.Empty, enabled);
        Assert.AreNotEqual("disabled", enabled);
        Assert.IsTrue(enabled.StartsWith("bosses:shared=", StringComparison.Ordinal));
        Assert.IsTrue(enabled.Contains("503301", StringComparison.Ordinal));
        Assert.IsTrue(enabled.Contains("503401", StringComparison.Ordinal));
        Assert.IsTrue(enabled.Contains("503601", StringComparison.Ordinal));
        Assert.IsTrue(enabled.Contains(";zone=", StringComparison.Ordinal));
        Assert.AreEqual("disabled", ApBossPolicy.PlanSignature(false));
    }

    // ------------------------------------------------------------------ #146 sibling

    [TestMethod]
    public void EachZoneBossHasTheOtherBossOfItsZoneAsSibling()
    {
        var expected = new (int Boss, int Sibling, int Zone)[]
        {
            (350601, 355202, 1), // Watcher / Sweeper
            (355202, 350601, 1),
            (353101, 353001, 2), // Sand Serpent / Tree of Origin
            (353001, 353101, 2),
            (351601, 352101, 3), // Defiling Eye / Arakune
            (352101, 351601, 3),
            (356801, 356201, 4), // Nan-Fire Bite / Oread
            (356201, 356801, 4)
        };

        foreach (var entry in expected)
        {
            Assert.IsTrue(ApBossCatalog.TrySiblingOf(entry.Boss, out var sibling));
            Assert.AreEqual(entry.Sibling, sibling);
            Assert.AreEqual(entry.Zone, ZoneOf(entry.Boss));
        }

        // Shared bosses and unknown ids have no sibling.
        Assert.IsFalse(ApBossCatalog.TrySiblingOf(503301, out _));
        Assert.IsFalse(ApBossCatalog.TrySiblingOf(353201, out _));
        Assert.IsFalse(ApBossCatalog.TrySiblingOf(0, out _));
    }

    [TestMethod]
    public void RepeatCreditOnlyInAdvancedOrExtreme()
    {
        var watcher = ApBossPolicy.Resolve(
            100101, 1, ApBossCatalog.BossRoomType, 350601);

        // EBreedDungeonMode: Normal = 1, Advanced/internal Master = 2, Extreme = 4.
        Assert.IsFalse(ApBossPolicy.IsRepeatCreditMode(0));
        Assert.IsFalse(ApBossPolicy.IsRepeatCreditMode(1));
        Assert.IsTrue(ApBossPolicy.IsRepeatCreditMode(2));
        Assert.IsFalse(ApBossPolicy.IsRepeatCreditMode(3));
        Assert.IsTrue(ApBossPolicy.IsRepeatCreditMode(4));

        Assert.IsFalse(Credit(watcher, 1).Credit);
        Assert.IsFalse(Credit(watcher, 3).Credit);
        Assert.AreEqual("repeat-advanced", Credit(watcher, 2).Source);
        Assert.AreEqual("repeat-extreme", Credit(watcher, 4).Source);
        Assert.AreEqual(string.Empty, ApBossPolicy.RepeatCreditSource(1));
    }

    [TestMethod]
    public void SiblingCreditRequiresOwnCollectedAndSiblingMissing()
    {
        var watcher = ApBossPolicy.Resolve(
            100101, 1, ApBossCatalog.BossRoomType, 350601);

        // A first-time kill is not a repeat: only the own check is sent.
        Assert.IsFalse(ApBossPolicy.ResolveSiblingCredit(
            watcher, 2, "BattleBreed",
            ownCollected: false, siblingInSeed: true, siblingCollectedOrPending: false).Credit);

        // The sibling already checked or pending is never sent twice.
        Assert.IsFalse(ApBossPolicy.ResolveSiblingCredit(
            watcher, 2, "BattleBreed",
            ownCollected: true, siblingInSeed: true, siblingCollectedOrPending: true).Credit);

        // A seed without the sibling location is a no-op.
        Assert.IsFalse(ApBossPolicy.ResolveSiblingCredit(
            watcher, 2, "BattleBreed",
            ownCollected: true, siblingInSeed: false, siblingCollectedOrPending: false).Credit);

        Assert.IsTrue(ApBossPolicy.ResolveSiblingCredit(
            watcher, 2, "BattleBreed",
            ownCollected: true, siblingInSeed: true, siblingCollectedOrPending: false).Credit);
    }

    [TestMethod]
    public void SiblingCreditTargetsTheOtherBossForTheSameActor()
    {
        var credit = Credit(
            ApBossPolicy.Resolve(100101, 1, ApBossCatalog.BossRoomType, 350601),
            4);

        Assert.IsTrue(credit.Credit);
        Assert.AreEqual("bbee_100101_zoneboss_355202", credit.Key);
        Assert.AreEqual(100101, credit.ActorId);
        Assert.AreEqual(1, credit.Zone);
        Assert.AreEqual(350601, credit.FromBossId);
        Assert.AreEqual(355202, credit.ToBossId);
        Assert.AreEqual("repeat-extreme", credit.Source);

        // Another actor gets its own sibling key.
        var other = Credit(
            ApBossPolicy.Resolve(100201, 4, ApBossCatalog.BossRoomType, 356201),
            2);

        Assert.AreEqual("bbee_100201_zoneboss_356801", other.Key);
        Assert.AreEqual(100201, other.ActorId);
        Assert.AreEqual(4, other.Zone);

        // Every zone 1-4 boss credits its sibling, never itself.
        foreach (var entry in ApBossCatalog.ZoneBossEntries)
        {
            var decision = Credit(
                ApBossPolicy.Resolve(
                    100101,
                    entry.Zone,
                    ApBossCatalog.BossRoomType,
                    entry.BossId),
                2);

            Assert.IsTrue(decision.Credit, $"boss {entry.BossId} should credit a sibling");
            Assert.AreEqual(entry.Zone, decision.Zone);
            Assert.AreEqual(entry.BossId, decision.FromBossId);
            Assert.AreNotEqual(entry.BossId, decision.ToBossId);
        }
    }

    [TestMethod]
    public void SiblingCreditIsZoneOneToFourIndividualRunsOnly()
    {
        // Shared zone-5/6 bosses have no sibling.
        Assert.IsFalse(Credit(
            ApBossPolicy.Resolve(100101, 5, ApBossCatalog.FinalBossRoomType, 503301),
            4).Credit);

        // A zone boss seen outside its zone is not a location at all.
        Assert.IsFalse(Credit(
            ApBossPolicy.Resolve(100101, 5, ApBossCatalog.BossRoomType, 350601),
            4).Credit);

        // Co-op and Team share the base run class; the dispatch key excludes them.
        var watcher = ApBossPolicy.Resolve(
            100101, 1, ApBossCatalog.BossRoomType, 350601);
        Assert.IsFalse(ApBossPolicy.IsIndividualBattle("BattleCoopBreed"));
        Assert.IsFalse(ApBossPolicy.IsIndividualBattle("BattleTeamBreed"));
        Assert.IsTrue(ApBossPolicy.IsIndividualBattle("BattleBreed"));
        Assert.IsTrue(ApBossPolicy.IsIndividualBattle(""));

        Assert.IsFalse(ApBossPolicy.ResolveSiblingCredit(
            watcher, 4, "BattleCoopBreed",
            ownCollected: true, siblingInSeed: true, siblingCollectedOrPending: false).Credit);
        Assert.IsFalse(ApBossPolicy.ResolveSiblingCredit(
            watcher, 4, "BattleTeamBreed",
            ownCollected: true, siblingInSeed: true, siblingCollectedOrPending: false).Credit);
    }

    [TestMethod]
    public void SiblingCreditIsIdempotentForTheSameInput()
    {
        var watcher = ApBossPolicy.Resolve(
            100301, 2, ApBossCatalog.BossRoomType, 353101);

        var first = Credit(watcher, 4);
        var second = Credit(watcher, 4);

        Assert.IsTrue(first.Credit);
        Assert.AreEqual(first, second);
        Assert.AreEqual("bbee_100301_zoneboss_353001", first.Key);
    }

    private static ApBossSiblingCredit Credit(ApBossResolution resolution, int modeId)
        => ApBossPolicy.ResolveSiblingCredit(
            resolution,
            modeId,
            "BattleBreed",
            ownCollected: true,
            siblingInSeed: true,
            siblingCollectedOrPending: false);

    private static int ZoneOf(int bossId)
    {
        Assert.IsTrue(ApBossCatalog.TryZoneOfBoss(bossId, out var zone));
        return zone;
    }
}
