# Mind crystal zone rules and the 1.2.0 location set (#115 / #116 / #117)

> Issue: [#117](https://github.com/Magelon-png/BBEeArchipelagoMod/issues/117) — this
> document's owner. It also records the **world-side** halves of
> [#115](https://github.com/Magelon-png/BBEeArchipelagoMod/issues/115) (quest-granted mind
> crystal locations) and [#116](https://github.com/Magelon-png/BBEeArchipelagoMod/issues/116)
> (Mind Upgrade level 1); the mod-side halves ship together with this document's rules
> (epic #68).
> Status: **implemented**, `world_version` **2.1.0** (the zone gate reads the #140
> Progressive Zone Access copy count since 2.0.0; #142 moved Giant Slayer onto it;
> 2.1.0 adds the logic-neutral `progressive_entropy` value, #126).
>
> Sibling documents: [mind](77-mind.md), [`slot_data`](63-slot-data.md),
> [options](51-apworld-options.md), [generation tests](55-generation-tests.md).
>
> Design references: discovery [19](../discovery/19-game-state-surface.md) §6,
> [23](../discovery/23-archipelago-items.md) §5.1,
> [24](../discovery/24-location-catalog.md) §14.2/§14.3,
> [38](../discovery/38-archipelago-regions.md) §4.2/§5.7.

## The 1.2.0 location set

The catalog drops four locations and keeps every item:

| Group | Before | After | Why |
|---|---:|---:|---|
| Per-actor checks (6 zones + 8 zone bosses + 1 clear) | 15 N | 15 N | unchanged |
| Shared bosses | 3 | 3 | unchanged |
| Mind-level checks | 50 (levels 1..50) | **49 (levels 2..50)** | #116: a new save starts at level 1 |
| Mind-crystal checks | 42 | **39** | #115: crystals 24, 33 and 45 are granted at login by NPC quests |
| Tactics checks | 10 | 10 | unchanged |
| **Total at N=17 / 15 / 13** | 360 / 330 / 300 | **356 / 326 / 296** | 15 N + 101 |

The **items** are unchanged: 42 crystal items and 10 Progressive Mind Upgrade copies stay in
the pool. The three quest-granted crystals are still items because the AP item gates
*equipping*; they just never emit a check. Mind level 1 still exists in the game (it is the
save's initial value) and still counts for the effective cap; it is not a milestone.

### Data and code

- `docs/data/23-mind_crystals.csv` gains four columns: `quest_grant` (1 for 24/33/45),
  `location` (0 for those three), `rule_zone` (see below) and `rule_mode` (consumed by the
  client from 3.2.2; see the mode note below).
- `docs/data/24-location_catalog.csv` loses `6304001` (`bbee_mind_level_1`), `6306019`
  (`bbee_mind_crystal_24`), `6306022` (`bbee_mind_crystal_33`) and `6306033`
  (`bbee_mind_crystal_45`).
- `tools/apworld/generate_world_data.py` emits a new `CRYSTAL_RULE_ROWS` block;
  `worlds/bbee/data.py` derives `CRYSTAL_RULE_ZONE` and validates 356 locations, 39 crystal
  locations (a subset of the 42 bands) and mind levels 2..50.
- The four removed ids and keys are listed in `RETIRED_LOCATION_IDS` /
  `RETIRED_LOCATION_KEYS`, so they can never be reused.
- `worlds/bbee/locations.py` skips a missing level, so band 1 holds levels 2..5 and the
  following bands are unchanged.
- `tools/seed_simulation/bbee_world/data.py` has the matching guards; the reference
  simulator reads the CSVs, so it follows the same catalog.

## Why these checks are excluded

`ModelPlayer.CheckCrystalStatus()` grants a `ConsciousCrystal` for every `GetFromNpc`
crystal whose quest is in `EQuestState.Reward` when the save loads without it. The
#86 bootstrap forces the main quest chain to `Reward`, so on the second login crystals 24
(Straightforward), 33 (Plenty of Chances) and 45 (Mixture Replenishment) appear for free.
The owner decision in #115 keeps that vanilla behaviour (the crystals stay visibly
unlocked, no firewall, no save rewrite) and stops emitting their locations instead. The
other four `GetFromNpc` pool crystals (15, 23, 34, 43) are out of scope until their own
quests reach `Reward`. The #173 bootstrap completes quest 10, so crystal **23** can also
be owned from the quest path; unlike 24/33/45 it keeps its location and check. [Discovery 46 §5.4](../discovery/46-complete-tutorial-quests.md#54-checkcrystalstatus-a-ids-from-b)
identifies those quests (18/10/14/22) and confirms that writing them would grant four
located crystals, which is why the full 71-quest completion is a no-go.

`ModelPlayer.Login` also sets `consciousInfo.level = 1` when the saved level is 0, so level
1 would fire on every new save; #116 makes levels 2..50 the milestones.

## Per-crystal zone rules (#117)

Every crystal location keeps its 5-crystal band rule (`crystal_band_rule`) and gains an
`AND zone copies` requirement from `CRYSTAL_RULE_ZONE`. Under the #140 model, a recorded
`rule_zone = N` means `zone - 1` copies of Progressive Zone Access:

| Rule | Crystals | Effective gate |
|---|---|---|
| Zone 1 (free) | 3 Violent Impact, 5 Trap Resistance, 28 Compliment of Death | band only (zone 1 is free) |
| Zone 2 (1 copy) | 6 Indestructible, 10 Infiltration, **4 Giant Slayer** (#142) | band + 1 `Progressive Zone Access` |
| Zone 3 (2 copies) | 16 Defensive Combo, 17 Perseverance, 20 Emotional Value | band + 2 copies |
| Zone 4 (3 copies) | 18 The More The Merrier, 21 Respite, 22 Discount | band + 3 copies |
| Zone 5 (4 copies) | 25 Take Initiative, 47 Vengeful Wrath, 51 Solo Performance | band + 4 copies |
| Zone 3 (2 copies, owner gate) | 2 Bloodthirst, 8 Blind Rage, 13 Exhilaration, 35 Expanded Foundation, 36-42 the seven Chance Boost crystals | band + 2 copies |
| band only (no zone) | 7, 14, 15, 23, 24*, 33*, 34, 43, 45*, 46, 48, 52-56 | band rule only |

\* quest-granted crystals have no location, so their row only records the item.

- **Concussive Strikes (15)** is `GetFromNpc` quest 18: no zone can be derived from its task,
  so it keeps the band rule until the owner supplies a value (issue #117 "Points to
  confirm").
- **Mode**: the game task also carries a mode (`Master` for every group-1 boss kill,
  `Normal` for every phase clear). V1 has no AP difficulty gate — all three modes are
  available from the start (#87) — so `rule_mode` never adds a logic rule. Since 3.2.2
  the **client** consumes `rule_mode` for the 11 `Master` boss-kill crystals: an Extreme
  kill also advances the matching Advanced-mode task (#152, see
  [`77-mind.md`](77-mind.md)). The zone/band rules themselves still ignore the column.
- The gates are **item-only**, not the full zone entry: the acceptance requires that a
  gated crystal is unreachable with only its band crystals and becomes reachable when the
  matching progressive copies are present. Zone 1 entries therefore add nothing.
- **Giant Slayer (4)** is the only band-1 crystal with a zone requirement (#142): Post
  First Run alone is not enough, one progressive copy opens it. `rule_mode` stays empty.
- Implementation: `rules.crystal_location_rule(world, crystal_id)` combines the band rule
  with `state.has("Progressive Zone Access", zone - 1)`; `rules.connect_all_regions` uses
  it for every crystal region.

### Cycle check

The gates only close **locations**, never items: crystal items and mind copies still come
from the whole pool. The dangerous case is a zone-5-gated crystal whose band is reached
before zone 5 — the band rule still needs its own zone entry (copy count), and the
generation matrix is the guard. The 6-config acceptance matrix runs with the new rules.

## Tests

- `test_catalog`: 356 locations, 39 crystal locations, 49 mind levels, 244 items.
- `test_rules.CrystalZoneRuleTest`: the exact 26-entry rule table, a gated crystal
  unreachable without its copies and reachable with them, zone 1 free, and Giant Slayer
  needing Post First Run + 1 copy.
- `test_mutations`: every progressive-copy threshold includes the zone-copy-gated crystal
  bands in its exact delta (0 copies also loses Giant Slayer); the Mind Upgrade delta is
  empty and the post-clear delta follows the same shape.
- `test_locations`, `test_items`, `test_options`, `test_slot_data`, `test_generation`,
  `test_multiworld` and `test_packaging`: the new counts and the 15 N + 101 / 6 N + 55
  formulas.
- `tools/apworld/run_generation_tests.py --seeds 100`: hard assertions (sphere 1 = 3, no
  unreachable location under `full`, goal reachable under `minimal`) with the gated graph.

## Acceptance mapping

| Issue acceptance | Evidence |
|---|---|
| #115: no check for crystals 24/33/45; items stay; old seeds unsupported | catalog rows removed, items present, `world_version` 1.2.0 |
| #116: no level-1 check; levels 2..50; effective cap unchanged | `MIND_LEVEL_LOCATION` 2..50, band 1 = 2..5, cap still 50 |
| #117: gated crystal unreachable without its `Zone N Access`, reachable with it | `CrystalZoneRuleTest` |
| #117: two progressive copies required for the 11 group-2 crystals and the zone-3 group-1 crystals | rule-table membership test (26 entries since #142) |
| #117: 0 unreachable locations under `full`, goal beatable in every config | generation matrix |
| #142: Giant Slayer needs one Progressive Zone Access copy on top of its band | `test_band_one_crystal_can_require_one_copy`, `CRYSTAL_RULE_ZONE[4] == 2` |
| Crystal items, equipping and the band rule unchanged | 42 crystal items, band test |

## Versioning and coupling

`world_version` is **2.1.0**. The catalog is still the 2.0.0 one (239 items / 356
locations, `schema_version`/`catalog_version` 2); 2.1.0 adds only the logic-neutral
`progressive_entropy` value and its fixtures. A 2.1.0 seed needs the matching mod; a
pre-2.0.0 seed is blocked by the exact catalog check (the five per-zone ids are retired).
The rule change itself only affects newly generated seeds. The `progressive_entropy`
runtime setup is the mod-side #108 change.
