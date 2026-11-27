# Normal/Advanced/Extreme availability from the start (issue #87)

> Issue: [#87](https://github.com/Magelon-png/BBEeArchipelagoMod/issues/87).
> Follow-up: [#108](https://github.com/Magelon-png/BBEeArchipelagoMod/issues/108) owns the V1.1
> heat-based difficulty lock (max heat, Extreme default, read-only menu).
> Discovery: [`../discovery/20-difficulty-model.md`](../discovery/20-difficulty-model.md)
> §2–§4, §6, §9.2, §12.5; [`../discovery/19-unlock-game-features.md`](../discovery/19-unlock-game-features.md)
> §2.6.
> Dependencies: [`70-runtime-integration.md`](70-runtime-integration.md),
> [`71-save-isolation.md`](71-save-isolation.md), [`86-bootstrap.md`](86-bootstrap.md).

V1 only makes the three modes available from the start. It does **not** force a heat
level, a heat preset, the selected mode or a read-only heat menu; those are V1.1
([#108](https://github.com/Magelon-png/BBEeArchipelagoMod/issues/108)). The world's V1
`difficulty_model` is `normal`; `forced_max` is reserved for #108 and is rejected in V1.
The first #87 implementation forced the heat state and reproduced the discovery-phase
terminal preset-stuck defect, so that scope was removed.

## Files

| File | Responsibility |
|---|---|
| `Difficulty/ApDifficultyBridge.cs` | C# wrapper around `difficulty.arm`, `difficulty.ensure`, `difficulty.state` and the snapshot parser. |
| `Difficulty/ApDifficultyService.cs` | Main-thread pump: arms the plan before login, polls the mode diagnostics, and runs the post-login ensure pass. |
| `Runtime/ApJsBridge.cs` | Loads `js/bbee_difficulty.js` after `bbee_bootstrap.js` in the same `JsEnv`. |
| `js/bbee_difficulty.js` | The only game-override JS: adds Normal/Advanced/Extreme to `baseInfo.availableMode` and mirrors the list into `DB.Heat.AvailableMode`. It never touches heat, the selected mode or the heat menu. |
| `Runtime/ApRuntimeHost.cs` / `Runtime/ApDiagnostics.cs` | Register/tick the service; F1/startup `difficulty=…` summary. |

## Why both lists are needed

`ModelPlayer.InitDungeonMode` adds Normal, Advanced and Extreme to
`baseInfo.availableMode` from the save gates, but the pedestal and
`HeatChooseDifficulty` read `DB.Heat.AvailableMode`, which comes from the server's
`GetBattleModeStatus` response. Adding the modes only to the model leaves the chooser
locked, so the module updates both:

* `ModelPlayer.AddDungeonAvailableMode(mode)` for each missing mode (idempotent; the
  model method also runs the game's `UnlockP0Mode` task check, as #86 already does);
* `DB.Heat.AvailableMode.Value` is the union of the current DB list and the three modes.

The module is a postfix on `GuideManager.GetStatusFromServer` (after the #86 wrapper) and
is also re-run by the C# ensure pass. `ManualSave` is called only when the model or DB
list actually changed; a save refused by `_isSaving` is retried by the ensure pass.

## What is deliberately not done

- `heatRecord` is never written: no training level, punish level, effect or Expert buff
  changes.
- `CurBattleMode` is never reset: the player's saved mode is kept.
- `HeatMenu`, `HeatNetWorkHandler`, `SaveCurHeat`, `SaveCurExpertHeat` and
  `SwitchBattleModeStatus` are not patched.
- The vanilla heat menu remains editable; a saved heat selection from a previous build
  is the player's state, not something this module rewrites.

The V1.1 issue owns the heat training level, the Advanced 50 budget, the Extreme live
preset (97 in the current build while the cap is 100; never assert 100), the Extreme
default and the read-only/guarded menu.

## Diagnostics

`difficulty.state` returns:

* module state: `armed`, `patched` (`login`), `loginSeen`, `applied`, `busy`,
  `savePending`, plan/session;
* the mode lists: `availableModes` (model), `dbAvailableModes`, `missingModel`,
  `missingDb`;
* read-only diagnostics: `mode`, `maxPhase`, `heatLevel`;
* counters: `modesAdded`, `dbModesAdded`, `applies`, `saves`, `errors`.

F1/startup print `difficulty=…` through `ApDiagnostics`.

## Acceptance checklist

- Fresh/existing AP save login: `GetDungeonAvailableMode()` and
  `DB.Heat.AvailableMode` both contain Normal, Advanced and Extreme.
- The pedestal `HeatChooseDifficulty` shows all three modes unlocked.
- Normal, Advanced and Extreme runs reach their expected `maxPhase` (4/5/6) using the
  save's own heat selection.
- A vanilla save (`armed=False`) is untouched.
- No heat/mode write is performed by this module (F1 `heat=`/`mode=` are read-only
  observations).

## Verification

- `dotnet build` Debug/Release: 0 warnings / 0 errors.
- `dotnet test`: **187 passed, 0 failed** (the retired `native_heat` and reserved
  `forced_max` rejections are covered; the heat-policy tests moved to #108 with the heat
  implementation).
- `node --check js/bbee_difficulty.js` (Node 22 Docker): OK.
- A Node mock harness validated that login adds `[1,2,4]` to both the model and DB,
  leaves `heatRecord.currentLevel`, `CurBattleMode` and `DB.Heat` unchanged, and performs
  no `SetDungeonMode` / `SetHeatLevelAndEffectRecord` call.
- World tests: **148 passed** on the available AP 0.6.7-78 checkout; AP 0.6.8 remains the
  pinned target. The 6-config `normal` generation matrix is 18/18 with zero
  unreachable locations.
- In-game runtime acceptance is pending.

## Pitfalls

1. **The pedestal reads the DB, not the model.** Updating only
   `baseInfo.availableMode` leaves the chooser locked.
2. **Do not force the mode or heat here.** That is #108; doing it in V1 is what caused the
   terminal preset-stuck regression.
3. **Do not rewrite a save's existing heat selection.** The mode-only module must leave
   `heatRecord` alone, including values persisted by the earlier test build. Recovery from
   that build: the vanilla heat menu is editable again; use Reset/Save (or a cold backup)
   to restore the desired heat. A restart clears a stuck menu UI state.
4. **Late install.** The login seam must be observed; a save loaded before the module
   installed waits for the next login. The C# ensure pass covers a client that connects
   after the save loaded.
