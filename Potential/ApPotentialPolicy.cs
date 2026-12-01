using System;
using System.Collections.Generic;
using System.Linq;

namespace BbEeArchipelagoMod.Potential;

/// <summary>
/// Pure plan signature for <see cref="ApPotentialWatcher"/> (#76, #138). The empty enabled
/// set must produce a non-empty signature: the watcher starts with an empty signature,
/// and an empty set is a real plan ("armed with no lines") that has to be pushed once.
/// The mode is part of the signature so switching a seed between offers and grants
/// re-arms the JS module.
/// </summary>
public static class ApPotentialPolicy
{
    public static string PlanSignature(
        bool enabled,
        IEnumerable<ApPotentialLine> lines,
        string mode = ApPotentialMode.AddToPool)
    {
        if (!enabled)
            return "disabled";

        var ordered = (lines ?? Array.Empty<ApPotentialLine>())
            .Where(line => line.ActorId > 0 && line.OrderId > 0)
            .OrderBy(line => line.ActorId)
            .ThenBy(line => line.OrderId)
            .Select(line => line.ToString());

        return "mode:" + ApPotentialMode.Normalize(mode) + "|lines:" + string.Join(",", ordered);
    }

    /// <summary>
    /// The connected seed is authoritative even when it omits the field (a 1.3.x seed
    /// means <c>add_to_pool</c>); the ledger copy is only the offline fallback, so a
    /// stale <c>auto_grant</c> can never leak offers on an older seed (#138).
    /// </summary>
    public static string ResolveMode(bool hasSlotData, string? slotMode, string? ledgerMode)
        => ApPotentialMode.Normalize(hasSlotData ? slotMode : ledgerMode);
}
