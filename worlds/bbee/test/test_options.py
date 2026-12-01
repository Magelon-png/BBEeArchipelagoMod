"""Options, entitled set and starting-character draw (issues #51, #58)."""

from __future__ import annotations

import itertools
import unittest
from pathlib import Path
from unittest import mock

from Options import OptionError
from test.general import setup_multiworld

from worlds.bbee import data, slot_data
from worlds.bbee.options import BBeeOptions, StartingCharacter
from worlds.bbee.world import BbEeWorld

from .bases import ALL_DLC, options_for


def _world(seed: int, options: dict[str, object]):
    multiworld = setup_multiworld(
        BbEeWorld, steps=("generate_early",), seed=seed, options=options
    )
    return multiworld.worlds[1]


class StartingCharacterOptionTest(unittest.TestCase):
    def test_random_is_the_sentinel(self) -> None:
        self.assertEqual(StartingCharacter(0).current_key, "random")
        self.assertEqual(StartingCharacter.from_text("random").value, 0)
        self.assertEqual(StartingCharacter.from_any(0).value, 0)
        self.assertEqual(StartingCharacter.from_text("ragna").value, 100101)

    def test_explicit_starting_character(self) -> None:
        world = _world(1, options_for(starting_character=100301))
        self.assertEqual(world.starting_actor, 100301)
        self.assertNotIn(100301, world.placed_characters)

    def test_every_unowned_dlc_start_is_rejected_with_the_pack_name(self) -> None:
        for tag, actor in data.DLC_ACTOR_BY_TAG.items():
            with self.subTest(tag=tag):
                with self.assertRaises(OptionError) as context:
                    _world(1, options_for(dlc_owned=set(), starting_character=actor))
                self.assertIn(tag, str(context.exception))

    def test_owned_dlc_start_is_accepted(self) -> None:
        world = _world(1, options_for(starting_character=100401))
        self.assertEqual(world.starting_actor, 100401)

    def test_disabled_collab_start_is_rejected(self) -> None:
        for actor in data.COLLAB_ACTORS:
            with self.subTest(actor=actor):
                with self.assertRaises(OptionError) as context:
                    _world(
                        1,
                        options_for(
                            include_collab_characters=False,
                            starting_character=actor,
                        ),
                    )
                self.assertIn("include_collab_characters", str(context.exception))

    def test_empty_entitled_set_is_rejected(self) -> None:
        with mock.patch.object(data, "entitled_actors", return_value=[]):
            with self.assertRaises(OptionError):
                _world(1, options_for())

    def test_same_seed_and_slot_draws_the_same_actor(self) -> None:
        first = _world(7, options_for(starting_character="random"))
        second = _world(7, options_for(starting_character="random"))
        self.assertEqual(first.starting_actor, second.starting_actor)

    def test_same_seed_two_slots_are_reproducible_per_slot(self) -> None:
        options = options_for(starting_character="random")

        def actors() -> list[int]:
            multiworld = setup_multiworld(
                [BbEeWorld, BbEeWorld],
                steps=("generate_early",),
                seed=11,
                options=options,
            )
            return [multiworld.worlds[player].starting_actor for player in (1, 2)]

        self.assertEqual(actors(), actors())


class PotentialHandlingOptionTest(unittest.TestCase):
    def test_default_is_auto_grant(self) -> None:
        options = options_for()
        options.pop("potential_handling")
        world = _world(1, options)
        self.assertEqual(world.options.potential_handling.current_key, "auto_grant")

    def test_both_values_are_accepted(self) -> None:
        for value in ("add_to_pool", "auto_grant"):
            with self.subTest(value=value):
                world = _world(1, options_for(potential_handling=value))
                self.assertEqual(world.options.potential_handling.current_key, value)


class EntitledDrawTest(unittest.TestCase):
    def test_draws_stay_inside_the_entitled_set(self) -> None:
        cases = (
            (17, ALL_DLC, set()),
            (15, {"Hazama", "Bullet"}, data.DLC_ACTORS - {101401, 102201}),
            (13, set(), data.DLC_ACTORS),
        )
        for expected_n, owned, unowned in cases:
            with self.subTest(n=expected_n):
                for seed in range(1, 101):
                    world = _world(seed, options_for(dlc_owned=owned))
                    self.assertEqual(len(world.entitled_actors), expected_n)
                    self.assertIn(world.starting_actor, world.entitled_actors)
                    self.assertNotIn(world.starting_actor, unowned)
                    self.assertNotIn(world.starting_actor, world.placed_characters)

    def test_collab_toggle(self) -> None:
        world = _world(1, options_for(include_collab_characters=False))
        self.assertEqual(len(world.entitled_actors), 15)
        self.assertFalse(world.entitled_actors and any(
            actor in data.COLLAB_ACTORS for actor in world.entitled_actors
        ))


# All 16 subsets of the four PC DLC packs, empty first (deterministic order).
DLC_SUBSETS: tuple[frozenset[str], ...] = tuple(
    frozenset(combination)
    for size in range(len(data.DLC_TAGS) + 1)
    for combination in itertools.combinations(data.DLC_TAGS, size)
)


def _excluded_actors(owned: set[str], include_collab: bool) -> frozenset[int]:
    """The actors the options must filter out, derived independently of the world."""
    excluded = {data.DLC_ACTOR_BY_TAG[tag] for tag in data.DLC_TAGS if tag not in owned}
    if not include_collab:
        excluded |= data.COLLAB_ACTORS
    return frozenset(excluded)


def _actor_names(actor: int) -> frozenset[str]:
    """Every catalog location/item/region name that belongs only to ``actor``."""
    name = data.ACTOR_NAMES[actor]
    names = {
        *(data.ZONE_LOCATION[(actor, zone)].name for zone in data.ZONES),
        *(
            location.name
            for zone in data.ZONES
            if zone <= 4
            for location in data.ZONE_BOSS_LOCATIONS[(actor, zone)]
        ),
        data.CLEAR_LOCATION[actor].name,
        data.CHARACTER_ITEM_BY_ACTOR[actor].name,
        *(item.name for item in data.POTENTIAL_ITEMS_BY_ACTOR[actor]),
        *(data.region_zone_name(actor, zone) for zone in data.ZONES),
    }
    assert all(name in entry for entry in names), (actor, names)
    return frozenset(names)


def _actor_ids(actor: int) -> tuple[frozenset[int], frozenset[int]]:
    """The location ids and item ids the catalog reserves for ``actor``."""
    location_ids = {
        *(data.ZONE_LOCATION[(actor, zone)].location_id for zone in data.ZONES),
        *(
            location.location_id
            for zone in data.ZONES
            if zone <= 4
            for location in data.ZONE_BOSS_LOCATIONS[(actor, zone)]
        ),
        data.CLEAR_LOCATION[actor].location_id,
    }
    item_ids = {
        data.CHARACTER_ITEM_BY_ACTOR[actor].item_id,
        *(item.item_id for item in data.POTENTIAL_ITEMS_BY_ACTOR[actor]),
    }
    return frozenset(location_ids), frozenset(item_ids)


def _mentions_actor(text: str, actor_name: str) -> bool:
    """True when a location/item/region name is dedicated to ``actor_name``.

    The actor name is always a prefix of a per-actor name (``"X — Zone 1"``,
    ``"X Zone 1"``) or follows the ``"Character: "`` prefix, so a plain substring
    search would false-positive on ``"Fenrir/Bullet Rain"``.
    """
    return (
        text == f"Character: {actor_name}"
        or text.startswith(f"{actor_name} —")
        or text.startswith(f"{actor_name} Zone ")
    )


class DlcEntitlementMatrixTest(unittest.TestCase):
    """Issue #58: every DLC subset x collab toggle filters before creation.

    The entitled set is resolved in ``generate_early``, so every excluded actor must
    contribute zero regions, zero locations and zero items — not merely be absent
    from ``starting_character``.
    """

    steps = ("generate_early", "create_regions", "create_items", "set_rules")

    def _generate(
        self,
        seed: int,
        owned: set[str],
        include_collab: bool,
        starting_character: int | str = "random",
    ):
        return setup_multiworld(
            BbEeWorld,
            steps=self.steps,
            seed=seed,
            options=options_for(
                dlc_owned=set(owned),
                include_collab_characters=include_collab,
                starting_character=starting_character,
            ),
        )

    def test_all_16_subsets_with_and_without_collab(self) -> None:
        for index, owned in enumerate(DLC_SUBSETS):
            for include_collab in (True, False):
                seed = 1000 + 2 * index + int(include_collab)
                with self.subTest(owned=sorted(owned), include_collab=include_collab):
                    self._assert_configuration(seed, owned, include_collab)

    def _assert_configuration(
        self, seed: int, owned: frozenset[str], include_collab: bool
    ) -> None:
        multiworld = self._generate(seed, owned, include_collab)
        world = multiworld.worlds[1]
        excluded = _excluded_actors(set(owned), include_collab)

        # 11 always-entitled actors + the owned packs + the two collab characters.
        expected_n = 11 + len(owned) + (2 if include_collab else 0)
        self.assertEqual(len(world.entitled_actors), expected_n)
        self.assertEqual(
            sorted(world.entitled_actors), sorted(data.ACTOR_SET - excluded)
        )

        locations = list(multiworld.get_locations(1))
        location_names = {location.name for location in locations}
        location_ids = {
            location.address for location in locations if location.address is not None
        }
        item_names = [item.name for item in multiworld.itempool]
        item_ids = {item.code for item in multiworld.itempool if item.code is not None}
        region_names = {region.name for region in multiworld.get_regions(1)}

        # Zero contribution, arithmetically: 15 locations per actor (6 zone, 8 zone
        # boss, 1 clear) plus 101 shared ones, and 6 regions per actor plus the 51
        # shared ones (see regions.py).
        self.assertEqual(len(location_ids), 15 * expected_n + 101)
        self.assertEqual(len(region_names), 6 * expected_n + 51)
        # The two milestone events keep address=None and are not placed locations.
        self.assertEqual(len(locations) - len(location_ids), 2)

        for actor in sorted(excluded):
            name = data.ACTOR_NAMES[actor]
            with self.subTest(excluded_actor=name):
                catalog_names = _actor_names(actor)
                excluded_location_ids, excluded_item_ids = _actor_ids(actor)
                self.assertEqual(
                    sorted(catalog_names & location_names),
                    [],
                    f"{name} still owns locations",
                )
                self.assertEqual(
                    sorted(catalog_names & set(item_names)),
                    [],
                    f"{name} still owns items",
                )
                self.assertEqual(
                    sorted(catalog_names & region_names),
                    [],
                    f"{name} still owns regions",
                )
                self.assertEqual(excluded_location_ids & location_ids, frozenset())
                self.assertEqual(excluded_item_ids & item_ids, frozenset())

        # No remaining name in the seed may reference an excluded actor at all.
        mentions = sorted(
            f"{actor_name}: {text}"
            for text in (*location_names, *item_names, *region_names)
            for actor_name in (data.ACTOR_NAMES[actor] for actor in excluded)
            if _mentions_actor(text, actor_name)
        )
        self.assertEqual(mentions, [])

        # The draw never lands on an excluded actor and never double-places it.
        self.assertIn(world.starting_actor, world.entitled_actors)
        self.assertNotIn(world.starting_actor, excluded)
        self.assertNotIn(world.starting_actor, world.placed_characters)
        self.assertEqual(
            sorted([world.starting_actor, *world.placed_characters]),
            sorted(world.entitled_actors),
        )

        # slot_data must describe this exact entitled set (63-slot-data.md).
        payload = world.fill_slot_data()
        slot_data.validate_slot_data(payload)
        self.assertEqual(payload["starting_character"], world.starting_actor)
        self.assertEqual(
            payload["characters"],
            sorted(actor for actor in world.entitled_actors if actor != world.starting_actor),
        )
        self.assertEqual(len(payload["characters"]), expected_n - 1)
        self.assertEqual(
            sorted([payload["starting_character"], *payload["characters"]]),
            sorted(world.entitled_actors),
        )
        self.assertEqual(
            payload["dlc_characters"],
            sorted(data.DLC_ACTORS & set(world.entitled_actors)),
        )
        self.assertEqual(
            payload["dlc_characters"],
            sorted(data.DLC_ACTOR_BY_TAG[tag] for tag in owned),
        )
        self.assertEqual(payload["options"]["dlc_owned"], sorted(owned))
        self.assertEqual(
            payload["options"]["include_collab_characters"], include_collab
        )

    def test_unowned_dlc_start_is_rejected(self) -> None:
        for tag, actor in data.DLC_ACTOR_BY_TAG.items():
            owned = set(data.DLC_TAGS) - {tag}
            with self.subTest(tag=tag, actor=actor):
                with self.assertRaises(OptionError) as context:
                    self._generate(
                        58, owned, include_collab=True, starting_character=actor
                    )
                # The error names the missing pack and never substitutes an actor.
                self.assertIn(tag, str(context.exception))

    def test_disabled_collab_start_is_rejected(self) -> None:
        for actor in sorted(data.COLLAB_ACTORS):
            with self.subTest(actor=actor):
                with self.assertRaises(OptionError) as context:
                    self._generate(
                        58,
                        set(data.DLC_TAGS),
                        include_collab=False,
                        starting_character=actor,
                    )
                self.assertIn("include_collab_characters", str(context.exception))


class StartingCharacterPrecollectTest(unittest.TestCase):
    def test_starting_character_is_an_event_and_never_placed(self) -> None:
        multiworld = setup_multiworld(
            BbEeWorld,
            steps=("generate_early", "create_regions", "create_items", "set_rules"),
            seed=1,
            options=options_for(),
        )
        world = multiworld.worlds[1]
        starting_item = data.CHARACTER_ITEM_BY_ACTOR[world.starting_actor].name
        precollected = multiworld.precollected_items[1]
        self.assertEqual(len(precollected), 1)
        self.assertEqual(precollected[0].name, starting_item)
        self.assertIsNone(precollected[0].code)
        self.assertNotIn(starting_item, [item.name for item in multiworld.itempool])
        self.assertEqual(
            dict(world.options.start_inventory.value),
            {},
            "the starting character must not be start_inventory",
        )


class TemplateYamlTest(unittest.TestCase):
    def test_template_covers_every_option_and_default(self) -> None:
        path = Path(__file__).resolve().parents[3] / "tools" / "apworld" / "templates" / "bbee.yaml"
        if not path.is_file():
            self.skipTest("player template is not available")
        import yaml

        raw = path.read_text(encoding="utf-8-sig")
        document = yaml.safe_load(raw)
        section = document[data.GAME]
        self.assertEqual(set(section), set(BBeeOptions.type_hints))
        self.assertEqual(section["accessibility"]["full"], 50)
        self.assertEqual(section["difficulty_model"]["normal"], 50)
        self.assertEqual(section["difficulty_model"]["progressive_entropy"], 0)
        self.assertNotIn("forced_max", section["difficulty_model"])
        self.assertNotIn("native_heat", section["difficulty_model"])
        self.assertEqual(section["difficulty_unlock_start"]["extreme"], 50)
        self.assertEqual(section["difficulty_unlock_start"]["advanced"], 0)
        self.assertEqual(section["difficulty_unlock_start"]["normal"], 0)
        self.assertEqual(section["starting_minimum_entropy"][100], 50)
        self.assertEqual(section["starting_minimum_entropy"][50], 0)
        self.assertEqual(section["progressive_entropy_step"][10], 50)
        self.assertEqual(section["progressive_entropy_step"][5], 0)
        self.assertEqual(section["starting_character"]["random"], 50)
        self.assertEqual(section["potential_handling"]["auto_grant"], 50)
        self.assertEqual(section["potential_handling"]["add_to_pool"], 0)
        self.assertEqual(section["trap_percentage"][50], 50)
        self.assertEqual(section["dlc_owned"], [])
        self.assertEqual(section["include_collab_characters"]["true"], 50)

        # Player-facing comments must list the DLC values and explain the
        # difficulty model without internal shorthand.
        for tag in data.DLC_TAGS:
            self.assertIn(tag, raw)
        self.assertNotIn("proxy", raw.lower())
        self.assertIn("50: 50", raw)

        difficulty_block = raw.split("  difficulty_model:", 1)[1].split(
            "  starting_character:", 1
        )[0]
        self.assertIn("Advanced", difficulty_block)
        self.assertIn("Extreme", difficulty_block)
        self.assertIn("from the start", difficulty_block)
        self.assertIn("progressive_entropy", difficulty_block)
        self.assertIn("progressive Entropy", difficulty_block)
        self.assertNotIn("native_heat", difficulty_block)
        self.assertNotIn("forced_max", difficulty_block)
        self.assertNotIn("finished run", difficulty_block)
        self.assertNotIn("50 heat", difficulty_block)
        self.assertNotIn("Master", raw)
        self.assertNotIn("Expert", raw)
        self.assertNotIn("Breed", raw)

        starting_block = raw.split("  starting_character:", 1)[1].split(
            "  trap_percentage:", 1
        )[0]
        self.assertIn("dlc_owned", starting_block)
        self.assertIn("include_collab_characters", starting_block)


class DifficultyUnlocksOptionTest(unittest.TestCase):
    """#108 mode ladder option: optional, default off, progressive_entropy only."""

    def test_default_is_off(self) -> None:
        from worlds.bbee.options import DifficultyUnlocks

        self.assertEqual(DifficultyUnlocks.default, 0)

    def test_on_with_progressive_entropy_is_accepted(self) -> None:
        world = _world(
            1,
            options_for(
                difficulty_model="progressive_entropy", difficulty_unlocks=True
            ),
        )
        self.assertTrue(world.options.difficulty_unlocks.value)

    def test_on_with_normal_model_is_rejected(self) -> None:
        with self.assertRaises(OptionError) as context:
            _world(1, options_for(difficulty_model="normal", difficulty_unlocks=True))
        self.assertIn("difficulty_unlocks", str(context.exception))

    def test_off_with_normal_model_stays_valid(self) -> None:
        world = _world(1, options_for(difficulty_model="normal", difficulty_unlocks=False))
        self.assertFalse(world.options.difficulty_unlocks.value)

    def test_slot_data_publishes_the_flag(self) -> None:
        world = _world(
            1,
            options_for(
                difficulty_model="progressive_entropy", difficulty_unlocks=True
            ),
        )
        payload = slot_data.build_slot_data(world)
        self.assertTrue(payload["options"]["difficulty_unlocks"])


if __name__ == "__main__":
    unittest.main()
