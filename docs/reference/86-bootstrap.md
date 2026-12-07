# Tutorial skip, fully open lobby and pedestal (issue #86)

> Issue: [#86](https://github.com/Magelon-png/BBEeArchipelagoMod/issues/86).
> Discovery: [`../discovery/04-tutorial-skip.md`](../discovery/04-tutorial-skip.md) §5, §7, §12,
> [`../discovery/19-unlock-game-features.md`](../discovery/19-unlock-game-features.md) §4.7, §5.5, §11,
> [`../discovery/20-difficulty-model.md`](../discovery/20-difficulty-model.md) §12.5.
> Dependencies: [`75-character-firewall.md`](75-character-firewall.md) (starting character),
> `#87` (difficulty/heat state).

A fresh AP save must reach a usable lobby without playing the scripted tutorial or the
story: the tutorial is marked complete at the login seam, the owner-validated story chain
is written directly to `Reward`, dialogue `30000` is finished, the mode pedestal is usable
before the first run, and the prep room stays closed until #75 has granted the starting
character. A vanilla save is untouched because every patch is gated by the live `armed`
flag.

## Files

| File | Responsibility |
|---|---|
| `Bootstrap/ApBootstrapPolicy.cs` | Pure decision table (armed, save, login seam, tutorial battle, guide progress, fresh save, owned actor). Also the JSON evaluator used by JS. Unit-tested. |
| `Bootstrap/ApBootstrapBridge.cs` | C# wrapper around `bootstrap.arm`, `bootstrap.ensure`, `bootstrap.state` and the snapshot JSON parser. |
| `Bootstrap/ApBootstrapService.cs` | Main-thread pump: pushes the AP plan before login, polls the gameplay diagnostics, runs the post-login ensure pass, and reports the prep-room block. |
| `Runtime/ApJsBridge.cs` | Loads `js/bbee_bootstrap.js` and installs it after `bbee_characters.js` in the same `JsEnv`; exposes `ApJsBridgeResult.BootstrapPolicy`. |
| `js/bbee_bootstrap.js` | The only game-override JS: `GuideManager.GetStatusFromServer` postfix, tutorial skip, lobby story writes, `GuideUtils.GetTotalBreedTimes`, pedestal force-enable, prep guard, late `BattleTutorial.SkipTutorial`. |
| `Runtime/ApRuntimeHost.cs` / `Runtime/ApDiagnostics.cs` | Register/tick the service; F1/startup `bootstrap=…` summary. |

## Decision table

The JS collects facts and asks C# for one synchronous decision. The local JS mirror only
runs when the injected bridge is unavailable (a Puerts marshalling failure); it is not the
primary rule.

| Order | Condition | Decision |
|---:|---|---|
| 1 | AP disabled | `disabled` — no tutorial/lobby/pedestal/prep action |
| 2 | save not loaded | `wait-for-save` |
| 3 | `BattleJs.Instance.BattleClassName == "BattleTutorial"` | `late-tutorial` — call `SkipTutorial()`; do not wait for another login seam |
| 4 | login seam has not run (`GetStatusFromServer` not observed) | `wait-for-login` |
| 5 | `GuideNewbie < 1` | `tutorial` — mirror the vanilla skip |
| 6 | `normal_try_times == 0` and the lobby was not applied this save | `lobby` — write the story chain |
| 7 | no owned base actor | `prep-blocked` — the prep room stays closed until #75 grants the starting character |
| 8 | otherwise | `ready` |

The tutorial and lobby actions can be combined. `prep-blocked` is independent of them and
is also reported while the tutorial/lobby actions run.

## Login seam

`Login.OnLoginSuccess` fetches quests **before** `GuideManager.GetStatusFromServer()` and
enters the lobby **after** it. `bbee_bootstrap.js` post-fixes the prototype method (not an
instance), awaits the original, and never changes its return value or swallows its error:

```js
var result = await originalStatus.apply(this, arguments);
try { await onLoginSeam(this); } catch (e) { recordError(...); }
return result;
```

This is early enough to prevent `enterLobbyAct91Plot` from creating the tutorial battle and
late enough that the guide progress map and the save models are loaded.

### Tutorial skip

Only when armed and `GetGuideProgByIndex("GuideNewbie") < 1`:

1. `TaskUtil.CheckTask(ETaskScope.All, ETaskType.FinishNewbieTutorial, 1)` — the only
   persistent side effect of the tutorial (achievement `9101`).
2. `U.SetPlayerData("NewbieTutorial", true)` — the vanilla skip mirror.
3. `await GuideManager.Instance.SetAndSendGuideProg("GuideNewbie", 1)` — posts the **whole**
   `CurProgs` map. A hand-built partial map would replace every other guide entry.

The wrapper is idempotent: a second login, a reconnect, or an already completed save is a
no-op. `stdTryTimes` is never written.

### Fully open lobby

Only for a fresh save (`ModelPlayer.GetBreedDungeonRecord().normal_try_times === 0`) that
was not bootstrapped this save load:

* main chain `[1, 2, 3, 4, 5, 6, 61, 7, 8]` written **in order**, then side quest `2000`;
* every missing entry is created with `createQuest(id)`, then `state = Reward` and
  `needFinishPrompt = false`;
* **never** `HandIn`, **never** `Finished`, **never** `FinishAllDialogue`;
* dialogue `30000` is unlocked if missing and then marked `finished`;
* `await QuestNetWorkHandler.GetQuests()` runs after the writes (mandatory: the first
  fetch happened before this seam, so the lobby locks would otherwise stay stale);
* `TsDataSaveManager.Instance.ManualSave()` flushes the batch; a write while `_isSaving`
  is retried on the next ensure pass.

Writing the chain in order keeps `ModelQuest.CheckQuestStatus` from force-finishing and
handing in an earlier main quest on the next login (which would grant `Item 4001` and
bypass #75). `Item 4001` is never granted here.

The full-quest analysis — all 71 PC rows, the stable `Reward` terminal state, the crystal and
plot-fragment blockers and the safe 32-quest subset — is in
[Discovery 46](../discovery/46-complete-tutorial-quests.md). It confirms this chain is the
safe starting subset, not a licence to write every quest.

### Modes and pedestal

`GuideUtils.GetTotalBreedTimes` is wrapped client-only to return `max(1, value)`; the real
save record is not touched. The wrapper also lets the diagnostics report the real value.
After every `BattleLobbyLockSwitch.RefreshStage`, the `IModeSelect` interactable and
`DecorationFloorPlat` are force-enabled (the vanilla check also reads
`HeatUtil.ModeOpen(Normal)`, which is independent from the run count).

`Normal`, `Master` and `Expert` are added to `baseInfo.availableMode` when missing. #86
only makes them available in the model; #87 mirrors the complete list into
`DB.Heat.AvailableMode` so the pedestal reads them. Heat forcing, the Expert default and
the read-only heat menu are V1.1
([#108](https://github.com/Magelon-png/BBEeArchipelagoMod/issues/108)); see
[`87-difficulty-lock.md`](87-difficulty-lock.md).

### Prep-room precondition

`ModuleEnterPrepare.BreedPrepareEndRun` and `BreedPrepareStartRun` are wrapped. While AP is
armed and no base actor is owned, the transition is refused and `prepBlocked` is
incremented. The C# pump shows the existing “waiting for Archipelago” character toast once
when the counter changes. This is the #86 side of “do not enter the prep room without the
`slot_data` grant”; the grant itself belongs to #75 and never happens here.

## Late install

If the runtime is installed after the tutorial battle was created, the next ensure pass
sees `BattleJs.Instance.BattleClassName == "BattleTutorial"` and calls
`BattleTutorial.SkipTutorial()` (the supported in-game skip). The lobby story write waits
for a later login seam in that case; a late lobby bootstrap may need one restart. This is
documented, not silently retried forever.

## Diagnostics

`bootstrap.state` returns:

* module/patch state: `armed`, `patched`, `patchParts`, `loginSeen`, `tutorialSkipped`,
  `lobbyApplied`, `busy`, `savePending`, `policyFallback`;
* counters: `tutorialSkips`, `lateSkips`, `lobbyWrites`, `modesAdded`, `saves`,
  `pedestalForced`, `prepBlocked`, `errors`;
* gameplay facts: `GuideUtils.GetGuideLockStatus()` (`lockParts`, `lockPlotFragment`,
  `lockHeat`), `GetDungeonAvailableMode()`, `heatRecord.currentLevel`, owned actor count,
  `normal_try_times`, `elevator2fRequireTask`, quest 8 state, `GetTotalBreedTimes`,
  `Item 4001`, `NewbieTutorial`, active tutorial battle.

`ApBootstrapService` logs the state when it changes and F1/startup print
`bootstrap=…` through `ApDiagnostics`.

## Runtime acceptance

- Fresh AP save, login → no `BattleTutorial`; lobby reached; F1
  `guide=1 newbie=True lobby=open lock=[]`; `tutorialSteps.GuideNewbie = 1`;
  `customData.NewbieTutorial = "true"`; achievement `9101` progressed.
- Restart → no tutorial, no duplicate quest/dialogue write. Quest 8 and 2000 stay `Reward`.
- Station/elevator open; run entrance, prep room, hero select and potential selection work;
  `IModeSelect` is interactable; `LockParts=[]`; `Normal`, `Master`, `Expert` are listed.
- `Item 4001` stays 0; only AP-granted characters exist (#75); the unlock button/shop cannot
  unlock anybody.
- No quest cascade (`Finished` demotion/auto-hand-in) and no `4001` reward.
- Vanilla save: `armed=False`; no tutorial/lobby/mode/prep change.
- Late install during an active tutorial: `SkipTutorial()` runs; a restart may be needed
  before the lobby story write.

Runtime evidence is filled in after the in-game pass; unit/build checks are listed below.

## Pitfalls

1. **`GetStatusFromServer` must be patched on the prototype and awaited.** An instance
   patch is too late for the first login; not awaiting it lets `enterLobbyAct91Plot` start
   the tutorial before the write.
2. **Never post a partial guide map.** `SetAndSendGuideProg` posts the whole `CurProgs`.
3. **Never `HandIn`.** It grants quest rewards (`4001`/currency). Direct `Reward` is stable;
   `Finished` is re-validated and demoted.
4. **The client quest DB is stale at the seam.** `GetQuests()` must run after the write.
5. **`ManualSave` is an instance method.** `TsDataSaveManager.Instance.ManualSave()`, not
   the class.
6. **`GetBreedDungeonRecord()` returns a new object every call.** Do not use object
   identity for a save-changed check; the runtime lifecycle counter is the scope.
7. **Do not fake the run record.** The pedestal is enabled by the client wrapper and the
   interactable force-enable, not by writing `tryTimes`/`stdTryTimes`.
8. **Do not grant a character here.** The prep guard waits for #75; #86 never fabricates a
   `BaseActor`.
9. **The story write is fresh-save only.** A progressed save is never rewritten; a restart
   with `normal_try_times == 0` only verifies the already-open state and posts nothing.
10. **The forced `Reward` quests also grant quest-reward crystals.** On the next login,
    `CheckCrystalStatus` grants the `GetFromNpc` crystals whose quest is `Reward` (24, 33 and
    45 in the current chain). Keep the vanilla grant and never emit their unlock locations;
    see [#115](https://github.com/Magelon-png/BBEeArchipelagoMod/issues/115) and
    [`77-mind.md`](77-mind.md). A full 71-quest write adds four more located crystals
    (15/23/34/43), so it must not be used; the safe subset is in
    [Discovery 46 §5.4/§6.2](../discovery/46-complete-tutorial-quests.md#54-checkcrystalstatus-a-ids-from-b).

## Verification

- `dotnet build` Debug/Release: 0 warnings / 0 errors.
- `dotnet test`: 185 passed, 0 failed (14 new bootstrap-policy cases).
- `node --check js/bbee_bootstrap.js` (Node 22 Docker): OK.
- **First runtime pass (2026-11-27, existing 3-DLC room `18976423399140763701`, fresh save slot 7):**
  `save loaded isNew=True slot=7`; `bootstrap state … login=True tutorial=done
  lobby=open guide=1 newbie=True owned=1 modes=[Normal,Master,Expert] lock=[]
  quest8=Reward totalRuns=0 item4001=0 saves=1`, with
  `lastAction=tutorial+lobby skipped lobby modes saved`. No tutorial battle was
  observed. The C# `BootstrapPolicy` call was not reachable in this environment
  (`policyFallback=True`), so the local fail-safe mirror ran, matching #75's finding.
- **Diagnostic fix after that pass:** the pre-login `GuideUtils.GetGuideLockStatus()`
  call read `DB.Quest.QuestData.FinishedList` before the quest model existed and
  recorded a false `bootstrap.diagnostics` error. `lockStatus()` now returns neutral
  defaults until `loginSeen && saveLoaded`; the clean re-run is part of the new-seed
  pass.
- **New-seed runtime pass (2026-11-27, seed `77736814537648744499`, fresh save slot 1):**
  `login ok … seed=77736814537648744499`; `server seed … applied`; namespace
  `Ap/77736814537648744499/` created; `connected … checked=0 missing=345`;
  `save loaded isNew=True slot=1`; `ledger identity created … starting=102501`;
  `bootstrap state … login=True tutorial=done lobby=open guide=1 newbie=True owned=1
  modes=[Normal,Master,Expert] lock=[] quest8=Reward totalRuns=0 item4001=0 saves=1
  policyFallback=True errors=0 lastAction=tutorial+lobby skipped lobby modes saved
  lastError=none`. No `BattleTutorial` appeared. The clean new-seed pass therefore
  confirms the tutorial/lobby/pedestal behavior and the diagnostic fix.
- **Restart duplicate check:** still pending on the new seed (the captured log has one
  save load only). Reload the same save and confirm no tutorial and no second
  quest/dialogue write; the F1 row should show `lobby=open` with `saves=0` (or unchanged).
- Runtime acceptance list above is the remaining checklist for the new seed.

