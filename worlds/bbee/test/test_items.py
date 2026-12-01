"""Item pool composition and the dynamic-N budget (issue #53)."""

from __future__ import annotations

import unittest
from collections import Counter

from BaseClasses import ItemClassification
from test.general import setup_multiworld

from worlds.bbee import data, items
from worlds.bbee.world import BbEeWorld

from .bases import BBeeN13TestBase, BBeeN15TestBase, BBeeTestBase, options_for


def _pool(world) -> list:
    return list(world.multiworld.itempool)


def _counts(world) -> Counter[str]:
    return Counter(item.name for item in _pool(world))


def _logic_item_names(world) -> list[str]:
    names: list[str] = []
    for actor in world.entitled_actors:
        if actor != world.starting_actor:
            names.append(data.CHARACTER_ITEM_BY_ACTOR[actor].name)
        names.extend(item.name for item in data.POTENTIAL_ITEMS_BY_ACTOR[actor])
    names.extend(
        [data.PROGRESSIVE_ZONE_ACCESS_ITEM.name]
        * data.PROGRESSIVE_ZONE_ACCESS_ITEM.max_copies
    )
    names.extend([data.MIND_UPGRADE_ITEM.name] * data.MIND_UPGRADE_ITEM.max_copies)
    names.extend(item.name for _, item in sorted(data.CRYSTAL_ITEM_BY_ID.items()))
    names.extend(
        [data.HEAT_REGULATOR_ITEM.name] * items.heat_regulator_settings(world)[2]
    )
    return names


def _excluded_potential_lines(world) -> int:
    return 171 - sum(
        len(data.POTENTIAL_ITEMS_BY_ACTOR[actor]) for actor in world.entitled_actors
    )


class BudgetTestMixin:
    expected_n: int
    expected_locations: int
    expected_remaining: int

    def test_counts_and_budget(self) -> None:
        self.assertEqual(len(self.world.entitled_actors), self.expected_n)
        locations = [
            location
            for location in self.multiworld.get_locations(self.player)
            if location.address is not None
        ]
        self.assertEqual(len(locations), self.expected_locations)
        self.assertEqual(len(_pool(self.world)), self.expected_locations)

        counts = _counts(self.world)
        trap_count = sum(counts[item.name] for item in data.TRAP_ITEMS)
        filler_count = sum(counts[item.name] for item in data.FILLER_ITEMS)
        self.assertEqual(trap_count + filler_count, self.expected_remaining)

        # The dynamic-N budget: T + F = 14N - 126 + E.
        self.assertEqual(
            trap_count + filler_count,
            14 * self.expected_n - 136 + _excluded_potential_lines(self.world),
        )

        self.assertEqual(
            sum(counts[item.name] for item in data.CHARACTER_ITEM_BY_ACTOR.values()),
            self.expected_n - 1,
        )
        self.assertEqual(
            counts[data.PROGRESSIVE_ZONE_ACCESS_ITEM.name],
            data.PROGRESSIVE_ZONE_ACCESS_ITEM.max_copies,
        )
        self.assertEqual(counts[data.MIND_UPGRADE_ITEM.name], 10)
        self.assertEqual(counts[data.HEAT_REGULATOR_ITEM.name], 10)
        self.assertEqual(
            sum(counts[item.name] for item in data.CRYSTAL_ITEM_BY_ID.values()), 42
        )
        self.assertEqual(
            sum(
                counts[item.name]
                for actor in self.world.entitled_actors
                for item in data.POTENTIAL_ITEMS_BY_ACTOR[actor]
            ),
            sum(len(data.POTENTIAL_ITEMS_BY_ACTOR[a]) for a in self.world.entitled_actors),
        )

        self.assertEqual(
            sorted(_logic_item_names(self.world)),
            sorted(
                name
                for name in counts.elements()
                if name not in {item.name for item in data.TRAP_ITEMS}
                and name not in {item.name for item in data.FILLER_ITEMS}
            ),
        )

    def test_trap_and_filler_splits(self) -> None:
        counts = _counts(self.world)
        trap_total = sum(counts[item.name] for item in data.TRAP_ITEMS)
        filler_total = sum(counts[item.name] for item in data.FILLER_ITEMS)
        trap_expected = items._split(
            trap_total, tuple(item.max_copies for item in data.TRAP_ITEMS)
        )
        filler_expected = items._split(
            filler_total, tuple(item.max_copies for item in data.FILLER_ITEMS)
        )
        self.assertEqual(
            [counts[item.name] for item in data.TRAP_ITEMS], trap_expected
        )
        self.assertEqual(
            [counts[item.name] for item in data.FILLER_ITEMS], filler_expected
        )

    def test_starting_actor_item_is_absent_but_its_lines_are_present(self) -> None:
        counts = _counts(self.world)
        starting_item = data.CHARACTER_ITEM_BY_ACTOR[self.world.starting_actor].name
        self.assertEqual(counts[starting_item], 0)
        for potential in data.POTENTIAL_ITEMS_BY_ACTOR[self.world.starting_actor]:
            self.assertEqual(counts[potential.name], 1)

    def test_every_pool_name_is_a_catalog_definition(self) -> None:
        for item in _pool(self.world):
            self.assertIn(item.name, data.ITEM_NAME_TO_ID)
            self.assertEqual(item.code, data.ITEM_NAME_TO_ID[item.name])

    def test_classifications(self) -> None:
        for item in _pool(self.world):
            definition = data.ITEM_BY_NAME[item.name]
            if item.name in items.CHARACTER_NAMES or item.name in items.ZONE_ACCESS_NAMES:
                self.assertIs(item.classification, ItemClassification.progression, item.name)
            elif item.name in items.MIND_GATE_NAMES:
                self.assertTrue(
                    item.classification & ItemClassification.progression, item.name
                )
                self.assertTrue(item.classification & ItemClassification.useful, item.name)
            elif item.name in items.HEAT_REGULATOR_NAMES:
                self.assertIs(item.classification, ItemClassification.progression, item.name)
            elif item.name in items.MODE_UNLOCK_NAMES:
                self.assertIs(item.classification, ItemClassification.progression, item.name)
            elif item.name in items.POTENTIAL_NAMES:
                self.assertIs(item.classification, ItemClassification.useful, item.name)
            elif item.name in items.TRAP_NAMES:
                self.assertIs(item.classification, ItemClassification.trap, item.name)
            elif item.name in items.FILLER_NAMES:
                self.assertIs(item.classification, ItemClassification.filler, item.name)
            else:  # pragma: no cover - the pool is exhaustive
                self.fail(f"unclassified item {definition.name}")

    def test_filler_name_is_repeatable(self) -> None:
        self.assertIn(self.world.get_filler_item_name(), items.FILLER_NAMES)


class N17BudgetTest(BudgetTestMixin, BBeeTestBase):
    expected_n = 17
    expected_locations = 356
    expected_remaining = 102

    def test_n17_default_split(self) -> None:
        counts = _counts(self.world)
        self.assertEqual(sum(counts[item.name] for item in data.TRAP_ITEMS), 51)
        self.assertEqual(sum(counts[item.name] for item in data.FILLER_ITEMS), 51)


class N15BudgetTest(BudgetTestMixin, BBeeN15TestBase):
    expected_n = 15
    expected_locations = 326
    expected_remaining = 96

    def test_excluded_actors_remove_locations_items_and_lines(self) -> None:
        counts = _counts(self.world)
        for actor in (100401, 103101):
            self.assertNotIn(actor, self.world.entitled_actors)
            self.assertEqual(counts[data.CHARACTER_ITEM_BY_ACTOR[actor].name], 0)
            for potential in data.POTENTIAL_ITEMS_BY_ACTOR[actor]:
                self.assertEqual(counts[potential.name], 0)
        self.assertEqual(_excluded_potential_lines(self.world), 22)


class N13BudgetTest(BudgetTestMixin, BBeeN13TestBase):
    expected_n = 13
    expected_locations = 296
    expected_remaining = 88

    def test_excluded_actors_remove_locations_items_and_lines(self) -> None:
        counts = _counts(self.world)
        for actor in data.DLC_ACTORS:
            self.assertNotIn(actor, self.world.entitled_actors)
            self.assertEqual(counts[data.CHARACTER_ITEM_BY_ACTOR[actor].name], 0)
            for potential in data.POTENTIAL_ITEMS_BY_ACTOR[actor]:
                self.assertEqual(counts[potential.name], 0)
        self.assertEqual(_excluded_potential_lines(self.world), 42)


class DifficultyUnlocksItemTest(BBeeTestBase):
    """#108 mode ladder: the unlock items exist only when the option is on."""

    options = options_for(difficulty_model="progressive_entropy", difficulty_unlocks=True)

    def test_unlock_items_are_progression_and_in_the_pool(self) -> None:
        for definition in (data.ADVANCED_MODE_ITEM, data.NORMAL_MODE_ITEM):
            copies = [item for item in _pool(self.world) if item.name == definition.name]
            self.assertEqual(len(copies), definition.max_copies, definition.name)
            for item in copies:
                self.assertIs(item.classification, ItemClassification.progression)
                self.assertEqual(item.code, data.ITEM_NAME_TO_ID[item.name])

    def test_start_extreme_does_not_pool_extreme_mode(self) -> None:
        self.assertEqual(_counts(self.world)[data.EXTREME_MODE_ITEM.name], 0)

    def test_pool_length_still_matches_the_locations(self) -> None:
        locations = [
            location
            for location in self.multiworld.get_locations(self.player)
            if location.address is not None
        ]
        self.assertEqual(len(_pool(self.world)), len(locations))


class StartNormalUnlocksItemTest(BBeeTestBase):
    options = options_for(
        difficulty_model="progressive_entropy",
        difficulty_unlocks=True,
        difficulty_unlock_start="normal",
    )

    def test_normal_is_starting_and_advanced_extreme_are_items(self) -> None:
        counts = _counts(self.world)
        self.assertEqual(counts[data.NORMAL_MODE_ITEM.name], 0)
        self.assertEqual(counts[data.ADVANCED_MODE_ITEM.name], 1)
        self.assertEqual(counts[data.EXTREME_MODE_ITEM.name], 1)


class StartAdvancedUnlocksItemTest(BBeeTestBase):
    options = options_for(
        difficulty_model="progressive_entropy",
        difficulty_unlocks=True,
        difficulty_unlock_start="advanced",
    )

    def test_advanced_is_starting_and_normal_extreme_are_items(self) -> None:
        counts = _counts(self.world)
        self.assertEqual(counts[data.ADVANCED_MODE_ITEM.name], 0)
        self.assertEqual(counts[data.NORMAL_MODE_ITEM.name], 1)
        self.assertEqual(counts[data.EXTREME_MODE_ITEM.name], 1)


class ModeUnlockDisabledPoolTest(BBeeTestBase):
    def test_unlock_items_are_absent_by_default(self) -> None:
        counts = _counts(self.world)
        self.assertEqual(counts[data.ADVANCED_MODE_ITEM.name], 0)
        self.assertEqual(counts[data.NORMAL_MODE_ITEM.name], 0)
        self.assertEqual(counts[data.EXTREME_MODE_ITEM.name], 0)


class ProgressiveZoneAccessItemTest(BBeeTestBase):
    def test_one_item_with_five_copies(self) -> None:
        definition = data.PROGRESSIVE_ZONE_ACCESS_ITEM
        self.assertEqual(definition.name, "Progressive Zone Access")
        self.assertEqual(definition.key, "bbee_item_progressive_zone_access")
        self.assertEqual(definition.category, "progression")
        self.assertEqual(definition.max_copies, len(data.ZONES) - 1)

    def test_all_copies_are_progression_items_in_the_pool(self) -> None:
        copies = [
            item
            for item in _pool(self.world)
            if item.name == data.PROGRESSIVE_ZONE_ACCESS_ITEM.name
        ]
        self.assertEqual(len(copies), len(data.ZONES) - 1)
        for item in copies:
            self.assertIs(item.classification, ItemClassification.progression)
            self.assertEqual(item.code, data.ITEM_NAME_TO_ID[item.name])

    def test_only_the_first_copy_is_an_early_item(self) -> None:
        early = self.world.multiworld.early_items[self.player]
        self.assertEqual(
            early.get(data.PROGRESSIVE_ZONE_ACCESS_ITEM.name), 1
        )


class HeatRegulatorSettingsTest(unittest.TestCase):
    """The effective starting minimum, step and derived copy count."""

    def _settings(self, **overrides):
        multiworld = setup_multiworld(
            BbEeWorld,
            steps=("generate_early",),
            seed=1,
            options=options_for(**overrides),
        )
        return items.heat_regulator_settings(multiworld.worlds[1])

    def test_defaults_are_100_by_10_and_ten_copies(self) -> None:
        self.assertEqual(self._settings(difficulty_model="progressive_entropy"), (100, 10, 10))

    def test_fifty_by_ten_is_five_copies(self) -> None:
        self.assertEqual(
            self._settings(
                difficulty_model="progressive_entropy",
                starting_minimum_entropy=50,
                progressive_entropy_step=10,
            ),
            (50, 10, 5),
        )

    def test_fifty_by_five_is_ten_copies(self) -> None:
        self.assertEqual(
            self._settings(
                difficulty_model="progressive_entropy",
                starting_minimum_entropy=50,
                progressive_entropy_step=5,
            ),
            (50, 5, 10),
        )

    def test_non_multiple_start_rounds_up(self) -> None:
        self.assertEqual(
            self._settings(
                difficulty_model="progressive_entropy",
                starting_minimum_entropy=95,
                progressive_entropy_step=10,
            )[2],
            10,
        )

    def test_zero_start_places_no_copies(self) -> None:
        self.assertEqual(
            self._settings(
                difficulty_model="progressive_entropy",
                starting_minimum_entropy=0,
            )[2],
            0,
        )

    def test_normal_ignores_the_settings(self) -> None:
        self.assertEqual(
            self._settings(
                difficulty_model="normal",
                starting_minimum_entropy=50,
                progressive_entropy_step=5,
            ),
            (100, 10, 10),
        )


class HeatRegulatorPoolTest(BBeeTestBase):
    options = options_for(
        difficulty_model="progressive_entropy",
        starting_minimum_entropy=50,
        progressive_entropy_step=10,
    )

    def test_five_copies_and_balanced_pool(self) -> None:
        counts = _counts(self.world)
        self.assertEqual(counts[data.HEAT_REGULATOR_ITEM.name], 5)
        locations = [
            location
            for location in self.multiworld.get_locations(self.player)
            if location.address is not None
        ]
        self.assertEqual(len(_pool(self.world)), len(locations))


class ZeroStartHeatRegulatorPoolTest(BBeeTestBase):
    options = options_for(
        difficulty_model="progressive_entropy",
        starting_minimum_entropy=0,
    )

    def test_no_copies_are_placed(self) -> None:
        self.assertEqual(_counts(self.world)[data.HEAT_REGULATOR_ITEM.name], 0)


class TrapPercentageBoundsTest(BBeeTestBase):
    options = options_for(trap_percentage=0)

    def test_zero_percent_is_all_filler(self) -> None:
        counts = _counts(self.world)
        self.assertEqual(sum(counts[item.name] for item in data.TRAP_ITEMS), 0)
        self.assertEqual(sum(counts[item.name] for item in data.FILLER_ITEMS), 102)


class FullTrapPercentageTest(BBeeTestBase):
    options = options_for(trap_percentage=100)

    def test_hundred_percent_is_all_traps(self) -> None:
        counts = _counts(self.world)
        self.assertEqual(sum(counts[item.name] for item in data.TRAP_ITEMS), 102)
        self.assertEqual(sum(counts[item.name] for item in data.FILLER_ITEMS), 0)
