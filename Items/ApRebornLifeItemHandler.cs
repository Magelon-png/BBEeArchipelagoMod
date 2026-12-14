namespace BbEeArchipelagoMod.Items;

/// <summary>
/// #162 item handler for the three-copy Escape death family. The #74 ledger owns the
/// permanent received copy count (0..3); the reborn watcher pushes it into
/// <c>js/bbee_reborn.js</c>, which grants it at every individual Mind Training session
/// start. The handler only validates the count so a fourth copy cannot be half-applied.
/// No game mutation happens on receipt.
/// </summary>
public sealed class ApRebornLifeItemHandler : IItemHandler
{
    public string Name => "reborn:life";
    public ApItemFamily Family => ApItemFamily.RebornLife;

    public ApItemHandlerResult Apply(ApItemContext context)
    {
        var copies = context.Ledger.RebornLives;
        if (copies < 0 || copies > ApItemLedger.RebornLifeCap)
        {
            return ApItemHandlerResult.Reject(
                $"reborn life needs 0..{ApItemLedger.RebornLifeCap} copies (have {copies})");
        }

        return ApItemHandlerResult.Ok();
    }
}
