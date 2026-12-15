# AP world packaging and release contract (issue #61)

> Issue: [#61](https://github.com/Magelon-png/BBEeArchipelagoMod/issues/61).
> Build: [`tools/apworld/build_apworld.py`](../../tools/apworld/build_apworld.py).
> Validate: [`tools/apworld/validate_apworld.py`](../../tools/apworld/validate_apworld.py).
> Load-only check: [`tools/apworld/verify_apworld.py`](../../tools/apworld/verify_apworld.py).
> Version gate: [`tools/apworld/check_versions.py`](../../tools/apworld/check_versions.py).
> Changelog: [`worlds/bbee/CHANGELOG.md`](../../worlds/bbee/CHANGELOG.md).
> Version policy: [`versioning.md`](versioning.md).

## Artifact

The release artifact is **`bbee.apworld`**. `.apworld` is the required extension;
the file is a ZIP container internally, but it must not be named or uploaded as
`.zip`. The build script rejects a non-`.apworld` output path.

`bbee.apworld` contains the layout Archipelago itself produces:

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
  LICENSE.md
  docs/
    en_BlazBlue Entropy Effect.md
```

The world is MIT-licensed; `worlds/bbee/LICENSE.md` ships as `bbee/LICENSE.md` and the
build fails without it, because the root `LICENSE.md` is not part of the archive.

The player documentation page is required: the build fails when
`worlds/bbee/docs/en_BlazBlue Entropy Effect.md` is missing, and the web host reads a
world's game-info page from `bbee/docs/en_<Game>.md` inside the archive.

The manifest is `bbee/archipelago.json`:

```json
{
  "game": "BlazBlue Entropy Effect",
  "minimum_ap_version": "0.6.8",
  "world_version": "4.0.0",
  "compatible_version": 7,
  "authors": ["Magelon-png"]
}
```

`compatible_version: 7` is required by the AP 0.6.8 `.apworld` loader. The build
script rejects version mismatches between `archipelago.json` and
`worlds/bbee/version.py`, and refuses `.dll`, `.js`, `.csv`, `.xlsx`, saves, logs and
`__pycache__` entries.

## Build and validate

```bash
python tools/apworld/build_apworld.py --out dist/bbee.apworld

# End-to-end: installs only the .apworld, runs the real Generate.py,
# starts the real MultiServer and connects a real AP protocol client.
python tools/apworld/validate_apworld.py \
  --ap-path /path/to/Archipelago --apworld dist/bbee.apworld

# Load-only smoke check
python tools/apworld/verify_apworld.py \
  --ap-path /path/to/Archipelago --apworld dist/bbee.apworld
```

`validate_apworld.py` expects no loose `worlds/bbee` directory. It copies the
`.apworld` into the AP checkout, runs the real `Generate.py` CLI with a player YAML
and a generated seed archive (the seed output is an `AP_*.zip`; the world artifact is
the `.apworld`), starts `MultiServer.py` on the generated multidata, and performs a
real `Connect` handshake. It asserts the `Connected.slot_data` fields and maps, that
`checked ∪ missing` equals `location_ids` (356 on a fresh N=17 seed), sends one valid
location check, reconnects, and verifies the server recorded it. It removes the
installed artifact afterwards.

`verify_apworld.py` is the lighter load-only check: it asserts the game registers and
the static maps match the installed world data (`len(data.ITEM_DEFS)` and
`len(data.LOCATION_DEFS)`), so a catalog append cannot leave it stale.

For a persistent room that the mod can connect to, use the Docker test server:
[`docs/guides/local-test-server.md`](../guides/local-test-server.md). The guide covers
building the `.apworld`, generating a seed, starting the Docker `MultiServer`, and
validating the room with `validate_apworld.py --address`.

The build is reproducible: entries are sorted and use a fixed timestamp, and the
`.apworld` contains only `.py`, `.json`, `.md`, `.txt`, `.yaml`/`.yml` files. It
contains no game assets, extracted JavaScript, DLLs, game tables or saves.

## Changelog

The shipped changelog is [`worlds/bbee/CHANGELOG.md`](../../worlds/bbee/CHANGELOG.md).
The current release is:

| Version | Date | Summary |
|---|---|---|
| 1.0.0 | 2026-11-26 | First production world: skeleton, catalog, options, starting character, regions/rules, dynamic-N pool, 360 locations, `slot_data` v1, packaging. |
| 1.1.0 | 2026-11-27 | `difficulty_model` is `normal` only (#87); `native_heat` retired; the next-minor value (then named `forced_max`, now `progressive_entropy`) reserved; `slot_data` rejects both; zone 5/6 difficulty rules simplified. |
| 1.2.0 | 2026-11-29 | Location set drops to 356 at N=17: level 1 and three quest-granted crystal checks retired; crystal zone rules (#117) and the DLC-aware location counts. |
| 1.2.1 | 2026-11-29 | Default `accessibility` is `full`; no catalog or `slot_data` shape change. |
| 1.3.0 | 2026-11-30 | Mind levels paced by six zone tiers (#136); player-facing option text and a shipped sample YAML (#135/#137); no catalog or `slot_data` shape change. |
| 1.4.0 | 2026-11-30 | Optional `potential_handling` option (#138): `auto_grant` grants the whole received line, `add_to_pool` keeps vanilla one-level-at-a-time selection in potential rooms/offers; no catalog change. |
| 2.0.0 | 2026-12-01 | Breaking: `schema_version`/`catalog_version` 2. One `Progressive Zone Access` item replaces the five per-zone keys (#140); the clear condition needs four copies; Giant Slayer needs one copy (#142). Catalog 239 items. |
| 2.1.0 | 2026-12-01 | Additive `difficulty_model` value `progressive_entropy` (#126); logic-neutral. The mod applies the progressive Entropy setup (#108). No catalog or `slot_data` shape change. |
| 2.2.0 | 2026-12-01 | 10-copy **Progressive Entropy Reduction** item (`6207001`, useful) lowers the shared Advanced/Extreme Entropy floor 100→0 (90/80/…). Catalog 240 definitions, `catalog_version` 3; 10 trap/filler slots absorbed; no location change. |
| 3.0.0 | 2026-12-01 | **Breaking.** `schema_version` 3 / `catalog_version` 4. Optional `difficulty_unlocks` mode ladder (#108) plus **Advanced Mode** (`6207002`) and **Normal Mode** (`6207003`), one progression copy each and only pooled when the option is on; configurable regulator floor. Catalog 242 definitions; no location change. 2.x clients are blocked; ship the apworld and mod together. |
| 3.1.0 | 2026-12-01 | Additive (#149): optional `victory_condition` (`distinct_characters`/`specific_character`/`total_clears`), `goal_character_count`, `goal_specific_character`, `goal_clear_count`, `goal_minimum_difficulty` and `goal_minimum_heat`. `schema_version` 3 / `catalog_version` 4 unchanged; a default seed keeps the 3-distinct goal. The difficulty/Entropy filters are applied by the mod. |
| 3.2.0 | 2026-12-01 | Client-only (#146): the mod credits the sibling zone-boss check on a repeat Advanced/Extreme kill. World logic, `schema_version` 3 and `catalog_version` 4 unchanged; the bump keeps the apworld and mod paired for Universal Tracker. |
| 3.2.1 | 2026-12-02 | Client-only (#154): a zone-3 **The Lost Gearhulk** kill credits both zone-3 boss checks for the current character. No location, item, `slot_data`, catalog or world-logic change; keeps the apworld and mod paired for Universal Tracker. |
| 3.2.2 | 2026-12-02 | Client-only (#152): an Extreme boss defeat advances the matching Advanced-mode Mind Crystal unlock task (11 crystals). No location, item, `slot_data`, catalog or world-logic change; keeps the apworld and mod paired for Universal Tracker. |
| 3.2.3 | 2026-12-05 | Client-only (#158): a `progressive_entropy` seed keeps the player's saved unlocked mode across restart/reconnect; Extreme is the new-save/invalid default. No location, item, `slot_data`, catalog or world-logic change; keeps the apworld and mod paired for Universal Tracker. |
| 4.0.0 | 2026-12-02 | **Breaking** (#155/#153): item and location display names use the spaced ASCII hyphen `" - "` instead of the em dash (U+2014), and `character_selection`/`character_count`/`character_list` can narrow a seed to an eligible-character subset (`characters` is now that subset minus the starting character). The trap catalog also swaps the retired `Trap: Zone Curse` for `Trap: Debuff Burst` (#159/#164) and adds `Escape death`/`Tactic Rarity` (#162/#163). Ids and keys are unchanged except the retired trap id/key; the maps are the full 244/356. `schema_version` 4 and `catalog_version` 5. Old em-dash and curse trap names stop resolving. |
| 4.0.1 | 2026-12-15 | **Patch:** zone entry uses only the `Progressive Zone Access` copies; `Progressive Mind Upgrade` and Mind crystals are classified `useful`. No id, catalog or `slot_data` change; the apworld and mod must stay paired for Universal Tracker. |

The bump rules, the single-source generation and the release checklist are in
[`versioning.md`](versioning.md). `world_version` is bumped on every release;
`schema_version` only for a wire-shape change; `catalog_version` whenever ids or keys
are appended, or a game-table rebalance changes the catalog. Retired ids (`6200018`,
`6307001`, the four 1.2.0 location ids) and keys are never reused; append-only, never
renumber.

## Compatibility matrix

| Component | Version | Status |
|---|---|---|
| Archipelago generator | **0.6.8** | validated: 1,200/1,200 generations |
| `Archipelago.MultiClient.Net` (mod) | 6.7.1 | runtime-validated connect/login/replay/reconnect (#72) |
| Universal Tracker | `tracker` branch, UT v0.3.8 (AP 0.6.9) | 12/12 config/seed sphere-pairs matched in `tools/apworld/run_ut_tests.py` (#59); not launched as the UT GUI against a live room |
| Python | 3.11–3.13 | 3.13.5 used for the acceptance matrix |
| AP 0.6.8 end-to-end | **0.6.8** | validated 2026-11-26: `.apworld` → `Generate.py` → `MultiServer.py` → AP client; seed 777, 360 missing locations at the 1.0.0 catalog, location `6300001` accepted and persisted on reconnect; current N=17 is 356 |

Known gaps:

* UT v0.3.8 reports AP 0.6.9; a strict `compatibility: 0` room rejects the 0.6.8/0.6.9
  mix. Pin UT and the server together. The world supports `ut_can_gen_without_yaml`.
* 4.0.0 supports the same two models (`normal` and `progressive_entropy`), the configurable
  Progressive Entropy Reduction ladder (progression; default 100→0 by 10, with
  `starting_minimum_entropy`/`progressive_entropy_step`). By default both keep
  Normal, Advanced and Extreme available from the start, and zones 5/6 need only their
  fourth/fifth progressive zone copy, with no difficulty gate. The optional `difficulty_unlocks` ladder (3.0.0) starts on Extreme and
  pools the two unlock items. The retired `native_heat` milestone model and the
  never-shipped `forced_max` name are
  not generated; the regulator does not gate any location. The 4.0.0
  `character_selection` options narrow the eligible roster to a deterministic subset;
  `all` is the default and keeps the previous seed.
* The default goal is three distinct clears; 3.1.0 makes the goal configurable per slot.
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
7. `python tools/apworld/validate_apworld.py --ap-path <clean AP 0.6.8> --apworld dist/bbee.apworld`.
8. Run the mod connect test (#72/#73) against a real room and confirm the datapackage
   checksum/`slot_data` maps.
9. Upload `dist/bbee.apworld` as the release artifact. Never commit the binary and
   never rename it to `.zip`.

CI ([`.github/workflows/apworld.yml`](../../.github/workflows/apworld.yml)) performs
steps 1, 2, 6 and 7 on every change under `worlds/bbee/`, `tools/apworld/` or
`docs/data/`, and uploads the `.apworld` as the `bbee-apworld` artifact.
