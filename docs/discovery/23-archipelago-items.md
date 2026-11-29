# Discovery 23 — The V1 Archipelago item list

> Issue: [Magelon-png/BBEeArchipelagoMod#23](https://github.com/Magelon-png/BBEeArchipelagoMod/issues/23)
>
> Goal: produce the definitive V1 item list — which items exist, how many of each, their
> classification, what each one does in game, the per-seed pool composition, and the rules that
> make a seed beatable under the 3-character-clear victory.
>
> Status: **done** — live table dump (2026-11-25) plus the discoveries 03/05/11/13/17/21/24. The
> catalog is **243 item definitions** and a V1 seed places **360 item copies** for its **360
> locations**. The first character is **not** an item or a location: the world selects it per
> slot and publishes it in `slot_data.starting_character`, and the mod grants it at the login
> seam (owner decision 2026-11-25, replacing the Bootstrap Character item).
> **Review update (2026-11-25):** mind crystals are back in V1 (42 items **and** 42 unlock
> locations), the mind-level cap is **50** (10 Progressive Mind Upgrade copies), a new family of
> **136 per-character zone-boss locations** (17 characters × 8 bosses in zones 1–4) replaced the
> documented-only tactic-type idea, and **all 171 normal potential lines** are included. A later
> review added **5 shared zone-access progression items** (zones 2–6): without the matching item,
> a Breed run ends when it would enter that zone; zone 1 is always open. The starting-character
> design also changed: the other N−1 entitled actors are the randomized character items, and the
> remaining one is published as `starting_character`. Derived tables:
> [`docs/data/23-item_catalog.csv`](../data/23-item_catalog.csv),
> [`docs/data/23-potential_items.csv`](../data/23-potential_items.csv),
> [`docs/data/23-mind_crystals.csv`](../data/23-mind_crystals.csv).

## 0. Answers at a glance

| Issue question | Answer |
|---|---|
| Character items: one per character? | **17 definitions, N−1 per seed.** All `BaseActorConf` actors, including the four PC DLC actors and the two `special` actors (ICEY, The Prisoner; owner decision 2026-11-25). The world keeps one actor as the **starting character** and randomly places the other N−1; N = 17 when every DLC pack is owned. Item keys `bbee_item_character_<actorId>`; classification `progression`. |
| Are the starting-character options items, or a YAML choice plus “all others are items”? | **`slot_data.starting_character` + N−1 randomized character items.** The world draws the starting actor per slot and publishes it; the mod grants it at login. It is not an item and has no location. The 16 placed character items are the rest of the entitled set. Selection is seeded per slot, so it is idempotent for a seed/slot and independent across players. This supersedes discovery 05 §5.3 and the 2026-11-25 Bootstrap Character item/`bbee_start` design. |
| How is Hibiki handled? | **As a normal character item.** The tutorial’s fixed `HeroID = 102901` is not ownership (discovery 05 §2.2); Hibiki is `bbee_item_character_102901` like every other actor, and can be the starting character. |
| Potential items: one per line, per character, or per tier? | **One per normal `(actorId, orderId)` line: 171 items, all included in V1.** Item identity is the pair, not the display name. The 17 order-99 “Potential Unleashed” damage rows stay unconditional and are **not** items. The 360-location budget fits all 171; no line is excluded. |
| The exact enumerable potential set? | `BaseActorPotentialConf` in the live build: **562 rows**, **188 distinct lines** (**171 normal + 17 damage**). The offline `potential_dump.txt` is row-complete (562 rows, 17 damage rows, 545 normal rows); the line count comes from `orderId`, not the icon (`Hazama` orders 2 and 3 share row `6606` and the icon). |
| Duplicate-able items / max counts? | **Progressive Mind Upgrade** is one item name with **10 copies** (5 effective levels each, cap 50). Traps and filler are repeatable by weight. Character, potential-line, crystal and zone-access items have **max 1 copy per seed**; N−1 of the character definitions are sampled per seed, and the N-th is the starting character (no item). The default per-seed copy counts are in §1.2. |
| Traps: types, count, mapping? | **3 V1 trap tiers, one shared 15-effect debuff pool.** All 15 entries of the game’s individual `debuffPool` (pool 1) are merged into one “curse” effect pool; the three tiers differ in duration: **5 rooms**, **rest of the current zone**, **entire Breed run**. One random debuff per trap receipt. Keys `bbee_item_trap_short/zone/run`; the AP world never sends a `buffId`. Default **61 copies** (27/20/14). |
| Filler/useful items for a sane pool? | **Four filler kinds:** `bbee_item_filler_ep` (“Filler: Exchange Points”, +200 EP), `bbee_item_filler_heal` (“Filler: Repair Kit”, +1 run healing flask), `bbee_item_filler_ap` (“Filler: AP”, +10000 AP = the Mind Upgrade currency, `Currency_1`) and `bbee_item_filler_frag` (“Filler: Fragmented Mind”, +2 Mind Crystal upgrade currency, `ConsciousCrystalFrag`). Default weights **28 / 27 / 14 / 14**; the largest-remainder split fills the actual 55-copy budget. All four buffer in the AP ledger; EP/repair are run-boundary effects, AP/fragments are meta currencies consumed at the first safe lobby tick (a run end does not clear them). |
| Classification rules? | `progression` = required for the 3-clear goal: **16 character items + 5 zone-access items** (the starting character is free, not an item). `useful` = power/comfort/checks without blocking the goal (potential lines, mind upgrades, mind crystals). `trap` = negative effect. `filler` = harmless economy/heal. The goal needs **3 characters and zones 2–4 access**; it does **not** need zones 5–6, bosses, mind levels, crystals, tactics, potential lines or Expert difficulty. |
| Are zone 1–4 bosses locations? | **Yes, 136 per-character checks: 17 characters × 8 bosses.** Zones 1–4 each have a 50/50 pair (Watcher/Sweeper, Sand Serpent/Tree of Origin, Defiling Eye/Arakune, Nan-Fire Bite/Oread); the matching boss room fires the check. The 3 zone-5/6 bosses stay shared. See discovery 24 §16. |
| Are there zone-access progression items? | **Yes, 5 shared items:** `Zone 2 Access` … `Zone 6 Access`. Zone 1 is always open. Without the matching item, a run ends at the transition into that zone (forced loss, no clear). See §3.3. |
| What guarantees beatability? | The world must place **at least 3 characters** (16 items, plus the free starting character) and **Zone 2/3/4 Access** for a Normal clear. Zone 1 is free; zones 5–6 / Expert / bosses are optional. Potential lines, mind upgrades, crystals and zone-boss checks are not logic requirements for the goal. See §8. |
| Stable ids and game updates? | Every item has a **numeric AP id** (`itemId` in the catalog, ranges 6200000+ characters, 6201000+ lines, 6202000+ mind items, 6203000+ crystals, 6204000+ traps, 6205000+ filler, 6206000+ zone access) plus an append-only key (`bbee_item_character_<actorId>`, `bbee_item_potential_<actorId>_<orderId>`, `bbee_item_mind_upgrade`, `bbee_item_mind_crystal_<crystalId>`, `bbee_item_trap_<tier>`, `bbee_item_filler_ep` / `_heal` / `_ap` / `_frag`, `bbee_item_zone_access_<n>`). The **world owns the ids** and publishes `slot_data.item_ids` (id→key); the plugin never guesses or renumbers. The starting character has **no id** — it is an actor id in `slot_data`, never a wire item. |
| Which items are idempotent on re-receipt? | Characters, potential lines, mind crystals and zone-access items are **desired-state sets**; the mind upgrade is a **0..10 counter**; duplicates are no-ops. The starting character is granted from `slot_data` once per save (the save's owned set makes it idempotent). Traps and filler are **one-shot effects** and are never replayed from an `index: 0` stream. See §9. |
| Generate/validate from game data? | Yes: `BaseActorConf`, `BaseActorPotentialConf`, `ConsciousLevelConf`, `ConsciousCrystalPool`/`Conf`, `Misc.consciousMisc`, `BreedDungeonConf`, `BreedDungeonSanBuffPoolConf`, `BlessConf` (tactic types). Assertions and the live counts are in §11. Do not hard-code table sizes. |

## 1. The item model and the 360-item budget

### 1.1 Locations first, items second

Archipelago requires the multiworld item count to equal the location count. This world has
**360 locations**, all real game checks (discovery 24 §1.1: 102 zones, 3 shared bosses,
17 clears, **50** mind levels, 10 tactics thresholds, **136** per-character zone-boss checks
(17 × 8) and **42** mind-crystal unlocks). **No non-game location is added.**

The first character deliberately does not need one. It is per-slot configuration
(`slot_data.starting_character`, §3.2), not a shuffled item, so a "session start" location would
exist for nothing and would add a fake check, a fake item, a fake id pair and a hard dependency
on the item stream before the player can even open the hero select. The budget is therefore

**360 locations = 360 placed item copies** (+ 1 precollected character item that is never placed).

| Thing | Item? | Location? | Where it comes from |
|---|---|---|---|
| Starting character | no | no | `slot_data.starting_character`, granted at login (§3.2) |
| The other N−1 characters | yes (`bbee_item_character_<actorId>`) | no | normal item pool (they unlock characters) |
| Everything else | yes | yes | §1.2 |

### 1.2 Default per-seed composition (360 copies)

| Family | Definitions | Copies per seed (default) | Classification | Source |
|---|---:|---:|---|---|
| Character | 17 | **16** (one is the starting character, no item) | progression | `BaseActorConf.actorId` |
| Zone access | 5 | 5 | progression | V1 zone gate (`Zone 2..6 Access`) |
| Potential line | 171 | **171** (all) | useful | `BaseActorPotentialConf` (`orderId != 99`) |
| Progressive Mind Upgrade | 1 | **10** (cap 50) | useful | `ConsciousLevelConf` + V1 policy |
| Mind crystal | 42 | 42 | useful | PC `ConsciousCrystalPool` + `ConsciousCrystalConf` |
| Trap (3 tiers) | 3 | 61 (27 short / 20 zone / 14 run) | trap | `debuffPool 1` (15 effects) |
| Filler (4 kinds) | 4 | 55 (weights 28 EP / 27 repair / 14 AP / 14 frag) | filler | Exchange Points / `ActorAttrMgr` / `Currency_1` / `ConsciousCrystalFrag` |
| **Total** | **243** | **360** | | |

The trap split (27/20/14) and filler split (28/27/14/14) are default weights; they absorb the
budget. The two mind-currency filler definitions landed with #80 and the catalog now has 243
definitions. A `trap_percentage`-style option can move copies between traps and filler without
changing the total. The potential-line count is no longer sampled: **all 171 normal lines are items**, so no
line is unobtainable in a seed. With fewer than 17 entitled actors (missing DLC, or `special`
actors dropped), the same arithmetic applies with N−1 character items and the location list is
reduced by the matching per-character checks (discovery 24 §1.3).

### 1.3 Why all 171 lines fit now

The 360-location budget leaves `360 − 16 characters − 5 zone-access − 10 mind copies − 42
crystals = 287` slots for potential lines plus traps/filler. All 171 lines fit, with **116**
slots left for the trap/filler defaults (61 + 55). This is why the earlier “sample 102 of 171” rule is gone: the
new zone-boss and crystal locations expanded the budget enough to include every potential line. If a world option lowers the line count, the removed lines become unobtainable (the
server-side sampler filters them out); the default does not do that.

## 2. The catalog

### 2.1 Item definitions

| Family | Numeric AP id range | Key pattern | AP item name | Copies |
|---|---|---|---|---:|
| Character | `6200000–6200999` (17 used: `6200001–6200017`) | `bbee_item_character_<actorId>` | `Character: <English name>` | 16 (the 17th is the starting character) |
| Zone access | `6206000–6206999` (5 used: `6206001–6206005`) | `bbee_item_zone_access_<n>` | `Zone <n> Access` | 1 |
| Potential line | `6201000–6201999` (171 used: `6201001–6201171`) | `bbee_item_potential_<actorId>_<orderId>` | `<Actor> — <Line>` (order suffix on duplicates) | 1 |
| Mind upgrade | `6202000–6202999` (`6202001` used) | `bbee_item_mind_upgrade` | `Progressive Mind Upgrade` | 10 |
| Mind crystal | `6203000–6203999` (42 used: `6203001–6203042`) | `bbee_item_mind_crystal_<crystalId>` | localized `ConsciousCrystal_<id>` name | 1 |
| Trap | `6204000–6204999` (`6204001–6204003` used) | `bbee_item_trap_short` / `_zone` / `_run` | `Trap: Short Curse` / `Zone Curse` / `Run Curse` | weighted |
| Filler | `6205000–6205999` (`6205001–6205004` used) | `bbee_item_filler_ep` / `_heal` / `_ap` / `_frag` | `Filler: Exchange Points` / `Repair Kit` / `AP` / `Fragmented Mind` | weighted |

The full 243-row definition table (`itemId`, key, AP name, category, max copies, role, effect,
source) is [`docs/data/23-item_catalog.csv`](../data/23-item_catalog.csv). **Every item definition
has a numeric AP item id**; the id ranges above are frozen. Character rows are `poolRole=sampled`:
the world places **N−1 of the 17** per seed, so the CSV's `maxCopies` sum is 361 while the actual
per-seed placed total is **360** (the 17th character is `slot_data.starting_character`). The
per-line and per-crystal tables are separate because they are long and regenerated from game
data:

- [`docs/data/23-potential_items.csv`](../data/23-potential_items.csv) — 171 rows.
- [`docs/data/23-mind_crystals.csv`](../data/23-mind_crystals.csv) — 42 PC-pool crystals.

### 2.2 Numeric AP item ids (mandatory)

Archipelago items are integers on the wire; a name/key alone is not an item. Every definition in
the catalog has one stable positive `itemId`; **all 243 ids are inside `6200000–6300000`** (the
used values are `6200001–6206005`):

| Range | Family | Used |
|---|---|---:|
| `6200000–6200999` | Characters | `6200001–6200017` |
| `6201000–6201999` | Potential lines | `6201001–6201171` |
| `6202000–6202999` | Mind items | `6202001` |
| `6203000–6203999` | Mind crystals | `6203001–6203042` |
| `6204000–6204999` | Traps | `6204001–6204003` |
| `6205000–6205999` | Filler | `6205001–6205004` |
| `6206000–6206999` | Zone access | `6206001–6206005` |
| `6207000–6299999` | Reserved for future families | — |

* `6200018` and the key `bbee_item_bootstrap_character` are **retired** (2026-11-25): the
  Bootstrap Character item was replaced by `slot_data.starting_character` (§3.2). Retired ids are
  never renumbered, reused or regenerated.
* The **world owns** these ids; the plugin never allocates or guesses one.
* Ranges are fixed; a new character uses the next free id in `6200000–6200999`, a new line
  the next free id in `6201000–6201999`, a new zone access in `6206000–6206999`, etc. If a range is exhausted, open a new category range; never
  renumber or reuse an id.
* The numeric id is independent of the key/name. Keys are for logs and `slot_data`; the wire item
  is the integer.
* Duplicate copies (mind upgrade, traps, filler) share the same numeric id; the count is in the
  item pool, not the id.
* The AP server and the multiworld only ever see the integer; the mod maps it back through
  `slot_data.item_ids`.

### 2.3 Display names are world-owned

The world builds the AP item names from the same derived tables. The plugin only needs the
**numeric id → key map** (`slot_data.item_ids`) plus an optional name→key fallback
(`slot_data.item_keys`); it never derives a key from a localized name and never guesses a numeric
id. Character and potential names are stable English strings from the local dumps. Crystal
display names come from the game’s `ConsciousCrystal_<id>` localization (captured by a runtime
dump); the stable AP identity is the key `bbee_item_mind_crystal_<crystalId>` and its numeric id.

## 3. Character items and the starting character (17 definitions, 16 placed per seed)

| actorId | Character | Item key | Notes |
|---|---|---|---|
| `100101` | Ragna the Bloodedge | `bbee_item_character_100101` | |
| `100201` | Jin Kisaragi | `bbee_item_character_100201` | |
| `100301` | Noel Vermillion | `bbee_item_character_100301` | |
| `100401` | Rachel Alucard | `bbee_item_character_100401` | DLC (`unlockType 4`) |
| `100501` | Taokaka | `bbee_item_character_100501` | |
| `101101` | Hakumen | `bbee_item_character_101101` | |
| `101401` | Hazama | `bbee_item_character_101401` | DLC |
| `101801` | Platinum the Trinity | `bbee_item_character_101801` | |
| `102201` | Bullet | `bbee_item_character_102201` | DLC |
| `102501` | Kokonoe | `bbee_item_character_102501` | |
| `102801` | Λ-No.11- | `bbee_item_character_102801` | |
| `102901` | Hibiki Kohaku | `bbee_item_character_102901` | tutorial hero is not ownership |
| `103101` | Naoto Kurogane | `bbee_item_character_103101` | DLC |
| `103401` | Es | `bbee_item_character_103401` | |
| `103501` | Mai Natsume | `bbee_item_character_103501` | |
| `103701` | ICEY | `bbee_item_character_103701` | `special = true`, `unlockType 6` |
| `103801` | The Prisoner | `bbee_item_character_103801` | `special = true`, `unlockType 6` |

### 3.1 Effect and grant path

Receiving a normal character item **unlocks and owns** that actor, using the discovery 03/05 grant
path (`AddResource(..., STResource{BaseActor, actorId, 1})`, then `GetChangePack()` +
`RC.UpdateChanges(...)` after login). The **starting character** from `slot_data` uses the same
path, but its trigger is login, not an item receipt (§3.2). Those are the only two ways a
character becomes owned; the natural conversion (`ApiResourceConvert` → `ResConverter`) stays
blocked, and the `BaseActor` firewall stays in place.

* Duplicate receipt is a **no-op**: `baseActorPack.dict` already has the actor; the game takes the
  existing entry (`delta 0`) and no side effects fire. The AP log should still record it.
* Do **not** send a character item for an actor the save already owns via adoption: adoption
  mirrors the owned set from `baseActorPack.dict` and advances the ledger.
* DLC: `SdkManager.IsDlcInstalled(U.GetActorDLCId(actorId))` must be true before the grant; a
  missing pack is a connect-time block (discovery 21). The world must know the player’s owned DLC
  (`dlc_owned`/YAML) and **exclude unowned DLC actors from the character pool and from the
  starting-character draw**. Otherwise the seed is unplayable. If a DLC actor is
  excluded, its 6-zone + clear locations must be excluded from the location list (or declared
  unreachable); leaving them in a `full`-accessibility seed makes the seed uncompletable.
* Special actors: they are grantable like any actor (discovery 03 §5.5). The 2026-11-25
  `BbEeUnlockAllPoc` test confirmed that ICEY and The Prisoner can start a **normal Breed** run,
  so both stay in the item pool and the location table; N stays 17 when every DLC pack is owned.

### 3.2 The starting character (owner decision, 2026-11-25)

No character is pre-collected. A fresh save owns zero actors, the hero select hides `BtnConfirm`
(discovery 05 §2.5), and no location is checkable before a run. The first character must therefore
exist before the first run, and it is **configuration, not a shuffled item**:

* it cannot be found anywhere else, so it is not an item;
* it can only ever be granted on the player's own login, so it is not a location;
* it must be reproducible for a seed+slot, so it is published data.

The world selects it per slot and publishes `slot_data.starting_character`; the mod grants it at
the login seam. This replaces the Bootstrap Character item / `bbee_start` location design
(pre-merge review, 2026-11-25) and supersedes discovery 05's fixed `starting_character` grant: the
field name is the same, but the actor is now selected by the N−1/N rule instead of being fixed by
the player.

#### 3.2.1 World: selection, publication, logic

1. **Entitled set.** Start from `BaseActorConf` (17) and drop every actor whose DLC/content tag is
   not owned (`dlc_owned` in the YAML, checked against `SdkManager.IsDlcInstalled`). **Keep** the
   `special` actors: ICEY and The Prisoner were verified to start a normal Breed run on
   2026-11-25. Call the result **N**; with every DLC pack N = 17.
2. **Selection.** Draw the starting actor from those N with a **per-slot RNG** derived only from
   (seed, player slot) — `multiworld.per_slot_randoms[player]` when available, otherwise
   `random.Random((seed, slot))`. Never use the shared multiworld RNG, a shuffle of the pool, or
   the fill order: those change when unrelated options or player order change, and the starting
   character must not.
3. **YAML bias.** `starting_character: random | <actorId>` (default `random`). An explicit id must
   be in the entitled set, otherwise generation fails loudly instead of silently randomizing.
4. **The other N−1 actors** become the normal `bbee_item_character_<actorId>` items in the pool.
   The starting actor's item is **created for logic but never placed**: `create_item` it,
   `push_precollected` it, and keep it out of the item pool. The generator then starts the player
   with exactly one character, which is what the 3-clear goal and every run-gated location need,
   while `itempool == locations` (360) stays true. The precollected item is never sent to any
   client, so it cannot leak to another player and needs no location.
5. **Publish** `starting_character` (int), `characters` (the N−1 item actors), the actor→item maps
   and `dlc_characters`. Do not publish the precollected item as something to wait for: the AP
   server does not send precollected items, and the mod must grant from `starting_character`, not
   from the item stream.
6. **No cross-player uniqueness.** Two slots may draw the same actor; with 17 actors and any
   multiworld size that is expected. The guarantee is **independence and reproducibility**, never
   "different from every other player". Never assert uniqueness in the world or the plugin.

#### 3.2.2 Plugin: one grant per save, at the login seam

The grant is the normal character grant (§3.1) with reason `Gm` (the `BaseActor` firewall must not
drop it), executed at the `ModelPlayer.Login` postfix — before any hero select can appear — and
recorded in the `bbee_ap` ledger. Rules, in order:

1. **Validate the contract before granting.** `starting_character` must be an integer, must be one
   of the 17 known actors, must be entitled (`IsDlcInstalled`), and must **not** appear in
   `characters`; every id in `characters` must also be a known, entitled, unique actor. A
   violation is a connect-time block with an explicit message. Never guess, never
   substitute another actor, never grant twice.
2. **First login of a save** (no `starting_character` in the ledger): grant it, then write
   `{starting_character, seed, slot}` to the ledger. The grant is a keyed set add, so a crash
   between the grant and the write is repaired on the next login.
3. **Later logins, same actor:** grant only if the save does not own it (backup/restore repair);
   otherwise no-op. Never re-record.
4. **Later logins, different actor:** do **not** grant. Log `slot_data changed for this save` and
   show a message. This is the guard against a regenerated seed or a reordered player list
   silently handing the save a second free character.
5. **Offline login:** slot_data is unknown, so grant the ledger's `starting_character` if the save
   does not own it. If the ledger is empty too, grant nothing and show "waiting for Archipelago"
   (the firewall keeps the save empty, so no run can start). The grant is retried at the next
   successful login/handshake.
6. **Adoption of an existing save:** do not revoke anything. Record the slot's
   `starting_character`; grant only when the save owns **no** actor, or when the ledger is empty
   **and** the published actor is already owned (then just record it). A save that owns characters
   but not the published starting actor is an adoption mismatch — not a licence for a bonus
   character.
7. **Every grant is a keyed no-op if already owned.** Proven in game: a repeated grant logged
   `before=1 after=1` (§3.2.5).

#### 3.2.3 New-save sequence and resilience matrix

The supported V1 path is a **new save created after the mod is installed** (the firewall must be
active at boot, discovery 05 §4). Sequence:

1. Install the mod; the `AddResource` firewall, token cleanup and conversion block are installed at
   boot, before any save loads.
2. Create a new save slot. The AP mod keeps its own namespace (`Ap/Save/<slot>`, discovery 06), so
   vanilla saves are untouched.
3. Connect from the menu; the client validates seed/slot/team and receives `slot_data`.
4. Load the save → login → zero actors, empty ledger → the mod grants `starting_character` → toast.
5. Hero select shows exactly one actor; the first run can start. Later character items add actors
   through `RC.UpdateChanges` and refresh the hero select without a restart.

The same rules expressed as failure handling:

| Situation | Required behavior |
|---|---|
| New AP save, connected at first login | grant `starting_character`, record ledger, hero select shows exactly 1 actor |
| New AP save, game loaded before a connection | grant nothing; "waiting for Archipelago"; grant at the next login/handshake |
| Relaunch, same seed+slot | ledger matches, actor owned → no-op |
| Save restored from a backup made before the grant | ledger matches, actor missing → re-grant (repair) |
| Save deleted, new save created | empty ledger → grant again |
| Regenerated seed / reordered players → different actor | refuse, message, existing save untouched |
| Save copied from another slot (seed/slot mismatch) | existing seed/slot validation rejects the session; no grant, no item application |
| DLC uninstalled after generation | `IsDlcInstalled` fails → connect-time block ("requires DLC"), never substitute |
| `special` actor cannot run Breed | world removes it from the entitled set before the draw |
| YAML `starting_character` not entitled | generation error |
| `starting_character` also present in `characters` | connect-time block (inconsistent slot_data) |
| Two players draw the same actor | allowed; the world must not promise uniqueness |
| Firewall not installed on the save | the save may already own DLC/token actors; that save is not a valid AP save (discovery 05 §4) — do not treat its actors as items |
| Ledger lost but save owns the actor | no-op (the owned set is the safety net) |
| Received-items replay (`index: 0`) | irrelevant to the starting character; it must never be granted from the stream |

The ledger fields are `starting_character` (int), `seed`, `slot`, and `granted_at` (log only).
`bbee_ap` is per save+slot (discovery 17); `ap-session.json` is a mirror, not authority.

#### 3.2.4 Why not a bootstrap location + locked item

The earlier design added a `bbee_start` location whose locked item carried the excluded character.
It worked, but it bought visibility at the cost of coupling:

| | `slot_data.starting_character` (adopted) | `bbee_start` + locked item (rejected) |
|---|---|---|
| Budget | 360 locations = 360 placed items | 361 = 360 + 1 fake check |
| Grant timing | in the `Connected` login response | depends on the `index: 0` item replay |
| Failure mode | missing/invalid field → blocked at connect | missed replay → zero characters, no `BtnConfirm` |
| Ids | none (actor id only) | extra item id + location id |
| Logic | precollected item, never placed | item placed locally at a fake check |
| Visibility | plugin logs a toast at login | shows in the client item list |

Discovery 22 measured that login returns **before** the item replay is processed, and that an
empty stream sends no `ReceivedItems` packet at all. Making playability depend on that ordering is
the one thing this design removes. The cost — the live client item list does not show the starting
character — is covered by the login toast/log line, the plugin's persisted session data, and the
fact that `slot_data` stays available to tools that read it (e.g. Universal Tracker via the
WebHost API).

#### 3.2.5 Runtime validation (2026-11-25, throwaway POC)

The grant shape in §3.1 was exercised on a retail profile: `AddResource(Gm, 0,
STResource{BaseActor, actorId, 1})` + `RC.UpdateChanges(GetChangePack().list)` makes the actor
owned and selectable **immediately after login** (no restart), a re-grant is a no-op
(`before=1 after=1`), and the server model (`baseActorPack.dict`) and the client mirror
(`DB.BaseActor`) agree. The same session reproduced the two vanilla ownership leaks — 3 DLC
auto-grants plus the quest-1 `Item 4001` token purchase, 4 characters the world never placed — so
the discovery 05 §4 firewall is a V1 prerequisite for this design too. Details: discovery 05 §6.6.

**Login timing.** The grant must run at (or before) the login seam rather than waiting for the
lobby: zero owned actors hides `BtnConfirm` (discovery 05 §2.5), and slot_data is already known
from the `Connected` packet. The POC also showed that a later grant still refreshes the hero
select, which is the fallback when the player connects after loading the save.

### 3.3 Zone access items (5, progression, shared)

Zone 1 is always open. Zones 2–6 each require one **shared** progression item:

| Item key | AP name | Zone | Numeric id |
|---|---|---|---:|
| `bbee_item_zone_access_2` | `Zone 2 Access` | 2 | `6206001` |
| `bbee_item_zone_access_3` | `Zone 3 Access` | 3 | `6206002` |
| `bbee_item_zone_access_4` | `Zone 4 Access` | 4 | `6206003` |
| `bbee_item_zone_access_5` | `Zone 5 Access` | 5 | `6206004` |
| `bbee_item_zone_access_6` | `Zone 6 Access` | 6 | `6206005` |

* Classification `progression`: a Normal clear needs zones 2–4, so the world must place those
  three items before the goal. Zones 5–6 are needed only for Master/Expert checks; they are
  `progression` in the catalog but optional for the 3-clear goal.
* **Shared across all characters.** One receipt unlocks the zone for every character in the
  save+slot; the AP state is a set of unlocked zone numbers. There is no per-character copy and
  max 1 copy per seed.
* Receiving the item does not teleport or mutate the run. The gate is evaluated at the **phase
  transition**: after finishing zone n, before entering zone n+1, the mod checks the ledger for
  `zone_access_(n+1)`.
* **Locked transition:** if the item is missing, show a native message/dialog (“Zone N locked —
  find Zone N Access”), send the finished zone’s check (and any boss/clear check already earned),
  then call `BattleBreedRun.Quit(LoseQuit)` **instead of** entering the locked phase. The run ends
  with the loss result; it is not a clear, not a victory and must not send a DeathLink echo. The
  locked phase is never loaded, so no loot/rooms/checks from it.
* **Normal clear boundary:** zone 4 is the final phase on Normal, so no Zone 5 Access is needed to
  clear. Master needs Zone 5; Expert needs Zones 5 and 6.
* **Restore/load:** if a run is restored with `currentPhase >= 2` and the current zone’s item is
  missing (old save/adoption), force the loss at the next `breedStageInit` (before the room
  starts). Never grant a zone from the save’s `currentPhase`; the AP item set is the authority.
* **Sequence:** receiving Zone 4 without Zones 2–3 does not bypass Zone 3; the run still ends at
  the first missing zone. The world should place 2→3→4 in logic order (or at least all three
  before the goal).
* **Hooks:** gate `BattleBreedRun.FinishPhase` (before it creates the next virtual stage) and
  `BattleBreedRunUtil.RequestEnterNextPhase` (before the server call), plus the restore
  `breedStageInit` check. Check the **ledger**, not a cached UI set; the AP pump and the phase
  transition both run on the main thread.
* Idempotency: set add; duplicate is a no-op. A receipt outside a run just updates the unlocked
  set and has no immediate effect.

## 4. Potential line items (171, useful)

### 4.1 The enumerable set

Live `BaseActorPotentialConf` (2026-11-25): **562 rows**, **188 distinct `(actorId, orderId)`
lines**. 17 lines are the order-99 “Potential Unleashed” damage line; **171 are normal lines**:

| Character | Lines | Character | Lines |
|---|---:|---|---:|
| Ragna `100101` | 11 | Kokonoe `102501` | 9 |
| Jin `100201` | 11 | Λ-No.11- `102801` | 12 |
| Noel `100301` | 9 | Hibiki `102901` | 12 |
| Rachel `100401` | 12 | Naoto `103101` | 10 |
| Taokaka `100501` | 10 | Es `103401` | 10 |
| Hakumen `101101` | 10 | Mai `103501` | 9 |
| Hazama `101401` | 9 | ICEY `103701` | 10 |
| Platinum `101801` | 9 | The Prisoner `103801` | 7 |
| Bullet `102201` | 11 | **Total** | **171** |

The per-line IDs, names, constituent potential ids and item keys are in
[`docs/data/23-potential_items.csv`](../data/23-potential_items.csv), derived from the table and
the icon/name mapping in `docs/data/potential_dump.txt`.

**Hazama caveat:** orders 2 and 3 are both named “Serpent’s Snare” and share row `6606`; the
line-level count is 9, but the per-line row counts sum to one more than the 545 normal rows.
The item identity is still the pair, so the two lines are two items. Their display names carry
`[2]`/`[3]` suffixes to stay unique.

### 4.2 What the item does

A line item makes the line’s rows **eligible for future offers** in the current and later runs
(discovery 11 §6.1). It does not grant a potential immediately, does not write the save, and is
persistent AP state, not run state. The filter is the server-side sampler
(`OrderPotentialRandomGenerator.RandomAllOrderPotential`) plus the `fillDamagePotential` gate.
A line with no unlocked rows simply does not appear.

### 4.3 Cross-line prerequisites

The 171 lines reference 35 cross-line `preLabels`. The mod should expand the unlocked line set
transitively through `preLabels` when a line is received (and treat the six non-potential
`preLabels` as satisfied by their own line, discovery 11 §6.3), so no row is dead. The world may
also include prerequisite lines together; the transitive expansion is the safety net.

### 4.4 All 171 lines are items

The 360-location budget fits every normal line, so there is no sampling. Every `(actorId,
orderId)` line is a real item in every seed; the player can unlock any line. If a future world
option lowers the line count, the removed lines become unobtainable (the server-side sampler
filters them out); the default does not do that.

### 4.5 Damage lines are not items (owner decision)

The 17 order-99 rows (`Potential Unleashed`) stay **unconditional**: the damage line is the
vanilla filler for the offer pool and is always available. This avoids an empty offer pool on a
fresh save when no normal line is unlocked. They are not locations and not items.

> **Amendment (2026-11-27, #76).** Issue #76 tightened this: a run with no unlocked line
> must generate no potential card and no Skill room/device, and the order-99 filler must
> not leak from `fillDamagePotential`. The deployed predicate therefore only allows order
> 99 when its own line is unlocked. Since the V1 world has no order-99 items, the filler is
> effectively disabled in AP runs. See
> [`../reference/76-potential-gating.md`](../reference/76-potential-gating.md).

## 5. Mind upgrades and crystals (52 useful copies)

### 5.1 Progressive Mind Upgrade (1 item, 10 copies)

* Key `bbee_item_mind_upgrade`, name `Progressive Mind Upgrade`, **10 copies**.
* Each copy raises the **effective** cap by 5:
  `effectiveMindLevel = min(consciousInfo.level, 5 × copies, 50)`.
* 0 copies → effective 0: no mind attrs/effects, but the **raw-level** checks still fire.
  Leveling raw 1→50 sends `bbee_mind_level_2..50` (level 1 is the save's start value) without
  any copy.

> **2026-11-29 annotation (#116).** The world now ships `bbee_mind_level_2..50` (49 checks):
> `ModelPlayer.Login` sets `consciousInfo.level = 1` on a new save, so level 1 would fire for
> free and is not a milestone. The raw-prefix adoption rule follows the same catalog.
* 10 copies → effective cap 50. The item raises the effective cap; the player still levels
  raw in game.
* The applied count is the **#17 ledger count** (0..10), not the raw received-item length and not
  a UI event counter. Extra copies beyond 10 are ignored.
* Classification `useful` for the goal. The 49 mind-level checks follow raw progression and are
  not gated by copies; the copies are power/comfort (effective attrs/slots), not check access.
  They are not required for the 3-clear victory.

**Live-table correction:** `ConsciousLevelConf` has **91 rows** (levels 1–91), so the V1 **50**
cap is within the game table. It is a **design/policy cap** (10 copies × 5). The game’s
`ConsciousCrystalSlotConf` still unlocks only six crystal slots at 5/10/15/20/25/30; levels
31–50 grant the mind attrs/effects but no additional crystal slot. The observed raw level 32 is
normal; the clamp to 50 must stay, and discovery 24’s old “assert 30 rows / cap 30” wording is
superseded.

### 5.2 Mind crystals (42 items + 39 unlock locations)

Mind crystals are **V1** (owner review 2026-11-25): 42 items and 39 unlock locations.

> **2026-11-29 annotation (#115).** Crystals 24 (Straightforward), 33 (Plenty of Chances) and
> 45 (Mixture Replenishment) are granted by `CheckCrystalStatus` when the NPC quests reach
> `Reward` at login (the #86 bootstrap forces those quests). The vanilla grant is kept, but
> those three have **no location** (the mod has a frozen exclusion set); their items stay in the
> pool and still gate equipping.

* One item per PC-pool crystal: `bbee_item_mind_crystal_<crystalId>`, 42 definitions, all in the
  default per-seed pool.
* One location per first acquisition: `bbee_mind_crystal_<crystalId>`, 39 locations (see
  discovery 24 §14.3; 24/33/45 are excluded). The location fires once when the save first owns
  the crystal; a crystal level-up (1→2→3) is not a new location.
* Effect: the crystal becomes **equippable**. The game may unlock/purchase it in-game
  (fragments, crystal task, quest reward); the purchase stays **visibly unlocked**. Until the
  AP item arrives, `ModifyCrystalSlot` rejects equipping, the detail text says
  `AP item required to equip`, and `GetConsciousCrystalEffects`/`GetConsciousCrystalScore` skip
  it. The item does not block the purchase action.
* The PC pool is `Misc.consciousMisc.poolId = 2` (42 crystals: `2..56` minus
  `1, 9, 11, 12, 19, 26, 27, 29, 30, 31, 32`). `ConsciousCrystalConf` has 53 PC ids × 3 levels
  with score 20/30/40; the 11 conf-only ids are not in either pool and get no item/location.
* A save crystal outside the pool is logged and ignored; it stays locked and has no location.
* Data: [`docs/data/23-mind_crystals.csv`](../data/23-mind_crystals.csv).
* The game resolves the crystal name with
  `ResourceUtil.GetName(EResourceType.ConsciousCrystal, id)` → `U.GetLocale("ConsciousCrystal_" +
  id)`. The offline localization table is hash-keyed; the 42 names were captured from the live
  game with a one-time runtime dump and committed to `23-mind_crystals.csv` / `23-item_catalog.csv`
  / `24-location_catalog.csv` (for example `Bloodthirst`, `Respite`, `Flow State`). The runtime
  dump stays available for future game updates. The stable keys remain
  `bbee_item_mind_crystal_<crystalId>` / `bbee_mind_crystal_<crystalId>`; the numeric AP ids do
  not change. The captured item names are unique; if a future update introduces a duplicate, the
  id is appended for uniqueness.
* Crystal **upgrades** use the `ConsciousCrystalFrag` currency only: level 2 costs **2**
  fragments and level 3 costs **3** fragments (maximum level). It is not an unlock or
  mind-level currency.

## 6. Traps (3 tiers over 15 effects)

### 6.1 One shared debuff pool

The game’s individual Breed dungeons (`1000`–`1003`, `3000`–`3004`) use `debuffPool = 1`; pool 1
has exactly **15** entries (`BreedDungeonSanBuffPoolConf`), all run-persistent
(`modeRound.effectRound = 999`). These are the 15 curated curses from discovery 13 §5.1. V1 merges
them into **one effect pool**: a trap receipt picks one and applies it for the tier’s duration.

| buffId | Name | Effect | Severity |
|---|---|---|---|
| 8002 | MP Recovery ↓ | MP recovery −30% | S1 |
| 8003 | HP Boost | Standard enemies +20% HP | S1 |
| 8009 | Afterlife Bomb | 30% on enemy death: 200 explosive damage | S2 |
| 8015 | Extra Armor | Standard enemies +20% HP as armor | S2 |
| 8020 | Tele-Hunter | Enemies teleport to you out of detection, 5 s CD | S1 |
| 8024 | Skill DMG Reduction | Skill damage −30% | S2 |
| 8025 | Attack DMG Reduction | Attack damage −30% | S2 |
| 8027 | More Damage Taken | Damage taken +30% | S3 |
| 8031 | Legacy Recovery ↓ | Legacy cooldown +30% | S1 |
| 8038 | Chance High HP | 20% chance an enemy has +50% HP | S1 |
| 8039 | Intermittent Thunder | Every 10 s: 100 damage | S2 |
| 8040 | Intermittent Butterflies | Every 10 s: 100 damage, butterflies killable | S1 |
| 8053 | Mixture Less Effective | HP mixtures heal −50% | S2 |
| 8055 | Fewer Rewards | Exchange Points −10% | S1 |
| 8057 | Killstreak DMG Reduction | Below 3 killstreak: damage −30% | S1 |

The `debuffPool` field is confirmed on the installed build (16 `BreedDungeonConf` rows: individual
1000–1003 and 3000–3004 use 1, team 2001–2003/4001–4002 use 11). Off-pool entries (`8016`/`8017`)
are **not** in V1; they have no localized HUD strings.

### 6.2 The three tiers

| Item key | AP name | Duration | Default copies | Random effect pool |
|---|---|---|---:|---|
| `bbee_item_trap_short` | `Trap: Short Curse` | **5 room finishes** | 22 | Any S1–S3 |
| `bbee_item_trap_zone` | `Trap: Zone Curse` | **rest of the current zone (phase)** | 17 | S1–S2 |
| `bbee_item_trap_run` | `Trap: Run Curse` | **entire Breed run** (until `dungeon.finished`/`clear()`) | 13 | S1–S2 (S3 only if configured) |

The severity caps are a balance recommendation, not a game constraint: an S3 debuff for a whole
run can be brick-adjacent with a bad build. A local config can widen them.

### 6.3 Lifecycle and state

* Trap items are **effects, not desired state**. Each receipt is one trap application; the
  `index: 0` replay must only advance the cursor (discovery 17). Queue by stream index in the
  `bbee_ap` ledger.
* A buff trap is added at the room-finish boundary (`ModelBreedDungeon.UpdateBuffInfo`, before
  `BuildFinishRes`) so the room-clear HUD confirms it; `applySanBuffs()` activates it in the next
  room. EP and a Repair Kit are applied on the next main-thread tick while the run is active; the `breedSelfPlayerLoad` prefix covers kits queued before the room.
* Expiry: the AP layer owns the duration because the game treats pool-1 entries as run-persistent.
  Store `{tier, buffId, expiresAt}` in the ledger:
  - short: `expiresAt = roomCounter + 5` (monotonic room counter; not a decrementing counter);
  - zone: expire on the next `phaseIndex` change (or run end);
  - run: expire at `ModelBreedDungeon.clear()`/run end.
* Remove every AP-owned row by `buffId` at expiry; dedupe by `buffId` (model and run copy can
  share the array, discovery 13 §5.5). If a second trap of the same debuff arrives, extend or
  replace per a documented policy; never add a second row.
* If the trap is received outside a run, keep it pending; apply at the first room-finish/direct
  boundary of the next run. Never apply from the socket callback, menu, prep or after
  `dungeon.finished`.

## 7. Filler (4 kinds)

| Item key | AP name | Effect | Default weight |
|---|---|---|---:|
| `bbee_item_filler_ep` | `Filler: Exchange Points` | +200 **Exchange Points (EP)** (`EBreedDungeonResType.Coin = 5`) at the next safe boundary | 28 |
| `bbee_item_filler_heal` | `Filler: Repair Kit` | +1 usable Repair Kit (run healing flask) at the next room load if the flask count is below max (`ActorAttrMgr.HealthFlaskCount`) | 27 |
| `bbee_item_filler_ap` | `Filler: AP` | +10000 **AP**, the Mind Upgrade currency (`EResourceType.Currency` id `1`), at the next safe meta boundary | 14 |
| `bbee_item_filler_frag` | `Filler: Fragmented Mind` | +2 **Fragmented Mind**, the Mind Crystal upgrade currency (`EResourceType.ConsciousCrystalFrag`), at the next safe meta boundary | 14 |

All four are one-shot effects and follow the trap replay rule (queue by stream index; never
replay). They do not affect logic. The weight split fills the actual 55-copy budget; the world
may split it differently or replace some with traps, but the total stays 360.

### 7.1 Buffering outside a Breed run

All fillers are **buffered**, never dropped and never applied from the socket callback:

* On receipt, append a pending filler record (`{kind: ep|heal|ap|frag, amount}`) to the
  `bbee_ap` ledger, whatever the current screen/mode. The ledger `fillerBalances` tracks all
  four totals.
* If a Breed run is active, the pending filler is applied on the next safe main-thread tick:
  EP immediately through the run's server resource model; a Repair Kit refills a used flask or
  adds an extra usable flask while `remain < max`. If the flasks are full the kit stays queued
  and is granted as soon as a flask is used. A kit queued before the room is added at the
  room-load prefix so the player is created with it.
* AP and Fragmented Mind are save-level meta currencies. They are consumed at the first safe
  **lobby** main-thread tick after receipt (the #80 implementation deliberately does not apply
  them at a room start). They do **not** require a Breed run and are not cleared by a run end.
* If no Breed run is active (lobby, title, prep, another mode, run ended), EP/repair stay in
  the ledger until the next Breed run; AP/fragments are applied at the next safe main-thread
  tick (lobby/login) instead of waiting for a run. All pending fillers survive reconnect,
  relaunch and save load.
* EP amounts are summed and applied together; repair kits remain separate charges (one consumed
  per tick or room load until the queue is empty). AP and Fragmented Mind are summed and
  applied through the normal resource path.
* The `index: 0` replay only advances the cursor; it never re-buffers a historical filler
  (discovery 17).
* A full pending queue is visible in the AP log / details panel; it is per save+slot like the
  rest of the ledger.

## 8. Classification and beatability

### 8.1 Classification

| Category | Items | Why |
|---|---|---|
| `progression` | 16 character items + 5 zone-access items (+ the free starting character) | Without a character no location can be checked and no clear can happen; a Normal clear needs Zone 2–4 Access. The goal needs any **3** characters, one of which is the starting character. |
| `useful` | 171 potential lines, 10 mind copies, 42 crystals | Power/comfort/optional-check access. Not required for the 3-clear goal. |
| `trap` | 3 tiers, 61 copies | Negative effects; never in logic. |
| `filler` | 4 kinds, 55 copies | Harmless economy/heal/mind currency; never in logic. |

The mind-level checks are a special case: they fire on the **raw** in-game level, so they are
reachable regardless of `Progressive Mind Upgrade` copies. The copies only cap the effective
level that the game applies (attrs/slots/effects). The checks are `useful`/optional for the goal.

### 8.2 Why 3 clears are beatable

* A clear is a winning quit plus a finished final phase (discovery 09). Normal has `maxPhase 4`,
  so a **Normal run can clear**; Expert is not required for the goal.
* The three V1 bosses are shared optional checks; a clear does not require them (discovery 09/10).
* Mind levels, crystals, zone-boss checks, tactics thresholds and zone 5–6 checks are
  optional under the goal. They must never be prerequisites for the 3 clears.
* Potential lines are not a hard requirement: the starting loadout (`init` rows) gives the base
  kit (discovery 11 §2.3), and an empty offer pool makes the room fall back to another reward type.
  The world may still require a small line set for survivability; if it does, it must treat those
  lines as progression and budget them.
* The hard progression items are **characters plus Zone 2–4 Access**. The world must place at
  least 3 characters and place Zone 2, 3 and 4 Access before the goal. The starting character is
  guaranteed by `slot_data` (§3.2) and gives the baseline of one; the 16 items supply the rest.
  Zone 5–6 Access is optional (Master/Expert checks only).
* DLC: a character item whose pack is not installed cannot be granted; the seed must exclude
  unowned DLC actors (or block at connect). The starting character must never be an unowned DLC
  actor.
* Zones 5–6 need Master/Expert (and their access items). That is #20’s forced-max-difficulty
  dependency; it affects optional checks, not the goal.
* A missing zone-access item ends the run at the transition (forced loss), so the world must not
  place Zone 2–4 Access after the goal is required; the generator logic has to treat them as
  progression.

### 8.3 What would break beatability

| Failure | Guard |
|---|---|
| Fewer than 3 characters reachable | World goal logic requires 3 characters; 16 are `progression` and the starting character is precollected at generation. |
| No character before the first run | `slot_data.starting_character` granted at login (§3.2); the world precollects it so logic starts with one. |
| Unowned DLC character as the start or in the pool | `dlc_owned` in the world; exclude unowned DLC before the draw; connect gate. |
| No character available at all | The login grant guarantees one even on a save with zero actors; the 16 items supply the rest. |
| Missing zone access before a clear | Place Zone 2/3/4 Access before the goal; a run ends at the first locked transition. |
| Mind-level checks required without copies | Never gate the goal on mind/crystal/tactics checks. |
| Potential lines required but not placed | World option; if required, count them in the budget. |

## 9. Idempotency and adoption

| Family | Re-receipt | Duplicate copy | Adoption from an existing save |
|---|---|---|---|
| Character | set add; no-op if owned | max 1 (N−1 per seed) | mirror `baseActorPack.dict`; do not re-grant |
| Starting character | grant from `slot_data` once per save; keyed no-op | 1 per save | ledger `starting_character`; grant only on an empty save, or repair an owned/missing actor; never a different actor |
| Potential line | set add; no-op | max 1 | **no** adoption from `potentialSelectList`/history; it is not ownership |
| Progressive Mind Upgrade | counter 0..10; clamp | no-op at 10 | ledger count; no ledger → 0 |
| Mind crystal | set add; no-op | max 1 | the item is the usability authority; the save-owned set is not converted |
| Zone access | set add (zone number); no-op | max 1 | not adopted from the save; only received items unlock zones |
| Trap tier | one-shot; queue once per stream index | repeatable by design | never replay history; pending queue survives saves |
| Filler | one-shot; queue once per stream index | repeatable | buffered in the ledger across saves/runs; EP/repair at the next run boundary, AP/fragments at the next safe meta boundary; never replay history |

Rules:

* Desired-state items are applied from the **#17 ledger** (cursor + prefix hash), not from the raw
  `ReceivedItems` replay length.
* One-shot items (traps, filler) are enqueued only for stream indexes **after** the saved cursor.
  An `index: 0` replay advances the cursor and never re-enqueues.
* Pending filler (EP, repair, AP and Fragmented Mind) is part of the ledger: it survives save
  load, reconnect and run end, and is cleared only when consumed. EP applies at the room start,
  a Repair Kit at the room load; AP/fragments apply at the first safe lobby tick. A repair
  charge is not consumed while the run's healing flasks are full.
* The `bbee_ap` ledger is per save/slot; config and `ap-session.json` are mirrors, not authority
  (discovery 17).
* On a brand-new AP save (empty ledger) the full stream applies; after adoption the ledger's
  desired-state sets are the truth. A save’s progression never becomes an item.

## 10. Stable keys, names and the slot_data contract

### 10.1 Keys

```
bbee_item_character_<actorId>                 17 definitions (16 placed per seed)
bbee_item_potential_<actorId>_<orderId>       171
bbee_item_mind_upgrade                           1 (10 copies)
bbee_item_mind_crystal_<crystalId>              42
bbee_item_zone_access_<n>                        5 (zones 2..6)
bbee_item_trap_short|zone|run                    3
bbee_item_filler_ep|_heal|_ap|_frag             4
bbee_mind_crystal_<crystalId>                  42 locations
bbee_<actorId>_zoneboss_<BossId>               136 locations
bbee_mind_level_<n>                            50 locations (1..50)
```

> **2026-11-29 annotation (#115/#116).** The shipped catalog is `bbee_mind_level_<n>` for
> `n=2..50` (49 locations; level 1 is not a check) and 39 crystal locations (crystals
> 24/33/45 are quest-granted at login). The family counts in the block above are the
> discovery-time design; the catalog CSV is the source of truth.

The starting character has **no item key and no location key**; it is `slot_data.starting_character`
(an actor id). The retired keys `bbee_item_bootstrap_character` and `bbee_start` must not be
reused.

* Never use a localized name, display name or icon id in the key.
* Append-only: a new actor/line/crystal gets a new key **and** a new numeric id; removed content
  is retired, never renumbered or reused. A table version bump is not a renumber.
* The world owns the AP numeric item/location ids and publishes the maps in `slot_data`:

```json
{
  "item_ids": {
    "6200001": "bbee_item_character_100101",
    "6201001": "bbee_item_potential_100101_1",
    "6203001": "bbee_item_mind_crystal_2",
    "6204001": "bbee_item_trap_short",
    "6205001": "bbee_item_filler_ep",
    "6206001": "bbee_item_zone_access_2"
  },
  "item_keys": { "Character: Ragna the Bloodedge": "bbee_item_character_100101", "...": "..." },
  "location_ids": { "6300001": "bbee_100101_zone_1", "6303001": "bbee_boss_503301" },
  "location_keys": { "Ragna — Zone 1": "bbee_100101_zone_1", "...": "..." },
  "starting_character": 100101,
  "characters": [100201, 100301, "... the other N−1 ..."],
  "dlc_characters": [100401, 101401, 102201, 103101],
  "trap_items": { "Trap: Short Curse": "bbee_item_trap_short", "...": "..." },
  "zone_access_items": { "2": "bbee_item_zone_access_2", "3": "bbee_item_zone_access_3", "4": "bbee_item_zone_access_4", "5": "bbee_item_zone_access_5", "6": "bbee_item_zone_access_6" }
}
```

The plugin maps the received `ItemInfo.ItemId` through **`item_ids`**; that is the primary path.
`item_keys` is a name fallback for logs/older data. An unknown numeric id or name logs and is
skipped (never guessed). Locations use the separate `6300000–6400000` range
(`24-location_catalog.csv`); `location_ids` is the numeric id → key map, and `location_keys` is
the fallback. The plugin sends the numeric `locationId` and never guesses one.
`starting_character` is **not** in `item_ids`: it must never be looked up as an item, and it is
granted only through §3.2.2. `characters` must contain exactly the N−1 item actors and must not
contain `starting_character`; the mod rejects the session otherwise.

### 10.2 What may change safely

| Change | Handling |
|---|---|
| New character | new `bbee_item_character_<id>` + its 6-zone/clear locations; append |
| New potential line | new `bbee_item_potential_<actorId>_<orderId>`; append |
| New trap tier | new `bbee_item_trap_<name>`; append |
| New crystal | new `bbee_item_mind_crystal_<id>` + `bbee_mind_crystal_<id>` + pool version bump; append |
| New zone boss | new `bbee_<actorId>_zoneboss_<BossId>` per character; append |
| Game table rebalance (ids/names/styles) | regenerate the derived CSVs; keys stay; counts may change |

## 11. Generate and validate from game data

### 11.1 Source tables (live dump 2026-11-25)

| Need | Table | Live count |
|---|---|---:|
| Characters | `BaseActorConf` | 17 |
| Potential lines | `BaseActorPotentialConf` (`orderId`, `actorId`) | 562 rows / 188 lines (171 normal + 17 damage) |
| Mind levels | `ConsciousLevelConf` | **91** (V1 cap 50) |
| Zone access | `BreedDungeonConf.maxPhase` / `BreedDungeonPhaseConf` | 6 zones (items 2..6) |
| Mind crystals | `ConsciousCrystalPool` + `Misc.consciousMisc.poolId` | 42 in pool 2 (PC) |
| Crystal config | `ConsciousCrystalConf` (`platform = 1`) | 53 ids × 3 levels (42 in the pool) |
| Trap pool | `BreedDungeonConf.debuffPool` + `BreedDungeonSanBuffPoolConf` | pool 1 = 15 |
| Tactics / bless table | `BlessConf` | **336 rows / 39 invalid / 297 valid** |
| Tactic types | `EBlessSeriesType` + `BlessConf.series` | 7 live types (Fire..Blade); Universal 0 |

### 11.2 Assertions for the generator

1. `len(BaseActorConf.All) == 17`; every actor has a unique `actorId`; DLC/special flags come from
   `unlockType`/`special`; the pool excludes unowned DLC. Draw **one** starting actor and publish it
   as `starting_character`; place exactly **N−1** character items and precollect the starting
   actor's item for logic (never placed, never in the pool).
2. `len(distinct (actorId, orderId) where orderId != 99) == 171`; the order-99 damage
   family has **17 lines** (one per actor); every normal line has at least one row; every row maps
   to at least one line (a row can map to two, e.g. Hazama 2/3).
3. `ConsciousLevelConf.All.length >= 50` (live **91**); V1 uses `min(raw, 5*copies, 50)`; never
   assert exactly 50.
4. `ConsciousCrystalPool(poolId == Misc.consciousMisc.poolId)` = 42; every pool id has three
   `ConsciousCrystalConf` rows for `platform == 1`; every conf-only id is logged and **not**
   added.
5. `BreedDungeonSanBuffPoolConf(poolId == 1)` = 15; the individual dungeons (`1000`–`1003`,
   `3000`–`3004`) declare `debuffPool == 1`; every trap effect is in that set.
6. `BlessConf` valid count is `count(!invalid)` (live 297); never hard-code 298. The 7 live
   single-series type counts are 29/28/29/29/27/26/29; each type has at least 5 usable tactics.
7. Item copy budget: `(N−1) character items + 5 zone access + 171 + 10 + 42 + traps +
   filler == locations` (360 with N = 17); the precollected starting-character item is **outside**
   the pool and must not be counted.
8. Every item key is unique; every AP name is unique (suffix duplicate line names by `orderId`).
9. Exactly 5 zone-access items (`2..6`), one copy each; zone 1 has no item.
10. The starting-character draw is deterministic for a seed+slot, independent of options and fill
    order, and `starting_character ∉ characters`. Two slots **may** collide; do not assert
    uniqueness across players. `itempool` length equals the location count (the precollected item
    is not in the pool), and generation succeeds without an "unplaced item" or pool-size error.

### 11.3 Regeneration

The three `docs/data/23-*.csv` V1 files are derived, not hand-maintained. Regenerate them from
the live tables on a game update; commit the derived tables, never the game assets. The world and
the mod should consume the same CSV/keys.

## 12. Corrections to earlier discoveries

| Item | Earlier statement | Live 2026-11-25 |
|---|---|---|
| Mind level table | `ConsciousLevelConf` = 30 rows; assert 30 | **91 rows**; 50 is the V1 design cap (10 × 5), so 50 is within the table |
| Bless table | 335 rows / 37 invalid / 298 valid (offline dump) | **336 / 39 / 297**; the live `invalid` filter is authoritative; the 10 thresholds are unchanged |
| Starting character | grant `slot_data.starting_character` at login (discovery 05) | **`slot_data.starting_character` selected per slot from the N entitled actors**; N−1 character items placed; the starting actor's item is precollected for logic only. The 2026-11-25 Bootstrap Character item/`bbee_start` design was rejected in review |
| Locations | 162 game locations | **360 game locations** (50 mind levels, 136 zone-boss checks, 42 crystal unlocks added); no bootstrap location, so the seed total is **360** |
| Potential dump | 562 rows verified | also **188 lines** (171 normal + 17 damage); the icon groups are 187 because Hazama 2/3 share an icon/row |

The first two are also updated in discovery 24 / the session log; the starting-character and
location counts are recorded here and in `docs/V1 milestones.md`.

## 13. Acceptance tests (item level)

1. **Starting character:** fresh save with the firewall installed and zero characters → login →
   `slot_data.starting_character` is granted → the hero select shows exactly one actor and a run
   can start. The 16 placed character items never include that actor.
2. **Selection:** the same seed+slot produces the same starting actor and the same N−1 item set,
   independent of options and fill order; two slots may collide but are drawn independently;
   `starting_character ∉ characters`; the precollected item is not in the pool and generation
   reports no pool-size error.
3. **Grant resilience:** second login → no-op; ledger deleted (not the save) → no-op because the
   actor is owned; save restored from before the grant → re-grant; save owning a *different*
   actor than slot_data → refused with a message, no bonus character; offline login with a ledger
   → grant from the ledger; offline login without a ledger → "waiting for Archipelago", no
   character fabricated; DLC uninstalled after generation → connect-time block, no substitute.
4. **Character grant:** receive a character item outside a run → owned at the next login/`RC`
   refresh; duplicate item → no second entry, no side effect.
5. **DLC:** a character item for an unowned pack is never granted; the seed is blocked at connect
   (discovery 21) or the item is excluded by the world.
6. **Potential line:** receive one line → its rows appear in a later offer; receive a duplicate →
   no change; receive a line with a cross-line `preLabel` → the prerequisite is expanded or the
   row is not offered (documented).
7. **Potential budget:** a seed has all 171 normal line items; every line can be offered; the
   damage line is always available.
8. **Mind upgrade:** 0 copies → no attrs/effects, but raw-level checks still fire; 1 copy →
   effective levels 1–5; 10 copies → effective 50; raw 52 is clamped to the 50 checks; an
   11th copy is a no-op.
9. **Trap short:** receive → one debuff from pool 1 for 5 rooms → the room-clear HUD shows it →
   it expires after the fifth room; duplicate receipts are distinct traps.
10. **Trap zone:** receive → the debuff lasts until the phase changes; a phase transition removes
    it; it does not leak into the next zone.
11. **Trap run:** receive → the debuff persists across phases until the run ends (`clear()`);
    starting a new run does not carry it.
12. **Trap replay:** disconnect/reconnect → `index: 0` replay → no trap is re-applied; the saved
    active trap/expiry is restored.
13. **Filler:** receive EP in the lobby → it stays in `bbee_ap.pendingFillers`; start a run → EP is
    applied at the first room boundary. Receive a Repair Kit in the lobby → it stays buffered; start a run with a flask
    slot free → one usable healing flask is added at the room load; if the flasks are full, it stays
    queued. Receive AP/Fragmented Mind in the lobby → they are applied at the next safe
    main-thread tick (or at run end/next room start if received mid-run); they do not require a
    run. Reload/reconnect → every buffer persists; `index: 0` replay → no re-buffer.
14. **Zone access:** a fresh run (zone 1) starts without any zone item; finish zone 1 without
    Zone 2 Access → message + forced loss at the transition, the zone-1 check is sent, no clear.
    Receive Zone 2 Access in the lobby → the next run enters zone 2 normally. Repeat for 3–6;
    Zone 4 is the Normal final phase (no Zone 5 needed for a Normal clear).
15. **Zone access restore:** restore a run in zone 3 without Zone 3 Access → forced loss at the
    next `breedStageInit`; the save does not grant the zone.
16. **Unknown item name:** logs and is skipped; no guessed grant, no crash.
17. **Mind crystal:** purchase a crystal in-game without its item → stays visibly unlocked, is
    not equippable, has no effects and shows `AP item required to equip`; receive the item →
    usable with the native description. The unlock location fires once; a conf-only crystal is
    logged, not equippable.
## 14. Open questions for the AP world / other issues

1. **Starting-character mechanics:** the per-slot draw (seed+slot), `slot_data.starting_character`,
   the `starting_character ∉ characters` invariant, the precollected-for-logic item (not placed),
   and the independence-not-uniqueness rule. No character is pre-collected into the save and no
   `priority_locations` random draw is involved.
2. **Potential lines:** all 171 are included by default; decide whether a small set should be
   `progression` for survivability (otherwise all lines are `useful`).
3. **Mind-level checks in logic:** if `accessibility: full`, require the 10 mind copies before the
   50 checks, or mark them out of logic.
4. **Trap severity caps:** confirm S1–S3 / S1–S2 / S1–S2 for short/zone/run, or expose an option.
5. **Filler effects (updated 2026-11-28):** EP +200, Repair Kit +1 run healing flask, **AP +10000** and
   **Fragmented Mind +1**; all four buffer outside a run. EP/repair are run-scoped; AP/fragments
   are meta currencies applied at the next safe lobby/login/run-end boundary. The exact AP amount
   and the 28/27/14/14 weights are V1 defaults to tune against the live `ConsciousLevelConf.cost`.
6. **Special actors in Breed:** **verified 2026-11-25** — both ICEY/The Prisoner start a normal
   Breed run, so they stay in items and the location table.
7. **DLC ownership:** define the YAML `dlc_owned` list and the exclusion/block rule; the starting
   character must never be an unowned DLC actor.
8. **`starting_character` option:** `random` (default) or a fixed entitled actor id. Confirm the
   bias semantics and that an unentitled id is a generation error.
9. **Difficulty items (#20):** if progressive difficulty items are added later, they become a new
   progression family and the 360-item budget must be rebalanced (more locations or fewer
   lines/traps/filler).
10. **Zone access:** confirm the forced-loss presentation (native dialog vs toast), the exact
    `FinishPhase`/`RequestEnterNextPhase` gate, and the restore behavior. Zone 1 is free; Zones
    2–4 Access are progression for a Normal clear.
11. **Zone-boss checks:** 136 per-character checks (8 bosses in zones 1–4). Confirm the live
    `BossId` whitelist and that the per-character records are live-edge only (the save's boss
    records are global). The tactic-type idea is documented in discovery 24 §17 but is not V1.

## 15. Evidence index

### 15.1 Live tables (2026-11-25, read-only)

| Table | Rows | Used for |
|---|---:|---|
| `BaseActorConf` | 17 | character items, DLC/special flags |
| `BaseActorPotentialConf` | 562 | 188 lines (171 normal + 17 damage) |
| `ConsciousLevelConf` | 91 | mind-level truth / V1 cap 50 |
| `ConsciousCrystalPool` | 84 (42 + 42) | PC pool 2 = 42 crystals |
| `ConsciousCrystalConf` | 477 | 53 ids × 3 levels × 3 platforms; PC rows |
| `ConsciousCrystalSlotConf` | 6 | slot unlock levels 5..30 |
| `Misc` | 1 | `consciousMisc.poolId = 2`, `mobilePoolId = 1` |
| `BreedDungeonConf` | 16 | individual `debuffPool = 1` |
| `BreedDungeonSanBuffPoolConf` | 181 | pool 1 = 15 debuffs |
| `BreedDungeonSanBuffLevelConf` | 177 | effect levels (all pool-1 `effectRound = 999`) |
| `BlessConf` | 336 | 39 invalid / 297 valid; 7 tactic types |
| `BreedDungeonFunctionConf` | 547 | crystal effect function ids |
| `AchievementConf` | 95 | type-91 per-series rows (7 types) |

### 15.2 Derived files

- [`docs/data/23-item_catalog.csv`](../data/23-item_catalog.csv) — 243 V1 definitions with `itemId`.
- [`docs/data/23-potential_items.csv`](../data/23-potential_items.csv) — 171 normal lines.
- [`docs/data/23-mind_crystals.csv`](../data/23-mind_crystals.csv) — 42 PC-pool crystals.
- `docs/data/potential_dump.txt` — verified row dump (562 rows, 17 damage).
- `docs/data/actor_names.txt` — 17 English actor names.

### 15.3 Related discoveries / issues

| Topic | Where |
|---|---|
| Locations (162) / mind / tactics | [`24-archipelago-locations.md`](24-archipelago-locations.md) |
| Character ownership / grant / blocking | [`03-character-unlock.md`](03-character-unlock.md) |
| Starting character / no default actor | [`05-default-character-unlock.md`](05-default-character-unlock.md) |
| Potential lines / offer pipeline | [`11-potential-selection.md`](11-potential-selection.md) |
| Traps / debuff pools / lifecycle | [`13-traps.md`](13-traps.md) |
| Exactly-once receipt / ledger | [`17-item-receipt-idempotency.md`](17-item-receipt-idempotency.md) |
| DLC entitlement | [`21-dlc-entitlement.md`](21-dlc-entitlement.md) |
| AP client / `slot_data` | [`22-archipelago-client.md`](22-archipelago-client.md) |
| Region graph / spheres | issue #38 |
| Forced max difficulty / progressive lowering | issue #20 |
| Universal tracker | issue #37 |

### 15.4 Not verified

The per-slot starting-character draw and the precollected-item logic end-to-end, the trap tier
expiry across a real phase transition and run end, the filler grants at the room boundary, a live
all-171-line potential seed, the zone-access forced-loss gate and restore behavior, the
per-character zone-boss detection, the 42 crystal unlock locations, and the world-side generation
with `itempool == locations`. These are implementation/acceptance items (§13) or world tasks
(§14), not table gaps. The **ICEY/Prisoner Breed entry was verified on 2026-11-25** (both usable in
a Normal run).
