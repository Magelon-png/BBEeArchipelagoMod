using System;
using System.Linq;
using BbEeArchipelagoMod.Client;
using BbEeArchipelagoMod.Items;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace BbEeArchipelagoMod.Tests;

[TestClass]
public sealed class ApItemApplyEngineTests
{
    private const long CharacterA = 6200002; // bbee_item_character_100201
    private const long CharacterB = 6200003; // bbee_item_character_100301
    private const long Potential = 6201001;  // bbee_item_potential_100101_1
    private const long MindUpgrade = 6202001;
    private const long FillerEp = 6205001;
    private const long FillerHeal = 6205002;
    private const long TrapShort = 6204001;
    private const long Unknown = 6209999;

    private static ApSlotData Slot => TestFixtures.ParseFixture();

    [TestMethod]
    public void PocAPhaseOneAndTwoMatchTheRuntimeAcceptance()
    {
        var slot = Slot;
        var ledger = ApItemLedger.Create("seed", 0, 1, "Player", 100101);
        var firstFour = new[]
        {
            Item(CharacterA, 6300001),
            Item(CharacterB, 6300002),
            Item(Potential, 6300003),
            Item(MindUpgrade, 6300004)
        };

        // Phase 1: full replay applies four.
        var stream = Stream(0, firstFour);
        var applied = Apply(ledger, stream, slot);
        Assert.AreEqual(ApItemApplyOutcomeKind.Applied, applied.Kind);
        Assert.AreEqual(4, applied.AppliedCount);
        Assert.AreEqual(4, ledger.LastAppliedIndex);
        Assert.AreEqual(stream.PrefixHashText(4), ledger.AppliedHash);

        // Continuation applies exactly one.
        Assert.AreEqual(
            ApItemStreamUpdate.Appended,
            stream.Accept(4, new[] { Item(FillerEp, 6300005) }));
        var continuation = Apply(ledger, stream, slot);
        Assert.AreEqual(ApItemApplyOutcomeKind.Applied, continuation.Kind);
        Assert.AreEqual(1, continuation.AppliedCount);
        Assert.AreEqual(5, ledger.LastAppliedIndex);
        Assert.AreEqual(stream.PrefixHashText(5), ledger.AppliedHash);

        // Relaunch: the ledger survives a serialize/parse round-trip.
        Assert.IsTrue(ApItemLedger.TryParse(ledger.Serialize(), out var restored, out var error), error);
        Assert.AreEqual(5, restored.LastAppliedIndex);
        Assert.AreEqual(ledger.AppliedHash, restored.AppliedHash);

        // Phase 2: the full replay applies zero.
        var replay = Stream(0, firstFour.Append(Item(FillerEp, 6300005)).ToArray());
        var replayed = Apply(restored, replay, slot);
        Assert.AreEqual(ApItemApplyOutcomeKind.UpToDate, replayed.Kind);
        Assert.AreEqual(0, replayed.AppliedCount);
        Assert.AreEqual(5, restored.LastAppliedIndex);

        // The next continuation applies exactly one and changes the hash.
        Assert.AreEqual(
            ApItemStreamUpdate.Appended,
            replay.Accept(5, new[] { Item(FillerHeal, 6300006) }));
        var next = Apply(restored, replay, slot);
        Assert.AreEqual(ApItemApplyOutcomeKind.Applied, next.Kind);
        Assert.AreEqual(1, next.AppliedCount);
        Assert.AreEqual(6, restored.LastAppliedIndex);
        Assert.AreEqual(replay.PrefixHashText(6), restored.AppliedHash);

        // A gap packet is dropped and applies nothing.
        Assert.AreEqual(
            ApItemStreamUpdate.Gap,
            replay.Accept(8, new[] { Item(TrapShort, 6300007) }));
        var gap = Apply(restored, replay, slot);
        Assert.AreEqual(ApItemApplyOutcomeKind.UpToDate, gap.Kind);
        Assert.AreEqual(0, gap.AppliedCount);
        Assert.AreEqual(6, restored.LastAppliedIndex);

        // A duplicate packet is dropped and applies nothing.
        Assert.AreEqual(
            ApItemStreamUpdate.Overlap,
            replay.Accept(2, new[] { Item(Potential, 6300003) }));
        var duplicate = Apply(restored, replay, slot);
        Assert.AreEqual(ApItemApplyOutcomeKind.UpToDate, duplicate.Kind);
        Assert.AreEqual(0, duplicate.AppliedCount);
        Assert.AreEqual(6, restored.LastAppliedIndex);
    }

    [TestMethod]
    public void ShorterStreamBlocksInsteadOfRewinding()
    {
        var slot = Slot;
        var ledger = SixItemLedger(out _);

        var shorter = Stream(
            0,
            Item(CharacterA, 6300001),
            Item(CharacterB, 6300002),
            Item(Potential, 6300003),
            Item(MindUpgrade, 6300004));

        var outcome = Apply(ledger, shorter, slot);

        Assert.AreEqual(ApItemApplyOutcomeKind.BlockedAhead, outcome.Kind);
        Assert.IsTrue(outcome.IsBlocking);
        Assert.AreEqual(0, outcome.AppliedCount);
        Assert.AreEqual(6, ledger.LastAppliedIndex);
        StringAssert.Contains(outcome.Error, "ahead");
    }

    [TestMethod]
    public void ChangedPrefixHashBlocksBeforeAnyItem()
    {
        var slot = Slot;
        var ledger = SixItemLedger(out _);
        var changed = Stream(
            0,
            Item(CharacterA, 6300001),
            Item(CharacterB, 6300002),
            Item(TrapShort, 6300003), // was Potential
            Item(MindUpgrade, 6300004),
            Item(FillerEp, 6300005),
            Item(FillerHeal, 6300006));

        var outcome = Apply(ledger, changed, slot);

        Assert.AreEqual(ApItemApplyOutcomeKind.BlockedHash, outcome.Kind);
        Assert.IsTrue(outcome.IsBlocking);
        Assert.AreEqual(0, outcome.AppliedCount);
        Assert.AreEqual(6, ledger.LastAppliedIndex);
        StringAssert.Contains(outcome.Error, "prefix changed");
    }

    [TestMethod]
    public void UnknownItemStopsAtTheExactIndexAndRecordsOnce()
    {
        var slot = Slot;
        var ledger = ApItemLedger.Create("seed", 0, 1, "Player", 100101);
        var stream = Stream(
            0,
            Item(CharacterA, 6300001),
            Item(CharacterB, 6300002),
            Item(Unknown, 6300003),
            Item(Potential, 6300004));

        var outcome = Apply(ledger, stream, slot);

        Assert.AreEqual(ApItemApplyOutcomeKind.StoppedUnmapped, outcome.Kind);
        Assert.AreEqual(2, outcome.AppliedCount);
        Assert.AreEqual(2, ledger.LastAppliedIndex);
        Assert.AreEqual(2, outcome.StopIndex);
        Assert.AreEqual(Unknown, outcome.StopItemId);
        Assert.IsTrue(outcome.UnmappedRecorded);
        Assert.AreEqual(1, ledger.UnmappedItems.Count);
        Assert.AreEqual(Unknown, ledger.UnmappedItems[0].ItemId);

        // Retrying the same position does not grow the repair queue.
        var retry = Apply(ledger, stream, slot);
        Assert.AreEqual(ApItemApplyOutcomeKind.StoppedUnmapped, retry.Kind);
        Assert.IsFalse(retry.UnmappedRecorded);
        Assert.AreEqual(1, ledger.UnmappedItems.Count);
        Assert.AreEqual(2, ledger.LastAppliedIndex);
    }

    [TestMethod]
    public void HandlerRetryDoesNotAdvanceTheCursor()
    {
        var slot = Slot;
        var ledger = ApItemLedger.Create("seed", 0, 1, "Player", 100101);
        var stream = Stream(0, Item(CharacterA, 6300001));
        var handler = new StubHandler(
            ApItemFamily.Character,
            _ => ApItemHandlerResult.Retry("not ready"));

        var outcome = ApplyWithHandler(ledger, stream, slot, handler);

        Assert.AreEqual(ApItemApplyOutcomeKind.StoppedRetry, outcome.Kind);
        Assert.IsTrue(outcome.IsRetry);
        Assert.AreEqual(0, outcome.AppliedCount);
        Assert.AreEqual(0, ledger.LastAppliedIndex);
    }

    [TestMethod]
    public void HandlerRejectBlocksBeforeTheItem()
    {
        var slot = Slot;
        var ledger = ApItemLedger.Create("seed", 0, 1, "Player", 100101);
        var stream = Stream(0, Item(CharacterA, 6300001));
        var handler = new StubHandler(
            ApItemFamily.Character,
            _ => ApItemHandlerResult.Reject("not entitled"));

        var outcome = ApplyWithHandler(ledger, stream, slot, handler);

        Assert.AreEqual(ApItemApplyOutcomeKind.StoppedReject, outcome.Kind);
        Assert.IsTrue(outcome.IsBlocking);
        Assert.AreEqual(0, outcome.AppliedCount);
        Assert.AreEqual(0, ledger.LastAppliedIndex);
        StringAssert.Contains(outcome.Error, "not entitled");
    }

    private static ApItemLedger SixItemLedger(out ApItemStream stream)
    {
        var ledger = ApItemLedger.Create("seed", 0, 1, "Player", 100101);
        var items = SixItems();
        stream = Stream(0, items);
        var outcome = Apply(ledger, stream, Slot);
        Assert.AreEqual(ApItemApplyOutcomeKind.Applied, outcome.Kind, outcome.Error);
        Assert.AreEqual(6, outcome.AppliedCount);
        Assert.AreEqual(6, ledger.LastAppliedIndex);
        return ledger;
    }

    private static ApItemRecord[] SixItems()
        => new[]
        {
            Item(CharacterA, 6300001),
            Item(CharacterB, 6300002),
            Item(Potential, 6300003),
            Item(MindUpgrade, 6300004),
            Item(FillerEp, 6300005),
            Item(FillerHeal, 6300006)
        };

    [TestMethod]
    public void ModeUnlockItemsAreAcceptedBeforeTheLedgerFlagIsSet()
    {
        // The engine calls the handler before ApplyDesiredState. The mode unlock
        // handler must accept the first receipt (flag still false) and the ledger
        // then performs the one-shot unlock.
        var slot = Slot;
        var ledger = ApItemLedger.Create("seed", 0, 1, "Player", 100101);
        var stream = Stream(
            0, Item(6207002, 0), Item(6207003, 0), Item(6207004, 0));

        var outcome = ApItemApplyEngine.Apply(
            ledger,
            stream,
            slot,
            family => family switch
            {
                ApItemFamily.AdvancedMode => new ApModeUnlockItemHandler(ApItemFamily.AdvancedMode),
                ApItemFamily.NormalMode => new ApModeUnlockItemHandler(ApItemFamily.NormalMode),
                ApItemFamily.ExtremeMode => new ApModeUnlockItemHandler(ApItemFamily.ExtremeMode),
                _ => ApItemHandlers.Resolve(family)
            });

        Assert.AreEqual(ApItemApplyOutcomeKind.Applied, outcome.Kind);
        Assert.AreEqual(3, outcome.AppliedCount);
        Assert.IsTrue(ledger.AdvancedModeUnlocked);
        Assert.IsTrue(ledger.NormalModeUnlocked);
        Assert.IsTrue(ledger.ExtremeModeUnlocked);
        Assert.AreEqual(3, ledger.LastAppliedIndex);
    }

    private static ApItemApplyOutcome Apply(
        ApItemLedger ledger,
        ApItemStream stream,
        ApSlotData slot)
        => ApItemApplyEngine.Apply(
            ledger,
            stream,
            slot,
            ApItemHandlers.Resolve);

    private static ApItemApplyOutcome ApplyWithHandler(
        ApItemLedger ledger,
        ApItemStream stream,
        ApSlotData slot,
        IItemHandler handler)
        => ApItemApplyEngine.Apply(
            ledger,
            stream,
            slot,
            family => family == handler.Family ? handler : ApItemHandlers.Resolve(family));

    private static ApItemRecord Item(long itemId, long locationId)
        => new(itemId, locationId, 0, 0);

    private static ApItemStream Stream(int index, params ApItemRecord[] items)
    {
        var stream = new ApItemStream();
        Assert.AreEqual(ApItemStreamUpdate.Replaced, stream.Accept(index, items));
        return stream;
    }

    private sealed class StubHandler : IItemHandler
    {
        private readonly Func<ApItemContext, ApItemHandlerResult> _apply;

        public StubHandler(ApItemFamily family, Func<ApItemContext, ApItemHandlerResult> apply)
        {
            Family = family;
            _apply = apply;
        }

        public string Name => $"stub:{Family}";
        public ApItemFamily Family { get; }

        public ApItemHandlerResult Apply(ApItemContext context) => _apply(context);
    }
}
