"""Packaging and manifest checks (issue #61)."""

from __future__ import annotations

import json
import subprocess
import sys
import tempfile
import unittest
import zipfile
from pathlib import Path

from worlds.bbee import data, version


def _repo_root() -> Path | None:
    for base in (Path(__file__).resolve().parents[3], Path.cwd()):
        if (base / "tools" / "apworld" / "build_apworld.py").is_file():
            return base
    return None


class ManifestTest(unittest.TestCase):
    def test_manifest_matches_the_world(self) -> None:
        manifest_path = Path(__file__).resolve().parents[1] / "archipelago.json"
        manifest = json.loads(manifest_path.read_text(encoding="utf-8"))
        self.assertEqual(manifest["game"], data.GAME)
        self.assertEqual(manifest["world_version"], version.WORLD_VERSION)
        self.assertEqual(manifest["minimum_ap_version"], version.MINIMUM_AP_VERSION)
        self.assertEqual(manifest["compatible_version"], 7)


class ApworldBuildTest(unittest.TestCase):
    @classmethod
    def setUpClass(cls) -> None:
        cls.repo = _repo_root()
        if cls.repo is None:
            raise unittest.SkipTest("build script is not available next to the world")

    def test_build_layout_and_versions(self) -> None:
        with tempfile.TemporaryDirectory() as temp_dir:
            out = Path(temp_dir) / "bbee.apworld"
            result = subprocess.run(
                [sys.executable, str(self.repo / "tools" / "apworld" / "build_apworld.py"), "--out", str(out)],
                capture_output=True,
                text=True,
            )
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

    def test_build_rejects_a_zip_extension(self) -> None:
        with tempfile.TemporaryDirectory() as temp_dir:
            out = Path(temp_dir) / "bbee.zip"
            result = subprocess.run(
                [sys.executable, str(self.repo / "tools" / "apworld" / "build_apworld.py"), "--out", str(out)],
                capture_output=True,
                text=True,
            )
            self.assertNotEqual(result.returncode, 0)
            self.assertIn(".apworld", result.stderr)
            self.assertFalse(out.exists())


if __name__ == "__main__":
    unittest.main()
