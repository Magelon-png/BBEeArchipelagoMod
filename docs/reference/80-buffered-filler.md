# Buffered filler items (#80)

> Issue: [#80](https://github.com/Magelon-png/BBEeArchipelagoMod/issues/80).
> Status: **implemented; in-game pass complete** (2026-11-28). Lobby AP/Fragmented Mind,
> EP at the room start/tick, Repair Kit as +1 healing flask (room load, tick, queued
> release after a flask is used), mid-run AP/Frag buffering to the lobby, run-end
> persistence and reload/replay exactly-once are validated.
> Related: [`53-apworld-items.md`](53-apworld-items.md),
> [`74-item-ledger.md`](74-item-ledger.md), discovery
> [23 §7](../discovery/23-archipelago-items.md#7-filler-4-kinds).

## Filler catalog

All four are `filler`, never logic, and repeatable by weight.

| Key | AP id | AP name | Effect | Weight |
|---|---:|---|---|---:|
| `bbee_item_filler_ep` | `6205001` | `Filler: Exchange Points` | +200 Exchange Points (EP) at the next Breed room start (`EBreedDungeonResType.Coin = 5`) | 28 |
| `bbee_item_filler_heal` | `6205002` | `Filler: Repair Kit` | +1 usable Repair Kit (a run healing-flask charge) while the room player is created, only while the flask count is below its max | 27 |
| `bbee_item_filler_ap` | `6205003` | `Filler: AP` | +10000 AP, the game's Mind Upgrade currency (`EResourceType.Currency` id `1`), at the next safe lobby tick | 14 |
| `bbee_item_filler_frag` | `6205004` | `Filler: Fragmented Mind` | +2 Fragmented Mind, the Mind Crystal upgrade currency (`EResourceType.ConsciousCrystalFrag`), at the next safe lobby tick | 14 |

The four weights use the largest-remainder split, so the parts always sum to the actual
filler count. The amounts come from `Fillers/ApFillerPolicy.cs` (`ApFillerAmounts`) and are
pushed to the JS module in `filler.arm`; the JS never hardcodes a balance number.

## Ledger contract

The existing filler fields were extended; there is no second queue:

```json
"fillerBalances": { "ep": 3, "heal": 1, "ap": 2, "frag": 1 },
"bufferedFillers": [
  { "streamIndex": 9, "kind": "ep", "amount": 1, "state": "buffered" },
  { "streamIndex": 10, "kind": "ap", "amount": 1, "state": "buffered" },
  { "streamIndex": 11, "kind": "frag", "amount": 1, "state": "buffered" }
]
```

- `kind` is one of `ep`, `heal`, `ap`, `frag`.
- A receipt appends one buffered record; the balances are **derived** from the buffered
  records on every change and on load, so they cannot drift.
- `index: 0` replay only advances the cursor; it never re-buffers a historical receipt.
- The buffer is per save+slot, survives reconnect/reload, and is not cleared by a run end.

## Application boundaries

Nothing is applied from the socket callback. The C# ledger buffers and the Unity/JS pump
applies on the main thread.

| Kind | Where it is consumed |
|---|---|
| `ep` | A Breed run: immediately on the next safe main-thread tick (all pending receipts summed); also at the room-start postfix as a boundary fallback |
| `heal` | A Breed run: immediately on the next safe main-thread tick (refills a used flask; the HUD max is the current capacity); at the room-load prefix for receipts queued before the room, so the player is created with the kit |
| `ap` | First safe **lobby** main-thread tick (after login and after the run ends) |
| `frag` | First safe **lobby** main-thread tick (after login and after the run ends) |

EP and Repair Kit received **while a Breed run is active** are applied on the next
main-thread tick, without waiting for the next room. If the flasks are full, the Repair
Kit stays queued; it is consumed as soon as a flask is used (the next tick sees
`remain < max`). A kit queued before the run is still granted at the room-load prefix.

`ap` and `frag` are save-level currencies, not run-scoped resources. They do not need a
Breed run and are never lost when a run ends; a mid-run receipt stays queued until the
player is back in the lobby. A lobby tick is only safe when the lobby battle is live and
neither the preparation room nor a Breed run is active (no results/cutscene window).

## Implementation

- `js/bbee_filler.js` (new, `@version 3`), installed by `ApJsBridge` after
  `bbee_traps.js`. It registers the `filler` module, patches
  `BattleBreed.prototype.breedSelfPlayerLoad` (prefix) and
  `BattleBreed.prototype.breedStageInit` (postfix) once and exposes `arm`, `apply` and
  `state`.
  - `apply` (1 Hz from the watcher): while an individual Breed run is active, applies
    every pending EP through the run's own server model and one Repair Kit through the
    live player (refills a used flask; the HUD max is the current capacity). In
    the lobby it applies AP/Fragmented Mind through `ModelPlayer.AddResource` +
    `RC.UpdateChanges`. A queued Repair Kit is granted on the first tick after a flask is
    used. The returned `consumed` list is committed by the same poll, with the
    `FillerState` event as a backup.
  - `breedSelfPlayerLoad` prefix: for kits queued before the room, increments the
    **fesActor** `EAttrType.HealthFlaskCount` (or refills one used flask through
    `HealthFlaskUseCount`) on the client and server copies, so the native player load
    creates the room with the extra kit. The full per-room order is
    `refreshHeatStatus → commonInit → createUI → commonStageLoad → breedSelfPlayerLoad →
    breedStagePreInit → commonStageInit → breedStageInit`; the player is created **only** in
    `breedSelfPlayerLoad`
    ([Discovery 43 §2.1](../discovery/43-reborn-life.md#21-the-per-room-call-order)).
  - `breedStageInit` postfix: EP boundary fallback through
    `ModelBreedDungeon.Instance.addResource(Coin, …)`, syncing the client resource
    map/HUD the same way as the vanilla debug frame.
  - It never calls `Attr.SetHP`; a full flask count keeps the receipt queued.
  - The decision table is evaluated by C# (`FillerPolicy`) when the injected bridge is
    visible and by a local mirror when it is not (the #75/#79 environment limitation).
    The C# ledger removes only the stream indexes the JS reports as applied, so a
    duplicate/stale report is a no-op and a charge is never re-applied.
- `Fillers/ApFillerPolicy.cs` (pure): amounts plus the boundary decision table
  (`runTick` = EP + one repair kit while flasks are not full; `runLoad` = the pre-room
  repair kit; `stageInit` = EP fallback; `meta` = AP/frag only in the lobby),
  overflow-safe totals and unknown-kind dropping.
- `Fillers/ApFillerStateUpdate.cs` (pure): parses the consumed list reported by the JS.
- `Fillers/ApFillerItemHandler.cs`, `Fillers/ApFillerBridge.cs`,
  `Fillers/ApFillerWatcher.cs`: kind validation, module wrapper and the 1 Hz watcher.
  The F1 `fillers=…` row and the details-panel filler row show
  `EP n | Repair n | AP n | Frag n`.
- `Items/ApItemApplier.ApplyFillerState` removes the reported receipts and marks the
  ledger dirty for the normal `items.commit`/`ManualSave` boundary.
- The run end seam does not touch the filler buffer; active traps are still cleared by
  the trap module only.

## World and catalog changes

- `6205003`/`bbee_item_filler_ap` and `6205004`/`bbee_item_filler_frag` are in
  `docs/data/23-item_catalog.csv`; `worlds/bbee/data.py` is regenerated and
  `FILLER_ITEM_KEYS` contains all four keys.
- `get_filler_item_name` still returns Exchange Points (the first repeatable filler).
- `catalog_version` stays **1**: the addition is append-only, an older seed remains valid
  for the updated mod, and the only fault mode is an old mod stopping on the new filler
  id (which the ledger records safely). This is the owner's decision for #80; a future
  breaking catalog change still bumps the version.
- The item pool length still equals the location count; the four fillers are `filler`,
  never logic, and never a character token (`4001/4091/4092`).

## Acceptance

- Receive `Filler: AP` in the lobby: AP increases by 10000 at the next safe main-thread
  tick; the value survives reload/reconnect.
- Receive `Filler: Fragmented Mind` in the lobby: the fragment balance increases by two
  and can be spent on the 2/3-fragment crystal upgrades.
- Receive either mind currency mid-run: it stays buffered until the player is back in the
  lobby; it is not applied from the socket callback and is not lost at run end.
- Receive EP / Repair Kit in the lobby: they stay buffered until the next Breed room.
  EP is summed; one Repair Kit is added while the run's flask count is below max,
  otherwise it stays queued.
- Receive EP / Repair Kit **during a run**: EP is added on the next main-thread tick and
  the Repair Kit refills a used flask; a kit queued while
  the flasks are full is granted as soon as a flask is used.
- Reload/reconnect/index-0 replay: no duplicate AP, fragment, EP or repair charge.
- A full-flask run queues the Repair Kit instead of wasting it.
- A run end does not clear any pending filler.
- Filler is never applied in prep/results or after `run.dungeon.finished`.

## Out of scope

Other currencies, character tokens (`4001/4091/4092`) and the in-run shop economy.
