# BlazBlue Entropy Effect — Archipelago mod

Archipelago implementation for *BlazBlue Entropy Effect*: a BepInEx 6 IL2CPP client
mod and a Python Archipelago world for individual **Mind Training** sessions.

The mod and world (**4.0.0**) support:

- a configurable character roster (`all`, `random` or `manual`) and one starting character per slot, with all other included characters as items;
- one shared **Progressive Zone Access** item (5 copies) and a zone-access gate;
- **Progressive Entropy Reduction** copies (configurable count) lowering the shared Advanced/Extreme Entropy floor from a configurable starting minimum;
- 171 potential lines, 10 Progressive Mind Upgrade copies and 42 Mind crystals;
- Zone completion, 136 zone-boss kills, 3 shared-boss kills, per character mind training session clear, 49 Mind-level upgrades, 39 Mind-crystal purchases and
  10 tactics discovered milestones (**356 checks** at 17 characters);
- a configurable victory condition (three distinct character clears by default);
- debuff traps, four filler items and DeathLink;

The mod never ships a game asset. Game assemblies, extracted JavaScript, game data
tables and saves stay out of the repository.

## Quick start

1. Read [Installation](docs/guides/installation.md) and install BepInEx 6 IL2CPP plus the
   release.
2. Generate a seed with `bbee.apworld` 4.0.0 using the option creator or the sample option file in
   `worlds/bbee/docs/bbee-sample.yaml` (the template is
   `tools/apworld/templates/bbee.yaml`).
3. Start the game, enter the server and slot, and press
   **Save**.
4. Read [Playing](docs/guides/playing.md) for the UI, saves, gameplay rules and
   troubleshooting.

## Documentation

| Document | Contents |
|---|---|
| [Architecture](docs/architecture.md) | How the plugin is put together: layers, threads, contracts, flows, extension guide. |
| [Player guides](docs/guides/README.md) | Install, connect, play, back up and troubleshoot. |
| [V1 acceptance](docs/reference/91-v1-acceptance.md) | The recorded acceptance matrix, known limits and release checklist. |
| [V1 milestones](docs/V1%20milestones.md) | The V1 scope and the issue that implemented each line. |
| [Versioning](docs/reference/versioning.md) | World/client semver, `slot_data` compatibility and the release checklist. |
| [World README](worlds/bbee/README.md) | The AP world, catalog and packaging. |
| [Reference index](docs/reference/) | Per-issue implementation references (#50–#131). |
| [Discovery](docs/discovery/) | The reverse-engineering notes behind the implementation. |

## Repository layout

| Path | Contents |
|---|---|
| `Plugin.cs`, `Runtime/`, `ApClient/`, `Items/`, feature folders | The C# mod. |
| `js/` | External game-override scripts shipped next to the DLL. |
| `Data/` | Embedded trap, UI-string and DLC catalogs. |
| `worlds/bbee/` | The Archipelago world (`bbee.apworld` source). |
| `docs/` | Architecture, player guides, reference, discovery and data catalogs. |
| `tools/` | World packaging/tests, seed simulation and the mod release packager. |
| `tests/` | Pure MSTest contract suite (no game DLLs). |

## Build and test

```bash
# C# contract tests (no game assemblies needed)
dotnet test tests/BbEeArchipelagoMod.Tests

# Plugin, Debug and Release
dotnet build -c Debug
dotnet build -c Release

# World tests (inside an Archipelago 0.6.8 checkout)
python -m pytest worlds/bbee/test -q

# Version contract
python tools/apworld/check_versions.py --check

# Release artifact (self-hosted build with the game interop available)
python tools/release/build_mod_release.py --output dist
python tools/release/build_mod_release.py --verify dist
```

The plugin build needs the game's interop assemblies. They are not committed; see
[`tools/release/README.md`](tools/release/README.md) and
[`CONFIG.md`](CONFIG.md) (local only).

## License

The code, the Archipelago world and the documentation are licensed under the **MIT**
license; see [`LICENSE.md`](LICENSE.md). Release artifacts bundle two MIT-licensed
assemblies and build against BepInEx (LGPL-2.1) — their notices are in
[`THIRD-PARTY-NOTICES.md`](THIRD-PARTY-NOTICES.md).

Game content is excluded from that license: *BlazBlue Entropy Effect* assets, names, ids
and data-table values reproduced for mod compatibility remain the property of 91Act, Arc
System Works and their licensors, and the project ships no game asset.

## Contributing

- Issues and pull requests: <https://github.com/Magelon-png/BBEeArchipelagoMod>.
- Pull requests target `dev`.
- Read [`AGENTS.md`](AGENTS.md) before changing the code; it defines the session
  memory, the diagnostics-only boundary and the project rules.
- Do not commit game assemblies, extracted JavaScript, game data files or saves.

This is a fan project and is not affiliated with 91Act or Arc System Works.
