#!/usr/bin/env python3
"""Run the issue #44 100-seed simulation through the real Archipelago generator.

Prerequisites
-------------
* A checkout of Archipelago 0.6.8 at ``--ap-path`` (default
  ``/tmp/opencode/Archipelago`` or ``$AP_PATH``).
* A Python environment with the Archipelago generator requirements installed
  (see ``tools/seed_simulation/README.md``).

The runner installs ``bbee_world`` into ``<ap-path>/worlds/bbee`` as a symlink,
builds one player YAML per configuration/seed, runs ``Generate.main`` +
``Main.main`` with ``--skip_output``, and extracts the Archipelago spheres.  It
never writes into the repository except the output CSV.
"""

from __future__ import annotations

import argparse
import csv
import logging
import os
import statistics
import sys
import tempfile
import warnings
from dataclasses import dataclass
from pathlib import Path

DEFAULT_TRAP_PERCENTAGE = 53

REPO_ROOT = Path(__file__).resolve().parents[2]
WORLD_SOURCE = Path(__file__).resolve().parent / "bbee_world"
DEFAULT_AP_PATH = Path(os.environ.get("AP_PATH", "/tmp/opencode/Archipelago"))
DEFAULT_OUTPUT = REPO_ROOT / "docs" / "data" / "38-seed_simulation.csv"


@dataclass(frozen=True)
class SimConfig:
    name: str
    n: int
    dlc_owned: tuple[str, ...]
    accessibility: str
    difficulty_model: str


CONFIGS: tuple[SimConfig, ...] = tuple(
    SimConfig(
        name=f"n{n}-{accessibility}-{difficulty}",
        n=n,
        dlc_owned=dlc_owned,
        accessibility=accessibility,
        difficulty_model=difficulty,
    )
    for n, dlc_owned in (
        # N=15 excludes Rachel + Naoto (12 + 10 potential lines), matching the
        # #38 §4.5 arithmetic example; N=13 excludes all four PC DLC packs.
        (17, ("Rachel", "Hazama", "Bullet", "Naoto")),
        (15, ("Hazama", "Bullet")),
        (13, ()),
    )
    for accessibility in ("full", "minimal")
    for difficulty in ("native_heat", "forced_max")
)

CSV_FIELDS = (
    "config",
    "seed",
    "n",
    "accessibility",
    "difficulty_model",
    "starting_character",
    "sphere_count",
    "goal_sphere",
    "unreachable_count",
    "progression_unreachable",
    "item_count",
    "location_count",
    "first_char_zone_item_sphere",
    "max_char_zone_item_sphere",
    "sphere_sizes",
    "status",
    "outlier_reason",
)


def install_world(ap_path: Path, *, force: bool = False) -> None:
    worlds = ap_path / "worlds"
    if not worlds.is_dir():
        raise SystemExit(f"{ap_path} does not look like an Archipelago checkout (missing worlds/).")
    target = worlds / "bbee"
    if target.is_symlink():
        if target.resolve() == WORLD_SOURCE.resolve():
            return
        target.unlink()
    elif target.exists():
        if not force:
            raise SystemExit(
                f"{target} already exists and is not this reference world. "
                "Remove it or pass --force-world-link."
            )
        import shutil

        shutil.rmtree(target)
    target.symlink_to(WORLD_SOURCE, target_is_directory=True)


def write_player_yaml(path: Path, config: SimConfig, trap_percentage: int) -> None:
    dlc = ", ".join(config.dlc_owned)
    path.write_text(
        "name: BBEE\n"
        "game: BlazBlue Entropy Effect\n"
        "BlazBlue Entropy Effect:\n"
        f"  accessibility: {config.accessibility}\n"
        "  progression_balancing: 50\n"
        f"  difficulty_model: {config.difficulty_model}\n"
        f"  dlc_owned: [{dlc}]\n"
        "  include_collab_characters: true\n"
        f"  trap_percentage: {trap_percentage}\n"
        "  death_link: false\n"
        "  starting_character: random\n",
        encoding="utf-8",
    )


def run_one(Generate, Main, CollectionState, player_dir: Path, output_dir: Path, config: SimConfig, seed: int,
            trap_percentage: int = DEFAULT_TRAP_PERCENTAGE):
    write_player_yaml(player_dir / "run.yaml", config, trap_percentage)
    args = Generate.mystery_argparse(
        [
            "--player_files_path",
            str(player_dir),
            "--outputpath",
            str(output_dir),
            "--seed",
            str(seed),
            "--multi",
            "1",
            "--skip_output",
            "--spoiler",
            "0",
            "--log_level",
            "error",
        ]
    )
    erargs, real_seed = Generate.main(args)
    multiworld = Main.main(erargs, real_seed)
    if multiworld is None:
        raise RuntimeError("Archipelago generation returned no multiworld")
    return multiworld, real_seed


def extract_metrics(multiworld, world, config: SimConfig, seed: int, CollectionState) -> dict[str, object]:
    player = 1
    real_locations = {loc for loc in multiworld.get_locations(player) if loc.address is not None}
    location_count = len(real_locations)

    # get_spheres yields real+event locations sphere by sphere.  An empty set
    # marks the start of the unreachable tail.  Keep the event locations too:
    # the milestone events gate zones 5/6, crystals, mind and tactics.
    check_spheres: list[tuple[set, set]] = []
    unreachable = set(real_locations)
    for sphere in multiworld.get_spheres():
        if not sphere:
            break
        real = {loc for loc in sphere if loc.address is not None}
        if not real:
            continue
        check_spheres.append((sphere, real))
        unreachable -= real

    state = CollectionState(multiworld)
    goal_sphere: int | None = None
    first_char_zone_sphere: int | None = None
    max_char_zone_sphere: int | None = None
    char_zone_names = world.character_and_zone_item_names()
    for index, (sphere_all, sphere_real) in enumerate(check_spheres, start=1):
        for location in sphere_all:
            state.collect(location.item, True, location)
        for location in sphere_real:
            if location.item is not None and location.item.name in char_zone_names:
                if first_char_zone_sphere is None:
                    first_char_zone_sphere = index
                max_char_zone_sphere = index
        if goal_sphere is None and multiworld.has_beaten_game(state):
            goal_sphere = index

    progression_unreachable = sum(
        1 for location in unreachable if location.item is not None and location.item.advancement
    )
    item_count = len(multiworld.itempool)

    outlier_reasons: list[str] = []
    if goal_sphere is None:
        outlier_reasons.append("goal unreachable")
    elif goal_sphere > 8:
        outlier_reasons.append(f"goal sphere {goal_sphere} (>8)")
    if max_char_zone_sphere is not None and max_char_zone_sphere > 12:
        outlier_reasons.append(f"character/zone items by sphere {max_char_zone_sphere} (>12)")
    if config.accessibility == "full" and unreachable:
        outlier_reasons.append(f"{len(unreachable)} unreachable under full")
    if config.accessibility == "full" and len(check_spheres) > 15:
        outlier_reasons.append(f"{len(check_spheres)} check spheres (>15)")

    return {
        "config": config.name,
        "seed": seed,
        "n": len(world.entitled_actors),
        "accessibility": config.accessibility,
        "difficulty_model": config.difficulty_model,
        "starting_character": world.starting_actor,
        "sphere_count": len(check_spheres),
        "goal_sphere": goal_sphere if goal_sphere is not None else "",
        "unreachable_count": len(unreachable),
        "progression_unreachable": progression_unreachable,
        "item_count": item_count,
        "location_count": location_count,
        "first_char_zone_item_sphere": first_char_zone_sphere if first_char_zone_sphere is not None else "",
        "max_char_zone_item_sphere": max_char_zone_sphere if max_char_zone_sphere is not None else "",
        "sphere_sizes": "|".join(str(len(real)) for _, real in check_spheres),
        "status": "ok",
        "outlier_reason": "; ".join(outlier_reasons),
    }


def error_row(config: SimConfig, seed: int, error: BaseException) -> dict[str, object]:
    message = f"{type(error).__name__}: {error}".replace("\n", " ")[:500]
    return {
        "config": config.name,
        "seed": seed,
        "n": config.n,
        "accessibility": config.accessibility,
        "difficulty_model": config.difficulty_model,
        "starting_character": "",
        "sphere_count": "",
        "goal_sphere": "",
        "unreachable_count": "",
        "progression_unreachable": "",
        "item_count": "",
        "location_count": "",
        "first_char_zone_item_sphere": "",
        "max_char_zone_item_sphere": "",
        "sphere_sizes": "",
        "status": "error",
        "outlier_reason": message,
    }


def _numbers(rows: list[dict[str, object]], field: str) -> list[int]:
    values = []
    for row in rows:
        value = row[field]
        if value not in ("", None):
            values.append(int(value))
    return values


def _fmt(values: list[int]) -> str:
    if not values:
        return "n/a"
    return f"{min(values)}/{statistics.median(values):g}/{max(values)}"


def print_summary(rows: list[dict[str, object]]) -> list[str]:
    print("\nconfig                          ok  items=locs  full-unreach  goal(min/med/max)  spheres(min/med/max)  goal<=8  cz<=12")
    for config in CONFIGS:
        config_rows = [row for row in rows if row["config"] == config.name]
        if not config_rows:
            continue
        ok = [row for row in config_rows if row["status"] == "ok"]
        balanced = all(row["item_count"] == row["location_count"] for row in ok)
        full_unreachable = sum(int(row["unreachable_count"]) for row in ok) if config.accessibility == "full" else 0
        goals = _numbers(ok, "goal_sphere")
        char_zone = _numbers(ok, "max_char_zone_item_sphere")
        print(
            f"{config.name:31} {len(ok):3}/{len(config_rows):<3} "
            f"{'yes' if balanced else 'NO':10}  {full_unreachable:11}  "
            f"{_fmt(goals):17}  {_fmt(_numbers(ok, 'sphere_count')):20}  "
            f"{_rate(goals, 8):7}  {_rate(char_zone, 12)}"
        )

    print("\ngoal-sphere histogram")
    for accessibility in ("full", "minimal"):
        hist: dict[int, int] = {}
        for row in rows:
            if row["accessibility"] == accessibility and row["status"] == "ok":
                key = int(row["goal_sphere"])
                hist[key] = hist.get(key, 0) + 1
        print(f"  {accessibility:7}: " + ", ".join(f"{key}:{value}" for key, value in sorted(hist.items())))

    print("\nper-sphere check counts (min/median/max across seeds that reach the sphere, full only)")
    full_rows = [row for row in rows if row["accessibility"] == "full" and row["status"] == "ok"]
    max_spheres = max((int(row["sphere_count"]) for row in full_rows), default=0)
    for sphere in range(1, max_spheres + 1):
        sizes = []
        for row in full_rows:
            parts = str(row["sphere_sizes"]).split("|")
            if sphere <= len(parts):
                sizes.append(int(parts[sphere - 1]))
        print(f"  sphere {sphere:2}: {_fmt(sizes)}  (seeds reaching: {len(sizes)})")

    hard_failures: list[str] = []
    errors = [row for row in rows if row["status"] != "ok"]
    if errors:
        hard_failures.append(f"{len(errors)} generation/fill errors")
    mismatched = [
        row for row in rows
        if row["status"] == "ok" and row["item_count"] != row["location_count"]
    ]
    if mismatched:
        hard_failures.append(f"{len(mismatched)} rows with item_count != location_count")
    full_unreachable = [
        row for row in rows
        if row["accessibility"] == "full" and row["status"] == "ok" and int(row["unreachable_count"]) != 0
    ]
    if full_unreachable:
        hard_failures.append(f"{len(full_unreachable)} full-accessibility rows with unreachable locations")
    full_progression_unreachable = [
        row for row in rows
        if row["accessibility"] == "full" and row["status"] == "ok"
        and int(row["progression_unreachable"]) != 0
    ]
    if full_progression_unreachable:
        hard_failures.append(
            f"{len(full_progression_unreachable)} full-accessibility rows with unreachable progression items"
        )
    minimal_goal_missing = [
        row for row in rows
        if row["accessibility"] == "minimal" and row["status"] == "ok" and row["goal_sphere"] == ""
    ]
    if minimal_goal_missing:
        hard_failures.append(f"{len(minimal_goal_missing)} minimal-accessibility rows without a reachable goal")

    if hard_failures:
        print("\nhard assertions: FAIL")
        for failure in hard_failures:
            print(f"  - {failure}")
    else:
        print("\nhard assertions: PASS (item/location counts, full reachability, minimal goal)")

    outliers = [row for row in rows if row["outlier_reason"]]
    print(f"\nrows outside the old #38 design targets: {len(outliers)}/{len(rows)}")
    for row in outliers[:20]:
        print(f"  {row['config']} seed {row['seed']}: {row['outlier_reason']}")
    if len(outliers) > 20:
        print(f"  ... {len(outliers) - 20} more in the CSV")
    return hard_failures


def _rate(values: list[int], target: int) -> str:
    if not values:
        return "n/a"
    return f"{sum(value <= target for value in values) / len(values):.0%}"


def parse_args(argv: list[str] | None = None) -> argparse.Namespace:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--ap-path", type=Path, default=DEFAULT_AP_PATH)
    parser.add_argument("--out", type=Path, default=DEFAULT_OUTPUT)
    parser.add_argument("--seeds", type=int, default=100, help="number of seeds per config")
    parser.add_argument("--seed-start", type=int, default=1)
    parser.add_argument("--config", action="append", choices=[config.name for config in CONFIGS],
                        help="limit to one or more configs (repeatable)")
    parser.add_argument("--trap-percentage", type=int, default=DEFAULT_TRAP_PERCENTAGE,
                        help="override the trap share (0 is the logic-independence check)")
    parser.add_argument("--force-world-link", action="store_true")
    parser.add_argument("--keep-temp", action="store_true")
    return parser.parse_args(argv)


def main(argv: list[str] | None = None) -> int:
    args = parse_args(argv)
    ap_path: Path = args.ap_path
    if not (ap_path / "Generate.py").is_file():
        raise SystemExit(f"{ap_path} is not an Archipelago 0.6.8 checkout.")

    install_world(ap_path, force=args.force_world_link)

    temp_root = Path(tempfile.mkdtemp(prefix="bbee-sim-"))
    os.environ.setdefault("SKIP_REQUIREMENTS_UPDATE", "1")
    os.environ.setdefault("BBEE_DATA_DIR", str(REPO_ROOT / "docs" / "data"))
    os.environ.setdefault("XDG_CACHE_HOME", str(temp_root / "cache"))
    os.environ.setdefault("XDG_DATA_HOME", str(temp_root / "data"))
    os.environ.setdefault("XDG_CONFIG_HOME", str(temp_root / "config"))
    sys.path.insert(0, str(ap_path))

    logging.basicConfig(level=logging.ERROR)
    logging.getLogger("worlds").setLevel(logging.CRITICAL)
    logging.getLogger("Worlds").setLevel(logging.CRITICAL)
    warnings.filterwarnings("ignore", message=".*_speedups.*")
    # Archipelago logs a full traceback for every optional world whose
    # third-party dependency is absent; the reference world does not need them.
    logging.disable(logging.CRITICAL)

    import Generate
    import Main
    import Utils
    from BaseClasses import CollectionState
    from worlds import AutoWorldRegister

    if "BlazBlue Entropy Effect" not in AutoWorldRegister.world_types:
        raise SystemExit(
            "The reference world failed to load. Check the world source and the "
            "Archipelago version, then rerun with logging enabled."
        )

    if Utils.version_tuple[:3] != (0, 6, 8):
        raise SystemExit(f"This simulation is pinned to Archipelago 0.6.8, found {Utils.__version__}.")

    selected = [config for config in CONFIGS if not args.config or config.name in args.config]
    seeds = range(args.seed_start, args.seed_start + args.seeds)

    rows: list[dict[str, object]] = []
    player_dir = temp_root / "players"
    output_dir = temp_root / "output"
    player_dir.mkdir()
    output_dir.mkdir()
    try:
        for config in selected:
            print(f"running {config.name} ({args.seeds} seeds)", flush=True)
            for index, seed in enumerate(seeds, start=1):
                try:
                    multiworld, real_seed = run_one(
                        Generate, Main, CollectionState, player_dir, output_dir, config, seed,
                        trap_percentage=args.trap_percentage,
                    )
                    world = multiworld.worlds[1]
                    rows.append(extract_metrics(multiworld, world, config, real_seed, CollectionState))
                except BaseException as error:  # record fill failures instead of aborting the matrix
                    rows.append(error_row(config, seed, error))
                if index % 25 == 0:
                    print(f"  {index}/{args.seeds}", flush=True)
    finally:
        if not args.keep_temp:
            import shutil

            shutil.rmtree(temp_root, ignore_errors=True)

    args.out.parent.mkdir(parents=True, exist_ok=True)
    with args.out.open("w", newline="", encoding="utf-8") as handle:
        writer = csv.DictWriter(handle, fieldnames=CSV_FIELDS, lineterminator="\n")
        writer.writeheader()
        writer.writerows(rows)

    print(f"\nwrote {len(rows)} rows to {args.out}")
    hard_failures = print_summary(rows)
    return 0 if not hard_failures else 1


if __name__ == "__main__":
    # Archipelago's fill and sphere code iterates sets; pin the string hash seed
    # so two invocations of the command produce byte-identical CSVs.
    if os.environ.get("PYTHONHASHSEED") != "0":
        os.environ["PYTHONHASHSEED"] = "0"
        os.execv(sys.executable, [sys.executable, *sys.argv])
    raise SystemExit(main())
