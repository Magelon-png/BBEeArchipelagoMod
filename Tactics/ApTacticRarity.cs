using System;

namespace BbEeArchipelagoMod.Tactics;

/// <summary>
/// The guaranteed tactic rarity floor (#163): every selectable card on the offer screen is
/// raised to <see cref="Floor"/>. This is the single C# source for the ledger property and
/// the F2 row; the JS mirror (<c>js/bbee_tactic_rarity.js</c>) repeats the same numbers and
/// is pinned to these constants by <c>JsParityTests</c>.
/// </summary>
public static class ApTacticRarity
{
    /// <summary>
    /// Progressive Tactic Rarity copies; the world item 6208002 ships 3 fixed
    /// <c>useful</c> copies.
    /// </summary>
    public const int MaxCopies = 3;

    /// <summary>The highest card quality: the game's gold badge tier.</summary>
    public const int MaxFloor = 4;

    /// <summary>The guaranteed floor: 1 (white) at 0 copies, 4 (gold) at the cap.</summary>
    public static int Floor(int copies)
        => Math.Min(MaxFloor, Math.Clamp(copies, 0, MaxCopies) + 1);
}
