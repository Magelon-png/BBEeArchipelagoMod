# AP world region graph and access rules (#52)

> Issue: [#52](https://github.com/Magelon-png/BBEeArchipelagoMod/issues/52).
> Status: implemented and verified against Archipelago **0.6.8**.
>
> Sibling documents: [skeleton/catalog](50-apworld-skeleton.md),
> [options/starting character](51-apworld-options.md),
> [item pool](53-apworld-items.md), [locations](54-apworld-locations.md),
> [`slot_data`](63-slot-data.md), [packaging](61-apworld-packaging.md).
>
> Design references: [discovery 38 §3/§4/§7.1](../discovery/38-archipelago-regions.md),
> [discovery 44 measured bands](../discovery/38-archipelago-regions.md#57-measured-sphere-distribution-2026-11-25).

## Regions

`Menu` plus six regions per included actor, `Susanoo`, `Extreme Bosses`, six Mind zone
tiers, 39 crystal regions, `Tactics`, and the two milestone event regions.

| Region | Count at N=17 | Contents |
|---|---:|---|
| `Menu` | 1 | no locations |
| `<Actor> Zone 1..6` | 6N = 102 | zone check; zones 1–4 also two zone-boss checks; zone 4 also the clear |
| `Susanoo` | 1 | `bbee_boss_503301` |
| `Extreme Bosses` | 1 | `bbee_boss_503601`, `bbee_boss_503401` |
| `Mind Zone 1..6` | 6 | the raw levels 2..50, split 8/8/8/8/8/9 across the zones |
| `Mind Crystal <id>` | 39 (nine priority bands) | one crystal unlock each; the entrance uses the crystal's band |
| `Tactics` | 1 | ten tactics thresholds |
| `Post First Run` | 1 | event only |
| `Post Clear` | 1 | event only |

Total: `51 + 6N` = **153 / 141 / 129** for N=17/15/13. Since 4.0.0 (#153) N is the
seed's included count; the default `character_selection: all` keeps these values.
Discovery 38 §3.2 predates the
catalog 1.2.0 removals and the #136 Mind tiers (it counted 42 crystal regions, ten Mind
bands and a `victory` region); this graph has 39 crystal regions, six Mind tier regions
and no empty victory region. The topology is otherwise the §3.3 graph.

## Access rules

| Edge / region | Rule |
|---|---|
| `Menu -> char_A_zone_1` | `has(character_item(A))` |
| `char_A_zone_n -> char_A_zone_n+1` | `has("Progressive Zone Access", n)`; zone 6 also `can_use_extreme`. Zones 2–5 need no crystal or Mind Upgrade count. Zone 5 stays open to an Extreme-only seed (the mode ladder may lock Advanced); the difficulty gate is on the Susanoo edge instead |
| any `zone_1 -> Post First Run` | no rule; event item |
| any `zone_4 -> Post Clear` | no rule; event item |
| any `zone_5 -> Susanoo` | `can_use_advanced` (Susanoo is the phase-5 final boss on Advanced) |
| any `zone_6 -> Susanoo` | `not can_use_advanced` (Extreme-only route: Susanoo can be the phase-6 final boss) |
| any `zone_6 -> Extreme Bosses` | no additional rule |
| `Menu -> Mind Zone 1` | `Post First Run` |
| `Mind Zone k-1 -> Mind Zone k` | `has("Progressive Zone Access", k - 1)`; the copy count is contiguous, so a lower count can never skip a tier |
| `Menu -> crystal_<id>` | band 1: `Post First Run`; bands 2–5: the matching zone entry rule; bands 6–9: `Post Clear` (no individual crystal item gate) |
| `Menu -> Tactics` | `Post Clear` |

> **2026-11-30 annotation (#136).** The Mind-level checks follow the raw in-game level and
> are paced by six zone tiers: 2-9 open with `Post First Run`, 10-17 need 1 progressive
> copy, 18-25 two, 26-33 three, 34-41 four and 42-50 five. `Progressive Mind Upgrade`
> copies cap the *effective* level (attrs, slots, effects) and never gate a tier. See
> [`docs/reference/56-mutation-tests.md`](56-mutation-tests.md).
>
> **2026-12-01 annotation (#140).** The five `Zone N Access` items became one
> `Progressive Zone Access` item with five copies; every rule above reads the copy count
> instead of a per-zone item.
>
> **2026-12-15 annotation.** Zone entry no longer requires crystals or effective Mind
> levels; the copy count is the only zone gate. Crystal and Mind Upgrade items keep their
> own band/tier rules and the in-game effective-level cap.

`can_use_advanced` and `can_use_extreme` are always true in V1: the only
supported difficulty model is `normal`, so Normal, Advanced and Extreme are available
from the start. The zone chain is a copy count, not just a per-zone check: two copies
cannot open zone 4 without the copies below them.

## Completion

The goal is an **event**, not a location:

```text
victory_reachable(state) =
    count(A in included) where state.can_reach(clear(A)) >= 3
```

Any single character can clear Normal (zones 1–4), but the **clear location is gated at
four `Progressive Zone Access` copies** (one more than entering zone 4 needs, #140 owner
decision). The goal is therefore equivalent to 3 characters + **4 copies**; it never needs
crystals, Mind Upgrade copies, a zone-5/6 region, the fifth copy, a boss, tactic, potential
line or Extreme. In-game a Normal run can finish zone 4 with three copies; the AP clear
check is conservatively stricter and the player may earn it "early".


## Zone access and crystal pacing

Only the **first** progressive copy is an `early_items` entry (one count); the other four
are normal pool items placed by the fill and the access rules. The copy count is the
chain, so the early pass cannot hand out more than zone 2. Zones 2–5 open with the
**Progressive Zone Access** copies alone, matching the game's own gateway. Mind levels and
crystals are not zone-entry requirements:

| Target zone | Progressive copies |
|---:|---:|
| 2 | 1 |
| 3 | 2 |
| 4 | 3 |
| 5 | 4 |
| 6 | 5 (+ the Extreme gate) |

The 49 Mind-level checks are paced separately by the same zone chain (#136): tier 1
(levels 2-9) opens with `Post First Run` and tier *N* needs *N − 1* progressive copies.
The copy count cannot skip a tier. The tier rule adds no crystal or effective-level
requirement; it only stops all 49 checks from being offered at the first-run milestone.
Because the early copy arrives with the first-run milestone, tiers 1 and 2 open
together after the first run.

Crystal locations are independent of the crystal items: the 39 crystal locations are grouped
into nine priority-ordered bands, and the band's entrance rule follows the
zone pacing. Band 1 needs the first-run milestone, bands 2–5 reuse the matching zone
entry rule (now the Zone Access copies only), and bands 6–9 are post-clear completion
content. This prevents a single high-priority crystal such as `Mind Crystal 42` from
becoming a zone-2 bottleneck. The crystal items remain in the pool as their own unlocks.

## Reading the spoiler: "Unreachable Progression Items"

Under `accessibility: minimal` (the world's default), Archipelago only guarantees that
the **goal** is reachable. Its spoiler can therefore contain an "Unreachable
Progression Items" section. This is expected AP behavior, not a broken seed: optional
advancement items (extra characters, mind crystals, Progressive Mind Upgrades,
`Zone 5/6 Access`) may be placed in locations outside the goal path.

A minimal seed is valid when the playthrough contains the goal items — at least three
characters plus `Zone 2/3/4 Access` — and the completion rule is reachable. The
unreachable list may contain extra characters and optional content; it must not
contain the `Zone 2/3/4 Access` items needed for the 3-clear goal.

For a completionist seed, use `accessibility: full` with
`difficulty_model: normal`. The 100-seed matrix has zero unreachable locations and
zero unreachable progression items under `full`.

## Why no `can_reach` in entrance rules

Discovery 38 proved that `state.can_reach(...)` inside an entrance rule without AP
indirect conditions makes the fill run-order dependent. Milestones are therefore
ordinary event items (`Post First Run`, `Post Clear`). `can_reach` appears only in the
completion rule, where it is evaluated after a sweep and cannot gate an entrance.

## Verification

Rule unit tests cover the character gate, every zone edge, the difficulty availability
rules, Mind tiers, crystals, tactics, shared bosses and victory. The independence test
removes every trap/filler item from `get_all_state()` and asserts the reachable set is
unchanged, so no rule references trap/filler items.

The current acceptance matrix (`tools/apworld/run_generation_tests.py --seeds 100`) is
**600 generations** (N=17/15/13 × full/minimal × normal). The earlier 1,200-seed
run included the retired `native_heat` configs and remains the source of the measured
sphere bands:

- sphere 1 is exactly **3 checks** in every seed;
- `full`: **0** unreachable locations and **0** unreachable progression items;
- `minimal`: the goal is reachable in every seed;
- measured goal spheres: full p50/p90/p95/max = **10 / 12 / 13 / 16**, minimal
  **10 / 12 / 12 / 16**, within the discovery 38 §5.7 bands.

> **2026-11-29 annotation.** Those production numbers are the historical 1,200-seed baseline. The
> fresh production measurement (610 rows, 2026-11-29, 1.2.0 catalog with the #117 crystal zone
> rules) is goal p50=5, p90=7, p95=8, max=10; see
> [`docs/reference/55-generation-tests.md`](55-generation-tests.md).

The old §5.2 bands (goal by sphere 8, all locations by 15) are superseded; the script
reports them and fails only on graph regressions.
