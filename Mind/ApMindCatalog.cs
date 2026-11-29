using System;
using System.Collections.Generic;
using System.Linq;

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

    /// <summary>
    /// Crystals 24 (Straightforward), 33 (Plenty of Chances) and 45 (Mixture
    /// Replenishment) are granted by NPC quests when an AP save starts (#115). The
    /// vanilla grant is kept, but they have no unlock location; their items still gate
    /// equipping.
    /// </summary>
    public static readonly IReadOnlyList<int> QuestGrantedCrystalIds = new[] { 24, 33, 45 };

    public static IReadOnlySet<int> QuestGrantedCrystalIdSet { get; } =
        new HashSet<int>(QuestGrantedCrystalIds);

    /// <summary>Crystals that still have a `bbee_mind_crystal_` location (39).</summary>
    public static IReadOnlyList<int> LocatedCrystalIds { get; } =
        CrystalIds.Where(id => !QuestGrantedCrystalIdSet.Contains(id)).ToArray();

    public static IEnumerable<string> LocationKeys()
    {
        // Level 1 is the save's start value and is not a check (#116).
        for (var level = ApMindPolicy.FirstMilestoneLevel; level <= ApMindPolicy.LevelCap; level++)
            yield return ApMindPolicy.LevelKey(level);

        foreach (var crystalId in LocatedCrystalIds)
            yield return ApMindPolicy.CrystalKey(crystalId);
    }

    public static bool IsKnownCrystal(int crystalId) => CrystalIdSet.Contains(crystalId);

    public static bool IsQuestGrantedCrystal(int crystalId)
        => QuestGrantedCrystalIdSet.Contains(crystalId);

    /// <summary>True for a crystal the world publishes an unlock location for.</summary>
    public static bool HasLocation(int crystalId)
        => IsKnownCrystal(crystalId) && !IsQuestGrantedCrystal(crystalId);
}
