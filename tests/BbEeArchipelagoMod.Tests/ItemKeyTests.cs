using BbEeArchipelagoMod.Items;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace BbEeArchipelagoMod.Tests;

[TestClass]
public sealed class ItemKeyTests
{
    [DataTestMethod]
    [DataRow("bbee_item_character_100101", ApItemFamily.Character, 100101, 0, 0, 0)]
    [DataRow("bbee_item_potential_100101_5303", ApItemFamily.Potential, 100101, 5303, 0, 0)]
    [DataRow("bbee_item_mind_upgrade", ApItemFamily.MindUpgrade, 0, 0, 0, 0)]
    [DataRow("bbee_item_mind_crystal_2", ApItemFamily.MindCrystal, 0, 0, 2, 0)]
    [DataRow("bbee_item_progressive_zone_access", ApItemFamily.ProgressiveZoneAccess, 0, 0, 0, 0)]
    [DataRow("bbee_item_heat_regulator", ApItemFamily.HeatRegulator, 0, 0, 0, 0)]
    [DataRow("bbee_item_advanced_mode", ApItemFamily.AdvancedMode, 0, 0, 0, 0)]
    [DataRow("bbee_item_normal_mode", ApItemFamily.NormalMode, 0, 0, 0, 0)]
    [DataRow("bbee_item_zone_access_2", ApItemFamily.ZoneAccess, 0, 0, 0, 2)]
    public void CanonicalKeysAreParsed(
        string key,
        ApItemFamily family,
        int actor,
        int order,
        int crystal,
        int zone)
    {
        Assert.IsTrue(ApItemKey.TryParse(key, out var parsed));
        Assert.AreEqual(family, parsed.Family);
        Assert.AreEqual(actor, parsed.ActorId);
        Assert.AreEqual(order, parsed.OrderId);
        Assert.AreEqual(crystal, parsed.CrystalId);
        Assert.AreEqual(zone, parsed.Zone);
    }

    [TestMethod]
    public void TrapAndFillerSuffixesAreValidated()
    {
        Assert.IsTrue(ApItemKey.TryParse("bbee_item_trap_short", out var shortTrap));
        Assert.AreEqual(ApItemFamily.Trap, shortTrap.Family);
        Assert.AreEqual("short", shortTrap.TrapTier);

        Assert.IsTrue(ApItemKey.TryParse("bbee_item_trap_burst", out var burstTrap));
        Assert.AreEqual(ApItemFamily.Trap, burstTrap.Family);
        Assert.AreEqual("burst", burstTrap.TrapTier);

        // The retired zone trap stays parseable so a pre-5.x ledger row resolves (#159).
        Assert.IsTrue(ApItemKey.TryParse("bbee_item_trap_zone", out var zoneTrap));
        Assert.AreEqual("zone", zoneTrap.TrapTier);

        Assert.IsTrue(ApItemKey.TryParse("bbee_item_trap_run", out var runTrap));
        Assert.AreEqual("run", runTrap.TrapTier);

        Assert.IsTrue(ApItemKey.TryParse("bbee_item_reborn_life", out var reborn));
        Assert.AreEqual(ApItemFamily.RebornLife, reborn.Family);

        Assert.IsTrue(ApItemKey.TryParse("bbee_item_tactic_rarity", out var rarity));
        Assert.AreEqual(ApItemFamily.TacticRarity, rarity.Family);

        Assert.IsTrue(ApItemKey.TryParse("bbee_item_filler_ep", out var ep));
        Assert.AreEqual(ApItemFamily.Filler, ep.Family);
        Assert.AreEqual("ep", ep.FillerKind);

        Assert.IsTrue(ApItemKey.TryParse("bbee_item_filler_heal", out var heal));
        Assert.AreEqual("heal", heal.FillerKind);

        Assert.IsTrue(ApItemKey.TryParse("bbee_item_filler_ap", out var ap));
        Assert.AreEqual(ApItemFamily.Filler, ap.Family);
        Assert.AreEqual("ap", ap.FillerKind);

        Assert.IsTrue(ApItemKey.TryParse("bbee_item_filler_frag", out var frag));
        Assert.AreEqual("frag", frag.FillerKind);

        Assert.IsFalse(ApItemKey.TryParse("bbee_item_trap_medium", out _));
        Assert.IsFalse(ApItemKey.TryParse("bbee_item_filler_coin", out _));
    }

    [DataTestMethod]
    [DataRow("")]
    [DataRow("bbee_item_character_")]
    [DataRow("bbee_item_character_0")]
    [DataRow("bbee_item_potential_100101")]
    [DataRow("bbee_item_zone_access_1")]
    [DataRow("bbee_item_zone_access_7")]
    [DataRow("bbee_item_bootstrap_character")]
    [DataRow("bbee_item_reborn_life_1")]
    [DataRow("bbee_item_tactic_rarity_x")]
    [DataRow("bbee_item_reborn")]
    [DataRow("bbee_item_tactic_rarity_extra")]
    public void InvalidKeysAreRejected(string key)
    {
        Assert.IsFalse(ApItemKey.TryParse(key, out var parsed));
        Assert.AreEqual(ApItemFamily.Unknown, parsed.Family);
    }
}
