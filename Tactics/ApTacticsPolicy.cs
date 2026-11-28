using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace BbEeArchipelagoMod.Tactics;

/// <summary>
/// Pure tactics-collection rules (#84). The JavaScript module reads the save's
/// <c>blessSelect</c> map and the live <c>BlessConf.All.filter(row =&gt; !row.invalid)</c>
/// set; this table decides which fixed thresholds the resulting count crosses.
///
/// The count is <c>validIds.filter(id =&gt; blessSelect[id] &gt; 0).length</c>: invalid rows
/// are excluded by the caller's valid-id list, a legacy key with quality 0 is not collected,
/// and a duplicate/tactic re-select does not change the count. The thresholds are frozen, so
/// the count never needs to be recomputed against the table total.
/// </summary>
public static class ApTacticsPolicy
{
    /// <summary>
    /// Counts the collected valid tactics. <paramref name="validIds"/> comes from the live
    /// <c>BlessConf.All</c> valid set (never a constant copied from the offline dump) and
    /// <paramref name="blessSelect"/> is the save's <c>id → highest quality</c> map.
    /// </summary>
    public static int CountValid(
        IEnumerable<int>? validIds,
        IReadOnlyDictionary<int, int>? blessSelect)
    {
        if (validIds == null || blessSelect == null)
            return 0;

        var seen = new HashSet<int>();
        var count = 0;
        foreach (var id in validIds)
        {
            if (id <= 0 || !seen.Add(id))
                continue;

            if (blessSelect.TryGetValue(id, out var quality) && quality > 0)
                count += 1;
        }

        return count;
    }

    /// <summary>
    /// The fixed thresholds the current valid count crosses, in ascending order. A count
    /// above the last threshold still returns only the ten V1 thresholds.
    /// </summary>
    public static IReadOnlyList<int> ThresholdsCrossed(int count)
    {
        if (count < ApTacticsCatalog.FirstThreshold)
            return Array.Empty<int>();

        var crossed = new List<int>(ApTacticsCatalog.Thresholds.Count);
        foreach (var threshold in ApTacticsCatalog.Thresholds)
        {
            if (threshold > count)
                break;

            crossed.Add(threshold);
        }

        return crossed;
    }

    /// <summary>
    /// Stable arm signature. An enabled plan must never collapse to the empty string
    /// (the #76 regression that left a JS module inert).
    /// </summary>
    public static string PlanSignature(bool enabled)
    {
        if (!enabled)
            return "disabled";

        return "tactics:" + string.Join(
            ",",
            ApTacticsCatalog.Thresholds.Select(
                threshold => threshold.ToString(CultureInfo.InvariantCulture)));
    }
}
