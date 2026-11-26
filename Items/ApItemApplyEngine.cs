using System;
using BbEeArchipelagoMod.Client;

namespace BbEeArchipelagoMod.Items;

/// <summary>How one apply pass ended.</summary>
public enum ApItemApplyOutcomeKind
{
    /// <summary>The ledger is already at the stream end; nothing was applied.</summary>
    UpToDate,

    /// <summary>The tail was applied (possibly more than one item).</summary>
    Applied,

    /// <summary>The stream is shorter than the saved cursor; refuse to rewind.</summary>
    BlockedAhead,

    /// <summary>The stream prefix does not match the saved hash; refuse to apply.</summary>
    BlockedHash,

    /// <summary>An item id/key could not be mapped; the cursor stopped before it.</summary>
    StoppedUnmapped,

    /// <summary>The handler asked for a retry; the cursor stopped before the item.</summary>
    StoppedRetry,

    /// <summary>The handler rejected the item; block the ledger.</summary>
    StoppedReject
}

/// <summary>Immutable result of <see cref="ApItemApplyEngine.Apply"/>.</summary>
public readonly record struct ApItemApplyOutcome(
    ApItemApplyOutcomeKind Kind,
    int Cursor,
    int AppliedCount,
    bool Changed,
    bool Refresh,
    bool UnmappedRecorded,
    int? StopIndex,
    long? StopItemId,
    string Error)
{
    public bool IsBlocking
        => Kind is ApItemApplyOutcomeKind.BlockedAhead
            or ApItemApplyOutcomeKind.BlockedHash
            or ApItemApplyOutcomeKind.StoppedReject;

    public bool IsUnmapped => Kind == ApItemApplyOutcomeKind.StoppedUnmapped;
    public bool IsRetry => Kind == ApItemApplyOutcomeKind.StoppedRetry;
}

/// <summary>
/// Pure exactly-once applier core (issue #74). It owns the cursor/hash gate and the
/// ordered tail walk; the caller owns the save read/write, UI and save scheduling.
/// Handlers only perform the game mutation; the AP-owned desired state and the cursor
/// are advanced here, after a handler succeeds.
/// </summary>
public static class ApItemApplyEngine
{
    public static ApItemApplyOutcome Apply(
        ApItemLedger ledger,
        ApItemStream stream,
        ApSlotData slotData,
        Func<ApItemFamily, IItemHandler?> resolveHandler,
        Func<long, string?>? resolveName = null,
        Action<int, ApItemRecord, ApItemKey, IItemHandler>? onApplied = null)
    {
        if (ledger == null)
            throw new ArgumentNullException(nameof(ledger));
        if (stream == null)
            throw new ArgumentNullException(nameof(stream));
        if (slotData == null)
            throw new ArgumentNullException(nameof(slotData));
        if (resolveHandler == null)
            throw new ArgumentNullException(nameof(resolveHandler));

        var count = stream.Count;
        var cursor = ledger.LastAppliedIndex;

        if (cursor > count)
        {
            return new ApItemApplyOutcome(
                ApItemApplyOutcomeKind.BlockedAhead,
                cursor,
                0,
                false,
                false,
                false,
                null,
                null,
                $"the save ledger is ahead of the server stream (cursor={cursor}, stream={count}); " +
                "refusing to rewind silently");
        }

        if (cursor > 0 && !ApItemHash.Matches(ledger.AppliedHash, stream.PrefixHash(cursor)))
        {
            return new ApItemApplyOutcome(
                ApItemApplyOutcomeKind.BlockedHash,
                cursor,
                0,
                false,
                false,
                false,
                null,
                null,
                $"the item stream prefix changed (ledger={ledger.AppliedHash}, " +
                $"server={stream.PrefixHashText(cursor)}); the save and the world do not match");
        }

        if (cursor == count)
        {
            return new ApItemApplyOutcome(
                ApItemApplyOutcomeKind.UpToDate,
                cursor,
                0,
                false,
                false,
                false,
                null,
                null,
                string.Empty);
        }

        var next = cursor;
        var applied = 0;
        var changed = false;
        var refresh = false;

        ApItemApplyOutcome Stop(
            ApItemApplyOutcomeKind kind,
            string error,
            int? stopIndex,
            long? stopItemId,
            bool unmappedRecorded)
        {
            if (next != cursor)
            {
                ledger.SetCursor(next, stream.PrefixHashText(next));
                changed = true;
            }
            else if (changed)
            {
                ledger.Touch();
            }

            return new ApItemApplyOutcome(
                kind,
                next,
                applied,
                changed,
                refresh,
                unmappedRecorded,
                stopIndex,
                stopItemId,
                error ?? string.Empty);
        }

        for (var index = cursor; index < count; index++)
        {
            var item = stream.Items[index];
            var displayName = resolveName?.Invoke(item.ItemId);

            if (!slotData.TryGetItemKey(item.ItemId, out var key)
                || !ApItemKey.TryParse(key, out var parsed))
            {
                var recorded = ledger.RecordUnmapped(item.ItemId, displayName, index);
                changed |= recorded;
                return Stop(
                    ApItemApplyOutcomeKind.StoppedUnmapped,
                    $"unmapped item {item.ItemId} at index {index}; the cursor stops before it",
                    index,
                    item.ItemId,
                    recorded);
            }

            var handler = resolveHandler(parsed.Family);
            if (handler == null)
            {
                var recorded = ledger.RecordUnmapped(item.ItemId, displayName, index);
                changed |= recorded;
                return Stop(
                    ApItemApplyOutcomeKind.StoppedUnmapped,
                    $"no handler for item {item.ItemId} ({parsed.Family}) at index {index}",
                    index,
                    item.ItemId,
                    recorded);
            }

            ApItemHandlerResult result;
            try
            {
                result = handler.Apply(new ApItemContext(item, parsed, index, ledger, displayName));
            }
            catch (Exception exception)
            {
                result = ApItemHandlerResult.Retry(
                    $"handler {handler.Name} threw {exception.GetType().Name}: {exception.Message}");
            }

            if (result.Status == ApItemApplyStatus.Reject)
            {
                return Stop(
                    ApItemApplyOutcomeKind.StoppedReject,
                    $"item {item.ItemId} at index {index} was rejected: {result.Reason}",
                    index,
                    item.ItemId,
                    false);
            }

            if (result.Status == ApItemApplyStatus.Retry)
            {
                return Stop(
                    ApItemApplyOutcomeKind.StoppedRetry,
                    result.Reason,
                    index,
                    item.ItemId,
                    false);
            }

            changed |= ledger.ApplyDesiredState(parsed, index);
            refresh |= result.Refresh;
            next = index + 1;
            applied++;

            try
            {
                onApplied?.Invoke(index, item, parsed, handler);
            }
            catch (Exception)
            {
                // Observers are diagnostics/logging only; they must never break the
                // cursor/ledger ordering.
            }
        }

        return Stop(ApItemApplyOutcomeKind.Applied, string.Empty, null, null, false);
    }
}
