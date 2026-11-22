# STATUS

_Last updated: 2026-11-22 — issue #7 completed (zone-completion discovery)_

## Now

**Issue #7 — zone completion: discovery done (awaiting issue closure).**

Deliverable: [`docs/discovery/07-zone-completion.md`](docs/discovery/07-zone-completion.md)
— zone definition, completion lifecycle, stable ids, idempotency, runtime verification.

Verified in two in-game sessions (Mai Natsume, Master dungeon `1002`):

1. **Zone = run phase ("depth level").** Completion is
   `BattleBreedRunBase.SilentInstance.curPhaseInfo.finished`.
2. **The flag flips on the reward pick, not on the last-room kill.** The boss room ends
   `roomFinished=true, roomRewarded=false` while `finished=false`; it flips only after
   `RequestSelectBlessReward`. `RequestFinishStageData` alone never reports the
   completion of a reward-gated depth.
3. **The next phase scrubs the previous phase object** (`phaseIndex/theme/finished =
   null`), so detection must happen at completion time.
4. **No per-zone persistence exists.** `STBreedDungeonRecord` only stores per-dungeon and
   per-actor aggregates; the mod must persist the AP check itself.
5. **Zone count corrected to 6 per character.** `maxPhase` = 4 (Normal), 5 (Master), 6
   (Expert) for PC single dungeons; the union is 6 depth zones (`zone_1`…`zone_6`).
   `docs/V1 milestones.md` and discovery 07 §7.3 were corrected (the earlier "10 zones"
   came from a pre-discovery guess). Zones 5/6 are gated by Master/Expert.

The throwaway probe was removed and the game is back to a clean `BepInEx/plugins`.

## Next

1. Validate the discoveries 02/06/07, then pick the next discovery issue:
   - #9 — detect when a run is completed successfully
   - #8 — detect when a boss is defeated
   Both build on the run/phase lifecycle from discoveries 02 and 07.
2. Create the zone-location implementation issue from discovery 07 §13: JS wrappers,
   baseline/adopt, poll fallback, AP-state dedupe (6 zones per character, depth 1–6).

## Later

- Character / potential application (#3, #11)
- Victory condition (#10), DeathLink (#12), traps (#13), in-game UI (#14)
- Tutorial handling (#4), Hibiki default unlock (#5)
- Save-isolation implementation from discovery 06 §6

## Fast context retrieval

| What | Where |
|---|---|
| Machine-specific paths | `CONFIG.md` (**never commit**) |
| Project memory / decisions | `SESSION LOG.md` |
| V1 scope | `docs/V1 milestones.md` |
| Breed mode discovery | `docs/discovery/02-breed-mode-detection.md` |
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
