# Goal pacing option (#64)

> Issue: [#64](https://github.com/Magelon-png/BBEeArchipelagoMod/issues/64).
> Status: **design note — owner decision: reject (2026-11-29).** No pacing option,
> `slot_data` field or template change is implemented; the measured bands stand as the
> intended experience. The decision and its rationale are recorded in §4.
>
> Sibling documents: [AP world options](51-apworld-options.md),
> [regions/rules](52-apworld-regions.md), [`slot_data`](63-slot-data.md).
>
> Design references: [discovery 38](../discovery/38-archipelago-regions.md) §5.2
> (superseded targets), §5.7 (measured bands), §10.2 (this open decision);
> [discovery 37](../discovery/37-universal-tracker.md) §1.1, §2.1, §4.1 and §4.2
> (Universal Tracker regeneration); [`tools/apworld/run_generation_tests.py`](../../tools/apworld/run_generation_tests.py)
> (band assertions); Archipelago 0.6.8 `Fill.py` (`distribute_early_items`,
> `distribute_items_restrictive`), `Main.py` (`generate_early` / `priority_locations`
> processing, progression-balancing gate), `Options.py` (`PriorityLocations`).

## 0. Decision in one table

| Mechanism | Can move the goal sphere? | Change to item/location counts? | Universal Tracker risk | Estimated cost | Verdict |
|---|---|---|---|---|---|
| (a) core `early_items` for one drawn extra character | **Only inside sphere 1**, where 3 slots already hold 3 of the 5 `Zone N Access` items | No | Low: fill-only, no logic effect; the draw must still be published if it ever becomes pool-affecting | Small | Measurable, cheap, low ceiling |
| (b) core `priority_locations` | **In practice no**: the priority pass runs from the base state, so only the same 3 locations qualify; it cannot select *which* item | No | Low: fill-only | Small | Does not express the goal |
| (c) start hints (`start_hints`) | **No**: hints are not logic and never change placement | No | None (hints are not part of regeneration) | Smallest | Perception only |
| (d) world-specific fill hook (`fill_hook` / pre-placement) | **Yes, beyond sphere 1** — the only mechanism that can | No, if it only re-places existing pool items | Medium: new world code that must stay deterministic and logic-correct across AP upgrades | Large | Last resort |

The rest of this note explains why the table looks like this and what evidence the owner
should require before accepting any of them.

## 1. Problem statement

### 1.1 The measured goal band versus the original target

Discovery 38 §5.2 targeted "goal reachable by sphere 6–8". That table is marked
superseded (§5.7, 2026-11-25) and must not be tuned against. The numbers that matter are:

| Source | Configuration | Goal sphere min / p50 / p90 / p95 / max |
|---|---|---|
| discovery 38 §5.7.2 (reference simulator, 200 seeds/cell) | N=17 `full` | 5 / 11 / 16 / 18 / 22 |
| discovery 38 §5.7.2 | N=15 `full` | 5 / 11 / 15 / 17 / 20 |
| discovery 38 §5.7.2 | N=13 `full` | 4 / 10 / 16 / 16 / 19 |
| [reference 52](52-apworld-regions.md) §Verification (production world, 600 seeds) | N=17/15/13 `full` | p50 10 / p90 12 / p95 13 / max 16 |
| [reference 52](52-apworld-regions.md) §Verification | N=17/15/13 `minimal` | p50 10 / p90 12 / p95 12 / max 16 |

Two different baselines exist and **must not be mixed**:

* discovery 38 §5.7 was produced by the throwaway reference world in
  `tools/seed_simulation/bbee_world/` (no `early_items`, retired difficulty models,
  pre-1.0.0 zone gates).
* The production world (`worlds/bbee/`) measures **10 / 12 / 13 / 16**, i.e. better than
  §5.7 on every percentile. That improvement has several contributing changes
  (zone-access `early_items`, the 1.0.0 five-crystals/five-levels zone gates, the
  single `normal` difficulty model), and this note does not attribute it to one of them.

Consequence: any candidate below must be A/B-measured against the **current production
matrix**, not against the §5.7 numbers.

### 1.2 Why solo fill has no progression balancing

`Main.py` runs `balance_multiworld_progression` only when `multiworld.players > 1`.
Even when it runs, `Fill.py` only considers a progression item as a swap candidate when
`location.player != item.player`, i.e. it can pull a BBEe item that landed in *another*
world earlier, but it never moves a BBEe item to an earlier location inside the BBEe
world. A single-slot BBEe room is therefore a **no-progression-balancing baseline**, and
`progression_balancing: 50` in the template is inert there. This is documented in
`tools/seed_simulation/README.md` and in §5.7.3.

So "the goal is late" cannot be answered with a common option; it needs a world-side
mechanism.

### 1.3 What already ships, and its hard capacity limit

> **2026-12-01 annotation (#140).** The mechanism analysed in this section was replaced
> when the five `Zone N Access` items became one `Progressive Zone Access` family: the
> world now registers only the **first** copy in `early_items`, and the other four copies
> are normal pool items. The analysis below is kept as the historical input to the #64
> pacing decision.

`worlds/bbee/world.py` `_set_early_items` registers all five `Zone N Access` items in
`multiworld.early_items[player]` with count 1. Archipelago's
`Fill.distribute_early_items` then does the following (0.6.8):

1. Builds `base_state` from `multiworld.state` (which already contains the precollected
   starting-character event) and sweeps the event locations.
2. Moves into `early_locations` **every fill location reachable from that base state**.
3. Removes each `early_items`/`local_early_items` item from the shuffled pool and runs
   `fill_restrictive(..., allow_partial=True)` over `early_locations`.
4. Returns whatever did not fit to the normal pool with the warning
   `Ran out of early locations for early items. Failed to place [...] early.`

In this world the base-reachable location set is **exactly three checks**: the starting
character's zone-1 check and its two zone-1 boss checks. Every other location is behind a
character item, a `Zone N Access` item, a crystal count, a mind copy, `Post Clear` or a
zone-5/6 gate.

Therefore:

* `early_items` is a **sphere-1 lever with three slots**.
* Five items already compete for those three slots, so **two `Zone N Access` items cannot be
  placed by the early pass in any seed** (three slots, five items) and fall back to the
  normal fill. The mechanism is already oversubscribed 5:3.
* Any sixth `early_items` entry does not create capacity; it re-partitions the same three
  slots. Which three of the six land in sphere 1 is decided by the shuffled pool inside
  `fill_restrictive`, i.e. it is seed-dependent (deterministic per seed, not by design).

This is the single most important technical fact for issue #64.

### 1.4 What the goal actually requires

`worlds/bbee/rules.py`: a clear is a zone-4 location, and the zone entries require
`Zone N Access` plus `5 × (N−1)` distinct crystals and `5 × (N−1)` effective mind levels
(`1`, `2`, `3` `Progressive Mind Upgrade` copies for zones 2, 3, 4). The default 3-distinct-clear
goal therefore needs, in the state:

| Family | Pickups |
|---|---:|
| Characters (starting one is free) | 2 |
| `Zone 2`, `Zone 3`, `Zone 4` Access + the fourth copy for the clear (#140) | 4 |
| Distinct mind crystals | 15 |
| `Progressive Mind Upgrade` copies | 3 |
| **Total progression pickups on the goal path** | **23** |

Only 5 of those 23 are character/zone items. The goal depth is dominated by the 15
distinct crystals and 3 mind copies spread over 360 locations, which is exactly why the
median lands near sphere 10–11 and why a mechanism that only moves character/zone items
one step earlier has a small ceiling.

> **2026-12-15:** the zone entry rule now requires only `Progressive Zone Access` copies;
> crystals and Mind Upgrade copies are not goal-path pickups. The 23-pickup table above is
> the historical pre-change analysis.

> These figures are the **1.0.0** analysis. Catalog 1.2.0 retired four locations (356 at
> N=17) and #55 re-measured the production goal at median 6, p95 8, max 10; the mechanism
> analysis below is unchanged. The implemented logic, not this historical table, is the
> acceptance source.

Note for the record: discovery 38 §4.2 states the goal "never needs … a mind level, a
crystal". That equivalence predates the 1.0.0 five-crystals/five-levels zone gates; the
implemented rules do require them. This note follows the code (§5.7.5 already records the
same class of catalog-vs-world correction).

## 2. Candidate mechanisms

### 2.1 (a) AP core `early_items` — the mechanism already in use

**What it is.** `multiworld.early_items[player][item_name] = count` (or
`local_early_items` for "early **and** in this player's world"). Consumed only by
`Fill.distribute_early_items`, before the progression fill.

**How a "pacing character" would be added.** With a new default-off option:

1. Draw the pacing actor from `self.placed_characters` (never the eligible set, so the
   starting character — which is not in the pool — can never be drawn) using
   `world.random` inside `generate_early`, *inside the `if option` branch only*.
2. `self.multiworld.early_items[self.player][data.CHARACTER_ITEM_BY_ACTOR[actor].name] = 1`.
3. Nothing else: the item stays in the pool, counts, classification, regions and rules are
   untouched.

**Expected effect on the band assertions.** The assertions that could move are the loose
bands in `tools/apworld/run_generation_tests.py` `check_hard_assertions`
(`goal median ≤ 16`, `goal max ≤ 32`, `≥85% of goals by sphere 16`, `≥85% char/zone by
sphere 24`, and the `full`-seed sphere-count band):

* **Sphere 1 stays exactly 3 checks** — the count is unchanged; only sphere-1 *content*
  changes.
* **Goal median / p90**: direction is ambiguous in theory, so this needs measurement. The
  argument in favour is real but modest: a second character in sphere 1 immediately opens
  that character's zone 1 (+3 checks in sphere 2), whereas a `Zone 3`/`Zone 4` Access item
  in sphere 1 is inert until the crystal/mind budget is met. The argument against is that
  the character displaces a zone-access item from the three slots, and `Zone 2 Access`
  being pushed out delays the zone chain in that seed. Net: expect **noise around zero,
  plausibly 0–2 spheres**.
* **`≥85% char/zone by sphere 24`**: this band is about the *last* character/zone item,
  not the first, so it should not move.
* **The `full` sphere-count band (≥85% of seeds finished by sphere 26)**: could move by a
  sphere or two in either direction, because sphere-1 content changes the whole cascade.

**Hard invariants.** No mechanism here changes counts or reachability: `item_count ==
location_count` holds (no item added or removed), sphere 1 stays 3, `full` reachability is
preserved because `early_items` still fills through `fill_restrictive` against real rules,
and the 3-clear goal and the zone-access chain are untouched.

**Determinism and Universal Tracker.** `early_items` is fill-time metadata; it is never
read by `create_regions`, `create_items` or `set_rules`. UT's regeneration runs exactly
`generate_early → create_regions → create_items → set_rules` and never runs fill
(discovery 37 §1.1, §2.1), so **the placement produced by `early_items` is invisible to
UT**. The tracking graph stays identical whether the option is on or off.

The constraint is narrower than "the draw must be in `slot_data`": it applies to anything
the draw touches *outside* fill. Today it touches nothing. It still should be published,
for three reasons:

1. the world's own reproducibility contract (discovery 37 §4.1 rule 4: no `random` in a
   logic-affecting decision unless the result is in `slot_data`; keeping the draw visible
   prevents a future edit from quietly making it logic-affecting);
2. the spoiler/debug story (a drawn actor that is neither the starting character nor
   obviously derivable is otherwise invisible);
3. it is the only way a reviewer or a support log can confirm what the option did.

`slot_data.restore_slot_data` is the UT entry point (`worlds/bbee/world.py`
`generate_early` reads `multiworld.re_gen_passthrough[self.game]` first). If the field is
added, restoring it there is a two-line change.

**`slot_data` shape cost.** `validate_slot_data` uses `_require_keys`, which rejects
**unexpected** keys as well as missing ones, and `OPTION_FIELDS` is an exact frozenset.
Adding a key unconditionally therefore changes every payload and breaks "default off =
byte-identical baseline". The clean shapes are:

* publish the field **only when the option is on** and let the validator accept
  present-or-absent (keeps `schema_version` 1 and old seeds valid, keeps the off payload
  byte-identical); or
* bump `schema_version` to 2, which makes the off payload *not* byte-identical and forces
  a mod-side blocking mismatch for older seeds. Not recommended for a pacing feature.

**In multiworld.** `early_items` pulls the item into a BBEe location; if the player forced
that character into `non_local_items`, the locality item rule makes the early placement
fail and the item falls back to the normal pool with a warning. That is graceful, but it
means the option can be a no-op in a multiworld with strict locality settings. The same
applies to the already-shipped zone-access entries.

**Cost.** `worlds/bbee/options.py`, `worlds/bbee/world.py`, `worlds/bbee/slot_data.py`,
`tools/apworld/templates/bbee.yaml`, `worlds/bbee/test/test_options.py`,
`test_rules.py`, `test_slot_data.py`, `docs/reference/51-apworld-options.md`,
`docs/reference/63-slot-data.md`, `worlds/bbee/CHANGELOG.md`, plus the A/B run of
`tools/apworld/run_generation_tests.py` (its YAML writer must be able to set the option).
About 10 files, none of them a new subsystem.

### 2.2 (b) AP core `priority_locations` — the sibling mechanism

**What it is.** `LocationProgressType.PRIORITY` ("prevent these locations from having an
unimportant item"). A world can add to the player option
(`self.options.priority_locations.value |= {...}`, the pattern
`worlds/zillion/__init__.py` uses) or set `location.progress_type` directly.

**What it does differently from `early_items`.** It marks **locations**, not items.
`Fill.distribute_items_restrictive` runs a dedicated priority pass **before** the normal
progression fill: it fills the priority locations from the progression pool (regular
progression first, `deprioritized` items in later retries), then adds them — filled or
not — to the default fill list for the ordinary progression pass. `early_items` says "this
item must be early"; `priority_locations` says "this location must hold *something*
progression".

**Expected effect on the bands.** Essentially none, and for a structural reason:

* The priority pass starts from `sweep_from_pool(multiworld.state, …)`, i.e. the **base
  state** (precollects + start inventory + events). The only locations reachable from that
  state are the same three sphere-1 checks.
* Priority locations deeper in the graph are not reachable yet, so the priority pass skips
  them (`allow_partial=True`); afterwards they are appended to the ordinary fill list,
  where `fill_restrictive` does **not** consult `progress_type` at all. Deep priority
  locations are therefore a no-op.
* On the three sphere-1 locations, priority fill places *whatever progression items it
  happens to pick*, and those three locations are already filled by the `early_items`
  pass before the priority pass runs. So the lever is pre-empted by the mechanism already
  shipped.

`priority_locations` cannot express "the first extra character goes early" because it
cannot choose an item. It also cannot raise the three-slot capacity.

**Hard invariants.** Safe by construction (it only reorders which progression item lands
where): counts, sphere 1, reachability and the goal are unchanged. One edge case:
`Main.py` subtracts `exclude_locations` from `priority_locations` and warns if a
world-forced priority location is excluded; a future `exclude_locations` on one of those
three checks must not crash generation.

**Determinism and UT.** Same as (a): fill-only, invisible to UT, no `slot_data` needed
beyond publishing the option toggle for reproducibility. Determinism is inherited from
AP's fill; the world adds no randomness of its own.

**Cost.** Comparable to (a) minus the draw: option, `world.py`, a location-name helper
(the sphere-1 locations of the *starting* actor depend on the draw: `data.region_zone_name`
plus the two canonical zone-boss keys), template, tests, docs. It is a smaller change with
a smaller — near-zero — payoff.

### 2.3 (c) Start hints (`start_hints`)

**What it is.** An AP common option (`Options.StartHints`, an `ItemSet`) plus the
world-side `Multiworld`/hint machinery: `Main.py` turns each `start_hints` item into a
precollected hint at generation. Hints are a **display** feature; they never enter
`CollectionState` and never influence fill.

**Why it is on the list.** It is the cheapest way to make a late goal feel less random:
the player can be told where the two extra characters and `Zone 2/3/4 Access` are.

**What it can and cannot do.**

* Can: remove the search time for specific *named* items; the hints are free (they do not
  consume hint points) when generated as start hints.
* Cannot: move the goal sphere by even one. The band assertions read `get_spheres()` and
  `has_beaten_game()`, both of which are pure logic over the placement; hints change
  neither.
* Cannot: say "whichever character comes next". `start_hints` names items, so a
  world-side default would have to hint either a drawn actor (deterministic draw) or all
  N−1 characters plus the five zone items — 21 hints at N=17, which is noisy and spoils
  most of the seed.

**Hard invariants.** Untouched. **UT.** Hints are not part of world regeneration; no
`slot_data` field is involved, and `StartHints` is already in the committed template as an
empty list (so the template already documents the manual escape hatch).

**Cost.** Option + `world.py` + template + tests + docs (≈5 files), all small. This is a
UX change, not a pacing change, and it should be decided as such.

### 2.4 (d) A world-specific fill hook

**What it is.** `World.fill_hook(progitempool, usefulitempool, filleritempool,
fill_locations)` is called by `Fill.distribute_items_restrictive` **after**
`distribute_early_items` and before the progression fill, in solo and multiworld alike.
`worlds/witness/place_early_item.py` is the reference precedent (called from
`WitnessWorld.fill_hook` in `worlds/witness/__init__.py`): it selects specific
early items, selects specific early locations, and places them itself (its comment notes
the pool may only be manipulated in `fill_hook`, not in `pre_fill`).

Because the hook sees `fill_locations` before they are filled, a BBEe hook could reach
**beyond sphere 1**: place the drawn character into a location reachable once the zone-1
trio plus a couple of early crystals are owned, and bias the following spheres by walking
a small hand-written schedule (character → `Zone 2 Access` → 3 crystals → 1 mind copy → …).

**Capability versus cost.**

* Capability: the only mechanism that can move goal-critical items into spheres 2–4. It is
  also the only one that can act on the *crystals and mind copies*, which are 18 of the 23
  goal-path pickups.
* Cost: a new world subsystem (~100–200 lines plus tests), a new class of failure
  (schedule vs. `accessibility: full`, `minimal` corrections, multiworld locality),
  a new determinism contract (the hook must use `world.random` only, and its ordering must
  not depend on set iteration), and re-validation on every Archipelago fill change
  (0.6.8 → 0.7 is a stated upgrade risk). Any bug shows up as an unreachable-location or
  fill-error seed, which is a much worse failure than a late goal.
* Determinism/UT: the hook is fill-only, so UT still does not diverge — but every
  placement it makes must still be legal logic, and `full` reachability must survive.
  A schedule that assumes a fixed item order would break as soon as the option set or the
  catalog changes.

**Expected effect.** Potentially the only candidate with a visible band effect (plausibly
1–3 spheres at the median, unproven), at the highest maintenance and correctness cost.
This is why it is a last resort.

## 3. Acceptance constraints from the issue, restated

Any accepted candidate must satisfy all of the following, and each is testable with the
existing suite plus the generation matrix:

| # | Constraint | How it is checked | Note |
|---|---|---|---|
| 1 | The option **default off is byte-identical to the baseline** | Generate the same seed/YAML with and without the option and diff the placement, the sphere metrics **and** the `slot_data` JSON | Rules out an unconditional new `slot_data` key, an unconditional `early_items` entry, and an unconditional `self.random` draw |
| 2 | **No change to item/location counts or to `full` reachability** | `item_count == location_count`, `unreachable = 0`, `progression_unreachable = 0`, `minimal` goal reachable, in `check_hard_assertions` | Nothing in (a)–(d) needs to add or remove an item |
| 3 | **Measured goal distribution improves, and the improvement is documented in discovery 38 §5.7 / §10.2** | 100-seed A/B per config; goal histogram, p50/p90/p95/max and pass rates; update §5.7 with the new measurement and close the §10.2 "Goal pacing" line | "Improves" must be a decision criterion agreed before the run, on the production baseline (10 / 12 / 13 / 16), not on §5.7 |
| 4 | **No silent change to the 3-clear goal or the zone-access chain** | `set_all_rules` completion rule unchanged; `zone_entry_rule` unchanged; `early_items` content is placement only | Precollecting the pacing character, or granting it as an event, would trivialise the goal and is **out of scope** |

Two further constraints follow from the existing project rules:

* The option name, docstring and template comment are **player-facing**: no internal
  `Master`/`Expert` names ([`LEXICON.md`](../../LEXICON.md)).
* Universal Tracker regeneration must stay faithful: anything the mechanism makes
  logic-visible must be restored in `slot_data.restore_slot_data`; anything fill-only must
  be documented as such so a later edit does not turn it into a silent divergence.

## 4. Options for the owner

### A. Reject — keep the measured bands, zero code

The production world already meets every band with headroom (the earlier production
baseline measured goal p50 10 / p90 12 / p95 13 / max 16; the current 610-row production
matrix on the 1.2.0 catalog measures p50=5 / p90=7 / p95=8 / max=10) and sphere 1 is exactly 3 in every seed. The original 6–8 target is explicitly
superseded, and the goal is 23 progression pickups deep because of the zone
crystal/mind budget, not because the fill places characters badly. If the goal still feels
late in play, the honest levers are the zone pacing arithmetic (discovery 38 §4.1) or the
goal definition (discovery 38 §4.2) — both are rule changes explicitly outside #64.

### B. Accept `early_items` for one drawn extra character (smallest real change)

Exactly what it requires:

1. **Option** — a default-off toggle (for example `early_extra_character`) in
   `worlds/bbee/options.py`.
2. **Draw** — in `generate_early`, inside the option branch: `self.random.choice(
   self.placed_characters)`; store it on the world (for example `self.pacing_actor`).
3. **Registration** — `early_items[self.player][character_item_name] = 1`.
4. **`slot_data`** — an **optional** field (for example a `pacing` object with the actor id)
   present only when the option is on; `validate_slot_data` must accept present-or-absent;
   `restore_slot_data` must set `world.pacing_actor`. No `schema_version` bump.
5. **Template** — `tools/apworld/templates/bbee.yaml` entry with a player-facing comment
   (off by default, weighted 50/0 like the other toggles) and the
   `TemplateYamlTest` coverage.
6. **Tests** — early-items content with the option on/off; `slot_data` both shapes;
   baseline equality (off ⇒ no extra `early_items`, no extra key).
7. **Docs** — `docs/reference/51-apworld-options.md`, `63-slot-data.md`, this note's
   status line, `worlds/bbee/CHANGELOG.md`.
8. **Measurement** — the 100-seed A/B below, plus the §5.7 / §10.2 update.

**Evidence to require before accepting B.** A temporary branch that adds only the option
and the `early_items` entry, then `tools/apworld/run_generation_tests.py --seeds 100`
twice (option off, option on) on the same six configs, producing:

* per-config goal histograms and p50/p90/p95/max, compared side by side;
* the pass rates against the same thresholds the script already asserts (median ≤ 16, max
  ≤ 32, ≥85% ≤16, ≥85% char/zone ≤24, ≥85% `full` ≤26);
* `first_char_zone_item_sphere` and `max_char_zone_item_sphere`;
* the hard assertions on both runs (sphere 1 = 3, counts, reachability);
* a determinism re-run of the same seeds (identical CSV) because the mechanism re-partitions
  three slots through AP's shuffle;
* and a note on how often the pacing character actually reached sphere 1 versus falling
  back with the "Ran out of early locations" warning.

Only accept if the goal median **and** the tail improve (or at worst do not regress) in
every config, and if sphere-1 access to `Zone 2 Access` is not measurably worse.

**UT restore requirement for B.** Restore the optional field in `restore_slot_data`.
Strictly, a fill-only draw cannot change UT's graph, but publishing and restoring it keeps
the "no logic-affecting random without `slot_data`" rule intact and makes a future change
safe.

### C. Accept a `priority_locations` variant

Requires the same option/template/test/doc work plus a starting-actor-dependent location
helper, and it can only re-shuffle progression into the same three sphere-1 checks. Given
that those checks are already filled by the `early_items` pass, the expected band movement
is zero. **Evidence to require if the owner still wants it:** the same A/B as B, and an
explicit demonstration of at least one seed where the placement differs from the baseline.
If the A/B is identical (the expected outcome), do not ship it.

### D. Custom fill hook

Accept only with a written schedule, a determinism test, the same A/B, and an explicit
acceptance that the hook is re-validated on every Archipelago fill upgrade. It is the only
candidate with real headroom beyond sphere 1, and also the only one that can introduce
unreachable locations or fill errors if the schedule and the rules drift apart.

### Recommendation (factual, decision left open)

**A (reject) is the defensible default; B is the only mechanism worth a measurement if the
owner wants to act on #64.**

Reasoning:

1. The goal band is not a fill-quality defect: 23 progression pickups are required, 18 of
   them crystals/mind copies, and the measured production band (10 / 12 / 13 / 16 at the
   time of this analysis; the current matrix is 5 / 7 / 7 / 10) already meets every asserted
   threshold. §5.2's 6–8 target is retired by the project's own
   decision record.
2. Every cheap lever is a **three-slot sphere-1 lever**. `early_items` is already
   oversubscribed 5:3, which means the only band a pacing option can plausibly move is the
   goal median, and only by 0–2 spheres — at the cost of displacing an already early zone
   access item in some seeds.
3. `priority_locations` is structurally unable to express the request on this graph, and
   start hints do not touch logic at all.
4. The custom fill hook is the only mechanism with real headroom and the only one with a
   credible correctness risk, so it should not be the first move.

If the owner's goal is "the goal must feel closer", the cheapest honest answer may be to
document the measured band as the intended experience (option A) and revisit the zone
crystal/mind arithmetic as a separate rule-change issue.

### Owner decision (2026-11-29): A — reject

The owner chose **A**. No pacing option is implemented: the `worlds/bbee` options, the item
pool, `slot_data`, the template and the fill are unchanged by #64, and the measured bands
stand as the intended experience.

Why:

1. The premise is gone: the current production acceptance matrix (610 rows at
   `tools/apworld/run_generation_tests.py --seeds 100`, 2026-11-29, 1.2.0 catalog) measures
   the goal at p50=5, p90=7, p95=8, max=10 — earlier than every asserted band, so there is
   nothing "late" left to pace.
2. Every cheap lever is already spent: `early_items` acts only on the three sphere-1 checks
   and is already oversubscribed 5:3 by the five Zone Access items; `priority_locations`
   cannot express the request on this graph; start hints are not logic.
3. The remaining lever (a custom fill hook) is the only one with real headroom and the only
   one with a credible correctness risk, which does not justify rewriting the fill for a
   goal that lands at sphere 5.
4. Goal depth is set by the zone gates (15 crystals + 3 mind copies to reach zone 4), not by
   character placement; changing that is a rule change outside #64.

> **2026-12-15 note.** The zone-entry rule now uses the Progressive Zone Access copies
> alone; the 15-crystal/3-Mind-Upgrade depth above describes the historical pre-change
> graph. See `52-apworld-regions.md` for the current rule.

> **2026-11-30 annotation (#136).** Pacing the Mind-level checks by six zone tiers moved the
> fresh 610-row measurement to goal p50=6 / p90=8 / p95=8 / max=11 (see
> [`55-generation-tests.md`](55-generation-tests.md)). That is still well inside every
> asserted band, so decision A stands; no pacing option is revived.

Discovery 38 §10.2's goal-pacing item is resolved by this decision. The open questions in
§5 are closed with no implementation, and the A/B evidence requirements in §4 are obsolete.

## 5. Open questions for the owner (closed by the decision above)

1. **Decision criterion.** What improvement counts as acceptance — goal median only, or
   also p90/p95 (a shorter tail is what "feels late" usually means)? Please fix this before
   the A/B, otherwise the result is unarguable in both directions.
2. **Scope of the draw.** If B is accepted: should the pacing actor be the *first placed*
   character item the player receives (maximally useful) or a random included non-starting
   actor (simpler, and what `early_items` can actually express)?
3. **Baseline hygiene.** This note cites the production baseline from
   [reference 52](52-apworld-regions.md) (10 / 12 / 13 / 16). Confirm that the A/B may
   re-measure it on `dev` before the change, so the comparison uses one run of one script.
4. **Documentation of the difference.** Should discovery 38 §5.7 gain an explicit note
   that its numbers came from the reference simulator and are superseded as a *baseline*
   by reference 52's production numbers? This note assumes yes but does not edit discovery
   38.
