using System.Collections.Generic;
using BbEeArchipelagoMod.Client;
using BbEeArchipelagoMod.UI;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace BbEeArchipelagoMod.Tests;

[TestClass]
public sealed class ApUiLogTests
{
    [TestInitialize]
    public void ResetLog() => ApUiLog.ClearAll();

    [TestMethod]
    public void ReceivedRowsAreKeyedByStreamIndex()
    {
        Assert.IsTrue(ApUiLog.AddReceived("Noel", "Player", ApUiItemType.Progression, index: 3, replay: false));
        Assert.IsFalse(ApUiLog.AddReceived("Noel", "Player", ApUiItemType.Progression, index: 3, replay: true));

        Assert.AreEqual(1, ApUiLog.ReceivedCount);
        Assert.AreEqual("item:3", ApUiLog.Received[0].Key);
        Assert.IsFalse(ApUiLog.Received[0].Replay);
    }

    [TestMethod]
    public void ReplayOnlyRowsAreMarked()
    {
        Assert.IsTrue(ApUiLog.AddReceived("Ragna", string.Empty, ApUiItemType.Useful, index: 0, replay: true));

        Assert.IsTrue(ApUiLog.Received[0].Replay);
        Assert.AreEqual(ApUiItemType.Useful, ApUiLog.Received[0].ItemType);
    }

    [TestMethod]
    public void SentRowsAreKeyedByLocationId()
    {
        Assert.IsTrue(ApUiLog.AddSent("Zone 1 Clear", "Mind Upgrade", 6300001));
        Assert.IsFalse(ApUiLog.AddSent("Zone 1 Clear", "Mind Upgrade", 6300001));

        Assert.AreEqual(1, ApUiLog.SentCount);
        Assert.AreEqual("loc:6300001", ApUiLog.Sent[0].Key);
    }

    [TestMethod]
    public void SentRowsUseTheItemTheServerReportedForTheLocation()
    {
        ApUiLog.NoteItemLocation(6300001, "Mind Upgrade");
        Assert.IsTrue(ApUiLog.AddSent("Zone 1 Clear", string.Empty, 6300001));

        Assert.AreEqual("Mind Upgrade", ApUiLog.Sent[0].Detail);
    }

    [TestMethod]
    public void RowsAreCappedAtTheConfiguredMaximum()
    {
        ApUiLog.Configure(20);
        for (var index = 0; index < 30; index++)
            ApUiLog.AddReceived("Item " + index, "Player", ApUiItemType.Filler, index, replay: false);

        Assert.AreEqual(20, ApUiLog.ReceivedCount);
        Assert.AreEqual("Item 29", ApUiLog.Received[0].Main);
    }

    [TestMethod]
    public void ConfigureClampsTheMaximum()
    {
        ApUiLog.Configure(1);
        Assert.AreEqual(ApUiLog.MinMaxEntries, ApUiLog.MaxEntries);

        ApUiLog.Configure(5000);
        Assert.AreEqual(ApUiLog.MaxMaxEntries, ApUiLog.MaxEntries);
    }

    [TestMethod]
    public void HintsAreReplacedWithoutDuplicatingOnAReconnect()
    {
        var first = new List<ApHintRow>
        {
            new("12:00", "Noel", "Zone 1", "Player", ApHintStatus.Priority, found: false)
        };

        ApUiLog.ClearHints(loading: true);
        Assert.IsTrue(ApUiLog.HintsLoading);

        ApUiLog.SetHints(first);
        Assert.IsFalse(ApUiLog.HintsLoading);
        Assert.AreEqual(1, ApUiLog.HintCount);

        ApUiLog.SetHints(first);
        Assert.AreEqual(1, ApUiLog.HintCount);
    }

    [TestMethod]
    public void EventsKeepTheirSeverityColour()
    {
        ApUiLog.AddEvent("Error", "boom", ApLogEventSeverity.Error);
        ApUiLog.AddEvent("Connection", "ok", ApLogEventSeverity.Success);

        Assert.AreEqual(ApUiLog.SeverityAccent(ApLogEventSeverity.Error), ApUiLog.Events[1].Accent);
        Assert.AreEqual(ApUiLog.SeverityAccent(ApLogEventSeverity.Success), ApUiLog.Events[0].Accent);
    }

    [TestMethod]
    public void ItemAndMessageColoursUseThePocPalette()
    {
        Assert.AreEqual("#C77DFF", ApUiLog.ItemAccent(ApUiItemType.Progression));
        Assert.AreEqual("#40E0E0", ApUiLog.ItemAccent(ApUiItemType.Filler));
        Assert.AreEqual("#FF4D4D", ApUiLog.ItemAccent(ApUiItemType.Trap));
        Assert.AreEqual("#FFD75E", ApUiLog.MessageColor(ApMessageColor.Yellow));
        Assert.AreEqual("#B9C4D4", ApUiLog.MessageColor(ApMessageColor.Default));
    }

    [TestMethod]
    public void ClearAllResetsEveryBufferAndTheDedupeKeys()
    {
        ApUiLog.AddReceived("Noel", "Player", ApUiItemType.Progression, index: 0, replay: false);
        ApUiLog.AddSent("Zone 1", "Noel", 6300001);
        ApUiLog.AddEvent("Connection", "ok", ApLogEventSeverity.Info);
        ApUiLog.SetHints(new List<ApHintRow>());

        ApUiLog.ClearAll();

        Assert.AreEqual(0, ApUiLog.ReceivedCount);
        Assert.AreEqual(0, ApUiLog.SentCount);
        Assert.AreEqual(0, ApUiLog.EventCount);
        Assert.AreEqual(0, ApUiLog.HintCount);

        Assert.IsTrue(ApUiLog.AddReceived("Noel", "Player", ApUiItemType.Progression, index: 0, replay: false));
        Assert.IsTrue(ApUiLog.AddSent("Zone 1", "Noel", 6300001));
    }
}
