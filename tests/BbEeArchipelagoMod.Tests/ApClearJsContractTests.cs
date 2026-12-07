using System;
using System.IO;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace BbEeArchipelagoMod.Tests;

/// <summary>
/// #149 hardening: the clear module must publish the run-object sequence and the run
/// facts the C# goal path parses. A field dropped from this contract silently disables
/// the poll/event dedupe or the adopted-clear counting without a C# compile error.
/// </summary>
[TestClass]
public sealed class ApClearJsContractTests
{
    private static string ClearScript()
        => File.ReadAllText(
            Path.Combine(AppContext.BaseDirectory, "Fixtures", "bbee_clear.js"));

    [TestMethod]
    public void ClearScriptPublishesTheRunSequenceInTheCompletionAndTheEvent()
    {
        var text = ClearScript();

        StringAssert.Contains(text, "// @version 3");
        StringAssert.Contains(text, "runSeq: seq");
        StringAssert.Contains(text, "runSeq: completion.runSeq");
        StringAssert.Contains(text, "runSeq: state.runSeq");
    }

    [TestMethod]
    public void ClearScriptPublishesTheRestoredClassification()
    {
        var text = ClearScript();

        StringAssert.Contains(text, "__bbeeClearRestored");
        StringAssert.Contains(text, "restored: !!restored");
        StringAssert.Contains(text, "restored: completion.restored");
        StringAssert.Contains(text, "restored: state.restored");
    }

    [TestMethod]
    public void ClearScriptStillPublishesTheAdoptedFlagAndTheGoalFacts()
    {
        var text = ClearScript();

        StringAssert.Contains(text, "adopted: !!adopted");
        StringAssert.Contains(text, "adopted: completion.adopted");
        StringAssert.Contains(text, "heat: completion.heat");
        StringAssert.Contains(text, "runId: completion.runId");
        StringAssert.Contains(text, "source: completion.source");
    }
}
