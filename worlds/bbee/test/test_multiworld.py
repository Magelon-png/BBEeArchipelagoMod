"""Multiworld integration tests (issue #62).

Every other test in this folder generates a *solo* slot: one BBEe player in a
one-player ``MultiWorld``.  These tests generate a real multiworld — BBEe plus a
test-local dummy game — through the same generation pipeline as
``Archipelago/Main.py`` so the world is exercised under a real cross-world fill.

The dummy world is defined here on purpose: the module is a test fixture, not a
game the project ships.
"""

from __future__ import annotations

import unittest
from collections import Counter
from contextlib import contextmanager
from typing import Any, Iterator

from BaseClasses import (
    CollectionState,
    Item,
    ItemClassification,
    Location,
    MultiWorld,
    Region,
)
from Fill import balance_multiworld_progression, distribute_items_restrictive
from test.general import setup_multiworld
from worlds.AutoWorld import AutoWorldRegister, World, call_all
from worlds.generic.Rules import exclusion_rules, locality_rules

from worlds.bbee import data
from worlds.bbee.world import BbEeWorld

from .bases import options_for

# ---------------------------------------------------------------------------
# The dummy game: a second world so BBEe can be filled in a real multiworld
# ---------------------------------------------------------------------------

DUMMY_GAME = "BBEe Multiworld Test Dummy"

DUMMY_ITEM_NAME_TO_ID = {"Dummy Key": 9600001, "Dummy Trinket": 9600002}
DUMMY_MENU_LOCATIONS = {f"Dummy Check {index}": 9601000 + index for index in range(1, 21)}
DUMMY_DEPTHS_LOCATIONS = {f"Dummy Depth {index}": 9602000 + index for index in range(1, 21)}
DUMMY_LOCATION_NAME_TO_ID = {**DUMMY_MENU_LOCATIONS, **DUMMY_DEPTHS_LOCATIONS}
DUMMY_KEY_COUNT = 3


class DummyWorld(World):
    """A minimal second game used only by the multiworld tests.

    Menu is always reachable; Depths opens with one Dummy Key.  The goal is all
    three Dummy Keys.  The two-region shape matters: a world that is fully
    reachable in sphere one gives progression balancing nothing to move, while
    this one spreads cross-world items over several spheres, like a real game.
    The dummy never adds a dependency *between* the two worlds: anything it
    forbids comes from the fill rules (locality, item links, balancing) that
    these tests are about.
    """

    game = DUMMY_GAME
    item_name_to_id = DUMMY_ITEM_NAME_TO_ID
    location_name_to_id = DUMMY_LOCATION_NAME_TO_ID
    origin_region_name = "Menu"
    hidden = True

    def create_regions(self) -> None:
        menu = Region("Menu", self.player, self.multiworld)
        depths = Region("Depths", self.player, self.multiworld)
        self.multiworld.regions += [menu, depths]
        for name, address in DUMMY_MENU_LOCATIONS.items():
            menu.locations.append(Location(self.player, name, address, menu))
        for name, address in DUMMY_DEPTHS_LOCATIONS.items():
            depths.locations.append(Location(self.player, name, address, depths))
        menu.connect(
            depths,
            "Menu -> Depths",
            rule=lambda state: state.has("Dummy Key", self.player),
        )

    def create_items(self) -> None:
        self.multiworld.itempool += [
            self.create_item("Dummy Key") for _ in range(DUMMY_KEY_COUNT)
        ]
        filler_count = len(DUMMY_LOCATION_NAME_TO_ID) - DUMMY_KEY_COUNT
        self.multiworld.itempool += [
            self.create_item("Dummy Trinket") for _ in range(filler_count)
        ]

    def create_item(self, name: str) -> Item:
        classification = (
            ItemClassification.progression
            if name == "Dummy Key"
            else ItemClassification.filler
        )
        return Item(name, classification, DUMMY_ITEM_NAME_TO_ID[name], self.player)

    def get_filler_item_name(self) -> str:
        return "Dummy Trinket"

    def set_rules(self) -> None:
        self.set_completion_rule(
            lambda state: state.has("Dummy Key", self.player, DUMMY_KEY_COUNT)
        )


# Defining a ``World`` subclass registers it in the global registry through the
# ``AutoWorldRegister`` metaclass.  Other suites iterate that registry, so keep
# the test-only game out of it and register it only while a fixture is built.
AutoWorldRegister.world_types.pop(DummyWorld.game, None)


@contextmanager
def _dummy_registered() -> Iterator[None]:
    """Make the dummy world resolvable by ``MultiWorld.set_options``."""

    AutoWorldRegister.world_types[DummyWorld.game] = DummyWorld
    try:
        yield
    finally:
        AutoWorldRegister.world_types.pop(DummyWorld.game, None)


# ---------------------------------------------------------------------------
# Generation fixture
# ---------------------------------------------------------------------------

SEEDS = (1, 2, 3, 4, 5, 6, 7, 8, 9, 10)


def _generate(
    seed: int,
    *,
    bbee_count: int = 1,
    bbee_options: dict[str, Any] | None = None,
    dummy_options: dict[str, Any] | None = None,
    balance: bool = False,
) -> MultiWorld:
    """Run a real generation for ``bbee_count`` BBEe slots plus one dummy slot.

    Mirrors the order of ``Archipelago/Main.py``: options, item links, the world
    steps, locality rules, link resolution, pre-fill, fill, post-fill and
    optionally progression balancing.  ``balance`` is off by default because
    most tests only care about the fill.
    """

    bbee_options = dict(options_for(), **(bbee_options or {}))
    options = [bbee_options] * bbee_count + [dict(dummy_options or {})]
    worlds = [BbEeWorld] * bbee_count + [DummyWorld]

    with _dummy_registered():
        multiworld = setup_multiworld(worlds, steps=(), seed=seed, options=options)
        multiworld.set_item_links()
        # Groups are registered by set_item_links, so the state has to come after it.
        multiworld.state = CollectionState(multiworld)

        call_all(multiworld, "generate_early")
        for player in multiworld.player_ids:
            world_options = multiworld.worlds[player].options
            # Main.py: local wins over non-local.
            world_options.non_local_items.value -= world_options.local_items.value

        call_all(multiworld, "create_regions")
        call_all(multiworld, "create_items")
        call_all(multiworld, "set_rules")

        for player in multiworld.player_ids:
            # Main.py applies the excluded/priority location options after
            # set_rules; both are empty in every fixture used here.
            exclusion_rules(
                multiworld,
                player,
                multiworld.worlds[player].options.exclude_locations.value.copy(),
            )

        if multiworld.players > 1:
            locality_rules(multiworld)

        call_all(multiworld, "connect_entrances")
        call_all(multiworld, "generate_basic")

        multiworld.link_items()

        call_all(multiworld, "pre_fill")
        distribute_items_restrictive(multiworld)
        call_all(multiworld, "post_fill")
        if balance:
            balance_multiworld_progression(multiworld)
        call_all(multiworld, "finalize_multiworld")

        # Restricted fill can leave items unplaced with only a warning when the
        # game is still beatable; a multiworld fixture must never be partial.
        unfilled = multiworld.get_unfilled_locations()
        if unfilled:
            raise AssertionError(
                f"fill left {len(unfilled)} locations empty, e.g. {unfilled[:3]}"
            )
        return multiworld


def _bbee_player(multiworld: MultiWorld, index: int = 0) -> int:
    return multiworld.get_game_players(data.GAME)[index]


def _dummy_player(multiworld: MultiWorld) -> int:
    return multiworld.get_game_players(DUMMY_GAME)[0]


def _coded_locations(multiworld: MultiWorld, player: int | None = None) -> list[Location]:
    """Real (addressed) locations; event and item-link locations have address None."""

    locations = (
        multiworld.get_locations() if player is None else multiworld.get_locations(player)
    )
    return [
        location
        for location in locations
        if location.address is not None and location.item is not None
    ]


def _items_outside_home(multiworld: MultiWorld, player: int) -> list[Location]:
    """Coded locations that hold an item owned by ``player`` in another world."""

    return [
        location
        for location in _coded_locations(multiworld)
        if location.item.player == player and location.player != player
    ]


def _items_outside_home_signature(multiworld: MultiWorld, player: int) -> list[tuple[str, str]]:
    """Where ``player``'s items sit when they are in another world."""

    return sorted(
        (location.name, location.item.name)
        for location in _items_outside_home(multiworld, player)
    )


def _placement_signature(multiworld: MultiWorld) -> list[tuple[int, str, str]]:
    return sorted(
        (location.player, location.name, location.item.name)
        for location in _coded_locations(multiworld)
    )


def _reachable_location_names(multiworld: MultiWorld) -> set[tuple[int, str]]:
    """Addressed locations that appear in the playthrough's spheres."""

    state = CollectionState(multiworld)
    remaining = {
        location
        for location in multiworld.get_locations()
        if location.address is not None
    }
    reached: set[tuple[int, str]] = set()
    while True:
        sphere = {location for location in remaining if location.can_reach(state)}
        if not sphere:
            # Anything left is unreachable; a sphere of nothing ends the walk.
            break
        reached |= {(location.player, location.name) for location in sphere}
        for location in sphere:
            state.collect(location.item, True, location)
        remaining -= sphere
    return reached


class MultiworldTestCase(unittest.TestCase):
    """Assertions shared by the multiworld tests."""

    def assert_bbee_all_state(
        self,
        multiworld: MultiWorld,
        player: int,
        state: CollectionState | None = None,
    ) -> CollectionState:
        """The BBEe slot reaches every location and the goal under the all-state."""

        if state is None:
            state = multiworld.get_all_state()
        for location in multiworld.get_locations(player):
            if location.address is not None:
                self.assertTrue(
                    location.can_reach(state),
                    f"player {player}: {location.name} unreachable under the all-state",
                )
        self.assertTrue(
            multiworld.has_beaten_game(state, player),
            f"player {player}: goal unreachable under the all-state",
        )
        return state

    def assert_dummy_completable(self, multiworld: MultiWorld, state: CollectionState) -> None:
        dummy = _dummy_player(multiworld)
        for location in multiworld.get_locations(dummy):
            if location.address is not None:
                self.assertTrue(
                    location.can_reach(state),
                    f"dummy: {location.name} unreachable under the all-state",
                )
        self.assertTrue(
            multiworld.has_beaten_game(state, dummy),
            "dummy: goal unreachable under the all-state",
        )


class FixtureTest(unittest.TestCase):
    def test_dummy_game_is_not_left_in_the_world_registry(self) -> None:
        """The test-only game must not leak into suites that iterate the registry."""

        self.assertNotIn(DUMMY_GAME, AutoWorldRegister.world_types)
        self.assertNotIn(DUMMY_GAME, AutoWorldRegister.testable_worlds)
        _generate(1)
        self.assertNotIn(DUMMY_GAME, AutoWorldRegister.world_types)
        self.assertNotIn(DUMMY_GAME, AutoWorldRegister.testable_worlds)


# ---------------------------------------------------------------------------
# Cross-world placement and locality options (coverage 1, 3, 4)
# ---------------------------------------------------------------------------


class CrossWorldPlacementTest(MultiworldTestCase):
    def test_natural_fill_places_items_in_both_directions(self) -> None:
        """Without locality options, a real fill moves items both ways."""

        bbee_to_dummy = 0
        dummy_to_bbee = 0
        per_seed: list[tuple[int, int, int]] = []
        for seed in SEEDS[:5]:
            multiworld = _generate(seed)
            bbee_out = len(_items_outside_home(multiworld, _bbee_player(multiworld)))
            dummy_player = _dummy_player(multiworld)
            dummy_out = len(_items_outside_home(multiworld, dummy_player))
            per_seed.append((seed, bbee_out, dummy_out))
            bbee_to_dummy += bbee_out
            dummy_to_bbee += dummy_out

        self.assertGreater(
            bbee_to_dummy,
            0,
            f"no BBEe item reached the dummy world over {len(per_seed)} seeds: {per_seed}",
        )
        self.assertGreater(
            dummy_to_bbee,
            0,
            f"no dummy item reached BBEe over {len(per_seed)} seeds: {per_seed}",
        )

    def test_non_local_zone_access_is_forced_into_the_other_world(self) -> None:
        """``non_local_items`` places zone access outside BBEe and stays beatable."""

        zone_access = {item.name for item in data.ZONE_ACCESS_ITEM_BY_ZONE.values()}
        multiworld = _generate(1, bbee_options={"non_local_items": sorted(zone_access)})
        bbee = _bbee_player(multiworld)
        dummy = _dummy_player(multiworld)

        placed = [
            location
            for location in _coded_locations(multiworld)
            if location.item.name in zone_access and location.item.player == bbee
        ]
        self.assertEqual(
            sorted(location.item.name for location in placed),
            sorted(zone_access),
            "every zone access item must still be placed exactly once",
        )
        for location in placed:
            self.assertEqual(
                location.player,
                dummy,
                f"{location.item.name} stayed in BBEe at {location.name}",
            )

        # BBEe collects items placed anywhere, so the goal is still reachable.
        self.assert_bbee_all_state(multiworld, bbee)

    def test_local_character_items_stay_in_their_world(self) -> None:
        """``local_items`` keeps every placed Character item inside BBEe."""

        characters = {item.name for item in data.CHARACTER_ITEM_BY_ACTOR.values()}
        multiworld = _generate(1, bbee_options={"local_items": sorted(characters)})
        bbee = _bbee_player(multiworld)
        dummy = _dummy_player(multiworld)
        starting_name = data.CHARACTER_ITEM_BY_ACTOR[
            multiworld.worlds[bbee].starting_actor
        ].name

        home = [
            location
            for location in _coded_locations(multiworld, bbee)
            if location.item.name in characters
        ]
        away = [
            location
            for location in _coded_locations(multiworld, dummy)
            if location.item.name in characters
        ]
        self.assertEqual(away, [], f"character items leaked into the dummy world: {away}")
        self.assertEqual(
            sorted(location.item.name for location in home),
            sorted(characters - {starting_name}),
            "every placed character must stay in BBEe",
        )

        self.assert_bbee_all_state(multiworld, bbee)


# ---------------------------------------------------------------------------
# Two-player completability (coverage 2)
# ---------------------------------------------------------------------------


class TwoPlayerCompletabilityTest(MultiworldTestCase):
    def test_ten_seeds_reach_every_location_and_the_goal(self) -> None:
        for seed in SEEDS:
            with self.subTest(seed=seed):
                multiworld = _generate(seed, bbee_options={"accessibility": "full"})
                bbee = _bbee_player(multiworld)
                self.assertEqual(multiworld.players, 2)
                self.assertEqual(len(multiworld.get_game_players(data.GAME)), 1)
                self.assertEqual(
                    len(multiworld.itempool),
                    356 + len(DUMMY_LOCATION_NAME_TO_ID),
                    "the BBEe and dummy pools must both be complete",
                )

                state = self.assert_bbee_all_state(multiworld, bbee)
                self.assert_dummy_completable(multiworld, state)


# ---------------------------------------------------------------------------
# Item links (coverage 5)
# ---------------------------------------------------------------------------

CHARACTER_ITEMS = sorted(item.name for item in data.CHARACTER_ITEM_BY_ACTOR.values())


def _character_link() -> list[dict[str, Any]]:
    return [
        {
            "name": "Characters",
            "item_pool": list(CHARACTER_ITEMS),
            "replacement_item": None,
            "link_replacement": False,
        }
    ]


class ItemLinkTest(MultiworldTestCase):
    def test_cross_game_item_link_is_rejected_by_archipelago(self) -> None:
        """AP links are per game: BBEe cannot share a link with another game."""

        with _dummy_registered():
            multiworld = setup_multiworld(
                [BbEeWorld, DummyWorld],
                steps=(),
                seed=1,
                options=[
                    dict(options_for(), item_links=_character_link()),
                    {"item_links": _character_link()},
                ],
            )
            with self.assertRaisesRegex(Exception, "Cannot ItemLink across games"):
                multiworld.set_item_links()

    def test_linked_characters_are_shared_and_the_seed_stays_completable(self) -> None:
        """Two BBEe slots sharing a link keep one shared copy of each character."""

        multiworld = _generate(1, bbee_count=2, bbee_options={"item_links": _character_link()})
        bbee_players = multiworld.get_game_players(data.GAME)
        self.assertEqual(bbee_players, (1, 2))
        self.assertEqual(len(multiworld.groups), 1)

        (group_id, group), = multiworld.groups.items()
        self.assertEqual(group["game"], data.GAME)
        self.assertEqual(group["players"], set(bbee_players))
        self.assertEqual(group["item_pool"], set(CHARACTER_ITEMS))

        character_names = set(CHARACTER_ITEMS)
        starting = {
            player: data.CHARACTER_ITEM_BY_ACTOR[
                multiworld.worlds[player].starting_actor
            ].name
            for player in bbee_players
        }
        placed_by_player = {
            player: character_names - {starting[player]} for player in bbee_players
        }
        # AP links only pool a name that every member actually placed: a character
        # that is one slot's precollected starting actor is not in that slot's pool.
        common = set.intersection(*placed_by_player.values())

        for player in bbee_players:
            private = {
                item.name
                for item in multiworld.itempool
                if item.player == player and item.name in character_names
            }
            self.assertEqual(
                private,
                placed_by_player[player] - common,
                f"player {player}: only the non-shared characters may stay private",
            )

        shared = Counter(
            item.name for item in multiworld.itempool if item.player == group_id
        )
        for name in CHARACTER_ITEMS:
            expected = 1 if name in common else 0
            self.assertEqual(
                shared[name],
                expected,
                f"{name}: expected {expected} shared copies in the linked pool",
            )

        # The removed copies are logic-only locations gated on the group owning
        # the item; one per player per common character.
        group_locations = Counter(
            location.item.name
            for location in multiworld.get_locations(group_id)
            if location.item is not None
        )
        for name in common:
            self.assertEqual(
                group_locations[name],
                len(bbee_players),
                f"{name}: expected one linked copy per player",
            )

        # Sharing: once the group-owned copy is collected, every member's copy
        # becomes collectible, so each member sees the character exactly as the
        # link promises.
        probe = CollectionState(multiworld)
        for item in multiworld.itempool:
            if item.player == group_id:
                probe.collect(item)
        probe.sweep_for_advancements()
        for name in common:
            for player in bbee_players:
                self.assertTrue(
                    probe.has(name, player),
                    f"{name}: not shared with player {player}",
                )

        state = multiworld.get_all_state()
        for player in bbee_players:
            self.assert_bbee_all_state(multiworld, player, state)
        self.assert_dummy_completable(multiworld, state)


# ---------------------------------------------------------------------------
# Progression balancing (coverage 6)
# ---------------------------------------------------------------------------


class ProgressionBalancingTest(MultiworldTestCase):
    def test_balancing_keeps_the_slot_completable_and_moves_only_cross_world_items(self) -> None:
        changed: list[int] = []
        cross_world_counts: list[tuple[int, int, int]] = []

        for seed in SEEDS:
            with self.subTest(seed=seed):
                baseline = _generate(
                    seed,
                    bbee_options={"progression_balancing": 0},
                    dummy_options={"progression_balancing": 0},
                    balance=True,
                )
                balanced = _generate(
                    seed, bbee_options={"progression_balancing": 50}, balance=True
                )
                bbee = _bbee_player(balanced)
                self.assertEqual(bbee, _bbee_player(baseline))

                self.assert_bbee_all_state(baseline, bbee)
                self.assert_bbee_all_state(balanced, bbee)

                # PB only swaps items that sit in another player's world, so it can
                # never reduce how many BBEe progression items are in BBEe's world.
                before = Counter(
                    location.item.name
                    for location in _coded_locations(baseline, bbee)
                    if location.item.player == bbee and location.item.advancement
                )
                after = Counter(
                    location.item.name
                    for location in _coded_locations(balanced, bbee)
                    if location.item.player == bbee and location.item.advancement
                )
                for name, count in before.items():
                    self.assertGreaterEqual(
                        after[name],
                        count,
                        f"{name}: PB moved a BBEe progression item out of BBEe",
                    )

                cross_world_counts.append(
                    (
                        seed,
                        len(_items_outside_home(baseline, bbee)),
                        len(_items_outside_home(balanced, bbee)),
                    )
                )
                if _items_outside_home_signature(
                    baseline, bbee
                ) != _items_outside_home_signature(balanced, bbee):
                    changed.append(seed)

        # The acceptance point of the option: with a second player, PB has
        # cross-world items to move.  If it ever stops doing that this test must
        # be revisited rather than silently passing.
        self.assertTrue(
            changed,
            "progression balancing left every cross-world item where it was over "
            f"{len(SEEDS)} seeds (seed, before, after): {cross_world_counts}",
        )


# ---------------------------------------------------------------------------
# DeathLink is not a logic gate (coverage 7)
# ---------------------------------------------------------------------------


class DeathLinkTest(MultiworldTestCase):
    def test_death_link_does_not_change_logic(self) -> None:
        without = _generate(1, bbee_options={"death_link": False})
        with_death_link = _generate(1, bbee_options={"death_link": True})

        self.assertEqual(
            _placement_signature(without),
            _placement_signature(with_death_link),
            "death_link must not influence generation",
        )
        self.assertEqual(
            _reachable_location_names(without),
            _reachable_location_names(with_death_link),
        )
        for multiworld in (without, with_death_link):
            bbee = _bbee_player(multiworld)
            state = multiworld.get_all_state()
            self.assertTrue(multiworld.has_beaten_game(state, bbee))
            self.assertTrue(multiworld.has_beaten_game(state, _dummy_player(multiworld)))


if __name__ == "__main__":
    unittest.main()
