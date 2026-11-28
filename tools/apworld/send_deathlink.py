#!/usr/bin/env python3
"""Send a DeathLink bounce from a second Archipelago slot.

The mod's DeathLink receive path needs a real bounce from another slot. This tool
connects to an already-running room as a second slot (for example ``BBEEDeath``),
announces the ``DeathLink`` tag and sends one ``Bounce`` packet. It does not need a
second game client and does not touch the save.

The room must have been generated with a second slot and ``death_link: true``; the
local test generator's ``--extra-slot BBEEDeath`` does this.

Usage::

    docker run --rm --network host -v "$PWD:/repo:ro" --entrypoint python \\
        bbee-ap-server:0.6.8 /repo/tools/apworld/send_deathlink.py \\
        --ap-path /ap --address ws://127.0.0.1:38283 --slot-name BBEEDeath

The tool prints the connected slot and the bounce it sent. The receiving game logs
``DeathLink received from BBEEDeath``; the sender's own client is ignored by the
mod's own-source filter.
"""

from __future__ import annotations

import argparse
import asyncio
import sys
import time
from pathlib import Path

GAME = "BlazBlue Entropy Effect"
DEFAULT_SLOT = "BBEEDeath"
DEFAULT_CAUSE = "BBEEDeath sent a test DeathLink"


def parse_args(argv: list[str] | None = None) -> argparse.Namespace:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument(
        "--ap-path",
        type=Path,
        default=Path("/ap"),
        help="Archipelago checkout (only NetUtils.py and Utils.py are imported; default: /ap)",
    )
    parser.add_argument(
        "--address",
        required=True,
        help="running room, for example ws://127.0.0.1:38283",
    )
    parser.add_argument("--slot-name", default=DEFAULT_SLOT)
    parser.add_argument("--game", default=GAME)
    parser.add_argument("--cause", default=DEFAULT_CAUSE)
    parser.add_argument("--timeout", type=float, default=10.0)
    parser.add_argument(
        "--hold",
        type=float,
        default=1.5,
        help="seconds to keep the connection open after the bounce (default: 1.5)",
    )
    return parser.parse_args(argv)


def _ws_url(address: str) -> str:
    return address if "://" in address else f"ws://{address}"


async def _send(args: argparse.Namespace) -> dict:
    import websockets
    from NetUtils import decode, encode
    import Utils

    async with websockets.connect(
        _ws_url(args.address),
        ping_interval=None,
        ping_timeout=None,
        max_size=None,
    ) as websocket:
        while True:
            raw = await asyncio.wait_for(websocket.recv(), timeout=args.timeout)
            if any(packet.get("cmd") == "RoomInfo" for packet in decode(raw)):
                break

        connect = {
            "cmd": "Connect",
            "password": None,
            "name": args.slot_name,
            "version": Utils.version_tuple,
            "tags": ["DeathLink"],
            "items_handling": 0b111,
            "uuid": Utils.get_unique_identifier(),
            "game": args.game,
            "slot_data": True,
        }
        await websocket.send(encode([connect]))

        connected = None
        while connected is None:
            raw = await asyncio.wait_for(websocket.recv(), timeout=args.timeout)
            for packet in decode(raw):
                if packet.get("cmd") == "ConnectionRefused":
                    raise RuntimeError(f"server refused the client: {packet}")
                if packet.get("cmd") == "Connected":
                    connected = packet

        bounce = {
            "cmd": "Bounce",
            "tags": ["DeathLink"],
            "data": {
                "time": time.time(),
                "source": args.slot_name,
                "cause": args.cause,
            },
        }
        await websocket.send(encode([bounce]))

        # The server broadcasts a Bounced packet to every client with the tag. Reading
        # one confirms the server accepted the bounce; a quiet room may only echo to
        # the sender, which is enough.
        bounced = None
        deadline = time.monotonic() + max(0.0, args.hold)
        try:
            while time.monotonic() < deadline:
                raw = await asyncio.wait_for(
                    websocket.recv(), timeout=max(0.05, deadline - time.monotonic())
                )
                for packet in decode(raw):
                    if packet.get("cmd") == "Bounced":
                        bounced = packet
                        break
                if bounced is not None:
                    break
        except asyncio.TimeoutError:
            pass

        return {
            "slot": connected.get("slot"),
            "team": connected.get("team"),
            "bounce": bounce,
            "bounced": bounced,
        }


def main(argv: list[str] | None = None) -> int:
    args = parse_args(argv)
    ap_path = args.ap_path.resolve()
    if not (ap_path / "NetUtils.py").is_file():
        print(f"{ap_path} is not an Archipelago checkout", file=sys.stderr)
        return 1

    sys.path.insert(0, str(ap_path))

    try:
        result = asyncio.run(_send(args))
    except (OSError, RuntimeError, asyncio.TimeoutError) as error:
        print(f"DeathLink send failed: {error}", file=sys.stderr)
        return 1

    print(
        f"connected slot={result['slot']} team={result['team']} "
        f"as '{args.slot_name}'"
    )
    print(
        "sent Bounce tags=[DeathLink] "
        f"source='{args.slot_name}' cause='{args.cause}'"
    )
    if result["bounced"] is not None:
        print("server echoed the Bounced packet")
    else:
        print("no Bounced echo received (the receiving game log is the authority)")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
