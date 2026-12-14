# Discovery 04 — Manage or skip the tutorial

> Issue: [Magelon-png/BBEeArchipelagoMod#4](https://github.com/Magelon-png/BBEeArchipelagoMod/issues/4)
>
> Goal: determine how the tutorial is triggered, how to skip it without losing
> progression, and document the flags, the supported "already completed" path and the
> compensations the mod must grant.
>
> Status: **done** — flags, storage, login gate, supported skip paths and the
> compensations were established from the JS dump, verified with a read-only in-game
> probe, and the skip was validated end-to-end with a throwaway POC on a brand-new save
> (§9.5). The console flow is documented but out of V1 scope.

## 0. Answers at a glance

| Issue question | Answer |
|---|---|
| What flag(s) mark tutorial completion, and where are they stored? | The authoritative flag is `ModelTutorial.tutorialSteps["GuideNewbie"] = 1` — save model `SMPlayerTutorial` inside the slot save (`DataSave`). A second, **write-only mirror** is `customData["NewbieTutorial"] = "true"` in `ModelClientCustomData` (same slot save). The login gate reads **only** the guide progress. |
| Can the tutorial be skipped by writing those flags before/at first load? | **Yes, validated.** `Login.StartGame` loads the save (`TsDataSaveManager.LoadData`) before `OnLoginSuccess`, and the gate (`Login.enterLobbyAct91Plot`) runs after `await GuideManager.GetStatusFromServer()`. Writing `GuideNewbie = 1` through `GuideManager.SetAndSendGuideProg` at that seam prevents the tutorial on a brand-new save and persists it through the normal autosave; the POC in §9.5 skipped the tutorial on a new save (`before=0`, `after=1`, tutorial battle never created). Never post a partial progress map: the server replaces the whole map (§5). |
| What breaks if the tutorial is skipped? | One real loss: **achievement `9101` (`ETaskType.FinishNewbieTutorial`, max progress 1)** is not progressed. There is **no** `TaskConf` row of that type and the `GuideOpenRewardConf` table is **empty** on this build, so nothing else is granted by the tutorial. The `NewbieTutorial` mirror has no reader. The first Normal run still picks the newbie dungeon `1000` until the first run ends — same as vanilla. |
| Is there a supported "already completed" path the game itself uses? | **Yes.** The login gate treats `GuideNewbie >= 1` as complete and sets `NewbieTutorial = true`; the in-game **Skip Tutorial** button calls `BattleTutorial.SkipTutorial()`, which sets the same two flags plus the task check. The scripted completion (`NewbieTutorialEnd`) sets the guide progress too. `SideLoader.SetGuideProgress` is the dev equivalent, and `TrialVersionUtil.ReplayTutorial` is the supported inverse. |

**Recommendation:** wrap `GuideManager.prototype.GetStatusFromServer` in every `JsEnv`
and, only in AP mode and only when `GetGuideProgByIndex("GuideNewbie") < 1`, mirror
`BattleTutorial.SkipTutorial` without the battle cleanup: `CheckTask(All,
FinishNewbieTutorial, 1)`, `SetPlayerData("NewbieTutorial", true)`, then
`await SetAndSendGuideProg("GuideNewbie", 1)`. Do not touch `stdTryTimes`, do not write
the save payload offline, and do not replace the progress map.

## 1. Summary

There are **two different "tutorials"** in this game, and only the second is a
progression gate:

| Flow | Where | What it is | Progression flag |
|---|---|---|---|
| `NewbieAudioSettings` | login screen, `Login.OnButtonNewbieStart` | first-run audio setup dialog, shown when there is no archive | none |
| **BattleTutorial** | after login, `Login.enterLobbyAct91Plot` | scripted battle (`UI/S00_VirtualStageNewbie`, hero `102901`) that teaches movement/jump/dash/attack and hands off to the newbie Breed dungeon | `GuideNewbie` |

The battle tutorial is **not** a self-contained mode with its own completion record. It
is the first entry of the **guide** system: `GuideManager` owns a progress map
(`CurProgs`, served from `ModelTutorial.tutorialSteps`), and the tutorial's key is
`"GuideNewbie"`. Finishing or skipping the tutorial sets that key to `1`; the login gate
reads it on every subsequent login.

The tutorial mattering for Archipelago is the scripted battle: it forces a fixed hero
(`102901`) and a fixed stage, which conflicts with V1 character/starting-state
randomization. The flag write is therefore the whole problem to solve — the game already
has an "already completed" state.

## 2. What the tutorial is

### 2.1 Login gate (PC)

`Login.enterLobbyAct91Plot` (`window/login.js`) is the only place the PC tutorial is
started automatically (the only other place a tutorial battle is created is the explicit
`TrialVersionUtil.ReplayTutorial`):

```js
async enterLobbyAct91Plot() {
    const newbieDungeon = Xlsx.BreedDungeonConf.All.find(
        e => e.tag === "newbie" && e.platforms.includes(DB.PlatformXlsxVal.Value));
    const unlock = ContentUnlockUtil.IsUnlock("91Newbie_StdDungeonTimes<1").unlock;

    if (!GuideManager.s_GuideEnable
        || GuideManager.Instance.GetGuideProgByIndex("GuideNewbie") >= 1
        || newbieDungeon == null
        || !unlock) {
        if (GuideManager.Instance.GetGuideProgByIndex("GuideNewbie") >= 1
            || newbieDungeon == null) {
            U.SetPlayerData("NewbieTutorial", true);
        }
        // teleport to the avatar spot / lobby
    } else {
        await this.CreateTutorialBattle(newbieDungeon);
    }
}
```

The four conditions on a fresh PC save:

| Condition | Fresh-save value | Source |
|---|---|---|
| `s_GuideEnable` | `true` (static initializer, no setter found) | `gameplay/guide/guidemanager.js` |
| `GetGuideProgByIndex("GuideNewbie") >= 1` | `false` (`CurProgs` empty) | `SMPlayerTutorial.tutorialSteps` |
| newbie dungeon for the platform | `1000` (`tag="newbie"`, `platforms=[1,3]`) | `BreedDungeonConf` |
| `IsUnlock("91Newbie_StdDungeonTimes<1")` | `true` (`stdTryTimes = 0 < 1`) | `ContentUnlockConf` row, type 27 `StdDungeonTimes`, params `["<","1"]` |

So the tutorial is forced exactly once: while the guide progress is `< 1` **and** the
save has fewer than one finished standard run. On the probed save (`stdTryTimes = 8`)
even a reset `GuideNewbie` would not show it — the natural suppression is the run count,
but the reliable persistent switch is the guide key.

### 2.2 What the scripted battle does

`Login.CreateTutorialBattle(dungeon)`:

```js
const ctx = new GamePlay.BattleContextBase();
ctx.HeroID = 102901;                       // fixed hero, not the player's character
ctx.Stage = "UI/S00_VirtualStageNewbie";    // console: Console/Console_Newbie_0
ctx.BattleJsClass = "GamePlay/Battle/BattleTutorial";
ctx.DefaultMonsterLevel = BreedDungeonPhaseConf.Get(dungeon.breedDungeonId, 1).phaseLevel;
ctx.DefaultMonsterBossLevel = ...;
await BattlePreloader.CreateBattleEx(ctx, ...);
```

The battle is a normal `BattleJs` subclass (`gameplay/battle/battletutorial.js`):

* it has its own **Skip Tutorial** button (`Tutorial_SkipTip` confirmation);
* on win, `NotifyBattleWin()` → `enterBreed()` sets `GuideNewbie = 1` and runs the
  Breed-mode exit/hand-off sequence (`BattleProcess_BreedModeExitStageToRight` +
  `BattleBreedRun.EndEnter`; the hand-off is a no-op when no run instance exists);
* on skip, `SkipTutorial()` sets `GuideNewbie = 1`, `NewbieTutorial = true`, clears
  pause/input hints, quits to the lobby and runs the task check.

Console has a parallel `BattleTutorial_Console` gated by `GuideNewbieConsole` and
`ArcNewbie_ArcDungeonTimes<1`; it is out of V1 scope (§8).

## 3. The flags and where they live

### 3.1 Authoritative: `ModelTutorial.tutorialSteps["GuideNewbie"]`

| Property | Value |
|---|---|
| JS model | `Server/Model/Tutorial` → `ModelTutorial` (a `DataSaveWrapper`) |
| Protobuf | `SMPlayerTutorial` (`gen/pbdef.js`) |
| Save model name | `ModelTutorial` (registered in `ModelManager.createModelMap`) |
| Fields | `playerId`, `tutorialSteps: map<string,uint32>`, `rewardedSteps: map<string,uint32>`, `lastStepFinishedTimestamp` |
| API | `ApiTutorial.get` → `{ finishedSteps, rewardedSteps }`; `ApiTutorial.post` → `FinishSteps(finishSteps, res)` |
| Consumer | `GuideManager.GetStatusFromServer` copies `finishedSteps` into `CurProgs`; `GetGuideProgByIndex("GuideNewbie")` reads it |
| Stored in | the **slot save** (`DataSave` message `ModelTutorial`), not `PlayerData`/cloud |

The tutorial key is `"GuideNewbie"` with value `1`. The guide **row** that owns it is
`GuideOpen` id `"BreedNewbie"` — note that guide ids and progress keys are different
namespaces:

| GuideOpen field | Value |
|---|---|
| `id` | `BreedNewbie` (primary key; `GuideOpen.Get(...)` is by id) |
| `progIndex` | `GuideNewbie` |
| `progValue` | `1` |
| `enablePc` | `1` (also mobile) |
| `openEvent` | `[]` |
| `openUi` | `""` |
| `reqs` | `[{ checkType: 11 /* BreedFinishCount */, values: ["99999"] }]` |

The `reqs` sentinel (99,999 finished runs) means the row is **never "ready"** and never
opens a guide window through `openEvent`. It exists only so the login gate has a progress
key. `IsGuideReady` therefore cannot start the tutorial either; the only trigger is
`enterLobbyAct91Plot`.

### 3.2 Mirror: `customData["NewbieTutorial"]`

| Property | Value |
|---|---|
| JS model | `Server/Model/ClientCustomData` → `ModelClientCustomData` |
| Protobuf | `STClientCustomData.customData: map<string, bytes>` |
| Key | `"NewbieTutorial"` |
| Encoding | UTF-8 JSON text: `"true"` (4 bytes `74 72 75 65`) / `"false"` |
| Written by | `U.SetPlayerData("NewbieTutorial", bool)` → `ServerModel.SaveCustomData` → `ApiClientCustomData.post` |
| Default | `false`; `MigratePlayerDataToLocalSave` writes the default at save load |
| Readers | **none found** in JS or C# in this build. It is reset to `false` by `GameArchive` when all archives are deleted, and set by the skip/completion/login paths |

So `NewbieTutorial` is a **mirror/legacy flag**, not the gate. The mod should still set it
to stay byte-for-byte consistent with the vanilla skip path, but the design must not rely
on it.

### 3.3 Neither flag is `PlayerData`/cloud

Both live in the slot save because:
* `ModelTutorial` is a registered `DataSaveWrapper`;
* `"NewbieTutorial"` is in `PlayerDataKeysThatNeedsToStoreToSlotSaveFile`
  (`new Set(["NewbieTutorial","PveTeamMatch_SelectedFinalBoss","PvpPlayed"])`).

Consequence: the AP save namespace from discovery 06 isolates the tutorial state
automatically. A vanilla save can never see or affect the AP tutorial flag.

## 4. Where the tutorial is started and completed

### 4.1 Start

Only `Login.enterLobbyAct91Plot` (PC) / `enterLobbyArcPlot` (console). It is called from
`Login.OnLoginSuccess` when no Breed/Explore/BossRush run is being restored.

### 4.2 Scripted completion (win)

```
BattleTutorial.NotifyBattleWin()
  -> enterBreed()
     -> GuideManager.SetAndSendGuideProg("GuideNewbie", 1)
     -> BattleProcess_BreedModeExitStageToRight.start()
     -> BattleBreedRun.EndEnter()          // hands off to the run flow, no-op if none
```

`BattleJsExternCall.NewbieTutorialEnd()` does the same from the tutorial's scripted end:

```js
GuideManager.Instance.SetAndSendGuideProg("GuideNewbie", 1);
U.SetPlayerData("NewbieTutorial", true);
DB.Battle.Pause.Reset();
BattleJs.Instance.QuitToLobby();          // -> TaskUtil.CheckTask(All, FinishNewbieTutorial, 1)
```

Note that the win path does **not** set `NewbieTutorial` immediately; it is set on the
next login by the gate's `GuideNewbie >= 1` branch.

### 4.3 Supported skip (in-game button)

`BattleTutorial.SkipTutorial()` (`gameplay/battle/battletutorial.js`), added by the
"players can now choose to skip the new-player tutorial stage" patch:

```js
await GuideManager.Instance.SetAndSendGuideProg("GuideNewbie", 1);
U.SetPlayerData("NewbieTutorial", true);
DB.Battle.Pause.Reset();
this.StopInputHint();
await this.QuitToLobby();                 // -> TaskUtil.CheckTask(All, FinishNewbieTutorial, 1)
```

This is the canonical sequence to mirror. The mod does not need the battle-only parts
(pause reset, input hints, lobby teleport) because it marks the flag before any battle
exists.

### 4.4 Dev / inverse paths

| Function | Effect |
|---|---|
| `SideLoader.SetGuideProgress(map)` | overwrites `CurProgs` entries and posts; the dev way to write progress |
| `SideLoader.ResetAllGuides()` | zeroes every `CurProgs` entry and posts |
| `TrialVersionUtil.ReplayTutorial()` | sets `NewbieTutorial=false`, zeroes **all** `CurProgs`, posts, then creates the tutorial battle |
| `GuideUIBase.OnBtnSkip` (hidden debug) | sets `CurProgs[1]=99` and every `GuideOpenRewardConf` entry to its `progValue`, then posts — confirms "set + post all" is the game's own pattern |

`ReplayTutorial` proves the inverse is supported: the tutorial's state is entirely the
guide progress map (it resets **everything**, not just `GuideNewbie`).

## 5. The write path and its critical constraint

`GuideManager.SetAndSendGuideProg(index, value)`:

```js
if (value <= current) return;             // progress is monotonic
CurProgs[index] = value;
DB.GuideProgressChanged.Invoke(index, value);
await ForceSendStatus();                  // posts the WHOLE CurProgs map
```

`GuideManager.ForceSendStatus()` copies **all** `CurProgs` into
`ApiTutorial.post.finishSteps` and posts them.

The server handler:

```js
HandleApiTutorial.post(req) {
    const res = new ApiTutorial.post.res;
    const ret = ModelTutorial.Instance.FinishSteps(req.finishSteps, res);
    return ret.success ? Views.MakeResponse(res) : ...;
}
```

and `ModelTutorial.FinishSteps`:

```js
for (const key in finishSteps)
    if (this.data.tutorialSteps[key] != finishSteps[key])
        Analytic.ReportFinishStep(key, finishSteps[key]);

this.data.tutorialSteps = U.DeepCopy(finishSteps);   // <-- REPLACES the entire map

for (const key in finishSteps)
    if ((this.data.rewardedSteps[key] || 0) < finishSteps[key])
        this.data.rewardedSteps[key] = finishSteps[key];

Player.ModelPlayer.Instance.AddResource(EResourceChangeReason.TutorialReward, 0);
res.resChange = ...;
res.finishedSteps = U.DeepCopy(this.data.tutorialSteps);
res.rewardedSteps = U.DeepCopy(this.data.rewardedSteps);
```

**Pitfall:** posting a partial map (`{ "GuideNewbie": 1 }`) **wipes every other guide
progress entry**. Always go through `SetAndSendGuideProg` / `ForceSendStatus`, or post the
complete `CurProgs`.

`AddResource(TutorialReward, 0)` passes **zero resources** (the variadic resource list is
empty), so the tutorial step grants no items/currency. This matches the empty
`GuideOpenRewardConf` table found at runtime.

Persistence: `Views.MakeResponse` calls `TsDataSaveManager.SaveData()` (dirty++), and the
autosave flushes when `dirty >= 5` or more than 1 s elapsed. The write therefore lands in
the slot save without an explicit manual save.

## 6. What the tutorial grants, and what must be compensated

### 6.1 Runtime data (PC, current build)

Dumped by the probe from `Xlsx.*.All` (§9):

| Table | Rows | Tutorial-relevant rows |
|---|---:|---|
| `GuideOpen` | 103 | `BreedNewbie` (PC/mobile, `progIndex=GuideNewbie`, `progValue=1`) and `BreedNewbieConsole` (console) |
| `GuideOpenRewardConf` | **0** | **none — table is empty** |
| `TaskConf` | 356 | **none** with `type = 156` (`FinishNewbieTutorial`) |
| `AchievementConf` | 95 | **1**: id `9101`, `type=156`, `maxProgress=1`, `xboxId=2`, `playstation=true` |
| `ContentUnlockConf` | 479 | `91Newbie_StdDungeonTimes<1` (type 27 `StdDungeonTimes` `< 1`), `ArcNewbie_ArcDungeonTimes<1` (type 28 `ArcDungeonTimes` `< 1`) |
| `BreedDungeonConf` (`tag="newbie"`) | 2 | `1000` (platforms `[1,3]`, Normal, `maxPhase=4`), `3000` (platform `[2]`, Normal, `maxPhase=4`) |

### 6.2 Must be granted manually

| Loss | Why | Compensation |
|---|---|---|
| **Achievement `9101`** (`FinishNewbieTutorial`) | The only persistent side effect. The vanilla win and skip paths both call `TaskUtil.CheckTask(ETaskScope.All, ETaskType.FinishNewbieTutorial, 1)`; the login bypass branch (`GuideNewbie >= 1`) does **not**. Raw flag writing would leave the Steam/Xbox/PS achievement locked. | `TaskUtil.CheckTask(ETaskScope.All, ETaskType.FinishNewbieTutorial, 1)` |
| `NewbieTutorial` mirror | Set by `SkipTutorial`/`NewbieTutorialEnd`; the login bypass branch also sets it on the next login. No reader, but keeps the save consistent (and the archive-delete reset meaningful). | `U.SetPlayerData("NewbieTutorial", true)` |

The full guide-flag inventory — 103 `GuideOpen` rows filtered to **54 PC completion keys**, the
one-shot whole-map write and the side effects (no tasks/rewards; the first-lobby dialogue
`10000` no longer plays) — is in
[Discovery 46 §1.4/§2](../discovery/46-complete-tutorial-quests.md#14-guideopen--103-rows--69-pc-rows--55-pc-keys--54-completion-flags-a).
The #86 path above only needs `GuideNewbie`.

### 6.3 Not lost (do not "fix")

| Thing | Status |
|---|---|
| Guide rewards | `GuideOpenRewardConf` is empty; `FinishSteps` grants no resources. Nothing to award. |
| `TaskConf` progress | No row of type 156. `CheckTask` is still the correct call for the achievement. |
| The hand-off run | The tutorial win hands off to the normal run flow; the first Normal run (manual or after the tutorial) still selects the newbie dungeon `1000` while `stdTryTimes < 1` (`BreedPrepareUI` "EnterFight" → tag `newbie`). Identical run, just started manually. |
| `NewbieAudioSettings` | Login-screen audio setup, independent of `GuideNewbie`; still appears on a brand-new (archive-less) save. Not part of the battle tutorial. Leave it. |
| Character unlocks / starting items | Not granted by the tutorial battle. The fixed hero `102901` exists only for the scripted stage. |
| Lobby locks (`LobbySwitchConfig`) | `GuidePassed`/`GuideNotPassed` checks treat a finished guide as passed (finished guides leave `AllOpenGuides`), so completing `GuideNewbie` unlocks rather than locks. |
| `ControlRemapped` / `NewBieLogic` analytics | Cosmetic/telemetry only; `ControlRemapped` only controls a "tutorial finished" tip. |

## 7. Recommended approach

### 7.1 Seam: after `GetStatusFromServer`, before `enterLobbyAct91Plot`

`Login.StartGame`:

```js
TsDataSaveManager.Instance.LoadData();     // loads ModelTutorial from the slot save
await this.DoLogin();                      // -> RequestLogin -> OnLoginSuccess
```

`Login.OnLoginSuccess` (excerpt, order preserved):

```js
...
await MusicPlayerNetWorkHandler.GetCurMusic();
RedPointData.Red.U.Init();
await GuideManager.Instance.GetStatusFromServer();   // <-- CurProgs loaded here
...
await BattleBreedRunUtil.RequestRestoreBreedFightInfo();
await BattleExploreSend.RequestExploreDungeonInfo();
...
await BattleBreedExitUtil.RestoreBreedAndExplore(false)
    || await BattleTeamBossRushRunUtil.RestoreBossRush()
        ? i = true
        : (UseArcPlot ? this.enterLobbyArcPlot() : this.enterLobbyAct91Plot());  // <-- gate
```

The save is loaded, the progress map is populated, and the gate has not run yet. A
postfix on `GuideManager.prototype.GetStatusFromServer` is therefore both early enough
and late enough, and it covers fresh saves and restored runs alike.

Patch the **prototype** (not an instance) so the wrapper is in place before
`GuideManager.Instance` is created, and install it in every `JsEnv` that exposes
`require`.

### 7.2 Wrapper

```js
const GM = require('GamePlay/Guide/GuideManager').default;   // default export
const U  = require('Core/Util').U;
const T  = require('Server/Module/Task').TaskUtil;
const P  = require('Gen/pbdef');

const orig = GM.prototype.GetStatusFromServer;
if (!GM.prototype.__apTutorialPatched) {
    GM.prototype.GetStatusFromServer = async function (...args) {
        const result = await orig.apply(this, args);
        try {
            if (!globalThis.__apTutorialChecked) {
                globalThis.__apTutorialChecked = true;   // once per process/session
                if (apModeEnabled() && this.GetGuideProgByIndex('GuideNewbie') < 1) {
                    // order matters: CheckTask mutates ModelAchievement; the
                    // following POSTs mark the save dirty and flush everything.
                    T.CheckTask(P.ETaskScope.All, P.ETaskType.FinishNewbieTutorial, 1);
                    U.SetPlayerData('NewbieTutorial', true);
                    await this.SetAndSendGuideProg('GuideNewbie', 1);
                    log('tutorial marked complete');
                }
            }
        } catch (e) { log('tutorial skip failed: ' + e); }
        return result;
    };
    GM.prototype.__apTutorialPatched = true;
}
```

Notes:

* `GetStatusFromServer` is an `async` prototype method. The wrapper must `await` the
  original, never swallow its error, and always return its result.
* Guard on `apModeEnabled()` — the AP save namespace from discovery 06 already isolates
  the flags, but the guard makes the intent explicit and protects against a misconfigured
  boot.
* Guard on `GetGuideProgByIndex('GuideNewbie') >= 1` — the write is then idempotent: a
  second login, a reconnect within the same process, or an already-vanilla-completed save
  does nothing.
* `SetAndSendGuideProg` posts **all** `CurProgs`; never call `ForceSendStatus` with a
  hand-built partial map.
* If `CheckTask` is called **after** the guide POST's autosave, call
  `TsDataSaveManager.Instance.ManualSave()` once; the recommended order above avoids it.
* Do not call `GuideOpen.Get('GuideNewbie')` — `GuideOpen` is keyed by **id**
  (`BreedNewbie`), not by `progIndex`.

### 7.3 Replay/reset interaction

`TrialVersionUtil.ReplayTutorial()` zeroes **all** guide progress and sets
`NewbieTutorial=false` mid-session. The mod does not need to fight it: the wrapper
re-applies the skip at the next login. If replay is reachable from the AP client, treat it
as out of scope (the player explicitly asked to replay).

### 7.4 Why not a pure C# hook

The save model is JS (`ModelTutorial extends DataSaveWrapper`), the gate is JS
(`enterLobbyAct91Plot`), and the task/achievement APIs are JS. C# can only see the
`DataSave` bytes and the battle context; writing the protobuf model offline before first
load would create a slot file with LZ4/protobuf that the game did not produce. The JS
postfix is the same architecture already required by discovery 07, so it adds no new
dependency.

## 8. Console path (out of V1 scope)

The console/arc-plot flow is parallel:

* gate: `Login.enterLobbyArcPlot`, reading `GetGuideProgByIndex("GuideNewbieConsole")`
  and `IsUnlock("ArcNewbie_ArcDungeonTimes<1")`;
* battle: `BattleTutorial_Console`, `BattleJsClass "GamePlay/Battle/BattleTutorial_Console"`,
  stage `Console/Console_Newbie_0`;
* completion/skip: `SetAndSendGuideProg("GuideNewbieConsole", 1)`, same task check.

Runtime data exposed an inconsistency worth recording: the `BreedNewbieConsole` row has
`progIndex: "GuideNewbie"`, not `"GuideNewbieConsole"` — there is **no** `GuideOpen` row
with `progIndex = "GuideNewbieConsole"` in the dump. The console code still writes the
`GuideNewbieConsole` key. If console support is ever added, verify which key the gate
actually reads before copying the PC implementation.

## 9. Runtime verification

### 9.1 Method

A throwaway BepInEx plugin (`BbEeTutorialProbe`, built outside this repository,
**read-only**) that, after a startup delay, evaluates a JS snapshot every 5 s in every
`JsEnv` and writes `BepInEx/config/BbEeTutorialProbe/env<N>.json`:

* live state: `ModelTutorial.FinishedSteps` / `RewardedSteps`, `GuideManager.CurProgs`
  and `GetGuideProgByIndex` for the tutorial keys, `DB.PlayerData["NewbieTutorial"]`,
  `ModelClientCustomData.data.customData`, `stdTryTimes` / `arcTryTimes` /
  `normal_try_times`;
* tables: `GuideOpen`, `GuideOpenRewardConf`, `TaskConf`, `AchievementConf`,
  `ContentUnlockConf`, `BreedDungeonConf` (newbie rows);
* a read-only replay of the `enterLobbyAct91Plot` condition set.

It never calls `SetAndSendGuideProg`, `SetPlayerData`, `CheckTask` or any other mutating
API. The DLL was removed after the session; the plugins folder is empty again.

### 9.2 Session (completed)

One launch on the existing save, title screen → Start Game → lobby, then exit. Two
snapshots were captured:

| Moment | `GuideNewbie` | `tutorialSteps.GuideNewbie` | `stdTryTimes` | newbie dungeon | would start |
|---|---:|---|---:|---|---|
| title / pre-login | `0` | absent | not loaded | `[1000]` | false\* |
| lobby / post-login | `1` | `1` | `8` | `[1000]` | false\*\* |

\* The pre-login "would start" value is false only because the save models are not loaded
yet and the probe's `IsUnlock` replay was broken (§9.4). It is not a gate result; on a
fresh save the same conditions resolve to true (§2.1).

\*\* The post-login value is false because this save already has `GuideNewbie = 1`; the
tutorial was completed on it before the probe.

The pre-login row proves the seam: the guide manager exists but `CurProgs` is empty and
the save models are not loaded until `StartGame` → `LoadData` → `GetStatusFromServer`.
The post-login row shows the completed state of a real save.

### 9.3 Confirmed

1. **`GuideNewbie` is the tutorial flag.** The live save has `tutorialSteps` and
   `rewardedSteps` both containing `GuideNewbie: 1`, `CurProgs.GuideNewbie = 1`, and the
   login gate therefore bypasses the tutorial.
2. **`BreedNewbie` is the guide row** (`id` ≠ `progIndex`): `progIndex=GuideNewbie`,
   `progValue=1`, `enablePc=1`, `openEvent=[]`, `openUi=""`, `reqs` sentinel
   `BreedFinishCount >= 99999`. It exists only as the login gate's key.
3. **`NewbieTutorial` is stored as JSON text** in the slot save's custom data:
   `clientCustomData.NewbieTutorial = "true"`.
4. **`GuideOpenRewardConf` is empty** and `TaskConf` has no type-156 row. The tutorial
   grants no guide reward and no task.
5. **Achievement `9101` is the only task-like side effect**: `AchievementConf` row 9101
   has `type=156`, `maxProgress=1`, `xboxId=2`, `playstation=true`.
6. **The content-unlock condition is the run count**: `91Newbie_StdDungeonTimes<1` is
   `StdDungeonTimes < 1` (type 27) and `ArcNewbie_ArcDungeonTimes<1` is
   `ArcDungeonTimes < 1` (type 28). On the probed save `stdTryTimes = 8`, so the unlock
   is false; on a fresh save it is true.
7. **The PC newbie dungeon is `1000`** (platforms `[1,3]`, Normal, `maxPhase=4`); the
   mobile one is `3000`.
8. **The save is loaded before the gate**: `Login.StartGame` calls
   `TsDataSaveManager.LoadData()` and then `DoLogin`; `GetStatusFromServer` is awaited in
   `OnLoginSuccess` before `enterLobbyAct91Plot`.

### 9.4 Not verified / probe limitations

* The **read-only probe** did not exercise the write (by decision). The write is covered
  separately by the POC in §9.5.
* The probe's `IsUnlock` replay used the wrong object (`U.ContentUnlockUtil` instead of
  the module export), so `stdUnlock` was `undefined` in the JSON. The unlock was derived
  from the `ContentUnlockConf` row and `stdTryTimes` instead (§2.1, §9.3 item 6). This
  was the only read-only probe bug.
* The console flow was not exercised.
* `ReplayTutorial` mid-session and the win-path `enterBreed` hand-off were not exercised.

### 9.5 POC validation (completed)

A throwaway BepInEx plugin (`BbEeTutorialSkipPoc`, built outside this repository)
installed the wrapper from §7.2 at boot (`install=patched`) and, when
`GetGuideProgByIndex("GuideNewbie") < 1`, ran the compensations from §6.2. It was
installed before launch, a **new save** was created, and the game was started.

Observed POC state (`BepInEx/config/BbEeTutorialSkipPoc/state-env0.json`):

| Moment | `action` | `before` | `after` | `tutorialSteps.GuideNewbie` | `curProg` | `CreateTutorialBattle` called |
|---|---|---:|---:|---:|---:|---|
| title / pre-login | `pending` | — | — | `absent` | `0` | false |
| after login on the new save | `skipped` | `0` | `1` | `1` | `1` | **false** |

Log lines:

```
[POC] env 0: install=patched
[POC] env 0: pending|installed=true|before=undefined|after=undefined|steps=absent|curProg=0|battleStarted=false|error=
[POC] env 0: skipped|installed=true|before=0|after=1|steps=1|curProg=1|battleStarted=false|error=
```

**User confirmation:** creating a new save and starting the game skipped the tutorial and
landed directly in the lobby. The `CreateTutorialBattle` wrapper was never called.

This closes the open point of the discovery:

1. `GetStatusFromServer` is the right seam: the write happened before
   `enterLobbyAct91Plot`, so the gate saw `GuideNewbie = 1` and bypassed the tutorial.
2. The tutorial battle was never created (`battleStarted=false`), not merely skipped
   afterwards.
3. The write persisted in the new save (`tutorialSteps.GuideNewbie = 1` via the server
   `FinishSteps` path, `CurProgs.GuideNewbie = 1`).
4. No error was recorded (`error=`), including the achievement `CheckTask` and the
   `NewbieTutorial` custom-data write.

The POC was removed afterwards; `BepInEx/plugins` is empty again.

## 10. Pitfalls

1. **`GuideNewbie` is not the guide id.** The row id is `BreedNewbie`; `progIndex` is
   `GuideNewbie`. `GuideOpen.Get(...)` takes ids.
2. **`FinishSteps` replaces the whole map.** Posting `{GuideNewbie:1}` deletes every other
   guide progress. Use `SetAndSendGuideProg` / `ForceSendStatus`.
3. **`NewbieTutorial` is not the gate.** The login branch reads `GuideNewbie`; the custom
   data bool has no reader in this build.
4. **The task check is not in the login bypass.** Only the win/skip paths call
   `CheckTask`; writing the guide flag alone leaves achievement 9101 locked.
5. **`stdTryTimes` is not the tutorial flag.** It suppresses the tutorial naturally after
   the first finished run, but it is a run statistic; do not fake it.
6. **Do not write the save offline.** The slot file is an LZ4-framed protobuf `DataSave`;
   the JS path already persists through the normal autosave.
7. **Install the wrapper before login.** Patching `GuideManager.prototype` at boot is
   safe; patching an instance after `GetStatusFromServer` is too late for the first login.
8. **The wrapper must be installed in every `JsEnv`.** Only one env exposes the game
   modules in practice, but the rule from discovery 07 still holds: log per-env results.
9. **`s_GuideEnable` has no setter.** No need to handle a disabled guide system; it is a
   static initialized to `true`.
10. **The tutorial win path does not set `NewbieTutorial`.** It is set on the next login by
    the gate; do not assume the mirror is authoritative.

## 11. Evidence index

JS (decrypted `js_dump`):

| Symbol | File |
|---|---|
| `Login.enterLobbyAct91Plot`, `enterLobbyArcPlot`, `CreateTutorialBattle`, `StartGame`, `OnLoginSuccess`, `InitMenuItems` | `window/login.js` |
| `BattleTutorial` (`SkipTutorial`, `NotifyBattleWin`, `enterBreed`, `QuitToLobby`), `BattleTutorial_Console` | `gameplay/battle/battletutorial.js`, `gameplay/battle/battletutorial_console.js` |
| `BattleJsExternCall.NewbieTutorialEnd`, `GetControlSettingAndFinish` | `gameplay/battle/battlejsexterncall.js` |
| `GuideManager` (`GetStatusFromServer`, `SetAndSendGuideProg`, `ForceSendStatus`, `GetGuideProgByIndex`, `CurProgs`, `s_GuideEnable`) | `gameplay/guide/guidemanager.js` |
| `GuideUtils.CheckGuideReq`, `LobbySwitchCheckType` | `gameplay/guide/guideutils.js`, `gen/pbdef.js` |
| `GuideUIBase.OnBtnSkip` | `window/guide/guideuibase.js` |
| `ModelTutorial` (`FinishedSteps`, `RewardedSteps`, `FinishSteps`) | `server/model/tutorial.js` |
| `HandleApiTutorial` | `server/views/tutorial.js` |
| `ModelClientCustomData`, `STClientCustomData` | `server/model/clientcustomdata.js`, `gen/pbdef.js` |
| `SMPlayerTutorial`, `GuideOpen`, `GuideOpenRewardConf`, `AchievementConf`, `ContentUnlockConf`, `BreedDungeonConf` | `gen/pbdef.js` |
| `U.SetPlayerData` / `GetPlayerData`, `PlayerDataKeysThatNeedsToStoreToSlotSaveFile`, `ContentUnlockUtil.IsUnlock` | `core/util.js` |
| `TaskUtil.CheckTask`, `ETaskType.FinishNewbieTutorial` | `server/module/task.js`, `gen/pbdef.js` |
| `TsDataSaveManager` (`LoadData`, `SaveData`, autosave) | `manager/tsdatasavemanager.js` |
| `Views.MakeResponse` (dirty mark) | `server/views/viewbase.js` |
| `TrialVersionUtil.ReplayTutorial` | `gameplay/trialversionutil.js` |
| `SideLoader.SetGuideProgress`, `ResetAllGuides` | `sideloader/slguide.js` |
| `GameArchive` delete-all resets `NewbieTutorial` | `window/gamearchive_ohospc.js`, `window/gamearchive_mobile.js` |

C# (Il2CppInterop metadata, `dlls/Assembly-CSharp.dll`):

| Symbol | Note |
|---|---|
| `SMPlayerTutorial` (`TutorialSteps`, `Parser`) | save model type |
| `ETaskType.FinishNewbieTutorial` | enum value 156 |
| `GamePlay.BattleContextBase` (`HeroID`, `Stage`, `BattleJsClass`) | tutorial battle context |

Runtime probe: `BbEeTutorialProbe` (built outside the repo, removed after the session),
output `env0.json` and `LogOutput.log` `[Probe]` lines (kept outside the repository —
they contain save-specific data and must not be committed).

## 12. Implementation checklist (for the skip implementation issue)

1. Add a `TutorialSkip` JS installer that runs at `GameGlobal.IsReady` in every `JsEnv`.
2. Patch `GuideManager.prototype.GetStatusFromServer` (postfix, async, never alter the
   return value).
3. Gate on AP mode (discovery 06 namespace) and on
   `GetGuideProgByIndex("GuideNewbie") < 1`.
4. Mirror the vanilla skip:
   `TaskUtil.CheckTask(ETaskScope.All, ETaskType.FinishNewbieTutorial, 1)`;
   `U.SetPlayerData("NewbieTutorial", true)`;
   `await GuideManager.Instance.SetAndSendGuideProg("GuideNewbie", 1)`.
5. Never post a partial progress map; never write the save payload.
6. Log before/after (`GuideNewbie`, `stdTryTimes`, achievement state) for support.
7. Make it idempotent per session and per save (the progress check already guarantees it).
8. Do not touch `stdTryTimes`; the first Normal run will still use dungeon `1000` until
   the first run ends.
9. Leave `NewbieAudioSettings` alone; it is not the battle tutorial.
10. Acceptance test on a **fresh AP save**: login → no `BattleTutorial` battle, lobby
    reached, `tutorialSteps.GuideNewbie = 1`, `customData.NewbieTutorial = "true"`,
    achievement 9101 progressed; restart → still no tutorial and no duplicate posts.
    (The same flow was already validated on a normal new save by the POC in §9.5; re-run
    it once the AP save namespace from discovery 06 is active.)
