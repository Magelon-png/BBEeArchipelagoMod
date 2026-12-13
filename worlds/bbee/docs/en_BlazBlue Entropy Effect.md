# BlazBlue Entropy Effect

## What is BlazBlue Entropy Effect?

*BlazBlue Entropy Effect* is a side-scrolling action roguelite. The mode this world
randomizes is the **Mind Training session**: you pick one character, play through a chain
of zones made of short rooms, buy upgrades between rooms, and finish with a boss. Between
runs you keep a permanent progression layer called the **Mind**, where you spend currency
to unlock more characters, more upgrade options and more power.

In Archipelago, the things that normally come from playing many runs are shuffled into the
multiworld: character unlocks, the items that let a run go deeper into the zone chain, Mind
upgrades, Mind crystals and potential (move/upgrade) unlocks. The world aims to keep you
playing Mind Training sessions and to open three different characters' goal runs.

## Where is the options page?

The [player options page for this game](../player-options) contains all the options you need
to configure and export a config file. A complete, copy-paste sample is
[`bbee-sample.yaml`](bbee-sample.yaml) and is also shown in
[Getting started](#getting-started).

## What do I need to play?

- **Archipelago 0.6.8.** No other version is supported by this world.
- **The BBEe Archipelago mod**, available at
  <https://github.com/Magelon-png/BBEeArchipelagoMod>. It is a BepInEx plugin for the PC
  version of the game and contains the Archipelago client together with the project
  documentation. The base game alone cannot talk to an Archipelago server.
  Installation and play guides:
  <https://github.com/Magelon-png/BBEeArchipelagoMod/blob/dev/docs/guides/installation.md>
  and
  <https://github.com/Magelon-png/BBEeArchipelagoMod/blob/dev/docs/guides/playing.md>.
- **A generated seed**, from [archipelago.gg](https://archipelago.gg) or any compatible
  Archipelago server. The mod reads the seed's `slot_data` when it connects and uses it for
  every item, location and option, so the same mod build works for every seed.

The mod also checks at connect that the DLC character packs you declared in your YAML are
actually installed, and that the save belongs to the seed and slot you are connecting with.

## What is the goal?

**Three distinct characters cleared**, by default.

The seed owner can change the victory condition:

- **Distinct characters** (default): clear with a set number of different characters.
- **Specific character**: one clear with one named character. A `random` draw is resolved
  when the seed is generated and the character is shown in game.
- **Total clears**: a number of clears with no character requirement, so repeating the
  same character counts.

The owner can also require that a clear meets a **minimum difficulty** (`normal`,
`advanced` or `extreme`) and/or a **minimum Entropy** total (0..100). Those filters only
decide whether a clear counts towards the goal: a clear below them still sends its own
check and rewards.

A clear is a **winning individual Mind Training session that finishes its final phase**.
On Normal a run ends at zone 4, which is the shortest route to a clear; clearing at
Advanced or Extreme also counts for that character, because the run's own final phase is
resolved.

The goal does **not** require zones 5 or 6, the shared bosses, Mind levels, Mind crystals,
tactics or potentials. Those are optional checks that make the seed richer, not a
requirement to finish.

## How does progression work?

### Characters and zones

- **Zone 1 is always open.** Starting a run with a character only needs that character.
- Your slot grants **one starting character** at login. Every other included character is a
  normal item: `Character: <name>`. You cannot start a run with a character you have not
  received.
- The zone chain is **shared by every character** and is earned in order with one item
  family: `Progressive Zone Access` (five copies). Copy 1 unlocks zone 2, copy 2 zone 3,
  and so on: a later zone never opens with fewer copies. The gate is checked at the zone
  transition: if the next copy is missing, the run stops there with a message instead of
  loading the locked zone.
- The **first copy is placed early** in your multiworld; the other four copies are
  normal items you find like any other. The copy count decides the depth: two copies
  cannot open zone 4 without the missing copy.
- The goal path is zones 1–4, and the **clear check needs four copies** (one more than
  entering zone 4): you can win a run with three, but the third clear only counts after
  the fourth copy arrives.
- Zones 2–5 also expect **five Mind crystals and five Mind levels per preceding zone** (5
  for zone 2, 10 for zone 3, 15 for zone 4, 20 for zone 5). Zone 6 needs only its own
  copy.
- **Zone 5 only exists in Advanced and Extreme runs** and ends with Susanoo;
  **zone 6 only exists in Extreme runs** and ends with Take-Mikazuchi and Izanami. Both are
  optional: the fourth and fifth copies exist for completionists and for the three shared
  boss checks.

### Mind, crystals and tactics

- **Mind levels.** The 49 Mind-level checks start at level 2: a new save already begins at
  level 1, so level 1 is not a check. They follow your raw in-game level and are paced with
  the zones: levels 2–9 open once any character has finished a first run, 10–17 need one
  progressive zone copy, 18–25 two, 26–33 three, 34–41 four and 42–50 five.
- **Progressive Mind Upgrade.** Ten copies of this item raise the *effective* Mind level
  used by the game's attributes, slots and effects: each copy is worth five levels, up to
  the cap of 50. Copies are useful everywhere but never gate the Mind level checks.
- **Mind crystals.** 42 crystals are 42 item unlocks and 39 checks: three are granted by NPC
  quests when a save starts and have no check. The checks are grouped in bands of five: the
  first band opens with a first run, the next four bands follow the zone 2–5 pacing above,
  and the remaining bands open after a first clear. A crystal whose in-game unlock needs a
  zone also requires the matching progressive zone copies.
- **Tactics.** Collecting tactics in runs is tracked by ten thresholds: 15, 30, 45, 60, 75,
  90, 105, 120, 135 and 150 collected tactics. They open after a first clear.

### Conservative logic, and checks you get "too early"

The logic follows a path that is always possible, not the exact state of your save. In
practice the game sometimes lets you collect a crystal, a tactic or a Mind level *earlier*
than the logic assumed possible.

That is intentional and harmless. The mod sends **every check you legitimately earn**, so a
check you can do early is yours immediately, whatever the logic thought. The conservative
assumption only protects the other direction: the world never assumes you can do something
before the game allows it.

## What items can I get?

| Item family | Classification | What it does |
|---|---|---|
| `Character: <name>` | progression | Unlocks a character for Mind Training sessions. The starting character is granted at login instead. |
| `Progressive Zone Access` (5 copies) | progression | Each copy unlocks the next zone for every character: copy 1 zone 2, … copy 5 zone 6. |
| `Progressive Mind Upgrade` (10 copies) | progression + useful | +5 effective Mind levels per copy, up to 50. |
| Mind crystals (42) | progression + useful | The crystal unlock itself; also the budget for deep zones. |
| `Potential` (one set per character) | useful | Extra move/upgrade choices for that character; never required for the goal. |
| `Progressive Entropy Reduction` (configured copies) | progression | Lowers the shared Advanced/Extreme Entropy floor by `progressive_entropy_step` per copy, starting at `starting_minimum_entropy`. Defaults: 10 copies, 100 → 90 → … → 0. A `normal` seed places 0 copies. Never required for a check. |
| `Advanced Mode` (option on) | progression | Unlocks Advanced when `difficulty_unlocks` is on. |
| `Normal Mode` (option on) | progression | Unlocks Normal when `difficulty_unlocks` is on. |
| `Escape death` (3 copies) | useful | One extra Escape death at the start of every Mind Training session, for the whole session. |
| `Tactic Rarity` (3 copies) | useful | Each copy raises the minimum tactic rarity the selection screen guarantees. |
| `Trap: Short Debuff`, `Trap: Debuff Burst`, `Trap: Run Debuff` | trap | See [What do traps do?](#what-do-traps-do) |
| `Filler: Exchange Points` | filler | Run currency. |
| `Filler: Repair Kit` | filler | One extra healing charge in a run. |
| `Filler: AP` | filler | AP, the currency spent on Mind upgrades. |
| `Filler: Fragmented Mind` | filler | Currency used to upgrade Mind crystals. |

Every character has its own set of potential items (7 to 12 per character, 171 in total), so
a larger roster also has more useful items. The number of items in your slot always equals
the number of checks in it.

## What locations are checked?

| Location family | Count | What earns it |
|---|---:|---|
| `<character> - Zone 1` … `Zone 6` | 6 per character | Finishing each zone with that character. |
| `<character> - Zone <n>: <boss>` | 2 per zone, zones 1–4 (8 per character) | Defeating each of the two zone bosses of that zone with that character. |
| `<character> - Clear` | 1 per character | Finishing a winning run with that character. |
| `Susanoo` | 1 | Defeating Susanoo in a zone 5 boss room, with any character. |
| `Take-Mikazuchi`, `Izanami` | 2 | Defeating them in a zone 6 boss room, with any character. |
| `Mind Upgrade - Level 2` … `Level 50` | 49 | Reaching each raw Mind level from 2; level 1 is the save's start value and is not a check. |
| `Mind Crystal - <crystal>` | 42 | Unlocking each Mind crystal. 42 items, 39 checks (three are granted by NPC quests). |
| `Tactics Collected - <n>` | 10 | Reaching each tactic threshold. |

The three shared bosses only count **once per seed**, whichever character defeats them
first; the zone bosses count per character.

### How many characters?

By default a seed includes **every character your options entitle**: your DLC packs plus
the collab characters when they are enabled. The `character_selection` option can narrow
that:

- **`all`** (default): every eligible character is included.
- **`random`**: exactly `character_count` eligible characters are drawn when the seed is
  generated. The same seed always draws the same set.
- **`manual`**: `character_list` names the included characters, using the same lowercase
  names as `starting_character` (`ragna`, `noel`, `icey`, ...). The list is authoritative
  and `character_count` is ignored.

A character you do not own can never be included. The starting character and the victory
goal are chosen from the included set. Excluded characters have no zones, bosses, clear
checks, character item or Potential lines in that seed.

A subset seed has fewer checks: exactly **15 per included character plus 101 shared
checks**. With 17 included characters a slot has **356 checks**; 15 give 326, 13 give 296.
Checks are earned in **individual** Mind Training sessions: Co-op and Team runs are not
tracked.

## Options

| Option | Default | Description |
|---|---|---|
| `accessibility` | `full` | `full` guarantees every check in the seed; `minimal` guarantees only the victory goal. |
| `dlc_owned` | `[]` | The PC DLC character packs you own: `Rachel`, `Hazama`, `Bullet`, `Naoto`. |
| `include_collab_characters` | `true` | Include the collab characters ICEY and The Prisoner. |
| `character_selection` | `all` | How included characters are chosen: `all`, `random` or `manual`. |
| `character_count` | `17` | How many characters `random` includes, starting character included. |
| `character_list` | `[]` | The included characters for `manual`; lowercase keys shared with `starting_character`. |
| `difficulty_model` | `normal` | `normal` keeps the Entropy menu yours; `progressive_entropy` also applies the progressive Entropy setup (shared floor from Progressive Entropy Reduction, Extreme selected first, save guard). |
| `difficulty_unlocks` | `false` | When `true` (only with `progressive_entropy`), Advanced and Normal start locked behind the Advanced Mode / Normal Mode items. |
| `starting_minimum_entropy` | `100` | Shared Advanced/Extreme floor before any Progressive Entropy Reduction copy (0..100); only applied with `progressive_entropy`. `0` places no copies. |
| `progressive_entropy_step` | `10` | How much one Progressive Entropy Reduction copy lowers the floor (`10` or `5`); only applied with `progressive_entropy`. The world places `ceil(starting/step)` copies. |
| `starting_character` | `random` | Which character your slot starts with, or `random` for a draw from the included set. A named character must be included. |
| `potential_handling` | `auto_grant` | `auto_grant` grants the whole received Potential line in a Mind Training session; `add_to_pool` offers it in potential rooms, shops and other reward screens, where selecting it grants one level inside the line. |
| `trap_percentage` | `50` | Percentage of the leftover item slots that become traps; the rest becomes filler. |
| `victory_condition` | `distinct_characters` | How the seed is won: `distinct_characters`, `specific_character` or `total_clears`. |
| `goal_character_count` | `3` | How many different characters must clear for `distinct_characters`; cannot exceed the included roster. |
| `goal_specific_character` | `random` | The character to clear for `specific_character`, or `random` for an included draw. The resolved character is shown in game. |
| `goal_clear_count` | `3` | How many clears `total_clears` needs; repeating the same character counts (1..99). |
| `goal_minimum_difficulty` | `any` | The lowest run difficulty that counts: `any`, `normal`, `advanced` or `extreme`. |
| `goal_minimum_heat` | `0` | The lowest run Entropy that counts (0..100). A below-value clear still sends its check. |
| `death_link` | `false` | Standard Archipelago DeathLink. |

The other options in the YAML are the standard Archipelago ones. `progression_balancing`
(default 50) only changes how strongly the generator pulls progression items early; it never
changes what the logic allows. `item_links`, `local_items`, `non_local_items`,
`start_inventory`, `start_hints`, `start_location_hints`, `exclude_locations`,
`priority_locations` and `plando_items` work as they do for every world. None of them is
needed to play.

### `accessibility`

- **`full`** (default): every check in the seed is guaranteed reachable with the items in
  your slot. This is the default so a seed can be completed 100% without checking the
  option.
- **`minimal`**: only the victory goal is guaranteed to be reachable. Some optional
  checks (deep crystals, some tactics) may be out of reach in that particular seed. Choose
  it for a short, goal-focused seed.

Either way you can always play extra runs: `full` is about the generator's promise, not
about locking content away from you.

### `dlc_owned`

List the PC character packs you actually own. Generation **excludes** every character you do
not declare: no character item, no zones, no bosses, no clear check. An empty list is a valid
choice and simply means "no DLC".

The mod verifies the real installation when it connects. If a seed expects a pack you do not
have installed, the connection is refused with a clear message rather than a broken seed.

### `include_collab_characters`

ICEY and The Prisoner are collab characters rather than DLC packs. Leave this on unless you
specifically want a smaller roster; turning it off removes both characters and their 15
checks each.

### `difficulty_model`

Normal, Advanced and Extreme are all available from the start in either model. The only
difficulty-adjacent item is the **progression Progressive Entropy Reduction**: each copy
lowers the shared Advanced/Extreme Entropy floor by `progressive_entropy_step` from
`starting_minimum_entropy`; the world places `ceil(starting/step)` copies. The defaults
are 100 starting and a 10 step, so 0 copies = 100, 1 = 90, … 10 = 0. No check requires
it. The two values change how the Entropy menu is set up.

- **`normal`** (default): the Entropy menu stays your own choice. Pick any Advanced or
  Extreme Entropy composition you like.
- **`progressive_entropy`**: the mod composes the preset to the shared Progressive Entropy Reduction
  floor for both modes, and Extreme is selected first. The native Entropy menu stays open
  so you can redistribute the options or make the run harder, but saving it below the
  floor is refused with a native message. A run that is already in progress keeps the
  Entropy and mode it started with; a new regulator applies to the next run.

Either value produces the same locations, item pool and reachability. Choose
`progressive_entropy` when you want the harder default without managing the Entropy
menu by hand.

### `difficulty_unlocks`

Optional, default `false`, and only valid with `progressive_entropy`.

- **`false`** (default): Normal, Advanced and Extreme are available from the start.
- **`true`**: the player starts with **Extreme only**. `Advanced Mode` and `Normal Mode`
  are progression items; the AP clear can be earned on the easiest unlocked mode. The
  items are optional in the sense that the seed still works without them, but they are
  the intended way to play an easier clear.

### `starting_minimum_entropy` and `progressive_entropy_step`

Only applied with `progressive_entropy`; a `normal` seed publishes the effective 100/10
values but places 0 copies.

- **`starting_minimum_entropy`** (`0..100`, default `100`): the shared Advanced/Extreme
  floor before any Progressive Entropy Reduction copy. `0` places no copies.
- **`progressive_entropy_step`** (`10` default or `5`): how much one copy lowers the
  floor. The world places `ceil(starting / step)` copies; `100/10` is 10 copies,
  `100/5` is 20, `50/10` is 5. A `normal` seed ignores both settings and places no
  copies (#170).

### `starting_character`

Pick a character, or leave `random`. `random` draws from the characters your options entitle
you to: an unowned DLC character and a disabled collab character are never drawn. Naming a
character you did not declare in `dlc_owned` (or a collab character with
`include_collab_characters` off) stops generation with an error naming the missing pack
instead of silently substituting someone else.

### `potential_handling`

How a received **Potential** line is used in a Mind Training session:

- **`auto_grant`** (default): the whole received Potential line for the character you play
  is granted when the session starts, and immediately when the line arrives during a
  session. You never see a Potential room or offer; the line is simply yours for that session.
- **`add_to_pool`**: a received line becomes eligible for the session's Potential rooms and offers.
  Selecting it in a potential room, shop or other reward screen grants only one level
  inside that line; later levels follow the line's normal order. This is the original behaviour.

Either way you receive the same Potential items from the multiworld; the option only
changes whether the line is granted as a whole or follows vanilla one-level-at-a-time
progression. Co-op and Team sessions keep the offer behaviour in this version.

### `trap_percentage`

After characters, zone access, potentials, Mind upgrades and crystals are placed, the
remaining slots are traps and filler. `trap_percentage` sets the trap share; the default 50
gives 56 traps and 56 filler with 17 characters. `0` makes them all filler and `100` makes
them all traps. Logic is identical either way.

### `victory_condition`

The default is **`distinct_characters`**: clear with `goal_character_count` different
characters (3 by default). The number cannot be higher than the characters your options
entitle you to; generation stops with an error naming the available count instead of
silently lowering it.

The two other values:

- **`specific_character`**: one clear with the character named in `goal_specific_character`.
  `random` (the default there) draws from the included characters when the seed is
  generated, and the in-game goal row names the character you need. Naming an unowned DLC
  pack or a collab character you disabled stops generation with an error.
- **`total_clears`**: `goal_clear_count` clears with no character requirement, so you can
  clear with the same character repeatedly. The count may be higher than your roster.

`goal_minimum_difficulty` and `goal_minimum_heat` add a qualification filter. A clear
below the chosen difficulty or Entropy still sends its own check and rewards; it just does
not count towards the victory goal. The in-game goal row (F2) always shows the selected
condition, your progress and the filter.

## What happens if I die? (DeathLink)

With `death_link: true`, dying in a Mind Training session sends a DeathLink to everyone
else who enabled it. An incoming DeathLink kills you too:

- during a fight, the battle is lost;
- in a rest, shop, event, reward or boss-intro state, the current run is ended as a loss;
- in the lobby, or with no run active, the link is dropped.

Your own bounce never comes back to you, and DeathLink never affects logic.

## What do traps do?

A trap applies one or more of the game's own negative effects ("debuffs") with nothing to
compensate it. There are three tiers:

- **Short Debuff** lasts five room completions;
- **Debuff Burst** applies 1 to 5 different debuffs at once, all lasting five room
  completions;
- **Run Debuff** lasts until the run ends.

Traps never make a check impossible and never change what the logic allows; they only make
the run harder. The list of effects comes from the game itself, so the effect names are the
ones you already know from the game.

## FAQ

**Do I need the DLC?**
No. Declare what you own in `dlc_owned` and generation leaves everything else out entirely:
characters, their zone checks, their zone-boss checks and their clear check. Playing without
DLC gives a 13-character slot (dropping the collab characters too gives 11).

**Can my starting character be a DLC character I do not own?**
No. `random` only draws from the included set, and naming an unowned or excluded character stops
generation with an error.

**What difficulty should I play?**
Whatever you like. All three modes are available from the start in V1, no item unlocks them,
and the shortest route to a clear is Normal through zone 4.

**Which accessibility should I pick?**
`full` is the default: every check in your slot is reachable. Choose `minimal` only if you
want a shorter, goal-focused seed where some optional checks may be out of reach.

**Are Co-op and Team runs supported?**
No. Only individual Mind Training sessions send checks and count toward the goal.

**What does DeathLink do here?**
It kills you in your current run when another player dies, and your deaths kill them. See
[What happens if I die?](#what-happens-if-i-die-deathlink).

**What do traps do?**
They apply one or more temporary debuffs to your run. They never take a check away. See
[What do traps do?](#what-do-traps-do).

**Can I use Universal Tracker?**
Yes. The world supports Universal Tracker regeneration from `slot_data`, so the tracker works
without a YAML.

## How long is a seed? (measured bands)

These are the measured numbers of the current production world (2026-11-30 run on the
1.3.0 world: six option configurations × 100 seeds, plus ten spot checks with
`trap_percentage: 0`, 610 seeds in total):

| Configuration | Goal sphere min | median | max |
|---|---:|---:|---:|
| 17 characters, `full` | 4 | 6 | 11 |
| 17 characters, `minimal` | 4 | 6 | 11 |
| 15 characters, `full` | 4 | 6 | 9 |
| 15 characters, `minimal` | 4 | 6 | 9 |
| 13 characters, `full` | 4 | 6 | 9 |
| 13 characters, `minimal` | 4 | 6 | 9 |

Pooled over all 610 seeds the goal is reachable at sphere 6 (median), sphere 8 (90th and
95th percentile), with a worst case of 11. Sphere 1 is always exactly **three checks**,
and every seed reaches its goal.

Older published bands came from a retired reference simulator rather than the production
world, so they are higher than the numbers above; the table is the current measurement.

## Getting started

1. Copy the sample option file [`bbee-sample.yaml`](bbee-sample.yaml) (shown below) and
   edit it:
   - set `name` to your player name;
   - list your packs in `dlc_owned` (the sample lists `[Rachel, Hazama]`);
   - keep `accessibility: full` for a completionist seed, or choose `minimal`;
   - pick a `starting_character` or keep `random`.
2. Export or generate the seed on [archipelago.gg](https://archipelago.gg) or a compatible
   server, as you would for any other game.
3. Install the BBEe Archipelago mod into the game's BepInEx plugins folder, start the game,
   and connect from the mod's overlay with your server address, slot name and password.

The sample is the complete option file; every option, its valid values and its default are
documented in [Options](#options). The repository also keeps the same file as the player
template at `tools/apworld/templates/bbee.yaml`.

```yaml
# Sample BlazBlue Entropy Effect option file.
#
# This is a complete, playable example. Copy it, change "name" to your player
# name, then adjust the game options below to match what you own and how you
# want to play. The same file is the committed player template.
#
# See the world page ("en_BlazBlue Entropy Effect.md") for the full rules.

name: Player{number}

description: Sample BlazBlue Entropy Effect option file

game: BlazBlue Entropy Effect
requires:
  version: 0.6.8 # Archipelago version required to generate and play this seed.
  game:
    BlazBlue Entropy Effect: 4.0.0 # World version required to generate and play this seed.

BlazBlue Entropy Effect:
  ################
  # Game Options #
  ################

  accessibility:
    # How many checks the generator guarantees to be reachable.
    #
    # full: every check in the seed (default).
    # minimal: only the victory goal; some optional checks may be out of reach.
    full

  dlc_owned:
    # The PC DLC character packs you own: Rachel, Hazama, Bullet, Naoto.
    #
    # List only the packs you own. A pack you leave out is not part of the seed,
    # and the mod checks the real installation when it connects.
    [Rachel, Hazama]

  include_collab_characters:
    # Include the collab characters ICEY and The Prisoner.
    #
    # Turning this off removes both characters and their checks from the seed.
    true

  difficulty_model:
    # Difficulty setup.
    #
    # normal: Normal, Advanced and Extreme are available from the start, and the
    # Entropy menu stays your own choice.
    # progressive_entropy: the same three modes are available from the start, and the
    # mod applies the progressive Entropy setup: the shared floor is lowered by each
    # Progressive Entropy Reduction copy, Extreme is selected first, and saving the
    # Entropy menu below the floor is refused.
    normal

  difficulty_unlocks:
    # Optional item-gated modes (only with progressive_entropy).
    #
    # false (default): Normal, Advanced and Extreme are available from the start.
    # true: start with Extreme only; Advanced Mode and Normal Mode are progression
    # items. The AP clear can be earned on the easiest unlocked mode.
    false

  starting_minimum_entropy: 100
  progressive_entropy_step: 10

  starting_character:
    # The character your slot starts with, or random.
    #
    # random draws from the characters your options entitle you to: a DLC
    # character only when its pack is listed in dlc_owned, and ICEY or The
    # Prisoner only when include_collab_characters is on.
    #
    # Naming an ineligible character stops generation with an error instead of
    # substituting another.
    random

  potential_handling:
    # How received Potential lines are used in a Mind Training session.
    #
    # add_to_pool: a received line can be offered in a potential room, shop or
    # other reward screen. Selecting it grants one level inside the line (vanilla
    # order), not the whole line.
    # auto_grant (default): the whole line (every level) is granted when a session
    # starts, and as soon as it arrives during one. No Potential rooms or offers appear.
    # Co-op and Team sessions keep the offer behaviour.
    auto_grant

  victory_condition:
    # How the seed is won.
    #
    # distinct_characters: clear with a number of different characters.
    # specific_character: one clear with the character named below, or a random
    # included character. The resolved character is shown in game.
    # total_clears: a number of clears with no character requirement; repeating
    # the same character counts.
    #
    # Every clear still sends its own check and rewards. The two filters below
    # only decide whether a clear counts towards the victory goal.
    distinct_characters

  goal_character_count:
    # How many different characters must clear for distinct_characters. It
    # cannot be higher than the number of characters these options entitle you
    # to.
    3

  goal_specific_character:
    # The character to clear for specific_character, or random. A random draw
    # comes from the characters your options entitle you to.
    random

  goal_clear_count:
    # How many clears the goal needs for total_clears. Repeating the same
    # character counts, so this may be higher than the roster size.
    3

  goal_minimum_difficulty:
    # The lowest run difficulty that counts towards the victory goal: any,
    # normal, advanced or extreme. A clear below the value still sends its own
    # check and rewards; it only does not count towards the goal.
    any

  goal_minimum_heat:
    # The lowest run Entropy that counts towards the victory goal, from 0 to
    # 100. This is the Entropy total shown in the Entropy menu, not the training
    # level. 0 accepts every clear.
    0

  trap_percentage:
    # Share of the remaining item slots that become traps, from 0 to 100.
    #
    # After characters, zone access, potentials, Mind upgrades and crystals are
    # placed, the rest of the pool is traps and filler. 50 (default) splits the
    # leftover slots evenly; 0 makes them all filler and 100 makes them all
    # traps. The logic is identical either way.
    50

  death_link:
    # When you die, everyone who enabled death link dies too, and the reverse.
    false

  ###########################
  # Item & Location Options #
  ###########################

  progression_balancing:
    # How strongly the generator pulls progression items early, from 0 to 99.
    # It never changes what the logic allows. 50 is the standard default.
    50

  local_items:
    # Items that must stay in this world. Empty means no restriction.
    []

  non_local_items:
    # Items that must go to another world. Empty means no restriction.
    []

  start_inventory:
    # Items you start with. Empty means nothing extra.
    {}

  start_hints:
    # Items hinted at the start of the game. Empty means no extra hints.
    []

  start_location_hints:
    # Locations hinted at the start of the game. Empty means no extra hints.
    []

  exclude_locations:
    # Locations that must not hold an important item. Empty means none.
    []

  priority_locations:
    # Locations that should hold an important item. Empty means none.
    []

  item_links:
    # Share part of your item pool with other players. Empty means no links.
    []

  plando_items:
    # Manual item placement. Empty means the generator places everything.
    []

If something looks wrong (a character you do not own, a missing zone, a check that does not
register), the mod's log panel and the repository's issue tracker are the first places to
look.
