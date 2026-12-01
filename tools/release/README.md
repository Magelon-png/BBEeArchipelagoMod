# Mod release packager

Issue: [#91](https://github.com/Magelon-png/BBEeArchipelagoMod/issues/91).
Script: [`build_mod_release.py`](build_mod_release.py).

This is the only supported way to produce a **publishable** mod artifact. It builds the
`Release` configuration, validates the package and writes a deterministic zip plus a
SHA-256 manifest. The world artifact (`bbee.apworld`) is built separately with
[`../apworld/build_apworld.py`](../apworld/build_apworld.py).

## Requirements

- .NET SDK 8 or newer (the plugin targets `net6.0`; the tests target `net8.0`).
- Python 3.8+ (standard library only).
- Git (commit id and commit timestamp).
- The game's interop assemblies, either:
  - the local, git-ignored `dlls/` folder at the repository root, or
  - `--interop-dir /path/to/game/BepInEx/interop`.

The interop assemblies are copyrighted game files. They are **never committed** and
never included in the artifact. This is why the packaging CI job runs on a self-hosted
runner with the game installed instead of a hosted GitHub runner.

## Usage

```bash
# Full release build (from a clean tree)
python tools/release/build_mod_release.py --output dist

# Package an already-built output
python tools/release/build_mod_release.py --skip-build \
  --build-dir bin/Release/net6.0 --output dist

# Verify a folder, a dist directory or a zip
python tools/release/build_mod_release.py --verify dist
python tools/release/build_mod_release.py --verify dist/BbEeArchipelagoMod-1.4.0.zip

# Local test of an uncommitted tree (never publish this)
python tools/release/build_mod_release.py --allow-dirty --output /tmp/bbee-release
```

Options:

| Option | Meaning |
|---|---|
| `--output DIR` | Artifact directory (default `dist/`, git-ignored). |
| `--version X` | Assert the expected version; must match the csproj. |
| `--skip-build` | Use `--build-dir`/the existing `bin/Release/net6.0` instead of building. |
| `--build-dir DIR` | Existing output folder. |
| `--interop-dir DIR` | Game interop folder for `dotnet build`. |
| `--allow-dirty` | Allow an uncommitted tree (local test only). |
| `--verify PATH` | Verify an artifact and its hashes. |

The script refuses:

- a plugin version that disagrees with `WORLD_VERSION` (owner decision from 1.2.1);
- a missing `CHANGELOG.md` entry for the version;
- a dirty tree without `--allow-dirty`;
- an `--interop-dir` (or the default `dlls/`) that is missing one of the game
  interop assemblies the csproj references;
- a missing `BbEeArchipelagoMod.dll`, `Archipelago.MultiClient.Net.dll`,
  `Newtonsoft.Json.dll`, a shipped `js/*.js` module, `js/README.md` or one of the
  embedded data files (`traps.json`, `ui_strings.json`, `dlc.json`);
- any other DLL in the output (a leaked game/interop assembly);
- a DLL that still contains a diagnostics type (`BreedGodMode`, `*Probe`, `*SelfTest`);
- a forbidden file in the artifact (`.pdb`, `.deps.json`, game data/save/log
  extensions).

## Artifact

`README.artifact.md` is the template copied into the artifact as `README.md`; the script
replaces `{{VERSION}}` and `{{WORLD_VERSION}}`.

```text
dist/
  BbEeArchipelagoMod-1.4.0/
    BepInEx/plugins/BbEeArchipelagoMod/
      BbEeArchipelagoMod.dll
      Archipelago.MultiClient.Net.dll
      Newtonsoft.Json.dll
      js/*.js
    README.md          (release-specific install/verify page)
    CHANGELOG.md
    LICENSE.md
    THIRD-PARTY-NOTICES.md
    release-manifest.json
    SHA256SUMS
  BbEeArchipelagoMod-1.4.0.zip
  BbEeArchipelagoMod-1.4.0.zip.sha256
  BbEeArchipelagoMod-1.4.0.release-notes.md
```

Extract the zip, open the `BbEeArchipelagoMod-1.4.0` folder and copy its `BepInEx` folder
over the game root; `BepInEx/plugins/BbEeArchipelagoMod/` is then created. The wrapper
also holds the README, changelog, license, third-party notices, manifest and checksums.
The embedded data
(`traps.json`, `ui_strings.json`, `dlc.json`) is inside the DLL.

`release-manifest.json` records:

- `plugin_version`, `world_version`, `schema_version`, `catalog_version`,
  `minimum_ap_version`, `multiclient_version`, `target_framework`;
- the build SDK, configuration, commit and commit date;
- `diagnostics: false`, `game_assets: false`;
- every payload file with its size and SHA-256.

`SHA256SUMS` covers every file in the artifact (including the manifest). The sibling
`.zip.sha256` covers the zip itself.

## Reproducibility

- `dotnet build -c Release -t:Rebuild -p:ContinuousIntegrationBuild=true` is used.
- The zip entries are sorted, permissions are fixed and the timestamp is the **commit
  time** (UTC), not the build time.
- The manifest has no build timestamp; it records the commit instead.
- The managed DLL is deterministic for the same SDK + same interop inputs, but a
  different SDK or a game update changes the bytes. Compare the zip from two runs on the
  same machine/SDK when verifying reproducibility.
- `--allow-dirty` artifacts are for local testing only.

## CI

[`.github/workflows/mod-ci.yml`](../../.github/workflows/mod-ci.yml) runs on dev PRs the
pure contract suite, `node --check` and the release-script syntax (no game files).

[`.github/workflows/mod-release.yml`](../../.github/workflows/mod-release.yml) runs on a
`v*` tag or manual dispatch:

1. `world-contract` on `ubuntu-latest`: version contract, world packaging and
   `validate_apworld.py` against an Archipelago 0.6.8 checkout.
2. `package-mod` on a **self-hosted** runner labelled `bbe-game`:
   `dotnet test`, the release script, `--verify`, and the artifact upload.
3. `publish` on `ubuntu-latest`: creates the GitHub release with the zip, checksum,
   manifest and release notes.

The self-hosted runner needs:

- the game installed (or at least its `BepInEx/interop` folder);
- labels `self-hosted`, `bbe-game`;
- .NET SDK 8+, Python 3.8+, Git and the GitHub CLI (`gh`);
- either a `dlls/` folder in the workspace or a repository variable
  `BBEE_INTEROP_DIR` pointing at the interop folder.

Setup:

```bash
# Repository settings → Actions → Variables
BBEE_INTEROP_DIR=/path/to/BlazBlueEntropyEffect/BepInEx/interop
```

If `BBEE_INTEROP_DIR` is unset, the script uses `dlls/`. The runner is trusted with the
game files; they are never uploaded or committed.

## Release checklist (mod)

1. Bump `worlds/bbee/version.py` and the world bookkeeping
   ([`../reference/versioning.md`](../reference/versioning.md)) if the world changed.
2. Bump `BbEeArchipelagoMod.csproj` `<Version>` to the same value.
3. Add the `## <version>` entry to `CHANGELOG.md`.
4. Run `dotnet test`, `dotnet build -c Debug`, `dotnet build -c Release`.
5. Run the release script and `--verify`.
6. Publish the zip, `.zip.sha256`, manifest and release notes with the GitHub release.
7. Update `STATUS.md` and `SESSION LOG.md`.

Do not upload the staged `BbEeArchipelagoMod-<version>/` folder, `bin/`, `obj/` or any
interop DLL. The zip is the artifact.
