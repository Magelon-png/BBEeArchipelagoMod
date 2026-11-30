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
to configure and export a config file. A ready-to-edit template is committed in the mod
repository (see [Getting started](#getting-started)).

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

**Three distinct characters cleared.**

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
- Your slot grants **one starting character** at login. Every other entitled character is a
  normal item: `Character: <name>`. You cannot start a run with a character you have not
  received.
- The zone chain is **shared by every character**. Five items — `Zone 2 Access` through
  `Zone 6 Access` — unlock the next zone for all characters at once. The gate is checked at
  the zone transition: if the next zone's item is missing, the run stops there with a
  message instead of loading the locked zone.
- The goal path is zones 1–4, so `Zone 2 Access`, `Zone 3 Access` and `Zone 4 Access` are
  the zone items you need to win.
- Zones 2–5 also expect **five Mind crystals and five Mind levels per preceding zone** (5
  for zone 2, 10 for zone 3, 15 for zone 4, 20 for zone 5). Zone 6 needs only its own
  access item.
- **Zone 5 only exists in Advanced and Extreme runs** and ends with Susanoo;
  **zone 6 only exists in Extreme runs** and ends with Take-Mikazuchi and Izanami. Both are
  optional: `Zone 5 Access` and `Zone 6 Access` exist for completionists and for the three
  shared boss checks.

### Mind, crystals and tactics

- **Mind levels.** The 49 Mind-level checks start at level 2: a new save already begins at
  level 1, so level 1 is not a check. They follow your raw in-game level and open up once
  any character has finished a first run.
- **Progressive Mind Upgrade.** Ten copies of this item raise the *effective* Mind level
  used by the game's attributes, slots and effects: each copy is worth five levels, up to
  the cap of 50. Copies are useful everywhere but never gate the Mind level checks.
- **Mind crystals.** 42 crystals are 42 item unlocks and 39 checks: three are granted by NPC
  quests when a save starts and have no check. The checks are grouped in bands of five: the
  first band opens with a first run, the next four bands follow the zone 2–5 pacing above,
  and the remaining bands open after a first clear. A crystal whose in-game unlock needs a
  zone also requires that zone's Access item.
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
| `Zone 2 Access` … `Zone 6 Access` | progression | Unlocks that zone for every character. |
| `Progressive Mind Upgrade` (10 copies) | progression + useful | +5 effective Mind levels per copy, up to 50. |
| Mind crystals (42) | progression + useful | The crystal unlock itself; also the budget for deep zones. |
| Potentials (one set per character) | useful | Extra move/upgrade choices for that character; never required for the goal. |
| `Trap: Short Curse`, `Trap: Zone Curse`, `Trap: Run Curse` | trap | See [What do traps do?](#what-do-traps-do) |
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
| `<character> — Zone 1` … `Zone 6` | 6 per character | Finishing each zone with that character. |
| `<character> — Zone <n>: <boss>` | 2 per zone, zones 1–4 (8 per character) | Defeating each of the two zone bosses of that zone with that character. |
| `<character> — Clear` | 1 per character | Finishing a winning run with that character. |
| `Susanoo` | 1 | Defeating Susanoo in a zone 5 boss room, with any character. |
| `Take-Mikazuchi`, `Izanami` | 2 | Defeating them in a zone 6 boss room, with any character. |
| `Mind Upgrade — Level 2` … `Level 50` | 49 | Reaching each raw Mind level from 2; level 1 is the save's start value and is not a check. |
| `Mind Crystal — <crystal>` | 42 | Unlocking each Mind crystal. 42 items, 39 checks (three are granted by NPC quests). |
| `Tactics Collected — <n>` | 10 | Reaching each tactic threshold. |

The three shared bosses only count **once per seed**, whichever character defeats them
first; the zone bosses count per character.

With 17 entitled characters a slot has **356 checks**; 15 characters give 326 and 13 give
296. Checks are earned in **individual** Mind Training sessions: Co-op and Team runs are
not tracked.

## Options

| Option | Default | Description |
|---|---|---|
| `accessibility` | `full` | `full` guarantees every check in the seed; `minimal` guarantees only the three-clear goal. |
| `dlc_owned` | `[]` | The PC DLC character packs you own: `Rachel`, `Hazama`, `Bullet`, `Naoto`. |
| `include_collab_characters` | `true` | Include the collab characters ICEY and The Prisoner. |
| `difficulty_model` | `normal` | Normal, Advanced and Extreme are all available from the start. |
| `starting_character` | `random` | Which character your slot starts with, or `random` for a draw from your entitled set. |
| `trap_percentage` | `50` | Percentage of the leftover item slots that become traps; the rest becomes filler. |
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
- **`minimal`**: only the three-clear goal is guaranteed to be reachable. Some optional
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

The world generates with `normal`, which in V1 means **Normal, Advanced and Extreme are all
available from the start**. There are no difficulty items: nothing in the item pool unlocks or
locks a difficulty, and no check requires you to play one.

### `starting_character`

Pick a character, or leave `random`. `random` draws from the characters your options entitle
you to: an unowned DLC character and a disabled collab character are never drawn. Naming a
character you did not declare in `dlc_owned` (or a collab character with
`include_collab_characters` off) stops generation with an error naming the missing pack
instead of silently substituting someone else.

### `trap_percentage`

After characters, zone access, potentials, Mind upgrades and crystals are placed, the
remaining slots are traps and filler. `trap_percentage` sets the trap share; the default 50
gives 56 traps and 56 filler with 17 characters. `0` makes them all filler and `100` makes
them all traps. Logic is identical either way.

## What happens if I die? (DeathLink)

With `death_link: true`, dying in a Mind Training session sends a DeathLink to everyone
else who enabled it. An incoming DeathLink kills you too:

- during a fight, the battle is lost;
- in a rest, shop, event, reward or boss-intro state, the current run is ended as a loss;
- in the lobby, or with no run active, the link is dropped.

Your own bounce never comes back to you, and DeathLink never affects logic.

## What do traps do?

A trap applies one of the game's own negative effects ("curses") with nothing to compensate
it. There are three tiers:

- **Short Curse** lasts five room completions;
- **Zone Curse** lasts until the current zone ends;
- **Run Curse** lasts until the run ends.

Traps never make a check impossible and never change what the logic allows; they only make
the run harder. The list of effects comes from the game itself, so the effect names are the
ones you already know from the game.

## FAQ

**Do I need the DLC?**
No. Declare what you own in `dlc_owned` and generation leaves everything else out entirely:
characters, their zone checks, their zone-boss checks and their clear check. Playing without
DLC gives a 13-character slot (dropping the collab characters too gives 11).

**Can my starting character be a DLC character I do not own?**
No. `random` only draws from your entitled set, and naming an unowned character stops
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
They apply a temporary curse to your run. They never take a check away. See
[What do traps do?](#what-do-traps-do).

**Can I use Universal Tracker?**
Yes. The world supports Universal Tracker regeneration from `slot_data`, so the tracker works
without a YAML.

## How long is a seed? (measured bands)

These are the measured numbers of the current production world (2026-11-29 run on the
1.2.0 catalog: six option configurations × 100 seeds, plus ten spot checks with
`trap_percentage: 0`, 610 seeds in total):

| Configuration | Goal sphere min | median | max |
|---|---:|---:|---:|
| 17 characters, `full` | 3 | 6 | 9 |
| 17 characters, `minimal` | 3 | 6 | 9 |
| 15 characters, `full` | 3 | 5 | 10 |
| 15 characters, `minimal` | 3 | 5 | 10 |
| 13 characters, `full` | 3 | 5 | 8 |
| 13 characters, `minimal` | 3 | 5 | 8 |

Pooled over all 610 seeds the goal is reachable at sphere 5 (median), sphere 7 (90th
percentile) and sphere 8 (95th percentile; 7 in `minimal`), with a worst case of 10.
Sphere 1 is always exactly **three checks**, and every seed reaches its goal.

Older published bands came from a retired reference simulator rather than the production
world, so they are higher than the numbers above; the table is the current measurement.

## Getting started

1. Copy the committed template `tools/apworld/templates/bbee.yaml` from the mod repository
   (<https://github.com/Magelon-png/BBEeArchipelagoMod>) and edit it:
   - set `name` to your player name;
   - list your packs in `dlc_owned` (for example `[Rachel, Hazama]`);
   - set `accessibility: full` if you want a completionist seed;
   - pick a `starting_character` or keep `random`.
2. Export or generate the seed on [archipelago.gg](https://archipelago.gg) or a compatible
   server, as you would for any other game.
3. Install the BBEe Archipelago mod into the game's BepInEx plugins folder, start the game,
   and connect from the mod's overlay with your server address, slot name and password.

If something looks wrong (a character you do not own, a missing zone, a check that does not
register), the mod's log panel and the repository's issue tracker are the first places to
look.
