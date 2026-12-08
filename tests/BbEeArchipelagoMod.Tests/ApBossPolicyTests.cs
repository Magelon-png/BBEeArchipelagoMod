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
        Assert.IsTrue(enabled.Contains(";combined=358101", StringComparison.Ordinal));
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

        // Only the ordered Advanced/Extreme modes credit; Normal, Easy and unknown never.
        Assert.IsFalse(ApBossPolicy.IsRepeatCreditMode(DungeonMode.None));
        Assert.IsFalse(ApBossPolicy.IsRepeatCreditMode(DungeonMode.Normal));
        Assert.IsTrue(ApBossPolicy.IsRepeatCreditMode(DungeonMode.Advanced));
        Assert.IsFalse(ApBossPolicy.IsRepeatCreditMode(DungeonMode.Easy));
        Assert.IsTrue(ApBossPolicy.IsRepeatCreditMode(DungeonMode.Extreme));
        Assert.IsFalse(ApBossPolicy.IsRepeatCreditMode(99));

        Assert.IsFalse(Credit(watcher, DungeonMode.Normal).Credit);
        Assert.IsFalse(Credit(watcher, DungeonMode.Easy).Credit);
        Assert.IsFalse(Credit(watcher, 99).Credit);
        Assert.AreEqual("repeat-advanced", Credit(watcher, DungeonMode.Advanced).Source);
        Assert.AreEqual("repeat-extreme", Credit(watcher, DungeonMode.Extreme).Source);
        Assert.AreEqual(string.Empty, ApBossPolicy.RepeatCreditSource(DungeonMode.Normal));
    }

    [TestMethod]
    public void SiblingCreditRequiresOwnCollectedAndSiblingMissing()
    {
        var watcher = ApBossPolicy.Resolve(
            100101, 1, ApBossCatalog.BossRoomType, 350601);

        // A first-time kill is not a repeat: only the own check is sent.
        Assert.IsFalse(ApBossPolicy.ResolveSiblingCredit(
            watcher, DungeonMode.Advanced, "BattleBreed",
            ownCollected: false, siblingInSeed: true, siblingCollectedOrPending: false).Credit);

        // The sibling already checked or pending is never sent twice.
        Assert.IsFalse(ApBossPolicy.ResolveSiblingCredit(
            watcher, DungeonMode.Advanced, "BattleBreed",
            ownCollected: true, siblingInSeed: true, siblingCollectedOrPending: true).Credit);

        // A seed without the sibling location is a no-op.
        Assert.IsFalse(ApBossPolicy.ResolveSiblingCredit(
            watcher, DungeonMode.Advanced, "BattleBreed",
            ownCollected: true, siblingInSeed: false, siblingCollectedOrPending: false).Credit);

        Assert.IsTrue(ApBossPolicy.ResolveSiblingCredit(
            watcher, DungeonMode.Advanced, "BattleBreed",
            ownCollected: true, siblingInSeed: true, siblingCollectedOrPending: false).Credit);
    }

    [TestMethod]
    public void SiblingCreditTargetsTheOtherBossForTheSameActor()
    {
        var credit = Credit(
            ApBossPolicy.Resolve(100101, 1, ApBossCatalog.BossRoomType, 350601),
            DungeonMode.Extreme);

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
            DungeonMode.Advanced);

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
                DungeonMode.Advanced);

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
            DungeonMode.Extreme).Credit);

        // A zone boss seen outside its zone is not a location at all.
        Assert.IsFalse(Credit(
            ApBossPolicy.Resolve(100101, 5, ApBossCatalog.BossRoomType, 350601),
            DungeonMode.Extreme).Credit);

        // Co-op and Team share the base run class; the dispatch key excludes them.
        var watcher = ApBossPolicy.Resolve(
            100101, 1, ApBossCatalog.BossRoomType, 350601);
        Assert.IsFalse(ApBossPolicy.IsIndividualBattle("BattleCoopBreed"));
        Assert.IsFalse(ApBossPolicy.IsIndividualBattle("BattleTeamBreed"));
        Assert.IsTrue(ApBossPolicy.IsIndividualBattle("BattleBreed"));
        Assert.IsTrue(ApBossPolicy.IsIndividualBattle(""));

        Assert.IsFalse(ApBossPolicy.ResolveSiblingCredit(
            watcher, DungeonMode.Extreme, "BattleCoopBreed",
            ownCollected: true, siblingInSeed: true, siblingCollectedOrPending: false).Credit);
        Assert.IsFalse(ApBossPolicy.ResolveSiblingCredit(
            watcher, DungeonMode.Extreme, "BattleTeamBreed",
            ownCollected: true, siblingInSeed: true, siblingCollectedOrPending: false).Credit);
    }

    [TestMethod]
    public void SiblingCreditIsIdempotentForTheSameInput()
    {
        var watcher = ApBossPolicy.Resolve(
            100301, 2, ApBossCatalog.BossRoomType, 353101);

        var first = Credit(watcher, DungeonMode.Extreme);
        var second = Credit(watcher, DungeonMode.Extreme);

        Assert.IsTrue(first.Credit);
        Assert.AreEqual(first, second);
        Assert.AreEqual("bbee_100301_zoneboss_353001", first.Key);
    }

    // ------------------------------------------------------------------ #154 combined boss

    [TestMethod]
    public void CombinedBossCatalogHasOnlyTheZoneThreeGearhulk()
    {
        Assert.AreEqual(1, ApBossCatalog.CombinedBossEntries.Count);
        Assert.IsTrue(ApBossCatalog.TryCombinedBossOf(358101, out var entry));
        Assert.AreEqual(ApBossCatalog.ZoneThreeCombinedBossId, entry.BossId);
        Assert.AreEqual(3, entry.Zone);
        CollectionAssert.AreEqual(new[] { 351601, 352101 }, entry.CreditBossIds.ToArray());

        // The Gearhulk is not a third zone boss and has no location of its own.
        Assert.IsFalse(ApBossCatalog.IsZoneBoss(358101));
        Assert.IsFalse(ApBossCatalog.IsCombinedBoss(351601));
        Assert.IsFalse(ApBossCatalog.IsKnownLocationKey("bbee_100101_zoneboss_358101"));
        Assert.AreEqual(3 + (17 * 8), ApBossCatalog.LocationKeys().Count());
    }

    [TestMethod]
    public void CombinedBossResolvesOnlyInTheZoneThreeBossRoom()
    {
        var gearhulk = ApBossPolicy.Resolve(
            100101,
            3,
            ApBossCatalog.BossRoomType,
            358101);

        Assert.AreEqual(ApBossFamily.CombinedZoneBoss, gearhulk.Family);
        Assert.AreEqual(3, gearhulk.Zone);
        Assert.AreEqual(358101, gearhulk.BossId);
        Assert.AreEqual(100101, gearhulk.ActorId);
        Assert.AreEqual(string.Empty, gearhulk.Key);
        CollectionAssert.AreEqual(
            new[] { 351601, 352101 },
            gearhulk.CreditBossIds.ToArray());

        // Wrong phase (the Gearhulk is the zone-3 replacement), room type, actor or id.
        foreach (var phase in new[] { 0, 1, 2, 4, 5, 6 })
        {
            Assert.AreEqual(
                ApBossFamily.None,
                ApBossPolicy.Resolve(
                    100101,
                    phase,
                    ApBossCatalog.BossRoomType,
                    358101).Family);
        }

        Assert.AreEqual(
            ApBossFamily.None,
            ApBossPolicy.Resolve(
                100101,
                3,
                ApBossCatalog.FinalBossRoomType,
                358101).Family);
        Assert.AreEqual(
            ApBossFamily.None,
            ApBossPolicy.Resolve(100101, 3, 9, 358101).Family);
        Assert.AreEqual(
            ApBossFamily.None,
            ApBossPolicy.Resolve(999999, 3, ApBossCatalog.BossRoomType, 358101).Family);

        // A normal zone-3 boss keeps its own family and key.
        var defilingEye = ApBossPolicy.Resolve(
            100101,
            3,
            ApBossCatalog.BossRoomType,
            351601);
        Assert.AreEqual(ApBossFamily.ZoneBoss, defilingEye.Family);
        Assert.AreEqual("bbee_100101_zoneboss_351601", defilingEye.Key);
    }

    [TestMethod]
    public void CombinedBossCreditsEveryMissingZoneThreeBoss()
    {
        var gearhulk = ApBossPolicy.Resolve(
            100301,
            3,
            ApBossCatalog.BossRoomType,
            358101);

        // Both missing: both keys are sent.
        var both = ApBossPolicy.ResolveCombinedCredit(
            gearhulk,
            "BattleBreed",
            _ => true);
        Assert.IsTrue(both.Credit);
        Assert.AreEqual(100301, both.ActorId);
        Assert.AreEqual(3, both.Zone);
        Assert.AreEqual(358101, both.BossId);
        Assert.AreEqual("gearhulk", both.Source);
        CollectionAssert.AreEqual(new[] { 351601, 352101 }, both.BossIds.ToArray());
        CollectionAssert.AreEqual(
            new[] { "bbee_100301_zoneboss_351601", "bbee_100301_zoneboss_352101" },
            both.Keys.ToArray());

        // One already collected: only the other is sent.
        var arakuneOnly = ApBossPolicy.ResolveCombinedCredit(
            gearhulk,
            "BattleBreed",
            bossId => bossId == 352101);
        Assert.IsTrue(arakuneOnly.Credit);
        CollectionAssert.AreEqual(new[] { 352101 }, arakuneOnly.BossIds.ToArray());
        CollectionAssert.AreEqual(
            new[] { "bbee_100301_zoneboss_352101" },
            arakuneOnly.Keys.ToArray());

        var defilingEyeOnly = ApBossPolicy.ResolveCombinedCredit(
            gearhulk,
            "BattleBreed",
            bossId => bossId == 351601);
        CollectionAssert.AreEqual(
            new[] { "bbee_100301_zoneboss_351601" },
            defilingEyeOnly.Keys.ToArray());

        // Both collected: nothing is sent.
        var none = ApBossPolicy.ResolveCombinedCredit(
            gearhulk,
            "BattleBreed",
            _ => false);
        Assert.IsFalse(none.Credit);
        Assert.AreEqual(0, none.Keys.Count);
    }

    [TestMethod]
    public void CombinedCreditIsIndividualOnlyAndNeverUsesTheSiblingRule()
    {
        var gearhulk = ApBossPolicy.Resolve(
            100101,
            3,
            ApBossCatalog.BossRoomType,
            358101);

        // Co-op and Team are excluded; an empty class is accepted for older payloads.
        Assert.IsFalse(ApBossPolicy.ResolveCombinedCredit(
            gearhulk, "BattleCoopBreed", _ => true).Credit);
        Assert.IsFalse(ApBossPolicy.ResolveCombinedCredit(
            gearhulk, "BattleTeamBreed", _ => true).Credit);
        Assert.IsTrue(ApBossPolicy.ResolveCombinedCredit(
            gearhulk, string.Empty, _ => true).Credit);

        // A non-combined resolution never uses the combined credit.
        Assert.IsFalse(ApBossPolicy.ResolveCombinedCredit(
            ApBossPolicy.Resolve(100101, 3, ApBossCatalog.BossRoomType, 351601),
            "BattleBreed",
            _ => true).Credit);

        // #146 must not also fire for a combined kill, even in Extreme.
        Assert.IsFalse(ApBossPolicy.ResolveSiblingCredit(
            gearhulk,
            DungeonMode.Extreme,
            "BattleBreed",
            ownCollected: true,
            siblingInSeed: true,
            siblingCollectedOrPending: false).Credit);
    }

    [TestMethod]
    public void CombinedCreditIsIdempotentForTheSameState()
    {
        var gearhulk = ApBossPolicy.Resolve(
            100101,
            3,
            ApBossCatalog.BossRoomType,
            358101);

        var first = ApBossPolicy.ResolveCombinedCredit(
            gearhulk, "BattleBreed", id => id == 351601);
        var second = ApBossPolicy.ResolveCombinedCredit(
            gearhulk, "BattleBreed", id => id == 351601);

        Assert.IsTrue(first.Credit);
        CollectionAssert.AreEqual(first.BossIds.ToArray(), second.BossIds.ToArray());
        CollectionAssert.AreEqual(first.Keys.ToArray(), second.Keys.ToArray());
    }

    private static ApBossSiblingCredit Credit(ApBossResolution resolution, int dungeonMode)
        => ApBossPolicy.ResolveSiblingCredit(
            resolution,
            dungeonMode,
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
