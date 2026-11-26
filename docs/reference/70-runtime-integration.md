# Runtime integration framework (issue #70)

Implementation reference for the mod's game seam: the per-`JsEnv` runtime, the
C#↔JS bridge, the save lifecycle, the individual-Breed gate, the ordered event bus
and the watcher base. The AP socket (#72), the item ledger/applier, the feature
watchers and the UI are separate issues and are not part of this layer.

## 1. Source layout

| Path | Responsibility |
|---|---|
| `Runtime/ApRuntimeHost.cs` | Persistent `MonoBehaviour`: main-thread flag, module pump order, `PostSceneLoad`/`PreSceneUnload` listeners, guard probes. |
| `Runtime/ApJsBridge.cs` | Installs `js/bbee_runtime.js` in every `Puerts.JsEnv`, JSON request/response over `Eval<string>`, JS-originated event drain, `ClassInjector` result bridge. |
| `Runtime/ApJsBridgeResult` (same file) | Injected static type called by JS (`Push`, `SaveState`, `Runtime`, `Log`). |
| `Runtime/GameGate.cs` | C# battle gate (`BattleContextBase.BattleJsClass`), JS run gate (1 Hz snapshot), AP/save/js readiness composite, `GameGateSnapshot`. |
| `Runtime/ApEventBus.cs` | Thread-safe `ApEvent` queue and main-thread drain with a per-frame budget. |
| `Runtime/WatcherBase.cs` | Install-once guard, baseline/adoption, 1 Hz poll fallback, dedupe hook and the `ApWatchers` registry. |
| `js/bbee_runtime.js` | External JS runtime: `bbee.ap.*`, module registry, lifecycle wrappers, JSON host, Breed run snapshot. |

## 2. Pump order

`ApRuntimeHost.Update` runs, in order:

1. `ApSaveIsolation.Tick()` (#71 bootstrap/namespace state),
2. `ApJsBridge.Tick()` (install retry + JS outbox drain),
3. `GameGate.Tick()` (1 Hz JS run snapshot),
4. `ApWatchers.Tick(Time.unscaledTimeAsDouble)`,
5. `ApHotkeys.Poll()`,
6. `ApEventBus.Drain(HandleApEvent)` (64 events per frame),
7. `DrainMainThreadQueue()` (64 queued actions per frame).

Socket workers and JS callbacks only enqueue. The main thread owns every game read
and mutation.

## 3. JS install sequence

`ApJsBridge.Initialize` is called from `ApRuntimeHost.Awake` with the external
loader. It calls `ApJsLoader.Require("bbee_runtime.js")`; a missing file is a
blocking error (log + `Error` event) and the bridge stays inert.

`ApJsBridge.Tick` polls at most every 500 ms:

- waits for `GameGlobal.Instance.IsReady`;
- enumerates `Puerts.JsEnv.jsEnvs` and keeps the env `Idx` values that are still live;
- evaluates the runtime in every env that has not accepted it yet;
- retries a failed env after 5 s and a module-less env after the next scene load.

The install result is the JSON returned by the runtime:

```json
{"ok":true,"already":false,"version":"2","schema":"1","env":0,
 "modules":0,"wrappers":true,"lateInstall":false,"bridge":true,
 "lifecycle":{"loaded":false,"isNew":null,"slot":"","loads":0,"unloads":0},
 "errors":[]}
```

A normal launch logs, before any save-load line:

```
[AP:JS] [T1] js install start envs=1 (waiting for every environment)
[AP:JS] [T1] js install env=0 version=2 already=False modules=0 wrappers=yes lateInstall=False eval=3ms sinceStart=812ms
[AP:Gate] [T1] save loaded isNew=False slot=1
```

`sinceStart` is measured from `ApRuntimeHost.Awake`; `eval` is the actual `Eval`
duration. The install is not a fixed delay: it happens on the first frame where
`GameGlobal.IsReady` is true and a `JsEnv` exists.

### Late install

`bbee_runtime.js` checks `TsDataSaveManager.loaded === true` with
`runtime.lifecycle.loads === 0`. That combination means the save was loaded before
the wrapper was installed. The result carries `lateInstall:true`, C# logs a warning
and publishes an `Adopted` event. The item layer (#72) must adopt the existing state
in that case; it must never guess `isNew=true`.

### Failure policy

| Situation | Behaviour |
|---|---|
| `bbee_runtime.js` missing | `ApJsBridge.BlockingError`, `Error` event, AP game mutations blocked (`GameGate.IsSafeForApState` is false). |
| Syntax/runtime error in the file | `Eval` throws; the env is retried up to 5 times, then `ApJsBridge.BlockingError` and one `Error` event per env. |
| Env without `require` | Reported as `reason:"no-require"`, logged at JS verbosity, not treated as broken (server envs). |
| No env ever exposes modules | `BlockingError` = `no JsEnv exposed the game modules`. |
| Env disposed / scene swap | Stale `Idx` values are dropped; a module-less env gets one fresh attempt per scene. |

## 4. C#↔JS bridge

Requests use `Eval<string>` (the known `Eval<object>` generic-store failure from
#17). C# serializes the request, JSON-escapes it into a JS string literal and calls:

```js
globalThis.bbee.ap.host.handle("{\"id\":7,\"method\":\"gate.snapshot\"}")
```

The response envelope is `{"id":…,"ok":true,"result":…}` or
`{"id":…,"ok":false,"error":"…"}`.

Supported methods:

| Method | Result |
|---|---|
| `ping` | `{pong:true, env, version}` |
| `health` | runtime health object |
| `gate.snapshot` | Breed run snapshot (see §5) |
| `lifecycle.state` | `{loaded,isNew,slot,loads,unloads,lateInstall}` |
| `events.drain` | ordered JS outbox array; empties it |
| `ui.toast` | native `WindowUtil.QueueMessages` toast (#88) |
| `ui.dialog` | native `WindowUtil.ShowDialogOK`/`ShowDialogYesNo` callback dialog (#88) |
| `modules.list` | registered feature module names |
| `module.invoke` | calls `args.name` + `args.method` on a module API |

`Eval` is synchronous and cannot be aborted from C#; the bridge measures each call
and rate-limits a warning when it exceeds the 250 ms budget. The fallback when no JS
environment is ready is a `false` return: callers must not queue game mutations.

### JS→C# result bridge

`ClassInjector.RegisterTypeInIl2Cpp<ApJsBridgeResult>()` is attempted once per
process in `ApJsBridge.Initialize`. The type derives from `Il2CppSystem.Object`:
IL2CPP cannot inject a class whose base is a plain managed `System.Object`
(`ArgumentException: Class System.Object does not inherit from a class registered in
il2cpp`, observed on the first runtime test). JS resolves it through
`require("csharp").BbEeArchipelagoMod.Runtime.ApJsBridgeResult`:

| Static method | Purpose |
|---|---|
| `Push("")` | wake-up; C# drains the JS outbox on the next tick |
| `SaveState(json)` | immediate lifecycle signal (`loaded`, `isNew`, `slot`) |
| `Runtime(json)` | install/health result (late-install detection) |
| `Log(level, message)` | routed to `ApLog` |
| `DialogResult(id, ok)` | #88 fallback when the dedicated UI bridge type is not visible |

If the injected type is not visible to Puerts, every path degrades to the ordered
outbox drained through `events.drain` **once per second** (the timer runs even when
`Push` never fires). Lifecycle then arrives up to one second late; the fallback is
logged, not silent. The first runtime test proved this path is required: the
`ClassInjector` failure above left the outbox populated but undrained until the
periodic timer was added.

## 5. Breed gate

The gate has two layers, matching discovery 02 §6:

| Layer | Source | Meaning |
|---|---|---|
| Battle | `BattleBase.Cur.BattleContextBase.BattleJsClass` | per-room, exact string |
| Run | `BattleBreedRun.SilentInstance`, `BattleBreedRunBase.SilentInstance`, Co-op/Team singletons | whole run, JS, polled at 1 Hz |

Semantics:

- Individual battle = `BattleJsClass == "GamePlay/Battle/BattleBreed"` exactly.
- Co-op = `BattleCoopBreed`; Team = `BattleTeamBreed`; both are excluded.
- Individual run = `BattleBreedRun.SilentInstance` present **and** neither Co-op nor
  Team singleton present. This covers the lobby-to-first-room window and rest rooms
  where no battle context exists.
- `IsAnyBreedRun` is diagnostics-only; feature modules use
  `IsIndividualBreedRun` / `GameGate.IsSafeForApState`.

`GameGateSnapshot` carries the battle class, individual/co-op/team flags, actor,
dungeon, phase, `modeId`, save state and JS readiness. It is the one object the item
applier, watchers and UI read.

The hotkey guard `ApGuards.BreedRunProbe` is bound to
`GameGate.IsIndividualBreedRun`, so is the diagnostics summary.

## 6. Save lifecycle

`bbee_runtime.js` wraps `TsDataSaveManager.prototype.LoadData`/`UnloadData` once per
env. The wrapper computes `isNew = !ArchiveStrategy.HasArchive(ArchiveEnv.ActiveSlot)`
**before** the original call, then emits:

- `SaveState` through the injected bridge (fast path), or the outbox fallback;
- `GameGate.OnSaveLoaded/OnSaveUnloaded`, which resets `ApWatchers` claims/baseline
  and publishes `SaveLoaded`/`SaveUnloaded`.

The wrapper is installed once and survives scene changes. A second install calls
`runtime.rebind()` and returns `already:true`; `DSM.__bbeeWrappedVersion` prevents a
double wrap. A plugin reload re-evaluates the file, reuses `globalThis.__bbee_ap`
and re-binds only the C# wake-up channel.

`TsDataSaveManager.loaded` is also the late-install detector (§3).

## 7. Event bus

`ApEventType` is the #70 contract:

```
Connecting, Connected, Disconnected, ItemReceived, LocationChecked,
TrapQueued, TrapApplied, DeathLink, Victory, Error, Adopted, Boss, Zone, Clear
```

Extensions used by this layer: `SaveLoaded`, `SaveUnloaded`, `SceneChanged`.
`ApEvent` carries `Type`, `Source`, `Message`, `Key`, opaque `Json`, UTC time and the
producer thread id. `ApEventBus.Publish` is thread-safe, caps the queue at 4096 and
reports drops. `Drain` refuses to run off the Unity thread and processes at most 64
events per frame; a handler exception is logged without stopping the batch.
The runtime host forwards each drained event to `ApUiHost.HandleEvent` (#88), so the
UI observes the same ordered stream instead of opening a second bus.

## 8. Watcher base

`WatcherBase` supplies:

- **install once**: `Install()` attempts `OnInstall()` exactly once; a failure is
  recorded and requires `RetryInstall()`;
- **baseline/adopt**: `EstablishBaseline(adopt)` runs the adoption callback once per
  save/run; `ResetBaseline()` on save load/unload;
- **poll fallback**: `OnPoll()` at `PollIntervalSeconds` (default 1 s), driven by
  `ApWatchers.Tick`;
- **dedupe**: `TryClaim(key)` / `HasClaimed(key)` / `ResetClaims()`, cleared on a
  save load/unload.

`ApWatchers.Register(watcher)` replaces a same-name watcher and installs it.
Feature issues (#73+) derive from this type; they must not patch `LoadData` again.

## 9. Runtime validation checklist

The build is Debug/Release **0 warnings / 0 errors**. The first real launch and the
re-test after the two runtime fixes produced:

1. **Pass.** `js install env=0 … eval=6ms sinceStart=3205ms` in `SceneEntry`, before
   `SceneLogin` and before `[AP:Gate] save loaded isNew=False slot=1`;
   `lateInstall=False`; no retry after success.
2. **Pass.** One env, no second `js install` across `SceneEntry`/`SceneLogin`/
   `SceneFight`/`SceneLobby`; exactly one `SaveLoaded`.
3. **Partial.** `breed=True` in an individual `SceneFight` run, `False` in the lobby
   and a non-Breed `SceneFight`. Co-op/Team were not re-run here; the exact class
   string comparison and the #16 Co-op evidence cover the exclusion.
4. **Pass.** `C# result bridge registered (ApJsBridgeResult)` and install
   `bridge=yes`; the save-load line appears immediately after the login archive load.
5. **Not exercised.** Needs the AP client (#72) to publish from a socket worker.
6. **Not exercised.** Rename `bbee_runtime.js` or inject a syntax error to verify the
   blocking error and refusal path.
7. **Not exercised.** Plugin reload was not tested in this pass.

Known unverified areas: the multi-`JsEnv` case (only one game env was observed in
discovery 02), and `TsDataSaveManager.loaded` timing against `GameGlobal.IsReady`.

The first pass (same day) failed at `ClassInjector`
(`Class System.Object does not inherit from a class registered in il2cpp`) and left
`saveLoaded=False` because the JS outbox had no wake-up without the injected bridge.
Both are fixed: `ApJsBridgeResult : Il2CppSystem.Object`, and a 1 Hz `events.drain`
timer that runs regardless of `Push`.

## 10. Testing the build

```bash
dotnet build -c Release
# copy the whole output folder, including js/, into BepInEx/plugins/BbEeArchipelagoMod/
```

The user must launch the game; the agent never starts it. Expected evidence is in
`BepInEx/LogOutput.log` (or the configured log file): `[AP:JS] js install`, the
`[AP:Gate] save loaded` line and the scene lines. Report the exact log block if an
acceptance item fails.
