"""Difficulty model option and the availability contract (issues #57, #87, #126).

The original #57 acceptance was written for the `native_heat`/`forced_max` models.
Issue #87 revised the V1 scope: `normal` (Normal, Advanced and Extreme available from
the start), `native_heat` retired and the heat lock moved to 2.1.0. Issue #126 adds the
2.1.0 `progressive_entropy` value: the same logic as `normal`, plus a mod-side runtime
setup owned by #108. These tests pin the two values, their `slot_data` publication, the
still-rejected historical names, no difficulty items, and zones 5/6 reachable without a
run/clear proxy.
"""

from __future__ import annotations

import copy
import unittest

from BaseClasses import CollectionState
from Options import Accessibility
from test.general import setup_multiworld

from worlds.bbee import data, rules, slot_data
from worlds.bbee.options import BBeeAccessibility, DifficultyModel
from worlds.bbee.world import BbEeWorld

from .bases import BBeeTestBase, options_for


def _state(world) -> CollectionState:
    return CollectionState(world.multiworld)


def _item(world, name: str):
    for item in world.multiworld.itempool:
        if item.name == name:
            return item
    raise AssertionError(f"item {name!r} not in pool")


def _collect(world, state: CollectionState, name: str) -> None:
    state.collect(_item(world, name), prevent_sweep=True)


def _collect_zone_access(world, state: CollectionState, *zones: int) -> None:
    name = data.PROGRESSIVE_ZONE_ACCESS_ITEM.name
    for zone in zones:
        needed = data.zone_access_copies(zone)
        have = state.count(name, world.player)
        for _ in range(needed - have):
            state.collect(world.create_item(name), prevent_sweep=True)


def _collect_crystals(world, state: CollectionState, count: int) -> None:
    collected = 0
    crystal_names = {item.name for item in data.CRYSTAL_ITEM_BY_ID.values()}
    for item in world.multiworld.itempool:
        if item.name in crystal_names and not state.has(item.name, world.player):
            state.collect(item, prevent_sweep=True)
            collected += 1
            if collected >= count:
                return
    raise AssertionError(f"only found {collected} crystal items, needed {count}")


def _collect_mind_copies(world, state: CollectionState, count: int) -> None:
    for _ in range(count):
        _collect(world, state, data.MIND_UPGRADE_ITEM.name)


def _region_reachable(world, state: CollectionState, name: str) -> bool:
    return state.can_reach(world.multiworld.get_region(name, world.player))


def _build_slot_data(seed: int, options: dict[str, object]):
    multiworld = setup_multiworld(
        BbEeWorld, steps=("generate_early",), seed=seed, options=options
    )
    world = multiworld.worlds[1]
    return world, slot_data.build_slot_data(world)


class DifficultyModelOptionTest(unittest.TestCase):
    """The option exposes both shipped values and defaults to `normal`."""

    def test_both_models_are_choices(self) -> None:
        self.assertEqual(
            dict(DifficultyModel.options),
            {
                "normal": DifficultyModel.option_normal,
                "progressive_entropy": DifficultyModel.option_progressive_entropy,
            },
        )
        self.assertEqual(
            dict(DifficultyModel.name_lookup),
            {
                DifficultyModel.option_normal: "normal",
                DifficultyModel.option_progressive_entropy: "progressive_entropy",
            },
        )

    def test_default_is_normal(self) -> None:
        self.assertEqual(DifficultyModel.default, DifficultyModel.option_normal)
        self.assertEqual(
            DifficultyModel(DifficultyModel.default).current_key, "normal"
        )
        self.assertEqual(DifficultyModel.from_text("normal").current_key, "normal")
        self.assertEqual(
            DifficultyModel.from_any(DifficultyModel.option_normal).current_key, "normal"
        )

    def test_progressive_entropy_resolves(self) -> None:
        self.assertEqual(
            DifficultyModel.from_text("progressive_entropy").current_key,
            "progressive_entropy",
        )
        self.assertEqual(
            DifficultyModel.from_any(
                DifficultyModel.option_progressive_entropy
            ).current_key,
            "progressive_entropy",
        )

    def test_random_resolves_to_a_shipped_model(self) -> None:
        # AP's Choice treats "random" as "pick from name_lookup"; it can only
        # produce one of the two shipped values.
        self.assertIn(
            DifficultyModel.from_text("random").current_key,
            {"normal", "progressive_entropy"},
        )

    def test_retired_and_historical_values_are_rejected(self) -> None:
        # `native_heat` is retired (#87) and `forced_max` never shipped.
        for value in ("native_heat", "forced_max"):
            with self.subTest(value=value):
                self.assertNotIn(value, DifficultyModel.options)
                self.assertNotIn(value, DifficultyModel.name_lookup.values())
                with self.assertRaises(KeyError):
                    DifficultyModel.from_text(value)
                with self.assertRaises(KeyError):
                    DifficultyModel.from_any(value)

    def test_retired_numeric_values_are_rejected(self) -> None:
        # A stale YAML could carry an old numeric slot instead of a name. 0
        # (`native_heat`) and 3 are not values; 1 is `normal`, 2 is the new value.
        for value in (0, 3):
            with self.subTest(value=value):
                self.assertNotIn(value, DifficultyModel.name_lookup)
                with self.assertRaises(KeyError):
                    DifficultyModel.from_any(value)


class DifficultySlotDataTest(unittest.TestCase):
    """`slot_data` publishes both values and the world's validator accepts them."""

    def test_default_payload_publishes_normal_and_validates(self) -> None:
        world, payload = _build_slot_data(1, options_for())
        self.assertEqual(payload["options"]["difficulty_model"], "normal")
        self.assertIn(payload["options"]["difficulty_model"], slot_data.DIFFICULTY_MODEL_KEYS)
        # The world's own validator must accept the payload it builds.
        slot_data.validate_slot_data(payload)
        # The wire path publishes the same payload the tests inspect.
        self.assertEqual(dict(world.fill_slot_data()), payload)

    def test_progressive_entropy_payload_publishes_and_validates(self) -> None:
        world, payload = _build_slot_data(
            2, options_for(difficulty_model="progressive_entropy")
        )
        self.assertEqual(
            payload["options"]["difficulty_model"], "progressive_entropy"
        )
        slot_data.validate_slot_data(payload)
        self.assertEqual(dict(world.fill_slot_data()), payload)

    def test_difficulty_keys_are_both_shipped_models(self) -> None:
        self.assertEqual(
            slot_data.DIFFICULTY_MODEL_KEYS,
            frozenset({"normal", "progressive_entropy"}),
        )

    def test_validator_rejects_retired_and_historical_models(self) -> None:
        _, payload = _build_slot_data(2, options_for())
        for value in ("native_heat", "forced_max"):
            with self.subTest(value=value):
                broken = copy.deepcopy(payload)
                broken["options"]["difficulty_model"] = value
                with self.assertRaises(slot_data.SlotDataError):
                    slot_data.validate_slot_data(broken)

    def test_restore_path_round_trips_both_models(self) -> None:
        # Universal Tracker restores from slot_data; both values must survive the trip.
        for value in ("normal", "progressive_entropy"):
            with self.subTest(value=value):
                world, payload = _build_slot_data(
                    3, options_for(difficulty_model=value)
                )
                slot_data.restore_slot_data(world, payload)
                self.assertEqual(world.options.difficulty_model.current_key, value)


class ProgressiveEntropyReductionItemTest(unittest.TestCase):
    """One 10-copy Progressive entropy reduction item (2.2.0; progression since 2.3.0)."""

    REGULATOR_ID = 6207001
    REGULATOR_KEY = "bbee_item_heat_regulator"
    FORBIDDEN_FRAGMENTS = ("heat", "regulator", "difficulty")

    def test_exactly_one_progressive_entropy_reduction_definition(self) -> None:
        definitions = [
            definition
            for definition in data.ITEM_DEFS
            if self.REGULATOR_KEY in definition.key
        ]
        self.assertEqual(len(definitions), 1)
        regulator = definitions[0]
        self.assertEqual(regulator.item_id, self.REGULATOR_ID)
        self.assertEqual(regulator.name, "Progressive entropy reduction")
        self.assertEqual(regulator.max_copies, 20)
        self.assertEqual(regulator.category, "progression")

    def test_no_other_heat_or_difficulty_item(self) -> None:
        offenders = [
            f"{definition.name} ({definition.key})"
            for definition in data.ITEM_DEFS
            if definition.key != self.REGULATOR_KEY
            and any(
                fragment in f"{definition.name} {definition.key}".lower()
                for fragment in self.FORBIDDEN_FRAGMENTS
            )
        ]
        self.assertEqual(offenders, [], "only the Progressive entropy reduction item may mention heat/difficulty")

    def test_regulator_id_is_not_retired(self) -> None:
        self.assertNotIn(self.REGULATOR_ID, data.RETIRED_ITEM_IDS)
        self.assertEqual(data.HEAT_REGULATOR_ITEM.item_id, self.REGULATOR_ID)

    def test_catalog_has_243_definitions(self) -> None:
        self.assertEqual(len(data.ITEM_DEFS), 243)


class ModeUnlockItemsTest(unittest.TestCase):
    """#108 mode ladder items: append-only progression, one copy each."""

    def test_advanced_mode_definition(self) -> None:
        definition = data.ADVANCED_MODE_ITEM
        self.assertEqual(definition.item_id, 6207002)
        self.assertEqual(definition.key, "bbee_item_advanced_mode")
        self.assertEqual(definition.name, "Advanced Mode")
        self.assertEqual(definition.category, "progression")
        self.assertEqual(definition.max_copies, 1)

    def test_normal_mode_definition(self) -> None:
        definition = data.NORMAL_MODE_ITEM
        self.assertEqual(definition.item_id, 6207003)
        self.assertEqual(definition.key, "bbee_item_normal_mode")
        self.assertEqual(definition.name, "Normal Mode")
        self.assertEqual(definition.category, "progression")
        self.assertEqual(definition.max_copies, 1)

    def test_extreme_mode_definition(self) -> None:
        definition = data.EXTREME_MODE_ITEM
        self.assertEqual(definition.item_id, 6207004)
        self.assertEqual(definition.key, "bbee_item_extreme_mode")
        self.assertEqual(definition.name, "Extreme Mode")
        self.assertEqual(definition.category, "progression")
        self.assertEqual(definition.max_copies, 1)

    def test_ids_are_not_retired(self) -> None:
        self.assertNotIn(6207002, data.RETIRED_ITEM_IDS)
        self.assertNotIn(6207003, data.RETIRED_ITEM_IDS)
        self.assertNotIn(6207004, data.RETIRED_ITEM_IDS)


class V1DifficultyDefaultsTest(unittest.TestCase):
    def test_accessibility_defaults_to_full(self) -> None:
        # Owner decision (2026-11-29): the default accessibility is `full`, so every
        # check in a seed is guaranteed reachable. `minimal` stays available for
        # short, goal-focused seeds.
        self.assertEqual(BBeeAccessibility.default, Accessibility.option_full)
        self.assertEqual(BBeeAccessibility(BBeeAccessibility.default).current_key, "full")


class NormalModelReachabilityTest(BBeeTestBase):
    """Zones 5/6 need their access items and counts, not a run or a clear.

    Under the revised scope the old "`forced_max` makes zones 5/6 reachable without a
    run/clear" acceptance is satisfied by the `normal` model itself: `can_use_advanced`
    and `can_use_extreme` are always true, so no milestone event stands between the
    Zone Access items and the shared zone-5/6 bosses.
    """

    def test_zones_five_and_six_need_no_run_or_clear(self) -> None:
        state = _state(self.world)
        starting = self.world.starting_actor

        # Nothing is reachable from a fresh state, and no milestone is collected.
        self.assertFalse(_region_reachable(self.world, state, data.region_zone_name(starting, 6)))
        self.assertFalse(state.has(data.POST_FIRST_RUN_EVENT, self.world.player))
        self.assertFalse(state.has(data.POST_CLEAR_EVENT, self.world.player))

        # Zones 2..5 access + the 5-per-zone crystal/mind budget up to zone 4.
        _collect_zone_access(self.world, state, 2, 3, 4, 5)
        _collect_crystals(self.world, state, 20)
        _collect_mind_copies(self.world, state, 4)
        self.assertTrue(_region_reachable(self.world, state, data.region_zone_name(starting, 5)))
        self.assertTrue(_region_reachable(self.world, state, "Susanoo"))
        self.assertFalse(_region_reachable(self.world, state, data.region_zone_name(starting, 6)))
        self.assertFalse(_region_reachable(self.world, state, "Extreme Bosses"))

        # Zone 6 only adds its own Zone Access item: no Extreme unlock item, no clear.
        _collect_zone_access(self.world, state, 6)
        self.assertTrue(_region_reachable(self.world, state, data.region_zone_name(starting, 6)))
        self.assertTrue(_region_reachable(self.world, state, "Extreme Bosses"))

    def test_zone_five_and_six_rules_ignore_the_milestone_events(self) -> None:
        # `prevent_sweep` keeps the milestone event items out of the state, so the
        # entrance rules are evaluated with no run or clear proxy available at all.
        state = _state(self.world)
        for _ in range(data.PROGRESSIVE_ZONE_ACCESS_ITEM.max_copies):
            state.collect(
                self.world.create_item(data.PROGRESSIVE_ZONE_ACCESS_ITEM.name),
                prevent_sweep=True,
            )
        crystal_names = {item.name for item in data.CRYSTAL_ITEM_BY_ID.values()}
        crystals = 0
        mind_copies = 0
        for item in self.world.multiworld.itempool:
            if crystals < 20 and item.name in crystal_names:
                state.collect(item, prevent_sweep=True)
                crystals += 1
            elif mind_copies < 4 and item.name == data.MIND_UPGRADE_ITEM.name:
                state.collect(item, prevent_sweep=True)
                mind_copies += 1
        self.assertEqual((crystals, mind_copies), (20, 4))

        self.assertFalse(state.has(data.POST_FIRST_RUN_EVENT, self.world.player))
        self.assertFalse(state.has(data.POST_CLEAR_EVENT, self.world.player))
        self.assertTrue(rules.zone_entry_rule(self.world, 5)(state))
        self.assertTrue(rules.zone_entry_rule(self.world, 6)(state))


if __name__ == "__main__":
    unittest.main()
