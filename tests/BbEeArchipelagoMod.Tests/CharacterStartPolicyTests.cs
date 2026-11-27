using System;
using BbEeArchipelagoMod.Characters;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace BbEeArchipelagoMod.Tests;

[TestClass]
public sealed class ApCharacterStartPolicyTests
{
    private const string Seed = "123456789";
    private const int Slot = 1;
    private const int Actor = 100101;
    private const int OtherActor = 100201;

    [TestMethod]
    public void DisabledNeverGrants()
    {
        var result = ApCharacterStartPolicy.Decide(Input(armed: false, planned: Actor));

        Assert.AreEqual(ApCharacterStartDecision.Disabled, result.Decision);
        Assert.IsFalse(result.ShouldGrant);
        Assert.AreEqual(0, ApCharacterStartPolicy.ResolveTarget(Input(armed: false, planned: Actor)));
    }

    [TestMethod]
    public void NoPlanAndNoLedgerWaitsInsteadOfFabricating()
    {
        var result = ApCharacterStartPolicy.Decide(Input(planned: 0));

        Assert.AreEqual(ApCharacterStartDecision.WaitForArchipelago, result.Decision);
        Assert.AreEqual(0, result.ActorId);
        Assert.IsFalse(result.ShouldGrant);
    }

    [TestMethod]
    public void NewSaveGrantsThePlannedActorOnce()
    {
        var result = ApCharacterStartPolicy.Decide(Input(planned: Actor));

        Assert.AreEqual(ApCharacterStartDecision.Grant, result.Decision);
        Assert.AreEqual(Actor, result.ActorId);
        Assert.IsFalse(result.Repair);
        Assert.AreEqual("grant", result.Label);
    }

    [TestMethod]
    public void AnOwnedStartingActorIsANoOp()
    {
        var result = ApCharacterStartPolicy.Decide(Input(planned: Actor, owned: new[] { Actor }));

        Assert.AreEqual(ApCharacterStartDecision.AlreadyOwned, result.Decision);
        Assert.AreEqual(Actor, result.ActorId);
        Assert.IsFalse(result.ShouldGrant);
    }

    [TestMethod]
    public void ALostActorOfTheSameSaveIsRepaired()
    {
        var result = ApCharacterStartPolicy.Decide(Input(
            hasLedger: true,
            ledgerActor: Actor,
            planned: Actor,
            owned: Array.Empty<int>()));

        Assert.AreEqual(ApCharacterStartDecision.Grant, result.Decision);
        Assert.IsTrue(result.Repair);
        Assert.AreEqual("repair", result.Label);
    }

    [TestMethod]
    public void ADifferentPlannedActorIsNeverGranted()
    {
        var result = ApCharacterStartPolicy.Decide(Input(
            hasLedger: true,
            ledgerActor: Actor,
            planned: OtherActor,
            owned: Array.Empty<int>()));

        Assert.AreEqual(ApCharacterStartDecision.RefuseDifferentCharacter, result.Decision);
        Assert.AreEqual(Actor, result.ActorId);
        Assert.IsFalse(result.ShouldGrant);
    }

    [TestMethod]
    public void IdentityMismatchIsRefusedBeforeTheActorCheck()
    {
        var result = ApCharacterStartPolicy.Decide(Input(
            hasLedger: true,
            ledgerActor: Actor,
            ledgerSeed: "999",
            planned: OtherActor));

        Assert.AreEqual(ApCharacterStartDecision.RefuseIdentityMismatch, result.Decision);
        Assert.IsFalse(result.ShouldGrant);
    }

    [TestMethod]
    public void LedgerWithoutAPlanIsTheOfflineAuthority()
    {
        var result = ApCharacterStartPolicy.Decide(Input(
            hasLedger: true,
            ledgerActor: Actor,
            planned: 0,
            owned: Array.Empty<int>()));

        Assert.AreEqual(ApCharacterStartDecision.Grant, result.Decision);
        Assert.AreEqual(Actor, result.ActorId);
        Assert.IsTrue(result.Repair);
    }

    [TestMethod]
    public void AnOfflineLedgerIgnoresTheCachedSeedComparisonWhenNoPlanSeedIsKnown()
    {
        var result = ApCharacterStartPolicy.Decide(Input(
            hasLedger: true,
            ledgerActor: Actor,
            ledgerSeed: Seed,
            planSeed: "",
            planned: 0,
            owned: new[] { Actor }));

        Assert.AreEqual(ApCharacterStartDecision.AlreadyOwned, result.Decision);
    }

    [TestMethod]
    public void AnOfflinePlanWithOnlyACachedSeedDoesNotConflictOnUnknownTeamSlot()
    {
        var result = ApCharacterStartPolicy.Decide(Input(
            hasLedger: true,
            ledgerActor: Actor,
            planned: 0,
            planTeam: -1,
            planSlot: -1,
            owned: Array.Empty<int>()));

        Assert.AreEqual(ApCharacterStartDecision.Grant, result.Decision);
        Assert.AreEqual(Actor, result.ActorId);
        Assert.IsTrue(result.Repair);
    }

    [TestMethod]
    public void AConnectedPlanWithADifferentTeamIsAnIdentityConflict()
    {
        var result = ApCharacterStartPolicy.Decide(Input(
            hasLedger: true,
            ledgerActor: Actor,
            planned: Actor,
            planTeam: 1));

        Assert.AreEqual(ApCharacterStartDecision.RefuseIdentityMismatch, result.Decision);
    }

    [TestMethod]
    public void AnOfflineCachedSeedThatDisagreesWithTheLedgerIsAnIdentityConflict()
    {
        var result = ApCharacterStartPolicy.Decide(Input(
            hasLedger: true,
            ledgerActor: Actor,
            planSeed: "999",
            planned: 0,
            planTeam: -1,
            planSlot: -1));

        Assert.AreEqual(ApCharacterStartDecision.RefuseIdentityMismatch, result.Decision);
    }

    [TestMethod]
    public void AnUnentitledActorIsNeverGranted()
    {
        var result = ApCharacterStartPolicy.Decide(Input(planned: Actor, entitled: false));

        Assert.AreEqual(ApCharacterStartDecision.RefuseNotEntitled, result.Decision);
        Assert.AreEqual(Actor, result.ActorId);
        Assert.IsFalse(result.ShouldGrant);
    }

    [TestMethod]
    public void AnOwnedButUnentitledActorIsANoOp()
    {
        var result = ApCharacterStartPolicy.Decide(Input(
            planned: Actor,
            owned: new[] { Actor },
            entitled: false));

        Assert.AreEqual(ApCharacterStartDecision.AlreadyOwned, result.Decision);
    }

    [TestMethod]
    public void ALedgerWithoutAStartingActorFallsBackToThePlan()
    {
        var result = ApCharacterStartPolicy.Decide(Input(
            hasLedger: true,
            ledgerActor: 0,
            planned: Actor,
            owned: Array.Empty<int>()));

        Assert.AreEqual(ApCharacterStartDecision.Grant, result.Decision);
        Assert.AreEqual(Actor, result.ActorId);
        Assert.IsFalse(result.Repair);
    }

    [TestMethod]
    public void ResolveTargetFollowsTheSamePriority()
    {
        Assert.AreEqual(
            Actor,
            ApCharacterStartPolicy.ResolveTarget(Input(
                hasLedger: true,
                ledgerActor: Actor,
                planned: Actor)));
        Assert.AreEqual(
            0,
            ApCharacterStartPolicy.ResolveTarget(Input(
                hasLedger: true,
                ledgerActor: Actor,
                planned: OtherActor)));
        Assert.AreEqual(
            0,
            ApCharacterStartPolicy.ResolveTarget(Input(
                hasLedger: true,
                ledgerActor: Actor,
                ledgerSeed: "999",
                planned: Actor)));
        Assert.AreEqual(
            Actor,
            ApCharacterStartPolicy.ResolveTarget(Input(planned: Actor)));
    }

    private static ApCharacterStartInput Input(
        bool armed = true,
        bool hasLedger = false,
        int ledgerActor = 0,
        string ledgerSeed = Seed,
        int ledgerTeam = 0,
        int ledgerSlot = Slot,
        int planned = 0,
        string planSeed = Seed,
        int planTeam = 0,
        int planSlot = Slot,
        int[]? owned = null,
        bool entitled = true)
        => new(
            Armed: armed,
            HasLedger: hasLedger,
            LedgerActorId: ledgerActor,
            LedgerSeed: ledgerSeed,
            LedgerTeam: ledgerTeam,
            LedgerSlot: ledgerSlot,
            PlannedActorId: planned,
            PlanSeed: planSeed,
            PlanTeam: planTeam,
            PlanSlot: planSlot,
            OwnedActors: owned ?? Array.Empty<int>(),
            Entitled: entitled);
}
