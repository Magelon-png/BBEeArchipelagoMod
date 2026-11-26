using System;
using System.Collections.Generic;

namespace BbEeArchipelagoMod.Items;

/// <summary>Outcome of one item handler call.</summary>
public enum ApItemApplyStatus
{
    /// <summary>The handler accepted the item; the cursor may advance.</summary>
    Applied,

    /// <summary>A temporary failure; the cursor stays before the item and retries later.</summary>
    Retry,

    /// <summary>A deterministic failure; the ledger blocks before the item.</summary>
    Reject
}

/// <summary>
/// Result of an <see cref="IItemHandler"/>. <see cref="Refresh"/> asks the applier to
/// refresh the game mirrors (for example <c>RC.UpdateChanges</c>) after the current
/// batch; #75/#80 use it for post-login character/currency grants.
/// </summary>
public readonly record struct ApItemHandlerResult(
    ApItemApplyStatus Status,
    bool Refresh,
    string Reason)
{
    public static ApItemHandlerResult Ok(bool refresh = false)
        => new(ApItemApplyStatus.Applied, refresh, string.Empty);

    public static ApItemHandlerResult Retry(string reason)
        => new(ApItemApplyStatus.Retry, false, reason);

    public static ApItemHandlerResult Reject(string reason)
        => new(ApItemApplyStatus.Reject, false, reason);
}

/// <summary>Everything a family handler needs; the ledger is already authenticated.</summary>
public sealed class ApItemContext
{
    public ApItemContext(
        ApItemRecord item,
        ApItemKey key,
        int streamIndex,
        ApItemLedger ledger,
        string? displayName)
    {
        Item = item;
        Key = key;
        StreamIndex = streamIndex;
        Ledger = ledger ?? throw new ArgumentNullException(nameof(ledger));
        DisplayName = string.IsNullOrWhiteSpace(displayName)
            ? $"Item {item.ItemId}"
            : displayName;
    }

    public ApItemRecord Item { get; }
    public ApItemKey Key { get; }
    public int StreamIndex { get; }
    public ApItemLedger Ledger { get; }
    public string DisplayName { get; }

    public int ActorId => Key.ActorId;
    public int OrderId => Key.OrderId;
    public int CrystalId => Key.CrystalId;
    public int Zone => Key.Zone;
    public string TrapTier => Key.TrapTier;
    public string FillerKind => Key.FillerKind;
}

/// <summary>
/// A game-effect module for one item family. The #74 applier owns the exactly-once
/// cursor and the AP-owned desired-state ledger; a handler only performs the game
/// mutation (or queues it). One no-op handler per V1 family is registered by default,
/// so #75–#80 can replace only their family without touching the applier.
/// </summary>
public interface IItemHandler
{
    string Name { get; }
    ApItemFamily Family { get; }
    ApItemHandlerResult Apply(ApItemContext context);
}

/// <summary>Accepts every item of a family without touching the game (V1 default).</summary>
public sealed class ApNoOpItemHandler : IItemHandler
{
    public ApNoOpItemHandler(ApItemFamily family)
    {
        Family = family;
    }

    public string Name => $"noop:{Family}";
    public ApItemFamily Family { get; }

    public ApItemHandlerResult Apply(ApItemContext context) => ApItemHandlerResult.Ok();
}

/// <summary>
/// Family handler registry. Registration is main-thread only and idempotent; a later
/// issue replaces one family at a time. The applier never guesses a handler for an
/// unknown family.
/// </summary>
public static class ApItemHandlers
{
    private static readonly object Sync = new();
    private static readonly Dictionary<ApItemFamily, IItemHandler> Handlers = new();

    static ApItemHandlers() => ResetToDefaults();

    public static IItemHandler? Resolve(ApItemFamily family)
    {
        lock (Sync)
            return Handlers.TryGetValue(family, out var handler) ? handler : null;
    }

    public static void Register(IItemHandler handler)
    {
        if (handler == null)
            throw new ArgumentNullException(nameof(handler));

        if (handler.Family == ApItemFamily.Unknown)
            throw new ArgumentException("a handler must target a known item family", nameof(handler));

        lock (Sync)
            Handlers[handler.Family] = handler;
    }

    public static void ResetToDefaults()
    {
        lock (Sync)
        {
            Handlers.Clear();
            foreach (var family in Enum.GetValues<ApItemFamily>())
            {
                if (family != ApItemFamily.Unknown)
                    Handlers[family] = new ApNoOpItemHandler(family);
            }
        }
    }

    public static string Describe()
    {
        lock (Sync)
        {
            var parts = new List<string>(Handlers.Count);
            foreach (var pair in Handlers)
                parts.Add($"{pair.Key}={pair.Value.Name}");
            parts.Sort(StringComparer.Ordinal);
            return string.Join(",", parts);
        }
    }
}
