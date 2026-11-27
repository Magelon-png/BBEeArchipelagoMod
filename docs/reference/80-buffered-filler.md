# Buffered filler items (#80)

> Issue: [#80](https://github.com/Magelon-png/BBEeArchipelagoMod/issues/80).
> Status: **planned**. The current `dev` world still ships the two base fillers
> (`Exchange Points`, `Repair Kit`); this document is the target contract for the
> #80 implementation, which adds the two mind-progression currencies.
> Related: [`53-apworld-items.md`](53-apworld-items.md),
> [`74-item-ledger.md`](74-item-ledger.md), discovery
> [23 §7](../discovery/23-archipelago-items.md#7-filler-4-kinds).

## Filler catalog

All four are `filler`, never logic, and repeatable by weight.

| Key | AP id | AP name | Effect | Weight |
|---|---:|---|---|---:|
| `bbee_item_filler_ep` | `6205001` | `Filler: Exchange Points` | +100 Exchange Points (EP) at the next safe boundary (`EBreedDungeonResType.Coin = 5`) | 28 |
| `bbee_item_filler_heal` | `6205002` | `Filler: Repair Kit` | Restore 50% max HP at the next room start when HP is below max | 27 |
| `bbee_item_filler_ap` | `6205003` | `Filler: AP` | +100 AP, the game's Mind Upgrade currency (`EResourceType.Currency` id `1`) | 14 |
| `bbee_item_filler_frag` | `6205004` | `Filler: Fragmented Mind` | +1 Fragmented Mind, the Mind Crystal upgrade currency (`EResourceType.ConsciousCrystalFrag`) | 14 |

The AP amount and the four weights are V1 defaults; tune them against the live
`ConsciousLevelConf.cost` curve and the 55-copy filler budget. The world uses a
largest-remainder split over the weights, so the parts always sum to the actual filler
count.

## Ledger contract

Extend the existing filler fields, do not add a second queue:

```json
"fillerBalances": { "ep": 3, "heal": 1, "ap": 2, "frag": 1 },
"bufferedFillers": [
  { "streamIndex": 9, "kind": "ep", "amount": 1, "state": "buffered" },
  { "streamIndex": 10, "kind": "ap", "amount": 1, "state": "buffered" },
  { "streamIndex": 11, "kind": "frag", "amount": 1, "state": "buffered" }
]
```

- `kind` is one of `ep`, `heal`, `ap`, `frag`.
- A receipt appends one buffered record and increments exactly one balance.
- `index: 0` replay only advances the cursor; it never re-buffers a historical receipt.
- The buffer is per save+slot, survives reconnect/reload, and is not cleared by a run end.

## Application boundaries

Never apply from the socket callback. The C# ledger buffers and the Unity/JS pump
applies on the main thread.

| Kind | Where it is consumed |
|---|---|
| `ep` | First room boundary of the next Breed run |
| `heal` | Room start only when HP is below max; if HP is full it stays queued |
| `ap` | First safe meta boundary: lobby/login, run end, or the next room start if received mid-run |
| `frag` | First safe meta boundary: lobby/login, run end, or the next room start if received mid-run |

`ap` and `frag` are save-level currencies, not run-scoped resources. They do not need a
Breed run to be consumed, and they must not be lost when a run ends or a room changes.
A lobby/login consumption is applied at the normal main-thread save tick; a mid-run
receipt stays queued until the run ends or the next room start, whichever is safe first.

Apply `ap` with the game's `Currency` resource id `1` and `frag` with
`EResourceType.ConsciousCrystalFrag`. Log every consumed charge and keep the remaining
queue in F1.

## World and catalog changes

- Add `6205003`/`bbee_item_filler_ap` and `6205004`/`bbee_item_filler_frag` to
  `docs/data/23-item_catalog.csv` and regenerate `worlds/bbee/data.py`.
- Extend `FILLER_ITEM_KEYS` to all four keys; keep `get_filler_item_name` returning
  Exchange Points (the first repeatable filler).
- Update the filler split tests, the `slot_data` fixtures and the catalog/budget tests.
- Do not add a fifth filler family or use `4001/4091/4092` character tokens.

## Acceptance

- Receive `Filler: AP` in the lobby: AP increases by the configured amount at the next
  safe main-thread tick; the value survives reload/reconnect.
- Receive `Filler: Fragmented Mind` in the lobby: the fragment balance increases by one
  and can be spent on the 2/3-fragment crystal upgrades.
- Receive either mind currency mid-run: it stays buffered until the run ends or the next
  room start; it is not applied from the socket callback and is not lost at run end.
- Receive `Filler: Exchange Points` / `Repair Kit`: the existing buffering and boundary
  rules remain unchanged.
- Reconnect/reload/index-0 replay: no duplicate AP, fragment, EP or repair charge.
- The four fillers are `filler`, never logic; the item pool length still equals the
  location count; the default weights split the filler budget without a remainder.
- A filler receipt never grants a character token or a crystal directly.

## Out of scope

Other currencies, character tokens (`4001/4091/4092`) and the in-run shop economy.
