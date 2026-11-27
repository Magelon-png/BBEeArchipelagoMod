using System;
using System.Collections.Generic;
using System.Linq;

namespace BbEeArchipelagoMod.Potential;

/// <summary>
/// Pure plan signature for <see cref="ApPotentialWatcher"/> (#76). The empty enabled
/// set must produce a non-empty signature: the watcher starts with an empty signature,
/// and an empty set is a real plan ("armed with no lines") that has to be pushed once.
/// </summary>
public static class ApPotentialPolicy
{
    public static string PlanSignature(bool enabled, IEnumerable<ApPotentialLine> lines)
    {
        if (!enabled)
            return "disabled";

        var ordered = (lines ?? Array.Empty<ApPotentialLine>())
            .Where(line => line.ActorId > 0 && line.OrderId > 0)
            .OrderBy(line => line.ActorId)
            .ThenBy(line => line.OrderId)
            .Select(line => line.ToString());

        return "lines:" + string.Join(",", ordered);
    }
}
