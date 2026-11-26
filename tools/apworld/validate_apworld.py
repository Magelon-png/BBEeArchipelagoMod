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

    python tools/apworld/validate_apworld.py \\
        --ap-path /path/to/Archipelago --apworld dist/bbee.apworld

The AP checkout must not contain a loose ``worlds/bbee`` directory; the script uses
the artifact in isolation and removes it afterwards.
"""

from __future__ import annotations

import argparse
import asyncio
import json
import os
import socket
import subprocess
import sys
import tempfile
import time
import zipfile
from pathlib import Path

REPO_ROOT = Path(__file__).resolve().parents[2]
DEFAULT_AP_PATH = Path(os.environ.get("AP_PATH", "/tmp/opencode/Archipelago"))
DEFAULT_APWORLD = REPO_ROOT / "dist" / "bbee.apworld"
GAME = "BlazBlue Entropy Effect"
PLAYER_NAME = "BBEETest"
GENERATED_SEED_SUFFIX = ".zip"  # the generated game archive, not the apworld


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


def _write_player_yaml(path: Path) -> None:
    path.write_text(
        "name: {name}\n"
        "game: {game}\n"
        "{game}:\n"
        "  accessibility: full\n"
        "  progression_balancing: 50\n"
        "  difficulty_model: forced_max\n"
        "  dlc_owned: [Rachel, Hazama, Bullet, Naoto]\n"
        "  include_collab_characters: true\n"
        "  trap_percentage: 50\n"
        "  death_link: false\n"
        "  starting_character: random\n".format(name=PLAYER_NAME, game=GAME),
        encoding="utf-8",
    )


def _run_generation(ap_path: Path, apworld_name: str, temp_root: Path, seed: int) -> Path:
    player_dir = temp_root / "players"
    output_dir = temp_root / "output"
    player_dir.mkdir(parents=True, exist_ok=True)
    output_dir.mkdir(parents=True, exist_ok=True)
    _write_player_yaml(player_dir / "bbee.yaml")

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
    websocket, timeout: float, *, send_check: int | None = None
) -> dict:
    from NetUtils import decode, encode
    import Utils

    await _read_until(websocket, "RoomInfo", timeout)
    connect = {
        "cmd": "Connect",
        "password": None,
        "name": PLAYER_NAME,
        "version": Utils.version_tuple,
        "tags": [],
        "items_handling": 0b111,
        "uuid": Utils.get_unique_identifier(),
        "game": GAME,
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


async def _validate_session(port: int, timeout: float) -> dict:
    import websockets

    async with websockets.connect(
        f"ws://127.0.0.1:{port}",
        ping_interval=None,
        ping_timeout=None,
        max_size=None,
    ) as websocket:
        return await _handshake(websocket, timeout)


async def _send_check_and_reconnect(port: int, location_id: int, timeout: float) -> dict:
    import websockets

    async with websockets.connect(
        f"ws://127.0.0.1:{port}",
        ping_interval=None,
        ping_timeout=None,
        max_size=None,
    ) as websocket:
        await _handshake(websocket, timeout, send_check=location_id)
    return await _validate_session(port, timeout)


def _validate_slot_data(connected: dict) -> int:
    slot_data = connected.get("slot_data")
    if not isinstance(slot_data, dict):
        raise ValidationError("Connected packet did not include slot_data")

    required = {
        "schema_version",
        "world_version",
        "catalog_version",
        "starting_character",
        "characters",
        "dlc_characters",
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
    if slot_data["schema_version"] != 1:
        raise ValidationError(f"unexpected schema_version {slot_data['schema_version']!r}")
    if slot_data["world_version"] != "1.0.0":
        raise ValidationError(f"unexpected world_version {slot_data['world_version']!r}")
    if len(slot_data["item_ids"]) != 241:
        raise ValidationError(f"item_ids has {len(slot_data['item_ids'])} entries, expected 241")
    if len(slot_data["location_ids"]) != 360:
        raise ValidationError(
            f"location_ids has {len(slot_data['location_ids'])} entries, expected 360"
        )
    if len(slot_data["characters"]) != 16:
        raise ValidationError(
            f"characters has {len(slot_data['characters'])} entries, expected 16 for N=17"
        )
    if not isinstance(slot_data["starting_character"], int):
        raise ValidationError("starting_character is not an integer")

    checked = set(connected.get("checked_locations", ()))
    missing_locations = set(connected.get("missing_locations", ()))
    declared = {int(key) for key in slot_data["location_ids"]}
    if checked | missing_locations != declared:
        raise ValidationError(
            "server checked ∪ missing does not equal slot_data.location_ids "
            f"({len(checked | missing_locations)} != {len(declared)})"
        )
    if checked:
        raise ValidationError(f"fresh seed already has checked locations: {sorted(checked)[:5]}")
    if len(missing_locations) != 360:
        raise ValidationError(
            f"fresh seed has {len(missing_locations)} missing locations, expected 360"
        )

    return int(next(iter(slot_data["location_ids"])))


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
    return parser.parse_args(argv)


def main(argv: list[str] | None = None) -> int:
    args = parse_args(argv)
    ap_path: Path = args.ap_path
    apworld: Path = args.apworld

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
    sys.path.insert(0, str(ap_path))

    temp_root = Path(tempfile.mkdtemp(prefix="bbee-validate-"))
    server = None
    try:
        import shutil

        shutil.copyfile(apworld, installed)
        try:
            multidata = _run_generation(ap_path, apworld.name, temp_root, args.seed)

            port = _free_port()
            server = _start_server(ap_path, multidata, port, env)
            _wait_for_port(port, server, args.timeout)

            connected = _run_async(_validate_session(port, args.timeout))
            location_id = _validate_slot_data(connected)
            print(
                "Connected: "
                f"slot={connected['slot']} team={connected['team']} "
                f"checked={len(connected.get('checked_locations', ()))} "
                f"missing={len(connected.get('missing_locations', ()))} "
                f"slot_data={len(connected['slot_data'])} fields"
            )

            reconnected = _run_async(
                _send_check_and_reconnect(port, location_id, args.timeout)
            )
            checked = set(reconnected.get("checked_locations", ()))
            if location_id not in checked:
                raise ValidationError(
                    f"server did not record location check {location_id}"
                )
            print(
                f"server accepted location check {location_id}; "
                f"checked={len(checked)} missing={len(reconnected.get('missing_locations', ()))}"
            )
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
