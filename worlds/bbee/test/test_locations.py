"""Location catalog and region assignment (issue #54)."""

from __future__ import annotations

import unittest

from worlds.bbee import data

from .bases import BBeeN13TestBase, BBeeN15TestBase, BBeeTestBase


def _real_locations(multiworld, player: int = 1):
    return [
        location
        for location in multiworld.get_locations(player)
        if location.address is not None
    ]


def _expected_names(world) -> set[str]:
    names: set[str] = set()
    for actor in world.entitled_actors:
        for zone in data.ZONES:
            names.add(data.ZONE_LOCATION[(actor, zone)].name)
            if zone <= 4:
                names.update(
                    location.name for location in data.ZONE_BOSS_LOCATIONS[(actor, zone)]
                )
            if zone == 4:
                names.add(data.CLEAR_LOCATION[actor].name)
    names.update(location.name for location in data.SHARED_BOSS_LOCATIONS.values())
    names.update(location.name for location in data.MIND_LEVEL_LOCATION.values())
    names.update(location.name for location in data.TACTICS_LOCATION.values())
    names.update(location.name for location in data.CRYSTAL_LOCATION.values())
    return names


class LocationCatalogTest(BBeeTestBase):
    def test_every_catalog_row_is_created_for_n17(self) -> None:
        real = _real_locations(self.multiworld)
        self.assertEqual(len(real), 356)
        self.assertEqual({location.name for location in real}, _expected_names(self.world))

    def test_each_entitled_actor_has_fifteen_locations(self) -> None:
        for actor in self.world.entitled_actors:
            actor_locations = [
                location
                for location in _real_locations(self.multiworld)
                if data.LOCATION_BY_NAME[location.name].character == actor
            ]
            self.assertEqual(len(actor_locations), 15, actor)

    def test_zone_bosses_share_their_zone_region(self) -> None:
        for actor in self.world.entitled_actors:
            for zone in range(1, 5):
                expected = data.region_zone_name(actor, zone)
                for definition in (
                    data.ZONE_LOCATION[(actor, zone)],
                    *data.ZONE_BOSS_LOCATIONS[(actor, zone)],
                ):
                    location = self.world.multiworld.get_location(
                        definition.name, self.player
                    )
                    self.assertEqual(location.parent_region.name, expected)
            clear = self.world.multiworld.get_location(
                data.CLEAR_LOCATION[actor].name, self.player
            )
            self.assertEqual(
                clear.parent_region.name, data.region_zone_name(actor, 4)
            )

    def test_shared_regions(self) -> None:
        for boss_id in (503301,):
            location = self.world.multiworld.get_location(
                data.SHARED_BOSS_LOCATIONS[boss_id].name, self.player
            )
            self.assertEqual(location.parent_region.name, "Susanoo")
        for boss_id in (503601, 503401):
            location = self.world.multiworld.get_location(
                data.SHARED_BOSS_LOCATIONS[boss_id].name, self.player
            )
            self.assertEqual(location.parent_region.name, "Extreme Bosses")

    def test_mind_levels_are_tiered_by_zone(self) -> None:
        for level, tier in data.MIND_LEVEL_TIER.items():
            location = self.world.multiworld.get_location(
                data.MIND_LEVEL_LOCATION[level].name, self.player
            )
            self.assertEqual(
                location.parent_region.name, data.region_mind_tier_name(tier)
            )
        self.assertEqual(data.MIND_TIER_SIZES, (8, 8, 8, 8, 8, 9))
        self.assertEqual(data.MIND_TIER_LEVELS[1], tuple(range(2, 10)))
        self.assertEqual(data.MIND_TIER_LEVELS[6], tuple(range(42, 51)))

    def test_crystals_and_tactics_have_their_own_regions(self) -> None:
        for crystal_id in data.CRYSTAL_LOCATION:
            location = self.world.multiworld.get_location(
                data.CRYSTAL_LOCATION[crystal_id].name, self.player
            )
            self.assertEqual(
                location.parent_region.name, data.region_crystal_name(crystal_id)
            )
        for threshold in data.TACTICS_THRESHOLDS:
            location = self.world.multiworld.get_location(
                data.TACTICS_LOCATION[threshold].name, self.player
            )
            self.assertEqual(location.parent_region.name, "Tactics")

    def test_event_locations_are_address_none_and_not_in_the_pool(self) -> None:
        pool_names = {item.name for item in self.multiworld.itempool}
        for event_name, location in self.world.event_locations.items():
            self.assertIsNone(location.address)
            self.assertEqual(location.name, event_name)
            self.assertNotIn(event_name, pool_names)
            self.assertNotIn(location, _real_locations(self.multiworld))

    def test_region_count(self) -> None:
        self.assertEqual(len(self.multiworld.regions), 51 + 6 * len(self.world.entitled_actors))


class N15LocationTest(BBeeN15TestBase):
    def test_n15_removes_only_the_excluded_actor(self) -> None:
        real = _real_locations(self.multiworld)
        self.assertEqual(len(real), 326)
        self.assertEqual({location.name for location in real}, _expected_names(self.world))
        self.assertFalse(
            any("100401" in key for key in self.world.created_location_keys)
        )
        self.assertFalse(
            any("103101" in key for key in self.world.created_location_keys)
        )


class N13LocationTest(BBeeN13TestBase):
    def test_n13_has_no_dlc_region_or_location(self) -> None:
        real = _real_locations(self.multiworld)
        self.assertEqual(len(real), 296)
        self.assertEqual({location.name for location in real}, _expected_names(self.world))
        for actor in data.DLC_ACTORS:
            self.assertFalse(
                any(f"bbee_{actor}_" in key for key in self.world.created_location_keys)

            )
            self.assertFalse(
                any(
                    region.name == data.region_zone_name(actor, zone)
                    for region in self.multiworld.regions
                    for zone in data.ZONES
                )
            )


if __name__ == "__main__":
    unittest.main()
