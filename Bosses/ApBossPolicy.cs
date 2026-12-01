using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace BbEeArchipelagoMod.Bosses;

/// <summary>The V1 boss-location family of a resolved room.</summary>
public enum ApBossFamily
{
    /// <summary>Not a V1 boss location.</summary>
    None,

    /// <summary>The three shared zone-5/6 bosses.</summary>
    Shared,

    /// <summary>The per-character zone 1–4 bosses.</summary>
    ZoneBoss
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

/// <summary>
/// Pure boss-location rules (#82). The JavaScript module observes a finished boss room and
/// reports the facts; this table decides whether the room is one of the V1 locations.
///
/// The shared bosses are accepted for a <c>Boss</c> or <c>FinalBoss</c> room regardless of
/// the character, because the game itself records boss defeats globally. The zone 1–4
/// bosses are bound to the run's actor and require the room's phase to match the boss's own
/// zone, so a boss encountered in the zone-5 bonus pool or as an ordinary later-phase boss
/// does not count. The JavaScript gate mirrors these rules; the C# side owns the validation
/// and the tests.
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

    /// <summary>EBreedDungeonMode: Normal = 1, Advanced/internal Master = 2, Extreme/internal Expert = 4.</summary>
    public const int NormalMode = 1;
    public const int AdvancedMode = 2;
    public const int ExtremeMode = 4;

    private const string IndividualBattleClass = "BattleBreed";

    /// <summary>
    /// The #146 mode gate: only an Advanced or Extreme repeat credits the sibling. Normal
    /// and any unknown mode never do.
    /// </summary>
    public static bool IsRepeatCreditMode(int modeId)
        => modeId is AdvancedMode or ExtremeMode;

    /// <summary>The F1/log source token for a credited sibling.</summary>
    public static string RepeatCreditSource(int modeId)
        => modeId == ExtremeMode
            ? "repeat-extreme"
            : modeId == AdvancedMode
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
        int modeId,
        string battleClass,
        bool ownCollected,
        bool siblingInSeed,
        bool siblingCollectedOrPending)
    {
        if (resolution.Family != ApBossFamily.ZoneBoss)
            return ApBossSiblingCredit.None;

        if (!IsRepeatCreditMode(modeId) || !IsIndividualBattle(battleClass))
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
            RepeatCreditSource(modeId));
    }

    /// <summary>
    /// Stable arm signature. An enabled plan must never collapse to the empty string
    /// (the #76 regression that left a JS module inert).
    /// </summary>
    public static string PlanSignature(bool enabled)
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

        return $"bosses:shared={shared};zone={zone}";
    }
}
