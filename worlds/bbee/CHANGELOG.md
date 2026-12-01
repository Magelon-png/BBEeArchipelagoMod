# Changelog

> Versioning policy and release checklist:
> [`docs/reference/versioning.md`](../../docs/reference/versioning.md).

## 2.0.0 — 2026-12-01

One Progressive Zone Access family instead of five zone keys (#140) and the Giant Slayer
zone gate (#142). **Breaking:** `schema_version` and `catalog_version` are 2, so a
1.4.x client or a pre-2.0.0 seed is refused; update the apworld and the mod together.

**Migration note.** The `slot_data` field set and types are unchanged, but the item
catalog is not: five zone items are retired and one is added. `schema_version` 2 and
`catalog_version` 2 make the mismatch explicit instead of letting a client half-read an
old item map. Regenerate the seed with the 2.0.0 world. The retired ids/keys stay in the
append-only lists and are never reused. A save from an older mod still loads its ledger:
the pre-2.0.0 `zoneAccess` list is read once as the progressive copy count (it does not
make an old seed playable; the seed's own `slot_data` is refused first).

* The five `Zone N Access` items are retired and replaced by one
  `Progressive Zone Access` item with five copies: copy 1 unlocks zone 2, copy 2 zone 3,
  … copy 5 zone 6. The `zone_access_items` shape stays zones 2..6 → item key (all five
  map to the progressive item), so the field shape is unchanged; the breaking part is
  the catalog generation, expressed as `schema_version` 2 and `catalog_version` 2.
* Only the first copy is handed out early: it is registered once in `early_items`. The
  other four copies are ordinary pool items, placed by the normal fill and the access
  rules. The copy count still gates the chain, so no seed can open all five zones at the
  start; the early pass costs one sphere-1 slot, not five.
* Rules use the copy count: `zone_entry_rule` needs `zone - 1` copies, the Mind tiers
  need `tier - 1` copies and the per-crystal zone gates need `zone - 1` copies. The
  crystal and Mind requirements remain AP access rules; they are not a reason to hand
  out zone keys early.
* Catalog: **239 items** (was 243), the five retired ids/keys are in the append-only
  retiree lists and `catalog_version` is **2**. `item_ids`, `item_keys`,
  `zone_access_items` and the three `slot_data` fixtures are regenerated; a pre-2.0.0
  seed is blocked by the exact catalog check instead of being partly readable.
* **Clear gate (#140, owner decision):** every clear location additionally requires
  **four** `Progressive Zone Access` copies, one more than entering zone 4. A Normal run
  still finishes zone 4 with three copies in-game; the AP clear check and the 3-clear
  goal are conservatively paced at four.
* **Giant Slayer (#142):** the band-1 Mind Crystal (id 4, row `6203003`) now also needs
  one Progressive Zone Access copy (zone 2): `Post First Run AND copy count >= 1`. Its
  item, location id, name, band, priority and quest/location flags are unchanged, and no
  other crystal rule moves. `CRYSTAL_RULE_ROWS` gains `(4, 2)`; the focused rule test
  proves it is unreachable with the milestone alone and reachable with one copy, and the
  0-copy mutation delta grows by that one location.
* Tests: catalog counts and retirement, the one-item-five-copies contract, the single
  early copy, copy-count entry rules (zone, Mind tier, crystal), mutation thresholds for
  0..4 copies, the item/location budget, Universal Tracker and multiworld coverage.

## 1.4.0 — 2026-11-30

Configurable Potential handling: `add_to_pool` or `auto_grant` (#138).

* New `potential_handling` option. `auto_grant` (default) grants the whole received
  Potential line to the character starting a Mind Training session, and immediately when
  the line arrives during a session; no Potential rooms or offers appear. `add_to_pool`
  follows vanilla progression: a received line can be offered in a potential room, shop
  or other reward screen, and selecting it grants one level inside the line, not the
  whole line.
* The option is logic-neutral: no item, location, rule, sphere or catalog change. The
  world publishes it as an optional field under `options`; a seed without the field
  (1.3.x) is read by the mod as `add_to_pool`.
* `world_version` is **1.4.0**; `schema_version` and `catalog_version` stay 1 and the
  catalog stays at 243 items / 356 locations.
* Tests: option default/values, `slot_data` validation and restore, both-values
  generation equivalence, and the player-text guard.

## 1.3.0 — 2026-11-30

Mind-level zone pacing, player-facing option text and a shipped sample YAML (#135, #136,
#137).

* The 49 Mind-level checks keep their ids, names and count, but are split into six tiers
  aligned with the six zones: levels 2-9 open with the first run, 10-17 need `Zone 2
  Access`, 18-25 need `Zone 3 Access`, 26-33 zone 4, 34-41 zone 5 and 42-50 zone 6
  (#136). The chain is contiguous, so a stray higher zone item never opens a later tier;
  tier 1 still needs the first-run milestone. The rule uses no `can_reach`, crystal or
  effective-level requirement.
* Option docstrings and the player template no longer contain discovery or verification
  notes, data-internal fields or unreleased roadmap values; they describe the option, its
  values, its default and the in-game consequence in player terms (#135).
* New `bbee/docs/bbee-sample.yaml`: a complete, valid copy-paste option file shipped
  inside the apworld next to the game-info page. The template and the sample now declare
  the current `requires.version: 0.6.8` / `requires.game: 1.3.0`; a guard test fails if
  either drifts from `version.py` (#137).
* No catalog, id, item or `slot_data` shape change. Newly generated seeds use the tiered
  Mind-level rules; old seeds stay playable.
* Tests: the world suite includes tier mapping, contiguous-chain, no-`can_reach`, sample
  coverage/version and packaging assertions.

## 1.2.1 — 2026-11-29

`accessibility` now defaults to **`full`** instead of `minimal` (owner decision).

* New seeds that omit the option guarantee every check in the seed is reachable; `minimal`
  remains available for short, goal-focused seeds.
* No catalog, item, location or `slot_data` shape change: old seeds keep the accessibility
  recorded in their `slot_data`. `world_version` is `1.2.1`.

## 1.2.0 — 2026-11-29

Mind crystal zone rules and the owner-corrected location set (#117, with the world-side
halves of #115 and #116).

* Locations drop from 360 to **356** at N=17 (N=15: 326, N=13: 296):
  * the three quest-granted mind crystals (24 Straightforward, 33 Plenty of Chances,
    45 Mixture Replenishment) no longer emit checks (#115); their items stay in the pool
    because the AP item still gates equipping;
  * Mind Upgrade level 1 is not a check (#116): levels are **2..50** (49 checks).
* Crystal locations (42 items, **39 checks**) gain per-crystal zone gates (#117):
  the in-game unlock zone for 14 crystals (zone 1 is free) plus the owner's Zone 3 Access
  gate for 11 crystals; Concussive Strikes stays band-only until its zone is confirmed.
  The mode is recorded for V1.1 and ignored in V1.
* Crystal **items** and the Progressive Mind Upgrade copies are unchanged.
* `world_version` is **1.2.0**; the mod must ship the #115/#116 halves before a 1.2.0 seed
  is playable. The four removed location ids/keys are retired.
* Tests: 224 world tests / 7,875 subtests; the 610-row generation matrix passes with
  0 unreachable locations under `full` and the goal reachable in every seed.

## 1.1.0 — 2026-11-27

Difficulty model cleanup for the forced-difficulty mod (#87).

* `difficulty_model` now has one value, `normal`: Normal, Advanced and Extreme are
  available from the start. The `native_heat` milestone approximation is retired and
  `forced_max` is reserved for the V1.1 heat-based lock; `slot_data` rejects both.
* The zone 5/6 difficulty rules no longer depend on `Post First Run`/`Post Clear`.
* `slot_data` rejects the retired `native_heat` value; `world_version` is
  `1.1.0` (same major, so older minor seeds still load with a warning in the
  mods that still accept them).
* Mind-level checks follow the **raw** in-game level from the first run; Progressive Mind
  Upgrade copies only cap the effective attrs/slots/effects. The ten mind bands are still
  used for grouping, but they no longer require a copy to enter.

## 1.0.0 — 2026-11-26

First production Archipelago world.

* Static catalog: 241 item definitions, 360 locations, append-only numeric ids.
* Options: `dlc_owned`, `include_collab_characters`, `difficulty_model`,
  `starting_character`, `trap_percentage`, `death_link`, standard AP common options.
* Per-slot starting character drawn from the entitled set and precollected as a
  `code is None` event; never placed and never `start_inventory`.
* Region graph: six-zone chain per entitled actor, shared zone access, Advanced/Extreme
  milestone rules, mind bands, tactics gate, shared bosses and the 3-distinct-clear
  completion rule. Zones 2–5 are paced by five mind crystals and five effective mind
  levels per preceding zone; crystal locations are five-crystal bands, and zone access
  items are placed early.
* Dynamic-N item pool: `14N − 122 + E` traps/filler (default 50/50 split); item count
  always equals the location count.
* `slot_data` schema v1 with complete/reversible id maps, version fields and a strict
  validator; Universal Tracker regeneration from `slot_data`.
* Packaging: `tools/apworld/build_apworld.py`, `verify_apworld.py`, CI artifact and
  AP 0.6.8 validation.
