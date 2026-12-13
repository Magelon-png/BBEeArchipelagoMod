"""Region graph and access rules (issue #52)."""

from __future__ import annotations

import inspect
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
    # No sweep: pool copies must only be collected when a test asks for them
    # (#140), never through a side effect of reaching a zone.
    state.collect(_item(world, name), prevent_sweep=True)


def _collect_zone_access(world, state: CollectionState, *zones: int) -> None:
    """Ensure the progressive zone chain reaches each requested zone.

    ``zones`` are zone numbers: reaching zone N needs ``N - 1`` copies of
    Progressive Zone Access (#140).
    """

    name = data.PROGRESSIVE_ZONE_ACCESS_ITEM.name
    for zone in zones:
        needed = data.zone_access_copies(zone)
        have = state.count(name, world.player)
        for _ in range(needed - have):
            state.collect(world.create_item(name), prevent_sweep=True)


def _collect_event(world, state: CollectionState, name: str) -> None:
    state.collect(world.event_locations[name].item, prevent_sweep=True)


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


def _reachable_names(world, state: CollectionState) -> set[str]:
    return {
        location.name
        for location in world.multiworld.get_reachable_locations(state, world.player)
        if location.address is not None
    }


def _region_reachable(world, state: CollectionState, name: str) -> bool:
    return state.can_reach(world.multiworld.get_region(name, world.player))


class ForcedMaxRulesTest(BBeeTestBase):
    def test_only_the_first_zone_copy_is_early(self) -> None:
        # #140 owner decision: one copy in early_items, the other four normal fill.
        early = self.world.multiworld.early_items[self.player]
        self.assertEqual(
            early.get(data.PROGRESSIVE_ZONE_ACCESS_ITEM.name),
            1,
            "exactly the first progressive copy must be placed early",
        )

    def test_character_gate(self) -> None:
        state = _state(self.world)
        starting = data.region_zone_name(self.world.starting_actor, 1)
        self.assertTrue(_region_reachable(self.world, state, starting))
        other = next(
            actor for actor in self.world.included_actors if actor != self.world.starting_actor
        )
        self.assertFalse(
            _region_reachable(self.world, state, data.region_zone_name(other, 1))
        )

    def test_zone_chain_needs_access_crystals_and_mind_per_zone(self) -> None:
        state = _state(self.world)
        starting = self.world.starting_actor
        self.assertFalse(
            _region_reachable(self.world, state, data.region_zone_name(starting, 2))
        )

        # One progressive copy alone is not enough: 5 crystals and 5 mind levels.
        _collect_zone_access(self.world, state, 2)
        self.assertFalse(
            _region_reachable(self.world, state, data.region_zone_name(starting, 2))
        )
        _collect_crystals(self.world, state, 5)
        _collect_mind_copies(self.world, state, 1)
        self.assertTrue(
            _region_reachable(self.world, state, data.region_zone_name(starting, 2))
        )

        # Zone 3: 10 crystals / 10 levels; zone 4: 15 / 15.
        _collect_zone_access(self.world, state, 3, 4)
        self.assertFalse(
            _region_reachable(self.world, state, data.region_zone_name(starting, 3))
        )
        _collect_crystals(self.world, state, 5)
        _collect_mind_copies(self.world, state, 1)
        self.assertTrue(
            _region_reachable(self.world, state, data.region_zone_name(starting, 3))
        )
        self.assertFalse(
            _region_reachable(self.world, state, data.region_zone_name(starting, 4))
        )
        _collect_crystals(self.world, state, 5)
        _collect_mind_copies(self.world, state, 1)
        self.assertTrue(
            _region_reachable(self.world, state, data.region_zone_name(starting, 4))
        )
        # The clear is gated one copy above zone 4: 3 copies are not enough.
        self.assertNotIn(
            data.CLEAR_LOCATION[starting].name,
            _reachable_names(self.world, state),
        )
        _collect_zone_access(self.world, state, 5)
        self.assertIn(
            data.CLEAR_LOCATION[starting].name,
            _reachable_names(self.world, state),
        )

    def test_normal_opens_advanced_and_extreme(self) -> None:
        state = _state(self.world)
        _collect_zone_access(self.world, state, 2, 3, 4, 5, 6)
        _collect_crystals(self.world, state, 20)
        _collect_mind_copies(self.world, state, 4)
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

    def test_zone_five_needs_its_access_item_and_counts(self) -> None:
        state = _state(self.world)
        _collect_zone_access(self.world, state, 2, 3, 4)
        _collect_crystals(self.world, state, 15)
        _collect_mind_copies(self.world, state, 3)
        self.assertTrue(
            _region_reachable(self.world, state, data.region_zone_name(self.world.starting_actor, 4))
        )
        self.assertFalse(
            _region_reachable(self.world, state, data.region_zone_name(self.world.starting_actor, 5))
        )
        self.assertFalse(
            _region_reachable(self.world, state, data.region_zone_name(self.world.starting_actor, 6))
        )
        self.assertFalse(_region_reachable(self.world, state, "Susanoo"))
        self.assertFalse(_region_reachable(self.world, state, "Extreme Bosses"))

        _collect_zone_access(self.world, state, 5)
        _collect_crystals(self.world, state, 5)
        _collect_mind_copies(self.world, state, 1)
        self.assertTrue(
            _region_reachable(self.world, state, data.region_zone_name(self.world.starting_actor, 5))
        )
        self.assertTrue(_region_reachable(self.world, state, "Susanoo"))
        self.assertFalse(
            _region_reachable(self.world, state, data.region_zone_name(self.world.starting_actor, 6))
        )

        _collect_zone_access(self.world, state, 6)
        self.assertTrue(
            _region_reachable(self.world, state, data.region_zone_name(self.world.starting_actor, 6))
        )
        self.assertTrue(_region_reachable(self.world, state, "Extreme Bosses"))

    def test_three_distinct_clears_are_the_goal(self) -> None:
        state = _state(self.world)
        actors = [
            self.world.starting_actor,
            *[a for a in self.world.included_actors if a != self.world.starting_actor][:2],
        ]
        self.assertFalse(self.world.multiworld.has_beaten_game(state))
        _collect_zone_access(self.world, state, 2, 3, 4)
        _collect_crystals(self.world, state, 15)
        _collect_mind_copies(self.world, state, 3)
        # Starting character + one more: only two clears.
        _collect(self.world, state, data.CHARACTER_ITEM_BY_ACTOR[actors[1]].name)
        self.assertFalse(self.world.multiworld.has_beaten_game(state))
        # Third character, but only 3 copies: the clear condition needs 4.
        _collect(self.world, state, data.CHARACTER_ITEM_BY_ACTOR[actors[2]].name)
        self.assertFalse(self.world.multiworld.has_beaten_game(state))
        _collect_zone_access(self.world, state, 5)
        self.assertTrue(self.world.multiworld.has_beaten_game(state))

    def test_mind_tiers_follow_the_zone_chain_not_copies(self) -> None:
        # Mind-level locations track the raw in-game level but are paced by the
        # zone chain: tier 1 opens with the first run, tier N needs N - 1
        # progressive copies. Progressive Mind Upgrade copies only cap effective
        # attrs/slots/effects, so they must not gate any tier.
        state = _state(self.world)
        rule = rules.mind_tier_rule(self.world, 1)
        self.assertFalse(rule(state))
        state.collect(
            self.world.event_locations[data.POST_FIRST_RUN_EVENT].item,
            prevent_sweep=True,
        )
        self.assertTrue(rule(state))
        self.assertFalse(
            state.has(data.MIND_UPGRADE_ITEM.name, self.world.player)
        )

        state = _state(self.world)
        _collect_event(self.world, state, data.POST_FIRST_RUN_EVENT)
        self.assertTrue(_region_reachable(self.world, state, "Mind Zone 1"))
        for tier in range(2, len(data.ZONES) + 1):
            self.assertFalse(
                _region_reachable(
                    self.world, state, data.region_mind_tier_name(tier)
                ),
                f"tier {tier} must wait for its progressive copy count",
            )

        # The chain opens one tier at a time.
        for tier in range(2, len(data.ZONES) + 1):
            _collect_zone_access(self.world, state, tier)
            self.assertTrue(
                _region_reachable(
                    self.world, state, data.region_mind_tier_name(tier)
                )
            )

    def test_one_copy_opens_exactly_one_tier(self) -> None:
        state = _state(self.world)
        _collect_event(self.world, state, data.POST_FIRST_RUN_EVENT)
        # One Progressive Zone Access copy unlocks zone 2 only; a later tier can
        # never skip the chain (#140).
        _collect_zone_access(self.world, state, 2)
        self.assertTrue(_region_reachable(self.world, state, "Mind Zone 2"))
        for tier in (3, 4, 5, 6):
            self.assertFalse(
                _region_reachable(
                    self.world, state, data.region_mind_tier_name(tier)
                ),
                f"one copy must not open tier {tier}",
            )

        _collect_zone_access(self.world, state, 3)
        self.assertTrue(_region_reachable(self.world, state, "Mind Zone 3"))
        self.assertFalse(_region_reachable(self.world, state, "Mind Zone 4"))
        _collect_zone_access(self.world, state, 4)
        self.assertTrue(_region_reachable(self.world, state, "Mind Zone 4"))
        self.assertFalse(_region_reachable(self.world, state, "Mind Zone 6"))

    def test_mind_tier_rule_has_no_can_reach(self) -> None:
        self.assertNotIn("can_reach", inspect.getsource(rules.mind_tier_rule))

    def test_crystal_bands_follow_zone_pacing_not_individual_items(self) -> None:
        # Pick crystals without a zone gate (zone 1 counts as free) so this test
        # keeps asserting the band rule; the zone gates have their own class below.
        def _ungated(band: int) -> int:
            return next(
                crystal_id
                for crystal_id, crystal_band in data.CRYSTAL_BAND_BY_ID.items()
                if crystal_band == band and data.CRYSTAL_RULE_ZONE.get(crystal_id, 1) <= 1
            )

        band_one = _ungated(1)
        band_two = _ungated(2)

        state = _state(self.world)
        self.assertFalse(
            _region_reachable(self.world, state, data.region_crystal_name(band_one))
        )
        _collect_event(self.world, state, data.POST_FIRST_RUN_EVENT)
        # Band 1 only needs the first-run milestone; its crystal item is not a gate.
        self.assertTrue(
            _region_reachable(self.world, state, data.region_crystal_name(band_one))
        )
        self.assertFalse(
            _region_reachable(self.world, state, data.region_crystal_name(band_two))
        )

        _collect_zone_access(self.world, state, 2)
        _collect_crystals(self.world, state, 5)
        _collect_mind_copies(self.world, state, 1)
        self.assertTrue(
            _region_reachable(self.world, state, data.region_crystal_name(band_two))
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


class CrystalZoneRuleTest(BBeeTestBase):
    """Issue #117: per-crystal zone gates beyond the band rule."""

    def test_rule_table_membership(self) -> None:
        expected = {
            # Group 1: the zone of the in-game unlock (zone 1 is free).
            3: 1,
            5: 1,
            28: 1,
            4: 2,
            6: 2,
            10: 2,
            16: 3,
            17: 3,
            20: 3,
            18: 4,
            21: 4,
            22: 4,
            25: 5,
            47: 5,
            51: 5,
            # Group 2: owner balance gate on the third progressive copy.
            2: 3,
            8: 3,
            13: 3,
            35: 3,
            36: 3,
            37: 3,
            38: 3,
            39: 3,
            40: 3,
            41: 3,
            42: 3,
        }
        self.assertEqual(data.CRYSTAL_RULE_ZONE, expected)
        # Concussive Strikes (15) is GetFromNpc: no derivable zone, band rule only.
        self.assertNotIn(15, data.CRYSTAL_RULE_ZONE)

    def test_gated_crystal_requires_its_zone_copy_count(self) -> None:
        # Crystal 2 (Blind Rage) is band 1 and group 2: zone 3 (2 copies).
        state = _state(self.world)
        _collect_event(self.world, state, data.POST_FIRST_RUN_EVENT)
        self.assertFalse(
            _region_reachable(self.world, state, data.region_crystal_name(2))
        )
        _collect_zone_access(self.world, state, 3)
        self.assertTrue(
            _region_reachable(self.world, state, data.region_crystal_name(2))
        )

    def test_zone_one_rule_is_free(self) -> None:
        # Crystal 3 (Violent Impact) records zone 1, which needs no access item.
        state = _state(self.world)
        _collect_event(self.world, state, data.POST_FIRST_RUN_EVENT)
        self.assertTrue(
            _region_reachable(self.world, state, data.region_crystal_name(3))
        )

    def test_band_one_crystal_can_require_one_copy(self) -> None:
        # #142: Crystal 4 (Giant Slayer) is band 1 but also needs zone 2, so it
        # needs one progressive copy on top of the first-run milestone.
        self.assertEqual(data.CRYSTAL_RULE_ZONE[4], 2)
        self.assertEqual(data.CRYSTAL_BAND_BY_ID[4], 1)
        state = _state(self.world)
        _collect_event(self.world, state, data.POST_FIRST_RUN_EVENT)
        self.assertFalse(
            _region_reachable(self.world, state, data.region_crystal_name(4)),
            "Giant Slayer must not open with Post First Run alone",
        )
        _collect_zone_access(self.world, state, 2)
        self.assertTrue(
            _region_reachable(self.world, state, data.region_crystal_name(4))
        )

    def test_zone_one_crystal_stays_free_of_the_copy_count(self) -> None:
        # Crystal 3 (Violent Impact) is recorded as zone 1: still no copy needed.
        state = _state(self.world)
        _collect_event(self.world, state, data.POST_FIRST_RUN_EVENT)
        self.assertTrue(
            _region_reachable(self.world, state, data.region_crystal_name(3))
        )


class NormalAlwaysAvailableTest(BBeeTestBase):
    def test_normal_rules_are_always_true(self) -> None:
        state = _state(self.world)
        self.assertTrue(rules.can_use_advanced(self.world, state))
        self.assertTrue(rules.can_use_extreme(self.world, state))


class ModeLadderRulesTest(BBeeTestBase):
    options = options_for(difficulty_model="progressive_entropy", difficulty_unlocks=True)

    def test_mode_availability_follows_the_items(self) -> None:
        state = _state(self.world)
        self.assertFalse(rules.can_use_normal(self.world, state))
        self.assertFalse(rules.can_use_advanced(self.world, state))
        self.assertTrue(rules.can_use_extreme(self.world, state))
        _collect(self.world, state, data.ADVANCED_MODE_ITEM.name)
        self.assertTrue(rules.can_use_advanced(self.world, state))

    def test_extreme_clear_needs_no_unlock_item(self) -> None:
        # Extreme is always available; five zone copies reach the zone-6 clear.
        state = _state(self.world)
        _collect_zone_access(self.world, state, 6)
        self.assertTrue(rules.clear_rule(self.world)(state))

    def test_susanoo_needs_advanced_or_the_zone_six_route(self) -> None:
        # Extreme-only seed: zone 5 is reachable (the maximal chain), but the
        # phase-5 Susanoo needs Advanced access. Zone 6 opens the Extreme phase-6
        # route instead.
        state = _state(self.world)
        starting = self.world.starting_actor
        _collect_zone_access(self.world, state, 2, 3, 4, 5)
        _collect_crystals(self.world, state, 20)
        _collect_mind_copies(self.world, state, 4)

        self.assertTrue(
            _region_reachable(
                self.world, state, data.region_zone_name(starting, 5)
            )
        )
        self.assertFalse(
            _region_reachable(self.world, state, "Susanoo"),
            "without the Advanced Mode item the phase-5 Susanoo is not available",
        )
        self.assertFalse(
            _region_reachable(
                self.world, state, data.region_zone_name(starting, 6)
            )
        )

        _collect_zone_access(self.world, state, 6)
        self.assertTrue(
            _region_reachable(
                self.world, state, data.region_zone_name(starting, 6)
            )
        )
        self.assertTrue(_region_reachable(self.world, state, "Susanoo"))

    def test_advanced_mode_opens_the_zone_five_susanoo_route(self) -> None:
        state = _state(self.world)
        starting = self.world.starting_actor
        _collect_zone_access(self.world, state, 2, 3, 4, 5)
        _collect_crystals(self.world, state, 20)
        _collect_mind_copies(self.world, state, 4)
        self.assertFalse(_region_reachable(self.world, state, "Susanoo"))

        _collect(self.world, state, data.ADVANCED_MODE_ITEM.name)
        self.assertTrue(
            _region_reachable(
                self.world, state, data.region_zone_name(starting, 5)
            )
        )
        self.assertTrue(_region_reachable(self.world, state, "Susanoo"))

    def test_normal_clear_needs_the_normal_item_and_four_copies(self) -> None:
        state = _state(self.world)
        clear = rules.clear_rule(self.world)
        self.assertFalse(clear(state))
        _collect_zone_access(self.world, state, 5)  # four copies
        self.assertFalse(clear(state), "the Normal Mode item is still missing")
        _collect(self.world, state, data.NORMAL_MODE_ITEM.name)
        self.assertTrue(clear(state))


if __name__ == "__main__":
    unittest.main()
