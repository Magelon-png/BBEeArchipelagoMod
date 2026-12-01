using System.Collections.Generic;

namespace BbEeArchipelagoMod.Clear;

/// <summary>
/// Pure run-clear and victory rules (#83). A clear is a winning <c>BattleBreedRun.Quit</c>
/// (WinQuit / Phase6FinalQuit) whose final phase is actually resolved, or a restored final
/// phase that is already resolved. The goal is three distinct characters per seed+slot.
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
    /// <c>ClientGoal</c> or a persisted <c>victorySent</c> flag suppresses it; a duplicate
    /// clear of an already-counted character cannot change the count.
    /// </summary>
    public static bool ShouldSendGoal(
        bool connected,
        bool safe,
        bool serverGoalAchieved,
        bool victorySent,
        int clearedActors,
        int zoneAccessCopies)
        => connected
           && safe
           && !serverGoalAchieved
           && !victorySent
           && GoalReached(clearedActors, zoneAccessCopies);

    /// <summary>The JS arm signature; never the empty string (#76 lesson).</summary>
    public static string PlanSignature(bool enabled)
        => enabled ? "clear:enabled" : "clear:disabled";
}
