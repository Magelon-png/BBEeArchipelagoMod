using BbEeArchipelagoMod.Items;

namespace BbEeArchipelagoMod.Potential;

/// <summary>
/// #76 item handler for a potential line. The #74 ledger owns the desired-state
/// <c>(actorId, orderId)</c> set; the JS module filters the Breed offer pool from it.
/// The handler only validates the line so a key outside the frozen V1 catalog cannot be
/// half-applied. No game mutation and no save write happen on receipt.
/// </summary>
public sealed class ApPotentialLineItemHandler : IItemHandler
{
    public string Name => "potential:line";
    public ApItemFamily Family => ApItemFamily.Potential;

    public ApItemHandlerResult Apply(ApItemContext context)
    {
        if (context.ActorId <= 0 || context.OrderId <= 0)
        {
            return ApItemHandlerResult.Reject(
                $"a potential line needs a positive actor/order pair (got {context.ActorId}:{context.OrderId})");
        }

        if (context.OrderId == 99)
        {
            return ApItemHandlerResult.Reject(
                $"potential line {context.ActorId}:99 is the vanilla damage filler and is not a V1 item");
        }

        if (!ApPotentialCatalog.IsKnownLine(context.ActorId, context.OrderId))
        {
            return ApItemHandlerResult.Reject(
                $"potential line {context.ActorId}:{context.OrderId} is not in the V1 171-line catalog");
        }

        return ApItemHandlerResult.Ok();
    }
}
