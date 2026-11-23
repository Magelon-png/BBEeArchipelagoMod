# Discovery 17 — Exactly-once Archipelago item receipt

> Issue: [Magelon-png/BBEeArchipelagoMod#17](https://github.com/Magelon-png/BBEeArchipelagoMod/issues/17)
>
> Goal: apply every received Archipelago item **exactly once per save**, across reconnects,
> scene/save reloads, crashes, server-side replays and the game's own autosave/rollback
> behaviour.
>
> Status: **discovery complete** — the client-library and server replay semantics are
> verified from source; the in-save ledger, cursor, prefix hash, replay skip, gap/duplicate
> handling, adoption and the DB-mirror refresh are runtime-verified by POC A on a real
> save (§7.3). A live AP stream still needs the client (#22); it is POC B (§7.2, §8).

## 0. Answers at a glance

| Issue question | Answer |
|---|---|
| What does the client library expose? | `Archipelago.MultiClient.Net` 6.7.1: `ReceivedItemsPacket { Index, Items[] }` on `session.Socket.PacketReceived`; each `NetworkItem { Item, Location, Player, Flags }`. The high-level `session.Items` helper adds `Index` (count), `AllItemsReceived`, a per-item `ItemReceived` event and a `PeekItem`/`DequeueItem` queue. There is **no first-receipt flag** and **no server acknowledgement** of an index. |
| Is re-delivery always a replay from index 0? | **Yes, on every connection.** The server sends `ReceivedItems { index: 0, items: start_inventory + all_received }` at login, on `Sync`, and whenever `items_handling` changes. Non-zero indexes only occur for live items after that replay. `send_index` is per connection and is reset to 0 on reconnect. |
| Where should `lastAppliedIndex` live? | **Inside the save payload**, in `ModelClientCustomData.customData["bbee_ap"]` (a game-supported `map<string, bytes>`). It is the only location transactional with the game state, so it rolls back with the save and cannot get ahead of it. |
| Why not config, a mod JSON or `ap-session.json`? | They are keyed by machine/namespace, not by save. An older save would then have a newer cursor and silently skip items; a rolled-back save would skip items it no longer has. They are fine as a **mirror/diagnostic**, never as the authority. |
| How is the index tied to the save rather than the machine? | The cursor travels in the slot file. A rolled-back save carries its own older cursor, so the item tail is reapplied to the older state — which is exactly what the older state is missing. There is no separate "acknowledge" step. |
| Can application be idempotent without the index? | **Mostly.** Characters and potential lines are desired-state sets; currency and consumables are grant-once counters (`expected total - already granted`), so spending is never refunded. Immediate traps cannot be made idempotent. The design makes every item idempotent where the game allows it, and treats traps as **queued effects** guarded by the cursor. |
| When are items applied? | Never before a save is loaded (`TsDataSaveManager.loaded == false`). On `LoadData` completion and on every new packet while loaded. On the title screen, server replay is buffered in memory only. Mid-run items apply immediately to the meta state; traps queue for a defined trigger and never mutate a reward list that is already built. |
| Should the mod cache/replay the item list itself? | Keep an **in-memory ordered stream** built from `ReceivedItemsPacket` (index + item ids) and persist only the cursor (+ a prefix hash). The server replays the full list on every connect; persisting the list is redundant and can go stale. |
| What happens on a foreign save / lost ledger? | **Adoption**: do not replay the historical stream blindly. Rebuild the desired-state sets (characters, lines) from the stream, set the currency/helper counters to their stream totals without granting, skip one-shot effects, set the cursor to the current stream length, and warn the player. |
| What about a save that is ahead of the server? | Block. Show the seed/slot mismatch and offer the correct session or adoption. Never rewind a cursor silently. |

**Recommendation:** treat the AP item stream as an ordered, server-owned log. Persist a
cursor and a prefix hash in the save; apply the tail with desired-state operations where
possible; keep effect items in a save-resident queue; and use `ManualSave()` at batch
boundaries so the cursor and the mutated models are written in one `DataSave`.

## 1. The problem

Archipelago re-sends the full item list on every connection. Any client that applies "the
whole list" on connect duplicates every effect:

* a character re-unlock is harmless (vanilla `ChangeBaseActor` is a duplicate no-op);
* a potential line is harmless if the line set is a set;
* **currency, consumables and traps are not.**

The issue also targets the save lifecycle, not just reconnects:

* the game can restore a cold backup (`ArchiveStrategy.ValidateArchive`);
* the player can import/copy a save between machines;
* the plugin can be disabled, the save played, and the plugin re-enabled;
* a crash can leave the on-disk save older than the in-memory state.

The correct guarantee is therefore **exactly once per save lineage**, not exactly once per
machine or per process. That is the invariant the storage choice must satisfy.

## 2. Client-library item delivery semantics

### 2.1 The wire protocol

Server source: `ArchipelagoMW/Archipelago` 0.6.2, `MultiServer.py`.

At login (`Connect`), after `Connected`:

```python
start_inventory = get_start_inventory(...)
items = get_received_items(ctx, client.team, client.slot, client.remote_items)
if (start_inventory or items) and not client.no_items:
    reply.append({"cmd": "ReceivedItems", "index": 0,
                  "items": start_inventory + items})
    client.send_index = len(start_inventory) + len(items)
```

`send_index` is a field of the per-connection `Client` object; a new connection starts with
`send_index = 0`. A live item is sent as the *tail*:

```python
if len(start_inventory) + len(items) > client.send_index:
    first_new_item = max(0, client.send_index - len(start_inventory))
    {"cmd": "ReceivedItems",
     "index": client.send_index,
     "items": start_inventory[client.send_index:] + items[first_new_item:]}
```

`Sync` and a `ConnectUpdate` that changes `items_handling` both resend
`{"index": 0, "items": <full list>}`. There is **no client acknowledgement** and no
server-side "continue at the last acknowledged index".

Consequences:

* `index` is a **count into the slot's item stream**, not an item/location id.
* `index: 0` always means "this is the full current stream; replace your view".
* `index: N > 0` means "the stream is already N items long; here is the new tail".
* The order of the stream is the server's `received_items` order. It is persisted in the
  multidata save (`received_items` in `MultiServer.py`), so normal restarts preserve it.
  A server rollback, a regenerated world or a manual `!send` command can still change the
  stream; that is why the cursor alone is not enough (§4.1).
* The same item can legitimately appear twice (same item id and even the same location).
  **Never deduplicate by content**; the stream position is the identity.

`items_handling` (the C# `ItemsHandlingFlags`):

| Value | Meaning |
|---|---|
| `0` (`NoItems`) | no `ReceivedItems` packets |
| `1` (`RemoteItems`) | items from other worlds |
| `3` (`IncludeOwnItems`) | own-world items too |
| `5` (`IncludeStartingInventory`) | starting inventory too |
| `7` (`AllItems`) | everything; **use this** |

The server converts the value back to `no_items` / `remote_items` /
`remote_start_inventory` (`MultiServer.py` lines 147–157). `AllItems` means the replay
contains the starting inventory (including a precollected starting character, if the world
models it that way) followed by every received item.

### 2.2 The C# helper (`Archipelago.MultiClient.Net` 6.7.1)

`ArchipelagoSession.Items` is an `IReceivedItemsHelper`:

| Member | Semantics |
|---|---|
| `int Index` | `cachedReceivedItems.Count` — the number of items in the current connection's view, not the last packet index |
| `ReadOnlyCollection<ItemInfo> AllItemsReceived` | full current view; built on a `ConcurrentDictionary<int,T>` (`ConcurrentList`) |
| `event ItemReceivedHandler ItemReceived` | fires **once per item added**, including every item of a replay |
| `Any()` / `PeekItem()` / `DequeueItem()` | FIFO queue of items not yet handled |
| `GetItemName(id, game)` | DataPackage name lookup |

The packet handler in `ReceivedItemsHelper.Socket_PacketReceived`:

* `Index == 0` → `PerformResynchronization`: clears the queue and the received list, then
  re-enqueues **all** items and raises `ItemReceived` for each.
* `Index != 0` and `Index != allItemsReceived.Count` → sends a `SyncPacket` and calls
  `locationsHelper.CompleteLocationChecks()`, which re-sends the locally checked locations
  the server has not confirmed. It does **not** apply the packet.
* `Index != 0` and the count matches → appends the tail, enqueues each item and raises
  `ItemReceived` per item.

Two details matter for exactly-once:

1. **The replay re-fires the event for every item.** `PerformResynchronization` tries to
   suppress duplicates with `previouslyReceived.Contains(item)`, but `ItemInfo` does not
   override `Equals`, so that is reference equality. The replayed `ItemInfo` objects are new
   objects; the check never suppresses anything. A consumer of `ItemReceived`/the queue must
   filter by its own cursor.
2. **`AllItemsReceived` has no ordering contract.** It is a snapshot of
   `ConcurrentDictionary.Values`; insertion order is not guaranteed. Other mods use it
   successfully in practice, but a cursor into it is not a robust design.

### 2.3 What the library does not give you

* no "first receipt vs replay" flag;
* no per-item stream index (the event passes the helper, not the item index);
* no persistence of the last applied item;
* no atomic coupling between the item list and the game save.

The helper's `Sync` behaviour is useful as a gap repair, but it is not an exactly-once
mechanism.

`DataPackage` is the item-id → name table, not item state. Other Archipelago mods keep a
per-item **count** in their own save (for example Outer Wilds' `itemsAcquired`) because their
item effects are count-based. That works for "set the count to N", but not for traps. The
BBEE stream is better served by a cursor plus desired-state sets/counters, with effect items
in a queue (§4.2–§4.3).

### 2.4 Recommended consumption: the packet-level handler

For an index-based consumer, subscribe to the raw packet and keep an ordered in-memory
stream:

```csharp
session.Socket.PacketReceived += packet =>
{
    if (packet is not ReceivedItemsPacket received) return;

    // socket thread: copy the data, never touch Unity or the save here
    var batch = received.Items.Select(i => new ApItem(
        i.Item, i.Location, i.Player, i.Flags)).ToArray();
    pendingPackets.Enqueue(new ApItemsPacket(received.Index, batch));
};
```

Subscribe **immediately after creating the session and before `TryConnectAndLogin`**, so
the initial replay is not missed. The high-level helper can keep doing its own bookkeeping;
the two handlers do not conflict. If the high-level helper sends a `Sync` because its count
mismatched, the next packet is an `index: 0` replay, which is exactly what the consumer
needs.

Main-thread stream rules:

| Incoming packet | Action |
|---|---|
| `index == 0` | replace the stream with `items`; this is the authoritative full replay |
| `index == stream.Count` | append `items` |
| `index > stream.Count` | gap: discard the packet, wait for the `Sync` replay (or send `SyncPacket` yourself; a duplicate `Sync` is harmless) |
| `index < stream.Count` | overlap/duplicate: verify the overlap; if it differs, request `Sync`, otherwise ignore |
| `index == 0` with `items.Length == 0` | empty stream; a non-zero saved cursor is a mismatch |

This gives an ordered `(item, location, player, flags)` list with exact positions. It also
survives a server `!send` command (which appends to the stream) and any future server variant
that continues at a non-zero index.

### 2.5 Identity fields for the ledger

| Field | Source |
|---|---|
| seed | `session.RoomState.Seed` (string; available after `Connected`) |
| team | `session.ConnectionInfo.Team` |
| slot | `session.ConnectionInfo.Slot` |
| slot name | `session.Players.GetPlayerName(session.ConnectionInfo.Slot)` |

Store all four in the ledger. The seed alone is not enough: the same seed can be hosted
with a different team/slot assignment, and a save can be imported into a namespace whose
`ap-session.json` still matches.

The server sends `RoomInfo` before `Connected`, and `Connected` before the first
`ReceivedItems` replay, so the identity is normally available when the first packet arrives.
If a packet is observed before `RoomState.Seed` is populated (reconnect/slow handler), buffer
it and validate the identity before applying anything.

## 3. Where the state must live

### 3.1 The invariant

The cursor must satisfy:

```
cursor == number of items that are both (a) applied in the save's game state
          and (b) durably present in the save file
```

It must never be ahead of the save. A crash/rollback then rewinds both the state and the
cursor to the same point, and the server replay fills the gap. The cursor may lag the
in-memory state between a batch and the next save; that is safe because the unsaved state is
also lost on a crash.

This is impossible to guarantee with a file that is not part of the save: the game can
restore an older slot while the external cursor stays at the newer value.

### 3.2 Candidate locations

| Location | Survives mod reinstall | Rolls back with the save | Per save | Transactional with state | Verdict |
|---|---|---|---|---|---|
| BepInEx config | yes | no | no (unless keyed per slot) | no | reject — machine-scoped, edited/lost independently |
| mod JSON `slot_<seed>_<slot>.json` | yes | no | yes | no | mirror/diagnostic only |
| `Ap/ap-session.json` (discovery 06) | yes | no | namespace | no | identity only |
| **save: `ModelClientCustomData.customData`** | **yes** | **yes** | **yes** | **yes** | **authoritative** |
| a new `DataSave` model | yes | yes | yes | yes | invasive; unknown models are dropped (§3.3) |
| AP server `DataStorage` | yes (while the server exists) | no | yes | no | cross-check only; offline/server-reset unsafe |

The reference slot state from the handoff
(`BepInEx/config/BBEEArchipelago/slot_<seed>_<slot>.json` with `receivedItemIndex`) is a
useful **mirror** for support and to detect an unexpected rollback, but it must not decide
what to apply. The save is the source of truth.

### 3.3 The in-save ledger: `ModelClientCustomData.customData`

`ModelClientCustomData` is one of the 30 models in every slot save
(`server/model/modelmanager.js::createModelMap`). Its protobuf is `STClientCustomData`; the
`customData` field is a `map<string, bytes>` (field 16 / tag `0x82 0x01`; key field 1,
value field 2). The game already uses it for slot-scoped client flags:

```js
U.PlayerDataKeysThatNeedsToStoreToSlotSaveFile
// "NewbieTutorial", "PveTeamMatch_SelectedFinalBoss", "PvpPlayed"
```

The model is serialized by `ServerModel.Save()` / `SaveAsync()` and merged by
`ServerModel.Load()`, so it is inside the LZ4-framed slot file and every hot, cloud and cold
backup. The save has no free-text field; this map is the game's own extension point.

**Offline verification.** Decoding a real AP test save (the issue-5 test tree, outside the
repository) produced:

```
slot file -> LZ4 frame -> DataSave: id "AutoSave", savedTimes 15, 30 models
ModelClientCustomData (91 B):
  customData[NewbieTutorial] = false
  customData[PveTeamMatch_SelectedFinalBoss] = false
  customData[PvpPlayed] = false
```

The three entries are the game's own default/migrated keys, written by
`ServerModel.SaveCustomData` at load. This proves the map survives the save round-trip and
is per slot.

**Why not a new `DataSave.Message`?** `ServerModel.Load` only merges messages whose `type`
is in the known model map, and `ServerModel.Save` only iterates that map. An unknown
message type is silently ignored on load and **dropped on the next save**. Adding a model
would require patching `createModelMap` and `LoadModels` with a mod-owned
`DataSaveWrapper`; that is more invasive and more fragile than using the game's generic
custom-data map.

### 3.4 Minimal ledger format

Store JSON text under a namespaced key, e.g. `bbee_ap` (the value is passed through
`ServerModel.objectToUint8Array` / `uint8ArrayToObject`, so the map value is the encoded
JSON text):

```json
{
  "schema": 1,
  "seed": "1234567890",
  "team": 0,
  "slot": 3,
  "slotName": "PlayerName",
  "lastAppliedIndex": 42,
  "appliedHash": "fnv1a64:9f2c...",
  "unlockedLines": [[100101, 5303], [100101, 5340]],
  "grantedCurrency": { "4001": 3, "coin": 300 },
  "grantedHelpers": { "reroll": 2, "revive": 1 },
  "traps": [
    { "index": 40, "trapId": 1200001, "state": "pending" }
  ],
  "adopted": false,
  "updatedAt": "2026-11-23T12:00:00Z"
}
```

* `lastAppliedIndex` is the cursor.
* `appliedHash` is a hash of the applied prefix (see §4.1).
* `unlockedLines` is AP-owned state that has no game persistence (discovery 11); keeping it
  here means it rolls back with the save and is rebuilt on adoption.
* `grantedCurrency` / `grantedHelpers` are grant-once counters, independent of the player's
  current balance; they prevent a replay from refilling spent items.
* `traps` is the pending effect queue; entries are keyed by stream index so re-applying the
  same item is a no-op.
* Characters do **not** need an AP set: `baseActorPack.dict` is the game's own ownership
  record. Re-granting an owned character is a vanilla no-op.
* Do **not** store the full item list. The server replays it; a cached list would only add
  a second, staler copy.

Minimal format if only exactly-once is wanted: `schema`, `seed`, `team`, `slot`,
`slotName`, `lastAppliedIndex`, `appliedHash`. The rest are functional AP state that
happens to live in the same save-resident blob.

### 3.5 The `DB.ClientCustomData` mirror pitfall

There are two copies of the client custom data:

* `ModelClientCustomData.Instance` — the server-side model that is serialized into the save;
* `DB.ClientCustomData.Value` — the client mirror loaded at login and used by UI code.

`U.SetClientData(fn)` mutates the DB mirror and posts the **whole object**; the local handler
then replaces the model. `ServerModel.SaveCustomData(key, value)` reads the model, changes
one key and posts the whole model, but does **not** update `DB.ClientCustomData`.

If the mod writes only through `SaveCustomData`, a later game call such as
`U.SetClientData(e => e.finalBossPass = true)` posts the stale DB map and can drop the
`bbee_ap` key. Conversely, if the mod writes only through `SetClientData` using a stale DB
mirror, it can drop game keys written through `SaveCustomData` (e.g. `NewbieTutorial`).

Safe recipe **after login** (one JS turn):

```js
const state = ...;                                  // ledger object
ServerModel.SaveCustomData("bbee_ap", state);        // update the serialized model
DB.ClientCustomData.Value = ModelClientCustomData.Instance.Copy(); // keep the mirror current
// ... apply the item effects to the game models in the same turn ...
TsDataSaveManager.Instance.ManualSave();             // one synchronous save
```

Before `OnLoginSuccess`, `DB.ClientCustomData` has not been loaded yet (the login GET at
`OnLoginSuccess` is what fills it). At `LoadData`/`ServerModel.Load` time, write the model
only with `SaveCustomData`; the login GET will then populate the DB mirror from the model,
including the new key. Use the full recipe for grants made after `RC.Init`.

`SaveCustomData`/`LoadCustomData` use `RestRequestLocal`, which calls a non-async local
handler synchronously (`core/restrequest.js`), so the model is updated before
`ManualSave()` runs. `ManualSave()` uses the synchronous `ServerModel.Save()` (not the
async autosave), giving a consistent snapshot of the ledger and the mutated models.

`SaveCustomData` marks the **model** dirty (`forceSetDirty`) but does not increment the
save manager's `dirty` counter, so it does not by itself schedule an autosave. The mod must
call `ManualSave()` (or `SaveData()`) explicitly after a ledger update.

### 3.6 Role of the sidecar and config

* `Ap/ap-session.json` (discovery 06) remains the **namespace identity**: seed, slot name,
  team, slot, game version. Extend it with a per-slot map if multiple AP saves are allowed:
  `{ "slots": { "1": { "seed": "...", "slotName": "...", "lastAppliedMirror": 42 } } }`.
* The sidecar mirror is useful for detecting an unexpected rollback: if the mirror is ahead
  of the save cursor, the game restored an older save. The correct action is still to apply
  the tail; the warning is informational.
* BepInEx config holds connection settings only (host, port, slot name, password, tags).
  Never the cursor.

## 4. Apply model

### 4.1 Cursor + prefix hash

On every connect and every `index: 0` replay:

```
if cursor > stream.Count:            -> block (save ahead of server)
if hash(stream[0..cursor]) != appliedHash:
                                     -> block (stream changed / different world)
apply stream[cursor..stream.Count]; cursor = stream.Count; recompute/advance hash
```

The hash is cheap and catches the cases the cursor count cannot:

* the server rolled back and re-appended a different tail;
* the world was regenerated with the same seed but different item placement;
* the player connected to a different server whose slot stream happens to be the same
  length;
* the save was imported from an AP session with the same seed string but different slot
  data.

Use a stable serialization of `(item, location, player, flags)` per line and a 64-bit hash
(FNV-1a or xxHash). Recompute from the in-memory stream after a replay; for an append,
update incrementally. The exact algorithm is not security-sensitive.

`ItemsHandlingFlags.AllItems` is required so the starting inventory is part of the stream
and the hash. If the starting character is delivered through `slot_data` instead of an item,
apply `slot_data` separately and do not include it in the cursor.

### 4.2 Desired-state items

For these, **re-applying the same item is a no-op regardless of the cursor**:

| Item | Desired state | Idempotent operation |
|---|---|---|
| Character | actor is owned | `if (!owned) ChangeBaseActor(...)`; vanilla duplicate is `delta 0` (discovery 03) |
| Potential line | line is in the AP set | `if (!set.has(line)) set.add(line)`; the server-side offer filter reads the set (discovery 11) |
| Basic line bundle | lines are in the AP set | same |
| Currency / filler | the expected granted total has been added | store `grantedTotal` per currency in the ledger; add `max(0, expected - grantedTotal)`; never reset the balance, so spending is not refunded |
| Count-based helper (reroll, extra choice, revive) | the expected granted count has been added | store `grantedCount` per helper; add `max(0, expected - grantedCount)`; never reset the current count |

The currency/helper "granted" counters are **AP ledgers**, not the game balance: the player
can spend the granted items, and that must not make the AP grant repeat or refund the spend.
If the ledger is lost, adoption sets the counters to the totals found in the stream without
granting again.

### 4.3 Non-idempotent items

These cannot be made a pure "set desired state" or a one-time delta and rely on the cursor:

| Item | Why | Mitigation |
|---|---|---|
| Immediate traps (Entropy Drain, Potential Lock, Fragile, …) | a one-shot effect on the current run; the run state has no record of which traps fired | queue the trap in the ledger keyed by stream index and consume it at a defined trigger; never replay it on adoption |
| Anything random/time-based | not reproducible | avoid in the world design; or make it a queued effect |
| A direct effect whose "already happened" state is not observable | no counter/flag to compare | make it a queued effect with a ledger entry, or redesign it as a counter/set |

The **explicit list for the AP world**: traps and any immediate in-run effect must not be
designed as "apply at receipt". Consumables are fine as grant-once counters. If the world
emits an item as `ItemFlags.Trap`, the mod can also use the flag to route it to the queue
automatically.

### 4.4 Adoption (lost or foreign ledger)

A save with no `bbee_ap` key is not necessarily corrupt; it can be:

* a **new** AP save (first creation — `ServerModel.Load` was called with `isNew == true`);
* a foreign/imported save that was never touched by the mod;
* a save whose ledger was removed by a game update or manual edit.

Distinguish the new-save case from `TsDataSaveManager.LoadData`:

```js
const isNew = !ArchiveStrategy.HasArchive(ArchiveEnv.ActiveSlot);
// ServerModel.Load(archive, isNew) has the same flag as its second argument
```

| Case | Action |
|---|---|
| new save (`isNew == true`) | cursor 0; apply the full current stream (starting character/inventory included); write the ledger; save on the first safe lobby tick |
| existing save, ledger present, identity matches | verify hash, apply the tail |
| existing save, ledger present, identity/hash mismatch | **block**; show the seed/slot mismatch; do not modify the save |
| existing save, no ledger | **adoption**: rebuild `unlockedLines` from the full stream, reconcile characters by desired state, set currency/helper counters to their stream totals without granting, skip traps/one-shot effects, set `cursor = stream.Count`, write the ledger, warn |

Adoption is deliberately conservative: progression (characters/lines) is recoverable from
the stream, but one-shot effects cannot be replayed without risking duplicates. The player
is told that effect items from before the adoption are not re-granted.

Do not "just reapply everything" on a missing ledger. That is exactly the failure the issue
describes.

### 4.5 Save ordering and batching

* Apply state and update the ledger **in the same main-thread JS turn**. No save can
  interleave inside a JS turn.
* Update the ledger **after** the game mutations, then call
  `TsDataSaveManager.Instance.ManualSave()` on the main thread at a safe point (lobby or room
  transition, not during a scene load).
* Do not rely on the async autosave (`SaveData()`) for the acknowledgement:
  `SaveAsync()` serializes models asynchronously (`setModelMessageAsync`) and can snapshot a
  torn mix of models if it overlaps a mutation from another turn. `ManualSave()` uses the
  synchronous `ServerModel.Save()` and is the batch boundary.
* Batch. On connect, apply the whole missing tail once. Mid-game, debounce (e.g. 1–2 s of
  quiet) and save once per batch. Do not save per item; `SaveArchive` also writes
  hot/cloud/cold copies (discovery 06).
* The initial backlog applied in the `LoadData` postfix is a special case: apply + update
  the ledger there, but **do not save during login**. `DoLogin`/`ModelPlayer.Login` still
  runs `CheckActor`, `RecoverPlayerStatus` and the login response build; save on the first
  lobby tick after `OnLoginSuccess`/`RC.Init` instead. The in-memory ledger is already
  consistent, and a crash before that save replays the tail.
* If a save is already in flight (`TsDataSaveManager.Instance._isSaving == true`), wait for
  it to finish before calling `ManualSave`; keep a mod-level "save pending" flag and retry
  on the next tick.
* No write-ahead journal is needed. If `ManualSave` fails or the game crashes, the on-disk
  ledger is still at the previous batch and the on-disk state matches it; the replay is
  correct.
* If an item fails to apply, stop at that item and persist the cursor **before** it. Retry
  on the next tick/connect. Desired-state items are safe to retry; a trap is safe because
  its queue entry is keyed by the stream index.

## 5. Lifecycle hooks

The AP client is a background socket; the game is a single-threaded JS/Unity main loop. The
item applier is main-thread only.

| Stage | `TsDataSaveManager.loaded` | What to do |
|---|---|---|
| Plugin load / title screen | `false` | create the session; install the JS applier and the `LoadData`/`UnloadData` wrappers **before the save-select screen is interactive**; subscribe to `Socket.PacketReceived` **before** login; buffer packets in memory; do not touch any save |
| Save select, no save loaded | `false` | same; server replay may already be complete — keep it in memory |
| `TsDataSaveManager.LoadData()` returns | `true` | read the ledger; detect `isNew`; validate identity/hash; reconcile the tail in memory; write the ledger; **defer the save** to the first lobby tick (login still runs `CheckActor`/`RecoverPlayerStatus`) |
| Lobby / prep room | `true` | apply progression/currency/helper items immediately; `RC.UpdateChanges` for `DB.BaseActor`; queue traps for the next run/room; save after a debounce |
| Live run | `true` | apply meta items immediately; potential lines affect the **next** offer (the current offer list is already built server-side); do not mutate a reward UI that is open; traps queue for the next defined trigger |
| Run end / results | `true` | apply and save; no special case |
| `TsDataSaveManager.UnloadData()` (quit to title) | `false` | stop applying; keep the cursor in the save; packets keep buffering in memory |
| Load another slot | `false → true` | re-read that slot's ledger; reconcile independently; each save has its own cursor |
| Manual/auto save | `true` | ledger and state are in the same `DataSave`; nothing extra |
| Crash / alt-F4 | — | the next launch reads the last saved cursor; the replay fills the gap |
| AP disconnect/reconnect | unchanged | keep the cursor; on reconnect the `index: 0` replay re-establishes the stream; do not reapply the prefix |

Implementation shape (JS wrappers, installed in every `JsEnv.jsEnvs`):

```js
// TsDataSaveManager.prototype.LoadData
const isNew = !ArchiveStrategy.HasArchive(ArchiveEnv.ActiveSlot);
const result = originalLoadData.apply(this, args);
globalThis.__apItems.onSaveLoaded(isNew);   // read ledger, reconcile
return result;

// TsDataSaveManager.prototype.UnloadData
globalThis.__apItems.onSaveUnloaded();
return originalUnloadData.apply(this, args);
```

`ServerModel.Load` is an alternative seam and receives `isNew` as its second argument. It
(and the `LoadData` postfix) runs before `DoLogin`, so an item grant made there is already
part of the login response and needs no extra `RC.UpdateChanges`. Grants made **after**
`RC.Init` (lobby/run) do need `RC.UpdateChanges` (discovery 03/05). The split is therefore:
apply the initial backlog at `LoadData`/`Load`; apply later packets after `RC.Init` and call
`RC.UpdateChanges` for `DB.BaseActor`; save on the first lobby tick and after later batches.

Do not apply on the socket thread. Mirror the DeathLink design: the socket handler copies
the packet, the main-thread pump (`Update` or a ~10 Hz loop) drains it and calls the JS
applier. `JsEnv.jsEnvs` can contain more than one environment; install the applier in every
env and log which one accepted it (discovery 07/12).

## 6. Failure matrix

| Scenario | Save cursor vs server | What the player sees | Correct handling |
|---|---|---|---|
| Normal reconnect | equal or behind | nothing; maybe a brief "catching up" | `index: 0` replay; apply the tail from the save cursor |
| Live item during a run | behind by 1..N | item applied; save within the debounce | append, apply, update ledger, one save |
| Crash before the next save | save cursor behind by the unsaved batch | the batch's effect is gone after relaunch | replay the batch; both state and cursor were lost, so this is correct |
| Crash after the save | equal | no replay | nothing to apply |
| Game cold-backup rollback | save cursor older | the rolled-back state is missing the tail | replay the tail; it is exactly what the older save lacks |
| Save imported from another machine, same AP session | cursor travels with the save | catch-up only | verify identity/hash; apply the tail |
| Save imported from a different AP session | identity mismatch | blocking dialog | refuse; offer the correct session or adoption |
| Foreign save, no ledger | unknown | adoption dialog | rebuild sets, skip effects, set cursor to the stream end, warn |
| Seed/team/slot change | identity mismatch | blocking dialog | refuse; never apply to the wrong save |
| Server reset / shorter stream | cursor ahead | blocking dialog | refuse; do not rewind. Offer a new AP save or an explicit reset |
| Regenerated world, same seed, different order | prefix hash mismatch | blocking dialog | refuse; the save and the world do not match |
| JS applier installed after `LoadData` (late install) | no `LoadData` event was observed | late-install warning | never guess "new": adopt, skip effect replay, and reconcile the starting character via `slot_data`/desired state; install earlier next launch |
| Mod update with a new ledger schema | version mismatch | migration or blocking | migrate known fields; a newer unknown schema is read-only/blocking |
| Mod disabled, vanilla play, re-enabled | cursor and state persisted | items received while disabled replay on next connect | apply the tail; characters/lines are desired-state, currency counters are AP-owned |
| Multiple AP save slots | each save has its own cursor | independent progression | reconcile each on `LoadData`; the server stream is shared, so a copied save is expected to catch up independently (not a cross-save duplicate bug); the sidecar mirror is per-slot |
| Duplicate/out-of-order packet | `index < stream.Count` or `> stream.Count` | nothing | ignore the overlap or request `Sync`; never apply a gap |
| Unknown item id (mod/world version mismatch) | at the unknown item | blocking/log line | stop at that index, surface the version mismatch, do not advance silently |
| Item application throws | at the failed item | log line | keep the cursor before it; retry next tick/connect |
| Alt-F4 during `ManualSave` | the last complete save | normal relaunch | `ValidateArchive`/`SafeRead` selects a complete slot or backup; each complete copy contains a consistent cursor + state pair |

The key row is the rollback row: because the cursor lives in the save, "the save is older
than the cursor" is impossible. The only way to get that failure is to put the cursor
outside the save, which is why §3.3 is mandatory.

## 7. Runtime POC plan

The core protocol facts are source-verified; the runtime POC should close the two remaining
uncertainties without requiring the full AP world/client:

### 7.1 POC A — synthetic packet replay + real save ledger (no AP server)

A throwaway plugin (`BbEeItemReceiptPoc`, outside the repo, removed afterwards) that:

1. installs the applier and the JS ledger helper in every `JsEnv`;
2. injects synthetic `ReceivedItemsPacket` sequences directly into the mod's packet handler
   (index 0 full replay, index N continuation, gap, duplicate, shorter stream);
3. applies a harmless test item type (a character already owned, plus a test line set) and
   writes `bbee_ap` through `ServerModel.SaveCustomData`;
4. calls `ManualSave()`; on the next launch, reads the ledger from the slot file;
5. logs `[IR] RX`, `APPLIED`, `REPLAY_SKIP`, `GAP`, `DUP`, `BLOCK_AHEAD`, `BLOCK_HASH`,
   `ADOPT`, `LEDGER_READ/WRITE` and `SAVE_OK`.

Acceptance:

* a reconnect replays the full stream and applies zero items;
* a crash before the save replays the batch and applies it once to the rolled-back state;
* a crash after the save applies zero items;
* deleting the ledger triggers adoption, not replay;
* a changed prefix hash blocks;
* the `bbee_ap` key survives `ManualSave` + relaunch and does not break the game's own
  `NewbieTutorial`/`PvpPlayed` keys after a `U.SetClientData` call.

### 7.2 POC B — live AP stream (with #22)

Once the real client and a generated BBEE world exist:

* connect with `ItemsHandlingFlags.AllItems` to a local Archipelago server;
* verify the first packet is `index: 0` with the starting inventory;
* send an item from the server console (`!send`) and verify a non-zero continuation;
* reconnect and verify the `index: 0` replay applies nothing;
* force a `Sync` and verify the resync;
* stop the server mid-session and restart it; verify the cursor/hash handling.

### 7.3 Runtime results (user, 2026-11-23)

The POC ran two sessions against a fresh `Poc/` save namespace. `Poc/` is a throwaway
namespace that isolates the test from both vanilla `Save/` and `Ap/`; the ledger mechanism
is path-independent.

**Phase 1 — new save.**

| Check | Result |
|---|---|
| full replay `index: 0` with 4 items | applied 4; ledger cursor 4, hash `fnv1a32:c23d9661` |
| continuation `index: 4` with 1 item | applied 1; cursor 5, hash `fnv1a32:e9844cf2` |
| `ManualSave()` + relaunch | ledger read back cursor 5, same hash and line set |
| `U.SetClientData` after the write | `CLOBBER_OK`; `bbee_ap` survived the whole-object post |

**Phase 2 — same save.**

| Check | Result |
|---|---|
| full replay `index: 0` with the 5 applied items | `REPLAY_SKIP cursor=5 stream=5` — **zero applied** |
| continuation `index: 5` | applied 1; cursor 6, hash `fnv1a32:50e67715` |
| gap `index: 8` when the stream is 6 | `GAP`; no apply |
| duplicate `index: 2` | `DUP`; ignored |
| shorter stream (4 items) with cursor 6 | `BLOCK_AHEAD cursor=6 stream=4` |
| changed prefix at the same length | `BLOCK_HASH stored=... actual=...` |
| lost ledger (simulated) | `ADOPT cursor=6 lines=4`; no effect replayed, line set rebuilt |

The ledger observed in the save after phase 2:

```json
{"schema":1,"seed":"poc","team":0,"slot":0,"slotName":"poc",
 "lastAppliedIndex":6,"appliedHash":"fnv1a32:50e67715",
 "unlockedLines":[[100101,5303],[100101,5340],[100401,5601],[100401,5602]],
 "traps":[],"adopted":true,"pocPhase":3}
```

This runtime-verifies the in-save container, the cursor, the prefix hash, the replay skip,
the gap/duplicate handling, the short-stream/hash blocks, adoption and the
`DB.ClientCustomData` refresh recipe. The POC used a 32-bit FNV hash and the `Poc/`
namespace; production uses 64-bit and `Ap/`.

### 7.4 Install timing (POC finding)

The POC's first build installed the JS applier after a fixed 25 s delay. That is too late:
the player can reach the save select and start a save before the `LoadData` wrapper exists.
If the wrapper is missed, the applier cannot distinguish a brand-new save from an existing
one; the safe fallback is adoption, which would skip the starting character/inventory unless
those are delivered separately.

Production rules:

* install the JS applier at `GameGlobal.IsReady` (or as soon as the JS environment exposes
  `require`), before the login/save-select screen is interactive;
* keep `LoadData`/`UnloadData` as the flush hooks, not as the install trigger;
* on a late install (save already loaded), treat the save as adoption — never guess "new" —
  and reconcile the starting character through `slot_data`/desired state so the player
  cannot be dead-ended;
* do not use a fixed multi-second startup delay as the install gate. The C#↔JS pump should
  also avoid `Eval<object>`: the POC hit a Puerts generic-method-store failure and had to
  use `Eval<string>` for the tick call (the DeathLink/zone pumps should do the same).

**Runtime check (2026-11-23).** The fixed POC installed at `GameGlobal.IsReady` (retrying
every second) and then loaded the phase-3 save. The log order was
`[POC] install env=0 result=ok` → `[IR] WRAPPED_LOADDATA` → `[IR] LOADED isNew=false`, with
**no** `LOADED_POLL_LATE`. The `LoadData` wrapper was therefore installed before the save
load, and the item applier could distinguish new/existing normally. The production mod must
reproduce that ordering; a fixed 25 s delay does not.

## 8. Not verified

* A live `ReceivedItems` stream (index 0 replay, continuation, `Sync`) against a real
  server; the protocol is verified from `MultiServer.py` and the 6.7.1 library source.
* A live `session.Socket.PacketReceived` subscription and the socket-thread → main-thread
  pump; POC A fed the applier directly with synthetic packets.
* A real alt-F4 between an in-memory batch and the next save. POC A verified the replay
  logic and the saved-cursor path; the unsaved-window crash itself was not exercised.
* `ManualSave()` timing while an async autosave is in flight; the game itself calls
  `ManualSave()` at run end, but the overlapping-autosave case was not measured.
* `ArchiveInheritFields` containing `ModelClientCustomData` (the save "Inherit" action);
  a save without the ledger is handled as adoption either way.
* Multiple AP save slots under one `Ap/` namespace, import/export, and server rollback.
* A real AP world's starting inventory modelling (item vs `slot_data`).
* The production implementation's install-before-save-select: the POC timing check passed
  with `GameGlobal.IsReady`, but the real mod must reproduce it alongside the AP client
  (#22) and the in-game UI.

## 9. Evidence index

### Archipelago server (`ArchipelagoMW/Archipelago` 0.6.2)

| Symbol | Where |
|---|---|
| `ReceivedItems { index: 0, items: start_inventory + items }` at login | `MultiServer.py` ~1847–1851 |
| `send_new_items`: `index = send_index`, tail items | `MultiServer.py` ~1024–1038 |
| `Sync` resends `index: 0` | `MultiServer.py` ~1918–1922 |
| `ConnectUpdate` with a new `items_handling` resends `index: 0` | `MultiServer.py` ~1886–1897 |
| `items_handling` ⇄ `no_items`/`remote_items`/`remote_start_inventory` | `MultiServer.py` ~147–157 |
| `received_items` persisted in the multidata | `MultiServer.py` ~612, ~640 |

### Archipelago client (`Archipelago.MultiClient.Net` 6.7.1)

| Symbol | Where |
|---|---|
| `ReceivedItemsPacket.Index` / `.Items` | `Packets/ReceivedItemsPacket.cs` |
| `NetworkItem.Item/Location/Player/Flags` | `Models/NetworkItem.cs` |
| `ItemsHandlingFlags.AllItems = 7` | `Enums/ItemsHandlingFlags.cs` |
| `ItemFlags.Trap = 4` | `Enums/ItemFlags.cs` |
| `ReceivedItemsHelper.Index`, `AllItemsReceived`, `ItemReceived`, queue | `Helpers/ReceivedItemsHelper.cs` |
| `PerformResynchronization` (clear + re-enqueue all) | `Helpers/ReceivedItemsHelper.cs` |
| `previouslyReceived.Contains(item)` is reference equality (`ItemInfo` has no `Equals`) | `Helpers/ReceivedItemsHelper.cs`, `Models/ItemInfo.cs` |
| `ConcurrentList` built on `ConcurrentDictionary.Values` | `ConcurrentCollection/ConcurrentList.cs` |
| `IArchipelagoSession.Socket` / `.Items` | `ArchipelagoSession.cs` |

### Game JS (decrypted `js_dump`)

| Symbol | File |
|---|---|
| `createModelMap` includes `ModelClientCustomData` | `server/model/modelmanager.js` |
| `ServerModel.Save/SaveAsync/Load` (known-model merge; unknown messages dropped) | `server/model/modelmanager.js` |
| `ServerModel.SaveCustomData/LoadCustomData/HasCustomData` | `server/model/modelmanager.js` |
| `ModelClientCustomData` (`STClientCustomData` wrapper) | `server/model/clientcustomdata.js` |
| `HandleApiClientCustomData` (GET returns a copy; POST `SaveData`) | `server/views/common.js` |
| `STClientCustomData.customData` map (field 16, key 1, bytes 2) | `gen/pbdef.js` |
| `U.SetClientData` / `SetPlayerData` / `GetPlayerData` | `core/util.js` |
| `PlayerDataKeysThatNeedsToStoreToSlotSaveFile` | `core/util.js` |
| `TsDataSaveManager.LoadData/UnloadData/ManualSave/SaveData`; autosave cadence | `manager/tsdatasavemanager.js` |
| `Login.StartGame` (`LoadData` → `DoLogin`) and `OnLoginSuccess` (`RC.Init`, customData GET) | `window/login.js` |
| `RestRequestLocal` synchronous local handlers | `core/restrequest.js` |

### Offline save evidence

```
<account>/Ap.issue5-test-20261122/Save/1
  LZ4 frame -> DataSave id "AutoSave", savedTimes 15, 30 models
  ModelClientCustomData 91 B:
    customData[NewbieTutorial] = false
    customData[PveTeamMatch_SelectedFinalBoss] = false
    customData[PvpPlayed] = false
```

The decode used the same LZ4-frame + protobuf approach as discovery 06 §2.3; the tool was
throwaway and is not in the repository.

## 10. Implementation checklist (for the implementation issue)

1. `ApState` ledger (JSON, schema v1) in `ModelClientCustomData.customData["bbee_ap"]`:
   seed/team/slot/slotName, `lastAppliedIndex`, `appliedHash`, `unlockedLines`, `traps`,
   `adopted`.
2. `ApItemStream` (C#): subscribe to `session.Socket.PacketReceived` before login; maintain
   the ordered in-memory stream; `index: 0` replace, contiguous append, gap → `Sync`;
   marshal batches to the main thread; never persist the list.
3. `ApItemApplier` (JS/main thread): gate on `TsDataSaveManager.loaded`; validate identity
   and prefix hash; apply the tail; desired-state for characters/lines/currency/helpers;
   queue traps by stream index; unknown item id stops the cursor.
4. Lifecycle wrappers: `TsDataSaveManager.LoadData` (read ledger, detect `isNew`),
   `UnloadData` (stop applying), and the main-thread pump. Install in every `JsEnv` **before
   the save-select screen is interactive** (at `GameGlobal.IsReady`, not after a fixed
   delay); a late install falls back to adoption and reconciles the starting character via
   `slot_data`. Use `Eval<string>` in the C# pump, not `Eval<object>` (POC finding).
5. Adoption and mismatch UI: new save vs foreign save, seed/slot mismatch, shorter stream,
   hash mismatch, unknown item. Never silently apply.
6. Write path: `ServerModel.SaveCustomData` + refresh `DB.ClientCustomData` +
   `ManualSave()` in one turn; batch/debounce; wait for an in-flight save.
7. `RC.UpdateChanges` after any character/currency grant made after `RC.Init`.
8. Manual tests: reconnect, crash-before-save, crash-after-save, cold-backup rollback,
   import, loss of the ledger, changed stream, multiple slots, alt-F4 during save.
9. Keep a sidecar mirror (`ap-session.json` per-slot map) for diagnostics only.

## 11. Cross-issue notes

* **#11 (potential lines):** the line set is AP-owned and has no save persistence; store it
  in the same ledger so it rolls back with the save and is rebuildable on adoption.
* **#03/#05 (characters):** ownership is the game's `baseActorPack`; AP characters are a
  desired-state set, so a replay is safe. The AP grant must use the firewall allow flag
  from discovery 03.
* **#12 (DeathLink):** not an item; the no-echo suppression is separate. The C#↔JS
  main-thread pump shape is reusable.
* **#22 (AP client):** the client must subscribe to packets before login, use
  `ItemsHandlingFlags.AllItems`, expose `RoomState.Seed`/`ConnectionInfo` to the ledger,
  and install the JS applier before the save-select screen is interactive. Do not gate the
  install on the network connection: the applier and the `LoadData` wrapper must exist even
  if the player starts a save while the socket is still connecting.
* **World design:** prefer set/count items; make traps queue-based; make filler a fixed
  total; avoid immediate in-run effects and random/time-based items. Do not reuse the
  character-unlock token (`Item 4001`/`4091`/`4092`) as filler: discovery 05's firewall
  drops it, and discovery 03 blocks the conversion that would spend it.
* **Save isolation (#06):** the ledger lives inside the AP slot, so it is automatically
  isolated from vanilla; the sidecar remains the namespace-level identity.
