using System.Linq;
using BbEeArchipelagoMod.Items;
using BbEeArchipelagoMod.Potential;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace BbEeArchipelagoMod.Tests;

[TestClass]
public sealed class ApPotentialCatalogTests
{
    [TestMethod]
    public void CatalogHasTheFrozenOneHundredSeventyOneNormalLines()
    {
        Assert.AreEqual(171, ApPotentialCatalog.Lines.Count);
        Assert.AreEqual(171, ApPotentialCatalog.Lines.Distinct().Count());
        Assert.AreEqual(171, ApPotentialCatalog.LineSet.Count);
    }

    [TestMethod]
    public void CatalogCoversTheSeventeenPcActors()
    {
        Assert.AreEqual(17, ApPotentialCatalog.ActorIds.Count);
        CollectionAssert.Contains(
            ApPotentialCatalog.ActorIds.ToArray(),
            100101);
        CollectionAssert.Contains(
            ApPotentialCatalog.ActorIds.ToArray(),
            103801);
    }

    [TestMethod]
    public void KnownLinesAreExactActorOrderPairs()
    {
        Assert.IsTrue(ApPotentialCatalog.IsKnownLine(100101, 1));
        Assert.IsTrue(ApPotentialCatalog.IsKnownLine(100301, 19));
        Assert.IsTrue(ApPotentialCatalog.IsKnownLine(101401, 2));
        Assert.IsTrue(ApPotentialCatalog.IsKnownLine(101401, 3));
        Assert.IsTrue(ApPotentialCatalog.IsKnownLine(103801, 40));

        // Hazama 6606 belongs to orders 2 and 3, but both orders are separate items.
        Assert.IsTrue(ApPotentialCatalog.IsKnownLine(new ApPotentialLine(101401, 2)));
        Assert.IsTrue(ApPotentialCatalog.IsKnownLine(new ApPotentialLine(101401, 3)));
    }

    [TestMethod]
    public void DamageAndUnknownLinesAreNotInTheV1Catalog()
    {
        // Order 99 is the vanilla damage filler, not an item (#76).
        Assert.IsFalse(ApPotentialCatalog.IsKnownLine(100101, 99));
        Assert.IsFalse(ApPotentialCatalog.IsKnownLine(100301, 99));
        Assert.IsFalse(ApPotentialCatalog.IsKnownLine(100101, 3));
        Assert.IsFalse(ApPotentialCatalog.IsKnownLine(999999, 1));
        Assert.IsFalse(ApPotentialCatalog.IsKnownLine(0, 1));
        Assert.IsFalse(ApPotentialCatalog.IsKnownLine(100101, 0));
    }

    [TestMethod]
    public void ZeroLinesStillProducesARealEnabledPlanSignature()
    {
        // Regression: an empty enabled set used to collapse to "", matching the
        // watcher's initial signature and skipping potential.arm entirely.
        var signature = ApPotentialPolicy.PlanSignature(true, System.Array.Empty<ApPotentialLine>());
        Assert.AreEqual("mode:add_to_pool|lines:", signature);
        Assert.AreNotEqual(string.Empty, signature);
        Assert.AreEqual("disabled", ApPotentialPolicy.PlanSignature(false, System.Array.Empty<ApPotentialLine>()));
    }

    [TestMethod]
    public void PlanSignatureIsDeterministicAndOrdered()
    {
        var lines = new[]
        {
            new ApPotentialLine(100301, 19),
            new ApPotentialLine(100201, 2)
        };
        var reversed = new[]
        {
            new ApPotentialLine(100201, 2),
            new ApPotentialLine(100301, 19)
        };

        Assert.AreEqual(
            "mode:add_to_pool|lines:100201:2,100301:19",
            ApPotentialPolicy.PlanSignature(true, lines));
        Assert.AreEqual(
            ApPotentialPolicy.PlanSignature(true, lines),
            ApPotentialPolicy.PlanSignature(true, reversed));
    }

    [TestMethod]
    public void PlanSignatureIncludesThePotentialHandlingMode()
    {
        var lines = new[] { new ApPotentialLine(100201, 2) };

        Assert.AreEqual(
            "mode:auto_grant|lines:100201:2",
            ApPotentialPolicy.PlanSignature(true, lines, ApPotentialMode.AutoGrant));
        Assert.AreEqual(
            "mode:add_to_pool|lines:100201:2",
            ApPotentialPolicy.PlanSignature(true, lines, string.Empty));
        Assert.AreNotEqual(
            ApPotentialPolicy.PlanSignature(true, lines, ApPotentialMode.AutoGrant),
            ApPotentialPolicy.PlanSignature(true, lines, ApPotentialMode.AddToPool));
    }

    [TestMethod]
    public void ModeResolutionPrefersTheSeedAndFallsBackToTheLedger()
    {
        // Connected seed: the published value wins; a 1.3.x seed without the field
        // means add_to_pool even when a stale ledger says auto_grant.
        Assert.AreEqual(
            ApPotentialMode.AutoGrant,
            ApPotentialPolicy.ResolveMode(true, "auto_grant", "add_to_pool"));
        Assert.AreEqual(
            ApPotentialMode.AddToPool,
            ApPotentialPolicy.ResolveMode(true, null, "auto_grant"));

        // Offline: the persisted ledger copy keeps the seed's mode.
        Assert.AreEqual(
            ApPotentialMode.AutoGrant,
            ApPotentialPolicy.ResolveMode(false, null, "auto_grant"));
        Assert.AreEqual(
            ApPotentialMode.AddToPool,
            ApPotentialPolicy.ResolveMode(false, null, null));
    }

    [TestMethod]
    public void PotentialModeNormalizesAMissingValueToAddToPool()
    {
        Assert.AreEqual(ApPotentialMode.AddToPool, ApPotentialMode.Normalize(null));
        Assert.AreEqual(ApPotentialMode.AddToPool, ApPotentialMode.Normalize(string.Empty));
        Assert.AreEqual(ApPotentialMode.AutoGrant, ApPotentialMode.Normalize("auto_grant"));
        Assert.IsTrue(ApPotentialMode.IsKnown("add_to_pool"));
        Assert.IsTrue(ApPotentialMode.IsKnown("auto_grant"));
        Assert.IsFalse(ApPotentialMode.IsKnown("automatic"));
        Assert.IsTrue(ApPotentialMode.IsAutoGrant("auto_grant"));
        Assert.IsFalse(ApPotentialMode.IsAutoGrant("add_to_pool"));
    }

    [TestMethod]
    public void TheSlotDataKeyParsesToTheCatalogPair()
    {
        Assert.IsTrue(ApItemKey.TryParse("bbee_item_potential_100301_19", out var key));
        Assert.AreEqual(ApItemFamily.Potential, key.Family);
        Assert.AreEqual(100301, key.ActorId);
        Assert.AreEqual(19, key.OrderId);
        Assert.IsTrue(ApPotentialCatalog.IsKnownLine(key.ActorId, key.OrderId));
    }

    [TestMethod]
    public void HandlerAcceptsACatalogLineAndLeavesTheLedgerToTheApplier()
    {
        var handler = new ApPotentialLineItemHandler();
        var ledger = new ApItemLedger();

        var result = handler.Apply(Context(6201001, ledger, 100101, 1));

        Assert.AreEqual(ApItemApplyStatus.Applied, result.Status);
        Assert.IsFalse(result.Refresh);
        Assert.AreEqual(0, ledger.PotentialLines.Count);
    }

    [TestMethod]
    public void HandlerRejectsDamageAndUnknownLines()
    {
        var handler = new ApPotentialLineItemHandler();
        var ledger = new ApItemLedger();

        Assert.AreEqual(
            ApItemApplyStatus.Reject,
            handler.Apply(Context(6201100, ledger, 100101, 99)).Status);
        Assert.AreEqual(
            ApItemApplyStatus.Reject,
            handler.Apply(Context(6201999, ledger, 999999, 1)).Status);
        Assert.AreEqual(
            ApItemApplyStatus.Reject,
            handler.Apply(Context(6201001, ledger, 0, 1)).Status);
        Assert.AreEqual(
            ApItemApplyStatus.Reject,
            handler.Apply(Context(6201001, ledger, 100101, 0)).Status);
    }

    private static ApItemContext Context(
        long itemId,
        ApItemLedger ledger,
        int actorId,
        int orderId)
    {
        var key = new ApItemKey(
            $"bbee_item_potential_{actorId}_{orderId}",
            ApItemFamily.Potential,
            actorId,
            orderId,
            0,
            0,
            string.Empty,
            string.Empty);
        return new ApItemContext(
            new ApItemRecord(itemId, 1, 1, 0),
            key,
            0,
            ledger,
            $"Potential {actorId}:{orderId}");
    }
}
