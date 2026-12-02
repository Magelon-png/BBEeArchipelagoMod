using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using BbEeArchipelagoMod.Zones;

namespace BbEeArchipelagoMod.Bosses;

/// <summary>One zone 1–4 boss and the zone it belongs to.</summary>
public readonly record struct ApZoneBossEntry(int BossId, int Zone);

/// <summary>
/// A combined boss that replaces a zone's two bosses (#154). It has no location of its
/// own: defeating it credits every boss id in <see cref="CreditBossIds"/>.
/// </summary>
public readonly record struct ApCombinedBossEntry(
    int BossId,
    int Zone,
    IReadOnlyList<int> CreditBossIds);

/// <summary>
/// The frozen V1 boss-location contract (#82). A boss is a room, not an enemy: the room
/// is <c>Boss = 6</c> or <c>FinalBoss = 21</c>, and the stable identity is the full
/// <c>SceneStageBase.BossId</c> resolved through <c>RelatedSceneName</c>.
///
/// Two location families share this catalog:
/// <list type="bullet">
/// <item>the three shared zone-5/6 bosses (<c>bbee_boss_&lt;BossId&gt;</c>), and</item>
/// <item>the 17 × 8 per-character zone 1–4 bosses
/// (<c>bbee_&lt;actorId&gt;_zoneboss_&lt;BossId&gt;</c>).</item>
/// </list>
/// The world owns the numeric ids and publishes them in <c>slot_data.location_ids</c>;
/// this list only advertises the keys the watcher handles (#73 drift) and keeps the key
/// format in one place.
/// </summary>
public static class ApBossCatalog
{
    public const int BossRoomType = 6;
    public const int FinalBossRoomType = 21;
    public const int FirstZoneBossZone = 1;
    public const int LastZoneBossZone = 4;

    /// <summary>Susanoo, Take-Mikazuchi, Izanami (discovery 24 §4.1).</summary>
    public static readonly IReadOnlyList<int> SharedBossIds = new[] { 503301, 503601, 503401 };

    /// <summary>The eight zone 1–4 bosses and their zone (discovery 24 §16.1).</summary>
    public static readonly IReadOnlyList<ApZoneBossEntry> ZoneBossEntries = new[]
    {
        new ApZoneBossEntry(350601, 1), // Watcher
        new ApZoneBossEntry(355202, 1), // Sweeper
        new ApZoneBossEntry(353101, 2), // Sand Serpent
        new ApZoneBossEntry(353001, 2), // Tree of Origin
        new ApZoneBossEntry(351601, 3), // Defiling Eye
        new ApZoneBossEntry(352101, 3), // Arakune
        new ApZoneBossEntry(356801, 4), // Nan-Fire Bite
        new ApZoneBossEntry(356201, 4)  // Oread
    };

    public static IReadOnlyList<int> ZoneBossIds { get; } =
        ZoneBossEntries.Select(entry => entry.BossId).OrderBy(id => id).ToArray();

    /// <summary>The Lost Gearhulk (<c>BossId</c> 358101); diagnostics/arming only.</summary>
    public const int ZoneThreeCombinedBossId = 358101;

    /// <summary>
    /// The combined boss catalog (#154). A combined boss replaces its zone's two bosses;
    /// it is deliberately absent from <see cref="ZoneBossEntries"/> so the location
    /// catalog, <see cref="LocationKeys"/> and the #73 drift report are unchanged.
    /// </summary>
    public static readonly IReadOnlyList<ApCombinedBossEntry> CombinedBossEntries = new[]
    {
        // The Lost Gearhulk, stage Stage03B/Boss_drillgiant: credits Defiling Eye and
        // Arakune for the current character.
        new ApCombinedBossEntry(
            ZoneThreeCombinedBossId,
            3,
            new[] { 351601, 352101 })
    };

    /// <summary>The 17 V1 actors (the same roster as <see cref="ApZoneCatalog"/>).</summary>
    public static IReadOnlyList<int> ActorIds => ApZoneCatalog.ActorIds;

    private static readonly IReadOnlySet<int> SharedBossIdSet = new HashSet<int>(SharedBossIds);

    private static readonly IReadOnlySet<int> ZoneBossIdSet = new HashSet<int>(ZoneBossIds);

    private static readonly IReadOnlyDictionary<int, int> ZoneByBoss =
        ZoneBossEntries.ToDictionary(entry => entry.BossId, entry => entry.Zone);

    private static readonly IReadOnlyDictionary<int, ApCombinedBossEntry> CombinedByBoss =
        CombinedBossEntries.ToDictionary(entry => entry.BossId);

    public static IEnumerable<string> LocationKeys()
    {
        foreach (var bossId in SharedBossIds)
            yield return SharedLocationKey(bossId);

        foreach (var actorId in ActorIds)
        {
            foreach (var entry in ZoneBossEntries)
                yield return ZoneBossLocationKey(actorId, entry.BossId);
        }
    }

    public static string SharedLocationKey(int bossId) => $"bbee_boss_{bossId}";

    public static string ZoneBossLocationKey(int actorId, int bossId)
        => $"bbee_{actorId}_zoneboss_{bossId}";

    public static bool IsSharedBoss(int bossId) => SharedBossIdSet.Contains(bossId);

    public static bool IsZoneBoss(int bossId) => ZoneBossIdSet.Contains(bossId);

    public static bool IsCombinedBoss(int bossId) => CombinedByBoss.ContainsKey(bossId);

    public static bool TryZoneOfBoss(int bossId, out int zone)
        => ZoneByBoss.TryGetValue(bossId, out zone);

    public static bool TryCombinedBossOf(int bossId, out ApCombinedBossEntry entry)
        => CombinedByBoss.TryGetValue(bossId, out entry);

    /// <summary>
    /// The other zone 1–4 boss of the same zone (#146). A zone has exactly two bosses, so
    /// a repeat Advanced/Extreme kill of an already-collected one can credit the sibling.
    /// Shared and unknown ids have no sibling.
    /// </summary>
    public static bool TrySiblingOf(int bossId, out int siblingBossId)
    {
        siblingBossId = 0;
        if (!TryZoneOfBoss(bossId, out var zone))
            return false;

        foreach (var entry in ZoneBossEntries)
        {
            if (entry.Zone == zone && entry.BossId != bossId)
            {
                siblingBossId = entry.BossId;
                return true;
            }
        }

        return false;
    }

    public static bool IsValidRoomType(int roomType)
        => roomType is BossRoomType or FinalBossRoomType;

    public static bool IsValidActor(int actorId) => ApZoneCatalog.IsValidActor(actorId);

    /// <summary>The bestiary family (<c>floor(BossId / 100)</c>); metadata only.</summary>
    public static int FamilyOf(int bossId) => bossId / 100;

    public static bool IsKnownLocationKey(string? key)
    {
        if (string.IsNullOrEmpty(key) || !key.StartsWith("bbee_", StringComparison.Ordinal))
            return false;

        if (key.StartsWith("bbee_boss_", StringComparison.Ordinal))
        {
            return TryParseId(key, "bbee_boss_", out var sharedBossId)
                   && IsSharedBoss(sharedBossId);
        }

        const string marker = "_zoneboss_";
        var index = key.IndexOf(marker, StringComparison.Ordinal);
        if (index <= 5)
            return false;

        var actorText = key["bbee_".Length..index];
        if (!int.TryParse(actorText, NumberStyles.Integer, CultureInfo.InvariantCulture, out var actorId))
            return false;

        return IsValidActor(actorId)
               && int.TryParse(
                   key[(index + marker.Length)..],
                   NumberStyles.Integer,
                   CultureInfo.InvariantCulture,
                   out var bossId)
               && IsZoneBoss(bossId);
    }

    private static bool TryParseId(string text, string prefix, out int id)
    {
        id = 0;
        if (!text.StartsWith(prefix, StringComparison.Ordinal))
            return false;

        return int.TryParse(
            text[prefix.Length..],
            NumberStyles.Integer,
            CultureInfo.InvariantCulture,
            out id);
    }
}
