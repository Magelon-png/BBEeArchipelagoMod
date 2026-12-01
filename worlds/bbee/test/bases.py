"""Shared test bases for the BBEe world."""

from __future__ import annotations

from test.bases import WorldTestBase

from worlds.bbee import data

ALL_DLC = set(data.DLC_TAGS)


def options_for(
    *,
    dlc_owned: set[str] = ALL_DLC,
    include_collab_characters: bool = True,
    difficulty_model: str = "normal",
    accessibility: str = "full",
    starting_character: int | str = "random",
    potential_handling: str = "auto_grant",
    trap_percentage: int = 50,
) -> dict[str, object]:
    return {
        "dlc_owned": dlc_owned,
        "include_collab_characters": include_collab_characters,
        "difficulty_model": difficulty_model,
        "accessibility": accessibility,
        "starting_character": starting_character,
        "potential_handling": potential_handling,
        "trap_percentage": trap_percentage,
    }


class BBeeTestBase(WorldTestBase):
    """N=17, full accessibility, normal difficulty; the world's default test shape."""

    game = data.GAME
    options = options_for()


class BBeeN15TestBase(BBeeTestBase):
    options = options_for(dlc_owned={"Hazama", "Bullet"})


class BBeeN13TestBase(BBeeTestBase):
    options = options_for(dlc_owned=set())
