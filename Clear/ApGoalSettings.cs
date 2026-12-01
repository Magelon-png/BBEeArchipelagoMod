using System;
using System.Collections.Generic;
using BbEeArchipelagoMod.Client;

namespace BbEeArchipelagoMod.Clear;

/// <summary>How a seed is won (#149).</summary>
public enum ApGoalCondition
{
    /// <summary>Clear with a number of different characters (default 3).</summary>
    DistinctCharacters,

    /// <summary>One clear with one named character.</summary>
    SpecificCharacter,

    /// <summary>A number of clears; repeating a character counts.</summary>
    TotalClears
}

/// <summary>
/// The lowest run difficulty that counts towards the goal. The ranks follow the
/// game's ladder (Normal &lt; Advanced &lt; Extreme), not the raw mode ids.
/// </summary>
public enum ApGoalDifficulty
{
    Any = 0,
    Normal = 1,
    Advanced = 2,
    Extreme = 3
}

/// <summary>
/// The seed's victory condition and qualified-clear filters (#149). The world
/// only publishes the base condition; the difficulty and Entropy filters are
/// evaluated by the mod at the clear event because the generator cannot see a
/// run's mode or Entropy.
/// </summary>
public sealed class ApGoalSettings
{
    public const string ConditionDistinctCharacters =
        ApSlotOptions.GoalConditionDistinctCharacters;
    public const string ConditionSpecificCharacter =
        ApSlotOptions.GoalConditionSpecificCharacter;
    public const string ConditionTotalClears =
        ApSlotOptions.GoalConditionTotalClears;

    public const string DifficultyAny = ApSlotOptions.GoalDifficultyAny;
    public const string DifficultyNormal = ApSlotOptions.GoalDifficultyNormal;
    public const string DifficultyAdvanced = ApSlotOptions.GoalDifficultyAdvanced;
    public const string DifficultyExtreme = ApSlotOptions.GoalDifficultyExtreme;

    public ApGoalSettings(
        ApGoalCondition condition,
        int characterCount,
        int specificActor,
        int clearCount,
        ApGoalDifficulty minimumDifficulty,
        int minimumHeat)
    {
        Condition = condition;
        CharacterCount = characterCount;
        SpecificActor = specificActor;
        ClearCount = clearCount;
        MinimumDifficulty = minimumDifficulty;
        MinimumHeat = Math.Clamp(minimumHeat, 0, 100);
    }

    /// <summary>The historical 2.3.0 goal: three distinct clears, any difficulty, Entropy 0.</summary>
    public static ApGoalSettings Default { get; } =
        new(ApGoalCondition.DistinctCharacters, ApClearCatalog.GoalCharacterCount, 0,
            ApClearCatalog.GoalCharacterCount, ApGoalDifficulty.Any, 0);

    public ApGoalCondition Condition { get; }

    /// <summary>Required distinct characters for <see cref="ApGoalCondition.DistinctCharacters"/>.</summary>
    public int CharacterCount { get; }

    /// <summary>The resolved goal actor for <see cref="ApGoalCondition.SpecificCharacter"/>, else 0.</summary>
    public int SpecificActor { get; }

    /// <summary>Required clears for <see cref="ApGoalCondition.TotalClears"/>.</summary>
    public int ClearCount { get; }

    public ApGoalDifficulty MinimumDifficulty { get; }

    /// <summary>The minimum run Entropy total (0..100) that counts; 0 accepts every clear.</summary>
    public int MinimumHeat { get; }

    public int RequiredProgress
        => Condition switch
        {
            ApGoalCondition.DistinctCharacters => Math.Max(1, CharacterCount),
            ApGoalCondition.SpecificCharacter => 1,
            _ => Math.Max(1, ClearCount)
        };

    /// <summary>True when the seed accepts every clear regardless of mode and Entropy.</summary>
    public bool AcceptsEveryClear
        => MinimumDifficulty == ApGoalDifficulty.Any && MinimumHeat == 0;

    public static ApGoalSettings FromOptions(
        string? condition,
        int characterCount,
        int specificActor,
        int clearCount,
        string? minimumDifficulty,
        int minimumHeat)
    {
        TryParseCondition(condition, out var parsedCondition);
        TryParseDifficulty(minimumDifficulty, out var parsedDifficulty);
        return new ApGoalSettings(
            parsedCondition,
            characterCount <= 0 ? ApClearCatalog.GoalCharacterCount : characterCount,
            specificActor <= 0 ? 0 : specificActor,
            clearCount <= 0 ? ApClearCatalog.GoalCharacterCount : clearCount,
            parsedDifficulty,
            minimumHeat);
    }

    public static bool TryParseCondition(string? text, out ApGoalCondition condition)
    {
        switch (text)
        {
            case ConditionSpecificCharacter:
                condition = ApGoalCondition.SpecificCharacter;
                return true;
            case ConditionTotalClears:
                condition = ApGoalCondition.TotalClears;
                return true;
            case ConditionDistinctCharacters:
                condition = ApGoalCondition.DistinctCharacters;
                return true;
            default:
                condition = ApGoalCondition.DistinctCharacters;
                return false;
        }
    }

    public static bool TryParseDifficulty(string? text, out ApGoalDifficulty difficulty)
    {
        switch (text)
        {
            case DifficultyNormal:
                difficulty = ApGoalDifficulty.Normal;
                return true;
            case DifficultyAdvanced:
                difficulty = ApGoalDifficulty.Advanced;
                return true;
            case DifficultyExtreme:
                difficulty = ApGoalDifficulty.Extreme;
                return true;
            case DifficultyAny:
                difficulty = ApGoalDifficulty.Any;
                return true;
            default:
                difficulty = ApGoalDifficulty.Any;
                return false;
        }
    }

    public static bool IsKnownCondition(string? text)
        => TryParseCondition(text, out _);

    public static bool IsKnownDifficulty(string? text)
        => TryParseDifficulty(text, out _);

    /// <summary>Player-facing condition name for the F1 row.</summary>
    public string ConditionName
        => Condition switch
        {
            ApGoalCondition.SpecificCharacter => ConditionSpecificCharacter,
            ApGoalCondition.TotalClears => ConditionTotalClears,
            _ => ConditionDistinctCharacters
        };

    public string DifficultyName
        => MinimumDifficulty switch
        {
            ApGoalDifficulty.Normal => DifficultyNormal,
            ApGoalDifficulty.Advanced => DifficultyAdvanced,
            ApGoalDifficulty.Extreme => DifficultyExtreme,
            _ => DifficultyAny
        };

    public override string ToString()
        => $"{ConditionName} characters={CharacterCount} actor={SpecificActor} " +
           $"clears={ClearCount} min={DifficultyName} heat={MinimumHeat}";
}
