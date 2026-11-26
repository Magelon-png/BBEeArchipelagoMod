using System;

namespace BbEeArchipelagoMod.Client;

/// <summary>
/// Hint status used by the raw hint packets and by the Hints tab (#102). The values
/// mirror <c>Archipelago.MultiClient.Net.Enums.HintStatus</c> without exposing the
/// library model to the UI or the save layer.
/// </summary>
public enum ApHintStatus
{
    Unspecified,
    NoPriority,
    Avoid,
    Priority,
    Found
}

/// <summary>
/// One transport-neutral hint (#102). The UI never sees
/// <c>Archipelago.MultiClient.Net.Models.Hint</c>, an <c>ItemInfo</c> or a
/// <c>PlayerInfo</c>: only this immutable snapshot with names already resolved on the
/// Unity main thread.
/// </summary>
public sealed class ApHint
{
    public ApHint(
        long itemId,
        string itemName,
        long locationId,
        string locationName,
        int receivingPlayerSlot,
        string receivingPlayerName,
        int findingPlayerSlot,
        string findingPlayerName,
        ApHintStatus status,
        bool found,
        string classification)
    {
        ItemId = itemId;
        ItemName = itemName ?? string.Empty;
        LocationId = locationId;
        LocationName = locationName ?? string.Empty;
        ReceivingPlayerSlot = receivingPlayerSlot;
        ReceivingPlayerName = receivingPlayerName ?? string.Empty;
        FindingPlayerSlot = findingPlayerSlot;
        FindingPlayerName = findingPlayerName ?? string.Empty;
        Status = status;
        Found = found;
        Classification = classification ?? string.Empty;
    }

    public long ItemId { get; }
    public string ItemName { get; }
    public long LocationId { get; }
    public string LocationName { get; }
    public int ReceivingPlayerSlot { get; }
    public string ReceivingPlayerName { get; }
    public int FindingPlayerSlot { get; }
    public string FindingPlayerName { get; }
    public ApHintStatus Status { get; }
    public bool Found { get; }

    /// <summary>Item classification from the hint's item flags (progression/useful/filler/trap).</summary>
    public string Classification { get; }

    public override string ToString()
        => $"item={ItemName} ({ItemId}) location={LocationName} ({LocationId}) " +
           $"for={ReceivingPlayerName} status={Status} found={Found}";
}
