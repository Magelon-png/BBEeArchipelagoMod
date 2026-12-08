"""Catalog access for the reference BBEe Archipelago world.

This module is the only place that reads the committed CSVs.  It deliberately
uses the stable keys and numeric ids from ``docs/data`` instead of hand-counting
anything, so the simulation and the future production world share one source of
truth.

The world is a *reference* implementation for issue #44.  It is not shipped as
the production apworld; it exists so the 100-seed simulation runs through the
real Archipelago generator/fill instead of a look-alike model.
"""

from __future__ import annotations

import csv
import os
from dataclasses import dataclass
from pathlib import Path

GAME = "BlazBlue Entropy Effect"

# tools/seed_simulation/bbee_world/data.py -> repository root when the world is
# used through the harness symlink.  BBEE_DATA_DIR is set by run_simulation.py;
# the fallbacks also cover a copied apworld and a direct run from the repo.
def _find_data_dir() -> Path:
    configured = os.environ.get("BBEE_DATA_DIR")
    if configured:
        return Path(configured)
    for base in (Path(__file__).resolve().parents[3], Path.cwd()):
        candidate = base / "docs" / "data"
        if (candidate / "23-item_catalog.csv").is_file():
            return candidate
    return Path(__file__).resolve().parents[3] / "docs" / "data"


DATA_DIR = _find_data_dir()

ITEM_CATALOG = DATA_DIR / "23-item_catalog.csv"
POTENTIAL_CATALOG = DATA_DIR / "23-potential_items.csv"
CRYSTAL_CATALOG = DATA_DIR / "23-mind_crystals.csv"
LOCATION_CATALOG = DATA_DIR / "24-location_catalog.csv"
ZONE_BOSS_CATALOG = DATA_DIR / "24-zone_bosses.csv"


@dataclass(frozen=True)
class ItemDef:
    item_id: int
    key: str
    name: str
    category: str
    max_copies: int


@dataclass(frozen=True)
class LocationDef:
    location_id: int
    key: str
    name: str
    family: str
    character: int | None


def _read_csv(path: Path) -> list[dict[str, str]]:
    with path.open(newline="", encoding="utf-8") as handle:
        return list(csv.DictReader(handle))


# ---------------------------------------------------------------------------
# Items
# ---------------------------------------------------------------------------

_ITEM_ROWS = _read_csv(ITEM_CATALOG)
ITEM_DEFS: tuple[ItemDef, ...] = tuple(
    ItemDef(
        item_id=int(row["itemId"]),
        key=row["key"],
        name=row["itemName"],
        category=row["category"],
        max_copies=int(row["maxCopies"]),
    )
    for row in _ITEM_ROWS
)

ITEM_BY_KEY = {item.key: item for item in ITEM_DEFS}
ITEM_BY_NAME = {item.name: item for item in ITEM_DEFS}
ITEM_NAME_TO_ID = {item.name: item.item_id for item in ITEM_DEFS}

# 17 BaseActorConf.actorId rows, in catalog order.
ACTORS: tuple[int, ...] = tuple(
    int(item.key.rsplit("_", 1)[1])
    for item in ITEM_DEFS
    if item.key.startswith("bbee_item_character_")
)
ACTOR_SET = frozenset(ACTORS)

ACTOR_NAMES: dict[int, str] = {
    actor: ITEM_BY_KEY[f"bbee_item_character_{actor}"].name.removeprefix("Character: ")
    for actor in ACTORS
}

CHARACTER_ITEM_BY_ACTOR: dict[int, ItemDef] = {
    actor: ITEM_BY_KEY[f"bbee_item_character_{actor}"] for actor in ACTORS
}

# The four PC DLC packs (discovery 21 §3.1).  ICEY and The Prisoner are
# unlockType=6 collab characters, not DLC, controlled by include_collab_characters.
DLC_ACTOR_BY_TAG: dict[str, int] = {
    "Rachel": 100401,
    "Hazama": 101401,
    "Bullet": 102201,
    "Naoto": 103101,
}
DLC_TAGS = tuple(DLC_ACTOR_BY_TAG)
DLC_ACTORS = frozenset(DLC_ACTOR_BY_TAG.values())
COLLAB_ACTORS = frozenset((103701, 103801))

# This harness is deliberately frozen at the #44 (catalog 1.x) item model: it still
# models the five per-zone access items. The production world moved to one
# Progressive Zone Access family in 2.0.0, so importing this module against the 4.x
# catalog is unsupported. Fail with the documented alternative instead of a KeyError.
if "bbee_item_zone_access_2" not in ITEM_BY_KEY:
    raise RuntimeError(
        "tools/seed_simulation is frozen at the pre-2.0 catalog (five Zone 2..6 "
        "Access items); the committed docs/data catalog now uses Progressive Zone "
        "Access. Use tools/apworld/run_generation_tests.py for the current matrix."
    )

ZONE_ACCESS_ITEM_BY_ZONE: dict[int, ItemDef] = {
    zone: ITEM_BY_KEY[f"bbee_item_zone_access_{zone}"] for zone in range(2, 7)
}

_POTENTIAL_ROWS = _read_csv(POTENTIAL_CATALOG)
POTENTIAL_ITEM_BY_KEY: dict[str, ItemDef] = {
    row["itemKey"]: ItemDef(
        item_id=int(row["itemId"]),
        key=row["itemKey"],
        name=row["itemName"],
        category=ITEM_BY_KEY[row["itemKey"]].category,
        max_copies=1,
    )
    for row in _POTENTIAL_ROWS
}

POTENTIAL_ITEMS_BY_ACTOR: dict[int, tuple[ItemDef, ...]] = {
    actor: tuple(
        POTENTIAL_ITEM_BY_KEY[row["itemKey"]]
        for row in _POTENTIAL_ROWS
        if int(row["actorId"]) == actor
    )
    for actor in ACTORS
}

MIND_UPGRADE_ITEM = ITEM_BY_KEY["bbee_item_mind_upgrade"]

_CRYSTAL_ROWS = _read_csv(CRYSTAL_CATALOG)
CRYSTAL_ITEM_BY_ID: dict[int, ItemDef] = {
    int(row["crystalId"]): ITEM_BY_KEY[row["itemKey"]] for row in _CRYSTAL_ROWS
}
CRYSTAL_ID_BY_ITEM_KEY: dict[str, int] = {
    row["itemKey"]: int(row["crystalId"]) for row in _CRYSTAL_ROWS
}

TRAP_ITEM_KEYS = ("bbee_item_trap_short", "bbee_item_trap_burst", "bbee_item_trap_run")
TRAP_ITEMS = tuple(ITEM_BY_KEY[key] for key in TRAP_ITEM_KEYS)
FILLER_ITEM_KEYS = (
    "bbee_item_filler_ep",
    "bbee_item_filler_heal",
    "bbee_item_filler_ap",
    "bbee_item_filler_frag",
)
FILLER_ITEMS = tuple(ITEM_BY_KEY[key] for key in FILLER_ITEM_KEYS)

# ---------------------------------------------------------------------------
# Locations
# ---------------------------------------------------------------------------

_LOCATION_ROWS = _read_csv(LOCATION_CATALOG)
LOCATION_DEFS: tuple[LocationDef, ...] = tuple(
    LocationDef(
        location_id=int(row["locationId"]),
        key=row["key"],
        name=row["locationName"],
        family=row["family"],
        character=int(row["character"]) if row["character"] else None,
    )
    for row in _LOCATION_ROWS
)

LOCATION_BY_KEY = {loc.key: loc for loc in LOCATION_DEFS}
LOCATION_BY_NAME = {loc.name: loc for loc in LOCATION_DEFS}
LOCATION_NAME_TO_ID = {loc.name: loc.location_id for loc in LOCATION_DEFS}

ZONE_LOCATION: dict[tuple[int, int], LocationDef] = {}
ZONE_BOSS_LOCATIONS: dict[tuple[int, int], tuple[LocationDef, ...]] = {}
CLEAR_LOCATION: dict[int, LocationDef] = {}
SHARED_BOSS_LOCATIONS: dict[int, LocationDef] = {}
MIND_LEVEL_LOCATION: dict[int, LocationDef] = {}
TACTICS_LOCATION: dict[int, LocationDef] = {}
CRYSTAL_LOCATION: dict[int, LocationDef] = {}

for _loc in LOCATION_DEFS:
    _key = _loc.key
    if _loc.family == "zone":
        _actor, _zone = _key.removeprefix("bbee_").rsplit("_zone_", 1)[0], int(_key.rsplit("_", 1)[1])
        ZONE_LOCATION[(int(_actor), _zone)] = _loc
    elif _loc.family == "clear":
        CLEAR_LOCATION[int(_key.removeprefix("bbee_").removesuffix("_clear"))] = _loc
    elif _loc.family == "shared_boss":
        SHARED_BOSS_LOCATIONS[int(_key.removeprefix("bbee_boss_"))] = _loc
    elif _loc.family == "mind_level":
        MIND_LEVEL_LOCATION[int(_key.removeprefix("bbee_mind_level_"))] = _loc
    elif _loc.family == "tactics":
        TACTICS_LOCATION[int(_key.removeprefix("bbee_tactics_"))] = _loc
    elif _loc.family == "mind_crystal":
        CRYSTAL_LOCATION[int(_key.removeprefix("bbee_mind_crystal_"))] = _loc

# Resolve the two zone bosses per (actor, zone) from the boss table.
_BOSS_ZONE: dict[int, int] = {}
for _row in _read_csv(ZONE_BOSS_CATALOG):
    _BOSS_ZONE[int(_row["bossId"])] = int(_row["zone"])
    _BOSS_ZONE[int(_row["otherBossId"])] = int(_row["zone"])

for _loc in LOCATION_DEFS:
    if _loc.family != "zone_boss":
        continue
    _actor_part, _boss_part = _loc.key.removeprefix("bbee_").rsplit("_zoneboss_", 1)
    _actor, _boss = int(_actor_part), int(_boss_part)
    _zone = _BOSS_ZONE[_boss]
    ZONE_BOSS_LOCATIONS[(_actor, _zone)] = (
        *ZONE_BOSS_LOCATIONS.get((_actor, _zone), ()),
        _loc,
    )

ZONE_BOSS_LOCATIONS = {
    key: tuple(sorted(value, key=lambda entry: entry.location_id))
    for key, value in ZONE_BOSS_LOCATIONS.items()
}

ZONE_BOSSES_BY_ZONE: dict[int, tuple[int, ...]] = {
    zone: tuple(sorted(boss for boss, boss_zone in _BOSS_ZONE.items() if boss_zone == zone))
    for zone in range(1, 5)
}

# ---------------------------------------------------------------------------
# Sanity checks: the world's static name maps must be complete and unique.
# ---------------------------------------------------------------------------

assert len(ITEM_DEFS) == len(_ITEM_ROWS), (
    f"expected one item definition per catalog row, got {len(ITEM_DEFS)}"
)
assert len(ITEM_NAME_TO_ID) == len(ITEM_DEFS), "duplicate item names in the catalog"
assert len(LOCATION_DEFS) == len(_LOCATION_ROWS), (
    f"expected one location definition per catalog row, got {len(LOCATION_DEFS)}"
)
assert len(LOCATION_NAME_TO_ID) == len(LOCATION_DEFS), "duplicate location names in the catalog"
assert len(ACTORS) == 17
assert len(POTENTIAL_ITEMS_BY_ACTOR) == 17
assert sum(len(items) for items in POTENTIAL_ITEMS_BY_ACTOR.values()) == 171
assert len(CRYSTAL_ITEM_BY_ID) == 42
assert len(CRYSTAL_LOCATION) == 39
assert len(MIND_LEVEL_LOCATION) == 49
assert len(TACTICS_LOCATION) == 10
assert len(SHARED_BOSS_LOCATIONS) == 3
assert len(ZONE_LOCATION) == 17 * 6
assert len(ZONE_BOSS_LOCATIONS) == 17 * 4
assert all(len(ZONE_BOSS_LOCATIONS[(actor, zone)]) == 2 for actor in ACTORS for zone in range(1, 5))
assert all(len(ZONE_BOSSES_BY_ZONE[zone]) == 2 for zone in range(1, 5))


def actor_name(actor: int) -> str:
    return ACTOR_NAMES[actor]


def region_zone_name(actor: int, zone: int) -> str:
    return f"{actor_name(actor)} Zone {zone}"


def region_crystal_name(crystal_id: int) -> str:
    return f"Mind Crystal {crystal_id}"


def entitled_actors(dlc_owned: set[str], include_collab_characters: bool) -> list[int]:
    """Return the dynamic entitled actor set from the player-declared DLC list."""
    excluded = {DLC_ACTOR_BY_TAG[tag] for tag in DLC_TAGS if tag not in dlc_owned}
    if not include_collab_characters:
        excluded |= COLLAB_ACTORS
    return [actor for actor in ACTORS if actor not in excluded]
