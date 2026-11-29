# Discovery 38 — Region graph and access rules

> Issue: [Magelon-png/BBEeArchipelagoMod#38](https://github.com/Magelon-png/BBEeArchipelagoMod/issues/38)
>
> Goal: define the Archipelago **region graph** and the **access rules** for the V1 world so that
> progression spheres are meaningful, the seed stays beatable under the 3-clear victory, and the
> generator can validate the result.
>
> Status: **done (design + measured bands)** — static model + decisions, and the 100-seed
> simulation in §5.7. There is no AP world code in the repository yet, so this document is the
> logic specification for the world. It supersedes the stale context in issue #38 (“10 zones per
> character”, “3 bosses per character”, “3 starting-character options”): the adopted model is
> discoveries 23/24 and the 2026-11-25 starting-character decision.

## 0. Answers at a glance

| Issue question | Answer |
|---|---|
| What is the region model? | **One region per `(character, zone)`** plus shared regions for the shared bosses, mind bands, crystals, tactics and the goal. 17 characters × 6 zones = 102 character regions; the zone-boss checks live in their zone region, not in 136 extra regions. Total ≈ **161 regions** with per-crystal gates, ≈ **120** without. |
| What actually gates access in game? | Character ownership (`BaseActor` item), the five shared `Zone 2..6 Access` items at the phase transition, the difficulty mode (Master/Expert), the ten Progressive Mind Upgrade copies (effective-level cap), the crystal items (conservative logic gate), and a post-clear milestone for tactics. Potentials, traps, filler and DeathLink are **not** gates. |
| Are zones freely selectable? | **No.** A run is a linear phase sequence 1..maxPhase: the player chooses a character and a difficulty, not a zone. To reach zone n, zones 1..n-1 must be completed in the same run. The region graph must chain the six zones per character. |
| How many locations per sphere? | **Sphere 1 is always exactly 3 checks** (starting character zone 1 + its two zone bosses; 1,200/1,200 measured seeds). With the conservative gates adopted here, the goal is reachable at median sphere **11**, p90 **16**, p95 **18**, maximum **22**; all character/zone items at median **18–19**, p95 **24–25**; all locations under `full` at median **20–21**, p95 **26**, maximum **32**. These are the **measured** bands in §5.7; the original §5.2 design targets (goal 6–8, all locations ~15) are not reachable with a solo Archipelago fill and are superseded. |
| Intended early-game choices? | One free starting character (per-slot draw), then the first extra character or `Zone 2 Access` in the first few spheres. There is **no** three-character starting choice; the issue text is stale. Hibiki is a normal character. |
| How does the 3-clear goal interact with access? | Any single character can clear solo on Normal (zones 1–4). The goal requires **three distinct characters**, but all characters share the same `Zone 2/3/4 Access` items. The player repeats the 1→4 route with three characters; the seed does not require three separate zone-access sets. |
| `accessibility`, `progression_balancing`, `local_items`? | Default `accessibility: minimal` until #20 (forced max difficulty); default `full` once #20 is in V1. `progression_balancing: 50`. No default `local_items`/`non_local_items`; expose them normally. `death_link` is supported but not logic. |
| What is the minimal formal rule set? | A small set of generated loops plus five hand-written rule families: character entry, `Zone n Access`, difficulty proxy, mind-copy bands, crystal-item gates, tactics post-clear gate, and the 3-clear goal. Everything else is derived from `BaseActorConf`, the boss table, `ConsciousLevelConf`, the crystal pool and the V1 policy tables. |
| How to validate spheres? | Static count tests, 100-seed generation tests across N=17/15/13, logic-mutation tests, trap/DeathLink independence, manual seed review and the runtime acceptance list in §8. |
| How do traps and DeathLink affect logic? | They **do not**. They are effects with no access rule; a seed must be identical in reachability with traps=0 and DeathLink off. |

## 1. Scope, inputs and corrected model

### 1.1 Inputs

This discovery builds on:

| Topic | Reference |
|---|---|
| Run structure / phase model / zone signal | [07-zone-completion.md](07-zone-completion.md), [24-archipelago-locations.md](24-archipelago-locations.md) |
| Breed mode gate | [02-breed-mode-detection.md](02-breed-mode-detection.md) |
| Character ownership / grant | [03-character-unlock.md](03-character-unlock.md), [05-default-character-unlock.md](05-default-character-unlock.md) |
| Starting character / item list / pool | [23-archipelago-items.md](23-archipelago-items.md) |
| Location list / boss table / mind / crystals / tactics | [24-archipelago-locations.md](24-archipelago-locations.md) |
| DLC entitlement | [21-dlc-entitlement.md](21-dlc-entitlement.md) |
| Story-free lobby / difficulty path | [19-unlock-game-features.md](19-unlock-game-features.md) |
| Item receipt / ledger | [17-item-receipt-idempotency.md](17-item-receipt-idempotency.md) |
| AP client | [22-archipelago-client.md](22-archipelago-client.md) |

### 1.2 Corrected model (supersedes the stale issue text)

| Topic | Stale issue #38 | Adopted model |
|---|---|---|
| Zones per character | 10 | **6** run phases: Normal 4, Master 5, Expert 6 |
| Bosses per character | 3 | **8 zone 1–4 boss checks** (2 possible bosses in each of zones 1–4) |
| Shared bosses | not mentioned | **3** shared checks: Susanoo, Take-Mikazuchi, Izanami |
| Starting character | 3 options | **one per-slot draw** (`slot_data.starting_character`); the other N−1 actors are items |
| Total locations | ~170 | **360** for N=17 (`15 × N + 105`) |
| Item pool | characters, lines, traps, difficulty | **241 definitions / 360 placed copies**; no difficulty items in V1 |
| Victory | 3 character clears | unchanged: 3 distinct character clears |

The issue’s “10 zones per character” would produce a different location count and is rejected by
discovery 24. The issue’s “3 starting-character options” was replaced by the per-slot draw in
discovery 23 §3.2. The issue’s “difficulty starts at max and is lowered by progressive items” is
**#20** and is not part of the current V1 item pool; this discovery treats it as a dependency, not
as an existing item family.

### 1.3 Owner decisions adopted (2026-11-25)

1. The deliverable is a **discovery document**, not production world code.
2. The region graph targets the **current discoveries 23/24**, not the stale issue text.
3. The starting-character model is **one per-slot draw** (`random | <actorId>`).
4. Default `accessibility: minimal` until #20 lands; `full` once forced-max difficulty is
   implemented.
5. Optional checks use **conservative gates**: a crystal location requires its crystal item; the
   tactics thresholds require a post-clear milestone; the mind-level checks follow raw in-game
   progression and open after the first run (copies only cap the effective effects).
6. The graph is generated from a **dynamic entitled actor set** (`N`), excluding unowned DLC.
   ICEY and The Prisoner stay included (verified to start a Breed run).

### 1.4 Out of scope

- Writing the AP world implementation and its `Rules.py`.
- Implementing #20 (forced max difficulty) or the progressive difficulty items.
- Re-deciding #23’s item catalog or #24’s location catalog.
- DLC entitlement discovery (#21) and the runtime character/item application (#3/#5/#23).
- Exact crystal-acquisition and mind-level economy verification; §8 lists these as runtime
  acceptance gaps.

## 2. What the game actually gates

### 2.1 Run shape: a linear phase sequence, not a zone select

A Breed run is a sequence of **depth levels** (`phaseIndex` 1..`maxPhase`). The player chooses a
character and a difficulty; the game chooses the room plan. The phase table is keyed by
`(breedDungeonId, phaseIndex)` and has no actor column, so the six zones are the same for every
character.

| Dungeon | Tag | Mode | `maxPhase` | Notes |
|---|---|---:|---:|---|
| `1000` | newbie | Normal (1) | 4 | first run until `stdTryTimes >= 1`; same zone keys |
| `1001` | single | Normal (1) | 4 | Normal clear ends at zone 4 |
| `1002` | single | Master (2) | 5 | Susanoo on phase 5 |
| `1003` | single | Expert (4) | 6 | Take-Mikazuchi / Izanami on phase 6 |

Consequences for the graph:

- The six zones form a **chain** per character: `Zone 1 → Zone 2 → … → Zone 6`.
- A zone location is one check, independent of difficulty and theme branches.
- Zone 4 is the final phase on Normal; a Normal clear does **not** need `Zone 5 Access`.
- Zone 5 needs Master or Expert; zone 6 needs Expert.
- The first run is the newbie dungeon `1000` (Normal, 4 phases). It uses the same `zone_1..4`
  keys, so it introduces no new locations and no new region.

### 2.2 Character ownership

- Ownership is the presence of a key in
  `ModelPlayerNewBaseActorPack.baseActorPack.dict[actorId]`. `BaseActorConf.unlocked = 1` is not
  ownership.
- A fresh AP save owns zero actors. The starting character is granted from
  `slot_data.starting_character` at the login seam (discovery 23 §3.2; discovery 05 §4.3).
- Every other entitled actor is a `bbee_item_character_<actorId>` item. Receiving it grants the
  actor through the normal `AddResource(BaseActor)` path.
- The world **precollects** the starting actor’s item for logic only; it is never placed. The
  logic therefore starts with exactly one character, and the other N−1 items are in the pool.
- DLC actors are included only when the pack is owned. The world uses the player’s declared
  `dlc_owned` set; the mod validates `SdkManager.IsDlcInstalled` at connect (#21).
- ICEY and The Prisoner are collab characters (`unlockType = 6`, formerly called special
  actors). They are included, and the 2026-11-25
  `BbEeUnlockAllPoc` test confirmed that both can start a normal Breed run. Keep them in the
  entitled set; N stays 17 when every DLC pack is owned.

### 2.3 Zone access items

Five shared progression items gate zones 2–6:

| Item key | Zone | Numeric id |
|---|---|---:|
| `bbee_item_zone_access_2` | 2 | `6206001` |
| `bbee_item_zone_access_3` | 3 | `6206002` |
| `bbee_item_zone_access_4` | 4 | `6206003` |
| `bbee_item_zone_access_5` | 5 | `6206004` |
| `bbee_item_zone_access_6` | 6 | `6206005` |

- Zone 1 is always open.
- One receipt unlocks the zone for **every** character; there is no per-character copy.
- The gate is evaluated at the phase transition: after zone n, before entering zone n+1.
- If the next zone’s item is missing, the mod shows a message, sends the finished zone’s check,
  and calls `BattleBreedRun.Quit(LoseQuit)` instead of loading the locked phase. The run ends with
  a loss, not a clear, and no DeathLink echo.
- A restored run already inside a locked zone ends at the next `breedStageInit`.
- Receiving `Zone 4 Access` without `Zone 2/3` does not bypass the chain; the run ends at the
  first missing zone. The graph must chain the edges, not just require the item at the zone.

### 2.4 Difficulty: the #20 dependency

Native behaviour:

- `Normal` is always available.
- `Master` is added when the heat level is above 0.
- `Expert` is added when the maximum per-actor heat reaches `Misc.heatMisc.expertUnlockHeat`
  (and after a Master win at that heat).
- `BattleUIFinish.GetModeUnlocked` / `HeatUtil.ModeOpen` are the UI gates.

#20’s design (“difficulty starts at maximum and progressive items lower it”) is **not implemented**
and its item list is not part of V1. The region graph therefore needs a switch:

| `difficulty_model` | Master rule | Expert rule | Default accessibility |
|---|---|---|---|
| `native_heat` (default until #20) | any character’s zone 1 is reachable (a run record opens the single dungeons; heat can be gained) | any character’s clear is reachable (conservative proxy for the Master/heat unlock) | `minimal` |
| `forced_max` (after #20) | always available | always available | `full` |

The `native_heat` rules are **conservative logic proxies**, not exact game state: the player can
still reach Master/Expert by playing, but the exact heat thresholds are not modeled. They keep
zones 5/6 and the shared bosses reachable for `full` instead of producing unreachable locations,
while the default remains `minimal` until #20 removes the uncertainty.

> **#20 resolution (2026-11-25):** `forced_max` is a **soft maximum**: the mod adds
> Normal/Master/Expert to `availableMode`, defaults the mode to Expert and locks the **heat**
> (training level + selection) in a read-only menu, but it does **not** force Expert. A clear is
> at the mode's final phase (Normal 4, Master 5, Expert 6); hard-locking Expert would move every
> clear to zone 6 and require `Zone 5/6 Access`, invalidating the `3 characters + Zone 2/3/4`
> goal. The V1 pool has **no difficulty items**; the 10-copy Heat Regulator ladder is V1.1 and is
> `useful`, not logic. See [20-difficulty-model.md](20-difficulty-model.md) §4/§8.

### 2.5 Save-level systems

| System | State | V1 checks | Gate |
|---|---|---|---|
| Mind level | `consciousInfo.level`; effective `min(raw, 5 × copies, 50)` | 50 levels, shared | Progressive Mind Upgrade copies: level n needs `ceil(n/5)` copies |
| Mind crystals | `consciousCrystalPack.dict`; first acquisition | 42 unlocks, shared | Conservative: the matching crystal item (usability is the actual game gate) |
| Tactics | `dungeonInfo.record.blessSelect`; 297 live valid tactics | 10 thresholds (15..150), shared | Conservative: post-clear milestone (collection requires runs) |
| Shared bosses | `bossRecordMap` / room `BossId` | 3, shared | Zone 5/6 access + difficulty |
| Potential lines | offer pool, no persistent unlock | none (items only) | **not** a location gate |

### 2.6 The goal

- A clear is a winning quit (`WinQuit=1` or `Phase6FinalQuit=3`) **and** a finished final phase.
- A Normal clear ends at zone 4 and needs only `Zone 2/3/4 Access`.
- The goal is **three distinct characters cleared**; the shared bosses, zone 5/6, mind, crystals,
  tactics and potentials are not goal requirements.
- Any single character can clear a Normal run solo once the shared `Zone 2/3/4 Access` items are
  owned; the goal is a repetition across three characters, not a requirement that all three play
  different content. This is a V1 milestone decision, not a discovery 38 change.

### 2.7 What is not a gate

- **Potentials** are `useful`; they change the offer pool, not access. Requiring them for
  survivability would make seeds fragile and is explicitly rejected by discovery 23.
- **Traps** are effects; they never gate a location.
- **Filler** is economy/heal; it never gates a location.
- **DeathLink** is an effect; it never gates a location.
- **Currency** (`Item 4001/4091/4092`) is firewalled and is not an AP item or a gate.

## 3. Region graph

### 3.1 Design rules

1. **A region is a set of locations that share one access rule.** Do not create a region per
   location unless the locations genuinely have different gates.
2. **The zone-boss checks share their zone’s gate.** The two bosses in a zone are alternatives in
   one run; both are reachable by repeating runs, so they live in the same zone region. This keeps
   the graph at 6 regions per character instead of 14.
3. **The graph is generated from the entitled actor set N.** Excluded actors contribute no
   character regions and no locations.
4. **Every region edge is one-way.** A run cannot go backwards; a zone chain is not bidirectional.
5. **The graph is generator-side only.** It adds no AP locations, no AP items and no numeric ids.
   The plugin never sees regions; it enforces the same rules through item grants and the zone gate.

### 3.2 Regions

| Region key pattern | Count (N=17) | Contents | Entry |
|---|---:|---|---|
| `Menu` | 1 | no locations | start |
| `char_<actorId>_zone_<n>` | 6N = 102 | zone n + its two zone-boss checks (n=1..4) or zone n only (n=5..6); zone 4 also has the clear | character item for `zone_1`; the previous zone for n>1 |
| `boss_susanoo` | 1 | `bbee_boss_503301` | any character’s zone 5 |
| `boss_expert` | 1 | `bbee_boss_503601`, `bbee_boss_503401` | any character’s zone 6 |
| `mind_band_<k>` | 10 | 5 raw mind levels each (1–5, 6–10, …, 46–50) | post-first-run; copies do not gate the checks |
| `crystal_<crystalId>` | 42 | one crystal unlock check | the matching crystal item + post-first-run |
| `tactics` | 1 | 10 thresholds | post-clear |
| `post_first_run` | 1 | event only | any zone 1 reachable |
| `post_clear` | 1 | event only | any clear reachable |
| `victory` | 1 | event only | 3 distinct clears reachable |

Count with per-crystal gates: `1 + 102 + 2 + 10 + 42 + 1 + 1 + 1 + 1 = 161`.
Count if all crystals share one region: `120`.

With a dynamic N, the character part is `6N`; the shared part stays 59 (or 18 if crystals share a
region). N=17 → 161; N=15 → 149; N=13 → 137 (with per-crystal gates).

### 3.3 Topology

```text
Menu
├── char_A_zone_1 -> char_A_zone_2 -> ... -> char_A_zone_6     (one chain per entitled actor)
│     zone 1..4: zone check + 2 zone-boss checks
│     zone 4:    + clear
│     zone 5/6:  zone check only
├── any char_A_zone_5 -> boss_susanoo
├── any char_A_zone_6 -> boss_expert
├── mind_band_1 -> mind_band_2 -> ... -> mind_band_10
├── crystal_<id>   (one region per crystal, gated by its item)
├── post_first_run (event) -> conditions for crystals / mind
├── post_clear     (event) -> tactics / Expert
└── victory        (event: 3 distinct clears)
```

### 3.4 Why not more granular?

| Alternative | Count | Verdict |
|---|---:|---|
| Region per zone-boss check | 136 | Rejected: both bosses in a zone share the same gate; repeat runs are unlimited. |
| Region per character (all six zones) | 17 | Rejected: the zone chain is a real sequential gate; one region would make zones 2–6 reachable as soon as the character is owned. |
| Region per mind level | 50 | Rejected: the ten 5-level bands are a compact display grouping; they all share the post-first-run rule because raw level drives the checks. |
| Region per crystal | 42 | Adopted only because each crystal has its own item gate; if crystals are ungated, collapse to one region. |
| Region per tactic threshold | 10 | Rejected: the thresholds have no distinct item gates; one post-clear region is enough. |

### 3.5 Absent regions

- If an actor is not entitled (unowned DLC), **omit its six character regions and all 15
  locations**. Do not leave orphan locations behind.
- The shared regions (bosses, mind, crystals, tactics, events) are always present.
- The `starting_character` is always in the entitled set and always has a precollected item.

## 4. Access rules

### 4.1 The rule table

| Edge / region | Rule | Source / rationale |
|---|---|---|
| `Menu → char_A_zone_1` | `has(character_item(A))` | Character ownership; the starting actor’s item is precollected |
| `char_A_zone_n → char_A_zone_n+1` | `has(zone_access(n+1))` | Discovery 23 §3.3; shared across all characters |
| `char_A_zone_4 → char_A_zone_5` | also `can_use_master` | Master/Expert is required for depth 5 |
| `char_A_zone_5 → char_A_zone_6` | also `can_use_expert` | Depth 6 is Expert-only |
| `char_A_zone_n` locations | zone check + two zone-boss checks for n=1..4; zone check only for n=5..6 | Discovery 24 §3/§16 |
| `char_A_zone_4` | also `clear(A)` | Normal clear ends at zone 4 |
| any `char_A_zone_5 → boss_susanoo` | already implied by the zone 5 edge | Susanoo on Master phase 5 or Expert phase 6 |
| any `char_A_zone_6 → boss_expert` | already implied by the zone 6 edge | Take-Mikazuchi / Izanami on Expert phase 6 |
| `Menu → mind_band_1` | `has(progressive_mind_upgrade, 1)` + `can_reach(post_first_run)` | Effective level 0 without a copy |
| `mind_band_k-1 → mind_band_k` | `has(progressive_mind_upgrade, k)` | Level n needs `ceil(n/5)` copies |
| `Menu → crystal_<id>` | `has(crystal_item(id))` + `can_reach(post_first_run)` | Conservative: the item gates usability; the location fires on acquisition |
| `Menu → tactics` | `can_reach(post_clear)` | Conservative: collecting 150 tactics requires runs |
| `Menu → post_first_run` | any `zone_1` location reachable | At least one run is possible |
| `Menu → post_clear` | any `clear` location reachable | A clear is the natural milestone for tactics/Expert |
| `victory` | at least 3 distinct `clear(A)` reachable | The 3-clear goal |

### 4.2 The goal rule

The goal is an **event**, not a location:

```text
victory_reachable(state) =
    count(A in entitled) where state.can_reach_location(clear(A), player) >= 3
```

Because each clear is in `char_A_zone_4`, this is equivalent to:

```text
victory_reachable(state) =
    count(A in entitled with has(character_item(A))) >= 3
    and has(Zone 2 Access) and has(Zone 3 Access) and has(Zone 4 Access)
```

The equivalence is useful for tests: the goal never needs a zone-boss, a shared boss, a mind level,
a crystal, a tactic, a potential line, `Zone 5 Access`, or Expert. The starting character’s
precollected item counts as one of the three.

> **2026-11-29 annotation.** This is the pre-gate design. The implemented zone gates require the
> zone-4 crystal and mind budget (5/10/15 crystals and 1/2/3 Progressive Mind Upgrade copies), so
> the goal does carry that budget even though it still needs no mind-level, crystal or tactic
> *location*; see [`docs/reference/56-mutation-tests.md`](../reference/56-mutation-tests.md).

### 4.3 Difficulty event rules

```text
can_use_master(state) =
    forced_max or can_reach(post_first_run)
can_use_expert(state) =
    forced_max or can_reach(post_clear)
```

- `forced_max` is the `difficulty_model: forced_max` option (#20).
- Under `native_heat`, these are conservative proxies. They do not claim the exact heat
  thresholds; they make the zones reachable after a run/a clear and keep the graph sound.
- `post_first_run` is reachable from the starting character’s zone 1, so it is effectively sphere
  1. `post_clear` is reachable from any zone 4 region, i.e. as soon as a clear is reachable; it
  gates tactics and Expert, never zone 4 itself.
- The region graph must not put `Zone 5 Access` behind `can_use_expert`; it is the other way
  around: the zone 5 edge requires both `Zone 5 Access` and `can_use_master`.

### 4.4 Conservative gates (adopted)

These three families are logical conservatism, not exact game behaviour:

1. **Crystals.** The game fires the location on first acquisition; the crystal item only gates
   usability. The graph requires the item before the location. A player who acquires a crystal
   early still sends the check; AP accepts an early check. The gate spreads the 42 checks across
   the seed instead of dumping them into sphere 1.
2. **Tactics.** The game has no AP item gate; the player collects tactics in runs. The graph
   requires `post_clear` (a real milestone) so the ten thresholds are mid-game. The player can
   still collect tactics earlier; AP accepts the earlier checks.
3. **Mind.** This one is a real gate: the effective level is
   `min(raw, 5 × copies, 50)`. The graph uses `ceil(n/5)` copies for level n.

Document these in the world’s option description so players understand that logic is conservative,
not a bug.

### 4.5 Dynamic N and the item/location budget

The graph is generated from N entitled actors. The location count is:

```text
locations(N) = 15N + 105
```

where 105 = 3 shared bosses + 50 mind levels + 10 tactics + 42 crystals.

The item count must equal the location count. For each excluded actor, remove:

- its **15 locations**,
- its **character item** (the character family is already N−1 placed),
- its **L normal potential-line items** (they are unusable without the actor).

The trap/filler copies absorb the remainder:

```text
T + F = 14N - 122 + E
```

where `E` is the sum of the excluded actors’ normal potential-line counts from
[`23-potential_items.csv`](../data/23-potential_items.csv). If the world leaves an excluded
actor’s potential lines in the pool, the pool no longer matches the locations.

| Entitled actors | Example exclusions | Locations | Character items | Potential lines | Traps + filler |
|---:|---|---:|---:|---:|---:|
| N=17 | none | 360 | 16 | 171 | 116 (61 + 55) |
| N=16 | Ragna (11 lines) | 345 | 15 | 160 | 113 |
| N=15 | Ragna + Jin (11 + 11) | 330 | 14 | 149 | 110 |
| N=13 | 4 unowned DLC (12+9+11+10 = 42) | 300 | 12 | 129 | 102 |

The default trap/filler split (61/55) is scaled by the same percentage; it is not a logic gate.
The starting actor’s potential lines stay in the pool because the actor is owned.

## 5. Sphere model and target distributions

### 5.1 Arithmetic

| Family | Per character | Shared | N=17 |
|---|---:|---:|---:|
| Zones | 6 | — | 102 |
| Zone bosses | 8 | — | 136 |
| Clears | 1 | — | 17 |
| Shared bosses | — | 3 | 3 |
| Mind levels | — | 50 | 50 |
| Tactics thresholds | — | 10 | 10 |
| Crystal unlocks | — | 42 | 42 |
| **Total** | **15** | **105** | **360** |

Goal-minimum progression: **5 placed progression items** (2 character items + `Zone 2`, `Zone 3`,
`Zone 4` Access), plus the free starting character. `Zone 5/6`, `Zone 5/6 bosses`, mind, crystals
and tactics are optional for the goal.

### 5.2 Target bands (original design, superseded by §5.7)

> **Superseded 2026-11-25.** The table below is the original design target, kept for history.
> The 100-seed simulation in §5.7 replaced it with measured bands. Do not tune the world to
> these numbers.

| Sphere | Target checks | What should be true |
|---|---:|---|
| 1 | 3 | starting character; zone 1 + its two zone bosses |
| 2–3 | 10–25 | first extra character and/or `Zone 2 Access`; first crystal/mind items |
| 4–6 | 25–45 | 2–3 characters; `Zone 3/4 Access`; first clear approach |
| 6–8 | goal reachable | 3 characters + `Zone 2/3/4 Access`; victory event reachable |
| 7–10 | 40–60 | remaining characters; tactics (post-clear); mind bands; crystals |
| 11–15 | 20–40 | `Zone 5/6`, shared bosses, last mind/crystal/character tail |

These are **design targets**, not hard requirements. The generator-side tests should assert:

- no empty sphere before the goal;
- the goal is reachable by sphere 8 (target; a warning if later);
- all `N − 1` character items and the five zone-access items are reachable by sphere 12
  (target);
- all `15N + 105` locations are reachable by sphere 15 under `full` (target);
- no progression item is placed in a location that is unreachable under the same logic.

The exact bands will be tuned after the first 100-seed simulation. The important properties are
the *ordering* (zone access before the deeper zones, characters before their locations, mind copies
before the bands, a clear before tactics/Expert) and the *shape* (no single 100-check sphere, no
long linear tail).

### 5.3 Rejected: honest reachability for crystals/tactics

If crystals and tactics are modeled as reachable as soon as a run is possible, sphere 1 contains:

```text
3 (starting char zone 1 + 2 bosses) + 42 crystals + 10 tactics = 55 checks
```

That is a wide, mostly optional sphere and gives 52 useful items before the first character choice.
It is not wrong, but it is poor pacing and makes the early spheres dominated by non-progression
checks. The conservative gates in §4.4 are adopted instead. The player can still check earlier
than logic; the logic is not a prohibition.

### 5.4 Why the late game is not a linear slog

- The 16 character items can be acquired in **any order**; each adds 15 checks and a new
  character, so the player has a choice of what to play next.
- The `Zone 2/3/4 Access` items are shared; once the three are owned, every character can clear
  Normal. The fixed sequence is only the zone chain inside one run.
- Crystals are spread by their 42 item gates; mind is spread by ten bands; tactics is a mid-game
  block; shared bosses are optional Expert/Master content.
- The only unavoidable repetition is the 3-clear goal: the player repeats zones 1–4 with three
  characters. That is a V1 milestone decision; if it feels too repetitive, a future issue can
  change the goal (e.g. require different difficulties or per-character zone goals), but #38 must
  not silently change it.
- **Measured (§5.7):** this shape holds, but the tail is longer and wider than assumed: the
  median is 20–21 check spheres, the maximum is 32, and a single late sphere can contain 100+
  optional checks. It is not a three-sphere linear slog; it is a broad collection tail.

### 5.5 Early-game choices

- **Sphere 1:** exactly one character (the starting actor). There is no “3 starting options”
  model; the choice is which run to play, not which character to unlock.
- **Spheres 1–4:** the player sees an additional character or `Zone 2 Access` in 42% of seeds by
  sphere 1, 69% by sphere 2, 86% by sphere 3 and 90% by sphere 4 (measured, §5.7). The fill
  cannot guarantee a specific item in a specific sphere.
- **Goal:** the player needs two more characters plus `Zone 2/3/4 Access`; the world should not
  require a specific character. The starting actor is always usable. The measured goal is
  median sphere 11, p90 16, not 6–8.

### 5.6 Feasibility check against the #23 pool

- Locations: 360; placed items: 360. The region graph adds or removes neither.
- The goal needs **5 placed progression items**; the pool has **N−1 character items + 5 zone
  access** (21 for N=17), so the goal can be satisfied with a subset. The other progression items
  are optional but reachable.
- Sphere 1 has 3 checks; those three items can be any of the pool. The first extra character or
  `Zone 2 Access` can appear in sphere 2 if the fill places it there. The pool has 360 slots, so
  there is no count shortage.
- The optional families have exactly the counts the bands assume: 42 crystal items/locations,
  10 mind copies/50 levels, 10 tactics thresholds (297 live valid tactics), 136 zone-boss checks,
  171 potential lines, 61 traps and 55 filler.
- The only feasibility risk is a **circular placement** (a goal item behind the goal) or a
  progression item in an unreachable branch. The graph is acyclic, and AP fill’s logic prevents
  the circle; the generation tests in §8.2 assert it.
- The target bands are a **fill-quality** goal, not a pool-count constraint. The 100-seed
  simulation is the check; this section only proves the pool is large enough to satisfy them.

### 5.7 Measured sphere distribution (2026-11-25)

The design targets above were measured with the real Archipelago 0.6.8 generator, fill and
sphere code. The harness is [`tools/seed_simulation/`](../../tools/seed_simulation/README.md);
the per-seed data is
[`docs/data/38-seed_simulation.csv`](../data/38-seed_simulation.csv).

> **2026-11-29 annotation.** The production world (`worlds/bbee`), measured with the production
> acceptance matrix (610 rows: 6 configs × 100 seeds + two `trap0` spot checks of 5 seeds, plus
> 8 determinism re-generations), shows goal p50=5, p90=7, p95=8, max=10 (full; minimal differs
> only in p95=7) and sphere 1 = 3 checks in every row. The measurement was refreshed for the
> 1.2.0 catalog, which adds the #117 crystal zone rules and drops four locations (#115/#116).
> The reference-simulator bands below are the historical baseline; see
> [`docs/reference/55-generation-tests.md`](../reference/55-generation-tests.md).

Method:

* 12 configs: `N=17/15/13 × accessibility=full/minimal × difficulty_model=native_heat/forced_max`.
* 100 fixed seeds per config (`1..100`), 1,200 generations total.
* `progression_balancing: 50`, `trap_percentage: 53`, `death_link: false`,
  `include_collab_characters: true`.
* The reference world implements §3/§4/§7.1 and the 3-clear completion rule. It is a
  simulation reference, not the production apworld.
* The command is reproducible byte-for-byte: the runner pins `PYTHONHASHSEED=0`, and the
  reference world uses event items (`Post First Run`, `Post Clear`) instead of
  `state.can_reach(...)` inside entrance rules. That second detail matters: an entrance rule
  that calls `can_reach` without AP indirect conditions produced run-order-dependent fills.

#### 5.7.1 Hard assertions

| Assertion | Result |
|---|---|
| Generation/fill completes | **1,200/1,200** |
| `item_count == location_count` | **1,200/1,200** |
| `full`: every location reachable | **600/600**, unreachable = 0 |
| `full`: no progression item in an unreachable location | **600/600**, 0 |
| `minimal`: goal reachable | **600/600** |
| No empty sphere before the goal | **1,200/1,200** |
| Sphere 1 is exactly 3 checks | **1,200/1,200** |
| `trap_percentage=0` + `death_link=false` keeps `full` reachability | **10/10** spot check; no rule references a trap/filler/DeathLink item |
| Unentitled DLC is never the starting character | N=13/15 starts contain no unowned DLC actor |

Under `minimal`, Archipelago deliberately stops protecting advancement items once the goal is
reachable. **512/600** minimal rows contain at least one progression item in an optional,
unreachable location. That is correct AP minimal semantics, not a graph error; it is a hard
failure only under `full`.

#### 5.7.2 Sphere statistics

Values are `min / median / p90 / p95 / max` over the 200 seeds per `(N, accessibility)` cell
(the two difficulty models are pooled; see §5.7.3 for the comparison).

| Config | Goal sphere | Check spheres | First char/zone item | Last char/zone item |
|---|---|---|---|---|
| N=17 `full` | 5 / 11 / 16 / 18 / 22 | 14 / 21 / 25 / 26 / 32 | 1 / 2 / 4 / 5 / 9 | 11 / 19 / 23 / 25 / 30 |
| N=15 `full` | 5 / 11 / 15 / 17 / 20 | 12 / 20 / 25 / 27 / 32 | 1 / 2 / 3 / 5 / 6 | 9 / 18 / 22 / 24 / 30 |
| N=13 `full` | 4 / 10 / 16 / 16 / 19 | 12 / 20 / 24 / 25 / 27 | 1 / 2 / 4 / 5 / 9 | 10 / 17 / 21 / 22 / 24 |
| N=17 `minimal` | 5 / 11 / 15 / 17 / 20 | 7 / 17 / 22 / 23 / 32 | 1 / 2 / 4 / 5 / 9 | 5 / 15 / 20 / 21 / 30 |
| N=15 `minimal` | 4 / 11 / 15 / 16 / 20 | 9 / 17 / 22 / 24 / 27 | 1 / 2 / 3 / 5 / 6 | 7 / 14 / 20 / 21 / 24 |
| N=13 `minimal` | 4 / 10 / 15 / 16 / 21 | 9 / 16 / 22 / 23 / 26 | 1 / 2 / 4 / 5 / 9 | 6 / 13 / 18 / 21 / 22 |

Goal pass rates against the old targets:

| Target | `full` | `minimal` |
|---|---:|---:|
| goal ≤ 8 | **26%** | **29%** |
| goal ≤ 12 | 68% | 73% |
| goal ≤ 16 | 93% | 95% |
| goal ≤ 18 | 98% | 98% |

The first extra character or zone-access item is early in practice: 42% by sphere 1, 69% by
sphere 2, 86% by sphere 3, 90% by sphere 4 and 98% by sphere 6. The old “spheres 2–3” early-game
expectation is therefore correct; the old **goal** expectation is not.

#### 5.7.3 Per-sphere shape and difficulty model

Per-sphere check counts under `full`, pooled over all N and both difficulty models
(`min / median / max` across the 600 seeds that reach the sphere):

| Sphere | min | median | max |
|---:|---:|---:|---:|
| 1 | 3 | 3 | 3 |
| 2 | 1 | 3 | 15 |
| 3 | 1 | 4 | 24 |
| 4 | 1 | 5 | 28 |
| 5 | 1 | 6 | 35 |
| 6 | 1 | 6 | 46 |
| 7 | 1 | 6 | 81 |
| 8 | 1 | 9 | 92 |
| 9 | 1 | 11.5 | 70 |
| 10 | 1 | 13 | 86 |
| 11 | 1 | 16 | 106 |
| 12 | 1 | 20 | 79 |
| 13 | 1 | 22 | 88 |
| 14 | 1 | 23 | 80 |
| 15 | 1 | 23 | 85 |
| 16 | 1 | 22.5 | 89 |
| 17 | 1 | 20 | 87 |
| 18 | 1 | 19 | 78 |
| 19 | 1 | 18 | 107 |
| 20 | 1 | 16 | 111 |

The largest late sphere is 115 checks. The early spheres are small (median 3–6 through sphere
7), so the §5.2 concern about a wide sphere 1 is solved. The late tail is wide rather than
linear: once the 42 crystal items, the 10 mind copies and the remaining character items are in
play, a single sphere can contain 100+ checks. Those are optional cleanup checks after the goal,
not progression blockers. If that shape becomes a pacing problem, it is a #24 tail question
(crystal/mind location count), not a §3 access-rule change.

`forced_max` versus `native_heat` makes no material difference to the goal or the check-sphere
count: the medians are identical, and the maxima differ by one sphere or less. `forced_max`
only makes zones 5/6 reachable from the start; it does not pull the goal earlier. `N` matters
proportionally: N=13 is about one sphere earlier at the median than N=17 because it has 60 fewer
locations.

Progression balancing does **not** explain the goal band. In a single-player multiworld,
`Main.main` skips `balance_multiworld_progression`; even when it runs, `Fill.py` only considers
items whose `location.player != item.player`. A solo BBEe slot is therefore a no-PB baseline. In
a real multiworld, PB can pull BBEe items that landed in *other* worlds earlier, but it cannot
move BBEe items within the BBEe world. The measured bands are the conservative solo case.

#### 5.7.4 Measured bands that replace §5.2

| Property | Old §5.2 target | Measured | Proposed band |
|---|---|---|---|
| Sphere 1 size | 3 | 3 in 1,200/1,200 | **keep 3** |
| First extra character / `Zone 2 Access` | spheres 2–3, 10–25 checks | p50 sphere 2, p90 sphere 4, p95 sphere 5 | **by sphere 5 (≥95%)** |
| Goal reachable | ≤ 8 | p50 11, p90 16, p95 18, max 22 | **by sphere 16 (≥90%); ceiling 24** |
| All character/zone-access items | ≤ 12 | p50 18–19, p90 21–23, p95 24–25, max 30 | **by sphere 24 (≥94%)** |
| All locations, `full` | ≤ 15 | p50 20–21, p90 24–25, p95 26, max 32 | **by sphere 26 (96% pooled; 94–99% per N); ceiling 32** |
| `minimal` unreachable locations | not specified | median 79–112, max 260–302 | **`full` is the completionist default**; `minimal` is goal-rush only |
| Empty sphere before goal | none | 0/1,200 | **keep** |

The old §5.2 “goal by sphere 6–8” and “all locations by sphere 15” targets are **replaced**;
they are not achievable with a realistic Archipelago fill in a solo slot. The graph and rules
are not the cause: `full` reaches every location, no progression item is stranded, sphere 1 is
exactly three checks, and the early-game character/zone item timing matches the design. Only the
late-game timing was optimistic.

#### 5.7.5 World contract discovered by the simulation

The catalog classifies the Progressive Mind Upgrade and the 42 mind crystals as `useful`.
Archipelago's `CollectionState` only collects items whose classification contains `progression`
(`Item.advancement`), and `accessibility: full` only protects advancement items during fill. If
those families stay `useful`, their locations cannot be guaranteed under `full`. The reference
world classifies them **`progression | useful`**. The catalog labels do not change; the world
must override the classification (or the catalog must add `progression` for these families).

No other rule/catalog row failed. The 100-seed run found no unreachable location under `full`,
no count mismatch, and no missing goal.

## 6. Options and defaults

| Option | Default | Meaning / notes |
|---|---|---|
| `accessibility` | `minimal` under `native_heat`; `full` under `forced_max` | `full` requires all `15N + 105` locations reachable. `minimal` only guarantees the 3-clear goal. #20 is the dependency for a trustworthy `full`. |
| `progression_balancing` | `50` | AP standard; controls how strongly progression items are pulled early. Expose 0–99. |
| `local_items` | empty | No item must be local. Characters can be placed in other worlds. |
| `non_local_items` | empty | No item is forced out. Forcing characters out adds multiworld dependency but is allowed. |
| `starting_character` | `random` | `random \| <actorId>`; the actor must be in the entitled set. Owned by #23 §3.2. |
| `dlc_owned` | empty YAML list; the player declares the DLC packs they own | The world excludes unowned DLC actors and their 15 locations. The mod validates at connect (#21). Player-facing YAML UX (confirmed 2026-11-25). |
| `include_collab_characters` | `true` (verified 2026-11-25) | Both ICEY and The Prisoner start a normal Breed run, so they stay in the entitled set. Formerly `include_special_actors`; the option remains as an escape hatch if a future build changes that. |
| `difficulty_model` | `native_heat` | `native_heat` uses the post-first-run/post-clear proxies; `forced_max` is #20 and makes Master/Expert available from the start. |
| `death_link` | `false` (confirmed) | Standard AP option; supported by the mod. It never affects logic. |
| `trap_percentage` | fixed V1 split (61 traps / 55 filler) | Optional later; reweights traps vs filler. It never affects logic. |
| goal | fixed 3 distinct clears | Not an option in V1; changing it is a separate milestone. |

### 6.1 Accessibility semantics

- `full`: every location in the graph must be reachable after all items are placed. With dynamic N,
  “every location” means `15N + 105`.
- `minimal`: only the `victory` event must be reachable. Optional checks may be unreachable in a
  particular seed (for example, if a crystal item lands in a zone 5 location and the player never
  plays Expert).
- The world should reject `full` with `difficulty_model: native_heat` only if the runtime team
  decides the heat proxy is too weak. The proxy is conservative but not an exact proof; `minimal`
  is the safe default until #20.

### 6.2 Why no difficulty items

The current V1 item pool has no difficulty items. #20 is now a discovery (2026-11-25) and keeps
them out of V1: the 10-copy Heat Regulator ladder is V1.1, `useful`, and not a location gate, so
the V1 sphere model is unchanged. If the ladder is enabled, its 10 copies replace 10 traps and
the dynamic-N budget becomes `T + F = 14N − 132 + E`; see
[20-difficulty-model.md](20-difficulty-model.md) §8. The `difficulty_model` switch remains the
only #20 hook in this document.

## 7. Minimal formal rule set

### 7.1 Generation shape

```python
entitled = entitled_actors(dlc_owned, include_collab_characters)  # N
zones = [1, 2, 3, 4, 5, 6]

menu = Region("Menu", player, multiworld)

# One chain per character.
for actor in entitled:
    for n in zones:
        region = Region(f"char_{actor}_zone_{n}", player, multiworld)
        region.locations.append(zone_loc(actor, n))
        if n <= 4:
            region.locations.extend(zone_boss_locs(actor, n))  # two
        if n == 4:
            region.locations.append(clear_loc(actor))
        parent = menu if n == 1 else prev_region
        connect(parent, region, rule=zone_entry_rule(actor, n))
        prev_region = region

# Shared regions.
susanoo = Region("boss_susanoo", player, multiworld)
susanoo.locations.append(shared_boss_loc(503301))
for actor in entitled:
    connect(zone_region(actor, 5), susanoo, rule=lambda state: True)

expert = Region("boss_expert", player, multiworld)
expert.locations += [shared_boss_loc(503601), shared_boss_loc(503401)]
for actor in entitled:
    connect(zone_region(actor, 6), expert, rule=lambda state: True)

# Mind bands, crystals, tactics, events, victory...
```

The only hand-written families are:

1. `zone_entry_rule(actor, n)`:
   - n=1: `state.has(character_item(actor))`
   - n=2..4: `state.has(zone_access(n))`
   - n=5: `state.has(zone_access(5)) and can_use_master(state)`
   - n=6: `state.has(zone_access(6)) and can_use_expert(state)`
2. `can_use_master` / `can_use_expert` (§4.3).
3. Mind band rule: `state.has(mind_upgrade, k)`.
4. Crystal rule: `state.has(crystal_item(id)) and can_reach(post_first_run)`.
5. Tactics rule: `can_reach(post_clear)`.
6. Victory rule: `sum(can_reach(clear(a)) for a in entitled) >= 3`.

Everything else (character list, zone count, boss pairs, crystal list, line counts) is derived.

### 7.2 Data sources

| Data | Source | Use |
|---|---|---|
| Entitled actors (N) | `BaseActorConf` minus unowned DLC / unusable collab characters | character regions, character items, clears |
| Zone count | `BreedDungeonPhaseConf` / V1 policy | 6 zones |
| Zone bosses (8) | `docs/data/24-zone_bosses.csv`, `SceneStageBase` | zone 1–4 boss checks |
| Shared bosses (3) | discovery 24 §4.1 | zone 5/6 boss checks |
| Mind levels | `ConsciousLevelConf` / V1 policy cap 50 | 10 bands × 5 |
| Crystals | `docs/data/23-mind_crystals.csv` | 42 item/location pairs |
| Tactics | `BlessConf` live valid count / V1 policy | 10 thresholds |
| Potential lines per actor | `docs/data/23-potential_items.csv` | dynamic-N item budget |
| Zone access items | discovery 23 §3.3 | 5 shared items |

### 7.3 Slot data and wire contract

The region graph is **generator-side**; it adds nothing to the wire:

- No new AP item ids.
- No new AP location ids.
- No new `slot_data` fields required by #38; `starting_character`, `characters`,
  `dlc_characters`, `item_ids`, `location_ids`, `trap_items` and `zone_access_items` are owned by
  #23/#21/#24.
- The mod does not receive the region graph. The access rules are enforced by the item grants and
  the zone-transition gate; the graph is only how the generator decides reachability.

## 8. Validation plan

### 8.1 Static/unit tests

1. Every location in `docs/data/24-location_catalog.csv` is assigned to exactly one region.
2. `len(locations) == 15N + 105` for N=17/15/13.
3. `len(item_pool) == len(locations)` after the dynamic-N adjustment.
4. Each entitled actor has exactly 6 zone regions and 15 locations:
   - zones 1–4: 3 locations each (zone + 2 bosses);
   - zones 5–6: 1 location each;
   - zone 4: +1 clear.
5. 42 crystal regions/locations; 10 mind bands × 5; 10 tactics; 3 shared bosses.
6. No region is empty except the event regions; no location is unassigned.
7. No access rule references a trap, filler or DeathLink item.

### 8.2 Generation tests

For each configuration `(N=17, 15, 13) × (accessibility=full, minimal)`, generate at least 100
seeds and assert:

1. `full`: all `15N + 105` locations are reachable.
2. `minimal`: the `victory` event is reachable.
3. No empty sphere before the goal.
4. The goal sphere is within the measured band in §5.7 (target ≤ 16 for ≥ 90% of seeds; the
   original ≤ 8 target is superseded).
5. All character items and zone-access items are reachable by sphere 24 (target ≥ 94% of seeds;
   the original 12 target is superseded).
6. All locations are reachable by sphere 26 (measured 96% pooled, 94–99% per N; the original
   15 target is superseded).
7. No progression item is placed in an unreachable location under `full`. Under `minimal`,
   record the count; AP deliberately allows optional progression in unreachable locations.
8. Sphere sizes are within the §5.7 bands; report the distribution and do not fail on a single
   outlier. The late tail can exceed 100 checks in one sphere.
9. A seed with `trap_percentage=0` and `death_link=false` has the same `full` reachability as
   the default.

**Measured 2026-11-25:** 1,200/1,200 generations; assertions 1, 2, 3, 7 and 9 pass. The
original 4–6 targets fail at the stated rates, which is why §5.7 replaces them. See
[`tools/seed_simulation/README.md`](../../tools/seed_simulation/README.md).

### 8.3 Logic mutation tests

| Mutation | Expected |
|---|---|
| Remove any one of `Zone 2/3/4 Access` | No clear/zone 4; goal unreachable |
| Remove `Zone 3 Access` only | Zone 4/5/6 and the goal unreachable |
| Remove `Zone 5 Access` | Zone 5/6, Susanoo, Expert bosses unreachable |
| Remove a character item | Its 6 zones + 8 zone-boss checks + clear unreachable; other characters unaffected |
| Remove one Progressive Mind Upgrade | Levels above `5 × remaining` unreachable |
| Remove one crystal item | Its crystal location unreachable |
| Remove `post_clear` (simulate no clear) | Tactics and Expert bosses unreachable |
| Switch `difficulty_model` to `native_heat` | Zone 5/6 still reachable after the proxies; `full` should be reported as best-effort |
| Remove the starting actor’s precollected item | Sphere 1 has no character; `victory` unreachable |

> **2026-11-29 annotation — four rows above are superseded by the implemented, owner-validated
> rules.** The mutation suite that pins the current behaviour is
> [`docs/reference/56-mutation-tests.md`](../reference/56-mutation-tests.md):
>
> * *Remove one crystal item* — no crystal item gates any location under the adopted conservative
>   band rule, so removing one flips nothing.
> * *Remove one Progressive Mind Upgrade* — the mind bands follow the raw-level rule (#77) and
>   copies cap the effective attrs only, so one copy flips nothing. The real boundary is the zone
>   gate: 4 copies open zone 5, 3 do not.
> * *Remove `post_clear`* — it gates Tactics and the crystal bands 6-9 only; the Extreme bosses
>   hang off zone 6, not off the clear milestone.
> * *Remove the starting actor’s precollected item* — the 3-distinct-clear goal stays reachable
>   through the N-1 other characters; the mutation loses exactly that actor’s 15 locations.

### 8.4 Manual seed review

- Generate three seeds: N=17 `full`, N=15 `full`, N=13 `minimal`.
- Inspect the spoiler log: sphere sizes, goal sphere, item placement for the 5 goal items.
- Playtest the first two spheres with the starting character and one additional character.
- Playtest a late sphere: zone 5/6, a shared boss, a mind band, a crystal.
- Verify the zone gate force-loss in game (no clear, no DeathLink echo).
- Verify the hero select shows only granted characters and that a character item unlocks its
  regions without a restart.
- Verify the victory event on 3 distinct clears; a single character cannot satisfy it.

### 8.5 Runtime acceptance

| Test | Expected |
|---|---|
| Fresh AP save, connected, `starting_character` granted | exactly one selectable actor |
| Character item received | actor owned and selectable; its 6 zones reachable |
| `Zone 2 Access` missing at the transition | run ends with a loss; zone 2 check not sent |
| `Zone 2 Access` received during a run | gate reads the ledger at the transition; no race |
| Restored run inside a locked zone | ends at the next `breedStageInit` |
| Mind copy received | effective cap rises; new level checks fire in order |
| Crystal acquired without its item | check fires; crystal is not usable (conservative logic may say later) |
| 3rd distinct clear | victory event sent once |
| DLC character whose pack is missing | seed blocked at connect; never substitute |

### 8.6 Not covered by this discovery

- Exact heat thresholds and the native Master/Expert unlock path (#20).
- ICEY/The Prisoner: **verified** on 2026-11-25. The `BbEeUnlockAllPoc` test granted all actors,
  opened the lobby and exercised a Normal Breed run with ICEY `103701` and The Prisoner `103801`;
  both were usable. The POC was removed afterwards.
- Crystal acquisition and mind-level economy are **confirmed reachable**; currency-granting
  useful/filler items are a #23 follow-up, not a #38 region-graph change.
- Multiworld with more than one BBEe slot; the graph is per-player.
- Large seeds with DLC/special exclusions beyond the examples in §4.5.
- A runtime playtest of every sphere band; the 100-seed simulation is the primary evidence.

## 9. Pitfalls

1. **The issue text is stale.** Do not use 10 zones, 3 per-character bosses, or 3 starting
   options. Use discoveries 23/24.
2. **Zone 4 is the Normal final.** A Normal clear needs `Zone 2/3/4 Access`, not `Zone 5`.
3. **Zone access is shared.** One receipt unlocks the zone for every character; do not create
   per-character copies or per-character regions for the same item.
4. **The zone-boss pair is 50/50.** Both bosses in a zone are logically reachable via repeat runs;
   they share the zone region. Do not create 136 regions.
5. **A clear is independent of the shared bosses.** Do not gate the clear on Susanoo,
   Take-Mikazuchi or Izanami.
6. **The clear is in zone 4 and is not its entry condition.** `Zone 4 Access` opens
   zone 4; the clear check lives in the zone 4 region. `post_clear` becomes reachable when
   zone 4 is reachable (the conservative “a clear is reachable” proxy), **not** after clearing
   it, and it gates tactics and Expert only — never zone 4 itself. There is no cycle: the
   graph is `Zone 4 Access → zone 4 → clear check`, not `clear → zone 4`.
7. **Crystal logic is conservative.** The game fires the unlock on acquisition; the item gate is
   for pacing. A player can check earlier than logic; AP accepts it.
8. **Tactics logic is conservative.** There is no AP item; `post_clear` is a pacing proxy, not a
   game prohibition.
9. **Mind is a real cap, not a level grant.** `min(raw, 5 × copies, 50)`; the player still levels
   in game.
10. **Potentials are not gates.** Requiring them for survivability would make seeds fragile.
11. **Traps, filler and DeathLink are not gates.** Any access rule that references them is a bug.
12. **Dynamic N must remove locations and items together.** Excluding an actor removes its 15
    locations, its character item and its L potential lines; the trap/filler count absorbs the
    remainder.
13. **`full` is not trustworthy until #20.** The `native_heat` proxies are conservative but not an
    exact heat model. Default `minimal` until #20; `full` is best-effort before then.
14. **The starting character is not an item.** It is `slot_data.starting_character`; the world
    precollects its item for logic only and the mod grants it at login. Never place it.
15. **No cross-player uniqueness.** Two slots may draw the same starting actor; never assert
    uniqueness.
16. **Region count is not a goal in itself.** The graph is ~161 regions with per-crystal gates;
    collapsing crystals to one region is acceptable if the pacing tests allow it.

## 10. Decision record

### 10.1 Adopted (2026-11-25)

- Deliverable: this discovery document.
- Model: discoveries 23/24 (6 zones, 8 zone-boss checks per character, 3 shared bosses, 360
  locations, one per-slot starting character).
- Starting character: one per-slot draw (`random | <actorId>`).
- Accessibility: `minimal` default until #20; `full` after.

> **2026-11-29 annotation.** The default is now **`full`** (owner decision; V1 ships the
> `normal` difficulty model, so the conservative `minimal` default tied to the difficulty
> proxy is retired). `minimal` remains available for short, goal-focused seeds.
- Optional checks: crystal item, post-clear tactics; mind checks follow raw progression.
- Actor set: dynamic N (exclude unowned DLC and unusable collab characters).

### 10.2 Open

- #20: exact forced-max difficulty and progressive difficulty items.
- Sphere bands: **measured 2026-11-25 (§5.7)**; the original §5.2 targets are replaced.
  Recommended bands: sphere 1 = 3; first extra character/zone item by sphere 5; goal by
  sphere 16 (≥90%); all character/zone items by sphere 24 (≥94%); all locations under `full`
  by sphere 26 (96% pooled, 94–99% per N).
- Goal pacing: **resolved 2026-11-29 — rejected.** The production world measures the goal at
  p50=5 / p90=7 / p95=8 / max=10 (610-row production matrix on the 1.2.0 catalog); the earlier
  median-11 figure was
  the reference simulator's. `early_items` already paces the Zone Access items and reaches
  only the three sphere-1 checks; the custom-fill alternative is not worth its risk. See
  `docs/reference/64-goal-pacing.md`. Not a §3 rule change.
- Late-tail pacing: a single late sphere can contain 100+ checks (crystal/mind cleanup). If
  that is a problem, it is a #24 location-count decision, not an access-rule change.
- Currency-granting useful/filler items for crystal/mind economy: #23 follow-up; the region
  graph only treats them as `useful`/`filler` and does not gate checks on them.

### 10.3 Confirmed (2026-11-25)

- Crystal acquisition and mind-level economy are reachable in practice; currency-granting
  useful/filler items are an optional aid.
- `dlc_owned` is a player-facing YAML option: the player declares which DLC packs they own.
- `death_link` defaults to `false`.
- The starting character remains one per-slot draw (`random | <actorId>`).
- ICEY `103701` and The Prisoner `103801` can start a normal Breed run; they stay in the
  entitled actor set (`include_collab_characters: true`).

### 10.4 Test POC (throwaway, outside the repository)

`BbEeUnlockAllPoc` was built at `/tmp/opencode/BbEeUnlockAllPoc` and installed as
`BepInEx/plugins/BbEeUnlockAllPoc.dll`. It:

- enabled the `Ap/` save namespace (discovery 06), so vanilla saves were untouched;
- skipped the tutorial and opened the lobby;
- patched `GuideUtils.GetTotalBreedTimes` for the mode pedestal;
- granted all 17 `BaseActor` actors, including ICEY `103701` and The Prisoner `103801`;
- added Normal/Master/Expert;
- logged `[UNLOCKALL]` state and exposed **F9** to force the unlock pass.

**Result:** the user test passed on 2026-11-25 — **ICEY and The Prisoner were usable in a
Breed run**. The plugin was removed after the test; the `Ap/` test tree remains a separate
namespace and can be renamed/deleted. The POC is not part of the mod and is not committed.

### 10.5 Next implementation step

The 100-seed simulation is done (§5.7). Create the AP world skeleton from discovery 23
§3.2/§3.3 and this document, implement the rule functions in §7.1, then run the §8.2 generation
tests against the measured bands. The world code is a separate deliverable from this discovery;
the reference implementation in `tools/seed_simulation/bbee_world/` is the starting shape.

## 11. References

- Issue: [Magelon-png/BBEeArchipelagoMod#38](https://github.com/Magelon-png/BBEeArchipelagoMod/issues/38)
- Seed simulation issue: [Magelon-png/BBEeArchipelagoMod#44](https://github.com/Magelon-png/BBEeArchipelagoMod/issues/44)
- Seed simulation harness: [tools/seed_simulation/README.md](../../tools/seed_simulation/README.md)
- Per-seed data: [docs/data/38-seed_simulation.csv](../data/38-seed_simulation.csv)
- Item list: [23-archipelago-items.md](23-archipelago-items.md)
- Location list: [24-archipelago-locations.md](24-archipelago-locations.md)
- Starting character: [05-default-character-unlock.md](05-default-character-unlock.md),
  [23-archipelago-items.md](23-archipelago-items.md) §3.2
- Zone access: [23-archipelago-items.md](23-archipelago-items.md) §3.3
- Character unlock: [03-character-unlock.md](03-character-unlock.md)
- Save isolation: [06-save-isolation.md](06-save-isolation.md)
- Item receipt: [17-item-receipt-idempotency.md](17-item-receipt-idempotency.md)
- AP client: [22-archipelago-client.md](22-archipelago-client.md)
- DLC: [21-dlc-entitlement.md](21-dlc-entitlement.md)
- Difficulty: issue #20
- Derived data: [`docs/data/23-item_catalog.csv`](../data/23-item_catalog.csv),
  [`docs/data/23-potential_items.csv`](../data/23-potential_items.csv),
  [`docs/data/23-mind_crystals.csv`](../data/23-mind_crystals.csv),
  [`docs/data/24-location_catalog.csv`](../data/24-location_catalog.csv),
  [`docs/data/24-zone_bosses.csv`](../data/24-zone_bosses.csv)
