# Changelog

> Versioning policy and release checklist:
> [`docs/reference/versioning.md`](../../docs/reference/versioning.md).

## 4.0.1 - 2026-12-15

Patch release. `schema_version` stays **4** and `catalog_version` stays **5**;
`WORLD_VERSION` and the plugin are **4.0.1**. No item, location or `slot_data` shape
change.

**Zone entry uses the Zone Access copies only.** The `zone_entry_rule` no longer requires
five crystals and five effective Mind levels per preceding zone. This matches the game's
own gateway, removes the early progression-item concentration caused by the extra
requirements, and makes Universal Tracker show zones 2–5 as soon as the copies are
received. The zone 6 Extreme gate and the clear's four-copy requirement are unchanged.
Crystal bands 2–5 still follow the zone-copy pacing; Mind Upgrade copies still cap the
in-game effective level. The world now classifies **Progressive Mind Upgrade** and the
Mind crystals as `useful` (their catalog category), so the fill no longer treats them as
advancement.

Universal Tracker's `validate_slot_data` now follows the documented patch/minor
compatibility rule: a same-major seed is accepted (a 4.0.0 room can be tracked with the
4.0.1 world), while a different major is refused and schema/catalog stay exact.

## 4.0.0 - 2026-12-02

**Breaking** release with the #155/#153 contract changes plus the #179 name fix.
`schema_version` moves to **4** and `catalog_version` to **5**; `WORLD_VERSION` is
**4.0.0**. Item and location ids and keys are unchanged.

**AP-authored name style (#179).** The sentence-case outlier becomes **Progressive Entropy
Reduction** (id `6207001`, key `bbee_item_heat_regulator`), matching **Progressive Mind
Upgrade** and **Progressive Zone Access**. Game-provided actor, Potential, Mind Crystal
and boss names are unchanged. `CatalogNameStyleTest` and the client fixture guard
(`NameStyleGuardTests`) pin the AP-authored set; ids, keys and logic are unchanged.

**Configurable character selection (#153).** New `character_selection`
(`all`/`random`/`manual`), `character_count` (1..17, default 17) and `character_list`
(lowercase character keys) choose how many and which eligible characters a seed includes.
`all` is the default and reproduces 3.x exactly. `random` draws the requested count with
the seed's RNG; `manual` uses the list. Eligibility is unchanged: an unowned DLC or
disabled collab character can never be included. The starting and goal characters are
resolved from the included set, and the goal count/specific character are bounded by it.

* `slot_data.characters` is now the **included subset minus the starting character**;
  `dlc_characters` is the DLC subset of that included set. The three new option fields
  are published, and UT restores them instead of re-drawing. `item_ids`/`location_ids`
  stay the full 244/356 catalog maps.
* Excluded characters contribute no region, zone/boss/clear location, character item or
  Potential line. A subset seed has `15N + 101` locations for its own N; N=1/3/5/13/17
  keep the pool/location balance.
* An over-large `character_count`, an empty/duplicate/unknown/ineligible
  `character_list`, a named starting or goal character outside the included set, and a
  `goal_character_count` above N all stop generation with `OptionError`.

**ASCII hyphen in item and location names (#155).**

* Every per-actor location and Potential-line item uses `Name - Suffix`:
  `<Character> - Zone N`, `<Character> - <boss>`, `<Character> - Clear`,
  `<Character> - <potential>`, `Mind Upgrade - Level N`, `Mind Crystal - <crystal>` and
  `Tactics Collected - <n>`. Hyphens that are part of a real name (`Zero-gun`,
  `Λ-No.11-`) are unchanged.
* 244 item definitions and 356 catalog locations. A default `all` seed
  keeps the previous logic, item pool and placement; a subset seed ships fewer locations
  by design.
* **Migration:** rewrite old em-dash names in YAML `start_inventory`,
  `priority_locations`, `exclude_locations`, `start_hints`, `!hint` and text commands.
  The old names no longer resolve. Existing saves keep mapping by id. Old spoilers,
  hints and cached names differ. `characters` now describes only the included subset;
  use `starting_character` plus `characters` for the roster. A 3.x client and a 4.0.0
  seed block each other in both directions; ship the apworld and the mod together.
* `data.validate_catalog()` rejects U+2014 in any item or location name, and the catalog
  test also checks the committed CSV name columns.

**Debuff burst trap, Escape death and Tactic Rarity (#159/#162/#163/#164).** Folded into
the unreleased 4.0.0 catalog on 2026-12-07.

* The `Trap: Zone Curse` row (`6204002`) is retired into `RETIRED_ITEM_IDS` /
  `RETIRED_ITEM_KEYS` and replaced by `Trap: Debuff Burst` (`6204004`, 20 copies); the
  trap split is 27/20/14. A pending or active zone trap from an older save still resolves
  with the legacy phase expiry.
* Trap names use **Debuff** (`Trap: Short Debuff`, `Trap: Debuff Burst`,
  `Trap: Run Debuff`); `Curse to Boon` is unchanged (#164).
* New `useful` families: `Escape death` (`6208001`, 3 copies; internal `Reborn`) and `Tactic Rarity`
  (`6208002`, 3 copies). They are always placed and replace six trap/filler slots:
  `T+F = 14N - 132 + E` (106 at N=17, 100 at N=15, 92 at N=13).
* The catalog now has **244** definitions. `catalog_version` stays **5** and
  `schema_version` stays **4** because 4.0.0 had not shipped; the client `ItemCount`,
  the three `slot_data` fixtures and the reference tables are regenerated.
* Migration: `Trap: Zone Curse` no longer resolves; use `Trap: Debuff Burst`. `Trap:
  Short Curse`/`Trap: Run Curse` are now `Trap: Short Debuff`/`Trap: Run Debuff`.

**Normal seeds place no Progressive Entropy Reduction copies (#170).** A `normal` seed
publishes the effective `starting_minimum_entropy: 100` / `progressive_entropy_step: 10`
but `progressive_entropy_items: 0`, so the ten freed slots become traps/filler. The item
definition, id and key are unchanged; a `progressive_entropy` seed keeps the derived
count. `validate_slot_data` accepts the legacy normal payload with `10` during restore.

**Client-only behaviour (#165/#173).** The world is unchanged: EP and Repair Kit fillers
are permanent received counts granted again at every individual session start, and a new
AP save completes all 54 PC guide flags plus the safe 35-of-71 quest set (including quests
10 "Power of Mind Crystal", 11 "Abnormal IO" and 12 "Unlimited Potential"; the quest-10
grant of crystal 23 "Domination" is suppressed, so it is bought normally), plot dialogue
90200 (the Ocmic wake that shows the Neo mind-level screen) and 90301 (`BC_01`).
A client-only 4.0.0 follow-up adds the F2 **Progression** tab and the effective mind level
(#177/#178); the world, items, locations and `slot_data` are unchanged. No item, location,
option, `slot_data` field or rule changed; the apworld and mod still pair at 4.0.0.

## 3.2.3 — 2026-12-05

Client-only release (#158). The world, its logic, items, locations and `slot_data` are
unchanged: `schema_version` stays **3** and `catalog_version` stays **4**. The version bump
keeps the apworld and the mod paired so the Universal Tracker checksum matches.

* A `progressive_entropy` seed now keeps the player's last saved unlocked mode (**Normal**,
  **Advanced** or **Extreme**) across a game restart and reconnect. Before this patch every
  login wrote Extreme, which hid a deliberately saved Advanced/Normal choice and made the
  pedestal/HUD show the Extreme Entropy composition.
* Extreme stays the default for a brand-new save, or when the saved mode is invalid or
  locked by the optional mode ladder. The saved Entropy composition, the floor/cap guards
  and a `normal` seed are unchanged.
* The Archipelago option creator now groups the custom options under **Characters**,
  **Victory Goal**, **Difficulty and Entropy** and **Items and Traps**. Each dependent
  option's description names the controlling option and value (for example, the
  progressive Entropy options are ignored under `difficulty_model: normal`). No generation
  or `slot_data` change.
* No new location, item or `slot_data` entry; ship the apworld and the 3.2.3 mod together.

## 3.2.2 — 2026-12-02

Client-only release (#152). The world, its logic, items, locations and `slot_data` are
unchanged: `schema_version` stays **3** and `catalog_version` stays **4**. The version bump
keeps the apworld and the mod paired so the Universal Tracker checksum matches.

* An Extreme boss defeat now advances the matching Advanced-mode Mind Crystal unlock task
  (the 11 `rule_mode = Master` crystals). The crystal is still locked until purchased; the
  AP item and equip gates are unchanged.
* No new location, item or `slot_data` entry; Advanced/Normal kills and crystal acquisition
  behave exactly as before.
* Ship the apworld and the 3.2.2 mod together; a 3.2.1 client does not credit the Extreme
  kill.

## 3.2.1 — 2026-12-02

Client-only release (#154). The world, its logic, items, locations and `slot_data` are
unchanged: `schema_version` stays **3** and `catalog_version` stays **4**. The version bump
keeps the apworld and the mod paired so the Universal Tracker checksum matches.

* A zone-3 **The Lost Gearhulk** kill now credits both zone-3 boss locations for the current
  character (**Defiling Eye** and **Arakune**) when they are still missing.
* No new location, item or `slot_data` entry; normal zone-3 boss kills, the #146 repeat
  sibling credit, shared zone-5/6 bosses and Co-op/Team runs are unchanged.
* Ship the apworld and the 3.2.1 mod together; a 3.2.0 client does not credit the Gearhulk.

## 3.2.0 — 2026-12-01

Client-only release (#146). The world, its logic, items, locations and `slot_data` are
unchanged: `schema_version` stays **3** and `catalog_version` stays **4**. The version bump
keeps the apworld and the mod paired so the Universal Tracker checksum matches.

* The mod credits the sibling zone-boss check when a character repeats an already-collected
  zone 1–4 boss in Advanced or Extreme. Normal repeats, first kills, an already
  checked/pending sibling, zone 5/6 shared bosses and Co-op/Team runs do not change.
* Ship the apworld and the 3.2.0 mod together; a 3.1.x client keeps its old behaviour.

## 3.1.0 — 2026-12-01

Configurable victory conditions and qualified-clear filters (#149). Additive: `schema_version`
stays **3** and `catalog_version` stays **4**. A default YAML generates exactly the previous
goal — **three distinct clears, any difficulty, Entropy 0** — and the logic, locations and item
pool are unchanged.

* New `victory_condition` choice: `distinct_characters` (default), `specific_character` or
  `total_clears`.
* New options: `goal_character_count` (1..17, default 3), `goal_specific_character` (an
  entitled actor, or `random`), `goal_clear_count` (1..99, default 3),
  `goal_minimum_difficulty` (`any`/`normal`/`advanced`/`extreme`) and `goal_minimum_heat`
  (0..100 run Entropy).
* The completion rule follows the selected base condition: N distinct clear locations, the
  named character's clear, or `min(goal_clear_count, clear locations)` distinct clear
  locations. The world cannot see a run's mode or Entropy, so the two filters are applied by
  the mod at the clear event; a below-filter clear still sends its clear location and rewards.
* `goal_specific_character: random` is resolved from the entitled set in `generate_early` and
  the resolved actor is published in `slot_data`, so the in-game goal row can name it.
* Guards: `goal_character_count` above the entitled set raises an `OptionError` naming the
  requested/entitled counts, and an unentitled `goal_specific_character` (unowned DLC pack or
  disabled collab character) raises an `OptionError` naming the missing option.
* **Ship the apworld and the mod together.** A 3.0.0 client warns about the unknown option
  keys and would use the default 3-distinct goal, so a non-default `victory_condition` needs
  the 3.1.0 mod.

## 3.0.0 — 2026-12-01

**Breaking release.** The exact schema/catalog gate now blocks cross-version play in both
directions: a 2.x client cannot read this seed, and a 3.0.0 client cannot read a 2.x seed.
Ship the apworld and the mod together. `schema_version` is **3** and `catalog_version` is
**4**; the catalog has 242 definitions. This folds in the unreleased 2.3.0 work.

Optional item-gated difficulty modes (#108 mode ladder).

* New `difficulty_unlocks` toggle (default `false`), valid only with
  `difficulty_model: progressive_entropy`. When on, the player starts with Extreme only;
  `Advanced Mode` and `Normal Mode` are progression items and the AP clear can be earned
  on the easiest unlocked mode.
* Two new append-only `progression` item definitions: `bbee_item_advanced_mode` /
  **Advanced Mode** (id **6207002**) and `bbee_item_normal_mode` / **Normal Mode**
  (id **6207003**), one copy each. They are only added to the pool when the option is on.
* Catalog: **242 item definitions** (was 240), `catalog_version` **4**. `schema_version`
  is **3**; `world_version` is **3.0.0**. `difficulty_unlocks` is an optional additive
  option field. A 2.x client is blocked by the exact schema/catalog check; ship both
  together. See the corrected policy in `docs/reference/versioning.md`.
* Default seeds (`difficulty_unlocks: false`) keep all three modes available and the
  2.2.0 logic unchanged. The mode unlock items are absent from the pool in that case.
* **Progressive entropy reduction is reclassified `useful` → `progression`** (owner
  decision 2026-12-01). It still gates no location or goal; the classification only
  makes the fill treat the copies as advancement.
* **Configurable ladder.** `starting_minimum_entropy` (0..100, default 100) and
  `progressive_entropy_step` (10 default or 5) set the shared floor
  `max(0, starting − step × copies)`. The world places
  `ceil(starting / step)` regulator copies; 0 starting places none. Both options are
  only applied with `progressive_entropy`; a `normal` seed keeps the effective
  100/10/10 shape. `slot_data.options` publishes the effective settings and the derived
  copy count.

## 2.2.0 — 2026-12-01

The 10-copy **Progressive entropy reduction** ladder (#108 owner decision). It lowers the shared
Advanced/Extreme Entropy floor from the 100 cap to 0.

* One new `useful` item definition: `bbee_item_heat_regulator` / **Progressive entropy reduction**,
  id **6207001**, **10 copies**. Copy *n* sets the shared Advanced and Extreme floor to
  `max(0, 100 − 10·n)` (0 copies = 100, 10 copies = 0). It never gates a location and is
  not in the goal.
* The 10 copies are added to the logic item pool, so they absorb 10 of the trap/filler
  slots; the placed item count still equals the location count (356 at N=17). No trap
  definition changes.
* Catalog: **240 item definitions** (was 239), `catalog_version` **3**. `schema_version`
  stays **2**; `world_version` is **2.2.0** (append-only item addition). A 2.1.x client
  is blocked by the exact catalog check; ship the apworld and the mod together.
* Tests: item definition/pool count, exactly one Progressive entropy reduction (10 copies, useful), no
  location depends on it, fixtures regenerated at 240 items.

## 2.1.0 — 2026-12-01

The `progressive_entropy` difficulty model value (#126). The logic is unchanged from
`normal`; the value tells the mod to apply the progressive Entropy setup (#108).

* `DifficultyModel` gains `option_progressive_entropy = 2` next to `normal = 1`.
  `slot_data.options.difficulty_model` publishes either value, and the validator accepts
  both. `native_heat` (retired) and the never-shipped draft name `forced_max` stay
  rejected, and so do their historical numeric slots (0 and 3).
* `progressive_entropy` is **logic-neutral**: a seed with the same options produces the
  same locations (356 at N=17, 326 at N=15, 296 at N=13), the same 239-definition item
  pool, the same spheres and the same placements as `normal`. Normal, Advanced and
  Extreme stay available from the start; the progressive zone copies and the
  crystal/Mind budget are unchanged.
* The player template and sample list the new value with a player-facing comment. The
  runtime preset (Advanced 50-Entropy budget, full Extreme preset, Extreme selected
  first, save guard) is the mod-side #108 change.
* No item, location, rule or catalog change: 239 definitions / 356 locations at N=17,
  and `catalog_version` stays **2**. `schema_version` stays **2** as well.
* `world_version` 2.1.0. The client validates `difficulty_model` exactly, so a 2.0.0
  client blocks a `progressive_entropy` seed instead of warning; ship the apworld and
  the mod together.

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
