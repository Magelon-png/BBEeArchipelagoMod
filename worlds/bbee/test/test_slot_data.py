"""slot_data schema, versioning and drift detection (issue #63)."""

from __future__ import annotations

import copy
import json
import unittest

from test.general import setup_multiworld
from worlds.AutoWorld import call_all

from worlds.bbee import data, slot_data, version
from worlds.bbee.world import BbEeWorld

from .bases import ALL_DLC, options_for


def _build(seed: int, options: dict[str, object]) -> tuple[object, dict]:
    multiworld = setup_multiworld(
        BbEeWorld, steps=("generate_early",), seed=seed, options=options
    )
    world = multiworld.worlds[1]
    return world, slot_data.build_slot_data(world)


class SlotDataBuildTest(unittest.TestCase):
    def test_every_config_publishes_every_field(self) -> None:
        cases = (
            (17, ALL_DLC),
            (15, {"Hazama", "Bullet"}),
            (13, set()),
        )
        for expected_n, owned in cases:
            with self.subTest(n=expected_n):
                world, payload = _build(3, options_for(dlc_owned=owned))
                slot_data.validate_slot_data(payload)
                self.assertEqual(len(world.included_actors), expected_n)
                self.assertEqual(payload["schema_version"], version.SCHEMA_VERSION)
                self.assertEqual(payload["world_version"], version.WORLD_VERSION)
                self.assertEqual(payload["catalog_version"], version.CATALOG_VERSION)
                self.assertEqual(payload["starting_character"], world.starting_actor)
                self.assertEqual(payload["characters"], sorted(world.placed_characters))
                self.assertNotIn(payload["starting_character"], payload["characters"])
                self.assertEqual(
                    payload["dlc_characters"],
                    sorted(a for a in world.included_actors if a in data.DLC_ACTORS),
                )
                self.assertEqual(
                    sorted([payload["starting_character"], *payload["characters"]]),
                    sorted(world.included_actors),
                )
                self.assertIsInstance(payload["death_link"], bool)
                self.assertEqual(payload["death_link"], payload["options"]["death_link"])
                self.assertEqual(
                    payload["options"]["potential_handling"], "auto_grant"
                )

    def test_maps_are_complete_and_reversible(self) -> None:
        _, payload = _build(1, options_for())
        self.assertEqual(len(payload["item_ids"]), 244)
        self.assertEqual(len(payload["location_ids"]), 356)
        self.assertEqual(
            set(payload["item_ids"].values()), {item.key for item in data.ITEM_DEFS}
        )
        self.assertEqual(
            set(payload["location_ids"].values()),
            {location.key for location in data.LOCATION_DEFS},
        )
        self.assertEqual(len(set(payload["item_ids"].values())), 244)
        self.assertEqual(len(set(payload["location_ids"].values())), 356)
        self.assertEqual(
            payload["item_keys"],
            {item.name: item.key for item in data.ITEM_DEFS},
        )
        self.assertEqual(
            payload["location_keys"],
            {location.name: location.key for location in data.LOCATION_DEFS},
        )

    def test_json_serializable(self) -> None:
        _, payload = _build(1, options_for())
        self.assertEqual(json.loads(json.dumps(payload)), payload)

    def test_progressive_entropy_settings_are_published(self) -> None:
        _, payload = _build(
            4,
            options_for(
                difficulty_model="progressive_entropy",
                starting_minimum_entropy=50,
                progressive_entropy_step=5,
            ),
        )
        slot_data.validate_slot_data(payload)
        self.assertEqual(payload["options"]["starting_minimum_entropy"], 50)
        self.assertEqual(payload["options"]["progressive_entropy_step"], 5)
        self.assertEqual(payload["options"]["progressive_entropy_items"], 10)

    def test_normal_publishes_the_effective_defaults(self) -> None:
        _, payload = _build(
            4,
            options_for(
                difficulty_model="normal",
                starting_minimum_entropy=50,
                progressive_entropy_step=5,
            ),
        )
        slot_data.validate_slot_data(payload)
        self.assertEqual(payload["options"]["starting_minimum_entropy"], 100)
        self.assertEqual(payload["options"]["progressive_entropy_step"], 10)
        self.assertEqual(payload["options"]["progressive_entropy_items"], 0)

    def test_item_count_must_match_the_settings(self) -> None:
        _, payload = _build(
            4,
            options_for(
                difficulty_model="progressive_entropy",
                starting_minimum_entropy=50,
            ),
        )
        payload["options"]["progressive_entropy_items"] = 4
        with self.assertRaises(slot_data.SlotDataError):
            slot_data.validate_slot_data(payload)

    def test_progressive_entropy_is_published_and_valid(self) -> None:
        world, payload = _build(
            4, options_for(difficulty_model="progressive_entropy")
        )
        slot_data.validate_slot_data(payload)
        self.assertEqual(
            payload["options"]["difficulty_model"], "progressive_entropy"
        )
        self.assertEqual(dict(world.fill_slot_data()), payload)

    def test_fresh_build_is_deterministic_for_seed_and_slot(self) -> None:
        _, first = _build(9, options_for())
        _, second = _build(9, options_for())
        self.assertEqual(first, second)


class SlotDataSchemaFailureTest(unittest.TestCase):
    def setUp(self) -> None:
        _, self.payload = _build(1, options_for())

    def _assert_invalid(self, mutate) -> None:
        broken = copy.deepcopy(self.payload)
        mutate(broken)
        with self.assertRaises(slot_data.SlotDataError):
            slot_data.validate_slot_data(broken)

    def test_missing_field(self) -> None:
        self._assert_invalid(lambda payload: payload.pop("starting_character"))

    def test_extra_field(self) -> None:
        self._assert_invalid(lambda payload: payload.__setitem__("unexpected", 1))

    def test_mistyped_schema_version(self) -> None:
        self._assert_invalid(lambda payload: payload.__setitem__("schema_version", "1"))

    def test_incompatible_schema_version(self) -> None:
        self._assert_invalid(lambda payload: payload.__setitem__("schema_version", 99))

    def test_incompatible_world_version(self) -> None:
        self._assert_invalid(lambda payload: payload.__setitem__("world_version", "0.0.0"))

    def test_same_major_world_version_is_accepted(self) -> None:
        # Patch/minor drift is compatible when schema/catalog match; UT can track
        # a 4.0.0 room with the 4.0.1 installed world.
        for world_version in ("4.0.0", "4.1.0", "4.9.9"):
            with self.subTest(world_version=world_version):
                payload = copy.deepcopy(self.payload)
                payload["world_version"] = world_version
                slot_data.validate_slot_data(payload)

    def test_incompatible_catalog_version(self) -> None:
        self._assert_invalid(lambda payload: payload.__setitem__("catalog_version", 0))

    def test_missing_item_id(self) -> None:
        self._assert_invalid(lambda payload: payload["item_ids"].pop("6200001"))

    def test_changed_location_id(self) -> None:
        self._assert_invalid(
            lambda payload: payload["location_ids"].__setitem__("6300001", "bbee_wrong")
        )

    def test_wrong_accessibility(self) -> None:
        self._assert_invalid(
            lambda payload: payload["options"].__setitem__("accessibility", "all")
        )

    def test_wrong_difficulty_model(self) -> None:
        self._assert_invalid(
            lambda payload: payload["options"].__setitem__("difficulty_model", "max")
        )

    def test_wrong_potential_handling(self) -> None:
        self._assert_invalid(
            lambda payload: payload["options"].__setitem__(
                "potential_handling", "automatic"
            )
        )

    def test_native_heat_is_retired(self) -> None:
        self._assert_invalid(
            lambda payload: payload["options"].__setitem__("difficulty_model", "native_heat")
        )

    def test_forced_max_is_rejected(self) -> None:
        self._assert_invalid(
            lambda payload: payload["options"].__setitem__("difficulty_model", "forced_max")
        )

    def test_unknown_dlc_tag(self) -> None:
        self._assert_invalid(
            lambda payload: payload["options"].__setitem__("dlc_owned", ["Unknown"])
        )

    def test_mistyped_death_link(self) -> None:
        self._assert_invalid(lambda payload: payload.__setitem__("death_link", "false"))

    def test_death_link_mismatch(self) -> None:
        self._assert_invalid(
            lambda payload: payload["options"].__setitem__("death_link", not payload["death_link"])
        )

    def test_characters_contain_starting_character(self) -> None:
        self._assert_invalid(
            lambda payload: payload["characters"].append(payload["starting_character"])
        )

    def test_dlc_characters_mismatch(self) -> None:
        self._assert_invalid(lambda payload: payload.__setitem__("dlc_characters", []))

    def test_non_string_id_key(self) -> None:
        self._assert_invalid(
            lambda payload: payload.__setitem__(
                "item_ids",
                {int(key): value for key, value in payload["item_ids"].items()},
            )
        )


class SlotDataSubsetTest(unittest.TestCase):
    def test_random_subset_is_published_and_valid(self) -> None:
        world, payload = _build(
            41,
            options_for(
                character_selection="random",
                character_count=5,
                goal_character_count=3,
            ),
        )
        slot_data.validate_slot_data(payload)
        included = sorted([payload["starting_character"], *payload["characters"]])
        self.assertEqual(included, sorted(world.included_actors))
        self.assertEqual(len(included), 5)
        self.assertTrue(set(included) <= set(world.eligible_actors))
        self.assertEqual(payload["options"]["character_selection"], "random")
        self.assertEqual(payload["options"]["character_count"], 5)
        self.assertEqual(payload["options"]["character_list"], [])
        self.assertEqual(len(payload["item_ids"]), 244)
        self.assertEqual(len(payload["location_ids"]), 356)

    def test_manual_subset_publishes_the_resolved_list(self) -> None:
        world, payload = _build(
            42,
            options_for(
                character_selection="manual",
                character_list={"ragna", "noel", "icey"},
            ),
        )
        slot_data.validate_slot_data(payload)
        included = sorted([payload["starting_character"], *payload["characters"]])
        self.assertEqual(included, sorted(world.included_actors))
        self.assertEqual(
            payload["options"]["character_list"], ["icey", "noel", "ragna"]
        )
        self.assertEqual(
            payload["dlc_characters"],
            sorted(actor for actor in included if actor in data.DLC_ACTORS),
        )

    def test_all_must_include_every_eligible_actor(self) -> None:
        _, payload = _build(
            43, options_for(character_selection="random", character_count=3)
        )
        payload["options"]["character_selection"] = "all"
        with self.assertRaises(slot_data.SlotDataError):
            slot_data.validate_slot_data(payload)

    def test_random_count_must_match_the_included_set(self) -> None:
        _, payload = _build(
            44, options_for(character_selection="random", character_count=5)
        )
        payload["options"]["character_count"] = 4
        with self.assertRaises(slot_data.SlotDataError):
            slot_data.validate_slot_data(payload)

    def test_manual_list_must_match_the_included_set(self) -> None:
        _, payload = _build(
            45,
            options_for(
                character_selection="manual",
                character_list={"ragna", "noel", "icey"},
            ),
        )
        payload["options"]["character_list"] = ["ragna", "noel"]
        with self.assertRaises(slot_data.SlotDataError):
            slot_data.validate_slot_data(payload)

    def test_goal_count_is_bounded_by_the_included_set(self) -> None:
        _, payload = _build(
            46,
            options_for(
                character_selection="random",
                character_count=5,
                goal_character_count=3,
            ),
        )
        payload["options"]["goal_character_count"] = 6
        with self.assertRaises(slot_data.SlotDataError):
            slot_data.validate_slot_data(payload)

    def test_goal_specific_character_must_be_included(self) -> None:
        _, payload = _build(
            47,
            options_for(
                character_selection="manual",
                character_list={"ragna", "noel"},
                goal_character_count=2,
                victory_condition="specific_character",
                goal_specific_character=100101,
            ),
        )
        payload["options"]["goal_specific_character"] = 100201
        with self.assertRaises(slot_data.SlotDataError):
            slot_data.validate_slot_data(payload)

    def test_restore_reproduces_a_subset_without_redrawing(self) -> None:
        source, payload = _build(
            48,
            options_for(
                character_selection="manual",
                character_list={"ragna", "noel", "icey"},
            ),
        )
        multiworld = setup_multiworld(BbEeWorld, steps=(), seed=99, options=options_for())
        multiworld.re_gen_passthrough = {data.GAME: payload}
        call_all(multiworld, "generate_early")
        world = multiworld.worlds[1]

        self.assertEqual(world.included_actors, source.included_actors)
        self.assertEqual(world.placed_characters, source.placed_characters)
        self.assertEqual(world.options.character_selection.current_key, "manual")
        self.assertEqual(
            sorted(world.options.character_list.value), ["icey", "noel", "ragna"]
        )
        self.assertEqual(slot_data.build_slot_data(world), payload)


class SlotDataRestoreTest(unittest.TestCase):
    def test_restore_reproduces_options_and_draw(self) -> None:
        source_world, payload = _build(
            23,
            options_for(
                dlc_owned={"Hazama", "Bullet"},
                include_collab_characters=False,
                difficulty_model="normal",
                accessibility="minimal",
                potential_handling="add_to_pool",
                trap_percentage=10,
            ),
        )
        multiworld = setup_multiworld(BbEeWorld, steps=(), seed=24, options=options_for())
        multiworld.re_gen_passthrough = {data.GAME: payload}
        call_all(multiworld, "generate_early")
        world = multiworld.worlds[1]

        self.assertEqual(world.starting_actor, source_world.starting_actor)
        self.assertEqual(world.included_actors, source_world.included_actors)
        self.assertEqual(world.placed_characters, source_world.placed_characters)
        self.assertEqual(world.dlc_characters, source_world.dlc_characters)
        self.assertEqual(world.options.accessibility.current_key, "minimal")
        self.assertEqual(world.options.difficulty_model.current_key, "normal")
        self.assertEqual(world.options.potential_handling.current_key, "add_to_pool")
        self.assertEqual(world.options.include_collab_characters.value, 0)
        self.assertEqual(world.options.dlc_owned.value, {"Hazama", "Bullet"})
        self.assertEqual(world.options.trap_percentage.value, 10)
        self.assertEqual(world.options.starting_character.value, source_world.starting_actor)

        self.assertEqual(slot_data.build_slot_data(world), payload)

    def test_restore_reproduces_progressive_entropy(self) -> None:
        source_world, payload = _build(
            25, options_for(difficulty_model="progressive_entropy")
        )
        multiworld = setup_multiworld(BbEeWorld, steps=(), seed=26, options=options_for())
        multiworld.re_gen_passthrough = {data.GAME: payload}
        call_all(multiworld, "generate_early")
        world = multiworld.worlds[1]

        self.assertEqual(world.starting_actor, source_world.starting_actor)
        self.assertEqual(
            world.options.difficulty_model.current_key, "progressive_entropy"
        )
        self.assertEqual(slot_data.build_slot_data(world), payload)

    def test_restore_rejects_a_version_mismatch(self) -> None:
        _, payload = _build(1, options_for())
        broken = copy.deepcopy(payload)
        broken["world_version"] = "0.0.1"
        multiworld = setup_multiworld(BbEeWorld, steps=(), seed=1, options=options_for())
        world = multiworld.worlds[1]
        with self.assertRaises(slot_data.SlotDataError):
            slot_data.restore_slot_data(world, broken)


if __name__ == "__main__":
    unittest.main()
