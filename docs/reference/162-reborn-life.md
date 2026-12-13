# Escape death item (#162; internal `Reborn`)

> Issue: [#162](https://github.com/Magelon-png/BBEeArchipelagoMod/issues/162).
> Discovery: [`43-reborn-life.md`](../discovery/43-reborn-life.md).

## Contract

| Field | Value |
|---|---|
| Name | **Escape death** (game UI; internal `Reborn`) |
| Key | `bbee_item_reborn_life` |
| Id | `6208001` |
| Category | `useful` |
| Copies | `3` (fixed, `mandatory`) |

Each received copy grants one extra Escape death at the **start of every individual Mind
Training session**, for the whole session, and is never consumed. The ledger keeps the
permanent received-copy count `rebornLives` (0..3).

## Grant

`js/bbee_reborn.js` wraps `BattleBreed.prototype.breedSelfPlayerLoad` once:

- **pre**: set `EAttrType.ExtraRebornMax = lives` on
  `BattleBreedRun.SilentInstance.enterData.dungeon.actorInfo.fesActor`, so
  `SyncAttr()`/`CreatePlayerSelf` create the player with the value and the HUD is correct
  on the first frame;
- **post**: `ActorAttrMgr.SetExtraRebornCount(lives)` as the probe-proven self-heal for a
  build where the active attr does not reach the native field.

Both steps **set**; neither adds. A new run builds a fresh fesActor (`ExtraRebornMax = 0`),
and the game's own room upload/restore keeps the value across rooms and a save+reload.
A copy received mid-run applies at the next room, never retroactively.

Scope: the seam exists only on `BattleBreed`, so Co-op/Team/Explore/Challenge/Boss
Rush/PvP and the lobby never reach it; a finished session and a non-`BattleBreed` class
are skipped. An AP Escape death consumes exactly like a native one, so it delays DeathLink the
same way (the first HP-zero revives and sends nothing).

## Files

- `docs/data/23-item_catalog.csv`, `worlds/bbee/data.py` (`REBORN_LIFE_ITEM`),
  `worlds/bbee/items.py` (fixed useful pool)
- `Items/ApItemKey.cs`, `Items/ApItemLedger.cs` (`rebornLives`, cap 3),
  `Items/ApItemApplier.cs`, `Items/ApRebornLifeItemHandler.cs`
- `js/bbee_reborn.js`, `Reborn/ApRebornBridge.cs`, `Reborn/ApRebornWatcher.cs`
- `Runtime/ApJsBridge.cs` (install), `Runtime/ApRuntimeHost.cs` (handler/watcher),
  `Runtime/ApDiagnostics.cs` (`reborn=`), F2 shared row
- `tests/BbEeArchipelagoMod.Tests/ItemKeyTests.cs`, `ItemLedgerTests.cs`,
  `ApProgressPolicyTests.cs`; `tools/js-tests/tests/reborn.test.js`

## Diagnostics

F1 `reborn=` reports `armed`, `patched`, `lives`, `calls`, `grants`, `rooms`, `fes`,
`player`, `errors`, `lastAction`. The Debug-only `BreedRebornProbe` keeps its own
`rebornProbe=` line. F2 shows `Escape death: copies/3 - N per Mind Training session`.

## Versioning

The display name was changed from `Reborn Life` to **Escape death** on 2026-12-13 (key and id unchanged) as part of the #179 terminology pass; `catalog_version` stays 5 under the unreleased 4.0.0. No
`slot_data` shape change; the id appears in the existing maps and the budget becomes
`T + F = 14N - 132 + E - regulator_copies`.
