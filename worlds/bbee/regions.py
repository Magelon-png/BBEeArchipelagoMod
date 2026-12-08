"""Region creation for the discovery 38 §3 graph.

Region count at N=17 is 153 with per-crystal gates (161 in the discovery table,
which also counts a ``victory`` region).  Here victory is the completion rule,
not a region: it adds no locations and no items, so the extra region would be
empty.
"""

from __future__ import annotations

from typing import Any

from BaseClasses import Region

from . import data


def create_all_regions(world: Any) -> None:
    menu = Region("Menu", world.player, world.multiworld)

    world.zone_regions: dict[tuple[int, int], Region] = {}
    for actor in world.included_actors:
        for zone in data.ZONES:
            world.zone_regions[(actor, zone)] = Region(
                data.region_zone_name(actor, zone), world.player, world.multiworld
            )

    world.susanoo_region = Region("Susanoo", world.player, world.multiworld)
    world.extreme_boss_region = Region("Extreme Bosses", world.player, world.multiworld)

    world.mind_tier_regions: list[Region] = []
    for tier in data.ZONES:
        world.mind_tier_regions.append(
            Region(
                data.region_mind_tier_name(tier), world.player, world.multiworld
            )
        )

    world.crystal_regions: dict[int, Region] = {}
    for crystal_id in sorted(data.CRYSTAL_LOCATION):
        world.crystal_regions[crystal_id] = Region(
            data.region_crystal_name(crystal_id), world.player, world.multiworld
        )

    world.tactics_region = Region("Tactics", world.player, world.multiworld)

    world.post_first_run_region = Region(
        "Post First Run", world.player, world.multiworld
    )
    world.post_clear_region = Region("Post Clear", world.player, world.multiworld)

    world.multiworld.regions += [
        menu,
        *world.zone_regions.values(),
        world.susanoo_region,
        world.extreme_boss_region,
        *world.mind_tier_regions,
        *world.crystal_regions.values(),
        world.tactics_region,
        world.post_first_run_region,
        world.post_clear_region,
    ]
