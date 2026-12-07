"""Fast generation smoke test (the 100-seed acceptance matrix is a script)."""

from __future__ import annotations

import itertools
import unittest
from collections import Counter

from BaseClasses import CollectionState, ItemClassification
from Fill import distribute_items_restrictive
from test.general import setup_multiworld
from worlds.AutoWorld import call_all

from worlds.bbee import data
from worlds.bbee.world import BbEeWorld

from .bases import options_for


def _generate(
    seed: int,
    accessibility: str,
    potential_handling: str = "auto_grant",
    difficulty_model: str = "normal",
    difficulty_unlocks: bool = False,
    dlc_owned: set[str] | None = None,
):
    options = options_for(
        accessibility=accessibility,
        potential_handling=potential_handling,
        difficulty_model=difficulty_model,
        difficulty_unlocks=difficulty_unlocks,
    )
    if dlc_owned is not None:
        options["dlc_owned"] = dlc_owned
    multiworld = setup_multiworld(
        BbEeWorld,
        seed=seed,
        options=options,
    )
    distribute_items_restrictive(multiworld)
    call_all(multiworld, "post_fill")
    call_all(multiworld, "finalize_multiworld")
    return multiworld


def _sphere_sizes(multiworld) -> list[int]:
    sizes: list[int] = []
    for sphere in multiworld.get_spheres():
        if not sphere:
            break
        real = [location for location in sphere if location.address is not None]
        if real:
            sizes.append(len(real))
    return sizes


def _placements(multiworld) -> list[tuple[int, str, str]]:
    """Ordered (sphere index, location name, item name) placement mapping.

    Locations inside a sphere are sorted by name because the generator yields a
    set; the sphere sequence itself is the part being compared.
    """

    mapping: list[tuple[int, str, str]] = []
    for index, sphere in enumerate(multiworld.get_spheres(), start=1):
        if not sphere:
            break
        for location in sorted(sphere, key=lambda candidate: candidate.name):
            item_name = location.item.name if location.item is not None else ""
            mapping.append((index, location.name, item_name))
    return mapping


class GenerationSmokeTest(unittest.TestCase):
    def test_full_seeds_have_three_check_sphere_one(self) -> None:
        for seed in range(1, 6):
            with self.subTest(seed=seed):
                multiworld = _generate(seed, "full")
                sizes = _sphere_sizes(multiworld)
                self.assertEqual(sizes[0], 3)
                self.assertEqual(len(multiworld.itempool), 356)
                state = multiworld.get_all_state(False)
                for location in multiworld.get_locations(1):
                    if location.address is not None:
                        self.assertTrue(
                            location.can_reach(state), f"{location.name} unreachable"
                        )
                self.assertTrue(multiworld.has_beaten_game(state))

    def test_mind_levels_are_paced_by_zone_tiers(self) -> None:
        # Issues #136/#140: the first post-milestone sphere must not offer all 49
        # Mind-level checks at once.  Zone 1's completion earns the first
        # progressive copy, so tiers 1 and 2 (levels 2-17) open together; the
        # later tiers wait for the remaining progressive copies.
        multiworld = _generate(1, "full")
        all_mind = {
            location.name for location in data.MIND_LEVEL_LOCATION.values()
        }
        opening_tiers = {
            data.MIND_LEVEL_LOCATION[level].name
            for tier in (1, 2)
            for level in data.MIND_TIER_LEVELS[tier]
        }
        first_mind_sphere = None
        for sphere in multiworld.get_spheres():
            seen = {
                location.name
                for location in sphere
                if location.address is not None and location.name in all_mind
            }
            if seen:
                first_mind_sphere = seen
                break

        self.assertIsNotNone(first_mind_sphere, "no Mind-level check was reachable")
        self.assertEqual(first_mind_sphere, opening_tiers)
        self.assertEqual(len(all_mind), 49)
        self.assertLess(len(first_mind_sphere), len(all_mind))

    def test_generation_is_deterministic(self) -> None:
        # Same seed + config twice: the sphere shape and the full placement
        # mapping must be identical.  Two seeds keep the suite fast; the
        # 100-seed script checks the first seed of every config.
        for seed in (1, 2):
            with self.subTest(seed=seed):
                first = _generate(seed, "full")
                second = _generate(seed, "full")
                self.assertEqual(_sphere_sizes(first), _sphere_sizes(second))
                self.assertEqual(_placements(first), _placements(second))

    def test_potential_handling_is_logic_neutral(self) -> None:
        # Issue #138: the mode is a client behaviour, not a logic input. Both values
        # must produce the same locations, item pool, spheres and placements.
        for seed in (1, 2, 3):
            with self.subTest(seed=seed):
                auto = _generate(seed, "full", "auto_grant")
                pool = _generate(seed, "full", "add_to_pool")

                self.assertEqual(
                    sorted(location.name for location in auto.get_locations(1)),
                    sorted(location.name for location in pool.get_locations(1)),
                )
                self.assertEqual(
                    sorted(item.name for item in auto.itempool),
                    sorted(item.name for item in pool.itempool),
                )
                self.assertEqual(_sphere_sizes(auto), _sphere_sizes(pool))
                self.assertEqual(_placements(auto), _placements(pool))

    def test_heat_regulator_copies_are_in_the_progressive_pool(self) -> None:
        multiworld = _generate(1, "full", difficulty_model="progressive_entropy")
        regulators = [
            item for item in multiworld.itempool if item.name == "Progressive entropy reduction"
        ]
        self.assertEqual(len(regulators), 10)
        self.assertEqual(len(multiworld.itempool), 356)

    def test_normal_places_no_heat_regulator(self) -> None:
        # #170: a normal seed never applies the Entropy floor, so it places 0 copies.
        multiworld = _generate(1, "full", difficulty_model="normal")
        regulators = [
            item for item in multiworld.itempool if item.name == "Progressive entropy reduction"
        ]
        self.assertEqual(len(regulators), 0)
        self.assertEqual(len(multiworld.itempool), 356)

    def test_difficulty_model_keeps_locations_and_logic_items(self) -> None:
        # Issue #126/#108/#170: `progressive_entropy` only changes the client-side
        # Entropy setup and the regulator placement. Locations and every non-trap/filler
        # item stay equal; a normal seed places 0 regulators, a progressive seed places
        # the derived count and the freed slots become traps/filler.
        shapes = (
            (None, 356),
            ({"Hazama", "Bullet"}, 326),
            (set(), 296),
        )
        regulator_name = data.HEAT_REGULATOR_ITEM.name
        for dlc_owned, expected in shapes:
            with self.subTest(locations=expected):
                normal = _generate(
                    5, "full", difficulty_model="normal", dlc_owned=dlc_owned
                )
                progressive = _generate(
                    5,
                    "full",
                    difficulty_model="progressive_entropy",
                    dlc_owned=dlc_owned,
                )
                self.assertEqual(len(normal.itempool), expected)
                self.assertEqual(len(progressive.itempool), expected)
                self.assertEqual(
                    sorted(location.name for location in normal.get_locations(1)),
                    sorted(location.name for location in progressive.get_locations(1)),
                )

                normal_counts = Counter(item.name for item in normal.itempool)
                progressive_counts = Counter(item.name for item in progressive.itempool)
                self.assertEqual(normal_counts[regulator_name], 0)
                self.assertEqual(progressive_counts[regulator_name], 10)

                def logic_items(multiworld):
                    return Counter(
                        item.name
                        for item in multiworld.itempool
                        if item.classification
                        not in (ItemClassification.trap, ItemClassification.filler)
                        and item.name != regulator_name
                    )

                self.assertEqual(logic_items(normal), logic_items(progressive))

    def test_mode_ladder_generates_and_reaches_the_goal(self) -> None:
        for seed, accessibility in itertools.product((1, 2, 3), ("full", "minimal")):
            with self.subTest(seed=seed, accessibility=accessibility):
                multiworld = _generate(
                    seed,
                    accessibility,
                    difficulty_model="progressive_entropy",
                    difficulty_unlocks=True,
                )
                counts = Counter(item.name for item in multiworld.itempool)
                self.assertEqual(counts["Advanced Mode"], 1)
                self.assertEqual(counts["Normal Mode"], 1)
                self.assertEqual(len(multiworld.itempool), 356)

                state = CollectionState(multiworld)
                goal = False
                for sphere in multiworld.get_spheres():
                    if not sphere:
                        break
                    for location in sphere:
                        state.collect(location.item, True, location)
                    if multiworld.has_beaten_game(state):
                        goal = True
                        break
                self.assertTrue(goal, "goal unreachable with the mode ladder")

    def test_minimal_seed_reaches_the_goal(self) -> None:
        for seed in range(1, 4):
            with self.subTest(seed=seed):
                multiworld = _generate(seed, "minimal")
                state = CollectionState(multiworld)
                goal = False
                for sphere in multiworld.get_spheres():
                    if not sphere:
                        break
                    for location in sphere:
                        state.collect(location.item, True, location)
                    if multiworld.has_beaten_game(state):
                        goal = True
                        break
                self.assertTrue(goal, "goal unreachable under minimal")


if __name__ == "__main__":
    unittest.main()
