# Versioning policy — AP world, `slot_data` and client (#128)

> Issue: [#128](https://github.com/Magelon-png/BBEeArchipelagoMod/issues/128).
> Sources of truth: [`worlds/bbee/version.py`](../../worlds/bbee/version.py) and
> [`worlds/bbee/archipelago.json`](../../worlds/bbee/archipelago.json).
> Sibling contracts: [`63-slot-data.md`](63-slot-data.md),
> [`73-slot-data-dlc-drift.md`](73-slot-data-dlc-drift.md),
> [`51-apworld-options.md`](51-apworld-options.md),
> [`65-ci.md`](65-ci.md).

This document is required reading at the start of a session (`AGENTS.md`). It defines
how the **world** (`bbee.apworld`) and the **client** (the BepInEx mod) are versioned,
and how a client decides whether a seed is playable.

## 1. Semantic versioning

`WORLD_VERSION` follows `MAJOR.MINOR.PATCH`:

| Bump | Meaning |
|---|---|
| **Major** | Incompatible with previous versions. A newer client cannot safely read an older seed, or an older client cannot safely play a newer seed. |
| **Minor** | Adds features while staying backwards compatible within the same major. Old seeds stay readable; an older client connects but may miss the new features. |
| **Patch** | Bug fixes only. Always backwards compatible within the same major. |

"Backwards compatible" means **both directions within a major**:

- a newer release reads and plays seeds produced by an older release of the same major;
- an older client connects to a newer world when the difference is additive. It may
  not understand the new features, so it warns (never blocks) for a newer server minor.

### Repository examples

| Change | Bump | Why |
|---|---|---|
| 1.2.0 removed four location checks (`bbee_start`, Mind level 1, three quest-granted crystals) and added crystal zone rules | **minor** | The ids are retired, never reused, and the remaining ids/keys stay readable; a 1.1 client may miss the new rules but can still load the seed. |
| 1.2.1 switched the default `accessibility` from `minimal` to `full` | **patch** | No wire, id or catalog change; existing seeds keep their recorded option. |
| 1.3.0 paced the 49 Mind-level checks by six zone tiers (#136) | **minor** | Only newly generated seeds change; old seeds keep their recorded logic and stay playable, and no id, name or `slot_data` shape changed. |
| 1.4.0 added the optional `potential_handling` option (#138) | **minor** | Additive and optional: a 1.3.x payload without the field keeps `add_to_pool`, and an older client treats an unknown `options.*` key as a warning while it keeps its default. |
| 2.0.0 replaced the five zone items with one `Progressive Zone Access` item, gated the clear at four copies (#140) and gated Giant Slayer (#142) | **major** | The item catalog changed and old seeds are refused by the exact catalog/schema check, so `schema_version` and `catalog_version` are both 2 and the migration note is mandatory. |
| `progressive_entropy` (2.1.0 heat lock, formerly drafted as `forced_max`) as a new `difficulty_model` value and option behaviour | **minor** | Additive option value in the world and UT. The mod validates `difficulty_model` with an exact allow-list, so the matching client must accept the value in the same release; an older client blocks a `progressive_entropy` seed. |
| 2.2.0 added the 10-copy Heat Regulator | **minor** | Append-only `useful` item definition (`6207001`); catalog 240, `catalog_version` 3. No location or rule change; the 10 copies absorb trap/filler slots. The exact catalog check blocks a 2.1.x client. |
| 2.3.0 added the optional `difficulty_unlocks` mode ladder | **minor** | Three append-only `progression` items (`6207002`/`6207003`/`6207004`), only the two non-start ones pooled when the option is on; `difficulty_unlock_start` selects the start; catalog 243, `catalog_version` 4. The existing regulator is reclassified `useful` → `progression` (no rule gate). The new `starting_minimum_entropy`/`progressive_entropy_step` options make the regulator count dynamic (`ceil(starting/step)`); they are additive and optional. `schema_version` stays 2. The exact catalog check blocks a 2.2.x client; a `normal` seed is unchanged. |
| A pure zone-rule or display bug fix with no id/format change | **patch** | Nothing on the wire changes. |
| A `slot_data` shape change, or removing/renaming a location/item id without a retiree | **major** | Old seeds or old clients can no longer be interpreted safely; requires a `schema_version` bump and a migration note. |

### What is a major change here

- a `slot_data` shape change (missing/renamed/retyped field, new required field);
- removed or renamed location/item ids **without** keeping them in the retiree lists;
- a logic change that strands an already generated old seed;
- a client change that cannot read an older seed's state or save ledger.

A **major bump requires a matching `schema_version` bump and a migration note** in the
CHANGELOG and this document. `schema_version` and `WORLD_VERSION` major must never
diverge.

### What is a minor change

- new option values or options that are additive and default-safe;
- appended items, locations, checks, characters or boss rows;
- new client features that read older seeds unchanged;
- new zones/rules that only affect newly generated seeds and leave old seeds playable.

### What is a patch

Bug fixes only: no wire-shape change, no id/key rename or removal, no new required
field, no changed `slot_data` semantics.

## 2. The four version numbers

| Version | Location | Meaning | Compatibility |
|---|---|---|---|
| `WORLD_VERSION` | `worlds/bbee/version.py` (mirrored in `archipelago.json` and the generated client file) | release of the apworld | semver; see the matrix below |
| `SCHEMA_VERSION` | `version.py` → generated client contract | shape of `slot_data` | **exact match**; a mismatch is a blocking dialog |
| `CATALOG_VERSION` | `version.py` → generated client contract | ids/keys/catalog generation (append-only today) | **exact match**; a mismatch is a blocking dialog |
| Plugin version | `BbEeArchipelagoMod.csproj` `<Version>` → `MyPluginInfo.PLUGIN_VERSION` | client release, shown in logs and F1 | informational; from V1 it mirrors `WORLD_VERSION` (enforced by `VersionContractTests`) |

Relationships:

- a `schema_version` bump **implies** a `WORLD_VERSION` major bump;
- a catalog/id change implies **at least** a `WORLD_VERSION` minor bump;
- a new client-only feature bumps the plugin version and, when it changes the observable
  contract, the `WORLD_VERSION` minor;
- from the V1 release (1.2.1) the plugin version **mirrors** `WORLD_VERSION` so a release
  artifact and its matching world are easy to pair. The number remains informational for
  connect compatibility; `schema_version`/`catalog_version` are the blocking contract.
  `VersionContractTests.PluginVersionMirrorsTheWorldVersion` fails on drift;
- `archipelago.json` must always repeat the current `WORLD_VERSION` and
  `MINIMUM_AP_VERSION`;
- `MINIMUM_AP_VERSION` is the Archipelago platform floor (currently `0.6.8`), not the
  world version.

### Why schema and catalog stay exact-match

The client must never guess a numeric id or a field shape. A `schema_version` mismatch
means the object could have different fields; a `catalog_version` mismatch means the
id/key maps may describe a different catalog. Both fail closed with a blocking dialog.
A future relaxation would require a stricter reversible map, a migration path for old
seeds, and a `schema_version` bump plus a migration note; it is out of scope for V1.

## 3. Single source of truth

`worlds/bbee/version.py` is the only version source. The mod ships as a DLL, so the
three contract constants are generated from it into
[`ApClient/Generated/ApClientVersions.g.cs`](../../ApClient/Generated/ApClientVersions.g.cs):

```bash
# after bumping worlds/bbee/version.py
python3 tools/apworld/check_versions.py --write   # regenerate the client file
python3 tools/apworld/check_versions.py --check   # CI gate / local verification
```

The checker fails when any of these disagree:

- `version.py` vs `archipelago.json` (`world_version`, `minimum_ap_version`);
- the generated C# file vs `version.py`;
- the CHANGELOG's top entry vs `WORLD_VERSION`;
- every checked-in `slot_data*.json` fixture vs the schema/catalog/world versions and
  the client's `ItemCount`/`LocationCount`;
- the C# `VersionContractTests` repeats the client-side assertions so a stale generated
  file fails `dotnet test` too.

Do **not** hand-edit the generated file.

## 4. Connect-time compatibility

The mod validates `slot_data` on `Connected` (`ApClient/ApSlotData.cs`). The decision
is direction-aware:

| Server world vs installed client | Result |
|---|---|
| same version | connect normally |
| patch differs (either direction) | connect normally; debug log only |
| server minor **older** than the client | connect normally (the client understands older data) |
| server minor **newer** than the client | connect; show a warning that the seed uses newer world features and the mod should be updated; item flow is not blocked. Unknown additive `options.*` keys warn and keep the client default. |
| major differs | **block** the slot with a clear dialog naming both versions; update the mod or use a matching seed |
| unparsable version | **block** |

`schema_version` and `catalog_version` mismatches are always blocking, regardless of
`WORLD_VERSION`. The warning names both versions and the direction; it is a toast, not
a dialog, and the session continues.

## 5. Universal Tracker and the AP floor

Universal Tracker regenerates from the **installed** world's `slot_data` and checksums
the world. A world minor/patch bump therefore requires the matching `bbee.apworld` to be
installed for UT; a mismatched `.apworld` produces UT's checksum warning and is not a
supported acceptance state. `MINIMUM_AP_VERSION` (`0.6.8`) is the floor for the AP
server/generator; the UT pin is documented in
[`tools/apworld/run_ut_tests.py`](../../tools/apworld/run_ut_tests.py) and
[`65-ci.md`](65-ci.md).

## 6. Release checklist

No release without the following bookkeeping:

1. Decide the bump with section 1.
2. Update `worlds/bbee/version.py`:
   - `WORLD_VERSION` always;
   - `SCHEMA_VERSION` on every major release (its major must never diverge from
     `WORLD_VERSION`, and a wire-shape change always bumps it) and on an incompatible
     catalog change like 2.0.0;
   - `CATALOG_VERSION` for a catalog/id change.
3. Update `worlds/bbee/archipelago.json` (`world_version`, `minimum_ap_version` when the
   AP floor changes).
4. Add the `## <WORLD_VERSION> — <date>` entry at the top of
   [`worlds/bbee/CHANGELOG.md`](../../worlds/bbee/CHANGELOG.md). A major entry needs the
   migration note.
5. Regenerate the client contract:
   `python3 tools/apworld/check_versions.py --write`.
6. Regenerate the `slot_data` fixtures after a catalog/option change, using the commands
   in [`73-slot-data-dlc-drift.md`](73-slot-data-dlc-drift.md):
   `tools/apworld/export_slot_data_fixture.py` for `slot_data.json`,
   `slot_data-n16.json` and `slot_data-n13.json`.
7. Bump `BbEeArchipelagoMod.csproj` `<Version>` when the client itself changes. Since
   1.2.1 it must equal `WORLD_VERSION`; `VersionContractTests` enforces it.
8. Update the version/current-count tables in `63-slot-data.md` and this document.
9. Build the release artifact and verify it:
   ```bash
   python tools/release/build_mod_release.py --output dist
   python tools/release/build_mod_release.py --verify dist
   ```
   The script checks the version contract, the dependency/JS layout, the Release
   diagnostics exclusion and the hashes; see
   [`tools/release/README.md`](../../tools/release/README.md).
10. Run the gates:
    ```bash
    python3 tools/apworld/check_versions.py --check
    python3 -m pytest worlds/bbee/test -q          # from the Archipelago checkout
    dotnet test tests/BbEeArchipelagoMod.Tests
    dotnet build -c Debug && dotnet build -c Release
    ```

## 7. CI enforcement

- `.github/workflows/apworld.yml`: `check_versions.py --check` before packaging;
  `build_apworld.py` also rejects a missing CHANGELOG entry; the world pytest suite
  includes `VersionContractTest`.
- `.github/workflows/ap-world-tests.yml`: the same checker runs before the pytest and
  generation matrix, so a client/fixture/version drift fails on every `dev` PR.
- `dotnet test`: `VersionContractTests` compares the compiled contract with
  `version.py`, `archipelago.json`, the CHANGELOG and all shipped fixtures.

## 8. Current values

| Value | Current |
|---|---|
| `WORLD_VERSION` | `2.3.0` |
| `SCHEMA_VERSION` | `2` |
| `CATALOG_VERSION` | `4` |
| `MINIMUM_AP_VERSION` | `0.6.8` |
| Plugin version | `2.3.0` |
| Items / locations | `243` / `356` |
