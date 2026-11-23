# Discovery 09 — Detect when a run is completed successfully

> Issue: [Magelon-png/BBEeArchipelagoMod#9](https://github.com/Magelon-png/BBEeArchipelagoMod/issues/9)
>
> Goal: distinguish a **successful run clear** from defeat, retreat, timeout or a crash, so a
> clear location and victory progress are never awarded for a failed run.
>
> Status: **runtime-verified for the clear, death and manual-quit paths** — a full Master run
> produced exactly one `RUN_CLEAR` and a server `finished=1` record; the death run produced
> `LoseQuit` + `dead=1` + `finished=0`; the pause-menu quit produced `manualQuit=1` and no
> record. Restore adoption, timeout and alt-F4 remain reasoned from the code (see §7.6).

## 0. Answers at a glance

| Issue question | Answer |
|---|---|
| What run-end states exist? | `BattleBreedRunQuitMode`: `MenuQuit=0` (manual give-up / quit), `WinQuit=1` (normal clear), `LoseQuit=2` (death or fatal API error), `Phase6FinalQuit=3` (Expert final clear). The result screen also receives a `win` flag, but that flag is a presentation value. |
| Which one is authoritative? | The **server** state: `ModelBreedDungeon.finished === true` (`finalPhase && phaseRewarded`), recorded by `BreedDungeonBalance` when the result screen closes. A clear is `Quit(WinQuit)` or `Quit(Phase6FinalQuit)` **and** `dungeon.finished`. |
| When is it set — before or after results? | `finished` is set when the last room of the final phase is **rewarded**, before `FinishPhase()` calls `Quit`. The result screen (`BattleUIFinish.ShowWin`) then calls `ApiBreedDungeonQuit`; the server `BreedDungeonBalance` re-computes the same `finished` value and writes the save record. |
| Is there an explicit "run completed" event? | No single event. The reliable edges are `BattleBreedRun.Quit(mode)` and `BattleBreedRunUtil.OnBreedQuitNormal(win)` on the client, plus `BreedDungeonBalance` on the server. The state flag `dungeon.finished` is the observable result. |
| How do quits/crashes/alt-F4 surface? | The run is saved as a restorable `DB.BreedDungeon`. On next login `BattleBreedExitUtil.RestoreBreedAndExplore` asks load-or-quit; loading resumes the run, quitting calls `ApiBreedDungeonQuit` with `manualQuit=true` and clears it. A crash does **not** produce a clear. |
| Can a run be cleared repeatedly? | Yes. The save records per-actor `finishTimes`/`finishIds[]` aggregates, so the game itself does not dedupe AP locations. Dedupe by `(actorId, clear)` in AP state. |
| Recommended hook | A single `OnRunCleared` at `BattleBreedRun.Quit` for `WinQuit`/`Phase6FinalQuit`, verified against `dungeon.finished`; adopt an already-finished final phase on restore. Do **not** hook `OnBreedQuitNormal` alone (restore calls it with `win=true`). |

**Recommendation:** treat **`dungeon.finished` + a winning quit mode** as the clear, emit on the
`Quit` edge before the result screen, and persist the AP check; never use `m_isWin`, the
result screen, or the save's aggregate records as the primary signal.

## 1. The run-end state machine

### 1.1 Quit modes

```js
// gameplay/battlebreedrun/battlebreedrunbase.js
BattleBreedRunQuitMode = {
  MenuQuit: 0,
  WinQuit: 1,
  LoseQuit: 2,
  Phase6FinalQuit: 3,
};
```

`BattleBreedRun.Quit(mode)` is a static async method. Its branches:

| Mode | Path | Meaning |
|---|---|---|
| `MenuQuit` (0) | `ApiBreedDungeonQuit` with `manualQuit=true` → `QuitToPrep` | pause → give up, or quit to prep; **no run record** |
| `WinQuit` (1) | `BattleResultUtil.OnBreedQuitNormal(true)` | non-Expert final boss (Normal/Master), or a `boss_su` special case |
| `LoseQuit` (2) | `BattleResultUtil.OnBreedQuitNormal(false)` | player death, or a fatal API error dialog |
| `Phase6FinalQuit` (3) | `BattleResultUtil.OnBreedQuitNormal(true)` | Expert phase 6 (`boss_mi`) final |

Both winning modes pass `true` to the result path. `OnBreedQuitNormal(win)` then:

```
SendBreedEnd(!win)                    -> ApiBreedDungeonSetDead(dead = !win)
ShowBreedResult(..., win, ...)        -> result screen
```

The `dead` flag is **not** the clear test. It is set before the result screen and only tells
the server that the run ended by death; a run that cleared cannot also have a live unfinished
room, so `finished` and `dead` are normally mutually exclusive. A clear is determined by
`dungeon.finished`, not by `dead`.

### 1.2 Where `finished` comes from

```js
// server/model/breeddungeon.js
get phaseFinished() {
  // final boss room finished, or the last planned room finished
}
get phaseRewarded() {
  // final boss room rewarded, or the last planned room rewarded
  // also sets phase.finished = true
}
get finished() {
  return !!this.data.finished || (!!this.finalPhase && this.phaseRewarded);
}
```

The last room of the final phase must be **finished and rewarded**. A boss kill that still
has a reward pending is not a clear yet. `FinishPhase()` is called only after the reward path,
then it calls `Quit(WinQuit)` (or `Quit(Phase6FinalQuit)` on Expert).

### 1.3 Results screen and save

`BattleUIFinish.ShowWin()` (the win/lose result window) ends by calling
`BattleResultNetworkHandler.BreedDungeonQuit()`:

```
BreedDungeonQuit()
  -> ApiBreedDungeonQuit { manualQuit: false }
  -> server BreedDungeonBalance(req, res)
```

`BreedDungeonBalance`:

1. records potentials/blesses and the `FesActor`;
2. `AddBreedDungeonReward(...)` records the dungeon try/finish counters and the random bosses;
3. `UpdateDungeonActorRecord(actorId, this.phaseFinished, ...)`:
   - if `phaseFinished` is true it increments the actor's `finishTimes`, adds the dungeon id to
     `finishIds[]`, updates `minUseTime`, combo/score;
   - it always increments `tryTimes` / `stdTryTimes`;
4. if `this.finished` it runs the success-only tasks and writes heat/mode records;
5. otherwise it just clears the live run.

The save therefore stores **per-actor aggregates**, not "character X cleared this AP run". It
can tell that an actor has at least one finish, but it cannot identify the AP seed or which
attempt produced the location. The AP layer must own the per-character clear state.

## 2. Candidate signals

| Signal | Type | Verdict |
|---|---|---|
| `dungeon.finished` (`ModelBreedDungeon`, same getter on the client `BattleBreedRun.dungeon`) | state | **Authoritative success flag**; final phase + last room rewarded |
| `BattleBreedRun.Quit(WinQuit|Phase6FinalQuit)` | JS call | **Primary edge**; fires before the result screen |
| `BattleBreedRunUtil.OnBreedQuitNormal(true)` | JS call | Result path; also called by `RestoreFromHalfWay` for an already-finished final phase → false positive unless guarded |
| `BattleUIFinish.m_isWin` / `SetData(..., win)` | UI state | Presentation only; derived from the same win flag, not persisted |
| `STBreedDungeonRecord.actorRecordMap[actorId].finishTimes` / `finishIds[]` | persistent | Aggregate only; no AP seed, no per-attempt identity; useful as corroboration/adoption, not as the edge |
| `STBreedDungeonRecord.finishTimes[dungeonId]` | persistent | Per dungeon template, not per character |
| `dungeonInfo.finishedModeList` | persistent | Modes finished at least once, not per-character |
| `baseInfo.dead` | server state | Death marker, not a clear; does not gate `finished` |
| Results screen / `DB.BreedResult` | UI | May be a loss; do not report from it |

### 2.1 Why not `OnBreedQuitNormal` alone

`BattleBreedRun.RestoreFromHalfWay` contains:

```js
if (currentPhase == conf.maxPhase && curPhaseInfo.finished) {
    await BattleBreedRun.Instance.CreateBattle("UI/S00_VirtualStageSingleNewExplore");
    BattleResultUtil.OnBreedQuitNormal(true);   // restore of an already-cleared run
}
```

That path fires with `win=true` on a **reload** of a cleared run. It is a legitimate adoption
case, but it is not a new clear. A hook on `OnBreedQuitNormal` must therefore check that it is
not a restore (or dedupe in AP state). Hooking `Quit` avoids the restore path entirely, and the
restore case is then handled explicitly by the adoption rule (§3.3).

## 3. Recommended approach

### 3.1 One `OnRunCleared` hook

Wrap the static `Quit` and emit only for winning modes, after checking the run state:

```js
const B = require('GamePlay/BattleBreedRun/BattleBreedRun').default;
const origQuit = B.Quit;

B.Quit = async function (mode) {
    const run = B.SilentInstance;
    if (run && (mode === 1 || mode === 3)) {
        const d = run.dungeon;
        const max = Xlsx.BreedDungeonConf.Get(run.dungeonId).maxPhase;
        const finished = !!(d && d.finished) ||
            (run.currentPhase >= max && !!(run.curPhaseInfo && run.curPhaseInfo.finished));
        if (finished) EmitRunCleared(run.actorId, run.dungeonId, run.currentPhase, run.modeId);
    }
    return origQuit.apply(this, arguments);
};
```

Emit **once per run**; use a per-session `Set` plus the AP state for the seed+slot. `Quit` is
called before the result screen, which is the earliest safe moment and avoids the UI path.

### 3.2 Why the `finished` check is still needed

`Quit(WinQuit)` is also used by the `boss_su` special case and by the `ClearFinalBoss` restore
entry point. The mode alone is a strong hint but not proof. `dungeon.finished` (or
`currentPhase >= maxPhase && curPhaseInfo.finished`) confirms that the final phase was actually
rewarded. If a future build calls `Quit(WinQuit)` from a debug path, the check keeps the AP
location honest.

### 3.3 Adoption on restore / reconnect

On `BattleBreedRun.Restore` (or the first observation of `SilentInstance`), read the run state:

| State | Action |
|---|---|
| `currentPhase < maxPhase` | normal run; no clear |
| `currentPhase >= maxPhase` and `curPhaseInfo.finished` | adopt a clear **once** if AP state does not contain `(actorId, clear)`; otherwise ignore |
| `currentPhase >= maxPhase` and not finished | run is still in progress (or was restored before the reward); no clear |
| no `SilentInstance` | lobby/menu; no clear |

This recovers a clear that happened just before the mod stopped, and prevents a reload from
re-firing.

### 3.4 What to do on each non-clear ending

| Ending | Signal | Action |
|---|---|---|
| Player death | `NotifyPlayerDie(self)` → `TriggerBattleLose` → `Quit(LoseQuit)` + `SetDead(true)` | no clear; optionally report a death for DeathLink (`#12`), not a location |
| Manual retreat | `GiveUpAsync` → `Quit(MenuQuit)` | no clear; server clears the run with `manualQuit=true` |
| Timeout | `NotifyTimeOut` applies a buff/debuff; the run ends by death or by continuing | no clear unless the final room is actually finished/rewarded |
| Alt-F4 / crash | run saved; next login prompts load/quit | no clear; if the save was already at a finished final phase, the restore adoption rule applies |
| Fatal API error | `TipErrorAndQuit` → `Quit(LoseQuit)` or lobby | no clear |

### 3.5 Timing

Emit at the `Quit` edge, before the result screen. Do not wait for the results screen: it is a
UI state and the player may close the game before it, while the clear already happened. Do not
emit on `BreedDungeonBalance` as the primary edge: it runs later (after the result screen), can
be reached by a manual quit, and is not the earliest safe point. It is a good cross-check for
the POC and for validating the persisted `finished` value.

## 4. Persistence and idempotency

| Data | Where | Key |
|---|---|---|
| AP clear location | Archipelago state (seed+slot) | `bbee_<actorId>_clear` |
| Session cache | plugin memory | `HashSet<(actorId, dungeonId)>` |
| Local safety cache (POC / offline) | plugin config JSON | seed+slot + actor |
| Game save aggregate | `dungeonInfo.record.actorRecordMap[actorId].finishTimes` / `finishIds[]` | actor, dungeon template |

Rules:

1. A new run clear emits only if the AP clear location is not already in AP state.
2. A restore of an already-finished final phase adopts only if the location is absent.
3. A death/quit/timeout emits nothing.
4. The same character can clear repeatedly; the location is sent once per AP seed+slot.
5. Do not derive the clear location from `finishTimes`/`finishIds` alone: they are not bound to
   the AP seed and `finishIds` is the dungeon template, not a run id.

## 5. Edge cases and failure modes

| Failure | Symptom | Mitigation |
|---|---|---|
| Hook `OnBreedQuitNormal` only | reload of a cleared run emits again | use `Quit` + adoption, or dedupe in AP state |
| Report at the results screen | loss can be mistaken for a win; result may be skipped | report from `Quit` + `finished` |
| Report on `SetDead(false)` | `dead=false` also happens on a normal in-progress save | not a clear signal |
| Report on `dungeon.finished` poll without a baseline | a restored finished run emits again | baseline/adopt once + AP state |
| Final phase reward pending | `finished` is false until the reward is picked | hook `SelectBlessReward` or poll until `finished`; do not emit at the boss kill |
| `boss_su` special case | `Quit(WinQuit)` before the ordinary reward path | `finished`/`curPhaseInfo.finished` still true; the room event is already emitted |
| `Phase6FinalQuit` | different mode value | accept both `1` and `3` |
| Alt-F4 after the final room | save may be one room behind | adoption on next load; AP state is the only durable proof |
| Team/co-op | other run classes | gate on `BattleBreedRun.SilentInstance` (individual only) |

## 6. Evidence index

### JS

| Symbol | File |
|---|---|
| `BattleBreedRun.Quit`, `FinishPhase`, `Restore`, `RestoreFromHalfWay` | `gameplay/battlebreedrun/battlebreedrun.js` |
| `BattleBreedRunBase.BattleBreedRunQuitMode`, `IsLastRoomInBreed` | `gameplay/battlebreedrun/battlebreedrunbase.js` |
| `BattleResultUtil.OnBreedQuitNormal` | `gameplay/battleresult/battleresultutil.js` |
| `BattleResultNetWorkHandler.SendBreedEnd`, `BreedDungeonQuit` | `gameplay/battleresult/battleresultnetworkhandler.js` |
| `BattleUIFinish.ShowWin` | `window/battle/battleuifinish.js` |
| `BattleBreedExitUtil.RestoreBreedAndExplore` | `gameplay/battlebreedrun/battlebreedexitutil.js` |
| `BattleBreed.NotifyPlayerDie`, `NotifyBattleLose`, `NotifyTimeOut` | `gameplay/battle/battlebreed.js` |
| `ModelBreedDungeon.BreedDungeonBalance`, `SetDeadStatus`, `finished`, `phaseFinished`, `phaseRewarded` | `server/model/breeddungeon.js` |
| `ModelPlayer.UpdateDungeonActorRecord`, `AddBreedDungeonReward`, `GetBreedDungeonTryTimes` | `server/model/player.js` |
| `HandleApiBreedDungeonSetDead`, `HandleApiBreedDungeonQuit` | `server/views/dungeon.js` |

### Tables

| Table | Used for |
|---|---|
| `BreedDungeonConf` | `maxPhase` per dungeon/mode |
| `STBreedDungeonRecord` | `actorRecordMap`, `finishTimes`, `finishIds[]`, `tryTimes` |
| `TaskConf` | success-only `FinishBreed*` tasks (corroboration) |

## 7. Runtime POC and test procedure

### 7.1 What the POC logs

- `RUN_QUIT` on every `Quit`: `mode`, `win`, `resolved`, `actor`, `dungeon`, `phase`,
  `maxPhase`, `phaseFinished`, `dungeonFinished`.
- `RUN_CLEAR` only when `mode ∈ {1,3}` and the run is resolved.
- `RUN_RESTORE` / `RUN_RESTORE_CLEARED` for adoption.
- `CLIENT_DEATH` for self death and `FinalBoss`-tag deaths.
- `SERVER_BALANCE_ENTER/EXIT`, `SERVER_SET_DEAD`, `SERVER_RUN_RECORD` (`actorId`,
  `finished`) from the offline server.

The POC writes only to `BepInEx/config/BbEeRunPoc/`; it does not write the game save beyond
normal gameplay.

### 7.2 Session script (current save)

1. Start the game normally. Wait for the main menu/lobby; the POC installs after
   `GameGlobal.IsReady` and logs `JS env N install => ok|...`.
2. Enter a Breed run with a known character. The POC logs `GODMODE active ...` every 10 s.
   God mode is Breed-only: 5× damage dealt and no HP loss for the player. **Press `F8` to
   toggle it off** (logged as `GODMODE toggled OFF (F8)`) before the death test. The POC reads
   both legacy Unity input and Rewired; if the game still swallows `F8`, create
   `BepInEx/config/BbEeRunPoc/godmode.off` to disable it (delete the file to re-enable).
3. Clear one full run (all phases, including the final boss and its reward). Note the
   character name/id.
4. Start a second run; press `F8` to disable God mode, then die on purpose (or use the pause
   menu to quit after a few rooms).
5. Quit to the lobby and exit the game normally.
6. Send `BepInEx/LogOutput.log` and everything under `BepInEx/config/BbEeRunPoc/`
   (`poc.log`, `tables_env*.json`, `victory-state.json`).

If the goal is to see the victory path in this session, set
`BepInEx/config/BbEeRunPoc.cfg` → `[Poc] VictoryThreshold = 1` before step 2.
Leave it at `3` for the real V1 rule; the POC logs the threshold with every victory line.

### 7.3 Acceptance checks

- Clear: exactly one `RUN_CLEAR` with `win=1`, `resolved=1`, and a `SERVER_RUN_RECORD` with
  `finished=1`.
- Death: `RUN_QUIT mode=2 win=0`, `SERVER_SET_DEAD newDead=1`, no `RUN_CLEAR`, no
  `SERVER_RUN_RECORD finished=1`.
- Manual quit: `RUN_QUIT mode=0 win=0`, `SERVER_BALANCE_ENTER manualQuit=1`, no clear.
- Reload of a cleared run (optional): `RUN_RESTORE_CLEARED`, no duplicate clear if already in
  AP state.
- `victory-state.json` contains the cleared actor ids and `victorySent`.

### 7.4 Session 1 (partial): the clear path is confirmed

One full Master run with Noel Vermillion (`actor=100301`, dungeon `1002`, `maxPhase=5`) was
completed with God mode on. Actor ids follow the project table in
[`docs/data/actor_names.txt`](../data/actor_names.txt). The decisive lines were:

```text
RUN_QUIT|actor=100301|dungeon=1002|mode=2|phase=5|maxPhase=5|phaseFinished=1|dungeonFinished=0|...|win=1|resolved=1
RUN_CLEAR|actor=100301|...|mode=1|win=1
SERVER_SET_DEAD|actor=100301|...|dead=0|finished=1|phaseFinished=1|phaseRewarded=1|newDead=0
SERVER_BALANCE_ENTER|actor=100301|...|finished=1|phaseFinished=1|phaseRewarded=1|manualQuit=0
SERVER_RUN_RECORD|actor=100301|finished=1
```

Two facts from the session:

1. **`dungeonFinished` is still 0 on the client at the `Quit` edge** for this final boss;
   `phaseFinished=1` and `phase >= maxPhase` already prove the clear. The server `finished`
   getter becomes 1 immediately afterwards (`SERVER_SET_DEAD`, `BALANCE`). The `resolved`
   rule in §3.1 (`phaseFinished` fallback) is therefore required.
2. The final boss was **Susanoo** (`Stage05/boss_sueam`, `BossId=503301`) in phase 5, not a
   phase-4 boss. This is why `#8` now uses a 3-boss whitelist instead of every boss room.

The death and manual-quit cases were not captured in session 1 because `F8` was swallowed by
the game's Rewired input layer; the POC now reads Rewired's keyboard directly (and supports a
`godmode.off` kill-switch file).

### 7.5 Session 2 (completed): death and manual quit are not clears

With God mode disabled (via the config, because the POC's F8 polling was still gated to one
check per second), the second session captured:

**Death after one room (LoseQuit):**

```text
RUN_QUIT|actor=100301|...|phaseFinished=0|dungeonFinished=0|roomFinished=0|...|mode=2|win=0|resolved=0
SERVER_SET_DEAD|actor=100301|...|dead=0|finished=0|phaseFinished=0|phaseRewarded=0|newDead=1
SERVER_BALANCE_ENTER|actor=100301|...|dead=1|finished=0|phaseFinished=0|phaseRewarded=0|manualQuit=0
SERVER_RUN_RECORD|actor=100301|finished=0
```

No `RUN_CLEAR`, no `finished=1` record, and the tracker stayed unchanged.

**Pause-menu give-up (MenuQuit):**

```text
RUN_QUIT|actor=100301|...|phaseFinished=0|dungeonFinished=0|...|mode=0|win=0|resolved=0
SERVER_BALANCE_ENTER|actor=100301|...|finished=0|manualQuit=1
```

The server cleared the run without a `SERVER_RUN_RECORD`. The tracker was not touched.

The tracker file after both endings was still
`{"cleared":[100301],"victorySent":false}`.

### 7.6 POC note: the F8 hotkey

The first build checked `GetKeyDown(F8)` inside the 1 Hz POC tick, so it missed the one-frame
key event. It now polls input every frame (legacy input + Rewired) and keeps the
`godmode.off` file kill-switch. Session 3 confirmed both directions:
`GODMODE toggled ON (F8)` and `GODMODE toggled OFF (F8)`. The config `GodMode=false` path is
still the reliable fallback. The reusable patch design and traps are documented in
[`docs/reference/god-mode.md`](../reference/god-mode.md).

### 7.7 Not verified yet

Restore adoption of a finished final phase, timeout, alt-F4, and a DLC-character clear are
still reasoned from the code and not separately captured in this session.

## 8. Implementation checklist

1. Add an `OnRunCleared` emitter at `BattleBreedRun.Quit` for `WinQuit`/`Phase6FinalQuit`.
2. Require `dungeon.finished` (or `phase >= maxPhase && curPhaseInfo.finished`).
3. Add adoption on restore for a finished final phase; dedupe with AP state.
4. Never report on `LoseQuit`, `MenuQuit`, timeout, or the results screen.
5. Emit before the result screen; do not wait for `BreedDungeonBalance`.
6. Key the location by `actorId`; use `dungeonId`, `mode`, `phase` as metadata.
7. Send the clear location before the victory check (`#10`).
8. Log the quit mode, `dead`, `finished`, `phaseFinished`, `phaseRewarded` and `serverRecord`
   for support.
