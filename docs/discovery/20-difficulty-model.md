# Discovery 20 — Maximum difficulty, heat training and the progressive comfort ladder

> Issue: [Magelon-png/BBEeArchipelagoMod#20](https://github.com/Magelon-png/BBEeArchipelagoMod/issues/20)
>
> Goal: determine how to force a Breed run to its maximum difficulty by default, how to keep the
> player from changing it in the UI, and how progressive Archipelago items should lower it.
>
> Status: **done (design + runtime POC validated 2026-11-25)** — static analysis of the JS dump
> plus discoveries 19/24/38 and a throwaway BepInEx POC. The main finding is that **difficulty is
> two independent axes** (mode and heat) and that hard-locking the **mode** to Expert changes the
> definition of a clear (zone 6 instead of zone 4), which invalidates the #38 3-clear goal. V1
> therefore locks the **heat training level and heat selection**, defaults the mode to Expert, and
> keeps the mode choice available for the goal. The progressive item ladder is specified for V1.1
> and does not change the #38 region graph. The POC also established the final UX and several
> runtime pitfalls documented in §12.5.
>
> **Owner correction (2026-12-01):** the live build's maximum selectable Entropy is the
> **100** cap for **both Advanced and Extreme**. The 50 Master budget (§5.2) and the
> 97/98 "maximum selectable" POC sum (§12.5.11) are historical and do not match the
> current build. 2.1.0 sets both floors to 100 and computes the composition from the
> live tables. The mode ladder (`Master Mode` / `Normal Mode` items) remains the V2
> design described in §4.1; it is not part of `progressive_entropy`.
>
> **Production note (#87, 2026-11-27):** V1 only makes Normal, Advanced and Extreme
> available from the start under `difficulty_model: normal` (model +
> `DB.Heat.AvailableMode`); it does not force heat, the selected mode or a read-only
> menu. The heat-based lock (Advanced 50 budget, Extreme full live preset, read-only
> menu) is V1.1 and will use `difficulty_model: forced_max`
> ([#108](https://github.com/Magelon-png/BBEeArchipelagoMod/issues/108)). The
> `native_heat` option is retired. See
> [`../reference/87-difficulty-lock.md`](../reference/87-difficulty-lock.md).

## 0. Answers at a glance

| Issue question | Answer |
|---|---|
| How is Breed difficulty represented? | **Two axes.** (1) **Mode** `EBreedDungeonMode`: Normal `1`, Master `2`, Expert `4` (Easy `3` exists but has no PC single dungeon). The mode picks a `BreedDungeonConf` row: `1000` newbie / `1001` Normal `maxPhase=4`, `1002` Master `maxPhase=5`, `1003` Expert `maxPhase=6`. (2) **Heat**: a save-level **training level** `heatRecord.currentLevel` (`HeatLevelConf`, 11 rows live → `0..10`), a per-mode **selection** of punish levels and comfort effects (`HeatConf`, `HeatPunishConf`, `HeatEffectConf`), and Expert-only buffs (`ExpertModeConf`, 5 rows). Normal has no heat; it uses Assist levels (`AssistLevelBaseConf`). |
| Where is it stored? | Mode availability/current mode: `STPlayerBase.availableMode[]` / `currentMode` (`ModelPlayer.GetDungeonAvailableMode/GetDungeonMode`). Heat: `SMHeatRecord` in `ModelPlayerNewHeatRecord` — `currentLevel`, `selectMap.{punishLevelMap,expertPunishLevelMap}`, `effectMap.{heatEffectSwitchMap,expertHeatEffectSwitchMap}`, `expertModeUnlock`, `currentExpertMode`, `modeMaxHeat`, `actorMaxHeat`, `conditionReachCount`. At run entry the chosen values are **copied** into `STBreedDungeon.BaseInfo` (`mode`, `heat`, `isExpertModeOn`, `currentExpertMode`). |
| Where is difficulty chosen? | Lobby pedestal `Lobby.OnIModeSelectClick` → `HeatUtil.OpenHeat()` → `HeatChooseDifficulty` (mode) and `HeatMenu` (heat training/selection), saved by `HeatNetWorkHandler.SaveCurHeat`, `SaveCurExpertHeat`, `SwitchBattleModeStatus`. At run entry `BreedPrepareUI.FindDungeonConf` selects the dungeon by `HeatUtil.CurBattleMode`; `HandleApiBreedDungeonEnter.post` **overwrites** the request's heat maps from `ModelPlayer.GetHeatSelectRecord()`, `GetHeatEffectRecord()` and `GetExpertStatus()`. `ModelBreedDungeon.BreedDungeonEnter` then calls `initHeatInfo()` and bakes `baseInfo.heat`. |
| Which knobs exist and what ranges? | Heat level `0..10` (`HeatLevelConf.All.length - 1`); total run heat `0..cap` where `cap = max(Misc.heatMisc.levelMaxSanMap)` (expected **100**, the `MAX_HEAT_100` tag; exact map must be dumped); `HeatConf` rows have `maxLevel`, `unlockLevel`, `sort`; `HeatPunishConf` rows have `level`, `san`, `type`, `effects` (28 modifier families; 29 `EHeatPunishType` entries incl. `None`); `HeatEffectConf` rows have `sanMin`, `type`, `level[].activeSan`, `effects` (24 non-`None` `EHeatEffectType` families); `ExpertModeConf` has 5 buffs with `unlockType/unlockParam/cost`; `expertUnlockHeat = 50`. |
| Can difficulty be locked so the UI cannot change it? | **Yes.** `HeatMenu.InitHeatMenuReadonlyManual(mode, masterData, expertData, normalData, level)` is a supported read-only path (`readonlyMode=true`, only the back button is bound, `OnBackClickReadonly` saves nothing). Intercept `HeatNetWorkHandler.SaveCurHeat/SaveCurExpertHeat/SwitchBattleModeStatus` as a backstop. Locking the **mode** too is technically possible, but it changes a clear (see below). |
| Can a locked value be changed mid-session? | The mod can change `heatRecord`/`baseInfo` at any time, but a **live run copies them at `BreedDungeonEnter`**; changing them mid-run does not remove the already-added punish/effect functions and can only skew live heat reads. Apply changes at the **next run**. This is expected, not a bug. |
| How should progressive items lower it? | Recommended V1.1: one **Heat Regulator** item definition, **10 copies**, applied to **Expert only**; copy *n* sets Expert's **minimum** heat floor to `max(0, 100 − 10·n)`. Normal and Master are complete from the start; Master starts at 50 and shares the regulator floor after the first five copies. The mod chooses the highest punish levels that fit under the floor as a preset, then lets the player choose any composition at or above it (Expert valid total range is preset..max heat; Master is preset..50). The ladder is a **floor**, not an exact sum (discrete `san` values). |
| What happens to an in-progress run? | Nothing. The run keeps its baked `baseInfo.heat/mode`. A regulator received mid-run is counted in the ledger and applies to the **next** `BreedDungeonEnter`; a restored run also keeps its baked heat. |
| Does lowering difficulty affect scores/records/achievements/unlocks? | Heat affects enemy scaling, rewards, tasks, `actorMaxHeat`/`modeMaxHeat`, 3B and Expert unlock. Those are **game-side** and not AP checks. The check identities (zones, bosses, clear) do not depend on heat. The **mode** does change a clear: Normal `maxPhase=4`, Master `5`, Expert `6`. Scores are not AP checks. Heat rewards must be audited against the analyzer firewall (`4001/4091/4092`). |
| What about “difficulty training” (tutorial/practice)? | The training ladder is `heatRecord.currentLevel` (`HeatLevelConf`); force it to `MaxLevel`, do not grind it. `GameSettingsTrain` is **skill/move training** and has no difficulty setting. The battle tutorial is discovery 04. The **newbie dungeon `1000`** is selected only on Normal when `stdTryTimes < 1`; forcing Expert skips it, while a soft Normal choice may still route to it. |
| Deliverable | The model, storage, override points, a proposed 10-step ladder, UI-locking recipe, the clear/goal interaction and a validation plan. |

**Recommendation (V1):** `difficulty_model: forced_max` is a **soft maximum**: force the heat
training level and heat selection to max, add Normal/Master/Expert to `availableMode`, default the
mode to Expert, make the heat selection read-only, but **keep the mode choice** so the 3-clear goal
can still be completed on Normal (zone 4). Do **not** add difficulty items to the frozen 360-item
V1 pool. The 10-copy Heat Regulator ladder is the opt-in V1.1 `progressive` model; it lowers
Master/Expert heat but does not gate any location. Hard-locking Expert is a separate option and
requires a #38 goal/region amendment.

## 1. Scope and inputs

### 1.1 Inputs

| Topic | Reference |
|---|---|
| Modes, heat record, `expertUnlockHeat=50`, stage 3B, full lobby | [19-unlock-game-features.md](19-unlock-game-features.md) §2.6/§4.2 |
| Run structure, zones, clear model | [07-zone-completion.md](07-zone-completion.md), [09-run-completion.md](09-run-completion.md) |
| Locations, difficulty gating, #20 dependency | [24-archipelago-locations.md](24-archipelago-locations.md) §10.2 |
| Region graph, `forced_max`, goal | [38-archipelago-regions.md](38-archipelago-regions.md) §2.4/§4.3/§6 |
| Item catalog / budget / reserved ids | [23-archipelago-items.md](23-archipelago-items.md) |
| Item receipt / ledger | [17-item-receipt-idempotency.md](17-item-receipt-idempotency.md) |
| In-game UI / native dialogs / read-only surfaces | [14-in-game-ui.md](14-in-game-ui.md) |
| JS modules | `gameplay/heat/*`, `server/model/player.js`, `server/model/breeddungeon.js`, `window/login.js`, `window/breedprepareui.js`, `server/views/dungeon.js`, `window/battle/battleuifinish.js` |

### 1.2 Corrected model (supersedes assumptions in the issue)

| Topic | Assumption | Adopted model |
|---|---|---|
| “Difficulty” | one scalar / one menu setting | **two axes**: mode (Normal/Master/Expert) and heat (training level + per-run selection). |
| “Starts at max” | Expert mode is the only sensible maximum | Expert **and** heat 100 is the maximum; Expert with heat 0 is still Expert (6 phases) but has no heat scaling. |
| Difficulty items | already part of the item pool | **not in V1**; #23's 360-copy pool is frozen. The ladder is specified for V1.1 and reserves id `6207001`. |
| Clear | independent of difficulty | **mode-dependent**: the winning quit happens at the dungeon's `maxPhase`. Expert = zone 6, Master = zone 5, Normal = zone 4. This is the #38 interaction. |
| “Difficulty training” | a tutorial/practice mode | the heat level ladder (`HeatLevelConf`) is the training; `GameSettingsTrain` is skill training and unrelated. |

## 2. The difficulty model

### 2.1 Mode: the dungeon and the final phase

`EBreedDungeonMode` (`gen/pbdef.js`) is `None=0, Normal=1, Master=2, Easy=3, Expert=4`.
The PC single-player `BreedDungeonConf` rows are:

| Dungeon | Tag | Mode | `maxPhase` | Final room / note |
|---|---|---:|---:|---|
| `1000` | newbie | Normal `1` | **4** | first run while `stdTryTimes < 1` (Normal only) |
| `1001` | single | Normal `1` | **4** | Normal clear ends at zone 4 |
| `1002` | single | Master `2` | **5** | Susanoo on phase 5 |
| `1003` | single | Expert `4` | **6** | Take-Mikazuchi / Izanami on phase 6 |

`BreedPrepareUI.FindDungeonConf` selects the row by `tag` and `mode == HeatUtil.CurBattleMode`
(and, on Normal, the newbie row when the guide/content condition is met). The mode itself is the
`DB.Heat.CurBattleMode` value, which is the server's `baseInfo.currentMode` mirrored by
`HeatNetWorkHandler.UpdateBattleModeStatus`:

```text
Lobby mode pedestal
  HeatUtil.OpenHeat() -> HeatChooseDifficulty (mode) -> HeatMenu (heat)
  HeatNetWorkHandler.SwitchBattleModeStatus(mode) -> baseInfo.currentMode
  DB.Heat.CurBattleMode = mode

Run entry
  BreedPrepareUI.FindDungeonConf(tag, DB.Heat.CurBattleMode) -> BreedDungeonConf row
  ApiBreedDungeonEnter(mode, breedDungeonId) -> HandleApiBreedDungeonEnter.post
```

**The mode is the only thing that changes `maxPhase`.** Heat changes stats/rewards inside the
same phase sequence. This distinction drives the whole document.

### 2.2 Heat: training level, selection and Expert buffs

`SMHeatRecord` is the save-level heat state. The fields that matter:

| Field | Meaning | Producer / consumer |
|---|---|---|
| `currentLevel` | “heat training” level (`0..HeatLevelConf.All.length-1`; 11 rows live → `0..10`) | `ModelPlayer.CheckHeatRecord`, `UpdateHeatLevel`, `HeatUtil.CurLevel/MaxLevel` |
| `selectMap.punishLevelMap` | Master punish id → selected level | `SetHeatLevelAndEffectRecord(isExpert=false)`, `GetHeatSelectRecord` |
| `selectMap.expertPunishLevelMap` | Expert punish id → selected level | `SetHeatLevelAndEffectRecord(isExpert=true)` |
| `effectMap.heatEffectSwitchMap` | Master comfort effect id → on/off | `SetHeatLevelAndEffectRecord` |
| `effectMap.expertHeatEffectSwitchMap` | Expert comfort effect id → on/off | `SetHeatLevelAndEffectRecord` |
| `expertModeUnlock[]` | purchased Expert buff ids | `SetExpertUnlockStatus`, `HeatNetWorkHandler.UnlockExpertBuff` |
| `currentExpertMode[]` | enabled Expert buff ids | `SetExpertStatus`, `BuildReqEnter`, `initHeatInfo` |
| `modeMaxHeat{}` | max heat reached per mode | `UpdateModeHeat`, `FixModeHeat` |
| `actorMaxHeat{}` / `multiActorMaxHeat{}` | max heat per actor (solo/co-op) | `BreedDungeonBalance`, `FixModeHeat` |
| `conditionReachCount{}` | progress toward the next `HeatLevelConf` row | `UpdateHeatLevel` |

The static tables (`gen/xlsx.js` / `gen/pbdef.js`):

| Table | Shape | Role |
|---|---|---|
| `HeatLevelConf` | `level`, `condition` (`None` / `FinishDungeonP0StageP1Heat`), `times`, `params[]` | training ladder; `HeatUtil.MaxLevel = All.length - 1`; `params[1]` is the max heat shown at that level |
| `HeatMisc` (`Misc.heatMisc`) | `lineCount`, `levelUnlockSanMap`, **`levelMaxSanMap`**, `initHeatLevel`, `blessQualityProbAddMap`, `bossEnhanceTrigger`, `multiBossEnhanceTrigger`, `normal/master/expertTriggerMap`, `expertValidHeat`, **`expertUnlockHeat=50`**, `expertUnlockContentTag`, `expertFuncs` | global heat config; `GetTotalHeatVal()` = `max(levelMaxSanMap)`, `maxHeatVal = levelMaxSanMap[currentLevel]` |
| `HeatConf` | `id`, `mode`, `type` (`EHeatPunishType`), `maxLevel`, `unlockLevel`, `sort` | one punish option per mode; `unlockLevel` gates it by `currentLevel` |
| `HeatPunishConf` | `id`, `level`, `mode`, `san`, `type`, `effects[]` | the actual enemy/run modifier at a selected level; `san` is the heat value |
| `HeatEffectConf` | `id`, `mode`, `sanMin`, `type` (`EHeatEffectType`), `level[].activeSan`, `level[].effects[]`, `iconName` | comfort/reward effects that unlock at heat thresholds; toggled in `effectMap` |
| `ExpertModeConf` | `id`, `functions[]`, `unlockType`, `unlockParam`, `cost[]` | 5 Expert-only extra buffs; `cost` is a resource list |
| `HeatRewardConf` | `level`, `sanMin`, `reward[].{cond,max,res}` | heat reward milestones (game economy, not AP) |
| `AssistLevelBaseConf` / `AssistLevelValueConf` | Normal-mode assist levels | Normal's comfort system; not heat |

`HeatPunishConf.san` is what `GetCurHeatVal()` sums into the run heat; `baseInfo.heat` is the sum
of the selected punish rows, clamped to `GetTotalHeatVal()` (`0..cap`). `HeatEffectConf` does not
add heat; it unlocks at `sanMin` and is enabled by `effectMap` (the UI defaults it to
`entry ?? heat >= sanMin` in `HeatNetWorkHandler.UpdateHeatDebuffAndBuff`).

`EHeatPunishType` has 29 enum entries including `None` (28 modifier families: enemy ATK/HP/armor,
boss enhancement, extra/more elite rooms, more monsters, AI enhancement, shop cost/limits,
flask/rest recovery down, potential/bless select limits, inheritance locks, phase time limit, hide
room info, trap damage/count, etc.). `EHeatEffectType` has 24 non-`None` families (more data/AP,
more elite/event/gamble, shop refresh, more potentials, more HP shop, first bless double, inherit
refresh, potential refresh, rest extension, etc.). The complete enum lists are in `gen/pbdef.js`;
the design uses them by **family**, not by hard-coded row id. The issue's “revive limits” example
is not a separate `EHeatPunishType` in this build; revive/attrition limits are expressed through
`MaximumBloodDeductionLimit`, the phase-time/rest/flask families and `ExpertModeConf` triggers.

Normal mode does not read heat. `BuildReqEnter` sends `assistLevelMap` for Normal, and
`BreedDungeonEnter` takes the `isAssistModeOn` branch, which **skips** `initHeatInfo` and adds the
assist functions instead. This is why “max difficulty” cannot be implemented by heat on Normal.

### 2.3 The maximum

The maximum difficulty is therefore:

1. **Mode = Expert** (`1003`, `maxPhase=6`), because it is the longest/hardest mode and the only
   mode with the phase-6 Expert bosses.
2. **Training level = `HeatLevelConf.All.length - 1`** (10 live), so every `HeatConf` row with
   `unlockLevel <= 10` is selectable.
3. **Every punish at its `maxLevel`** in `selectMap.expertPunishLevelMap`, until the total reaches
   the cap (`GetTotalHeatVal()`, expected 100).
4. **Every comfort effect whose `sanMin <= heat`** on, using the game's default.
5. **Every already-unlocked Expert buff** on (`currentExpertMode` = `expertModeUnlock`), not the
   locked/purchased ones unless the owner explicitly wants to bypass the cost.
6. **Normal assist levels = 0** (irrelevant when Expert is selected, but relevant if the player
   is allowed to choose Normal).

The cap `GetTotalHeatVal()` is the maximum value of `Misc.heatMisc.levelMaxSanMap`; the
`MAX_HEAT_100` content tag and the `Heat_MaxVal` UI string imply the practical cap is **100**.
The exact map is not in the JS dump; the implementation must read it at runtime and use
`cap` rather than a hard-coded 100. The 10-step ladder below assumes `cap = 100`; if the dump
shows a different cap, the step is `cap / 10`.

> **Owner feedback (2026-11-25):** Normal and Advanced (Master) are **complete from the
> start**; Master starts at a **50**-heat floor. Regulators are **shared**: the first five lower
> Expert toward 50, further copies lower both Expert and Master (6 copies → Master floor 40).
> The POC follows this: Normal/Master are available, Master floor `min(50, Expert floor)`, Expert
> floor `cap − 10·regulators`.

## 3. Where to force it (programmatic override points)

### 3.1 The login seam

`window/login.js` `Login.OnLoginSuccess` is the first place where the heat data is available:

```text
OnLoginSuccess(playerInfo)
  HeatNetWorkHandler.InitHeat(playerInfo.heatRecord)   // fills DB.Heat.MasterModeHeatDatas / Expert...
  HeatNetWorkHandler.GetBattleModeStatus()            // fills DB.Heat.CurBattleMode / AvailableMode
  HeatNetWorkHandler.InitNormalModeData(...)
  ...
```

`ModelPlayer.Login()` (server model) runs `CheckHeatRecord()`, `FixModeHeat()` and
`InitDungeonMode()` before this; `InitDungeonMode()` always adds Normal, adds Master when
`currentLevel > 0`, and adds Expert when `max(actorMaxHeat) >= heatMisc.expertUnlockHeat` (50).

Recommended seam: **after `OnLoginSuccess` has completed the heat/mode calls**, apply the
desired state once per login generation, then re-assert it immediately before a run is requested.
The project already uses a 1 Hz DB poll for late login state, so a poll fallback is consistent
with discoveries 17/22. Do not apply from the socket callback; all of this is Unity-thread JS.

### 3.2 The model writes

Use the game's own setters where possible; they validate against the tables:

| Desired state | Call |
|---|---|
| Add modes | `ModelPlayer.AddDungeonAvailableMode(Normal/Master/Expert)` (idempotent; note it also calls the `UnlockP0Mode` task check, a game-side side effect) |
| Default/force mode | `ModelPlayer.SetDungeonMode(mode)`; mirror `DB.Heat.CurBattleMode.Value = mode` |
| Training level | `ModelPlayer.heatRecord.currentLevel = HeatLevelConf.All.length - 1` (clamp to `MaxLevel`) |
| Master/Expert selection | `ModelPlayer.SetHeatLevelAndEffectRecord({ isExpert:false/true, heatLevelMap, heatEffectSwitchMap })` |
| Expert buffs | `ModelPlayer.SetExpertStatus(unlockedIds)`; unlocked set comes from `expertModeUnlock` / `DB.Heat.ExpertModeHeatDatas.ExpertBuffList.filter(!IsLock)` |
| Rehydrate UI | rebuild `DB.Heat.MasterModeHeatDatas` / `ExpertModeHeatDatas` from the new record (`HeatData`/`HeatDeBuffData`/`HeatBuffData`, or `HeatNetWorkHandler.UpdateHeatDebuffAndBuff`) |
| Persist | `TsDataSaveManager.Instance.ManualSave()` after the batch (same rule as #17) |

`SetHeatLevelAndEffectRecord` validates `HeatConf.unlockLevel <= heatRecord.currentLevel`,
`HeatPunishConf` existence and `HeatEffectConf.sanMin <= current heat`; it returns a `MakeRet`
and does not throw. Set `currentLevel` to max **before** writing the selection. If the record is
invalid, `CheckHeatRecord` clears the selection on the next login and may `Clear()` an active
dungeon, so validation is mandatory.

Do **not** fake `actorMaxHeat`/`modeMaxHeat` just to unlock Expert. Those are records with
side effects (3B, tasks, heat rewards). Add Expert to `availableMode` and patch the availability
predicate instead.

### 3.3 The run entry

The server handler **ignores the client's selection** and copies it from the model:

```text
HandleApiBreedDungeonEnter.post(e)
  if tag != "team"
    switch conf.mode
      Normal: e.assistLevelMap = ModelPlayer.GetAssistModeLevel()
      Master: e.selectRecordMap = ModelPlayer.GetHeatSelectRecord()
              e.effectSwitchMap = ModelPlayer.GetHeatEffectRecord()
      Expert: e.selectRecordMap = GetHeatSelectRecord()
              e.effectSwitchMap = GetHeatEffectRecord()
              e.currentExpertMode = GetExpertStatus()
  ModelBreedDungeon.BreedDungeonEnter(e, res)
    baseInfo.id/mode/seed...
    if assist: add assist functions
    else: initHeatInfo(e.selectRecordMap, e.effectSwitchMap)
          baseInfo.currentExpertMode = e.currentExpertMode
          baseInfo.isExpertModeOn = conf.mode == Expert
    baseInfo.heat = sum(selected punish .san)   // computed inside initHeatInfo
```

Therefore the correct override is the **model** (`heatRecord`/`baseInfo.currentMode`), not the
request. Patching `BuildReqEnter` alone is insufficient for the normal run path; patching
`GetHeatSelectRecord`/`GetHeatEffectRecord`/`GetExpertStatus` is a valid belt-and-braces fallback,
but it would also affect the UI and save display, so prefer setting the model and letting the
vanilla getters return the forced values.

`BreedPrepareUI.FindDungeonConf` uses `DB.Heat.CurBattleMode`, so the mode must be mirrored to the
DB before the player presses “enter”. Re-assert it in a prefix of `RequireEnterDungeon` (or a poll)
to survive a mode change from the vanilla UI.

### 3.4 What not to patch

* Do not mutate `Misc.heatMisc.levelMaxSanMap` or `HeatPunishConf` tables; they are global game
  data and other systems (`HeatMenu`, rewards, tasks) read them.
* Do not mutate `baseInfo.heat` mid-run to “apply” an item; the punish/effect functions were
  already added at `BreedDungeonEnter` and cannot be removed cleanly. `RefreshModeTrigger` and some
  reward scaling read `baseInfo.heat` live, so a mutation can skew the current run without
  reducing the difficulty.
* Do not set `heatRecord.currentLevel` above `MaxLevel`; `HeatUtil.MaxLevel` and `HeatConf` lookups
  assume the table range.
* Do not write `STBreedDungeon` fields directly; `BreedDungeonEnter` computes them.

## 4. The clear / mode dependency (the #38 interaction)

This is the central finding of the discovery.

A clear is a **winning quit** (`WinQuit=1` or `Phase6FinalQuit=3`) plus a **finished final
phase** (`dungeon.finished`, or `currentPhase >= maxPhase && curPhaseInfo.finished`). In
`BattleBreedRun.FinishPhase`, when the current phase is `maxPhase`:

```text
phaseIndex >= maxPhase
  Expert  -> Quit(Phase6FinalQuit)
  Normal/Master -> Quit(WinQuit)
```

So:

| Mode | `maxPhase` | A clear requires | AP zone access required for a clear |
|---|---:|---|---|
| Normal | 4 | finish zone 4 | `Zone 2/3/4 Access` |
| Master | 5 | finish zone 5 | `Zone 2/3/4/5 Access` |
| Expert | 6 | finish zone 6 | `Zone 2/3/4/5/6 Access` |

#38's goal is **3 distinct character clears** and its formal rule is equivalent to
`3 characters + Zone 2/3/4 Access` because the clear is in `char_A_zone_4`. That is only true
while a clear is played on **Normal**.

If V1 hard-locks the mode to Expert:

* every clear moves to zone 6;
* every clear requires `Zone 5 Access` and `Zone 6 Access`;
* `accessibility: minimal` no longer guarantees the 3-clear goal with Zones 2–4;
* the #38 goal simplification (and its sphere bands) must be amended;
* the run is longer (6 phases instead of 4) and the shared Expert bosses become part of the clear
  path, not optional content.

If V1 **defaults** to Expert but leaves Normal/Master selectable, #38 stays valid: the player can
choose Normal for the goal, and Expert for the optional zone 5/6 checks and shared bosses. The
“difficulty starts at max” intent is a default, not a hard constraint.

**Recommendation:** in V1, hard-lock the **heat** (training level + selection) and **soft-lock the
mode** (default Expert, modes available). Name the #38 switch `forced_max` = “Master/Expert are
available from the start”, not “Expert is forced”. A separate `lock_mode: expert` option can be
added later with the #38 goal amendment; it is not a V1 requirement.

The trade-off is explicit: because Normal remains available for the goal, a player may ignore the
heat ladder and clear on Normal, so the regulator is comfort for the optional Master/Expert
content, not a goal gate. If the owner wants the ladder to be mandatory, the `mode_ladder` (§4.1)
is the design that makes it so; it costs one or two progression items and a #38 goal edit.

### 4.1 Decision matrix

| Model | Start | Progressive items | Clear / goal | #38 impact | Verdict |
|---|---|---|---|---|---|
| `native_heat` | Normal; Master after heat > 0; Expert after max actor heat ≥ 50 | none | player chooses; Normal goal | current #38 (`minimal` default) | keep as debug/vanilla |
| `forced_max` (V1) | all modes available; **default Expert**; heat training + selection max; heat menu read-only | none in V1 | Normal still available, so #38's zone-4 goal holds | `forced_max` = availability; `full` valid; no goal change | **recommended V1** |
| `forced_max + progressive` (V1.1) | Normal/Master/Expert available; Master 50; Expert regulator floor | 10 Heat Regulator copies, Expert floor 100→0 | same; regulators are `useful`, not logic | unchanged | **recommended extension** |
| `locked_expert` | Expert only; heat max | optional regulators | clear = zone 6; goal needs Zones 2–6 | goal/regions/spheres change | not V1; separate option |
| `mode_ladder` (V2) | Expert only; `Master Mode` / `Normal Mode` items | regulators + mode items | clear reachable on the easiest unlocked mode; OR-path goal | new goal item + region `can_use_normal/master` | future design |

## 5. The progressive comfort ladder (V1.1 `progressive` model)

### 5.1 Item definition

| Property | Value |
|---|---|
| Key | `bbee_item_heat_regulator` |
| Display name | `Heat Regulator` |
| Numeric id | `6207001` (first free in the reserved `6207000+` range; append-only) |
| Copies | **10** |
| Classification | `useful` (not `progression`; no location requires it) |
| Effect | copy *n* sets the Expert minimum floor at `max(0, cap − (cap/10)·n)`; 0 copies = max, 10 copies = 0. Master floor = `min(50, Expert floor)` (first five copies lower Expert to 50, further copies lower both); Normal has no heat. |
| Receipt model | desired-state **count** in the `bbee_ap` ledger; never a one-shot replay; same shape as the Progressive Mind Upgrade |

The item is a **minimum floor**, not a live modifier: receiving one does not change the current
run. It is counted immediately, persisted in the ledger, and applied at the next
`BreedDungeonEnter`.

### 5.2 Ladder

For the expected Expert cap 100. Master uses `min(50, Expert floor)`, so 6 regulators give a
Master floor of 40; Normal has no heat. The value is the **minimum** the player must keep; the
player may choose a harder composition above it.

| Copies | Expert heat floor | Intent |
|---:|---:|---|
| 0 | 100 | maximum: all punish levels max, all comfort effects at their `sanMin` |
| 1 | 90 | first relief |
| 2 | 80 | |
| 3 | 70 | |
| 4 | 60 | |
| 5 | 50 | Expert unlock threshold (`expertUnlockHeat`) |
| 6 | 40 | |
| 7 | 30 | |
| 8 | 20 | |
| 9 | 10 | |
| 10 | 0 | no heat debuffs; Expert mode is still 6 phases |

The exact selected sum may be **below** the floor target because `HeatPunishConf.san` values are
discrete (for example, a 90 floor becomes an 89 preset). The floor is a minimum; the ladder is
monotonic: `floor(n+1) <= floor(n)`. Use integer division for `cap / 10`; if the runtime cap is not
divisible by 10, define the 10 steps as evenly spaced integer boundaries ending at 0.

**Player choice within the floor.** The deterministic selection is only a preset. The player may
redistribute options (for example, add enemy HP and remove another punish) or make the run harder,
as long as the Expert total is at least `presetTotal` and at most the game cap. Master is bounded
by its fixed 50-heat target instead. Lowering below `presetTotal` is rejected. This addresses the
feedback that multiple options can produce the same total and the player should choose the
composition, including adding enemy HP. Master is bounded by its 50 cap but uses the same shared
floor after five regulators (6 copies → 40..50).

**Why 10 steps and not 3–5 discrete thresholds?** The game already has a 10-step heat training
ladder (`HeatLevelConf` 11 rows), and the per-run cap is expressed per level
(`levelMaxSanMap`). One copy per level matches that structure, gives the player fine-grained
comfort, and lets the world reweight the item without changing a threshold table. A 3-step
mode ladder (Expert → Master → Normal) is a **different** design: it changes `maxPhase` and the
clear, so it belongs to the `mode_ladder` option in §4.1, not to the heat regulator.

### 5.3 Selection algorithm

The mod computes one deterministic selection per (mode, target):

```text
target(Expert) = max(0, cap - (cap / 10) * copies)
target(Master) = min(cap, 50)
target(Normal) = 0

options = HeatConf.All.filter(row => row.mode == mode && row.unlockLevel <= currentLevel)
for each option:
    level = row.maxLevel                 // start at max difficulty
total = sum(HeatPunishConf.Get(id, level, mode).san)

while total > target:
    group = the first non-empty group in the priority list
    candidate = the option in that group with the largest removable san
                (tie-break by HeatConf.sort, then id)
    if candidate.level > 0:
        candidate.level -= 1             // or jump to the next lower san step
        total = recompute()
    else:
        break

effects[id] = (HeatEffectConf.sanMin <= total)  // game default; high-threshold effects off
```

The “removable san” is `san(currentLevel) - san(currentLevel - 1)`; if a row has gaps, skip
levels that have no `HeatPunishConf` row. The priority is a **data file** (`difficulty.json`) so
it can be tuned without code. A sensible default order is “remove combat lethality first, keep
economy/UI penalties last”:

1. `MonsterAtkUp`, `MonsterHpUp`, `MonsterArmorUp`, `MonsterWithExtraArmor`, `BossEnhance`,
   `MoreDifficultBossFight`, `MoreDifficultEliteRoom`;
2. `MoreMonster`, `MonsterAienhance`, `CommonFightRoomDifficultyIncreased`,
   `CommonMonsterRestoreHp`, `MaximumBloodDeductionLimit`;
3. `MoreEliteRoom`, attrition (`KillBossHprecoverDown`, `RecoverHpDownInRestOrShop`,
   `HealthFlaskRecoverDown`, `TrapDamageUp`, `MoreTrap`, `NoRoundLimitDebuff`, `PhaseTimeLimit`);
4. economy/UI (`ShopCostUp`, `ShopGoodsLimit`, `PotentialSelectLimit`, `BlessSelectLimit`,
   `HideSomeRoomInfo`, `LockInheritBless/Skill/Talent`).

`BlessSelectLimit` is a card-lock count on the 3-card tactic offer, never an owned-tactics
cap ([Discovery 45](45-tactic-limit.md) §4). The quality weights and the per-heat shift are
tabulated in [Discovery 44 §3.3–§3.4](44-tactic-rarity.md#33-heat).

This order is a balance recommendation, not a game rule. The final selection must be validated
against `HeatConf`/`HeatPunishConf`/`HeatEffectConf` before `SetHeatLevelAndEffectRecord`.

For **Master** and **Expert**, compute separately (their rows differ). Master uses
`min(50, Expert floor)`; Expert uses the regulator floor. If the player is in Expert, only the Expert maps
are sent (`isExpert=true`); if Master, only the Master maps. The mode is selected first, then the
floor preset is applied to that mode; the player's later valid composition is preserved.

### 5.4 Expert buffs

`currentExpertMode` is a list of purchased `ExpertModeConf` ids. The maximum for a player who has
not bought them is **empty**; Expert mode is still harder because of the mode triggers and
phase 6. The recommendation:

* V1 default: enable only the **unlocked** buffs (`!IsLock`), never bypass the currency cost.
* Optional `force_all_expert_buffs`: if the owner wants the absolute maximum, call
  `HeatNetWorkHandler.UnlockExpertBuff` (or set `expertModeUnlock`) and note the economy leak
  (the buffs cost resources; granting them for free is not AP-controlled).
* The progressive regulator does **not** toggle Expert buffs; it only changes heat.

> **Owner decision (2026-11-29):** V1 unlocks every `ExpertModeConf` buff directly
> (`expertModeUnlock` + `ExpertBuffList.IsLock=false`) and raises `heatRecord.currentLevel`
> to the last `HeatLevelConf` row, bypassing the native Susanoo/heat purchase/training
> requirements without spending the native cost. It does **not** force
> `currentExpertMode`, `selectMap`, `effectMap` or any heat level/preset; the player
> chooses the unlocked buffs and heat composition. Forced max heat/default and the
> read-only menu remain #108.

### 5.5 Applying the ladder

* `copies` comes from the in-save `bbee_ap` ledger (desired-state count), not from the game save.
* At login and in a prefix of `BreedPrepareUI.RequireEnterDungeon`, compute the floor preset for
  the selected mode and write `SetHeatLevelAndEffectRecord` when the current selection is below
  the floor. A valid player composition at or above the floor is preserved.
* `ManualSave()` after the batch. The ledger cursor and the count share the save (#17).
* If the player is already in a run, do nothing to that run. The next `BreedDungeonEnter` uses the
  new floor/preset.
* If the ledger is missing (existing save / adoption): **do not** derive copies from
  `heatRecord`. Set `copies=0` (max floor) and warn; the next `index: 0` replay rebuilds the count
  from the AP stream. A save's heat record is not a progression source.
* If the stream contains more than 10 copies (world misconfiguration), clamp to 10 and log.
* A save with a lower heat selection than the floor is raised to the preset; AP owns the minimum
  difficulty. A valid higher composition is left alone.

### 5.6 What the regulator does not do

* It does not change the **mode**, `maxPhase`, zones, bosses, clear or any location.
* It does not gate any check; it is `useful`, so `accessibility: full` does not require it.
* It does not affect traps, filler, DeathLink or potential logic.
* It does not lower difficulty **mid-run**; the current run is already baked.
* It does not remove `ExpertModeConf` buffs, mode triggers, phase 6 or the Expert bosses.

## 6. UI locking

### 6.1 Read-only heat menu

`HeatMenu` already supports a read-only mode, used by PvE team match to display a teammate's heat:

```text
HeatMenu.InitHeatMenuReadonlyManual(mode, masterData, expertData, normalData, level)
  readonlyMode = true
  overrideBattleMode = mode
  overrideHeatLevel = level
  InitNormal/Master/ExpertHeatManual(...)
  InitBtnReadonly()       // only BtnBackReadonly is bound
OnBackClickReadonly()
  ... ExitHeatMenu(this)  // no SaveCurHeat / SwitchBattleModeStatus
```

The heat widgets are also bound to no-op handlers when `readonlyMode` is true. This is the
supported recipe; no custom uGUI is needed.

### 6.2 Recommended V1 flow (soft mode lock)

1. Patch the lobby pedestal (`Lobby.OnIModeSelectClick` → `HeatUtil.OpenHeat`) to an AP flow:
   * show the native `HeatChooseDifficulty` (Normal/Master/Expert; `HeatUtil.ModeOpen` still shows
     the window but rejects a locked mode with `ModeLocked_*`), or a native `DialogBox` if a
     simpler UX is preferred;
   * for Normal: no heat panel (or a read-only Normal panel showing the assist levels; AP does
     not own the Normal assist levels in V1, so the vanilla panel is also acceptable);
   * for Master/Expert: build the forced `HeatData` for the target and open
     `HeatMenu.InitHeatMenuReadonlyManual(mode, master, expert, normal, maxLevel)`;
   * the mode change may still call `SwitchBattleModeStatus` (it is a mode choice, not heat), or
     the mod can write `SetDungeonMode` directly.
2. Backstop: intercept the **user-initiated** `HeatNetWorkHandler.SaveCurHeat`,
   `SaveCurExpertHeat` and any `ApiSaveActorHeat` path while AP is active; re-assert the target
   after a mode change. Do not break the login `HeatNetWorkHandler.InitHeat` hydration (it also
   calls `SaveCurHeat` to push the loaded record); either let that first call through and force
   the model afterwards, or replace the hydration with a local `DB.Heat` rebuild.
3. Show a native message: `Difficulty is managed by Archipelago — Expert, heat 80 (2/10
   regulators)`. Use `WindowUtil.QueueMessages`/`ShowDialogOK`, not IMGUI (discovery 14).
4. Hide or neutralize the heat-change guide flags (`HeatUtil.TryAddHeatChangeEvent` sets
   `ClientCustomData.isMasterModeOpen/isHeatLevelChange/isExpertBuffOpen`) if they produce
   misleading tips.

If the owner chooses `lock_mode: expert`, only Expert is added to `availableMode`; the native
`HeatChooseDifficulty` shows Normal/Master locked (`ModeLocked_*` message) and the player cannot
select them. That is the hard-lock UI; it has the #38 consequences in §4.

### 6.3 Mobile / console

`HeatUtil.OpenHeat` branches to `OpenHeat_Mobile` / `OpenHeat_Console`; V1 is PC
(`OpenHeat_Standalone`). The read-only recipe is the same, but the mobile `HeatMenu_Mobile` and
console `HeatMenu` paths would need their own acceptance tests. Do not ship a PC-only patch that
silently leaves the console/mobile menu editable; gate the feature on `PlatformXlsxVal == Pc` or
implement the same read-only path.

## 7. Effects on records, achievements and locations

### 7.1 What maximum heat changes

| System | Effect | AP impact |
|---|---|---|
| `baseInfo.heat` | 100 instead of the player's selection | enemy scaling, boss triggers, reward ratios |
| `heatRecord.actorMaxHeat` / `modeMaxHeat` | raised to 100 at run balance | 3B unlock, `FixModeHeat`, UI |
| `UpdateHeatLevel` | no-op once `currentLevel` is max | training skipped |
| `UnlockDungeonMode` / `GetModeUnlocked` | Expert already available; no unlock popup | mode availability |
| Tasks/quests/achievements (`FinishBreedGeP0Heat`, `FinishExpertModeP0Heat`, `UniqueActorPassBreedGeP0Heat`, …) | high-heat conditions satisfied | not AP checks; may grant cosmetic task rewards |
| `HeatRewardConf` | high-heat reward milestones | game economy; audit for `4001/4091/4092` (analyzer firewall already blocks them) |
| `isStage3bUnlock` | `FirstCheck3B` / `NormalCheck3B` become true | stage 3B content; not AP |
| Scores / `actorRecordMap` | score/time records may be higher | not AP checks |
| Clear | unchanged detection; **mode** decides the final phase | Normal clear = zone 4, Expert = zone 6 |

Heat does **not** change the identity of any check: zone keys are `(actorId, phaseIndex)`, boss
checks are `BossId`-based, and the clear is the winning-quit edge. The only check-level effect is
the **mode** choice, which changes whether a clear is at zone 4/5/6 (see §4).

### 7.2 Heat rewards audit

`HeatRewardConf` grants `STResource`s at `sanMin` thresholds. They are not AP items, but they can
inflate the in-run economy. The V1 analyzer firewall already blocks `Item 4001/4091/4092`; if a
heat reward grants a resource that AP also controls (crystal fragments/analyzers), add it to the
firewall or suppress the reward. This is an implementation acceptance item, not a logic gate.

### 7.3 “Difficulty training” vs tutorial/practice

* The training ladder is `heatRecord.currentLevel` (`HeatLevelConf`). Forcing it to max skips the
  conditions; the player does not have to play the heat training.
* `GameSettingsTrain` (`Window/GameSettingsTrain/GameSettingsTrainUtil.js`) is **skill/move
  training** settings; it has no difficulty level and no interaction with #20.
* `BattleTraining` is the battle tutorial; discovery 04 owns its skip. It is not the heat ladder.
* The **newbie dungeon `1000`** is selected only on Normal while the newbie content condition
  holds. Expert skips it. If V1 keeps Normal selectable, a fresh save may still be routed to
  `1000` on its first Normal run; the tutorial skip and the zone keys make that harmless.

## 8. Item budget / AP world contract (if the ladder is enabled)

### 8.1 V1 (no difficulty items)

The V1 pool stays **241 definitions / 360 placed copies** for N=17. No new item, no new location,
no `slot_data` change. `difficulty_model: forced_max` tells the mod to force max heat regardless
of the item stream. The #38 graph is unchanged. Because Master/Expert are available from the
start, #38 can move its default `accessibility` from `minimal` to **`full`** as planned; the goal
itself remains the Normal zone-4 clear.

### 8.2 V1.1 (10 Heat Regulator copies)

| Family | V1 | V1.1 |
|---|---:|---:|
| Character definitions (placed) | 16 | 16 |
| Zone access | 5 | 5 |
| Potential lines | 171 | 171 |
| Mind upgrade copies | 10 | 10 |
| Mind crystals | 42 | 42 |
| **Heat Regulator copies** | **0** | **10** |
| Traps | 61 | 51 |
| Filler | 55 | 55 |
| **Total placed** | **360** | **360** |

Replace the 10 traps (e.g. 27/20/14 → 22/17/12) so the total stays 360. The dynamic-N formula
becomes `T + F = 14N − 132 + E` (the 10 regulator copies are subtracted), with the same
per-exclusion absorption in traps/filler. If the ladder is not enabled, keep the V1 formula
`T + F = 14N − 122 + E`.

AP world contract additions:

```text
slot_data.difficulty_model = "forced_max" | "progressive"
slot_data.difficulty_steps = 10          # progressive only
slot_data.difficulty_item_ids = ...      # optional; item_ids already maps 6207001
```

`bbee_item_heat_regulator` is `useful`; do not put it in `local_items` by default. If the first
run is too brutal, the world can:
* precollect 1–2 copies in `start_inventory` (`starting_comfort` option), or
* set `priority_locations`/`progression_balancing` so the first copies land early.

Those are balance knobs, not logic. The regulator is intentionally **not** in the goal.

### 8.3 If the owner wants the ladder to gate the goal

That requires the `locked_expert` or `mode_ladder` model and a #38 amendment:

* `locked_expert`: goal requires `Zone 2..6 Access` and Expert; the clear is zone 6; update
  #38 §4.2/§6.1/§8 and the sphere bands.
* `mode_ladder`: add `Master Mode` / `Normal Mode` items; the clear event becomes reachable from
  the easiest unlocked mode; update the goal to an OR path and add `can_use_normal/master` edges.

Both are larger than #20's V1 scope. Do not silently mix them into the current 360-location pool.

## 9. Validation plan

### 9.1 Static assertions

1. `HeatLevelConf.All.length - 1` is the max level; `getTotalHeatVal()` equals
   `max(levelMaxSanMap)`; `expertUnlockHeat` is 50.
2. For each mode, `HeatConf.All.filter(mode)` has unique ids, `maxLevel >= 1`, and a
   `HeatPunishConf` row for every `level` and `mode` used by the algorithm.
3. The ladder targets are monotonic for copies `0..10`; the selected sum is `<= target`.
4. Every selected `unlockLevel <= currentLevel`; every enabled effect `sanMin <= selectedHeat`.
5. The selection is deterministic across 100 runs (same seed/table → same maps).
6. With `copies=0`, the selection equals the legacy “max” selection; with `copies=10`, all punish
   levels are 0 and no effect above heat 0 is enabled.

### 9.2 Runtime acceptance (implementation issue)

1. Fresh AP save, login: `heatRecord.currentLevel == MaxLevel`; `availableMode` contains
   Normal/Master/Expert; `CurBattleMode == Expert`; `DB.Heat` shows the forced max selection.
2. Lobby pedestal: the heat menu is read-only; switching modes does not change the heat selection;
   no `SaveCurHeat` request is sent; a mode change (soft lock) is mirrored to the DB.
3. Start an Expert run: `baseInfo.mode == Expert`, `baseInfo.heat == cap`,
   `baseInfo.isExpertModeOn == true`, `maxPhase == 6`; the first room shows the expected heat
   debuffs/buffs.
4. Receive a regulator mid-run: the current `baseInfo.heat` is unchanged; after the run, the next
   run's selected sum is `<= cap - step`, and the DB/read-only menu shows the new target.
5. Ten copies: next run has `heat == 0` but is still Expert (`maxPhase == 6`).
6. Soft lock: select Normal and start a run; it uses `1001` (or `1000` if the newbie condition is
   still active), `maxPhase == 4`, no heat. The clear is zone 4.
7. Restore a run: the baked `baseInfo.heat`/`mode` are unchanged; a pending regulator applies only
   to the next run.
8. Existing save/adoption: no ledger → copies 0 (max), no free comfort; the next `index: 0`
   replay rebuilds the count; the save's heat record is not converted into items.
9. Expert buffs: only unlocked buffs are enabled; no currency is spent by the mod; the run's
   `currentExpertMode` matches the expected list.
10. Save round-trip: `ManualSave`, relaunch, the forced state is re-applied; no
    `BreedDungeonFinished`/`HeatConf`/`HeatPunishConf` errors in `LogOutput.log`.
11. Heat reward audit: a max-heat clear does not grant `4001/4091/4092` (or the reward is
    suppressed/firewalled).
12. Hard-lock variant (only if enabled): Normal/Master are locked in `HeatChooseDifficulty`; the
    goal tests are updated to Zones 2–6.

### 9.3 Generation tests (world side)

* `forced_max` / no difficulty items: the #38 100-seed tests are unchanged; `accessibility: full`
  is valid because Master/Expert are available from the start.
* `progressive`: the regulator is `useful`; the item count stays equal to the location count
  (`T+F` absorbs the 10 copies); the sphere bands are unchanged because no location depends on it.
* `locked_expert` (not V1): the goal test must prove 3 clears with Zones 2–6; `minimal` must
  guarantee it; all sphere bands are re-measured (issue #44 harness).
* `mode_ladder` (V2): the goal test must prove the OR path and `can_use_normal/master`.

## 10. Open questions / owner decisions

1. **Hard vs soft mode lock.** Recommendation: soft (default Expert, modes available) to keep
   #38's zone-4 goal. Hard lock is a separate option with a #38 amendment.
2. **Difficulty items in V1?** Recommendation: no (360 pool frozen); V1.1 `progressive` with 10
   Heat Regulators. If yes, replace 10 traps and publish the slot_data switch.
3. **Classification.** Recommendation: `useful`, not `progression`; if the owner wants the ladder
   to gate the goal, use the `mode_ladder` and update #38.
4. **Starting comfort.** Recommendation: 0 copies in V1.1 by default; precollect 1–2 only after
   playtesting proves the first Expert run is not survivable.
5. **Expert buffs.** Recommendation: enable only unlocked buffs; `force_all_expert_buffs` is a
   debug/owner option with an economy leak.
6. **Heat rewards.** Audit `HeatRewardConf` resources; suppress/firewall anything AP controls.
7. **Exact table values.** `levelMaxSanMap`, per-row `maxLevel`, and the `san` gaps must be dumped
   at runtime before the ladder is finalized; the algorithm is cap-driven, not hard-coded.
8. **Mobile/console.** V1 is PC; the read-only path must be ported or disabled on other platforms.
9. **Normal assist levels.** If Normal stays selectable, decide whether AP also locks its Assist
   levels (a second comfort axis) or leaves them vanilla. They are separate from heat and do not
   affect the current logic.

## 11. Remaining unverified / out of POC scope

The throwaway POC (§12) was run and accepted by the owner on 2026-11-25. The following are still
not covered by the POC or need a production implementation:

* The real AP item stream (`bbee_ap` ledger) and world `slot_data` contract; the POC uses a config
  state file and session hotkeys.
* A regulator received during a run (the POC models the count before entry; mid-run deferral is
  still the production rule), an Expert clear, and the full heat-reward audit.
* The exact `levelMaxSanMap`/`HeatPunishConf.san` values are not in the JS dump; the 100 cap and
  the 10-step ladder are inferred from the 11 `HeatLevelConf` rows, `MAX_HEAT_100` and
  `expertUnlockHeat=50`. Dump the tables before implementation.
* The production read-only `HeatMenu` recipe and its gamepad/mobile/console navigation. The POC
  deliberately uses the editable screen plus save guards so the player can choose a composition.
* The effect of a forced max heat on `HeatRewardConf`, task visibility, scores and 3B is static
  only.
* No world code exists; the `slot_data`/budget contract is a design, not a generated seed.

## 12. POC — `BbEeDifficultyLockPoc` (throwaway)

A throwaway BepInEx plugin was built outside the repository at
`/tmp/opencode/BbEeDifficultyLockPoc` (not committed, like the earlier POCs; DLL SHA-256
`a76acdbc…bfb3c`, JS SHA-256 `17940f14…503e`). It was **validated on the owner's save on
2026-11-25**: the tutorial/lobby seam, pedestal, Expert/Master/Normal modes, editable heat screen,
shared regulator floor, and Save-and-exit validation all behaved as expected. It is a **test
harness**, not the production implementation. It applies the
discovery 06 `Ap/` save namespace first; vanilla saves are never touched. Per the project rule,
the game-override JavaScript lives in `difficulty_lock.js` and is loaded by C# at runtime; the
DLL must be copied together with that file. C# writes `difficulty_lock_state.json` (simulated
items and one-shot hotkey counters) next to them; the JS file polls that state and applies the
lock itself, so no game-override JS is embedded in C#.

### 12.1 What it does

* Skips the tutorial through discovery 04's supported path (`GuideNewbie=1`,
  `NewbieTutorial=true`, `FinishNewbieTutorial` check) at the `GetStatusFromServer` seam.
* Opens the lobby on a 0-run save through discovery 19 §4.7's targeted writes (quests `1–8/61`
  + `2000` to `Reward`, dialogue `30000` finished, `GetQuests` refresh), then patches
  `GuideUtils.GetTotalBreedTimes()` to a client-only floor of 1. It also force-enables the
  `IModeSelect` interactable/`DecorationFloorPlat` (the vanilla check also requires
  `HeatUtil.ModeOpen(Normal)`; Normal is now always open). F4 opens the difficulty menu directly
  as a fallback. If a tutorial battle is already active, it calls the game's
  `BattleTutorial.SkipTutorial()`.
* Forces `heatRecord.currentLevel` to `HeatLevelConf.All.length - 1`.
* Normal, Master and Expert are complete from the start. Master floor is
  `min(50, Expert floor)`, so the regulators are shared (6 copies → Master 40); Expert uses
  `target = round(cap × (10 − regulators) / 10)` (0 copies = max, 10 copies = 0).
* Opens the vanilla **editable** heat screen directly (`HeatMenu.InitHeat`), so the debuff/buff
  configuration is visible (the first POC version used the read-only screen and hid it).
* Defaults the current mode to **Expert** on every login/new save; the mode no longer falls back
  to Normal when the save's `currentMode` is Normal.
* Accepts a heat selection only when its total is at least the preset floor (Expert up to the
  game maximum; Master within its 50 cap). External
  `ModelPlayer.SetHeatLevelAndEffectRecord`, `SaveCurHeat`, and `SaveCurExpertHeat` are
  validated/reapplied; invalid edits are rejected and restored. `F11` deliberately simulates a
  zero-heat save and logs the restore.
* Patches the editable menu's `OnBackClick` (Save and exit): if the current mode is not unlocked,
  it **does not close** and queues `Mode not unlocked: <mode>`; if the Expert/Master total is below
  the minimum, it queues `Minimum heat required: X (current Y)`. Once both checks pass, Save and
  exit closes and persists normally. F1/F2/F3 also reinitialize an already-open heat menu so the
  player can return to Expert from Master.

### 12.2 Simulated item model

The POC has no AP client, so BepInEx config entries stand in for the item stream:

```ini
[Items]
UnlockNormal = true
UnlockMaster = true
HeatRegulators = 0
```

Normal and Master are complete from the start; `UnlockNormal`/`UnlockMaster` can be toggled with
F7/F8 to test the locked-mode Save guard. `HeatRegulators`, `UnlockNormal` and `UnlockMaster` are
reset to their defaults on **every launch** so a previous test does not silently change the start.
Hotkeys: **F1/F2/F3** select Expert/Master/Normal, **F4** open the difficulty menu directly, **F5**
reload config, **F6** +1 regulator (shared), **F7/F8** toggle Master/Normal unlock, **F9** reapply,
**F10** reset regulators, **F11** simulate an external zero-heat save. The C# side writes
`difficulty_lock_state.json` next to the DLL; the JS loop polls it and applies the state, so the
C# code contains no inline game-override JS.

### 12.3 Expected results

* Defaults: new saves/logins start in Expert; the terminal opens the editable heat configuration
  screen directly. Expert starts at the preset (expected 97 from cap 100); Master starts at its
  50 floor.
* The player can redistribute/make harder any valid Expert total at or above the floor (up to the
  game maximum). Master uses the shared floor (`min(50, Expert floor)`): 6 regulators → 40..50.
  Save and exit below the minimum keeps the menu open and shows `Minimum heat required`.
* Locked-mode Save and exit (e.g. Master locked with F7) also keeps the menu open and shows
  `Mode not unlocked: Master`; F1/F2/F3 reinitialize an open menu so Expert is reachable again.
* F6: the shared floor moves one step lower per regulator; F10 returns to max.
* F1/F2/F3: Expert/Master/Normal are available; the run uses `1002` / `1001` for Master/Normal.
* F11: with 0 regulators `blocked external heat total ...` followed by the restored preset; with
  10 regulators zero is a valid composition (accepted).
* A run started with 0 regulators has `baseInfo.heat == cap`; a regulator received mid-run only
  applies to the next run.

### 12.4 What the POC does not prove

* It uses config entries, not real AP item receipts; the `bbee_ap` ledger count path is still the
  production design.
* It does not grant a character, so a run test needs an existing AP save with at least one actor.
* It does not test the real world's budget/`slot_data` contract, heat rewards, or a full Expert
  clear.
* The exact table values are read from the live `Xlsx` tables, but the POC's deterministic
  priority is a simple “largest removable `san`” rule, not the final `difficulty.json` priority.

### 12.5 Runtime findings to carry into production

The POC was iterated against the user's real save; these findings are the part static analysis
could not provide.

1. **The pedestal is disabled by two independent checks.** `BattleLobbyLockSwitch.RefreshStage`
   reads `GetTotalBreedTimes()` **and** `HeatUtil.ModeOpen(EBreedDungeonMode.Normal)`. Patching only
   the run count still leaves `InteractableObj.enabled=false` when Normal is locked. The POC
   force-enables the `IModeSelect` interactable and `DecorationFloorPlat` after every refresh;
   production should either keep Normal available or patch this check explicitly.
2. **Tutorial/lobby unlock must run before the lobby is built.** `GetStatusFromServer` is the
   correct seam; a late installation must also call `BattleTutorial.SkipTutorial()` if the tutorial
   battle is already active. The POC's C# runner re-evaluates the external JS every 2 seconds as a
   fallback, and resets its tutorial/lobby flags on a new save. A first install during an active
   tutorial may require one restart.
3. **The read-only heat menu hides the configuration.** `InitHeatMenuReadonlyManual` binds only the
   back button, so the “adjust/detail” action is unbound. For a test POC the editable
   `HeatMenu.InitHeat` screen is the right surface; enforcement belongs in the model/save guards,
   not in a disabled UI.
4. **Do not inherit `player.GetDungeonMode()` for the default.** On a new save it is Normal; the
   first POC run opened in Normal. Selected mode must default to Expert and be reset on login/new
   save.
5. **`GetBreedDungeonRecord()` returns a new object on every call.** A record-identity “save
   changed” check therefore fires every tick and caused a reset loop. `baseInfo` identity was also
   unstable. The POC now resets on the `GetStatusFromServer` login seam and does not use per-tick
   object identity.
6. **POC state must not persist silently.** A previous test left `HeatRegulators = 10`, so the next
   launch started at the wrong floor. The POC resets regulators and mode flags to their documented
   defaults on every launch; F6/F7/F8 are session-only.
7. **The regulator is a minimum floor, not a ceiling.** The owner explicitly wants to redistribute
   options and make the run harder (e.g. add enemy HP). Expert accepts any total at or above the
   preset floor up to the game maximum; Master is bounded by its 50 cap. This is the key design
   change from “cap” to “floor”.
8. **Regulators are shared between modes.** After the first five copies lower Expert to 50,
   further copies lower Master too: 6 copies give Master a 40 floor (40..50 allowed). Master is
   not fixed at 50 once the shared floor passes it.
9. **Save-and-exit must validate before closing.** `ModelPlayer.SetHeatLevelAndEffectRecord` alone
   runs after the menu decides to close. The POC patches `HeatMenu.OnBackClick`: an invalid heat
   total or a locked mode keeps the menu open and shows a native toast
   (`Minimum heat required: X` / `Mode not unlocked: <mode>`); only a valid save calls the original
   close/save path.
10. **Saving must not rewrite the viewed mode.** The save wrappers called `applyAll`, which reset
    `DB.Heat.CurBattleMode` to the stale selected mode (Master) before `OnBackClick` read it; F2 →
    Expert tab → Save therefore closed in Master. While the menu is open, no-desired-mode
    `applyAll` calls now preserve the DB/menu mode; the explicit `SwitchBattleModeStatus` call sets
    the final mode.
11. **The live table's maximum selectable sum is 97, not 100.** The cap is 100, but the selected
    punish rows sum to 97. The POC uses the actual preset (`97` at 0 regulators) as the minimum and
    shows the actual value in the toast; do not assert `baseInfo.heat == 100` in production.
12. **The C#/JS split works.** The override JS lives in `difficulty_lock.js`; C# only loads it and
    writes `difficulty_lock_state.json` for hotkeys. The JS owns the 500 ms state loop, so the C#
    code contains no inline game-override JS (project rule).

The POC was removed from the game after validation; source and README remain outside the
repository.
