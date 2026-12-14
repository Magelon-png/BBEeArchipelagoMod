# Playing with Archipelago

This guide assumes the mod is installed ([Installation](installation.md)). It covers
the seed, the connection, the in-game surfaces, saves, the gameplay rules that affect
the mod, Universal Tracker and troubleshooting.

## 1. Prepare a seed

1. Copy the sample option file `worlds/bbee/docs/bbee-sample.yaml` (it also ships in the
   apworld as `bbee/docs/bbee-sample.yaml` and is shown on the world page).
2. Set `name` to your player name.
3. List only the DLC packs you own in `dlc_owned` (the sample uses `[Rachel, Hazama]`).
4. Choose `accessibility` (`full` is the default; `minimal` is for short goal-focused
   seeds) and a `starting_character` (or keep `random`).
5. Generate the seed on <https://archipelago.gg> or a compatible server using the
   `bbee.apworld` **2.2.0** world.

The sample and the committed template `tools/apworld/templates/bbee.yaml` list the same
options and declare the same required Archipelago and world versions. The sample is a
concrete example (Rachel + Hazama DLC); the template is the empty default.

The seed fixes the characters, items and checks. The mod reads all of it from the
server's seed data; you do not edit files for a particular seed.

The full option and gameplay reference is the world page
([`en_BlazBlue Entropy Effect.md`](../../worlds/bbee/docs/en_BlazBlue%20Entropy%20Effect.md)).

## 2. Connect

1. Start the game and reach the **title screen**.
2. Press **F9** (the login screen also opens automatically on a first run or after a
   failed startup connection).
3. Enter the server (`host:port`, optionally with `ws://` or `wss://`), the password
   if the room has one, and your slot name.
4. Press **Save**.

What happens next:

- the client connects and logs in;
- the world version and DLC packs are validated;
- a seed whose DLC is not installed is **blocked before any AP save is created**;
- the mod creates `Ap/<seed>/` for the room's server seed and reloads the account
  caches;
- the game returns to the title; start or continue the AP save.

The server is the seed authority. `General/Seed` in the config is only a cache written
after login; do not type a seed into it. If the account already has a save loaded, a
different seed is refused until you return to the title and restart the game.

### When the connection is refused

The login screen stays open with the error. Common refusals:

| Message | Meaning | Fix |
|---|---|---|
| `InvalidSlot` / unknown slot | Slot name typo | Correct it |
| `InvalidPassword` | Room password | Enter the room password |
| `InvalidGame` | `Client/Game` was changed | Set it back to `BlazBlue Entropy Effect` |
| missing DLC | The seed uses a pack you do not have | Install it or regenerate without it |
| major world version | The seed and the mod cannot be matched | Update the mod or use a matching seed |
| save namespace blocked | The save tree is unsafe/foreign | Read the dialog and the log |

## 3. In-game surfaces

| Key | Default | What it does |
|---|---|---|
| **F1** | Details | Version, connection, seed, ledger, module status and the last error. Safe to copy into a bug report (it never shows the password). |
| **F2** | Progress | One row per character included in the seed (excluded characters are not listed), with their checks, bosses, clears and potentials. **Shared** lists the shared location families (Mind levels, Mind Crystals, Tactics, shared bosses). **Bosses** lists the zone 1–4 boss route fixed when the current Mind Training session started. **Progression** shows the effective Mind level, Zone access, Entropy floor, unlocked difficulties, goal, Escape death, Tactic Rarity and filler counts. Works offline with the last snapshot. |
| **F3** | Event log | Received items, sent checks, server events and hints. |
| **F4** | Chat | Archipelago chat and commands. |
| **F11** | Log tabs | Cycle the log tabs while the panel is open. |
| **F9** | Login | Title screen only. |

The status chip in the corner shows the connection state. In an individual Mind Training
session the chip is reduced to a dot by default; the run is still tracked.

The **progress screen** distinguishes:

- **checked** — confirmed by the server;
- **pending** — queued by the mod, not confirmed yet;
- **missing** — not checked.

When disconnected it shows the last live snapshot with an `(offline)` timestamp; it
never presents a cached snapshot as live.

## 4. Saves, backups and what is local

AP play uses a **separate save namespace**:

```text
<account root>/Ap/<seed>/Save/<slot>
<account root>/Ap/<seed>/Backup/<slot>
<account root>/Ap/<seed>/ColdBackup/<slot>/<timestamp>
<account root>/Ap/<seed>/PlayerData
<account root>/Ap/<seed>/ap-session.json
<account root>/Ap/<seed>/LastKnownGood/<timestamp>/
```

The account root is resolved by the game. On a typical Windows install it is under
`%USERPROFILE%\AppData\LocalLow\91Act\<Game>\`; the exact path is logged as `apDir=` in
F1 and `LogOutput.log`. On Linux/Proton it is inside the compat prefix. Do not compose
the path by hand.

Rules:

- The vanilla `Save/`, `Backup/`, `ColdBackup/`, `PlayerData` and `Settings/` are not
  modified by AP play.
- A save file without the `ap-session.json` sidecar is treated as a **foreign** save:
  the mod asks for adoption and applies nothing until you decide.
- Steam Auto-Cloud tracks the vanilla save folder, not `Ap/`. Copy AP saves yourself.
- Item progress is stored **inside** the AP save, so restoring a save restores its items
  and cursor together. Do not edit it.

### Back up

1. Close the game (so the save is flushed).
2. Copy the whole `Ap/<seed>/` folder to a safe place.
3. To restore, close the game and copy the folder back.

You can also copy a save between machines; the account root differs, but the
`Ap/<seed>/` contents are portable.

### Start a new save for the same seed

Use a free save slot inside `Ap/<seed>/`. A new slot creates a new ledger; it does not
replay the old one. A save slot copied from vanilla is treated as foreign and requires
adoption.

## 5. What the mod changes in a run

- **A new AP save is ready to play.** The tutorial is skipped, the lobby opens normally
  and the basic features are available from the first run: you do not need to complete
  any quest for them.
- **Characters:** you can start a run with your starting character and any character you
  have received as an item. Characters are not unlocked by normal play, and characters you
  have not received cannot be used.
- **Character colours:** on an AP save, every colour that is free without a DLC purchase
  is unlocked for the characters you own. Colours that need a DLC pack, the collaboration
  event, another platform or a quest stay locked.
- **Zones:** Zone 1 is free; the shared `Progressive Zone Access` copies unlock zones
  2–6 in order (copy 1 → zone 2, … copy 5 → zone 6). Missing the next zone's item ends
  the run at the transition with a message. The goal path is zones 1–4 on Normal.
- **Potential:** the seed's `potential_handling` option decides how a received Potential
  line is delivered. `auto_grant` (the default) grants the whole line; `add_to_pool`
  offers it in Potential and exchange rooms, where choosing one grants a level at a time.
  A save with no line received offers no Potential room.
- **Mind and crystals:** Mind-level checks follow your in-game Mind level. The level that
  applies during a run is capped by the **Progressive Mind Upgrade** items you have
  received, and the same cap limits how many Mind crystals you can equip. Each copy raises
  the cap by five levels, up to 50. The F2 **Progression** tab shows the applied level and
  copy count. A crystal you buy is not usable until its item arrives; its check still fires
  the first time you acquire it.
- **Tactics:** ten thresholds, from 15 to 150 collected tactics, are checked as your
  collection grows.
- **Bosses:** zone bosses count per character; the three zone-5/6 bosses count once per
  seed.
- **Clears:** a winning individual Mind Training session that finishes its final phase
  checks the character and counts toward the goal. The default goal is three distinct
  characters, sent once; a seed can instead require a specific character, a number of
  clears (repeats count) and/or a minimum difficulty/Entropy. A clear below those filters
  still sends its own check and rewards.
- **Co-op and Team runs are not tracked.** Only individual Mind Training sessions send
  checks and count for the goal.
- **Traps:** the game's own negative effects for a short, burst or run duration. A burst
  trap applies 1 to 5 different debuffs at once, all lasting five rooms. Traps never remove
  a check.
- **Escape death (3 copies):** each copy is one extra Escape death at the start of every
  individual Mind Training session. The copy is permanent, so every session (including a
  restored one) grants the same count; the Escape death is spent like a native one.
- **Tactic Rarity (3 copies):** each copy raises the minimum rarity the tactic selection
  screen guarantees, up to the highest tier. Every selectable card is raised to that
  minimum; locked cards and the number of cards offered stay the same. The F2
  **Progression** tab shows the received copies and the guaranteed tier by its badge
  colour: white, blue, purple or gold.
- **Filler:** each Mind Training session starts with 200 Exchange Points for each Exchange
  Points item you received and Repair Kits filled to the game's native maximum. A copy
  received mid-session applies from the next session. AP and Fragmented Mind are one-shot
  currencies applied in the lobby. A save from before this rule recovers its counts the
  next time you connect and load it.
- **DeathLink:** if the world option is on, your death is sent to the other linked
  players and an incoming link kills you in your current run. Your own link never
  echoes back to you.

## 6. Universal Tracker

Universal Tracker is a **separate** read-only app; the mod does not embed a tracker.

- It regenerates the seed from the server's seed data; you do not need a YAML file.
- Use the **same** `bbee.apworld` version as the server. A mismatch triggers UT's
  checksum warning and is not supported.
- The V1 pin is UT **v0.3.8** while the supported server is **0.6.8**. UT can pair with
  the slot, but keep the UT build and the room compatible; a strict `compatibility: 0`
  room can reject the mix.

## 7. Known limitations

These are intentional V1 boundaries, not defects:

| Limitation | Detail |
|---|---|
| Individual Mind Training only | Co-op and Team do not send checks or count for the goal. |
| Difficulty lock is opt-in | By default all three difficulties are available. A `progressive_entropy` seed adds the shared Entropy floor; `difficulty_unlocks` starts on Extreme and unlocks Advanced and Normal with items. |
| No in-game tracker | Use Universal Tracker separately. |
| English-only mod UI | Game-provided names still follow the game's language (they can appear in Chinese on a `chs` client). |
| PC only | Non-PC releases are out of scope. |
| No hot reload | A `js/` or DLL change needs a game restart. |
| Adoption requires a connection | An existing save is adopted against the server's item stream; it cannot be rebuilt offline. |
| Conservative logic | The game can allow a check earlier than the logic assumed; the mod still sends it. The logic only protects the other direction. |

## 8. Troubleshooting

### The mod does not load

- Confirm BepInEx **6 IL2CPP** and the `BepInEx/plugins/BbEeArchipelagoMod/` layout.
- Search `LogOutput.log` for `[AP:Core] loading`. No line means BepInEx did not load the
  DLL.
- A missing `js/` file is logged by name; reinstall the whole plugin folder.

### F9 does nothing

The login screen is title-only. It also refuses to open over a native dialog or a
loading transition. Return to the title and try again.

### No starting character / the pedestal says waiting

The starting character is granted at the login seam and needs a connected session and
a valid `Ap/<seed>/` ledger. Connect first, then load the save. On a fresh save this is
automatic.

### Items arrive but do not apply

Open F1 and check `ledger=` (state, cursor, applied/mirror) and F3 → Received.
`mirror=` must be `ok` for a save commit. A `BLOCKED` ledger means the save and the
server stream disagree; see the next item.

### `BLOCK_AHEAD` or `BLOCK_HASH`

The save's ledger is ahead of the server stream or the stream prefix changed. This
usually means the save was used with a different room/seed, the server was regenerated
under the same name, or the room was started with `--disable_save`. Use the matching
room, or start a fresh AP save. Do not hand-edit the ledger.

### "Adoption required"

The save has no item progress (a pre-AP or copied save). Accept to rebuild it from the
server's items and queue the checks the save corroborates, or decline and use a fresh
slot. Declining is sticky for the loaded save and applies no AP state. A mismatch dialog
applies nothing.

### A check does not register

- Only **individual** Mind Training sessions count.
- A clear needs a winning run that finishes its final phase, not a loss/quit/timeout.
- A zone check fires when the zone finishes; a boss check needs the matching boss room
  and the character that fought it.
- A check queued while disconnected shows as pending and is sent after reconnect.

### Progress screen is empty after a disconnect

It shows the last live snapshot with an `(offline)` timestamp. Reconnect to refresh; a
check queued while offline stays pending until then.

### The game updated

The mod is validated on game build `1.1.2.147452.0`. A game update can change IL2CPP
signatures or JavaScript. Check the repository issues before assuming the mod is broken,
and keep the log.

### Reporting an issue

Open an issue at <https://github.com/Magelon-png/BBEeArchipelagoMod/issues> and include:

- the mod version (`F1` / `[AP:Core] loading plugin=…`);
- the world version (`world=…`);
- the game build;
- what you did and what happened;
- the relevant `LogOutput.log` lines (F1's `Last error` is a good start).

The log never contains the room password. Remove any personal paths before posting.
