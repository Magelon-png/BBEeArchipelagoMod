using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using BbEeArchipelagoMod.Client;
using BbEeArchipelagoMod.Dlc;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Newtonsoft.Json.Linq;

namespace BbEeArchipelagoMod.Tests;

internal static class TestFixtures
{
    public static string Directory => Path.Combine(AppContext.BaseDirectory, "Fixtures");

    public static ApDlcCatalog Dlc { get; } = LoadDlc();

    public static string SlotJson()
        => File.ReadAllText(Path.Combine(Directory, "slot_data.json"));

    public static JObject Slot() => JObject.Parse(SlotJson());

    public static ApSlotData ParseFixture()
        => Parse(Slot(), ApSlotDataContract.InstalledWorldVersion);

    public static ApSlotData ParseFixture(string fileName)
        => Parse(
            JObject.Parse(File.ReadAllText(Path.Combine(Directory, fileName))),
            ApSlotDataContract.InstalledWorldVersion);

    public static ApSlotData Parse(JObject root, ApWorldVersion installed)
    {
        var raw = ToRaw(root);
        Assert.IsTrue(
            ApSlotData.TryParse(raw, Dlc, installed, out var data, out var error, out _),
            error.ToString());
        return data;
    }

    public static bool TryParse(
        JObject root,
        ApWorldVersion installed,
        out ApSlotData data,
        out ApSlotDataError error,
        out string? warning)
        => ApSlotData.TryParse(ToRaw(root), Dlc, installed, out data, out error, out warning);

    public static bool TryParseFixture(
        out ApSlotData data,
        out ApSlotDataError error,
        out string? warning)
        => TryParse(Slot(), ApSlotDataContract.InstalledWorldVersion, out data, out error, out warning);

    public static Dictionary<string, object> ToRaw(JObject root)
        => root.Properties().ToDictionary(property => property.Name, property => (object)property.Value);

    private static ApDlcCatalog LoadDlc()
    {
        var json = File.ReadAllText(Path.Combine(Directory, "dlc.json"));
        Assert.IsTrue(ApDlcCatalog.TryParse(json, out var catalog, out var error), error);
        return catalog;
    }
}
