#!/usr/bin/env python3
"""Run the 100-seed generation acceptance matrix for the BBEe apworld.

This is the production equivalent of ``tools/seed_simulation/run_simulation.py``:
it links ``worlds/bbee`` into an Archipelago 0.6.8 checkout and runs the real
``Generate`` + ``Main`` pipeline with ``--skip_output``.  It asserts the hard
graph properties from discovery 38 §8.2 and reports the measured sphere bands.

The matrix also checks determinism (the first seed of every config is generated
twice) and runs small ``trap_percentage=0`` spot checks.  See
``docs/reference/55-generation-tests.md`` for the contract.

The world must be importable from ``worlds/bbee``; the script creates that link
when it is missing.  It never writes game assets or into the repository except
the optional CSV output.

Usage::

    python tools/apworld/run_generation_tests.py --seeds 100
    python tools/apworld/run_generation_tests.py --seeds 10 --config n17-full-normal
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
    # Appended last so older CSVs stay readable column-by-column: empty for the
    # seeds that are not re-generated, "1"/"0" for the first seed of a config.
    "deterministic",
)

# Metrics compared between the two runs of the determinism check.
DETERMINISM_FIELDS = (
    "starting_character",
    "sphere_sizes",
    "goal_sphere",
    "unreachable_count",
    "progression_unreachable",
    "item_count",
    "location_count",
    "first_char_zone_item_sphere",
    "max_char_zone_item_sphere",
)

EMPTY_SPHERE_REASON = "empty sphere"
NONDETERMINISTIC_REASON = "non-deterministic generation"

# trap_percentage=0 spot checks are small samples; run at most this many seeds.
TRAP0_SEED_LIMIT = 5
# Do not apply the loose measured bands to a handful of seeds: an 85% threshold
# over five rows would require 5/5 and turn fill variance into a false failure.
MIN_BAND_SAMPLE = 10


@dataclass(frozen=True)
class SimConfig:
    name: str
    n: int
    dlc_owned: tuple[str, ...]
    accessibility: str
    difficulty_model: str
    character_selection: str = "all"
    character_count: int | None = None
    goal_character_count: int | None = None
    # None means "use --trap-percentage"; 0 marks a trap-off spot check.
    trap_percentage: int | None = None


BASE_CONFIGS: tuple[SimConfig, ...] = tuple(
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
    for difficulty in ("normal",)
)

# trap_percentage=0 + death_link=false spot checks (discovery 38 §5.7.1).  They
# are generated with the same hard assertions as their base config; only the
# sample size differs.
TRAP0_CONFIGS: tuple[SimConfig, ...] = tuple(
    SimConfig(
        name=f"{config.name}-trap0",
        n=config.n,
        dlc_owned=config.dlc_owned,
        accessibility=config.accessibility,
        difficulty_model=config.difficulty_model,
        trap_percentage=0,
    )
    for config in BASE_CONFIGS
    if config.name in ("n17-full-normal", "n17-minimal-normal")
)

# #153: a subset seed keeps the same hard graph assertions at every tested N.
SUBSET_CONFIGS: tuple[SimConfig, ...] = tuple(
    SimConfig(
        name=f"n{n}-{accessibility}-random",
        n=n,
        dlc_owned=("Rachel", "Hazama", "Bullet", "Naoto"),
        accessibility=accessibility,
        difficulty_model="normal",
        character_selection="random",
        character_count=n,
        goal_character_count=min(n, 3),
    )
    for n in (1, 3, 5)
    for accessibility in ("full", "minimal")
)

CONFIGS: tuple[SimConfig, ...] = BASE_CONFIGS + SUBSET_CONFIGS + TRAP0_CONFIGS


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
        f"  character_selection: {config.character_selection}\n"
        f"  character_count: {config.character_count or config.n}\n"
        "  character_list: []\n"
        f"  goal_character_count: {config.goal_character_count or 3}\n"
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


def run_and_collect(Generate, Main, player_dir: Path, output_dir: Path, config: SimConfig,
                    seed: int, trap_percentage: int, CollectionState) -> dict:
    multiworld, real_seed = run_one(
        Generate, Main, player_dir, output_dir, config, seed, trap_percentage
    )
    world = multiworld.worlds[1]
    return extract_metrics(multiworld, world, config, real_seed, CollectionState)


def extract_metrics(multiworld, world, config: SimConfig, seed: int, CollectionState) -> dict:
    player = 1
    real_locations = {loc for loc in multiworld.get_locations(player) if loc.address is not None}
    location_count = len(real_locations)

    check_spheres: list[tuple[set, set]] = []
    unreachable = set(real_locations)
    state = CollectionState(multiworld)
    goal_sphere = None
    first_char_zone_sphere = None
    max_char_zone_sphere = None
    empty_sphere_before_goal: int | None = None
    # Character and zone-access names only.  #140 keeps the five progressive
    # copies in the itempool; only the first is an early item.
    char_zone_names = {
        item.name
        for item in multiworld.itempool
        if item.name.startswith("Character: ")
        or item.name == "Progressive Zone Access"
    }
    # Iterate the raw spheres so a completely empty sphere is still observable.
    # ``get_spheres`` stops at the first empty sphere (it yields the unreachable
    # set next).  A sphere that only holds address-None event locations is a
    # legitimate milestone sphere; only a sphere with no entries at all before
    # the goal is a graph defect.
    for raw_index, sphere in enumerate(multiworld.get_spheres(), start=1):
        if not sphere:
            if goal_sphere is None:
                empty_sphere_before_goal = raw_index
            break
        real = {loc for loc in sphere if loc.address is not None}
        # Collect every item before testing the goal, including event items.
        for location in sphere:
            state.collect(location.item, True, location)
        if real:
            check_spheres.append((sphere, real))
            unreachable -= real
            index = len(check_spheres)
            for location in real:
                if location.item is not None and location.item.name in char_zone_names:
                    if first_char_zone_sphere is None:
                        first_char_zone_sphere = index
                    max_char_zone_sphere = index
        if goal_sphere is None and multiworld.has_beaten_game(state):
            # ``goal_sphere`` is a check-sphere index, matching sphere_sizes.
            goal_sphere = len(check_spheres)

    progression_unreachable = sum(
        1 for location in unreachable if location.item is not None and location.item.advancement
    )

    outlier_reasons: list[str] = []
    if not check_spheres:
        outlier_reasons.append("no check spheres")
    if len(check_spheres) and len(check_spheres[0][1]) != 3:
        outlier_reasons.append(f"sphere 1 has {len(check_spheres[0][1])} checks, expected 3")
    if empty_sphere_before_goal is not None:
        outlier_reasons.append(
            f"{EMPTY_SPHERE_REASON} {empty_sphere_before_goal} before the goal"
        )
    if goal_sphere is None:
        outlier_reasons.append("goal unreachable")
    if config.accessibility == "full" and unreachable:
        outlier_reasons.append(f"{len(unreachable)} unreachable under full")
    if config.accessibility == "full" and progression_unreachable:
        outlier_reasons.append(f"{progression_unreachable} progression items unreachable")

    return {
        "config": config.name,
        "seed": seed,
        "n": len(world.included_actors),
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
        "deterministic": "",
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
            # A status=ok row can still carry an empty goal_sphere: the goal was
            # unreachable (a sabotaged goal rule, for example).  The hard
            # assertions report that row with its config and seed; the histogram
            # only counts rows that actually measured a goal.  Same guard as
            # ``_numbers``.
            if (
                row["accessibility"] == accessibility
                and row["status"] == "ok"
                and row["goal_sphere"] not in ("", None)
            ):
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
        if row.get("deterministic") == "0":
            failures.append(f"{row['config']} seed {row['seed']}: {NONDETERMINISTIC_REASON}")
            break

    for row in rows:
        if row["status"] != "ok":
            continue
        if int(row["item_count"]) != int(row["location_count"]):
            failures.append(f"{row['config']} seed {row['seed']}: item_count != location_count")
            break
        if not row["sphere_sizes"].split("|")[0] == "3":
            failures.append(f"{row['config']} seed {row['seed']}: sphere 1 is not 3 checks")
            break
        if EMPTY_SPHERE_REASON in row["outlier_reason"]:
            failures.append(f"{row['config']} seed {row['seed']}: empty sphere before the goal")
            break
        if row["goal_sphere"] == "":
            failures.append(
                f"{row['config']} seed {row['seed']}: "
                f"goal unreachable under {row['accessibility']}"
            )
            break
        if row["accessibility"] == "full":
            if int(row["unreachable_count"]) != 0:
                failures.append(f"{row['config']} seed {row['seed']}: unreachable locations under full")
                break
            if int(row["progression_unreachable"]) != 0:
                failures.append(f"{row['config']} seed {row['seed']}: progression item unreachable")
                break

    # Loose measured bands.  The exact measured medians are in discovery 38
    # §5.7; these thresholds only catch a broken graph, not fill variance.
    for config in CONFIGS:
        subset = [row for row in rows if row["config"] == config.name and row["status"] == "ok"]
        # A tiny row count (trap0 spot checks, small --seeds smoke runs) cannot
        # support an 85% band; only the hard per-row assertions apply there.
        if len(subset) < MIN_BAND_SAMPLE:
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
            trap_percentage = (
                config.trap_percentage
                if config.trap_percentage is not None
                else args.trap_percentage
            )
            # The trap-off variants are spot checks, not a second full matrix.
            seed_limit = (
                min(args.seeds, TRAP0_SEED_LIMIT)
                if config.trap_percentage == 0
                else args.seeds
            )
            print(f"running {config.name} ({seed_limit} seeds)", flush=True)
            for index, seed in enumerate(seeds, start=1):
                if index > seed_limit:
                    break
                try:
                    row = run_and_collect(
                        Generate,
                        Main,
                        player_dir,
                        output_dir,
                        config,
                        seed,
                        trap_percentage,
                        CollectionState,
                    )
                    row["deterministic"] = ""
                    if index == 1:
                        # Determinism: regenerate the first seed of every config
                        # and compare only the graph metrics, not fill internals.
                        repeat = run_and_collect(
                            Generate,
                            Main,
                            player_dir,
                            output_dir,
                            config,
                            seed,
                            trap_percentage,
                            CollectionState,
                        )
                        is_deterministic = all(
                            row[field] == repeat[field] for field in DETERMINISM_FIELDS
                        )
                        row["deterministic"] = "1" if is_deterministic else "0"
                        if not is_deterministic:
                            row["outlier_reason"] = "; ".join(
                                reason
                                for reason in (row["outlier_reason"], NONDETERMINISTIC_REASON)
                                if reason
                            )
                    rows.append(row)
                except BaseException as error:  # record fill failures instead of aborting
                    rows.append(error_row(config, seed, error))
                if index % 25 == 0:
                    print(f"  {index}/{seed_limit}", flush=True)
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
