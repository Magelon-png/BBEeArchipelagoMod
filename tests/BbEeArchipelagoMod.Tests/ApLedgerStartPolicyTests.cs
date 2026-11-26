using BbEeArchipelagoMod.Items;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace BbEeArchipelagoMod.Tests;

[TestClass]
public sealed class ApLedgerStartPolicyTests
{
    [TestMethod]
    public void ExistingLedgerAlwaysContinues()
    {
        Assert.AreEqual(
            ApLedgerStartAction.ContinueExisting,
            ApLedgerStartPolicy.Decide(true, true, true, ApLedgerNamespaceState.Blocked));
    }

    [TestMethod]
    public void NewSaveWithReadyNamespaceCreatesTheLedger()
    {
        Assert.AreEqual(
            ApLedgerStartAction.NewSave,
            ApLedgerStartPolicy.Decide(false, true, false, ApLedgerNamespaceState.Ready));
    }

    [TestMethod]
    public void ExistingSaveWithoutLedgerNeedsAdoption()
    {
        Assert.AreEqual(
            ApLedgerStartAction.Adoption,
            ApLedgerStartPolicy.Decide(false, false, false, ApLedgerNamespaceState.Ready));
    }

    [TestMethod]
    public void UnknownLoadStateNeedsAdoption()
    {
        Assert.AreEqual(
            ApLedgerStartAction.Adoption,
            ApLedgerStartPolicy.Decide(false, null, false, ApLedgerNamespaceState.Ready));
    }

    [TestMethod]
    public void LateInstallNeedsAdoptionEvenForANewSave()
    {
        Assert.AreEqual(
            ApLedgerStartAction.Adoption,
            ApLedgerStartPolicy.Decide(false, true, true, ApLedgerNamespaceState.Ready));
    }

    [TestMethod]
    public void ForeignNamespaceNeedsAdoption()
    {
        Assert.AreEqual(
            ApLedgerStartAction.Adoption,
            ApLedgerStartPolicy.Decide(false, true, false, ApLedgerNamespaceState.Foreign));
    }

    [TestMethod]
    public void BlockedNamespaceBlocks()
    {
        Assert.AreEqual(
            ApLedgerStartAction.Block,
            ApLedgerStartPolicy.Decide(false, true, false, ApLedgerNamespaceState.Blocked));
    }

    [TestMethod]
    public void PendingOrDisabledNamespaceWaits()
    {
        Assert.AreEqual(
            ApLedgerStartAction.Wait,
            ApLedgerStartPolicy.Decide(false, true, false, ApLedgerNamespaceState.Pending));
        Assert.AreEqual(
            ApLedgerStartAction.Wait,
            ApLedgerStartPolicy.Decide(false, true, false, ApLedgerNamespaceState.Disabled));
    }
}
