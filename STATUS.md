# STATUS

_Last updated: 2026-11-22 — issue #4 completed (tutorial discovery)_

## Now

**Issue #4 — tutorial handling: DONE (discovery).**

Deliverable: [`docs/discovery/04-tutorial-skip.md`](docs/discovery/04-tutorial-skip.md)
— flags, storage, login gate, supported skip paths, compensations.

Key results (verified with a read-only in-game probe on an existing save and a write POC
on a brand-new save):

1. **The tutorial is the first entry of the guide system, not a mode.** The flag is
   `ModelTutorial.tutorialSteps["GuideNewbie"] = 1` in the slot save; the guide row is
   `GuideOpen` id `BreedNewbie` (`progIndex = GuideNewbie`, `progValue = 1`).
2. **`Login.enterLobbyAct91Plot` is the only PC trigger.** It runs after
   `await GuideManager.GetStatusFromServer()` and after the save is loaded, so patching
   `GuideManager.prototype.GetStatusFromServer` is the safe seam.
3. **The vanilla skip is `BattleTutorial.SkipTutorial()`**: set `GuideNewbie=1`,
   `NewbieTutorial=true`, and `TaskUtil.CheckTask(All, FinishNewbieTutorial, 1)`.
4. **Only one compensation is real**: achievement `9101` (`FinishNewbieTutorial`). There
   is no `TaskConf` row, `GuideOpenRewardConf` is empty, and `NewbieTutorial` has no
   reader in this build.
5. **Never post a partial progress map**: `ModelTutorial.FinishSteps` **replaces**
   `tutorialSteps`, so use `SetAndSendGuideProg` (which posts all `CurProgs`).
6. **The first Normal run still uses the newbie dungeon `1000`** while `stdTryTimes < 1`
   — same as vanilla. Do not fake `stdTryTimes`.
7. **The skip was validated end-to-end on a new save** (throwaway POC): `before=0 →
   after=1`, `tutorialSteps.GuideNewbie=1`, `CurProgs.GuideNewbie=1`, the tutorial battle
   was never created, user confirmed the lobby was reached. POC removed.

The read-only probe and the POC were both removed; `BepInEx/plugins` is clean again.

## Done recently

- **#7 — zone completion** (closed via PR #25): [`docs/discovery/07-zone-completion.md`](docs/discovery/07-zone-completion.md)
  — zone = run phase, completion on `curPhaseInfo.finished`, 6 depth zones per character.
- **#6 — save isolation** (discovery + MVP): [`docs/discovery/06-save-isolation.md`](docs/discovery/06-save-isolation.md)
- **#2 — Breed mode detection** (discovery): [`docs/discovery/02-breed-mode-detection.md`](docs/discovery/02-breed-mode-detection.md)

## Next

1. Validate the discoveries 02/04/06/07, then pick the next discovery issue:
   - #9 — detect when a run is completed successfully
   - #8 — detect when a boss is defeated
   Both build on the run/phase lifecycle from discoveries 02 and 07.
2. Create the zone-location implementation issue from discovery 07 §13: JS wrappers,
   baseline/adopt, poll fallback, AP-state dedupe (6 zones per character, depth 1–6).
3. Create the tutorial-skip implementation issue from discovery 04 §12: postfix on
   `GuideManager.GetStatusFromServer`, mirror `BattleTutorial.SkipTutorial`, grant
   achievement 9101.

## Later

- Character / potential application (#3, #11)
- Victory condition (#10), DeathLink (#12), traps (#13), in-game UI (#14)
- Hibiki default unlock (#5)
- Save-isolation implementation from discovery 06 §6

## Fast context retrieval

| What | Where |
|---|---|
| Machine-specific paths | `CONFIG.md` (**never commit**) |
| Project memory / decisions | `SESSION LOG.md` |
| V1 scope | `docs/V1 milestones.md` |
| Breed mode discovery | `docs/discovery/02-breed-mode-detection.md` |
| Tutorial flags / skip | `docs/discovery/04-tutorial-skip.md` |
| Save format / isolation | `docs/discovery/06-save-isolation.md` |
| Zone completion / phases | `docs/discovery/07-zone-completion.md` |
| Game IL2CPP assemblies | `dlls/` (151 dummies, metadata only, no method bodies) |
| Decrypted game JS | `<game>/BepInEx/config/BBEntropyEffectMinimalRepro/js_dump/` (1,034 modules) |
| Reference material | external `BBEntropyEffectPlugin` checkout — local path in `CONFIG.md` |

### Key technical facts (short version)

- Engine: Unity IL2CPP + Puerts/V8. Game logic is **JavaScript**, not C#.
- The JS is NOAH-encrypted; it can only be read through the game's own
  `Js.RuntimeLoader.ReadFile`, hence the `js_dump` folder.
- The C# assemblies in `dlls/` are Il2CppInterop dummies: full type/member/enum
  metadata, no method bodies. They are enough to find types and hook targets, **not**
  behaviour.
- `BattleJsClass` (`GamePlay.BattleContextBase`) is the game's own string enum of
  battle modes and is the cheapest reliable mode signal.
- Puerts may run several environments (`JsEnv.jsEnvs`). In the verification sessions
  only one of them exposed the game modules, so a JS probe must iterate all of them.
- Save slot files have **no version field**; a corrupt/missing slot is treated as a new
  save by `ServerModel.Load` after `ArchiveStrategy.ValidateArchive` had its chance to
  restore a backup.
- A Breed run is a sequence of phases ("depth levels"); `phaseIndex` is the depth id and
  `phase.finished` is the zone signal. Older phase objects are scrubbed when the next
  phase opens.
- `BattleBreedRunUtil` is a **named export** (`exports.BattleBreedRunUtil`), not a
  default export; a JS wrapper that resolves `.default` silently does nothing.
