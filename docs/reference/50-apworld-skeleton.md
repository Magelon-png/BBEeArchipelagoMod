# AP world skeleton, manifest and static catalog maps (#50)

> Issue: [#50](https://github.com/Magelon-png/BBEeArchipelagoMod/issues/50).
> Status: implemented and verified against Archipelago **0.6.8**.
>
> Sibling documents: [options/starting character](51-apworld-options.md),
> [regions/rules](52-apworld-regions.md), [item pool](53-apworld-items.md),
> [locations](54-apworld-locations.md), [`slot_data`](63-slot-data.md),
> [packaging](61-apworld-packaging.md).
>
> Design references: [discovery 23](../discovery/23-archipelago-items.md),
> [discovery 24](../discovery/24-archipelago-locations.md),
> [discovery 38](../discovery/38-archipelago-regions.md).

## Package layout

The production world lives in [`worlds/bbee/`](../../worlds/bbee). Each module owns
one issue's concern:

```
worlds/bbee/
  __init__.py        exports BbEeWorld
  archipelago.json   game / minimum_ap_version / world_version / compatible_version
  world.py           the World class and generation steps
  options.py         player options                         (#51)
  data.py            generated static catalog and indexes   (#50)
  regions.py         region creation                        (#52)
  locations.py       location creation/assignment           (#54)
  rules.py           access rules and completion            (#52)
  items.py           classifications and pool composition   (#53)
  slot_data.py       slot_data builder/validator/UT restore (#63)
  version.py         schema / catalog / world versions      (#63/#61)
  README.md          shipped world readme
  CHANGELOG.md       shipped changelog
  test/              catalog, option, location, pool, rule, schema and packaging tests
```

`BbEeWorld` is registered as `BlazBlue Entropy Effect` by importing
`worlds/bbee/__init__.py`. The world keeps `item_name_to_id` and
`location_name_to_id` static so the datapackage is complete even when a seed excludes
actors.

## Manifest

`worlds/bbee/archipelago.json`:

```json
{
  "game": "BlazBlue Entropy Effect",
  "minimum_ap_version": "0.6.8",
  "world_version": "3.0.0",
  "compatible_version": 7,
  "authors": ["Magelon-png"]
}
```

`compatible_version: 7` is required by the AP 0.6.8 `.apworld` loader (see
[packaging](61-apworld-packaging.md); the artifact extension is `.apworld`, not
`.zip`). The build script asserts that
`world_version` and `minimum_ap_version` match
[`worlds/bbee/version.py`](../../worlds/bbee/version.py), so the manifest cannot drift
from the code.

## Static catalog

`worlds/bbee/data.py` is generated from the committed catalogs:

| Catalog | Rows | Use |
|---|---:|---|
| `docs/data/23-item_catalog.csv` | 244 | `item_name_to_id`, definitions, classifications |
| `docs/data/23-potential_items.csv` | 171 | per-actor potential item lines |
| `docs/data/23-mind_crystals.csv` | 42 | crystal item/location pairs |
| `docs/data/24-location_catalog.csv` | 356 | `location_name_to_id`, families, actor |
| `docs/data/24-zone_bosses.csv` | 8 | zone 1–4 boss pairs |

The generated blocks are Python tuples rather than runtime CSV reads: an `.apworld` is
a ZIP container with the `.apworld` extension and must not depend on a repository
checkout. The committed CSVs remain the source of truth:

```bash
python tools/apworld/generate_world_data.py --write   # regenerate
python tools/apworld/generate_world_data.py --check   # fail on drift
```

The world fails to import if the catalog contract is broken: counts, unique names and
ids, retired ids (`6200018`, `6307001`), two bosses per zone 1–4, mind levels
`1..50`, and the tactics thresholds `15..150`. `test_catalog.py` re-reads the CSVs and
compares every item/location/potential/crystal/zone-boss row; the generator
`--check` is also part of CI.

## Verification

- AP 0.6.8 registers `BlazBlue Entropy Effect` (`AutoWorldRegister.world_types`).
- The static maps match the catalog: **244 items / 356 locations** at 4.0.0 (catalog 2
  retired the five zone items and added one; catalog 1.2.0 retired four 1.0.0 location
  rows), all names and numeric ids unique and inside the documented ranges.
- The tests assert retired ids are not reused and the generated blocks are not stale.
- The full world suite runs on AP 0.6.8.

## Boundaries

#50 creates the package, manifest, catalog and registration. Logic, the item pool and
the actual location graph are owned by the sibling documents above; the static maps
are intentionally complete before any option filtering happens.
