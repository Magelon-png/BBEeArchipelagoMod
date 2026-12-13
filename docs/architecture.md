# Plugin architecture

> Scope: the C# BepInEx mod in this repository (4.0.0).
> Related: [`reference/69-plugin-foundation.md`](reference/69-plugin-foundation.md),
> [`reference/70-runtime-integration.md`](reference/70-runtime-integration.md),
> [`reference/72-ap-client.md`](reference/72-ap-client.md),
> [`reference/74-item-ledger.md`](reference/74-item-ledger.md),
> [`reference/88-ui-and-messaging.md`](reference/88-ui-and-messaging.md),
> [`js-bridge.md`](js-bridge.md),
> [`js/README.md`](../js/README.md).
>
> This document explains how the pieces fit together. The issue-specific reference
> documents remain the source of truth for each feature's acceptance contract.

## 1. Runtime shape

The mod is a **BepInEx 6 IL2CPP** plugin for the PC build of *BlazBlue Entropy Effect*.
It targets `net6.0` but is loaded by the game's Unity runtime; the game assemblies are
compile-only references and are never shipped.

Three processes collaborate:

| Layer | Runs on | Owns |
|---|---|---|
| **C# plugin** | Unity main thread + worker threads | Harmony hooks, the AP socket, save IO, item application, the UI |
| **Puerts JavaScript** | The game's JS VM, invoked from the main thread | Game-logic observation and overrides, loaded from `js/*.js` next to the DLL |
| **Archipelago server** | Remote | The authoritative item stream, checked-location set, hints and goal |

The C# side never contains inline game-override JavaScript (project rule). Anything
that wraps a game prototype lives in an external file under `js/` and is evaluated by
`ApJsBridge`.

Two `MonoBehaviour` components are created from `Plugin.Load`:

- `Runtime/ApRuntimeHost.cs` — the headless core (event pump, client, watchers,
  services, item applier, JS bridge).
- `UI/ApUiHost.cs` — the display-only surface (chip, panels, dialogs, toasts).

Both are made persistent with `DontDestroyOnLoad`.

## 2. Layering and dependency direction

```text
Plugin.cs
  ├─ Config/            ApConfig, ApMode, ApSecrets, ApLoginSettings
  ├─ Hooks/SavePaths    Harmony prefixes on the account-path statics
  ├─ Saves/             ApSaveIsolation, ApSavePaths, ApSessionSidecar
  ├─ Runtime/           ApRuntimeHost, ApEventBus, ApJsBridge, GameGate, ApHotkeys,
  │                     ApDiagnostics, ApJsLoader, ApLog, ApVersion, WatcherBase
  ├─ ApClient/          ApClient (IApClient), ApSender, ApItemStream, ApSlotData,
  │                     ApDrift, ApHint, ApServerMessage
  ├─ Items/             ApItemApplier, ApItemApplyEngine, ApItemLedger, handlers
  ├─ feature modules/   Characters, Potential, Mind, Zones, Bosses, Tactics, Clear,
  │                     Traps, Fillers, DeathLink, Bootstrap, Difficulty, Adoption
  └─ UI/                ApUiHost, ApUiEvents, ApUiOverlay, ApSettingsScreen,
                        ApUiLogPanel, ApUiChat, ApProgressScreen, ApUiBridge
```

Dependency rules:

1. **Pure policies and catalogs** (`*Policy`, `*Catalog`, `DungeonMode`, `ApItemKey`,
   `ApItemLedger`, `ApItemStream`, `ApItemApplyEngine`, `ApSlotData`, `ApDrift`, `ApHint`,
   `ApMessageColor`, `ApChatCommands`, `ApUiLog`, `ApProgressPolicy`) must not touch
   Unity, IL2CPP or the AP socket. The MSTest project compiles a selected list of these
   files without game DLLs; this is the fast contract suite.
2. **Bridges** (`*Bridge`) translate a typed C# request/response to the JSON shape of an
   external JS module. They are main-thread only and never mutate the save.
3. **Watchers** derive from `Runtime/WatcherBase`: one install attempt, a 1 Hz poll
   fallback, a baseline/adoption hook and a per-save dedupe set.
4. **Services** (`ApCharacterService`, `ApBootstrapService`, `ApDifficultyService`,
   `ApAdoptionService`, `ApProgressService`) own multi-step flows that do not fit the
   watcher shape.
5. **UI** consumes `ApEventBus` events and read-only snapshots. It never reads the
   socket or mutates game state. Feature modules never build their own UI.
6. **`ApClient` is the only owner of `Archipelago.MultiClient.Net`.** Feature code sees
   `IApClient` and `ISessionInfo`, never the library session or a socket.

## 3. Boot and frame order

### 3.1 `Plugin.Load`

1. `ApLog`, `ApPaths` and `ApConfig` are initialized.
2. `ApDataFiles.VerifyEmbedded()` checks the embedded `traps.json`, `ui_strings.json`
   and `dlc.json`.
3. `ApMode.Initialize()` snapshots the slot/seed: a configured slot arms AP; an
   unusable seed blocks instead of falling back to vanilla.
4. `ApSaveIsolation.Initialize()` + `Hooks.SavePaths.Install()` redirect the account
   writable paths before the game's `TsConfigDataManager.Start`.
5. `ApRuntimeHost` is added; its `Awake` creates the JS loader, the client, the item
   handlers, the watchers and the services.
6. `ApUiHost` is added; it waits for `GameGlobal.IsReady`, `UIManager` and TMP before
   building anything.

### 3.2 `ApRuntimeHost.Update` (one main-thread pump)

The order is deliberate; do not reorder without checking the feature docs:

```text
ApSaveIsolation.Tick   namespace bootstrap / sidecar
ApJsBridge.Tick        install per JsEnv, drain JS events, wrapper health
GameGate.Tick          refresh the JS run snapshot at 1 Hz
ApWatchers.Tick        1 Hz feature polls (zones, bosses, mind, traps, …)
ApHotkeys.Poll         named hotkeys with scene/modal guards
ApClient.Tick          main-thread packet pump, sender, reconnect
ApCharacterService     login/ensure and grant repair
ApBootstrapService     tutorial/lobby/pedestal
ApDifficultyService    mode availability
ApItemApplier.Tick     ledger read/apply/commit
ApEventBus.Drain       single ordered consumer pass
DrainMainThreadQueue   actions posted by socket/background workers
```

`ApEventBus.Drain` forwards each event to the feature watchers **before** the UI:

```text
Zone → Boss → Trap → Filler → DeathLink → Clear → UI
```

This is how a finished zone/boss/clear is queued even when the same event also has a
UI consequence (forced loss, dialog, toast). There is exactly one drain and the UI is
the last consumer.

### 3.3 Scene and save lifecycle

- `NOAH.Scene.SceneManager.PostSceneLoad` invalidates `GameGate`, calls
  `ApJsBridge.OnSceneChanged()` and publishes `SceneChanged`.
- `PreSceneUnload` invalidates the gate and publishes `SceneChanged { loaded=false }`.
- The JS runtime wraps `TsDataSaveManager.LoadData`/`UnloadData`; load/unload publishes
  `SaveLoaded`/`SaveUnloaded` and resets every watcher's baseline and claim set.
- `Plugin.Unload` unregisters hotkeys, shuts the client, watchers, JS bridge and UI
  down and uninstalls the Harmony prefixes.

## 4. Threading model

| Thread | May do | Must not do |
|---|---|---|
| Unity main | Everything: game objects, save IO, JS, UI, item mutation | Block on the network |
| Connect worker | `ArchipelagoSession.ConnectAsync`, login, seed switch | Touch Unity or the save |
| Sender worker | Serialize and send packets from a bounded queue | Touch Unity or the save |
| MultiClient callbacks | Copy packets/DTOs into the inbox | Touch Unity or the save |
| JS VM | Game logic, only entered from the main thread | Outlive the scene |

`ApRuntimeHost.Post(Action)` is the only bridge from a worker to the main thread.
`ApEventBus` is lock-free (`ConcurrentQueue`) and capped at 4096 events. The main-thread
queue and the event bus drain with a 64-item budget per frame.

`ApJsBridge` is main-thread only. A call made off-thread is reported and ignored.

## 5. Contracts

### 5.1 `slot_data` (server → mod)

The world is the only source of numeric ids and keys. `ApClient/ApSlotData.cs` parses
and validates the login payload:

- `schema_version` and `catalog_version` must match the compiled contract exactly;
- `world_version` must share the major version; a newer server minor warns, an older
  one connects silently;
- the complete `item_ids`/`location_ids` maps are reversible and family-complete;
- DLC packs used by the seed must be installed;
- retired ids/keys are rejected.

Drift (`ApDrift`) compares the server's `checked ∪ missing` set with the declared map
and the watcher registry. Unknown server ids are flagged; they are never used to send
a check.

Full contract: [`reference/63-slot-data.md`](reference/63-slot-data.md).

### 5.2 Item stream and ledger

The server item stream is the authority. It is rebuilt in memory from `ReceivedItems`
indexes (`index: 0` replaces, `index == Count` appends, anything else is a gap/Sync).
It is never persisted.

The save-resident ledger (`ModelClientCustomData.customData["bbee_ap"]`, schema 1) owns:

- identity: seed, team, slot, slot name, starting character;
- exactly-once state: `lastAppliedIndex`, FNV-1a prefix hash, `unmappedItems`;
- desired state: characters, potential lines, Mind crystals, progressive zone copies, Mind
  copies;
- one-shot queues: pending/active traps, AP/Fragmented Mind buffered fillers; the
  permanent EP/Repair Kit received counts are desired state (#165);
- progress: cleared actors, qualified goal progress (`qualifiedActors`/`qualifiedClears`), `victorySent`, adoption flag.

`ApItemApplyEngine` is pure. It refuses to rewind (`BlockedAhead`), refuses a changed
prefix (`BlockedHash`), stops before an unknown id (`StoppedUnmapped`), retries or
rejects a handler failure, and advances the cursor only after a successful mutation.
`ApItemApplier` schedules the read, the JS commit (`items.ledger.read` /
`items.commit`) and one `ManualSave` per batch.

Full contract: [`reference/74-item-ledger.md`](reference/74-item-ledger.md).

### 5.3 JS bridge

`ApJsBridge` installs a wrapper in every live Puerts environment. The wrapper:

1. evaluates `js/bbee_runtime.js` (namespace, module registry, save/UI/item plumbing);
2. evaluates the feature files in a fixed order (characters, colours, bootstrap, difficulty,
   mind, potential, zones, bosses, tactics, tactic_rarity, traps, filler, reborn,
   deathlink, clear, adoption);
3. returns a health JSON string.

Calls use a JSON envelope:

```json
{ "id": 12, "method": "module.invoke", "args": { "name": "zones", "method": "state" } }
```

JS pushes events through the injected `ApJsBridgeResult.Push` static type, which feeds
the same `ApEventBus`. Synchronous policy callbacks (`CharacterPolicy`,
`BootstrapPolicy`, `TrapPolicy`, `TrapCommit`, `FillerPolicy`) are optional fast paths;
each module keeps a local mirror so a Puerts marshalling failure degrades to the event
or 1 Hz poll path instead of blocking the feature.

Every file declares a `@version` marker and is inert while its `armed` flag is false.
Editing a file takes effect on the next game launch (no hot reload).

Full module table and per-file responsibilities: [`js/README.md`](../js/README.md).
The transport envelopes, install chunk, per-module method contract, fallback matrix and
the checklists for adding a module or a bridge are in [`js-bridge.md`](js-bridge.md).

### 5.4 Save isolation

`Hooks/SavePaths` rewrites the account-relative keys so AP play never sees the vanilla
tree:

```text
<account>/Save/<n>                 → <account>/Ap/<seed>/Save/<n>
<account>/PlayerData               → <account>/Ap/<seed>/PlayerData
<account>/ap-session.json          provenance sidecar
<account>/Settings/                shared (not save data)
```

The namespace state machine is `Disabled → Pending → Ready`, with `Foreign` (save files
without a sidecar, adoption required) and `Blocked` (unsafe, no item/check may apply).
`GameGate.IsSafeForApState` requires AP armed + Ready + a loaded save + a healthy JS
runtime + no blocking install error.

Full contract: [`reference/71-save-isolation.md`](reference/71-save-isolation.md).

## 6. Main flows

### 6.1 Connect and login

```text
ApConfig / ApSecrets
      │
      ▼
ApClient.ConnectAsync (worker) ──► MultiClient.Net ──► server
      │                                   │
      │ login packet                      │ Connected / slot_data
      ▼                                   ▼
ApSlotData.TryParse ──► DLC check ──► identity/seed validation
      │                                   │
      │                                   ├─ TryApplyConnectedSeed → Ap/<seed>/
      │                                   └─ ApDrift report
      ▼
ApEventBus: Connected ──► UI chip/toast, watchers arm, applier starts
```

A missing DLC pack blocks **before** the AP save is created or loaded. A seed change
from the title reloads the account caches; a different seed with a loaded save is refused
until the game returns to the title.

`ApClient` states: `Disabled` (AP off), `Idle`, `Connecting` (one attempt under the outer
watchdog), `Connected`, `Backoff` (1/2/4/8/15/30 s with jitter) and `Blocked` (a terminal
identity/config error; no retry until the player acts).

### 6.2 Item receipt

```text
ReceivedItems packet (worker)
      │ copy
      ▼
ApClient inbox ──► ApItemStream (index rules, prefix hash)
      │ main pump: only the new tail is published as ItemReceived
      ▼
ApItemApplier
      ├─ read ledger via items.ledger.read
      ├─ identity + cursor + hash gate (ApItemApplyEngine)
      ├─ for each item: IItemHandler.Apply
      │       Character / MindUpgrade / MindCrystal / Potential / ZoneAccess /
      │       Trap / Filler
      ├─ push desired state through the JS arm/apply calls
      └─ one items.commit (SaveCustomData + DB mirror + ManualSave)
```

An unknown item id is recorded in `bbee_ap.unmappedItems` and the cursor stops before
it; a later version can repair it with `ApUnmappedRepairPolicy` without replaying the
whole stream.

### 6.3 Location check

```text
Game event / 1 Hz poll
      │
      ▼
JS module (zones, bosses, tactics, clear, mind, potential history)
      │ ApEventBus event (or module state)
      ▼
Feature watcher ──► Catalog + Policy (pure)
      │ key → slot_data.location_ids
      ▼
IApClient.CheckLocation(id)
      │ pending set (survives a disconnect)
      ▼
ApSender ──► server ──► RoomUpdate / CheckedLocationsUpdated
      │
      └─ client merges the authoritative checked set (no reconnect needed)
```

The client absorbs duplicates locally and the server absorbs them too. A check queued
while disconnected stays pending and is sent after the next login.

### 6.4 Existing-save adoption

```text
Missing ledger (ApLedgerStartPolicy)
      │
      ▼
ApAdoptionService.Begin
      ├─ native Yes/No consent (never adopts silently)
      ├─ js/bbee_adoption.js read-only snapshot
      ├─ ApAdoptionPolicy rebuilds the ledger from the AP stream prefix
      │     (characters/potentials as data, Mind/crystals/tactics/shared bosses
      │      only when corroborated; zones and clears are never adopted)
      ├─ skip one-shot traps/fillers
      ├─ cursor = stream end, prefix hash stored, adopted = true
      ├─ one items.commit / ManualSave
      └─ queue the corroborated locations once, retry across a disconnect
```

A mismatch (seed/team/slot/starting character, corrupt or too-new schema,
`BLOCK_AHEAD`, `BLOCK_HASH`) shows a blocking dialog and applies nothing. A declined
adoption is sticky for the loaded save.

### 6.5 UI

`ApUiEvents` turns the event stream into notices, dialogs and an `ApUiState` snapshot.
`ApUiHost` serializes native dialogs, probes blocking windows at 4 Hz, builds the
overlay once and owns the hotkeys:

| Hotkey | Default | Surface |
|---|---|---|
| `UI/Hotkey` | `F1` | Details/diagnostics panel |
| `UI/ProgressHotkey` | `F2` | Per-character progress screen |
| `UI/LogHotkey` | `F3` | Received/Sent/Server events/Hints log |
| `UI/ChatHotkey` | `F4` | Chat and commands |
| `UI/LogTabHotkey` | `F11` | Cycle log tabs while open |
| `UI/SettingsHotkey` | `F9` | Login screen (title only) |

Only one AP modal owns the input at a time. Opening is refused over a native dialog, a
transition, the login screen or another panel. Input isolation is applied only while a
panel is open.

### 6.6 Progress screen

`ApProgressService` builds the model from the **session's own** `slot_data` maps, not
from frozen counts. `ApProgressPolicy` groups the keys into characters and the four
shared location families, and carries the effective mind level (#177: raw level from the
mind watcher, copies from the ledger, formula in `ApMindPolicy`). F2 has Characters,
Shared and Progression tabs (#178); `IApClient.IsLocationChecked` / `IsLocationPending`
supply the status. `ApProgressCache` keeps the last live model keyed by seed/team/slot for
offline reading and never relabels a cached model as live. Potential history is read-only
through `potential.history` at 1 Hz only while the screen is open.

## 7. Module catalogue

| Path | Responsibility | Key entry points |
|---|---|---|
| `Config/` | BepInEx config, boot-time mode, session-only password, login draft | `ApConfig`, `ApMode`, `ApSecrets` |
| `Runtime/` | Host, event bus, JS bridge, loader, logs, hotkeys, gate, watcher base | `ApRuntimeHost`, `ApEventBus`, `ApJsBridge` |
| `Saves/` | `Ap/<seed>/` namespace, sidecar, bootstrap, foreign/blocked states | `ApSaveIsolation` |
| `Hooks/` | Harmony path rewrite | `SavePaths` |
| `ApClient/` | State machine, connect/send workers, inbox, stream, `slot_data`, drift, hints | `ApClient`, `IApClient` |
| `Items/` | Ledger, pure applier, scheduler, key parser, handlers, repair | `ApItemApplier`, `ApItemApplyEngine` |
| `Characters/` | Character firewall, starting-character grant, ownership policy | `ApCharacterService` |
| `Potential/` | Breed potential offer-pool gate and history | `ApPotentialWatcher` |
| `Mind/` | Raw vs effective Mind level, crystal usability, Extreme → Advanced boss-kill credit (#152) | `ApMindWatcher` |
| `Zones/` | Zone completion checks and shared zone-access gate | `ApZonesWatcher` |
| `Bosses/` | 136 zone-boss and 3 shared-boss checks, the combined Gearhulk credit, the #152 mind hand-off and the #186 zone 1–4 route pin | `ApBossesWatcher` |
| `Tactics/` | 10 live tactics thresholds | `ApTacticsWatcher` |
| `Clear/` | Per-character clear checks, the configurable victory condition and the qualified-clear filters (#149) | `ApClearWatcher` |
| `Traps/` | Trap tier policy, room lifecycle, commit | `ApTrapsWatcher` |
| `Fillers/` | Buffered EP/Repair Kit/AP/Fragmented Mind | `ApFillerWatcher` |
| `DeathLink/` | Per-run send, received-link gate, no echo | `ApDeathLinkWatcher` |
| `Bootstrap/` | Tutorial skip, open lobby, pedestal, prep guard | `ApBootstrapService` |
| `Difficulty/` | Normal/Advanced/Extreme availability, Expert buffs, progressive Entropy setup, the Heat Regulator floor and the saved/default mode policy (#158) | `ApDifficultyService`, `ApDifficultyModePolicy` |
| `Adoption/` | Consent, snapshot, plan, ledger rebuild, mismatch UX | `ApAdoptionService` |
| `Dlc/` | DLC table and store entitlement check | `ApDlcEntitlement` |
| `UI/` | Chip, details, progress, log, chat, login, dialogs, toasts | `ApUiHost`, `ApUiEvents` |
| `Data/` | Embedded trap/UI/DLC catalogs and override reader | `ApDataFiles` |
| `Diagnostics/` | Debug-only probes, cheats and self-tests (**not in Release**) | `BreedGodMode`, `*Probe` |

## 8. Safety invariants

These are non-negotiable; a change that breaks one is a defect:

1. **No guessed ids.** Numeric item/location ids and keys come from the validated
   `slot_data`; unknown ids are recorded, never substituted.
2. **Exactly once.** The stream index is the identity; the ledger cursor + hash gate
   prevents a replay, a rewind or a duplicate effect.
3. **Main thread only.** No game object, save or UI mutation from a worker or a socket
   callback.
4. **Fail closed.** A blocked save namespace, a missing JS module, an invalid config or
   a failed handler stops the feature instead of silently disabling it.
5. **Vanilla isolation.** An unconfigured/vanilla save never enters AP code paths; AP
   files live under `Ap/<seed>/`.
6. **No inline JavaScript.** Game overrides live in `js/` and are loaded from disk.
7. **Idempotent installs.** Every JS wrapper and service install is safe to run twice
   (scene change, plugin reload, late install).
8. **Release boundary.** Diagnostics types, config entries and hotkeys are compiled
   out of Release; `DiagnosticsReleaseGuardTests` enforces it.
9. **Ordered drain.** Feature watchers handle an event before the UI; the UI is never
   a second bus.

## 9. Extension guide

### 9.1 Add a location family

1. Add the ids/keys to the world catalog and regenerate `slot_data` and fixtures.
2. Add a pure `*Catalog` (frozen keys + `HandledLocationKeys`) and `*Policy` (decision
   + arm signature).
3. Add the JS observer to a new or existing module in `js/`; make it inert while
   `armed=false` and idempotent.
4. Add a `*Bridge` (`arm`/`state`) and a `*Watcher : WatcherBase` that validates the
   event, maps the key through `slot_data.location_ids` and calls `CheckLocation`.
5. Register the watcher in `ApRuntimeHost.InitializeClient`, forward its event type in
   `HandleApEvent` before the UI, and add the JS file to `ApJsBridge`, the csproj
   packaging check and `js/README.md`.
6. Add the F1 row in `ApDiagnostics`, unit tests, a Node `--check`/mock harness and the
   reference doc under `docs/reference/`.

### 9.2 Add an item family

1. Extend `ApItemKey` and the world item map.
2. Add the ledger field/queue (schema 1 is additive: add a field, do not change an
   existing one).
3. Implement `IItemHandler` with `Applied`/`Retry`/`Reject`; validate the payload and
   let the engine advance the ledger.
4. Add the accessor on `ApItemApplier`, a JS `arm`/`apply` push if the game needs a
   desired state, and the handler registration.
5. Add tests for the payload, the ledger mutation and the policy; add the reference doc.

### 9.3 Add a UI panel

1. Build it under `UI/` with `ApUiTheme`/`ApUiInputIsolation`; no second `EventSystem`
   and no `GraphicRaycaster` outside the open panel.
2. Register the hotkey in `ApConfig` (with conflict repair) and `ApUiHost`, and add
   `IsXOpen` to `ApUiHost.AnyPanelOpen`.
3. Add strings to `Data/ui_strings.json` (English only) and follow `LEXICON.md` for
   player-facing names.
4. Add open/close/blocking/scene/unload tests and update the F1 row.

### 9.4 Add a diagnostics probe

Only under `Diagnostics/` or a `*Probe.cs`/`*SelfTest.cs` name, inside
`#if BBEE_DIAGNOSTICS`, with a `[Diagnostics]` config entry and a hotkey that does not
collide with a production key. Update `DiagnosticsReleaseGuardTests`. See
[`AGENTS.md`](../AGENTS.md).

## 10. Testing map

| Layer | Command | Coverage |
|---|---|---|
| Pure contracts | `dotnet test tests/BbEeArchipelagoMod.Tests` | slot_data, ledger, stream, policies, catalogs, adoption, progress, UI log/chat |
| C# build | `dotnet build -c Debug` / `-c Release` | Compile, packaging target, interop boundary |
| JS syntax | `node --check js/*.js` | One file at a time |
| JS static contracts | `dotnet test` (`JsHardeningTests`) | Module ids, versions, verified game modules, bridge-field presence, data-source registry |
| JS behaviour | `node tools/js-tests/run.js` | Runtime registry with no game modules, live/restore data sources, clear/deathlink/filler paths |
| World | `python -m pytest worlds/bbee/test` + matrix | Catalog, logic, generation, UT, packaging |
| Release | `python tools/release/build_mod_release.py` + `--verify` | Artifact contents, hashes, diagnostics exclusion |
| CI mod gate | `.github/workflows/mod-ci.yml` | Contract tests, `node --check`, JS harness, release-script syntax (no game files) |
| In-game | `docs/reference/91-v1-acceptance.md` | Real room, save, UI, DeathLink, goal |

## 11. Build and release boundary

The repository never contains game assemblies, extracted JavaScript, game data or
saves. `dlls/` is a local, git-ignored interop reference folder; CI cannot build the
plugin without it, so the release packaging job runs on a **self-hosted runner** with
the game installed (see [`../tools/release/README.md`](../tools/release/README.md)).

Release output (`dist/`):

```text
BbEeArchipelagoMod-1.4.0.zip
  BbEeArchipelagoMod-1.4.0/
    BepInEx/plugins/BbEeArchipelagoMod/
      BbEeArchipelagoMod.dll
      Archipelago.MultiClient.Net.dll
      Newtonsoft.Json.dll
      js/*.js
    README.md
    CHANGELOG.md
    release-manifest.json
    SHA256SUMS
```

The artifact README is the release-specific `tools/release/README.artifact.md`; the
repository README is not copied because its documentation links are repository-relative.

`build_mod_release.py` refuses a dirty tree (unless explicitly overridden), a plugin
version that disagrees with the world, a missing dependency, a leaked game DLL and a
DLL that still contains a diagnostics type. The zip is deterministic (fixed timestamp
from the commit, sorted entries) and accompanied by a SHA-256 file.
