#!/usr/bin/env python3
"""Generate a real test world from a built ``.apworld``.

This is the first step of the local test-server workflow. It installs only the
``.apworld`` into the AP checkout (never the source world), runs the real
``Generate.py``, and leaves the multidata plus the generated seed archive in an
output directory that the Docker server can mount.

Usage::

    python tools/apworld/generate_test_world.py \\
        --ap-path /path/to/Archipelago \\
        --apworld dist/bbee.apworld \\
        --out build/test-world
"""

from __future__ import annotations

import argparse
import os
import shutil
import sys
from pathlib import Path

SCRIPT_DIR = Path(__file__).resolve().parent
sys.path.insert(0, str(SCRIPT_DIR))

import validate_apworld as validator  # noqa: E402

REPO_ROOT = SCRIPT_DIR.parents[1]
DEFAULT_AP_PATH = Path(os.environ.get("AP_PATH", "/tmp/opencode/Archipelago"))
DEFAULT_APWORLD = REPO_ROOT / "dist" / "bbee.apworld"
DEFAULT_OUT = REPO_ROOT / "build" / "test-world"


def parse_args(argv: list[str] | None = None) -> argparse.Namespace:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--ap-path", type=Path, default=DEFAULT_AP_PATH)
    parser.add_argument("--apworld", type=Path, default=DEFAULT_APWORLD)
    parser.add_argument("--out", type=Path, default=DEFAULT_OUT)
    parser.add_argument("--seed", type=int, default=12345)
    parser.add_argument("--slot-name", default=validator.PLAYER_NAME)
    parser.add_argument(
        "--death-link",
        action="store_true",
        help="generate the room with death_link enabled for every slot",
    )
    parser.add_argument(
        "--extra-slot",
        action="append",
        default=[],
        metavar="NAME",
        help="add another player slot with the same options (repeatable)",
    )
    parser.add_argument(
        "--dlc",
        nargs="*",
        default=list(validator.DEFAULT_DLC),
        help=(
            "DLC tags declared to the world (default: all four PC packs). Use "
            "`--dlc Rachel Hazama Bullet` for a room without one pack, or `--dlc` for none."
        ),
    )
    return parser.parse_args(argv)


def main(argv: list[str] | None = None) -> int:
    args = parse_args(argv)
    ap_path: Path = args.ap_path.resolve()
    apworld: Path = args.apworld.resolve()
    out: Path = args.out.resolve()

    if apworld.suffix.lower() != ".apworld":
        print(
            f"the world artifact must use the .apworld extension, not {apworld.suffix or '<none>'}",
            file=sys.stderr,
        )
        return 1
    if not apworld.is_file():
        print(f"missing apworld: {apworld}", file=sys.stderr)
        return 1
    if not (ap_path / "Generate.py").is_file():
        print(f"{ap_path} is not an Archipelago checkout", file=sys.stderr)
        return 1
    loose = ap_path / "worlds" / "bbee"
    if loose.exists():
        print(f"{loose} exists; remove it so the .apworld is used", file=sys.stderr)
        return 1
    installed = ap_path / "worlds" / "bbee.apworld"
    if installed.exists():
        print(f"{installed} already exists; remove it first", file=sys.stderr)
        return 1

    if out.exists():
        shutil.rmtree(out)
    out.mkdir(parents=True)
    shutil.copyfile(apworld, installed)
    try:
        multidata = validator._run_generation(
            ap_path,
            apworld.name,
            out,
            args.seed,
            args.slot_name,
            death_link=args.death_link,
            extra_slots=args.extra_slot,
            dlc_owned=args.dlc,
        )
    finally:
        installed.unlink(missing_ok=True)

    seed_archives = sorted((out / "output").glob("AP_*.zip"))
    print(f"multidata: {multidata}")
    for archive in seed_archives:
        seed_name = archive.stem.removeprefix("AP_")
        print(f"seed archive: {archive}")
        print(f"room seed: {seed_name} (use this for General/Seed, not the --seed input)")
    print(
        "Use these paths with tools/apworld/docker/docker-compose.yml "
        "(MULTIDATA and APWORLD)."
    )
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
