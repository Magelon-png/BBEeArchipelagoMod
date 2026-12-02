# DLC entitlement filtering, world side (#58)

> Issue: [#58](https://github.com/Magelon-png/BBEeArchipelagoMod/issues/58).
> Status: implemented and verified against Archipelago **0.6.8**.
>
> Sibling documents: [options/starting character](51-apworld-options.md),
> [regions/rules](52-apworld-regions.md), [item pool](53-apworld-items.md),
> [locations](54-apworld-locations.md), [`slot_data`](63-slot-data.md),
> [`slot_data`/DLC drift](73-slot-data-dlc-drift.md).
>
> Design references: [discovery 21](../discovery/21-dlc-entitlement.md),
> [discovery 23 §10.1](../discovery/23-archipelago-items.md),
> [discovery 37](../discovery/37-universal-tracker.md),
> [discovery 38 §4.5](../discovery/38-archipelago-regions.md).

#58 is the world half of the entitlement contract. The player declares what they own
(`dlc_owned`, `include_collab_characters`); the world removes everything else from the
seed **before** it creates a single region, location or item. The authoritative runtime
check belongs to the mod ([`73-slot-data-dlc-drift.md`](73-slot-data-dlc-drift.md)).

## World-side filtering contract

`data.entitled_actors(dlc_owned, include_collab_characters)` is the only source of
**eligibility** ([`data.py`](../../worlds/bbee/data.py)). `BbEeWorld._apply_yaml_options`
runs it in `generate_early`, then `character_selection` resolves the seed's
`included_actors` subset before `create_regions`, `create_items` and `set_rules`. With the
default `character_selection: all`, the included set is the eligible set.

| Excluded | When |
|---|---|
| Rachel `100401`, Hazama `101401`, Bullet `102201`, Naoto `103101` | the tag is absent from `dlc_owned` |
| ICEY `103701`, The Prisoner `103801` | `include_collab_characters: false` |

Eleven actors are always eligible: Ragna, Jin, Noel, Taokaka, Hakumen, Platinum,
Kokonoe, Λ-No.11-, Hibiki, Es and Mai. For the default `all` selection,
`N = 11 + |dlc_owned| + (2 if collab else 0)`, so `11 <= N <= 17`. A `random` or
`manual` selection produces a subset of that eligible set (#153).

Consequences of filtering before creation, per excluded or unselected actor:

* **zero regions** — `regions.create_all_regions` iterates `world.included_actors`, so no
  `<Actor> Zone 1..6` region exists;
* **zero locations** — `locations.create_all_locations` iterates `world.included_actors`,
  so no zone, zone-boss or clear check for that actor exists;
* **zero items** — `items.create_all_items` iterates `world.included_actors`, so neither
  the character item nor any potential line of that actor is in the pool.

The counts make this checkable arithmetically: 15 locations per actor (6 zone, 8 zone boss,
1 clear) + 101 shared (3 bosses, 49 mind levels, 39 crystals, 10 tactics), and 6 regions per
actor + 55 shared (see [regions](52-apworld-regions.md)). The item pool is then sized
against the address-carrying locations, so an excluded actor cannot leave a dangling item.

`starting_character` is resolved against the **included** set:

* value `0` (`random`) is drawn with `world.random` from `included_actors`, never from AP's
  built-in resolver over all option values;
* an explicit ineligible actor raises `OptionError` from `generate_early` — naming the
  missing pack, or `include_collab_characters` for the collab characters — and an eligible
  actor excluded by the selection also raises, naming the included set. **Generation
  stops**; the world never substitutes a different actor, because a silent substitution
  would make the YAML and the generated seed disagree;
* the resolved actor is never in `placed_characters`, and `included_actors` always equals
  `[starting_actor] + placed_characters`.

## Exhaustive subset x collab matrix

`DlcEntitlementMatrixTest` in
[`worlds/bbee/test/test_options.py`](../../worlds/bbee/test/test_options.py) generates all
`2^4 = 16` subsets of the four PC packs — the empty subset included — crossed with
`include_collab_characters` `{true, false}`: **32 full generations** per run
(`generate_early` → `create_regions` → `create_items` → `set_rules`, one fixed seed per
combination). Every case is a `subTest(owned=..., include_collab=...)`, and every excluded
actor gets its own subtest, so a failure names the offending subset and actor.

| Owned packs | N (collab on) | Locations (collab on) | N (collab off) | Locations (collab off) |
|---:|---:|---:|---:|---:|
| 0 | 13 | 296 | 11 | 266 |
| 1 | 14 | 311 | 12 | 281 |
| 2 | 15 | 326 | 13 | 296 |
| 3 | 16 | 341 | 14 | 311 |
| 4 | 17 | 356 | 15 | 326 |

Each generated world pins:

1. `len(world.included_actors) == 11 + |owned| + (2 if collab else 0)` under the default
   `all` selection, and both `eligible_actors` and `included_actors` equal `ACTOR_SET`
   minus the options' exclusions (computed independently in the test, not read back from
   the world).
2. **No trace of an excluded actor**: the catalog's location names, item names and region
   names for that actor (from `ZONE_LOCATION`, `ZONE_BOSS_LOCATIONS`, `CLEAR_LOCATION`,
   `CHARACTER_ITEM_BY_ACTOR`, `POTENTIAL_ITEMS_BY_ACTOR`, `region_zone_name`) are absent
   from `multiworld.get_locations(1)`, `multiworld.itempool` and
   `multiworld.get_regions(1)`; so are the reserved location ids and item ids. A delimiter
   aware scan (`"<Actor> -"`, `"<Actor> Zone "`, `"Character: <Actor>"`) catches any
   remaining mention without false-positives on names such as
   `"Noel Vermillion - Zero-gun: Fenrir/Bullet Rain"`.
3. **Counts**: `15N + 101` address-carrying locations, `6N + 55` regions, plus exactly the
   two `address=None` milestone events.
4. **Draw**: `starting_actor` is in `included_actors`, is never an excluded actor and is
   never in `placed_characters`.
5. **`slot_data`**: `world.fill_slot_data()` passes `slot_data.validate_slot_data` and its
   `characters` / `dlc_characters` / `options` describe this exact configuration (next
   section).

Two rejection cases are asserted from `generate_early`, for every pack and every collab
character: an unowned DLC actor (e.g. Rachel with `dlc_owned: []`) raises `OptionError`
naming the pack, and a collab actor with `include_collab_characters: false` raises
`OptionError` naming the option. Both messages list the eligible actor ids. The
`test_character_selection.py` suite adds random/manual subsets, the count edge cases and
the starting/goal subset rules.

## `slot_data.characters` and `dlc_characters`

The wire contract ([`63-slot-data.md`](63-slot-data.md)) publishes the filtered set:

| Field | Value |
|---|---|
| `starting_character` | the resolved actor id; precollected as a `code=None` event item, never in `itempool` |
| `characters` | the **N−1 placed** actors, sorted; must not contain `starting_character` |
| `dlc_characters` | the DLC actors of `characters ∪ {starting_character}`, sorted — exactly the packs this seed uses |
| `options.dlc_owned` / `options.include_collab_characters` | the raw declarations, so the mod can report a declared-but-unused pack as a warning |

`slot_data.validate_slot_data` re-derives the eligible set from `options`, checks the
selection fields, and rejects any payload where `[starting_character, *characters]` is not
a subset of it, does not match the selection (`all`/`random`/`manual`), or disagrees with
`dlc_characters`. The invariant is closed on both ends: a hand-edited or stale payload
cannot claim an actor the options did not entitle, and the mod never sees an actor the
seed did not create.

## Mod side — blocked, never silently changed

The world can only trust a self-declared list; the mod performs the authoritative check at
connect ([`73-slot-data-dlc-drift.md`](73-slot-data-dlc-drift.md)):

* `ApSlotData.TryParse` validates the payload, then `ApDlcEntitlement.Check` runs
  `SdkManager.IsDlcInstalled` on the Unity main thread for every pack used by the seed
  (`starting_character` and `characters`), using the per-platform store id from
  `Data/dlc.json`;
* a pack the seed needs but the player does not own **blocks the session before** the
  `Ap/<seed>/` namespace is switched or reloaded, and shows a native Yes/No dialog naming
  the character, the pack and the store id. **Yes** opens the DLC store page (first missing
  pack), **No** leaves the session blocked;
* a pack declared in `dlc_owned` but unused by the seed is only a warning toast;
* the mod never grants, forces or substitutes an actor. `IsActorEntitled(actorId)` is the
  re-check seam for the character-item path (#75), and a platform without a known store id
  is "cannot verify" (warn and allow), never "not installed".

So the two halves of #58 agree: the world never *creates* an unowned actor, and the mod
never *repairs* a seed that asks for one — the player fixes their YAML or buys the pack.

## Acceptance mapping

| Acceptance point | Pinned by |
|---|---|
| Excluded DLC characters are absent from a seed (no regions, locations, items) | `DlcEntitlementMatrixTest.test_all_16_subsets_with_and_without_collab` (per-actor name/id and count assertions) |
| Collab characters are filtered by `include_collab_characters` | same matrix, `include_collab=False` half |
| Eligible-set size follows the declared packs | same matrix, `len(included_actors)` assertion for all 32 combinations (superset of the N=17/15/13 cases in `EntitledDrawTest`) |
| A random/manual subset keeps the count and pool math | `test_character_selection.py` (N=1/3/5/13/17, `15N + 101` locations, `N-1` character items) |
| An ineligible or excluded `starting_character` is rejected, never substituted | `test_unowned_dlc_start_is_rejected`, `test_disabled_collab_start_is_rejected`, plus the per-pack and collab tests in `StartingCharacterOptionTest` |
| The starting character is drawn inside the included set and placed once | matrix draw assertions and `StartingCharacterPrecollectTest` |
| `slot_data` publishes the filtered actor sets | matrix `fill_slot_data()` assertions, `SlotDataBuildTest`, `slot_data.validate_slot_data` |
| The mod blocks a seed whose packs are missing instead of changing it | [`73-slot-data-dlc-drift.md`](73-slot-data-dlc-drift.md) (client tests and runtime acceptance; not exercised by the world suite) |

## Verification

```bash
cd /path/to/Archipelago
AP_TEST_WORLDS=bbee PYTHONHASHSEED=0 python -m pytest worlds/bbee/test -q
```

The matrix adds 32 generations (≈2 ms each), 128 subtests and 6 rejection subtests, so the
exhaustive coverage stays cheap enough to run on every change. No game launch is involved.
