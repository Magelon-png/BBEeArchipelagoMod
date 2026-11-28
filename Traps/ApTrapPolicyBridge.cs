using System;
using BbEeArchipelagoMod.Items;
using BbEeArchipelagoMod.Runtime;

namespace BbEeArchipelagoMod.Traps;

/// <summary>
/// Synchronous entry points called by <c>js/bbee_traps.js</c> through
/// <c>ApJsBridgeResult.TrapPolicy</c> and <c>TrapCommit</c>. Keeping the decision in C#
/// lets the pure policy be unit tested and the ledger commit happen in the same JS turn
/// as the model mutation; <see cref="ApItemApplier"/> saves it on the next tick through
/// the normal <c>items.commit</c> boundary.
/// </summary>
public static class ApTrapPolicyBridge
{
    public static string Policy(string? requestJson)
    {
        var catalog = ApTrapCatalogRuntime.EnsureLoaded();
        return ApTrapPolicy.Evaluate(requestJson, catalog);
    }

    public static bool Commit(string? stateJson)
    {
        var ok = ApItemApplier.ApplyTrapState(stateJson, out var error);
        if (!ok)
        {
            ApLog.RateLimited(
                "traps-commit",
                TimeSpan.FromSeconds(10),
                "Traps",
                $"trap state was not committed: {error}");
        }

        return ok;
    }
}
