#!/usr/bin/env python3
"""Build and verify the BepInEx mod release artifact (issue #91).

The script is intentionally dependency-free (Python 3.8+) and reproducible:

* builds ``Release`` with ``ContinuousIntegrationBuild`` (unless ``--skip-build``);
* refuses a plugin version that disagrees with the AP world version;
* refuses a missing dependency, a leaked game assembly and a DLL that still contains a
  diagnostics type;
* lays the plugin out under a versioned release folder (`BepInEx/plugins/...`);
* writes ``release-manifest.json`` and per-file ``SHA256SUMS``;
* writes a deterministic zip whose timestamps come from the commit.

It never writes into the repository except under the output directory (``dist/`` by
default, which is git-ignored).

Usage::

    python tools/release/build_mod_release.py --output dist
    python tools/release/build_mod_release.py --skip-build --build-dir bin/Release/net6.0
    python tools/release/build_mod_release.py --verify dist
    python tools/release/build_mod_release.py --verify dist/BbEeArchipelagoMod-1.2.1.zip

The CI workflow ``.github/workflows/mod-release.yml`` calls the first and third forms.
"""

from __future__ import annotations

import argparse
import hashlib
import json
import os
import re
import shutil
import subprocess
import sys
import tempfile
import zipfile
from datetime import datetime, timezone
from pathlib import Path
from typing import Iterable

REPO_ROOT = Path(__file__).resolve().parents[2]
DEFAULT_OUTPUT = REPO_ROOT / "dist"
CONFIGURATION = "Release"
TARGET_FRAMEWORK = "net6.0"

ALLOWED_DLLS = frozenset(
    {
        "BbEeArchipelagoMod.dll",
        "Archipelago.MultiClient.Net.dll",
        "Newtonsoft.Json.dll",
    }
)

# The game interop assemblies the plugin compiles against (the <Reference> HintPaths in
# BbEeArchipelagoMod.csproj). They are copyrighted and never committed, so a build
# without them only fails with ~250 CS0246 errors; the missing files are named here
# instead. A new interop reference must be added to this list.
REQUIRED_INTEROP = (
    "Assembly-CSharp.dll",
    "Il2Cppmscorlib.dll",
    "Il2CppSystem.dll",
    "Il2CppSystem.Core.dll",
    "com.tencent.puerts.core.dll",
    "UnityEngine.dll",
    "UnityEngine.CoreModule.dll",
    "UnityEngine.UI.dll",
    "UnityEngine.UIModule.dll",
    "UnityEngine.InputLegacyModule.dll",
    "UnityEngine.IMGUIModule.dll",
    "UnityEngine.TextRenderingModule.dll",
    "UnityEngine.TextCoreFontEngineModule.dll",
    "UnityEngine.TextCoreTextEngineModule.dll",
    "Unity.Mathematics.FixedPoint.dll",
    "Unity.TextMeshPro.dll",
    "Localization.dll",
    "NOAH.Asset.Runtime.dll",
    "NOAH.Core.Runtime.dll",
    "NOAH.Input.dll",
)

# The files the plugin needs at runtime. A new shipped JS module must be added here;
# the build output is still scanned so an unexpected module cannot be silently dropped.
REQUIRED_JS = (
    "foundation.js",
    "bbee_runtime.js",
    "bbee_characters.js",
    "bbee_colours.js",
    "bbee_bootstrap.js",
    "bbee_difficulty.js",
    "bbee_mind.js",
    "bbee_potential.js",
    "bbee_zones.js",
    "bbee_bosses.js",
    "bbee_tactic_rarity.js",
    "bbee_tactics.js",
    "bbee_traps.js",
    "bbee_reborn.js",
    "bbee_filler.js",
    "bbee_deathlink.js",
    "bbee_clear.js",
    "bbee_adoption.js",
)

# Type names that only exist in a Debug build (#122). The Release assembly is scanned
# for these as a defence in depth on top of DiagnosticsReleaseGuardTests.
DIAGNOSTICS_TYPES = (
    "BreedGodMode",
    "BreedRebornProbe",
    "ApClearProbe",
    "ApRoomFinishProbe",
    "ApClobberProbe",
    "ApCharacterRepairProbe",
    "ApCharacterTokenProbe",
    "ApMindCurrencyProbe",
    "ApZoneRepairProbe",
    "ApClientSelfTest",
    "ApUiSelfTest",
)

# Embedded data files that must be present in the Release assembly (Data/*.json).
EMBEDDED_RESOURCES = ("traps.json", "ui_strings.json", "dlc.json")

# Extensions that must never appear in the artifact (game assets, saves, build junk).
FORBIDDEN_SUFFIXES = (
    ".pdb",
    ".deps.json",
    ".xlsx",
    ".xls",
    ".csv",
    ".save",
    ".dat",
    ".bak",
    ".log",
    ".apworld",
    ".cs",
    ".csproj",
    ".sln",
    ".slnx",
)

VERSION_RE = re.compile(r"^WORLD_VERSION\s*=\s*\"([^\"]+)\"", re.MULTILINE)
SCHEMA_RE = re.compile(r"^SCHEMA_VERSION\s*=\s*(\d+)", re.MULTILINE)
CATALOG_RE = re.compile(r"^CATALOG_VERSION\s*=\s*(\d+)", re.MULTILINE)
MIN_AP_RE = re.compile(r"^MINIMUM_AP_VERSION\s*=\s*\"([^\"]+)\"", re.MULTILINE)


class ReleaseError(RuntimeError):
    """A release invariant failed."""


def log(message: str) -> None:
    print(message, flush=True)


def read_text(path: Path) -> str:
    try:
        return path.read_text(encoding="utf-8")
    except OSError as exc:
        raise ReleaseError(f"cannot read {path}: {exc}") from exc


def sha256_file(path: Path) -> str:
    digest = hashlib.sha256()
    with path.open("rb") as handle:
        for chunk in iter(lambda: handle.read(1024 * 1024), b""):
            digest.update(chunk)
    return digest.hexdigest()


def git(*args: str) -> str:
    try:
        result = subprocess.run(
            ["git", *args],
            cwd=REPO_ROOT,
            check=True,
            text=True,
            stdout=subprocess.PIPE,
            stderr=subprocess.PIPE,
        )
    except (OSError, subprocess.CalledProcessError) as exc:
        raise ReleaseError(f"git {' '.join(args)} failed: {exc}") from exc
    return result.stdout.strip()


def git_commit() -> str:
    try:
        return git("rev-parse", "HEAD")
    except ReleaseError:
        return "unknown"


def git_commit_datetime() -> datetime:
    try:
        raw = git("show", "-s", "--format=%cI", "HEAD")
    except ReleaseError:
        raw = ""
    if raw:
        try:
            parsed = datetime.fromisoformat(raw)
            if parsed.tzinfo is None:
                parsed = parsed.replace(tzinfo=timezone.utc)
            return parsed.astimezone(timezone.utc)
        except ValueError:
            pass
    epoch = os.environ.get("SOURCE_DATE_EPOCH")
    if epoch and epoch.isdigit():
        return datetime.fromtimestamp(int(epoch), tz=timezone.utc)
    return datetime(1980, 1, 1, tzinfo=timezone.utc)


def is_dirty() -> bool:
    try:
        return bool(git("status", "--porcelain"))
    except ReleaseError:
        return False


def parse_project() -> dict:
    csproj = read_text(REPO_ROOT / "BbEeArchipelagoMod.csproj")
    version = re.search(r"<Version>([^<]+)</Version>", csproj)
    multiclient = re.search(
        r'PackageReference\s+Include="Archipelago\.MultiClient\.Net"\s+Version="([^"]+)"',
        csproj,
    )
    if not version:
        raise ReleaseError("BbEeArchipelagoMod.csproj has no <Version>")
    if not multiclient:
        raise ReleaseError("BbEeArchipelagoMod.csproj has no MultiClient package version")
    return {
        "plugin_version": version.group(1).strip(),
        "multiclient_version": multiclient.group(1).strip(),
        "target_framework": TARGET_FRAMEWORK,
    }


def parse_world_versions() -> dict:
    text = read_text(REPO_ROOT / "worlds" / "bbee" / "version.py")
    world = VERSION_RE.search(text)
    schema = SCHEMA_RE.search(text)
    catalog = CATALOG_RE.search(text)
    minimum_ap = MIN_AP_RE.search(text)
    if not (world and schema and catalog and minimum_ap):
        raise ReleaseError("worlds/bbee/version.py is missing a version constant")
    return {
        "world_version": world.group(1),
        "schema_version": int(schema.group(1)),
        "catalog_version": int(catalog.group(1)),
        "minimum_ap_version": minimum_ap.group(1),
    }


def changelog_section(version: str) -> str:
    text = read_text(REPO_ROOT / "CHANGELOG.md")
    match = re.search(rf"^##\s+{re.escape(version)}(?:\s|$)", text, re.MULTILINE)
    if not match:
        raise ReleaseError(f"CHANGELOG.md has no '## {version}' entry")
    start = match.start()
    next_match = re.search(r"^##\s+", text[match.end():], re.MULTILINE)
    end = match.end() + next_match.start() if next_match else len(text)
    return text[start:end].strip() + "\n"


def dotnet_version() -> str:
    try:
        result = subprocess.run(
            ["dotnet", "--version"],
            cwd=REPO_ROOT,
            check=True,
            text=True,
            stdout=subprocess.PIPE,
            stderr=subprocess.PIPE,
        )
        return result.stdout.strip()
    except (OSError, subprocess.CalledProcessError):
        return "unknown"


def validate_interop(interop_dir: Path) -> None:
    """Fail before the build when a referenced game interop assembly is missing.

    MSBuild silently drops an unresolvable ``<Reference>`` HintPath, so a wrong
    ``--interop-dir`` or an empty ``dlls/`` folder produces a wall of CS0246 errors
    instead of one actionable message.
    """

    if not interop_dir.is_dir():
        raise ReleaseError(
            f"the game interop directory does not exist: {interop_dir}; "
            "pass --interop-dir or place the assemblies in dlls/"
        )
    missing = [name for name in REQUIRED_INTEROP if not (interop_dir / name).is_file()]
    if missing:
        raise ReleaseError(
            f"{interop_dir} is missing {len(missing)} game interop assemblies: "
            + ", ".join(missing)
        )


def build(build_dir: Path | None, interop_dir: Path | None) -> None:
    if build_dir is not None:
        log(f"using the existing build directory {build_dir}")
        return

    command = [
        "dotnet",
        "build",
        "BbEeArchipelagoMod.csproj",
        "-c",
        CONFIGURATION,
        "-t:Rebuild",
        "-p:ContinuousIntegrationBuild=true",
    ]
    if interop_dir is not None:
        command.append(f"-p:BbeeInteropDir={interop_dir}")

    log("building: " + " ".join(command))
    env = dict(os.environ)
    env.setdefault("DOTNET_CLI_TELEMETRY_OPTOUT", "1")
    env.setdefault("DOTNET_NOLOGO", "1")
    try:
        subprocess.run(command, cwd=REPO_ROOT, check=True, env=env)
    except FileNotFoundError as exc:
        raise ReleaseError("dotnet was not found in PATH") from exc
    except subprocess.CalledProcessError as exc:
        raise ReleaseError(f"dotnet build failed with exit code {exc.returncode}") from exc


def resolve_build_dir(explicit: Path | None) -> Path:
    build_dir = explicit or (REPO_ROOT / "bin" / CONFIGURATION / TARGET_FRAMEWORK)
    if not build_dir.is_absolute():
        build_dir = (REPO_ROOT / build_dir).resolve()
    if not (build_dir / "BbEeArchipelagoMod.dll").is_file():
        raise ReleaseError(
            f"{build_dir} does not contain BbEeArchipelagoMod.dll; build Release first "
            "or pass --build-dir"
        )
    return build_dir


def scan_dll(path: Path) -> None:
    data = path.read_bytes()
    for name in DIAGNOSTICS_TYPES:
        if name.encode("utf-8") in data:
            raise ReleaseError(
                f"{path.name} contains the diagnostics type '{name}'; "
                "this is a Debug build, not a Release artifact"
            )
    for resource in EMBEDDED_RESOURCES:
        if resource.encode("utf-8") not in data:
            raise ReleaseError(
                f"{path.name} does not contain the embedded resource '{resource}'; "
                "the data build is incomplete"
            )


def collect_payload(build_dir: Path) -> dict[str, Path]:
    """Return relative destination path -> source path for the plugin payload."""

    payload: dict[str, Path] = {}

    for dll in sorted(build_dir.glob("*.dll")):
        if dll.name not in ALLOWED_DLLS:
            raise ReleaseError(
                f"unexpected assembly in the build output: {dll.name}; "
                "game interop must stay Private=false and only the three shipped "
                "dependencies may be copied"
            )
        payload[f"BepInEx/plugins/BbEeArchipelagoMod/{dll.name}"] = dll

    missing_dlls = ALLOWED_DLLS - {path.name for path in payload.values()}
    if missing_dlls:
        raise ReleaseError("missing assemblies in the build output: " + ", ".join(sorted(missing_dlls)))

    js_dir = build_dir / "js"
    if not js_dir.is_dir():
        raise ReleaseError(f"{js_dir} is missing")
    for name in REQUIRED_JS:
        if not (js_dir / name).is_file():
            raise ReleaseError(f"missing external JS module: js/{name}")
    for source in sorted(js_dir.iterdir()):
        if source.is_file() and source.suffix == ".js":
            payload[f"BepInEx/plugins/BbEeArchipelagoMod/js/{source.name}"] = source
    readme = js_dir / "README.md"
    if not readme.is_file():
        raise ReleaseError("missing js/README.md")
    payload["BepInEx/plugins/BbEeArchipelagoMod/js/README.md"] = readme

    scan_dll(build_dir / "BbEeArchipelagoMod.dll")
    return payload


def write_manifest(root: Path, manifest: dict, payload: dict[str, Path]) -> None:
    files = []
    for relative in sorted(payload):
        target = root / relative
        files.append(
            {
                "path": relative,
                "size": target.stat().st_size,
                "sha256": sha256_file(target),
            }
        )
    manifest = dict(manifest)
    manifest["files"] = files
    # The manifest and checksum file are added after this list is built, so they do not
    # hash themselves.
    (root / "release-manifest.json").write_text(
        json.dumps(manifest, indent=2, sort_keys=True) + "\n", encoding="utf-8"
    )


def write_checksums(root: Path) -> None:
    lines = []
    for path in sorted(root.rglob("*")):
        if not path.is_file():
            continue
        relative = path.relative_to(root).as_posix()
        if relative == "SHA256SUMS":
            continue
        lines.append(f"{sha256_file(path)}  {relative}")
    (root / "SHA256SUMS").write_text("\n".join(lines) + "\n", encoding="utf-8")


def zip_tree(root: Path, destination: Path, timestamp: datetime) -> None:
    """Write a deterministic zip: sorted entries, fixed timestamps and permissions."""

    date_time = (
        timestamp.year,
        timestamp.month,
        timestamp.day,
        timestamp.hour,
        timestamp.minute,
        timestamp.second,
    )

    entries: list[tuple[str, Path | None]] = [(root.name + "/", None)]
    for path in sorted(root.rglob("*")):
        relative = path.relative_to(root).as_posix()
        if path.is_dir():
            entries.append((root.name + "/" + relative + "/", None))
        elif path.is_file():
            entries.append((root.name + "/" + relative, path))
    entries.sort(key=lambda item: item[0])

    destination.parent.mkdir(parents=True, exist_ok=True)
    with zipfile.ZipFile(destination, "w", compression=zipfile.ZIP_DEFLATED, compresslevel=9) as archive:
        for relative, source in entries:
            info = zipfile.ZipInfo(relative, date_time=date_time)
            info.create_system = 3
            info.flag_bits = 0
            info.compress_type = zipfile.ZIP_DEFLATED
            if source is None:
                info.external_attr = (0o40755 << 16) | 0x10
                archive.writestr(info, b"")
            else:
                info.external_attr = 0o100644 << 16
                archive.writestr(info, source.read_bytes())


def verify_tree(root: Path) -> None:
    manifest_path = root / "release-manifest.json"
    if not manifest_path.is_file():
        raise ReleaseError(f"{root} has no release-manifest.json")
    try:
        manifest = json.loads(manifest_path.read_text(encoding="utf-8"))
    except (OSError, json.JSONDecodeError) as exc:
        raise ReleaseError(f"cannot parse {manifest_path}: {exc}") from exc

    for key in (
        "release_schema",
        "plugin_version",
        "world_version",
        "schema_version",
        "catalog_version",
        "minimum_ap_version",
        "multiclient_version",
        "files",
    ):
        if key not in manifest:
            raise ReleaseError(f"release-manifest.json has no '{key}'")

    if manifest["plugin_version"] != manifest["world_version"]:
        raise ReleaseError(
            "the manifest plugin version does not mirror the world version: "
            f"{manifest['plugin_version']} != {manifest['world_version']}"
        )

    files = manifest["files"]
    if not isinstance(files, list) or not files:
        raise ReleaseError("release-manifest.json has an empty file list")

    listed = set()
    for entry in files:
        relative = entry.get("path")
        if not relative:
            raise ReleaseError("a manifest file entry has no path")
        listed.add(relative)
        target = root / relative
        if not target.is_file():
            raise ReleaseError(f"manifest entry is missing from the artifact: {relative}")
        if target.stat().st_size != entry.get("size"):
            raise ReleaseError(f"size mismatch for {relative}")
        if sha256_file(target) != entry.get("sha256"):
            raise ReleaseError(f"sha256 mismatch for {relative}")

    required = {
        "LICENSE.md",
        "THIRD-PARTY-NOTICES.md",
        "BepInEx/plugins/BbEeArchipelagoMod/BbEeArchipelagoMod.dll",
        "BepInEx/plugins/BbEeArchipelagoMod/Archipelago.MultiClient.Net.dll",
        "BepInEx/plugins/BbEeArchipelagoMod/Newtonsoft.Json.dll",
    } | {
        f"BepInEx/plugins/BbEeArchipelagoMod/js/{name}" for name in REQUIRED_JS
    }
    missing = required - listed
    if missing:
        raise ReleaseError("the manifest is missing required files: " + ", ".join(sorted(missing)))

    for path in root.rglob("*"):
        if not path.is_file():
            continue
        relative = path.relative_to(root).as_posix()
        lowered = relative.lower()
        if any(lowered.endswith(suffix) for suffix in FORBIDDEN_SUFFIXES):
            raise ReleaseError(f"forbidden file in the artifact: {relative}")
        if lowered.endswith(".dll") and path.name not in ALLOWED_DLLS:
            raise ReleaseError(f"unexpected assembly in the artifact: {relative}")

    scan_dll(root / "BepInEx/plugins/BbEeArchipelagoMod/BbEeArchipelagoMod.dll")

    checksums = root / "SHA256SUMS"
    if checksums.is_file():
        for line in checksums.read_text(encoding="utf-8").splitlines():
            if not line.strip():
                continue
            parts = line.split("  ", 1)
            if len(parts) != 2:
                raise ReleaseError(f"malformed SHA256SUMS line: {line}")
            expected, relative = parts
            target = root / relative
            if not target.is_file():
                raise ReleaseError(f"SHA256SUMS references a missing file: {relative}")
            if sha256_file(target) != expected:
                raise ReleaseError(f"SHA256SUMS mismatch for {relative}")


def _extract_zip(zip_path: Path) -> tuple[Path, Path]:
    """Extract a release zip into a temporary folder and return (root, temp)."""

    temp = Path(tempfile.mkdtemp(prefix="bbee-release-verify-"))
    with zipfile.ZipFile(zip_path) as archive:
        archive.extractall(temp)
    children = [child for child in temp.iterdir() if child.is_dir()]
    if len(children) != 1:
        shutil.rmtree(temp, ignore_errors=True)
        raise ReleaseError(f"{zip_path} must contain exactly one top-level folder")
    return children[0], temp


def find_artifacts(path: Path) -> tuple[Path | None, Path | None]:
    """Return (staged folder or None, zip or None) for a verify target."""

    path = path.resolve()
    if path.is_file() and path.suffix == ".zip":
        return None, path
    if path.is_dir():
        if (path / "release-manifest.json").is_file():
            zips = sorted(path.parent.glob(f"{path.name}.zip"))
            if len(zips) > 1:
                raise ReleaseError(f"multiple zips match {path.name}.zip")
            return path, (zips[0] if zips else None)
        folders = [
            child
            for child in path.iterdir()
            if child.is_dir() and (child / "release-manifest.json").is_file()
        ]
        zips = sorted(path.glob("BbEeArchipelagoMod-*.zip"))
        if len(folders) == 1 and len(zips) <= 1:
            return folders[0], (zips[0] if zips else None)
        if len(folders) > 1 or len(zips) > 1:
            raise ReleaseError(f"{path} contains more than one release")
        if len(zips) == 1:
            return None, zips[0]
    raise ReleaseError(
        f"{path} is not a release directory or zip; expected release-manifest.json"
    )


def verify_zip(zip_path: Path) -> None:
    root, temp = _extract_zip(zip_path)
    try:
        verify_tree(root)
    finally:
        shutil.rmtree(temp, ignore_errors=True)
    log(f"verified release zip: {zip_path}")


def verify_release(args: argparse.Namespace) -> int:
    root, zip_path = find_artifacts(Path(args.verify))

    if root is not None:
        verify_tree(root)
        log(f"verified release tree: {root}")

    if zip_path is not None:
        verify_zip(zip_path)
        sidecar = zip_path.with_suffix(zip_path.suffix + ".sha256")
        if sidecar.is_file():
            expected = sidecar.read_text(encoding="utf-8").split()[0]
            actual = sha256_file(zip_path)
            if expected != actual:
                raise ReleaseError(f"SHA-256 mismatch for {zip_path}")
            log(f"verified zip sha256: {actual}")
        else:
            log(f"zip sha256: {sha256_file(zip_path)} (no sidecar to compare)")

    return 0


def build_release(args: argparse.Namespace) -> int:
    project = parse_project()
    world = parse_world_versions()
    version = project["plugin_version"]

    if args.version and args.version != version:
        raise ReleaseError(
            f"--version {args.version} does not match the csproj version {version}"
        )
    if version != world["world_version"]:
        raise ReleaseError(
            "the plugin version must mirror the world version (docs/reference/versioning.md): "
            f"{version} != {world['world_version']}"
        )

    if is_dirty() and not args.allow_dirty:
        raise ReleaseError(
            "the working tree is dirty; commit the release or pass --allow-dirty for a "
            "local test artifact"
        )

    if args.build_dir and not args.skip_build:
        raise ReleaseError("--build-dir is only valid with --skip-build")

    notes = changelog_section(version)
    commit = git_commit()
    commit_time = git_commit_datetime()

    interop = None
    if args.interop_dir:
        interop = Path(args.interop_dir).expanduser().resolve()
        if not interop.is_dir():
            raise ReleaseError(f"--interop-dir does not exist: {interop}")
    if not args.skip_build:
        # The csproj falls back to the repository-local dlls/ folder when no
        # --interop-dir is given, so both paths are validated before dotnet runs.
        validate_interop(interop or (REPO_ROOT / "dlls"))

    build_dir = None
    if args.skip_build:
        build_dir = resolve_build_dir(Path(args.build_dir) if args.build_dir else None)
    else:
        build(Path(args.build_dir) if args.build_dir else None, interop)
        build_dir = resolve_build_dir(Path(args.build_dir) if args.build_dir else None)

    payload = collect_payload(build_dir)

    output = Path(args.output).expanduser()
    if not output.is_absolute():
        output = (REPO_ROOT / output).resolve()
    output.mkdir(parents=True, exist_ok=True)

    root = output / f"BbEeArchipelagoMod-{version}"
    if root.exists():
        shutil.rmtree(root)
    root.mkdir(parents=True)

    for relative, source in payload.items():
        target = root / relative
        target.parent.mkdir(parents=True, exist_ok=True)
        shutil.copy2(source, target)

    # Player-facing files at the top of the artifact.
    artifact_readme = read_text(REPO_ROOT / "tools" / "release" / "README.artifact.md")
    artifact_readme = artifact_readme.replace("{{VERSION}}", version).replace(
        "{{WORLD_VERSION}}", world["world_version"]
    )
    (root / "README.md").write_text(artifact_readme, encoding="utf-8")
    shutil.copy2(REPO_ROOT / "CHANGELOG.md", root / "CHANGELOG.md")
    # The artifact bundles two MIT assemblies, so the MIT notice and the third-party
    # notices have to travel with the zip.
    shutil.copy2(REPO_ROOT / "LICENSE.md", root / "LICENSE.md")
    shutil.copy2(REPO_ROOT / "THIRD-PARTY-NOTICES.md", root / "THIRD-PARTY-NOTICES.md")
    # They are written before the manifest so it lists (and hashes) them; `--verify`
    # requires both in the manifest, not just in the folder.
    payload["LICENSE.md"] = REPO_ROOT / "LICENSE.md"
    payload["THIRD-PARTY-NOTICES.md"] = REPO_ROOT / "THIRD-PARTY-NOTICES.md"

    manifest = {
        "release_schema": 1,
        "name": "BbEeArchipelagoMod",
        "plugin_version": version,
        "world_version": world["world_version"],
        "schema_version": world["schema_version"],
        "catalog_version": world["catalog_version"],
        "minimum_ap_version": world["minimum_ap_version"],
        "multiclient_version": project["multiclient_version"],
        "target_framework": project["target_framework"],
        "build_configuration": CONFIGURATION,
        "build_sdk": dotnet_version(),
        "commit": commit,
        "commit_date": commit_time.isoformat().replace("+00:00", "Z"),
        "diagnostics": False,
        "game_assets": False,
    }
    write_manifest(root, manifest, payload)
    write_checksums(root)

    zip_path = output / f"BbEeArchipelagoMod-{version}.zip"
    zip_tree(root, zip_path, commit_time)
    zip_hash = sha256_file(zip_path)
    (output / f"{zip_path.name}.sha256").write_text(
        f"{zip_hash}  {zip_path.name}\n", encoding="utf-8"
    )
    (output / f"BbEeArchipelagoMod-{version}.release-notes.md").write_text(
        notes, encoding="utf-8"
    )

    verify_tree(root)

    log("")
    log(f"release: {version}")
    log(f"world:   {world['world_version']} (schema {world['schema_version']}, catalog {world['catalog_version']})")
    log(f"commit:  {commit}")
    log(f"folder:  {root}")
    log(f"zip:     {zip_path}")
    log(f"sha256:  {zip_hash}")
    log(f"files:   {len(payload) + 2} payload files + manifest + checksums")
    return 0


def main(argv: Iterable[str] | None = None) -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--output", default=str(DEFAULT_OUTPUT), help="artifact output directory")
    parser.add_argument("--version", help="expected plugin version (must match the csproj)")
    parser.add_argument("--build-dir", help="existing build output directory (with --skip-build)")
    parser.add_argument("--skip-build", action="store_true", help="package an existing build")
    parser.add_argument("--interop-dir", help="game BepInEx/interop directory for the build")
    parser.add_argument("--allow-dirty", action="store_true", help="allow a dirty working tree")
    parser.add_argument("--verify", help="verify a release folder, dist directory or zip")
    args = parser.parse_args(list(argv) if argv is not None else None)

    try:
        if args.verify:
            return verify_release(args)
        return build_release(args)
    except (ReleaseError, OSError) as exc:
        print(f"release error: {exc}", file=sys.stderr)
        return 1


if __name__ == "__main__":
    raise SystemExit(main())
