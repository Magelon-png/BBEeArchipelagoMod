# Filler items (#80 / #165)

> Issues: [#80](https://github.com/Magelon-png/BBEeArchipelagoMod/issues/80) (buffered
> fillers) and [#165](https://github.com/Magelon-png/BBEeArchipelagoMod/issues/165)
> (permanent EP / Repair Kit session grant).
> Related: [`53-apworld-items.md`](53-apworld-items.md),
> [`74-item-ledger.md`](74-item-ledger.md), discovery
> [23 §7](../discovery/23-archipelago-items.md#7-filler-4-kinds).

Status: **implemented**. #80 buffered the four filler kinds at safe game boundaries.
#165 made **EP and Repair Kit permanent received counts**: every individual Mind
Training session starts with the whole received amount again. AP and Fragmented Mind
keep their one-shot lobby behaviour.

## Filler catalog

All four are `filler`, never logic, and repeatable by weight.

| Key | AP id | AP name | Weight | Effect |
|---|---|---:|---:|---|
| `bbee_item_filler_ep` | `6205001` | `Filler: Exchange Points` | 28 | Permanent received count. Every individual session starts with `EP copies × 200` Exchange Points (`EBreedDungeonResType.Coin = 5`). Never consumed. |
| `bbee_item_filler_heal` | `6205002` | `Filler: Repair Kit` | 27 | Permanent received count. Every individual session starts with `min(heal copies, native flask maximum)` usable Repair Kit charges (`EAttrType.ExtraHealthFlaskCount`). Never consumed. |
| `bbee_item_filler_ap` | `6205003` | `Filler: AP` | 14 | +10000 AP (Mind Upgrade currency) at the next safe lobby tick. One-shot. |
| `bbee_item_filler_frag` | `6205004` | `Filler: Fragmented Mind` | 14 | +2 Fragmented Mind (Mind Crystal upgrade currency) at the next safe lobby tick. One-shot. |

The four weights use the largest-remainder split, so the parts always sum to the actual
filler count. The amounts come from `Fillers/ApFillerPolicy.cs` (`ApFillerAmounts`) and
are pushed to the JS module in `filler.arm`; the JS never hardcodes a balance number.

## Ledger contract

The schema-1 ledger was extended additively; there is no second queue:

```json
"fillerReceived": { "ep": 3, "heal": 1 },
"fillerReceivedMigrated": true,
"bufferedFillers": [
  { "streamIndex": 10, "kind": "ap", "amount": 1, "state": "buffered" },
  { "streamIndex": 11, "kind": "frag", "amount": 1, "state": "buffered" }
]
```

- `fillerReceived` is the number of EP and Repair Kit copies **ever received** for this
  save+slot. It is never decremented by a session, a run end or a replay.
- `bufferedFillers` holds only the one-shot AP/Fragmented Mind receipts.
- A new save starts at `0/0` and `fillerReceivedMigrated: true`.
- A pre-#165 ledger has no `fillerReceived`. On load the pending EP/Repair receipts become
  the initial counts (the offline lower bound) and `fillerReceivedMigrated` stays false.
  On the first connected load the applier counts every EP/Repair item in the applied
  stream prefix, raises the counts to that value and sets the flag. If the client stays
  offline, the counts remain the pending balance until a later connected load.
- `index: 0` replay advances no cursor item; adoption rebuilds the counts from its own
  stream prefix. A copied/adopted save never inherits another save's history.
- A permanent filler received **during** a session increments the permanent count but is
  not granted until the next session.

## Application boundaries

Nothing is applied from the socket callback. The C# ledger buffers and the Unity/JS pump
applies on the main thread.

| Kind | Where it is applied |
|---|---|
| `ep` / `heal` | Once at the first room of a **new** individual Mind Training session (`breedSelfPlayerLoad` prefix; a stage-init/tick retry covers a late model). A restored session is skipped because its persisted run state already contains the grant. |
| `ap` | First safe **lobby** main-thread tick (after login and after the run ends). |
| `frag` | First safe **lobby** main-thread tick. |

EP is added through the run's server model (`ModelBreedDungeon.addResource(Coin, …)`) and
the client resource map/HUD is synced the same way as the vanilla debug frame. Repair
Kits are added to the run fesActor `EAttrType.ExtraHealthFlaskCount` before the player is
created; a live retry also updates the player attr. The cap is the native
`EAttrType.HealthFlaskCountMax`; extra copies beyond it have no effect that session and
are not carried over inside the session. The module never calls `Attr.SetHP`.

The session grant is frozen when the run starts: a receipt received after the first room
does not change the amount for that session. A run end does not clear the permanent
counts, so the next session grants the same amount (plus any newer receipt).

## Implementation

- `js/bbee_filler.js` (`@version 5`), installed by `ApJsBridge` after `bbee_traps.js`.
  It registers the `filler` module, wraps `BattleBreedRun.SetStartData` /
  `NotifyServerForRestore` for the session identity, and patches
  `BattleBreed.prototype.breedSelfPlayerLoad` (prefix) and
  `BattleBreed.prototype.breedStageInit` (postfix).
  - `arm` receives the permanent received counts, the per-item amounts and the pending
    AP/Fragmented Mind receipts.
  - `apply` (1 Hz) applies the lobby AP/Fragmented Mind receipts and retries a session
    grant that could not run at the first room.
  - The session grant uses `FillerPolicy` when the injected bridge is visible; the local
    mirror is the fallback (the #75/#79 environment limitation).
- `Fillers/ApFillerPolicy.cs` (pure): amounts, the `runStart`/`meta` decision table, and
  `CountReceivedInPrefix` for the pre-#165 stream migration.
- `Fillers/ApFillerItemHandler.cs`: validates the kind; the ledger owns the count/queue.
- `Fillers/ApFillerStateUpdate.cs`: parses the AP/Fragmented Mind consumed list.
- `Fillers/ApFillerBridge.cs`, `Fillers/ApFillerWatcher.cs`: module wrapper and the 1 Hz
  watcher.
- `Items/ApItemLedger.cs`: `fillerReceived`, `fillerReceivedMigrated`,
  `SetFillerReceivedFromStream`, the pending migration and the derived balances.
- `Items/ApItemApplier.cs`: the one-time stream-prefix migration after the cursor/hash
  validation; permanent counts are not touched by `ApplyFillerState`.
- `Adoption/ApAdoptionPolicy.cs`: rebuilds the permanent counts from the adopted prefix
  and still skips the one-shot AP/Fragmented Mind receipts.
- `Items/ApUnmappedRepairPolicy.cs`: a permanent filler found later is desired state and
  can be applied on an adopted ledger; trap and AP/Fragmented Mind receipts stay pruned.

## Diagnostics and UI

F1 `fillers=` reports `received=epN/healN`, `session=epN/healN granted=… restored=…` and
the last grant/action, alongside the existing battle/flask/pending fields. The details
panel filler row reads `Exchange Points received: … | Repair Kits received: … |
AP pending: … | Fragmented Mind pending: …`. The ledger `Describe()` adds
`fillerReceivedMigrated=…`.

## Acceptance

- Every individual Mind Training session starts with `epCount × 200` EP and
  `min(healCount, native flask maximum)` Repair Kits.
- The grant happens once per session and is not consumed by the run.
- A mid-session receipt is counted for the next session only.
- Reload, reconnect, run end and `index: 0` replay never double-grant or lose a copy; a
  restored session is skipped.
- AP and Fragmented Mind behavior is unchanged.
- Co-op/Team/Explore and the lobby are untouched.
- A pre-feature save recovers the received counts from the item stream when connected;
  the offline lower bound and limitation are documented above.
- F1/F2 show the received counts and the session grant.

## Versioning

No item, id, catalog or `slot_data` shape change. This is client-only behaviour and is
folded into the unreleased **4.0.0** release (no additional catalog/schema bump).

## Out of scope

Other currencies, character tokens (`4001/4091/4092`), the in-run shop economy, and any
change to AP/Fragmented Mind.
