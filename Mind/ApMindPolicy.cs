using System;
using System.Collections.Generic;

namespace BbEeArchipelagoMod.Mind;

/// <summary>
/// Pure V1 mind policy (#77, discovery 23 §5.1 and discovery 24 §14.2).
/// <c>effective = min(raw, 5 × copies, 50)</c>; the raw save level is never rewritten.
/// </summary>
public static class ApMindPolicy
{
    public const int LevelsPerCopy = 5;
    public const int LevelCap = 50;
    public const int MaxCopies = 10;

    /// <summary>
    /// Level 1 is the save's start value (<c>ModelPlayer.Login</c> sets it), so the first
    /// milestone is level 2 (#116).
    /// </summary>
    public const int FirstMilestoneLevel = 2;

    public static int EffectiveCap(int copies)
    {
        var boundedCopies = Math.Clamp(copies, 0, MaxCopies);
        return Math.Min(boundedCopies * LevelsPerCopy, LevelCap);
    }

    public static int EffectiveLevel(int rawLevel, int copies)
        => Math.Min(Math.Max(0, rawLevel), EffectiveCap(copies));

    /// <summary>
    /// Raw-level milestones <c>2..rawLevel</c> (capped at 50), in order. These are the
    /// location triggers; the effective cap only affects what the game applies. Level 1
    /// is the save's start value and never fires a location (#116).
    /// </summary>
    public static IReadOnlyList<int> RawLevelMilestones(int rawLevel)
    {
        var levelsReached = Math.Clamp(rawLevel, 0, LevelCap);
        if (levelsReached < FirstMilestoneLevel)
            return Array.Empty<int>();

        var count = levelsReached - FirstMilestoneLevel + 1;
        var levels = new int[count];
        for (var index = 0; index < count; index++)
            levels[index] = index + FirstMilestoneLevel;
        return levels;
    }

    public static bool IsLevelKey(int level) => level >= FirstMilestoneLevel && level <= LevelCap;

    public static string LevelKey(int level) => $"bbee_mind_level_{level}";

    public static string CrystalKey(int crystalId) => $"bbee_mind_crystal_{crystalId}";
}
