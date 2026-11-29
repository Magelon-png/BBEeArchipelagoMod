using System;
using System.Linq;
using BbEeArchipelagoMod.Client;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace BbEeArchipelagoMod.Tests;

[TestClass]
public sealed class DriftTests
{
    [TestCleanup]
    public void Cleanup() => ApDrift.Reset();

    [TestMethod]
    public void UnknownServerLocationsAreReported()
    {
        var slot = TestFixtures.ParseFixture();
        var report = ApDrift.Compare(slot, new[] { 9999999L, 6300001L }, Array.Empty<long>());

        Assert.IsTrue(report.HasUnknownServerLocations);
        CollectionAssert.AreEqual(new[] { 9999999L }, report.UnknownServerLocations.ToArray());
        Assert.AreEqual(2, report.ServerLocationCount);
        Assert.AreEqual(356, report.DeclaredLocationCount);
    }

    [TestMethod]
    public void DeclaredLocationsAbsentFromServerAreReported()
    {
        var slot = TestFixtures.ParseFixture();
        var placed = slot.LocationIds.Keys.First();
        var absent = slot.LocationIds.Keys.Last();
        var report = ApDrift.Compare(slot, new[] { placed }, Array.Empty<long>());

        Assert.AreEqual(0, report.UnknownServerLocations.Count);
        Assert.IsTrue(report.DeclaredLocationsAbsentFromServer.Contains(absent));
        Assert.AreEqual(355, report.DeclaredLocationsAbsentFromServer.Count);
    }

    [TestMethod]
    public void UnhandledLocationsCountEveryDeclaredKey()
    {
        var slot = TestFixtures.ParseFixture();
        var report = ApDrift.Compare(slot, Array.Empty<long>(), Array.Empty<long>());

        Assert.AreEqual(356, report.UnhandledCount);
    }

    [TestMethod]
    public void HandledLocationsRemoveTheUnhandledCount()
    {
        var slot = TestFixtures.ParseFixture();
        var report = ApDrift.Compare(slot, Array.Empty<long>(), Array.Empty<long>(), slot.LocationIds.Values);

        Assert.AreEqual(0, report.UnhandledCount);
    }

    [TestMethod]
    public void UnmappedItemIsRecordedOnceAndCounted()
    {
        ApDrift.RecordUnmappedItem(6209999, "Mystery Item", 4);
        ApDrift.RecordUnmappedItem(6209999, "Mystery Item", 9);

        Assert.AreEqual(1, ApDrift.UnmappedItemCount);
        var item = ApDrift.GetUnmappedItems().Single();
        Assert.AreEqual(6209999, item.ItemId);
        Assert.AreEqual("Mystery Item", item.Name);
        Assert.AreEqual(4, item.FirstStreamIndex);
        Assert.AreEqual(2, item.Count);
    }

    [TestMethod]
    public void ResetClearsDriftState()
    {
        ApDrift.RecordUnmappedItem(6209999, "Mystery Item", 0);
        ApDrift.Compare(TestFixtures.ParseFixture(), Array.Empty<long>(), Array.Empty<long>());
        Assert.IsNotNull(ApDrift.Current);

        ApDrift.Reset();

        Assert.AreEqual(0, ApDrift.UnmappedItemCount);
        Assert.IsNull(ApDrift.Current);
    }
}
