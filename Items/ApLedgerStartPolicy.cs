using System;

namespace BbEeArchipelagoMod.Items;

/// <summary>
/// Save-namespace state as seen by the ledger start policy. It is a pure mirror of
/// <c>ApSaveIsolation.ApSaveState</c> so the decision can be unit-tested without Unity.
/// </summary>
public enum ApLedgerNamespaceState
{
    Ready,
    Foreign,
    Blocked,
    Disabled,
    Pending
}

/// <summary>What to do when the save has no <c>bbee_ap</c> ledger yet.</summary>
public enum ApLedgerStartAction
{
    /// <summary>A persisted ledger was found; continue with identity/cursor validation.</summary>
    ContinueExisting,

    /// <summary>A brand-new save: create the ledger and apply the full replay.</summary>
    NewSave,

    /// <summary>An existing save (or a late install): hand off to #90; never replay.</summary>
    Adoption,

    /// <summary>The namespace is unsafe; block before touching an item.</summary>
    Block,

    /// <summary>The namespace is not bootstrapped yet; retry later.</summary>
    Wait
}

/// <summary>
/// Pure decision table for the first ledger write (discovery 17 §3.5, §7.4). The applier
/// maps <c>ApSaveIsolation.State</c> and <c>GameGate</c> values into this policy.
/// </summary>
public static class ApLedgerStartPolicy
{
    public static ApLedgerStartAction Decide(
        bool ledgerFound,
        bool? isNewSave,
        bool lateInstall,
        ApLedgerNamespaceState namespaceState)
    {
        if (ledgerFound)
            return ApLedgerStartAction.ContinueExisting;

        // A blocked namespace must never create a ledger, even for a new save.
        if (namespaceState == ApLedgerNamespaceState.Blocked)
            return ApLedgerStartAction.Block;

        // A foreign save is owned by the adoption flow (#90); do not guess "new".
        if (namespaceState == ApLedgerNamespaceState.Foreign)
            return ApLedgerStartAction.Adoption;

        // The tree is not ready yet; retrying is safer than creating a ledger that would
        // belong to the wrong namespace.
        if (namespaceState is ApLedgerNamespaceState.Disabled
            or ApLedgerNamespaceState.Pending)
            return ApLedgerStartAction.Wait;

        // A late JS install missed the LoadData event, so a missing ledger cannot be
        // distinguished from an existing save (discovery 17 §7.4).
        if (lateInstall)
            return ApLedgerStartAction.Adoption;

        return isNewSave == true
            ? ApLedgerStartAction.NewSave
            : ApLedgerStartAction.Adoption;
    }
}
