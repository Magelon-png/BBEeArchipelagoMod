"""Item pool composition and the dynamic-N budget (issue #53)."""

from __future__ import annotations

from collections import Counter

from BaseClasses import ItemClassification

from worlds.bbee import data, items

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
    names.extend(item.name for _, item in sorted(data.ZONE_ACCESS_ITEM_BY_ZONE.items()))
    names.extend([data.MIND_UPGRADE_ITEM.name] * data.MIND_UPGRADE_ITEM.max_copies)
    names.extend(item.name for _, item in sorted(data.CRYSTAL_ITEM_BY_ID.items()))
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

        # The dynamic-N budget: T + F = 14N - 122 + E.
        self.assertEqual(
            trap_count + filler_count,
            14 * self.expected_n - 122 + _excluded_potential_lines(self.world),
        )

        self.assertEqual(
            sum(counts[item.name] for item in data.CHARACTER_ITEM_BY_ACTOR.values()),
            self.expected_n - 1,
        )
        self.assertEqual(
            sum(counts[item.name] for item in data.ZONE_ACCESS_ITEM_BY_ZONE.values()),
            5,
        )
        self.assertEqual(counts[data.MIND_UPGRADE_ITEM.name], 10)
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
    expected_locations = 360
    expected_remaining = 116

    def test_n17_default_split(self) -> None:
        counts = _counts(self.world)
        self.assertEqual(sum(counts[item.name] for item in data.TRAP_ITEMS), 58)
        self.assertEqual(sum(counts[item.name] for item in data.FILLER_ITEMS), 58)


class N15BudgetTest(BudgetTestMixin, BBeeN15TestBase):
    expected_n = 15
    expected_locations = 330
    expected_remaining = 110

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
    expected_locations = 300
    expected_remaining = 102

    def test_excluded_actors_remove_locations_items_and_lines(self) -> None:
        counts = _counts(self.world)
        for actor in data.DLC_ACTORS:
            self.assertNotIn(actor, self.world.entitled_actors)
            self.assertEqual(counts[data.CHARACTER_ITEM_BY_ACTOR[actor].name], 0)
            for potential in data.POTENTIAL_ITEMS_BY_ACTOR[actor]:
                self.assertEqual(counts[potential.name], 0)
        self.assertEqual(_excluded_potential_lines(self.world), 42)


class TrapPercentageBoundsTest(BBeeTestBase):
    options = options_for(trap_percentage=0)

    def test_zero_percent_is_all_filler(self) -> None:
        counts = _counts(self.world)
        self.assertEqual(sum(counts[item.name] for item in data.TRAP_ITEMS), 0)
        self.assertEqual(sum(counts[item.name] for item in data.FILLER_ITEMS), 116)


class FullTrapPercentageTest(BBeeTestBase):
    options = options_for(trap_percentage=100)

    def test_hundred_percent_is_all_traps(self) -> None:
        counts = _counts(self.world)
        self.assertEqual(sum(counts[item.name] for item in data.TRAP_ITEMS), 116)
        self.assertEqual(sum(counts[item.name] for item in data.FILLER_ITEMS), 0)
