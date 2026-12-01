using BbEeArchipelagoMod.Items;

namespace BbEeArchipelagoMod.Items;

/// <summary>
/// #108 item handler for the 10-copy Heat Regulator family. The #74 ledger owns the
/// count (0..10); the difficulty bridge reads it and lowers the shared
/// Advanced/Extreme Entropy floor. The handler only validates the count so an
/// eleventh copy cannot be half-applied. No game mutation happens on receipt: the
/// new floor applies at the next login/ensure and the next run keeps its baked
/// Entropy.
/// </summary>
public sealed class ApHeatRegulatorItemHandler : IItemHandler
{
    public string Name => "difficulty:heat-regulator";
    public ApItemFamily Family => ApItemFamily.HeatRegulator;

    public ApItemHandlerResult Apply(ApItemContext context)
    {
        var copies = context.Ledger.HeatRegulators;
        if (copies < 0 || copies > ApItemLedger.HeatRegulatorCap)
        {
            return ApItemHandlerResult.Reject(
                $"heat regulator needs 0..{ApItemLedger.HeatRegulatorCap} copies " +
                $"(have {copies})");
        }

        return ApItemHandlerResult.Ok();
    }
}
