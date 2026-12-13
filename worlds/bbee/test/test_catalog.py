"""Static catalog invariants (issue #50)."""

from __future__ import annotations

import csv
import os
import re
import subprocess
import sys
import unittest
from collections import Counter
from pathlib import Path

from worlds.bbee import data


def _repo_data_dir() -> Path | None:
    configured = os.environ.get("BBEE_DATA_DIR")
    if configured:
        candidate = Path(configured)
        if (candidate / "23-item_catalog.csv").is_file():
            return candidate
    for base in (Path(__file__).resolve().parents[3], Path.cwd()):
        candidate = base / "docs" / "data"
        if (candidate / "23-item_catalog.csv").is_file():
            return candidate
    return None


def _rows(path: Path) -> list[dict[str, str]]:
    with path.open(newline="", encoding="utf-8") as handle:
        return list(csv.DictReader(handle))


class CatalogStaticTest(unittest.TestCase):
    def test_counts_and_names(self) -> None:
        self.assertEqual(len(data.ITEM_DEFS), 244)
        self.assertEqual(len(data.LOCATION_DEFS), 356)
        self.assertEqual(len(data.ITEM_NAME_TO_ID), 244)
        self.assertEqual(len(data.LOCATION_NAME_TO_ID), 356)
        self.assertEqual(len(data.ITEM_BY_KEY), 244)
        self.assertEqual(len(data.LOCATION_BY_KEY), 356)
        self.assertEqual(len(data.ACTORS), 17)
        self.assertEqual(sum(len(v) for v in data.POTENTIAL_ITEMS_BY_ACTOR.values()), 171)
        self.assertEqual(len(data.CRYSTAL_ITEM_BY_ID), 42)
        self.assertEqual(len(data.CRYSTAL_LOCATION), 39)
        self.assertEqual(len(data.MIND_LEVEL_LOCATION), 49)
        self.assertEqual(len(data.ZONE_BOSS_LOCATIONS), 68)

    def test_ids_are_unique_and_in_range(self) -> None:
        item_ids = [item.item_id for item in data.ITEM_DEFS]
        location_ids = [loc.location_id for loc in data.LOCATION_DEFS]
        self.assertEqual(len(item_ids), len(set(item_ids)))
        self.assertEqual(len(location_ids), len(set(location_ids)))
        self.assertTrue(all(6_200_000 <= value < 6_300_000 for value in item_ids))
        self.assertTrue(all(6_300_000 <= value < 6_400_000 for value in location_ids))

    def test_maps_are_reversible(self) -> None:
        self.assertEqual(
            {value for value in data.ITEM_NAME_TO_ID.values()},
            {item.item_id for item in data.ITEM_DEFS},
        )
        self.assertEqual(
            {value for value in data.LOCATION_NAME_TO_ID.values()},
            {loc.location_id for loc in data.LOCATION_DEFS},
        )
        for item in data.ITEM_DEFS:
            self.assertEqual(data.ITEM_NAME_TO_ID[item.name], item.item_id)
            self.assertEqual(data.ITEM_BY_KEY[item.key], item)
        for location in data.LOCATION_DEFS:
            self.assertEqual(data.LOCATION_NAME_TO_ID[location.name], location.location_id)
            self.assertEqual(data.LOCATION_BY_KEY[location.key], location)

    def test_entitled_sets(self) -> None:
        self.assertEqual(len(data.entitled_actors(set(data.DLC_TAGS), True)), 17)
        self.assertEqual(len(data.entitled_actors({"Hazama", "Bullet"}, True)), 15)
        self.assertEqual(len(data.entitled_actors(set(), True)), 13)
        self.assertEqual(len(data.entitled_actors(set(data.DLC_TAGS), False)), 15)
        self.assertEqual(len(data.entitled_actors(set(), False)), 11)

    def test_retired_ids_are_not_reused(self) -> None:
        self.assertFalse(data.RETIRED_ITEM_IDS & {item.item_id for item in data.ITEM_DEFS})
        self.assertFalse(
            data.RETIRED_LOCATION_IDS & {loc.location_id for loc in data.LOCATION_DEFS}
        )
        self.assertFalse(data.RETIRED_ITEM_KEYS & set(data.ITEM_BY_KEY))
        self.assertFalse(data.RETIRED_LOCATION_KEYS & set(data.LOCATION_BY_KEY))


class TrapNameDebuffTest(unittest.TestCase):
    """#164: trap names say debuff; the Curse to Boon crystal is the exception."""

    def test_no_trap_item_name_says_curse(self) -> None:
        for item in data.TRAP_ITEMS:
            self.assertNotIn("curse", item.name.lower(), item.key)

    def test_curse_to_boon_crystal_is_unchanged(self) -> None:
        crystal = data.ITEM_BY_KEY["bbee_item_mind_crystal_43"]
        self.assertEqual(crystal.name, "Curse to Boon")


class CatalogNamePunctuationTest(unittest.TestCase):
    """#155: item and location names use an ASCII hyphen, never an em dash."""

    def test_catalog_names_have_no_em_dash(self) -> None:
        for item in data.ITEM_DEFS:
            self.assertNotIn("\u2014", item.name, f"item {item.key}")
        for location in data.LOCATION_DEFS:
            self.assertNotIn("\u2014", location.name, f"location {location.key}")

    def test_committed_csv_name_columns_have_no_em_dash(self) -> None:
        data_dir = _repo_data_dir()
        if data_dir is None:
            self.skipTest("docs/data is not available next to the world")

        cases = (
            ("23-item_catalog.csv", "itemName"),
            ("23-potential_items.csv", "itemName"),
            ("24-location_catalog.csv", "locationName"),
        )
        for file_name, column in cases:
            with self.subTest(file=file_name):
                rows = _rows(data_dir / file_name)
                self.assertTrue(rows, f"{file_name} has no rows")
                for row in rows:
                    self.assertNotIn(
                        "\u2014", row[column], f"{file_name} row {row.get('key') or row}"
                    )


class CatalogNameStyleTest(unittest.TestCase):
    """#179: AP-authored item/location names use one consistent title style.

    Game-provided names (actors, Potential lines, Mind Crystals, bosses) are never
    rewritten, even when the source localization looks odd, so they are excluded from
    the style checks. The classifier in this class is the ownership contract for the
    audit; the confirmed set below is the approved spelling for the AP-authored names.
    """

    AP_ITEM_PREFIXES = ("Character: ", "Filler: ", "Trap: ")
    AP_ITEM_NAMES = frozenset(
        {
            "Progressive Mind Upgrade",
            "Progressive Zone Access",
            "Progressive Entropy Reduction",
            "Advanced Mode",
            "Normal Mode",
            "Escape death",
            "Tactic Rarity",
        }
    )
    AP_LOCATION_PATTERNS = tuple(
        re.compile(pattern)
        for pattern in (
            r"^Mind Upgrade - Level \d+$",
            r"^Tactics Collected - \d+$",
            r"^Mind Crystal - .+$",
            r"^.+ - Zone \d+$",
            r"^.+ - Zone \d+: .+$",
            r"^.+ - Clear$",
        )
    )
    # The wrapper prefix is AP-authored; the actor/boss/crystal suffix is not.
    WRAPPER_PATTERN = re.compile(r"^.+ - (Zone \d+(: .+)?|Clear)$|^Mind Crystal - .+$")

    GAME_PROVIDED_EXAMPLES = (
        "Character: Λ-No.11-",
        "Jin Kisaragi - Fubuki /Sekkajin",
        "Noel Vermillion - Zero-gun: Fenrir/Bullet Rain",
        "Jin Kisaragi - Universal Enhancement Ⅰ",
        "Jin Kisaragi - Universal Enhancement Ⅱ",
        'Es - Type:Assaulter "Tristan',
        "Mind Crystal - Curse to Boon",
    )

    @classmethod
    def _is_ap_item(cls, name: str) -> bool:
        return name.startswith(cls.AP_ITEM_PREFIXES) or name in cls.AP_ITEM_NAMES

    @classmethod
    def _is_ap_location(cls, name: str) -> bool:
        return any(pattern.match(name) for pattern in cls.AP_LOCATION_PATTERNS)

    def _assert_ap_style(self, name: str, label: str, *, wrapper: bool) -> None:
        self.assertTrue(name[0].isupper(), f"{label} must start with a capital: {name!r}")
        self.assertNotIn("  ", name, f"{label} has a double space: {name!r}")
        self.assertEqual(name, name.strip(), f"{label} has surrounding whitespace: {name!r}")
        self.assertNotIn(name[-1], ".,;:", f"{label} has trailing punctuation: {name!r}")
        if wrapper:
            self.assertEqual(
                name.count(" - "),
                1,
                f"{label} must use exactly one ' - ' separator: {name!r}",
            )
        else:
            self.assertNotIn('"', name, f'{label} contains a double quote: {name!r}')

    def test_ap_authored_item_names_follow_the_style(self) -> None:
        names = [
            item.name for item in data.ITEM_DEFS if self._is_ap_item(item.name)
        ]
        self.assertGreaterEqual(
            len(names), len(self.AP_ITEM_NAMES), "the AP-authored item classifier matched too few"
        )
        for name in names:
            with self.subTest(name=name):
                self._assert_ap_style(name, "item", wrapper=False)

    def test_ap_authored_location_names_follow_the_style(self) -> None:
        names = [
            location.name
            for location in data.LOCATION_DEFS
            if self._is_ap_location(location.name)
        ]
        self.assertGreaterEqual(
            len(names), 200, "the AP-authored location classifier matched too few"
        )
        for name in names:
            with self.subTest(name=name):
                self._assert_ap_style(
                    name,
                    "location",
                    wrapper=bool(self.WRAPPER_PATTERN.match(name)),
                )

    def test_confirmed_ap_item_names_are_exact(self) -> None:
        names = {item.name for item in data.ITEM_DEFS}
        for name in self.AP_ITEM_NAMES:
            with self.subTest(name=name):
                self.assertIn(name, names)
        self.assertNotIn("Progressive entropy reduction", names)
        self.assertNotIn("Reborn Life", names)

    def test_game_provided_names_are_not_rewritten(self) -> None:
        names = {item.name for item in data.ITEM_DEFS} | {
            location.name for location in data.LOCATION_DEFS
        }
        for name in self.GAME_PROVIDED_EXAMPLES:
            with self.subTest(name=name):
                self.assertIn(name, names)


class CatalogMatchesCommittedCsvTest(unittest.TestCase):
    @classmethod
    def setUpClass(cls) -> None:
        cls.data_dir = _repo_data_dir()
        if cls.data_dir is None:
            raise unittest.SkipTest("docs/data is not available next to the world")

    def test_item_catalog_matches(self) -> None:
        rows = _rows(self.data_dir / "23-item_catalog.csv")
        self.assertEqual(len(rows), 244)
        expected = {
            (int(row["itemId"]), row["key"], row["itemName"], row["category"], int(row["maxCopies"]))
            for row in rows
        }
        actual = {
            (item.item_id, item.key, item.name, item.category, item.max_copies)
            for item in data.ITEM_DEFS
        }
        self.assertEqual(actual, expected)

    def test_location_catalog_matches(self) -> None:
        rows = _rows(self.data_dir / "24-location_catalog.csv")
        self.assertEqual(len(rows), 356)
        expected = {
            (
                int(row["locationId"]),
                row["key"],
                row["locationName"],
                row["family"],
                int(row["character"]) if row["character"] else None,
            )
            for row in rows
        }
        actual = {
            (loc.location_id, loc.key, loc.name, loc.family, loc.character)
            for loc in data.LOCATION_DEFS
        }
        self.assertEqual(actual, expected)

    def test_potential_catalog_matches(self) -> None:
        rows = _rows(self.data_dir / "23-potential_items.csv")
        expected = {
            (int(row["actorId"]), int(row["orderId"]), row["itemKey"]) for row in rows
        }
        self.assertEqual(set(data.POTENTIAL_ROWS), expected)

    def test_crystal_catalog_matches(self) -> None:
        rows = _rows(self.data_dir / "23-mind_crystals.csv")
        expected = {(int(row["crystalId"]), row["itemKey"]) for row in rows}
        self.assertEqual(set(data.CRYSTAL_ROWS), expected)

    def test_zone_boss_catalog_matches(self) -> None:
        rows = _rows(self.data_dir / "24-zone_bosses.csv")
        expected = set()
        for row in rows:
            expected.add((int(row["zone"]), int(row["bossId"])))
            expected.add((int(row["zone"]), int(row["otherBossId"])))
        self.assertEqual(set(data.ZONE_BOSS_ROWS), expected)

    def test_generated_blocks_are_not_stale(self) -> None:
        script = self.data_dir.parents[1] / "tools" / "apworld" / "generate_world_data.py"
        if not script.is_file():
            self.skipTest("world data generator is not available")
        result = subprocess.run(
            [sys.executable, str(script), "--check"],
            capture_output=True,
            text=True,
        )
        self.assertEqual(result.returncode, 0, result.stdout + result.stderr)

    def test_dynamic_n_budget_from_csvs(self) -> None:
        """Read the catalogs directly and check locations/items for N=17/15/13."""

        items = _rows(self.data_dir / "23-item_catalog.csv")
        potentials = _rows(self.data_dir / "23-potential_items.csv")
        locations = _rows(self.data_dir / "24-location_catalog.csv")

        character_items = {
            int(row["key"].rsplit("_", 1)[1]): row["key"]
            for row in items
            if row["key"].startswith("bbee_item_character_")
        }
        progressive_rows = [
            row
            for row in items
            if row["key"] == "bbee_item_progressive_zone_access"
        ]
        self.assertEqual(len(progressive_rows), 1)
        progressive_copies = int(progressive_rows[0]["maxCopies"])
        self.assertEqual(progressive_copies, len(data.ZONES) - 1)
        self.assertFalse(
            [row for row in items if row["key"].startswith("bbee_item_zone_access_")]
        )
        mind_copies = [
            int(row["maxCopies"])
            for row in items
            if row["key"] == "bbee_item_mind_upgrade"
        ][0]
        crystals = [
            row for row in items if row["key"].startswith("bbee_item_mind_crystal_")
        ]

        potential_by_actor = Counter(int(row["actorId"]) for row in potentials)
        locations_by_actor = Counter(
            int(row["character"]) for row in locations if row["character"]
        )
        shared_locations = sum(1 for row in locations if not row["character"])

        cases = (
            (17, {"Rachel", "Hazama", "Bullet", "Naoto"}),
            (15, {"Hazama", "Bullet"}),
            (13, set()),
        )
        for expected_n, owned in cases:
            with self.subTest(n=expected_n):
                excluded = {
                    actor
                    for tag, actor in data.DLC_ACTOR_BY_TAG.items()
                    if tag not in owned
                }
                entitled = [
                    actor for actor in character_items if actor not in excluded
                ]
                self.assertEqual(len(entitled), expected_n)

                excluded_lines = sum(potential_by_actor[actor] for actor in excluded)
                location_count = (
                    sum(locations_by_actor[actor] for actor in entitled)
                    + shared_locations
                )
                self.assertEqual(location_count, 15 * expected_n + 101)

                logic_items = (
                    (expected_n - 1)
                    + progressive_copies
                    + sum(potential_by_actor[actor] for actor in entitled)
                    + mind_copies
                    + len(crystals)
                    + data.REBORN_LIFE_ITEM.max_copies
                    + data.TACTIC_RARITY_ITEM.max_copies
                )
                traps_and_filler = 14 * expected_n - 132 + excluded_lines
                self.assertEqual(logic_items + traps_and_filler, location_count)


if __name__ == "__main__":
    unittest.main()
