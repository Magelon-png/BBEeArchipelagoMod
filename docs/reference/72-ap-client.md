# Archipelago client and session facade (issue #72)

Implementation reference for the production transport layer around
`Archipelago.MultiClient.Net` 6.7.1. It owns the socket lifecycle, the login handshake,
the ordered item/check intake and the reconnect policy, and publishes state to the #70
event bus. Item application, traps/DeathLink effects, victory and adoption remain
#74/#85/#83/#90; the `slot_data` contract and DLC checks are #73. The #89 login screen supplies the
session credentials and the server seed/DeathLink integration described below.

## 1. Source layout

| Path | Responsibility |
|---|---|
| `ApClient/ApClient.cs` | Singleton facade, state machine, connect worker, inbox pump, checks, identity gate, event publishing. |
| `ApClient/IApClient.cs` | `IApClient` + `ISessionInfo`; the only surface exposed to features/UI. |
| `ApClient/ApClientConfig.cs` | Immutable `Client` section snapshot, URI construction and validation. |
| `ApClient/ApSessionIdentity.cs` | Seed/slot/team/game/world identity and mismatch description. |
| `ApClient/ApClientInbox.cs` | Copied packet/socket work items; no game objects. |
| `ApClient/ApSender.cs` | Bounded sender worker using `SendPacketAsync` + timeout. |
| `ApClient/ApClientState.cs` | `Disabled/Idle/Connecting/Connected/Backoff/Blocked`. |
| `Saves/ApSessionSidecar.cs` | `ap-session.json` gained `game/slotName/team/slot/worldVersion` (schema stays 1). |
| `Saves/ApSaveIsolation.cs` | `RecordSessionIdentity` writes the login identity only into a `Ready` namespace. |
| `Runtime/ApRuntimeHost.cs` | Creates the client in `Awake`, ticks it before `ApEventBus.Drain`, shuts it down first. |
| `UI/ApUiEvents.cs` | Reads `IApClient.Session` once per second, so a startup event dropped before the UI strings loaded is repaired. |

The namespace is `BbEeArchipelagoMod.Client` rather than `BbEeArchipelagoMod.ApClient`:
the latter is both a namespace and the class name and makes `ApClient.Tick()` resolve to
the namespace in consuming files.

## 2. State machine

```
Disabled ──slot set──> Idle ──namespace Ready/Foreign──> Connecting
   ^                  ^                                                │
   │                  │                                                ├─ login ok -> Connected
   │                  └──── terminal error <──────────────────────────┤
   │                                                                   ├─ watchdog/close/send timeout
   │                                                                   v
   └──────────────────── stop/disable <──────────────────────────── Backoff ──> Connecting
```

* `Disabled`: no slot is configured, so AP is inactive at boot.
* `Idle`: configuration is usable but `ApSaveIsolation` is still `Pending`, the server
  seed has not been applied, or the player disconnected manually. Auto-connect is on.
* `Connecting`: one worker attempt under `Client/ConnectTimeoutSeconds` (10 s default).
* `Connected`: session alive, sender running.
* `Backoff`: transient failure; retry sequence `1, 2, 4, 8, 15, 30 s` (±20 % jitter),
  bounded by `Client/ReconnectInitialSeconds`/`ReconnectMaxSeconds`, reset on success.
* `Blocked`: terminal config/auth/game/version/identity error; no retry until
  `IApClient.Reconnect()`. The #89 login screen restarts the client after a credential
  change, and the server-seed switch restarts it before the in-process game reload.

Every attempt increments a generation. Socket callbacks and worker results carry their
generation; stale results are ignored, and a late successful login is closed instead of
being installed. This is what makes the double `SocketClosed` harmless and prevents a
watchdog-abandoned worker from taking over a newer session.

## 3. Threading contract

| Thread | Work |
|---|---|
| Unity main (`Update`) | `ApClient.Tick`: watchdog, inbox drain (bounded by `Client/MaxPacketsPerFrame`), state transitions, `ApEventBus.Publish`, sidecar write, `_pendingChecks`. |
| Connect worker (`Task.Run`) | `CreateSession`, subscribe, `TryConnectAndLogin`, copy the result, exit. |
| Socket callbacks | Copy packet fields into `ApInboxEntry` and enqueue. Nothing else. |
| Sender worker (`Thread`) | One bounded queue; `SendPacketAsync(...).Wait(timeout)`; report failure to the inbox. |

There is no game, JS, save or ledger access on a socket/sender thread. The sender never
calls the blocking `CompleteLocationChecks`/`SendPacket` path.

## 4. Login and replay

The connect worker uses an explicit `ws://`/`wss://` URI (`CreateSession(Uri)`; never the
host/port overload that probes TLS first) and subscribes to
`PacketReceived/SocketClosed/ErrorReceived/SocketOpened` **before** login. Login uses:

```csharp
TryConnectAndLogin(
    game: config.Game,
    name: config.SlotName,
    itemsHandlingFlags: ItemsHandlingFlags.AllItems, // 7
    version: new Version(0, 6, 8),
    tags: ["DeathLink"],          // always subscribed; slot_data.death_link gates use
    password: ApSecrets.Password, // session-only, never persisted
    requestSlotData: true);
```

The login call may return before the `ReceivedItems { index: 0 }` replay is processed.
Packets that arrive while the state is `Connecting` are buffered in order and replayed
after identity validation; packets that arrive later are processed live. The first
`ReceivedItems` with `index == 0` is the full replay and is published with
`replay:true`. AP 0.6.8 sends no `ReceivedItems` at all for an empty stream, so the
"replay window" closes on the first packet instead of waiting forever. A forced
`SyncPacket` (gap/overlap recovery) reopens the window before sending, so the server's
`index: 0` answer is also published as `replay:true` and does not toast (#74).

The `Connected` event is published after identity validation, before the buffered replay
is processed. Item events carry `index`, `total`, `replay`, name, player, ids and the
classification (`progression`/`useful`/`trap`/`filler`).

## 5. Identity validation and `ap-session.json`

Before the session is installed, the client checks:

1. `ApSaveIsolation.TryApplyConnectedSeed(RoomState.Seed)`. The server is the seed
   authority: the first login usually moves `Ap/_pending/` to `Ap/<serverSeed>/`. A
   changed namespace is not installed as a session: the client closes it, caches the
   seed, posts a client restart and requests `game.reload`.
2. Otherwise, `ap-session.json` `game`, `slotName`, `team`, `slot` is checked against
   the login result. A mismatch blocks with a distinct message; the save tree is not
   touched.
3. On success, `ApSaveIsolation.RecordSessionIdentity` writes the top-level identity and,
   when a game save slot is known, the `slots[<save slot>]` entry.

The schema version stays **1** because discovery 22 §2.3 already defined these fields on
the namespace identity; #71 simply had not written them yet. The item cursor remains out
of this file (it belongs to the in-save ledger, #74).

`ISessionInfo.SlotData` is a shallow copy of the login `slot_data` for #73. The client
only reads `world_version` from it; it does not validate DLC, characters or item ids.
`ISessionInfo.SlotData` is cleared on disconnect so a stale seed cannot be inspected.

## 6. Error classification

| Signal | Result |
|---|---|
| `InvalidSlot` | `Blocked`: slot name not found on host/port. |
| `InvalidGame` | `Blocked`: server slot belongs to a different game. |
| `InvalidPassword` | `Blocked`: room password rejected. |
| `IncompatibleVersion` | `Blocked`: client/server protocol mismatch. |
| `InvalidItemsHandling` | `Blocked`: mod build error. |
| `SlotAlreadyTaken` | `Backoff`. |
| Empty error codes + `Connection timed out.` | `Backoff`. |
| Socket close/error, send timeout | `Backoff`. |
| Seed/sidecar/identity mismatch | `Blocked`. |

Transient failures publish `Disconnected` with `state=Backoff`, the reason and the delay;
terminal failures publish `Disconnected` with `state=Blocked` and `fatal=true`, which the
#88 UI turns into a native dialog.

## 7. Checks, hints and DeathLink

* `IApClient.CheckLocation(s)` queues ids in `_pendingChecks`; a duplicate is absorbed.
  Checks survive a disconnect and are re-sent after the next login.
* `Connected.checked_locations` replaces the session's server set and removes confirmed
  ids from the pending set. Remaining ids are flushed in packets of at most 500.
* The server answers a `LocationChecks` packet with a `RoomUpdate` that carries only the
  newly confirmed ids. `session.Locations.CheckedLocationsUpdated` is subscribed per
  session and the ids are copied to the inbox (`ServerChecks`); the pump merges them into
  the checked set, so a check transitions pending → checked without a reconnect (#131).
* `FlushChecks` marks ids as sent for the current session so a per-frame retry does not
  duplicate packets; the sent set is cleared on connect/backoff.
* `SendGoalAchieved`, `SendClientStatus`, `CreateHints` and `Say` build raw packets and
  go through the bounded sender.
* The client always subscribes to the `DeathLink` tag, but `SendDeathLink` and incoming
  bounces only act when `slot_data.death_link` is true; otherwise they are ignored. The
  world publishes `death_link` top-level and in `options`. Sends are never queued across
  a disconnect.
* Incoming `PrintJson` publishes a `PrintJson` event (the UI ignores it for now).

## 8. Diagnostics

F1/startup includes `client=state=... generation=... backoff=... attempt=...
items=... checks=... pendingChecks=... inbox=... dropped=... error=...`.

**Debug builds only (#122).** The `Diagnostics/*` entries and the self-test hotkeys below
are not bound and do not exist in a Release build; a Release config has no
`[Diagnostics]` section. Per-packet logs use `Diagnostics/VerbosePacketLog`;
item-stream logs use `Diagnostics/LogItemStream`.

`Diagnostics/ClientSelfTest` (default off), `ClientSelfTestKey` (default F12; F9 is the
login hotkey since #89) and
`ClientSelfTestLocationId` (default `6300001`) add a diagnostics-only hotkey that queues
one location check and increments the id on each press. `ClientSelfTestTimeoutKey`
(default F8) sends a large `SayPacket` through the bounded sender so a frozen/closed
server can exercise the 3 s send timeout. They exist because the real location watchers
(#81+) are not implemented yet; they never touch the save or the game. For the
ChecksFinder room set the first id to `81002` (Tile 3).

The sender's own `Wait(timeout)` is the primary timeout. A frozen-server test (2026-11-26)
showed that the library task can stay pending without the wait returning in the IL2CPP
runtime, so `ApClient` also runs a main-thread **send watchdog**: if a send has not
completed after `SendTimeoutSeconds + 2`, it invalidates the session and enters `Backoff`.
The 2 MB F8 probe is not large enough to fill a Linux socket buffer pair and may still
complete while the server is frozen; a true black-hole or a much larger payload is needed
to force the watchdog in a runtime test.

## 9. Acceptance test (local AP 0.6.8)

A real BBEe room does not exist yet, so use a ChecksFinder room from discovery 22 §7.1:

```yaml
name: PocPlayer
game: ChecksFinder
requires: { version: 0.6.8 }
ChecksFinder: { progression_balancing: 50, accessibility: full }
```

Generate and host it on `127.0.0.1:38281`, then use the in-game login (`F9` on the
title, or the first-run auto-open) to enter the server, optional password and slot:

```ini
[General]
Seed =                 ; hidden server-seed cache, written after login
PasswordRequired = false

[Client]
Host = 127.0.0.1
Port = 38281
UseTls = false
SlotName = PocPlayer
Game = ChecksFinder

[Diagnostics]
VerbosePacketLog = true
LogItemStream = true
```

The seed is **not** a user setting. The client reads `RoomState.Seed` (the room/seed
name, not the `ArchipelagoGenerate --seed` argument), caches it and moves the save
namespace from `Ap/_pending/` to `Ap/<serverSeed>/`; the game reloads
(`game.reload`). The password is session-only (`Config/ApSecrets.cs`); the
`PasswordRequired` flag only reminds the login screen to reopen when it is missing.
DeathLink is enabled from `slot_data.death_link`, not a local config field.

Expected log lines:

```
[AP:Client] facade ready host=127.0.0.1:38281 ... password=<unset>
[AP:Client] connect generation=1 uri=ws://127.0.0.1:38281 ...
[AP:Client] login ok generation=1 seed=36489069557933308751 slotName=PocPlayer ...
[AP:Client] connected generation=1 ... checked=N missing=M
[AP:Client] sender worker started generation=1 timeout=3s
```

Use a fresh `Ap/<server seed>/` namespace (or delete the old one) if it was previously
recorded with a different game/slot; the sidecar identity is intentionally blocking.
This is a transport test: ChecksFinder items are shown as events, but #74 does not exist
yet, so no item is applied to the game and no BBEe location is checked by the game.

Manual checks:

1. `ChecksFinder` starts with 25 locations, no starting items: login succeeds and no
   `ReceivedItems` is required.
2. Complete a location in the ChecksFinder client (or `!collect` from the server console):
   a live `ReceivedItems` arrives, the item toast appears with the correct name/player.
3. Stop the server, restart it, or use the server console to drop the socket: the log
   shows one `backoff` and one reconnect; a double `SocketClosed` still produces one
   reconnect worker.
4. After reconnect, the log shows `replay=true` for the full `index:0` stream and the
   UI does not toast replay items.
5. A queued check made while the socket is down is re-sent once after reconnect
   (`queued checks=N`).
6. Wrong `SlotName`, `Game`, `Password` and an incompatible server version each produce
   a distinct `BLOCKED` message and stop retrying.
7. A send on a closed socket reaches the 3 s timeout and invalidates the session instead
   of hanging the game.
8. Reusing the same seed with a different `SlotName` blocks on the sidecar identity.

## 10. Known limits

* No item application, trap effects, victory or
  ledger reconciliation here; those are #74/#81–#85. The `slot_data` contract and
  DLC validation moved to #73 ([`73-slot-data-dlc-drift.md`](73-slot-data-dlc-drift.md)).
* `Foreign` namespaces can connect for diagnostics but `CheckLocation` is refused until
  #90 adopts the tree.
* The 10 s watchdog cannot abort the library's blocking connect; the abandoned worker
  finishes on its own and its session is closed when the result arrives.
* A live item that is genuinely the first item of an empty stream is published with
  `replay:true` (AP 0.6.8 has no explicit replay marker); a reconnect replay is therefore
  never toasted, which is the safer behavior for V1.
