using System;
using System.IO;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace BbEeArchipelagoMod.Tests;

/// <summary>
/// #176 hardening: the colour grant is a safety boundary. If the DLC/console filter or
/// the owned-colour guard is dropped from the JS, the module silently grants rows that
/// the next login deletes (and may reset the player's selected colour). A string scan
/// cannot prove the filter is correct, but it can prove the guards still exist.
/// </summary>
[TestClass]
public sealed class ApColoursJsContractTests
{
    private static string ColourScript()
        => File.ReadAllText(
            Path.Combine(AppContext.BaseDirectory, "Fixtures", "js", "bbee_colours.js"));

    [TestMethod]
    public void ColourScriptChecksAllFivePlatformDlcIds()
    {
        var text = ColourScript();

        foreach (var field in new[] { "steamDlcId", "wegameDlcId", "nsDlcId", "psDlcId", "tappcDlcId" })
        {
            StringAssert.Contains(text, field,
                $"bbee_colours.js no longer checks {field}; a non-Steam DLC row could be granted");
        }
    }

    [TestMethod]
    public void ColourScriptRejectsDlcRowsButKeepsTheBossRushReward()
    {
        var text = ColourScript();

        StringAssert.Contains(text, "\"DLC_\"");
        StringAssert.Contains(text, "BASE_NOT_INIT");
        StringAssert.Contains(text, "PreOrderReward_Console");
        StringAssert.Contains(text, "NS2Edition_Gift");
    }

    [TestMethod]
    public void ColourScriptOnlyGrantsDurableActorSkinRows()
    {
        var text = ColourScript();

        StringAssert.Contains(text, "skinType === P.ESkinType.ActorSkin");
        StringAssert.Contains(text, "tag === \"BASE\"");
        StringAssert.Contains(text, "tag === \"BASE_NOT_INIT\"");
        StringAssert.Contains(text, "EResourceType.Skin");
    }

    [TestMethod]
    public void ColourScriptKeepsTheOwnedAndIdempotentGuards()
    {
        var text = ColourScript();

        StringAssert.Contains(text, "GetSkinCount",
            "the owned-row guard is the idempotence contract");
        StringAssert.Contains(text, "baseActorPack");
        StringAssert.Contains(text, "player.AddResource");
        StringAssert.Contains(text, "playerProto.Login",
            "the login seam must stay a ModelPlayer.Login postfix");
    }
}
