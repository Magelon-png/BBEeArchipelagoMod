# Item receipt ledger and applier core (issue #74)

> Issue: [#74](https://github.com/Magelon-png/BBEeArchipelagoMod/issues/74).
> Design: [`../discovery/17-item-receipt-idempotency.md`](../discovery/17-item-receipt-idempotency.md) §2–§5, §10,
> [`../discovery/23-archipelago-items.md`](../discovery/23-archipelago-items.md) §9,
> [`../discovery/22-archipelago-client.md`](../discovery/22-archipelago-client.md) §3.5, §4.5, §5.7,
> [`../discovery/37-universal-tracker.md`](../discovery/37-universal-tracker.md) §6.2.
> Client: [`72-ap-client.md`](72-ap-client.md). `slot_data`: [`73-slot-data-dlc-drift.md`](73-slot-data-dlc-drift.md).
> Filler target: [`80-buffered-filler.md`](80-buffered-filler.md).

The server replays the full item list on every connection and has no acknowledgement.
This issue makes the mod consume that stream exactly once per save lineage: one ordered
in-memory stream, one save-resident cursor + prefix hash, desired-state sets/counters,
one-shot queues, a family handler seam, and one synchronous save per batch.

**POC A alignment pass (2026-11-26):** the DB mirror is now resolved through
`require("DataBinding").DB` (the module exports `DB`, not `ClientCustomData`); the
commit is hard-failed if the mirror is unavailable; the commit uses the game JS
environment; a forced Sync replay is flagged for the UI; a corrupt ledger blocks; and
the cursor/hash decisions moved into the pure `ApItemApplyEngine` with a POC A phase
1/2 unit test.

**Runtime validation (2026-11-26):** a real 3-pack room (`98140285677669190941`) was
used with three items pre-sent before a new save. The new save applied items 0–2 and
saved cursor 3 with `mirror=ok`; relaunches at cursor 3 and 5 applied zero; queued and
live continuations applied exactly one each (cursor 4, then 5/6); a live item produced
the native `Item: Filler: Exchange Points from Server` toast; and the F7 diagnostics
clobber probe (`U.SetClientData` + `ManualSave`) left the ledger readable at cursor 5
with `mirror=ok` (no adoption). Synthetic edge cases (gap/duplicate, shorter stream,
changed hash, corrupt ledger, unknown item) remain covered by the pure suite.

## Files

| File | Responsibility |
|---|---|
| `Items/ApItemStream.cs` | `ApItemRecord`, the ordered stream (`index 0` replace, contiguous append, gap/overlap), and the FNV-1a 64 prefix hash. Pure. |
| `Items/ApItemKey.cs` | Canonical `slot_data.item_ids` key parser (`Character`, `Potential`, `MindUpgrade`, `MindCrystal`, `Trap`, `Filler`, `ProgressiveZoneAccess`; the retired `ZoneAccess` keys are still parsed for a legacy receipt). Pure. |
| `Items/ApItemLedger.cs` | Schema v1 ledger, identity, desired-state mutation, unmapped record, JSON read/write. Pure. |
| `Items/ApItemApplyEngine.cs` | Pure cursor/hash gate and ordered tail walk; returns an outcome instead of touching Unity/JS/save. |
| `Items/ApLedgerStartPolicy.cs` | Pure new-save/adoption/block/wait decision for a missing ledger. |
| `Items/ApLedgerReadResult.cs` | Pure parser for the `items.ledger.read` payloads (missing/found/corrupt/retry, multi-env, mirror state). |
| `Items/ApItemHandlers.cs` | `IItemHandler` + one default handler per V1 family; #75–#80 replace one family at a time. `Character` is `Items/ApCharacterItemHandler.cs` (#75); `MindUpgrade`/`MindCrystal` are `Mind/ApMindItemHandlers.cs` (#77); `Potential` is `Potential/ApPotentialItemHandler.cs` (#76); `HeatRegulator` is `Items/ApHeatRegulatorItemHandler.cs`, `AdvancedMode`/`NormalMode` are `Items/ApModeUnlockItemHandler.cs` (#108), `RebornLife` is `Items/ApRebornLifeItemHandler.cs` (#162) and `TacticRarity` is `Items/ApTacticRarityItemHandler.cs` (#163). |
| `Items/ApItemApplier.cs` | Main-thread scheduler: ledger read/policy, engine call, commit/save, adoption/block notices. |
| `Items/ApClobberProbe.cs` | Debug-only F7 probe (#122): `U.SetClientData` + `ManualSave` for the POC A mirror/clobber check. |
| `ApClient/ApClient.cs` | Packet-level `ApItemStream` feed, gap → `SyncPacket` with the next replay flagged, `ItemStreamReady` for reconnect safety. |
| `js/bbee_runtime.js` | `items.ledger.read` / `items.commit` (save model + DB mirror + one `ManualSave`) and the refresh-hook registry. |
| `Saves/ApSessionSidecar.cs` | Optional per-slot diagnostic mirror of the ledger cursor/hash; never read as authority. |
| `tests/BbEeArchipelagoMod.Tests/` | Pure MSTest coverage for the stream/hash, key parser, ledger schema/identity, desired state/queues, read parser, start policy, apply engine and the POC A phase 1/2 simulation. |

## Ledger schema v1

Stored as a JSON object under `ModelClientCustomData.customData["bbee_ap"]`:

```json
{
  "schemaVersion": 1,
  "seed": "99839687692885328572",
  "team": 0,
  "slot": 1,
  "slotName": "BBEETest",
  "startingCharacter": 100101,
  "lastAppliedIndex": 12,
  "appliedHash": "fnv1a64:...",
  "characters": [100201],
  "potentialLines": [{ "actorId": 100101, "orderId": 5303 }],
  "mindCrystals": [2],
  "progressiveZoneAccess": 2,
  "mindUpgradeCopies": 2,
  "heatRegulators": 1,
  "advancedMode": true,
  "normalMode": false,
  "rebornLives": 2,
  "tacticRarity": 1,
  "clearedActors": [100101, 100201],
  "victorySent": false,
  "qualifiedActors": [100101, 100201],
  "qualifiedClears": 2,
  "lastGoalRun": "4985231",
  "pendingGoalClears": [{ "actorId": 100301, "modeId": 4, "heat": 100, "runId": "4985232", "adopted": false }],
  "fillerBalances": { "ep": 3, "heal": 1, "ap": 2, "frag": 1 },
  "fillerReceived": { "ep": 3, "heal": 1 },
  "fillerReceivedMigrated": true,
  "pendingTraps": [{ "streamIndex": 8, "trapId": "bbee_item_trap_short", "tier": "short", "state": "pending" }],
  "activeTraps": [],
  "bossRoute": {
    "runId": "1700000000",
    "actorId": 100101,
    "dungeonId": 1001,
    "modeId": 1,
    "seed": 12345,
    "entries": [{ "phase": 1, "stageIndex": 5, "roomType": 6, "theme": 111,
                  "stageIdx": "Stage01/boss_mountain", "bossId": 350601, "name": "Watcher" }]
  },
  "bufferedFillers": [{ "streamIndex": 9, "kind": "ap", "amount": 1, "state": "buffered" }],
  "unmappedItems": [{ "itemId": 6209999, "name": "Item 6209999", "firstIndex": 10, "count": 1 }],
  "adopted": false,
  "updatedAt": "2026-11-26T..."
}
```

> A pre-2.0.0 ledger stored `"zoneAccess": [2, 3]` instead. It is read once, the
> contiguous prefix becomes `progressiveZoneAccess` and the legacy field is not written
> back (#140). Catalog 2 still blocks the old *seed*; the migration only keeps a save
> written by the previous mod readable.

Decisions:

* `lastAppliedIndex` is the number of applied items, not an AP id.
* `appliedHash` is the FNV-1a 64 hash of the canonical
  `itemId|locationId|playerId|flags\n` prefix. Empty prefix = the FNV offset basis.
* The **first** write on a new save fills the identity from the login (`seed`,
  `team`, `slot`, `slotName`, `starting_character`) and starts at cursor 0.
* A legacy POC `schema` field is accepted as an alias of `schemaVersion`; any other
  schema value is a blocking read.
* `bossRoute` is the zone 1–4 route pinned at the start of the current run (#186). Its
  `runId` is a mod-owned `run-<timestamp>-<actor>-<random>` key (the game has no stable run
  id; discovery 40). A new run replaces it. It is not an AP check or an item; a restore
  adopts the ledger route without comparing it to an unstable game field.
* `fillerBalances.ap` / `.frag` and `kind: "ap"` / `"frag"` are implemented (#80;
  AP = Mind Upgrade currency, Fragmented Mind = Mind Crystal upgrade currency). `ep` and
  `heal` in `fillerBalances` are derived from the permanent `fillerReceived` counts
  (#165), not from the queue. The AP/Fragmented Mind balances are derived from the
  buffered receipts on every change and on load.
* `fillerReceived` is the permanent EP/Repair Kit received count (#165). A pre-feature
  ledger has no field; `Normalize` seeds it from the pending EP/Repair receipts (the
  offline lower bound) and the applier raises it from the applied stream prefix on the
  first connected load. `fillerReceivedMigrated` records that the stream scan ran.
* `unmappedItems` is the append-only repair queue. A repeated retry at the same
  stream position does not increment `count`; a later occurrence does.
* The full item list is never persisted. The server replay is the list.

## Stream rules

`ApClient` already subscribes to `Socket.PacketReceived` before login and copies
packets to the Unity pump. `ApItemStream.Accept` adds the stream rules:

| Incoming | Result |
|---|---|
| `index == 0` | replace the stream (the authoritative full replay) |
| `index == Count` | append the tail |
| `index > Count` | gap: log, send `SyncPacket`, do not apply |
| `index < Count`, matching overlap | ignore the overlap; append only a new tail if present |
| `index < Count`, different overlap | gap: request `Sync`, do not apply |

The stream is reset when a connection starts and is never saved. `ItemStreamReady`
becomes true only after a valid packet, so a reconnecting client does not interpret
its empty pre-replay stream as a shorter server stream. A forced `Sync` sets the
client's replay flag before sending, so the server's `index: 0` answer also suppresses
item toasts in the UI (the ledger skips it independently). If a save cursor is non-zero
and no replay arrives, the applier stays in `WaitingForStream` and logs a warning; it
does not block a valid save on a slow replay.

## Application order

`ApItemApplier.Tick` runs on the Unity main thread after `ApClient.Tick`:

1. Wait for `TsDataSaveManager.loaded` (the `SaveLoaded` event) and JS readiness.
2. Read the ledger once per save (`items.ledger.read`). The pure
   `ApLedgerReadResult` classifies the payloads:
   - `Missing`: the key is absent;
   - `Found`: a schema-v1 ledger;
   - `Corrupt`: the key exists but is unreadable/unsupported → **block**;
   - `Retry`: no usable answer yet; retry for up to 15 s, then **block**.
   The read also reports the DB mirror state. `mirror:"missing"` blocks before any
   item is touched; the commit path would otherwise be unsafe.
3. `ApLedgerStartPolicy` decides a missing ledger: new save (full replay), adoption
   (existing save / late install / foreign namespace), block (blocked namespace) or wait
   (namespace not ready). A new save creates a cursor-0 ledger and fills the identity
   from the login. Adoption is the flow in [`90-ledger-adoption.md`](90-ledger-adoption.md):
   it asks for consent, rebuilds the desired state from the stream prefix, sets the cursor
   to the stream end and skips one-shot effects.
4. Existing save: validate the ledger identity (`seed`, `team`, `slot`, `slotName`,
   `startingCharacter`) before touching an item. A mismatch blocks.
5. `ApItemApplyEngine` validates `cursor <= stream.Count` and
   `hash(stream[0..cursor]) == appliedHash`. A shorter stream (`BlockedAhead`) or a
   changed prefix (`BlockedHash`) blocks before any item; a full replay at the cursor is
   `UpToDate` (zero applied).
6. The engine walks the tail in order:
   - map `ItemId` through `slot_data.item_ids`; parse the canonical key;
   - call the family `IItemHandler` (a no-op for every family until #75–#80);
   - after a successful handler, apply the AP-owned desired state;
   - advance the cursor only after the handler succeeds;
   - an unknown id/key, a handler `Reject`, a retry/exception stops the cursor
     **before** that item (unknown ids are recorded once in `unmappedItems`).
7. If anything changed, write the ledger through `items.commit` once and call
   `ManualSave()` once at the batch boundary. The commit must confirm `mirror:"ok"` and
   the game JS environment; a failure is retried for up to 15 s and then blocks. No save
   is ever attempted from a socket callback.

The desired state is ledger-owned and idempotent:

| Family | Ledger effect |
|---|---|
| Character | add actor to `characters` |
| Potential line | add `(actorId, orderId)` to `potentialLines` |
| Progressive Mind Upgrade | `mindUpgradeCopies = min(10, copies + 1)`; the 11th is a no-op |
| Mind crystal | add id to `mindCrystals` |
| Progressive Zone Access (#140) | `progressiveZoneAccess = min(5, copies + 1)`; the zones 2..count+1 are derived, never stored |
| Progressive Entropy Reduction (#108 2.2.0) | `heatRegulators = min(20, copies + 1)`; the shared Advanced/Extreme floor is derived from the seed's `starting_minimum_entropy`/`progressive_entropy_step`, never stored |
| Escape death (internal `Reborn`, #162) | `rebornLives = min(3, copies + 1)`: a received-copy counter, never consumed; the JS sets `EAttrType.ExtraRebornMax` to that count at the next `breedSelfPlayerLoad` ([Discovery 43](../discovery/43-reborn-life.md)) |
| Progressive Tactic Rarity (#163) | `tacticRarity = min(3, copies + 1)`; the offer floor `min(4, copies + 1)` is derived, never stored ([Discovery 44](../discovery/44-tactic-rarity.md)) |
| Clear / victory (#83) | `clearedActors` is the distinct clear set; `victorySent` is the one-shot goal guard |
| Qualified goal progress (#149) | `qualifiedActors`/`qualifiedClears` are the filter-qualified progress, kept separate from `clearedActors`; `pendingGoalClears` holds a clear until the seed's options are known (bounded to 128); `lastGoalRun` dedupes a run with a stable id, and the adopted-replay rule counts the first poll-detected clear of an actor once |
| Advanced Mode (#108 3.0.0) | `advancedMode = true` (one-shot; a second copy is a no-op) |
| Normal Mode (#108 3.0.0) | `normalMode = true` (one-shot; a second copy is a no-op) |
| Trap | append `{streamIndex, trapId, tier, state:"pending"}` |
| Filler (#80/#165) | `ep`/`heal` increment the permanent `fillerReceived` counts (never consumed); `ap`/`frag` append `{streamIndex, kind, amount}` to `bufferedFillers` |

One-shot items are never re-enqueued from an `index: 0` replay: the ledger cursor
skips items before it, and the queue entries are keyed by stream index.

The Progressive Entropy Reduction counter is also a **difficulty-plan dependency**:
`ApDifficultyService` must not arm the forced Entropy path on an existing save until
`ApItemApplier.LedgerLoaded` is true, otherwise it reads the null-ledger `0` fallback and
would overwrite a valid composition with the 0-regulator preset (#185).

## Handler seam

```csharp
public interface IItemHandler
{
    string Name { get; }
    ApItemFamily Family { get; }
    ApItemHandlerResult Apply(ApItemContext context);
}
```

`ApItemHandlers.Register(handler)` replaces one family's default no-op handler. The
context exposes the item, parsed key, stream index, ledger and display name. A
handler only performs the game mutation; it must **not** advance the cursor or save.
`ApItemHandlerResult.Ok(refresh: true)` requests the post-batch refresh hook. #75/#80
register `bbee.ap.registerItemRefresh(fn)` in JS for `RC.UpdateChanges`/DB mirror
work; the applier calls all hooks at most once per committed batch.

## Save path and mirror

`items.commit` is one JS turn:

```js
const DB = require("DataBinding").DB; // DataBinding exports DB as a named export
if (!DB || !DB.ClientCustomData) return { ok: false, reason: "db-mirror-missing" };

ServerModel.SaveCustomData("bbee_ap", ledger);
DB.ClientCustomData.Value = ModelClientCustomData.Instance.Copy();
// optional post-batch refresh hooks
TsDataSaveManager.Instance.ManualSave(); // synchronous; one per batch
return { ok: true, mirror: "ok" };
```

`items.ledger.read` reports the same mirror state. The applier refuses to apply any
item when the mirror is missing, and refuses to accept a commit that does not confirm
`mirror:"ok"`; this is the POC A `U.SetClientData` clobber guard. A commit failure is
retried for up to 15 s and then blocks with a visible error. The commit runs in the
game JS environment (`ApJsBridge.TryRequestAny`), even when a non-game environment
answers first.

`ap-session.json` gets an optional diagnostic mirror (`lastAppliedMirror`,
`lastAppliedHash`, `ledgerAdopted`) for support. It is written only after a committed
batch and is never read back as the authority; a save rollback or a copied save shows
as a mirror mismatch, which is informational.

## Diagnostics

F1/startup now include a `ledger=` segment:

```
state=Ready cursor=12/12 applied=12 unmapped=0 sets=c1 p1 x1 z2 m2 t0/0 f1 u0
dirty=False mirror=ok adopted=False error=none
```

The F1 filler row shows the ledger totals (`Exchange Points (EP)` / `Repair Kits` /
`AP` / `Fragmented Mind`) plus the live JS state (`fillers=…`). EP/Repair are the
permanent received counts; AP/Fragmented Mind are the pending lobby receipts.

## Tests

`dotnet test tests/BbEeArchipelagoMod.Tests/BbEeArchipelagoMod.Tests.csproj` covers:

* `index 0` replace, contiguous append, gap, duplicate overlap, extended overlap and
  changed-overlap gap;
* stable/position-sensitive prefix hashes and same-item-at-two-positions;
* all canonical key families and their invalid suffixes;
* schema round-trip, legacy `schema`, newer schema rejection, identity mismatch,
  identity fill, cursor clamping, mind cap, unmapped dedupe;
* desired-state idempotence and one-shot queue keying;
* `ApLedgerReadResult`: missing/found/corrupt/invalid JSON/newer schema/multi-env and
  the mirror field;
* `ApLedgerStartPolicy`: new save, existing save, late install, foreign, blocked and
  pending/disabled namespaces;
* `ApItemApplyEngine`: retry/reject/unmapped stops, exact cursor, and the **POC A phase
  1/2 simulation**: full replay applies four, continuation applies one, relaunch replay
  applies zero, the next continuation applies one, gap/duplicate apply zero, a shorter
  stream blocks ahead and a changed prefix blocks the hash.

The pure suite is the POC A decision proof. The save/JS round-trip was validated on
2026-11-26 (results below); the checklist remains for future builds.

## Runtime acceptance

The game is never launched by the coding agent. The pure POC A test proves the five
decisions; the steps below validate the real save/JS round-trip.

**Preparation**

1. Build `Release`, close the game, and copy the **whole** output folder over
   `BepInEx/plugins/BbEeArchipelagoMod/` (DLLs and the complete `js/` folder; the JS
   and DLL versions must match). Preserve `BepInEx/config/BbEeArchipelagoMod.cfg`.
2. Start a **fresh** room with a new generator seed (see
   [`../guides/local-test-server.md`](../guides/local-test-server.md)) so
   `Ap/<roomSeed>/` is a new namespace. Use the room's slot name (`BBEETest`).
3. Watch the log while testing:
   `tail -f BepInEx/LogOutput.log | grep -E '\[AP:(Items|Client|Core|Diag)\]'`.
4. Connect on the title (`F9`, or the first-run auto-open) **before** starting the new
   save. Use `ws://127.0.0.1:38281`, empty password, slot `BBEETest`; never enter the
   generator seed.

**Checks**

1. **New save / full replay:** connect to a generated room, start a fresh AP slot.
   Expected: `new save: no ledger yet`, `ledger identity created`, one `applied
   index=...` per item, `ledger saved cursor=N hash=... mirror=ok env=...`, and
   `replay skipped cursor=N/N` on the next tick. Press `F1` and confirm the diag line
   contains `ledger=state=Ready cursor=N/N mirror=ok`.
2. **Relaunch replay:** quit the game completely, relaunch, load the same save.
   Expected: `ledger read ... mirror=ok`, `replay skipped cursor=N/N`, and zero
   `applied` lines; the cursor/hash must not change.
3. **Continuation:** send one item from the server console (`/send BBEETest <item name>`;
   the server console uses `/`, while a player's chat uses `!`). Exactly one
   `applied index=N` and one `ledger saved` (one `ManualSave`) must result.
4. **`U.SetClientData` clobber check:** after a ledger save, trigger a game write that
   uses the client custom-data mirror. The natural **Settings → Miscellaneous → plot
   drop after final** (`Settings_PlotDrop`) toggle is only shown after `finalBossPass`,
   so on a normal profile use the Debug-only F7 clobber probe instead
   (`Diagnostics/ClobberProbe=true`, `ClobberProbeKey=F7`; Release builds do not ship
   it, #122): it calls the real
   `U.SetClientData` path with `isPlotDropAfterFinal` and `ManualSave`. Quit and
   relaunch; the `bbee_ap` key and cursor/hash must survive, and the game's own keys
   must remain intact. A missing mirror blocks before items are applied instead of
   silently saving a ledger that can be dropped.
5. **Crash after save:** kill the process after `ledger saved`; relaunch must replay zero.
   **Crash before save:** the window is very short; if it cannot be hit, rely on the
   pure test and record it as not reproduced.
6. **Identity/hash/short stream:** a real room cannot normally produce these. The pure
   `ApItemApplyEngine` tests cover `BLOCK_AHEAD` and `BLOCK_HASH`; a runtime
   reproduction needs a diagnostics/synthetic stream injector (not shipped in this
   pass). Restarting a `--disable_save` room makes the server lose the sent items; if
   its starting stream is non-empty, expect `BLOCK_AHEAD`, otherwise the applier logs
   `WaitingForStream` (the slow-replay wait, not a block).
7. **Corrupt/unsupported ledger:** invalid JSON/schema 2 is covered by
   `ApLedgerReadResult` tests and the applier's blocking path; editing the save's
   customData is not a normal runtime step.
8. **Unknown item:** the world only sends ids present in `slot_data.item_ids`; the pure
   `ApItemApplyEngine` test covers the stop-at-exact-index rule. A real reproduction
   needs a modified room/fixture.
9. **Gap/Sync:** the pure stream tests cover gap/duplicate; the client request path is
   exercised only by a synthetic gap. A forced `Sync` sets the replay flag; the UI must
   not toast the replay.
10. **Log excerpts:** capture the relevant `LogOutput.log` lines for each completed check
    and update the results in this section/STATUS after the user confirms.

### Results — 2026-11-26

Room seed `98140285677669190941`, 3-pack DLC, `BBEETest`, three items pre-sent before
the new save.

| Check | Result |
|---|---|
| New save / full replay | `applied index=0..2` (EP, Repair Kit, Mind Upgrade), `ledger saved cursor=3 mirror=ok env=0` |
| Relaunch replay | `ledger read cursor=3`, `replay skipped 3/3`, zero applied |
| Queued continuation | index 3 applied exactly once; cursor 4 |
| Live continuation | index 4 applied exactly once; cursor 5; live item index 5 applied once; cursor 6 |
| Live item toast | `item toast queued` + `native toast queued 'Item: Filler: Exchange Points from Server'`; user confirmed visible |
| `U.SetClientData` clobber (F7 probe) | `clobber probe ok`; relaunch `ledger read cursor=5`, `replay skipped 5/5`, no adoption |
| Lobby overlay | `blocking=False ... reason=none`; chip visible; F1 opened |

Gap/duplicate, shorter stream, changed hash, corrupt ledger and unknown item were not
reproduced in-game; they remain covered by the pure tests. The old pre-fix live item
(index 4) produced no toast; the toast bridge now parses the inner result and logs the
native/fallback decision.

## Known limitations

* Adoption is implemented in [#90](90-ledger-adoption.md): a missing ledger rebuilds the
  desired state from the stream prefix, skips one-shot effects and performs one save. A
  present ledger with a mismatched identity/hash still blocks.
* The family handlers are no-ops in this pass; #75–#80 supply the game effects and
  the refresh hooks.
* No **tactic-limit** field exists: the game has no per-run owned/equipped tactics cap and
  `BlessSelectLimit` only locks offer cards ([Discovery 45](45-tactic-limit.md)); #166 is a
  no-go and adds no ledger field.
* `unmappedItems` stops the stream (issue #74 acceptance). A later mod version that
  learns the id resumes from the repair queue; the stream is never guessed past it.
* The sidecar mirror is not a cross-check that can repair a save; it only explains a
  rollback in support.
* The legacy `schema` field alias is accepted for schema-v1 objects, but a POC-era
  `fnv1a32` hash is not migratable and blocks; the throwaway `Poc/` ledger is not a
  production save.
* The exact POC A synthetic in-game injector is not shipped. The agreed substitute is
  the pure POC A simulation plus the real-save checklist above.
* **#75+ save ordering:** the game's async autosave can persist a game mutation between
  applying an item and a deferred ledger commit (`_isSaving`). One-shot effects must be
  consumed from the ledger and handlers must stay idempotent/desired-state; a later
  pass should not apply a batch unless the commit can complete in the same save window.
* A `Block` is intentionally sticky for the current save; a save reload or plugin
  restart is required to retry a genuinely blocked ledger.
* A brand-new save created before the first login cannot fill the ledger identity; if it
  is saved and reloaded, it is treated as an existing save without a ledger (adoption).
  Connect to the room before starting a new AP save.
