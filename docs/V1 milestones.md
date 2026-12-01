Those are the milestones for the first version of the plugin.

- Game mode supported: Breed (Individual runs)
- Starting character: no pre-collected character. The world draws **one starting actor per slot**
  with a deterministic per-slot RNG (seed + slot), independent of options and fill order, from the
  entitled actors (17 minus unowned DLC; see discovery 21), and publishes it in
  `slot_data.starting_character`. The mod grants it at the login seam; the other N−1 actors are
  the normal character items. The world precollects the starting actor's item for logic but never
  places it, so the item pool stays equal to the locations. Two slots may draw the same actor:
  the guarantee is independence, not uniqueness. The 2026-11-25 Bootstrap Character item /
  `bbee_start` location design was rejected — see discovery 23 §3.2; supersedes discovery 05
- Character sanity (DLC characters only when the pack is owned; missing
  packs block the seed at connect — see discovery 21). DLC ownership is declared by the player in
  the YAML `dlc_owned` option.
- Special actors (ICEY `103701`, The Prisoner `103801`): **included and verified** to start a
  normal Breed run (2026-11-25). N stays 17 when every DLC pack is owned.
- Zone access: 5 shared progression items (`Zone 2 Access` … `Zone 6 Access`). Zone 1 is always
  open. Without the matching item, a Breed run ends at the transition into that zone with a
  forced loss; a restored run in a locked zone ends at the next stage init. See discovery 23 §3.3
- Potential as items: one item per normal `(actorId, orderId)` line; all 171 lines are included
  in every seed (no sampling; see discovery 23 §4)
- Mind upgrades: 49 shared **raw-level** locations (`bbee_mind_level_2..50`; level 1 is the
  save's start value and is not a check, #116); one Progressive
  Mind Upgrade item with **10 copies**, each raising the effective cap by 5. The live
  `ConsciousLevelConf` has 91 rows; V1 caps the raw location prefix at 50, the raw level may
  rise above it and still fires no extra checks, and game effects/slots are capped at
  `min(raw, 5 × copies, 50)` — see discovery 23 §5.1 and discovery 24 §14
- Mind crystals: **V1** — 42 crystal items and 39 crystal unlock locations (one per PC-pool
  crystal with a location). Crystals 24/33/45 are quest-granted at login and are not checks
  (#115). A crystal unlocked in-game is not usable until its item is received; the unlock
  location fires once on first acquisition — see discovery 24 §14.3
- Tactics collected: 10 shared threshold locations, one every 15 tactics up to 150 (`15`, `30`,
  `45`, `60`, `75`, `90`, `105`, `120`, `135`, `150`; 298 valid in the offline dump, **297 live**,
  no `all` check) — see discovery 24 §15
- Crystal/mind economy: reachable in practice; currency-granting useful/filler items (a #23
  follow-up) may help. They never gate a check.
- Zone bosses: 17 characters × 8 bosses (2 possible bosses in each of zones 1–4: Watcher/
  Sweeper, Sand Serpent/Tree of Origin, Defiling Eye/Arakune, Nan-Fire Bite/Oread) = **136
  per-character locations**. Each zone is a 50/50 pair per run; a check fires when that
  character finishes the matching boss room. The 3 zone-5/6 bosses stay shared — see discovery
  24 §16
- Locations: 6 zones per character (run depth levels 1–6) + 3 shared zone-5/6 bosses (Susanoo,
  Take-Mikazuchi, Izanami) + 136 zone 1–4 boss checks + 1 clear per character + 49 shared mind
  levels + 10 tactics thresholds + 39 crystal unlocks = **356 locations**; the seed total is also
  **356** (no bootstrap location: the starting character is `slot_data`, not a check); see
  discovery 24 and discovery 23 §1
- Region graph / logic: one region per `(character, zone)` plus shared boss/mind/crystal/tactics
  regions; the character item gates `Zone 1`, shared `Zone n Access` gates each step, and
  Normal/Advanced/Extreme are available from the start under the V1 `normal` difficulty model.
  Goal: 3 distinct clears with `Zone 2/3/4 Access`. `accessibility` defaults to `full`
  (owner decision 2026-11-29; the earlier `minimal` default was tied to the retired
  difficulty proxy), with `minimal` available for short seeds; see
  [`docs/discovery/38-archipelago-regions.md`](discovery/38-archipelago-regions.md)
- Difficulty: **Normal/Advanced/Extreme availability was V1**; the progressive Entropy
  setup (Advanced 50 budget, Extreme default, guarded menu) ships in 2.1.0
  ([#108](https://github.com/Magelon-png/BBEeArchipelagoMod/issues/108)) and uses the
  `progressive_entropy` model (formerly drafted as `forced_max`).
  progressive Heat Regulator budget. A clear happens at the mode's final phase (Normal zone 4,
  Master 5, Expert 6); keeping all modes available preserves the 3-clear goal. No difficulty
  items in the V1 pool; the 10-copy Expert regulator ladder (cap 100→0) is specified for a
  future release.
  Within a budget the player may redistribute the heat across options (total in
  `[preset, cap]`); it never gates a location — see
  [`docs/discovery/20-difficulty-model.md`](discovery/20-difficulty-model.md)
- Tactic-type checks (use 5 different tactics of a type) are **documented but not V1**; see
  discovery 24 §17
- Victory condition (Run clear with 3 characters)
- Randomized items: characters (17 definitions, 16 placed per seed) + one Progressive Zone
  Access item (5 copies, #140), potential lines (171), progressive mind upgrades (10 copies),
  mind crystals (42), traps (3 tiers, 56 copies by default) and Exchange Points/Repair Kit/AP/
  Fragmented Mind filler (56 copies by default, buffered when received outside a Mind Training
  session); all 356 pool items for 356 locations (the first zone copy is the only
  `early_items` entry), plus one precollected starting-character item that is never
  placed — see discovery 23. There are **no
  difficulty items in V1**; the 2.2.0/2.3.0 Progressive entropy reduction ladder
  (configurable copy count, `progression`) is specified in discovery 20
- Item ids: every definition has a **stable numeric AP item id** in the catalog (`itemId`), in
  fixed ranges (6200000+ characters, 6201000+ potential lines, 6202000+ mind items,
  6203000+ crystals, 6204000+ traps, 6205000+ filler, 6206000+ zone access; the five
  per-zone ids are retired, `6206006` is the progressive item), all inside
  6200000–6300000. `6200018` (Bootstrap Character) is retired and never reused. The world owns the
  ids; the mod maps `ItemInfo.ItemId` through `slot_data.item_ids` and never guesses — see
  discovery 23 §2.2
- Location ids: every location has a **stable numeric AP location id** in the separate
  `6300000–6400000` range (catalog `docs/data/24-location_catalog.csv`). The world publishes
  `slot_data.location_ids`; the plugin sends the numeric id — see discovery 24 §6.2
- DeathLink supported (world option `death_link` defaults to `false`)
- Traps enabled
- UI => in-game
- Universal Tracker: **YAML-less support** via `ut_can_gen_without_yaml` and `slot_data`
  (`options` + random results + the existing id/key maps); the player runs UT separately, it is
  read-only and the tracker UI is UT's. `normal` and `progressive_entropy` are both
  tracked from `slot_data`; the latter is the 2.1.0 setup. See
  [`docs/discovery/37-universal-tracker.md`](discovery/37-universal-tracker.md)

## Implementation map (V1 close-out)

Every milestone above maps to an implemented issue; the acceptance record and the
remaining owner-run checks are in
[`docs/reference/91-v1-acceptance.md`](reference/91-v1-acceptance.md).

| Milestone | Issue(s) |
|---|---|
| Individual Breed only; Co-op/Team excluded | #16, #70; Team runtime is V1.1 #48 |
| Starting character, character items, DLC entitlement | #51, #58, #73, #75 |
| Zone access and forced loss | #52, #78, #81 |
| Potentials | #76 |
| Mind levels, Progressive Mind Upgrade, crystals | #77, #115, #116, #117 |
| Tactics | #84 |
| Zone bosses and shared bosses | #82 |
| Clear checks and 3-clear goal | #83 |
| Item ledger, exactly-once receipt, unknown-item repair | #74 |
| Traps | #79 |
| Filler (EP, Repair Kit, AP, Fragmented Mind) | #80 |
| DeathLink | #85, #98 |
| Tutorial skip, open lobby, pedestal | #86 |
| Normal/Advanced/Extreme availability | #87 (the 2.1.0 progressive Entropy setup is #108/#126) |
| In-game UI, login, log, hints, chat, progress | #88, #89, #101, #102, #103, #131 |
| Save isolation (`Ap/<seed>/`) and adoption | #71, #90 |
| `slot_data`, DLC and drift | #63, #73 |
| Versioning policy and enforcement | #128 |
| Release diagnostics strip | #122 |
| AP world catalog, logic, tests, packaging, UT | #50–#65, #117 |
| V1 acceptance, player docs and release packaging | #91 |
