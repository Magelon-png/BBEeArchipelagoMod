# Potential line gating (issue #76)

> Issue: [#76](https://github.com/Magelon-png/BBEeArchipelagoMod/issues/76).
> Discoveries: [`../discovery/11-potential-selection.md`](../discovery/11-potential-selection.md)
> §3–§7, §12; [`../discovery/23-archipelago-items.md`](../discovery/23-archipelago-items.md) §4.
> Follow-up mode: [`../discovery/39-potential-handling.md`](../discovery/39-potential-handling.md)
> (implemented as `potential_handling: auto_grant` in #138).
> Dependencies: #74 (ledger/handlers), #70 (JS runtime), #73 (`slot_data` maps), #77 (the
> same C#-ledger/JS-mutation split for mind crystals).

A character can only be offered a potential whose normal `(actorId, orderId)` line has
been received as an Archipelago item. The line item does **not** grant a potential: in
`add_to_pool` it makes the line’s rows eligible for the session’s potential rooms and
offers. Selecting an offer grants **one level inside the line**, and the vanilla
`preLabels` order is preserved. `auto_grant` grants the **whole line** (every row)
directly instead.

## Files

| File | Responsibility |
|---|---|
| `Potential/ApPotentialCatalog.cs` | The frozen 171 normal `(actorId, orderId)` pairs from `docs/data/23-potential_items.csv`. Pure; unit-tested. |
| `Potential/ApPotentialMode.cs` | The two `potential_handling` values, their validation/normalization and the slot/ledger resolution helper. Pure; unit-tested. |
| `Potential/ApPotentialPolicy.cs` | Pure plan signature (`mode:…\|lines:…` / `disabled`). An empty enabled set is a real plan and must still arm the JS module. Unit-tested. |
| `Potential/ApPotentialItemHandler.cs` | `Potential` family handler. Validates the pair against the catalog and lets #74 advance the ledger; no game mutation and no save write. |
| `Potential/ApPotentialBridge.cs` | C# wrapper for `potential.arm` (mode + lines), `potential.state` and the read-only `potential.history` (`apply` is a JS alias used by the module API). |
| `Potential/ApPotentialWatcher.cs` | 1 Hz scheduler: resolves the seed/ledger mode, persists it in the ledger, pushes the ledger-owned line set into the JS module and caches the last snapshot for F1. |
| `js/bbee_potential.js` | The game override: temporary `ActorPotentialPool` swap, damage-filler gate, cross-line `preLabels` closure, Breed-only scoping (individual, Co-op and online Team), both-FesActor `auto_grant`, diagnostics and the read-only `history` read (#131). |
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

## `auto_grant` mode (#138)

`potential_handling` is a seed-wide, logic-neutral option. The world publishes
`options.potential_handling`; the mod reads it as **optional**, so a 1.3.x seed without
the field connects as `add_to_pool`. The connected seed wins; the ledger persists the
resolved value (`potentialHandling`, default `add_to_pool` for old ledgers) so an offline
restart keeps the mode. `ApPotentialPolicy.ResolveMode` is the pure rule.

The line-level contrast is important: `add_to_pool` keeps vanilla progression and grants
**one level per selection** in a potential room, shop, boss reward or other reward
screen; `auto_grant` is the only mode that grants the **whole line** (every row) at once.

In `auto_grant` the mod keeps the same patch set, but the offer allow-list is **empty**
in every Breed context: `buildFilteredPool` returns `[]`, so `CanPotentialRandom` is false
(no Skill room/device) and a pending Skill reward uses the vanilla `TipPotentialFull`
coins/refresh fallback. An actor with no received lines had no offers anyway, so closing
the pool never removes a legitimate offer.

### Co-op and online Team

`auto_grant` reconciles **both** FesActors of a Co-op/Team run: P1 through
`ModelBreedDungeon._instance` and P2 through `ModelSecondBreedDungeon._instance`. Each
actor is matched against **its own** `actorId`'s received lines, so a partner whose
character has no lines in the local ledger gets nothing. The grant is additive and
idempotent per actor, and the run counters are per run, not per actor: a new actor in the
same run does not wipe the other actor's counters; only a familiar actor with a new
`FesActor.uid` starts a new run. `add_to_pool` already filtered Co-op/Team offers; it is
unchanged. `state.grantActors` (F1 `actors=`) lists the reconciled actors and
`state.triggerBuiltUids` tracks the native trigger build per actor so a late grant
refreshes both players' `TriggerMgr`.

`TriggerMgr` refresh already collects `Battle.PlayerSelf` and
`GetAllMainPlayersForDualMode(true)`, so the per-actor refresh matches the dual-mode
players by `BaseID`. The local `ModelPlayer.UpdatePotentialRecord(ids, actorId)` call
records each actor's rows in the local save; that is the same native history path the
individual grant uses.

**Owner validation (2026-12-07):** a Team run with Rachel (`100401`) and Noel (`100301`)
granted all 12 received Rachel lines; Noel had no received lines in that slot and was
left untouched. The session was completed normally. This confirms the per-actor rule and
that the grant does not disturb the Team run.

This is the first parity slice; the remaining Co-op/Team features and the attribution
model are planned in [Discovery 49](../discovery/49-coop-team-parity.md).

The grant is additive and idempotent:

* `js/bbee_potential.js` reconciles the live `ModelBreedDungeon` /
  `ModelSecondBreedDungeon` before `CanPotentialRandom` and `refreshPotentialReward` (the
  first call happens in `BreedDungeonEnter` after the actor exists), on `potential.arm`
  (a mid-session line), on `AddPlayerTriggersFromFesActor` for the matching actor, and
  from the 1 Hz `potential.state` (a restored run). It reads the live `_instance`s, never
  constructs a blank model.
* For the active `FesActor.id` it walks every received `(actorId, orderId)` line, sorts
  the `ActorPotentialOrderPool` rows by `rank`, and adds every missing row with
  `FesActorUtils.AddPotential(actor, new STPotential({ id }))`, followed by
  `potentialRandomGenerator.UpdatePotential(row)` so the cached generator sees it.
* `AddPotential` dedupes by id, refuses the damage id, and only fires the
  `GetAllPotentialInBreed` task when every normal row is owned. The ICEY/Prisoner `init`
  rows and Hazama `6606` (orders 2 and 3) are therefore never duplicated. Order 99 is
  never granted or offered.
* `preLabels` are ignored by the grant: the defining difference from `add_to_pool` is
  that a received line is granted whole even when its root is not owned. Another
  character's line is stored and waits for that character's session.
* `FesActor.potentials` is run state. No save write is needed for ownership; the normal
  save wrapper records the mutation. After a batch that added rows, the module calls the
  native `ModelPlayer.UpdatePotentialRecord(ids, actorId)` (owner decision: history and
  hidden combos are visible mid-run) and `BattleJs.Instance.UIMain.RefreshBlessStatusUI(true)`
  (owner decision: immediate HUD refresh). It never writes `potentialCombo` or
  `allHiddenActor` directly.
* The actor-detail/Potential screen caches `DataActorActions.ObtainedActions` when it is
  built. The module idempotently wraps `DataActorActions.GetObtainedComboActions` so a
  cache built before a grant recomputes the active combos from the live `FesActor`
  (otherwise the hidden effect is drawn as “will obtain” even though the rows are owned).
  F1 reports `record=<calls>/<lastRecord>` for the native history call.
* `BattleJs.AddPlayerTriggersFromFesActor` copies every potential trigger into the
  player's `TriggerMgr`. A grant on a restored run or a mid-session receipt can land
  after that build. The module wraps the builder to reconcile before it reads
  `FesActor.potentials`; for a late batch it also removes the existing
  `PlayerTriggerNodeSource.Potential` nodes and re-runs the native builder, then calls
  `SkillMgr.MarkSkillChainNeedRebuild` and `RefreshBlessStatusUI(true)` — the same
  sequence the game's potential test mode uses in `OnPotentialChanged`. F1 reports
  `triggers=<count>/<lastTrigger>`.
* Hidden combos are `PotentialComboConf` rows whose `potentials` are all owned. The
  module reports the active combo ids for diagnostics; the persistent record still goes
  through `UpdatePotentialRecord`.

The run counters reset on a new `FesActor.uid`. `grantedRows` is cumulative for the run;
`grantedSkipped` is the number of already-owned rows seen in the last reconcile.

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
| `potentialSelectList` history | Never read as AP ownership and never re-enables a locked row. `UpdatePotentialRecord` and its task/quest side effects are untouched (`auto_grant` calls the native method after a grant batch, owner decision). |
| `potential_handling` | Seed-wide. `add_to_pool` is #76; `auto_grant` grants the received set and closes offers. A missing field means `add_to_pool`. |
| Other modes | Dead Cell / Explore / PvP / ICEY keep vanilla pools because the filter is scoped to `ModelBreedDungeon`. Co-op/team Breed uses the same model and therefore inherits the filter; in `auto_grant` it keeps the `add_to_pool` offers (V1 limit). |
| Line granularity | One item per normal `(actorId, orderId)` line. Hazama orders 2 and 3 are two items even though they share row `6606`. |

## Diagnostics

F1/startup prints `potential=…`:

* `armed`, `patched`, `patchParts` (`generator`, `damage`, `breed`);
* `mode` (`add_to_pool`/`auto_grant`) and `offerClosed`;
* `lines=raw:N/effective:M`, `closureExtra` (prerequisite lines added by the closure);
* `granted=lines:N/rows:N/skipped:N`, `run=<uid>/<actor>`, `combos=[comboIds]` and
  `lastGrant` (the grant batch, reason and counts);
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

`auto_grant`:

- A new seed starts with the active character owning every row of every received line
  plus the vanilla `init` row, with no row from an unreceived line and no duplicate id;
  the offer sampler returns nothing and no Potential room/device is generated.
- A line received during a session is granted immediately, once; another character’s
  line waits for that character’s session.
- A completed `PotentialComboConf` combo is reported in the same run; after the run the
  native record path contains the combo and `allHiddenActor`. The order-99 damage line is
  never granted or offered.
- A hidden effect can require potentials from **several** lines. The grant only covers
  received lines, so the effect stays inactive until every `PotentialComboConf.potentials`
  id is received; send the complete combo set before judging it inactive. The 2026-12-01
  Room A release test activated 20 additional combos once the remaining Noel lines
  arrived.
- `add_to_pool` reproduces #76 exactly; a 1.3.x seed without the field uses
  `add_to_pool`; an unknown value is rejected at connect.
- Duplicate receipt, reconnect, reload and adoption never grant or count twice; a
  restored run only tops up newly received lines; Co-op/Team do not auto-grant.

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

### 1.4.0 / #138 verification

- `dotnet test` **353 passed**; the world suite covers the option default/values,
  `slot_data` validation/restore and both-values generation equivalence; Debug/Release
  builds are clean.
- `node --check js/bbee_potential.js` passes and a Node mock harness covers: the
  `add_to_pool` regressions (zero/one line, damage gate), whole-line grants, `init`/damage
  dedupe, a mid-session line, another actor's line, a completed combo plus
  `UpdatePotentialRecord`/HUD refresh, a restored run top-up, Co-op/Team staying
  `add_to_pool`, missing tables/not armed and the new-run counter reset.
- In-game validation is the acceptance list above (session-start grant, mid-session
  receipt, one completed hidden combo, `add_to_pool` on a second seed, a 1.3.x room, the
  pending Skill reward fallback).
