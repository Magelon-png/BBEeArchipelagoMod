# Discovery 07 — Detect when a zone is completed

> Issue: [Magelon-png/BBEeArchipelagoMod#7](https://github.com/Magelon-png/BBEeArchipelagoMod/issues/7)
>
> Goal: find a reliable signal for "zone completed" so each zone can be reported as an
> Archipelago location, and document the stable identifiers and the idempotency rules.
>
> Status: **done** — static analysis complete and verified in-game (§10): zone signal,
> reward gating, next-phase confirmation, quit/death behaviour, depth counts and the
> theme table. Restore adoption and the final-phase end are reasoned from the code and
> called out as not runtime-verified.

## 0. Answers at a glance

| Issue question | Answer |
|---|---|
| What data marks a zone as cleared (per character? per run? global?) and when is it written? | A zone is a **run phase** ("depth level"). Completion is `STBreedDungeonPhase.finished` on the live run object, set in the `ApiBreedDungeonFinishRoom` / `ApiBreedDungeonSelectReward` responses (server-side `ModelBreedDungeon`). Runtime: the flag stays `false` while the final room is `finished` but not `rewarded`, and flips `true` when the reward is resolved. Nothing persistent records "character X cleared zone N": the save keeps per-dungeon and per-actor aggregates only. |
| Is completion fired as an event, or only reflected in a state flag we must poll? | No engine event. The reliable edges are the **client API calls** `RequestFinishStageData`, `RequestSelectBlessReward` and `RequestEnterNextPhase`; the state flag `BattleBreedRunBase.SilentInstance.curPhaseInfo.finished` is the observable result. Poll only as a safety net. |
| Do all zones use the same completion mechanism, or are there special cases? | Same mechanism for all phases, with two special cases: the **last room may require a reward pick** before `finished` flips, and the **final phase** ends the run instead of opening the next phase. |
| How is "zone" identified stably (ID, name, index) across runs and characters? | By `phaseIndex` (1-based depth) plus the run's **base actor id** (`baseInfo.actorId`, equal to `BattleContextBase.HeroID`). The single-player dungeon set reaches 6 depths, so each character has **6 zone locations**. `theme` is the area variant and is metadata, not the location id. |
| Can completion be re-triggered/double-counted, and how do we make the location idempotent? | Yes: re-running the same depth, restoring a save with a finished phase, or reconnecting all re-observe `finished`. Dedupe in Archipelago state keyed by seed+slot (`character, phaseIndex`), plus a per-session set; treat an already-finished phase at run entry as "adopt, do not re-fire". |

**Recommendation:** wrap the three client JS calls and emit `ZoneCompleted(actorId,
phaseIndex, theme)` when `curPhaseInfo.finished` becomes true; confirm on the next phase
enter; keep a 1 Hz poll as a fallback; never rely on save records or on C# alone.

## 1. Summary

Breed runs are **phase-based**. `BattleBreedRun` owns an `STBreedDungeon`; its
`baseInfo.currentPhase` is the 1-based depth level and `baseInfo.phases[]` holds one
`STBreedDungeonPhase` per depth. A phase contains rooms, ends with a boss room, and is
marked finished after its last room is completed (and, when a reward is pending, after
the reward is picked).

The completion state is **live and transient**:

```
dungeon.baseInfo.currentPhase          1-based depth (the "zone")
dungeon.baseInfo.phases[i].phaseIndex  same value, per phase object
dungeon.baseInfo.phases[i].theme       area/theme id of that depth
dungeon.baseInfo.phases[i].finished    completion flag        <-- the zone signal
dungeon.finished                       whole-run completion  (issue #9)
```

The signal is produced by the offline-server JS (`server/model/breeddungeon.js`) and
projected to the client by the API responses. The **save does not keep per-zone
completion**: `STBreedDungeonRecord` stores tries/finishes per dungeon, per actor and
per boss, never per depth. Therefore the mod must detect completion live and persist the
*Archipelago* check itself (as any other location).

Consequence for the V1 location list: a zone is a **depth level**, and a character has
**6 zone locations** (depths 1–6). The earlier "10 zones per character" figure was a
pre-discovery guess; it is corrected in `docs/V1 milestones.md` and in §7.3. Depths 1–4
are reachable on Normal, depth 5 needs Master and depth 6 needs Expert, so the last two
are progression-gated by difficulty.

## 2. What a zone is

### 2.1 The run object

`BattleBreedRun` (`GamePlay/BattleBreedRun/BattleBreedRun`) holds:

```
enterData.dungeon      STBreedDungeon
enterData.phaseInfo    STBreedDungeonPhase (current depth)
```

`STBreedDungeon` (from `gen/pbdef.js`) has `baseInfo`, `actorInfo`, `rewardInfo`,
`resourceInfo`, `randomInfo`, `buffInfo`, `activeInfo` and a top-level `finished`.

### 2.2 Base info (the parts that matter)

| Field | Meaning |
|---|---|
| `id` | `BreedDungeonConf.breedDungeonId` (run template, **not** the character) |
| `mode` | `EBreedDungeonMode` (difficulty: `Normal`/`Master`/`Expert`/...) |
| `actorId` | **base actor id** of the selected character (e.g. `100301` = Hibiki) |
| `factorActorUid[]` | assist/duo actors |
| `currentPhase` | 1-based depth level of the live phase |
| `phases[]` | `STBreedDungeonPhase` list (history; older entries are scrubbed, §5.3) |
| `heat` | Entropy/heat level |
| `seed` | run seed from the enter request (may be `0` in the offline build) |
| `beginTimestamp` | **not** a run id: reset on load and on every room finish |
| `useTime`, `dead`, `isExpertModeOn`, ... | run stats/flags |

### 2.3 Phase info (the zone)

| Field | Meaning |
|---|---|
| `phaseIndex` | depth level, equals `baseInfo.currentPhase` |
| `theme` | `SceneThemeConfig.themeId` selected from `BreedDungeonPhaseConf.themes` |
| `currentStageIndex` | 1-based index of the room in the phase |
| `rooms[]` | `STBreedDungeonRoom` list |
| `roomRandomed{}` | planned rooms per stage |
| `finished` | **phase completion flag** |
| `totalDamageTaken`, `phaseDevices`, ... | stats/devices |

### 2.4 Room info

| Field | Meaning |
|---|---|
| `roomType` | `EBreedDungeonRoomType` (`Fight=1`, `Boss=6`, `FinalBoss=21`, `Shop=12`, ...) |
| `stageIdx` | scene/stage string, e.g. `Stage01/111033` |
| `finished` | room cleared |
| `rewarded` | room reward resolved (set by the server) |
| `finishType` | `ERoomFinishType` (`Normal`, `Perfect`, `Timeout`) |

### 2.5 Phase plan

`ModelBreedDungeonPreparePhases` (saved model `ModelBreedDungeonPreparePhases`) holds
`preparePhases[]`, the pre-generated plan used by `generatePhase()` to pick each phase's
theme and room layout. It is planned at run start / restore and is **not** a completion
record; it only tells you what the run *will* contain.

## 3. Where completion is written

All authoritative writes happen in the in-process offline server
(`server/model/breeddungeon.js`); the client sees only the response fields.

### 3.1 Room finish (server)

`ModelBreedDungeon.BreedDungeonRoomFinish(req, res)`:

1. `FinishRoom()` sets `currentRoom.finished = true`, `useTime`, rewards, boss records,
   and calls `CheckPhaseFinishTarget()`.
2. `checkReward()` either creates a reward to pick (`rewardToGet`) or marks the room
   `rewarded = true` immediately when nothing is pending.
3. `BuildFinishRes(res)`:
   * if the phase is rewarded, `res.phaseFinished = true`;
   * otherwise it returns the next room's `phaseInfo` and leaves `phaseFinished` unset.

The same sequence exists in `BreedDungeonRoomFinishAsync`.

### 3.2 Phase getters (server)

```js
get phaseFinished() {          // "all rooms of this phase are done"
  final boss room finished  OR  last planned room finished
}
get phaseRewarded() {          // "the last room's reward is resolved"
  final boss room rewarded  OR  last planned room rewarded
}
get finished() {               // whole dungeon
  data.finished || finalPhase && phaseRewarded
}
```

`rewarded` is thus the difference between "cleared the room" and "phase can be
advanced".

### 3.3 Reward selection (server + client)

If a reward is pending, the room finish response does **not** set `phaseFinished`.
`ModelBreedDungeon.BreedDungeonGetReward()` (called by
`ApiBreedDungeonSelectReward`) sets `res.phaseFinished = phaseRewarded` after the pick.
On the client, `BattleBreedRunUtil.RequestSelectBlessReward` copies that into
`curPhaseInfo.finished`.

> Implementation note: `BreedDungeonGetReward(req, res)` mutates the **second
> argument** and returns a `ServerUtils.MakeRet` status object, not the response. A
> server-side observer must read `arguments[1]`, not the return value (session 2 exposed
> this: the return value had no `phaseFinished` while the client state flipped to
> `finished`). Prefer observing the client wrapper and `curPhaseInfo.finished`.

### 3.4 Next phase (server + client)

`ModelBreedDungeon.BreedDungeonEnterPhase(req, res)` **requires**
`phaseFinished && !rewardToGet`, then:

* `baseInfo.currentPhase++`;
* `generatePhase()` pushes the new phase;
* if there is more than one phase, the **previous phase object is scrubbed**:
  `phaseIndex = null`, `theme = null`, `currentStageIndex = null`,
  `roomRandomed = {}`, `finished = null` (only boss rooms and their times survive);
* response carries `currentPhase` and the new `phaseInfo`.

The client (`BattleBreedRunUtil.RequestEnterNextPhase`) stores both. `currentPhase`
advancing is therefore a **confirmation** that the previous phase was completed.

### 3.5 Final phase (server + client)

For `currentPhase == BreedDungeonConf.maxPhase`, after the final-room reward the dungeon
is finished (`get finished()`), and `BattleBreedRun.FinishPhase()` ends the run:

* `BreedDungeonMode.Expert` → `Quit(Phase6FinalQuit)`
* otherwise → `Quit(WinQuit)`

There is no `RequestEnterNextPhase` call. The final zone must be detected from
`curPhaseInfo.finished` / `dungeon.finished`, not from a phase transition.

### 3.6 Transition table

| Moment | Client observable state | Event source |
|---|---|---|
| Room cleared | `curPhaseInfo.rooms[i].finished = true` | `RequestFinishStageData` response |
| Phase cleared, no reward pending | `curPhaseInfo.finished = true` | `RequestFinishStageData` response (`res.phaseFinished`) |
| Phase cleared, reward pending | `finished` still `false` | `RequestFinishStageData` (`res.phaseInfo` for the next room) |
| Reward picked | `curPhaseInfo.finished = true` | `RequestSelectBlessReward` (`res.phaseFinished`) |
| Next phase opened | `currentPhase++`, fresh `curPhaseInfo` | `RequestEnterNextPhase` response |
| Run cleared | `dungeon.finished = true`, then `Quit(WinQuit/Phase6FinalQuit)` | `dungeon.finished` getter / JS `Quit` |

## 4. Candidate signals

| Signal | Type | Verdict |
|---|---|---|
| `curPhaseInfo.finished` (JS) | state | **Primary observable**; edge-detect it after the API calls. |
| `BattleBreedRun.prototype.RequestFinishStageData` | JS call | **Primary edge** (covers the no-reward phase completion). |
| `BattleBreedRunUtil.RequestSelectBlessReward` | JS call | **Primary edge** (covers the reward-pending phase completion). |
| `BattleBreedRunUtil.RequestEnterNextPhase` | JS call | **Confirmation** for the previous phase; also covers missed edges. |
| `ModelBreedDungeon.BreedDungeonRoomFinish` / `BreedDungeonEnterPhase` | JS server call | Alternative single hook, but runs for GM/debug paths too; observation is harder. |
| `baseInfo.phases[].finished` | state | **Unusable as history**: older phases are scrubbed when the next phase opens. Only the current phase is trustworthy. |
| Save `STBreedDungeonRecord` | persistent | **No per-zone data** (see §5.1). Do not use. |
| Quest/task progress (`FinishBreedP0PhaseMtimes`, `FinishPnThemeMtimes`) | persistent | Global per save, not per character; useful only as corroboration, not as the location signal. |
| C# (`BattleContextBase`, `BattleBase.Cur`) | C# | No phase state. `HeroID` is useful for the character, not for the zone. |

## 5. Data model facts that shape the design

### 5.1 The save has no per-zone record

`STBreedDungeonRecord` (inside `ModelPlayer`'s `dungeonInfo`) contains:

| Field | Granularity |
|---|---|
| `tryTimes{id}`, `finishTimes{id}` | per **dungeon template** |
| `actorRecordMap{actorId}` → `finishTimes`, `finishIds[]`, `tryTimes`, times, scores | per **character**, per run aggregate |
| `multiActorRecordMap{actorId}` | same for team/co-op |
| `dungeonBossRecordMap{id}` → `map{stageIdx}` | per **dungeon + boss room** |
| `bossRecordMap{stageIdx}` | per boss room, all dungeons |
| `potentialSelectList`, `blessSelect`, `potentialCombo`, `modePhaseThemeRecord` | collection/randomization history |

`UpdateDungeonActorRecord(actorId, phaseFinished, ...)` increments the actor's
`finishTimes` when a run ends on a finished phase, but it never stores *which* phase.
`modePhaseThemeRecord` stores theme *history* per `mode_phase`, not completion. **The
game cannot answer "did character X clear zone N".**

### 5.2 Completion is per run and per depth

The server's `phaseFinished` is computed from the current phase's rooms. It is not
written to the save until the run ends, and even then only as aggregates. So the
location must be derived from the live run.

### 5.3 History is scrubbed

`BreedDungeonEnterPhase` nulls `phaseIndex`, `theme`, `currentStageIndex` and `finished`
on the **previous** phase whenever a newer phase exists. After depth 3, depth 1's object
is no longer identifiable. Any detection that walks `baseInfo.phases` after the fact
will silently miss zones. Detect at completion time.

Verified in session 2: the `ServerEnterPhase` wrapper (which runs *after* the method)
saw `before=2, after=3, prevFinished=null` — depth 2's object had already been scrubbed
by the time the call returned.

### 5.4 The run identity is weak

* `seed` comes from the enter request and can be `0` in the offline build.
* `beginTimestamp` is reset on load and on every room finish — **not** an id.
* `roomId` is unused/empty in the offline flow.

Do not build location ids or dedupe keys from a run id. Use `(actorId, phaseIndex)` as
the location identity and the AP seed+slot for persistence.

## 6. Recommended approach

### 6.1 Event hooks (JS, one install per `JsEnv`)

Observe, do not mutate. Install wrappers once, after `GameGlobal.IsReady`, in every
`JsEnv.jsEnvs` entry:

```js
const B = require('GamePlay/BattleBreedRun/BattleBreedRun').default;
const U = require('GamePlay/BattleBreedRun/BattleBreedRunUtil').BattleBreedRunUtil;

// 1) Phase completion without a pending reward.
const finish = B.prototype.RequestFinishStageData;
B.prototype.RequestFinishStageData = async function (...args) {
    const res = await finish.apply(this, args);
    AfterPhaseCheck(this);                 // reads curPhaseInfo.finished
    return res;
};

// 2) Phase completion with a pending reward (this is where finished flips).
const reward = U.RequestSelectBlessReward;
U.RequestSelectBlessReward = async function (...args) {
    const res = await reward.apply(this, args);
    AfterPhaseCheck(B.SilentInstance);
    return res;
};

// 3) Confirmation / late edge: the previous phase is finished when the next opens.
const enter = U.RequestEnterNextPhase;
U.RequestEnterNextPhase = async function (...args) {
    const before = B.SilentInstance && B.SilentInstance.curPhaseInfo;
    const snapshot = before && { index: before.phaseIndex, theme: before.theme, finished: before.finished };
    const res = await enter.apply(this, args);
    ConfirmPhase(snapshot);                // emit if not emitted yet
    return res;
};

function AfterPhaseCheck(run) {
    if (!run) return;
    const phase = run.curPhaseInfo;
    if (phase && phase.finished) {
        EmitZoneCleared(run.actorId, phase.phaseIndex, phase.theme);
    }
}
```

> `BattleBreedRunUtil` is a **named export** (`exports.BattleBreedRunUtil`), not the
> module default; resolving `.default` silently leaves the wrappers uninstalled (this
> happened in the first probe build, §10).

Emission must be **idempotent per (actorId, phaseIndex)** for the whole AP game, not just
per session (see §8).

### 6.2 Adoption on entry / restore

When a run is entered or restored, the current phase can already be finished
(`RestoreFromHalfWay` branches on `curPhaseInfo.finished`). Treat the first observation
of a run as a baseline:

* if `curPhaseInfo.finished === true` and the AP state does **not** contain
  `(actorId, phaseIndex)`, adopt it and send the check;
* if it is already contained, do nothing (this is the normal re-load case).

This recovers a completion that happened after the mod stopped, and prevents a
restore/reconnect from re-firing.

### 6.3 Poll fallback

A 1 Hz poll of `BattleBreedRunBase.SilentInstance` is enough to survive a missed
wrapper (hot reload, late `JsEnv`, unexpected code path):

```
signature = (dungeonId, actorId, currentPhase, curPhaseInfo.finished, curPhaseInfo.theme)
on change from finished=false to true  -> emit
on baseline true                       -> adopt (see 6.2)
```

Do not poll `baseInfo.phases` for history (§5.3).

### 6.4 Why not C#

There is no C# phase state. `BattleContextBase` is created per battle
(`SceneFight.CreateBattleBase` postfix) and carries only `BattleJsClass`, `HeroID`,
`Stage`, `RandSeed`, ... The mode gate (discovery 02) and the character id can come from
C#, but the zone definition lives in JS. Use C# only to know that a Breed battle exists
and for `HeroID` as a cross-check.

### 6.5 Timing

Emit on the API-wrapped edge (before the next phase/room transition), not on the results
screen and not on save. The phase is already finished at that point, and the next phase
cannot be entered until the server confirms `phaseFinished`; this is the earliest safe
moment and the latest that still sees the phase object before it is scrubbed.

## 7. Stable identifiers and the zone list

### 7.1 Character

Use the **base actor id**:

```
baseInfo.actorId                         // STBreedDungeon
BattleBreedRunBase.actorId               // getter -> dungeon.actorInfo.fesActor.id
BattleContextBase.HeroID                 // C#, set from actorId in CreateBattle()
```

All three were observed equal in discovery 02 (`100301`). Do **not** use the FesActor
`uid` (per-run instance id) or the dungeon template id (shared by all characters).

### 7.2 Zone

`phaseIndex` is the stable, ordered depth id: 1-based, monotonic within a run, and
directly comparable across characters and runs. `theme` is the area variant for that
depth in this run; it is useful for display/diagnostics but not for the location id.

Location ids (V1 uses 6 depth zones):

```
bbee_<actorId>_zone_<phaseIndex>          e.g. bbee_100301_zone_1
```

### 7.3 Zone count: 6 depth levels per character

The depth count is **data-driven** and differs by difficulty, but the union for the
single-player dungeons is **6** — and that is the V1 zone count. Verified from
`BreedDungeonConf` at runtime (PC, Steam):

| Dungeon | Tag | Mode | `maxPhase` |
|---|---|---:|---:|
| `1000` | newbie | Normal (1) | 4 |
| `1001` | single | Normal (1) | 4 |
| `1002` | single | Master (2) | 5 |
| `1003` | single | Expert (4) | 6 |
| `2001`/`2002`/`2003` | team | Normal/Master/Expert | 4/5/6 |
| `3000`–`3004` | console/mobile | Normal/Easy/Master/Expert | 4/3/4/5/6 |
| `4001`–`4004` | console/mobile team | Easy/Normal/Master/Expert | 3/4/5/6 |

**Decision: a zone is a depth level, and a character has 6 zone locations
(`zone_1` … `zone_6`).** Consequences:

* A Normal run can only award zones 1–4; Master awards 1–5; Expert awards 1–6. Zone 5
  therefore requires Master (or Expert), and zone 6 requires Expert.
* The same depth cleared on different difficulties is the **same** location; dedupe by
  `(actorId, phaseIndex)` (§8).
* The theme (area) is metadata, not a location. Phase 3's two theme branches
  (`02`/`03B`) do not create extra locations; clearing either branch completes the same
  depth.
* The earlier "10 zones per character" came from the reference handoff's pre-discovery
  "10 depths" guess. It is an error and has been corrected in `docs/V1 milestones.md`.

This keeps the location set aligned with the event the game actually fires and avoids
inventing locations for content that does not exist.

Two structural notes from the same dump:

* Phase 5 of Master/Expert is a **New Explore interlude**: its theme (`255`/`256`) has no
  stage suffix, and `GetVirtualStageStyle()` switches to `NewExplore` for phase 5. It is
  still a normal phase for completion purposes (it has a boss and a reward), but it does
  not correspond to one of the fixed themed scenes.
* Phase 3 of Master/Expert offers **two themes** (`232`/`2312`, `236`/`2316`); the client
  shows a theme-selection stage (`BattleBreedVirtualStageStyle.Phase3Select`). This is
  the only place where the theme is chosen by the player rather than by the plan.

### 7.4 Mapping table (PC single-player dungeons)

Dump from `ModelBreedDungeon`/`BreedDungeonConf`/`BreedDungeonPhaseConf`/
`SceneThemeConfig` (themes are `themeId (elemSuffix)`):

| Dungeon | Difficulty | Phase 1 | Phase 2 | Phase 3 | Phase 4 | Phase 5 | Phase 6 |
|---|---|---|---|---|---|---|---|
| `1001` | Normal | `111` (01) | `123` (03) | `132` (02) | `144` (04) | — | — |
| `1002` | Master | `211` (01) | `223` (03) | `232` (02) / `2312` (03B) | `244` (04) | `255` (New Explore) | — |
| `1003` | Expert | `216` (01) | `226` (03) | `236` (02) / `2316` (03B) | `246` (04) | `256` (New Explore) | `266` (06) |

The `elemSuffix` is the scene/area suffix (`Stage01`, `Stage03`, `Stage02`, `Stage3B`,
`Stage04`, `Stage06`); it is what the game uses for the stage movie/music. The localized
area names are *not* exposed through `SceneThemeConfig` (`stringId` is `"1"`, `"2"`, ...).
Localization names the four normal areas *Night City*, *Research Base*, *Ruins*,
*Sakura City* and the two advanced ones *Space Alpha* (depth 5) and *Void Domain*
(depth 6), but the exact theme-id ↔ name mapping was not runtime-verified and is not
needed for the location signal. Use the theme id/suffix as the canonical identifier.

Newbie dungeon `1000` uses the same four areas as `1001` but a fourth theme id
(`1111`); team/console dungeons are out of V1 scope.

## 8. Idempotency and edge cases

### 8.1 Dedupe keys

* Location identity: `(actorId, phaseIndex)` with `phaseIndex = 1..6`.
* Persistence: the Archipelago state for the connected **seed + slot** (same store as
  every other check; see discovery #17). Never rely on the game save.
* Session cache: a `HashSet<(actorId, phaseIndex)>` so a wrapper + poll double-fire is
  harmless.

### 8.2 Scenarios

| Scenario | Result | Rule |
|---|---|---|
| Player clears a depth with character X | emit once | normal path |
| Same depth cleared again in a new run | no new check | AP state already contains it |
| Reward pending when the last room dies | emit after the reward is picked | `RequestSelectBlessReward` path |
| Player quits to menu after clearing a depth | check already sent | emit at completion, not at run end |
| Player dies after clearing a depth | check already sent | zone is independent of run success |
| Player dies *during* a depth | no check | `finished` stays false |
| Restore/reconnect with a finished current phase | adopt once | baseline rule (§6.2) + AP state |
| Restore with a finished phase that was already checked | no duplicate | AP state |
| Final depth of a run | emit from `finished`/`Quit` | no next-phase call |
| Alt-F4 immediately after the last room | possibly lost | adoption on next load only if the phase is still current; else AP state cannot recover it — acceptable |
| Team/Co-op Breed | not V1 | `SilentInstance` is individual-only (§ discovery 02) |
| Explore/other modes | no Breed run object | mode gate before anything else |

### 8.3 Do not

* Do not report on `BreedDungeonRoomFinish` alone: it also fires for non-final rooms.
* Do not report from `phases[].finished` history: scrubbed (§5.3).
* Do not report from the results screen: the run may be a loss and the phase object may
  already be cleared.
* Do not use `beginTimestamp`/`seed` as a run id.
* Do not touch the save payload or the offline-server model.

## 9. Failure modes

| Failure | Symptom | Mitigation |
|---|---|---|
| JS wrapper not installed in the right `JsEnv` | no events | iterate all `JsEnv.jsEnvs`; install after `GameGlobal.IsReady`; log per-env result |
| Hot reload / late env | missed edge | 1 Hz poll fallback |
| Reward UI skipped by a path that bypasses `RequestSelectBlessReward` | `finished` stays false while the game advances | confirmation on `RequestEnterNextPhase` + poll |
| Run restored after a game update changed phase fields | phase not identifiable | log `dungeonId`/`phaseIndex`/`theme`; adoption is best-effort |
| Double fire (wrapper + poll + confirmation) | duplicate AP send | session set + AP state |
| Wrong character (FesActor uid vs base actor) | wrong location | use `baseInfo.actorId` / `HeroID` |
| Final phase mistaken for a missing event | clear not reported | explicit `dungeon.finished` / `Quit` handling |

## 10. Runtime verification

**Method.** A throwaway BepInEx plugin (`BbEeZoneProbe`, built outside this repository)
that only observes:

* Harmony postfixes on `SceneFight.CreateBattleBase`, `Exit`, `OnDestroy`
  (`BattleJsClass`, `HeroID`, `Stage`);
* a 2 s JS poll of `BattleBreedRunBase.SilentInstance` (`actorId`, `dungeonId`, `modeId`,
  `currentPhase`, `curPhaseInfo` `{phaseIndex, theme, finished, currentStageIndex,
  roomType, roomStage}`, `dungeon.finished`, `baseInfo.phases`);
* a read-only snapshot of `ModelPlayer.dungeonInfo.record` (`finishTimes`, `tryTimes`,
  `actorRecordMap`, `dungeonBossRecordMap`, `modePhaseThemeRecord`);
* read-only wrappers around `RequestFinishStageData`,
  `RequestSelectBlessReward`, `RequestEnterNextPhase` and the server-side
  `BreedDungeonRoomFinish` / `BreedDungeonGetReward` / `BreedDungeonEnterPhase`;
* one dump of `BreedDungeonConf`, `BreedDungeonPhaseConf` and `SceneThemeConfig`.

Output: `BepInEx/LogOutput.log` plus `BepInEx/config/BbEeZoneProbe/`
(`tables_envN.json`, `state.log`, `events.log`).

**Session script.**

1. Enter a Breed run with a known character, clear depth 1 including its boss and pick
   the reward(s). Note the character and the depth.
2. Continue to depth 2 and clear at least one room (to prove the transition).
3. Quit to menu, then reload the same run from the save (to exercise adoption).
4. If possible, die in a later depth (to prove no false completion).
5. Exit the game and provide the log and the probe folder.

**Session 1 (completed).** One run with **Mai Natsume** (`actorId 103501`) on dungeon
`1002` (Master, `mode = 2`, `maxPhase = 5`): depth 1 completed in full, first room of
depth 2 completed. Output: `BepInEx/LogOutput.log`, `BbEeZoneProbe/state.log`,
`BbEeZoneProbe/events.log`, `BbEeZoneProbe/tables_env0.json`.

Observed timeline (probe poll, 2 s; room events from the wrapper):

| Moment | `currentPhase` | `curPhaseInfo` | `dungeon.finished` |
|---|---|---|---|
| Depth 1, room fight | 1 | `i=1, theme=211, n=1` | false |
| Depth 1, boss room killed | 1 | `cur=10, roomType=6, roomFinished=true, roomRewarded=false, finished=false` | false |
| Reward picked | 1 | `cur=10, roomRewarded=true, finished=true` | false |
| Next phase opened | 2 | `i=2, theme=223, n=0` (phase 1 stays `f=true` in `phases[]`) | false |
| Depth 2, first room cleared | 2 | `i=2, theme=223, cur=1, roomFinished=true` | false |

### Confirmed

1. **`curPhaseInfo.finished` is the zone signal, and it flips on the reward — not on the
   last-room kill.** The boss room was `roomFinished=true, roomRewarded=false` while
   `finished=false`; after the reward, both `roomRewarded` and `finished` became `true`.
   A detector that only watches room completion would fire too early (or, for phases with
   a reward, not at all).
2. **The signal is live and transient.** The state poll mid-run shows `seed=0`,
   `beginTimestamp=0`, `dungeonUseTime=0` in the client copy, and no per-zone entry in
   `dungeonInfo.record`. Only `curPhaseInfo` (and the last `phases[]` entry) carries
   completion.
3. **`currentPhase` increments to 2 with the next phase's `phaseInfo`** (`theme=223`),
   while the finished phase 1 is still visible in `phases[]` with `f=true`. This is the
   confirmation edge (`RequestEnterNextPhase`). The scrubbing described in §5.3 happens
   when the following phase opens.
4. **Depth 1 had 10 rooms** (`5` fights plus rest/shop/boss rooms) with boss room
   `Stage01/m_boss_mountain` at index 10. The room count is server-generated per run;
   do not assume a fixed layout.
5. **`SceneFight.CreateBattleBase` fires per battle room**, not per depth
   (`jsClass=GamePlay/Battle/BattleBreed`, `hero=103501`,
   `stage=Stage03/113058` for depth 2 room 1). It is a mode/character signal, not a
   depth signal.
6. **`maxPhase` is 4 (Normal), 5 (Master), 6 (Expert)** for the PC single dungeon set;
   see §7.3. The theme table for `1001`/`1002`/`1003` is in §7.4.
7. **`modePhaseThemeRecord` was still empty** at depth 2, so the game does not write
   per-phase history during the run (it is maintained elsewhere/later).
8. **`actorRecordMap` only contained earlier aggregates** (e.g. `103501` had a previous
   run's `tryTimes/finishIds`); no entry appeared for the depth being cleared now.

### Probe bug found (not a game behaviour)

The first build resolved `BattleBreedRunUtil` as `module.default`, but the module uses a
**named export** (`exports.BattleBreedRunUtil`). The `RequestSelectBlessReward` and
`RequestEnterNextPhase` wrappers therefore did not install
(`patch: ok:FinishStageData,Quit`). The reward/next-phase edges above were still observed
from the state transitions, and the static call sites confirm the path
(`BattleBreedRunBlessShopUtil` → `BattleBreedRunUtil.RequestSelectBlessReward`,
`battlebreedrunutil.js`). The corrected probe (named export + server-side wrappers) was
used for session 2.

### Session 2 (completed)

Same character/run (`103501`, dungeon `1002`, Master). The corrected probe installed all
wrappers: `patch: ok:FinishStageData,Quit,SelectReward,EnterNextPhase,ServerRoomFinish,
ServerGetReward,ServerEnterPhase`. Depth 2 was cleared in full, depth 3's first rooms
were cleared, then the player died on purpose (`Quit` mode `2` = `LoseQuit`).

Exact event order for the depth-2 clear:

```
FinishStageData   phase=2 stage=10 roomType=6  Stage03/m_boss_bigtree   (boss killed)
ServerGetReward   phase=2 phaseFinished=true phaseRewarded=true  finished=false
SelectReward      phase=2 phaseInfoFinished=true dungeonFinished=false   <-- client flag flips
ServerEnterPhase  before=2 after=3 ok=true  resPhase=3  prevFinished=null
EnterNextPhase    before={phase:2, i:2, t:223, f:true}
                  after ={phase:3, i:3, t:232, f:false}
```

Then depth 3 started at `theme=232` (area suffix `02`, the other branch of the
Phase-3Select choice), and after a few rooms the run ended with `Quit(mode=2)` at
`phase=3`.

### Confirmed (session 2)

9. **The recommendation is verified end-to-end.** The client wrapper
   (`RequestSelectBlessReward`) is where `curPhaseInfo.finished` flips; the next-phase
   call immediately follows; the server's `BreedDungeonEnterPhase` increments
   `currentPhase` and the client copies the new `phaseInfo`.
10. **`RequestFinishStageData` does not report completion for a reward-gated last room.**
    Every `FinishStageData` event, including the boss room, had
    `phaseFinished=false`. Completion must come from the reward path (or the poll).
11. **The finished phase is scrubbed on the next enter.** `ServerEnterPhase` observed
    `prevFinished=null` after the call, even though the phase was finished immediately
    before. Detecting at completion time is mandatory.
12. **Death is not a completion.** `Quit(mode=2)` at phase 3 produced no `finished` and
    no `dungeon.finished`; the cleared depths (1, 2) had already been observed, so the
    check ordering is decoupled from run success.
13. **Rewards are frequent.** 128 `SelectReward`/`ServerGetReward` calls over the
    session, most with `phaseFinished=false`. The wrapper must test
    `curPhaseInfo.finished`, not the call itself.

### Not verified at runtime

* **Adoption on restore** of an already-finished current phase (the session ended on a
  death, so the run was not reloaded). The code path is `RestoreFromHalfWay` →
  `RestoreFromStage`, which branches on `curPhaseInfo.finished`; the baseline rule in
  §6.2 is the safe implementation.
* **Final depth** (`Quit(WinQuit)` / `Phase6FinalQuit`) and the `dungeon.finished`
  getter in a live session; the run was on Master (max depth 5) and ended at depth 3.
* **Team/Co-op exclusion** (static only; see discovery 02).



## 11. Pitfalls

1. **A zone is a phase, not a room and not a dungeon.** `BreedDungeonConf` is a run
   template shared by every character; `STBreedDungeonRoom` is a single room.
2. **`finished` flips after the reward when one is pending.** Wrapping only the
   room-finish call misses those phases.
3. **The previous phase object is scrubbed.** History in `baseInfo.phases` is lossy.
4. **The final phase has no next-phase call.** Handle `dungeon.finished` / `Quit`.
5. **The game stores no per-character zone completion.** Do not try to reconstruct it
   from `STBreedDungeonRecord`.
6. **`beginTimestamp` is not a run id** (reset per room and on load).
7. **`seed` can be 0** in the offline build; do not require it.
8. **`BattleBreedRunBase.SilentInstance` is shared with Team/Co-op**; use
   `BattleBreedRun.SilentInstance` (discovery 02) or combine with the mode gate.
9. **The reward may be skipped**; the skip path still goes through
   `BreedDungeonGetReward`/`RequestSelectBlessReward` and sets `phaseFinished`.
10. **Do not report from a poll without a baseline.** A restored finished phase is a
    legitimate state, not a new completion.
11. **`BattleBreedRunUtil` is a named export.** Resolve
    `require('GamePlay/BattleBreedRun/BattleBreedRunUtil').BattleBreedRunUtil`; a
    `.default` lookup silently disables the reward/next-phase wrappers.
12. **The server response is an argument, not the return value.** `BreedDungeonGetReward`
    mutates its second parameter and returns only a status object.

## 12. Evidence index

JS (from the decrypted `js_dump`):

| Symbol | File |
|---|---|
| `BattleBreedRun` (`RequestFinishStageData`, `FinishStage`, `FinishPhase`, `Quit`, `enterData`) | `gameplay/battlebreedrun/battlebreedrun.js` |
| `BattleBreedRunBase` (`currentPhase`, `currentStageIndex`, `curPhaseInfo`, `actorId`, `dungeonId`, `modeId`, `IsLastRoomInBreed`) | `gameplay/battlebreedrun/battlebreedrunbase.js` |
| `BattleBreedRunUtil.RequestEnterNextPhase`, `RequestSelectBlessReward`, `RequestEnterNextRoom` | `gameplay/battlebreedrun/battlebreedrunutil.js` |
| `ModelBreedDungeon.BreedDungeonRoomFinish`, `BreedDungeonGetReward`, `BreedDungeonEnterPhase`, `phaseFinished`, `phaseRewarded`, `finished`, `generatePhase` | `server/model/breeddungeon.js` |
| `ModelPlayer.UpdateDungeonActorRecord`, `AddBreedDungeonReward`, `dungeonInfo.record` | `server/model/player.js` |
| `ModelBreedDungeonPreparePhases` | `server/model/breeddungeonpreparephases.js` |
| `ApiBreedDungeonFinishRoom` / `ApiBreedDungeonEnterPhase` handlers | `server/views/dungeon.js` |
| `BreedDungeonConf`, `BreedDungeonPhaseConf`, `STBreedDungeon` / `Phase` / `Room`, `STBreedDungeonRecord` | `gen/pbdef.js` |
| `SceneThemeConfig` (theme → suffix/string id) | `gen/pbdef.js` |
| difficulty screen with 6 phase slots | `gameplay/heat/battlemodedifficultydetailbase.js` |

C# (from `dlls/Assembly-CSharp.dll`, Il2CppInterop metadata):

| Symbol | Where |
|---|---|
| `GamePlay.BattleContextBase` (`BattleJsClass`, `HeroID`, `Stage`, `RandSeed`) | `Assembly-CSharp` |
| `SceneFight.CreateBattleBase` / `Exit` / `OnDestroy` | `Assembly-CSharp` |
| `GamePlay.BattleBase.Cur` | `Assembly-CSharp` |
| `GameGlobal.IsReady` | `Assembly-CSharp` |

## 13. Implementation checklist (for the location implementation issue)

1. Add a `ZoneCompletionWatcher` installed at `GameGlobal.IsReady` in every `JsEnv`.
2. Wrap `RequestFinishStageData`, `RequestSelectBlessReward`, `RequestEnterNextPhase`
   (observe only; never change return values).
3. Edge-detect `curPhaseInfo.finished`; emit `(actorId, phaseIndex, theme)`.
4. Baseline/adopt on run entry and on restore (§6.2).
5. Add the 1 Hz poll safety net with the same emit function.
6. Gate on `BattleBreedRun.SilentInstance != null` (individual Breed only, § discovery
   02) and on the AP mode flag (discovery 06).
7. Dedupe in the AP state keyed by seed+slot, plus a session set.
8. Log `dungeonId`, `actorId`, `phaseIndex`, `theme`, `maxPhase` on every emission for
   support.
9. Use the six depth zones (`zone_1` … `zone_6`) as the location list; keep `theme` as
   metadata. Zones 5/6 require Master/Expert respectively.
10. Manually test: no-reward phase, reward phase, final phase, restore after clear, death
    mid-phase, reconnect after clear.
