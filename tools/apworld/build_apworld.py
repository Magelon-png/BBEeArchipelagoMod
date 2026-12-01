#!/usr/bin/env python3
"""Build the versioned ``bbee.apworld`` release artifact.

The artifact is ``bbee.apworld`` (the ``.apworld`` extension is required; it is a ZIP
container internally, never a ``.zip`` release file). The layout is the one
Archipelago itself produces: every file lives under a top-level ``bbee/`` directory
and ``bbee/archipelago.json`` carries the manifest. The world's player documentation
ships in the same layout as the official worlds: ``worlds/<game>/docs/en_<Game>.md``
in the source tree becomes ``bbee/docs/en_<Game>.md`` inside the archive, which is
where the web host looks for a world's game-info page. The file list is sorted and
every zip entry gets a fixed timestamp, so the artifact is byte-identical across
builds. The build is intentionally dependency-free (no Archipelago import) so it can
run in CI before the AP checkout is set up.

Usage (from the repository root)::

    python tools/apworld/build_apworld.py
    python tools/apworld/build_apworld.py --out dist/bbee.apworld
"""

from __future__ import annotations

import argparse
import json
import re
import sys
import zipfile
from pathlib import Path

REPO_ROOT = Path(__file__).resolve().parents[2]
WORLD_SOURCE = REPO_ROOT / "worlds" / "bbee"
VERSION_FILE = WORLD_SOURCE / "version.py"
MANIFEST_FILE = WORLD_SOURCE / "archipelago.json"
CHANGELOG_FILE = WORLD_SOURCE / "CHANGELOG.md"

# Player documentation. The web host scans a world's ``docs`` folder for
# ``{language}_{game}.md`` game-info pages (``WebWorld.game_info_languages``);
# English is the only language this world ships.
WORLD_DOCS = WORLD_SOURCE / "docs"
GAME = "BlazBlue Entropy Effect"
GAME_INFO_PAGE = WORLD_DOCS / ("en_" + GAME + ".md")

DEFAULT_OUT = REPO_ROOT / "dist" / "bbee.apworld"

TOP_LEVEL = "bbee"
ALLOWED_SUFFIXES = {".py", ".json", ".md", ".txt", ".yaml", ".yml"}
FORBIDDEN_SUFFIXES = {
    ".dll",
    ".so",
    ".dylib",
    ".js",
    ".csv",
    ".tsv",
    ".xlsx",
    ".xls",
    ".pyc",
    ".pyo",
    ".apworld",
    ".save",
    ".log",
    ".zip",
    ".bsdiff4",
}
EXCLUDED_DIRS = {"__pycache__", ".git", "test", "tests"}
FIXED_TIMESTAMP = (1980, 1, 1, 0, 0, 0)


class BuildError(RuntimeError):
    pass


def _read_version_constants() -> dict[str, str]:
    text = VERSION_FILE.read_text(encoding="utf-8")
    constants = {}
    for name in ("WORLD_VERSION", "MINIMUM_AP_VERSION", "SCHEMA_VERSION", "CATALOG_VERSION"):
        match = re.search(rf'^{name}\s*=\s*(.+)$', text, re.MULTILINE)
        if not match:
            raise BuildError(f"{VERSION_FILE} does not define {name}")
        constants[name] = match.group(1).strip().strip("\"'")
    return constants


def _validate_manifest(manifest: dict, constants: dict[str, str]) -> None:
    if manifest.get("game") != GAME:
        raise BuildError(f"unexpected manifest game: {manifest.get('game')!r}")
    if manifest.get("world_version") != constants["WORLD_VERSION"]:
        raise BuildError(
            "archipelago.json world_version does not match version.WORLD_VERSION "
            f"({manifest.get('world_version')!r} != {constants['WORLD_VERSION']!r})"
        )
    if manifest.get("minimum_ap_version") != constants["MINIMUM_AP_VERSION"]:
        raise BuildError(
            "archipelago.json minimum_ap_version does not match version.MINIMUM_AP_VERSION "
            f"({manifest.get('minimum_ap_version')!r} != {constants['MINIMUM_AP_VERSION']!r})"
        )
    if manifest.get("compatible_version") != 7:
        raise BuildError("archipelago.json must set compatible_version to 7 for AP 0.6.8 zips")


def _validate_changelog(constants: dict[str, str]) -> None:
    """Issue #128: a release cannot ship without its CHANGELOG entry."""

    version = constants["WORLD_VERSION"]
    text = CHANGELOG_FILE.read_text(encoding="utf-8")
    if not re.search(rf"^##\s+{re.escape(version)}(?:\s|$)", text, re.MULTILINE):
        raise BuildError(f"{CHANGELOG_FILE} has no '## {version}' entry")


def _iter_release_files() -> list[Path]:
    # Every world file is shipped except the test suites and build caches. The
    # player documentation under ``docs/`` is included by this same glob and lands
    # in the archive at ``bbee/docs/<file>.md``, the layout the web host expects.
    files: list[Path] = []
    for path in sorted(WORLD_SOURCE.rglob("*")):
        if not path.is_file():
            continue
        relative = path.relative_to(WORLD_SOURCE)
        if any(part in EXCLUDED_DIRS for part in relative.parts):
            continue
        if path.suffix.lower() in FORBIDDEN_SUFFIXES:
            raise BuildError(f"forbidden release file: {relative}")
        if path.suffix.lower() not in ALLOWED_SUFFIXES:
            continue
        files.append(relative)
    return files


def build(out_path: Path) -> tuple[int, int]:
    if out_path.suffix.lower() != ".apworld":
        raise BuildError(
            "the apworld artifact must use the .apworld extension, "
            f"got {out_path.suffix or '<none>'}"
        )

    manifest = json.loads(MANIFEST_FILE.read_text(encoding="utf-8"))
    constants = _read_version_constants()
    _validate_manifest(manifest, constants)
    _validate_changelog(constants)

    if not GAME_INFO_PAGE.is_file():
        raise BuildError(f"the world documentation page is missing: {GAME_INFO_PAGE}")

    files = _iter_release_files()
    if Path("archipelago.json") not in files:
        raise BuildError("archipelago.json is missing from the world source")

    out_path.parent.mkdir(parents=True, exist_ok=True)
    if out_path.exists():
        out_path.unlink()

    with zipfile.ZipFile(out_path, "w", zipfile.ZIP_DEFLATED, compresslevel=9) as archive:
        for relative in files:
            source = WORLD_SOURCE / relative
            info = zipfile.ZipInfo(f"{TOP_LEVEL}/{relative.as_posix()}", FIXED_TIMESTAMP)
            info.compress_type = zipfile.ZIP_DEFLATED
            info.external_attr = 0o644 << 16
            archive.writestr(info, source.read_bytes())

    with zipfile.ZipFile(out_path, "r") as archive:
        if archive.testzip() is not None:
            raise BuildError("built archive failed its integrity check")
        names = archive.namelist()
        required = {
            f"{TOP_LEVEL}/__init__.py",
            f"{TOP_LEVEL}/world.py",
            f"{TOP_LEVEL}/data.py",
            f"{TOP_LEVEL}/archipelago.json",
            f"{TOP_LEVEL}/docs/{GAME_INFO_PAGE.name}",
            # The world is distributed as an MIT-licensed artifact; the notice must
            # travel with it (the root LICENSE.md is not part of the archive).
            f"{TOP_LEVEL}/LICENSE.md",
        }
        missing = required - set(names)
        if missing:
            raise BuildError(f"archive is missing required files: {sorted(missing)}")
        for name in names:
            if name.endswith(tuple(FORBIDDEN_SUFFIXES)):
                raise BuildError(f"archive contains a forbidden file: {name}")
        archived_manifest = json.loads(archive.read(f"{TOP_LEVEL}/archipelago.json"))
        _validate_manifest(archived_manifest, constants)

    return len(files), out_path.stat().st_size


def parse_args(argv: list[str] | None = None) -> argparse.Namespace:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--out", type=Path, default=DEFAULT_OUT)
    return parser.parse_args(argv)


def main(argv: list[str] | None = None) -> int:
    args = parse_args(argv)
    try:
        count, size = build(args.out)
    except BuildError as error:
        print(f"build failed: {error}", file=sys.stderr)
        return 1
    print(f"wrote {args.out} ({count} files, {size} bytes)")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
