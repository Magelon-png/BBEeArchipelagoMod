#!/usr/bin/env python3
"""Load-only verification of a built ``bbee.apworld`` in an Archipelago 0.6.8 checkout.

The artifact must use the ``.apworld`` extension. The loose ``worlds/bbee`` directory
must not be present; the script copies the artifact into ``<ap>/worlds/bbee.apworld``,
runs a fresh Python process with the world filter scoped to ``bbee``, and removes the
artifact afterwards. For real generation/server/client validation use
``validate_apworld.py``.

Usage::

    python tools/apworld/verify_apworld.py \
        --ap-path /path/to/Archipelago --apworld dist/bbee.apworld
"""

from __future__ import annotations

import argparse
import os
import shutil
import subprocess
import sys
import textwrap
from pathlib import Path

REPO_ROOT = Path(__file__).resolve().parents[2]
DEFAULT_AP_PATH = Path(os.environ.get("AP_PATH", "/tmp/opencode/Archipelago"))
DEFAULT_APWORLD = REPO_ROOT / "dist" / "bbee.apworld"

CHECK_SCRIPT = textwrap.dedent(
    """
    import logging
    import sys
    import unittest  # makes worlds/__init__.py honour AP_TEST_WORLDS

    sys.path.insert(0, ".")
    logging.disable(logging.CRITICAL)
    import worlds
    from worlds import AutoWorldRegister
    from worlds.bbee import data

    game = "BlazBlue Entropy Effect"
    assert game in AutoWorldRegister.world_types, worlds.failed_world_loads
    world = AutoWorldRegister.world_types[game]
    # Derive the expected counts from the installed world data so a catalog append
    # never leaves this load-only check with a stale hard-coded number.
    assert len(world.item_name_to_id) == len(data.ITEM_DEFS)
    assert len(world.location_name_to_id) == len(data.LOCATION_DEFS)
    print(f"loaded {game} from apworld version {world.world_version}")
    """
)


def parse_args(argv: list[str] | None = None) -> argparse.Namespace:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--ap-path", type=Path, default=DEFAULT_AP_PATH)
    parser.add_argument("--apworld", type=Path, default=DEFAULT_APWORLD)
    return parser.parse_args(argv)


def main(argv: list[str] | None = None) -> int:
    args = parse_args(argv)
    ap_path: Path = args.ap_path
    apworld: Path = args.apworld

    if not (ap_path / "Generate.py").is_file():
        print(f"{ap_path} is not an Archipelago checkout", file=sys.stderr)
        return 1
    if not apworld.is_file():
        print(f"missing apworld: {apworld}", file=sys.stderr)
        return 1
    if apworld.suffix.lower() != ".apworld":
        print(
            "the artifact must use the .apworld extension, "
            f"not {apworld.suffix or '<none>'}",
            file=sys.stderr,
        )
        return 1

    loose = ap_path / "worlds" / "bbee"
    if loose.exists():
        print(
            f"{loose} exists; remove it so the zip can be tested in isolation",
            file=sys.stderr,
        )
        return 1

    target = ap_path / "worlds" / "bbee.apworld"
    shutil.copyfile(apworld, target)
    try:
        env = os.environ.copy()
        env["SKIP_REQUIREMENTS_UPDATE"] = "1"
        env["AP_TEST_WORLDS"] = "bbee"
        result = subprocess.run(
            [sys.executable, "-c", CHECK_SCRIPT],
            cwd=ap_path,
            env=env,
            capture_output=True,
            text=True,
        )
    finally:
        target.unlink(missing_ok=True)

    if result.returncode != 0:
        print(result.stdout, end="")
        print(result.stderr, end="", file=sys.stderr)
        return result.returncode
    print(result.stdout.strip())
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
