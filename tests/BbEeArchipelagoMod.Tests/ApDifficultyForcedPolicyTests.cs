using BbEeArchipelagoMod.Difficulty;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace BbEeArchipelagoMod.Tests;

/// <summary>
/// #185: the forced progressive Entropy path must wait for the item ledger on an existing
/// save. Before the ledger read the regulator count is the null-ledger fallback 0, and
/// forcing then replaces a valid composition with the wrong preset.
/// </summary>
[TestClass]
public sealed class ApDifficultyForcedPolicyTests
{
    [DataTestMethod]
    [DataRow(true, "progressive_entropy", false, false, false)]
    [DataRow(true, "progressive_entropy", false, true, true)]
    [DataRow(true, "progressive_entropy", true, false, true)]
    [DataRow(true, "progressive_entropy", true, true, true)]
    [DataRow(true, "normal", false, false, true)]
    [DataRow(true, "normal", false, true, true)]
    [DataRow(true, "", false, false, true)]
    [DataRow(true, "unknown-model", false, false, true)]
    [DataRow(false, "progressive_entropy", false, true, false)]
    [DataRow(false, "progressive_entropy", true, true, false)]
    [DataRow(false, "normal", true, true, false)]
    public void Matrix(
        bool safeGate,
        string model,
        bool isNewSave,
        bool ledgerLoaded,
        bool expected)
    {
        Assert.AreEqual(
            expected,
            ApDifficultyForcedPolicy.Allow(safeGate, model, isNewSave, ledgerLoaded),
            $"safe={safeGate} model={model} new={isNewSave} ledger={ledgerLoaded}");
    }

    [TestMethod]
    public void ExistingProgressiveSaveIsHeldOnlyUntilTheLedgerLoads()
    {
        Assert.IsFalse(
            ApDifficultyForcedPolicy.Allow(true, "progressive_entropy", false, false),
            "the forced path must be held while the regulator count is unknown");
        Assert.IsTrue(
            ApDifficultyForcedPolicy.Allow(true, "progressive_entropy", false, true),
            "the ledger read re-arms the forced path with the real count");
    }

    [TestMethod]
    public void LateInstallOnAnExistingSaveAlsoWaits()
    {
        // GameGate.IsNewSave is null for a late install; the caller passes false, so an
        // existing progressive save must not force before the ledger.
        Assert.IsFalse(
            ApDifficultyForcedPolicy.Allow(true, "progressive_entropy", false, false));
    }
}
