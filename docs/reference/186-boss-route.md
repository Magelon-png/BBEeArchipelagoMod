# Per-run zone boss route (#186)

At the start of an **AP-armed individual Mind Training session**, the mod computes the
complete zone 1–4 boss route and pins it for the whole run. Vanilla picks each `Boss` room's
stage when that room is about to be entered; after this change the route is fixed at session
start.

This is a client-only gameplay change. It adds no item, location, `slot_data` field, schema
or catalog change.

## Scope

- Individual Mind Training sessions only: the prepared-phases model belongs to a
  single-player dungeon (`BreedDungeonConf.tag == "single"`; the newbie tutorial is also
  accepted) and AP must be armed. Vanilla/offline play and Co-op/Team are untouched — the
  compute path gates on the dungeon tag, and **the pin path applies the same gate**
  (`adoptRoute` refuses any model whose `conf.tag` is not `single`/`newbie`), because the
  Co-op/Team second model inherits the wrapped `randomStageIdx`.
- Zones **1–4** only: the two-boss pool of each zone, including the optional zone-3
  Gearhulk when its theme branch is selected.
- **Excluded:** Susanoo (`503301`), Take-Mikazuchi (`503601`) and Izanami (`503401`). The
  phase 5/6 Alpha/Expert final phases keep vanilla behavior and are never part of the
  pinned route.

## Computation

`js/bbee_bosses.js` wraps `ModelBreedDungeon.prototype.BreedDungeonEnter` post-call, after
`fillPhase()` has built every prepared phase. For each zone 1–4 `Boss`/`FinalBoss` room it
reads the room's `BreedDungeonRoomConf` row (applying the native `PhemeReplace` pass) and
reproduces `randomStageIdx` for the boss branch:

```text
Boss room: candidates = mustStageList rows (stageList when mustStageList is empty)
FinalBoss room: candidates = stageList rows (mustStageList when stageList is empty)
remove bosses already killed in the run
rng = PseudoRandomGenerator(seed * phaseIndex)
rng.ShuffleArray(candidates); chosen = rng.RandomChoice(candidates)
```

The pool order mirrors vanilla's boss branch (`ModelBreedDungeon.randomStageIdx`): the
room-placement call passes a "no Boss room placed yet" flag, so the **first** Boss room of
a phase rolls `mustStageList` and only falls back to `stageList` when that list is empty;
a `FinalBoss` room is placed through the plain call and rolls `stageList` first.

`phaseIndex` mirrors `this.phases.length` at the boss-room boundary. A positive
`baseInfo.seed` is used directly. In this build single-player `baseInfo.seed` is 0
(discovery 40), so the route is generated from the run's start timestamp and the
mod-owned run key; the persisted route, not the seed, is what survives a reload.

The phase-3 theme branch is player-chosen. The route stores one entry per theme row of the
phase; the selected theme uses its own entry, so the boss is still fixed before the room is
entered. F2 lists the distinct names of that zone's entries.

## Pin

`ModelBreedDungeon.prototype.randomStageIdx` is wrapped. When an armed route has an entry for
the live `(phase, stageIndex, roomType, theme)`, and the entry's stage key is one of that
room's `stageList`/`mustStageList` candidates, the wrapper returns the pinned stage key
(with the native mobile `_M` suffix) instead of calling vanilla. Any other room and any
unpinned state falls through to the original method.

## Persistence

The route is committed synchronously through `ApJsBridgeResult.BossRouteCommit` (a
`BossRoute` event is the fallback when the injected type is not visible). C# validates every
entry in `ApBossRouteUpdate` and stores `bossRoute` in the `bbee_ap` save ledger:

```json
{
  "runId": "run-1700000000-100101-872297698",
  "actorId": 100101,
  "dungeonId": 1001,
  "modeId": 1,
  "seed": 12345,
  "entries": [
    { "phase": 1, "stageIndex": 5, "roomType": 6, "theme": 111,
      "stageIdx": "Stage01/boss_mountain", "bossId": 350601, "name": "Watcher" }
  ]
}
```

The game has **no stable cross-restart run id**: `baseInfo.seed` is 0 for single-player
and `baseInfo.beginTimestamp` is rewritten on load and after every room (discovery 40).
The module therefore generates a mod-owned run key (`run-<timestamp>-<actor>-<random>`)
when the session starts, commits it with the route and reuses it on restore. `bosses.arm`
pushes the persisted route; the JS module adopts it without comparing it to an unstable
game field. A new session always computes a new key and replaces the old route before any
boss room can be entered. The arm scope (`seed|slot|saveGeneration`) clears a route left
in memory when the save changes.

## Surfaces

- F1 `bosses=` adds `routePatched=… route=<source>/<runId>/entries:N` and the module snapshot
  carries every pinned entry.
- F2 has a **Bosses** tab. It shows `Zone N: <boss name>` for zones 1–4, joins distinct
  names when a phase has theme alternatives, and shows a waiting row before the first armed
  session.

## Files

| File | Responsibility |
|---|---|
| `js/bbee_bosses.js` (v6) | Route computation, `randomStageIdx` pin (individual sessions only), commit/fallback, snapshot. |
| `Bosses/ApBossRoutePolicy.cs` | Pure range checks, arm signature and F2 grouping. |
| `Bosses/ApBossRouteUpdate.cs` | Pure parser for the JS route payload. |
| `Items/ApItemLedger.cs` | `bossRoute` persistence. |
| `Items/ApItemApplier.cs` | `ApplyBossRoute` / `BossRoute` accessor. |
| `Bosses/ApBossesWatcher.cs`, `ApBossesBridge.cs` | Route in the arm plan and F1 snapshot. |
| `UI/ApProgressPolicy.cs`, `ApProgressScreen.cs` | Bosses tab and rows. |
| `Data/ui_strings.json` | Tab/rows copy (v20). |

## Tests

- `BossRoutePolicyTests`: parser ranges/dedupe, signature, F2 grouping and the mod-owned
  `run-<timestamp>-<actor>-<random>` key shape.
- `tools/js-tests/tests/boss_route.test.js`: session-start computation, a session that
  starts before the first arm, pinned `randomStageIdx`, vanilla fallback when disarmed,
  persisted restore without a new start, a full restart from a fresh JS environment, a
  save switch clearing the old route, a new session replacing the old route, zones 1–4
  only, determinism, theme-specific entries, a Co-op/Team model keeping the vanilla roll,
  and the vanilla `mustStageList`/`stageList` pool order per room type.
- `ItemLedgerTests`: `bossRoute` round-trip.
- `ApProgressPolicyTests`: four-tab order and the Bosses UI strings.
