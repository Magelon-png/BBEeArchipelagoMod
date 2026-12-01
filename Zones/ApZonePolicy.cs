using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace BbEeArchipelagoMod.Zones;

/// <summary>Decision for a live phase transition (#78).</summary>
public enum ApZoneTransitionDecision
{
    /// <summary>The next zone is unlocked (or the run is unknown); let vanilla continue.</summary>
    Allow,

    /// <summary>The finished phase is the run's final phase; the vanilla clear is correct.</summary>
    Clear,

    /// <summary>The next zone is locked; end the run with a hostile quit.</summary>
    Locked
}

/// <summary>Decision for a restored or entered current phase (#78).</summary>
public enum ApZoneRestoreDecision
{
    /// <summary>The current zone is zone 1 or unlocked.</summary>
    Allow,

    /// <summary>The current zone is locked; end the run with a hostile quit.</summary>
    Locked
}

/// <summary>
/// Pure zone-access rules (#78/#140). Zone 1 is always free; zones 2..6 derive from the
/// ledger-owned Progressive Zone Access copy count (copy N unlocks zone N+1). The final
/// phase of the run's own dungeon is a vanilla clear, so a Normal run never needs the
/// fourth copy and a Master run never needs the fifth. The JavaScript gate mirrors this
/// table; the C# side owns the diagnostics, the item validation and the tests.
/// </summary>
public static class ApZonePolicy
{
    /// <summary>True when the zone may be entered (zone 1 is always free).</summary>
    public static bool IsZoneUnlocked(int zone, IReadOnlyCollection<int>? unlocked)
    {
        if (!ApZoneCatalog.IsValidZone(zone))
            return false;

        if (zone == ApZoneCatalog.FirstZone)
            return true;

        return unlocked != null && unlocked.Contains(zone);
    }

    /// <summary>
    /// Evaluates finishing <paramref name="currentZone"/> of a dungeon whose final phase
    /// is <paramref name="maxPhase"/>.
    /// </summary>
    public static ApZoneTransitionDecision EvaluateTransition(
        int currentZone,
        int maxPhase,
        IReadOnlyCollection<int>? unlocked)
    {
        // An unknown run/dungeon must never force a loss.
        if (currentZone <= 0 || maxPhase <= 0)
            return ApZoneTransitionDecision.Allow;

        // The final phase ends the run (WinQuit / Phase6FinalQuit) and needs no further
        // access item. This is why Normal ends at zone 4 without Zone 5 Access.
        if (currentZone >= maxPhase)
            return ApZoneTransitionDecision.Clear;

        var nextZone = currentZone + 1;
        return IsZoneUnlocked(nextZone, unlocked)
            ? ApZoneTransitionDecision.Allow
            : ApZoneTransitionDecision.Locked;
    }

    /// <summary>
    /// Evaluates the zone of a room that is about to start (run entry or restore).
    /// The save's <c>currentPhase</c> never grants a zone.
    /// </summary>
    public static ApZoneRestoreDecision EvaluateRestore(
        int currentZone,
        IReadOnlyCollection<int>? unlocked)
    {
        if (currentZone <= 0)
            return ApZoneRestoreDecision.Allow;

        return IsZoneUnlocked(currentZone, unlocked)
            ? ApZoneRestoreDecision.Allow
            : ApZoneRestoreDecision.Locked;
    }

    /// <summary>
    /// Canonical, ordered zone set (2..6 only). The watcher signature and the JS push
    /// both use this shape.
    /// </summary>
    public static IReadOnlyList<int> Normalize(IEnumerable<int>? zones)
    {
        if (zones == null)
            return Array.Empty<int>();

        return zones
            .Where(zone => zone is >= 2 and <= 6)
            .Distinct()
            .OrderBy(zone => zone)
            .ToArray();
    }

    /// <summary>
    /// Stable arm signature. An enabled empty set must not collapse to the empty string
    /// (the #76 regression that left the JS module inert).
    /// </summary>
    public static string PlanSignature(bool enabled, IEnumerable<int>? zones)
    {
        if (!enabled)
            return "disabled";

        var ordered = Normalize(zones);
        var builder = new System.Text.StringBuilder("zones:");
        for (var index = 0; index < ordered.Count; index++)
        {
            if (index > 0)
                builder.Append(',');
            builder.Append(ordered[index].ToString(CultureInfo.InvariantCulture));
        }

        return builder.ToString();
    }
}
