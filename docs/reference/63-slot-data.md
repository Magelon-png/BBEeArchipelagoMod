# `slot_data` contract — schema, versioning and drift detection (issue #63)

> Issue: [#63](https://github.com/Magelon-png/BBEeArchipelagoMod/issues/63).
> Implementation: [`worlds/bbee/slot_data.py`](../../worlds/bbee/slot_data.py),
> [`worlds/bbee/version.py`](../../worlds/bbee/version.py).
> Related: discovery [23 §10](../discovery/23-archipelago-items.md),
> [24 §9](../discovery/24-archipelago-locations.md),
> [37 §4](../discovery/37-universal-tracker.md),
> and the [versioning policy](versioning.md).

`slot_data` is the **only** wire contract between a generated seed and the mod. The
world builds and validates it in one place so a missing or mistyped field fails a test
instead of a live session. The mod maps numeric ids through the published maps and
never guesses a number.

## Fields

| Field | Type | Meaning |
|---|---|---|
| `schema_version` | int | shape/compatibility version of `slot_data` (currently `4`; an exact mismatch is blocking) |
| `world_version` | str | apworld release (`4.0.1`); UT must match it |
| `catalog_version` | int | catalog generation (currently `5`); append-only changes bump it |
| `starting_character` | int | actor id granted at login; not an item and not in `characters` |
| `characters` | int[] | the **included subset minus the starting character** (placed character items); sorted |
| `dlc_characters` | int[] | DLC actors within the included subset; sorted |
| `death_link` | bool | server-authoritative DeathLink option (also mirrored in `options.death_link`) |
| `options.accessibility` | str | `full` or `minimal` |
| `options.difficulty_model` | str | `normal` or `progressive_entropy` (2.1.0, #126); both are logic-neutral |
| `options.difficulty_unlocks` | bool | optional (3.0.0, #108): `true` item-gates Advanced/Normal; missing = `false`; only valid with `progressive_entropy` |
| `options.starting_minimum_entropy` | int | optional (3.0.0, #108): shared floor before a regulator (0..100); missing = `100`; effective 100 for `normal` |
| `options.progressive_entropy_step` | int | optional (3.0.0, #108): `5` or `10`; missing = `10`; effective 10 for `normal` |
| `options.progressive_entropy_items` | int | derived (3.0.0, #108): `ceil(starting / step)` regulator copies for `progressive_entropy`; **0** for `normal` (#170). A legacy normal payload with `10` is still accepted on connect/restore. |
| `options.potential_handling` | str | `add_to_pool` or `auto_grant`; optional for a 1.3.x seed (missing = `add_to_pool`); logic-neutral |
| `options.include_collab_characters` | bool | ICEY/The Prisoner entitlement |
| `options.character_selection` | str | 4.0.0 (#153): `all` (missing default), `random` or `manual` |
| `options.character_count` | int | 4.0.0 (#153): 1..17, default `17`; used by `random`, ignored by `all`/`manual` |
| `options.character_list` | str[] | 4.0.0 (#153): normalized lowercase keys for `manual`, otherwise empty |
| `options.dlc_owned` | str[] | declared DLC tags (sorted) |
| `options.death_link` | bool | the same value as top-level `death_link` |
| `options.trap_percentage` | int | 0..100; logic-neutral pool split |
| `options.victory_condition` | str | optional (3.1.0, #149): `distinct_characters` (missing default), `specific_character` or `total_clears` |
| `options.goal_character_count` | int | optional (3.1.0, #149): 1..17, default `3`; at most the included actor count |
| `options.goal_specific_character` | int | optional (3.1.0, #149): the **resolved** goal actor for `specific_character`, else `0` |
| `options.goal_clear_count` | int | optional (3.1.0, #149): 1..99, default `3`; repeats count in the mod |
| `options.goal_minimum_difficulty` | str | optional (3.1.0, #149): `any` (missing default), `normal`, `advanced` or `extreme`; client-side filter |
| `options.goal_minimum_heat` | int | optional (3.1.0, #149): 0..100 run Entropy; client-side filter |
| `item_ids` | object | numeric AP item id (string) → canonical key, all 244 definitions |
| `item_keys` | object | AP item name → canonical key, all 244 definitions |
| `location_ids` | object | numeric AP location id (string) → canonical key, all 356 rows |
| `location_keys` | object | AP location name → canonical key, all 356 rows |
| `trap_items` | object | trap AP name → key (3 tiers) |
| `zone_access_items` | object | zone (`"2".."6"`) → key; every zone maps to the one `bbee_item_progressive_zone_access` key (#140) |

`item_ids` and `location_ids` are **complete and reversible**: 244 unique keys and 356
unique keys, all values present in the catalog. They are published for the whole
catalog, not filtered to the included set, because the mod needs to recognise old or
foreign ids at connect. `characters` + `starting_character` is the seed's **included**
set, a subset of the options-eligible set; `dlc_characters` is its DLC subset.

Example (abridged):

```json
{
  "schema_version": 4,
  "world_version": "4.0.1",
  "catalog_version": 5,
  "starting_character": 100101,
  "characters": [100201, 100301, 100401, 100501],
  "dlc_characters": [100401],
  "death_link": false,
  "options": {
    "accessibility": "full",
    "difficulty_model": "normal",
    "difficulty_unlocks": false,
    "starting_minimum_entropy": 100,
    "progressive_entropy_step": 10,
    "progressive_entropy_items": 0,
    "include_collab_characters": true,
    "character_selection": "random",
    "character_count": 5,
    "character_list": [],
    "dlc_owned": ["Bullet", "Hazama", "Naoto", "Rachel"],
    "death_link": false,
    "potential_handling": "auto_grant",
    "trap_percentage": 50,
    "victory_condition": "distinct_characters",
    "goal_character_count": 3,
    "goal_specific_character": 0,
    "goal_clear_count": 3,
    "goal_minimum_difficulty": "any",
    "goal_minimum_heat": 0
  },
  "item_ids": {
    "6200001": "bbee_item_character_100101",
    "6201001": "bbee_item_potential_100101_1",
    "6203001": "bbee_item_mind_crystal_2",
    "6204001": "bbee_item_trap_short",
    "6205001": "bbee_item_filler_ep",
    "6206006": "bbee_item_progressive_zone_access"
  },
  "item_keys": { "Character: Ragna the Bloodedge": "bbee_item_character_100101" },
  "location_ids": {
    "6300001": "bbee_100101_zone_1",
    "6303001": "bbee_boss_503301"
  },
  "location_keys": { "Ragna the Bloodedge - Zone 1": "bbee_100101_zone_1" },
  "trap_items": { "Trap: Short Debuff": "bbee_item_trap_short" },
  "zone_access_items": { "2": "bbee_item_progressive_zone_access", "3": "bbee_item_progressive_zone_access" }
}
```

## Validation and versions

`slot_data.validate_slot_data()` is strict:

* every required field is present and no extra field is accepted;
* every field has its exact type (`bool` is not accepted for an int);
* `schema_version`, `world_version` and `catalog_version` equal the installed world;
* `starting_character` is a known actor and is not in `characters`;
* `characters` + `starting_character` is a subset of the eligible set computed from
  `options`, with no ineligible actor;
* the selection fields agree with that subset: `all` is the whole eligible set, `random`
  has exactly `character_count` members, `manual` lists exactly its members;
* `dlc_characters` equals the DLC subset of the included set;
* `item_ids` / `item_keys` / `location_ids` / `location_keys` / `trap_items` /
  `zone_access_items` match the catalog exactly;
* the payload survives a JSON round trip unchanged.

A mismatch raises `SlotDataError`. The tests mutate every field family (missing,
mistyped, wrong version, missing map entry, unknown DLC tag, wrong character set) and
assert the failure.

The **mod** is deliberately more permissive than the world's own validator for the
additive cases: `options.potential_handling` is optional, so a 1.3.x payload without it
connects as `add_to_pool`; the six 3.1.0 victory-condition fields are optional and keep
their historical defaults when absent; and an unknown `options.*` key warns instead of
blocking. Unknown values of a known field still block.

Version rules:

* `schema_version` changes only for an incompatible shape change.
* `world_version` changes on every release; Universal Tracker regenerates with the
  installed world, so a version mismatch must be loud.
* `catalog_version` changes when ids/keys are appended or a game-table rebalance
  changes the catalog. A bump is not a renumber. The #80 filler additions kept catalog
  `1` because they were append-only; **#140** retired the five zone-access ids, so
  `catalog_version` is now `2` and the item map is exactly 239 entries again. A
  pre-2.0.0 payload is blocked by the exact catalog check instead of being partly
  readable. This implements the "otherwise the exact catalog check blocks them" branch of
  the #140 issue; the backwards-compatible branch would keep catalog `1` and accept both
  item maps (see `74-item-ledger.md`).
* Retired ids/keys (`6200018`, `6307001`, `bbee_item_bootstrap_character`,
  `bbee_start`) are never reused. `data.validate_catalog()` asserts this at import.
  Catalog 1.2.0 also retired `6304001` / `bbee_mind_level_1` (#116) and `6306019`,
  `6306022`, `6306033` / `bbee_mind_crystal_24`, `_33`, `_45` (#115). Catalog 2
  (#140) retired `6206001..6206005` / `bbee_item_zone_access_2..6` in favour of
  `6206006` / `bbee_item_progressive_zone_access`.
* **2.1.0** (#126) adds `progressive_entropy` as a second `options.difficulty_model`
  value. No field, id, catalog or count changes; `schema_version` and `catalog_version`
  stay `2`, and the three fixtures were regenerated for `world_version` only. The client
  validates the value exactly, so an older client blocks it.
* **2.2.0** (#108) adds the 10-copy `Progressive Entropy Reduction` item (`6207001`). The catalog is
  **240 definitions** and `catalog_version` is **3**; `schema_version` stays **2**. The
  item is `useful` and the placed pool still equals the location count (the 10 copies
  absorb 10 trap/filler slots). Fixtures are regenerated at 240 items.
* **3.0.0** (#108) is a **breaking major**: `schema_version` **3**, `catalog_version`
  **4**, catalog **242 definitions**. It adds the optional `options.difficulty_unlocks`
  toggle and two append-only `progression` items, `Advanced Mode` (`6207002`) and
  `Normal Mode` (`6207003`), only pooled when the option is on, plus the configurable
  regulator floor options. The exact schema/catalog gate blocks 2.x clients and 3.0.0
  clients block 2.x seeds; ship the apworld and mod together. Fixtures are regenerated at
  242 items.
* **3.1.0** (#149) adds the six optional victory-condition fields. It is **additive**:
  `schema_version` stays **3** and `catalog_version` stays **4**; a payload without the
  fields keeps the historical goal (three distinct clears, any difficulty, Entropy 0).
  The world's completion rule follows the selected base condition, while the two
  qualification filters are applied by the mod because the generator cannot see a run's
  mode or Entropy. Fixtures are regenerated for `world_version` and the new fields.
* **3.2.0** (#146) is a **client-only** release: the boss watcher credits the sibling
  zone-boss check on a repeat Advanced/Extreme kill. No field, id, catalog, count or
  world-logic change; `schema_version` stays **3** and `catalog_version` stays **4**. The
  fixtures are regenerated for `world_version` only so the apworld and the mod stay paired
  for Universal Tracker.
* **3.2.1** (#154) is a **client-only** release: a zone-3 **The Lost Gearhulk** kill
  credits both zone-3 boss checks for the current character. No field, id, catalog, count
  or world-logic change; `schema_version` stays **3** and `catalog_version` stays **4**.
  The fixtures are regenerated for `world_version` only so the apworld and the mod stay
  paired for Universal Tracker.
* **3.2.2** (#152) is a **client-only** release: an Extreme boss defeat advances the
  matching Advanced-mode Mind Crystal unlock task (the 11 `rule_mode = Master` crystals).
  No field, id, catalog, count or world-logic change; `schema_version` stays **3** and
  `catalog_version` stays **4**. The fixtures are regenerated for `world_version` only so
  the apworld and the mod stay paired for Universal Tracker.
* **3.2.3** (#158) is a **client-only** release: a `progressive_entropy` seed keeps the
  player's saved unlocked mode across restart/reconnect; Extreme is only the new-save or
  invalid/locked fallback. No field, id, catalog, count or world-logic change;
  `schema_version` stays **3** and `catalog_version` stays **4**. The fixtures are
  regenerated for `world_version` only so the apworld and the mod stay paired for
  Universal Tracker.
* **4.0.0** is a **breaking major** with two catalog/schema changes and two follow-up
  changes. (#155) item and location display
  names use the spaced ASCII hyphen (`Name - Suffix`) instead of the em dash (U+2014);
  `item_keys` and `location_keys` are name-to-key maps, so the names in them change.
  Rewrite old em-dash names in YAML `start_inventory`, `priority_locations`,
  `exclude_locations`, `start_hints`, `!hint` and text commands. (#153) the three
  `character_selection`/`character_count`/`character_list` fields are published and
  `characters` is now the included subset minus the starting character, not every
  eligible actor. (#170) a `normal` seed publishes `progressive_entropy_items: 0` and
  places no regulators (the legacy `10` is accepted); its ten freed slots become
  traps/filler. (#171) F2 lists only `starting_character + characters`. (#159) the
  `Trap: Zone Curse` row is retired (`6204002`, key `bbee_item_trap_zone`) and replaced by
  `Trap: Debuff Burst` (`6204004`, `bbee_item_trap_burst`), and the trap names say
  **Debuff** (#164); the retiree lists keep the old id/key. (#162) `Escape death` (internal `Reborn`)
  (`6208001`, 3 copies) and (#163) `Tactic Rarity` (`6208002`, 3 copies) are new `useful`
  families. `schema_version` is **4** and `catalog_version` is **5**; the full 244/356 maps
  and locations are otherwise unchanged. Existing saves still map by id. The fixtures are
  regenerated at 4.0.0 (244 items) and ship with the mod.
* **4.0.1** is a **patch**: zone entry now uses only the `Progressive Zone Access`
  copies, and Progressive Mind Upgrade/crystals are classified `useful`. No field, id,
  catalog or count change; the fixtures are regenerated for `world_version` only.

## Universal Tracker

`BbEeWorld.ut_can_gen_without_yaml = True`. On the UT path, `generate_early` reads
`multiworld.re_gen_passthrough[game]`, validates the payload, then restores every
logic-affecting option (`accessibility`, `difficulty_model`, `difficulty_unlocks`,
`starting_minimum_entropy`, `progressive_entropy_step`, `include_collab_characters`,
`dlc_owned`, `potential_handling`, `trap_percentage`, `victory_condition`,
`goal_character_count`, `goal_specific_character`, `goal_clear_count`,
`goal_minimum_difficulty`, `goal_minimum_heat`) and the per-slot draw.
`characters` gives the placed character items, the three selection fields are restored
verbatim (UT must never re-draw), and `starting_character` is precollected
as the `code is None` event, so `CollectionState` owns exactly the same character set
as the real seed. UT ignores the numeric id maps; it uses the datapackage names.

The world does **not** implement `interpret_slot_data`: the flag path already sets
`re_gen_passthrough` and generates once. No `random` call inside the world is
logic-affecting except the starting-character draw, and that result is in `slot_data`.

## Mod-side connect check (documented contract)

The mod is the write side; the server is the check authority. On `Connected`:

1. **Seed / slot / identity** — compare `Connected.seed` and the slot identity with
   `ap-session.json`; a mismatch is blocking (#71/#72).
2. **Locations** — `serverLocations = checked_locations ∪ missing_locations`;
   `declaredLocations = keys(slot_data.location_ids)`;
   `handledLocations = keys with a registered watcher`. Report:
   * `server - declared`: the mod does not know the location (unknown server id);
   * `declared - server`: not in this seed, disable it;
   * `declared - handled`: no handler yet (partial build).
3. **Items** — map `ItemInfo.ItemId` through `slot_data.item_ids`. An unknown id is a
   **mapping failure**: record it in the ledger's `unmappedItems` and advance the
   cursor. It is not a game-mutation failure, so it never blocks the stream. A later
   mod version can apply the recorded ids.
4. **DLC** — validate the actual install with `SdkManager.IsDlcInstalled`; an actor in
   `dlc_characters` whose pack is missing is blocking. Never substitute.
5. **Versions** — a `schema_version` or `catalog_version` mismatch is blocking. A
   `world_version` major mismatch is blocking; a newer server minor warns without
   blocking item flow, and an older server minor or any patch difference connects
   silently. See the [versioning policy](versioning.md) §4.

Unknown **locations** are the dangerous case: the server does not iterate a client's
location set, and Universal Tracker is silent about ids it did not create. The mod's
connect-time set comparison is the required safety net; unknown **items** are recorded
and skipped.

The mod side is implemented by issue #73: `ApClient/ApSlotData.cs` (typed parser and
strict validator), `Dlc/ApDlcCatalog.cs` + `Dlc/ApDlcEntitlement.cs` (DLC table and
store check) and `ApClient/ApDrift.cs` (the comparison above). The contract
constants in `ApSlotDataContract` mirror this document and block on a schema,
catalog or major world-version mismatch. The three constants are generated from
`worlds/bbee/version.py`; see the [versioning policy](versioning.md). See
[`73-slot-data-dlc-drift.md`](73-slot-data-dlc-drift.md).

The per-character progress screen (#131, [`131-progress-screen.md`](131-progress-screen.md))
reads these maps directly and derives every row and total from the seed. It must never
reuse the frozen 15/356/49/39 counts: a seed can omit actors and a future catalog can
retire keys, so the screen lists exactly what `location_ids`/`item_ids` contain.

## What may change safely

| Change | Handling |
|---|---|
| new character | new `bbee_item_character_<id>` + six zone/clear locations; append |
| new potential line | new `bbee_item_potential_<actorId>_<orderId>`; append |
| new trap tier | new `bbee_item_trap_<name>`; append |
| new crystal | new item + `bbee_mind_crystal_<id>` location + `catalog_version` bump |
| new zone boss | new `<actorId>_zoneboss_<BossId>` per character; append |
| game table rebalance | regenerate the CSVs and `data.py`; keys stay; `catalog_version` bump |
| renamed item/location | breaking; use a display alias, never a rename |
