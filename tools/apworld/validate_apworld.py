#!/usr/bin/env python3
"""End-to-end validation of a built ``.apworld`` with a real Archipelago install.

The artifact must have the ``.apworld`` extension.  This script does **not** import
the world from source: it installs only the artifact into a clean ``worlds`` folder,
runs the real ``Generate.py`` CLI to produce a seed, starts the real
``MultiServer.py`` on that seed, and connects a real Archipelago protocol client.
The client verifies the ``Connected`` packet, the ``slot_data`` maps and the
checked/missing location set, sends one location check, reconnects, and verifies the
server accepted it.

Usage::

    # full artifact validation (generates, starts a local server, connects)
    python tools/apworld/validate_apworld.py \\
        --ap-path /path/to/Archipelago --apworld dist/bbee.apworld

    # validate an already-running server (for example the Docker test server)
    python tools/apworld/validate_apworld.py \\
        --ap-path /path/to/Archipelago --address ws://127.0.0.1:38281

The AP checkout must not contain a loose ``worlds/bbee`` directory in the full mode;
the script uses the artifact in isolation and removes it afterwards. The
``--address`` mode only needs ``NetUtils.py``/``Utils.py`` from the AP checkout and
does not touch the world source or artifact.
"""

from __future__ import annotations

import argparse
import asyncio
import csv
import json
import os
import re
import socket
import subprocess
import sys
import tempfile
import time
import zipfile
from pathlib import Path
from typing import Sequence

REPO_ROOT = Path(__file__).resolve().parents[2]
DEFAULT_AP_PATH = Path(os.environ.get("AP_PATH", "/tmp/opencode/Archipelago"))
DEFAULT_APWORLD = REPO_ROOT / "dist" / "bbee.apworld"
GAME = "BlazBlue Entropy Effect"
PLAYER_NAME = "BBEETest"
GENERATED_SEED_SUFFIX = ".zip"  # the generated game archive, not the apworld
EXPECTED_WORLD_VERSION = json.loads(
    (REPO_ROOT / "worlds" / "bbee" / "archipelago.json").read_text(encoding="utf-8")
)["world_version"]

_VERSION_PY = (REPO_ROOT / "worlds" / "bbee" / "version.py").read_text(encoding="utf-8")
_SCHEMA_MATCH = re.search(r"^SCHEMA_VERSION\s*=\s*(\d+)", _VERSION_PY, re.MULTILINE)
if _SCHEMA_MATCH is None:
    raise RuntimeError("could not read SCHEMA_VERSION from worlds/bbee/version.py")
EXPECTED_SCHEMA_VERSION = int(_SCHEMA_MATCH.group(1))


def _catalog_count(name: str) -> int:
    with (REPO_ROOT / "docs" / "data" / name).open(newline="", encoding="utf-8") as handle:
        return sum(1 for _ in csv.DictReader(handle))


# Derive the expected counts from the committed catalogs so this validator does
# not drift when an append-only item/location change ships.
EXPECTED_ITEM_COUNT = _catalog_count("23-item_catalog.csv")
EXPECTED_LOCATION_COUNT = _catalog_count("24-location_catalog.csv")


class ValidationError(RuntimeError):
    pass


def _free_port() -> int:
    with socket.socket(socket.AF_INET, socket.SOCK_STREAM) as sock:
        sock.bind(("127.0.0.1", 0))
        return int(sock.getsockname()[1])


def _wait_for_port(port: int, process: subprocess.Popen, timeout: float) -> None:
    deadline = time.monotonic() + timeout
    while time.monotonic() < deadline:
        if process.poll() is not None:
            output = process.stdout.read() if process.stdout else ""
            raise ValidationError(f"MultiServer exited before opening port {port}:\n{output}")
        try:
            with socket.create_connection(("127.0.0.1", port), timeout=0.5):
                return
        except OSError:
            time.sleep(0.2)
    raise ValidationError(f"MultiServer did not open port {port} within {timeout}s")


DEFAULT_DLC = ("Rachel", "Hazama", "Bullet", "Naoto")


def _write_player_yaml(
    path: Path,
    slot_name: str,
    death_link: bool = False,
    dlc_owned: Sequence[str] = DEFAULT_DLC,
) -> None:
    path.write_text(
        "name: {name}\n"
        "game: {game}\n"
        "{game}:\n"
        "  accessibility: full\n"
        "  progression_balancing: 50\n"
        "  difficulty_model: normal\n"
        "  dlc_owned: [{dlc_owned}]\n"
        "  include_collab_characters: true\n"
        "  trap_percentage: 50\n"
        "  death_link: {death_link}\n"
        "  starting_character: random\n".format(
            name=slot_name,
            game=GAME,
            dlc_owned=", ".join(dlc_owned),
            death_link="true" if death_link else "false",
        ),
        encoding="utf-8",
    )


def _run_generation(
    ap_path: Path,
    apworld_name: str,
    temp_root: Path,
    seed: int,
    slot_name: str,
    death_link: bool = False,
    extra_slots: Sequence[str] = (),
    dlc_owned: Sequence[str] = DEFAULT_DLC,
) -> Path:
    player_dir = temp_root / "players"
    output_dir = temp_root / "output"
    player_dir.mkdir(parents=True, exist_ok=True)
    output_dir.mkdir(parents=True, exist_ok=True)
    _write_player_yaml(player_dir / "bbee.yaml", slot_name, death_link, dlc_owned)
    for index, extra in enumerate(extra_slots, start=1):
        _write_player_yaml(player_dir / f"bbee-{index}.yaml", extra, death_link, dlc_owned)

    env = os.environ.copy()
    env["SKIP_REQUIREMENTS_UPDATE"] = "1"
    env["PYTHONHASHSEED"] = "0"
    command = [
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
    ]
    result = subprocess.run(
        command,
        cwd=ap_path,
        env=env,
        stdin=subprocess.DEVNULL,
        capture_output=True,
        text=True,
        timeout=600,
    )
    if result.returncode != 0:
        raise ValidationError(
            "Generate.py failed:\n"
            f"stdout:\n{result.stdout}\n"
            f"stderr:\n{result.stderr}"
        )

    seed_archives = sorted(output_dir.glob(f"AP_*{GENERATED_SEED_SUFFIX}"))
    if len(seed_archives) != 1:
        raise ValidationError(
            f"expected one generated seed archive (AP_*.zip), found {seed_archives}"
        )
    seed_archive = seed_archives[0]
    with zipfile.ZipFile(seed_archive) as archive:
        names = archive.namelist()
        spoilers = [name for name in names if name.endswith("_Spoiler.txt")]
        multidata = [name for name in names if name.endswith(".archipelago")]
        if len(spoilers) != 1 or len(multidata) != 1:
            raise ValidationError(f"generated seed archive has unexpected contents: {names}")
        spoiler = archive.read(spoilers[0]).decode("utf-8", errors="replace")
        if GAME not in spoiler:
            raise ValidationError("generated spoiler does not mention the game")
        multidata_path = temp_root / "multidata.archipelago"
        multidata_path.write_bytes(archive.read(multidata[0]))
    print(
        f"generated seed archive: {seed_archive.name} from {apworld_name} "
        "(AP_*.zip is the game seed output; the world artifact is .apworld)"
    )
    return multidata_path


async def _read_until(websocket, command: str, timeout: float) -> dict:
    from NetUtils import decode

    while True:
        raw = await asyncio.wait_for(websocket.recv(), timeout=timeout)
        for packet in decode(raw):
            if packet.get("cmd") == command:
                return packet


async def _handshake(
    websocket,
    timeout: float,
    *,
    slot_name: str = PLAYER_NAME,
    game: str = GAME,
    send_check: int | None = None,
) -> dict:
    from NetUtils import decode, encode
    import Utils

    await _read_until(websocket, "RoomInfo", timeout)
    connect = {
        "cmd": "Connect",
        "password": None,
        "name": slot_name,
        "version": Utils.version_tuple,
        "tags": [],
        "items_handling": 0b111,
        "uuid": Utils.get_unique_identifier(),
        "game": game,
        "slot_data": True,
    }
    await websocket.send(encode([connect]))

    connected = None
    while connected is None:
        raw = await asyncio.wait_for(websocket.recv(), timeout=timeout)
        for packet in decode(raw):
            if packet.get("cmd") == "ConnectionRefused":
                raise ValidationError(f"server refused the client: {packet}")
            if packet.get("cmd") == "Connected":
                connected = packet

    if send_check is not None:
        await websocket.send(encode([{"cmd": "LocationChecks", "locations": [send_check]}]))
        await asyncio.sleep(0.5)

    return connected


def _ws_url(address: str) -> str:
    return address if "://" in address else f"ws://{address}"


async def _validate_session(
    address: str, timeout: float, *, slot_name: str = PLAYER_NAME, game: str = GAME
) -> dict:
    import websockets

    async with websockets.connect(
        _ws_url(address),
        ping_interval=None,
        ping_timeout=None,
        max_size=None,
    ) as websocket:
        return await _handshake(
            websocket, timeout, slot_name=slot_name, game=game
        )


async def _send_check_and_reconnect(
    address: str,
    location_id: int,
    timeout: float,
    *,
    slot_name: str = PLAYER_NAME,
    game: str = GAME,
) -> dict:
    import websockets

    async with websockets.connect(
        _ws_url(address),
        ping_interval=None,
        ping_timeout=None,
        max_size=None,
    ) as websocket:
        await _handshake(
            websocket, timeout, slot_name=slot_name, game=game, send_check=location_id
        )
    return await _validate_session(
        address, timeout, slot_name=slot_name, game=game
    )


def _validate_slot_data(connected: dict, *, game: str = GAME) -> int:
    slot_data = connected.get("slot_data")
    if not isinstance(slot_data, dict):
        raise ValidationError("Connected packet did not include slot_data")

    slot = connected.get("slot")
    slot_info = connected.get("slot_info") or {}
    info = slot_info.get(str(slot), slot_info.get(slot))
    if info is not None and len(info) > 1 and info[1] != game:
        raise ValidationError(
            f"Connected slot game is {info[1]!r}, expected {game!r}"
        )

    required = {
        "schema_version",
        "world_version",
        "catalog_version",
        "starting_character",
        "characters",
        "dlc_characters",
        "death_link",
        "options",
        "item_ids",
        "item_keys",
        "location_ids",
        "location_keys",
        "trap_items",
        "zone_access_items",
    }
    missing = required - set(slot_data)
    if missing:
        raise ValidationError(f"slot_data is missing fields: {sorted(missing)}")
    if slot_data["schema_version"] != EXPECTED_SCHEMA_VERSION:
        raise ValidationError(
            f"unexpected schema_version {slot_data['schema_version']!r}, "
            f"expected {EXPECTED_SCHEMA_VERSION}"
        )
    if slot_data["world_version"] != EXPECTED_WORLD_VERSION:
        raise ValidationError(
            f"unexpected world_version {slot_data['world_version']!r}, "
            f"expected {EXPECTED_WORLD_VERSION!r}"
        )
    if len(slot_data["item_ids"]) != EXPECTED_ITEM_COUNT:
        raise ValidationError(
            f"item_ids has {len(slot_data['item_ids'])} entries, expected {EXPECTED_ITEM_COUNT}"
        )
    if len(slot_data["location_ids"]) != EXPECTED_LOCATION_COUNT:
        raise ValidationError(
            f"location_ids has {len(slot_data['location_ids'])} entries, "
            f"expected {EXPECTED_LOCATION_COUNT}"
        )
    options = slot_data["options"]
    dlc_owned = options.get("dlc_owned")
    include_collab = options.get("include_collab_characters")
    if not isinstance(dlc_owned, list) or not all(isinstance(tag, str) for tag in dlc_owned):
        raise ValidationError("options.dlc_owned is not a string list")
    if not isinstance(include_collab, bool):
        raise ValidationError("options.include_collab_characters is not a boolean")
    # Four PC character packs and two collab actors (discovery 21/38).
    expected_n = 17 - (4 - len(set(dlc_owned))) - (0 if include_collab else 2)
    if len(slot_data["characters"]) != expected_n - 1:
        raise ValidationError(
            f"characters has {len(slot_data['characters'])} entries, "
            f"expected {expected_n - 1} for N={expected_n}"
        )
    if not isinstance(slot_data["starting_character"], int):
        raise ValidationError("starting_character is not an integer")
    if not isinstance(slot_data["death_link"], bool):
        raise ValidationError("death_link is not a boolean")

    checked = set(connected.get("checked_locations", ()))
    missing_locations = set(connected.get("missing_locations", ()))
    declared = {int(key) for key in slot_data["location_ids"]}

    # The published maps are the full 17-actor catalog. A seed with excluded actors
    # places only the entitled actors' zone/zone-boss/clear locations, so remove the
    # excluded actors' keys before comparing with the server set (N=17 keeps the old
    # exact equality).
    entitled = {int(slot_data["starting_character"]), *slot_data["characters"]}
    zone_actors = {
        int(key.split("_")[1])
        for key in slot_data["location_ids"].values()
        if key.startswith("bbee_") and "_zone_" in key
    }
    excluded = zone_actors - entitled
    absent = {
        int(location_id)
        for location_id, key in slot_data["location_ids"].items()
        if any(key.startswith(f"bbee_{actor}_") for actor in excluded)
    }
    expected = declared - absent
    if checked | missing_locations != expected:
        raise ValidationError(
            "server checked ∪ missing does not equal the placed slot_data.location_ids "
            f"({len(checked | missing_locations)} != {len(expected)}; "
            f"excluded actors={sorted(excluded)})"
        )
    if not missing_locations:
        raise ValidationError("all locations are already checked; nothing to test")
    if connected.get("checked_locations") is None:
        raise ValidationError("Connected packet did not include checked_locations")

    return min(missing_locations)


def _start_server(ap_path: Path, multidata: Path, port: int, env: dict) -> subprocess.Popen:
    return subprocess.Popen(
        [
            sys.executable,
            str(ap_path / "MultiServer.py"),
            str(multidata),
            "--host",
            "127.0.0.1",
            "--port",
            str(port),
            "--disable_save",
            "--loglevel",
            "error",
        ],
        cwd=ap_path,
        env=env,
        stdin=subprocess.DEVNULL,
        stdout=subprocess.PIPE,
        stderr=subprocess.STDOUT,
        text=True,
    )


def _run_async(coroutine):
    return asyncio.run(coroutine)


def parse_args(argv: list[str] | None = None) -> argparse.Namespace:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--ap-path", type=Path, default=DEFAULT_AP_PATH)
    parser.add_argument("--apworld", type=Path, default=DEFAULT_APWORLD)
    parser.add_argument("--seed", type=int, default=12345)
    parser.add_argument("--timeout", type=float, default=60.0)
    parser.add_argument("--keep-temp", action="store_true")
    parser.add_argument(
        "--address",
        help=(
            "validate an already-running server instead of generating/starting one; "
            "for example ws://127.0.0.1:38281"
        ),
    )
    parser.add_argument("--slot-name", default=PLAYER_NAME)
    parser.add_argument("--game", default=GAME)
    parser.add_argument(
        "--dlc",
        nargs="*",
        default=list(DEFAULT_DLC),
        help=(
            "DLC tags declared to the world when generating a fresh seed (default: "
            "all four PC packs). `--address` ignores this flag."
        ),
    )
    return parser.parse_args(argv)


def _probe(address: str, args: argparse.Namespace, *, require_fresh: bool) -> None:
    connected = _run_async(
        _validate_session(
            address, args.timeout, slot_name=args.slot_name, game=args.game
        )
    )
    location_id = _validate_slot_data(connected, game=args.game)
    checked_count = len(connected.get("checked_locations", ()))
    missing_count = len(connected.get("missing_locations", ()))
    if require_fresh and checked_count:
        raise ValidationError(
            "fresh generated seed already has checked locations: "
            f"{sorted(connected['checked_locations'])[:5]}"
        )

    print(
        "Connected: "
        f"slot={connected['slot']} team={connected['team']} "
        f"checked={checked_count} missing={missing_count} "
        f"slot_data={len(connected['slot_data'])} fields"
    )

    reconnected = _run_async(
        _send_check_and_reconnect(
            address,
            location_id,
            args.timeout,
            slot_name=args.slot_name,
            game=args.game,
        )
    )
    checked = set(reconnected.get("checked_locations", ()))
    if location_id not in checked:
        raise ValidationError(f"server did not record location check {location_id}")
    print(
        f"server accepted location check {location_id}; "
        f"checked={len(checked)} missing={len(reconnected.get('missing_locations', ()))}"
    )


def main(argv: list[str] | None = None) -> int:
    args = parse_args(argv)
    ap_path: Path = args.ap_path
    apworld: Path = args.apworld

    if not (ap_path / "NetUtils.py").is_file():
        print(f"{ap_path} is not an Archipelago checkout", file=sys.stderr)
        return 1
    sys.path.insert(0, str(ap_path))

    if args.address:
        try:
            _probe(args.address, args, require_fresh=False)
        except (ValidationError, OSError, subprocess.SubprocessError, asyncio.TimeoutError) as error:
            print(f"validation failed: {error}", file=sys.stderr)
            return 1
        print(f"validated running Archipelago server at {args.address}")
        return 0

    if apworld.suffix.lower() != ".apworld":
        print(
            "the world artifact must use the .apworld extension, "
            f"not {apworld.suffix or '<none>'}",
            file=sys.stderr,
        )
        return 1
    if not apworld.is_file():
        print(f"missing apworld: {apworld}", file=sys.stderr)
        return 1
    if not (ap_path / "Generate.py").is_file() or not (ap_path / "MultiServer.py").is_file():
        print(f"{ap_path} is not an Archipelago checkout", file=sys.stderr)
        return 1
    if (ap_path / "worlds" / "bbee").exists():
        print(
            f"{ap_path / 'worlds' / 'bbee'} exists; remove it so the .apworld is used",
            file=sys.stderr,
        )
        return 1
    installed = ap_path / "worlds" / "bbee.apworld"
    if installed.exists():
        print(f"{installed} already exists; remove it first", file=sys.stderr)
        return 1

    env = os.environ.copy()
    env["SKIP_REQUIREMENTS_UPDATE"] = "1"
    env["PYTHONHASHSEED"] = "0"

    temp_root = Path(tempfile.mkdtemp(prefix="bbee-validate-"))
    server = None
    try:
        import shutil

        shutil.copyfile(apworld, installed)
        try:
            multidata = _run_generation(
                ap_path,
                apworld.name,
                temp_root,
                args.seed,
                args.slot_name,
                dlc_owned=args.dlc,
            )

            port = _free_port()
            server = _start_server(ap_path, multidata, port, env)
            _wait_for_port(port, server, args.timeout)

            _probe(f"ws://127.0.0.1:{port}", args, require_fresh=True)
        finally:
            installed.unlink(missing_ok=True)
    except (ValidationError, OSError, subprocess.SubprocessError, asyncio.TimeoutError) as error:
        print(f"validation failed: {error}", file=sys.stderr)
        if server is not None and server.poll() is not None and server.stdout is not None:
            print(server.stdout.read(), file=sys.stderr)
        return 1
    finally:
        if server is not None:
            server.terminate()
            try:
                server.wait(timeout=5)
            except subprocess.TimeoutExpired:
                server.kill()
                server.wait(timeout=5)
    if not args.keep_temp:
        import shutil

        shutil.rmtree(temp_root, ignore_errors=True)
    print(f"validated {apworld.name} with a real Archipelago 0.6.8 generator and client")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
