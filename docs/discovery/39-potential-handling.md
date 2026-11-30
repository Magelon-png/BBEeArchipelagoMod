# Discovery 39 — Configurable Potential handling (`add_to_pool` vs `auto_grant`)

> Issue: [#139](https://github.com/Magelon-png/BBEeArchipelagoMod/issues/139)
> (implementation: [#138](https://github.com/Magelon-png/BBEeArchipelagoMod/issues/138)).
>
> Goal: decide exactly how a `potential_handling` option adds an `auto_grant` mode that
> grants, rather than offers, a character's received Potential lines and their hidden
> effects, while `add_to_pool` keeps #76 unchanged.
>
> Status: **discovery done, code-read**. Every game fact below comes from the extracted
> JavaScript dump (paths in §12) or from the repository. No in-game probe was run for this
> document; §10 lists the checks the implementation must run.

## 0. Answers at a glance

| Question | Answer |
|---|---|
| Where is the run actor created? | `ModelBreedDungeon.initializeFesActor` → `FesActorUtils.Generate` (`Server/Module/Actor`), called from `BreedDungeonEnter`; `this.actorInfo.fesActor` is set before the rest of the run is built. `ModelSecondBreedDungeon extends ModelBreedDungeon` for Co-op/Team. |
| Earliest safe grant seam | Inside the first `ModelBreedDungeon.CanPotentialRandom` call of the run (it runs during `generatePhase`, after the actor and tables exist and **before** a potential room/device can be generated), plus a 1 Hz reconcile in `potential.state` for restored runs, plus `potential.arm` when a line arrives. |
| Exact API | `FesActorUtils.AddPotential(model.FesActor, new STPotential({ id }))` per missing row, then `model.potentialRandomGenerator.UpdatePotential(potential)` per added row. No line-level helper exists. |
| Per-row side effects | Only the `GetAllPotentialInBreed` task check when the actor owns every normal row. No UI refresh, no history write, no save write. |
| `init` rows | ICEY `6531` (order 3) and The Prisoner `6831` (order 40) are added by `Generate`; `AddPotential` dedupes by id, so a grant never duplicates them and never removes them. |
| "Whole line" | Every non-`invalid`, non-`isDamageSkill` `BaseActorPotentialConf` row whose `orderId` contains the line. `preLabels` are **not** consulted (that is the point of the mode). Hazama `6606` belongs to orders 2 and 3 and is deduped by id. |
| Order-99 "Potential Unleashed" | Never granted and never offered: it is not a V1 item, `AddPotential` refuses the damage id, and the existing `fillDamagePotential` gate stays armed. |
| Hidden effects | `PotentialComboConf` rows are per actor: `potentials[]` (owned ids required) plus `relationId[]` (actions) and `addDamageRelation`. They are **not** a separate unlock flag: the combo window derives "active" from `FesActor.potentials`; the persistent record (`potentialCombo`, `allHiddenActor`) is written only by `ModelPlayer.UpdatePotentialRecord`. |
| Minimum hidden-effect mutation | Grant the potentials only. `UpdatePotentialRecord` is already called natively by `BreedDungeonBalance` on run quit with the full owned set, which records the combos and the collection/quest counters. Do not write `potentialCombo`/`allHiddenActor` directly. |
| `auto_grant` offer path | Keep the #76 filter installed with an **empty** allow-list. `CanPotentialRandom` returns false, no Skill room or Potential device is generated, and an already-pending Skill reward falls back to vanilla `TipPotentialFull` coins/refresh. Both values share one patch set; only the pool contents differ. |
| Grant persistence | Run-scoped: re-applied on every run start / restored run. No game-save write is needed for ownership; the native run-balance pass writes history and combos. |
| Idempotence | `AddPotential` dedupes by potential id inside `FesActor.potentials`; the ledger set is the authority; reconnect, reload, adoption and duplicate receipts add nothing twice. |
| Option contract | New additive option `potential_handling` (`add_to_pool` \| `auto_grant`, new-seed default `auto_grant`), published under `options` as an **optional** client field. A 1.3.x payload without it means `add_to_pool`; an unknown value blocks the connect. `WORLD_VERSION` **1.4.0**, `SCHEMA_VERSION` stays 1, no catalog change, 243 items / 356 locations unchanged. |
| Logic | Neutral. No item, location, rule or sphere change; generation must be measured equal for both values. |

## 1. Current state and what this mode changes

#76 (see [`../reference/76-potential-gating.md`](../reference/76-potential-gating.md))
already owns the received-line set in the #74 ledger and filters the Breed offer sampler:

* `ActorPotentialPool` is swapped for the rows of the received lines before
  `OrderPotentialRandomGenerator.RandomAllOrderPotential` samples;
* the order-99 damage filler is gated by the same predicate;
* cross-line `preLabels` are closed transitively and non-potential labels are treated as
  satisfied;
* the filter is scoped to `ModelBreedDungeon` (individual Breed; Co-op/Team inherit the
  same model) so Dead Cell / Explore / PvP keep vanilla pools;
* an empty set produces no offer, and the vanilla `CanPotentialRandom` /
  `refreshPotentialReward === false` path removes the potential room/device.

`auto_grant` does not change the item or the catalog. It changes only what the mod does
with a received line **inside the run**: the rows become owned instead of offerable. The
offer filter must stay armed (closed) so nothing is offered twice.

## 2. Game-side facts

> The JS blocks below are condensed from the single-line dump: names and control flow are
> exact, whitespace and import prefixes are not.

### 2.1 The run actor and `FesActor.potentials`

`ModelBreedDungeon` (`Server/Model/BreedDungeon`) owns the run:

```js
get initialized(){ return 0 != this.baseInfo.actorId }
get FesActor(){ return this.actorInfo.fesActor }
get potentialRandomGenerator(){
  return this._potentialRandomGenerator ||
    (this._potentialRandomGenerator =
      new OrderPotentialRandomGenerator(this.baseInfo.actorId, this.FesActor.potentials))
}
```

* `BreedDungeonEnter` calls `initializeActorInfo` → `initializeFesActor`, which calls
  `FesActorUtils.Generate(NextFesUid(), baseActor)` and assigns
  `this.actorInfo.fesActor`. It then applies dungeon functions, heat and inherited
  blesses, and finally calls `generatePhase` — the first place a potential room/device
  can be created.
* `ModelSecondBreedDungeon extends ModelBreedDungeon` and is the Co-op/Team singleton.
* The run is saved in `STBreedDungeon.actorInfo.fesActor`, so a restored halfway run
  already owns the potentials it had when it was saved. The generator is **not**
  persisted: it is rebuilt lazily from the restored array.
* Ownership is exactly `FesActor.potentials`; there is no persistent per-account unlock
  flag (discovery 11 §2.2).

### 2.2 `AddPotential` is the only grant primitive

```js
function AddPotential(r, a) {
  if (!a) return;
  a.timestamp = null; a.order = null; a.active = null;
  const existing = r.potentials.find(t => t.id == a.id);
  const damageId = XlsxUtils.ActorDamagePotential.get(r.id);
  if (existing || damageId == a.id) return;       // dedupe + damage row excluded
  r.potentials.push(a);
  if (r.potentials.filter(t => t.id != damageId).length ==
      XlsxUtils.ActorPotentialCount.get(r.id))
    TaskUtil.CheckTask(ETaskScope.All, ETaskType.GetAllPotentialInBreed, 1);
}
```

Consequences:

* adding a row is a pure array append; the only side effect is the "all potentials"
  task check when the actor reaches the full normal set;
* no UI event, no `UpdatePotentialRecord`, no save write, no score recalculation;
* a duplicate id is a no-op, which is the idempotence primitive across reconnect,
  reload and adoption;
* the damage id can never enter `potentials`, even if it is passed in.

`FesActorUtils.Generate` adds the two `init` rows before returning the actor:

```js
Xlsx.BaseActorPotentialConf.All
  .filter(t => t.actorId == e.id)
  .forEach(t => { if (t.init) AddPotential(s, new STPotential({ id: t.id })); });
```

### 2.3 The generator caches ownership

`OrderPotentialRandomGenerator` snapshots `FesActor.potentials` into `_currentPotential`
and `_ownLabels` in its constructor. Adding a potential directly to `FesActor.potentials`
does **not** update the cached generator, so a mid-session grant must either:

* call `generator.UpdatePotential(new STPotential({ id }))` after each add (public API:
  updates `_currentPotential`, `_ownLabels`, `_ownOrder`), or
* reset `model._potentialRandomGenerator = null` so the next getter rebuilds it.

Use `UpdatePotential` (it is the path `selectPotential` already uses); resetting the
private field is only a fallback.

### 2.4 The offer sampler

```js
RandomAllOrderPotential(count, preferred = [], excluded = []) {
  let pool = XlsxUtils.ActorPotentialPool.get(this._actorId);
  const fallback = [];
  pool = pool.filter(p =>
    !this._currentPotential.has(p.id) &&
    p.preLabels.every(label => this._ownLabels.has(label)) &&
    !(excluded.includes(p.id) || preferred.includes(p.id) && (fallback.push(p), true)));
  // ... preferred fallback sample, then:
  const result = U.RandomSample(pool, count).map(p => new STPotential({ id: p.id }));
  this.fillDamagePotential(result, count);
  return result;
}

CanPotentialRandom() {
  return !!this.FesActor &&
    0 < this.potentialRandomGenerator.RandomAllOrderPotential(1, [], this.rewardInfo.potentialNotOccur).length;
}
```

Two independent facts matter:

1. After an `auto_grant` pass, every row of every received line is in
   `_currentPotential`, so those rows cannot be sampled again even without the filter.
2. The **cross-line closure** still makes prerequisite lines "allowed" although they were
   not received. In `auto_grant` those rows are not granted and would be offerable if the
   filter kept the closure allow-list. Therefore `auto_grant` must arm the filter with an
   **empty** allow-list (offer closed), not with the raw/effective set.

### 2.5 An empty pool is a native game state

`ModelBreedDungeon.checkReward` already handles "no potential left":

```js
if (0 < this.getRewardCount(Skill)) {
  if (this.refreshPotentialReward()) { this.costRewardCount(Skill, 1); return; }
  this.resetRewardCount(Skill);
  const coin = Misc.breedDungeonMisc.potentialNotSelectReward.find(...Coin)?.count ?? 0;
  // + AddPotentialSkipRes dungeon functions ...
  this.addResource(Coin, coin, false);
  this.addRefreshCount(refresh);
  WindowUtil.QueueMessages(U.GetLocale("TipPotentialFull", coin));
}
```

and `generatePhase`/`checkRooms` replace a Skill room when `CanPotentialRandom()` is
false, while `BreedDungeonDeviceType.Potential` devices are filtered out by the same
check. This is the vanilla "all potentials owned" path, so `auto_grant` is a supported
game state, not a degenerate one.

The only hard failure is a **configured** `potentialReward` in a res-drop
(`BreedDungeonPotentialRandomPotentialFailed`); that is a table-driven grant, not the
normal choice room, and it behaves the same with #76's zero-line set today.

### 2.6 History and hidden combos

`ModelPlayer.UpdatePotentialRecord(ids, actorId)` is called from two places:

* `selectPotential` after each vanilla pick, with the full owned id list;
* `BreedDungeonBalance` on run quit, with `this.FesActor.potentials.map(p => p.id)` —
  **before** the `manualQuit` clear, so every quit path records the run.

It does three things:

```js
UpdatePotentialRecord(t, s) {
  const rec = this.dungeonInfo.record.potentialSelectList[s] ?? create({list:[]});
  for (const id of t) if (!rec.list.includes(id)) {
    rec.list.push(id);
    TaskUtil.CheckTask(All, GetMdiffrentPotentials, 1);
    QuestUtil.CheckTarget(TotalGetMdifferentPotential, 1);
  }
  const expected = PotentialUtil.GetPotentialComboActions(s);   // static, per actor
  const expectedSet = new Set(expected);
  for (const combo of Xlsx.PotentialComboConf.All.filter(c => c.actorId == s))
    if (!record.potentialCombo.includes(combo.id) &&
        combo.potentials.every(id => t.includes(id))) {
      record.potentialCombo.push(combo.id);
      if (expectedSet.has(combo.id))
        TaskUtil.CheckTask(All, CollectP0PotentialHidenEffect, 1);
    }
  const done = new Set(record.potentialCombo);
  if (!dungeonInfo.allHiddenActor.includes(s) && expected.every(id => done.has(id))) {
    dungeonInfo.allHiddenActor.push(s);
    QuestUtil.CheckTarget(CompleteMpotentialHiddenEffect, 1, s);
    // + UnlockAllActorHiddenEffect task when every actor is complete
  }
  record.potentialSelectList[s] = rec;
}
```

`PotentialComboConf` (`Gen/pbdef`) is `{ id, actorId, potentials[], sortOrder, group,
relationId[], addDamageRelation }`.

* `potentials` are `BaseActorPotentialConf.id` values: owning **all** of them requires
  every row of the contributing lines, which `auto_grant` provides automatically.
* `relationId` are `ActorActionConf` ids used by the combo window and the action tree;
  `addDamageRelation` is display/damage metadata.
* `PotentialUtil.GetPotentialComboActions(actorId)` is static: it maps combo `relationId`
  entries to the actor's open action-tree nodes. It does not read ownership.
* The combo window (`PotentialCombosBase.getPotentialState`) marks a potential `SelfGot`
  from `fesActor.potentials`; a combo is "active" when every `potentials` entry is
  `SelfGot`. `potentialCombo` is used for the *history* highlight only.
* No battle/gameplay code gates on `potentialCombo`; the combo's actions and damage come
  from the static action tree plus the owned potentials. So "granting the hidden effect"
  means "owning every row the combo lists", not writing a flag.

### 2.7 Scope: which run model

| Run | Model | V1 |
|---|---|---|
| Individual Mind Training | `ModelBreedDungeon.Instance` | **in scope** |
| Co-op | `ModelSecondBreedDungeon.Instance` (`otherActorId` set) | out of V1 (same rule as #76) |
| Team | `ModelSecondBreedDungeon.Instance` (`IsMulti == true`) | out of V1 |
| Dead Cell / Explore / PvP / ICEY | their own models | untouched |

`ModelSecondBreedDungeon` inherits the `ModelBreedDungeon.prototype` wrappers, so every
wrapper must check `this` (the instance) and refuse Co-op/Team instead of granting the
wrong actor.

## 3. Grant seams and timing

### 3.1 New run

The first `ModelBreedDungeon.CanPotentialRandom()` call happens inside `generatePhase`
during `BreedDungeonEnter`, after `FesActor` exists and after the tables can be read.
Wrapping it and reconciling **before** the original guarantees:

* the grant is complete before any potential room/device is generated;
* `CanPotentialRandom` then returns false (`auto_grant` offer closed), so the phase picks
  another reward type instead of creating a room that cannot be filled.

`refreshPotentialReward` is wrapped with the same pre-reconcile as a belt-and-braces path
(shop/rest device, refresh button, a room generated before the first reconcile).

Do **not** wrap `FesActorUtils.Generate`: the same function builds Dead Cell and ICEY
actors, so a global postfix would grant potentials in the wrong mode. A wrapper on
`initializeFesActor` is possible but unnecessary and more private-API dependent; the
`CanPotentialRandom` wrapper is on the public method that the run actually calls.

### 3.2 Restored halfway run

A restored run does not call `BreedDungeonEnter`; the saved `actorInfo.fesActor` already
owns its rows. The 1 Hz `potential.state` reconcile inspects
`ModelBreedDungeon.Instance` (`initialized`, `FesActor`) and tops up the newly received
lines. This also covers a run resumed after the mod or world changed.

### 3.3 Mid-session receipt

The ledger grows; the 1 Hz watcher sees the new signature and calls `potential.arm` with
the full set; `applyLines` stores it and reconciles the live individual run. A line for a
different actor is stored and ignored until that actor's next run (the grant is
actor-scoped by `FesActor.id`). A line received in the lobby, another mode, the results
screen or a transition is stored the same way and granted at the next individual run.

Timing inside a room (shop, results, transition) is safe: `AddPotential` is pure data.
The offer/room path is already closed, so no half-filled window is created. The in-run
HUD may keep the old icon list until the next `RefreshBlessStatusUI` call (stage enter,
bless shop, etc.); a mid-session grant may call
`BattleJs.Instance?.UIMain?.RefreshBlessStatusUI(true)` after the batch, but this is a
UX nicety, not required for correctness.

### 3.4 Fail-closed table / arm timing

The module only grants when `armed`, `mode == auto_grant`, the live model is an
individual Breed model, and `XlsxUtils.ActorPotentialOrderPool` is populated. If the
tables are not ready it does nothing and retries on the next call (same rule as #76).
If the module is not armed yet, the run behaves as today (vanilla offers) — the same
startup-order risk #76 already has. Mitigation: arm at save load/ledger load, which the
watcher already does.

### 3.5 No save write

Ownership is run state. The save wrapper's dirty proxy records the mutation, so the next
normal save includes it; there is no explicit save and no ledger change for a grant.

## 4. Whole-line definition

A line is `(actorId, orderId)`. A grant for line L on the active actor:

1. takes `XlsxUtils.ActorPotentialOrderPool.get(actorId).get(orderId)` (already only
   non-`invalid`, non-damage rows);
2. sorts by `rank` (deterministic; the game does not depend on array order);
3. skips ids already in `FesActor.potentials`;
4. calls `AddPotential` for each missing row, then `UpdatePotential` on the generator.

Rules and edge cases:

| Case | Rule |
|---|---|
| `invalid` rows | Excluded by the order pool. |
| `isDamageSkill` / order 99 | Excluded. `AddPotential` also refuses the damage id; `fillDamagePotential` stays gated. |
| `init` rows (ICEY `6531`, Prisoner `6831`) | Keep whatever `Generate` added; the grant only tops up the rest of the line. Never remove. |
| `preLabels` | Ignored for the grant. A line's follow-up is granted even when its root is not owned; this is the defining difference from `add_to_pool`, which keeps the vanilla sequence. |
| Cross-line prerequisites | Not needed for the grant. A prerequisite line that was **not** received is not granted (only received lines are). `add_to_pool`'s closure still exists for that mode. |
| Multi-order row (Hazama `6606` in 2 and 3) | Deduped by id; granting line 2 first also owns the row for line 3. |
| Rows in `new` state | No special handling; `new` is a content marker, not a gate. |
| `rank` / `potentialSort` | No required order; sort by `rank` for stable diagnostics. |
| Other characters | Never granted in this run; wait for that character's session. |
| Co-op/Team | Not granted in V1 (`ModelSecondBreedDungeon`); offers keep #76 behaviour. |

## 5. Hidden effects — representation, path, minimum mutation

1. **Representation:** `baseInfo`/save has no hidden-effect flag. A combo is a
   `PotentialComboConf` row; "active" is derived from ownership, and the persistent
   record is `dungeonInfo.record.potentialCombo` plus `dungeonInfo.allHiddenActor`.
2. **Evaluation path:** only `ModelPlayer.UpdatePotentialRecord` writes those fields.
   Nothing in battle evaluates a combo from `potentialCombo`.
3. **Does a grant complete a combo?** In the current run, yes, immediately: owning all
   `potentials` makes the combo window and the action/damage tree show it. The persistent
   record follows on the next `UpdatePotentialRecord`, which the game calls at run quit
   (`BreedDungeonBalance`) with the full owned list. If the acceptance test wants the record
   during the session, the implementation can call `UpdatePotentialRecord` once per grant
   batch; this is optional and changes only collection/quest timing.
4. **Recommended minimum mutation:** do **not** write `potentialCombo` or
   `allHiddenActor` directly, and do **not** call `UpdatePotentialRecord` from the grant
   unless the owner wants in-session history. Grant the rows; let the native run-balance
   pass evaluate and persist.
5. **Side effects when the native path runs:** `potentialSelectList` gains the granted row
   ids; `GetMdiffrentPotentials` (achievement) and `TotalGetMdifferentPotential` (quest)
   count each new id once; `CollectP0PotentialHidenEffect` counts each newly expected
   combo; `CompleteMpotentialHiddenEffect` and `UnlockAllActorHiddenEffect` fire once per
   actor/all-actors; `AddPotential` can fire `GetAllPotentialInBreed` once when every
   normal row is owned. These are the game's own collection semantics and are acceptable
   because the player genuinely owns the content.
6. **History consequence:** `potentialSelectList` will contain auto-granted ids. That is
   intended (the player owns them) and #131's "history without item" mismatch will not
   fire, because every granted line comes from a received item.
7. **Per-actor:** `UpdatePotentialRecord` and `GetPotentialComboActions` are actor-scoped
   (`PotentialComboConf.actorId`). A combo that listed another actor's potential could
   never complete; the implementation data audit (§10.4) must assert every combo's
   `potentials` belong to the combo's `actorId`.
8. **Future interaction:** if hidden combos ever become AP locations (discovery 24a §4),
   `auto_grant` would complete them as soon as the lines are received. Not a V1 problem;
   record it when that design starts.

## 6. The offer path in `auto_grant`

Keep the existing patch set (`RandomAllOrderPotential`, `fillDamagePotential`,
`CanPotentialRandom`, `refreshPotentialReward`) and add one mode bit:

* `add_to_pool`: today's `buildFilteredPool` result, unchanged.
* `auto_grant`: `buildFilteredPool` returns `[]`; the sampler therefore returns `[]`,
  and `fillDamagePotential` is still gated to the order-99 predicate (never unlocked in
  V1).

Consequences:

| Path | `auto_grant` result |
|---|---|
| Room generation (`generatePhase`/`checkRooms`) | `CanPotentialRandom()` false → the Skill room is replaced; no Potential device. |
| Rest/shop device | filtered out by the same check. |
| `checkReward` with a pending Skill reward | `refreshPotentialReward()` false → `TipPotentialFull` coins + refresh, the vanilla "full" path. |
| Refresh button on an existing potential window | `BreedDungeonRefreshReward` ignores the `false` return, so `stageSelectRewards` is unchanged and the window keeps its existing cards (code-read; check in-game). |
| Direct `BreedDungeonGetReward` index | the server list contains no rewards, so no index can be selected. |
| Order-99 filler | blocked. |
| Cross-line closure | irrelevant for offers; not granted. |

Regression risks:

* The mode removes the Potential choice from every individual run. That is the option's
  purpose, but it also makes `QuestUtil.CheckTarget(GetMpotential)` and the
  `GetGeP0PotentialInP1Phase` task unreachable (they only fire in `selectPotential`).
  They are side collections, not AP logic; document and accept.
* `PotentialChoiceLock` heat effects become inert (no offers to lock). Accept.
* A room generated **before** the module was armed can still hold a pending potential
  reward; the native `checkReward` fallback covers it (coins/refresh). In-game check
  required.
* Co-op/Team keep `add_to_pool` offers (V1 scope). Document as a limitation, not a bug.

## 7. Persistence, history, adoption and idempotence

### 7.1 Identity and dedupe

| Object | Identity | Dedupe |
|---|---|---|
| Received line (AP) | `(actorId, orderId)` in the ledger | #74 ledger, duplicate item = ledger no-op. |
| Granted row (game) | `FesActor.uid` + `BaseActorPotentialConf.id` in `FesActor.potentials` | `AddPotential` by id; a reconcile pass adds only missing ids. |
| Run | `FesActor.uid` (new run = new uid; restored run = saved uid) | per-run diagnostics/combos reset on uid change. |
| History | `potentialSelectList[actorId].list` (row ids) | native `includes` check. |
| Combo | `PotentialComboConf.id` in `potentialCombo` | native `includes` check. |

A full reconcile (walk every row of every received line and add the missing ids) is
cheap (≤ 545 rows) and makes duplicate receipts, reconnect, reload and adoption
trivially safe. No JS-side "already granted" set is required for correctness; keep one
only for diagnostics.

### 7.2 Run scope

* New run: grant every received line of the actor.
* Restored run: top up newly received lines; existing rows are already there.
* Second run with the same actor: grant again (new `FesActor`), no duplicate in the save.
* Another character: wait for that character's run.
* Adoption (#90): the ledger is rebuilt from the stream prefix; the grant applies on the
  next run. The save's `potentialSelectList` is history and never enables a line; a
  history line the slot never received is not granted (same rule as #76/#90).
* Never remove a potential the run already owns (from a vanilla pick or a previous
  `add_to_pool` run). The grant is additive.

### 7.3 Mode persistence (recommended)

The mode must be stable without a connection: today the watcher arms from the ledger
while offline. Read it as
`slotData?.Options.PotentialHandling ?? ledger.PotentialHandling ?? add_to_pool`, and
record the value in the ledger at connect/adoption when it is missing or differs (an
additive ledger field, `potentialHandling`, defaulting to `add_to_pool` for old ledgers).
An in-memory-only mode would silently fall back to `add_to_pool` after a game restart
while offline and leak offers on an `auto_grant` seed.

## 8. Option and `slot_data` contract

### 8.1 Surface

```yaml
potential_handling:
  # add_to_pool: received Potential lines can be offered during a Mind Training session.
  # auto_grant: received Potential lines are granted when a session starts (and as soon
  #             as they arrive during one). No Potential offer appears.
  add_to_pool: 0
  auto_grant: 50
```

* New-seed default `auto_grant`; the class docstring must be player-facing only
  (LEXICON: **Potential**, **Mind Training session**; no `Breed`, `Master`, `Expert`,
  actor ids, `slot_data`, discovery or verification notes).
* One seed-wide value. No per-character/per-line setting (out of scope).

### 8.2 Wire contract

* `worlds/bbee/slot_data.py`: add `potential_handling` to `OPTION_FIELDS`, emit it under
  `options`, validate the two values, restore it for Universal Tracker.
* Mod `ApSlotData`/`ApSlotOptions`: add it to `OptionalOptionFields` and read it with a
  default. Missing = `add_to_pool`; only the two values are accepted; anything else is a
  connect block naming `options.potential_handling`.
* 1.3.x payload without the field: connects, behaves as `add_to_pool`. **Never** apply
  the 1.4 default to an old seed.
* `SCHEMA_VERSION` stays 1 (additive, optional); `CATALOG_VERSION` stays 1; no item or
  location change (243/356). `WORLD_VERSION` **1.4.0** (minor: additive option), plugin
  mirror 1.4.0, fixtures regenerated, both CHANGELOGs.
* Generation must be equivalent between the two values for the same seed: same locations,
  same item pool, same sphere assignment, 0 unreachable under `full`.

### 8.3 Forward-compatibility finding (owner decision)

The client currently rejects **unexpected** `options` keys (`RequireExactFields`), so a
1.4.0 seed opened by a 1.3.0 mod blocks with
`options: unexpected field(s): potential_handling`. That contradicts the published
policy ("a newer server minor connects with a warning"). Two choices:

1. accept it and state that an option-shape addition requires the matching mod (fail
   closed, no silent behaviour change); or
2. let the client ignore unknown `options.*` keys with a warning (options are
   logic-neutral; the client then uses `add_to_pool` for the unknown feature) so the
   documented "older client connects to a newer minor" promise holds.

Recommendation: (2) is policy-consistent and small, but it is a general client change
outside #138; (1) is acceptable for V1 if the versioning table is corrected. Do not ship
a silent default of `auto_grant` in an older client.

### 8.4 Docs to update with the implementation

`51-apworld-options.md`, `63-slot-data.md`, `76-potential-gating.md`,
`versioning.md` (values table), the player page, the YAML template, the sample YAML,
`worlds/bbee/CHANGELOG.md`, the mod `CHANGELOG.md`, `docs/reference/91-v1-acceptance.md`
if counts/contract prose change, and `LEXICON.md` if a new player-facing term is chosen.

## 9. Implementation sketch (for #138)

### 9.1 C#

* `ApClient/ApSlotOptions`: add `PotentialHandling` (string) and `IsAutoGrant`; keep the
  constructor source-compatible with a default.
* `ApClient/ApSlotData`: add the optional field, validate the two values.
* `Items/ApItemLedger`: add `potentialHandling` (string, normalized to `add_to_pool` when
  empty); `Describe()` and `ApItemApplier.PotentialHandling`/`RecordPotentialHandling`.
* `Potential/ApPotentialPolicy`: include the mode in `PlanSignature`
  (`mode:auto_grant|lines:...`).
* `Potential/ApPotentialBridge`: `Arm(enabled, lines, mode)`; extend
  `ApPotentialSnapshot` with `Mode`, `OfferClosed`, `GrantedLines`, `GrantedRows`,
  `GrantedSkipped`, `GrantRunUid`, `GrantRunActor`, `CompletedCombos`, `LastGrant`.
* `Potential/ApPotentialWatcher`: resolve the mode from slot data/ledger, record it in
  the ledger, push it, keep F1 in sync.

### 9.2 JS (`js/bbee_potential.js`, `@version 3`)

* `state.mode` (default `add_to_pool` when `arm.mode` is absent), `state.offerClosed`.
* `buildFilteredPool` returns `[]` in `auto_grant`; the rest of the #76 filter is
  unchanged.
* `reconcile(model)`:
  * guard armed + auto_grant + `model.initialized` + `model.FesActor` + order pool ready;
  * refuse `model.baseInfo.otherActorId` / `model.IsMulti` (Co-op/Team);
  * walk the raw lines of `FesActor.id`, add missing rows with `AddPotential`, call
    `potentialRandomGenerator.UpdatePotential` per added row;
  * count `grantedLines`/`grantedRows`/`skipped`, detect newly active combos for
    diagnostics only;
  * reset the per-run counters when `FesActor.uid` changes.
* Call `reconcile(this)` at the start of the `CanPotentialRandom` and
  `refreshPotentialReward` wrappers, from `applyLines` and from `snapshot()` (1 Hz). The
  1 Hz path uses `ModelBreedDungeon.Instance` and also skips when
  `gateSnapshot().coopRun || gateSnapshot().teamRun` is true.
* No save write, no packet, no `UpdatePotentialRecord` by default.

## 10. Test plan

### 10.1 Pure C# (MSTest)

* option parse: missing → `add_to_pool`; `add_to_pool`/`auto_grant` accepted; unknown →
  block; default constructor value.
* 1.3.x payload fixture without `options.potential_handling` → connect as `add_to_pool`.
* `PlanSignature` includes the mode and still treats the empty enabled set as a real plan.
* ledger round-trip: field parsed, old ledger → `add_to_pool`, `Describe()` stable.
* watcher mode selection is kept in a small pure helper if it cannot be unit-tested
  directly (no client/JS in unit tests).

### 10.2 World (pytest, AP 0.6.8)

* `PotentialHandling` default/values and `BBeeOptions` wiring.
* `build_slot_data`/`validate_slot_data`/`restore_slot_data`; old payload rejection on
  the world side is allowed (UT pins the world version), the old-payload case is a
  C#/mod test.
* generation equivalence for a fixed seed: same locations, item pool, spheres, 0
  unreachable under `full`.
* player-text guard includes the seventh option, the template and the sample; the sample
  and template agree on keys/values; `check_versions.py --check` passes.

### 10.3 Node mock harness (`js/bbee_potential.js`)

* `add_to_pool` regressions: zero lines → no room/offer; one line → only that line;
  damage blocked; closure unchanged.
* `auto_grant`: all rows of the received line added for the active actor, in rank order;
  init row not duplicated; damage row never added; `preLabels` ignored; another actor's
  line untouched; generator `UpdatePotential` called per new row; offer pool empty;
  `CanPotentialRandom` false; second reconcile adds nothing; a restored model tops up a
  newly received line; tables missing → no mutation; not armed → no mutation; Co-op/Team
  model → no mutation; uid change resets counters.

### 10.4 Data audit (once, at implementation)

* every `PotentialComboConf.potentials` entry belongs to the combo's `actorId` and to a
  normal (non-order-99) line;
* every combo maps to at least one open action (`CheckComboValid`);
* the 171-line catalog still covers every non-damage order in the table.

### 10.5 In-game checks

1. New `auto_grant` seed: start a run; F1 shows `mode=auto_grant`, the actor owns every
   row of every received line plus the init row; no potential room/device in the first
   phases; no duplicate row id.
2. Mid-session receipt: send a line for the active actor while in a room; the HUD/next
   stage shows it, exactly once, no offer.
3. Hidden effect: receive both lines of a known combo; the combo window shows it active;
   quit; the save's `potentialCombo`/`allHiddenActor` and the #131 history agree.
4. `add_to_pool` seed: reproduce #76 (zero → no room; one → only that line; damage
   absent).
5. 1.3.x room: F1 `mode=add_to_pool`; offers unchanged.
6. Duplicate receipt, reconnect, save reload, adoption: no duplicate row, no re-count.
7. Co-op/Team: no auto-grant, offers behave as `add_to_pool` (documented V1 limit).
8. A pending Skill reward while `auto_grant`: `TipPotentialFull` fallback, no empty
   window.

## 11. Owner decisions

1. **History timing:** rely on the native run-balance `UpdatePotentialRecord` (recommended)
   or also call it at each grant so combos appear in the save mid-run?
2. **Mode persistence:** record `potential_handling` in the ledger for offline stability
   (recommended) or use slot data + in-memory fallback?
3. **Forward compatibility:** accept that a 1.4 seed needs a 1.4 mod (fail closed), or
   relax unknown `options.*` keys to a warning to match the published minor policy?
4. **Player-facing wording:** confirm the two mode names/descriptions and whether to name
   "hidden effects" at all (`LEXICON.md` has **Potential** but no verified combo term).
5. **Co-op/Team:** confirm they stay `add_to_pool` in V1 (same scope as #76).
6. **HUD refresh:** is an explicit `RefreshBlessStatusUI(true)` after a mid-session grant
   wanted, or is the next stage-enter refresh enough?
7. **Failure policy:** if a combo ever lists a row that no received line can own, keep it
   silently unreachable (recommended) or log a diagnostics warning?

## 12. Evidence index

| Symbol | File |
|---|---|
| `FesActorUtils.Generate`, `AddPotential` | `server/module/actor.js` |
| `OrderPotentialRandomGenerator` (`RandomAllOrderPotential`, `fillDamagePotential`, `UpdatePotential`) | `server/module/potential.js` |
| `XlsxUtils.initPotential`, `ActorPotentialPool`, `ActorPotentialOrderPool`, `ActorPotentialCount`, `ActorDamagePotential` | `server/module/xlsxutils.js` |
| `ModelBreedDungeon` (`BreedDungeonEnter`, `initializeFesActor`, `CanPotentialRandom`, `refreshPotentialReward`, `checkReward`, `selectPotential`, `BreedDungeonBalance`) | `server/model/breeddungeon.js` |
| `ModelSecondBreedDungeon` | `server/model/secondbreeddungeon.js` |
| `ModelPlayer.UpdatePotentialRecord` | `server/model/player.js` |
| `PotentialUtil.GetPotentialComboActions`, `GetPotentialComboActionsCount` | `core/potentialutil.js` |
| `PotentialCombosBase.getPotentialState` | `window/potential/potentialcombosbase.js` |
| `PotentialComboConf` schema | `gen/pbdef.js` |
| `checkReward` `TipPotentialFull` fallback | `server/model/breeddungeon.js` |
| Runtime gate `gateSnapshot` | `js/bbee_runtime.js` |
| Current line filter and module API | `js/bbee_potential.js` |
| C# line set, bridge, watcher | `Potential/ApPotential*.cs` |
| Ledger and item applier | `Items/ApItemLedger.cs`, `Items/ApItemApplier.cs` |
| Option/slot_data contract | `worlds/bbee/options.py`, `worlds/bbee/slot_data.py`, `ApClient/ApSlotData.cs` |
| Prior discoveries | [11](11-potential-selection.md) §2–§7, §12; [24a](24a-additional-location-candidates.md) §4; [23](23-archipelago-items.md) §4 |
| Prior reference | [76-potential-gating.md](../reference/76-potential-gating.md), [90-ledger-adoption.md](../reference/90-ledger-adoption.md), [131-progress-screen.md](../reference/131-progress-screen.md) |
