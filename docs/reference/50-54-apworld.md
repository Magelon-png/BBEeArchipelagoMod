# AP world implementation — issues #50–#54

> Issues: [#50](https://github.com/Magelon-png/BBEeArchipelagoMod/issues/50) skeleton/catalog,
> [#51](https://github.com/Magelon-png/BBEeArchipelagoMod/issues/51) options/starting character,
> [#52](https://github.com/Magelon-png/BBEeArchipelagoMod/issues/52) regions/rules,
> [#53](https://github.com/Magelon-png/BBEeArchipelagoMod/issues/53) item pool,
> [#54](https://github.com/Magelon-png/BBEeArchipelagoMod/issues/54) locations.
>
> Design references: [discovery 23](../discovery/23-archipelago-items.md),
> [discovery 24](../discovery/24-archipelago-locations.md),
> [discovery 37](../discovery/37-universal-tracker.md),
> [discovery 38](../discovery/38-archipelago-regions.md).
>
> Status: implemented and tested against Archipelago **0.6.8**. This is the production
> world; `tools/seed_simulation/bbee_world/` remains the #44 simulation reference.

## Package layout

```
worlds/bbee/
  __init__.py        exports BbEeWorld
  archipelago.json   game / minimum_ap_version / world_version / compatible_version
  world.py           the World class and generation steps
  options.py         player options
  data.py            generated static catalog and derived indexes
  regions.py         region creation
  locations.py       location creation and region assignment
  rules.py           access rules, connections and completion
  items.py           item classes, classifications and pool composition
  slot_data.py       slot_data builder, validator and UT restore
  version.py         schema / catalog / world versions
  README.md          shipped world readme
  CHANGELOG.md       shipped changelog
  test/              AP WorldTestBase and catalog/pool/rule/schema tests
```

## Static catalog (#50)

`worlds/bbee/data.py` is generated from the committed catalogs:

| Catalog | Rows | Use |
|---|---:|---|
| `docs/data/23-item_catalog.csv` | 241 | `item_name_to_id`, definitions, classifications |
| `docs/data/23-potential_items.csv` | 171 | per-actor potential item lines |
| `docs/data/23-mind_crystals.csv` | 42 | crystal item/location pairs |
| `docs/data/24-location_catalog.csv` | 360 | `location_name_to_id`, families, actor |
| `docs/data/24-zone_bosses.csv` | 8 | zone 1–4 boss pairs |

The generated blocks are Python tuples, not CSV reads: an `.apworld` is a zip and must
not depend on a repository checkout at runtime. The source of truth is still the CSV:

```bash
python tools/apworld/generate_world_data.py --write   # regenerate
python tools/apworld/generate_world_data.py --check   # fail on drift
```

The world fails to import if the catalog contract is broken (counts, unique names/ids,
retired ids `6200018` / `6307001`, zone-boss pairs, mind levels 1–50, tactics
15..150). `test_catalog.py` re-reads the CSVs and compares every row; the generator
`--check` is also part of CI.

## Options, entitled set and starting character (#51)

| Option | Default | Notes |
|---|---|---|
| `accessibility` | `minimal` | V1 conservative default; `full` is recommended with `forced_max` |
| `dlc_owned` | `[]` | player-declared PC DLC tags: Rachel, Hazama, Bullet, Naoto |
| `include_collab_characters` | `true` | ICEY 103701 and The Prisoner 103801 |
| `difficulty_model` | `native_heat` | or `forced_max` (#20) |
| `starting_character` | `random` | or an actor id; resolved in `generate_early` |
| `trap_percentage` | `53` | weights traps vs filler; never logic |
| `death_link` | `false` | standard AP mixin; never logic |

The entitled set is `N = 17` minus unowned DLC and, when disabled, the two collab
characters: **17 / 15 / 13** for all DLC / two DLC / no DLC. The actor set is always
non-empty in valid YAML (11 base actors remain even with no DLC and no collab).

The committed player template is
[`tools/apworld/templates/bbee.yaml`](../../tools/apworld/templates/bbee.yaml); a test
asserts it covers every option and the intended defaults (`minimal` accessibility,
`native_heat`, `random` starting character, 53% traps, all collab characters).

`starting_character: random` is **not** AP's built-in choice resolver: that resolver
can pick an unowned DLC actor. `StartingCharacter` keeps `0` as the sentinel and
`generate_early` draws from the entitled set with `world.random`. An explicit actor
outside the entitled set raises `OptionError`. The draw is deterministic for the same
`(seed, slot)` and independent across slots.

The starting actor is precollected as an **event item** (`code is None`), never placed
in `itempool` and never written to `start_inventory`. The mod grants the actor from
`slot_data.starting_character` at the login seam.

## Region graph and rules (#52)

`Menu` plus six regions per entitled actor, `Susanoo`, `Expert Bosses`, ten mind bands,
42 crystal regions, `Tactics`, and the two milestone event regions.

| Edge / region | Rule |
|---|---|
| `Menu -> char_A_zone_1` | `has(character_item(A))` |
| `char_A_zone_n -> char_A_zone_n+1` | `has(Zone <n+1> Access)`; zone 5 also `can_use_master`; zone 6 also `can_use_expert` |
| any `zone_1 -> Post First Run` | no rule; event item |
| any `zone_4 -> Post Clear` | no rule; event item |
| any `zone_5 -> Susanoo` | no additional rule |
| any `zone_6 -> Expert Bosses` | no additional rule |
| `Menu -> mind_band_1` | 1 Progressive Mind Upgrade + `Post First Run` |
| `mind_band_k-1 -> mind_band_k` | `has(Progressive Mind Upgrade, k)` |
| `Menu -> crystal_<id>` | crystal item + `Post First Run` |
| `Menu -> Tactics` | `Post Clear` |
| completion | three distinct clear locations reachable |

`can_use_master` is `forced_max or Post First Run`; `can_use_expert` is
`forced_max or Post Clear`. **No entrance rule calls `state.can_reach(...)`**; the
milestones are ordinary event items, which is the determinism fix from #44. `can_reach`
appears only in the completion rule, where it is safe.

Region count is `58 + 6N` = **160 / 148 / 136** for N=17/15/13. Discovery 38 §3.2
counts 161 at N=17 because it also lists a `victory` region. Here victory is the
completion rule, not a region: it owns no locations and no items, so an empty victory
region would be noise. The topology is otherwise identical.

## Item pool and dynamic-N budget (#53)

Per seed:

```
(N - 1) character items
+ 5 zone-access items (zones 2..6)
+ every entitled actor's normal potential lines
+ 10 Progressive Mind Upgrade copies
+ 42 mind crystals
+ traps + filler = 14N - 122 + E
```

`E` is the excluded actors' normal potential-line count. The formula follows from
`locations = 15N + 105`; the tests read the catalog and verify it for N=17/15/13:

| N | Locations | Item pool | Traps + filler | Default traps/filler |
|---:|---:|---:|---:|---:|
| 17 | 360 | 360 | 116 | 61 / 55 |
| 15 | 330 | 330 | 110 | 58 / 52 |
| 13 | 300 | 300 | 102 | 54 / 48 |

Trap copies split over the three duration tiers using the catalog weights
(27/20/14); filler splits over EP / Repair Kit (28/27). `trap_percentage=0` is all
filler and `100` is all traps; neither changes logic. `get_filler_item_name` returns
Exchange Points, a repeatable filler.

Classification contract:

| Family | Classification |
|---|---|
| characters, zone access | `progression` |
| Progressive Mind Upgrade, mind crystals | `progression | useful` |
| potential lines | `useful` |
| traps | `trap` |
| filler | `filler` |

The mind/crystal override is required because `CollectionState` only collects
advancement items and `accessibility: full` only protects them (discovery 38 §5.7.5).

## Location catalog and assignment (#54)

| Family | Count | Region |
|---|---:|---|
| zones | 6N | the actor's zone region |
| zone bosses | 8N (2 per zone 1–4) | the matching zone region |
| clears | N | zone 4 region |
| shared bosses | 3 | `Susanoo` (503301) or `Expert Bosses` (503601, 503401) |
| mind levels | 50 | `Mind Band 1..10`, five levels each |
| tactics | 10 | `Tactics` |
| crystals | 42 | one `Mind Crystal <id>` region each |
| milestone events | 2 | address `None`, not in the item pool |

An excluded actor's six zone regions, 15 locations, character item and potential lines
are all omitted together; no orphan location or region remains. The tests compare the
created names against the catalog for N=17/15/13 and assert exactly one region per
location.

## Verification

`worlds/bbee/test` (run inside an AP 0.6.8 checkout):

```
145 passed, 6245 subtests passed
```

It covers the catalog/CSV match, entitled sets and the 100-seed starting draw,
locations and region assignment, the dynamic-N budget, every rule family, the
`slot_data` schema and the fast generation smoke test.

The acceptance matrix is `tools/apworld/run_generation_tests.py`:

```bash
/tmp/opencode/ap-venv/bin/python tools/apworld/run_generation_tests.py --seeds 100
```

Result on 2026-11-26: **1,200/1,200 generations** (N=17/15/13 × full/minimal ×
native_heat/forced_max), item count == location count everywhere, sphere 1 exactly
three checks, zero unreachable locations and zero unreachable progression items under
`full`, and a reachable goal under `minimal`. Measured goal spheres reproduced
discovery 38 §5.7:

| Accessibility | goal p50 | p90 | p95 | max |
|---|---:|---:|---:|---:|
| full | 11 | 16 | 17 | 22 |
| minimal | 11 | 15 | 17 | 21 |

The script reports the old bands and fails on graph regressions; the exact 100-seed
result is a build artifact, not committed data.

## Deliberate differences from the reference world

1. **Victory is a completion rule, not a region.** Region count `58 + 6N`.
2. **`slot_data` publishes placed characters, not the full entitled set.** `characters`
   is the N−1 item actors; `starting_character` is separate (discovery 23 §10.1).
3. **`trap_percentage` is in `slot_data.options`.** It is logic-neutral but lets UT
   regenerate the same pool split.
4. **The static catalog is generated into `data.py`.** The world does not read CSVs at
   runtime; the committed CSVs remain the source of truth.
