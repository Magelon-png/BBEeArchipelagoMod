using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace BbEeArchipelagoMod.Items;

/// <summary>
/// One positioned item in the server-owned Archipelago item stream. The stream index
/// is the identity (the same item can legitimately appear twice); the location/player
/// fields are kept only because they participate in the prefix hash.
/// </summary>
public readonly struct ApItemRecord
{
    public ApItemRecord(long itemId, long locationId, int playerId, int flags)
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

    public bool SamePayload(ApItemRecord other)
        => ItemId == other.ItemId
           && LocationId == other.LocationId
           && PlayerId == other.PlayerId
           && Flags == other.Flags;

    public override string ToString()
        => $"{ItemId}@{LocationId}/p{PlayerId}/f{Flags}";
}

/// <summary>Outcome of feeding one <c>ReceivedItems</c> packet to the stream.</summary>
public enum ApItemStreamUpdate
{
    /// <summary>An empty packet; nothing changed.</summary>
    Ignored,

    /// <summary>An <c>index: 0</c> replay replaced the stream.</summary>
    Replaced,

    /// <summary>A contiguous tail was appended.</summary>
    Appended,

    /// <summary>A gap: discard the packet and wait for a Sync replay.</summary>
    Gap,

    /// <summary>An overlap we already have; no item was duplicated.</summary>
    Overlap
}

/// <summary>
/// Ordered in-memory item stream built from <c>ReceivedItemsPacket</c> indexes
/// (discovery 17 §2.1–§2.4). It follows the three wire rules:
/// <c>index 0</c> replaces, <c>index == Count</c> appends, and anything else is a
/// gap/overlap that must never be applied. The stream is never persisted; only the
/// save-resident ledger cursor and prefix hash are durable.
/// </summary>
public sealed class ApItemStream
{
    private readonly List<ApItemRecord> _items = new();
    private readonly List<ulong> _prefixHashes = new() { ApItemHash.OffsetBasis };

    public int Count => _items.Count;

    public IReadOnlyList<ApItemRecord> Items => _items;

    public ApItemStreamUpdate Accept(int index, IReadOnlyList<ApItemRecord>? items)
    {
        items ??= Array.Empty<ApItemRecord>();

        if (index < 0)
            return ApItemStreamUpdate.Ignored;

        if (index == 0)
        {
            Replace(items);
            return ApItemStreamUpdate.Replaced;
        }

        if (index > Count)
            return ApItemStreamUpdate.Gap;

        if (index == Count)
        {
            if (items.Count == 0)
                return ApItemStreamUpdate.Ignored;

            Append(items, 0);
            return ApItemStreamUpdate.Appended;
        }

        // The packet starts inside our stream. The overlap must match exactly; an
        // overlapping packet that also extends the stream contributes only its tail.
        var overlap = Math.Min(items.Count, Count - index);
        for (var offset = 0; offset < overlap; offset++)
        {
            if (!_items[index + offset].SamePayload(items[offset]))
                return ApItemStreamUpdate.Gap;
        }

        if (items.Count > overlap)
        {
            Append(items, overlap);
            return ApItemStreamUpdate.Appended;
        }

        return ApItemStreamUpdate.Overlap;
    }

    public ulong PrefixHash(int count)
    {
        if (count <= 0)
            return ApItemHash.OffsetBasis;

        if (count >= _prefixHashes.Count)
            return _prefixHashes[^1];

        return _prefixHashes[count];
    }

    public string PrefixHashText(int count)
        => ApItemHash.Format(PrefixHash(count));

    public void Reset()
    {
        _items.Clear();
        _prefixHashes.Clear();
        _prefixHashes.Add(ApItemHash.OffsetBasis);
    }

    private void Replace(IReadOnlyList<ApItemRecord> items)
    {
        _items.Clear();
        _prefixHashes.Clear();
        _prefixHashes.Add(ApItemHash.OffsetBasis);

        foreach (var item in items)
            AppendOne(item);
    }

    private void Append(IReadOnlyList<ApItemRecord> items, int start)
    {
        for (var index = start; index < items.Count; index++)
            AppendOne(items[index]);
    }

    private void AppendOne(ApItemRecord item)
    {
        _items.Add(item);
        _prefixHashes.Add(ApItemHash.Append(_prefixHashes[^1], item));
    }
}

/// <summary>
/// Stable 64-bit FNV-1a hash of the item stream prefix. The payload is the canonical
/// <c>item|location|player|flags\n</c> line, so a server rollback, a regenerated world
/// or a different server that happens to have the same stream length is detected.
/// </summary>
public static class ApItemHash
{
    public const ulong OffsetBasis = 14695981039346656037UL;
    public const ulong Prime = 1099511628211UL;
    public const string Prefix = "fnv1a64:";

    public static string EmptyHashText => Format(OffsetBasis);

    public static ulong Append(ulong hash, ApItemRecord item)
    {
        var line =
            item.ItemId.ToString(CultureInfo.InvariantCulture) + "|" +
            item.LocationId.ToString(CultureInfo.InvariantCulture) + "|" +
            item.PlayerId.ToString(CultureInfo.InvariantCulture) + "|" +
            item.Flags.ToString(CultureInfo.InvariantCulture) + "\n";

        foreach (var value in Encoding.UTF8.GetBytes(line))
        {
            hash ^= value;
            hash *= Prime;
        }

        return hash;
    }

    public static ulong Compute(IReadOnlyList<ApItemRecord> items, int count)
    {
        var hash = OffsetBasis;
        var limit = Math.Min(Math.Max(count, 0), items.Count);
        for (var index = 0; index < limit; index++)
            hash = Append(hash, items[index]);

        return hash;
    }

    public static string Format(ulong hash)
        => Prefix + hash.ToString("x16", CultureInfo.InvariantCulture);

    public static bool TryParse(string? text, out ulong hash)
    {
        hash = 0;
        if (string.IsNullOrWhiteSpace(text))
            return false;

        var value = text.Trim();
        if (value.StartsWith(Prefix, StringComparison.OrdinalIgnoreCase))
            value = value[Prefix.Length..];

        return ulong.TryParse(value, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out hash);
    }

    public static bool Matches(string? stored, ulong actual)
        => TryParse(stored, out var parsed) && parsed == actual;

    /// <summary>True when the stored value is absent/empty (a brand-new ledger).</summary>
    public static bool IsUnset(string? stored)
        => string.IsNullOrWhiteSpace(stored);
}
