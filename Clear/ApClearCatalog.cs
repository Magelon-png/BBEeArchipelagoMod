using System;
using System.Collections.Generic;
using System.Linq;

namespace BbEeArchipelagoMod.Clear;

/// <summary>
/// Frozen V1 run-clear contract (#83): the 17 player characters and the canonical
/// <c>bbee_&lt;actorId&gt;_clear</c> location keys. The world already ships every numeric id,
/// so this catalog is the mod-side validation and the #73 drift advertisement.
/// </summary>
public static class ApClearCatalog
{
    /// <summary>The V1 goal: three characters cleared at least once in this seed+slot.</summary>
    public const int GoalCharacterCount = 3;

    /// <summary>
    /// Progressive Zone Access copies required for the clear condition (#140 owner
    /// decision). The AP world gates every clear location at this threshold, one more
    /// than entering zone 4. A Normal run still finishes zone 4 with three copies in
    /// game, but the goal waits for the fourth copy.
    /// </summary>
    public const int RequiredZoneAccessCopies = 4;

    private static readonly int[] ActorIdsInternal =
    {
        100101, // Ragna the Bloodedge
        100201, // Jin Kisaragi
        100301, // Noel Vermillion
        100401, // Rachel Alucard
        100501, // Taokaka
        101101, // Hakumen
        101401, // Hazama
        101801, // Platinum the Trinity
        102201, // Bullet
        102501, // Kokonoe
        102801, // Lambda-No.11-
        102901, // Hibiki Kohaku
        103101, // Naoto Kurogane
        103401, // Es
        103501, // Mai Natsume
        103701, // ICEY
        103801  // The Prisoner
    };

    public static IReadOnlyList<int> ActorIds { get; } = Array.AsReadOnly(ActorIdsInternal);

    /// <summary>The canonical clear location key, or an empty string for an invalid actor.</summary>
    public static string LocationKey(int actorId)
        => actorId <= 0 ? string.Empty : $"bbee_{actorId}_clear";

    public static bool IsKnownActor(int actorId) => Array.IndexOf(ActorIdsInternal, actorId) >= 0;

    public static IEnumerable<string> LocationKeys() => ActorIds.Select(LocationKey);
}
