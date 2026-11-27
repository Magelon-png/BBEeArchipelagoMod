using System;
using BbEeArchipelagoMod.Items;

namespace BbEeArchipelagoMod.Mind;

/// <summary>
/// #77 item handler for the Progressive Mind Upgrade counter. The ledger owns the
/// 0..10 count; the JS module applies the effective cap from that count.
/// </summary>
public sealed class ApMindUpgradeItemHandler : IItemHandler
{
    public string Name => "mind:upgrade";
    public ApItemFamily Family => ApItemFamily.MindUpgrade;

    public ApItemHandlerResult Apply(ApItemContext context)
        => ApItemHandlerResult.Ok(refresh: true);
}

/// <summary>
/// #77 item handler for a mind crystal item. The ledger owns the desired-state set;
/// the JS module gates equip/effects on it. A crystal outside the frozen 42-id V1 pool
/// is rejected instead of becoming a half-applied item.
/// </summary>
public sealed class ApMindCrystalItemHandler : IItemHandler
{
    public string Name => "mind:crystal";
    public ApItemFamily Family => ApItemFamily.MindCrystal;

    public ApItemHandlerResult Apply(ApItemContext context)
    {
        if (context.CrystalId <= 0)
            return ApItemHandlerResult.Reject("a mind crystal id must be positive");

        if (!ApMindCatalog.IsKnownCrystal(context.CrystalId))
        {
            return ApItemHandlerResult.Reject(
                $"mind crystal {context.CrystalId} is not in the V1 42-crystal pool");
        }

        return ApItemHandlerResult.Ok(refresh: true);
    }
}
