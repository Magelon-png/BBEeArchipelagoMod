# STATUS

_Last updated: 2026-11-21 — issue #2 completed (Breed mode detection)_

## Now

**Issue #2 — Discovery: detect when the player enters Breed mode → DONE.**

Deliverable: [`docs/discovery/02-breed-mode-detection.md`](docs/discovery/02-breed-mode-detection.md)

- Answer: gate on `GamePlay.BattleContextBase.BattleJsClass ==
  "GamePlay/Battle/BattleBreed"`, observed via a Harmony postfix on
  `SceneFight.CreateBattleBase(BattleContextBase)`; clear on `SceneFight.Exit` /
  `SceneFight.OnDestroy`.
- Run scope (wider than battle scope) comes from the JS singleton
  `BattleBreedRun.SilentInstance`.
- Verified in-game for: main menu, fresh run, quit to lobby, restore from save.
  Team/Co-op Breed were not runtime-verified (not unlocked) — static evidence only.
- Awaiting user validation before the GitHub issue is closed (no git/GitHub actions
  were taken, by request).

## Next

1. Validate discovery 02, then pick the next discovery issue. The best follow-ups:
   - #6 — separate Archipelago saves from normal saves
   - #7 — detect when a zone is completed
   - #9 — detect when a run is completed successfully
   All three build directly on the run lifecycle described in discovery 02.

## Later

- Character / potential item application (#3, #11)
- Boss detection (#8), victory condition (#10)
- DeathLink (#12), traps (#13), in-game UI (#14)
- Tutorial handling (#4), Hibiki default unlock (#5)

## Fast context retrieval

| What | Where |
|---|---|
| Machine-specific paths | `CONFIG.md` (**never commit**) |
| Project memory / decisions | `SESSION LOG.md` |
| V1 scope | `docs/V1 milestones.md` |
| Breed mode discovery | `docs/discovery/02-breed-mode-detection.md` |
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
- Puerts may run several environments (`JsEnv.jsEnvs`). In the verification session
  only one of them exposed the game modules, so a JS probe must iterate all of them.
