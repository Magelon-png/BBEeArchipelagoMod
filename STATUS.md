# STATUS

_Last updated: 2026-11-21 — issue #6 completed (save isolation discovery)_

## Now

**Issue #6 — save isolation: discovery validated → DONE (awaiting issue closure).**

Deliverable: [`docs/discovery/06-save-isolation.md`](docs/discovery/06-save-isolation.md)
— save format/paths, the path choke point, isolation strategy, failure modes and runtime
verification.

The design was validated with a temporary MVP (two Harmony prefixes rewriting the relative
save keys into `Ap/`). The POC was **removed from the code after validation**; the
repository is back to the stub plugin and keeps only the discovery. The game is currently
in vanilla state (plugin not installed).

Both acceptance criteria were verified in-game:

1. **Installed** → save-select showed 10 empty slots; the usual save was not listed; a new
   run wrote `Ap/Save/1`; vanilla files stayed byte-identical.
2. **DLL removed** → the usual save was listed and used again; `Ap/` stayed untouched.

Implementation starts from the checklist in discovery 06 §6 as a separate issue.

## Next

1. Validate the discoveries 02/06, then pick the next discovery issue:
   - #7 — detect when a zone is completed
   - #9 — detect when a run is completed successfully
   Both build on the run lifecycle from discovery 02.
2. Create the save-isolation implementation issue from discovery 06 §6: session sidecar
   (`ap-session.json`), last-known-good copy, per-slot provenance, and a re-check of
   `Ap/Save/Backup` after a normal exit.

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
| Save format / isolation | `docs/discovery/06-save-isolation.md` |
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
