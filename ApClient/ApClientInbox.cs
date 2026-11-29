using System.Collections.Generic;
using Archipelago.MultiClient.Net;

namespace BbEeArchipelagoMod.Client;

/// <summary>Kinds of work that may cross from a socket/worker thread to the Unity pump.</summary>
internal enum ApInboxKind
{
    Packet,
    ConnectSuccess,
    ConnectFailure,
    SendFailed,
    SocketOpened,
    SocketClosed,
    SocketError,
    DeathLink,
    PrintJson,
    Hints,
    ServerChecks
}

/// <summary>
/// One copied unit of work. Socket callbacks must only build these values and
/// enqueue them; they must never touch Unity, the save, the JS runtime or the item
/// ledger (discovery 22 §4.2).
/// </summary>
internal readonly struct ApInboxEntry
{
    public ApInboxEntry(ApInboxKind kind, long generation, object? payload)
    {
        Kind = kind;
        Generation = generation;
        Payload = payload;
    }

    public ApInboxKind Kind { get; }
    public long Generation { get; }
    public object? Payload { get; }
}

/// <summary>One item from a <c>ReceivedItemsPacket</c>, copied off the packet object.</summary>
internal readonly struct ApItemData
{
    public ApItemData(long itemId, long locationId, int playerId, int flags)
    {
        ItemId = itemId;
        LocationId = locationId;
        PlayerId = playerId;
        Flags = flags;
    }

    public long ItemId { get; }
    public long LocationId { get; }
    public int PlayerId { get; }
    public int Flags { get; }
}

internal sealed class ApConnectedData
{
    public ApConnectedData(
        int team,
        int slot,
        long[] checkedLocations,
        long[] missingLocations,
        Dictionary<string, object>? slotData)
    {
        Team = team;
        Slot = slot;
        CheckedLocations = checkedLocations;
        MissingLocations = missingLocations;
        SlotData = slotData;
    }

    public int Team { get; }
    public int Slot { get; }
    public long[] CheckedLocations { get; }
    public long[] MissingLocations { get; }
    public Dictionary<string, object>? SlotData { get; }
}

internal sealed class ApReceivedItemsData
{
    public ApReceivedItemsData(int index, ApItemData[] items)
    {
        Index = index;
        Items = items;
    }

    public int Index { get; }
    public ApItemData[] Items { get; }
}

internal sealed class ApPrintJsonData
{
    public ApPrintJsonData(ApServerMessage message)
    {
        Message = message;
    }

    public ApPrintJsonData(string text, string? kind)
        : this(ApServerMessage.Unknown(text, kind))
    {
    }

    public ApServerMessage Message { get; }
}

/// <summary>One hint copied off the library model on the socket/task thread (#102).</summary>
internal readonly struct ApHintData
{
    public ApHintData(
        long itemId,
        long locationId,
        int receivingPlayerSlot,
        int findingPlayerSlot,
        int status,
        bool found,
        int flags)
    {
        ItemId = itemId;
        LocationId = locationId;
        ReceivingPlayerSlot = receivingPlayerSlot;
        FindingPlayerSlot = findingPlayerSlot;
        Status = status;
        Found = found;
        Flags = flags;
    }

    public long ItemId { get; }
    public long LocationId { get; }
    public int ReceivingPlayerSlot { get; }
    public int FindingPlayerSlot { get; }
    public int Status { get; }
    public bool Found { get; }
    public int Flags { get; }
}

internal sealed class ApHintsData
{
    public ApHintsData(ApHintData[] hints)
    {
        Hints = hints ?? System.Array.Empty<ApHintData>();
    }

    public ApHintData[] Hints { get; }
}

internal sealed class ApDeathLinkData
{
    public ApDeathLinkData(string source, string? cause)
    {
        Source = source;
        Cause = cause;
    }

    public string Source { get; }
    public string? Cause { get; }
}

/// <summary>
/// A socket/parse error copied from the library callback. <see cref="Fatal"/> marks an
/// error that means the connection is gone; a JSON/parse error keeps the session.
/// </summary>
internal sealed class ApSocketErrorData
{
    public ApSocketErrorData(string exceptionType, string message, bool fatal)
    {
        ExceptionType = exceptionType;
        Message = message;
        Fatal = fatal;
    }

    public string ExceptionType { get; }
    public string Message { get; }
    public bool Fatal { get; }
}

/// <summary>The session result of a successful login, handed to the pump.</summary>
internal sealed class ApConnectSuccess
{
    public ApConnectSuccess(
        ArchipelagoSession session,
        ApSessionIdentity identity,
        long[] checkedLocations,
        long[] missingLocations,
        Dictionary<string, object>? slotData)
    {
        Session = session;
        Identity = identity;
        CheckedLocations = checkedLocations;
        MissingLocations = missingLocations;
        SlotData = slotData;
    }

    public ArchipelagoSession Session { get; }
    public ApSessionIdentity Identity { get; }
    public long[] CheckedLocations { get; }
    public long[] MissingLocations { get; }

    /// <summary>Raw login <c>slot_data</c>; #73 owns its semantics and validation.</summary>
    public Dictionary<string, object>? SlotData { get; }
}

/// <summary>A failed login with its terminal/transient classification.</summary>
internal sealed class ApConnectFailure
{
    public ApConnectFailure(string reason, bool terminal)
    {
        Reason = reason;
        Terminal = terminal;
    }

    public string Reason { get; }
    public bool Terminal { get; }
}
