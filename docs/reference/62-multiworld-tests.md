# Multiworld integration tests (#62)

> Issue: [#62](https://github.com/Magelon-png/BBEeArchipelagoMod/issues/62).
> Status: implemented and verified against Archipelago **0.6.8**.
>
> Sibling documents: [options](51-apworld-options.md),
> [regions/rules](52-apworld-regions.md), [item pool](53-apworld-items.md),
> [locations](54-apworld-locations.md), [packaging](61-apworld-packaging.md),
> [`slot_data`](63-slot-data.md).
>
> Design references: [discovery 38](../discovery/38-archipelago-regions.md)
> (region graph and victory), [issue #44 / seed simulation](../../tools/seed_simulation/README.md)
> (the solo progression-balancing baseline).

Every other world test in `worlds/bbee/test/` generates a **solo slot**: one BBEe
player in a one-player `MultiWorld`. Two Archipelago behaviours make that baseline
incapable of exercising the multiworld features:

- `Main.py` clears `local_items` and `non_local_items` when `multiworld.players == 1`
  (`Main.py:107-109`), so a solo test cannot see either option.
- `Main.py` only calls `balance_multiworld_progression` when `players > 1`
  (`Main.py:205-208`), and the balancer only considers items whose
  `location.player != item.player` (`Fill.py:1569-1572`). The solo slot is a
  no-progression-balancing baseline (see [the #44 note](#the-solo-slot-progression-balancing-no-op)).

`worlds/bbee/test/test_multiworld.py` fills BBEe together with a second game, using
the real fill and the same step order as `Main.main`. No production code changed.

## The dummy-world fixture

A real second game in the repository would be a second product to maintain, so the
fixture defines its own minimal game in the test module:

| Property | Value |
|---|---|
| Game name | `BBEe Multiworld Test Dummy` |
| Regions | `Menu` (always reachable) and `Depths` (needs one Dummy Key) |
| Locations | 20 `Dummy Check n` in Menu, 20 `Dummy Depth n` in Depths |
| Items | 3 × `Dummy Key` (progression), 37 × `Dummy Trinket` (filler) |
| Goal | the three Dummy Keys |

The two-region shape is deliberate. A world whose every location is reachable in
sphere one gives progression balancing nothing to move (measured: the first fixture
version, with all checks in Menu, produced **zero** balancing swaps over ten seeds).
Spreading the dummy's checks over two spheres makes cross-world items appear in
later spheres, like a real game, and gives the balancer something to do.

The dummy never adds a dependency *between* the two worlds: its only gate is its own
key. Everything the multiworld tests prove therefore comes from the fill rules
(locality, item links, balancing), not from the dummy's logic.

### Registration and fixture shape

Defining a `World` subclass registers it in `AutoWorldRegister.world_types` through
the metaclass. Other suites iterate that registry, so the module pops the dummy
immediately and re-registers it only inside the `_dummy_registered()` context manager
used by the fixture. A test asserts the registry is clean before and after a
generation.

`_generate()` mirrors `Main.main` in this order: options → `set_item_links` →
`generate_early` → local/non-local cleanup → `create_regions` → `create_items` →
`set_rules` → `exclusion_rules` → `locality_rules` → `connect_entrances` →
`generate_basic` → `link_items` → `pre_fill` → `distribute_items_restrictive` →
`post_fill` → optional `balance_multiworld_progression` → `finalize_multiworld`.
Item links are set before the collection state is created because
`set_item_links()` registers the group the state has to know about.

## What each test asserts

| Test | Options | Assertion |
|---|---|---|
| `test_natural_fill_places_items_in_both_directions` | defaults | over seeds 1-5, at least one BBEe item lands in the dummy world **and** at least one dummy item lands in BBEe |
| `test_non_local_progressive_zone_access_is_forced_into_the_other_world` | `non_local_items` = `Progressive Zone Access` | all five copies are placed in the dummy world and the BBEe all-state still reaches every location and the goal |
| `test_local_character_items_stay_in_their_world` | `local_items` = the 17 Character items | the 16 placed characters are all in BBEe, none in the dummy, and the slot stays completable |
| `test_ten_seeds_reach_every_location_and_the_goal` | `accessibility: full` | for seeds 1-10: the pool is complete (356 BBEe + 40 dummy), every BBEe location is reachable under `get_all_state()`, `has_beaten_game(state, bbee)` and the dummy goal both hold |
| `test_cross_game_item_link_is_rejected_by_archipelago` | `item_links` on both games | `set_item_links()` raises `Cannot ItemLink across games` |
| `test_linked_characters_are_shared_and_the_seed_stays_completable` | `item_links` on two BBEe slots, plus the dummy | one group holds both BBEe players; only names present in every member's pool are pooled; each common character has one group-owned copy in the pool and one locked copy per member; collecting the group copy makes the character visible to every member; both BBEe slots and the dummy stay completable |
| `test_balancing_keeps_the_slot_completable_and_moves_only_cross_world_items` | `progression_balancing` 0 vs 50, both players | every seed stays completable in both runs; PB never reduces the number of BBEe progression items in BBEe's own world; at least one seed shows a cross-world item relocated (the per-seed cross-world counts are collected and included in the failure message) |
| `test_death_link_does_not_change_logic` | `death_link` false vs true, same seed | identical placement signature, identical reachable location set per sphere, goal reachable in both |
| `test_dummy_game_is_not_left_in_the_world_registry` | — | the dummy game never leaks into `AutoWorldRegister.world_types` / `testable_worlds` |

## Item links in a multiworld

Archipelago refuses to link one named group across two *different* games
(`BaseClasses.set_item_links`: `Cannot ItemLink across games`). A link group is
per game, so "BBEe shares a link with the dummy" is not expressible and the fixture
asserts the rejection instead of faking a link.

The working link test therefore puts **two BBEe slots and the dummy** in one
three-player multiworld and links the two BBEe slots. The measured semantics of
0.6.8:

- a group is registered with the link's member players and the game's item names;
- `link_items()` pools only the names **every member placed**; the shared count is
  the minimum across members. A character that is one slot's precollected starting
  actor is missing from that slot's pool, so it is *not* pooled and stays private to
  the member that placed it;
- `count` new group-owned copies go back into the fill pool, and each member's
  original copies move to locked, logic-only `Item Link: ...` locations
  (`address == None`) whose rule requires the group to already own the item;
- when a group-owned copy is collected, every member's locked copy becomes
  collectible, which is the actual "share": all members receive the item;
- the freed pool slots are filled with `replacement_item` or `create_filler()`.

## The solo-slot progression-balancing no-op

This is expected behaviour, not a bug:

- In a one-player multiworld `Main.py` skips `balance_multiworld_progression`
  entirely (`Main.py:205-208`).
- Even when it runs, the balancer only replaces items whose
  `location.player != item.player` (`Fill.py:1569-1572`). A BBEe item placed in a
  BBEe location is never a candidate, so PB can never move BBEe's own items within
  its own world.
- In a real multiworld PB can pull BBEe items that landed in *another* world's
  locations into an earlier sphere; that is the only kind of movement the world can
  observe.

The measured bands in [the seed-simulation harness](../../tools/seed_simulation/README.md)
(issue #44) are therefore a **no-PB, solo** baseline and must not be compared with
multiworld bands. The reference doc for #44 states the same limitation.

## Acceptance mapping

| Issue text | Test |
|---|---|
| at least one BBEe item in the dummy world and one dummy item in BBEe | `test_natural_fill_places_items_in_both_directions` |
| non-local placement on demand | `test_non_local_progressive_zone_access_is_forced_into_the_other_world` |
| 10 seeds, `full`, every location reachable, `has_beaten_game` under the all-state | `test_ten_seeds_reach_every_location_and_the_goal` |
| `local_items` keeps items home | `test_local_character_items_stay_in_their_world` |
| `item_links` behave and the seed stays completable | `test_cross_game_item_link_is_rejected_by_archipelago`, `test_linked_characters_are_shared_and_the_seed_stays_completable` |
| `progression_balancing` does not break the slot | `test_balancing_keeps_the_slot_completable_and_moves_only_cross_world_items` |
| `death_link` is not a logic gate | `test_death_link_does_not_change_logic` |

## Verification

Reference run on the pinned Archipelago 0.6.8 checkout:

- the module is 9 tests and 20 subtests in ~1.2 s, using 41 real fills (5 natural,
  2 locality, 10 completability, 1 link, 20 balancing, 2 DeathLink, 1 registry check);
- the folder suite is green: **214 passed, 7590 subtests** in ~5.2 s; without this
  module it is 205 passed and 7570 subtests, i.e. the module costs ~1.2 s;
- seeds 1-10 all reach every BBEe location and the goal with `full` and with both
  balancing settings;
- 33-39 of the dummy's 40 checks hold a BBEe item per seed, and dummy items reach
  BBEe in the natural-fill seeds (asserted in aggregate over seeds 1-5);
- balancing relocated at least one cross-world item in 7 of the 10 seeds; the
  cross-world item count stayed the same in 8 seeds and dropped by one in 2 seeds
  (PB moved an item into BBEe's own world);
- `death_link` produced identical placements.

## How to run

The module needs the same environment and command as the rest of the suite, so it
requires no extra setup:

```bash
cd /tmp/opencode/Archipelago
AP_TEST_WORLDS=bbee PYTHONHASHSEED=0 /tmp/opencode/ap-venv/bin/python -m pytest worlds/bbee/test -q
```

Run only the multiworld tests with `... pytest worlds/bbee/test/test_multiworld.py -q`.

## Limitations

- Generation and logic only: no server, client or game runtime is involved, so
  DeathLink delivery, item-link network traffic and PB's in-game effect are out of
  scope.
- The dummy world is a fixture, not a game the project ships.
- Cross-game item links cannot be tested because Archipelago rejects them; the test
  asserts the rejection and links two BBEe slots instead.
- The balancing assertion is "at least one seed shows a relocated cross-world item",
  not "every seed": the balancer only swaps when the algorithm needs to. The
  per-seed cross-world counts are collected for the failure message, and the
  measured result is in Verification rather than hard-coded.
