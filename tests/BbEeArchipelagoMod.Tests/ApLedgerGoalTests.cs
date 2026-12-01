using BbEeArchipelagoMod.Items;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace BbEeArchipelagoMod.Tests;

/// <summary>#149: qualified goal progress and the pending clear queue.</summary>
[TestClass]
public sealed class ApLedgerGoalTests
{
    private static ApItemLedger NewLedger()
        => ApItemLedger.Create("12345", 1, 1, "TestSlot", 100101);

    [TestMethod]
    public void QualifiedProgressIsSeparateFromClearedActors()
    {
        var ledger = NewLedger();

        Assert.IsTrue(ledger.TryAddClearedActor(100101));
        Assert.AreEqual(1, ledger.ClearedActors.Count);
        Assert.AreEqual(0, ledger.QualifiedActors.Count);
        Assert.AreEqual(0, ledger.QualifiedClears);
    }

    [TestMethod]
    public void QueueDedupesTheSameRunButKeepsDifferentRuns()
    {
        var ledger = NewLedger();

        Assert.IsTrue(ledger.QueueGoalClear(100101, 4, 100, "run-a", adopted: false));
        Assert.IsFalse(
            ledger.QueueGoalClear(100101, 4, 100, "run-a", adopted: false),
            "the same run must not queue twice");
        Assert.IsTrue(ledger.QueueGoalClear(100101, 4, 90, "run-b", adopted: false));
        Assert.AreEqual(2, ledger.PendingGoalClears.Count);
    }

    [TestMethod]
    public void RecordQualifiedClearCountsDistinctActorsAndRepeatedRuns()
    {
        var ledger = NewLedger();

        Assert.IsTrue(ledger.RecordQualifiedClear(100101, "run-a", adopted: false));
        Assert.AreEqual(1, ledger.QualifiedActors.Count);
        Assert.AreEqual(1, ledger.QualifiedClears);

        // A repeat clear of the same character is a new run: it counts for
        // total_clears but does not add a distinct actor.
        Assert.IsTrue(ledger.RecordQualifiedClear(100101, "run-b", adopted: false));
        Assert.AreEqual(1, ledger.QualifiedActors.Count);
        Assert.AreEqual(2, ledger.QualifiedClears);

        // Re-evaluating the same run is a no-op.
        Assert.IsFalse(ledger.RecordQualifiedClear(100101, "run-b", adopted: false));
        Assert.AreEqual(2, ledger.QualifiedClears);

        Assert.IsTrue(ledger.RecordQualifiedClear(100201, "run-c", adopted: false));
        Assert.AreEqual(2, ledger.QualifiedActors.Count);
        Assert.AreEqual(3, ledger.QualifiedClears);
    }

    [TestMethod]
    public void AdoptedClearWithoutARunIdIsNotCountedTwice()
    {
        var ledger = NewLedger();

        ledger.RecordQualifiedClear(100101, string.Empty, adopted: true);
        Assert.AreEqual(1, ledger.QualifiedActors.Count);
        Assert.AreEqual(0, ledger.QualifiedClears, "an adopted restore must not count");

        Assert.IsTrue(ledger.RecordQualifiedClear(100101, string.Empty, adopted: false));
        Assert.AreEqual(1, ledger.QualifiedClears);
    }

    [TestMethod]
    public void RemoveGoalClearDropsOneEntry()
    {
        var ledger = NewLedger();
        ledger.QueueGoalClear(100101, 4, 100, "run-a", adopted: false);
        var entry = ledger.PendingGoalClears[0];

        Assert.IsTrue(ledger.RemoveGoalClear(entry));
        Assert.AreEqual(0, ledger.PendingGoalClears.Count);
        Assert.IsFalse(ledger.RemoveGoalClear(entry));
    }

    [TestMethod]
    public void QueueIsBounded()
    {
        var ledger = NewLedger();
        for (var index = 0; index < ApItemLedger.GoalClearQueueCap + 5; index++)
            ledger.QueueGoalClear(100101, 1, 0, $"run-{index}", adopted: false);

        Assert.AreEqual(
            ApItemLedger.GoalClearQueueCap, ledger.PendingGoalClears.Count);
    }

    [TestMethod]
    public void GoalFieldsRoundTripThroughTheLedgerJson()
    {
        var ledger = NewLedger();
        ledger.QueueGoalClear(100201, 4, 75, "run-a", adopted: true);
        ledger.RecordQualifiedClear(100201, "run-a", adopted: true);

        Assert.IsTrue(
            ApItemLedger.TryParse(ledger.Serialize(), out var parsed, out var error),
            error);
        Assert.AreEqual(1, parsed.QualifiedActors.Count);
        Assert.AreEqual(100201, parsed.QualifiedActors[0]);
        Assert.AreEqual(1, parsed.QualifiedClears);
        Assert.AreEqual("run-a", parsed.LastGoalRun);
        Assert.AreEqual(1, parsed.PendingGoalClears.Count);
        Assert.AreEqual(75, parsed.PendingGoalClears[0].Heat);
        Assert.IsTrue(parsed.PendingGoalClears[0].Adopted);
    }

    [TestMethod]
    public void DescribeIncludesTheGoalState()
    {
        var ledger = NewLedger();
        ledger.QueueGoalClear(100101, 4, 100, "run-a", adopted: false);
        ledger.RecordQualifiedClear(100101, "run-a", adopted: false);

        var text = ledger.Describe();
        StringAssert.Contains(text, "qualified=1/1");
        StringAssert.Contains(text, "goalQueue=1");
    }
}
