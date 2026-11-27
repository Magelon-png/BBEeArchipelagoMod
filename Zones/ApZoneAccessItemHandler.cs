using BbEeArchipelagoMod.Items;

namespace BbEeArchipelagoMod.Zones;

/// <summary>
/// #78 item handler for a shared zone-access item. The #74 ledger owns the unlocked-zone
/// set; the JS gate filters runs from it. The handler only validates the zone so a
/// malformed key cannot be half-applied. No game mutation and no save write happen on
/// receipt: the item has no effect until the next phase transition is evaluated.
/// </summary>
public sealed class ApZoneAccessItemHandler : IItemHandler
{
    public string Name => "zone:access";
    public ApItemFamily Family => ApItemFamily.ZoneAccess;

    public ApItemHandlerResult Apply(ApItemContext context)
    {
        if (context.Zone is < 2 or > 6)
        {
            return ApItemHandlerResult.Reject(
                $"zone access needs zone 2..6 (got {context.Zone})");
        }

        return ApItemHandlerResult.Ok();
    }
}
