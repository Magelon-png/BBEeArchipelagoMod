"""Packaging, manifest and player-template checks (issues #60, #61)."""

from __future__ import annotations

import json
import re
import subprocess
import sys
import tempfile
import unittest
import zipfile
from pathlib import Path

from worlds.bbee import data, version

# The world's game-info page, in the layout the web host scans for
# (``{language}_{game}.md`` inside the world's ``docs`` folder).
DOCS_PAGE_NAME = f"en_{data.GAME}.md"
DOCS_PAGE_ARCHIVE_PATH = f"bbee/docs/{DOCS_PAGE_NAME}"
SAMPLE_YAML_NAME = "bbee-sample.yaml"
SAMPLE_YAML_ARCHIVE_PATH = f"bbee/docs/{SAMPLE_YAML_NAME}"


def _repo_root() -> Path | None:
    for base in (Path(__file__).resolve().parents[3], Path.cwd()):
        if (base / "tools" / "apworld" / "build_apworld.py").is_file():
            return base
    return None


def _template_path() -> Path:
    return Path(__file__).resolve().parents[3] / "tools" / "apworld" / "templates" / "bbee.yaml"


class ManifestTest(unittest.TestCase):
    def test_manifest_matches_the_world(self) -> None:
        manifest_path = Path(__file__).resolve().parents[1] / "archipelago.json"
        manifest = json.loads(manifest_path.read_text(encoding="utf-8"))
        self.assertEqual(manifest["game"], data.GAME)
        self.assertEqual(manifest["world_version"], version.WORLD_VERSION)
        self.assertEqual(manifest["minimum_ap_version"], version.MINIMUM_AP_VERSION)
        self.assertEqual(manifest["compatible_version"], 7)


class VersionContractTest(unittest.TestCase):
    """Issue #128: version.py is the only source for the client and the fixtures."""

    @classmethod
    def setUpClass(cls) -> None:
        cls.repo = _repo_root()
        if cls.repo is None:
            raise unittest.SkipTest("the mod sources are not available next to the world")

    def test_manifest_generated_client_and_changelog_agree(self) -> None:
        manifest = json.loads(
            (Path(__file__).resolve().parents[1] / "archipelago.json").read_text(encoding="utf-8")
        )
        self.assertEqual(manifest["world_version"], version.WORLD_VERSION)
        self.assertEqual(manifest["minimum_ap_version"], version.MINIMUM_AP_VERSION)

        generated = (
            self.repo / "ApClient" / "Generated" / "ApClientVersions.g.cs"
        ).read_text(encoding="utf-8")
        self.assertIn(f"public const int SchemaVersion = {version.SCHEMA_VERSION};", generated)
        self.assertIn(f"public const int CatalogVersion = {version.CATALOG_VERSION};", generated)
        self.assertIn(f'public const string WorldVersion = "{version.WORLD_VERSION}";', generated)

        changelog = (Path(__file__).resolve().parents[1] / "CHANGELOG.md").read_text(encoding="utf-8")
        self.assertIsNotNone(
            re.search(
                rf"^##\s+{re.escape(version.WORLD_VERSION)}(?:\s|$)",
                changelog,
                re.MULTILINE,
            )
        )

    def test_shipped_client_fixtures_match_the_catalog(self) -> None:
        slot_data = (self.repo / "ApClient" / "ApSlotData.cs").read_text(encoding="utf-8")
        item_count = int(re.search(r"public const int ItemCount\s*=\s*(\d+);", slot_data).group(1))
        location_count = int(
            re.search(r"public const int LocationCount\s*=\s*(\d+);", slot_data).group(1)
        )

        fixtures = sorted(
            (self.repo / "tests" / "BbEeArchipelagoMod.Tests" / "Fixtures").glob("slot_data*.json")
        )
        self.assertEqual(3, len(fixtures), "the three shipped slot_data fixtures are required")
        for fixture in fixtures:
            payload = json.loads(fixture.read_text(encoding="utf-8"))
            self.assertEqual(payload["schema_version"], version.SCHEMA_VERSION, fixture.name)
            self.assertEqual(payload["catalog_version"], version.CATALOG_VERSION, fixture.name)
            self.assertEqual(payload["world_version"], version.WORLD_VERSION, fixture.name)
            self.assertEqual(len(payload["item_ids"]), item_count, fixture.name)
            self.assertEqual(len(payload["location_ids"]), location_count, fixture.name)


class ApworldBuildTest(unittest.TestCase):
    @classmethod
    def setUpClass(cls) -> None:
        cls.repo = _repo_root()
        if cls.repo is None:
            raise unittest.SkipTest("build script is not available next to the world")

    def _build(self, out: Path) -> subprocess.CompletedProcess:
        return subprocess.run(
            [sys.executable, str(self.repo / "tools" / "apworld" / "build_apworld.py"), "--out", str(out)],
            capture_output=True,
            text=True,
        )

    def test_build_layout_and_versions(self) -> None:
        with tempfile.TemporaryDirectory() as temp_dir:
            out = Path(temp_dir) / "bbee.apworld"
            result = self._build(out)
            self.assertEqual(result.returncode, 0, result.stdout + result.stderr)
            self.assertEqual(out.suffix, ".apworld")
            with zipfile.ZipFile(out) as archive:
                names = set(archive.namelist())
                self.assertIn("bbee/__init__.py", names)
                self.assertIn("bbee/archipelago.json", names)
                self.assertIn("bbee/world.py", names)
                self.assertFalse(any(name.endswith((".dll", ".js", ".csv")) for name in names))
                manifest = json.loads(archive.read("bbee/archipelago.json"))
                self.assertEqual(manifest["game"], data.GAME)
                self.assertEqual(manifest["world_version"], version.WORLD_VERSION)
                self.assertEqual(manifest["minimum_ap_version"], version.MINIMUM_AP_VERSION)

    def test_build_includes_the_world_docs_page(self) -> None:
        """Issue #60: the game-info page ships in the conventional ``docs/`` layout."""

        with tempfile.TemporaryDirectory() as temp_dir:
            out = Path(temp_dir) / "bbee.apworld"
            result = self._build(out)
            self.assertEqual(result.returncode, 0, result.stdout + result.stderr)
            with zipfile.ZipFile(out) as archive:
                self.assertIn(DOCS_PAGE_ARCHIVE_PATH, archive.namelist())
                page = archive.read(DOCS_PAGE_ARCHIVE_PATH).decode("utf-8")

        source = Path(__file__).resolve().parents[1] / "docs" / DOCS_PAGE_NAME
        self.assertEqual(page.encode("utf-8"), source.read_bytes())

        # Player-facing surface: the game's English difficulty names, never the
        # internal ones (LEXICON.md), and only V1 options.
        self.assertTrue(page.startswith(f"# {data.GAME}"))
        self.assertIn("Advanced", page)
        self.assertIn("Extreme", page)
        self.assertNotIn("Master", page)
        self.assertNotIn("Expert", page)
        self.assertNotIn("native_heat", page)
        self.assertNotIn("forced_max", page)
        self.assertIn("progressive_entropy", page)
        self.assertIn(version.MINIMUM_AP_VERSION, page)
        self.assertIn("github.com/Magelon-png/BBEeArchipelagoMod", page)

    def test_build_includes_the_license(self) -> None:
        """The MIT notice must travel with the world artifact."""

        with tempfile.TemporaryDirectory() as temp_dir:
            out = Path(temp_dir) / "bbee.apworld"
            result = self._build(out)
            self.assertEqual(result.returncode, 0, result.stdout + result.stderr)
            with zipfile.ZipFile(out) as archive:
                license_text = archive.read("bbee/LICENSE.md").decode("utf-8")

        source = Path(__file__).resolve().parents[1] / "LICENSE.md"
        self.assertIn("MIT License", license_text)
        self.assertIn("Permission is hereby granted", license_text)
        self.assertEqual(license_text.encode("utf-8"), source.read_bytes())

    def test_build_includes_the_sample_yaml(self) -> None:
        """Issue #137: the copy-paste sample ships next to the game-info page."""

        with tempfile.TemporaryDirectory() as temp_dir:
            out = Path(temp_dir) / "bbee.apworld"
            result = self._build(out)
            self.assertEqual(result.returncode, 0, result.stdout + result.stderr)
            with zipfile.ZipFile(out) as archive:
                names = archive.namelist()
                self.assertIn(SAMPLE_YAML_ARCHIVE_PATH, names)
                self.assertIn(DOCS_PAGE_ARCHIVE_PATH, names)
                sample = archive.read(SAMPLE_YAML_ARCHIVE_PATH)

        source = (
            Path(__file__).resolve().parents[1] / "docs" / SAMPLE_YAML_NAME
        )
        self.assertEqual(sample, source.read_bytes())

    def test_build_is_deterministic(self) -> None:
        with tempfile.TemporaryDirectory() as temp_dir:
            first = Path(temp_dir) / "first.apworld"
            second = Path(temp_dir) / "second.apworld"
            for out in (first, second):
                result = self._build(out)
                self.assertEqual(result.returncode, 0, result.stdout + result.stderr)
            self.assertEqual(first.read_bytes(), second.read_bytes())
            with zipfile.ZipFile(first) as archive:
                names = archive.namelist()
                self.assertEqual(names, sorted(names))
                self.assertIn(DOCS_PAGE_ARCHIVE_PATH, names)

    def test_build_rejects_a_zip_extension(self) -> None:
        with tempfile.TemporaryDirectory() as temp_dir:
            out = Path(temp_dir) / "bbee.zip"
            result = self._build(out)
            self.assertNotEqual(result.returncode, 0)
            self.assertIn(".apworld", result.stderr)
            self.assertFalse(out.exists())


class TemplateAcceptanceTest(unittest.TestCase):
    """The committed player template must generate a seed without edits (#60)."""

    def test_committed_template_generates_a_seed(self) -> None:
        path = _template_path()
        if not path.is_file():
            self.skipTest("player template is not available")

        import yaml
        from BaseClasses import CollectionState
        from Fill import distribute_items_restrictive
        from test.general import setup_multiworld
        from worlds.AutoWorld import call_all

        from worlds.bbee.options import BBeeOptions
        from worlds.bbee.world import BbEeWorld

        document = yaml.safe_load(path.read_text(encoding="utf-8-sig"))
        section = document[data.GAME]
        self.assertEqual(set(section), set(BBeeOptions.type_hints))

        # Resolve the section the way a YAML roll does. A committed template must be
        # unambiguous: exactly one non-zero weight per weighted option, so the
        # resolved values are deterministic and no generator RNG is needed.
        overrides: dict[str, object] = {}
        for key, option in BBeeOptions.type_hints.items():
            raw = section.get(key, option.default)
            if isinstance(raw, dict) and option.supports_weighting:
                chosen = [name for name, weight in raw.items() if weight]
                with self.subTest(option=key):
                    self.assertEqual(len(chosen), 1, f"{key} is ambiguous: {raw}")
                raw = chosen[0]
            # Every template value must be convertible by the option class itself.
            option.from_any(raw)
            overrides[key] = raw

        multiworld = setup_multiworld(BbEeWorld, seed=1, options=overrides)
        distribute_items_restrictive(multiworld)
        call_all(multiworld, "post_fill")
        call_all(multiworld, "finalize_multiworld")

        world = multiworld.worlds[1]
        # The resolved template options, as the world sees them.
        self.assertEqual(set(world.options.dlc_owned.value), set())
        self.assertTrue(world.options.include_collab_characters.value)
        self.assertEqual(world.options.accessibility.current_key, "full")
        self.assertEqual(world.options.difficulty_model.current_key, "normal")
        self.assertEqual(world.options.trap_percentage.value, 50)
        self.assertNotIn(world.starting_actor, data.DLC_ACTORS)
        # 11 always-entitled characters plus the two collab characters.
        self.assertEqual(len(world.entitled_actors), 13)
        locations = [location for location in multiworld.get_locations(1) if location.address is not None]
        self.assertEqual(len(locations), 15 * 13 + 101)
        self.assertEqual(len(multiworld.itempool), len(locations))
        self.assertTrue(all(location.item is not None for location in locations))

        # Sphere 1 is three checks in every measured seed; the goal is reachable.
        sizes: list[int] = []
        state = CollectionState(multiworld)
        goal = False
        for sphere in multiworld.get_spheres():
            if not sphere:
                break
            real = [location for location in sphere if location.address is not None]
            if real:
                sizes.append(len(real))
            for location in sphere:
                state.collect(location.item, True, location)
            if multiworld.has_beaten_game(state):
                goal = True
                break
        self.assertEqual(sizes[0], 3)
        self.assertTrue(goal, "the default template cannot reach the goal")


if __name__ == "__main__":
    unittest.main()
