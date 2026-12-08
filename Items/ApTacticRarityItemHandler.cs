namespace BbEeArchipelagoMod.Items;

/// <summary>
/// #163 item handler for the three-copy progressive Tactic Rarity family. The #74 ledger
/// owns the permanent received copy count (0..3); the tactic-rarity watcher pushes the
/// derived floor into <c>js/bbee_tactic_rarity.js</c>, which raises the tactic offers at
/// the next selection screen. The handler only validates the count.
/// </summary>
public sealed class ApTacticRarityItemHandler : IItemHandler
{
    public string Name => "tactics:rarity";
    public ApItemFamily Family => ApItemFamily.TacticRarity;

    public ApItemHandlerResult Apply(ApItemContext context)
    {
        var copies = context.Ledger.TacticRarity;
        if (copies < 0 || copies > ApItemLedger.TacticRarityCap)
        {
            return ApItemHandlerResult.Reject(
                $"tactic rarity needs 0..{ApItemLedger.TacticRarityCap} copies (have {copies})");
        }

        return ApItemHandlerResult.Ok();
    }
}
