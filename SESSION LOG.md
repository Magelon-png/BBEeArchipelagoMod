# SESSION LOG

Project memory for **BBEeArchipelagoMod** — BlazBlue Entropy Effect Archipelago mod.

Rules:

- One entry per milestone / GitHub issue, not per prompt.
- Explain the **why** (decisions, trade-offs, discoveries), not the **what**.
- Never include personal or sensitive information (paths belong in `CONFIG.md`).
- Newest entry on top.

---

## 2026-12-15 — Zone entry matches the game: Zone Access copies only

### Why the crystal/Mind pacing left the zone gate

The extra requirements were intent-pacing, not a game rule: the in-game zone gate only
checks `Progressive Zone Access` copies. Requiring five crystals and five effective Mind
levels before zone 2 made Universal Tracker show only zone 1 while the game allowed zones
2–3, and it forced those progression items into the small early check pool (zone 1, the
first Mind tiers and the first crystal band), concentrating early progression on
Mind-level locations.

The owner decided to drop the requirement. `zone_entry_rule` now uses the copy count alone
for zones 2–5, with the Extreme gate on zone 6. The zone-copy chain still paces the
content; crystal bands 2–5 keep their zone-copy pacing, and the Mind-level tiers and
crystal locations keep their own rules. In-game, `Progressive Mind Upgrade` copies still
cap the effective level; they no longer gate AP zones.

### Why the generated bands move

The goal path now needs the zone copies, not the 15 crystals + 3 Mind Upgrade copies. The
4.0.0 sphere table in `55-generation-tests.md` predates this change and must be
regenerated; the tests only assert the hard reachability/item-count invariants.

### Release

The change is a **patch (4.0.1)**: no catalog, schema or `slot_data` shape change, so the
world, plugin, generated contract and the three fixtures move together. Validation:
mod **563 passed** Debug/Release, `check_versions.py` 4.0.1/schema 4/catalog 5/244/356,
and the full 100-seed 4.0.1 generation matrix (**1210 rows**, hard assertions PASS, 0
unreachable under `full`, run `49515224319`). The 4.0.1 bands are recorded in reference 55
and the world page.

---

## 2026-12-14 — Player-facing docs say what the player gets, not how it works

### Why the guide dropped the quest map and the level formula

The new-save bootstrap and the Mind cap are valuable to a player as two outcomes: "you can
play now without doing quests" and "your Mind Upgrade items raise the level and crystal
cap". The guide had copied the implementation contract instead: quest ids, branch ranges,
completion flags, `GetFromNpc`, `Item 4001`, and `min(raw, 5 × copies, 50)`. A player cannot
act on any of that, and it goes stale whenever the world or the game data changes.

The rule now applied to `docs/guides/`, the world info page and the option docstrings is:
state the visible effect and the limits a player acts on; keep the mechanism in
`docs/reference/` and `docs/discovery/`. The same pass removed issue numbers and the
`ceil(starting/step)` copy-count formula from player text; the option semantics and the
reference docs are unchanged.

### Why the guide still names options

The guide is read after a seed exists, but a player may still need to understand what their
seed's options did (for example why Extreme starts selected or why a run stops at a zone
transition). Option names and visible outcomes stay; internal item ids and data fields do
not.

---

## 2026-12-13 — PR #181 oversight audit and the #186 hardening

### Why the audit produced fixes instead of just a report

The fc193df restart fix was the template: a bug whose cause (an unstable game field) was
already documented in Discovery 40 and whose class (restore/restart) was already a
harness pattern in other modules. Auditing the whole release PR with that lens found
three more instances of the same shape, so the session closed them rather than listing
them.

### Why the route pin needed the compute path's gate

The #186 scope promise ("Co-op/Team are untouched") was enforced only where the route is
**computed**: `onSessionStart` checks `BreedDungeonConf.tag`. The **pin** path had no such
gate, and the Co-op second model (`ModelSecondBreedDungeon`) inherits the wrapped
`randomStageIdx`, so a stale individual route — in memory or restored from the ledger —
could pin a Co-op/Team boss room. The fix is the same tag gate in `adoptRoute`, so the
model, not the arm state, decides whether a route applies. The harness gained the
missing "Co-op / Team keeps the vanilla roll" case that `reborn`, `filler` and
`tactic_rarity` already had.

### Why the vanilla pool order was inverted

Vanilla's `randomStageIdx` boss branch rolls the **first** Boss room of a phase from
`mustStageList` (the placement call passes a "no Boss room placed yet" flag) and only
falls back to `stageList` when that list is empty; the mirror preferred `stageList`.
The harness could not see the difference because every route mock set
`mustStageList: []`, which silently baked the fallback shape into the tests. The mirror
now follows vanilla per room type (`Boss` → must-first, `FinalBoss` → stageList-first),
the mocks can express both lists, and two new tests pin each order. The decoded
`BreedDungeonRoomConf` (Discovery 24 §13.1) was throwaway, so whether any shipped zone
row has a non-empty `mustStageList` is still only verifiable in the pending in-game
matrix — but with the order fixed either answer now matches vanilla.

### Why the abandoned run-key design left fossils

fc193df replaced the `beginTimestamp` run key with a mod-owned `run-…` key but kept the
artefacts of the old design: `ApBossRoutePolicy.IsCurrentRun` (dead in production, its
test asserting the exact "reload-stable" property the fix disproved), the
`ApLedgerBossRoute.RunId` doc comment, the reference doc's persistence example and the
test fixture's bare-timestamp `runId`. Nothing anywhere pinned the real key format (the
parser only checks non-empty/length). The fossils are now removed and the fixture uses
the real `run-<timestamp>-<actor>-<random>` shape.

### Why the wiring guards are source scans

#185's pure `ApDifficultyForcedPolicy` matrix is fully tested, but `ApDifficultyService`
is Unity-bound and deliberately not compiled into the test project, so nothing failed if
a `BuildPlan` branch stopped calling the policy — the exact regression surface the fix
closed. `DifficultyWiringGuardTests` therefore pins the source contract the way
`DiagnosticsReleaseGuardTests` pins the Release exclusion: both branches must call
`Allow(...)` with `ApItemApplier.LedgerLoaded`, and the bridge signature must carry
`AllowForced`/`HeatRegulators` so the ledger load re-arms. The JS-side hold
(`allowForced: false` on an existing progressive save) gained its first harness case in
`module_arm`, and the bootstrap's claimed "idempotent restart" is now actually tested
(fresh environment, quests already `Reward`, zero posts/refreshes/saves).

### Why the packaging guard lists had to grow

`build_mod_release.py`'s own rule says every shipped JS module must be listed in
`REQUIRED_JS`; `bbee_colours.js`, `bbee_reborn.js` and `bbee_tactic_rarity.js` were
missing (and the csproj copy guards missed `bbee_adoption.js`/the two #162/#163
modules). The artifact stayed correct only because the directory scan packs everything;
the guards now cover all 18 shipped modules so a copy regression fails the build
instead of surfacing at runtime as a silent module gap.

### Validation (audit commits `e3612b4`/`21d57ba`)

Mod **557 passed** Debug/Release; JS harness **124 passed** (new: Co-op vanilla roll,
must-pool order, FinalBoss pool order, bootstrap restart; the difficulty hold extends the
arm-normalisation case); `node --check` all modules; Debug/Release builds clean. No
catalog, `slot_data`, world or version change — everything folds into the unreleased
4.0.0. `bbee_bosses.js` is now v6 and was re-copied to the game plugin folder.

### Follow-up (same day): the four owner-decision items

The owner asked for all four audit findings left open. Two of them turned out to be
restorations of documented intent rather than new choices: `79-traps.md` had promised
"one aggregated `expired` notice" but its own sentence ended "per debuff row", and the
code did per-row — so the aggregation (per expiring tier group, a single row keeping the
historical shape) just delivers the documented behaviour, with the doc sentence fixed and
both sides of the C#/JS mirror changed together. The traps-catalog failure keeps
F1-only visibility (`catalogUnavailable` + `LastError`); only the un-rated 1 Hz
`ApLog.Exception` is rate-limited, because a broken local override is a persistent
condition, not an event worth a toast.

The "Minimum Any" fix separates two concepts the screen had conflated: the **goal
decision** (`ApGoalSettings.AcceptsEveryClear`, Any and no heat — unchanged, the clear
policy still uses it) and the **filter template choice** (presentation). They diverge
exactly at `any` + a minimum Entropy, a legal seed that rendered "Minimum Any". The new
`ApGoalProgress.UsesAnyDifficultyFilter` keys the template on the difficulty, reuses the
existing `progress.goal.filter.any` string (no new player-facing wording invented), and
is pure-testable because the screen itself is Unity-bound.

The tactic-rarity floor went into a new pure `Tactics/ApTacticRarity.cs` for the same
reason the mind formula lives in `ApMindPolicy`: three implementations (ledger, F2, JS)
agreed only because each hard-coded the cap. The ledger and F2 now delegate; the JS
cannot import C#, so a `JsParityTests` case pins its `MAX_FLOOR` and copies clamp to the
C# constants — the project's established parity pattern.

The two remaining release gates also ran: **UT regeneration** (fresh AP 0.6.8 +
Tracker_v0.3.8 checkouts and throwaway venvs under `/tmp/opencode`) compares **10/10
configs** including the N=1/3 random subsets, and the **release artifact** builds and
`--verify`-passes on the audit tip. The artifact is a candidate: the PR's own merge gate
still waits on the owner's in-game matrix.

Follow-up validation: mod **562 passed** Debug/Release (expiry aggregation, the
single-row notice, the catalog parse failures, the any-filter matrix, the floor
single-source and its JS parity); JS harness **124 passed** with the expiry case now
asserting the aggregated notice; `bbee_traps.js` is **v4** and the DLL/`js` re-copy waits
for the commit approval.

## 2026-12-13 — #186 zone boss route pinned at session start

### Why precompute instead of observing the first roll

The game already picks a deterministic stage for a `Boss` room, but it does so in
`randomStageIdx` when the room is about to be entered. That is late enough that a save
cannot show the future route and late enough that any change to the prepared phase or the
run seed changes what the player will face. The owner wants the route to be a run property,
not a room-entry side effect. Computing it in the `BreedDungeonEnter` post-call is the first
point where `fillPhase()` has built every prepared phase and the run start timestamp exists.

### Why mirror the vanilla PRNG

The route is intentionally not a new random source. Reusing the same LCG sequence
(`seed * phase`, `ShuffleArray`, `RandomChoice`) keeps the distribution, the seed identity
and the existing expectations intact; only the timing changes. The phase-3 theme branch is
the one case where the future room config is not known at session start, so the route
stores one entry per theme and the selected theme uses its own entry. That keeps the
"fixed at start" promise without taking the theme choice away from the player.

### Why the ledger and not the game's prepared phases

The prepared phases are rebuilt by `fillPhase()` and are not a safe place for a mod-owned
decision: a restore can regenerate them, and the client copy does not carry the full
model. The `bbee_ap` ledger already survives the save boundary, so the route is stored
there and pushed back through `bosses.arm`.

### Why the run key is mod-owned

The first implementation used `baseInfo.beginTimestamp` as the run id. Discovery 40 already
warned that it is rewritten on load and after every room, and that single-player
`baseInfo.seed` is always 0. That made the persisted route fail its own match after a game
restart or a title reload, so the remaining bosses fell back to a fresh vanilla roll. The
route now carries a mod-generated `run-<timestamp>-<actor>-<random>` key. A restore adopts
the ledger route because single-player has only one active run; a new session computes a
new key and replaces it before the first boss room. The arm scope
(`seed|slot|saveGeneration`) clears an in-memory route when the save changes, so a route
from another save cannot leak into the new one.

### Scope decision

Susanoo, Take-Mikazuchi and Izanami are deliberately out of scope. The phase 5/6 rooms are
the shared-boss finale and already have their own deterministic/quest-gated behavior
(#182); pinning them here would blur that contract. Zones 1–4 are the eight per-character
bosses, plus the zone-3 Gearhulk when its theme branch is active.

## 2026-12-08 — #169 shared game-mode identity and #179 AP name audit

### Why a static class of constants, not an enum

`EBreedDungeonMode` arrives from JavaScript as a plain JSON integer and stays a plain
integer in the save ledger (`modeId`). An enum would have forced casts at every bridge
and ledger boundary while buying no safety, so `DungeonMode` is a static class of
constants. The important property is not the type but that the numbers exist **once**.
`ApBossPolicy` already had private duplicates of `1/2/4`, and `ApDeathLinkPolicy` had
another switch; both could drift independently. The shared type also documents the trap
that caused the original confusion: the game ids are *not* contiguous (`Easy = 3`,
`Extreme = 4`) while `ApGoalDifficulty` is an ordered rank (`Any = 0 … Extreme = 3`), so
a raw `4` is mode Extreme but rank 3. `DungeonModeTests` pins both the ids and the
mapping, so a future edit to either table fails on a real value change, not just on a
compile error.

The same pass named the remaining policy magic numbers where the value had a meaning
(trap seed mix, the two severity budgets, the catalog severity range, the qualified-clear
cap and the run-id length). The JS trap mirror received the same names so C# and the
fallback cannot disagree on "short/burst may use severity 3, zone/run only 2".

### Why the rename is folded into the unreleased 4.0.0

Display names are catalog data, so any rename is normally a major catalog change. 4.0.0
is still unreleased and already carries `catalog_version 5` for the #155 ASCII-hyphen
rename, so folding `Progressive entropy reduction` → **Progressive Entropy Reduction**
into the same catalog 5 keeps the release honest: the published 4.0.0 catalog is the one
with the new spelling, and no extra version exists for a name that never shipped. Ids and
keys stay unchanged (`6207001` / `bbee_item_heat_regulator`), so a 4.0.0 seed and a 4.0.0
client still pair exactly; only the human-readable side moves.

### Why the guard is a classifier, not a list

A hand-maintained list of 600 names would rot on the next item. The world guard classifies
ownership structurally: prefixes (`Character: `, `Filler: `, `Trap: `), the confirmed
progressive/mode/fixed item names, and the location wrappers (Zone / Clear / Mind Upgrade
/ Mind Crystal / Tactics). Everything else is game-provided and is deliberately exempt,
so `Λ-No.11-`, `Fubuki /Sekkajin`, `Zero-gun: Fenrir/Bullet Rain`, the Roman-numeral
`Universal Enhancement Ⅰ/Ⅱ` and the quoted `Type:Slasher "…"` names can never be
"corrected" by a well-meaning cleanup. The C# fixture guard repeats the classifier on the
shipped `slot_data` maps, because a regenerated fixture is where a wrong name first
reaches players. Both tests assert that the old sentence-case name is absent.

### Follow-up: drift guards and the frozen reference world

The audit that produced these two issues also found drift that no test covered, so the
follow-up closes it rather than leaving a list: `ApSlotData` now validates against the
public `ApItemKey` constants (the private copies could diverge silently), a C#/JS parity
test reads `js/bbee_traps.js` and compares its room/burst/severity/`effectRound` values
with `ApTrapPolicy`, and every module's bridge-retry literal is compared with
`ApJsBridge.FailedEnvRetryMs`. The JS harness now arms every previously untested module
and adds additional seam tests for tactics, clear, DeathLink, characters and zones; the
remaining difficulty/bosses/adoption seams stay covered by the C# policies and the
in-game matrix rather than a synthetic model that would test the mock instead of the game.

Two "broken tools" were not the same problem. `verify_apworld.py` was a stale hard-coded
item count and is fixed by deriving the count from the installed world data.
`tools/seed_simulation` is a **frozen pre-2.0 reference world**: it still models the five
per-zone access items, so importing it against the 4.x catalog cannot work. Rather than
rewrite a historical harness (which would invalidate the #44 measured bands), it now
fails with an explicit "frozen" message and points at `run_generation_tests.py`.

The only player-visible text change is the DeathLink cause: `Breed run` → **Mind Training
session** per `LEXICON.md`. `PlayerTextLexiconTests` covers the DeathLink cause, the
BepInEx config description and the world README, and the world README also stops
documenting the retired per-zone items. Four unused UI strings were removed (v19); no key
that the code reads was touched.

## 2026-12-08 — #177 effective mind level and #178 F2 Progression tab

### Why the mind line is a data model, not a location count

F2 already listed the 49 Mind-level checks, but those are raw-level milestones: they keep
firing with zero copies while the game applies no attributes, slots or effects. The screen
needed the **applied** value `min(raw, 5 × copies, 50)`. `ApMindProgress` carries the raw
level, the ledger copy count, the effective value and the copy-derived cap; the formula
stays in `ApMindPolicy` (`EffectiveCap`/`EffectiveLevel`) and is never reimplemented in
the UI. `ApMindWatcher.LastSnapshot?.RawLevel` is nullable on purpose: before the watcher
publishes a snapshot the row says waiting instead of claiming level 0, and a cached model
keeps the last value with the existing offline marker. `ApProgressPolicy` is independent
of the checked-location count, which is unit-tested. F1 `progress=` carries the same
value as `mind=effective/raw copies=n` for auditability.

### Why F2 now has three tabs, and where the new item rows live

The Shared tab mixed the four shared location families (Mind levels, Mind Crystals,
Tactics, shared bosses) with run-progression state. The owner asked for a dedicated
**Progression** tab (#178), so the Shared tab is now only location families and the new
full-width Progression pane holds the mind line, Zone access, the entropy floor (still
omitted on a `normal` seed, #170), unlocked difficulties and the goal. The later item
rows (Reborn Life, Tactic Rarity and the permanent filler counts) also moved there: they
are ledger/run state, not seed locations, so leaving them in Shared would keep the same
mix the tab split is meant to remove. Tab order is Characters -> Shared -> Progression;
`ApProgressTabs` owns the order, click/keyboard cycle and string keys so the screen and
the tests cannot drift. Every new row key is in `Data/ui_strings.json` v17 and guarded by
a test. `ApProgressPolicyTests` covers the `(raw, copies, effective)` matrix, the copy
cap, the unavailable state, the checked-count independence, the tab cycle and the string
keys; `dotnet test` is **500 passed** Debug and Release.

The owner F2 pass on 2026-12-08 loaded the new DLL and opened F2 twice (`progress screen
built … tab=Characters`). No `[Error]`, `Exception` or `missing UI string` appeared after
the latest startup. The live F1 row was `progress=… mind=10/24 copies=2`, and the mind
watcher reported `raw=24 copies=2 effective=10`, matching `min(24, 5 × 2, 50) = 10`. The
owner confirmed the three-tab layout visually. The remaining matrix (offline cache read,
normal-seed entropy omission and a tab-by-tab pass) stays open.

## 2026-12-08 — #165 permanent filler session grant and #173 complete new-save bootstrap

### Why EP and Repair Kit became permanent counts instead of buffered receipts

The old #80 model consumed each EP/Repair receipt once at the next boundary, so a second
Mind Training session started with nothing. The owner wanted the received amount to be a
per-session bonus (#165), which makes the two kinds **desired state**, not one-shot
effects. Keeping them in `bufferedFillers` would have meant either consuming them again
or duplicating the queue, so the ledger now stores `fillerReceived { ep, heal }` and
never decrements it. AP and Fragmented Mind are save-level currencies and stay one-shot,
so they keep the buffer. The derived `fillerBalances` now takes EP/Repair from the
permanent counts and AP/Frag from the queue.

### Why the migration is split into an offline lower bound and an online stream scan

A save written before #165 has no permanent counts. The pending EP/Repair receipts are a
lower bound that is available offline, so `Normalize` seeds the counts from them and
leaves `fillerReceivedMigrated=false`. Once the client is connected and the cursor/hash
gate has validated the replay, the applier counts every EP/Repair in the applied prefix
and raises the counts to that value. The values only move forward, so a live receipt that
was already counted is never lost and `index: 0` cannot double-count. Adoption rebuilds
the counts from its own prefix; a copied save cannot inherit another save's history.
The offline limitation is documented rather than guessed.

### Why the session grant uses the run object, not the game seed

Discovery 40 showed that single-player `baseInfo.seed` is never populated and there is no
stable cross-restart run id. The module therefore marks a new run in
`BattleBreedRun.SetStartData` (the enter request is non-null) and a restore in
`NotifyServerForRestore` / `SetStartData(null, …)`, and freezes the received amounts in a
per-run session object. A re-arm during the run cannot change the amount; a restored run
is skipped because its persisted fesActor/resource state already contains any grant. A
late install falls back to `DB.BreedDungeon.Value` (only populated on a restore). This is
the smallest correct rule without inventing a persisted run key.

### Why the Repair Kit cap is `HealthFlaskCountMax`

The native room reward `HealthFlask` adds `min(HealthFlaskCountMax - (count - use), s)` to
`HealthFlaskCount`. #165 asks for the same "native flask maximum" clamp, so the session
grant writes `ExtraHealthFlaskCount` (the active attr the game already uploads/restores)
up to that cap. Extra copies beyond the cap are dropped for that session, exactly as the
issue specifies. The live-retry path updates the player attr too, and the next room upload
persists it.

### Why the guide/quest plan lives in C#

The issue names `ApBootstrapPolicy.cs` as the plan owner. The 54 guide keys, the 35-quest
write set, the 71-quest audit list and the 36 omitted ids are data contracts that the
tests can pin without launching the game. JS receives them in `bootstrap.arm`; an empty
plan fails closed instead of silently resurrecting the old partial chain. The quest write
stays the Discovery 46 safe subset: mains through quest 9 in `MainQuestList` order plus
the 1001–1012/2000–2007/3100–3101 branches. Quest 32, the ICEY chain and the final quests
are omitted because they re-lock plot fragments, unlock `ICEY_PHASE_*`, or are
`PassFinalBoss`-gated. The `Reward` terminal state + `needFinishPrompt=false` is the only
state that is both stable and reward-free; `HandIn` is never called.

### Follow-up 2026-12-08: quests 10–12

The owner asked to add **"Power of Mind Crystal"**, **"Abnormal IO"** and **"Unlimited
Potential"** to the pre-completed set. The offline localization table stores only key
hashes, so the titles were mapped by the owner to the next main quests:

* **10** — `BreedWithCrystalMtimes(1)`, reward `Item 4001` + crystal 23 "Domination";
* **11** — `NpcDialog≥1`, reward Currency ×100;
* **12** — `GetPotential≥5`, reward Currency ×300.

The plan is now **35 of 71** and omits **36**. Quests 11 and 12 are written in
`MainQuestList` order after quest 10, so the `CheckQuestStatus` cascade sees every earlier
main as `Reward` and never hands in a reward. Quests 11/12 grant only currency (never
handed in) and add no crystal.

Quest 10 would make crystal 23 "Domination" quest-granted at the next login
(`CheckCrystalStatus` grants every `GetFromNpc` crystal whose quest is `Reward`). Unlike
24/33/45, crystal 23 **has** an AP location, so that free grant would send the location
without the AP item mattering. The owner asked to stop it. `bbee_mind.js` v5 wraps
`ModelPlayer.AddResource` and drops `ConsciousCrystal` id 23 only when the reason is
`PlayerInitialize`; the quest stays `Reward`, the crystal remains purchasable, and the
location fires on that real acquisition. Crystals 24/33/45 are untouched because they have
no location. C# owns the frozen id list (`ApMindCatalog.QuestGrantSuppressedCrystalIds`)
and pushes it through `mind.arm`/`mind.apply`; the JS fallback keeps the filter active at
first login. Existing saves created before v5 already own crystal 23 and keep it.

The vanilla `Save/1` (`AutoSave`) check on 2026-12-08 found completed quests **1–10, 11
(Finished), 61 and 3100**, with `1001` Unlock and `3000`/`3101` InProgress. The implemented
35-quest plan is a superset of that completed set, so no further default was needed. Quest
3000 (ICEY chain) remains excluded because it unlocks `ICEY_PHASE_*`.

The normal save also has plot dialogue **90200** finished. `battlelobby.js` gates the
Ocmic wake on `Misc.dialogMisc.ocmicWakeDialogId`; the table value is **90200**, whose
asset is `LC_NEO_03`. While it is unfinished the lobby plays `BornMachine_NewComing` and
the Ocmic machine (the `capitaldecoration/ocmic` prefab that holds `SWConsciousInfo`) stays
in its newborn state, so the mind-level screen next to Neo is missing. 90301 turned out to
be `BC_01`, not the gate. The bootstrap now completes **90200**, **30000** and **90301** on
a fresh save, and repairs 90200/90301 (never 30000) on an existing AP save.

### Why the guide map is a direct `CurProgs` write

`SetAndSendGuideProg` is monotonic but only takes one key. The discovery's whole-map
writer is `CurProgs[key]=value` followed by one `ForceSendStatus`. A direct assignment
does not fire `DB.GuideProgressChanged`, whose only consumer is the lobby-lock refresh, so
the module invokes it once after the POST. The tutorial skip keeps its own POST; the lobby
pass posts again for the remaining keys. Both posts carry the whole map, so the second
cannot erase the first.

### Why the JS harness runner is now async

The bootstrap login seam is an `async` postfix; a synchronous harness would assert before
the pass finished. `run()` now awaits each test body and `run.js` awaits the runner. The
existing synchronous tests are unchanged.

### Validation

Mod **495 passed** in Debug and Release; JS harness **76 passed** (new `filler_session`,
`bootstrap_plan` and `mind_quest_grant` suites); `node --check` all 18 modules. No catalog, `slot_data`,
world-logic or version change: both features fold into the unreleased 4.0.0 and the
apworld/mod still pair. The in-game pass (two sessions, a mid-run receipt, a restored run,
a new save) remains owner-run.

---

## 2026-12-13 — #185 progressive Entropy preset ledger race

### Why the gate belongs in C#, not JS

The floor is derived from the seed's starting/step and the received Progressive Entropy
Reduction copies. On an existing save the copy count only exists after the item ledger is
read. `BuildPlan()` was allowed to arm the forced path before that read, so
`HeatRegulators` was the null-ledger fallback `0`: the JS record guard computed the
0-regulator floor and the native login heat save replaced a valid composition. JS cannot
distinguish "no regulators" from "ledger not read yet", so the correct place for the gate
is the C# plan that hands both `allowForced` and the count to the module.

### Why a new-save exception is safe

A new save has no composition to preserve; the first-run preset is the intended
behaviour. Only an existing `progressive_entropy` save waits. A `normal`/unknown model
also returns true, matching the old plan; the JS forced path is inert without the
progressive model. The plan signature includes both `AllowForced` and `HeatRegulators`,
so the module re-arms as soon as the ledger is loaded and the record guard starts
protecting the real floor.

### Why no JS or version change

The module already keys the record guard and `applyForced()` off `state.forced`; once the
C# plan reports `allowForced=false`, both are inert. The fix is client-only, with no
catalog, `slot_data`, schema or world change, so it folds into the unreleased 4.0.0.

### Validation

New `ApDifficultyForcedPolicyTests` matrix (13 cases) plus the full suites: mod **543**
Debug/Release, JS **109**, `check_versions.py` 4.0.0/schema 4/catalog 5/244/356. The
owner in-game matrix is in the issue and in `docs/plans/progressive-entropy-ledger-race.md`.

---

## 2026-12-13 — Escape death terminology and #179 scope

### Why the item name changed

The owner confirmed the game's English UI name for the internal `Reborn` resource is
**Escape death**. The AP item still used the internal name (`Reborn Life`), which
violated the lexicon's player-facing rule. The display name is now **Escape death**;
the key (`bbee_item_reborn_life`), id (`6208001`), ledger field (`rebornLives`) and the
internal `Reborn/` code stay, because ids/keys/data-table names are stable contracts.

### Why this is part of #179

#179 is the AP name audit, but its original body excluded logic changes. The Susanoo
access-rule hardening (zone 5 needs Advanced access; an Extreme-only seed reaches
Susanoo from zone 6) is now included in its scope, together with this rename. The issue
body carries a 2026-12-13 addendum; the item rename is a catalog-name change inside the
unreleased catalog 5, with the fixtures and reference tables regenerated.

### Validation

World suite **396 OK**; mod **530 passed** Debug/Release; JS harness **109 passed**;
`check_versions.py` 4.0.0/schema 4/catalog 5/244/356; `generate_world_data.py --check`
clean; 100-seed generation matrix PASS. All changes are uncommitted on
`staging/4.0.0`.

---

## 2026-12-08 — Co-op / online Team parity design (Discovery 49)

### Why this is a design PR before code

The shared run is the obstacle, not the battle-class gate. Co-op/Team use their own run
classes (Discovery 02 §7.1/§7.2), so every check and most client modules reject them,
but simply widening the gate would act for the **partner's** character as well: the AP
slot and ledger are per player. Checks, traps and DeathLink can also end or alter the
shared run for both players. Those are policy decisions (local-only checks, shared
traps, a forced zone-access loss), so the first deliverable is the attribution model and
a probe plan, not a blind implementation.

### Decisions proposed

- Act only for the local actor; no host-for-both and no cross-slot item routing.
- Keep DeathLink and the zone-access forced loss out of the first parity release.
- Skip traps in Co-op/Team until it is known whether the san-debuff list is shared (P7).
- Apply Reborn Life and Tactic Rarity to the local FesActor/offer only.

### What is already in place

The co-op potentials pass (2026-12-07) is the first parity slice: both FesActors are
reconciled against each actor's own received lines. A Team run with Rachel and Noel
granted all 12 Rachel lines, left Noel untouched and completed normally.

The plan is [`docs/discovery/49-coop-team-parity.md`](docs/discovery/49-coop-team-parity.md);
the branch is `docs/coop-team-parity`, stacked on `staging/4.0.0`.

---

## 2026-12-07 — Potentials in Co-op and online Team

### Why apply potentials there when checks stay individual-only

Co-op/Team were excluded from V1 because checks and the goal are per-character, and #16/#48
proved the run/scene identity is different. Potential ownership is not a check: it is run
state owned by the save's AP ledger. Refusing to apply it in Co-op/Team left the received
lines unapplied in a mode the player can enter. The owner asked to allow it, so
`potential_handling: auto_grant` now runs there while every other feature keeps its
individual-only gate.

### Why both FesActors are reconciled

Co-op/Team have a second player in `ModelSecondBreedDungeon` (a subclass of
`ModelBreedDungeon`), and its `FesActor.potentials` are independent: `SyncMainFesActor`
copies attrs/skills/blesses but not potentials. Reconciling only the base model would
silently leave the second player without the lines. Each model is therefore matched
against **its own** `actorId`'s received lines; a partner whose character is not in this
slot's received set gets nothing, which keeps the local ledger authoritative and avoids
inventing ownership.

### Why the run counters are scoped per run, not per actor

The old `resetGrantRun` reset the counters whenever the actor changed, which was correct
for a single actor. With two actors it would wipe P1's cumulative counters every time P2
was reconciled. The new scope keeps a map of actor -> FesActor uid: a *familiar* actor with
a new uid starts a new run (and clears the map), while a *new* actor in the same run is
added without resetting. The trigger-built set is per `FesActor.uid` for the same reason:
the native builder runs once per actor, so a single "last built" uid would skip the other
player's late-grant refresh.

### Why the offer pool closes in every auto_grant context

`auto_grant` grants a whole line, so offering its rows again would be a duplicate. The
old code closed the pool only when `breedSecond` was false, i.e. it deliberately left the
second model on the #76 offers. Now that lines are granted to both, the same reasoning
applies to both. This cannot remove a legitimate offer: an actor with no received lines
already gets an empty allow-list from `allowedPotentialIds`. `add_to_pool` is untouched
and keeps filtering both players' offers.

**Owner validation (2026-12-07):** a Team run with Rachel and Noel granted all 12 received
Rachel lines; Noel had no received lines in that slot, so nothing was granted for him.
The session completed normally. This is the per-actor rule working as designed: the local
ledger is the only ownership source, not the partner's character.

---

## 2026-12-07 — Catalog pass: #159, #162, #163, #164

### Why the four items fold into 4.0.0 instead of opening 5.0.0

The issues' versioning text assumes 4.0.0 has shipped. It has not: `staging/4.0.0` is
still the draft PR #181 branch, so its `catalog_version` 5 and `schema_version` 4 have
never been consumed by a player. Adding the rows now keeps one catalog generation and
avoids a second breaking gate for the same release. This is the same reasoning that folded
the unreleased 2.3.0 work into 3.0.0. The catalog ends at 244 definitions and the three
fixtures are regenerated at that count; no new version number was introduced.

### Why the zone trap is replaced rather than renamed

`Trap: Zone Curse` was the only trap whose duration depended on the phase boundary, and it
was the item #164 would otherwise have had to rename. #159 replaces it with a burst that
reuses the proven short budget, so the trap family keeps one expiry mechanism for the
active tiers and the catalog stays at the same definition count. The id `6204002` and key
are retired into the append-only retiree lists; `6204004` is used instead of `6204002` so
an old receipt can never be mistaken for the new item.

### Why legacy zone rows keep their own expiry

A 4.x save may hold a pending or active zone trap from before the upgrade. Normalising it
to burst at read would silently change a pending receipt's duration and could re-add a
debuff the player already saw expire. Keeping `zone` parseable with its phase-boundary
expiry is the smaller, reversible change: no active row is rewritten, and the catalog no
longer generates the tier.

### Why the burst count is chosen client-side

The world sends one item; the mod already owns the game `buffId`s and the random pool, so
the count belongs in the same place as the debuff choice. The world never sends a `buffId`,
which keeps the catalog free of game ids. The C# policy is the authority when the injected
bridge is visible, and the JS mirror keeps the feature working when it is not.

### Why Reborn Life uses both seams

Discovery 43's only unproven link is that the fesActor `ExtraRebornMax` attr reaches
`ActorAttrMgr.ExtraRebornCount` at player creation. The postfix `SetExtraRebornCount` is
probe-proven, so implementing both makes the feature correct even if the attr mapping
fails: the pre-write gives the first-frame HUD, the postfix is the guaranteed fallback.
Both set the value, so a per-room seam never refunds a used reborn. The P1 probe is still
worth running, but it is now a confirmation rather than a blocker.

### Why "every selectable card" for Tactic Rarity

The owner chose the stronger guarantee (2026-12-07) over Discovery 44's "at least one"
recommendation. The seam supports it with one loop, but it makes the delta-preservation
rule essential: each raised card keeps `quality - oldQuality`, so the QualityPoint
refund/payment stays exactly vanilla. Raising every card is still raise-only; ids, order,
locks and the offer count are never touched.

### Why the module-id regex was widened

The new file is `bbee_tactic_rarity.js` and must register the same name as its file stem
(the hardening guard enforces that). The two C# regexes that collect module ids only
allowed `[a-z]+`, so they could not see `tactic_rarity`. Allowing `_` is the honest
generalisation: a module id is a registry key, not a C# identifier.

---

## 2026-12-07 — Issue #176: non-DLC character colours

### Why the grant is limited to the 65 durable rows

Discovery 47 found that a granted skin which the login gate rejects is not merely ignored:
`CheckAvatarSkinRecord` deletes it from `skinPack.skins` at the next login, and if the
player had selected it, the whole `profile.actorSkinMap[actorId]` entry is dropped and the
actor falls back to its default colour. Granting all 83 non-DLC rows would therefore hand
out 18 colours that vanish (or reset a selection) on the next reload. Only rows with a
`BASE`/`BASE_NOT_INIT` gate are durable on PC; the `QUEST_*` and `BASEACTORUNLOCK_PT` rows
stay with their native owner. This is why the filter is a safety boundary, not a
generosity dial.

### Why the table is filtered, not a hard-coded list

The 65 ids are stable in game `1.1.2.147452.0`, but a hard-coded list would either miss a
new colour or mis-grant a row whose tag changed after an update. Reading
`SkinUnlockConf.All` and applying the predicate keeps the discovery's rule the single
source of truth and lets the counts in F1 explain any change. The predicate checks all
five platform DLC ids and the `DLC_` prefix, rather than copying
`CheckAvatarSkinRecordWithDLC` (which hard-codes `steamDlcId`) or `U.GetSkinDLCId`
(platform-specific); "any non-zero id" is strictly safer.

### Why the login postfix is the primary seam and `ensure` is the fallback

The login response deep-copies the live `skinPack`, so a grant made inside `ModelPlayer.Login`
reaches `DB.Skin` with no extra round trip. The postfix is installed after
`bbee_characters.js`, so the starting-character grant has already run and the colour pass
sees the granted actor. `ensure` exists for the two cases the login seam cannot cover: a
JS install that lands after the login, and a character received mid-session (the item
handler does not re-login). It is keyed on the lifecycle load and the owned-actor count,
so it re-runs only when the eligible set changes, and it applies `GetChangePack()` through
`RC.UpdateChanges` so the picker updates immediately. The per-colour `GetSkinCount` guard
keeps every re-entry a no-op; without it `ChangeSkin` would still avoid a duplicate id but
would append a `delta 0` change entry on every pass.

### Why there is no C# policy or config option

Colours are not AP state: no item, location, ledger field, `slot_data` key or save schema
depends on them, and the filter needs the live game table that only JS can see. A C#
policy would duplicate the rule without adding authority, so the class split is purely
ownership (JS reads and mutates, C# arms and reports). A toggle would also be a new
player-facing option with no gameplay reason; AP-armed is the scope the issue asked for.
The module stays inert on a vanilla save and offline, which the discovery already proved.

### Why only character colours, not avatars or a "unlock all"

`SkinUnlockConf` also holds 408 avatar cosmetics (`skinType` 2/3/4) and 19 avatar rows
(`type 210`). Those share the same resource type but are a different feature with their
own DLC/gacha history; including them would silently widen the issue and risk the
`CollectP0CountP1Paint` task on avatar rows. The filter is therefore `type 250` +
`skinType 1` only, and the docs state the exclusion.

### Result

New `js/bbee_colours.js`, `Colours/ApColoursBridge.cs`, `Colours/ApColoursWatcher.cs`, the
`ApJsBridge` install slot after `characters`, the F1 `colours=…` line and
`docs/reference/176-non-dlc-colours.md`. The Node harness covers the synthetic filter,
skip counts, login, already-owned rows, double `ensure`, a character acquired after login,
the disarmed path and a missing table (**24 passed**); `JsHardeningTests` covers the module
registration and the bridge/JS field contract. Remaining: the owner colour-menu pass and
the English UI label check before `LEXICON.md`.

### Follow-up: the boss-rush / "Trial of Glory" colours were wrongly excluded

The owner reported Jin's "Trial of Glory" colour still locked. That row is
`100201030`, `unlockType 5` (`FightReward`, the boss-rush reward). Discovery 47 had
excluded every `PreOrderReward_Console` row as console-only, but those 16 rows also carry
`BASE_NOT_INIT`, and `ContentUnlockUtil.IsUnlock` is an **OR** over tags — `BASE_NOT_INIT`
passes on PC, so `CheckAvatarSkinRecord` keeps the row and boss rush can legitimately grant
it. The exclusion was a design overreach, not a gate failure. The filter now checks the
durable gate first and only treats a console/mobile tag as a skip when no PC gate passes
(the NS2 gift row, 1 row). Durable set **65 → 81**; the harness covers a boss-rush row and
an NS2-only row separately.

---

## 2026-12-07 — Issue #182: Extreme phase-6 Take-Mikazuchi/Izanami route (Discovery 48)

### Why the phase-6 Susanoo route is a `finalBossSwitch`, not a random boss pool

The owner reported that an Extreme Mind Training session ends on Susanoo unless the story
quest is active. The temptation was to look for a random final-boss pool or a quest-gated
`BreedDungeonRoomConf` row. The decoded tables show a fixed plan instead: dungeon `1003`
phase 6 uses theme `266` and `GenExpertPhase` `6602` with
`[SuperElite, SuperElite, SuperElite, SpShop, Boss, FinalBoss]`. Theme `266` already has
`boss_ta` (Take-Mikazuchi) as the stage-5 `Boss` room and `boss_mi` (Izanami) as the stage-6
`FinalBoss` room. The only thing that hides them is `finalBossSwitch` on the phase-6 SpShop
room: `BreedDungeonRefreshNextRoom` replaces the next prepared room with a `FinalBoss` room,
which at stage 5 resolves to `boss_suea_s` (Susanoo). `phaseFinished` then ends the phase on
that FinalBoss, so stage 6 is never entered. No RNG or quest row needs to be changed; the
route is deterministic.

### Why the mod should clear the runtime room flag instead of patching tables or stage ids

`finalBossSwitch` is read in exactly one place that can change the room plan,
`BreedDungeonRefreshNextRoom`, and it is set on a per-run room deep-copied from the prepared
phase data. Clearing it on the runtime room is reversible, does not mutate
`STPreparePhases`, and does not affect another run. Patching `randomStageIdx` would not help
because the stage-5 room type is already `FinalBoss`; patching `BreedDungeonRoomConf`,
`BreedDungeonFunctionConf` or the theme would leak into the story path, other modes and every
future run. The proper chain is: `fillPhase` creates the flag, the wrapper clears it just
before `BreedDungeonRefreshNextRoom` reads it, and the prepared `Boss` room survives.

### Why the story-quest path is not the implementation seam

`BreedDungeonConditionFunctionConf` is the only quest-conditioned dungeon-function table, but
`BreedDungeonEnter` applies its matching functions to `currentPhaseInfo.functions` *after*
`fillPhase()` and after `generatePhase()`. Those functions cannot change the phase-6 room
types. The decoded `PhemeReplace` rows do not reference theme `266`, and the console-only
Expert dungeon `3004` has the same function list as PC `1003`. The exact quest seam remains an
open runtime question, but the mod only needs the **effect** of not taking the switch, so it
does not depend on that seam.

### Why the flag stays cleared for the run

The runtime room is a per-run copy, so leaving the flag false is safe and matches the story
route. It also keeps the native `PerfectKillP6Boss` task consistent: that check requires
`!e.finalBossSwitch` plus all boss rooms perfect, and the forced route is a genuine two-boss
route. Restoring the flag after the call would make the task see the quick-route state even
though the player fought both bosses.

### Why the fix is fresh-run only

The phase room layout is baked into the run save. A run already in the Susanoo room is not
repaired; a run that has not yet passed the phase-6 SpShop is fixed, and a save made after
the SpShop stores the cleared flag. The owner accepted this scope. The condition is
single-player Extreme (internal `Expert`), phase 6, baked Entropy `>= 51`; Advanced, Normal,
Co-op/Team and lower-Entropy runs keep the vanilla route.

### Decision

Unconditional at Extreme `>= 51`, fixed threshold, fresh runs only. No item, location,
catalog, rule or `slot_data` change; the existing boss watcher credits
`bbee_boss_503601`/`bbee_boss_503401`. Implementation is tracked by
[#182](https://github.com/Magelon-png/BBEeArchipelagoMod/issues/182) and documented in
[`docs/discovery/48-extreme-final-boss-route.md`](docs/discovery/48-extreme-final-boss-route.md).
No production code change was made; the POC lives on a separate branch.

### POC (2026-12-07)

The POC deliberately reuses `js/bbee_bosses.js` as a JS-only override (`4-poc`) instead of a
new Diagnostics DLL: the wrapper is a few lines, the module already owns the boss/room
domain, and the game reloads `js/` on launch. No C# change is needed to prove the route, and
the original module can be restored byte-for-byte after the pass.

The wrapper clears the flag and leaves it cleared. That is deliberate: the runtime room is a
per-run deep copy, and the native `PerfectKillP6Boss` task uses `!finalBossSwitch` to decide
whether the full two-boss route was played. Restoring the flag would make the task see the
quick-route state after the player fought both bosses.

The test room was recreated with stdin enabled because the running container was started
without it, so the server console was not writable; `--disable_save` means the seed and item
stream are ephemeral anyway. The console granted `Character: Es`, the ten Es Potential lines
and five `Progressive Zone Access` copies in one batch. A Node mock of
`ModelBreedDungeon.BreedDungeonRefreshNextRoom` passed 11/11 checks (heat 50/51, Advanced,
team, phase 5, Boss room, unflagged SpShop, disarmed, re-arm, missing fields).

The in-game pass ran on 2026-12-07 at baked Entropy 54. Phase 6 produced
`Stage06/boss_ta` (Take-Mikazuchi) and `Stage06/boss_mi` (Izanami); both shared checks were
accepted and the Es clear was recorded. The expected POC route log line was not captured, so
the run may have taken the unflagged SpShop (the vanilla two-boss path); the forced branch
still needs a control run with the default/first SpShop. The 50-Entropy and Advanced controls
are also pending.

The POC is preserved on the local branch `poc/182-extreme-boss-route` (`5400bc4`, not pushed),
with the harness and notes under `poc/182-extreme-boss-route/`. The plugin folder was restored
to the v4 module and [#182](https://github.com/Magelon-png/BBEeArchipelagoMod/issues/182) is
**on hold**.

---

## 2026-12-07 — 4.0.0 discovery pass: Reborn Life, tactic rarity, tactic limit, tutorials/quests, colours (#160, #161, #166, #172, #175)

### Why the discovery numbers moved

The five issues were written expecting `docs/discovery/40..44`, but 40–42 were already
assigned to later discoveries (`40-breed-run-identity`, `41-run-heat-source`,
`42-javascript-data-sources`). The new canonical documents are therefore **43–47**; each
blockquotes the issue's original filename so old links remain explainable. A stale
“Discovery 44” cross-reference in `52-apworld-regions.md` actually meant Discovery 38 and
was corrected, so 44 now unambiguously points at tactic rarity.

### Why real table rows were decoded instead of estimating

Several acceptance criteria need concrete ids and counts (all 71 PC quests, the quality
tiers, the 140 colour rows). The JS dump only carries protobuf schemas, so the pass
extracted the `data/xlsx/*.ab` TextAssets with the reference UnityPy extractor and decoded
them with the game's own `gen/pbdef.js`. That produced verifiable counts: `BlessConf` 336
rows / 297 valid, `QuestConf` 175 rows (71 PC), `SkinUnlockConf` 567 (140 colours), plus
`BlessQualityConf`, `HeatPunishConf`, `Misc` and `BreedDungeonFunctionConf`. The JSON stayed
in `/tmp`; no game data is committed. This also caught a real error in the first #166 draft
(`BlessSelectLimit` is enum **12**, effect 4401/4402, not 11/4411, which is
`PotentialSelectLimit`).

### Why #166 is a no-go

There is no native owned/equipped tactic cap to raise: `AddBless` pushes unconditionally,
`BreedDungeonGetReward` validates only the card index and its lock, `blesses` has no length
check, and `BreedDungeonConf.blessLimit` only carries `maxQuality`/`maxGradation`. The
similarly named `BlessSelectLimit` is a heat punish that **locks offer cards** (1–2 of the
always-3), so it is not the cap the issue assumed. Adding a “tactic limit” item would have
nothing to modify and would spend a useful-pool slot; #167 must be re-decided as no-go
unless the owner wants a different feature (bigger offers or free grants), which needs its
own probe.

### Why #172 splits guides and quests

All 54 PC guide keys can be written with one `ForceSendStatus` map and have no task/reward
side effect; the only visible loss is the first-lobby dialogue `10000`. The full 71-quest
write is **not** safe: `CheckCrystalStatus` would grant four more `GetFromNpc` crystals
(15/23/34/43) that still have locations, breaching #115, and writing quest 32 re-locks plot
fragments and shows the ending door. The recommended 32-quest set (mains through 9 plus the
22 branch quests) keeps the crystal set at the three #115 already tolerates and triggers no
`ICEY_PHASE_*` tag. The set is explicitly conditional on probe P1 verifying that
`ConsciousCrystalConf.params[0]` matches the `QuestConf` reward mapping.

### Why #161 and #160 choose their seams

Both use the game's local server model, not the client copy. #161 wraps
`ModelBreedDungeon.BuildDungeonBlessReward` (the single final offer assignment) and raises
the best **selectable** card, preserving the `quality - oldQuality` delta so the player is
never charged; “at least one card at the floor” keeps the three-card choice meaningful, and
`floor = min(4, copies + 1)` gives three useful copies. #160 writes `ExtraRebornMax` into
the run fesActor before `breedSelfPlayerLoad` creates the player, then asserts the
probe-proven `SetExtraRebornCount` on the live player; the only unproven link is the native
attr-121 mapping, so P1 is the gate for #162 and the postfix is the fallback. Reborn Life is
three fixed `useful` copies (a larger pool would make DeathLink a non-event).

### Why #175 grants only the durable subset

A colour is a `SkinUnlockConf` row with `type 250`/`skinType 1`, not an avatar or a
`ContentUnlockConf` tag. `CheckAvatarSkinRecord` runs at every login and **deletes** any
skin whose `contentTag` gate fails, so console/DLC/quest-gated rows must never be granted.
Of 140 colours, 83 are non-DLC and 65 pass on PC with no gate (`BASE`/`BASE_NOT_INIT`); the
grant is `AddResource(Skin)` at the login seam, guarded by `GetSkinCount == 0`.

### Validation

Table counts and the quoted methods (`AddBless`, `CheckCrystalStatus`,
`CheckAvatarSkinRecord`, `BuildDungeonBlessReward`, `breedSelfPlayerLoad`,
`BuildBlessRewardLock`, `setFesActorStatus`, `BreedDungeonConf.BlessLimit`) were re-read
against the dump. The five documents are cross-linked from the existing references. No
production code, save, fixture, catalog or version changed.

### Owner decisions

* **#172 — accepted (2026-12-07):** #173 implements the **32/71 partial GO** (54 guide keys +
  the 32-quest set); full 71 remains no-go.
* **#166 / #167 — closed as not planned (2026-12-07):** the no-cap evidence stands
  (`AddBless` unconditional; `BreedDungeonConf.blessLimit` only quality/gradation;
  `BlessSelectLimit` is a card-lock count, enum 12). #167 would have spent a useful-pool
  slot for no effect. The owner also asked whether a room could grant a **tactic
  ascension** instead; Discovery 45 §14 documents the native `BlessQualityUp` room reward
  and `BlessUpgrade` device, the existing-room options (a true new room *type* needs Unity
  assets) and the one-tier/QualityPoint caveats. That is a separate feature, not a revival
  of #167.
* **#161 — still open:** confirm “at least one card” vs “every card”.
* **#160 / #175:** confirm the English UI labels before adding them to `LEXICON.md`.

---

## 2026-12-07 — 4.0.0 Phase 1: normal-mode regulators and F2 included actors (#170, #171)

### Why #170 publishes 0 instead of omitting the field

A `normal` seed never applies the Entropy floor, so its ten regulator copies were dead
progression items that also displaced ten traps/filler. The issue offered two paths:
omit the field for normal (backwards compatible with a pre-fix client) or publish `0`.
The release is already a breaking major (`schema_version` 4, `catalog_version` 5), so
there is no released 4.0.0 client to protect, and an explicit `0` keeps the contract
simple for the world validator, `ApSlotData`, F2 and the diagnostics. The client still
accepts the legacy normal `10` and normalizes it to 0; a progressive seed keeps the
derived count and rejects a wrong one. The budget formula is now
`T + F = 14N - 126 + E` for normal (10 more traps/filler than 3.0.0), while a
progressive seed subtracts its regulator copies. The 100-seed matrix confirms the extra
non-gating slots move the goal spheres earlier rather than breaking reachability.

### Why #171 cannot infer inclusion from the item maps

`item_ids`/`item_keys` intentionally stay the full 242-definition catalog so ids and keys
never change per seed. That means a character and its Potential keys are present even
when `character_selection` excluded the actor. The only authoritative included set is
`starting_character + characters` (#153), so the policy filters the actor list before it
builds rows; filtering the Potential names alone still left empty "not in this seed"
rows and inflated the actor totals. The no-`slot_data` path keeps the local-ledger
fallback (a received line can still name an actor) because there is no seed truth to
filter by yet. The dim/marker row and its UI string are gone; a subset seed now lists N
rows and a full seed still lists 17.

### Why the normal F2 line is omitted

The first in-game Phase 1 pass found the Shared tab still printing
`Progressive entropy reduction: 0/0 copies - minimum Entropy 100` on a `normal` seed.
The line was built unconditionally from `ApHeatRegulatorProgress`, which always
computed a floor, so a normal seed inherited the progressive model's vocabulary even
though it has no AP Entropy floor. The model now carries `ProgressiveEntropy`, taken
from `slot_data.options.difficulty_model`; `ApHeatRegulatorProgress.Applies` is false
for `normal`, its `Floor` is 0, and the screen skips the line. A progressive seed keeps
the line and the copy/floor math. Hiding it (rather than rewording it) is the honest
state: the normal seed really has no AP minimum Entropy to report.

### Validation

Debug/Release `dotnet test` **469 passed** (+3: subset F2, full F2, normal 0/legacy 10;
+1: normal has no Entropy floor); world unittest **381 OK** in the AP 0.6.8 container;
JS harness **17 passed**;
`check_versions.py --check` 4.0.0/schema 4/catalog 5/242/356; `generate_world_data.py
--check` OK; `run_generation_tests.py --seeds 100` **1210 rows, hard assertions PASS**
(full p50=8/p90=12/p95=13/max=15, 0 unreachable under `full`);
`validate_progressive_entropy_options.py` **7/7 PASS** (the normal case now expects 0
copies); `build_apworld.py` 16 files. The three fixtures were updated to
`progressive_entropy_items: 0`; the release pass still regenerates them from the real
generator together with the remaining 4.0.0 catalog work.

---

## 2026-12-07 — `goal_minimum_heat` read the wrong Entropy object (#174, #149 in-game pass)

### Why the clear log said `heat=0` on an 11-Entropy run

`total_clears` on seed `68227753734093952680` (`minAdvanced`, `minHeat 10`) recorded an Es
Advanced + 11-Entropy clear, sent its location, and still showed `0/2`. The goal decision
used `heat=0`, while the F1 difficulty row showed the saved composition total was 11.

`js/bbee_clear.js` read `BattleBreedRun.dungeon.baseInfo.heat`. That object is
`enterData.dungeon`, a fresh `STBreedDungeon` created in `BattleBreedRun.Init()`. The
single-player enter path calls `StartPrepareData(req, res, null)`, and `SetStartData` copies
phase/resource/expert fields from the response but never `heat` (the response has no heat
field). `BreedDungeonEnter → initHeatInfo` accumulates the total only into the server
`ModelBreedDungeon.baseInfo.heat`. Therefore a run started in the current session always
reported 0; a run restored after a restart was the only case with a populated client copy.
The earlier `heat=61` success was a restored run — that is why the defect survived the first
matrices.

### Why the fix is model-first with an identity guard

Reading the server model is the authoritative source (it is what the game itself uses for
scaling and rewards) and it covers restore too. The dungeon id + mode guard prevents reading
a stale model from another dungeon; the client copy stays as the fallback for a model that
is not loaded yet (e.g. a restore where only the run object exists). The first successful
read is cached on the run object because the completion is usually poll-detected and the
poll can run after the result-screen quit cleared the server model. Publishing
`heatSource=model|run` makes the next log self-explanatory.

### Why the lost clear is not repaired

The ledger stores `qualifiedActors`/`qualifiedClears` and a pending queue with the mode and
heat, but once a clear is evaluated as below-filter the heat is not persisted. Unlike the
2026-12-06 repair (distinct actors are a provable lower bound), there is no stored evidence
that the heat was ≥ the threshold, so a repair would be a guess. The owner has to replay the
run after the fix. Storing a per-clear heat is a possible follow-up but is a ledger schema
change.

### Why the whole script set got a guard suite

Issue [#174](https://github.com/Magelon-png/BBEeArchipelagoMod/issues/174) tracks this class
of bug. The heat bug was one instance of a family: the client `BattleBreedRun.dungeon` is a
fresh `STBreedDungeon` whose `heat`, `seed` and top-level `finished` are never copied; only
a restore assigns the server dungeon. A code-read audit (discovery 42) found the same dead
gate in `deathlink` (incoming links around the result screen), `filler` (`runFinished` used
`dungeon.finished` and a nonexistent `run.phaseFinished`) and `traps` (`phaseFinished` read
`run.phaseFinished`). All three now use the final-phase signal / the server
`ModelBreedDungeon.finished`.

The guards are split by what each can prove: `JsHardeningTests` is a static, CI-safe audit
(module id/version, installed-file manifest, verified `tryRequire` list, every C#-parsed
field present in its script, a closed data-source registry with required fallbacks, known
event types, no embedded JS); `tools/js-tests` is a Node sandbox that loads the real runtime
with every game module missing and pins the live/restore paths. The static suite was
mutation-checked so it cannot rot into a no-op.

## 2026-12-06 — `total_clears` counts a poll-detected first clear (#149 follow-up)

### Why the `adopted` flag was the wrong replay signal

The clear module emits an `adopted: true` completion from the 1 Hz `clear.state` poll for
**any** resolved final phase, not only a restored run. The poll normally sees the finished
last phase before the player leaves the result screen and `BattleBreedRun.Quit(WinQuit)` runs;
the per-run marker then suppresses the later `Quit` event. The ledger treated `adopted=true`
plus an empty `runId` as "already counted", so the first clear was sent as a location but
never incremented `qualifiedClears`. `distinct_characters` kept working because it counts
actors; `total_clears` could never reach 1. The in-game 2026-12-06 Hakumen Advanced run is the
evidence (`source=poll:poll`, `adopted=True`, `runId=-`, `cleared=1`, `qualified=1/0`,
`victorySent=False`).

### Why the fix is a replay rule, not a JS flag change

Marking only restored runs adopted in JS would need a reliable "was the run already resolved
when this session armed?" signal, and `apply()` runs on every plan change (items, potential,
zones). It would also lose a restore-only first clear. The durable distinction is "has this
actor's clear already been recorded?", which the ledger already knows. The JS now emits
`restored` (already resolved at the first observation) next to `adopted` (poll-detected), and
the watcher passes `restored && actorWasAlreadyRecorded` as the replay flag: a live poll
finish counts even for a same-character repeat, a restored first clear counts once, and a
restored replay does not count.

### Why `runSeq` was added and why it is not a run id

The same completion is visible twice: `ApClearWatcher.OnPoll` reads `snapshot.Completed`, and
the JS event outbox is drained later in the same/next frame. With an empty run id, a live
completion could be recorded twice. The JS run-object `runSeq` (already used for the re-arm
marker) is stable across a re-arm, so C# now dedupes both paths on `run:<id>` or `seq:<n>`.
`runSeq` is per session, not a stable run id: discovery 40 shows `dungeon.baseInfo.seed` is
never populated in single-player (the enter request leaves it unset, the server copies 0, and
the pseudo-random generator falls back to `Math.random()` without writing it back). The
cross-restart same-character repeat remains a documented limitation; the recommended fix is a
mod-owned persisted `openRunKey` (discovery 40 §5).

### Why the pre-fix ledger is repaired instead of replayed

The 2026-12-06 report's ledger already had `qualifiedActors=[101101]` and
`qualifiedClears=0`: the actor was recorded, the counter was not. A new run would be a repeat
(`added=false`) and the next poll would still mark it a replay, so the seed could stay
unwinnable. For `total_clears`, each distinct qualified actor is a lower bound (it has at
least one qualified clear), so `ApClearWatcher` raises `qualifiedClears` to the declared
distinct qualified-actor count once. This recovers the lost clear without replaying the run;
it cannot recover same-character repeats, which is the limitation above.

### Tests

The old `AdoptedClearWithoutARunIdIsNotCountedTwice` encoded the bug; it is replaced by
`FirstAdoptedClearWithoutARunIdCountsButAReplayDoesNot` plus a live-repeat case.
`CompletionKeyPrefersTheStableRunIdThenTheRunSequence`,
`GoalClearReplayOnlyDiscardsAnAlreadyRecordedRestoredClear`,
`SingleClearGoalCountsTheFirstAdoptedClear`,
`QualifiedClearRepairUsesDistinctActorsAsALowerBound` and
`RaiseQualifiedClearsOnlyMovesForward` pin the rule, the reported scenario and the repair; a
static JS contract test pins `runSeq` and `restored` in the completion/event/snapshot. Debug
and Release: **441 passed**. `node --check` all 15 JS modules PASS via the `node:22` Docker
image (documented in `CONFIG.md`). Folded into the unreleased 3.2.3 client; no `slot_data`,
catalog or world-logic change.

## 2026-12-05 — keep the saved difficulty mode across restarts (#158)

### Why the old default-mode seed was wrong after the first login

The 2.1.0 contract said "reset the selected mode to Extreme on every login/new save". That
was only correct for a brand-new save: the mode is a distinct persisted field from the
per-mode `selectMap`/`effectMap`, so rewriting `baseInfo.currentMode` to Extreme did not
erase the player's Advanced/Normal composition, it just made the game show the Extreme
one. The player interpreted that as an Entropy reset. The fix separates the two ideas:
`isNewSave` is the only state that owns the AP default; an existing save owns its mode.

### Why the decision is C# and the apply is JS

The mode must be read from the game (`GetDungeonMode`/`DB.Heat.CurBattleMode`) and written
back through the game, so the apply stays in `bbee_difficulty.js`. The *decision* needs a
unit test and depends on `GameGate.IsNewSave` plus the ledger-derived unlocked set, both of
which C# already owns. `ApDifficultyModePolicy` is therefore pure and tested, and
`difficulty.ensure` carries only its result; the JS re-validates the mode against the live
unlocked list so a stale plan can never select a ladder-locked mode. This is the same split
as the other `*Policy` + JS-observer features, without duplicating the table.

### Why an unknown load state restores a valid mode

A late JS install misses `LoadData`, so `isNewSave` is unknown. Guessing "new" would
overwrite a real player choice; the ledger start policy already treats that case as
adoption, not a new save. Extreme is still used when nothing valid is stored. Only a
proven new save gets the AP default.

### Why a ladder seed waits for the ledger

With `difficulty_unlocks`, the unlocked set comes from the Normal/Advanced Mode items. The
difficulty ensure can run before the item ledger is loaded; deciding then would classify a
legitimately owned Advanced/Normal mode as locked, downgrade it to Extreme and lock that
choice in for the session. `DecideMode` therefore waits for `LedgerLoaded` on an existing
ladder save (a new save has no ledger by definition). A non-ladder seed has all three
modes, so it does not need the wait.

### Why 3.2.3 is a patch

No id, wire shape, catalog or world logic changes; only the client's login decision. The
world version still moves so the apworld/plugin mirror and the Universal Tracker checksum
stay paired, exactly like 3.2.1/3.2.2.

### Validation

Mod **432 passed** in Debug and Release (12 new `ApDifficultyModePolicyTests`); Debug and
Release rebuilds 0 warnings / 0 errors; `check_versions.py --check`
3.2.3/schema 3/catalog 4/242/356; `generate_world_data.py --check` OK; `build_apworld.py`
16 files (3.2.3); `node --check` all 15 JS files. A throwaway Node 22 harness (9 scenarios / 40 assertions) exercised the real
module: restore without a write, new-save seed + model/DB write, locked fallback, no
decision, run/menu deferral, one-shot per session, re-apply on a new load and a `normal`
no-op. World pytest/UT/generation were not re-run (no world logic change; pytest is not
installed here). The Release DLL and all JS were copied to the game plugin folder; the
in-game restart matrix is owner-run.

## 2026-12-02 - Configurable character selection (#153, world 4.0.0)

### Why eligibility and the seed roster are two different sets

Before this change `entitled_actors` meant both "the actors the DLC/collab options allow"
and "the actors this seed contains". Those answers are now different: a player can own
Rachel but choose a three-character manual seed without her. Keeping one field would make
every downstream module guess which meaning it needs, and the slot_data validator would
keep equating "eligible" with "included". The split is explicit: `eligible_actors` comes
from `data.entitled_actors`, `included_actors` is the resolved seed set, and
`placed_characters` is `included_actors - starting_actor`. This mechanical rename is what
lets the client accept a subset without weakening the DLC firewall.

### Why `all` remains the default

A random draw that defaults to 17 would usually equal `all`, but a player with fewer packs
would get a different seed by doing nothing. The owner wants "do not touch the option" to
keep the previous behaviour, so `character_selection: all` is the default and the
`character_count` default is 17 (so an explicit `random` with every pack owned is also the
same set). The count is ignored by `all` and `manual`; only `random` reads it.

### Why the selection is drawn in `generate_early`

The included set must exist before `create_regions`, `create_items` and `set_rules`, and
the starting and goal draws must come from that set, not from eligibility. Drawing with
`world.random` in `generate_early` keeps the seed deterministic and lets Universal Tracker
restore the resolved result from `slot_data` instead of re-drawing it (UT does not know the
server seed). `CharacterSelection` cannot use a literal `option_random` because AP reserves
that Choice sentinel, so the value is added after class creation and `from_text`/`from_any`
map the YAML text before the base Choice resolver sees it.

### Why manual duplicates are detected before OptionSet collapses them

`OptionSet` stores a set, so duplicates normally disappear silently. The `CharacterList`
wrapper records the raw list length and sets `duplicate_keys`, which `generate_early`
checks. Display names are normalized to the same lowercase keys as `starting_character`,
so there is one naming scheme without losing the option-key contract.

### Why a subset is still schema-breaking even though ids are stable

`characters` used to be the full eligible set minus the starting character; now it is a
subset. A 3.2.x client enforces the old exact-equality rule, so it rejects these seeds.
That is a `slot_data` semantics change, hence `schema_version` 4 and the 4.0.0 major. The
catalog maps stay the full 242/356 because they are catalog contracts, not per-seed lists;
trimming them would break the mod's drift/adoption paths. The fixtures are regenerated for
the new options and the mod's parser treats the three fields as optional-with-historical-
default, but the schema gate is what actually blocks a mixed pair.

### Validation

Mod **433 passed** in Debug and Release (subset accept/reject matrix, selection semantics,
goal bounds, Describe counts, F2 excluded-actor rows). World unittest **367 OK** in the AP
0.6.8 container (random/manual modes, every error path, N=1/3/5/13/17 counts, slot_data
subset round trip; pytest is not installed here). `check_versions.py --check` is
4.0.0/schema 4/catalog 5/242/356; `generate_world_data.py --check` is clean; Debug/Release
builds have 0 warnings / 0 errors. The generation/UT matrix scripts gained N=1/3/5 random
configs but were not run end-to-end on this machine.

## 2026-12-02 - ASCII hyphen in item and location names (#155, world 4.0.0)

### Why display names are treated as catalog data

The AP wire moves items and locations by numeric id, so existing saves keep mapping by
id. What changes is the name surface: the generated datapackage, `slot_data.item_keys`
and `location_keys`, YAML `start_inventory`/`priority_locations`/`exclude_locations`/
`start_hints`, `!hint` and text commands. Those are player-authored strings that resolve
by display name, so a silent rename would make old YAML silently stop working. The
versioning decision rule classifies any catalog CSV row, including a name, as catalog
data; that makes this `catalog_version` 5, `schema_version` 4 and `WORLD_VERSION` 4.0.0.
The exact gates then block a 3.x/4.0.0 mix in both directions, which is the intended
fail-closed outcome rather than a mixed-name room.

### Why the separator is `" - "` and not a plain hyphen everywhere

The catalogs already contain real-name hyphens (`Zero-gun`, `Λ-No.11-`, `Nan-Fire Bite`).
Replacing every hyphen or every dash would destroy those names. The only ambiguous
pattern is the separator, which was always the spaced U+2014; replacing just that
character leaves real-name hyphens untouched. The mod's actor-name fallback splits on the
same spaced `" - "` so it cannot cut a real name.

### Why the guards live in two places

The world guard belongs in `data.validate_catalog()` because the world imports that module
before generation: a bad CSV or a stale `data.py` then fails immediately, not on a live
seed. The catalog test additionally checks the committed CSV name columns so a future
`--write` cannot launder a bad name into `data.py`. The mod guard is over the shipped
fixtures and `ui_strings.json` because those are the name surfaces the client actually
reads; a test over `data.py` would not catch a fixture regeneration that reintroduced the
old separator. The two guards intentionally overlap.

### Why the fixtures were regenerated in the 0.6.8 container

The fixture generator needs a real Archipelago checkout. The local 0.6.8 container was
used to regenerate all three fixtures, and the result was byte-identical to the
mechanically updated checked-in files. That confirms the only differences are the names
and the three version strings, with no accidental payload change.

### Validation

Mod **423 passed** in Debug and Release (two fixture/UI guards and one fallback case
added). World unittest **335 OK** in the AP 0.6.8 container (two catalog name guards
added; pytest is not installed here). `check_versions.py --write/--check` reports
4.0.0/schema 4/catalog 5/242/356; `generate_world_data.py --check` is clean; Debug and
Release rebuilds have 0 warnings / 0 errors. No JS, logic, placement or `slot_data` shape
change, so the UT and generation matrix were not re-run.

---

## 2026-12-02 — Extreme boss kills advance Advanced crystal tasks (#152)

### Why the native `TaskUtil.CheckTask` is the seam, not a hand-written progress update

The crystal task is a save object (`consciousInfo.crystalTask`) that the crystal screen,
`DB.Player.ConsciousTask` and `RedPointData.UpdateConscious` all read. Reimplementing the
advance would have to copy the native param matching (`defaultParamMatch` requires the
exact parameter list), the `Finished`/`Reward` skip and the progress clamp. Calling
`TaskUtil.CheckTask(ETaskScope.Crystal, KillP0ModeP1Boss, 1, "Master", bossId)` with the
same mode and boss an Advanced kill uses keeps the update exactly as native: the model and
the DB mirror change through the code that owns them. The `Crystal` scope is deliberate —
the game's own Advanced call uses `All`, which would also advance any achievement or quest
task with the same family and params, outside this issue's scope.

### Why the credit runs only on the boss-defeat edge

The 1 Hz `bosses.state` poll re-scans the current phase's rooms, so a run restored with a
finished boss room looks exactly like a fresh kill. A poll credit would therefore add a
second step to a multi-step task after every reload. The finish/reward wrappers run once
per kill, and the per-run boss map (which a re-arm deliberately keeps) covers the reward
re-scan. The mind module still keeps a `(run, boss)` token as defence in depth; the native
`Finished` skip covers a replayed call. The cost is documented: a boss killed while AP was
disconnected mid-run does not get the cross-mode credit, but the native mode credit and
the AP location path are unaffected.

### Why the frozen list lives in C# and the live list in JS

The override must resolve from the live `ConsciousCrystalConf` because that is the table
the native task matcher uses; hard-coding 11 boss ids would silently drift on a game
update. But the owner's acceptance requires confirming the live set against the committed
`rule_mode = Master` rows. `ApMindCatalog.AdvancedBossTaskCrystalIds` is the frozen CSV
set, pushed with `mind.arm`; the module logs `advanced boss-kill crystals resolved
conf= pool= expected= mismatch=` once per signature and F1 prints the same numbers. The
CSV is also a test fixture, so a catalog edit without a code edit fails `dotnet test`.

### Why one kill can advance several crystals

The 11 rows are separate tasks and several can share a boss id. An Advanced kill advances
every row whose `params` match `["Master", bossId]`, so the Extreme credit must do the
same; crediting only one would be a narrower rule than the game. The "no broader sweep"
requirement is satisfied by the exact same family/mode/boss match.

### Why the trigger ignores the AP boss whitelist

The crystal task is AP-independent save progression. Gating the hand-off on
`locationKeyOf` would skip a boss that is absent from the seed's location map or is the
Gearhulk observer key. The hand-off therefore runs after the boss identity resolves but
before the location-key gate; Co-op/Team are still excluded by the existing `BattleBreed`
individual-run gate.

### Why 3.2.2 is a patch

Nothing on the wire changes: no id, key, catalog, `slot_data` shape or world logic. The
owner called it a blind spot in the AP implementation, and the 3.2.1 Gearhulk credit is
the same client-only shape. The apworld version still moves so the plugin/world mirror and
the Universal Tracker checksum stay paired.

### Validation

Mod **420 passed** (one new `ApMindPolicyTests` case comparing the CSV `rule_mode`
rows with the frozen set; the CSV is copied as a test fixture). A throwaway node:22
harness (22 checks) exercises the two modules together with a native-`CheckTask` mock:
11-row live resolution, Extreme credit + DB mirror + RedPoint + save, Advanced/Normal
no-op, other task types untouched, same-run poll/reward replay, a second run completing a
2-step task, a finished task, Co-op, a poll-restored run and a live/frozen mismatch.
`node --check` passes for all 15 files; Debug build 0 warnings / 0 errors;
`check_versions.py --check` 3.2.2/schema 3/catalog 4/242/356; `generate_world_data.py
--check` OK. The in-game matrix is owner-run.

---

## 2026-12-02 — Gearhulk zone-3 combined boss credit (#154)

### Why the identity was pinned offline

The issue asks for a live Gearhulk room before coding, but the POC `SceneStageBase` /
`BreedDungeonRoomConf` dump already contains the exact table rows: `BossId` 358101,
`Stage03B/Boss_drillgiant`, `Serial` 17, English name `The Lost Gearhulk`, `roomType` 6.
The phase table confirms the room is phase 3 in both Advanced (`1002`, themes `232,2312`)
and Extreme (`1003`, themes `236,2316`); Normal has no Gearhulk theme. This is stronger
than a single live observation for the id and avoids guessing; the in-game pass is still
the owner's evidence for the event path. The id is distinct, so no `stageIdx` marker is
needed.

### Why it is a combined entry and not a third zone boss

`ZoneBossEntries` is the location catalog: adding the Gearhulk there would create 17
`bbee_<actor>_zoneboss_358101` keys that the world never declares and would break the #73
drift contract. A separate `CombinedBossEntries` list keeps `LocationKeys()` at the frozen
3 shared + 136 per-character keys and lets the credit list be data, not code. The Gearhulk
has no own location; its result is the two existing zone-3 keys.

### Why the branch runs before the own-check/#146 path

The Gearhulk is a replacement for Defiling Eye/Arakune, not a repeat of either. If it fell
through the normal path it would have no own key and could reach the #146 sibling rule,
sending one extra check. Branching by family before `TryGetLocationId` guarantees one set
per kill and leaves normal zone-3 bosses and #146 untouched. The v3 module emits a sequence
number for the combined event, so the 1 Hz replay is consumed once; the per-save claim set
and the AP checked/pending sets handle re-arm, reconnect and restore.

### Why no Entropy/mode guard

`baseInfo.heat` is tunable and may be absent on a restored run; the boss identity is the
stable trigger the game already used to spawn the room. Normal cannot spawn the Gearhulk in
the current tables, but if a future table does, the rule still credits the zone's bosses.

### Why a patch bump

This changes client behaviour but not ids, keys, `slot_data` shape, catalog or world logic.
The owner chose **3.2.1** (patch) rather than a 3.3.0 minor; the apworld version still moves
so the plugin/world mirror and the Universal Tracker checksum stay paired.

### Validation

Mod **419 passed** in Debug and Release (5 new combined-boss cases); Debug/Release rebuilds
0 warnings / 0 errors; `check_versions.py --check` 3.2.1/schema 3/catalog 4/242/356;
`generate_world_data.py --check` OK; `node --check js/bbee_bosses.js` and a Node mock
harness PASS (combined event, poll/re-arm dedupe, new run, normal zone-3 boss, wrong phase,
Co-op). The in-game Gearhulk pass is owner-run. On request the Release DLL and all 15 JS
files were copied to the game plugin folder (`sha256 d5aa24e6…` / `bbee_bosses.js`
`cc8fe617…`); restart the game to load them.

---

## 2026-12-01 — MIT licensing and third-party notices (repository metadata)

### Why MIT and not 0BSD or Apache-2.0

MIT is the most permissive option that does not surprise a downstream user: it matches
Archipelago and the two assemblies the mod already ships, so one license covers the
plugin/world pair and attribution is the only obligation. 0BSD would drop the notice
requirement but is rare enough to raise questions on a fan mod; Apache-2.0 adds NOTICE
and patent terms, which makes it strictly less permissive for a consumer.

### Why the license file is not the whole answer

A release bundles `Archipelago.MultiClient.Net` and `Newtonsoft.Json`, both MIT, so MIT's
"include the notice in all copies" clause is triggered by distribution, not by linking.
`THIRD-PARTY-NOTICES.md` carries both full texts, the packager copies it and `LICENSE.md`
into the artifact root, and `--verify` now refuses an artifact without them. BepInEx
(LGPL-2.1), HarmonyX (MIT) and Il2CppInterop (LGPL-3.0) are dependencies the player
installs, so they are credited but not redistributed; that distinction is what keeps the
MIT choice valid without LGPL obligations.

### Why the world carries its own license copy

`bbee.apworld` is assembled from `worlds/bbee` only, so the root `LICENSE.md` never
reaches someone who installs just the world. `worlds/bbee/LICENSE.md` ships as
`bbee/LICENSE.md` and `build_apworld.py` now fails when it is missing (16 files instead of
15). The archive bundles no third-party code — it imports Archipelago's MIT APIs — so the
MIT text alone is sufficient there.

### Why the scope carve-out

The catalogs mirror game ids and names (`docs/data/*.csv`, `Data/traps.json`,
`Data/dlc.json`, the `worlds/bbee` catalogs) that this project does not own. Licensing
them under MIT would be a false claim, so the scope sections limit the grant to original
code and leave game content with 91Act/Arc System Works. That keeps the existing
"no game asset is committed or shipped" rule and the fan-project disclaimer coherent.

### Validation

`build_apworld.py` produces 16 files including `bbee/LICENSE.md`; `py_compile` passes for
`build_apworld.py`, `build_mod_release.py` and `test_packaging.py`; the world suite is
**333 passed / 10,181 subtests** including the new license assertion; the release zip is
built and `--verify` OK. No code, catalog, `slot_data` or world-logic change, so
`world_version`/plugin stay **3.2.0**, schema **3** and catalog **4**; no in-game pass is
needed.

---

## 2026-12-01 — Repeat Advanced/Extreme boss kill credits the sibling (#146, world 3.2.0)

### Why the rule needs a kill sequence and a per-run identity

The owner's rule is "a repeated kill of an already-collected boss in Advanced or Extreme
credits the sibling". The C# claim set alone cannot express "repeat": after the first kill
the own key is claimed, so every later sighting of the same completion looks like a repeat.
The 1 Hz `bosses.state` poll re-sends the module's completion list, which would make the
kill that *granted* the own check immediately credit the sibling — exactly the first-kill
case that must stay unchanged. The module therefore emits a monotonic `seq` per kill and
the watcher remembers the last sequence per key; only a new sequence reaches the sibling
rule.

The module's own dedupe also had to change: it was per armed session, so the same boss in a
later run was suppressed and would never reach C#. The first implementation keyed it by
`dungeon.baseInfo.seed`, which looked like the #149 run id. In-game it turned out that the
seed is **not available** in this build (F1 `runId:none`), so the map persisted across runs
and the Advanced repeat never emitted. The dedupe now uses a per-run-object sequence
(`BattleBreedRun.SilentInstance` is a new object per run, the same identity the clear
watcher uses); the seed stays diagnostics only. A re-arm inside the same run keeps the
sequence, so the current room is not re-emitted, while a new run starts with an empty map.

### Why the mode is read from the kill event, not the seed

V1 makes Normal/Advanced/Extreme available from the start, so `difficulty_model` says
nothing about the run in progress. `dungeon.baseInfo.mode` is baked into the run and is
carried by the completion (`modeId`), so the rule uses that: Normal (1) is a no-op,
Advanced (2) and Extreme (4) credit, and an unknown mode never does.

### Why only the sibling, never a broader sweep

Crediting any missing zone boss would turn one advanced kill into two arbitrary checks and
make progress depend on which bosses the player happens to meet. The rule grants exactly
the other boss of the same zone — the check that the repeat proves is otherwise unreachable
for that character. Shared zone-5/6 bosses are actor-independent and have no sibling, so
they stay on their #82 path. Co-op/Team runs are excluded at the JS gate and re-validated
in the pure policy with the completion's `battleClass`, keeping the C# side authoritative.

### Why the version is 3.2.0 and not 3.1.1

The behaviour is new (not a bug fix), but it changes no `slot_data` field, catalog id or
world logic, so the exact schema/catalog gates (3/4) stay. The owner chose the minor bump;
the apworld is rebuilt only so Universal Tracker's world checksum matches the client. The
three fixtures were regenerated for `world_version` only.

### Validation

Mod **414 passed** Debug/Release (+6 #146 policy cases); world pytest **332 passed /
10,181 subtests**; `check_versions.py --check` 3.2.0/schema 3/catalog 4/242; three
fixtures regenerated; `generate_world_data --check` OK; `node --check` all 15 JS (node:22
Docker) and a throwaway Node mock harness (same run dedupes, a new run emits `seq=2`/
`repeat=true`, a new run with no seed emits too, a re-arm does not, co-op excluded, shared
key, v2 snapshot); `dist/bbee.apworld` 15 files and a real 0.6.8 generator/client
validation (356 missing locations). The test room is seed
**`10302059264070591749`** / slot **`BBEEBoss`** on `ws://127.0.0.1:38281`, generated with
`starting_character: noel` and **all 9 Noel potential lines in `start_inventory`** (they
are delivered as precollected items at connect, so the sibling test can fight without
line hunting); the seed contains both Noel zone-1 boss checks (Watcher and Sweeper).

The first in-game pass found the `runId:none` defect described above: the Normal Watcher
kill sent `bbee_100301_zoneboss_350601`, but the Advanced repeat kill produced no `Boss`
event, so no sibling. The fix is the per-run-object dedupe; the Debug DLL and
`bbee_bosses.js` were rebuilt/copied and the room can be reused.

The second in-game pass (after the fix) **PASSed the Advanced repeat credit**:
`boss sibling check queued actor=100301 dungeon=1002 phase=1 zone=1 mode=2 from=350601
to=355202 location=6302018 source=repeat-advanced trigger=finishStage`; the server accepted
the Sweeper location and delivered its item (`6205001 Filler: Exchange Points`, applied at
index 11). The run still reported `runId:none`, so the per-run-object sequence is what made
the repeat reach C#. Remaining owner matrix: Normal no-op, Extreme (`repeat-extreme`),
sibling already checked/pending, disconnected repeat, F1 `siblings=1 lastSibling=…`.

## 2026-12-01 — Configurable victory conditions and qualified clears (#149, world 3.1.0)

### Why the world models only the base condition

The generator can inspect `clear` locations but not a run's mode or its Entropy total, so
it cannot evaluate "an Advanced clear above 50 Entropy". Trying to model the filters in
logic would require game-state proxies, exactly the untrackable approach that retired
`native_heat` (#87) and breaks Universal Tracker. The split is therefore explicit: the
world builds the base condition (N distinct / the named actor / `min(clear_count,
clear locations)`) so the spoiler and `!collect` are sensible, and the **mod** is the
authority for the two filters. This is the only place the two sides can disagree, so the
disagreement is bounded and documented: a below-filter clear is a valid clear location but
not a goal clear.

### Why an additive minor and not a blocking major

The new fields are optional and every old value is still accepted, so the exact
schema/catalog gates are untouched (3/4) and a resolvable seed behaves identically without
the new options. The cost is that an older 3.0.0 client sees unknown `options.*` keys
(warn, keep the default) and would apply the default 3-distinct goal to a non-default
seed. The owner chose to follow the issue's minor release and document "ship the apworld
and the mod together"; making it a major just to block a non-default goal would have
invalidated every existing save for a feature that is opt-in.

### Why the run heat is `dungeon.baseInfo.heat`

`ModelBreedDungeon.BreedDungeonEnter` bakes `baseInfo.heat` once from the selected
`HeatPunishConf` rows; it is the 0..100 Entropy total shown in the menu. The 0..10 training
level (`heatRecord.currentLevel`) is a different number and would make the filter almost
meaningless. A live run keeps its baked value, so a regulator received mid-run does not
retroactively change a clear's qualification — consistent with the #108 "apply to the next
run" rule.

### Why the qualified progress is separate from `clearedActors`

`clearedActors` is the clear-check set: it must keep every successful clear even when the
run is below the filter, because the clear location is still sent. Reusing it for the goal
would either count a below-filter clear or lose the location. The ledger therefore keeps
`qualifiedActors` (distinct) and `qualifiedClears` (monotonic) plus `lastGoalRun`, and the
pending queue holds raw run facts until the seed's options are known (a clear earned
offline must not be lost). When the filters are the default the effective qualified set is
the union of `clearedActors` and `qualifiedActors`, which migrates a pre-3.1.0 save whose
ledger only had `clearedActors`.

### Why the run id comes from `baseInfo.seed`

`total_clears` lets the same character count repeatedly, so the actor alone cannot dedupe
a run. The JS run-object sequence is per session and would re-count a restored run. The
dungeon base info seed is written into the save and survives a reload, so it dedupes the
adoption path. When the game exposes no seed the mod never counts an adopted (`adopted:
true`) clear, which is the conservative no-double-count rule; a new run still counts.

> **Superseded 2026-12-06:** discovery 40 shows the seed is never written in single-player,
> and the 1 Hz poll also tags a live finish as `adopted`. That rule lost the first clear for
> `total_clears`; see the top entry and `docs/discovery/40-breed-run-identity.md`.

### Why `specific_character: random` is resolved in the world

The player must know which character to clear. Resolving `random` in `generate_early`
from the entitled set (never from every actor option, which can pick an unowned DLC pack)
and publishing the resolved id in `slot_data.options.goal_specific_character` lets the F2
goal row and a login toast name the character without re-rolling in the client. The option
value is normalized to 0 for the other conditions so a leftover YAML value cannot leak
into the spoiler.

### Validation

World pytest **332 passed / 10,181 subtests**; mod **408 passed** Debug/Release;
`check_versions` 3.1.0/schema 3/catalog 4/242; `generate_world_data --check` OK; the
100-seed matrix is **610 rows, hard assertions PASS** (pooled full p50=10/p90=13/p95=14/
max=16, the same shape as 3.0.0); UT **6/6**; fixtures regenerated; `dist/bbee.apworld`
3.1.0. The JS `node --check`/harness were skipped because this machine has no JS runtime;
the module change is limited to two new fields and the run-fact plumbing.

## 2026-12-01 — 3.0.0 breaking major and versioning-policy correction (#108/#126)

### Why this is a major, not a minor

The client validates `schema_version` and `catalog_version` with an **exact match**. A
catalog or schema bump therefore blocks play in both directions: a 2.x client cannot read a
3.0.0 seed, and a 3.0.0 client cannot read a 2.x seed. The old policy described append-only
item additions as minor because "an older client connects"; that was wrong, and 2.2.0/2.3.0
were labeled minor under it. 3.0.0 is the first release that follows the corrected rule:
**any `catalog_version` or `schema_version` change is major**, and a major requires a
matching schema bump and migration note. The unreleased 2.3.0 work is folded into 3.0.0.

### The start-mode experiment was reverted

`difficulty_unlock_start` and the `Extreme Mode` item were reverted: the user can grant a
mode item through `start_inventory` (for example `Advanced Mode: 1`). The reverted ladder
always leaves Extreme available, so `start_inventory` adds a mode but cannot lock Extreme.

### Policy change

`docs/reference/versioning.md` now has a decision rule:
catalog row/id/key/name/category/maxCopies change → catalog bump → major; `slot_data`
shape change → schema bump → major; a new value an older client blocks → major; only
additive options with identical schema/catalog are minor; nothing on the wire is patch.
The examples and release checklist explicitly say **never write "minor" while the
catalog or schema changes**. Historical labels are called out rather than rewritten.

### Validation

World pytest **311 passed / 10,136 subtests**; mod **378 passed** Debug/Release;
`check_versions` 3.0.0/schema 3/catalog 4/242; JS check/harness PASS; `dist/bbee.apworld`
3.0.0; release artifact `BbEeArchipelagoMod-3.0.0.zip` `sha256 15e13e45…` verified; the
plugin was copied (DLL `f82b8af0…`, difficulty JS `d541ba1f…`) and the ladder room was
regenerated for 3.0.0 (seed `68728891733871672675`).

## 2026-12-01 — 2.3.0 optional mode ladder, F2 difficulty rows and the HeatPunishConf log flood (#108)

### Why two one-copy unlock items, not one progressive item

Discovery 20's `mode_ladder` always described Advanced and Normal as separate
milestones. A single "Progressive Difficulty" item with two copies would make the two
unlocks interchangeable, which contradicts the game's fixed ladder (Advanced is the gate
to Normal, never the reverse). Two append-only `progression` definitions —
`Advanced Mode` (`6207002`) and `Normal Mode` (`6207003`) — keep the order explicit and
let each item carry the user-facing name. Catalog **242**, `catalog_version` **4**.

### Why the option is gated to `progressive_entropy`

The mode ladder changes the clear rule (a clear on the easiest unlocked mode) and the
available-mode list. It must not silently turn a `normal` seed into a different game, so
`difficulty_unlocks` defaults to `off` and the world rejects it with `OptionError` unless
`difficulty_model: progressive_entropy`. With the option off the items are not added to
the pool at all, so a 2.2.0-shaped seed keeps exactly its item set.

### Why the clear is an OR and not a harder gate

The player who unlocks Normal must be able to finish the goal on Normal; forcing the
zone-5/zone-6 entry would defeat the ladder. `clear_rule` therefore accepts
`Normal Mode + four copies`, `Advanced Mode + the zone-5 entry`, or the always-available
Extreme + the zone-6 entry. Extreme is never locked, so every location stays reachable
even before any unlock item arrives.

### Why the F2 rows are client state

The regulator count and the mode flags live in the ledger, not in the server's checked
set. Exposing them through `ApProgressPolicy` keeps the screen pure and lets the rows
render from the cached offline snapshot, exactly like the Zone access line.

### Why the HeatPunishConf log flood happened

The preset search probes `HeatPunishConf.Get(id, level, mode)` for many levels that have
no row. The table's optional last argument is a log level: `0` (default) is
`console.error`, so every miss printed `表格HeatPunishConf中没有找到对应数据` — 39,604 errors
in one log. Passing the silent level `3` preserves the lookup result and removes the
spam. This was a mod-side probe, not a game defect.

### Validation

World pytest **284 passed / 9,391 subtests**; mod **374 passed** Debug and Release;
`check_versions` and `generate_world_data --check` OK; generation matrix **610 rows,
hard assertions PASS** (full p50=10/p90=13/p95=13/max=16; minimal same); UT **6/6**;
`node --check` all 15 JS; Node difficulty harness PASS including the ladder.

The owner test room is seed `02315979243188322378`, slot `BBEELadder`, with
`difficulty_unlocks: true`; it validated against the running server and the Release
2.3.0 plugin was copied to the game folder (`BbEeArchipelagoMod.dll` `62a7d63f…`,
`bbee_difficulty.js` `3458186a…`). The owner found two defects: the item apply engine
calls the handler **before** the ledger writes the one-shot flag, so the mode unlock
handler rejected the first `Advanced Mode` receipt; and the native `ModeLocked_*` toasts
say `Master`/`Expert`. The handler is now a no-op accepted by the ledger, and
`WindowUtil.QueueMessages` remaps `Master`→Advanced and `Expert`→Extreme. The bootstrap
readiness pass now asks the difficulty module for the ladder state so it cannot re-add the
locked modes. The follow-up log (15:27) has no `[Error]` lines, no `HeatPunishConf`
flood, and no rejection: the unlock items applied at stream indices 0/1 and the
regulator at index 2; the floor moved to 90 and the preset/guard behaved. A later
15:56 log granted all 9 Mai potential lines (`granted=lines:9/rows:25`, combos
`35005,35013,35049,35050,35051`, `record=2/ok`, `errors=0`) and cleared one run; it
still has no errors. F2 was opened (`chars=9/255 shared=0/101 source=live`).

The owner then asked for the regulator to be `progression` rather than `useful`: done in
the catalog, `data.py`, `items.py`, tests and docs. It still gates no rule; the
classification only lets the fill treat the 10 copies as advancement. The existing room
was generated before the change, so its datapackage keeps `useful` until regenerated.

The last addition makes the ladder configurable: `starting_minimum_entropy` (0..100,
default 100) is the floor before any copy, and `progressive_entropy_step` (10 default or
5) is the per-copy reduction. The world derives
`copies = ceil(starting / step)` (0 when starting is 0) and both the `slot_data` count and
the JS/F2 floor use it (`max(0, starting − step × copies)`). A `normal` seed ignores both
settings and keeps the effective 100/10/10 shape. The item definition's max copies is 20
(100/5), the ledger cap is 20, and the F2 max is the seed's actual count. World tests
**311 passed / 10,136 subtests**; mod **378 passed**. The new
`test_progressive_entropy_options.py` covers the option surface, the 9-row effective
settings matrix, the pool count and `slot_data` validation. A new
`validate_progressive_entropy_options.py` generated the seven-configuration matrix
through the real generator and validated every spoiler (10/20/5/10/10/0/10 copies;
normal 50/5 keeps the effective 10); the JS harness covers 50/5 → floor 40 and
90/10 → 60.
`tools/apworld/validate_apworld.py` now derives the
expected item/location counts from the committed catalogs (it still had the 2.0.0
`239` hard-coded and rejected the 242-item room).

## 2026-12-01 — 2.2.0 Progressive entropy reduction: the owner wants a real progressive heat item (#108)

### Why a 10-copy floor item, not a mode item

The owner asked for a progressive heat item to grant in the room. Discovery 20 §5
defines exactly that: one `useful` `bbee_item_heat_regulator` definition, 10 copies,
id `6207001`, copy *n* lowering the Entropy floor. It is **not** a location gate and not
the V2 mode ladder.

### Why both Advanced and Extreme share the floor

The owner corrected the discovery on 2026-12-01: the live build lets both modes select
up to the 100 cap, so the old 50 Advanced budget is retired. The regulator floor is
`max(0, cap − cap/10·n)` for **both** modes: 0 copies 100, 1 copy 90, … 10 copies 0. The
preset is composed to the floor with the tail-first exact search; a composition above the
floor and at/below the cap is preserved.

### Why the pool stays balanced

The 10 regulator copies are added to the logic pool, so the 10 trap/filler slots shrink
automatically (`remaining` is derived). No trap definition changes, and the placed item
count still equals the location count (356 at N=17). The catalog grows by one
**definition** (240, catalog 3); `schema_version` stays 2 because the `slot_data` shape is
unchanged.

### Why `start_inventory: 1` in the test room

The owner asked to grant a regulator to the current room. The 2.1.0 room cannot accept
the new id (catalog 2), so a fresh 2.2.0 room was generated with
`start_inventory: Progressive entropy reduction: 1`; the first login receives one copy and the floor is
90, while the other 9 copies remain in the pool. This avoids a console command and is
reproducible.

### Validation

World pytest **260 passed / 8,296 subtests**; mod **364 passed** Debug/Release; generation
matrix 610 rows **hard assertions PASS** (bands shifted slightly because 10 useful items
replace trap/filler: full p50=10, p90=12, p95=13, max=16); UT **6/6**; `node --check` all
15 JS; Node difficulty harness with 0/1/10 regulators PASS; `check_versions.py --check`
and `build_apworld.py` OK. The room is `86619553775851347329` / `BBEEProgressive` on
`ws://127.0.0.1:38281`.

---

## 2026-12-01 — Progressive Entropy runtime and the 2.1.0 `progressive_entropy` model (#108 / #126)

### Why the value is world-side only

`progressive_entropy` is a **published switch**, not a new gate. Both values keep
Normal/Advanced/Extreme available and use the same zone/Mind/crystal rules, so the world
change is the option value, the key set, the template/sample text and the tests. The
world must still publish the value because the mod and Universal Tracker decide the
runtime from `slot_data`; a logic branch in the world would create a second source of
truth for a client behaviour. The generation equivalence test proves the two values are
interchangeable at N=17/15/13, so the existing 610-row matrix stands unchanged.

### Why the client allow-list stays exact

An older client blocks an unknown `difficulty_model` value (#128 policy: a new option
value is a minor, but the client validates the value exactly). The alternative — warn
and keep the default — would silently leave an older mod on the `normal` behaviour while
the seed says `progressive_entropy`, which is the one case the option exists to prevent.
Ship the apworld and the mod together in 2.1.0; the value is additive to the schema and
does not change `schema_version`/`catalog_version`.

### Why the native menu stays editable

The discovery POC's read-only `HeatMenu.InitHeatMenuReadonlyManual` hides the
detail/adjust action and binds only the back button (discovery 20 §12.5 finding 3). The
owner requirement is a **floor**, not a fixed composition: the player may redistribute
options or make the run harder. The production choice is therefore the editable native
menu plus save guards, exactly the POC flow. "Read-only/locked" in the issue means the
save below the floor is refused, not that the widgets are unbound.

### Why the preset is computed from the live tables

The owner correction of 2026-12-01 supersedes the discovery's numbers: the live build
lets **both Advanced and Extreme** select up to the **100** cap, so both floors are 100.
The old discovery's 50 Advanced budget and 97/98 "maximum selectable" sum were POC
values, not the live build. The mod starts every `HeatConf` row at `maxLevel`, then
reduces the **later** rows (native `HeatConf.sort`/id order) until the total reaches the
cap; a tail-first DP finds an exact 100 whenever the table allows one, and the code reads
every `HeatPunishConf.san` instead of hard-coding 132 or 100. A saved selection below the
100 floor **or above the cap** is replaced; a selection at the cap is preserved.

### Why the DB is rehydrated locally and no second save is posted

`HeatNetWorkHandler.InitHeat` at login already posts one `SaveCurHeat`/
`SaveCurExpertHeat`; the model it sends is the loaded record. Calling those again after
the preset would be a second save request. The plugin instead writes the model through
`SetHeatLevelAndEffectRecord`, rebuilds `DB.Heat.MasterModeHeatDatas`/
`ExpertModeHeatDatas` in place from the model maps, and calls one `ManualSave` for the
batch. The HeatMenu and `HeatUtil.GetCurHeatValByRecord` read the DB, so without the
rehydrate the menu shows a stale preset even though the model is correct.

### Why the preset-stuck defect cannot return

The first #87 implementation forced the state on every tick, replaced the pedestal with
the read-only menu and reset `DB.Heat.CurBattleMode` from an `applyAll`-style save
wrapper; that is what left the terminal unable to switch modes/reload/reset. 2.1.0
applies at login/new save plus an ensure fallback, writes only when the selection is
below the floor, skips an open menu or a live run, seeds the default mode once per
session/plan, and rehydrates from the model instead of rewriting it per tick. The
`HeatMenu.OnBackClick` guard validates the **viewed** mode so a Master -> Expert tab
switch saves in Expert.

### Why the model is cached per seed

`ApClient` clears the validated `slot_data` on disconnect, but the pedestal guards must
still work while the client plays offline. `ApDifficultyService` remembers the last
connected model for its seed (and never reuses it for a different seed). A cold offline
start has no model, so it does not force anything until the next connection; that is the
documented limit, not a silent default.

### Why the heat reward is dropped at the source

`ModelExploreDungeon.checkHeatReward` pushes `HeatRewardConf` resources into the run's
explore data, and `ExploreDungeonBalance` later applies them through
`ModelPlayer.AddResource`. The #75 firewall already drops Item 4001/4091/4092 there; the
extra `checkHeatReward` guard drops the same ids at the source and counts them, so the
audit is visible in F1 instead of being inferred from the absence of a firewall log.

### Validation

`check_versions.py --check` OK; world pytest **257 passed / 8,296 subtests**; the 610-row
generation matrix is **identical to 2.0.0** (hard assertions PASS, p50=10 / p90=13 /
p95=13 / max=15); UT **6/6**; `dotnet test` **362 passed** in Debug and Release;
Debug/Release rebuilds 0 warnings / 0 errors; `node --check` on all 15 JS modules and a
Node difficulty harness (normal no-op, preset, DB rehydrate, menu/model guards, run skip,
reward audit) PASS; `build_apworld.py` 15 files. The in-game matrix is the remaining
owner check (see `docs/reference/108-progressive-entropy.md` §10).

---

## 2026-12-01 — Heat-lock model renamed to `progressive_entropy` (#108 / #126, docs)

### Why the name changed now

`forced_max` described the *mechanism* (force the maximum heat) rather than the
player-facing effect, and the cost of changing it grows once the value ships in a seed.
The owner renamed it to **`progressive_entropy`** before any release emits it: the
game's own data calls `baseInfo.heat` the "Entropy/heat level" and the Extreme rows
read "Entropy ≥ 15", so the new name follows the game's vocabulary (see `LEXICON.md`).
The rename is **name-only**; the 2.1.0 behaviour is unchanged.

### Why the target version is 2.1.0, not V1.1

The project is already on the **2.0.0** catalog (`schema_version`/`catalog_version` 2,
239 items / 356 locations). `V1.1` was a milestone label from the 1.x era; the next
release that can add an option value is the **2.1.0** minor (per
[`docs/reference/versioning.md`](docs/reference/versioning.md)). The two issue bodies now
use concrete versions instead of the retired `V1.1` label.

### What changed in the repository (docs only)

The current reference and project docs that reserve the model now use
`progressive_entropy`, with a "formerly drafted as `forced_max`" note where history
matters: `AGENTS.md`, `docs/V1 milestones.md`, `docs/reference/51`, `52`, `56`, `57`,
`59`, `61`, `63`, `87`, `91`, `versioning.md`, `tools/seed_simulation/README.md` and
this memory. Historical discovery documents, old CHANGELOG entries and the historical
`forced_max` config names in the #44 seed-simulation harness keep the old name because
they record the design at that time.

The client `ApSlotData.DifficultyModelValues` still accepts only `normal`, so the mod
must ship the new value in the same 2.1.0 release; an older client blocks a
`progressive_entropy` seed (documented in `59` and `versioning.md`).

---

## 2026-12-01 — Progressive Zone Access and the Giant Slayer gate (#140 / #142, world 2.0.0 breaking)

### Why one progressive family instead of five keys

The five `Zone N Access` items were all registered in `early_items`, and the #140 evidence
showed that removing that block was not enough: AP's restrictive fill still puts
progression items in the first reachable locations, and a start sphere of 14 checks can
receive all five. A copy count cannot do that: copy *N* means "zones 2..N+1", so the count
is the chain and the "no all-five-early" acceptance is structural instead of a fill
property. `data.zone_access_copies(zone)` is the single mapping used by the zone entry,
Mind-tier and crystal rules, so the three pacers can never disagree.

### Why only the first copy is early

The first design pre-placed all five copies on the starting character's zone checks. The
owner rejected that: pre-placement fixes the placement instead of letting the access
rules decide, and it anchors the whole shared chain to one actor. The revised design
registers only the **first** copy in `early_items` (one count); the other four are normal
pool items. The early pass still costs one sphere-1 slot (the early-items mechanism is
3:1 instead of the old 5:3), and the copy count still prevents all five zones from
opening at the start. The itempool is back to the location count, and the UT path needs
no placement logic because there is no pre-placement left.

Two consequences are documented:

- the starting-character precollect mutation is back to its original 15-location delta:
  the other actors keep the shared chain and the 3-clear goal;
- the early copy arrives with the first-run milestone, so Mind tiers 1 and 2 open
  together. The #136 acceptance (no all-49 at once) still holds; the generation test
  pins tiers 1+2.

### Why this is a breaking major, not a legacy mapping

Keeping the five definitions "just in case" would defeat the retirement: the active
catalog would still contain the items the count replaced, and the mod would need two
zone models forever. The exact-match contract already refuses a catalog it cannot
interpret, so #140 takes the documented option: retire the ids/keys, bump
`catalog_version` to 2 and let a 1.4.x seed fail closed. Because the new client can no
longer read an older seed, the owner chose the **breaking** branch: `WORLD_VERSION` and
`schema_version` are 2 (the policy forbids a major/schema divergence), with a migration
note in both CHANGELOGs. The save ledger still migrates its
old `zoneAccess` list (and a legacy receipt still parses) because the ledger is save data,
not a seed contract; the next save writes only `progressiveZoneAccess`.

### Why the mod stores a count, not a zone set

`items`-side the count is the model; storing both a count and a set would allow a state
where they disagree. `ApItemLedger.ZoneAccess` is derived (`2..count+1`) and the watcher,
the repair probe and the JS gate read that one derived list. The JavaScript module keeps
its `zones` array contract, so the only JS change is the comment; a game-side rewrite
would have added risk for no behaviour change.

### Why the clear condition needs a fourth copy

The owner increased the clear condition to four copies, one above entering zone 4. The
world gates every clear location with an `access_rule` (so the 3-distinct-clear goal and
the fill follow it) and the client mirrors the rule in `ApClearPolicy.GoalReached`: a
3-clear state with three copies stays pending instead of sending `ClientGoal`. The
in-game run still ends normally at zone 4 with three copies, and the clear check is still
sent when the run is won; only the goal waits. The spoiler playthrough and the goal
spheres move later (pooled p50 9→10, max 14→15), which is the intended pacing cost.

### Why Giant Slayer is a band-1 exception

#142 asks for a rule on top of the band, not a band change: Giant Slayer is priority 3
(band 1) but its in-game unlock needs zone 2, so `rule_zone = 2` means
`Post First Run AND 1 progressive copy`. The item, location id, name, band, priority and
quest/location flags stay identical; only `CRYSTAL_RULE_ROWS` and the expected mutation
delta move. Implementing it after #140 (not against the old five-key model) is what the
issue's dependency asks, and the focused test proves the two halves of the rule.

### Runtime pass (2026-12-01)

A partial owner pass on the no-Naoto room (seed `16079933568956431308`, 341 locations,
starting Hibiki) validated the gate itself: the early copy arrived from `Hibiki — Zone 1`,
`zones` moved to `[2]`, zone 2 loaded and its check was queued, and finishing zone 2 with
one copy forced the loss with the new `Zone 3 locked - earn more Progressive Zone Access`
message. The 3-clear/4-copy goal is deferred to a full clear outside this issue. The pass
also exposed an F1 defect: `clear=` printed the `List<int>` type instead of the clear
count; it now prints `cleared=N/3`. The owner also noticed that the F2 Shared tab did not
surface the shared zone chain, so it now has a **Zone access** line (copies/max, derived
unlocked zones, clear requirement) fed from the ledger and included in the offline
snapshot. A game-side `RecycleWindow` rejection in
`GuideUI_TipJumpDownImp` appeared during a scene transition with no mod frame in the
stack, so it is recorded as vanilla, not a mod regression.

### Validation and open items

World pytest 251 passed / 8,292 subtests; 610-row generation matrix PASS (pooled goal
p50=10/max=15; sphere 1 = 3); UT 6/6 configs match; mod 360 passed in Debug and Release;
`node --check` on all JS; `check_versions.py --check` OK. The release artifact was built
with `--allow-dirty` against the current HEAD for verification; rebuild it from the final
clean commit. The in-game copy → next-zone transition (connected and queued) and the
legacy-ledger migration in a real save are the remaining owner checks.

---


## 2026-11-30 — Configurable Potential handling implemented (#138, world 1.4.0)

> PR: [#144](https://github.com/Magelon-png/BBEeArchipelagoMod/pull/144) (open against `dev`, closes #138).

### Why the grant lives before `CanPotentialRandom`, not in `Generate`

`FesActorUtils.Generate` is shared by Dead Cell and ICEY, so a postfix there would grant
Potential rows in modes V1 deliberately leaves vanilla. `ModelBreedDungeon.CanPotentialRandom`
is the first run-specific call after the actor and tables exist and before `generatePhase`
can create a Potential room/device. Reconciling before it makes the room decision see the
final state; wrapping `refreshPotentialReward` covers shop/rest/refresh paths, `potential.arm`
covers a mid-session receipt, and the 1 Hz `potential.state` covers a restored run that never
re-enters `BreedDungeonEnter`.

### Why `auto_grant` keeps the #76 filter armed with an empty allow-list

After the grant every row is in `_currentPotential`, but the cross-line `preLabels` closure
still marks prerequisite lines as allowed even though they were never received. Returning an
empty pool in `buildFilteredPool` is the only way to stop those rows from being offered; it
also makes `CanPotentialRandom` false, and `checkReward` already converts a pending Skill
reward to coins/refresh with `TipPotentialFull`. Co-op/Team keep the #76 offers because V1
scopes the grant to individual runs; the module detects `ModelSecondBreedDungeon`/`IsMulti`
and does not use the empty pool there.

### Why the mode is persisted in the ledger

The watcher keeps arming from the ledger while offline. An in-memory mode would silently fall
back to `add_to_pool` after a restart without a server, leaking offers on an `auto_grant`
seed. `ResolveMode` therefore prefers the connected seed even when the field is missing (a
1.3.x seed means `add_to_pool`), and only uses the ledger copy offline. Old ledgers default to
`add_to_pool` through a property initializer plus `Normalize`.

### Why hidden combos are not written directly

A `PotentialComboConf` combo has no unlock flag: the combo window derives "active" from
`FesActor.potentials`, and the persistent record (`potentialCombo`, `allHiddenActor`) is
written only by `UpdatePotentialRecord`. Per the owner decision the module calls that native
method after a grant batch so history/combos appear mid-run, but it never writes the record
fields itself and never grants the order-99 damage row. The JS reports the newly active combo
ids for diagnostics; the native run-balance pass remains the source of the save state.

### Why unknown `options.*` keys now warn

The published minor policy promises that an older client connects to a newer additive minor,
but `RequireExactFields` blocked the new `potential_handling` key. The owner chose the
policy-consistent option: an unknown option key adds a warning and the client keeps its
default; unknown values of a known field (or an unknown top-level field) still block. This
also removes the need to correct the versioning table into an exception.

### Validation shape

The mode is logic-neutral, so the world tests assert the option/default/contract and a
three-seed generation equivalence (locations, pool, spheres and placements). The JS is
exercised by an external Node mock harness (offer regressions, whole-line grants,
init/damage dedupe, mid-session/other-actor, combo + native record/HUD, restored top-up,
Co-op, missing tables/not armed, uid reset). The remaining in-game matrix is listed in
`STATUS.md`; it needs a real `auto_grant` session, a mid-session item, one completed combo,
an `add_to_pool` seed and a 1.3.x room.

### Room A validation: a hidden effect is a multi-line combo (2026-12-01)

The first Room A pass received only three Noel lines (`Attack`, `Jump`, `Dash`). The mod
granted them, recorded the history and detected combos `3007/3008/3011`, but the hidden
effect on the Dash screen (Type XVI: Ignition Bolt) stayed inactive. That was not a grant
failure: a `PotentialComboConf` row can list potentials from several lines, and the mod
must not invent lines the slot never received. The test expectation was wrong.

After `/release`, the slot had 161 potential lines. The active actor received 6 more
lines / 19 rows, 20 additional combos became active, `triggers=1` installed them into the
battle's `TriggerMgr`, and the hidden effects appeared. This also exposed a real timing
gap: on a restored run the 1 Hz top-up can land after
`BattleJs.AddPlayerTriggersFromFesActor` copied `FesActor.potentials` into the trigger
manager, so the module now removes/re-adds the `PlayerTriggerNodeSource.Potential` nodes
and calls `MarkSkillChainNeedRebuild` (the game's own potential-test `OnPotentialChanged`
sequence). The UI `DataActorActions` cache and the pre-build trigger wrapper remain
belt-and-braces. F1 reports `record=<calls>/<lastRecord>` and
`triggers=<count>/<lastTrigger>`.

The acceptance test should therefore send every id in the combo's `potentials` list —
not just the line being inspected — before deciding a hidden effect is missing.

### Room B validation: add_to_pool is unchanged (2026-12-01)

Room B (`seed 24180048964801166870`, slot `BBEERoomB`, world 1.4.0) connected with
`potentialHandling=add_to_pool` and `offerClosed=False`. One Rachel line was received; the
sampler produced only `offer=[6400] orders=[1]`, filtering 40 unrelated rows, with
`damage=6446 leaked=False damageBlocks=2`, `offers=2 empty=0`, and `granted=0 record=0
triggers=0`. This is the #76 behaviour unchanged: the received line is offerable, no
unreceived line or order-99 damage row leaks, and nothing is granted directly.

### Room C validation: 1.3.x has no field and falls back cleanly (2026-12-01)

Room C (`seed 87992315398294189224`, slot `BBEERoomC`, world 1.3.0) connected with
`slot_data accepted … potentialHandling=add_to_pool items=243 locations=356` and
`mode=add_to_pool offerClosed=False`. The old seed carried no `options.potential_handling`
field, so the client used the `add_to_pool` default; no block and no newer-version warning
appeared. `lines=raw:0` because no Potential item was received, with `granted=0 record=0
triggers=0`. The final remote WebSocket close was the test room being stopped, not a
contract failure. A follow-up fresh save applied one `Jin Kisaragi — Jump` line
(`6201019`, order 13); the in-run offer was `offer=[5424] orders=[13] filtered=31
damage=5440 leaked=False damageBlocks=2 offers=2 empty=0`, `granted=0 record=0
triggers=0`, `calls=breed:2/generator:2 lastCall=100201/filtered:True`, `errors=0`.
Only the received 1.3.x line was offered, so the room passes both the fallback and the
in-run offer path.

---

## 2026-11-30 — Discovery: configurable Potential handling (#139, for #138)

### Why the grant seam is the offer boundary, not `FesActorUtils.Generate`

`Generate` is also the Dead Cell and ICEY actor factory, so a postfix there would grant
Potential lines in modes V1 deliberately leaves vanilla. The run-specific boundary is
`ModelBreedDungeon.CanPotentialRandom`: `BreedDungeonEnter` creates the run actor first, then
`generatePhase` asks whether a Skill room/Potential device may exist. Reconciling before that
call both grants at session start and makes the room decision see the final state. Restored
runs never re-enter, so the 1 Hz `potential.state` path tops them up; mid-session receipts
arrive through `potential.arm`.

### Why `auto_grant` keeps the #76 filter armed with an empty allow-list

After a grant, every row of a received line is in the generator's `_currentPotential`, so it
cannot be sampled again — but the cross-line `preLabels` closure still marks prerequisite
lines "allowed" although they were never received. Closing the allow-list is the only way to
stop those rows from being offered; it also makes `CanPotentialRandom` false. That is a native
state: `checkReward` already converts a pending Skill reward to coins/refresh and shows
`TipPotentialFull` when no Potential is left.

### Why hidden effects are not written directly

A `PotentialComboConf` combo has no unlock flag: the combo window derives "active" from
`FesActor.potentials`, and `potentialCombo`/`allHiddenActor` are collection records written
only by `UpdatePotentialRecord`. The game already calls it on every run quit with the full
owned set, so granting the rows is enough; writing the records from the mod would duplicate a
native path and invent save state.

### Why the mode is (recommended to be) persisted in the ledger

The watcher deliberately keeps arming while offline from the ledger. An in-memory mode would
silently fall back to `add_to_pool` after a restart without a server, leaking offers on an
`auto_grant` seed. A missing field means `add_to_pool` for 1.3.x, so the fallback never
upgrades an old seed.

### Finding: an option addition is not forward-compatible today

`ApSlotData.RequireExactFields` rejects unexpected `options.*` keys, so a 1.4.0 seed opened by
a 1.3.0 mod blocks on `potential_handling` even though the versioning policy promises a
warning for a newer server minor. The discovery lists it as an owner decision: accept a
matching-mod requirement (and correct the table) or relax unknown option keys to a warning.

### Why no probe this pass

The whole grant/offer/combo path is readable from the dump and the native fallback is explicit
in `checkReward`; the remaining risks are timing (grant before room generation) and the HUD
refresh, which need a live run. They are in the #138 acceptance matrix instead of a throwaway
probe.

---

## 2026-11-30 — Mind tier pacing, player option text and shipped sample YAML (#135/#136/#137) IMPLEMENTED

### Why the three issues ship as one 1.3.0 release

#136 changes newly generated logic, which is a world **minor** bump. #135 and #137 are
comment/doc changes that would be patches on their own, but the plugin version mirrors
`WORLD_VERSION` and the release checklist regenerates the client contract and fixtures once
per release. Splitting them would force two fixture/contract cycles for the same catalog, so
the three land together as 1.3.0.

### Why the Mind tiers use the region chain instead of a combined rule

The zone requirement must be contiguous, and the region graph already encodes that: each
`Mind Zone k-1 -> Mind Zone k` edge requires only `has(Zone k Access)`, so a stray `Zone 5
Access` cannot open tier 5 without tiers 2-4. Putting the whole `Zone 2..N` list inside every
tier's rule would duplicate `zone_entry_rule`'s pacing and make the rule harder to keep in
sync. Tier 1 keeps `Post First Run` because the Mind system opens after the first run, and
`MIND_LEVELS_PER_BAND = 5` stays only for the Progressive Mind Upgrade/zone budget; it no
longer groups level checks. `MIND_LEVEL_TIER` is derived from `MIND_LEVEL_CAP` and `ZONES`
with a catalog guard for the 8/8/8/8/8/9 split.

The trade-off is intentional: dropping a Progressive Mind Upgrade still leaves the Mind
tiers reachable because the tier rule reads only the Zone Access items. That matches the
issue's "no crystal or effective-level requirement" rule; the zone items are the pacer.

### Why the measurement moved and why that is not a regression

The 610-row matrix is still PASS (0 unreachable under `full`, goal reachable everywhere,
sphere 1 = 3). The goal minimum moved 3→4 and the median 5→6 because tier-1 Mind checks no
longer arrive with the first-run milestone; the old matrix was hiding 49 checks in one
sphere. The published table in the player page/55/91 was replaced with the fresh numbers
rather than annotated, because it is a current measurement.

### Why the text guard lives in one vocabulary list

#135 and #137 need the same rejection set (`discovery`, `verified on`, ISO dates,
`unlockType`, `slot_data`, six-digit actor ids, `V1.1`, `reserved for`, plus Lexicon's
Master/Expert/Breed). One list in `test_player_text.py` scans the six option docstrings, the
template, and the sample, and the YAML scanner names the nearest option block so a failure
points at the offending text. The sample itself is a complete option file with concrete
values (Rachel + Hazama) and is shipped in the apworld; both YAML files pin
`requires.version`/`requires.game` to `MINIMUM_AP_VERSION`/`WORLD_VERSION`, which is the
guard that would have caught the stale `1.0.0` requires value.

---

## 2026-11-29 — PII purge: absolute user paths are gone from the history

### Why the history was rewritten instead of fixed forward

`docs/reference/65-ci.md` carried three `/home/<user>/...` snippets since #66 (`bf45b5a`).
A normal fix commit would leave the OS username in every published branch, so the file was
replayed through `git filter-branch --tree-filter` over all branches and remote refs, with the
snippets rewritten repo-root-relative (`# run from the repository root`, `cp -a worlds/bbee`,
`cp -a tools`). The filter aborts if the string survives in any rewritten commit. Only the
30 branches that descend from `bf45b5a` changed, and per tip the tree diff is that one file.

### Why the quoted merge hashes in the memory files changed

A rewrite gives every commit after `bf45b5a` a new hash, so the `1635c38`/`559e9d3` references
quoted in `STATUS.md`/`SESSION LOG.md` were refreshed to `56bb5b3` (PR #133) and `c565f55`
(PR #125). The pre-rewrite history is kept outside the repo in
`/tmp/opencode/BBEe-pre-pii-rewrite.bundle`. GitHub still serves orphaned objects by SHA from
PR pages/API after a force-push; purging those is a GitHub Support request, not a repo change.

`CONFIG.md`, `tools/apworld/docker/.env` and `*.DotSettings.user` were already ignored and were
never committed; they remain the only place machine paths may live.

---

## 2026-11-29 — V1 acceptance, player docs and release packaging (#91) IMPLEMENTED

### Why the acceptance record is a consolidation, not a new test run

#91 was written against the 1.0.0 catalog (360 locations, 50 Mind levels, 42 crystal
checks) and the acceptance lines were already exercised issue by issue. Re-running the
in-game matrix would have repeated evidence and required a game launch, which the
project rules reserve for the owner. The deliverable is therefore a **current** record:
the 1.2.1 contract, a table of every change since the issue text, and a per-line matrix
that cites the individual issue/STATUS evidence. Lines that are policy/harness coverage
or were explicitly deferred by the owner stay labelled PARTIAL rather than being
silently promoted to PASS; section 4 of the acceptance doc is the honest remainder.

### Why the architecture document is separate from the issue references

The reference docs explain one feature's acceptance contract; they do not explain how
the plugin fits together. `docs/architecture.md` is the single map: runtime shape,
dependency direction, the exact `Update` drain order, the four-thread model, the
`slot_data`/ledger/JS/save-isolation contracts, the item/check/adoption flows, the
module catalogue and the extension checklists. It is now session-start reading in
`AGENTS.md` so a future change starts from the real boundaries (main thread only,
fail closed, no guessed ids, no inline JS) instead of rediscovering them.

### Why the plugin version now mirrors the world version

The policy deliberately kept the plugin number informational, but a V1 release pairs a
DLL with a world and the owner chose to make the pairing obvious: both are `1.2.1`. The
version still does not participate in the connect decision (major/schema/catalog do);
`VersionContractTests.PluginVersionMirrorsTheWorldVersion` prevents a silent drift
between `BbEeArchipelagoMod.csproj` and `worlds/bbee/version.py`.

### Why the release artifact is a script, not a hand-zip

A release has to prove more than "the DLL exists": the three dependencies, all 15 JS
scripts, no leaked game assembly, no diagnostics type, a matching CHANGELOG entry and a
stable hash. `tools/release/build_mod_release.py` encodes those checks and produces a
deterministic zip (commit timestamp, sorted entries) plus a per-file manifest and
`SHA256SUMS`; `--verify` re-checks both the staged tree and the zip. The full build uses
`ContinuousIntegrationBuild`; `--skip-build` is for iterating on the package layout.

### Why the mod packaging CI job is self-hosted

The plugin references the game's interop assemblies. They are copyrighted, never
committed and cannot be uploaded to a hosted runner. The workflow therefore splits into
a hosted `world-contract` job (no game files) and a self-hosted `bbe-game` job that
runs the Release tests and the packager. A hosted `publish` job only attaches the
already-verified files; it never rebuilds. The world artifact (`bbee.apworld`) is built
and validated in the hosted job and attached to the same release so the mod/world pair
ships together. A separate hosted `mod-ci` workflow runs the pure contract tests,
`node --check` and the release-script syntax on dev PRs, because those need no game
files.

### Documentation corrections found by the #91 review

The issue's stale counts were not the only drift. The review corrected:

- `53-apworld-items.md`: `locations = 15N + 101` and the 1.2.1 budget
  (**356/326/296**, traps+filler **112/106/98**, default **56/56**, **53/53**,
  **49/49**) instead of the 1.0.0 360/330/300 and 58/58 numbers;
- the world player page's `trap_percentage` example (58/58 → 56/56);
- `50` (243/356), `57` (356), `59` (296/326/356), `61` (UT 12/12 pairs, MultiClient
  runtime-validated), `69` (`plugin=1.2.1 world=1.2.1` + the release packager) and
  `73` (direction-aware version policy from #128);
- `versioning.md` (plugin 1.2.1, mirror rule, release artifact step);
- the `STATUS.md` fast-context catalog counts (243/356).

The V1 milestone page now maps every milestone to its implementing issue, so epic #68
can be closed against a verifiable list instead of prose.

### Why the bridge has its own document

`architecture.md` §5.3 and `js/README.md` both described the seam from the outside: one
paragraph of protocol and one line per file. Neither answered the questions a change
actually asks — what exactly is evaluated in which order, what the install chunk swallows,
which environment answers a request, why `TryRequestAny` exists next to `TryRequest`,
which fallback survives when the injected type is invisible, or which of the five
checklists a new module/bridge has to satisfy (`ApJsBridge`, the csproj packaging target,
`REQUIRED_JS`, `js/README.md`, the feature reference). Those answers were spread across
`Runtime/ApJsBridge.cs`, `ApJsLoader.cs` and the `bbee_runtime.js` header. `docs/js-bridge.md`
consolidates them and records the constraints that must not be "simplified" (the nested
IIFEs that keep one broken module from killing the runtime, the payload-vs-envelope
acceptance, the 1 Hz outbox drain that exists because `ClassInjector` can fail, the local
policy mirrors that must move together with their C# twins).

It is linked from `architecture.md` and `js/README.md` rather than added to the
session-start list: it is required reading when touching the seam, not for every session.

### Validation

`dotnet test` **344 passed**; Debug/Release rebuilds 0 warnings / 0 errors; the release
script built and verified the artifact (a second run reproduced the zip byte-for-byte)
and correctly rejected a Debug build (`BreedGodMode` present). No game launch in this
pass.

Issue: [#91](https://github.com/Magelon-png/BBEeArchipelagoMod/issues/91).

---

## 2026-11-29 — Per-character progress screen (#131) IMPLEMENTED

### Why the screen reads two different sources for potentials

"Potential lines obtained" has two plausible meanings that do not agree in Archipelago.
The **AP item stream** (ledger) is ownership: a line whose item was received makes the
line eligible for offers. The save's `potentialSelectList` is only an *ever obtained*
history and was already ruled out as an adoption source (#90, discovery 23 §10). The owner
chose to show both and flag only the dangerous direction: a history entry with no received
item is a mismatch worth surfacing, while received-but-not-yet-taken is the normal state
and must stay unmarked.

### Why progress comes from `slot_data`, not hardcoded counts

Catalog 1.2.0/1.2.1 removed Mind level 1 and the three quest-granted crystals, and a seed
can omit actors, so every total (15 per actor, shared families, potential lines) is derived
from `location_ids` / `item_ids`. Frozen counts would go stale with the next catalog bump;
the existing catalogs are used only to map zone-boss ids to zones.

### Why F2 and why the section is shared

F2 is the free production key next to F1; the Debug-only Mind-currency probe that owned F2
moved to Home, keeping one key = one action in both configurations. Mind, crystals,
Tactics and shared bosses have no character owner, so they get a separate Shared section
instead of being duplicated or dropped.

### Why the save history is expanded in JavaScript

`potentialSelectList[actorId].list` stores `BaseActorPotentialConf` **row ids**, and one
row covers one or more `orderId`s (`row.orderId` is an array). AP identity is
`(actorId, orderId)`, so the expansion needs the live game table. `potential.history` does
it read-only and returns order ids; C# only joins them with the ledger. The read happens at
1 Hz while the screen is open, never in the background.

### Why the offline cache ignores the generation

The checked set is authoritative only for the current connection, so the last live model
is cached. The key is seed/team/slot: a disconnect increments the generation, and including
it in the key would erase the snapshot exactly when the player wants to read it. The
generation is still stored for diagnostics, and an offline model is never relabeled live.
The cache also does not rewrite itself offline, so a check queued while disconnected shows
as pending only after the reconnect.

**Defect found in the first in-game pass:** the cached snapshot is the model built while
connected, so its `Live` flag stayed `true`; after `/disconnect` the screen and F1 kept
saying "Live progress". `ApProgressModel.WithLive(false)` now rebases the source flag on
every cache/fallback read (shared actors/sections/goal/timestamp, so the copy is cheap)
while the stored snapshot keeps its capture-time flag. The unit test that only covered an
offline-built model was replaced by one that stores a live model and asserts the rebased
view, plus a rebase test that checks the data identity.

The second pass also caught a cosmetic F1 defect: `ApProgressService.Describe()` returned
a string that already started with `progress=`, and `ApDiagnostics` prefixes the row name,
so the log read `progress=progress=open=…`. `Describe()` now returns only the row value
(`open=… chars=…/… …`), matching the other watcher rows.

Merged as PR [#133](https://github.com/Magelon-png/BBEeArchipelagoMod/pull/133)
(`56bb5b3`, branch deleted) after both CI workflows passed.

### Why pending needed a new client accessor

`Session.PendingChecks` is only a count. The screen must distinguish "queued, not yet
confirmed" from "checked", so `IApClient.IsLocationPending(id)` was added as a read-only
view of the existing `_pendingChecks` set; the sender path is unchanged.

### Why the client now listens to CheckedLocationsUpdated

The checked mirror was only replaced by `Connected.checked_locations`, so a check sent
mid-session stayed pending until the next login. The server actually answers a
`LocationChecks` packet with a `RoomUpdate` containing only the new ids (AP 0.6.8
`MultiServer.py`), and MultiClient.Net exposes them through
`Locations.CheckedLocationsUpdated`. Subscribing per session and merging those ids on the
main pump is the only way the screen can honor "pending, then checked" without a
reconnect. The existing login snapshot still replaces the set, and the sender, dedupe and
event flow are untouched.

Issue: [#131](https://github.com/Magelon-png/BBEeArchipelagoMod/issues/131), sub-issue of
epic #68. See [`docs/reference/131-progress-screen.md`](docs/reference/131-progress-screen.md).

---

## 2026-11-29 — One version source for the world and the client (#128)

### Why the version numbers became generated instead of hand-copied

The world and the mod ship separately: the world is Python and can read
`worlds/bbee/version.py`, but the mod is a DLL and must carry its expectations at
compile time. Copying the three constants into `ApSlotData.cs` had already produced the
drift the issue observed (the client was on 1.1.0 while the world was 1.2.1). The fix
keeps the Python file authoritative and generates
`ApClient/Generated/ApClientVersions.g.cs` with `tools/apworld/check_versions.py`; the
generated file is checked in so the DLL builds without Python. The checker, a pytest
test, and a C# test all fail when the generated file, `archipelago.json`, the current
CHANGELOG entry, the shipped `slot_data` fixtures or the client catalog counts disagree.

### Why compatibility is direction-aware

A blanket same-major warning was wrong in both directions: a newer client reading an
older seed already understands the data, and a patch-only difference has no observable
contract impact. Only a **newer server minor** can introduce features the installed
client does not know, so only that case warns. Major and malformed versions still block,
and `schema_version`/`catalog_version` stay exact-match because guessing a field shape or
a numeric id is unsafe. The warning names both versions and never blocks item flow.

### Why the gates live in both workflows

`apworld.yml` is path-filtered and is the packaging/release job; its path list now covers
`ApClient/**` and the fixtures, and it runs the checker before building. `ap-world-tests.yml`
runs on every `dev` PR, so a client or fixture drift is caught even when the packaging
workflow is skipped. `build_apworld.py` also refuses a release without a CHANGELOG entry.
This duplicates a cheap, dependency-free check on purpose: the cost is milliseconds and
the failure mode is a release with mismatched version metadata.

The plugin version remains `0.1.0` for now (owner decision); the policy documents it as a
separate client release number rather than a fourth wire-format field.

---

## 2026-11-29 — Release builds no longer contain diagnostics probes (#122)

### Why the config default was not enough

Every probe, cheat and self-test used to ship in the same assembly and was gated only by a
default-off `[Diagnostics]` entry. A Release user could edit `BbEeArchipelagoMod.cfg` and
enable save writes, God mode or a room-finish call. The requirement is therefore a
compile-time boundary: a Release assembly must not contain the class, the config entry or
the hotkey at all.

The chosen mechanism is an MSBuild switch, `BbeeEnableDiagnostics`, which defines
`BBEE_DIAGNOSTICS` and is true only for `Debug`. Release additionally removes
`Diagnostics/**/*.cs`, `**/*Probe.cs` and `**/*SelfTest.cs` from the compilation, so the
probe implementation is absent even if a call site guard is forgotten; the call-site and
`ApConfig` `#if` blocks keep the remaining production code compiling. Overriding the switch
is still possible for a throwaway test build, which keeps the Debug workflow intact.

### Why the file naming and the guard tests matter

The folder glob protects future files under `Diagnostics/`, but feature-local probes live
next to their feature. The project rule is now “diagnostics-only classes live under
`Diagnostics/` or are named `*Probe.cs` / `*SelfTest.cs`”, so the Release exclusion applies
without a per-file list. The new source-scanning tests fail when a diagnostics source is not
matched, when a `[Diagnostics]` binding escapes the guard, or when a non-production file
registers a hotkey. They are deliberately cheap: the real gate is the assembly-level
removal, and the tests protect that gate from a future refactor.

A Release launch also strips a stale `[Diagnostics]` section from the config file, because
keeping entries that no longer bind would invite a user to “re-enable” a probe that is not
in the binary.

### Why the running configuration is visible in F1

The Debug and Release DLLs have different behaviour, and a mixed copy (Debug DLL with a
stale Release config, or the reverse) is easy to produce during a test pass. The F1 details
panel now has a `Build` line fed by `ApVersion.BuildConfiguration`, and the startup
summary logs `build=debug|release` in both configurations. The value comes from the
`BBEE_DIAGNOSTICS` symbol, so it describes the actual assembly rather than a config file.

---

## 2026-11-29 — Default accessibility switched from minimal to full

### Why the conservative default was retired

`minimal` was the safe default from the era when the difficulty/region logic was still a
best-effort proxy: it promised only the three-clear goal, so a seed could not be blamed for
an unreachable optional check. V1 now ships the `normal` difficulty model (all three modes
available from the start), the production matrix measures the goal at p50=5 with every
band met, and the logic is unit- and matrix-verified — so the completionist guarantee is
the honest default. `minimal` stays available for short, goal-focused seeds.

No catalog or `slot_data` shape change: old seeds keep the accessibility recorded in their
`slot_data`. `world_version` is **1.2.1**, and the mod warns (does not block) on the minor
mismatch.

---

## 2026-11-29 — Mod-side #115/#116: the 1.2.0 location set is now a strict mod contract

### Why level 1 is not a milestone

`ModelPlayer.Login` writes `consciousInfo.level = 1` on a fresh save before the player does
anything. Sending `bbee_mind_level_1` therefore handed out a check for the start value, on
every new save, in both the live watcher and #90 adoption. The fix is in the pure policy
(`RawLevelMilestones` starts at 2), not in the game state: the raw level still drives the
checks, and the effective cap stays 50. Keeping the key format and only changing the range
lets an old save that already sent level 1 stay harmless (the AP checked set absorbs it).

### Why the quest-granted crystals lose their check but keep their item

The #86 bootstrap forces the main quest chain to `EQuestState.Reward`, so the next login's
`CheckCrystalStatus` grants crystals 24, 33 and 45 for free. The owner kept the vanilla grant:
blocking it would mean rewriting quest/save state for a cosmetic unlock. Instead the three ids
are a frozen exclusion set in `ApMindCatalog`; the watcher skips them silently (no
`unknown location key` warning), adoption counts them as `questGranted=` and never queues
them, and their **items** stay in the pool because the AP item still gates equipping. The
scope stays at the three observed quests; the other four `GetFromNpc` crystals are a separate
decision.

### Why the mod rejects old seeds instead of tolerating them

`slot_data` is validated against the catalog: 356 locations, 49 mind levels, 39 crystal
locations, `world_version` 1.2.x. A 1.1.0 seed still carries the four retired locations and
would silently drop them, so accepting it would hide a real mismatch. The minor-version rule
still allows a future 1.2.x warning, but the location count is exact. The fixtures were
regenerated from the 1.2.1 world so the tests exercise the real payload, not a hand-trimmed
one.

### Why the crystal item/location pairing became a subset rule

The old validator required the 42 crystal items and 42 locations to be the same set. With
three item-only crystals that equality is wrong by design; the meaningful contract is every
location has an item, while the counts pin 42 items and 39 locations. That still catches a
typo'd location id without re-encoding the exclusion list in the client contract layer.

### Why F1 reports the skipped count

The three quest-granted crystals are owned at login, so a player sees them in the crystal list
but gets no check. `questGranted=3 skipped=N` in `mind=` makes that visible and distinguishes
"correctly excluded" from "watcher did not see the crystal".

### In-game evidence (room `68728891733871672675`, fresh save)

The 1.2.0 contract was accepted (`world=1.2.0`, 356 locations) and the drift report showed
exactly the 15 excluded Naoto rows (`unknownServer=0`, `unhandled=0`). The first login had
`raw=1` and sent no level location (`sent=levels:0`); when the three quest-granted crystals
appeared, F1 showed `owned=3 questGranted=3 skipped=3` and no crystal check for 24/33/45.
Two legitimate crystals (17 and 18) fired once each. A second pass leveled the raw mind
level 1→4→10→11: the watcher sent `2..4`, `5..10` and `11` once each (server locations
`Mind Upgrade — Level 2..11`, no Level 1), then a manual disconnect/reconnect reported
`checked=12 missing=329` and sent nothing again, so reload/reconnect is duplicate-free.
The pass also caught a stale diagnostic: the 0-copy warning still claimed raw-level
locations fire at raw 1; it now only warns from level 2 and prints the actual `2..N` prefix.

---

## 2026-11-29 — Catalog 1.2.0: #117 crystal zone rules + the world-side halves of #115/#116

### Why the location set shrinks instead of firewalling the game

The login grants are real game behaviour: the #86 bootstrap puts the main quest chain in
`EQuestState.Reward`, so `CheckCrystalStatus` hands out crystals 24, 33 and 45 on the second
login, and `ModelPlayer.Login` sets the mind level to 1 on a new save. The owner keeps the
vanilla state (the crystals stay visibly unlocked, level 1 stays the start value) and
removes the four **checks** instead: 360 → 356 locations at N=17, with the items unchanged
because the AP item still gates crystal equipping and the copies still cap the effective
level. The removed ids/keys are retired so they can never be reused.

### Why the crystal rules are item-only gates

#117's acceptance is "unreachable with only the band crystals and no Zone N Access,
reachable when the zone item is present", so the rule is `band AND has(Zone N Access)` —
not the full zone entry, which would layer the 5-crystal pacing twice. Zone 1 is free, so
its three recorded entries add nothing. The mode column is V1.1 data: all modes are
available from the start in V1. Concussive Strikes stays band-only because its
`GetFromNpc` task has no derivable zone.

### Why the tests are the cycle guard

The gates close locations, not items, so the fill still places crystal items everywhere. The
risk is a zone-5-gated crystal whose band arrives earlier. The 610-row matrix (0 unreachable
under `full`, goal reachable in every seed, p50=5 / p90=7 / p95=8 / max=10) and the updated
exact-delta mutation suite are the guard. The world version is **1.2.0**: the mod-side
halves of #115/#116 must ship before a 1.2.0 seed is playable, enforced by the connect-time
drift check.

---

## 2026-11-29 — Issue #65: CI is two jobs because a 610-row matrix is not a pull-request gate

### Why the workflow is split by event

The suite and a 3-seed matrix answer "did this change break the graph?" in a couple of
minutes; the 100-seed matrix answers "did the bands move?" and costs most of an hour. Running
the second on every PR would push contributors to skip CI or wait half an hour for a red
line about fill variance. The fast gate therefore runs on `pull_request`/`push` to `dev` and
the full matrix only on the weekly schedule and manual dispatch. The concurrency rules keep
that asymmetry honest: superseded PR runs are cancelled, scheduled runs are never cancelled
by a push.

### Why the sabotage check mattered more than a green run

A workflow that has only ever passed proves nothing about its failure path. Removing a
location's rule and a goal item on a throwaway copy produced the expected red jobs with
readable names (the pytest case names the location, the matrix case names the config and
seed), and both exited non-zero. That exercise also found the reporting bug below.

### Why the goal-histogram crash was a reporting bug, not a graph bug

`print_summary()` built the goal histogram with a bare `int(row["goal_sphere"])`. A row can
legitimately be `status=ok` with an empty `goal_sphere` — that is exactly what a sabotaged
goal rule produces — so the summary raised `ValueError` before printing the failure list.
The job still failed, but the operator lost the one line that explains why. The histogram now
skips empty values with the same guard `_numbers()` already used, so the readable
`goal unreachable under …` line survives. This is the only delivered production-adjacent
change in the batch, and it is covered by a synthetic `print_summary` call plus the 3-seed
regression run.

### Why the packaging pipeline overlap is an owner decision

`.github/workflows/apworld.yml` already runs pytest with `paths:` filters, packaging and
`validate_apworld.py`. The new workflow's pytest step duplicates roughly five seconds of
that. Retiring, narrowing or keeping both is a repository-policy call, not a #65 deliverable,
so it is recorded as an open question instead of silently changing the release pipeline.

---

## 2026-11-29 — Issue #64: every goal-pacing lever except a custom fill hook is already used up

### Why `early_items` cannot buy anything

The world already places five Zone Access items as `early_items`, and sphere 1 is always
exactly three checks, so the early slot is oversubscribed by the items that gate everything.
Adding an extra character to `early_items` would compete with the zone items for the same
sphere-1 budget, not create new early progression.

### Why `priority_locations` is near-zero

A goal-relevant item can only be pulled forward if it sits in a location the filler would
otherwise fill late. The graph already forces characters and Zone 2/3/4 Access into the
early spheres, so there is almost nothing left for `priority_locations` to relocate.

### Why the owner rejected the option

A custom `fill_hook` is the only mechanism that can move progression beyond sphere 1, and it
is a large, opaque change to the fill. The fresh 610-row production matrix measures the goal
at p50=5 / p90=7 / max=10, so nothing is late enough to justify it. On 2026-11-29 the owner
chose option A: no pacing option, the measured bands stay as the intended experience, and
the decision is recorded in `docs/reference/64-goal-pacing.md` and discovery 38 §10.2.

---

## 2026-11-29 — Issue #62: cross-game links are impossible in AP, so the link test links two BBEe slots

### Why the fixture needs a mixed world

A solo world cannot show that an item link is *real*: with one slot the fill would place the
same items anyway. The fixture therefore sets up a BBEe + BBEe + dummy multiworld and proves
that a linked item can appear in another slot's locations.

### Why there is no BBEe↔other-game link test

Archipelago rejects `ItemLink` across games (`Cannot ItemLink across games`). Writing such a
test would pin a behaviour the platform forbids, so the two-BBEe-slot link is the strongest
legal proof of link semantics.

### Why progression balancing is measured, not asserted

PB decides placements from the whole multiworld at fill time. The test asserts only the
invariants that must always hold: BBEe's own items never move between its own players, and
cross-world items are relocated in most seeds (7/10 in the measured set). Asserting a
relocation in every seed would fail on legitimate PB no-ops, and the solo PB no-op is
documented so a future reader does not mistake it for a broken test.

---

## 2026-11-29 — Issue #60: the player page ships inside the apworld, not next to it

### Why the page lives in the world source

Archipelago's web host reads a world's game-info page from `worlds/<game>/docs/en_<Game>.md`
inside the installed `.apworld`. Keeping the page at that path in the source tree means the
packaging step needs no special case: the existing release glob ships it, and the build now
fails loudly if the file is missing rather than publishing a world with no documentation.

### Why a generation test asserts the template

`tools/apworld/templates/bbee.yaml` is the player-facing contract, so a comment that leaks
internal shorthand or an option that disappears from the template is a real defect. The
template-acceptance test parses the YAML, checks every option and default, and rejects the
internal mode names; the LEXICON rule is therefore enforced by the suite instead of by
review.

### Why the page is LEXICON-clean

The page is the only player-facing surface shipped with the world. Internal `Master`/`Expert`
must read **Advanced**/**Extreme** there, and `native_heat`/`forced_max` are V1.1 concepts
that would only confuse a player who cannot select them.

---

## 2026-11-29 — Issue #59: the tracker's real gaps were already closed; the version is now pinned

### Why no production change was needed

Unknown item/location ids and retired `difficulty_model` values already raise `SlotDataError`
in the wire validation, so a tracker that ignores unknown entries cannot make the mod apply
garbage. The issue's "restore gap" premise did not survive the review; adding more
defensive code would have hidden the loud failure that makes a version mismatch diagnosable.

### Why the comparison runs through `TrackerCore`

Testing through the tracker's UI is not testable headlessly and would pull in kivy. Driving
`TrackerCore` with no player YAML exercises exactly the path the mod cares about — regenerate
the world from `slot_data` alone — and proves it matches the normal generation sphere by
sphere across 12/12 seed pairs. That is why the pin moved from "source-verified design" to a
tag and commit the runner refuses to deviate from.

---

## 2026-11-29 — Issue #58: the entitlement matrix is exhaustive because the schema does not filter for us

### Why all 16 DLC subsets

The entitled set is resolved in `generate_early`, and every excluded actor must contribute
zero regions, zero locations and zero items. Spot-checking two subsets would not catch an
off-by-one in the shared geography or a location that survives because its name does not
start with the actor's. Enumerating all 16 subsets × the collab toggle and asserting the
counts arithmetically (15 locations and 6 regions per actor, 105 and 58 shared) makes an
exclusion bug impossible to hide behind a name check.

### Why characters are placed N-1

`slot_data.characters` lists the *other* characters: the starting actor arrives as a
precollected event, not as a placed item. Writing the test against the real schema instead of
"one item per entitled actor" is what exposed the mistake in the first place; the assertion
now pins `starting_character + characters == entitled_actors`.

---

## 2026-11-29 — Issue #57: the scope was already revised by #87; the tests pin the revision

### Why the issue text and the code disagree

#87 retired `native_heat`, made `forced_max` unavailable in V1 and simplified the zone 5/6
rules. The #57 body still described the heat-progress difficulty model, so the tests here are
revised-scope tests: they assert only `normal`, reject the retired and reserved option values,
and pin the zone gates as they ship.

### Why the closeout splits into a world-side and a mod-side issue

A forced-heat lock has two halves. The mod side (forcing the selection, read-only menu) is
#108 and belongs to V1.1; the world side (a `forced_max` difficulty model plus its logic) is a
new issue that must not be smuggled into V1 through the #57 body. The three GitHub drafts —
the new world-side issue, the revised #57 body with its retitle, and a scope-change comment —
were approved by the owner to be posted after the merge; the drafts reference a `#TBD`
placeholder until that issue number exists.

---

## 2026-11-29 — Issue #56: the mutation suite pins the implemented rules, not the §8.3 spec

### Why every §8.3 disagreement was resolved in favour of the code

Discovery 38 §8.3 was written before the conservative crystal bands, the #77 raw-level mind
rule and the flexible `post_clear` scope existed. A mutation test that asserts the historical
expectation would fail against correct code, and "fixing" the code to match the old table
would regress owner-validated behaviour. Each row was therefore re-derived from the
implemented rule and documented as drift instead of silently rewritten:

- removing one crystal item flips nothing, because no crystal item gates a location;
- removing one mind copy flips nothing, because the bands follow the raw level and the copies
  only cap effective attrs (the real boundary is 4 copies for zone 5, 3 is not enough);
- removing `post_clear` loses Tactics and crystal bands 6–9 only, because the Extreme bosses
  hang off zone 6;
- removing the starting actor's precollected item keeps the 3-distinct-clear goal reachable
  through the N-1 other characters, losing exactly that actor's 15 locations.

### Why the assertions are exact deltas

"Something became unreachable" is satisfied by a broken graph as well as by the intended
mutation. Every case asserts the exact location set that must disappear, so a mutation that
overshoots fails. The failure message names the mutated row, and a deliberately wrong
expectation was confirmed to fail — a mutation suite that cannot fail is worse than none.

---

## 2026-11-29 — Issue #55: the production matrix replaced the reference simulator as the source of truth

### Why the empty-sphere rule needed a precise definition

`get_spheres()` stops at the first empty sphere, and address-`None` milestone events create
spheres with no checks. Treating both as defects would have flagged every correct seed;
treating both as fine would have hidden a real pre-goal gap. The assertion counts only real
checks, collects event items before testing the goal, and fails only on an empty sphere
*before* the goal. A sabotage run now produces `empty sphere … before the goal` instead of a
confusing downstream failure.

### Why the measured bands dropped by half

The §5.7 baseline came from the reference simulator, which implemented the conservative gates
differently and ran the retired difficulty models. Measuring the production world with the
production acceptance matrix gives goal p50=5 / p90=7 / p95=7 / max=10 against the simulator's
median 11 — the goal is far earlier than the historical document claims. The reference bands
are kept as history with a dated annotation; the CSV from the acceptance run is the number to
quote from now on.

---

## 2026-11-29 — Issue #90: adoption rebuilds state from the stream, never from a replay

### Why adoption is a consent flow, not a second replay

A save without `bbee_ap` is not corrupt: it may be older than the mod, imported, or have
lost the ledger. Replaying the stream would re-grant characters, re-queue traps and re-apply
fillers whose effects already happened. The flow therefore rebuilds only the AP-owned
desired state from the prefix that was already received, records unknown ids, moves the
cursor to the stream end and commits once. The player sees one consent prompt before the
rebuild and one summary after it; a decline leaves the save and the namespace untouched.

### Why the cursor is anchored to a connected replay

Adoption cannot know how many items the server thinks the slot has while offline. Setting a
cursor from a stale or empty local stream would make the next replay look like "new items"
and re-apply the very effects adoption exists to skip. The service therefore waits for the
connected `ReceivedItems` replay. AP sends no packet at all for an empty stream
(discovery 17 / #74), so an empty view is accepted only after a connected grace window;
otherwise a slow replay would be indistinguishable from "nothing was ever applied".

### Why the save facts and the stream facts are used for different things

The save is authoritative for what the game owns (characters, raw mind level, crystals,
tactics, boss records). The AP stream is authoritative for what the mod granted (potential
lines, mind copies, crystal usability, zone access). Adoption never converts save progression
into items: an owned crystal that is not in the stream gets its unlock location but not the
usability item; an owned character is recorded as data but not granted. Conversely, the
desired-state sets are rebuilt from the stream, because those items were already received
and skipping them would silently downgrade the player.

### Why mind follows #77's raw prefix

Issue #90 text says the effective prefix (`min(raw, 5 × copies, 50)`), which conflicts with
the owner-validated #77 rule that the raw level fires the 50 checks. The owner resolved it in
favor of #77: adoption sends `1..min(raw,50)` and the effective value stays the cap for
attrs/slots/effects. This keeps live level-ups and adoption on one rule.

### Why only the shared bosses are adopted

`bossRecordMap`/`dungeonBossRecordMap` are global and cannot prove which character killed a
zone boss; discovery 08 and #82 already rejected deriving per-character checks from them. The
three shared bosses are actor-independent, so the save can corroborate them safely. The keys
are passed as strings to `SceneStageBase.Get` and followed through `RelatedSceneName`, so
`boss_suea`/`boss_sueam` collapse to one `BossId`.

### Why clears stay corroboration-only

`actorRecordMap.finishTimes > 0` proves an actor cleared at least once, but it is not bound to
the AP seed and cannot distinguish this seed's clears. The owner chose to follow #83: the
aggregate is read and logged (so a support log explains the save) but it sends no clear
location and never advances the three-character goal. The live `Quit` edge and the AP checked
set remain the only clear sources.

### Why the unmapped repair pass distinguishes adopted history

The unknown-id queue is the only record of an item the mod could not apply. For a normal
ledger the cursor stops before it, so a later version naturally re-applies it and the queue
entry only needs pruning. For an adopted ledger the cursor is already past it, so the repair
pass must apply the now-known receipt from its recorded stream position. Trap/filler entries
are pruned instead: replaying a historical one-shot effect after adoption would violate the
core guarantee. The pass also keeps entries whose recorded position no longer matches the
replay, because guessing an item identity is worse than leaving a diagnostic.

### Verification shape

The family plan, stream rebuild and repair policy are pure and unit-tested; the save reader is
a read-only JS module checked by a Node mock harness. The in-game pass needs a real non-AP
save copied into a fresh namespace: accept the prompt, verify one save/summary, no item
toasts, no re-grant and no trap/filler replay, then a second load without a second summary.

### In-game validation (2026-11-29)

The first attempt exposed a #88 dialog defect rather than an adoption one: the game's JS
callback and the Puerts `setInterval` poll failed to deliver the Yes/No result, the host's
`closed without a result` safety net defaulted to `false`, and the consent was declined.
The primary result path is now a C# `ui.dialogPoll` call every 100 ms that reads
`DialogBox.windowResult`; confirm-only dialogs keep the close fallback, but a Yes/No answer
is never auto-declined. The next run logged `poll settled … accepted=True` for both
prompts and the adoption ran.

The clean imported-save run adopted a 4-item pre-existing prefix (`cursor=4`, `adopted=True`,
one save), queued 43 corroborated checks, and then received 39 items as the **rewards for
those checks**. Those rewards were applied live (cursor 43, `replay skipped 43/43`); they are
not a replay of pre-adoption effects. The `effects=0` summary is the proof: the prefix had no
trap/filler, while the new trap/filler rewards legitimately apply afterwards. A previous
run's stale ledger (`cursor=61`, old hash) produced the expected `BLOCK_HASH` before the
namespace was reset; the clean rerun had no ledger error. This distinction is now recorded in
the #90 reference so a future pass does not mistake the reward stream for a failed adoption.

The second load was also validated (2026-11-29): the namespace was `ready`, the ledger read
at cursor 43 with `adopted=True`, `replay skipped 43/43`, the server reported `checked=43`,
and there was no adoption prompt, summary, `applied` line, duplicate check or item toast for
the pre-existing inventory.

The decline path was then tested. The consent decline itself worked (`poll settled
accepted=False`, no ledger, no summary), but the tactics watcher still sent its four threshold
checks because #84 deliberately gated it on AP mode + a loaded save rather than the ledger.
A declined adoption must apply no AP state, so `ApTacticsWatcher` now waits for
`ApItemApplier.LedgerLoaded`; the #84 quick-copied-save path is superseded by #90 adoption.
The clean retest passed: the foreign prompt was accepted, `checked=0` on connect, the
adoption prompt was declined, and no tactics/check line followed.

The mismatch path was tested with the #83 ledger save (`seed 2424…`, slot 2) placed in the
2119 namespace. The applier read it and blocked before any item (`BLOCKED: the save ledger
belongs to seed '2424…', but the server seed is '2119…'`), showed the `adopt-mismatch`
dialog, and did not apply/save anything; the character firewall also refused the
starting-character grant. The blocked replay still produced item toasts, so item toasts are
now suppressed whenever the ledger is blocked (as well as while it is unloaded/adoption is
active).

The unknown-id repair was tested with a synthetic room: the start inventory contained
`6200999`, absent from the first `slot_data`, so adoption recorded `unmapped=1` at index 0
with `adopted=True`. The same room was restarted with `6200999` mapped to
`bbee_item_character_102201`; the next load logged `unmapped repair resolved=1 applied=1
remaining=0`, `replay skipped 44/44` and `ledger saved … unmapped=0 adopted=True`. This
confirms the later-version repair path for an adopted ledger.

---


## 2026-11-29 — Issue #87 follow-up: Expert buffs and training progress are V1, heat forcing is not

### Why the modes alone were not enough

Unlocking Normal/Advanced/Extreme made the mode chooser usable, but Extreme's five
`ExpertModeConf` buffs stayed behind the native Susanoo/heat purchase requirement and the
training stages 16–52 stayed behind the native heat-training conditions. The owner
clarified that unlocking this progress is part of V1. The fix writes the save-level
`heatRecord.expertModeUnlock` list to every `ExpertModeConf` id, clears the active/DB
`ExpertBuffList` `IsLock` flags, and raises `heatRecord.currentLevel` to the last
`HeatLevelConf` row. That is the state the native purchase/training handlers would reach
after paying each cost and beating each condition; the AP layer never calls the purchase
API and never spends the native currency.

### Why the training level is unlocked too

The screenshot's stage tree (16, 20, …, 52) and the `??????` heat rows are gated by the
training level and the heat cap, not by `expertModeUnlock`. Setting
`heatRecord.currentLevel` to the last `HeatLevelConf` row makes the higher `HeatConf`
`unlockLevel` rows and `HeatEffectConf` thresholds selectable. The first pass set only the
save field; F1 showed `heat=10/10` but the HeatMenu stayed locked because
`HeatUtil.CurLevel`/`HeatMenuBase.CurHeatLevel` read `DB.Heat.CurHeatLevel` (or the global
team heat data). The fix syncs both mirrors. It does not write `conditionReachCount` or
`modeMaxHeat`: those are progression counters, and the training level is the user-visible
gate. It notifies `DB.Heat.OnHeatLevelChange` so the menu rebuilds the stage tree.

### Why `currentExpertMode` and the heat selection stay untouched

Unlocking is not the same as enabling or forcing a preset. `currentExpertMode` is the
player's selected buff set, and `selectMap`/`effectMap` are the player's heat composition.
Writing them would repeat the #87 preset-stuck defect and would decide the run's difficulty
for the player. The module therefore only writes `expertModeUnlock`, `currentLevel` and
`IsLock`; the player toggles the unlocked buffs and chooses the heat in the vanilla menu.
This keeps the V1 contract "modes + all progress available" while leaving forced
max/default/read-only to #108.

### Why both the DB mirror and the live HeatUtil list are repaired

`HeatUtil.ExpertModeHeatDatas` prefers the live team/solo heat data over
`DB.Heat.ExpertModeHeatDatas.Value`, and the HeatMenu reads that object. Unlocking only the
DB mirror left the five Expert rows locked in the screenshot even though F1 reported
`expert=5/5 locked=0`. The repair now clears `IsLock` on both copies, and wraps
`HeatMenuBase.InitExpertMode` so the live list is repaired before the tiles are built.

### Why the `Gen/Xlsx` namespace bug mattered

`Gen/Xlsx` exports the table namespace as `Xlsx`, not at the module root. The old
`unwrap(tryRequire("Gen/Xlsx"))` returned the root, so `ExpertModeConf` and
`HeatLevelConf` were invisible and the `maxPhase` diagnostic was always 0. Resolving
`module.Xlsx` fixes the expert table, the training table and the mode diagnostics. This is
the same #77 runtime finding that the zones module already handled.

### Validation after the CurHeatLevel sync

The 14:51 log loads the 38,111-byte v3 module and opens the HeatMenu four times with
`difficulty=… expert=5/5 locked=0 heat=10/10 uiHeat=10 … errors=0` and
`bootstrap heat=10`. The five `Entropy ≥ 15` rows are heat-value effects: they become
selectable by raising the selected heat to 15 once the cap is unlocked; they are not the
training-level gate. The stage tree is unlocked at the data level. A post-restart
screenshot is the remaining visual confirmation.

---

## 2026-11-29 — Issue #83: a clear is a resolved final phase, and the goal is ledger state

### Why the clear is not `OnBreedQuitNormal`

`RestoreFromHalfWay` calls `OnBreedQuitNormal(true)` when it reloads an already-cleared
run, so that seam would re-send a clear on every reload. `BattleBreedRun.Quit` is the
earliest safe edge: it is before the result screen and before `BreedDungeonBalance`, and
only a genuine run end reaches it. Its mode alone is not proof, so the run must also be
resolved (`dungeon.finished`, or `currentPhase >= maxPhase && curPhaseInfo.finished`). The
fallback is not cosmetic: the client's `dungeon.finished` was observed false at the `Quit`
edge of a real Master clear (discovery 09 §7.4). Restore adoption is the 1 Hz poll, not a
second wrapper on the restore path, so there is one rule for "this run is a clear".

### Why the cleared set lives in the save ledger

The game save only has per-actor `finishTimes`/`finishIds[]` aggregates; they are not bound
to the AP seed and cannot distinguish this seed's clears. A process-global set would break
`#71`-style save isolation and would make "new seed/slot starts empty" a convention rather
than a data guarantee. The ledger already validates seed/team/slot and commits through the
same `ManualSave` boundary as items, so `clearedActors` and `victorySent` are additive
schema-1 fields there. Old ledgers parse with an empty set and `victorySent=false`; there
is no schema bump because the fields are append-only, matching the #80 catalog decision.

### Why the goal waits one poll after the third clear

The clear event is handled on the game's `Quit`/result drain. Sending `ClientGoal` from
there would put a socket action in the critical game path and could race the clear check.
The event only records the actor; the 1 Hz poll queues every missing clear location first
and then the goal. Both go through the same bounded sender, so the location packet is
before the `StatusUpdate` packet, and the accepted #10 ordering is structural rather than
timing-dependent.

### Why the client reads `GetClientStatusAsync` and why it only stores the result

The server's `DataStorage` status is the only authoritative "this slot already won"
signal. It must be read asynchronously: the synchronous overload blocks and throws inside
a packet handler. The continuation therefore runs on the socket thread and only writes an
int; the watcher reads it on the Unity thread. A `ClientGoal` result is folded into the
ledger as `victorySent`, so a reload does not depend on the query completing again. The
goal is still never sent from the socket callback or while disconnected.

### Why server checked clears are merged back into the ledger

The clear location and the ledger save are two writes: the AP check can reach the server
just before a crash that loses the ledger. Merging the server's checked clear locations
into `clearedActors` on connect restores the goal count from the authoritative state, and
it also makes a reconnect with a reset claim set harmless. It is not an adoption source for
arbitrary progression: only the 17 catalog clear keys are considered. The merge can also
pre-populate most actors after a reconnect; a fourth-clear **location** test must therefore
use an actor whose clear is still unchecked (or a fresh room), otherwise the event logs
`already recorded` and no new check is queued. The 2026-11-29 Es (`103401`) pass hit exactly
that: the no-second-goal half passed, the own-location half was already checked. In that
test setup the goal completion releases/checks the remaining locations, so a post-goal
clear cannot be a new location at all; this is a test-environment limitation, not a watcher
defect, and the distinct-fourth-clear rule remains covered by the policy/JS harness. Naoto
`103101` is not entitled in that 3-DLC room, so the seed had no 17th clear.

### Why the JS observer still needs a per-run marker

The `Quit` edge and the adoption poll can both see the same run in the same arming window
(the poll can notice the resolved final phase before `Quit`). The marker on the run object
emits once per run; the C# ledger/catalog is the durable per-character dedupe. The two
layers exist for different failures: the JS marker avoids a duplicate edge event, the
ledger avoids a duplicate check after a reload or reconnect.

### Why the log tabs are uncapped

The 100-row limit on Received, Sent and Server events was a POC-era guard, not a panel
requirement: the panel already renders only its 13 visible rows, so keeping the full session
history costs list memory, not per-frame rendering. The dedupe keys still prevent a
reconnect replay from duplicating a row. `UI/LogMaxEntries` was removed rather than
defaulted higher, because a configurable cap silently truncates the evidence the log exists
to provide; the #83 test 1 pass hit exactly that on all three tabs.

---

## 2026-11-28 — Issue #85: DeathLink is an edge, not a run-end state

### Why the send hook is only `NotifyPlayerDie`

`Quit(LoseQuit)` looks like the natural run-end place, but three different events share it:
a real death, the API-error give-up and the internal `MannulBattleLose` forced loss. Sending
from `Quit` would broadcast a DeathLink for a deliberate give-up or an API failure and would
make loop prevention depend on a flag. `BattleBreed.NotifyPlayerDie` is the game's final
self-death edge: it runs after reborns are spent, it is the one path that starts the real
death show, and both forced-loss paths bypass it. The wrapper therefore observes this one
edge and never wraps `Quit`.

### Why the suppression marker outlives the kill

The two kill paths bypass `NotifyPlayerDie`, so no echo is structurally possible today. The
`suppress`/`applying`/`lastIncoming` markers are defense in depth for a future game patch
that changes the kill paths. Clearing `suppress` when the death notification itself arrives
would be wrong: a second notification in the same run could escape. It is cleared only when
the run sequence changes, which is the next run; `applying` is the one-kill lock and can fall
when the run object is gone, because the apply gate already refuses a link with no run.

### Why the mouse/keyboard state matrix lives in JavaScript

Only JavaScript sees `BattleJs.Instance.BattleClassName`, the live `BattleState`, the run's
`dungeon.finished`, the HUD and the pause window. The C# side can answer the AP questions
(session, slot_data, own source, generation, namespace) but cannot decide between
`MannulBattleLose` and `Quit(LoseQuit)`. The split is therefore: C# owns the AP gate and the
one send/one apply policy; JS owns the game-state gate and the kill. This also keeps the
watcher testable without a running battle.

### Why the AP generation is part of the arm signature

A DeathLink is ephemeral. The only way a local death could be queued is the 1 Hz outbox
fallback surviving a disconnect. `deathlink.arm` carries the AP session generation, and a
generation change clears the JS outbox and emit set; a send that cannot happen (disconnected
or disabled) is acknowledged and dropped. The wire also has no persistence: the client only
publishes a bounce while the session is connected and the client's DeathLink send is one
attempt, never a retry. This is the same rule as the discovery's drop policy, made explicit
in code rather than relying on the watcher's poll timing.

### Why the outbox has an ack instead of a fire-and-forget event

The JS event is the primary sender. The outbox plus `deathlink.ack` exists only to recover a
local death whose event was stranded in the same live session; a successful or failed send
consumes the entry, so the next poll cannot duplicate it. The C# claim set is the second
dedupe. Without the ack, a recoverable event and a claimed event would fight each other every
poll; without the outbox, a missed `runtime.push` would silently lose the only link the run
will ever produce.

### Why the `DeathLinkService` is not used directly

The client already owns a per-session socket subscription and parses `BouncePacket`s itself,
so it does not expose the library session. Creating a second `DeathLinkService` would be a
second receiver on the same socket and would bypass the facade's generation checks. The tag
is still sent at login, the packet path is recreated on every login, and the own-source filter
is explicit (the library's last-send filter is not enough when the client sends through a
queued worker). This is the service recreation the issue asks for, in the architecture the
mod already has.

### Why the cause has no character name

The repository has no actor-name table, and resolving the game's localized actor name would
add a fragile table dependency to an outgoing sentence. The cause is still a full sentence
for other games' clients — `"Alice died in a Breed run at depth 3 on Advanced"` — and the
actor/dungeon/killer stay in the local log. Difficulty uses the player-facing names
Normal/Advanced/Extreme; `Master`/`Expert` never leak.

### Why the reborn acceptance gets its own probe

The reborn rule is the one DeathLink path that cannot be reached with the vanilla flow on
demand: a run may have no reborn blessing at all, and the game's own HP-zero handling consumes
one before `NotifyPlayerDie`. The `Diagnostics/RebornProbe` key raises the player's
`ActorAttrMgr.ExtraRebornCount` by one, which is the game's own "extra reborn" attribute, so
the first test death revives and the next one reaches the send hook. It is opt-in
(`Diagnostics/RebornProbe`, default `F5`), inert outside an individual Breed run, and writes
nothing to the save. The before/after `extra/max/remain/used` values are logged because the
runtime cache refresh is exactly what needs in-game confirmation.

### Why the new room needed a fresh seed

The first 38283 room put `BBEEDeath` in slot 1 and `BBEETest` in slot 2 because
`Generate.py` sorts the player files and `bbee-1.yaml` sorts before `bbee.yaml`. The
`Ap/99839687692885328572` namespace was created for slot 1 (and world 1.0.0), so #71's
identity guard correctly blocked with "the namespace was recorded for slot 1, but the
server reports slot 2". That guard is the save-isolation contract, not a bug: applying a
stale room's progress to a new slot is exactly what it exists to prevent. The room was
regenerated with a fresh seed (`24249469815865304824`) and the old `998…` folder was left
untouched. A future two-slot tool could name the main player file so it sorts first, or
the test should always use a fresh seed/namespace.

### Why the second slot is a protocol client, not a second game

DeathLink is a server bounce; the receiving game only needs another slot to be present in
the room and tagged with `DeathLink`. Requiring a second game install would make the most
important receive tests impractical. `tools/apworld/send_deathlink.py` uses the AP checkout
from the server image, connects as `BBEEDeath` with the `DeathLink` tag and sends one real
`Bounce`. That exercises the same server → client path as another player; a local hotkey
injection would not prove the socket, the tag or the own-source filter.

### Why the outgoing event is not a received link

The JS `NotifyPlayerDie` wrapper pushes the same `DeathLink` event family that the client
uses for an incoming bounce. The watcher distinguishes them by event source/`direction`,
but the UI first showed `DeathLink received from notifyPlayerDie` on every natural death.
The UI now skips a `DeathLink` event with `direction=outgoing`; only the client-sourced
bounce and the self-test drive the received toast. The log proved the same send once per
run and the own-bounce filter still work. The 2026-11-28 retest validated it: a natural
death logged `sent DeathLink … source=poll`, the own bounce was ignored, and no false
`DeathLink received from notifyPlayerDie` toast appeared.

### Verification

`dotnet test` **289 passed** (10 new policy cases); Debug/Release 0 warnings / 0 errors;
`node --check js/bbee_deathlink.js` plus a Node mock harness pass. In-game/real-server pass
completed 2026-11-28 on the fresh room `24249469815865304824`: natural death sent exactly
once, the own bounce was ignored, F5 added `extra=0->1 remain=0->1` and the reborn death did
not send while the next death did, an incoming `BBEEDeath` bounce applied `kind=fight` in a
fight and `kind=non-fight` in a non-fight state, and a lobby link was dropped
`not-breed-battle`. The reborn probe's `RebornMax` getter stayed `0`; the death logic uses
`RebornRemain`, which moved to 1 and consumed correctly. The owner validated the remaining
checklist items outside the captured last-launch log.

---

## 2026-11-28 — Issue #84: tactics are a save-global count, so the checks are a fixed prefix

### Why ten thresholds, not one check per tactic

`blessSelect` is a save-global map with no actor key and no “character X collected tactic Y”
record. A per-tactic family would be 298 checks, duplicate the game's collection UI and create
a large amount of state for very little readable information. The fixed every-15 prefix up to
150 is compact and survives a table update that adds or invalidates tactics. It also makes
adoption trivial: send every threshold at or below the current count once.

### Why the valid set is read live, never from the dump

The offline extraction has 298 valid `BlessConf` rows; the installed 2026-11-25 build reports
297. The thresholds are fixed, so the difference changes no key, but a watcher that copied
298 would still be wrong for the live table. The module computes
`BlessConf.All.filter(row => !row.invalid)` every read and intersects it with the save map, so
an invalid row or a table revision can never inflate the count. Only `quality > 0` is
collected; quality 0 is a legacy/empty key, and a repeated selection only raises quality.

### Why the bulk path is adoption, not an event source

`UnlockBless()` fills every missing `BlessConf` key at once (including invalid rows). Wrapping
it per filled key would be the wrong model: it is a GM/story path, not 298 player actions. The
postfix therefore only re-reads the resulting count; the C# watcher then sends the crossed
thresholds (at most the ten fixed ones) once. The same read runs from `UpdateBlessRecord`
(primary seam) and the 1 Hz `tactics.state` poll (fallback and restore adoption), so a missed
wrapper cannot lose a check.

### Why the count alone is enough for dedupe

The count is monotonic for new tactics and the location is the threshold, not the tactic. The
per-save claim set plus the AP client's checked/pending sets are the authority; the 1 Hz poll
can run forever without duplicate sends. A disconnected client claims nothing, so the next
connected poll sends the crossed prefix exactly once. The world already owned the ten ids, so
this issue changed no world data, `slot_data` or catalog.

### Why the watcher does not require the item ledger

The tactics count is pure game-save progression; it is not derived from AP items and no item
gates it. Copying the mind watcher's `LedgerLoaded` gate would therefore block the only
practical quick test: a vanilla save copied into an AP slot has no `bbee_ap` ledger, so #74 is
in `AdoptionRequired` until #90 lands. The issue specifies the gate as AP mode + a loaded save,
and `GameGate.IsSafeForApState` still enforces the AP namespace and save readiness. That lets a
copied save report its tactics while the item replay correctly stays blocked. The C# watcher
now uses exactly that gate; there is no check-side effect from the item ledger.

### Status

`dotnet test` is **279 passed** (10 new catalog/policy cases); Debug/Release are 0 warnings /
0 errors; `node --check js/bbee_tactics.js` passes and a Node mock harness covers the 15/50/60/
150 boundaries, invalid and quality-0 rows, repeated quality, bulk unlock, DB fallback and
the disarmed path. The Release DLL + `js/` were copied to
`BepInEx/plugins/BbEeArchipelagoMod/`; a game restart is required. The in-game checklist is in
[`docs/reference/84-tactics.md`](docs/reference/84-tactics.md); the in-game pass is validated
for prefix adoption and reload dedupe.
For the quick non-AP-save pass, vanilla `Save/1` was placed in AP namespace
`56172994536772365663` as the free **slot 4**, with the namespace backed up locally; existing
slots and the sidecar were not overwritten.

### In-game progress (2026-11-28)

The copied save has 73 collected valid tactics and no `bbee_ap` ledger, so the item applier
correctly reported `AdoptionRequired` (#90); the tactics watcher ran anyway because it only
depends on AP mode + a loaded save. The live count was
`collected=73 valid=297 crossed=[15,30,45,60]` and the watcher sent exactly those four
locations; the server console received `Tactics Collected — 15/30/45/60` once each. A save
reload re-armed and re-read the same count but produced no second `sent` line and no second
server batch. `updateSeen=False` shows the adoption came from the 1 Hz poll, not the wrapper.
The wrapper, bulk `UnlockBless`, invalid/quality-0 rows and the 150+ cap remain unit/harness
coverage; they were not exercised in-game. Cleanup completed: the temporary slot-4 files
were removed, `PlayerData` was restored from the backup, and the namespace now matches the
pre-test backup.

---

## 2026-11-28 — Issue #82: a boss is a room, and the live phase is the only adoption source

### Why one watcher covers both boss families

The three shared zone-5/6 bosses and the 136 per-character zone 1–4 bosses come from the
same signal: a finished `Boss`/`FinalBoss` room whose `stageIdx` resolves to a
`SceneStageBase.BossId`. Splitting them into two modules would duplicate the same
`RequestFinishStageData`/`RequestSelectBlessReward` wrappers and the same room scan for a
different key template. One module keeps the wrapper ordering with `bbee_zones.js`
deterministic (zones installs first, bosses wraps it), so a boss room that also ends a
phase still emits the zone check first. C# still owns the frozen whitelist, the key
resolution and the only `CheckLocation` call.

### Why the scan walks `curPhaseInfo.rooms`, not `currentRoom`

`BattleBreedRunBase.currentRoom` returns `null` once `curPhaseInfo.finished` is true, which
is exactly the state of the last boss room in a phase. Reading it would lose the final boss
of every phase, including Susanoo/Izanami. The poll therefore walks the current phase's
`rooms` array and keeps every room with `finished === true`. Previous phase objects are
scrubbed when the next phase opens, so this still cannot resurrect an old phase; it only
makes adoption of a restored current phase work. The finished flag is the game's own room
completion, not a kill animation, so a timeout or death cannot emit.

### Why `stageIdx` is never parsed

`stageIdx` is a string stage key (`Stage05/boss_sueam`), and the save's boss-record maps use
the same strings. `parseInt(stageIdx)` queries `NaN` and silently resolves nothing
(discovery 24 §4.3). The module passes the raw key to `SceneStageBase.Get` and follows
`RelatedSceneName` when the visible stage redirects to the real row. Several `boss_su*`
variants therefore collapse to the same Susanoo location, which is intended.

### Why a zone boss must match its own zone

The zone 1–4 whitelist is not enough: a boss can appear in another phase (for example
Sweeper as an ordinary later-phase boss) or in the zone-5 bonus pool. The rule is
`roomType == Boss` **and** `phaseIndex == boss's zone`. A `FinalBoss` room never resolves a
zone boss; the shared family owns those. This is what keeps "ordinary phase bosses never
emit the shared keys" true, and it also prevents a repeated zone-boss check from a
misplaced room. The `BossId`, not the stage suffix, determines the zone.

### Why dedupe is live-only and keyed by the location

The game's `bossRecordMap` / `dungeonBossRecordMap` are global and keyed by stage, not by
character, so they cannot prove that character X killed a boss. They are never read for
adoption. The JS session map is keyed by the canonical location key: a shared boss is
shared across characters, a zone boss is per character. The C# watcher adds its per-save
claim set, and the AP client's checked/pending sets are the reconnect authority. On save
load the module is re-armed and the current phase is re-scanned; a currently finished boss
room is adopted once if the AP state lacks it. That is the only restore path.

### Why the boss-record wrapper is logging only

`UpdateDungeonBossRecord` runs on the server model before the finish response, so it is a
useful rollout cross-check, but it is global and has no actor. It is wrapped only to log
`dungeon/stageIdx/BossId/family/perfect/useTime`; it never emits a `Boss` event. Keeping it
optional also means the module still arms when the server-model class is not visible in an
environment.

### Status

No world change is needed: discovery 24 and the committed catalogs already contain all 139
boss locations, and the existing room seed already places them. `dotnet test` is
**269 passed** (11 new catalog/policy cases); Debug/Release are 0 warnings / 0 errors;
`node --check js/bbee_bosses.js` passes and a Node mock harness covers both boss families,
the two seams, shared dedupe, wrong-phase/unknown exclusion, Co-op exclusion, restore
adoption, the disarmed path and the logging-only cross-check. The in-game checklist is in
[`docs/reference/82-boss-location-watcher.md`](docs/reference/82-boss-location-watcher.md).

### In-game progress (2026-11-28)

The owner-validated scope passed:

* zone-1 Watcher and Sweeper each queued their per-character key once
  (`bbee_<A>_zoneboss_350601`, `bbee_<A>_zoneboss_355202`); this exercises the ordinary
  `Boss`-room path, the `SceneStageBase` resolution for both zone-1 stage markers and the
  two-possible-boss layout;
* per-character dedupe across characters: the same zone-1 boss on a second character
  queued its own `bbee_<B>_zoneboss_<BossId>` key without repeating the first one. The
  shared-key repeat sub-check was not exercised because the shared bosses are deferred;
* restore adoption: a finished boss room was re-scanned after a reload/reconnect, adopted
  once with `source=…:poll` and did not duplicate on the server.

The owner deferred the shared zone-5/6 bosses (Master Susanoo, Expert Take-Mikazuchi/
Izanami), the ordinary-phase-boss negative checks and the Co-op/Team exclusion to a later
pass. They are not failures, and nothing in the validated result changes the design.

---

## 2026-11-28 — Issue #80: fillers are buffered ledger receipts, and only the boundary differs

### Why the two mind currencies are treated differently from EP/Repair

EP (`EBreedDungeonResType.Coin`) and a Repair Kit are **run-scoped** resources: EP belongs
to `ModelBreedDungeon`, and a Repair Kit is a healing-flask charge on the run's fesActor. A
receipt received in the lobby therefore has no run to touch; it must wait for the next run.
AP (`EResourceType.Currency` id 1) and Fragmented Mind
(`EResourceType.ConsciousCrystalFrag`) are **save-level** `ModelPlayer` resources, so they
have no reason to wait for a run. The issue allowed applying them at the next room start,
but the owner chose the stricter contract: they are consumed only on a safe lobby tick.
That keeps a mid-run receipt out of the room's server exchange and out of the results screen,
where the game recomputes and submits the run's currency reward.

### Why the Repair Kit is a fesActor grant in the room-load prefix

The item is a **kit**, not a heal: it must add one usable run healing flask. The room player
is created from the run fesActor (`breedSelfPlayerLoad` → `SyncAttr`), so a kit cannot be
added to the live player capacity (`ActorAttrMgr` only exposes `SetHealthFlaskUseCount`).
The module therefore works in the `breedSelfPlayerLoad` **prefix**: it increments the
fesActor `EAttrType.HealthFlaskCount` (or decrements `HealthFlaskUseCount` to refill one used
flask) on both the client run copy and the server model copy. The HUD max is the current
capacity (`MaxHealthFlask`); `HealthFlaskCountMax` is only the absolute attr clamp. The native player load then creates the room player with the kit. The
room-finish active-info sends `HealthFlaskUseCount` but not `HealthFlaskCount`, which is why
the server model copy is updated too. A full flask count keeps the receipt queued, matching
the usual “do not waste a kit” rule. A direct `Attr.SetHP` heal was the first implementation
and was corrected by the owner during the in-game pass.

### Why EP goes through the run's own server model

The game's client EP number is a protobuf copy of `ModelBreedDungeon.resourceInfo.count`; a
client-only `+200` would be overwritten by the next room response. The game already has an
in-process debug frame that calls `ModelBreedDungeon.Instance.addResource(Coin, …)` and
copies the resulting map into `BattleBreedRunBase.SilentInstance.dungeon.resourceInfo.count`.
The module uses exactly that path and invokes `DB.Battle.ResNumChange` for the HUD, so the
grant behaves like a room reward and survives the next server response. The damage/refresh
semantics of `addResource` are the game's own.

### Why in-run receipts apply on the next main-thread tick

The owner wanted a filler received while a run is active to be granted immediately, not at
the next room. The 1 Hz watcher tick is the safe main-thread boundary: EP goes through the
run's server resource model (`addResource` + client map/HUD); a Repair Kit uses the **live**
player (`SetHealthFlaskUseCount - 1` to refill a used flask, or
`SetExtraHealthFlaskCount + 1` as a fallback) because `ActorAttrMgr` exposes no
capacity setter and the fesActor copy is stale until the room finishes. A queued kit is
re-evaluated on every tick, so using a flask (`HealthFlaskUseCount` rises on the live Attr)
releases the queued kit on the next tick. The room-finish active-info sends both
`HealthFlaskUseCount` and `ExtraHealthFlaskCount`, so both live paths persist; the
`breedSelfPlayerLoad` prefix remains for kits queued before the room (capacity/refill on the
fesActor, so the player is created with it), and the room-start EP postfix remains a
boundary fallback.

### Why the balances are derived and the report is index-based

`fillerBalances` started as four independent counters, which can drift from the queue after
a reload or a partial commit. They are now recomputed from `bufferedFillers` on every change
and on load. The JS reports the **stream indexes** it actually applied; the ledger removes
only those, so a receipt that arrived after the boundary survives and a duplicate/stale
report is a no-op. This is the same exactly-once shape as the trap state and avoids a second
queue.

### Why catalog_version stayed 1

`docs/reference/63-slot-data.md` says an append-only id addition bumps `catalog_version`.
For #80 the owner chose to keep `1`: the new fillers are pure additions, an updated mod
accepts every older seed, and only a stale mod would stop on the new ids (the ledger records
that safely). The exception is documented in the slot-data reference so the rule and this
decision do not get confused later.

### Verification shape

The C# policy is pure and unit-tested for the boundary table (EP and repair kit at the run
tick, EP summed, one repair kit per tick/room load, full-flask queueing and release,
lobby-only AP/frag, run/mode/finished gates, amounts, overflow). The JS module is checked
with a Node mock harness that exercises the run tick, room load, lobby, preparation room,
finished run, team mode, full/used flasks, replay and disarm. The in-game pass is still
required for the real `addResource`, live flask grant and the lobby tick.

### First in-game result (2026-11-28)

Test 1 (lobby AP) passed on the new room: one `bbee_item_filler_ap` receipt was applied
exactly once (`applied index=1 item=6205003`, ledger `fillers=1 filler=…ap1`, then
`[AP:Fillers] consumed 1 filler receipt(s) (ap at lobby) pending=0`), the mind screen
gained the expected 10000 AP, and a reload logged `fillers=0` plus
`replay skipped cursor=2/2` with no second consumption. That confirms three things the
unit tests could not: the lobby detector (`BattleClassName === "BattleLobby"` with no run
and no prep) is correct, `ModelPlayer.AddResource` + `RC.UpdateChanges` persists through
the normal save, and the `filler.apply` returned-consumed path commits before the replay
can re-offer the receipt.

Test 2 (lobby Fragmented Mind) passed the same way (`item=6205004`, ledger
`filler=…frag1` → `consumed 1 … (frag at lobby)` → `frag0`, F1 `applied=…frag1`).

Test 3 (EP at the room start) passed: `item=6205001`, ledger `filler=ep1` while in the
lobby, then in the first room `class=BattleBreed pending=0 applied=ep1` and the receipt
was removed exactly once. That also exposed a diagnostics-only flaw: the policy's action
string was overwritten by the “flasks are full” branch even when no Repair Kit was queued.
The message composition is fixed in the same change.

The first Repair Kit attempt only proved full-HP queueing under the old direct-heal
implementation. The owner then corrected the requirement: the item **adds one repair kit**
(run healing flask), it does not heal. The module and policy were reworked to the fesActor
room-load grant described above; the in-game repair test is pending on the rebuild.

Final in-game results (2026-11-28, after the fesActor/flask and run-tick rebuilds):

* Repair Kit: the queued receipt refilled a flask at the room load/tick; a kit received
  mid-run applied within ~1 s (`repair kit at run tick`). The first build showed
  `flask=2/99` because `HealthFlaskCountMax` was used as the cap; the cap is the HUD max
  (`MaxHealthFlask`/capacity), so the queue/release rule now matches the flasks the player
  actually sees.
* Mid-run AP+Frag: two receipts stayed `pending=2` with `applied=ap0/frag0` through the
  results and the run end, then `consumed 2 … (ap at lobby; frag at lobby)` only after
  `SceneLobby`; the ledger kept `fillers=2` at `roomCounter=0`.
* Reload/replay: EP+Repair sent in the lobby survived a save reload (`fillers=2
  ep1/heal1`), the reconnect logged `replay skipped cursor=19/19` without re-buffering,
  EP applied once at the room start, and the queued kit was released after a flask was
  used (`pending=0`). No filler errors.

That completes the #80 in-game acceptance.

### Why the 15 pool-1 debuffs and not a new effect system

The game already ships a curated 15-entry individual debuff pool
(`BreedDungeonSanBuffPoolConf`, `poolId = 1`) with localized HUD names and the exact
`applySanBuffs()` lifecycle. Reusing `sanDebuffsRound` keeps the effect visible, saved
with the run and re-applied by the game, and avoids a second balance surface. The mod
file owns the game `buffId`s; the AP world only sends `bbee_item_trap_short/zone/run`.

### Why the room counter is in the ledger, not a mutable `roundsLeft`

`UpdateBuffInfo` has both sync and async room-finish callers, so a decrementing counter
can be decremented twice. A monotonic `roomCounter` plus `trapRoomKey` makes the edge
idempotent; short expiry is `roomCounter + 5`, zone expiry is a captured phase index,
and run expiry is the `runEnd` seam. That also survives a save/reload without replaying
historical trap items.

### Why one authoritative array and removal by `buffId`

The discovery POC found that the model and run `buffInfo` can be different objects while
their `sanDebuffsRound` is the same array. Pushing to both created two rows, which makes
the game look up a non-existent level 2 and leaves a stale San trigger. The module
mutates only `ModelBreedDungeon.buffInfo.sanDebuffsRound`, assigns that array to the run
copy when the containers differ, and removes by `buffId`. A duplicate effect is rerolled
to a fresh debuff; if every usable effect is already active, the receipt stays queued
instead of merging or being lost.

### Why the JS module has both a C# policy and a local mirror

The pure `ApTrapPolicy` is the tested decision table and is preferred through the
synchronous bridge, but #75 showed the injected `ApJsBridgeResult` can be unreachable in
the game environment. The module therefore keeps the same rules locally and commits the
post-mutation state through a `TrapState` event when `TrapCommit` is unavailable. The
event is drained on the main thread before the UI, and the ledger is saved through the
normal #74 `ManualSave` boundary. F1 `traps=…` reports which path ran.

### In-game pass findings

The owner removed the active-count and severity budget during the pass, and required a
duplicate effect to reroll instead of extending. The 13-usable-effect pool is now the
only natural cap; when all are active, further receipts stay pending and apply later as
traps expire. A 20-receipt test confirmed the queue drains without duplicate model rows.

The pass also found that the game can remove a curse outside our expiry: the zone-clear
and shop `RemoveSanDebuff` devices delete a row from `sanDebuffsRound`. The model is
authoritative, so a missing AP-owned row is now treated as game-removed, cleared from the
ledger, and logged. This explains the earlier “run trap disappeared at the next zone”
observation: the trap had been removed by the game, not by our zone expiry.

Two unrelated regressions were fixed during the pass and are included in this change:
the bootstrap diagnostics could read `DB.Quest.QuestData` while it was transiently null
after a scene transition, and the mind task mirror could leave
`DB.Player.ConsciousTask` without a pool-crystal row, causing
`RedPointData.UpdateConscious` to throw after a run win. The full-run-win validation of
the latter is delegated to #83.

### Status

`dotnet test` **236 passed** (15 new trap cases); Debug/Release 0 warnings / 0 errors;
`node --check js/bbee_traps.js` passes (node:22 Docker). The in-game pass validated lobby
buffering, multiple traps per room, no count/severity cap, duplicate reroll/exhaustion,
short/zone/run durations, run persistence and clear, reconnect restore, and zone-clear /
shop removal reconciliation. F6 `RoomFinishProbe` recovered a room that did not
complete. The full-run-win check is tracked in #83.

## 2026-11-27 — Issues #81/#78: zone checks and the shared zone-access gate

### Why the checks and the gate share one module

Both features need the same phase-transition knowledge and the same run facts
(`actorId`, `dungeonId`, `currentPhase`, `maxPhase`). Splitting them into two JS files would
have meant two wrapper chains on `RequestEnterNextPhase`, with an ordering question nobody
wants to debug in-game. One module installs five wrappers and keeps them separate:
observe-only for the checks, conditional for the gate. C# still owns the ledger, the
family handler, `slot_data` mapping, sending and diagnostics, matching the #76/#77 split.

### Why the transition gate is on `FinishPhase` and `RequestEnterNextPhase`

`FinishPhase` is the earliest point where the phase is finished and the next virtual stage
has not been created; gating there means the locked phase's room-select/theme UI never
appears. `RequestEnterNextPhase` is the actual server transition and also covers a restore
at a phase boundary, where `FinishPhase` is not re-run. Both call sites end in
`Quit(LoseQuit)`, so the run ends through the vanilla loss path (result screen, dead flag)
instead of a custom scene teardown. The final phase is deliberately allowed through: the
dungeon's own `maxPhase` is the clear boundary, which is why a Normal run never needs
Zone 5 Access.

### Why the restore gate is `breedStageInit`

A mid-phase restore goes `RestoreFromHalfWay → RestoreFromStage → EnterPhaseStage`, which
creates the battle before the room starts. The issue names `breedStageInit`; it runs after
the battle exists (so `OnBreedQuitNormal`/the result screen are reliable) and before the
fight matters. Calling `Quit` from `EnterPhaseStage` was rejected because it can run with
no battle yet. The gate keeps the current-zone check (`currentPhase`, not the saved
inventory): the save never grants a zone.

### Why checks are event-driven with a poll fallback

The JS observer is the only place that sees `curPhaseInfo.finished` before the next phase
scrubs the previous object. It pushes a `Zone` event through the runtime outbox; C#
`ApZonesWatcher.HandleEvent` sends the check on the main-thread drain, and the same
`zones.state` snapshot is replayed at 1 Hz if the outbox was stranded. The completion event
is always pushed before the forced-loss event, so the finished zone's check is queued first.
The AP client's checked/pending sets remain the reconnect authority; the watcher only claims
a key once the client answered, so a disconnected check retries.

### Why the forced loss is not a clear, a victory or a DeathLink

The gate never touches `dungeon.finished`; it calls the vanilla `Quit(LoseQuit)`, which is
the same path as a normal death/API-error give-up. The event JSON carries
`outcome:"forced-loss"` and `zones.state().lastForcedSource`, which #85 must consult before
echoing a DeathLink. There is no new `(actor, phase)` emitted from the loss path and no save
write: the ledger remains the only persistent state.

### Why God mode and the repair probe were re-added

The #78 acceptance needs full Normal/Advanced/Extreme runs; the documented God mode was a
removed POC. It is back as a diagnostics-only, default-off probe (F8, `godmode.off`), with
the real `ChangeShieldBy(Fp, out Fp)` signature. The restore acceptance has no normal way to
put a save in a locked zone (the ledger already has the item), so a default-off F7 probe
removes one zone from the live ledger and commits it. Both are explicitly test aids, not
production balance changes.

### Status

`dotnet test` **220 passed** (15 new zone cases); Debug/Release 0 warnings / 0 errors;
`node --check js/bbee_zones.js` and a Node mock harness pass. The in-game pass validated
the locked zone-1 transition (zone-1 check queued, toast, forced loss, no zone-2 room) and
the `Zone 2 Access` entry (fresh save, `zones=[2,5]`, run phase 2, no loss). Zones 3–6 and
the restore probe were deferred by the owner. The two restore tests (R1: #81 adoption on a
restored finished phase; R2: #78 forced loss in a restored locked zone) are tracked in #83.
Two test-environment findings: the
`--disable_save` Docker room loses its item stream on restart, so the #74 applier blocks a
save whose cursor is ahead (a fresh save is required); and the 1 Hz zone poll must use
`BattleBreedRun.SilentInstance`, because `Instance` `console.assert`s and spams the Unity
log with `BattleBreedRun not initialize` outside a run.

## 2026-11-27 — Issue #76: potential lines are an offer-pool allow-list

### Why the pool swap, again

`OrderPotentialRandomGenerator.RandomAllOrderPotential` is the only sampler for the normal
Breed pool, and the UI is a pure renderer of its result. Filtering the returned list would
already have consumed the RNG, the preferred/fallback path and `fillDamagePotential`.
Replacing the array for the duration of the vanilla call keeps the `preLabels` sequence and
the refresh economy untouched; the `finally` restore is mandatory because the same map is
shared by every caller. The generator is only swapped while a `ModelBreedDungeon` method is
on the stack, so Dead Cell, Explore and PvP (which build their own generators) keep the
vanilla pool.

### Why damage and `init` rows were decided differently

Discovery 23 kept the order-99 “Potential Unleashed” row unconditional to avoid an empty
fresh-save pool. Issue #76 explicitly requires the opposite: no unlocked line means no card
and no Skill room, and `fillDamagePotential` must not leak. The deployed predicate therefore
gates order 99 by its own line; because the V1 world has no order-99 items, the filler is
gone in AP runs. The ICEY/Prisoner `init` rows are different: they are the character’s
starting loadout, not an offer, so they stay unconditional rather than patching
`FesActorUtils.Generate` (which is shared by non-Breed modes). Both decisions are recorded
as amendments in discoveries 11 §6.4 and 23 §4.5.

### Why cross-line `preLabels` use a closure

Some rows reference a potential in another line. Unlocking only the row’s own line would
make those rows permanently unreachable unless the player happened to receive the other
line first. Arming a line now transitively adds the lines of its `preLabels` potentials;
the vanilla in-run order still decides when the row appears, so the grant is a safety net,
not a bypass. Non-potential labels (six rows) and cross-actor labels have no in-run source
and are treated as satisfied to avoid a dead predicate.

### Why there is no location sender or history adoption

Potential lines are useful items, not checks; the #74 ledger owns the desired-state set and
a duplicate advances the cursor without changing it. `potentialSelectList` is the game’s
“ever obtained” history, written by `UpdatePotentialRecord` for collection/task side
effects; it is never read as ownership, so an old save cannot re-enable a locked row. No
save write is needed at all: the line set lives in the ledger, and the filter is live in the
server JS environment.

### Status

`dotnet test` **205 passed** (9 catalog/policy/handler cases); Debug/Release 0 warnings / 0 errors;
`node --check js/bbee_potential.js` passes. A Node mock harness validated zero lines (no
room/offer, damage blocked only inside Breed), one line (only that line, no damage leak),
cross-line closure, non-potential `preLabels`, a hypothetical order-99 line, duplicates and
the disarmed vanilla path. The first runtime pass showed that the `BaseActorPotentialConf.Get`
probe logged game errors for the six non-potential `preLabels`; the closure now builds its
lookup from `All`. It also exposed that a resumed run can show an offer saved before the
1 Hz arm, so F1 now reports `calls=breed/generator` and `lastCall/filtered` to tell a saved
offer apart from a missed wrapper. A clean room was generated as
`94346551831541302589` (input 20261128) and the Docker server restarted on it.

The clean room then found the more important bug: with zero unlocked lines the watcher
never armed. `SyncPlan` built the enabled-empty signature as `""`, which equalled the
initial `_lastPlanSignature`, so `potential.arm` was skipped and the module stayed inert
(Jin was offered Universal Enhancements and Touga Hyoujin). The signature now has a
`lines:` prefix (or `disabled`) and lives in the pure `Potential/ApPotentialPolicy.cs`;
two tests cover the zero-line and ordered signatures. The real lesson is that an empty
desired-state set is still a plan and must be pushed once. The first in-game pass on the
clean seed then validated the zero-line case: Jin had no Jin line (the only potential item
was `Λ-No.11- — Legacy Edge`), F1 showed `filtered=33`, `offers=4 empty=4`,
`damageBlocks=2`, `leaked=False`, `calls=breed:8/generator:4`, and the first room did not
propose a potential room. Sending `Jin Kisaragi — Fubuki /Sekkajin` then armed
`raw:2/effective:3` and produced `offer=[5400] orders=[2]`, `filtered=30`,
`damageBlocks=3`, `offers=3 empty=0`, `leaked=False`: one correct Jin line-2 card and no
damage or other-line leak. The single card is the vanilla `preLabels` sequence (the
follow-ups require `5400`). The in-game checklist is in
[`docs/reference/76-potential-gating.md`](docs/reference/76-potential-gating.md).

---

## 2026-11-27 — Issue #80: filler includes AP and Fragmented Mind

### Why the mind currencies belong in the filler pool

The mind system has two separate currencies: **AP** (`Currency_1`) pays for Mind Upgrade
levels, and **Fragmented Mind** (`ConsciousCrystalFrag`) pays for the 2/3-unit crystal
upgrades. Without a filler source they are pure in-game grind, so the filler pool can
carry some of that economy without making either currency a logic item or a crystal
shortcut. They are `filler`, never logic, and remain one-shot receipts.

### Why AP/fragments are not run-scoped like EP/repair

Exchange Points and Repair Kits only make sense during a Breed run, so they wait for a
run boundary. AP and Fragmented Minds are save-level meta currencies; they can be spent
in the lobby and must not wait for a run. They share the same ledger queue and
`index: 0` replay rule, but are consumed at the first safe meta boundary (lobby/login or
run end; mid-run receipts wait for run end or the next room start). A run end never
clears them.

### Target catalog

`bbee_item_filler_ap` (6205003) = `Filler: AP` +100 AP, and
`bbee_item_filler_frag` (6205004) = `Filler: Fragmented Mind` +1. Filler weights are
28/27/14/14; the largest-remainder split fills the real 55-copy budget. The issue body
and the reference/discovery docs were updated; the current `dev` world still ships only
EP/Repair until #80 is implemented.

## 2026-11-27 — Issue #77: the mind cap is ledger state, the save level stays raw

### Why the cap is `min(raw, 5 × copies, 50)` and never a save write

The game’s `ConsciousLevelConf` has 91 rows and the saved `consciousInfo.level` can be
above 50. V1 defines 50 raw-level checks and ten 5-level Progressive Mind Upgrade copies.
Writing the raw level down would change the game’s progression and the tutorial/record
interactions; the effective-cap gate leaves the save untouched and only clamps what the
run attrs, slots and effects see. The checks follow the raw level (capped at 50); copies
change what the game applies, not whether a raw-level location fires. The cap count is the
#74 ledger counter, so a replay, a reconnect or a dead handler cannot change it twice.

### Why the game mutation is JS and the sending is C#

`ModelPlayer.GetConsciousLevelAttr`, `ModifyCrystalSlot`,
`GetConsciousCrystalEffects` and `GetConsciousCrystalScore` are game methods, so the
effective cap and the usability gate must be JS. The item handler cannot know the live
`ConsciousCrystalConf`/slot tables but can validate the frozen id set; it returns
`Ok(refresh:true)` and lets #74 advance the ledger. C# owns the 1 Hz scheduler because it
must send numeric location ids through `ApClient`, which is the only transport facade.
This split also keeps the 50/42 location keys in `ApMindCatalog` for #73’s drift report.

### Why crystal unlock and usability are separate

The game may grant/purchase a crystal through fragments, a crystal task or the quest reward
path before the AP item exists. The location is the **first acquisition** edge, so it must
fire even while the AP item is missing. The purchase stays visibly unlocked; equipping is
the separate item gate: `ModifyCrystalSlot` rejects the missing-item id, the detail text says
`AP item required to equip`, effects/score skip it, and slots that become unusable are
cleared at login/apply. This is why a game-owned crystal is visible but inert, and why the
AP item alone does not fabricate a game unlock.

### Why story crystal tasks are precompleted

The crystal unlock gate has two parts: the game task and the currency. The user accepted
the action+currency model, but story/narrative tasks (for example `GetFromNpc`, the
“Night and Dawn” quest family, plot/ending collection and mode unlocks) are not content
the player should have to replay in an AP run. Those task rows are set to `Finished` in
`consciousInfo.crystalTask` and mirrored into `DB.Player.ConsciousTask` (the crystal screen
reads the DB). Combat/economy tasks (`KillP0ModeP1Boss`, `MaxCombo`, shop/flask tasks,
etc.) are deliberately left alone, so the player still has to earn those crystals.

### Debug currency

Testing the crystal gate needs the in-game unlock. The existing probe pattern was reused:
`Diagnostics/MindCurrencyProbe` (default off) on F2 grants
`Diagnostics/MindCurrencyAmount` of the live mind-level cost, every pool crystal's unlock
cost, and every owned crystal's next upgrade cost through the vanilla `AddResource(Gm, …)`
path. `ConsciousCrystalFrag` is a possible crystal **upgrade** cost, not a universal
unlock or level currency. The probe is diagnostics-only and never enabled in normal play.

### Runtime follow-up (2026-11-27)

Three observations from the first in-game pass were not policy changes but integration
details:

* `Gen/Xlsx` exports the table namespace as a named `Xlsx` export. Reading the module
  root made every conscious table `undefined` (`conf:0/pool:0/level:0`) even with the UI
  open; resolving `Xlsx`/`default.Xlsx` restores the pool, costs, story prefill and the
  currency probe.
* With **0** Progressive Mind Upgrade copies the effective level is deliberately 0 for
  game effects, but raw level-ups still fire the level checks. The watcher logs raw and
  effective together; this is the intended split, not a missed location sender.
* The crystal list and the slot map keep separate equipped state. Clearing only
  `slotCrystalMap` left stale `DB.ConsciousCrystal.equiped` flags, so a missing-item
  crystal could still look equipped. `sanitizeSlots` clears both. A purchased crystal stays
  visibly unlocked; the AP item only gates equipping. `GetDesc`/`GetDescWithNextLevel`
  show `AP item required to equip`, the equip click is refused client-side, and the
  authoritative `ModifyCrystalSlot` returns the same message. The slot list is also
  re-locked from the effective cap (including the `ConsciousSlot` overview and
  `ConsciousLevelUp` strip); a raw-unlocked but cap-locked slot is refused before the
  original `OnEquipClick` mutates the local map, removing the HTTP error noise from a
  0-copy/high-raw save.
* The AP-side crystal names use the game's `ConsciousCrystal_<id>` localization. The
  table is hash-keyed and the hash is native, so the 42 names were captured with a runtime
  dump and committed to the CSV catalogs (`Bloodthirst`, `Violent Impact`, … `Flow State`).
  The item display name is the real name; locations use `Mind Crystal — <name>`. Stable
  AP keys/ids do not change. A clean test room was generated afterwards with room seed
  `47824030515460159428`; its spoiler lists the real names and the server resolves
  `/send … "Bloodthirst"`.

### Status

`dotnet test` **196 passed** (9 mind policy/catalog cases); world tests **148 passed**; a
Node mock harness validates the 3/5/10 effective levels and raw milestones, AP-locked/slot-above-cap
rejections, effects/score skipping, story task precompletion (model + DB mirror), the F2
live-cost grant and the vanilla inert path. Debug/Release are 0 warnings / 0 errors and
`node --check js/bbee_mind.js` passes. The in-game checklist is in
[`docs/reference/77-mind.md`](docs/reference/77-mind.md).

---

## 2026-11-27 — Issue #87: V1 unlocks modes; heat locking moved to V1.1

### Why the scope was reduced after the first implementation

V1 only needs Normal, Advanced (internal `Master`) and Extreme (internal `Expert`)
available from the start. The first #87 implementation also forced the heat training
level and both heat presets, defaulted the mode to Extreme and replaced the pedestal with
a read-only menu. On the real terminal that reproduced the discovery-phase
**preset-stuck** defect, so the heat/menu work is not V1. It was split into
[#108](https://github.com/Magelon-png/BBEeArchipelagoMod/issues/108), which owns the
Advanced 50 budget, the Extreme full live preset (97 in the current build while the cap is
100), the Extreme default, the read-only menu and the save guards. Keeping those two
concerns apart also keeps #87 testable: it only has to prove that three mode ids are
present.

### Why both the model and the DB are updated

`ModelPlayer.InitDungeonMode` adds the modes to `baseInfo.availableMode`, but the lobby
pedestal and `HeatChooseDifficulty` read `DB.Heat.AvailableMode`, which is populated from
the server's `GetBattleModeStatus` response. Updating only the model leaves the chooser
locked, which is exactly the seam #86 exposed. The module post-fixes
`GuideManager.GetStatusFromServer` after the bootstrap wrapper, adds the missing model
modes with `AddDungeonAvailableMode` and writes the union into the DB list. It never
touches `heatRecord`, `CurBattleMode`, `HeatMenu` or the heat save methods, so a saved heat
selection (including one persisted by the earlier test build) is left to the player and
the vanilla menu.

### Why `normal` is the only V1 world model

The V1 world should describe the game the mod actually produces: all three modes are
available, so zones 5/6 only need their Zone Access items. The option value is `normal`;
`forced_max` is reserved for the V1.1 heat lock (#108) and is rejected by the V1
validator. Removing `native_heat` (rather than only changing its default) also removes
the milestone rules and lets `slot_data` reject a retired model instead of silently
accepting a seed that cannot match the client. `world_version` moves to `1.1.0`: same
major, so an older minor seed loads with a warning, and the new validator rejects
`native_heat` and `forced_max` outright. The historical #44 seed-simulation world and the
discovery documents keep their original matrix; they are intentionally not rewritten.

### Status

`dotnet test` **187 passed** (the retired `native_heat` rejection remains covered);
world tests **148 passed** on the available AP 0.6.7-78 checkout (0.6.8 remains the
pinned target); the 6-config generation matrix with 3 seeds per config is 18/18 with zero
unreachable locations. Debug/Release are 0 warnings / 0 errors and
`node --check js/bbee_difficulty.js` passes. A Node mock harness confirmed login adds
`[1,2,4]` to both lists and leaves the heat level, mode and heat model untouched. The
local room was regenerated as `build/test-world-87/multidata.archipelago` with the same
seed `77736814537648744499` and `difficulty_model: normal`; the old `test-world-86`
multidata still says `forced_max` and is rejected by V1, so the Docker room must be
restarted with the new file. The in-game checklist is in
[`docs/reference/87-difficulty-lock.md`](docs/reference/87-difficulty-lock.md).

## 2026-11-27 — Issue #86: the tutorial is a login concern, the lobby is a data concern

### Why the seam is `GetStatusFromServer`, not a C# save rewrite

`Login.OnLoginSuccess` loads the save, fetches quests, then awaits
`GuideManager.GetStatusFromServer()` (the guide map), then `enterLobbyAct91Plot` decides
whether to create the tutorial battle. That is the only window that is both late enough to
have `CurProgs` and early enough to prevent the battle. The save models and the gate are
JS, so a C# protobuf write would create a file the game did not produce. The postfix is the
same architecture discovery 04 validated; #86 adds the lobby write to the same seam.

The wrapper never changes the original result and never swallows a rejection: the login
gate reads the resolved value and the game handles an error.

### Why the lobby write is direct `Reward`, in order

`HandIn` grants the quest reward list, which contains ten `Item 4001` (the character
unlock currency). `Finished` is re-validated by `copyCorrectQuest` on the next login and
can be demoted, while `Reward` is terminal. Writing a late main quest in isolation makes
`CheckQuestStatus` force-finish and hand in every earlier main quest, so the chain must be
written in order: every preceding entry is already `Reward` before the next one changes.
This is the only way to open the station without leaking characters or causing an
auto-hand-in cascade.

`GetStatusFromServer` runs after the client fetched quests, so the lobby locks would still
read the old states without `QuestNetWorkHandler.GetQuests()`; the refresh is part of the
batch, not an optional polish.

### Why the pedestal is patched, not persisted

`GuideUtils.GetTotalBreedTimes()` is the UI-only run-count gate for `IModeSelect`, and
`BattleLobbyLockSwitch.RefreshStage` also checks `HeatUtil.ModeOpen(Normal)`. Writing
`tryTimes`/`stdTryTimes` would change the run itself (and the tutorial gate), so the client
wrapper returns `max(1, value)` and the refresh postfix force-enables the interactable and
`DecorationFloorPlat`. The save record is untouched; diagnostics still report the real run
count.

Normal/Master/Expert are added to `availableMode`; #86 only makes them available in the
model. #87 mirrors the complete list into `DB.Heat.AvailableMode` (the pedestal reads the
DB); heat-based locking moved to V1.1 (#108). Keeping that split avoids two modules
fighting over `currentMode`/heat.

### Why the prep-room guard exists and why it never grants

#75 grants the starting character at `ModelPlayer.Login`; #86 must not duplicate it. The
prep-room transition (`ModuleEnterPrepare.BreedPrepareEndRun`/`BreedPrepareStartRun`) is
wrapped to refuse while no base actor is owned, and the C# pump toasts the existing
“waiting for Archipelago” character message. The guard is independent from the tutorial
and lobby actions, so a fresh save can be opened while #75 is still waiting, but the player
cannot enter the prep room with an empty roster. A late install during the tutorial battle
uses the supported `BattleTutorial.SkipTutorial()`; the lobby write then waits for the next
login, which is why one restart is documented.

### Status

Debug/Release 0 warnings / 0 errors; `dotnet test` **185 passed**; `node --check
js/bbee_bootstrap.js` passes (node:22 Docker).

First in-game pass on the existing room's fresh slot 7 (`isNew=True`): `login=True
tutorial=done lobby=open guide=1 newbie=True owned=1 modes=[Normal,Master,Expert]
lock=[] quest8=Reward totalRuns=0 item4001=0 saves=1`, with `lastAction=tutorial+lobby
skipped lobby modes saved`. The C# `BootstrapPolicy` bridge was not reachable
(`policyFallback=True`), so the local mirror ran, matching #75's environment. A
pre-login `GuideUtils.GetGuideLockStatus()` false diagnostic (`FinishedList` before the
quest model existed) was fixed afterwards by returning neutral defaults until
`loginSeen && saveLoaded`.

For the clean new-seed pass, the room was regenerated as seed
`77736814537648744499` (input `8675309`, Starting Character Kokonoe, 3 DLC packs) on
`ws://127.0.0.1:38281`. The fresh-save pass logged `connected … checked=0 missing=345`,
`save loaded isNew=True slot=1`, ledger identity `starting=102501`, and `bootstrap
state … login=True tutorial=done lobby=open guide=1 newbie=True owned=1
modes=[Normal,Master,Expert] lock=[] quest8=Reward totalRuns=0 item4001=0 saves=1
policyFallback=True errors=0 lastAction=tutorial+lobby skipped lobby modes saved
lastError=none`. No tutorial battle appeared and the diagnostic fix is confirmed
(`errors=0`). The restart duplicate check remains the last in-game step.

### Correction: Extreme unlocks at 50 heat, not 30

The previous lexicon and world documentation said Extreme unlocks after an Advanced
clear with **30** heat. The real `heatMisc.expertUnlockHeat` and the game rule use
**50**. The lexicon, `AGENTS.md`, the player template/option docstring, the option test,
the reference docs and the historical session notes were corrected to 50; remote PR #96
was updated too. The `native_heat` approximation is unchanged: the generator cannot read
the heat value, so it still uses the first-run/clear milestones.

---

## 2026-11-27 — Issue #75: characters are AP items, not vanilla unlocks

### Why the decision lives in C# but the mutation lives in JS

The grant must happen inside `ModelPlayer.Login` (the response is built after it) and the
firewall must wrap game prototypes, so the *mutation* can only be JavaScript. The rule,
however, is identity/ledger/entitlement logic the repo already tests in C#. Duplicating it
in JS would make the one-grant-per-save contract untestable. `bbee_characters.js` therefore
collects the facts (plan, save ledger, owned actor ids) and calls
`ApJsBridgeResult.CharacterPolicy`, which runs the pure `ApCharacterStartPolicy` plus the
authoritative `ApDlcEntitlement.IsActorEntitled`. A missing bridge is not a fallback grant:
the login fails closed and the post-login ensure retries.

### Why the firewall is gated by an armed flag, not by the save namespace

The JS environment is shared by vanilla and AP saves, and the wrapper is installed before
the first login. Patching `AddResource` unconditionally would mutate a vanilla save when AP
is disabled. The C# service pushes the plan (`characters.arm`) and the wrapper reads the
live `armed` flag, so a vanilla launch and `CheckActor`'s revoke branch stay untouched.

`ensureStarting` is a second seam, not a duplicate: a session can connect *after* the save
was loaded (login screen/reconnect) and a restored save can lose the actor after the ledger
committed it. The login seam drains the change pack (the login response carries the pack);
the post-login path applies `GetChangePack()` with `RC.UpdateChanges` so `DB.BaseActor`
sees the grant immediately. `loginSeen` is scoped to the runtime's `LoadData` counter so a
new save cannot inherit the previous save's login state.

### Deliberate limits

The item handler re-checks DLC and treats a missing pack as a deterministic rejection;
#73 already blocks such a seed at connect, so the handler is defence in depth. Adoption of
a save without a ledger remains #90's contract: #75 never recreates it and never revokes an
owned actor. Names are not mapped to actor ids in the mod (there is no actor-name table),
so refusals log ids and rely on the existing generic error dialog.

### Runtime pass

A fresh 3-DLC slot (`18976423399140763701`) granted only `102901` at login, dropped the
three installed-DLC auto-grants and the two `4001` grants, and then accepted six live
character items from the server console (Jin, Ragna, Noel, Taokaka, Hakumen, Platinum)
with a toast and an immediately selectable actor. A duplicate Taokaka advanced the cursor
but not the ledger set. A relaunch replayed nothing (`replay skipped 6/6`, later `7/7`).

Two defects only the runtime could expose were fixed:

1. **Replay gate vs. first live item.** `ApItemApplier` used `cursor == 0` to suppress the
   login replay's toasts, but a live item in a room that started empty is also index 0.
   The applier gate was removed. The client's `_streamReplayOpen` flag also stayed true
   because AP sends no `ReceivedItems` packet for an empty stream, so the later live item
   was still marked replay; the client now bounds the replay phase with a 3 s window from
   `Connected`/`Sync`. Fresh slot 5 then toasted and granted Jin at index 0
   (`item grant actor=100201`, cursor 1).
2. **Grant vs. owned.** `grantItem` checked `outcome.owned` before `outcome.granted`;
   `writeGrant` returns both true on success, so every real grant was logged as "already
   owned" and the `grants` counter stayed 0. The actor pack and ledger were always
   correct. The order is now `granted` first; the item log also carries a
   `probe[count,in,own,keys]` snapshot.

The injected `ApJsBridgeResult.Log`/`CharacterPolicy` path is not reachable from
`bbee_characters.js` in this environment, so the module's local decision mirror ran and
the C# log bridge lines are absent. The service still reads the module state through
`module.invoke`, so functionality is unaffected; the JS diagnostics were moved into the
item response (`probe[…]`) rather than relying on the direct static call.

### Blocked reconnect on the title

After the server room was reset, the client reconnected while the game still had a save
loaded and went `Blocked` (`A save is already loaded. The server seed can only be applied
before play; restart the game to log in.`). The player returned to the title, but F9 was
refused because the login gate required `!GameGate.IsSaveLoaded`; the title had been
reached without `UnloadData`.

Two fixes:

* `ApSaveIsolation.TryApplyConnectedSeed` now accepts a reconnect to the **same**
  seed/Ready (or Foreign) namespace even with a loaded save. Only an actual
  seed/namespace change still requires the save to be unloaded, because attaching to the
  namespace the save already belongs to cannot corrupt it.
* `ApSettingsScreen.CanOpen()` no longer rejects a loaded save; the existing
  `SceneLogin` + native `Login` window + no-Lobby/dialog checks already keep the screen
  title-only. Auto-open still requires an unloaded save.

The ledger's `BLOCK_AHEAD` on a room reset is separate and intentional: the save is ahead
of a room that lost its item stream, so a fresh save (or a restored room) is required.

### Offline ledger

With the server stopped, slot 5 loaded into `client=state=Backoff`, `stream=0`,
`ledger=state=WaitingForClient cursor=1/0 sets=c1`, and F1
`characters=… owned=2[100201,102901] decision=already-owned grants=0 droppedActor=3`.
The login seam read the save ledger, granted nothing (both actors were already owned),
fabricated nothing and still dropped the installed-DLC auto-grants. The intact-save
offline path is therefore a no-op rather than a re-grant, as intended; the repair case
(ledger committed, actor lost) remains covered by the pure policy tests.

### Repair and different-actor refusal

The remaining two rules were exercised with controlled inputs. Editing the room's
multidata to change `slot_data.starting_character` (same seed, actor pool swapped so the
contract stays valid) made the save ledger block with "created for starting character
102901, but this seed uses 100201"; the service logged `refuse-different-character` and
showed the fatal dialog, with no grant. The original multidata was restored.

For repair, a gated diagnostics probe (`Diagnostics/CharacterRepairProbe`, F6, default
off) removes the ledger's starting actor through the vanilla `CostResource` path. The
ensure pass then re-granted it: `repair probe removed actor=102901 (before=True
after=False)`, `post-login grant actor=102901 repaired=True decision=repair`, F1
`owned=2[100201,102901] grants=1 repairs=1`. The probe exists because a save cannot
normally lose its starting actor; it is disabled by default and was turned off locally
after the test.

### Conversion click, ledger-less offline and vanilla

The conversion click exposed two game-side failure modes. An error response leaves the
hero-select coroutine reading `t.res.resChange` on `null`; an empty success makes it start
the unlock animation for an actor the save does not own (`data.fake`). The final block
returns an empty success, sets a short suppression window and wraps
`SceneUIHeroSelect.playUnlockAnimation` to release the UI action lock and skip the
animation; a second wrapper catches any unlock-click rejection. With the token probe
(`Diagnostics/CharacterTokenProbe`, F5, default off) granting one `Item 4001`, three
clicks were blocked with no cost, no grant, no exception and no softlock. An AP toast
explains the item control.

A ledger-less offline save (slot 6, server stopped) showed `owned=0[]`,
`decision=wait-for-archipelago`, `droppedToken=2` and the “Waiting for Archipelago” toast;
the toast is now forced so disconnect spam cannot hide it. Starting the room made the
client reconnect and grant the starting actor post-login, creating the ledger at cursor 0.

Disabling the slot on the title switched the paths back to vanilla
(`mode=enabled:False armed:False save=Disabled`, `client=state=Disabled`); the JS patches
stayed installed but inert and vanilla DLC/unlock behaviour worked. F1 now also polls the
JS snapshot while disabled to show `armed=False`. The blocked-seed message is now two
lines and tells the player to restart:

```
A save is already loaded.
The server seed can only be applied before play; restart the game to log in.
```

The login screen originally flattened the newline and its error label was one line high,
cutting the text at “game”. `ApUiTheme.EscapeMultiline` now preserves the break for that
label and the label is two lines tall; the native dialog already rendered both lines.

### Status

Debug/Release 0 warnings / 0 errors; `dotnet test` **171 passed**; both JS files pass
`node --check`. The in-game checklist is in[`docs/reference/75-character-firewall.md`](docs/reference/75-character-firewall.md).

### Local server image is self-contained

The #75 runtime pass needed a persistent room, and the old compose file required a host
Archipelago checkout, which had been deleted. The Dockerfile now clones the pinned 0.6.8
tag at build time (`AP_VERSION`) and the compose file only mounts the `.apworld` and the
multidata. This removes a machine-specific prerequisite from the server and lets the room
be recreated from the repo alone; generation still needs a host AP checkout. The running
room for this pass is the 3-DLC seed `18976423399140763701` (slot `BBEETest`).

---

## 2026-11-26 — Issue #103: `/` is local, `!` is the server

### Why a parser instead of forwarding the line

AP 0.6.8 splits the two prefixes: `MultiServer.ClientMessageProcessor` uses `marker = "!"`
for server commands, while the desktop client's `CommonClient.ClientCommandProcessor` uses
`marker = "/"` for local commands. Sending `/help` to the server is therefore just chat
with no answer. The requested `/help`, `/release` UX needs a local layer that maps
`/cmd` to `!cmd` and renders the `CommandResult`; forwarding `/` verbatim would look like
a broken client.

The parser is pure (`UI/ApChatCommands`) and returns a discriminated action, so the panel
never inspects strings. `/admin` and `!admin` are refused locally and never forwarded,
echoed or written to the log — the admin password must not leak through the room or the
diagnostic surfaces even by accident.

### Echo dedupe is a state problem, not a text problem

The server echoes every `Say` as a `Chat` packet. The local line is rendered immediately,
so a naive transcript would duplicate it. `ApChatLog` records the *sent* line (for `/help`
that is `!help`, not the typed `/help`) with a monotonic timestamp and consumes a matching
own-slot chat within 5 s. Putting this in the pure log keeps the behaviour testable and
keeps the panel free of timing heuristics.

### Deliberate V1 limits

The transcript is not persisted, there is no unread badge, no gamepad/IME text entry and
no clipboard paste. A `CommandResult` for a command sent in the last 30 s toasts while the
chat is closed so a reply is not missed; ordinary chat never toasts. `UI/ApUiTextInput`
was extracted from the validated #89 recipe so #102 and #103 share one editing
implementation.

### Status

Debug/Release 0 warnings / 0 errors; `dotnet test` **155 passed**. The in-game pass (two
slots, `/help`, `/release`, chat, echo, modal/blocking) is pending and listed in
[`docs/reference/103-chat-and-commands.md`](docs/reference/103-chat-and-commands.md).

---

## 2026-11-26 — Issue #102: hints are resolved by the server, so the mod only asks

### Why there is no client-side hint lookup

AP 0.6.8 `_cmd_hint` looks the item name up in the game datapackage, applies the hint cost
and broadcasts the `Hint` packets. The mod therefore does not scout, does not build a
location map and does not implement `CreateHints` for this feature: `RequestHint` sends
`!hint <name>` through the existing bounded sender and the server owns the rest. The
autocompletion source is `slot_data.item_keys` (the 241 AP item names, key = name), so no
new data source or duplicated name list is needed. A room without `slot_data` disables the
search instead of guessing names.

### Threading and cross-game names

`TrackHints` calls back from the socket thread and from the initial retrieval task. The
callback copies only ids/flags/status into `ApHintData`; the main pump resolves names and
replaces the snapshot in one assignment, then publishes `HintsChanged`. The item is
resolved in the **receiving** player's game and the location in the **finding** player's
game (`PlayerInfo.Game`) — a hint can point at another game's location, so resolving both
with our own game would produce wrong or missing names.

The hint DTO stays library-free (`ApHint`/`ApHintStatus`), and `ApMessageColor` was moved
to its own library-free file so the pure UI/test code never drags in the AP client assembly.

### Status

The tab, search model, status labels/colours and connection/disconnect handling are
implemented; Debug/Release 0 warnings / 0 errors; `dotnet test` **155 passed**. A found and
a not-found hint must still be observed in a real room; the checklist is in
[`docs/reference/102-hints-tab.md`](docs/reference/102-hints-tab.md).

---

## 2026-11-26 — Issue #101: the typed message log replaces the one-line `PrintJson`

### Why the library message log, not hand-parsing

The POC's log surface never shipped: #88 kept eight items/checks and rendered two, and
`PrintJson` was reduced to a concatenated text line the UI dropped. AP 0.6.8 already parses
the packet into typed `LogMessage` subclasses with resolved item/location/player parts;
using `session.MessageLog.OnMessageReceived` avoids a second parser and gives the chat panel
(#103) and the Hints tab (#102) a structured surface. The raw `PrintJsonPacket` capture is
kept only as a fallback while the typed subscription is absent (packets buffered during
`Connecting`), and it is suppressed on the socket thread once the subscription is active so
no packet is published twice.

The DTO (`ApServerMessage`) is serialized into the existing `ApEvent.Json` payload so the
#70 bus contract stays a string and `IApClient` never exposes the library session.

### Why the dedupe keys are the item index and the location id

`Received` is keyed by the item-stream index and `Sent` by the numeric location id, because
those are the identities the server itself guarantees. A full `index: 0` replay, a re-sent
pending check and a reconnect re-subscribe therefore cannot duplicate a row; replay-only
rows are marked. Hints are a replaced snapshot for the same reason. The buffers are
process-lifetime only and capped (`UI/LogMaxEntries`, 20–500) because the POC did not
persist its log either.

### Modal shell reuse

The panel reuses the #88 theme/canvas and the #89 input-isolation recipe, but keeps its own
canvas and raycaster while open. It closes (and releases input) on a native
`DialogBox`/loading/movie, on `PreSceneUnload`, on UI disable and on plugin unload; the game
keeps running behind it, as the POC requires. Hotkey conflicts (F1/F7/F8/F9/F10/F11/F12 and
the new keys) are repaired with a logged warning and a saved config.

### Status

Debug/Release 0 warnings / 0 errors; `dotnet test` **155 passed**. The in-game pass (F3 on
title/lobby/menus, live/replay items, a re-sent check, server messages, a dialog over the
panel, a scene change and a resolution change) is pending; the checklist and the evidence
to record are in [`docs/reference/101-ap-log-panel.md`](docs/reference/101-ap-log-panel.md).

### Follow-up from the first in-game pass

Two discoverability defects surfaced. The status chip had no shortcut hints, so the log and
chat panels were only findable from the config file; it now renders a dedicated bottom
label with the active details/log/chat/login keys (a fourth line of the clipped status text
was not reliable, so the bar is its own TMP label; F1 repeats it). The Hints search field and proposal rows were
created hidden and the per-tab visibility was only applied during `Build()`, so switching
to Hints with F11/mouse left them hidden until the panel was closed and reopened with
Hints as the remembered tab. The fix routes every tab change through `SetTab`, which
re-applies the visibility (and focus) immediately. Both are documented as current
behaviour in [101](docs/reference/101-ap-log-panel.md) and
[102](docs/reference/102-hints-tab.md); the Release build was refreshed in the plugin
folder.

The owner then confirmed the fixes. The log shows `log panel built/open`, all four tabs,
`settings input isolation on/off`, the chat panel open/close, and
`chip shortcuts 'F1: details | F3: log | F4: chat | F9: login'`. The test room had no
hints (`hints updated count=0`), so the hint data and command round trips remain for a later
pass.

---

## 2026-11-26 — Issue #74 runtime validation: the ledger survives the real save path

### Result

A fresh 3-pack room (`98140285677669190941`) was seeded with three items **before** a
new save. The new save applied items 0–2 (`Filler: Exchange Points`, `Filler: Repair
Kit`, `Progressive Mind Upgrade`) and saved `cursor=3 mirror=ok`; relaunches at cursor
3 and 5 applied zero (`replay skipped 3/3`, `5/5`). A queued replay continuation
(index 3) and live continuations (indices 4 and 5) each applied exactly one item and
performed one `ledger saved`. The live item produced the native toast
`Item: Filler: Exchange Points from Server`, confirmed visible.

The clobber check could not use the natural plot-drop setting: the game only shows
`Settings_PlotDrop` after `finalBossPass`. Instead, a diagnostics-only F7 probe
(`Items/ApClobberProbe.cs`) calls the real `U.SetClientData` path with
`isPlotDropAfterFinal` and `ManualSave`. After F7 and a relaunch the ledger still read
cursor 5 with `mirror=ok`, no adoption. This is the POC A `CLOBBER_OK` evidence.

### UI findings from the same pass

- **Blocking false positive:** the lobby logged `blocking=True transitioning=False
  top=Lobby`, hiding the chip and refusing F1. `FindWindow("DialogBox")` was returning
  a stale/hidden window acquired during the story/lobby flow, and a bare
  `LockFlag.Dialog` was also treated as blocking. The probe now requires a visible
  window (`activeInHierarchy`, `Inited`, not `Recycling`, not faded), ignores
  `MessageTipWithAudio` and the bare Dialog lock, and logs `reason=`. The lobby now
  reports `reason=none`; chip and F1 work.
- **Missing live toast:** an applied live item produced no toast. `ApUiBridge`
  treated the request envelope as success without inspecting the inner `ui.toast`
  result, so a failed `WindowUtil.QueueMessages` suppressed the overlay fallback. It
  now parses the inner `{ok:...}`, logs native/fallback, and was confirmed with a live
  item.

### Remaining

Gap/duplicate, shorter stream, changed hash, corrupt ledger and unknown item remain
pure-test-only; a real room cannot produce them without a diagnostics stream injector.
Crash before/after save was not reproduced (the commit window is very short). The
pure suite is **112 passed**; Debug/Release are 0 warnings / 0 errors.

---

## 2026-11-26 — Issue #74 POC A alignment: the DB mirror is part of the contract

### Discovery: the DB mirror refresh was a silent no-op

The production JS resolved `DataBinding` with `unwrapDefault(tryRequire(...))` and then read
`DB.ClientCustomData`. `DataBinding.js` exports `DB` as a named export
(`exports.DB = DB`), so `DB` was the module object and `DB.ClientCustomData` was
`undefined`; the refresh was skipped without an error. The POC A `U.SetClientData` check
would then post the stale mirror and drop `bbee_ap`. The fix resolves
`require("DataBinding").DB`, reports `mirror:"missing"` from both read and commit, and
hard-fails the commit before `SaveCustomData`. The applier also refuses to apply items
while the mirror is missing; saving a ledger that can be clobbered is worse than showing
a blocking error.

### Decision: the commit must run in the game environment

The ledger read already used `RequestAll`, but the commit used `TryRequest`, which stops
at the first envelope-ok environment even when its inner payload is `ok:false`. A
non-game environment could therefore make every commit fail. `ApJsBridge.TryRequestAny`
now accepts the first **inner** success; the successful commit logs its `env=`.

### Decision: keep the POC A decisions pure and testable

`ApItemApplyEngine`, `ApLedgerStartPolicy` and `ApLedgerReadResult` are pure. The engine
owns the cursor/hash gate, the tail walk and the stop rules; the applier only schedules
reads, commits and UI. This lets the exact POC A phase 1/2 sequence run in MSTest
(full replay 4, continuation 1, relaunch replay 0, continuation 1, gap/duplicate 0,
short stream/hash block) instead of relying on a throwaway in-game injector. The
save/JS round-trip remains a manual checklist because only the game can prove it.

### Decision: corruption blocks, a slow replay waits

A present-but-unreadable ledger is a hard error, not adoption and not an infinite read
retry: the applier blocks after a bounded read window. A missing replay after a
reconnect is a warning + `WaitingForStream`, because a slow replay must not permanently
block a valid save; only a **ready** shorter stream or a changed prefix may block.
The forced `Sync` is flagged before sending so the server's `index:0` answer is treated
as a replay by the UI as well as by the ledger.

### Verification and limits

`dotnet build` Debug/Release = 0 warnings / 0 errors; the pure MSTest suite = **112
passed, 0 failed**, including the POC A simulation. `js/bbee_runtime.js` passes
`node --check` through the existing `node:22` Docker image. Runtime evidence for the
save round-trip, `U.SetClientData` clobber check, live replay/continuation, crash
windows and a corrupt ledger is still pending; the checklist is in
[`docs/reference/74-item-ledger.md`](docs/reference/74-item-ledger.md).

---

## 2026-11-26 — Issue #74: the item stream is server truth, the save ledger is the only authority

### Decision: keep the packet-level stream in C# and the save plumbing in JS

The client already subscribes to `Socket.PacketReceived` before login, so #74 extends
that feed with `ApItemStream` instead of adding a second subscription or persisting the
item list. C# owns the index rules, cursor, prefix hash and identity validation because
they are pure, testable and must never run on the socket thread. The only code that
must be JS is the save write (`ServerModel.SaveCustomData`, the `DB.ClientCustomData`
mirror refresh, `ManualSave`), so it lives behind two `bbee_runtime.js` methods. This
also keeps the project rule "no game-override JavaScript in C#" intact.

### Decision: cursor + prefix hash, never a persisted item list

The server replays from index 0 on every connection and has no acknowledgement. A
persisted list would be a second, staler authority. The ledger therefore stores only
`lastAppliedIndex` and a FNV-1a 64 hash of the canonical item prefix. On every connect
the stream is rebuilt; the cursor skips applied positions. A shorter stream
(`cursor > count`) or a changed hash blocks before any item is touched. The hash is the
extra guard the cursor length cannot provide: a server rollback, a regenerated world or
a different server with the same length would otherwise look valid.

### Decision: unknown items stop the cursor (issue #74 acceptance), and the ledger is the repair queue

Discovery 37 recommended recording an unknown id and advancing so the rest of the
stream is not wedged. The issue's acceptance says the opposite: stop exactly before
the item and record it once. The implementation follows the issue because an unknown
id is also a signal that the mod/world versions do not match; applying later items
would leave a half-applied save behind an id the player may never recover. The entry
is deduplicated by stream position, so retries every tick do not grow it, and a later
mod version that learns the id can resume from that exact position. A future decision
to skip-and-record can be made in one place without changing the stream.

### Decision: adoption is a hand-off, not a replay

A new save (`isNew == true`, observed by the lifecycle wrapper) applies the full
stream. An existing save with no ledger, a late JS install, or a foreign namespace
never gets the historical stream replayed: the applier enters `AdoptionRequired` and
publishes the #88 adoption notice. #90 owns the family readers and the consent flow.
This protects the one-shot trap/filler effects and avoids converting save progression
into items.

### Decision: one commit and one ManualSave per batch

Handlers mutate game state on the main thread; the ledger is advanced in the same
frame and committed once at the end of the batch. `items.commit` writes the serialized
model, refreshes the DB mirror, runs the optional refresh hooks, then calls
`ManualSave()` synchronously. If `_isSaving` is true the commit is refused and C#
retries on a later tick; no save is ever attempted from a socket callback. A crash
before the save leaves the older cursor and replays the batch, which is correct for
desired-state items; one-shot items are only queued in the ledger, so a lost save does
not duplicate their effects.

### Discovery: the empty pre-replay stream is not a shorter server stream

`ApClient` resets the stream when a connection starts. Without a readiness flag the
applier could see `cursor > 0` and `stream.Count == 0` in the gap between `Connected`
and the `index: 0` replay, and block a valid save. `ItemStreamReady` is set only after
a valid `ReceivedItems` packet; the applier waits up to 10 s for the replay and only
then treats the empty stream as a real mismatch.

### Discovery: `SaveCustomData` does not refresh the DB mirror

The game has two copies of the custom data: `ModelClientCustomData.Instance` (the
save model) and `DB.ClientCustomData.Value` (the login-loaded mirror). A later
`U.SetClientData(whole object)` can post the stale mirror and drop `bbee_ap`. The JS
commit writes through `SaveCustomData` and then refreshes the DB mirror from
`ModelClientCustomData.Instance.Copy()` before saving. This is the #17 POC recipe
promoted into the production path.

### Verification and limits

`dotnet build` Debug/Release = 0 warnings / 0 errors; the pure MSTest suite = **86
passed, 0 failed**. The suite covers stream replace/append/gap/overlap, hash stability,
key parsing, ledger schema/identity, desired-state idempotence and queue keying. The
real save round-trip and the runtime acceptance list in
[`docs/reference/74-item-ledger.md`](docs/reference/74-item-ledger.md) were not
exercised in this pass. `js/bbee_runtime.js` passes `node --check` through the
existing `node:22` Docker image (no host Node install); `ui_strings.json` parses.

---

## 2026-11-26 — Issue #73: slot_data is a strict versioned contract, DLC is an authoritative check

### Decision: hard family counts are gated by `catalog_version`, not by the mod's best effort

The world publishes complete, reversible id maps. The mod could accept any map shape,
but then a renamed key or an id in the wrong family would only fail much later, in an
item or location watcher, after the save has changed. `ApSlotData` therefore validates
the full catalog shape for catalog version `1`: 241 items / 360 locations, per-family
counts, documented id ranges, canonical key patterns, name-map reversibility and no
retired id. A future catalog bumps `catalog_version`; the mod blocks until it learns
the new shape. This is deliberately brittle at the wire boundary and safe afterwards.

The entitled actor set is cross-checked instead of trusted: `characters` +
`starting_character` must have the size implied by `dlc_owned` and
`include_collab_characters`, `dlc_characters` must equal the declared DLC actors, and
ICEY/The Prisoner must appear iff the collab option is on. The world validates the
same thing on its side, but a stale mod data file or a hand-edited payload must not
reach the game.

### Decision: world_version follows semver, not exact equality

The owner's rule is the usual semantic-version rule: a major mismatch is breaking, a
minor or patch is not. The mod blocks with both versions on a major mismatch and shows
a toast with both versions for a minor/patch difference. `schema_version` and
`catalog_version` stay exact because they describe the payload shape and the ids.

This is why `death_link` is optional in the mod parser even though the current world
always publishes it: #89 added the field without bumping `schema_version`, and a seed
from the earlier build of the same major must still load (with DeathLink off). A
top-level/`options` disagreement is still rejected.

### Discovery: the raw `slot_data` values are `JToken`s

#89 gated DeathLink on `value is bool` after reading `Dictionary<string, object>`. The
library deserializes the values through Newtonsoft into `JObject`/`JValue`, so that
type check is always false and DeathLink would never enable. The typed contract now
owns the value; `ServerDeathLinkEnabled` reads `SlotDataModel.DeathLink`. This was
found while validating the fixture, not by a game launch.

### Decision: check DLC before the #89 namespace switch

#89 switches `Ap/_pending/` to the server seed and reloads the game inside
`TryValidateIdentity`. A missing pack must be caught before that, otherwise the mod
would create and load the AP save for a seed it cannot complete. `OnConnectSuccess`
now parses `slot_data`, checks DLC and only then calls `TryValidateIdentity`. The
seed-switch reload reconnects and re-runs the cheap check, so a valid seed pays one
parse/4 native calls per login.

PC store data only: Steam (and Steam China, which uses the Steam id), WeGame and
Taptap PC have ids in the game tables. PlayStation/Switch/Xbox ids are absent from the
PC build, so "cannot verify" warns and allows; it is never treated as "not installed".
A missing pack that the seed actually uses is blocking; a declared-but-unused pack is
a warning toast. The check never grants an actor; `IsActorEntitled` is the #75 seam.

### Decision: unknown locations are fatal to the check, unknown items are not fatal to the stream

The AP server never iterates our location set and UT is silent about unknown ids, so a
server id outside `slot_data.location_ids` is the dangerous drift. It is logged and
banner-flagged, and `CheckLocations` refuses it. `declared - server` is normal for a
seed with excluded actors (N=15/13) and is informational. An unknown **item** is a
mapping failure: it is recorded once in `ApDrift` and the cursor advances, so #74 can
apply it later without corrupting the stream.

### Runtime finding: the fatal DLC dialog must not be hidden by the title/login window

The first blocking test (4-pack room, Naoto missing) proved the decision path
(`[AP:DLC] missing character DLC ...`, `BLOCKED`, no `Connected`), but the DLC dialog
never surfaced. It was queued behind `_externalModal`/`ApUiBlocking.Blocking` while the
game's `Login` window was open, and closing the mod login screen left the chip and F1
hidden because `Blocking` stayed true. The client looked dead even though it was
correctly blocked. The UI now treats a `Blocked` AP state as actionable: the chip and
F1 remain available while the title/login window blocks (but not during transitions or
an active dialog), a fatal persistent dialog may show over `top=Login` when no game
`DialogBox` is open, a failed native dialog is re-queued instead of dropped, and a
rate-limited `dialog waiting: …` line explains why a fatal dialog is held. The DLC
details also go into the F1 `Last error`. This is a #88/#89 interaction discovered by
#73, not a contract failure.

### Runtime evidence: both paths worked after the UI fix

Blocking room `530…`: `[AP:DLC] missing character DLC platform=Steam packs=[Steam
4212180] actors=[103101]`, `BLOCKED`, `dialog waiting … box=False`, then a native
Yes/No dialog naming Naoto, the pack and Steam 4212180. It was abandoned on a scene
unload and re-queued once (expected), then shown again; the chip stayed `blocked=True`.
Happy room `189…`: `DLC entitlement ok`, `slot_data accepted … characters=15 dlc=3`,
the seed switch/reload, `Connected … missing=345`, `drift: 15 catalog location(s) are
not placed`, and F1 `slotData=ok … absentFromServer=15 unhandled=360 unmappedItems=0`.
The dialog was closed without a result, so the Yes → store-page action and F1 while
blocked remain the only unexercised UI seams.

### Runtime finding: title info windows must not disable the mod UI

A normal boot on `SceneLogin` opened `UpdateLog`/`MessageTipWithAudio`/
`NewbieAudioSettings`. Those windows hold an input lock but are not a real modal
`DialogBox`. `ApUiBlocking.Blocking` became true, so #89's `CanOpen` refused F9 and
the chip was hidden; the player could not reach the configuration screen. The title
info windows are now treated as non-blocking when no `DialogBox` is open, so the chip,
F1 and F9 stay available; a real game `DialogBox` still blocks them. This is a
#88/#89 interaction discovered while validating #73.

### Runtime finding: the native Yes/No result is still not delivered; the warning is

The first store-page test logged `native dialog '…' closed without a result`. The JS
`ui.dialog` poll read `box.windowResult` only after `FindWindow(DialogBox)` returned
null; `DialogBox.OnYesClick` sets `windowResult` **before** the 600 ms close animation
and the C# safety net could clear the dialog first. The poll now reads `windowResult` on
every tick and finishes immediately, and the C# no-result grace is 2.5 s. The second
runtime pass still logged `closed without a result` and
`DLC dialog result ok=False`: the game's DialogBox path never delivered the button
result to C#. The DLC warning, the block and the chip are unaffected; only the
"open the store page" convenience is missing. A custom dialog button that calls
`SdkManager.LaunchSdkBrowser` from JS, or a separate store hotkey, is a follow-up. The
issue's acceptance-critical part (the missing-character warning and the blocked
session) is validated.

### Tests: pure files + a real checked-in fixture

The mod has no game assemblies in the repository, so the test project compiles only
`ApSlotData.cs`, `ApDrift.cs` and `ApDlcCatalog.cs` and reads a real `slot_data`
payload plus `Data/dlc.json`. The fixture is generated by
`tools/apworld/export_slot_data_fixture.py` from the production world and checked in;
the tests never import Archipelago. `51` tests pass, including the JToken and plain-CLR
payload shapes.

---

## 2026-11-26 — Issue #89 delivered as PR #99

Branch `feat/89-login-screen`, PR [#99](https://github.com/Magelon-png/BBEeArchipelagoMod/pull/99)
against `dev`, issue [#89](https://github.com/Magelon-png/BBEeArchipelagoMod/issues/89)
updated with the implementation and Tests 1–9. The PR carries the login screen, the
server-driven seed switch, the save-skeleton softlock fix, the tests/tooling flags and the
docs. DeathLink sending/applying stays out of scope in
[#98](https://github.com/Magelon-png/BBEeArchipelagoMod/issues/98). Only the optional
long-session pass (full run, reconnect, relaunch) remains unverified.

---

## 2026-11-26 — Issue #89 Test 8 follow-up: unmatched ColdBackup skeleton broke the title

### Discovery: the game enumerates ColdBackup/<slot> without an Exists check

Joining either DeathLink room (both fresh server seeds) and clicking Start threw
`Could not find a part of the path '…\Ap\<seed>\ColdBackup\1'`. The stack shows
`Login_Standalone.OnStartGameClick → InitMenuItems → ArchiveStrategy.HasColdBackup`, and
`HasColdBackup` is exactly
`Directory.GetFiles(ArchiveEnv.ColdBackupSlotDir(slot))` with no guard. The throw escapes
the click's async chain, so `InitMenuItems` never re-shows `NodeNormal`/`BtnStartGame`
and `m_startingGame` stays true: the title menu loses all options and cannot recover
(reported by the owner as a softlock). The vanilla account root always has
`ColdBackup/1..10`, so the bug only shows in a namespace the mod created.

### Decision: mirror the vanilla slot skeleton, do not patch the game

`TryBootstrap` now calls `EnsureGameSkeleton`, which creates `Save`, `Backup` and
`ColdBackup`, then mirrors the subdirectory names of the vanilla `ColdBackup` and
`Backup` (falling back to `1..10` when the account root is unavailable). Mirroring keeps
the game's own expectations intact without guessing slot counts or touching the game
code. `ApSavePaths.TryResolveAccountRoot` was extracted so the AP root and the vanilla
root share the same resolution helper. Existing namespaces (including `364…` and `048…`)
are repaired on their next bootstrap because the skeleton is idempotent.

### Also fixed in the same pass

- Non-terminal login failures (connection refused/timeout while the backoff loop retries)
  are now logged as warnings with `(retrying)`; only terminal refusals stay `Error`.
  The owner reported the repeated retry lines as errors in the log.
- `ApUiHost.ApplySettings` is `[HideFromIl2Cpp]`: `ApUiHost` is injected (it is a
  MonoBehaviour), and the wrapper generator warned that `ApLoginSettings` cannot be
  marshalled. The delegate call is pure managed code, so hiding it is safe.
- `Class::Init signatures have been exhausted` is logged by Il2CppInterop before the
  plugin loads; it is not ours and is left alone.

Runtime re-test pending (relaunch on the `048…` namespace and click Start).

### Test 9 runtime evidence

`save skeleton ready … (ColdBackup slots mirrored=10)` was logged for `_pending` and for
`048…`; the login switched `_pending → 048…`, the caches reloaded, and clicking Start
opened the archive with the menu intact (owner-confirmed). Neither the path exception nor
the `ApplySettings` warning reappeared. The boot also exercised the startup-failure path
(the server had been stopped): the login screen opened, the save armed `_pending`, and the
server seed was applied afterwards.

---

## 2026-11-26 — Issue #89 Test 8: server-driven DeathLink gate
### Result

Two generated rooms proved the gate is server-driven rather than client-configured:

- Room A (`death_link: true`, seed `364…`): the client logged
  `DeathLink received from 'BBEEDeath' cause='probe'` and showed the toast.
- Room B (`death_link: false`, seed `048…`): the same bounce logged
  `DeathLink bounce ignored: slot_data.death_link is false/absent.` and showed no toast.

The bounce was sent by a throwaway Node probe that logs in as a second slot
(`BBEEDeath`) with the `DeathLink` tag, so the server relay and the client gate were both
exercised end to end.

### Discovery: sending/applying DeathLink is still unimplemented

While preparing the test it turned out that `ApClient.SendDeathLink` has **no caller**
and `OnDeathLink` only publishes the UI event (toast). There is no death hook and no
forced death, which matches the still-open Next item "create the DeathLink
implementation issue from discovery 12 §10" (`NotifyPlayerDie` send, `MannulBattleLose`
and `Quit(LoseQuit)` receive paths, no-echo suppression). #89 only owns the login screen
and the server-provided option, so the implementation stays a separate deliverable:
[#98](https://github.com/Magelon-png/BBEeArchipelagoMod/issues/98).

### Tooling: two slots and death_link in the test generator

A single-slot room cannot be bounced into (the server refuses an unknown slot), and the
template defaults to `death_link: false`, so `generate_test_world.py` gained `--death-link`
and `--extra-slot NAME` (repeatable); `_run_generation` passes both through and
`_write_player_yaml` takes the flag. Defaults keep the validated single-slot workflow
unchanged. Documented in `docs/guides/local-test-server.md`.

---

## 2026-11-26 — Issue #89 follow-up: confirm before closing an incomplete login

### Decision: keep Cancel, but make accidental dismissal explicit

The owner noted that Cancel closed the newly auto-opened login screen. Closing is still
needed because the screen deliberately cannot edit advanced values such as `Client/Game`
(a wrong Game must be fixed in the config), but an accidental Cancel on an unconfigured
or failed screen should not silently drop AP setup. The screen now shows an in-canvas
confirmation for Cancel/Esc/F9-toggle when the draft is invalid, the last login failed,
or a connection is still running:

- **Stay** (default) returns to the login fields.
- **Close** closes the screen; F9 reopens it.
- A valid, connected login closes immediately without a prompt.

The confirmation is drawn on the existing settings canvas (no second `EventSystem`), so
it remains input-isolated and works while the native dialog host is blocked by the
external modal.

### Follow-up: prompt logging, and Save-with-empty-slot

The first runtime pass could not be verified from the log: the prompt left no trace, and
an unexplained `login settings saved: active=False slot=<unset>` appeared (only a Save
can produce it). The prompt now logs `login confirmation shown reason=<unconfigured|
error|connecting|disable>`, `dismissed` and `accepted`. The owner also chose to confirm
the destructive Save: clearing the slot and pressing Save while a slot is configured
asks *"Clear the slot and disable Archipelago? The cached server seed will be
forgotten."* with **Cancel**/**Disable**. A first-run screen with no saved slot still
saves `active=False` without a prompt.

### Bug: an empty slot counted as a safe close

`RequestClose` treated any draft that passed `TryValidate` as safe to close, but
`TryValidate` deliberately accepts an empty slot (it means "disable AP"). Clearing the
slot and pressing Esc therefore closed the screen with no prompt, while a mouse click
that followed a failed login asked — the two paths looked inconsistent. `HasValidDraft`
now also requires `IsActive`, so an empty slot always asks. Every close is logged with
its trigger (`login close requested source=…`, `login screen closed reason=…`) so any
remaining disagreement between Esc and Cancel is diagnosable.

### Verification

Debug/Release 0 warnings / 0 errors; JSON parses; the confirmation, the disable prompt
and the close-reason traces still need a runtime pass.

### Test 7c runtime evidence (2026-11-26, `LogOutput.log`)

Every path was exercised and logged distinctly:

- `source=escape connecting=False error=False validDraft=False` → `confirmation shown
  reason=unconfigured` → `dismissed` (screen stayed) → `shown` again → `accepted` →
  `login screen closed reason=confirmed-close` with no `login settings saved`.
- `source=escape … validDraft=True` → `closed reason=valid-draft` (no prompt).
- `source=mouse … validDraft=False` → the same prompt, which proves Esc and Cancel now
  agree.
- Save with a cleared slot → `confirmation shown reason=disable accept='Disable'` →
  `dismissed` (stayed) → `accepted` → `saved active=False slot=<unset>` → `closed
  reason=saved-inactive`.

An empty slot is no longer a silent close, and the close trigger is always in the log.

---

## 2026-11-26 — Issue #89 Test 6: wrong Game refusal, and the Cancel escape

### Result

`Client/Game=ChecksFinder` produced the expected terminal `InvalidGame`, the startup
failure opened the login screen with the server's message, and the screen survived the
startup scenes. Because `Game` is intentionally not a login field, the screen cannot fix
it; the player must edit the advanced config. Cancel therefore still closes the screen
(and F9 reopens it). The owner noted this behaviour; the policy is open: keep Cancel as
the escape hatch, ask for confirmation before closing an unconfigured screen, or make
only the first-run/no-slot screen non-cancellable. No code change yet.

Remaining: DeathLink from `slot_data`.

---

## 2026-11-26 — Issue #89 Test 5: F9 diagnostics-key migration

### Result

With `Diagnostics/ClientSelfTest=true` and `ClientSelfTestKey=F9`, the boot migrated the
key to `F12` and logged why. Both `ui.settings -> F9` and `client.selftest.check -> F12`
were registered; F9 opened/closed the login screen, F12 logged
`self-test check location=6300001 accepted=True`, and F9 still opened the login screen.
The migration prevents the old diagnostics self-test from stealing the login hotkey.
Remaining: wrong-Game refusal, DeathLink.

---

## 2026-11-26 — Issue #89 Test 4: empty slot disables AP; relaunch auto-open

### Result

Clearing the slot saved `active=False`, disabled the namespace immediately and left the
client `Disabled`; the login screen closed without a connection attempt. The next Start
used vanilla paths. Relaunching with no slot logged `no slot configured … vanilla`,
`save=Disabled`, and auto-opened the login screen at `ScenePatch`, keeping it across the
startup scenes. Reconfiguring `ws://127.0.0.1:38281` + `BBEETest` cleared
`PasswordRequired`, re-armed `Ap/_pending/`, connected (`seed=998…`), applied the server
seed, reloaded caches and closed the screen.

### Fix: clear stale dialogs on any login save

The disable path has no `Connected` event, so the queued `disconnected-fatal` dialog
from an earlier password attempt could still appear after disabling. `ApplySettings` now
clears queued connection-error notices/dialogs on every successful login save, not only
on `Connected`.

Remaining: wrong-Game refusal, DeathLink, F9 self-test migration.

---

## 2026-11-26 — Issue #89 Test 3: session-only password and stale-dialog cleanup

### Result

The password room (`ws://127.0.0.1:38282`, slot `BBEETest`, password `bbeetest`)
connected with the correct session password. On relaunch, `PasswordRequired=true` and
an empty session password auto-opened the login screen; the empty attempt failed with
`InvalidPassword`, and the screen stayed open with that error. Wrong passwords (one and
seven characters) also kept it open; the correct eight-character password connected and
closed it. Seed `99839687692885328572` was applied, account caches reloaded and the
session identity was recorded.

### Decision: clear stale connection-error dialogs on reconnect

The fatal `Disconnected` event from the first failed password attempt stayed queued
while the login screen was modal. After the successful login closed the screen, the old
`disconnected-fatal` dialog appeared. `ApUiHost.HandleEvent` now clears queued
`disconnected-fatal` notices/dialogs and their dedupe key on `Connected`; a real later
fatal error can still be shown. The auto-open log message also no longer claims “no slot
is configured” when the real reason is a missing password.

Remaining: wrong-Game refusal, DeathLink, F9 self-test migration, empty-slot
disable/relaunch.

---

## 2026-11-26 — Issue #89 Test 2: manual F9 gate

### Result

With the cached server seed and a reachable room, the launch connected normally and did
**not** auto-open the login screen. F1 opened/closed the details panel on `SceneLogin`;
F9 opened/closed the login screen four times; saving without changes while already
connected logged `login settings saved`, `login status: Connecting...` and closed the
screen without restarting the client (`alreadyConnected` path). Starting the game then
loaded `isNew=False slot=1` and reached `SceneLobby`, so the title/start flow remained
healthy. Remaining: password-required auto-open, wrong password/Game refusal, DeathLink
and the F9 self-test migration.

---

## 2026-11-26 — Issue #89 Test 1: startup failure opens the login; cache-only seed switch

### Decision: do not use the full Boss Rush reset at the title

The first runtime pass proved the connection and seed switch but softlocked after
`ForceReloadGame`: it starts `Login.StartGame()` itself, loaded `isNew=True slot=1`
and stopped in the title/update-log flow. The login screen only exists before a save
is loaded, so a full scene reset is unnecessary. The server-seed switch now calls
`game.reloadCaches`: `TsConfigDataManager.ReloadAccountScopedCaches()` +
`ArchiveEnv.InvalidateActiveSlotCache()` only. The title stays interactive and the next
Start loads `Ap/<serverSeed>/`. `game.reload` (the full reset) remains available but is
no longer used by the login path. This is the important trade-off: account caches are
correct before Start, but the title menu text (Start/Resume) may have been computed
from the previous tree; the save load itself uses the new namespace.

### Decision: a startup connection failure must open the login screen

A valid-looking host/slot is not “configured” if the server is unreachable. The client
now remembers whether it ever connected in this instance. The first startup
`ScheduleBackoff`/`OnConnectFailure` calls `ApUiHost.RequestLoginOpen` with the client
error; a later failure after a successful session does not. The force-open bypasses the
normal “already configured” gate. The screen opens with the error, so an old
`archipelago.gg` config is immediately correctable instead of leaving the player on the
title with a chip retrying in the background.

### Discovery: `ScenePatch` is part of the startup flow

The first auto-open appeared and closed at `ScenePatch` because it was treated as a
non-startup scene. The startup set is now `SceneEntry`, `SceneTransition`, `ScenePatch`
and `SceneLogin`; the screen survives all four and closes only in a real gameplay scene.
An `InvalidSlot` typo (`BBEETes`) exercised the force-open and the cross-scene keep; the
corrected `BBEETest` connected, applied seed `99839687692885328572`, reloaded the
account caches, closed the screen, and Start loaded `save isNew=False slot=1`; the game
reached `SceneFight`/`SceneLobby` with no softlock.

### Verification

Debug/Release 0 warnings / 0 errors; JS passes `node --check`; JSON parses. The test
room was the local Docker AP 0.6.8 room at `127.0.0.1:38281` with slot `BBEETest`.
Remaining: password-required auto-open, wrong-Game/password refusal, DeathLink and the
F9 self-test migration.

---

## 2026-11-26 — Issue #89: a three-field login that opens itself and lets the server own the seed

### Decision: remove seed/DeathLink/enable/auto-connect/TLS from the login

The owner simplified the screen to host:port, optional password and slot. The seed and
DeathLink are server state; the AP client reads `RoomState.Seed` and
`slot_data.death_link` after login. AP is active when the slot is set, so the old
`EnableArchipelago`/`AutoConnect`/`DeathLink` entries are legacy keys and are scrubbed.
`Seed` remains only as a hidden server-seed cache. The password moved to
`Config/ApSecrets.cs` and is session-only; `General/PasswordRequired` is a non-secret
reminder (set by a legacy password, a rejected password or a saved session password)
so the login screen reopens when the secret is missing.

### Decision: `Ap/_pending/` stages the pre-login account files

The game resolves `PlayerData`/`CloudData` before login, so the boot namespace cannot
wait for the server. With a slot and no cached seed, the mod arms `Ap/_pending/`. On
login, `ApSaveIsolation.TryApplyConnectedSeed` switches to `Ap/<serverSeed>/`,
`ApConfig.SetCachedSeed` records it, `ApRuntimeHost.RestartClient` recreates the client
from the new snapshot and `ApUiHost.RequestGameReload` runs the game's Boss Rush reset.
The login screen runs before a save is loaded, so it can switch the live namespace
without a reset; the next Start uses the new tree. The client refuses a seed switch
after `TsDataSaveManager.loaded` is true and surfaces the restart fallback instead.

### Decision: first run auto-opens the login, following #14

The #14 POC opened its configuration screen as soon as `UIManager`/TMP existed, before
`SceneLogin` and without waiting for `GameGlobal.IsReady`. `ApUiHost.MaybeAutoOpenLogin`
does the same when `ApLoginSettings.TryValidate` fails (no slot/invalid server) or the
room needs a password and the session secret is empty. It opens once, keeps the screen
across the startup scene transition (the 50 ms input-isolation re-application handles
the title clearing its locks), closes it in non-startup scenes, and does not reopen it
in the same session after the player closes it. F9 remains the manual title entry.

### Decision: DeathLink is a tag + a server gate

The client always sends the `DeathLink` Connect tag so the server can deliver bounces,
but `SendDeathLink`/`OnDeathLink` only act when `slot_data.death_link` is true. The
world now publishes `death_link` both top-level and inside `options`; the validator and
the local AP validator require it. This keeps the YAML option authoritative without a
local config switch.

### Verification

Debug and Release builds are 0 warnings / 0 errors; the JS passes `node --check` and
`ui_strings.json` parses. The first-run auto-open, password migration, `_pending` →
server seed → reload and DeathLink gate have **not** been run in-game yet. The runtime
checklist is in [`docs/reference/89-settings-screen.md`](docs/reference/89-settings-screen.md).

---

## 2026-11-26 — Zone pacing: five crystals and five mind levels per zone

### Decision: crystal locations are zone-banded, not gated by individual crystal items

The owner found a `full` seed where `Zone 2 Access` required `Mind Crystal 42`:
the fill had chained `Crystal 42 → Kokonoe → Zone 2 Access`. That is logical but far
too brutal, and it is a property of the per-crystal item gates: every crystal location
is a valid container for progression, so one high-priority crystal can become a
zone-2 bottleneck.

The 42 crystal locations are now **nine priority-ordered bands of five**. Band 1 needs
`Post First Run`, bands 2–5 reuse the matching zone entry rule, and bands 6–9 are
post-clear content. The crystal **items** no longer gate their own locations; they
remain `progression | useful` because zones 2–5 count them.

Zones 2–5 require five crystals and five effective mind levels for every preceding
zone (5/5 at zone 2, 10/10 at zone 3, 15/15 at zone 4, 20/20 at zone 5). The
assumption stops at zone 5: zone 6 keeps only `Zone 6 Access` + the Extreme gate.
The five zone-access items are registered as `early_items`, so the count budget — not
a `Crystal 42` chain — is the real gate. The goal now needs 15 crystals and three
Progressive Mind Upgrade copies at zone 4, but the 100-seed matrix still passes
1,200/1,200 with zero unreachable locations under `full`; goal p50/p90/p95/max is
10/12/13/16 (`full`) and 10/12/12/16 (`minimal`). Early zone access removed the long
chains that made the old seed brutal, so the goal is not later in sphere terms.

---

## 2026-11-26 — Local test server in Docker, and a terminology lexicon

### Decision: keep generation and serving separate

`Generate.py` is the only seed generator; the Docker container only serves the
multidata. The new `generate_test_world.py` installs the `.apworld`, runs the real
generator, and leaves `multidata.archipelago` plus the generated `AP_<room-seed>.zip`
in `build/test-world/`. The Docker Compose service mounts that multidata and the
`.apworld` into a small `python:3.12-slim` image with the headless AP server
dependencies. It does not build the full WebHost/Kivy image, which keeps local setup
fast and reproducible.

The room seed is the **hashed** name in `AP_<room-seed>.zip`, not the `--seed` input;
the script prints it and the guide uses it for `General/Seed`. This matters because the
mod keys its `Ap/<seed>/` namespace on `Connected.seed`.

### Validation: the Docker room is a real AP room

The workflow was run end to end: generated from `dist/bbee.apworld`, started the
container, saw `docker-archipelago-1` become **healthy** on port `38281`, connected a
real protocol client, saw `checked=0 missing=360` and 13 `slot_data` fields, sent
location `6300001`, and reconnected with `checked=1 missing=359`. `validate_apworld.py`
now has an `--address ws://host:port` mode so the same probe validates an
already-running Docker room without regenerating or starting a local server. The
guide is [`docs/guides/local-test-server.md`](docs/guides/local-test-server.md).

### Decision: terminology is a shared contract

`LEXICON.md` records confirmed internal-to-user-facing names (Master→Advanced,
Expert→Extreme, plus the 50-heat Extreme unlock) and marks unverified project terms
instead of inventing translations. `AGENTS.md` now lists the lexicon in the
start-of-session reads and requires user-facing surfaces to use its names; internal
names stay in code, AP ids/keys and discovery history.

---

## 2026-11-26 — AP world difficulty: player-facing Advanced/Extreme names

### Decision: use the English localization, keep `native_heat` as a documented approximation

The game's internal `EBreedDungeonMode` values are Master and Expert, but the English
UI calls them **Advanced** and **Extreme**. The player template, reference docs,
region name (`Extreme Bosses`) and rule helpers (`can_use_advanced`/`can_use_extreme`)
now use the localization names. The discovery/design history keeps the internal names
where it describes the game tables.

The real unlock rule is also corrected: Extreme is unlocked by clearing an **Advanced
run with at least 50 heat**, not by an arbitrary clear. The generator cannot read the
heat level or the difficulty chosen for a run, so `native_heat` still uses the
first-finished-run and clear milestones as approximations. The docs state both the
real rule and the approximation explicitly; `forced_max` remains the deterministic
path that makes Advanced and Extreme available from the start. A template test asserts
the player-facing text contains Advanced/Extreme and the 50-heat condition and does
not contain the internal names.

---

## 2026-11-26 — AP world artifact: `.apworld`, not `.zip`; validate end to end

### Decision: the release artifact extension is `.apworld`, and the tools enforce it

An `.apworld` is a ZIP container internally, but Archipelago identifies and loads it
by the `.apworld` extension. The earlier docs and scripts casually called it "the
zip", which is ambiguous with the generated seed archive (`AP_*.zip`). The build and
verify scripts now reject any output/input path that is not `.apworld`; the
`.apworld` is the world artifact, while `AP_*.zip` is the generated game seed.
`validate_apworld.py` prints that distinction explicitly.

### Decision: validation must use the real generator and a real client, from the artifact

Registration and in-process `Generate.main`/`Main.main` runs proved the world code, but
not the distributed `.apworld` in a real Archipelago session. `validate_apworld.py`
now:
1. installs only `bbee.apworld` in a clean `worlds/` folder (no source checkout);
2. runs the real `Generate.py` CLI and checks the generated seed archive (spoiler +
   `.archipelago` multidata);
3. starts the real `MultiServer.py` on that multidata;
4. connects a real AP protocol client (`Connect`/`Connected`), checks the complete
   `slot_data` (241 item ids, 360 location ids, 16 placed characters, versions),
   verifies `checked ∪ missing == location_ids` (360 missing on a fresh seed);
5. sends one valid location check, reconnects, and verifies the server recorded it.

The manual run on 2026-11-26 (seed 777) produced `AP_63564604658444247939.zip`,
reported `checked=0 missing=360`, accepted location `6300001`, and reconnected with
`checked=1 missing=359`. CI runs the same validation instead of the load-only smoke
check; `verify_apworld.py` remains available for a quick registration check.

---

## 2026-11-26 — AP world options: player-facing defaults and DLC guardrails

### Decision: the production trap/filler default is 50/50

The 53% split (61 traps / 55 filler at N=17) was a draft assumption from the
discovery phase. The owner asked for a plain 50/50 default in the V1 template, so
`TrapPercentage.default` is now 50: 58 traps / 58 filler at N=17, 55/55 at N=15 and
51/51 at N=13. The total `T + F = 14N − 122 + E` is unchanged, the tier/filler
weights are unchanged, and logic is unaffected. The #44 reference world keeps its
53% simulation default and the committed discovery/CSV history is untouched; the
production reference docs note the supersession.

### Decision: option comments are player-facing, not internal shorthand

The generated template is the first thing a player reads. `dlc_owned` now lists the
four valid values (Rachel, Hazama, Bullet, Naoto) in the option docstring, and the
`difficulty_model` comment explains the actual game behaviour: `native_heat` assumes
Advanced opens after the first finished run, and Extreme after clearing an Advanced
run with at least 50 heat (approximated by any clear because the generator cannot read
heat); `forced_max` makes both available from the start. The word "proxy" is gone from the
player template and reference docs because it explained the implementation, not the
game. A test asserts the template still contains the DLC names, the 50/50 default, and
the plain-language difficulty explanation.

### Decision: an unentitled starting character is a hard generation error

`starting_character: random` already drew only from the entitled set, but an explicit
DLC actor without its `dlc_owned` entry used to fail with a generic "not in the
entitled set" message. The guardrail is now explicit and actionable: generation stops
with an error naming the missing pack (`starting_character Rachel (100401) requires
'Rachel' in dlc_owned`), and a collab actor with `include_collab_characters: false`
names that option. The world never substitutes another actor. Tests cover all four DLC
actors plus both collab actors.

---

## 2026-11-26 — AP world #50–#54/#63/#61: the catalog is generated, the contract is validated

### Decision: generate `data.py` from the committed CSVs instead of reading them at runtime

An `.apworld` is a zip, so the production world cannot assume a repository checkout,
and shipping raw CSVs would blur the "no game tables in the artifact" rule. The
committed CSVs stay the source of truth; `tools/apworld/generate_world_data.py`
rewrites marked blocks in `worlds/bbee/data.py`, and the tests both re-read every CSV
row and run the generator in `--check` mode. That gives one authority (the CSV), one
runtime representation (Python tuples), and a loud failure when they drift. The world
also validates counts, unique names/ids, zone-boss pairs and retired ids at import, so
a bad table fails generation instead of producing a subtly broken seed.

### Decision: victory is the completion rule, not a region

Discovery 38 §3.2 lists a `victory` region, but it would own no location and no item.
The #44 reference already implements the goal as `set_completion_rule`, which avoids an
empty region and keeps the completion condition in one place. The production world
does the same, so the region count is `58 + 6N` (160 at N=17) instead of 161. The
topology is otherwise the §3.3 graph. This difference is documented in the reference
doc rather than hidden in a count test.

### Decision: `characters` means the placed item actors, not the entitled set

The #44 reference published `characters = entitled_actors` (including the starting
actor). Discovery 23 §10.1 is stricter and more useful to the mod: `characters` must
contain exactly the N−1 placed character items and must **not** contain
`starting_character`; the mod rejects a session otherwise. The production builder
follows discovery 23, and UT restores the entitled set as
`characters ∪ {starting_character}`. This also makes the "don't grant the starting
actor as an item" rule visible on the wire.

### Decision: the starting-character `random` sentinel is injected after class creation

AP's `Choice` metaclass refuses a manually assigned `option_random`, but the built-in
`random` resolver must not pick an unowned DLC actor. The option therefore uses value
`0` as the sentinel and overrides `from_text("random")`; after the class is created
the option lookup is given `0 -> "random"` so the generated template still shows
`random`, `from_any(0)` works, and `current_key` is sensible. `generate_early` draws
from the entitled set with `world.random`; the draw is deterministic per `(seed, slot)`
and independent across slots. The result is precollected as a `code is None` event,
which is the UT-compatible shape from discovery 37.

### Decision: connect in `set_rules`, keep milestones event items

The reference connects the graph in `set_rules` after locations and items exist, and
the production world matches that order so the 100-seed fill is directly comparable.
Every milestone is an ordinary event item (`Post First Run`, `Post Clear`), never a
`can_reach` call inside an entrance rule. `can_reach` appears only in the completion
rule, where it is evaluated after a sweep and cannot make the fill run-order dependent.
The measured bands reproduce the reference almost exactly, which is the evidence that
the production split did not change the graph.

### Decision: `slot_data` is one strict builder and validator

The contract has three audiences: the mod (numeric id maps), UT (options + random
results), and the world tests. Keeping it in `slot_data.py` means the builder, the
validator and the UT restore path cannot drift. The validator rejects extra fields,
mistyped fields, version mismatches, incomplete maps and a `characters` set that does
not match the options. `trap_percentage` is included in `options` even though it is
logic-neutral: UT otherwise regenerates a different trap/filler split, and a resolved
value is cheap. `item_keys`/`location_keys` are the documented name fallbacks. Unknown
items stay a recorded `unmappedItems` mapping failure with the cursor advanced; unknown
locations are a connect-time set comparison, because the server and UT will not catch
them for us.

### Decision: the release artifact is built and verified without importing AP

`build_apworld.py` is dependency-free: it validates the manifest against `version.py`,
strips test/`__pycache__` files, rejects assets and writes a deterministic zip with
the `bbee/` prefix and `compatible_version: 7` that AP's own setup.py uses. A separate
`verify_apworld.py` copies the zip into a clean AP world folder, runs a fresh process
with `AP_TEST_WORLDS=bbee`, and asserts registration and the 241/360 maps. CI does the
same and uploads the artifact. This keeps the release contract testable even though
the plugin repository has no AP checkout.

### Verification and limits

AP 0.6.8 in a throwaway venv: `149 passed, 6,251 subtests passed`; the 100-seed matrix
ran **1,200/1,200** generations across N=17/15/13 × full/minimal ×
native_heat/forced_max. Sphere 1 was exactly 3 in every seed, `full` had zero
unreachable locations and zero unreachable progression items, `minimal` always reached
the goal, and item count always equalled location count. Goal spheres: full
p50/p90/p95/max = 10/12/13/16; minimal = 10/12/12/16, within the discovery 38 §5.7 bands. The
built zip loaded from a clean world folder as world version 1.0.0.

Not run: Universal Tracker v0.3.8 against a generated seed (source-verified design
only), the mod's real connect check (#72/#73), multiworld progression balancing, and a
runtime game playtest. The 3-clear goal remains fixed V1 policy. The generation CSV is
a build artifact, not committed.

References: [`docs/reference/50-apworld-skeleton.md`](docs/reference/50-apworld-skeleton.md),
[`docs/reference/51-apworld-options.md`](docs/reference/51-apworld-options.md),
[`docs/reference/52-apworld-regions.md`](docs/reference/52-apworld-regions.md),
[`docs/reference/53-apworld-items.md`](docs/reference/53-apworld-items.md),
[`docs/reference/54-apworld-locations.md`](docs/reference/54-apworld-locations.md),
[`docs/reference/63-slot-data.md`](docs/reference/63-slot-data.md),
[`docs/reference/61-apworld-packaging.md`](docs/reference/61-apworld-packaging.md).

---

## 2026-11-26 — Issue #72: one transport facade, two threads, one ordered stream

### Decision: the session object never leaves `ApClient`

The UI and every later feature need seed/slot/state/counters, not the socket. Exposing
`ArchipelagoSession` would let a feature call a blocking `CompleteLocationChecks` or
`SendPacket` from `Update`, which discovery 22 §4.4 proved can hang the game on a dead
socket. The public surface is therefore `IApClient` + an immutable `ISessionInfo`
snapshot; `ApClient` is the only type that sees the library session, and even the
sender gets it on a dedicated worker.

### Decision: state transitions are generation-guarded, not lock-guarded

The library has no reconnect API, `SocketClosed` can fire twice, and the outer watchdog
cannot abort a blocking login. A monotonic generation on every attempt makes all three
safe: a stale close is ignored, a late login is closed instead of installed, and the
double close produces one `Backoff` transition and one new worker. The main thread owns
all state; socket/worker threads only enqueue copied values.

### Decision: buffer the login burst instead of waiting for a replay

The login task can return before the socket thread has copied `Connected` and the
`index:0` replay (observed in the #22 POC). The client therefore buffers packet entries
while `Connecting` and processes them after identity validation, preserving wire order.
It does not wait for a replay that will never arrive: AP 0.6.8 sends no
`ReceivedItems` for an empty stream. The first `index:0` packet is the replay; later
packets are live. This is a heuristic on a server protocol that has no replay marker,
and it deliberately favors never toasting a reconnect replay over toasting one live
first item.

### Decision: checks are client state, not sender-queue state

The sender queue is per-session and is dropped on a disconnect. Pending location checks
must survive, so `_pendingChecks` lives in the facade, `Connected.checked_locations`
replaces the server mirror, and only ids the server does not know are re-sent. A
per-session `_sentChecks` set prevents a per-frame retry from duplicating a packet. This
also means a timeout invalidates the session without losing the player's checks.

### Decision: identity is validated at login, and the sidecar schema stays 1

Discovery 22 §2.3 already defined `game/slotName/team/slot` on `ap-session.json`; #71
had simply not written them. Adding them without bumping the schema keeps a #71 file
readable by both sides, while a different game/slot/team is still a blocking identity
mismatch rather than a reconnect. Only a `Ready` namespace is written; a `Foreign` tree
can connect for diagnostics but its identity is left to adoption (#90), and item/check
application stays refused by the #71 gate.

### Decision: the UI reads `ISessionInfo`, not only events

The UI strings are configured after the runtime host's first frame. A fast local connect
could publish `Connecting`/`Connected` before `ApUiEvents` has its string table, and the
event would be dropped. `ApUiEvents.SyncEnvironment` now merges the client snapshot once
per second, so the chip recovers the authoritative state without adding a second event
stream or a client-owned UI hook.

### Decision: the sender uses raw packets and its own timeout

`CompleteLocationChecks*`, `SetGoalAchieved`, `CreateHints` and `DeathLinkService` all
end in the library's unbounded blocking send. The facade builds `LocationChecksPacket`,
`StatusUpdatePacket`, `CreateHintsPacket`, `SayPacket` and `BouncePacket` directly and
runs `SendPacketAsync(...).Wait(timeout)` on the sender worker. A timeout reports
`SendFailed`, which invalidates the session and reconnects; DeathLink is refused while
disconnected instead of being queued for a later, stale kill.

### Verification and limits

Debug and Release build with 0 warnings / 0 errors. The local AP 0.6.8 ChecksFinder pass
(2026-11-26) validated:

- connect/login and the full `index:0` replay (`replay=True`, no toast);
- a live tail from a real location check (`index=N replay=False`, item toast in the lobby);
- a forced server stop: one backoff (the double `SocketClosed`/error pair is
  generation-guarded), jittered retries, then reconnect and the full replay;
- queued checks across the disconnect: three F9 checks stayed pending and were sent once
  after reconnect (`queued checks=3 pending=3`);
- `/save` + server restart preserved state (`Loaded save file ...`).

Two setup traps were found. `General/Seed` must be the server-reported `seed_name`
(`Connected.seed`), not the `ArchipelagoGenerate --seed` value; the first test used
`424242` and correctly blocked. A second “no toast” report was not a client failure:
the F9 ids were already checked (`accepted=False`) or a blocking game window
(`Login`/`PlotDialogue`/`BattleUI`) had deferred the toast; the lobby produced toasts.

The frozen-server probe exposed a real defect: the library's `SendPacketAsync` task can
stay pending while `Task.Wait(timeout)` does not return in this IL2CPP runtime, leaving
the client `Connected` with a stuck sender. `ApClient` now runs a main-thread send
watchdog (`SendTimeoutSeconds + 2`) that invalidates the session and enters `Backoff`
even if the library task never completes. The 2 MB F8 probe still completed into the OS
socket buffers, so the watchdog was not forced in-game; a true black hole or a much
larger payload is needed for a runtime proof. Terminal slot/game/password/version mapping
and the sidecar identity mismatch remain to run. Item application, `slot_data`/DLC,
traps/DeathLink effects, victory and adoption remain with #73/#74/#81–#85/#90.

Reference: [`docs/reference/72-ap-client.md`](docs/reference/72-ap-client.md).

---

### Decision: the UI is a consumer of #70's bus, not a second bridge/queue

The runtime host already drains `ApEventBus` on the Unity thread with a bounded
budget. Giving the UI its own bus, or letting it read the AP session directly, would
create two orderings and a second place where game state can be touched off-thread.
`ApRuntimeHost.HandleApEvent` therefore forwards each already-drained event to
`ApUiHost.HandleEvent`; `ApUiEvents` owns the display state and a small notice queue
for batching/dialog serialization. Producers only publish events. The public
`ApUiEvents.Show*` methods exist for the few cases that need a dialog without a
feature event (DLC, identity mismatch, generic info/decision, victory, adoption,
zone lock).

### Decision: reuse the #70 JS install; the UI bridge is only two host methods

`UI/ApJsBridge.cs` in the original issue wording would have been a second per-`JsEnv`
runtime with its own `Eval<string>` plumbing. #70 already installs exactly that, so
`UI/ApUiBridge.cs` calls `ApJsBridge.TryRequest("ui.toast"/"ui.dialog")` and the
game-override code stays in the external `js/bbee_runtime.js` (project rule: no
inline JavaScript in C#). The runtime version was bumped to **2** because a plugin
reload reuses `globalThis.__bbee_ap`; keeping version 1 would have reused the old
`handle()` closure without the new methods. `ApUiBridgeResult.DialogResult` resolves
asynchronous dialogs; `ApJsBridgeResult.DialogResult` is a fallback because the
runtime bridge type is already proven visible to Puerts, while a new injected type
is not.

### Decision: display-only canvas plus native dialogs, never a custom modal

The validated POC pattern is preserved: runtime uGUI on a `DontDestroyOnLoad`
`ScreenSpaceOverlay` canvas at `sortingOrder=30000`, the game's reference resolution,
the game's TMP font, and a real 1x1 white sprite/material because a null-sprite
`Image` does not render in this build. There is no `GraphicRaycaster`, no raycast
target and no second `EventSystem`, so the game's Rewired/input-group stack is
untouched. Decisions use the native `DialogBox` (gamepad-navigable and input-modal)
instead of a custom interactive panel; the overlay hides itself while a known
blocking window is on top so the topmost custom canvas can never cover the dialog.
The blocking probe uses window names, not `UIWindowConfig.FullScreen`/`Penetrate`,
because the title, save select and lobby are full-screen but must keep the chip.

### Decision: the live stream needs an explicit replay signal

The UI must not toast the `index: 0` replay or adoption. The event contract therefore
makes `replay:true` authoritative on `ItemReceived`, and `ApUiEvents.SetReplay` is an
additional gate for the #74 item applier. A `total` field, when present, sets the
counter instead of incrementing so a reconnect replay cannot double-count. Item and
location notices are grouped into consecutive batches; routine toasts drop before
forced ones when `UI/MaxQueuedEvents` is full. Adoption is one summary dialog, not a
toast per replayed item.

### Decision: an adoption prompt is wired now, but #88 never adopts the save

`ApSaveIsolation.Foreign` is a real boot state (#71), so the UI can ask for consent
with the native Yes/No dialog. The callback deliberately does **not** call
`ApSaveIsolation.AcceptForeignNamespace()`: accepting in #88 must not let later item
or check code touch a foreign save before #90 rebuilds its ledger. The prompt is
acknowledged for the session with a toast; there is no persistent consent flag and
no sidecar change. The actual ledger rebuild, one-shot-effect suppression, sidecar
acceptance and import fingerprints remain #90. If the player declines, AP state
stays unapplied and the prompt is not repeated for the session.

### Decision: the diagnostics self-test is opt-in

Before #72 there is no AP connection, so chip/F1 can be validated but item/location/
trap/DeathLink toasts and native dialogs cannot. `Diagnostics/UiSelfTest` (default
off) adds an F10 key that publishes synthetic bus events, including a replay item
that must not toast. It never touches the session, save or game. This keeps the
production surface testable without adding demo data to normal play.

### Verification and limits

Debug and Release builds are 0 warnings / 0 errors; `bbee_runtime.js` passes
`node --check`; `ui_strings.json` parses.

The first runtime pass (2026-11-26, `LogOutput.log`) proved the UI stack: `ui strings
loaded count=64`, `ApUiBridgeResult` registered, `js install env=0 version=2 …
bridge=yes`, `overlay built sort=30000 refRes=2560x1440`, `UI surface available`, F1
and F10 registered, and self-test steps 1–12 executed. No plugin exception or
toast/dialog failure appeared. The chip showed `AP: blocked` because the config was
`enabled=True seed=<unset>` (`[AP:Save] BLOCKED: configured seed is unusable
(missing)`), which is the #71 namespace guard, not a UI defect; `UI/ShowLocationToasts`
was `false`, so self-test step 5 correctly produced no location toast.

The pass exposed four issues, all fixed in the same day: the startup `save-blocked`
dialog was abandoned by an automatic `ScenePatch -> SceneLogin` transition (critical
dialogs now re-queue up to three attempts), self-test F10 could advance while a
native dialog was open (guard now includes `ApUiHost.HasOpenDialog`), the self-test
fatal dialog re-appeared across `SceneLogin -> SceneLobby -> SceneLogin` because
every abandoned dialog was re-queued (only `Persistent` critical dialogs re-queue;
self-test events are non-persistent), and two `Il2CppInterop` warnings for private
`EnqueueDialog`/`DequeueDialog` signatures (`[HideFromIl2Cpp]`).

A follow-up run showed the fatal dialog could still leave the overlay hidden: neither
the `ShowDialogOKAsync` Promise nor the `ShowDialogOK` callback reliably reached C#,
so `_activeDialog` stayed set and F10 was blocked. The JS path now acquires
`Window/DialogBox` directly, resets `windowResult`, shows the window and polls
`UIUtil.FindWindow(DialogBox)` every 100 ms; when the window is gone it reports
`windowResult` (OK defaults true, Yes/No defaults false). C# also checks
`FindWindow("DialogBox")` after one second as a safety net. A 0.5 s cooldown lets the
game recycle the window before the next dialog. Added Info logs for native dialog
shown/result, blocking-state changes and overlay visibility. The user validated the
closure recovery on both the title screen and the lobby: the chip returned and F10
resumed for the victory (10) and adoption (12) dialogs.

The user also confirmed the rest of the #88 surface: the location toast with
`UI/ShowLocationToasts=true`, the chip hiding while the in-run dot remains during an
individual Breed run, the chip returning in the lobby, and resolution/`UI/Scale`/
`UI/Anchor` changes reflowing without breaking the overlay. The issue is fully
runtime-validated; the remaining UI inputs belong to #72 (events), #89 (settings/
input isolation) and #90 (adoption).

Self-test steps 1/4/5 are expected to be visually quiet: step 1 only changes the chip
to `AP: connecting...`, step 4 is the replay item (never toasted), and step 5 needs
`UI/ShowLocationToasts=true` (it was `false`).

The fixed Release was copied for a re-test. Known limits: #72 has not landed, so the
chip shows idle/config data; #89 owns the settings screen and input isolation; DLC
and identity dialogs have no caller yet; a scene unload still abandons an open dialog
without invoking its callback, but now re-queues only the critical ones.

Reference: [`docs/reference/88-ui-and-messaging.md`](docs/reference/88-ui-and-messaging.md).

---

## 2026-11-26 — Issue #88: one UI consumer on the existing event bus

### Decision: the UI is a consumer of #70's bus, not a second bridge/queue

The runtime host already drains `ApEventBus` on the Unity thread with a bounded
budget. Giving the UI its own bus, or letting it read the AP session directly, would
create two orderings and a second place where game state can be touched off-thread.
`ApRuntimeHost.HandleApEvent` therefore forwards each already-drained event to
`ApUiHost.HandleEvent`; `ApUiEvents` owns the display state and a small notice queue
for batching/dialog serialization. Producers only publish events. The public
`ApUiEvents.Show*` methods exist for the few cases that need a dialog without a
feature event (DLC, identity mismatch, generic info/decision, victory, adoption,
zone lock).

### Decision: reuse the #70 JS install; the UI bridge is only two host methods

`UI/ApJsBridge.cs` in the original issue wording would have been a second per-`JsEnv`
runtime with its own `Eval<string>` plumbing. #70 already installs exactly that, so
`UI/ApUiBridge.cs` calls `ApJsBridge.TryRequest("ui.toast"/"ui.dialog")` and the
game-override code stays in the external `js/bbee_runtime.js` (project rule: no
inline JavaScript in C#). The runtime version was bumped to **2** because a plugin
reload reuses `globalThis.__bbee_ap`; keeping version 1 would have reused the old
`handle()` closure without the new methods. `ApUiBridgeResult.DialogResult` resolves
asynchronous dialogs; `ApJsBridgeResult.DialogResult` is a fallback because the
runtime bridge type is already proven visible to Puerts, while a new injected type
is not.

### Decision: display-only canvas plus native dialogs, never a custom modal

The validated POC pattern is preserved: runtime uGUI on a `DontDestroyOnLoad`
`ScreenSpaceOverlay` canvas at `sortingOrder=30000`, the game's reference resolution,
the game's TMP font, and a real 1x1 white sprite/material because a null-sprite
`Image` does not render in this build. There is no `GraphicRaycaster`, no raycast
target and no second `EventSystem`, so the game's Rewired/input-group stack is
untouched. Decisions use the native `DialogBox` (gamepad-navigable and input-modal)
instead of a custom interactive panel; the overlay hides itself while a known
blocking window is on top so the topmost custom canvas can never cover the dialog.
The blocking probe uses window names, not `UIWindowConfig.FullScreen`/`Penetrate`,
because the title, save select and lobby are full-screen but must keep the chip.

### Decision: the live stream needs an explicit replay signal

The UI must not toast the `index: 0` replay or adoption. The event contract therefore
makes `replay:true` authoritative on `ItemReceived`, and `ApUiEvents.SetReplay` is an
additional gate for the #74 item applier. A `total` field, when present, sets the
counter instead of incrementing so a reconnect replay cannot double-count. Item and
location notices are grouped into consecutive batches; routine toasts drop before
forced ones when `UI/MaxQueuedEvents` is full. Adoption is one summary dialog, not a
toast per replayed item.

### Decision: an adoption prompt is wired now, but #88 never adopts the save

`ApSaveIsolation.Foreign` is a real boot state (#71), so the UI can ask for consent
with the native Yes/No dialog. The callback deliberately does **not** call
`ApSaveIsolation.AcceptForeignNamespace()`: accepting in #88 must not let later item
or check code touch a foreign save before #90 rebuilds its ledger. The prompt is
acknowledged for the session with a toast; there is no persistent consent flag and
no sidecar change. The actual ledger rebuild, one-shot-effect suppression, sidecar
acceptance and import fingerprints remain #90. If the player declines, AP state
stays unapplied and the prompt is not repeated for the session.

### Decision: the diagnostics self-test is opt-in

Before #72 there is no AP connection, so chip/F1 can be validated but item/location/
trap/DeathLink toasts and native dialogs cannot. `Diagnostics/UiSelfTest` (default
off) adds an F10 key that publishes synthetic bus events, including a replay item
that must not toast. It never touches the session, save or game. This keeps the
production surface testable without adding demo data to normal play.

### Verification and limits

Debug and Release builds are 0 warnings / 0 errors; `bbee_runtime.js` passes
`node --check`; `ui_strings.json` parses.

The first runtime pass (2026-11-26, `LogOutput.log`) proved the UI stack: `ui strings
loaded count=64`, `ApUiBridgeResult` registered, `js install env=0 version=2 …
bridge=yes`, `overlay built sort=30000 refRes=2560x1440`, `UI surface available`, F1
and F10 registered, and self-test steps 1–12 executed. No plugin exception or
toast/dialog failure appeared. The chip showed `AP: blocked` because the config was
`enabled=True seed=<unset>` (`[AP:Save] BLOCKED: configured seed is unusable
(missing)`), which is the #71 namespace guard, not a UI defect; `UI/ShowLocationToasts`
was `false`, so self-test step 5 correctly produced no location toast.

The pass exposed four issues, all fixed in the same day: the startup `save-blocked`
dialog was abandoned by an automatic `ScenePatch -> SceneLogin` transition (critical
dialogs now re-queue up to three attempts), self-test F10 could advance while a
native dialog was open (guard now includes `ApUiHost.HasOpenDialog`), the self-test
fatal dialog re-appeared across `SceneLogin -> SceneLobby -> SceneLogin` because
every abandoned dialog was re-queued (only `Persistent` critical dialogs re-queue;
self-test events are non-persistent), and two `Il2CppInterop` warnings for private
`EnqueueDialog`/`DequeueDialog` signatures (`[HideFromIl2Cpp]`).

A follow-up run showed the fatal dialog could still leave the overlay hidden: neither
the `ShowDialogOKAsync` Promise nor the `ShowDialogOK` callback reliably reached C#,
so `_activeDialog` stayed set and F10 was blocked. The JS path now acquires
`Window/DialogBox` directly, resets `windowResult`, shows the window and polls
`UIUtil.FindWindow(DialogBox)` every 100 ms; when the window is gone it reports
`windowResult` (OK defaults true, Yes/No defaults false). C# also checks
`FindWindow("DialogBox")` after one second as a safety net. A 0.5 s cooldown lets the
game recycle the window before the next dialog. Added Info logs for native dialog
shown/result, blocking-state changes and overlay visibility. The user validated the
closure recovery on both the title screen and the lobby: the chip returned and F10
resumed for the victory (10) and adoption (12) dialogs.

The user also confirmed the rest of the #88 surface: the location toast with
`UI/ShowLocationToasts=true`, the chip hiding while the in-run dot remains during an
individual Breed run, the chip returning in the lobby, and resolution/`UI/Scale`/
`UI/Anchor` changes reflowing without breaking the overlay. The issue is fully
runtime-validated; the remaining UI inputs belong to #72 (events), #89 (settings/
input isolation) and #90 (adoption).

Self-test steps 1/4/5 are expected to be visually quiet: step 1 only changes the chip
to `AP: connecting...`, step 4 is the replay item (never toasted), and step 5 needs
`UI/ShowLocationToasts=true` (it was `false`).

The fixed Release was copied for a re-test. Known limits: #72 has not landed, so the
chip shows idle/config data; #89 owns the settings screen and input isolation; DLC
and identity dialogs have no caller yet; a scene unload still abandons an open dialog
without invoking its callback, but now re-queues only the critical ones.

Reference: [`docs/reference/88-ui-and-messaging.md`](docs/reference/88-ui-and-messaging.md).

---

## 2026-11-26 — English-only mod UI

### Decision: no Chinese table, no language switcher

The mod UI is English-only by scope. The `chs` table in `ui_strings.json` was an
unvalidated partial translation that added a font/glyph check, two string sets and a
language lookup the project does not support; it is removed together with the
`UI.Language` config entry. `ApUiStrings` (#88) will always load the `en` table.
Game-provided names (characters, items, resources) still come from the game's own
localization, so they can appear in Chinese on a `chs` client; that is game content, not
mod UI text. This supersedes the discovery-14 decision that keyed the table by
`LocalizationManager.Instance.Language`.

---

## 2026-11-26 — Issue #70: one runtime seam, one gate, one event stream

### Decision: install from the frame pump, not from `Plugin.Load` or a timer

`Plugin.Load` runs before the game creates any `JsEnv`, so the only correct install
trigger is `GameGlobal.IsReady` observed from `ApRuntimeHost.Update`. Polling the
readiness flag each frame with a 500 ms retry (not a fixed delay) makes the install
land before the save-select screen is interactive on a normal launch, while still
surviving a late env. The install log carries both the `Eval` time and the elapsed
time since host `Awake`, because "before the save loaded" is the acceptance property,
not a wall-clock target. A missed load is detected by
`TsDataSaveManager.loaded == true` with zero observed loads and surfaced as
`lateInstall`; the #72 applier must adopt, never guess `isNew`.

### Decision: JS owns `LoadData`/`UnloadData`, C# owns the gate

The lifecycle is a JS prototype seam (`TsDataSaveManager` is a TypeScript module with
no C# counterpart), and the multi-env problem means a wrapper must be installed in
every isolate. Keeping that code in `js/bbee_runtime.js` also honours the repository
rule that no game-override JS is inline in C#. The C# side stays the authority for
the per-battle gate because `BattleJsClass` is a C# string on every battle and exists
even before/without JS. The two gates have different scopes: exact
`GamePlay/Battle/BattleBreed` for a room, `BattleBreedRun.SilentInstance` (with Co-op
and Team excluded) for the run window that starts before the first battle. A 1 Hz
poll is the fallback, not the primary signal, so a missed wrapper cannot silently
disable feature logic for long.

### Decision: the JS bridge is request/response with an ordered outbox, not direct calls

`Eval<object>` is known to fail in this Puerts build, so every request is an
`Eval<string>` returning JSON. The injected `ApJsBridgeResult` static type is the
fast JS→C# channel, but it is treated as an optimization: every event is also
appended to a per-env outbox drained by `events.drain`. That keeps ordering and makes
a missing/invisible injected type a latency problem (one tick) instead of a
correctness problem. The injected type is still registered with `ClassInjector` as
required; whether Puerts resolves injected statics needs a live check.

### Decision: events are queued, never executed, by producers

The item client and socket workers will publish from background threads. `ApEventBus`
therefore only enqueues; `Drain` runs on the Unity thread with a 64-event budget and
refuses off-thread calls with an error. This is the same guarantee the item applier
(#72) and DeathLink (#82) depend on, and the reason the bus is a standalone type
instead of a callback list.

### Decision: the watcher base is narrow on purpose

#73+ all need the same four mechanics (install once, baseline/adopt, poll fallback,
dedupe), but they differ too much to share a state machine. `WatcherBase` provides
only those mechanics plus the save-reset hooks, and `ApWatchers` owns registration and
the 1 Hz tick. A failed install is explicit (`InstallFailed`) and requires
`RetryInstall`, so a watcher never half-installs silently.

### First runtime evidence corrected two assumptions

The first launch (2026-11-26) installed the runtime in `SceneEntry` at 3268 ms, before
`SceneLogin`, and the Breed gate already reported `True` for an individual
`SceneFight` run and `False` for a non-Breed one. It also showed two wrong assumptions:

1. **A plain managed class cannot be injected.** `ClassInjector` failed with
   `ArgumentException: Class System.Object does not inherit from a class registered
   in il2cpp`. Injected types must derive from an IL2CPP-backed type;
   `ApJsBridgeResult` now derives from `Il2CppSystem.Object`. This is why the static
   bridge requires a runtime test and cannot be treated as pure C# plumbing.
2. **A fallback that is only woken by the primary channel is not a fallback.** The
   JS outbox was populated (`SaveLoaded`) while the bridge was unavailable, but C#
   only drained on `Push`, so `saveLoaded` stayed `False` for the whole session. The
   bridge now drains `events.drain` on a 1 Hz timer regardless of the injected type;
   the fast channel is an optimization, not a dependency.

The install log now includes `bridge=yes|no` to distinguish the two paths.

The second run (2026-11-26) validated the fixes: `C# result bridge registered
(ApJsBridgeResult)`, `js install … bridge=yes` at 3205 ms in `SceneEntry` (before
`SceneLogin`), `save loaded isNew=False slot=1` immediately after the login archive
load, F1 `saveLoaded=True jsReady=True jsEnvs=1/1`, and `breed=True` in an individual
`SceneFight` run / `False` in the lobby and a non-Breed fight. No second install was
attempted across scene changes. The injected bridge works, so the 1 Hz outbox drain
remains the safety net rather than the normal path.

---

## 2026-11-26 — Issue #71: the namespace is a boot contract, not a folder toggle

### Decision: patch both account-path statics, and keep the rewrite a no-op unless armed

The save tree has exactly one choke point, but it is two methods: `TryGet` resolves
every absent save key, while `TryMake` is the variant that materializes `PlayerData`
and `Save/CloudData` at boot. Patching only `TryGet` would leave the active archive in
vanilla, so both prefixes are installed unconditionally at `Plugin.Load` and the
relative-key rewrite decides per call. Installing them even when AP mode is off costs
nothing and means a config path edit cannot produce a half-patched launch; the prefix
returns the key unchanged unless a safe seed armed the namespace. A rewrite exception
is swallowed to the original key because save IO must never fail because of a mod bug.

### Decision: invalid seed means no rewrite, not a fallback namespace

`ApSavePaths.Configure` is the second validation (after `ApMode`), and it is the only
place that builds the prefix. With a missing or unsafe seed there is no prefix at all,
so the acceptance rule "no path rewrite, no AP save" is structural: the game keeps
using vanilla paths and the mod enters `Blocked`. Redirecting to `Ap/blocked/` would
create a tree the player never asked for and violate discovery 06's "never fall back
to vanilla or a shared Ap/". The blocking dialog belongs to #88; #71 owns the state
and `BlockingMessage` so no caller can silently proceed.

### Decision: `ap-session.json` is provenance only, and slot detection is not `Save/*`

The sidecar records which room/slot a seed folder was used with; it never becomes the
progress authority (the in-save `bbee_ap` ledger from #17 does). Two details came out
of the save model and drive the state machine: `Save/CloudData` is a boot file, not a
save slot, and slot files are `1`..`10` (plus the `.bak` fallback). Checking `Save/*`
literally would mark every fresh namespace foreign because the game creates
`CloudData` before the mod bootstraps. The foreign case is therefore specifically
"slot files without a sidecar"; a newer schema or a seed mismatch is `Blocked` so the
existing file is never overwritten.

### Decision: the last-known-good copy is taken at bootstrap, before the first write

The save format has no version field, and the game treats an undecodable file as a new
save after `ValidateArchive` had its chance. Waiting for "the first save after the
update" would need a save-completion hook from #74 and could race the write. The
bootstrap already knows the account root and runs before the login screen, so it
compares the sidecar's `gameVersion` with `AssetManager.FullVersion` and snapshots
`Save/` + `PlayerData` + the sidecar into `LastKnownGood/<utc>/`. A failed copy leaves
the sidecar version untouched so the next launch retries; a version change is a
warning, not a blocker.

### Decision: per-slot import fingerprints wait for #90

Discovery 06 §4.6 suggested a per-slot fingerprint to catch a save imported into an
existing namespace. A fingerprint is only meaningful if it is recorded at the game's
save-completion edge; otherwise every legitimate autosave would look imported. That
edge belongs to the ledger/save-ordering work (#74/#90), so #71 implements the
sidecar-less foreign case and leaves the fingerprint map to adoption. This is recorded
as a known limit rather than guessed from timestamps.

### Verification

`dotnet build -c Debug` and `-c Release` both succeed with 0 warnings/0 errors. The
packaging check now also rejects a copied `NOAH.*.dll` interop assembly.

Runtime validation on 2026-11-26 (`LogOutput-test*-apsave.log`) confirmed the main
contract:

* seed `test71` created `Ap/test71/Save/1`, `Backup/1`, `Save/Backup/1`,
  `PlayerData` and `ap-session.json`; seed `test71b` (and `test`) stayed independent;
* the vanilla `Save/1`, `Backup/1` and `Save/Backup/1` kept their pre-test timestamps;
* deleting `ap-session.json` while keeping `Save/1` produced `save=Foreign` and no
  sidecar overwrite;
* `schemaVersion: 99` produced `save=Blocked` and left the file untouched;
* editing `gameVersion` to `0.0.0` created
  `LastKnownGood/20261126T082400Z/{Save/1,PlayerData,ap-session.json}` and updated the
  sidecar to `1.1.2.147452.0`;
* an empty seed produced `save=Blocked apDir=<unset>` with no AP rewrite.

Not covered yet: connected-seed mismatch (the gate is `ValidateConnectedSeed`; it is
wired when #72 lands), corrupt-slot repair, and an explicit AP-off baseline launch. The
missing-seed launches did exercise the no-rewrite path and wrote vanilla
`PlayerData`/`CloudData`, which is the documented behavior for that state.

Deliverable: [`docs/reference/71-save-isolation.md`](docs/reference/71-save-isolation.md).

---

## 2026-11-25 — Issue #69: the foundation is a boot-time contract, not a feature

### Decision: `ApMode` is snapshotted before the game can resolve account paths

The game loads `PlayerData`/`Save/CloudData` inside `TsConfigDataManager.Start`, so any
later decision to redirect saves is too late and risks writing into the vanilla tree.
`Plugin.Load` therefore reads the BepInEx config, validates the seed as a single safe
path segment and stores an immutable `ApMode` snapshot. This issue deliberately does
**not** install the `TryGetAccountWritablePath` hooks; it only makes the decision
available to #71. Keeping the snapshot separate from the live `ConfigFile` also means a
runtime config reload cannot silently change the namespace of a loaded save.

The seed whitelist is stricter than the discovery wording: letters, digits, `-`, `_`
and `.`, plus a Windows reserved-name check and no trailing dot. The game ships a
Windows build, so accepting `CON` or a name with `\` would create a path that works on
Linux/Wine and fails on Windows. An invalid seed is logged as an error and
`ApMode.IsArmed` stays false; #71 turns that into the blocking screen.

### Decision: the AP client's own Newtonsoft.Json is packaged, not upgraded to 13

`Archipelago.MultiClient.Net` 6.7.1 has no NuGet dependency edge; it ships
`Archipelago.MultiClient.Net.dll` and `Newtonsoft.Json.dll` 11.0.0.0 in `lib/net6.0`.
Adding an explicit `Newtonsoft.Json` 13 package would replace the assembly the client
was compiled against. The validated runtime loaded the game's IL2CPP 13.0.0.0 interop
copy alongside the plugin's 11.0.0.0, so the foundation keeps the package's bundled
copy and sets `CopyLocalLockFileAssemblies` (the BepInEx library project otherwise does
not copy runtime package assets). A post-build target asserts both DLLs exist, so a
future SDK/package change fails the build instead of producing a plugin that dies at
login.

### Decision: embedded JSON, external JS

`traps.json` and `ui_strings.json` are data: they are embedded defaults with an optional
override under `BepInEx/config/BbEeArchipelagoMod/`. Game-override JavaScript is the
opposite: it must be visible, editable and diffable next to the DLL. `ApJsLoader` reads
`js/**/*.js` from disk and `Require()` logs and throws when a feature file is missing;
`foundation.js` is the minimal external marker that proves the path. This is the project
rule that prevents "fix it in C#" drift when a game patch changes a JS seam.

### Decision: the F1 fallback is replaceable, and guards are permissive until wired

F1 is a real hotkey service, not a UI: it logs the resolved versions, mode/seed, scene,
JS count and probe states. #88 replaces the `core.diagnostics` registration with the
read-only details panel. Scene/mode guards are registered as probes by #70
(`BreedRun`, `TitleScreen`, `GameReady`, `ModalUi`); an unset probe passes, a throwing
probe blocks and is rate-limited. This makes the foundation testable before the game
hooks exist without turning a missing probe into an unexplained dead key.

### Verification

`dotnet build -c Debug` and `-c Release` both succeed with 0 warnings / 0 errors. The
output contains the plugin DLL, the AP client DLL, Newtonsoft.Json, and `js/`; the
post-build target also proves no `Assembly-CSharp`/Unity interop assembly was copied.
`traps.json` and `ui_strings.json` parse as JSON, and both embedded resource names are
present in the assembly.

### Runtime finding: an unset negative guard swallowed F1

The first launch proved the host and config path but F1 produced no `[AP:Diag]` line.
The cause was the guard semantics, not input: `ApGuards.IsModalUiActive` used the
"unset probe is permissive" helper, which returned `true`, so `NotBlockedByModal()`
returned `false` and the hotkey was filtered before its action. The fix makes positive
state getters report `false` when unset and builds negative guards (`NotInBreedRun`,
`NotBlockedByModal`) on top of that. The host root is now also explicitly
`DontDestroyOnLoad`-ed from `Plugin.Load`, matching the validated POC pattern, so a
scene change cannot destroy the `Update` pump.

The second launch validated the fix: `[AP:Diag] summary reason=hotkey ... scene=SceneLogin`
appeared after pressing F1, and the startup block logged the external `foundation.js`
path, size and SHA-256. Issue #69 is runtime-validated.

Deliverable: [`docs/reference/69-plugin-foundation.md`](docs/reference/69-plugin-foundation.md).

---

## 2026-11-25 — Mod implementation plan: epic #68 and the `Ap/<seed>` namespace

### Decision: split the C# runtime into atomic deliverables, not one mega-issue

The discovery phase produced a complete design but no production runtime. A single "implement
the mod" issue would hide the dependency chain and make partial progress unverifiable. The
epic therefore follows the actual seams: foundation/runtime, save isolation, client, `slot_data`
contract, item ledger, each item family, each location watcher, each game feature, UX, adoption
and acceptance. The order is dependency-driven: nothing can apply items before the ledger, and
nothing can check locations before the client and watcher framework. The Python AP world remains
epic #66 / #50–#65; the mod consumes its `slot_data` but does not duplicate world work.

### Decision: `Ap/<seed>/`, and the seed must exist at boot

The owner asked for one folder per seed rather than a single `Ap/`. That is stronger isolation:
two seeds cannot share slots, `ActiveArchive`, backups or a sidecar, and "back up this seed" is
one directory copy. The constraint is timing: the game resolves `PlayerData` and save paths at
`TsConfigDataManager.Start`, before login, while the authoritative seed only arrives in the
`Connected` packet. The seed therefore has to be an explicit persisted connection setting, read
at `Plugin.Load` and validated against `Connected.seed`; a missing/invalid seed refuses AP mode
instead of falling back to vanilla or a shared tree. The in-game settings screen (#89) is the
supported editor, and a seed change requires a restart. Discovery 06 was updated to match.

### Decision: keep adoption and location watching separate from the item applier

The item ledger (#74) is a transport/idempotency core; adoption (#90) is a save-reading and
user-consent flow; the watchers (#81–#84) are game-edge detectors. Merging them would make one
issue own five independent failure modes. The dependency chain is explicit: watchers emit,
client sends, ledger applies, adoption rebuilds. This also keeps the "locations are AP-server
state; only items/traps/filler live in `bbee_ap`" rule visible in the code layout.

### Decision: in-game connection settings are part of V1

The POC validated a pre-menu configuration screen, and the `Ap/<seed>` requirement makes the
seed a boot-time input. Requiring players to hand-edit the BepInEx config would make the first
run fragile and hard to support. The screen is therefore a separate atomic issue (#89), not a
POC extension: it writes the same BepInEx config the client reads, never stores the password,
and cannot rewrite the current save tree mid-session.

### Note: V1 has no difficulty items

The difficulty issue (#87) implements max heat, the shared live preset floor, all three modes
available from the start, Expert as the default and the save-and-exit guards. The 10-copy Heat
Regulator ladder remains V1.1, as does Team Breed (#48) and the tactic-type checks.

Deliverables: epic [#68](https://github.com/Magelon-png/BBEeArchipelagoMod/issues/68) and
issues #69–#91; [`docs/discovery/06-save-isolation.md`](docs/discovery/06-save-isolation.md)
updated for `Ap/<seed>/`.

---

## 2026-11-25 — Issue #44: measured sphere bands through the real AP generator

### Decision: run Archipelago itself, not a hand-written fill model

The issue asked for a simulation of the #38 region graph, and the owner pointed at the
upstream Archipelago repository. A look-alike model would have measured the model's assumptions,
not the generator's real behaviour. The harness therefore installs a *reference* BBEe world into
a pinned Archipelago 0.6.8 checkout and runs `Generate.main` + `Main.main` with `--skip_output`,
then reads `MultiWorld.get_spheres()`. The reference world lives in
`tools/seed_simulation/bbee_world/`; it is not the production apworld, but it is the starting
shape for it and reads the committed catalogs directly.

### Decision: the measured bands replace the design targets, not the graph

The hard assertions all pass: 1,200/1,200 generations, items == locations, `full` reaches every
location with no stranded progression, and `minimal` always reaches the goal. The old *timing*
targets do not: goal sphere 6–8 is reached by only 26% of `full` seeds. The graph/rules are not
the cause; the goal needs 5 placed progression items out of a 360-location pool, and a solo AP
fill has no progression balancing. `forced_max` changes zone 5/6 availability but not the goal
median. The honest response is to publish measured bands (goal p50 11 / p90 16 / p95 18; all
locations p95 26) and keep the graph. Pulling the goal earlier would need early-items/priority
pacing, a separate design decision.

### Discovery: `progression_balancing` is a no-op for a solo slot

`Main.main` only calls `balance_multiworld_progression` when `multiworld.players > 1`, and
`Fill.balance_multiworld_progression` only considers an item when `location.player !=
item.player`. So PB 50 cannot move BBEe's own items inside its own world. In a real multiworld it
can pull BBEe items that landed in other worlds earlier; the simulation is the conservative solo
baseline. This also explains why the measured goal is later than a multiworld player might see.

### Discovery: the catalog's `useful` mind/crystal families must be progression in the world

`CollectionState.collect` only stores items whose classification contains `progression`, and
`fill_restrictive` only protects advancement items. The Progressive Mind Upgrade and the 42 mind
crystals gate their own locations, so `accessibility: full` cannot hold if they stay `useful`.
The reference world classifies them `progression | useful`; the catalog labels do not change.
This is a world contract for the production apworld, not a catalog rewrite.

### Discovery: `can_reach` in entrance rules needs indirect conditions, or the fill is nondeterministic

The first reference world implemented `post_first_run`/`post_clear`/`victory` as regions whose
entrance rules called `state.can_reach(...)`. AP only retries blocked entrances for registered
indirect conditions, so the fill depended on run order and set/object hashing: the same
seed/config produced different spheres on the first and later generations in one process. Moving
the milestones to ordinary event items (`Post First Run`, `Post Clear`, fed by every zone 1 /
zone 4 region) and making victory a completion rule removed all `can_reach` calls from entrance
rules. With `PYTHONHASHSEED=0` (the runner re-execs itself), two invocations now produce a
byte-identical CSV. This is a reusable rule for the production world.

### Discovery: the late tail is wide, not linear

The early spheres are small (sphere 1 = 3; median 3–6 through sphere 7), but a single late
sphere can contain 100+ optional checks once the 42 crystals, 10 mind copies and remaining
characters are in play. The maximum is 32 check spheres at N=17. That is a #24 collection-tail
shape, not an access-rule bug; if it becomes a pacing problem, the fix is fewer crystal/mind
locations or priority placements, not a change to §3.

### Notes on the harness

N=15 excludes Rachel + Naoto (22 potential lines); N=13 excludes all four PC DLC packs. The
`random` starting character is world-drawn from the entitled set, because AP's built-in
`Choice` random would pick an unowned DLC actor. The starting character is a precollected event
(code None) per discovery 37. `trap_percentage=0` + `death_link=false` keeps `full` reachability
(10/10 spot check); no rule references a trap/filler/DeathLink item. The entitlement option is
`include_collab_characters` (formerly `include_special_actors`), because ICEY and The Prisoner
are collab characters, not a generic special bucket.

Not run: multiworld PB/item links, a runtime playtest, the §8.3 mutation suite in AP, and the
production world itself. The AP world implementation is the next deliverable; the reference
world is the shape to reuse. The production breakdown is the epic
[#66](https://github.com/Magelon-png/BBEeArchipelagoMod/issues/66) with atomic issues #50–#65
(skeleton, options, regions, item pool, locations, tests, mutations, difficulty, DLC, UT, docs,
packaging, multiworld, `slot_data`, pacing, CI).

Deliverables: [`tools/seed_simulation/README.md`](tools/seed_simulation/README.md),
[`docs/data/38-seed_simulation.csv`](docs/data/38-seed_simulation.csv), and
[`docs/discovery/38-archipelago-regions.md`](docs/discovery/38-archipelago-regions.md) §5.7.

---

## 2026-11-25 — Issue #16: Co-op Breed verified; Team Breed belongs to V1.1

### Decision: verify Co-op now, defer Team instead of blocking the issue

The issue was blocked on unlocking both Team and Co-op. They are not equivalent to test:
Co-op is local dual-input and only needs two controllers, while Team needs online PvE
matchmaking with a second player/account. Blocking the whole verification on Team would
have left the more accessible half unverified indefinitely. The owner chose to test
Co-op and open a separate V1.1 issue for Team
([#48](https://github.com/Magelon-png/BBEeArchipelagoMod/issues/48)). This is consistent
with V1 shipping only individual Breed: the Co-op check is the strongest evidence the
gate is not silently accepting another run mode, and Team's code path is the same one
(`BattleBreedRunBase.s_instanceBase` shared, own `s_instance` not set).

### Discovery: the gate is exact in Co-op, and the base getter is the only shared signal

The Co-op battle went through `SceneFight.CreateBattleBase` with
`BattleJsClass == "GamePlay/Battle/BattleCoopBreed"` (hero `100301`, stage
`Stage01/2111079`), so the recommended gate is `false`. For the whole run
`BattleBreedRun.SilentInstance` stayed `null` while
`BattleBreedRunBase.SilentInstance` was present and reported `modeId=2` (`Master`).
The run-scope object already existed in the lobby before the battle, exactly like the
individual timeline. Quitting the Co-op run cleared both getters, and the following
individual run then reported `breed=true`, `coop=false` and
`CreateBattleBase class=GamePlay/Battle/BattleBreed`: no Co-op signal leaked into the
individual run. That closes both the `BattleJsClass` and the run-scope halves of the
issue for Co-op.

`DungeonUtil.GetSelfPlayerDungeon()` returned the Co-op dungeon (`STBreedDungeon`) in
and before the battle, which confirms it is a mode-agnostic "any dungeon" helper and
must not be used as a Breed discriminator.

### Discovery: the Team/Co-op buttons have their own quest gate

Both buttons are hidden by
`QuestUtil.CheckExlcudeByAssignQuest("Open_PveTeamMatch")`. The live
`Xlsx.GameFuncExclude` row requires quest `6` to reach state `4` (`Reward`) on
platforms `1` and `2`. The tested save already had quest 6 at `Reward` (12 finished
quests), so the Co-op button was visible without any bypass; the probe's F6 patch was
therefore not needed. This detail matters for future test instructions and for
misdiagnosing "the mode is not unlocked" as a bug: it is a quest-6 campaign gate, not a
platform/DLC gate.

### Note: the probe was throwaway and the save was vanilla

Per the owner's decision the probe (`BbEeBreedProbe`) stays outside the repository. It
was installed as a DLL, ran on a **disposable vanilla save slot** (no `Ap/` namespace,
no save-isolation patch, no probe writes), and was removed from `BepInEx/plugins` after
the session. It logged `SceneFight` postfixes plus a `JsEnv.jsEnvs` poll and a dedicated
log file; the shape is reproducible from discovery 02 §7.1. One probe bug is worth
recording: `csharp` is not a global inside the JS environment — modules resolve it with
`require("csharp")`, so a probe that reads `csharp.NOAH.Criteria` directly reports
`ERR:csharp is not defined`.

Deliverable: [`docs/discovery/02-breed-mode-detection.md`](docs/discovery/02-breed-mode-detection.md)
§7.1 (Co-op, verified) and §7.2 (Team, static-only; #48).

---

## 2026-11-25 — Issue #37: the tracker is Universal Tracker; a datapackage-only tracker cannot see logic

### Decision: support UT, do not build a second tracker

The issue describes a "YAML-less universal tracker" that derives the item/location universe from
the server datapackage. That is enough for a checklist, but not for a tracker: the server sends
names, ids, `checked ∪ missing` locations, items and hints, and never sends rules, regions or
spheres. The only way to know what is reachable is to run the world's logic locally, which is
exactly what **Universal Tracker** does. The owner clarified that the Universal Tracker is the
Archipelago client feature, so the tracker UI is UT's own window, not the mod's #14 overlay.

The mod is C#/BepInEx and UT is a Python `CommonClient` application; embedding UT or spawning it
from the plugin is not a sane V1 design. The player runs UT next to the game, connected to the same
server/slot with the `Tracker` tag (the server then rejects `LocationChecks`, so UT is read-only).
The mod remains the only writer. This keeps the read model (UT) and the write model (#17 ledger)
separate and avoids a second logic engine that would drift from the world.

### Decision: "YAML-less" is `ut_can_gen_without_yaml`, not a mod setting

UT normally needs the player's YAML to reconstruct the options. Its explicit-support mode writes an
empty YAML, sets `multiworld.re_gen_passthrough = {game: slot_data}` and lets the world's
`generate_early` restore every logic-affecting option and random result. So the AP world is still
required — logic is code — but the player's YAML is eliminated. Seeds and slots work by
regeneration; **world versions do not**: the installed apworld must match the server's datapackage,
and UT only warns on a checksum mismatch. That is the honest limit of "universal".

The world must publish every logic-affecting choice: `accessibility`, `difficulty_model`,
`include_collab_characters`, `dlc_owned`, the starting character, the entitled actors, and the
schema/world/catalog versions. The numeric `item_ids`/`location_ids` maps stay for the mod; UT uses
the AP names from the world's datapackage and ignores the keys.

### Discovery: the starting character must be a precollected event, not a coded item

This is the BBEe-specific trap. The starting character is `slot_data.starting_character`, not an
item (#23). The world precollects it for logic, but UT's regeneration **drops every coded
precollect** and keeps only `code is None` items, because coded precollects are supposed to arrive
in the server's `start_inventory`. If the starting character were precollected as a normal item, UT
would lose it, own no character, and show `Zone 1` out of logic.

The portable shape is `Item(name, ItemClassification.progression, None, player)` +
`push_precollected`. The event is collected by `CollectionState` on both the real and UT sides,
`Main.py` filters it out of the server's `start_inventory` (only `int` codes are sent), and the mod
still grants the character from `slot_data`. Source-verified in `TrackerCore.py`,
`BaseClasses.py` and `Main.py`; not yet run live.

### Decision: `forced_max` is the UT-supported difficulty model

The `native_heat` Master/Expert proxies are game state ("after any run", "after any clear"). UT's
`CollectionState` only knows items and missing locations, so it cannot observe them; zones 5/6
would be under- or over-reported. `forced_max` (#20) makes both modes available from the start, so
the rules are deterministic and UT tracks zones 5/6 correctly. V1 supports `forced_max`;
`native_heat` remains a documented gap (and a possible future deferred-event design).

### Decision: drift detection belongs in the world tests and the mod, not only UT

UT fails loudly on an unknown **item** id (it cannot `create_item` it) and only warns on a
checksum mismatch; it is **silent** on an unknown location because it only iterates the locations
its own world created. The world's generation tests must assert name uniqueness and table
completeness; the mod must compare `Connected.checked ∪ missing` against `slot_data.location_ids`
and its registered watchers on connect. Unknown items are recorded in the ledger's `unmappedItems`
and the cursor advances: this is a mapping failure, not the game-mutation failure #17's "stop
before the item" rule covers. A later mod version can apply the recorded ids.

### Not verified

No BBEe apworld exists yet, so there was no seed to track. The event-precollect behavior, the UT
`v0.3.8` (AP `0.6.9` branch) against an AP `0.6.8` server, `forced_max` vs `native_heat`,
`accessibility: full` vs `minimal`, the `YamllessHook` on N=17/15/13, the 360-location tab with
`custom_ut_sort`, and the mod-side drift banner are all source-verified only. The full acceptance
list is in discovery 37 §9/§10.

Deliverable: [`docs/discovery/37-universal-tracker.md`](docs/discovery/37-universal-tracker.md).

---

## 2026-11-25 — Issue #20: difficulty is two axes; hard-locking Expert breaks the #38 goal

### Decision: the “difficulty training” ladder is the heat level, not the mode

The game has two independent difficulty axes, and the issue text treats them as one. The **mode**
(`EBreedDungeonMode`: Normal/Master/Expert) selects the dungeon row and therefore `maxPhase`
(4/5/6). The **heat** axis is the save-level training level (`heatRecord.currentLevel`,
`HeatLevelConf` 11 rows → `0..10`), the per-mode punish/effect selection
(`HeatConf`/`HeatPunishConf`/`HeatEffectConf`) and the Expert buffs. Normal does not use heat; it
uses Assist levels. “Lock the difficulty training to the maximum” therefore means
`currentLevel = MaxLevel` plus a max punish selection, not just adding Expert to `availableMode`.

The maximum must be built from the model, not from the request. `HandleApiBreedDungeonEnter.post`
**overwrites** the client's heat maps from `ModelPlayer.GetHeatSelectRecord()`,
`GetHeatEffectRecord()` and `GetExpertStatus()`; `BreedDungeonEnter` then computes
`baseInfo.heat` in `initHeatInfo`. Patching `BuildReqEnter` alone is therefore a trap. Use
`SetHeatLevelAndEffectRecord` (it validates `unlockLevel` and `sanMin`) and rehydrate
`DB.Heat.*` so the UI matches.

### Decision: V1 `forced_max` is a soft maximum, because a clear is at the mode's final phase

This is the overlap with #38 and the reason the obvious “force Expert” design is rejected for V1.
A clear is a winning quit plus a finished final phase. `BattleBreedRun.FinishPhase` quits with
`WinQuit` on Normal/Master and `Phase6FinalQuit` on Expert at `maxPhase`. A Normal clear is zone 4;
an Expert clear is zone 6. #38's goal is equivalent to `3 characters + Zone 2/3/4 Access` **only
while clears are played on Normal**. Hard-locking Expert would move every clear to zone 6, require
`Zone 5/6 Access`, and invalidate the `minimal` guarantee and the sphere bands.

V1 therefore locks the **heat** (training level + selection, read-only `HeatMenu`) and
**defaults** the mode to Expert but keeps Normal/Master/Expert available. `forced_max` in #38 means
“Master/Expert are available from the start”, not “Expert is forced”. A separate
`lock_mode: expert` option is documented with the required #38 amendment; it is not V1.

### Decision: no difficulty items in the frozen V1 pool; the ladder is V1.1

The V1 pool is 241 definitions / 360 placed copies and the #38 graph is stable. Adding difficulty
items now would force a trap/filler rebalance and a world change for a feature that is not needed
for the goal. The discovery therefore specifies the ladder but defers it:

* one `bbee_item_heat_regulator` definition, **10 copies**, id `6207001` (reserved range),
  `useful`;
* copy *n* caps heat at `max(0, cap − cap/10·n)`; 0 = max, 10 = heat 0 but still Expert (6 phases);
* a deterministic cap-fill over `HeatPunishConf.san` with a data-driven priority; comfort effects
  follow `sanMin <= heat`; only already-unlocked Expert buffs are enabled;
* enabling it replaces 10 trap copies (61→51), so the pool stays 360 and dynamic N becomes
  `T + F = 14N − 132 + E`.

The ladder is deliberately **not** a location gate. If the owner wants difficulty to gate the
goal, that is the `mode_ladder`/`locked_expert` design with `Normal Mode`/`Master Mode` items and a
#38 goal change; it should not be mixed silently into V1.

### Notes: UI and records

The read-only heat menu is a supported vanilla path
(`HeatMenu.InitHeatMenuReadonlyManual`; `readonlyMode`, only back bound, no save/switch). For a soft
mode lock, the pedestal flow must show the native `HeatChooseDifficulty` first and then the
read-only heat panel; the vanilla `OpenHeat_Standalone` opens the editable menu directly. Changes
apply at the next `BreedDungeonEnter`; a live run keeps its baked heat and cannot be “comforted”
by an item received mid-run. Max heat raises `actorMaxHeat`/`modeMaxHeat`, satisfies high-heat
tasks, unlocks 3B/Expert and may grant `HeatRewardConf` resources; those are game-side, not AP
checks, but the rewards need an audit against the analyzer firewall.

No runtime POC was run. The exact `levelMaxSanMap`/`san` values, the read-only solo flow, a
max-heat run, a mid-run receipt, an Expert clear and the heat-reward audit are the implementation
acceptance list in discovery 20 §9. The next step is the implementation issue.

### POC: test the lock before building the production applier

A throwaway `BbEeDifficultyLockPoc` was built outside the repo (`/tmp/opencode/BbEeDifficultyLockPoc`,
not committed). It exists because the design has runtime assumptions that static analysis cannot
settle: the native heat screen/open flow, the heat save guard, and the tutorial/lobby seams. The
first iterations exposed two concrete UI facts: the vanilla `IModeSelect` is disabled unless
`HeatUtil.ModeOpen(Normal)` is true, and the read-only `HeatMenu` leaves the detail/adjust action
unbound. The POC therefore force-enables the pedestal and opens the editable `HeatMenu.InitHeat`
screen directly.

**Owner feedback (2026-11-25):** Normal and Master are complete from the start; Master starts at
a 50-heat floor. Regulators are **shared across modes**: the first five lower Expert toward 50,
further copies lower both Expert and Master (6 copies → Master floor 40). Only the remaining
floor is a lower bound; the player may **redistribute** options or make the run harder (for
example add enemy HP) as long as the Expert total is at least the floor preset (up to the game
maximum). Master stays within its shared floor..50. Totals below the preset are rejected. This is
the key difference from the first guard, which rejected every edit and broke the "choose the
composition" requirement. The Save and exit handler now validates the current menu data **before**
closing: an invalid heat keeps the menu open and queues `Minimum heat required: X`; a locked mode
(F7/F8) queues `Mode not unlocked: <mode>` and also keeps it open. A valid total closes and
persists. F1/F2/F3 reinitialize an already-open heat menu, so Expert is reachable after Master.
This fixed the accidental Normal fallback by defaulting the selected mode to Expert on each
login/new save instead of inheriting `baseInfo.currentMode`.

A later test exposed one more mode-save bug: after F2 (Master) the player switched the open menu
back to the Expert tab and saved; the Expert heat data was accepted, but the save wrappers called
`applyAll`, which reset `DB.Heat.CurBattleMode` to the stale selected mode (Master) before
`HeatMenu.OnBackClick` read it. The final mode therefore became Master and the Expert screen
appeared "not saved". While the heat menu is open, `applyAll` now preserves the menu's DB mode for
no-desired-mode calls (the explicit `SwitchBattleModeStatus` still sets the final mode). This is
the expected behavior: F2 → Expert tab → Save should close and reopen in Expert.

The POC also implements the discovery 04 tutorial skip (`GuideNewbie=1`, `NewbieTutorial=true`,
`FinishNewbieTutorial` check) and the discovery 19 §4.7 0-run lobby unlock (quests `1–8/61` +
`2000` to `Reward`, dialogue `30000`, `GetQuests` refresh), then patches
`GuideUtils.GetTotalBreedTimes()` to a client-only floor of 1 and force-enables the pedestal.
F1–F3 select Expert/Master/Normal, F4 opens the menu, F6 adds a regulator, F11 simulates a
zero-heat save. Saves are isolated under `Ap/` first.

The game-override JS is in `difficulty_lock.js`, not inline in C# (new project rule). C# only
loads that file and writes `difficulty_lock_state.json`; the JS polls the state file and applies
the lock itself, including the hotkey commands via sequence counters.

It is built (0 warnings/errors) and **was validated by the user on 2026-11-25**: the tutorial
skip, lobby unlock, pedestal, Expert/Master/Normal modes, shared regulator floor, editable screen,
save-and-exit validation and mode preservation all behaved as expected. The DLL and
`difficulty_lock.js` were copied to `BepInEx/plugins` for the test; the game was not launched by
the agent. The POC does not exercise the real AP item ledger, mid-run receipts, Expert clears or
the heat-reward audit; those remain for the implementation issue. The complete runtime findings
are in discovery 20 §12.5.

Deliverable: [`docs/discovery/20-difficulty-model.md`](docs/discovery/20-difficulty-model.md).

---

## 2026-11-25 — ICEY/Prisoner test POC and the last #38 decisions

### Why the POC exists

The region graph can only use a dynamic actor set if ICEY `103701` and The Prisoner `103801` can
actually start a normal Breed run. That was the one fact the documentation could not settle: the
tables said they were grantable and the location model included them, but their run-entry behaviour
was untested. A throwaway `BbEeUnlockAllPoc` granted all 17 actors, skipped the tutorial, opened the
lobby, added all three modes and patched the pedestal gate. **The user tested both: ICEY and The
Prisoner are usable in a Breed run.** `include_collab_characters` therefore stays `true` and N stays
17 when every DLC pack is owned.

### Why the POC isolates saves

The POC grants characters and writes story state; doing that on a live vanilla save would be
irreversible. It therefore applies the discovery 06 `Ap/` namespace patch **first**, and disables
itself if that patch fails. The vanilla `Save/` tree is never touched. The trade-off is that the
save-select screen shows the empty AP tree; that is the expected test surface, not a bug.

### Why "all features" means lobby + modes, not AP items

The test needs the run entrance, the prep room, the hero select and the difficulty pedestal, not
Archipelago progression. The POC writes the validated fully-open-lobby sequence (quests 1–8/61 +
2000 to `Reward`, dialogue 30000 finished, quest refresh), patches `GetTotalBreedTimes`, and adds
Normal/Master/Expert. It deliberately does not grant `4001/4091/4092`, AP items or DLC
entitlement: those would confound the test and the game's DLC/run-entry check must still apply.

### Decisions closed

- **Crystal/mind economy:** confirmed reachable in practice; currency-granting useful/filler
  items are an optional #23 follow-up. The region graph does not change: those items stay
  `useful`/`filler` and never gate a check.
- **`dlc_owned`:** a player-facing YAML option. The player declares the DLC they own; the world
  excludes the rest. The mod still validates at connect (#21).
- **DeathLink:** world option default `false`; supported, but not logic.
- **ICEY/Prisoner:** **verified** — both start a normal Breed run. `include_collab_characters`
  stays `true`; N=17 with all DLC.

The POC lived outside the repository (`/tmp/opencode/BbEeUnlockAllPoc`) and was installed as
`BepInEx/plugins/BbEeUnlockAllPoc.dll`. It was **removed after the test**. The `Ap/` test tree
remains a separate namespace and can be renamed/deleted; vanilla saves were never touched. The POC
is not part of the mod and was not committed.

Follow-up issue [#44](https://github.com/Magelon-png/BBEeArchipelagoMod/issues/44) tracks the
deterministic 100-seed simulation that replaces the #38 design-target sphere bands with measured
ones.

---

## 2026-11-25 — Issue #38: the region graph is a projection of run structure

### Decision: one region per `(character, zone)`, not per character or per check

The graph is not a new game concept; it mirrors the only real sequential gate. A run is a linear
phase sequence, so a character's six zones must be a chain. Collapsing them into one region would
make zones 2–6 reachable as soon as the character item arrives, which is false. Splitting further
would be false precision: the two zone-boss checks in a zone are a 50/50 pair and repeat runs are
unlimited, so they share the zone region. That keeps the graph at 6 regions per character instead
of 14, and avoids 136 regions for checks that have no distinct gate.

The shared boss, mind, crystal and tactics systems are **save-level**, not character-level, so they
get their own regions. Putting them under a character would wrongly make them depend on that
character. The goal is an event node with a 3-distinct-clear rule, not a location.

### Decision: conservative gates, because honest reachability makes sphere 1 huge

Crystals and tactics have no AP item gate in the game. Modeled honestly, the starting character's
first run makes all 42 crystal checks and all 10 tactics thresholds reachable, so sphere 1 contains
~55 checks and 52 useful items before the first character choice. That is not wrong, but it is bad
pacing. The owner chose conservative logic: a crystal location requires its crystal item, and the
tactics thresholds require a post-clear milestone. The player can still check earlier than logic;
AP accepts early checks. The document marks these as logic-only conservatism so nobody later
"fixes" them into a runtime restriction.

### Decision: `minimal` until #20, with explicit difficulty proxies

Native Master/Expert are heat-gated, and #20 is still a discovery. Promising `full` without a
difficulty model would create unreachable zone 5/6 and shared-boss locations. The default is
therefore `minimal`. To keep the graph from declaring those locations permanently unreachable, the
`native_heat` model uses two conservative proxies: Master after any run (any zone 1 check) and
Expert after any clear. `forced_max` (#20) replaces both with "available from the start" and is the
point where `full` becomes the default. This is a staging decision, not a claim that the heat
thresholds are modeled.

### Discovery: dynamic N changes the budget, not just the location count

The graph is generated from the entitled actor set, so excluding a DLC or special actor removes
its 6 zones, 8 zone-boss checks and clear (15 locations). It must also remove that actor's
character item and **its potential-line items**, otherwise the item pool is larger than the
location pool. The trap/filler copies absorb the remainder:
`T + F = 14N − 122 + E`, where `E` is the excluded actors' line count. This arithmetic is easy to
miss because the character item and the lines are in different families.

### Note: the 3-clear goal repeats zones 1–4

Any single character can clear Normal, and the zone-access items are shared, so the goal is
starting character + 2 character items + Zones 2–4. The player repeats the same four zones with
three characters. That is the V1 milestone; the discovery documents it as a repetition risk rather
than silently changing the goal. A future issue can change the goal if needed.

The stale #38 context (10 zones, 3 per-character bosses, 3 starting characters) is superseded by
[`docs/discovery/38-archipelago-regions.md`](docs/discovery/38-archipelago-regions.md). No runtime
POC was run: the AP world does not exist yet. The next step is the world skeleton plus the
100-seed simulation that tunes the sphere bands.

---

## 2026-11-25 — The starting character is slot_data, not a bootstrap item

### Decision: `slot_data.starting_character`, and the bootstrap item/location is dead

The first character is the one thing every run depends on, but it is not a shuffled item: it
cannot be found elsewhere, it can only ever be granted to its own player, and it must be
reproducible for a seed+slot. That is configuration, not content. The Bootstrap Character item
locked at a `bbee_start` location was implemented as a POC and then rejected in review because it
added a fake check and a fake item, and because it coupled "can I open the hero select" to the
`index: 0` item replay — exactly the ordering discovery 22 measured as unreliable (login returns
before the replay; an empty stream sends no `ReceivedItems` at all). `slot_data` is already in the
`Connected` packet, so the grant is local, immediate and offline-repairable.

Consequences of the switch, which are the reason it is worth the churn: the seed is **241 item
definitions / 360 placed items for 360 locations**, the fake bootstrap ids `6200018` and
`6307001` are retired, and the world no longer needs a locked-item event.

### Resilience is a one-grant-per-save rule, not a login rule

The dangerous case is not a missing grant, it is a *second* one. Regenerating a seed (or
reordering the player list) can change the per-slot draw; without a ledger guard, the save would
receive the old actor plus the new one and be strictly richer than the seed. So the ledger records
`{starting_character, seed, slot}` per save, and the plugin:

* grants on the first login of a save;
* re-grants the *same* actor only when the save lost it (backup/restore repair);
* refuses a *different* actor with a message;
* uses the ledger offline, and fabricates nothing when the ledger is empty;
* records adoption of an existing save without revoking anything.

The draw itself must be a per-slot RNG (seed, slot), never the shared pool RNG or the fill order,
so unrelated options and fill changes do not move the character. It is also **independence, not
uniqueness**: with 17 actors, two players drawing the same one is normal and must never be
asserted against. The world precollects the starting actor's item for logic only — that keeps
`state.has(character) >= 1` at generation and the 3-clear goal correct without putting a
seventeenth item in the pool.

### Why the session's 6 characters matter

6 = 3 installed-DLC auto-grants + 1 character bought with the quest-1 `Item 4001` token + the
2 POC grants. The two vanilla leaks reproduce on a retail profile **outside** the AP namespace,
and on a V1 AP save they would be 4 characters the world never placed — an unearned head start
that the one-grant rule cannot distinguish from a legitimate grant. The discovery 05 §4 firewall
(filter `BaseActor`/`PlayerInitialize`, clear `4001/4091/4092`, block `ApiResourceConvert`) is
therefore a **V1 prerequisite**, not hardening.

### Rule: probes that grant ownership must use a disposable slot

This POC did not install the `Ap/` save namespace from discovery 06, so the grants went into
whatever save was loaded. The character grant has no in-game undo (the `CheckActor` revoke
branch only fires for locked content). Future grant probes either redirect saves first or run on
a throwaway slot; "back up the save" is not a substitute for isolation.

---

## 2026-11-25 — Issue #23: the item list is a budget problem before it is a content problem

> **Amended the same day:** the bootstrap item/location described below was replaced by
> `slot_data.starting_character` (entry above). Read every "1 Bootstrap Character" and
> "361" in this entry as "the starting character, no item" and "360"; the catalog is
> **241 definitions**. The budget arithmetic and the all-171-lines argument are unaffected.

### Decision: the per-seed pool is 361 items for 361 locations, and all 171 lines fit

The first attempt was a pure catalog: 17 characters + 171 potential lines + 6 mind copies = 194
item copies before traps or filler, while the world then had only 162 game locations. The
expanded location model (2026-11-25 review) solved the budget problem: 360 game locations plus
the bootstrap = 361, so the per-seed pool is 361 copies. The item list is therefore two different
things:

* a **definition catalogue** (242 names) that is stable, data-driven and append-only;
* a **per-seed composition** that selects copies to match the locations.

The final V1 default is **16 randomized character items + 1 Bootstrap Character** + **5
zone-access items** + **all 171 potential lines** + **10 mind copies** + **42 crystals** +
**61 trap copies** + **55 filler** = 361. The 171-line catalog is no longer sampled:
the expanded location set includes every line, so no potential is unobtainable. The alternative
(progressive per-character line bundles) was rejected because it loses the per-line identity that
makes the multiworld readable. **Review history:** mind crystals were first removed from V1, then
brought back (items + 42 unlock locations); the mind cap moved 30→50; the tactic-type idea was
replaced by per-character zone-boss kills; the freed slots were absorbed by the expanded location
set.

### Decision: every item definition has a stable numeric AP id

Archipelago items are integers on the wire; a key or name alone is not an item. The catalog now
carries a numeric `itemId` for all 242 definitions, in fixed category ranges inside
6200000–6300000: 6200000+ characters, 6201000+ potential lines, 6202000+ mind items, 6203000+
crystals, 6204000+ traps, 6205000+ filler, 6206000+ zone access, 6207000+ reserved. The world owns the ids; the plugin maps `ItemInfo.ItemId` through
`slot_data.item_ids` (numeric id → key) and only falls back to `item_keys` for logs/older data.
The ids are append-only: new content gets the next free id in its range, removed content is
retired, and ids are never renumbered or reused. Duplicate copies (mind upgrade, traps, filler)
share one id; the copy count lives in the item pool.

Locations need the same treatment but a **separate namespace**: all 361 locations have a numeric
`locationId` in `6300000–6400000` (`docs/data/24-location_catalog.csv`), split into zones,
clears, zone bosses, shared bosses, mind levels, tactics thresholds, crystals and the bootstrap.
The world publishes `slot_data.location_ids` (id → key); the plugin sends the integer and never
guesses. Item and location ranges do not overlap, which makes wire logs unambiguous.

### Decision: zones 2–6 need shared access items, and a locked transition ends the run

The missing progression layer is five shared items: `Zone 2 Access` … `Zone 6 Access`
(numeric ids 6206001–6206005). Zone 1 is always open, so a fresh slot can start its first run
without a pre-collected item. One receipt unlocks the zone for **every** character; the AP state
is a set of unlocked zone numbers.

The gate is at the **phase transition**: after finishing zone n, before entering zone n+1, the
mod checks the ledger. If the next zone's item is missing, it shows a native message/dialog
(“Zone N locked — find Zone N Access”), sends the finished zone's check, and calls
`BattleBreedRun.Quit(LoseQuit)` instead of entering the locked phase. The locked phase is never
loaded; the run ends with a loss, not a clear, and must not echo a DeathLink. A restored/old save
already inside a locked zone ends at the next `breedStageInit`; the save's `currentPhase` never
grants a zone. A Normal clear needs Zones 2–4 (zone 4 is the Normal final phase); Zones 5–6 are
Master/Expert-only and optional for the goal. The world must place Zones 2–4 before the goal and
must not rely on receiving Zone 4 without Zones 2–3.

### Decision: 16 randomized character items + the Bootstrap Character item

The owner chose no pre-collected character. A fresh save owns zero actors, the hero select hides
`BtnConfirm`, and no location is playable before a run. The final resolution is a per-slot
**16-of-17** selection:

* The world picks 16 actors with a deterministic per-slot RNG (world seed + player slot). The
  selected 16 become the normal `bbee_item_character_<actorId>` items; the excluded actor is the
  `bootstrap_character`. The same seed/slot produces the same selection (idempotent); different
  slots/players in the same multiworld get different exclusions. No global RNG state.
* `bbee_start` holds the **Bootstrap Character** item (`6200018`) locked in place, which
  grants `slot_data.bootstrap_character` on receipt. The item is local by construction; it cannot
  be replaced by a zone-access item. The AP server owns the once-only check.
* The 16 normal character items are in the random pool; the excluded actor has no normal item, so
  the bootstrap grant cannot duplicate. The 16 + 1 = 17 character grants.
* The YAML `starting_character`, if kept, biases the **excluded** actor (player-chosen start);
  otherwise the exclusion is random per slot. It is not a login grant and does not bypass the
  Bootstrap Character item.
* This supersedes discovery 05 §4.6/§5.3. No `start_inventory` character and no
  `priority_locations` random draw are needed.

### Discovery: the live tables correct three assumptions

A read-only UnityPy dump of the installed build (same method as the earlier xlsx dumps; no assets
committed) produced the authoritative counts:

1. **`ConsciousLevelConf` has 91 rows, not 30.** The V1 location cap moved to **50** (10 bands),
   which is still within the table. The POC’s raw level 32 is normal; the effective value
   `min(raw, 5 × copies, 50)` stays for attrs/slots/effects, while the 50 checks follow raw. The
   old “assert 30 rows / cap 30” rule is gone. The six crystal slots still unlock only at
   5/10/15/20/25/30; levels 31–50 give attrs/effects but no new slot.
2. **`BlessConf` live is 336 rows / 39 invalid / 297 valid.** The offline dump was 335/37/298.
   This closes the open “why 297 vs 298” question: the live `invalid` filter is authoritative and
   the 10 fixed thresholds are unaffected. The offline `potential_dump.txt` itself is row-complete:
   562 rows, 545 normal + 17 damage; the icon-group count is 187 because Hazama orders 2/3 share
   a row/icon, while the line count from `orderId` is 188.
3. **The PC crystal pool is 42, and crystals are V1.** `Misc.consciousMisc.poolId = 2`; pool 2
   has 42 ids (`2..56` minus 11). `ConsciousCrystalConf` has 53 PC ids × 3 levels; the 11
   conf-only ids (`1, 9, 11, 12, 19, 26, 27, 29, 30, 31, 32`) are outside both pools. V1 has 42
   crystal items and 42 unlock locations; a first acquisition fires the location and the item
   gates usability.
4. **Zone 1–4 has a 50/50 boss pair per run.** `BreedDungeonRoomConf` for the zone 1–4 themes
   lists two `Boss` candidates; `SceneStageBase` resolves them to **Watcher 350601 / Sweeper
   355202** (zone 1), **Sand Serpent 353101 / Tree of Origin 353001** (zone 2), **Defiling Eye
   351601 / Arakune 352101** (zone 3) and **Nan-Fire Bite 356801 / Oread 356201** (zone 4).
   The wiki confirms the pairs. This replaced the tactic-type idea with **136 per-character
   checks** (17 × 8). The game's `bossRecordMap` is global, so these checks are per-character
   live-edge only; the save cannot adopt which character killed a boss.
5. **The tactic-type idea stays documented but is not V1.** The live data has 7 valid types
   (Fire..Blade; `Universal` has no live valid tactics), and the run's `blessUseCount`
   (`BattleBreed.UsedBlesses`) could detect 5 used tactics of a type, but the owner replaced it
   with the zone-boss family. The design is in discovery 24 §17 for a future version.

### Decision: traps are 3 duration tiers over one 15-effect pool

Discovery 13 catalogued 15 individual debuffs. Fifteen separate trap items would bloat the pool
and make the AP names repetitive. The owner chose to merge the 15 effects into **one “curse”**
effect pool with three duration tiers: **5 rooms**, **rest of the zone**, **whole run**. Each trap
receipt picks one random pool-1 debuff. The 15 effects are not items; the three tiers are. The AP
layer owns expiry because every pool-1 entry is run-persistent (`effectRound = 999`), and the
room budget must be a monotonic counter, not a decrementing one. Severity caps per tier
(S1–S3 short, S1–S2 zone/run) are a balance recommendation, not a game constraint.

The live table also confirms `debuffPool = 1` for the individual dungeons (1000–1003, 3000–3004)
and 11 for team, so the catalog’s pool-1 assumption is now verified on the installed build.

### Decision: filler is Exchange Points/heal, and it buffers outside a run

The owner wanted currency/heal filler. The character currency (`Item 4001/4091/4092`) is
firewalled and would be inert or dangerous, so filler uses the **in-run Exchange Points (EP)**
(`EBreedDungeonResType.Coin = 5`; 100 EP) and a 50% HP Repair Kit. The in-game name is
“Exchange Point / EP”, not “coin”; the internal `Coin` enum is only the game's field name.
Both are one-shot effects and follow the trap replay rule (queue by stream index; never replay).
Default 30 + 30 copies; traps (61) and filler (60) are the remaining 121 of the 361-item budget.

The owner also required buffering: if EP or a Repair Kit is received outside a Breed run, it is
stored in the `bbee_ap` ledger and applied at the first safe boundary of the next run (EP at the
next room boundary, a repair at the next room start only if HP is below max). It is never dropped,
never applied from the socket callback, never re-buffered by an `index: 0` replay, and a run end
does not clear the buffer. The internal item key is `bbee_item_filler_ep` (display “Filler:
Exchange Points”); the game field stays `EBreedDungeonResType.Coin = 5`.

### Consequence for implementation

The mod receives **names** and maps them through `slot_data.item_keys`; it never guesses a numeric
id or a key. Characters, lines and crystals are desired-state sets in the #17 ledger; the mind
upgrade is a 0..10 counter; zone access is a set of unlocked zones; traps and filler are
one-shot queues; the 136 zone-boss checks are run-level, per character and live-edge only (the
game's boss records are global). A save’s
progression is never converted into items on adoption (no adoption of potential history or
unlocked crystals). The bootstrap character is the only non-game location; the game table has
360 locations.

### Not verified

The bootstrap end-to-end, the ICEY/Prisoner Breed entry (both are included as items, owner
decision), the trap zone/run expiry on a live phase transition, the filler grants, an all-171-line
potential seed, the zone-access forced-loss gate and restore behavior, the zone 1–4 boss 50/50
rolls and per-character detection, the 42 crystal unlock locations, and the world-side
`local_items`/`priority_locations` behavior. The crystal localized
names were not resolved offline, so the AP names are `Mind Crystal <id>`.

---

## 2026-11-25 — Adoption-preview POC: what a real save can prove

### Decision: validate adoption from the save before writing the location watchers

The location design (issue #24) says which families the save can adopt (tactics, mind, boss and
clear corroboration) and which it cannot (zones). That distinction is easy to get wrong in code,
so a throwaway read-only plugin (`BbEeLocationReportPoc`) read the user's live save through the
game's own models (`ModelPlayer`, `ClientCustomData`, `Xlsx`) and printed the exact keys adoption
would send. It never wrote the save, mutated a model or opened a socket; it was removed after
validation. The findings are in discovery 24 §15.7.

### Discovery: the live tactics table is 297, not the dump's 298

`BlessConf.All.filter(r => !r.invalid)` returned 297 rows in the installed build. The offline
extraction said 298 (335 rows − 37 invalid). The difference is one row and does not affect the
fixed 15-step ladder, but it invalidates any hard-coded 298. Adoption and the watchers must count
the **live** valid set. The tested save had 73 `blessSelect` keys, all valid and all quality > 0,
so the extra selector filters (`invalid`, quality 0) changed nothing there; the 15-step boundary
was confirmed at 73 → `15/30/45/60`.

### Discovery: the raw mind level can exceed the 30-row table

The save's `consciousInfo.level` was **32**, while `ConsciousLevelConf` has 30 rows. The effective
value must be `min(raw, 5 × copies, 30)`; without the clamp, adoption would emit
`bbee_mind_level_31/32`, which are not in the location table. The 2026-11-27 correction: the
checks follow raw (capped at 50), so a raw-32/0-copy save adopts `1..32` while the game applies
no attrs/effects. The earlier POC observation ("no checks") was the old effective-based sender.

### Discovery: boss record maps are keyed by the stage-key string

The first POC build passed `parseInt(stageIdx)` to `SceneStageBase.Get`; the save's keys are
strings (`Stage05/boss_suea`, `Stage01/m_boss_mountain`), so the lookup queried `NaN`, logged an
`Xlsx` "no data, key NaN" error and reported zero bosses. The fix is to pass the raw key. After
the fix, the same save corroborated exactly one V1 boss (Susanoo `503301`) from 15 record entries,
and the two stage variants `boss_suea`/`boss_sueam` resolved to the same `BossId` — which
confirms the "stage variant → one location" rule. `killedBosses` was empty on this save, so it is
not a substitute for the record maps; `randomedBoss` proves an encounter, not a kill.

### Discovery: clears need `finishTimes > 0`

`actorRecordMap` contained entries with `finishTimes == 0` (the record is created on an attempt),
so a key-presence check would over-adopt clears. The save corroborated 2 clears (`100301`,
`103401`) out of 4 recorded actors. Clear adoption stays corroboration only; the winning-quit
edge is the authority.

### Result on the tested save

7 owned actors, 73/297 tactics (4 checks), raw mind 32 / effective 0 (0 checks), 1 V1 boss, 2
clears, 0 zones: **4 adoptable + 3 corroborated = 7 of 162 candidates**. The user confirmed the
reported locations matched the save. Not covered: Take-Mikazuchi/Izanami, a non-empty ledger, a
live threshold crossing, the `UnlockBless` path and Expert phase-6 records.

### Consequence for implementation

The pattern is reusable and cheap: read-only JS through `Eval<string>` in every `JsEnv`, gate on
`TsDataSaveManager.loaded`, and log one line per rule. For production adoption, keep the same
family split (adoptable = tactics + effective mind; corroborated = bosses + clears; zones = live
edge only) and never hard-code table sizes.

---

## 2026-11-25 — Tactics checks: one location every 15 tactics up to 150

### Decision: replace the 8 ad-hoc thresholds with a uniform 15-step ladder, drop `all`

The earlier tactics set (`10, 25, 50, 100, 150, 200, 250, all`) was project-chosen and uneven:
the first checks arrived quickly, then the gaps grew, and the `all` check was effectively "collect
the entire 298-tactic table". The owner asked for a predictable pacing: **one check every 15
tactics, up to 150**. V1 therefore uses exactly `15, 30, 45, 60, 75, 90, 105, 120, 135, 150`
(10 shared checks). The `all` key is dropped, so V1 is now **162 locations**
(122 character/boss/clear + 30 mind + 10 tactics); the rejected per-character model becomes 210.

### Why the 150 cap

The collection has 298 valid tactics, so a 15-step ladder could run to 285. The request caps it
at 150, so the region has 10 checks and the last third of the table (150–298) adds none. The
uniform step also makes the region graph and the player-facing progress trivial
(`floor(count / 15)` checks), and the fixed integer keys stay valid if the table grows or changes.

### Consequences

* The keys are frozen as `bbee_tactics_15/30/45/60/75/90/105/120/135/150`; the removed keys
  (`10/25/50/100/200/250/all`) are not reused. This is a table version bump, not a renumber,
  because no V1 world has shipped yet.
* Adoption is unchanged: send every threshold `<= current valid count` once. A save with 50
  tactics sends 15/30/45; a save with 160 sends all 10.
* The remaining open question from the previous entry is unchanged: whether a later `TaskConf`
  dump exposes the game's `SelectMdiffrentBless` thresholds that should replace this ladder.

---

## 2026-11-23 — Issue #24 follow-up: tactics collected is a save-global collection

### Decision: add 8 shared tactics thresholds to V1, not per character or per tactic

The game’s “tactics” are the in-run blesses/strategies. The collection is
`dungeonInfo.record.blessSelect` (`blessId → highest quality`; a value `> 0` means collected),
already persisted and already shown by the `BlessCollection` window (`CurCount`,
`TotalProgress`, per-series tabs). It is **save-global**: the map has no actor key and
`UpdateBlessRecord` receives the actor only as metadata. So the location family is one shared
ladder, not 17 character ladders and not 298 per-tactic checks.

The local `BlessConf` dump resolved the current PC table: **335 rows, 298 valid** (37 `invalid`;
198 single-series + 100 dual-series; `pvpInvalid=245` is a PvP flag, not a collection exclusion).
Series distribution is roughly 26–29 per series for 1–7, with series 8 a single tactic. The
adopted thresholds are `10`, `25`, `50`, `100`, `150`, `200`, `250`, `all` (8 checks; `all` =
298). V1 is now **160 locations** (122 character/boss/clear + 30 mind + 8 tactics).

### Discovery: the count is not the raw key count

`BlessCollection.CurCount` uses `Object.keys(blessSelect).length`, but the robust selector is
`validIds.filter(id => blessSelect[id] > 0).length`: `invalid` rows must not count, and a legacy
key with quality 0 is not collected. The current `TaskConf` dump did not expose rows of type
`SelectMdiffrentBless` (99), so the game’s own collection tasks cannot be used as thresholds yet;
the 8 thresholds are project-chosen and must be versioned.

### Decision: adoption is a prefix, not a replay of N events

`UpdateBlessRecord` only inserts a tactic id when it is absent at that quality; the count is
monotonic. On login the mod sends every threshold `<= current valid count` once. A save with 120
tactics sends 10/25/50/100; a new tactic at 121 sends nothing until 150. This is the same AP-state
+ session-set model as the other collection checks, not a new in-save ledger. The game save is the
adoption source; AP state is the check authority.

### Pitfall: `UnlockBless()` bulk-fills the collection

The server method `UnlockBless()` fills **every** missing `BlessConf` key (including invalid
rows) with a random 3/4 and is a bulk/GM/story path. If it is reachable, it completes the
collection instantly. The AP layer must either exclude it or treat the result as adoption (send
the 8 thresholds once), never as 298 individual tactic events. The normal path is
`UpdateBlessRecord`; the 1 Hz DB poll is the fallback.

### Not verified

`UnlockBless` call sites on PC, whether the `DB.Player.BreedDungeon` mirror updates at the
selection edge or only after the change pack, a live 298-tactic adoption, and a later game table
that exposes the real `SelectMdiffrentBless` task thresholds. The dump/validation steps are in
discovery 24 §15.6 and 24a §13.

---

## 2026-11-23 — Issues #23/#24: mind upgrades are a cap, not a grant

### Decision: the mind level is a shared 30-step ladder, and the AP item raises the cap

The game calls the system **Conscious** (“mind”): `consciousInfo.level` is one save-level
number, `ConsciousLevelConf` is a table of 30 rows (`level`, `attr`, `cost`, `effects`), and
`ConsciousLevelUp(target)` only accepts `target == level + 1`. The attributes are applied to the
run at `BreedDungeonEnter`/`ModelBreedDungeon` setup through `GetConsciousLevelAttr`; the level
itself has no per-character state. The AP model is therefore **30 shared locations**
(`bbee_mind_level_1..30`), not 30 × 17, and one **Progressive Mind Upgrade** item with **6
copies** (5 effective levels per copy; 6 × 5 = 30).

The item is deliberately a **cap**, not a grant. The player may still level the mind to 30 with
the game's own resources, but the mod applies only
`min(consciousInfo.level, 5 × copies)`: 0 copies means no attrs/effects, but raw-level checks
still fire; the first copy makes levels 1–5 effective, the second 6–10, and so on. This matches
the requirement “mind upgrades have no effect unless a progressive item is retrieved” without
rewriting the save or blocking the level-up UI. **Corrected 2026-11-27:** the level locations
fire on the **raw** level (capped at 50), and adoption sends the raw prefix once (a save at level
20 with 2 copies sends 1–20, while the game applies only 1–10). The open alternative is a hard
cap on the level-up API; the effective-cap gate is less invasive and is the recommendation in
#23.

### Discovery: the crystal system is a pool, a collection and a slot map

A mind crystal is `STConsciousCrystal {id, level, timestamp, new}` in
`ModelPlayerNewConsciousCrystalPack.consciousCrystalPack.dict`. The PC pool is
`Misc.consciousMisc.poolId` + `ConsciousCrystalPool` rows; `ConsciousCrystalConf` has a row per
`(id, level, platform)` and each crystal has levels 1..3. Unlocking is
`GetTargetConsciousCrystal(id)` (cost + crystal task) or `GetNewConsciousCrystal()` (random
unowned pool crystal for fragments), both ending in `ChangeConsciousCrystal`, which inserts the
crystal at level 1. Equipping is `ModifyCrystalSlot`, which rejects an unowned crystal and a
slot whose `unlockLevel > consciousInfo.level`; effects and score are read from the equipped
`ConsciousCrystalConf` rows.

### Decision: crystal items gate use, not the game's unlock action

The user requirement is “unlocked mind crystals are not useable until the corresponding item is
retrieved”. The game may therefore still unlock a crystal (fragments, task, quest reward), but
the mod must reject it in `ModifyCrystalSlot` and skip it in
`GetConsciousCrystalEffects`/`GetConsciousCrystalScore` until `bbee_item_mind_crystal_<id>` is
received. Blocking `GetTargetConsciousCrystal`/`GetNewConsciousCrystal` is an open option, not
the requirement; gating use keeps the game's UI and quest-reward flow intact. The crystal
level-up (1→3) is not a location; only the first acquisition is.

### Decision: the crystal **locations** are a future mode, not V1

V1 has crystal **items** but not crystal **locations**. The future “mind crystal sanity” mode
adds `bbee_mind_crystal_<crystalId>` per first acquisition, plus a pool sanity check: every PC
pool crystal has exactly one location and one item; a save crystal outside the pool is logged
and ignored (or blocked in strict mode); a missing pool crystal is a version mismatch. The pool
is platform-specific and data-driven; the exact count `N` must be dumped from
`ConsciousCrystalPool`/`ConsciousCrystalConf` before implementation, so the future total is
**160 + N** and is not frozen in discovery 24.

### Decision: mind state follows the same location/effect split as the rest of the mod

Locations are AP-server state (`AllLocationsChecked` + session set), not a new in-save ledger.
The game save (`consciousInfo.level`, `consciousCrystalPack.dict`) is only the adoption source;
the AP item set is the source for what is effective/usable. Receiving an item never re-grants an
effect the save already has, and a save with a high mind level does not bypass the item cap.
Adoption sends the raw level prefix and owned-crystal locations once; a later progressive
item changes the effective attrs/slots but does not resend level checks. Quest-reward
crystals granted by `CheckCrystalStatus` on login stay visibly unlocked but cannot be
equipped until their item arrives (`AP item required to equip`).

### Not verified

The exact PC crystal pool size `N`/names, a live mind level-up with 0 copies, the quest-reward
crystal path, the UI display of the raw-vs-effective cap, the hard-cap alternative, and the
future crystal mode's pool validation. Acceptance tests 12–17 in discovery 24 §12.4 cover the
intended behavior.

---

## 2026-11-23 — Issue #24: a zone is a depth, a boss is shared, a clear is per character

### Decision: the zone location is `(actorId, phaseIndex)`, never a theme or a dungeon

The first temptation was to build the location from the dungeon template or the area theme.
Both are wrong: `BreedDungeonConf` is shared by every character and `theme` is the area variant
for that depth in that run. `BreedDungeonPhaseConf` is keyed by `(breedDungeonId, phaseIndex)`
and has no actor column, so the six depths are the same six zones for all characters. The
phase-3 theme branches (`232`/`2312`, `236`/`2316`) and the phase-5 New Explore variant
(`255`/`256`) are not extra locations; clearing either branch completes the same depth. The
save has no per-zone record, so the AP layer is the only place that can remember
"character X cleared depth N". That is why discovery 07's live `curPhaseInfo.finished` edge is
the right signal and why the AP state, not the save, is the durable source.

### Discovery: the game records boss kills globally, not per character

`UpdateDungeonBossRecord(stageIdx, ...)` writes `bossRecordMap[stageIdx]` and
`dungeonBossRecordMap[dungeonId]`; `RecordKilledBosses(theme)` writes a single
`dungeonInfo.killedBosses` list; the kill tasks are `ETaskScope.All`. None of these are keyed by
actor. The three V1 bosses (`503301`, `503601`, `503401`) are the same content for every
character. The per-character boss location was a pre-discovery design assumption, not a game
constraint.

### Decision: 3 shared boss locations (122 character/boss/clear; 160 with mind and tactics), not 3 per character

The milestone's "3 bosses per character" would require every one of the 17 characters to reach
Expert phase 6 (and Susanoo's phase) to complete its sheet. The game itself never tracks that
combination, and it turns 3 content checks into 51 grind checks. The shared model keeps the
per-character parts that the game does track (six zones and one clear per character) and makes
the three bosses a single global set: 17 × 6 zones + 3 bosses + 17 clears = **122**
character/boss/clear locations. The 30 shared mind levels and 8 tactics thresholds added later
make the V1 total **160**. It also gives one Expert run the chance to check all three bosses
instead of requiring
an Expert run on every character. The per-character alternative is kept in §4.4/§12 only for
reference. The owner adopted the shared model on 2026-11-23 and `docs/V1 milestones.md` now
records it; issue #38's stale location context still needs the same update.

### Decision: the world owns the numeric location ids; the plugin owns the keys

AP wire locations are integers, but the human-readable key is the contract:
`bbee_<actorId>_zone_<n>`, `bbee_boss_<BossId>` (shared) and `bbee_<actorId>_clear`. The world
assigns the numbers from a frozen, append-only table and publishes the key→id map in
`slot_data`; the plugin validates that every key it can emit exists and never hashes or guesses
an id. The key uses stable game data (`actorId`, `BossId`, `phaseIndex`), never a localized name,
a theme or a `stageIdx`, so a stage rename or a new variant does not move the location. A new
character, boss or depth appends new keys with new ids; a shared↔per-character switch is a
breaking table version, not a silent remap.

### Decision: location idempotency is AP-server state, not the save

Discovery 17's in-save `bbee_ap` ledger exists because the item stream is a replay with no
acknowledgement. Locations are different: the AP server already knows which locations are
checked for the seed+slot, and `session.Locations.AllLocationsChecked` is the authoritative set
after login. A per-session `HashSet` absorbs the wrapper+poll double-fire, restore adoption is
baseline-based, and a disconnected check is queued and re-sent (the server dedupes). Writing
location state into the save would duplicate the server and could be ahead of it; the game's
`actorRecordMap`/`bossRecordMap` are aggregate/global and not seed-bound, so they are
corroboration only.

### Discovery: Expert is natively gated by heat, and #20 changes that

`ModelPlayer.InitDungeonMode` adds Normal, Master only when the heat level is above 0 and Expert
only when the maximum per-actor heat reaches `Misc.heatMisc.expertUnlockHeat`; a Master win at
that heat unlocks Expert. That means zones 5/6 and the Expert phase-6 bosses are not reachable
on a fresh save under vanilla rules. Issue #20's "start at maximum difficulty and lower it with
progressive items" is the dependency that makes them reachable from the start. The location doc
states both cases: the world can assume Expert when #20's forced-maximum behavior is installed,
and must account for the heat gate otherwise; otherwise the seed can contain unreachable
locations.

### What is deliberately outside the location set

Themes, difficulties and dungeon templates as separate locations; ordinary phase bosses
(Sweeper, NAN-FIRE BITE, Reki, Nine the Phantom); boss families and perfect/timeout finishes;
repeat kills; Boss Rush, Challenge, story bosses, PvP, team/co-op, Explore, Dead Cell, the ICEY
mode and the tutorial; achievements/tasks, music, skins, currency, potential lines, character
unlocks, traps and DeathLink. Victory is a goal (3 distinct clears), not a location. The newbie
dungeon `1000` uses the same depth keys and gets no separate locations; its clear is a normal
first-run clear unless the world opts to require `tag=single`.

### Not verified

The exact Expert phase-6 room layout was read from the table dump (`boss_ta` as a `Boss` room
and `boss_mi` as a `FinalBoss` room, with a `boss_suea_s` `FinalBoss` config row), not from a
live Expert run: unlike Susanoo on Master phase 5, Take-Mikazuchi and Izanami have not been
killed at runtime in this project. The shared-boss model, the first-run newbie clear and the
17-character roster (ICEY/Prisoner included) were adopted by the owner on 2026-11-23.

---

## 2026-11-23 — Issue #22: the official AP library is the client, but it must be supervised

### Decision: embed `Archipelago.MultiClient.Net` 6.7.1, do not hand-roll the protocol

The AP protocol is not just "connect and send JSON": it has a data package, item/location
streams, hints, data storage, DeathLink and a login/version negotiation. The official library is
MIT, targets net6.0 and netstandard2.0, and has no native dependencies; it uses
`System.Net.WebSockets.ClientWebSocket`, which is already in the game's .NET 6 runtime. A
throwaway in-game `BbEeApClientPoc` loaded the plugin DLL plus `Archipelago.MultiClient.Net.dll`
and `Newtonsoft.Json.dll` from a plugin subfolder under BepInEx `6.0.0-be.793` and connected to a
local AP `0.6.8` room. A hand-rolled client would re-implement all of that; an external process
would add packaging/IPC/lifecycle cost and fight the "one plugin, in-game UI" requirement.

The game's `BepInEx/interop` already contains an IL2CPP `Newtonsoft.Json` `13.0.0.0`, while the
package ships `11.0.0.0`. The POC loaded with both present, so the binding is compatible; log the
resolved identity at startup and keep the package DLL next to the plugin so future BepInEx builds
do not depend on the interop version.

### Discovery: the library is single-use; reconnect is ours

A session owns one `ClientWebSocket`; when it closes, the polling and send loops exit and there is
no resume API. The mod therefore owns a state machine (`Idle → Connecting → Connected → Backoff`)
that discards the session, creates a new one, re-subscribes and re-logs in. This is the same
"throw away and rebuild" shape as the DeathLink service on reconnect.

`SocketClosed` is **not exactly-once**: one forced disconnect produced two events (the explicit
`DisconnectAsync` notification and the polling loop's close frame). The state machine needs a
session generation/idempotent transitions; otherwise a duplicate close starts two reconnect
workers.

### Discovery: the login call returns before the item replay

`TryConnectAndLogin` returns on `Connected`. The `ReceivedItems { index: 0 }` replay can arrive a
few milliseconds later (POC: `LOGIN_OK` at `10.223`, replay at `10.224–10.226`), so a snapshot of
`Items.AllItemsReceived` at login is not safe. Subscribe to `Socket.PacketReceived` **before**
login and buffer. Also, AP 0.6.8 sends no `ReceivedItems` at all when the stream is empty (fresh
slot: `items=0`, no packet); do not wait for one. This refines #17's "index 0 with an empty list"
wording. The raw packet stream is still the only ordered source; `ItemReceived` re-fires on every
replay and `AllItemsReceived` has no order contract.

### Discovery: blocking sends hang forever on a closed socket

`SendPacket` waits on a `TaskCompletionSource` that only the send loop completes, and the send loop
exits as soon as the socket is not open. On a disconnected session, both
`Locations.CompleteLocationChecks` and `Socket.SendPacketAsync` never completed (observed >4 s).
The production design is a dedicated sender worker with a bounded queue, raw
`LocationChecksPacket`s and `SendPacketAsync(...).Wait(timeout)`; on timeout, invalidate the
session and reconnect. `CompleteLocationChecksAsync` is not a completion signal either: it uses
`Task.Factory.StartNew(async ...)` and returns before the send. This is the single most important
reason the client needs a supervisor layer rather than direct calls from the UI/game code.

### Discovery: the implicit wss probe is visible to the server

`CreateSession(string host, int port)` builds an `unspecified://` URI and always tries `wss://`
before `ws://`. Against a plain `ws://` server that is a failed TLS handshake on every connect; AP
0.6.8 logs `connection rejected (400 Bad Request)`, and it adds a round trip. Use
`CreateSession(new Uri("ws://host:port"))` (or `wss://` when configured) and skip the probe.

### Decision: connection state is ephemeral; identity and cursor are not

Three layers, three lifetimes: the BepInEx config owns host/port/TLS/slot/password/tags
(machine-scoped); `Ap/ap-session.json` owns the seed/slot/team/game identity (namespace-scoped,
#6); the in-save `bbee_ap` ledger owns the item cursor (save-scoped, #17). Connection state is
never saved. A login identity that differs from the sidecar/save identity is a blocking condition:
do not apply items or checks. The library's login result is not the item authority; the #17
ledger is.

### Decision: thread model

Every socket callback (packet, close, error, open) is a background thread, and the POC confirmed
no callback ran on the Unity thread. The client copies packets into a `ConcurrentQueue`; a Unity
`Update` pump drains it with a per-frame budget and fans out to the #14 UI and the #17 applier
(same main-thread turn, then `ManualSave()` at the batch boundary). Connect and blocking sends run
on dedicated workers. `DataStorage` synchronous getters block up to 2 s and throw if called from
the packet thread, so use `GetClientStatusAsync`/`GetHintsAsync` or a worker. This is the same
constraint #14/#17 already documented for Puerts: no Unity/JS/save work on the socket thread.

### Runtime result

The POC connected, sent location checks, received live items, force-disconnected, reconnected and
replayed `index=0` with two items (one from an earlier console session, one from the POC's first
check), and logged every packet's thread ID and every main-thread drain. Console tests covered:
wrong slot (`InvalidSlot`), wrong game (`InvalidGame`), missing/wrong password (`InvalidPassword`),
too-old version (`IncompatibleVersion`), a server-down failure (`ErrorCodes=[]`,
`Errors=["Connection timed out."]`), an explicit `ws://` URI (no 400), a server restart with save
persistence (`Loaded save file with 4 received items`), and the closed-socket send hang. The POC
and its config/log folder were removed afterwards; evidence is outside the repo.

### Not verified

TLS/`wss://`, a live server kill while the in-game POC is connected (the forced disconnect covers
the same state path), a real AP world room, team > 0/multiple slots, high latency/packet loss,
large replays, plugin unload/reload, the DeathLink/hint/victory paths through the facade, AP
versions other than 0.6.8, and the legacy `SlotAlreadyTaken` path.

Deliverable: [`docs/discovery/22-archipelago-client.md`](docs/discovery/22-archipelago-client.md).

---

## 2026-11-23 — Issue #14: the V1 UI is uGUI, not IMGUI; native toasts/dialogs carry the feedback

### Result: the game UI is uGUI + TMP behind a custom `NOAH.UI.UIManager`

The game's windows are uGUI prefabs managed by `NOAH.UI.UIManager`: a `UIWindowBase`
C# component plus a `JsInjector` whose Puerts `BindingObject` binds the prefab to a JS class.
The manager owns the root canvas, the `WindowNormal`/`WindowOverlay`/`WindowBlackEdge` roots,
the window cache and 20 canvas sorting layers. The JS `UIUtil` is a thin wrapper over
`AcquireWindow`/`FindWindow`/`RecycleWindow`, and 829 TMP / 292 Image / 237 Button references
show the UI vocabulary. UI Toolkit is in the build but unused by the game UI.

There is **no mod UI pattern yet**: `Plugin.cs` is the bare BepInEx IL2CPP stub, with no
MonoBehaviour host, no UI, no config and no game-assembly references. The implementation
issue has to create all of it.

### Decision: do not use IMGUI for the overlay

The natural BepInEx approach (`OnGUI`) is wrong here. Unity composites Screen Space - Overlay
canvases **after** IMGUI, so an `OnGUI` panel draws behind the game's own HUD/menus exactly
where the AP status must be visible. Even if the game root happened to be Screen Space -
Camera (the manager has a dedicated camera and 20 sorting layers, so this is plausible), that
would be a build-specific accident. The V1 layer is a runtime uGUI canvas: a root
`DontDestroyOnLoad` `ScreenSpaceOverlay` canvas at `sortingOrder = 30000`, a `CanvasScaler`
using `UIManager.GetReferenceResolution()`, and TMP text with
`TMP_Settings.defaultFontAsset`. It needs no prefab, AssetBundle or JS `BindingObject`, so it
is immune to the game's prefab paths and window cache.

This supersedes the "IMGUI overlay" wording in discoveries 06 and 21; those docs now point
here. IMGUI remains a developer-only tool when the game UI is hidden, not a V1 surface.

### Decision: native toasts and dialogs, not a custom notification system

`WindowUtil.QueueMessages` already is a scene-safe, input-safe, deduplicating toast queue
(`MessageRoller` + `MessageSlot`, duration in seconds, 1 s minimum interval, fade). It is the
same channel the game uses for rewards and network tips. `DialogBox` (via
`WindowUtil.ShowDialogOK/YesNo*`) is the native modal, with gamepad navigation and an input
group stack. Using them keeps the game's look, input handling, localization of buttons and
scene behavior. `MessageTipWithAudio`/`ShowGuideMsgTip` is a guide/tutorial channel
(sets `ForbidConsoleInteract`) and must not be used for AP messages.

The custom overlay is therefore **display-only**: no `GraphicRaycaster`, no raycast targets,
no second `EventSystem`, no custom buttons. Decisions go through the native dialog. This
sidesteps the game's Rewired/`InputGroup` navigation, which a plain `UnityEngine.UI.Button`
does not participate in. A future interactive panel would have to join
`GamePlay.InputGroupRoot`/`InputGroup`, push a sort order and acquire a
`NOAH.Input.LockFlag` (`ScriptRequire` shows no indicator; `LogView` does).

### Discovery: the manager persists, the windows do not

`UIManager` is a persistent singleton (the `Loading` window survives a scene load), but
individual windows are cached, recycled and destroyed per scene. `FloatingUI` explicitly
clears all its children on `PreSceneUnload`, and the JS
`CloseAllFloatingWindowsOnSceneSwitch` recycles top `WindowNormal` windows whose name does not
contain `BattleUI`. The production rule is: root `DontDestroyOnLoad` canvas outside the window
system, `NOAH.Scene.SceneManager.PostSceneLoad`/`PreSceneUnload` listeners, revalidate/rebuild
on load, no cached `UIWindowBase`/`Transform`/scene object, and close the F1 panel/release
locks on unload.

### Discovery: a topmost overlay can sit above the native DialogBox

A root Overlay canvas at `sortingOrder = 30000` is above the game's canvases when its order
is higher and can also sit above the native `DialogBox`. That is the one real z-order trap:
a blocking dialog must be the topmost thing. The chip and F1 panel must hide whenever a
known blocking window is on top (`DialogBox`, `Loading`, `FullScreenMovie`,
`MessageTipWithAudio`, `PromptDetail`, `InputLock`) — **not** merely when
`UIWindowBase.Config.FullScreen` is true, because the title, save select, lobby and normal
menus are full-screen and must keep the chip. This also solves loading/movie overlap. The
exact game root render mode and the dialog layering are runtime-verification items.

### Decision: mod strings live in the mod; game names use the game's localization

The game's `LocalizationManager` has no safe public API for adding keys, and a reload would
drop injected entries. The mod ships `ui_strings.json` (embedded default + config override)
keyed by `LocalizationManager.Instance.Language` (observed `chs`) with an English fallback.
Raw toasts are formatted by the mod; game names (characters, resources) can use the game's
`ResourceUtil.GetName` through the JS bridge, and the AP world may publish display names in
`slot_data`.

> Superseded 2026-11-26: the mod UI is English-only (single `en` table, no `UI.Language`);
> see the newest session-log entry.

### Decision: the V1 surface is deliberately small

Title/save-select/lobby: a status chip (seed/slot/items/checks + colored dot). In-run: a
status dot and toasts; the text chip is off by default to avoid covering the Breed HUD.
F1: a read-only details/history panel for support. Native toasts for item/location/trap/
DeathLink/connection; native dialogs for DLC, adoption, fatal errors and victory. No
pause-menu injection, no per-slot save label (needs a `WidgetArchive` patch), no custom
interactive menu, no game prefab. The #17 replay never toasts; adoption shows one summary.

### Build constraints for the implementation

- `BepInEx.Unity.IL2CPP.BasePlugin` is **not** a MonoBehaviour; use
  `Plugin.AddComponent<ApUiHost>()` (it registers the type and puts it on `BepInEx_Manager`).
- The UI code needs interop references (`Assembly-CSharp`, `UnityEngine.CoreModule`,
  `UnityEngine.UI`, `UnityEngine.UIModule`, `Unity.TextMeshPro`, `Localization`) with
  `Private=false`, from the game's `BepInEx/interop` (or the local `dlls/` copy for IDE).
  Do not commit game assemblies or copy them to the output.
- The AP socket thread must only enqueue; drain on the main thread. The JS toast/dialog
  bridge uses `Eval<string>` (the #17 `Eval<object>` failure applies) and a static C# result
  bridge registered with `ClassInjector` for dialog choices.

### POC artifact: a pre-main-menu configuration screen

A throwaway `BbEeUiPoc` was built outside the repo (DLL `dist/BbEeUiPoc.dll`, final hash
`1df9fe7a…dfb693`) and **validated by the user** on 2026-11-23. It builds the runtime uGUI
overlay and a pre-main-menu configuration screen with **server URL / password / slot name**,
locks the game's UI/action input (reapplying `ScriptRequire | LogView` and disabling the
active `InputGroup`s while open), saves server/slot (never the password), shows a status chip
and calls the native `WindowUtil.QueueMessages` toast through an `Eval<string>` bridge. `F9`
reopens it on the title screen only (not the save select, lobby or a run). `F10` toggles a
modal **Received / Sent / Hints** log panel (`F11` cycles tabs, wheel scrolls) with
Archipelago item-type colours and a case-insensitive autocompleting hint search box; the
hint action is local and raises `PocLogUi.HintRequested`. `F7` simulates a received item,
which also exercises the native item toast. The top-right chip hides during a Breed run.

The interactive config screen is a deliberate POC extension beyond the proposed
display-only V1 surface: it tests text entry, pre-menu gating and input isolation. Production
can use the game's `UniversalTextInput` or a dedicated interactive-UI issue instead of
building a full custom input screen.

### POC validation and reusable constraints

The reusable implementation notes are in
[`docs/reference/14-ui-poc-implementation.md`](docs/reference/14-ui-poc-implementation.md).
The important constraints learned from the validated POC:

- **Runtime `Image` needs a sprite.** A null-sprite runtime `Image` rendered nothing; the
  blocker/panel/fields were invisible until a 1×1 white `Texture2D`/`Sprite` was assigned to
  every `Image` (plus an optional game UI material from the `InputLock`/`Login` windows).
- **A one-shot `ScriptRequire` lock is not enough.** The config opened at 20:37:21, the title
  loaded at 20:37:32 and cleared/overrode the lock. Use `ScriptRequire | LogView`, re-apply
  every ~50 ms while modal, and disable every enabled `InputGroup` with
  `FindObjectsOfType<InputGroup>(true)`; restore on close.
- **Breed detection has no C# `BattleBreedRun`.** Use
  `BattleBase.Cur.BattleContextBase.BattleJsClass.Contains("Breed")` for the chip hide.
- **F9 is title-only.** Require `SceneLogin` + `Login` and exclude `GameArchive`, `Lobby`,
  `DialogBox`, `Loading`, `GameSettings`.
- **Item-type colours and hint autocompletion** are client-side presentation only; the AP
  client supplies `PocItemType` and the candidate list, and the hint action raises
  `HintRequested` for the server.
- **The log is modal** for hint input; it blocks game input but not the game simulation.

### Validated / remaining production work

The user validated the configuration screen before the menu, black blocker, gamepad
isolation, config save/reload, title-only F9, item-type colours, log tabs/scrolling,
case-insensitive hint autocompletion (`Noe`), the F7 received-item toast, the Breed chip hide
and scene persistence. A final `PostSceneLoad` re-lock for an open modal log was added after
the test (safety fix, no feature change); the feature-validated build hash was
`ea0be12b…dd42d4`. The POC was removed from `BepInEx/plugins`, the POC config/log folder and
the throwaway source folder after validation; the reference document is the implementation
source of truth.

Remaining production work: the real AP session (#22) and packet-level item/hint feed,
server-side hint requests and found/not-found state, gamepad text entry, the native
`DialogBox` layering/blocking-window checks, localization strings, DLC/adoption/victory
dialogs, and a non-modal read-only log split.

---

## 2026-11-23 — Issue #13: traps are run curses, not combat buffs

### Decision: the trap lives in the run model, not on the player actor

The obvious API is `PlayerObj.BuffMgr.AddBuff(...)`, but it is the wrong lifetime. The actor is
rebuilt when the room stage changes, so a `BuffMgr` buff disappears at the next door; it is also
not tied to the run save. The game already has a run-level curse list:
`ModelBreedDungeon.buffInfo.sanDebuffsRound`, a list of `BuffRound { buffId, effectRound }`.
`BattleBreed.applySanBuffs()` expands `sanBuffsRound`, `sanDebuffsRound`, `eventBuffsRound` and
`eventDebuffsRound` into `PlayerTriggerNode`s at every `breedStageInit`, so a debuff added to the
model is re-applied room after room. The model is a `DataSaveWrapper` registered in the save, so
the curse also survives alt-F4/restore. This is the same list the game uses for shop/rest curses,
and the individual HUD reads it.

### Decision: use the game's own debuff pool, not arbitrary buff ids

`BreedDungeonSanBuffLevelConf` has 177 rows; only a small set is designed for the individual
curse pool. The positive pool 2 has 72 entries, the individual negative pool 1 has 15,
the team negative pool 11 has the same 15 plus three team-only debuffs, and the alternate
dungeon family uses pool 12 for positives. Starting from pool 1 gives fair, localized,
HUD-visible debuffs (MP recovery down, enemy HP/armor up, damage taken up, intermittent
damage, fewer rewards) with no death or progression lock. The 8501+ challenge/heat debuffs
(stun, HP-to-5%, "all negative effects") are out.

### Decision: the AP layer owns the duration

`sanDebuffsRound` is run-persistent: its `modeRound.effectRound` is 999 and neither
`UpdateBuffInfo` nor `UpdateSanBuffRound` decrements it. The game's room-counted list is
`eventDebuffsRound`, but the individual HUD does not display it. The chosen design keeps the
HUD-visible list and manages the room budget in the `bbee_ap` ledger: store `expiresAt`, remove
the AP-owned entry at the next room start, and let `applySanBuffs()` remove the stale San
trigger. The POC's tracked entry expired after two rooms (`TRAP_EXPIRED`), but the duplicate
POC bug below left one copy alive; the fixed script removes all owned entries (not re-run).

### Discovery: the two buffInfo containers can be the same object

The POC wrote the entry to both `ModelBreedDungeon.Instance.buffInfo.sanDebuffsRound` and
`BattleBreedRun.SilentInstance.dungeon.buffInfo.sanDebuffsRound`. In the test run they were the
same array, so the trap was inserted twice. The first removal removed one copy; the next room
still had the duplicate and the trigger survived. This is not only a cleanup bug:
`DungeonUtils.GetSanBuffConfByType` counts duplicate `buffId`s to derive the effect level, so a
duplicate `ShopPriceUp` or `HpRecoveryDisable` silently strengthens the trap. The implementation
must compare container identity, insert once and remove all owned entries.

### Decision: traps are deferred to the room-clear boundary

Applying on receipt would mutate the game from the AP socket thread and could interrupt a pause,
reward or shop window. The ledger queues trap items; buff traps are added inside
`ModelBreedDungeon.UpdateBuffInfo` at the room finish (before `BuildFinishRes`), so the
room-clear HUD/delta refresh confirms them and `applySanBuffs()` activates them in the next room.
Direct stat/resource traps are applied at the next `breedStageInit` postfix, when the new player
exists. Lobby, prep, other modes, results and `run.dungeon.finished` keep the trap pending. This
also makes the #17 adoption rule simple: historical trap items are skipped, not replayed.

### Decision: definitions stay in the mod

The world chooses the trap list and item names; the mod owns the game `buffId`, effect kind,
duration and severity in `traps.json` (embedded default + config override). Sending `buffId` from
the world would couple the seed to the installed game build; an unknown item is logged and
skipped.

### Runtime result

A throwaway `BbEeTrapPoc` dumped 177 level-1 buffs (pools 1/2/11/12 = 15/72/18/76), injected
`8016` (ShopPriceUp) into a Master Noel run (`100301`, dungeon `1002`), and observed the game's
own `applySanBuffs()` create `San` trigger `{id:80161, blessId:8016, source:8}` in the next room.
The tracked trap persisted across rooms and expired after two rooms; the duplicate bug left one
copy alive until the script was fixed. `8017` (HpRecoveryDisable) applied and was removed
cleanly. The POC used off-pool 8016/8017, whose localization keys are missing; the HUD showed
`Trigger_8016` and the game log spammed `[Localization] Missing localization: TriggerName_80161`
plus a `[Xlsx] BreedDungeonSanBuffLevelConf ... (buffId, level) 8016, 2` error from the duplicate
entries. The redeployed POC starts from the pool-1 list (8027 "More Damage Taken"), checks the
level-1 row and the localized name/description before injecting, and skips anything that would
render as `Trigger_<id>`. The 15 pool-1 entries all have readable names/descriptions. The first
POC was removed; the corrected POC is ready for a retest.

### Second retest: display fixed, list identity and HUD timing exposed

The first run's `Trigger_8016` symptom was a display problem, not an apply problem: `8016` and
`8017` are off the individual pool and have no `TriggerName_`/`TriggerDesc_` localization, so the
HUD falls back to `Trigger_<id>` and the log warns on every frame. A second POC injected pool-1
`8027`; the locale resolves to `More Damage Taken` / `Damage taken is increased by 30%`, so the
display fix is "use pool-1 ids and validate the localized strings before injecting".

The Xlsx error survived the first fix because the identity check was at the wrong level. In the
second run `ModelBreedDungeon.Instance.buffInfo` and `run.dungeon.buffInfo` were **different
objects** but their `sanDebuffsRound` properties were the **same array**; adding to both pushed
two rows. `GetSanBuffConfByType` counted two and asked for level 2
(`BreedDungeonSanBuffLevelConf ... (buffId, level) 8027, 2`). The production rule is to mutate the
model list as the single authority, dedupe by `buffId`, assign that array to the run copy, and
remove by `buffId` (the game can replace `buffInfo` between rooms).

The second run also explained the HUD delay: `BattleUISanBuffListTouch.RefreshSanBuffs` calls
`ReserveBuffs(sanBuffs, sanDebuffs, !this.init)`; the first call initializes the list collapsed,
and only the room-finish refresh (the second call) renders the names. Mid-room traps should call
`RefreshSanBuffsAndRoomBuff()` twice and show a `Trap: <name>` toast for immediate feedback, but
the clean design is to add the buff at the **room-finish boundary** so the room-clear refresh is
the confirmation and `applySanBuffs()` applies it next room.

The corrected POC now queues the trap, shows `Trap queued: …`, applies it inside
`UpdateBuffInfo` at room end, dedupes by `buffId`, removes by `buffId`, skips rows without a
level-1/localized display, and cleans the legacy `8016`/`8017` rows left by the first build
(POC-only). The final retest passed on a fresh Noel Master run: `TRAP_QUEUED` → room clear
`TRAP_APPLIED_AT_ROOM_END` → exactly one `8027` row → next room San trigger
`{id:80271, source:8}` → `TRAP_EXPIRED removed=true` after two rooms. The game log had zero
`BreedDungeonSanBuffLevelConf` errors and zero `TriggerName_80271`/`TriggerDesc_80271` warnings;
the HUD confirmation appears on the room-clear screen by design. The POC was removed from
`BepInEx/plugins` afterwards.

### Not verified

The 15 pool-1 debuffs individually beyond 8027, direct coin/time/San/MP traps, visual 8013/8014
and control 8026/8502, boss/final-reward rooms, alt-F4 restore, multiple slots, adoption and the
live AP stream.

---

## 2026-11-23 — Issue #17: the item cursor belongs inside the save

### Decision: the cursor is a property of the save, not of the installation

The issue's worst-case list (older save, rolled-back save, mod reinstall, seed change) all
come from one mistake: storing `lastAppliedIndex` somewhere that does not move with the slot
file. A config value or a `slot_<seed>_<slot>.json` can be ahead of the save; an older save
then silently skips the items it lacks, and a rollback silently skips the items the rollback
removed. Putting the cursor in the save makes "cursor ahead of the state" impossible.

The game has no free-text field in `DataSave`, but it does have `ModelClientCustomData` with
an `STClientCustomData` protobuf whose `customData` is a `map<string, bytes>` (field 16). It
is one of the 30 models serialized into the slot and all backups. A previous issue-5 AP save
decoded offline already contained the game's `customData` keys (`NewbieTutorial`,
`PveTeamMatch_SelectedFinalBoss`, `PvpPlayed`), which proves the container round-trips. A
new `DataSave.Message` type would not work: `ServerModel.Load` ignores unknown types and
`ServerModel.Save` only iterates the known model map, so the entry is dropped on the next
save.

### Discovery: every connect is index 0, and the library cannot dedupe it

`MultiServer.py` sends `ReceivedItems { index: 0, items: start_inventory + received }` at
login, on `Sync`, and when `items_handling` changes; `send_index` is per connection. There is
no client acknowledgement. The 6.7.1 helper tries to suppress replay duplicates with
`previouslyReceived.Contains(item)`, but `ItemInfo` has no `Equals`, so that is reference
equality and every replay item fires `ItemReceived` again. `AllItemsReceived` is also a
`ConcurrentDictionary.Values` snapshot, so it has no ordering contract. The robust consumer
is the raw `session.Socket.PacketReceived` + `ReceivedItemsPacket`, with an ordered in-memory
stream. This is the reason the issue exists: the high-level event is not an exactly-once API.

### Decision: cursor + prefix hash; desired state where possible

A count cursor is enough under a stable stream, but the server can roll back, a world can be
regenerated, and a save can be imported. Hashing the applied prefix `(item, location,
player, flags)` catches a changed order or a shorter stream before any item is applied.
For the items themselves, characters and potential lines are sets; currency and helpers are
grant-once counters (`expected total - already granted`, so spending is not refunded); traps
are queued by stream index. That makes a lost index survivable for progression and keeps
effect items exact-once.

### Decision: adoption is not replay

An existing save without the ledger may already contain effects from a previous AP history.
Replaying the full stream would duplicate them. Adoption rebuilds the progression sets, sets
the currency/helper counters to their stream totals without granting, skips one-shot
effects, sets the cursor to the current stream length and warns. A new save
(`ServerModel.Load(..., isNew=true)`) is the only case that applies the full stream.

### Pitfall: two copies of the client custom data

`ModelClientCustomData.Instance` is the serialized model; `DB.ClientCustomData.Value` is the
login mirror used by `U.SetClientData`, which posts the whole object. Writing only through
`ServerModel.SaveCustomData` leaves the mirror stale; a later game `SetClientData` can drop
the AP key. Writing only through `SetClientData` from a stale mirror can drop game keys. The
safe path is `SaveCustomData` + refresh `DB.ClientCustomData` from
`ModelClientCustomData.Instance.Copy()` in the same turn, then `ManualSave()`.

### Save ordering

`ManualSave()` is the synchronous `ServerModel.Save()`; `SaveData()` marks dirty and lets the
async autosave run. The async path serializes models with `setModelMessageAsync`, so it can
tear across models if a mutation interleaves. Apply state + ledger in one main-thread JS
turn and call `ManualSave()` once per batch. No write-ahead journal is needed: a failed or
missing save also loses the in-memory effects, so replay from the older cursor is correct.

### Runtime result: POC A passed

The `BbEeItemReceiptPoc` (outside the repo, removed afterwards) used a throwaway `Poc/`
save namespace and synthetic packets. The ledger survived a relaunch; the replay of the five
applied items applied **zero** (`REPLAY_SKIP cursor=5 stream=5`); a continuation applied
exactly one; gap and duplicate packets were dropped; a shorter stream and a changed prefix
hash blocked; adoption rebuilt the line set without replaying effects. `U.SetClientData`
after the write did not clobber `bbee_ap` (`CLOBBER_OK`), which validates the
`ServerModel.SaveCustomData` + `DB.ClientCustomData` refresh recipe.

The POC also found two implementation constraints:

1. **Install before the save select.** A fixed 25 s delay let the player reach the save
   select first. If the `LoadData` wrapper is missed, a new save cannot be distinguished
   from an existing one; the fallback must be adoption, with the starting character
   reconciled via `slot_data`.
2. **No `Eval<object>` in the C# pump.** Puerts failed with
   `MethodInfoStoreGeneric_Eval_Public_TResult_String_String_0`; `Eval<string>` works. The
   DeathLink/zone pumps should use `Eval<string>` (or a static bridge).

The fixed POC installs at `GameGlobal.IsReady` (retrying every second). Its timing check
logged `[POC] install` before `[IR] LOADED` and no `LOADED_POLL_LATE`, so the `LoadData`
wrapper saw the save load. The POC and its `Poc/` tree were removed afterwards;
`BepInEx/plugins` is clean again.

### Not verified

A live `ReceivedItems` stream/packet subscription, the socket-thread pump, the
autosave/`ManualSave` overlap, save import/inherit, multiple AP slots and server rollback.

---

## 2026-11-23 — Issue #12: DeathLink sends on the final death edge, never on `Quit(LoseQuit)`

### Decision: the send hook is the death event, not the run-end event

The obvious hook, `BattleBreedRun.Quit(LoseQuit)`, is wrong. Three code paths converge there:
a real death (`NotifyPlayerDie` → `NotifyBattleLose`), the API-error give-up
(`TipErrorAndQuit` → "YES"), and the internal forced loss (`MannulBattleLose`). The server
records all three as `dead=1`, so neither the game state nor the save can tell a death from a
deliberate give-up. The only edge that means "the player died" is
`BattleBreed.NotifyPlayerDie(dead, killer)` with `dead == Battle.PlayerSelf`.

Runtime feedback corrected one detail from the first draft: **the retail pause menu has no
"End" button**. It offers **Abort / Give up** (`GiveUpAsync` → `MenuQuit`) and **Return to
title** (`OnBackClick`). The `PDAssistant.OnEndClick` handler still exists and is the game's
internal forced-loss implementation, but it is not user-facing. The argument against sending
from `Quit(LoseQuit)` is therefore the API-error path and the internal forced loss, not a
player-facing button.

The C# equivalent is `BattleBase.NotifyPlayerDie(deadPl, killer, triggerScript)`. It has a
`triggerScript` flag that suppresses the JS death callback for cleanup paths, so a C# postfix
must filter it; the JS hook is only invoked when the game actually runs the death script.
Result: prefer the JS wrapper, keep the C# postfix for logging in the POC.

### Discovery: HP zero is not death, a reborn is

`ActorAttrMgr` has `RebornMax`/`RebornUseCount`/`RebornRemain` and `PlayerObj.Revive(pos)`.
The JS run code tracks the per-stage `RebornUseCount` delta (`stageReviveUsed`), and modes
without revives explicitly set `RebornMax = 0`. A death with reborns left is a revive, and the
game only calls `NotifyPlayerDie` when it is final. Sending on the first HP-zero frame would
broadcast a death that the game undoes; the wrapper avoids the whole problem.

### Decision: two forced-death methods, one per state family

In a live fight the right call is `BattleBreed.MannulBattleLose()` (double "n" is the game's
spelling). It adds `BattleWinProtect`, calls `TriggerBattleLose()`, hides the battle UI, plays
the dead effect, waits 2 s and calls `Quit(LoseQuit)`. It is a supported path, it never calls
`NotifyPlayerDie`, and it works regardless of HP/reborn/god mode.

In a rest/shop/event room, a room-reward selection or the boss-death show there is no fight to
lose (`BattleState == End`). `MannulBattleLose` is a fight death show and dereferences the
battle HUD, so the clean path is `BattleBreedRun.Quit(LoseQuit)` directly. It stops time, kills
the enemies, removes the player and runs `OnBreedQuitNormal(false)` → `SetDead(true)` + result
screen. It also bypasses `NotifyPlayerDie`.

The first run of the POC dropped rest/reward links; the user asked that they end in a death,
which the two-path design now does. The `run.dungeon.finished == false` guard is the boundary:
once the final reward is taken, the clear is secured and the link is dropped instead of
turning it into a loss. Before that, a death during the final boss show/reward is a normal
loss.

### Decision: the apply gate is the run, not the battle state

`BattleState` is `NotStart/Run/End`. The first version gated on `Run`, which excluded the rest
and reward rooms. The correct gate is `BattleClassName == "BattleBreed"` + a
`BattleBreedRun.SilentInstance` + `run.dungeon.finished == false`, then branch on `BattleState`
to pick `MannulBattleLose` vs `Quit(LoseQuit)`. Lobby, prep, other modes and the results screen
all fail the class/run check; a finished run fails the `dungeon.finished` check.

The fight path also checks the live self (`!Attr.IsHPZero`) and the HUD (`BreedUI`/`UIMain`)
because `MannulBattleLose` dereferences them. The non-fight `Quit` path does not need them.

### Decision: drop only when there is nothing left to kill

Queueing is still rejected (it would kill the player minutes later in an unrelated room), but
the V1 policy is no longer "drop outside a live fight". A link is dropped only in the lobby,
the prep room, other modes, the results screen, or after `run.dungeon.finished` became true.

### Decision: a received death is explicitly suppressed, not just structurally disjoint

Both input paths stop producing a local loss signal, so the loops cannot happen by construction. The
implementation still keeps an explicit marker: before the kill it sets `applying`,
`suppress` and `lastIncoming = { source, at }`; the `NotifyPlayerDie` wrapper refuses to enqueue
an outgoing link while `suppress` is true. The marker is cleared only after the run ends (the
battle class leaves `BattleBreed`), never on the death event itself. The
`DeathLinkService.lastSendDeathLink` check only filters the client's own bounce and is not a
substitute for this.

### Decision: the local message is not the AP cause

The AP `cause` is written for other games' clients and can be any sentence. The in-game message
is standardized: exactly `DeathLink received from {source}` (the sender's slot name). The cause
is still logged and sent in our own outgoing links.

### Runtime result (user retest)

The user retested every path that was not covered by the first run, except the boss path. All
passed: fight kill (`MannulBattleLose`), paused kill, rest/shop/event and reward selection
(`Quit(LoseQuit)`), pause **Abort**, pause **Return to title**, the production message
`DeathLink received from {source}`, natural-death send, and no echo from a DeathLink-caused
death. This also confirms the POC's `Quit(LoseQuit)` path produces the death result screen in
the non-fight rooms.

The boss-death / final-reward path is the only untested in-run state. It is the same
`Quit(LoseQuit)` receive path as the rest/reward rooms; the untested part is the
`run.dungeon.finished` boundary at the final reward. It is an implementation acceptance test.

The POC was removed after the retest; `BepInEx/plugins` is clean again.

### Not verified

* boss-death show / final reward selection and the `dungeon.finished` boundary;
* reborn/HP-zero ordering (a revive must not send) — not part of the retest;
* the exact C# call sites of `NotifyPlayerDie` with `triggerScript=false`;
* alt-F4 during the 2 s kill window and the restore prompt;
* the real server bounce/echo (the POC injects locally; #22 owns the socket);
* Team/Co-op Breed (gated by class name; not tested).

---

## 2026-11-23 — Issues #8/#9/#10: boss/clear/victory detection is a filtered room+quit signal

### Decision: a boss location is one of three named bosses, not every boss room

The first reading treated `Boss`/`FinalBoss` room types as the boss locations. The runtime
POC showed a Master run with five boss rooms: Sweeper, Serpent of Destruction, Arakune,
NAN-FIRE BITE and Susanoo. Only Susanoo is in the V1 list. The location set is therefore a
whitelist of `SceneStageBase.BossId`: Susanoo `503301` (family `5033`, `boss_su*`),
Take-Mikazuchi `503601` (family `5036`, `boss_ta`) and Izanami `503401` (family `5034`,
`boss_mi`). `boss_leiji` is Reki `353201` and `boss_ph` is Nine the Phantom `503701`; both are
out of V1. The room-finished signal (`CheckFinishSpecialRoomTarget` →
`UpdateDungeonBossRecord`) remains the right edge, but it must be filtered by `BossId`.

### Decision: a clear is a winning quit plus a finished final phase

`BattleBreedRun.Quit` has four modes. `WinQuit` and `Phase6FinalQuit` are the only successful
ones; `MenuQuit` is a manual give-up and `LoseQuit` is death or a fatal API error. The client
may still show `dungeonFinished=0` at the `Quit` edge because the server rounds the phase in
the same tick, so the clear test is `dungeon.finished || (currentPhase >= maxPhase &&
curPhaseInfo.finished)`. The server re-derives `finished` in `BreedDungeonBalance` and only
then writes `finishTimes`; that is the persisted proof.

Do **not** hook `OnBreedQuitNormal(true)` alone: `RestoreFromHalfWay` calls it with `win=true`
when loading an already-cleared final phase. Report at `Quit` and adopt the restore explicitly,
deduping in AP state.

### Decision: victory is an AP status packet, not a game flag

The official `Archipelago.MultiClient.Net` session exposes `SetGoalAchieved()`, which sends a
`StatusUpdatePacket` with `ArchipelagoClientState.ClientGoal` (status 30). The goal tracker is
separate from the clear location: track the set of distinct `actorId`s per seed+slot, send the
clear location first, then send the goal once when the set reaches 3. On reconnect, read
`DataStorage.GetClientStatus(slot)` and never resend if the server already has `ClientGoal`.

### Runtime result

The POC confirmed the clear, death and manual-quit paths on one Master run with Noel
Vermillion (`100301`):

- clear: `RUN_CLEAR`, `SERVER_SET_DEAD dead=0 finished=1`, `SERVER_RUN_RECORD finished=1`;
- death: `LoseQuit`, `newDead=1`, `finished=0`, `SERVER_RUN_RECORD finished=0`;
- pause-menu quit: `MenuQuit`, `manualQuit=1`, no record;
- tracker: `{"cleared":[100301],"victorySent":false}`.

God mode was needed to make the clear practical. Two POC bugs were found and fixed: (1) every
actor is a `PlayerObj`, so the first version blocked monster damage too; the fix checks
`PlayerObjType.MainHero` / `IsMonster`; (2) F8 was polled inside the 1 Hz POC tick and missed
the one-frame key event; it now polls every frame and keeps a `godmode.off` file fallback.
Session 3 confirmed `GODMODE toggled ON/OFF (F8)`.

The victory plumbing was exercised without another run: with `cleared=[100301]` and
`VictoryThreshold=1`, the next launch logged `VICTORY_REACHED ... source=load` and persisted
`victorySent=true`; two reloads then logged `victory already sent (load), no resend`.

The POC was removed afterwards; the evidence is archived outside the repo. The reusable God
mode write-up is [`docs/reference/god-mode.md`](docs/reference/god-mode.md).

### Not verified

Take-Mikazuchi/Izanami kills at runtime, the real 3-distinct-character count, restore adoption,
timeout and alt-F4. The real AP socket call waits for `#22`.

---

## 2026-11-22 — Issue #11: Potentials have no unlock flag; the offer list is the gate

### Result: there is nothing to "unlock"

The first assumption to test was that a potential has an unlock flag somewhere in the save.
It does not. `BaseActorPotentialConf.unlockTotalCount` exists only in the protobuf schema,
`new` is a content-version marker, `invalid` is static, and `potentialSelectList` is an
"ever obtained" history used by the collection UI and completion tasks. Within a run, the
only ownership is `FesActor.potentials`; between runs, nothing persists. AP must therefore
own the potential unlock set. The AP client already keeps the received-item list, so no game
save write is needed; the mod only has to expose that set to the server JS environment.

### Decision: `(actorId, orderId)` is the line, and one item unlocks one line

Every `orderId` group shares one potential name/icon, and the in-battle HUD groups owned
potentials by `orderId[0]`. The table has 171 normal lines and 17 damage lines (`orderId 99`,
"Potential Unleashed"). One item per **normal** line is the chosen granularity: 171 items,
matching the game's own display unit. The damage lines are left as a separate policy
question because `fillDamagePotential` uses them as an offer filler, not as a normal sampled
row. Keeping vanilla `preLabels` inside a line preserves the rank sequence; 35 cross-line
references need the world to unlock the prerequisite line (or the mod to add a closure), and
6 `preLabels` are not potential ids and must be treated as satisfied.

### Decision: filter the server candidate pool, not the UI

`ModelBreedDungeon.refreshPotentialReward` builds `stageSelectRewards` via
`OrderPotentialRandomGenerator.RandomAllOrderPotential`; the client only renders that list
and sends back a card index. Hiding cards after build would leave the locked ids in the
server list and a direct request could still select them. The recommended hook is a temporary
`ActorPotentialPool` swap around `RandomAllOrderPotential` with a `finally` restore: it keeps
the vanilla `preLabels`/fallback logic, and `CanPotentialRandom`, shop, rest-room and refresh
all see the same pool. `fillDamagePotential` must be wrapped separately because it reads
`ActorDamagePotential` and bypasses the pool entirely.

### Discovery: the layout is fixed at three cards

`BattleChoosePotential` binds the prefab's `ListPotential` children once; `GetIndexArray`
supports 3, 2 and 1 rewards and the empty slots use the `ImgPotentialityPanel4` texture.
Never pass 0 rewards: `ShowPotentialDetail` would index `GetStrategy(-1).bless[0]`. The server
sample count is `Misc.potentialRandomMisc.potentialRandomCount = 3`, so the prefab matches the
sampler. Empty unlocked pools are safe at the room/device level because `CanPotentialRandom`
prevents the Skill reward from being generated.

### Verification

A throwaway `BbEePotentialProbe` (built outside the repo, removed afterwards) wrapped the
sampler, `refreshPotentialReward`, `BattleChoosePotential` and `FesActorUtils.Generate`, and
ran a read-only self-test that temporarily restricted Ragna's pool to one line.

Runtime confirmed the important trap: with the pool restricted to Inferno Divider and no
current potentials, the offer was `[5303,5340]` with `damageLeaked=true`; with `5303` owned
it was `[5305,5334,5306]` and no damage row. A live Noel run had `potentials=[]`,
`rewards=3`, `slots=3`, `locks=[0,0,0]`, and the UI logged trigger ids (`5502 -> 55021`)
rather than potential ids. The full log is in discovery 11 §9.3.

A second `BbEeForceDashPoc` replaced the Noel sampler result with `[5521,5522,5523]` (the
three pre-free Dash rows); the live offer logged `rewards=[5521,5522,5523]` and
`ui.set ... slots=3 ids=[5521,5522,5523]`. The visible cards were all Dash, proving that the
server sampler is the point to control; the production filter still needs to exercise the
temporary pool swap and AP line set, which the POC deliberately did not.

### Not verified

A live 2-card or 1-card window (only the sampler result was observed), a live offer after the
AP filter is enforcing, ICEY/Prisoner `init` rows, and the Dead Cell/Explore/PvP/ICEY
potential paths. They are implementation/acceptance tasks, not design blockers.

---

## 2026-11-22 — Issue #3: A character unlock is a paid conversion; the client sees a mirror

### Result: one save model, two states

Ownership is a single key in `ModelPlayerNewBaseActorPack.baseActorPack.dict`
(`STBaseActor {id, timestamp}`). The UI never reads that model: it reads `DB.BaseActor`, a
client mirror that `RC.Init` builds from the login response and `RC.UpdateChanges` updates
from change packs. The runtime POC made the split visible: a vanilla conversion applied
through the handler put `100101` in the server pack while `DB.BaseActor` still had 3 entries
and `100101` stayed `fake` in the hero-select seed. The save persisted `100101` anyway.
This is the reason discovery 19's warning about `RC.UpdateChanges` exists, and the reason the
AP grant helper must apply the change pack explicitly after login.

The `unlockType`-based skin helpers (`CheckAvatarSkinRecordWithBaseActorUnlock*`) are dead in
this build; PC goes through `ContentUnlockConf` tags.

### Decision: block the conversion handler, not the UI

The hero select's `CheckCanUnlock`/`CheckHeroCanUnlock` are display helpers. The server
handler performs no ownership or DLC check and is reachable directly. Blocking
`HandleApiResourceConvert.prototype.post` for any conversion whose result contains a
`BaseActor` stops the cost and the grant in one place and still returns a normal error to the
UI. The UI check stays as a convenience only; `HandleApiResourceConvertStatus` can be patched
to report `ok=false` for polish.

The alternative — hiding the unlock button — was rejected: the request is a plain local API
call, and discovery 21 already showed the UI is not a server-side gate.

### Decision: firewall `AddResource` with an allow flag, not a reason

`CheckActor` (installed DLC), `HandleApiRemoteUnlockBaseActor` (`RemoteServer`) and the GM
skip helpers (`Gm`) all reach `AddResource` with different reasons. Filtering a specific
reason would leave the others open; a module-level `__apActorGrant` flag around the mod's own
grant covers every non-AP path and keeps the `CheckActor` revoke branch, `CostResource` and
the conversion's legitimate side effects untouched. The runtime duplicate test also showed
that `ChangeBaseActor` already ignores an existing actor (`delta = 0`, no `transfer` list in
this build), so the AP layer only needs its own dedupe for UI noise.

The token firewall and login cleanup from discovery 05 remain necessary: without them the
hero select has something to spend even if the conversion fails.

### Discovery: the "StateLimit" row is a persistent one-time purchase

All 17 character rows in `ResourceConvertConf` are `StateLimit` with `maxConvertNum = 1`;
`HandleStateLimitConvert` counts conversions in `extraState.resConvertState[actorId].callNum`
and the saved slot keeps that count (the POC saved `100101: 1`). The AP grant bypasses the
counter, so it must not rely on it for idempotency — check `GetBaseActorCount` instead.

### Discovery: the unlock side effects are small on PC, but real

`ChangeBaseActor` fires four side-effect calls. On PC: `GetMbaseActor` has no task rows;
`UnlockP0BaseActor` matches only task 3059 (ICEY, linkage achievement, no reward — observed
`1 → 2` at runtime); `UnlockMbaseActor` matches only the Mobile quest 1006; owning Platinum
grants its `BASEACTORUNLOCK_PT` avatar/skin; 4 music tracks unlock at 5/8 owned non-special
actors. An AP grant should keep these side effects, because they are the vanilla behaviour.

### Decision: potentials are a separate problem

There is no persistent potential unlock. The offer pool is the static
`BaseActorPotentialConf`, filtered per run by the run's own labels; the only persistent
structure is the per-actor "ever obtained" history, used for UI history and completion
tasks. An AP potential item cannot set a flag — it must intercept the offer pool or grant
into the active run — so it gets its own implementation issue instead of widening #3.

### Verification

A throwaway `BbEeCharacterUnlockPoc` (built outside the repo, removed afterwards) used the
`Ap/` namespace and a one-shot test at `GuideManager.GetStatusFromServer`, after `RC.Init`:
A) vanilla conversion of `100101` with the block off — server unlock, client mirror
unchanged; B) vanilla conversion of `102901` with the block on — refused, token intact;
C) AP-style grant of `103701` — `db=4`, `fake103701=owned`, task 3059 `1→2`; D) duplicate —
`delta 0`, one actor. The persisted `Ap/Save/1` held
`100101/100401/101401/102201/103701`, `4001 = 1` and `resConvertState[100101] = 1`; the
vanilla `Save/` files were untouched. The test tree is `Ap.issue3-test-20261122`.

### Not verified

A real UI click on the unlock button, a DLC AP character grant, the 5/8 music threshold at
runtime, Platinum's avatar/skin at runtime, non-Steam platforms, and the AP item receipt
itself (no client yet, #22). All are implementation/acceptance tasks, not design blockers.

---


### Result: the corrected starting state

The issue assumed Hibiki is unlocked by default. The real fresh-save state is:

* **No character is granted** on retail PC. `PlayerInitRes` has 45 rows, but every
  `BaseActor` row is gated by `TrialVersionContent`/`DemoVersionContent`; the only PC row
  (`PlotDialogue1`) grants a plot fragment, 200 coins and an `Item 4001` with **no count**.
* **The tutorial Hibiki is a fixed battle hero.** `window/login.js` creates
  `BattleContextBase { HeroID = 102901, BattleJsClass = BattleTutorial }`. A fixed hero is
  not an owned actor, so the character select still shows Hibiki locked afterwards.
* **The starting token is quest 1's reward.** `QuestConf` id 1 (`NpcDialog`, reward
  `Item 4001` ×1) is taken by `GetCurrentQuestInfo` and handed in by the intro sequence
  (the forced lobby plot dialogue / quest refresh). This is the "1 character unlock token at
  the start".
* **Installed DLC characters are the only real default unlock.** `CheckActor` grants every
  actor whose `contentTag` is unlocked and `needInit=true`; on the test profile that was
  Rachel/Hazama/Bullet. Naoto was not installed.

The table data was extracted read-only from the game bundles (UnityPy in Docker, outside the
repo) and decoded with the game's own `gen/pbdef.js` schemas. No game asset was added to the
repository.

### Decision: filter at `ModelPlayer.AddResource`, not after `CheckActor`

`CheckActor` grants DLC actors through `AddResource(PlayerInitialize, …, BaseActor)`.
A wrapper that deletes the new actors after `CheckActor` would still let `ChangeBaseActor`
fire `GetMbaseActor`/`UnlockP0BaseActor` tasks and the `UnlockMbaseActor` quest target.
Filtering the `AddResource` call prevents the grant before those side effects and leaves the
`else` revoke branch untouched. The same firewall drops `Item 4001/4091/4092` from any
source.

The mod's own grant must use a reason the firewall does not drop; the POC used `Gm`.
`CostResource` is separate, so legitimate costs are unaffected. The character conversion is
blocked separately (#3).

### Decision: clear currency at login; save creation is not enough

Quest 1 is handed in during the lobby intro, after `ModelPlayer.Login`. A one-shot cleanup
when the AP save is created would miss the token. The POC added a `Login` postfix that
deletes `4001/4091/4092` from `itemPack.dict` and then grants the AP starting character.
The login response (`BuildResponse`) copies the split packs after the postfix, so
`DB.BaseActor` sees the new actor without an extra change pack. A grant made **after** login
still needs `ResourceChange.RC.UpdateChanges` (discovery 19).

### Discovery: zero characters is a deliberate UI dead end

`ActorUtil.GetListSeedHero` marks every unowned actor `fake`; `SceneUIHeroSelect.PrepareData`
selects the first non-fake actor, else index 0. `GetBaseActorUnlockState` reports
`locked=true` for a missing `DB.BaseActor`, so the UI hides `BtnConfirm`/`BtnFight` and shows
the unlock button. A fresh AP save without the starting grant cannot start a run. Also,
`BreedDungeonEnter` does **not** check ownership, only the DLC content tag; the client
`DB.BaseActor` is the ownership gate.

### Decision: two starting-character options, no vanilla default

The V1 "default (Hibiki)" option is removed: it was based on the tutorial hero and there is
no vanilla default character. Only **Random** and **Player chosen** remain; both are the same
mod path, with the world publishing `slot_data.starting_character`. Hibiki is a normal
choice, not a default.

### Verification

A throwaway `BbEeCharacterDefaultPoc` (built outside the repo, removed afterwards) enabled
the `Ap/` save namespace and installed the `AddResource` firewall, `Login` cleanup + grant,
tutorial skip and `ApiResourceConvert` block. The old #6 `Ap/` tree was moved aside first.

Runtime log: `4001` count 0 dropped, Rachel/Hazama/Bullet dropped, `pre-owned=` empty,
`grant-start:102901`, `owned=102901`, `analyzer=0`, `tutorial-skip`, then quest 1's
`4001` with `reason=680` (Quest) dropped. The persisted `Ap/Save/1` decoded to only
`102901` in `baseActorPack`, an empty `itemPack`, `quest1=Reward`, `GuideNewbie=1`, and a
started newbie run (`ModelBreedDungeon.baseInfo.actorId = 102901`, dungeon 1000, Normal,
phase 1, not finished). The vanilla `Save/` files were untouched. The test tree is
`Ap.issue5-test-20261122`.

### Not verified

Adoption of a save that already owns characters, a DLC character as the starting character,
non-Steam platforms, and a screenshot-level check of every locked portrait. These are
implementation tasks, not blockers for the design.

---

## 2026-11-22 — Issue #21: DLC ownership is a real hard gate; `CheckActor` also leaks installed DLC

### Result: the entitlement API is local and cheap

DLC is not a separate account flag. `ContentUnlockUtil.CheckTag` handles
`EResourceUnlockType.Dlc = 4` with
`U.GetSingleton(csharp.SdkManager).IsDlcInstalled(BigInt(param))`. On Steam this is the
Steamworks `BIsDlcInstalled` check, i.e. **owned and installed**; Steam has no owned-only
query. `U.GetActorDLCId(actorId)` picks the per-platform id from `BaseActorConf`
(`steamDlcId`, `wegameDlcId`, `nsDlcId`, `psDlcId`). A read-only in-game probe confirmed
the four Steam ids and their install state, so the mod can do this check itself at the
title screen without touching the save.

### Mapping and enforcement

The four PC DLC characters are Rachel `100401` (Steam `3085820`), Hazama `101401`
(`3422870`), Bullet `102201` (`3681910`) and Naoto `103101` (`4212180`), each with a
`DLC_*` content tag (`DLC_RC/HZ/BL/NT`) and a WeGame/Taptap twin. The Steam ids are real
store apps (confirmed against the Steam store).

`ModelPlayer.CheckActor` is the save-side enforcement: it grants any DLC actor whose
content tag is unlocked and `needInit=true`, and deletes an owned actor whose tag is
locked. If the deleted actor is the active Breed/Explore/Boss Rush actor, the run is
cleared. `BreedDungeonEnter`, Boss Rush and Challenge then reject a locked actor with
`EErrorCode.Dlclimit = 650`. The hero select refuses to spend `4001` on a DLC actor, but
the `ApiResourceConvert` server handler has **no** DLC check, so a direct grant bypasses
the UI and is revoked later.

### Decision: block at connect, split YAML validation and runtime verification

The AP server cannot see the player's store account, so the world cannot verify
entitlement. The world can only validate a self-declared `dlc_owned` list at generation
time and publish the included DLC characters in `slot_data`; the mod does the authoritative
check before creating/loading the AP save. Default is a blocking native dialog (see #14)
plus a warning log, because a missing starting character makes the seed unplayable and a
missing character item can make it unwinnable. Remediation: install the pack and restart, or
regenerate without those characters.

### Discovery: installed DLC auto-grants characters, which conflicts with AP items

`CheckActor` grants every installed DLC character on login, independent of the AP item
stream. That is vanilla behaviour (buying the pack should give the character), but it means
installed DLC leaks characters into the AP pool unless #3 blocks the `needInit` grant or
the seed excludes DLC characters. Conversely, an AP-granted DLC character is deleted at the
next login if the pack is missing. #21 therefore supplies both the ownership check and a
cross-issue constraint for #3/#5.

### Trap: `lockByDlc` is not "DLC missing"

`BattlePrepareUtil.GetBaseActorUnlockState` sets `lockByDlc` from `unlockType == Dlc`
without calling `IsDlcInstalled`. It is true for every DLC actor until granted, even when
the pack is installed. The missing-DLC signal is `ActorUtil.IsDlcLock(actorId)` (content
tag) or `!SdkManager.IsDlcInstalled(GetActorDLCId(actorId))`. The probe showed exactly that
on one screen: Rachel/Hazama/Bullet `lockByDlc=true` at the title but `isDlcLock=false`;
Naoto both true after login.

### Platform caveats

Steam/WeGame/PS/Switch use `GetActorDLCId`; Taptap PC uses ids in `ContentUnlockConf` and
`GetActorDLCId` does not handle it. Xbox PC has no per-actor DLC field: the
`XBOXPC_Phy_BASE_NOT_INIT` tag has no DLC condition and may unlock the actor by itself.
Mobile/Ohos bypass DLC conditions entirely (`IsOhos` short-circuit). `DLCIdToPlatformDLCIdConf`
is console SKU metadata (`GREATACTGAMEDLC1`…), not PC ids. `IsDlcInstalled` is a generic
platform licence check; it returned true for small ids that only exist in Switch rows, so
only evaluate ids from platform-matched rows.

### Verification

A throwaway `BbEeDlcProbe` (read-only, outside the repo, removed) dumped the tables,
`SdkManager` state and `IsDlcInstalled` results on Steam. Confirmed: Rachel/Hazama/Bullet
installed, Naoto not; `DLC_NT` unlock false and `isDlcLock=true`; the save owned the three
installed DLC characters and not Naoto; `DLCIdToPlatformDLCIdConf` has only console rows;
`CheckShowDlcOurchaseBox=true`. Output stayed outside the repo.

### Not verified

WeGame/PS/Switch/Taptap entitlement, the Xbox PC tag path, a fresh save with a missing DLC,
and the `Dlclimit` rejection end to end (it was reasoned from the code; the probe was
read-only).

---

## 2026-11-22 — Issue #19: the Breed loop is story-free; the character economy is the real conflict

### Result: story does not gate the Breed loop

The issue assumed that modes, menus or systems could be locked behind story progress. In
this build they are not. Runs, save slots, the character menu, the potential selection and
the Normal/Master modes do not read quest or dialogue state. The only lobby locks on a
fresh save are `F02R` (playable bounds on the newbie side), `F1_2Achievement` (a camera
region) and `PlotFragmentLock` (story drop boxes). The run entrance, mode pedestal and prep
teleporter are on the reachable side of `F02R`.

Consequence: the V1 story bootstrap is **empty**. The only mandatory story bypass remains
the tutorial skip (#4). This is a discovery result worth keeping: it removes a whole class
of risky save writes from the implementation.

### Decision: do not write quests or dialogues in the boot path

`ModelQuest.HandIn` is the game's own completion path, but it grants the reward list. Ten
quests award `Item 4001`, the Prototype Analyzer used to unlock characters. A story
fast-forward would therefore hand out free character unlocks behind the AP item stream —
exactly what #3/#5 must prevent.

Other traps found:

* `ModelQuest.QuestDebug`/`QuestOutput` are **empty stubs on PC**, so the GM "skip life"
  button only marks dialogues; its quest loop is dead.
* Setting a quest to `Finished` is not stable: `copyCorrectQuest` demotes it to
  `InProgress` on the next login when its targets are unmet. `Reward` is stable.
* Setting one late main quest to `Reward` makes `CheckQuestStatus` force-finish and
  **hand-in** every earlier main quest on the next login (with rewards).
* `FinishAllDialogue` is real but all-or-nothing: it marks all 312 rows (including console
  content), loses `result`/counterpart/group data, and the force-mutex cleanup can delete
  some entries.

### LobbySwitchConfig is the only lobby gate, and two of its rows are dead

The table has 12 PC rows. `LobbySwitchOpType.EnterBreedLock` and `HeatSystemUnlock` are
supported by the code but never used, and `LockHeat` has no reader. Rows 104 and 107
reference guide ids `BreedPrep1`/`HeatMenuOpen` that do not exist, so they never apply.
The remaining rows gate `F02R`, the `F1_2Achievement` camera region, the ending door, a
light and plot-fragment drops.

The floor-2 elevator is separately gated by
`Misc.lobbySceneMisc.elevator2fRequireTask = "8_3|8_4"` (quest 8 finished/rewarded). It is
on the story side of the `F02R` clamp.

### F02R is a newbie-side clamp; the run side is reachable

`BattleLobbyLockSwitch` clamps the player to `x >= -9.5` while `F02R` is locked. The
runtime geometry (tested save) puts the elevator at x ≈ -36.7 and the run switch, mode
pedestal and prep teleporter at x ≈ 32 / 20 / 151. They are on the reachable side, and the
clamp snaps a left-side avatar spot to -9.5 instead of stranding it. The `BoundsNewbie1`
region itself is absent on the current lobby stage, so the clamp is what does the work.

This is code + geometry evidence; a functional run-start test on a fresh AP save is still
the acceptance check for the implementation issue.

### The real conflict is the Prototype Analyzer economy

Characters are not story unlocks and are not granted by quests/tasks:

* character unlock is the prep-room hero select → `ApiResourceConvert` → `ChangeBaseActor`;
* cost: `Item 4001` ×1 for default characters, `4091` for ICEY, `4092` for The Prisoner;
* the four DLC characters are gated by DLC ownership (`unlockType=4`), and `CheckActor`
  grants/revokes them from their content tags on login;
* ten quests award `4001`; no quest or task reward grants a `BaseActor`; task rewards are
  skins/decorations/music only;
* the vanilla first character is quest 1's analyzer. `RecoverPlayerStatus` adds another
  analyzer after quest 5 if the player has exactly one actor and none.

The mod must intercept the conversion path and the analyzer sources, and #5 must supply the
starting character. Potential lines are independent: the offer pool is the static
`BaseActorPotentialConf` filtered by `preLabels`, with no story or account-level unlock
state.

### Modes and heat are record-derived

`InitDungeonMode` re-adds Normal at every login and Master/Expert from the heat record;
Expert requires max actor heat ≥ 50. `FixModeHeat` overwrites `modeMaxHeat[Master]` with
the max actor heat at every login. `EXPERT_UNLOCK` is a task-visibility tag, not the
expert-mode gate. This is #20's area, but it means a one-shot `modeMaxHeat` write would be
lost.

### No completed-save path

`ServerModel.CreateInitDataSave` creates an empty save. `ArchiveStrategy.InheritArchive` /
`ServerModel.Inherit` copy fields listed in `ArchiveInheritFields` (19 models, including
characters and records) — it is the save "Inherit" action, not a story skip, and it would
duplicate AP-controlled progression. `STPlayerBase.gameFinished`/`newGameRound` exist but
have no reader.

### Probe lesson: ContentUnlockUtil is its own export

The first probe resolved `ContentUnlockUtil` as `U.ContentUnlockUtil` (undefined), the same
mistake as discovery 04 §9.4. It also missed `Misc.lobbySceneMisc`. A second read-only run
fixed both and added map geometry, `ResourceConvertConf` and the real
`GetTotalBreedTimes()`. Lesson: when a table evaluation returns an empty object, check the
module export path before trusting the result.

### Verification

Read-only probe (`BbEeStoryGateProbe`, removed): 14 tables, live state and gate replay in
one session, plus a pre-login snapshot. No game state was written. The plugin folder is
empty again. Details and numbers are in `docs/discovery/19-unlock-game-features.md` §4.

### Not verified

Fresh vanilla save (the user chose the existing-save probe), `FinishAllDialogue`, the
`HandIn` cascade and console/Team paths were not executed; they are reasoned from the code.
The fresh-save `F02R` reachability is code + geometry, not an end-to-end run start.

### MVP validation: the fully open lobby works on a 0-run save

After the discovery, the user asked for an MVP with three acceptance criteria: a new save,
the tutorial skipped, and all features available on entering the lobby. The "minimal V1
loop" variant (no story writes) would leave the station's story side locked, so the MVP
implemented the **targeted-write** fallback instead and answered the stronger question.

The throwaway `BbEeStoryFreeMvp` plugin patched `GuideManager.GetStatusFromServer` and, only
when `normal_try_times === 0` (so an existing save is never touched):

1. skipped the tutorial (discovery 04);
2. wrote the main chain `[1,2,3,4,5,6,61,7,8]` plus side quest `2000` to `Reward`
   **directly**, creating missing entries, never `Finished` and never `HandIn`;
3. marked dialogue `30000` finished;
4. refreshed the client quest DB with `QuestNetWorkHandler.GetQuests()`;
5. granted Hibiki only if the save owned no actor (not exercised: the test save already
   owned 3);
6. patched `GuideUtils.GetTotalBreedTimes` to `max(1, value)` for the mode pedestal;
7. let the autosave persist.

Result on the 0-run save: `GuideNewbie 0→1`, quest 8/2000 `0→4`, dialogue 30000
`false→true`, `GuideLockStatus.LockParts=[]`, `LockPlotFragment=false`,
`GetTotalBreedTimes 0→1`, **`Item 4001` 0→0**, lobby `Test/Capital_F1_2`. The user
confirmed the in-game acceptance (station open, run/prep, character select, potential
selection, pedestal).

### Why the MVP changed the implementation notes

Two facts learned at runtime were not obvious from the discovery:

1. **The client quest DB is stale at the seam.** `Login.OnLoginSuccess` calls
   `QuestNetWorkHandler.GetQuests()` *before* `GuideManager.GetStatusFromServer()`, so a
   quest write at the seam is invisible to `LobbySwitchConfig` until `GetQuests()` is
   called again. Without it, `F02R`, the elevator and `F1_2Achievement` stay locked.
2. **A server-side character grant does not update `DB.BaseActor`.** The change list
   returned by `AddResource` must be applied with
   `ResourceChange.RC.UpdateChanges(list)`, or the hero select still sees the actor as
   fake.

A POC bug worth remembering: `ManualSave` is an instance method, and the POC called it on
the class (`saved=false`). The autosave still wrote slot 2, but the implementation must use
`TsDataSaveManager.Instance.ManualSave()` (or `SaveData()`).

`CheckQuestStatus` did not cascade because the chain was written in order to `Reward`; it
skips quests already in `Reward`. No `HandIn` ran and no analyzer was granted. The pedestal
only needed the `GetTotalBreedTimes` wrapper; no run record was faked.

Caveats: the test slot was not character-empty, so the Hibiki branch remains to be tested;
persistence across a relaunch was not explicitly re-checked (the save file was rewritten by
autosave). The POC was removed and `BepInEx/plugins` is clean; evidence is outside the repo.

---

## 2026-11-22 — Issue #4: The tutorial is the first guide, not a mode

### Decision: the tutorial flag is guide progress, not a tutorial record

There is no `TutorialCompleted` boolean. The scripted battle (`BattleTutorial`, fixed hero
`102901`) is the first entry of the **guide** system, and the login gate
(`Login.enterLobbyAct91Plot`) reads `GuideManager.GetGuideProgByIndex("GuideNewbie")`.
The authoritative flag is therefore `ModelTutorial.tutorialSteps["GuideNewbie"] = 1` in
the slot save (`SMPlayerTutorial`). The guide row is `GuideOpen` id `BreedNewbie`, which
is deliberately unopenable: `openEvent=[]`, `openUi=""`, and `reqs` is a
`BreedFinishCount >= 99999` sentinel. It exists only so the login gate has a progress key.

We also found `customData["NewbieTutorial"]` (a `STClientCustomData` map entry, JSON text
`"true"`), but it is **write-only**: no JS or C# reader in this build. It is a mirror kept
for consistency with `SkipTutorial`/`NewbieTutorialEnd` and the archive-delete reset, not
a gate. The design must not rely on it.

### Decision: mark complete at login, not in the battle

`Login.StartGame` loads the save before `OnLoginSuccess`, and `OnLoginSuccess` awaits
`GuideManager.GetStatusFromServer()` **before** `enterLobbyAct91Plot`. A postfix on
`GuideManager.prototype.GetStatusFromServer` is the only seam that is both late enough
(the progress map is loaded) and early enough (the gate has not run). Patching the
prototype at boot covers the first login; patching an instance after the fact would not.

A C#/offline-save write was rejected: the model is a JS `DataSaveWrapper`, and hand-writing
an LZ4-framed protobuf slot the game did not produce is fragile. The mod already needs JS
bridges for zones (discovery 07), so this adds no new dependency.

### Decision: mirror `BattleTutorial.SkipTutorial`, not just the flag

The in-game Skip button (added by the "players can now choose to skip the new-player
tutorial" patch) is the supported skip path. It does three things: set `GuideNewbie=1`,
set `NewbieTutorial=true`, and call
`TaskUtil.CheckTask(ETaskScope.All, ETaskType.FinishNewbieTutorial, 1)` from
`QuitToLobby`. The login bypass branch does **not** run the task check, so raw flag writing
would leave the tutorial achievement locked. Runtime data showed exactly one side effect:
`AchievementConf` id `9101` (`type=156`, maxProgress 1, `xboxId=2`, PS true). There is no
`TaskConf` row of that type and `GuideOpenRewardConf` is empty, so nothing else is granted.

### Pitfall found: `FinishSteps` replaces the whole map

`ModelTutorial.FinishSteps(finishSteps, res)` assigns
`this.data.tutorialSteps = DeepCopy(finishSteps)` — it does not merge. The game only ever
posts the full `CurProgs` map (`ForceSendStatus`), so a partial post such as
`{GuideNewbie:1}` would erase every other guide's progress. The implementation must use
`SetAndSendGuideProg` (which posts all of `CurProgs`), never a hand-built partial map.

### Decision: do not touch `stdTryTimes`

The tutorial is also naturally suppressed once `stdTryTimes >= 1`, because the gate checks
`ContentUnlockConf` tag `91Newbie_StdDungeonTimes<1` (type 27 `StdDungeonTimes < 1`). But
that is a run statistic, not the tutorial flag. Skipping the tutorial leaves the first
Normal run on the newbie dungeon `1000` (`BreedPrepareUI` selects the `newbie` tag while
`stdTryTimes < 1`), which is exactly what vanilla does after the tutorial win. Faking the
run count would corrupt stats for no benefit.

### Console data inconsistency recorded

The console code reads/writes `GuideNewbieConsole`, but the `BreedNewbieConsole`
`GuideOpen` row has `progIndex = "GuideNewbie"`; no row uses `GuideNewbieConsole`. Since
V1 is PC-only, this is documented and deferred.

### Verification choice: read-only probe

The user chose a read-only probe. It confirmed the live completed state
(`GuideNewbie=1`, `NewbieTutorial="true"`, `stdTryTimes=8`), the table contents (103
guides, empty reward table, 356 tasks, 95 achievements, 479 content unlocks, newbie
dungeons `1000`/`3000`) and the pre-login/post-login seam. The skip write itself was
deliberately **not** exercised on the vanilla save during the exploration phase; it was
validated separately by the POC on a new save (below).
One probe bug: the `IsUnlock` replay used `U.ContentUnlockUtil` instead of the module
export, so the runtime unlock value was `undefined`; the unlock was derived from the
`ContentUnlockConf` row and `stdTryTimes` instead. The probe DLL was removed afterwards.

### Validation: the skip works on a new save

A throwaway POC (`BbEeTutorialSkipPoc`, outside the repo) installed the
`GetStatusFromServer` postfix at boot and ran the three writes only when
`GuideNewbie < 1`. On a brand-new save it logged `install=patched`, then
`skipped|before=0|after=1|steps=1|curProg=1|battleStarted=false|error=`; the user
confirmed the game landed in the lobby with no tutorial. This proves the seam, that the
tutorial battle is never created (the `CreateTutorialBattle` wrapper never fired), and
that the flags persist in the new save. The POC was removed afterwards.

The read-only probe choice still stands for the exploration phase: it established the
flags and tables without touching the vanilla save, and the POC was the deliberate,
reversible write test on a new slot.

---

## 2026-11-22 — Issue #7: Zone completion is a run phase, not a save record

### Decision: "zone" = run phase (depth level)

The game has no "zone" concept. A Breed run is a sequence of phases ("depth levels"),
each with a theme, rooms and a boss. The player-facing UI literally says
`Depth Level-NN`. The V1 plan's "10 zones per character" was a pre-discovery guess and
did not match the game: a single run has `maxPhase` 4 (Normal), 5 (Master) or 6 (Expert),
so the union is **6 depth zones per character**. We corrected the V1 milestone to 6 and
use `phaseIndex` (1–6) as the zone id; the theme stays metadata. Zones 5 and 6 are
gated by Master and Expert respectively.

### Decision: completion is detected on the reward, not on the boss kill

The first probe session showed the phase flag going from
`roomFinished=true, roomRewarded=false, finished=false` to `finished=true` only after the
reward was picked. `RequestFinishStageData` never reports `phaseFinished` for a
reward-gated last room, because the server only sets it once the room is `rewarded`.
Wrapping only the room-finish call would therefore miss every depth whose boss offers a
reward — which is all of them in practice. The recommended hooks are
`RequestFinishStageData` **and** `RequestSelectBlessReward`, with
`RequestEnterNextPhase` as a confirmation edge.

### Decision: no save-based reconstruction

`STBreedDungeonRecord` only keeps per-dungeon and per-actor aggregates. There is no
"character X cleared depth N" entry, and the previous phase object is scrubbed
(`phaseIndex/theme/finished = null`) as soon as the next phase opens. This killed the
alternative design of reading completion from the save after the fact; the mod must
persist the AP check itself and reconcile only by adoption at run entry.

### Verification lesson: named vs default JS exports

The first probe resolved `BattleBreedRunUtil` as `module.default`, but the module exports
it as a named symbol (`exports.BattleBreedRunUtil`). The wrappers silently did not install
(`patch: ok:FinishStageData,Quit`), which is why a probe must log the list of wrappers it
actually installed, not just "patch installed". The corrected probe verified the exact
order: `ServerGetReward` → `SelectReward` (client flag flips) → `ServerEnterPhase` →
`EnterNextPhase`, and confirmed that death (`Quit(mode=2)`) produces no completion.

### Not verified

Restore adoption (run reloaded with an already-finished current phase), the final depth
(`Quit(WinQuit)` / `Phase6FinalQuit`), and Team/Co-op exclusion remain reasoned from code
only. They are listed as open items in the discovery's §10.

---

## 2026-11-21 — Issue #6: Save isolation MVP validated (POC removed)

### Why an MVP in the main plugin instead of a probe

The discovery had proven the mechanism on a throwaway probe, but not that the game's real
login/save/reload flow behaves when the namespace is active. The acceptance criteria were
about what the *player* sees, so the smallest production-shaped implementation was put in
the actual plugin: two Harmony prefixes, one namespace constant, one config switch.

The MVP deliberately does **not** include the sidecar, per-slot provenance or the
last-known-good copy yet. It answers one question only: can the vanilla and AP save trees
be made mutually invisible without breaking either? Anything that mutates progression
must not be built on an unproven storage layer.

### Result

* Installed: all 10 save slots empty, new run wrote `Ap/Save/1`, vanilla files
  byte-identical. `Settings/` still shared, as intended.
* DLL removed: the usual save came back and the game wrote to it; `Ap/` untouched.
* Both criteria confirmed by the user, not just by file inspection.

### Decisions worth remembering

1. **The mode is a boot-time config, not a runtime toggle.** The prefix is registered in
   `BasePlugin.Load()`, before `TsConfigDataManager.Start` reads `PlayerData` and
   `Save/CloudData`. A toggle would split in-memory state across two namespaces.
2. **Bootstrap is lazy but deterministic.** The first path lookup calls
   `TryGetAccountWritablePath("")` (never rewritten) and creates `Ap/Save`, `Ap/Backup`,
   `Ap/ColdBackup`. This avoids composing the platform/account path in the mod and avoids
   depending on `TryMake` semantics.
3. **`Settings/` stays vanilla.** Only `Save/`, `Backup/`, `ColdBackup/`, `Debug/` and
   `PlayerData` are rewritten. Settings are account-scoped but not progression.
4. **The plugin was left uninstalled** after validation so the user's vanilla game works;
   re-enabling is a DLL copy, which also makes the "installed vs removed" acceptance
   trivial to reproduce.

### The POC was removed from the code

The MVP lived in `SaveIsolation.cs` plus the plugin wiring only long enough to run the
acceptance test. It was deleted afterwards (the plugin is back to the stub and the csproj
to its original references) so the repository stays at the discovery stage: the
implementation gets its own issue and starts clean. The measured behaviour is preserved in
discovery 06 §7.1, including the exact hook shape (§3.3) and bootstrap (§4.2), so the POC
can be recreated from the document without re-running the investigation.

The `<account>/Ap` tree created during the test was left on disk; it is inert while the
plugin is not installed.

### Follow-ups recorded in discovery 06 §6/§7.1

Session sidecar, per-slot provenance, last-known-good copy, and a re-check of
`Ap/Save/Backup` after a normal exit (the async cloud copy was missing once).

## 2026-11-21 — Issue #6: Discovery — separate Archipelago saves

### Why a namespace and not a reserved slot

Reserving a vanilla slot (e.g. slot 10) would still expose the AP save to vanilla: the
player can select it, overwrite it, delete it, or load it after disabling the mod. The
goal is that neither side can even *see* the other, so the decision was to move the whole
save tree to a different directory instead of sharing the slot table.

The save system made this cheap: every path is produced by two static helpers
(`AssetManagerBase.TryGetAccountWritablePath` / `TryMakeAccountWritablePath`) from a
small set of relative keys (`Save/…`, `Backup/…`, `ColdBackup/…`, `Debug/…`,
`PlayerData`, `Save/CloudData`). Prepending `Ap/` to those keys isolates slots, backups,
cold backups and the active-slot marker in one place.

### Why C# and not a JS patch

`ArchiveEnv` (JS) builds the paths, but `TsConfigDataManager` (also JS) calls the same two
C# statics, and `SettingsManager` calls them from C# before the JS environments are
guaranteed to exist. A Harmony prefix installed in `BasePlugin.Load()` is active before
the first lookup (verified) and is independent of the multi-`JsEnv` problem from issue
#2. The prefix rewrites the *relative key* and lets the original run: it preserves the
`false` result the method returns before the account is resolved, and avoids rebuilding
platform-specific absolute paths.

### Discoveries that shaped the design

1. **The save has no version field.** It is a plain protobuf `DataSave`; compatibility
   relies on merge-by-model-name and `Initialize()` for missing models. Renamed models
   are silently dropped. The mod therefore records the game version in its own sidecar
   and keeps a pre-update copy instead of pretending the game can detect a mismatch.
2. **A corrupt slot is "a new save" to `ServerModel.Load`.** `ArchiveIO.LoadFromFile`
   returns `null` on decode errors, so the game would start fresh and overwrite on the
   next autosave. `ArchiveStrategy.ValidateArchive()` at login is the only guard; the AP
   namespace inherits it but should not rely on it alone.
3. **`PlayerData` holds `ActiveArchive` and lives outside the slot files.** Redirecting it
   is required for the two modes to remember different active slots; the cost is that
   AP mode has its own agreement/update-log state (shown once).
4. **`Settings/` goes through the same helpers.** A blanket redirect would move user
   settings too, and that key is resolved before the account is ready (returns `false`).
   Hence an explicit allowlist.
5. **Steam Auto-Cloud only tracks `Save/`.** AP saves under `Ap/` are local-only; this is
   a deliberate trade-off (vanilla cloud safety) and must be in the user docs.
6. **The game ships its own save↔JSON tooling** (`ArchiveDebug.DeserializeArchive` /
   `SerializeArchive`) — future save experiments do not need a custom protobuf decoder.

### Verification

A throwaway probe (built outside the repo, removed afterwards) logged every path lookup
and save write, decoded a real slot offline (LZ4 frame → `DataSave`, 30 models), and
proved both hook variants with one-shot rewrites that never ran while the game was
saving. Also confirmed that `TryGet` resolves paths that do not exist yet, so the rewrite
works on a fresh namespace.

### Not verified

End-to-end AP-mode session (write, quit, reload) and the game's export/import service on
an AP save. Both are listed as open items in the discovery's §7 and are implementation
tasks, not blockers for the design.

## 2026-11-21 — Issue #2: Discovery — detect Breed mode

### Why discovery-first

The mod must only act inside Breed (individual runs). Every other V1 feature
(locations, items, traps, DeathLink) is meaningless or harmful in the wrong mode, so
the mode gate has to be settled before any hook work starts. It also forced us to
answer a question that shapes the whole architecture: **where does this game's logic
actually live?**

### Decision: treat the game as a JS codebase, not a C# one

The game is Unity IL2CPP with **Puerts/V8**: gameplay logic (dungeon flow, potential
offers, run state) is TypeScript compiled to JS, and the C# side is mostly a bridge
for rendering, assets, input and scene management. The JS modules are NOAH-encrypted
inside the asset bundles, so they can only be read through the game's own
`Js.RuntimeLoader.ReadFile`.

Consequence: `dlls/` (Il2CppInterop dummies) gives types/members/enum values but no
method bodies, so C# analysis can find *hook targets* but never *behaviour*.
Behaviour questions must be answered from `js_dump`. We therefore keep both sources
in the loop and document which one answered which question.

### Discovery: Breed is identified by a string, not by an enum

There is no "current game mode" singleton. Every mode ships its own JS battle script,
and the mode is transferred to the fight scene as a **string** in
`GamePlay.BattleContextBase.BattleJsClass` (`"GamePlay/Battle/BattleBreed"`,
`"GamePlay/Battle/BattleTeamBreed"`, `"GamePlay/Battle/BattleExplore"`, ...).

Chosen detection: a Harmony postfix on
`SceneFight.CreateBattleBase(BattleContextBase)` — the single funnel through which
every battle scene of every mode is created — comparing `BattleJsClass`.

Why not the alternatives:

- **Scene name**: all fights share one Unity scene (`SceneFight`); the mode lives only
  in the context data.
- **`BattleBreedRunBase.SilentInstance` (JS)**: shared with `BattleTeamBreedRun` and
  `BattleCoopBreedRun` — it cannot express "individual only".
- **`EBreedDungeonMode`**: this is the run *difficulty*
  (`None/Normal/Master/Easy/Expert`), a misleadingly-named trap that would silently
  mis-gate the mod.

### Decision: two gates, not one

`BattleJsClass` answers "is this battle a Breed battle" (per room), while
`BattleBreedRun.SilentInstance` answers "is a Breed run in progress" (includes the
preparation room, which uses `BattleJsClass == "GamePlay/Battle/BattlePrepare"`).

Both are needed: location/item logic wants the run scope, while anything that touches
the live battle wants the battle scope. Documented as `InBreedRun ⊃ InBreedBattle`.

### Cost avoided

Because `BattleJsClass` is reachable from pure C#, the mode gate needs **no Puerts
interop at plugin load time** and is immune to the multi-`JsEnv` problem reported by
the reference project.

### Verified in-game (and what the runtime contradicted)

A throwaway probe plugin was built outside the repo, installed in `BepInEx/plugins`
and used for one session (menu → fresh run → quit → restore from save). Results are in
§7 of the discovery doc. Three static assumptions were wrong or incomplete, and this
is why the runtime pass was worth it:

1. **`BattleBase.Cur` is not null outside a battle.** In the lobby it holds a
   `BattleLobby` battle. Any "not in a battle" check based on nullness would have
   silently kept the mod active in the lobby. The gate must compare the string.
2. **`SceneFight.CreateBattleBase` is not the only `CreateBattleBase`, and `SceneFight`
   is not synonymous with Breed.** `SceneLobby`, `SceneWait` and `ScenePvpBreed`
   declare it too, and every fight-scene battle (Explore, Tutorial, PvP random stage)
   goes through `SceneFight` as well. The hook only says *that* a battle started; only
   the `BattleJsClass` string says *which* mode. Hooking `SceneFight` is still the
   correct scope, since individual Breed never originates elsewhere.
3. **The run singleton is a superset of the battle signal,** and it exists before the
   first battle is created (while the enter-dungeon request is resolved). So the
   two-gate design is justified by measurement, not by theory: `InBreedRun ⊃
   InBreedBattle`.

Also worth remembering: `modeId` reported `2` (`Master`) during the test, which
confirms it is the run difficulty and not the mode — a check like `modeId == Easy`
would have disabled the mod outright.

### Not verified

Team and Co-op Breed were not unlocked on the test profile. Their exclusion is
therefore static-only (`BattleTeamBreedRun`/`BattleCoopBreedRun` set
`BattleBreedRunBase.s_instanceBase` but keep their own `s_instance`, and use distinct
`BattleJsClass` values). If a future issue needs certainty there, re-run the probe with
those modes available.
