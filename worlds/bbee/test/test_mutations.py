"""Logic mutation tests for the region graph (issue #56, discovery 38 §8.3).

Each test removes exactly one item (or event) from an otherwise complete
collection state — for the repeated Progressive Mind Upgrade, a documented
number of copies — and asserts that the reachable location set changes by
exactly the locations whose access rule depends on that item.  A mutation that
flips an unrelated location means the graph is over- or under-constrained.

The expected name sets are derived from the same data maps and region objects
the world builds from (``data.region_zone_name``, ``data.CRYSTAL_BAND_BY_ID``,
``world.zone_regions``, ``world.crystal_regions``, ...), never from literal
location lists.

Discovery 38 §8.3 is the source of the mutation rows.  Several rows predate the
V1 rules (native heat, per-band mind gating, per-crystal item gates); where the
live rule differs, the test asserts the rule that actually ships and
``docs/reference/56-mutation-tests.md`` records the replacement.
"""

from __future__ import annotations

import unittest
from collections.abc import Iterable, Mapping

from BaseClasses import CollectionState, ItemClassification

from worlds.bbee import data, rules

from .bases import BBeeTestBase

# ``rules.crystal_band_rule`` reads: band 1 = Post First Run, bands 2..5 = the
# matching zone entry rule (one paced band per zone 2..5), bands 6..9 =
# Post Clear.  ``max(data.ZONES) - 1`` is the last zone with a crystal/mind
# requirement, so it is also the last zone-paced crystal band.
LAST_PACED_ZONE = max(data.ZONES) - 1
ZONE_PACED_CRYSTAL_BANDS: tuple[int, ...] = tuple(range(2, LAST_PACED_ZONE + 1))
POST_CLEAR_CRYSTAL_BANDS: tuple[int, ...] = tuple(
    range(LAST_PACED_ZONE + 1, data.CRYSTAL_BAND_COUNT + 1)
)


# ---------------------------------------------------------------------------
# Local helpers (kept independent from test_rules.py on purpose)
# ---------------------------------------------------------------------------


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
    """Ensure the progressive zone chain reaches each requested zone (#140)."""

    name = data.PROGRESSIVE_ZONE_ACCESS_ITEM.name
    for zone in zones:
        needed = data.zone_access_copies(zone)
        have = state.count(name, world.player)
        for _ in range(needed - have):
            state.collect(world.create_item(name))


def _collect_crystals(world, state: CollectionState, count: int) -> None:
    collected = 0
    crystal_names = {item.name for item in data.CRYSTAL_ITEM_BY_ID.values()}
    for item in world.multiworld.itempool:
        if item.name in crystal_names and not state.has(item.name, world.player):
            state.collect(item)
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


def _mutated_state(
    world,
    *,
    excluded_items: Iterable[str] = (),
    dropped_copies: Mapping[str, int] | None = None,
    keep_precollected: bool = True,
    blocked_events: Iterable[str] = (),
) -> CollectionState:
    """Reachability closure of the world with the mutation applied.

    A fresh state is built for every mutation because a ``CollectionState``
    keeps the milestone event items it collected during a sweep.  Removing an
    item from an already swept state would leave a stale ``Post Clear`` in the
    inventory and hide the real consequence of the mutation, so the mutation is
    "this item was never obtainable" instead of "subtract it afterwards".
    """

    state = _state(world)
    if not keep_precollected:
        for item in world.multiworld.precollected_items[world.player]:
            state.remove(item)

    excluded = set(excluded_items)
    dropped = dict(dropped_copies or {})
    for item in world.multiworld.itempool:
        if item.name in excluded:
            continue
        if dropped.get(item.name, 0) > 0:
            dropped[item.name] -= 1
            continue
        state.collect(item, prevent_sweep=True)

    blocked = {world.event_locations[name] for name in blocked_events}
    state.sweep_for_advancements(checked_locations=state.advancements | blocked)
    return state


def _region_locations(region) -> set[str]:
    return {location.name for location in region.locations if location.address is not None}


def _zone_locations(world, zones: Iterable[int], actors: Iterable[int] | None = None) -> set[str]:
    actors = world.included_actors if actors is None else actors
    names: set[str] = set()
    for actor in actors:
        for zone in zones:
            names |= _region_locations(world.zone_regions[(actor, zone)])
    return names


def _crystal_locations(world, bands: Iterable[int]) -> set[str]:
    bands = set(bands)
    names: set[str] = set()
    for crystal_id, band in data.CRYSTAL_BAND_BY_ID.items():
        if band in bands and crystal_id in world.crystal_regions:
            names |= _region_locations(world.crystal_regions[crystal_id])
    return names


def _mind_tier_locations(world, tiers: Iterable[int]) -> set[str]:
    """Mind-level locations in the given zone tiers (issue #136)."""

    tiers = set(tiers)
    return {
        data.MIND_LEVEL_LOCATION[level].name
        for level, tier in data.MIND_LEVEL_TIER.items()
        if tier in tiers
    }


def _zone_gated_crystal_locations(world, zone: int) -> set[str]:
    """Crystal locations whose per-crystal rule needs ``zone`` (issue #117)."""

    names: set[str] = set()
    for crystal_id, required_zone in data.CRYSTAL_RULE_ZONE.items():
        if required_zone == zone and crystal_id in world.crystal_regions:
            names |= _region_locations(world.crystal_regions[crystal_id])
    return names


def _shared_boss_locations(world) -> set[str]:
    return _region_locations(world.susanoo_region) | _region_locations(
        world.extreme_boss_region
    )


def _zone_chain_delta(world, copies: int) -> set[str]:
    """Locations lost when only ``copies`` progressive zone copies exist (#140).

    The zone-copy count is the contiguous chain, so a low count removes every
    later zone, mind tier, crystal band, per-crystal gate, shared-boss region and
    (below zone 4) Post Clear/Tactics with it.
    """

    lost: set[str] = set()
    for zone in data.ZONES:
        if zone > 1 and data.zone_access_copies(zone) > copies:
            lost |= _zone_locations(world, [zone])
    for tier in data.ZONES:
        if tier > 1 and data.zone_access_copies(tier) > copies:
            lost |= _mind_tier_locations(world, [tier])
    for band in range(2, LAST_PACED_ZONE + 1):
        if data.zone_access_copies(band) > copies:
            lost |= _crystal_locations(world, [band])
    for crystal_id, zone in data.CRYSTAL_RULE_ZONE.items():
        if (
            zone > 1
            and crystal_id in world.crystal_regions
            and data.zone_access_copies(zone) > copies
        ):
            lost |= _region_locations(world.crystal_regions[crystal_id])
    if data.zone_access_copies(5) > copies:
        lost |= _shared_boss_locations(world)
    elif data.zone_access_copies(6) > copies:
        lost |= _region_locations(world.extreme_boss_region)
    if data.CLEAR_ZONE_ACCESS_COPIES > copies:
        # The clear condition is one copy above zone 4 (#140); when zone 4
        # itself is locked the clear is already part of that zone's region set.
        lost |= {
            data.CLEAR_LOCATION[actor].name for actor in world.included_actors
        }
    if data.zone_access_copies(4) > copies:
        lost |= _crystal_locations(
            world, POST_CLEAR_CRYSTAL_BANDS
        ) | _tactics_locations(world)
    return lost


def _tactics_locations(world) -> set[str]:
    return _region_locations(world.tactics_region)


class _ExactDelta:
    """Assert that a mutation flips exactly the expected location set."""

    def assert_exact_delta(self, world, state, expected_lost: set[str], mutation: str) -> None:
        baseline = _reachable_names(world, _mutated_state(world))
        reachable = _reachable_names(world, state)
        expected = set(expected_lost)
        lost = baseline - reachable
        gained = reachable - baseline
        if gained or lost != expected:
            # ``self.fail`` keeps the mutated row at the start of the message;
            # unittest's set diff would put it after every name.
            self.fail(
                f"{mutation}: expected exactly {len(expected)} unreachable locations, "
                f"got {len(lost)}; "
                f"unexpected_lost={sorted(lost - expected)[:5]}, "
                f"missing_lost={sorted(expected - lost)[:5]}, "
                f"unexpected_gained={sorted(gained)[:5]}"
            )


class LogicMutationTest(_ExactDelta, BBeeTestBase):
    """Discovery 38 §8.3 executed against the V1 (normal) access rules."""

    def test_baseline_reaches_every_numbered_location(self) -> None:
        """Anchor: the unmutated all-state reaches all 356 locations at N=17.

        Without this anchor a broken baseline could make every delta assertion
        pass vacuously.
        """

        expected = {
            location.name
            for location in self.multiworld.get_locations(self.player)
            if location.address is not None
        }
        self.assertEqual(
            _reachable_names(self.world, _mutated_state(self.world)),
            expected,
            "the unmutated all-state must reach every numbered location",
        )
        self.assertEqual(
            len(expected),
            len(data.ZONE_LOCATION) + len(data.CLEAR_LOCATION) + len(data.MIND_LEVEL_LOCATION)
            + len(data.CRYSTAL_LOCATION) + len(data.TACTICS_LOCATION)
            + len(data.SHARED_BOSS_LOCATIONS)
            + sum(len(bosses) for bosses in data.ZONE_BOSS_LOCATIONS.values()),
        )

    def test_remove_zone_2_access(self) -> None:
        """Mutates the first progressive zone copy (#140, ``zone_entry_rule(2)``).

        §8.3 row: *Remove any one of Zone 2/3/4 Access -> no clear/zone 4; goal
        unreachable*.  With one progressive family, zero copies remove every
        zone from 2 up: the zone 4 clear, both shared-boss regions, mind tiers
        2-6 (levels 10..50, #136), crystal bands 2-5, every per-crystal zone gate
        and the post-clear bands plus Tactics, because Post Clear itself sits
        behind zone 4.
        """

        copies = 0
        state = _mutated_state(
            self.world,
            dropped_copies={
                data.PROGRESSIVE_ZONE_ACCESS_ITEM.name:
                    data.PROGRESSIVE_ZONE_ACCESS_ITEM.max_copies - copies
            },
        )
        mutation = (
            f"hold {copies} {data.PROGRESSIVE_ZONE_ACCESS_ITEM.name} copies"
        )
        self.assert_exact_delta(
            self.world, state, _zone_chain_delta(self.world, copies), mutation
        )
        self.assertFalse(
            self.multiworld.has_beaten_game(state),
            f"{mutation}: no clear/zone 4 may leave the 3-clear goal unreachable",
        )

    def test_remove_zone_3_access(self) -> None:
        """Mutates the second progressive zone copy (``zone_entry_rule(3)``).

        §8.3 row: *Remove Zone 3 Access only -> Zone 4/5/6 and the goal
        unreachable*.  Zone 2 stays open through copy 1; mind tier 2 and crystal
        band 2 stay reachable, while tiers 3-6, bands 3-5, the zone 4 clear and
        everything above it go with the missing copy.
        """

        copies = 1
        state = _mutated_state(
            self.world,
            dropped_copies={
                data.PROGRESSIVE_ZONE_ACCESS_ITEM.name:
                    data.PROGRESSIVE_ZONE_ACCESS_ITEM.max_copies - copies
            },
        )
        mutation = (
            f"hold {copies} {data.PROGRESSIVE_ZONE_ACCESS_ITEM.name} copies"
        )
        self.assert_exact_delta(
            self.world, state, _zone_chain_delta(self.world, copies), mutation
        )
        self.assertFalse(
            self.multiworld.has_beaten_game(state),
            f"{mutation}: zone 4 is the Normal final, so the goal must be unreachable",
        )

    def test_remove_zone_4_access(self) -> None:
        """Mutates the third progressive zone copy (``zone_entry_rule(4)``).

        §8.3 row: *Remove any one of Zone 2/3/4 Access -> no clear/zone 4; goal
        unreachable*.  Zone 5/6, Susanoo/Extreme Bosses, mind tiers 4-6 (levels
        26..50), crystal bands 4-5 and the post-clear bands go with zone 4
        because the chain is serial.
        """

        copies = 2
        state = _mutated_state(
            self.world,
            dropped_copies={
                data.PROGRESSIVE_ZONE_ACCESS_ITEM.name:
                    data.PROGRESSIVE_ZONE_ACCESS_ITEM.max_copies - copies
            },
        )
        mutation = (
            f"hold {copies} {data.PROGRESSIVE_ZONE_ACCESS_ITEM.name} copies"
        )
        self.assert_exact_delta(
            self.world, state, _zone_chain_delta(self.world, copies), mutation
        )
        self.assertFalse(
            self.multiworld.has_beaten_game(state),
            f"{mutation}: the clear lives in the zone 4 region, so the goal must be "
            "unreachable",
        )

    def test_remove_zone_5_access(self) -> None:
        """Mutates the fourth progressive zone copy (``zone_entry_rule(5)``).

        §8.3 row: *Remove Zone 5 Access -> Zone 5/6, Susanoo, Extreme bosses
        unreachable*.  The live graph also loses mind tiers 5-6 (levels 34..50)
        and crystal band 5; with the clear gated at four copies (#140) the
        three zone-4 clears and the goal are lost too, while Tactics and the
        post-clear crystal bands stay reachable because zone 4 and Post Clear
        are below the missing copy.
        """

        copies = 3
        state = _mutated_state(
            self.world,
            dropped_copies={
                data.PROGRESSIVE_ZONE_ACCESS_ITEM.name:
                    data.PROGRESSIVE_ZONE_ACCESS_ITEM.max_copies - copies
            },
        )
        mutation = (
            f"hold {copies} {data.PROGRESSIVE_ZONE_ACCESS_ITEM.name} copies"
        )
        self.assert_exact_delta(
            self.world, state, _zone_chain_delta(self.world, copies), mutation
        )
        self.assertFalse(
            self.multiworld.has_beaten_game(state),
            f"{mutation}: the clear condition needs four copies, so the goal must be "
            "unreachable",
        )

    def test_remove_zone_6_access(self) -> None:
        """Mutates the fifth progressive zone copy (``zone_entry_rule(6)``).

        Zone 6 and the Extreme Bosses region are the only consequences; Susanoo,
        the Normal clear and the goal stay reachable.
        """

        copies = 4
        state = _mutated_state(
            self.world,
            dropped_copies={
                data.PROGRESSIVE_ZONE_ACCESS_ITEM.name:
                    data.PROGRESSIVE_ZONE_ACCESS_ITEM.max_copies - copies
            },
        )
        mutation = (
            f"hold {copies} {data.PROGRESSIVE_ZONE_ACCESS_ITEM.name} copies"
        )
        self.assert_exact_delta(
            self.world, state, _zone_chain_delta(self.world, copies), mutation
        )
        self.assertTrue(
            self.multiworld.has_beaten_game(state),
            f"{mutation}: zone 6 is above the Normal clear and must not break the goal",
        )

    def test_remove_a_character_item(self) -> None:
        """Mutates ``data.CHARACTER_ITEM_BY_ACTOR[actor]`` (``rules.character_rule``).

        §8.3 row: *Remove a character item -> its 6 zones + 8 zone-boss checks +
        clear unreachable; other characters unaffected*.  The region set of the
        mutated actor is the expected delta, so the 6+8+1 split is not hardcoded.
        """

        actor = next(
            actor
            for actor in self.world.included_actors
            if actor != self.world.starting_actor
        )
        name = data.CHARACTER_ITEM_BY_ACTOR[actor].name
        row = f"data.CHARACTER_ITEM_BY_ACTOR[{actor}]"
        state = _mutated_state(self.world, excluded_items=[name])
        expected = _zone_locations(self.world, data.ZONES, actors=[actor])
        self.assert_exact_delta(self.world, state, expected, f"remove {row} ({name})")
        self.assertEqual(
            len(expected),
            len(data.ZONES)
            + 1
            + sum(
                len(bosses)
                for (boss_actor, _zone), bosses in data.ZONE_BOSS_LOCATIONS.items()
                if boss_actor == actor
            ),
            f"remove {row} ({name}): 6 zones + 8 zone-boss checks + 1 clear",
        )

        witness = next(
            candidate
            for candidate in self.world.included_actors
            if candidate not in (actor, self.world.starting_actor)
        )
        self.assertLessEqual(
            _zone_locations(self.world, data.ZONES, actors=[witness]),
            _reachable_names(self.world, state),
            f"remove {row} ({name}): another character must stay fully reachable",
        )
        self.assertTrue(
            self.multiworld.has_beaten_game(state),
            f"remove {row} ({name}): the other characters still provide 3 clears",
        )

    def test_remove_one_mind_upgrade_copy(self) -> None:
        """Mutates ``data.MIND_UPGRADE_ITEM`` (``rules.mind_level_count``).

        §8.3 row: *Remove one Progressive Mind Upgrade -> levels above
        5 x remaining unreachable*.  The V1 rule does not gate the mind-level
        locations on copies (``rules.mind_tier_rule`` only needs Post First Run
        for tier 1 and the Zone N Access chain for the later tiers, #77/#136) and
        the highest zone requirement is 20 effective levels (zone 5), so one copy
        fewer out of ten (45 effective) flips no location.  The real threshold is
        the zone 5 boundary, asserted below.
        """

        copies = sum(
            1
            for item in self.multiworld.itempool
            if item.name == data.MIND_UPGRADE_ITEM.name
        )
        self.assertEqual(
            copies,
            data.MIND_UPGRADE_ITEM.max_copies,
            "the all-state must contain every Progressive Mind Upgrade copy",
        )
        state = _mutated_state(
            self.world, dropped_copies={data.MIND_UPGRADE_ITEM.name: 1}
        )
        self.assert_exact_delta(
            self.world,
            state,
            set(),
            f"remove 1 data.MIND_UPGRADE_ITEM ({data.MIND_UPGRADE_ITEM.name})",
        )
        self.assertEqual(
            rules.mind_level_count(state, self.player),
            min(
                (copies - 1) * data.MIND_LEVELS_PER_BAND,
                data.MIND_LEVEL_CAP,
            ),
            "removing one copy only lowers the effective cap",
        )

        required = data.MIND_LEVELS_PER_BAND * (LAST_PACED_ZONE - 1)
        exact = required // data.MIND_LEVELS_PER_BAND
        self.assertGreaterEqual(
            exact * data.MIND_LEVELS_PER_BAND,
            required,
            "the exact copy count must open zone 5",
        )
        self.assertLess(
            (exact - 1) * data.MIND_LEVELS_PER_BAND,
            required,
            "one copy fewer must not open zone 5",
        )
        below = exact - 1
        boundary = _mutated_state(
            self.world,
            dropped_copies={data.MIND_UPGRADE_ITEM.name: copies - below},
        )
        # Zone 5 needs 20 effective levels, so zones 5-6, the shared bosses and
        # crystal band 5 are lost.  The Mind tiers read the progressive copies
        # (all five are pool items), not the zone regions, so they stay open.
        boundary_expected = (
            _zone_locations(self.world, range(LAST_PACED_ZONE, max(data.ZONES) + 1))
            | _shared_boss_locations(self.world)
            | _crystal_locations(self.world, {LAST_PACED_ZONE})
        )
        self.assert_exact_delta(
            self.world,
            boundary,
            boundary_expected,
            f"remove {copies - below} data.MIND_UPGRADE_ITEM copies "
            f"(down to {below}, {data.MIND_UPGRADE_ITEM.name})",
        )

    def test_remove_one_crystal_item(self) -> None:
        """Mutates ``data.CRYSTAL_ITEM_BY_ID[crystal_id]`` (``rules.crystal_band_rule``).

        §8.3 row: *Remove one crystal item -> its crystal location unreachable*.
        The live rule is the conservative adoption (pitfall 7): the crystal
        location follows its 5-crystal band and the zone pacing, never the
        individual item, so the item is pacing-only and its location stays
        reachable.  The count assertion shows the remaining 41 crystals are still
        above the 20-crystal zone 5 requirement.
        """

        crystal_id = min(data.CRYSTAL_ITEM_BY_ID)
        name = data.CRYSTAL_ITEM_BY_ID[crystal_id].name
        row = f"data.CRYSTAL_ITEM_BY_ID[{crystal_id}]"
        state = _mutated_state(self.world, excluded_items=[name])
        self.assert_exact_delta(self.world, state, set(), f"remove {row} ({name})")
        self.assertIn(
            data.CRYSTAL_LOCATION[crystal_id].name,
            _reachable_names(self.world, state),
            f"remove {row} ({name}): the crystal location is gated by its band, "
            "not by the item",
        )
        self.assertEqual(
            rules.crystal_count(state, self.player),
            len(data.CRYSTAL_ITEM_BY_ID) - 1,
        )
        self.assertGreaterEqual(
            rules.crystal_count(state, self.player),
            data.MIND_LEVELS_PER_BAND * (LAST_PACED_ZONE - 1),
            f"remove {row} ({name}): one crystal is below the zone 5 pacing threshold",
        )

    def test_remove_post_clear_event(self) -> None:
        """Mutates ``data.POST_CLEAR_EVENT`` (``rules.tactics_rule`` and bands 6..9).

        §8.3 row: *Remove post_clear (simulate no clear) -> Tactics and Expert
        bosses unreachable*.  In the V1 normal model ``rules.can_use_extreme`` is
        constant True and ``Extreme Bosses`` hangs off zone 6, not off Post Clear,
        so only Tactics and the post-clear crystal bands flip.
        """

        state = _mutated_state(
            self.world, blocked_events=[data.POST_CLEAR_EVENT]
        )
        expected = _tactics_locations(self.world) | _crystal_locations(
            self.world, POST_CLEAR_CRYSTAL_BANDS
        )
        row = "data.POST_CLEAR_EVENT"
        self.assert_exact_delta(
            self.world, state, expected, f"remove {row} ({data.POST_CLEAR_EVENT})"
        )
        self.assertFalse(
            state.has(data.POST_CLEAR_EVENT, self.player),
            f"remove {row} ({data.POST_CLEAR_EVENT}): the milestone must not be "
            "collected",
        )
        self.assertTrue(
            _region_reachable(self.world, state, "Extreme Bosses"),
            f"remove {row} ({data.POST_CLEAR_EVENT}): Extreme Bosses is not "
            "post-clear gated in V1",
        )
        self.assertTrue(
            self.multiworld.has_beaten_game(state),
            f"remove {row} ({data.POST_CLEAR_EVENT}): Post Clear is only the "
            "tactics/crystal pacing proxy; victory comes from the clear locations "
            "themselves",
        )

    def test_normal_model_needs_no_difficulty_gate(self) -> None:
        """V1 replacement for the obsolete ``native_heat`` mutation (§8.3).

        ``native_heat`` was retired in #87; the only V1 model is ``normal``, where
        ``rules.can_use_advanced``/``can_use_extreme`` are constant True.  There is
        no difficulty gate left to mutate, so the test asserts the V1 equivalent:
        zones 5/6 and both shared-boss regions are reachable from the Zone Access
        items plus the crystal/mind counts alone, with **no** run or clear
        milestone in the state.
        """

        required = data.MIND_LEVELS_PER_BAND * (LAST_PACED_ZONE - 1)
        state = _state(self.world)
        _collect_zone_access(self.world, state, 2, 3, 4, 5, 6)
        _collect_crystals(self.world, state, required)
        _collect_mind_copies(
            self.world, state, required // data.MIND_LEVELS_PER_BAND
        )
        # Collecting the pacing items reaches the milestone event regions and a
        # sweep picks their event items up.  Drop them so the state models "no run
        # and no clear happened": nothing else was derived from them, so the
        # recomputed reachability is the no-proxy reachability.
        for event in (data.POST_FIRST_RUN_EVENT, data.POST_CLEAR_EVENT):
            state.remove(self.world.event_locations[event].item)
            self.assertFalse(
                state.has(event, self.player),
                f"normal model: {event!r} must not be required for zone 5/6",
            )

        expected = (
            _zone_locations(
                self.world, data.ZONES, actors=[self.world.starting_actor]
            )
            | _shared_boss_locations(self.world)
            | _crystal_locations(self.world, ZONE_PACED_CRYSTAL_BANDS)
        )
        self.assertEqual(
            _reachable_names(self.world, state),
            expected,
            "normal model: zones 5/6 and the shared bosses must need only their "
            "Zone Access items and the crystal/mind counts",
        )
        self.assertFalse(
            self.multiworld.has_beaten_game(state),
            "normal model: one character's clear is not the 3-distinct-clear goal",
        )

    def test_remove_starting_character_precollect(self) -> None:
        """Mutates ``BbEeWorld._precollect_starting_character`` (character item).

        §8.3 row: *Remove the starting actor's precollected item -> sphere 1 has
        no character; victory unreachable*.  Both halves are asserted as the V1
        rule allows: the starting character item is an event item (code ``None``)
        that is never placed in the pool, so no character item can appear in
        sphere 1; the actor's own 6 zones + 8 zone-boss checks + clear are lost,
        while the other characters still provide the 3-distinct-clear goal.
        """

        starting = self.world.starting_actor
        name = data.CHARACTER_ITEM_BY_ACTOR[starting].name
        precollected = self.multiworld.precollected_items[self.player]
        self.assertEqual([item.name for item in precollected], [name])
        self.assertIsNone(precollected[0].code)
        self.assertIn(
            ItemClassification.progression,
            precollected[0].classification,
            "the starting character precollect must be a progression event",
        )
        self.assertNotIn(
            name,
            [item.name for item in self.multiworld.itempool],
            "the starting character item must never be placed",
        )
        character_names = {
            definition.name for definition in data.CHARACTER_ITEM_BY_ACTOR.values()
        }
        self.assertEqual(
            {
                item.name
                for item in self.multiworld.itempool
                if item.name in character_names
            },
            {
                data.CHARACTER_ITEM_BY_ACTOR[actor].name
                for actor in self.world.placed_characters
            },
            "sphere 1 has no character item: only the non-starting actors are placed",
        )

        state = _mutated_state(self.world, keep_precollected=False)
        # The progressive copies are normal pool items (#140), so the other
        # characters keep the shared zone chain: only the starting actor's own
        # zones, bosses and clear are lost.
        expected = _zone_locations(self.world, data.ZONES, actors=[starting])
        row = f"data.CHARACTER_ITEM_BY_ACTOR[{starting}] (precollected)"
        self.assert_exact_delta(
            self.world, state, expected, f"remove {row} ({name})"
        )
        reachable = _reachable_names(self.world, state)
        reachable_clears = [
            data.CLEAR_LOCATION[actor].name
            for actor in self.world.included_actors
            if data.CLEAR_LOCATION[actor].name in reachable
        ]
        self.assertEqual(
            len(reachable_clears),
            len(self.world.included_actors) - 1,
            f"remove {row} ({name}): only the starting actor's clear is lost",
        )
        self.assertTrue(
            self.multiworld.has_beaten_game(state),
            f"remove {row} ({name}): the goal is 3 distinct clears, so the other "
            f"{len(self.world.included_actors) - 1} characters keep victory reachable",
        )


if __name__ == "__main__":
    unittest.main()
