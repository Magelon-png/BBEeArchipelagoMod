#!/usr/bin/env python3
"""Export a real ``slot_data`` fixture for the mod contract tests (issue #73).

The fixture is generated once from the world and then checked in. The mod's unit
tests read it as plain JSON and never import Archipelago, so they run without the
world installed.

Usage (from the repository root, with an Archipelago 0.6.8 checkout)::

    python tools/apworld/export_slot_data_fixture.py \\
        --ap-path /path/to/Archipelago \\
        --out tests/BbEeArchipelagoMod.Tests/Fixtures/slot_data.json

The checkout must expose ``worlds/bbee`` (a symlink to this repository's source
world is enough). The script validates the payload with the world's own
``slot_data.validate_slot_data`` before writing it.
"""

from __future__ import annotations

import argparse
import json
import os
import sys
from pathlib import Path

REPO_ROOT = Path(__file__).resolve().parents[2]
DEFAULT_AP_PATH = Path(os.environ.get("AP_PATH", "/tmp/opencode/Archipelago"))
DEFAULT_OUT = REPO_ROOT / "tests" / "BbEeArchipelagoMod.Tests" / "Fixtures" / "slot_data.json"
DEFAULT_DLC = ("Bullet", "Hazama", "Naoto", "Rachel")


def parse_args(argv: list[str] | None = None) -> argparse.Namespace:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--ap-path", type=Path, default=DEFAULT_AP_PATH)
    parser.add_argument("--out", type=Path, default=DEFAULT_OUT)
    parser.add_argument("--seed", type=int, default=1)
    parser.add_argument(
        "--dlc",
        nargs="*",
        default=list(DEFAULT_DLC),
        help="dlc_owned tags declared to the world (default: all four PC packs)",
    )
    parser.add_argument(
        "--no-collab",
        action="store_true",
        help="exclude ICEY and The Prisoner (include_collab_characters=false)",
    )
    return parser.parse_args(argv)


def main(argv: list[str] | None = None) -> int:
    args = parse_args(argv)
    ap_path: Path = args.ap_path.resolve()
    out: Path = args.out.resolve()

    if not (ap_path / "Generate.py").is_file():
        print(f"{ap_path} is not an Archipelago checkout", file=sys.stderr)
        return 1

    if not (ap_path / "worlds" / "bbee").exists():
        print(
            f"{ap_path / 'worlds' / 'bbee'} is missing; link the source world with "
            f"`ln -s {REPO_ROOT / 'worlds' / 'bbee'} {ap_path / 'worlds' / 'bbee'}`",
            file=sys.stderr,
        )
        return 1

    sys.path.insert(0, str(ap_path))
    os.chdir(ap_path)

    try:
        from test.general import setup_multiworld

        from worlds.bbee import slot_data, version
        from worlds.bbee.world import BbEeWorld
    except Exception as error:  # pragma: no cover - environment guard
        print(f"could not import the bbee world: {error}", file=sys.stderr)
        return 1

    options = {
        "dlc_owned": set(args.dlc),
        "include_collab_characters": not args.no_collab,
        "difficulty_model": "forced_max",
        "accessibility": "full",
        "starting_character": "random",
        "trap_percentage": 50,
    }

    multiworld = setup_multiworld(
        BbEeWorld, steps=("generate_early",), seed=args.seed, options=options
    )
    world = multiworld.worlds[1]
    payload = slot_data.build_slot_data(world)
    slot_data.validate_slot_data(payload)

    out.parent.mkdir(parents=True, exist_ok=True)
    out.write_text(json.dumps(payload, indent=2, ensure_ascii=False) + "\n", encoding="utf-8")

    print(f"wrote {out}")
    print(
        f"  schema={payload['schema_version']} world={payload['world_version']} "
        f"catalog={payload['catalog_version']}"
    )
    print(
        f"  starting={payload['starting_character']} "
        f"characters={len(payload['characters'])} dlc={payload['dlc_characters']}"
    )
    print(f"  items={len(payload['item_ids'])} locations={len(payload['location_ids'])}")
    print(f"  world version constant {version.WORLD_VERSION}")
    print("Run the mod tests with: dotnet test tests/BbEeArchipelagoMod.Tests")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
