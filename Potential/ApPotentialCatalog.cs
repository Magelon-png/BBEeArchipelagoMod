using System;
using System.Collections.Generic;

namespace BbEeArchipelagoMod.Potential;

/// <summary>One normal <c>BaseActorPotentialConf</c> line: the AP item identity (#76).</summary>
public readonly record struct ApPotentialLine(int ActorId, int OrderId)
{
    public override string ToString() => $"{ActorId}:{OrderId}";
}

/// <summary>
/// The frozen V1 potential-line catalog (171 normal <c>(actorId, orderId)</c> pairs),
/// generated from <c>docs/data/23-potential_items.csv</c> (discovery 11 §3.2 and
/// discovery 23 §4). The world owns the numeric ids and publishes the matching
/// <c>slot_data.item_ids</c> / <c>location_ids</c> maps; this list is only the mod-side
/// validation set, exactly like <see cref="Mind.ApMindCatalog"/> is for crystals.
///
/// Order <c>99</c> is the vanilla "Potential Unleashed" damage filler. It is deliberately
/// absent: #76 gates that filler behind an unlocked line, and the V1 world does not ship
/// order-99 items (discovery 23 §4.5, amended by #76).
/// </summary>
public static class ApPotentialCatalog
{
    public static readonly IReadOnlyList<ApPotentialLine> Lines = new[]
    {
        new ApPotentialLine(100101, 1),
        new ApPotentialLine(100101, 2),
        new ApPotentialLine(100101, 4),
        new ApPotentialLine(100101, 7),
        new ApPotentialLine(100101, 8),
        new ApPotentialLine(100101, 9),
        new ApPotentialLine(100101, 10),
        new ApPotentialLine(100101, 13),
        new ApPotentialLine(100101, 19),
        new ApPotentialLine(100101, 20),
        new ApPotentialLine(100101, 23),
        new ApPotentialLine(100201, 2),
        new ApPotentialLine(100201, 4),
        new ApPotentialLine(100201, 6),
        new ApPotentialLine(100201, 7),
        new ApPotentialLine(100201, 8),
        new ApPotentialLine(100201, 9),
        new ApPotentialLine(100201, 10),
        new ApPotentialLine(100201, 13),
        new ApPotentialLine(100201, 19),
        new ApPotentialLine(100201, 23),
        new ApPotentialLine(100201, 31),
        new ApPotentialLine(100301, 1),
        new ApPotentialLine(100301, 2),
        new ApPotentialLine(100301, 8),
        new ApPotentialLine(100301, 9),
        new ApPotentialLine(100301, 10),
        new ApPotentialLine(100301, 13),
        new ApPotentialLine(100301, 19),
        new ApPotentialLine(100301, 23),
        new ApPotentialLine(100301, 31),
        new ApPotentialLine(100401, 1),
        new ApPotentialLine(100401, 2),
        new ApPotentialLine(100401, 7),
        new ApPotentialLine(100401, 8),
        new ApPotentialLine(100401, 9),
        new ApPotentialLine(100401, 13),
        new ApPotentialLine(100401, 19),
        new ApPotentialLine(100401, 21),
        new ApPotentialLine(100401, 22),
        new ApPotentialLine(100401, 23),
        new ApPotentialLine(100401, 31),
        new ApPotentialLine(100401, 32),
        new ApPotentialLine(100501, 2),
        new ApPotentialLine(100501, 3),
        new ApPotentialLine(100501, 4),
        new ApPotentialLine(100501, 7),
        new ApPotentialLine(100501, 8),
        new ApPotentialLine(100501, 9),
        new ApPotentialLine(100501, 15),
        new ApPotentialLine(100501, 19),
        new ApPotentialLine(100501, 21),
        new ApPotentialLine(100501, 33),
        new ApPotentialLine(101101, 1),
        new ApPotentialLine(101101, 4),
        new ApPotentialLine(101101, 7),
        new ApPotentialLine(101101, 9),
        new ApPotentialLine(101101, 10),
        new ApPotentialLine(101101, 13),
        new ApPotentialLine(101101, 19),
        new ApPotentialLine(101101, 21),
        new ApPotentialLine(101101, 22),
        new ApPotentialLine(101101, 23),
        new ApPotentialLine(101401, 1),
        new ApPotentialLine(101401, 2),
        new ApPotentialLine(101401, 3),
        new ApPotentialLine(101401, 7),
        new ApPotentialLine(101401, 8),
        new ApPotentialLine(101401, 9),
        new ApPotentialLine(101401, 13),
        new ApPotentialLine(101401, 23),
        new ApPotentialLine(101401, 31),
        new ApPotentialLine(101801, 1),
        new ApPotentialLine(101801, 7),
        new ApPotentialLine(101801, 8),
        new ApPotentialLine(101801, 9),
        new ApPotentialLine(101801, 13),
        new ApPotentialLine(101801, 19),
        new ApPotentialLine(101801, 20),
        new ApPotentialLine(101801, 31),
        new ApPotentialLine(101801, 39),
        new ApPotentialLine(102201, 1),
        new ApPotentialLine(102201, 4),
        new ApPotentialLine(102201, 7),
        new ApPotentialLine(102201, 8),
        new ApPotentialLine(102201, 13),
        new ApPotentialLine(102201, 19),
        new ApPotentialLine(102201, 21),
        new ApPotentialLine(102201, 31),
        new ApPotentialLine(102201, 34),
        new ApPotentialLine(102201, 36),
        new ApPotentialLine(102201, 37),
        new ApPotentialLine(102501, 1),
        new ApPotentialLine(102501, 2),
        new ApPotentialLine(102501, 3),
        new ApPotentialLine(102501, 7),
        new ApPotentialLine(102501, 8),
        new ApPotentialLine(102501, 9),
        new ApPotentialLine(102501, 10),
        new ApPotentialLine(102501, 13),
        new ApPotentialLine(102501, 19),
        new ApPotentialLine(102801, 1),
        new ApPotentialLine(102801, 2),
        new ApPotentialLine(102801, 4),
        new ApPotentialLine(102801, 7),
        new ApPotentialLine(102801, 8),
        new ApPotentialLine(102801, 9),
        new ApPotentialLine(102801, 10),
        new ApPotentialLine(102801, 13),
        new ApPotentialLine(102801, 19),
        new ApPotentialLine(102801, 21),
        new ApPotentialLine(102801, 22),
        new ApPotentialLine(102801, 23),
        new ApPotentialLine(102901, 1),
        new ApPotentialLine(102901, 2),
        new ApPotentialLine(102901, 4),
        new ApPotentialLine(102901, 7),
        new ApPotentialLine(102901, 8),
        new ApPotentialLine(102901, 9),
        new ApPotentialLine(102901, 10),
        new ApPotentialLine(102901, 15),
        new ApPotentialLine(102901, 19),
        new ApPotentialLine(102901, 21),
        new ApPotentialLine(102901, 22),
        new ApPotentialLine(102901, 24),
        new ApPotentialLine(103101, 1),
        new ApPotentialLine(103101, 2),
        new ApPotentialLine(103101, 7),
        new ApPotentialLine(103101, 8),
        new ApPotentialLine(103101, 13),
        new ApPotentialLine(103101, 19),
        new ApPotentialLine(103101, 20),
        new ApPotentialLine(103101, 23),
        new ApPotentialLine(103101, 38),
        new ApPotentialLine(103101, 39),
        new ApPotentialLine(103401, 1),
        new ApPotentialLine(103401, 2),
        new ApPotentialLine(103401, 7),
        new ApPotentialLine(103401, 8),
        new ApPotentialLine(103401, 13),
        new ApPotentialLine(103401, 18),
        new ApPotentialLine(103401, 19),
        new ApPotentialLine(103401, 21),
        new ApPotentialLine(103401, 22),
        new ApPotentialLine(103401, 23),
        new ApPotentialLine(103501, 3),
        new ApPotentialLine(103501, 4),
        new ApPotentialLine(103501, 7),
        new ApPotentialLine(103501, 8),
        new ApPotentialLine(103501, 9),
        new ApPotentialLine(103501, 13),
        new ApPotentialLine(103501, 17),
        new ApPotentialLine(103501, 19),
        new ApPotentialLine(103501, 29),
        new ApPotentialLine(103701, 1),
        new ApPotentialLine(103701, 2),
        new ApPotentialLine(103701, 3),
        new ApPotentialLine(103701, 4),
        new ApPotentialLine(103701, 5),
        new ApPotentialLine(103701, 8),
        new ApPotentialLine(103701, 9),
        new ApPotentialLine(103701, 10),
        new ApPotentialLine(103701, 11),
        new ApPotentialLine(103701, 12),
        new ApPotentialLine(103801, 1),
        new ApPotentialLine(103801, 7),
        new ApPotentialLine(103801, 13),
        new ApPotentialLine(103801, 23),
        new ApPotentialLine(103801, 39),
        new ApPotentialLine(103801, 40),
        new ApPotentialLine(103801, 41)
    };

    public static IReadOnlySet<ApPotentialLine> LineSet { get; } = new HashSet<ApPotentialLine>(Lines);

    public static bool IsKnownLine(int actorId, int orderId)
        => LineSet.Contains(new ApPotentialLine(actorId, orderId));

    public static bool IsKnownLine(ApPotentialLine line) => LineSet.Contains(line);

    /// <summary>The 17 PC actors that own at least one normal line.</summary>
    public static IReadOnlySet<int> ActorIds { get; } = BuildActorIds();

    private static IReadOnlySet<int> BuildActorIds()
    {
        var actors = new HashSet<int>();
        foreach (var line in Lines)
            actors.Add(line.ActorId);
        return actors;
    }
}
