# Seed simulation (issue #44)

> The production world now lives in [`worlds/bbee/`](../../worlds/bbee); this reference
> world and harness are kept for the #44 measured bands. The production acceptance
> matrix is [`tools/apworld/run_generation_tests.py`](../apworld/run_generation_tests.py).
>
> **Frozen at the pre-2.0 catalog.** The reference world still models the five
> `Zone 2..6 Access` items. It intentionally refuses to import against the 4.x catalog,
> which uses one `Progressive Zone Access` family; use the production matrix above for
> current seeds. The item/location counts are derived from the CSVs, not hard-coded.

Deterministic 100-seed simulation of the V1 BBEe region graph, run through the **real
Archipelago 0.6.8 generator, fill and sphere code**. It replaces the design-target sphere
bands in [discovery 38](../discovery/38-archipelago-regions.md) §5.2 with measured bands.

The reference world lives in [`bbee_world/`](bbee_world/). It is a simulation harness, **not**
the production apworld: the production world will reuse the same catalogs, region graph and
rules.

## What it does

* Reads the committed catalogs, never hand-counts:
  * `docs/data/23-item_catalog.csv` (244 definitions)
  * `docs/data/23-potential_items.csv` (171 lines)
  * `docs/data/23-mind_crystals.csv` (42 crystals)
  * `docs/data/24-location_catalog.csv` (356 locations)
  * `docs/data/24-zone_bosses.csv` (8 zone bosses)
* Builds the dynamic entitled actor set from `dlc_owned` and `include_collab_characters`.
* Creates the region graph from discovery 38 §3/§4/§7.1 and the 3-distinct-clear goal.
* Runs one Archipelago generation per seed through `Generate.main` + `Main.main`
  (`--skip_output`), then extracts `MultiWorld.get_spheres()`.
* Writes `docs/data/38-seed_simulation.csv` and prints a summary.

The matrix is `N=17/15/13 × accessibility=full/minimal × difficulty_model=native_heat/forced_max`
= 12 configs × 100 seeds = **1,200 generations**. The 2026-11-25 run completed **1,200/1,200**
with no generation or fill errors. The production V1 world now uses
`difficulty_model: normal` (issue #87); `progressive_entropy` (formerly drafted as
`forced_max`) is reserved for 2.1.0 (#108, #126). This reference harness keeps the
historical matrix — and the historical `native_heat`/`forced_max` config names below — so
the measured `native_heat` bands stay reproducible.

* N=15 excludes the Rachel and Naoto DLC packs (12 + 10 potential lines); N=13 excludes all
  four PC DLC packs. This matches the #38 §4.5 arithmetic examples.
* `progression_balancing` is 50. In a **single-player** multiworld Archipelago skips
  progression balancing (`Main.py`: `if multiworld.players > 1 ...`), and
  `balance_multiworld_progression` only moves items whose `location.player != player`. The
  solo BBEe slot is therefore a no-PB baseline; in a real multiworld PB can pull BBEe items
  that landed in *other* worlds earlier, but cannot move BBEe's own items within its world.
* `trap_percentage` is 53 (the V1 61/55 split at 116 slots) and `death_link` is false.

## Prerequisites

The harness itself is stdlib-only; **Archipelago is the dependency**. It is pinned to
`0.6.8` (the version validated in discovery 22).

```bash
# 1. Archipelago 0.6.8, outside this repository
git clone --depth 1 --branch 0.6.8 \
  https://github.com/ArchipelagoMW/Archipelago.git /tmp/opencode/Archipelago

# 2. A throwaway environment with the headless generator requirements
python3 -m venv /tmp/opencode/ap-venv
/tmp/opencode/ap-venv/bin/pip install \
  colorama==0.4.6 websockets==13.1 jellyfish==1.2.1 jinja2==3.1.6 \
  schema==0.7.8 platformdirs==4.10.1 orjson==3.11.7 pathspec==1.0.4 \
  certifi==2026.2.25 PyYAML==6.0.3 typing_extensions==4.15.0 bsdiff4==1.2.6
```

The runner sets `SKIP_REQUIREMENTS_UPDATE=1` so Archipelago does not try to install the
full Launcher/Kivy stack. Optional worlds whose third-party dependency is absent are
harmless; the runner fails only if the BBEe reference world itself did not load.

Python 3.11–3.13 is required by Archipelago 0.6.8.

## Exact command

From the repository root:

```bash
/tmp/opencode/ap-venv/bin/python tools/seed_simulation/run_simulation.py
```

Useful overrides:

```bash
# Another Archipelago checkout
/tmp/opencode/ap-venv/bin/python tools/seed_simulation/run_simulation.py \
  --ap-path /path/to/Archipelago

# One config / a shorter seed set
/tmp/opencode/ap-venv/bin/python tools/seed_simulation/run_simulation.py \
  --config n17-full-forced_max --seeds 5

# Trap/DeathLink logic-independence check: trap_percentage=0, death_link=false
/tmp/opencode/ap-venv/bin/python tools/seed_simulation/run_simulation.py \
  --config n17-full-forced_max --seeds 10 --trap-percentage 0 \
  --out /tmp/opencode/trap0.csv
```

The runner installs `bbee_world/` into `<ap-path>/worlds/bbee` as a symlink. If a different
`worlds/bbee` already exists, remove it or pass `--force-world-link`.

## Reproducibility

* Seeds are the fixed set `1..100` (`--seed-start 1`, `--seeds 100`).
* The runner re-execs itself with `PYTHONHASHSEED=0`. Archipelago's fill/sphere code
  iterates sets; pinning the hash seed makes two invocations produce a byte-identical CSV.
* The reference world uses `slot_data`-equivalent options and event items; it does not call
  `state.can_reach(...)` inside entrance rules. Every milestone is an ordinary event item
  (`Post First Run`, `Post Clear`) so AP's region sweep does not need indirect conditions.
  This was the difference between a deterministic and a run-order-dependent fill.

Verify with:

```bash
/tmp/opencode/ap-venv/bin/python tools/seed_simulation/run_simulation.py --out /tmp/check.csv
diff docs/data/38-seed_simulation.csv /tmp/check.csv
```

## CSV columns

| Column | Meaning |
|---|---|
| `config` | `n<N>-<accessibility>-<difficulty_model>` |
| `seed` | the Archipelago seed (1–100) |
| `n` | entitled actor count |
| `starting_character` | the actor precollected for logic |
| `sphere_count` | number of sphere sets that contain real checks |
| `goal_sphere` | first check-sphere index where `victory` is reachable |
| `unreachable_count` | real locations not in any sphere |
| `progression_unreachable` | advancement locations in the unreachable tail |
| `item_count` / `location_count` | item pool vs real locations (`360`, `330`, `300`) |
| `first_char_zone_item_sphere` | first sphere with a character or zone-access item |
| `max_char_zone_item_sphere` | last sphere with a character or zone-access item |
| `sphere_sizes` | check counts per sphere, `\|`-separated |
| `status` | `ok` or `error` |
| `outlier_reason` | why a row misses the old #38 §5.2 design targets |

`goal_sphere` empty + `status=ok` means the goal was not reachable (a hard failure).

## Reference-world notes

* **Mind Upgrade and crystals are `progression | useful`.** The catalog calls them `useful`,
  but `CollectionState` only collects `progression` items (the commodity-classification label
  is consumed by hints/balance). If they stay `useful`, `accessibility: full` cannot protect
  their locations. This is the world contract measured in discovery 38 §5.7.
* **`random` starting character is world-drawn.** Archipelago's built-in `Choice` random
  would pick an unowned DLC actor; `StartingCharacter.from_text` keeps `random` unresolved
  and `generate_early` draws from the entitled set with `multiworld.random`.
* **The starting character is a precollected event (code `None`)**, per discovery 37: it
  never enters `start_inventory` and is never placed.
* **`Post First Run` / `Post Clear` are event items**, connected from every zone 1 / zone 4
  region. `can_use_master`/`can_use_expert`, crystals, mind band 1 and tactics check those
  event items instead of calling `can_reach` in an entrance rule.
* **Victory is the completion rule**, not a location: three distinct clear locations must be
  reachable. It adds no AP location and no item.

## Limitations

* Single BBEe slot only. Multiworld progression balancing, item links and cross-world logic
  are not simulated.
* `native_heat` is the conservative post-first-run/post-clear proxy from #38 §2.4; the exact
  heat thresholds are not modelled (#20).
* `minimal` uses Archipelago's real semantics: once the goal is reachable, advancement items
  may be placed in optional locations that are never reachable. That is why
  `progression_unreachable > 0` is expected under `minimal` and is a hard failure only under
  `full`.
* No runtime game playtest. No game assets, extracted JS or DLLs are read or committed.
