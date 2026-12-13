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
+ 5 copies of Progressive Zone Access (#140)
+ every included actor's normal potential lines
+ 10 Progressive Mind Upgrade copies
+ 42 mind crystals
+ ceil(starting_minimum_entropy / progressive_entropy_step) regulator copies (#108)
+ 2 mode unlock items when difficulty_unlocks is on (#108 3.0.0)
+ 3 Escape death copies (#162; internal `Reborn`)
+ 3 progressive Tactic Rarity copies (#163)
+ traps + filler = 14N - 132 + E - regulator_copies
```

The regulator count is 10 for the default 100/10 on a `progressive_entropy` seed and 20
for 100/5; `starting_minimum_entropy: 0` places none. A `normal` seed places **0** copies
(#170): it never applies the Entropy floor, so the ten slots stay traps/filler. The 3.0.0
option is documented in [`51-apworld-options.md`](51-apworld-options.md).

`E` is the excluded or unselected actors' normal potential-line count. Since 4.0.0
(#153) `N` is the seed's `included_actors` count, not the options-eligible count; the
default `character_selection: all` keeps the previous composition. The starting actor's
character item is precollected (never placed), but all of its potential lines stay in
the pool because the actor is included.

All five progressive copies are ordinary pool items; only the first is registered in
`early_items` (one count). The four later copies are placed by the normal fill and the
access rules, so the itempool always equals the location count.

Escape death and Tactic Rarity are fixed `useful` families: all copies are always placed,
one copy replaces one trap/filler slot, and no access rule, goal or location depends on
them (Discovery 43/44). A 4.0.0 normal seed therefore has six fewer trap/filler slots than
the pre-#162 budget.

## Budget

The formula follows from `locations = 15N + 101` (catalog 1.2.0 retired the bootstrap
location, Mind level 1 and the three quest-granted crystal locations; #115/#116):

| N | Locations | Item pool | Traps + filler | Default traps/filler (50/50) |
|---:|---:|---:|---:|---:|
| 17 | 356 | 356 | 106 | 53 / 53 |
| 15 | 326 | 326 | 100 | 50 / 50 |
| 13 | 296 | 296 | 92 | 46 / 46 |

With `difficulty_unlocks: true` the two unlock items take two of those trap/filler slots,
so the same rows become 104/98/90 (52/49/45 traps at 50%). A different regulator count
adjusts the same rows: 20 copies (100/5) subtracts another 10, 5 copies (50/10) adds 5,
and `starting_minimum_entropy: 0` adds 10.

Excluding an actor removes its 15 locations, its character item and its potential
lines together. The trap/filler copies absorb the remainder, so the pool length is
always the real location count. A negative remainder is an explicit `OptionError`.

The production default `trap_percentage` is **50**, which yields a 53/53 split at 106
slots (and 50/50 at 100, 46/46 at 92). This supersedes the 53% draft in the discovery
documents. `trap_percentage=0` makes every remaining slot filler; `100` makes every
slot a trap. Neither changes logic.

## Splits and classifications

Trap copies split over the three duration tiers using the catalog weights
(short 27 / burst 20 / run 14). The retired zone trap (`6204002`) is no longer placed
(#159); the burst tier applies 1–5 distinct debuffs for five rooms. Filler splits over
Exchange Points / Repair Kit / AP / Fragmented Mind using largest-remainder weights
**28/27/14/14**, so the parts always sum to the budget.
Exchange Points are +200 per receipt, a Repair Kit is +1 usable run healing flask, AP is
the game's Mind Upgrade currency (+10000 per receipt) and Fragmented Mind is the Mind
Crystal upgrade currency (+2 per receipt).

| Family | Classification |
|---|---|
| characters, Progressive Zone Access, Progressive Entropy Reduction | `progression` |
| Progressive Mind Upgrade, mind crystals | `progression | useful` |
| potential lines, Escape death, Tactic Rarity | `useful` |
| traps | `trap` |
| filler | `filler` |

The mind/crystal override is required because `CollectionState` only collects
advancement items and `accessibility: full` only protects them (discovery 38 §5.7.5).
Crystal items no longer gate their own locations: the 39 crystal locations are grouped
into nine priority-ordered bands, and zones 2–5 count the crystal items (five
per preceding zone). The items therefore remain `progression | useful` so the fill and
`full` protect the five-per-zone budget.
The Progressive Entropy Reduction copies are `progression` so the fill treats them as
advancement (owner decision 2026-12-01), but no access rule or goal checks them.

`get_filler_item_name` returns Exchange Points, the first repeatable filler, for
core-driven pool replacements; the four-way split is used for the generated pool. EP and
Repair Kit are permanent received counts granted again at every individual session start
(#165); AP and Fragmented Mind stay one-shot lobby currencies.

## Name ownership and style

Item display names are either **AP-authored** (`Character: `, `Filler: `, `Trap: `, the
three progressive families, `Advanced Mode`, `Normal Mode`, `Escape death`,
`Tactic Rarity`) or **game-provided** (Potential line and Mind Crystal names). Only AP-authored
names are rewritten; the game-provided ones keep the game's English localization, even
when it looks odd. [`LEXICON.md`](../../LEXICON.md) owns the approved spellings and style
rules (#179); `CatalogNameStyleTest` and `NameStyleGuardTests` enforce them.

## Verification

The item tests build N=17/15/13 worlds and assert:

- the item pool equals the real location count (356/326/296);
- `T + F = 14N − 132 + E` and the default trap/filler splits;
- three Escape death and three Tactic Rarity copies are `useful`, always present and never
  early items;
- excluding an actor removes its character item and potential lines;
- every pool name is a catalog definition with the catalog id;
- the classification contract above;
- `trap_percentage=0` is all filler and `100` is all traps;
- the four filler weights split without a remainder;
- the starting actor's item is absent while its potential lines are present.

A catalog test also reads `23-item_catalog.csv`, `23-potential_items.csv` and
`24-location_catalog.csv` directly and recomputes the N=17/15/13 budget, so the counts
come from the committed tables, not from hard-coded constants.
