"""Difficulty model option and the V1 ``normal`` availability contract (issue #57).

The original #57 acceptance was written for the `native_heat`/`forced_max` models.
Issue #87 revised the V1 scope: the only shipped model is `normal` (Normal, Advanced
and Extreme available from the start), `native_heat` is retired and `forced_max`
moves to V1.1 (mod side: issue #108).  These tests pin the revised scope: one option
value, its `slot_data` publication, no difficulty items, and zones 5/6 reachable
without a run/clear proxy.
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
    """The option exposes exactly one V1 value and defaults to it."""

    def test_normal_is_the_only_choice(self) -> None:
        self.assertEqual(
            dict(DifficultyModel.options), {"normal": DifficultyModel.option_normal}
        )
        self.assertEqual(
            dict(DifficultyModel.name_lookup), {DifficultyModel.option_normal: "normal"}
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

    def test_random_can_only_resolve_to_normal(self) -> None:
        # AP's Choice treats "random" as "pick from name_lookup"; with one value it
        # is still `normal`, so a YAML `random` cannot select a retired model.
        self.assertEqual(DifficultyModel.from_text("random").current_key, "normal")

    def test_retired_and_reserved_values_are_rejected(self) -> None:
        # `native_heat` is retired (#87) and `forced_max` is V1.1 (#108).
        for value in ("native_heat", "forced_max"):
            with self.subTest(value=value):
                self.assertNotIn(value, DifficultyModel.options)
                self.assertNotIn(value, DifficultyModel.name_lookup.values())
                with self.assertRaises(KeyError):
                    DifficultyModel.from_text(value)
                with self.assertRaises(KeyError):
                    DifficultyModel.from_any(value)

    def test_retired_numeric_values_are_rejected(self) -> None:
        # A stale YAML could carry the numeric value of a removed choice instead of
        # its name; only `option_normal` is a valid int.
        for value in (0, 2, 3):
            with self.subTest(value=value):
                self.assertNotIn(value, DifficultyModel.name_lookup)
                with self.assertRaises(KeyError):
                    DifficultyModel.from_any(value)


class DifficultySlotDataTest(unittest.TestCase):
    """`slot_data` publishes `normal` and the world's validator accepts it."""

    def test_default_payload_publishes_normal_and_validates(self) -> None:
        world, payload = _build_slot_data(1, options_for())
        self.assertEqual(payload["options"]["difficulty_model"], "normal")
        self.assertIn(payload["options"]["difficulty_model"], slot_data.DIFFICULTY_MODEL_KEYS)
        # The world's own validator must accept the payload it builds.
        slot_data.validate_slot_data(payload)
        # The wire path publishes the same payload the tests inspect.
        self.assertEqual(dict(world.fill_slot_data()), payload)

    def test_difficulty_keys_are_normal_only(self) -> None:
        self.assertEqual(slot_data.DIFFICULTY_MODEL_KEYS, frozenset({"normal"}))

    def test_validator_rejects_retired_and_reserved_models(self) -> None:
        _, payload = _build_slot_data(2, options_for())
        for value in ("native_heat", "forced_max"):
            with self.subTest(value=value):
                broken = copy.deepcopy(payload)
                broken["options"]["difficulty_model"] = value
                with self.assertRaises(slot_data.SlotDataError):
                    slot_data.validate_slot_data(broken)

    def test_restore_path_round_trips_normal(self) -> None:
        # Universal Tracker restores from slot_data; `normal` must survive the trip.
        world, payload = _build_slot_data(3, options_for())
        slot_data.restore_slot_data(world, payload)
        self.assertEqual(world.options.difficulty_model.current_key, "normal")


class NoDifficultyItemsTest(unittest.TestCase):
    """V1 ships no difficulty/heat item; the V1.1 ladder is not in the pool."""

    FORBIDDEN_FRAGMENTS = ("heat", "regulator", "difficulty")
    V11_REGULATOR_ID = 6207001

    def test_no_item_definition_mentions_a_difficulty_gate(self) -> None:
        offenders = [
            f"{definition.name} ({definition.key})"
            for definition in data.ITEM_DEFS
            if any(
                fragment in f"{definition.name} {definition.key}".lower()
                for fragment in self.FORBIDDEN_FRAGMENTS
            )
        ]
        self.assertEqual(offenders, [], "V1 must not ship a difficulty/heat item")
        # The frozen V1 pool is unchanged by the difficulty model (no extra slot).
        self.assertEqual(len(data.ITEM_DEFS), 239)

    def test_the_v11_regulator_id_is_free(self) -> None:
        # 6207001 is reserved for the optional V1.1 Heat Regulator ladder
        # (discovery 20 §5); V1 must neither use nor "retire" it.
        self.assertNotIn(self.V11_REGULATOR_ID, {item.item_id for item in data.ITEM_DEFS})
        self.assertNotIn(self.V11_REGULATOR_ID, data.RETIRED_ITEM_IDS)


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
