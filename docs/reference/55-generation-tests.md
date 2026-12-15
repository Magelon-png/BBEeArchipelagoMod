# Generation test suite (#55)

> Issue: [#55](https://github.com/Magelon-png/BBEeArchipelagoMod/issues/55).
> Status: implemented and smoke-verified against Archipelago **0.6.8**; the
> 100-seed acceptance run is the release gate.
>
> Sibling documents: [skeleton/catalog](50-apworld-skeleton.md),
> [options](51-apworld-options.md), [regions/rules](52-apworld-regions.md),
> [item pool](53-apworld-items.md), [locations](54-apworld-locations.md),
> [packaging](61-apworld-packaging.md).
>
> Design references: [discovery 38 §5.7 measured bands](../discovery/38-archipelago-regions.md#57-measured-sphere-distribution-2026-11-25),
> [discovery 38 §8.2 assertions](../discovery/38-archipelago-regions.md),
> [`worlds/bbee/rules.py`](../../worlds/bbee/rules.py).

## Commands

There is one documented command story: the fast in-suite test, then the real
acceptance matrix. Both run the world's actual region graph; neither uses a mock
generator.

```bash
# world tests; run inside the Archipelago checkout
AP_TEST_WORLDS=bbee PYTHONHASHSEED=0 /tmp/opencode/ap-venv/bin/python -m pytest worlds/bbee/test -q

# 100-seed acceptance matrix; run from the repository root
PYTHONHASHSEED=0 /tmp/opencode/ap-venv/bin/python tools/apworld/run_generation_tests.py --seeds 100 --out build/apworld-generation.csv
```

The integration environment pairs the Archipelago 0.6.8 checkout with the
throwaway virtual environment shown above. `run_generation_tests.py` links
`worlds/bbee` into that checkout when the link is missing and removes its own
temporary player/output directories afterwards. `build/` is a build artifact.

Useful options: `--config <name>` (repeatable), `--seed-start`, `--seeds`,
`--trap-percentage`, `--ap-path`, `--out`, `--keep-temp`,
`--force-world-link`. A small run such as `--seeds 3` is the smoke check; only
the per-row hard assertions apply to it.

## Hard assertions

Every generated seed is one CSV row. The hard assertions are checked over all
rows and the result is printed as `hard assertions: PASS` or `FAIL` with the
failing row named.

| # | Assertion | Applies to |
|---:|---|---|
| 1 | generation and fill complete without an exception | every row |
| 2 | `item_count == location_count` | every row |
| 3 | sphere 1 contains exactly 3 real checks | every row |
| 4 | no completely empty sphere occurs before the goal sphere | every row |
| 5 | a goal sphere is found (`goal_sphere` not empty) | `full` **and** `minimal` |
| 6 | zero unreachable real locations | `full` |
| 7 | zero unreachable progression items | `full` |
| 8 | regenerating the first seed of a config produces identical graph metrics | first seed of every config |
| 9 | the `trap_percentage=0` / `death_link=false` variants satisfy 1–7 | `n17-full-normal-trap0`, `n17-minimal-normal-trap0`, `min(seeds, 5)` rows each |

Since 4.0.0 (#153) the matrix also runs `n1/n3/n5-<accessibility>-random` with
`character_selection: random` and the matching `character_count`/`goal_character_count`,
so the subtree shapes `15N + 101` are exercised for N=1/3/5 as well as 13/15/17.

Under `minimal`, Archipelago intentionally stops protecting advancement items
once the goal is reachable, so unreachable locations and unreachable progression
items are expected there. That is AP semantics, not a graph error; assertions 6
and 7 are therefore `full`-only.

The loose measured bands are reported and fail the run, but they are sampled
guards, not per-seed assertions:

* goal median ≤ 16, goal maximum ≤ 32, at least 85% of goals by sphere 16;
* at least 85% of character/zone-access items by sphere 24;
* under `full`, at least 85% of seeds finish by sphere 26.

These band checks are skipped when a config has fewer than 10 `ok` rows (the
trap-off spot checks and small `--seeds` smoke runs), because an 85% threshold
over five rows would require 5/5 and turn normal fill variance into a failure.
The per-row hard assertions still run on every row.

### Deliverable mapping

| #55 deliverable | Where it lives |
|---|---|
| pytest generation suite | `worlds/bbee/test/test_generation.py` (alongside the existing world tests) |
| 100-seed acceptance matrix | `tools/apworld/run_generation_tests.py` |
| determinism | first-seed double generation in the script; `test_generation_is_deterministic` in the suite |
| `trap_percentage=0` / `death_link=false` spot check | `-trap0` config variants with `min(seeds, 5)` rows |
| no empty sphere before the goal | raw-sphere scan in `extract_metrics` plus hard assertion 4 |
| goal reachable under `full` | hard assertion 5 (previously only `minimal`) |

The CSV ends with the `deterministic` column: empty for rows that were not
re-generated, `1`/`0` for the first seed of a config.

## Empty-sphere interpretation

`multiworld.get_spheres()` yields a sphere of every filled location, including
address-`None` event locations, and stops at the first sphere that contains no
locations at all (then yields the unreachable set). `extract_metrics` therefore
scans the **raw** sphere sequence, not only the real-check spheres.

* A **completely empty sphere** before the goal is a graph defect: the playable
  graph stopped growing while the goal was still unreachable. This becomes an
  `outlier_reason` and a hard failure.
* An **event-only sphere** is legitimate. `Post First Run` and `Post Clear` are
  address-`None` milestone events whose items unlock later regions (Mind tiers,
  crystals, tactics); they are not checks and must not be counted in
  `sphere_sizes`.
* Event locations are collected before the goal is tested, so an event item that
  shares a sphere with checks contributes exactly as in the real game.
  `goal_sphere` remains an index into the real-check sphere sequence
  (`sphere_sizes`), preserving the measured-band semantics.

Empirical check (2026-11-29, real generator, all six base configs × seeds 1–3):
`Post First Run` always shared sphere 1 with the three real checks, `Post Clear`
always shared a real-check sphere after the goal, no event-only sphere appeared,
and no empty sphere appeared before the goal. Under `minimal`, the first empty
sphere was always the end-of-reachable marker after the goal, followed by the
unreachable set. The implementation keeps the stricter rule above so a future
graph change cannot silently introduce a pre-goal gap.

## Measured bands

The historical design bands are in
[discovery 38 §5.7](../discovery/38-archipelago-regions.md#57-measured-sphere-distribution-2026-11-25);
the current production measurement is below. The script prints the pooled
`full`/`minimal` goal `p50/p90/p95/max` and the per-config pass rates, so the
acceptance CSV can be compared with this table after a run.

### 4.0.1 measurement (2026-12-15)

`python3 tools/apworld/run_generation_tests.py --seeds 100` on the 4.0.1 world (zone
entry uses the Zone Access copies only; Progressive Mind Upgrade/crystals are `useful`):
**1210 rows**, 0 generation/fill errors, **hard assertions PASS**, 0 unreachable under
`full`, and `item_count == location_count` in every row. The matrix includes the
N=17/15/13 normal seeds, the N=1/3/5 random-subset seeds, and the `trap_percentage=0`
spot checks.

| Configuration | Goal sphere min | median | max |
|---|---:|---:|---:|
| n17-full-normal | 3 | 7 | 13 |
| n17-minimal-normal | 3 | 7 | 13 |
| n15-full-normal | 3 | 6 | 10 |
| n15-minimal-normal | 3 | 6 | 11 |
| n13-full-normal | 3 | 6 | 11 |
| n13-minimal-normal | 3 | 6 | 12 |

Pooled over the base configs: **full p50=6, p90=9, p95=10, max=13**; **minimal p50=7,
p90=9, p95=10, max=13**. Sphere 1 remains exactly **three checks** and every seed reaches
its goal. Workflow run `49515224319` (`AP world tests`, workflow_dispatch, 2026-12-15).

### 4.0.0 measurement (2026-12-07)

> Superseded by the 4.0.1 measurement above; kept for the historical band comparison.

`python3 tools/apworld/run_generation_tests.py --seeds 100` on the 4.0.0 world
(#153 character subsets, #170 normal-mode regulators removed, #159/#162/#163 catalog
changes): **1210 rows**, 0 generation/fill errors, **hard assertions PASS**, 0
unreachable under `full`, and `item_count == location_count` in every row. The matrix
includes the N=17/15/13 normal seeds, the N=1/3/5 random-subset seeds, and the
`trap_percentage=0` spot checks.

A `normal` seed now places 0 regulators, so ten formerly-progression slots are traps or
filler; that is why the goal spheres moved earlier than 3.0.0 (p50 10 → 8). The six fixed
Escape death / Tactic Rarity copies replace trap/filler slots without changing logic, so
the pooled bands stay within one sphere of the #153/#170 measurement. A
`progressive_entropy` seed still places the derived regulator count.

| Configuration | Goal sphere min | median | max |
|---|---:|---:|---:|
| n17-full-normal | 6 | 11 | 15 |
| n17-minimal-normal | 6 | 10 | 15 |
| n15-full-normal | 6 | 10 | 15 |
| n15-minimal-normal | 6 | 10 | 15 |
| n13-full-normal | 5 | 9 | 15 |
| n13-minimal-normal | 5 | 9 | 15 |
| n1-full-random | 3 | 5 | 8 |
| n1-minimal-random | 3 | 6 | 8 |
| n3-full-random | 5 | 7 | 10 |
| n3-minimal-random | 5 | 7 | 10 |
| n5-full-random | 3 | 7 | 10 |
| n5-minimal-random | 3 | 7 | 12 |

Pooled full/minimal goal: **full p50=8, p90=12, p95=12, max=15**; **minimal p50=8, p90=11,
p95=12, max=15**. The `trap_percentage=0` N=17 rows are 5/5 each with goal median 11.

### 3.0.0 measurement (2026-12-01)

`python3 tools/apworld/run_generation_tests.py --seeds 100` on the 3.0.0 world (optional
`difficulty_unlocks`, default off; 242-item catalog): 610 rows, 0 generation/fill errors,
**hard assertions PASS**. Default seeds do not pool the two unlock items, so the logic is
unchanged; the default 10 `progression` regulators still absorb ten trap/filler slots (a custom count adjusts the split). The separate
`test_generation.py` mode-ladder smoke test generates three `difficulty_unlocks: true`
seeds and proves the goal reachable with both items in the pool.

> **4.0.0 (#170):** a `normal` seed now places **0** regulators, so the ten slots become
> traps/filler. See the 4.0.0 measurement above for the current bands; the table below is
> the historical 3.0.0 measurement.

| Configuration | Goal sphere min | median | max |
|---|---:|---:|---:|
| n17-full-normal | 6 | 10 | 16 |
| n17-minimal-normal | 6 | 10 | 16 |
| n15-full-normal | 6 | 9 | 16 |
| n15-minimal-normal | 4 | 9 | 15 |
| n13-full-normal | 6 | 9.5 | 14 |
| n13-minimal-normal | 6 | 9 | 15 |

Pooled full/minimal goal: **full p50=10, p90=13, p95=13, max=16**; **minimal p50=10,
p90=13, p95=13, max=16**. `full` has 0 unreachable locations and sphere 1 remains three
checks. UT is **6/6**.

### Configurable Progressive Entropy matrix (3.0.0)

`tools/apworld/validate_progressive_entropy_options.py` runs the real generator for
seven configurations and validates each spoiler: the header options, the number of
`Progressive Entropy Reduction` placements and the location total.

| Config | Model | Starting | Step | Copies | Spoiler |
|---|---|---:|---:|---:|---|
| prog-100-10 | progressive_entropy | 100 | 10 | 10 | PASS |
| prog-100-5 | progressive_entropy | 100 | 5 | 20 | PASS |
| prog-50-10 | progressive_entropy | 50 | 10 | 5 | PASS |
| prog-50-5 | progressive_entropy | 50 | 5 | 10 | PASS |
| prog-95-10 | progressive_entropy | 95 | 10 | 10 | PASS |
| prog-0-10 | progressive_entropy | 0 | 10 | 0 | PASS |
| normal-50-5 | normal | 50 | 5 | 0 (effective 100/10) | PASS |

Every spoiler has 356 real placements; the two `Post First Run`/`Post Clear` event
rows are excluded from the count. The unit tests in
[`worlds/bbee/test/test_progressive_entropy_options.py`](../../worlds/bbee/test/test_progressive_entropy_options.py)
cover the option surface, the effective settings, the pool count and `slot_data`
validation.

### 2.2.0 measurement (2026-12-01)

`python3 tools/apworld/run_generation_tests.py --seeds 100` on the 2.2.0 world (10-copy
Progressive Entropy Reduction): 610 rows, 0 generation/fill errors, **hard assertions PASS**. The ten
`useful` regulators absorb ten trap/filler slots, so the spheres shift slightly while the
logic is unchanged.

| Configuration | Goal sphere min | median | max |
|---|---:|---:|---:|
| n17-full-normal | 6 | 11 | 14 |
| n17-minimal-normal | 6 | 11 | 15 |
| n15-full-normal | 7 | 10 | 16 |
| n15-minimal-normal | 7 | 10 | 15 |
| n13-full-normal | 6 | 9 | 14 |
| n13-minimal-normal | 4 | 9 | 13 |

Pooled full/minimal goal: **full p50=10, p90=12, p95=13, max=16**; **minimal p50=10,
p90=12, p95=13, max=15**. `full` has 0 unreachable locations; the goal is reachable in
every seed; sphere 1 remains three checks. The UT run is 6/6.

### 2.0.0 measurement (2026-12-01)

`python3 tools/apworld/run_generation_tests.py --seeds 100` on the 2.0.0 world (issue
#140): 610 rows (six base configs × 100 seeds plus two `trap_percentage: 0` spot
checks × 5 seeds), 0 generation/fill errors, **hard assertions PASS**.

The 2.1.0 run (#126/#108) reproduced this table exactly: `progressive_entropy` is
logic-neutral, so the locations, item pool, spheres, placements and bands are unchanged.

| Configuration | Goal sphere min | median | max |
|---|---:|---:|---:|
| n17-full-normal | 5 | 10 | 15 |
| n17-minimal-normal | 5 | 10 | 14 |
| n15-full-normal | 6 | 10 | 14 |
| n15-minimal-normal | 6 | 10 | 15 |
| n13-full-normal | 5 | 10 | 14 |
| n13-minimal-normal | 5 | 10 | 14 |

Pooled full/minimal goal: **p50=10, p90=13, p95=13, max=15**; sphere 1 is exactly 3
checks in every seed; `full` has 0 unreachable locations and 0 unreachable progression
items; the goal is reachable in every seed. Goal-sphere histogram: `full` 5:2, 6:6,
7:25, 8:27, 9:60, 10:58, 11:44, 12:50, 13:19, 14:13, 15:1; `minimal` 5:2, 6:6, 7:23,
8:34, 9:58, 10:54, 11:49, 12:49, 13:18, 14:11, 15:1. #140 moved the pooled median from
6 to 10 and the max from 11 to 15: one progressive copy is an `early_items` entry, the
other four are normal fill, and the clear condition needs the fourth copy. Sphere 1 still
contains exactly three checks (zone 1 + its two zone bosses). The #142 Giant Slayer gate
(one copy on top of its band-1 milestone) is included in this matrix.

### 1.3.0 measurement (2026-11-30)

Superseded; the 1.3.0 run measured `p50=6, p90=8, p95=8, max=11` with per-config medians
of 6 and minimums of 4. The difference to the 2.0.0 table above is the #140 zone-chain
placement, not a fill change.

## Determinism

Determinism is a property of the world and of the harness, not a one-off result:

* `run_generation_tests.py` re-executes itself with `PYTHONHASHSEED=0` when the
  variable is not already pinned, so set iteration order cannot change a fill.
  This is why the documented commands also set it explicitly.
* No entrance rule calls `state.can_reach(...)`. The milestones are ordinary
  event items (`Post First Run`, `Post Clear`); `can_reach` appears only in the
  completion rule, which is evaluated after a sweep. An unregistered
  `can_reach` inside an entrance rule made the fill run-order dependent in the
  discovery simulation. See [`rules.py`](../../worlds/bbee/rules.py).
* The first seed of every config is generated twice. The compared metrics are
  `starting_character`, `sphere_sizes`, `goal_sphere`, `unreachable_count`,
  `progression_unreachable`, `item_count`, `location_count`,
  `first_char_zone_item_sphere` and `max_char_zone_item_sphere`. A difference is
  a hard failure (`non-deterministic generation`).
* The fast suite test regenerates the same seed and config twice and compares
  both the real sphere-size list and an ordered
  `(sphere index, location name, item name)` placement mapping. It covers seeds
  1 and 2 so the suite stays fast; the script covers the first seed of all eight
  configs in a full matrix run.

## Assets and failure reporting

No test in this suite reads a game asset or requires a game install. The world
ships its catalog as committed Python/CSV data, the generator runs from the
Archipelago checkout, and the only output is the optional CSV under `build/`
(ignored by git). No DLL, extracted JavaScript, save or game data file is
touched.

Every failure names the broken row so the CSV can be filtered directly:

* `n17-full-normal seed 3: item_count != location_count`
* `n17-full-normal seed 3: sphere 1 is not 3 checks`
* `n17-full-normal seed 3: empty sphere before the goal`
* `n17-full-normal seed 3: goal unreachable under full`
* `n17-minimal-normal seed 3: goal unreachable under minimal`
* `n17-full-normal seed 3: unreachable locations under full`
* `n17-full-normal seed 3: progression item unreachable`
* `n17-full-normal seed 1: non-deterministic generation`
* `n17-full-normal: goal median 18 > 16` (config-level band failure)

A generation exception is reported as `N generation/fill errors`; the affected
row has `status=error` and the exception text in `outlier_reason`. The same
`outlier_reason` column records the non-fatal reasons (`no check spheres`,
`sphere 1 has N checks`, `goal unreachable`, unreachable counts, empty sphere)
even when another assertion fails first.
