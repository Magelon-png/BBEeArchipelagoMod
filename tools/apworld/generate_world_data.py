#!/usr/bin/env python3
"""Regenerate the static catalog blocks in ``worlds/bbee/data.py``.

The world must ship without reading files at runtime (an ``.apworld`` is a ZIP
container), so the committed CSVs in ``docs/data`` are embedded as Python tuples.  This
script is the single bridge between the documentation catalogs and the world;
``--check`` is what the test suite uses to detect drift.

Usage (from the repository root)::

    python tools/apworld/generate_world_data.py --write
    python tools/apworld/generate_world_data.py --check
"""

from __future__ import annotations

import argparse
import csv
import sys
from pathlib import Path

REPO_ROOT = Path(__file__).resolve().parents[2]
DATA_DIR = REPO_ROOT / "docs" / "data"
TARGET = REPO_ROOT / "worlds" / "bbee" / "data.py"

ITEM_CATALOG = DATA_DIR / "23-item_catalog.csv"
POTENTIAL_CATALOG = DATA_DIR / "23-potential_items.csv"
CRYSTAL_CATALOG = DATA_DIR / "23-mind_crystals.csv"
LOCATION_CATALOG = DATA_DIR / "24-location_catalog.csv"
ZONE_BOSS_CATALOG = DATA_DIR / "24-zone_bosses.csv"

BLOCKS = (
    "ITEM_ROWS",
    "POTENTIAL_ROWS",
    "CRYSTAL_ROWS",
    "CRYSTAL_RULE_ROWS",
    "LOCATION_ROWS",
    "ZONE_BOSS_ROWS",
)


def _rows(path: Path) -> list[dict[str, str]]:
    with path.open(newline="", encoding="utf-8") as handle:
        return list(csv.DictReader(handle))


def _begin(name: str) -> str:
    return f"    # BEGIN GENERATED {name}"


def _end(name: str) -> str:
    return f"    # END GENERATED {name}"


def _render(name: str, lines: list[str]) -> str:
    return "\n".join([_begin(name), *lines, _end(name)])


def build_blocks() -> dict[str, str]:
    items = _rows(ITEM_CATALOG)
    potentials = _rows(POTENTIAL_CATALOG)
    crystals = _rows(CRYSTAL_CATALOG)
    locations = _rows(LOCATION_CATALOG)
    zone_bosses = _rows(ZONE_BOSS_CATALOG)

    item_lines = [
        f"    ({int(row['itemId'])}, {row['key']!r}, {row['itemName']!r}, "
        f"{row['category']!r}, {int(row['maxCopies'])}),"
        for row in items
    ]
    potential_lines = [
        f"    ({int(row['actorId'])}, {int(row['orderId'])}, {row['itemKey']!r}),"
        for row in potentials
    ]
    crystal_lines = [
        f"    ({int(row['crystalId'])}, {row['itemKey']!r}),"
        for row in crystals
    ]
    # Per-crystal zone requirement (issue #117).  ``rule_zone`` empty means the
    # location only follows the band rule; zone 1 is free.
    crystal_rule_lines = [
        f"    ({int(row['crystalId'])}, {int(row['rule_zone'])}),"
        for row in crystals
        if (row.get("rule_zone") or "").strip()
    ]
    location_lines = [
        f"    ({int(row['locationId'])}, {row['key']!r}, {row['locationName']!r}, "
        f"{row['family']!r}, {int(row['character']) if row['character'] else 'None'}),"
        for row in locations
    ]

    boss_pairs: set[tuple[int, int]] = set()
    for row in zone_bosses:
        zone = int(row["zone"])
        boss_pairs.add((zone, int(row["bossId"])))
        boss_pairs.add((zone, int(row["otherBossId"])))
    zone_boss_lines = [
        f"    ({zone}, {boss_id})," for zone, boss_id in sorted(boss_pairs)
    ]

    return {
        "ITEM_ROWS": _render("ITEM_ROWS", item_lines),
        "POTENTIAL_ROWS": _render("POTENTIAL_ROWS", potential_lines),
        "CRYSTAL_ROWS": _render("CRYSTAL_ROWS", crystal_lines),
        "CRYSTAL_RULE_ROWS": _render("CRYSTAL_RULE_ROWS", crystal_rule_lines),
        "LOCATION_ROWS": _render("LOCATION_ROWS", location_lines),
        "ZONE_BOSS_ROWS": _render("ZONE_BOSS_ROWS", zone_boss_lines),
    }


def rebuild(text: str, blocks: dict[str, str]) -> str:
    for name in BLOCKS:
        begin = _begin(name)
        end = _end(name)
        start = text.index(begin)
        stop = text.index(end, start)
        text = text[:start] + blocks[name] + text[stop + len(end):]
    return text


def main(argv: list[str] | None = None) -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--write", action="store_true", help="write the regenerated file")
    parser.add_argument("--check", action="store_true", help="fail when the file is stale")
    args = parser.parse_args(argv)

    if not TARGET.is_file():
        raise SystemExit(f"missing world data file: {TARGET}")

    blocks = build_blocks()
    original = TARGET.read_text(encoding="utf-8")
    expected = rebuild(original, blocks)

    if args.write:
        TARGET.write_text(expected, encoding="utf-8")
        print(f"wrote {TARGET}")
        return 0

    if args.check:
        if original == expected:
            print("world catalog data is up to date")
            return 0
        print(
            "world catalog data is stale; run "
            "`python tools/apworld/generate_world_data.py --write`",
            file=sys.stderr,
        )
        return 1

    print("generated blocks are " + ("up to date" if original == expected else "stale"))
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
