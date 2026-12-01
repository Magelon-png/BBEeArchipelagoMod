"""Player-facing option text and the shipped sample YAML (issues #135, #137)."""

from __future__ import annotations

import re
import unittest
from pathlib import Path

import yaml

from worlds.bbee import data, version
from worlds.bbee.options import (
    BBeeAccessibility,
    BBeeOptions,
    DifficultyModel,
    DlcOwned,
    GoalClearCount,
    GoalCharacterCount,
    GoalMinimumDifficulty,
    GoalMinimumHeat,
    GoalSpecificCharacter,
    IncludeCollabCharacters,
    PotentialHandling,
    StartingCharacter,
    TrapPercentage,
    VictoryCondition,
)

REPO_ROOT = Path(__file__).resolve().parents[3]
TEMPLATE_PATH = REPO_ROOT / "tools" / "apworld" / "templates" / "bbee.yaml"
SAMPLE_PATH = Path(__file__).resolve().parents[1] / "docs" / "bbee-sample.yaml"

# The options whose docstrings are shown on the player options page.
OPTION_CLASSES = {
    "accessibility": BBeeAccessibility,
    "dlc_owned": DlcOwned,
    "include_collab_characters": IncludeCollabCharacters,
    "difficulty_model": DifficultyModel,
    "starting_character": StartingCharacter,
    "potential_handling": PotentialHandling,
    "trap_percentage": TrapPercentage,
    "victory_condition": VictoryCondition,
    "goal_character_count": GoalCharacterCount,
    "goal_specific_character": GoalSpecificCharacter,
    "goal_clear_count": GoalClearCount,
    "goal_minimum_difficulty": GoalMinimumDifficulty,
    "goal_minimum_heat": GoalMinimumHeat,
}

# Vocabulary a player cannot act on: discovery/verification context, data-internal
# fields and ids, and unreleased or internal-only terms.  LEXICON.md keeps the
# existing Master/Expert/Breed guard.
INTERNAL_VOCABULARY: tuple[tuple[str, re.Pattern[str]], ...] = (
    ("discovery reference", re.compile(r"\bdiscovery\b", re.IGNORECASE)),
    ("verification wording", re.compile(r"\bverified on\b", re.IGNORECASE)),
    ("verification date", re.compile(r"\b\d{4}-\d{2}-\d{2}\b")),
    ("data-internal field", re.compile(r"\bunlockType\b", re.IGNORECASE)),
    ("internal slot field", re.compile(r"\bslot_data\b", re.IGNORECASE)),
    ("internal actor id", re.compile(r"\b10\d{4}\b")),
    ("unreleased version", re.compile(r"\bV1\.1\b", re.IGNORECASE)),
    ("roadmap note", re.compile(r"\breserved for\b", re.IGNORECASE)),
    ("internal mode name", re.compile(r"\b(?:Master|Expert)\b")),
    ("internal mode name", re.compile(r"\bBreed\b")),
)


def _template_blocks(text: str):
    """Yield ``(line number, nearest option block, line)`` for a YAML file."""

    block = "file header"
    for number, line in enumerate(text.splitlines(), start=1):
        match = re.match(r"^  ([a-z_]+):", line)
        if match:
            block = match.group(1)
        yield number, block, line


def _violations(text: str) -> list[str]:
    found: list[str] = []
    for number, block, line in _template_blocks(text):
        for label, pattern in INTERNAL_VOCABULARY:
            match = pattern.search(line)
            if match:
                found.append(
                    f"block '{block}' line {number}: {label} "
                    f"({match.group(0)!r}): {line.strip()}"
                )
    return found


def _option_violations(key: str, text: str) -> list[str]:
    violations: list[str] = []
    for label, pattern in INTERNAL_VOCABULARY:
        match = pattern.search(text)
        if match:
            violations.append(
                f"option '{key}' docstring: {label} ({match.group(0)!r})"
            )
    return violations


def _load(path: Path) -> dict:
    return yaml.safe_load(path.read_text(encoding="utf-8-sig"))


class OptionDocstringTextTest(unittest.TestCase):
    """Issue #135: option descriptions must read as player instructions."""

    def test_option_docstrings_avoid_internal_vocabulary(self) -> None:
        self.assertTrue(
            set(OPTION_CLASSES) <= set(BBeeOptions.type_hints),
            "every documented option must be a real BBeeOptions key",
        )
        violations: list[str] = []
        for key, option in OPTION_CLASSES.items():
            violations.extend(_option_violations(key, option.__doc__ or ""))
        self.assertEqual(
            violations,
            [],
            "player-facing option text contains internal vocabulary:\n"
            + "\n".join(violations),
        )


class TemplateAndSampleTextTest(unittest.TestCase):
    """Issue #135/#137: the template and sample comments stay player-facing."""

    def test_template_comments_avoid_internal_vocabulary(self) -> None:
        violations = _violations(TEMPLATE_PATH.read_text(encoding="utf-8"))
        self.assertEqual(
            violations,
            [],
            f"{TEMPLATE_PATH.name} contains internal vocabulary:\n"
            + "\n".join(violations),
        )

    def test_sample_comments_avoid_internal_vocabulary(self) -> None:
        violations = _violations(SAMPLE_PATH.read_text(encoding="utf-8"))
        self.assertEqual(
            violations,
            [],
            f"{SAMPLE_PATH.name} contains internal vocabulary:\n"
            + "\n".join(violations),
        )


class GuardSensitivityTest(unittest.TestCase):
    """Re-introducing removed language must fail and name the offending block."""

    def test_the_guard_rejects_every_internal_token(self) -> None:
        cases = (
            "discovery 21",
            "verified on 2026-11-25",
            "2026-11-25",
            "unlockType=6",
            "slot_data.starting_character",
            "103701",
            "planned for V1.1",
            "reserved for the V1.1 heat lock",
            "the Master mode",
            "the Expert mode",
            "Breed run",
        )
        for token in cases:
            with self.subTest(token=token):
                violations = _violations(f"  accessibility:\n    # {token}\n")
                self.assertTrue(violations, token)
                for violation in violations:
                    self.assertIn("block 'accessibility'", violation)
                    self.assertIn("line 2", violation)

    def test_the_guard_names_the_offending_option_docstring(self) -> None:
        violations = _option_violations(
            "starting_character",
            "The per-slot starting character granted from slot_data.",
        )
        self.assertEqual(len(violations), 1)
        self.assertIn("option 'starting_character' docstring", violations[0])
        self.assertIn("internal slot field", violations[0])

    def test_the_guard_names_the_offending_option_block(self) -> None:
        violations = _violations(
            "BlazBlue Entropy Effect:\n"
            "  dlc_owned:\n"
            "    # This is the player-declared half of discovery 21.\n"
        )
        self.assertEqual(len(violations), 1)
        self.assertIn("block 'dlc_owned'", violations[0])
        self.assertIn("discovery reference", violations[0])


class SampleOptionFileTest(unittest.TestCase):
    """Issue #137: the shipped sample is complete, valid and version-locked."""

    def test_sample_is_a_real_option_file(self) -> None:
        document = _load(SAMPLE_PATH)
        self.assertEqual(document["game"], data.GAME)
        section = document[data.GAME]
        self.assertEqual(set(section), set(BBeeOptions.type_hints))
        for key, option in BBeeOptions.type_hints.items():
            with self.subTest(option=key):
                option.from_any(section[key])

        self.assertEqual(section["accessibility"], "full")
        self.assertEqual(section["dlc_owned"], ["Rachel", "Hazama"])
        self.assertIs(section["include_collab_characters"], True)
        self.assertEqual(section["difficulty_model"], "normal")
        self.assertEqual(section["starting_character"], "random")
        self.assertEqual(section["potential_handling"], "auto_grant")
        self.assertEqual(section["trap_percentage"], 50)
        self.assertEqual(section["victory_condition"], "distinct_characters")
        self.assertEqual(section["goal_character_count"], 3)
        self.assertEqual(section["goal_specific_character"], "random")
        self.assertEqual(section["goal_clear_count"], 3)
        self.assertEqual(section["goal_minimum_difficulty"], "any")
        self.assertEqual(section["goal_minimum_heat"], 0)
        self.assertIs(section["death_link"], False)

    def test_requires_versions_match_the_world(self) -> None:
        for path in (SAMPLE_PATH, TEMPLATE_PATH):
            with self.subTest(file=path.name):
                document = _load(path)
                self.assertEqual(
                    document["requires"]["version"], version.MINIMUM_AP_VERSION
                )
                self.assertEqual(
                    document["requires"]["game"][data.GAME], version.WORLD_VERSION
                )

    def test_sample_and_template_agree_on_keys_and_chosen_values(self) -> None:
        sample = _load(SAMPLE_PATH)[data.GAME]
        template = _load(TEMPLATE_PATH)[data.GAME]
        self.assertEqual(set(sample), set(BBeeOptions.type_hints))
        self.assertEqual(set(template), set(BBeeOptions.type_hints))

        for key, option in BBeeOptions.type_hints.items():
            with self.subTest(option=key):
                raw = template[key]
                if isinstance(raw, dict) and option.supports_weighting:
                    chosen = [name for name, weight in raw.items() if weight]
                    self.assertEqual(
                        len(chosen), 1, f"{key} is ambiguous in the template: {raw}"
                    )
                    self.assertEqual(
                        option.from_any(chosen[0]).value,
                        option.from_any(sample[key]).value,
                        f"sample and template disagree on the chosen value for '{key}'",
                    )
                else:
                    # List/inventory options are a concrete example in the sample
                    # and an empty default in the template; both must be valid.
                    option.from_any(raw)
                    option.from_any(sample[key])


if __name__ == "__main__":
    unittest.main()
