using System;
using BbEeArchipelagoMod.Items;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace BbEeArchipelagoMod.Tests;

[TestClass]
public sealed class ItemStreamTests
{
    private static ApItemRecord Item(long itemId, long location = 0, int player = 0, int flags = 0)
        => new(itemId, location, player, flags);

    [TestMethod]
    public void IndexZeroReplacesTheStream()
    {
        var stream = new ApItemStream();
        Assert.AreEqual(ApItemStreamUpdate.Replaced, stream.Accept(0, new[] { Item(1), Item(2) }));
        Assert.AreEqual(2, stream.Count);

        Assert.AreEqual(ApItemStreamUpdate.Replaced, stream.Accept(0, new[] { Item(3) }));

        Assert.AreEqual(1, stream.Count);
        Assert.AreEqual(3, stream.Items[0].ItemId);
    }

    [TestMethod]
    public void ContiguousIndexAppendsTheTail()
    {
        var stream = new ApItemStream();
        stream.Accept(0, new[] { Item(1) });

        Assert.AreEqual(ApItemStreamUpdate.Appended, stream.Accept(1, new[] { Item(2) }));
        Assert.AreEqual(ApItemStreamUpdate.Appended, stream.Accept(2, new[] { Item(3), Item(4) }));

        Assert.AreEqual(4, stream.Count);
        Assert.AreEqual(4, stream.Items[3].ItemId);
    }

    [TestMethod]
    public void GapDiscardsThePacket()
    {
        var stream = new ApItemStream();
        stream.Accept(0, new[] { Item(1) });

        Assert.AreEqual(ApItemStreamUpdate.Gap, stream.Accept(3, new[] { Item(4) }));
        Assert.AreEqual(1, stream.Count);
    }

    [TestMethod]
    public void DuplicateOverlapIsIgnored()
    {
        var stream = new ApItemStream();
        stream.Accept(0, new[] { Item(1), Item(2), Item(3) });

        Assert.AreEqual(ApItemStreamUpdate.Overlap, stream.Accept(1, new[] { Item(2), Item(3) }));
        Assert.AreEqual(3, stream.Count);
    }

    [TestMethod]
    public void OverlapThatExtendsTheStreamAppendsOnlyTheTail()
    {
        var stream = new ApItemStream();
        stream.Accept(0, new[] { Item(1), Item(2), Item(3) });

        Assert.AreEqual(
            ApItemStreamUpdate.Appended,
            stream.Accept(1, new[] { Item(2), Item(3), Item(4) }));

        Assert.AreEqual(4, stream.Count);
        Assert.AreEqual(4, stream.Items[3].ItemId);
    }

    [TestMethod]
    public void ChangedOverlapIsAGap()
    {
        var stream = new ApItemStream();
        stream.Accept(0, new[] { Item(1), Item(2), Item(3) });

        Assert.AreEqual(ApItemStreamUpdate.Gap, stream.Accept(1, new[] { Item(99) }));
        Assert.AreEqual(3, stream.Count);
    }

    [TestMethod]
    public void PrefixHashIsStableAndPositionSensitive()
    {
        var stream = new ApItemStream();
        stream.Accept(0, new[] { Item(1, 10, 0, 1), Item(2, 11, 0, 1) });

        var first = stream.PrefixHashText(1);
        var both = stream.PrefixHashText(2);

        Assert.IsTrue(first.StartsWith("fnv1a64:", StringComparison.Ordinal));
        Assert.AreNotEqual(first, both);
        Assert.AreEqual(both, stream.PrefixHashText(2));
        Assert.AreEqual(ApItemHash.EmptyHashText, stream.PrefixHashText(0));
    }

    [TestMethod]
    public void HashTextRoundTrips()
    {
        var text = ApItemHash.Format(0x0123456789abcdefUL);

        Assert.AreEqual("fnv1a64:0123456789abcdef", text);
        Assert.IsTrue(ApItemHash.TryParse(text, out var parsed));
        Assert.AreEqual(0x0123456789abcdefUL, parsed);
        Assert.IsTrue(ApItemHash.Matches(text, parsed));
        Assert.IsFalse(ApItemHash.Matches("not-a-hash", parsed));
    }

    [TestMethod]
    public void ResetClearsTheStreamAndTheHash()
    {
        var stream = new ApItemStream();
        stream.Accept(0, new[] { Item(1) });

        stream.Reset();

        Assert.AreEqual(0, stream.Count);
        Assert.AreEqual(ApItemHash.EmptyHashText, stream.PrefixHashText(0));
    }

    [TestMethod]
    public void SameItemAtDifferentPositionsIsNotDeduplicated()
    {
        var stream = new ApItemStream();
        stream.Accept(0, new[] { Item(1, 10, 0, 1), Item(1, 10, 0, 1) });

        Assert.AreEqual(2, stream.Count);
        Assert.AreNotEqual(stream.PrefixHashText(1), stream.PrefixHashText(2));
    }
}
