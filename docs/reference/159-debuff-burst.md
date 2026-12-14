# Debuff burst trap (#159)

> Issue: [#159](https://github.com/Magelon-png/BBEeArchipelagoMod/issues/159).
> Discovery: [`13-traps.md`](../discovery/13-traps.md); trap lifecycle:
> [`79-traps.md`](79-traps.md).

## Contract

`Trap: Zone Curse` (`6204002`, `bbee_item_trap_zone`) is **retired**: it is added to
`RETIRED_ITEM_IDS` / `RETIRED_ITEM_KEYS` and never reused. It is replaced by:

| Field | Value |
|---|---|
| Name | **Trap: Debuff Burst** |
| Key | `bbee_item_trap_burst` |
| Id | `6204004` |
| Category | `trap` |
| Copies | `20` |

The trap family stays 61 copies (27 short / 20 burst / 14 run), so the item definition
count is unchanged by this swap. The catalog is 244 definitions after #162/#163.

## Behaviour

- A burst receipt picks a uniformly random count `N` in 1..5 and then `N` **distinct**
  eligible pool-1 debuffs. All of them are added at the same room-finish boundary with
  `expiresAt = roomCounter + 5`, like `short`.
- A `buffId` already active in the model or in `foreignBuffIds` is never selected. If
  fewer than `N` fresh debuffs exist, the available count is applied and the receipt is
  consumed; if zero exist, the receipt stays queued and retries next room.
- Severity 1–3 is accepted, including `glass_frame` (S3).
- One aggregated `applied` notice per receipt (`Trap: Debuff Burst`, `rooms = 5`,
  `count = N`); each debuff row keeps its display name and `buffId` in the F1
  `traps=` active list. F1 adds `lastBurst=<n>`.
- Co-op/Team, Explore, PvP, the lobby, prep and the results screen stay excluded by the
  same gate as the other trap tiers.

## Legacy saves

`zone` remains a parseable tier and keeps its phase-boundary expiry for a pre-4.0.0
ledger row. No new catalog item generates it; the retiree id/key are never reused.

## Files

- `docs/data/23-item_catalog.csv`, `worlds/bbee/data.py` (`TRAP_ITEM_KEYS`,
  `RETIRED_ITEM_IDS`, `RETIRED_ITEM_KEYS`), `tools/seed_simulation/bbee_world/data.py`
- `Items/ApItemKey.cs`, `Traps/ApTrapCatalog.cs` (`Burst` tier), `Traps/ApTrapPolicy.cs`
  (`PickDistinct`, `BurstNotice`), `Traps/ApTrapItemHandler.cs`
- `js/bbee_traps.js` (v3 local mirror), `Traps/ApTrapsBridge.cs` (`lastBurstCount`)
- `Data/traps.json` (`burst` on all 15 entries; `zone` kept for legacy)
- `tests/BbEeArchipelagoMod.Tests/ApTrapPolicyTests.cs`,
  `tools/js-tests/tests/traps_burst.test.js`

## Versioning

Catalog data changed → `catalog_version` 5 (folded into the unreleased 4.0.0), no
`schema_version` change. Fixtures and the reference tables are regenerated.
