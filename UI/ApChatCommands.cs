using System;
using System.Collections.Generic;
using System.Linq;

namespace BbEeArchipelagoMod.UI;

/// <summary>What the chat panel must do with one parsed input line (#103).</summary>
public enum ApChatActionKind
{
    /// <summary>Send a <c>!command</c> line verbatim to the server.</summary>
    SendServer,

    /// <summary>Send a plain chat line.</summary>
    SendChat,

    /// <summary>Render a local reply only; nothing goes on the wire.</summary>
    Local,

    /// <summary>Use <c>IApClient.Reconnect()</c>.</summary>
    Reconnect,

    /// <summary>Use <c>IApClient.Disconnect()</c>.</summary>
    Disconnect,

    /// <summary>Clear the transcript locally.</summary>
    Clear,

    /// <summary>Refuse locally; nothing is sent and no server line is produced.</summary>
    Refuse
}

/// <summary>One parsed chat input line. Pure data, no UnityEngine types.</summary>
public sealed class ApChatAction
{
    private ApChatAction(
        ApChatActionKind kind,
        string rawLine,
        string command,
        string argument,
        string serverLine,
        string chatText,
        string localKey)
    {
        Kind = kind;
        RawLine = rawLine ?? string.Empty;
        Command = command ?? string.Empty;
        Argument = argument ?? string.Empty;
        ServerLine = serverLine ?? string.Empty;
        ChatText = chatText ?? string.Empty;
        LocalKey = localKey ?? string.Empty;
    }

    public ApChatActionKind Kind { get; }
    public string RawLine { get; }
    public string Command { get; }
    public string Argument { get; }
    public string ServerLine { get; }
    public string ChatText { get; }

    /// <summary>UI string key for a local reply/refusal line.</summary>
    public string LocalKey { get; }

    public bool IsRefusal => Kind == ApChatActionKind.Refuse;

    internal static ApChatAction SendServer(string raw, string command, string argument, string serverLine, string localKey = "")
        => new(ApChatActionKind.SendServer, raw, command, argument, serverLine, string.Empty, localKey);

    internal static ApChatAction SendChat(string raw, string text)
        => new(ApChatActionKind.SendChat, raw, string.Empty, string.Empty, string.Empty, text, string.Empty);

    internal static ApChatAction Local(string raw, string localKey, string command = "")
        => new(ApChatActionKind.Local, raw, command, string.Empty, string.Empty, string.Empty, localKey);

    internal static ApChatAction Simple(ApChatActionKind kind, string raw, string localKey)
        => new(kind, raw, string.Empty, string.Empty, string.Empty, string.Empty, localKey);

    internal static ApChatAction Refuse(string raw, string localKey, string command = "")
        => new(ApChatActionKind.Refuse, raw, command, string.Empty, string.Empty, string.Empty, localKey);
}

/// <summary>
/// The local slash-command layer (#103). AP 0.6.8 uses <c>!</c> for server commands
/// (<c>ClientMessageProcessor</c>) and <c>/</c> for the desktop client's local
/// commands (<c>CommonClient.ClientCommandProcessor</c>), so <c>/help</c> sent verbatim
/// would just be chat. This parser maps a supported <c>/cmd</c> to the equivalent
/// server <c>!cmd</c>, keeps player text and <c>!</c> lines verbatim, and refuses an
/// unknown <c>/cmd</c> locally instead of spamming the room.
/// </summary>
public static class ApChatCommands
{
    public const int MaxLength = 255;

    private static readonly string[] LocalSlashCommands =
    {
        "alias",
        "checked",
        "clear",
        "collect",
        "connect",
        "countdown",
        "disconnect",
        "help",
        "hint",
        "hint_location",
        "missing",
        "players",
        "release",
        "remaining",
        "status"
    };

    private static readonly string[] ServerCommands =
    {
        "alias",
        "checked",
        "collect",
        "countdown",
        "help",
        "hint",
        "hint_location",
        "missing",
        "players",
        "release",
        "remaining",
        "status"
    };

    /// <summary>Command names (without the prefix) used by Tab completion.</summary>
    public static IReadOnlyList<string> SlashCommands => LocalSlashCommands;

    public static IReadOnlyList<string> ServerCommandNames => ServerCommands;

    /// <summary>Parses one input line into a discriminated action.</summary>
    public static ApChatAction Parse(string? line)
    {
        var raw = line ?? string.Empty;
        var trimmed = raw.Trim();

        if (trimmed.Length == 0)
            return ApChatAction.Refuse(raw, "chat.local.empty");

        if (trimmed.Length > MaxLength)
            return ApChatAction.Refuse(raw, "chat.local.too_long");

        foreach (var character in trimmed)
        {
            if (char.IsControl(character))
                return ApChatAction.Refuse(raw, "chat.local.control");
        }

        if (trimmed[0] == '!')
            return ParseServerLine(raw, trimmed);

        if (trimmed[0] == '/')
            return ParseSlashLine(raw, trimmed);

        return ApChatAction.SendChat(raw, trimmed);
    }

    /// <summary>
    /// Completes the command token of <c>/</c> or <c>!</c> input. Returns null when the
    /// line has no command prefix, already has an argument, or matches nothing.
    /// <paramref name="cycle"/> walks the matches so repeated Tab presses rotate.
    /// </summary>
    public static string? Complete(string? line, int cycle)
    {
        var text = line ?? string.Empty;
        if (text.Length == 0)
            return null;

        var prefix = text[0];
        if (prefix != '/' && prefix != '!')
            return null;

        if (text.IndexOf(' ') >= 0)
            return null;

        var names = prefix == '/' ? LocalSlashCommands : ServerCommands;
        var token = text[1..];
        var matches = names
            .Where(name => name.StartsWith(token, StringComparison.OrdinalIgnoreCase))
            .OrderBy(name => name, StringComparer.OrdinalIgnoreCase)
            .ToList();

        if (matches.Count == 0)
            return null;

        var index = ((cycle % matches.Count) + matches.Count) % matches.Count;
        return prefix + matches[index];
    }

    private static ApChatAction ParseServerLine(string raw, string trimmed)
    {
        var (command, argument) = SplitCommand(trimmed);
        var name = command.Length > 0 ? command[1..] : string.Empty;

        if (string.Equals(name, "admin", StringComparison.OrdinalIgnoreCase))
            return ApChatAction.Refuse(raw, "chat.local.admin_refused", name);

        return ApChatAction.SendServer(raw, name, argument, trimmed);
    }

    private static ApChatAction ParseSlashLine(string raw, string trimmed)
    {
        var (command, argument) = SplitCommand(trimmed);
        var name = command.Length > 0 ? command[1..].ToLowerInvariant() : string.Empty;

        switch (name)
        {
            case "help":
                // A local header plus the authoritative server help; one send.
                return ApChatAction.SendServer(raw, name, argument, "!help", "chat.local.help");

            case "players":
            case "status":
            case "release":
            case "collect":
            case "countdown":
            case "remaining":
            case "missing":
            case "checked":
            case "alias":
            case "hint":
            case "hint_location":
                return ApChatAction.SendServer(
                    raw,
                    name,
                    argument,
                    argument.Length == 0 ? "!" + name : "!" + name + " " + argument);

            case "connect":
                return ApChatAction.Simple(ApChatActionKind.Reconnect, raw, "chat.local.connecting");

            case "disconnect":
                return ApChatAction.Simple(ApChatActionKind.Disconnect, raw, "chat.local.disconnecting");

            case "clear":
                return ApChatAction.Simple(ApChatActionKind.Clear, raw, "chat.local.cleared");

            case "admin":
                return ApChatAction.Refuse(raw, "chat.local.admin_refused", name);

            default:
                return ApChatAction.Refuse(raw, "chat.local.unknown", name);
        }
    }

    private static (string Command, string Argument) SplitCommand(string trimmed)
    {
        var separator = trimmed.IndexOf(' ');
        if (separator < 0)
            return (trimmed, string.Empty);

        return (trimmed[..separator], trimmed[(separator + 1)..].Trim());
    }
}
