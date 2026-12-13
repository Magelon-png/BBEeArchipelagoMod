using System;

namespace BbEeArchipelagoMod.Difficulty;

/// <summary>
/// Pure gate for the forced progressive Entropy path (#185). The floor is a property of
/// the seed and the received Progressive Entropy Reduction copies; on an existing save the
/// copy count is only authoritative once the item ledger is loaded. Arming the forced path
/// earlier makes the JS record guard use the null-ledger 0-regulator fallback and replace a
/// valid composition with the wrong preset (2026-12-09 report).
/// </summary>
public static class ApDifficultyForcedPolicy
{
    public static bool Allow(
        bool safeGate,
        string? difficultyModel,
        bool isNewSave,
        bool ledgerLoaded)
    {
        if (!safeGate)
            return false;

        // Only a progressive seed owns the Entropy floor. A normal/unknown model keeps
        // the previous behaviour; the JS forced path is inert without the progressive
        // model.
        if (!string.Equals(
                difficultyModel,
                "progressive_entropy",
                StringComparison.Ordinal))
        {
            return true;
        }

        // An existing save may already hold a composition at or above the floor. Wait
        // for the ledger so the floor uses the real regulator count. A new save has no
        // composition to preserve and keeps the current first-run preset.
        return isNewSave || ledgerLoaded;
    }
}
