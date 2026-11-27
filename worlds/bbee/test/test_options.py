"""Options, entitled set and starting-character draw (issue #51)."""

from __future__ import annotations

import unittest
from pathlib import Path
from unittest import mock

from Options import OptionError
from test.general import setup_multiworld

from worlds.bbee import data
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
        self.assertEqual(section["accessibility"]["minimal"], 50)
        self.assertEqual(section["difficulty_model"]["normal"], 50)
        self.assertNotIn("forced_max", section["difficulty_model"])
        self.assertEqual(section["starting_character"]["random"], 50)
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
        self.assertNotIn("native_heat", difficulty_block)
        self.assertNotIn("forced_max", difficulty_block)
        self.assertNotIn("finished run", difficulty_block)
        self.assertNotIn("50 heat", difficulty_block)
        self.assertNotIn("Master", raw)
        self.assertNotIn("Expert", raw)

        starting_block = raw.split("  starting_character:", 1)[1].split(
            "  trap_percentage:", 1
        )[0]
        self.assertIn("dlc_owned", starting_block)
        self.assertIn("include_collab_characters", starting_block)


if __name__ == "__main__":
    unittest.main()
