"""Option groups and cross-option dependency descriptions (issue #168)."""

from __future__ import annotations

import unittest
from pathlib import Path

from Options import DeathLink, OptionGroup, ProgressionBalancing

from worlds.bbee.options import (
    BBeeAccessibility,
    BBeeOptions,
    CharacterCount,
    CharacterList,
    CharacterSelection,
    DifficultyModel,
    DifficultyUnlocks,
    DlcOwned,
    GoalCharacterCount,
    GoalClearCount,
    GoalMinimumDifficulty,
    GoalMinimumHeat,
    GoalSpecificCharacter,
    IncludeCollabCharacters,
    PotentialHandling,
    ProgressiveEntropyStep,
    StartingCharacter,
    StartingMinimumEntropy,
    TrapPercentage,
    VictoryCondition,
)
from worlds.bbee.world import BbEeWebWorld, BbEeWorld

REPO_ROOT = Path(__file__).resolve().parents[3]
OPTIONS_DOC = REPO_ROOT / "docs" / "reference" / "51-apworld-options.md"

CUSTOM_OPTIONS = {
    DlcOwned,
    IncludeCollabCharacters,
    CharacterSelection,
    CharacterCount,
    CharacterList,
    DifficultyModel,
    DifficultyUnlocks,
    StartingMinimumEntropy,
    ProgressiveEntropyStep,
    StartingCharacter,
    PotentialHandling,
    VictoryCondition,
    GoalCharacterCount,
    GoalSpecificCharacter,
    GoalClearCount,
    GoalMinimumDifficulty,
    GoalMinimumHeat,
    TrapPercentage,
}

# dependent option -> (controlling option, values that must be named in the docstring)
DEPENDENCIES = (
    (DifficultyUnlocks, DifficultyModel, ("progressive_entropy", "normal")),
    (StartingMinimumEntropy, DifficultyModel, ("progressive_entropy", "normal")),
    (ProgressiveEntropyStep, DifficultyModel, ("progressive_entropy", "normal")),
    (GoalCharacterCount, VictoryCondition, ("distinct_characters",)),
    (GoalSpecificCharacter, VictoryCondition, ("specific_character",)),
    (GoalClearCount, VictoryCondition, ("total_clears",)),
)


class OptionGroupsTest(unittest.TestCase):
    def test_group_metadata_is_on_the_web_world(self) -> None:
        self.assertIsInstance(BbEeWorld.web, BbEeWebWorld)
        self.assertNotIn("option_groups", BbEeWorld.__dict__)
        self.assertIsInstance(BbEeWorld.web.option_groups, list)
        self.assertTrue(BbEeWorld.web.option_groups)
        for group in BbEeWorld.web.option_groups:
            self.assertIsInstance(group, OptionGroup)
            self.assertTrue(group.name)
            self.assertTrue(group.options, f"group {group.name!r} is empty")

    def test_group_names_are_unique_and_not_prebuilt(self) -> None:
        names = [group.name for group in BbEeWorld.web.option_groups]
        self.assertEqual(len(names), len(set(names)))
        self.assertNotIn("Game Options", names)
        # The WebWorldRegister appends the standard item/location group.
        self.assertIn("Item & Location Options", names)

    def test_every_custom_option_is_grouped_exactly_once(self) -> None:
        custom_groups = [
            group
            for group in BbEeWorld.web.option_groups
            if group.name != "Item & Location Options"
        ]
        grouped = [option for group in custom_groups for option in group.options]
        self.assertEqual(len(grouped), len(set(grouped)), "an option is in two groups")
        self.assertEqual(set(grouped), CUSTOM_OPTIONS)

    def test_groups_reference_real_option_classes(self) -> None:
        known = set(BBeeOptions.type_hints.values())
        custom_groups = [
            group
            for group in BbEeWorld.web.option_groups
            if group.name != "Item & Location Options"
        ]
        for group in custom_groups:
            for option in group.options:
                self.assertIn(option, known, f"{option} is not a BBeeOptions field")

    def test_standard_options_stay_in_the_common_sections(self) -> None:
        grouped = {
            option
            for group in BbEeWorld.web.option_groups
            if group.name != "Item & Location Options"
            for option in group.options
        }
        for option in (BBeeAccessibility, DeathLink, ProgressionBalancing):
            self.assertNotIn(option, grouped)


class OptionDependencyTextTest(unittest.TestCase):
    def test_each_dependent_docstring_names_its_controller_and_value(self) -> None:
        for dependent, controller, values in DEPENDENCIES:
            with self.subTest(option=dependent.__name__):
                text = dependent.__doc__ or ""
                self.assertIn(controller.display_name, text)
                for value in values:
                    self.assertIn(value, text)

    def test_docs_matrix_names_every_dependency(self) -> None:
        text = OPTIONS_DOC.read_text(encoding="utf-8")
        section = text.split("### Cross-option dependencies", 1)
        self.assertEqual(len(section), 2, "the options doc has no dependency section")
        matrix = section[1].split("### Difficulty model", 1)[0]
        for dependent, controller, _ in DEPENDENCIES:
            with self.subTest(option=dependent.__name__):
                field = next(
                    key
                    for key, option in BBeeOptions.type_hints.items()
                    if option is dependent
                )
                controller_field = next(
                    key
                    for key, option in BBeeOptions.type_hints.items()
                    if option is controller
                )
                self.assertIn(f"| `{field}` | `{controller_field}` |", matrix)


if __name__ == "__main__":
    unittest.main()
