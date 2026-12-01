# AP world options, entitled set and starting character (#51)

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
| `accessibility` | `full` | `full` guarantees every check in the seed; `minimal` guarantees only the three-clear goal |
| `dlc_owned` | `[]` | player-declared PC DLC packs; valid values: Rachel, Hazama, Bullet, Naoto |
| `include_collab_characters` | `true` | ICEY 103701 and The Prisoner 103801 |
| `difficulty_model` | `normal` | `normal` keeps the Entropy menu yours; `progressive_entropy` (2.1.0) applies the mod-side progressive Entropy setup (#108, #126) |
| `difficulty_unlocks` | `false` | optional mode ladder (2.3.0, #108): `true` starts on `difficulty_unlock_start` and item-gates the other two modes; only valid with `progressive_entropy` |
| `difficulty_unlock_start` | `extreme` | starting mode when `difficulty_unlocks` is on: `normal`, `advanced` or `extreme` |
| `starting_minimum_entropy` | `100` | shared Advanced/Extreme floor before any regulator copy (0..100); only applied with `progressive_entropy` |
| `progressive_entropy_step` | `10` | how much one regulator copy lowers the floor (`10` or `5`); only applied with `progressive_entropy`; the world places `ceil(starting/step)` copies |
| `starting_character` | `random` | or an actor id; resolved in `generate_early` |
| `potential_handling` | `auto_grant` | `add_to_pool` offers received Potential lines; `auto_grant` grants them; never logic |
| `trap_percentage` | `50` | weights traps vs filler; never logic |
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

### Difficulty model

2.1.0/2.2.0/2.3.0 supports two values. By default both keep **Normal**, **Advanced** and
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
  Extreme is selected first, and saving the native Entropy menu below the floor is
  refused. The player can still redistribute the options or make the run harder up to
  the cap.

The two values produce the same locations and logic; the Progressive entropy reduction is `progression` and
never gates a location. See [`57-difficulty-model.md`](57-difficulty-model.md) and
[`108-progressive-entropy.md`](108-progressive-entropy.md).

### Progressive Entropy settings

`starting_minimum_entropy` (`0..100`, default `100`) and
`progressive_entropy_step` (`10` default or `5`) shape the shared Advanced/Extreme floor
for `progressive_entropy` seeds. The floor is `max(0, starting − step × copies)`, and the
world places `ceil(starting / step)` **Progressive entropy reduction** copies (0 copies
when `starting_minimum_entropy` is 0). The default 100/10 preserves the 2.3.0 behaviour
(10 copies, 100 → 0). A `normal` seed ignores both options and keeps the effective
100/10/10 shape.

### Difficulty unlocks

`difficulty_unlocks` (2.3.0, default `false`) is the optional mode ladder and is only
valid with `difficulty_model: progressive_entropy` (a `normal` seed with it on is
rejected with `OptionError`).

- **off**: Normal, Advanced and Extreme are available from the start, exactly like 2.2.0.
- **on**: the player starts with `difficulty_unlock_start` (Normal, Advanced or Extreme;
  default `extreme`). The other two modes are one-copy `progression` items:
  `Normal Mode` (`6207003`), `Advanced Mode` (`6207002`) and `Extreme Mode` (`6207004`).
  The AP clear can be earned on any unlocked mode. Every location stays reachable
  because the start mode is always available and the other two are in the pool.

The non-start items are not in the pool when the option is off, so a default seed's item
set is unchanged.

## Entitled actor set

`N = 17` minus unowned DLC and, when disabled, the two collab characters:

| Owned DLC | Collab | N | Locations |
|---|---|---:|---:|
| all four | yes | 17 | 356 |
| Hazama + Bullet | yes | 15 | 326 |
| none | yes | 13 | 296 |
| none | no | 11 | 266 |

`data.entitled_actors(dlc_owned, include_collab_characters)` is the single source of
truth for the character regions, character items, potential lines and locations
(discovery 38 §4.5). The set can never be empty with valid options; the defensive
`OptionError` still exists because an empty set would make a seed unplayable.

## Starting-character draw

`starting_character: random` is **not** AP's built-in choice resolver. That resolver
can pick an unowned DLC actor, which would either grant content the player does not own
or leave `Zone 1` out of logic. `StartingCharacter` therefore keeps value `0` as a
sentinel:

- `from_text("random")` / `from_any(0)` resolve to the sentinel;
- after class creation, the option lookup is given `0 -> "random"` so the generated
  template still shows `random` and `current_key` behaves like a normal choice;
- `generate_early` draws from the **entitled** set with `world.random`.

Choosing a DLC actor explicitly without its `dlc_owned` entry stops generation with
an error that names the missing pack; the world never substitutes another actor. The
same guardrail applies to ICEY/The Prisoner when
`include_collab_characters` is off. `random` never picks either kind of ineligible
actor. The draw is deterministic for the same `(seed, slot)` and independent across
slots; two slots may draw the same actor (the guarantee is independence, not
uniqueness).

## Starting character is an event, never an item

The starting actor's character item is precollected for logic only:

- `ItemClassification.progression`, `code=None`;
- added with `multiworld.push_precollected`, never to `itempool`;
- never written to `start_inventory`.

The mod grants the actor from `slot_data.starting_character` at the login seam. The
other N−1 entitled actors are normal placed character items. This is the shape
required by Universal Tracker (discovery 37): UT drops coded precollects but keeps
`code is None` events, so the tracker owns exactly the same starting character.

## Base `slot_data`

#51 publishes the base fields: `starting_character`, `characters`, `dlc_characters`,
`options`, `schema_version`, `world_version` and `catalog_version`. `characters`
contains the **N−1 placed** character actors and must not contain
`starting_character` (discovery 23 §10.1). The complete maps, types, validation and
drift rules are in [`63-slot-data.md`](63-slot-data.md).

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

- N=17/15/13 are produced from the documented DLC sets.
- 100 seeds per N never start an unowned DLC actor and always start an entitled actor.
- The same `(seed, slot)` produces the same starting actor; two slots are reproducible
  per slot.
- All four DLC actors without their `dlc_owned` tag raise `OptionError` naming the
  pack; an owned DLC actor is accepted.
- An explicit collab actor with `include_collab_characters: false` raises
  `OptionError`; an (impossible) empty entitled set also raises.
- The starting item is `code=None`, is absent from `itempool`, and `start_inventory`
  stays empty.
- `slot_data` is JSON-serializable and matches the schema test.
- The template covers every option and default.
