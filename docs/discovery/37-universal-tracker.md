# Discovery 37 — YAML-less Universal Tracker support

> Issue: [Magelon-png/BBEeArchipelagoMod#37](https://github.com/Magelon-png/BBEeArchipelagoMod/issues/37)
>
> Goal: make this game trackable by **Universal Tracker (UT)** without the player having to keep a
> matching YAML in the Archipelago `Players/` folder — the "YAML-less" mode of UT — and decide what
> the mod, the AP world and the server datapackage each contribute.
>
> Status: **discovery / design (2026-11-25), source-verified, no runtime POC**. The AP world does not
> exist yet, so there was no seed to track. The UT mechanism and its hooks were read from the UT
> `tracker` branch (UT `v0.3.8`) at the file/symbol level; the server surface was read from AP
> `main` (`docs/network protocol.md`, `docs/webhost api.md`, `MultiServer.py`, `Main.py`,
> `BaseClasses.py`); the client surface from `Archipelago.MultiClient.Net`. Everything that needs a
> live run is listed in §10.
>
> **The issue title is the key correction.** "Universal Tracker" is not a generic datapackage
> checklist and not an in-game overlay: it is an external Archipelago client that re-runs the
> installed AP world locally to compute logic. "YAML-less" means the world reconstructs every
> logic-affecting option and random result from `slot_data`. The tracker UI is UT's own window;
> this issue does **not** add a tracker to the mod's #14 UI.

## 0. Answers at a glance

| Issue question | Answer |
|---|---|
| What does the server expose that a tracker can consume? | `RoomInfo` (games + per-game datapackage checksums), `DataPackage` (per-game `item_name_to_id`/`location_name_to_id`), `Connected` (your slot's `checked_locations` + `missing_locations`, `slot_data`, `slot_info`, players), `ReceivedItems` (ordered replay + live tails), `RoomUpdate` (new checks/players for your slot), `LocationInfo` (scouted items for your slot), `PrintJSON` (`ItemSend` feed), hints. The WebHost also has `/api/*` (datapackage, room, tracker). |
| Is any of that sufficient to build the full item + location list for a slot? | **For a checklist, yes.** `Connected.checked_locations ∪ missing_locations` is the slot's exact location set, and the datapackage supplies names/ids. **For logic, no.** The server never sends rules, region graphs or spheres. UT solves that by re-running the AP world locally. A datapackage-only "universal tracker" can list and tick checks but cannot say what is reachable. |
| Is the datapackage per-game or per-slot? How are duplicate names across games handled? | Per **game**: `DataPackage.games[game]` is shared by every slot of that game and contains all definitions, not the seed's subset. The seed subset comes from `Connected`. Names and ids are only unique **within** a game; `slot_info[slot].game` scopes every lookup. UT is single-game, so cross-game collisions do not arise. Within the game, names must be unique (the datapackage is a name→id dict). |
| How do we map AP item ids/names to the mod's handlers? | **Mod:** `ItemInfo.ItemId` → `slot_data.item_ids` (id→canonical key) → handler. `slot_data.item_keys` is the name fallback. **UT:** does not use the mod's keys at all; it resolves `item_id_to_name` from its locally generated world and calls `world.create_item(name)`. Both must be generated from the same catalog (`docs/data/23-item_catalog.csv`). |
| How do we map AP location ids/names to the in-game check handlers? | **Mod:** `slot_data.location_ids` (id→canonical key) → watcher; the mod sends the numeric id and never guesses. **UT:** uses its world's `location_id_to_name` and filters the reachable set by the server's `missing_locations`; it never invokes a game handler. |
| How do we detect a server location that the mod cannot handle? | Mod-side set comparison after `Connected`: `serverLocations = checked ∪ missing` vs `declaredLocations = keys(slot_data.location_ids)` vs `handledLocations = keys with a watcher`. Report `server - declared` (the mod does not know it), `declared - server` (not in this seed; disable) and `declared - handled` (no handler; partial build). **UT is silent for unknown locations** (they are simply absent from `get_reachable_locations`), so the mod-side check is the required safety net. |
| Where should the tracker UI live? | **UT's Tracker tab** (external Kivy app). No in-game tracker in V1. The #14 chip/F1/log stays exactly as designed. The mod cannot embed UT: UT is Python, the mod is C#/BepInEx. |
| What state must the tracker hold? | **UT holds it all:** the internal generated multiworld, received items, missing locations, hints, slot/team and slot data. It persists no tracker state (the datapackage cache is separate); it regenerates on connect. The mod holds **no** tracker state; its only state is the #17 `bbee_ap` ledger. |
| Read-only or also drive behaviour? | **Read-only.** UT connects with the `Tracker` tag and `game=""`; the server sets `no_locations` and rejects `LocationChecks`. The mod remains the only writer (checks, item effects, DeathLink, victory). Keep the read model (UT) and the write model (#17) separate. |
| Interaction with #17 and #6? | **Independent.** UT has its own socket, its own connection config and no save/ledger. It replays items from the server every connect and never applies a game effect. A save rollback makes the mod older than the server; UT keeps showing server truth. #6's `Ap/` namespace is irrelevant to UT; both programs must simply use the same server and slot name. |
| Reusable by an out-of-game companion later? | **UT is that companion.** The `slot_data` contract and the world's stable names are the reusable interface. A future web/PopTracker map would use the world's `tracker_world` hook and the same location ids; a web companion could use the WebHost `/api/tracker` (hosted rooms only). The mod's #14 UI is not a companion and is not extended. |
| How much of the "world definition" can be eliminated vs generated once and cached? | **Eliminated:** a tracker-side item/location table, a hand-written tracker config, and (the actual goal) the player's YAML. **Kept:** the AP world itself, because logic is code; and the mod's key→handler map, because game events are code. **Cached:** the installed `.apworld`, UT's datapackage cache, and the committed generated CSVs. See §7. |

## 1. What Universal Tracker is, and why the issue's premise changes

### 1.1 UT in one paragraph

Universal Tracker is a fork of Archipelago distributed as a `tracker.apworld` (repository
`FarisTheAncient/Archipelago`, branch `tracker`; UI wiki page: `Universal_Tracker`). It connects to
a room as a normal client with the `Tracker` tag, reads the slot's `slot_data`, loads the installed
AP world for that game, **runs that world's generation locally** (`generate_early` →
`create_regions` → `create_items` → `set_rules`), replays the received items into a
`CollectionState`, and lists the locations that are both reachable by the world's rules and still
`missing_locations` on the server. It is read-only: the `Tracker` tag makes the server reject
`LocationChecks`.

The wiki is explicit about the contract:

> "UT is designed to 'just work' with almost any APworld without explicit support. This works by
> having the application simulate the same logic as the server … This feature relies on the presence
> of the YAML file in the Archipelago installation's `Players` subdirectory."

The YAML is how UT normally reconstructs the options. Dedicated support removes that requirement.

### 1.2 "YAML-less" is a world hook, not a mod feature

UT's own documentation (`worlds/tracker/docs/apworld-integration.md`,
`re-gen-passthrough.md`) defines the exact mechanism:

1. The world sets `ut_can_gen_without_yaml = True`.
2. UT writes an empty YAML for the slot and sets `multiworld.re_gen_passthrough = {game: slot_data}`
   before generating.
3. The world's `generate_early` reads `multiworld.re_gen_passthrough[game]` and applies the original
   options and random results from `slot_data`.
4. `generation_is_fake` is set on the multiworld so the world can create the full potential
   location/region set and let UT filter it with the server's `missing_locations`.
5. `interpret_slot_data` is optional: an instance method can adjust the generated world before
   tracking; a static method returning slot data is another way to trigger the regeneration. With
   the flag set and no `interpret_slot_data`, UT does the right thing on its own.
6. UT compares the server's datapackage checksum for the game with the local world's
   `get_data_package_data()["checksum"]` and logs a warning on mismatch (it does not block).
7. UT resolves every received item through the local world's `item_id_to_name`; an item id missing
   from the local world raises `"Your datapackage is incorrect"` and stops tracking.

Consequences:

* The datapackage is a **catalog and drift check**, not the source of logic.
* The "world definition" that UT needs is the AP world, which the player installs to use UT
  (and typically to generate locally); it is distributed with the mod.
* The part that is genuinely eliminated is the **player YAML**, because `slot_data` is now the
  complete option/randomness record for the slot.
* Seeds and slots are handled by regeneration from `slot_data`; **world versions are not**: the
  installed world must match the server's datapackage (UT warns; the mod should block/warn
  separately). This is the honest limit of "universal".

### 1.3 What this means for the mod

The mod is a C# BepInEx plugin; UT is a Python application built on `CommonClient`. The mod cannot
import UT, and spawning a Python process from the plugin is not a sane V1 design. Therefore:

* UT runs as a **separate desktop application** next to the game, connected to the same server and
  the same slot name (the server supports several clients per slot; the `Tracker` tag makes UT
  read-only).
* The in-game UI remains the #14 surface (status chip, F1 details, modal log, native toasts). This
  issue adds **no** tracker window, no map, no checklist, no sphere screen.
* The mod's job for this issue is to make the **AP world** UT-compatible and to validate drift on
  connect. The tracker UI itself is UT's.

This supersedes the issue's "V1 requires in-game UI" bullet, per the owner's clarification on
2026-11-25 that the Universal Tracker is the Archipelago client feature. The in-game UI milestone
(#14) is unchanged.

## 2. How UT builds a tracker (source walk-through)

```
player runs:  game (mod, slot "Alice")        UT (Tracker tag, game="", slot "Alice")
                    |                                   |
                    | ws://server                       | ws://server
                    v                                   v
              +--------------------------------------------------+
              |              Archipelago MultiServer             |
              |  RoomInfo(games, datapackage_checksums, seed)     |
              |  Connected(checked, missing, slot_data, slots)    |
              |  ReceivedItems(index, items)  RoomUpdate(checks) |
              +--------------------------------------------------+
                                    |
                 UT (Python)        v
       1. read slot_info[slot].game and slot_data
       2. load installed world class for that game
       3. ut_can_gen_without_yaml -> empty YAML + re_gen_passthrough
       4. run generate_early/create_regions/create_items/set_rules
       5. build CollectionState: precollected events + received items
       6. reachable(world) ∩ missing_locations(server) -> tracker tab
```

The relevant UT behavior, from `worlds/tracker/TrackerCore.py` and `TrackerClient.py`:

| Step | UT behavior | Design consequence |
|---|---|---|
| Login | `tags = {"Tracker"}`, `game = ""`, `items_handling = 0b111` (all items) | UT receives the full item replay and cannot send checks. The server skips game validation for tracker clients. |
| `RoomInfo` | Stores `seed_name` and `datapackage_checksums` | UT can warn about a world/datapackage mismatch. It does not use the room's datapackage for logic. |
| `Connected` | Resolves `game` and `slot_name` from `slot_info[slot]`, passes `slot_data` to the world | The slot's game and slot data are the only inputs. |
| World load | `AutoWorldRegister.world_types[game]`; missing world → "Connected to World … but that world is not installed" | The player must install the matching `.apworld` (it is distributed with the mod and is needed for UT). |
| Checksum | `self.checksums[game] != connected_cls.get_data_package_data()["checksum"]` → warning | Version drift is visible but not fatal. |
| YAML-less | `ut_can_gen_without_yaml` → `write_empty_yaml` + `re_gen_passthrough` + one `run_generator` | The world must reconstruct everything from `slot_data` in `generate_early`. |
| Trim | After generation, **only `code is None` precollected items are kept** | Coded precollects are dropped and must come from the server's item stream (start inventory). Events survive. This is the starting-character constraint in §5.2. |
| State | `CollectionState(multiworld)` (auto-collects the surviving precollected items) + one `create_item(name)` per received item + `sweep_for_advancements` | Names are the item contract; the world's classification of received items is overridden/augmented by the wire `ItemFlags`. |
| Output | `get_reachable_locations(state)` ∩ `missing_locations`; regions, hints and excluded/glitched groups for display | UT computes current reachability, not spheres. |
| Refresh | `game_watcher` calls `updateTracker` on item/check updates | No persistence; every connect regenerates. |

### 2.1 The two UT hooks that matter for this world

**`generation_is_fake`.** UT sets it on the `multiworld`. It lets the world create every possible
location/region even if the real seed would only create the entitled subset, and lets UT filter by
the server's `missing_locations`. For BBEe this is a safety net for dynamic N (DLC): the world can
build exactly the entitled graph from `slot_data`, or the full 17-actor graph and let UT filter. The
former is preferred (it matches the real logic and keeps the rules honest); the latter is useful if
a future option makes the graph hard to reconstruct.

**`re_gen_passthrough`.** It is the only channel for anything that is not a YAML option or an item:
the starting character, the entitled actor list, the resolved difficulty model, the seed's resolved
trap/filler counts (if random), and any future random result. If a value affects rules, regions or
item names, it must be in `slot_data`.

### 2.2 What the tracker state contains (and what it does not)

| Metric | Where it comes from | Available in UT? |
|---|---|---|
| Checked locations | Server `Connected.checked_locations` + `RoomUpdate` | **Yes**; the tracker removes a location when the server reports it. |
| Missing locations / remaining count | Server `Connected.missing_locations` | **Yes**; this is the tracker's denominator. |
| Received items with indices | `ReceivedItems` (`index: 0` replaces the inventory; live tails append) | **Yes**; UT replays them into `CollectionState`. UT does not persist the index (no cursor). |
| Hints | Hint data storage / `Hints` API | **Yes**; used for coloring and the Hints tab. |
| Reachable regions/locations | UT's local generation + `CollectionState` | **Yes**; this is the tracker's value. |
| Per-character progress | Derivable from the location catalog (actor id in the name/id) + `missing_locations`; UT groups by region | **Partial**; no native per-character aggregate, but `custom_ut_sort` + `location_id_to_alias` make the tab readable and a companion can count from the catalog. |
| Goal-critical ("required") count | The world's logic knows it; the server does not publish a goal-location list | **No**; do not fake it. The goal is a server-side event, not a location. |
| Sphere depth | `MultiData.spheres` is server-side only; no packet carries it | **No**; UT computes current reachability, not spheres. Do not promise sphere numbers. |
| Item classification / pool counts | `ItemFlags` per received item; no definition-level flags | **Partial**; received/hinted items are classified, remaining-by-family is not published. |

The mod's #17 cursor is deliberately **not** part of this state: UT regroups from the server on
every connect, while the mod's ledger is save-local. They answer different questions and must not be
merged.

## 3. The server surface: what a tracker can and cannot get

### 3.1 Packets

| Packet | Fields a tracker uses | Scope | Tracker value |
|---|---|---|---|
| `RoomInfo` | `games`, `datapackage_checksums`, `seed_name`, `version`, `tags` | room | Knows which games/datapackages are present and whether the local world matches. |
| `DataPackage` | `games[game].item_name_to_id`, `location_name_to_id`, `checksum` | per game | Catalog names/ids. **No classification, no rules, no seed subset.** |
| `Connected` | `team`, `slot`, `players`, `slot_info`, `checked_locations`, `missing_locations`, `slot_data`, `hint_points` | your slot | The exact seed location set (`checked ∪ missing`), the slot's game, the world's `slot_data`. |
| `ReceivedItems` | `index`, `items[]` (`item`, `location`, `player`, `flags`) | your slot | Ordered item stream; `index: 0` is a full inventory replacement. |
| `RoomUpdate` | `checked_locations`, `players`, `hint_points` | your slot | New checks after login; partial updates. |
| `LocationInfo` | `locations[]` | **your slot only** | Item at a scouted own-slot location (`MultiServer` indexes `ctx.locations[client.slot]`). |
| `PrintJSON` | `type`, `data`, `item` (`ItemSend`), `receiving` | team | Live item-send feed for all players on the team; **no history** and no complete per-slot totals. |
| Hints (`_read_hints_{team}_{slot}` via data storage / `Hints` API) | item, location, found, status, flags | your slot | Hint coloring and the Hints tab. |

### 3.2 What is not on the wire

| Missing | Consequence |
|---|---|
| Logic/rules/regions | A datapackage-only tracker cannot compute reachability. This is why UT re-runs the world. |
| Spheres | `MultiData.spheres` exists server-side (`Context.get_sphere`), but no packet carries it. UT computes current reachability instead. Do not promise sphere depth in any tracker UI. |
| Item classification per definition | The datapackage has names/ids only. Classification arrives per item instance as `ItemFlags` (Advancement/NeverExclude/Trap) on received items/hints. A "progression items remaining" count needs either the seed's pool counts or the world's own classification; the server does not publish it. |
| The seed's item pool composition | Only the received stream is sent. Total placed items equals the slot's location count (one item per location), but start inventory and any extra items make a derived "remaining" count approximate. |
| Other slots' checked locations | `RoomUpdate` is broadcast only to the owning slot's clients (`ctx.clients[team][slot]`); `LocationScouts` is own-slot only. The only cross-slot live signal is the `PrintJSON` `ItemSend` feed; the only complete cross-slot source is the WebHost tracker API. |

### 3.3 Datapackage semantics and duplicate names

* The datapackage is **per game**. `DataPackage.games` is a map from game name to
  `{item_name_to_id, location_name_to_id, item_name_groups, location_name_groups, checksum}`.
  `RoomInfo.games` lists the games in the room; `RoomInfo.datapackage_checksums` gives the per-game
  checksums.
* Ids are **only unique inside a game**. The same id can mean different items in two games. At
  runtime, resolve against the owning slot's game (`slot_info[slot].game`) or, for an item, against
  `ItemInfo.ItemGame` / `LocationGame` in the C# library.
* Within a game, item and location **names must be unique**, because the datapackage is a
  `name → id` dictionary. The #23 catalog already asserts uniqueness and suffixes duplicate
  potential-line names; keep that assertion.
* The datapackage contains **all definitions**, not the seed's subset. The subset is
  `Connected.checked_locations ∪ missing_locations`; for items, the received stream.
* C# library note: `Archipelago.MultiClient.Net`'s `GameData` model keeps only
  `LocationLookup`, `ItemLookup`, `Version` and `Checksum`; `item_name_groups`/
  `location_name_groups` are dropped. The mod does not need groups (canonical key prefixes provide
  families), but a future tool that wants AP groups must parse the raw packet or the cache file.
  `ItemInfoResolver` has `GetLocationId(name)` but **no** item-name→id method; for name→item-id use
  the raw `DataPackagePacket` (subscribe to `Socket.PacketReceived`) or the local cache.

### 3.4 The HTTP API is not a substitute

`docs/webhost api.md` documents `/api/datapackage`, `/api/datapackage_checksum`,
`/api/room_status/<room_id>`, `/api/tracker/<tracker_uuid>`,
`/api/static_tracker/<tracker_uuid>` and `/api/slot_data_tracker/<tracker_uuid>`.

* They exist only on a **WebHost** (`WebHostLib`/Flask). A bare `MultiServer.py` room has no HTTP
  server; on a local server these endpoints are simply absent. The mod must not depend on them.
* They require the tracker UUID, which is not sent over the WebSocket. The player would have to
  paste it from the room page. That is a UX cost with no V1 benefit.
* They are cached (60 s for `/tracker`, 300 s for `/static_tracker` and `/slot_data_tracker`), so
  they are unsuitable for live in-game feedback.
* They are useful only for a future whole-room companion (all slots' items/checks/hints), which is
  explicitly out of scope for this issue (§0: own slot + static room overview).

## 4. The world-side contract for YAML-less UT

### 4.1 Required world shape

```python
from BaseClasses import Item, ItemClassification

class BbEeWorld(World):
    game = "BlazBlue Entropy Effect"
    ut_can_gen_without_yaml = True          # opt into UT's YAML-less mode
    # optional: disable_ut = True           # do not set this; the design requires UT

    def generate_early(self) -> None:
        slot_data = getattr(self.multiworld, "re_gen_passthrough", {}).get(self.game)
        if slot_data:
            self._apply_slot_data(slot_data)   # options + random results
        else:
            self._apply_yaml_options()          # normal YAML generation
        self._build_entitled_graph()            # actors, zones, families
        self._precollect_starting_character()   # event item, see §5.2

    def fill_slot_data(self) -> dict:
        return {
            "schema_version": 1,
            "world_version": "0.1.0",
            "catalog_version": 1,
            "options": self.options.as_dict(
                "accessibility",
                "difficulty_model",
                "include_collab_characters",
                "dlc_owned",
                # plus any world option that changes regions, locations or rules
            ),
            "starting_character": self.starting_character,
            "characters": sorted(self.placed_characters),
            "dlc_characters": sorted(self.dlc_characters),
            # the existing #23 maps (ids/keys) are still published for the mod;
            # UT ignores them but they are the mod's contract.
            "item_ids": self._item_ids(),
            "item_keys": self._item_keys(),
            "location_ids": self._location_ids(),
            "location_keys": self._location_keys(),
        }
```

Design rules:

1. **`generate_early` is the only place that consumes `re_gen_passthrough`.** It runs before
   `create_regions`, `create_items` and `set_rules`, which is why UT's documentation puts option
   restoration there.
2. **Do not add an `interpret_slot_data` that returns slot data from an instance method.** With
   `ut_can_gen_without_yaml`, the flag path already sets `re_gen_passthrough` and generates once.
   A static/classmethod returning slot data is an alternative single-generation path; an instance
   method that returns non-None triggers a second generation. Keep it simple: omit it, or use an
   instance method that returns `None` and only adjusts the already-generated world.
3. **Set every logic-affecting option from `slot_data["options"]`**, including common options the
   world branches on (`accessibility` in #38). UT's empty YAML otherwise supplies the option
   defaults, which may not match the real seed.
4. **No `random` in a logic-affecting decision** unless the result is in `slot_data`. The only
   per-seed random result in the current design is the starting character (#23 §3.2). If trap/filler
   counts become weighted options, publish the resolved counts too; if they stay non-logic, UT's
   different roll is harmless but a deterministic count avoids surprises in `create_items`.
5. **Use `generation_is_fake`** if a future option makes the graph hard to reconstruct: create the
   superset and let UT filter with `missing_locations`. For V1, reconstruct the entitled graph from
   `slot_data` instead; it matches the real rules and needs no filtering tricks.
6. **Names are the contract.** UT maps `item_id_to_name` and `location_id_to_name` from the world's
   `get_data_package_data()`; the server datapackage must be identical. Renaming an item/location is
   a breaking world version for existing seeds. Use `location_id_to_alias` for display changes
   (§5.6), not renames.

### 4.2 The complete logic-affecting slot data for V1

| `slot_data` field | Source | Why UT needs it | Affects logic? |
|---|---|---|---|
| `starting_character` | per-slot RNG (#23 §3.2) | Which character's `Zone 1` is free; must be precollected | **Yes** |
| `characters` | entitled actors minus the starting one (#23 §3.2) | Which character items exist | **Yes** |
| `dlc_characters` / `options.include_collab_characters` / `options.dlc_owned` | #21, #38 | Which actor regions/locations exist (dynamic N) | **Yes** |
| `options.accessibility` | #38 §6 | The seed's reachability guarantee; the world may branch on it | **Yes (if used in rules)** |
| `options.difficulty_model` | #20, #38 | `forced_max` vs `native_heat` changes the zone 5/6 rules | **Yes** |
| `options.exclude_locations` | AP common option | UT must apply the same exclusion rules; otherwise it shows excluded locations as in logic | **Yes (filtering)** |
| `death_link`, `progression_balancing`, `local_items`, `non_local_items` | #38 §6 | Item placement/balance only; UT gets items from the stream | No |
| `schema_version`, `world_version`, `catalog_version` | this design | Reject an incompatible tracker/world pairing loudly | No |

The item families themselves (characters, zone access, mind upgrades, crystals, tactics, potential
lines, traps, filler) are part of the world's item table, not `slot_data`; §5.3 lists how UT treats
them. The `item_ids`/`item_keys`/`location_ids`/`location_keys` maps from #23 §10.1 stay in
`slot_data` for the **mod**. UT ignores them; the world's `item_name_to_id`/`location_name_to_id`
are its equivalent. Do not create a second tracker-specific table.

### 4.3 `fill_slot_data` shape (illustrative)

```json
{
  "schema_version": 1,
  "world_version": "0.1.0",
  "catalog_version": 1,
  "options": {
    "accessibility": "full",
    "difficulty_model": "forced_max",
    "include_collab_characters": true,
    "dlc_owned": ["<pack-id>"]
  },
  "starting_character": 100101,
  "characters": [100201, 100301, "..."],
  "dlc_characters": [100401, 101401, 102201, 103101],
  "item_ids": { "6200002": "bbee_item_character_100201", "...": "..." },
  "item_keys": { "Character: Jin Kisaragi": "bbee_item_character_100201", "...": "..." },
  "location_ids": { "6300001": "bbee_100101_zone_1", "...": "..." },
  "location_keys": { "Ragna — Zone 1": "bbee_100101_zone_1", "...": "..." }
}
```

Keep the payload small and JSON-native. The four id/key maps are the largest part (~1,200 entries
in total: 241 item definitions and 360 locations, twice each); that is still tens of KB and is sent
once per connect. If size ever matters, the mod can derive `item_ids` from `item_keys` + the
datapackage (name→id), but the owner chose numeric maps as the primary path (#23), so keep them.

## 5. BBEe-specific mapping

### 5.1 The graph UT will run

UT runs exactly the #38 region graph. Nothing in this design changes it:

* one region per `(character, zone)`, connected as a chain; `Zone 1` needs the character item,
  `Zone n → n+1` needs `Zone n+1 Access`; zone 5 needs Master/Expert, zone 6 needs Expert (#38 §7);
* shared boss regions (`503301`, `503601`, `503401`), mind bands, crystal locations, tactics
  thresholds, zone-boss checks and the clear per character (#24);
* the victory event is a goal, not a location; UT does not need it, but `set_rules` does.

If the world is generated with the entitled actor set from `slot_data.characters` +
`starting_character`, UT's internal graph is identical to the real seed's graph. A missing DLC
actor therefore removes exactly the same 15 locations on both sides.

### 5.2 The starting character: a precollected **event**, not a coded item

This is the most important BBEe-specific finding.

The server only puts **coded** precollected items into `ctx.start_inventory` (`Main.py` filters
`type(item.code) == int`; `MultiServer` builds `NetworkItem(item_code, -2, 0)`). An item with
`code is None` is an **event** and is not written to multidata. UT, after generating, keeps only
precollected items with `item.code is None` and drops the coded ones (because the server's start
inventory will send them again). `CollectionState.__init__` then collects the surviving
precollected items.

The starting character is not in the item stream (it is `slot_data.starting_character`, and #23
deliberately keeps it out of the pool). If the world precollects it as a normal coded item:

* the server would send it in `start_inventory` (duplicating the slot_data grant and reintroducing
  the #22 stream-ordering dependency), and
* UT would drop it from the precollect list, so its `CollectionState` would not own any character
  and `Zone 1` would be out of logic.

The portable shape is to precollect the starting character as an **event**:

```python
def _precollect_starting_character(self) -> None:
    name = self.character_item_name(self.starting_character)   # e.g. "Character: Ragna"
    event = Item(name, ItemClassification.progression, None, self.player)  # code None = event
    self.multiworld.push_precollected(event)
```

Why this is correct on both sides:

| Consumer | Effect |
|---|---|
| Real generation | `CollectionState` collects the event, so fill/logic starts with one character. `Main.py` filters it out of the server's `start_inventory` because its code is not an `int`. |
| Mod | Grants the character from `slot_data.starting_character` at the login seam (#23 §3.2); no item is involved. |
| UT | Keeps the event (code `None`), collects it in `CollectionState`, and shows that character's `Zone 1` in logic at zero received items. |

Do **not** also create the starting character's coded item in `create_items`; the pool is the
other N−1 actors (#23). The item name remains a defined item name (the catalog has 17 character
definitions), so `create_item(name)` still resolves it; it is simply never placed.

**Verification:** this is source-verified but not runtime-tested. Add it to the UT fuzzer hook and
the manual acceptance list (§9). If a future UT version stops preserving `code is None`
precollects, the fallback is to add the starting character to the server's start inventory and let
UT receive it, at the cost of the stream dependency and a duplicate-grant no-op in the mod.

### 5.3 Families and how UT treats them

| Family | Count | UT relevance | Implementation note |
|---|---:|---|---|
| Character items | N−1 placed (+ starting event) | **Gate** (`Zone 1`) | `create_items` creates N−1; the starting one is an event (§5.2). |
| `Zone 2..6 Access` | 5 | **Gate** (zone edges) | One copy each; zone 1 is free. |
| Progressive Mind Upgrade | 10 | **Gate** (mind bands) | `state.has(name, ceil(level/5))`; UT replays each copy. |
| Mind crystals | 42 | **Gate** (crystal locations; `accessibility: full` requires them reachable) | `state.has(crystal_item)` + post-first-run rule. |
| Tactics thresholds | 10 locations | **Gate** (post-clear rule; `full` requires them reachable) | Locations, not items; the rule is the post-clear proxy. |
| Potential lines | 171 | Not a gate | Must be creatable (UT calls `create_item` for received items); no rule uses them. |
| Zone/clear/boss/mind/crystal/tactics locations | 360 | Output | Names must be unique and created by `create_regions`. |
| Traps / filler | 61 / 55 | Not a gate | Must be creatable; one-shot effects are irrelevant to UT. |

### 5.4 Difficulty: `forced_max` is trackable, `native_heat` is not

`#38` gives zone 5/6 rules that depend on the difficulty model:

* `forced_max` (#20): Master/Expert are available from the start, so the rules are deterministic
  (`lambda state: True` for the mode gate). UT tracks zones 5/6 correctly.
* `native_heat`: the proxy is "Master after any run", "Expert after any clear". That is **game
  state**, not an item, and UT's `CollectionState` only knows items and `missing_locations`. UT
  cannot observe that the player has run/cleared. It will either under-report (if the rule stays
  false) or over-report (if forced true).

V1 decision: **UT support is specified for `difficulty_model: forced_max`**, which is the #20 model
and the one that makes `accessibility: full` the default. Publish `difficulty_model` in
`slot_data.options`; if it is `native_heat`, the world should log a clear warning (and the tracker
should be considered partial for zones 5/6). A future "tracker mode" could convert the proxy into
a deferred event driven by a data-storage key, but that is a separate design, not V1.

### 5.5 The clear goal

UT does not need the victory event. The clear **location** per character is a normal location in
zone 4 (#38's rule set); a run on Expert still sends the same clear location (#24). UT will show it
once zone 4 is logically reachable. The 3-distinct-clear goal is a server-side goal and remains
outside the tracker.

### 5.6 Making the tracker tab readable

The tracker tab can list up to 360 locations. Two world hooks improve it without changing names:

* `location_id_to_alias: dict[int, str]` — append a human label to the AP location name (for
  example the character and depth). UT appends it in parentheses. This is display-only and does
  not change the datapackage.
* `custom_ut_sort(region_label, location_label) -> str | int` — order by family → character → zone
  → location instead of alphabetically. UT uses it when the user's `sorting_method` is `apworld`
  (the default). Recommended key:
  `(family_order, character_order, zone_order, location_label)`.
* `include_region_name` / `include_location_name` are UT host settings; document the recommended
  values for BBEe (region names on, location names on for debugging).
* A map tab (`tracker_world`) is not V1: Breed is a linear/procedural run, there is no persistent
  map, and shipping character/area art would violate the no-game-assets rule. The item grid is
  optional later, with text-only or non-game icons.

## 6. Id/name mapping and the unknown policy

### 6.1 Two independent mappings, one catalog

| Consumer | Mapping | Failure mode |
|---|---|---|
| AP world / UT | AP name → id (`get_data_package_data`) and id → name (`item_id_to_name`, `location_id_to_name`) | **UT item:** unknown id → raises and stops tracking. **UT location:** unknown location → silently absent from the tracker. **Checksum:** mismatch → log warning, continue. |
| Mod | `ItemInfo.ItemId` → `slot_data.item_ids` → canonical key → handler; `slot_data.location_ids` → key → watcher | Unknown item → cannot apply; unknown location → cannot check. The mod must warn/block. |

Both are generated from the same committed catalog (`docs/data/23-item_catalog.csv`,
`docs/data/24-location_catalog.csv`). A change to one without the other is a bug; the checks below
catch it.

### 6.2 Unknown-id policy (recommended)

**UT side (no mod code):**

* Unknown **item** id: UT's `updateTracker` raises `"Your datapackage is incorrect, please correct
  the apworld for <game>"` and stops. This is the correct loud failure for a world/mod version
  mismatch; do not try to paper over it in the mod.
* Unknown **location** id: UT silently ignores it because it only iterates locations created by the
  world. The world's generation tests and the mod's connect-time check must catch it.
* Datapackage checksum mismatch: UT logs a warning. Treat it as "the tracker may be wrong", not as
  a hard stop.

**World side (generation-time asserts):**

1. Every `item_name_to_id` key is unique; every item the world can create in the seed is in it.
2. Every `location_name_to_id` key is unique; every location the world creates in the entitled set
   is in it.
3. The `slot_data` id/key maps are exactly the world's tables for the seed (no extras, no missing).
4. `schema_version`/`catalog_version` are checked in `generate_early` when `slot_data` is present;
   an unknown value raises with a readable message (UT surfaces it as a generation error).
5. The `.apworld` version is pinned in the release notes; a seed generated with a different world
   version is not guaranteed to track.

**Mod side (runtime, cheap):**

On `Connected`, after identity validation:

```
serverLocations   = Connected.checked_locations ∪ Connected.missing_locations
declaredLocations = keys(slot_data.location_ids)
handledLocations  = keys that have a registered watcher
report serverLocations   - declaredLocations  -> "N checks this mod does not know" (loud; version skew)
report declaredLocations - serverLocations    -> "N locations not in this seed" (log; disable watchers)
report declaredLocations - handledLocations   -> "N locations have no handler" (loud; partial build)
```

On `ReceivedItems` (per item):

* id in `slot_data.item_ids` → key → handler → apply (normal path);
* id not in the map but the datapackage has a name and `slot_data.item_keys` has that name → map by
  name and log a warning (fallback path);
* otherwise unknown. Record `{streamIndex, itemId, game}` in the ledger's `unmappedItems`, **advance
  the cursor** so later items are not wedged, and show a native dialog. If the item's `ItemFlags`
  includes `Advancement`, make the dialog blocking ("this seed may be unbeatable; update the mod");
  otherwise degrade with a toast. A later mod version can apply the recorded ids idempotently for
  desired-state items (characters, lines, crystals); one-shot effects (traps, filler) are lost by
  design. `unmappedItems` is a new append-only array in the #17 ledger, not a second cursor.

Why advance the cursor for an unknown item: this is a **mapping** failure, not a game-mutation
failure. #17's "stop before the failing item" rule exists so a half-applied game mutation is not
skipped; an unknown item was never applied, so recording it and moving on preserves the rest of the
stream. The ledger is the repair queue. Do not replay it on every connect (that would spam the
dialog); apply it when the mod learns the id.

**Cause → symptom → policy:**

| Cause | What the tracker sees | Policy |
|---|---|---|
| New world version (added/renamed id) | UT checksum warning; unknown item id → raise; unknown location → silent | Mod blocks/warns on `server - declared`; UT needs the matching apworld; record `unmappedItems` for later repair. |
| World/name typo | Datapackage name mismatch; UT cannot `create_item`; the mod's name fallback misses | World generation asserts uniqueness/completeness; a fix is a new world version. |
| DLC actor not owned or excluded | #21 should block at connect; if it slips, an item for an actor absent from `characters` | Block at connect (#21); never grant an excluded actor. |
| Retired id (content removed) | Server location/item not in the mod map | Disable the watcher; log once; never send. |

### 6.3 Names: stable, unique, and not localized

* AP item/location names are the wire contract between the world, the server datapackage and UT.
  They must be English, stable and unique. Do not use localized names.
* The canonical `bbee_*` keys are the **mod's** stable contract (#23/#24). UT does not see them.
* Renaming an AP name is a breaking world version for old seeds. Use `location_id_to_alias` for
  display and keep the name.
* DLC/version drift is already visible through the datapackage checksum; the mod's `slot_data` maps
  add a second, independent check for the client.

## 7. What is eliminated, what is kept, what is cached

| Piece | Before (classic tracker) | With UT yaml-less | Verdict |
|---|---|---|---|
| Item/location catalog | Hand-written or generated tracker table | World's `item_name_to_id`/`location_name_to_id`; server datapackage for validation | **Eliminated** as a separate table |
| Seed location list | Tracker computes it | `Connected.checked ∪ missing` | **Eliminated** |
| Checked state | Tracker persists it | Server is authoritative; UT refreshes | **Eliminated** |
| Received items | Tracker mirrors them | `ReceivedItems` replay + live tails | **Eliminated** |
| Hints | Tracker queries them | UT's hint data storage + coloring | **Eliminated** |
| Player YAML | Required by UT | `slot_data` + `re_gen_passthrough` | **Eliminated** (the issue's goal) |
| Logic/rules/regions | Duplicated in the tracker | The AP world itself | **Kept** (irreducible; it is code) |
| Name→canonical key / key→handler | n/a | Mod's generated maps + watchers | **Kept** in the mod (game events are code) |
| Item classification / pool counts | Tracker table | `ItemFlags` per instance; optional world-published counts | **Partial** (not in the datapackage) |
| Spheres | Tracker computes | UT computes current reachability; no spheres | **Omitted** (not on the wire) |
| Map data | PopTracker pack | Optional `tracker_world`; not V1 (assets/linearity) | **Omitted** |

Recommendation: do not build a second tracker table or a second logic engine. The AP world is the
single source of truth; the server datapackage is its published projection; UT is the read model;
the mod is the write model. The only generated-and-cached artifacts are the committed CSVs, the
installed `.apworld` and UT's datapackage cache.

## 8. Interactions with the other discoveries

| Discovery | Interaction |
|---|---|
| #14 in-game UI | Unchanged. The tracker is UT's window; the mod's chip/F1/log stays display-only. Optionally the F1 panel can mention "Tracker: run Universal Tracker for slot <name>". Do not add a checklist/map to the overlay. |
| #17 item receipt | Independent. UT never touches `bbee_ap` or the save. It replays items on every connect; the mod's cursor is save-local. A save rollback makes the mod behind the server while UT stays correct — a useful cross-check, not a bug. |
| #6 save isolation | Independent. UT's connection config is separate; the `Ap/` namespace is irrelevant. Both programs must use the same server and exact slot name. |
| #22 AP client | UT is a separate Python client; the mod embeds `Archipelago.MultiClient.Net` 6.7.1. Both must speak a compatible AP protocol version. UT's `tracker` branch is AP `0.6.9`; AP defaults to `compatibility: 2`, which accepts a 0.6.9 client on a 0.6.8 room, but a strict room (`compatibility: 0`) requires an exact match. Pin UT to the server and test on upgrade; the mod's packet plumbing is unchanged. |
| #23/#24 items and locations | The world's `item_ids`/`location_ids` and the mod's handlers stay. UT consumes the AP names, not the keys. The #23 uniqueness/append-only rules are now also UT's correctness rules. |
| #38 region graph | UT runs it. The graph must be reconstructible from `slot_data` (entitled actors, starting character, difficulty model, accessibility). |
| #20 difficulty | `forced_max` is UT-trackable; `native_heat` is a documented gap for zones 5/6. |
| #21 DLC | The entitled actor set comes from `slot_data` (`characters`, `dlc_characters`, `options.dlc_owned`, `include_collab_characters`). The UT graph matches the real graph; the mod still performs the runtime entitlement check. |

## 9. Validation plan

### 9.1 World-side static tests

1. `get_data_package_data()["checksum"]` is stable for a given world version; a deliberate table
   change changes it.
2. Item names and location names are unique within the game; the #23 assertions still hold.
3. Every location created by `create_regions` is in `location_name_to_id`; every item the pool can
   produce (including traps, filler and potential lines) is in `item_name_to_id`, so UT can
   `create_item` every received item.
4. `slot_data` contains every logic-affecting option; a test enumerates the options that
   `generate_early`/rules read and asserts they are in the `options` dict.
5. `starting_character` is precollected as a code-None event; it is **not** written to the server's
   `start_inventory` (the `Main.py` coded-only filter) and not placed in the item pool.
6. The entitled graph for N=17/15/13 has exactly `15N + 105` locations, and the item pool equals the
   location count (the precollected event is not a placed item).

### 9.2 UT's own fuzzer

UT ships `worlds/tracker/fuzzer_hook.py` with two hooks:

* `Hook` — checks UT compliance against the real generation's `get_sendable_spheres()`.
* `YamllessHook` — same, with `player_files_path = "Players"` (no matching YAML), which is exactly
  the target mode.

Run `YamllessHook` across N=17/15/13 and `forced_max`/`accessibility: full` (and `minimal` if it is
supported). The hook compares, sphere by sphere, the server's expected in-logic locations with UT's
output and fails with the missing/extra names. This is the strongest automated acceptance test and
should be part of the world CI. If the hook is unavailable in the pinned UT release, the manual
procedure below replaces it.

### 9.3 Manual acceptance (no YAML in `Players/`)

1. Install the `.apworld` in the AP installation used by UT; ensure `Players/` has **no** BBEe YAML.
2. Generate a seed with a known `starting_character`, `forced_max`, `accessibility: full`, all DLC
   owned; note the player slot name.
3. Launch the game mod and UT; connect UT with the same slot name (`game=""` is automatic).
4. At zero received items, the tracker must show the starting character's `Zone 1` and its two
   zone-1 boss checks as in logic; no other character's zone 1.
5. Receive `Zone 2 Access`; the zone-2 region/checks appear. Without it, they stay out of logic.
6. Receive character items; that character's `Zone 1` appears. Repeat for zone 3/4 and a Normal
   clear; the clear location appears in zone 4.
7. Receive `Progressive Mind Upgrade` copies; mind level 1–5 appears with the first copy, 6–10 with
   the second, and so on, capped at 50.
8. Receive a mind crystal item; its crystal location appears only under `accessibility: full` and
   after the post-first-run rule.
9. Collect 15/30/… tactics; the threshold locations appear after a clear (per the #24 rule).
10. Check a location in game; it disappears from the tracker (because the server's
    `missing_locations` shrinks) without a reconnect.
11. Disconnect UT, receive items, reconnect; UT must rebuild the same state from the `index: 0`
    replay (no stale state).
12. Deliberately change one item name or id in the local world (or install a mismatched world
    version); UT must log the datapackage checksum warning and/or raise the unknown-item error. The
    mod must warn/block on the same seed.
13. Run the mod and UT simultaneously on the same slot; the mod must still send checks/items, and
    UT must remain read-only (it cannot check locations).

### 9.4 Drift checks

* Change a location name in the world, regenerate, and connect an old seed: the datapackage
  checksum differs; UT warns. The mod's `serverLocations - declaredLocations` check reports the
  mismatch.
* Remove a location from the world but keep its id on the server: UT silently omits it; the mod
  reports `serverLocations - declaredLocations` (or `declaredLocations - handledLocations` if the
  map still has it). This is the case the mod-side check exists for.
* Add an item id the mod does not know: UT raises; the mod records it in `unmappedItems` and shows
  the advancement/non-advancement policy.

### 9.5 Implementation order (follow-up issue)

1. **World skeleton**: `game`, `ut_can_gen_without_yaml`, `fill_slot_data`, `generate_early`;
   generate `item_name_to_id`/`location_name_to_id` from the committed CSVs; assert uniqueness.
2. **Region graph and rules**: port #38's rule set; make `accessibility` and `difficulty_model`
   come from `slot_data`; add the starting character event (§5.2).
3. **Item pool**: N−1 characters + 5 zone access + 171 potential lines + 10 mind copies + 42
   crystals + traps/filler; no starting-character item; assert pool == locations.
4. **Tracker polish**: `custom_ut_sort` + `location_id_to_alias`; run UT's `YamllessHook`; manual
   no-YAML acceptance.
5. **Mod-side drift check**: compare `Connected.checked ∪ missing` with `slot_data.location_ids`
   and the watcher registry; add `unmappedItems` to the #17 ledger and the unknown-item policy.

## 10. Risks, limitations and open questions

### 10.1 Risks

1. **UT is a fork, not upstream, and its base AP version matters.** It is distributed as a
   `tracker.apworld` and a fork of Archipelago. The `tracker` branch currently reports
   `__version__ = "0.6.9"` (UT `v0.3.8`), while the project's #22 live validation used AP `0.6.8`.
   AP's server defaults to `compatibility: 2` ("attempt to be compatible with everything across all
   versions"), so a 0.6.8 room normally accepts a 0.6.9 client; in a strict room
   (`compatibility: 0`) an exact version mismatch is rejected at login (`IncompatibleVersion`).
   Verify the release's base version, pin UT and the server together, and prefer compatibility 2
   for casual play. A server upgrade can require a UT upgrade; document both.
2. **The event-precollect trick depends on UT internals.** UT strips coded precollected items and
   keeps code-None ones; `CollectionState` collects precollected items. Both were verified in
   `TrackerCore.py`/`BaseClasses.py`, but re-verify on a UT upgrade. The fallback (start inventory)
   changes the mod's grant path and reintroduces the #22 stream-ordering dependency.
3. **`native_heat` is not observable.** UT cannot track zones 5/6 under the native-heat proxies.
   Ship `forced_max` as the UT-supported model; document the gap.
4. **Names are a frozen contract.** Any rename breaks old seeds. Enforce append-only names and use
   aliases for display.
5. **UT's location silence.** Unknown locations do not raise; only the world's generation tests and
   the mod's connect-time set check catch them.
6. **No in-game tracker.** The player runs UT separately. This is a UX limitation, not a bug; the
   alternative (reimplementing logic in C#) is a second source of truth and is rejected.
7. **Map/item assets.** A UT map tab would need PopTracker JSON and images; game art cannot be
   shipped. V1 has no map. The tracker tab is text and is the value.
8. **Trap/filler randomness.** If these become weighted options, publish the resolved counts or use
   `generation_is_fake`; a different UT roll is not a logic error but can confuse `create_items`
   assertions.
9. **`accessibility: minimal`** must be published and tested; if the world branches on it, UT's
   default would otherwise differ from the real seed.
10. **`slot_data` size.** `slot_data` is sent in `Connected`; keep it JSON-native and small. The
    mod's own item/location maps are the largest part and are not needed by UT.

### 10.2 Not verified (runtime acceptance list)

* No BBEe AP world exists yet; no seed was tracked with UT.
* The event-precollect behavior on a live UT connect (source-verified only).
* UT `v0.3.8` (AP `0.6.9` source tree) against an AP `0.6.8` server (the project's #22 target),
  both with `compatibility: 2` and in a strict `compatibility: 0` room.
* `forced_max` vs `native_heat` tracker output; `accessibility: full` vs `minimal`.
* The `YamllessHook` on N=17/15/13 and partial DLC.
* The 360-location tab with `custom_ut_sort`/`location_id_to_alias`.
* The mod-side drift banner and `unmappedItems` repair path.
* The WebHost tracker API on a self-hosted WebHost (out of V1 scope; source-read only).

### 10.3 Open questions for the owner

1. Do we want a UT **map/item tab** later (`tracker_world`), knowing game art cannot be shipped and
   Breed is linear? Recommendation: no for V1; revisit with text-only icons.
2. Do we want the mod to show a one-line "Universal Tracker recommended" hint in the F1 panel?
   Recommendation: yes, low cost; it tells players the tracker exists.
3. Do we want to support `native_heat` in UT via deferred events/data storage? Recommendation: no
   for V1; `forced_max` is the supported model.
4. Do we want to expose resolved trap/filler counts in `slot_data` now, before they are weighted?
   Recommendation: only if the world's `create_items` asserts exact counts; otherwise no.

## 11. Decision record

| # | Decision | Why |
|---|---|---|
| D1 | **Use UT as the tracker; do not build an in-game tracker.** | UT already simulates AP logic; a second engine would duplicate the world and drift. The mod is C# and cannot embed the Python UT. |
| D2 | **Implement yaml-less UT support with `ut_can_gen_without_yaml` + `slot_data`.** | This is the issue's "YAML-less" requirement and removes the player-YAML dependency. |
| D3 | **Precollect the starting character as a code-None event.** | UT drops coded precollects; the server must not send the starting character as an item. The event satisfies the real fill, UT's state and the mod's slot_data grant simultaneously. |
| D4 | **Publish every logic-affecting option and random result in `slot_data`; no `random` in logic.** | UT has no seed and no YAML; `slot_data` is the only deterministic channel. |
| D5 | **Keep numeric `item_ids`/`location_ids` for the mod; UT uses names.** | The owner chose numeric maps as the primary mod contract; UT uses the world's names. One catalog, two projections. |
| D6 | **UT is read-only; the mod remains the only writer.** | `Tracker` tag → `no_locations`; separates the read model from #17's write model. |
| D7 | **`forced_max` is the UT-supported difficulty model.** | `native_heat` proxies are game state, which UT's item-only state cannot observe. |
| D8 | **No tracker-specific `slot_data` block; use standard UT fields.** | UT's documented contract is `options` + random results + the existing #23 maps. A custom block would be a second table. |
| D9 | **Validate drift in the mod and in world tests; UT's checksum warning is not enough.** | UT is silent for unknown locations and only warns on checksums. |

## 12. References

### Archipelago

- Network protocol (packets, datapackage semantics):
  [docs/network protocol.md](https://github.com/ArchipelagoMW/Archipelago/blob/main/docs/network%20protocol.md)
- WebHost API (datapackage/tracker endpoints, cache timers):
  [docs/webhost api.md](https://github.com/ArchipelagoMW/Archipelago/blob/main/docs/webhost%20api.md)
- Server packet handling (`Connected`, `ReceivedItems`, `RoomUpdate`, `LocationScouts` own-slot,
  tracker tag): [`MultiServer.py`](https://github.com/ArchipelagoMW/Archipelago/blob/main/MultiServer.py)
- Precollected/start-inventory filtering:
  [`Main.py`](https://github.com/ArchipelagoMW/Archipelago/blob/main/Main.py)
- `CollectionState` precollect behavior:
  [`BaseClasses.py`](https://github.com/ArchipelagoMW/Archipelago/blob/main/BaseClasses.py)
- Datapackage types:
  [`NetUtils.py`](https://github.com/ArchipelagoMW/Archipelago/blob/main/NetUtils.py)
- C# client (`ItemInfo`, `ItemInfoResolver`, `DataPackagePacket`):
  [Archipelago.MultiClient.Net](https://github.com/ArchipelagoMW/Archipelago.MultiClient.Net)

### Universal Tracker

- Wiki: [Universal Tracker](https://archipelago.miraheze.org/wiki/Universal_Tracker)
- Repository (branch `tracker`):
  [FarisTheAncient/Archipelago](https://github.com/FarisTheAncient/Archipelago/tree/tracker)
- AP world integration (flags, `interpret_slot_data`, `re_gen_passthrough`,
  `generation_is_fake`, `ut_can_gen_without_yaml`, custom sort):
  [apworld-integration.md](https://github.com/FarisTheAncient/Archipelago/blob/tracker/worlds/tracker/docs/apworld-integration.md)
- How UT works:
  [re-gen-passthrough.md](https://github.com/FarisTheAncient/Archipelago/blob/tracker/worlds/tracker/docs/re-gen-passthrough.md)
- Client integration / library use:
  [client-integration.md](https://github.com/FarisTheAncient/Archipelago/blob/tracker/worlds/tracker/docs/client-integration.md)
- Map/item tab:
  [map-integration.md](https://github.com/FarisTheAncient/Archipelago/blob/tracker/worlds/tracker/docs/map-integration.md)
- Setup and gaps:
  [setup.md](https://github.com/FarisTheAncient/Archipelago/blob/tracker/worlds/tracker/docs/setup.md)
- Source: `worlds/tracker/TrackerCore.py`, `TrackerClient.py`, `fuzzer_hook.py` (UT `v0.3.8`)

### This repository

- Region graph and rules: [38-archipelago-regions.md](38-archipelago-regions.md)
- Items and `slot_data`: [23-archipelago-items.md](23-archipelago-items.md)
- Locations and ids: [24-archipelago-locations.md](24-archipelago-locations.md)
- Item receipt / ledger: [17-item-receipt-idempotency.md](17-item-receipt-idempotency.md)
- AP client: [22-archipelago-client.md](22-archipelago-client.md)
- In-game UI: [14-in-game-ui.md](14-in-game-ui.md)
- DLC: [21-dlc-entitlement.md](21-dlc-entitlement.md)
- Difficulty: [20-difficulty-model.md](20-difficulty-model.md)
- Derived data: [`docs/data/23-item_catalog.csv`](../data/23-item_catalog.csv),
  [`docs/data/24-location_catalog.csv`](../data/24-location_catalog.csv)
