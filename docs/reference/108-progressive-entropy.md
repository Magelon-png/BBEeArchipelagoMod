# Progressive Entropy runtime (#108)

> Issue: [#108](https://github.com/Magelon-png/BBEeArchipelagoMod/issues/108) (mod,
> 2.1.0). World value: [#126](https://github.com/Magelon-png/BBEeArchipelagoMod/issues/126).
> Sibling: [difficulty model](57-difficulty-model.md),
> [Normal/Advanced/Extreme availability](87-difficulty-lock.md),
> [discovery 20 §2–§4, §6, §7, §9.2, §12.5](../discovery/20-difficulty-model.md),
> [versioning](versioning.md).

## 1. What it does

A seed whose `slot_data.options.difficulty_model` is `progressive_entropy` tells the mod
to apply the progressive Entropy setup. A `normal` seed is untouched and keeps the 2.0.0
behaviour; since #170 it also places **0** regulator copies (the item only affects the
progressive Entropy floor).
behaviour (all three modes available, the player's saved mode and an editable heat menu).

For a `progressive_entropy` seed, at login/new save:

- the 2.0.0 readiness pass still runs: Normal, Advanced and Extreme are available, every
  Expert buff is unlocked and the heat-training level is raised to its maximum, unless
  `difficulty_unlocks` is on, in which case only Extreme starts available (see §12);
- **Both Advanced and Extreme** share the **Progressive Entropy Reduction floor**:
  `max(0, starting_minimum_entropy − step × copies)`. The seed options set the starting
  minimum (0..100, default 100) and the per-copy step (10 default or 5); the world places
  `ceil(starting / step)` copies. The preset starts every option at `maxLevel` and
  reduces the later rows to the floor; the player may choose a composition above the
  floor up to the 100 cap. The item is **progression** (owner decision 2026-12-01) and never gates a location;
- **The last saved unlocked mode is kept** on an existing save (**Normal**, **Advanced**
  or **Extreme**) with its own Entropy composition; Extreme is selected only for a
  brand-new save or when the saved mode is invalid or locked by the mode ladder;
- the preset is a **floor**: the player can redistribute options, but saving the native
  Entropy menu below the floor is refused;
- a run already in progress keeps the Entropy and mode it started with; a regulator or
  preset change applies to the next run;
- heat rewards that would grant Item 4001/4091/4092 are dropped at the source, on top of
  the #75 `AddResource` firewall.

No difficulty item, region edge or world rule changes: the value is a client switch.

## 2. Files

| File | Responsibility |
|---|---|
| `js/bbee_difficulty.js` (`@version 5`) | The only game-override JS. Owns the preset composition, the login/new-save preset apply, the local `DB.Heat` rehydrate, the mode *apply* (the C# policy decides), the menu/model/save guards and the heat-reward audit. A `normal` seed skips the forced path. |
| `Difficulty/ApDifficultyModePolicy.cs` | Pure seed-or-restore decision (#158): new save → Extreme, otherwise keep the persisted unlocked mode, else fall back to Extreme. Unit-tested; pushed with `difficulty.ensure`. |
| `Difficulty/ApDifficultyBridge.cs` | Sends the model in the plan (`difficulty.arm`) and parses the preset/guard counters in `difficulty.ensure`/`difficulty.state`. |
| `Difficulty/ApDifficultyService.cs` | Builds the plan from the validated `slot_data` (`ApSlotData.Options.DifficultyModel`) and the ledger `heatRegulators`, caches the last model per seed for an offline pedestal, computes the #158 mode decision and runs the 1 Hz ensure pass. |
| `Items/ApItemKey.cs`, `Items/ApItemLedger.cs`, `Items/ApHeatRegulatorItemHandler.cs` | Parse `bbee_item_heat_regulator`, store the 0..10 `heatRegulators` count, and validate each copy. |
| `ApClient/ApSlotData.cs` | `DifficultyModelValues` accepts `normal` and `progressive_entropy`; `IsProgressiveEntropy`; optional `difficulty_unlocks` → `IsModeLadder`; the catalog includes the regulator and the two mode items. |
| `Runtime/ApDiagnostics.cs` | Prints the `difficulty=` row, including model/forced, regulators/floor, preset and selected sums, cap, menu/run state and guard counters. |

## 3. Why the menu stays editable

`HeatMenu.InitHeatMenuReadonlyManual` is a supported read-only path, but it binds only the
back button and hides the detail/adjust action (discovery 20 §12.5 finding 3). The
validated POC therefore uses the **native editable** `HeatMenu.InitHeat` and enforces the
floor in the save path and the model write. This is what lets the player redistribute the
composition, which is an explicit owner requirement (the preset is a floor, not a
ceiling). "Read-only/locked" in the issue means "cannot save below the preset or with a
locked mode", not "the widgets are unbound".

## 4. Preset composition

The preset is computed from the live tables, never from a hard-coded row list:

```text
rows = HeatConf.All where mode == target and unlockLevel <= currentLevel
start every row at row.maxLevel
total = sum(HeatPunishConf.Get(id, level, mode).san)
floor = max(0, startingMinimumEntropy − entropyStep × regulators)
target = min(floor, maxTotal)                     // both Advanced and Extreme
choose per-row levels so the total is exactly target when possible
  (closest <= target otherwise), preferring to reduce the later rows
effects[id] = (HeatEffectConf.sanMin <= finalTotal)   // the game's own default
```

- **Advanced and Extreme both** use the same regulator floor. With the default
  100/10, 0 copies is **100**, 1 copy 90, … 10 copies 0; with 100/5 it is 95 at 1 copy
  and 0 at 20; with a 50 starting minimum it is 50 at 0 copies. The all-max selection
  is 132, so the preset is reduced to the floor.
- The reduction is a deterministic tail-first search: the later `HeatConf.sort` rows are
  lowered first, and the earlier combat rows stay at max. The exact sum is read from
  `HeatPunishConf.san`; it is not hard-coded.
- A saved selection **below** the floor or **above** the 100 cap is replaced by the
  preset; a selection at or above the floor up to the cap is preserved and can be
  redistributed.
- The composition is deterministic for the same table, training level and regulator
  count.

The write uses `ModelPlayer.SetHeatLevelAndEffectRecord` (it validates `unlockLevel`,
`maxLevel`, the `HeatPunishConf` rows and `HeatEffectConf.sanMin`). `currentLevel` is
raised before the composition.

## 5. Apply, rehydrate and default mode

`applyModes` runs the 2.0.0 pass, then `applyForced`:

1. compute the Advanced and Extreme presets;
2. resolve the mode **once per session/plan** (`sessionKey|model`) from the C# decision
   (`ApDifficultyModePolicy`): a new save, an invalid/Easy value or a mode locked by the
   ladder selects Extreme; otherwise the persisted `GetDungeonMode()` (or the
   `DB.Heat.CurBattleMode` mirror when the player model is not readable) is kept. An
   unknown load state (late install) keeps a valid saved mode. The JS
   writes `ModelPlayer.SetDungeonMode(mode)` and `DB.Heat.CurBattleMode.Value = mode`
   only when they differ. It is not a per-tick override; a player choice made after that
   login is preserved;
3. if a dungeon is active or the heat menu is open, stop (no write, no rehydrate);
4. for each mode, if the model total is below its preset, write the preset;
5. rehydrate `DB.Heat.MasterModeHeatDatas` / `DB.Heat.ExpertModeHeatDatas` **locally**
   from the model maps (in place when the DB object exists, otherwise rebuild it with
   `HeatNetWorkHandler.UpdateHeatDebuffAndBuff`). The native `HeatMenu` reads these
   objects; leaving them stale is what made a loaded preset look unsaved in the POC.

The C# plan only sets `allowForced` while `GameGate.IsSafeForApState` is true (the AP
namespace is Ready, a save is loaded, the JS runtime is healthy). A foreign/blocked
namespace, or a client still waiting for the save, does not force anything; the ensure
pass applies once the namespace is safe. This keeps the forced write behind the same
fail-closed gate as the ledger.

On an **existing** `progressive_entropy` save the forced path additionally waits for
`ApItemApplier.LedgerLoaded` (#185). The plan is built before the ledger read, so the
null-ledger regulator count is **0**; forcing then would evaluate the 0-regulator floor
and replace a valid composition with the wrong preset. A new save bypasses the wait (it
has no composition to preserve). The plan signature includes `allowForced` and the
regulator count, so the JS side re-arms as soon as the ledger is read. A rate-limited
`[Difficulty] waiting for the item ledger ...` line explains the hold in the log.

No `SaveCurHeat`/`SaveCurExpertHeat` request is posted by this path: the game's own
`InitHeat` already posted its login save, and the mod only updates the model/DB and calls
one `ManualSave` when the batch changed. This is the "no second save at login" rule.

## 6. Guards

| Seam | Behaviour |
|---|---|
| `HeatMenu.OnBackClick` | Save-and-exit validates the **viewed** mode. A locked/unavailable mode keeps the menu open with the native `ModeLocked_<mode>` message; a total below the preset keeps it open with `Minimum Entropy required: X (current Y)`. A valid composition closes and persists in the viewed mode (`SwitchBattleModeStatus` sets the final mode). |
| `ModelPlayer.SetHeatLevelAndEffectRecord` | Backstop for an external or login write below the floor: the record is replaced by the preset before the original call. This covers the game's `SaveCurHeat`/`SaveCurExpertHeat` path (their local handler calls this method) and any other caller. |
| `HeatNetWorkHandler.SwitchBattleModeStatus` | Backstop that refuses a mode that is not in `DB.Heat.AvailableMode`. All three modes are available in 2.1.0, so it only fires if a future lock removes one. |
| `ModelExploreDungeon.checkHeatReward` | Drops a reward whose `EResourceType.Item` id is 4001/4091/4092 and counts it. The `AddResource` firewall remains authoritative. |

`normal` seeds install the same seams but every guard returns immediately while
`state.forced` is false.

## 7. Why the preset-stuck defect cannot come back

The first #87 implementation forced the state on every tick, replaced the pedestal with
the read-only menu and reset `DB.Heat.CurBattleMode` from an `applyAll`-style wrapper. On
the real terminal that left the menu unable to switch modes, reload or reset. The 2.1.0
implementation differs deliberately:

- the apply is a login/new-save pass plus an ensure fallback, not a per-tick write;
- a valid composition at or above the floor is **preserved** (no re-write);
- an existing progressive save never forces before the item ledger supplies the regulator
  count, so a valid composition cannot be replaced by the 0-regulator preset during login
  (#185);
- while the menu is open or a run is active nothing is written or rehydrated;
- the mode decision is applied once per session/plan (keep the saved unlocked mode, or
  seed Extreme for a new/invalid/locked save) and is never re-applied after a pedestal
  choice;
- the menu is the editable native surface, so `SwitchMode`, `Reset`, save and reload all
  use the vanilla code paths;
- `DB.Heat` is rehydrated from the model after the apply, so the menu shows the saved
  preset instead of a stale one.

## 8. Diagnostics

`difficulty.state`/F1 adds:

```text
model=<normal|progressive_entropy> forced=<bool> allowForced=<bool>
preset=master:<n>/expert:<n> selected=master:<n>/expert:<n> cap=<n>
menu=<bool> run=<bool> modeSeeded=<bool> skip=<run-active|menu-open|none>
savedMode=<id> dbMode=<id> unlocked=[<ids>] extreme=<id>
modeChoice=<id> modeSource=<saved|new-save|fallback|none>
presets=<count> reapplied=<count> blocked=<menu>/<mode> heatRewardsDropped=<count>
```

The existing `mode/maxPhase/heat/uiHeat/expert/...` fields remain. While an existing
progressive save waits for the ledger, F1 shows `allowForced=False regulators=0` and the
rate-limited `[Difficulty] waiting for the item ledger before the progressive Entropy
preset` line appears once per 30 s. The probe is diagnostics-only and is compiled out of
Release (#122).

## 9. Acceptance checklist

- A `normal` seed: no preset write, no mode write, the saved mode and the editable menu
  preserve the 2.0.0 behaviour.
- A fresh `progressive_entropy` AP save login: `heatRecord.currentLevel == MaxLevel`,
  all three modes available, `CurBattleMode == Extreme`, `modeChoice=Extreme`,
  `modeSource=new-save`, `DB.Heat` shows the preset, the preset batch is saved once, and
  no second `SaveCurHeat` request is posted.
- An existing `progressive_entropy` save whose stored mode is Advanced or Normal (and
  unlocked) keeps that mode and its own composition after a quit/relaunch/reconnect;
  F1 reports `modeSeeded=True modeSource=saved modeChoice=<id>` and no Extreme write is
  performed.
- An existing progressive save with a composition above the floor survives an unclean
  quit (`Alt+F4`) mid-run: the first `difficulty armed plan` shows
  `allowForced=False regulators=0`, then the forced pass uses the real regulator count;
  no `progressive Entropy preset written` with the 0-regulator floor appears before the
  ledger read (#185).
- An unknown load state (late install) behaves like an existing save: a valid unlocked
  mode is kept instead of guessing "new".
- A stored mode that is invalid (Easy/None), or locked by `difficulty_unlocks`, is
  replaced by Extreme; F1 reports `modeSource=fallback`. A valid non-default choice is
  never replaced.
- Advanced and Extreme both use the shared Progressive Entropy Reduction floor:
  `max(0, starting − step × copies)`. With the default 100/10 that is 100 at 0 copies,
  90 at 1, … 0 at 10. A 50 composition is refused while the floor is 100/90; a
  composition at or above the floor up to the cap is valid.
- A received Progressive Entropy Reduction copy lowers the floor for the next run; the current run keeps
  its baked Entropy/mode.
- Saving below the floor or with a locked mode keeps the menu open with the native
  message; a valid composition (including a harder one) closes and persists.
- Advanced tab -> Extreme tab -> Save closes in Extreme.
- Restore a run: baked Entropy/mode unchanged; the preset applies to the next run.
- A max-Entropy clear does not grant 4001/4091/4092 (`heatRewardsDropped` counts them).
- The 2.0.0 regression guards (modes, Expert buffs, training level) still pass.
- `dotnet test` Debug/Release passes and a Release build contains no diagnostics code.

## 10. In-game test plan

1. Generate a seed with `difficulty_model: progressive_entropy` and start a room.
2. On the first login of a **new** save, check F1 `difficulty=`:
   `model=progressive_entropy forced=True`, `preset=master:… expert:…`, `selected` equal
   to the presets, `mode=Expert`, `modeSeeded=True`, `modeSource=new-save`, `saves>=1`.
3. Open the pedestal Entropy menu: Advanced and Extreme both show the floor composition
   (100 at 0 regulators; 90/80/… with copies), Extreme is selected. Switch
   Advanced -> Extreme -> Save and confirm the run screen stays in Extreme.
4. Receive a Progressive Entropy Reduction (the test room starts with one): the floor
   drops to 90; the next run's preset is 90, while the current run keeps its baked
   Entropy. At 10 copies the floor is 0 and Extreme remains 6 phases.
5. Lower the composition below the preset and Save: the menu stays open with
   `Minimum Entropy required: …`. Raise it (or make it harder) and Save: it closes.
6. Start an Extreme run and confirm `baseInfo.heat` equals the **100** cap, the mode is
   Extreme (zone 6) and the run keeps that Entropy after a reload.
7. Select **Advanced** with a custom valid composition, Save, quit the game, relaunch,
   load the save and reconnect. The pedestal must show **Advanced** with the same
   composition. F1 must report `modeChoice=2 modeSource=saved modeSeeded=True`; no
   Extreme write.
8. Repeat step 7 with **Normal** and with a custom **Extreme** composition. Then set the
   saved composition below the floor (or above the cap) and confirm it is still replaced
   or refused with the native message while the mode is kept.
9. With a `difficulty_unlocks` seed, save Advanced while its item is owned, remove the
   item state (or use a save without it), relaunch and confirm the locked mode is not
   selected (`modeSource=fallback`).
10. With a `normal` seed, repeat steps 3–7 and confirm the menu is free and the saved mode
    is preserved with no mode write.

Do not launch the game from the agent; the owner runs these checks.

## 11. Pitfalls

1. **The floor is regulator-driven.** `floor = max(0, cap − cap/10·n)` for both modes.
   At 0 copies it is the 100 cap; at 10 copies it is 0. Start all rows at max, reduce the
   later rows to the floor; never hard-code 132 or 100.
2. **A floor with an upper bound.** Replace a selection below the floor or above the
   100 cap; preserve a selection between them.
3. **Do not re-assert every tick.** The apply is login/new-save + an ensure fallback; a
   per-tick write would break Reset and tab switching.
4. **Do not inherit `GetDungeonMode()` on a new save.** A new slot reports the game's
   initialization (often Normal); `ApDifficultyModePolicy` seeds Extreme only when
   `isNewSave` is true or the saved mode is invalid/locked. On an existing save the
   persisted mode is the player's deliberate choice and must be kept.
5. **Do not post a second `SaveCurHeat` at login.** Update the model and the DB locally,
   then one `ManualSave`.
6. **Do not touch a live run.** `ModelBreedDungeon.Instance.initialized` (and the open
   menu) are explicit skip conditions.
7. **The DB mirror is not optional.** `HeatMenu` and `HeatUtil.GetCurHeatValByRecord`
   read `DB.Heat.MasterModeHeatDatas`/`ExpertModeHeatDatas`, not `heatRecord`.
8. **Keep `normal` byte-identical in behaviour.** Every forced path is behind
   `state.forced`; a regression test covers the no-op.
9. **Use the silent table log level.** `HeatPunishConf.Get(id, level, mode, logLevel)`
   takes a log level as its last argument (`0` = `console.error`). The preset search
   probes levels that have no row, so pass `3` (silent); otherwise one log can collect
   tens of thousands of `表格HeatPunishConf中没有找到对应数据` errors.

## 12. Optional mode ladder (`difficulty_unlocks`, 3.0.0)

The Progressive Entropy Reduction is implemented in **2.2.0** (10 copies, id 6207001,
shared floor 100→0). The mode ladder ships in **3.0.0** as an opt-in option:

- **Default (`difficulty_unlocks: false`)**: all three modes are available from the start;
  the model only forces the Entropy setup. This is the 2.2.0 behaviour, unchanged.
- **`difficulty_unlocks: true`** (only with `progressive_entropy`): the player starts on
  Extreme. `Advanced Mode` (`6207002`) and `Normal Mode` (`6207003`) are one-copy
  `progression` items. The JS client rewrites the model/DB available-mode list to
  Extreme plus the received unlocks. The AP clear is an OR over the unlocked modes:
  Normal Mode + the four-copy clear, Advanced Mode + the zone-5 entry, or Extreme + the
  zone-6 entry. Every location stays reachable because Extreme is always available.

The chosen item shape is two separate one-copy items (matching the discovery-20 ladder),
and the goal accepts a clear on any unlocked mode. Catalog **242**, `catalog_version` **4**, `schema_version` **3**
(the option field is additive and optional). The 2.2.x client is blocked by the exact
catalog check.

Two client details matter here:

* **Handler order.** `ApItemApplyEngine` calls the family handler *before*
  `ApItemLedger.ApplyDesiredState`, so `ApModeUnlockItemHandler` must accept the first
  receipt (the flag is still false) and let the ledger perform the one-shot unlock. It
  is a no-op; a handler that requires the flag to be set would reject every first copy.
* **Toast names.** The native `ModeLocked_2`/`ModeLocked_4` text and the internal enum
  names can say `Master`/`Expert`. Player-facing toasts remap them to **Advanced** /
  **Extreme** (a `WindowUtil.QueueMessages` wrapper), and the fallback message uses the
  same display names.
