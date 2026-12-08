"""Character selection, subset counts and slot_data (#153)."""

from __future__ import annotations

import unittest

from Options import OptionError
from test.general import setup_multiworld

from worlds.bbee import data, slot_data
from worlds.bbee.options import CHARACTER_OPTION_VALUES
from worlds.bbee.world import BbEeWorld

from .bases import ALL_DLC, options_for
from .test_options import _actor_ids, _actor_names, _mentions_actor

STEPS = ("generate_early", "create_regions", "create_items", "set_rules")


def _generate(seed: int = 1, **overrides):
    return setup_multiworld(
        BbEeWorld,
        steps=STEPS,
        seed=seed,
        options=options_for(**overrides),
    )


def _real_locations(multiworld) -> list:
    return [
        location
        for location in multiworld.get_locations(1)
        if location.address is not None
    ]


def _pool(multiworld) -> list:
    return list(multiworld.itempool)


class SelectionModeTest(unittest.TestCase):
    def test_all_is_the_default_and_matches_eligibility(self) -> None:
        world = _generate(1).worlds[1]
        self.assertEqual(world.options.character_selection.current_key, "all")
        self.assertEqual(world.included_actors, world.eligible_actors)
        self.assertEqual(len(world.included_actors), len(ALL_DLC) + 13)

    def test_all_remains_byte_compatible_with_the_default(self) -> None:
        first = _generate(7).worlds[1]
        second = _generate(7, character_selection="all").worlds[1]
        self.assertEqual(first.included_actors, second.included_actors)
        self.assertEqual(first.starting_actor, second.starting_actor)

    def test_random_includes_exactly_the_requested_count(self) -> None:
        for count in (1, 3, 5, 17):
            with self.subTest(count=count):
                world = _generate(
                    11,
                    character_selection="random",
                    character_count=count,
                    goal_character_count=min(count, 3),
                ).worlds[1]
                self.assertEqual(len(world.included_actors), count)
                self.assertEqual(len(set(world.included_actors)), count)
                self.assertTrue(set(world.included_actors) <= set(world.eligible_actors))

    def test_random_is_seed_deterministic(self) -> None:
        first = _generate(13, character_selection="random", character_count=3).worlds[1]
        second = _generate(13, character_selection="random", character_count=3).worlds[1]
        self.assertEqual(first.included_actors, second.included_actors)
        self.assertEqual(first.starting_actor, second.starting_actor)

    def test_random_larger_than_eligibility_is_rejected(self) -> None:
        with self.assertRaises(OptionError) as context:
            _generate(
                1,
                dlc_owned=set(),
                include_collab_characters=False,
                character_selection="random",
                character_count=12,
            )
        self.assertIn("character_count", str(context.exception))

    def test_manual_includes_exactly_the_list(self) -> None:
        world = _generate(
            3,
            character_selection="manual",
            character_list={"ragna", "noel", "icey"},
        ).worlds[1]
        self.assertEqual(
            world.included_actors,
            sorted(CHARACTER_OPTION_VALUES[key] for key in ("ragna", "noel", "icey")),
        )

    def test_manual_accepts_display_names(self) -> None:
        world = _generate(
            3,
            character_selection="manual",
            character_list=["Ragna the Bloodedge", "Noel Vermillion"],
            goal_character_count=2,
        ).worlds[1]
        self.assertEqual(world.included_actors, [100101, 100301])

    def test_manual_empty_list_is_rejected(self) -> None:
        with self.assertRaises(OptionError) as context:
            _generate(1, character_selection="manual", character_list=[])
        self.assertIn("character_list", str(context.exception))

    def test_manual_duplicate_is_rejected(self) -> None:
        with self.assertRaises(OptionError) as context:
            _generate(
                1,
                character_selection="manual",
                character_list=["ragna", "ragna"],
            )
        self.assertIn("duplicate", str(context.exception))

    def test_manual_unknown_name_is_rejected(self) -> None:
        with self.assertRaises(OptionError) as context:
            _generate(1, character_selection="manual", character_list=["unknown"])
        self.assertIn("character_list", str(context.exception))

    def test_manual_unowned_dlc_is_rejected_with_the_pack_name(self) -> None:
        for tag, actor in data.DLC_ACTOR_BY_TAG.items():
            key = next(
                candidate
                for candidate, value in CHARACTER_OPTION_VALUES.items()
                if value == actor
            )
            with self.subTest(tag=tag):
                with self.assertRaises(OptionError) as context:
                    _generate(
                        1,
                        dlc_owned=set(data.DLC_TAGS) - {tag},
                        character_selection="manual",
                        character_list=[key],
                        goal_character_count=1,
                    )
                self.assertIn(tag, str(context.exception))

    def test_manual_disabled_collab_is_rejected(self) -> None:
        for actor in sorted(data.COLLAB_ACTORS):
            key = next(
                candidate
                for candidate, value in CHARACTER_OPTION_VALUES.items()
                if value == actor
            )
            with self.subTest(actor=actor):
                with self.assertRaises(OptionError) as context:
                    _generate(
                        1,
                        include_collab_characters=False,
                        character_selection="manual",
                        character_list=[key],
                        goal_character_count=1,
                    )
                self.assertIn("include_collab_characters", str(context.exception))

    def test_named_starting_character_must_be_included(self) -> None:
        with self.assertRaises(OptionError) as context:
            _generate(
                1,
                character_selection="manual",
                character_list=["ragna", "noel"],
                goal_character_count=2,
                starting_character=100201,
            )
        self.assertIn("starting_character", str(context.exception))

    def test_random_starting_character_comes_from_the_included_set(self) -> None:
        for seed in range(1, 51):
            world = _generate(
                seed,
                character_selection="manual",
                character_list=["ragna", "noel", "icey"],
                starting_character="random",
            ).worlds[1]
            self.assertIn(world.starting_actor, world.included_actors)
            self.assertNotIn(world.starting_actor, world.placed_characters)

    def test_goal_count_is_bounded_by_the_included_set(self) -> None:
        with self.assertRaises(OptionError) as context:
            _generate(
                1,
                character_selection="random",
                character_count=2,
                goal_character_count=3,
            )
        self.assertIn("goal_character_count", str(context.exception))

    def test_goal_specific_character_must_be_included(self) -> None:
        with self.assertRaises(OptionError) as context:
            _generate(
                1,
                character_selection="manual",
                character_list=["ragna", "noel"],
                goal_character_count=2,
                victory_condition="specific_character",
                goal_specific_character=100201,
            )
        self.assertIn("goal_specific_character", str(context.exception))

    def test_random_goal_character_comes_from_the_included_set(self) -> None:
        for seed in range(1, 51):
            world = _generate(
                seed,
                character_selection="manual",
                character_list=["ragna", "noel", "icey"],
                victory_condition="specific_character",
                goal_specific_character="random",
            ).worlds[1]
            self.assertIn(world.goal_actor, world.included_actors)


class SelectionExclusionTest(unittest.TestCase):
    """#153: every removal source must leave no trace of the actor.

    ``character_selection`` is combined with the DLC/collab filters here so a
    future refactor cannot satisfy the count arithmetic while still creating one
    excluded actor's region, location or item.
    """

    def _assert_no_contribution(self, multiworld, world, excluded) -> None:
        locations = _real_locations(multiworld)
        location_names = {location.name for location in locations}
        location_ids = {
            location.address for location in locations if location.address is not None
        }
        item_names = [item.name for item in _pool(multiworld)]
        item_name_set = set(item_names)
        pool_ids = {item.code for item in _pool(multiworld) if item.code is not None}
        region_names = {region.name for region in multiworld.get_regions(1)}

        for actor in sorted(excluded):
            name = data.ACTOR_NAMES[actor]
            with self.subTest(excluded_actor=name):
                catalog_names = _actor_names(actor)
                excluded_location_ids, excluded_item_ids = _actor_ids(actor)
                self.assertEqual(
                    sorted(catalog_names & location_names),
                    [],
                    f"{name} still owns locations",
                )
                self.assertEqual(
                    sorted(catalog_names & item_name_set),
                    [],
                    f"{name} still owns items",
                )
                self.assertEqual(
                    sorted(catalog_names & region_names),
                    [],
                    f"{name} still owns regions",
                )
                self.assertEqual(excluded_location_ids & location_ids, frozenset())
                self.assertEqual(excluded_item_ids & pool_ids, frozenset())

        # No remaining name in the seed may reference an excluded actor at all.
        mentions = sorted(
            f"{data.ACTOR_NAMES[actor]}: {text}"
            for text in (*location_names, *item_names, *region_names)
            for actor in sorted(excluded)
            if _mentions_actor(text, data.ACTOR_NAMES[actor])
        )
        self.assertEqual(mentions, [])

    def test_manual_exclusion_removes_every_trace(self) -> None:
        multiworld = _generate(
            101,
            character_selection="manual",
            character_list=["ragna", "noel", "icey"],
        )
        world = multiworld.worlds[1]
        excluded = set(world.eligible_actors) - set(world.included_actors)
        self.assertEqual(len(excluded), 14)
        self._assert_no_contribution(multiworld, world, excluded)

    def test_random_exclusion_removes_every_trace(self) -> None:
        multiworld = _generate(
            102,
            character_selection="random",
            character_count=5,
            goal_character_count=3,
        )
        world = multiworld.worlds[1]
        excluded = set(world.eligible_actors) - set(world.included_actors)
        self.assertEqual(len(excluded), 12)
        self._assert_no_contribution(multiworld, world, excluded)

    def test_manual_and_dlc_filter_compose(self) -> None:
        multiworld = _generate(
            103,
            dlc_owned={"Hazama", "Bullet"},
            character_selection="manual",
            character_list=["jin", "noel"],
            goal_character_count=2,
        )
        world = multiworld.worlds[1]
        self.assertEqual(len(world.eligible_actors), 15)
        self.assertEqual(len(world.included_actors), 2)
        self._assert_no_contribution(
            multiworld,
            world,
            set(world.eligible_actors) - set(world.included_actors),
        )

    def test_manual_and_dlc_and_collab_filters_compose(self) -> None:
        multiworld = _generate(
            104,
            dlc_owned={"Hazama", "Bullet"},
            include_collab_characters=False,
            character_selection="manual",
            character_list=["ragna", "noel"],
            goal_character_count=2,
        )
        world = multiworld.worlds[1]
        self.assertEqual(len(world.eligible_actors), 13)
        self.assertEqual(len(world.included_actors), 2)
        removed = set(data.ACTOR_SET) - set(world.included_actors)
        self.assertEqual(len(removed), 15)
        self._assert_no_contribution(multiworld, world, removed)


class SubsetCountTest(unittest.TestCase):
    def test_locations_items_and_regions_scale_with_the_included_set(self) -> None:
        for n in (1, 3, 5, 13, 17):
            with self.subTest(n=n):
                overrides = (
                    {"goal_character_count": n}
                    if n < 3
                    else {}
                )
                multiworld = (
                    _generate(23)
                    if n == 17
                    else _generate(
                        23,
                        character_selection="random",
                        character_count=n,
                        **overrides,
                    )
                )
                world = multiworld.worlds[1]

                locations = _real_locations(multiworld)
                self.assertEqual(len(world.included_actors), n)
                self.assertEqual(len(locations), 15 * n + 101)
                self.assertEqual(len(_pool(multiworld)), len(locations))
                self.assertEqual(len(multiworld.get_regions(1)), 6 * n + 51)

                counts = {}
                for item in _pool(multiworld):
                    counts[item.name] = counts.get(item.name, 0) + 1
                character_names = {
                    data.CHARACTER_ITEM_BY_ACTOR[actor].name
                    for actor in world.included_actors
                }
                self.assertEqual(
                    sum(
                        count
                        for name, count in counts.items()
                        if name in character_names
                    ),
                    n - 1,
                )

                for actor in data.ACTORS:
                    potential_names = {
                        item.name for item in data.POTENTIAL_ITEMS_BY_ACTOR[actor]
                    }
                    present = sum(counts.get(name, 0) for name in potential_names)
                    self.assertEqual(
                        present,
                        len(data.POTENTIAL_ITEMS_BY_ACTOR[actor])
                        if actor in world.included_actors
                        else 0,
                        actor,
                    )

    def test_manual_subset_pool_and_locations_match(self) -> None:
        keys = ["ragna", "noel", "jin", "taokaka"]
        multiworld = _generate(
            5, character_selection="manual", character_list=keys
        )
        world = multiworld.worlds[1]
        self.assertEqual(len(world.included_actors), len(keys))
        self.assertEqual(len(_real_locations(multiworld)), 15 * len(keys) + 101)
        self.assertEqual(len(_pool(multiworld)), 15 * len(keys) + 101)


class SubsetSlotDataTest(unittest.TestCase):
    def test_subset_payload_is_valid_and_keeps_the_full_maps(self) -> None:
        for label, overrides in (
            ("random", {"character_selection": "random", "character_count": 5}),
            (
                "manual",
                {
                    "character_selection": "manual",
                    "character_list": ["ragna", "noel", "icey"],
                },
            ),
        ):
            with self.subTest(mode=label):
                world = _generate(31, **overrides).worlds[1]
                payload = slot_data.build_slot_data(world)
                slot_data.validate_slot_data(payload)
                included = sorted([payload["starting_character"], *payload["characters"]])
                self.assertEqual(included, sorted(world.included_actors))
                self.assertTrue(set(included) <= set(world.eligible_actors))
                self.assertEqual(
                    payload["dlc_characters"],
                    sorted(actor for actor in included if actor in data.DLC_ACTORS),
                )
                self.assertEqual(len(payload["item_ids"]), 244)
                self.assertEqual(len(payload["location_ids"]), 356)
                self.assertEqual(
                    payload["options"]["character_selection"], label
                )
                if label == "manual":
                    self.assertEqual(
                        sorted(payload["options"]["character_list"]),
                        ["icey", "noel", "ragna"],
                    )
                else:
                    self.assertEqual(payload["options"]["character_count"], 5)


if __name__ == "__main__":
    unittest.main()
