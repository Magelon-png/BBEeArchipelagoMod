using BbEeArchipelagoMod.UI;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace BbEeArchipelagoMod.Tests;

[TestClass]
public sealed class ApChatLogTests
{
    private static ApChatEntry Line(string text)
        => new("12:00", ApChatEntryKind.Chat, "Player", text);

    [TestMethod]
    public void TranscriptIsCappedAtItsMaximum()
    {
        var log = new ApChatLog(50);
        for (var index = 0; index < 80; index++)
            log.Add(Line("line " + index));

        Assert.AreEqual(50, log.Count);
        var visible = log.Visible(3);
        Assert.AreEqual("line 77", visible[0].Text);
        Assert.AreEqual("line 79", visible[2].Text);
    }

    [TestMethod]
    public void FollowShowsTheNewestRows()
    {
        var log = new ApChatLog();
        for (var index = 0; index < 20; index++)
            log.Add(Line("line " + index));

        Assert.IsTrue(log.Follow);
        Assert.IsFalse(log.HasNewMessagesBelow);

        var visible = log.Visible(5);
        Assert.AreEqual(5, visible.Count);
        Assert.AreEqual("line 19", visible[4].Text);
    }

    [TestMethod]
    public void ScrollingUpLeavesFollowAndShowsTheHint()
    {
        var log = new ApChatLog();
        for (var index = 0; index < 20; index++)
            log.Add(Line("line " + index));

        log.ScrollOlder(5);

        Assert.IsFalse(log.Follow);
        Assert.IsTrue(log.HasNewMessagesBelow);
        Assert.AreEqual(5, log.Offset);

        var visible = log.Visible(5);
        Assert.AreEqual("line 14", visible[4].Text);
    }

    [TestMethod]
    public void NewLinesWhileScrolledKeepTheWindowStable()
    {
        var log = new ApChatLog();
        for (var index = 0; index < 10; index++)
            log.Add(Line("line " + index));

        log.ScrollOlder(2);
        var before = log.Visible(3);
        Assert.AreEqual("line 7", before[2].Text);

        log.Add(Line("line 10"));

        var after = log.Visible(3);
        Assert.AreEqual("line 7", after[2].Text);
        Assert.AreEqual(3, log.Offset);
    }

    [TestMethod]
    public void FollowLatestReturnsToTheBottom()
    {
        var log = new ApChatLog();
        for (var index = 0; index < 10; index++)
            log.Add(Line("line " + index));

        log.ScrollOlder(4);
        log.FollowLatest();

        Assert.IsTrue(log.Follow);
        Assert.AreEqual(0, log.Offset);
        Assert.IsFalse(log.HasNewMessagesBelow);
    }

    [TestMethod]
    public void OwnEchoWithinTheWindowIsConsumedOnce()
    {
        var log = new ApChatLog();
        log.RecordLocal("!hint Noel", 100.0);

        Assert.IsTrue(log.TryConsumeEcho(senderSlot: 3, ownSlot: 3, text: "!hint Noel", now: 101.0));
        Assert.IsFalse(log.TryConsumeEcho(senderSlot: 3, ownSlot: 3, text: "!hint Noel", now: 101.0));
    }

    [TestMethod]
    public void EchoFromAnotherSlotOrOutsideTheWindowIsNotConsumed()
    {
        var log = new ApChatLog();
        log.RecordLocal("hello", 100.0);

        Assert.IsFalse(log.TryConsumeEcho(senderSlot: 4, ownSlot: 3, text: "hello", now: 101.0));
        Assert.IsFalse(log.TryConsumeEcho(senderSlot: 3, ownSlot: 3, text: "hello", now: 106.0));
        Assert.IsFalse(log.TryConsumeEcho(senderSlot: -1, ownSlot: 3, text: "hello", now: 101.0));
    }

    [TestMethod]
    public void ClearResetsTheTranscriptAndFollowState()
    {
        var log = new ApChatLog();
        log.Add(Line("hello"));
        log.ScrollOlder(1);
        log.RecordLocal("hello", 100.0);

        log.Clear();

        Assert.AreEqual(0, log.Count);
        Assert.IsTrue(log.Follow);
        Assert.AreEqual(0, log.Offset);
        Assert.IsFalse(log.TryConsumeEcho(senderSlot: 3, ownSlot: 3, text: "hello", now: 101.0));
    }

    [TestMethod]
    public void MaximumLineCountIsClamped()
    {
        var log = new ApChatLog(1);
        Assert.AreEqual(ApChatLog.MinMaxLines, log.MaxLines);

        log.SetMaxLines(5000);
        Assert.AreEqual(ApChatLog.MaxMaxLines, log.MaxLines);
    }
}
