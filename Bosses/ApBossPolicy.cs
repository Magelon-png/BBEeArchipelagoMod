using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using BbEeArchipelagoMod.Items;

namespace BbEeArchipelagoMod.Bosses;

/// <summary>The V1 boss-location family of a resolved room.</summary>
public enum ApBossFamily
{
    /// <summary>Not a V1 boss location.</summary>
    None,

    /// <summary>The three shared zone-5/6 bosses.</summary>
    Shared,

    /// <summary>The per-character zone 1–4 bosses.</summary>
    ZoneBoss,

    /// <summary>
    /// A combined boss that replaces a zone's two bosses (#154). It has no location key of
    /// its own; <see cref="ApBossResolution.CreditBossIds"/> is the zone-boss set to credit.
    /// </summary>
    CombinedZoneBoss
}

/// <summary>One resolved boss room: its family, canonical location key, zone and boss.</summary>
public readonly record struct ApBossResolution(
    ApBossFamily Family,
    string Key,
    int Zone,
    int BossId,
    int ActorId)
{
    public static ApBossResolution None { get; } =
        new(ApBossFamily.None, string.Empty, 0, 0, 0);

    /// <summary>The zone-boss ids a combined boss credits; empty for every other family.</summary>
    public IReadOnlyList<int> CreditBossIds { get; init; } = Array.Empty<int>();

    public bool IsBoss => Family != ApBossFamily.None;
}

/// <summary>A #146 repeat-kill sibling credit decision.</summary>
public readonly record struct ApBossSiblingCredit(
    bool Credit,
    string Key,
    int ActorId,
    int Zone,
    int FromBossId,
    int ToBossId,
    string Source)
{
    public static ApBossSiblingCredit None { get; } =
        new(false, string.Empty, 0, 0, 0, 0, string.Empty);
}

/// <summary>A #154 combined-boss credit decision: the zone-boss locations to send.</summary>
public readonly record struct ApCombinedBossCredit(
    bool Credit,
    int ActorId,
    int Zone,
    int BossId,
    IReadOnlyList<int> BossIds,
    IReadOnlyList<string> Keys,
    string Source)
{
    public static ApCombinedBossCredit None { get; } =
        new(
            false,
            0,
            0,
            0,
            Array.Empty<int>(),
            Array.Empty<string>(),
            string.Empty);
}

/// <summary>
/// Pure boss-location rules (#82). The JavaScript module observes a finished boss room and
/// reports the facts; this table decides whether the room is one of the V1 locations.
///
/// The shared bosses are accepted for a <c>Boss</c> or <c>FinalBoss</c> room regardless of
/// the character, because the game itself records boss defeats globally. The zone 1–4
/// bosses are bound to the run's actor and require the room's phase to match the boss's own
/// zone, so a boss encountered in the zone-5 bonus pool or as an ordinary later-phase boss
/// does not count. A combined boss (#154) has no location of its own and credits its
/// zone's two bosses for the run's actor. The JavaScript gate mirrors these rules; the C#
/// side owns the validation and the tests.
/// </summary>
public static class ApBossPolicy
{
    public static ApBossResolution Resolve(
        int actorId,
        int phaseIndex,
        int roomType,
        int bossId)
    {
        if (actorId <= 0 || bossId <= 0 || !ApBossCatalog.IsValidRoomType(roomType))
            return ApBossResolution.None;

        if (ApBossCatalog.IsSharedBoss(bossId))
        {
            return new ApBossResolution(
                ApBossFamily.Shared,
                ApBossCatalog.SharedLocationKey(bossId),
                0,
                bossId,
                0);
        }

        // A zone boss is the ordinary Boss room of its own zone. FinalBoss rooms are the
        // shared family only; a zone-1–4 boss that shows up elsewhere is not a location.
        if (roomType != ApBossCatalog.BossRoomType)
            return ApBossResolution.None;

        if (!ApBossCatalog.IsValidActor(actorId))
            return ApBossResolution.None;

        // The Gearhulk replaces the zone-3 bosses (#154). It is a distinct BossId with no
        // location of its own; only the exact phase/zone and a Boss room count. There is no
        // mode or Entropy guard: the boss identity is the trigger.
        if (ApBossCatalog.TryCombinedBossOf(bossId, out var combined))
        {
            if (combined.Zone != phaseIndex)
                return ApBossResolution.None;

            return new ApBossResolution(
                ApBossFamily.CombinedZoneBoss,
                string.Empty,
                combined.Zone,
                bossId,
                actorId)
            {
                CreditBossIds = combined.CreditBossIds
            };
        }

        if (phaseIndex < ApBossCatalog.FirstZoneBossZone
            || phaseIndex > ApBossCatalog.LastZoneBossZone)
        {
            return ApBossResolution.None;
        }

        if (!ApBossCatalog.TryZoneOfBoss(bossId, out var zone) || zone != phaseIndex)
            return ApBossResolution.None;

        return new ApBossResolution(
            ApBossFamily.ZoneBoss,
            ApBossCatalog.ZoneBossLocationKey(actorId, bossId),
            zone,
            bossId,
            actorId);
    }

    private const string IndividualBattleClass = "BattleBreed";

    /// <summary>
    /// The #146 mode gate: only an Advanced or Extreme repeat credits the sibling. Normal,
    /// Easy and any unknown mode never do. <paramref name="dungeonMode"/> is a
    /// <see cref="DungeonMode"/> value, not an <c>ApGoalDifficulty</c> rank.
    /// </summary>
    public static bool IsRepeatCreditMode(int dungeonMode)
        => dungeonMode is DungeonMode.Advanced or DungeonMode.Extreme;

    /// <summary>The F1/log source token for a credited sibling.</summary>
    public static string RepeatCreditSource(int dungeonMode)
        => dungeonMode == DungeonMode.Extreme
            ? "repeat-extreme"
            : dungeonMode == DungeonMode.Advanced
                ? "repeat-advanced"
                : string.Empty;

    /// <summary>
    /// The individual-run gate. Co-op (<c>BattleCoopBreed</c>) and Team
    /// (<c>BattleTeamBreed</c>) share the base run class, so the completion carries the live
    /// dispatch key and this table rejects them. An empty class is accepted for a module
    /// that predates the field; the JavaScript gate still excludes those runs.
    /// </summary>
    public static bool IsIndividualBattle(string battleClass)
        => string.IsNullOrEmpty(battleClass)
           || string.Equals(battleClass, IndividualBattleClass, StringComparison.Ordinal);

    /// <summary>
    /// The #146 completion rule: on a repeat kill of an already-collected zone 1–4 boss in
    /// Advanced or Extreme, credit the sibling when it is still missing. The defeated
    /// boss's own check is unchanged; a first-time kill never credits the sibling.
    /// Shared bosses (zone 5/6) have no sibling and are never credited here.
    /// </summary>
    public static ApBossSiblingCredit ResolveSiblingCredit(
        ApBossResolution resolution,
        int dungeonMode,
        string battleClass,
        bool ownCollected,
        bool siblingInSeed,
        bool siblingCollectedOrPending)
    {
        if (resolution.Family != ApBossFamily.ZoneBoss)
            return ApBossSiblingCredit.None;

        if (!IsRepeatCreditMode(dungeonMode) || !IsIndividualBattle(battleClass))
            return ApBossSiblingCredit.None;

        if (!ownCollected || siblingCollectedOrPending || !siblingInSeed)
            return ApBossSiblingCredit.None;

        if (!ApBossCatalog.IsValidActor(resolution.ActorId))
            return ApBossSiblingCredit.None;

        if (!ApBossCatalog.TrySiblingOf(resolution.BossId, out var siblingBossId))
            return ApBossSiblingCredit.None;

        return new ApBossSiblingCredit(
            true,
            ApBossCatalog.ZoneBossLocationKey(resolution.ActorId, siblingBossId),
            resolution.ActorId,
            resolution.Zone,
            resolution.BossId,
            siblingBossId,
            RepeatCreditSource(dungeonMode));
    }

    /// <summary>The diagnostic source token for a combined-boss credit (#154).</summary>
    public const string CombinedCreditSource = "gearhulk";

    /// <summary>
    /// The #154 combined-boss rule: a finished zone-3 boss room whose boss identity is the
    /// Gearhulk credits both zone-3 bosses for the current character. The caller supplies
    /// <paramref name="isMissingFromState"/>, which must return true only for a credit boss
    /// that is in <c>slot_data.location_ids</c> and is neither checked, pending nor already
    /// claimed. The rule itself has no mode or Entropy guard; Co-op and Team are excluded.
    /// </summary>
    public static ApCombinedBossCredit ResolveCombinedCredit(
        ApBossResolution resolution,
        string battleClass,
        Func<int, bool>? isMissingFromState)
    {
        if (resolution.Family != ApBossFamily.CombinedZoneBoss)
            return ApCombinedBossCredit.None;

        if (!IsIndividualBattle(battleClass))
            return ApCombinedBossCredit.None;

        if (!ApBossCatalog.IsValidActor(resolution.ActorId))
            return ApCombinedBossCredit.None;

        if (!ApBossCatalog.TryCombinedBossOf(resolution.BossId, out var entry)
            || entry.Zone != resolution.Zone)
        {
            return ApCombinedBossCredit.None;
        }

        var bossIds = new List<int>();
        var keys = new List<string>();
        foreach (var creditBossId in entry.CreditBossIds)
        {
            if (isMissingFromState != null && !isMissingFromState(creditBossId))
                continue;

            bossIds.Add(creditBossId);
            keys.Add(ApBossCatalog.ZoneBossLocationKey(resolution.ActorId, creditBossId));
        }

        if (bossIds.Count == 0)
            return ApCombinedBossCredit.None;

        return new ApCombinedBossCredit(
            true,
            resolution.ActorId,
            resolution.Zone,
            resolution.BossId,
            bossIds,
            keys,
            CombinedCreditSource);
    }

    /// <summary>
    /// Stable arm signature. An enabled plan must never collapse to the empty string
    /// (the #76 regression that left a JS module inert).
    /// </summary>
    public static string PlanSignature(bool enabled)
        => PlanSignature(enabled, null);

    /// <summary>
    /// Stable arm signature including the per-run zone 1–4 boss route (#186). A route
    /// change re-arms the module; the observer-only values are unchanged.
    /// </summary>
    public static string PlanSignature(bool enabled, ApLedgerBossRoute? route)
    {
        if (!enabled)
            return "disabled";

        var shared = string.Join(
            ",",
            ApBossCatalog.SharedBossIds.OrderBy(id => id));

        var zone = string.Join(
            ",",
            ApBossCatalog.ZoneBossEntries
                .OrderBy(entry => entry.Zone)
                .ThenBy(entry => entry.BossId)
                .Select(entry => entry.BossId.ToString(CultureInfo.InvariantCulture)));

        var combined = string.Join(
            ",",
            ApBossCatalog.CombinedBossEntries
                .OrderBy(entry => entry.Zone)
                .ThenBy(entry => entry.BossId)
                .Select(entry => entry.BossId.ToString(CultureInfo.InvariantCulture)));

        var routeSignature = ApBossRoutePolicy.PlanSignature(true, route);
        return $"bosses:shared={shared};zone={zone};combined={combined};{routeSignature}";
    }
}
