# Normal/Advanced/Extreme availability from the start (issue #87)

> Issue: [#87](https://github.com/Magelon-png/BBEeArchipelagoMod/issues/87).
> Follow-up: [#108](https://github.com/Magelon-png/BBEeArchipelagoMod/issues/108) owns the 2.1.0
> heat-based difficulty lock (max heat, Extreme new-save default, read-only menu).
> Discovery: [`../discovery/20-difficulty-model.md`](../discovery/20-difficulty-model.md)
> §2–§4, §6, §9.2, §12.5; [`../discovery/19-unlock-game-features.md`](../discovery/19-unlock-game-features.md)
> §2.6.
> Dependencies: [`70-runtime-integration.md`](70-runtime-integration.md),
> [`71-save-isolation.md`](71-save-isolation.md), [`86-bootstrap.md`](86-bootstrap.md).

V1 makes the three modes available from the start, unlocks every Expert Mode buff, and
raises the heat-training level to its maximum, so Advanced and Extreme are fully usable.
It does **not** force a heat level, a heat preset, the selected mode or a read-only heat
menu; those are 2.1.0
([#108](https://github.com/Magelon-png/BBEeArchipelagoMod/issues/108)). The world's V1
`difficulty_model` is `normal`; `progressive_entropy` (formerly drafted as `forced_max`) is
reserved for #108/#126 and is rejected in V1.
The first #87 implementation forced the heat state and reproduced the discovery-phase
terminal preset-stuck defect, so that scope was removed.

Expert buffs are unlocked by writing the save's `heatRecord.expertModeUnlock` list and
clearing `IsLock` on both the `DB.Heat.ExpertModeHeatDatas` mirror and the live
`HeatUtil.ExpertModeHeatDatas` copy. The heat-training level is raised by writing
`heatRecord.currentLevel` to the last `HeatLevelConf` row. The native Susanoo/heat purchase
requirements and resource costs are bypassed, but the player's `currentExpertMode`,
`selectMap`, `effectMap`, `CurBattleMode` and every heat selection remain untouched: the
player can choose any unlocked effect, not have a preset forced on.

## Files

| File | Responsibility |
|---|---|
| `Difficulty/ApDifficultyBridge.cs` | C# wrapper around `difficulty.arm`, `difficulty.ensure`, `difficulty.state` and the snapshot parser. |
| `Difficulty/ApDifficultyService.cs` | Main-thread pump: arms the plan before login, polls the mode diagnostics, and runs the post-login ensure pass. |
| `Runtime/ApJsBridge.cs` | Loads `js/bbee_difficulty.js` after `bbee_bootstrap.js` in the same `JsEnv`. |
| `js/bbee_difficulty.js` | The only game-override JS: adds Normal/Advanced/Extreme to `baseInfo.availableMode`, mirrors the list into `DB.Heat.AvailableMode`, unlocks every `ExpertModeConf` buff in `heatRecord.expertModeUnlock` and both `ExpertBuffList` mirrors, and raises `heatRecord.currentLevel` to the last `HeatLevelConf` row. It never changes the selected heat/punish/effect maps, `currentExpertMode` or `CurBattleMode`. |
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

## Expert buff unlock

The native `ExpertModeConf` buffs (the Extreme heat effects) are normally purchased one
by one through `HandleApiExpertModeUnlock`, with a Susanoo/heat requirement and a resource
cost. V1 unlocks them directly:

* the target ids come from the active `HeatUtil.ExpertModeHeatDatas.ExpertBuffList` (or
  the DB mirror) when populated, otherwise from `Xlsx.ExpertModeConf.All`;
* every missing id is appended to `heatRecord.expertModeUnlock` through
  `ModelPlayer.SetExpertUnlockStatus`;
* every matching `ExpertBuffList` item in **both** the active and DB mirrors gets
  `IsLock = false`;
* `IsOpen` and `heatRecord.currentExpertMode` are **not** changed, so the player chooses
  which unlocked effects to enable;
* the save is written only when `expertModeUnlock` actually grew.

The `Gen/Xlsx` namespace resolution was also fixed in this pass: `Gen/Xlsx` exports the
table namespace as `Xlsx`, not at the module root. The old `unwrap` helper returned the
root, so the `ExpertModeConf` table was invisible and `maxPhase` diagnostics stayed 0.

The `HeatMenuBase.InitExpertMode` seam is wrapped as a safety net: it runs the same expert
mirror repair before the heat menu builds its tiles, so an already-loaded active list
cannot render stale `IsLock=true` rows.

## Heat training level

V1 unlocks the training ladder without forcing a heat composition:

* `heatRecord.currentLevel` is raised to `Xlsx.HeatLevelConf.All.length - 1` (the last
  training row) when it is lower;
* `DB.Heat.CurHeatLevel.Value` and the global team `CurHeatLevel` are synced to the same
  level, because `HeatUtil.CurLevel`/`HeatMenuBase.CurHeatLevel` read those mirrors, not
  `heatRecord.currentLevel`;
* `DB.Heat.OnHeatLevelChange` is notified so the heat menu refreshes its stage tree;
* `conditionReachCount`, `modeMaxHeat`, `selectMap`, `effectMap` and the selected heat
  effects are untouched;
* the higher `HeatConf.unlockLevel` rows and `HeatEffectConf.sanMin` effects become
  selectable, and the player chooses the desired heat in the vanilla menu.

This is progression unlock only, not a heat preset: #108 owns the progressive-entropy
default and the read-only menu.

## What is deliberately not done

- `heatRecord.currentLevel` is raised, but `selectMap`, `effectMap`, `currentExpertMode`,
  `conditionReachCount` and `modeMaxHeat` are never written by **this** availability pass:
  no punish/effect selection, no enabled Expert buff, no training progress or best-heat
  record is forced. A `progressive_entropy` seed's preset is a separate, gated 2.1.0 pass
  ([`108-progressive-entropy.md`](108-progressive-entropy.md)).
- `CurBattleMode` is never reset by this pass: the player's saved mode is kept. The
  `progressive_entropy` mode decision (keep the saved mode, seed Extreme only on a new
  save) is a separate pass ([`108-progressive-entropy.md`](108-progressive-entropy.md),
  #158).
- `HeatMenu`, `HeatNetWorkHandler`, `SaveCurHeat`, `SaveCurExpertHeat` and
  `SwitchBattleModeStatus` are not patched beyond the `InitExpertMode` unlock safety net.
- The vanilla heat menu remains editable; a saved heat selection from a previous build
  is the player's state, not something this module rewrites.

The 2.1.0/2.2.0/3.0.0 releases
([#108](https://github.com/Magelon-png/BBEeArchipelagoMod/issues/108),
[#126](https://github.com/Magelon-png/BBEeArchipelagoMod/issues/126)) add the
`progressive_entropy` model on top of this availability contract: the shared **Heat
Regulator** floor for both Advanced and Extreme (100 at 0 copies, 90, 80, … 0 at 10),
Extreme as the **new-save** default (an existing save keeps its saved unlocked mode since
3.2.3, [#158](https://github.com/Magelon-png/BBEeArchipelagoMod/issues/158)), and the
read-only/guarded menu. 3.0.0's optional
`difficulty_unlocks` mode ladder starts on Extreme and adds Advanced/Normal only when
their items arrive; with the option off (default) this whole section is unchanged. See
[`108-progressive-entropy.md`](108-progressive-entropy.md). The V1 acceptance below still
describes the 2.0.0 behaviour, which a `normal` seed keeps.

## Diagnostics

`difficulty.state` returns:

* module state: `armed`, `patched` (`login`), `loginSeen`, `applied`, `busy`,
  `savePending`, plan/session;
* the mode lists: `availableModes` (model), `dbAvailableModes`, `missingModel`,
  `missingDb`;
* read-only diagnostics: `mode`, `maxPhase`, `heatLevel`/`heatLevelUi`/`heatLevelMax`;
* expert diagnostics: `expertUnlocked`, `expertTotal`, `expertLocked`;
* mode-ladder diagnostics: `modeLadder`, `advancedUnlocked`, `normalUnlocked`,
  `regulators`, `floorTarget`;
* counters: `modesAdded`, `dbModesAdded`, `expertAdded`, `expertUiChanged`,
  `heatLevelAdded`, `applies`, `saves`, `errors`.

F1/startup print `difficulty=…` through `ApDiagnostics`.

## Acceptance checklist

- Fresh/existing AP save login: `GetDungeonAvailableMode()` and
  `DB.Heat.AvailableMode` both contain Normal, Advanced and Extreme.
- The pedestal `HeatChooseDifficulty` shows all three modes unlocked.
- Every `ExpertModeConf` id is in `heatRecord.expertModeUnlock`, and every
  `ExpertBuffList` item in both the active and DB mirrors has `IsLock=false`; the player
  can toggle the buffs.
- `heatRecord.currentLevel` equals the last `HeatLevelConf` row, and
  `DB.Heat.CurHeatLevel`/the global `CurHeatLevel` match it, so the training stages and
  the higher `HeatConf`/`HeatEffectConf` rows are selectable.
- `heatRecord.currentLevel` is the only heat progression write; `selectMap`, `effectMap`,
  `currentExpertMode`, `CurBattleMode` and the heat selections are unchanged.
- Normal, Advanced and Extreme runs reach their expected `maxPhase` (4/5/6) using the
  save's own heat selection.
- A vanilla save (`armed=False`) is untouched.
- No heat-preset/mode write is performed by this module (F1 `mode=` is read-only); the
  training level and `expertModeUnlock` are the only save writes.

## Verification

- `dotnet build` Debug/Release: 0 warnings / 0 errors.
- `dotnet test`: **298 passed, 0 failed** (includes the #83/UI/probe tests; the difficulty
  module is covered by the JS harness).
- `node --check js/bbee_difficulty.js` (Node 22 Docker): OK.
- A Node mock harness validated that login adds `[1,2,4]` to both the model and DB,
  unlocks all `ExpertModeConf` ids, clears every active/DB `ExpertBuffList` `IsLock`,
  raises the training level from 0 to the maximum, syncs the DB `CurHeatLevel` mirror,
  notifies `OnHeatLevelChange`, leaves `IsOpen`, `currentExpertMode`, the heat selections
  and `CurBattleMode` unchanged, is idempotent on a second pass, repairs a repopulated
  locked DB list without saving, and performs no `SetDungeonMode` /
  `SetHeatLevelAndEffectRecord` call.
- World tests: **148 passed** on the available AP 0.6.7-78 checkout; AP 0.6.8 remains the
  pinned target. The 6-config `normal` generation matrix is 18/18 with zero
  unreachable locations.
- In-game runtime acceptance: pending for the Expert-buff/training-level unlock.

## Pitfalls

1. **The pedestal reads the DB, not the model.** Updating only
   `baseInfo.availableMode` leaves the chooser locked.
2. **Do not force a heat preset or mode in this pass.** That is the gated 2.1.0
   `progressive_entropy` pass; doing it unconditionally here is what caused the terminal
   preset-stuck regression.
3. **Only `expertModeUnlock`, `currentLevel` and `IsLock` may be written.** Do not rewrite
   `currentExpertMode`, `selectMap`, `effectMap`, `conditionReachCount`, `modeMaxHeat` or
   the selected heat effects: those are the player's saved choices.
4. **The live HeatMenu list is not the DB mirror.** `HeatUtil.ExpertModeHeatDatas` can
   return the global/team heat data; both copies must lose `IsLock`, and
   `HeatMenuBase.InitExpertMode` re-runs the repair before the tiles are built.
5. **The `Gen/Xlsx` namespace is `Xlsx`.** The module-root tables are undefined; use
   `module.Xlsx` (the old `unwrap` returned the root and hid `ExpertModeConf`/`HeatLevelConf`).
6. **The HeatMenu reads `DB.Heat.CurHeatLevel`, not `heatRecord.currentLevel`.** Setting
   only the save field leaves the stage tree locked while F1 reports the new level; sync
   the DB/global mirror too.
7. **Late install.** The login seam must be observed; a save loaded before the module
   installed waits for the next login. The C# ensure pass covers a client that connects
   after the save loaded.
