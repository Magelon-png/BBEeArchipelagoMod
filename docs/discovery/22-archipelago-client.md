# Discovery 22 — The Archipelago client stack

> Issue: [Magelon-png/BBEeArchipelagoMod#22](https://github.com/Magelon-png/BBEeArchipelagoMod/issues/22)
>
> Goal: establish the minimum viable Archipelago client inside the mod — connect, authenticate,
> receive/send items and locations, stay in sync and fail gracefully under IL2CPP/BepInEx without
> blocking the Unity main thread or corrupting save state.
>
> Status: **discovery + live POC (2026-11-23)**. The stack, configuration/session storage,
> handshake, threading model, reconnect state machine, error surfaces and test harness were
> established from the official client source, the AP 0.6.8 server, and a throwaway in-game
> `BbEeApClientPoc` validated against a local AP 0.6.8 room (library `6.7.1`, BepInEx
> `6.0.0-be.793`, .NET `6.0.7`, Unity `2022.3.62f2`, Wine `11.0`). The POC was removed after
> validation; the evidence is kept outside the repository.
>
> **Overlap with #14:** this document owns the connection state and the item/location packet
> stream. The UI host in [discovery 14](14-in-game-ui.md) is a consumer only: the client pushes
> `Connecting/Connected/Disconnected`, identity, items, locations and the last error into the
> main-thread event queue that `ApUiHost` drains. The client never touches uGUI, Puerts or the
> save from a socket callback. The #14 `Eval<string>`/main-thread constraints apply unchanged.

## 0. Answers at a glance

| Issue question | Answer |
|---|---|
| Which client implementation? | **Embed the official `Archipelago.MultiClient.Net` 6.7.1 library** (net6.0/netstandard2.0, MIT, no native dependencies). It ships the protocol packets, data-package cache, `DeathLink`, hints and data storage; a hand-rolled WebSocket client would duplicate all of that, and an external process adds packaging/IPC/lifecycle costs. |
| Does it work under IL2CPP/BepInEx? | **Yes, validated in-game.** The plugin folder contained `BbEeApClientPoc.dll`, `Archipelago.MultiClient.Net.dll` and `Newtonsoft.Json.dll`; BepInEx loaded all three and the client connected to AP 0.6.8. The library uses `System.Net.WebSockets.ClientWebSocket`, which is already in the game's bundled .NET 6 runtime; there is no native plugin. |
| Is there a reconnect built in? | **No.** A session is a single `ClientWebSocket`; when it closes, the polling/send loops exit. The mod must own a state machine that discards the session and creates a new one. |
| How is the connection configured and persisted? | Three layers: **BepInEx config** (host, port, TLS, slot name, password, tags — machine-scoped), **`Ap/ap-session.json`** (seed/slot/team identity — save-namespace-scoped, #6), and the **in-save `bbee_ap` ledger** (item cursor — save-scoped, #17). Connection *state* is ephemeral and is never saved. |
| What does the handshake look like? | `CreateSession(new Uri("ws://host:port"))` (or `wss://`) → subscribe to `Socket.PacketReceived`/`SocketClosed`/`ErrorReceived`/`SocketOpened` **before** login → `TryConnectAndLogin(game, slot, ItemsHandlingFlags.AllItems, version: 0.6.8, tags: ["DeathLink"]?, password, requestSlotData: true)` → validate seed/slot/slot_data → consume the `index: 0` replay and live tails. |
| How are packets dispatched to the main thread? | Socket/polling/thread-pool callbacks only **copy and enqueue** into a `ConcurrentQueue`. A Unity `Update()` pump drains it (bounded per frame) and fans out to the #14 UI, the #17 save applier (same main-thread turn) and the #12/#13 features. Blocking connect and send calls live on dedicated worker threads, never on the Unity thread. |
| Reconnect/backoff? | A supervised state machine: `Disabled → Idle → Connecting → Connected → Backoff → Connecting`. No auto-reconnect in the library. Backoff `1,2,4,8,15,30 s` (jitter, cap 30 s); reset on success; terminal errors (`InvalidSlot`, `InvalidGame`, `InvalidPassword`, `IncompatibleVersion`) stop retrying and show a dialog. The game keeps running while disconnected. |
| What happens to the game while disconnected? | Nothing blocks. Live item effects are held by the #17 ledger/replay; local location checks are derived from game state and re-sent after reconnect; DeathLink and traps are **not** queued across a disconnect (they would fire later in an unrelated state). |
| How are errors surfaced? | Transient network loss: status dot/red chip + one toast (#14). Terminal login errors: a native `DialogBox` with the mapped error; details in the F1 panel and the BepInEx log. Never crash, never log the password. |
| Does connection state belong to the AP session identity? | The **identity** (game/seed/team/slot) belongs to `ap-session.json`; the **cursor** belongs to the save (#17). Connection state is not identity. A save whose ledger identity differs from the login identity is blocked/adopted before any item is applied. |
| Minimal test harness? | Local AP 0.6.8 AppImage + a generated `ChecksFinder` room + a console client + the in-game POC (see §7). The POC was run end-to-end on 2026-11-23; §8 has the evidence. |

## 1. Decision: embed `Archipelago.MultiClient.Net`

### 1.1 Options considered

| Option | IL2CPP/BepInEx | NuGet/assembly loading | Protocol/features | Maintenance | Verdict |
|---|---|---|---|---|---|
| **Official `Archipelago.MultiClient.Net` 6.7.1** | Managed-only net6.0 asset; uses `System.Net.WebSockets.Client`, which is present in the game's .NET 6 runtime. **Validated in-game.** | `PackageReference`; the DLLs can sit next to the plugin or in `BepInEx/core`. The package ships `Newtonsoft.Json` for net6.0. | Complete: packets, data package, players/room state, items/locations, `DeathLink`, hints, data storage, `PrintJson`/message log. | Owned by the AP community; MIT; versioned with AP. | **Chosen.** |
| Hand-rolled WebSocket + JSON client | Same runtime, but you own the `ClientWebSocket` lifecycle, reconnect, packet schema and versioning. | No Newtonsoft dependency if using `System.Text.Json`. | Re-implements everything, including the data package cache and DeathLink/hints/storage. | High: every AP protocol change is ours. | Rejected for V1. |
| External client process (AP `TextClient`, Python, …) | Avoids in-process compatibility issues. | Needs a separate runtime/executable and packaging. | Full protocol for free. | IPC, process lifecycle, firewall, two things to install/update, no clean failover. | Rejected for V1. |

The protocol surface is large enough that a hand-rolled client is a separate project, and the
external-process design fights the "one plugin, in-game UI" requirement. The library's known
weaknesses (no reconnect, blocking sends, replay semantics) are handled by a thin supervisor
layer in the mod; they do not justify re-implementing the protocol.

### 1.2 Library surface used by the mod

`Archipelago.MultiClient.Net` 6.7.1 (the version used by the POC and the #12/#17 designs):

| API | Purpose |
|---|---|
| `ArchipelagoSessionFactory.CreateSession(Uri)` | Create a session against an explicit `ws://` or `wss://` URI. Prefer this overload; see §3.2. |
| `ArchipelagoSessionFactory.CreateSession(string host, int port)` | Convenience overload; it builds an `unspecified://` URI and **probes `wss://` first, then falls back to `ws://`**. |
| `session.TryConnectAndLogin(game, name, flags, version, tags, uuid, password, requestSlotData)` | Blocking connect+login (up to ~8 s internally). Run on a worker. |
| `session.ConnectAsync()` / `session.LoginAsync(...)` | Async split of the same handshake, if a non-blocking flow is preferred. The same 4 s internal timeouts apply. |
| `session.Socket.PacketReceived` | Raw packet stream on the polling thread. **Subscribe before login.** Used for the #17 ordered `ReceivedItems` stream. |
| `session.Socket.SocketOpened/SocketClosed/ErrorReceived` | Lifecycle/error events, also on background threads. `SocketClosed` can fire more than once (observed). |
| `session.ConnectionInfo.Team/Slot/Game/Tags/Uuid` | Local identity; `Team/Slot` are set by `Connected`. |
| `session.RoomState.Seed/Version/GeneratorVersion/HasPassword/...` | Room metadata from `RoomInfo`. `Seed` is available at login. |
| `session.Players.GetPlayerName(slot)` | Slot name (fallback: configured name). |
| `session.Items.AllItemsReceived/ItemReceived/GetItemName` | High-level item view. **Do not use for the cursor**: the replay re-fires events and the snapshot has no order contract (#17). Use the raw packet. |
| `session.Locations.AllLocations/AllLocationsChecked/...` | Location universe and server-confirmed checks; useful to reconcile local checks after reconnect. |
| `session.Locations.CompleteLocationChecks(...)` | Sends a `LocationChecksPacket`. Uses the **blocking** `SendPacket`; see §4.4 and §8.4. |
| `session.DataStorage`, `session.Hints` | Victory status (#10), hints (#14). The synchronous getters block up to 2 s; see §4.6. |
| `session.CreateDeathLinkService()` | #12; `EnableDeathLink`, `SendDeathLink`, `OnDeathLinkReceived`. |
| `session.SetGoalAchieved()` | #10; sends `StatusUpdatePacket` with `ClientGoal` (uses the blocking send path). |

### 1.3 Packaging and build constraints

- The plugin targets **`net6.0`** (the game runtime is .NET 6.0.7). The library's `net6.0` asset is
  used; the package also ships `netstandard2.0` and older TFMs.
- The `net6.0` package contains `Archipelago.MultiClient.Net.dll` and `Newtonsoft.Json.dll`;
  `websocket-sharp.dll` is only for the old .NET Framework targets. On net6.0 the library uses
  `System.Net.WebSockets.ClientWebSocket` and `System.Net.WebSockets`.
- The game's runtime already ships `System.Net.WebSockets.Client.dll` and
  `System.Net.WebSockets.dll` under `<game>/dotnet/`; no extra native plugin is required.
- In the POC, all three DLLs were placed in a plugin subfolder
  (`BepInEx/plugins/BbEeApClientPoc/`) and BepInEx resolved them. Package them next to the plugin
  (or in `BepInEx/core` if a future BepInEx loader changes the probing) and test on the target
  build. Do **not** copy game assemblies.
- The game's `BepInEx/interop` already contains an IL2CPP `Newtonsoft.Json.dll` (assembly version
  `13.0.0.0`); the package ships `Newtonsoft.Json` `11.0.0.0`. The POC loaded successfully with
  both present, so the binding is compatible. Log the resolved identity at startup
  (`typeof(Newtonsoft.Json.JsonConvert).Assembly.FullName`) and verify on future game/BepInEx
  updates. The library uses the standard `JsonConvert`/`JToken` APIs, which are stable across
  those versions.
- The library constructor sets the process-global
  `ServicePointManager.SecurityProtocol = Tls12 | Tls13`. It did not fail under Wine 11; note it
  as a side effect and do not change it elsewhere.
- `DataPackageCache` writes its cache under
  `Environment.SpecialFolder.LocalApplicationData/Archipelago/Cache/datapackage/...` (inside the
  Proton prefix). The write is best-effort and catches its own errors; it is not part of the save.
- The POC DLL hash was `e405f5eb9129810a191851fdda80ac4f88572e1c4dc5bb6f190a89ac7f98a041`
  (`BbEeApClientPoc.dll`). The POC was removed after validation.

## 2. Configuration and session persistence

### 2.1 Three layers, three lifetimes

| Layer | Scope | Contents | Authority |
|---|---|---|---|
| `BepInEx/config/<plugin-guid>.cfg` | This installation/machine | Host, port, TLS scheme, slot name, password, DeathLink/tags, timeouts, backoff, debug | Connection settings only |
| `<account>/Ap/ap-session.json` (discovery 06) | One AP save namespace | Seed, slot name, team, game, game version, timestamps | Session identity link |
| `ModelClientCustomData.customData["bbee_ap"]` (discovery 17) | One save slot | Item cursor, prefix hash, desired-state counters, trap queue | Item application authority |

Connection **state** (`Connecting/Connected/Backoff`) is ephemeral and lives only in memory. Do not
save it; a launch always starts `Disabled` or `Idle` and re-connects from config. The UI can show
the last error/seed from the sidecar before the socket is up.

### 2.2 BepInEx config shape

Illustrative (the implementation can rename keys; keep the semantics):

```ini
[Connection]
Enabled = true
Host = archipelago.gg
Port = 38281
UseTls = false              ; ws:// vs wss://; false for a local/LAN server
SlotName = Alice
Password =                  ; optional; see §2.4
Game = BlazBlue Entropy Effect
DeathLink = true

[Client]
ConnectTimeoutSeconds = 10  ; outer watchdog around the library's 4 s + 4 s
ReconnectInitialSeconds = 1
ReconnectMaxSeconds = 30
SendTimeoutSeconds = 3
MaxPacketsPerFrame = 100

[Debug]
EnableLocalTestRoom = false ; only for the ChecksFinder POC room
```

- **Game name is a constant in production**, not a free-form user setting: it must exactly match
  the AP world's `game` string, and a typo is a terminal `InvalidGame`. Keep an advanced/debug
  override only if needed for local tests.
- **TLS** belongs to the connection config, not the slot; `wss://` is required behind a TLS
  reverse proxy. The `(host, port)` overload's implicit `wss` probe is not a substitute (§3.2).
- **Password**: the AP room password travels in the `Connect` packet. BepInEx config is plaintext
  on disk. Acceptable for a local file if documented, but never write it to `ap-session.json`, the
  save or the log; mask it in the #14 config screen. A prompt-only mode (do not persist) is the
  safer default for shared machines; decide in the implementation issue.
  **Superseded by #89:** the production choice is prompt-only. `Config/ApSecrets.cs` holds the
  password for the process; the `Client/Password` config entry was removed and legacy lines are
  scrubbed.
- The config is read at plugin load. Changing the session (server/slot/seed) requires a restart or
  an explicit disconnect/reconnect with a matching save; do not silently apply a different
  session to an existing `Ap/` save (#6).

### 2.3 `ap-session.json` extension

Discovery 06 defines the sidecar as the namespace identity. Extend it with the fields the client
needs to validate a login (do not add the cursor, password or connection state):

```json
{
  "schemaVersion": 1,
  "game": "BlazBlue Entropy Effect",
  "seed": "36489069557933308751",
  "slotName": "Alice",
  "team": 0,
  "slot": 1,
  "gameVersion": "<AssetManager.FullVersion at creation>",
  "clientVersion": "0.1.0",
  "createdAt": "2026-11-23T21:00:00Z",
  "lastConnectedAt": "2026-11-23T21:10:00Z"
}
```

Rules:

- Write it atomically (temp + rename) when the AP namespace is first used, not on every connect.
- On login, compare `game`/`seed`/`slotName`/`team` with `session.RoomState.Seed`,
  `session.ConnectionInfo.Team/Slot` and the configured slot. A mismatch is a **blocking**
  condition: do not apply items or checks; show the mismatch in the #14 dialog and let the player
  choose the right session or move/rename `Ap/`.
- A missing sidecar with an existing `Ap/Save/*` is the #6 foreign/imported-save case; require
  adoption (#17) before applying anything.
- The sidecar is a diagnostic mirror, never the item cursor. The cursor rolls back with the save.

### 2.4 What is not persisted

- The AP password (never in the sidecar/save/log).
- The socket/session object, tags update state, pending `ReceivedItems` batches.
- DeathLink and trap effects received while disconnected (drop; see §5.7).
- The data-package cache is the library's own, machine-scoped, best-effort cache.

## 3. Connect and login handshake

### 3.1 Order matters

```csharp
// Connection worker thread, never the Unity main thread.
var uri = new Uri(useTls ? $"wss://{host}:{port}" : $"ws://{host}:{port}");
var session = ArchipelagoSessionFactory.CreateSession(uri);

// 1. Subscribe BEFORE login: the initial index-0 ReceivedItems replay is sent immediately
//    after Connected and must not be missed.
session.Socket.PacketReceived += packet => inbox.Enqueue(Copy(packet)); // socket thread
session.Socket.SocketClosed  += reason => inbox.Enqueue(new Closed(reason));
session.Socket.ErrorReceived += (ex, ctx) => inbox.Enqueue(new Error(ex, ctx));
session.Socket.SocketOpened  += () => inbox.Enqueue(new Opened());

// 2. Login (blocking, up to ~8 s internally; wrap in an outer 10 s watchdog).
var tags = deathLinkEnabled ? new[] { "DeathLink" } : Array.Empty<string>();
var result = session.TryConnectAndLogin(
    game: GameName,                 // constant, e.g. "BlazBlue Entropy Effect"
    name: slotName,
    itemsHandlingFlags: ItemsHandlingFlags.AllItems, // 7: start inventory + all items
    version: new Version(0, 6, 8),  // protocol version; default is 0.6.0
    tags: tags,
    password: password,
    requestSlotData: true);

if (!result.Successful) { /* map LoginFailure (§6) */ return; }

// 3. Identity + slot_data validation (before applying anything).
var success = (LoginSuccessful)result;
var seed = session.RoomState.Seed;
var team = session.ConnectionInfo.Team;
var slot = session.ConnectionInfo.Slot;
// compare with ap-session.json / the selected save ledger; block on mismatch.
```

Why subscribe before login: the server sends `Connected`, then the `ReceivedItems { index: 0 }`
replay, then any `PrintJson` packets. The library's login task completes on `Connected`; the
replay can arrive **a few milliseconds later** (observed: `LOGIN_OK` at `10.223`, replay at
`10.224–10.226`). A client that snapshots `session.Items.AllItemsReceived` at login can see
`items=0` and then apply nothing. The raw packet subscription is the source of truth.

### 3.2 Use an explicit `ws://`/`wss://` URI

`CreateSession(string host, int port)` builds an `unspecified://host:port` URI. The socket helper
then tries `wss://` first and falls back to `ws://`:

```csharp
if (uri.Scheme != "unspecified") { await Socket.ConnectAsync(uri, ...); return; }
try { await Socket.ConnectAsync(uri.AsWss(), ...); ... }
catch { errors.Add(...); Socket = CreateWebSocket(); }   // discard the failed TLS socket
try { await Socket.ConnectAsync(uri.AsWs(), ...); } catch { ... throw; }
```

Against a plain `ws://` server this **always** produces a failed TLS handshake first. The AP 0.6.8
server logs it as `connection rejected (400 Bad Request)` on every connect (`LogOutput`/server
log), and it adds a round trip. Pass an explicit URI and avoid the probe:

```csharp
var session = ArchipelagoSessionFactory.CreateSession(new Uri("ws://127.0.0.1:38281"));
```

If TLS is configured, pass `wss://` and let `ClientWebSocket` do the handshake directly. The
`(host, port)` overload is convenient for diagnostics only.

### 3.3 Connect packet fields

| Field | Value / source | Notes |
|---|---|---|
| `game` | Constant (`BlazBlue Entropy Effect`) | Must match the world; `InvalidGame` otherwise. |
| `name` | Configured slot name | Case-sensitive; `InvalidSlot` for a typo. |
| `password` | Config/prompt | `InvalidPassword`; never logged. |
| `version` | `new Version(0, 6, 8)` or the library default `0.6.0` | The server enforces a minimum per slot and, with `compatibility = 0`, an exact match. 0.6.8 accepted 0.5.0 and 9.9.9 but refused 0.0.1; treat `IncompatibleVersion` as terminal. |
| `tags` | `["DeathLink"]` when enabled; otherwise `[]` | Tags are part of the login; `EnableDeathLink()` is a no-op when the tag is present. |
| `items_handling` | `ItemsHandlingFlags.AllItems` (7) | Required for the #17 full replay; includes starting inventory and own items. |
| `uuid` | Let the library generate, or persist a stable per-session UUID | In AP 0.6.8 the `Connect` handler does not emit `SlotAlreadyTaken` (the enum exists for other/older servers). A stable UUID is a future reconnect nicety, not save identity. |
| `slot_data` | `true` | Validated by the mod (#21 DLC/characters, trap/world contract). |

There is no separate `ConnectSlot` call in the library: `TryConnectAndLogin`/`LoginAsync` sends
the single `Connect` packet with the game, slot name, password, version, tags and
`items_handling`. Do **not** send the `Tracker`/`TextOnly`/`NoText` tags in V1: the mod has its
own in-game UI and consumes raw packets; `DeathLink` is the only tag V1 needs. (`Tracker`/`NoText`
change the server's text/`PrintJson` behavior and are meant for external tracker clients.)

### 3.4 Packet order observed on AP 0.6.8

```
RoomInfoPacket
DataPackagePacket (one per game whose cache checksum is missing; the POC saw two)
ConnectedPacket
ReceivedItemsPacket { index: 0, ... }   // only when start inventory or received items exist
JoinPrintJsonPacket / TutorialPrintJsonPacket
```

- The data package is requested per game when the cache checksum is missing. It can arrive
  before/around `Connected`; item names may be unresolved for a very early item. Use
  `ItemDisplayName` (`Item: <id>` fallback) and resolve names later if needed.
- **An empty item stream produces no `ReceivedItems` packet at all** on AP 0.6.8:
  `if (start_inventory or items) and not client.no_items: reply.append({...})`. A fresh slot
  therefore completes login with `items=0` and no packet. Do not wait forever for a replay; treat
  "no packet after a short grace period" as an empty stream (or use `session.Locations`/the save
  ledger to decide). This is a refinement of #17's "`index: 0` with an empty list" wording.
- `ReceivedItems { index: 0 }` is a full replay of `start_inventory + received`; on every new
  connection, not just the first. Live tails continue at non-zero indexes.

### 3.5 Item replay timing and the #17 cursor

- Build the ordered stream from `ReceivedItemsPacket.Index` + `Items[]`, not from
  `session.Items.ItemReceived` (it re-fires every replay item because `ItemInfo` has no
  `Equals`) and not from `AllItemsReceived` (a `ConcurrentDictionary` snapshot).
- The login call returning does **not** mean the replay has been consumed. Buffer packets until
  `RoomInfo.Seed` is available, then validate the identity and apply.
- The POC's reconnect replayed **two** items: one from an earlier console session, one from the
  POC's first check. That is the expected full-stream behavior; the #17 cursor suppresses both.
- The server `Connected` packet also carries `checked_locations`/`missing_locations`; use them to
  reconcile the local pending-check set after a reconnect.

### 3.6 `slot_data` validation

Validate before applying items:

- `starting_character`, `dlc_characters`, trap item list, `deathlink_enabled` (whatever the world
  publishes — see #21/#13/#12).
- Compare DLC/characters with `SdkManager.IsDlcInstalled` (#21) and the local ownership state
  (#3/#5). A missing required DLC pack is a blocking error: the seed may be unwinnable.
- `slot_data` is optional (`requestSlotData: true` does not guarantee the world fills it). Do not
  crash on missing keys; log and use the local config/defaults.
- Do not trust `slot_data` for item IDs or game buff IDs; keep the #13 `traps.json` and the #11
  potential mapping in the mod.

## 4. Threading model

### 4.1 Observed threads

In the in-game POC (BepInEx/IL2CPP, Unity 2022.3.62f2):

| Work | Thread observed |
|---|---|
| Plugin `Load`, `AddComponent<Host>`, Unity `Start`/`Update` | `T1` (Unity main thread) |
| `TryConnectAndLogin` (called by our worker) | `T41` (`AP-POC-Worker`) |
| `ClientWebSocket` polling / `PacketReceived` / `SocketClosed` | `T7`, `T42`, `T43`, `T84`, … (thread pool) |
| `CompleteLocationChecks` (blocking send) | `T83`, `T85`, `T3` (a short-lived sender thread) |
| Main-thread queue draining (`Update`) | `T1` |

The thread IDs are not stable across runs; the important fact is that **no packet callback ran on
the Unity main thread**, and the main-thread pump ran on thread 1.

### 4.2 Main-thread pump

```csharp
// ApUiHost.Update() / ApClientHost.Update(): Unity main thread.
void Update()
{
    var budget = 100;
    while (budget-- > 0 && _inbox.TryDequeue(out var ev))
        Dispatch(ev);                    // UI events, item batches, location confirmations

    // The #17 applier and the save write happen in the same main-thread turn as the batch.
    if (_pendingItemBatch.Count > 0)
        _applier.Apply(_pendingItemBatch); // JS/puerts + ManualSave() at the batch boundary

    _ui?.SetConnectionState(_state, _lastError, _seed, _slot);
}
```

Rules:

- The socket handler must be **O(1)**: copy the packet's fields into a POCO and enqueue. Do not
  resolve item names, touch Unity/Puerts, read/write the save, call `DataStorage`, or take locks
  held by the main thread.
- Bound the queue. A malicious/broken server can flood packets; drop/merge routine events after
  the cap (keep errors/DeathLink). The #14 UI already caps toasts.
- Drain with a per-frame budget; a full replay can be thousands of items. Batch the #17 apply
  and save once per batch, not once per item.
- Do not call `Update` logic from a `Task`/`Thread`; use the queue.

### 4.3 Connect worker

`TryConnectAndLogin` is synchronous and can block for ~8 s (4 s connect + 4 s login timeout, plus
DNS/TCP). It must run on a dedicated worker (or `Task.Run`), never in `Update`, a packet callback
or the UI. The worker:

1. reads the config and computes the URI,
2. creates a fresh session and subscribes,
3. calls `TryConnectAndLogin` under an outer 10 s watchdog,
4. validates identity/slot_data,
5. publishes `Connected` to the main-thread queue,
6. exits; the session lives on with its polling/send tasks.

A failed attempt must **discard** the session object. The library's connect timeout does not
cancel the underlying `Task`/socket; never reuse a half-connected session. An outer watchdog can
move the **state machine/UI** to `Backoff` but cannot abort the blocking library call; the worker
thread returns when the library's own 4 s + 4 s timeouts expire.

### 4.4 Send worker and the blocking-send hazard (critical)

The library's `SendPacket` is **blocking and unbounded**:

```csharp
public void SendPacket(ArchipelagoPacketBase packet) =>
    SendMultiplePacketsAsync(packet).Wait();       // waits for the SendLoop task

public Task SendMultiplePacketsAsync(params ArchipelagoPacketBase[] packets)
{
    var tcs = new TaskCompletionSource<bool>();
    foreach (var p in packets) sendQueue.Add(Tuple.Create(p, tcs));
    return tcs.Task;                                // completed by SendLoop
}
```

`SendLoop` runs only while `Socket.State == WebSocketState.Open`. If the socket closes, the loop
exits and any queued task is **never completed**. A test on a disconnected session reproduced
both hangs:

```
after disconnect: socket.Connected=False
sending location 81003 on closed socket (background thread)...
CompleteLocationChecks HUNG after 4s (blocking SendPacket on closed socket)
SendPacketAsync(SayPacket) on closed socket...
SendPacketAsync HUNG after 4s
```

Consequences:

- Never call `CompleteLocationChecks`, `CreateHints`, `UpdateHintStatus`, `SetGoalAchieved`,
  `SetClientState`, `Say`, `UpdateConnectionOptions`, or `SendPacket` on the Unity main thread or
  a packet callback. A dead socket would freeze the game or the polling loop.
- Use a dedicated **sender worker** with a bounded queue, and send raw packets with a bounded
  `SendPacketAsync(...).Wait(timeout)`; on timeout, mark the session dead and force a reconnect.
  Use `new LocationChecksPacket { Locations = ids }` rather than
  `Locations.CompleteLocationChecks` so the mod owns the pending set and the timeout.
- `CompleteLocationChecksAsync` is also not a reliable completion signal: it uses
  `Task.Factory.StartNew(async ...)` and returns the outer task before the send completes. Do not
  `await` it expecting the packet to be on the wire.
- The library itself uses `SendPacket` from the polling thread for a `SyncPacket` on a gap and
  from the `ReceivedItemsHelper`. That is safe while the send loop is alive; do not add your own
  blocking sends to the polling thread.
- A hung sender thread cannot be aborted cleanly. Prefer `SendPacketAsync` + timeout; if a
  `SendPacket` call is unavoidable, run it on a disposable thread and let it die with the old
  session.

### 4.5 Save/JS interaction

- The #17 applier runs on the Unity main thread in the same turn as the ledger update; the socket
  handler never touches the save.
- Do not apply items before `TsDataSaveManager.loaded`, before the sidecar/ledger identity check,
  or before the #17 reconciliation. Buffer the stream in memory; the server will replay on the
  next connect if the save is not ready.
- `ManualSave()` at batch boundaries only; no write-ahead journal (#17).
- A reconnect while a save is loading is fine: the stream is buffered; application waits for the
  main-thread pump and the ledger check.

### 4.6 Data storage, hints and victory calls

- `DataStorageHelper.GetValue` waits up to 2 s for a `Retrieved` reply and throws if called from
  the `PacketReceived` thread (the reply cannot be processed by the same polling loop). It also
  hitches the Unity thread if called there. Use `GetClientStatusAsync`/`GetHintsAsync` from a
  worker, or the `Track*` events marshalled to the main thread.
- `HintsHelper.CreateHints`/`UpdateHintStatus` use the blocking send path; run them on the sender.
- `SetGoalAchieved()` uses `SendPacket`; run it on the sender, after the clear location has been
  sent (#10).
- `TrackHints`/`TrackClientStatus` raise callbacks on the socket thread; enqueue them.

## 5. Reconnect and backoff state machine

### 5.1 States

```
Disabled ──enable──> Idle ──config/identity ok──> Connecting
   ^                    ^                            │
   │                    │                            ├─ success ──> Connected
   │                    │                            │                │
   │                    └──── terminal error <───────┘                │ socket closed / send timeout
   │                                                                  v
   └────────────────────────────── stop/disable <────────────── Backoff ──> Connecting
```

| State | UI (#14) | Behavior |
|---|---|---|
| `Disabled` | no chip / gray | AP mode off; no socket. |
| `Idle` | gray `AP: waiting for save` | Config loaded; waiting for a save/identity or the title screen. |
| `Connecting` | yellow | Connect worker running; one attempt under a 10 s outer watchdog. |
| `Connected` | green | Session alive; packets flowing; sends allowed. |
| `Backoff` | red/yellow | Socket closed or a transient failure; retry after the backoff delay. |
| `Blocked` | red + native dialog | Terminal identity/version/DLC/password error; no retry until the player acts. |

### 5.2 No reconnect in the library

`ArchipelagoSocketHelper.ConnectAsync` starts the polling and send loops once; `PollingLoop`
exits when `Socket.State != Open`; `SendLoop` exits on the same condition. There is no "resume"
API. The only correct reconnect is:

1. discard the old session and its in-memory stream buffer; keep the #17 cursor, pending-check set
   and UI state — the server will replay the full stream,
2. create a new `ArchipelagoSession`, re-subscribe all handlers,
3. login with the same identity/tags/slot_data request,
4. validate the identity, wait for the `index: 0` replay, reconcile checked locations,
5. resume the sender/UI.

Do not reuse the old session object; its socket cannot be reopened.

### 5.3 `SocketClosed` is not exactly-once

The POC's forced disconnect logged **two** `SOCKET_CLOSED` events for one close (one from
`DisconnectAsync`'s explicit `OnSocketClosed`, one from the polling loop receiving the close
frame). A remote close may fire once or twice depending on timing. The state machine must be
idempotent: a `Closed` event only transitions if the session generation matches and the state is
`Connected`/`Connecting`; otherwise ignore it. The same applies to `ErrorReceived` and
`SocketOpened`.

### 5.4 Backoff

- `1 s, 2 s, 4 s, 8 s, 15 s, 30 s` with ±20% jitter; cap at 30 s; reset the sequence on a
  successful login.
- Do not reconnect in a tight loop on `InvalidSlot`/`InvalidGame`/`InvalidPassword`/
  `IncompatibleVersion` — those are terminal until the player fixes the config.
- On `Connection timed out.` with no error code (server down/unreachable), retry with backoff; the
  console test returned this in ~48 ms when nothing was listening, so the UI should not flap.
- On `SlotAlreadyTaken` (older servers), backoff and retry; a second client may still own the slot.
- On a send timeout or a dead `Socket.Connected`, force the state to `Backoff` and discard the
  session; do not keep a zombie sender.

### 5.5 Error classification

| Signal | Class | UI | Retry? |
|---|---|---|---|
| `InvalidSlot` | Terminal config | Dialog: slot name not found | No (edit config) |
| `InvalidGame` | Terminal config/build | Dialog: game mismatch | No |
| `InvalidPassword` | Terminal auth | Dialog/prompt | No until password changes |
| `IncompatibleVersion` | Terminal version | Dialog: client/server version | No (update one side) |
| `SlotAlreadyTaken` (legacy) | Transient | Toast/status | Yes, backoff |
| `Connection timed out.` (no code) | Transient network | Red dot/toast | Yes |
| Socket error/closed, send timeout | Transient | Red dot/toast | Yes |
| Identity/sidecar mismatch | Blocking save state | Dialog + adoption/choose session | No, until resolved |
| DLC/slot_data missing (#21) | Blocking seed | Dialog with missing packs | No, until installed/regenerated |
| Packet/JSON parse error | Transient/log | F1 + log | Keep session; the library may send `InvalidPacket` |

### 5.6 What happens to the game while disconnected

- The game keeps running; no modal blocker for a transient disconnect. The status chip/dot turns
  red and a toast is queued (#14). Terminal errors use the native dialog.
- The UI/feature layers do not poll the session; they only receive events. A disconnect leaves
  the last known seed/slot visible plus a red dot.
- The #17 ledger is untouched; when the session returns, the replay tail is applied from the save
  cursor. No items are lost; no item is applied twice.
- Do not pause/unpause the game, lock input, or unload the save on a disconnect.

### 5.7 Pending work across a disconnect

| Work | Behavior |
|---|---|
| Received items | Server replays the full stream; #17 applies the tail from the cursor. No local retry queue needed. |
| Local location checks | Keep a pending set derived from game state (not from the socket). After reconnect, re-send unconfirmed checks (`AllLocationsChecked` from `Connected` tells you what the server has). |
| DeathLink (outgoing/incoming) | Do **not** queue across a disconnect; a stale link would kill the player later (#12). |
| Traps | The client does not keep its own trap queue. The #13/#17 ledger owns the pending trap queue (persisted with the save); on reconnect, apply the replay tail from the cursor and keep the ledger's pending traps. Do not add a second in-memory queue that could double-apply. |
| Hints | The UI can retry a `CreateHints` call after reconnect; the hint is not a game effect. |
| Victory goal | Re-check `DataStorage.GetClientStatusAsync(slot)` after reconnect (#10); never resend blindly. |

### 5.8 Session identity, adoption and the save

- The `ap-session.json` identity and the #17 ledger identity are the gates. A different
  seed/slot/team is not a reconnect; it is a different session and must not be applied to the
  current save.
- A save with no ledger (imported/old) is **adoption**, not replay (#17): rebuild progression
  sets, skip one-shot effects, set the cursor to the current stream length, warn.
- A save ahead of the server or with a changed prefix hash is a blocking error; do not rewind
  silently.
- If the player connects to the wrong session while a save is loaded, block before the first item
  is applied. The sidecar check can happen at login, before the save identity is known; the
  ledger check happens when the save loads. Both are required.

## 6. Error surfaces

### 6.1 `LoginFailure`

`LoginResult` is either `LoginSuccessful` (`Team`, `Slot`, `SlotData`) or `LoginFailure`
(`ErrorCodes`, `Errors`). The library maps:

| `ConnectionRefusedError` | Message |
|---|---|
| `InvalidSlot` | The slot name did not match any slot on the server. |
| `InvalidGame` | The slot is set to a different game on the server. |
| `SlotAlreadyTaken` | The slot already has a connection with a different uuid established. |
| `IncompatibleVersion` | The client and server version mismatch. |
| `InvalidPassword` | The password is invalid. |
| `InvalidItemsHandling` | The item handling flags provided are invalid. |
| (unknown) | `Unknown error: <code>.` |

A pure network failure is **not** a code: `ErrorCodes = []`, `Errors = ["Connection timed out."]`
(observed with the server down). Treat it as transient.

### 6.2 Mapping to the #14 surface

- **Transient**: red status dot/chip, one toast `AP disconnected: <short>`; retry in the
  background. Do not open a dialog for every retry.
- **Terminal login**: native `DialogBox` with the message + the configured host/slot (never the
  password); the F1 panel shows the raw error array. Stop retrying until the config changes.
- **Identity/ledger**: native Yes/No dialog (choose session / adopt / abort). Block item
  application while it is open.
- **DLC/slot_data**: native dialog with the missing packs (#21) and an optional "open store"
  action; a missing starting character makes the seed unplayable.
- **Victory**: native dialog after the clear location + goal packet (#10).
- **Logs**: `BepInEx` log + an in-memory ring for F1. Redact the password; truncate long
  item/location names; include the session generation and thread ID for support.

### 6.3 Never crash, never hang

- Wrap every callback/pump in try/catch; a callback exception must not kill the polling loop.
- Never `throw` from `PacketReceived`; the library's `OnMessageReceived` catches handler errors
  but logs them and continues, which can hide bugs. Catch locally.
- Never block the Unity thread on the network, `DataStorage` or a dialog result.
- A plugin unload should set `Disabled`, signal the workers, close the session best-effort and
  drop the queues; the game may not support a full unload, so do not depend on it.

## 7. Minimal test harness

### 7.1 Local AP 0.6.8 room

No installation is required; use the AP 0.6.8 AppImage/executable. A simple built-in world
(ChecksFinder) is enough to exercise login, items, locations and replay:

```text
# 1. Extract/run the AppImage (or use the installed Archipelago directory).
# 2. Create Players/PocPlayer.yaml:
name: PocPlayer
game: ChecksFinder
requires: { version: 0.6.8 }
ChecksFinder: { progression_balancing: 50, accessibility: full }

# 3. Generate:
ArchipelagoGenerate --player_files_path <room> --outputpath <out> --seed 424242

# 4. Host locally (plain ws, no TLS, no password):
ArchipelagoServer --host 127.0.0.1 --port 38281 --savefile <state> <out>/AP_*.zip
```

A fresh slot has 25 locations and no starting items. Checking a location sends an item back to
the same slot (single-player room), which produces a live `ReceivedItems` packet; a reconnect
replays the full stream at index 0.

### 7.2 Console client

A throwaway console app referencing `Archipelago.MultiClient.Net` 6.7.1 is the fastest way to
exercise the handshake and errors without the game. It prints:

- login result, `Team/Slot/Seed`, server version, slot_data keys,
- `ReceivedItems` packets (index, count, ids),
- packet thread IDs vs the main thread,
- location checks and the subsequent live item,
- reconnect/replay after a disconnect.

Use it to test the error matrix (§6.1) and the blocking-send hazard (§4.4) before touching the
game.

### 7.3 In-game POC (validated)

The throwaway `BbEeApClientPoc`:

- `Plugin.Load` → `AddComponent<ApClientPocHost>()` + `DontDestroyOnLoad`;
- `Start` starts a worker thread; the worker creates the session, subscribes before login and
  calls `TryConnectAndLogin("ChecksFinder", "PocPlayer", AllItems, 0.6.8, [], null, true)`;
- the socket handler logs packet types/thread IDs and enqueues item batches;
- `Update` drains the queue on thread 1, resolves item names and logs `MAIN_*` lines every 5 s;
- after 4 s the worker sends a location check (on a sender thread), after 6 s it force-disconnects,
  reconnects, sends a second check, and then stays connected so a server restart can be tested;
- logs to `BepInEx/config/BbEeApClientPoc/poc.log` (timestamps + thread IDs) and the BepInEx log.

Build: `net6.0`, `PackageReference Archipelago.MultiClient.Net 6.7.1`,
`CopyLocalLockFileAssemblies=true`, plus `<Private>false</Private>` references to
`BepInEx.Core`, `BepInEx.Unity.IL2CPP`, `Il2Cppmscorlib`, `Il2CppSystem`, `Il2CppSystem.Core`,
`UnityEngine`, `UnityEngine.CoreModule`. Copy the plugin + library + Newtonsoft DLLs into a
plugin subfolder; no game assembly is copied.

### 7.4 Test matrix and results

| Test | How | Result |
|---|---|---|
| Plugin load under IL2CPP | Launch the game with the POC | **Pass**: `PLUGIN_LOAD`, `HOST_ADDED`, `HOST_START frame=1 unityThread=1` |
| Connect + login | Local AP 0.6.8 room | **Pass**: `LOGIN_OK ... seed=... serverVersion=0.6.8 items=0 locations=25` |
| Socket thread vs main thread | POC log | **Pass**: packets on `T7/T42/T43/T84`; item logs on `T1` |
| Full replay on connect | Console + POC | **Pass**: `index=0` replay; a fresh slot has no packet (see §3.4) |
| Location check → live item | POC | **Pass**: `LOCATION_SENT` → `ReceivedItems index=1/2/3` → `MAIN_ITEMS` on `T1` |
| Forced disconnect + reconnect | POC | **Pass**: duplicate `SOCKET_CLOSED`; new session; `index=0` replay; second check works |
| Server down | Console, no server | **Pass (failure path)**: ~48 ms, `ErrorCodes=[]`, `Errors=["Connection timed out."]`; no crash |
| Wrong slot | Console `WrongSlot` | **Pass**: `InvalidSlot`, mapped message |
| Wrong game | Console `WrongGame` | **Pass**: `InvalidGame`, mapped message |
| Missing/wrong password | Console against a room started with `--password secret` | **Pass**: `InvalidPassword`; correct password succeeds |
| Too-old version | Console `0.0.1` | **Pass**: `IncompatibleVersion` |
| Accepted older/newer version | Console `0.5.0`, `9.9.9` | **Pass**: server accepted; the version is a protocol/minimum check, not always an exact match |
| Explicit `ws://` URI | Console `CreateSession(new Uri(...))` | **Pass**: no wss probe/400, faster |
| Server restart persistence | Kill/restart AP 0.6.8 with a savefile | **Pass**: `Loaded save file with 4 received items`; replay `index=0 count=4` |
| Send on a closed socket | Console | **Fail (expected)**: `CompleteLocationChecks` and `SendPacketAsync` hang >4 s; design around it |
| Live server kill while connected | Not run in-game | Forced disconnect covers the same `SocketClosed`/reconnect path; the console covers the down server |

### 7.5 Not verified

- A **live server kill** while the in-game POC is connected (the forced disconnect covers the
  state path; the console covers a down server).
- **TLS/`wss://`** (the test rooms were plain `ws://`; no TLS test server was set up).
- A **real AP world room** (the POC used the built-in ChecksFinder world; slot_data/DLC/traps/
  potential contracts are not exercised).
- **Team > 0** or multiple AP slots; the POC used team 0, slot 1.
- **High latency/packet loss**, DNS/IPv6/proxy environments, and a proxy that requires
  `ClientWebSocket` options (the library does not expose proxy options before connect).
- **Large replays** (thousands of items) and the per-frame budget under load.
- **Plugin unload/reload** and a game restart with an AP save.
- **DeathLink, hints, victory and trap application** through the client facade (each has its own
  discovery; the POC only exercised login/items/locations).
- **AP server versions other than 0.6.8** and the legacy `SlotAlreadyTaken` path.
- The **resolved Newtonsoft.Json assembly** identity at runtime (both the package `11.0.0.0` and
  the interop `13.0.0.0` were present; the POC loaded, but the identity was not logged).

## 8. Runtime POC results

### 8.1 Environment

| Item | Value |
|---|---|
| Game | BlazBlue Entropy Effect, Unity 2022.3.62f2, Windows build under Wine 11.0 |
| BepInEx | 6.0.0-be.793, runtime .NET 6.0.7 |
| AP client library | `Archipelago.MultiClient.Net` 6.7.1 (net6.0) |
| AP server | 0.6.8 (Linux AppImage), plain `ws://127.0.0.1:38281` |
| Test world | `ChecksFinder`, slot `PocPlayer`, seed `36489069557933308751` |
| POC DLL | `BbEeApClientPoc.dll`, SHA-256 `e405f5eb…f98a041` |

### 8.2 Log highlights

```
20:52:09.540 [T1] PLUGIN_LOAD
20:52:09.555 [T1] HOST_ADDED type=BbEeApClientPoc.ApClientPocHost
20:52:09.899 [T1] HOST_START frame=1 unityThread=1
20:52:09.911 [T41] CONNECT_BEGIN attempt=1 ...
20:52:09.998 [T10] SOCKET_OPENED attempt=1
20:52:10.182 [T7] SOCKET_PACKET attempt=1 type=RoomInfoPacket
20:52:10.190 [T7] SOCKET_PACKET attempt=1 type=DataPackagePacket
20:52:10.191 [T7] SOCKET_PACKET attempt=1 type=DataPackagePacket
20:52:10.222 [T42] SOCKET_PACKET attempt=1 type=ConnectedPacket
20:52:10.223 [T41] LOGIN_OK ... team=0 slot=1 slotName=PocPlayer seed=36489069557933308751
                              serverVersion=0.6.8 items=0 locations=25 ...
20:52:10.224 [T42] SOCKET_PACKET attempt=1 type=ReceivedItemsPacket
20:52:10.226 [T42] SOCKET_ITEMS attempt=1 index=0 count=1 ids=[80000]
20:52:10.244 [T1] MAIN_ITEMS attempt=1 index=0 count=1 names=[80000:Map Width] unityThread=1
20:52:14.231 [T83] LOCATION_SENT login=1 label=first id=81024 name=Tile 25 sendThread=83
20:52:14.238 [T43] SOCKET_ITEMS attempt=1 index=1 count=1 ids=[80000]
20:52:14.240 [T1] MAIN_ITEMS attempt=1 index=1 count=1 names=[80000:Map Width] unityThread=1
20:52:20.238 [T23] SOCKET_CLOSED attempt=1 reason=
20:52:20.240 [T1] MAIN_SOCKET_CLOSED unityThread=1
20:52:23.239 [T41] CONNECT_BEGIN attempt=2 ...
20:52:23.262 [T42] SOCKET_PACKET attempt=2 type=ConnectedPacket
20:52:23.263 [T42] SOCKET_ITEMS attempt=2 index=0 count=2 ids=[80000,80000]
20:52:23.268 [T1] MAIN_ITEMS attempt=2 index=0 count=2 names=[80000:Map Width,80000:Map Width] unityThread=1
20:52:27.266 [T84] SOCKET_ITEMS attempt=2 index=2 count=1 ids=[80002]
20:52:38.269 [T84] SOCKET_ITEMS attempt=2 index=3 count=1 ids=[80001]
```

The two replayed items are the earlier console test's item plus the POC's first check; they are
the full server stream, not a bug. The `index=1/2/3` tails are live items from the POC's checks.

### 8.3 What the POC proves

1. The library loads and runs under BepInEx IL2CPP with its `Newtonsoft.Json` dependency; the
   game's interop `Newtonsoft.Json` did not break it.
2. `ClientWebSocket` works under Wine/Proton on plain `ws://`; `System.Net.WebSockets.Client` is
   already in the runtime.
3. `PacketReceived`/`SocketClosed` run on background threads; the custom `MonoBehaviour` `Update`
   pump is the Unity main thread (`T1`).
4. The `index: 0` replay and live tails are observable and orderable at the packet level.
5. A forced disconnect/reconnect works with a new session; `SocketClosed` can fire twice.
6. Item names can be resolved from the data package on the main thread after the replay.
7. The login result returns before the replay; do not snapshot `Items.AllItemsReceived` at login.
8. The `(host, port)` factory overload probes `wss://` first (server-side 400); explicit `ws://`
   avoids it.

### 8.4 Pitfalls found

| Pitfall | Evidence | Rule |
|---|---|---|
| Blocking `SendPacket` never completes on a closed socket | `CompleteLocationChecks`/`SendPacketAsync` hung >4 s | Sender worker + bounded `SendPacketAsync(...).Wait(timeout)`; force reconnect on timeout. |
| Login returns before the replay | `LOGIN_OK` at `10.223`, replay at `10.224–10.226` | Subscribe before login; wait for `ReceivedItems`/identity before applying. |
| Empty stream has no packet | Fresh `FreshPlayer` slot: `itemsAtLogin=0`, no `ReceivedItems` | Treat "no packet" as empty; do not wait forever. |
| Duplicate `SocketClosed` | Two events on one forced close | Idempotent state machine with a session generation. |
| Implicit wss probe | Server log `connection rejected (400 Bad Request)` per connect | Explicit `ws://`/`wss://` URI. |
| Blocking DataStorage getters | Library source: 2 s wait + throws on the websocket thread | `GetClientStatusAsync`/`GetHintsAsync` on a worker; never in `PacketReceived`. |
| `CompleteLocationChecksAsync` is not completion | Library source: `Task.Factory.StartNew(async ...)` | Send raw `LocationChecksPacket` with the timeout wrapper. |
| `Items.AllItemsReceived` no order | #17 + library source | Raw `ReceivedItemsPacket` stream. |
| Newtonsoft version overlap | Game interop `13.0.0.0`, package `11.0.0.0`; POC loaded | Log the resolved assembly; ship the package DLL; verify on updates. |

## 9. Risks and mitigations

| Risk | Why it matters | Mitigation |
|---|---|---|
| Blocking send freezes the game | `SendPacket` waits forever on a dead socket | Dedicated sender + timeout + session discard (§4.4). |
| Login blocks the frame | `TryConnectAndLogin` can block ~8 s | Connect worker + outer watchdog (§4.3). |
| Replay applied twice | Every connect is index 0 | #17 cursor + prefix hash; raw stream; no UI toast for replay. |
| Login snapshot misses replay | Login returns before the packet | Subscribe before login; buffer; wait for identity. |
| Duplicate close events | Two `SocketClosed` per close | Session generation + idempotent transitions (§5.3). |
| Wrong session applied | Config/sidecar/ledger mismatch | Validate at login and at save load; block with a dialog (§5.8). |
| Password leak | Config/logs/UI | Never log; mask; do not persist in the sidecar/save (§2.2). |
| Version mismatch | Terminal `IncompatibleVersion` | Map the error; advertise a supported version; update instructions. |
| Library abandoned/breaking | Protocol evolves | Pin the version; the discovery/test harness makes upgrades testable; the client surface is isolated behind an interface. |
| Newtonsoft conflict | Game interop vs package | Ship the package DLL; log the resolved version; test on game updates. |
| DataPackage cache write fails | Read-only AppData/sandbox | Best-effort; item names fall back to `Item: <id>`; no game effect. |
| Flood/large replay | Frame spike | Bounded queue + per-frame budget + batched apply/save. |
| Plugin unload | Workers/socket linger | Best-effort flush/close on `Unload`; do not assume a full unload. |

## 10. Implementation checklist

1. Add `ApClient/` with an `IApClient`/`ApClient` facade and a state machine
   (`Disabled/Idle/Connecting/Connected/Backoff/Blocked`); expose events, never the session.
2. Add `ApClientConfig` (BepInEx config) with host, port, TLS, slot, password, game constant,
   DeathLink, timeouts, backoff, debug room switch. Never log the password.
3. Add `ApSessionIdentity` + extend `ap-session.json` with game/seed/slot/team/version; write
   atomically; validate at login and against the #17 ledger before applying.
4. Implement the connect worker: explicit `ws://`/`wss://` URI, subscribe before login,
   `TryConnectAndLogin(AllItems, requestSlotData: true)`, outer 10 s watchdog, identity/slot_data
   validation, `LoginFailure` mapping.
5. Implement the packet inbox: raw `ReceivedItemsPacket` (index + ordered items), `Connected`
   checked/missing locations, `PrintJson` (optional), socket lifecycle; copy + enqueue only.
6. Implement the Unity `Update` pump with a per-frame budget; fan out to #14 UI, #17 applier and
   the feature layers; log thread IDs for support.
7. Implement the sender worker with a bounded queue, `SendPacketAsync` + timeout, raw
   `LocationChecksPacket`/hints/goal/status sends, and session invalidation on timeout.
8. Implement reconnect/backoff (`1,2,4,8,15,30 s`, jitter, reset on success), terminal error
   classification, and the #14 status/dialog mapping.
9. Implement the pending-check reconciliation from `Connected.checked_locations`; never queue
   DeathLink/traps across a disconnect.
10. Add the server-restart/reconnect/server-down acceptance tests from §7.4, plus the #17
    replay/adoption tests and a real AP world room when available.
11. Wire `DeathLink` (#12), victory status (#10), hints (#14) and slot_data/DLC (#21) through the
    facade; keep the game/feature code off the socket thread.
12. Package the library + Newtonsoft DLLs next to the plugin (or in `BepInEx/core`), document the
    version, and never commit game assemblies.

## 11. Cross-issue notes

- **#14 (UI)**: the client owns connection state and the event stream; `ApUiHost` drains the
  main-thread queue. The chip/dot states map to `Connecting/Connected/Backoff/Blocked`. Native
  dialogs for terminal/identity/DLC/victory; toasts for transient disconnects. The #14 POC's
  config screen can supply host/slot/password at runtime, but the production client should read
  the BepInEx config and only use the screen as an editor.
- **#17 (item receipt)**: the raw `ReceivedItemsPacket` stream is the only ordered source; the
  high-level `Items` view is not a cursor. The login-before-replay timing and the empty-stream
  case refine #17's wording. The #17 ledger lives in the save; the client only transports.
- **#12 (DeathLink)**: send the tag at login; recreate the service after reconnect; never queue a
  link across a disconnect; the socket callback enqueues, the main-thread pump applies.
- **#10 (victory/clear)**: `SetGoalAchieved` uses the blocking send path; run it on the sender
  after the clear location. On reconnect, read `GetClientStatusAsync` (not the blocking getter
  from the packet thread) and never resend blindly.
- **#13 (traps)**: traps are keyed by stream index in the #17 ledger; the client must not apply
  them from the socket callback; the room boundaries are the application points.
- **#6 (save isolation)**: `ap-session.json` is the namespace identity; connection state is not
  saved; a mismatch blocks before applying. Do not add a second session file.
- **#21 (DLC/slot_data)**: validate the world's declared DLC/characters against
  `SdkManager.IsDlcInstalled`; a missing pack is a blocking error.
- **#3/#5 (characters)**: the client delivers character items to the #17/#3 grant path; do not
  grant from the socket thread or from the login callback before the save is ready.
- **AP world**: keep the game name and item/location IDs stable; publish `slot_data` with simple
  JSON types; the client does not need the world's item names for the cursor.

## 12. Evidence index

### Archipelago client library (6.7.1 source, decompiled from the NuGet net6.0 asset)

| Symbol | File |
|---|---|
| `ArchipelagoSessionFactory.CreateSession(Uri)` / `(host, port)` and the `unspecified` scheme | `ArchipelagoSessionFactory.cs` |
| `TryConnectAndLogin`, `ConnectAsync`, `LoginAsync`, 4 s timeouts, default 0.6.0, `SetGoalAchieved` | `ArchipelagoSession.cs` |
| `ClientWebSocket`, wss→ws fallback, polling/send loops, blocking `SendPacket`, `SocketClosed` | `Helpers/ArchipelagoSocketHelper.cs`, `Helpers/BaseArchipelagoSocketHelper.cs` |
| `ReceivedItemsPacket` replay/`PerformResynchronization` | `Helpers/ReceivedItemsHelper.cs` |
| Location checks, `CompleteLocationChecksAsync` unwrapped task | `Helpers/LocationCheckHelper.cs` |
| Data storage 2 s getter + websocket-thread warning | `Helpers/DataStorageHelper.cs` |
| Hints blocking sends | `Helpers/HintsHelper.cs` |
| `LoginFailure` code→message mapping | `LoginFailure.cs` |
| `DeathLink` service | `BounceFeatures/DeathLink/*` |
| Package layout (net6.0 + Newtonsoft, websocket-sharp only for old TFMs) | `.nupkg` |

### AP server 0.6.8

| Behavior | Source |
|---|---|
| `Connect` validation, `InvalidSlot/InvalidGame/IncompatibleVersion`, `received_items` index 0 only when non-empty | `MultiServer.py` (`process_client_cmd`) |
| `Connected` includes players/missing/checked/slot_data | `MultiServer.py` |
| Save/reload of received items | local server log: `Loaded save file with 4 received items for 1 players` |

### Runtime evidence (outside the repository)

| Evidence | Where |
|---|---|
| In-game POC log (`PLUGIN_LOAD`, threads, login, item/replay, reconnect) | `BepInEx/config/BbEeApClientPoc/poc.log` on the test machine |
| BepInEx log (BepInEx 6.0.0-be.793, .NET 6.0.7, Unity 2022.3.62f2, Wine 11.0) | `BepInEx/LogOutput.log` |
| AP 0.6.8 server log (400 from the wss probe, joins, item sends) | local test room log |
| Console matrix (bad slot/game/version, down server, explicit ws) | throwaway console test output |
| POC DLL hash | `e405f5eb9129810a191851fdda80ac4f88572e1c4dc5bb6f190a89ac7f98a041` |

### Related discoveries

- [06 — save isolation](06-save-isolation.md): `Ap/` namespace and `ap-session.json`.
- [10 — victory](10-victory-condition.md): `SetGoalAchieved`, `GetClientStatus`.
- [12 — DeathLink](12-deathlink.md): tags, service, main-thread pump.
- [13 — traps](13-traps.md): stream-indexed trap queue and room application.
- [14 — UI](14-in-game-ui.md): status chip/dot, native dialogs/toasts, event queue.
- [17 — item receipt](17-item-receipt-idempotency.md): cursor, replay, adoption.
- [21 — DLC](21-dlc-entitlement.md): `slot_data`/entitlement check.
