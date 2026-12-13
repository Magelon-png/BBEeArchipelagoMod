using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using BbEeArchipelagoMod.Items;

namespace BbEeArchipelagoMod.Bosses;

/// <summary>One player-facing line of the per-run zone boss route (#186).</summary>
public sealed class ApBossRouteRow
{
    public ApBossRouteRow(int zone, string bosses)
    {
        Zone = zone;
        Bosses = bosses ?? string.Empty;
    }

    public int Zone { get; }

    /// <summary>Distinct game-provided boss names, joined with <c> / </c>.</summary>
    public string Bosses { get; }
}

/// <summary>
/// Pure rules for the per-run zone 1–4 boss route (#186). The route itself is computed by
/// <c>js/bbee_bosses.js</c> from the game's own <c>PseudoRandomGenerator</c> sequence; this
/// table owns the persisted range checks, the F1 signature and the player-facing grouping.
/// </summary>
public static class ApBossRoutePolicy
{
    public const int FirstZone = 1;
    public const int LastZone = 4;

    /// <summary>Upper bound for a persisted route; four zones with theme variants fit.</summary>
    public const int MaxEntries = 32;

    /// <summary>Only a <c>Boss</c> (6) or <c>FinalBoss</c> (21) room can be pinned.</summary>
    public static bool IsRouteRoomType(int roomType)
        => roomType is ApBossCatalog.BossRoomType or ApBossCatalog.FinalBossRoomType;

    /// <summary>Zones 1–4 only; the phase 5/6 shared bosses are deliberately excluded.</summary>
    public static bool IsRoutePhase(int phase) => phase >= FirstZone && phase <= LastZone;

    /// <summary>
    /// The arm signature. A route change (new run, restore, correction) re-arms the JS module;
    /// an empty/absent route keeps the historical observer-only signature.
    /// </summary>
    public static string PlanSignature(bool enabled, ApLedgerBossRoute? route)
    {
        if (!enabled)
            return "disabled";

        if (route == null || route.Entries.Count == 0)
            return "bosses:route:none";

        var entries = route.Entries
            .OrderBy(entry => entry.Phase)
            .ThenBy(entry => entry.StageIndex)
            .ThenBy(entry => entry.RoomType)
            .ThenBy(entry => entry.Theme)
            .Select(entry =>
                $"{entry.Phase}:{entry.StageIndex}:{entry.RoomType}:{entry.Theme}:" +
                $"{entry.StageIdx}:{entry.BossId}");
        return $"bosses:route:{route.RunId}:{string.Join(",", entries)}";
    }

    /// <summary>
    /// Groups the persisted route by zone and joins distinct boss names. Zones without a
    /// pinned entry are omitted; the screen renders its own "not pinned" row.
    /// </summary>
    public static IReadOnlyList<ApBossRouteRow> Rows(ApLedgerBossRoute? route)
    {
        if (route == null || route.Entries.Count == 0)
            return Array.Empty<ApBossRouteRow>();

        var rows = new List<ApBossRouteRow>();
        for (var zone = FirstZone; zone <= LastZone; zone++)
        {
            var names = new List<string>();
            foreach (var entry in route.Entries
                         .Where(entry => entry.Phase == zone)
                         .OrderBy(entry => entry.StageIndex)
                         .ThenBy(entry => entry.Theme))
            {
                var name = (entry.Name ?? string.Empty).Trim();
                if (name.Length == 0)
                    continue;

                if (!names.Contains(name, StringComparer.Ordinal))
                    names.Add(name);
            }

            if (names.Count > 0)
                rows.Add(new ApBossRouteRow(zone, string.Join(" / ", names)));
        }

        return rows;
    }

    /// <summary>True when a persisted route belongs to the supplied live run identity.</summary>
    public static bool IsCurrentRun(ApLedgerBossRoute? route, string? runId)
    {
        if (route == null || string.IsNullOrEmpty(route.RunId))
            return false;

        return string.Equals(route.RunId, runId ?? string.Empty, StringComparison.Ordinal);
    }

    /// <summary>Compact F1 text: <c>runId/source:zone-entries</c>.</summary>
    public static string Describe(ApLedgerBossRoute? route)
    {
        if (route == null || route.Entries.Count == 0)
            return "route=none";

        var text = new StringBuilder();
        text.Append("route=");
        text.Append(route.RunId.Length == 0 ? "none" : route.RunId);
        text.Append("/entries:");
        text.Append(route.Entries.Count);

        foreach (var row in Rows(route))
        {
            text.Append("/z");
            text.Append(row.Zone);
            text.Append(':');
            text.Append(row.Bosses.Replace(" ", string.Empty));
        }

        return text.ToString();
    }
}
