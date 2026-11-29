# Boss location watcher (issue #82)

> Issue: [#82](https://github.com/Magelon-png/BBEeArchipelagoMod/issues/82).
> Discoveries: [`../discovery/08-boss-defeat.md`](../discovery/08-boss-defeat.md) §3–§4,
> §8; [`../discovery/24-archipelago-locations.md`](../discovery/24-archipelago-locations.md)
> §4, §6, §7 and §16.
> Dependencies: #70 (JS runtime/event bus), #72 (check sending), #73 (`slot_data`),
> #81 (shares the room-finish seams).

A boss is a **room**, not an enemy. The room is `Boss = 6` or `FinalBoss = 21`, and the
stable identity is the full `SceneStageBase.BossId` resolved through
`SceneStageBase.RelatedSceneName`. Two V1 location families share one watcher:

| Family | Key | Count | Acceptance rule |
|---|---|---|---|
| Shared zone-5/6 boss | `bbee_boss_<BossId>` | 3 | any character, `roomType` 6 or 21, `BossId ∈ {503301, 503601, 503401}` |
| Per-character zone 1–4 boss | `bbee_<actorId>_zoneboss_<BossId>` | 136 | `roomType = 6`, phase 1–4, `BossId` is one of the eight zone bosses **and** its zone equals the phase |

The world already owns all 139 numeric ids; the mod never allocates or guesses one.

## Files

| File | Responsibility |
|---|---|
| `Bosses/ApBossCatalog.cs` | The frozen 3 shared + 8 zone-boss ids, their zones, the 17 actors and the canonical key format. Pure; advertises the 139 handled keys for #73 drift. |
| `Bosses/ApBossPolicy.cs` | Pure resolution table (`Shared`/`ZoneBoss`/`None`) and the stable arm signature. Unit-tested. |
| `Bosses/ApBossesBridge.cs` | C# wrapper for `bosses.arm` / `bosses.state`; parses the completion list and run facts. |
| `Bosses/ApBossesWatcher.cs` | 1 Hz scheduler and the only location sender. Sends on the `Boss` event drain and re-sends the module's completion list as the fallback. |
| `js/bbee_bosses.js` | The game override: observe-only wrappers, `SceneStageBase` resolution, the emit function and the logging-only cross-check. |
| `Runtime/ApRuntimeHost.cs` | Forwards drained `Boss` events to `ApBossesWatcher.HandleEvent` before the UI consumer. |

## Observed seams

`js/bbee_bosses.js` installs two required observe-only wrappers and one optional logging
wrapper. None changes a return value:

1. `BattleBreedRun.prototype.RequestFinishStageData` → after resolve, scan the current
   phase's rooms for a finished boss room.
2. `BattleBreedRunUtil.RequestSelectBlessReward` → after resolve, re-scan (a safe point
   when the room state settles after the reward).
3. `Server/Model/Player.ModelPlayer.prototype.UpdateDungeonBossRecord` → logging only
   (`boss record dungeon=… stageIdx=… bossId=… family=…`). It is **never** a primary
   signal and never adopts a check.
4. `bosses.state` (1 Hz) runs the same scan with `source=poll`.

The scan walks `curPhaseInfo.rooms` for rooms with `finished === true`; it does not rely on
`currentRoom`, which returns `null` once the phase is finished. Previous phase objects are
scrubbed by the game, so only the live phase can be adopted.

### `stageIdx` is a string

`room.stageIdx` is a stage key such as `Stage05/boss_sueam`, not an integer. Passing
`parseInt(stageIdx)` to `SceneStageBase.Get` resolves nothing (discovery 24 §4.3). The
module passes the raw key and follows `RelatedSceneName` when non-empty, then reads the
full `BossId`.

## Exclusions

Only an individual Breed run emits:

* `BattleBreedRun.SilentInstance` must exist;
* the live battle dispatch key must be `BattleBreed` when it is available. Co-op
  (`BattleCoopBreed`) and Team (`BattleTeamBreed`) are excluded even if a base singleton
  leaks;
* the module is inert while AP is disarmed, so a vanilla save emits nothing.

The 8-boss zone whitelist excludes Reki (`353201`), Nine the Phantom (`503701`), the
zone-5 bonus pool and every other `Boss` room. A zone boss found in a different phase (for
example Sweeper in phase 4) is ignored because the phase must equal the boss's zone.
Ordinary phase bosses never resolve to a **shared** key.

## Sending, dedupe and adoption

A `Boss` event carries:

```json
{"outcome":"completed","actorId":100101,"dungeonId":1001,"phaseIndex":1,
 "maxPhase":4,"stageIdx":"Stage01/boss_mountain","bossId":350601,"family":3506,
 "roomType":6,"modeId":1,"finished":true,"source":"finishStage",
 "key":"bbee_100101_zoneboss_350601"}
```

`ApBossesWatcher` re-validates the facts with `ApBossPolicy`, resolves the key through
`slot_data.location_ids`, calls `IApClient.CheckLocation`, and claims the key. A false
answer while connected means "already checked/pending"; a disconnected client leaves the
key unclaimed so the 1 Hz `bosses.state` fallback retries.

Dedupe has two layers:

* the JS session map keyed by the canonical location key (shared bosses are shared, zone
  bosses are per character);
* the C# watcher's per-save claim set plus the AP client's checked/pending sets.

Adoption is live-only: on a save load the watcher re-arms the module, which re-scans the
current phase. A currently finished boss room is sent once if the AP state lacks it; old
phase objects and the save's global `bossRecordMap` / `dungeonBossRecordMap` are never used
to derive a per-character check. The explicit existing-save adoption
([#90](90-ledger-adoption.md)) reads those maps only for the three **shared** bosses, which
are actor-independent; zone bosses remain live-edge only because the save cannot bind them
to a character.

## Diagnostics

F1/startup prints `bosses=…`:

* `armed`, `patched`, `patchParts` (`finishStage,reward,bossRecord`);
* the pushed `shared=[…]` and `zone=[…]` whitelists;
* the live `run=actor/dungeon/phase/idx/max/mode/class`;
* `emitted`, `completed` and `sent` (checks queued this session);
* `errors`, `lastAction`, `lastError`.

Every emitted event logs
`boss event actor=… dungeon=… phase=… maxPhase=… stageIdx=… bossId=… family=… roomType=… mode=… finished=True source=… key=…`,
and every queued check logs the same facts plus the numeric location id.

## Acceptance checklist

- A Master phase-5 Susanoo room emits `bbee_boss_503301` exactly once.
- An Expert phase-6 layout emits Take-Mikazuchi and Izanami once each when present.
- A zone-1 Watcher kill emits `bbee_<A>_zoneboss_350601`; a later Sweeper kill emits the
  other zone-1 key; repeat kills do not re-send.
- An ordinary phase boss (Sweeper in another zone, Nan-Fire Bite in another zone, Reki,
  Nine the Phantom) never emits a shared boss key.
- A restored run whose current boss room is already finished adopts once; after the run
  ends the global boss records derive no per-character check.
- A second character killing the same shared boss emits its own zone-boss key but not the
  shared key again.
- Co-op/Team produces no boss events.
- The wrapper path and the 1 Hz poll never double-emit the same location.

## Verification

- `dotnet test`: **269 passed** (11 new catalog/policy cases).
- Debug/Release: 0 warnings / 0 errors.
- `node --check js/bbee_bosses.js`: OK (node:22 Docker).
- Node mock harness: zone-1 Watcher/Sweeper, shared Susanoo/Take-Mikazuchi/Izanami on both
  seams, per-character zone keys, shared session dedupe, wrong-phase/unknown exclusion,
  Co-op exclusion, restore adoption, disarm and the logging-only cross-check.
- In-game pass (2026-11-28): zone-1 Watcher (`bbee_<A>_zoneboss_350601`) and Sweeper
  (`bbee_<A>_zoneboss_355202`) validated; per-character dedupe across characters
  validated; restore adoption of a finished boss room validated once with no duplicate.
  The owner deferred the shared zone-5/6 bosses, the ordinary-phase-boss negative checks
  and the Co-op/Team exclusion to a later pass; they are not failures.
