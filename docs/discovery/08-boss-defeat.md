# Discovery 08 — Detect when a boss is defeated

> Issue: [Magelon-png/BBEeArchipelagoMod#8](https://github.com/Magelon-png/BBEeArchipelagoMod/issues/8)
>
> Goal: find a reliable signal for boss defeat so the three boss locations per character
> (**Susano**, **Take-Mikazuchi**, **Izanami**) can be reported.
>
> Status: **runtime-verified for Susanoo and the boss signal** — a full Master run produced a
> client `BOSS` + server `SERVER_BOSS` for Susanoo (`503301`, phase 5) and matching
> `SERVER_BOSS` records for the non-V1 phase bosses; the table dump resolved
> Take-Mikazuchi (`503601`) and Izanami (`503401`). The other two bosses were not killed in
> this session (see §7).

## 0. Answers at a glance

| Issue question | Answer |
|---|---|
| How are bosses identified? | A boss is a **room**, not a standalone enemy: `EBreedDungeonRoomType.Boss = 6` or `FinalBoss = 21`. The room carries `stageIdx`; `SceneStageBase.Get(stageIdx).BossId` (after following `RelatedSceneName`) is the stable boss id. `Math.floor(BossId / 100)` is the boss **family/id used by the bestiary**. |
| Where is the defeat recorded? | In the offline server: `ModelBreedDungeon.FinishRoom()` → `CheckFinishSpecialRoomTarget()` marks the room finished, pushes `stageIdx` into `rewardInfo.dungeonBossKilled`, calls `ModelPlayer.UpdateDungeonBossRecord(stageIdx, …)`, `RecordKilledBosses(theme)` and the `KillP0Boss*` tasks. The client sees `curPhaseInfo.rooms[i].finished = true` and the updated `roomInfo`. |
| Is there a shared "enemy defeated" event? | No engine event. `BattleBreed.NotifyPlayerDie(actor, killer)` notices a `FinalBoss`-tagged actor, but the authoritative completion is the **room finish response**. For a normal boss the room is won when all its monsters die (`NotifyBattleWin` → `FinishStage` → `RequestFinishStageData`); for a final boss the same path runs after the death animation. |
| Does it fire on timeout, retreat or player death? | No. `room.finished` is only set by the server after a won room. Timeout applies a time-out buff/debuff, retreat calls `Quit(MenuQuit)` and death calls `Quit(LoseQuit)`; none of those finish the room. |
| Where do bosses appear? | Susanoo can be the phase-5 final boss (observed on Master, `Stage05/boss_sueam`); Take-Mikazuchi and Izanami are the phase-6 final-boss candidates (`Stage06/boss_ta`, `Stage06/boss_mi`). Ordinary phase bosses (`Boss` room type) exist too, but **only these three are V1 boss locations**. |
| Can a boss be fought more than once? | The same boss can be fought in later runs (and on different difficulties/modes). The same run has one final boss room; a retry after death restarts from the saved room. Dedupe at the AP layer by `(actorId, bossId)` for the seed+slot. |
| Recommended reporting approach | Wrap `RequestFinishStageData` (and the reward path) and emit when the current room is `Boss`/`FinalBoss` and `finished`. Cross-check with `SERVER_BOSS` (`UpdateDungeonBossRecord`) and keep a per-session set keyed by `(dungeonId, actorId, phase, stageIdx)`. |

**Recommendation:** report a boss at the **room-finished edge**, identify it by
`SceneStageBase.BossId`, and dedupe by `(actorId, bossId)` in Archipelago state. Do not use
the save's `bossRecordMap` as the primary signal; it is persisted after the fact and is not
per character.

## 1. What a boss is in Breed

Breed runs are phase-based (`docs/discovery/07-zone-completion.md`). Each phase is a depth
level and ends with a boss room; the last phase ends with a `FinalBoss` room. The room type
is the structural boss marker:

```js
// server/module/dungeon.js
DungeonUtils.BossRooms = [
  EBreedDungeonRoomType.Boss,      // 6
  EBreedDungeonRoomType.FinalBoss, // 21
];
```

`Boss` rooms are ordinary phase bosses (one per depth). `FinalBoss` is the run-ending room
of the last phase. There is no separate "boss encounter" object, no boss HP bar object that
survives the room, and no global boss-defeated event.

**However, not every boss room is a V1 location.** A Master run observed in the POC contained
`Sweeper` (phase 1), `Sweeper`/`NAN-FIRE BITE` (phase 4) and `Susanoo` (phase 5); only Susanoo
is in the V1 list. The V1 boss locations are exactly three named bosses, so the watcher must
filter on the boss identity, not on "roomType is Boss/FinalBoss".

### 1.1 Room fields that matter

| Field | Source | Meaning |
|---|---|---|
| `roomType` | `STBreedDungeonRoom` | `6` = `Boss`, `21` = `FinalBoss`, `9` = `Elite`, `23` = `SuperElite` |
| `stageIdx` | `STBreedDungeonRoom` | scene id, e.g. `Stage01/m_boss_su`; this is the boss key |
| `finished` | client/server room state | set only by the server after the room is won |
| `rewarded` | client/server room state | set when the room's reward is resolved (separate from `finished`) |
| `finishType` | server room state | `Normal`, `Perfect`, `Timeout` (quality, not success) |

### 1.2 Boss identity

`ModelBreedDungeon` resolves the id through `SceneStageBase` and follows
`RelatedSceneName` when the visible stage redirects to another row:

```js
getBossId(stageIdx) {
  let s = Xlsx.SceneStageBase.Get(stageIdx);
  if (s.RelatedSceneName.length) s = Xlsx.SceneStageBase.Get(s.RelatedSceneName);
  return s.BossId;
}
```

`SceneStageBase` fields used by the mod:

| Field | Meaning |
|---|---|
| `Idx` | stage key (`stageIdx`) |
| `Name` | scene/config name (often contains `boss_su`, `boss_ta`, `boss_mi`) |
| `BossId` | stable boss id used by tasks and the bestiary |
| `RelatedSceneName` | redirect to the real row when non-empty |
| `IsMasterBoss` | master-difficulty boss marker |
| `Serial` | display order in the bestiary |
| `Mode[]` | platform/mode list |
| `SceneTag`, `Cue`, `Block` | presentation metadata |

The bestiary groups by `Math.floor(BossId / 100)` (`window/pveplayerinfo/pagebossbase.js`)
and resolves names with the localization key `Monster_<id>` (`widget/monsterprofile.js`).
The V1 boss ids were resolved from the POC table dump and a live Master run:

| Stage marker | V1 boss | `BossId` | Family | Observed / source |
|---|---|---:|---:|---|
| `boss_su*` (`boss_suea`, `boss_sueam`, …) | **Susanoo** | `503301` | `5033` | live: `Stage05/boss_sueam`, phase 5 final, `roomType=21` |
| `boss_ta` | **Take-Mikazuchi** | `503601` | `5036` | `SceneStageBase` dump: `Stage06/boss_ta` |
| `boss_mi` | **Izanami** | `503401` | `5034` | `SceneStageBase` dump: `Stage06/boss_mi`; JS special-cases it on Expert phase 6 |
| `boss_leiji` | Reki (not V1) | `353201` | `3532` | `SceneStageBase` dump |
| `boss_ph` | Nine the Phantom (not V1) | `503701` | `5037` | `SceneStageBase` dump |

Use the **full `BossId`** (or the family) as a whitelist. Do not report every `Boss` room:
the phase bosses (`Sweeper`, `NAN-FIRE BITE`, Reki, Nine the Phantom, etc.) are not V1 boss
locations. The exact `BossId` values are stable data; the stage suffix can vary (`boss_su`,
`boss_suea`, `boss_sueam`, `boss_suea_s`, …).

## 2. The defeat path

### 2.1 A normal boss room

```
all monsters dead
  -> BattleBreed.NotifyBattleWin()          (gameplay/battle/battlebreed.js)
  -> BattleBreedRun.FinishStage()           (gameplay/battlebreedrun/battlebreedrun.js)
  -> RequestFinishStageData()
  -> server: BreedDungeonRoomFinish()
       -> FinishRoom()
            currentRoom.finished = true
            CheckFinishSpecialRoomTarget()
              rewardInfo.dungeonBossKilled.push(stageIdx)
              ModelPlayer.UpdateDungeonBossRecord(stageIdx, perfect, useTime, dungeonId)
              ModelPlayer.RecordKilledBosses(theme)
              TaskUtil.CheckTask(KillP0BossMtimes, 1, BossId)
       -> checkReward()/BuildFinishRes()
  -> client: curPhaseInfo.rooms[stageIndex-1] = res.roomInfo
            phaseInfo.finished = res.phaseFinished
```

The client response is the earliest point where the room shows `finished === true`. The
server's `FinishRoom()` is the authoritative point and fires **after** the room is won, not
on the killing blow itself; the difference is only the death animation/network round trip.

### 2.2 A final boss room

The final room is a `FinalBoss` room and takes the same path. Two special cases exist:

- `BattleBreed.FinishStage()` pays special attention to `boss_su` (Susanoo) and calls
  `BattleBreedRun.Quit(WinQuit)` directly after the special FX.
- `BattleBreed.FinishPhase()` checks `boss_mi` on Expert phase 6 and runs
  `BattleBreedSpShopP6Util.miBossWinPost()` before `Quit(Phase6FinalQuit)`.

Both cases still finish the room on the server first, so the room event is the common signal;
the `Quit` mode is the run-level signal (`docs/discovery/09-run-completion.md`).

### 2.3 What is not a boss defeat

| Event | Why it is not a defeat |
|---|---|
| Timeout / `NotifyTimeOut` | applies the room countdown buff/debuff; the room is not finished |
| Player death | `NotifyPlayerDie(self)` → `TriggerBattleLose` → `Quit(LoseQuit)`; room stays unfinished |
| Manual retreat | pause → `GiveUpAsync` → `Quit(MenuQuit)`; `ApiBreedDungeonQuit` uses `manualQuit=true` and clears the run without records |
| Elite / SuperElite kill | `Elite` (9) and `SuperElite` (23) are not in `BossRooms`; `UpdateDungeonBossRecord` is not called |
| Boss room retry after death | the same room is unfinished; only the successful retry finishes it |
| `BossDieShowing` | presentation flag used to wait for the death animation, not a completion record |

## 3. The server-side boss record

`ModelPlayer.UpdateDungeonBossRecord(stageIdx, perfect, useTime, dungeonId)` writes:

| Store | Granularity |
|---|---|
| `dungeonInfo.record.dungeonBossRecordMap[dungeonId].map[stageIdx]` | per dungeon + boss room |
| `dungeonInfo.record.bossRecordMap[stageIdx]` | per boss room, all non-Expert dungeons |
| `killTimes`, `perfectKillTimes`, `minFinishTime` | per boss room |

`GetRandomedBoss()` (server `breeddungeon.js`) also collects the `BossId` of every boss room
in the run and `AddBreedDungeonReward()` persists that list in
`dungeonInfo.randomedBoss`. This is a **run/dungeon aggregate**, not a per-character clear and
not an AP check.

The POC wraps `UpdateDungeonBossRecord` and logs a `SERVER_BOSS` line for every boss room. That
is the cross-check for the client `BOSS` line and gives the exact `BossId`/family/name.

## 4. Recommended approach

### 4.1 Hook at the room-finished edge

Install a JS watcher in every `JsEnv` after `GameGlobal.IsReady` (same bootstrap as discovery
07) and wrap the two client calls that can finish a room:

```js
const B = require('GamePlay/BattleBreedRun/BattleBreedRun').default;
const U = require('GamePlay/BattleBreedRun/BattleBreedRunUtil').BattleBreedRunUtil;

const finish = B.prototype.RequestFinishStageData;
B.prototype.RequestFinishStageData = async function (...args) {
    const res = await finish.apply(this, args);
    AfterRoomCheck(this, 'finishRoom');
    return res;
};

const reward = U.RequestSelectBlessReward;
U.RequestSelectBlessReward = async function (...args) {
    const res = await reward.apply(this, args);
    AfterRoomCheck(B.SilentInstance, 'selectReward');
    return res;
};

const V1_BOSS_IDS = new Set([503301, 503601, 503401]); // Susanoo, Take-Mikazuchi, Izanami

function AfterRoomCheck(run, source) {
    if (!run) return;
    const phase = run.curPhaseInfo;
    if (!phase || !phase.rooms || !phase.currentStageIndex) return;
    const room = phase.rooms[phase.currentStageIndex - 1];
    if (!room || !room.finished) return;
    if (room.roomType !== 6 && room.roomType !== 21) return;

    const scene = Xlsx.SceneStageBase.Get(room.stageIdx);
    const boss = scene.RelatedSceneName
        ? Xlsx.SceneStageBase.Get(scene.RelatedSceneName)
        : scene;
    if (!V1_BOSS_IDS.has(boss.BossId)) return; // phase bosses are not V1 locations

    EmitBoss(run.actorId, run.dungeonId, run.currentPhase, room.stageIdx,
             room.roomType, boss.BossId);
}
```

`RequestSelectBlessReward` is included because a reward-gated last room flips the phase
completion there (discovery 07 §3.3). It is not strictly required for a boss **room** kill —
the room is `finished` already — but it is the safe place to re-scan after the state settles.

### 4.2 Stable identifiers

```
roomType            6 (Boss) or 21 (FinalBoss)
stageIdx            room.stageIdx (readable stage key)
BossId              SceneStageBase.Get(stageIdx).BossId (follow RelatedSceneName)
bossFamily          floor(BossId / 100)
actorId             run.actorId == dungeon.actorInfo.fesActor.id
phaseIndex          run.currentPhase
```

V1 whitelist:

```
503301  Susanoo          (family 5033, stages boss_su*)
503601  Take-Mikazuchi   (family 5036, stage boss_ta)
503401  Izanami          (family 5034, stage boss_mi)
```

Location id recommendation:

```
bbee_<actorId>_boss_<BossId>          e.g. bbee_100301_boss_503301
```

Use `BossId`, not `stageIdx` (the same boss can have several stage rows) and not the
localized name (locale-dependent). Filter to the V1 whitelist; every other `Boss` room
(`Sweeper`, `NAN-FIRE BITE`, Reki, Nine the Phantom, …) is ignored.

### 4.3 Dedupe and repeat kills

| Scenario | Rule |
|---|---|
| Same boss killed in one run | one event per room; a run does not repeat a boss room |
| Same boss killed in a later run | no new check if AP state already has `(actorId, BossId)` |
| Retry after death | the room was not finished before, so the successful retry is the first event |
| Restore from a save on a finished boss room | adopt only if AP state does not already contain it; otherwise ignore |
| Different difficulty | same `(actorId, BossId)` location; difficulty is metadata |
| Team/co-op Breed | out of V1; `BattleBreedRun.SilentInstance` is individual-only |
| Explore/Boss Rush/other modes | no `BattleBreedRun`; the mode gate must reject them first |

### 4.4 Adoption from the save (best-effort)

`dungeonInfo.record.dungeonBossRecordMap` / `bossRecordMap` can tell that a boss was killed at
some point, but it has no actor or AP-seed binding and it is written per dungeon/stage. Do not
reconstruct boss locations from it. On a run restore, the live `STBreedDungeonRoom.finished`
flag is the only reliable adoption source, and only for the current phase (older phase
objects are scrubbed — discovery 07 §5.3).

## 5. Edge cases and failure modes

| Failure | Symptom | Mitigation |
|---|---|---|
| Hook installed only in the client env | no events | iterate every `JsEnv.jsEnvs`; log the installed wrapper list (the POC does this) |
| Boss killed, reward pending | room is finished but phase is not; a phase-only hook misses it | hook the room finish, not only `phaseFinished` |
| Final boss | `FinishPhase`/`Quit` may end the scene immediately | room event is emitted before `Quit`; also log `RUN_CLEAR` (`#9`) |
| `boss_su` special case | `Quit(WinQuit)` runs before the reward path | the room was already finished; emit at the room event |
| `boss_mi` Expert phase 6 | `miBossWinPost()` dialog runs before `Phase6FinalQuit` | the room event is emitted before the dialog |
| Restore/reconnect | current room may already be finished | adopt once using AP state; do not emit from persisted boss records |
| Same room visited twice (retry) | duplicate event | key by `(dungeonId, actorId, phase, stageIdx)` per session + AP state |
| Wrong id from `stageIdx` | location mismatch | always resolve `SceneStageBase` and follow `RelatedSceneName` |

## 6. Evidence index

### JS

| Symbol | File |
|---|---|
| `BattleBreed.NotifyPlayerDie`, `NotifyBattleWin`, `FinishStage` | `gameplay/battle/battlebreed.js` |
| `BattleBreedRun.FinishStage`, `FinishPhase`, `Quit` | `gameplay/battlebreedrun/battlebreedrun.js` |
| `BattleBreedRunBase.IsLastRoomInBreed`, `CurrentStageInPhase`, `currentRoom` | `gameplay/battlebreedrun/battlebreedrunbase.js` |
| `BattleBreedRunUtil.RequestSelectBlessReward` | `gameplay/battlebreedrun/battlebreedrunutil.js` |
| `ModelBreedDungeon.FinishRoom`, `CheckFinishSpecialRoomTarget`, `getBossId`, `GetRandomedBoss`, `GetRandomedBoss`/`AddBreedDungeonReward` | `server/model/breeddungeon.js` |
| `DungeonUtils.BossRooms`, `FightRooms`, `FightRoomType` | `server/module/dungeon.js` |
| `ModelPlayer.UpdateDungeonBossRecord`, `RecordKilledBosses`, `GetRandomedBoss` | `server/model/player.js` |
| `SceneStageBase` fields (`BossId`, `RelatedSceneName`, `IsMasterBoss`) | `gen/pbdef.js` |
| `Monster_<id>` localization / bestiary grouping | `window/pveplayerinfo/pagebossbase.js`, `widget/monsterprofile.js` |
| Room-skin markers `boss_su` / `boss_leiji` / `boss_mi` / `boss_ph` | `gameplay/battlebreedrun/battlebreedselectroomstageutil.js` |

### Tables

| Table | Used for |
|---|---|
| `SceneStageBase` | `stageIdx` → `BossId`, related scene, master-boss flag, serial |
| `BreedDungeonConf` | `maxPhase`, mode, PC single dungeons |
| `BreedDungeonPhaseConf` | phase themes and boss level |
| `BreedDungeonRoomConf` | `roomType`/`stageList` for boss and final-boss rooms |
| `TaskConf` | `KillP0BossMtimes`, `KillP0ModeP1Boss`, `PassFinalBoss` corroboration |

## 7. Runtime POC

The POC logs both sides of the signal:

- client: `BOSS` (`RequestFinishStageData`/`SelectReward`), `CLIENT_DEATH` (`FinalBoss` tag),
  `RUN_QUIT`/`RUN_CLEAR`;
- server: `SERVER_BOSS` (`UpdateDungeonBossRecord`), `SERVER_BALANCE_*`, `SERVER_SET_DEAD`,
  `SERVER_RUN_RECORD`.

God mode is Breed-only and can be toggled at runtime with `F8` (5× damage and player HP lock
when on; vanilla combat when off).

It also dumps `SceneStageBase` boss rows and the PC single `BreedDungeonConf`/phase tables to
`BepInEx/config/BbEeRunPoc/tables_env*.json`. That dump is the exact `BossId` ↔ boss-name
mapping and is the only data the static reading cannot guarantee. The first session resolved:

| Boss | `BossId` | Family | Stage | Observed |
|---|---:|---:|---|---|
| Susanoo | `503301` | `5033` | `Stage05/boss_sueam` | live: phase 5 final, `roomType=21`, `loc=Susanoo` |
| Take-Mikazuchi | `503601` | `5036` | `Stage06/boss_ta` | table dump |
| Izanami | `503401` | `5034` | `Stage06/boss_mi` | table dump |

The same run also produced non-V1 boss rows (`Sweeper` `355202`, `NAN-FIRE BITE` `356801`),
which confirms the whitelist is required.

The test procedure is in discovery 09 §7 (same session, same log). A successful boss test
shows, for each V1 boss room, a `BOSS` line and a matching `SERVER_BOSS` line with the same
`actor`, `phase`, `stageIdx` and `BossId`, and no `BOSS` line for non-V1 bosses unless the POC
is logging all boss rooms for discovery (the POC does; production must filter).

## 8. Implementation checklist

1. Install a `BossCompletionWatcher` in every `JsEnv`; wrap `RequestFinishStageData` and
   `RequestSelectBlessReward` (observe only).
2. Emit when `room.finished` and `room.roomType ∈ {Boss, FinalBoss}`.
3. Resolve `BossId` through `SceneStageBase.Get(stageIdx)` and `RelatedSceneName`.
4. Keep only the V1 whitelist (`503301`, `503601`, `503401`); ignore other phase bosses.
5. Use `(actorId, BossId)` as the location id; keep `phase`, `stageIdx`, `roomType`,
   `difficulty` as metadata.
6. Dedupe in AP state for the seed+slot and in a session set; adopt a finished room only if
   AP state does not already contain it.
7. Cross-check with `UpdateDungeonBossRecord` during rollout; do not make it the primary signal.
8. Gate on `BattleBreedRun.SilentInstance != null` (individual Breed only).
9. Log `actor`, `dungeon`, `phase`, `maxPhase`, `stageIdx`, `BossId`, `family`, `roomType`,
   `finished` on every event for support.
