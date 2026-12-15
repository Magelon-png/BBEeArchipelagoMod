# Changelog

This file records the **client mod** releases. The Archipelago world has its own
changelog at [`worlds/bbee/CHANGELOG.md`](worlds/bbee/CHANGELOG.md); the two numbers
follow the same version from V1 onward (see
[`docs/reference/versioning.md`](docs/reference/versioning.md)).

## 4.0.1 - 2026-12-15

Ships with AP world **4.0.1**. Patch: the world's zone entry now requires only the
`Progressive Zone Access` copies, and `Progressive Mind Upgrade`/Mind crystals are
classified `useful` for the fill. Universal Tracker accepts a same-major seed (4.0.0 room
with the 4.0.1 world); schema/catalog stay exact. No item, location, catalog or
`slot_data` change; the client behavior is unchanged and the plugin version mirrors the
world.

## 4.0.0 - 2026-12-02

Ships with AP world **4.0.0**. This is a **breaking** release: `schema_version` moves to
**4** and `catalog_version` to **5**. The ids and keys are unchanged.

**ASCII hyphen in names (#155).** The separator in every per-character location and
Potential-line item is now the spaced ASCII hyphen (`Name - Suffix`) instead of the em
dash (U+2014). For example `Ragna the Bloodedge - Zone 1`, `Jin Kisaragi - Attack`,
`Mind Upgrade - Level 2`, `Mind Crystal - Flow State` and `Tactics Collected - 15`.
Hyphens that are part of a real name (`Zero-gun`, `Λ-No.11-`) are unchanged.

**AP-authored name style (#179).** The one sentence-case outlier is fixed:
**Progressive Entropy Reduction** (id `6207001`, key `bbee_item_heat_regulator`) replaces
`Progressive entropy reduction`, matching **Progressive Mind Upgrade** and **Progressive
Zone Access**. This is the only catalog rename; every game-provided actor, Potential,
Mind Crystal and boss name is unchanged, including `Λ-No.11-`, `Fubuki /Sekkajin`,
`Zero-gun: Fenrir/Bullet Rain`, `Universal Enhancement Ⅰ`/`Ⅱ` and `Curse to Boon`. The
AP-authored set (prefixes, progressive families, mode items, location wrappers) is now
covered by a world style test and a client fixture guard; ids and keys are unchanged.

**Configurable character selection (#153).** New `character_selection` (`all`/`random`/
`manual`), `character_count` (1..17, default 17) and `character_list` (lowercase
character keys) options choose how many and which eligible characters a seed includes.
`all` is the default and reproduces 3.x exactly. `random` draws the requested count with
the seed's RNG; `manual` uses the list. An unowned DLC or disabled collab character is
never eligible. The starting and goal characters are resolved from the included set, and
`goal_character_count`/`goal_specific_character` are bounded by it.

- `slot_data.characters` is now the **included subset minus the starting character**;
  `dlc_characters` is the DLC subset of that included set. The three new option fields
  are published, and `item_ids`/`location_ids` stay the full 244/356 catalog maps.
- The mod accepts the subset, keeps the goal bounds against it, reports
  `selection=... eligible=... included=... excluded=...` in the slot-data log, and F2
  lists only the included characters (#171). Excluded characters are absent from the
  list, detail pane and totals; the temporary "not in this seed" row is removed.
- Excluded characters contribute no region, zone/boss/clear location, character item or
  Potential line. A default `all` seed keeps 356 locations and now 244 item definitions.

**Normal seeds place no Progressive Entropy Reduction copies (#170).** The item only
affects the `progressive_entropy` Entropy floor, so a `normal` seed now publishes
`options.progressive_entropy_items: 0` and the ten freed slots become traps/filler. A
legacy normal payload that still says `10` is accepted and normalized to 0. The item
definition, id and key are unchanged; a `progressive_entropy` seed keeps the derived
count (10 for 100/10, 20 for 100/5, 5 for 50/10, 0 for a 0 starting minimum). F2 also
omits the Progressive Entropy Reduction line for a normal seed, because there is no AP
minimum Entropy (#170).

**Debuff burst trap, Escape death and Tactic Rarity (#159/#162/#163/#164).** Added on
2026-12-07 while 4.0.0 was still unreleased, so they fold into the same catalog 5.

- `Trap: Zone Curse` (`6204002`, `bbee_item_trap_zone`) is retired and never reused. It is
  replaced by `Trap: Debuff Burst` (`6204004`, `bbee_item_trap_burst`, 20 copies): one
  receipt applies 1 to 5 distinct pool-1 debuffs at the same room finish, all lasting five
  rooms. The applied **and** expired notices are aggregated — one toast when the burst
  lands and one when the tier's budget ends, never one per debuff. A pre-4.0.0 ledger's
  pending/active zone trap still resolves with its legacy
  phase-boundary expiry. The trap split stays 27 short / 20 burst / 14 run, so the item
  count is unchanged by this swap.
- **Intermittent Butterflies** (pool-1 debuff 8040) is selectable again, so all 15
  individual debuffs are in the random pool. V1 had disabled it after a room-completion
  block was attributed to its spawned actors; the block was later traced to a vanilla
  bug where clearing a room very fast can soft-lock the room until the player returns to
  the main menu. It reproduces under God mode without the debuff, so the debuff is not
  the cause.
- Trap display names now say **Debuff** (`Trap: Short Debuff`, `Trap: Debuff Burst`,
  `Trap: Run Debuff`) and the player-facing trap text follows (#164). `Curse to Boon`
  (Mind Crystal 43) is a game-provided name and is unchanged.
- `Escape death` (`6208001`, 3 copies; internal `Reborn`) grants one extra Escape death at the start of every
  individual Mind Training session, permanently, through the game's own
  `ExtraRebornMax`/`SetExtraRebornCount` path.
- `Tactic Rarity` (`6208002`, 3 copies) raises the guaranteed tactic rarity floor by one
  tier per copy (`min(4, copies + 1)`); every selectable card of a new offer is raised,
  with the native `QualityPoint` delta preserved. The F2 row names the guaranteed tier by
  its game badge colour (`Tactic Rarity: 3/3 copies - Guaranteed gold tactics`) instead of
  a raw floor number.
- Player-facing UI copy capitalises the first word of every section after a spaced `-` or
  `|` (`... - Minimum Entropy 0`, `Zones: ...`, `... | Victory not sent`, the footer
  bars), and the unknown-Potential fallback uses the ASCII ` - ` separator
  (`<actorId> - Potential <orderId>`). An `any` goal difficulty always renders the
  "Any difficulty" filter (including with a minimum Entropy, e.g.
  `... | Any difficulty, min Entropy 50 | ...`); "Minimum Any" never appears.

A 4.0.0 normal seed's trap/filler budget becomes `T+F = 14N - 132 + E`: 106 slots at
N=17, 100 at N=15 and 92 at N=13. The F1/F2 diagnostics add `reborn=` and
`tacticRarity=` rows. No `slot_data` shape change: the new ids appear in the existing
`item_ids`/`item_keys` maps.

**Zone 1–4 boss route pinned at session start (#186, client-only).** An AP-armed individual
Mind Training session now computes the complete zone 1–4 boss route when the run starts and
uses it for every zone boss room instead of rolling each boss on entry. The route mirrors
vanilla's deterministic selection for the run seed, is persisted in the save ledger across
reloads and is exposed in F1 and a new **Bosses** tab in F2. The phase-3 theme branch is
precomputed per theme. Susanoo, Take-Mikazuchi and Izanami (the phase 5/6 shared bosses) are
excluded and keep vanilla behavior. No item, location, catalog or `slot_data` change.

- The pin path applies the same individual-session gate as the compute path
  (`BreedDungeonConf.tag` single/newbie): a Co-op/Team model inherits the wrapped
  `randomStageIdx` and always keeps the vanilla roll (`bbee_bosses.js` v6).
- The route mirrors vanilla's boss-branch pool order: the first `Boss` room of a phase
  rolls `mustStageList` (falling back to `stageList`), a `FinalBoss` room rolls
  `stageList` first. The route's run key is mod-owned (`run-<timestamp>-<actor>-<random>`)
  because the game rewrites `baseInfo.beginTimestamp` on load and after every room
  (discovery 40).

**Permanent filler session grant and complete new-save bootstrap (#165/#173,
client-only).**

- **EP and Repair Kit are permanent received counts.** Every individual Mind Training
  session starts with `EP copies × 200` Exchange Points and up to the game's native flask
  maximum in Repair Kits. The grant is not consumed, a mid-session receipt applies from
  the next session, a restored session is skipped, and a pre-4.0.0 save recovers the
  counts from the applied item stream on the next connected load. AP and Fragmented Mind
  keep their one-shot lobby behaviour. F1/F2 show the received counts and the session
  grant.
- **A new AP save completes every PC tutorial/guide flag and the safe quest subset.** The
  bootstrap writes the 54 PC guide keys and the 35-quest set (mains through quest 12,
  the 1001–1012/2000–2007 branches and 3100/3101) as `Reward`, without `HandIn`; dialogues
  30000 (plot-fragment switch), 90200 (Ocmic wake / Neo mind-level screen) and 90301
  (`BC_01`) stay finished. Quest 32,
  the ICEY chain and the final quests are intentionally omitted, so plot fragments and
  the station are unchanged. The owner's 2026-12-08
  follow-ups added quests 10 "Power of Mind Crystal", 11 "Abnormal IO" and 12
  "Unlimited Potential". Quest 10 stays completed, but `bbee_mind.js` v5 drops the native
  `GetFromNpc` grant of crystal 23 "Domination" on the `PlayerInitialize` path, so a new
  save no longer gets Domination for free: the crystal must be bought, its location fires
  on that acquisition, and the AP item keeps gating equipping. Crystals 24/33/45 remain
  the no-location quest grants. A restart posts nothing and an existing save is never
  rewritten; an existing save that already received crystal 23 from the earlier build
  keeps it.
- No item, location, catalog or `slot_data` shape change; the apworld and mod still pair
  at 4.0.0.

**F2 Progression tab and effective mind level (#177/#178, client-only).** F2 now has
**Characters**, **Shared** and **Progression** tabs. Shared lists only the four shared
location families (Mind levels, Mind Crystals, Tactics, shared bosses); Progression shows
`Effective mind level: min(raw, 5 × copies, 50)` with the raw level and `copies/10`,
Zone access, the entropy floor (omitted on a `normal` seed), unlocked difficulties, the
goal, and the Escape death, Tactic Rarity and filler rows. The mind value comes from the
live raw level and the ledger copies, shows a waiting row instead of `0` before the first
watcher snapshot, and keeps the last value in the cached model with the existing offline
marker. F1 `progress=` adds `mind=effective/raw copies=n`. No item, location or
`slot_data` change.

**Potentials in Co-op and online Team (client-only).** With `potential_handling:
auto_grant`, the mod now grants the received Potential lines in Co-op and Team runs too.
Both FesActors are reconciled independently (P1 `ModelBreedDungeon`, P2
`ModelSecondBreedDungeon`) against each actor's own received `actorId` lines, so a partner
whose character has no lines in this slot gets nothing. The offer pool is closed in
`auto_grant` for every Breed context; `add_to_pool` is unchanged and keeps filtering both
players' offers. No item, location, `slot_data`, catalog or world change. F1 `potential=`
reports `actors=` for the reconciled set.

**Progressive Entropy preset race fixed (client-only, #185).** On an existing
`progressive_entropy` save the forced Entropy path now waits for the item ledger before it
is armed. The plan used to be built with the null-ledger `0` regulator count, so the
native login heat save could replace a valid composition with the 0-regulator preset
(most visible after an unclean quit such as `Alt+F4`). A new save still gets the first-run
preset, and a composition at or above the real floor is preserved. No item, location,
`slot_data`, catalog or version change.

**Non-DLC character colours (#176).** On an AP save, every colour that is free without a
DLC purchase is unlocked for the characters the save owns, through the game's own
resource path (81 durable rows, including the 16 boss-rush colours). DLC packs, the
collaboration palette, the NS2 gift row and the quest-gated co-op colours stay locked. Cosmetic only: no AP item, location,
`slot_data` or wire change, and a vanilla save is untouched. F1/startup reports
`colours=…`.

### Guards

- `worlds/bbee/data.validate_catalog()` rejects an em dash in any item or location name
  at world import, and the world catalog test checks both `data.py` and the committed CSV
  name columns.
- The mod test suite rejects U+2014 in the shipped `slot_data` fixtures (`item_keys` and
  `location_keys`) and in `Data/ui_strings.json`.
- The F2 actor-name fallback now splits on the spaced ASCII `" - "`.

The #155 name change keeps every id and key. The #159 trap swap retires one id/key into
the retiree lists and adds one, and #162/#163 add two families; the catalog ends at 244
item definitions and 356 catalog locations, and a default `all` seed keeps the same
locations and logic.

## 3.2.3 — 2026-12-05

Ships with AP world **3.2.3**. The world logic is unchanged: `schema_version` stays **3**
and `catalog_version` stays **4**; the bump carries the client-only fix.

The **progressive Entropy** setup now keeps the player's saved mode and composition across
restarts (#158).

- On login, a `progressive_entropy` seed keeps the last saved **Normal**, **Advanced** or
  **Extreme** mode when it is valid and unlocked. Before this patch every login wrote
  Extreme, so a deliberately saved Advanced/Normal choice was replaced on the next launch
  even though its Entropy composition was still in the save.
- **Extreme** remains the default only for a brand-new save, or when the saved mode is
  invalid or locked by `difficulty_unlocks`. An unknown load state (late install) keeps a
  valid saved mode instead of guessing "new".
- The saved Entropy composition still wins inside the floor/cap; a below-floor or
  above-cap selection is still replaced or refused with the native message. A `normal`
  seed still performs no mode write.
- `Difficulty/ApDifficultyModePolicy.cs` owns the pure seed-or-restore decision (unit
  tested); `js/bbee_difficulty.js` v5 applies it once per session and reports
  `modeSeeded`, `modeChoice` and `modeSource` in F1 `difficulty=`.
- No `slot_data`, catalog, item, location or world-logic change.

### Added

- **Grouped option creator with dependency notes (#168).** The Archipelago option creator
  now groups the custom options under **Characters**, **Victory Goal**, **Difficulty and
  Entropy** and **Items and Traps**. Each dependent option's description names the option
  and value that disables or ignores it: the progressive Entropy options are ignored under
  `difficulty_model: normal`, `difficulty_unlocks` with `normal` stops generation, and the
  unused goal options are named for each `victory_condition`. Standard AP options stay in
  the common sections. No generation, `slot_data`, catalog or AP wire change;
  `WORLD_VERSION` stays **3.2.3**.

### Fixed

- **`goal_minimum_heat` now reads the baked Entropy from the right object (#149 in-game
  pass).** `js/bbee_clear.js` read `BattleBreedRun.dungeon.baseInfo.heat`, but that client
  dungeon is a fresh `STBreedDungeon` and `SetStartData` never copies `heat`; only a restored
  run gets the loaded object. A run started in the current session therefore reported
  `heat=0` and silently failed every `goal_minimum_heat` filter. The module now reads the
  server `ModelBreedDungeon.Instance.baseInfo.heat` (guarded by dungeon id/mode) and keeps
  the run copy as the restore fallback (`js/bbee_clear.js` v4, `heatSource=model|run` in the
  completion/`clear=` row; discovery 41). The missed live clear cannot be repaired (no
  per-clear heat is stored) and has to be replayed.
- **Live-run guards hardened across the scripts (#149 follow-up, #174).** A code-read audit against
  the game's `BattleBreedRun` (Discovery 42) found the same client-copy problem as the heat
  fix in three more places: `deathlink`'s finished gate, `filler`'s `runFinished` and
  `traps`'s `phaseFinished` (which read a nonexistent `run.phaseFinished`). They now use the
  final-phase signal and the server `ModelBreedDungeon.finished`, so a DeathLink cannot be
  applied around the result screen and the filler/trap boundaries see a finished run.
  Module versions: `bbee_deathlink.js` v2, `bbee_filler.js` v4 (also a stale
  `state.version`), `bbee_traps.js` v2.
- **JS guard suite (#174).** `JsHardeningTests` runs on every `dotnet test`: module id/version
  contracts, the verified game-module list, every C#-parsed field present in its script, a
  closed registry for the dangerous client-copy reads (with their required fallbacks),
  known event types and no embedded override JS. `tools/js-tests` (Node 22, CI step
  `node tools/js-tests/run.js`) loads the real runtime with every game module missing and
  pins the live/restore heat and finished paths. Discovery 42 is the audit.
- **`total_clears` counts the first poll-detected clear (#149 follow-up).** The 1 Hz
  `clear.state` poll tags every resolved final phase `adopted`, including a live finish that
  beats the `Quit` edge, but the ledger treated an adopted clear with no run id as already
  counted. The JS now also publishes `restored` (already resolved at the first observation),
  so a live poll finish counts even for a same-character repeat; a restored replay does not.
  The watcher also dedupes the poll snapshot against the drained JS event on the run id or
  the JS run-object `runSeq` (`js/bbee_clear.js` v4). A pre-3.2.3 ledger whose adopted
  first clear was never counted is repaired once for `total_clears`, so the current seed can
  complete without replaying the run. Discovery 40 records why `dungeon.baseInfo.seed` is
  empty in single-player; a same-character repeat observed only through the poll across a
  game restart remains a known limitation.

## 3.2.2 — 2026-12-02

Ships with AP world **3.2.2**. The world logic is unchanged: `schema_version` stays **3**
and `catalog_version` stays **4**; the bump carries the client-only behaviour.

An **Extreme** boss defeat now advances the matching **Advanced** Mind Crystal unlock task
(#152).

- The 11 pool crystals whose in-game task is the Advanced-mode boss-kill family (`rule_mode
  = Master` in `docs/data/23-mind_crystals.csv`) now accept an Extreme kill of the same
  boss: **Violent Impact**, **Trap Resistance**, **Indestructible**, **Infiltration**,
  **Defensive Combo**, **Emotional Value**, **Respite**, **Discount**, **Take Initiative**,
  **Vengeful Wrath** and **Solo Performance**.
- The credit runs only for an individual **Mind Training session** on Extreme, through the
  native `TaskUtil.CheckTask` path with the Crystal scope, so the player model and
  `DB.Player.ConsciousTask` both update and the crystal screen/RedPoint refresh without a
  relog. Advanced and Normal kills behave exactly as before; a Normal-mode requirement is
  never satisfied by an Extreme kill.
- The crystal stays **locked until purchased**: this only completes the unlock condition.
  The native currency cost, the AP crystal item and the equip gate are unchanged.
- One kill credits at most once. The credit runs on the boss-defeat edge only (never the
  1 Hz poll) and reuses the #146 per-run boss dedupe, so a re-arm, a reload or a replayed
  event cannot over-count.
- `js/bbee_mind.js` v4 resolves the live set from `ConsciousCrystalConf` and F1 `mind=`
  reports `advancedBoss=<live>/<frozen>`, `advancedBossMismatch`, `crossCredits` and
  `lastCrossCredit`; `js/bbee_bosses.js` v4 forwards the Extreme boss defeat.
- No `slot_data`, catalog, item, location or world-logic change.

## 3.2.1 — 2026-12-02

Ships with AP world **3.2.1**. The world logic is unchanged: `schema_version` stays **3**
and `catalog_version` stays **4**; the bump carries the client-only behaviour.

A zone-3 **The Lost Gearhulk** kill credits both zone-3 boss checks (#154).

- The Gearhulk (`BossId` 358101, stage `Stage03B/Boss_drillgiant`) replaces the normal
  zone-3 boss encounter. When its finished boss room is detected in an individual **Mind
  Training session** at zone 3, the mod sends **Defiling Eye** and **Arakune** for the
  current character when they are still missing. If one is already checked, pending or
  claimed, only the other is sent; both collected is a no-op.
- There is no mode or Entropy guard: the boss identity is the trigger, so Normal,
  **Advanced** and **Extreme** all credit the same way. Co-op and Team runs are excluded.
- `bbee_bosses.js` v3 arms the combined boss and keeps the per-run dedupe and monotonic
  sequence. One kill sends at most one set across the edge event, the 1 Hz poll, a re-arm,
  a reconnect and a restored run. A normal zone-3 boss keeps its own check and #146
  behaviour.
- F1 `bosses=` adds the `combined` counter and `lastCombined`; a credited kill logs the
  actor, zone, Gearhulk id and the keys sent. No `slot_data`, catalog, item or location
  change.

## 3.2.0 — 2026-12-01

Ships with AP world **3.2.0**. The world logic is unchanged: `schema_version` stays **3**
and `catalog_version` stays **4**; the bump carries the client-only behaviour.

Repeat Advanced/Extreme boss kills credit the missing sibling zone-boss check (#146).

- When a character kills a zone 1–4 boss whose own check is already collected and the run
  is Advanced or Extreme, the mod sends the **sibling** boss check for that zone when it is
  still missing. Normal mode, first-time kills, an already checked/pending sibling, zone
  5/6 shared bosses and Co-op/Team runs are unchanged.
- `bbee_bosses.js` v2 dedupes per run (the reload-stable run id) and gives each kill a
  monotonic sequence. The C# watcher uses the sequence so the 1 Hz replay of the kill that
  granted the own check can never be mistaken for a repeat.
- F1 `bosses=` adds the module version, `kills`, `siblings` and `lastSibling`; a credited
  sibling logs the actor, zone, source and target. Player-facing names are **Advanced** and
  **Extreme**.
- No `slot_data`, catalog, item or location change.

## 3.1.0 — 2026-12-01

Ships with AP world **3.1.0**. Additive: `schema_version` stays **3**, `catalog_version`
stays **4**, and the default seed behaves exactly as before.

Configurable victory conditions and qualified clears (#149).

- The client validates and exposes the six new `slot_data.options` fields
  (`victory_condition`, `goal_character_count`, `goal_specific_character`,
  `goal_clear_count`, `goal_minimum_difficulty`, `goal_minimum_heat`). When a field is
  missing the historical default applies: three distinct clears, any difficulty, Entropy 0.
- The clear watcher stores the run's difficulty and baked Entropy
  (`dungeon.baseInfo.heat`) with each clear and evaluates the two filters when the seed's
  options are known. A below-filter clear still sends its clear location and rewards; it
  only does not count towards the goal.
- The ledger persists the qualified progress separately from `clearedActors`:
  `qualifiedActors` (distinct characters), `qualifiedClears` (monotonic counter for
  `total_clears`) and `lastGoalRun`, plus a small `pendingGoalClears` queue so a clear
  earned offline is evaluated once the options are known. A restored/adopted run is not
  counted twice; a new run of the same character counts for `total_clears`.
- F2 Shared tab goal row shows the selected condition and its progress, for example
  `Goal: Clear with Mai Natsume (0/1) | minimum Advanced, min Entropy 50`.
- F1 `clear=` reports the goal mode, qualified progress, minimum difficulty/Entropy and
  the last clear's decision.
- `bbee_clear.js` v2 publishes the run's Entropy and a run identity that survives a
  reload; the C# watcher uses them for the filters and the one-run dedupe.
- Ship the apworld and the mod together: a 3.0.0 client warns about the new option keys and
  falls back to the default 3-distinct goal.

## 3.0.0 — 2026-12-01

Ships with AP world **3.0.0**. **Breaking:** `schema_version` is **3** and
`catalog_version` is **4**; 2.x clients are blocked and a 3.0.0 client cannot read a 2.x
seed. Update the apworld and the mod together. This folds in the unreleased 2.3.0 work.

Optional item-gated difficulty modes (#108 mode ladder).

- New `difficulty_unlocks` option (only with `progressive_entropy`). When on, the client
  starts with Extreme and adds Advanced/Normal to the available modes only when the
  `Advanced Mode` / `Normal Mode` items arrive.
- The ledger stores the one-shot `advancedMode` / `normalMode` unlock flags. The
  difficulty plan publishes them to the JS, which rewrites the available mode list.
- The mode unlock handlers accept the first receipt (the apply engine calls the
  handler before the ledger flag is written) and rely on the ledger for one-shot
  semantics; a receipt is never rejected for a still-false flag.
- Player-facing toasts remap the internal mode names: `Master` shows as **Advanced**
  and `Expert` as **Extreme** (the native `ModeLocked_*` text is remapped too).
- F2 Shared tab: shows the received Progressive entropy reduction count with the current
  minimum Entropy, and the currently unlocked difficulties.
- The Entropy preset search now uses the table's silent lookup level, removing the
  `HeatPunishConf ... not found` error flood from `LogOutput.log`.
- `Progressive entropy reduction` is now classified **progression** (owner decision
  2026-12-01) so the fill treats the copies as advancement; no rule gates on it.
- New `starting_minimum_entropy` (0..100, default 100) and
  `progressive_entropy_step` (10 default or 5) options for `progressive_entropy`
  seeds; the world places `ceil(starting/step)` copies and the JS floor is
  `max(0, starting − step × copies)`. A `normal` seed keeps the effective 100/10/10
  shape. The F2 row shows the dynamic copy count and floor.
- Catalog 242 definitions / 356 locations, `catalog_version` **4**, `schema_version` **3**.
  A 2.x client is blocked by the exact schema/catalog check.
- Plugin version **3.0.0**.

## 2.2.0 — 2026-12-01

Ships with AP world **2.2.0**. Adds the 10-copy **Progressive entropy reduction** item.

- The ledger stores the received regulator count (`heatRegulators`, 0..10). The item
  handler validates the count; the difficulty plan publishes it to the JS.
- The shared Advanced and Extreme Entropy floor is `max(0, cap − cap/10·n)`: 100 at 0
  copies, 90/80/…/0 as copies arrive. The preset is recomposed to that floor; a player
  composition above the floor and at/below the 100 cap is preserved. A run keeps its
  baked Entropy; the new floor applies to the next run.
- The item is `useful`: no location or goal depends on it.
- Catalog 240 definitions / 356 locations, `catalog_version` **3**, `schema_version` **2**.
  A 2.1.x client is blocked by the exact catalog check.
- Plugin version **2.2.0**.

## 2.1.0 — 2026-12-01

Ships with AP world **2.1.0**. The new `progressive_entropy` difficulty model applies the
progressive Entropy setup (#108); a `normal` seed keeps the 2.0.0 editable behaviour.

- **Model gate.** The mod reads `slot_data.options.difficulty_model`. Only
  `progressive_entropy` enables the forcing; `normal` seeds are unchanged. The client
  now accepts the new value (an older client blocks it).
- **Login / new save.** The existing 2.0.0 readiness pass still unlocks Normal, Advanced
  and Extreme, every Expert buff and the heat-training level. For a
  `progressive_entropy` seed it then raises each heat selection that is below its preset:
  Advanced and Extreme both use the maximum Entropy composition (all rows at max,
  reduced to the 100 cap; the discovery's 50 Advanced budget and 97/98 sum are
  superseded by the owner correction of 2026-12-01). Extreme becomes the selected mode. The
  DB heat state is rehydrated locally, so no second save request is posted at login.
- **Pedestal.** The native Entropy menu stays editable, so a composition can be
  redistributed or made harder. Saving below the preset, or with a mode that is not
  available, keeps the menu open with a native message; a valid composition closes and
  persists in the viewed mode. The model write is guarded as a backstop.
- **Runs.** A run in progress keeps the Entropy and mode it started with; the preset
  applies to the next run.
- **Reward audit.** The `AddResource` firewall still drops character currency rewards.
  Heat rewards that would grant Item 4001/4091/4092 are dropped at the source and
  counted in F1.
- **Diagnostics.** `difficulty=` reports the model, forced state, preset/selected sums,
  cap, menu/run state and the guard counters. No diagnostics code is added to Release.
- Plugin version **2.1.0**; `schema_version`/`catalog_version` stay **2**.

## 2.0.0 — 2026-12-01

Ships with AP world **2.0.0**. **Breaking:** `schema_version`/`catalog_version` 2; an
older mod/seed pair is refused, so update the mod and the apworld together. The save
ledger still migrates its pre-2.0.0 `zoneAccess` list to the progressive copy count, but
an old seed's `slot_data` is refused by the version gate.

- The five `Zone N Access` items become one **Progressive Zone Access** item with five
  copies. Every copy unlocks the next zone in order (copy 1 → zone 2, … copy 5 → zone 6),
  so the item is a single progressive family instead of five keys that could all arrive
  at once. The zone chain is no longer registered as early items.
- The save ledger stores the copy count (`progressiveZoneAccess`) and derives the
  unlocked zones 2..count+1. A ledger written by an older mod with the per-zone
  `zoneAccess` list migrates to the contiguous copy count on load; a legacy per-zone
  receipt maps onto the same count.
- The zone gate (`js/bbee_zones.js`) receives the derived unlocked-zone set unchanged; a
  zone whose copy has not arrived still ends the run with the hostile quit.
- Catalog: 239 items / 356 locations, `catalog_version` 2. A 1.4.x seed is blocked by the
  exact catalog check, so the item maps never disagree.
- The clear condition now needs **four Progressive Zone Access copies** (#140). The world
  gates every clear location at four copies, and the client waits for the fourth copy
  before sending the goal (a run still ends normally at zone 4 with three). The Giant
  Slayer Mind Crystal additionally needs one copy (#142).
- The F2 progress screen's Shared tab shows a **Zone access** line: copies
  received/maximum and the derived unlocked zones.

## 1.4.0 — 2026-11-30

Ships with AP world **1.4.0**.

- New `potential_handling` option. The default `auto_grant` grants the whole received
  Potential line to the character starting a Mind Training session, and immediately when
  the line arrives during a session; no Potential rooms or offers appear. `add_to_pool`
  follows vanilla progression: a received line can be offered in a potential room, shop
  or other reward screen, and selecting it grants one level inside the line, not the
  whole line.
- The seed's mode is stored in the save ledger so offline play keeps it; a 1.3.x seed
  without the field connects as `add_to_pool`. Unknown `options.*` keys now warn instead
  of blocking, so an older client can still connect to a newer additive world minor.
- The grant covers the whole line (`BaseActorPotentialConf` rows for the order) and its
  hidden Potential combos through the native record path; the order-99 damage line is
  never granted. Co-op/Team keep `add_to_pool` in V1.
- No item, location or catalog change (243 items / 356 locations).

## 1.3.0 — 2026-11-30

Ships with AP world **1.3.0**.

- No client behavior change. Mind-level checks keep their ids, names and count; the world
  now paces them by the six zones instead of opening all 49 after the first run, and the
  mod reads the same `bbee_mind_level_<n>` keys unchanged.
- Player-facing option text and the shipped sample option file were cleaned up in the
  world; see [`worlds/bbee/CHANGELOG.md`](worlds/bbee/CHANGELOG.md).

## 1.2.1 — 2026-11-29

First public V1 release of the BlazBlue Entropy Effect Archipelago mod.

### Gameplay

- Individual Breed runs fully integrated with Archipelago: characters, 171 potential
  lines, 10 Progressive Mind Upgrade copies, 42 Mind crystals, five Zone Access items,
  traps and four filler items.
- Location checks for zones, 136 zone bosses, three shared bosses, run clears, 49 Mind
  levels, 39 Mind crystal unlocks and 10 Tactics thresholds (356 checks at 17
  characters).
- Three distinct character clears complete the goal; the goal is sent once.
- DeathLink send/receive with no echo, including the boss/reward boundary.
- Normal, Advanced and Extreme available from the start; no difficulty items in V1.
- Story-free bootstrap: tutorial skip, fully open lobby and pedestal.
- Existing-save adoption with explicit consent, mismatch blocking and unknown-item
  repair.
- In-game UI: status chip, F1 details, F2 progress screen, F3 event log, F4 chat and
  commands, F9 login.

### Reliability

- Per-seed save isolation under `Ap/<seed>/`; vanilla saves, settings and
  `PlayerData` stay untouched.
- Exactly-once item application through the save-resident ledger and stream prefix
  hash; unknown items are recorded instead of guessed.
- Strict `slot_data`, DLC entitlement and drift validation; a missing DLC pack blocks
  before the AP save is created.
- Version-aware connect policy; a newer server minor warns, a major mismatch blocks.
- Release builds contain no diagnostics probes, cheats or self-tests.

### Packaging

- The release artifact is built by
  [`tools/release/build_mod_release.py`](tools/release/build_mod_release.py) with a
  deterministic zip, a per-file `SHA256SUMS` and a machine-readable
  `release-manifest.json`.
- Player installation and play guides:
  [`docs/guides/installation.md`](docs/guides/installation.md) and
  [`docs/guides/playing.md`](docs/guides/playing.md).
- The V1 acceptance matrix and remaining manual checks are recorded in
  [`docs/reference/91-v1-acceptance.md`](docs/reference/91-v1-acceptance.md).

## 0.1.0 — 2026-11-26

First internal development build. It contained the plugin foundation, the AP client,
the item ledger, the location watchers and the in-game UI. It was never published as a
V1 release; the plugin version now mirrors the world version.
