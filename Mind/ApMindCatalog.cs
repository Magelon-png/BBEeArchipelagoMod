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

    /// <summary>
    /// Located crystals whose automatic `GetFromNpc` quest grant must be dropped. The
    /// #173 bootstrap completes quest 10 "Power of Mind Crystal", and
    /// <c>ModelPlayer.CheckCrystalStatus</c> would otherwise add crystal 23 "Domination"
    /// on the next login for free. The quest stays completed; the crystal must be bought
    /// in-game, so its location fires on the real acquisition and the AP item keeps its
    /// meaning. This is not the #115 quest-granted set (24/33/45), which has no location.
    /// </summary>
    public static readonly IReadOnlyList<int> QuestGrantSuppressedCrystalIds = new[] { 23 };

    public static IReadOnlySet<int> QuestGrantSuppressedCrystalIdSet { get; } =
        new HashSet<int>(QuestGrantSuppressedCrystalIds);

    /// <summary>Crystals that still have a `bbee_mind_crystal_` location (39).</summary>
    public static IReadOnlyList<int> LocatedCrystalIds { get; } =
        CrystalIds.Where(id => !QuestGrantedCrystalIdSet.Contains(id)).ToArray();

    /// <summary>
    /// The 11 pool crystals whose in-game task is the Advanced-mode (internal `Master`)
    /// boss-kill family (<c>rule_mode = Master</c> in <c>docs/data/23-mind_crystals.csv</c>,
    /// #152). The JS module resolves the same set from the live <c>ConsciousCrystalConf</c>
    /// tables; this frozen list is pushed with <c>mind.arm</c> so a live resolution that no
    /// longer matches the committed table is visible in F1 instead of silently changing
    /// what the cross-mode credit does.
    /// </summary>
    public static readonly IReadOnlyList<int> AdvancedBossTaskCrystalIds = new[]
    {
        3, 5, 6, 10, 16, 20, 21, 22, 25, 47, 51
    };

    public static IReadOnlySet<int> AdvancedBossTaskCrystalIdSet { get; } =
        new HashSet<int>(AdvancedBossTaskCrystalIds);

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

    public static bool IsQuestGrantSuppressedCrystal(int crystalId)
        => QuestGrantSuppressedCrystalIdSet.Contains(crystalId);

    /// <summary>True for a crystal the world publishes an unlock location for.</summary>
    public static bool HasLocation(int crystalId)
        => IsKnownCrystal(crystalId) && !IsQuestGrantedCrystal(crystalId);
}
