# Discovery 41 — Where a run's baked Entropy lives

> Follow-up to [#149](https://github.com/Magelon-png/BBEeArchipelagoMod/issues/149) and the
> 2026-12-07 in-game report tracked in
> [#174](https://github.com/Magelon-png/BBEeArchipelagoMod/issues/174): on seed `68227753734093952680` (`total_clears`, `minHeat: 10`)
> the owner cleared Advanced + **11** Entropy with Es (`103401`), the clear location was
> sent, but the F2 goal stayed `0/2`. The clear log read `heat=0`.
>
> **Goal:** find the value a live run actually bakes and read it from the right object.
>
> **Status:** code-read against the extracted JS dump of game `1.1.2.147452.0`, plus the
> 3.2.3 BepInEx log evidence below.

## 0. Answers at a glance

| Question | Answer |
|---|---|
| Where is the run Entropy baked? | `ModelBreedDungeon.BreedDungeonEnter → initHeatInfo(selectRecordMap, effectSwitchMap)`: `baseInfo.heat += HeatPunishConf.Get(id, level, conf.mode).san` for each nonzero selected row. |
| Is that the client `BattleBreedRun.dungeon`? | **No.** `BattleBreedRun.dungeon` is `enterData.dungeon`, a fresh `STBreedDungeon` created in `BattleBreedRun.Init()`. |
| Does the client copy receive `heat`? | **No.** `BreedPrepareUI` calls `StartPrepareData(req, res, null)`; `SetStartData` copies `currentPhase`, `phaseInfo`, `resourceCount`, `functionInfo`, `isExpertMode`, `currentExpertMode`, … but not `heat`. The enter response does not carry heat either. |
| When does the client copy have a real heat? | Only on restore: `RestoreFromHalfWay` / `NotifyServerForRestore` assigns the loaded dungeon (`enterData.dungeon = <loaded STBreedDungeon>`). |
| Verdict | Read `Server/Model/BreedDungeon → ModelBreedDungeon.Instance.baseInfo.heat` for the live run; keep `run.dungeon.baseInfo.heat` as the restore/legacy fallback. |

## 1. The bake

`server/model/breeddungeon.js`:

```js
BreedDungeonEnter(e, t) {
  // ...
  initHeatInfo(e.selectRecordMap, e.effectSwitchMap);
}

initHeatInfo(record, effects) {
  var map = this.conf.mode == EBreedDungeonMode.Expert
    ? record.expertPunishLevelMap
    : record.punishLevelMap;
  for (var [id, level] of Object.entries(map)) {
    if (level != 0) {
      var row = HeatPunishConf.Get(parseInt(id), level, this.conf.mode);
      if (row) { this.baseInfo.heat += row.san; /* ... */ }
    }
  }
  // effects only set booleans; they add no heat
}
```

`this` is `ModelBreedDungeon.Instance` (`BreedDungeon_1.ModelBreedDungeon.Instance.BreedDungeonEnter(e, n)`
in `server/views/dungeon.js`), so the authoritative value lives on the server model. The
selected map itself comes from `ModelPlayer.GetHeatSelectRecord()`
(`heatRecord.selectMap`), which `HandleApiBreedDungeonEnter.post` overwrites the request with
for `Master`/`Expert`.

## 2. Why the client copy stays 0

`gameplay/battlebreedrun/battlebreedrun.js`:

```js
Init() { this.enterData = { dungeon: new STBreedDungeon, phaseInfo: null }; /* ... */ }
get dungeon() { return this.enterData?.dungeon; }
```

`window/breedprepareui.js` (single-player):

```js
var i = BattleBreedRun_1.default.StartPrepareData(r, e.res, null);   // third arg = null
```

`SetStartData(e, t, a)`:

```js
e && (baseInfo.id = e.breedDungeonId, baseInfo.mode = e.mode, baseInfo.factorActorUid = e.factorActorUid)
t && (actorInfo.fesActor = t.fesActor, baseInfo.currentPhase = t.currentPhase,
      resourceInfo.count = t.resourceCount, functionInfo = t.functionInfo,
      baseInfo.isExpertModeOn = t.isExpertMode, baseInfo.currentExpertMode = t.currentExpertMode,
      phaseInfo = t.phaseInfo, inheritAttrDelta = t.attrDelta, potentialCanRefreshCount = ...)
a && (this.enterData.dungeon = a)                                     // never reached
```

The enter response (`ApiBreedDungeonEnter.post.res`) has `phaseInfo`, `fesActor`,
`currentPhase`, `attrDelta`, `resourceCount`, `functionInfo`, `isExpertMode`,
`currentExpertMode`, `potentialCanRefreshCount` — no heat. So a run started in this session
reports `dungeon.baseInfo.heat == 0` forever.

Restore is the exception: `NotifyServerForRestore` and `RestoreFromHalfWay` assign the
loaded dungeon object, so `baseInfo.heat` is the saved baked value.

## 3. The 3.2.3 log evidence

Seed `68227753734093952680`, plugin 3.2.3, game last started at log line 51732 (so both runs
were started live, no restore):

```text
54018 [AP:Difficulty] ... selected=master:11/expert:0 ... run=True
55646 [AP:Clear] clear actor=103401 dungeon=1002 phase=5/5 mode=2 heat=0 ... runSeq=2
55647 [AP:Clear] goal clear actor=103401 mode=2 heat=0 qualified=False
      (goal total_clears, min=advanced, minHeat=10)
```

`selected=master:11` is `recordTotal(heatRecord.selectMap.punishLevelMap)` — the same map
`initHeatInfo` bakes — so the run really was 11 Entropy. The `0` came from the client copy.

Why the earlier `heat=61` clear looked fine: that run was restored across the restart at log
line 50313 (`SceneFight` was unloading), so the client copy *was* the loaded dungeon.

## 4. Fix

`js/bbee_clear.js` v4 `heatOf`:

1. `ModelBreedDungeon.Instance.baseInfo.heat`, guarded by `baseInfo.id == run.dungeonId`
   (and `baseInfo.mode == run.modeId` when known) so a stale model is never read;
2. fallback `run.dungeon.baseInfo.heat` for restore/legacy;
3. cache the first successful read on the run object (`__bbeeClearHeat`/`...Source`): the
   completion is usually poll-detected, and the poll can run after the player left the
   result screen and the server model was cleared;
4. the completion and the F1 run row publish `heatSource=model|run`.

No C# calculation change: `ApClearWatcher` still queues the completion with the Heat it
receives and `ApClearPolicy.IsQualified` is unchanged; the bridge only exposes the new
source in the log/`clear=` row.

## 5. Limitation

The ledger does not persist a per-clear heat, so a clear recorded with `heat=0` before this
fix cannot be repaired automatically. It has to be replayed. A future improvement could
store the heat (or the source) in `pendingGoalClears`/a clear history, but that is a ledger
schema change and was not needed for the fix.
