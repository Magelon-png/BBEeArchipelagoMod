# AP world packaging and release contract (issue #61)

> Issue: [#61](https://github.com/Magelon-png/BBEeArchipelagoMod/issues/61).
> Build: [`tools/apworld/build_apworld.py`](../../tools/apworld/build_apworld.py).
> Verify: [`tools/apworld/verify_apworld.py`](../../tools/apworld/verify_apworld.py).
> Changelog: [`worlds/bbee/CHANGELOG.md`](../../worlds/bbee/CHANGELOG.md).

## Artifact

`bbee.apworld` is a zip with the layout Archipelago itself produces:

```
bbee/
  __init__.py
  archipelago.json
  data.py
  items.py
  locations.py
  options.py
  regions.py
  rules.py
  slot_data.py
  version.py
  world.py
  README.md
  CHANGELOG.md
```

The manifest is `bbee/archipelago.json`:

```json
{
  "game": "BlazBlue Entropy Effect",
  "minimum_ap_version": "0.6.8",
  "world_version": "1.0.0",
  "compatible_version": 7,
  "authors": ["Magelon-png"]
}
```

`compatible_version: 7` is required by the AP 0.6.8 zip loader. The build script
rejects version mismatches between `archipelago.json` and `worlds/bbee/version.py`,
and refuses `.dll`, `.js`, `.csv`, `.xlsx`, saves, logs and `__pycache__` entries.

## Build and verify

```bash
python tools/apworld/build_apworld.py --out dist/bbee.apworld
python tools/apworld/verify_apworld.py \
  --ap-path /path/to/Archipelago --apworld dist/bbee.apworld
```

`verify_apworld.py` expects no loose `worlds/bbee` directory; it copies the zip into
the AP checkout, starts a fresh Python process with `AP_TEST_WORLDS=bbee`, asserts the
game registers and the static maps are 241/360, then removes the zip. A loose world is
never required.

The build is reproducible: entries are sorted and use a fixed timestamp, and the zip
contains only `.py`, `.json`, `.md`, `.txt`, `.yaml`/`.yml` files. It contains no
game assets, extracted JavaScript, DLLs, game tables or saves.

## Changelog

The shipped changelog is [`worlds/bbee/CHANGELOG.md`](../../worlds/bbee/CHANGELOG.md).
The current release is:

| Version | Date | Summary |
|---|---|---|
| 1.0.0 | 2026-11-26 | First production world: skeleton, catalog, options, starting character, regions/rules, dynamic-N pool, 360 locations, `slot_data` v1, packaging. |

`world_version` is bumped on every release. `catalog_version` is bumped whenever ids
or keys are appended, or a game-table rebalance changes the catalog. Retired ids
(`6200018`, `6307001`) and keys are never reused; append-only, never renumber.

## Compatibility matrix

| Component | Version | Status |
|---|---|---|
| Archipelago generator | **0.6.8** | validated: 1,200/1,200 generations |
| `Archipelago.MultiClient.Net` (mod) | 6.7.1 | compiled/loaded; runtime client acceptance is #72 |
| Universal Tracker | `tracker` branch, UT v0.3.8 (AP 0.6.9) | source-verified design; not run against this world yet |
| Python | 3.11–3.13 | 3.13.5 used for the acceptance matrix |

Known gaps:

* UT v0.3.8 reports AP 0.6.9; a strict `compatibility: 0` room rejects the 0.6.8/0.6.9
  mix. Pin UT and the server together. The world supports `ut_can_gen_without_yaml`.
* `native_heat` approximates Master/Expert unlocks with first-run and first-clear
  milestones (discovery 38 §2.4); `full` is best-effort until the exact heat state is
  available. `forced_max` is deterministic.
* The 3-clear goal is a fixed V1 rule, not an option.
* Multiworld progression balancing and cross-world logic are not part of the
  generation matrix (the reference #44 run documents the solo baseline).

## Release checklist

1. `python tools/apworld/generate_world_data.py --check` — no stale catalog blocks.
2. Run the world tests inside an AP 0.6.8 checkout:
   `AP_TEST_WORLDS=bbee pytest worlds/bbee/test`.
3. Run the acceptance matrix:
   `python tools/apworld/run_generation_tests.py --seeds 100`.
   It must finish 1,200/1,200; sphere 1 is 3; `full` has no unreachable location or
   progression item; `minimal` always reaches the goal.
4. Regenerate/compare the #44 seed-simulation CSV if the catalog changed:
   `python tools/seed_simulation/run_simulation.py` and diff
   `docs/data/38-seed_simulation.csv`.
5. Bump `WORLD_VERSION` in `worlds/bbee/version.py` and `archipelago.json`; add a
   changelog row.
6. `python tools/apworld/build_apworld.py --out dist/bbee.apworld`.
7. `python tools/apworld/verify_apworld.py --ap-path <clean AP 0.6.8> --apworld dist/bbee.apworld`.
8. Run the mod connect test (#72/#73) against a real room and confirm the datapackage
   checksum/`slot_data` maps.
9. Upload `dist/bbee.apworld` as the release artifact. Never commit the binary.

CI ([`.github/workflows/apworld.yml`](../../.github/workflows/apworld.yml)) performs
steps 1, 2, 6 and 7 on every change under `worlds/bbee/`, `tools/apworld/` or
`docs/data/`, and uploads the zip as the `bbee-apworld` artifact.
