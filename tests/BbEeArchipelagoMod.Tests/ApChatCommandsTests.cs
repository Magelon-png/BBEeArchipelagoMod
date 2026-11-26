using BbEeArchipelagoMod.UI;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace BbEeArchipelagoMod.Tests;

[TestClass]
public sealed class ApChatCommandsTests
{
    [TestMethod]
    public void SlashCommandsForwardTheServerBangCommand()
    {
        var action = ApChatCommands.Parse("/release");

        Assert.AreEqual(ApChatActionKind.SendServer, action.Kind);
        Assert.AreEqual("!release", action.ServerLine);
        Assert.AreEqual("release", action.Command);
    }

    [TestMethod]
    public void SlashCommandNamesAreCaseInsensitive()
    {
        var action = ApChatCommands.Parse("/ReLeAsE");

        Assert.AreEqual(ApChatActionKind.SendServer, action.Kind);
        Assert.AreEqual("!release", action.ServerLine);
    }

    [TestMethod]
    public void RawArgumentsKeepTheirSpaces()
    {
        var action = ApChatCommands.Parse("/hint  Character: Ragna the Bloodedge ");

        Assert.AreEqual(ApChatActionKind.SendServer, action.Kind);
        Assert.AreEqual("!hint Character: Ragna the Bloodedge", action.ServerLine);
        Assert.AreEqual("Character: Ragna the Bloodedge", action.Argument);
    }

    [TestMethod]
    public void HintLocationAndFiltersForwardToo()
    {
        Assert.AreEqual("!hint_location Zone 1", ApChatCommands.Parse("/hint_location Zone 1").ServerLine);
        Assert.AreEqual("!missing Zone 1", ApChatCommands.Parse("/missing Zone 1").ServerLine);
        Assert.AreEqual("!status tag", ApChatCommands.Parse("/status tag").ServerLine);
    }

    [TestMethod]
    public void HelpHasALocalHeaderAndOneServerSend()
    {
        var action = ApChatCommands.Parse("/help");

        Assert.AreEqual(ApChatActionKind.SendServer, action.Kind);
        Assert.AreEqual("!help", action.ServerLine);
        Assert.AreEqual("chat.local.help", action.LocalKey);
    }

    [TestMethod]
    public void UnknownSlashCommandIsRefusedLocally()
    {
        var action = ApChatCommands.Parse("/relase");

        Assert.AreEqual(ApChatActionKind.Refuse, action.Kind);
        Assert.AreEqual("chat.local.unknown", action.LocalKey);
        Assert.AreEqual("relase", action.Command);
        Assert.AreEqual(string.Empty, action.ServerLine);
    }

    [TestMethod]
    public void AdminIsRefusedForBothPrefixes()
    {
        var slash = ApChatCommands.Parse("/admin secret");
        var bang = ApChatCommands.Parse("!admin secret");

        Assert.AreEqual(ApChatActionKind.Refuse, slash.Kind);
        Assert.AreEqual("chat.local.admin_refused", slash.LocalKey);
        Assert.AreEqual(string.Empty, slash.ServerLine);

        Assert.AreEqual(ApChatActionKind.Refuse, bang.Kind);
        Assert.AreEqual("chat.local.admin_refused", bang.LocalKey);
        Assert.AreEqual(string.Empty, bang.ServerLine);
        Assert.AreEqual(string.Empty, bang.Argument);
    }

    [TestMethod]
    public void BangCommandsPassThroughVerbatim()
    {
        var action = ApChatCommands.Parse("!hint Character: Noel Vermillion");

        Assert.AreEqual(ApChatActionKind.SendServer, action.Kind);
        Assert.AreEqual("!hint Character: Noel Vermillion", action.ServerLine);
        Assert.AreEqual("hint", action.Command);
    }

    [TestMethod]
    public void PlainTextIsChat()
    {
        var action = ApChatCommands.Parse("  hello room  ");

        Assert.AreEqual(ApChatActionKind.SendChat, action.Kind);
        Assert.AreEqual("hello room", action.ChatText);
    }

    [TestMethod]
    public void EmptyControlAndTooLongInputAreRefused()
    {
        Assert.AreEqual("chat.local.empty", ApChatCommands.Parse("   ").LocalKey);
        Assert.AreEqual("chat.local.control", ApChatCommands.Parse("hello\troom").LocalKey);

        var longLine = new string('a', ApChatCommands.MaxLength + 1);
        Assert.AreEqual("chat.local.too_long", ApChatCommands.Parse(longLine).LocalKey);
        Assert.AreEqual(
            ApChatActionKind.SendChat,
            ApChatCommands.Parse(new string('a', ApChatCommands.MaxLength)).Kind);
    }

    [TestMethod]
    public void ConnectDisconnectAndClearMapToLocalActions()
    {
        Assert.AreEqual(ApChatActionKind.Reconnect, ApChatCommands.Parse("/connect").Kind);
        Assert.AreEqual(ApChatActionKind.Disconnect, ApChatCommands.Parse("/disconnect").Kind);

        var clear = ApChatCommands.Parse("/clear");
        Assert.AreEqual(ApChatActionKind.Clear, clear.Kind);
        Assert.AreEqual("chat.local.cleared", clear.LocalKey);
    }

    [TestMethod]
    public void TabCompletionCyclesMatchingCommandNames()
    {
        Assert.AreEqual("/help", ApChatCommands.Complete("/h", 0));
        Assert.AreEqual("/hint", ApChatCommands.Complete("/h", 1));
        Assert.AreEqual("/hint_location", ApChatCommands.Complete("/hint_l", 0));
        Assert.AreEqual("!help", ApChatCommands.Complete("!h", 0));
        Assert.AreEqual("/players", ApChatCommands.Complete("/p", 0));
    }

    [TestMethod]
    public void TabCompletionStopsAtTheCommandToken()
    {
        Assert.IsNull(ApChatCommands.Complete("/help now", 0));
        Assert.IsNull(ApChatCommands.Complete("hello", 0));
        Assert.IsNull(ApChatCommands.Complete("/zzz", 0));
        Assert.IsNull(ApChatCommands.Complete(string.Empty, 0));
    }

    [TestMethod]
    public void AdminIsNotInTheCompletionList()
    {
        Assert.AreEqual("/alias", ApChatCommands.Complete("/a", 0));
        Assert.IsNull(ApChatCommands.Complete("/admin", 0));
    }
}
