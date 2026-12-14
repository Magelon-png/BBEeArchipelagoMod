# YAML-less Universal Tracker support (#59)

> Issue: [#59](https://github.com/Magelon-png/BBEeArchipelagoMod/issues/59).
> Status: implemented; verified against Archipelago **0.6.8** (server/generation) and
> Universal Tracker **v0.3.8** (AP **0.6.9** base) on 2026-11-29.
>
> Sibling documents: [options](51-apworld-options.md), [`slot_data`](63-slot-data.md),
> [regions/rules](52-apworld-regions.md), [item pool](53-apworld-items.md),
> [generation tests](55-generation-tests.md), [difficulty](57-difficulty-model.md),
> [DLC entitlement](58-dlc-entitlement.md).
>
> Design references: [discovery 37](../discovery/37-universal-tracker.md) (the whole UT
> design), [discovery 23 §10](../discovery/23-archipelago-items.md) (item ids/keys),
> [discovery 24](../discovery/24-archipelago-locations.md) (location ids/keys),
> [discovery 38 §6–§7](../discovery/38-archipelago-regions.md) (rules UT re-runs).

## The YAML-less contract

Universal Tracker normally reconstructs a slot's options from the player's YAML. The
YAML-less mode replaces that with the slot's own `slot_data`:

1. the world sets `ut_can_gen_without_yaml = True`
   ([`world.py`](../../worlds/bbee/world.py));
2. UT writes an empty YAML for the slot and sets
   `multiworld.re_gen_passthrough = {game: slot_data}`;
3. `generate_early` reads `multiworld.re_gen_passthrough[game]` and calls
   [`slot_data.restore_slot_data`](../../worlds/bbee/slot_data.py);
4. `restore_slot_data` validates the payload first and only then applies it, so a
   drifted payload is a generation error rather than a wrong tracker.

`generate_early` is the only step that consumes the passthrough, so the whole graph,
item pool and rule set are built after the restore:

```
generate_early   restore_slot_data(payload) | _apply_yaml_options()
                 _precollect_starting_character()
                 _set_early_items()
create_regions   included actor chain (N characters × 6 zones + shared regions)
create_items     N−1 characters, 5 progressive zone copies, potential lines, 10 mind,
                 42 crystals,
                 traps/filler
set_rules        the same #38 rules
```

### What is restored, and why each value is logic-affecting

| Restored value | Source field | Effect on the generated graph | Logic? |
|---|---|---|---|
| `accessibility` | `options.accessibility` | `full` protects progression locations after the goal; `minimal` (the empty-YAML default) does not. Different spheres. | **Yes** |
| `difficulty_model` | `options.difficulty_model` | 2.1.0: both values use the same zone 5/6 rules, so the graph is unchanged; the value still has to be restored because it drives the client-side setup and a future model must not silently fall back. The 2.2.0 Heat Regulator is an item, not a `slot_data` field. | No (logic-neutral in 2.1.0) |
| `difficulty_unlocks` | `options.difficulty_unlocks` | 3.0.0: optional (missing = `false`); restored because it changes `can_use_normal`/`can_use_advanced`, the pool and the clear rule. | Yes (when on) |
| `starting_minimum_entropy` / `progressive_entropy_step` | the two options plus the derived `progressive_entropy_items` | 3.0.0: restored so UT regenerates the same regulator count; a `normal` seed publishes the effective 100/10 but **0** copies (#170), and the legacy normal `10` is accepted on restore. | Yes (pool) |
| `include_collab_characters`, `dlc_owned` | `options.*` | decide the eligible actor set; the selection options then narrow it to the included set and therefore N and the whole region/location/item set (N=17/15/13/11 by default, any subset with 4.0.0). | **Yes** |
| `character_selection`, `character_count`, `character_list` | `options.*` | 4.0.0 (#153): restore the resolved subset; UT must never re-draw it. | **Yes** |
| `starting_character` | `starting_character` | picks which character's zone 1 is precollected and which actor is *not* placed; changes sphere 1 and the pool. | **Yes** |
| `characters` | `characters` | the N−1 placed character items (`included − starting`). | **Yes** |
| `dlc_characters` | `dlc_characters` | mirrors the DLC actors in the included set; used by the mod and by the equivalence test. | Derived |
| `trap_percentage`, `death_link` | `options.*` / `death_link` | trap/filler split and the DeathLink flag. Neither gates a location, but restoring them keeps the pool identical so a sphere-by-sphere comparison is possible. | No |
| `potential_handling` | `options.potential_handling` | client-only offer/grant mode; no item, location or rule. Restored so a future value cannot silently fall back. | No |
| `schema_version`, `world_version`, `catalog_version` | top level | compatibility gate: a mismatch raises `SlotDataError`. | No (gate) |
| `item_ids`, `item_keys`, `location_ids`, `location_keys`, `trap_items`, `zone_access_items` | top level | the mod's id→key contract; validated for exact equality with the world's tables. | No (mod) |

The empty YAML that UT writes has `accessibility: minimal`, no DLC, collab on and the
other defaults. Every value that must differ from those defaults is in `slot_data`, and
the equivalence tests are generated with **default options** to prove exactly that.

The fields above are the complete set of logic-affecting inputs. `create_items`,
`create_regions` and `set_rules` contain no `random` call, so the only per-seed draw is
the starting character, which `slot_data` carries. Generation is therefore reproducible
from the payload alone, independent of the seed UT happens to use.

## The starting character is an event item, not an item

`_precollect_starting_character` pushes an `ItemClassification.progression` item with
`code=None` and never adds it to the pool. Consequences on the three consumers:

| Consumer | Behaviour |
|---|---|
| Real generation | `CollectionState` collects the event, so the fill starts with one character. `Main.py` filters precollects by `type(item.code) == int`, so nothing is written to `start_inventory`. |
| Universal Tracker | After generating, UT keeps only `code is None` precollects. The event survives, `CollectionState` owns the starting character, and its zone 1 is in logic at zero received items. A coded precollect would be dropped. |
| Mod | Grants the character from `slot_data.starting_character` at the login seam. No item exists for it, so the grant is independent of the item stream and of the save. |

The pool therefore holds the other N−1 characters and always equals the location count
(`15N + 101`). `tools/apworld/run_ut_tests.py` asserts both halves at runtime: the normal
generation has exactly one precollect with `code is None`, and UT's regenerated world
still has that same event after its trim.

## Equivalence tests (no UT dependency)

[`worlds/bbee/test/test_universal_tracker.py`](../../worlds/bbee/test/test_universal_tracker.py)
generates each config normally (real `distribute_items_restrictive`, `post_fill`,
`finalize_multiworld`), takes `world.fill_slot_data()` through a JSON round trip (the wire
format), then builds a second multiworld with **default options** and
`re_gen_passthrough = {game: payload}`, `generation_is_fake = True`, and the same step
sequence. For N=17/15/13 × `full`/`minimal` × seeds 1/2 it asserts:

| Assertion | Proves |
|---|---|
| `starting_actor`, `included_actors`, `placed_characters`, `dlc_characters` equal | the draw and the included set were restored |
| each option equals the seed's value while the YAML was empty | no logic-affecting option falls back to a default |
| identical sphere sizes and identical ordered `(sphere, location, item)` mapping | the region graph, pool, rules and fill are identical |
| identical definition when UT uses a **different** seed | nothing logic-affecting depends on the seed UT does not know |
| exactly one precollect, `code is None`, absent from the pool | the event-item contract on both paths |

Sensitivity was checked by temporarily dropping the `accessibility` restore: the
passthrough world falls back to `minimal` and both the sphere sizes and the placement
mapping diverge, i.e. the test is not vacuous.

## Unknown ids fail loudly

`restore_slot_data` starts with `validate_slot_data`, so every drift raises
`SlotDataError` inside `generate_early`; UT reports it as a generation error and stops
tracking instead of showing wrong logic. Tests cover:

| Payload change | Error field |
|---|---|
| extra key in `item_ids` (retired/unknown item id) | `item_ids` (map mismatch: unknown extra) |
| extra key in `location_ids` (unknown location id) | `location_ids` |
| changed key for a known id | `item_ids` / `location_ids` (`changed=[…]`) |
| `difficulty_model: native_heat` (retired) or `forced_max` (never shipped) | `options.difficulty_model` |
| `accessibility: everything` | `options.accessibility` |
| unknown `starting_character` actor | `starting_character` |
| `world_version` mismatch | `world_version` |

The maps are compared for **exact equality** with the world's tables, which gives three
guarantees at once: no unknown id, no missing id, and no reused/changed id. A hand-built
or older payload cannot pass.

UT itself is asymmetric here, which is why the world-side check exists:

* unknown **received item id** → UT raises `Your datapackage is incorrect, please correct
  the apworld for <game>` and stops (confirmed with a mutated item id);
* unknown **location** → UT silently omits it, because it only iterates the locations its
  local world created; the mod's connect-time `server checked ∪ missing` vs
  `slot_data.location_ids` check (discovery 37 §6.2) is the safety net;
* **datapackage checksum** mismatch → UT logs a warning and continues; the world-side
  version fields and the script's checksum comparison are the hard gate.

## Version pins and the checksum warning

| Piece | Pin |
|---|---|
| Repository | `https://github.com/FarisTheAncient/Archipelago.git` |
| Ref | tag `Tracker_v0.3.8` |
| Commit | `d923c759a6e1a5e318635422fce0d47edcff06cb` |
| Release asset | `tracker.apworld`, sha256 `2661cac9e4e337ab260f514c068724e15532d0500dcbc48616b0a26d6ac5b466`, published 2026-10-27 |
| UT version string | `v0.3.8` (`worlds/tracker/__init__.py`) |
| Base Archipelago | `0.6.9` (`Utils.__version__`) |
| Project server target | Archipelago `0.6.8` |

UT is a fork, not upstream. A `0.6.8` room accepts a `0.6.9` client under the default
`compatibility: 2`; a strict room (`compatibility: 0`) rejects it at login with
`IncompatibleVersion`. The mod's packet plumbing is unaffected (discovery 22).

UT compares the server's datapackage checksum with the installed world's
`get_data_package_data()["checksum"]` and **only warns**. Since this world ships with the
mod, the normal case is an exact match; a mismatch means an old/new world version and a
tracker that may be wrong. `run_ut_tests.py` compares the same checksum statically and
treats a mismatch as a failure, so a world change that forgets to bump the release is
caught in CI rather than on a player's screen.

## `tools/apworld/run_ut_tests.py`

The script runs the real UT code path, not a re-implementation:

1. **checkout/venv** — clones (or updates) UT at the pinned tag into
   `/tmp/opencode/ArchipelagoUT` and builds a throwaway headless venv in
   `/tmp/opencode/ut-venv` (UT's generator needs none of kivy/kivymd; those are the UI);
2. links `worlds/bbee` into the UT checkout as `worlds/bbee`;
3. **phase 1 (`--phase dump`)** — in the AP 0.6.8 checkout
   (`/tmp/opencode/Archipelago` + `/tmp/opencode/ap-venv`), generates the real seeds via
   `Generate` + `Main` (`--skip_output`) and dumps `slot_data`, the precollects, the
   datapackage checksum, the seed's location set and every sendable sphere with its items;
4. **phase 2 (`--phase ut`)** — in the UT checkout, for each dumped slot: `TrackerCore`
   with `set_slot_params`, then `initalize_tracker_core(world_cls, slot_data)`, which is
   `write_empty_yaml` + `re_gen_passthrough` + one regeneration (the exact client path).
   It asserts the UT world has the same location set, the same code-None starting event,
   the same datapackage checksum, and then replays the spheres through
   `updateTracker()`: at sphere *k* the tracker's `in_logic_locations` must be exactly
   that sphere's locations. This is the `YamllessHook` algorithm from UT's own
   `worlds/tracker/fuzzer_hook.py` (the fuzzer harness itself is not shipped in UT).

Local run:

```bash
# from the repository root; the parent process only orchestrates
python tools/apworld/run_ut_tests.py

# subset / fixed seeds
python tools/apworld/run_ut_tests.py --config n17-full-normal --seed 1 --seed 2

# one half at a time, for debugging
/tmp/opencode/ap-venv/bin/python tools/apworld/run_ut_tests.py --phase dump \
  --ap-path /tmp/opencode/Archipelago --out /tmp/opencode/seeds.json
/tmp/opencode/ut-venv/bin/python tools/apworld/run_ut_tests.py --phase ut \
  --ut-path /tmp/opencode/ArchipelagoUT --payload /tmp/opencode/seeds.json
```

Output is one line per config/seed (`locations`, `spheres`, `checks`, status) plus a
summary; the exit code is non-zero on any generation error, sphere mismatch, location-set
mismatch, precollect mismatch or checksum drift. The intended CI job is a nightly/weekly
job (UT is an external clone, not a dependency of the pytest suite) that runs
`python tools/apworld/run_ut_tests.py` after the 100-seed matrix; the pytest suite keeps
the dependency-free equivalence tests.

Measured on 2026-11-29: 12/12 config/seed pairs matched in ~3 s after the venv existed.
Under `accessibility: minimal` the goal can be reached before the tail of the seed, so the
replay stops at the first empty sphere (UT's fuzzer semantics); the location-set check
still compares all 296/326/356 locations.

### UT host settings (why a fresh clone needs no setup)

Phase 2 configures UT's own host settings before any generation (`_ensure_tracker_settings`),
because two of UT's settings behaviours are hostile to a pristine checkout and are otherwise
reported as a meaningless `KeyError: 'ut_status'`:

* `TrackerSettings.player_files_path` is a `UserFolderPath`: a relative value resolves against
  `Utils.user_path()` (the UT checkout when writable), **not** the process cwd, and the folder
  must exist. A fresh checkout has no `host.yaml`, so the value is the relative default
  `"Players"` and `TrackerCore._set_host_settings` dies with
  `FileNotFoundError: Players does not exist`. The script points the setting at an absolute
  `Players` directory inside its own temp workspace (the YAML-less path never reads a YAML
  from it) and disables UT's settings autosave so a CI-cached checkout cannot keep that path.
* the world→settings-group name cache is one-shot, so it is rebuilt after `import worlds`
  (a cache built before `worlds.tracker` registers makes `TrackerWorld.settings` `None`).

`TrackerCore.run_generator` catches its own exceptions and only stores the traceback in
`core.gen_error`; its caller then trips over an unrelated `KeyError('ut_status')` in UT's
logger. Result rows therefore lead with the last line of `gen_error` (the real cause), and
the full UT traceback is printed to stderr once per failure.

### Bumping the pin

Change `UT_REF`, `UT_COMMIT` and `UT_BASE_VERSION` in the script together, re-run it, and
update the table above. The script refuses a checkout whose base Archipelago differs from
`UT_BASE_VERSION` and a `HEAD` that differs from `UT_COMMIT`, so a stale clone cannot
silently produce a green run.

## Wording: both models are shipped in 2.1.0

The original #59 text said "`forced_max` tracks correctly; `native_heat` is documented as a
gap". That described discovery 37's design at the time; `progressive_entropy` is the same
model, renamed (name-only). The 2.0.0 release shipped **one** difficulty model, `normal`
(issue [#87](https://github.com/Magelon-png/BBEeArchipelagoMod/issues/87)); 2.1.0 ships
`progressive_entropy` as a second, logic-neutral value. Both keep Normal, Advanced and
Extreme available from the start, so zones 5 and 6 need only their fourth and fifth
progressive copies and no rule branches on the model. Consequently:

* `slot_data.options.difficulty_model` is restored and must be `normal` or
  `progressive_entropy`; the retired `native_heat` and the never-shipped `forced_max`
  values are **rejected** with `SlotDataError` (see `test_universal_tracker.py`);
* the UT restore covers both shipped values completely, because the only difference is a
  client-side setup and the rules are reconstructed from `slot_data` alone;
* `native_heat` stays unsupported because its proxy (Master after any run, Expert after
  any clear) is game state that UT's item-only `CollectionState` cannot observe.

The mod's `ApSlotData` validates the value with an exact allow-list
(`DifficultyModelValues`), so UT and the client are not symmetric here: UT can be taught
the new value by updating the installed apworld, while an older client blocks the seed
until it is updated. Ship the world and the client together in the 2.1.0 release, or
decide separately to relax the client to a warning for an unknown value.

## Acceptance mapping

| #59 requirement | Covered by |
|---|---|
| `ut_can_gen_without_yaml` on the world | `world.py`; the dump phase asserts it is `True` |
| YAML-less generation restores every logic-affecting option and random result | `test_universal_tracker.py` equivalence tests; `run_ut_tests.py` phase 2 |
| Sphere-by-sphere equality with the normal generation | placement-mapping and sphere-size tests; UT sphere replay |
| Starting character precollected as an event, granted by the mod from `slot_data` | event tests (both paths); UT precollect assertion; [discovery 37 §5.2](../discovery/37-universal-tracker.md) |
| Unknown item/location id and unknown option value fail loudly | `UnknownPassthroughPayloadTest` (7 payload mutations + positive control) |
| Version pin against the AP 0.6.8 server | pin table above; script's base-version and commit checks; checksum comparison |
| UT-in-CI validation | `tools/apworld/run_ut_tests.py` (`--phase all`) |
| No player YAML needed | the whole flow: empty YAML written by UT, options taken from `slot_data` |

### Not covered here

* A live socket connect to a room (UT's `TrackerClient`, the `Tracker` tag, checksum
  warning logging) — that is the manual acceptance list in discovery 37 §9.3.
* The tracker tab rendering (`custom_ut_sort`, `location_id_to_alias`), which is UT-side
  polish, not a world contract.
