"""Location creation and region assignment (discovery 38 §3.2)."""

from __future__ import annotations

from typing import Any

from BaseClasses import Location, Region

from . import data


class BBeeLocation(Location):
    game = data.GAME


def _add_location(world: Any, region: Region, definition: data.LocationDef) -> BBeeLocation:
    if definition.key in world.created_location_keys:  # pragma: no cover - guard only
        raise ValueError(f"Location {definition.key!r} was added to more than one region")
    location = BBeeLocation(
        world.player, definition.name, definition.location_id, region
    )
    region.locations.append(location)
    world.created_location_keys.add(definition.key)
    return location


def create_all_locations(world: Any) -> None:
    """Populate every region created by :mod:`regions`.

    Per entitled actor: six zone checks, two zone-boss checks in each of zones
    1..4, and one clear check in zone 4.  Shared: three boss checks, 49 mind
    level checks in ten bands, ten tactics thresholds and 39 crystal checks.
    The two milestone events are address-``None`` event locations.
    """

    world.created_location_keys = set()
    world.clear_locations = []

    for actor in world.entitled_actors:
        for zone in data.ZONES:
            region = world.zone_regions[(actor, zone)]
            _add_location(world, region, data.ZONE_LOCATION[(actor, zone)])
            if zone <= 4:
                for boss_location in data.ZONE_BOSS_LOCATIONS[(actor, zone)]:
                    _add_location(world, region, boss_location)
            if zone == 4:
                world.clear_locations.append(
                    _add_location(world, region, data.CLEAR_LOCATION[actor])
                )

    _add_location(
        world, world.susanoo_region, data.SHARED_BOSS_LOCATIONS[503301]
    )
    _add_location(
        world, world.extreme_boss_region, data.SHARED_BOSS_LOCATIONS[503601]
    )
    _add_location(
        world, world.extreme_boss_region, data.SHARED_BOSS_LOCATIONS[503401]
    )

    for band, region in enumerate(world.mind_band_regions, start=1):
        first_level = (band - 1) * data.MIND_LEVELS_PER_BAND + 1
        for level in range(first_level, first_level + data.MIND_LEVELS_PER_BAND):
            # Level 1 is the save's initial value and is not a check (#116).
            location = data.MIND_LEVEL_LOCATION.get(level)
            if location is not None:
                _add_location(world, region, location)

    for crystal_id, region in world.crystal_regions.items():
        _add_location(world, region, data.CRYSTAL_LOCATION[crystal_id])

    for threshold in sorted(data.TACTICS_LOCATION):
        _add_location(world, world.tactics_region, data.TACTICS_LOCATION[threshold])

    # Region.add_event returns the event Item; its ``location`` is the
    # address-None Location the tests need to inspect.
    world.event_locations = {
        data.POST_FIRST_RUN_EVENT: world.post_first_run_region.add_event(
            data.POST_FIRST_RUN_EVENT
        ).location,
        data.POST_CLEAR_EVENT: world.post_clear_region.add_event(
            data.POST_CLEAR_EVENT
        ).location,
    }
