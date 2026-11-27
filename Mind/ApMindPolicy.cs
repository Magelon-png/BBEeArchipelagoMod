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

    public static int EffectiveLevel(int rawLevel, int copies)
    {
        var boundedRaw = Math.Max(0, rawLevel);
        var boundedCopies = Math.Clamp(copies, 0, MaxCopies);
        return Math.Min(Math.Min(boundedRaw, boundedCopies * LevelsPerCopy), LevelCap);
    }

    /// <summary>
    /// Raw-level milestones 1..rawLevel (capped at 50), in order. These are the
    /// location triggers; the effective cap only affects what the game applies.
    /// </summary>
    public static IReadOnlyList<int> RawLevelMilestones(int rawLevel)
    {
        var levelsReached = Math.Clamp(rawLevel, 0, LevelCap);
        if (levelsReached == 0)
            return Array.Empty<int>();

        var levels = new int[levelsReached];
        for (var index = 0; index < levelsReached; index++)
            levels[index] = index + 1;
        return levels;
    }

    public static bool IsLevelKey(int level) => level is >= 1 and <= LevelCap;

    public static string LevelKey(int level) => $"bbee_mind_level_{level}";

    public static string CrystalKey(int crystalId) => $"bbee_mind_crystal_{crystalId}";
}
