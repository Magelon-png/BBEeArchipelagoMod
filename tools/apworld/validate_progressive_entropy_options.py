#!/usr/bin/env python3
"""Generate real worlds for the configurable Progressive Entropy ladder and
validate each ``spoiler.txt`` (issue #108).

For every configuration the script writes a player YAML, installs the built
``.apworld`` into an Archipelago 0.6.8 checkout, runs the real ``Generate.py``,
extracts the spoiler and checks:

* the spoiler header shows the requested starting minimum and step;
* the number of ``Progressive Entropy Reduction`` placements equals
  ``ceil(starting / step)`` (0 when starting is 0);
* the placement count equals the spoiler's ``Location Count``;
* a ``normal`` seed keeps the effective 100/10 defaults but places **0** copies,
  even when the YAML requests a different ladder (#170).

Usage (from the repository root, with an AP 0.6.8 checkout)::

    python tools/apworld/validate_progressive_entropy_options.py \\
        --ap-path /tmp/opencode/Archipelago \\
        --apworld dist/bbee.apworld \\
        --out build/progressive-entropy-options
"""

from __future__ import annotations

import argparse
import os
import re
import shutil
import subprocess
import sys
import zipfile
from dataclasses import dataclass
from pathlib import Path

REPO_ROOT = Path(__file__).resolve().parents[2]
DEFAULT_AP_PATH = Path(os.environ.get("AP_PATH", "/tmp/opencode/Archipelago"))
DEFAULT_APWORLD = REPO_ROOT / "dist" / "bbee.apworld"
DEFAULT_OUT = REPO_ROOT / "build" / "progressive-entropy-options"
GAME = "BlazBlue Entropy Effect"
REGULATOR = "Progressive Entropy Reduction"


@dataclass(frozen=True)
class Case:
    name: str
    model: str
    starting: int
    step: int
    expected_copies: int


CASES = (
    Case("prog-100-10", "progressive_entropy", 100, 10, 10),
    Case("prog-100-5", "progressive_entropy", 100, 5, 20),
    Case("prog-50-10", "progressive_entropy", 50, 10, 5),
    Case("prog-50-5", "progressive_entropy", 50, 5, 10),
    Case("prog-95-10", "progressive_entropy", 95, 10, 10),
    Case("prog-0-10", "progressive_entropy", 0, 10, 0),
    Case("normal-50-5", "normal", 50, 5, 0),
)


def parse_args(argv: list[str] | None = None) -> argparse.Namespace:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--ap-path", type=Path, default=DEFAULT_AP_PATH)
    parser.add_argument("--apworld", type=Path, default=DEFAULT_APWORLD)
    parser.add_argument("--out", type=Path, default=DEFAULT_OUT)
    parser.add_argument("--seed", type=int, default=20261204)
    return parser.parse_args(argv)


def write_yaml(path: Path, case: Case, seed: int) -> None:
    # All four PC packs keep the full 356-location shape; the regulator count is
    # independent of the entitled set.
    path.write_text(
        "name: BBEECheck{seed}\n"
        "game: {game}\n"
        "{game}:\n"
        "  accessibility: full\n"
        "  progression_balancing: 50\n"
        "  difficulty_model: {model}\n"
        "  difficulty_unlocks: false\n"
        "  starting_minimum_entropy: {starting}\n"
        "  progressive_entropy_step: {step}\n"
        "  dlc_owned: [Rachel, Hazama, Bullet, Naoto]\n"
        "  include_collab_characters: true\n"
        "  potential_handling: auto_grant\n"
        "  trap_percentage: 50\n"
        "  death_link: false\n"
        "  starting_character: random\n".format(
            seed=seed,
            game=GAME,
            model=case.model,
            starting=case.starting,
            step=case.step,
        ),
        encoding="utf-8",
    )


def header_int(spoiler: str, label: str) -> int:
    match = re.search(rf"^{re.escape(label)}:\s+(\d+)\s*$", spoiler, re.MULTILINE)
    if match is None:
        raise ValueError(f"spoiler has no integer '{label}' header")
    return int(match.group(1))


def header_text(spoiler: str, label: str) -> str:
    match = re.search(rf"^{re.escape(label)}:\s+(.+?)\s*$", spoiler, re.MULTILINE)
    if match is None:
        raise ValueError(f"spoiler has no '{label}' header")
    return match.group(1)


def placements(spoiler: str) -> list[str]:
    if "\nLocations:\n" not in spoiler:
        raise ValueError("spoiler has no Locations section")
    section = spoiler.split("\nLocations:\n", 1)[1]
    # The spoiler continues with a Playthrough section; only the Locations lines
    # are placement rows.
    section = re.split(r"\n(?=Playthrough:)", section, maxsplit=1)[0]
    # The two address-None event locations are listed too; they are not part of
    # the Location Count.
    events = (": Post First Run", ": Post Clear")
    return [
        line
        for line in section.splitlines()
        if line.strip() and not line.endswith(events)
    ]


def run_generation(ap_path: Path, apworld: Path, case: Case, out: Path, seed: int) -> str:
    player_dir = out / "players"
    output_dir = out / "output"
    player_dir.mkdir(parents=True, exist_ok=True)
    output_dir.mkdir(parents=True, exist_ok=True)
    write_yaml(player_dir / "bbee.yaml", case, seed)

    installed = ap_path / "worlds" / "bbee.apworld"
    link = ap_path / "worlds" / "bbee"
    backup = ap_path / "worlds" / "bbee.link.bak"
    if installed.exists():
        installed.unlink()
    if backup.exists() or backup.is_symlink():
        backup.unlink()
    if link.exists() or link.is_symlink():
        link.rename(backup)
    shutil.copyfile(apworld, installed)

    env = os.environ.copy()
    env["SKIP_REQUIREMENTS_UPDATE"] = "1"
    env["PYTHONHASHSEED"] = "0"
    try:
        result = subprocess.run(
            [
                sys.executable,
                str(ap_path / "Generate.py"),
                "--player_files_path",
                str(player_dir),
                "--outputpath",
                str(output_dir),
                "--seed",
                str(seed),
                "--multi",
                "1",
                "--spoiler",
                "3",
                "--log_level",
                "error",
            ],
            cwd=ap_path,
            env=env,
            stdin=subprocess.DEVNULL,
            capture_output=True,
            text=True,
            timeout=600,
        )
        if result.returncode != 0:
            raise RuntimeError(
                f"Generate.py failed for {case.name}:\n"
                f"stdout:\n{result.stdout}\nstderr:\n{result.stderr}"
            )
    finally:
        installed.unlink(missing_ok=True)
        if backup.exists() or backup.is_symlink():
            backup.rename(link)

    archives = sorted(output_dir.glob("AP_*.zip"))
    if len(archives) != 1:
        raise RuntimeError(f"{case.name}: expected one AP_*.zip, found {archives}")
    with zipfile.ZipFile(archives[0]) as archive:
        spoilers = [name for name in archive.namelist() if name.endswith("_Spoiler.txt")]
        if len(spoilers) != 1:
            raise RuntimeError(f"{case.name}: expected one spoiler, found {spoilers}")
        return archive.read(spoilers[0]).decode("utf-8-sig", errors="replace")


def validate_spoiler(case: Case, spoiler: str) -> tuple[int, int]:
    model = header_text(spoiler, "Difficulty Model")
    starting = header_int(spoiler, "Starting Minimum Entropy")
    step = header_int(spoiler, "Progressive Entropy Step")
    location_count = header_int(spoiler, "Location Count")

    if starting != case.starting:
        raise AssertionError(
            f"{case.name}: spoiler starting minimum {starting} != {case.starting}"
        )
    if step != case.step:
        raise AssertionError(f"{case.name}: spoiler step {step} != {case.step}")
    expected_model = "Progressive Entropy" if case.model == "progressive_entropy" else "Normal"
    if model != expected_model:
        raise AssertionError(
            f"{case.name}: spoiler model {model!r} != {expected_model!r}"
        )

    rows = placements(spoiler)
    if len(rows) != location_count:
        raise AssertionError(
            f"{case.name}: {len(rows)} placements but Location Count is {location_count}"
        )
    actual_copies = sum(1 for row in rows if row.endswith(f": {REGULATOR}"))
    if actual_copies != case.expected_copies:
        raise AssertionError(
            f"{case.name}: {actual_copies} regulator placements, "
            f"expected {case.expected_copies}"
        )
    return actual_copies, len(rows)


def main(argv: list[str] | None = None) -> int:
    args = parse_args(argv)
    ap_path = args.ap_path.resolve()
    apworld = args.apworld.resolve()
    out = args.out.resolve()
    if not (ap_path / "Generate.py").is_file():
        print(f"{ap_path} is not an Archipelago checkout", file=sys.stderr)
        return 1
    if apworld.suffix.lower() != ".apworld" or not apworld.is_file():
        print(f"missing apworld: {apworld}", file=sys.stderr)
        return 1

    if out.exists():
        shutil.rmtree(out)
    out.mkdir(parents=True)

    failures = 0
    print(
        f"{'config':<16} {'model':<10} {'start':>5} {'step':>4} "
        f"{'expected':>8} {'spoiler':>8} {'locations':>9}  result"
    )
    for index, case in enumerate(CASES):
        try:
            spoiler = run_generation(
                ap_path, apworld, case, out / case.name, args.seed + index
            )
            actual, locations = validate_spoiler(case, spoiler)
            print(
                f"{case.name:<16} {case.model:<10} {case.starting:>5} "
                f"{case.step:>4} {case.expected_copies:>8} {actual:>8} "
                f"{locations:>9}  PASS"
            )
        except Exception as error:  # noqa: BLE001 - report every case
            failures += 1
            print(
                f"{case.name:<16} {case.model:<10} {case.starting:>5} "
                f"{case.step:>4} {case.expected_copies:>8} {'-':>8} {'-':>9}  FAIL"
            )
            print(f"  {error}", file=sys.stderr)

    if failures:
        print(f"{failures} configuration(s) failed", file=sys.stderr)
        return 1
    print("all Progressive Entropy spoilers match")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
