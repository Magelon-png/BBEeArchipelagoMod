using System;
using System.Collections.Generic;

namespace BbEeArchipelagoMod.Zones;

/// <summary>
/// The frozen V1 zone-location contract (#81): a zone is a run depth level, and every
/// V1 actor has six zone locations (<c>bbee_&lt;actorId&gt;_zone_&lt;n&gt;</c>). The world
/// owns the numeric ids and publishes them in <c>slot_data.location_ids</c>; this list
/// only advertises the keys the watcher handles (#73 drift) and keeps the key format in
/// one place. A room generated for fewer entitled actors simply never contains the extra
/// keys; advertising a superset is harmless.
/// </summary>
public static class ApZoneCatalog
{
    public const int FirstZone = 1;
    public const int LastZone = 6;

    /// <summary>The 17 V1 actors (the same roster as <c>ApPotentialCatalog</c>).</summary>
    public static readonly IReadOnlyList<int> ActorIds = new[]
    {
        100101, 100201, 100301, 100401, 100501, 101101,
        101401, 101801, 102201, 102501, 102801, 102901,
        103101, 103401, 103501, 103701, 103801
    };

    public static IReadOnlySet<int> ActorIdSet { get; } = new HashSet<int>(ActorIds);

    public static IEnumerable<string> LocationKeys()
    {
        foreach (var actorId in ActorIds)
        {
            for (var zone = FirstZone; zone <= LastZone; zone++)
                yield return LocationKey(actorId, zone);
        }
    }

    public static string LocationKey(int actorId, int zone)
        => $"bbee_{actorId}_zone_{zone}";

    public static bool IsValidZone(int zone) => zone is >= FirstZone and <= LastZone;

    public static bool IsValidActor(int actorId) => ActorIdSet.Contains(actorId);

    public static bool IsKnownLocationKey(string? key)
    {
        if (string.IsNullOrEmpty(key)
            || !key.StartsWith("bbee_", StringComparison.Ordinal)
            || !key.Contains("_zone_", StringComparison.Ordinal))
        {
            return false;
        }

        foreach (var actorId in ActorIds)
        {
            for (var zone = FirstZone; zone <= LastZone; zone++)
            {
                if (string.Equals(key, LocationKey(actorId, zone), StringComparison.Ordinal))
                    return true;
            }
        }

        return false;
    }
}
