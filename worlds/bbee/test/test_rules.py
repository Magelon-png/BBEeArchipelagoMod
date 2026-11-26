"""Region graph and access rules (issue #52)."""

from __future__ import annotations

import unittest

from BaseClasses import CollectionState

from worlds.bbee import data, rules

from .bases import BBeeTestBase, options_for


def _state(world) -> CollectionState:
    return CollectionState(world.multiworld)


def _item(world, name: str):
    for item in world.multiworld.itempool:
        if item.name == name:
            return item
    raise AssertionError(f"item {name!r} not in pool")


def _collect(world, state: CollectionState, name: str) -> None:
    state.collect(_item(world, name))


def _collect_zone_access(world, state: CollectionState, *zones: int) -> None:
    for zone in zones:
        _collect(world, state, data.ZONE_ACCESS_ITEM_BY_ZONE[zone].name)


def _collect_event(world, state: CollectionState, name: str) -> None:
    state.collect(world.event_locations[name].item)


def _reachable_names(world, state: CollectionState) -> set[str]:
    return {
        location.name
        for location in world.multiworld.get_reachable_locations(state, world.player)
        if location.address is not None
    }


def _region_reachable(world, state: CollectionState, name: str) -> bool:
    return state.can_reach(world.multiworld.get_region(name, world.player))


class ForcedMaxRulesTest(BBeeTestBase):
    def test_character_gate(self) -> None:
        state = _state(self.world)
        starting = data.region_zone_name(self.world.starting_actor, 1)
        self.assertTrue(_region_reachable(self.world, state, starting))
        other = next(
            actor for actor in self.world.entitled_actors if actor != self.world.starting_actor
        )
        self.assertFalse(
            _region_reachable(self.world, state, data.region_zone_name(other, 1))
        )

    def test_zone_chain_needs_each_access_item(self) -> None:
        state = _state(self.world)
        starting = self.world.starting_actor
        self.assertFalse(
            _region_reachable(self.world, state, data.region_zone_name(starting, 2))
        )
        _collect_zone_access(self.world, state, 2)
        self.assertTrue(
            _region_reachable(self.world, state, data.region_zone_name(starting, 2))
        )
        self.assertFalse(
            _region_reachable(self.world, state, data.region_zone_name(starting, 3))
        )
        _collect_zone_access(self.world, state, 3, 4)
        self.assertTrue(
            _region_reachable(self.world, state, data.region_zone_name(starting, 4))
        )
        self.assertIn(
            data.CLEAR_LOCATION[starting].name,
            _reachable_names(self.world, state),
        )

    def test_forced_max_opens_advanced_and_extreme(self) -> None:
        state = _state(self.world)
        _collect_zone_access(self.world, state, 2, 3, 4, 5, 6)
        self.assertTrue(
            _region_reachable(self.world, state, data.region_zone_name(self.world.starting_actor, 5))
        )
        self.assertTrue(
            _region_reachable(self.world, state, data.region_zone_name(self.world.starting_actor, 6))
        )
        self.assertTrue(
            _region_reachable(self.world, state, "Susanoo")
        )
        self.assertTrue(
            _region_reachable(self.world, state, "Extreme Bosses")
        )

    def test_zone_five_and_six_still_need_their_access_items(self) -> None:
        state = _state(self.world)
        _collect_zone_access(self.world, state, 2, 3, 4)
        self.assertFalse(
            _region_reachable(self.world, state, data.region_zone_name(self.world.starting_actor, 5))
        )
        self.assertFalse(
            _region_reachable(self.world, state, data.region_zone_name(self.world.starting_actor, 6))
        )
        self.assertFalse(_region_reachable(self.world, state, "Susanoo"))
        self.assertFalse(_region_reachable(self.world, state, "Extreme Bosses"))

    def test_three_distinct_clears_are_the_goal(self) -> None:
        state = _state(self.world)
        actors = [
            self.world.starting_actor,
            *[a for a in self.world.entitled_actors if a != self.world.starting_actor][:2],
        ]
        self.assertFalse(self.world.multiworld.has_beaten_game(state))
        _collect_zone_access(self.world, state, 2, 3, 4)
        # Starting character + one more: only two clears.
        _collect(self.world, state, data.CHARACTER_ITEM_BY_ACTOR[actors[1]].name)
        self.assertFalse(self.world.multiworld.has_beaten_game(state))
        # Third character: goal reachable.
        _collect(self.world, state, data.CHARACTER_ITEM_BY_ACTOR[actors[2]].name)
        self.assertTrue(self.world.multiworld.has_beaten_game(state))

    def test_mind_bands_need_progressive_copies_and_post_first_run(self) -> None:
        # Test the band-1 rule itself without a region sweep: the milestone event
        # is normally collected automatically once zone 1 is reachable.
        state = _state(self.world)
        rule = rules.mind_band_rule(self.world, 1)
        self.assertFalse(rule(state))
        state.collect(_item(self.world, data.MIND_UPGRADE_ITEM.name), prevent_sweep=True)
        self.assertFalse(rule(state))
        state.collect(
            self.world.event_locations[data.POST_FIRST_RUN_EVENT].item,
            prevent_sweep=True,
        )
        self.assertTrue(rule(state))

        state = _state(self.world)
        _collect(self.world, state, data.MIND_UPGRADE_ITEM.name)
        self.assertTrue(_region_reachable(self.world, state, "Mind Band 1"))
        self.assertFalse(_region_reachable(self.world, state, "Mind Band 2"))
        for _ in range(9):
            _collect(self.world, state, data.MIND_UPGRADE_ITEM.name)
        self.assertTrue(_region_reachable(self.world, state, "Mind Band 10"))

    def test_crystals_need_their_item_and_post_first_run(self) -> None:
        crystal_id = sorted(data.CRYSTAL_LOCATION)[0]
        state = _state(self.world)
        self.assertFalse(
            _region_reachable(self.world, state, data.region_crystal_name(crystal_id))
        )
        _collect_event(self.world, state, data.POST_FIRST_RUN_EVENT)
        self.assertFalse(
            _region_reachable(self.world, state, data.region_crystal_name(crystal_id))
        )
        _collect(self.world, state, data.CRYSTAL_ITEM_BY_ID[crystal_id].name)
        self.assertTrue(
            _region_reachable(self.world, state, data.region_crystal_name(crystal_id))
        )

    def test_tactics_need_post_clear(self) -> None:
        state = _state(self.world)
        self.assertFalse(_region_reachable(self.world, state, "Tactics"))
        _collect_event(self.world, state, data.POST_CLEAR_EVENT)
        self.assertTrue(_region_reachable(self.world, state, "Tactics"))

    def test_rules_do_not_reference_traps_or_filler(self) -> None:
        state = self.world.multiworld.get_all_state(False)
        before = _reachable_names(self.world, state)
        forbidden = {
            item.name
            for item in self.world.multiworld.itempool
            if item.name in {definition.name for definition in data.TRAP_ITEMS}
            or item.name in {definition.name for definition in data.FILLER_ITEMS}
        }
        for item in list(self.world.multiworld.itempool):
            if item.name in forbidden:
                state.remove(item)
        after = _reachable_names(self.world, state)
        self.assertEqual(before, after)


class NativeHeatRulesTest(BBeeTestBase):
    options = options_for(difficulty_model="native_heat")

    def test_advanced_and_extreme_milestone_rules(self) -> None:
        state = _state(self.world)
        self.assertFalse(rules.can_use_advanced(self.world, state))
        self.assertFalse(rules.can_use_extreme(self.world, state))
        _collect_event(self.world, state, data.POST_FIRST_RUN_EVENT)
        self.assertTrue(rules.can_use_advanced(self.world, state))
        self.assertFalse(rules.can_use_extreme(self.world, state))
        _collect_event(self.world, state, data.POST_CLEAR_EVENT)
        self.assertTrue(rules.can_use_extreme(self.world, state))


class ForcedMaxAlwaysAvailableTest(BBeeTestBase):
    def test_forced_max_rules_are_always_true(self) -> None:
        state = _state(self.world)
        self.assertTrue(rules.can_use_advanced(self.world, state))
        self.assertTrue(rules.can_use_extreme(self.world, state))


if __name__ == "__main__":
    unittest.main()
