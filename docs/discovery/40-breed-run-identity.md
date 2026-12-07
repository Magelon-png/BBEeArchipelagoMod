# Discovery 40 — A stable run identity for `total_clears`

> Follow-up to [#149](https://github.com/Magelon-png/BBEeArchipelagoMod/issues/149) and the
> 2026-12-06 in-game report: a completed Hakumen Advanced run was detected by the 1 Hz
> poll (`adopted=True`, `runId=-`) and its first clear did not advance `total_clears`.
>
> **Goal:** find a value in the game's run data that survives a save/reload and identifies
> one single-player run, so the ledger can dedupe `total_clears` without the conservative
> actor-only fallback.
>
> **Status:** code-read against the extracted JS dump of game `1.1.2.147452.0`; no in-game
> write test was needed because the field is never populated.

## 0. Answers at a glance

| Question | Answer |
|---|---|
| Does `dungeon.baseInfo.seed` exist? | Yes: `STBreedDungeon.BaseInfo.seed`, protobuf field 23, `uint32` (`gen/pbdef.js`). |
| Is it populated for a single-player run? | **No.** The client's `ApiBreedDungeonEnter.req` has a `seed` field, but `window/breedprepareui.js` never sets it; the server copies the unset/0 value into `baseInfo.seed`. |
| Does the room generator use it? | Only when it is nonzero. `PseudoRandomGenerator(seed)` falls back to `Math.random() * NOAH.GameTime.utc` for a falsy seed and never writes the fallback back. |
| Does the client run object see the server seed? | **No.** `BattleBreedRun.dungeon` is `enterData.dungeon`, a local `STBreedDungeon`; `Init()` creates it and `SetStartData` copies `id`, `mode` and `factorActorUid` only. The enter response has no `seed` field. |
| Is there another stable id? | No. `beginTimestamp` is a Unix time updated on load and after every room; `roomId` is also left unset by the enter request; `DB.BreedDungeon.Value` is null for a new run and carries the same 0 seed on restore. |
| Verdict | The seed field is dead for single-player in this build. A stable cross-restart run id does not exist in the game data. |

## 1. The protobuf field

`gen/pbdef.js` declares `STBreedDungeon.BaseInfo` with:

```js
BaseInfo.prototype.seed = 0;
// decode
case 23: o.seed = e.uint32(); break;
// toObject
if (null != e.seed) t.seed = e.seed >>> 0;
```

It is a plain `uint32`, not a `Long`, so `String(seed)` in the mod would be safe if the value
were ever set. The default is `0`.

## 2. Why the client never sets it

### 2.1 The enter request

`server/struct/clientrequeststruct.js` defines the request and response:

```js
ApiBreedDungeonEnter.post.req = { breedDungeonId, mode, actorId, factorActorUid,
  forceSelectTheme, seed, selectRecordMap, effectSwitchMap, assistLevelMap, roomId, ... }
ApiBreedDungeonEnter.post.res = { phaseInfo, fesActor, currentPhase, attrDelta, ... }
```

`seed` exists on the request but not on the response. `window/breedprepareui.js` builds the
request as:

```js
r.actorId = DB.TeamData.Value.seed.server.id;   // the selected character, not the run seed
r.factorActorUid = []; r.mode = a.mode; r.breedDungeonId = t;
```

It never assigns `r.seed`. The server's `HandleApiBreedDungeonEnter.post(e)` also does not
fill it before calling the model.

### 2.2 The server model

`server/model/breeddungeon.js` `ModelBreedDungeon.BreedDungeonEnter(t, e)` starts with:

```js
this.clear();
this.baseInfo.id = t.breedDungeonId;
this.baseInfo.mode = t.mode;
this.baseInfo.seed = t.seed;   // undefined/0 because the request never sets it
```

So the server's own `baseInfo.seed` is `0` for a single-player run.

### 2.3 The generator hides it

`server/serverutils.js`:

```js
class PseudoRandomGenerator {
  constructor(e) { this.seed = e || Math.round(Math.random() * Number(NOAH.GameTime.utc)); }
```

The generator is random when the seed is falsy, but the fallback is **local to the
generator**; it is never written back to `baseInfo.seed`. That is why runs are random even
though the persisted seed is `0`.

### 2.4 The client run object

`gameplay/battlebreedrun/battlebreedrun.js`:

```js
Init() { this.enterData = { dungeon: new pbdef.STBreedDungeon, phaseInfo: null }; ... }
get dungeon() { return this.enterData?.dungeon; }
SetStartData(e, t, a) {
  this.enterData.dungeon.baseInfo.id = e.breedDungeonId;
  this.enterData.dungeon.baseInfo.mode = e.mode;
  this.enterData.dungeon.baseInfo.factorActorUid = e.factorActorUid;
  // seed is not copied
}
```

`RestoreFromHalfWay`/`NotifyServerForRestore` replace `enterData.dungeon` with the saved
`breedDungeonInfo`, whose `baseInfo.seed` came from the same 0 value. `DB.BreedDungeon.Value`
is the same server object on restore and is explicitly set to `null` before a new run
(`window/breedprepareui.js`).

## 3. Other candidate identities

| Candidate | Why it is not a run id |
|---|---|
| `baseInfo.beginTimestamp` | A `uint32` Unix time set at enter and **updated** by `BreedDungeonLoad` and every `BreedDungeonRoomFinish`; it changes during the run. |
| `baseInfo.roomId` | The enter request also leaves it unset; it is not a run identity. |
| `baseInfo.useTime` | Accumulates room time; changes on every room. |
| `baseInfo.phases` / `roomRandomed` / `selectedPotential` | The room layout is deterministic from the (unpersisted) generator seed; a hash is possible in principle but changes with progress and is not an id. |
| `DB.BreedDungeon.Value` | Null for a new run; on restore it carries the same 0 `seed`. |
| `Player` save `finishTimes`/`finishIds[]` | Per-actor aggregates, not one run. |

## 4. What the mod does now

Because no stable game id exists:

- `js/bbee_clear.js` v3 emits the per-run-object `runSeq` (already used for the JS re-arm
  dedupe) in the completion, the event and the snapshot. It also marks a run `restored` when
  it was already resolved at its first observation this session; a run first seen mid-run is
  live even when the 1 Hz poll detects its final finish.
- C# `ApClearPolicy.CompletionKey` uses `run:<runId>` when the game ever exposes one, else
  `seq:<runSeq>`. `ApClearWatcher` dedupes the 1 Hz snapshot and the drained JS event with
  this key, so the same run cannot be recorded twice in one session.
- `ApClearPolicy.GoalClearIsReplay(restored, actorWasAlreadyRecorded)` counts a live poll
  finish (including a same-character repeat) and a restored first clear, and rejects a
  restored replay of an already-recorded actor. A pre-3.2.3 ledger whose adopted first clear
  was not counted is repaired once to the declared distinct qualified-actor count.
- **Remaining limitation:** a same-character repeat observed only through the poll **across
  a game restart** cannot be distinguished from a restored run: the run object is new,
  `runSeq` resets, and `clearedActors` already contains the actor. The mod stays conservative
  and does not count it. A live `Quit` completion still counts, because `restored=false`.

## 5. Recommended follow-up (not implemented)

A mod-owned `openRunKey` would close the repeat gap:

1. wrap the run start (`BattleBreedRun.SetStartData` or the successful enter path) and
   generate a key (`Date.now()` + random is enough);
2. persist it in the AP ledger as the currently open run;
3. clear it on a winning, losing or menu quit;
4. on a restore, reuse the persisted key because single-player has only one active run;
5. pass it as the completion `runId` so the existing `LastGoalRun` dedupe and
   `total_clears` repeat counting work.

This needs a run-start hook and careful save-isolation timing (the ledger may still be
loading); it is a separate deliverable, not part of the 3.2.3 patch.

## 6. Evidence map

| File | Evidence |
|---|---|
| `gen/pbdef.js` | `BaseInfo.prototype.seed=0`; decode `case 23: o.seed=e.uint32()`. |
| `server/struct/clientrequeststruct.js` | `ApiBreedDungeonEnter.post.req` has `seed`; `post.res` does not. |
| `window/breedprepareui.js` | Request sets `actorId/factorActorUid/mode/breedDungeonId`, never `seed`. |
| `server/views/dungeon.js` | `HandleApiBreedDungeonEnter.post` calls `BreedDungeonEnter(e, n)` without setting `e.seed`. |
| `server/model/breeddungeon.js` | `BreedDungeonEnter`: `this.baseInfo.seed=t.seed`; `beginTimestamp` updated on load/room finish. |
| `server/serverutils.js` | `PseudoRandomGenerator` falls back to `Math.random()*GameTime.utc` and does not write it back. |
| `gameplay/battlebreedrun/battlebreedrun.js` | `get dungeon(){return this.enterData?.dungeon}`; `Init` creates a local `STBreedDungeon`; `SetStartData` copies no seed. |
| `gameplay/battlebreedrun/battlebreedrunutil.js` | `RequestRestoreBreedFightInfo` sets `DB.BreedDungeon.Value` from `breedDungeonInfo` (same 0 seed). |
