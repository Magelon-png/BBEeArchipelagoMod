# Configurable victory conditions and qualified clears (issue #149)

> Issue: [#149](https://github.com/Magelon-png/BBEeArchipelagoMod/issues/149).
> World: `worlds/bbee/options.py`, `world.py` (`_resolve_goal`), `rules.py`
> (`set_completion_rule`), `slot_data.py`.
> Mod: `Clear/ApGoalSettings.cs`, `Clear/ApClearPolicy.cs`, `Clear/ApClearWatcher.cs`,
> `Items/ApItemLedger.cs`, `UI/ApProgressPolicy.cs`, `js/bbee_clear.js`.
> Siblings: [`83-run-clear-victory.md`](83-run-clear-victory.md),
> [`74-item-ledger.md`](74-item-ledger.md), [`131-progress-screen.md`](131-progress-screen.md),
> [`51-apworld-options.md`](51-apworld-options.md), [`63-slot-data.md`](63-slot-data.md).

The victory condition is selectable per slot and a clear can be required to meet a
minimum run difficulty and a minimum Entropy total. The two filters only decide whether a
clear counts towards the goal: every clear still sends its own `bbee_<actor>_clear`
location, item stream and normal effects exactly as before.

The default is byte-identical in behaviour to the previous seed:

> **3 clears on different characters, any difficulty, any heat.**

## Options

| Option | Values | Default |
|---|---|---|
| `victory_condition` | `distinct_characters`, `specific_character`, `total_clears` | `distinct_characters` |
| `goal_character_count` | 1..17 (and ≤ the included actor count) | `3` |
| `goal_specific_character` | any actor or `random` | `random` |
| `goal_clear_count` | 1..99 | `3` |
| `goal_minimum_difficulty` | `any`, `normal`, `advanced`, `extreme` | `any` |
| `goal_minimum_heat` | 0..100 | `0` |

All six are published in `slot_data.options`. `goal_specific_character` is the
**resolved** actor id for `specific_character` and `0` for the other conditions, so
Universal Tracker and the mod can name the character without re-rolling.

## World: the base completion rule

The generator can only inspect `clear` locations, never a run's mode or Entropy, so it
models only the base condition:

| Condition | Completion rule |
|---|---|
| `distinct_characters` | `goal_character_count` distinct `clear` locations reachable |
| `specific_character` | the goal actor's `clear` location reachable |
| `total_clears` | `min(goal_clear_count, len(clear_locations))` distinct `clear` locations reachable |

The clear locations keep the four-copy `Progressive Zone Access` rule (#140), so the
base rule is always achievable. The mod is authoritative for repeats: the world cannot
see a second run of the same character, so `total_clears` caps at the roster size in the
base rule and the mod counts the selected number of qualified clears.

**Guards** (after the included set is resolved, so they behave identically for
N=17/15/13 and the no-collab shape):

- `goal_character_count` above the included set raises an `OptionError` naming the
  requested count, the included count and the selection options; an ineligible actor
  still names the `dlc_owned`/`include_collab_characters`
  options. It is never silently clamped.
- an ineligible or excluded `goal_specific_character` raises an `OptionError` naming the problem
  pack or `include_collab_characters`.
- `total_clears` has no roster-size guard; the count may exceed the roster.

## Mod: qualification at the clear event

`js/bbee_clear.js` (v4) adds two facts to every completion:

- `heat`: the run's baked Entropy total, read from the server
  `ModelBreedDungeon.Instance.baseInfo.heat` (the object `BreedDungeonEnter`/`initHeatInfo`
  bakes and accumulates). The client `BattleBreedRun.dungeon.baseInfo.heat` copy is only
  populated after a restore, so it is the fallback, not the primary source; the 0..100
  value is the one shown in the Entropy menu, not the 0..10 training level.
  `heatSource=model|run` records which source was used;
- `runId`: `dungeon.baseInfo.seed`, an identity that survives a reload.

`ApClearWatcher` queues every completion in the ledger's `pendingGoalClears` and evaluates
it on a poll once the seed's options are known (so an offline clear is not lost and a
below-filter clear can still be judged). A clear qualifies when:

```text
difficultyRank(run mode) >= difficultyRank(goal_minimum_difficulty) AND run heat >= goal_minimum_heat
```

The game mode ids are not the goal ranks: `EBreedDungeonMode` is None (0), Normal (1),
Advanced/internal Master (2), Easy (3), Extreme/internal Expert (4), while
`ApGoalDifficulty` is the ordered rank Any (0) < Normal (1) < Advanced (2) < Extreme (3).
Easy and an unknown/missing mode are rank Any, so they only qualify for an `any` goal.
The shared `DungeonMode` table (#169) is the only place those ids live; `ApClearPolicy`
maps them to the rank.

### Why the Entropy comes from the server model

The client run object's dungeon is a fresh `STBreedDungeon` created in
`BattleBreedRun.Init()`; `SetStartData` copies the phase/resource/expert fields from the
enter response but never `heat`, and the response has no heat field. `BreedDungeonEnter`
accumulates the total only into the server `ModelBreedDungeon.baseInfo.heat`. A run started
in the current session therefore reported `heat=0` from the client copy and silently failed
`goal_minimum_heat`; only a run restored after a restart had a populated client copy, which
is why the first in-game matrices passed by accident. `heatOf` now reads the server model
guarded by the dungeon id and mode and keeps the run copy as the restore fallback. See
[`docs/discovery/41-run-heat-source.md`](../discovery/41-run-heat-source.md).

A qualifying clear updates the ledger's qualified progress; a below-filter clear is
dropped without touching the goal progress and without affecting its clear location or
rewards. The ordering from #83 is unchanged: the clear location is queued first, the
goal is evaluated on a later poll.

## Ledger

The qualified progress is persisted separately from `clearedActors`:

| Field | Meaning |
|---|---|
| `qualifiedActors` | distinct characters with at least one qualifying clear |
| `qualifiedClears` | monotonic count of qualifying clear events (`total_clears`) |
| `lastGoalRun` | the run identity of the last counted clear |
| `pendingGoalClears` | clears still waiting for the filter decision (bounded to 128) |

A run with a stable `runId` is counted once, and a new run of the same character counts
again for `total_clears`. This build exposes no `dungeon.baseInfo.seed` (discovery 40), so
the JS distinguishes a poll-detected live finish (`adopted=true`, `restored=false`) from a
run already resolved at its first observation (`restored=true`). A live completion always
counts, even for a same-character repeat; a restored run counts only on its first-ever clear
of that actor. The JS run-object `runSeq` dedupes the poll snapshot against the event in one
session. A same-character repeat seen only through the poll across a game restart remains a
known limitation.

A pre-3.2.3 ledger can contain a qualified actor whose adopted first clear was never counted.
On a `total_clears` goal the watcher repairs `qualifiedClears` upward to the declared
distinct qualified-actor count (a lower bound) once, so the lost clear is recovered without
replaying the run.

For a seed whose filters are the default (`any`, 0) the effective qualified set is the
union of `qualifiedActors` and `clearedActors`; that also migrates a save written before
3.1.0, whose ledger only had `clearedActors`.

A clear check the server already has is merged into `clearedActors` on connect (a crash
between the check send and the ledger save). That path has no mode/Entropy, so it can only
restore the **default** goal; with a non-default filter, a crash in that window can lose
that one qualified clear (the clear location itself is already on the server). A new run
counts normally.

## F2 and F1

The F2 Shared tab goal row shows the selected condition, for example:

```text
Goal: 2/5 distinct characters | Any difficulty, min Entropy 0 | Victory not sent
Goal: Clear with Mai Natsume (0/1) | Minimum Advanced, min Entropy 50 | Victory not sent
Goal: 3/10 clears | Minimum Extreme, min Entropy 75 | Victory not sent
```

An `any` seed always uses the "Any difficulty" filter template — including
`goal_minimum_difficulty: any` with a non-zero `goal_minimum_heat`
("Any difficulty, min Entropy 50"); "Minimum Any" never renders.

The character name comes from the seed's own item names, never an actor id. The F1
`clear=` row reports `qualified=N/M`, `goal=<condition>:<progress>/<required>`,
`min=<tier>`, `minHeat=<n>` and the last clear's decision
(`lastClear=actor=… mode=… heat=… qualified=true/false replay=true/false`), and the run
row adds `heatSrc:model|run` next to `heat:`.

## Acceptance

World (pytest, `test_victory_condition.py`):

- [x] the default seed is exactly the historical 3-distinct goal;
- [x] `distinct_characters` at 1, 3 and the included count; N+1 raises `OptionError`
      naming both counts;
- [x] `specific_character` with a base, DLC and collab actor; an unowned DLC or disabled
      collab actor raises; `random` resolves to an included actor and is published;
      exactly one clear with the actor satisfies the goal;
- [x] `total_clears` below, at and above the roster size; the base rule caps at the clear
      locations;
- [x] `slot_data` publishes all six fields, rejects out-of-range/unknown values and an
      ineligible/excluded specific actor, and `restore_slot_data` round-trips the world.

Mod (MSTest):

- [x] `ApGoalPolicyTests`: the mode ranks, the difficulty/Entropy qualification matrix,
      the default-filter migration, the per-condition progress, the four-copy baseline, the
      single-clear first-adopted scenario and the qualified-clear repair lower bound;
- [x] `ApClearPolicyTests`: the winning/resolved rules, the completion key
      (`run:<id>` then `seq:<runSeq>`) and the restored-replay rule;
- [x] `ApLedgerGoalTests`: the pending queue dedupe/bound, distinct/qualified progress
      separation, repeated runs, the first-adopted-clear/replay rule, the monotonic repair
      and the JSON round trip;
- [x] `ApClearJsContractTests`: `runSeq` and `restored` are published in the completion, the
      event and the snapshot, and the adopted/goal facts stay in the JS contract;
- [x] `SlotDataTests`: missing fields default to the historical goal, custom values parse,
      and out-of-contract values are rejected.

In-game matrix (owner):

- [ ] the default seed still wins after 3 distinct clears, any difficulty;
- [ ] N distinct clears (for example `goal_character_count: 1`);
- [ ] a `specific_character` goal with a `random` draw: the F2 row names it, and only
      that character's clear wins;
- [ ] `total_clears` with a repeated character;
- [ ] `goal_minimum_difficulty: advanced`: a Normal clear sends its location but does not
      count; an Advanced/Extreme clear counts;
- [ ] `goal_minimum_heat`: a below-value clear sends its location but does not count; a
      run at/above the value counts (the clear log shows `heatSrc=model`);
- [ ] a reload/restore after a clear does not double-count; victory is sent once;
- [ ] an older 3.0.0 client on a non-default goal warns and keeps the default (expected
      limitation, not a defect).

## Out of scope

New locations/items or zone rules, per-clear rewards, Co-op/Team clears (#48/#83), the
clear detection itself, and the `progressive_entropy` setup (#108/#126).
