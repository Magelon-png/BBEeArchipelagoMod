using System;
using BbEeArchipelagoMod.DeathLink;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace BbEeArchipelagoMod.Tests;

[TestClass]
public sealed class ApDeathLinkPolicyTests
{
    [TestMethod]
    public void EnabledRequiresAConnectedSlotWithDeathLinkOn()
    {
        Assert.IsTrue(ApDeathLinkPolicy.IsEnabled(true, true));
        Assert.IsFalse(ApDeathLinkPolicy.IsEnabled(true, false));
        Assert.IsFalse(ApDeathLinkPolicy.IsEnabled(false, true));
        Assert.IsFalse(ApDeathLinkPolicy.IsEnabled(true, (BbEeArchipelagoMod.Client.ApSlotData?)null));
    }

    [TestMethod]
    public void OwnSourceIsIgnoredCaseInsensitively()
    {
        Assert.IsTrue(ApDeathLinkPolicy.IsSelfSource("Alice", "Alice"));
        Assert.IsTrue(ApDeathLinkPolicy.IsSelfSource(" alice ", "ALICE"));
        Assert.IsFalse(ApDeathLinkPolicy.IsSelfSource("Bob", "Alice"));
        Assert.IsFalse(ApDeathLinkPolicy.IsSelfSource("", "Alice"));
        Assert.IsFalse(ApDeathLinkPolicy.IsSelfSource(null, "Alice"));
        Assert.IsFalse(ApDeathLinkPolicy.IsSelfSource("Alice", null));
    }

    [TestMethod]
    public void SendKeyIsPerRunAndEmptyForAnInvalidRun()
    {
        Assert.AreEqual("deathlink:run:1", ApDeathLinkPolicy.SendKey(1));
        Assert.AreEqual("deathlink:run:42", ApDeathLinkPolicy.SendKey(42));
        Assert.AreEqual(string.Empty, ApDeathLinkPolicy.SendKey(0));
        Assert.AreEqual(string.Empty, ApDeathLinkPolicy.SendKey(-3));
    }

    [TestMethod]
    public void PlanSignatureCarriesTheSessionGeneration()
    {
        Assert.AreEqual("disabled", ApDeathLinkPolicy.PlanSignature(false, 0));
        Assert.AreEqual("disabled", ApDeathLinkPolicy.PlanSignature(false, 12));
        Assert.AreEqual("enabled:7", ApDeathLinkPolicy.PlanSignature(true, 7));
        Assert.AreNotEqual(
            ApDeathLinkPolicy.PlanSignature(true, 7),
            ApDeathLinkPolicy.PlanSignature(true, 8));
    }

    [TestMethod]
    public void OnlyTheArmedGenerationMaySend()
    {
        Assert.IsTrue(ApDeathLinkPolicy.IsCurrentGeneration(7, 7));
        Assert.IsFalse(ApDeathLinkPolicy.IsCurrentGeneration(8, 7));
        Assert.IsFalse(ApDeathLinkPolicy.IsCurrentGeneration(0, 0));
    }

    [TestMethod]
    public void CanSendRequiresEveryGate()
    {
        Assert.IsTrue(ApDeathLinkPolicy.CanSend(
            enabled: true,
            connected: true,
            safe: true,
            sessionGeneration: 5,
            armedGeneration: 5,
            runSeq: 3,
            runFinished: false,
            alreadyClaimed: false));

        Assert.IsFalse(ApDeathLinkPolicy.CanSend(true, true, true, 5, 5, 3, false, true));
        Assert.IsFalse(ApDeathLinkPolicy.CanSend(true, true, true, 5, 5, 3, true, false));
        Assert.IsFalse(ApDeathLinkPolicy.CanSend(true, true, true, 5, 5, 0, false, false));
        Assert.IsFalse(ApDeathLinkPolicy.CanSend(true, false, true, 5, 5, 3, false, false));
        Assert.IsFalse(ApDeathLinkPolicy.CanSend(false, true, true, 5, 5, 3, false, false));
        Assert.IsFalse(ApDeathLinkPolicy.CanSend(true, true, false, 5, 5, 3, false, false));
        Assert.IsFalse(ApDeathLinkPolicy.CanSend(true, true, true, 6, 5, 3, false, false));
    }

    [TestMethod]
    public void IncomingLinksAreDeliveredOnlyWhenSafeAndNotSelf()
    {
        Assert.AreEqual(
            ApDeathLinkIncomingDecision.Deliver,
            ApDeathLinkPolicy.EvaluateIncoming(true, true, true, "Bob", "Alice"));
        Assert.AreEqual(
            ApDeathLinkIncomingDecision.Disabled,
            ApDeathLinkPolicy.EvaluateIncoming(false, true, true, "Bob", "Alice"));
        Assert.AreEqual(
            ApDeathLinkIncomingDecision.NotConnected,
            ApDeathLinkPolicy.EvaluateIncoming(true, false, true, "Bob", "Alice"));
        Assert.AreEqual(
            ApDeathLinkIncomingDecision.InvalidSource,
            ApDeathLinkPolicy.EvaluateIncoming(true, true, true, "", "Alice"));
        Assert.AreEqual(
            ApDeathLinkIncomingDecision.Self,
            ApDeathLinkPolicy.EvaluateIncoming(true, true, true, "Alice", "Alice"));
        Assert.AreEqual(
            ApDeathLinkIncomingDecision.Unsafe,
            ApDeathLinkPolicy.EvaluateIncoming(true, true, false, "Bob", "Alice"));
    }

    [TestMethod]
    public void CauseIsAFullSentenceWithTheUserFacingMode()
    {
        Assert.AreEqual(
            "Alice died in a Mind Training session at depth 3 on Normal",
            ApDeathLinkPolicy.BuildCause("Alice", 3, DungeonMode.Normal));
        Assert.AreEqual(
            "Alice died in a Mind Training session at depth 6 on Advanced",
            ApDeathLinkPolicy.BuildCause("Alice", 6, DungeonMode.Advanced));
        Assert.AreEqual(
            "Alice died in a Mind Training session at depth 2 on Extreme",
            ApDeathLinkPolicy.BuildCause("Alice", 2, DungeonMode.Extreme));
    }

    [TestMethod]
    public void CauseFallsBackForAPhaseThatIsNotARealZone()
    {
        Assert.AreEqual(
            "Alice died in a Mind Training session",
            ApDeathLinkPolicy.BuildCause("Alice", 0, DungeonMode.None));
        Assert.AreEqual(
            "Alice died in a Mind Training session on Normal",
            ApDeathLinkPolicy.BuildCause(" Alice ", 99, DungeonMode.Normal));
        Assert.AreEqual(
            "A player died in a Mind Training session",
            ApDeathLinkPolicy.BuildCause(null, 0, DungeonMode.Easy));
    }

    [TestMethod]
    public void ModeNamesAreTheEnglishUiNames()
    {
        Assert.AreEqual("Normal", ApDeathLinkPolicy.ModeName(DungeonMode.Normal));
        Assert.AreEqual("Advanced", ApDeathLinkPolicy.ModeName(DungeonMode.Advanced));
        Assert.AreEqual("Extreme", ApDeathLinkPolicy.ModeName(DungeonMode.Extreme));
        Assert.AreEqual(string.Empty, ApDeathLinkPolicy.ModeName(DungeonMode.None));
        Assert.AreEqual(string.Empty, ApDeathLinkPolicy.ModeName(DungeonMode.Easy));
        Assert.AreEqual(string.Empty, ApDeathLinkPolicy.ModeName(99));
    }
}
