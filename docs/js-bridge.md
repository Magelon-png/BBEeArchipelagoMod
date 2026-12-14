# C# ↔ JavaScript bridge and JS modules

> Scope: how the plugin loads, installs, calls and observes the external Puerts
> JavaScript under `js/`, and how a new feature bridge/module is added (V1, plugin
> `1.4.0`, runtime script `@version 4`).
>
> Read with: [`architecture.md`](architecture.md) (§2 layering, §3 boot order, §5.3
> bridge summary), [`reference/70-runtime-integration.md`](reference/70-runtime-integration.md)
> (the #70 install/transport contract), [`../js/README.md`](../js/README.md) (per-file
> game responsibilities). The issue reference documents remain the source of truth for
> each feature's acceptance behaviour; this document is the source of truth for the
> *seam* between C# and JavaScript.

## 1. Why the seam exists

*BlazBlue Entropy Effect* drives its gameplay in JavaScript executed by the game's
Puerts VM. The mod therefore has two extension mechanisms:

| Mechanism | Applies to | Lives in |
|---|---|---|
| Harmony prefixes/postfixes | C# game code, save IO, scene hooks | `Hooks/`, `Saves/`, feature services |
| JS prototype wrappers | gameplay logic inside the VM | `js/bbee_*.js` |

The project rule is **no inline game-override JavaScript in C#**: anything that wraps or
observes a game prototype is an external file under `js/`, evaluated at runtime by
`Runtime/ApJsBridge.cs`. C# never embeds a wrapper string, which keeps the overrides
reviewable, diffable and testable with `node --check`.

Hard constraints that shape everything below:

- **Main thread only.** The VM is entered from the Unity main thread. `ApJsBridge`
  refuses (and reports once) any call made from another thread.
- **No hot reload in V1.** Files are read once at startup; an edit takes effect on the
  next game launch.
- **`Eval` is synchronous and cannot be aborted.** A slow JS chunk blocks the frame
  until it returns; the bridge only measures it and warns.
- **Fail loudly, degrade narrowly.** A missing runtime file blocks AP mutations; a
  missing feature file only disables that feature and is reported in F1.

## 2. Files and install order

`Runtime/ApJsLoader.cs` scans `<plugin directory>/js/**/*.js` recursively, reads each as
UTF-8, computes a SHA-256 and parses an optional `// @version N` marker from the first
12 lines. Each file is logged once at startup:

```text
[AP:JS] [T1] loaded bbee_zones.js path=<...>/js/bbee_zones.js bytes=28102 sha256=<64 hex> version=1
[AP:JS] [T1] loaded 16 external script(s) from <...>/js
```

`ApJsBridge.Initialize` then `Require`s every file it knows about, in this fixed order
(the order is the wrapper order inside one `JsEnv` and is part of the contract):

| # | File | Module name | Responsibility |
|---|---|---|---|
| 0 | `foundation.js` | – | Packaging marker only (not evaluated by the bridge). |
| 1 | `bbee_runtime.js` | – | Namespace, module registry, lifecycle wrappers, JSON host, native UI, ledger IO, gate snapshot. |
| 2 | `bbee_characters.js` | `characters` | Character ownership firewall, starting-character grant. |
| 3 | `bbee_colours.js` | `colours` | Non-DLC character colour grant for owned actors. |
| 4 | `bbee_bootstrap.js` | `bootstrap` | Tutorial skip, fully-open lobby, pedestal, prep guard. |
| 5 | `bbee_difficulty.js` | `difficulty` | Normal/Advanced/Extreme availability, Expert buffs, heat level, progressive Entropy preset, saved/default mode apply and guards. |
| 6 | `bbee_mind.js` | `mind` | Raw vs effective Mind level, crystal usability, Extreme → Advanced boss-kill credit (#152). |
| 7 | `bbee_potential.js` | `potential` | Breed offer-pool gate, `auto_grant` (individual + Co-op/Team both FesActors), potential history. |
| 8 | `bbee_zones.js` | `zones` | Zone completion checks and the shared zone-access gate. |
| 9 | `bbee_bosses.js` | `bosses` | Zone-boss and shared-boss checks. |
| 10 | `bbee_tactics.js` | `tactics` | Live tactics thresholds. |
| 11 | `bbee_tactic_rarity.js` | `tactic_rarity` | Guaranteed tactic rarity floor on new offers (#163). |
| 12 | `bbee_traps.js` | `traps` | Trap room lifecycle and effects (short/burst/legacy zone/run). |
| 13 | `bbee_filler.js` | `filler` | Buffered EP/AP/Repair Kit/Fragmented Mind. |
| 14 | `bbee_reborn.js` | `reborn` | Escape death (internal `Reborn`) per-session grant (#162). |
| 15 | `bbee_deathlink.js` | `deathlink` | Outgoing death, received-link gate. |
| 16 | `bbee_clear.js` | `clear` | Run-clear checks, the run Entropy (`ModelBreedDungeon.baseInfo.heat`, `heatSource=model|run`), the run id/`runSeq` for the goal filters and the one-shot goal (#83, #149). |
| 17 | `bbee_adoption.js` | `adoption` | Read-only existing-save snapshot. |

Order is behavioural, not cosmetic:

- `zones` is installed before `bosses`, so the bosses wrapper wraps the zones wrapper and
  the zone/run check is queued **before** the boss check for the same room finish.
- `characters` is installed before `colours`, so the colour `Login` postfix runs after the
  starting-character grant and its owned-actor check sees the granted character.
- `characters` is installed before `bootstrap`, so the `GetStatusFromServer` postfix
  chain runs character-first.
- `reborn` is installed after `filler`, so both `breedSelfPlayerLoad` prefixes run in a
  stable order (filler first, then the reborn attr write) before the native player load.
- Each feature file sees the same `require` and the same `globalThis.bbee.ap` as the
  runtime; `bbee_runtime.js` must succeed before any feature file is evaluated.

## 3. Install sequence

`ApJsBridge` keeps four bookkeeping sets, all keyed by `Puerts.JsEnv.Idx`:
`InstalledEnvs`, `ModuleLessEnvs`, `WrappersPending`, `FailedEnvs`.

`Tick()` runs from `ApRuntimeHost.Update` after `ApSaveIsolation.Tick`:

1. A scan runs at most every **500 ms** (`InstallRetryMs`).
2. `JsEnv.jsEnvs` is enumerated; entries whose `Idx` is no longer live are dropped from
   every set (scene swaps destroy environments).
3. Nothing is evaluated until `GameGate.IsGameReady` (`GameGlobal.IsReady`) is true.
4. Every env that is not installed and not in backoff receives the install chunk
   (below). A failure is retried after **5 s** (`FailedEnvRetryMs`); after **5**
   consecutive failures the env sets `BlockingError`.
5. An env whose chunk reports `reason:"no-require"` is recorded as *module-less*: this is
   a server/utility VM, not the game VM. It is not an error. A module-less env is given
   one fresh attempt per scene change (`OnSceneChanged` clears the set).
6. If every live env is module-less and none failed, `BlockingError` becomes
   `no JsEnv exposed the game modules`.
7. `BlockingError` is cleared automatically once an env installs again.

`GameGate.IsSafeForApState` requires `ApJsBridge.IsReady && BlockingError == null`, so a
blocking install stops item application, checks and the JS gates — it never falls back
to "pretend the mod is not installed".

### 3.1 The install chunk

The six-line shape matters; do not "simplify" it:

```js
(function (require) {
  try {
    globalThis.__bbee_ap_env_id = <idx>;
    var __bbeeRuntimeJson = (function (require) {
      <bbee_runtime.js>
    })(require);

    try { (function (require) { <bbee_characters.js> })(require); }
    catch (__bbeeCharacterError) { /* console.error, never rethrown */ }
    // ... one guarded block per feature file, in the order of §2 ...

    return __bbeeRuntimeJson;
  } catch (e) {
    return JSON.stringify({ ok: false, reason: "error", error: String((e && e.stack) || e) });
  }
})(typeof require === "function" ? require : null)
```

- The **outer** `try` covers the runtime file only. A runtime failure returns the error
  envelope, so C# can retry and then block.
- Each feature file gets its **own** `try/catch` with a `console.error`, so one broken
  module can never take down the runtime or the other modules.
- `require` is passed as `null` when the env is module-less; `bbee_runtime.js` answers
  `{"ok":false,"reason":"no-require"}` at its top.
- The return value is the **runtime health JSON**, captured before the feature files run.
  That is why a first install logs `modules=0`: `moduleOrder` is still empty when
  `healthJson` is computed. A reinstall (`already=true`) reports the modules that were
  already registered.

### 3.2 Install result

```json
{"ok":true,"already":false,"version":"4","schema":"1","env":0,"modules":0,
 "moduleNames":[],"wrappers":true,"lateInstall":false,"bridge":true,
 "lifecycle":{"loaded":false,"isNew":null,"slot":"","loads":0,"unloads":0},
 "errors":[]}
```

The acceptance log line is:

```text
[AP:JS] [T1] js install env=0 version=4 already=False modules=0 wrappers=yes bridge=yes lateInstall=False eval=3ms sinceStart=812ms
```

It must appear **before** any `save loaded` line on a normal launch. `sinceStart` is
measured from `ApRuntimeHost.Awake`; `eval` is the real `Eval` duration.

### 3.3 Late install and late wrappers

Two independent fallbacks protect the save-load observation:

- `bbee_runtime.js` compares `TsDataSaveManager.loaded === true` with
  `lifecycle.loads === 0`. That means the save was loaded before the wrapper existed →
  `lateInstall:true`, C# logs a warning and publishes `Adopted` with key
  `js-late-install`. The item layer must adopt, never guess "new save".
- If the wrapper could not be installed because `Manager/TsDataSaveManager` was not
  requirable yet (or its prototype was not there), the env stays in `WrappersPending`.
  Every second the bridge calls `lifecycle.install`; when it reports
  `{"installed":true}` the env leaves the set and `Adopted` is published with key
  `js-late-wrappers`.

## 4. Transport: C# → JS

Every call is one synchronous `Eval<string>`:

```js
globalThis.bbee.ap.host.handle("{\"id\":7,\"method\":\"zones.state\",\"args\":{}}")
```

* The request is built by `Utf8JsonWriter` (`{"id":…,"method":…,"args":…}`) and then
  **JSON-escaped into a JS string literal** with `JsonSerializer.Serialize`, so a
  payload can never break out of the literal.
* `Eval<string>` is used instead of `Eval<object>` because of the known #17 generic-store
  failure.
* The chunk name is `bbee_req_<id>` (`bbee_runtime_install` for the install chunk); it
  appears in Eval failure logs.
* Ids come from a static `Interlocked.Increment`, so they are unique per process and
  monotonic. They exist for log correlation and evaluation; a response is not matched
  against a pending table (the call is synchronous).

Response envelope:

```json
{"id":7,"ok":true,"result":{...}}
{"id":7,"ok":false,"error":"module method not found: zones.nope"}
```

`handle()` wraps everything in `try/catch` and always returns a **string**, so a thrown
module error becomes an envelope, never a marshalling exception.

### 4.1 Timeouts, thread guard, logging

| Concern | Behaviour |
|---|---|
| Budget | 250 ms default (`DefaultTimeoutMs`); a call that exceeds it logs a rate-limited warning (`js-slow:<method>`, 10 s) and **still returns the result**. There is no cancellation. |
| Off-thread call | The request is ignored and logged once per process (`... was attempted off the Unity thread and ignored`). Use `ApRuntimeHost.Post` from a worker. |
| Eval exception | Converted to a `JsResponse` with `ok=false, reason:"error"`; logged rate-limited (`js-eval:<chunk>:<env>`, 5 s). |
| Envelope failure | Logged rate-limited (`js-req-fail:<method>:<env>`, 10 s). |
| Invalid JSON | `ParseResponse` logs (`js-parse`, 10 s) and returns `null`; callers treat it as "no answer". |
| Per-bridge timeouts | Feature bridges use 1000 ms; the item applier uses 1500 ms for the ledger read and 2500 ms for the commit. |

### 4.2 The three call helpers

| Helper | Semantics | Used for |
|---|---|---|
| `TryRequest(method, args, out result, timeout)` | First installed env whose **envelope** is `ok:true` wins. | `ui.toast`, `ui.dialog`, `ui.dialogPoll`, `items.clobberProbe` (diagnostics), tests. |
| `TryRequestAny(method, args, accept, out result, out env, timeout)` | Tries every installed env and returns the first payload for which `accept(result)` is true. Keeps the last envelope-ok payload when none is accepted, so the caller can report `reason`. | Every feature module (`module.invoke`), `items.commit`. |
| `RequestAll(method, args, timeout)` | Calls every installed env and returns all envelope-ok payloads. | `events.drain` (each env owns an outbox), `items.ledger.read` (the game env is the one that finds the ledger). |

`TryRequestAny` exists because a process can host more than one `JsEnv`, and two failure
shapes must not be confused:

- an **envelope** failure — `{"ok":false,"error":…}` — for example a module that is not
  registered in that env, because `module.invoke` throws and `handle()` catches it;
- a **payload** failure — `{"ok":true,"result":{"ok":false,"reason":…}}` — for example
  `items.commit` in an env where no save is loaded.

`TryRequest` accepts the first *envelope-ok* response, which can therefore be the wrong
env's refusal. `TryRequestAny` accepts on the payload via `accept(result)`, so a feature
call stays pinned to the env that actually installed the module, and C# still gets the
last envelope-ok payload to report the real `reason` when nothing is accepted.

## 5. Host method catalogue

These are the methods `handle()` accepts. Everything else must go through
`module.invoke`.

| Method | Args | Result | Caller |
|---|---|---|---|
| `ping` | – | `{pong:true, env, version}` | Diagnostics. |
| `health` | – | health object (same shape as §3.2) | Diagnostics/F1. |
| `gate.snapshot` | – | Breed run snapshot (`env, breedRun, breedRunBase, coopRun, teamRun, individual, actorId, dungeonId, phaseIndex, phaseFinished, modeId`) | `GameGate.Tick` (1 Hz, all envs). |
| `lifecycle.state` | – | `{loaded, isNew, slot, loads, unloads, lateInstall}` | Diagnostics. |
| `lifecycle.install` | – | `{installed, lateInstall}` | `CheckPendingWrappers` (1 Hz). |
| `events.drain` | – | `[{type, message, key, json}]`, outbox emptied | `ApJsBridge.Tick` (fast path + 1 Hz). |
| `ui.toast` | `{text, duration, force}` | `{ok}` or `{ok:false, reason}` | `ApUiBridge.TryShowToast`. |
| `ui.dialog` | `{requestId, text, yesNo}` | `{ok, requestId}` | `ApUiBridge.TryShowDialog`. |
| `ui.dialogPoll` | `{requestId}` | `{ok, settled, accepted?, reason?}` | `ApUiBridge.TryPollDialog`. |
| `items.ledger.read` | – | `{ok, found, ledger?, corrupt?, reason?, mirror}` | `ApItemApplier` via `RequestAll`. |
| `items.commit` | `{ledger, refresh}` | `{ok, mirror}` or `{ok:false, reason}` | `ApItemApplier`. |
| `items.refresh` | – | `{ok, hooks}` | `ApItemApplier` (diagnostics/refresh). |
| `items.clobberProbe` | – | `{ok, field, value}` | Diagnostics only (POC A clobber probe). |
| `game.reloadCaches` | – | `{ok, caches}` | `ApSaveIsolation` seed switch (title-only). |
| `game.reload` / `settings.reload` | – | `{ok, started}` | Full `ForceReloadGame` reset; title-only. |
| `modules.list` | – | `["characters","zones",…]` | Diagnostics. |
| `module.invoke` | `{name, method, args}` | module payload | Every `*Bridge`. |

Reasons a host method returns `ok:false`: `no-window-util`, `empty-text`,
`toast-failed`, `dialog-box-busy`, `dialog-box-acquire-failed`, `dialog-failed`,
`save-not-loaded`, `no-save-manager`, `saving`, `no-model-manager`,
`db-mirror-missing`, `no-model-copy`, `missing-ledger`, `commit-failed`,
`ledger-read-failed`, `ledger-presence-failed`, `unknown method`, `module method not
found`.

`save-not-loaded` and `saving` are **retry** signals: the applier calls again on the next
tick. Everything else is terminal for that attempt and is surfaced.

## 6. Module contract

### 6.1 Registration

A feature file is an IIFE that guards twice and then registers:

```js
(function (ap) {
    if (!ap || typeof ap.register !== "function") {
        return;
    }

    // Re-evaluation after a plugin reload must not re-run a healthy installer.
    if (typeof ap.getModule === "function" && ap.getModule("zones")) {
        return;
    }

    ap.register("zones", function (runtime) {
        return {
            arm: applyZones,
            apply: applyZones,
            state: snapshot,
            finishRoom: finishCurrentRoom
        };
    });
})(globalThis.bbee && globalThis.bbee.ap);
```

`runtime.register(name, installer)`:

- creates a module record on first use and appends the name to `moduleOrder`;
- **re-runs** the installer when the module exists but `installed` is false (a previous
  install threw before completing, for example the game module was not requirable yet);
- returns the module record and never throws.

`module.invoke` resolves `runtime.modules[name].api[method]` and throws
`module method not found: <name>.<method>` when the module is missing, not installed, or
the method is not a function. C# turns that into `reason` text for F1.

### 6.2 The method triad

Every gameplay module converges on the same three verbs, plus feature-specific ones:

| Verb | Meaning | Rules |
|---|---|---|
| `arm(args)` | Push the desired state owned by the ledger/plan into the module. | Idempotent; must be safe to call every tick; returns `{ok, armed, patched, …}`. `patched:false` means the wrappers were not installed and C# must report it. |
| `state()` | Read-only snapshot for diagnostics, F1 and fallback polling. | Never mutates the save; must tolerate a missing game module and return `{ok:false, reason}`. |
| `apply(args)` | Push a mutation (new copies, new crystals, a new line set). | Must not be the only path — a pushed event (`TrapState`, `FillerState`) or the 1 Hz `state` poll must reach the same end state. |
| `ensure()` | Multi-step flow that must converge (bootstrap, difficulty, starting character). | Retries internally; reports `busy`/`savePending`. |
| `history()` / `read()` | Read-only data for the progress screen / adoption snapshot. | No wrapper, no mutation, no packet. |
| `debug*` | Diagnostics-only entry points. | Unreachable in Release; callers are compiled out (`#if BBEE_DIAGNOSTICS`). |

Conventions every module follows:

- **Arming is inert by default.** `armed=false` disables the feature; wrapper callbacks
  return the vanilla behaviour untouched.
- **Local mirror.** Any decision that needs a fast answer keeps a mirror of the rule in
  JS (see §7.2) so a missing injected type degrades to the same rules.
- **Counters for F1.** `armed`, `patched`, `errors`, `lastError`, `lastAction`, plus
  feature counters. C# builds a `*Snapshot` record and a `DiagnosticsKey`/`Describe()`
  from them.
- **No C# object kept across scenes.** Re-resolve `require("csharp")` through the existing
  `bridge()/resolveBridge()` helper after a scene change.
- **`runtime.push` is the only way out.** No direct C# call for events.

### 6.3 Per-module reference

| Module | JS file | JS methods | C# bridge (calls) | Arm payload | Outbox event |
|---|---|---|---|---|---|
| `characters` | `bbee_characters.js` | `arm, state, ensureStarting, grantActor, isOwned, removeActor, grantToken` | `ApCharacterBridge` (all) | `enabled, seed, team, slot, slotName, startingCharacter` | – (policy is synchronous) |
| `colours` | `bbee_colours.js` | `arm, ensure, state` | `ApColoursBridge` (all) | `enabled` | – |
| `bootstrap` | `bbee_bootstrap.js` | `arm, ensure, state` | `ApBootstrapBridge` (all) | `enabled, seed, team, slot, slotName, startingCharacter` | – |
| `difficulty` | `bbee_difficulty.js` | `arm, ensure, state` | `ApDifficultyBridge` (all) | `enabled, seed, team, slot, slotName, model, allowForced, regulators, modeLadder, advancedUnlocked, normalUnlocked, startingMinimumEntropy, entropyStep, regulatorMax`; `ensure` also receives `mode`/`modeSource` from `ApDifficultyModePolicy` (#158) | – |
| `mind` | `bbee_mind.js` | `arm, apply, state, creditExtremeBossKill, debugGrantCurrency` | `ApMindBridge` (`arm`, `apply`, `state`; `debug*` is diagnostics) | `enabled, copies, crystals[], advancedBossCrystals[]` | – (`creditExtremeBossKill` is called by `bosses`, #152) |
| `potential` | `bbee_potential.js` | `arm, apply, history, state` | `ApPotentialBridge` (`arm`, `state`, `history`) | `enabled, lines[{actorId, orderId}]` | – |
| `zones` | `bbee_zones.js` | `arm, apply, state, finishRoom` | `ApZonesBridge` (`arm`, `state`, `finishRoom`) | `enabled, zones[]` | `Zone` |
| `bosses` | `bbee_bosses.js` | `arm, apply, state` | `ApBossesBridge` (`arm`, `state`) | `enabled, shared[], zoneBosses[{bossId, zone}], combined[]` | `Boss` (`seq`, `repeat`, `runId`, `runSeq`, `battleClass`; #146); calls `mind.creditExtremeBossKill` on the finish edge (#152) |
| `tactics` | `bbee_tactics.js` | `arm, apply, state` | `ApTacticsBridge` (`arm`, `apply`, `state`) | `enabled, thresholds[]` | – |
| `tactic_rarity` | `bbee_tactic_rarity.js` | `arm, apply, state` | `ApTacticRarityBridge` (`arm`, `state`) | `enabled, scope, copies, floor` | – |
| `traps` | `bbee_traps.js` | `arm, apply, state` | `ApTrapsBridge` (`arm`, `state`) + `ApTrapPolicyBridge` | `enabled, scope, catalog[], pending[], active[], roomCounter, lastRoomKey` | `TrapState` |
| `filler` | `bbee_filler.js` | `arm, apply, state` | `ApFillerBridge` (`arm`, `apply`, `state`) + `ApFillerPolicy` | `enabled, scope, amounts{ep, ap, frag}, pending[{streamIndex, kind}]` | `FillerState` |
| `reborn` | `bbee_reborn.js` | `arm, apply, state` | `ApRebornBridge` (`arm`, `state`) | `enabled, scope, lives` | – |
| `deathlink` | `bbee_deathlink.js` | `arm, apply, ack, state` | `ApDeathLinkBridge` (all) | `enabled, generation` | `DeathLink` |
| `clear` | `bbee_clear.js` | `arm, apply, state` | `ApClearBridge` (`arm`, `state`) | `enabled` | `Clear` (plus the `Clear` check) |
| `adoption` | `bbee_adoption.js` | `read, state` | `ApAdoptionBridge` (`read`) | – (read-only) | – |

Per-field snapshot detail is intentionally not duplicated here; it belongs to the
feature reference (`reference/75-character-firewall.md`, `reference/81-zone-watcher.md`,
…), which also carries the acceptance evidence.

## 7. Transport: JS → C#

### 7.1 The ordered outbox

`runtime.push(type, message, key, json)` appends one record to `runtime.outbox` and calls
`notifyHost()`:

```js
{ type: "Zone", message: "zone finished actor=41 phase=3", key: "zone:41:3", json: "{…}" }
```

- The outbox is capped at **256** entries (`MAX_OUTBOX`); the **oldest** entries are
  dropped first and the loss is silent apart from the gap in the sequence.
- `type` is parsed against `ApEventType`; an unknown value becomes `Error`.
- `key` is the consumer-side dedupe/correlation key (e.g. `zone:41:3`); `json` is an
  opaque, already-serialized payload owned by the consumer.

`notifyHost()` resolves the injected `ApJsBridgeResult` and calls `Push("")` — a pure
wake-up token. When the type is not visible (ClassInjector/Puerts failure), nothing is
lost: `ApJsBridge.Tick` also drains on a **1 Hz timer**, so the outbox is never stranded.
Both paths end in `events.drain`, which is why the fast path is an optimisation only.

`DrainJsEvents` parses one array per env and publishes each record to `ApEventBus` with
`Source = "js"`. Two special cases:

- `SaveLoaded` / `SaveUnloaded` drained from the outbox are **not** published as bus
  events; their `json` is applied through the lifecycle path (`GameGate.OnSaveLoaded` /
  `OnSaveUnloaded`) instead, because that is where watcher baselines reset.
- A malformed record is logged and skipped; one bad event never stops the batch.

Consumers get the event in bus order: `Zone → Boss → Trap → Filler → DeathLink → Clear →
UI` (`ApRuntimeHost.HandleApEvent`). A JS producer must not rely on two events being
handled in the order they were pushed if they are of different types — the bus ordering
is what the watchers see.

### 7.2 Injected statics (the fast channels)

`ClassInjector.RegisterTypeInIl2Cpp<ApJsBridgeResult>()` runs once per process. The type
derives from `Il2CppSystem.Object` because IL2CPP cannot inject a class whose base is a
plain `System.Object` (the failure that produced
`ArgumentException: Class System.Object does not inherit from a class registered in
il2cpp`). JS reaches it through `require("csharp").BbEeArchipelagoMod.Runtime.ApJsBridgeResult`.

| Static | Purpose | Fallback when invisible |
|---|---|---|
| `Push(payload)` | Wake-up; payload ignored. | 1 Hz `events.drain`. |
| `SaveState(json)` | Immediate lifecycle signal (`loaded, isNew, slot, loads, unloads`). | `SaveLoaded`/`SaveUnloaded` record in the outbox. |
| `Runtime(json)` | Install/health result (late-install detection). | Health is also in the install chunk return value. |
| `Log(level, message)` | Routed to `ApLog` (`error`/`warn`/else JS verbosity). | `console.error`/`console.warn`. |
| `DialogResult(id, ok)` | Dialog completion. | `ApUiBridgeResult.DialogResult`, then `ui.dialogPoll`. |
| `CharacterPolicy(json)` | Synchronous starting-character decision. | Local mirror in `bbee_characters.js`. |
| `BootstrapPolicy(json)` | Synchronous tutorial/lobby decision. | Local mirror in `bbee_bootstrap.js`. |
| `TrapPolicy(json)` | Synchronous trap decision. | Local mirror in `bbee_traps.js`. |
| `TrapCommit(json)` | Synchronous trap state commit. | `TrapState` outbox event. |
| `FillerPolicy(json)` | Synchronous filler boundary decision. | Local mirror in `bbee_filler.js`. |

A second injected type, `UI/ApUiBridge.cs#ApUiBridgeResult`, carries `DialogResult`,
`Log`, `GameReloadFailed`, `SettingsReloadFailed`. It is resolved separately (and cached
separately) so a UI-only failure cannot break the runtime channel.

**Why the mirrors exist.** The synchronous policy callbacks are an optimisation for
latency at a game seam (login, room finish, flask load). They are *not* the source of
truth: if the type is invisible, or the JS→C# call throws, the module falls back to the
identical rule implemented locally plus the outbox event. Every mirror therefore has a
C# twin with unit tests (`ApCharacterPolicy`, `ApBootstrapPolicy`, `ApTrapPolicy`,
`ApFillerPolicy`) and the two must be changed together.

### 7.3 Dialogs and toasts

- `ui.toast` maps to `WindowUtil.QueueMessages(text, duration, force)`; duration is
  clamped to 1–10 s, empty text is rejected.
- `ui.dialog` acquires the single `Window/DialogBox` (never stacks), stores a pending
  entry keyed by `requestId`, opens `DialogType.YesNo`/`Confirm`, and settles on:
  1. the native callback,
  2. `box.windowResult` seen by the 100 ms Puerts timer,
  3. `ui.dialogPoll` from C# (the primary channel when timers do not tick),
  4. declared closed after 2 s + 3 consecutive missing polls of `UIUtil.FindWindow`.
- The dialog result is delivered up to three ways — `ApUiBridgeResult.DialogResult`,
  `ApJsBridgeResult.DialogResult`, or the poll — and C# accepts the first one that
  arrives. A 5-minute-old pending entry is discarded on the next open.

## 8. Save lifecycle wrapper

`installLifecycleWrappers()` wraps `Manager/TsDataSaveManager.prototype.LoadData` and
`UnloadData` **once per prototype**:

- `isNew = !ArchiveStrategy.HasArchive(ArchiveEnv.ActiveSlot)` is computed **before** the
  original call (afterwards the archive exists). `slot` is `String(ArchiveEnv.ActiveSlot)`.
- After the original returns, the runtime updates `lifecycle` and calls
  `notifySaveState()` (`SaveState` fast path, outbox fallback).
- The wrapper is marked with `__bbeeWrapper = RUNTIME_VERSION` on the function *and*
  `DSM.__bbeeWrappedVersion` on the class. A second install therefore does not double
  wrap. A re-evaluation of the file with the same `RUNTIME_VERSION` reuses
  `globalThis.__bbee_ap`, calls `rebind()` (re-bind the C# channel, re-check the wrapper,
  re-run late-install detection) and returns `already:true`.
- A **new** `RUNTIME_VERSION` creates a new runtime object and installs new wrappers; the
  previous wrapper is captured as the new "original" and stays chained underneath, so
  save events still reach the old object. Bump the version only together with a
  deliberate wrapper change, and re-test a plugin reload.
- `ApJsBridge.Shutdown()` deliberately leaves the JS wrappers installed and drops only the
  C# bookkeeping, so a plugin reload re-adopts the same environment instead of wrapping
  twice.

## 9. Failure and fallback matrix

| Situation | Effect | Signal |
|---|---|---|
| `bbee_runtime.js` missing/unreadable | `BlockingError`, `Error` event | `js-runtime-missing` |
| Install chunk throws / `ok:false` | Env retried every 5 s, then `BlockingError` after 5 tries | `js-install-<env>` |
| Env has no `require` | Ignored (server VM) | `env=<n> has no game modules` log |
| Every env is module-less | `BlockingError` | `no JsEnv exposed the game modules` |
| Feature file missing | That feature disabled, rest healthy | `js-<feature>-missing` |
| Feature installer throws | Module `installed=false`, error kept in `moduleOrder` diagnostics | `console.error` + `modules` list |
| `LoadData` not observed | `lateInstall`, adoption required | `js-late-install` |
| Wrapper installed late | `WrappersPending` → `lifecycle.install` | `js-late-wrappers` |
| Injected type invisible | 1 Hz outbox drain + policy mirrors | `js install ... bridge=no` |
| JS throws inside a wrapper | Caught by that module's `recordError`; the wrapper returns vanilla behaviour | `Log("error", …)` / `Error` event |
| Outbox overflow | Oldest events dropped (>256 pending) | none (by design) |
| Dialog bridge invisible | Poll path settles it | `dialog result bridge unavailable` |

The runtime's `recordError` is throttled per `where` (10 s) so a 1 Hz snapshot cannot
flood the log or the event bus; a module's own `log()` is not throttled, so emit it on
state changes only.

## 10. Adding a JS module

1. Copy the skeleton of §6.1 (`@version` header, `"use strict"`, IIFE, double guard,
   `register`).
2. Resolve every game module through `tryRequire(name)` + `unwrap(module)`
   (`modules.default` unwrapping is mandatory for `Manager/*`, `Archive/*`, `Server/*`).
   Never `require` at install time without a guard: the module may not be requirable
   during the first frames.
3. Keep an arm-gated `state` object; every wrapper starts with
   `if (!state.armed) return <vanilla result>;`.
4. Make `arm` idempotent and record `patched` truthfully (which seams actually got
   wrapped). Use per-function markers so a re-install does not double-wrap.
5. Push events with `runtime.push(type, message, key, json)`; make `key` stable and
   unique per logical event (the watcher dedupes on it).
6. Provide `state()` even when nothing consumes it yet: F1, the 1 Hz fallback and the
   adoption path all read it.
7. Add the file to `ApJsBridge` (constant + `Require` block + install chunk block, in the
   §2 order), to the csproj packaging check (`VerifyApClientPackaging`), to
   `REQUIRED_JS` in `tools/release/build_mod_release.py`, and to the table in
   `js/README.md`.
8. Add the C# bridge and watcher per §11, then document the feature in
   `docs/reference/`.

Rules that are easy to get wrong:

- Do not patch `LoadData`/`UnloadData` in a feature file.
- Do not store a C# object reference across scenes.
- Do not read or write the save from JS except through the runtime's `items.*` methods.
- Do not emit a location check from JS; emit the game fact, let the watcher map the key
  through `slot_data.location_ids`.
- Do not swallow an install failure: the module must end up `installed=false` so F1
  reports it.

## 11. Adding the C# side

A feature bridge is a small static class with three jobs: serialize the request,
tolerate "no answer", and expose a typed snapshot.

```csharp
public static class ApZonesBridge
{
    private const int TimeoutMs = 1000;

    public static bool Arm(bool enabled, IReadOnlyCollection<int> zones)
    {
        var args = JsonSerializer.Serialize(new { enabled, zones = ApZonePolicy.Normalize(zones) });

        return TryCall("zones.arm", args, out var root, out _)
               && GetBool(root, "ok")
               && (!enabled || GetBool(root, "patched"));
    }

    private static bool TryCall(string method, string args, out JsonElement root, out string detail)
    {
        root = default;
        detail = string.Empty;

        var accepted = ApJsBridge.TryRequestAny(
            "module.invoke",
            BuildModuleRequest(method, args),
            payload => PayloadHasOk(payload),
            out var raw,
            out _,
            TimeoutMs);

        if (string.IsNullOrEmpty(raw))
        {
            detail = string.IsNullOrEmpty(ApJsBridge.BlockingError)
                ? "the JS zones module did not answer"
                : ApJsBridge.BlockingError;
            return false;
        }

        // parse raw into root; return false with detail on invalid JSON
        return accepted;
    }
}
```

Rules:

1. **Accept on the payload** (`payload => GetBool(root, "ok")`), not on the envelope.
2. **Return `false` with a reason** rather than throwing; the watcher surfaces it in F1
   and retries on the next poll when the reason is retryable (`save-not-loaded`,
   `saving`).
3. **Report `BlockingError`** in the detail when no module answered, so the F1 row says
   "the runtime is blocked" instead of "the module ignored me".
4. **Snapshot** every field F1 needs, plus `DiagnosticsKey` (a stable string used to
   suppress unchanged log lines) and `Describe()` (the F1 line).
5. **No game logic** in the bridge: it schedules, validates the payload and reports. The
   decision lives in a pure `*Policy` with tests, or in JS.
6. Register the bridge/watcher in `ApRuntimeHost.InitializeClient` and forward the event
   type in `ApRuntimeHost.HandleApEvent` **before** the UI.
7. Add the F1 row in `ApDiagnostics`, a pure-contract test for the policy, and the
   reference document.

## 12. Debugging

Log categories are the first place to look (`ApLog` category `JS`):

| Line | Meaning |
|---|---|
| `loaded <file> ... sha256=... version=...` | Loader saw the file (compare the hash with the copy in the game folder). |
| `js install start envs=<n>` | First scan reached `GameGlobal.IsReady`. |
| `js install env=… version=… already=… modules=… wrappers=… bridge=… lateInstall=… eval=…ms` | Install result; the acceptance line. |
| `C# result bridge registered (ApJsBridgeResult)` | Fast JS→C# channel exists. If missing, expect `bridge=no` and 1 s latency. |
| `env=<n> has no game modules; runtime not installed there` | Module-less env, expected. |
| `request '<m>' took <n>ms (budget 250ms)` | Slow chunk; the frame was blocked that long. |
| `request '<m>' failed in env=<n>: …` | Envelope `ok:false`; the reason is the JS error. |
| `lifecycle wrappers installed late in env=<n>` | `LoadData` was missed; adoption path. |

Other tools:

- **F1 panel**: `ApDiagnostics` prints per-feature snapshot rows (`armed`, `patched`,
  counters, `lastError`, `lastAction`), the JS dir/version, installed env count and
  `BlockingError`.
- **`node --check js/*.js`**: the CI gate (`.github/workflows/mod-ci.yml`) runs it for
  every file; run it locally before copying.
- **A Node mock harness** (not committed in V1) is the way to exercise arming, dedupe
  and the fallback paths without launching the game: stub `require`, `globalThis`,
  `console`, and the game classes the module touches.
- **Do not debug by editing a file in the game folder**: the plugin loads from its own
  `js/` folder next to the DLL; copy the whole folder after a rebuild (see `CONFIG.md`).

## 13. Versioning the JavaScript

Two markers exist and they mean different things:

| Marker | Where | Meaning |
|---|---|---|
| `// @version N` | first lines of every `js/*.js` | Informational. Parsed by `ApJsLoader`, logged, and included in the loader line. It does not gate anything at runtime. Bump it whenever the file's contract changes. |
| `RUNTIME_VERSION` | `bbee_runtime.js` | Functional. Part of the wrapper marker (`__bbeeWrapper`, `DSM.__bbeeWrappedVersion`) and of the reuse check for `globalThis.__bbee_ap`. Bump it only for a wrapper/registry change, and re-test a plugin reload. |
| `SCHEMA_VERSION` | `bbee_runtime.js` | Reported in the install/health payload as `schema`. Informational in V1; the ledger has its own `schemaVersion`. |

The JS never decides what the mod version is: the plugin version (`BbEeArchipelagoMod.csproj`)
and the world version (`worlds/bbee/version.py`) are the source of truth, checked by
`tools/apworld/check_versions.py`. Every shipped file is listed in `REQUIRED_JS` in
`tools/release/build_mod_release.py`; the release builder fails when one is missing from
the build output and scans the rest of the output so an unexpected module cannot be
silently dropped. A new module that is not added to `REQUIRED_JS` will not ship.

## 14. References

- [`architecture.md`](architecture.md) — layering, pump order, contracts.
- [`reference/70-runtime-integration.md`](reference/70-runtime-integration.md) — the #70
  install/transport/event-bus contract and its validation log.
- [`../js/README.md`](../js/README.md) — per-file game responsibilities and the module
  API list.
- [`reference/74-item-ledger.md`](reference/74-item-ledger.md) — `items.ledger.read` /
  `items.commit` semantics and the mirror requirement.
- [`reference/88-ui-and-messaging.md`](reference/88-ui-and-messaging.md) — native toast
  and dialog behaviour.
- [`reference/71-save-isolation.md`](reference/71-save-isolation.md) — why the lifecycle
  wrapper owns `isNew`.
- [`reference/91-v1-acceptance.md`](reference/91-v1-acceptance.md) — the in-game
  evidence matrix.
