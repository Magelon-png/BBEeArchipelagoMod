# V1 acceptance, player docs and release packaging (#91)

> Issue: [#91](https://github.com/Magelon-png/BBEeArchipelagoMod/issues/91), the
> close-out issue of epic [#68](https://github.com/Magelon-png/BBEeArchipelagoMod/issues/68).
> This document is the **current** acceptance record. The issue text was written before
> catalog 1.2.0/1.2.1, the release-diagnostics strip, the versioning policy and the
> progress screen; section 2 lists every difference that matters.
>
> Status: **implemented**. The in-game evidence below was recorded in the individual
> issues and in [`STATUS.md`](../../STATUS.md) / [`SESSION LOG.md`](../../SESSION%20LOG.md).
> This pass did not launch the game; it consolidated the evidence, added the missing
> player/release deliverables and marked the remaining owner-run checks explicitly.

## 1. Current contract

| Item | Value |
|---|---|
| Plugin version | **4.0.1** (mirrors the world; the V1 evidence below was recorded at 2.0.0) |
| World version | **4.0.1** (4.0.0 adds ASCII-hyphen names, character selection and the #159/#162/#163/#164 catalog changes; 4.0.1 drops the crystal/Mind zone-entry pacing; catalog 5) |
| `schema_version` | 4 |
| `catalog_version` | 5 |
| Minimum Archipelago | **0.6.8** |
| `Archipelago.MultiClient.Net` | **6.7.1** |
| Universal Tracker pin | `Tracker_v0.3.8` (AP 0.6.9), commit `d923c759…` |
| Item definitions | **244** |
| Locations at N=17 | **356** (`N=15` 326, `N=13` 296); a 4.0.0 subset keeps `15N + 101` |
| Shared locations | **101** (3 bosses + 49 Mind levels + 39 crystals + 10 Tactics) |
| Per-actor locations | **15** (6 zones + 8 zone bosses + 1 clear) |
| Goal | 3 distinct character clears, each clear gated at **4** `Progressive Zone Access` copies |
| Character selection | `all` by default; `random`/`manual` narrow the eligible set, starting character included |
| Default accessibility | `full` |
| Save namespace | `Ap/<server seed>/` |

Family breakdown at N=17:

| Family | Locations |
|---|---:|
| Zones (6 per character) | 102 |
| Zone bosses (8 per character) | 136 |
| Clear (1 per character) | 17 |
| Shared zone-5/6 bosses | 3 |
| Mind levels (2..50) | 49 |
| Mind crystal unlocks | 39 |
| Tactics thresholds | 10 |
| **Total** | **356** |

## 2. What changed since the issue was written

| Issue text (obsolete) | Current | Source |
|---|---|---|
| 360 locations | **356** | #115, #116, #117 |
| 50 Mind levels | **49** (levels 2..50; level 1 is the save start) | #116 |
| 42 crystal locations | **39** (24/33/45 are quest-granted at login) | #115 |
| 42 crystals | 42 **items**, 39 checks | #115; the #173 bootstrap completes quest 10 but `bbee_mind.js` v5 drops its free grant of crystal 23, so it is bought normally and its check fires on that acquisition |
| 241 item definitions | **244**: #80 added the AP and Fragmented Mind fillers, #140 retired the five distinct zone keys, #159 swapped the zone trap for the debuff burst, and #162/#163 added Escape death and Tactic Rarity | #80, #140, #159, #162, #163 |
| Five early `Zone N Access` items | **One `Progressive Zone Access` item, 5 copies**; only the first copy is an early item, the other four are normal fill | #140 |
| Giant Slayer only followed its band | **Giant Slayer (crystal 4) needs 1 progressive copy** on top of the band-1 milestone | #142 |
| A clear needed the zone-4 entry (3 copies) | **Clear condition needs 4 copies**, one above zone 4; the goal follows | #140 |
| Minor release with catalog 1 | **Breaking 2.0.0**: `schema_version`/`catalog_version` 2; a pre-2.0.0 seed is refused (migration note in both CHANGELOGs) | #140 |
| `/Master/` | **Advanced** in player text | `LEXICON.md` |
| `/Expert/` | **Extreme** in player text | `LEXICON.md` |
| Difficulty lock in V1 | V1 only makes all three modes available; the progressive Entropy setup ships in 2.1.0 | #87, #108 |
| `native_heat`/`progressive_entropy` in V1 | V1 `difficulty_model` is `normal`; `native_heat` stays rejected and `progressive_entropy` ships in 2.1.0 | #57, #126 |
| 58 traps / 58 filler at N=17 | **56 / 56** (112 remaining slots) | 356-location budget |
| Any newer minor warns | Only a **newer server minor** warns; older minor/patch connect silently | #128 |
| Diagnostics in Release | **Compiled out**; no probes, cheat keys or `[Diagnostics]` section | #122 |
| No per-character progress view | **F2** character/shared progress screen | #131 |
| Hints/chat/log | F3 log (four tabs), F4 chat/commands, F11 tabs, F2 progress | #101–#103, #131 |
| All 49 Mind levels open at the first-run milestone | Six zone tiers: 2-9 with `Post First Run`, then each `Zone N Access` through 42-50 | #136 |
| Discovery/verification notes in option text | Only player-facing option text; sample YAML shipped in the apworld | #135, #137 |
| Potential lines are only offered | `potential_handling` defaults to `auto_grant`, which grants the whole line in individual, Co-op and online Team runs; `add_to_pool` offers one level at a time in the session's potential rooms | #138 |

## 3. Acceptance matrix

Status legend:

- **PASS** — exercised in a real room/save and recorded in the issue or `STATUS.md`.
- **AUTOMATED** — covered by the unit/world/CI suite; no manual line is required.
- **PARTIAL** — the core path is recorded; the listed sub-lines are policy/harness
  coverage or an owner-deferred check (not a known failure).
- **LIMITATION** — intentional V1 boundary.

### 3.1 Install, login and save

| Acceptance line | Status | Evidence |
|---|---|---|
| Fresh `Ap/<seed>/` save created by the server seed | PASS | #71 (`Ap/test71`, namespace ready, left-known-good); #89 (server seed switch) |
| Tutorial skipped on a fresh save | PASS | #86 (`tutorial=done lobby=open`, no tutorial battle) |
| Every PC guide flag and the safe 35-quest subset completed on a new save (#173) | AUTOMATED | `ApBootstrapPolicy` plan tests (54 guides / 35 of 71 quests / 36 omitted) + the `bootstrap_plan` JS harness (one whole-map post, no `HandIn`, idempotent restart, existing/vanilla save untouched); owner in-game row below |
| Lobby mind-level widget next to Neo | AUTOMATED | `battlelobby.js` gates the Ocmic wake on `Misc.dialogMisc.ocmicWakeDialogId` (= `90200`, asset `LC_NEO_03`); the bootstrap completes it (plus `30000`/`90301`) on a new save and repairs an existing AP save on the next login. Owner visual check pending. |
| Lobby fully open (quests, dialogue, mode select, pedestal) | PASS | #86 (quest 8/2000, dialogue 30000, `lock=[]`, `IModeSelect`) |
| Starting character granted at the login seam | PASS | #75 (fresh slot 2 `grant actor=102901`, `owned=1`; no natural unlock leak) |
| Non-DLC character colours granted on an AP save | PASS (unit/harness) | #176 (synthetic-table filter + idempotent login/ensure; owner colour-menu pass pending) |
| Vanilla save untouched when AP is disabled | PASS | #75 (disable in-process, `armed=False`); #71 |
| `slot_data` accepted, maps complete and reversible | PASS | #73 (happy room 241/360); fixtures 244/356 since catalog 5 (#159/#162/#163) |
| DLC declared but missing blocks before save creation | PASS | #73 (Naoto room blocked with `missing character DLC`, no seed switch) |
| Server restart / same-seed reconnect | PASS | #72, #75 (reconnect without a `Blocked` state) |
| Credential/login screen (server, password, slot) | PASS | #89 tests 1–9 |

### 3.2 Item stream

| Acceptance line | Status | Evidence |
|---|---|---|
| Full replay (`index: 0`) applied exactly once | PASS | #74 (`index=0..2`, `cursor=3`, `replay skipped`) |
| Live tail applied once per item | PASS | #74 (`index=4/5/6`, one `ledger saved` per item) |
| Reconnect/replay is duplicate-free | PASS | #74, #90 (replay skipped at the cursor) |
| Server restart with a shorter stream blocks (`BLOCK_AHEAD`) | PASS | #81 test room (`BLOCK_AHEAD` after `--disable_save`), #74 |
| Changed prefix blocks (`BLOCK_HASH`) | PASS | #90 (stale ledger), #74 pure tests |
| Unknown item id is recorded, not guessed | PASS | #73/#74; #90 synthetic `6200999` repair |
| Crash before/after the save commit | PARTIAL | Ledger commit window is covered by `ApItemApplyEngine` tests; not forced in a real room (very short window) |
| Item families: characters | PASS | #75 (grant, dedupe, DLC refusal, repair) |
| Item families: 171 potential lines | PARTIAL | #76 zero-line and one-line offers recorded; remaining 170 rely on the same catalog/policy tests. `auto_grant` reconciles both Co-op/Team FesActors against their own lines (JS harness); owner Team pass 2026-12-07 (Rachel, actor 100401: all 12 lines granted; partner Noel had no received lines and got nothing) |
| Item families: 10 Mind copies | PASS | #77 (0, 1, 2 copies recorded; 10-copy cap automated) |
| Item families: 42 crystals | PARTIAL | #77 item handler/catalog + #115 quest-granted set; full equip flow listed as remaining |
| Item family: Progressive Zone Access (5 copies) | PASS (unit) | #140 (copy count 0..5, derived zones, idempotent ledger, legacy receipt migration); in-game copy → next-zone transition is the #140 matrix item below |
| Traps (3 tiers) | PASS | #79 (buffer, multiple in one room, duplicate reroll, short/run expiry, reload); #159 replaces zone with the 1–5 debuff burst (policy/JS harness; in-game row below) |
| Fillers (EP, Repair Kit, AP, Fragmented Mind) | AUTOMATED | #80/#165: permanent EP/Repair session grant (ledger counts, stream migration, JS `filler_session` harness), AP/Fragmented Mind lobby buffering unchanged; owner in-game row below |
| Escape death (3 copies, internal `Reborn`) | AUTOMATED | #162 ledger cap/round-trip, `ApRebornLifeItemHandler`, and the JS grant harness (pre/post seam, restored room, set-not-add, Co-op and finished exclusion); owner in-game row below |
| Tactic Rarity (3 copies) | AUTOMATED | #163 ledger cap/round-trip, `ApTacticRarityItemHandler`, and the JS override harness (every selectable card, locks, delta, inert/reroll); owner in-game row below |

### 3.3 Locations

| Acceptance line | Status | Evidence |
|---|---|---|
| Zone checks (6 per character) | PARTIAL | #81 zone 1→2 recorded; zones 3–6 remain the same observer |
| Zone bosses (8 per character) | PARTIAL | #82 Watcher/Sweeper + per-character dedupe + restore recorded; other six bosses share the policy; #146 repeat Advanced/Extreme sibling credit has unit/harness coverage, in-game pending |
| Repeat Advanced/Extreme boss kill credits the missing sibling (#146) | AUTOMATED | Policy matrix (mode/own/sibling/zone/actor/Co-op gates) + JS mock harness; owner in-game pass listed as remaining |
| Shared bosses (Susanoo, Take-Mikazuchi, Izanami) | PARTIAL | #82 catalog/policy/harness; owner deferred the in-game zone-5/6 rooms |
| Clear (1 per character) | PASS | #83 (3 distinct clears, one goal) |
| Mind levels (49) | PASS | #116/#115 (level 1 absent, `2..N` sent once); #77 raw/effective split; #136 world-side six-zone tier pacing (pytest + 100-seed matrix), mod sender unchanged |
| Mind crystals (39) | PARTIAL | #115 (quest-granted skipped), #117 (zone rules), #77 (equip gate), #152 (Extreme → Advanced boss-kill credit); full in-game crystal pass listed as remaining |
| Tactics thresholds (10) | PARTIAL | #84 (15/30/45/60 recorded, reload dedupe); higher thresholds share the same policy |
| Check queued while disconnected is sent on reconnect | PASS | #72 (3 queued checks sent), #83 (disconnected goal test) |
| Pending vs checked distinction | PASS | #131 (progress screen, `IsLocationPending`) |

### 3.4 Runs, difficulty and DeathLink

| Acceptance line | Status | Evidence |
|---|---|---|
| Normal/Advanced/Extreme available from the start | PASS | #87 (`modes=[Normal,Master,Expert]`, DB mirror); follow-up invalidated the Expert-buff/training lock |
| Zone-access forced loss at the transition | PASS | #78 (Zone 2 lock toast, `forced=1`, no zone 2) |
| Restored run in a locked zone ends at stage init | PASS | #78 R2 owner-validated |
| Zone-1 completion adoption on restore | PASS | #78 R1 owner-validated |
| Heat menu remains editable / no V1 lock | PASS | #87 (V1 scope); 2.1.0 #108 |
| DeathLink send on a real death | PASS | #85/#98 (one send per run, own bounce ignored) |
| An AP-granted reborn delays DeathLink like a native one | AUTOMATED | #162 uses the same `ExtraRebornCount` counter the #160 probe proved; a spent AP reborn still sends exactly one final link |
| DeathLink receive in a fight / non-fight | PASS | #85 (`kind='fight'`, `kind='non-fight'`) |
| DeathLink no echo, boss/final-reward boundary, disabled room | PASS | #85/#98 (owner-validated) |
| Co-op/Team excluded | PASS | #16 runtime; #48 remains the V1.1 Team row |

### 3.5 Goal and adoption

| Acceptance line | Status | Evidence |
|---|---|---|
| 3 distinct clears → clear locations then one goal | PASS | #83 (one `sent goal achieved`, `victorySent=True`, no duplicate) |
| Disconnected third clear sends one goal after reconnect | PASS | #83 (room `7635…`) |
| Existing-save adoption with consent | PASS | #90 (43 locations, cursor, one save, second load duplicate-free) |
| Decline adoption applies no AP state | PASS | #90 (decline retest) |
| Seed/team/slot/starting-character mismatch blocks | PASS | #90 (BLOCK_HASH/mismatch dialog) |
| Foreign namespace prompt | PASS | #90 (sidecar provenance) |
| Unknown item repair | PASS | #90 (synthetic `6200999` resolved) |

### 3.6 UI

| Acceptance line | Status | Evidence |
|---|---|---|
| Status chip / F1 details | PASS | #88 (`overlay built`, chip on title/lobby, F1) |
| Native item/location toasts | PASS | #74/#88 (native toast confirmed) |
| F3 log panel (Received/Sent/Server/Hints) | PASS | #101 (all four tabs, uncapped history) |
| F4 chat and commands | PARTIAL | #103 (panel validated; hint/command round trips listed as remaining) |
| F2 progress screen | PASS | #131 (live/cache/pending→checked, modal precedence); Release/glyph checks remain. #177/#178 add the shared three-tab layout (Characters/Shared/Progression; #186 adds a fourth Bosses tab), the effective mind level (`min(raw, 5 × copies, 50)`) and the Progression rows (Zone access, entropy, difficulties, goal, Escape death, Tactic Rarity, filler); F1 `progress= mind=effective/raw copies=n`. Owner F2 pass 2026-12-08: F2 built/opened with no UI errors or missing strings; `mind=10/24 copies=2` matched raw 24 + 2 copies |
| F1 rows for the new families | AUTOMATED | `reborn=` (lives/calls/grants/player) and `tacticRarity=` (floor/offers/raised/skipped); Debug keeps the #160 probe as `rebornProbe=` |
| Login screen | PASS | #89 (tests 1–9) |
| Dialogs do not softlock the game | PASS | #73/#88/#89 (DLC, fatal, login, adoption) |

### 3.7 World, UT and isolation

| Acceptance line | Status | Evidence |
|---|---|---|
| World generation matrix (6 configs × 100 seeds) | AUTOMATED | #55/#65 (610 rows, 0 unreachable under `full`, goal reachable) |
| Universal Tracker YAML-less regeneration | AUTOMATED | #59 (12/12 sphere-pairs, `Tracker_v0.3.8`); not run live with the mod |
| Vanilla `Save/`, `Backup/`, `PlayerData` byte-identical | PASS | #71 (vanilla tree untouched); `Settings/` shared by design |
| No game asset/DLL/JS/game data committed | PASS | CI packaging guards; `dlls/`, `dist/`, `build/` git-ignored |
| Release contains no diagnostics | PASS | #122 (Release DLL has no probe types, no `[Diagnostics]` keys) |

### 3.8 Code quality and catalog naming

| Acceptance line | Status | Evidence |
|---|---|---|
| One shared game-mode identity (#169) | AUTOMATED | `DungeonMode` owns the `EBreedDungeonMode` ids (None 0, Normal 1, Advanced/internal Master 2, Easy 3, Extreme/internal Expert 4); `ApClearPolicy`, `ApBossPolicy` and `ApDeathLinkPolicy` use it. `DungeonModeTests` pins the ids and the separate `ApGoalDifficulty` rank mapping (`None`/`Easy`/unknown → rank 0). No duplicate mode constants remain; 530 mod tests pass Debug/Release |
| AP-authored name style and one rename (#179) | AUTOMATED | `Progressive Entropy Reduction` replaces the sentence-case outlier; ids/keys and every game-provided name are unchanged. `CatalogNameStyleTest` (world, 394 tests OK) classifies the AP-authored set and checks the style; `NameStyleGuardTests` checks the three shipped `slot_data` fixtures; `LEXICON.md` records the approved spellings |
| Follow-up guards | AUTOMATED | `JsParityTests` pins the C#/JS trap constants and the bridge retry; `SlotDataTests` validates against the shared `ApItemKey` constants; `PlayerTextLexiconTests` covers the DeathLink/config/world-README terms; the JS harness now has 109 tests (smoke/arm for every previously untested module plus tactics/clear/deathlink/characters/zones seams); `verify_apworld.py` derives its counts from `worlds.bbee.data` and loads the 4.0.0 apworld |

## 4. Remaining manual checks (not V1 blockers)

These are the only lines not captured in a real room. They are covered by the pure
policy/harness suites or were explicitly deferred by the owner; none blocks the release
artifact.

| Area | Remaining check | Why it is not a blocker |
|---|---|---|
| Zones | Zones 3–6 in-game | Same observer as zones 1–2 (recorded) |
| Zone bosses | The other six zone bosses, shared zone-5/6 bosses, Co-op exclusion | Same catalog/policy; shared rooms need Advanced/Extreme |
| #146 sibling credit | In-game Normal no-op, Advanced/Extreme credit, sibling already checked, disconnected repeat | Policy/harness covered; the rule reuses the #82 live event and claim set |
| #154 Gearhulk credit | In-game high-Entropy Gearhulk kill (both/one/both collected) and Co-op exclusion | Policy/harness covered; the rule reuses the #82 live event and claim set |
| #158 mode persistence | In-game Advanced/Normal + custom composition → quit → relaunch → reconnect; new save still Extreme; locked mode fallback | `ApDifficultyModePolicy` unit-tested and the JS harness covers the apply/one-shot paths; the owner records the real restart pass |
| Crystals | Full unlock→item→equip loop and crystal-zone gates | Handler/catalog/#117 rules tested; #77 listed the loop |
| Tactics | `UpdateBlessRecord`, bulk `UnlockBless`, 150+ | Policy/harness covers them |
| Potentials | The remaining 170 lines / refresh/shop offers | Same catalog/filter; zero and one line recorded. The Co-op/Team both-actor grant was owner-validated 2026-12-07 (Rachel granted, Noel with no lines untouched) |
| #77 | Raw 52/10-copy cap; pool mismatch logs | Pure tests |
| #87 | Post-restart visual verification of Expert buffs/training | Data-level pass recorded (`expert=5/5 heat=10/10`) |
| #101–#103 | Live hint round trip, a second slot chat, command replies | Panel/parser tests recorded; not V1-critical |
| #131 | Release open/close, long offline timestamp, glyph clipping at the owner resolution | Debug pass recorded; cosmetic/Release checks |
| #176 colours | In-game colour menu: every durable non-DLC colour selectable, every DLC colour still locked, no duplicate after a reload | Filter/idempotence covered by the JS harness; the grant uses the same `AddResource` path as #75 |
| #159 burst | In-game room-clear HUD shows 1–5 debuffs from one receipt and they expire together on the fifth later room | The pure policy and JS mirror are covered; the notice and expiry reuse the #79 recorded path |
| #162 reborn | In-game session start shows the extra reborn, it revives once, the next session grants the same count and F1 `reborn=` matches | The postfix `SetExtraRebornCount` is probe-proven; the prefix attr write is the first-frame path |
| #163 rarity | In-game offer before/after one copy and F1 `tacticRarity=` show every selectable card at the floor | Discovery 44's build-seam is code-read; the local authority is the JS server model |
| #165 fillers | In-game: receive several EP/kits, start two sessions (both start with `epCount × 200` and the flask grant), receive one mid-run (applies only on the next session), reload a restored run (no double grant) | Ledger/policy/harness cover the counts, migration, cap, restore and mid-run freeze; the game write uses the recorded `addResource`/`ExtraHealthFlaskCount` seams |
| #173 bootstrap | In-game new save: `guides=54/54 quests=35/71 crystals=0 item4001=0`, no claim prompts, no tutorial battle, restart posts nothing, an existing save is unchanged; the next login grants crystals 24/33/45 (`crystals=3`) but not Domination (23), whose location fires on the real purchase | The plan and write mechanics are unit/harness tested; the owner records the real new-save pass |
| #74 | Crash exactly between mutation and `ManualSave` | Design is atomic per batch; pure tests cover the cursor/hash gate |

Known V1 limitations (intentional, documented in
[`docs/guides/playing.md`](../guides/playing.md#7-known-limitations)):

- individual Breed only for checks and the goal; Co-op/Team runs are not tracked (#48 is V1.1), but their received potential lines are applied;
- no heat-based difficulty lock in V1; the 2.1.0 `progressive_entropy` model adds it
  ([#108](https://github.com/Magelon-png/BBEeArchipelagoMod/issues/108), see
  [`108-progressive-entropy.md`](108-progressive-entropy.md));
- no in-game Universal Tracker;
- English-only mod UI (game-provided names follow the game language);
- PC only;
- no hot reload;
- adoption requires a connected session.

## 5. V1 milestone → issue map

This maps every line of [`docs/V1 milestones.md`](../V1%20milestones.md) to the issue
that implemented it.

| V1 milestone | Issue(s) | State |
|---|---|---|
| Breed individual runs only | #16, #70, #48 (V1.1 Team) | Implemented; Team is V1.1 |
| One starting character per slot via `slot_data` | #51, #75 | Implemented |
| DLC-only characters when the pack is owned; missing packs block | #21, #58, #73 | Implemented |
| Special actors ICEY / The Prisoner | #23, #75 | Implemented |
| Zone access (progressive copies for zones 2–6) and forced loss | #52, #78, #81, #140 | Implemented |
| Potential lines as items | #76 | Implemented |
| Mind levels (2..50) and Progressive Mind Upgrade | #77, #116 | Implemented |
| Mind crystals (42 items / 39 checks) | #77, #115, #117 | Implemented |
| Tactics thresholds (10) | #84 | Implemented |
| Crystal/Mind economy reached in practice | #80 | Implemented (AP/Fragmented Mind fillers) |
| Zone bosses (136) and shared bosses (3) | #82, #146, #154 | Implemented |
| 356 locations / 244 item definitions | #54, #115, #116, #117, #140, #159, #162, #163 | Implemented |
| Region graph and logic | #52, #38, #44 | Implemented |
| Normal/Advanced/Extreme available from the start | #87 (heat lock 2.1.0 #108; saved mode 3.2.3 #158) | Implemented |
| Tactic-type checks | Discovery 24 §17 | Documented, not V1 |
| 3-distinct-clear goal (configurable since 3.1.0, #149) | #83 | Implemented |
| Randomized item pool | #53, #80 | Implemented |
| Stable item ids / location ids | #50, #53, #54 | Implemented |
| DeathLink | #85, #98 | Implemented |
| Traps | #79 | Implemented |
| In-game UI | #88, #89, #101, #102, #103, #131 | Implemented |
| Universal Tracker YAML-less | #37, #59 | Implemented |
| Save isolation, ledger and adoption | #70, #71, #74, #90 | Implemented |
| Versioning policy | #128 | Implemented |
| Release diagnostics strip | #122 | Implemented |
| V1 acceptance, player docs and release packaging | #91 | This change |

## 6. Player documentation checklist

The issue asks for the following topics. All are covered:

| Topic | Where |
|---|---|
| Project overview / quick start | [`README.md`](../../README.md) |
| Install (BepInEx, plugin folder, dependencies, JS files) | [`docs/guides/installation.md`](../guides/installation.md) |
| Archipelago setup (host/port/slot/password/seed, YAML options, world version) | [`docs/guides/playing.md`](../guides/playing.md) §1–2; world page |
| `Ap/<seed>/` save model, backup/restore, local-only data | [`docs/guides/playing.md`](../guides/playing.md) §4; [`reference/71`](71-save-isolation.md) |
| DLC ownership and `dlc_owned` | [`docs/guides/playing.md`](../guides/playing.md) §1, §5; [`reference/58`](58-dlc-entitlement.md) |
| Difficulty model (Normal/Advanced/Extreme; 2.1.0 `progressive_entropy`, 2.2.0 Progressive Entropy Reduction, 3.0.0 optional `difficulty_unlocks` mode ladder and configurable `starting_minimum_entropy`/`progressive_entropy_step`) | [`docs/guides/playing.md`](../guides/playing.md) §5, §7; [`reference/87`](87-difficulty-lock.md), [`reference/108`](108-progressive-entropy.md) |
| Traps, filler, DeathLink | [`docs/guides/playing.md`](../guides/playing.md) §5; `reference/79`, `80`, `85` |
| Universal Tracker pairing / YAML-less | [`docs/guides/playing.md`](../guides/playing.md) §6; [`reference/59`](59-universal-tracker.md) |
| Known limitations | [`docs/guides/playing.md`](../guides/playing.md) §7 |
| Troubleshooting / reporting | [`docs/guides/playing.md`](../guides/playing.md) §8 |
| Architecture (developer) | [`docs/architecture.md`](../architecture.md) |

The world's own player page
([`worlds/bbee/docs/en_BlazBlue Entropy Effect.md`](../../worlds/bbee/docs/en_BlazBlue%20Entropy%20Effect.md))
remains the gameplay/options reference shipped inside `bbee.apworld`.

## 7. Release artifact checklist

| Requirement | Implementation |
|---|---|
| `BbEeArchipelagoMod.dll` | Built by `dotnet build -c Release` |
| `Archipelago.MultiClient.Net.dll` | Package 6.7.1, copied by the build |
| Matching `Newtonsoft.Json.dll` | Bundled by the MultiClient package |
| `js/` | All 18 external scripts, copied by the build |
| Embedded data | `traps.json`, `ui_strings.json`, `dlc.json` inside the DLL |
| Version pins | manifest: plugin/world/schema/catalog/min AP/MultiClient |
| Reproducible build instructions | [`tools/release/README.md`](../../tools/release/README.md) |
| SHA-256 | `SHA256SUMS` (per file and the zip) |
| Changelog | [`CHANGELOG.md`](../../CHANGELOG.md) |
| License and notices | [`LICENSE.md`](../../LICENSE.md) + [`THIRD-PARTY-NOTICES.md`](../../THIRD-PARTY-NOTICES.md) at the artifact root, enforced by `--verify` |
| No game asset/DLL/game data | Packaging guard + `.gitignore` |
| Release has no diagnostics | Packaging scan + `DiagnosticsReleaseGuardTests` |
| CI | `.github/workflows/mod-ci.yml` (contract/JS/release-script gates) and `.github/workflows/mod-release.yml` (tag release) |

Artifact layout (copy the `BbEeArchipelagoMod-<version>/BepInEx` folder over the game root):

```text
BbEeArchipelagoMod-2.0.0/
  BepInEx/plugins/BbEeArchipelagoMod/
    BbEeArchipelagoMod.dll
    Archipelago.MultiClient.Net.dll
    Newtonsoft.Json.dll
    js/*.js
  README.md
  CHANGELOG.md
  LICENSE.md
  THIRD-PARTY-NOTICES.md
  release-manifest.json
  SHA256SUMS
```

The plugin build needs the game's interop assemblies, which are never committed. The
CI packaging job therefore runs on a self-hosted runner with the game installed; the
world/version validation runs on a hosted runner.

## 8. Reproduce the gates

```bash
# version contract (world / generated client / fixtures / CHANGELOG)
python tools/apworld/check_versions.py --check

# C# contract + release guard tests
dotnet test tests/BbEeArchipelagoMod.Tests

# plugin builds
dotnet build -c Debug
dotnet build -c Release

# world tests and generation matrix (inside an AP 0.6.8 checkout)
AP_TEST_WORLDS=bbee python -m pytest worlds/bbee/test -q
python tools/apworld/run_generation_tests.py --ap-path <Archipelago> --seeds 100

# release artifact + verification
python tools/release/build_mod_release.py --output dist
python tools/release/build_mod_release.py --verify dist
```

## 9. Close-out

#91 is done when this document, the player guides and the release artifact are reviewed
and the artifact is published. Epic #68 can then be closed: every V1 milestone maps to
an implemented issue (section 5), every acceptance line is PASS/AUTOMATED or explicitly
listed as a remaining check/limitation (sections 3–4), and the release checklist is
covered (section 7).
