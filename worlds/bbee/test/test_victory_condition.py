"""Configurable victory conditions and qualified-clear options (#149).

The world only models the *base* condition (distinct/specific/total); a run's
difficulty and Entropy are invisible to the generator, so the mod owns those two
filters. These tests pin the option surface, the entitlement guards, the
completion rule and the ``slot_data`` contract. The default stays exactly the
2.3.0 goal: three distinct characters, any difficulty, Entropy 0.
"""

from __future__ import annotations

import copy
import unittest

from BaseClasses import CollectionState
from Options import OptionError
from test.general import setup_multiworld

from worlds.bbee import data, slot_data
from worlds.bbee.options import (
    GoalClearCount,
    GoalCharacterCount,
    GoalMinimumDifficulty,
    GoalMinimumHeat,
    GoalSpecificCharacter,
    VictoryCondition,
)
from worlds.bbee.world import BbEeWorld

from .bases import options_for

ALL_DLC = set(data.DLC_TAGS)


def _multiworld(seed: int, options: dict[str, object]):
    return setup_multiworld(BbEeWorld, seed=seed, options=options)


def _world(seed: int, options: dict[str, object]):
    return _multiworld(seed, options).worlds[1]


def _world_early(seed: int, options: dict[str, object]):
    multiworld = setup_multiworld(
        BbEeWorld, steps=("generate_early",), seed=seed, options=options
    )
    return multiworld.worlds[1]


def _state(world) -> CollectionState:
    return CollectionState(world.multiworld)


def _collect(world, state: CollectionState, name: str, count: int = 1) -> None:
    have = state.count(name, world.player)
    for _ in range(max(0, count - have)):
        state.collect(world.create_item(name), prevent_sweep=True)


def _prepare_zone_four(world, state: CollectionState) -> None:
    """Enough pacing to reach every entitled actor's zone 4 clear check."""

    _collect(world, state, data.PROGRESSIVE_ZONE_ACCESS_ITEM.name, 4)
    crystals = [item.name for item in data.CRYSTAL_ITEM_BY_ID.values()]
    for name in crystals[:15]:
        _collect(world, state, name)
    _collect(world, state, data.MIND_UPGRADE_ITEM.name, 3)


def _collect_actor(world, state: CollectionState, actor: int) -> None:
    _collect(world, state, data.CHARACTER_ITEM_BY_ACTOR[actor].name)


def _beaten(world, state: CollectionState) -> bool:
    return world.multiworld.has_beaten_game(state, world.player)


class VictoryConditionOptionTest(unittest.TestCase):
    """The option values and their defaults."""

    def test_conditions_and_keys(self) -> None:
        self.assertEqual(
            dict(VictoryCondition.options),
            {
                "distinct_characters": 0,
                "specific_character": 1,
                "total_clears": 2,
            },
        )
        self.assertEqual(VictoryCondition.default, 0)
        self.assertEqual(VictoryCondition(VictoryCondition.default).current_key, "distinct_characters")

    def test_defaults_match_the_historical_goal(self) -> None:
        self.assertEqual(GoalCharacterCount.default, 3)
        self.assertEqual(GoalClearCount.default, 3)
        self.assertEqual(GoalMinimumDifficulty(GoalMinimumDifficulty.default).current_key, "any")
        self.assertEqual(GoalMinimumHeat.default, 0)
        self.assertEqual(GoalSpecificCharacter(GoalSpecificCharacter.default).value, 0)
        self.assertEqual(GoalSpecificCharacter.from_text("random").value, 0)

    def test_difficulty_choices_are_ordered_tiers(self) -> None:
        self.assertEqual(
            dict(GoalMinimumDifficulty.options),
            {"any": 0, "normal": 1, "advanced": 2, "extreme": 3},
        )

    def test_ranges_are_enforced(self) -> None:
        self.assertEqual(GoalCharacterCount.range_start, 1)
        self.assertEqual(GoalCharacterCount.range_end, 17)
        self.assertEqual(GoalClearCount.range_start, 1)
        self.assertEqual(GoalClearCount.range_end, 99)
        self.assertEqual(GoalMinimumHeat.range_start, 0)
        self.assertEqual(GoalMinimumHeat.range_end, 100)


class DistinctCharactersGoalTest(unittest.TestCase):
    def test_default_is_three_distinct(self) -> None:
        world = _world(1, options_for())
        self.assertEqual(world.options.victory_condition.current_key, "distinct_characters")
        self.assertEqual(world.goal_actor, 0)

        state = _state(world)
        _prepare_zone_four(world, state)
        _collect_actor(world, state, world.starting_actor)
        self.assertFalse(_beaten(world, state), "one clear is not the default goal")

        others = [a for a in world.entitled_actors if a != world.starting_actor]
        _collect_actor(world, state, others[0])
        self.assertFalse(_beaten(world, state), "two clears are not the default goal")

        _collect_actor(world, state, others[1])
        self.assertTrue(_beaten(world, state), "three distinct clears must win")

    def test_one_and_the_entitled_count(self) -> None:
        for count in (1, len(data.ACTORS)):
            with self.subTest(count=count):
                world = _world(2, options_for(goal_character_count=count))
                state = _state(world)
                _prepare_zone_four(world, state)

                # The starting character is always entitled and already has its
                # character item, so its clear is the first one.
                if count == 1:
                    self.assertTrue(_beaten(world, state))
                    continue

                others = [
                    actor
                    for actor in world.entitled_actors
                    if actor != world.starting_actor
                ]
                for actor in others[: count - 2]:
                    _collect_actor(world, state, actor)
                self.assertFalse(_beaten(world, state))
                _collect_actor(world, state, others[count - 2])
                self.assertTrue(_beaten(world, state))

    def test_count_above_entitled_is_rejected(self) -> None:
        cases = (
            # N=15: two DLC packs, 16 is inside the Range but above the roster.
            (options_for(dlc_owned={"Hazama", "Bullet"}, goal_character_count=16), 16, 15),
            # N=13: no DLC packs.
            (options_for(dlc_owned=set(), goal_character_count=14), 14, 13),
            # N=15: collab disabled, 16 is above the roster.
            (
                options_for(
                    include_collab_characters=False, goal_character_count=16
                ),
                16,
                15,
            ),
        )
        for options, requested, entitled in cases:
            with self.subTest(requested=requested, entitled=entitled):
                with self.assertRaises(OptionError) as context:
                    _world_early(1, options)
                message = str(context.exception)
                self.assertIn("goal_character_count", message)
                self.assertIn(str(requested), message)
                self.assertIn(str(entitled), message)

    def test_count_above_the_range_is_rejected(self) -> None:
        with self.assertRaises(Exception):
            GoalCharacterCount.from_any(18)


class SpecificCharacterGoalTest(unittest.TestCase):
    def test_base_actor_goal_needs_only_that_clear(self) -> None:
        world = _world(
            3,
            options_for(
                starting_character="ragna",
                victory_condition="specific_character",
                goal_specific_character="mai",
            ),
        )
        self.assertEqual(world.goal_actor, 103501)

        state = _state(world)
        _prepare_zone_four(world, state)
        other = next(
            actor for actor in world.entitled_actors if actor != 103501
        )
        _collect_actor(world, state, other)
        self.assertFalse(_beaten(world, state), "only the goal character counts")
        _collect_actor(world, state, 103501)
        self.assertTrue(_beaten(world, state))

    def test_dlc_actor_requires_its_pack(self) -> None:
        # Naoto is a DLC actor; the pack is not listed here.
        options = options_for(
            dlc_owned=ALL_DLC - {"Naoto"},
            victory_condition="specific_character",
            goal_specific_character="naoto",
        )
        with self.assertRaises(OptionError) as context:
            _world_early(1, options)
        message = str(context.exception)
        self.assertIn("goal_specific_character", message)
        self.assertIn("Naoto", message)
        self.assertIn("dlc_owned", message)

    def test_collab_actor_requires_collab(self) -> None:
        options = options_for(
            include_collab_characters=False,
            victory_condition="specific_character",
            goal_specific_character="icey",
        )
        with self.assertRaises(OptionError) as context:
            _world_early(1, options)
        message = str(context.exception)
        self.assertIn("goal_specific_character", message)
        self.assertIn("include_collab_characters", message)

    def test_random_draws_an_entitled_actor_and_is_published(self) -> None:
        world = _world(
            4,
            options_for(
                dlc_owned={"Hazama", "Bullet"},
                victory_condition="specific_character",
                goal_specific_character="random",
            ),
        )
        self.assertIn(world.goal_actor, world.entitled_actors)

        payload = slot_data.build_slot_data(world)
        self.assertEqual(payload["options"]["victory_condition"], "specific_character")
        self.assertEqual(
            payload["options"]["goal_specific_character"], world.goal_actor
        )
        self.assertIn(
            payload["options"]["goal_specific_character"], world.entitled_actors
        )
        slot_data.validate_slot_data(payload)

    def test_entitled_dlc_and_collab_actors_generate(self) -> None:
        for name, actor in (("rachel", 100401), ("prisoner", 103801)):
            with self.subTest(actor=name):
                world = _world(
                    5,
                    options_for(
                        victory_condition="specific_character",
                        goal_specific_character=name,
                    ),
                )
                self.assertEqual(world.goal_actor, actor)


class TotalClearsGoalTest(unittest.TestCase):
    def test_base_rule_counts_clear_locations(self) -> None:
        for count in (1, 3, 99):
            with self.subTest(count=count):
                world = _world(6, options_for(victory_condition="total_clears", goal_clear_count=count))
                expected = min(count, len(world.clear_locations))
                # The world cannot see repeat runs, so the base rule caps at the
                # number of clear locations; the mod counts the repeats.
                self.assertLessEqual(expected, len(world.clear_locations))

                state = _state(world)
                _prepare_zone_four(world, state)
                others = [
                    actor
                    for actor in world.entitled_actors
                    if actor != world.starting_actor
                ]
                for actor in others[: max(0, expected - 2)]:
                    _collect_actor(world, state, actor)
                if expected > 1:
                    self.assertFalse(_beaten(world, state))
                if expected > 1:
                    _collect_actor(world, state, others[expected - 2])
                self.assertTrue(_beaten(world, state))

    def test_default_clear_count_is_three(self) -> None:
        world = _world(7, options_for(victory_condition="total_clears"))
        self.assertEqual(world.options.goal_clear_count.value, 3)

    def test_clear_count_above_the_range_is_rejected(self) -> None:
        with self.assertRaises(Exception):
            GoalClearCount.from_any(100)


class GoalReachabilityTest(unittest.TestCase):
    def test_every_condition_is_beatable_after_generation(self) -> None:
        cases = (
            options_for(),
            options_for(victory_condition="distinct_characters", goal_character_count=13),
            options_for(
                victory_condition="specific_character",
                goal_specific_character="random",
            ),
            options_for(
                victory_condition="specific_character",
                goal_specific_character="mai",
                goal_minimum_difficulty="extreme",
                goal_minimum_heat=80,
            ),
            options_for(victory_condition="total_clears", goal_clear_count=99),
        )
        for options in cases:
            with self.subTest(condition=options["victory_condition"]):
                world = _world(12, options)
                state = world.multiworld.get_all_state()
                self.assertTrue(
                    world.multiworld.has_beaten_game(state, world.player),
                    "the world's base completion rule must be reachable with every "
                    "item collected",
                )


class GoalSlotDataContractTest(unittest.TestCase):
    FIELDS = (
        "victory_condition",
        "goal_character_count",
        "goal_specific_character",
        "goal_clear_count",
        "goal_minimum_difficulty",
        "goal_minimum_heat",
    )

    def test_default_payload_publishes_the_historical_goal(self) -> None:
        world = _world_early(8, options_for())
        payload = slot_data.build_slot_data(world)
        for field in self.FIELDS:
            self.assertIn(field, payload["options"])
        self.assertEqual(payload["options"]["victory_condition"], "distinct_characters")
        self.assertEqual(payload["options"]["goal_character_count"], 3)
        self.assertEqual(payload["options"]["goal_specific_character"], 0)
        self.assertEqual(payload["options"]["goal_clear_count"], 3)
        self.assertEqual(payload["options"]["goal_minimum_difficulty"], "any")
        self.assertEqual(payload["options"]["goal_minimum_heat"], 0)
        slot_data.validate_slot_data(payload)

    def test_validator_rejects_out_of_contract_values(self) -> None:
        world = _world_early(9, options_for())
        payload = slot_data.build_slot_data(world)

        broken_values = (
            ("victory_condition", "race"),
            ("goal_minimum_difficulty", "nightmare"),
            ("goal_character_count", 0),
            ("goal_character_count", 18),
            ("goal_clear_count", 0),
            ("goal_clear_count", 100),
            ("goal_minimum_heat", -1),
            ("goal_minimum_heat", 101),
            ("goal_specific_character", 100401),
        )
        for field, value in broken_values:
            with self.subTest(field=field, value=value):
                broken = copy.deepcopy(payload)
                broken["options"][field] = value
                with self.assertRaises(slot_data.SlotDataError):
                    slot_data.validate_slot_data(broken)

    def test_validator_rejects_an_unentitled_goal_character(self) -> None:
        world = _world_early(
            10,
            options_for(
                dlc_owned=ALL_DLC - {"Naoto"},
                victory_condition="specific_character",
                goal_specific_character="mai",
            ),
        )
        payload = slot_data.build_slot_data(world)
        payload["options"]["goal_specific_character"] = 103101  # Naoto
        with self.assertRaises(slot_data.SlotDataError):
            slot_data.validate_slot_data(payload)

    def test_restore_round_trips_every_field(self) -> None:
        cases = (
            options_for(),
            options_for(
                victory_condition="specific_character",
                goal_specific_character="mai",
                goal_minimum_difficulty="advanced",
                goal_minimum_heat=50,
            ),
            options_for(victory_condition="total_clears", goal_clear_count=5),
        )
        for options in cases:
            with self.subTest(condition=options["victory_condition"]):
                source = _world_early(11, options)
                payload = slot_data.build_slot_data(source)
                restored = _world_early(11, options_for())
                slot_data.restore_slot_data(restored, payload)

                self.assertEqual(
                    restored.options.victory_condition.current_key,
                    payload["options"]["victory_condition"],
                )
                self.assertEqual(
                    restored.options.goal_character_count.value,
                    payload["options"]["goal_character_count"],
                )
                self.assertEqual(
                    restored.options.goal_clear_count.value,
                    payload["options"]["goal_clear_count"],
                )
                self.assertEqual(
                    restored.options.goal_minimum_difficulty.current_key,
                    payload["options"]["goal_minimum_difficulty"],
                )
                self.assertEqual(
                    restored.options.goal_minimum_heat.value,
                    payload["options"]["goal_minimum_heat"],
                )
                self.assertEqual(
                    restored.goal_actor,
                    payload["options"]["goal_specific_character"],
                )

                # The restored world must rebuild the same completion rule and
                # the same payload shape.
                self.assertEqual(
                    dict(restored.fill_slot_data()), payload
                )


if __name__ == "__main__":
    unittest.main()
