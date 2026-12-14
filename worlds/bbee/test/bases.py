"""Shared test bases for the BBEe world."""

from __future__ import annotations

from test.bases import WorldTestBase

from worlds.bbee import data

ALL_DLC = set(data.DLC_TAGS)


def options_for(
    *,
    dlc_owned: set[str] = ALL_DLC,
    include_collab_characters: bool = True,
    character_selection: str = "all",
    character_count: int = 17,
    character_list: set[str] | None = None,
    difficulty_model: str = "normal",
    difficulty_unlocks: bool = False,
    starting_minimum_entropy: int = 100,
    progressive_entropy_step: int = 10,
    accessibility: str = "full",
    starting_character: int | str = "random",
    potential_handling: str = "auto_grant",
    trap_percentage: int = 50,
    victory_condition: str = "distinct_characters",
    goal_character_count: int = 3,
    goal_specific_character: int | str = "random",
    goal_clear_count: int = 3,
    goal_minimum_difficulty: str = "any",
    goal_minimum_heat: int = 0,
) -> dict[str, object]:
    return {
        "dlc_owned": dlc_owned,
        "include_collab_characters": include_collab_characters,
        "character_selection": character_selection,
        "character_count": character_count,
        "character_list": character_list if character_list is not None else set(),
        "difficulty_model": difficulty_model,
        "difficulty_unlocks": difficulty_unlocks,
        "starting_minimum_entropy": starting_minimum_entropy,
        "progressive_entropy_step": progressive_entropy_step,
        "accessibility": accessibility,
        "starting_character": starting_character,
        "potential_handling": potential_handling,
        "trap_percentage": trap_percentage,
        "victory_condition": victory_condition,
        "goal_character_count": goal_character_count,
        "goal_specific_character": goal_specific_character,
        "goal_clear_count": goal_clear_count,
        "goal_minimum_difficulty": goal_minimum_difficulty,
        "goal_minimum_heat": goal_minimum_heat,
    }


class BBeeTestBase(WorldTestBase):
    """N=17, full accessibility, normal difficulty; the world's default test shape."""

    game = data.GAME
    options = options_for()


class BBeeN15TestBase(BBeeTestBase):
    options = options_for(dlc_owned={"Hazama", "Bullet"})


class BBeeN13TestBase(BBeeTestBase):
    options = options_for(dlc_owned=set())
