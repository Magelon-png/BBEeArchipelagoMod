using System;
using System.Collections.Generic;
using System.Globalization;

namespace BbEeArchipelagoMod.Tactics;

/// <summary>
/// The frozen V1 tactics-collected contract (#84). Tactics (the game's in-run blesses) are
/// a save-global collection stored in <c>dungeonInfo.record.blessSelect</c>; the V1 plan
/// exposes ten shared threshold checks, one every 15 tactics up to 150.
///
/// The world owns the numeric ids and publishes them in <c>slot_data.location_ids</c>; this
/// list only advertises the keys the watcher handles (#73 drift) and keeps the key format in
/// one place.
/// </summary>
public static class ApTacticsCatalog
{
    public const int ThresholdStep = 15;
    public const int FirstThreshold = 15;
    public const int LastThreshold = 150;

    /// <summary>The ten fixed thresholds: 15, 30, … 150 (discovery 24 §15.2).</summary>
    public static readonly IReadOnlyList<int> Thresholds = new[]
    {
        15,
        30,
        45,
        60,
        75,
        90,
        105,
        120,
        135,
        150
    };

    public static IEnumerable<string> LocationKeys()
    {
        foreach (var threshold in Thresholds)
            yield return LocationKey(threshold);
    }

    public static string LocationKey(int threshold) => $"bbee_tactics_{threshold}";

    public static bool IsKnownThreshold(int threshold)
        => threshold >= FirstThreshold
           && threshold <= LastThreshold
           && threshold % ThresholdStep == 0;

    public static bool IsKnownLocationKey(string? key)
    {
        const string prefix = "bbee_tactics_";
        if (string.IsNullOrEmpty(key) || !key.StartsWith(prefix, StringComparison.Ordinal))
            return false;

        return int.TryParse(
                   key[prefix.Length..],
                   NumberStyles.Integer,
                   CultureInfo.InvariantCulture,
                   out var threshold)
               && IsKnownThreshold(threshold);
    }
}
