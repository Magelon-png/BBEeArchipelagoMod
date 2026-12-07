# AP world options, character sets and starting character (#51)

> Issue: [#51](https://github.com/Magelon-png/BBEeArchipelagoMod/issues/51).
> Status: implemented and verified against Archipelago **0.6.8**.
>
> Sibling documents: [skeleton/catalog](50-apworld-skeleton.md),
> [regions/rules](52-apworld-regions.md), [item pool](53-apworld-items.md),
> [locations](54-apworld-locations.md), [`slot_data`](63-slot-data.md),
> [versioning](versioning.md), [packaging](61-apworld-packaging.md).
>
> Design references: [discovery 21](../discovery/21-dlc-entitlement.md),
> [discovery 23 §3.2](../discovery/23-archipelago-items.md),
> [discovery 37](../discovery/37-universal-tracker.md),
> [discovery 38 §6](../discovery/38-archipelago-regions.md).

## Options

| Option | Default | Notes |
|---|---|---|
| `accessibility` | `full` | `full` guarantees every check in the seed; `minimal` guarantees only the victory goal |
| `dlc_owned` | `[]` | player-declared PC DLC packs; valid values: Rachel, Hazama, Bullet, Naoto |
| `include_collab_characters` | `true` | ICEY 103701 and The Prisoner 103801 |
| `character_selection` | `all` | 4.0.0 (#153): `all`, `random` or `manual`; only narrows the eligible set |
| `character_count` | `17` | how many characters `random` includes, starting character included |
| `character_list` | `[]` | the included characters for `manual`; lowercase keys shared with `starting_character` |
| `difficulty_model` | `normal` | `normal` keeps the Entropy menu yours; `progressive_entropy` (2.1.0) applies the mod-side progressive Entropy setup (#108, #126) |
| `difficulty_unlocks` | `false` | optional mode ladder (3.0.0, #108): `true` starts on Extreme and item-gates Advanced/Normal; only valid with `progressive_entropy` |
| `starting_minimum_entropy` | `100` | shared Advanced/Extreme floor before any regulator copy (0..100); only applied with `progressive_entropy` |
| `progressive_entropy_step` | `10` | how much one regulator copy lowers the floor (`10` or `5`); only applied with `progressive_entropy`; the world places `ceil(starting/step)` copies |
| `starting_character` | `random` | or an actor id; resolved in `generate_early` |
| `potential_handling` | `auto_grant` | `add_to_pool` offers received Potential lines; `auto_grant` grants them; never logic |
| `trap_percentage` | `50` | weights traps vs filler; never logic |
| `victory_condition` | `distinct_characters` | 3.1.0 (#149): `distinct_characters`, `specific_character` or `total_clears` |
| `goal_character_count` | `3` | distinct clears needed; bounded by the included actor count |
| `goal_specific_character` | `random` | the character to clear for `specific_character`; resolved and published |
| `goal_clear_count` | `3` | clears needed for `total_clears`; repeats count (1..99) |
| `goal_minimum_difficulty` | `any` | `any`, `normal`, `advanced` or `extreme`; client-side filter |
| `goal_minimum_heat` | `0` | minimum run Entropy (0..100); client-side filter |
| `death_link` | `false` | standard AP mixin; never logic |

`accessibility` is AP's common option with a default of `full` (owner decision, 2026-11-29);
`minimal` remains available for short, goal-focused seeds.
`difficulty_model` has two values in 2.1.0; both leave the three modes available unless
`difficulty_unlocks` turns on the optional item ladder. `full` is the recommended
accessibility with either.

`potential_handling` is the #138 option and is logic-neutral. `auto_grant` (default)
grants the whole received Potential line to the character starting an individual Mind
Training session, and immediately when the line arrives during one; no Potential rooms
or offers appear. `add_to_pool` follows vanilla progression: each received line becomes
eligible for the session's potential rooms and offers, and selecting it grants only one
level inside the line, not the whole line. Co-op/Team keep `add_to_pool` in V1. The
complete grant behaviour is documented in
[`76-potential-gating.md`](76-potential-gating.md).

### Option groups

The option creator groups the custom options into four sections. The standard AP options
(`accessibility`, `death_link`, `progression_balancing` and the item/location options)
stay in AP's own common sections. The groups live on `BbEeWebWorld.option_groups` and are
exposed through `BbEeWorld.web`, which is the metadata the WebHost option creator reads.

| Group | Options |
|---|---|
| **Characters** | `dlc_owned`, `include_collab_characters`, `character_selection`, `character_count`, `character_list`, `starting_character` |
| **Victory Goal** | `victory_condition`, `goal_character_count`, `goal_specific_character`, `goal_clear_count`, `goal_minimum_difficulty`, `goal_minimum_heat` |
| **Difficulty and Entropy** | `difficulty_model`, `difficulty_unlocks`, `starting_minimum_entropy`, `progressive_entropy_step` |
| **Items and Traps** | `potential_handling`, `trap_percentage` |

### Cross-option dependencies

Every dependent option names its controlling option and the value that makes it invalid
or ignored. Archipelago 0.6.8 does not disable controls conditionally, so the description
is the contract.

| Dependent option | Controlling option | Behaviour |
|---|---|---|
| `difficulty_unlocks` | `difficulty_model` | Only valid with `progressive_entropy`; `normal` stops generation with an `OptionError`. |
| `starting_minimum_entropy` | `difficulty_model` | Only applied with `progressive_entropy`; ignored with `normal`. |
| `progressive_entropy_step` | `difficulty_model` | Only applied with `progressive_entropy`; ignored with `normal`. |
| `goal_character_count` | `victory_condition` | Only used with `distinct_characters`; ignored otherwise. |
| `goal_specific_character` | `victory_condition` | Only used with `specific_character`; ignored otherwise. |
| `goal_clear_count` | `victory_condition` | Only used with `total_clears`; ignored otherwise. |

`goal_minimum_difficulty` and `goal_minimum_heat` are used with every victory condition.
`dlc_owned` and `include_collab_characters` restrict the eligible values of
`starting_character` and `goal_specific_character`, and the upper bound of
`goal_character_count`; they do not disable those options.

### Difficulty model

2.1.0/2.2.0/3.0.0 supports two values. By default both keep **Normal**, **Advanced** and
**Extreme** available from the start, so zones 5 and 6 need only their fourth and fifth
progressive zone copies plus the existing crystal/mind budget, with no difficulty gate.
The retired `native_heat` model and the never-shipped draft name `forced_max` are
rejected.

- **`normal`** (default): the Entropy menu is the player's own choice.
- **`progressive_entropy`** (2.1.0): the same logic, plus the mod-side progressive Entropy
  setup ([#108](https://github.com/Magelon-png/BBEeArchipelagoMod/issues/108),
  [#126](https://github.com/Magelon-png/BBEeArchipelagoMod/issues/126)): the shared
  Advanced/Extreme floor is the 100 cap at 0 **Progressive entropy reduction** copies and drops by one
  step per copy (90, 80, … 0 at 10; #108 2.2.0), the preset is composed to that floor,
  a new save starts on Extreme while an existing save keeps its saved unlocked mode
  (3.2.3, #158), and saving the native Entropy menu below the floor is refused. The
  player can still redistribute the options or make the run harder up to the cap.

The two values produce the same locations and access rules; only the regulator pool (and
therefore the trap/filler split) differs, because a `normal` seed places no regulator
copies (#170). The Progressive entropy reduction is `progression` and never gates a
location. See [`57-difficulty-model.md`](57-difficulty-model.md) and
[`108-progressive-entropy.md`](108-progressive-entropy.md).

### Progressive Entropy settings

`starting_minimum_entropy` (`0..100`, default `100`) and
`progressive_entropy_step` (`10` default or `5`) shape the shared Advanced/Extreme floor
for `progressive_entropy` seeds. The floor is `max(0, starting − step × copies)`, and the
world places `ceil(starting / step)` **Progressive entropy reduction** copies (0 copies
when `starting_minimum_entropy` is 0). The default 100/10 preserves the 3.0.0 behaviour
(10 copies, 100 → 0). A `normal` seed ignores both options, publishes the effective
100/10 defaults, and places **0** copies (#170); those ten slots become traps/filler.

### Difficulty unlocks

`difficulty_unlocks` (3.0.0, default `false`) is the optional mode ladder and is only
valid with `difficulty_model: progressive_entropy` (a `normal` seed with it on is
rejected with `OptionError`).

- **off**: Normal, Advanced and Extreme are available from the start, exactly like 2.2.0.
- **on**: the player starts with **Extreme only**. `Advanced Mode` (`6207002`) and
  `Normal Mode` (`6207003`) are one-copy `progression` items added to the pool, and the AP
  clear can be earned on the easiest unlocked mode. Every location stays reachable
  because Extreme is always available and the clear rule ORs the unlocked modes.

The items are not in the pool when the option is off, so a default seed's item set is
unchanged.

### Character selection

`character_selection` (4.0.0, #153) chooses how many and which eligible characters the
seed includes. Eligibility is unchanged: `dlc_owned` plus
`include_collab_characters` decide which actors can ever be included.

- **`all`** (default): every eligible character is included. A default seed is
  byte-identical to 3.x.
- **`random`**: the world draws exactly `character_count` eligible characters with
  `world.random`. The same seed always produces the same set. A count above the
  eligible count stops generation with `OptionError`; it is never silently clamped.
- **`manual`**: `character_list` is authoritative and `character_count` is ignored. The
  list uses the same lowercase keys as `starting_character` (`ragna`, `noel`, `icey`,
  ...); display names are also accepted. An empty list, a duplicate, an unknown name or
  an ineligible character stops generation with an error naming the problem.

The resolved set drives `regions.py`, `locations.py`, `items.py`, `rules.py` and
`slot_data`; excluded characters contribute no region, zone/boss/clear location,
character item or Potential line. `item_ids` and `location_ids` stay the full 242/356
catalog maps (they are catalog contracts, not per-seed lists). A named
`starting_character` or `goal_specific_character` must be in the included set; `random`
draws from it.

### Victory condition

The victory condition is selectable per slot (#149). The default is byte-identical to the
previous goal: **three distinct clears, any difficulty, Entropy 0**.

| Value | Meaning | Extra option |
|---|---|---|
| `distinct_characters` (default) | Clear with **N different characters**. | `goal_character_count` (1..included, default 3) |
| `specific_character` | **One** clear with a named character. | `goal_specific_character` (actor or `random`) |
| `total_clears` | A number of clears with **no character requirement**; repeated clears of the same character count. | `goal_clear_count` (1..99, default 3) |

The world models the **base** condition only: it counts reachable clear locations (N
distinct, the named actor's clear, or `min(goal_clear_count, clear locations)`). It
cannot see a run's mode or Entropy, so `goal_minimum_difficulty` and
`goal_minimum_heat` are applied by the mod at the clear event. A clear below either
filter still sends its own clear location and every normal reward; it only does not
count towards the goal.

`goal_specific_character: random` draws one included actor in `generate_early` and the
resolved actor is published in `slot_data.options.goal_specific_character`, so the
in-game goal row can name the character. An unowned DLC pack or a disabled collab
character raises an `OptionError` naming the missing option; `goal_character_count`
above the included set raises an `OptionError` naming the requested and included counts
(it is never silently clamped).

See [`149-victory-conditions.md`](149-victory-conditions.md) for the full contract.

## Eligible and included actor sets

`N = 17` minus unowned DLC and, when disabled, the two collab characters:

| Owned DLC | Collab | N | Locations |
|---|---|---:|---:|
| all four | yes | 17 | 356 |
| Hazama + Bullet | yes | 15 | 326 |
| none | yes | 13 | 296 |
| none | no | 11 | 266 |

`data.entitled_actors(dlc_owned, include_collab_characters)` is the **eligibility**
helper: an unowned DLC actor or a disabled collab character can never be included.
`world.eligible_actors` stores that set, and `world.included_actors` is the seed's
resolved subset from `character_selection` (4.0.0, #153). The included set is the single
source of truth for the character regions, character items, Potential lines and
locations; `world.placed_characters` is `included_actors - starting_actor`. The eligible
set can never be empty with valid options; the defensive `OptionError` still exists
because an empty set would make a seed unplayable.

The default `character_selection: all` makes `included_actors == eligible_actors`, so
the table above still describes the default seed. Any subset keeps the
`15N + 101` location shape for its own N.

## Starting-character draw

`starting_character: random` is **not** AP's built-in choice resolver. That resolver
can pick an unowned DLC actor, which would either grant content the player does not own
or leave `Zone 1` out of logic. `StartingCharacter` therefore keeps value `0` as a
sentinel:

- `from_text("random")` / `from_any(0)` resolve to the sentinel;
- after class creation, the option lookup is given `0 -> "random"` so the generated
  template still shows `random` and `current_key` behaves like a normal choice;
- `generate_early` draws from the **included** set with `world.random`.

Choosing a DLC actor explicitly without its `dlc_owned` entry stops generation with
an error that names the missing pack; the world never substitutes another actor. The
same guardrail applies to ICEY/The Prisoner when
`include_collab_characters` is off. An eligible actor excluded by the seed's selection
is also rejected, naming `character_list`/the included set. `random` never picks either
kind of ineligible or excluded actor. The draw is deterministic for the same `(seed, slot)` and independent across
slots; two slots may draw the same actor (the guarantee is independence, not
uniqueness).

## Starting character is an event, never an item

The starting actor's character item is precollected for logic only:

- `ItemClassification.progression`, `code=None`;
- added with `multiworld.push_precollected`, never to `itempool`;
- never written to `start_inventory`.

The mod grants the actor from `slot_data.starting_character` at the login seam. The
other included-minus-one actors are normal placed character items. This is the shape
required by Universal Tracker (discovery 37): UT drops coded precollects but keeps
`code is None` events, so the tracker owns exactly the same starting character.

## Base `slot_data`

#51 publishes the base fields: `starting_character`, `characters`, `dlc_characters`,
`options`, `schema_version`, `world_version` and `catalog_version`. Since 4.0.0
(#153), `characters` is the **included subset minus the starting character**, not every
eligible actor; it must not contain `starting_character`. The three selection options
are published in `options` so the spoiler is auditable and UT restores them. The
complete maps, types, validation and drift rules are in
[`63-slot-data.md`](63-slot-data.md).

## Player template

The committed template is
[`tools/apworld/templates/bbee.yaml`](../../tools/apworld/templates/bbee.yaml). The
player-facing sample is
[`worlds/bbee/docs/bbee-sample.yaml`](../../worlds/bbee/docs/bbee-sample.yaml), shipped
inside the apworld as `bbee/docs/bbee-sample.yaml` and shown in the world page. A test
asserts both cover every option in `BBeeOptions.type_hints` and the intended defaults
(`full` accessibility, `normal`, `random` starting character, `auto_grant` potentials,
50% traps, both collab characters). The `dlc_owned` comment lists the four valid pack
names. A second guard
rejects discovery/verification language and data-internal fields in the option docstrings
and both YAML files, and pins `requires.version`/`requires.game` to
`MINIMUM_AP_VERSION`/`WORLD_VERSION` (#135/#137).

## Verification

- N=17/15/13 are produced from the documented DLC sets; a `random`/`manual` subset
  produces exactly its count (N=1/3/5/13/17 tested) with `15N + 101` locations.
- 100 seeds per N never start an unowned DLC actor and always start an included actor.
- `random` is deterministic for a fixed seed; `manual` is exactly its list.
- An over-large `character_count`, an empty/duplicate/unknown/ineligible
  `character_list`, a named starting or goal character outside the included set, and a
  `goal_character_count` above N all raise `OptionError`.
- The same `(seed, slot)` produces the same starting actor; two slots are reproducible
  per slot.
- All four DLC actors without their `dlc_owned` tag raise `OptionError` naming the
  pack; an owned DLC actor is accepted.
- An explicit collab actor with `include_collab_characters: false` raises
  `OptionError`; an (impossible) empty eligible set also raises.
- The starting item is `code=None`, is absent from `itempool`, and `start_inventory`
  stays empty.
- `slot_data` is JSON-serializable and matches the schema test.
- The template covers every option and default.
