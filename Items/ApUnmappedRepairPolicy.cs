using System;
using System.Collections.Generic;
using BbEeArchipelagoMod.Client;

namespace BbEeArchipelagoMod.Items;

/// <summary>One recorded unmapped receipt that can now be resolved.</summary>
public readonly record struct ApUnmappedRepairItem(
    int StreamIndex,
    ApItemRecord Item,
    ApItemKey Key,
    bool ApplyToGame);

/// <summary>
/// Pure repair plan for <see cref="ApItemLedger.UnmappedItems"/> (#74/#90). The queue is
/// append-only while an id is unknown; once a later mod version learns the id, this plan
/// decides what to do with the recorded position:
///
/// <list type="bullet">
/// <item>the ledger was adopted past the receipt → apply the desired state (and the game
/// handler for non-effect families), because adoption skipped it;</item>
/// <item>the normal cursor already passed it → prune only, the stream walk already
/// applied it;</item>
/// <item>a trap or AP/Fragmented Mind receipt → prune without replaying a historical
/// one-shot effect; a permanent EP/Repair Kit receipt is desired state and may be applied;</item>
/// <item>anything still unknown, out of range or not matching the replay → keep.</item>
/// </list>
/// </summary>
public sealed record ApUnmappedRepairPlan(
    IReadOnlyList<ApUnmappedRepairItem> Apply,
    IReadOnlyList<ApUnmappedRepairItem> Prune,
    IReadOnlyList<ApLedgerUnmappedItem> Keep)
{
    public bool Changed => Apply.Count > 0 || Prune.Count > 0;

    public string Describe()
        => $"apply={Apply.Count} prune={Prune.Count} keep={Keep.Count}";
}

public static class ApUnmappedRepairPolicy
{
    public static ApUnmappedRepairPlan Plan(
        ApItemLedger ledger,
        ApItemStream stream,
        ApSlotData slotData)
    {
        if (ledger == null)
            throw new ArgumentNullException(nameof(ledger));
        if (stream == null)
            throw new ArgumentNullException(nameof(stream));
        if (slotData == null)
            throw new ArgumentNullException(nameof(slotData));

        var apply = new List<ApUnmappedRepairItem>();
        var prune = new List<ApUnmappedRepairItem>();
        var keep = new List<ApLedgerUnmappedItem>();

        if (ledger.UnmappedItems == null)
            return new ApUnmappedRepairPlan(apply, prune, keep);

        foreach (var entry in ledger.UnmappedItems)
        {
            if (entry == null || entry.ItemId <= 0)
                continue;

            var index = entry.FirstStreamIndex;
            if (index < 0 || index >= stream.Count)
            {
                keep.Add(entry);
                continue;
            }

            var item = stream.Items[index];
            if (item.ItemId != entry.ItemId)
            {
                // The server stream was regenerated; the recorded position no longer
                // proves which item it was. Keep the diagnostic entry, never guess.
                keep.Add(entry);
                continue;
            }

            if (index >= ledger.LastAppliedIndex)
            {
                // The normal cursor will reach it; the engine applies it when it does.
                keep.Add(entry);
                continue;
            }

            if (!slotData.TryGetItemKey(item.ItemId, out var keyText)
                || !ApItemKey.TryParse(keyText, out var key))
            {
                keep.Add(entry);
                continue;
            }

            var isEffect = key.Family == ApItemFamily.Trap
                || (key.Family == ApItemFamily.Filler
                    && !ApItemKey.IsPermanentFillerKind(key.FillerKind));
            var repair = new ApUnmappedRepairItem(
                index,
                item,
                key,
                ApplyToGame: ledger.Adopted && !isEffect);

            if (ledger.Adopted && !isEffect)
                apply.Add(repair);
            else
                prune.Add(repair);
        }

        return new ApUnmappedRepairPlan(apply, prune, keep);
    }
}
