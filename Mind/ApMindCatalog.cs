using System;
using System.Collections.Generic;

namespace BbEeArchipelagoMod.Mind;

/// <summary>
/// The frozen PC mind-crystal catalog (discovery 23 §5.2 / <c>docs/data/23-mind_crystals.csv</c>).
/// The world owns the numeric ids and publishes them in <c>slot_data</c>; this list is
/// only used to advertise the watcher's handled location keys and to sanity-check the
/// live pool in diagnostics.
/// </summary>
public static class ApMindCatalog
{
    public static readonly IReadOnlyList<int> CrystalIds = new[]
    {
        2, 3, 4, 5, 6, 7, 8, 10, 13, 14,
        15, 16, 17, 18, 20, 21, 22, 23, 24, 25,
        28, 33, 34, 35, 36, 37, 38, 39, 40, 41,
        42, 43, 45, 46, 47, 48, 51, 52, 53, 54,
        55, 56
    };

    public static IReadOnlySet<int> CrystalIdSet { get; } = new HashSet<int>(CrystalIds);

    public static IEnumerable<string> LocationKeys()
    {
        for (var level = 1; level <= ApMindPolicy.LevelCap; level++)
            yield return ApMindPolicy.LevelKey(level);

        foreach (var crystalId in CrystalIds)
            yield return ApMindPolicy.CrystalKey(crystalId);
    }

    public static bool IsKnownCrystal(int crystalId) => CrystalIdSet.Contains(crystalId);
}
