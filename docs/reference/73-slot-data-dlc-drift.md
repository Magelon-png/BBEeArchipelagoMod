# Mod `slot_data` validation, DLC entitlement and drift handling (issue #73)

> Issue: [#73](https://github.com/Magelon-png/BBEeArchipelagoMod/issues/73).
> Contract: [`63-slot-data.md`](63-slot-data.md) (world side),
> [`../discovery/21-dlc-entitlement.md`](../discovery/21-dlc-entitlement.md),
> [`../discovery/37-universal-tracker.md`](../discovery/37-universal-tracker.md).
> Client: [`72-ap-client.md`](72-ap-client.md).

`slot_data` is the only wire contract between a generated seed and the mod. This
issue makes the mod consume it strictly: parse it into a typed DTO, validate every
id and key, check character DLC ownership against the actual store, and compare the
server's location set with the seed's maps instead of sending or applying a guessed
id.

## Files

| File | Responsibility |
|---|---|
| `ApClient/ApSlotData.cs` | Contract constants, `ApWorldVersion`, `ApSlotData`/`ApSlotOptions`, strict parser/validator. Pure (Newtonsoft only). |
| `ApClient/ApDrift.cs` | Connect-time location comparison and the unmapped-item record (#74 consumes it). Pure. |
| `Dlc/ApDlcCatalog.cs` | Character DLC table (tag, actor, pack name, per-platform store ids). Pure. |
| `Dlc/ApDlcEntitlement.cs` | Main-thread `SdkManager` check, native blocking dialog, store-page action, #75 re-check seam. |
| `Data/dlc.json` | Embedded DLC table (overridable under the mod config folder). |
| `tests/BbEeArchipelagoMod.Tests/` | MSTest project against a checked-in real `slot_data` fixture; no game DLLs and no world import. |
| `tools/apworld/export_slot_data_fixture.py` | Regenerates the fixture from the current world. |

The client flow lives in `ApClient.OnConnectSuccess`:

1. `ApDlcEntitlement.EnsureCatalog()` loads the DLC table once.
2. `ApSlotData.TryParse(...)` validates the login payload.
3. `ApDlcEntitlement.Check(...)` validates the packs used by the seed.
4. Only then does `TryValidateIdentity` run (which may switch/boot the `Ap/<seed>/`
   namespace and reload the game, #89). A missing pack therefore never creates or
   loads the AP save.
5. On success the session becomes `Connected`, the drift report is produced and the
   raw + typed slot data are exposed through `ISessionInfo`.

## Validation invariants

Version policy (semantic versioning):

* `schema_version` and `catalog_version` must match the mod exactly. A shape or id
  change is blocking.
* `world_version` must be a semantic version and the **major** must match. The policy is
  direction-aware (#128): an older server minor and any patch difference connect
  normally (debug log only); a **newer server minor** warns with both versions because
  the seed may use features the installed mod does not know; a major difference blocks.
  A world minor may add an optional field without breaking the mod (`death_link` is
  handled this way). See [`versioning.md`](versioning.md) §4.

Shape:

* every required field is present, typed exactly, and no unknown field is accepted;
* the six maps are parsed into id→key and name→key dictionaries;
* id keys are canonical decimal strings, in the documented ranges and never retired
  (`6200018`, `6307001`, the retired keys);
* item and location maps are complete (`243` / `356` for catalog `1`), unique,
  family-complete and key-consistent with their name maps.

Actor/option invariants:

* `starting_character` is a known actor, is not in `characters`, and is not an
  unowned DLC actor;
* `characters` is the included subset minus the starting character, no duplicates, every
  actor has a character item key;
* `characters + starting_character` is a subset of the eligible set implied by
  `dlc_owned` and `include_collab_characters`, and matches the published
  `character_selection`/`character_count`/`character_list`;
* `dlc_characters` is exactly the DLC subset of the included set;
* ICEY/The Prisoner are absent when `include_collab_characters` is false;
* `trap_items` is the three trap keys, `zone_access_items` is zones 2..6 and every
  entry maps to the one `bbee_item_progressive_zone_access` key (#140);
* the mind-crystal item ids and crystal location ids describe the same crystal set.

`death_link` is accepted top-level and inside `options`; if both are present they
must agree. The mod defaults it to `false` when the field is absent so a seed from
the earlier world build of the same major still loads. `ServerDeathLinkEnabled`
now reads the typed value: the raw library payload stores primitives as
Newtonsoft `JToken`s, so the previous `value is bool` test was always false.

## DLC validation

`Data/dlc.json` carries the four PC character packs from discovery 21 §3.1:

| Tag | Actor | Steam | WeGame | Taptap PC |
|---|---:|---:|---:|---:|
| `Rachel` | `100401` | 3085820 | 2002208 | 552 |
| `Hazama` | `101401` | 3422870 | 2002374 | 555 |
| `Bullet` | `102201` | 3681910 | 2002474 | 556 |
| `Naoto` | `103101` | 4212180 | 2002667 | 557 |

`SdkManager.Platform` selects the id (`SteamChina` uses the Steam id; `TaptapPc`
uses its ContentUnlockConf id). The check runs on the Unity main thread, waits for
`SdkManager.Instance`/`IsInitialized`, and retries through the normal reconnect
backoff when the SDK is not ready (5 attempts) or when the native call throws
(3 attempts), then blocks with a distinct error.

* A pack used by the seed (`characters`, `starting_character`) that is not installed
  blocks the session before any save/item work and shows a native Yes/No dialog with
  the character, pack name and store id. **Yes** opens the DLC store page (first
  missing pack), **No** stays blocked.
* A pack declared in `dlc_owned` but not used by this seed is only a warning toast.
* PlayStation/Switch/Xbox ids are not present in the PC build. On a platform with no
  known store id the mod logs a warning and allows the session; it never treats
  "cannot verify" as "not installed".
* The check never grants or forces an actor. `IsActorEntitled(actorId)` is the
  re-check seam for the character item path (#75); a false result means the item
  must stay pending and the actor must not be added. Installed DLC alone never
  satisfies an AP character item.

## Drift detection

At connect, `ApDrift.Compare` compares:

* `checked ∪ missing` from the server,
* `slot_data.location_ids`,
* the union of `WatcherBase.HandledLocationKeys` over the registered watchers.

Reported classes:

| Class | Meaning | Handling |
|---|---|---|
| `server - declared` | the server has a location the seed's catalog does not know | logged per id (first 20) + forced toast banner; the id is never sent |
| `declared - server` | the seed's catalog has a location this run does not place (excluded actors) | logged as informational; disabled |
| `declared - handled` | no watcher yet (partial build) | logged as a count; not an error |

`ApClient.CheckLocations` rejects any id outside the validated
`location_ids` map, so a future watcher cannot send a guessed id. A room without
`slot_data` is blocked at connect (the mod is BbEe-only), so the #72 ChecksFinder
diagnostic room can no longer carry a live session; the null branch in the guard is a
defensive fallback only.

Unknown **items** are the safe failure: the item id is looked up in `item_ids`; a
miss is recorded once in `ApDrift` (`ItemId`, display name, first stream index,
count), and the `ItemReceived` event carries `itemKey=""`/`unmapped=true`. The item
ledger (#74) consumes that record: it stops the cursor before the item, records it in
`bbee_ap.unmappedItems` for a later mod version, and never guesses the id. The
session itself is not stopped.

## Fixture and tests

The fixture is a real `slot_data` payload from the production world, generated once
and checked in. Three shapes are kept: the full N=17 seed (`slot_data.json`), the
N=16 seed with three PC packs (`slot_data-n16.json`, the shape used when one pack is
not installed), and the N=13 seed with no DLC (`slot_data-n13.json`). The test project
compiles only the pure files (`ApSlotData.cs`, `ApDrift.cs`, `ApDlcCatalog.cs`), so it
runs without the game, the interop DLLs or Archipelago.

Regenerate after a world catalog/option change:

```bash
ln -s "$PWD/worlds/bbee" /path/to/Archipelago/worlds/bbee   # if not already linked
python tools/apworld/export_slot_data_fixture.py \
    --ap-path /path/to/Archipelago \
    --out tests/BbEeArchipelagoMod.Tests/Fixtures/slot_data.json
python tools/apworld/export_slot_data_fixture.py \
    --ap-path /path/to/Archipelago --dlc Rachel Hazama Bullet \
    --out tests/BbEeArchipelagoMod.Tests/Fixtures/slot_data-n16.json
python tools/apworld/export_slot_data_fixture.py \
    --ap-path /path/to/Archipelago --dlc \
    --out tests/BbEeArchipelagoMod.Tests/Fixtures/slot_data-n13.json
python tools/apworld/check_versions.py --check
dotnet test tests/BbEeArchipelagoMod.Tests/BbEeArchipelagoMod.Tests.csproj
```

The checker compares every regenerated fixture with `worlds/bbee/version.py` and the
client's catalog counts; see [`versioning.md`](versioning.md). The tests cover the happy fixture (JToken and plain-CLR shapes), every malformed
family, the semver rules, `death_link` optionality/mirroring, the DLC catalog and
platform selection, drift classes, and the unmapped-item record. **51 tests** pass
with `0` failures.

## Runtime acceptance

The game is never launched by the agent. To validate on the current machine:

1. **Happy path:** generate a seed that does not include a pack missing on the test
   machine, for example `--dlc Rachel Hazama Bullet` on
   `tools/apworld/generate_test_world.py` (the Docker guide documents the full
   command). Connect: the log must show `slot_data accepted ...` and
   `DLC entitlement ok ...`; no dialog; the F1 `client=` line shows
   `slotData=ok drift=... unmappedItems=0`.
2. **Missing pack:** generate a seed with that missing tag declared (for example
   `Naoto`, included in the default exporter list) and connect. The session must block
   before the seed namespace is switched/reloaded, and the native dialog must name the
   character, the pack and the platform store id (for Naoto: Kurogane, the Naoto
   Character Pack, `Steam 4212180`). Yes opens the store page; No leaves the chip
   blocked. Check that no `Ap/<new-seed>/Save` file was written.
3. **Old seed without `death_link`:** the same seed must still load; `death_link`
   defaults to false. A seed with `death_link: true` must enable DeathLink; flip the
   world option to validate both directions.
4. **Version:** change the installed `ApVersion.WorldVersion` (or generate with a
   different world release) to see the blocking major-mismatch dialog with both
   versions; a newer server minor warns, while an older minor or any patch difference
   connects silently (#128).
5. **Unknown item/location:** use a diagnostic room or a deliberately altered
   `slot_data` fixture (`6307001`, `6299999`) and confirm the log/banner and that the
   check is never sent.

Not covered by a game launch in this pass: the native DLC dialog rendering and the
store-page action, the `SdkManager` NotReady retry path, and real Steam ownership
results. Those remain the runtime acceptance steps above.

## Known limitations

* The AP world does not publish console DLC ids; PCs are the supported platform.
* `ApDlcCatalog` is version 1 with the four packs known to this build. A new DLC
  pack requires a data-file update (and the world's `catalog_version`/`dlc_owned`
  contract), not a guessed id.
* A **new** seed is blocked before `TryValidateIdentity`, so the `Ap/<seed>/`
  namespace is never switched or reloaded. For a seed whose namespace was already
  cached, the game can have loaded that save at startup before the AP login; the mod
  still blocks the session and never applies items, but it cannot unload that startup
  save. Persisting the DLC list in `ap-session.json` for a pre-login check is a
  follow-up.
* The location guard is active only after a validated BbEe `slot_data`; a room without
  it is blocked at connect (the mod is BbEe-only), so the null branch is defensive.
* The unmapped-item record is in memory; #74 owns persistence into the item ledger.
