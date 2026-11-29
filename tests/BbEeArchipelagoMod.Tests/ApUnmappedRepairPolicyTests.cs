using System.Linq;
using BbEeArchipelagoMod.Client;
using BbEeArchipelagoMod.Items;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Newtonsoft.Json.Linq;

namespace BbEeArchipelagoMod.Tests;

[TestClass]
public sealed class ApUnmappedRepairPolicyTests
{
    private const long UnknownPotentialId = 6201999;
    private const long UnknownTrapId = 6204999;

    [TestMethod]
    public void AdoptedLedgerAppliesANowKnownReceipt()
    {
        var ledger = AdoptedLedgerWithUnknown(UnknownPotentialId, 0, cursor: 2);
        var slot = SlotWithKnownUnknown(UnknownPotentialId, "bbee_item_potential_100101_3");
        var stream = StreamOf(UnknownPotentialId, 6202001);

        var plan = ApUnmappedRepairPolicy.Plan(ledger, stream, slot);

        Assert.AreEqual(1, plan.Apply.Count);
        Assert.AreEqual(0, plan.Prune.Count);
        Assert.AreEqual(ApItemFamily.Potential, plan.Apply[0].Key.Family);
        Assert.AreEqual(0, plan.Apply[0].StreamIndex);
        Assert.IsTrue(plan.Apply[0].ApplyToGame);
    }

    [TestMethod]
    public void NormalLedgerPastCursorOnlyPrunes()
    {
        var ledger = ApItemLedger.Create("seed", 0, 1, "BBEETest", 100101);
        ledger.RecordUnmapped(UnknownPotentialId, null, 0);
        ledger.SetCursor(2, "fnv1a64:0000000000000000");
        var slot = SlotWithKnownUnknown(UnknownPotentialId, "bbee_item_potential_100101_3");
        var stream = StreamOf(UnknownPotentialId, 6202001);

        var plan = ApUnmappedRepairPolicy.Plan(ledger, stream, slot);

        Assert.AreEqual(0, plan.Apply.Count);
        Assert.AreEqual(1, plan.Prune.Count);
        Assert.IsFalse(plan.Prune[0].ApplyToGame);
    }

    [TestMethod]
    public void AdoptedEffectReceiptIsPrunedNotReplayed()
    {
        var ledger = AdoptedLedgerWithUnknown(UnknownTrapId, 0, cursor: 2);
        var slot = SlotWithKnownUnknown(UnknownTrapId, "bbee_item_trap_short");
        var stream = StreamOf(UnknownTrapId, 6202001);

        var plan = ApUnmappedRepairPolicy.Plan(ledger, stream, slot);

        Assert.AreEqual(0, plan.Apply.Count);
        Assert.AreEqual(1, plan.Prune.Count);
        Assert.AreEqual(ApItemFamily.Trap, plan.Prune[0].Key.Family);
    }

    [TestMethod]
    public void EntryAtOrAfterTheCursorIsKept()
    {
        var ledger = AdoptedLedgerWithUnknown(UnknownPotentialId, 0, cursor: 0);
        var slot = SlotWithKnownUnknown(UnknownPotentialId, "bbee_item_potential_100101_3");
        var stream = StreamOf(UnknownPotentialId);

        var plan = ApUnmappedRepairPolicy.Plan(ledger, stream, slot);

        Assert.AreEqual(0, plan.Apply.Count);
        Assert.AreEqual(0, plan.Prune.Count);
        Assert.AreEqual(1, plan.Keep.Count);
    }

    [TestMethod]
    public void MismatchedStreamPositionIsKept()
    {
        var ledger = AdoptedLedgerWithUnknown(UnknownPotentialId, 0, cursor: 2);
        var slot = SlotWithKnownUnknown(UnknownPotentialId, "bbee_item_potential_100101_3");
        var stream = StreamOf(6200001, 6202001);

        var plan = ApUnmappedRepairPolicy.Plan(ledger, stream, slot);

        Assert.AreEqual(0, plan.Apply.Count);
        Assert.AreEqual(0, plan.Prune.Count);
        Assert.AreEqual(1, plan.Keep.Count);
    }

    [TestMethod]
    public void StillUnknownReceiptIsKept()
    {
        var ledger = AdoptedLedgerWithUnknown(UnknownPotentialId, 0, cursor: 2);
        var slot = TestFixtures.ParseFixture();
        var stream = StreamOf(UnknownPotentialId, 6202001);

        var plan = ApUnmappedRepairPolicy.Plan(ledger, stream, slot);

        Assert.AreEqual(0, plan.Apply.Count);
        Assert.AreEqual(0, plan.Prune.Count);
        Assert.AreEqual(1, plan.Keep.Count);
    }

    private static ApItemLedger AdoptedLedgerWithUnknown(long itemId, int index, int cursor)
    {
        var ledger = ApItemLedger.Create("seed", 0, 1, "BBEETest", 100101);
        ledger.RecordUnmapped(itemId, null, index);
        ledger.SetCursor(cursor, "fnv1a64:0000000000000000");
        ledger.Adopted = true;
        return ledger;
    }

    private static ApSlotData SlotWithKnownUnknown(long itemId, string key)
    {
        var root = TestFixtures.Slot();
        var itemIds = (JObject)root["item_ids"]!;

        var removed = false;
        foreach (var property in itemIds.Properties()
                     .Where(property => string.Equals(property.Value.ToString(), key, System.StringComparison.Ordinal))
                     .ToList())
        {
            property.Remove();
            removed = true;
        }

        // The parser pins each family's catalog size; swap a same-family entry so the
        // counts stay valid while the unknown id becomes mappable.
        if (!removed)
        {
            var prefix = key.Contains("_potential_", System.StringComparison.Ordinal)
                ? "bbee_item_potential_"
                : key.Contains("_trap_", System.StringComparison.Ordinal)
                    ? "bbee_item_trap_"
                    : "bbee_item_";

            var donor = itemIds.Properties()
                            .FirstOrDefault(property => property.Value.ToString().StartsWith(prefix, System.StringComparison.Ordinal))
                        ?? itemIds.Properties().LastOrDefault();
            donor?.Remove();
        }

        itemIds[itemId.ToString()] = key;

        // Keep the display-name map in sync; the parser requires identical key sets.
        var names = new JObject();
        foreach (var property in itemIds.Properties())
            names[$"Test item {property.Name}"] = property.Value.ToString();
        root["item_keys"] = names;

        return TestFixtures.Parse(root, ApSlotDataContract.InstalledWorldVersion);
    }

    private static ApItemStream StreamOf(params long[] itemIds)
    {
        var records = new ApItemRecord[itemIds.Length];
        for (var index = 0; index < itemIds.Length; index++)
            records[index] = new ApItemRecord(itemIds[index], 1 + index, 1, 0);

        var stream = new ApItemStream();
        stream.Accept(0, records);
        return stream;
    }
}
