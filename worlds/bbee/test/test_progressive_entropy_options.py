"""Static validation of the configurable Progressive Entropy ladder (#108)."""

from __future__ import annotations

import unittest
from collections import Counter

from test.general import setup_multiworld

from worlds.bbee import data, items, slot_data
from worlds.bbee.options import ProgressiveEntropyStep, StartingMinimumEntropy
from worlds.bbee.world import BbEeWorld

from .bases import options_for


def _world(seed: int, **overrides):
    return setup_multiworld(
        BbEeWorld,
        steps=("generate_early",),
        seed=seed,
        options=options_for(**overrides),
    ).worlds[1]


def _copies(seed: int, **overrides) -> int:
    return items.heat_regulator_settings(_world(seed, **overrides))[2]


def _pool(seed: int, **overrides) -> Counter[str]:
    multiworld = setup_multiworld(
        BbEeWorld,
        steps=("generate_early", "create_regions", "create_items", "set_rules"),
        seed=seed,
        options=options_for(**overrides),
    )
    return Counter(item.name for item in multiworld.itempool)


class OptionSurfaceTest(unittest.TestCase):
    def test_starting_minimum_is_a_0_to_100_range_defaulting_to_100(self) -> None:
        self.assertEqual(StartingMinimumEntropy.range_start, 0)
        self.assertEqual(StartingMinimumEntropy.range_end, 100)
        self.assertEqual(StartingMinimumEntropy.default, 100)
        self.assertEqual(StartingMinimumEntropy(0).value, 0)
        self.assertEqual(StartingMinimumEntropy(100).value, 100)

    def test_step_is_a_10_or_5_choice_defaulting_to_10(self) -> None:
        self.assertEqual(ProgressiveEntropyStep.default, 10)
        self.assertEqual(ProgressiveEntropyStep(10).current_key, "10")
        self.assertEqual(ProgressiveEntropyStep(5).current_key, "5")
        self.assertEqual(set(ProgressiveEntropyStep.options.values()), {5, 10})

    def test_the_regulator_definition_can_hold_the_maximum_count(self) -> None:
        self.assertEqual(data.HEAT_REGULATOR_ITEM.max_copies, 20)
        self.assertEqual(data.HEAT_REGULATOR_ITEM.category, "progression")


class SettingsMatrixTest(unittest.TestCase):
    CASES = (
        # model, starting, step, effective starting, effective step, copies
        ("progressive_entropy", 100, 10, 100, 10, 10),
        ("progressive_entropy", 100, 5, 100, 5, 20),
        ("progressive_entropy", 50, 10, 50, 10, 5),
        ("progressive_entropy", 50, 5, 50, 5, 10),
        ("progressive_entropy", 95, 10, 95, 10, 10),
        ("progressive_entropy", 0, 10, 0, 10, 0),
        ("progressive_entropy", 0, 5, 0, 5, 0),
        # normal ignores the options, publishes 100/10, and places no copies (#170)
        ("normal", 50, 5, 100, 10, 0),
        ("normal", 0, 10, 100, 10, 0),
    )

    def test_effective_settings_and_count(self) -> None:
        for model, starting, step, eff_start, eff_step, copies in self.CASES:
            with self.subTest(model=model, starting=starting, step=step):
                world = _world(1, difficulty_model=model,
                               starting_minimum_entropy=starting,
                               progressive_entropy_step=step)
                self.assertEqual(
                    items.heat_regulator_settings(world),
                    (eff_start, eff_step, copies),
                )


class PoolCountTest(unittest.TestCase):
    def test_pool_contains_the_derived_copy_count(self) -> None:
        cases = (
            ("progressive_entropy", 100, 10, 10),
            ("progressive_entropy", 100, 5, 20),
            ("progressive_entropy", 50, 10, 5),
            ("progressive_entropy", 50, 5, 10),
            ("progressive_entropy", 0, 10, 0),
            ("normal", 50, 5, 0),
        )
        for model, starting, step, expected in cases:
            with self.subTest(model=model, starting=starting, step=step):
                counts = _pool(
                    2,
                    difficulty_model=model,
                    starting_minimum_entropy=starting,
                    progressive_entropy_step=step,
                )
                self.assertEqual(
                    counts[data.HEAT_REGULATOR_ITEM.name], expected
                )


class SlotDataTest(unittest.TestCase):
    def test_effective_settings_and_count_are_published(self) -> None:
        world = _world(
            3,
            difficulty_model="progressive_entropy",
            starting_minimum_entropy=50,
            progressive_entropy_step=5,
        )
        payload = slot_data.build_slot_data(world)
        options = payload["options"]
        self.assertEqual(options["starting_minimum_entropy"], 50)
        self.assertEqual(options["progressive_entropy_step"], 5)
        self.assertEqual(options["progressive_entropy_items"], 10)
        slot_data.validate_slot_data(payload)

    def test_normal_publishes_the_effective_defaults(self) -> None:
        world = _world(
            3,
            difficulty_model="normal",
            starting_minimum_entropy=50,
            progressive_entropy_step=5,
        )
        options = slot_data.build_slot_data(world)["options"]
        self.assertEqual(options["starting_minimum_entropy"], 100)
        self.assertEqual(options["progressive_entropy_step"], 10)
        self.assertEqual(options["progressive_entropy_items"], 0)

    def test_validation_accepts_the_legacy_normal_payload(self) -> None:
        # A pre-#170 normal seed published 10 items; it still validates on 4.0.0.
        payload = slot_data.build_slot_data(_world(3, difficulty_model="normal"))
        payload["options"]["progressive_entropy_items"] = 10
        slot_data.validate_slot_data(payload)

    def test_validation_rejects_an_unknown_normal_count(self) -> None:
        payload = slot_data.build_slot_data(_world(3, difficulty_model="normal"))
        payload["options"]["progressive_entropy_items"] = 4
        with self.assertRaises(slot_data.SlotDataError):
            slot_data.validate_slot_data(payload)

    def test_validation_rejects_out_of_range_start(self) -> None:
        payload = slot_data.build_slot_data(_world(4))
        payload["options"]["starting_minimum_entropy"] = 101
        with self.assertRaises(slot_data.SlotDataError):
            slot_data.validate_slot_data(payload)

    def test_validation_rejects_an_unknown_step(self) -> None:
        payload = slot_data.build_slot_data(_world(4))
        payload["options"]["progressive_entropy_step"] = 7
        with self.assertRaises(slot_data.SlotDataError):
            slot_data.validate_slot_data(payload)

    def test_validation_rejects_a_mismatched_count(self) -> None:
        payload = slot_data.build_slot_data(
            _world(
                4,
                difficulty_model="progressive_entropy",
                starting_minimum_entropy=50,
            )
        )
        payload["options"]["progressive_entropy_items"] = 4
        with self.assertRaises(slot_data.SlotDataError):
            slot_data.validate_slot_data(payload)


if __name__ == "__main__":
    unittest.main()
