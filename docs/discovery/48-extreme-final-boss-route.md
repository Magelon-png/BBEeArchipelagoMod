# Discovery 48 - Extreme phase 6 ends on Susanoo: the final-boss switch

> Issue: [#182](https://github.com/Magelon-png/BBEeArchipelagoMod/issues/182).
>
> **Status:** code-read against the extracted JS dump of game `1.1.2.147452.0` and the
> read-only decoded `BreedDungeonConf` / `BreedDungeonPhaseConf` / `BreedDungeonRoomConf` /
> `BreedDungeonFunctionConf` tables. No production change; no live probe; no save mutation.
>
> Claim tags used below: **(a)** proven from code or a decoded table, **(b)** proven by an
> existing owner probe (cited), **(c)** needs a runtime probe (listed in *Open questions*).

## 0. Answers at a glance

| # | Question | Answer |
|---|---|---|
| 1 | Why does an Extreme phase 6 end on Susanoo? | The phase-6 SpShop room carries `finalBossSwitch = true`. `BreedDungeonRefreshNextRoom` replaces the **next** prepared room with a `FinalBoss` room when the flag is set. At phase 6 the SpShop is stage 4, so stage 5 becomes `FinalBoss` with `stageIndex 5`, which is `Stage06/boss_suea_s` (Susanoo). |
| 2 | Where are Take-Mikazuchi and Izanami? | Theme `266` has a `Boss` room at `stageIndex 5` (`Stage06/boss_ta`, Take-Mikazuchi `503601`) and a `FinalBoss` room at `stageIndex 6` (`Stage06/boss_mi`, Izanami `503401`). The switch replaces the stage-5 `Boss` room; the phase then ends on Susanoo, so stage 6 is never reached. |
| 3 | Is the boss random? | **No.** The phase-6 room types are static (`GenExpertPhase` `6602`: `[SuperElite, SuperElite, SuperElite, SpShop, Boss, FinalBoss]`), the theme is the only phase-6 theme (`266`), and the stage lists are fixed. The only variable is which of the two SpShop rooms the player enters and whether the flag is present. `randomStageIdx` only picks an id **inside** a room's `stageList`; it cannot change the room type. |
| 4 | What does the story quest change? | Not confirmed. The observed effect (Izanami instead of Susanoo, and the two-boss route) is exactly **not taking the `finalBossSwitch` branch**. The quest-conditioned `BreedDungeonConditionFunctionConf` table is applied to the phase-1 runtime list *after* `fillPhase()`, so it cannot change the phase-6 room types. The exact quest/story seam is an open question. |
| 5 | How can the mod force the two bosses? | Clear `currentRoom.finalBossSwitch` just before `ModelBreedDungeon.prototype.BreedDungeonRefreshNextRoom` when the run is single-player Extreme, phase 6, baked Entropy `>= 51`, and the current room is the flagged SpShop. The prepared stage-5 `Boss` room then stays; stage 6 remains the `FinalBoss` room. |
| 6 | Does this need a world, catalog or `slot_data` change? | **No.** It is client-side layout behavior. The boss watcher already credits `bbee_boss_503601` and `bbee_boss_503401`; no item, location, rule or `slot_data` field changes. |
| 7 | What is the scope? | Single-player Mind Training sessions only. Below 51 Entropy, Normal/Advanced (internal `Master`), Co-op/Team and non-final phases keep the vanilla route. Fresh runs and runs that have not yet passed the phase-6 SpShop are fixed; a save already in the Susanoo room is not repaired. |
| 8 | What are the side effects? | The flag is a per-run room property. Clearing it on the runtime room does not alter the prepared `STPreparePhases` data or another run. It also matches the native `PerfectKillP6Boss` task, which expects the full two-boss route (`!finalBossSwitch`). No AP check, item or ledger field is affected. |
| 9 | What is the version impact? | Client-only behavior. Fold into the unreleased **4.0.0**; if 4.0.0 has shipped, use a **4.1.0** minor so the plugin and world mirror stay paired for Universal Tracker. No `schema_version` or `catalog_version` change. |
| 10 | How is it verified? | In-game Extreme 51+ run (Take-Mikazuchi then Izanami checks), Extreme 50 run (Susanoo unchanged), Advanced run (unchanged), a restored run, the JS harness and the existing contract tests. |

## 1. The observed route

The owner confirmed the live behavior: without the story quest, an Extreme Mind Training
session ends on **Susanoo**; with the quest active, **Izanami** can be the final boss. The
request in [#182](https://github.com/Magelon-png/BBEeArchipelagoMod/issues/182) is to make
**Take-Mikazuchi and Izanami** always appear on a fresh Extreme session at `>= 51` Entropy.

The important shift is that this is **not** a random final-boss pool. The phase-6 layout is a
fixed sequence, and one boolean on the special-shop room collapses the last two rooms into a
single final boss.

## 2. The data model

### 2.1 Dungeon and phase

`BreedDungeonConf` `1003` is the PC single-player Extreme dungeon (`mode 4`, `maxPhase 6`,
`tag "single"`). Its base functions include:

```text
612, 5200, 3701, 3702, 6002, 5110, 6601, 6602, 3305, 3306
```

`6601` is `GenAlphaPhase` (type `84`) and `6602` is `GenExpertPhase` (type `85`). The phase
confirmation makes the order unambiguous:

- phases 1-4 come from `BreedDungeonPhaseStageConf`;
- `6601` appends phase 5 (the alpha final phase);
- `6602` appends phase 6 (the Expert final phase).

`BreedDungeonPhaseConf` has exactly one theme for phase 6:

```text
breedDungeonId = 1003, phaseIndex = 6, themes = [266]
```

### 2.2 The Expert phase room list

`BreedDungeonFunctionConf` `6602` (`type 85`, `GenExpertPhase`) is:

```json
{ "id": 6602, "type": 85, "genPhase": { "roomType": [23, 23, 23, 13, 6, 21] } }
```

`EBreedDungeonRoomType` maps those values as:

| Value | Name |
|---:|---|
| `23` | SuperElite |
| `13` | SpShop |
| `6` | Boss |
| `21` | FinalBoss |

So phase 6 is: **SuperElite, SuperElite, SuperElite, SpShop, Boss, FinalBoss**.

### 2.3 The theme-266 boss rows

`BreedDungeonRoomConf` is keyed by `(roomType, theme, stageIndex)`. The three rows that matter:

| `roomType` | `stageIndex` | `stageList` | Resolved boss |
|---:|---:|---|---|
| `6` (Boss) | `5` | `Stage06/boss_ta` | **Take-Mikazuchi** `503601` |
| `21` (FinalBoss) | `6` | `Stage06/boss_mi` | **Izanami** `503401` |
| `21` (FinalBoss) | `5` | `Stage06/boss_suea_s` | **Susanoo** `503301` |

The `boss_suea_s` row at `stageIndex 5` is not a random alternative to Izanami: it is the
row that the **final-boss switch** uses when the stage-5 room is changed from `Boss` to
`FinalBoss`.

## 3. The code path

All references are in `server/model/breeddungeon.js`.

### 3.1 `fillPhase()` creates the switch

`fillPhase()` builds the Expert phase from `6602` and, for the SpShop entry, does:

```js
e == P.EBreedDungeonRoomType.SpShop &&
  (o[0].finalBossSwitch = true, o.push(new P.STBreedDungeonRoom({ roomType: e })))
```

So the phase-6 SpShop stage (`roomRandomed[4]`) contains **two** SpShop rooms:

- the first one has `finalBossSwitch = true`;
- the second one does not.

The default selection is the first room (`BreedUISelectFinalBoss` selects `roomList[0]` and
marks `roomList[1]` as the glitch room; the exact live UI behavior is a runtime check).

### 3.2 `BreedDungeonRefreshNextRoom()` applies the switch

When the next stage is prepared:

```js
var l = Util.U.DeepCopy(preparePhases[currentPhaseIndex - 1].roomRandomed[currentStageIndex + 1]);
this.currentRoom?.finalBossSwitch &&
  (l.rooms = [new P.STBreedDungeonRoom({ roomType: P.EBreedDungeonRoomType.FinalBoss })]);
d.roomRandomed[d.currentStageIndex + 1] = l;
```

At phase 6:

- the SpShop is stage 4 (`currentStageIndex == 4`);
- the prepared stage 5 is the `Boss` room (`boss_ta`, Take-Mikazuchi);
- if the chosen SpShop has the flag, `l.rooms` is replaced by a `FinalBoss` room;
- `randomStageIdx` then resolves that `FinalBoss` room with `stageIndex 5` to
  `Stage06/boss_suea_s` (Susanoo).

### 3.3 The phase ends on the first finished FinalBoss

`get phaseFinished()` returns true when a `FinalBoss` room is finished (or when the final
room of the phase is finished). In `BattleBreedRun.FinishPhase`, a phase at `maxPhase` quits
the run:

- Extreme -> `BattleBreedRunQuitMode.Phase6FinalQuit`.

Therefore, when stage 5 becomes Susanoo, the run ends there. Stage 6 (`boss_mi`, Izanami) is
never entered, and the stage-5 `Boss` room (`boss_ta`, Take-Mikazuchi) was already replaced.

### 3.4 The flag also gates a native task

`BreedDungeonFinishRoom()` checks the phase-6 SpShop room:

```js
6 == this.currentPhaseIndex && t.roomType == FinalBoss &&
  (e = this.currentPhaseInfo.rooms.find(e => e.roomType == SpShop)) &&
  !e.finalBossSwitch &&
  this.currentPhaseInfo.rooms.filter(BossRooms).every(e => e.finishType == Perfect) &&
  TaskUtil.CheckTask(ETaskScope.All, ETaskType.PerfectKillP6Boss, 1)
```

The flag is therefore also a deliberate marker: the quick final-boss route does not award the
two-boss perfect-kill task. A forced full route should leave the flag **cleared**, so the
native task sees the same state as the story/two-boss route. This is a game task, not an AP
check.

## 4. The story-quest path

The owner's observation is that the story quest makes Izanami reachable as the final boss.
The exact quest seam was not confirmed:

- The `Defeat Izanami` quest exists (`QuestConf` `912100`, target `FinishFinalFight` type
  `39`; `ContentUnlockConf` tags `QUEST_912100_FINISH` / `QUEST_912100_FINISH_NOT`).
- `BreedDungeonConditionFunctionConf` is the only quest-conditioned dungeon-function table
  in the JS. `BreedDungeonEnter()` adds its matching functions to
  `this.currentPhaseInfo.functions` **after** `fillPhase()` and after `generatePhase()`, so
  those functions only affect the phase-1 room effects. They cannot change the phase-6 room
  types or theme.
- The dedicated `PhemeReplace` rows in the decoded function table use themes `1/110/120/...`
  and `roomType 16` (Rest), or the alpha `99xx` themes; none references theme `266`. There
  is no decoded `oldTheme 266 -> newTheme ...` row.
- The console-only Expert dungeon `3004` (`platforms [2]`) has the same function list as
  `1003`, so it does not explain a PC story variant either.

The likely explanations are a story-only run/selection or a client-side choice that avoids
the flagged SpShop; both are runtime questions. The mod does not need to reproduce the quest
mechanism: it only needs to reproduce the **effect** of not taking the switch.

## 5. Recommended mod change

### 5.1 The decision

For the server-model instance:

```text
armed
&& initialized
&& conf.tag == "single"
&& conf.mode == 4                 // Extreme (internal Expert)
&& conf.maxPhase == 6
&& baseInfo.currentPhase == 6
&& baseInfo.heat >= 51
&& currentRoom
&& currentRoom.roomType == 13     // SpShop
&& currentRoom.finalBossSwitch == true
```

When it matches, clear `currentRoom.finalBossSwitch` before the original
`BreedDungeonRefreshNextRoom` runs. The prepared stage-5 `Boss` room is then copied unchanged,
and stage 6 remains the `FinalBoss` room.

### 5.2 Why the wrapper is enough

- `finalBossSwitch` is read in exactly one place that can change the room plan:
  `BreedDungeonRefreshNextRoom`.
- `randomStageIdx` only chooses inside the room's `stageList`; no stage id needs to be
  guessed or forced.
- The theme is already the only phase-6 theme (`266`); changing it is unnecessary.
- The phase-5 alpha layout is separate (`FinalPhaseRoomRandomConf` is only used when
  `fightRewardList.length > 0`, which the Expert phase does not have), so phase 5 is
  untouched.

### 5.3 Leaving the flag cleared

Clear the flag on the **runtime room** and leave it cleared for the rest of the run:

- the runtime room is a deep copy of the prepared phase data; the `STPreparePhases` save data
  is not mutated;
- a save made after the SpShop stores the cleared flag, so a restore keeps the full route;
- the native `PerfectKillP6Boss` task then sees the same state as the two-boss route.

Do not restore the flag after the call. The only reader after `BreedDungeonRefreshNextRoom`
is the task check, and the full route should satisfy it.

### 5.4 Guard rails

- Install the wrapper once per Puerts environment, at module registration; make it
  idempotent.
- Read `state.armed` at call time. The module is inert while the AP client is not armed, so
  vanilla and offline play are untouched.
- Wrap the decision in `try/catch` and record a diagnostics error; never throw into the
  game and never change the original return value.
- Do not touch `BreedDungeonRoomConf`, `BreedDungeonFunctionConf`, `BreedDungeonPhaseConf`
  or `Misc`; they are global tables shared by every mode and the story content.

### 5.5 Diagnostics

Add an F1 `bosses=` segment, for example:

```text
route=forced|vanilla routeHeat=51 routePhase=6
```

and one log line when the route is forced, so an in-game pass is auditable.

## 6. Alternatives considered

| Option | Verdict | Why |
|---|---|---|
| Patch `randomStageIdx` | No | It only chooses inside a room's `stageList`; the stage-5 room type is already `FinalBoss` when the switch is active. |
| Patch the theme (`forceSelectTheme`) | No | Phase 6 has only theme `266`; `generatePhase` ignores a theme not in `themes`. |
| Change the table rows | No | Global data; would affect the story path, other modes and every future run; no save-level rollback. |
| Change the dungeon id | No | A different `BreedDungeonConf` row is a different catalog/seed shape; out of scope. |
| Client-only room rewrite | No | The room plan is produced by the local server model; the client copy is replaced by the server response. |
| Force the final boss by stage id | No | The mod must not guess ids; the data-driven wrapper keeps the prepared `Boss` room. |
| Carve a new `GenExpertPhase` | No | It appends another phase; it does not replace the existing phase-6 plan. |

## 7. Open questions and runtime checks

1. **(c)** Confirm on a live Extreme phase 6 that the default SpShop selection is the flagged
   room and that stage 5 is Susanoo with no stage 6. The code and tables predict it.
2. **(c)** Confirm the exact story-quest seam (a story-specific run, a client choice, or a
   table not in the local dump). It is not needed for the mod, but it closes the evidence
   gap. If needed, decode `BreedDungeonConditionFunctionConf` and the story selection path.
3. **(c)** Confirm that a save made after the phase-6 SpShop restores with the cleared flag
   and still reaches Take-Mikazuchi then Izanami.
4. **(c)** Confirm the `PerfectKillP6Boss` task on the forced route (all boss rooms perfect).
5. **(c)** Confirm Co-op/Team (`tag "team"`) is rejected by the `tag == "single"` guard even
   though `2003`/`4004` also have `mode 4` and `maxPhase 6`.

## 8. Acceptance for issue #182

- A fresh single-player Extreme Mind Training session at baked Entropy `>= 51` always has
  stage 5 = Take-Mikazuchi and stage 6 = Izanami, whichever phase-6 SpShop room is chosen.
- Both shared boss checks (`bbee_boss_503601`, `bbee_boss_503401`) are sent by the existing
  watcher.
- Extreme at 50 or less, Advanced, Normal, Co-op/Team and non-final phases are unchanged
  (Susanoo route where applicable).
- A restored save already in the Susanoo room is not repaired; no crash or state
  corruption.
- No catalog, item, location, rule, `slot_data`, schema or world-logic change.
- `dotnet test` Debug/Release, `node --check`, `node tools/js-tests/run.js` and the in-game
  matrix pass.

## 9. POC (test build, 2026-12-07)

The POC is a **JS-only override** of `js/bbee_bosses.js` (module version `4-poc`). It installs
the wrapper at module load and gates it on `state.armed`. The POC is preserved on the local
branch `poc/182-extreme-boss-route` (`5400bc4`, not pushed), with the harness and notes under
`poc/182-extreme-boss-route/`; the test plugin folder was restored to the v4 module. The issue
is **on hold**.

- The wrapper logs `[Bosses] extreme boss route: cleared finalBossSwitch phase=6 heat=...
  stage=4` and sets `lastAction`, so F1 `bosses=` shows the route.
- Node harness (`ModelBreedDungeon` mock): 11 checks pass - heat 50/51, Advanced, team,
  phase 5, Boss room, unflagged SpShop, disarmed, re-arm and missing model fields.
- Test room: `Difficulty Model: Normal`, all 17 characters, starting character Jin. The
  server console sent `Character: Es`, the ten Es Potential lines and five
  `Progressive Zone Access` copies.
- 2026-12-07 in-game pass: baked Entropy **54**, phase 6 produced `Stage06/boss_ta`
  (Take-Mikazuchi) and `Stage06/boss_mi` (Izanami); both shared checks were accepted and the
  Es clear was recorded. The expected route log line was **not** captured, so the run may have
  taken the unflagged SpShop (the vanilla two-boss path). The forced branch still needs a
  control run with the default/first SpShop, plus the 50-Entropy and Advanced controls.
- Remaining matrix: Extreme 51+ with the default SpShop -> Take-Mikazuchi then Izanami (and the
  route log); Extreme 50 -> Susanoo; Advanced -> unchanged; restored save -> documented
  limitation.

## 10. References

- Issue: [#182](https://github.com/Magelon-png/BBEeArchipelagoMod/issues/182).
- Boss watcher contract: [`../reference/82-boss-location-watcher.md`](../reference/82-boss-location-watcher.md).
- Boss locations and the shared-boss model: [`24-archipelago-locations.md`](24-archipelago-locations.md).
- Difficulty model and Entropy: [`20-difficulty-model.md`](20-difficulty-model.md).
- Game modules: `server/model/breeddungeon.js`, `gameplay/battlebreedrun/battlebreedrun.js`,
  `gameplay/battlebreedspshopp6util.js`, `window/battle/breeduiselectfinalboss.js`.
- Read-only decoded tables: `BreedDungeonConf`, `BreedDungeonPhaseConf`,
  `BreedDungeonRoomConf`, `BreedDungeonFunctionConf`, `QuestConf`, `ContentUnlockConf`.
