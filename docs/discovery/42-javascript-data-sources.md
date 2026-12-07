# Discovery 42 — Every game object the module reads, and the guards that keep it honest

> Follow-up to the 2026-12-07 `goal_minimum_heat` report (Discovery 41) and the request to
> harden the other areas against the same class of bug: a modifier reads a game field from
> the **client copy** that the game only ever fills on the **server model** (or never fills
> at all), so the value is silently `0`/`false`/`undefined` and the feature degrades without
> an error. Tracked in
> [#174](https://github.com/Magelon-png/BBEeArchipelagoMod/issues/174).
>
> **Status:** code-read against the extracted JS dump of game `1.1.2.147452.0`; the new
> static suite + Node harness are in the tree, CI-enforced.

## 0. The class of bug

`BattleBreedRun.dungeon` is **not** the server dungeon. It is `enterData.dungeon`, a fresh
`STBreedDungeon` created in `BattleBreedRun.Init()`:

```js
Init() { this.enterData = { dungeon: new STBreedDungeon, phaseInfo: null }; /* ... */ }
get dungeon() { return this.enterData?.dungeon; }
```

The single-player enter path is `BattleBreedRun.StartPrepareData(req, res, null)`; the third
argument (the object that would replace the copy) is **`null`**. `SetStartData` copies only:

| Field | Source |
|---|---|
| `baseInfo.id`, `baseInfo.mode`, `baseInfo.factorActorUid` | enter request |
| `actorInfo.fesActor`, `baseInfo.currentPhase`, `baseInfo.currentExpertMode`, `baseInfo.isExpertModeOn` | enter response |
| `resourceInfo.count`, `functionInfo`, `phaseInfo`, `inheritAttrDelta`, `rewardInfo.potentialCanRefreshCount` | enter response |
| `phaseInfo.finished`, `buffInfo`, `resourceInfo.count`, `actorInfo.blessUseCount` | per-phase/room responses |

It does **not** copy `baseInfo.heat`, `baseInfo.seed` or the top-level `finished`. Only the
restore path (`RestoreFromHalfWay` / `NotifyServerForRestore`) assigns the loaded server
dungeon (`enterData.dungeon = <loaded STBreedDungeon>`), which is why a restored run looked
correct while a live run did not.

The authoritative live sources are:

| Data | Authoritative object | Getter |
|---|---|---|
| Baked Entropy | server `ModelBreedDungeon.Instance` | `baseInfo.heat` (accumulated by `BreedDungeonEnter → initHeatInfo`) |
| Dungeon finished | server `ModelBreedDungeon.Instance` | `get finished()` (`data.finished` or the rewarded final phase) |
| Client-visible finished | the run's current phase | `run.curPhaseInfo.finished` (set from `res.phaseFinished`) |
| Mode / phase / room | client copy | filled by `SetStartData` / phase responses |
| Boss/zone identity | client copy | `phase.currentStageIndex`, `phase.stageIdx`, `roomType` |

## 1. Audit of every `dungeon`/`baseInfo`/phase read in `js/`

| Script | Read | Live? | Verdict |
|---|---|---|---|
| `bbee_clear.js` | `dungeon.baseInfo.heat` | **no** (restore only) | fixed in Discovery 41: server model + cache + run-copy fallback |
| `bbee_clear.js` | `dungeon.baseInfo.seed` | **no** (enter request never sets it) | optional identity only; `runSeq` is the real key (Discovery 40) |
| `bbee_clear.js` | `dungeon.finished` | restore only | OR-ed with the final-phase signal in `isResolved` — correct |
| `bbee_deathlink.js` | `dungeon.finished` | restore only | **was dead** for a live run; now `runFinished()` = copy OR final phase |
| `bbee_deathlink.js` | `run.dungeon` presence / `actorInfo` | yes | room/phase responses fill it |
| `bbee_filler.js` | `dungeon.finished`, `run.phaseFinished` | **no / nonexistent** | **was dead**; now model `finished` → final phase → run copy |
| `bbee_filler.js` | `dungeon.actorInfo.fesActor` | yes | `SetStartData(req.fesActor)` |
| `bbee_filler.js` | writes `dungeon.resourceInfo.count` | n/a | intentional client mirror of the server count |
| `bbee_traps.js` | `run.phaseFinished` | **nonexistent** | **was dead**; now `curPhaseInfo.finished` (the final-phase fallback already existed) |
| `bbee_traps.js` | `dungeon.finished` | restore only | OR-ed with the final-phase fallback — correct |
| `bbee_traps.js` | `dungeon.buffInfo` | yes | per-phase/room response |
| `bbee_bosses.js` | `dungeon.baseInfo.seed` | **no** | optional identity; per-run sequence is the dedupe key (Discovery 40) |
| `bbee_zones.js` | `phase.finished` | yes | correct live signal |
| `bbee_runtime.js` | `run.curPhaseInfo.finished` | yes | correct live signal |
| `bbee_difficulty.js` | `ModelPlayer.heatRecord`, `DB.Heat` | yes | authoritative; `difficulty=selected` already reads it |
| `bbee_potential.js` | `ModelBreedDungeon`, `ModelSecondBreedDungeon` | yes | server models |
| `bbee_adoption.js` | `ModelPlayer`, `ModelManager` | yes | server models |

`BattleBreedRun` has **no `phaseFinished` getter**; `grep -o "get phaseFinished()"` returns
nothing in `battlebreedrun.js`/`battlebreedrunbase.js`. Any read of `run.phaseFinished` is
always `undefined`. Use `run.curPhaseInfo.finished` (or `run.dungeon.finished` as the
restore-only fallback).

## 2. Defects found and fixed in this pass

1. **deathlink**: the incoming-link gate `if (dungeon.finished)` was always false on a live
   run, so a DeathLink could be applied around the result screen. `runFinished()` now reads
   the final phase (copy still first for restore).
2. **filler**: `runFinished()` used `dungeon.finished` and the nonexistent `run.phaseFinished`,
   so the runTick boundary never saw a finished run. It now uses the server `finished`
   (identity-guarded), the final phase, then the run copy.
3. **traps**: `phaseFinished` read `run.phaseFinished`, so the final-phase fallback in
   `runFacts` could never fire. It now reads `curPhaseInfo.finished`.
4. **filler module version** drifted: header `@version 3` vs `state.version: "2"`.

No fix was needed for the reads that already used `curPhaseInfo.finished`
(zones, runtime, clear). The dead `baseInfo.seed` reads stay because they are optional
identities with a documented `runSeq` fallback.

## 3. Verified game module ids

All `tryRequire("…")` targets were checked against the dump: 54 game modules exist, plus the
injected `csharp` bridge. The verified list ships as
`tests/BbEeArchipelagoMod.Tests/Fixtures/js-game-modules.json`; a new require fails the
static suite until it is added deliberately. `foundation.js` requires nothing.

## 4. The guards

### Static (`JsHardeningTests`, every `dotnet test`, CI)

- every shipped `bbee_*.js` registers the module id matching its file name (no orphan file,
  no silent rename of the C#-visible id);
- every `// @version N` header matches `state.version` / `RUNTIME_VERSION`;
- every script is installed by an `ApJsBridge` constant, and every constant names a shipped
  file (a new file that C# never evaluates fails);
- every C# `TryCall("<module>.*")` resolves to a registered module id;
- every `tryRequire` target is in the verified fixture, and there is exactly one unguarded
  `require(name)` call (inside `tryRequire`);
- every C# `Get*` field parsed from a module snapshot exists in that module's JavaScript
  (a field rename/removal cannot silently read 0; the host-envelope `reason` is exempt);
- the four dangerous data reads are a **closed registry**: an unclassified new
  `dungeon.finished` / `baseInfo.heat` / `baseInfo.seed` / `run.phaseFinished` read fails,
  and each allowed read must keep its required fallback sibling;
- literal `runtime.push("<Type>")` values are members of `ApEventType`;
- no game-override JS is embedded in C# (`ap.register(`, `function tryRequire(`).

The dangerous-read rules ship in the same fixture as `dataSourcePatterns`, so unclassifying
or reclassifying a read is a deliberate, reviewable change.

### Behavioural (`tools/js-tests`, `node tools/js-tests/run.js`, CI)

- **breadth**: with every game module missing, the real runtime installs and all 13 feature
  modules register, arm and report state with zero errors; re-evaluation is idempotent;
- **clear**: live heat from the server model (11), restored run copy (61), stale-model
  identity guard, cached first read after the model is cleared, zero heat, final-phase clear
  with `dungeon.finished=false`, unfinished run emits nothing;
- **deathlink**: a finished final phase is refused (`run-finished`), a live fight is applied;
- **filler**: `runTick` reports finished from the final phase and from the server model, and
  unfinished mid-run.

## 5. How this was mutation-verified

The static suite was checked against deliberate regressions: appending `run.phaseFinished`,
renaming `heatSource`, drifting the version header, removing the `curPhaseInfo` fallback and
requiring an unknown game module each produce a failing test. The Node suites fail if the
heat source or the finished detection regresses to the client copy.
