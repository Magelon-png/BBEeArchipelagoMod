using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using BbEeArchipelagoMod.Items;

namespace BbEeArchipelagoMod.Zones;

/// <summary>
/// #78/#140 item handler for the shared Progressive Zone Access family. The #74
/// ledger owns the copy count (0..5) and derives the unlocked zones 2..count+1;
/// the JS gate filters runs from that set. The handler only validates the copy
/// count so a sixth copy cannot be half-applied. No game mutation and no save
/// write happen on receipt: the item has no effect until the next phase
/// transition is evaluated.
/// </summary>
public sealed class ApZoneAccessItemHandler : IItemHandler
{
    public string Name => "zone:progressive-access";
    public ApItemFamily Family => ApItemFamily.ProgressiveZoneAccess;

    public ApItemHandlerResult Apply(ApItemContext context)
    {
        var copies = context.Ledger.ProgressiveZoneAccess;
        if (copies < 0 || copies > ApItemLedger.ProgressiveZoneAccessCap)
        {
            return ApItemHandlerResult.Reject(
                $"progressive zone access needs 0..{ApItemLedger.ProgressiveZoneAccessCap} " +
                $"copies (have {copies})");
        }

        return ApItemHandlerResult.Ok();
    }
}
