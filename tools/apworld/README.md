# AP world tooling

Scripts for the production world in [`worlds/bbee`](../../worlds/bbee):

| Script | Purpose |
|---|---|
| `generate_world_data.py` | regenerate the static catalog blocks in `worlds/bbee/data.py` from `docs/data` |
| `check_versions.py` | verify/generate the client version contract and check the manifest, CHANGELOG and `slot_data` fixtures |
| `export_slot_data_fixture.py` | regenerate the checked-in `slot_data` fixtures from the real world |
| `run_generation_tests.py` | run the 100-seed acceptance matrix through the real AP generator |
| `validate_progressive_entropy_options.py` | generate the `starting_minimum_entropy`/`progressive_entropy_step` matrix and validate each `spoiler.txt` |
| `build_apworld.py` | build a deterministic, asset-free `bbee.apworld` (`.apworld` extension enforced) |
| `generate_test_world.py` | generate a real test world and `multidata.archipelago` from the `.apworld` |
| `send_deathlink.py` | connect as a second slot and send a real DeathLink `Bounce` to a running room |
| `validate_apworld.py` | install only the `.apworld`, run the real `Generate.py`, start `MultiServer.py` and connect a real AP client; `--address` validates an already-running room |
| `verify_apworld.py` | load-only registration check in a clean AP world folder |
| `docker/` | Dockerfile and Compose file for a persistent local MultiServer room |
| `templates/bbee.yaml` | committed player template (covered by a test) |

## Prerequisites

An Archipelago 0.6.8 checkout and a throwaway Python environment; the exact setup is
documented in [`tools/seed_simulation/README.md`](../seed_simulation/README.md).

## Commands

```bash
# from the repository root
python tools/apworld/check_versions.py --check        # world/client/fixture/CHANGELOG gate
python tools/apworld/check_versions.py --write        # after bumping version.py

python tools/apworld/generate_world_data.py --check
python tools/apworld/generate_world_data.py --write   # after catalog changes

# world tests (inside the AP checkout; the world is symlinked as worlds/bbee)
AP_TEST_WORLDS=bbee PYTHONHASHSEED=0 python -m pytest worlds/bbee/test -q

# full acceptance matrix: N=17/15/13 x full/minimal x normal
python tools/apworld/run_generation_tests.py --seeds 100

# configurable Progressive Entropy ladder: generate and validate spoilers
python tools/apworld/validate_progressive_entropy_options.py

python tools/apworld/build_apworld.py --out dist/bbee.apworld

# real end-to-end validation (generator + server + client)
python tools/apworld/validate_apworld.py \
  --ap-path /path/to/Archipelago --apworld dist/bbee.apworld

# persistent Docker room (see the guide)
python tools/apworld/generate_test_world.py \
  --ap-path /path/to/Archipelago --apworld dist/bbee.apworld --out build/test-world
cd tools/apworld/docker
APWORLD=/absolute/path/to/dist/bbee.apworld \
MULTIDATA=/absolute/path/to/build/test-world/multidata.archipelago \
docker compose up --build -d

# send a real DeathLink from the second slot (no second game client)
docker run --rm --network host -v "$PWD:/repo:ro" --entrypoint python \
  bbee-ap-server:0.6.8 /repo/tools/apworld/send_deathlink.py \
  --ap-path /ap --address ws://127.0.0.1:38281 --slot-name BBEEDeath

# validate an already-running room
python tools/apworld/validate_apworld.py \
  --ap-path /path/to/Archipelago --address ws://127.0.0.1:38281

# lighter load-only check
python tools/apworld/verify_apworld.py \
  --ap-path /path/to/Archipelago --apworld dist/bbee.apworld
```

The full local test-server walkthrough is
[`docs/guides/local-test-server.md`](../../docs/guides/local-test-server.md).

The release artifact must be named `bbee.apworld`; `.zip` is only the extension of
the generated seed archive (`AP_*.zip`), not of the world. The generation CSV and the
apworld are build artifacts (`build/`, `dist/`, ignored by git). The release checklist
is in [`docs/reference/versioning.md`](../../docs/reference/versioning.md) and the
packaging details in
[`docs/reference/61-apworld-packaging.md`](../../docs/reference/61-apworld-packaging.md).
