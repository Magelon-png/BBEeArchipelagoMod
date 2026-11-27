# Changelog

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
