using System;
using System.Collections.Generic;
using System.Globalization;
using BbEeArchipelagoMod.Client;

namespace BbEeArchipelagoMod.UI;

/// <summary>Archipelago item classification used for item colours in the mod UI.</summary>
public enum ApUiItemType
{
    Unknown,
    Progression,
    Useful,
    Filler,
    Trap
}

/// <summary>The tabs of the AP log panel (#101/#102).</summary>
public enum ApLogTab
{
    Received,
    Sent,
    ServerEvents,
    Hints
}

/// <summary>Severity/kind used to colour one Server events row.</summary>
public enum ApLogEventSeverity
{
    Info,
    Chat,
    Success,
    Warning,
    Error
}

/// <summary>One immutable row of the log panel. Pure data: no UnityEngine types.</summary>
public sealed class ApLogEntry
{
    public ApLogEntry(
        string time,
        string key,
        string main,
        string detail,
        ApUiItemType itemType = ApUiItemType.Unknown,
        string accent = "",
        string label = "",
        bool replay = false)
    {
        Time = time ?? string.Empty;
        Key = key ?? string.Empty;
        Main = main ?? string.Empty;
        Detail = detail ?? string.Empty;
        ItemType = itemType;
        Accent = accent ?? string.Empty;
        Label = label ?? string.Empty;
        Replay = replay;
    }

    public string Time { get; }
    public string Key { get; }
    public string Main { get; }
    public string Detail { get; }
    public ApUiItemType ItemType { get; }
    public string Accent { get; }
    public string Label { get; }
    public bool Replay { get; }
}

/// <summary>One row of the Hints tab (#102). Pure data.</summary>
public sealed class ApHintRow
{
    public ApHintRow(
        string time,
        string item,
        string location,
        string player,
        ApHintStatus status,
        bool found,
        ApUiItemType itemType = ApUiItemType.Unknown)
    {
        Time = time ?? string.Empty;
        Item = item ?? string.Empty;
        Location = location ?? string.Empty;
        Player = player ?? string.Empty;
        Status = status;
        Found = found;
        ItemType = itemType;
    }

    public string Time { get; }
    public string Item { get; }
    public string Location { get; }
    public string Player { get; }
    public ApHintStatus Status { get; }
    public bool Found { get; }
    public ApUiItemType ItemType { get; }
}

/// <summary>
/// Process-lifetime ring buffers behind the log panel (#101). It is fed by
/// <see cref="ApUiEvents"/> on the Unity main thread and read by the panel; it never
/// persists, so a relaunch starts empty. The dedupe keys are the item-stream index
/// (Received) and the numeric location id (Sent): a reconnect replay or a re-sent
/// pending check cannot duplicate a row.
/// </summary>
public static class ApUiLog
{
    public const int DefaultMaxEntries = 100;
    public const int MinMaxEntries = 20;
    public const int MaxMaxEntries = 500;

    private static readonly List<ApLogEntry> ReceivedRows = new();
    private static readonly List<ApLogEntry> SentRows = new();
    private static readonly List<ApLogEntry> EventRows = new();
    private static readonly List<ApHintRow> HintRows = new();
    private static readonly HashSet<int> ReceivedIndexes = new();
    private static readonly HashSet<long> SentLocations = new();
    private static readonly Dictionary<long, string> ItemByLocation = new();

    private static int _maxEntries = DefaultMaxEntries;

    public static int MaxEntries => _maxEntries;
    public static IReadOnlyList<ApLogEntry> Received => ReceivedRows;
    public static IReadOnlyList<ApLogEntry> Sent => SentRows;
    public static IReadOnlyList<ApLogEntry> Events => EventRows;
    public static IReadOnlyList<ApHintRow> Hints => HintRows;
    public static bool HintsLoading { get; private set; }

    /// <summary>Increments on every mutation so the panel repaints only on changes.</summary>
    public static int Version { get; private set; }

    public static int ReceivedCount => ReceivedRows.Count;
    public static int SentCount => SentRows.Count;
    public static int EventCount => EventRows.Count;
    public static int HintCount => HintRows.Count;

    public static void Configure(int maxEntries)
    {
        var desired = Math.Clamp(maxEntries, MinMaxEntries, MaxMaxEntries);
        if (desired == _maxEntries)
            return;

        _maxEntries = desired;
        Trim(ReceivedRows);
        Trim(SentRows);
        Trim(EventRows);
        Trim(HintRows);
        Version++;
    }

    public static void ClearAll()
    {
        ReceivedRows.Clear();
        SentRows.Clear();
        EventRows.Clear();
        HintRows.Clear();
        ReceivedIndexes.Clear();
        SentLocations.Clear();
        ItemByLocation.Clear();
        HintsLoading = false;
        Version++;
    }

    /// <summary>Adds one Received row. Returns false for an index that already has a row.</summary>
    public static bool AddReceived(string item, string sender, ApUiItemType itemType, int index, bool replay)
    {
        if (index >= 0 && !ReceivedIndexes.Add(index))
            return false;

        var detail = string.IsNullOrEmpty(sender) ? string.Empty : sender;
        var row = new ApLogEntry(
            TimeText(),
            index >= 0 ? "item:" + index.ToString(CultureInfo.InvariantCulture) : string.Empty,
            item,
            detail,
            itemType,
            replay: replay);

        AddCapped(ReceivedRows, row);
        Version++;
        return true;
    }

    /// <summary>
    /// Remembers which item the server reported for a location id, so a later Sent row
    /// can show "Location -> Item" without a second lookup (#101).
    /// </summary>
    public static void NoteItemLocation(long locationId, string item)
    {
        if (locationId <= 0 || string.IsNullOrEmpty(item))
            return;

        ItemByLocation[locationId] = item;
    }

    /// <summary>Adds one Sent row. Returns false for a location that already has a row.</summary>
    public static bool AddSent(string location, string item, long locationId)
    {
        if (locationId > 0 && !SentLocations.Add(locationId))
            return false;

        var detail = item ?? string.Empty;
        if (detail.Length == 0
            && locationId > 0
            && ItemByLocation.TryGetValue(locationId, out var known))
        {
            detail = known;
        }

        var row = new ApLogEntry(
            TimeText(),
            locationId > 0 ? "loc:" + locationId.ToString(CultureInfo.InvariantCulture) : string.Empty,
            location,
            detail);

        AddCapped(SentRows, row);
        Version++;
        return true;
    }

    /// <summary>Adds one Server events row (connection, error, chat, trap, hint request, ...).</summary>
    public static void AddEvent(string label, string text, ApLogEventSeverity severity)
    {
        var row = new ApLogEntry(
            TimeText(),
            string.Empty,
            text,
            string.Empty,
            accent: SeverityAccent(severity),
            label: label);

        AddCapped(EventRows, row);
        Version++;
    }

    public static void ClearHints(bool loading)
    {
        HintRows.Clear();
        HintsLoading = loading;
        Version++;
    }

    /// <summary>Replaces the hint snapshot; a reconnect re-delivers the same list.</summary>
    public static void SetHints(IReadOnlyList<ApHintRow> rows)
    {
        HintRows.Clear();
        if (rows != null)
            HintRows.AddRange(rows);

        Trim(HintRows);
        HintsLoading = false;
        Version++;
    }

    public static string Describe()
        => $"received={ReceivedRows.Count} sent={SentRows.Count} events={EventRows.Count} " +
           $"hints={HintRows.Count}{(HintsLoading ? "(loading)" : string.Empty)}";

    public static string TimeText()
        => DateTimeOffset.Now.ToString("HH:mm", CultureInfo.InvariantCulture);

    public static string SeverityAccent(ApLogEventSeverity severity)
        => severity switch
        {
            ApLogEventSeverity.Chat => "#B9C4D4",
            ApLogEventSeverity.Success => "#6BE08A",
            ApLogEventSeverity.Warning => "#FFD75E",
            ApLogEventSeverity.Error => "#FF6B6B",
            _ => "#4FA3FF"
        };

    /// <summary>Item colour used by the panel; the same palette as the F1 panel.</summary>
    public static string ItemAccent(ApUiItemType type)
        => type switch
        {
            ApUiItemType.Progression => "#C77DFF",
            ApUiItemType.Useful => "#4FA3FF",
            ApUiItemType.Filler => "#40E0E0",
            ApUiItemType.Trap => "#FF4D4D",
            _ => "#D9DEE6"
        };

    /// <summary>Hex colour for one palette value from the AP message parts.</summary>
    public static string MessageColor(ApMessageColor color)
        => color switch
        {
            ApMessageColor.White => "#FFFFFF",
            ApMessageColor.Black => "#000000",
            ApMessageColor.Red => "#FF6B6B",
            ApMessageColor.Green => "#6BE08A",
            ApMessageColor.Blue => "#6BA8FF",
            ApMessageColor.Cyan => "#40E0E0",
            ApMessageColor.Magenta => "#E07BFF",
            ApMessageColor.Yellow => "#FFD75E",
            ApMessageColor.SlateBlue => "#7B8CFF",
            ApMessageColor.Salmon => "#FF9B7B",
            ApMessageColor.Plum => "#C77DFF",
            _ => "#B9C4D4"
        };

    private static void AddCapped<T>(List<T> list, T entry)
    {
        list.Insert(0, entry);
        Trim(list);
    }

    private static void Trim<T>(List<T> list)
    {
        if (list.Count > _maxEntries)
            list.RemoveRange(_maxEntries, list.Count - _maxEntries);
    }
}
