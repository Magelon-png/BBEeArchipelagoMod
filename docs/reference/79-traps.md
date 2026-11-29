# Traps (#79)

Implementation reference for the V1 trap items. The AP world sends three effect items;
the mod owns the game `buffId`s, the random pool, the duration budget and the safe
injection/removal lifecycle.

## 1. Scope

- Three AP item keys: `bbee_item_trap_short`, `bbee_item_trap_zone`,
  `bbee_item_trap_run`.
- One shared effect pool: the 15 level-1 entries of the game's individual Breed debuff
  pool (`BreedDungeonSanBuffPoolConf`, `poolId = 1`).
- Individual Breed only. Co-op/Team, Explore, PvP, the lobby, prep, shops/rests and the
  results screen never receive a trap mutation.
- No HP-zero, instant-kill or input-lock trap is in V1. Direct resource/stat effects are
  not part of the 15-entry pool.

## 2. Catalog (`Data/traps.json`)

Embedded default, overridable at
`BepInEx/config/BbEeArchipelagoMod/traps.json`. The world never sends a `buffId`.

```json
{
  "version": 1,
  "debuffPool": 1,
  "traps": [
    {
      "id": "mp_drought",
      "display": "MP Recovery Down",
      "severity": 1,
      "tiers": ["short", "zone", "run"],
      "message": "Trap: MP recovery is reduced {duration}.",
      "effects": [{ "kind": "san_debuff", "buffId": 8002 }]
    }
  ]
}
```

- `id` is unique; `display` is the fallback player-facing name.
- `severity` is 1..3. Short accepts all three; zone/run accept S1–S2.
- `tiers` is the duration eligibility list. `glass_frame` (S3) is short-only.
- `disabled: true` keeps an entry in the catalog for documentation/diagnostics but
  removes it from the random pool and expires it from an existing save. V1 disables
  `intermittent_butterflies` (8040): its spawned actors can keep a room's enemy count
  nonzero and soft-lock room completion (`AI357201_empty` in the game log).
- `{duration}` is replaced with `for 5 rooms`, `until the end of this zone` or
  `until the end of this run`.
- V1 accepts exactly one `san_debuff` effect. Invalid entries are skipped and logged;
  one bad local entry does not remove the rest of the catalog.
- `Traps/ApTrapCatalog.cs` is the pure parser; `ApTrapCatalogRuntime` reads the
  embedded/override file.

The JavaScript module additionally validates every entry against the live
`Xlsx.BreedDungeonSanBuffLevelConf` and the localization table:

- a level-1 row must exist (looked up through `conf.All`, so a miss never calls the
  table's error-logging `Get`);
- the row must have a `trigger`/`envTrigger` id;
- `TriggerName_<triggerId>` and `TriggerDesc_<triggerId>` must exist.

An entry without all three is skipped, so the game log never gets
`Trigger_<id>`/`Xlsx BreedDungeonSanBuffLevelConf` warnings from an AP trap.

## 3. Ledger state

`ModelClientCustomData.customData["bbee_ap"]` (the #74 ledger) owns:

- `pendingTraps`: one record per trap receipt, keyed by item-stream index;
- `activeTraps`: `{ trapId, buffId, tier, expiresAt, severity, streamIndex, display }`;
- `roomCounter`: monotonic room-finish counter;
- `trapRoomKey`: last counted `phaseIndex:stageIndex`, for idempotent duplicate
  `UpdateBuffInfo` calls.

`ExpiresAt` is interpreted by `tier`:

| Tier | `expiresAt` | Expiry |
|---|---|---|
| `short` | `roomCounter + 5` at application | the fifth later room finish |
| `zone` | the phase index at application | any later `breedStageInit` in a different phase |
| `run` | `0` | `runEnd` only |

`pendingTraps` survives saves and runs. A trap received outside a run stays queued and
applies at the first valid room boundary of the next run. Historical traps are never
re-queued from the `index: 0` replay: #74 only enqueues items after the saved cursor.

## 4. Lifecycle

### Room finish

`js/bbee_traps.js` wraps `ModelBreedDungeon.prototype.UpdateBuffInfo` post-original,
which is before `BuildFinishRes`:

1. count the room once per `(phaseIndex, stageIndex)`;
2. expire short traps whose room budget is spent and zone traps whose phase changed;
3. apply every pending receipt in stream order (multiple traps can be injected in the
   same room finish; there is no active-count or severity cap);
4. remove expired AP-owned rows by `buffId` and add the selected row;
5. mirror the model `sanDebuffsRound` array into the run copy when the objects differ;
6. commit the new active list and consumed stream indexes to the ledger.

The room-clear HUD therefore shows the new debuff, and the next room's native
`applySanBuffs()` activates it.

### Stage init

`BattleBreed.prototype.breedStageInit` is wrapped as prefix + postfix:

- prefix: expire a zone trap before the native `applySanBuffs()`, so it cannot leak one
  room into the next zone;
- postfix: emit the `TrapApplied` events (`applied`/`expired`) that drive the native
  toast, the UI log and the F1 trap list.

Direct stat/resource effects would apply in the postfix; V1's 15-entry pool has none, so
the HUD double refresh is not needed.

### Run end

`ModelBreedDungeon.prototype.clear` and the static `BattleBreedRun.Quit` are wrapped to
send a `runEnd` decision: active traps and the room counter are cleared, pending traps
survive. The game's own `clear()` already resets `buffInfo`.

## 5. Safety rules

- Gate: `BattleClassName === "BattleBreed"`, a live `BattleBreedRun.SilentInstance`,
  `dungeon.finished == false` and an actual room finish.
- There is **no active-count or severity cap**. Every pending receipt may be applied in
  the same room finish, in stream order, up to the number of distinct usable `buffId`s.
- Duplicate `buffId`: the effect is **rerolled** to a fresh usable debuff. A second
  `BuffRound` is never inserted, which avoids the level-2
  `BreedDungeonSanBuffLevelConf` lookup a duplicate row causes. If every usable debuff is
  already active (or excluded by a foreign model row), the receipt stays queued; it is
  not merged and it is not lost.
- A model debuff that is not AP-owned (`foreignBuffIds`) is never selected, adopted or
  removed.
- The game can remove a curse early: the zone-clear/rest-room `RemoveSanDebuff` device
  removes one `sanDebuffsRound` row, and a rest/shop can do the same. When an active AP
  trap's `buffId` is missing from the model, the module treats it as game-removed and
  clears it from `activeTraps`. This is normal game behaviour,
  not a trap expiry bug.
- Removal is by `buffId`, not object identity; the model `sanDebuffsRound` is the
  authoritative list and is assigned to the run copy instead of copied.
- Pending receipts that cannot be applied yet stay queued; they are retried next room.

## 6. C#/JS split

- `js/bbee_traps.js` is the only code that mutates the game model.
- `Traps/ApTrapPolicy.cs` is the pure decision table and the preferred path when the
  injected `ApJsBridgeResult` is visible (`TrapPolicy`).
- The module keeps a local mirror of the same rules and falls back to it when the
  injected bridge is unreachable (the #75 environment finding). The result is committed
  through `TrapCommit` when visible, or through a `TrapState` event drained on the main
  thread.
- `Items/ApItemApplier.ApplyTrapState` replaces active traps, removes only consumed
  pending indexes and marks the ledger dirty; the normal `items.commit` / `ManualSave`
  boundary saves it.
- `Traps/ApTrapsWatcher.cs` pushes the catalog and ledger state at 1 Hz; its signature
  only changes when the plan changes.
- `Traps/ApTrapItemHandler.cs` validates the tier; #74 advances the cursor.

## 7. Diagnostics

F1 row `traps=…` reports:

- `armed`, `patched`, patch parts, catalog/valid/invalid counts;
- `pending`, `active`, `roomCounter`, `runPhase`;
- active/pending buff ids, `applied`, `extended`, `expired`, `skipped`;
- `commitPending`, `errors`, `lastAction`, `lastError`.

Game log lines are `[AP:Traps]` (catalog, arm, decision errors) and the standard
`[AP:Items]` ledger commit lines.

Debug-only recovery (#122): `Diagnostics/RoomFinishProbe` (default off, key `F6`) calls the
vanilla `BattleBreedRun.FinishStage()` for the current individual Breed room through
`zones.finishRoom`. Use it only to recover a room left stuck by an unsafe effect or a game
bug; it follows the normal rewards/phase path and is not part of the trap feature. Neither
the entry nor the hotkey exists in a Release build.

## 8. Tests

`tests/BbEeArchipelagoMod.Tests/ApTrapPolicyTests.cs` covers:

- the 15-entry catalog and invalid-entry skipping;
- short application and five-room expiry;
- zone expiry at the phase boundary (no leak);
- run persistence across phases and `runEnd` clearing;
- zone/run S3 exclusion;
- multiple same-room application without an active/severity cap, duplicate reroll and the
  all-debuffs-active safeguard;
- foreign model debuffs, finished runs and non-Breed modes;
- empty enabled plan signatures and the `TrapState` delta parser.

The JavaScript module passes `node --check` (node:22 Docker). The in-game pass is the
runtime acceptance (room-clear HUD, five-room expiry, zone change, reconnect replay).
