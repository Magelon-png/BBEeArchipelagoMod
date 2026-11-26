using System;
using System.Collections.Generic;
using System.Text.Json;
using Archipelago.MultiClient.Net.Colors;
using Archipelago.MultiClient.Net.Helpers;
using Archipelago.MultiClient.Net.MessageLog.Messages;
using Archipelago.MultiClient.Net.MessageLog.Parts;

namespace BbEeArchipelagoMod.Client;

/// <summary>Transport-neutral kind of one server message (#101).</summary>
public enum ApServerMessageKind
{
    Chat,
    ServerChat,
    CommandResult,
    AdminCommandResult,
    Hint,
    Tutorial,
    ItemSend,
    ItemCheat,
    Join,
    Leave,
    Release,
    Collect,
    Goal,
    Countdown,
    TagsChanged,
    Unknown
}

/// <summary>One ordered piece of a server message (#101).</summary>
public sealed class ApMessageSpan
{
    public ApMessageSpan(string text, ApMessageColor color, bool bold = false, bool underline = false, bool background = false)
    {
        Text = text ?? string.Empty;
        Color = color;
        Bold = bold;
        Underline = underline;
        Background = background;
    }

    public string Text { get; }
    public ApMessageColor Color { get; }
    public bool Bold { get; }
    public bool Underline { get; }
    public bool Background { get; }
}

/// <summary>
/// Transport-neutral server message published on <c>ApEventType.PrintJson</c> (#101).
/// It is built on the socket thread from the library's typed
/// <c>MessageLog.OnMessageReceived</c> log messages and only copies strings, ids and
/// enums; no Unity, save or JS access happens there. The UI parses it back from the
/// event JSON so the bus contract stays a serialized payload.
/// </summary>
public sealed class ApServerMessage
{
    public ApServerMessage(
        ApServerMessageKind kind,
        string kindRaw,
        string text,
        string message,
        string sender,
        int senderSlot,
        string itemName,
        long itemId,
        string locationName,
        long locationId,
        bool? found,
        IReadOnlyList<ApMessageSpan> spans)
    {
        Kind = kind;
        KindRaw = kindRaw ?? string.Empty;
        Text = text ?? string.Empty;
        Message = string.IsNullOrEmpty(message) ? Text : message;
        Sender = sender ?? string.Empty;
        SenderSlot = senderSlot;
        ItemName = itemName ?? string.Empty;
        ItemId = itemId;
        LocationName = locationName ?? string.Empty;
        LocationId = locationId;
        Found = found;
        Spans = spans ?? Array.Empty<ApMessageSpan>();
    }

    public ApServerMessageKind Kind { get; }

    /// <summary>The AP message-type name kept for #88 diagnostics compatibility.</summary>
    public string KindRaw { get; }

    /// <summary>The full sentence (all parts concatenated).</summary>
    public string Text { get; }

    /// <summary>For chat kinds, the message body without the sender prefix.</summary>
    public string Message { get; }

    /// <summary>The player the message is about (chat sender, item sender, join/leave player).</summary>
    public string Sender { get; }
    public int SenderSlot { get; }
    public string ItemName { get; }
    public long ItemId { get; }
    public string LocationName { get; }
    public long LocationId { get; }
    public bool? Found { get; }
    public IReadOnlyList<ApMessageSpan> Spans { get; }

    /// <summary>
    /// Builds the DTO from the library's typed log message. Called on the socket/worker
    /// thread by <c>MessageLog.OnMessageReceived</c>; it reads plain values only.
    /// </summary>
    public static ApServerMessage FromLogMessage(LogMessage message)
    {
        if (message == null)
            return Unknown(string.Empty, null);

        var rawKind = message.GetType().Name;
        if (rawKind.EndsWith("LogMessage", StringComparison.Ordinal))
            rawKind = rawKind[..^"LogMessage".Length];

        var text = message.ToString() ?? string.Empty;
        var messageBody = text;
        var sender = string.Empty;
        var senderSlot = -1;
        var itemName = string.Empty;
        long itemId = -1;
        var locationName = string.Empty;
        long locationId = -1;
        bool? found = null;

        foreach (var part in message.Parts ?? Array.Empty<MessagePart>())
        {
            switch (part)
            {
                case ItemMessagePart item when itemId < 0:
                    itemId = item.ItemId;
                    itemName = item.Text ?? string.Empty;
                    break;
                case LocationMessagePart location when locationId < 0:
                    locationId = location.LocationId;
                    locationName = location.Text ?? string.Empty;
                    break;
            }
        }

        switch (message)
        {
            case ChatLogMessage chat:
                messageBody = chat.Message ?? text;
                sender = chat.Player?.Name ?? string.Empty;
                senderSlot = chat.Player?.Slot ?? -1;
                break;
            case ServerChatLogMessage serverChat:
                messageBody = serverChat.Message ?? text;
                break;
            case HintItemSendLogMessage hint:
                found = hint.IsFound;
                sender = hint.Sender?.Name ?? string.Empty;
                senderSlot = hint.Sender?.Slot ?? -1;
                break;
            case ItemCheatLogMessage itemCheat:
                sender = itemCheat.Receiver?.Name ?? string.Empty;
                senderSlot = itemCheat.Receiver?.Slot ?? -1;
                if (itemId < 0 && itemCheat.Item != null)
                {
                    itemId = itemCheat.Item.ItemId;
                    locationId = itemCheat.Item.LocationId;
                }
                break;
            case ItemSendLogMessage itemSend:
                sender = itemSend.Sender?.Name ?? string.Empty;
                senderSlot = itemSend.Sender?.Slot ?? -1;
                if (itemId < 0 && itemSend.Item != null)
                {
                    itemId = itemSend.Item.ItemId;
                    locationId = itemSend.Item.LocationId;
                }
                break;
            case PlayerSpecificLogMessage player:
                sender = player.Player?.Name ?? string.Empty;
                senderSlot = player.Player?.Slot ?? -1;
                break;
        }

        var spans = new List<ApMessageSpan>(message.Parts?.Length ?? 0);
        foreach (var part in message.Parts ?? Array.Empty<MessagePart>())
        {
            spans.Add(new ApMessageSpan(
                part.Text ?? string.Empty,
                MapColor(part.PaletteColor),
                background: part.IsBackgroundColor));
        }

        return new ApServerMessage(
            MapKind(rawKind),
            rawKind,
            text,
            messageBody,
            sender,
            senderSlot,
            itemName,
            itemId,
            locationName,
            locationId,
            found,
            spans);
    }

    /// <summary>Fallback DTO for the raw packet capture when the message-log helper is unavailable.</summary>
    public static ApServerMessage Unknown(string text, string? rawKind)
        => new(
            MapKind(rawKind),
            rawKind ?? string.Empty,
            text ?? string.Empty,
            text ?? string.Empty,
            string.Empty,
            -1,
            string.Empty,
            -1,
            string.Empty,
            -1,
            null,
            Array.Empty<ApMessageSpan>());

    /// <summary>Parses the DTO back from the event-bus JSON payload (Unity main thread).</summary>
    public static bool TryParse(JsonElement root, out ApServerMessage message)
    {
        message = Unknown(string.Empty, null);
        if (root.ValueKind != JsonValueKind.Object)
            return false;

        var kindRaw = GetString(root, "kindRaw") ?? GetString(root, "kind") ?? string.Empty;
        var kind = kindRaw.Length > 0 && Enum.TryParse<ApServerMessageKind>(kindRaw, true, out var parsed)
            ? parsed
            : MapKind(kindRaw);

        var spans = new List<ApMessageSpan>();
        if (root.TryGetProperty("spans", out var spanArray) && spanArray.ValueKind == JsonValueKind.Array)
        {
            foreach (var span in spanArray.EnumerateArray())
            {
                if (span.ValueKind != JsonValueKind.Object)
                    continue;

                var colorText = GetString(span, "color");
                var color = colorText != null && Enum.TryParse<ApMessageColor>(colorText, true, out var parsedColor)
                    ? parsedColor
                    : ApMessageColor.Default;

                spans.Add(new ApMessageSpan(
                    GetString(span, "text") ?? string.Empty,
                    color,
                    GetBool(span, "bold") == true,
                    GetBool(span, "underline") == true,
                    GetBool(span, "background") == true));
            }
        }

        message = new ApServerMessage(
            kind,
            kindRaw,
            GetString(root, "text") ?? string.Empty,
            GetString(root, "message") ?? string.Empty,
            GetString(root, "sender") ?? string.Empty,
            GetInt(root, "senderSlot") ?? -1,
            GetString(root, "item") ?? string.Empty,
            GetLong(root, "itemId") ?? -1,
            GetString(root, "location") ?? string.Empty,
            GetLong(root, "locationId") ?? -1,
            GetBool(root, "found"),
            spans);

        return true;
    }

    /// <summary>Payload fields for <c>ApClient.Publish</c>; keeps <c>kind</c>/<c>text</c> for #88.</summary>
    public IReadOnlyList<KeyValuePair<string, object?>> ToFields()
    {
        var spans = new List<Dictionary<string, object?>>(Spans.Count);
        foreach (var span in Spans)
        {
            spans.Add(new Dictionary<string, object?>(StringComparer.Ordinal)
            {
                ["text"] = span.Text,
                ["color"] = span.Color.ToString(),
                ["bold"] = span.Bold,
                ["underline"] = span.Underline,
                ["background"] = span.Background
            });
        }

        return new List<KeyValuePair<string, object?>>(12)
        {
            new("kind", Kind.ToString()),
            new("kindRaw", KindRaw),
            new("text", Text),
            new("message", Message),
            new("sender", Sender),
            new("senderSlot", SenderSlot),
            new("item", ItemName),
            new("itemId", ItemId),
            new("location", LocationName),
            new("locationId", LocationId),
            new("found", Found),
            new("spans", spans)
        };
    }

    private static ApServerMessageKind MapKind(string? rawKind)
        => (rawKind ?? string.Empty) switch
        {
            "Chat" => ApServerMessageKind.Chat,
            "ServerChat" => ApServerMessageKind.ServerChat,
            "CommandResult" => ApServerMessageKind.CommandResult,
            "AdminCommandResult" => ApServerMessageKind.AdminCommandResult,
            "Hint" => ApServerMessageKind.Hint,
            "HintItemSend" => ApServerMessageKind.Hint,
            "Tutorial" => ApServerMessageKind.Tutorial,
            "ItemSend" => ApServerMessageKind.ItemSend,
            "ItemCheat" => ApServerMessageKind.ItemCheat,
            "Join" => ApServerMessageKind.Join,
            "Leave" => ApServerMessageKind.Leave,
            "Release" => ApServerMessageKind.Release,
            "Collect" => ApServerMessageKind.Collect,
            "Goal" => ApServerMessageKind.Goal,
            "Countdown" => ApServerMessageKind.Countdown,
            "TagsChanged" => ApServerMessageKind.TagsChanged,
            _ => ApServerMessageKind.Unknown
        };

    private static ApMessageColor MapColor(PaletteColor? color)
        => color switch
        {
            PaletteColor.White => ApMessageColor.White,
            PaletteColor.Black => ApMessageColor.Black,
            PaletteColor.Red => ApMessageColor.Red,
            PaletteColor.Green => ApMessageColor.Green,
            PaletteColor.Blue => ApMessageColor.Blue,
            PaletteColor.Cyan => ApMessageColor.Cyan,
            PaletteColor.Magenta => ApMessageColor.Magenta,
            PaletteColor.Yellow => ApMessageColor.Yellow,
            PaletteColor.SlateBlue => ApMessageColor.SlateBlue,
            PaletteColor.Salmon => ApMessageColor.Salmon,
            PaletteColor.Plum => ApMessageColor.Plum,
            _ => ApMessageColor.Default
        };

    private static string? GetString(JsonElement root, string property)
        => root.TryGetProperty(property, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;

    private static int? GetInt(JsonElement root, string property)
        => root.TryGetProperty(property, out var value) && value.TryGetInt32(out var number)
            ? number
            : null;

    private static long? GetLong(JsonElement root, string property)
    {
        if (!root.TryGetProperty(property, out var value))
            return null;

        if (value.ValueKind == JsonValueKind.Number && value.TryGetInt64(out var number))
            return number;

        return null;
    }

    private static bool? GetBool(JsonElement root, string property)
    {
        if (!root.TryGetProperty(property, out var value))
            return null;

        return value.ValueKind switch
        {
            JsonValueKind.True => true,
            JsonValueKind.False => false,
            _ => null
        };
    }
}
