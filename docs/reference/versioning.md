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
| **Major** | Incompatible with previous versions. **Any `schema_version` or `catalog_version` change is major**: the client requires an exact match, so a newer client cannot read an older seed and an older client cannot play a newer seed. |
| **Minor** | Additive, optional features or options that leave `schema_version` and `catalog_version` unchanged. A newer client reads older seeds; an older client connects and may miss the feature. |
| **Patch** | Bug fixes only: no wire, catalog or schema change. |

"Backwards compatible" is only possible when the **schema and catalog match**. The exact
gates are the real compatibility contract; `WORLD_VERSION` is the human-facing summary.

### Decision rule (read before bumping)

1. **Did any catalog data change?** Any item/location row, id, key, name, category,
   `maxCopies`, trap/filler split, or catalog CSV change → `catalog_version++`. This is
   **major**, and a major requires `schema_version++` and a migration note.
2. **Did the `slot_data` shape change?** Missing/renamed/retyped field, new required
   field, changed semantics → `schema_version++`. This is **major**, even when the
   catalog is unchanged.
3. **Does an older client block a new value?** A new `difficulty_model` value or any
   value the client validates with an exact allow-list is a hard block for that seed;
   it is **major** unless the client is changed to warn instead of block.
4. **Only additive, optional options/behaviour, with the same schema/catalog and every
   old value still accepted?** → **minor**.
5. **No wire, id or catalog change at all?** → **patch**.

**Never label an append-only item/location addition as minor.** The catalog gate blocks
in both directions; "append-only" describes the ids, not the compatibility.

### Historical correction (2026-12-01)

Before 3.0.0, catalog changes and new option values (1.2.0, 2.1.0, 2.2.0) and the
unreleased 2.3.0 work were sometimes described as minor because the old text said "an
older client connects". That was wrong: the client's exact catalog/schema check blocks
the seed in both directions. The historical CHANGELOG labels are unchanged, but the
corrected rule is used from **3.0.0** onward. The unreleased 2.3.0 work is folded into
3.0.0.

### Repository examples

| Change | Bump | Why |
|---|---|---|
| 1.2.0 removed four location checks (`bbee_start`, Mind level 1, three quest-granted crystals) and added crystal zone rules | **major (historical label: minor)** | The catalog changed; the exact gate blocks cross-version play. |
| 1.2.1 switched the default `accessibility` from `minimal` to `full` | **patch** | No wire, id or catalog change; existing seeds keep their recorded option. |
| 1.3.0 paced the 49 Mind-level checks by six zone tiers (#136) | **minor** | Only newly generated seeds change; old seeds keep their recorded logic, and no id, name, `slot_data` shape or catalog changed. |
| 1.4.0 added the optional `potential_handling` option (#138) | **minor** | Additive and optional: a 1.3.x payload without the field keeps `add_to_pool`, and an unknown `options.*` key warns while the client keeps its default. |
| 2.0.0 replaced the five zone items with one `Progressive Zone Access` item, gated the clear at four copies (#140) and gated Giant Slayer (#142) | **major** | The item catalog changed; `schema_version` and `catalog_version` were both bumped and a migration note was mandatory. |
| `progressive_entropy` (2.1.0, formerly `forced_max`) as a new `difficulty_model` value | **major (historical label: minor)** | The client's exact allow-list blocks the value on an older client; it is a hard block for the seed. |
| 2.2.0 added the 10-copy Heat Regulator | **major (historical label: minor)** | Append-only `useful` item (`6207001`); catalog 240/`catalog_version` 3. The exact catalog check blocks a 2.1.x client, and a 2.2.x client blocks a 2.1.x seed. |
| 3.0.0 adds the mode ladder, configurable floor and regulator reclassification | **major** | Catalog 242/`catalog_version` 4 and `schema_version` 3. A 2.x client is blocked in both directions; the apworld and mod must ship together. |
| 3.1.0 adds the optional `victory_condition` options (#149) | **minor** | Additive and optional: schema 3/catalog 4 stay, a payload without the fields keeps the historical 3-distinct goal, and an unknown `options.*` key warns. A non-default goal still needs the 3.1.0 mod, because an older client keeps the default; ship them together. |
| 3.2.0 adds the repeat Advanced/Extreme boss sibling credit (#146) | **minor** | Client-only gameplay behaviour: schema 3/catalog 4 and the world logic are unchanged. The bump keeps the apworld and mod paired for Universal Tracker's checksum. |
| 3.2.1 adds the zone-3 Gearhulk combined boss credit (#154) | **patch** | Client-only behaviour with no id, wire-shape, catalog or world-logic change; the world is byte-compatible with 3.2.0. The patch keeps the apworld and mod paired for Universal Tracker's checksum. |
| 3.2.2 makes an Extreme boss defeat advance the matching Advanced-mode Mind Crystal task (#152) | **patch** | Client-only gameplay behaviour with no id, wire-shape, catalog or world-logic change; the world is byte-compatible with 3.2.1. The patch keeps the apworld and mod paired for Universal Tracker's checksum. |
| 3.2.3 keeps the player's saved difficulty mode across restarts on a `progressive_entropy` seed (#158) | **patch** | Client-only bug fix with no id, wire-shape, catalog or world-logic change; the world is byte-compatible with 3.2.2. The patch keeps the apworld and mod paired for Universal Tracker's checksum. |
| 4.0.0 replaces the em dash in item and location display names with the spaced ASCII hyphen (#155) and adds configurable character selection (#153), the debuff-burst trap replacement and trap-name wording (#159/#164) and the Escape death / Tactic Rarity families (#162/#163) | **major** | #155 and the trap/new-item changes are catalog changes (every name row is catalog data), so `catalog_version` 5 and `schema_version` 4. #153 changes the `characters` semantics to an included subset and adds three `slot_data` fields, which is also schema-breaking. The #179 renames (`Progressive entropy reduction` → **Progressive Entropy Reduction**, `Reborn Life` → **Escape death**) ride the same unreleased catalog 5. Ids and keys are unchanged except the retired zone trap (`6204002`, kept in the retiree lists); old YAML trap names stop resolving and a 3.x client rejects a 4.0.0 seed (and the reverse). |
| 4.0.1 drops the crystal/Mind zone-entry pacing and reclassifies Progressive Mind Upgrade/crystals as `useful` | **patch** | No catalog, schema or `slot_data` change; the world logic and internal classification only. UT needs the matching 4.0.1 apworld. |
| A pure zone-rule or display bug fix with no id/format change | **patch** | Nothing on the wire changes. |

### What is a major change here

- **any `catalog_version` bump** — including an append-only item, location, check,
  character or boss row; the exact catalog gate blocks both directions;
- **any `schema_version` bump** — including a field addition/rename/retype or changed
  `slot_data` semantics;
- a new option value that an older client's exact allow-list blocks;
- removed or renamed location/item ids **without** keeping them in the retiree lists;
- a logic change that strands an already generated old seed;
- a client change that cannot read an older seed's state or save ledger.

A **major bump requires a matching `schema_version` bump and a migration note** in the
CHANGELOG and this document. `schema_version` and `WORLD_VERSION` major must never
diverge. When a catalog change forces a major, bump both `catalog_version` and
`schema_version` even if the field shape is unchanged; the schema gate is what blocks the
old client.

### What is a minor change

- new options or option values that are additive, optional, and leave the exact
  `schema_version`/`catalog_version` gates unchanged, and that an older client can keep
  as a warning/default;
- new client features that read older seeds unchanged;
- new zones/rules that only affect newly generated seeds, leave old seeds playable and do
  not change the catalog or `slot_data` shape.

**Not minor:** appended items, locations, checks, characters or boss rows (they bump
`catalog_version`), and any new value an older client blocks.

### What is a patch

Bug fixes only: no wire-shape change, no id/key rename or removal, no new required
field, no changed `slot_data` semantics.

## 2. The four version numbers

| Version | Location | Meaning | Compatibility |
|---|---|---|---|
| `WORLD_VERSION` | `worlds/bbee/version.py` (mirrored in `archipelago.json` and the generated client file) | release of the apworld | semver; see the matrix below |
| `SCHEMA_VERSION` | `version.py` → generated client contract | shape of `slot_data` | **exact match**; a mismatch is a blocking dialog and **major** |
| `CATALOG_VERSION` | `version.py` → generated client contract | ids/keys/catalog generation (append-only ids, but still a hard gate) | **exact match**; a mismatch is a blocking dialog and **major** |
| Plugin version | `BbEeArchipelagoMod.csproj` `<Version>` → `MyPluginInfo.PLUGIN_VERSION` | client release, shown in logs and F1 | informational; from V1 it mirrors `WORLD_VERSION` (enforced by `VersionContractTests`) |

Relationships:

- a `schema_version` bump **implies** a `WORLD_VERSION` major bump;
- a catalog/id change implies a `catalog_version` bump and a **`WORLD_VERSION` major**
  (and a matching `schema_version` bump); it is never a minor;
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
`WORLD_VERSION`. A seed with a different schema/catalog is a **major** compatibility
case, not a minor; the table's "minor older/newer" rows only apply when both exact gates
match. Universal Tracker's world-side `validate_slot_data` applies the same rule: the
same major is accepted, a different major is refused, and schema/catalog stay exact. The warning names both versions and the direction; it is a toast, not a dialog,
and the session continues.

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

0. **Run the decision rule first.** If the catalog CSV or `slot_data` shape changed, the
   release is **major**, not minor. If you are about to write "minor" while the
   `catalog_version` or `schema_version` changes, stop and reclassify.
1. Decide the bump with section 1.
2. Update `worlds/bbee/version.py`:
   - `WORLD_VERSION` always;
   - `SCHEMA_VERSION` on every major release (its major must never diverge from
     `WORLD_VERSION`, and a wire-shape or catalog change always bumps it);
   - `CATALOG_VERSION` for a catalog/id change; this also forces the major/schema bump.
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
| `WORLD_VERSION` | `4.0.1` |
| `SCHEMA_VERSION` | `4` |
| `CATALOG_VERSION` | `5` |
| `MINIMUM_AP_VERSION` | `0.6.8` |
| Plugin version | `4.0.1` |
| Items / locations | `244` / `356` |
