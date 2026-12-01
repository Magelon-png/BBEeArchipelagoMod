# Logic mutation tests (#56)

> Issue: [#56](https://github.com/Magelon-png/BBEeArchipelagoMod/issues/56).
> Status: implemented; the mutation suite passes in the world test command. Five
> discovery 38 §8.3 rows no longer match the V1 rules (`native_heat` retired;
> crystal, mind, `post_clear` and starting-precollect expectations changed); each
> is asserted against the rule that actually ships and documented below.
>
> Sibling documents: [options](51-apworld-options.md),
> [regions/rules](52-apworld-regions.md), [item pool](53-apworld-items.md),
> [locations](54-apworld-locations.md), [generation tests](55-generation-tests.md),
> [packaging](61-apworld-packaging.md).
>
> Design references: [discovery 38 §8.3](../discovery/38-archipelago-regions.md),
> [discovery 38 §7.1](../discovery/38-archipelago-regions.md) and
> [§9 pitfalls](../discovery/38-archipelago-regions.md),
> [`worlds/bbee/rules.py`](../../worlds/bbee/rules.py),
> [`worlds/bbee/test/test_rules.py`](../../worlds/bbee/test/test_rules.py).

## What a mutation test proves

A generation test proves that *a* seed can be completed. A mutation test proves
that the graph is **not over-constrained**: remove exactly one progression item
from an otherwise complete collection state, recompute the reachable locations,
and the reachable set must change by exactly the locations whose access rule
depends on that item.

- A location that disappears but is not expected to: a rule references the
  mutated item indirectly (hidden coupling).
- A location that stays reachable but is expected to disappear: the rule is not
  actually enforced (dead gate).

Both directions are asserted, so an unrelated flip fails the test.

## Commands

One command story, identical to the generation tests
([55](55-generation-tests.md)): the whole world suite, run inside the
Archipelago checkout. The mutation tests are ordinary members of it.

```bash
# from the Archipelago checkout; runs generation + rules + mutation tests
AP_TEST_WORLDS=bbee PYTHONHASHSEED=0 /tmp/opencode/ap-venv/bin/python -m pytest worlds/bbee/test -q

# the mutation file alone
AP_TEST_WORLDS=bbee PYTHONHASHSEED=0 /tmp/opencode/ap-venv/bin/python -m pytest worlds/bbee/test/test_mutations.py -q
```

No game installation, DLL, save or extracted JavaScript is involved: the tests
build the world in-process (`WorldTestBase`) and only read
`worlds/bbee/data.py`, `regions.py`, `locations.py` and `rules.py`.

## 1. Mutation table

`worlds/bbee/test/test_mutations.py::LogicMutationTest`, one test per mutation.
At N=17 the unmutated baseline is **356** numbered locations, asserted by
`test_baseline_reaches_every_numbered_location` so a broken baseline cannot make
the deltas pass vacuously.

| discovery 38 §8.3 mutation | Test | Live V1 expected unreachable set | Count at N=17 |
|---|---|---|---:|
| Remove any one of Zone 2/3/4 Access | `test_remove_zone_2_access`, `test_remove_zone_3_access`, `test_remove_zone_4_access` | the copy count drops below that zone: zones `<n>`–6 (zone checks + zone-boss checks + clear), Mind tiers `<n>`–6 (#136), both shared-boss regions, crystal bands `<n>`–5, every per-crystal gate for `<n>`–5, the post-clear crystal bands, Tactics; 0 copies also loses Giant Slayer (band 1 + zone 2, #142); goal unreachable | 295 / 231 / 165 |
| Remove Zone 5 Access | `test_remove_zone_5_access` | zones 5–6, Mind tiers 5–6, `Susanoo`, `Extreme Bosses`, crystal band 5, the 17 clear checks (the clear needs four copies, #140); goal unreachable | 78 |
| Remove Zone 6 Access | `test_remove_zone_6_access` | zone 6 and `Extreme Bosses` only; the goal stays reachable | 28 |
| Remove a character item | `test_remove_a_character_item` | that actor's 6 zone checks + 8 zone-boss checks + clear; another actor asserted still fully reachable | 15 |
| Remove one Progressive Mind Upgrade | `test_remove_one_mind_upgrade_copy` | **empty** delta (the 8.3 expectation predates #77); the same test asserts the real zone-5 boundary: drop to 3 remaining copies (15 < 20 levels) → zones 5–6, shared bosses and crystal band 5 | 0 / 41 |
| Remove one crystal item | `test_remove_one_crystal_item` | **empty** delta (conservative crystal logic, pitfall 7); the crystal's own location is asserted still reachable | 0 |
| Remove `post_clear` (simulate no clear) | `test_remove_post_clear_event` | Tactics and the post-clear crystal bands (bands 6–9); `Extreme Bosses` is asserted still reachable | 27 |
| Switch `difficulty_model` to `native_heat` | `test_normal_model_needs_no_difficulty_gate` | **replaced** — `native_heat` no longer exists (#87); the test asserts the V1 equivalent (see §2) with an exact 38-location reachable set and no milestone event | — |
| Remove the starting actor's precollected item | `test_remove_starting_character_precollect` | that actor's 6 zone checks + 8 zone-boss checks + clear; the other characters keep the shared zone chain (all five progressive copies are pool items) and the goal; the precollect is asserted to be an unplaced `code=None` event item | 15 |

## 2. The `native_heat` row is obsolete: the V1 replacement

Discovery 38 §8.3 was written when the world had a `native_heat`
`difficulty_model` that proxied the native Advanced/Extreme unlock through run
and clear milestones, so switching it changed zone 5/6 reachability.

`native_heat` was retired in [#87](https://github.com/Magelon-png/BBEeArchipelagoMod/issues/87):
V1 has exactly one model, `normal`, in which Normal, **Advanced** (internal
`Master`) and **Extreme** (internal `Expert`) are available from the start.
`rules.can_use_advanced` and `rules.can_use_extreme` are constant `True`, so
there is no difficulty gate left to mutate.

The replacement test asserts the V1 equivalent of "no difficulty gate":

- collect five progressive zone copies plus the zone-5 pacing counts
  (20 crystals, 4 Progressive Mind Upgrade copies = 20 effective levels);
- do **not** collect `Post First Run` or `Post Clear`;
- the reachable set must equal exactly the starting actor's 6 zone regions
  (15 checks), `Susanoo` + `Extreme Bosses` (3 checks) and crystal bands 2–5
  (20 checks) = **38** locations;
- `has_beaten_game` is still `False` (one character's clear is not the
  3-distinct-clear goal), so the test is not secretly a full-win test.

If a heat-based lock returns in V1.1
([#108](https://github.com/Magelon-png/BBEeArchipelagoMod/issues/108)), this
test is the place to reintroduce a real `progressive_entropy` mutation.

## 3. Row-by-row rule drift

The tests assert the shipped rule, not the 8.3 text. Each drift is documented
in the test docstring as well.

### 3.1 Crystals: conservative band logic, not per-item gates

§8.3 says *Remove one crystal item → its crystal location unreachable*. That was
the original model (`has(crystal_item(id))`).

The adopted rule ([52 §Access rules](52-apworld-regions.md), pitfall 7) is
conservative and pacing-only: `rules.crystal_band_rule` gives band 1 to
`Post First Run`, bands 2–5 to the matching `zone_entry_rule`, and bands 6–9 to
`Post Clear`. **No crystal item gates a location.** Removing one of the 42
crystal items therefore flips nothing; it only lowers `rules.crystal_count` from
42 to 41, still far above the 20-crystal zone 5 requirement. The game fires the
unlock on acquisition, so a player can check earlier than the pacing logic —
Archipelago accepts that (pitfall 7). The same rule is unit-tested by
`test_rules.py::ForcedMaxRulesTest::test_crystal_bands_follow_zone_pacing_not_individual_items`.

### 3.2 Mind copies: an effective cap, not a band gate

§8.3 says *Remove one Progressive Mind Upgrade → levels above 5 × remaining
unreachable*. That was the original band model
(`Menu -> mind_band_k` = `has(Progressive Mind Upgrade, k)`).

The adopted rule tracks the **raw in-game level** and is paced by the zone
chain (#136): `rules.mind_tier_rule` gives tier 1 (`Post First Run`) levels 2-9
and requires *N − 1* progressive zone copies for tier *N* (10-17 ... 42-50).
Progressive Mind Upgrade copies still only cap the *effective* level
(`min(copies × 5, 50)`) and are the pacing input of the zone entry rules. The
all-state holds `data.MIND_UPGRADE_ITEM.max_copies == 10` copies; zone 5 needs
20 levels and zone 6 needs none, so one copy fewer (45) flips no location. The
Mind tiers read the progressive copy count, and all five copies are pool items,
so losing seven Mind Upgrade copies does not touch them.

The real threshold is the zone 5 boundary, and the test asserts it: with 4
copies (20 levels) zone 5 opens, with 3 copies (15 levels) zones 5–6, both shared
boss regions and crystal band 5 become unreachable (41 locations).
The test reports the per-copy delta as empty and the boundary delta as the
mutation, instead of asserting a `5 × remaining` band that no longer exists. The
raw-level tier rule is unit-tested by
`test_rules.py::ForcedMaxRulesTest::test_mind_tiers_follow_the_zone_chain_not_copies`
and `test_one_copy_opens_exactly_one_tier`.

### 3.3 `post_clear`: Tactics, not Extreme bosses

§8.3 says *Remove `post_clear` → Tactics and Expert bosses unreachable*. The
team-facing term is **Extreme** bosses.

In V1 `Extreme Bosses` hangs off zone 6 and `can_use_extreme` is always true, so
it is not post-clear gated. Removing the milestone loses Tactics (10 checks) and
the post-clear crystal bands 6–9 (17 checks) only. The test asserts
`Extreme Bosses` stays reachable, which is the positive half of the drift.

### 3.4 Starting precollect and victory

§8.3 says *Remove the starting actor's precollected item → sphere 1 has no
character; victory unreachable*.

- **Sphere 1 has no character item** is true by construction: the starting
  character is an event item (`code=None`) that is never placed in the pool, so
  the pool's character items are exactly `world.placed_characters`. The test
  asserts the code, the classification and the pool contents.
- **Victory unreachable** is no longer true: the goal is three distinct clears
  (discovery 38 §4.2, implemented in
  [#83](https://github.com/Magelon-png/BBEeArchipelagoMod/issues/83)). The five
  progressive copies are normal pool items (#140), so losing the starting actor
  only loses that actor's own zones, bosses and clear; the other characters keep
  the shared chain and still provide the goal. The test asserts the exact
  15-location delta, that only the starting actor's clear is lost, and that
  `has_beaten_game` stays `True`.

## 4. How the exact-delta assertions are built

No literal location list appears in the test file except through the data maps:

| Expected set | Derived from |
|---|---|
| zone checks, zone-boss checks, clear | `world.zone_regions[(actor, zone)]` (built from `data.ZONE_LOCATION` / `data.ZONE_BOSS_LOCATIONS` / `data.CLEAR_LOCATION` in `locations.py`) |
| `Susanoo` / `Extreme Bosses` | `world.susanoo_region`, `world.extreme_boss_region` |
| crystal bands | `data.CRYSTAL_BAND_BY_ID` + `world.crystal_regions` |
| Mind tiers | `data.MIND_LEVEL_TIER` + `data.MIND_LEVEL_LOCATION` (tier from `MIND_LEVEL_CAP`/`ZONES`) |
| Tactics | `world.tactics_region` |
| event items | `world.event_locations[data.POST_FIRST_RUN_EVENT / POST_CLEAR_EVENT]` |

Region membership is read with `_region_locations(region)`, which keeps only
`address is not None` locations, so the two event locations never enter a delta.
The crystal band windows are the only constants, and they are derived from
`data.ZONES`: `LAST_PACED_ZONE = max(data.ZONES) - 1`, bands 2…5 are zone-paced,
bands 6…`data.CRYSTAL_BAND_COUNT` are post-clear.

Each mutation is applied by **rebuilding** the state (`_mutated_state`) instead
of subtracting an item from an already swept state:

```python
state = CollectionState(world.multiworld)      # precollected items only
for item in world.multiworld.itempool:          # every copy except the mutation
    state.collect(item, prevent_sweep=True)
state.sweep_for_advancements()                 # derive the milestone events
```

`CollectionState` keeps an event item it collected during a sweep. Removing the
first zone copy from a swept all-state would leave a stale `Post Clear` in the
inventory and make Tactics look unaffected, which is not what "the copy was
never obtainable" means. The rebuild is the faithful mutation; `dropped_copies`
removes the progressive copies above the threshold from the pool walk, and
`blocked_events` is the same mechanism for "the clear never happened"
(`post_clear`).

`assert_exact_delta(world, state, expected_lost, mutation)` then compares, in
both directions:

```text
reachable_after - reachable_baseline == {}          # nothing gained
reachable_baseline - reachable_after == expected    # exactly what the rule gates
```

Every failure message starts with the mutated row (for example
`hold 0 Progressive Zone Access copies: expected exactly 295
unreachable locations, got 0; ...`) and prints up to five names for each of
`unexpected_lost`, `missing_lost` and `unexpected_gained`. The comparison uses
`self.fail` rather than `assertEqual` so unittest's set diff cannot bury the row
name under every lost location.

## 5. Acceptance mapping

| Issue #56 acceptance item | Where it is satisfied |
|---|---|
| each mutation changes exactly the expected reachability set | `_ExactDelta.assert_exact_delta` (both directions, no unrelated flips) |
| the tests name the mutated rule/catalog row | each docstring names the data row and the rule function; every failure message starts with the mutated name |
| runs in the documented generation-test command | plain `unittest` members of `worlds/bbee/test`, collected by the `pytest worlds/bbee/test` command in §Commands / [55](55-generation-tests.md) |
| no game assets required | in-process world generation only; no game directory, DLL, save, or extracted JavaScript |

Test cost: 12 test methods (1 baseline anchor + 11 mutations, 18 collected tests
with the inherited generic world tests), about 0.3 s for the file at N=17.
