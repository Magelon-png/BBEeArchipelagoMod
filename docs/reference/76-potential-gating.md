# Potential line gating (issue #76)

> Issue: [#76](https://github.com/Magelon-png/BBEeArchipelagoMod/issues/76).
> Discoveries: [`../discovery/11-potential-selection.md`](../discovery/11-potential-selection.md)
> §3–§7, §12; [`../discovery/23-archipelago-items.md`](../discovery/23-archipelago-items.md) §4.
> Follow-up mode: [`../discovery/39-potential-handling.md`](../discovery/39-potential-handling.md)
> (the planned `potential_handling: auto_grant`).
> Dependencies: #74 (ledger/handlers), #70 (JS runtime), #73 (`slot_data` maps), #77 (the
> same C#-ledger/JS-mutation split for mind crystals).

A character can only be offered a potential whose normal `(actorId, orderId)` line has
been received as an Archipelago item. The line item does **not** grant a potential: it
makes the line’s rows eligible for future Breed offers, in the current and later runs.
The vanilla `preLabels` order inside a line is preserved.

## Files

| File | Responsibility |
|---|---|
| `Potential/ApPotentialCatalog.cs` | The frozen 171 normal `(actorId, orderId)` pairs from `docs/data/23-potential_items.csv`. Pure; unit-tested. |
| `Potential/ApPotentialPolicy.cs` | Pure plan signature (`lines:…` / `disabled`). An empty enabled set is a real plan and must still arm the JS module. Unit-tested. |
| `Potential/ApPotentialItemHandler.cs` | `Potential` family handler. Validates the pair against the catalog and lets #74 advance the ledger; no game mutation and no save write. |
| `Potential/ApPotentialBridge.cs` | C# wrapper for `potential.arm`, `potential.state` and the read-only `potential.history` (`apply` is a JS alias used by the module API). |
| `Potential/ApPotentialWatcher.cs` | 1 Hz scheduler: pushes the ledger-owned line set into the JS module and caches the last snapshot for F1. |
| `js/bbee_potential.js` | The game override: temporary `ActorPotentialPool` swap, damage-filler gate, cross-line `preLabels` closure, Breed-only scoping, diagnostics and the read-only `history` read (#131). |
| `Items/ApItemApplier.cs` | `PotentialLines` exposes the ledger-owned desired-state set. |

The #74 ledger owns the set. A duplicate line item is a ledger no-op and still advances
the cursor. No line is adopted from a save’s `potentialSelectList` history: the history is
not AP ownership.

## Save history (#131)

`potential.history` is a **read-only** entry point added for the progress screen
([`131-progress-screen.md`](131-progress-screen.md)). It reads
`dungeonInfo.record.potentialSelectList` (DB mirror fallback), maps each stored
`BaseActorPotentialConf` row id to its `orderId` array and returns
`{ ok, source, actors: [{ actorId, orders }] }`. The list stores row ids, not order ids,
which is why the expansion happens in JavaScript.

It installs no wrapper, never writes the save and never sends a packet, and returns
`ok=false` while the player model or the potential table is unavailable. C# reads it at
1 Hz only while the progress screen is open. The screen uses it **only** to flag a
history line that the slot never received; received-but-not-taken is the normal state.

## Why the mutation is JavaScript and the set is C#

`OrderPotentialRandomGenerator.RandomAllOrderPotential` and `fillDamagePotential` are
server-model game methods, so the offer filter can only be JS. The ledger, item family,
idempotence and `slot_data` validation already live in C# and are unit-tested. The watcher
pushes the set; the JS module only reads it. This mirrors the #77 split and keeps the
potential gate out of the save: no game-save write is required.

## The filter

`js/bbee_potential.js` installs three patches:

1. `OrderPotentialRandomGenerator.prototype.RandomAllOrderPotential`:
   * only filters when `armed` **and** a `ModelBreedDungeon` call is on the stack;
   * swaps `XlsxUtils.ActorPotentialPool[actorId]` with the rows whose `orderId` includes
     an unlocked line;
   * calls the vanilla sampler so the preferred/fallback/`preLabels` logic survives;
   * restores the original pool in `finally`, even if the sampler throws.
2. `OrderPotentialRandomGenerator.prototype.fillDamagePotential`:
   * the order-99 damage row is only allowed when its own line is unlocked. Order 99 is
     not in the V1 item set, so the vanilla filler never leaks in an AP run.
3. `ModelBreedDungeon.prototype.CanPotentialRandom` and `refreshPotentialReward`:
   * they set a scope flag around the call. Dead Cell, Explore and PvP create their own
     `OrderPotentialRandomGenerator` or belong to another model, so their pools stay
     vanilla. As a fallback (the model can load after the first arm), the filter also
     accepts a live individual/co-op/team Breed run from the runtime gate snapshot.

An empty unlocked set makes the sampler return `[]`. The vanilla `CanPotentialRandom` /
`refreshPotentialReward === false` path then prevents a Skill room/device and the window
is never built with zero rewards. No layout or UI patch is needed.

## Cross-line `preLabels`

`preLabels` is the vanilla in-run prerequisite sequence. Two edge cases are handled in the
mod:

* **Cross-line prerequisites:** arming a line transitively adds the lines of every
  `preLabels` potential referenced by its rows. The prerequisite row still has to be
  taken in-run (vanilla order), but the line is no longer dead. This follows the #76
  deliverable and discovery 23 §4.3.
* **Non-potential labels and cross-actor labels:** six rows reference combo/other labels
  (discovery 11 §3.3), and a potential can only reference another potential of the same
  actor in a run. These labels are removed from the effective `preLabels` predicate so the
  row remains reachable.

The closure is recomputed when the game tables load; the `Gen/Xlsx` table namespace and
the `XlsxUtils` order/pool maps can still be empty during the first arm (the #77 runtime
finding). The module keeps the raw set and retries from the 1 Hz snapshot until both are
ready; before that it fails closed (no offers) rather than leaking the vanilla pool. The
label lookup is built from `BaseActorPotentialConf.All` instead of calling `Get()` on
every label, because `Get` logs a game error for the six non-potential `preLabels`.

## Decisions

| Case | V1 decision |
|---|---|
| Order-99 “Potential Unleashed” | Gated by the same line predicate. The 17 damage rows are **not** items in the V1 world, so the vanilla filler does not appear. This supersedes the earlier “unconditional filler” note in discovery 23 §4.5 and follows issue #76’s acceptance (“a run with no unlocked line generates no potential card”). |
| ICEY `6531` / The Prisoner `6831` `init` rows | **Not gated.** They are the characters’ starting loadout (character identity), not offers. They do not put a card in the window and do not bypass the line filter. |
| Collection/detail UI | Left untouched for V1; the full tree remains browsable (accepted information leak). |
| `potentialSelectList` history | Never read as AP ownership and never re-enables a locked row. `UpdatePotentialRecord` and its task/quest side effects are untouched. |
| Other modes | Dead Cell / Explore / PvP / ICEY keep vanilla pools because the filter is scoped to `ModelBreedDungeon`. Co-op/team Breed uses the same model and therefore inherits the filter. |
| Line granularity | One item per normal `(actorId, orderId)` line. Hazama orders 2 and 3 are two items even though they share row `6606`. |

## Diagnostics

F1/startup prints `potential=…`:

* `armed`, `patched`, `patchParts` (`generator`, `damage`, `breed`);
* `lines=raw:N/effective:M`, `closureExtra` (prerequisite lines added by the closure);
* `tables=conf:/orders:/pool:`;
* the last `actor`, `offer=[potentialIds]`, `orders=[orderIds]`, `filtered` count,
  `damage` id, `leaked`, cumulative `damageBlocks`, `offers`, `empty` and errors;
* `calls=breed:N/generator:M` and `lastCall=<actor>/filtered:<bool>`, which show whether
  the Breed wrappers and the sampler wrapper were invoked and whether the filter was
  active (`generator` calls without `breed` calls mean the offer came from another mode
  or from a save generated before arming);
* `lastAction`/`lastError`.

The JS module also logs each changed offer:
`offer actor=… context=canRandom|refresh pool=28->4 offers=[…] orders=[…] damage=… leaked=false`.

## Acceptance checklist

- No unlocked line: `potential=armed=True` with `lines=raw:0/effective:0` (the empty set
  is still pushed), `CanPotentialRandom` is false, no potential card and no Skill
  room/device. A direct (non-Breed) generator call is untouched.
- One line (for example Noel Dash, order 19): the first offer contains only rows from
  that line, 1–3 cards, and the damage filler is absent.
- A forced Noel offer `[5521,5522,5523]` still renders three Dash cards (the POC shape is
  unchanged; the filter only narrows the pool).
- Refresh/shop/rest-room offers use the same filter because they reach the same
  `ModelBreedDungeon.refreshPotentialReward`.
- A direct `BreedDungeonGetReward` index cannot select a locked row because the server
  list only contains unlocked rows.
- A cross-line row is offerable after its prerequisite line is unlocked and its
  prerequisite potential is owned; a non-potential label does not dead-lock its row.
- ICEY/Prisoner keeps the `init` row at run start.
- An existing save’s `potentialSelectList` does not re-enable locked rows.
- Duplicate line items do not change the set.
- Dead Cell / Explore / PvP pools are vanilla.

## Verification

- `dotnet test` **205 passed, 0 failed** (9 new catalog/policy/handler cases).
- Debug/Release builds: 0 warnings / 0 errors.
- `node --check js/bbee_potential.js`: OK.
- A Node mock harness covered: zero lines (no room/offer, damage blocked in Breed but not
  on direct calls), one line (only that line, no damage leak), cross-line closure,
  non-potential `preLabels`, a hypothetical order-99 line, duplicate lines and the
  disarmed vanilla path.
- **In-game evidence (2026-11-27, room `94346551831541302589`, Jin run):**
  - zero Jin line (the only item was `Λ-No.11- — Legacy Edge`): `lines=raw:1/effective:2`,
    `filtered=33`, `offers=4 empty=4`, `damageBlocks=2`, `leaked=False`,
    `calls=breed:8/generator:4`; the first room did not propose a potential room.
  - after sending `Jin Kisaragi — Fubuki /Sekkajin` (`100201_2`):
    `lines=raw:2/effective:3`, `offer=[5400] orders=[2]`, `filtered=30`,
    `offers=3 empty=0`, `damageBlocks=3`, `leaked=False`; one correct Jin line-2 card,
    no damage filler and no other-line leak. The single card is the vanilla
    `preLabels` sequence (the follow-ups require `5400`).
- Remaining runtime checks: refresh/shop/rest-room offers, direct reward index,
  cross-line live offer, ICEY/Prisoner `init`, old history, duplicate line, Dead
  Cell/Explore/PvP scoping.
