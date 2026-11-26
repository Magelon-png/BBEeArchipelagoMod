using System;
using System.Collections.Generic;
using BbEeArchipelagoMod.Items;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace BbEeArchipelagoMod.Tests;

[TestClass]
public sealed class ApLedgerReadResultTests
{
    [TestMethod]
    public void MissingLedgerIsNotCorrupt()
    {
        var result = ApLedgerReadResult.Parse(new[]
        {
            "{\"ok\":true,\"found\":false,\"mirror\":\"ok\"}"
        });

        Assert.AreEqual(ApLedgerReadStatus.Missing, result.Status);
        Assert.AreEqual("ok", result.Mirror);
        Assert.IsFalse(result.IsBlocking);
    }

    [TestMethod]
    public void FoundLedgerIsParsed()
    {
        var ledger = ApItemLedger.Create("seed", 0, 1, "Player", 100101);
        ledger.Characters.Add(100201);
        var payload = "{\"ok\":true,\"found\":true,\"mirror\":\"ok\",\"ledger\":" +
                      ledger.Serialize() + "}";

        var result = ApLedgerReadResult.Parse(new[] { payload });

        Assert.AreEqual(ApLedgerReadStatus.Found, result.Status);
        Assert.IsNotNull(result.Ledger);
        Assert.AreEqual("seed", result.Ledger!.Seed);
        Assert.AreEqual(100201, result.Ledger.Characters[0]);
    }

    [TestMethod]
    public void CorruptFlagBlocks()
    {
        var result = ApLedgerReadResult.Parse(new[]
        {
            "{\"ok\":true,\"found\":true,\"corrupt\":true,\"reason\":\"bad ledger\",\"mirror\":\"ok\"}"
        });

        Assert.AreEqual(ApLedgerReadStatus.Corrupt, result.Status);
        Assert.IsTrue(result.IsBlocking);
        StringAssert.Contains(result.Error, "bad ledger");
    }

    [TestMethod]
    public void FoundWithoutLedgerObjectBlocks()
    {
        var result = ApLedgerReadResult.Parse(new[]
        {
            "{\"ok\":true,\"found\":true,\"mirror\":\"ok\"}"
        });

        Assert.AreEqual(ApLedgerReadStatus.Corrupt, result.Status);
        Assert.IsTrue(result.IsBlocking);
    }

    [TestMethod]
    public void NewerSchemaBlocks()
    {
        const string ledger =
            "{\"schemaVersion\":2,\"seed\":\"s\",\"slotName\":\"n\"," +
            "\"appliedHash\":\"fnv1a64:0000000000000000\"}";
        var result = ApLedgerReadResult.Parse(new[]
        {
            "{\"ok\":true,\"found\":true,\"mirror\":\"ok\",\"ledger\":" + ledger + "}"
        });

        Assert.AreEqual(ApLedgerReadStatus.Corrupt, result.Status);
        StringAssert.Contains(result.Error, "schema");
    }

    [TestMethod]
    public void InvalidJsonRetries()
    {
        var result = ApLedgerReadResult.Parse(new[] { "{not json" });

        Assert.AreEqual(ApLedgerReadStatus.Retry, result.Status);
        Assert.IsFalse(string.IsNullOrEmpty(result.Error));
    }

    [TestMethod]
    public void OkFalseRetries()
    {
        var result = ApLedgerReadResult.Parse(new[]
        {
            "{\"ok\":false,\"reason\":\"no-model-manager\",\"mirror\":\"missing\"}"
        });

        Assert.AreEqual(ApLedgerReadStatus.Retry, result.Status);
        StringAssert.Contains(result.Error, "no-model-manager");
    }

    [TestMethod]
    public void EmptyAnswerRetries()
    {
        var result = ApLedgerReadResult.Parse(Array.Empty<string?>());

        Assert.AreEqual(ApLedgerReadStatus.Retry, result.Status);
    }

    [TestMethod]
    public void MultiEnvironmentUsesTheEnvironmentThatFoundTheLedger()
    {
        var ledger = ApItemLedger.Create("seed", 0, 1, "Player", 100101);
        var result = ApLedgerReadResult.Parse(new[]
        {
            "{\"ok\":false,\"reason\":\"no-model-manager\",\"mirror\":\"missing\"}",
            "{\"ok\":true,\"found\":true,\"mirror\":\"ok\",\"ledger\":" + ledger.Serialize() + "}"
        });

        Assert.AreEqual(ApLedgerReadStatus.Found, result.Status);
        Assert.AreEqual("ok", result.Mirror);
    }

    [TestMethod]
    public void MissingMirrorIsReported()
    {
        var result = ApLedgerReadResult.Parse(new[]
        {
            "{\"ok\":true,\"found\":false,\"mirror\":\"missing\"}"
        });

        Assert.AreEqual(ApLedgerReadStatus.Missing, result.Status);
        Assert.AreEqual("missing", result.Mirror);
    }

    [TestMethod]
    public void FoundLedgerWithMissingMirrorStillReportsTheMirror()
    {
        var ledger = ApItemLedger.Create("seed", 0, 1, "Player", 100101);
        var result = ApLedgerReadResult.Parse(new[]
        {
            "{\"ok\":true,\"found\":true,\"mirror\":\"missing\",\"ledger\":" +
            ledger.Serialize() + "}"
        });

        Assert.AreEqual(ApLedgerReadStatus.Found, result.Status);
        Assert.AreEqual("missing", result.Mirror);
    }

    [TestMethod]
    public void CorruptWinsOverMissingFromAnotherEnvironment()
    {
        var result = ApLedgerReadResult.Parse(new List<string?>
        {
            "{\"ok\":true,\"found\":false,\"mirror\":\"ok\"}",
            "{\"ok\":true,\"found\":true,\"corrupt\":true,\"reason\":\"bad\",\"mirror\":\"ok\"}"
        });

        Assert.AreEqual(ApLedgerReadStatus.Corrupt, result.Status);
        Assert.IsTrue(result.IsBlocking);
    }
}
