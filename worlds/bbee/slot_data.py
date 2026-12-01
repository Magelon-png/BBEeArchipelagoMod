"""The ``slot_data`` contract shared by the world, the mod and Universal Tracker.

``slot_data`` is the only wire contract between the generated seed and the game
client.  It is deliberately built and validated in one place so a missing or
mistyped field fails a test instead of a live session.

Drift rules (discovery 23 §10, discovery 24 §9, discovery 37 §4):

* ``schema_version`` is the ``slot_data`` shape version.
* ``world_version`` is the apworld release; Universal Tracker regenerates with
  the installed world and must refuse a different version.
* ``catalog_version`` changes when ids/keys are appended or a game-table
  rebalance changes the catalog.  Retired ids and keys are never reused.
* ``item_ids`` / ``location_ids`` are numeric id -> canonical key maps.  They are
  complete and reversible: the mod maps an incoming id through them and never
  guesses a number.
* ``item_keys`` / ``location_keys`` are the name fallbacks documented in
  discovery 23 §10.1.
* Unknown server items are recorded by the mod's ledger as unmapped items and
  the cursor advances; unknown server locations are caught at connect with
  ``server checked ∪ missing`` vs ``location_ids``.
"""

from __future__ import annotations

import json
from collections.abc import Mapping
from typing import Any

from . import data, items, version

OPTION_FIELDS = (
    "accessibility",
    "difficulty_model",
    "difficulty_unlocks",
    "starting_minimum_entropy",
    "progressive_entropy_step",
    "progressive_entropy_items",
    "include_collab_characters",
    "dlc_owned",
    "death_link",
    "potential_handling",
    "trap_percentage",
    "victory_condition",
    "goal_character_count",
    "goal_specific_character",
    "goal_clear_count",
    "goal_minimum_difficulty",
    "goal_minimum_heat",
)

ACCESSIBILITY_KEYS = frozenset({"full", "minimal"})
DIFFICULTY_MODEL_KEYS = frozenset({"normal", "progressive_entropy"})
POTENTIAL_HANDLING_KEYS = frozenset({"add_to_pool", "auto_grant"})
VICTORY_CONDITION_KEYS = frozenset(
    {"distinct_characters", "specific_character", "total_clears"}
)
GOAL_DIFFICULTY_KEYS = frozenset({"any", "normal", "advanced", "extreme"})

REQUIRED_FIELDS = (
    "schema_version",
    "world_version",
    "catalog_version",
    "starting_character",
    "characters",
    "dlc_characters",
    "death_link",
    "options",
    "item_ids",
    "item_keys",
    "location_ids",
    "location_keys",
    "trap_items",
    "zone_access_items",
)


class SlotDataError(ValueError):
    """The slot data is missing, mistyped or incompatible with this world."""


def _expected_item_ids() -> dict[str, str]:
    return {str(item.item_id): item.key for item in data.ITEM_DEFS}


def _expected_item_keys() -> dict[str, str]:
    return {item.name: item.key for item in data.ITEM_DEFS}


def _expected_location_ids() -> dict[str, str]:
    return {str(loc.location_id): loc.key for loc in data.LOCATION_DEFS}


def _expected_location_keys() -> dict[str, str]:
    return {loc.name: loc.key for loc in data.LOCATION_DEFS}


def _expected_trap_items() -> dict[str, str]:
    return {item.name: item.key for item in data.TRAP_ITEMS}


def _expected_zone_access_items() -> dict[str, str]:
    # The field shape stays zone 2..6 -> item key (#140); every zone maps to the
    # one Progressive Zone Access item, so the payload has no schema change.
    return {
        str(zone): data.PROGRESSIVE_ZONE_ACCESS_ITEM.key
        for zone in data.ZONES
        if zone != 1
    }


def build_slot_data(world: Any) -> dict[str, Any]:
    """Build the complete, JSON-serializable slot data for one generated slot."""

    options = world.options
    starting_minimum, entropy_step, regulator_copies = items.heat_regulator_settings(world)
    return {
        "schema_version": version.SCHEMA_VERSION,
        "world_version": version.WORLD_VERSION,
        "catalog_version": version.CATALOG_VERSION,
        "starting_character": int(world.starting_actor),
        "characters": sorted(int(actor) for actor in world.placed_characters),
        "dlc_characters": sorted(int(actor) for actor in world.dlc_characters),
        "death_link": bool(options.death_link.value),
        "options": {
            "accessibility": options.accessibility.current_key,
            "difficulty_model": options.difficulty_model.current_key,
            "difficulty_unlocks": bool(options.difficulty_unlocks.value),
            "starting_minimum_entropy": starting_minimum,
            "progressive_entropy_step": entropy_step,
            "progressive_entropy_items": regulator_copies,
            "include_collab_characters": bool(options.include_collab_characters.value),
            "dlc_owned": sorted(options.dlc_owned.value),
            "death_link": bool(options.death_link.value),
            "potential_handling": options.potential_handling.current_key,
            "trap_percentage": int(options.trap_percentage.value),
            "victory_condition": options.victory_condition.current_key,
            "goal_character_count": int(options.goal_character_count.value),
            "goal_specific_character": int(world.goal_actor),
            "goal_clear_count": int(options.goal_clear_count.value),
            "goal_minimum_difficulty": options.goal_minimum_difficulty.current_key,
            "goal_minimum_heat": int(options.goal_minimum_heat.value),
        },
        "item_ids": _expected_item_ids(),
        "item_keys": _expected_item_keys(),
        "location_ids": _expected_location_ids(),
        "location_keys": _expected_location_keys(),
        "trap_items": _expected_trap_items(),
        "zone_access_items": _expected_zone_access_items(),
    }


def _require_exact_type(value: Any, expected: type, field: str) -> None:
    # bool is an int subclass; slot_data must not silently accept True for 1.
    if type(value) is not expected:
        raise SlotDataError(f"{field}: expected {expected.__name__}, got {type(value).__name__}")


def _require_keys(mapping: Any, required: tuple[str, ...] | frozenset[str], field: str) -> None:
    if not isinstance(mapping, Mapping):
        raise SlotDataError(f"{field}: expected an object, got {type(mapping).__name__}")
    missing = sorted(set(required) - set(mapping))
    if missing:
        raise SlotDataError(f"{field}: missing {missing}")
    extra = sorted(set(mapping) - set(required))
    if extra:
        raise SlotDataError(f"{field}: unexpected {extra}")


def _require_int_list(value: Any, field: str) -> list[int]:
    if not isinstance(value, list):
        raise SlotDataError(f"{field}: expected a list, got {type(value).__name__}")
    for entry in value:
        if type(entry) is not int:
            raise SlotDataError(f"{field}: expected integer entries, got {type(entry).__name__}")
    if len(value) != len(set(value)):
        raise SlotDataError(f"{field}: duplicate entries")
    return value


def _require_exact_map(value: Any, expected: dict[str, str], field: str) -> None:
    if not isinstance(value, Mapping):
        raise SlotDataError(f"{field}: expected an object, got {type(value).__name__}")
    if dict(value) != expected:
        missing = sorted(set(expected) - set(value))
        extra = sorted(set(value) - set(expected))
        changed = sorted(
            key for key in set(expected) & set(value) if value[key] != expected[key]
        )
        raise SlotDataError(
            f"{field}: map mismatch (missing={missing[:5]}, extra={extra[:5]}, changed={changed[:5]})"
        )


def validate_slot_data(slot_data: Any) -> None:
    """Validate the complete contract and raise :class:`SlotDataError` on drift."""

    if not isinstance(slot_data, Mapping):
        raise SlotDataError(f"slot_data: expected an object, got {type(slot_data).__name__}")
    _require_keys(slot_data, REQUIRED_FIELDS, "slot_data")

    _require_exact_type(slot_data["schema_version"], int, "schema_version")
    _require_exact_type(slot_data["catalog_version"], int, "catalog_version")
    _require_exact_type(slot_data["world_version"], str, "world_version")

    if slot_data["schema_version"] != version.SCHEMA_VERSION:
        raise SlotDataError(
            f"schema_version: expected {version.SCHEMA_VERSION}, got {slot_data['schema_version']}"
        )
    if slot_data["world_version"] != version.WORLD_VERSION:
        raise SlotDataError(
            f"world_version: expected {version.WORLD_VERSION!r}, got {slot_data['world_version']!r}"
        )
    if slot_data["catalog_version"] != version.CATALOG_VERSION:
        raise SlotDataError(
            f"catalog_version: expected {version.CATALOG_VERSION}, got {slot_data['catalog_version']}"
        )

    _require_exact_type(slot_data["starting_character"], int, "starting_character")
    starting = slot_data["starting_character"]
    if starting not in data.ACTOR_SET:
        raise SlotDataError(f"starting_character: {starting} is not a known actor")

    characters = _require_int_list(slot_data["characters"], "characters")
    if starting in characters:
        raise SlotDataError("characters: must not contain starting_character")
    for actor in characters:
        if actor not in data.ACTOR_SET:
            raise SlotDataError(f"characters: {actor} is not a known actor")

    dlc_characters = _require_int_list(slot_data["dlc_characters"], "dlc_characters")
    for actor in dlc_characters:
        if actor not in data.DLC_ACTORS:
            raise SlotDataError(f"dlc_characters: {actor} is not a DLC actor")

    _require_exact_type(slot_data["death_link"], bool, "death_link")

    options = slot_data["options"]
    _require_keys(options, OPTION_FIELDS, "options")

    accessibility = options["accessibility"]
    _require_exact_type(accessibility, str, "options.accessibility")
    if accessibility not in ACCESSIBILITY_KEYS:
        raise SlotDataError(f"options.accessibility: unexpected {accessibility!r}")

    difficulty = options["difficulty_model"]
    _require_exact_type(difficulty, str, "options.difficulty_model")
    if difficulty not in DIFFICULTY_MODEL_KEYS:
        raise SlotDataError(f"options.difficulty_model: unexpected {difficulty!r}")

    difficulty_unlocks = options["difficulty_unlocks"]
    _require_exact_type(difficulty_unlocks, bool, "options.difficulty_unlocks")

    starting_minimum = options["starting_minimum_entropy"]
    _require_exact_type(starting_minimum, int, "options.starting_minimum_entropy")
    if not 0 <= starting_minimum <= 100:
        raise SlotDataError(
            f"options.starting_minimum_entropy: {starting_minimum} is outside 0..100"
        )

    entropy_step = options["progressive_entropy_step"]
    _require_exact_type(entropy_step, int, "options.progressive_entropy_step")
    if entropy_step not in (5, 10):
        raise SlotDataError(
            f"options.progressive_entropy_step: unexpected {entropy_step!r}"
        )

    regulator_copies = options["progressive_entropy_items"]
    _require_exact_type(regulator_copies, int, "options.progressive_entropy_items")
    expected_copies = (
        0 if starting_minimum <= 0 else (starting_minimum + entropy_step - 1) // entropy_step
    )
    if regulator_copies != expected_copies:
        raise SlotDataError(
            "options.progressive_entropy_items: "
            f"expected {expected_copies}, got {regulator_copies}"
        )

    potential_handling = options["potential_handling"]
    _require_exact_type(potential_handling, str, "options.potential_handling")
    if potential_handling not in POTENTIAL_HANDLING_KEYS:
        raise SlotDataError(
            f"options.potential_handling: unexpected {potential_handling!r}"
        )

    include_collab = options["include_collab_characters"]
    _require_exact_type(include_collab, bool, "options.include_collab_characters")

    death_link = options["death_link"]
    _require_exact_type(death_link, bool, "options.death_link")
    if death_link != slot_data["death_link"]:
        raise SlotDataError("death_link: options and top-level values disagree")

    dlc_owned = options["dlc_owned"]
    if not isinstance(dlc_owned, list):
        raise SlotDataError("options.dlc_owned: expected a list")
    for tag in dlc_owned:
        if not isinstance(tag, str):
            raise SlotDataError("options.dlc_owned: expected string tags")
        if tag not in data.DLC_TAGS:
            raise SlotDataError(f"options.dlc_owned: unknown tag {tag!r}")
    if len(dlc_owned) != len(set(dlc_owned)):
        raise SlotDataError("options.dlc_owned: duplicate tags")

    trap_percentage = options["trap_percentage"]
    _require_exact_type(trap_percentage, int, "options.trap_percentage")
    if not 0 <= trap_percentage <= 100:
        raise SlotDataError("options.trap_percentage: expected 0..100")

    entitled = data.entitled_actors(set(dlc_owned), include_collab)

    victory_condition = options["victory_condition"]
    _require_exact_type(victory_condition, str, "options.victory_condition")
    if victory_condition not in VICTORY_CONDITION_KEYS:
        raise SlotDataError(
            f"options.victory_condition: unexpected {victory_condition!r}"
        )

    goal_character_count = options["goal_character_count"]
    _require_exact_type(goal_character_count, int, "options.goal_character_count")
    if not 1 <= goal_character_count <= 17:
        raise SlotDataError(
            "options.goal_character_count: "
            f"{goal_character_count} is outside 1..17"
        )
    if (
        victory_condition == "distinct_characters"
        and goal_character_count > len(entitled)
    ):
        raise SlotDataError(
            "options.goal_character_count: "
            f"{goal_character_count} exceeds the {len(entitled)} entitled characters"
        )

    goal_specific_character = options["goal_specific_character"]
    _require_exact_type(
        goal_specific_character, int, "options.goal_specific_character"
    )
    if victory_condition == "specific_character":
        if goal_specific_character not in entitled:
            raise SlotDataError(
                "options.goal_specific_character: "
                f"{goal_specific_character} is not an entitled character"
            )
    elif goal_specific_character != 0:
        raise SlotDataError(
            "options.goal_specific_character: expected 0 unless "
            f"victory_condition is specific_character, got {goal_specific_character}"
        )

    goal_clear_count = options["goal_clear_count"]
    _require_exact_type(goal_clear_count, int, "options.goal_clear_count")
    if not 1 <= goal_clear_count <= 99:
        raise SlotDataError(
            f"options.goal_clear_count: {goal_clear_count} is outside 1..99"
        )

    goal_minimum_difficulty = options["goal_minimum_difficulty"]
    _require_exact_type(
        goal_minimum_difficulty, str, "options.goal_minimum_difficulty"
    )
    if goal_minimum_difficulty not in GOAL_DIFFICULTY_KEYS:
        raise SlotDataError(
            "options.goal_minimum_difficulty: "
            f"unexpected {goal_minimum_difficulty!r}"
        )

    goal_minimum_heat = options["goal_minimum_heat"]
    _require_exact_type(goal_minimum_heat, int, "options.goal_minimum_heat")
    if not 0 <= goal_minimum_heat <= 100:
        raise SlotDataError(
            f"options.goal_minimum_heat: {goal_minimum_heat} is outside 0..100"
        )

    if sorted([starting, *characters]) != entitled:
        raise SlotDataError(
            "characters/starting_character: do not match the entitled actor set "
            f"({sorted([starting, *characters])} != {entitled})"
        )

    expected_dlc = sorted(actor for actor in entitled if actor in data.DLC_ACTORS)
    if sorted(dlc_characters) != expected_dlc:
        raise SlotDataError(
            f"dlc_characters: expected {expected_dlc}, got {sorted(dlc_characters)}"
        )

    _require_exact_map(slot_data["item_ids"], _expected_item_ids(), "item_ids")
    _require_exact_map(slot_data["item_keys"], _expected_item_keys(), "item_keys")
    _require_exact_map(slot_data["location_ids"], _expected_location_ids(), "location_ids")
    _require_exact_map(slot_data["location_keys"], _expected_location_keys(), "location_keys")
    _require_exact_map(slot_data["trap_items"], _expected_trap_items(), "trap_items")
    _require_exact_map(
        slot_data["zone_access_items"], _expected_zone_access_items(), "zone_access_items"
    )

    # JSON is the only wire format.  This also rejects a non-string id key that
    # slipped through a hand-built test fixture.
    try:
        round_trip = json.loads(json.dumps(slot_data))
    except (TypeError, ValueError) as error:  # pragma: no cover - guard only
        raise SlotDataError(f"slot_data is not JSON-serializable: {error}") from error
    if round_trip != dict(slot_data):
        raise SlotDataError("slot_data changes when serialized to JSON")


def restore_slot_data(world: Any, slot_data: Mapping[str, Any]) -> None:
    """Restore options and the per-slot draw from server slot data (UT path)."""

    validate_slot_data(slot_data)

    options = slot_data["options"]
    world.options.accessibility.value = type(world.options.accessibility).options[
        options["accessibility"]
    ]
    world.options.difficulty_model.value = type(world.options.difficulty_model).options[
        options["difficulty_model"]
    ]
    world.options.difficulty_unlocks.value = int(options["difficulty_unlocks"])
    world.options.starting_minimum_entropy.value = int(
        options["starting_minimum_entropy"]
    )
    world.options.progressive_entropy_step.value = int(
        options["progressive_entropy_step"]
    )
    world.options.potential_handling.value = type(
        world.options.potential_handling
    ).options[options["potential_handling"]]
    world.options.victory_condition.value = type(
        world.options.victory_condition
    ).options[options["victory_condition"]]
    world.options.goal_character_count.value = int(options["goal_character_count"])
    world.options.goal_clear_count.value = int(options["goal_clear_count"])
    world.options.goal_minimum_difficulty.value = type(
        world.options.goal_minimum_difficulty
    ).options[options["goal_minimum_difficulty"]]
    world.options.goal_minimum_heat.value = int(options["goal_minimum_heat"])
    world.goal_actor = int(options["goal_specific_character"])
    world.options.goal_specific_character.value = world.goal_actor
    world.options.include_collab_characters.value = int(options["include_collab_characters"])
    world.options.dlc_owned.value = set(options["dlc_owned"])
    world.options.death_link.value = int(options["death_link"])
    world.options.trap_percentage.value = int(options["trap_percentage"])

    world.starting_actor = int(slot_data["starting_character"])
    world.options.starting_character.value = world.starting_actor
    world.placed_characters = list(slot_data["characters"])
    world.dlc_characters = list(slot_data["dlc_characters"])
    world.entitled_actors = sorted([world.starting_actor, *world.placed_characters])
