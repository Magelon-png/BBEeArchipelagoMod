#!/usr/bin/env python3
"""Run the YAML-less Universal Tracker comparison in CI (issue #59).

Two independent validations exist for the UT contract (discovery 37):

1. ``worlds/bbee/test/test_universal_tracker.py`` regenerates the world from
   ``slot_data`` inside the normal Archipelago test harness.  It is fast and has
   no UT dependency, but it calls ``generate_early`` itself instead of UT.
2. **This script** runs the real Universal Tracker code path: the pinned UT
   checkout writes an empty player YAML for the slot, sets
   ``multiworld.re_gen_passthrough = {game: slot_data}`` and regenerates.
   The seed is then replayed sphere by sphere through ``TrackerCore.updateTracker``
   and compared with the normal (YAML) generation of the same slot data.

How the two halves run without importing two Archipelagos in one process:

* ``--phase dump`` runs in the **AP 0.6.8** checkout (the server version) using
  the AP venv.  It generates the real seed with ``Generate`` + ``Main`` and
  writes the slot data, the entitlement data and every sphere with its items.
* ``--phase ut`` runs in the **UT** checkout (``Tracker_v0.3.8``, AP 0.6.9) using
  the UT venv.  It feeds each dumped slot data through UT's YAML-less generation
  and replays the dumped spheres.  UT's own host settings are configured first
  (see ``_ensure_tracker_settings``): a pristine clone has no ``host.yaml`` and
  its relative ``Players`` folder does not exist, which otherwise makes UT fail
  inside a swallowed traceback.

``--phase all`` (the default) orchestrates both, recreates the checkout/venv when
missing, links ``worlds/bbee`` into the UT checkout and prints one line per
config.  Exit code is non-zero on any mismatch, generation error or checksum
drift.

Pin (verified 2026-11-29):

* repository ``https://github.com/FarisTheAncient/Archipelago.git``
* tag ``Tracker_v0.3.8`` = commit ``d923c759a6e1a5e318635422fce0d47edcff06cb``
* release asset ``tracker.apworld`` (sha256 ``2661cac9…``), published 2026-10-27
* base Archipelago ``0.6.9``; the project server target is 0.6.8, so a strict
  room (``compatibility: 0``) rejects UT at login while the default
  ``compatibility: 2`` accepts it (discovery 37 §10.1).  This script does not
  need a server.

Usage::

    python tools/apworld/run_ut_tests.py
    python tools/apworld/run_ut_tests.py --config n17-full-normal --seed 1
    python tools/apworld/run_ut_tests.py --ut-path /tmp/opencode/ArchipelagoUT

    # one half at a time (debugging)
    /tmp/opencode/ap-venv/bin/python tools/apworld/run_ut_tests.py --phase dump \\
        --ap-path /tmp/opencode/Archipelago --out /tmp/opencode/seeds.json
    /tmp/opencode/ut-venv/bin/python tools/apworld/run_ut_tests.py --phase ut \\
        --ut-path /tmp/opencode/ArchipelagoUT --payload /tmp/opencode/seeds.json
"""

from __future__ import annotations

import argparse
import json
import logging
import os
import shutil
import subprocess
import sys
import tempfile
import warnings
from dataclasses import dataclass
from pathlib import Path

REPO_ROOT = Path(__file__).resolve().parents[2]
WORLD_SOURCE = REPO_ROOT / "worlds" / "bbee"

DEFAULT_AP_PATH = Path(os.environ.get("AP_PATH", "/tmp/opencode/Archipelago"))
DEFAULT_AP_PYTHON = Path(os.environ.get("AP_PYTHON", "/tmp/opencode/ap-venv/bin/python"))
DEFAULT_UT_PATH = Path(os.environ.get("UT_PATH", "/tmp/opencode/ArchipelagoUT"))
DEFAULT_UT_VENV = Path(os.environ.get("UT_VENV", "/tmp/opencode/ut-venv"))

UT_REPO = "https://github.com/FarisTheAncient/Archipelago.git"
UT_REF = "Tracker_v0.3.8"
UT_COMMIT = "d923c759a6e1a5e318635422fce0d47edcff06cb"
UT_BASE_VERSION = "0.6.9"
UT_WORLD = "BlazBlue Entropy Effect"

# Headless subset of UT's ``requirements.txt``: the generator world graph needs
# none of kivy/kivymd/pyshortcuts (those are the tracker UI).  Same set the AP
# 0.6.8 venv uses (tools/seed_simulation/README.md).
UT_HEADLESS_REQUIREMENTS = (
    "colorama==0.4.6",
    "websockets==13.1",
    "jellyfish==1.2.1",
    "jinja2==3.1.6",
    "schema==0.7.8",
    "platformdirs==4.10.1",
    "orjson==3.11.7",
    "pathspec==1.0.4",
    "certifi==2026.10.23",
    "PyYAML==6.0.3",
    "typing_extensions==4.15.0",
    "bsdiff4==1.2.6",
)


@dataclass(frozen=True)
class UtConfig:
    name: str
    n: int
    dlc_owned: tuple[str, ...]
    accessibility: str
    difficulty_model: str = "normal"
    character_selection: str = "all"
    character_count: int | None = None
    goal_character_count: int | None = None


# The three entitlement shapes of bases.py, both accessibility modes: an empty
# YAML defaults to ``minimal``, so ``full`` only matches if slot_data restored it.
CONFIGS: tuple[UtConfig, ...] = tuple(
    UtConfig(
        name=f"n{n}-{accessibility}-normal",
        n=n,
        dlc_owned=dlc_owned,
        accessibility=accessibility,
    )
    for n, dlc_owned in (
        (17, ("Rachel", "Hazama", "Bullet", "Naoto")),
        (15, ("Hazama", "Bullet")),
        (13, ()),
    )
    for accessibility in ("full", "minimal")
) + tuple(
    UtConfig(
        name=f"n{n}-{accessibility}-random",
        n=n,
        dlc_owned=("Rachel", "Hazama", "Bullet", "Naoto"),
        accessibility=accessibility,
        character_selection="random",
        character_count=n,
        goal_character_count=min(n, 3),
    )
    for n in (1, 3)
    for accessibility in ("full", "minimal")
)


# ---------------------------------------------------------------------------
# checkout / venv management
# ---------------------------------------------------------------------------


def ensure_checkout(path: Path, repo: str, ref: str, commit: str, update: bool = True) -> None:
    if not (path / "Generate.py").is_file():
        if path.exists() and any(path.iterdir()):
            raise SystemExit(
                f"{path} exists but is not an Archipelago checkout; "
                "remove it or pass --ut-path."
            )
        print(f"cloning Universal Tracker {ref} into {path}", flush=True)
        path.parent.mkdir(parents=True, exist_ok=True)
        subprocess.run(
            ["git", "clone", "--depth", "1", "--branch", ref, repo, str(path)],
            check=True,
        )

    def head() -> str:
        return subprocess.run(
            ["git", "-C", str(path), "rev-parse", "HEAD"],
            check=True,
            capture_output=True,
            text=True,
        ).stdout.strip()

    if head() == commit:
        return
    if not update:
        raise SystemExit(
            f"{path} is at {head()}, expected the pinned UT {ref} ({commit}). "
            "Re-run without --no-update-ut or check the checkout out manually."
        )
    print(f"fetching Universal Tracker {ref} in {path}", flush=True)
    subprocess.run(
        ["git", "-C", str(path), "fetch", "--depth", "1", "origin", ref], check=True
    )
    subprocess.run(["git", "-C", str(path), "checkout", "--detach", "FETCH_HEAD"], check=True)
    if head() != commit:
        raise SystemExit(
            f"{path} moved to {head()}, expected {commit}; the pin or the tag changed."
        )


def ensure_venv(path: Path, recreate: bool = False) -> Path:
    python = path / "bin" / "python"
    marker = path / ".bbee-ut-headless-requirements"
    wanted = "\n".join(UT_HEADLESS_REQUIREMENTS) + "\n"
    if recreate and path.exists():
        shutil.rmtree(path)
    if not python.is_file():
        print(f"creating UT venv in {path}", flush=True)
        subprocess.run([sys.executable, "-m", "venv", str(path)], check=True)
    installed = marker.read_text(encoding="utf-8") if marker.is_file() else ""
    if installed != wanted:
        print("installing UT headless requirements", flush=True)
        subprocess.run(
            [str(python), "-m", "pip", "install", "--quiet", *UT_HEADLESS_REQUIREMENTS],
            check=True,
        )
        marker.write_text(wanted, encoding="utf-8")
    return python


def install_world(ap_path: Path, *, force: bool = False) -> None:
    """Link ``worlds/bbee`` into an Archipelago checkout (same as the matrix runner)."""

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
        shutil.rmtree(target)
    target.symlink_to(WORLD_SOURCE, target_is_directory=True)


def _prepare_process_env(temp_root: Path) -> None:
    os.environ.setdefault("SKIP_REQUIREMENTS_UPDATE", "1")
    os.environ.setdefault("XDG_CACHE_HOME", str(temp_root / "cache"))
    os.environ.setdefault("XDG_DATA_HOME", str(temp_root / "data"))
    os.environ.setdefault("XDG_CONFIG_HOME", str(temp_root / "config"))
    warnings.filterwarnings("ignore", message=".*_speedups.*")
    logging.disable(logging.CRITICAL)


# ---------------------------------------------------------------------------
# phase 1: normal generation in the AP 0.6.8 checkout
# ---------------------------------------------------------------------------


def write_player_yaml(path: Path, config: UtConfig, seed: int) -> None:
    dlc = ", ".join(config.dlc_owned)
    path.write_text(
        "name: BBEE\n"
        f"game: {UT_WORLD}\n"
        f"{UT_WORLD}:\n"
        f"  accessibility: {config.accessibility}\n"
        "  progression_balancing: 50\n"
        f"  difficulty_model: {config.difficulty_model}\n"
        f"  dlc_owned: [{dlc}]\n"
        "  include_collab_characters: true\n"
        f"  character_selection: {config.character_selection}\n"
        f"  character_count: {config.character_count or config.n}\n"
        "  character_list: []\n"
        f"  goal_character_count: {config.goal_character_count or 3}\n"
        "  trap_percentage: 50\n"
        "  death_link: false\n"
        "  starting_character: random\n",
        encoding="utf-8",
    )


def _sphere_dump(multiworld) -> list[list[dict[str, object]]]:
    """Every sendable sphere with the items the seed really places.

    Mirrors ``worlds/tracker/fuzzer_hook.py`` (``get_sendable_spheres``): events
    and other address-less locations are skipped, and the first empty sphere
    ends the seed.  Under ``accessibility: minimal`` the goal can be reached
    before every location is, so the tail of the seed is not in any sphere; the
    seed's complete location set is dumped separately.
    """

    spheres: list[list[dict[str, object]]] = []
    for sphere in multiworld.get_sendable_spheres():
        placed = [
            {
                "name": location.name,
                "address": location.address,
                "item_name": location.item.name,
                "item_code": location.item.code,
                "item_player": location.item.player,
                "item_classification": int(location.item.classification),
            }
            for location in sphere
            if location.address is not None
        ]
        if not placed:
            break
        spheres.append(sorted(placed, key=lambda entry: entry["name"]))
    return spheres


def phase_dump(args: argparse.Namespace) -> int:
    ap_path: Path = args.ap_path
    if not (ap_path / "Generate.py").is_file():
        raise SystemExit(f"{ap_path} is not an Archipelago checkout.")
    install_world(ap_path, force=args.force_world_link)

    temp_root = Path(tempfile.mkdtemp(prefix="bbee-ut-dump-"))
    _prepare_process_env(temp_root)
    sys.path.insert(0, str(ap_path))

    import Generate
    import Main
    import Utils
    from worlds import AutoWorldRegister

    if UT_WORLD not in AutoWorldRegister.world_types:
        raise SystemExit("The BBEe world failed to load in the AP checkout.")
    if not Utils.version_tuple[:2] == (0, 6) or Utils.version_tuple < (0, 6, 8):
        raise SystemExit(f"This phase is pinned to Archipelago 0.6.x, found {Utils.__version__}.")
    if AutoWorldRegister.world_types[UT_WORLD].ut_can_gen_without_yaml is not True:
        raise SystemExit("ut_can_gen_without_yaml is not set: UT cannot regenerate this world.")

    player_dir = temp_root / "players"
    output_dir = temp_root / "output"
    player_dir.mkdir()
    output_dir.mkdir()

    entries: list[dict[str, object]] = []
    for config in _selected_configs(args):
        for seed in args.seed:
            write_player_yaml(player_dir / "run.yaml", config, seed)
            gen_args = Generate.mystery_argparse(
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
            erargs, real_seed = Generate.main(gen_args)
            multiworld = Main.main(erargs, real_seed)
            if multiworld is None:
                raise SystemExit(f"{config.name} seed {seed}: generation returned no multiworld")
            world = multiworld.worlds[1]
            if world.game != UT_WORLD:
                raise SystemExit(f"{config.name}: slot 1 generated {world.game!r}")
            if len(world.included_actors) != config.n:
                raise SystemExit(
                    f"{config.name}: expected N={config.n}, got {len(world.included_actors)}"
                )
            precollected = [
                [item.name, item.code] for item in multiworld.precollected_items[1]
            ]
            if any(code is not None for _, code in precollected):
                raise SystemExit(
                    f"{config.name}: the only precollect must be the code-None starting event, "
                    f"got {precollected}"
                )
            # AP 0.6.8 builds start_inventory in Main from coded precollects; the
            # attribute only exists on newer trees, so the coded-precollect check
            # above is the authoritative one.
            start_inventory = getattr(multiworld, "start_inventory", {})
            if start_inventory.get(1):
                raise SystemExit(
                    f"{config.name}: start inventory must stay empty, got "
                    f"{dict(start_inventory[1])}"
                )
            slot_payload = json.loads(json.dumps(world.fill_slot_data()))
            entries.append(
                {
                    "config": config.name,
                    "n": config.n,
                    "accessibility": config.accessibility,
                    "seed": seed,
                    "starting_character": world.starting_actor,
                    "starting_item": precollected[0][0] if precollected else "",
                    "precollected": precollected,
                    "slot_data": slot_payload,
                    "datapackage_checksum": world.get_data_package_data()["checksum"],
                    "locations": sorted(
                        location.address
                        for location in multiworld.get_locations(1)
                        if location.address is not None
                    ),
                    "spheres": _sphere_dump(multiworld),
                }
            )
            print(
                f"  dump {config.name} seed {seed}: N={config.n} "
                f"actor={world.starting_actor} spheres={len(entries[-1]['spheres'])}",
                flush=True,
            )

    args.out.parent.mkdir(parents=True, exist_ok=True)
    args.out.write_text(json.dumps({"entries": entries}, indent=1), encoding="utf-8")
    print(f"wrote {len(entries)} normal seeds to {args.out}", flush=True)
    return 0


# ---------------------------------------------------------------------------
# phase 2: UT YAML-less regeneration + sphere replay
# ---------------------------------------------------------------------------


def _one_line(text: str, limit: int = 1200) -> str:
    """Collapse a multi-line traceback into one readable log line."""

    collapsed = " ".join((text or "").split())
    if len(collapsed) <= limit:
        return collapsed
    return collapsed[: limit - 3] + "..."


def _reset_ut_settings_caches(ut_settings) -> None:
    """Drop UT's cached settings object and its one-shot world-group cache.

    ``settings.get_settings`` caches the ``Settings`` instance on the function
    itself, and ``settings._update_cache`` latches the world-group name cache
    on its first call.  Clearing both makes the next lookup rebuild them from
    the now-complete world registry.
    """

    from settings import get_settings

    if getattr(get_settings, "_cache", None) is not None:
        delattr(get_settings, "_cache")
    name_cache = getattr(ut_settings, "_world_settings_name_cache", None)
    if isinstance(name_cache, dict):
        name_cache.clear()
    if hasattr(ut_settings, "_world_settings_name_cache_updated"):
        ut_settings._world_settings_name_cache_updated = False


def _ensure_tracker_settings(ut_settings, TrackerWorld, players_dir: Path):
    """Return a usable tracker settings group for ``TrackerCore``.

    Two independent UT settings behaviours have to be neutralised.  Both are
    ordinary configuration, not monkeypatching:

    1. The world-settings name cache is one-shot.  ``_update_cache`` latches
       ``_world_settings_name_cache_updated`` on its first call; if that call
       happens before ``worlds.tracker`` registers, ``universal_tracker`` is
       never resolvable in the process and ``TrackerWorld.settings`` returns
       ``None``.  Rebuild the caches now that ``import worlds`` has finished.
    2. ``player_files_path`` is a ``UserFolderPath``: a *relative* value is
       resolved against ``Utils.user_path()`` (the UT checkout itself when it is
       writable), not against the process cwd, and the folder must exist or
       reading the value raises ``FileNotFoundError``.  A fresh checkout has no
       host.yaml, so the value is the relative default ``"Players"`` and
       ``TrackerCore._set_host_settings`` dies on it.  Point it at an absolute
       folder we own; the YAML-less path never reads a YAML from it.
    """

    from settings import get_settings

    # Settings registers an atexit autosave when it is constructed; a CI-cached
    # checkout must not keep a temp directory baked into its host.yaml.
    ut_settings.skip_autosave = True

    last_error: Exception | None = None
    for attempt in (1, 2):
        try:
            getattr(get_settings(), "universal_tracker")
            tracker_settings = TrackerWorld.settings
        except Exception as error:
            last_error = error
            tracker_settings = None
        if tracker_settings is not None:
            break
        if attempt == 1:
            _reset_ut_settings_caches(ut_settings)
    else:
        available = sorted(getattr(ut_settings, "_world_settings_name_cache", {}) or {})
        raise SystemExit(
            "Universal Tracker could not resolve its own 'universal_tracker' "
            "settings group, so the YAML-less regeneration cannot run.  World "
            f"groups known to the settings cache: {available or 'none'}.  Last "
            f"error: {type(last_error).__name__}: {last_error}"
        ) from last_error

    players_dir.mkdir(parents=True, exist_ok=True)
    tracker_settings.player_files_path = ut_settings.UserFolderPath(str(players_dir))

    # Validate exactly the way TrackerCore._set_host_settings does, so a broken
    # environment fails here with a clear message instead of inside UT's
    # swallowed generation traceback.
    try:
        tracker_settings["player_files_path"]
    except Exception as error:
        raise SystemExit(
            "Universal Tracker's 'universal_tracker.player_files_path' setting is "
            f"not usable even after pointing it at {players_dir}: "
            f"{type(error).__name__}: {error}"
        ) from error
    return tracker_settings


def phase_ut(args: argparse.Namespace) -> int:
    ut_path: Path = args.ut_path.resolve()
    if not (ut_path / "worlds" / "tracker" / "TrackerCore.py").is_file():
        raise SystemExit(f"{ut_path} is not a Universal Tracker checkout.")
    install_world(ut_path, force=args.force_world_link)
    payload_path = Path(args.payload).resolve()
    result_path = args.result.resolve() if args.result else None

    temp_root = Path(tempfile.mkdtemp(prefix="bbee-ut-run-"))
    _prepare_process_env(temp_root)
    # UT reads its settings from host.yaml paths that are relative to the UT
    # checkout, not to the cwd, but a throwaway cwd keeps get_settings() from
    # picking up a stray host.yaml/options.yaml next to the repository and keeps
    # every generated file out of the checkout.
    os.chdir(temp_root)
    sys.path.insert(0, str(ut_path))

    import Utils
    from NetUtils import NetworkItem
    from worlds import AutoWorldRegister
    from worlds.tracker import UT_VERSION, TrackerWorld
    from worlds.tracker.TrackerCore import TrackerCore

    if UT_WORLD not in AutoWorldRegister.world_types:
        raise SystemExit("The BBEe world failed to load in the UT checkout.")
    if Utils.version_tuple[:3] != tuple(int(part) for part in UT_BASE_VERSION.split(".")):
        raise SystemExit(
            f"The UT checkout reports Archipelago {Utils.__version__}, expected the pinned "
            f"base {UT_BASE_VERSION}.  Re-checkout {args.ut_ref} or bump the pin in this script."
        )
    world_cls = AutoWorldRegister.world_types[UT_WORLD]
    if getattr(world_cls, "disable_ut", False):
        raise SystemExit("The world sets disable_ut: UT cannot track it.")
    if getattr(world_cls, "ut_can_gen_without_yaml", False) is not True:
        raise SystemExit("The world does not opt into UT's YAML-less mode.")

    # Resolve and pin TrackerWorld.settings before any generation runs.  UT's
    # settings cache is one-shot and its Players folder is a required path, so a
    # pristine checkout would otherwise fail inside run_generator with a
    # FileNotFoundError that UT hides behind KeyError('ut_status') in its own
    # logger.  ``players_dir`` is absolute and exists, so the value is valid no
    # matter where the checkout lives or what a cached host.yaml still says.
    import settings as ut_settings

    _ensure_tracker_settings(ut_settings, TrackerWorld, temp_root / "Players")

    # _prepare_process_env silences the import storm from optional world
    # dependencies.  Re-enable ERROR so UT's own ``logger.error(traceback)``
    # from a failed generation reaches the CI log instead of vanishing.
    logging.disable(logging.WARNING)

    entries = json.loads(payload_path.read_text(encoding="utf-8"))["entries"]
    selected = set(_selected_configs(args))
    by_name = {config.name: config for config in CONFIGS}
    logger = logging.getLogger("bbee-ut")
    logger.addHandler(logging.NullHandler())

    failures = 0
    rows: list[dict[str, object]] = []
    print(
        f"Universal Tracker {UT_VERSION} on Archipelago {Utils.__version__} "
        f"({ut_path}); {len(entries)} normal seeds",
        flush=True,
    )
    for entry in entries:
        config = by_name[entry["config"]]
        if config not in selected:
            continue
        row: dict[str, object] = {
            "config": config.name,
            "seed": entry["seed"],
            "locations": len(entry["locations"]),
            "spheres": len(entry["spheres"]),
            "checks": sum(len(sphere) for sphere in entry["spheres"]),
            "status": "ok",
            "detail": "",
        }
        try:
            detail = _run_one_ut(entry, world_cls, TrackerCore, NetworkItem, temp_root, logger)
            if detail:
                row["status"] = "FAIL"
                row["detail"] = detail
                failures += 1
        except Exception as error:  # report the config instead of aborting the run
            import traceback

            traceback.print_exc()
            row["status"] = "ERROR"
            row["detail"] = f"{type(error).__name__}: {error}"
            failures += 1
        rows.append(row)
        print(
            f"  {row['status']:5} {config.name:22} seed={entry['seed']:<3} "
            f"locations={row['locations']:<4} spheres={row['spheres']:<3} "
            f"checks={row['checks']:<4} {row['detail']}"
        )

    print("\nsummary")
    for row in rows:
        print(
            f"  {row['status']:5} {row['config']:22} seed={row['seed']:<3} "
            f"locations={row['locations']:<4} spheres={row['spheres']:<3} "
            f"checks={row['checks']:<4}"
        )
    print(
        f"\n{len(rows) - failures}/{len(rows)} configs match the normal generation"
    )
    if result_path:
        result_path.parent.mkdir(parents=True, exist_ok=True)
        result_path.write_text(json.dumps({"rows": rows}, indent=1), encoding="utf-8")
    return 0 if failures == 0 else 1


def _ut_failure(
    core,
    error: BaseException | None,
    prefix: str,
    fallback: str = "no multiworld and no gen_error recorded",
) -> str:
    """One-line root cause for the result row; full internal traceback to stderr.

    ``TrackerCore.run_generator`` catches its own exceptions, stores the
    traceback in ``core.gen_error`` and returns; its caller then hits an
    unrelated ``KeyError('ut_status')`` while logging with empty
    ``sorting_priorities``.  Reporting that KeyError is useless, so lead with
    the last line of ``gen_error`` (the real cause) and print the whole UT
    traceback once, on stderr, where CI keeps it in the job log.
    """

    trace = (getattr(core, "gen_error", "") or "").strip()
    cause = ""
    if trace:
        lines = [line.strip() for line in trace.splitlines() if line.strip()]
        cause = _one_line(lines[-1] if lines else trace, limit=400)
        print(f"UT internal traceback ({prefix}):\n{trace}\n", file=sys.stderr, flush=True)
    elif getattr(core, "something_has_gone_wrong", False):
        cause = "UT could not import its host settings (HostImportException)"

    if error is not None:
        incidental = f"{type(error).__name__}: {error}"
        if cause and str(error) not in cause:
            return f"{prefix}: {cause} (UT's own error path then raised {incidental})"
        return f"{prefix}: {cause or incidental}"
    return f"{prefix}: {cause or fallback}"


def _run_one_ut(entry, world_cls, TrackerCore, NetworkItem, temp_root: Path, logger) -> str:
    """Regenerate one slot with UT and replay its spheres; returns "" on success."""

    slot_data = entry["slot_data"]
    core = TrackerCore(logger, False, False)
    # ``game``/``slot``/``slot_name``/``team`` are what Connected would supply.
    core.set_slot_params(UT_WORLD, 1, "BBEE", 1)
    # This is the YAML-less entry point: write_empty_yaml + re_gen_passthrough +
    # one generation, exactly as TrackerClient does on Connected.
    try:
        core.initalize_tracker_core(world_cls, slot_data)
    except Exception as error:
        # UT's failure path raises an incidental error (e.g. KeyError
        # 'ut_status'); the real cause is in core.gen_error.
        return _ut_failure(core, error, "UT core initialization failed")
    if core.tracker_disabled:
        return _ut_failure(
            core,
            None,
            "UT disabled tracking",
            fallback="the world asked UT to stop tracking (disable_ut or TrackerException)",
        )
    if core.multiworld is None:
        return _ut_failure(core, None, "UT generation failed")
    if core.player_id != 1 or core.get_current_world() is None:
        return "UT did not register player 1"

    # Version/datapackage drift: UT logs a warning on a checksum mismatch.
    ut_checksum = world_cls.get_data_package_data()["checksum"]
    if ut_checksum != entry["datapackage_checksum"]:
        return (
            "datapackage checksum drift between the server world and the installed world "
            f"({entry['datapackage_checksum']} != {ut_checksum}); UT would only warn"
        )

    # The starting character must survive UT's trim as a code-None event; with
    # zero received items its zone 1 is the only in-logic region.
    precollected = [
        (item.name, item.code) for item in core.multiworld.precollected_items[1]
    ]
    if precollected != [(entry["starting_item"], None)]:
        return (
            f"UT precollect mismatch: expected only the code-None starting event "
            f"{entry['starting_item']!r}, got {precollected}"
        )

    remaining = {
        location.address
        for location in core.multiworld.get_locations(1)
        if location.address is not None
    }
    # The seed's location set (all entitled locations, whatever accessibility
    # left reachable) must be exactly what UT created.
    expected_addresses = set(entry["locations"])
    if remaining != expected_addresses:
        missing = sorted(expected_addresses - remaining)
        extra = sorted(remaining - expected_addresses)
        return (
            "UT location set differs from the seed: "
            f"{len(missing)} missing {missing[:3]}, {len(extra)} extra {extra[:3]}"
        )

    inventory: list[NetworkItem] = []
    for index, sphere in enumerate(entry["spheres"], start=1):
        core.set_missing_locations(set(remaining))
        core.set_items_received(list(inventory))
        state = core.updateTracker()
        in_logic = set(state.in_logic_locations)
        expected = {location["name"] for location in sphere}
        missing = sorted(expected - in_logic)
        extra = sorted(in_logic - expected)
        if missing or extra:
            return (
                f"sphere {index} mismatch: {len(missing)} expected-but-not-in-UT "
                f"{missing[:4]}, {len(extra)} in-UT-but-not-expected {extra[:4]}"
            )
        for location in sphere:
            remaining.discard(location["address"])
            inventory.append(
                NetworkItem(
                    location["item_code"],
                    -2,
                    location["item_player"],
                    location["item_classification"],
                )
            )
    return ""


# ---------------------------------------------------------------------------
# orchestration
# ---------------------------------------------------------------------------


def _selected_configs(args: argparse.Namespace) -> list[UtConfig]:
    if not getattr(args, "config", None):
        return list(CONFIGS)
    wanted = set(args.config)
    unknown = wanted - {config.name for config in CONFIGS}
    if unknown:
        raise SystemExit(f"unknown --config values: {sorted(unknown)}")
    return [config for config in CONFIGS if config.name in wanted]


def phase_all(args: argparse.Namespace) -> int:
    ensure_checkout(
        args.ut_path, args.ut_repo, args.ut_ref, args.ut_commit, update=not args.no_update_ut
    )
    ut_python = ensure_venv(args.ut_venv, recreate=args.recreate_venv)
    install_world(args.ut_path, force=args.force_world_link)
    if not args.ap_python.is_file():
        raise SystemExit(
            f"{args.ap_python} is missing; create the AP venv first "
            "(see tools/seed_simulation/README.md) or pass --ap-python."
        )
    if not (args.ap_path / "Generate.py").is_file():
        raise SystemExit(f"{args.ap_path} is not an Archipelago 0.6.8 checkout; pass --ap-path.")

    temp_root = Path(tempfile.mkdtemp(prefix="bbee-ut-ci-"))
    payload = temp_root / "normal-seeds.json"
    common = [*sum((["--config", config.name] for config in _selected_configs(args)), [])]
    seeds = [*sum((["--seed", str(seed)] for seed in args.seed), [])]
    script = str(Path(__file__).resolve())

    print("phase 1/2: normal generation in the AP 0.6.8 checkout", flush=True)
    dump = subprocess.run(
        [
            str(args.ap_python),
            script,
            "--phase",
            "dump",
            "--ap-path",
            str(args.ap_path),
            "--out",
            str(payload),
            "--force-world-link",
            *common,
            *seeds,
        ]
    )
    if dump.returncode != 0:
        print("normal generation failed; UT comparison not attempted", file=sys.stderr)
        return dump.returncode

    print("\nphase 2/2: YAML-less generation in Universal Tracker", flush=True)
    result = subprocess.run(
        [
            str(ut_python),
            script,
            "--phase",
            "ut",
            "--ut-path",
            str(args.ut_path),
            "--payload",
            str(payload),
            "--result",
            str(temp_root / "ut-result.json"),
            "--force-world-link",
            *common,
        ]
    )
    print(f"\nwork files: {temp_root} (delete freely)")
    return result.returncode


def parse_args(argv: list[str] | None = None) -> argparse.Namespace:
    parser = argparse.ArgumentParser(
        description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter
    )
    parser.add_argument("--phase", choices=("all", "dump", "ut"), default="all")
    parser.add_argument("--config", action="append", choices=[config.name for config in CONFIGS])
    parser.add_argument("--seed", action="append", type=int, help="repeatable, default 1")
    parser.add_argument("--ap-path", type=Path, default=DEFAULT_AP_PATH)
    parser.add_argument("--ap-python", type=Path, default=DEFAULT_AP_PYTHON)
    parser.add_argument("--ut-path", type=Path, default=DEFAULT_UT_PATH)
    parser.add_argument("--ut-repo", default=UT_REPO)
    parser.add_argument("--ut-ref", default=UT_REF)
    parser.add_argument("--ut-commit", default=UT_COMMIT)
    parser.add_argument("--ut-venv", type=Path, default=DEFAULT_UT_VENV)
    parser.add_argument(
        "--no-update-ut", action="store_true", help="never fetch/checkout the UT ref"
    )
    parser.add_argument("--recreate-venv", action="store_true")
    parser.add_argument("--force-world-link", action="store_true")
    parser.add_argument("--out", type=Path, help="dump phase output (default: temp file)")
    parser.add_argument("--payload", type=Path, help="ut phase input")
    parser.add_argument("--result", type=Path, help="ut phase JSON result")
    args = parser.parse_args(argv)
    if not args.seed:
        args.seed = [1]
    if args.phase == "dump" and args.out is None:
        args.out = Path(tempfile.mkdtemp(prefix="bbee-ut-dump-")) / "normal-seeds.json"
    if args.phase == "ut" and args.payload is None:
        parser.error("--phase ut requires --payload")
    return args


def main(argv: list[str] | None = None) -> int:
    args = parse_args(argv)
    if args.phase == "dump":
        return phase_dump(args)
    if args.phase == "ut":
        return phase_ut(args)
    return phase_all(args)


if __name__ == "__main__":
    if os.environ.get("PYTHONHASHSEED") != "0":
        os.environ["PYTHONHASHSEED"] = "0"
        os.execv(sys.executable, [sys.executable, *sys.argv])
    raise SystemExit(main())
