# Discovery 12 — Implement DeathLink

> Issue: [Magelon-png/BBEeArchipelagoMod#12](https://github.com/Magelon-png/BBEeArchipelagoMod/issues/12)
>
> Goal: send a DeathLink when the player **really dies** in an individual Breed run, kill the
> player on an incoming DeathLink without breaking the run state machine, and never echo a
> DeathLink-caused death back to the multiverse.
>
> Status: **runtime-verified by the user for every path except the boss-death / final-reward
> path** — the first POC run confirmed the death hook and produced four corrections (no pause
> "End" button, rest/reward links must kill, the raw cause must not be displayed, and the
> received death must be explicitly suppressed). The retest confirmed the fight kill, the
> paused kill, rest/shop/event, reward selection, pause **Abort** and **Return to title**, the
> production message, natural-death send and the no-echo marker. The boss-death / final-reward
> path remains open (§9); the POC procedure is in §8.

## 0. Answers at a glance

| Issue question | Answer |
|---|---|
| What counts as a "death" in Breed mode? | A **final HP-zero** of `Battle.PlayerSelf`: the C# `PlayerObj.OnHPZero` consumes a reborn first if `ActorAttrMgr.RebornRemain > 0`; only when no reborn is left does it notify death. The observable edge is `BattleBreed.NotifyPlayerDie(dead, killer)` with `dead == Battle.PlayerSelf`. |
| Which hook is the single reliable place? | `BattleBreed.prototype.NotifyPlayerDie` (JS), guarded by `dead == this.Battle.PlayerSelf`. The equivalent C# hook is a Harmony postfix on `BattleBase.NotifyPlayerDie`, additionally guarded by `triggerScript != false` and `BattleContextBase.BattleJsClass == "GamePlay/Battle/BattleBreed"`. |
| How do we kill the player on an incoming DeathLink? | In a live fight: `BattleJs.Instance.MannulBattleLose()` — the game's own forced-loss path (the `PDAssistant.OnEndClick` handler uses it; that button is not exposed in the retail pause menu). In a rest/shop/event room, reward selection or boss-death show: `BattleBreedRun.Quit(LoseQuit)` directly. Neither path calls `NotifyPlayerDie`, so neither can echo. |
| What states must be respected? | Apply only inside an individual Breed run: `BattleJs.Instance.BattleClassName == "BattleBreed"`, `BattleBreedRun.SilentInstance` exists, and `run.dungeon.finished == false`. Live fight → `MannulBattleLose`; `BattleState == End` inside the run (rest/reward/boss show) → `Quit(LoseQuit)`. Lobby, prep, other modes, results and an already-finished run are dropped. |
| How to avoid feedback loops? | Send **only** from `NotifyPlayerDie`; both kill paths bypass that hook. Set a `suppress` marker before applying and keep it until the run ends / the next run starts, never forward a received DeathLink, and never send from `Quit(LoseQuit)`. |
| Does dying become unrecoverable/soft-lock? | No. The forced death is the normal `LoseQuit` ending: result screen, then lobby/prep, run consumed as `dead=1`, `finished=0`. No clear, no run corruption. The only risk is calling the kill in a wrong state, which the gate prevents. |
| Which message is shown in-game? | Exactly `DeathLink received from {source}` (the sender's slot name), not the raw AP `cause`. The outgoing `cause` remains a full sentence for other games' clients. |
| Which AP client API sends/receives? | `Archipelago.MultiClient.Net` 6.7.1: `session.CreateDeathLinkService()`, `EnableDeathLink()`, `SendDeathLink(new DeathLink(source, cause))`, `OnDeathLinkReceived`. `Source` is the slot name (`session.Players.GetPlayerName(session.ConnectionInfo.Slot)`); `Cause` is the full sentence displayed by receivers. |

**Recommendation:** detect at `BattleBreed.NotifyPlayerDie`; kill with
`BattleJs.Instance.MannulBattleLose()` in a live fight and with
`BattleBreedRun.Quit(LoseQuit)` in the other in-run states (rest, reward, boss show). Gate on
`BattleClassName == "BattleBreed"`, an existing run and `run.dungeon.finished == false`. Treat
`Quit(LoseQuit)` as **not** a death signal for sending: the API-error give-up and the internal
`MannulBattleLose` path also use it.

## 1. What counts as a death in Breed mode

### 1.1 The death pipeline

Individual Breed is `BattleBreed` (`BattleClassName` = `"BattleBreed"`, `BattleJsClass` =
`"GamePlay/Battle/BattleBreed"`). The self-death edge is:

```js
// gameplay/battle/battlebreed.js
NotifyPlayerDie(dead, killer) {
  if (dead == this.Battle.PlayerSelf) {
    this.m_DungeonActiveInfo = BattleBreedRunUtil.GetDungeonActiveInfo();
    TaskUtil.CheckTask(ETaskScope.All, ETaskType.KilledByPnMonsterUsingP0ActorMtimes, 1, dead.BaseID, killer.BaseID);
    this.Battle.TriggerBattleLose();
    this.NotifyBattleLose();
  } else {
    // monster death, final-boss special case, item drops
  }
}
```

`NotifyBattleLose()` is async and is the visible death sequence:

1. unpauses/closes the battle pause UI (`UIMain.SetPauseVisible(false, All)`);
2. plays the player death show (`BattleUtils.SelfPlayerDieShow`, or a custom `selfKillCustomProc` BLL);
3. records `run.m_lastFailedRoomTime = Battle.FightTime`;
4. waits up to **7 s** for the player actor to reach `ActorActivity.WaitDestroy`, then **2.4 s**;
5. calls `BattleBreedRun.Quit(LoseQuit)`.

`Quit(LoseQuit)` then goes through `BattleResultUtil.OnBreedQuitNormal(false)`:
`ApiBreedDungeonSetDead(dead = true)` → result screen → `BreedDungeonBalance` records
`dead=1`, `finished=0` and increments the run counters (discovery 09 §1.2/§1.3).

C# side (metadata only, no bodies in `dlls/`):

| Member | Meaning |
|---|---|
| `GamePlay.BattleBase.NotifyPlayerDie(PlayerObj deadPl, PlayerObj killer, bool triggerScript = true)` | public entry called 3× in C#; invokes the JS `JsPlayerDie` callback |
| `GamePlay.BattleBase.PlayerSelf` | the local player actor |
| `GamePlay.BattleBase.BattleState` (`NotStart=0`, `Run=1`, `End=2`) | live-fight gate |
| `GamePlay.PlayerObj.OnHPZero(bool triggerDieLogic, bool triggerDieScript, ActorBase killer)` | HP-zero entry, **before** the reborn decision |
| `GamePlay.PlayerObj.Revive(Fp2 pos)` | reborn/revive helper |
| `GamePlay.PlayerObj.m_AlreadyNotifiedPlayerDie` | once-per-actor death notification guard |
| `GamePlay.BattleJsObject.JsPlayerDie` | the `(PlayerObj, PlayerObj)` callback bound to `BattleBreed.NotifyPlayerDie` |

### 1.2 HP zero is not always a death: reborns

`ActorAttrMgr` exposes `RebornMax`, `RebornUseCount`, `RebornRemain` and `IsHPZero`.
`RebornUseCount` is incremented when a reborn is consumed, and the JS run code tracks the
per-stage consumption:

```js
// gameplay/battle/battlebreed.js — room-finish statistics
let revived = Math.max(0, self.Attr.RebornUseCount - run.LastRebornUsedTime);
if (revived > 0) (activeInfo.stageReviveUsed ?? {})[Battle.CurStageModel.Name] = revived;
```

The reborn attributes are exposed through `EAttrType.RebornMax` / `RebornUsed` and are
tracked per stage. Modes without revives explicitly set `RebornMax = 0` (Challenge, Tryout,
CJBoss) and hide the HUD widget (`ShowReborn = Hide`); individual Breed leaves the reborn
display enabled. Therefore:

* HP zero with `RebornRemain > 0` is a **revive**, not a run-ending death;
* `NotifyPlayerDie` only runs on the death that actually ends the run.

The seam, lifetime and cap of an **item-granted** extra reborn (`EAttrType.ExtraRebornMax`,
restored through the run fesActor) are documented in
[Discovery 43](43-reborn-life.md).

This is a code-level conclusion (the C# bodies are not in the dummies); it must be confirmed
at runtime with a reborn blessing (§8).

### 1.3 Endings that look like a death but are not

`Quit(LoseQuit)` can be reached from three code paths. Only the first one is a real death:

| Path | Trigger | Server result | DeathLink? |
|---|---|---|---|
| **Player dies** | `BattleBreed.NotifyPlayerDie(self, killer)` → `TriggerBattleLose()` → `NotifyBattleLose()` | `dead=1`, `finished=0` | **send** |
| Internal forced loss | `PDAssistant.OnEndClick` → `BattleJs.Instance.MannulBattleLose()` | `dead=1`, `finished=0` | never (receive path) |
| API error → give up | `BattleBreedRun.TipErrorAndQuit` → "YES" → `Quit(LoseQuit)` | `dead=1`, `finished=0` | never |

**The retail pause menu does not expose the `OnEndClick` "End" button.** It offers **Abort /
Give up** (`OnGiveUpClick` → `GiveUpAsync` → `MenuQuit`) and **Return to title**
(`OnBackClick` → `QuitToGameEntryConfirm`/`QuitToMenuConfirm`). The `OnEndClick` handler is
still in `pdassistant.js` and is the game's own forced-loss implementation, but it is not a
user-facing action in this build. `MannulBattleLose` remains the correct API for an incoming
DeathLink in a live fight.

| Ending | Signal | Death? |
|---|---|---|
| Pause → **Abort / Give up** | `PDAssistant.OnGiveUpClick` → `BattleRunBase.Instance.GiveUpAsync()` → `MenuQuit` | no (no run record) |
| Pause → **Return to title** | `PDAssistant.OnBackClick` → `QuitToGameEntryConfirm`/`QuitToMenuConfirm` (scene change) | no |
| Timeout | `BattleBreed.NotifyTimeOut` → `timeOutLogic(0)` only shows the timer state | no |
| Alt-F4 / crash | run saved as a restorable `DB.BreedDungeon`; next login asks load/quit | no event |
| Last-boss clear | `SetBattleState(End)` then `Quit(WinQuit)`/`Phase6FinalQuit` | no |

### 1.4 Instant-kill effects

No player-facing instant-kill exists in this build. All damage goes through
`ActorAttrMgr.ChangeHPBy`/`SetHP` and ends at HP zero, which reaches `NotifyPlayerDie`. The
only direct "set HP to 0" helpers in JS target **summons**, not the player
(`BattleUtils.DestroySummonedPlayersByCaster`). The debug "kill" button uses
`BattleBase.GMKill()` (`BattleUI.OnKillClick`), which is a GM helper, not a gameplay path.

## 2. Death detection hook

### 2.1 Candidate signals

| Signal | Type | Fires on | Verdict |
|---|---|---|---|
| `BattleBreed.prototype.NotifyPlayerDie(dead, killer)` | JS method | final self death only | **recommended** |
| `BattleBase.NotifyPlayerDie(deadPl, killer, triggerScript)` | C# method | all death/cleanup paths; the `triggerScript` switch controls the JS callback | valid alternative; see §2.3 |
| `PlayerObj.OnHPZero(...)` | C# method | every HP-zero, including a reborn and disposable summons | rejected (pre-reborn edge) |
| HP polling (`Attr.IsHPZero`) | state | any zero-HP frame | rejected (rebirth race, no killer, no once guarantee) |
| `BattleBreedRun.Quit(LoseQuit)` | JS call | death **and** API error **and** internal forced loss | rejected for sending (false positives); used for the non-fight receive path |
| `dungeon.baseInfo.dead` / server `dead` | save state | after the result screen | rejected (too late, same false positives) |
| `BattleUIFinish` / `m_isWin` | UI | result screen | rejected (too late, UI only) |
| `BattleBreedRun.dieShowing` | JS static | — | unused in this build (declared, no reader) |

**Why `NotifyPlayerDie` is the right edge:** it is invoked by C# exactly when the actor death
is final (after reborns), it is the only place that starts the `LoseQuit` sequence for a real
death, and `PlayerObj.m_AlreadyNotifiedPlayerDie` already gives it once-per-actor semantics.
It fires before the 9.4 s animation, so the DeathLink is sent while the game is still in the
room.

### 2.2 Recommended wrapper (JS)

Install once, after `GameGlobal.IsReady`, in every `JsEnv.jsEnvs` entry (the game may run a
client env and a local-server env; a wrapper installed only in the wrong one silently does
nothing — discovery 07 §6.1):

```js
const B = require('GamePlay/Battle/BattleBreed').default;
const Run = require('GamePlay/BattleBreedRun/BattleBreedRun').default;

globalThis.__apDeathLink = globalThis.__apDeathLink || {
  outbox: [],          // local deaths for C# to drain
  inbox: [],           // incoming DeathLinks written by C#
  suppress: false,     // true while an incoming kill is in flight / until the run ends
  applying: false,
  lastIncoming: null,  // { source, at } of the DeathLink that caused the current death
};

const origNotifyPlayerDie = B.prototype.NotifyPlayerDie;
B.prototype.NotifyPlayerDie = function (dead, killer) {
  try {
    if (dead && this.Battle && dead == this.Battle.PlayerSelf) {
      const run = Run.SilentInstance;
      if (globalThis.__apDeathLink.suppress) {
        // A death we caused (defensive: both kill paths bypass NotifyPlayerDie).
        console.log('[AP-DL] local death suppressed');
      } else {
        globalThis.__apDeathLink.outbox.push({
          actorId: run ? run.actorId : 0,
          dungeonId: run ? run.dungeonId : 0,
          phase: run && run.curPhaseInfo ? run.curPhaseInfo.phaseIndex : 0,
          mode: run ? run.modeId : 0,
          killer: killer ? killer.BaseID : 0,
          t: Date.now(),
        });
        console.log('[AP-DL] LOCAL_DEATH actor=' + (run ? run.actorId : 0));
      }
    }
  } catch (e) {
    console.error('[AP-DL] NotifyPlayerDie wrapper: ' + e);
  }
  return origNotifyPlayerDie.apply(this, arguments);
};
```

`BattleBreed` is a **default** export (`require(...).default`). `BattleBreedRun` is also a
default export; `BattleBreedRunUtil` and `BattleBreedRunDefine` are named exports.

What is available at this edge (read **before** calling the original, while the battle is still
`Run`):

| Value | Source |
|---|---|
| character | `BattleBreedRun.SilentInstance.actorId` (same as `dungeon.actorInfo.fesActor.id`) |
| dungeon | `dungeonId` (`dungeon.baseInfo.id`), `modeId` (`dungeon.baseInfo.mode`) |
| depth | `curPhaseInfo.phaseIndex` |
| room | `currentRoomConf.roomType` |
| killer | second argument `killer` (`BaseID`; can be a normal monster) |

### 2.3 C# alternative (corroboration / logging)

If the implementation prefers to stay pure C# (the mode gate of discovery 02 already is):

```csharp
[HarmonyPatch(typeof(GamePlay.BattleBase), nameof(GamePlay.BattleBase.NotifyPlayerDie))]
static class BattleBase_NotifyPlayerDie_Patch
{
    static void Postfix(GamePlay.BattleBase __instance, GamePlay.PlayerObj deadPl,
                        GamePlay.PlayerObj killer, bool triggerScript)
    {
        if (__instance != GamePlay.BattleBase.Cur) return;
        if (deadPl == null || deadPl != __instance.PlayerSelf) return;
        if (__instance.BattleContextBase?.BattleJsClass != "GamePlay/Battle/BattleBreed") return;
        if (!triggerScript) return;                       // cleanup path, not a death
        DeathLinkBridge.OnLocalDeath(__instance.BattleContextBase.HeroID);
    }
}
```

`BattleContextBase.HeroID` is filled with `run.actorId` when the run creates the battle
(`BattleBreedRun.CreateBattle`: `context.HeroID = this.actorId`), so it is the actor id here.

Caveats:

* the C# method also runs when `triggerScript = false`; that flag is the game's "do not play
  the death script" switch (cleanup/remove paths), so it must be filtered;
* the JS hook runs only when the game enables the death script, which is exactly the death
  case, and gives direct access to the run metadata. Prefer the JS hook and use the C#
  postfix only for logging in the POC.

### 2.4 Why not `Quit(LoseQuit)`

Discovery 09 already recommends `Quit` for the **clear** because `WinQuit` is unambiguous.
`LoseQuit` is not: the API-error give-up and the internal `MannulBattleLose` path both call it.
Sending from `Quit(LoseQuit)` would broadcast a DeathLink for a deliberate give-up or an API
failure, and would make loop prevention depend on a flag instead of on the code path. It is
still the right **receive** path for the non-fight in-run states (§3.2), with the suppress
marker set.

## 3. Applying an incoming DeathLink

### 3.1 The state matrix

Checked **at apply time**, not at receive time. `BattleState` is
`csharp.GamePlay.BattleState` (`NotStart=0`, `Run=1`, `End=2`).

| State | Signal | Action |
|---|---|---|
| Lobby / main menu | `BattleJs.Instance` null or `BattleClassName == "BattleLobby"` | drop |
| Prep room | `BattleJsClass == "GamePlay/Battle/BattlePrepare"` (`BattlePrepareRun`) | drop |
| Other modes (Tutorial, Explore, Challenge, Boss Rush, Team/Co-op Breed, Tryout, PvP) | any `BattleClassName` other than `"BattleBreed"` | drop |
| Run already finished | `run.dungeon.finished == true` (final reward already taken, clear recorded) | drop |
| Live individual Breed fight | `"BattleBreed"` + `BattleState == Run` + live self + HUD | **apply** via `MannulBattleLose` |
| Pause menu open | same as above (`BattleState` stays `Run`) | **apply**; recycle `PDAssistant` first, then `MannulBattleLose` |
| Rest / shop / event room | `BattleBreed` + `BattleState == End` (set by `BattleBreedRestRoom.InitBattleStateAndCheckPlayerSelfOnNormalEnter`) | **apply** via `Quit(LoseQuit)` |
| Room reward / bless selection | `BattleBreed` + `BattleState == End` (set by `NotifyBattleWin` after `KillAllEnemyPlayers`) | **apply** via `Quit(LoseQuit)` |
| Boss-death show / clear transition | `BattleBreed` + `BattleState == End` + `run.dungeon.finished == false` (the final reward is not taken yet) | **apply** via `Quit(LoseQuit)` |
| Results / finish screen | `BattleJs.Instance` exited (`BattleExit` nulls it) | drop |
| Player already dead / reviving | `PlayerSelf.Attr.IsHPZero == true` | drop |
| HUD not ready yet (fight path) | `BreedUI`/`UIMain` null during an intro | drop (`Quit(LoseQuit)` does not need the HUD) |

The `run.dungeon.finished` guard is the clear protection: once the final reward has been taken,
the clear is secured and a DeathLink must not turn it into a loss. Before that, a death during
the boss show or the final reward selection is a normal loss (the run was not finished yet).

`IsFightRoomType(room.roomType)` is a useful log field, not a required condition: the
Normal-mode virtual stage (depth 99) has no `currentRoomConf` but is a real fight, and the
rest/reward rooms are identified by `BattleState == End` plus the existing run.

### 3.2 The forced death: `MannulBattleLose()` in a fight, `Quit(LoseQuit)` otherwise

There are two methods, one per state family. **Both bypass `NotifyPlayerDie`**, so the receive
path cannot echo. Choose by `BattleState`:

#### 3.2.1 Live fight: `MannulBattleLose()`

This is the game's internal forced-loss implementation. It is what `PDAssistant.OnEndClick`
calls; the retail pause menu does not expose that button. The double "n" is the game's
spelling; do not rename it.

```js
// gameplay/battle/battlebreed.js
async MannulBattleLose() {
  const self = this.Battle.PlayerSelf;
  self.BuffMgr.AddBuff("BattleWinProtect", U.FloatToFp(999), U.FloatToFp(9), 1, self);
  this.m_DungeonActiveInfo = BattleBreedRunUtil.GetDungeonActiveInfo();
  this.Battle.TriggerBattleLose();
  this.UIMain.SetPauseVisible(false, BattleUI.BattleUIMenuOps.All);
  this.BreedUI.HideBossUI();
  this.BreedUI.CsObj.gameObject.SetActive(false);
  BattleBase.Cur.BattleScene?.StartSceneEffect("Common/dead_012", ...);
  await this.Delay(2000);
  BattleBreedRun.Quit(BattleBreedRunQuitMode.LoseQuit);
}
```

Why it is the right method for a fight:

* it is a **supported** path (the game's own forced-loss handler), not a hook that bypasses the
  run-end state machine;
* it calls `TriggerBattleLose()`, so input/time-scale/UI behave like a death;
* it never calls `NotifyPlayerDie` → no natural echo;
* it works regardless of the player's HP, reborn count, shields or god-mode cheats;
* it closes the battle pause button UI.

One minor difference from a natural death: `MannulBattleLose` does **not** set
`run.m_lastFailedRoomTime` (only `NotifyBattleLose` does), so the result statistics can report
a slightly shorter fight time. The server outcome (`dead=1`, `finished=0`) is identical.

#### 3.2.2 Rest / shop / event room, reward selection, boss-death show: `Quit(LoseQuit)`

In these states `BattleState == End` and there is no fight to lose. `MannulBattleLose`'s
`BreedUI`/death-show steps are meant for a battle, so the clean path is the run-end method
itself:

```js
// lose = 2; call only when BattleJs.Instance.BattleClassName == 'BattleBreed'
// and run.dungeon.finished == false
BattleBreedRun.Quit(2);
```

What it does (`gameplay/battlebreedrun/battlebreedrun.js`):

* reads `BattleJs.Instance.Battle` (still the `BattleBreed` object in rest/reward rooms — the
  rest room is a helper inside the same battle);
* sets `TimeScale = 0`, kills the enemies quietly and removes the player;
* calls `BattleResultUtil.OnBreedQuitNormal(false)` → `ApiBreedDungeonSetDead(dead=true)` and
  the result screen;
* it never calls `NotifyPlayerDie` → no natural echo.

The `run.dungeon.finished == false` guard is essential: if the final reward has already been
taken, the clear is recorded and the link must be dropped instead of converted into a loss.

`Quit(LoseQuit)` is also the API-error give-up path. That is fine on the receive side because
the AP send hook is not `Quit`; see §4.

#### 3.2.3 Pause/UI trap (both paths)

`MannulBattleLose` waits 2 s with `this.Delay(2000)`, which is a `BattleDelayMgr` delay driven
by `NotifyTimeTick`. The pause window (`PDAssistant`) is what calls `PauseBattle(true)` on open
and `PauseBattle(false)` in `UninitForFightMode`; if the battle stays time-scaled at 0, the 2 s
delay may never elapse. Close the pause window through the game's own recycle path before
either kill path:

```js
const UIUtil = require('Core/UIUtil').default;
try { UIUtil.RecycleWindowByName('PDAssistant', true); } catch (e) {}
// UninitForFightMode -> PauseBattle(false) restores TimeScale.
```

`MannulBattleLose` also calls `UIMain.SetPauseVisible(false, All)`, which hides the pause
button; the recycle above is what restores the time scale. For the `Quit(LoseQuit)` path, the
reward/pause window may remain over the result screen until the scene transition; treat that
as a polish item to verify in the POC.

### 3.3 Why not the alternatives

| Alternative | Problem |
|---|---|
| `PlayerSelf.Attr.SetHP(0)` | goes through `OnHPZero`; a reborn would revive instead of ending the run, and a real death would call `NotifyPlayerDie` (echo) |
| `PlayerSelf.OnHPZero(true, true)` | same reborn problem, plus it is also used by cleanup paths |
| `BattleBase.GMKill()` | debug helper that kills all actors (`BattleUI.OnKillClick`), not a targeted player death |
| `MannulBattleLose()` in a rest/reward room | it is a fight-death show (`BreedUI`, death effect, 2 s delay); the run-end path is `Quit(LoseQuit)` |
| `BattleBreedRun.Quit(LoseQuit)` in a live fight | skips `TriggerBattleLose`, the death show and `m_DungeonActiveInfo`; use `MannulBattleLose` there |
| Adding damage until HP 0 | can be absorbed by shields/reborn, requires a killer actor and is not deterministic |

### 3.4 Apply algorithm

```js
const csharp = require('csharp');
const BattleJs = require('GamePlay/Battle/BattleJs').default;
const Run = require('GamePlay/BattleBreedRun/BattleBreedRun').default;
const WindowUtil = require('Core/WindowUtil').default;
const UIUtil = require('Core/UIUtil').default;

function canApplyDeathLink() {
  const js = BattleJs.Instance;
  if (!js || js.BattleClassName !== 'BattleBreed') return { ok: false, why: 'not-breed-battle' };
  const battle = js.Battle;
  if (!battle) return { ok: false, why: 'no-battle' };
  const run = Run.SilentInstance;
  if (!run) return { ok: false, why: 'no-run' };
  if (run.dungeon && run.dungeon.finished) return { ok: false, why: 'run-finished' };

  const self = battle.PlayerSelf;
  if (self && self.Attr && self.Attr.IsHPZero) return { ok: false, why: 'self-dead-or-missing' };

  if (battle.BattleState === csharp.GamePlay.BattleState.Run) {
    if (!self) return { ok: false, why: 'self-dead-or-missing' };
    if (!js.BreedUI || !js.BreedUI.CsObj || !js.UIMain) return { ok: false, why: 'ui-not-ready' };
    if (typeof js.MannulBattleLose !== 'function') return { ok: false, why: 'no-method' };
    return { ok: true, kind: 'fight' };
  }

  // Rest / shop / event, room reward, boss-death show: end the run with Quit(LoseQuit).
  return { ok: true, kind: 'non-fight' };
}

function applyDeathLink(source, cause) {
  const gate = canApplyDeathLink();
  if (!gate.ok) { console.log('[AP-DL] SKIP ' + gate.why); return false; }
  const state = globalThis.__apDeathLink;
  if (state.applying) { console.log('[AP-DL] SKIP already-applying'); return false; }

  state.applying = true;
  state.suppress = true;                 // never send the death caused by this link
  state.lastIncoming = { source: source, at: Date.now() };
  console.log('[AP-DL] RECEIVED ' + source + ' kind=' + gate.kind);

  try {
    // Production message, not the raw AP cause.
    WindowUtil.QueueMessages('DeathLink received from ' + source, 3);

    // Close the pause window first: its Uninit restores PauseBattle/TimeScale,
    // otherwise the MannulBattleLose delay may not tick while the game is frozen.
    try { UIUtil.RecycleWindowByName('PDAssistant', true); } catch (e) {}

    const p = gate.kind === 'fight'
      ? BattleJs.Instance.MannulBattleLose()   // fight death show + Quit(LoseQuit)
      : Run.Quit(2);                           // LoseQuit in rest/reward/boss show

    if (p && p.catch) {
      p.catch(e => {
        state.applying = false;
        state.suppress = false;
        console.error('[AP-DL] apply failed: ' + e);
      });
    }
    console.log('[AP-DL] APPLY ' + gate.kind + ' source=' + source);
  } catch (e) {
    state.applying = false;
    state.suppress = false;
    console.error('[AP-DL] apply threw: ' + e);
  }
  return true;
}

// Called by the C# pump on every tick (inbox empty or not), on the Unity main thread.
function tickDeathLink() {
  const state = globalThis.__apDeathLink;
  while (!state.applying && state.inbox.length > 0) {
    const dl = state.inbox.shift();
    applyDeathLink(dl.source, dl.cause);
  }
  if (state.applying && BattleJs.Instance?.BattleClassName !== 'BattleBreed') {
    state.applying = false;
    state.suppress = false;       // run ended; the next run may send naturally
    state.lastIncoming = null;
  }
}
globalThis.__apDeathLink.tick = tickDeathLink;
```

The `inbox` is filled by C# (see §6.7); `tickDeathLink` is called by the same C# pump. Because
the kill is async and the run ends after 2 s (fight) or immediately (non-fight), `applying` is
also the "one kill at a time" lock: a second DeathLink received in that window is handled by
the state gate (`run.dungeon.finished`/no battle), and a third after the run ended is dropped in
the lobby.

### 3.5 Drop policy (V1 decision)

A DeathLink is dropped only when there is **no in-run state left to kill**:

* no `BattleBreed` battle (lobby, prep, other modes, results screen);
* no `BattleBreedRun.SilentInstance`;
* `run.dungeon.finished == true` (the final reward is already taken, the clear is secured).

Rest/shop/event rooms, reward selection and the boss-death show are **not** dropped: they end
the run through `Quit(LoseQuit)`. This is a deliberate gameplay decision: a DeathLink received
before the run is finished should end it.

A DeathLink is still never queued for a later fight. Queueing would kill the player minutes
later, in a different room, with no visible connection to the event; that is more surprising
than a lost DeathLink and is what most AP clients do.

### 3.6 Threading

The AP socket delivers `OnDeathLinkReceived` on a background thread. The game and Puerts must
only be touched on the Unity main thread. Use:

* `ConcurrentQueue<DeathLink> pending` filled by the event handler;
* a `MonoBehaviour.Update()` (or the plugin tick) that drains it, writes the inbox with
  `env.Eval(...)` and calls the JS tick (`__apDeathLink.tick()`).

Never call `JsEnv.Eval` or any `BattleJs` method from the socket callback.

## 4. Loop prevention

### 4.1 The loops to close

| Loop | How it happens | Mitigation |
|---|---|---|
| **Self echo** | the server bounces a DeathLink back to its sender | the library drops a bounce equal to `lastSendDeathLink`; additionally ignore `dl.Source == selfName` |
| **Kill → re-send** | a received DeathLink kills the player, the local death detector fires and sends a new link | both kill paths (`MannulBattleLose` for a fight, `Quit(LoseQuit)` otherwise) **never** call `NotifyPlayerDie`; plus the `suppress` marker while applying |
| **Double kill** | two DeathLinks, or a pause + link, end the same run | `applying` flag + state gate (no run left / `run.dungeon.finished`) |
| **Duplicate local death** | the game notifies the same actor twice | `PlayerObj.m_AlreadyNotifiedPlayerDie` + one send per `NotifyPlayerDie` call |
| **Forwarding** | a client re-broadcasts a received link | never call `SendDeathLink` from the receive path |

### 4.2 The design rule

> **Send only from `NotifyPlayerDie`. Apply via `MannulBattleLose` in a fight and
> `Quit(LoseQuit)` in the other in-run states. Never send from `Quit(LoseQuit)`. Never forward
> a received link.**

The send hook and the kill paths are disjoint in this build, so the loop is structurally
impossible. The `suppress` marker is defense-in-depth for a future game patch that changes the
kill paths.

### 4.3 Received-death bookkeeping

The implementation must keep an explicit marker, not rely only on "the code paths happen to be
disjoint":

| Step | State |
|---|---|
| Receive a DeathLink | enqueue; do **not** call `SendDeathLink` |
| Before applying | `applying = true`, `suppress = true`, `lastIncoming = { source, at: now }` |
| During the forced death | if `NotifyPlayerDie` is observed while `suppress` is true, **do not** enqueue an outbox event; log `suppressed local death` |
| Run ends | keep `suppress` until the battle class leaves `BattleBreed` (result screen/lobby) |
| Next run starts | clear `suppress`, `applying` and `lastIncoming`; the next natural death may send |

The marker is what the user-visible requirement means: a death caused by a received DeathLink
must never be sent back to the multiverse. Do not clear `suppress` on the death event itself;
clear it only after the run has ended, otherwise a second death notification in the same run
could escape.

### 4.4 What the library already does

`DeathLinkService.OnPacketReceived` ignores a bounce whose `DeathLink` equals
`lastSendDeathLink` (`Source` + timestamp compared to the second). That only suppresses the
immediate echo of the client's **own last send**; it is not a substitute for the design rule
above. Bounces in general are broadcast to every client with the `"DeathLink"` tag, so a
client must never forward them.

## 5. Soft-lock and recoverability

### 5.1 What happens after a forced death

**Live fight:** `TriggerBattleLose()` stops the fight and records `m_DungeonActiveInfo`; 2 s
later `Quit(LoseQuit)` runs `OnBreedQuitNormal(false)`.

**Rest / reward / boss show:** there is no fight; `Quit(LoseQuit)` runs `OnBreedQuitNormal(false)`
directly.

Both then do the same server work:

1. `ApiBreedDungeonSetDead(dead=true)` → result screen;
2. `BreedDungeonBalance` re-derives `finished=0`, keeps `dead=1`, increments `tryTimes` /
   `stdTryTimes`, clears the live run;
3. the player returns to the lobby/prep and can start a new run.

The fight path is the same as a natural death minus the 7 s death-show wait; the non-fight path
is the run-end method alone. Neither is a save corruption or a soft lock.

### 5.2 Risk table

| Risk | Guard |
|---|---|
| Kill during the lobby/prep/other modes | `BattleClassName == "BattleBreed"` |
| Kill a run whose clear is already recorded | `run.dungeon.finished == false` |
| Kill during a rest/reward/boss show | allowed: `Quit(LoseQuit)` (the run is not finished yet) |
| Kill during a revive (`IsHPZero` but reborn pending) | `!PlayerSelf.Attr.IsHPZero` (fight path) |
| Kill before the fight HUD exists (intro/transition) | `BreedUI`/`UIMain` presence check (fight path only) |
| Kill while paused: 2 s delay never ticks or quit window stays | recycle `PDAssistant` (its `Uninit` restores `PauseBattle`/`TimeScale`) before the kill |
| Kill twice | `applying` flag + state gate |
| Alt-F4 during the 2 s kill window | the run is restored by `RestoreBreedAndExplore`; the player can quit it manually. Not a soft lock; the death may be lost |
| Reward window left over the result screen | close/queue it before `Quit(LoseQuit)`; verify in the POC (polish) |
| Team/Co-op Breed | `BattleClassName` is `"BattleTeamBreed"`/`"BattleCoopBreed"` → dropped |

### 5.3 Interaction with the clear/victory detection (#9/#10)

A DeathLink death is `Quit(LoseQuit)`, and discovery 09 already excludes `LoseQuit` from
`OnRunCleared`. So:

* no clear location is sent;
* no `SetGoalAchieved()` victory check is advanced;
* the death does not corrupt the per-character clear set.

The `run.dungeon.finished == false` guard is the clear boundary. Once the final reward is
taken, the run is a clear and the link is dropped; before that, a death during the boss show or
the final reward selection is a normal loss. The forced death *does* increment the run
counters, so it counts as a try for statistics and mode progression, exactly like a natural
death.

## 6. Archipelago client wiring

### 6.1 API surface (Archipelago.MultiClient.Net 6.7.1)

The library is the official C# client and targets `net6.0`. DeathLink is in
`Archipelago.MultiClient.Net.BounceFeatures.DeathLink`:

| API | Purpose |
|---|---|
| `session.CreateDeathLinkService()` (`DeathLinkProvider`) | creates the service bound to the session socket |
| `DeathLinkService.EnableDeathLink()` | adds the `"DeathLink"` tag via `ConnectUpdate` (no-op if already tagged) |
| `DeathLinkService.DisableDeathLink()` | removes the tag |
| `DeathLinkService.SendDeathLink(DeathLink)` | sends a `Bounce` with `tags: ["DeathLink"]` and `data: { time, source, cause? }` |
| `DeathLinkService.OnDeathLinkReceived` | event fired for a valid `Bounced` packet with the `"DeathLink"` tag |
| `new DeathLink(string sourcePlayer, string cause = null)` | source = slot/player name; cause = full sentence to display |
| `session.ConnectionInfo.Slot` / `session.Players.GetPlayerName(slot)` | resolve the local name |
| `DeathLink.Equals` | library-side echo filter (`Source` + timestamp to the second) |

The wire shape is exactly:

```json
{ "cmd": "Bounce", "tags": ["DeathLink"],
  "data": { "time": 1700000000.0, "source": "<slot name>", "cause": "<full sentence>" } }
```

`cause` is optional but the library documentation says it "should generally include a name as
if this entire text is what will be displayed".

### 6.2 Connect and enable

```csharp
using Archipelago.MultiClient.Net;
using Archipelago.MultiClient.Net.BounceFeatures.DeathLink;
using Archipelago.MultiClient.Net.Enums;

session = ArchipelagoSessionFactory.CreateSession(host, port);
var tags = deathLinkEnabled ? new[] { "DeathLink" } : Array.Empty<string>();
var result = session.TryConnectAndLogin(
    "BlazBlue Entropy Effect", slotName, ItemsHandlingFlags.AllItems,
    version: new Version(0, 6, 0), tags: tags);

if (result.Successful)
{
    deathLinkService = session.CreateDeathLinkService(); // DeathLinkProvider
    deathLinkService.EnableDeathLink();                  // no-op when the tag was sent above
    deathLinkService.OnDeathLinkReceived += OnDeathLinkReceived;
}
```

Send the tag at login when possible; `EnableDeathLink()` otherwise emits a `ConnectUpdate`.
The tag is what makes the server include this client in DeathLink bounces.

### 6.3 Send

```csharp
void SendLocalDeath(int actorId, int dungeonId, int phase)
{
    if (!deathLinkEnabled || !loggedIn) return;

    var selfName = session.Players.GetPlayerName(session.ConnectionInfo.Slot) ?? slotName;
    var character = CharacterName(actorId);             // docs/data/actor_names.txt
    var cause = $"{character} ({selfName}) died in a Breed run at depth {phase}";

    try
    {
        deathLinkService.SendDeathLink(new DeathLink(selfName, cause));
    }
    catch (ArchipelagoSocketClosedException e)
    {
        Log.Warning($"DeathLink not sent (socket closed): {e.Message}");
    }
}
```

* `Source` must be the slot name as known to the server: receivers and the library's echo
  filter use it.
* `Cause` is human-readable and should include the name. Keep it short and free of markup.
* Never retry or persist a DeathLink: a stale link would kill other players minutes later.

### 6.4 Receive

```csharp
readonly ConcurrentQueue<DeathLink> _pendingDeaths = new();
string _selfName; // set at login: session.Players.GetPlayerName(...) ?? slotName

void OnDeathLinkReceived(DeathLink dl)
{
    if (dl.Source == _selfName) return;      // defensive self filter
    _pendingDeaths.Enqueue(dl);              // background thread
}

// MonoBehaviour.Update() / plugin tick — Unity main thread
void PumpDeathLinks()
{
    while (_pendingDeaths.TryDequeue(out var dl))
    {
        if (!deathLinkEnabled) continue;
        EnqueueToJs(dl.Source, dl.Cause);    // inbox + tickDeathLink(), §3.4/§6.7
    }
}
```

Display the standardized message from the JS apply function (§3.4) before/while killing, using
the sender's slot name:

```js
WindowUtil.QueueMessages('DeathLink received from ' + source, 3); // exact production text
```

Do **not** use the raw AP `Cause` as the local message: `Cause` is written for other games'
clients. Pass `Source` and `Cause` through the inbox; only `Source` is displayed. The result
screen may replace the toast; also write the source/cause to the log.

### 6.5 Name and cause conventions

| Field | Value |
|---|---|
| `Source` | `session.Players.GetPlayerName(session.ConnectionInfo.Slot)` (fallback: configured slot name) |
| `Cause` (outgoing) | full sentence for other clients, e.g. `"Noel Vermillion (Alice) died in a Breed run at depth 3"` |
| Local receive message | exactly `"DeathLink received from {Source}"` |
| Cause when the killer is known | optionally `"... killed by {BaseID}"`; the run metadata is enough for V1 |

### 6.6 Reconnect, disable and slot data

* The tag is part of `ConnectionInfo.Tags` and survives a socket reconnect only if the client
  reconnects with the same tags; recreate the service and re-subscribe on a new session.
* `deathlink_enabled` should be driven by `slot_data` (the world publishes it; V1 says
  DeathLink is enabled) with a local config override for debugging.
* No AP state or DataStorage is needed: DeathLinks are ephemeral and are never deduped by the
  server.
* Do not replay a DeathLink received while disconnected.

### 6.7 C# ↔ JS pump (implementation shape)

The repository has no bridge yet; the zones/clear implementations need the same mechanism.
The POC pattern used by the reference project (`env.Eval<T>(...)` across `JsEnv.jsEnvs`) is
enough:

```csharp
// On the Unity main thread, every pump tick (~10 Hz), even when there is no work:
// the JS tick also clears the applying/suppress flags after the run ends.
foreach (var env in Puerts.JsEnv.jsEnvs)
{
    // local deaths: drain the JS outbox as JSON
    var json = env.Eval<string>(
        "JSON.stringify(globalThis.__apDeathLink ? globalThis.__apDeathLink.outbox.splice(0) : [])",
        "bbDlOut");
    // ... parse json, call SendLocalDeath(...)

    // incoming: append the inbox, then let JS apply on this thread
    foreach (var dl in pendingThisTick)
        env.Eval("globalThis.__apDeathLink.inbox.push(" +
                 JsonConvert.SerializeObject(new { source = dl.Source, cause = dl.Cause }) + ")",
                 "bbDlIn");
    env.Eval("globalThis.__apDeathLink && globalThis.__apDeathLink.tick()", "bbDlTick");
}
```

Notes:

* `JsEnv.jsEnvs` can hold more than one env; install the script in every env and log the
  `Idx`/result. A wrapper in the wrong env silently does nothing (discovery 07 §6.1).
* `Eval` must run on the main thread.
* Use a JSON string for the whole batch to avoid one `Eval` per event.
* If the plugin later exposes a C# static to the Puerts `csharp` module, the polling can be
  replaced by direct calls; the queue design is still needed for thread safety.

## 7. Evidence index

### JS (game dump)

| Symbol | File |
|---|---|
| `BattleBreed.NotifyPlayerDie`, `NotifyBattleLose`, `MannulBattleLose` | `gameplay/battle/battlebreed.js` |
| `BattleJs.BattleClassName`, `BattleJs.Instance`, `BattleExit`, `PauseBattle`, `BattleTimeTipState` | `gameplay/battle/battlejs.js` |
| `BattleBreedRun.Quit`, `TipErrorAndQuit`, `GiveUpAsync`, `CreateBattle`, `actorId`, `dungeonId`, `curPhaseInfo` | `gameplay/battlebreedrun/battlebreedrun.js` |
| `BattleBreedRunQuitMode` | `gameplay/battlebreedrun/battlebreedrunbase.js` |
| `BattleBreedRunDefine.IsFightRoomType` / `IsRestRoom` | `gameplay/battlebreedrun/battlebreedrundefine.js` |
| `BattleBreedRestRoom.InitBattleStateAndCheckPlayerSelfOnNormalEnter` (sets `BattleState.End`) | `gameplay/battle/battlebreedrestroom.js` |
| `BattleRunBase.GiveUpAsync` | `gameplay/battle/battlerunbase.js` |
| `PDAssistant.OnEndClick` / `OnGiveUpClick` | `window/pdassistant.js` |
| `BattleUtils.SelfPlayerDieShow`, `SelfPlayerDieShowByCustomBll`, `DestroySummonedPlayersByCaster` | `gameplay/battle/battleutils.js` |
| `BattleUIFinish.ShowWin` / results | `window/battle/battleuifinish.js` |
| `BattleCoopBreed.MannulBattleLose` (why the mode gate matters) | `gameplay/battle/battlecoopbreed.js` |
| `BattlePrepare` context (`BattleJsClass = "GamePlay/Battle/BattlePrepare"`) | `gameplay/battlebreedprepare/battlepreparerun.js` |

### C# metadata (`dlls/`, Il2CppInterop dummies)

| Type | Members used |
|---|---|
| `GamePlay.BattleBase` | `NotifyPlayerDie`, `PlayerSelf`, `BattleState`, `BattleContextBase`, `BattleJs`, `TriggerBattleWin`, `GMKill` |
| `GamePlay.BattleContextBase` | `BattleJsClass`, `HeroID`, `Stage`, `RandSeed` |
| `GamePlay.PlayerObj` | `OnHPZero`, `Revive`, `m_AlreadyNotifiedPlayerDie`, `Attr` |
| `GamePlay.ActorAttrMgr` | `RebornMax`, `RebornUseCount`, `RebornRemain`, `IsHPZero`, `SetHP` |
| `GamePlay.BattleJsObject` | `JsPlayerDie`, `CallWithParams` |
| `Puerts.JsEnv` | `jsEnvs` (static list), `Eval` / `Eval<T>` |

### AP client (`Archipelago.MultiClient.Net` 6.7.1 source)

| File | Relevant content |
|---|---|
| `BounceFeatures/DeathLink/DeathLinkService.cs` | tag check, `SendDeathLink`, `EnableDeathLink`, `DisableDeathLink`, `lastSendDeathLink` filter |
| `BounceFeatures/DeathLink/DeathLink.cs` | `Source`, `Cause`, `TryParse`, `Equals` (timestamp to the second) |
| `BounceFeatures/DeathLink/DeathLinkProvider.cs` | `CreateDeathLinkService` extension |
| `Helpers/ConnectionInfoHelper.cs` | `Slot`, `Tags`, `UpdateConnectionOptions` |
| `Helpers/PlayerHelper.cs` | `GetPlayerName(slot)`, `ActivePlayer` |
| `LoginResult.cs` | `Successful`, `SlotData` |

## 8. Runtime POC plan

The POC does not need an AP server: a local hotkey injects a synthetic `DeathLink` into the
same receive path, and the outgoing path logs the `DeathLink` it would send.

### 8.1 POC name and output

* Throwaway plugin `BbEeDeathLinkPoc`, built outside the repo, removed afterwards.
* Install the JS module in every `JsEnv.jsEnvs` after `GameGlobal.IsReady`; log
  `DL_INSTALL env=<idx> ok|fail`.
* Logs go to `BepInEx/config/BbEeDeathLinkPoc/poc.log`.
* Hotkeys: `F9` = inject an incoming DeathLink, `F10` = dump the state matrix, `F11` =
  toggle a "drop instead of apply" test flag.

### 8.2 What the POC logs

| Line | Contents |
|---|---|
| `DL_STATE` | `className`, `battleState`, `selfHpZero`, `run`, `actorId`, `dungeonId`, `phase`, `roomType`, `dungeonFinished`, `breedUi`, `pauseCount` |
| `DL_GATE` | gate result for a received link (`fight`, `non-fight` or the failing reason, source, cause) |
| `DL_RECEIVED` | accepted incoming link (`source`, `kind`) |
| `DL_APPLY_OK` | forced death started (`kind=fight` or `kind=non-fight`) |
| `DL_SKIP` | the failing gate reason |
| `DL_DROP_TEST` | the `dropOnly` test path (gate passed, kill skipped) |
| `DL_LOCAL_DEATH` | actor/dungeon/phase/mode/killer from the `NotifyPlayerDie` wrapper |
| `DL_SUPPRESSED_LOCAL_DEATH` | a self death observed while `suppress` is set (should not happen; report) |
| `C#_NOTIFY_DIE` | Harmony postfix: `deadSelf`, `jsClass`, `triggerScript`, `HeroID` |
| `DL_RUN_QUIT mode=N` | `BattleBreedRun.Quit` (`2` = LoseQuit, `0` = MenuQuit, `1`/`3` = win) |
| `WOULD_SEND` | the outgoing DeathLink that would be sent |

### 8.3 Session script

1. Start the game, enter the lobby. Press `F9` → expect `DL_SKIP not-breed-battle`.
2. Enter the prep room. `F9` → expect `DL_SKIP not-breed-battle` (`BattlePrepare`).
3. Start a run and enter the first fight. `F9` → expect `DL_GATE fight`, `DL_RECEIVED`,
   `DL_APPLY_OK kind=fight`, the death animation, the result screen, then the lobby; the in-game
   message must read `DeathLink received from POC`. Expect **no** `DL_LOCAL_DEATH` and no
   `C#_NOTIFY_DIE deadSelf=1`, and `DL_RUN_QUIT mode=2`.
4. Start a second run. Let a monster kill you (God mode off, see
   [`docs/reference/god-mode.md`](../reference/god-mode.md)). Expect exactly one
   `C#_NOTIFY_DIE deadSelf=1` (`triggerScript=1`) and one `DL_LOCAL_DEATH`, then one
   `WOULD_SEND` and `DL_RUN_QUIT mode=2`.
5. Reborn test: take a reborn blessing/attribute, die once. Expect a revive and **no**
   `DL_LOCAL_DEATH`; die again after the revives are spent → one `DL_LOCAL_DEATH`.
6. Pause menu: open the pause window, `F9` → expect `DL_APPLY_OK kind=fight`, the pause window
   closes, `TimeScale` returns to 1, the run ends (no hang at the 2 s delay).
7. Rest / shop / event room: `F9` → expect `DL_GATE non-fight`, `DL_APPLY_OK kind=non-fight`,
   `DL_RUN_QUIT mode=2`; the run ends as a death and the result screen appears. Note any rest
   UI left over the result (polish).
8. Room reward selection: while the reward cards are open, `F9` → `DL_GATE non-fight`,
   `DL_APPLY_OK kind=non-fight`, `DL_RUN_QUIT mode=2`; the run ends as a death. Note whether
   the reward window stays over the result screen.
9. Boss-death show / final reward selection:
   - `dungeonFinished=0` → `DL_GATE non-fight`, the run ends as a death (the clear was not
     secured yet);
   - after the final reward is taken (`dungeonFinished=1`) → `DL_SKIP run-finished`.
10. Pause → **Abort / Give up**: expect `DL_RUN_QUIT mode=0`, no death lines, no `WOULD_SEND`.
11. Pause → **Return to title**: no death lines and no `WOULD_SEND`.
12. After every ending, start a new run to confirm the game is not stuck and `suppress` is
    cleared (`DL_STATE` during the first fight).
13. Drop test: `F11`, then `F9` in a fight → `DL_GATE fight` + `DL_DROP_TEST dropOnly`, no run
    end; `F11` again.

### 8.4 Acceptance checks

* Incoming kill works in every in-run state: live fight (`kind=fight`), rest/shop/event, room
  reward and boss show (`kind=non-fight`).
* An already-finished run (`dungeonFinished=1`) is dropped (`run-finished`).
* A forced death is one `LoseQuit`, one `dead=1`, `finished=0`, no clear.
* A natural death sends exactly one DeathLink; every forced death sends none.
* Pause **Abort** and **Return to title** never send; the retail pause menu has no "End" button.
* The in-game message is exactly `DeathLink received from {source}`.
* Two `F9` presses in the same run cause one run end and no second send.
* After the run ends, the next natural death still sends (the suppression is cleared).

### 8.5 Runtime results (user, 2026-11-23)

The retest covered every path that was not in the first POC run, except the boss-death /
final-reward path. All of them behaved as documented:

| Scenario | Result |
|---|---|
| Fight kill (`kind=fight`, `MannulBattleLose`) | passed |
| Paused kill (pause window closes, no hang) | passed |
| Rest / shop / event room (`kind=non-fight`, `Quit(LoseQuit)`) | passed |
| Room reward selection (`kind=non-fight`, death result) | passed |
| Pause **Abort** (`MenuQuit`, no send) | passed |
| Pause **Return to title** (no send) | passed |
| In-game message is `DeathLink received from {source}` | passed |
| Natural death sends exactly one DeathLink | passed |
| No echo from a DeathLink-caused death | passed |
| Boss-death show / final reward selection | **not tested** |

The boss path is the same `Quit(LoseQuit)` receive path as the rest/reward rooms; the only
untested part is the `run.dungeon.finished` boundary at the final reward. It is left as an
implementation acceptance test (§9).

## 9. Not verified

Open after the user retest:

* **boss-death show / final reward selection** — the only untested in-run state; the
  `run.dungeon.finished` boundary at the final reward must be confirmed (death before the
  reward, drop after it);
* the reborn/HP-zero ordering (a revive must not send) — not part of the retest;
* the exact C# call sites of `NotifyPlayerDie` with `triggerScript=false`;
* alt-F4 during the 2 s kill window and the restore prompt;
* the real server bounce/echo (the POC injects locally; #22 owns the socket);
* Team/Co-op Breed (gated by class name; not tested).

## 10. Implementation checklist

1. Install a `BattleBreed.prototype.NotifyPlayerDie` wrapper in every `JsEnv` after
   `GameGlobal.IsReady`; filter `dead == Battle.PlayerSelf`.
2. Emit the local death with `(actorId, dungeonId, phase, mode, killer)`; C# sends one
   `DeathLink(source = slot name, cause = full sentence)`.
3. Never send from `Quit(LoseQuit)`: the API-error give-up and the internal forced-loss path
   share it.
4. On receive, enqueue on the socket thread; apply on the Unity main thread.
5. Gate on `BattleClassName == "BattleBreed"`, an existing run and
   `run.dungeon.finished == false`. In a live fight (`BattleState == Run`, live self, HUD)
   use `MannulBattleLose`; in rest/shop/event, reward selection and the boss show use
   `BattleBreedRun.Quit(LoseQuit)`. Recycle `PDAssistant` first (restores `TimeScale`).
6. Set `suppress`/`applying`/`lastIncoming` **before** the kill; keep `suppress` through the
   run end and clear it only when the next run starts. A local death while suppressed must not
   enqueue an outgoing link.
7. Add the `"DeathLink"` tag at login, subscribe to `OnDeathLinkReceived`, ignore own
   `Source`, and disable everything when the config/slot data says DeathLink is off.
8. Display exactly `DeathLink received from {source}` in-game; use the raw `cause` only for the
   outgoing link and the log. Never forward a received DeathLink.
9. Verify the reborn case, the non-fight `Quit(LoseQuit)` path, the `dungeon.finished` guard
   and the no-echo marker in the POC before shipping.
10. Reuse the same JS bridge for zones/clear (#7/#9); do not build a second one.
