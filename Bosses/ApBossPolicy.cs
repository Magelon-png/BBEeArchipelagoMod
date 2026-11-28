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

/// <summary>One resolved boss room: its family, canonical location key and zone.</summary>
public readonly record struct ApBossResolution(
    ApBossFamily Family,
    string Key,
    int Zone)
{
    public static ApBossResolution None { get; } = new(ApBossFamily.None, string.Empty, 0);

    public bool IsBoss => Family != ApBossFamily.None;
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
            zone);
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
