# Zone location watcher (issue #81)

> Issue: [#81](https://github.com/Magelon-png/BBEeArchipelagoMod/issues/81).
> Discoveries: [`../discovery/07-zone-completion.md`](../discovery/07-zone-completion.md)
> §3–§8, §13; [`../discovery/24-archipelago-locations.md`](../discovery/24-archipelago-locations.md)
> §3, §12.4.
> Dependencies: #70 (JS runtime/event bus), #72 (check sending), #73 (`slot_data`),
> #74 (ledger), #78 (uses the same module for the access gate).

A zone is a run depth level, not a room and not a whole dungeon. Clearing depth `n` with
character `A` checks `bbee_<A>_zone_<n>`. The signal is the live
`curPhaseInfo.finished` flag: it flips when the last room is finished (no reward pending)
or when its reward is picked. The save has no per-zone record and the previous phase
object is scrubbed when the next phase opens, so completion must be observed live.

## Files

| File | Responsibility |
|---|---|
| `Zones/ApZoneCatalog.cs` | The frozen 102 V1 zone keys (`bbee_<actor>_zone_<n>`, 17 actors × 6). Pure; advertises the handled keys for #73 drift. |
| `Zones/ApZonePolicy.cs` | Pure zone rules shared with #78: zone 1 free, transition/restore decision table, canonical set and arm signature. Unit-tested. |
| `Zones/ApZonesBridge.cs` | C# wrapper for `zones.arm` / `zones.state`; parses the completion list and run facts. |
| `Zones/ApZonesWatcher.cs` | 1 Hz scheduler and the only location sender. Sends on the `Zone` event drain and re-sends the module's completion list as the fallback. |
| `js/bbee_zones.js` | The game override: observe-only wrappers, the emit function and the `(#78)` access gate. |
| `Runtime/ApRuntimeHost.cs` | Forwards drained `Zone` events to `ApZonesWatcher.HandleEvent` before the UI consumer. |
| `Items/ApItemApplier.cs` | `ZoneAccess` exposes the zones derived from the progressive copy count (used by the gate; the watcher itself does not need it). |

## Observed seams

`js/bbee_zones.js` installs five idempotent wrappers. Four are observe-only and **never
change a return value**:

1. `BattleBreedRun.prototype.RequestFinishStageData` → after resolve, check
   `curPhaseInfo.finished` (the no-reward phase completion).
2. `BattleBreedRunUtil.RequestSelectBlessReward` → after resolve, check `finished` (this is
   where a reward-gated phase flips).
3. `BattleBreedRunUtil.RequestEnterNextPhase` → snapshot the previous phase *before* the
   call (the next-phase response scrubs it), emit, then call the original.
4. `BattleBreedRun.FinishPhase` → emit as a backstop before the gate/vanilla path.
5. `zones.state` (1 Hz) runs the same emit function with `source=poll`.

The poll reads `BattleBreedRun.SilentInstance` only. The sibling `Instance` getter
`console.assert`s that a run exists, so touching it in the lobby/result screen logs
`BattleBreedRun not initialize. Call CreateBattleBreed() firts.` every second; the
registries use `SilentInstance` (null outside a run) and return early.

The emit function is idempotent per `(actorId, phaseIndex)` for the session. The AP client
and the server's checked set are the reconnect/reload authority; a re-emission after a
save load is harmless and never duplicates a check server-side.

## Exclusions

Only an individual Breed run emits:

* `BattleBreedRun.SilentInstance` is created by the individual run class (`Instance` is
  used as a fallback);
* the live battle dispatch key must be `GamePlay/Battle/BattleBreed` when it is available.
  Co-op (`BattleCoopBreed`) and Team (`BattleTeamBreed`) are excluded even if a base
  singleton leaks.
* the module is inert while AP is disarmed, so a vanilla save emits nothing.

## Sending

`Zone` event JSON for a completion:

```json
{"outcome":"completed","actorId":100101,"phaseIndex":2,"theme":123,
 "dungeonId":1001,"maxPhase":4,"source":"reward"}
```

`ApZonesWatcher` resolves `bbee_<actor>_zone_<n>` through `slot_data.location_ids` (never
guesses an id), calls `IApClient.CheckLocation`, and claims the key. A false answer while
connected means "already checked/pending"; a disconnected client leaves the key unclaimed
so the 1 Hz `zones.state` fallback retries. This keeps the queued-check behaviour of #72.

The same `Zone` family carries the #78 forced-loss event; the watcher ignores anything
whose `outcome` is not `completed`.

## Diagnostics

F1/startup prints `zones=…`:

* `armed`, `patched`, `patchParts` (`finishStage,reward,enterPhase,finishPhase,stageInit`);
* the pushed `zones=[…]` set;
* the live `run=actor/dungeon/phase/idx/theme/max/finished/class`;
* `emitted`, `completed` and `sent` (checks queued this session);
* the gate fields (`forced`, `lastZone`, `lastFrom`, `lastSource`, `pending`);
* `errors`, `lastAction`, `lastError`.

Each queued check logs `zone check queued actor=… phase=… location=… source=… dungeon=…
theme=… maxPhase=…`.

## Acceptance checklist

- A full Normal run emits zones 1–4 once each; a Master run emits zone 5; an Expert run
  emits zone 6 (mode and difficulty are metadata only).
- A no-reward phase, a reward phase and the final phase all emit.
- Restoring after a clear adopts the finished final phase once; no duplicate.
- Death mid-phase does not emit the unfinished phase; already-finished zones stay checked.
- Reconnect after checks does not re-send; queued checks are sent once.
- A different character's zones are independent.
- Co-op/Team Breed emits no zone events.
- The wrapper path and the 1 Hz poll never double-emit the same `(actor, phase)`.

## Verification

- `dotnet test`: 220 passed (catalog/policy/handler cases; see #78 for the gate table).
- Debug/Release: 0 warnings / 0 errors.
- `node --check js/bbee_zones.js`: OK.
- Node mock harness: completion on reward/finish/enter-phase/poll, dedupe, restore
  adoption, individual-only exclusion and the disarmed path.
- In-game evidence: recorded in the #78 test pass (same module and run).
