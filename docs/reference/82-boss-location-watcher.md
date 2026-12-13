# Boss location watcher (#82), the repeat-kill sibling credit (#146), the Gearhulk combined credit (#154) and the Extreme → Advanced crystal credit (#152)

> Issue: [#82](https://github.com/Magelon-png/BBEeArchipelagoMod/issues/82),
> [#146](https://github.com/Magelon-png/BBEeArchipelagoMod/issues/146),
> [#154](https://github.com/Magelon-png/BBEeArchipelagoMod/issues/154) and
> [#152](https://github.com/Magelon-png/BBEeArchipelagoMod/issues/152).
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

The same module also owns the **per-run zone 1–4 boss route** pin (#186, v5); that is a
separate gameplay feature and does not change any boss location, check or catalog entry. See
[`186-boss-route.md`](186-boss-route.md).

## Repeat-kill sibling credit (#146)

A zone has two bosses. The game can present the same one again across runs (especially at
a higher difficulty), so a player who already collected that boss's check could never earn
the sibling if the sibling never comes back.

The rule is evaluated on a **new boss-defeat event** for actor `A`, zone `Z` (1..4), boss
`B`:

- the run mode of that kill is **Advanced** (internal `Master`, `modeId = 2`) or **Extreme**
  (internal `Expert`, `modeId = 4`); Normal (`1`) and unknown modes never credit;
- `B`'s own location for `A` is already collected (checked on the server, pending, or
  claimed by the watcher);
- the sibling `S` (the other boss of zone `Z`) is in `slot_data.location_ids` and is
  neither checked nor pending;
- the run is an individual Mind Training session (`battleClass` is `BattleBreed`; Co-op and
  Team are excluded, and an empty class is accepted for a module that predates the field);

then `S` is queued through the normal sender path and claimed. A first-time kill is
unchanged: it sends only `B`'s own check. Shared zone-5/6 bosses have no sibling and never
use this rule. The check is deduped by the existing claim set plus the AP checked/pending
sets, so a repeat, a reload or a restored state never sends it twice.

The rule uses the **run mode baked into the kill event**, not the seed-level
`difficulty_model` option: V1 makes all three modes available from the start, so the run is
the only source of truth. A kill in Normal mode is a no-op for this rule even when the same
boss is already checked.

### Why the kill sequence exists

The 1 Hz `bosses.state` poll re-sends the module's completion list. Without a sequence
number, the replay of the kill that first granted `B`'s own check would look exactly like a
repeat: `B` is claimed by then. `bbee_bosses.js` v2 therefore adds a monotonic `seq` to each
emitted kill and `ApBossesWatcher` remembers the last sequence per key, so a replay is
never mistaken for a new kill. A pre-v2 module has no `seq`; it keeps the historical
claim-set-only dedupe and never credits a sibling.

The module's own dedupe is per **run object**: a new `BattleBreedRun` instance gets a
monotonic run sequence, so the same boss in a later run is emitted again and reaches the
C# rule. The run seed (`dungeon.baseInfo.seed`) is not available in every build (F1 shows
`runId:none` in that case), so it is kept for diagnostics only, not for the dedupe. A
re-arm inside the same run (for example an AP toggle) keeps the same run sequence, so the
current room is not re-emitted. The session-wide `repeat` flag and `runId`/`runSeq`/`kills`
counters are diagnostics only.

## Gearhulk combined credit (#154)

Zone 3 has a special **The Lost Gearhulk** encounter that replaces the normal Defiling
Eye/Arakune boss room at high Entropy. It is a **combined** boss, not a third zone boss:

| Field | Pinned value |
|---|---|
| `BossId` | `358101` (`family` `3581`) |
| `stageIdx` | `Stage03B/Boss_drillgiant` |
| English name | **The Lost Gearhulk** (`loc: "The Lost Gearhulk"`) |
| Room / zone | `roomType` 6, zone/phase 3 |
| Credit set | `351601` (Defiling Eye) and `352101` (Arakune) |

The id is distinct, so the rule matches `BossId` first and needs no `stageIdx` marker. The
identity was pinned from the POC `SceneStageBase`/`BreedDungeonRoomConf` dump
([`../discovery/08-boss-defeat.md`](../discovery/08-boss-defeat.md) §7); the room entries
with `theme` `2312`/`2316` (`roomType` 6) sit beside the zone-3 boss themes and resolve to
this id. The entry is deliberately **not** added to `ApZoneBossEntries` or
`SharedBossIds`, so `LocationKeys()` and the #73 drift report stay at 3 shared + 136
per-character keys. No location, item, `slot_data` or world-logic entry is added.

The rule is evaluated on a new boss-defeat event for actor `A` when:

- the run is an individual Mind Training session (`battleClass` is `BattleBreed`; Co-op and
  Team are excluded, an empty class is accepted for older payloads);
- the room is `roomType` 6 and the phase is **3**;
- the resolved `BossId` is **358101**;
- `A` is a valid V1 actor.

Then the watcher queues every zone-3 boss location for `A` that is in
`slot_data.location_ids` and is **not** checked, pending or claimed:
`bbee_<A>_zoneboss_351601` and/or `bbee_<A>_zoneboss_352101`. Both missing sends both; one
missing sends only that one; both collected is a no-op. There is **no mode or Entropy guard**
on the rule: the high Entropy is only what makes the game spawn the Gearhulk, and the boss
identity is the trigger. Reading `baseInfo.heat` would depend on a tunable value and break
on a restored run. Normal/Advanced/Extreme all credit the same way.

The combined branch runs **before** the own-check and #146 paths, so one Gearhulk kill never
also triggers the sibling rule. A normal zone-3 boss kill keeps its own check and #146
behaviour unchanged. Dedupe is the same three layers as below: the JS per-run map keyed by
the observer key `bbee_<A>_combined_358101`, the monotonic `seq` and the C# per-save claim
set plus the AP checked/pending sets. The claim set is what stops a reconnect/restore from
sending the set twice; a disconnected kill is queued and sent after reconnect.

## Extreme → Advanced crystal credit hand-off (#152)

The same boss-defeat edge also feeds the Mind Crystal task system. When the run mode is
**Extreme** (internal `Expert`), `bbee_bosses.js` calls
`mind.creditExtremeBossKill(...)` with the boss id, mode, actor, run facts and source. The
mind module advances the matching Advanced-mode (`KillP0ModeP1Boss`) crystal task through
the native `TaskUtil.CheckTask` path; see [`77-mind.md`](77-mind.md). The hand-off runs
before the AP location-key gate because the crystal task is independent of the seed's boss
whitelist.

Only the finish edge (`finishStage`/`reward`) is forwarded: the 1 Hz `poll` re-observes a
restored finished boss room and must not credit a second time. The per-run boss map
(`runCredits`) is not cleared by a re-arm, and the mind module keeps its own per-kill token
as defence in depth. Co-op/Team are already excluded by the `BattleBreed` gate.

## Files

| File | Responsibility |
|---|---|
| `Bosses/ApBossCatalog.cs` | The frozen 3 shared + 8 zone-boss ids, their zones, the combined Gearhulk entry (358101 → 351601/352101), the 17 actors and the canonical key format. Pure; advertises the 139 handled keys for #73 drift. |
| `Bosses/ApBossPolicy.cs` | Pure resolution table (`Shared`/`ZoneBoss`/`CombinedZoneBoss`/`None`), the #146 sibling and #154 combined credit resolvers, and the stable arm signature. Unit-tested. |
| `Bosses/ApBossRoutePolicy.cs` | Pure #186 route range checks, arm signature and F2 grouping. |
| `Bosses/ApBossRouteUpdate.cs` | Pure parser for the JS route payload before it enters the ledger. |
| `Bosses/ApBossesBridge.cs` | C# wrapper for `bosses.arm` / `bosses.state`; parses the completion list and run facts. |
| `Bosses/ApBossesWatcher.cs` | 1 Hz scheduler and the only location sender. Sends on the `Boss` event drain and re-sends the module's completion list as the fallback. |
| `js/bbee_bosses.js` | The game override: observe-only wrappers, `SceneStageBase` resolution, the emit function, the logging-only cross-check and the #152 Extreme edge hand-off to the mind module. |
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
{"outcome":"completed","seq":7,"repeat":true,"runId":"123456789","runSeq":3,
 "actorId":100101,"dungeonId":1001,"phaseIndex":1,"maxPhase":4,
 "stageIdx":"Stage01/boss_mountain","bossId":350601,"family":3506,
 "roomType":6,"modeId":2,"battleClass":"BattleBreed","finished":true,
 "source":"finishStage","key":"bbee_100101_zoneboss_350601"}
```

`ApBossesWatcher` re-validates the facts with `ApBossPolicy`, resolves the key through
`slot_data.location_ids`, calls `IApClient.CheckLocation`, and claims the key. A false
answer while connected means "already checked/pending"; a disconnected client leaves the
key unclaimed so the 1 Hz `bosses.state` fallback retries.

Dedupe has three layers:

* the JS per-run map keyed by the canonical location key (shared bosses are shared, zone
  bosses are per character) plus the monotonic `seq`;
* the C# watcher's per-save claim set, its last-seen sequence per key and the AP client's
  checked/pending sets;
* the #146 sibling key and the #154 combined-credit keys are claimed exactly like an own key.

Adoption is live-only: on a save load the watcher re-arms the module, which re-scans the
current phase. A currently finished boss room is sent once if the AP state lacks it; old
phase objects and the save's global `bossRecordMap` / `dungeonBossRecordMap` are never used
to derive a per-character check. The explicit existing-save adoption
([#90](90-ledger-adoption.md)) reads those maps only for the three **shared** bosses, which
are actor-independent; zone bosses remain live-edge only because the save cannot bind them
to a character.

## Diagnostics

F1/startup prints `bosses=…`:

* `version`, `armed`, `patched`, `patchParts` (`finishStage,reward,bossRecord`);
* the pushed `shared=[…]`, `zone=[…]` and `combinedIds=[…]` whitelists;
* the live `run=actor/dungeon/phase/idx/max/mode/runId/runSeq/class`;
* `emitted`, `kills`, `completed` and `sent` (own checks queued this session);
* `siblings` and `lastSibling=actor:…/zone:…/from:…/to:…/source:repeat-advanced|repeat-extreme`;
* `combined` (credited Gearhulk kills) and
  `lastCombined=actor:…/zone:3/boss:358101/to:351601,352101/source:gearhulk`;
* `errors`, `lastAction`, `lastError`.

Every emitted event logs
`boss event actor=… dungeon=… phase=… maxPhase=… stageIdx=… bossId=… family=… roomType=… mode=… seq=… repeat=… finished=True source=… key=…`,
and every queued own check logs the same facts plus the numeric location id. A credited
sibling logs
`boss sibling check queued actor=… dungeon=… phase=… zone=… mode=… from=… to=… location=… source=repeat-advanced|repeat-extreme key=… trigger=…`.
A credited Gearhulk logs one line for the whole set:
`boss combined check queued actor=… dungeon=… phase=… zone=3 bossId=358101 to=… location=… keys=… source=gearhulk trigger=…`.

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
- **#146:** a Normal repeat of an already-collected boss sends nothing.
- **#146:** an Advanced or Extreme repeat of an already-collected boss sends the sibling
  exactly once when it is missing.
- **#146:** if the sibling is already checked or pending, no duplicate is sent.
- **#146:** a first-time boss kill sends only its own check (never the sibling).
- **#146:** zones 1–4 only; zone 5/6 shared bosses, Co-op and Team are unaffected.
- **#146:** other actors and other zones are unaffected.
- **#146:** a repeat while disconnected is retried after reconnect without duplicates.
- **#146:** F1/log names the actor, zone, source and target sibling.
- **#154:** a zone-3 Gearhulk kill sends both `bbee_<A>_zoneboss_351601` and
  `bbee_<A>_zoneboss_352101` when both are missing.
- **#154:** if exactly one is already checked/pending/claimed, only the other is sent;
  both collected sends nothing.
- **#154:** exactly one set per kill across the edge event, the 1 Hz poll, a re-arm, a
  reconnect and a restored run; a disconnected kill is sent once after reconnect.
- **#154:** a normal zone-3 boss and the #146 sibling credit are unchanged; the Gearhulk
  never also triggers #146.
- **#154:** phases other than 3, `roomType` 21/9, unknown actors, Co-op and Team are
  excluded.
- **#154:** no new location, item or `slot_data` entry; `LocationKeys()` stays 139.
- **#154:** F1/log names the actor, zone, Gearhulk id and the keys sent.
- **#152:** an Extreme boss defeat advances the matching Advanced-mode crystal task once;
  Advanced and Normal kills and other task types are unchanged.
- **#152:** the 1 Hz poll, a re-arm and a restored run do not re-credit; Co-op/Team are
  excluded. The crystal is still locked until purchased.
- **#152:** F1 `mind=` names the live/frozen crystal count and `lastCrossCredit`; the log
  line names the crystal, boss, run mode and task progress.

## Verification

- `dotnet test`: **419 passed** (5 new #154 policy cases: combined catalog, zone-3
  resolution, both/one/none credit matrix, individual-only gate + no #146 overlap,
  idempotence; the #146 suite is unchanged).
- Debug/Release: 0 warnings / 0 errors.
- `node --check js/bbee_bosses.js`: OK (node:22 Docker).
- Node mock harness (#146): one event for a run, a second event with `seq=2`/`repeat=true`
  for a new run, a second event for a new run when `baseInfo.seed` is absent
  (`runId:none`), a re-arm inside the same run does not re-emit, the co-op class excluded,
  the shared boss key and the v2 snapshot.
- Node mock harness (#154): one Gearhulk completion at zone 3 with the combined key, the
  1 Hz poll and a re-arm do not re-emit, a new run emits again with `seq=2`, a normal
  zone-3 boss keeps its own key, a phase-2 Gearhulk is ignored, and Co-op is excluded.
- Node mock harness (#152): the 11-row live set, an Extreme edge credits the matching
  Advanced task and mirrors `DB.Player.ConsciousTask`, Advanced/Normal no-op, other task
  types untouched, the same run's poll/reward re-scan does not double-count, a new run
  advances a multi-step task, a finished task is not re-credited, Co-op and a
  poll-restored run do not credit, and a frozen/live mismatch is reported.
- In-game pass (2026-11-28): zone-1 Watcher (`bbee_<A>_zoneboss_350601`) and Sweeper
  (`bbee_<A>_zoneboss_355202`) validated; per-character dedupe across characters
  validated; restore adoption of a finished boss room validated once with no duplicate.
  The owner deferred the shared zone-5/6 bosses, the ordinary-phase-boss negative checks
  and the Co-op/Team exclusion to a later pass; they are not failures. The #146 in-game
  matrix (Normal no-op, Advanced/Extreme sibling credit, sibling already checked,
  disconnected repeat) is owner-run and pending.
