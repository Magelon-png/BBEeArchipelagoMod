# AP world location catalog and region assignment (#54)

> Issue: [#54](https://github.com/Magelon-png/BBEeArchipelagoMod/issues/54).
> Status: implemented and verified against Archipelago **0.6.8**.
>
> Sibling documents: [skeleton/catalog](50-apworld-skeleton.md),
> [options/starting character](51-apworld-options.md),
> [regions/rules](52-apworld-regions.md), [item pool](53-apworld-items.md),
> [`slot_data`](63-slot-data.md), [packaging](61-apworld-packaging.md).
>
> Design references: [discovery 24](../discovery/24-archipelago-locations.md),
> [discovery 38 §3.2](../discovery/38-archipelago-regions.md).

## Location families

| Family | Count | Region |
|---|---:|---|
| zones | 6N | the actor's zone region |
| zone bosses | 8N (2 per zone 1–4) | the matching zone region |
| clears | N | zone 4 region |
| shared bosses | 3 | `Susanoo` (503301) or `Extreme Bosses` (503601, 503401) |
| mind levels | 49 | `Mind Zone 1..6`, the raw levels 2..50 (tiers of 8/8/8/8/8/9) |
| tactics | 10 | `Tactics` |
| crystals | 39 | one `Mind Crystal <id>` region each (three quest-granted crystals have no location) |
| milestone events | 2 | address `None`, not in the item pool |

At N=17 this is **356** locations: 102 zones, 136 zone-boss checks, 17 clears, 3 shared
bosses, 49 mind levels, 10 tactics thresholds and 39 crystal unlocks. The counts are
`15N + 101`. Since 4.0.0 (#153) `N` is the seed's included-character count;
`character_selection: all` keeps the previous N.

## Region assignment

The zone-boss checks share their zone's access rule, so they live in the zone region
instead of 136 extra regions. The clear is in the zone 4 region (a Normal clear ends
at zone 4). Mind levels are grouped in six zone tiers driven by `data.MIND_LEVEL_TIER`,
each crystal has its own region but the entrance rule is the crystal's five-crystal band
(not the individual crystal item), and the tactical thresholds share one post-clear
region.

Excluded actors contribute no locations and no character regions. The shared regions
always exist. `locations.create_all_locations` records every created key and raises if
a catalog location would be added twice.

## Events

`Post First Run` and `Post Clear` are event locations created with
`Region.add_event`: address `None`, a `code=None` event item, never in `itempool` and
never in `slot_data.location_ids`. They gate crystals, Mind tier 1, tactics and the
Extreme unlock rule (see [regions/rules](52-apworld-regions.md)).

## Name ownership and style

The AP layer only wraps game data: `<Actor> - Zone N`, `<Actor> - Zone N: <Boss>`,
`<Actor> - Clear`, `Mind Upgrade - Level N`, `Mind Crystal - <Crystal>` and
`Tactics Collected - N` are AP-authored wrappers, while the actor, boss and Crystal
names are game-provided. Shared boss names (`Susanoo`, `Take-Mikazuchi`, `Izanami`)
are game-provided too. [`LEXICON.md`](../../LEXICON.md) owns the approved spellings and
style rules (#179); `CatalogNameStyleTest` and `NameStyleGuardTests` enforce them.

## Verification

The location tests build N=17/15/13 worlds and assert:

- the created real-location names equal the catalog rows for the included actors plus
  the shared families;
- each included actor has exactly 15 locations;
- every zone/boss/clear/mind/crystal/tactics location is in the documented region;
- the shared bosses are in `Susanoo`/`Extreme Bosses`;
- event locations have address `None`, are absent from the pool and are not counted as
  real locations;
- N=15/13 omit the excluded actors' locations and regions, with no orphan region;
- every level 2..50 is in the `Mind Zone <tier>` region from `data.MIND_LEVEL_TIER`;
- the region count is `51 + 6N`.

The catalog test independently re-reads `24-location_catalog.csv` and compares every
`(locationId, key, name, family, character)` row.
