using System;
using System.Collections.Generic;
using System.Linq;

namespace BbEeArchipelagoMod.Clear;

/// <summary>
/// Pure run-clear and victory rules (#83). A clear is a winning <c>BattleBreedRun.Quit</c>
/// (WinQuit / Phase6FinalQuit) whose final phase is actually resolved, or a restored final
/// phase that is already resolved. The goal is the seed's selected victory condition
/// (#149); the default is three distinct characters per seed+slot.
/// </summary>
public static class ApClearPolicy
{
    public const int MenuQuit = 0;
    public const int WinQuit = 1;
    public const int LoseQuit = 2;
    public const int Phase6FinalQuit = 3;

    /// <summary>WinQuit (Normal/Advanced) and Phase6FinalQuit (Extreme).</summary>
    public static bool IsWinningQuitMode(int quitMode)
        => quitMode == WinQuit || quitMode == Phase6FinalQuit;

    /// <summary>
    /// The discovery 09 rule: the final phase must be rewarded
    /// (<c>dungeon.finished</c>), or the run is on its last phase with that phase finished
    /// (<c>currentPhase &gt;= maxPhase &amp;&amp; curPhaseInfo.finished</c>). The second branch is
    /// required because the client's <c>dungeon.finished</c> can still be false at the
    /// <c>Quit</c> edge.
    /// </summary>
    public static bool IsResolved(
        bool dungeonFinished,
        int currentPhase,
        int maxPhase,
        bool phaseFinished)
        => dungeonFinished
           || (maxPhase > 0 && currentPhase >= maxPhase && phaseFinished);

    /// <summary>
    /// One clear event. <paramref name="adopted"/> is the restore poll path: it has no quit
    /// mode, but still requires a resolved final phase and a known actor. A loss, a manual
    /// quit, a timeout and the results screen never satisfy this rule.
    /// </summary>
    public static bool IsClear(
        int actorId,
        int quitMode,
        bool adopted,
        bool dungeonFinished,
        int currentPhase,
        int maxPhase,
        bool phaseFinished)
        => ApClearCatalog.IsKnownActor(actorId)
           && (adopted || IsWinningQuitMode(quitMode))
           && IsResolved(dungeonFinished, currentPhase, maxPhase, phaseFinished);

    public static bool GoalReached(int clearedActors, int zoneAccessCopies)
        => clearedActors >= ApClearCatalog.GoalCharacterCount
           && zoneAccessCopies >= ApClearCatalog.RequiredZoneAccessCopies;

    /// <summary>
    /// A completion must not advance <c>total_clears</c> when it is a replay of a run
    /// already recorded. <c>restored</c> is true only for a run that was already resolved
    /// at its first observation this session; a live finish detected by the 1 Hz poll is
    /// still live, so <c>adopted</c> (poll-detected) is not the replay signal. Only an
    /// already-recorded actor clear is.
    /// </summary>
    public static bool GoalClearIsReplay(bool restored, bool actorWasAlreadyRecorded)
        => restored && actorWasAlreadyRecorded;

    /// <summary>
    /// The distinct qualified actors are a lower bound for <c>total_clears</c> (each has
    /// at least one qualified clear). A pre-3.2.3 ledger can contain such an actor whose
    /// adopted first clear was never counted, so the monotonic counter is repaired upward.
    /// Other conditions read the actor set directly and need no repair.
    /// </summary>
    public static int RepairedQualifiedClears(
        ApGoalSettings settings,
        int qualifiedActors,
        int qualifiedClears)
        => settings.Condition == ApGoalCondition.TotalClears
            ? Math.Max(qualifiedClears, qualifiedActors)
            : qualifiedClears;

    /// <summary>
    /// Session dedupe key for one completion. The JS run-object sequence is stable for
    /// the same run across a re-arm, so the 1 Hz snapshot and the drained event cannot
    /// both record it. The dungeon seed is absent in this build, so an empty key means
    /// the caller must fall back to the saved cleared-actor set.
    /// </summary>
    public static string CompletionKey(string? runId, int runSeq)
    {
        if (!string.IsNullOrEmpty(runId))
            return "run:" + runId;
        return runSeq > 0 ? "seq:" + runSeq : string.Empty;
    }

    /// <summary>
    /// The difficulty rank used by the goal filter. <paramref name="dungeonMode"/> is a
    /// <see cref="DungeonMode"/> value, not a rank: the game ladder is Normal (1) &lt;
    /// Advanced/Master (2) &lt; Extreme/Expert (4), while the ordered
    /// <see cref="ApGoalDifficulty"/> rank is Any (0) &lt; Normal (1) &lt; Advanced (2)
    /// &lt; Extreme (3). Easy (3) and any unknown mode are rank Any and only qualify for
    /// an <see cref="ApGoalDifficulty.Any"/> goal.
    /// </summary>
    public static int DifficultyRank(int dungeonMode)
        => dungeonMode switch
        {
            DungeonMode.Normal => (int)ApGoalDifficulty.Normal,
            DungeonMode.Advanced => (int)ApGoalDifficulty.Advanced,
            DungeonMode.Extreme => (int)ApGoalDifficulty.Extreme,
            _ => (int)ApGoalDifficulty.Any
        };

    /// <summary>
    /// True when a clear counts towards the goal: its run difficulty is at least
    /// the seed's minimum and its Entropy total is at least the seed's minimum.
    /// The clear location and its rewards are independent of this decision.
    /// </summary>
    public static bool IsQualified(
        int dungeonMode,
        int heat,
        ApGoalDifficulty minimumDifficulty,
        int minimumHeat)
        => DifficultyRank(dungeonMode) >= (int)minimumDifficulty
           && Math.Max(0, heat) >= Math.Max(0, minimumHeat);

    /// <summary>
    /// The qualified actors. A seed that accepts every clear can reuse the whole
    /// cleared set, which also migrates a pre-3.1.0 save that only stored
    /// <c>clearedActors</c>.
    /// </summary>
    public static IReadOnlyCollection<int> EffectiveQualifiedActors(
        ApGoalSettings settings,
        IEnumerable<int> qualifiedActors,
        IEnumerable<int> clearedActors)
    {
        var result = new HashSet<int>();
        foreach (var actor in qualifiedActors)
        {
            if (actor > 0)
                result.Add(actor);
        }

        if (settings.AcceptsEveryClear)
        {
            foreach (var actor in clearedActors)
            {
                if (actor > 0)
                    result.Add(actor);
            }
        }

        return result;
    }

    /// <summary>The goal progress shown in F2 and F1 for the selected condition.</summary>
    public static int QualifiedProgress(
        ApGoalSettings settings,
        IReadOnlyCollection<int> effectiveQualifiedActors,
        int qualifiedClears)
        => settings.Condition switch
        {
            ApGoalCondition.SpecificCharacter
                => effectiveQualifiedActors.Contains(settings.SpecificActor) ? 1 : 0,
            ApGoalCondition.TotalClears => Math.Max(0, qualifiedClears),
            _ => effectiveQualifiedActors.Count
        };

    /// <summary>
    /// The goal is reached when the selected condition is satisfied and the
    /// four-copy clear baseline (#140) is met.
    /// </summary>
    public static bool GoalReached(
        ApGoalSettings settings,
        IReadOnlyCollection<int> effectiveQualifiedActors,
        int qualifiedClears,
        int zoneAccessCopies)
        => QualifiedProgress(settings, effectiveQualifiedActors, qualifiedClears)
           >= settings.RequiredProgress
           && zoneAccessCopies >= ApClearCatalog.RequiredZoneAccessCopies;

    /// <summary>
    /// The first catalog actor that does not have a clear yet (0 when all are cleared).
    /// Used by the diagnostics-only clear probe; it keeps the probe's actor choice pure
    /// and testable.
    /// </summary>
    public static int NextUnclearedActor(IEnumerable<int>? clearedActors)
    {
        var cleared = clearedActors == null
            ? new HashSet<int>()
            : new HashSet<int>(clearedActors);

        foreach (var actorId in ApClearCatalog.ActorIds)
        {
            if (!cleared.Contains(actorId))
                return actorId;
        }

        return 0;
    }

    /// <summary>
    /// The goal packet is a connected, save-safe action. A server status of
    /// <c>ClientGoal</c> or a persisted <c>victorySent</c> flag suppresses it; a
    /// below-filter clear cannot advance the qualified progress.
    /// </summary>
    public static bool ShouldSendGoal(
        bool connected,
        bool safe,
        bool serverGoalAchieved,
        bool victorySent,
        ApGoalSettings settings,
        IReadOnlyCollection<int> effectiveQualifiedActors,
        int qualifiedClears,
        int zoneAccessCopies)
        => connected
           && safe
           && !serverGoalAchieved
           && !victorySent
           && GoalReached(settings, effectiveQualifiedActors, qualifiedClears, zoneAccessCopies);

    /// <summary>The JS arm signature; never the empty string (#76 lesson).</summary>
    public static string PlanSignature(bool enabled)
        => enabled ? "clear:enabled" : "clear:disabled";
}
