#!/usr/bin/env python3
"""Run the 100-seed generation acceptance matrix for the BBEe apworld.

This is the production equivalent of ``tools/seed_simulation/run_simulation.py``:
it links ``worlds/bbee`` into an Archipelago 0.6.8 checkout and runs the real
``Generate`` + ``Main`` pipeline with ``--skip_output``.  It asserts the hard
graph properties from discovery 38 §8.2 and reports the measured sphere bands.

The world must be importable from ``worlds/bbee``; the script creates that link
when it is missing.  It never writes game assets or into the repository except
the optional CSV output.

Usage::

    python tools/apworld/run_generation_tests.py --seeds 100
    python tools/apworld/run_generation_tests.py --seeds 10 --config n17-full-forced_max
"""

from __future__ import annotations

import argparse
import csv
import os
import statistics
import sys
import tempfile
from dataclasses import dataclass
from pathlib import Path

REPO_ROOT = Path(__file__).resolve().parents[2]
WORLD_SOURCE = REPO_ROOT / "worlds" / "bbee"
DEFAULT_AP_PATH = Path(os.environ.get("AP_PATH", "/tmp/opencode/Archipelago"))
DEFAULT_OUT = REPO_ROOT / "build" / "apworld-generation.csv"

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
        (17, ("Rachel", "Hazama", "Bullet", "Naoto")),
        (15, ("Hazama", "Bullet")),
        (13, ()),
    )
    for accessibility in ("full", "minimal")
    for difficulty in ("native_heat", "forced_max")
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
                f"{target} already exists and is not this world. "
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


def run_one(Generate, Main, player_dir: Path, output_dir: Path, config: SimConfig, seed: int,
            trap_percentage: int):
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


def extract_metrics(multiworld, world, config: SimConfig, seed: int, CollectionState) -> dict:
    player = 1
    real_locations = {loc for loc in multiworld.get_locations(player) if loc.address is not None}
    location_count = len(real_locations)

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
    goal_sphere = None
    first_char_zone_sphere = None
    max_char_zone_sphere = None
    # Character and zone-access names only.
    char_zone_names = {
        item.name
        for item in multiworld.itempool
        if item.name.startswith("Character: ") or item.name.startswith("Zone ")
    }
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

    outlier_reasons: list[str] = []
    if not check_spheres:
        outlier_reasons.append("no check spheres")
    if len(check_spheres) and len(check_spheres[0][1]) != 3:
        outlier_reasons.append(f"sphere 1 has {len(check_spheres[0][1])} checks, expected 3")
    if goal_sphere is None:
        outlier_reasons.append("goal unreachable")
    if config.accessibility == "full" and unreachable:
        outlier_reasons.append(f"{len(unreachable)} unreachable under full")
    if config.accessibility == "full" and progression_unreachable:
        outlier_reasons.append(f"{progression_unreachable} progression items unreachable")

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
        "item_count": len(multiworld.itempool),
        "location_count": location_count,
        "first_char_zone_item_sphere": first_char_zone_sphere
        if first_char_zone_sphere is not None
        else "",
        "max_char_zone_item_sphere": max_char_zone_sphere
        if max_char_zone_sphere is not None
        else "",
        "sphere_sizes": "|".join(str(len(real)) for _, real in check_spheres),
        "status": "ok",
        "outlier_reason": "; ".join(outlier_reasons),
    }


def error_row(config: SimConfig, seed: int, error: BaseException) -> dict:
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


def _numbers(rows: list[dict], field: str) -> list[int]:
    return [
        int(row[field])
        for row in rows
        if row[field] not in ("", None)
    ]


def _fmt(values: list[int]) -> str:
    if not values:
        return "n/a"
    return f"{min(values)}/{statistics.median(values):g}/{max(values)}"


def _percentile(values: list[int], fraction: float) -> float:
    if not values:
        return 0.0
    ordered = sorted(values)
    index = min(len(ordered) - 1, max(0, round(fraction * (len(ordered) - 1))))
    return float(ordered[index])


def print_summary(rows: list[dict]) -> list[str]:
    print("\nconfig                          ok  items=locs  full-unreach  goal(min/med/max)  spheres  goal<=16  cz<=24  all<=26")
    for config in CONFIGS:
        config_rows = [row for row in rows if row["config"] == config.name]
        if not config_rows:
            continue
        ok = [row for row in config_rows if row["status"] == "ok"]
        balanced = all(row["item_count"] == row["location_count"] for row in ok)
        full_unreachable = sum(int(row["unreachable_count"]) for row in ok) if config.accessibility == "full" else 0
        goals = _numbers(ok, "goal_sphere")
        char_zone = _numbers(ok, "max_char_zone_item_sphere")
        spheres = _numbers(ok, "sphere_count")
        print(
            f"{config.name:31} {len(ok):3}/{len(config_rows):<3} "
            f"{'yes' if balanced else 'NO':10}  {full_unreachable:12}  "
            f"{_fmt(goals):17}  {_fmt(spheres):7}  "
            f"{sum(value <= 16 for value in goals) / max(1, len(goals)):8.0%}  "
            f"{sum(value <= 24 for value in char_zone) / max(1, len(char_zone)):5.0%}  "
            f"{sum(value <= 26 for value in spheres) / max(1, len(spheres)):5.0%}"
        )

    print("\ngoal-sphere histogram")
    for accessibility in ("full", "minimal"):
        hist: dict[int, int] = {}
        for row in rows:
            if row["accessibility"] == accessibility and row["status"] == "ok":
                key = int(row["goal_sphere"])
                hist[key] = hist.get(key, 0) + 1
        print(f"  {accessibility:7}: " + ", ".join(f"{key}:{value}" for key, value in sorted(hist.items())))

    print("\nmeasured bands (pooled over seeds with status=ok)")
    for accessibility in ("full", "minimal"):
        subset = [row for row in rows if row["accessibility"] == accessibility and row["status"] == "ok"]
        goals = _numbers(subset, "goal_sphere")
        if goals:
            print(
                f"  {accessibility:7} goal p50={_percentile(goals, 0.50):g} "
                f"p90={_percentile(goals, 0.90):g} p95={_percentile(goals, 0.95):g} "
                f"max={max(goals)}"
            )
        else:
            print(f"  {accessibility:7} goal n/a")

    return check_hard_assertions(rows)


def check_hard_assertions(rows: list[dict]) -> list[str]:
    failures: list[str] = []
    errors = [row for row in rows if row["status"] != "ok"]
    if errors:
        failures.append(f"{len(errors)} generation/fill errors")

    for row in rows:
        if row["status"] != "ok":
            continue
        if int(row["item_count"]) != int(row["location_count"]):
            failures.append(f"{row['config']} seed {row['seed']}: item_count != location_count")
            break
        if not row["sphere_sizes"].split("|")[0] == "3":
            failures.append(f"{row['config']} seed {row['seed']}: sphere 1 is not 3 checks")
            break
        if row["accessibility"] == "full":
            if int(row["unreachable_count"]) != 0:
                failures.append(f"{row['config']} seed {row['seed']}: unreachable locations under full")
                break
            if int(row["progression_unreachable"]) != 0:
                failures.append(f"{row['config']} seed {row['seed']}: progression item unreachable")
                break
        if row["accessibility"] == "minimal" and row["goal_sphere"] == "":
            failures.append(f"{row['config']} seed {row['seed']}: goal unreachable under minimal")
            break

    # Loose measured bands.  The exact measured medians are in discovery 38
    # §5.7; these thresholds only catch a broken graph, not fill variance.
    for config in CONFIGS:
        subset = [row for row in rows if row["config"] == config.name and row["status"] == "ok"]
        if not subset:
            continue
        goals = _numbers(subset, "goal_sphere")
        spheres = _numbers(subset, "sphere_count")
        char_zone = _numbers(subset, "max_char_zone_item_sphere")
        if goals and _percentile(goals, 0.50) > 16:
            failures.append(f"{config.name}: goal median {_percentile(goals, 0.50):g} > 16")
        if goals and max(goals) > 32:
            failures.append(f"{config.name}: goal max {max(goals)} > 32")
        if goals and sum(value <= 16 for value in goals) / len(goals) < 0.85:
            failures.append(f"{config.name}: fewer than 85% of goals by sphere 16")
        if char_zone and sum(value <= 24 for value in char_zone) / len(char_zone) < 0.85:
            failures.append(f"{config.name}: fewer than 85% of char/zone items by sphere 24")
        if config.accessibility == "full" and spheres and sum(value <= 26 for value in spheres) / len(spheres) < 0.85:
            failures.append(f"{config.name}: fewer than 85% of full seeds finish by sphere 26")

    return failures


def parse_args(argv: list[str] | None = None) -> argparse.Namespace:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--ap-path", type=Path, default=DEFAULT_AP_PATH)
    parser.add_argument("--out", type=Path, default=DEFAULT_OUT)
    parser.add_argument("--seeds", type=int, default=100)
    parser.add_argument("--seed-start", type=int, default=1)
    parser.add_argument("--config", action="append", choices=[config.name for config in CONFIGS])
    parser.add_argument("--trap-percentage", type=int, default=50)
    parser.add_argument("--force-world-link", action="store_true")
    parser.add_argument("--keep-temp", action="store_true")
    return parser.parse_args(argv)


def main(argv: list[str] | None = None) -> int:
    args = parse_args(argv)
    ap_path: Path = args.ap_path
    if not (ap_path / "Generate.py").is_file():
        raise SystemExit(f"{ap_path} is not an Archipelago 0.6.8 checkout.")

    install_world(ap_path, force=args.force_world_link)

    temp_root = Path(tempfile.mkdtemp(prefix="bbee-apworld-"))
    os.environ.setdefault("SKIP_REQUIREMENTS_UPDATE", "1")
    os.environ.setdefault("XDG_CACHE_HOME", str(temp_root / "cache"))
    os.environ.setdefault("XDG_DATA_HOME", str(temp_root / "data"))
    os.environ.setdefault("XDG_CONFIG_HOME", str(temp_root / "config"))
    sys.path.insert(0, str(ap_path))

    import logging
    import warnings

    warnings.filterwarnings("ignore", message=".*_speedups.*")
    logging.disable(logging.CRITICAL)

    import Generate
    import Main
    import Utils
    from BaseClasses import CollectionState
    from worlds import AutoWorldRegister

    if "BlazBlue Entropy Effect" not in AutoWorldRegister.world_types:
        raise SystemExit("The BBEe world failed to load. Check the world source and the Archipelago log.")
    if Utils.version_tuple[:3] < (0, 6, 8) or Utils.version_tuple[0] != 0 or Utils.version_tuple[1] != 6:
        raise SystemExit(f"This matrix is pinned to Archipelago 0.6.x, found {Utils.__version__}.")

    selected = [config for config in CONFIGS if not args.config or config.name in args.config]
    seeds = range(args.seed_start, args.seed_start + args.seeds)

    rows: list[dict] = []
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
                        Generate,
                        Main,
                        player_dir,
                        output_dir,
                        config,
                        seed,
                        trap_percentage=args.trap_percentage,
                    )
                    world = multiworld.worlds[1]
                    rows.append(
                        extract_metrics(multiworld, world, config, real_seed, CollectionState)
                    )
                except BaseException as error:  # record fill failures instead of aborting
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
    failures = print_summary(rows)
    if failures:
        print("\nhard assertions: FAIL")
        for failure in failures:
            print(f"  - {failure}")
    else:
        print("\nhard assertions: PASS")
    return 0 if not failures else 1


if __name__ == "__main__":
    if os.environ.get("PYTHONHASHSEED") != "0":
        os.environ["PYTHONHASHSEED"] = "0"
        os.execv(sys.executable, [sys.executable, *sys.argv])
    raise SystemExit(main())
