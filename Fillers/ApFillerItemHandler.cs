using BbEeArchipelagoMod.Items;

namespace BbEeArchipelagoMod.Fillers;

/// <summary>
/// #80 item handler for the four buffered filler kinds. The #74 ledger queues the receipt
/// by stream index and the filler module applies it at a safe game boundary; the handler
/// only validates the kind so a malformed key can never be half-buffered.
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
