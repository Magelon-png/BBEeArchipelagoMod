using System;

namespace BbEeArchipelagoMod.Items;

/// <summary>
/// #108 optional mode-ladder handler. The #74 ledger stores the one-shot unlock
/// flag (Advanced or Normal); the difficulty JS reads it and adds the mode to the
/// available list. No game mutation happens on receipt.
/// </summary>
/// <remarks>
/// The apply engine calls the handler <em>before</em>
/// <c>ApItemLedger.ApplyDesiredState</c>, so the flag is not set yet on a first
/// receipt and is already set on a replay. The ledger owns the one-shot
/// semantics, so the handler must accept both states; it must never reject a
/// receipt just because the flag is still false.
/// </remarks>
public sealed class ApModeUnlockItemHandler : IItemHandler
{
    public ApModeUnlockItemHandler(ApItemFamily family)
    {
        if (family is not (ApItemFamily.AdvancedMode
            or ApItemFamily.NormalMode
            or ApItemFamily.ExtremeMode))
            throw new ArgumentOutOfRangeException(nameof(family));
        Family = family;
    }

    public string Name => $"difficulty:mode:{Family}";
    public ApItemFamily Family { get; }

    public ApItemHandlerResult Apply(ApItemContext context)
    {
        // The ledger sets advancedMode/normalMode after this call returns. Both a
        // first receipt (flag false) and a replay/duplicate (flag true) are valid.
        return ApItemHandlerResult.Ok();
    }
}
