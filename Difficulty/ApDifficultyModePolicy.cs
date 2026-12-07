using System.Collections.Generic;

namespace BbEeArchipelagoMod.Difficulty;

/// <summary>Why the difficulty plan selected a mode.</summary>
public enum ApDifficultyModeSource
{
    /// <summary>A brand-new save: Extreme is the AP default.</summary>
    NewSave,

    /// <summary>The player's persisted mode is valid and unlocked; keep it.</summary>
    Saved,

    /// <summary>No valid unlocked saved mode exists; Extreme is the fallback.</summary>
    Fallback
}

/// <summary>The mode the difficulty ensure pass should apply, and where it came from.</summary>
public readonly record struct ApDifficultyModeDecision(int Mode, ApDifficultyModeSource Source)
{
    /// <summary>Wire/diagnostics text for <see cref="Source"/>.</summary>
    public string SourceText => Source switch
    {
        ApDifficultyModeSource.NewSave => "new-save",
        ApDifficultyModeSource.Saved => "saved",
        _ => "fallback"
    };
}

/// <summary>
/// Pure decision table for the <c>progressive_entropy</c> login mode (#158). Before
/// 3.2.3 every login seeded Extreme, which overwrote a deliberate Advanced/Normal
/// choice even though the per-mode Entropy composition survived in the save. The
/// contract is now:
///
/// * a brand-new save always starts on Extreme;
/// * an existing save keeps the player's persisted mode when it is unlocked;
/// * an unknown load state (a late JS install) keeps a valid saved mode rather than
///   guessing "new" — the ledger treats that case as adoption, not a new save;
/// * a locked mode (the optional mode ladder) or an invalid/Easy/None value falls
///   back to Extreme, which the ladder always leaves available.
///
/// The JS module (<c>js/bbee_difficulty.js</c>) applies the decision but does not
/// choose it, so this table is the single source of truth and is unit-tested.
/// </summary>
public static class ApDifficultyModePolicy
{
    /// <summary>
    /// Decides the mode for this save/session. Returns <see langword="null"/> when the
    /// tables are not ready yet (no unlocked set or no Extreme id), so the caller can
    /// retry on the next ensure pass instead of guessing.
    /// </summary>
    public static ApDifficultyModeDecision? Decide(
        bool? isNewSave,
        int playerMode,
        int dbMode,
        IReadOnlyCollection<int>? unlockedModes,
        int extremeMode)
    {
        if (unlockedModes == null
            || unlockedModes.Count == 0
            || !IsUnlocked(unlockedModes, extremeMode))
        {
            return null;
        }

        // A new slot has no deliberate selection to preserve. This is the only case
        // where the AP default overrides whatever the game initialized.
        if (isNewSave == true)
            return new ApDifficultyModeDecision(extremeMode, ApDifficultyModeSource.NewSave);

        // Neither mirror is readable yet (the player/DB modules have not loaded). Do not
        // guess "no valid mode" and overwrite an existing save with Extreme; retry on a
        // later ensure pass.
        if (playerMode < 0 && dbMode < 0)
            return null;

        // `baseInfo.currentMode` is the persisted choice. The DB mirror is the fallback
        // for a login where the player object is not readable yet; both are validated
        // against the unlocked set so a ladder-locked mode is never restored.
        if (IsUnlocked(unlockedModes, playerMode))
            return new ApDifficultyModeDecision(playerMode, ApDifficultyModeSource.Saved);

        if (IsUnlocked(unlockedModes, dbMode))
            return new ApDifficultyModeDecision(dbMode, ApDifficultyModeSource.Saved);

        return new ApDifficultyModeDecision(extremeMode, ApDifficultyModeSource.Fallback);
    }

    private static bool IsUnlocked(IReadOnlyCollection<int> unlockedModes, int mode)
    {
        if (mode <= 0)
            return false;

        foreach (var unlocked in unlockedModes)
        {
            if (unlocked == mode)
                return true;
        }

        return false;
    }
}
