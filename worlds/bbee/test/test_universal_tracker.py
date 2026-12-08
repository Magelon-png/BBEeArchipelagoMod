"""YAML-less Universal Tracker acceptance (issue #59).

Discovery 37 defines the contract: UT regenerates the world with an empty YAML
and a ``multiworld.re_gen_passthrough`` payload built from ``slot_data``.  These
tests prove that contract without launching UT:

* **Passthrough equivalence** — generate the real seed, take the world's
  ``slot_data``, generate a second multiworld the way UT does (default options,
  no YAML, passthrough payload) and assert the same starting actor, the same
  entitled actors and the same sphere-by-sphere placement mapping.  A missed
  restore in ``generate_early``/``restore_slot_data`` shows up as a divergence.
* **Unknown-id loud failure** — a payload that drifted (unknown item id, unknown
  location id, retired option value) must raise ``SlotDataError`` during
  ``generate_early``; UT surfaces that as a generation error instead of a
  silently wrong tracker.

``tools/apworld/run_ut_tests.py`` runs the same comparison against a real
Universal Tracker checkout; this module is the fast, dependency-free half.
"""

from __future__ import annotations

import copy
import json
import unittest
from functools import lru_cache

from Fill import distribute_items_restrictive
from test.general import gen_steps, setup_multiworld
from worlds.AutoWorld import call_all

from worlds.bbee import data, slot_data
from worlds.bbee.world import BbEeWorld

from .bases import ALL_DLC, options_for

# The three entitlement shapes from bases.py: all DLC / Hazama+Bullet / none,
# collab on.  Both accessibility modes are generated, because ``restore_slot_data``
# must restore it too (the empty YAML defaults to ``minimal``).
ENTITLEMENT_SHAPES = (
    (17, ALL_DLC),
    (15, {"Hazama", "Bullet"}),
    (13, set()),
)
ACCESSIBILITY_MODES = ("full", "minimal")
SEEDS = (1, 2)


def _generate_normal(seed: int, options: dict[str, object]) -> object:
    """A real seed: YAML options + item creation + fill + spheres."""

    multiworld = setup_multiworld(BbEeWorld, seed=seed, options=options)
    distribute_items_restrictive(multiworld)
    call_all(multiworld, "post_fill")
    call_all(multiworld, "finalize_multiworld")
    return multiworld


def _generate_passthrough(seed: int, payload: dict) -> object:
    """The Universal Tracker path: no YAML, options default, ``re_gen_passthrough``.

    ``options={}`` is what an empty player YAML produces: ``minimal``
    accessibility, no DLC owned, collab on, 50% traps, ``random`` starting
    character.  Every value that must survive is therefore proven to come from
    ``slot_data`` and not from the option defaults.
    """

    multiworld = setup_multiworld(BbEeWorld, steps=(), seed=seed, options={})
    multiworld.re_gen_passthrough = {data.GAME: payload}
    # UT sets this before generating (discovery 37 §1.2).  The world does not
    # branch on it today, but the passthrough tests must mirror UT's setup.
    multiworld.generation_is_fake = True
    for step in gen_steps:
        call_all(multiworld, step)
    distribute_items_restrictive(multiworld)
    call_all(multiworld, "post_fill")
    call_all(multiworld, "finalize_multiworld")
    return multiworld


def _wire_payload(multiworld) -> dict:
    """``slot_data`` exactly as the server ships it: JSON round-tripped."""

    return json.loads(json.dumps(multiworld.worlds[1].fill_slot_data()))


@lru_cache(maxsize=None)
def _pair(n: int, accessibility: str, seed: int):
    """(normal multiworld, passthrough multiworld, payload) for one config.

    Cached so every test method iterates the same 12 pairs instead of
    regenerating them; the multiworlds are only read afterwards.
    """

    dlc_owned = dict(ENTITLEMENT_SHAPES)[n]
    options = options_for(dlc_owned=dlc_owned, accessibility=accessibility)
    normal = _generate_normal(seed, options)
    payload = _wire_payload(normal)
    passthrough = _generate_passthrough(seed, payload)
    return normal, passthrough, payload


@lru_cache(maxsize=None)
def _passthrough_with_other_seed(n: int, accessibility: str, source_seed: int):
    """A passthrough world generated from a different seed than the real seed.

    UT never learns the server's numeric seed, so the world definition must not
    depend on it.  Only placement can (the fill is seeded), so this pair is used
    to compare the definition, not the spheres.
    """

    dlc_owned = dict(ENTITLEMENT_SHAPES)[n]
    normal = _generate_normal(
        source_seed, options_for(dlc_owned=dlc_owned, accessibility=accessibility)
    )
    payload = _wire_payload(normal)
    passthrough = _generate_passthrough(source_seed + 1, payload)
    return normal, passthrough, payload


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
    """Ordered (sphere index, location name, item name) mapping.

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


def _definition(multiworld) -> dict[str, object]:
    """Everything the world defines before the fill: proof of seed independence."""

    world = multiworld.worlds[1]
    return {
        "starting_actor": world.starting_actor,
        "included_actors": list(world.included_actors),
        "placed_characters": list(world.placed_characters),
        "dlc_characters": list(world.dlc_characters),
        "region_names": sorted(region.name for region in multiworld.get_regions(1)),
        "location_names": sorted(location.name for location in multiworld.get_locations(1)),
        "item_pool": sorted(item.name for item in multiworld.itempool),
        "early_items": dict(sorted(multiworld.early_items[1].items())),
        "precollected": [
            (item.name, item.code) for item in multiworld.precollected_items[1]
        ],
        "options": {
            "accessibility": world.options.accessibility.current_key,
            "difficulty_model": world.options.difficulty_model.current_key,
            "dlc_owned": sorted(world.options.dlc_owned.value),
            "include_collab_characters": int(world.options.include_collab_characters.value),
            "character_selection": world.options.character_selection.current_key,
            "character_count": int(world.options.character_count.value),
            "character_list": sorted(world.options.character_list.value),
            "trap_percentage": int(world.options.trap_percentage.value),
            "starting_character": int(world.options.starting_character.value),
        },
    }


class PassthroughEquivalenceTest(unittest.TestCase):
    """A YAML-less regeneration must equal the real generation."""

    def test_starting_character_and_included_actors_match(self) -> None:
        for n, _ in ENTITLEMENT_SHAPES:
            for accessibility in ACCESSIBILITY_MODES:
                for seed in SEEDS:
                    with self.subTest(n=n, accessibility=accessibility, seed=seed):
                        normal, passthrough, _ = _pair(n, accessibility, seed)
                        source, regenerated = normal.worlds[1], passthrough.worlds[1]
                        self.assertEqual(
                            regenerated.starting_actor, source.starting_actor
                        )
                        self.assertEqual(
                            regenerated.included_actors, source.included_actors
                        )
                        self.assertEqual(
                            regenerated.placed_characters, source.placed_characters
                        )
                        self.assertEqual(
                            regenerated.dlc_characters, source.dlc_characters
                        )
                        self.assertEqual(len(regenerated.included_actors), n)

    def test_passthrough_restores_options_ignoring_the_yaml_defaults(self) -> None:
        # The passthrough worlds are built with an empty option dict (empty
        # YAML), so a value that matches can only come from slot_data.
        for n, dlc_owned in ENTITLEMENT_SHAPES:
            for accessibility in ACCESSIBILITY_MODES:
                for seed in SEEDS:
                    with self.subTest(n=n, accessibility=accessibility, seed=seed):
                        normal, passthrough, payload = _pair(n, accessibility, seed)
                        world = passthrough.worlds[1]
                        self.assertEqual(world.options.accessibility.current_key, accessibility)
                        self.assertEqual(world.options.difficulty_model.current_key, "normal")
                        self.assertEqual(world.options.dlc_owned.value, dlc_owned)
                        self.assertEqual(
                            int(world.options.include_collab_characters.value), 1
                        )
                        self.assertEqual(
                            int(world.options.trap_percentage.value),
                            payload["options"]["trap_percentage"],
                        )
                        self.assertEqual(
                            world.options.character_selection.current_key,
                            payload["options"]["character_selection"],
                        )
                        self.assertEqual(
                            int(world.options.character_count.value),
                            payload["options"]["character_count"],
                        )
                        self.assertEqual(
                            sorted(world.options.character_list.value),
                            payload["options"]["character_list"],
                        )
                        self.assertEqual(
                            int(world.options.starting_character.value),
                            payload["starting_character"],
                        )

    def test_sphere_sizes_match(self) -> None:
        for n, _ in ENTITLEMENT_SHAPES:
            for accessibility in ACCESSIBILITY_MODES:
                for seed in SEEDS:
                    with self.subTest(n=n, accessibility=accessibility, seed=seed):
                        normal, passthrough, _ = _pair(n, accessibility, seed)
                        self.assertEqual(
                            _sphere_sizes(passthrough), _sphere_sizes(normal)
                        )

    def test_placement_mapping_matches_sphere_by_sphere(self) -> None:
        for n, _ in ENTITLEMENT_SHAPES:
            for accessibility in ACCESSIBILITY_MODES:
                for seed in SEEDS:
                    with self.subTest(n=n, accessibility=accessibility, seed=seed):
                        normal, passthrough, _ = _pair(n, accessibility, seed)
                        expected = _placements(normal)
                        actual = _placements(passthrough)
                        self.assertEqual(len(actual), len(expected))
                        self.assertEqual(actual, expected)

    def test_definition_does_not_depend_on_the_seed(self) -> None:
        # UT does not know the server's seed; only the fill may consume it.
        for n, _ in ENTITLEMENT_SHAPES:
            for accessibility in ACCESSIBILITY_MODES:
                for seed in SEEDS:
                    with self.subTest(n=n, accessibility=accessibility, seed=seed):
                        normal, passthrough, _ = _passthrough_with_other_seed(
                            n, accessibility, seed
                        )
                        self.assertEqual(_definition(passthrough), _definition(normal))

    def test_starting_character_is_a_code_none_event_in_both_paths(self) -> None:
        for n, _ in ENTITLEMENT_SHAPES:
            for accessibility in ACCESSIBILITY_MODES:
                for seed in SEEDS:
                    with self.subTest(n=n, accessibility=accessibility, seed=seed):
                        normal, passthrough, payload = _pair(n, accessibility, seed)
                        expected_name = data.CHARACTER_ITEM_BY_ACTOR[
                            passthrough.worlds[1].starting_actor
                        ].name
                        for multiworld in (normal, passthrough):
                            precollected = multiworld.precollected_items[1]
                            self.assertEqual(
                                [(item.name, item.code) for item in precollected],
                                [(expected_name, None)],
                            )
                        # Never placed: the pool is the other N-1 actors.
                        pool_names = {item.name for item in passthrough.itempool}
                        self.assertNotIn(expected_name, pool_names)
                        self.assertEqual(
                            payload["starting_character"],
                            passthrough.worlds[1].starting_actor,
                        )

    def test_payload_survives_the_json_wire(self) -> None:
        for n, _ in ENTITLEMENT_SHAPES:
            for seed in SEEDS:
                with self.subTest(n=n, seed=seed):
                    _, _, payload = _pair(n, "full", seed)
                    self.assertEqual(json.loads(json.dumps(payload)), payload)
                    slot_data.validate_slot_data(payload)


class UnknownPassthroughPayloadTest(unittest.TestCase):
    """A drifted payload must fail generation loudly, never track silently."""

    @classmethod
    def setUpClass(cls) -> None:
        multiworld = setup_multiworld(
            BbEeWorld, steps=("generate_early",), seed=1, options=options_for()
        )
        cls.payload = json.loads(json.dumps(multiworld.worlds[1].fill_slot_data()))

    def _broken(self, mutate) -> dict:
        broken = copy.deepcopy(self.payload)
        mutate(broken)
        return broken

    def _generate_early_with(self, payload: dict) -> None:
        multiworld = setup_multiworld(BbEeWorld, steps=(), seed=7, options={})
        multiworld.re_gen_passthrough = {data.GAME: payload}
        multiworld.generation_is_fake = True
        call_all(multiworld, "generate_early")

    def _assert_loud(self, payload: dict, field: str) -> None:
        with self.assertRaises(slot_data.SlotDataError) as caught:
            self._generate_early_with(payload)
        self.assertIn(field, str(caught.exception))
        # The standalone validator is the other entry point and must agree.
        with self.assertRaises(slot_data.SlotDataError):
            slot_data.validate_slot_data(payload)

    def test_unknown_item_id_fails_generation(self) -> None:
        payload = self._broken(
            lambda broken: broken["item_ids"].__setitem__("6999999", "bbee_retired_item")
        )
        self._assert_loud(payload, "item_ids")

    def test_unknown_location_id_fails_generation(self) -> None:
        payload = self._broken(
            lambda broken: broken["location_ids"].__setitem__(
                "6399999", "bbee_retired_location"
            )
        )
        self._assert_loud(payload, "location_ids")

    def test_retired_native_heat_option_fails_generation(self) -> None:
        payload = self._broken(
            lambda broken: broken["options"].__setitem__("difficulty_model", "native_heat")
        )
        self._assert_loud(payload, "options.difficulty_model")

    def test_reserved_forced_max_option_fails_generation(self) -> None:
        payload = self._broken(
            lambda broken: broken["options"].__setitem__("difficulty_model", "forced_max")
        )
        self._assert_loud(payload, "options.difficulty_model")

    def test_progressive_entropy_is_restored(self) -> None:
        # #126: the 2.1.0 value is trackable from slot_data alone. It is logic-neutral,
        # so the normal payload with the value swapped must regenerate the same world.
        def to_progressive(broken):
            broken["options"]["difficulty_model"] = "progressive_entropy"
            # 4.0.0 normal payloads publish 0; the progressive default is 100/10 -> 10.
            broken["options"]["progressive_entropy_items"] = 10

        payload = self._broken(to_progressive)
        slot_data.validate_slot_data(payload)
        multiworld = setup_multiworld(BbEeWorld, steps=(), seed=7, options={})
        multiworld.re_gen_passthrough = {data.GAME: payload}
        multiworld.generation_is_fake = True
        call_all(multiworld, "generate_early")
        self.assertEqual(
            multiworld.worlds[1].options.difficulty_model.current_key,
            "progressive_entropy",
        )

    def test_unknown_accessibility_option_fails_generation(self) -> None:
        payload = self._broken(
            lambda broken: broken["options"].__setitem__("accessibility", "everything")
        )
        self._assert_loud(payload, "options.accessibility")

    def test_changed_item_key_fails_generation(self) -> None:
        payload = self._broken(
            lambda broken: broken["item_ids"].__setitem__("6200002", "bbee_wrong_key")
        )
        self._assert_loud(payload, "item_ids")

    def test_unknown_starting_character_fails_generation(self) -> None:
        payload = self._broken(lambda broken: broken.__setitem__("starting_character", 999999))
        self._assert_loud(payload, "starting_character")

    def test_version_drift_fails_generation(self) -> None:
        payload = self._broken(lambda broken: broken.__setitem__("world_version", "0.0.0"))
        self._assert_loud(payload, "world_version")

    def test_a_valid_payload_still_generates(self) -> None:
        # Positive control: the same helper and the same empty options succeed
        # with the untouched payload.
        self._generate_early_with(copy.deepcopy(self.payload))


if __name__ == "__main__":
    unittest.main()
