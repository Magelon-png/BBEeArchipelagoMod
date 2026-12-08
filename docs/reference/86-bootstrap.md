# Tutorial skip, complete guide/quest bootstrap and pedestal (#86 / #173)

> Issues: [#86](https://github.com/Magelon-png/BBEeArchipelagoMod/issues/86) (tutorial
> skip and fully open lobby) and [#173](https://github.com/Magelon-png/BBEeArchipelagoMod/issues/173)
> (complete every PC guide flag and the safe quest subset on a new save).
> Discovery: [`../discovery/04-tutorial-skip.md`](../discovery/04-tutorial-skip.md) §5, §7, §12,
> [`../discovery/19-unlock-game-features.md`](../discovery/19-unlock-game-features.md) §4.7, §5.5, §11,
> [`../discovery/20-difficulty-model.md`](../discovery/20-difficulty-model.md) §12.5,
> [`../discovery/46-complete-tutorial-quests.md`](../discovery/46-complete-tutorial-quests.md).
> Dependencies: [`75-character-firewall.md`](75-character-firewall.md) (starting character),
> `#87` (difficulty/heat state).

A fresh AP save must reach a usable lobby without playing the scripted tutorial or the
story: every PC guide completion flag is marked complete, the safe 35-quest subset is
written directly to `Reward`, dialogues `30000` (plot-fragment switch), `90200` (Ocmic
wake, which reveals the Neo mind-level screen) and `90301` (`BC_01`) are finished, the mode
pedestal is usable
before the first run, and the prep room stays closed until #75 has granted the starting
character. A vanilla save is untouched because every patch is gated by the live `armed`
flag.

## Files

| File | Responsibility |
|---|---|
| `Bootstrap/ApBootstrapPolicy.cs` | Pure decision table (armed, save, login seam, tutorial battle, guide progress, fresh save, owned actor) plus the authoritative 54-key guide plan, the 35-quest write set, the 71-quest audit list and the omitted set. Unit-tested. |
| `Bootstrap/ApBootstrapBridge.cs` | C# wrapper around `bootstrap.arm`, `bootstrap.ensure`, `bootstrap.state` and the snapshot JSON parser. `arm` carries the guide/quest plan. |
| `Bootstrap/ApBootstrapService.cs` | Main-thread pump: pushes the AP plan before login, polls the gameplay diagnostics, runs the post-login ensure pass, and reports the prep-room block. |
| `Runtime/ApJsBridge.cs` | Loads `js/bbee_bootstrap.js` and installs it after `bbee_characters.js` in the same `JsEnv`; exposes `ApJsBridgeResult.BootstrapPolicy`. |
| `js/bbee_bootstrap.js` | The only game-override JS: `GuideManager.GetStatusFromServer` postfix, tutorial skip, the complete guide/quest/dialogue write, `GuideUtils.GetTotalBreedTimes`, pedestal force-enable, prep guard, late `BattleTutorial.SkipTutorial`. |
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
3. Raise `GuideManager.CurProgs["GuideNewbie"]` to `1` and post the **whole** map with one
   `ForceSendStatus()`. A hand-built partial map would replace every other guide entry.

The wrapper is idempotent: a second login, a reconnect, or an already completed save is a
no-op. `stdTryTimes` is never written.

### Complete guide flags and quests

Only for a fresh save (`ModelPlayer.GetBreedDungeonRecord().normal_try_times === 0`) that
was not bootstrapped this save load:

* the **54 PC guide completion keys** from Discovery 46 Appendix B are raised to their
  target values (raise-only) and posted with one `ForceSendStatus()`; the 19 non-PC keys
  and `TeamPvePhaseFiveFinalBossSelectTip` (`progValue = 0`) are excluded. This includes
  `GuideBreed = 4`, so the first-lobby dialogue `10000` no longer plays (owner-accepted);
* the **35-quest safe subset** is written in `MainQuestList` order:
  `1, 2, 3, 4, 5, 6, 61, 7, 8, 9, 10, 11, 12`, the `1001–1012` and `2000–2007` branches and
  `3100, 3101`;
* every missing entry is created with `createQuest(id)`, then `state = Reward` and
  `needFinishPrompt = false`;
* **never** `HandIn`, **never** `Finished`, **never** `FinishAllDialogue`;
* dialogues `30000` (plot-fragment switch), `90200` (Ocmic wake) and `90301` (`BC_01`)
  are unlocked if missing and then marked `finished`;
* `await QuestNetWorkHandler.GetQuests()` runs after the writes (mandatory: the first
  fetch happened before this seam, so the lobby locks would otherwise stay stale);
* `TsDataSaveManager.Instance.ManualSave()` flushes the batch; a write while `_isSaving`
  is retried on the next ensure pass.

Writing the mains in order keeps `ModelQuest.CheckQuestStatus` from force-finishing and
handing in an earlier main quest on the next login (which would grant `Item 4001` and
bypass #75). `Item 4001` is never granted here. Quest 32, the four ICEY chain quests and
the `6001–6011` final quests are intentionally omitted (36 of the 71 PC quests): writing
quest 32 would re-lock plot fragments and show the ending door, the ICEY chain would
unlock `ICEY_PHASE_*`, and the final quests are `PassFinalBoss`-gated. The exact
inventory, side effects and go/no-go analysis are in
[Discovery 46](../discovery/46-complete-tutorial-quests.md). F1 reports
`questOmitted=36` plus the first ids. Quests 10 "Power of Mind Crystal", 11 "Abnormal IO"
and 12 "Unlimited Potential" are the owner's 2026-12-08 additions. Quest 10 stays
`Reward`, but `bbee_mind.js` v5 drops the native `GetFromNpc` grant of crystal 23
"Domination" on the `PlayerInitialize` `AddResource` path, so the bootstrap does not hand
it out for free; the crystal is still purchasable, its location fires on that real
acquisition, and the AP item gates equipping (24/33/45 remain the no-location grants).
Quests 11/12 grant only currency and add no crystal.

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
* guide/quest progress: `guidesDone/guidesTotal` (54), `questsReward/questsTotal` (71),
  `questHist` (`Reward:35,Unlock:…`), `questOmitted`/`questOmittedIds` (36), `crystals`
  (`GetConsciousCrystalCount`), `item4001`, `NewbieTutorial`;
* gameplay facts: `GuideUtils.GetGuideLockStatus()` (`lockParts`, `lockPlotFragment`,
  `lockHeat`), `GetDungeonAvailableMode()`, `heatRecord.currentLevel`, owned actor count,
  `normal_try_times`, `elevator2fRequireTask`, quest 8 state, `GetTotalBreedTimes`,
  active tutorial battle.

`ApBootstrapService` logs the state when it changes and F1/startup print
`bootstrap=…` through `ApDiagnostics`.

## Runtime acceptance

- Fresh AP save, login → no `BattleTutorial`; lobby reached; F1
  `guides=54/54 quests=35/71 questHist=Reward:35,… crystals=0 item4001=0`;
  `tutorialSteps.GuideNewbie = 1`; `customData.NewbieTutorial = "true"`; achievement
  `9101` progressed. The next login grants crystals 24/33/45 (`crystals=3`); the
  quest-grant filter drops crystal 23, so it is bought normally and its location fires
  then.
- Restart → no tutorial, no duplicate guide/quest/dialogue write, no second save. The
  quest states stay `Reward` and the 54 guide keys stay at their targets.
- The lobby mind-level screen next to Neo is visible because plot dialogue 90200 is
  finished (normal-save parity): `battlelobby.js` only skips `BornMachine_NewComing` when
  `Misc.dialogMisc.ocmicWakeDialogId` (= 90200) is finished, and that BLL leaves the Ocmic
  machine (the `capitaldecoration/ocmic` prefab with `SWConsciousInfo`) in its newborn
  state. A progressed AP save with 90200/90301 missing or unfinished is repaired on the
  next login with one save; it does not add dialogue 30000.
- Station/elevator open; run entrance, prep room, hero select and potential selection work;
  `IModeSelect` is interactable; `LockParts=[]`; `Normal`, `Master`, `Expert` are listed.
- `Item 4001` stays 0; only AP-granted characters exist (#75); the unlock button/shop cannot
  unlock anybody.
- No quest cascade (`Finished` demotion/auto-hand-in) and no `4001` reward.
- Quest menu: no claim prompts for the completed set; the next vanilla steps (`10`, `1001`,
  `2001`) may appear as `Unlock`.
- Vanilla save: `armed=False`; no tutorial/lobby/mode/prep change.
- Late install during an active tutorial: `SkipTutorial()` runs; a restart may be needed
  before the lobby story write.

Runtime evidence is filled in after the in-game pass; unit/build checks are listed below.

## Pitfalls

1. **`GetStatusFromServer` must be patched on the prototype and awaited.** An instance
   patch is too late for the first login; not awaiting it lets `enterLobbyAct91Plot` start
   the tutorial before the write.
2. **Never post a partial guide map.** The direct `CurProgs` write is raise-only and is
   followed by `ForceSendStatus()`, which posts the whole map. The old
   `SetAndSendGuideProg` also posts the whole map; both are safe, a hand-built partial map
   is not.
3. **Never `HandIn`.** It grants quest rewards (`4001`/currency). Direct `Reward` is stable;
   `Finished` is re-validated and demoted.
4. **The client quest DB is stale at the seam.** `GetQuests()` must run after the write.
5. **`ManualSave` is an instance method.** `TsDataSaveManager.Instance.ManualSave()`, not
   the class.
6. **`GetBreedDungeonRecord()` returns a new object every call.** Do not use object
   identity for a save-changed check; the runtime lifecycle counter is the scope.
7. **Do not fake the run record.** The pedestal is enabled by the client wrapper and the
   interactable force-enable, not by writing `tryTimes`/`stdTryTimes`.
8. **Do not grant a character here.** The prep guard waits for #75; the bootstrap never
   fabricates a `BaseActor`.
9. **The guide/quest write is fresh-save only.** A progressed save is never rewritten; a
   restart with `normal_try_times == 0` only verifies the already-open state and posts
   nothing.
10. **The forced `Reward` quests would also grant quest-reward crystals.** On the next
    login, `CheckCrystalStatus` grants the `GetFromNpc` crystals whose quest is `Reward`
    (23, 24, 33 and 45 in the current 35-quest set). Crystals 24/33/45 have no AP
    location and stay granted. Crystal 23 **has** a location, so `bbee_mind.js` v5 drops
    its `PlayerInitialize` grant: the quest completes, but the crystal must be bought and
    the location fires on that acquisition. Never emit the no-location crystals' unlock
    locations; see [#115](https://github.com/Magelon-png/BBEeArchipelagoMod/issues/115)
    and [`77-mind.md`](77-mind.md). The full 71-quest write would add crystals 15/34/43
    and still must not be used; the safe subset is in
    [Discovery 46 §5.4/§6.2](../discovery/46-complete-tutorial-quests.md#54-checkcrystalstatus-a-ids-from-b).
11. **A direct `CurProgs` assignment does not fire `DB.GuideProgressChanged`.** The module
    invokes it once after the guide POST so the existing lobby-lock refresh (and the #86
    pedestal force-enable) still runs.

## Verification

- `dotnet build` Debug/Release: 0 warnings / 0 errors.
- `dotnet test` Debug/Release: **495 passed** (new guide/quest plan cases, ledger,
  filler policy and crystal-suppression cases).
- JS harness (`node tools/js-tests/run.js`, Node 22 Docker): **76 passed** (new
  `filler_session`, `bootstrap_plan` and `mind_quest_grant` suites).
- `node --check` all shipped JS modules: OK.
- **#173 in-game pass: pending.** A fresh AP save should log `bootstrap state … guides=54/54
  quests=35/71 questHist=Reward:35,… questOmitted=36 crystals=0 item4001=0`, show no
  tutorial battle, and post nothing on the next login; the next login grants crystals
  24/33/45 (`crystals=3`), while crystal 23 stays unowned until bought. The historical
  #86 passes below remain the evidence for the seam, pedestal and no-cascade behaviour.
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

