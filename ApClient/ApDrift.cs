using System;
using System.Collections.Generic;
using System.Linq;

namespace BbEeArchipelagoMod.Client;

/// <summary>One item id the catalog could not map. Recorded once per id.</summary>
public readonly record struct ApUnmappedItem(
    long ItemId,
    string Name,
    int FirstStreamIndex,
    int Count);

/// <summary>
/// Connect-time comparison between the server's location set and the seed's
/// <c>slot_data</c> maps (docs/reference/63-slot-data.md, "Mod-side connect check").
/// </summary>
public sealed class ApDriftReport
{
    public ApDriftReport(
        IReadOnlyList<long> unknownServerLocations,
        IReadOnlyList<long> declaredLocationsAbsentFromServer,
        IReadOnlyList<string> unhandledDeclaredKeys,
        int serverLocationCount,
        int declaredLocationCount)
    {
        UnknownServerLocations = unknownServerLocations;
        DeclaredLocationsAbsentFromServer = declaredLocationsAbsentFromServer;
        UnhandledDeclaredKeys = unhandledDeclaredKeys;
        ServerLocationCount = serverLocationCount;
        DeclaredLocationCount = declaredLocationCount;
    }

    /// <summary>Server ids that are not in <c>slot_data.location_ids</c>. Dangerous.</summary>
    public IReadOnlyList<long> UnknownServerLocations { get; }

    /// <summary>Declared ids the server does not place in this seed (excluded actors).</summary>
    public IReadOnlyList<long> DeclaredLocationsAbsentFromServer { get; }

    /// <summary>Declared keys with no watcher yet (partial build surface).</summary>
    public IReadOnlyList<string> UnhandledDeclaredKeys { get; }

    public int ServerLocationCount { get; }
    public int DeclaredLocationCount { get; }
    public bool HasUnknownServerLocations => UnknownServerLocations.Count > 0;
    public int UnhandledCount => UnhandledDeclaredKeys.Count;

    public string Describe()
        => $"server={ServerLocationCount} declared={DeclaredLocationCount} " +
           $"unknownServer={UnknownServerLocations.Count} " +
           $"absentFromServer={DeclaredLocationsAbsentFromServer.Count} " +
           $"unhandled={UnhandledDeclaredKeys.Count}";
}

/// <summary>
/// Process-wide drift state for #73. Unknown item ids are recorded here instead of
/// stopping the stream; #74 consumes the record through its ledger. The location
/// comparison is a connect-time report and is never used to send a guessed id.
/// </summary>
public static class ApDrift
{
    private static readonly object Sync = new();
    private static readonly Dictionary<long, ApUnmappedItem> Unmapped = new();

    public static ApDriftReport? Current { get; private set; }

    public static int UnmappedItemCount
    {
        get
        {
            lock (Sync)
                return Unmapped.Count;
        }
    }

    public static IReadOnlyList<ApUnmappedItem> GetUnmappedItems()
    {
        lock (Sync)
            return Unmapped.Values.OrderBy(item => item.ItemId).ToArray();
    }

    /// <summary>
    /// Records an unmapped item id once. The cursor is owned by the client stream and
    /// is not rewound, so this is a mapping failure, not a game-mutation failure.
    /// </summary>
    public static void RecordUnmappedItem(long itemId, string? name, int streamIndex)
    {
        lock (Sync)
        {
            if (Unmapped.TryGetValue(itemId, out var existing))
            {
                Unmapped[itemId] = existing with { Count = existing.Count + 1 };
                return;
            }

            Unmapped[itemId] = new ApUnmappedItem(
                itemId,
                string.IsNullOrWhiteSpace(name) ? $"Item {itemId}" : name.Trim(),
                streamIndex,
                1);
        }
    }

    public static ApDriftReport Compare(
        ApSlotData slot,
        IEnumerable<long>? checkedLocations,
        IEnumerable<long>? missingLocations,
        IEnumerable<string>? handledLocationKeys = null)
    {
        if (slot == null)
            throw new ArgumentNullException(nameof(slot));

        var server = new HashSet<long>();
        if (checkedLocations != null)
            server.UnionWith(checkedLocations);
        if (missingLocations != null)
            server.UnionWith(missingLocations);

        var declared = new HashSet<long>(slot.LocationIds.Keys);
        var handled = new HashSet<string>(StringComparer.Ordinal);
        if (handledLocationKeys != null)
            handled.UnionWith(handledLocationKeys);

        var unknown = server.Where(id => !declared.Contains(id)).OrderBy(id => id).ToArray();
        var absent = declared.Where(id => !server.Contains(id)).OrderBy(id => id).ToArray();
        var unhandled = slot.LocationIds
            .Where(pair => !handled.Contains(pair.Value))
            .Select(pair => pair.Value)
            .OrderBy(key => key, StringComparer.Ordinal)
            .ToArray();

        var report = new ApDriftReport(unknown, absent, unhandled, server.Count, declared.Count);
        Current = report;
        return report;
    }

    public static void Reset()
    {
        lock (Sync)
            Unmapped.Clear();

        Current = null;
    }
}
