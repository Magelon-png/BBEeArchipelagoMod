# STATUS

_Last updated: 2026-12-15 - **Outdated player docs corrected (uncommitted on `dev`).** The seed steps, installation JS list, world-page difficulty and item-pool statements and the seed-length table now match the 4.0.0 behavior; the 2.2.0/1.3.0 references are gone. **Player docs are player-focused.** The play guide, world page and option docstrings state the visible effect and the limits a player acts on instead of quest ids, flags, branches, formulas or issue numbers; the reference docs keep the mechanism (docs-only, committed as `e845425` and merged to `dev`). **PR #181 audit follow-up: the four owner-decision items are implemented and the last automated gates pass.** A burst now expires as one aggregated notice per expiring tier (C# + `bbee_traps.js` **v4**; a single row keeps the per-debuff notice), a broken `traps.json` is rate-limited instead of spamming the 1 Hz poll, "Minimum Any" never renders (an `any` seed always uses the "Any difficulty" template with the minimum Entropy riding along), and the tactic-rarity floor is single-sourced in `Tactics/ApTacticRarity.cs` with the JS mirror parity-pinned. Mod **563 passed** Debug/Release; JS harness **129 passed**; builds 0 warnings/0 errors; `check_versions.py` clean; **UT regeneration 10/10 PASS** (fresh AP 0.6.8 + Tracker_v0.3.8 under `/tmp/opencode`); the release artifact builds and `--verify` passes on `21d57ba` (a candidate until the in-game matrix). No catalog/`slot_data`/version change — everything folds into the unreleased 4.0.0. The earlier audit hardening (the #186 pin's Co-op/Team gate, the vanilla `mustStageList` pool order, the run-key fossils, the packaging/wiring guards) is committed as `e3612b4`/`21d57ba` and pushed with the refreshed PR #181 description; the follow-up batch (traps expiry aggregation v4, the rate-limited catalog log, the any-difficulty filter, the single-sourced rarity floor) is committed as `3c4f738` after the owner confirmed the exact wording, with the CI flake fixed and every audit test gap closed (the mind JS parity pin, the real `NotifyServerForRestore` filler path, the mid-run reborn re-arm, the fresh-offer tactic reroll, the zone-tier ledger round-trip, the real purchase reason and the colours platform-id rows; **130 passed** on three consecutive harness runs). #186 itself pins the zone 1–4 boss route at session start (see Previously). **#185: the progressive Entropy preset race is fixed.** On an existing `progressive_entropy` save the forced path now waits for the item ledger before it is armed, so the login heat save can no longer replace a valid composition with the 0-regulator preset (visible after an unclean quit). **Intermittent Butterflies re-enabled for the unreleased 4.0.0.** `intermittent_butterflies` (8040) is selectable again, so all 15 individual debuffs are in the random pool. The V1 exclusion blamed its spawned actors, but the room-completion block was a vanilla fast-clear bug that also reproduces under God mode with no trap active. `Data/traps.json` no longer disables it; the `disabled` flag stays in the parser for local overrides and future safety findings. No catalog/`slot_data` change: `WORLD_VERSION`/plugin stay **4.0.0**, `catalog_version` **5**, `schema_version` **4**. The remaining in-game matrix is unchanged and still pending. The **Escape death** terminology rename (#179) and the Susanoo access-rule hardening are committed as `772520c`. The F2 Tactic Rarity row now names the guaranteed badge tier (white/blue/purple/gold), committed as `732bfed`; the UI separator-capitalization pass and its guard are committed together._

## Now — PR #181 audit follow-up (owner-decision items): IMPLEMENTED; committed `3c4f738`, pushed; owner wording confirmed.

- **Traps expiry aggregation:** a burst's rows now expire as **one** notice per expiring tier group naming the trap (`Trap expired: Trap: Debuff Burst - N debuffs`), in both `ApTrapPolicy` and the `js/bbee_traps.js` **v4** mirror (the applied notice was already aggregated; the doc at `79-traps.md` had promised the same for expiry but the text said "per debuff row" and so did the code). A single row keeps the historical per-debuff notice. Tests: the burst expiry asserts one aggregated notice on both sides; a new single-row case pins the old shape.
- **Traps catalog log:** a broken `traps.json` (bad override, version mismatch, no valid entries) no longer spams an un-rated `ApLog.Exception` every 1 Hz poll; the retry is rate-limited to one line per 30 s while `catalogUnavailable`/`LastError` stay live in F1. New `CatalogParseFailsClosedOnBrokenPayloads` covers all five `FormatException` paths of the pure parser.
- **"Minimum Any" never renders:** the F2 goal line keys its filter template on the difficulty (`ApGoalProgress.UsesAnyDifficultyFilter`), not on the accepts-every-clear decision, so `goal_minimum_difficulty: any` with a minimum Entropy renders `Any difficulty, min Entropy 50` through the existing `progress.goal.filter.any` template. The screen branch and a new policy test pin the matrix (any+50, any+0, tiered).
- **Tactic-rarity floor single-sourced:** new pure `Tactics/ApTacticRarity.cs` (`MaxCopies 3`, `MaxFloor 4`, `Floor(copies)`); `ApItemLedger.TacticRarityFloor`/`TacticRarityCap` and `ApTacticRarityProgress.Floor` delegate to it, and a new `JsParityTests` case pins `js/bbee_tactic_rarity.js` (`MAX_FLOOR`, the `Math.min(3, asInt(copies` clamp) to the same constants. No behavior change.
- **Universal Tracker regeneration: PASS.** Fresh AP 0.6.8 + `Tracker_v0.3.8` checkouts under `/tmp/opencode` with throwaway venvs; `run_ut_tests.py` compares **10/10 configs** (N=17/15/13 × full/minimal normal + N=1/3 random subsets) — every regenerated `slot_data` matches the normal generation.
- **Release artifact:** `build_mod_release.py --output dist` + `--verify dist/BbEeArchipelagoMod-4.0.0.zip` PASS on `21d57ba` (sha256 `31f87c0f…`, 26 payload files). A **candidate** — rebuilt after the in-game matrix.
- **Files:** `Traps/ApTrapPolicy.cs`, `Traps/ApTrapCatalogRuntime.cs`, `js/bbee_traps.js` (v4), `UI/ApProgressPolicy.cs`, `UI/ApProgressScreen.cs`, `Items/ApItemLedger.cs`, `Tactics/ApTacticRarity.cs` (new), test csproj, `ApTrapPolicyTests.cs`, `ApProgressPolicyTests.cs`, `JsParityTests.cs`, `traps_burst.test.js`, docs (`79-traps`, `149-victory-conditions`, `163-tactic-rarity`), `js/README.md`, `CHANGELOG.md`.
- **Tests:** mod **563 passed** Debug/Release (the audit's +5, the CI-flake fix and the `MindConstantsMatchTheJavaScriptMirror` parity case; the schema-one round-trip now also carries a pending **zone**-tier trap row — the retired tier's pre-4.0.0 ledger rows must survive the save boundary); JS **130 passed** (the aggregation pinned by two deterministic active-rows cases; the CI flake — count-dependent assertions on the unseeded fallback burst draw in `bbee_traps.js` — fixed by making that test count-agnostic; the audit's three JS test gaps closed: the real `NotifyServerForRestore` reload path, the mid-run reborn re-arm and the fresh-offer tactic reroll; the mind suppression test now uses the game's real purchase reason `ConsciousGetNewCrystal` (pbdef 692) instead of a synthetic one; the colours filter test rejects a durable row carrying any of the `wegame`/`ns`/`tappc` platform ids); `node --check` all; `check_versions.py` clean. No catalog/`slot_data`/version change.
- **Plugin folder (2026-12-13, follow-up copy):** the follow-up Release DLL `sha256 3b9caec7…` and the full `js/` set are copied (`bbee_traps.js` **v4** `sha256 52c2bf2f…`, `bbee_bosses.js` v6 `sha256 42e622f5…`); every copy verified byte-for-byte against the committed sources. Restart the game to load the new DLL/JS. The game was not launched.
- **Git:** the owner-decision batch is committed as `3c4f738`, the CI-flake fix and the test-gap closure are the two commits after it; all pushed, and the PR #181 description carries the 563/129 validation numbers.

## Also (2026-12-15) — zone entry drops the crystal/Mind pacing: IMPLEMENTED; world suite not run here.

- **Rule:** `worlds/bbee/rules.py::zone_entry_rule` now gates zones 2–5 on the `Progressive Zone Access` copies only; zone 6 keeps the Extreme gate. The `crystal_count` and `mind_level_count` helpers are gone. This matches the game's gateway, removes the early progression-item concentration the extra requirements caused, and makes Universal Tracker show zones 2–5 as soon as the copies are received.
- **Classification:** `Progressive Mind Upgrade` and the Mind crystals are now runtime `useful` (their catalog category), not `progression | useful`, so the fill no longer treats them as advancement; this removes the remaining early-placement bias.
- **Unchanged:** crystal bands 2–5 still follow the zone-copy pacing; the 49 Mind-level tiers and crystal locations keep their own rules; the clear still needs four copies; Mind Upgrade copies still cap the in-game effective level.
- **Tests/docs:** `test_rules.py` (zone-chain/five tests), `test_mutations.py` (Mind/crystal removals now logic-neutral, normal-model reachability), reference 51/52/55/56/57/61/64/117, and `worlds/bbee/CHANGELOG.md`.
- **Validation:** mod **563 passed** Debug/Release; `check_versions.py` 4.0.1/schema 4/catalog 5/244/356. The full 100-seed 4.0.1 generation matrix passed (run `49515224319`, **1210 rows**, hard assertions PASS, 0 unreachable under `full`); the 4.0.1 sphere bands are recorded in reference 55 and the world page. The PR synchronize run covers the pytest/UT job.
- **Version:** **4.0.1** patch (`worlds/bbee/version.py`, `archipelago.json`, plugin csproj, generated contract and the three `slot_data` fixtures).
- **Tracking:** [#187](https://github.com/Magelon-png/BBEeArchipelagoMod/issues/187).
- **Git:** uncommitted on `dev`.

## Also (2026-12-15) — outdated player docs corrected: IMPLEMENTED; docs-only; uncommitted on `dev`.

- **Seed steps:** `playing.md` now says install the AP world from the releases, create a YAML with the option creator, then generate and upload it to the Archipelago website; the old fixed `2.2.0` instruction is gone.
- **World page:** "all available from the start in either model" -> "available from the start by default"; "same locations, item pool and reachability" -> the same locations and reachability, with the Progressive Entropy Reduction copies added to the pool; the FAQ no longer says no item unlocks the modes (`difficulty_unlocks` exists). The 1.3.0 seed-length table is replaced with the 4.0.0 measurement, and the retired-simulator note is gone.
- **Installation:** the shipped `js/` tree lists all 18 modules (adds `bbee_reborn.js` and `bbee_tactic_rarity.js`) and the healthy-log example says 18 external scripts.
- **Sample option file:** no longer claims to be the committed template; it says the template lists the same options with default weights.
- **Files:** `docs/guides/playing.md`, `docs/guides/installation.md`, `worlds/bbee/docs/en_BlazBlue Entropy Effect.md`, `worlds/bbee/docs/bbee-sample.yaml`, `STATUS.md`.
- **Validation:** docs-only; no code, catalog, `slot_data` or version change.
- **Git:** uncommitted on `dev`.

## Also (2026-12-14) — player-facing docs simplified: IMPLEMENTED; docs-only; committed as `e845425` and merged to `dev`.

- **Play guide:** `docs/guides/playing.md` now says a new AP save skips the tutorial and makes the basic features available without completing any quest, characters come from items, colours are free only where the game already makes them free, and the applied Mind level and crystal slots are capped by **Progressive Mind Upgrade** copies (five levels per copy, up to 50). The quest ids/branches/flags, `GetFromNpc`, `Item 4001`, `min(...)`/`ceil(...)` formulas and issue numbers are gone.
- **World page and option docstrings:** the options page keeps the option semantics but drops the `ceil(starting/step)` formula, the zone/Mind pacing detail and the seed-measurement detail; "seed data" replaces `slot_data` where the player only needs the concept; the `(#170)` reference is gone.
- **Installation guide:** "seed data" instead of `slot_data`.
- **Rule:** player-facing docs state the visible effect and the limits a player acts on; implementation detail stays in `docs/reference/` and `docs/discovery/`.
- **Validation:** docs and option text only; `options.py` compiles; no code, catalog, `slot_data` or version change. The world suite was not runnable here (no Archipelago checkout/venv under `/tmp/opencode`).
- **Git:** committed as `e845425` and merged to `dev`; the owner's follow-up doc edits are the commits after the merge, and the outdated-doc corrections above are uncommitted on `dev`.

## Previously — PR #181 audit fixes (#186 hardening + wiring/packaging guards): IMPLEMENTED; committed `e3612b4` (behavior) and `21d57ba` (guards); pushed.

- **Co-op/Team pin gate:** `js/bbee_bosses.js` v6 `adoptRoute` refuses any model whose `BreedDungeonConf.tag` is not `single`/`newbie` — the same gate as `onSessionStart`. The Co-op/Team second model inherits the wrapped `randomStageIdx`, so without the gate a stale individual route (in memory or restored from the ledger) could pin a shared-session boss room.
- **Vanilla pool order:** `chooseRouteEntry` mirrors `randomStageIdx`'s boss branch — the first `Boss` room of a phase rolls `mustStageList` (empty → `stageList`); a `FinalBoss` room rolls `stageList` first. The old mirror preferred `stageList`; the harness mocks' `mustStageList: []` had baked the fallback shape into every route test.
- **Fossils of the abandoned run-key design removed:** `ApBossRoutePolicy.IsCurrentRun` (dead in production; its test asserted the "reload-stable" property fc193df disproved), the `ApLedgerBossRoute.RunId` beginTimestamp doc comment and the reference-doc bare-timestamp example. `BossRoutePolicyTests` now pins the real `run-<timestamp>-<actor>-<random>` key shape.
- **Packaging guards:** `build_mod_release.py` `REQUIRED_JS` lists all 18 shipped modules (adds colours/reborn/tactic_rarity); the csproj copy guard adds `bbee_adoption.js`, `bbee_reborn.js` and `bbee_tactic_rarity.js`.
- **Wiring/test gaps closed:** new `DifficultyWiringGuardTests` (both `BuildPlan` branches call `ApDifficultyForcedPolicy.Allow` with `ApItemApplier.LedgerLoaded`; the bridge signature carries `AllowForced`/`HeatRegulators`); `module_arm` covers the `allowForced:false` hold and the release re-arm; `bootstrap_plan` gains the idempotent-restart no-op; `ApProgressPolicyTests` guards `progress.tab.characters`/`progress.tab.shared`; F2 `DisposeUi` clears the Bosses pane and `TabName` maps Bosses correctly.
- **Files:** `js/bbee_bosses.js` (v6), `Bosses/ApBossRoutePolicy.cs`, `Items/ApItemLedger.cs`, `UI/ApProgressScreen.cs`, `BbEeArchipelagoMod.csproj`, `tools/release/build_mod_release.py`, `DifficultyWiringGuardTests.cs` (new), `BossRoutePolicyTests.cs`, `ApProgressPolicyTests.cs`, JS harness (`boss_route`/`module_arm`/`bootstrap_plan`), `docs/reference/186-boss-route.md`, `js/README.md`, `CHANGELOG.md`.
- **Tests:** mod **557 passed** Debug/Release (−1 fossil, +2 wiring guards); JS **124 passed** (new co-op vanilla roll, must-pool order, FinalBoss pool order, bootstrap restart); `node --check` all modules; Release build 0 warnings/0 errors; `check_versions.py` clean; world suite unaffected (no world change).
- **In-game matrix (pending):** the #186 owner pass now also needs a Co-op/Team session staying vanilla alongside the four F2 rows, the pinned first boss room, save/restore, a second session and AP-disarmed. Whether any shipped zone-boss row has a non-empty `mustStageList` is only observable in-game; either answer now matches vanilla.
- **Plugin folder (2026-12-13):** the audit Release DLL `sha256 1b9bc565…` and the full `js/` set (19 files) were copied at `21d57ba`; `bbee_bosses.js` **v6** hashes `42e622f5…` (the `790437c7` prefix first recorded here matched no committed file and was corrected after re-verifying all copies byte-for-byte). Superseded the same day by the follow-up copy below.
- **Git:** committed as `e3612b4` (behavior + cleanup) and `21d57ba` (wiring/test guards) and pushed; the PR #181 description was refreshed (branch state, 557/124 validation, the #186 hardening bullets, the Co-op/Team matrix row).

## Previously — #186 zone 1–4 boss route pin: IMPLEMENTED; automated tests green.

- **Behaviour:** `js/bbee_bosses.js` v5 wraps `ModelBreedDungeon.BreedDungeonEnter` post-call (after `fillPhase`), computes one choice per zone 1–4 `Boss`/`FinalBoss` room with the game's `PseudoRandomGenerator` sequence, and wraps `randomStageIdx` to return the pinned stage key (mobile `_M` included) only for a matching `(phase, stageIndex, roomType, theme)`. All other rooms and a disarmed plan stay vanilla.
- **Theme branch:** the phase-3 player choice is precomputed per theme row; the selected theme uses its own entry. F2 joins distinct zone names.
- **Persistence:** the route is committed synchronously through `ApJsBridgeResult.BossRouteCommit` (with a `BossRoute` event fallback), validated by `ApBossRouteUpdate`, and stored as `bossRoute` in the `bbee_ap` ledger under a mod-owned `run-<timestamp>-<actor>-<random>` key (the game has no stable run id; `baseInfo.beginTimestamp` is rewritten on load/room finish and single-player `baseInfo.seed` is 0 — discovery 40). `bosses.arm` pushes it on restore; a restore adopts the ledger route without matching an unstable game field, a new session replaces it before the first boss room, and the arm scope (`seed|slot|saveGeneration`) clears a stale in-memory route when the save changes. A run that starts before the first arm is remembered and pinned when the arm arrives.
- **Surfaces:** F1 `bosses=` adds `routePatched/source/runId/entries`; F2 gains a **Bosses** tab (`progress.tab.bosses`, v20 strings) with one `Zone N: <boss>` row and a waiting state.
- **Scope:** zones 1–4 only. Susanoo, Take-Mikazuchi and Izanami and the phase 5/6 final rooms are excluded (#182 owns that behavior).
- **Files:** `js/bbee_bosses.js` (v5), `Bosses/ApBossRoutePolicy.cs`, `Bosses/ApBossRouteUpdate.cs`, `Bosses/ApBossesBridge.cs`, `Bosses/ApBossesWatcher.cs`, `Bosses/ApBossPolicy.cs`, `Items/ApItemLedger.cs`, `Items/ApItemApplier.cs`, `Runtime/ApJsBridge.cs`, `Runtime/ApEventBus.cs`, `UI/ApProgressPolicy.cs`, `UI/ApProgressScreen.cs`, `Data/ui_strings.json` (v20), tests + JS harness + docs `reference/186-boss-route.md`.
- **Tests:** mod **556 passed** Debug/Release (route parser/ranges/signature/grouping, ledger round-trip, four-tab order and boss UI strings); JS harness **120 passed** (11 route cases: session start, start-before-arm, pin, disarmed fallback, restore without a new start, full restart from a fresh JS environment, save-switch clearing, new-session replacement, phase 5/6 exclusion, determinism, theme branch); `node --check` all modules; Release build 0 warnings/0 errors.
- **In-game matrix (pending):** Normal/Advanced/Extreme new session shows four F2 rows and F1 `route=…`; the first boss room uses the pinned boss; save/restore keeps the route; a second session replaces it; AP-disarmed and Co-op/Team are vanilla.
- **Plugin folder (2026-12-13):** Release DLL `sha256 997b8c87…1da661` and the full `js/` set copied; `bbee_bosses.js` `sha256 cd8547f6…43006885`. Restart the game to load the new DLL/JS. The game was not launched.
- **Git:** issue [#186](https://github.com/Magelon-png/BBEeArchipelagoMod/issues/186); committed and pushed on `staging/4.0.0`.

## Previously — #185 progressive Entropy ledger race: IMPLEMENTED; automated tests green.

- **Problem:** on an existing `progressive_entropy` save, `ApDifficultyService.BuildPlan()` armed `allowForced` before `ApItemApplier.LedgerLoaded`; `HeatRegulators` was the null-ledger fallback **0**, so the JS record guard used the 0-regulator floor and the native login heat save replaced a valid composition (especially after `Alt+F4`).
- **Fix:** new pure `Difficulty/ApDifficultyForcedPolicy.Allow(safeGate, model, isNewSave, ledgerLoaded)`. A `progressive_entropy` **existing** save is held until the ledger is loaded; a new save keeps the first-run preset; a non-progressive/unknown model keeps the old behaviour. Wired into both the connected and cached `BuildPlan()` branches.
- **Diagnostics:** one rate-limited `[Difficulty] waiting for the item ledger before the progressive Entropy preset` line; F1 shows `allowForced=False regulators=0` during the hold, then re-arms with the real count (the plan signature includes `AllowForced` and `HeatRegulators`).
- **Files:** `Difficulty/ApDifficultyForcedPolicy.cs`, `Difficulty/ApDifficultyService.cs`, `tests/BbEeArchipelagoMod.Tests/ApDifficultyForcedPolicyTests.cs`, `tests/BbEeArchipelagoMod.Tests/BbEeArchipelagoMod.Tests.csproj`, `docs/reference/108-progressive-entropy.md`, `docs/reference/74-item-ledger.md`, `docs/plans/progressive-entropy-ledger-race.md`, `CHANGELOG.md`.
- **Tests:** mod **543 passed** Debug/Release (13 new cases: safe/unsafe, progressive/normal/unknown, new/existing, ledger loaded/not loaded, late install); JS **109 passed**; `check_versions.py` 4.0.0/schema 4/catalog 5/244/356.
- **Owner matrix:** the exact `Alt+F4` report, a normal quit control, a no-completion relaunch, a below-floor composition after the ledger, above-cap, a new save, a `normal` seed and the log audit (no 0-regulator preset write before the ledger read).
- **Git:** implemented on `fix/difficulty-ledger-race` (worktree), from `staging/4.0.0` at `772520c`.

## Also (2026-12-13) — F2 Tactic Rarity and UI separator capitalization (#163 follow-up): IMPLEMENTED; tests green.

- **F2 line:** the row now reads `Tactic Rarity: {copies}/{max} copies - Guaranteed {tier} tactics` instead of `guaranteed floor N`. The tier names the game's card badge colour: quality 1 **white**, 2 **blue**, 3 **purple**, 4 **gold** (0 copies is the inert white baseline).
- **Code:** new pure `ApTacticRarityTier` enum plus `ApTacticRarityProgress.FloorTier`; `ApProgressScreen` maps the tier to the four `progress.rarity.*` UI strings.
- **Separator capitalization:** every UI string now starts a capitalised section after a spaced ` - ` or ` | ` (`Minimum Entropy`, `Zones:`, `Victory`, `Wheel`, `The game keeps running`, `Details`, `Earn more`, `Search below`). The goal filter values (`Any difficulty`, `Minimum <tier>`) start capital because they are substituted after a pipe. The unknown-Potential fallback is now `<actorId> - Potential <orderId>` (ASCII separator, no escaped em dash).
- **Guard:** new `UiStringCapitalizationTests` parses the English table and rejects a lowercase letter directly after ` - ` or ` | `.
- **Files:** `Data/ui_strings.json` (v19 content), `UI/ApProgressPolicy.cs`, `UI/ApProgressScreen.cs`, `tests/BbEeArchipelagoMod.Tests/ApProgressPolicyTests.cs`, `tests/BbEeArchipelagoMod.Tests/UiStringCapitalizationTests.cs`, `docs/reference/163-tactic-rarity.md`, `docs/reference/131-progress-screen.md`, `docs/reference/149-victory-conditions.md`, `docs/reference/102-hints-tab.md`, `docs/reference/78-zone-access-gate.md`, `docs/guides/playing.md`, `CHANGELOG.md`.
- **Validation:** mod **549 passed** Debug/Release (5 tier rows + the separator guard); no catalog/`slot_data`/version change.
- **Git:** tier wording committed as `732bfed`; the separator capitalization and its guard are committed on `staging/4.0.0`.

## Previously — Intermittent Butterflies re-enabled (folded into 4.0.0): IMPLEMENTED; automated tests green.

- **Catalog:** `Data/traps.json` drops `"disabled": true` and `disabledReason` from `intermittent_butterflies` (8040). All 15 pool-1 entries are selectable; `disabled` remains a general safety/local-override mechanism and no shipped entry uses it.
- **Root cause:** the V1 exclusion blamed the butterfly-spawned actors (`AI357201_empty`). The block is a **vanilla bug**: clearing a room very fast can leave the room uncompleted until the player returns to the main menu, and it reproduces under God mode with no trap active. Documented in `docs/reference/79-traps.md`, `docs/reference/god-mode.md` and `docs/discovery/13-traps.md`.
- **Tests:** `ApTrapPolicyTests` asserts that no shipped catalog entry is disabled; the disabled-entry behaviour (never selected, expired from an active save) is still covered through an inline two-entry catalog.
- **Files:** `Data/traps.json`, `Traps/ApTrapCatalog.cs` (doc comment), `tests/BbEeArchipelagoMod.Tests/ApTrapPolicyTests.cs`, `docs/reference/79-traps.md`, `docs/reference/god-mode.md`, `docs/discovery/13-traps.md`, `CHANGELOG.md`, `STATUS.md`.
- **Git:** committed as `772520c` on `staging/4.0.0`.

## Also (2026-12-13) — Escape death terminology and Susanoo rule (#179 scope addendum): IMPLEMENTED; tests green.

- **Lexicon:** the game's English UI name for internal `Reborn` / `RebornMax` / `ExtraRebornMax` / `RebornRemain` is **Escape death** (owner-confirmed 2026-12-13). `LEXICON.md` moves it to the confirmed table and forbids `Reborn` / `Reborn Life` on player-facing surfaces.
- **Item:** `6208001` (`bbee_item_reborn_life`) is renamed from `Reborn Life` to **Escape death**; the key, id, ledger field `rebornLives` and the internal `Reborn/` code are unchanged. The catalog CSV, `worlds/bbee/data.py`, the three fixtures, the F2 string, the player page, `playing.md`, the reference tables and both CHANGELOGs are updated.
- **#179 scope:** the issue now also covers this rename and the Susanoo access-rule hardening (zone 5 needs `can_use_advanced`; zone 6 provides the Extreme-only route).
- **Validation:** world **396 OK**; mod **530 passed** Debug/Release; JS **109 passed**; `check_versions.py` 4.0.0/schema 4/catalog 5/244/356; `generate_world_data.py --check` clean; 100-seed generation matrix PASS (rule change). Committed as `772520c` on `staging/4.0.0`.

## Previously — #169 shared game-mode identity and #179 AP name audit: IMPLEMENTED; automated gates green.

_One shared `DungeonMode` identity replaces the duplicated game-mode constants, and the one AP-authored name outlier is now **Progressive Entropy Reduction** (catalog rename inside the existing catalog 5). The follow-up pass removes the duplicated `slot_data` item keys, pins the C#/JS trap constants, broadens the JS harness, fixes the player-facing terminology and the stale release-tool counts, and drops four dead UI strings. `WORLD_VERSION`/plugin stay **4.0.0**, `catalog_version` **5**, `schema_version` **4**. Mod **530 passed** Debug/Release; world suite **394 OK**; JS harness **109 passed**; `check_versions.py --check` clean; `verify_apworld.py` loads the 4.0.0 artifact. The in-game matrix is still pending._

- **#169 game modes:** new root `DungeonMode` holds the only copy of the game ids (`None` 0, `Normal` 1, `Advanced`/internal Master 2, `Easy` 3, `Extreme`/internal Expert 4) and documents that these are **mode ids**, not `ApGoalDifficulty` ranks (`Any` 0 … `Extreme` 3). `ApClearPolicy`, `ApBossPolicy` and `ApDeathLinkPolicy` use it; the duplicate `NormalMode`/`AdvancedMode`/`ExtremeMode` constants are gone. Pure-policy magic numbers were named: trap seed mix `397`/`31`, short/burst severity cap 3 / zone/run cap 2, catalog severity 1..3, qualified-clear cap 9999 and run-id length 96. The JS trap mirror got `SHORT_BURST_MAX_SEVERITY`, `LONG_LIVED_MAX_SEVERITY` and `TRAP_EFFECT_ROUND` (999). Internal `modeId` parameters became `dungeonMode`; the `modeId` JSON/ledger contract is unchanged.
- **#179 name audit:** the only AP-authored outlier was `Progressive entropy reduction` → **Progressive Entropy Reduction** (`6207001`, key `bbee_item_heat_regulator`). Every game-provided actor/Potential/Mind Crystal/boss name is unchanged (including `Λ-No.11-`, `Fubuki /Sekkajin`, `Zero-gun: Fenrir/Bullet Rain`, `Universal Enhancement Ⅰ`/`Ⅱ`, `Curse to Boon`). The CSVs, `worlds/bbee/data.py`, the three `slot_data` fixtures, the template/sample, the player page, the reference tables, the F2 string and `LEXICON.md` were updated. `CatalogNameStyleTest` classifies the AP-authored set and checks the style; `NameStyleGuardTests` does the same on the shipped fixtures.
- **Files:** `DungeonMode.cs`; `Clear/ApClearPolicy.cs`, `Bosses/ApBossPolicy.cs`, `DeathLink/ApDeathLinkPolicy.cs`, `Traps/ApTrapPolicy.cs`, `ApTrapCatalog.cs`, `Items/ApItemLedger.cs`/`ApItemApplier.cs`; `js/bbee_traps.js`; `docs/data/23-item_catalog.csv`, `worlds/bbee/data.py`, `docs`, `Data/ui_strings.json` v19, `LEXICON.md`, both CHANGELOGs; tests `DungeonModeTests`, `NameStyleGuardTests`, `ApGoalPolicyTests`, `ApDifficultyModePolicyTests`, `ApBossPolicyTests`, `ApDeathLinkPolicyTests`, `worlds/bbee/test/test_catalog.py`.
- **Follow-up guards:** `ApClient/ApSlotData.cs` now validates against the public `ApItemKey` constants instead of its private duplicates (no key value changed); `JsParityTests` pins the C#/JS trap constants (`SHORT_ROOMS`, `BURST_MAX`, both severity caps, `TRAP_EFFECT_ROUND`) and every JS module's bridge retry against `ApJsBridge.FailedEnvRetryMs`; `PlayerTextLexiconTests` covers the DeathLink/config/world-README terminology. The DeathLink cause now says **Mind Training session** (player-facing; the only output-text change) and the world README no longer documents the retired per-zone items.
- **Tooling/docs:** `verify_apworld.py` derives the item/location counts from `worlds.bbee.data` (it failed on the 239 hardcode) and now loads the 4.0.0 artifact; the seed-simulation reference world derives its counts too and fails with a clear "frozen at pre-2.0" message; current-doc counts (239/242/243) were corrected where they were not historical; four unused `ui_strings` keys were removed (v19).
- **JS coverage:** `modules_smoke.test.js` arms/disarms all previously untested modules without game modules; `tactics`, `clear`, `deathlink`, `characters` and `zones` gained seam tests (valid-set/threshold, winning-quit dedupe, send/suppress/receive gate, firewall/grant, finished-phase/locked-transition); `module_arm.test.js` pins the zones/bosses/difficulty arm normalisation. JS harness **109 passed**.
- **Tests/validation:** mod **530 passed** Debug and Release; world **394 OK**; JS **109 passed** and `node --check` OK; `generate_world_data.py --check` OK; `check_versions.py --check` 4.0.0/schema 4/catalog 5/244/356; `validate_progressive_entropy_options.py` **7/7 PASS**; `build_apworld.py` 16 files; `verify_apworld.py` loads 4.0.0. No item/location id, key, logic, option or `slot_data` shape change.
- **Next:** the remaining in-game matrix (below) and the release artifact; no in-game pass is needed for #169/#179 because there is no new runtime behaviour.
- **Git:** uncommitted on `staging/4.0.0` at `4f35f57`; commit/push and the PR #181 update wait for owner approval.

## Previously — #177 effective mind level and #178 Progression tab: IMPLEMENTED; owner F2 pass confirmed.

- **#177 effective mind level:** `ApMindProgress` carries the raw level (`int?`), the Progressive Mind Upgrade copies (0..10), the effective level and the copy-derived cap. `ApProgressPolicy` uses `ApMindPolicy.EffectiveCap` / `ApMindPolicy.EffectiveLevel` (the formula stays in the mind policy); `ApProgressService` fills it from `ApMindWatcher.LastSnapshot?.RawLevel` and `ApItemApplier.MindUpgradeCopies`. No watcher snapshot renders an explicit waiting row, not `0`; a cached model keeps the last value with the existing offline marker. F1 `progress=` adds `mind=effective/raw copies=n` (or `mind=waiting copies=n`).
- **#178 three-tab F2:** `ApProgressTab`/`ApProgressTabs` own the order Characters -> Shared -> Progression, the click/keyboard cycle and the tab string keys. Shared now lists only Mind levels, Mind Crystals, Tactics and shared bosses. The new Progression pane shows the mind line, Zone access, Progressive entropy reduction (still omitted on a `normal` seed, #170), unlocked difficulties, the goal, and the item-upgrade rows (Reborn Life, Tactic Rarity, filler). The pane is full-width, scrollable and renders from the cached model offline.
- **Files:** `Mind/ApMindPolicy.cs`; `UI/ApProgressPolicy.cs` (`ApProgressTab`/`ApProgressTabs`, `ApProgressUiKeys`, `ApMindProgress`), `UI/ApProgressService.cs`, `UI/ApProgressScreen.cs`; `Data/ui_strings.json` v17; `tests/.../ApProgressPolicyTests.cs`, `ApMindPolicyTests.cs`; docs `131-progress-screen`, `77-mind`, `91-v1-acceptance`, `docs/guides/playing.md`, `STATUS.md`, `SESSION LOG.md`.
- **Tests:** mod **500 passed** Debug/Release (mind matrix `(0,0)`, `(3,1)`, `(10,1)`, `(10,2)`, `(50,10)`, `(52,0)`, `(52,10)`, copy cap and unavailable; effective value independent of the checked Mind-level count; tab order/cycle/name; UI-string existence for every Progression row). JS harness **76 passed** (unchanged).
- **Owner F2 pass (2026-12-08):** the new DLL built and opened F2 twice with `progress screen built … tab=Characters`; no `[Error]`, `Exception` or `missing UI string` appeared after the latest startup. The live F1 row is `progress=… mind=10/24 copies=2` and the mind watcher reports `raw=24 copies=2 effective=10`, matching `min(24, 5 × 2, 50) = 10`. The owner confirmed the three-tab layout visually. The remaining in-game matrix (a reconnect cache read, a `normal` seed entropy-line check and a full tab-by-tab pass) stays with the #165/#173 room.
- **Next:** the remaining in-game matrix and the release artifact. The #165/#173 in-game pass below is still pending.

## Now — #165 filler session grant and #173 complete new-save bootstrap: IMPLEMENTED; in-game pass pending.

- **#165 permanent EP/Repair Kit counts:** the ledger adds `fillerReceived { ep, heal }` (+ `fillerReceivedMigrated`) and keeps only AP/Fragmented Mind in `bufferedFillers`. `ApplyDesiredState` increments the permanent count for `ep`/`heal`; a pre-feature ledger migrates its pending EP/Repair balance offline and the applier raises it from the applied stream prefix on the first connected load (`ApFillerPolicy.CountReceivedInPrefix`). Adoption rebuilds the counts from its own prefix; unmapped permanent fillers are desired state, while trap/AP/Frag remain pruned. The session seam is the first `breedSelfPlayerLoad` of a new run (`SetStartData`/`NotifyServerForRestore` identity): EP via `ModelBreedDungeon.addResource(Coin, ep×200)`, Repair Kits via `ExtraHealthFlaskCount` up to `HealthFlaskCountMax`. A restored run is skipped; a mid-session receipt freezes until the next run; nothing is consumed. AP/Frag keep the lobby tick. `ApFillerPolicy` now has `runStart`/`meta`; `js/bbee_filler.js` is v5.
- **#173 complete guide/quest bootstrap:** `ApBootstrapPolicy` owns the authoritative 54-key PC guide plan (Discovery 46 Appendix B), the 35-quest write set (mains 1–12 incl. 61, 1001–1012, 2000–2007, 3100/3101), the 71-quest audit list and the 36 omitted ids. `bootstrap.arm` carries the plan; `js/bbee_bootstrap.js` v2 writes the quests in `MainQuestList` order (create + `Reward` + `needFinishPrompt=false`, never `HandIn`), dialogue 30000, then raises `CurProgs` and posts one whole map with `ForceSendStatus` (plus a guide-change signal). `GetQuests()` + one `ManualSave` follow. F1 adds `guides=done/54`, `quests=reward/71`, `questHist`, `questOmitted=36(ids…)`, `crystals`; item4001 stays 0. Existing/vanilla saves are untouched and a restart posts nothing. **Owner follow-up (2026-12-08):** quests 10 "Power of Mind Crystal", 11 "Abnormal IO" and 12 "Unlimited Potential" are included. Quest 10 remains `Reward`, but `bbee_mind.js` v5 filters the native `GetFromNpc` grant of crystal 23 "Domination" (the `PlayerInitialize` `AddResource` path), so a new save does **not** get Domination for free; the crystal can still be bought, its location fires on that acquisition, and the AP item keeps gating equipping. Crystals 24/33/45 remain the no-location quest grants. Existing AP saves that already received 23 from the earlier build keep it; recreate the AP save to validate the filter.
- **Files:** `Items/ApItemLedger.cs`, `ApItemApplier.cs`, `ApItemKey.cs`, `ApUnmappedRepairPolicy.cs`; `Adoption/ApAdoptionPolicy.cs`; `Fillers/ApFillerPolicy.cs`, `ApFillerBridge.cs`, `ApFillerWatcher.cs`; `Bootstrap/ApBootstrapPolicy.cs`, `ApBootstrapBridge.cs`; `js/bbee_filler.js` (v5), `js/bbee_bootstrap.js` (v2); `Data/ui_strings.json`, `UI/ApUiEvents.cs`; docs `80-buffered-filler`, `74-item-ledger`, `86-bootstrap`, `91-v1-acceptance`, `53-apworld-items`, `js/README.md`, both CHANGELOGs, `STATUS.md`, `SESSION LOG.md`.
- **Tests:** mod **495 passed** Debug and Release (new guide/quest plan/audit cases, permanent-count/offline-migration/stream-scan/filler-policy cases, and the quest-grant suppression set); JS harness **76 passed** (new `filler_session`, `bootstrap_plan` and `mind_quest_grant` suites); `node --check` all modules. The harness runner now awaits async test bodies.
- **Owner decision (2026-12-08):** keep the existing filler weights and amounts (EP 28 / Repair 27 / AP 14 / Frag 14; 200 EP and 1 Repair Kit per copy). The #165 balance question is closed for this release.
- **Test room (2026-12-08):** container `bbee-165-173`, `ws://127.0.0.1:38281`, slot `BBEETest`, room seed `25564682105973630681`, multidata `build/165-173-room/multidata.archipelago` (3-DLC Rachel/Hazama/Bullet, N=16). Pre-sent 5 `Filler: Exchange Points`, 5 `Filler: Repair Kit`, 2 `Filler: AP`, 2 `Filler: Fragmented Mind` (item ids `6205001/6205002/6205003/6205004`; the verifier read 14 items and 0 checks). `--disable_save`: stopping/restarting the container resets the room.
- **Normal save slot 1 check (2026-12-08):** the vanilla `Steam/116012641/Save/1` (`AutoSave`) has completed quests **1–10, 11 (Finished), 61 and 3100**; `1001` is `Unlock`, `3000` and `3101` are `InProgress`. The **"Special Training Method"** objective is among the completed main/branch pair (`61`/`3100`), and both are already in the default 35-quest plan, so it is completed by default too. The plan is a superset of the whole completed set (it includes 1–12, 61, 1001–1012, 2000–2007 and 3100/3101). Quest 3000 (ICEY chain) remains intentionally excluded.
- **Neo mind-level widget (2026-12-08):** the normal save has plot dialogue **90200** (`LC_NEO_03`) finished; the AP save did not. `battlelobby.js` gates the Ocmic wake on `Misc.dialogMisc.ocmicWakeDialogId` (= **90200**): when it is unfinished it plays `BornMachine_NewComing`, which leaves the Ocmic machine (the `capitaldecoration/ocmic` prefab containing `SWConsciousInfo`) in its newborn state, so the lobby mind-level screen next to Neo is missing. The bootstrap now completes **90200**, plus **30000** (plot-fragment switch) and **90301** (`BC_01`), and repairs both lobby dialogues on an existing AP save.
- **Owner in-game pass (pending):** receive several EP/kits and start two sessions (same EP total and flask grant each time), receive one mid-run (applies next session), reload a restored run (no double grant), and open a new AP save (`guides=54/54 quests=35/71 crystals=0 item4001=0`, no claim prompts, no tutorial battle, restart posts nothing; the next login grants crystals 24/33/45, so `crystals=3`, and does not grant Domination).
- **Plugin folder (2026-12-08):** the #177/#178 Release DLL was copied — DLL `sha256 90b8be51…1907`; the 18 `js/` files are the #165/#173 copy unchanged (`bbee_filler.js` `12b94563…f1a0`, v5; `bbee_bootstrap.js` `2a5ddc37…ee5e`, v2; `bbee_mind.js` `bbd9f816…8698`, v5). Restart the game to load the new DLL. The game was not launched.
- **Git:** #165/#173 plus the Neo-screen and Domination follow-ups were committed as `c7200b6`; #177/#178 are committed as `75977b9` and pushed to `staging/4.0.0`. The draft release PR [#181](https://github.com/Magelon-png/BBEeArchipelagoMod/pull/181) is updated. The F2 owner pass is confirmed; the rest of the in-game matrix is still pending.
- **Next:** the in-game pass, then the release artifact; the earlier catalog/release items below are unchanged.

## Previously — 4.0.0 catalog pass (#159/#162/#163/#164): IMPLEMENTED; in-game pass and release artifact pending.

- **#159 debuff burst:** `Trap: Zone Curse` (`6204002`, `bbee_item_trap_zone`) is retired into the append-only retiree lists and replaced by `Trap: Debuff Burst` (`6204004`, `bbee_item_trap_burst`, 20 copies). One receipt applies a uniformly random 1..5 **distinct** pool-1 debuffs at the same room finish, all with `expiresAt = roomCounter + 5`; the aggregated notice reports `count=N`, and F1 adds `lastBurst=`. Severity 1–3 is accepted (including `glass_frame`); fewer-than-N applies the available count and consumes, zero-fresh keeps the receipt queued. The trap split stays 27 short / 20 burst / 14 run. A legacy `zone` row keeps its phase-boundary expiry; the tier stays parseable but is never generated.
- **#162 Reborn Life:** `6208001`, 3 fixed `useful` copies; ledger `rebornLives` (0..3, never consumed). `js/bbee_reborn.js` wraps `BattleBreed.breedSelfPlayerLoad`: prefix writes `EAttrType.ExtraRebornMax` on the run fesActor (first-frame HUD) and the postfix asserts the probe-proven `SetExtraRebornCount` (self-heal). Both set, never add; a new run resets to 0 via the game's own fesActor; a finished or Co-op/Team session is skipped.
- **#163 Tactic Rarity:** `6208002`, 3 fixed `useful` copies; ledger `tacticRarity` (0..3) and derived `floor = min(4, copies + 1)`. `js/bbee_tactic_rarity.js` postfix-wraps `ModelBreedDungeon.BuildDungeonBlessReward` and raises **every selectable card** below the floor (owner decision 2026-12-07), preserving each card's `quality - oldQuality` delta. Locked cards, ids, order, the offer count, `blessSelect` and the Tactics checks are untouched; a re-render is already-at-floor and a reroll is evaluated once.
- **Co-op / online Team potentials (client-only, folded into 4.0.0):** `potential_handling: auto_grant` now reconciles both FesActors (`ModelBreedDungeon` + `ModelSecondBreedDungeon`) against each actor's own received lines. `liveModels()`/`reconcileAll()` drive the arm/poll, the `breedSelfPlayerLoad`-adjacent model hooks and the per-actor trigger build; per-run counters no longer thrash when the actor changes, and the trigger-built set is per `FesActor.uid`. `buildFilteredPool` closes the offer pool for every `auto_grant` Breed context; `add_to_pool` is unchanged. F1 `potential=` adds `actors=`. JS module v4; no world/catalog/`slot_data` change. **Owner pass (2026-12-07):** a Team run with Rachel + Noel granted all 12 Rachel lines, left Noel (no received lines) untouched and completed the session.
- **#164 wording:** `Trap: Short Debuff`, `Trap: Debuff Burst`, `Trap: Run Debuff`; player page and reference text say **debuff**. `Curse to Boon` (Mind Crystal 43) is unchanged. `LEXICON.md` records the `curse` -> **debuff** mapping and the exception; a world test rejects `curse` in active trap names.
- **Budget / contract:** a default normal seed is `T + F = 14N - 132 + E` (106/100/92 at N=17/15/13); the catalog is **244** definitions; the three `slot_data` fixtures, `ApSlotDataContract.ItemCount`, `ItemIdMax` (6208999), the family map and the reference tables are regenerated. No `slot_data` **shape** change; the new ids ride the existing maps.
- **Diagnostics:** F1 `reborn=` and `tacticRarity=` (the Debug #160 probe is now `rebornProbe=`); F2 Shared tab adds the Reborn Life and Tactic rarity rows.
- **Files:** `docs/data/23-item_catalog.csv`; `worlds/bbee/data.py`, `worlds/bbee/items.py`; `tools/seed_simulation/bbee_world/{data,world}.py`; `Items/ApItemKey.cs`, `ApItemLedger.cs`, `ApItemApplier.cs`, `ApRebornLifeItemHandler.cs`, `ApTacticRarityItemHandler.cs`; `Traps/ApTrapCatalog.cs`, `ApTrapPolicy.cs`, `ApTrapItemHandler.cs`, `ApTrapsBridge.cs`; `Reborn/`; `Tactics/ApTacticRarity{Bridge,Watcher}.cs`; `js/bbee_reborn.js`, `js/bbee_tactic_rarity.js`, `js/bbee_traps.js` (v3); `Runtime/ApJsBridge.cs`, `ApRuntimeHost.cs`, `ApDiagnostics.cs`; `UI/ApProgressPolicy.cs`, `ApProgressService.cs`, `ApProgressScreen.cs`, `Data/ui_strings.json`; `ApClient/ApSlotData.cs`; docs `159-debuff-burst`, `162-reborn-life`, `163-tactic-rarity`, `164-debuff-wording`, 53/63/74/79/84/91/versioning/55/50/51/61, `LEXICON.md`, both CHANGELOGs.
- **Tests:** mod **490 passed** in Debug and Release (new trap burst/reborn/rarity/ledger/progress cases); JS harness **58 passed** (new `reborn`, `tactic_rarity`, `traps_burst`, `potential` suites); world **390 OK** via `unittest discover` in the 0.6.8 image (pytest is not installed there); `run_generation_tests.py --seeds 100` **1210 rows, hard assertions PASS**, 0 unreachable under `full`, bands updated in reference/55; `validate_progressive_entropy_options.py` **7/7 PASS** against the rebuilt apworld; `check_versions.py --check` 4.0.0/schema 4/catalog 5/244/356; `generate_world_data.py --check` OK; `build_apworld.py` 16 files; `node --check` all 17 JS modules.
- **Owner pass:** a normal-mode seed (burst applies 1–5 debuffs, all expire together on the fifth later room, F1 `traps=` shows them); a Reborn Life receipt (session start shows the extra reborn, a reload keeps the count, F1 `reborn=`); a Tactic Rarity receipt (offer before/after, F1 `tacticRarity=`); the trap YAML names resolve under **Debuff**; the F2 Shared rows.
- **Installed plugin (2026-12-07):** Release DLL + the full `js/` copied to the game plugin folder — DLL `sha256 56673226…68bf27`; `bbee_potential.js` `910cc055…5e7edb` (v4); `bbee_reborn.js` `a5a1062c…0af3e93ae`; `bbee_tactic_rarity.js` `0dd31fa6…8184fb5`; `bbee_traps.js` `d30fc525…347af0` (v3). The plugin `js/` now has all 18 shipped `.js` files and matches `bin/Release/net6.0/js` byte-for-byte. The game was not launched; restart it to load the new DLL/JS.
- **Next:** Universal Tracker regeneration (needs an AP+UT checkout; not run here), then the release artifact and the PR #181 checklist/budget update. #173 (crystal P1) and #182 remain separate.

## Previously — #176 non-DLC character colours: IMPLEMENTED; owner in-game pass pending.

- **Behaviour:** `js/bbee_colours.js` reads the live `SkinUnlockConf`, keeps the **81 durable** rows (`type 250`/`skinType 1`, no platform DLC id, no `DLC_*` tag, `BASE`/`BASE_NOT_INIT`, including the 16 boss-rush `FightReward` colours) of the actors the save owns, and grants each missing id with `AddResource(Gm, 0, STResource(Skin, id, 1))`.
- **Owner report (2026-12-07):** Jin's "Trial of Glory" (boss-rush colour) was still locked. Discovery 47 had excluded every `PreOrderReward_Console` row, but those 16 rows also carry `BASE_NOT_INIT`, which is an OR-gate that passes on PC; the native login pass keeps them. The filter now grants them and only rejects a console/mobile tag when the row has no passing PC gate. Durable count **65 → 81**; `skippedPlatform` is now just the NS2 gift row (1).
- **Seams:** the `ModelPlayer.Login` postfix runs after the character firewall's postfix, so the login response already carries `skinPack` and `DB.Skin` is correct. `colours.ensure` runs once per save/owned-actor set and applies the change pack (`RC.UpdateChanges`) for a late install or a character acquired mid-session; a second poll in the same scope is `already-done`.
- **Safety:** all five platform DLC ids are checked (never `steamDlcId` alone); DLC/collaboration, `*_Console`, `PreOrderReward_Console`, `NS2Edition_Gift`, `QUEST_*` and `BASEACTORUNLOCK_*` rows are never granted; unowned actors are skipped; `GetSkinCount` prevents a duplicate. Colours fire no task/quest/achievement/`4001` (Discovery 47 §5), so the only mutation is `skinPack.skins`.
- **Scope:** every AP login, new and existing, offline included; a vanilla save is untouched. Cosmetic only — no world, catalog, `slot_data`, save-schema or wire change.
- **Files:** `js/bbee_colours.js`; `Colours/ApColoursBridge.cs`; `Colours/ApColoursWatcher.cs`; `Runtime/ApJsBridge.cs` (install after characters); `Runtime/ApRuntimeHost.cs` (watcher); `Runtime/ApDiagnostics.cs` (`colours=…`); `docs/reference/176-non-dlc-colours.md`; `js/README.md`, `docs/js-bridge.md`, `docs/architecture.md`, `docs/guides/playing.md`, `docs/reference/91-v1-acceptance.md`, `CHANGELOG.md`.
- **Tests:** new `tools/js-tests/tests/colours.test.js` (synthetic table: DLC-id, DLC-tag, console, pre-order, quest, unowned actor and valid rows; skip counts; login; already owned; double ensure; later character; disarmed; missing table) — `node tools/js-tests/run.js` **24 passed**. `JsHardeningTests` updated for the 14th module and the `ApColoursBridge` field contract; new `ApColoursJsContractTests` pins the five DLC ids, the DLC/console tags, the `BASE`/`BASE_NOT_INIT` filter and the owned/idempotent guards. `dotnet build` Debug/Release 0 warnings/0 errors; `dotnet test` **473 passed** Debug/Release.
- **Owner pass:** open the colour menu for several owned characters (all durable non-DLC colours selectable, DLC/collab still locked), reload the save and confirm no duplicate. The English UI label for the picker is still unverified, so `LEXICON.md` is unchanged.
- **Next:** the #176 owner pass (colour menu and reload), then #173 (crystal P1 pending), then #162/#163 after P1/#161, then the remaining 4.0.0 pass (budget, `catalog_version`, fixtures, release artifact). #182 is on hold.

## Previously — 4.0.0 discovery documentation (#160, #161, #166, #172, #175, #182) and #182 POC: DOCS COMPLETE; POC ON A SEPARATE BRANCH; ISSUE ON HOLD.

- **Docs:** `docs/discovery/43-reborn-life.md`, `44-tactic-rarity.md`, `45-tactic-limit.md`, `46-complete-tutorial-quests.md`, `47-non-dlc-colours.md`, `48-extreme-final-boss-route.md`. The issues asked for 40–44, but 40–42 were already assigned, so the canonical numbers are 43–47 (each document states the remap). Cross-links were added to 12, 20, 21, 24, 24a, 77, 84, 86, 117, `god-mode`, `80-buffered-filler`, `74-item-ledger`, `04-tutorial-skip`, `11-potential-selection`, `19-unlock-game-features`; the stale “Discovery 44” reference in 52 now points at Discovery 38.
- **#160 → 43:** seam is the prefixed `BattleBreed.breedSelfPlayerLoad` (write `EAttrType.ExtraRebornMax` on the run fesActor) plus the probe-proven `SetExtraRebornCount` postfix; resets per run, survives rooms/save/reload, game clamp 999. Ledger `rebornLives` (0..3, never consumed), **3 fixed `useful` copies**. P1 (attr 121 → native field) gates #162; the postfix is the fallback.
- **#161 → 44:** the offer is built by the local JS server model; wrap `ModelBreedDungeon.BuildDungeonBlessReward` and raise the best **selectable** card, preserving the `quality - oldQuality` delta. Recommended semantics: **at least one** card at the floor, not every card; `floor = min(4, copies + 1)` → **3 copies**. Live weights `{1:6500,2:3000,3:400,4:100}`; heat shifts them; `BlessSelectLimit` locks cards (see #166).
- **#166 → 45:** **no-go** for a *limit* item. There is no native owned/equipped tactic cap (`AddBless` unconditional, no length check anywhere, `BreedDungeonConf.blessLimit` only quality/gradation). `BlessSelectLimit` is enum **12** (4 rows, effects 4401/4402, locks 1/2 cards), not an owned cap. A native **Tactic Ascension** alternative (`BlessQualityUp` room reward / `BlessUpgrade` device) is feasible and documented in §14; it is a different feature and needs its own issue if wanted. **#166 and #167 are closed as not planned (2026-12-07).**
- **#172 → 46:** guides **GO** (54 PC keys, one `ForceSendStatus`, no rewards; the intro dialogue `10000` is lost). Quests **partial GO, 32/71** (mains through 9 + the 22 branch quests); **full 71 is NO-GO** because `CheckCrystalStatus` would add four located crystals (15/23/34/43, breaching #115) and quest 32 re-locks plot fragments. The partial set is conditional on probe P1 (crystal `params[0]` vs `QuestConf` rewards).
- **#175 → 47:** a colour is `SkinUnlockConf` `type 250`/`skinType 1` (140 rows; not avatars or content tags). 83 non-DLC; the implemented grant set is **81 durable** (`BASE`/`BASE_NOT_INIT`, including the 16 boss-rush `FightReward` rows) through `AddResource(Skin)` at login; `CheckAvatarSkinRecord` revokes DLC/gated rows every login, so only the durable set is safe.
- **#182 → 48:** the Extreme phase-6 layout is static (`BreedDungeonConf` `1003`, theme `266`, `GenExpertPhase` `6602` = SuperElite x3/SpShop/Boss/FinalBoss). The SpShop `finalBossSwitch` replaces the stage-5 `Boss` room (`boss_ta`, Take-Mikazuchi) with a `FinalBoss` room (`boss_suea_s`, Susanoo); the phase ends there, so the stage-6 `FinalBoss` room (`boss_mi`, Izanami) is skipped. Fix: clear the flag on the runtime room for single-player Extreme, phase 6, baked Entropy `>= 51`; no table/catalog/`slot_data` change, fresh runs only. Issue [#182](https://github.com/Magelon-png/BBEeArchipelagoMod/issues/182).
- **#182 POC:** the JS-only `bbee_bosses.js` `4-poc` override was tested once and is now preserved on the local branch `poc/182-extreme-boss-route` (`5400bc4`, not pushed), with the Node harness and test notes under `poc/182-extreme-boss-route/`. The plugin folder was restored to the v4 module. The wrapper clears the phase-6 SpShop `finalBossSwitch` at single Extreme/51+ and is inert until `bosses.arm`. The 2026-12-07 pass at heat 54 reached phase 6 and produced `Stage06/boss_ta` (Take-Mikazuchi) and `Stage06/boss_mi` (Izanami); both shared checks were accepted and the Es clear was recorded. The expected route log line was not captured, so the run may have taken the unflagged SpShop (vanilla two-boss path); the forced branch still needs a control run with the default/first SpShop. 50-Entropy and Advanced controls are pending. **#182 is on hold.**
- **Data:** tables decoded with the game's own `gen/pbdef.js` (`BlessConf` 336/297 valid, `QuestConf` 175 → 71 PC, `SkinUnlockConf` 567 → 140 colours, plus `BlessQualityConf`, `HeatPunishConf`, `BreedDungeonFunctionConf`, `Misc`). Nothing outside `/tmp` was written from the game.
- **Owner decisions (2026-12-07):** #172 **accepted** — #173 implements the **32/71 partial GO** (54 guide keys + 32 quests); **#166/#167 closed as not planned** (no native tactic cap; Discovery 45); #161 still open (at least one card vs every card); #182 **accepted** — unconditional at Extreme `>= 51`, fixed threshold, fresh runs only, issue [#182](https://github.com/Magelon-png/BBEeArchipelagoMod/issues/182) created; English UI labels for Reborn Life / colours must be checked before `LEXICON.md`. No push; the POC branch is local.
- **Next (#182):** on hold. Resume only if the owner restarts the POC: run the default/first SpShop control (the route log line), the 50-Entropy and Advanced controls, then implement the `bbee_bosses.js` v5 wrapper and the pure `ApBossRoutePolicy` helper.

## Previously — Phase 1 (#170, #171) - normal-mode regulators and F2 included actors: IMPLEMENTED; in-game pass pending.

- **#170 normal seeds place no regulators:** `items.heat_regulator_settings()` returns `(100, 10, 0)` for `difficulty_model: normal`; the effective 100/10 values stay published for diagnostics. The ten freed slots become traps/filler, so a default normal pool is now 112 traps+filler at N=17 (was 102) and the budget is `T + F = 14N - 126 + E`. The item definition/id/key are unchanged. The world validator and `ApSlotData.ValidateOptions` are model-aware: a normal seed requires 0 and accepts the legacy 10; `ApSlotOptions` normalizes a normal payload to `ProgressiveEntropyItems = 0`; a progressive seed keeps the derived count. F2 omits the Progressive entropy reduction line for a normal seed (`ApHeatRegulatorProgress.Applies` is false), so it can no longer claim "0/0 copies - minimum Entropy 100" (in-game defect found in the Phase 1 pass).
- **#171 F2 included set:** `ApProgressPolicy.Build` filters `KnownActors` to `IncludedCharacters` (from `starting_character + characters`) before building rows; a received Potential line for an excluded actor no longer creates a row. `InSeed` is `included.Contains(actor)` when the included set is known, with the zone-location fallback only when there is no `slot_data`. `ApProgressScreen` no longer skips/dims non-seed actors; the `progress.char.row.absent` string is removed. The no-slot-data local-ledger fallback is unchanged.
- **Fixtures/tests:** the three `slot_data*.json` normal fixtures now publish `progressive_entropy_items: 0`; the C# tests cover 0/missing/legacy-10 for normal and 4→reject; the world tests cover the normal pool and the n13 subset F2 list. The `validate_progressive_entropy_options.py` normal case expects 0 copies.
- **Validation:** Debug/Release `dotnet test` **469 passed**; world unittest **381 OK**; JS harness **17 passed**; `check_versions.py --check` 4.0.0/schema 4/catalog 5/242/356; `generate_world_data.py --check` OK; `run_generation_tests.py --seeds 100` **1210 rows, hard assertions PASS**, 0 unreachable under `full`, bands in `docs/reference/55-generation-tests.md`; `validate_progressive_entropy_options.py` **7/7 PASS** (normal-50-5 = 0 copies); `build_apworld.py` 16 files.
- **Remaining:** owner re-check that a normal seed's Shared tab omits the entropy line (the excluded-row removal and the no-regulator-item checks already passed), then start the next 4.0.0 phase; release artifact pending.

## Previously — issues [#155](https://github.com/Magelon-png/BBEeArchipelagoMod/issues/155)/[#153](https://github.com/Magelon-png/BBEeArchipelagoMod/issues/153) 4.0.0 - ASCII names and character selection: IMPLEMENTED; in-game pass pending.

- **Breaking major:** every item/location display name uses the spaced ASCII hyphen (`Name - Suffix`) instead of U+2014. `WORLD_VERSION` **4.0.0**, `SCHEMA_VERSION` **4**, `CATALOG_VERSION` **5**; plugin **4.0.0**. Item/location ids, keys, counts (**242**/**356**), logic and placement are unchanged.
- **Catalog data:** the three committed CSVs (`23-item_catalog.csv` 171 item names, `23-potential_items.csv` 171 Potential-line names, `24-location_catalog.csv` 353 location names) now use `-`; `worlds/bbee/data.py` is regenerated and `generate_world_data.py --check` is clean. Real-name hyphens (`Zero-gun`, `Λ-No.11-`) are untouched; the separator is always `" - "`.
- **World guard:** `data.validate_catalog()` rejects U+2014 in any `ITEM_DEFS`/`LOCATION_DEFS` name at import. New `CatalogNamePunctuationTest` checks the in-memory names and the CSV `itemName`/`locationName` columns; `test_options._mentions_actor` now matches `"<Actor> -"`.
- **Mod guard:** `UI/ApProgressPolicy` derives the fallback actor name by splitting on the spaced ASCII `" - "`. New `NamePunctuationGuardTests` rejects U+2014 in every `slot_data*.json` `item_keys`/`location_keys` entry and in `Data/ui_strings.json`; `ApProgressPolicyTests` names and the new fallback case use the ASCII separator.
- **Fixtures:** all three `slot_data*.json` regenerated with the real 0.6.8 world; a diff against the container output is byte-identical. `check_versions.py --write/--check` is 4.0.0/schema 4/catalog 5/242/356.
- **Docs:** `AGENTS.md` briefly gained the permanent no-U+2014 directive, which was later retired in the 4.0.0 staging cleanup (`2b2f815`); the catalog/mod name guards remain. Both CHANGELOGs carry the migration note (rewrite old em-dash names in YAML/commands; ids and keys still map; ship the apworld and mod together); the player page, template/sample `requires.game`, 58, 61, 63, 65, 77, 84, 91, 131 and the version tables are updated.
- **Character selection (#153):** new `character_selection` (`all`/`random`/`manual`), `character_count` (1..17, default 17) and `character_list` (lowercase keys shared with `starting_character`). `all` is the default and reproduces the previous seed. `random` uses `world.random.sample`; `manual` is authoritative; an unowned DLC or disabled collab actor is never eligible. `BbEeWorld.eligible_actors` is the DLC/collab pool; `included_actors` is the resolved subset driving regions, locations, items, rules and `slot_data`; `placed_characters = included - starting`.
- **#153 rules:** starting and goal characters resolve from the included set (named actors must be included, without substitution); `goal_character_count` is bounded by N; `goal_specific_character: random` draws from the included set. Over-large counts, empty/duplicate/unknown/ineligible lists and out-of-set named actors raise `OptionError`. Subset counts keep `15N + 101` locations, `N-1` character items and only included Potential lines; N=1/3/5/13/17 are tested.
- **#153 contract:** `slot_data.characters` is now the included subset minus the starting character; `dlc_characters` is the DLC subset; the three selection options are published so the spoiler is auditable and UT restores them without re-drawing. `item_ids`/`location_ids` stay the full 242/356 maps. The mod parses the subset, validates the selection semantics and goal bounds against it, and reports `selection=... eligible=... included=... excluded=...`; [#171](https://github.com/Magelon-png/BBEeArchipelagoMod/issues/171) now removes excluded actors from F2 entirely (see "Now").
- **Validation:** Debug/Release builds 0 warnings / 0 errors; `dotnet test` **465 passed** in Debug and Release; world unittest **374 OK**; JS harness **17 passed**; `generate_world_data.py --check` and `check_versions.py --check` OK. The 3.2.3 merge adds the saved-mode/poll-clear/live-run/JS-guard tests to the branch; the character-selection generation matrix includes N=1/3/5 random configs.
- **Remaining:** owner in-game check of F2 names, hints and a subset seed, commit/PR on request, then the release artifact and an optional plugin-folder copy from the clean commit.

## Previously — 3.2.3 patch (2026-12-07) - saved mode, poll clear, live-run heat and option groups: MERGED INTO 4.0.0.

- **Option creator groups + dependency notes (2026-12-07, same 3.2.3 fold, [#168](https://github.com/Magelon-png/BBEeArchipelagoMod/issues/168)):** `BbEeWebWorld.option_groups` now lists **Characters**, **Victory Goal**, **Difficulty and Entropy** and **Items and Traps**; standard AP options stay in AP's common sections. Every dependent option docstring now names its controller and the value: the progressive Entropy options are ignored under `difficulty_model: normal`, `difficulty_unlocks` with `normal` stops generation with an `OptionError`, and `goal_character_count`/`goal_specific_character`/`goal_clear_count` name their `victory_condition`. The template and sample comments carry the same notes, and `docs/reference/51-apworld-options.md` has the group table plus the dependency matrix. New `test_option_groups.py` (7 cases) guards group coverage, uniqueness and docstring/dependency drift; the AP 0.6.8 container runs the full world unittest suite **340 passed**. No `WORLD_VERSION`, `schema_version`, `catalog_version`, `slot_data`, generation or logic change.

- **JS hardening (2026-12-07, same 3.2.3 fold, [#174](https://github.com/Magelon-png/BBEeArchipelagoMod/issues/174)):** a code-read audit of every `dungeon`/`baseInfo`/phase read against the game dump found the same client-copy problem in three more places. `deathlink`'s incoming-link gate (`dungeon.finished` is never set on a live client copy), `filler.runFinished` (`dungeon.finished` + a nonexistent `run.phaseFinished`) and `traps`'s `phaseFinished` (nonexistent `run.phaseFinished`) now use the final-phase signal and the server `ModelBreedDungeon.finished`; module versions move to deathlink v2, filler v4 (also a stale `state.version`), traps v2. New guards: `JsHardeningTests` (static: module ids, version headers, installed files, verified `tryRequire` targets, C#-parsed fields present in the JS, a closed data-source registry with required fallbacks, known event types, no embedded JS) and `tools/js-tests` (Node 22 sandbox with no game modules + live/restore regressions), wired into `mod-ci.yml`. Discovery 42.
- **#149 in-game pass (2026-12-07, seed `68227753734093952680`, `total_clears` 2 / min Advanced / minHeat 10, [#174](https://github.com/Magelon-png/BBEeArchipelagoMod/issues/174)):** an Es (`103401`) Advanced + 11-Entropy clear was recorded but did not qualify (`heat=0`, F2 `0/2`). Cause: `js/bbee_clear.js` read `BattleBreedRun.dungeon.baseInfo.heat`, but the client dungeon is a fresh `STBreedDungeon` and `SetStartData` never copies `heat`; only a restored run assigns the loaded object (the earlier `heat=61` clear was restored across a restart). `heatOf` now reads the server `ModelBreedDungeon.Instance.baseInfo.heat` guarded by dungeon id/mode, caches the first successful read on the run object (the 1 Hz poll can beat the result-screen quit after the model is cleared), keeps the run copy as the restore fallback, and publishes `heatSource=model|run` (JS v4). The missed clear cannot be repaired (no per-clear heat is stored) and must be replayed. Discovery 41.
- **#149 follow-up (same 3.2.3 fold):** `adopted` on a clear completion means "detected by the 1 Hz poll", and the new `restored` flag means "already resolved at the first observation this session". The poll normally wins the race against `BattleBreedRun.Quit`, so a live poll finish now counts for `total_clears` even for a same-character repeat; a restored replay of an already-recorded actor does not. The watcher passes `restored && actorWasAlreadyRecorded` to the ledger and dedupes the poll snapshot vs the drained JS event on `runId`, else the JS run-object `runSeq`. New pure helpers `ApClearPolicy.GoalClearIsReplay`/`CompletionKey`/`RepairedQualifiedClears`; `js/bbee_clear.js` v4 publishes `runSeq`/`restored`. A pre-3.2.3 ledger whose adopted first clear was never counted is repaired once (`qualifiedClears` raised to the declared distinct qualified-actor count), so the current seed can complete on the next login. **442 passed** Debug/Release (+10). Discovery 40 documents why `dungeon.baseInfo.seed` is never populated in single-player and the remaining cross-restart same-character repeat limitation (a mod-owned `openRunKey` is the proposed follow-up).

- **Client-only:** no `slot_data`, catalog, item, location or world-logic change. `schema_version` **3** and `catalog_version` **4** stay; owner chose **patch 3.2.3** (bug fix, no contract change) and the world moves so the plugin/world mirror and the Universal Tracker checksum stay paired.
- **Decision:** new pure `Difficulty/ApDifficultyModePolicy.cs` owns the table: a new save seeds Extreme; an existing save keeps `GetDungeonMode()` (or the `DB.Heat.CurBattleMode` mirror when the player model is unreadable) when it is in the live unlocked set; an invalid/Easy/None value or a ladder-locked mode falls back to Extreme; an unknown load state (late install) keeps a valid mode instead of guessing "new".
- **Service:** `ApDifficultyService.DecideMode` only runs for `progressive_entropy` with `allowForced`; on a `difficulty_unlocks` existing save it waits for the persisted ledger (`ApItemApplier.LedgerLoaded`) so a received Normal/Advanced Mode item is not mistaken for a locked mode and downgraded. The decision is passed with `difficulty.ensure`.
- **JS v5:** the unconditional `seedDefaultMode` is gone. `applyModeDecision` validates the choice against the live `unlockedModes()` and writes `SetDungeonMode` + `DB.Heat.CurBattleMode` once per `sessionKey|model`, only when they differ; the saved per-mode composition is untouched. A live run/open menu defers and retries; a `normal` seed still writes no mode.
- **Diagnostics:** F1 `difficulty=` keeps `modeSeeded` and adds `savedMode`, `dbMode`, `unlocked`, `extreme`, `modeChoice`, `modeSource=saved|new-save|fallback|none`, plus the JS `modeWrites` counter.
- **Tests:** `ApDifficultyModePolicyTests` (12) covers new/existing, player vs DB mirror, unreadable mirrors, invalid/locked ladder, late install and missing tables. A throwaway Node 22 harness (9 scenarios / 40 assertions) covers restore without a write, new-save seed + model/DB write, locked fallback, no-decision no-op, run/menu deferral, one-shot per session, re-apply on a new load and the `normal` no-op.
- **Validation (this pass):** Debug/Release rebuilds 0 warnings / 0 errors; Debug/Release `dotnet test` **452 passed** (+20: 9 #149 follow-up, the `heatSource` contract test, and 10 `JsHardeningTests`); the Node 22 harness **17 passed** (`node tools/js-tests/run.js`); `node --check` all 15 JS modules PASS via the `node:22` Docker image; a throwaway Node 22 harness (8 scenarios) covers live (model 11), restored (run 61), stale-model dungeon/mode mismatch, empty model, missing module, a legitimately zero Heat and a cached read after the model is cleared. The static suite was mutation-checked (forbidden `run.phaseFinished`, renamed field, version drift, lost fallback, unknown module each fail). No `slot_data`/catalog/world change, so `check_versions.py --check`, `generate_world_data.py --check`, the world pytest/UT matrix and the generation matrix were not re-run.
- **Installed plugin:** rebuilt 3.2.3 copied to the game plugin folder — DLL `sha256 c84fc062…`, `js/bbee_clear.js` v4 `sha256 984f4118…`, `js/bbee_deathlink.js` v2 `sha256 f5069664…`, `js/bbee_filler.js` v4 `sha256 19c3c0bd…`, `js/bbee_traps.js` v2 `sha256 a27f07fe…`. Restart the game to load them. No release artifact was built.
- **Owner matrix:** Advanced + custom composition → quit → relaunch → reconnect (expect Advanced + the same composition, `modeSource=saved`); the Extreme and Normal variants; new save still Extreme (`new-save`); below-floor/above-cap still replaced/refused; ladder-locked mode → `fallback`; `normal` no-op.
- **Owner matrix (#149 follow-up):** a fresh `total_clears` seed (`goal_clear_count: 1`) with 4/4 zone copies → finish a run → the first clear must send the goal once (`victory=sent`, `qualifiedClears=1`); a re-arm/reload must not double-count; a live `Quit` repeat of the same actor still counts; a below-filter clear sends its location but not the count; the default `distinct_characters` seed still works. A pre-fix ledger (`qualifiedActors=1`, `qualifiedClears=0`, 4/4 copies) must log `goal repaired qualifiedClears 0->1` and send the goal on the next login without replaying the run. F1 `clear=` now shows `runId`/`runSeq`, and the clear/goal log lines show `replay=`.
- **Owner matrix (#149 heat defect):** on the current `minHeat: 10` seed, a live Advanced run at 11+ Entropy must log `heat=11 heatSrc=model` and `qualified=True` (the Es clear already recorded has to be replayed — the ledger stores no per-clear heat); a live run below the value must still log `heatSrc=model` and `qualified=False`; a restored run across a restart must show `heatSrc=model` (or `run` if the server model is not reloaded) with the same baked value; F1 `clear=` shows `heatSrc=`.
- **Owner matrix (JS hardening):** a received DeathLink on the result screen is refused (`run-finished` in the DeathLink log/F1); filler/traps do not act after the final phase; F1 `filler=`/`traps=` stay error-free. `dotnet test` and `node tools/js-tests/run.js` are the automated gate.

## Previously — issue [#152](https://github.com/Magelon-png/BBEeArchipelagoMod/issues/152) 3.2.2 — Extreme boss kills advance Advanced crystal tasks: IMPLEMENTED; in-game pass pending.

- **Client-only:** no `slot_data`, catalog, item, location or world-logic change. `schema_version` **3** and `catalog_version` **4** stay; owner chose **patch 3.2.2** (blind spot in the AP implementation) and the world moves so the plugin/world mirror and the Universal Tracker checksum stay paired.
- **Affected set:** the 11 pool crystals with `rule_mode = Master` / `KillP0ModeP1Boss` in `docs/data/23-mind_crystals.csv` (3, 5, 6, 10, 16, 20, 21, 22, 25, 47, 51). C# holds the frozen list (`ApMindCatalog.AdvancedBossTaskCrystalIds`) and pushes it with `mind.arm`; `js/bbee_mind.js` resolves the same set live from `ConsciousCrystalConf` (platform PC, level 1, family, `params[0] == "Master"`, in the pool) and F1 reports `advancedBoss=<live>/<frozen>` + `advancedBossMismatch`.
- **Credit path:** `js/bbee_bosses.js` v4 forwards every Extreme boss defeat observed on the finish edge to `mind.creditExtremeBossKill` (even when the boss has no AP location key). `bbee_mind.js` v4 calls the **native** `TaskUtil.CheckTask(ETaskScope.Crystal, KillP0ModeP1Boss, 1, "Master", bossId)` — exactly the crystal tasks an Advanced kill would advance, without touching achievements/quest tasks. It mirrors `DB.Player.ConsciousTask`, notifies the crystal screen/RedPoint, saves and logs the crystal/name, boss, run mode, target mode and progress.
- **No over-count:** the hand-off runs only from `finishStage`/`reward`, never the 1 Hz poll, so a restored finished boss room cannot re-credit; the per-run boss map survives a re-arm and the mind module keeps a per-kill token. One kill advances each matching task once.
- **Unchanged:** the crystal stays locked until purchased (native currency, AP item and equip gate), Advanced/Normal kills keep their behaviour, a Normal requirement is never satisfied by an Extreme kill, non-boss task types are untouched, Co-op/Team are excluded by the `BattleBreed` gate.
- **Tests:** new `ApMindPolicyTests` case parses the shipped CSV (`rule_mode = Master`) and compares it with the frozen 11-id set; the CSV is a test fixture. Mod **420 passed** in Debug and Release. A throwaway Node 22 harness (22 checks) covers the live set, the Extreme credit + DB mirror + RedPoint + save, Advanced/Normal no-op, other task types, same-run poll/reward replay, a second run completing a multi-step task, a finished task, Co-op, a poll-restored run and a live/frozen mismatch.
- **Validation:** `check_versions.py --check` 3.2.2/schema 3/catalog 4/242/356; `generate_world_data.py --check` OK; Debug build 0 warnings / 0 errors; `node --check` all 15 JS files. World pytest/UT/generation matrix were not re-run: no world logic changed and pytest is unavailable here.
- **Installed plugin:** Release 3.2.2 copied to the game plugin folder — DLL `sha256 f6c6b489…`, 15 `js/` files (`bbee_mind.js` `sha256 6f158f2a…`, v4; `bbee_bosses.js` `sha256 57d1580f…`, v4). Restart the game to load them. Release artifact `dist/BbEeArchipelagoMod-3.2.2.zip` `sha256 24195e22…` built with `--allow-dirty` and `--verify` OK.
- **Owner matrix:** Extreme kill of an Advanced-required boss (task progress + RedPoint + relog), Advanced/Normal no-op, one-credit replay/re-arm/reload, Co-op/Team, and F1 `mind=`/log evidence.

## Previously — issue [#154](https://github.com/Magelon-png/BBEeArchipelagoMod/issues/154) 3.2.1 — Gearhulk credits both zone-3 bosses: IMPLEMENTED; in-game pass pending.

- **Client-only:** no `slot_data`, catalog, item, location or world-logic change. `schema_version` **3** and `catalog_version` **4** stay; the 3.2.1 patch keeps the apworld and mod paired for Universal Tracker's checksum. Owner chose **patch** over a 3.3.0 minor.
- **Pinned identity (offline, POC dump):** `BossId` **358101**, `stageIdx` `Stage03B/Boss_drillgiant`, family `3581`, English name **The Lost Gearhulk**, `roomType` 6. Phase table: dungeon `1002` (Advanced) phase 3 themes `232,2312`; dungeon `1003` (Extreme) phase 3 themes `236,2316`. The id is distinct, so no `stageIdx` marker is needed.
- **`Bosses/ApBossCatalog.cs`:** new `ApCombinedBossEntry` + `CombinedBossEntries` (358101, zone 3, credit `351601`/`352101`). `ZoneBossEntries`/`SharedBossIds` and `LocationKeys()` are unchanged (3 shared + 136 per-character).
- **`Bosses/ApBossPolicy.cs`:** new `ApBossFamily.CombinedZoneBoss`; `ApBossResolution` carries `CreditBossIds`; `Resolve` matches the combined id for a `roomType` 6, zone-3 room with a valid actor (no mode/Entropy guard); `ResolveCombinedCredit` returns the missing credit keys and rejects Co-op/Team; `PlanSignature` adds `combined=…`.
- **`Bosses/ApBossesWatcher.cs`:** combined branch runs before the own-check/#146 path and requires `seq > 0`; it filters each credit key through `slot_data.location_ids` + the claim set + `IsLocationChecked`/`IsLocationPending`, queues only the missing ones and claims them. F1 `bosses=` adds `combined=` and `lastCombined=actor:…/zone:3/boss:358101/to:…/source:gearhulk`; one log line names the keys sent.
- **`js/bbee_bosses.js` v3:** arms a separate `combined` list, emits `bbee_<actor>_combined_358101` once per run with the existing `seq`, and keeps the per-run dedupe. Normal zone-3 bosses, shared bosses, Co-op/Team and #146 are unchanged.
- **Tests:** 5 new `ApBossPolicyTests` cases (combined catalog/unchanged location keys, zone-3-only resolution, both/one/none credit matrix, individual-only + no #146 overlap, idempotence). Mod **419 passed**.
- **Validation:** `check_versions.py --check` 3.2.1/schema 3/catalog 4/242/356; `generate_world_data.py --check` OK; Debug/Release rebuilds 0 warnings / 0 errors; Debug/Release `dotnet test` **419 passed**; `node --check` and a Node mock harness PASS. World pytest, UT and the generation matrix were not re-run: no world logic changed and pytest is unavailable here.
- **Installed plugin:** Release 3.2.1 copied to the game plugin folder — DLL `sha256 d5aa24e6…`, all 15 `js/` files (`bbee_bosses.js` `sha256 cc8fe617…`, v3). Restart the game to load it. The in-game Gearhulk matrix (both missing, one missing, both collected, poll/re-arm/reconnect/restore, Co-op exclusion) is owner-run and pending.

## Repository metadata — MIT license (2026-12-01, no version change)

- **Licensing:** `LICENSE.md` (MIT, "Copyright (c) 2026 BbEeArchipelagoMod contributors"), `THIRD-PARTY-NOTICES.md` (full MIT texts for the two bundled assemblies, BepInEx/HarmonyX/Il2CppInterop credit, game-content and trademark carve-out), a README **License** section, and `worlds/bbee/LICENSE.md` that ships as `bbee/LICENSE.md`.
- **Artifacts:** the mod release root now carries `LICENSE.md` and `THIRD-PARTY-NOTICES.md`, and `build_mod_release.py --verify` requires them; `bbee.apworld` is **16 files** (was 15) and `build_apworld.py` fails without the world license. `test_packaging` asserts the shipped license.
- **No contract change:** no code, catalog, `slot_data` or world-logic change, so **3.2.0**, schema **3** and catalog **4** stay. Folded into the 3.2.0 release/PR.

## Previously — issue [#146](https://github.com/Magelon-png/BBEeArchipelagoMod/issues/146) 3.2.0 — repeat Advanced/Extreme boss kill credits the sibling: IMPLEMENTED; Advanced credit in-game PASS, remaining matrix pending.

- **Client-only:** no `slot_data`, catalog, item, location or world-logic change. `schema_version` **3** and `catalog_version` **4** stay; the 3.2.0 bump keeps the apworld and the mod paired for Universal Tracker's checksum. The three `slot_data` fixtures were regenerated for `world_version` only.
- **Rule:** on a new boss kill of actor `A`, zone `Z` (1..4), boss `B`, when `B`'s own check is already collected (checked, pending or claimed), the run mode is **Advanced** (internal `Master`, 2) or **Extreme** (4), and the sibling `S` is in `slot_data.location_ids` and neither checked nor pending, the mod queues `S`. Normal, unknown modes, first-time kills, an already checked/pending sibling and zone 5/6 shared bosses are no-ops. Player-facing **Advanced**/**Extreme** per `LEXICON.md`.
- **`Bosses/ApBossCatalog.cs`:** `TrySiblingOf(bossId)` returns the other boss of the same zone (the catalog is exactly two per zone).
- **`Bosses/ApBossPolicy.cs`:** `ApBossResolution` now carries `BossId`/`ActorId`; new `ApBossSiblingCredit`, `IsRepeatCreditMode` (2/4), `RepeatCreditSource` (`repeat-advanced`/`repeat-extreme`), `IsIndividualBattle` (`BattleBreed`; Co-op/Team rejected, empty accepted) and `ResolveSiblingCredit` (family/mode/class/own/sibling/actor gates).
- **`Bosses/ApBossesWatcher.cs`:** parses `seq`/`repeat`/`runId`/`runSeq`/`battleClass`; remembers the last sequence per key so the 1 Hz poll replay of the kill that granted the own check is never mistaken for a repeat; detects `ownCollected` from the claim set + `IsLocationChecked`/`IsLocationPending`; claims the sibling once. F1 `bosses=` adds `version`, `kills`, `siblings` and `lastSibling=actor:…/zone:…/from:…/to:…/source:repeat-advanced|repeat-extreme`, plus `runSeq` next to `runId`; the grant has its own log line.
- **`js/bbee_bosses.js` v2:** per-run dedupe (per-run-object sequence; `dungeon.baseInfo.seed` is diagnostics only because this build reports `runId:none`) so a later run re-emits the same boss; every kill carries a monotonic `seq`, `repeat`, `runId`, `runSeq` and `battleClass`; snapshot adds `runId`/`runSeq`/`kills`. Co-op/Team still excluded by the `BattleBreed` gate.
- **Defect found in the first in-game pass and fixed:** the JS per-run dedupe was keyed by `dungeon.baseInfo.seed`, but this build reports no run seed (F1 `runId:none`). The map then persisted across runs and suppressed the repeat kill, so no sibling check was emitted. The dedupe now uses a per-run-object sequence (`__bbeeBossesRunSeq`, the same identity the clear watcher uses); the seed is diagnostics only. A re-arm inside the same run still dedupes. The Node harness now covers `runId:none` (new run emits again, re-arm does not) and F1 adds `runSeq`. Rebuilt Debug DLL + `bbee_bosses.js` copied (`sha256 1f9119de…` / `1315a2bf…`); restart the game.
- **Tests:** `ApBossPolicyTests` +6: sibling table, mode/source gate, own/sibling/sibling-in-seed matrix, actor/zone targeting for all 8 bosses, Co-op/Team + shared exclusion, idempotence.
- **Validation:** world pytest **333 passed / 10,181 subtests**; mod **414 passed** Debug/Release; `check_versions.py --check` 3.2.0/schema 3/catalog 4/242/356; `generate_world_data.py --check` OK; generation matrix **610 rows, hard assertions PASS** (pooled full p50=10/p90=13/p95=14/max=16); UT **6/6**; `node --check` all 15 JS and a Node mock harness (same-run dedupe, new-run `seq=2`/`repeat=true`, no-seed new run, re-arm no-op, co-op excluded, shared key, v2 snapshot); `build_apworld.py` 16 files and a real 0.6.8 generator/client validation (356 missing locations); Debug/Release rebuilds 0 warnings / 0 errors; release artifact `BbEeArchipelagoMod-3.2.0.zip` rebuilt with `--allow-dirty` and `--verify` OK (`sha256 6cc20a8d…`, 23 payload files with the license notices).
- **Installed plugin:** Debug 3.2.0 copied to the game plugin folder — DLL `sha256 1f9119de…`, all 15 `js/` files (`bbee_bosses.js` `sha256 1315a2bf…`, which also replaced a stale v1 `bbee_clear.js`). Restart the game to load it.
- **Test room:** seed **`10302059264070591749`**, slot **`BBEEBoss`**, `ws://127.0.0.1:38281`, Docker room recreated from `build/boss-room/multidata.archipelago` with the **3.2.0** apworld; `starting_character: noel` and all **9** Noel potential lines in `start_inventory` (delivered at connect, ids `6201023..6201031`). DLC Rachel/Hazama/Bullet (N=16, 356 declared locations); Noel's zone-1 Watcher **and** Sweeper checks are both real in the seed. `--disable_save`, so a container restart resets the checks.
- **In-game pass (2026-12-01, after the fix): PASS for the Advanced repeat credit.** New log: `boss sibling check queued actor=100301 dungeon=1002 phase=1 zone=1 mode=2 from=350601 to=355202 location=6302018 source=repeat-advanced key=bbee_100301_zoneboss_355202 trigger=finishStage`; the server accepted the Sweeper check and delivered its item (`6205001 Filler: Exchange Points`, applied at index 11). The instance had `runId:none`, so the per-run-object fix is what made the repeat reach C#. No mod error/exception in the pass.
- **Remaining:** owner matrix items not yet recorded: Normal repeat no-op, Extreme (`repeat-extreme`), sibling already checked/pending, disconnected repeat, F1 `siblings=1 lastSibling=…` row. Commit/PR on request (branch `feat/146-boss-sibling-credit`, not committed).

## Previously — issue [#149](https://github.com/Magelon-png/BBEeArchipelagoMod/issues/149) 3.1.0 — configurable victory conditions: IMPLEMENTED; in-game pass pending.

- **Additive minor:** `schema_version` **3** and `catalog_version` **4** are unchanged, and a default YAML still generates the previous goal exactly (3 distinct clears, any difficulty, Entropy 0). Ship the apworld and the mod together: a 3.0.0 client warns about the new option keys and keeps the default goal.
- **World:** new `victory_condition` (`distinct_characters`/`specific_character`/`total_clears`), `goal_character_count` (1..17, default 3), `goal_specific_character` (actor or `random`), `goal_clear_count` (1..99, default 3), `goal_minimum_difficulty` (`any`/`normal`/`advanced`/`extreme`) and `goal_minimum_heat` (0..100). `_resolve_goal` validates the count against the entitled set, resolves `random` from the entitled set and raises an `OptionError` naming the missing DLC/collab entitlement for an ineligible character. `set_completion_rule` models the base condition only (N distinct, the named actor's clear, or `min(clear_count, clear locations)`); the two filters are client-side because the generator cannot see a run's mode or Entropy.
- **`slot_data`:** publishes all six fields, with `goal_specific_character` carrying the **resolved** actor id (0 for the other conditions). `validate_slot_data` accepts the valid matrix and rejects unknown choices, out-of-range counts and an unentitled/incorrectly-set specific actor. `restore_slot_data` round-trips all six and the resolved actor.
- **Mod:** `ApSlotOptions` parses/validates the six optional fields (missing = historical default); `Clear/ApGoalSettings.cs` is the pure goal model; `ApClearPolicy` holds the mode-rank/qualification and per-condition progress helpers. The clear watcher queues every clear with the run's baked Entropy (`dungeon.baseInfo.heat`) and a reload-stable run id (`dungeon.baseInfo.seed`), then evaluates the filters when the seed options are known. A below-filter clear still sends its clear location and rewards.
- **Ledger:** new `qualifiedActors`, `qualifiedClears`, `lastGoalRun` and a bounded `pendingGoalClears` queue (schema version unchanged; the fields are additive and default empty). A default-filter seed unions `clearedActors` into the qualified set, migrating a pre-3.1.0 save. A restored/adopted run is not double-counted; a new run of the same character counts for `total_clears`.
- **F2/F1:** the Shared-tab goal row shows the selected condition and qualified progress with the filter (`Goal: Clear with Mai Natsume (0/1) | minimum Advanced, min Entropy 50`); F1 `clear=` adds `qualified`, `goal=`, `min=`, `minHeat=` and the last clear's decision.
- **JS:** `bbee_clear.js` v2 publishes `heat` and `runId` in the run facts, the completion event and the 1 Hz snapshot.
- **Tests:** new `worlds/bbee/test/test_victory_condition.py` (option surface, guards at N=17/15/13, the completion rule and the `slot_data` restore) plus `ApGoalPolicyTests`, `ApLedgerGoalTests` and new `SlotDataTests` cases.
- **Validation:** world pytest **332 passed / 10,181 subtests**; mod **408 passed** in Debug and Release; `check_versions.py --check` and `generate_world_data.py --check` OK; generation matrix **610 rows, hard assertions PASS** (pooled full p50=10/p90=13/p95=14/max=16); UT **6/6**; `build_apworld.py` 15 files (`dist/bbee.apworld` 3.1.0); three `slot_data` fixtures regenerated (3.1.0, schema 3, catalog 4, 242/356); Debug/Release rebuilds 0 warnings / 0 errors; release artifact `BbEeArchipelagoMod-3.1.0.zip` built with `--allow-dirty` and `--verify` OK (`sha256 3d7253dd…`). `node --check` and the Node harness were **not** run: this machine has no JS runtime.
- **Remaining:** owner in-game matrix (default, N distinct, specific character, repeated `total_clears`, minimum Advanced, minimum heat, a below-filter clear, reload/victory once); commit/PR on request. The plugin was **not** copied to the game folder in this pass.

## Previously — issue [#108](https://github.com/Magelon-png/BBEeArchipelagoMod/issues/108) 3.0.0 — optional mode ladder + F2 rows + log fix: IMPLEMENTED; in-game pass pending.

- **Breaking release:** `schema_version` **3** and `catalog_version` **4**. The exact schema/catalog gate blocks 2.x clients and 3.0.0 clients block 2.x seeds; the apworld and mod must ship together. The unreleased 2.3.0 work is folded into 3.0.0. The versioning policy was corrected: any `catalog_version`/`schema_version` change is **major**, including append-only item additions.
- **World:** new `difficulty_unlocks` toggle (default `false`, only valid with `progressive_entropy`). With it on, the player starts on Extreme; **Advanced Mode** (`6207002`) and **Normal Mode** (`6207003`) are append-only one-copy `progression` items added to the pool. With it off the items are absent and 2.2.0 logic is unchanged. `can_use_normal`/`can_use_advanced` consult the items; `clear_rule` is an OR over Normal/Advanced/Extreme. Catalog **242** definitions, `catalog_version` **4**, `world_version`/plugin **3.0.0**; `schema_version` **3**. `slot_data.options.difficulty_unlocks`, UT restore and validation are wired. Templates/sample/player page document the option. To start with a mode item, add it to `start_inventory` (for example `Advanced Mode: 1`); Extreme remains available.
- **Regulator classification:** `Progressive entropy reduction` (`6207001`) is now `progression` (owner decision 2026-12-01), not `useful`; no access rule or goal depends on it. The catalog data, `data.py` guard, classification test and docs are updated. The current room was generated before this change, so its datapackage still says `useful`; regenerate the room to reflect it.
- **Configurable ladder:** new `starting_minimum_entropy` (0..100, default 100) and `progressive_entropy_step` (10 default or 5) options, only applied with `progressive_entropy`. The floor is `max(0, starting − step × copies)` and the world places `ceil(starting / step)` regulator copies (`0` starting places none); a `normal` seed keeps the effective 100/10/10 shape. `slot_data.options` publishes the effective starting/step and the derived copy count; `ApSlotOptions`, the plan, JS `heatFloorTarget` and the F2 row use them. The item definition's `maxCopies` is now 20 (100/5 max). `tools/apworld/validate_progressive_entropy_options.py` generates the matrix (100/10, 100/5, 50/10, 50/5, 95/10, 0/10, normal 50/5) through the real generator and validates each spoiler: **7/7 PASS**, with 10/20/5/10/10/0/10 regulator placements and 356 real locations per spoiler.
- **Mod:** `ApItemFamily.AdvancedMode`/`NormalMode`, ledger `advancedMode`/`normalMode` one-shot flags, `ApModeUnlockItemHandler`, and `ApDifficultyPlan`/JS args `modeLadder`/`advancedUnlocked`/`normalUnlocked`. The JS rewrites the model + DB available-mode list to Extreme plus received unlocks; a normal seed keeps all three.
- **F2 Shared tab:** new **Progressive entropy reduction** line (`copies/max`, minimum Entropy `max(0, starting − step·copies)`) and **Unlocked difficulties** line, both from ledger state and available from the cached snapshot.
- **Log flood fixed:** the preset search now calls `HeatPunishConf.Get(..., 3)` (the silent log level), removing ~39,600 `表格HeatPunishConf中没有找到对应数据` errors per log while keeping the lookup result.
- **Owner in-game defects fixed:** (1) the apply engine calls the handler before the ledger writes the one-shot flag, so `ApModeUnlockItemHandler` no longer rejects the first `Advanced Mode`/`Normal Mode` receipt; it is a no-op and the ledger owns the one-shot semantics. (2) Player-facing toasts remap `Master`→**Advanced** and `Expert`→**Extreme**, including the native `ModeLocked_*` text via a `WindowUtil.QueueMessages` wrapper. The bootstrap readiness pass now reads the ladder state so it cannot re-add the locked modes.
- **Validation:** world pytest **311 passed / 10,136 subtests**; mod **378 passed** in Debug and Release; `check_versions.py --check` and `generate_world_data.py --check` OK; generation matrix **610 rows, hard assertions PASS** (full p50=10/p90=13/p95=13/max=16; minimal same); UT **6/6**; `node --check` all 15 JS; Node difficulty harness PASS including the ladder; `build_apworld.py` 15 files (`dist/bbee.apworld` 3.0.0); release artifact `BbEeArchipelagoMod-3.0.0.zip` built with `--allow-dirty` and `--verify` OK (`sha256 15e13e45…`). Commit/PR pending the final clean release.
- **Test room:** seed **`68728891733871672675`**, slot **`BBEELadder`**, `ws://127.0.0.1:38281`, Docker room recreated from `build/ladder-room/multidata.archipelago` with the **3.0.0** apworld; `difficulty_model: progressive_entropy`, `difficulty_unlocks: true`, DLC Rachel/Hazama/Bullet (N=16, 341 locations), random starting character. The 3.0.0 client and room match; the previous 2.3.0 room is obsolete.
- **Installed plugin:** Release 3.0.0 copied to the game plugin folder — DLL `sha256 f82b8af0…`, `js/bbee_difficulty.js` `sha256 d541ba1f…`, `js/bbee_bootstrap.js` `sha256 4e43967e…`; 15 JS files, no extras. Restart the game to load it.
- **In-game pass (2026-12-01, pre-3.0.0): PASS.** The 15:56 log has **0 `[Error]` lines**, **0 `HeatPunishConf` lines**, no rejection and no exception. All 9 Mai potential lines applied (`applied index=6..14`, `potential ... granted=lines:9/rows:25`, `combos=[35005,35013,35049,35050,35051]`, `record=2/ok actor=103501 rows=25`, `errors=0`). The regulator applied at indices 15/21 (`heatRegulators=3`, floor **70**, preset 70; Expert 100 preserved above the floor; the guard blocked 11 sub-floor/mode attempts). The ladder started at `dbModes=[Expert]` and the ensure trimmed the model to `mode=Expert`; after the items all three modes are available. The run cleared (`cleared=1/3 copies=4/4`). The only AP warning is the expected `chance_high_hp` trap-catalog filter. F2 was opened at least once (`chars=9/255 shared=0/101 source=live`).
- **Remaining:** owner in-game pass (F2 Shared tab rows, Advanced/Extreme toast names visually), commit/PR on request.

## Previously — issue [#108](https://github.com/Magelon-png/BBEeArchipelagoMod/issues/108) 2.2.0 — 10-copy **Progressive entropy reduction**: IMPLEMENTED; in-game pass pending.

- **World:** one `useful` `bbee_item_heat_regulator` / **Progressive entropy reduction** (id `6207001`, 10 copies) added to the catalog. The 10 copies are in the logic item pool and absorb 10 trap/filler slots, so the placed count still equals the locations (356 at N=17). Catalog **240** definitions, `catalog_version` **3**; `schema_version` **2**; world/plugin **2.2.0**. No location, rule or goal changes.
- **Mod:** `ApItemKey`/`ApItemLedger.HeatRegulators` (0..10, JSON `heatRegulators`) + `ApHeatRegulatorItemHandler`; the applier exposes the count and `ApDifficultyPlan` carries it. The JS computes the **shared Advanced/Extreme floor** `max(0, cap − cap/10·n)` (100, 90, … 0), composes the preset to that floor with a tail-first exact search, preserves a composition above the floor up to the 100 cap, and refuses a save below the floor. A run keeps its baked Entropy/mode; a new regulator applies to the next run.
- **Preset model:** 0 copies = 100; 1 copy = 90; 10 copies = 0. A saved Advanced 50 is refused while the floor is >50. The old `start_inventory: Progressive entropy reduction: 1` test room exercises the 90 floor.
- **Diagnostics:** `difficulty=` adds `regulators` and `floor`; the ledger/describe includes `heatRegulators`.
- **Validation:** `check_versions.py --check` OK; world pytest **260 passed / 8,296 subtests**; `run_generation_tests.py --seeds 100` **610 rows, hard assertions PASS** (pooled full p50=10/p90=12/p95=13/max=16; minimal p50=10/max=15); UT **6/6**; `dotnet test` **364 passed** in Debug and Release; Debug/Release 0 warnings / 0 errors; `node --check` all 15 JS; Node difficulty harness PASS; `build_apworld.py` 15 files; release artifact `BbEeArchipelagoMod-2.2.0.zip` built with `--allow-dirty` (HEAD `42ee380`) and `--verify` OK (`sha256 4f23abe4…`).
- **Room:** seed `86619553775851347329`, slot `BBEEProgressive`, DLC Rachel/Hazama/Bullet (N=16, 341 locations), `start_inventory: Progressive entropy reduction: 1`; Docker room on `ws://127.0.0.1:38281`. Debug DLL/JS copied to the plugin folder.
- **Remaining:** owner in-game pass (1-copy floor 90, 10-copy floor 0, Advanced/Extreme save guard, run keeps baked Entropy, reload); the V2 mode-ladder items remain a separate owner decision; rebuild the release artifact from the final clean commit; commit/PR on request.

## Previously — issues [#108](https://github.com/Magelon-png/BBEeArchipelagoMod/issues/108)/[#126](https://github.com/Magelon-png/BBEeArchipelagoMod/issues/126) — progressive Entropy 2.1.0: IMPLEMENTED; in-game pass pending.

- **#126 world:** `DifficultyModel` gains `option_progressive_entropy = 2` next to `normal = 1`; `slot_data.DIFFICULTY_MODEL_KEYS` accepts both; `validate_slot_data`/`restore_slot_data` handle both; `native_heat`, `forced_max` and the retired numeric slots still raise. The template lists both values (`normal: 50`, `progressive_entropy: 0`) and the sample stays a concrete `normal` example; the player page explains both. Tests: option surface, `slot_data` build/validate/restore, UT restore, template/sample text, and generation equivalence at N=17/15/13 (same 356/326/296 locations, 239-definition pool, spheres and placements). No item, location, rule or catalog change.
- **#108 mod:** `ApSlotData.DifficultyModelValues` accepts `progressive_entropy` and `ApSlotOptions.IsProgressiveEntropy`; `ApDifficultyPlan` carries the model, and `ApDifficultyService` caches the last connected model per seed so an offline pedestal still enforces it. `js/bbee_difficulty.js` is **v4**: for `progressive_entropy` only, it composes the **maximum Entropy composition for both Advanced and Extreme** (all rows at max, reduced to the 100 cap; the discovery's 50 Advanced budget and 97/98 sum are superseded by the owner correction of 2026-12-01), writes `SetHeatLevelAndEffectRecord`, rehydrates `DB.Heat` locally (no second `SaveCurHeat` at login), selects Extreme once per session, skips a live run/open menu, replaces below-floor **and above-cap** selections, guards `HeatMenu.OnBackClick`/`SetHeatLevelAndEffectRecord`/`SwitchBattleModeStatus`, and drops Item 4001/4091/4092 heat rewards (on top of the #75 `AddResource` firewall). A `normal` seed is byte-identical in behaviour.
- **Preset model:** the preset is a **floor**, not a ceiling; a valid harder/recomposed selection is preserved. `Minimum Entropy required: X (current Y)` and the native `ModeLocked_<mode>` keep the menu open; a valid save closes in the viewed mode. Advanced -> Extreme -> Save closes in Extreme; Reset cannot persist below the floor; a run keeps its baked Entropy/mode.
- **Diagnostics:** `difficulty=` adds `model/forced/allowForced`, `preset=master/expert`, `selected=master/expert`, `cap`, `menu/run/modeSeeded`, `presets`, `reapplied`, `blocked`, `heatRewardsDropped`; no diagnostics code in Release.
- **Docs:** `57` rewritten for the two models; new `docs/reference/108-progressive-entropy.md`; `51`, `55`, `59`, `61`, `63`, `69`, `87`, `91`, `versioning`, `architecture`, `js-bridge`, `js/README`, installation/playing, README, the player page and both CHANGELOGs updated. Both `requires.game` blocks are 2.1.0; the three fixtures are regenerated.
- **Validation:** `check_versions.py --check` OK; `generate_world_data.py --check` OK; world pytest **257 passed / 8,296 subtests**; `run_generation_tests.py --seeds 100` **610 rows, hard assertions PASS** (bands identical to 2.0.0: p50=10, p90=13, p95=13, max=15); `run_ut_tests.py` **6/6 configs match**; `dotnet test` **362 passed** in Debug and Release; Debug/Release rebuilds 0 warnings / 0 errors; `node --check` on all 15 JS modules PASS; Node difficulty mock harness PASS; `build_apworld.py` 15 files; release artifact `BbEeArchipelagoMod-2.1.0.zip` built with `--allow-dirty` (HEAD `42ee380`) and `--verify` OK (`sha256 7dd93a29…`).
- **Remaining:** owner in-game matrix — fresh `progressive_entropy` login/preset, Advanced/Extreme **100** pedestal (a 50 Advanced save is refused), below-floor/above-cap/valid save, Advanced -> Extreme -> Save, Extreme run `baseInfo.heat`, restore/reload, reward audit, and a `normal` no-op; build the release artifact from the final clean commit; commit/PR on request.

## Previously — issues [#140](https://github.com/Magelon-png/BBEeArchipelagoMod/issues/140)/[#142](https://github.com/Magelon-png/BBEeArchipelagoMod/issues/142) — Progressive Zone Access and the Giant Slayer gate: IMPLEMENTED; zone-gate runtime pass PASS, full clear deferred.

- **#140 item model:** the five `Zone N Access` items (`6206001..6206005`, keys `bbee_item_zone_access_2..6`) are retired in the append-only lists; one `Progressive Zone Access` item (`6206006`, `max_copies = 5`, `progression`) replaces them. `data.PROGRESSIVE_ZONE_ACCESS_ITEM` + `data.zone_access_copies(zone) -> zone - 1`; catalog **239 items** and `catalog_version` **2**; `schema_version` is also **2** (breaking major, migration note in both CHANGELOGs). A pre-2.0.0 seed is blocked by the version gate.
- **#140 logic:** `zone_entry_rule` needs `zone - 1` copies, `mind_tier_rule` needs `tier - 1` copies (tier 1 stays `Post First Run`) and `crystal_location_rule` uses `zone - 1` copies. Crystal/Mind requirements remain AP access rules. Only the **first** copy is registered in `early_items` (one count); the other four are ordinary pool items placed by the normal fill and the access rules, so the itempool equals the location count and the early pass cannot hand out more than zone 2. **The clear condition needs four copies** (one above zone 4): every clear location carries the rule in the world, and `ApClearPolicy`/`ApClearWatcher` wait for the fourth copy before sending the goal. A starting-character precollect mutation loses only that actor's 15 checks (the other actors keep the shared chain).
- **#140 mod:** `ApItemFamily.ProgressiveZoneAccess` + the key parser (the retired per-zone keys still parse for a legacy receipt). `ApItemLedger.ProgressiveZoneAccess` (JSON `progressiveZoneAccess`, 0..5) derives `ZoneAccess` as zones 2..count+1; a pre-2.0.0 `zoneAccess` list migrates once on load and is dropped from the next save; a legacy receipt maps to `zone - 1` copies. `ApZoneAccessItemHandler` validates the count; `ApItemApplier.RemoveZoneForDiagnostics` lowers the count; the zone watcher/JS receive the same derived zone set (comment-only JS change). `ApSlotData` requires the one progressive key for zones 2..6, `ItemCount` 239, no `LegacyItemCount` allowance; the zone toast now says "earn more Progressive Zone Access".
- **#142 Giant Slayer:** `docs/data/23-mind_crystals.csv` row `6203003` gains `rule_zone = 2`, so crystal 4 needs `Post First Run AND 1 progressive copy` on top of band 1. Item/location id, name, band, priority and flags unchanged; `CRYSTAL_RULE_ROWS` gains `(4, 2)` (26 entries). Focused rule test: unreachable with the milestone alone, reachable with one copy; the 0-copy mutation delta grows by one.
- **Fixtures/docs:** all three `slot_data` fixtures regenerated (2.0.0 / schema 2 / catalog 2, 239/356); `check_versions.py --write/--check` OK; both CHANGELOGs, 50, 52, 53, 55, 56, 57, 59, 61, 62, 63, 64 annotation, 69, 73, 74, 77, 78, 81, 91, 102, 117, versioning, installation/playing/README, the player page and template/sample `requires.game` updated. `78-zone-access-gate.md` and `117-crystal-zone-rules.md` are the detailed references.
- **Validation:** `check_versions.py --check` OK; `generate_world_data.py --check` OK; world pytest **251 passed / 8,292 subtests**; `run_generation_tests.py --seeds 100` **610 rows, hard assertions PASS** (0 unreachable under `full`; goal 5/10/15, 5/10/14, 6/10/14, 6/10/15, 5/10/14, 5/10/14; pooled p50=10/p90=13/p95=13/max=15; sphere 1 = 3); `run_ut_tests.py` **6/6 configs match** sphere-by-sphere; `dotnet test` **361 passed** in Debug and Release; Debug/Release rebuilds 0 warnings / 0 errors; `node --check` on all 15 JS scripts PASS; `build_apworld.py` 15 files (`bbee.apworld`, world 2.0.0); release artifact `BbEeArchipelagoMod-2.0.0.zip` built with `--allow-dirty` (HEAD `f6aa3b9`) and `--verify` OK (`sha256 769f5253…`).
- **Runtime pass (2026-12-01, partial): PASS for the zone gate.** Room `16079933568956431308` (no Naoto; DLC Bullet/Hazama/Rachel, N=16, 341 locations; starting Hibiki), fresh save. `slot_data accepted schema=2 world=2.0.0 catalog=2 ... items=239 locations=356`; drift `server=341 declared=356 absentFromServer=15 unhandled=0` (the 15 Naoto rows, expected). The early copy is on `Hibiki Kohaku — Zone 1`: `zone check queued actor=102901 phase=1 location=6300067 source=finishStage:poll`, item toast `Progressive Zone Access`, `zones armed unlocked=[2]`, `copies=1/4`; zone 2 loaded and its check queued (`location=6300068`); finishing zone 2 with one copy forced the loss: toast `Zone 3 locked - earn more Progressive Zone Access`, `forced=1 lastZone=3 lastFrom=2 lastSource=finishPhase`, no zone 3. The owner defers the full 3-clear/4-copy goal pass to outside this issue.
- **Defect found and fixed in the pass:** F1 `clear=` printed the list type (`cleared=System.Collections.Generic.List 1[System.Int32]/3`) instead of the count; it now prints `cleared=N/3`. Debug/Release `dotnet test` **361 passed**; the release artifact and the copied Debug DLL were rebuilt (`sha256 769f5253…` / `efc74575…`).
- **F2 Shared tab:** it now shows a **Zone access** line (copies/max and derived unlocked zones) built from the ledger; it is a status line, not a location family, and renders from the cached snapshot too. New `ApProgressPolicyTests` case; **361 passed** in Debug and Release.
- **Game-side error, not the mod:** one `unhandledRejection TypeError: Cannot read properties of undefined (reading 'Recycling')` from `Data/Js/Core/UIUtil.js::RecycleWindow` via `GuideUI_TipJumpDownImp.cycleCheck` during `SceneTransition`; the stack contains no `bbee_*.js` frame.
- **Remaining:** owner review; rebuild the artifact from the final clean commit; the full 3-clear/4-copy goal pass and the remaining #140 checks (queued/disconnected copy, legacy-ledger migration) later; commit/PR on request.

## Previously — issue [#138](https://github.com/Magelon-png/BBEeArchipelagoMod/issues/138) — configurable Potential handling: IMPLEMENTED, in-game matrix PASS; PR [#144](https://github.com/Magelon-png/BBEeArchipelagoMod/pull/144) open.

- **World 1.4.0:** `PotentialHandling(Choice)` with `add_to_pool` (0) and `auto_grant` (50), default `auto_grant`; docstring is player-facing only (Potential, Mind Training session). `slot_data.OPTION_FIELDS` publishes `potential_handling`, validates the two values and restores it for UT. `schema_version`/`catalog_version` stay 1; 243 items / 356 locations unchanged. Template and sample declare the option and `requires.game: 1.4.0`; a generation test proves both values produce the same locations, pool, spheres and placements.
- **Mod contract:** `ApSlotOptions.PotentialHandling`/`IsAutoGrant`; the field is **optional** (missing = `add_to_pool`, so a 1.3.x seed never inherits the new default) and an unknown value blocks. Per the owner decision, unknown `options.*` keys now **warn** instead of blocking, so an older client can connect to a newer additive minor; the warning is combined with the newer-minor warning.
- **Mode persistence:** `Potential/ApPotentialMode.cs` owns the two values and normalization. `ApItemLedger.PotentialHandling` (JSON `potentialHandling`, default `add_to_pool`, validated) keeps the mode across an offline restart; `ApItemApplier.RecordPotentialHandling` writes it through the normal dirty/commit path. `ApPotentialPolicy.ResolveMode(hasSlotData, slotMode, ledgerMode)` prefers the seed (even when the field is missing) and falls back to the ledger offline. `PlanSignature` is `mode:<mode>|lines:…`, so a mode change re-arms.
- **JS v3:** `js/bbee_potential.js` `auto_grant` reconciles the live individual `ModelBreedDungeon` before `CanPotentialRandom`/`refreshPotentialReward`, on `potential.arm` and from the 1 Hz `potential.state`. It grants every missing row of every received line with `FesActorUtils.AddPotential` + `generator.UpdatePotential`, dedupes by id (ICEY/Prisoner `init`, Hazama `6606`, repeats), never grants order 99, ignores `preLabels` for the grant and keeps the offer allow-list empty. Co-op/Team stay `add_to_pool` and are detected by `ModelSecondBreedDungeon`/`IsMulti`. `add_to_pool` keeps #76 unchanged.
- **Owner decisions:** after a grant batch, call the native `ModelPlayer.UpdatePotentialRecord` (history/combos visible mid-run) and `BattleJs.Instance.UIMain.RefreshBlessStatusUI(true)` (immediate HUD); never write `potentialCombo`/`allHiddenActor`; silent/debug-only for a permanently unreachable combo. The JS reports mode, offerClosed, granted lines/rows/skipped, run uid/actor, newly active combos and last grant in F1.
- **Fixtures/docs:** all three `slot_data` fixtures regenerated (1.4.0, `auto_grant`); both CHANGELOGs, 51, 59, 61, 63, 76, 91, versioning, architecture/js-bridge/installation/playing/README and the player page updated. `76-potential-gating.md` is the detailed reference.
- **Validation:** `check_versions.py --check` OK; world pytest **243 passed / 7,930 subtests**; `dotnet test` **353 passed** in Debug and Release; Debug/Release rebuilds 0 warnings / 0 errors; `node --check` and the external mock harness PASS (offer regressions, whole-line grant, init/damage dedupe, mid-session/other-actor, combo + native record/HUD, restored top-up, Co-op, missing tables/not armed, uid reset).
- **Room A runtime pass (2026-12-01): PASS.** Before `/release`: 3 Noel lines / 9 rows, combos `3007,3008,3011`, `record=1/ok`. The hidden effect under test (Dash / Type XVI: Ignition Bolt) needed additional lines, so it stayed inactive as an incomplete combo. After `/release`: 161 received lines; the active actor got 6 more lines / 19 rows, **20 additional combos** activated (`3001..3006`, `3009`, `3010`, `3012..3023`), `triggers=1/actor=100301 players=1 reason=arm`, `record=1/ok rows=28`, `errors=0`, and the hidden effects appeared. The grant correctly covers only received lines; a hidden effect can require potentials from several lines. The validated late-grant path removes/re-adds `PlayerTriggerNodeSource.Potential` nodes and calls `MarkSkillChainNeedRebuild`. The UI/trigger pre-build wrappers remain belt-and-braces. Debug DLL/JS copied (`sha256 ce49cc1d…`).
- **Room B runtime pass (2026-12-01): PASS.** Seed `24180048964801166870`, `potentialHandling=add_to_pool`, `mode=add_to_pool offerClosed=False`, `lines=raw:1/effective:1`, `offer=[6400] orders=[1] filtered=40 damage=6446 leaked=False damageBlocks=2 offers=2 empty=0`, `granted=0 record=0 triggers=0`, `errors=0`. Only the one received Rachel line was offered; no unreceived line and no order-99 leak.
- **Room C runtime pass (2026-12-01): PASS.** Seed `87992315398294189224`, slot `BBEERoomC`, `world=1.3.0`; `slot_data accepted … potentialHandling=add_to_pool items=243 locations=356`; no block or newer-version warning. The fresh save applied `Jin Kisaragi — Jump` (`6201019`, order 13). In-run: `mode=add_to_pool offerClosed=False`, `lines=raw:1/effective:1`, `lastActor=100201`, `offer=[5424] orders=[13] filtered=31 damage=5440 leaked=False damageBlocks=2 offers=2 empty=0`, `granted=0 record=0 triggers=0`, `calls=breed:2/generator:2 lastCall=100201/filtered:True`, `errors=0`. Only the received Jin line was offered; no unreceived line and no damage leak.
- **Remaining:** owner review and the remaining optional in-game checks — the pending Skill reward `TipPotentialFull` fallback, reconnect/reload/adoption idempotence, Co-op/Team. PR [#144](https://github.com/Magelon-png/BBEeArchipelagoMod/pull/144) is open against `dev` and closes #138.

## Previously — issues [#135](https://github.com/Magelon-png/BBEeArchipelagoMod/issues/135)/[#136](https://github.com/Magelon-png/BBEeArchipelagoMod/issues/136)/[#137](https://github.com/Magelon-png/BBEeArchipelagoMod/issues/137) — world 1.3.0: IMPLEMENTED; world- and mod-tested.

- **Discovery [#139](https://github.com/Magelon-png/BBEeArchipelagoMod/issues/139) (for [#138](https://github.com/Magelon-png/BBEeArchipelagoMod/issues/138)) is done:** [`docs/discovery/39-potential-handling.md`](docs/discovery/39-potential-handling.md) fixes the grant seam (`CanPotentialRandom` / `refreshPotentialReward` pre-reconcile + 1 Hz `potential.state` + `potential.arm`), the `AddPotential`/`UpdatePotential` API, the whole-line and hidden-combo rules, the closed offer path with the native `TipPotentialFull` fallback, ledger-level mode persistence and the 1.4.0 optional-field contract. #138 carries the revised deliverable/acceptance and seven owner decisions. Code-read only; the in-game matrix is deferred to #138. Opened as PR [#143](https://github.com/Magelon-png/BBEeArchipelagoMod/pull/143).

- **#136 Mind tier pacing:** `data.mind_level_tier()` derives six tiers from `MIND_LEVEL_CAP`/`ZONES` (`MIND_LEVEL_TIER`, `MIND_TIER_LEVELS`, `MIND_TIER_SIZES` 8/8/8/8/8/9, guarded in `validate_catalog`). `regions.py` creates `Mind Zone 1..6`; `locations.py` assigns each of the 49 levels from `MIND_LEVEL_TIER`; `rules.mind_tier_rule` gives tier 1 `Post First Run` and tier N `Zone N Access`, and the region chain makes the requirement contiguous. `MIND_LEVELS_PER_BAND = 5` remains only for the copy/zone budget; `MIND_BAND_COUNT` is removed and `world.mind_band_regions` is now `mind_tier_regions`. Region count `51 + 6N` (153/141/129). No id, name, item, catalog or `slot_data` change.
- **#135 option text:** the six option docstrings and the template comments describe only the option, values, default and in-game consequence; discovery/verification notes, `unlockType`, actor ids, `slot_data`, `V1.1` and `reserved for` are gone.
- **#137 sample YAML:** `worlds/bbee/docs/bbee-sample.yaml` is a complete playable option file (17 option keys, concrete Rachel+Hazama example), shipped as `bbee/docs/bbee-sample.yaml` and shown in the world page `Getting started`; `requires.version: 0.6.8` and `requires.game: 1.3.0` in both the sample and `tools/apworld/templates/bbee.yaml`.
- **Tests:** `test_player_text.py` guards the option docstrings, template and sample against the shared internal-vocabulary list and pins both `requires` blocks; `test_packaging` asserts the sample is in the built archive; `test_locations`/`test_rules`/`test_mutations`/`test_generation` cover the tier mapping, the contiguous chain (a stray `Zone 5 Access` does not open tier 5), no `can_reach` in the tier rule, and the first post-milestone sphere containing only tier 1. Mod `SlotDataTests` version cases were made contract-relative.
- **Validation:** `check_versions.py --check` OK; world pytest **239 passed / 7,922 subtests**; `run_generation_tests.py --seeds 100` **610 rows, hard assertions PASS** (0 unreachable under `full`; goal 4/6/11, 4/6/11, 4/6/9, 4/6/9, 4/6/9, 4/6/9; pooled p50=6/p90=8/p95=8/max=11; sphere 1 = 3); real UT checkout `run_ut_tests.py` **6/6 configs match** the normal generation sphere-by-sphere (356/326/296 locations); `dotnet test` **344 passed** in Debug and Release; Debug/Release rebuilds 0 warnings / 0 errors; `build_apworld.py` 15 files incl. `bbee/docs/bbee-sample.yaml`; release artifact built from the clean commit (`dist/BbEeArchipelagoMod-1.3.0.zip`) and `--verify` OK.
- **Docs:** `52`, `54`, `55`, `56`, `63`, `64` annotation, `77`, `91`, `61` version table, `51`, `versioning.md`, player page matrix, `README`, `installation`, `playing`, world + mod CHANGELOGs, `STATUS.md`.
- **Remaining:** owner review, commit and PR.

## Previously — issue [#91](https://github.com/Magelon-png/BBEeArchipelagoMod/issues/91) — V1 acceptance, player docs and release packaging: IMPLEMENTED; unit-tested, built and artifact-verified.

- **Architecture:** new [`docs/architecture.md`](docs/architecture.md) (runtime shape, layering/dependency direction, boot and frame order, threading table, contracts for `slot_data`/ledger/JS/save isolation, the six main flows, the full module catalogue, safety invariants, extension guides for locations/items/UI/probes, testing map and build/release boundary). Added to the `AGENTS.md` session-start reading.
- **Player docs:** [`docs/guides/installation.md`](docs/guides/installation.md) (BepInEx 6 IL2CPP, release layout, first-launch log, in-game login, update/uninstall) and [`docs/guides/playing.md`](docs/guides/playing.md) (seed/YAML, connect/refusals, F1/F2/F3/F4/F9/F11, `Ap/<seed>/` save model/backup, DLC, difficulty, traps/filler/DeathLink, Universal Tracker, known limitations, troubleshooting). New [`docs/guides/README.md`](docs/guides/README.md) index and root [`README.md`](README.md).
- **V1 acceptance:** [`docs/reference/91-v1-acceptance.md`](docs/reference/91-v1-acceptance.md) records the current contract (356 locations, 49 Mind levels, 39 crystal checks, 243 item definitions, 56/56 traps/filler), the changes since the issue text (#115/#116/#117/#122/#128/#131), the full acceptance matrix with the in-game evidence from the individual issues, the owner-run remaining checks, the V1 limitations, the milestone→issue map and the release checklist. [`docs/V1 milestones.md`](docs/V1%20milestones.md) gained the same implementation map.
- **Version:** `BbEeArchipelagoMod.csproj` `<Version>` is **1.2.1** (mirrors `WORLD_VERSION`, owner decision). `VersionContractTests.PluginVersionMirrorsTheWorldVersion` fails on drift. The mod [`CHANGELOG.md`](CHANGELOG.md) has the 1.2.1 V1 entry; `docs/reference/versioning.md`, `69-plugin-foundation.md`, `73-slot-data-dlc-drift.md`, `50`, `53`, `57`, `59`, `61`, the world player page and the `STATUS.md` fast-context counts were corrected to the 1.2.1 values.
- **Release packaging:** [`tools/release/build_mod_release.py`](tools/release/build_mod_release.py) builds Release with `ContinuousIntegrationBuild`, validates plugin/world version equality, the CHANGELOG entry, the three DLLs + all 15 JS scripts, rejects leaked game DLLs/forbidden files and any diagnostics type in the assembly, lays the plugin out under a versioned release folder (`BepInEx/plugins/...`), writes `release-manifest.json` + `SHA256SUMS`, and produces a deterministic zip (commit timestamp, sorted entries) with a `.zip.sha256` and release notes. `--verify` re-checks the folder, the zip contents and the hashes. [`tools/release/README.md`](tools/release/README.md) documents the runner requirements and checklist.
- **CI:** new `.github/workflows/mod-ci.yml` (hosted: version contract, pure contract tests, `node --check` on all 15 JS scripts and the release-script syntax) and `.github/workflows/mod-release.yml` — hosted `world-contract` (version contract, catalog check, world pytest, apworld build + `validate_apworld.py`), self-hosted `package-mod` (Release contract tests, package, verify, artifact) and hosted `publish` (GitHub release with the mod zip, checksum, manifest, `SHA256SUMS`, release notes and `bbee.apworld`). The mod packaging job is self-hosted because the interop assemblies are copyrighted and never committed.
- **Bridge docs:** new [`docs/js-bridge.md`](docs/js-bridge.md) documents the C#↔JS seam end to end — file loading, the per-`JsEnv` install chunk and its order, the request/response transport and the three call helpers, the host method catalogue, the module contract and per-module table, the outbox and injected statics, the save-lifecycle wrapper, the fallback matrix, and the checklists for adding a module or a bridge. Linked from `architecture.md` §5.3 and `js/README.md`.
- **Validation:** `dotnet test` **344 passed** (+1 version-mirror test); `dotnet build -c Debug -t:Rebuild` and `-c Release -t:Rebuild` 0 warnings / 0 errors; full release script run + `--verify` OK; a second packaging run produced the **same** zip SHA-256 (the full build uses `ContinuousIntegrationBuild`); a Debug build is correctly rejected (`BbEeArchipelagoMod.dll contains the diagnostics type 'BreedGodMode'`).
- **Remaining:** owner review/PR. The in-game matrix was not re-run; section 4 of the acceptance doc lists the only owner-run/deferred checks (zones 3–6, the other zone bosses/shared bosses/Co-op, the full crystal loop, higher tactics, the #87 visual check, #101–#103 round trips, #131 Release/glyph checks, the crash window).

## Previously — issue [#131](https://github.com/Magelon-png/BBEeArchipelagoMod/issues/131) — per-character progress screen: IMPLEMENTED; unit-tested and built.

- Model (`UI/ApProgressPolicy.cs`, pure + 11 tests): groups `bbee_<actor>_zone_<n>`,
  `bbee_<actor>_zoneboss_<boss>`, `bbee_<actor>_clear`, `bbee_boss_<id>`,
  `bbee_mind_level_<n>`, `bbee_mind_crystal_<id>` and `bbee_tactics_<n>` from the seed's
  own maps; every total is derived (17 × 15 = 255 actor rows + 101 shared = 356 in the
  1.2.1 fixture); unknown keys are ignored and counted; an actor with no zone location is
  "not in this seed" but keeps its potential lines.
- Statuses: `Checked` from `IApClient.IsLocationChecked`, `Pending` from the new
  read-only `IApClient.IsLocationPending(id)` (the sender is unchanged), `Missing`
  otherwise; checked wins if both predicates match. The client now subscribes to the
  per-session `Locations.CheckedLocationsUpdated` feed (the server answers a
  `LocationChecks` with a `RoomUpdate` carrying the new ids) and merges them on the pump,
  so a queued check becomes checked without a reconnect. Potential lines are `received`
  (ledger), `history` (save) and `mismatch` only for history-without-item;
  received-but-not-taken is never flagged.
- Save history: `js/bbee_potential.js` v2 adds the read-only `potential.history`, which
  expands the stored `BaseActorPotentialConf` row ids to the AP order ids
  (`row.orderId` is an array) and falls back to `DB.Player.BreedDungeon.Value.record`.
  `ApPotentialBridge.ReadHistory()` is called at 1 Hz only while the screen is open.
- Offline: `UI/ApProgressCache.cs` keys the last live model by seed/team/slot; the
  generation is stored but not keyed (a disconnect increments it). `ApProgressService`
  never promotes a cached model to live; it shows `Last updated Ns/m ago (offline)`, and
  before any connection only the local received lines plus "Connect to load progress".
- UI: `UI/ApProgressScreen.cs` — 1120×700 at sorting order 30500, input isolation and
  raycaster only while open, full destroy on close. Characters tab: 17-row list + detail
  pane (zones, bosses, clear, potentials with `✓/…/·/!` markers and colors); Shared tab:
  Mind levels/crystals, Tactics, shared bosses and the goal. Tab header/`Tab` switching,
  wheel + arrow/Page scrolling, `Esc` close. `ApUiHost.AnyPanelOpen` now
  includes the screen; F3/F4/F9 and native dialogs keep precedence.
- Hotkey/config: `UI/ProgressHotkey` default `F2`; `ValidateUiHotkeys` repairs a
  collision to F2 after the log/chat keys (it never steals their defaults);
  `Diagnostics/MindCurrencyProbeKey` moved to `Home` with a config migration (and the
  probe fallback). F1/startup adds `progress=open=… chars=x/y shared=x/y mismatches=N
  source=live|cache|none potentials=x/y hotkey=F2`.
- Strings: `Data/ui_strings.json` v12 (`progress.*`), LEXICON-clean (Mind, Tactics,
  Potential; no internal mode names).
- Docs: new
  [`docs/reference/131-progress-screen.md`](docs/reference/131-progress-screen.md) (the
  issue text said `118-`, but 118 is the merged #80 PR; the repo convention is the issue
  number); updates to 63, 76, 77, 88, 101, 103 and `js/README.md`.
- Validation: `dotnet build -c Debug -t:Rebuild` 0 warnings / 0 errors; `dotnet test`
  **342 passed** (+11 `ApProgressPolicyTests` + 1 guard test); `node --check
  js/bbee_potential.js` and a Node mock harness pass (player/DB paths, missing
  save/table, no gate mutation).
- In-game pass (Debug, 2026-11-29): the screen works, `pending → checked` and the modal
  precedence are validated; the log shows `progress=open=False chars=0/255 shared=12/101
  source=cache` after `/disconnect` (the label fix) and `server checked-locations feed
  subscribed.` on reconnect, with no AP errors.
- **Defect found and fixed:** after `/disconnect` the source line still said `Live
  progress`, because the cache returned the model built while connected (its `Live` flag
  was `true`). `ApProgressModel.WithLive(false)` now rebases the flag on every
  cache/fallback read; data, timestamp and key are unchanged. The old cache test only
  covered an offline-built model and was replaced by the live-snapshot case plus a
  data-identity rebase test (`343` tests now).
- **F1 prefix fix:** `ApProgressService.Describe()` returned `progress=…` while
  `ApDiagnostics` already prefixes the row, producing `progress=progress=open=…` in the
  log. It now returns only `open=… chars=…/… …`.
- Remaining checks: Release open/close, offline timestamp after a longer disconnect, and
  glyph/clipping verification on the owner's resolution.
- No world change, so the plugin version stays `0.1.0`. CI (both workflows) passed;
  **merged as PR [#133](https://github.com/Magelon-png/BBEeArchipelagoMod/pull/133)**
  (`56bb5b3`, branch deleted).

## Previously — issue [#128](https://github.com/Magelon-png/BBEeArchipelagoMod/issues/128) — end-to-end versioning: IMPLEMENTED; unit-tested and world-tested.

- Policy: [`docs/reference/versioning.md`](docs/reference/versioning.md) defines the semver
  rules, major/minor/patch criteria with repository examples, the four version numbers,
  the connect-time matrix, UT/AP-minimum constraints, the release checklist and the CI
  gates. `AGENTS.md` now lists it as session-start reading and forbids an unbookkept bump.
- Single source: `worlds/bbee/version.py` is authoritative. New
  `tools/apworld/check_versions.py` generates/verifies
  `ApClient/Generated/ApClientVersions.g.cs` (the three contract constants are no longer
  hand-written in `ApSlotData.cs`). It also checks `archipelago.json`, the current
  `CHANGELOG.md` entry, all three `slot_data` fixtures and the client
  `ItemCount`/`LocationCount`.
- Connect behavior (`ApClient/ApSlotData.cs`, `ApClient/ApClient.cs`): major mismatch and
  malformed versions block; a **newer server minor** warns with both versions and keeps
  item flow; an **older server minor** and any patch difference connect without a warning
  and log at debug only. `schema_version`/`catalog_version` stay exact-match blocks.
- Tests: `VersionContractTests` (3) checks world sources/generated file/CHANGELOG/fixtures
  and the parse/major-compatibility matrix; `SlotDataTests` now covers equal, patch ±,
  minor ±, major ± and malformed outcomes. World `VersionContractTest` repeats the gate
  under pytest.
- CI: `check_versions.py --check` runs in `apworld.yml` (with `ApClient/**` and fixture
  path triggers) and in both `ap-world-tests.yml` jobs; `build_apworld.py` also rejects a
  missing CHANGELOG entry.
- Docs: links from `63-slot-data.md`, `51-apworld-options.md`, `61-apworld-packaging.md`,
  `73-slot-data-dlc-drift.md`, `65-ci.md`, `tools/apworld/README.md` and
  `worlds/bbee/CHANGELOG.md`; the stale 1.1.0 manifest and 360-location references in the
  packaging/options docs are corrected to 1.2.1/356.
- Validation: `check_versions.py --check` OK; `build_apworld.py` OK; world pytest
  **226 passed / 7,875 subtests**; `dotnet test` **330 passed** in Debug and Release;
  Debug/Release rebuilds 0 warnings / 0 errors.
- Not changed: plugin version stays `0.1.0` (owner decision); the issue's 1.1.0/360 drift
  note was already obsolete because #115/#116 synced the client and fixtures to 1.2.1/356.
- Next: commit/PR on request.

## Previously — issue [#122](https://github.com/Magelon-png/BBEeArchipelagoMod/issues/122) — Release diagnostics strip: IMPLEMENTED; Debug in-game PASS; Release copied for the launch check.

- Build switch: `BbEeArchipelagoMod.csproj` defines `BBEE_DIAGNOSTICS` and removes
  `Diagnostics/**/*.cs`, `**/*Probe.cs` and `**/*SelfTest.cs` from the compilation when
  `BbeeEnableDiagnostics != true`. The switch defaults to **Debug only**; the documented
  override is `dotnet build -c Release -p:BbeeEnableDiagnostics=true` for a throwaway
  test build.
- `Config/ApConfig.cs`: the whole `[Diagnostics]` section is inside `#if
  BBEE_DIAGNOSTICS`; Release never binds the entries, forces the logging flags false,
  removes a stale `[Diagnostics]` section left by a Debug build, and `Summary()` reports
  `build=release` without any diagnostics key. The F9→F12 self-test key migration and the
  diagnostics hotkey reservations are Debug-only too.
- `Runtime/ApRuntimeHost.cs`, `UI/ApUiHost.cs`, `Runtime/ApDiagnostics.cs`: probe
  registrations/unregistrations, the client/UI self-tests and the `godmode=`/`reborn=`
  summary fields are guarded. The Release DLL contains none of the 11 probe/self-test
  types; the Debug DLL contains all of them (checked with `strings`).
- F1 details panel: `Build`/`Debug|Release` line from `ApVersion.BuildConfiguration`; the
  startup summary now logs `build=debug|release` in both configurations.
  `Data/ui_strings.json` v11 adds `panel.build`, `panel.build.debug` and
  `panel.build.release`.
- `tests/.../DiagnosticsReleaseGuardTests.cs` (3 tests): the csproj Debug-only default and
  exclusions are still present, every diagnostics source is matched by the Release
  exclusion, every `[Diagnostics]` binding is inside `#if BBEE_DIAGNOSTICS`, and no file
  kept by Release registers a hotkey outside the production allow-list.
- Builds: `dotnet build` Debug/Release 0 warnings / 0 errors; `dotnet test` **323 passed**
  in Debug and Release (+3 guard tests). Release and the override build were inspected;
  recompiling without the override removes the probes again.
- Docs: the `AGENTS.md` rule, reference 14/69/72/74/75/77/78/79/83/85/88/89/101/god-mode and
  `js/README.md` now state “Debug builds only”.
- Debug in-game pass (2026-11-29, Debug DLL, room `68728891733871672675`): startup summary
  kept `verbosePacket/verboseJs/logItems/uiSelfTest/clientSelfTest/godmode/zoneRepair` and
  F1 kept `godmode=… reborn=…`; `mind.currencyProbe -> F2`,
  `diagnostics.roomFinish -> F6`, `clear.probe -> Insert`, `diagnostics.godMode -> F8`
  (HP/shield hooks installed) and `diagnostics.rebornStack -> F5` all registered; the
  `[Diagnostics]` section was present and no new mod error appeared. **Pass.**
- Release copy (2026-11-29, rebuilt with the F1 build line):
  `dotnet build -c Release -t:Rebuild` 0 warnings / 0 errors;
  `sha256 edb0cef00ad837ecaeb12a9d83beedf708a40cc5ee5d921fb53007b00fc51372`, no probe
  types in the DLL; copied to `BepInEx/plugins/BbEeArchipelagoMod/`.
- Release in-game/launch pass (2026-11-29, same room): log line
  `diagnostics entries are Debug-only; removed the [Diagnostics] section.`; the startup
  summary ends with `build=release` and has no diagnostics key; F1 has no
  `godmode=`/`reborn=`; only `ui.details/settings/log/logtab/chat` registered; the `.cfg`
  now has only `[Client]`, `[General]` and `[UI]`; every service reports `error=none`.
  **Pass.**
- Next: commit/PR on request.

## Previously — mod-side halves of issues [#115](https://github.com/Magelon-png/BBEeArchipelagoMod/issues/115)/[#116](https://github.com/Magelon-png/BBEeArchipelagoMod/issues/116): IMPLEMENTED; unit-tested, built and in-game validated on a fresh 1.2.0 room.

- `Mind/ApMindPolicy.cs`: `FirstMilestoneLevel = 2`; `RawLevelMilestones` returns
  `2..min(raw, 50)` (49 entries max); `IsLevelKey` is `2..50`; `LevelCap` stays 50 for the
  effective cap. The `bbee_mind_level_<n>` key format is unchanged.
- `Mind/ApMindCatalog.cs`: frozen quest-granted set `{24, 33, 45}`, `IsQuestGrantedCrystal`,
  `HasLocation`, `LocatedCrystalIds` (39) and 88 handled keys (49 levels + 39 crystals); level 1
  is no longer advertised.
- `Mind/ApMindWatcher.cs`: sends levels from 2, skips the three quest-granted crystals without
  the `unknown location key` warning, and F1 `mind=` adds `questGranted=3 skipped=N`.
- `Adoption/ApAdoptionPolicy.cs`: the raw prefix is `2..raw`; the quest-granted crystals are
  counted as `questGranted=` in the plan summary and never become locations; out-of-pool ids
  keep the existing ignored/warn path.
- `ApClient/ApSlotData.cs`: `WorldVersion` **1.2.1**, `LocationCount` **356**, 49 mind-level and
  39 mind-crystal locations, level 1 rejected by the key validator, and the crystal item/location
  pairing is now `locations ⊆ items` (the three quest-granted crystals are item-only).
- `tests/.../Fixtures/slot_data*.json` regenerated from the 1.2.1 world (243 items, 356
  locations each). `TestFixtures` uses the 1.2.1 contract.
- Tests: `dotnet build` Debug/Release 0 warnings / 0 errors; `dotnet test` **320 passed**
  (+6: level-1 never a milestone, quest-granted catalog set, 88 handled keys, fixture item-only
  crystals, retired level-1 rejection, unpaired-crystal rejection).
- Docs: [`docs/reference/77-mind.md`](docs/reference/77-mind.md), `63-slot-data.md` (already
  356), `86-bootstrap.md` pitfall 10, `90-ledger-adoption.md`, `117-crystal-zone-rules.md`,
  `docs/V1 milestones.md`, `tools/seed_simulation/README.md`, discovery 19 §6, 23 §5.1/§5.2,
  24 §14.2/§14.3 (annotations).
- In-game pass **PASS** (2026-11-29, room `68728891733871672675`, fresh save slot 1,
  3-DLC N=16): `slot_data accepted … world=1.2.0 … locations=356`, drift
  `server=341 declared=356 unknownServer=0 absentFromServer=15 unhandled=0` (the 15 Naoto
  rows). First login `raw=1`: no `sent … raw mind level` line and F1
  `sent=levels:0` — level 1 is gone. The three quest-granted crystals are owned
  (`owned=3`, `questGranted=3`, `skipped=3`) with no crystal check for 24/33/45 and no
  `unknown location key` warning. Two legitimate crystals (17, 18) each fired once.
  A second pass (same room/save) leveled raw 1→4→10→11: the watcher sent `2..4` (3),
  `5..10` (6) and `11` (1) exactly once each — server locations
  `Mind Upgrade — Level 2..11`, no Level 1. A manual disconnect/reconnect then reported
  `checked=12 missing=329` and sent **no** level or crystal check again
  (`save loaded isNew=False`, `mind armed … crystals=1`).
  Defect found and fixed: the 0-copy diagnostic still said “raw-level locations still fire”
  at raw 1; it now only warns from level 2 and names the `2..N` prefix.
  Not exercised in-game: the raw 52 cap and the old-save-that-sent-level-1 case
  (covered by policy tests).
- Local test setup used for that pass: no new seed needed; the 1.2.0 room above was
  generated with the worktree world and served on `ws://127.0.0.1:38281`.

## Bug fix — issue [#87](https://github.com/Magelon-png/BBEeArchipelagoMod/issues/87) follow-up: V1 Expert buff + heat-training unlock (2026-11-29)

- V1 scope correction: unlocking the Expert Mode buffs **and the heat-training progress**
  is part of V1, not V1.1. The modes alone left Extreme's heat effects behind the native
  Susanoo/heat purchase/training requirements; the screenshot showed the five Expert rows
  and the training stages 16–52 still locked.
- `js/bbee_difficulty.js` (`@version 3`) now, after the mode lists:
  - builds the expert target ids from the active `HeatUtil.ExpertModeHeatDatas` list, the
    `DB.Heat.ExpertModeHeatDatas` mirror, or `Xlsx.ExpertModeConf.All`;
  - appends every missing id to `heatRecord.expertModeUnlock` via
    `ModelPlayer.SetExpertUnlockStatus`;
  - sets `IsLock=false` on every matching item in **both** the active and DB mirrors;
  - raises `heatRecord.currentLevel` to `Xlsx.HeatLevelConf.All.length - 1`, **and syncs
    `DB.Heat.CurHeatLevel.Value` / the global team `CurHeatLevel` mirror** (the value
    `HeatUtil.CurLevel` and `HeatMenuBase.CurHeatLevel` actually read), then notifies
    `DB.Heat.OnHeatLevelChange`, unlocking the training stages and higher heat rows;
  - leaves `IsOpen`, `heatRecord.currentExpertMode`, `selectMap`, `effectMap`, the heat
    selections and `CurBattleMode` untouched;
  - saves only when the model's expert list or training level actually changed (a
    repopulated locked list is repaired UI-only);
  - wraps `HeatMenuBase.InitExpertMode` as a safety net so an already-loaded active list
    cannot render stale locked Expert rows.
- Fixed the `Gen/Xlsx` namespace resolution in the difficulty module (`module.Xlsx`, not
  the module root). This also fixes the `maxPhase` diagnostics, which had been 0.
- C# diagnostics: `difficulty=` now reports `expert=unlocked/total locked=N expertAdded=N
  expertUi=N heat=save/ui/max heatAdded=N`; the ensure key includes those counts so a
  late heat-data load, a repopulated locked list or a reset level triggers a repair.
  The first 14:44 pass showed `heat=10/10` while the menu stayed locked because only the
  save field was set; the latest build also writes the DB/global UI level (`uiHeat=10`).
- `docs/reference/87-difficulty-lock.md` and discovery 20 §5.4 record the owner decision:
  unlock all Expert buffs and the training ladder in V1, bypass the native cost/progress,
  do not force `currentExpertMode`/`selectMap`/`effectMap`/heat preset; forced max and
  read-only menu remain #108.
- Tests: Debug/Release 0 warnings / 0 errors; **298 passed**; `node --check` OK; a Node
  mock harness passes (login adds `[1,2,4]`, unlocks all expert ids, clears every active/DB
  `IsLock`, raises the training level 0→max, notifies the heat-level change, leaves
  `IsOpen`/`currentExpertMode`/`CurBattleMode` unchanged, idempotent, repairs a
  repopulated locked list without saving).
- In-game acceptance (2026-11-29 14:51 log): **data-level pass.** The v3 module
  (38,111 chars) loaded; the HeatMenu opened four times with
  `expert=5/5 locked=0 heat=10/10 uiHeat=10`, `errors=0`, `lastError=none`; the F1
  summary also shows `bootstrap heat=10` and `mode=Expert`. The five `Entropy ≥ 15`
  rows remain heat-value effects: raise the selected heat to 15 (the cap is now max);
  the training stage tree should be unlocked. A post-restart screenshot is the only
  remaining visual check.

## Previously — epic [#66](https://github.com/Magelon-png/BBEeArchipelagoMod/issues/66) AP world completion batch — IMPLEMENTED; unit-tested; awaiting review/PR.

- Batch: [#55](https://github.com/Magelon-png/BBEeArchipelagoMod/issues/55),
  [#56](https://github.com/Magelon-png/BBEeArchipelagoMod/issues/56),
  [#57](https://github.com/Magelon-png/BBEeArchipelagoMod/issues/57),
  [#58](https://github.com/Magelon-png/BBEeArchipelagoMod/issues/58),
  [#59](https://github.com/Magelon-png/BBEeArchipelagoMod/issues/59),
  [#60](https://github.com/Magelon-png/BBEeArchipelagoMod/issues/60),
  [#62](https://github.com/Magelon-png/BBEeArchipelagoMod/issues/62) and
  [#65](https://github.com/Magelon-png/BBEeArchipelagoMod/issues/65) implemented;
  [#64](https://github.com/Magelon-png/BBEeArchipelagoMod/issues/64) delivered as a design
  note and resolved by the owner decision to reject the pacing option (2026-11-29).
- Production code is unchanged except the `tools/apworld` scripts:
  `run_generation_tests.py` (determinism check, `trap_percentage=0` spot checks,
  empty-sphere and goal assertions, and the `print_summary()` empty-goal histogram fix),
  `build_apworld.py` (ships `worlds/bbee/docs/` as `bbee/docs/`) and the new
  `run_ut_tests.py` (CI entry point). No `worlds/bbee` production module was touched.
- Tests (Archipelago 0.6.8, `/tmp/opencode/Archipelago` tag `0.6.8`, `pytest 9.2.0`):
  **224 passed / 7,875 subtests**, from 148 passed / 5,885 subtests: +20 difficulty,
  +17 mutation (732 subtests), +16 Universal Tracker (78), +9 multiworld (20), +3
  DLC-matrix methods (134 subtests), +1 generation determinism, +3 packaging
  (docs-in-archive, archive determinism, template acceptance), +4 crystal zone rules
  (#117: rule table, gated, zone-1 free, ungated).
- Acceptance matrix (610 rows = 6 configs × 100 seeds + two `trap0` spot checks × 5 seeds,
  plus 8 determinism re-generations of the first seed of every config), re-measured on the
  1.2.0 catalog with the #117 crystal zone rules: hard assertions **PASS**. Per-config goal
  min/median/max: `n17-full` 3/6/9, `n17-min` 3/6/9, `n15-full` 3/5/10, `n15-min` 3/5/10,
  `n13-full` 3/5/8, `n13-min` 3/5/8; pooled p50=5, p90=7, p95=8, max=10; sphere 1 = 3
  checks in every row; the `trap_percentage=0` spot checks keep full reachability. The fresh
  bands supersede the reference-simulator §5.7 baseline.
- Catalog 1.2.0 (#117, with the world-side halves of #115/#116): locations **356** (was 360;
  crystals 24/33/45 are quest-granted at login and no longer emit checks, and Mind level 1
  is the save's start value, so levels are 2..50), crystal checks **39**, mind checks **49**,
  per-actor checks still 15 (shared locations 101). `CrystalZoneRuleTest` pins the 25-entry
  `CRYSTAL_RULE_ZONE` table: zone 1 free, zone 2/3/4/5 gates for the in-game unlock zones,
  and the owner's Zone 3 Access gate for 11 crystals; Concussive Strikes stays band-only
  (no derivable zone). Items are unchanged (42 crystals, 10 mind copies).
  `world_version` is **1.2.0**; the mod must ship #115/#116 before a 1.2.0 seed is playable
  (connect-time drift check), and the four removed location ids are retired.
- Universal Tracker: pinned to the `FarisTheAncient/Archipelago` tag `Tracker_v0.3.8`
  (commit `d923c759a6e1a5e318635422fce0d47edcff06cb`). YAML-less `TrackerCore`
  regeneration matches the normal generation 12/12 pairs sphere-by-sphere. Unknown
  item/location ids and retired difficulty values already raise `SlotDataError`, so there
  is no production gap; `tools/apworld/run_ut_tests.py` is the CI entry point.
- Mutations: the discovery 38 §8.3 drift is documented (conservative crystal band rule,
  #77 raw mind bands, `post_clear` scope, precollect/victory). Failures name the mutated
  row, and a deliberately wrong expectation was verified to fail.
- Multiworld: mixed-world fixture via `setup_multiworld`. Cross-game item links are
  impossible in AP (`Cannot ItemLink across games`), so a 3-player BBEe+BBEe+dummy link
  proves the real link semantics; progression balancing relocates cross-world items in
  7/10 seeds and never moves BBEe-own items; the solo no-op is documented.
- Docs: the player page
  [`worlds/bbee/docs/en_BlazBlue Entropy Effect.md`](worlds/bbee/docs/en_BlazBlue%20Entropy%20Effect.md)
  ships in the apworld as `bbee/docs/en_*.md`, is LEXICON-clean (no internal mode names),
  and is covered by a template-acceptance generation test. Reference docs 55/56/57/58/59/
  62/64/65 added.
- #57 closeout: the revised-scope tests are in place; the owner approved the three GitHub
  drafts (new world-side V1.1 `forced_max` issue, revised #57 body + retitle, scope-change
  comment) to be posted after merge. The draft cross-reference still carries a `#TBD`
  placeholder pending the new issue number.
- CI: `.github/workflows/ap-world-tests.yml` (new). PR/push = pytest + 6-config × 3-seed
  matrix + UT job; weekly Monday 04:23 UTC + manual dispatch = full 100-seed matrix with
  the CSV artifact. `pytest==9.2.0` is pinned. Sabotage acceptance was validated on
  throwaway copies (readable failures, exit 1). The pre-existing `apworld.yml` packaging
  pipeline overlaps only on the ~5s pytest step; the owner chose to keep both workflows
  (packaging pipeline and test/acceptance pipeline).
- Default accessibility is now **`full`** (owner decision 2026-11-29): new seeds that omit
  the option guarantee every check in the seed; `minimal` stays available for short seeds.
  `world_version` is **1.2.1** (no catalog or `slot_data` shape change; the mod warns on the
  minor mismatch). The owner can still flip it back with a one-line default change plus the
  test/doc updates.
- Open items: post-merge GitHub steps — the three #57 drafts (new world-side V1.1
  `forced_max` issue, revised #57 body + retitle, scope-change comment), closing
  #55–#60/#62/#64/#65 and the epic #66 checkbox update + closure (with #117 now covered by
  the epic). The mod-side halves of #115/#116 (epic #68) must land before a 1.2.0 seed is
  playable. The discovery 38 §4.2/§5.7/§8.3 and reference 52 annotations were applied by
  this integration pass.

## Previously — issue [#90](https://github.com/Magelon-png/BBEeArchipelagoMod/issues/90) — existing-save adoption and mismatch UX: IMPLEMENTED; unit-tested and built; in-game pass pending.

- `Adoption/ApAdoptionSnapshot.cs` parses the read-only save snapshot returned by
  `js/bbee_adoption.js`: owned actors, raw mind level, owned crystals, live valid tactics,
  resolved `BossId`s and per-actor clear aggregates.
- `Adoption/ApAdoptionPolicy.cs` (pure) plans the corroborated locations and rebuilds the
  ledger from the AP stream prefix:
  - characters: owned `baseActorPack.dict` actors recorded as data (no grant, no revoke);
  - potentials: only the `Potential` items already in the stream (never
    `potentialSelectList` history);
  - mind: the #77 raw prefix `1..min(raw,50)` (owner decision: #77 wins over #90's effective
    wording; the effective value stays the attrs/slots/effects cap);
  - crystals: owned pool crystals → their unlock locations once; out-of-pool/conf-only ids
    are logged and never items;
  - tactics: every crossed fixed threshold once (live valid count);
  - bosses: only the 3 shared bosses from `bossRecordMap`/`dungeonBossRecordMap`, resolved
    as **strings** through `SceneStageBase.Get` + `RelatedSceneName` (variant keys collapse);
    zone bosses are never adopted (the save cannot bind them to an actor);
  - clears: `finishTimes > 0` is logged corroboration only; no location and no goal count
    (owner decision: follow #83);
  - zones: never adopted from the save;
  - traps/fillers: counted as skipped one-shot effects, never queued or replayed;
  - desired-state item sets (potential/mind copies/crystals/zone access) are rebuilt from
    the stream prefix; `lastAppliedIndex = stream.Count`, the prefix hash is stored and
    `adopted = true`.
- `Adoption/ApAdoptionBridge.cs` + `Adoption/ApAdoptionService.cs`: one native Yes/No consent
  prompt, a 10 s empty-stream grace window (AP sends no packet for an empty stream), a 3 s
  table grace window, one commit/save by the applier, one summary dialog, and an outbox that
  queues the corroborated locations once and retries across a disconnect. A declined
  adoption is sticky for the loaded save. The flow requires a connected session because the
  cursor is anchored to the server replay.
- `Items/ApUnmappedRepairPolicy.cs` + the applier repair pass: recorded `unmappedItems` are
  applied from their recorded stream position when a later version learns the id; historical
  trap/filler entries are pruned without replaying, and normal-ledger entries below the
  cursor are pruned because the stream walk already applied them.
- Detection/UX: seed/team/slot/slot-name/starting-character mismatches, a corrupt or too-new
  schema, `BLOCK_AHEAD`, `BLOCK_HASH` and an unreadable save show `dialog.adopt_mismatch`
  and apply nothing; unknown item ids show a warning toast. A foreign namespace still uses
  its own `dialog.adopt_foreign` provenance prompt before adoption.
- UI: `ApUiEvents.ShowAdoptionPrompt`, `ShowAdoptionMismatch`, `ShowAdoptionUnknown`,
  `ShowUnmappedItems`; the overlay shows `AP: adoption required` for a ledger adoption too.
  New strings in `Data/ui_strings.json` (version 10).
- JS: `js/bbee_adoption.js` (`@version 1`) is installed after `bbee_clear.js` in every
  `JsEnv`; it installs no wrapper, never writes the save and never sends a packet. A missing
  script blocks adoption instead of replaying the stream.
- Diagnostics: F1/startup prints `adoption=…` (phase, consent, snapshot, plan counts,
  pending/sent keys, error); `ledger=` keeps `adopted=True` and `unmapped=N`.
- Tests: Debug/Release 0 warnings / 0 errors; `dotnet test` **314 passed** (10 new
  `ApAdoptionPolicyTests` + 6 `ApUnmappedRepairPolicyTests`); `node --check
  js/bbee_adoption.js` (node:22 Docker) and a Node mock harness pass (full save facts,
  variant boss collapse, missing player retry, missing tables, read-only/idempotent reads).
- Docs: [`docs/reference/90-ledger-adoption.md`](docs/reference/90-ledger-adoption.md),
  `docs/reference/74`, `docs/reference/77`, `docs/reference/82`, `docs/reference/88`,
  `js/README.md`.
- **In-game pass (2026-11-29, room `21193290946636893040`, imported vanilla slot 1).**
  - Foreign namespace prompt accepted → sidecar created.
  - Native Yes/No results fixed with the C# `ui.dialogPoll` path:
    `native dialog poll settled … accepted=True reason=result` for both prompts.
  - Adoption plan: `locations=43 effects=0 characters=7 mind=32 crystals=6 tactics=4
    bosses=1 clearCorroborations=2`.
  - `adoption created ledger … cursor=4 … adopted=True`, one `ledger saved`.
  - 43 checks queued once (32 mind levels, 6 crystals, 4 tactics, 1 shared boss).
  - The server answered those checks with 39 reward items; they were applied as **live**
    items afterwards (cursor 43, `replay skipped 43/43`), including characters/traps/fillers
    placed at the adopted locations. This is the expected AP reward flow, not a replay:
    the adopted prefix was the 4 pre-existing starting items and `effects=0` confirms no
    historical one-shot effect was re-applied.
  - A previous run's stale ledger (`cursor=61`, old hash) correctly produced `BLOCK_HASH`
    before the namespace was reset; that was a stale save, not an adoption defect.
  - Second load (2026-11-29): namespace `ready` (no foreign prompt), `ledger read …
    cursor=43 … adopted=True`, `replay skipped cursor=43/43`, `checked=43` on connect,
    no adoption prompt/summary, no `applied index=`, no duplicate checks, and no item
    toasts for the pre-existing inventory. **Pass.**
  - Decline retest (2026-11-29): with the ledger-gated tactics watcher, the foreign
    prompt was accepted, `checked=0` on connect, the adoption prompt was declined
    (`poll settled accepted=False`), `adoption declined`, and **no** `[AP:Tactics]` /
    check-send line followed. **Pass.**
  - Mismatch test (2026-11-29): a save containing the #83 ledger (`seed 2424…`,
    slot 2) was placed in the 2119 namespace. The applier read it and blocked before
    any item: `BLOCKED: the save ledger belongs to seed '2424…', but the server seed
    is '2119…'`; `adopt-mismatch` dialog shown; no adoption prompt, no `applied`
    line, no ledger save. The item toasts for the blocked replay were suppressed in
    the same pass. **Pass.**
  - Unknown-id repair (2026-11-29, synthetic room): the start inventory contained
    item id `6200999`, absent from the first `slot_data` (adoption recorded
    `unmapped=1` at index 0, `adopted=True`). The same room was restarted with
    `6200999 → bbee_item_character_102201` in `slot_data`; the next load logged
    `unmapped repair resolved=1 applied=1 remaining=0`, `replay skipped 44/44`
    and `ledger saved … unmapped=0 adopted=True`. **Pass.**
  - All #90 checks are now validated; remaining work is cleanup/PR.

## Previously — issue [#83](https://github.com/Magelon-png/BBEeArchipelagoMod/issues/83) — run clear and victory: IMPLEMENTED; test 1 validated in-game; remaining checks pending.

- `Clear/ApClearCatalog.cs` freezes the 17 V1 actors, the `bbee_<actorId>_clear` keys and
  the 3-distinct-character goal. `HandledLocationKeys` advertises all 17 keys to #73.
- `Clear/ApClearPolicy.cs` (pure): `WinQuit`/`Phase6FinalQuit` only, the resolved rule
  (`dungeon.finished` or `currentPhase >= maxPhase && curPhaseInfo.finished`), the known
  actor gate, the goal count and the connected/safe/not-yet-sent goal gate. The arm
  signature is `clear:enabled` / `clear:disabled` (never the empty string).
- `js/bbee_clear.js` (`@version 1`), installed after `bbee_deathlink.js` in every `JsEnv`.
  It wraps `BattleBreedRun.Quit` before the vanilla call and emits one `Clear` event per
  run when the mode is winning and the run is resolved. The 1 Hz `clear.state` poll is the
  restore-adoption path for an already-rewarded final phase. Individual Breed only
  (`SilentInstance` + `BattleClassName === "BattleBreed"`); Co-op/Team, `LoseQuit`,
  `MenuQuit`, timeouts, the results screen and the #78 forced loss never emit. Inert while
  `armed=false`.
- `Clear/ApClearBridge.cs` wraps `clear.arm`/`clear.state`; the snapshot carries the live
  run facts, emitted count, completion outbox and last action/error.
- `Clear/ApClearWatcher.cs` (1 Hz) handles the `Clear` event on the main-thread drain
  **before** the UI, re-validates it through the catalog/policy, maps the key through
  `slot_data.location_ids`, queues the location, then records the actor. It merges
  back clear locations the server already has, re-sends pending cleared actors on a
  connected poll, and evaluates the goal only there. The goal is sent one poll after the
  third clear, after the clear locations enter the sender queue.
- `Clear/ApVictoryReporter.cs`: `IVictoryReporter` + `ApVictoryReporter`, wrapping
  `IApClient.SendGoalAchieved()` (which wraps `ArchipelagoSession.SetGoalAchieved()`).
- AP client: the session snapshot now exposes `ServerGoalKnown`/`ServerGoalAchieved` and
  `IsLocationChecked(id)`; each connect reads
  `DataStorage.GetClientStatusAsync(slot, team)` and only stores the result (no send from
  the socket callback). A `ClientGoal` result marks the ledger sent.
- Ledger (#74): `clearedActors` and `victorySent` are schema-1 additive fields; old ledgers
  parse with an empty set/false. Both are saved through the normal `ManualSave` commit.
- UI: the existing `Victory` event renders `dialog.victory` / the in-game victory dialog;
  the per-clear toast already comes from `LocationChecked`.
- UI log fix (2026-11-29): the F3 Received, Sent, Server events and Hints tabs no longer
  stop at 100 rows. The `UI/LogMaxEntries` setting and the ring-buffer trim were removed;
  `ApUiLog` keeps the full session history and the panel still renders only its visible
  window.
- F1/startup prints `clear=…` (armed/patched/parts, live run facts, emitted/completed,
  `cleared=N/3`, `victory=no|pending|sent`, errors, last action/error).
- Tests: `dotnet build` Debug/Release: 0 warnings / 0 errors; `dotnet test` **298 passed**
  (8 `ApClearPolicyTests` including the probe actor selection, 2 ledger cases, one UI-log
  retention test). Debug/Release 0 warnings / 0 errors; `node --check js/bbee_clear.js` and
  a Node mock harness pass (disarmed inert, one emit per run, WinQuit/Phase6FinalQuit,
  loss/manual quit/unresolved rejection, restore adoption, dungeonFinished-only adoption,
  Co-op exclusion, no-run no-op, re-arm adoption).
- Test 1 evidence (2026-11-29, seed `24249469815865304824`, slot 2): the ledger already had
  `clears=2` `[103501,103701]`; the restored final phase of actor `101801` was adopted
  (`source=poll:poll`), the log shows `cleared 3/3 [101801,103501,103701]` and
  `sent goal achieved … (one StatusUpdate ClientGoal)`, and the ledger commits
  `clears=3 victorySent=True`. Later item saves (cursor 235/348) kept `victorySent=True`
  and logged no second goal. The `native dialog 'victory' closed without a result` warning
  is the normal close path, not a goal failure.
- Disconnected-goal test (2026-11-29, room `76353725874627961854`, fresh save): the clear
  probe added two clears while connected (`clear check queued actor=100101/100201`,
  `cleared 2/3`, no goal), the client was manually disconnected, the probe added the
  third clear (`connected=False`, no location/goal), then manual reconnect produced
  `pendingChecks=3`, `clear check queued actor=100301 location=6301003 source=state`,
  `cleared 3/3`, `goal pending`, exactly one
  `sent goal achieved … [100101,100201,100301]`, and `victorySent=True`. Later stream
  items kept `victorySent=True`; no second goal. **Pass.**
- Fourth-clear check (2026-11-29, Es `103401`): the goal was **not** resent
  (`victorySent=True`, no second `sent goal achieved`). In this test setup the goal
  completion releases/checks the remaining locations, so all 16 entitled clear locations
  were already on the server and Es was a restored-final-phase adoption
  (`adopted from the AP server checked set location=6301014`). A post-goal clear therefore
  cannot be a new location here; the log correctly records `already recorded`. This is a
  test-environment limitation, not a watcher defect: the distinct-fourth-clear path is
  covered by `ApClearPolicyTests` and the JS harness, and in-game evidence would require a
  server/tool that does not mark all remaining locations checked on goal. Naoto `103101` is
  **not entitled** in this 3-DLC room (and the owner does not own that DLC), so it is not a
  candidate.
- Non-clear endings (2026-11-29): a death with actor `102801` (phase 1, killer `350501`,
  `run=4`) sent only a DeathLink (this room has `death_link: true`) and **no**
  `[AP:Clear]` line; a pause-menu quit returned to the lobby through `PDAssistant`/
  `DialogBox` with **no** `[AP:Clear]` line. The ledger stayed `clears=16 victorySent=True`
  through both. Because the room is saturated, the evidence is the absence of any
  `[AP:Clear] clear actor=…` line (the watcher logs that even for an already-recorded
  actor); the location-queue half for an unchecked character remains a fresh-room check.
- #78 forced-loss check (2026-11-29): **passed on the required no-clear/no-DeathLink/
  no-goal behavior.** The repair probe removed Zone 2
  (`before=[2,3,4,5,6] after=[3,4,5,6]`, `zones armed unlocked=[3,4,5,6]`). Finishing
  Zone 1 produced the native `Zone 2 locked - find Zone 2 Access` toast and returned to
  the lobby. There was no `[AP:Clear]` line, no `[AP:DeathLink] sent` line, and no new
  goal; the ledger stayed `clears=16 victorySent=True zones=4`. The JS `[Zones]` warn line
  did not reach `LogOutput.log` (bridge fallback), so `lastSource` is not in the log; the
  native toast plus the clear/DeathLink absence is the pass. F1 `zones=…` should show
  `forced=1 lastZone=2 lastFrom=1 lastSource=finishPhase|enterPhase` for the explicit
  `lastSource` value. An unrelated game-side `unhandledRejection`
  `Cannot read properties of null (reading 'BuffMgr')` appears during the forced-loss
  transition and does not affect the clear/goal. The probe is still enabled and Zone 2 is
  still removed; use R2 or restore it with `/send BBEETest Zone 2 Access` and turn the
  probe off.
- R2 (restored-zone gate) owner-validated earlier; the 2026-11-29 log contains only the
  live Zone 1→2 forced loss, so its `lastSource=stageInit` evidence is not in this log.
  Zone 2 was restored afterwards (`applied index=348 item=6206001 ... zones=5`).
- R1 (Zone 1 completion adoption on restore) owner-validated (2026-11-29): the log shows
  the restored run entering `SceneFight` with `zones armed unlocked=[2,3,4,5,6]` and no
  forced-loss/toast. The Zone 1 check is already on the server, so the C# watcher had no
  `zone check queued` line; the JS `zone 1 completed` info line did not reach
  `LogOutput.log`, and no F1 `zones=…` row was captured. Adoption is owner-confirmed; a
  fresh room with an unchecked Zone 1 would provide the explicit `zone check queued` line.
- Timeout check (2026-11-29): **passed.** The run was left to the phase timeout; the log
  shows the God-mode HP-block counters (`blockedHpLoss` increasing) and no new
  `[AP:Clear]` line after the timeout. The later `[AP:DeathLink] sent` at actor `103701`
  on Extreme is a separate death path, not a clear; the goal was not resent. The timeout
  itself only drains HP toward 2% and does not resolve a phase, so it cannot emit a clear.
- HeatMenu observation (2026-11-29): after the Normal clear, the HeatMenu shows the native
  Expert-buff/heat-effect lock text (“beat Susanoo at heat X”). This is **not** a #87 mode
  lock: the difficulty service still reports `modes=[Normal,Master,Expert]` and
  `dbModes=[Normal,Master,Expert]` while the menu opens, and `HeatUtil.ModeOpen` only
  checks `DB.Heat.AvailableMode`. The text is `ExpertModeBuffLockedTip_<id>` /
  `HeatBuffLockTip`; heat/expert-buff progression is explicitly out of #87 and belongs to
  #108 (V1.1 heat lock). The AP namespace is a separate save with `heat=0`, so the native
  Expert-buff unlocks from the vanilla save do not carry over.
- F3 cap fix build confirmed loaded: the panel log line is
  `log panel built refRes=2560x1440 sort=30500 tab=Received` with no `maxEntries=…`.
- Diagnostics-only clear probe (#83 disconnected-goal test aid): `Diagnostics/ClearProbe`
  (default false), `ClearProbeKey` (default `Insert`), `ClearProbeActor` (0 = first
  uncleared catalog actor). One press records a completed clear in the ledger; the normal
  watcher remains the only sender. While connected the next poll queues the location;
  while disconnected only the ledger is written, so no location/goal is sent. Test
  recipe: two presses connected, disconnect, one press, reconnect → exactly one goal on
  the first connected poll.
- Docs: [`docs/reference/83-run-clear-victory.md`](docs/reference/83-run-clear-victory.md),
  [`docs/reference/101-ap-log-panel.md`](docs/reference/101-ap-log-panel.md), `js/README.md`.
- Local test setup (2026-11-29, disconnected-goal room): new room seed
  **`76353725874627961854`** (input seed `20261130`), slot `BBEETest`, 3 DLC
  Rachel/Hazama/Bullet, `difficulty_model: normal`, `death_link: false`, generated from
  the current world to `build/test-world-disconnect/multidata.archipelago`; Docker room
  `docker-archipelago-1` healthy on `ws://127.0.0.1:38281` with `--disable_save`
  (checked=0). The old `24249…`/`38283` room is separate. The diagnostics clear probe is
  enabled (`ClearProbe=true`, key `Insert`, actor 0). Use a fresh AP save; the old
  `24249…` save is saturated. The Release DLL + `js/` are copied; restart before testing.
- Next: disconnected-goal test with the clear probe; #90 ledger adoption; #108 V1.1 heat lock.

## Previously — issue [#85](https://github.com/Magelon-png/BBEeArchipelagoMod/issues/85) — DeathLink: IMPLEMENTED; unit-tested and built; in-game/real-server pass completed 2026-11-28.

- `DeathLink/ApDeathLinkPolicy.cs` (pure): the `slot_data.death_link` + connected gate, the
  own-source filter (case-insensitive), the per-run key `deathlink:run:<n>`, the plan
  signature including the AP session generation, the current-generation rule, the incoming
  decision enum and the outgoing full-sentence cause in the player-facing difficulty names.
- `DeathLink/ApDeathLinkBridge.cs` wraps `deathlink.arm/apply/ack/state`; the snapshot carries
  the suppress/applying markers, the last incoming source/kind, the live run facts and the
  local outbox. The C# side never touches the battle.
- `DeathLink/ApDeathLinkWatcher.cs` (1 Hz) arms the module for the current session
  generation, sends one link per `NotifyPlayerDie` event (or the 1 Hz unacknowledged outbox
  fallback), and forwards a received `DeathLink` event to `deathlink.apply` once. It ignores
  the `self-test` probe, own-source bounces and any link that is not on the live session.
  A local death from an older generation or a failed send is acknowledged and dropped, never
  queued across a reconnect.
- `js/bbee_deathlink.js` (`@version 1`) is installed after `bbee_filler.js` in every `JsEnv`.
  It wraps `BattleBreed.prototype.NotifyPlayerDie` (filter `dead == Battle.PlayerSelf`, one
  emit per run, inert while `armed=false`) and applies an incoming link on the main thread:
  live fight (`BattleState == Run`, live self, HUD) → `MannulBattleLose`; rest/shop/event,
  reward selection and boss show (`BattleState == End`) → `BattleBreedRun.Quit(LoseQuit)`
  after `UIUtil.RecycleWindowByName("PDAssistant", true)`; `run.dungeon.finished == true` or
  no run → drop. `suppress`/`applying`/`lastIncoming` are set before the kill; `suppress` is
  kept through the run end and cleared only by the next run sequence. Both kill paths bypass
  `NotifyPlayerDie`, so a link never echoes.
- AP wiring: the client already sends the `DeathLink` login tag and parses per-session
  `BouncePacket`s; `OnDeathLink` now also requires the connected state and ignores this
  slot's own source, so a bounce received during a disconnect is not applied later and an
  own bounce does not reach the UI. The world's `death_link` option is authoritative (the
  local config switch was removed in #89).
- Display: `Data/ui_strings.json` already renders exactly `DeathLink received from {source}`;
  the raw AP `cause` is logged and used only for outgoing links.
- F1/startup prints `deathlink=…` (armed/patched/parts, generation, suppress/applying,
  suppressRun, last incoming, live run, deaths/suppressed/incoming/applied, last kind/reason,
  outbox, sent/received/applied/dropped, errors, last action/error).
- Test aid for the reborn acceptance: `Diagnostics/BreedRebornProbe.cs` on
  `Diagnostics/RebornProbe` (default off) and `Diagnostics/RebornProbeKey` (default `F5`)
  calls `SetExtraRebornCount(ExtraRebornCount + 1)` on the current individual Breed player
  and logs the before/after `extra/max/remain/used`; F1 prints `reborn=…`.
- Tests: `dotnet test` **289 passed** (10 new policy cases: gate, own source, per-run key,
  plan signature/generation, every `CanSend` gate, incoming decisions, full-sentence cause
  and the user-facing mode names). Debug/Release 0 warnings / 0 errors; `node --check` and a
  Node mock harness pass (disarmed inert, one send per run, dedupe, ack, fight/non-fight
  apply, pause recycle, suppress/no-echo, second-link drop, next-run clear, finished/no-run/
  disabled drops, generation-change outbox clear, Co-op exclusion).
- Docs: [`docs/reference/85-deathlink.md`](docs/reference/85-deathlink.md), `js/README.md`,
  `docs/reference/god-mode.md` §12.
- Local test room (2026-11-28): `bbee-deathlink` on `ws://127.0.0.1:38283`, room seed
  `24249469815865304824`, slots `BBEETest`/`BBEEDeath`, `death_link: true`, 3 DLC. The
  first generated room used a seed whose `Ap/99839687692885328572` namespace was recorded
  for slot 1/world 1.0.0; `Generate.py` sorts `bbee-1.yaml` before `bbee.yaml`, so the extra
  slot is slot 1 and `BBEETest` is slot 2, and the #71 identity guard correctly refused to
  apply the stale namespace. The room was regenerated with a fresh seed; the old namespace
  was left untouched.
- Second-slot bounce tool: `tools/apworld/send_deathlink.py` connects as `BBEEDeath` and
  sends a real `Bounce` with the `DeathLink` tag; no second game client is required.
  Usage is in `docs/guides/local-test-server.md`.
- In-game/real-server evidence (2026-11-28, room `24249469815865304824`, `BBEETest`):
  natural death sent exactly once (`sent DeathLink … run=1/2`), the own bounce was ignored
  (`'BBEETest' is this slot`); F5 added `extra=0->1 remain=0->1` and the reborn death did
  not send (the next death did); an incoming `BBEEDeath` bounce in a live fight applied
  `kind='fight'`, in a non-fight state applied `kind='non-fight'`, and in the lobby dropped
  `not-breed-battle`; no received toast was shown for a local outgoing death. The captured
  log is the last launch only; the remaining owner checklist items were validated outside
  it.
- UI fix validated after the pass (2026-11-28): a natural death logged
  `sent DeathLink … run=1 source=poll`, the own bounce was ignored, and **no**
  `DeathLink received from notifyPlayerDie` toast/event was shown. `ApUiEvents` skips the
  `direction=outgoing` event; the client-sourced receive event and the self-test are
  unchanged.
- Owner-completed in-game/real-server pass (2026-11-28). The boss-death/final-reward
  boundary, Abort/Return-to-title, DeathLink-off, and disconnect scenarios were validated
  by the owner; they are not in the captured last-launch log. The reborn probe's `RebornMax`
  display stayed `0` while `RebornRemain` moved `0->1`; the death logic consumes
  `RebornRemain`, which is why the first death revived and the second sent.

## Previously — issue [#84](https://github.com/Magelon-png/BBEeArchipelagoMod/issues/84) — tactics threshold locations: IMPLEMENTED; unit-tested and built; in-game pass validated for prefix adoption and reload dedupe on a copied non-AP save (73 valid tactics → `15/30/45/60` sent once; 2026-11-28).

- `Tactics/ApTacticsCatalog.cs` freezes the 10 thresholds (`15, 30, 45, 60, 75, 90, 105,
  120, 135, 150`), the `bbee_tactics_<n>` key format and the 10 handled keys for #73 drift.
  The world already shipped every numeric id, so no world/catalog regeneration is needed.
- `Tactics/ApTacticsPolicy.cs` (pure): `CountValid` counts the live valid-id prefix with
  `blessSelect[id] > 0` (invalid rows, quality 0 and duplicate ids are excluded),
  `ThresholdsCrossed` returns the fixed prefix and never fires above 150, and `PlanSignature`
  is `tactics:15,…` (never the empty string) or `disabled`.
- `js/bbee_tactics.js` (`@version 1`), installed by `ApJsBridge` after `bbee_bosses.js` in
  every `JsEnv`. It registers the `tactics` module, reads
  `ModelPlayer.Instance.dungeonInfo.record.blessSelect` (with a `DB.Player.BreedDungeon`
  fallback) against the live valid set (`BlessConf.All.filter(!invalid)`), and
  installs two idempotent return-preserving wrappers: `UpdateBlessRecord` (postfix re-read)
  and `UnlockBless` (bulk path adopted as the resulting count, never per tactic). The 1 Hz
  `tactics.state` call is the same read and the fallback. It is inert while `armed=false`.
- `Tactics/ApTacticsWatcher.cs` (1 Hz) pushes the frozen threshold list (`tactics.arm`),
  sends every crossed-but-unclaimed threshold through `slot_data.location_ids`, and adopts
  the prefix once on save load/reconnect. Dedupe is the per-save claim set plus the AP
  client's checked/pending sets; a disconnected count stays unclaimed and is sent on the
  next connected poll. There is no actor key and no per-tactic location.
- F1/startup prints `tactics=…` (armed/patched/parts, thresholds, valid/collected/crossed,
  save/updateSeen/bulkSeen/source, sent, errors, last action/error). A count change logs
  `tactics count collected=… valid=… crossed=[…] source=…`.
- Tests: `dotnet test` **279 passed** (10 new catalog/policy cases: 10 thresholds, stable
  keys, key format, invalid/quality-0 exclusion, duplicate ids, repeated quality, 14/15/50/
  51/60/121/134/135 boundaries, 150 cap above 150, non-empty signature). Debug/Release 0
  warnings / 0 errors; `node --check js/bbee_tactics.js` and a Node mock harness pass
  (14→15, invalid/quality-0 rows, repeated quality, 50/51/60, bulk `UnlockBless`, 151 cap,
  DB fallback, disarmed inert).
- Docs: [`docs/reference/84-tactics.md`](docs/reference/84-tactics.md), `js/README.md`.
- Local test setup: no world change, so the existing room **`56172994536772365663`** can be
  reused. The Release DLL + `js/` (including `bbee_tactics.js`) were copied to
  `BepInEx/plugins/BbEeArchipelagoMod/`; a game restart is required before the pass.
  For a quick non-AP-save pass, vanilla `Save/1` was copied to the AP namespace’s free
  **slot 4** (`Ap/56172994536772365663/Save/4`); existing slots 1–3 and the sidecar were
  backed up locally before the copy. The item
  ledger enters `AdoptionRequired` (#90 not implemented), which is expected; the tactics
  watcher now gates only on AP mode + a loaded save, so it still adopts/sends from the
  copied save. Cleanup completed: `Save/4`, `Save/Backup/4`, `Backup/4` and `ColdBackup/4`
  were removed and `PlayerData` was restored from the backup; the namespace now matches the
  pre-test backup.
- **In-game pass (2026-11-28, slot 4 copied from vanilla slot 1):** `save loaded
  isNew=False slot=4`, `tactics armed thresholds=[15,30,45,60,75,90,105,120,135,150]`,
  `tactics count collected=73 valid=297 crossed=[15,30,45,60] source=poll`, `sent 4 tactics
  threshold location(s) up to count=73`. The server console received
  `Tactics Collected — 15/30/45/60` once each. A save reload re-armed the module and
  re-read `collected=73` but logged **no** `sent` line and the server received no second
  batch; the item-ledger adoption warning is expected and did not block the checks.
  `updateSeen=False` confirms the poll/adoption path, not the wrapper.
- Runtime checks remaining (unit/harness-covered, not exercised in-game): a new tactic
  crossing the next threshold via `UpdateBlessRecord`, bulk `UnlockBless`, 150+ cap,
  invalid/quality-0 keys. The live 297-row valid set and reload dedupe are confirmed.

## Previously — issue [#82](https://github.com/Magelon-png/BBEeArchipelagoMod/issues/82) — boss location watcher: IMPLEMENTED; unit-tested and built; in-game pass complete for the owner-validated scope (zone-1 Watcher + Sweeper, per-character dedupe and restore adoption; shared zone-5/6 and Co-op deferred, 2026-11-28).

- `Bosses/ApBossCatalog.cs` freezes the contract: the 3 shared bosses
  (`503301` Susanoo, `503601` Take-Mikazuchi, `503401` Izanami), the 8 zone 1–4 bosses
  (Watcher `350601` / Sweeper `355202`; Sand Serpent `353101` / Tree of Origin `353001`;
  Defiling Eye `351601` / Arakune `352101`; Nan-Fire Bite `356801` / Oread `356201`),
  their zones, the 17 actors and the 139 canonical keys. The world already shipped every
  numeric id, so no world/catalog regeneration is needed. `HandledLocationKeys` advertises
  all 139 keys to #73 drift.
- `Bosses/ApBossPolicy.cs` (pure): a shared boss resolves for any actor in a
  `Boss`/`FinalBoss` room; a zone boss resolves only in a `Boss` room whose phase equals
  the boss's own zone. Reki/Nine/other phase bosses resolve to `None`, and a wrong-phase
  zone boss (for example Sweeper in phase 4) never emits. `PlanSignature` is
  `bosses:shared=…;zone=…` (never the empty string) or `disabled`.
- `js/bbee_bosses.js` (`@version 1`), installed by `ApJsBridge` after `bbee_zones.js` in
  every `JsEnv`. It registers the `bosses` module, installs two observe-only wrappers
  (`BattleBreedRun.prototype.RequestFinishStageData`,
  `BattleBreedRunUtil.RequestSelectBlessReward`), scans the current phase's finished
  `Boss`/`FinalBoss` rooms, resolves `BossId` through `SceneStageBase.Get(rawStageIdx)` and
  `RelatedSceneName`, and pushes one `Boss` event per canonical key. The 1 Hz `bosses.state`
  call runs the same scan (fallback/adoption). It never changes a return value and is inert
  while `armed=false`. The optional `ModelPlayer.prototype.UpdateDungeonBossRecord` wrapper
  is logging only.
- `Bosses/ApBossesWatcher.cs` (1 Hz) pushes the frozen whitelists (`bosses.arm`),
  re-validates every event through the catalog, resolves the key through
  `slot_data.location_ids`, and queues `CheckLocation`. It dedupes on the canonical key
  (session claim + AP checked/pending) and re-sends the module's completion list when the
  outbox is stranded or a restored run already has a finished boss room. The save's global
  `bossRecordMap`/`dungeonBossRecordMap` are never an adoption source.
- Co-op/Team and every non-Breed mode are excluded by `BattleBreedRun.SilentInstance` plus
  the `BattleBreed` battle dispatch key. A second character killing the same shared boss
  gets its own zone-boss key but does not repeat the shared key.
- F1/startup prints `bosses=…` (armed/patched/parts, the pushed whitelists, live run facts,
  emitted/completed/sent, last action/error). Every emitted event and queued check logs
  actor, dungeon, phase, maxPhase, stageIdx, BossId, family, roomType, mode/ difficulty,
  finished and source.
- Tests: `dotnet test` **269 passed** (11 new catalog/policy cases: 3+8 ids, 139 unique
  keys, zone layout, shared-any-actor, zone-own-phase, per-character keys, ordinary bosses
  never shared, invalid facts, key format, family, signature). Debug/Release 0 warnings /
  0 errors; `node --check js/bbee_bosses.js` and a Node mock harness pass (Watcher/Sweeper,
  Susanoo/Take-Mikazuchi/Izanami on both seams, shared dedupe, wrong-phase/unknown
  exclusion, Co-op exclusion, restore adoption, disarm, logging-only cross-check).
- Docs: [`docs/reference/82-boss-location-watcher.md`](docs/reference/82-boss-location-watcher.md),
  `js/README.md`, discovery 08/24 references.
- Local test setup: no world change, so the existing room
  **`56172994536772365663`** (243 items, 360 locations including the 139 boss locations)
  can be reused. The Release DLL + `js/` (including `bbee_bosses.js`) were copied to
  `BepInEx/plugins/BbEeArchipelagoMod/`; the game was restarted for the pass.
- **In-game pass (2026-11-28, room `56172994536772365663`): complete for the validated
  scope.**
  - Zone-1 Watcher (`bbee_<A>_zoneboss_350601`) and Sweeper
    (`bbee_<A>_zoneboss_355202`) each queued once with the per-character key.
  - Per-character dedupe across characters validated: the same zone-1 boss on a second
    character queued its own `bbee_<B>_zoneboss_<BossId>` key and did not repeat the
    first character's key. The shared-key repeat sub-check was not exercised because the
    shared bosses are deferred.
  - Restore adoption validated: a finished boss room was re-scanned after a reload/
    reconnect, adopted once (`source=…:poll`) and did not duplicate on the server.
- **Deferred by the owner for this issue (not failures):** the shared zone-5/6 bosses
  (Master phase-5 Susanoo, Expert phase-6 Take-Mikazuchi/Izanami), the ordinary-phase-boss
  negative checks and the Co-op/Team exclusion. They remain in the #82 acceptance
  checklist for a later pass.
- Next: in-game #77 pass; #86 restart duplicate check; #83–#85 clear/victory/DeathLink;
  #90 ledger adoption; #108 V1.1 heat lock.

## Previously — issue [#80](https://github.com/Magelon-png/BBEeArchipelagoMod/issues/80) — buffered filler items: IMPLEMENTED; in-game pass complete (2026-11-28).

- World/catalog: `docs/data/23-item_catalog.csv` adds `6205003`/`bbee_item_filler_ap`
  (`Filler: AP`, weight 14) and `6205004`/`bbee_item_filler_frag`
  (`Filler: Fragmented Mind`, weight 14); `6205001` is now **200 EP** and `6205002` is
  **+1 Repair Kit** (a usable run healing flask). The catalog is **243** definitions and
  `worlds/bbee/data.py` was regenerated; `FILLER_ITEM_KEYS` has all four keys.
  `get_filler_item_name` stays Exchange Points. `catalog_version` stays **1** (owner
  decision: append-only, old seeds remain valid; the exception is documented in
  `docs/reference/63-slot-data.md`).
- `js/bbee_filler.js` (new, `@version 3`), installed by `ApJsBridge` after
  `bbee_traps.js`. It registers the `filler` module and patches two idempotent hooks,
  inert while `armed=false`:
  - the 1 Hz `filler.apply` tick, while an individual Breed run is active: EP is granted
    immediately through `ModelBreedDungeon.Instance.addResource(Coin, …)` (client map +
    `DB.Battle.ResNumChange` synced), and one Repair Kit refills a used flask on the live
    player (`Attr.SetHealthFlaskUseCount(use-1)`). The HUD max is `MaxHealthFlask` /
    `HealthFlaskCount`; `HealthFlaskCountMax` is only the absolute attr clamp. A kit
    queued while the flasks are full is released on the first tick after a flask is used.
  - `BattleBreed.prototype.breedSelfPlayerLoad` **prefix**: for kits queued before the
    room, refills a used flask (or, as a fallback, adds capacity) on the client + server
    **fesActor** so the native player load creates the room with the kit. It never calls
    `Attr.SetHP`.
  - `BattleBreed.prototype.breedStageInit` **postfix**: EP boundary fallback through the
    run's own `ModelBreedDungeon.Instance.addResource(Coin, …)`.
  - AP/Frag are applied by the same tick only when the lobby battle is live and neither
    the preparation room nor a Breed run is active, through `ModelPlayer.AddResource`
    (`EResourceType.Currency` id 1 / `EResourceType.ConsciousCrystalFrag`) +
    `RC.UpdateChanges`.
  - the room hooks commit with the `FillerState` event; the tick returns its `consumed`
    list to the watcher. The C# ledger removes only reported stream indexes, so
    duplicate/stale reports are no-ops.
- `Fillers/ApFillerPolicy.cs` (pure): amounts (`ep` 200, `ap` 10000, `frag` 2) plus the
  boundary table (`runTick` = EP + one repair kit while flasks are not full; `runLoad` =
  the pre-room kit; `stageInit` = EP fallback; `meta` = AP/frag in the lobby),
  overflow-safe totals and unknown-kind dropping.
  `Fillers/ApFillerStateUpdate.cs` parses the consumed list.
  `Fillers/ApFillerItemHandler.cs` validates the four kinds.
  `Fillers/ApFillerBridge.cs`/`ApFillerWatcher.cs` push `filler.arm`, call
  `filler.apply` and expose the F1 `fillers=… flask=n/m …` row.
- Ledger (#74): `fillerBalances` gains `ap`/`frag`; all four balances are derived from
  `bufferedFillers` on every change and on load. `ApItemApplier.ApplyFillerState` removes
  the reported receipts and marks the ledger dirty for the normal `items.commit` boundary.
  The run-end seams never clear the buffer.
- UI: `panel.filler_value` and `SetFillerBuffer` show
  `Exchange Points (EP) | Repair Kits | AP | Fragmented Mind`.
- In-game pass (2026-11-28, room `56172994536772365663`, fresh save):
  - **Lobby AP (test 1) validated.** `Filler: AP` was applied exactly once:
    `applied index=1 item=6205003 … handler=filler:kind`, `fillers=1
    filler=ep0/heal0/ap1/frag0`, `[AP:Fillers] consumed 1 filler receipt(s) (ap at
    lobby) pending=0`, F1 `fillers=… lobby=True applied=ap1`, and the mind screen gained
    the expected 10000 AP. After a reload, `ledger read … fillers=0 filler=ep0/heal0/ap0/
    frag0` + `replay skipped cursor=2/2` with no second consumption (no duplicate AP).
  - **Lobby Fragmented Mind (test 2) validated.** `applied index=5 item=6205004 …`,
    ledger `fillers=1 filler=ep0/heal0/ap0/frag1` → `consumed 1 filler receipt(s) (frag at
    lobby) pending=0` → `fillers=0`; F1 `applied=…frag1`; no errors.
  - **EP at the room start (test 3) validated.** `applied index=6 item=6205001 …`,
    `filler=ep1`, then in the room `class=BattleBreed pending=0 applied=ep1` and
    `consumed 1 filler receipt(s) … pending=0 ep=0` → `fillers=0`. (The action text was
    misleading — it said HP-full even though only EP was queued; corrected in the policy.)
  - **Reload / replay (tests 5–6) validated.** Mid-run AP+Frag stayed at
    `pending=2[15:ap,16:frag]` (`applied=…ap0/frag0`) through the results and the run end,
    then `consumed 2 filler receipt(s) (ap at lobby; frag at lobby)` only after
    `SceneLobby`. EP+Repair sent in the lobby survived a save reload
    (`ledger read … fillers=2 filler=ep1/heal1`), the reconnect logged
    `replay skipped cursor=19/19` with no re-buffer, EP applied once at the room start
    (`pending=1` left the kit), and the queued kit was released after using a flask
    (`repair kit at run tick`, `pending=0`). No errors.
  - **In-game pass complete.** Lobby AP (+10000), lobby Fragmented Mind (+2), EP at the
    room start and mid-run tick (+200), Repair Kit as a healing flask (room load, tick,
    queued release, HUD max/capacity), mid-run AP/Frag buffering to the lobby, run-end
    persistence and reload/replay exactly-once are all validated.
- Tests: `dotnet test` **258 passed** (EP summing, repair-kit room-load/run-tick/full/release/
  unavailable, lobby-only AP/frag, run/mode/finished gates, amounts, overflow, state
  parsing and handler validation). World tests **148 passed**; the 18-generation matrix
  passes with 0 unreachable locations. Debug/Release 0 warnings / 0 errors;
  `node --check js/bbee_filler.js` and a Node mock harness pass (run tick, room load,
  lobby, prep, full/used flasks, flask release, finished run, team mode, disarmed, EP).
- Docs: [`docs/reference/80-buffered-filler.md`](docs/reference/80-buffered-filler.md)
  (implemented contract), `docs/reference/53/63/74`, discovery 23 §7, `js/README.md`,
  `LEXICON.md`, `docs/data/23-item_catalog.csv`.
- Local test setup: `dist/bbee.apworld` built from the 243-item catalog; room
  **`56172994536772365663`** (input seed 20261129, slot `BBEETest`, 3 DLC
  Rachel/Hazama/Bullet) generated to `build/test-world-80/multidata.archipelago`; the
  Docker room was recreated on it (`ws://127.0.0.1:38281`, healthy) and the multidata
  dump confirms 243 items with all four filler names. The Release DLL + `js/` (including
  `bbee_filler.js` version 3) were copied to `BepInEx/plugins/BbEeArchipelagoMod/` after
  the Repair Kit correction. A game restart is required. The old #79 room
  (`94346551831541302589`) is still accepted by the mod (legacy 241-item map) but its
  item pool has no `Filler: AP` / `Fragmented Mind`.
- Next: in-game #77 pass; #86 restart duplicate check; #82 remaining families;
  #83–#85 clear/victory/DeathLink; #90 ledger adoption; #108 V1.1 heat lock.

## Previously — issue [#79](https://github.com/Magelon-png/BBEeArchipelagoMod/issues/79) — traps: IMPLEMENTED; unit-tested and built; in-game pass validated (2026-11-28). The full-run-win check is delegated to [#83](https://github.com/Magelon-png/BBEeArchipelagoMod/issues/83).

- `js/bbee_traps.js` (new, `@version 1`), installed by `ApJsBridge` after
  `bbee_zones.js`. It registers the `traps` module and installs four idempotent
  wrappers, all inert while `armed=false`:
  - `ModelBreedDungeon.prototype.UpdateBuffInfo` post-original (room-finish path, before
    `BuildFinishRes`): count the room once per `(phaseIndex, stageIndex)`, expire short
    and zone traps, then inject every queued pool-1 debuff in stream order (no
    count/severity cap; duplicates reroll or stay queued);
  - `BattleBreed.prototype.breedStageInit` prefix + postfix: expire a zone trap before
    the native `applySanBuffs()` (no next-zone leak) and emit the applied/expired
    `TrapApplied` events at room start;
  - `ModelBreedDungeon.prototype.clear` and static `BattleBreedRun.Quit`: clear active
    traps and the room counter, keep pending receipts for the next run.
- `Data/traps.json` is now the tier-aware catalog: 15 pool-1 debuffs with `severity`,
  `tiers`, `message` (`{duration}`) and one `san_debuff` `buffId`. `Traps/ApTrapCatalog.cs`
  parses the embedded/override file and skips invalid entries; `ApTrapCatalogRuntime`
  loads it once. The JS validates each entry against live
  `Xlsx.BreedDungeonSanBuffLevelConf` (`buffId, level=1`) and
  `TriggerName_`/`TriggerDesc_`, using `conf.All` so a miss never triggers the table's
  error log.
- Ledger (#74): `pendingTraps`/`activeTraps` gain `buffId`, `expiresAt`, `severity`,
  `display`; `RoomCounter` + `TrapRoomKey` make room-finish counting idempotent.
  `Items/ApItemApplier.ApplyTrapState` removes only consumed pending indexes, replaces
  the AP-owned active list and marks the ledger dirty for the normal `ManualSave`
  boundary. `Traps/ApTrapItemHandler.cs` validates the tier; `ApTrapStateUpdate.cs` is
  the pure delta parser.
- Rule table (`Traps/ApTrapPolicy.cs`, pure): short = 5 room finishes, zone = until the
  phase changes, run = until `runEnd`; no active-count or severity cap, so all queued
  receipts may apply in the same room in stream order; zone/run cannot pick S3;
  a duplicate `buffId` is rerolled to a fresh debuff (or the receipt stays queued when
  all usable debuffs are active); model debuffs not AP-owned are never adopted or
  removed.
- `Traps/ApTrapsBridge.cs` + `ApTrapsWatcher.cs`: 1 Hz plan push (`traps.arm`) with the
  catalog, pending/active state and room counter; `Traps/ApTrapPolicyBridge` exposes
  optional synchronous `TrapPolicy`/`TrapCommit` bridge entries. The JS keeps a local
  mirror and falls back to a `TrapState` event (drained on the main thread before the UI)
  when the injected bridge is unreachable, matching the #75 environment finding.
- UI: trap receipts publish `TrapQueued`; the JS emits `TrapApplied` with the catalog
  message and expired flag, so the native toast/log/F1 trap list work without new UI
  strings.
- Tests: `dotnet test` **236 passed** (15 new catalog/policy/delta cases: 15-entry
  catalog, invalid-entry skipping, short 5-room expiry, zone no-leak expiry, run
  persistence/clear, zone/run S3 exclusion, multiple same-room application without a
  count/severity cap, duplicate reroll and all-active safeguard, foreign buff safety,
  finished/non-Breed gates, empty-plan signature). Debug/Release 0
  warnings / 0 errors; `node --check js/bbee_traps.js` passes (node:22 Docker).
- Diagnostics: `Diagnostics/RoomFinishProbe` (F6, default off), exposed through
  `zones.finishRoom`; it calls the vanilla `BattleBreedRun.FinishStage()` to recover a
  room that did not complete. The pass also fixed a transient
  `bootstrap.diagnostics` `QuestData.FinishedList` null error and a post-win
  `RedPointData.UpdateConscious` missing-task error; the latter is delegated to #83.
- In-game pass (2026-11-28): lobby buffering; multiple traps in one room; no
  count/severity cap (`active=4`, later `active=13`); duplicate reroll and all-active
  safeguard (20 receipts consumed, pending drained as traps expired); short expiry after
  5 rooms; zone expiry at the phase change; run persistence across phases and run-end
  clear; reconnect restore (`traps=0/1 roomCounter=16`, replay skipped); zone-clear and
  shop removal reconciliation; no duplicate model `buffId`; no Xlsx/localization errors.
  F1 reports `valid:13/invalid:1/disabled:1` (`chance_high_hp` skipped,
  `intermittent_butterflies` disabled for the room-completion soft-lock; later re-enabled
  on 2026-12-13 when the soft-lock was traced to the vanilla fast-clear bug).
- Docs: [`docs/reference/79-traps.md`](docs/reference/79-traps.md), `js/README.md`,
  [`docs/reference/69-plugin-foundation.md`](docs/reference/69-plugin-foundation.md).
- Next: in-game #77 pass; #86 restart duplicate check; #82/#80 remaining families;
  #83–#85 clear/victory/DeathLink (full-run win check delegated to #83); #90 ledger
  adoption; #108 V1.1 heat lock.

## Previously — issues [#81](https://github.com/Magelon-png/BBEeArchipelagoMod/issues/81) and [#78](https://github.com/Magelon-png/BBEeArchipelagoMod/issues/78) — zone location watcher and zone access gate: IMPLEMENTED; in-game pass validated for the locked zone-1 transition and the Zone 2 Access entry (2026-11-27).

- `js/bbee_zones.js` (new, `@version 1`), installed by `ApJsBridge` after
  `bbee_potential.js`. It registers the `zones` module and installs five idempotent
  wrappers, all inert while `armed=false`:
  - **#81 observer** (observe-only, return values unchanged):
    `BattleBreedRun.prototype.RequestFinishStageData` (after resolve),
    `BattleBreedRunUtil.RequestSelectBlessReward` (after resolve, where `finished` flips
    for reward phases), `BattleBreedRunUtil.RequestEnterNextPhase` (previous phase
    snapshotted before the call because the response scrubs it), `FinishPhase` (backstop)
    and the 1 Hz `zones.state` poll. The emit function sends one `Zone` completion event
    per `(actorId, phaseIndex)` with `theme`, `dungeonId`, `maxPhase` and `source`.
    Individual Breed only (`BattleBreedRun.SilentInstance` + live
    `BattleClassName === "BattleBreed"`); Co-op/Team are excluded. Restoring an
    already-finished phase emits once (adoption); the AP client/server checked set absorbs
    reconnect/reload duplicates.
  - **#78 gate**: `FinishPhase` and `RequestEnterNextPhase` emit the finished zone's check
    first, then send a forced-loss `Zone` event and call `BattleBreedRun.Quit(LoseQuit)`
    instead of creating/loading the next phase. `breedStageInit` forces the same loss when
    a restored current zone (`>= 2`) has no item. Zone 1 is free; the run's final phase is
    a vanilla clear, so a Normal run ends at zone 4 without Zone 5 Access. One loss per run
    (run sequence marker); no `dungeon.finished`, no victory, no DeathLink signal, no save
    write.
- `Zones/ApZoneCatalog.cs`: the frozen 102 V1 keys (17 actors × zones 1–6) for #73 drift
  and the key format. `ApZonePolicy.cs` (pure): zone 1 free,
  `Allow/Clear/Locked` transition table, restore rule, canonical set and `zones:…` arm
  signature (empty enabled set is real, not `""`). `ApZoneAccessItemHandler.cs` validates
  zones 2–6 and lets #74 advance the ledger. `ApZonesBridge.cs` wraps
  `zones.arm`/`zones.state`. `ApZonesWatcher.cs` (1 Hz) pushes the ledger set, sends zone
  checks on the drained `Zone` event and re-sends the module completion list as the
  fallback. `ApItemApplier.ZoneAccess` exposes the set.
- `Runtime/ApRuntimeHost.cs` forwards drained `Zone` events to
  `ApZonesWatcher.HandleEvent` **before** the UI consumer, so the finished-zone check is
  queued before the forced loss. `UI/ApUiEvents.cs` renders the forced-loss event with the
  prepared `ShowZoneLocked` / `toast.zone_locked` string; completion events are already
  reported by `LocationChecked`.
- Diagnostics-only **God mode** re-added for this pass: `Diagnostics/BreedGodMode.cs`,
  config `Diagnostics/GodMode` (default false), `GodModeKey` (F8),
  `GodModeDamageMultiplier` (5), kill switch
  `BepInEx/config/BbEeArchipelagoMod/godmode.off`, F1 `godmode=…` row. It uses the real
  `ChangeShieldBy(Fp delta, out Fp changeResult_out)` signature (the old doc showed a
  single-argument shape) and `PlayerObjType.MainHero`/`IsMonster`, Breed-only.
- Diagnostics-only **zone repair probe** (`Zones/ApZoneRepairProbe.cs`,
  `Diagnostics/ZoneRepairProbe` default off, `ZoneRepairProbeKey` F7,
  `ZoneRepairZone` 0 = highest): removes one zone from the live ledger and lets the next
  applier tick commit it, so a run can be restored in a zone whose item is gone. Do not
  enable together with `ClobberProbe` (also F7).
- Tests: `dotnet test` **220 passed** (15 new catalog/policy/handler cases: zone 1 free,
  Normal/Master/Extreme boundaries, sequence, restore, normalization/signature, handler
  validation). Debug/Release 0 warnings / 0 errors; `node --check js/bbee_zones.js` and a
  Node mock harness pass (locked/unlocked transitions, Normal/Master clear, restore,
  enter-phase return value, same-run dedupe, disarmed, Co-op/Team exclusion).
- Docs: [`docs/reference/81-zone-watcher.md`](docs/reference/81-zone-watcher.md),
  [`docs/reference/78-zone-access-gate.md`](docs/reference/78-zone-access-gate.md),
  [`docs/reference/god-mode.md`](docs/reference/god-mode.md) §11, `js/README.md`.
- Local test setup: Release build copied to `BepInEx/plugins/BbEeArchipelagoMod/`
  (DLL + `js/bbee_zones.js`); `BepInEx/config/BbEeArchipelagoMod.cfg` has
  `Diagnostics/GodMode=true` and `Diagnostics/ZoneRepairProbe=false` (F7; default off in the
  mod). Room `94346551831541302589` on `ws://127.0.0.1:38281`, slot `BBEETest`, 3 DLC,
  `difficulty_model: normal`; no world change, so the room/multidata were not regenerated.
  A game restart is required for config/JS changes.
- **In-game pass (2026-11-27):**
  - Master run with only Zone 5 Access (a `Zone 5 Access` send, not Zone 2): finishing
    zone 1 logged `zone check queued actor=100201 phase=1 location=6300007 source=reward`,
    `zones armed unlocked=[5]`, the native `Zone 2 locked - find Zone 2 Access` toast, and
    a forced loss (`forced=1 lastZone=2 lastFrom=1 lastSource=finishPhase`). No zone-2
    room, no clear. This is the expected acceptance for a missing item.
  - After a **test-room restart**, the save ledger (cursor 7) was ahead of the new
    `--disable_save` server stream (1–2 items) and the applier correctly blocked
    (`BLOCK_AHEAD`/`BLOCKED`). A `Zone 2 Access` sent in that state toasted but was not
    applied; this is #74 anti-rewind behaviour, not a gate defect. A fresh save slot
    (cursor 0) resolved it.
  - Fresh save + `Zone 2 Access`: F1 `zones=[2,5]`, `ledger … z2`; finishing zone 1
    entered zone 2 normally (`zones run … phase:2`, no forced loss). Zone 1 was checked
    once (`sent=1`). God mode was active (`blockedHpLoss=17 scaledHpLoss=390`).
  - **Log-error fix:** the 1 Hz poll touched `BattleBreedRun.Instance`, whose getter
    `console.assert`s and logged `BattleBreedRun not initialize. Call CreateBattleBreed()
    firts.` every second in the lobby. The poll now reads `SilentInstance` only (null
    outside a run); the Node harness covers the no-run poll.
  - Deferred by the owner: zones 3–6 and the restore probe. They are not known failures.
    The two restore tests (**R1** #81 adoption, **R2** #78 gate) are tracked in
    [#83](https://github.com/Magelon-png/BBEeArchipelagoMod/issues/83) as “Deferred restore
    tests”, because they share the clear/restore flow.
- Next: in-game #77 pass; #86 restart duplicate check;
  #82/#79/#80 remaining families; #83–#85 clear/victory/DeathLink (must ignore the #78
  forced loss); #90 ledger adoption; #108 V1.1 heat lock.

## Previously — issue [#76](https://github.com/Magelon-png/BBEeArchipelagoMod/issues/76) — potential line gating: IMPLEMENTED; unit-tested and built; in-game pass validated for the zero-line and positive line-offer paths (no Jin line → no potential room; one Jin line → a single correct line-2 card, no damage filler).

- `js/bbee_potential.js` (new, `@version 1`), installed by `ApJsBridge` after
  `bbee_mind.js`. It registers the `potential` module and patches:
  - `OrderPotentialRandomGenerator.prototype.RandomAllOrderPotential`: swaps
    `XlsxUtils.ActorPotentialPool[actorId]` with the rows whose `orderId` includes an
    unlocked line, calls the vanilla sampler (so preferred/fallback/`preLabels` survive)
    and restores the pool in `finally`;
  - `fillDamagePotential`: the order-99 damage filler is allowed only when its own line is
    unlocked. The V1 world has no order-99 items, so it never leaks in an AP run;
  - `ModelBreedDungeon.CanPotentialRandom` / `refreshPotentialReward`: set a scope flag
    around the call, so only Breed (and co-op/team Breed, which use the same model) is
    filtered. Dead Cell/Explore/PvP create their own generators and stay vanilla.
  The filter runs whenever armed, including with **zero** lines, so a fresh save produces
  no offer and the vanilla `CanPotentialRandom`/`refreshPotentialReward === false` path
  prevents Skill rooms/devices and an empty card window.
- Cross-line `preLabels`: arming a line transitively adds the lines of the `preLabels`
  potentials referenced by its rows (then vanilla in-run ordering still applies).
  Non-potential and cross-actor labels are treated as satisfied so those six rows are not
  dead. The closure is recomputed after `Gen/Xlsx` loads.
- `Potential/ApPotentialCatalog.cs`: the frozen 171 normal pairs from
  `docs/data/23-potential_items.csv` (order 99 excluded). `ApPotentialItemHandler`
  validates `actorId/orderId`, rejects order 99/unknown/zero pairs, and lets #74 advance
  the ledger; no game mutation or save write on receipt.
- `Potential/ApPotentialBridge.cs` + `ApPotentialWatcher.cs`: the 1 Hz watcher pushes the
  ledger line set (`potential.arm`), retries until the JS patches are installed, and caches
  `potential.state` for F1. `Items/ApItemApplier.PotentialLines` exposes the ledger set.
  There are no potential locations, so the watcher advertises no handled keys.
- Decisions: ICEY `6531` / Prisoner `6831` `init` rows stay unconditional (character
  identity, not an offer); the character-detail tree is untouched; `UpdatePotentialRecord`
  and `potentialSelectList` are never used as ownership (no line adoption from history).
- Docs: [`docs/reference/76-potential-gating.md`](docs/reference/76-potential-gating.md);
  discovery 11 §6.4 and discovery 23 §4.5 carry the #76 amendment (damage filler gated).
- Tests: `dotnet test` **205 passed** (9 catalog/policy/handler cases). Debug/Release 0 warnings /
  0 errors; `node --check js/bbee_potential.js` passes; a Node mock harness validates zero
  lines (no room/offer, damage blocked only inside Breed), one line (only that line, no
  damage leak), cross-line closure, non-potential `preLabels`, a hypothetical order-99
  line, duplicate lines and the disarmed vanilla path.
- New clean test room: room seed **`94346551831541302589`** (input seed 20261128), slot
  `BBEETest`, 3 DLC (Rachel/Hazama/Bullet), `difficulty_model: normal`, generated to
  `build/test-world-76/multidata.archipelago` with the current world. The Docker room was
  restarted on it; the old `47824030515460159428` save belongs to the previous seed and
  must not be reused.
- F1 `potential=…` also exposes `calls=breed:N/generator:M` and
  `lastCall=<actor>/filtered:<bool>` so a saved offer generated before arming is
  distinguishable from a missed wrapper. The closure label lookup now uses
  `BaseActorPotentialConf.All`, removing the `Xlsx` errors for the six non-potential
  `preLabels`.
- **Runtime defect (fixed 2026-11-27, clean room):** with **zero** unlocked lines the
  watcher never armed. `SyncPlan` built an empty-line signature as `""`, equal to its
  initial value, so `potential.arm` was skipped and the JS filter stayed inert; Jin was
  offered Universal Enhancements and Touga Hyoujin with no line items. The signature is
  now `lines:…` (or `disabled`) via pure `Potential/ApPotentialPolicy.cs`, and two tests
  cover the zero-line and ordered signatures (**205 passed**).
- **First in-game pass (2026-11-27, new seed `94346551831541302589`, Jin run):** the log
  shows `potential lines armed raw=0` and, after the first item, `raw=1`; the item was
  `bbee_item_potential_102801_10` (Λ-No.11- — Legacy Edge), not a Jin line. F1:
  `lines=raw:1/effective:2 closureExtra=1`, `calls=breed:8/generator:4`,
  `offers=4 empty=4`, `filtered=33`, `damageBlocks=2`, `leaked=False`. The first room did
  **not** propose a potential room, which is the expected #76 acceptance for a Jin run
  with no Jin line. The sampler wrapper ran and closed the pool; the one unlocked line
  belongs to another actor. The earlier `BattleChoosePotential` window in the same log is
  the persisted pre-fix offer from the resumed run.
- **Positive line-offer pass (same room, 2026-11-27):** after sending
  `bbee_item_potential_100201_2` (`Jin Kisaragi — Fubuki /Sekkajin`), F1 showed
  `lines=raw:2/effective:3 closureExtra=1`, `offer=[5400] orders=[2]`, `filtered=30`,
  `damageBlocks=3`, `offers=3 empty=0`, `leaked=False`, `calls=breed:3/generator:3`.
  A single card was proposed and it was row `5400` from Jin line 2; no damage filler and
  no other Jin line leaked. The single card is the vanilla `preLabels` sequence (the
  follow-ups require `5400`), not a layout/filter issue.
- **Runtime checks remaining:** refresh/shop/rest-room offers obey the filter; a direct
  `BreedDungeonGetReward` index cannot select a locked row; cross-line prerequisite
  reachable in a live offer; ICEY/Prisoner keeps its `init` row; a save history with old
  rows does not re-enable them; Dead Cell/Explore/PvP pools unchanged; duplicate line
  items no-op. F1 `potential=…` shows `lines=raw/effective`, `closureExtra`, `offer`,
  `orders`, `filtered`, `damage`, `leaked`, `damageBlocks` and
  `calls=breed/generator`/`lastCall`.
- Next: in-game #76 pass; in-game #77 pass; #86 restart duplicate check; #78–#80 remaining
  item families; #90 ledger adoption; #108 V1.1 heat lock.

## Previously — issue [#77](https://github.com/Magelon-png/BBEeArchipelagoMod/issues/77) — mind levels and mind crystals: IMPLEMENTED; unit-tested and built; in-game pass in progress (level cap validated 2026-11-28).

- `js/bbee_mind.js` (new, `@version 3`): installed by `ApJsBridge` after
  `bbee_difficulty.js`. It patches the `ModelPlayer` prototypes:
  - `GetConsciousLevelAttr`: returns the attrs for
    `min(consciousInfo.level, 5 × copies, 50)`; 0 copies returns no attrs;
  - `ModifyCrystalSlot`: rejects equipping a purchased crystal without its AP item
    (`AP item required to equip`) and a slot above the effective cap; the purchase itself
    stays visibly unlocked;
  - `GetConsciousCrystalEffects` / `GetConsciousCrystalScore`: skip unusable equipped
    crystals;
  - login/level-up/crystal-unlock seams refresh the state and clear slots that became
    unusable (`sanitizeSlots`). The raw save level is never rewritten.
  - Story/narrative/progression crystal tasks (`GetFromNpc`, `UnlockP0Mode`, plot/ending
    families) are set to `Finished` on arm/login and mirrored into
    `DB.Player.ConsciousTask`, so those crystals need currency only; combat/economy tasks
    remain. This is not applied to combat milestones.
  - A diagnostics-only `debugGrantCurrency` grants the live mind-level cost, every pool
    crystal's unlock cost, and every owned crystal's next upgrade cost through the vanilla
    `AddResource(Gm, …)` path.
- `Mind/ApMindPolicy.cs` (pure): effective `min(raw, 5 × copies, 50)` plus the independent
  raw-level milestone list 1..50; level and crystal keys. `Mind/ApMindCatalog.cs`: the frozen
  42 PC crystal ids and the 92 handled location keys. 9 new MSTest cases cover 0/1/2/10
  copies, raw 52, the raw/effective split, the 50 cap and the catalog/key shape.
- `Mind/ApMindItemHandlers.cs`: replaces the `MindUpgrade`/`MindCrystal` no-ops. The
  ledger owns the 0..10 copy counter and the crystal desired-state set; the handlers only
  validate and let #74 advance. A crystal outside the 42-id pool is `Reject`.
- `Mind/ApMindBridge.cs` + `ApMindWatcher.cs`: the 1 Hz watcher pushes the ledger
  copies/crystals (`mind.arm`/`mind.apply`), reads raw level/owned crystals, and sends the
  50 `bbee_mind_level_<n>` + 42 `bbee_mind_crystal_<id>` locations in order. It sends the
  **raw** prefix `1..min(raw, 50)` on save load/adoption; copies arriving later do not resend
  level checks (they only change the effective attrs/slots/effects). The AP client
  server-checked set absorbs reconnect/reload duplicates. `HandledLocationKeys` advertises
  all 92 keys to #73 drift. Pool/conf counts and outside-pool crystals are logged.
- `Mind/ApMindCurrencyProbe.cs`: diagnostics-only `Diagnostics/MindCurrencyProbe` (default
  off) on **F2** (`Diagnostics/MindCurrencyProbeKey`), amount
  `Diagnostics/MindCurrencyAmount` (default 10000). It grants the live mind-level cost,
  every pool crystal's unlock cost, and every owned crystal's next upgrade cost so a test
  save can exercise the mind/crystal economy. `ConsciousCrystalFrag` is only one possible
  **upgrade** cost, never a universal unlock or level currency. The local config is
  enabled; F2 works after the save is loaded and retries once the Conscious tables load.
- `Runtime/ApRuntimeHost.cs` / `ApDiagnostics.cs` / `ApJsBridge.cs` / csproj: register the
  handlers/watcher/probe, install `bbee_mind.js`, add the `mind=…` F1 row and the JS
  packaging check.
- **Runtime finding (2026-11-27):** the mind state showed
  `tables=conf:0/pool:0/level:0 poolId=2` even though the game UI was open. Root cause:
  `Gen/Xlsx` exports the table namespace as the named `Xlsx` export; `bbee_mind.js` was
  reading the module root, so every table was `undefined`. The module now resolves
  `Xlsx`/`default.Xlsx`; F2, the story-task prefill, pool checks and the one-time
  `crystal name id=… text=…` dump will populate after restart.
- **Crystal display names:** the runtime dump captured all 42 `ConsciousCrystal_<id>`
  strings (`Bloodthirst`, `Violent Impact`, … `Flow State`) and they are committed to
  `docs/data/23-mind_crystals.csv`, `23-item_catalog.csv` and
  `24-location_catalog.csv`; `worlds/bbee/data.py` and the `slot_data` fixtures were
  regenerated. The AP item names are the real names and the location names are
  `Mind Crystal — <name>`; the stable keys/numeric ids are unchanged.
- Local clean room: room seed **`47824030515460159428`** (input seed 20261127), slot
  `BBEETest`, 3 DLC (Rachel/Hazama/Bullet), `difficulty_model: normal`, generated from the
  current world with the localized names, raw-level mind logic and clean item queue. This
  replaces the previous `30762906530556089227` room; use a fresh AP save/room connection.
  `build/test-world-77` and the Docker room were refreshed.
- **F2** in the current build no longer requires `loginSeen`, retries `Apply` while the
  tables are empty, and logs the failure reason/table counts. It now also logs the live
  cost rows (`currency probe costs level:…/unlock:…/upgrade:…`) so the 2/3-fragment
  crystal upgrade cost is visible.
- **Mind-level checks (corrected 2026-11-27):** locations follow the **raw** level; the
  **effective** level is only what the game applies. A 0-copy save at raw 11 sends
  `bbee_mind_level_1..11` but applies no attrs/slots/effects. The watcher logs the raw and
  effective values together and logs every sent level/crystal batch. The world's mind-band
  regions now open at `Post First Run` instead of requiring a copy.
- **Crystal equip flow (feedback 2026-11-27):** purchasing a crystal keeps it visible as
  unlocked. The AP item only gates equipping: `GetDesc`/`GetDescWithNextLevel` show
  `AP item required to equip`, `OnEquipClick` refuses before the server call,
  `ModifyCrystalSlot` remains authoritative, and `sanitizeSlots` clears stale
  `slotCrystalMap`/`DB.ConsciousCrystal.equiped` state. Receiving the item restores the
  native description and makes the crystal equippable.
- **Slot-cap error fix:** the vanilla slot list unlocks from the raw level; it is now
  re-locked from the effective cap after `SetSelect`, the `ConsciousSlot` overview and
  `ConsciousLevelUp` slot strip are re-locked after their native refresh, and
  `OnEquipClick` refuses a raw-unlocked but cap-locked slot before the original mutates
  the local map/posts the request. This removes the `Crystal slot 1 needs effective mind level 5 (AP cap 0)` HTTP error
  when a high-raw/0-copy save tries to equip; the player gets a toast instead.
- **Upgrade currency:** `ConsciousCrystalFrag` is upgrade-only; level 2 costs **2** and
  level 3 costs **3** (maximum). F2 grants the live upgrade cost; it does not model the
  fragment as an AP item.
- **In-game pass (2026-11-28, room `56172994536772365663`): level cap validated.**
  Starting from `raw=1 copies=0`, the log showed the 0-copy warning (`effective=0 so
  attrs/slots/effects stay off`). After one `Progressive Mind Upgrade`:
  `mind armed copies=1`, then `sent 3 … up to raw=4 (effective=4, copies=1)`, `up to raw=5
  (effective=5)`, and `up to raw=6 (effective=5, copies=1)` — the raw level passed the cap
  while the effective level stayed at 5 and the level-6 check still fired. A second copy
  raised it to `raw=6 copies=2 effective=6` (F1 `sent=levels:5`). No mind errors.
- **Runtime checks remaining:** crystal unlocked without its item is unusable and the
  location still fires once; item then makes it usable; story-task crystal (`GetFromNpc`/
  “Night and Dawn”) needs currency only; combat-task crystal still needs its action; F2
  after login grants the live costs; reconnect/reload has no duplicate checks; slot >5
  locked with 1 copy; raw 52 / 10 copies cap; pool mismatch/outside-pool logs.
- The local `BbEeArchipelagoMod.cfg` still has `Diagnostics/MindCurrencyProbe=true`; a
  game restart is required for config changes.
- Reference: [`docs/reference/77-mind.md`](docs/reference/77-mind.md).
- Tests: `dotnet test` **196 passed**; world tests **148 passed**; a Node mock harness
  validates effective 3/5/10, raw milestones, missing-item description/equip rejection,
  slot-above-cap, effects/score skipping, the F2 grant and the vanilla inert path. Debug/Release 0 warnings / 0 errors;
  `node --check js/bbee_mind.js` passes.
- Next: in-game #77 pass; #86 restart duplicate check; #78/#79 remaining item
  families; **#80 filler scope now includes AP (`Currency_1`) and Fragmented Mind
  (`ConsciousCrystalFrag`)** — issue/docs updated, implementation pending;
  #90 ledger adoption; #108 V1.1 heat lock.

## Previously — issue [#87](https://github.com/Magelon-png/BBEeArchipelagoMod/issues/87) — Normal/Advanced/Extreme available from the start: IMPLEMENTED; unit-tested and built; in-game runtime validation pending (2026-11-27).
Scope correction: the first #87 implementation also forced heat and defaulted the mode to
Extreme; it reproduced the discovery-phase terminal preset-stuck defect. V1 now only
unlocks the three modes. The heat-based lock (max heat training, Advanced 50 budget,
Extreme full live preset, Extreme default, read-only menu) is a separate V1.1 issue,
[#108](https://github.com/Magelon-png/BBEeArchipelagoMod/issues/108).

- `js/bbee_difficulty.js` (`@version 2`): installed by `ApJsBridge` **after**
  `bbee_bootstrap.js` in the same wrapper/environment. It registers the `difficulty`
  module and post-fixes `GuideManager.prototype.GetStatusFromServer` (awaited,
  result/error unchanged). On login/new save and on the ensure pass it:
  - adds `Normal/Master/Expert` to `ModelPlayer.baseInfo.availableMode` when missing
    (idempotent; no-op when already present);
  - mirrors the complete list into `DB.Heat.AvailableMode` because the pedestal and
    `HeatChooseDifficulty` read the DB, not the model;
  - calls `ManualSave` only when one of the lists actually changed, retrying while
    `_isSaving`.
- Deliberately untouched: `heatRecord` (training level, punish/effect selections, Expert
  buffs), `CurBattleMode`, `HeatMenu`, `HeatNetWorkHandler`, `SaveCurHeat`,
  `SaveCurExpertHeat` and `SwitchBattleModeStatus`. The vanilla heat menu stays editable;
  an existing save's heat selection is not rewritten.
- `Difficulty/ApDifficultyBridge.cs` + `ApDifficultyService.cs`: main-thread pump pushes
  the AP plan before login, polls `difficulty.state` (1 Hz), logs changed diagnostics, and
  runs the post-login ensure pass once per save/plan/mode-list key. The snapshot is
  mode-only (`availableModes`, `dbAvailableModes`, `missingModel`, `missingDb`, read-only
  `mode`/`maxPhase`/`heatLevel`, counters).
- `Runtime/ApJsBridge.cs` / `ApRuntimeHost.cs` / `ApDiagnostics.cs`: difficulty script
  load/install slot, service init/reset/tick/shutdown and the F1/startup `difficulty=…`
  row. `ApJsBridgeResult.DifficultyPolicy` and the heat-policy tests were removed with the
  V1.1 scope.
- World: `difficulty_model` now has the single value `normal`; `native_heat` is
  retired and `forced_max` is reserved for V1.1. The `slot_data` validator and all
  fixtures/tests use `normal`. `world_version` is **1.1.0** (same major).
- Tests: `dotnet test` = **187 passed, 0 failed** (includes the retired `native_heat`
  rejection); world tests = **148 passed**; the 6-config generation matrix
  (`N=17/15/13 × full/minimal × normal`, 3 seeds each) = **18/18 ok**, 0 unreachable
  locations, hard assertions pass. Debug/Release 0 warnings / 0 errors;
  `node --check js/bbee_difficulty.js` passes (node:22 Docker). A Node mock harness
  confirms login adds `[1,2,4]` to both lists and leaves `heatRecord`/`CurBattleMode`
  unchanged.
- **Runtime checks remaining:** fresh AP save login shows
  `modes=[Normal,Master,Expert] dbModes=[Normal,Master,Expert]` in F1; the pedestal
  chooser shows all three unlocked; Normal/Advanced/Extreme runs use the save's own heat
  selection and their expected `maxPhase` (4/5/6); vanilla save `armed=False`; the heat
  menu is editable and does not keep a stale preset.
- Local room: the same seed `77736814537648744499` was regenerated as
  `build/test-world-87/multidata.archipelago` with `difficulty_model: normal` (the old
  `test-world-86` multidata still carries `forced_max` and is rejected by V1);
  `tools/apworld/docker/.env` now points at the new file. Restart the Docker room before
  testing.
- Reference: [`docs/reference/87-difficulty-lock.md`](docs/reference/87-difficulty-lock.md).
- V1.1 heat-lock follow-up: [#108](https://github.com/Magelon-png/BBEeArchipelagoMod/issues/108).
- Next: #86 restart duplicate check; #76–#80 register the remaining item families; #90
  owns ledger adoption; #108 owns the heat-based difficulty lock.

## Previously — issue [#86](https://github.com/Magelon-png/BBEeArchipelagoMod/issues/86) — tutorial skip, fully open lobby and pedestal: IMPLEMENTED; unit-tested and built; in-game runtime validation pending (2026-11-27).

- `js/bbee_bootstrap.js` (new, `@version 1`): installed by `ApJsBridge` **after**
  `bbee_characters.js` in the same wrapper/environment. It registers the `bootstrap` module
  and patches:
  - `GuideManager.prototype.GetStatusFromServer` (postfix, awaited, return/error
    unchanged). When armed it sets `loginSeen` and runs the bootstrap pass before
    `enterLobbyAct91Plot`;
  - tutorial skip only when `GetGuideProgByIndex("GuideNewbie") < 1`:
    `TaskUtil.CheckTask(All, FinishNewbieTutorial, 1)`, `U.SetPlayerData("NewbieTutorial",
    true)`, then `await SetAndSendGuideProg("GuideNewbie", 1)` (whole `CurProgs` map, never
    a partial post);
  - fully open lobby only on a fresh save (`normal_try_times == 0`, once per save load):
    main chain `[1,2,3,4,5,6,61,7,8]` and side quest `2000` created/forced to
    `EQuestState.Reward` **in order** with `needFinishPrompt=false`; dialogue `30000`
    unlocked/finished; `await QuestNetWorkHandler.GetQuests()`;
    `TsDataSaveManager.Instance.ManualSave()` (retried when `_isSaving`);
  - `GuideUtils.GetTotalBreedTimes` client-only wrapper `max(1, value)`; the real record is
    untouched and still reported by diagnostics;
  - `BattleLobbyLockSwitch.prototype.RefreshStage` postfix force-enables the
    `IModeSelect` interactable and `DecorationFloorPlat`;
  - `Normal`, `Master`, `Expert` added to `availableMode` when missing. #86 only makes them
    available in the model; #87 mirrors the complete list into `DB.Heat.AvailableMode`.
    Heat-based locking is V1.1 (#108);
  - `ModuleEnterPrepare.BreedPrepareEndRun` and `BreedPrepareStartRun` refuse to enter the
    prep room/start the run while no base actor is owned; the C# pump toasts the existing
    “waiting for Archipelago” character message once per increment;
  - late install: if `BattleJs.Instance.BattleClassName == "BattleTutorial"`, call
    `BattleTutorial.SkipTutorial()` (the lobby story write then waits for the next login;
    one restart may be needed and is documented).
  Every patch is gated by the live `armed` flag, so a vanilla save is inert.
- `Bootstrap/ApBootstrapPolicy.cs` (pure): compiled by the MSTest project. Decision order
  disabled → wait-for-save → late-tutorial → wait-for-login → tutorial → lobby →
  prep-blocked → ready. The JS calls it through `ApJsBridgeResult.BootstrapPolicy` and
  keeps a local fail-safe mirror for a Puerts marshalling failure.
- `Bootstrap/ApBootstrapBridge.cs` + `ApBootstrapService.cs`: main-thread pump pushes the
  AP plan (`bootstrap.arm`) before login, polls `bootstrap.state` (1 Hz), logs changed
  diagnostics (`GuideLockStatus`, available modes, heat level, owned actors, `stdTryTimes`,
  `elevator2fRequireTask`, quest 8, `GetTotalBreedTimes`, `Item 4001`, `NewbieTutorial`),
  runs `bootstrap.ensure` once per save/plan/diagnostic key and reports the prep block.
- `Runtime/ApJsBridge.cs` / `ApRuntimeHost.cs` / `ApDiagnostics.cs`: new bootstrap script
  load/install slot, `BootstrapPolicy` bridge entry, service init/reset/tick/shutdown and
  the F1/startup `bootstrap=…` row.
- Diagnostics-only surface (no new feature): `Bootstrap/ApBootstrapSnapshot` includes
  `patchParts` (`tutorial,pedestal,lobbyLock,prep`), `loginSeen`, `tutorialSkipped`,
  `lobbyApplied`, counters and the pre/post story facts, so a stuck save is explainable.
- Tests: `dotnet test` = **185 passed, 0 failed** (14 new bootstrap-policy cases: disabled,
  wait-for-save/login, tutorial+lobby, lobby-only, no-op restart, progressed save, prep guard,
  active tutorial battle precedence, malformed JSON). Debug build 0 warnings / 0 errors;
  `node --check js/bbee_bootstrap.js` passes (node:22 Docker).
- **First in-game pass (2026-11-27, existing 3-DLC room, fresh save slot 7):** `save
  loaded isNew=True slot=7`; `bootstrap state … login=True tutorial=done lobby=open
  guide=1 newbie=True owned=1 modes=[Normal,Master,Expert] lock=[] quest8=Reward
  totalRuns=0 item4001=0 saves=1`; `lastAction=tutorial+lobby skipped lobby modes saved`.
  No tutorial battle was observed. The C# `BootstrapPolicy` bridge was not reachable
  (`policyFallback=True`), so the local mirror ran (same as #75).
- **Diagnostic fix after the pass:** `lockStatus()` now returns neutral defaults until
  `loginSeen && saveLoaded`; the pre-login `GuideUtils.GetGuideLockStatus()` call was
  reading `DB.Quest.QuestData.FinishedList` before it existed and recording a false
  `bootstrap.diagnostics` error.
- **New-seed runtime pass (2026-11-27):** room seed `77736814537648744499` (input
  `8675309`, `Starting Character: Kokonoe`, 3 DLC packs, `ws://127.0.0.1:38281`).
  `login ok … seed=77736814537648744499`, namespace `Ap/77736814537648744499/` created,
  `connected … checked=0 missing=345`, `save loaded isNew=True slot=1`, ledger identity
  created `starting=102501`; `bootstrap state … login=True tutorial=done lobby=open
  guide=1 newbie=True owned=1 modes=[Normal,Master,Expert] lock=[] quest8=Reward
  totalRuns=0 item4001=0 saves=1 policyFallback=True errors=0 lastAction=tutorial+lobby
  skipped lobby modes saved lastError=none`. No `BattleTutorial` appeared; the
  diagnostic fix is confirmed (`errors=0`).
- **Runtime checks remaining (new seed):** restart the same save → no tutorial and no
  duplicate quest/dialogue write; vanilla save → `armed=False`; late install during the
  tutorial. The fresh-save acceptance items (lobby, locks, quests 8/2000, dialogue
  30000, modes/pedestal, starting actor, `Item 4001=0`) are confirmed by the state above.
- Local server: the new 3-DLC room `77736814537648744499` (slot `BBEETest`) on
  `ws://127.0.0.1:38281`; `tools/apworld/docker/.env` points at
  `build/test-world-86/multidata.archipelago`. The old `18976423399140763701` room is
  replaced for the clean pass; a fresh save in the new namespace is required (no old
  ledger).
- Reference: [`docs/reference/86-bootstrap.md`](docs/reference/86-bootstrap.md).
- Next: #87 (difficulty lock) shares the pedestal/mode state; #76–#80 register the
  remaining item families; #90 owns ledger adoption.

## Previously — issue [#75](https://github.com/Magelon-png/BBEeArchipelagoMod/issues/75) — character ownership firewall and starting-character grant: IMPLEMENTED; unit-tested and partially runtime-validated (2026-11-27).

- `js/bbee_characters.js` (new, `@version 1`): installed by `ApJsBridge` **after**
  `bbee_runtime.js` in the same wrapper/environment, so it shares `require` and the
  module registry. It registers the `characters` module and patches:
  - `ModelPlayer.AddResource`: drops every `BaseActor` grant unless the mod's allow flag
    is set and drops `Item 4001/4091/4092` from any source; `CostResource` and
    `CheckActor`'s revoke branch are untouched;
  - `HandleApiResourceConvert.post`: a conversion whose normal/state-limit result contains
    a `BaseActor` returns `PlayerResourceNotEnough` before cost and grant;
  - `HandleApiResourceConvertStatus.post`: character rows report `ok=false` (UI polish);
  - `ModelPlayer.Login` (postfix): currency cleanup, ledger read, policy decision, grant.
  Every patch is gated by a live `armed` flag, so a vanilla save (no slot) is untouched.
  Grants use `AddResource(Gm, BaseActor)` under the allow flag; the login seam drains the
  change pack (the login response carries it), the post-login/item paths apply
  `GetChangePack()` with `RC.UpdateChanges` so `DB.BaseActor` sees the actor.
- `Characters/ApCharacterStartPolicy.cs` (pure): one-grant-per-save decision table —
  disabled / identity mismatch / different actor / wait-for-archipelago / already-owned /
  not-entitled (DLC) / grant (repair when the ledger already committed to the actor).
  Target precedence is ledger actor then `slot_data.starting_character`; an offline ledger
  is the authority; nothing is fabricated without a ledger or plan.
- `Characters/ApCharacterPolicy.cs`: synchronous evaluator reached from JS via
  `ApJsBridgeResult.CharacterPolicy`; resolves the target, runs
  `ApDlcEntitlement.IsActorEntitled` (authoritative #73 re-check) and returns JSON. A
  missing bridge fails closed.
- `Characters/ApCharacterBridge.cs` + `ApCharacterService.cs`: main-thread pump pushes the
  session plan (`characters.arm`) before login, retries until the patches are installed,
  logs decision changes (`grant`/`repair`/`refuse-*`/`wait-for-archipelago`) and runs the
  post-login `ensureStarting` once per save/plan/owned-count (covers a session that
  connected after the save loaded, a restored pre-grant save, and a login before the
  patches existed). `loginSeen` is scoped to the runtime `LoadData` counter/slot.
- `Items/ApCharacterItemHandler.cs`: the #74 `Character` handler is no longer a no-op. It
  is ownership-idempotent against the live split pack (a restored save is repaired), never
  grants an uninstalled DLC actor (`Reject`; #73 already blocks the seed), and returns
  `Retry` when the JS module is unavailable so the cursor stays before the item.
- `Runtime/ApJsBridge.cs` / `ApRuntimeHost.cs` / `ApDiagnostics.cs`: the install chunk now
  runs feature files after the runtime and returns the runtime health payload; the host
  registers the handler, ticks the service and appends `characters=…` to F1/startup.
- Tests: the pure MSTest project compiles `ApCharacterStartPolicy`; 16 new cases cover the
  disabled/wait/grant/no-op/repair/refusal matrix, identity priority, plan-vs-ledger
  precedence and the owned-but-unentitled case. `dotnet test` = **171 passed, 0 failed**.
- Build: Debug/Release 0 warnings / 0 errors; `bbee_runtime.js` and `bbee_characters.js`
  pass `node --check` (`node:22` Docker); the csproj packaging check now requires
  `js/bbee_characters.js`.
- **Runtime evidence (2026-11-27, room `18976423399140763701`, 3-DLC, slot `BBEETest`):**
  a fresh slot 2 logged `starting character grant actor=102901`, `droppedActor=3`
  (installed DLC) and `droppedToken=2`; F1 showed `owned=1[102901]`. Server-console
  character items (Jin, Ragna, Noel, Taokaka, Hakumen, Platinum, Rachel) were applied,
  toasted and selectable without a restart; the ledger advanced to cursor 8 with
  `chars=7`. A
  duplicate Taokaka advanced the cursor but kept `chars=4` and granted nothing. A relaunch
  logged `replay skipped cursor=6/6` then `7/7`; F1 after Platinum showed
  `owned=7[...] decision=already-owned grants=1`. Rachel (`100401`, installed DLC) was
  then granted live at cursor 8 (`chars=7`). Naoto (`103101`, pack not installed) was
  refused with `character 103101 is not entitled … (Steam 4212180)`; the handler returned
  `Reject`, the ledger logged `BLOCK_REJECT` + `BLOCKED` at index 8 and the fatal dialog
  appeared. No substitute actor was granted. The item `probe[count=0 in=false
  own=false keys=…]` proves the pre-check is correct.
- **Runtime defect 1 (fixed):** the first live item in an empty-stream room lost its toast.
  Two layers were wrong: the applier treated `cursor == 0` as the login replay, and
  `ApClient._streamReplayOpen` stayed true because AP sends no packet for an empty
  stream, so the later live index-0 item was still flagged replay. The applier gate was
  removed, and the client now bounds the replay phase with a 3 s window from `Connected`/
  `Sync` (the client's flag remains the authority). Validated on fresh slot 5: Jin at
  index 0 produced `item toast queued` + `native toast …` and `item grant actor=100201`
  (`probe[count=0 …]`), cursor 0→1.
- **Runtime defect 2 (fixed):** real grants were logged as “already owned” because
  `grantItem` checked `owned` before `granted` (`writeGrant` returns both true on a
  successful grant). The grant always worked; the log/`grants` counter were wrong.
  `granted` is checked first now.
- **Runtime limitation (documented):** the injected `ApJsBridgeResult.Log` /
  `CharacterPolicy` path is not reachable from `bbee_characters.js` in this environment;
  the module uses the local decision mirror and the C# service reads state through
  `module.invoke`. The item `probe[…]` response keeps diagnostics visible. The #70 event
  path still works through the 1 Hz outbox fallback.
- **Runtime defect 3 (fixed):** after the room restart the client went `Blocked` with
  `A save is already loaded. The server seed can only be applied before play; restart the game to log in.`, and F9
  could not open the login menu because `ApSettingsScreen.CanOpen()` required
  `!GameGate.IsSaveLoaded`. The title can be reached without `UnloadData`, so:
  `TryApplyConnectedSeed` now accepts a reconnect to the **same** seed/Ready namespace
  even with a loaded save (only a seed/namespace change still requires an unloaded
  save), and `CanOpen` is title-only by scene/window rather than by the loaded flag.
- **Different starting actor refusal (2026-11-27):** the room's multidata was edited
  (same seed `189764…`, `starting_character` 102901→100201, actor pool swapped to keep the
  contract valid) and slot 5 reconnected. The client logged `slot_data … starting=100201`,
  the ledger `BLOCKED: the save ledger was created for starting character 102901, but this
  seed uses 100201`, the service `starting-character grant refused
  (refuse-different-character)`, and the fatal dialog appeared. No actor was granted. The
  room was restored afterwards.
- **Repair (2026-11-27):** the diagnostics-only `Diagnostics/CharacterRepairProbe` (F6,
  default off) removed the ledger's starting actor through the vanilla `CostResource`
  path. The ensure pass immediately re-granted it: `repair probe removed actor=102901
  (before=True after=False)`, `post-login grant actor=102901 repaired=True decision=repair`,
  F1 `owned=2[100201,102901] grants=1 repairs=1`. The probe is gated, diagnostics-only
  and was disabled in the local config after the test.
- **Runtime checks remaining:** none of the acceptance items. The last three were
  exercised on 2026-11-27:
  - **Hero-select conversion click:** with the diagnostics token probe
    (`Diagnostics/CharacterTokenProbe`, F5, default off) granting one `Item 4001`, three
    unlock clicks were blocked (`blockedConvert=3`, `owned=2`, `grants=0`). The block
    returns an empty success and patches `playUnlockAnimation` to suppress the animation
    and release the UI lock; no `TypeError`, no unhandled rejection and no softlock.
  - **Ledger-less offline save:** slot 6 with the server stopped logged
    `characters=… owned=0[] decision=wait-for-archipelago grants=0`,
    `ledger=state=WaitingForClient cursor=0/0`, `droppedToken=2`, and (forced) the
    “Waiting for Archipelago” toast. No character was fabricated. Starting the room made
    the client reconnect and `post-login grant actor=102901 repaired=True decision=repair`
    created the ledger at cursor 0 and granted the starting actor.
  - **Vanilla save:** clearing the slot disabled AP in-process
    (`save namespace disabled; relative paths use the vanilla tree`,
    `Archipelago mode disabled in-process`, `client=state=Disabled save=Disabled`,
    `mode=enabled:False armed:False`). The JS patches stay installed but `armed=False`, so
    the vanilla DLC auto-grants and unlocks work normally.
- The blocked-seed message is now two lines: `A save is already loaded.` +
  `The server seed can only be applied before play; restart the game to log in.`
  The login screen preserves the newline (`ApUiTheme.EscapeMultiline`) and its error
  label is two lines tall, so the full message is visible there instead of being
  truncated at “game”.
- `characters=…` now also polls the JS snapshot while AP is disabled, so F1 shows
  `armed=False` on a vanilla save.
- **Offline ledger evidence (slot 5, server stopped):** `client=state=Backoff … stream=0`,
  `ledger=state=WaitingForClient cursor=1/0 sets=c1`, F1
  `characters=armed=True patched=True login=True owned=2[100201,102901]
  decision=already-owned actor=102901 grants=0 repairs=0 droppedActor=3`. No grant, no
  “waiting for Archipelago” toast and no fabricated character: the login seam read the
  ledger and treated the intact save as a no-op. The installed DLC auto-grants were still
  dropped offline.
- **Room restart + same-seed reconnect (slot 5):** after the room was restarted, the
  client reconnected (`login ok generation=15`) with **no `Blocked` state**. The applier
  stayed in `WaitingForStream` because the room's item stream was empty; it does not treat
  an empty pre-replay stream as a shorter server stream (#74). The save's ledger is still
  at cursor 1, so sending a new item would make the stream index 0 mismatch the saved
  prefix hash (`BLOCK_HASH`); further item tests need a fresh slot. This confirms the
  F9/same-seed reconnect fix but not the ledger edge cases.
- Reference: [`docs/reference/75-character-firewall.md`](docs/reference/75-character-firewall.md).
- Local server: the Docker image now bakes in Archipelago 0.6.8 (build arg
  `AP_VERSION`), so `AP_PATH` is no longer mounted. The #75 pass uses the 3-DLC room
  `18976423399140763701` (slot `BBEETest`) on `ws://127.0.0.1:38281`; the container is
  healthy and the logs show `Loading embedded data package for game BlazBlue Entropy
  Effect` + `server listening on 0.0.0.0:38281`. `tools/apworld/docker/.env` is ignored
  because it holds machine-specific `APWORLD`/`MULTIDATA` paths.
- Next: #76–#80 register the remaining families; #90 owns ledger adoption.

## Previously — issues [#101](https://github.com/Magelon-png/BBEeArchipelagoMod/issues/101), [#102](https://github.com/Magelon-png/BBEeArchipelagoMod/issues/102) and [#103](https://github.com/Magelon-png/BBEeArchipelagoMod/issues/103) — AP log panel, hints tab, chat and commands: IMPLEMENTED; unit-tested and first in-game pass validated (2026-11-26). Hint/command round trips still pending.**

- `ApClient/ApServerMessage.cs` + `ApClient/ApMessageColor.cs`: transport-neutral
  `ApServerMessage`/`ApMessageSpan` DTO (kind, full text, chat body, sender slot/name,
  item/location ids and names, found flag, ordered palette spans), the
  `MessageLog.OnMessageReceived` → DTO factory and the event-bus JSON parser.
  `ApMessageColor` and `ApHint` are library-free so the pure UI/test code compiles
  without the AP client assembly.
- `ApClient/ApClient.cs` / `ApClientInbox.cs`: the typed message log is subscribed once per
  session/generation; the callback runs on the socket/task thread and only copies the DTO
  into the inbox; the main pump publishes `ApEventType.PrintJson`. The raw `PrintJson`
  capture is kept only while the typed subscription is absent (packets buffered during
  `Connecting`) and is suppressed on the socket thread once it is active, so no packet is
  published twice. Hints: `TrackHints(…, retrieveCurrentlyUnlockedHints: true, slot, team)`
  per session, `ApHintData` copied on the callback thread, names resolved on the pump in
  the owning player's game (receiving game for the item, finding game for the location),
  `Hints` snapshot replaced atomically and `ApEventType.HintsChanged` published.
  `IApClient.RequestHint(name)` validates one ≤64-char line, requires `Connected` and sends
  `!hint <name>` through the bounded sender.
- `UI/ApUiLog.cs`: pure process-lifetime buffers (Received/Sent/Server events/Hints), cap
  100 (clamp 20–500, `UI/LogMaxEntries`), Received keyed by item-stream index (replay rows
  marked, `index: 0` replay never duplicates), Sent keyed by numeric location id (a
  re-sent pending check never duplicates) and a `locationId → item` note so a Sent row can
  show the item the server reported; hints are a replaced snapshot. Severity/item/palette
  colours match the POC.
- `UI/ApUiLogPanel.cs` + `UI/ApUiTextInput.cs` + `UI/ApHintSearch.cs`: modal 980×620 panel
  at sorting order 30500 with four tabs (`F11`), 13 rows, wheel scroll, mouse tab clicks,
  footer key hints + scroll range, and the Hints tab (7 rows, search field, up to 5
  proposals, status line). Hints: case-insensitive substring over `slot_data.item_keys`,
  `Up`/`Down` clamp, `Enter`/`F8` request, `Esc` clears the query then closes, no client
  hint fabrication. `GraphicRaycaster` and `ApUiInputIsolation` only while open; every
  object is destroyed on close, and the panel closes on a native dialog/loading/movie,
  `PreSceneUnload`, UI disable and plugin unload. The game keeps running behind it.
- `UI/ApChatLog.cs` + `UI/ApChatCommands.cs` + `UI/ApUiChat.cs`: pure 200-line transcript
  (clamp 50–1000), follow/scroll state, 5 s own-echo dedupe; a pure command parser mapping
  `/help`, `/players`, `/status`, `/release`, `/collect`, `/countdown`, `/remaining`,
  `/missing`, `/checked`, `/alias`, `/hint`, `/hint_location` to one `!cmd` send,
  `/connect`/`/disconnect`/`/clear` to local actions, `/admin` and `!admin` refused (never
  forwarded, echoed or logged), unknown `/cmd` refused locally, plain text as chat; Tab
  completion; `Enter` sends, `Up`/`Down` recall `UI/ChatHistory` (default 20, 5–50), `Esc`
  clears then closes. Chat rows render `Player:`/`Server:`/`AP:`/system with the AP palette,
  escaped and capped; the transcript is not duplicated by the server echo and is not
  cleared by closing the panel. A `CommandResult` for a command sent in the last 30 s
  toasts while the chat is closed.
- `UI/ApUiEvents.cs`: every `ItemReceived`/`LocationChecked`/`PrintJson`/`Error`/
  `Disconnected`/`Trap*`/`DeathLink`/`Adopted`/`Victory`/`HintsChanged` event feeds the log;
  structured server messages also feed the chat transcript; DLC/drift/version/zone
  warnings add Server events rows; `NoteLocalCommand` records command replies for the 30 s
  toast. Chat echo from our own slot is dropped.
- `UI/ApUiHost.cs`: `F3` opens/closes the log, `F11` cycles its tabs, `F4` toggles the
  chat; only one AP modal may own the input; opening is refused over a native dialog, a
  transition, the login screen or the other panel; `IsLogOpen`/`IsChatOpen` for diagnostics
  and the toast rule.
- `Config/ApConfig.cs`: `UI/LogHotkey` (F3), `UI/LogTabHotkey` (F11), `UI/LogMaxEntries`
  (100, 20–500), `UI/ChatHotkey` (F4), `UI/ChatMaxLines` (200, 50–1000), `UI/ChatHistory`
  (20, 5–50). Invalid/duplicate hotkeys (F1/F7/F8/F9/F10/F11/F12 and the new keys) are
  repaired to an unused key with a logged warning and a saved file. `Data/ui_strings.json`
  v6 adds the panel/tab/empty/status/label/chat/command strings (English only).
- `Runtime/ApDiagnostics.cs` gains `log=` counts, `logTab=`, `chat=` state and
  `IsLogOpen`/`IsChatOpen`; `UI/ApUiSelfTest.cs` steps 13/14 publish a structured chat and
  a hint snapshot for an offline panel check.
- Tests: the pure MSTest project now compiles `ApUiLog`, `ApHintSearch`, `ApChatCommands`,
  `ApChatLog`, `ApHint` and `ApMessageColor`; new coverage for index/location dedupe,
  replay marking, caps/clamps, hint replacement, colour mapping, the location→item note,
  autocompletion (case-insensitive, 5 cap, clamp, reset, no match), the command table,
  admin refusal, input validation, completion and the chat ring buffer/echo window.
  `dotnet test` = **155 passed, 0 failed**; Debug/Release 0 warnings / 0 errors; JSON parses.
- References: [`docs/reference/101-ap-log-panel.md`](docs/reference/101-ap-log-panel.md),
  [`docs/reference/102-hints-tab.md`](docs/reference/102-hints-tab.md),
  [`docs/reference/103-chat-and-commands.md`](docs/reference/103-chat-and-commands.md).
- **First in-game pass (2026-11-26, room `98140285677669190941`, 2560×1440):** F3 opened
  the log, F11/mouse cycled all four tabs (Received/Sent/Server events/Hints), F3/Esc
  closed it, the selected tab was remembered, input isolation turned on/off and the chip
  hid/restored; F4 opened/closed the chat; the chip shortcut bar rendered
  (`chip shortcuts 'F1: details | F3: log | F4: chat | F9: login'`); the Hints search field
  is visible after a runtime tab switch (the reported defect). The owner confirmed the
  panels and shortcuts.
- **Remaining runtime checks (per doc):** live vs replay Received rows, a check re-sent
  after a reconnect, structured server messages with content, a native dialog over the
  panel, a scene/resolution change, a second slot for chat and commands, `!hint` found and
  not-found (the test room had `hints updated count=0`), and the command round trips.
- **First in-game pass follow-ups (2026-11-26):** the status chip now shows the active
  shortcuts (details / log / chat / login) on a dedicated bottom label (and repeats them
  in F1); the Hints search field and
  proposal rows are re-applied on every runtime tab switch (they were created hidden and
  only shown when the panel was built with Hints already selected). Build/Release refreshed;
  unit suite unchanged (155).
- Next: #75 (character ownership firewall + starting-character grant) registers the
  `Character` handler; #76–#80 register the remaining families; the hints/chat surfaces are
  ready to consume `AdoptionRequired` (#90) and future tracker work.

## Previously — issue [#74](https://github.com/Magelon-png/BBEeArchipelagoMod/issues/74) — item receipt ledger and applier core: IMPLEMENTED; unit + runtime validated (2026-11-26).

- `Items/ApItemStream.cs`: `ApItemRecord` and the ordered in-memory stream. Wire rules are enforced
  exactly: `index: 0` replaces the stream, `index == Count` appends, a larger index is a gap
  (logged + `SyncPacket` + no apply), a smaller index is an overlap (matching overlap is ignored;
  a changed overlap is a gap). The stream is never persisted; it is reset on every connection.
  The FNV-1a 64 prefix hash is computed over `itemId|locationId|playerId|flags\n` and exposed as
  `fnv1a64:…`.
- `Items/ApItemKey.cs`: canonical `slot_data.item_ids` key parser for `Character`, `Potential`,
  `MindUpgrade`, `MindCrystal`, `Trap`, `Filler` and `ZoneAccess`; invalid/retired keys never
  reach a ledger mutation.
- `Items/ApItemLedger.cs`: schema v1 in `ModelClientCustomData.customData["bbee_ap"]`.
  Identity (`seed`, `team`, `slot`, `slotName`, `startingCharacter`), `lastAppliedIndex`,
  `appliedHash`, desired-state sets (`characters`, `potentialLines`, `mindCrystals`, `zoneAccess`),
  counters (`mindUpgradeCopies` 0..10, `fillerBalances`), one-shot queues (`pendingTraps`,
  `activeTraps`, `bufferedFillers`), `unmappedItems`, `adopted`, `schemaVersion`, `updatedAt`.
  The POC-era `schema` field is accepted as an alias; any other schema blocks. Desired-state
  updates are idempotent and one-shot entries are keyed by stream index.
- `Items/ApItemHandlers.cs`: `IItemHandler` (`Family`, `Apply(ApItemContext)` →
  `Applied`/`Retry`/`Reject`, optional refresh) and an `ApNoOpItemHandler` for every V1 family.
  #75–#80 replace one family at a time; a handler performs only the game mutation, never the
  cursor or save.
- `Items/ApItemApplyEngine.cs`, `ApLedgerStartPolicy.cs`, `ApLedgerReadResult.cs`: the cursor/hash
  gate, the ordered tail walk, the new-save/adoption/block/wait decision and the
  missing/found/corrupt/retry/mirror parser are pure and unit-tested. `ApItemApplier` is now the
  scheduler: it reads the ledger, applies the start policy, calls the engine, maps the outcome to
  UI/dirty/block state, and commits once.
- `Items/ApItemApplier.cs`: main-thread scheduler. It gates on `TsDataSaveManager.loaded`, reads
  the ledger once per save, fills identity on a new save, treats an existing save without a
  ledger / a late JS install / a foreign namespace as `AdoptionRequired` (never replay), and
  validates identity before touching an item. Unknown id/key records once in `unmappedItems` and
  stops before the item (issue #74 acceptance); a handler `Retry` or exception leaves the cursor
  before the item; a shorter stream logs `BLOCK_AHEAD`, a changed hash logs `BLOCK_HASH`; a
  corrupt ledger or a missing DB mirror blocks. A replay at the cursor logs
  `replay skipped cursor=N/N` and applies zero. The filler F1 row shows ledger totals.
- `ApClient/ApClient.cs` / `IApClient.cs`: the existing packet subscription feeds `ApItemStream`
  and publishes only the new tail; a gap requests `SyncPacket` and sets the replay flag so the
  Sync answer does not toast; `ItemStreamReady` prevents a reconnect from interpreting its empty
  pre-replay stream as a shorter server stream. The stream is reset with the session.
- `js/bbee_runtime.js` v4: `items.ledger.read` (`ServerModel.LoadCustomData`, `HasCustomData`
  missing/corrupt classification, `mirror` state) and `items.commit`
  (`ServerModel.SaveCustomData` + `DataBinding.DB.ClientCustomData.Value =
  ModelClientCustomData.Instance.Copy()` + optional refresh hooks + one
  `TsDataSaveManager.Instance.ManualSave()`). The DB mirror is resolved through the named
  `DataBinding.DB` export; a missing mirror hard-fails the commit. The commit is sent to the game
  JS environment through `ApJsBridge.TryRequestAny`; it refuses while `_isSaving` and C# defers and
  retries. `bbee.ap.registerItemRefresh(fn)` is the post-batch `RC.UpdateChanges`/DB seam #75/#80.
  The header `@version` is 4.
- `Saves/ApSessionSidecar.cs` / `ApSaveIsolation.cs`: optional per-slot diagnostic mirror
  (`lastAppliedMirror`, `lastAppliedHash`, `ledgerAdopted`). It is written only after a committed
  batch and is never read as authority.
- `Items/ApClobberProbe.cs`: diagnostics-only F7 probe (`Diagnostics/ClobberProbe`). It writes
  `isPlotDropAfterFinal` through the real `U.SetClientData` whole-object path and calls
  `ManualSave`, so the POC A mirror/clobber check is deterministic without hunting for the
  game setting (the natural plot-drop toggle is hidden until `finalBossPass`).
- `UI/ApUiBlocking.cs`: blocking windows now require a visible window (`activeInHierarchy`,
  `Inited`, not `Recycling`, not faded); `MessageTipWithAudio` and a bare `LockFlag.Dialog` no
  longer hide the chip/F1. Runtime: the lobby logs `blocking=False reason=none`, the chip is
  visible and F1 opens. A stale `DialogBox` acquired by the story/lobby flow was the cause.
- `UI/ApUiBridge.cs` / `UI/ApUiHost.cs` / `UI/ApUiEvents.cs`: the toast path parses the inner
  `ui.toast` result; a native failure falls back to the overlay instead of being treated as
  success. `item toast queued` / `native toast queued` / `native toast rejected` /
  `toast fallback` are logged. A live item toast was confirmed visible.
- Diagnostics: `ApDiagnostics` logs `ledger=state=… cursor=…/… applied=… unmapped=… sets=…
  dirty=… mirror=… adopted=… error=…`; `Data/ui_strings.json` v5 adds the filler value string.
- Tests: the pure MSTest project compiles `ApItemKey`, `ApItemLedger`, `ApItemStream`,
  `ApItemHandlers`, `ApItemApplyEngine`, `ApLedgerReadResult` and `ApLedgerStartPolicy`. It covers
  replace/append/gap/duplicate/extended overlap, hash stability and position sensitivity, every
  key family and invalid suffix, schema/legacy/newer schema, identity mismatch and fill, cursor
  clamp, mind cap, unmapped dedupe, desired-state idempotence and queue keying, read
  missing/found/corrupt/multi-env/mirror, start-policy matrix, retry/reject/unmapped stops, and the
  **POC A phase 1/2 simulation** (replay zero, continuation one, gap/duplicate zero, shorter/hash
  block). `dotnet test` = **112 passed, 0 failed**.
- Reference: [`docs/reference/74-item-ledger.md`](docs/reference/74-item-ledger.md).
- **Runtime evidence (2026-11-26, room `98140285677669190941`, 3-pack, `BBEETest`):**
  three items were pre-sent; the new save applied `index=0..2`, saved `cursor=3 mirror=ok`, and
  logged `replay skipped 3/3`. A relaunch applied zero at cursor 3 and again at cursor 5. Queued
  and live continuations applied exactly one each (cursor 4, 5, 6) with one `ledger saved` per
  item. The F7 clobber probe logged `clobber probe ok`, and the relaunch read cursor 5 with
  `mirror=ok`, `replay skipped 5/5` and no adoption. A live item logged
  `item toast queued` + `native toast queued 'Item: Filler: Exchange Points from Server'` and the
  user confirmed the toast. The lobby overlay logged `blocking=False reason=none`; chip and F1
  worked.
- **Remaining pure-test-only edge cases:** gap/duplicate, shorter stream, changed hash, corrupt
  ledger and unknown item were not reproduced in a real room; `ApItemStream`,
  `ApItemApplyEngine`, `ApLedgerReadResult` and the POC A simulation cover them. Crash
  before/after save was not reproduced (very short window).
- `js/bbee_runtime.js` passes `node --check` through the existing `node:22` Docker image
  (no host Node install); `ui_strings.json` parses.
- Next: #75 (character ownership firewall + starting-character grant) registers the `Character`
  handler and the starting-character ledger identity; #76–#80 register the remaining families;
  #90 consumes `AdoptionRequired` and the family readers.

## Previously — issue [#73](https://github.com/Magelon-png/BBEeArchipelagoMod/issues/73) — `slot_data` contract, DLC entitlement and drift: IMPLEMENTED; unit-tested (2026-11-26).

- `ApClient/ApSlotData.cs`: `ApSlotDataContract` (schema 1, world 1.0.0, catalog 1),
  `ApWorldVersion` (semver; major must match, minor/patch warns with both versions),
  `ApSlotData`/`ApSlotOptions` and a strict parser/validator. It checks all 13 required
  fields (+ optional `death_link`), exact types, no unknown fields, the 241/360 maps,
  canonical ids in `6200001..6206999` / `6300001..6306999`, retired ids/keys, family
  completeness and key patterns, name-map reversibility, the entitled actor set,
  `characters`/`dlc_characters`/`dlc_owned` consistency, collab presence, trap and
  zone-access keys, and crystal item/location pairing.
- `Dlc/ApDlcCatalog.cs` + `Data/dlc.json` (embedded, overridable): the four PC
  character packs with Steam/Steam China/WeGame/Taptap PC ids. `Dlc/ApDlcEntitlement.cs`
  runs `SdkManager.IsDlcInstalled` on the Unity main thread; a needed missing pack
  blocks before `TryValidateIdentity` (so no `Ap/<seed>/` switch/reload or item work),
  shows a native Yes/No dialog with character/pack/store id and opens the store page
  on Yes. Declared-but-unused packs only toast; platforms without a store id warn and
  allow. `IsActorEntitled` is the #75 re-check seam; nothing is granted or forced.
- `ApClient/ApDrift.cs`: connect-time `checked ∪ missing` vs `slot_data.location_ids`
  vs the watcher registry (`WatcherBase.HandledLocationKeys`). Unknown server ids are
  logged + banner-flagged; declared-but-unplaced ids are informational; unhandled
  counts are informational. `CheckLocations` refuses any id outside the validated map
  (legacy rooms without slot_data keep the #72 behaviour). Unknown items are recorded
  once in `ApDrift` (`ItemId`, name, first index, count) and the `ItemReceived` event
  carries `itemKey`/`unmapped`; #74 stops the ledger cursor before the item and
  records it in `bbee_ap.unmappedItems`.
- `IApClient.Session` gained `SlotDataModel`. `ServerDeathLinkEnabled` now reads the
  typed value; the raw library values are Newtonsoft `JToken`s, so #89's
  `value is bool` path never enabled DeathLink. `death_link` is optional in the mod
  parser (defaults false) so an older same-major seed still loads.
- `BbEeArchipelagoMod.csproj` embeds `Data/dlc.json` and excludes `tests/**` from the
  plugin compile. `Data/ui_strings.json` v4 adds the DLC/slot-data/version/drift
  strings; `ApUiEvents` gained `ShowSlotDataError`, `ShowWorldVersionWarning`,
  `ShowDriftWarning`, `ShowDlcDeclaredMissing`, and a Yes/No `ShowDlcMissing`.
- Tests: separate `tests/BbEeArchipelagoMod.Tests` MSTest project compiling only the
  pure files + three checked-in real-world fixtures (N=17 `slot_data.json`, N=16
  `slot_data-n16.json` with the three packs installed here, N=13
  `slot_data-n13.json` with no DLC; 241/360 each, JToken and plain-CLR shapes).
  `dotnet test` = **51 passed, 0 failed**. The fixture exporter is
  `tools/apworld/export_slot_data_fixture.py`.
- Reference: [`docs/reference/73-slot-data-dlc-drift.md`](docs/reference/73-slot-data-dlc-drift.md);
  the world contract in [`docs/reference/63-slot-data.md`](docs/reference/63-slot-data.md)
  now links the mod implementation.
- **Runtime finding (title UI, 2026-11-26):** after a normal boot the game sits on
  `SceneLogin` with `UpdateLog` / `MessageTipWithAudio` / `NewbieAudioSettings`. Those
  windows set an input lock and made `ApUiBlocking.Blocking` true even though no real
  `DialogBox` was open; #89's `CanOpen` therefore refused F9 and the chip was hidden.
  Fixed: the title info windows are treated as non-blocking when no `DialogBox` is
  open, so the chip, F1 and F9 stay available; a real `DialogBox` still blocks, as
  before. This is a #88/#89 interaction, not a #73 contract issue.
- **Runtime finding (DLC dialog, 2026-11-26):** the 4-pack room `998…` correctly blocked with
  `[AP:DLC] missing character DLC platform=Steam packs=[Steam 4212180] actors=[103101]`
  and `BLOCKED: blocked: missing character DLC: Naoto Kurogane`. The first pass showed
  a UX defect: the DLC dialog was queued behind the game's blocking `Login` window and
  `ApUiBlocking.Blocking` hid the chip/F1, so the client looked dead after the login
  screen was closed. Fixed: a `Blocked` AP state keeps the chip/panel visible even
  while the title/login window reports blocking (not during a transition or an open
  dialog); F1 is allowed for a blocked session; a fatal persistent dialog may surface
  over a title info window when no game `DialogBox` is open; a failed native
  dialog re-queues up to 3 attempts instead of being dropped; and `dialog waiting: …`
  is logged when a fatal dialog is held back. `ShowDlcMissing` also puts the missing
  pack details into the F1 `Last error`.
- The new blocking room is `53036049059144543462` (fresh namespace, so the block is
  tested before any `Ap/<seed>/` switch). The 3-pack happy room is
  `18976423399140763701`.
- **Runtime evidence (2026-11-26, `LogOutput.log`):** the title info fix worked: F9
  opened the login screen on `SceneLogin` with `UpdateLog`/`MessageTipWithAudio`, and
  the chip appeared. Blocking room `530…`: `login ok … seed=53036049059144543462`,
  `[AP:DLC] missing character DLC platform=Steam packs=[Steam 4212180] actors=[103101]`,
  `BLOCKED: … Naoto Kurogane`, `native dialog shown id=ui-1 yesNo=True`, the chip
  `blocked` state visible, and `DLC dialog result ok=False` from the C# no-result
  safety net after the game closed the dialog. The warning itself is validated; the
  seed never became `Connected`. Happy room `189…`: `DLC entitlement ok platform=Steam`,
  `slot_data accepted … characters=15 dlc=3 deathLink=False items=241 locations=360`,
  the seed switch/reload to `Ap/18976423399140763701/`, `Connected … checked=0
  missing=345`, `drift: 15 catalog location(s) are not placed in this seed`, and F1
  `client=state=Connected … slotData=ok drift=server=345 declared=360 unknownServer=0
  absentFromServer=15 unhandled=360 unmappedItems=0`.
- **Store-page action:** the dialog's Yes result is not delivered by the game's
  `DialogBox` (the C# 2.5 s safety net clears it as `ok=False`), so the Steam page does
  not open. The DLC warning and the block are unaffected. This is the #88
  `ui.dialog` result path, not #73's contract; a custom-button/in-JS store action is a
  follow-up if the dialog result cannot be made reliable.
- **Still to validate:** the dialog's **Yes → store page** action was closed without a
  result, and F1 while blocked was not explicitly pressed (the chip stayed visible).
  The block decision, dialog rendering, happy path, seed switch, drift report and F1
  panel are confirmed.
- Next: #74 (item ledger) is delivered above and consumes the typed maps + unmapped-item
  record; #75 uses `IsActorEntitled` before granting a DLC character.

## Previously — issue [#89](https://github.com/Magelon-png/BBEeArchipelagoMod/issues/89) — Archipelago login screen and first-run auto-open: IMPLEMENTED; Test 1 runtime validated (2026-11-26).

- `UI/ApSettingsScreen.cs`: title-only login with exactly three fields — combined
  `host:port` (optional `ws://`/`wss://`, `wss://` and port 38281 by default),
  optional masked password, slot name. Empty slot disables AP. Inline field-focused
  validation; keyboard/mouse V1. `ApUiInputIsolation` re-applies
  `ScriptRequire | LogView` every 50 ms, disables/restores active `InputGroup`s and
  uses a raycast blocker; no second `EventSystem`.
- First-run auto-open (#14): when the login is not valid, `ApUiHost` opens the screen
  as soon as `UIManager`/TMP exist, without waiting for `GameGlobal.IsReady` or
  `SceneLogin`; it stays open across `SceneEntry -> SceneTransition -> ScenePatch ->
  SceneLogin` and closes only in a real non-startup scene. F9 remains the manual title entry. The first startup connection
  failure (network/backoff or a terminal refusal) calls
  `ApUiHost.RequestLoginOpen`, so the screen opens with the client error even when the
  saved host/slot looked valid; a failure after a successful session does not.
- `Config/ApSecrets.cs`: password is session-only. `Config/ApLoginSettings.cs` +
  `ApConfig.TryApplyLoginSettings` write host/port/tls/slot with one `Save()` and
  clear the cached seed on an identity change. Legacy `EnableArchipelago`,
  `AutoConnect`, `Password` and `DeathLink` keys are scrubbed; a legacy non-empty
  password sets the non-secret `General/PasswordRequired` reminder so the login screen
  auto-opens for the next launch.
- `Config/ApMode.cs` + `ApSaveIsolation` + `ApSavePaths`: AP active when the slot is
  set; `Ap/_pending/` staging until the server seed is known; `TryApplyConnectedSeed`
  switches/bootstraps `Ap/<serverSeed>/` with rollback, and `TrySwitchNamespace`
  supports live credential changes.
- `ApClient` integration: `ApClientConfig` reads the password from `ApSecrets`, uses
  the slot-based `ApMode.Enabled`, always subscribes to the DeathLink tag and gates
  send/receive on `slot_data.death_link`. On a pending seed, login applies the server
  seed, caches it, posts `ApRuntimeHost.RestartClient` and calls
  `ApUiHost.RequestGameReloadCaches` (`game.reloadCaches`: PlayerData/CloudData reload +
  active-slot invalidation). The title stays usable; the next Start loads the
  server-seed save. The login save also restarts the client so
  host/port/slot/password changes take effect without a process restart.
- `Data/ui_strings.json` v3 and `js/bbee_runtime.js` v3: login labels/errors,
  `pending login` F1 text, `game.reloadCaches` (title seed switch) and `game.reload`
  (full Boss Rush reset kept for a future loaded-save case).
- World: `worlds/bbee/slot_data.py` publishes `death_link` both top-level and inside
  `options`; validation/restore and `tools/apworld/validate_apworld.py` updated.
- **Test 1 runtime evidence (2026-11-26, `LogOutput.log`, real Docker AP 0.6.8 room):**
  a stale `wss://archipelago.gg` config failed with `Connection timed out.`, then
  `startup connection failed; opening the login screen`; an `InvalidSlot` typo
  (`BBEETes`) reopened it with the client error and it survived
  `ScenePatch`/`SceneTransition` to `SceneLogin` (`keeping the auto-opened login screen`).
  Correcting to `ws://127.0.0.1:38281` + slot `BBEETest` produced
  `login ok … seed=99839687692885328572`, `server seed … applied`,
  `account caches reloaded from the server namespace`, `login screen closed`, then
  `save loaded isNew=False slot=1` and the game reached `SceneFight`/`SceneLobby`.
  No `ForceReloadGame` softlock. The earlier full reset was replaced by
  `game.reloadCaches` for the title-before-save case.
- **Test 2 runtime evidence (2026-11-26, `LogOutput.log`):** with the cached seed
  `99839687692885328572` and a reachable `ws://127.0.0.1:38281`, the client connected
  without auto-opening the login screen; F1 opened/closed the details panel; F9
  opened/closed the login screen four times on `SceneLogin`; saving while already
  connected logged `login settings saved`, `login status: Connecting...` and closed
  without a client restart. Starting the game then loaded `isNew=False slot=1` and
  reached `SceneLobby`.
- **Test 3 runtime evidence (2026-11-26, `LogOutput-password.log` + `LogOutput.log`):**
  `ws://127.0.0.1:38282` + password `bbeetest` connected; a relaunch with
  `PasswordRequired=true` and an empty session password auto-opened the login screen
  with `InvalidPassword`; wrong passwords kept the screen open with
  `The Archipelago room password was rejected.`; the correct password logged
  `login ok … slotName=BBEETest` and closed the screen. A stale
  `disconnected-fatal` dialog appeared after success; `Connected` now clears queued
  notices/dialogs with that key; a new login save also clears them (the disable path
  has no `Connected` event).
- **Test 4 runtime evidence (2026-11-26, `LogOutput.log`):** clearing the slot saved
  `active=False`, `namespace disabled at runtime`, client `state=Disabled` and closed
  the screen immediately. Relaunch logged `no slot configured … vanilla`, `save=Disabled`
  and auto-opened the login screen at `ScenePatch`, keeping it through
  `SceneTransition`/`SceneLogin`. Reconfiguring `127.0.0.1:38281` + `BBEETest` cleared
  `PasswordRequired`, armed `Ap/_pending`, then `login ok … seed=998…`, applied the
  server seed, reloaded caches and closed the screen.
- **Test 5 runtime evidence (2026-11-26, `LogOutput.log`):** setting
  `Diagnostics/ClientSelfTest=true` with `ClientSelfTestKey=F9` migrated the key to
  `F12` and logged `migrated Diagnostics/ClientSelfTestKey from F9 to F12 (F9 is the
  login hotkey)`. `client.selftest.check -> F12` and `ui.settings -> F9` were both
  registered; the client connected normally; F9 opened/closed the login screen; F12
  logged `self-test check location=6300001 accepted=True`; F9 still opened the login
  screen afterwards.
- **Test 6 runtime evidence (2026-11-26, `LogOutput.log`):** `Client/Game=ChecksFinder`
  produced `login failed … terminal=True reason=The server slot 'BBEETest' is not for
  game 'ChecksFinder'. codes=[InvalidGame]`, `startup connection failed; opening the
  login screen`, and the screen opened with that error and survived the startup scenes.
  The screen cannot edit `Game` (advanced config). Cancel/Esc/F9-toggle now show an
  in-canvas confirmation when the draft is invalid, the last login failed, or a
  connection is still running: Stay returns to the fields, Close dismisses it. A valid,
  connected login closes immediately; a cleared slot always asks. Save with a cleared
  slot also asks before disabling AP. Prompts and closes log their trigger
  (`login close requested source=…`, `login screen closed reason=…`); a clean runtime
  pass is still pending (the first attempt produced no verifiable prompt trace, and an
  empty slot used to count as a safe close).
- **Test 7c runtime evidence (2026-11-26, `LogOutput.log`):** Esc and mouse Cancel now
  behave identically (`validDraft=False` → prompt); `Stay`/Esc dismisses and keeps the
  screen, `Close` logs `accepted` + `closed reason=confirmed-close` with no save; a valid
  draft closes as `reason=valid-draft` with no prompt; Save with a cleared slot asks
  `reason=disable`, `Cancel` stays, `Disable` saves `active=False` and closes as
  `reason=saved-inactive`.
- Build: Debug/Release 0 warnings / 0 errors; JS passes `node --check`; JSON parses.
  Remaining runtime checks: a long-session pass. The Cancel policy is settled (Test 7c).
- **Test 8 runtime evidence (2026-11-26, `LogOutput.log`, two generated rooms):** with a
  `death_link: true` room (`ws://127.0.0.1:38283`, seed `364…`) the client logged
  `DeathLink received from 'BBEEDeath' cause='probe'`; with a `death_link: false` room
  (`ws://127.0.0.1:38284`, seed `048…`) the same bounce logged
  `DeathLink bounce ignored: slot_data.death_link is false/absent.` and showed no toast.
  The probe logged in with the `DeathLink` tag as the second slot (`BBEEDeath`), so the
  relay and the client gate are both server-driven. Applying a received death is **not**
  part of #89 and remains the pending DeathLink implementation issue (discovery 12 §10);
  `ApClient.SendDeathLink` still has no caller.
- **Fixed: title softlock on a fresh seed namespace (Test 8 follow-up).** Clicking Start
  in the `364…`/`048…` namespaces threw
  `Could not find a part of the path '…\Ap\<seed>\ColdBackup\1'` inside
  `Login_Standalone.OnStartGameClick → InitMenuItems → ArchiveStrategy.HasColdBackup`;
  because that throw happens in `InitMenuItems`, the title options stayed hidden
  (`m_startingGame` stays true). `HasColdBackup` calls `Directory.GetFiles` with no
  `Exists` check, so a namespace with an empty `ColdBackup` is unusable. `TryBootstrap`
  now mirrors the vanilla `ColdBackup`/`Backup` slot folders (fallback `1..10`) via
  `EnsureGameSkeleton`; `ApSavePaths.TryResolveAccountRoot` was extracted for it.
  Non-terminal login failures now log as warnings with `(retrying)`, and
  `ApUiHost.ApplySettings` is `[HideFromIl2Cpp]` (the injected wrapper cannot marshal
  `ApLoginSettings`).
- **Test 9 runtime evidence (2026-11-26, `LogOutput.log`):** `save skeleton ready …
  (ColdBackup slots mirrored=10)` was logged for both `_pending` and `048…`; the seed
  switch `_pending → 048…` completed, clicking Start opened the archive normally and the
  title menu stayed usable. The `Could not find a part of the path` error and the
  `ApplySettings` Il2CppInterop warning are gone. Remaining: the long-session pass.

### Previously — issue [#72](https://github.com/Magelon-png/BBEeArchipelagoMod/issues/72) — Archipelago client and session facade: IMPLEMENTED; runtime-validated for connect/login, replay, live tail, reconnect and queued checks (2026-11-26).

- Runtime evidence from the local AP 0.6.8 ChecksFinder room:
  `login ok ... seed=36489069557933308751 slotName=PocPlayer team=0 slot=1`,
  `sender worker started`, `connected ...`, `index=0 replay=True ...` (full replay),
  `index=N replay=False` (live tail), `session identity recorded`, Join/Tutorial
  `PrintJson`, chip visible, and native item toasts in the lobby.
- Forced disconnect: one `backoff 1s` (the double `SocketClosed`/error pair is
  generation-guarded), retries at `1, 2, 4, 6, 16, 29 s` with jitter, then
  `login ok generation=13`, `checked=3 missing=22`, `queued checks=3 pending=3`,
  `sent location-checks`, replay `index=0..2 replay=True`, then live `index=3..5
  replay=False`. Server state survived `/save` + restart (`Loaded save file ...`).
- Queue test: three F9 checks while `Backoff` were accepted (`pending` 2/3/4) and all
  three were sent after reconnect. Toast test: F9 in the lobby produced real item toasts;
  earlier “no toast” presses were duplicate ids (`accepted=False`) or a blocking game
  window, not a client failure.
- Runtime finding: `General/Seed` must be the server-reported `seed_name`
  (`Connected.seed`), not the `ArchipelagoGenerate --seed` value. The first test used
  `424242` and correctly blocked with a mismatch; the config and reference were fixed.
- Send timeout: the frozen-server probe showed that the library's `SendPacketAsync` task
  can remain pending while `Task.Wait(timeout)` does not return. Added a main-thread send
  watchdog (`SendTimeoutSeconds + 2`) that invalidates the session and enters `Backoff`
  even if the library task never completes. The 2 MB F8 probe still completed into the OS
  socket buffers, so the watchdog was not forced in-game; a true black hole or a much
  larger payload is needed. Code-level guarantee: no unbounded wait on the Unity thread.
- `ApClient/ApClientSelfTest.cs` + `Diagnostics/ClientSelfTest*`: optional F9/F8
  diagnostics injectors used for this pass (one location check per press, incrementing;
  large `Say` timeout probe). Disabled by default.
- Still to run: terminal slot/game/password/version mapping and the sidecar identity
  mismatch (seed mismatch was observed and is blocking). Instructions:
  `docs/reference/72-ap-client.md` §9.
- Next: #73 (`slot_data`/DLC/drift) and #74 (item ledger) consume this facade; #89
  owns the settings screen/input isolation and the restart-to-reconnect path.

**Issues [#50](https://github.com/Magelon-png/BBEeArchipelagoMod/issues/50)–[#54](https://github.com/Magelon-png/BBEeArchipelagoMod/issues/54), [#63](https://github.com/Magelon-png/BBEeArchipelagoMod/issues/63), [#61](https://github.com/Magelon-png/BBEeArchipelagoMod/issues/61) — production AP world: DONE (tested against AP 0.6.8, 2026-11-26).**

- `worlds/bbee/` is the production apworld: `world.py`, `options.py`, `data.py`,
  `regions.py`, `items.py`, `locations.py`, `rules.py`, `slot_data.py`,
  `version.py`, `archipelago.json`, `README.md`, `CHANGELOG.md` and `test/`.
- **#50** — generated static catalog from the committed CSV: 241 item definitions,
  360 locations, append-only ids, retired-id guard, unique names, template YAML and
  the drift check (`tools/apworld/generate_world_data.py --check`).
- **#51** — `dlc_owned`, `include_collab_characters`, `difficulty_model`,
  `starting_character`, `trap_percentage`, DeathLink and the standard common options.
  N=17/15/13; the starting actor is drawn from the entitled set (never an unowned DLC
  actor) and precollected as a `code is None` event, never placed or `start_inventory`.
- **#52** — six-zone chain per actor, shared `Zone 2..6 Access`, Advanced/Extreme
  milestone rules, ten mind bands, tactics gate, shared bosses and the 3-distinct-clear
  completion rule. Zones 2–5 require five crystals + five effective mind levels per
  preceding zone; the 42 crystal locations are nine priority-ordered 5-crystal bands and
  zone access items are early items. No `can_reach` in entrance rules; `58 + 6N`
  regions (victory is the completion rule, not the empty victory region in §3.2).
- **#53** — dynamic-N pool `(N−1) characters + 5 zone access + entitled potential
  lines + 10 mind copies + 42 crystals + traps/filler = 14N − 122 + E`; default
  traps/filler is **50/50** (58/58 at N=17); item count equals the location count
  (360/330/300 at N=17/15/13). Mind/crystals are `progression | useful`.
- **#54** — all 360 catalog locations assigned to exactly one region; excluded actors
  leave no location or region; `Post First Run` / `Post Clear` are address-`None`
  event locations.
- **#63** — `slot_data` v1: `schema_version`, `world_version`, `catalog_version`,
  `starting_character`, `characters` (N−1 placed), `dlc_characters`, `options`
  (`accessibility`, `difficulty_model`, `include_collab_characters`, `dlc_owned`,
  `trap_percentage`), complete/reversible `item_ids`/`location_ids`, name fallbacks,
  `trap_items` and `zone_access_items`. Strict validator + UT restore; unknown items
  are recorded mapping failures, unknown locations are caught at connect.
- **#61** — `tools/apworld/build_apworld.py` emits a deterministic
  `bbee.apworld` (`.apworld` extension enforced, top-level `bbee/`,
  `compatible_version: 7`, no assets/DLL/JS/CSV); `validate_apworld.py` installs
  only the artifact, runs the real `Generate.py`, starts a real `MultiServer` and
  connects a real AP client (slot_data, 360 missing locations, one accepted
  location check). CI builds, tests, validates and uploads the artifact.
- Local test server: `docs/guides/local-test-server.md`,
  `tools/apworld/generate_test_world.py` and `tools/apworld/docker/` start a real Docker
  `MultiServer` room; `validate_apworld.py --address` probes a running room. Validated
  healthy with room seed `99839687692885328572`, 360 missing, location `6300001`
  accepted. `LEXICON.md` is the internal→user-facing terminology contract and is read
  from `AGENTS.md`.
- Verification: `149 passed, 6,251 subtests`; `run_generation_tests.py --seeds 100`
  = 1,200/1,200, sphere 1 exactly 3, zero unreachable locations/progression under
  `full`, goal reachable under `minimal`; goal p50/p90/p95/max = 10/12/13/16 (`full`)
  and 10/12/12/16 (`minimal`). References:
  [`docs/reference/50-apworld-skeleton.md`](docs/reference/50-apworld-skeleton.md),
  [`docs/reference/51-apworld-options.md`](docs/reference/51-apworld-options.md),
  [`docs/reference/52-apworld-regions.md`](docs/reference/52-apworld-regions.md),
  [`docs/reference/53-apworld-items.md`](docs/reference/53-apworld-items.md),
  [`docs/reference/54-apworld-locations.md`](docs/reference/54-apworld-locations.md),
  [`docs/reference/63-slot-data.md`](docs/reference/63-slot-data.md),
  [`docs/reference/61-apworld-packaging.md`](docs/reference/61-apworld-packaging.md).
- Next: consume `slot_data`/id maps in the mod (#73/#74), run the real connect test,
  and exercise UT regeneration against a generated seed.

### Previously — issue [#88](https://github.com/Magelon-png/BBEeArchipelagoMod/issues/88) — in-game UI and native messaging: DONE (runtime validated on title, lobby and Breed run, 2026-11-26).

- `UI/ApUiEvents.cs`: one Unity-thread event processor and notice queue fed by the
  #70 `ApEventBus`. It owns the `ApUiState` snapshot (connection, seed/slot/team,
  items/checks, AP path, save state, traps, filler buffer, last error, recent
  items/checks, replay), replay suppression, item/location batching, adoption/save
  prompts and the public `ShowDlcMissing`/`ShowFatalError`/`ShowIdentityMismatch`/
  `ShowInfo`/`ShowDecision`/`ShowToast`/`ShowVictory`/`ShowAdoptionSummary`/
  `ShowZoneLocked` facade for later issues.
- `UI/ApUiHost.cs`: persistent `MonoBehaviour` created from `Plugin.Load`; waits
  for `GameGlobal.IsReady`, `UIManager.Instance` and `TMP_Settings`; 4 Hz blocking
  probe, 1 Hz environment sync, notice/dialog dispatch, F1 toggle, scene listeners
  and `OnDestroy` cleanup. Serializes native dialogs (fatal first, 60 s key dedupe,
  180 s timeout) and forwards `[AP:Diag] summary reason=ui.details` on F1.
- `UI/ApUiOverlay.cs` / `UI/ApUiTheme.cs`: display-only `ScreenSpaceOverlay` canvas
  (`sortingOrder=30000`, game reference resolution, `UI/Scale`, four-corner
  `UI/Anchor`), status chip + coloured dot, in-run dot, read-only F1 panel and a
  fallback toast. No `GraphicRaycaster`, no raycast targets, no second `EventSystem`,
  TMP with `TMP_Settings.defaultFontAsset`, real white sprite/material on each image.
- `UI/ApUiBlocking.cs`: known blocking windows (`DialogBox`, `Loading`,
  `FullScreenMovie`, `MessageTipWithAudio`, `PromptDetail`), opaque black edge and
  `AsyncLoading`/`GameLoading`/`Cinema`/`Dialog` input locks; also feeds
  `ApGuards.ModalUiProbe`.
- `UI/ApUiBridge.cs` + JS runtime version 2: reuses #70's per-`JsEnv` install and
  `Eval<string>` host; `ui.toast` calls `WindowUtil.QueueMessages`, `ui.dialog`
  acquires `Window/DialogBox` directly, shows it and polls its window/`windowResult`
  (the callback/Promise paths were unreliable), resolving through
  `ApUiBridgeResult.DialogResult` (with `ApJsBridgeResult.DialogResult` fallback).
  No game-override JavaScript in C#.
- `UI/ApUiStrings.cs` + `Data/ui_strings.json` v2: one `en` table, embedded default
  with config override; connection/item/location/trap/DeathLink/victory/adoption/
  DLC/error/toast keys and F1 panel labels.
- Config additions: `UI/ShowLocationToasts` (off), `UI/ToastDurationItem` (2 s),
  `UI/ToastDurationEvent` (3 s), `UI/MaxQueuedEvents` (64),
  `Diagnostics/UiSelfTest` (off) and `Diagnostics/UiSelfTestKey` (F10). The
  diagnostics-only self-test publishes synthetic bus events (including a replay item
  that must not toast) to validate the surface before #72.
- Runtime host: no longer registers the F1 diagnostics hotkey (the UI owns it) and
  forwards each drained event to `ApUiHost.HandleEvent`; the F1 fallback remains if
  `ApUiHost` could not be created. `ApDiagnostics` now reports `ui`, `uiQueue`,
  `uiBlock` and `uiTop`.
- Build: Debug and Release 0 warnings / 0 errors; JS passes `node --check`; JSON
  parses. Reference: [`docs/reference/88-ui-and-messaging.md`](docs/reference/88-ui-and-messaging.md).
- **Runtime evidence (2026-11-26, `LogOutput.log`):** `ui strings loaded count=64
  language=en`; `C# dialog result bridge registered (ApUiBridgeResult)`; `js install
  env=0 version=2 … bridge=yes`; `overlay built sort=30000 refRes=2560x1440
  raycast=no`; `UI surface available`; `ui.details -> F1`, `ui.selftest -> F10`.
  With `seed=test71` the namespace was `Ready`; the chip appeared on `SceneLogin` and
  `SceneLobby`, hid for blocking transitions, and returned after them. Self-test
  steps 1–12 ran; steps 2/3/6/7/8 toasts, step 5 toast with
  `UI/ShowLocationToasts=true`, step 9 fatal dialog, step 10 victory and step 12
  adoption summary all showed. After closing, `native dialog '…' closed without a
  result; clearing` restored `visibility chip=True … dialog=False` and F10 resumed.
  In an individual Breed run the chip hid and the dot remained; the chip returned in
  the lobby. Resolution, `UI/Scale` and `UI/Anchor` changes reflowed without breaking
  the overlay. The user confirmed all of these.
- Follow-up fixes from the first pass: only `Persistent` critical dialogs re-queue
  after a scene unload (the self-test fatal dialog no longer repeats across
  `SceneLogin -> SceneLobby -> SceneLogin`), F10 is blocked while
  `ApUiHost.HasOpenDialog`, the two private `EnqueueDialog`/`DequeueDialog` signatures
  use `[HideFromIl2Cpp]`, and the JS dialog path now acquires `Window/DialogBox` and
  polls `windowResult` (the callback/Promise paths did not reach C# reliably). The C#
  `FindWindow("DialogBox")` closure check remains the safety net.
- All #88 acceptance checks have now been exercised. Remaining work belongs to later
  issues: the AP client (#72) must publish connection/item/check events; #89 owns the
  settings screen and input isolation; #90 owns the full adoption ledger rebuild (the
  #88 prompt records consent only and never accepts the sidecar itself).
- Next: #72 (AP client facade), then #73+ watchers; #89 reuses this host/overlay/
  strings layer.

### Previously — issue [#70](https://github.com/Magelon-png/BBEeArchipelagoMod/issues/70) — runtime integration framework: DONE (runtime validated 2026-11-26).

- `Runtime/ApJsBridge.cs`: installs `js/bbee_runtime.js` in every `JsEnv.jsEnvs`
  entry after `GameGlobal.IsReady` (no fixed delay; 500 ms retry, 5 s failed-env
  backoff, one retry for module-less envs per scene). Logs
  `js install env=… eval=…ms sinceStart=…ms`; a missing/broken file or an env that
  never exposes `require` becomes a blocking error (`ApJsBridge.BlockingError`).
  JSON request/response over `Eval<string>` with measurement against a 250 ms
  budget; `ApJsBridgeResult` is a `ClassInjector` static bridge (`Push`,
  `SaveState`, `Runtime`, `Log`) with an ordered outbox fallback drained through
  `events.drain`.
- `js/bbee_runtime.js`: per-env `bbee.ap.*` namespace, feature-module registry
  (`bbee.ap.register`), `TsDataSaveManager.LoadData/UnloadData` wrappers (idempotent,
  version-marked, late-install detection), JSON host and the individual-Breed run
  snapshot. Reuses `globalThis.__bbee_ap` across plugin reloads and scene changes.
- `Runtime/GameGate.cs`: exact C# battle gate
  (`BattleContextBase.BattleJsClass == GamePlay/Battle/BattleBreed`) plus the 1 Hz
  JS run gate (`BattleBreedRun.SilentInstance` and `BattleBreedRunBase.SilentInstance`;
  Co-op/Team excluded), `GameGateSnapshot` helper for later issues, and the composite
  `IsSafeForApState` (mode + save namespace + save loaded + JS healthy).
- `Runtime/ApEventBus.cs`: thread-safe `ApEvent` queue (Connecting … Clear + runtime
  extensions `SaveLoaded`, `SaveUnloaded`, `SceneChanged`), main-thread drain with a
  64-event per-frame budget; `Drain` refuses off-thread calls.
- `Runtime/WatcherBase.cs` + `ApWatchers`: install-once guard, baseline/adopt,
  1 Hz poll fallback and per-save dedupe hook for #73+.
- `ApRuntimeHost`: scene listeners on `NOAH.Scene.SceneManager.PostSceneLoad/
  PreSceneUnload`, gate probes registered on `ApGuards`, module pump order
  (save → JS → gate → watchers → hotkeys → events → main-thread queue).
- `ApDiagnostics` now reports `jsReady`, installed/known envs, `jsBlock`,
  `lateInstall`, pending events and `saveLoaded`.
- Build: Debug and Release 0 warnings / 0 errors; packaging requires
  `js/bbee_runtime.js`.
- Reference: [`docs/reference/70-runtime-integration.md`](docs/reference/70-runtime-integration.md).
- **Runtime evidence (2026-11-26, `LogOutput.log`):** `C# result bridge registered
  (ApJsBridgeResult)`; `js install env=0 version=1 wrappers=yes bridge=yes
  lateInstall=False eval=6ms sinceStart=3205ms` in `SceneEntry`, before `SceneLogin`;
  `[AP:Gate] save loaded isNew=False slot=1`, F1 `saveLoaded=True jsReady=True
  jsEnvs=1/1`; `breed=True` in an individual `SceneFight` run and `False` in the
  lobby and a non-Breed `SceneFight`; one env and no reinstall across scene changes.
  The first pass had exposed two defects, both fixed and re-validated:
  `ClassInjector` rejected a plain `System.Object` base (now `Il2CppSystem.Object`),
  and the outbox fallback had no periodic drain (now a 1 Hz `events.drain` timer).
- Not covered in this pass: Co-op/Team runtime runs (logic matches #16 and the exact
  class strings), socket-thread event ordering (needs #72), the broken-JS blocking
  path, and a plugin reload. The injected bridge worked, so the 1 Hz fallback was not
  forced in the happy path.
- Next: #72 (AP client facade), then #73+ watchers.

### Correction — English-only mod UI (2026-11-26)

Scope is English-only. `Data/ui_strings.json` now contains only the `en` table, the
`UI.Language` config entry is removed, and issues #88/#89/#91 plus docs 14/69/71 were
updated to match. Game-provided names still use the game's localization and may appear in
Chinese on a `chs` client.

### Previously — issue [#71](https://github.com/Magelon-png/BBEeArchipelagoMod/issues/71) — save isolation under `Ap/<seed>/`: DONE (runtime validated 2026-11-26).

- `Hooks/SavePaths.cs`: Harmony prefixes on `AssetManagerBase.TryGetAccountWritablePath`
  and `TryMakeAccountWritablePath`, installed at `Plugin.Load` before
  `TsConfigDataManager.Start`. Allowlist: `Save/`, `Backup/`, `ColdBackup/`, `Debug/`,
  `PlayerData`; `Settings/` stays vanilla.
- `Saves/ApSavePaths.cs`: single safe path-segment validation, fixed boot-time
  `Ap/<seed>/` prefix, idempotent rewrite, account-root resolution through the game.
- `Saves/ApSessionSidecar.cs`: `ap-session.json` v1 (`schemaVersion`, `seed`,
  `slots{slotName,team,lastSeen}`, `gameVersion`, `createdAt`, last-known-good fields),
  atomic temp+rename, newer-schema/seed-mismatch/corruption are blocking.
- `Saves/ApSaveIsolation.cs`: `Disabled/Pending/Ready/Foreign/Blocked`;
  `GameGlobal.IsReady` bootstrap of `Save`/`Backup`/`ColdBackup`;
  `Ap/<seed>/Save/<slot>` without a sidecar is `Foreign` (adoption required);
  connected-seed validation, session recording and a game-version last-known-good copy
  under `LastKnownGood/<utc>/`.
- `ApMode.IsSeedChanged` for #89's restart warning; F1/startup summary now logs
  `save=`, `apDir=`, `saveBlock=`; `ui_strings.json` gains `dialog.save_blocked`.
- Build: Debug/Release 0 warnings/0 errors; the packaging target now also rejects a
  copied `NOAH.*.dll`.
- Reference: [`docs/reference/71-save-isolation.md`](docs/reference/71-save-isolation.md).
- Runtime evidence (2026-11-26, `LogOutput-test*-apsave.log`): `Ap/test71` and
  `Ap/test71b` trees created with their own `Save/1` + `PlayerData` + sidecar;
  vanilla `Save/1`, `Backup/1`, `Save/Backup/1` untouched; foreign (sidecar deleted)
  and newer-schema (`99`) launches blocked; `0.0.0 -> 1.1.2.147452.0` created
  `LastKnownGood/20261126T082400Z`; missing seed produced `save=Blocked apDir=<unset>`.
  Not covered: connected-seed mismatch (needs #72), corrupt-slot repair, AP-off baseline.
- Next: #72 (AP client facade).

### Previously — issue [#69](https://github.com/Magelon-png/BBEeArchipelagoMod/issues/69) — plugin foundation, build and packaging: DONE (runtime validated).

- Production `Plugin.cs`: config + static `ApMode` snapshot before account paths, `ApRuntimeHost`
  via `AddComponent` + explicit `DontDestroyOnLoad`, unload/shutdown path.
- `Config/`: all four sections (`General`, `Client`, `UI`, `Diagnostics`), seed path-segment
  validation, password never logged, diagnostics flags applied on reload.
- `Runtime/`: `ApRuntimeHost` main-thread queue + lifecycle, `ApHotkeys` with scene/mode guards,
  `ApJsLoader` (external `js/**/*.js`, path/size/`@version`/SHA-256, `Require()` fails loudly),
  `ApLog` category+thread logging/rate limits, `ApVersion`, `ApPaths`, `ApDiagnostics`.
- Packaging: `Archipelago.MultiClient.Net` 6.7.1 + its Newtonsoft.Json copied next to the DLL;
  game interop compile-only; `Data/traps.json` and `Data/ui_strings.json` embedded; external
  `js/` published; post-build target rejects missing AP DLLs/JS or leaked game assemblies.
- Reference: [`docs/reference/69-plugin-foundation.md`](docs/reference/69-plugin-foundation.md).
- Runtime evidence: startup block + `embedded data files verified`, `registered
  core.diagnostics -> F1`, `host ready`, `summary reason=first frame scene=SceneEntry`, and
  `summary reason=hotkey scene=SceneLogin`; external `foundation.js` logged with its on-disk
  SHA-256.
- The first launch exposed an unset-guard bug (`NotBlockedByModal` returned false); fixed by
  making positive probe state false when unset and negative guards permissive.
- Next: #70 (runtime integration, JS bridge, Breed gate) and #71 (`Ap/<seed>/` save hooks).

### Previously — epic #68 — mod implementation plan created (2026-11-25)

Deliverable: the V1 mod breakdown, not code yet.

- Epic [#68](https://github.com/Magelon-png/BBEeArchipelagoMod/issues/68) with 23 atomic issues
  [#69](https://github.com/Magelon-png/BBEeArchipelagoMod/issues/69)–[#91](https://github.com/Magelon-png/BBEeArchipelagoMod/issues/91):
  plugin foundation/runtime, `Ap/<seed>/` isolation, AP client, `slot_data`/DLC/drift, item
  ledger, characters/potentials/mind/crystals/zone access/traps/filler, zone/boss/clear/tactics
  watchers, DeathLink, tutorial+lobby+pedestal, difficulty lock, UI/settings, adoption and
  acceptance/release.
- The Python AP world stays in epic [#66](https://github.com/Magelon-png/BBEeArchipelagoMod/issues/66)
  / #50–#65; no world issue was duplicated.
- **Save isolation changed to `Ap/<seed>/`** (owner adjustment): the seed is the folder name,
  read from the persisted connection settings at `Plugin.Load`, validated against
  `Connected.seed`, and required for AP mode. Missing/invalid seed refuses AP mode instead of
  touching vanilla or a shared tree. Discovery 06 is updated (§3.3, §4.1–4.4, §5, §6, §8).
- Suggested start: #69 → #70 → #71 → #72 → #73 → #74, then the item/location families in
  parallel where dependencies allow.

### Previously — issue #44 — 100-seed simulation and measured sphere bands: DONE.

Deliverables:

- [`tools/seed_simulation/`](tools/seed_simulation/README.md) — deterministic harness + reference AP world.
- [`docs/data/38-seed_simulation.csv`](docs/data/38-seed_simulation.csv) — 1,200 per-seed rows.
- [`docs/discovery/38-archipelago-regions.md`](docs/discovery/38-archipelago-regions.md) §5.7 —
  measured bands replacing §5.2.

Key results:

1. **The harness runs the real Archipelago 0.6.8 generator, fill and sphere code**, not a
   look-alike: 12 configs (`N=17/15/13 × full/minimal × native_heat/forced_max`) × 100 fixed
   seeds = **1,200/1,200 successful generations**. `item_count == location_count` everywhere.
2. **Hard assertions pass.** `full`: 0 unreachable locations and 0 progression items in
   unreachable locations (600/600). `minimal`: the goal is reachable in 600/600; 512/600 have
   progression in optional unreachable locations, which is AP minimal semantics.
3. **Sphere 1 is exactly 3 checks in all 1,200 seeds.** The first extra character or
   `Zone 2 Access` arrives by sphere 4 in 90% of seeds and by sphere 6 in 98%.
4. **The old goal target is too optimistic.** Goal sphere median **11**, p90 **16**, p95 **18**,
   max **22**; only 26% of `full` seeds reach the goal by sphere 8. All character/zone items:
   median 18–19, p95 24–25, max 30. All locations under `full`: median 20–21, p95 26, max 32.
   The graph is sound; the §5.2 design targets were a fill-quality assumption.
5. **`forced_max` is not a goal accelerant.** It only makes zones 5/6 available from the start;
   goal and sphere medians are identical to `native_heat`. `progression_balancing=50` is a no-op
   for a solo slot (AP skips it when `players == 1`, and balance only moves items in other
   players' worlds).
6. **World contract:** the catalog's `useful` Mind Upgrade and mind crystals must be
   classified `progression | useful` by the world, because `CollectionState` only collects
   `progression` items and `full` only protects advancement items. No other catalog row failed.
7. **Determinism required two fixes:** pin `PYTHONHASHSEED=0`, and never call
   `state.can_reach(...)` inside an entrance rule without AP indirect conditions. The reference
   world uses `Post First Run` / `Post Clear` event items instead. Two invocations now produce
   byte-identical CSVs.
8. **Trap/DeathLink independence:** `trap_percentage=0` + `death_link=false` keeps `full`
   reachability (10/10 spot check); no access rule references a trap/filler/DeathLink item.

### Next — AP world implementation

The production AP world is tracked by the epic
[#66](https://github.com/Magelon-png/BBEeArchipelagoMod/issues/66), with 16 atomic issues
`#50`–`#65`: skeleton/catalog maps, options/starting character/`slot_data`, region graph/rules,
item pool/dynamic N, location catalog, generation tests, mutation tests, difficulty model, DLC
validation, Universal Tracker, docs/template, packaging, multiworld tests, `slot_data`
schema/drift, goal pacing and CI. The reference world in `tools/seed_simulation/bbee_world/` is
the starting shape.

### Previously — issue #16 — Breed gate: Co-op VERIFIED at runtime; Team deferred to #48.

Deliverable: [`docs/discovery/02-breed-mode-detection.md`](docs/discovery/02-breed-mode-detection.md)
§7.1 (Co-op) and §7.2 (Team); the rest of the document is unchanged.

Key results:

1. **Co-op Breed is excluded by the recommended gate.** A Co-op battle produced
   `SceneFight.CreateBattleBase class=GamePlay/Battle/BattleCoopBreed` (hero `100301`,
   stage `Stage01/2111079`); `BattleJsClass == "GamePlay/Battle/BattleBreed"` was
   `false`.
2. **`BattleBreedRun.SilentInstance` is individual-only in practice.** It stayed
   `null` for the whole Co-op run while `BattleBreedRunBase.SilentInstance` was present
   with `modeId=2` (`Master`). Both were present in the lobby before the battle, so the
   run-scope object still starts earlier than the battle.
3. **No leak across Co-op → individual.** Quitting the Co-op run cleared both getters;
   the next individual run reported `breed=true`, `coop=false`, `cls=BattleBreed` and
   `CreateBattleBase class=GamePlay/Battle/BattleBreed`.
4. **`DungeonUtil.GetSelfPlayerDungeon()` is not a Breed discriminator.** It returned
   the Co-op dungeon (`STBreedDungeon`) in and before the battle; use the subclass
   getter or `BattleJsClass`.
5. **Entry gate detail:** `GameFuncExclude` row `Open_PveTeamMatch` hides
   `BtnTeamPve`/`BtnCoopPve` until quest `6` reaches state `4` (`Reward`) on platforms
   `1` and `2`; the tested save already satisfied it.
6. **Team Breed is static-only and now tracked by
   [#48](https://github.com/Magelon-png/BBEeArchipelagoMod/issues/48) for V1.1** (it
   needs online PvE matchmaking with a second player). The same probe logs
   `BattleTeamBreedRun.SilentInstance`, so the check is cheap later.
7. The probe was **throwaway** (owner decision, not committed) and ran on a disposable
   vanilla save. It offered an F6 entry-gate bypass and an F7 state dump; the gate was
   already open on the tested profile, so no bypass was needed.

### Previously — issue #37 — YAML-less Universal Tracker support: DONE (discovery).

Deliverable: [`docs/discovery/37-universal-tracker.md`](docs/discovery/37-universal-tracker.md)

Key results:

1. **The tracker is Universal Tracker (UT), not an in-game UI.** UT is an external Archipelago
   fork/client that re-runs the installed AP world locally to compute logic. It is Python; the mod
   is C#/BepInEx, so it cannot embed UT. The player runs UT next to the game, connected to the same
   slot name. The #14 chip/F1/log is unchanged; this issue adds no tracker window, map or checklist.
2. **A datapackage-only tracker cannot compute reachability.** The server publishes item/location
   names and ids, the slot's `checked ∪ missing` locations, items, hints and `slot_data`; it never
   publishes rules, region graphs or spheres. The datapackage is a catalog and a drift check, not
   the source of logic. UT's local generation is the only viable route.
3. **"YAML-less" = `ut_can_gen_without_yaml` + `re_gen_passthrough`.** UT writes an empty YAML and
   regenerates from the server's `slot_data`; the world's `generate_early` restores every
   logic-affecting option and random result. The AP world is still required (logic is code); the
   player's YAML is not. Seeds/slots work by regeneration; world versions require the same apworld
   (UT warns on the datapackage checksum).
4. **Critical BBEe finding: the starting character is a precollected `code is None` event, not a
   coded item.** The server only puts coded precollects into `start_inventory`; UT drops coded
   precollects after generation but keeps events, and `CollectionState` collects them. The event
   gives the real fill and UT a character, does not appear in the item stream, and the mod still
   grants the character from `slot_data.starting_character`.
5. **`slot_data` additions:** `options` (`accessibility`, `difficulty_model`,
   `include_collab_characters`, `dlc_owned`), `schema_version`/`world_version`/`catalog_version`; keep
   `starting_character`, `characters`, `dlc_characters` and the #23 `item_ids`/`item_keys`/
   `location_ids`/`location_keys` maps. UT ignores the numeric maps; the mod uses them. No
   tracker-specific `slot_data` block.
6. **`forced_max` is UT-trackable; `native_heat` is not.** The native Master/Expert proxies are
   game state, and UT's `CollectionState` only knows items and `missing_locations`. V1 supports
   `forced_max`; `native_heat` is a documented gap for zones 5/6.
7. **Id/name mapping:** UT resolves AP names via the world's `item_id_to_name`/
   `location_id_to_name` and calls `create_item(name)`; the mod keeps numeric maps → canonical keys →
   handlers. Unknown item → UT raises and stops; unknown location → UT is silent, so the mod's
   connect-time check (`server - declared`, `declared - handled`) is the required safety net.
   Unknown items are recorded in the ledger's `unmappedItems` and the cursor advances (mapping
   failure, not a game mutation failure).
8. **Validation is specified, not run:** UT's `YamllessHook` fuzzer (sphere-by-sphere vs the real
   generation), 100 seeds at N=17/15/13, and a manual no-YAML acceptance list. No BBEe apworld
   exists yet; the event-precollect and the UT/AP version pairing are source-verified only.
9. **Version pin:** the UT `tracker` branch (UT `v0.3.8`) reports AP `0.6.9`; #22 validated AP
   `0.6.8`. AP defaults to `compatibility: 2` (accepts), while a strict `compatibility: 0` room
   rejects the mismatch. Pin UT and the server together.

### Previously — issue #20 — difficulty model: DONE (discovery).

Deliverable: [`docs/discovery/20-difficulty-model.md`](docs/discovery/20-difficulty-model.md)

Key results:

1. **Difficulty is two axes, not one.** Mode (`EBreedDungeonMode` Normal/Master/Expert) picks
   the dungeon and `maxPhase` (4/5/6); heat is the training level (`heatRecord.currentLevel`,
   `HeatLevelConf` 11 rows → `0..10`), the per-mode punish/effect selection, and Expert buffs.
   Normal has no heat; it uses Assist levels.
2. **The maximum is Expert + training level 10 + every punish at `maxLevel` + every comfort
   effect with `sanMin <= heat` + already-unlocked Expert buffs.** The run heat cap is
   `max(Misc.heatMisc.levelMaxSanMap)` (expected 100; `expertUnlockHeat=50`). The exact map must
   be read at runtime; the ladder is cap-driven, not hard-coded.
3. **Storage:** `STPlayerBase.availableMode/currentMode` and `SMHeatRecord` (`currentLevel`,
   `selectMap`, `effectMap`, `expertModeUnlock/currentExpertMode`, `modeMaxHeat`,
   `actorMaxHeat`). At entry `BreedDungeonEnter` copies them into `STBreedDungeon.BaseInfo` and
   computes `baseInfo.heat` in `initHeatInfo`; `HandleApiBreedDungeonEnter.post` overwrites the
   request from `ModelPlayer.GetHeatSelectRecord/GetHeatEffectRecord/GetExpertStatus`, so the
   model is the override point, not the request.
4. **Locking is possible:** `HeatMenu.InitHeatMenuReadonlyManual` is a supported read-only path
   (`readonlyMode`, no save/switch, only back bound); intercept
   `HeatNetWorkHandler.SaveCurHeat/SaveCurExpertHeat/SwitchBattleModeStatus` as a backstop.
   Changes apply to the **next** run; a live run keeps its baked heat/mode.
5. **The central #38 interaction: a clear is at the mode's final phase.** Normal 4, Master 5,
   Expert 6. Hard-locking Expert makes every clear require zone 6 and `Zone 5/6 Access`, which
   invalidates #38's `3 characters + Zone 2/3/4` goal. V1 therefore locks heat and **defaults**
   the mode to Expert but keeps Normal/Master selectable; `forced_max` means “Master/Expert are
   available from the start”, not “Expert is forced”.
6. **Progressive ladder (V1.1, opt-in):** one `bbee_item_heat_regulator` definition (`6207001`,
   reserved range), **10 copies**, `useful`; copy *n* caps heat at `max(0, cap − cap/10·n)`.
   Selection is a deterministic cap-fill over `HeatPunishConf.san` with a data-driven priority;
   comfort effects follow `sanMin <= heat`. 0 copies = max; 10 copies = heat 0 but still Expert
   (6 phases). It is **not** a location gate and does not change #38.
7. **V1 item pool unchanged** (241 definitions / 360 placed copies). Enabling the ladder replaces
   10 trap copies (61→51) so the pool stays 360; dynamic N becomes
   `T + F = 14N − 132 + E`. World contract: `slot_data.difficulty_model`
   (`forced_max` | `progressive`) and `difficulty_steps`.
8. **Records:** max heat raises `actorMaxHeat`/`modeMaxHeat`, satisfies high-heat tasks, unlocks
   3B/Expert and may grant `HeatRewardConf` resources. These are game-side, not AP checks; audit
   the heat rewards against the `4001/4091/4092` firewall. Check identity (zones, bosses, clear)
   is unchanged; only the mode changes the clear's final phase.
9. **“Difficulty training” is the heat level ladder, not `GameSettingsTrain`.** `GameSettingsTrain`
   is skill training; `BattleTraining` is the tutorial (discovery 04). The newbie dungeon `1000`
   is Normal-only; Expert skips it, a soft Normal choice may still use it.
10. **POC validated 2026-11-25:** `BbEeDifficultyLockPoc` (throwaway, outside the repo) skips the
    tutorial (discovery 04), opens the lobby on a 0-run save (discovery 19 §4.7), force-enables
    the `IModeSelect` pedestal, and opens the editable heat screen. **Normal and Master are
    complete from the start** (Master starts at 50); regulators are shared, so 6 copies give
    Master a floor of 40. Expert uses the regulator **floor**. The POC accepts any Expert
    composition at or above the preset (up to the game max), and Master in `[preset, 50]`; it
    rejects totals below the preset. Save and exit on an invalid heat keeps the menu open with a
    native minimum-heat toast; Save and exit on a locked mode (F7/F8) shows `Mode not unlocked`
    and stays open. F1–F3 select/reinitialize modes, F4 opens the menu, F6 adds a regulator,
    F11 simulates a heat-lowering save. Menu-open saves preserve the currently viewed tab; F2 →
    Expert tab → Save now closes in Expert instead of reverting to Master.
    The override JS is in `difficulty_lock.js`,
    loaded by C# (project rule); C# writes `difficulty_lock_state.json` for hotkeys. See
    discovery 20 §12 and the POC README. The user ran and accepted the POC on 2026-11-25; the
    runtime findings are in discovery 20 §12.5. It does not grant a character and does not
    exercise the real AP item ledger, so the implementation issue still owns those paths.

### Previously — issue #38 — region graph and access rules: DONE (discovery).

Deliverable: [`docs/discovery/38-archipelago-regions.md`](docs/discovery/38-archipelago-regions.md)

Key results:

1. **Region model:** one region per `(character, zone)` plus shared regions — 102 character
   regions, 2 shared-boss regions, 10 mind bands, 42 crystal regions (with per-crystal gates),
   1 tactics region, 3 event regions and the menu → **~161 regions**
   (~120 if crystals collapse to one region). The 136 zone-boss checks live in their zone region;
   they do not need 136 regions. The graph is generated from the entitled actor set N.
2. **Access rules:** the character item unlocks its `Zone 1`; each `Zone n → n+1` edge requires
   `Zone n+1 Access` (shared across every character); zone 5 also needs Master/Expert and zone 6
   needs Expert. A `native_heat` proxy gates Master after any run and Expert after any clear;
   `forced_max` (#20) makes both available from the start. Mind level n needs `ceil(n/5)`
   Progressive Mind Upgrade copies; a crystal location requires its crystal item; tactics require
   a post-clear milestone. Potentials, traps, filler and DeathLink are not gates.
3. **Goal:** 3 distinct clears. Any single character can clear Normal (zones 1–4), so the goal is
   starting character + 2 character items + `Zone 2/3/4 Access`; no boss, mind, crystal, tactic,
   potential line, `Zone 5` or Expert is required.
4. **Sphere targets (conservative gates):** sphere 1 = 3 checks (starting character zone 1 + its
   two bosses); goal target by sphere 6–8; all character/zone items by 10–12; all 360 by ~15.
   The “honest” crystal/tactics model would put ~55 checks in sphere 1 and was rejected for
   pacing. The bands are validated by generation tests, not hard-coded.
5. **Defaults:** `accessibility: minimal` until #20, `full` after; `progression_balancing: 50`;
   no default `local_items`/`non_local_items`; `starting_character: random | <actorId>`;
   `death_link: false` (confirmed) and not logic. Dynamic N excludes unowned DLC (declared in the
   `dlc_owned` YAML option); ICEY/The Prisoner are included (verified to start a Breed run).
6. **Dynamic N budget:** locations = `15N + 105`; excluding an actor removes its 15 locations, its
   character item and its L potential lines, and absorbs the remainder in traps/filler
   (`T + F = 14N − 122 + E`), keeping items == locations.
7. **Validation:** static count/assignment tests, 100-seed generation across N=17/15/13 and
   `full`/`minimal`, logic-mutation tests, trap/DeathLink independence, manual seed review and
   the runtime acceptance list in §8.
8. **ICEY/Prisoner test POC:** `BbEeUnlockAllPoc` (throwaway, `/tmp/opencode/BbEeUnlockAllPoc`)
   was built and installed, then removed after the test. It granted all 17 actors, skipped the
   tutorial, opened the lobby, added Normal/Master/Expert, patched the pedestal gate and isolated
   writes under `Ap/`. **Result: ICEY `103701` and The Prisoner `103801` were usable in a Breed
   run**; `include_collab_characters` stays `true`.
9. **Confirmed:** crystal/mind economy is reachable and may be helped by currency-granting
   useful/filler items (#23 follow-up, not a region-graph change); `dlc_owned` is a
   player-declared YAML list; `death_link` defaults to `false`.

This supersedes the stale #38 context (10 zones per character, 3 bosses per character, 3 starting
characters).

### Previously — issues #23/#24 — V1 item and location lists: DONE (live table dump + per-seed pool composition).

**Issue #24 — V1 location list: UPDATED 2026-11-25** with 50 mind levels, 42 crystal unlock
locations and 136 per-character zone-boss checks.

**Model change (2026-11-25, owner decision):** the first character is
`slot_data.starting_character`, **not** a Bootstrap Character item or a `bbee_start` location.
The world draws it per slot (deterministic, independent, not necessarily unique), the other N−1
actors are the placed character items, and the mod grants it at the login seam with a
one-grant-per-save ledger. Consequently: **241 item definitions**, **360 placed items**, **360
locations**; item `6200018` and location `6307001` are retired. Rules:
[`23-archipelago-items.md`](docs/discovery/23-archipelago-items.md) §3.2; grant-path POC:
[`05-default-character-unlock.md`](docs/discovery/05-default-character-unlock.md) §6.6.

Deliverables:

- [`docs/discovery/23-archipelago-items.md`](docs/discovery/23-archipelago-items.md)
- [`docs/discovery/24-archipelago-locations.md`](docs/discovery/24-archipelago-locations.md)
- [`docs/data/23-item_catalog.csv`](docs/data/23-item_catalog.csv) — 241 definitions
- [`docs/data/23-potential_items.csv`](docs/data/23-potential_items.csv) — 171 normal lines
- [`docs/data/23-mind_crystals.csv`](docs/data/23-mind_crystals.csv) — 42 PC-pool crystals

Key results:

1. **The catalog is 241 item definitions; a V1 seed places 360 copies for 360 locations**
   (all game checks). Family counts: 17 character definitions (16 placed per seed; the 17th is
   `slot_data.starting_character`), 5 zone-access items, 171 normal
   potential lines, 1 Progressive Mind Upgrade (10 copies), 42 mind crystals, 3 trap tiers and
   2 filler kinds. Default composition:
   16 characters + 5 zone access + 171 + 10 + 42 + 61 traps + 55 filler = **360**. All 171 potential lines are
   included; no line is excluded.
2. **Locations: 360, all game events.** Breakdown: 102 zones + 3 shared zone-5/6
   bosses + 17 clears + **50** mind levels + 10 tactics thresholds + **136 per-character
   zone-boss checks** (17 × 8) + **42** mind-crystal unlock locations. Every location has a
   numeric AP location id in `6300000–6400000` (`docs/data/24-location_catalog.csv`).
3. **Zone access is progression:** 5 shared items, `Zone 2 Access` … `Zone 6 Access`
   (`6206001–6206005`). Zone 1 is free. Without the next zone's item, a run ends at the phase
   transition with a forced loss (no clear); a restored run in a locked zone ends at the next
   stage init. A Normal clear needs Zones 2–4; Zones 5–6 are Master/Expert-only. One receipt
   unlocks the zone for every character.
4. **N−1 randomized character items + `slot_data.starting_character`.** The
   world draws one starting actor per slot with a deterministic per-slot RNG from the entitled
   actors (17 minus unowned DLC) and publishes it as `slot_data.starting_character`; the mod
   grants it at the login seam, with a one-grant-per-save ledger (refuse a changed actor, repair
   a missing one, never fabricate one offline). The other N−1 character items
   are in the pool; the starting actor's item is precollected for logic only and never placed.
   This supersedes the 2026-11-25 Bootstrap Character item / `bbee_start` design and discovery
   05's fixed login grant.
5. **Mind: 50 levels / 10 progressive copies.** Live `ConsciousLevelConf` has **91 rows**;
   V1 caps the effective level at **50** (`min(raw, 5 × copies, 50)`). The six crystal slots
   still unlock at 5/10/15/20/25/30; levels 31–50 give attrs/effects but no new slot.
6. **Mind crystals are V1:** 42 items (usability gate) + 42 unlock locations. The PC pool is
   `Misc.consciousMisc.poolId = 2`, 42 crystals; 11 conf-only ids are excluded. First
   acquisition fires the location; a crystal level-up does not.
7. **Zone 1–4 bosses: 17 characters × 8 bosses = 136.** Each of zones 1–4 has a 50/50 pair:
   Watcher/Sweeper (350601/355202), Sand Serpent/Tree of Origin (353101/353001), Defiling
   Eye/Arakune (351601/352101), Nan-Fire Bite/Oread (356801/356201). A check fires when that
   character's run finishes the matching boss room; the game's boss records are global, so the
   checks are per-character live-edge only. The tactic-type family is documented but not V1.
8. **Potential lines: 171 normal `(actorId, orderId)` items; 17 order-99 damage lines stay
   unconditional.** Live `BaseActorPotentialConf` is 562 rows / 188 lines. Hazama orders 2 and
   3 share row `6606` and the icon (two items, one shared row), which is why the icon-group
   count is 187. Cross-line `preLabels` are expanded transitively by the mod.
9. **Traps: 3 tiers over the 15 pool-1 debuffs (owner decision).** `debuffPool = 1` is confirmed
   for individual dungeons 1000–1003/3000–3004. A trap receipt picks one of the 15 curses and
   applies it for **5 rooms**, **the rest of the zone**, or **the entire run**; default 61 copies
   (27/20/14). The AP layer owns expiry; replay never re-applies.
10. **Filler: Exchange Points and Repair Kit**, default 55 copies (28/27). The EP item grants
    +100 **Exchange Points (EP)** (`EBreedDungeonResType.Coin = 5`); the Repair Kit restores 50%
    max HP. Both are buffered in the `bbee_ap` ledger when received outside a Breed run and
    consumed at the next run boundary; a run end does not clear the buffer. Traps and filler
    absorb the remainder of the 360-item budget and can be reweighted by world options.
11. **Classification:** characters and zone-access items are `progression`; potential lines,
    mind copies and crystals are `useful`; traps `trap`; filler `filler`. The 3-clear goal needs
    3 characters and Zones 2–4 Access; it does not need bosses, mind, crystals, zone-boss checks,
    tactics thresholds, potential lines or Expert.
12. **Idempotency:** characters/lines/crystals/zone access are desired-state sets; the mind
    upgrade is a 0..10 counter; traps and filler are one-shot effects queued by stream index and
    never replayed from an `index: 0` stream. A save's progression is never converted into items
    on adoption.
13. **Stable keys and numeric ids:** every item has a numeric AP id in the catalog (`itemId`),
    in fixed ranges inside 6200000–6300000: 6200000+ characters, 6201000+ potential lines,
    6202000+ mind items, 6203000+ crystals, 6204000+ traps, 6205000+ filler, 6206000+ zone
    access. Keys are `bbee_item_character_<actorId>`,
    `bbee_item_potential_<actorId>_<orderId>`, `bbee_item_mind_upgrade`,
    `bbee_item_mind_crystal_<crystalId>`, `bbee_item_trap_<tier>`, `bbee_item_filler_ep|_heal`,
    `bbee_item_zone_access_<n>`; locations add `bbee_mind_level_1..50`,
    `bbee_mind_crystal_<crystalId>` and `bbee_<actorId>_zoneboss_<BossId>`. The world owns the
    ids and publishes `slot_data.item_ids` / `slot_data.location_ids`; append-only, never
    renumber/reuse. `6200018` (`bbee_item_bootstrap_character`) and location `6307001`
    (`bbee_start`) are retired and never reused; the starting character has no id.
14. **Live-table corrections:** `ConsciousLevelConf` is **91** rows (V1 cap 50);
    `BlessConf` is **336 rows / 39 invalid / 297 valid** (live series 1–7; no valid Universal).
    The `potential_dump.txt` is row-complete (562 rows, 17 damage rows, 545 normal rows).
15. **Open for the world:** the per-slot starting-character draw and the one-grant-per-save
    ledger rule, zone-access forced-loss presentation and transition gate, mind/crystal logic
    under `accessibility: full`, trap severity caps, DLC `dlc_owned` exclusion (the starting
    character must never be an unowned DLC actor), and the ICEY/Prisoner Breed acceptance test.

### Previously — issue #24 — V1 location list: DONE (updated 2026-11-25: 50 mind levels, 42 crystal locations, 136 zone-boss checks)


Deliverable: [`docs/discovery/24-archipelago-locations.md`](docs/discovery/24-archipelago-locations.md)

Key results:

1. **Zones are the same six depths for every character.** `BreedDungeonPhaseConf` is keyed by
   `(dungeonId, phaseIndex)` with no actor column; the PC single/newbie dungeons are `1000`/`1001`
   (maxPhase 4), `1002` (5) and `1003` (6). The theme is metadata; the phase-3 branches and the
   phase-5 New Explore variant are not extra locations.
2. **Completion is live and per run/phase; the save has no per-zone record.** The AP layer owns
   `(actorId, phaseIndex)` in AP state; the device is the `curPhaseInfo.finished` edge from
   discovery 07.
3. **The three bosses are shared content, not per-character game state.** `UpdateDungeonBossRecord`,
   `bossRecordMap`, `dungeonBossRecordMap`, `killedBosses` and the kill tasks are global; the
   detector is the room-finished edge with `roomType ∈ {6,21}` and the `BossId` whitelist
   `503301`/`503601`/`503401` from discovery 08.
4. **V1 model (adopted): 360 locations, no bootstrap location** — 17 × 6 zones + 3 shared
   zone-5/6 bosses + 17 clears + **50** shared mind levels + 10 shared tactics thresholds + **136**
   zone 1–4 boss checks (17 × 8) + **42** crystal unlocks. The first character is
   `slot_data.starting_character`, not a check, so the seed total is also 360. The per-character
   "3 zone-5/6 bosses per character" alternative (408) was rejected; §1.2/§4.4/§12 keep it for
   reference. The first-run newbie clear counts and the two special actors are included (owner
   decisions).
5. **Mind upgrades are locations and a progressive item.** The game's "Conscious" level is
   save-level (91 rows live; V1 caps at **50**); V1 adds 50 `bbee_mind_level_<n>` checks and one
   **Progressive Mind Upgrade** item with **10 copies**. Each copy raises the **effective** cap
   by 5; the raw level can rise, but only `min(raw, 5 × copies, 50)` is applied. 0 copies = no
   mind effect, but raw-level checks still fire.
6. **Mind crystals are V1:** 42 crystal items + 42 unlock locations. A first acquisition fires
   the location; the item gates usability. The PC pool is `Misc.consciousMisc.poolId = 2` with 42
   crystals; 11 conf-only ids are excluded.
6b. **Zone 1–4 bosses are V1:** 17 characters × 8 bosses = 136. Each zone has a 50/50 pair
    (Watcher/Sweeper, Sand Serpent/Tree of Origin, Defiling Eye/Arakune, Nan-Fire/Oread). The
    game's boss records are global, so the checks are per-character live-edge only. Tactic-type
    checks are documented but not V1.
7. **Clear is winning quit + finished final phase, per character** (discovery 09); it is
   independent of the V1 bosses. Victory remains a goal, not a location (discovery 10).
8. **Stable keys are `bbee_<actorId>_zone_<n>`, `bbee_<actorId>_zoneboss_<BossId>`,
   `bbee_boss_<BossId>` (shared zone 5/6), `bbee_<actorId>_clear`, `bbee_mind_level_<n>` and
   `bbee_mind_crystal_<crystalId>`.** The world owns the numeric AP ids and publishes the
   key→id map in `slot_data`; the plugin never guesses numbers. Append-only versioning.
9. **Idempotency is AP-server state, not the save.** `session.Locations.AllLocationsChecked` is
   authoritative; a session set absorbs wrapper+poll double-fire; restore adoption is baseline
   based. The game's aggregate records and `consciousInfo.level` are corroboration/adoption only.
10. **Reachability:** zones 1–4 on Normal, zone 5 on Master/Expert, zone 6 on Expert; Susanoo on
    Master phase 5 (and an Expert phase-6 config variant), Take-Mikazuchi/Izanami on Expert phase 6.
    The native game gates Master/Expert behind heat; #20's forced-maximum-difficulty design is the
    dependency that makes all six zones reachable from the start. Mind levels are save-level and
    need the progressive items to be effective.
11. **Tactics collected is V1.** The `blessSelect` collection has **298 valid tactics in the
    dump (297 live)** (335
    rows, 37 invalid; 198 single + 100 dual). V1 adds **10 shared thresholds, one every 15
    tactics up to 150**: `15`, `30`, `45`, `60`, `75`, `90`, `105`, `120`, `135`, `150`
    (`bbee_tactics_<n>`; no `all` check). The count is save-global; adoption sends every
    threshold `<= current` once.
    `UnlockBless` bulk-fill is excluded/adopted, not fired as N events.

### 2026-11-25 — starting-character grant POC (throwaway; validated on the owner's profile)

A second POC (`BbEeBootstrapPoc`, built outside the repo, no AP namespace, no firewall) granted a
character **after login** with the production shape and pressed F7/F8/F9. The session ended with
**6 selectable actors** = 3 DLC auto-grants + 1 quest-1 `Item 4001` purchase + the 2 POC grants,
which is exactly the discovery 05 §2.3/§2.4 model. Rules confirmed:

1. **Post-login character items work without a restart.** `AddResource(Gm, 0, BaseActor)` +
   `RC.UpdateChanges(GetChangePack().list)` suffices; this is the seam for every per-seed
   character item and for the `slot_data.starting_character` grant.
2. **A duplicate grant is a no-op** (`before=1 after=1` on the second F7); ownership is a
   keyed map (`baseActorPack.dict`), one entry per actor.
3. **Server and client views agree** (`baseActorPack.dict` vs `DB.BaseActor`), so "count equal"
   is a cheap post-grant assertion.
4. **Both vanilla leaks reproduced live**: 4 characters would exist on an AP save before any
   item → the discovery 05 §4 firewall (DLC `CheckActor` grants + `4001/4091/4092`) is a V1
   prerequisite for the one-character-per-slot contract.
5. **The starting character still grants at the login seam**, because zero owned actors hides
   `BtnConfirm`, even though later grants are fine.

Details: [`docs/discovery/05-default-character-unlock.md`](docs/discovery/05-default-character-unlock.md) §6.6;
model in [`docs/discovery/23-archipelago-items.md`](docs/discovery/23-archipelago-items.md) §3.2.

### 2026-11-25 — adoption-preview POC (throwaway, read-only; validated on the user's save)

A temporary plugin read the live save through `ModelPlayer`/`ClientCustomData`/`Xlsx` and printed
which V1 keys adoption would send: no writes, no model mutations, no network. Results are in
[`docs/discovery/24-archipelago-locations.md`](docs/discovery/24-archipelago-locations.md) §15.7.
Rules sharpened by the run:

1. **Tactics: live valid set is 297, not the dump's 298.** Fixed thresholds are unaffected, but
   the count must come from `BlessConf.All.filter(!invalid)` at runtime. The save had 73
   collected → `15/30/45/60` (4 checks), confirming the 15-step boundary.
2. **Mind: clamp to 30.** The save's raw `consciousInfo.level` was **32**, above the 30-row
   table; adoption must use `min(raw, 5 × copies, 30)`. With no `bbee_ap` ledger it adopted 0
   checks, which validates "no progressive items → no mind effect" on real data.
3. **Boss records are keyed by the stage-key string** (`Stage05/boss_suea`), not an integer;
   `parseInt` reads `SceneStageBase.Get(NaN)` and silently finds nothing. Variants
   (`boss_suea`/`boss_sueam`) resolve to the same `BossId` (503301) = one location.
4. **`killedBosses` alone is insufficient**: the save had an empty list but 15
   `bossRecordMap` entries; only the record maps corroborated Susanoo (`503301`).
   `randomedBoss` proves an encounter, not a kill.
5. **Clears: require `finishTimes > 0`**, not key presence: `actorRecordMap` held actors with
   0 finishes. The save corroborated 2 clears (`100301`, `103401`).
6. **Zones stay non-adoptable** (no per-zone save record), as designed.

Save summary: 7 owned actors, 73/297 tactics, raw mind 32 (effective 0), 1 V1 boss (Susanoo),
2 clears, 0 zones → 4 adoptable + 3 corroborated = 7 of 162 candidates. Not covered:
Take-Mikazuchi/Izanami, a non-empty `bbee_ap` ledger, a live threshold crossing and Expert
phase-6 records.

### Previously — issue #22: Archipelago client (DONE — discovery + live POC)

**Issue #22 — Archipelago client: DONE (discovery + live POC).**

Deliverable: [`docs/discovery/22-archipelago-client.md`](docs/discovery/22-archipelago-client.md)

Key results:

1. **Stack:** embed `Archipelago.MultiClient.Net` 6.7.1 (net6.0, MIT). Validated under BepInEx
   `6.0.0-be.793` / .NET `6.0.7` / Wine `11.0` against AP `0.6.8`: the plugin folder DLLs
   (`Archipelago.MultiClient.Net.dll`, `Newtonsoft.Json.dll`) load and
   `System.Net.WebSockets.Client` is already in the game runtime. The package's `Newtonsoft.Json`
   `11.0.0.0` and the game interop `13.0.0.0` coexisted without a binding failure.
2. **Handshake:** use `CreateSession(new Uri("ws://…"))` (or `wss://`); the `(host, port)`
   overload probes `wss://` first and causes a server-side `400` on every connect. Subscribe to
   `Socket.PacketReceived`/`SocketClosed` **before** login, call
   `TryConnectAndLogin(..., ItemsHandlingFlags.AllItems, requestSlotData: true)`, validate
   seed/slot/team/slot_data, then consume the raw `index: 0` replay. Login returns before the
   replay is processed; an empty stream sends no `ReceivedItems` packet at all on AP 0.6.8.
3. **Threading:** packet callbacks run on background threads (observed T7/T42/T43/T84); a Unity
   `Update` pump drains a `ConcurrentQueue` on T1. Connect and blocking sends run on workers.
   `SendPacket`/`SendPacketAsync` **never complete on a closed socket** (confirmed), so the
   sender needs a timeout and session invalidation; `CompleteLocationChecksAsync` is not a
   completion signal.
4. **Reconnect:** the library has none; the mod owns a state machine with backoff. `SocketClosed`
   fired **twice** for one close, so transitions must be idempotent. `InvalidSlot`/`InvalidGame`/
   `InvalidPassword`/`IncompatibleVersion` are terminal; `ErrorCodes=[]` +
   `Errors=["Connection timed out."]` is a transient network failure.
5. **Persistence:** BepInEx config (host/port/TLS/slot/password), `Ap/ap-session.json`
   (seed/slot/team identity, #6) and the in-save `bbee_ap` ledger (cursor, #17). Connection state
   is ephemeral and never saved.
6. **POC:** `BbEeApClientPoc` (SHA-256 `e405f5eb…f98a041`) connected, sent location checks,
   received live items, force-disconnected, reconnected and replayed `index=0`, with every step
   logged with thread IDs. Console tests covered wrong slot/game/password/version, a down server,
   an explicit `ws://` URI and the closed-socket send hang. The POC and its config/log folder were
   removed from `BepInEx/plugins`/`config` after validation; evidence is outside the repo.
   Not verified: TLS/`wss://`, a live server kill while connected in-game, a real AP world room,
   team > 0, high latency/packet loss, large replays, plugin unload and the DeathLink/hint/victory
   paths through the client facade.

### Previously — issue #14: in-game UI (DONE — discovery + user-validated POC)

Deliverables:

- [`docs/discovery/14-in-game-ui.md`](docs/discovery/14-in-game-ui.md)
- [`docs/reference/14-ui-poc-implementation.md`](docs/reference/14-ui-poc-implementation.md) — reusable POC implementation notes for production.

Key results:

1. **The game UI is uGUI + TextMeshPro, managed by `NOAH.UI.UIManager`.** Windows are
   prefabs with a `UIWindowBase` C# component and a `JsInjector`/`BindingObject`; the manager
   owns the canvas roots, window cache, 20 canvas sorting layers and the normal/overlay
   roots. UI Toolkit is present but unused. `Plugin.cs` is the bare BepInEx stub: there is
   no existing mod UI pattern.
2. **IMGUI is the wrong layer.** Unity composites Screen Space - Overlay canvases **after**
   IMGUI, so an `OnGUI` panel draws behind the game's own UI. V1 must use uGUI. This
   supersedes the "IMGUI overlay" wording in discoveries 06 and 21 (corrected there).
3. **Recommended injection:** a root `DontDestroyOnLoad` `ScreenSpaceOverlay` canvas
   (`sortingOrder` 30000) with `CanvasScaler` using `UIManager.GetReferenceResolution()` and
   TMP with `TMP_Settings.defaultFontAsset`. The normal V1 chip/toasts are display-only (no
   `GraphicRaycaster`, no raycast targets, no second `EventSystem`); the POC's modal
   configuration/log/hint extensions add a raycaster and blockers deliberately.
4. **Native channels:** `WindowUtil.QueueMessages` (MessageRoller) for 2–4 s toasts with
   dedupe/batching, and `WindowUtil.ShowDialogOK/YesNo` (`DialogBox`) for blocking
   decisions. `DialogBox` is gamepad-navigable and input-modal; `MessageTipWithAudio` is a
   guide channel and must not be used.
5. **V1 surface:** title/save-select/lobby status chip, in-run status dot (text chip off by
   default), F1 read-only details panel, native item/location/trap/DeathLink/connection
   toasts, native DLC/adoption/victory dialogs. No pause-menu injection, no custom
   interactive uGUI, no game prefabs, no per-slot save label.
6. **Scene handling:** `UIManager` persists but windows are recycled/destroyed per scene;
   `FloatingUI` clears its children on `PreSceneUnload`; use
   `NOAH.Scene.SceneManager.PostSceneLoad`/`PreSceneUnload`, rebuild/revalidate the root
   canvas, never cache scene/window refs, and hide the chip/F1 while a blocking
   dialog/loading/movie window is on top (a topmost custom canvas may be above the native
   `DialogBox`).
7. **Input:** display-only overlay cannot steal input; gamepad decisions go through the
   native dialog. A future interactive panel must either join `InputGroup`/`InputGroupRoot`
   or isolate the game with `LockFlag.ScriptRequire | LogView` plus disabling active
   `InputGroup`s (the validated POC recipe); a plain uGUI button is not gamepad-navigable.
8. **Implementation shape:** create an `ApUiHost` MonoBehaviour from
   `Plugin.AddComponent<ApUiHost>()` (BepInEx IL2CPP `BasePlugin` is not a MonoBehaviour),
   drain a thread-safe event queue on the main thread, and use an `Eval<string>` Puerts
   bridge for native toasts/dialogs (the #17 `Eval<object>` failure applies). The csproj
   will need interop references (`Assembly-CSharp`, `UnityEngine.UI`, `Unity.TextMeshPro`,
   `Localization`) with `Private=false`; never commit game assemblies.
9. **The throwaway `BbEeUiPoc` was validated by the user** on 2026-11-23 (DLL
   `dist/BbEeUiPoc.dll`; feature-validated hash `ea0be12b…dd42d4`, final documented build
   `1df9fe7a…dfb693` with a post-test `PostSceneLoad` re-lock for the modal log). It builds
   the runtime uGUI overlay, a pre-main-menu configuration screen (server URL, password
   masked/not saved, slot name), full input isolation, item-type-coloured Received/Sent/Hints
   logs, a modal hint search with case-insensitive autocompletion, a native received-item
   toast, and a chip that hides during Breed runs. Reusable implementation notes:
   [`docs/reference/14-ui-poc-implementation.md`](docs/reference/14-ui-poc-implementation.md).
   The POC plugin/config/source were removed after validation; the reference is the source of
   truth.

### Previously — issue #13 — traps: DONE (discovery + runtime POC).

Deliverable: [`docs/discovery/13-traps.md`](docs/discovery/13-traps.md)

Key results:

1. **Traps belong in the game's own run-debuff list, not in `BuffMgr`.** Store a
   `BuffRound` in `ModelBreedDungeon.buffInfo.sanDebuffsRound`; the game re-applies it at every
   room through `BattleBreed.applySanBuffs()` and the individual HUD lists it.
   `eventDebuffsRound` auto-expires but is not shown in the individual HUD; `BuffMgr` buffs
   are room-scoped because the player actor is rebuilt per room.
2. **The game ships a curated 15-entry individual debuff pool** (pool 1): MP recovery down,
   enemy HP/armor up, damage taken up, intermittent damage, fewer rewards, etc. This is the
   safe V1 trap catalog. The 8501+ challenge/heat debuffs (stun, HP-to-5%, all negatives) are
   out.
3. **`sanDebuffsRound` is run-persistent** (`modeRound.effectRound = 999`, no automatic
   decrement, saved with the dungeon), so the AP layer owns the room budget and must remove
   the entry when the trap expires. The final 8027 retest removed it cleanly after two rooms
   (`TRAP_EXPIRED created=true removed=true`); the earlier duplicate bug (now fixed) had left a
   second copy behind.
4. **Runtime POC passed** on a Master Noel run (`100301`, dungeon `1002`): injected 8016
   (ShopPriceUp) → next room had San trigger `{id:80161, blessId:8016, source:8}` →
   persisted across rooms → expired after two rooms; injected 8017 (HpRecoveryDisable) and
   removed it cleanly. No crash, no save corruption.
5. **Critical pitfall (second retest):** the model and run `buffInfo` can be different objects
   that **share the same `sanDebuffsRound` array**. An object-level check is not enough; writing
   both doubles the entry. The duplicate causes
   `BreedDungeonSanBuffLevelConf ... (buffId, level) 8027, 2` and raises the effect level.
   Treat the model list as authoritative, dedupe by `buffId`, assign the model list to the run
   copy, and remove all AP-owned rows by `buffId`. Also: off-pool `8016`/`8017` have no
   localized `TriggerName_`/`TriggerDesc_` and render as `Trigger_<id>`; use pool-1 debuffs on
   the HUD path.
6. **Lifecycle:** queue trap items in the `bbee_ap` ledger; add **buff** traps at the room-finish
   boundary (`ModelBreedDungeon.UpdateBuffInfo`, before `BuildFinishRes`) so the room-clear HUD
   confirms them and `applySanBuffs()` activates them next room; apply **direct** effects at the
   next `breedStageInit` postfix; expire by room budget; run end `ModelBreedDungeon.clear()`
   resets everything. Never apply from the socket callback, in the lobby/prep/menu, or after
   `run.dungeon.finished`. HUD: the first `RefreshSanBuffsAndRoomBuff()` only
   initializes/collapses the list; call it a second time (and show a `Trap: <name>` toast) if a
   direct effect needs immediate confirmation.
7. **Definitions:** game buff ids and effects in a mod `traps.json` (embedded + config
   override); AP world owns item names/weights and publishes `slot_data.trap_items`; never
   send `buffId` from the world.
8. **Final display/error retest passed (8027):** F10 queued → room-clear application → exactly
   one `8027` row in model/run → San trigger `{id:80271, source:8}` in the next room →
   `TRAP_EXPIRED removed=true`. `LogOutput.log` had **zero** `BreedDungeonSanBuffLevelConf`
   errors and **zero** `TriggerName_80271`/`TriggerDesc_80271` warnings. The HUD confirmation is
   on the room-clear screen by design (the game renders the named list there; the effect starts
   next room).

The POC passed; the plugin is removed from `BepInEx/plugins` and evidence is kept outside the
repo.

### Previously — issue #17: exactly-once item receipt (DONE — discovery; live stream not run)

**Issue #17 — exactly-once item receipt: DONE (discovery; live stream not run).**

Deliverable: [`docs/discovery/17-item-receipt-idempotency.md`](docs/discovery/17-item-receipt-idempotency.md)

Key results:

1. **Every connect is a full replay from index 0.** The server sends
   `ReceivedItems { index: 0, items: start_inventory + all_received }` at login, on `Sync`
   and on an `items_handling` change; non-zero indexes only carry live tails after that.
   `send_index` is per connection and reset on reconnect. There is no client
   acknowledgement and no "continue at the last acknowledged index".
2. **The library cannot dedupe the replay.** `Archipelago.MultiClient.Net` 6.7.1 re-fires
   `ItemReceived` for every item on an `index: 0` resync; its
   `previouslyReceived.Contains(item)` is reference equality because `ItemInfo` has no
   `Equals`. `AllItemsReceived` is also an unordered `ConcurrentDictionary.Values` snapshot.
   Consume `session.Socket.PacketReceived` + `ReceivedItemsPacket` instead, and keep an
   ordered in-memory stream.
3. **The cursor must live inside the save.** `ModelClientCustomData.customData` is a
   game-supported `map<string, bytes>` (field 16) inside the 30-model `DataSave`; a real AP
   save decoded with the game's `NewbieTutorial`/`PvpPlayed` keys proves the container
   round-trips. Unknown `DataSave` messages are dropped on load/save, so a new model would
   need invasive patches.
4. **Config / mod JSON / `ap-session.json` are mirrors, not authority.** They do not roll
   back with the save, so an older save would have a newer cursor and skip items. That is
   exactly the failure the issue describes.
5. **Store a cursor + prefix hash, not the full list.** The hash detects a server rollback,
   a regenerated world or a different server with the same stream length. Apply the tail;
   use desired-state operations for characters/lines/currency/helpers; queue traps by
   stream index.
6. **Adoption replaces replay.** A new save (`isNew=true`) applies the full stream. An
   existing save without a ledger rebuilds progression sets, skips one-shot effects, sets
   the cursor to the current stream length and warns. Identity/hash/short-stream mismatches
   block.
7. **Save ordering:** apply state and update the ledger in one main-thread JS turn, refresh
   `DB.ClientCustomData` (the whole-object mirror) and call
   `TsDataSaveManager.Instance.ManualSave()` at the batch boundary; do not rely on the
   async autosave. No write-ahead journal is needed: the cursor and state share the save.

Runtime POC A passed on 2026-11-23: the `Poc/` namespace save round-tripped `bbee_ap`
across a relaunch, the full replay applied zero items (`REPLAY_SKIP cursor=5 stream=5`), a
continuation applied exactly one, gap/duplicate were dropped, a shorter stream and a changed
prefix hash blocked, adoption rebuilt the line set without replaying effects, and
`U.SetClientData` did not clobber the key (`CLOBBER_OK`). Still not run: a live AP stream
(needs #22), the autosave/`ManualSave` overlap, import/inherit, multiple AP slots and server
rollback. The POC also found two implementation constraints: install the JS applier before
the save-select screen (a fixed 25 s delay is too late; a late install falls back to
adoption plus `slot_data` starting character), and use `Eval<string>` in the C# pump
because `Eval<object>` hit a Puerts generic-method-store failure (§7.4). The fixed POC's
timing check passed: `[POC] install` preceded `[IR] LOADED`, with no late-install fallback.

### Previously — issue #12: DeathLink (DONE — discovery + runtime POC; boss path not verified)

Deliverable: [`docs/discovery/12-deathlink.md`](docs/discovery/12-deathlink.md)

Key results:

1. **A death is a final self HP-zero, detected at `BattleBreed.NotifyPlayerDie`.** A reborn
   (`ActorAttrMgr.RebornRemain`) revives the player instead of ending the run; the game's
   `m_AlreadyNotifiedPlayerDie` gives the edge once-per-actor semantics. The C# equivalent is
   `BattleBase.NotifyPlayerDie` (`deadPl == PlayerSelf`, `triggerScript != false`,
   `BattleJsClass == "GamePlay/Battle/BattleBreed"`).
2. **`Quit(LoseQuit)` is not a death signal.** The API-error give-up and the internal
   forced-loss path (`MannulBattleLose`) share it. The retail pause menu has no "End" button:
   it offers **Abort** (`MenuQuit`) and **Return to title** only.
3. **The forced death has two paths:** `BattleJs.Instance.MannulBattleLose()` in a live fight,
   and `BattleBreedRun.Quit(LoseQuit)` in rest/shop/event rooms, reward selection and the
   boss-death show. Both bypass `NotifyPlayerDie`, so neither echoes.
4. **Gate the kill on the run:** `BattleClassName == "BattleBreed"`, a run instance, and
   `run.dungeon.finished == false`. An already-cleared run is dropped; before the final reward,
   a death is a normal loss.
5. **Loop prevention is structural:** send only from `NotifyPlayerDie`, never send from `Quit`,
   never forward a received link. A received death sets a `suppress` marker before the kill and
   clears it only when the next run starts; a local death while suppressed is never sent.
6. **AP client:** `Archipelago.MultiClient.Net` 6.7.1 — `session.CreateDeathLinkService()`,
   `EnableDeathLink()`, `SendDeathLink(new DeathLink(source, cause))`, `OnDeathLinkReceived`;
   the `"DeathLink"` tag at login; socket events are off the Unity main thread.
7. **Incoming message:** exactly `DeathLink received from {source}`; the raw AP `cause` is only
   for other games' clients.
8. **No soft lock:** a forced death is the normal `LoseQuit` ending (`dead=1`, `finished=0`,
   result screen, lobby). It is not a clear and cannot advance victory.

The user retest passed: fight kill, paused kill, rest/shop/event, reward selection, pause
**Abort**, pause **Return to title**, the production message, natural-death send and the
no-echo marker. The **boss-death / final-reward** path is the only untested in-run state and is
an implementation acceptance test. The POC was removed afterwards; `BepInEx/plugins` is clean
again. The implementation issue is next (§10 of the document).

### Previously — issues #8/#9/#10: boss defeat, run clear and victory (DONE — discovery + runtime POC)

Deliverables:

- [`docs/discovery/08-boss-defeat.md`](docs/discovery/08-boss-defeat.md)
- [`docs/discovery/09-run-completion.md`](docs/discovery/09-run-completion.md)
- [`docs/discovery/10-victory-condition.md`](docs/discovery/10-victory-condition.md)

Key results:

1. **Only three boss rooms are V1 boss locations.** Susanoo `503301` (family `5033`,
   `boss_su*`), Take-Mikazuchi `503601` (family `5036`, `boss_ta`) and Izanami `503401`
   (family `5034`, `boss_mi`). Ordinary phase bosses (Sweeper, NAN-FIRE BITE, Reki, Nine the
   Phantom, …) must be filtered out. The boss signal is the room's `finished` flag
   (`Boss`/`FinalBoss` room type), resolved through `SceneStageBase.BossId`.
2. **A clear is a winning quit plus a finished final phase.** `Quit(WinQuit=1|Phase6FinalQuit=3)`
   with `dungeon.finished` (or `currentPhase >= maxPhase && curPhaseInfo.finished`); the server
   re-derives `finished` in `BreedDungeonBalance` and only then writes `finishTimes`. Death is
   `LoseQuit` + `dead=1`; manual quit is `MenuQuit` + `manualQuit=true`; neither records a clear.
3. **Runtime POC:** a full Master run with Noel Vermillion (`actor=100301`, dungeon `1002`)
   produced exactly one
   `RUN_CLEAR`, server `finished=1`, `SERVER_RUN_RECORD finished=1`, and Susanoo
   (`Stage05/boss_sueam`, `BossId=503301`). A death run produced `LoseQuit`, `newDead=1`,
   `finished=0`, `SERVER_RUN_RECORD finished=0`. A pause-menu quit produced `manualQuit=1`
   and no record. The tracker stayed `{"cleared":[100301],"victorySent":false}`.
4. **Victory:** `ArchipelagoSession.SetGoalAchieved()` sends
   `StatusUpdatePacket { Status = ArchipelagoClientState.ClientGoal }` (status 30). Guard with
   the per-seed+slot `clearedActors` set, a persisted `victorySent` flag, and
   `DataStorage.GetClientStatus(slot) == ClientGoal` on reconnect. The clear location is sent
   before the goal. Lowering the POC threshold to 1 produced `VICTORY_REACHED ... source=load`
   and the next launches produced `victory already sent (load), no resend`.
5. **POC God mode:** Breed-only, 5× HP loss on monsters and no HP loss for the player
   (`PlayerObjType.MainHero`); `F8` toggles it and `godmode.off` is a file fallback. The first
   F8 build polled input inside the 1 Hz tick; after fixing it to poll every frame, session 3
   confirmed `GODMODE toggled ON/OFF (F8)`.
6. **Still pending:** runtime kills of Take-Mikazuchi/Izanami, the real
   3-distinct-character count, restore adoption/timeout/alt-F4, and the real AP call (`#22`).

The POC (`BbEeRunPoc`) was removed from `BepInEx/plugins` after session 3; the evidence
(logs, table dump, tracker and the exact DLL) is archived outside the repo.

### Previously — issue #11: potential selection is server-generated; gate the candidate pool (DONE)

Deliverable: [`docs/discovery/11-potential-selection.md`](docs/discovery/11-potential-selection.md)
— offer pipeline, line model, `fillDamagePotential` leak, UI capacity, leak inventory and
implementation checklist.

Key results (tables + JS + in-game probe):

1. **Potentials have no persistent unlock flag.** `BaseActorPotentialConf` has no reader for
   `unlockTotalCount`; `preLabels` is a per-run prerequisite filter; the save's
   `potentialSelectList` is history, not an unlock gate. AP must own the line set.
2. **The line is `(actorId, orderId)`.** Every group shares one name/icon and the HUD groups
   by `orderId[0]`; 171 normal lines plus 17 damage lines (`orderId = 99`). One AP item per
   normal line is the recommended mapping.
3. **The authoritative gate is server-side.** `ModelBreedDungeon.refreshPotentialReward` →
   `OrderPotentialRandomGenerator.RandomAllOrderPotential` builds the reward list; the client
   only renders it and sends an index. Hiding cards after build is not a gate.
4. **`fillDamagePotential` is a separate leak.** It injects the actor's damage potential when
   the filtered pool has fewer than 3 eligible rows; a pool-only filter is not enough.
5. **The UI has three fixed slots.** `BattleChoosePotential` supports 3/2/1 rewards with empty
   non-selectable cards; never pass 0. The sampled count is
   `Misc.potentialRandomMisc.potentialRandomCount = 3`.
6. **Runtime result:** with the pool restricted to Ragna's Inferno Divider line, the probe
   returned `[5303,5340]` and `damageLeaked=true`; with `5303` owned it returned three
   follow-ups and no damage row; a live Noel offer had `rewards=3`, `slots=3`, `locks=[0,0,0]`.
7. **Forced-offer POC:** replacing Noel's sampler result with `[5521,5522,5523]` rendered
   exactly three Dash cards (`rewards=3`, `slots=3`). This confirms the server sampler is the
   authoritative control point for what the UI shows.

The probes (`BbEePotentialProbe`, `BbEeForceDashPoc`) were removed; `BepInEx/plugins` is
empty again.

### Previously — issue #3: character unlocking is a paid conversion, not a story unlock (DONE)

Deliverable: [`docs/discovery/03-character-unlock.md`](docs/discovery/03-character-unlock.md)
— persistence (server pack + client mirror), every `BaseActor` write path, the conversion
rows, the grant API, the layered block strategy, the unlock side effects and a scoped
potential-lines section.

Key results (tables + JS + fresh AP save POC):

1. **Ownership is one save model.** `ModelPlayerNewBaseActorPack.baseActorPack.dict[actorId]`
   (`STBaseActor {id, timestamp}`); `BaseActorConf.unlocked = 1` is only a config flag. The
   client reads a separate mirror, `DB.BaseActor`, filled by `RC.Init` at login and updated
   by `RC.UpdateChanges`. A server grant is invisible to the hero select until the change
   pack is applied.
2. **The only player-facing unlock is a conversion.** Hero select →
   `HandleApiResourceConvert` → `HandleStateLimitConvert` → `CostResource(370)` +
   `AddResource(370, BaseActor)`. All 17 character rows are `StateLimit`, cost `4001` ×1
   (or `4091`/`4092` for ICEY/Prisoner), `maxConvertNum = 1`, counted in
   `extraState.resConvertState`. No quest/story/zone path grants an actor.
3. **Grant API:** `AddResource(..., STResource{BaseActor, id, 1})` runs the vanilla
   `ChangeBaseActor` with all side effects. At `Login` the response applies it; after login
   call `GetChangePack()` then `RC.UpdateChanges(list)`. Duplicates are no-ops (`delta 0`,
   no transfer list in this build).
4. **Block at the handler and at `AddResource`.** `HandleApiResourceConvert.post` for any
   conversion whose result contains a `BaseActor` (before cost/grant), plus a `BaseActor`
   firewall gated by an AP allow flag (covers DLC `CheckActor`, remote unlock, GM/debug).
   Keep `CostResource`, the `CheckActor` revoke branch and the #5 token firewall.
5. **Side effects on PC:** `GetMbaseActor` has 0 task rows; `UnlockP0BaseActor` is task 3059
   (ICEY linkage achievement, no reward); `UnlockMbaseActor` is quest 1006 (Mobile only);
   Platinum's `BASEACTORUNLOCK_PT` grants its avatar/skin; 4 music tracks unlock at 5/8
   owned non-special actors.
6. **Potentials have no persistent unlock.** Static `BaseActorPotentialConf`, per-run offer
   pool filtered by labels; the only persistent structure is the per-actor
   `potentialSelectList` history. AP potential items need offer-pool interception or a
   direct in-run grant — separate issue.
7. **Runtime result (fresh `Ap/` save):** the unblocked conversion unlocked `100101`
   server-side while `DB.BaseActor` stayed at 3 (the split is real); the blocked conversion
   of `102901` returned an error with the token untouched; the AP grant of `103701` produced
   `db=4`, `fake103701=owned`, task 3059 `1→2`; the duplicate stayed at one actor; the
   persisted save owns `100101/100401/101401/102201/103701`, `4001 = 1`, and
   `resConvertState[100101] = 1`. Vanilla `Save/` untouched.

The POC (`BbEeCharacterUnlockPoc`) was removed; `BepInEx/plugins` is empty again. The test
save tree is `Ap.issue3-test-20261122` outside the repo.

### Previously — issue #5: no character is unlocked by default (DONE)

Deliverable: [`docs/discovery/05-default-character-unlock.md`](docs/discovery/05-default-character-unlock.md)
— the corrected starting state, every character/currency source, the enforcement design and
the POC results.

Key results (table extraction + JS code + runtime POC on a fresh AP save):

1. **No character is granted on a fresh PC save.** `PlayerInitRes` has no active
   `BaseActor` row on retail PC; its `PlotDialogue1` row grants a plot fragment, 200 coins
   and an `Item 4001` with **count 0** (a UI placeholder, not a token).
2. **Hibiki is a tutorial fixed hero, not an owned character.** `window/login.js` creates
   `BattleTutorial` with `HeroID = 102901`; no `ChangeBaseActor`/`BaseActor` grant is
   associated with it. This is why the old issue assumed she was unlocked.
3. **The "1 token at start" is quest 1's reward.** `QuestConf` id 1 (`NpcDialog`, reward
   `Item 4001` ×1) is taken by `GetCurrentQuestInfo` and handed in by the intro sequence
   (`EResourceChangeReason.Quest = 680`). Clearing only at save creation misses it.
4. **Installed DLC characters are the only real default unlock.** `CheckActor` grants every
   actor whose `contentTag` is unlocked and `needInit=true`; the POC dropped Rachel
   `100401`, Hazama `101401` and Bullet `102201` (Naoto was not installed).
5. **The zero-character UI is intentional.** `GetListSeedHero` marks unowned actors `fake`;
   the hero select selects the first non-fake actor or index 0, hides `BtnConfirm` and shows
   the unlock button. The mod must grant the starting character before the prep room.
6. **Enforcement that worked.** Filter `BaseActor` grants with
   `EResourceChangeReason.PlayerInitialize` and `Item 4001/4091/4092` in
   `ModelPlayer.AddResource`; clear currency and grant the `starting_character`
   (POC: `102901`) in the `Login` postfix with a non-`PlayerInitialize` reason; block
   `HandleApiResourceConvert`. `CheckActor`'s revoke branch still runs.
7. **Runtime result.** Fresh `Ap/` save: `owned=102901`, `analyzer=0`, tutorial skipped,
   DLC auto-grants dropped, quest 1's `4001` dropped. The persisted save owns only `102901`,
   has an empty item pack, `quest1=Reward`, and a started newbie run with
   `actorId=102901`; the vanilla `Save/` tree was untouched.
8. **Starting-character options:** only **Random** and **Player chosen**; there is no
   vanilla default. Hibiki is a normal possible choice.

The POC (`BbEeCharacterDefaultPoc`) was removed; `BepInEx/plugins` is empty again. The test
save tree was moved to `Ap.issue5-test-20261122` outside the repo.

### Previously — issue #21: DLC ownership (DONE)

Deliverable: [`docs/discovery/21-dlc-entitlement.md`](docs/discovery/21-dlc-entitlement.md)
— entitlement API, DLC→character table, every enforcement point, probe results and the
early-warning flow.

* `SdkManager.IsDlcInstalled(ulong)` is the entitlement check (owned and installed on
  Steam); `U.GetActorDLCId` picks the platform id from `BaseActorConf`.
* Four PC DLC characters: Rachel `100401`, Hazama `101401`, Bullet `102201`, Naoto
  `103101`, each with its own pack.
* `lockByDlc` only means "DLC actor"; use `ActorUtil.IsDlcLock` or `IsDlcInstalled`.
* `CheckActor` auto-grants installed DLC and revokes actors whose pack is missing; run
  entry rejects locked actors with `EErrorCode.Dlclimit = 650`.
* `ApiResourceConvert` has no DLC check; the hero-select UI is the only DLC gate.
* The mod should block a seed whose `starting_character`/`dlc_characters` are not owned;
  the AP world can only validate a self-declared `dlc_owned` list.

### Previously — issue #19: unlock game features without story progress (DONE)

Deliverable: [`docs/discovery/19-unlock-game-features.md`](docs/discovery/19-unlock-game-features.md)
— gate inventory, lobby table, quest/dialogue traps, character economy audit, re-derive
matrix, validation results and implementation checklist.

Key results (static analysis + read-only probe + write MVP):

1. **The Breed loop needs no story unlock.** Runs, save slots, the character menu, the
   potential selection and Normal/Master modes do not read quest or dialogue state. The
   only fresh-save lobby locks are `F02R` (newbie-side bounds), `F1_2Achievement` (camera
   region) and `PlotFragmentLock` (story boxes). The run entrance, mode pedestal and prep
   teleporter are on the reachable side of the `F02R` clamp (x ≥ -9.5; they are at
   x ≈ 32/20/151).
2. **The fully open lobby variant was validated.** On a 0-run save the MVP skipped the
   tutorial, wrote the main chain 1–8/61 plus quest 2000 as `Reward` **directly** (no
   `HandIn`), finished dialogue 30000, refreshed the client quest DB, patched the pedestal
   gate, and reached `LockParts=[]`, `LockPlotFragment=false`. The user confirmed the
   station, run/prep, character selection, potential selection and pedestal worked.
3. **No AP item was granted.** `Item 4001` stayed 0; the MVP did not hand out analyzers or
   story rewards. The test save already owned 3 actors (not character-empty), so the
   Hibiki-grant branch was not exercised.
4. **The real conflict is the character economy.** Characters are bought with
   `Item 4001` (default), `4091` (ICEY) or `4092` (Prisoner) via the prep-room
   `ApiResourceConvert` path. Ten quests award `4001`; no quest/task reward grants a
   `BaseActor`. #5 must supply the starting character and #3 must block the conversion.
5. **`LobbySwitchConfig` has 12 PC rows**; two are dead (missing guide ids), and
   `EnterBreedLock`/`HeatSystemUnlock`/`LockHeat` are unused. The floor-2 elevator is gated
   by `elevator2fRequireTask = "8_3|8_4"` (quest 8).
6. **Quest flags are fragile**: `Finished` is demoted on load if targets are unmet;
   `CheckQuestStatus` auto-hand-ins earlier main quests; `QuestDebug` is a no-op on PC;
   `FinishAllDialogue` is all-or-nothing. The MVP avoided the cascade by writing the chain
   in order to `Reward`.
7. **Boot-time implementation traps**: the client quest DB is fetched before
   `GetStatusFromServer` (call `QuestNetWorkHandler.GetQuests()` after writes);
   `ManualSave` is `TsDataSaveManager.Instance.ManualSave()` (not the class); a
   server-side character grant needs `ResourceChange.RC.UpdateChanges`; the pedestal needs
   the `GetTotalBreedTimes` patch, not a fake run record.
8. **No completed-save path**: `CreateInitDataSave` is empty; `InheritArchive` copies
   progression (including characters); `gameFinished`/`newGameRound` are dead fields.

The MVP and probe were removed; `BepInEx/plugins` is clean again. Persistence across a
relaunch was not explicitly re-tested (autosave rewrote slot 2 after the MVP).

## Done recently

- **#16 — Breed gate: Co-op verified** (discovery update):
  [`docs/discovery/02-breed-mode-detection.md`](docs/discovery/02-breed-mode-detection.md)
  §7.1 — Co-op `BattleJsClass` is `GamePlay/Battle/BattleCoopBreed`,
  `BattleBreedRun.SilentInstance` stays `null` while the base getter is present, no leak
  into a following individual run, and the `Open_PveTeamMatch` quest-6 `Reward` entry
  gate. Team Breed is deferred to
  [#48](https://github.com/Magelon-png/BBEeArchipelagoMod/issues/48) (V1.1); the probe
  was throwaway and is not committed.
- **#37 — Universal Tracker support** (discovery):
  [`docs/discovery/37-universal-tracker.md`](docs/discovery/37-universal-tracker.md)
  — the tracker is UT, not a mod UI; YAML-less = `ut_can_gen_without_yaml` +
  `re_gen_passthrough`; the starting character must be a precollected `code is None`
  event; `slot_data` additions and the `forced_max`/`native_heat` split; drift checks
  and the validation plan.

- **#20 — difficulty model** (discovery): [`docs/discovery/20-difficulty-model.md`](docs/discovery/20-difficulty-model.md)
  — two axes (mode + heat); max = Expert + heat level 10 + all punish levels; model override
  (`heatRecord`/`SetHeatLevelAndEffectRecord`), read-only `HeatMenu`, next-run-only application;
  clear/mode dependency (Normal zone 4 vs Expert zone 6) keeps #38's goal valid via a soft mode
  lock; V1.1 10-copy Progressive entropy reduction ladder (`6207001`, `useful`), item budget and validation plan.
  Throwaway `BbEeDifficultyLockPoc` **validated on the user's save 2026-11-25**: tutorial/lobby
  unlock, pedestal force-enable, editable heat screen, shared regulator floor (Expert + Master
  after 5), save-and-exit validation and mode preservation. External JS (`difficulty_lock.js`) is
  loaded by C#; F6 regulators, F7/F8 mode locks, F11 zero-heat simulation. Runtime findings in
  discovery 20 §12.5.
- **#38 — region graph and access rules** (discovery): [`docs/discovery/38-archipelago-regions.md`](docs/discovery/38-archipelago-regions.md)
  — one region per (character, zone) plus shared boss/mind/crystal/tactics regions; character
  item → zone chain, shared `Zone 2..6 Access`, native-heat proxies for Master/Expert, mind
  bands, conservative crystal/tactics gates; 3-clear goal logic; sphere targets; dynamic-N
  item/location budget; `accessibility: minimal` until #20; ICEY/The Prisoner verified in a
  Breed run.
- **#23 — V1 item list** (discovery + live table dump): [`docs/discovery/23-archipelago-items.md`](docs/discovery/23-archipelago-items.md)
  — 241 definitions, 360 placed items for 360 locations, 16 placed
  character items + `slot_data.starting_character`, 5 zone-access items, all 171 potential lines, 10 mind
  copies (cap 50), 42 mind crystals,
  3 trap tiers (61 copies), 2 filler kinds (55 copies); starting-character selection and
  resilience, zone-access lock,
  classification, beatability, idempotency, stable numeric AP item ids (6200001–6206005) and
  location ids (6300001–6306042), and the `ConsciousLevelConf` 91-row / `BlessConf` 297-valid
  corrections. Mind
  crystals are V1 (items + locations). V1 derived tables in `docs/data/23-*.csv`.
- **#24 — V1 location list** (discovery): [`docs/discovery/24-archipelago-locations.md`](docs/discovery/24-archipelago-locations.md)
  — six same-for-all zones per character, 3 shared bosses (`BossId` whitelist), winning-quit
  clear per character, 50 shared mind levels, 10 shared tactics thresholds (every 15 up to 150),
  136 zone-boss checks and 42 crystal unlocks, AP-server idempotency, world-owned numeric ids
  via `slot_data`; adopted 360 locations, no bootstrap location (shared zone-5/6 bosses), 408
  per-character-zone-5/6-boss alternative rejected. Validated by a read-only adoption-preview POC on the
  user's save (2026-11-25, §15.7): live valid tactics 297 (not 298), the old mind clamp, boss
  record keys are stage-key strings, clears need `finishTimes > 0`, zones cannot be adopted.
- **#22 — Archipelago client** (discovery + live POC): [`docs/discovery/22-archipelago-client.md`](docs/discovery/22-archipelago-client.md)
  — `Archipelago.MultiClient.Net` 6.7.1 embedded in the plugin, explicit ws/wss URI,
  subscribe-before-login, raw `index: 0` replay, main-thread pump, connect/send workers,
  reconnect/backoff and error mapping, config + `ap-session.json` + in-save ledger split, and a
  local AP 0.6.8 test harness.
- **#14 — in-game UI** (discovery + user-validated POC): [`docs/discovery/14-in-game-ui.md`](docs/discovery/14-in-game-ui.md)
  and [`docs/reference/14-ui-poc-implementation.md`](docs/reference/14-ui-poc-implementation.md)
  — uGUI + TMP + `NOAH.UI.UIManager`, no IMGUI (Overlay composites after it), runtime overlay
  canvas + native toasts/dialogs, V1 surface, scene/lifetime rules, and the validated
  configuration/log/hints POC with its reusable implementation notes.
- **#13 — traps** (discovery + runtime POC): [`docs/discovery/13-traps.md`](docs/discovery/13-traps.md)
  — run-debuff `sanDebuffsRound` vehicle, 15-entry individual debuff pool, room budget,
  apply/expiry lifecycle, identity pitfall, `traps.json` contract.
- **#17 — exactly-once item receipt** (discovery; source + offline save): [`docs/discovery/17-item-receipt-idempotency.md`](docs/discovery/17-item-receipt-idempotency.md)
  — full replay from index 0, library replay-event trap, in-save `customData` ledger,
  cursor + prefix hash, desired-state items, adoption and failure matrix.
- **#12 — DeathLink** (discovery, static analysis): [`docs/discovery/12-deathlink.md`](docs/discovery/12-deathlink.md)
  — final-death hook (`BattleBreed.NotifyPlayerDie`), forced death (`MannulBattleLose`),
  state gate (`BattleState == Run`), no-echo design and AP client wiring.
- **#8/#9/#10 — boss/clear/victory detection** (discovery + runtime POC):
  [`08-boss-defeat.md`](docs/discovery/08-boss-defeat.md),
  [`09-run-completion.md`](docs/discovery/09-run-completion.md),
  [`10-victory-condition.md`](docs/discovery/10-victory-condition.md) — three-boss whitelist,
  room-finished boss signal, winning-quit clear rule, AP goal packet and double-send guard.
- **#11 — potential selection** (discovery + runtime probe): [`docs/discovery/11-potential-selection.md`](docs/discovery/11-potential-selection.md)
  — server-generated offers, `(actorId, orderId)` lines, `fillDamagePotential` leak, fixed
  3-card layout, AP filter design and leak inventory.
- **#3 — character unlock mechanics** (discovery + runtime POC): [`docs/discovery/03-character-unlock.md`](docs/discovery/03-character-unlock.md)
  — server pack vs `DB.BaseActor`, the `StateLimit` conversion table, `ChangeBaseActor`
  grant API, handler + `AddResource` block, unlock side effects, potential-line notes.
- **#5 — no default character** (discovery + runtime MVP): [`docs/discovery/05-default-character-unlock.md`](docs/discovery/05-default-character-unlock.md)
  — zero owned actors, quest 1's token, DLC auto-grant, `AddResource` firewall and AP
  starting-character grant.
- **#21 — DLC entitlement** (discovery, runtime-verified): [`docs/discovery/21-dlc-entitlement.md`](docs/discovery/21-dlc-entitlement.md)
  — `SdkManager.IsDlcInstalled`, four DLC characters, `CheckActor` grant/revoke,
  `Dlclimit` run gate, blocking early-warning flow.
- **#19 — story-free unlock** (discovery + MVP): [`docs/discovery/19-unlock-game-features.md`](docs/discovery/19-unlock-game-features.md)
  — Breed loop is story-free; fully open lobby validated with targeted `Reward` writes;
  character-currency audit.
- **#4 — tutorial handling** (discovery): [`docs/discovery/04-tutorial-skip.md`](docs/discovery/04-tutorial-skip.md)
  — flags, login gate, supported skip, achievement 9101.
- **#7 — zone completion** (closed via PR #25): [`docs/discovery/07-zone-completion.md`](docs/discovery/07-zone-completion.md)
  — zone = run phase, completion on `curPhaseInfo.finished`, 6 depth zones per character.
- **#6 — save isolation** (discovery + MVP): [`docs/discovery/06-save-isolation.md`](docs/discovery/06-save-isolation.md)
- **#2 — Breed mode detection** (discovery): [`docs/discovery/02-breed-mode-detection.md`](docs/discovery/02-breed-mode-detection.md)

## Next

0. [#70](https://github.com/Magelon-png/BBEeArchipelagoMod/issues/70) — runtime integration
   framework (JS bridge/lifecycle/event bus/Breed gate) and #72 — AP client facade. They are
   the next foundation issues after #69/#71.
1. [#48](https://github.com/Magelon-png/BBEeArchipelagoMod/issues/48) — Team Breed
   runtime exclusion (V1.1): requires online PvE matchmaking with a second player;
   append the Team rows to discovery 02 §7.2 and remove the remaining static-only
   caveat. The #16 probe shape already logs `BattleTeamBreedRun.SilentInstance`.
2. Create the #20 implementation issue from discovery 20 §3/§6/§9: login/run-start heat force
   (`heatRecord.currentLevel`, `SetHeatLevelAndEffectRecord`), mode availability + default Expert,
   read-only `HeatMenu`/`HeatChooseDifficulty` flow, save interception, `ManualSave`, and the
   runtime acceptance list (max-heat run, mid-run receipt, Normal clear, restore, heat-reward
   audit). Decide `lock_mode` (soft default) and whether the V1.1 regulator ladder is enabled.
   POC validated 2026-11-25 (discovery 20 §12.5); carry the runtime findings (pedestal check,
   editable screen + save guards, shared floor, mode-preserving saves) into the production applier.
2. [#44](https://github.com/Magelon-png/BBEeArchipelagoMod/issues/44) — 100-seed simulation and
   sphere-band validation for the #38 region graph: deterministic harness, `docs/data/38-seed_simulation.csv`,
   measured bands across N=17/15/13 and `full`/`minimal`. The stale #38 context is superseded by
   [`38-archipelago-regions.md`](docs/discovery/38-archipelago-regions.md).
2. Create the Archipelago client implementation issue from discovery 22 §10: `ApClient`
   facade/state machine, explicit ws/wss URI, subscribe-before-login, raw item stream,
   main-thread pump, connect/send workers, reconnect/backoff, error mapping, config +
   `ap-session.json` + identity validation (coordinate with #14/#17/#12/#10/#21).
3. Validate the discoveries 02/03/04/05/06/07/08/09/10/11/12/13/14/17/19/21/22/23/24, then
   pick the next discovery issue.
4. [#98](https://github.com/Magelon-png/BBEeArchipelagoMod/issues/98) — DeathLink
   implementation from discovery 12 §10: `NotifyPlayerDie` send hook, the two receive paths
   (`MannulBattleLose` in a fight, `Quit(LoseQuit)` in rest/reward/boss show), no-echo
   suppression, main-thread pump, and the acceptance tests (§8) — including the untested
   boss/final-reward `dungeon.finished` boundary.
5. Create the boss/clear/victory implementation issue from discovery 24 (location keys and
   shared-boss decision) and discoveries 08/09/10: room-finished boss watcher with the 3-boss
   whitelist, `OnRunCleared` at the winning `Quit`, per-seed+slot clear set,
   `SetGoalAchieved()` behind `IVictoryReporter`, and the reload guard using the discovery 22
   status/DataStorage async API.
6. Create the zone-location implementation issue from discovery 24 §6/§7 and discovery 07 §13:
   JS wrappers, baseline/adopt, poll fallback, AP-state dedupe (6 zones per character, depth
   1–6).
7. Create the tutorial-skip implementation issue from discovery 04 §12: postfix on
   `GuideManager.GetStatusFromServer`, mirror `BattleTutorial.SkipTutorial`, grant
   achievement 9101.
8. Create the V1 bootstrap implementation issue from discovery 19 §5.5/§11 and discovery 23
   §3.2: choose minimal vs fully-open variant, tutorial skip, targeted quest/dialogue writes,
   `GetQuests` refresh, the `slot_data.starting_character` grant at the login seam with the
   one-grant-per-save ledger (no bootstrap location, no bootstrap item), pedestal patch,
   `ManualSave`, and fresh-save acceptance (coordinate with #3/#5/#20/#21).
9. Create the item-receipt implementation issue from discovery 17 §10 and discovery 23 §9:
   packet-level `ReceivedItems` stream, in-save `bbee_ap` ledger with cursor + prefix hash,
   desired-state applier (characters/lines/mind count), the 3-tier trap and filler
   one-shot queues, `LoadData`/`UnloadData` wrappers and adoption UI
   (coordinate with #11/#13/#22/#23 and the AP world item design).
10. Create the character-application implementation issue from discoveries 03 §12 and
    05 §9: conversion handler block + status patch, `BaseActor` firewall with an AP allow
    flag, token firewall + login cleanup, `slot_data.starting_character` grant with
    `GetChangePack`/`RC.UpdateChanges` and the ledger guard, DLC cross-check and existing-save
    adoption (coordinate with #5/#21/#22/#23).
11. Create the potential-line implementation issue from discovery 11 §12: server-side
    `RandomAllOrderPotential` pool filter + `fillDamagePotential` gate, one item per normal
    line, `preLabels`/cross-line policy and `FesActorUtils.Generate` `init` handling
    (coordinate with #23).
12. Create the traps implementation issue from discovery 13 §9: `traps.json`, the in-save
    trap ledger, `breedStageInit` prefix/postfix, identity-safe `sanDebuffsRound` add/remove,
    room budget, safety caps, HUD refresh, pool-1 debuff acceptance and the #17 adoption rule
    (coordinate with #17/#22 and the AP world item names).
13. Create the in-game UI implementation issue from discovery 14 §10 and
    [`docs/reference/14-ui-poc-implementation.md`](docs/reference/14-ui-poc-implementation.md):
    reuse `ApUiHost`/`ApUiOverlay`, the white-sprite `Image` recipe, the
    `ScriptRequire | LogView` + `InputGroup` isolation, the item-type log, the autocompleting
    hint search with `HintRequested`, the received-item toast, the Breed chip predicate,
    `ui_strings.json`, BepInEx config and interop references (coordinate with #22/#17/#13/
    #12/#10/#21/#6).
14. Create the AP world definition issue from discovery 23: 241 item definitions with the
    360 placed-copy seed pool (16 characters + 5 zone access + 171 lines + 10 mind
    copies + 42 crystals + 61 traps + 55 filler), numeric item ids from `docs/data/23-item_catalog.csv`
    (`itemId`, ranges 6200001–6206005), the per-slot starting-character draw,
    `slot_data.starting_character` / `characters` / `item_ids` / `item_keys` / `location_ids` /
    `trap_items` / `zone_access_items`, the precollected-for-logic starting item,
    `dlc_owned` exclusion, item classification, and the 3-character goal
    logic (Zones 2–4 required).
    Include the 360 locations (50 mind, 136 zone-boss, 42 crystal). Keep counting the
    live `BlessConf` set (297); the re-extraction already explained the dump's 298 (no key
    impact).

## Later

- Additional collection locations (tactic series, hidden potential combos, bestiary, areas,
  challenge records): [`docs/discovery/24a-additional-location-candidates.md`](docs/discovery/24a-additional-location-candidates.md)
  — candidate catalog only, not V1 (tactics total is already V1).
- DLC validation at connect + `slot_data` contract (#21 implementation)

## Fast context retrieval

| What | Where |
|---|---|
| Machine-specific paths | `CONFIG.md` (**never commit**) |
| Project memory / decisions | `SESSION LOG.md` |
| V1 scope | `docs/V1 milestones.md` |
| V1 acceptance / release evidence | `docs/reference/91-v1-acceptance.md` |
| Plugin architecture / extension guide | `docs/architecture.md` |
| Player install / play guides | `docs/guides/installation.md`, `docs/guides/playing.md` |
| Mod release packaging | `tools/release/README.md` |
| Mod implementation plan (V1) | [#68](https://github.com/Magelon-png/BBEeArchipelagoMod/issues/68) + issues #69–#91 |
| AP world implementation plan (V1) | [#66](https://github.com/Magelon-png/BBEeArchipelagoMod/issues/66) + issues #50–#65 |
| V1 item list / pool budget / traps / starting character | `docs/discovery/23-archipelago-items.md` |
| Item definitions (239) | `docs/data/23-item_catalog.csv` |
| Potential line items (171) | `docs/data/23-potential_items.csv` |
| Mind crystals (42) | `docs/data/23-mind_crystals.csv` |
| Zone 1–4 boss table (8) | `docs/data/24-zone_bosses.csv` |
| Location catalog (356, with ids) | `docs/data/24-location_catalog.csv` |
| In-game UI / overlay / toasts / dialogs | `docs/discovery/14-in-game-ui.md` |
| Save isolation / `Ap/<seed>` / sidecar | `docs/reference/71-save-isolation.md` |
| AP client / session / threading / reconnect | `docs/discovery/22-archipelago-client.md` |
| `slot_data` contract / DLC entitlement / drift | `docs/reference/73-slot-data-dlc-drift.md` |
| V1 location list / mind levels / shared-boss model | `docs/discovery/24-archipelago-locations.md` |
| Region graph / access rules / sphere targets | `docs/discovery/38-archipelago-regions.md` |
| Difficulty model / heat training / progressive ladder | `docs/discovery/20-difficulty-model.md` |
| Additional location candidates (series/combo/bestiary) | `docs/discovery/24a-additional-location-candidates.md` |
| Reusable UI POC implementation (config/log/hints, input isolation, pitfalls) | `docs/reference/14-ui-poc-implementation.md` |
| Breed mode discovery | `docs/discovery/02-breed-mode-detection.md` |
| Boss defeat / 3-boss whitelist | `docs/discovery/08-boss-defeat.md` |
| Run clear / quit modes / save records | `docs/discovery/09-run-completion.md` |
| AP victory call / double-send guard | `docs/discovery/10-victory-condition.md` |
| DeathLink / death hook / forced death | `docs/discovery/12-deathlink.md` |
| Exactly-once item receipt / in-save ledger | `docs/discovery/17-item-receipt-idempotency.md` |
| Traps / run debuffs / debuff pool | `docs/discovery/13-traps.md` |
| Breed God mode test cheat (5× / invincible) | `docs/reference/god-mode.md` |
| Character unlock / persistence / blocking | `docs/discovery/03-character-unlock.md` |
| Potential selection / lines / offer gating | `docs/discovery/11-potential-selection.md` |
| Default character / starting character | `docs/discovery/05-default-character-unlock.md` |
| Tutorial flags / skip | `docs/discovery/04-tutorial-skip.md` |
| Save format / isolation | `docs/discovery/06-save-isolation.md` |
| Zone completion / phases | `docs/discovery/07-zone-completion.md` |
| Story-free unlock / character economy | `docs/discovery/19-unlock-game-features.md` |
| DLC entitlement / unusable DLC characters | `docs/discovery/21-dlc-entitlement.md` |
| Game IL2CPP assemblies | `dlls/` (151 dummies, metadata only, no method bodies) |
| Decrypted game JS | `<game>/BepInEx/config/BBEntropyEffectMinimalRepro/js_dump/` (1,034 modules) |
| Reference material | external `BBEntropyEffectPlugin` checkout — local path in `CONFIG.md` |

### Key technical facts (short version)

- Engine: Unity IL2CPP + Puerts/V8. Game logic is **JavaScript**, not C#.
- The game UI is **uGUI + TextMeshPro + `NOAH.UI.UIManager`** (prefab windows with a
  `UIWindowBase` C# component and a `JsInjector`/`BindingObject`). Do **not** build the V1 AP
  overlay with IMGUI: Unity composites Screen Space - Overlay canvases after `OnGUI`, so
  IMGUI draws behind the game's UI. Use a runtime uGUI overlay + the native
  `WindowUtil.QueueMessages` toasts and `DialogBox` dialogs (discovery 14).
- Validated UI POC constraints: a runtime `Image` with no sprite does **not** render (assign a
  1×1 white sprite + a game UI material); a one-shot `ScriptRequire` input lock is cleared by
  the title flow (use `ScriptRequire | LogView`, re-apply, and disable `InputGroup`s); there is
  no C# `BattleBreedRun` (use `BattleBase.Cur.BattleContextBase.BattleJsClass.Contains("Breed")`
  for the Breed chip hide). See
  [`docs/reference/14-ui-poc-implementation.md`](docs/reference/14-ui-poc-implementation.md).
- The JS is NOAH-encrypted; it can only be read through the game's own
  `Js.RuntimeLoader.ReadFile`, hence the `js_dump` folder.
- The C# assemblies in `dlls/` are Il2CppInterop dummies: full type/member/enum
  metadata, no method bodies. They are enough to find types and hook targets, **not**
  behaviour.
- `BattleJsClass` (`GamePlay.BattleContextBase`) is the game's own string enum of
  battle modes and is the cheapest reliable mode signal. Co-op Breed is runtime-verified
  to use `GamePlay/Battle/BattleCoopBreed` and only `BattleBreedRunBase.SilentInstance`
  (never `BattleBreedRun.SilentInstance`); Team Breed is static-only until #48. The
  Co-op/Team entry buttons are hidden until quest 6 reaches `Reward`
  (`GameFuncExclude.Open_PveTeamMatch`).
- Puerts may run several environments (`JsEnv.jsEnvs`). In the verification sessions
  only one of them exposed the game modules, so a JS probe must iterate all of them.
- Save slot files have **no version field**; a corrupt/missing slot is treated as a new
  save by `ServerModel.Load` after `ArchiveStrategy.ValidateArchive` had its chance to
  restore a backup.
- A Breed run is a sequence of phases ("depth levels"); `phaseIndex` is the depth id and
  `phase.finished` is the zone signal. Older phase objects are scrubbed when the next
  phase opens. The six zones are the **same for every character** (`BreedDungeonPhaseConf`
  has no actor column); Normal `1001` has 4 phases, Master `1002` 5, Expert `1003` 6.
- Boss content is **shared**: the same `BossId`s appear for every character and the game's
  `bossRecordMap`/`killedBosses`/kill tasks are global. Adopted AP model: 3 shared boss
  locations (`bbee_boss_503301/503601/503401`) + 6 zones + 1 clear per character + 49 Mind
  levels (2..50) + 10 tactics thresholds + 136 zone-boss checks + 39 crystal checks = 356
  locations (no bootstrap location: the start character is `slot_data`, not a check). The
  rejected per-character zone-5/6 boss model would be 408
  and requires Expert on all 17. Save records are keyed by the **stage-key string**
  (`Stage05/boss_suea`), not an integer; resolve with `SceneStageBase.Get(rawKey)` and follow
  `RelatedSceneName`. `killedBosses` can be empty while `bossRecordMap` has kills; use the record
  maps first, `randomedBoss` is encounter-only. Clears need `finishTimes > 0`, not key presence.
- Tactics: `dungeonInfo.record.blessSelect` is the save-global collection (`blessId → highest
  quality`; `>0` = collected). `BlessConf` has 335 rows, 298 valid in the offline dump but
  **297 in the live build** (2026-11-25 POC); count the live `BlessConf.All.filter(!invalid)`.
  V1 uses 10 thresholds, one every 15 tactics up to 150
  (`bbee_tactics_15/30/45/60/75/90/105/120/135/150`; no `all` check).
  Hook `ModelPlayer.UpdateBlessRecord` or poll the DB; adoption sends thresholds `<= current`
  once; `UnlockBless` bulk-fills and must be excluded/adopted, not fired as N events.
- Mind/“Conscious” is save-level: `consciousInfo.level` (live table 91 rows; V1 cap **50**) is
  applied at run start via `GetConsciousLevelAttr`; V1 adds **50** `bbee_mind_level_<n>` checks
  and one **Progressive Mind Upgrade** item with **10 copies**. Effective level is
  `min(rawLevel, 5 × copies, 50)`: the raw save value can exceed 50 (table 91 rows), so the 50
  clamp is mandatory; 0 copies = no attrs/effects, but raw-level checks still fire. Level
  locations fire on the **raw** level (capped at 50); adoption sends the raw prefix once.
- Mind crystals are **V1** (2026-11-25 review): 42 crystal items (usability gate) + 42 unlock
  locations. The PC pool is `Misc.consciousMisc.poolId = 2`; 11 conf-only ids are excluded.
  The 136 zone 1–4 boss checks are per character; the game's boss records are global, so they
  are live-edge only. The 3 zone-5/6 bosses remain shared.
- `BattleBreedRunUtil` is a **named export** (`exports.BattleBreedRunUtil`), not a
  default export; a JS wrapper that resolves `.default` silently does nothing.
- AP client: embed `Archipelago.MultiClient.Net` 6.7.1 (net6.0) + its `Newtonsoft.Json` next to
  the plugin; it loads under BepInEx IL2CPP and `System.Net.WebSockets.Client` is in the game
  runtime. Use `CreateSession(new Uri("ws://…"))` (or `wss://`); the `(host, port)` overload
  probes `wss://` first, causing a server-side 400. Subscribe to `Socket.PacketReceived` **before**
  `TryConnectAndLogin(..., ItemsHandlingFlags.AllItems, requestSlotData: true)`; the login call
  returns **before** the `index: 0` replay. An empty stream sends **no** `ReceivedItems` packet
  on AP 0.6.8. Socket callbacks run on background threads; drain a `ConcurrentQueue` on the Unity
  thread. The library has **no reconnect**; own the state machine and discard the session.
  `SocketClosed` can fire twice per close. `SendPacket`/`SendPacketAsync` **hang forever** on a
  closed socket (confirmed); use a sender worker + bounded timeout and raw `LocationChecksPacket`s.
  `DataStorage` synchronous getters block up to 2 s and throw if called from the packet thread;
  use the async variants. Terminal errors (`InvalidSlot`, `InvalidGame`, `InvalidPassword`,
  `IncompatibleVersion`) stop retrying; `ErrorCodes=[]` + `Errors=["Connection timed out."]` is a
  transient network failure.
- AP item receipt: every connect is a full `ReceivedItems { index: 0 }` replay; there is no
  ack. Persist the cursor in the save, in `ModelClientCustomData.customData["bbee_ap"]`
  (field 16 map), not in config/sidecar. The 6.7.1 `ItemReceived` event re-fires every item
  on resync (no `ItemInfo.Equals`), and `AllItemsReceived` is a `ConcurrentDictionary`
  snapshot with no order contract; consume `session.Socket.PacketReceived` and keep an
  ordered in-memory stream + prefix hash. Apply desired-state sets/counts where possible,
  queue traps by stream index, and `ManualSave()` after a batch. A foreign/lost ledger is
  **adoption** (sets only, no effect replay), not a replay.
- Traps: use a `BuffRound` in `ModelBreedDungeon.buffInfo.sanDebuffsRound` from the game's own
  15-entry individual debuff pool (pool 1); `BattleBreed.applySanBuffs()` re-applies it every
  room and the HUD lists it. `sanDebuffsRound` never auto-expires (`effectRound = 999`), so
  the AP layer owns the room budget. `eventDebuffsRound` auto-expires but is not in the
  individual HUD; `BuffMgr` buffs are per actor/room. `ModelBreedDungeon.Instance.buffInfo`
  and `BattleBreedRun.SilentInstance.dungeon.buffInfo` can be the **same object** early in a
  run — insert once and remove all owned entries, or duplicates raise the
  `ShopPriceUp`/`HpRecoveryDisable` level. Apply at `breedStageInit` (prefix for buffs,
  postfix for direct effects); queue outside a run; skip `run.dungeon.finished`.
- DeathLink send edge: `BattleBreed.NotifyPlayerDie(dead, killer)` with
  `dead == Battle.PlayerSelf`; a reborn (`ActorAttrMgr.RebornRemain`) revives instead of
  ending the run. Forced death: `MannulBattleLose` in a live fight, `Quit(LoseQuit)` in
  rest/reward/boss-show; both bypass `NotifyPlayerDie`. Gate on
  `BattleClassName == "BattleBreed"`, a run instance and `run.dungeon.finished == false`.
  Do **not** send from `Quit(LoseQuit)` (API error + internal forced loss). A received death
  sets a suppress marker before the kill, cleared only at the next run; the in-game message is
  `DeathLink received from {source}`.
- Lobby gating is data-driven (`LobbySwitchConfig` → `GuideUtils.GetGuideLockStatus` →
  `BattleLobbyLockSwitch`); `EnterBreedLock`/`HeatSystemUnlock` are unused in this build.
- Characters are unlocked with `Item 4001`/`4091`/`4092` in the prep-room hero select, not
  by story flags; `CheckActor` re-derives DLC actors on login, **auto-grants** installed DLC
  characters and **revokes** them (and clears their active run) when the pack is missing.
- Ownership is `ModelPlayerNewBaseActorPack.baseActorPack.dict[actorId]`; `DB.BaseActor` is a
  separate client mirror filled by `RC.Init` and updated by `RC.UpdateChanges`. The hero
  select reads `DB.BaseActor`, so a server grant needs the change pack applied.
- The conversion is `HandleApiResourceConvert` → `HandleStateLimitConvert` (17 character rows,
  `4001` ×1 or `4091`/`4092`, `maxConvertNum = 1`). Block it at the handler; pair it with a
  `BaseActor` firewall at `ModelPlayer.AddResource` (AP allow flag) so DLC/remote/GM grants
  cannot leak either.
- Potentials have **no persistent unlock flag**: `unlockTotalCount` has no reader and
  `potentialSelectList` is history only. The line is `(actorId, orderId)`; the HUD groups by
  `orderId[0]`. Gate the **server** candidate pool at `RandomAllOrderPotential` (temporary
  `ActorPotentialPool` swap) and gate `fillDamagePotential` separately (it injects the
  `orderId = 99` damage row when the filtered pool has fewer than 3 rows).
- The potential selection window has **three fixed card slots**; 3/2/1 rewards are supported
  with empty non-selectable cards, and 0 must never reach it. The sampler count is
  `Misc.potentialRandomMisc.potentialRandomCount = 3`; the client sends only the card index,
  so hiding cards after build is not a gate.
- A fresh PC save owns **no character**: `PlayerInitRes` has no active `BaseActor` row. The
  tutorial Hibiki (`102901`) is a fixed `HeroID`, not an owned actor. The "1 token at start"
  is quest 1's `Item 4001` ×1, handed in by the intro sequence; `PlayerInitRes` only
  creates a 0-count entry. Suppress game-init grants at `ModelPlayer.AddResource`
  (`BaseActor` + `PlayerInitialize`, and `Item 4001/4091/4092`) and grant the first
  character from `slot_data.starting_character` at login with a non-`PlayerInitialize` reason
  (discovery 23 §3.2; one grant per save, guarded by the ledger).
- DLC ownership is `SdkManager.IsDlcInstalled(ulong)`; `U.GetActorDLCId(actorId)` picks the
  platform id from `BaseActorConf`. `lockByDlc` only means "DLC actor", not "DLC missing";
  use `ActorUtil.IsDlcLock` or `IsDlcInstalled`. Run entry rejects locked actors with
  `EErrorCode.Dlclimit = 650`.
- Quest `Reward` is stable across login; quest `Finished` can be demoted, and
  `CheckQuestStatus` auto-hand-ins earlier main quests (with rewards). Write the chain in
  order to `Reward` to avoid the cascade.
- At the `GetStatusFromServer` seam the client quest DB is already loaded: after a quest
  write, call `QuestNetWorkHandler.GetQuests()` before the lobby is created.
- `TsDataSaveManager.ManualSave` is an instance method (`Instance.ManualSave()`); a
  server-side character grant needs `ResourceChange.RC.UpdateChanges(list)` for
  `DB.BaseActor`; the mode pedestal needs the `GuideUtils.GetTotalBreedTimes` gate patch.
- V1 item budget (#140): **356 locations = 356 pool items** (all game checks). The catalog
  is 239 definitions; 16 placed character items + `slot_data.starting_character`, all 171
  potential lines, one `Progressive Zone Access` item (5 copies, the first one early), 10
  mind copies, 42 crystals, plus traps/filler. Every item has a numeric
  AP id (`itemId`, 6200001–6206006; `slot_data.item_ids`) and every location a numeric AP
  location id (`locationId`, 6300001–6306042; `slot_data.location_ids`). No character
  is pre-collected; the start character is granted at login from `slot_data` and precollected for
  logic only (never placed). Retired: item `6200018`, location `6307001`.
- The live `ConsciousLevelConf` has **91 rows**; the V1 **50-level** cap is a design cap
  (`min(raw, 5 × mind copies, 50)`), not a table limit. `BlessConf` live is 336 rows / 39
  invalid / 297 valid; never hard-code 298. The 136 zone-boss checks are per character, live-edge
  only; the tactic-type idea is documented but not V1.
- Region graph (#38): one region per `(character, zone)` plus shared boss/mind/crystal/tactics
  regions; the character item gates `Zone 1`, shared `Zone n Access` gates each step, and
  Master/Expert are gated by `native_heat` proxies (after any run / after any clear) or by
  `forced_max` (#20). The goal is 3 distinct clears with `Zone 2/3/4 Access`; crystals and
  tactics are conservative gates; potentials, traps, filler and DeathLink are not logic.
  Locations = `15N + 105`; excluding an actor also removes its L potential lines and absorbs the
  remainder in traps/filler.
