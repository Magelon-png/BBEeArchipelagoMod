# AP world item pool and dynamic-N budget (#53)

> Issue: [#53](https://github.com/Magelon-png/BBEeArchipelagoMod/issues/53).
> Status: implemented and verified against Archipelago **0.6.8**. The filler expansion
> (AP / Fragmented Mind) landed with [#80](80-buffered-filler.md); all four filler kinds
> now ship in the `dev` world.
>
> Sibling documents: [skeleton/catalog](50-apworld-skeleton.md),
> [options/starting character](51-apworld-options.md),
> [regions/rules](52-apworld-regions.md), [locations](54-apworld-locations.md),
> [`slot_data`](63-slot-data.md), [packaging](61-apworld-packaging.md).
>
> Design references: [discovery 23](../discovery/23-archipelago-items.md),
> [discovery 38 §4.5/§5.7](../discovery/38-archipelago-regions.md).

## Composition

Per seed:

```
(N - 1) character items
+ 5 zone-access items (zones 2..6)
+ every entitled actor's normal potential lines
+ 10 Progressive Mind Upgrade copies
+ 42 mind crystals
+ traps + filler = 14N - 122 + E
```

`E` is the excluded actors' normal potential-line count. The starting actor's
character item is precollected (never placed), but all of its potential lines stay in
the pool because the actor is owned.

## Budget

The formula follows from `locations = 15N + 105`:

| N | Locations | Item pool | Traps + filler | Default traps/filler (50/50) |
|---:|---:|---:|---:|---:|
| 17 | 360 | 360 | 116 | 58 / 58 |
| 15 | 330 | 330 | 110 | 55 / 55 |
| 13 | 300 | 300 | 102 | 51 / 51 |

Excluding an actor removes its 15 locations, its character item and its potential
lines together. The trap/filler copies absorb the remainder, so the pool length is
always the real location count. A negative remainder is an explicit `OptionError`.

The production default `trap_percentage` is **50**, which yields a 58/58 split at 116
slots (and 55/55 at 110, 51/51 at 102). This supersedes the 53% draft in the discovery
documents. `trap_percentage=0` makes every remaining slot filler; `100` makes every
slot a trap. Neither changes logic.

## Splits and classifications

Trap copies split over the three duration tiers using the catalog weights
(27/20/14). Filler splits over Exchange Points / Repair Kit / AP / Fragmented Mind
using largest-remainder weights **28/27/14/14**, so the parts always sum to the budget.
Exchange Points are +200 per receipt, a Repair Kit is +1 usable run healing flask, AP is
the game's Mind Upgrade currency (+10000 per receipt) and Fragmented Mind is the Mind
Crystal upgrade currency (+2 per receipt).

| Family | Classification |
|---|---|
| characters, zone access | `progression` |
| Progressive Mind Upgrade, mind crystals | `progression | useful` |
| potential lines | `useful` |
| traps | `trap` |
| filler | `filler` |

The mind/crystal override is required because `CollectionState` only collects
advancement items and `accessibility: full` only protects them (discovery 38 §5.7.5).
Crystal items no longer gate their own locations: the 42 crystal locations are grouped
into nine priority-ordered bands of five, and zones 2–5 count the crystal items (five
per preceding zone). The items therefore remain `progression | useful` so the fill and
`full` protect the five-per-zone budget.
`get_filler_item_name` returns Exchange Points, the first repeatable filler, for
core-driven pool replacements; the four-way split is used for the generated pool.

## Verification

The item tests build N=17/15/13 worlds and assert:

- item count equals the real location count (360/330/300);
- `T + F = 14N − 122 + E` and the default trap/filler splits;
- excluding an actor removes its character item and potential lines;
- every pool name is a catalog definition with the catalog id;
- the classification contract above;
- `trap_percentage=0` is all filler and `100` is all traps;
- the four filler weights split without a remainder;
- the starting actor's item is absent while its potential lines are present.

A catalog test also reads `23-item_catalog.csv`, `23-potential_items.csv` and
`24-location_catalog.csv` directly and recomputes the N=17/15/13 budget, so the counts
come from the committed tables, not from hard-coded constants.
