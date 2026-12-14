using BbEeArchipelagoMod.Items;

namespace BbEeArchipelagoMod.Traps;

/// <summary>
/// #79 item handler for one of the three trap tiers. The #74 ledger queues the receipt by
/// stream index; the trap is never applied from the socket callback. The handler only
/// validates the tier so a malformed key cannot be half-applied.
/// </summary>
public sealed class ApTrapItemHandler : IItemHandler
{
    public string Name => "trap:tier";
    public ApItemFamily Family => ApItemFamily.Trap;

    public ApItemHandlerResult Apply(ApItemContext context)
    {
        var tier = ApTrapCatalog.ParseTier(context.TrapTier);
        if (tier == ApTrapTier.None)
        {
            return ApItemHandlerResult.Reject(
                $"trap tier '{context.TrapTier}' is not short/burst/zone/run");
        }

        return ApItemHandlerResult.Ok();
    }
}
