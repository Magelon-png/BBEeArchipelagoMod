# Mind crystal zone rules and the 1.2.0 location set (#115 / #116 / #117)

> Issue: [#117](https://github.com/Magelon-png/BBEeArchipelagoMod/issues/117) — this
> document's owner. It also records the **world-side** halves of
> [#115](https://github.com/Magelon-png/BBEeArchipelagoMod/issues/115) (quest-granted mind
> crystal locations) and [#116](https://github.com/Magelon-png/BBEeArchipelagoMod/issues/116)
> (Mind Upgrade level 1); the mod-side halves ship together with this document's rules
> (epic #68).
> Status: **implemented**, `world_version` **1.2.0**.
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
  `location` (0 for those three), `rule_zone` (see below) and `rule_mode` (V1.1 record).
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
quests reach `Reward`.

`ModelPlayer.Login` also sets `consciousInfo.level = 1` when the saved level is 0, so level
1 would fire on every new save; #116 makes levels 2..50 the milestones.

## Per-crystal zone rules (#117)

Every crystal location keeps its 5-crystal band rule (`crystal_band_rule`) and gains an
`AND Zone N Access` requirement from `CRYSTAL_RULE_ZONE`:

| Rule | Crystals | Effective gate |
|---|---|---|
| Zone 1 (free) | 3 Violent Impact, 5 Trap Resistance, 28 Compliment of Death | band only (zone 1 is free) |
| Zone 2 Access | 6 Indestructible, 10 Infiltration | band + `Zone 2 Access` |
| Zone 3 Access | 16 Defensive Combo, 17 Perseverance, 20 Emotional Value | band + `Zone 3 Access` |
| Zone 4 Access | 18 The More The Merrier, 21 Respite, 22 Discount | band + `Zone 4 Access` |
| Zone 5 Access | 25 Take Initiative, 47 Vengeful Wrath, 51 Solo Performance | band + `Zone 5 Access` |
| Zone 3 Access (owner gate) | 2 Bloodthirst, 8 Blind Rage, 13 Exhilaration, 35 Expanded Foundation, 36-42 the seven Chance Boost crystals | band + `Zone 3 Access` |
| band only (no zone) | 4, 7, 14, 15, 23, 24*, 33*, 34, 43, 45*, 46, 48, 52-56 | band rule only |

\* quest-granted crystals have no location, so their row only records the item.

- **Concussive Strikes (15)** is `GetFromNpc` quest 18: no zone can be derived from its task,
  so it keeps the band rule until the owner supplies a value (issue #117 "Points to
  confirm").
- **Mode**: the game task also carries a mode (`Master` for every group-1 boss kill,
  `Normal` for every phase clear). V1 has no difficulty gate — all three modes are available
  from the start (#87) — so the mode is recorded in `rule_mode` for V1.1 and ignored by the
  rules.
- The gates are **item-only**, not the full zone entry: the acceptance requires that a
  gated crystal is unreachable with only its band crystals and becomes reachable when its
  `Zone N Access` item is present. Zone 1 entries therefore add nothing.
- Implementation: `rules.crystal_location_rule(world, crystal_id)` combines the band rule
  with `state.has(zone_access)`; `rules.connect_all_regions` uses it for every crystal
  region.

### Cycle check

The gates only close **locations**, never items: crystal items and mind copies still come
from the whole pool. The dangerous case is a zone-5-gated crystal whose band is reached
before zone 5 — the band rule still needs its own zone entry and crystals, and the
generation matrix is the guard. The 6-config acceptance matrix runs with the new rules.

## Tests

- `test_catalog`: 356 locations, 39 crystal locations, 49 mind levels, 243 items.
- `test_rules.CrystalZoneRuleTest`: the exact 25-entry rule table, a gated crystal
  unreachable without its zone item and reachable with it, zone 1 free, and an ungated
  crystal needing no zone item.
- `test_mutations`: every zone-access removal now includes the crystals gated on that zone in
  its exact delta, and the mind-copy/post-clear deltas follow the same shape.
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
| #117: Zone 3 Access required for the 11 group-2 crystals and the zone-3 group-1 crystals | rule-table membership test (25 entries) |
| #117: 0 unreachable locations under `full`, goal beatable in every config | generation matrix |
| Crystal items, equipping and the band rule unchanged | 42 crystal items, band test |

## Versioning and coupling

`world_version` is **1.2.0** (major unchanged). A 1.2.0 seed needs the mod release that
ships the #115/#116 halves: it validates the 356-location set (49 mind levels, 39 crystal
locations) and an old seed that still contains the four locations is intentionally
unsupported (the ids are retired). The heat-based V1.1 work stays in #108.
