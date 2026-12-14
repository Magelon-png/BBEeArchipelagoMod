using BbEeArchipelagoMod.Items;

namespace BbEeArchipelagoMod.Fillers;

/// <summary>
/// #80/#165 item handler for the four filler kinds. The #74 ledger increments the
/// permanent EP/Repair counts or queues an AP/Fragmented Mind receipt; the handler only
/// validates the kind so a malformed key can never be half-applied.
/// </summary>
public sealed class ApFillerItemHandler : IItemHandler
{
    public string Name => "filler:kind";
    public ApItemFamily Family => ApItemFamily.Filler;

    public ApItemHandlerResult Apply(ApItemContext context)
    {
        if (!ApItemKey.IsKnownFillerKind(context.FillerKind))
        {
            return ApItemHandlerResult.Reject(
                $"filler kind '{context.FillerKind}' is not ep/heal/ap/frag");
        }

        return ApItemHandlerResult.Ok();
    }
}
