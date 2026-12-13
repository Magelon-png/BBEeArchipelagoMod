# Progressive Tactic Rarity item (#163)

> Issue: [#163](https://github.com/Magelon-png/BBEeArchipelagoMod/issues/163).
> Discovery: [`44-tactic-rarity.md`](../discovery/44-tactic-rarity.md).

## Contract

| Field | Value |
|---|---|
| Name | **Tactic Rarity** |
| Key | `bbee_item_tactic_rarity` |
| Id | `6208002` |
| Category | `useful` |
| Copies | `3` (fixed, `mandatory`) |

Each copy raises the guaranteed tactic rarity floor by one tier:
`floor = min(4, copies + 1)`. 0 copies is inert (every offer already satisfies quality 1);
3 copies guarantee quality 4. The ledger keeps `tacticRarity` (0..3). The formula lives once
in `Tactics/ApTacticRarity.cs` (`ApTacticRarity.Floor`): the ledger property, the F2 row and
the parity-pinned JS mirror (`MAX_FLOOR`, the copies clamp) all delegate to it.

**Owner decision (2026-12-07): every selectable card is raised to the floor.** The
remaining native distribution is untouched.

## Seam

`js/bbee_tactic_rarity.js` postfix-wraps
`ModelBreedDungeon.prototype.BuildDungeonBlessReward`, the single final assignment of the
built, sorted, locked `PreferedBless` offer. The local JS server model is the authority
(the server validates only the index and the lock type, then applies
`rewards[index].skill` verbatim); a client-side raise would desync `blessSelect`.

`raiseOffer`:

- skips a non-`BattleBreed` class, a non-`PreferedBless` offer, an empty offer and the
  `floor <= 1` inert case;
- considers every card with `skill.id > 0` and `lockType === None`;
- raises each selectable card below the floor and preserves the invariant
  `quality - oldQuality` (so the `QualityPoint` refund/payment is exactly vanilla and the
  card does not render a phantom upgrade arrow);
- never creates/reorders/removes a card and never changes a lock.

The wrapper never grants a tactic, never writes `blessSelect`, never changes the
collection count and never fires a Tactics threshold check. A reroll builds a fresh array
and is evaluated once; a re-rendered or restored offer is already at the floor.

## Files

- `docs/data/23-item_catalog.csv`, `worlds/bbee/data.py` (`TACTIC_RARITY_ITEM`),
  `worlds/bbee/items.py`
- `Items/ApItemKey.cs`, `Items/ApItemLedger.cs` (`tacticRarity`,
  `TacticRarityFloor`), `Items/ApItemApplier.cs`, `Items/ApTacticRarityItemHandler.cs`
- `js/bbee_tactic_rarity.js`, `Tactics/ApTacticRarityBridge.cs`,
  `Tactics/ApTacticRarityWatcher.cs`
- `Runtime/ApJsBridge.cs`, `Runtime/ApRuntimeHost.cs`, `Runtime/ApDiagnostics.cs`
  (`tacticRarity=`), F2 shared row
- `tests/BbEeArchipelagoMod.Tests/ItemKeyTests.cs`, `ItemLedgerTests.cs`,
  `ApProgressPolicyTests.cs`; `tools/js-tests/tests/tactic_rarity.test.js`

## Diagnostics

F1 `tacticRarity=` reports `floor`, `copies/3`, `offers`, `raisedOffers`, `raisedCards`,
the skip buckets (`already`, `noSelectable`, `notBreed`, `noOffer`, `wrongType`, `inert`),
`last` (before/after qualities and the last id), `errors` and `lastAction`. F2 shows
`Tactic Rarity: copies/3 - Guaranteed <tier> tactics`, where the tier is the game's card
badge colour for the floor: quality 1 **white**, 2 **blue**, 3 **purple**, 4 **gold**.

## Versioning

One new catalog row → `catalog_version` 5 (folded into the unreleased 4.0.0). No
`slot_data` shape change.
