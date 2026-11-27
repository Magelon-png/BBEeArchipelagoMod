using System;
using System.Collections.Generic;

namespace BbEeArchipelagoMod.Characters;

/// <summary>Outcome of the one-grant-per-save starting-character decision (#75).</summary>
public enum ApCharacterStartDecision
{
    /// <summary>AP is inactive; the firewall and the grant are no-ops.</summary>
    Disabled,

    /// <summary>No plan and no ledger actor is known; wait for Archipelago, never fabricate.</summary>
    WaitForArchipelago,

    /// <summary>The save already owns the actor; nothing to do.</summary>
    AlreadyOwned,

    /// <summary>Grant the resolved actor through the vanilla resource path.</summary>
    Grant,

    /// <summary>The save and the seed disagree on the one-time starting actor.</summary>
    RefuseDifferentCharacter,

    /// <summary>The ledger belongs to another seed/team/slot.</summary>
    RefuseIdentityMismatch,

    /// <summary>The resolved actor's DLC pack is not installed; never grant it.</summary>
    RefuseNotEntitled
}

/// <summary>
/// Immutable inputs of the starting-character decision. It is built in the game
/// environment (plan from the AP session, ledger from the save, owned actors from the
/// split pack) and evaluated by <see cref="ApCharacterStartPolicy"/> so the rule stays
/// pure and unit-testable.
/// </summary>
public readonly record struct ApCharacterStartInput(
    bool Armed,
    bool HasLedger,
    int LedgerActorId,
    string LedgerSeed,
    int LedgerTeam,
    int LedgerSlot,
    int PlannedActorId,
    string PlanSeed,
    int PlanTeam,
    int PlanSlot,
    IReadOnlyList<int>? OwnedActors,
    bool Entitled)
{
    public bool OwnsResolvedActor(int actorId)
    {
        if (actorId <= 0 || OwnedActors == null)
            return false;

        for (var index = 0; index < OwnedActors.Count; index++)
        {
            if (OwnedActors[index] == actorId)
                return true;
        }

        return false;
    }
}

/// <summary>Resolved decision plus the actor it refers to.</summary>
public readonly record struct ApCharacterStartResult(
    ApCharacterStartDecision Decision,
    int ActorId,
    bool Repair,
    string Reason)
{
    public bool ShouldGrant => Decision == ApCharacterStartDecision.Grant;

    public string Label
        => Decision switch
        {
            ApCharacterStartDecision.Disabled => "disabled",
            ApCharacterStartDecision.WaitForArchipelago => "wait-for-archipelago",
            ApCharacterStartDecision.AlreadyOwned => "already-owned",
            ApCharacterStartDecision.Grant => Repair ? "repair" : "grant",
            ApCharacterStartDecision.RefuseDifferentCharacter => "refuse-different-character",
            ApCharacterStartDecision.RefuseIdentityMismatch => "refuse-identity",
            ApCharacterStartDecision.RefuseNotEntitled => "refuse-not-entitled",
            _ => "unknown"
        };
}

/// <summary>
/// Pure decision table for the one-time starting character (issue #75, discovery 05
/// §4.3/§4.5 and discovery 23 §3.2). The same rule is used by the JS login seam and
/// the post-login repair path:
///
/// <list type="number">
/// <item>AP disabled → no-op;</item>
/// <item>ledger and plan identities disagree → refuse;</item>
/// <item>ledger and plan name different actors → refuse (never a second start);</item>
/// <item>no actor at all → wait, never fabricate;</item>
/// <item>already owned → no-op (a lost actor is re-granted: <c>Repair</c>);</item>
/// <item>not entitled (DLC) → refuse.</item>
/// </list>
/// </summary>
public static class ApCharacterStartPolicy
{
    /// <summary>
    /// Returns the actor the save is committed to, or 0 when the identity/actor conflict
    /// must be refused or nothing is known yet. Used by the C# wrapper to run the
    /// entitlement check on the resolved actor before calling <see cref="Decide"/>.
    /// </summary>
    public static int ResolveTarget(ApCharacterStartInput input)
    {
        if (!input.Armed)
            return 0;

        if (HasIdentityConflict(input))
            return 0;

        if (HasActorConflict(input))
            return 0;

        return input.HasLedger && input.LedgerActorId > 0
            ? input.LedgerActorId
            : input.PlannedActorId;
    }

    public static ApCharacterStartResult Decide(ApCharacterStartInput input)
    {
        if (!input.Armed)
            return Result(ApCharacterStartDecision.Disabled, 0, false, "Archipelago is inactive.");

        if (HasIdentityConflict(input))
        {
            return Result(
                ApCharacterStartDecision.RefuseIdentityMismatch,
                0,
                false,
                $"the save ledger belongs to seed '{input.LedgerSeed}' team {input.LedgerTeam} " +
                $"slot {input.LedgerSlot}, but the session is seed '{input.PlanSeed}' team " +
                $"{input.PlanTeam} slot {input.PlanSlot}");
        }

        if (HasActorConflict(input))
        {
            return Result(
                ApCharacterStartDecision.RefuseDifferentCharacter,
                input.HasLedger && input.LedgerActorId > 0
                    ? input.LedgerActorId
                    : input.PlannedActorId,
                false,
                $"the save was created with starting character {input.LedgerActorId}, but this " +
                $"seed uses {input.PlannedActorId}; a second starting character is never granted");
        }

        var target = input.HasLedger && input.LedgerActorId > 0
            ? input.LedgerActorId
            : input.PlannedActorId;

        if (target <= 0)
        {
            return Result(
                ApCharacterStartDecision.WaitForArchipelago,
                0,
                false,
                "no starting character is known yet; waiting for Archipelago");
        }

        if (input.OwnsResolvedActor(target))
        {
            return Result(
                ApCharacterStartDecision.AlreadyOwned,
                target,
                false,
                $"starting character {target} is already owned");
        }

        if (!input.Entitled)
        {
            return Result(
                ApCharacterStartDecision.RefuseNotEntitled,
                target,
                false,
                $"starting character {target} requires a character pack that is not installed");
        }

        var repair = input.HasLedger && input.LedgerActorId > 0;
        return Result(
            ApCharacterStartDecision.Grant,
            target,
            repair,
            repair
                ? $"re-granting starting character {target}: the save lost it"
                : $"granting starting character {target}");
    }

    private static bool HasIdentityConflict(ApCharacterStartInput input)
    {
        if (!input.HasLedger || string.IsNullOrWhiteSpace(input.LedgerSeed)
            || string.IsNullOrWhiteSpace(input.PlanSeed))
        {
            return false;
        }

        if (!string.Equals(input.LedgerSeed, input.PlanSeed, StringComparison.Ordinal))
            return true;

        // An offline plan (cached seed only) has no team/slot; those are unknown, not 0.
        if (input.PlanTeam < 0 || input.PlanSlot < 0)
            return false;

        return input.LedgerTeam != input.PlanTeam || input.LedgerSlot != input.PlanSlot;
    }

    private static bool HasActorConflict(ApCharacterStartInput input)
        => input.HasLedger
           && input.LedgerActorId > 0
           && input.PlannedActorId > 0
           && input.LedgerActorId != input.PlannedActorId;

    private static ApCharacterStartResult Result(
        ApCharacterStartDecision decision,
        int actorId,
        bool repair,
        string reason)
        => new(decision, actorId, repair, reason ?? string.Empty);
}
