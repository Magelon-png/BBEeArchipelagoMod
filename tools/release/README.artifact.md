# BbEeArchipelagoMod {{VERSION}}

Archipelago client mod for *BlazBlue Entropy Effect* (PC, BepInEx 6 IL2CPP).

This archive contains:

```text
BepInEx/plugins/BbEeArchipelagoMod/
  BbEeArchipelagoMod.dll
  Archipelago.MultiClient.Net.dll
  Newtonsoft.Json.dll
  js/*.js
README.md
CHANGELOG.md
LICENSE.md
THIRD-PARTY-NOTICES.md
release-manifest.json
SHA256SUMS
```

## Install

1. Install **BepInEx 6 IL2CPP** and launch the game once so `BepInEx/plugins` and
   `BepInEx/config` exist. Close the game.
2. Open the `BbEeArchipelagoMod-{{VERSION}}` folder from the archive and copy its `BepInEx`
   folder over the game folder. `BepInEx/plugins/BbEeArchipelagoMod/` then contains the
   DLLs and `js/`.
3. Start the game. On the title screen press **F9**, enter the Archipelago server,
   password (if any) and slot name, then press **Save**.
4. Start or continue the AP save the mod creates under `Ap/<seed>/`.

Requirements: Archipelago **0.6.8**, world `bbee.apworld` **{{WORLD_VERSION}}**. The mod, the three
DLLs and the `js/` folder are one unit; do not rename or separate them. The room
password is never written to disk.

## Docs

- Installation: <https://github.com/Magelon-png/BBEeArchipelagoMod/blob/dev/docs/guides/installation.md>
- Playing, saves, DLC, traps/filler/DeathLink, UT and troubleshooting:
  <https://github.com/Magelon-png/BBEeArchipelagoMod/blob/dev/docs/guides/playing.md>
- Changelog: [`CHANGELOG.md`](CHANGELOG.md)
- Architecture and acceptance:
  <https://github.com/Magelon-png/BBEeArchipelagoMod/blob/dev/docs/architecture.md>

## Verify

- `SHA256SUMS` lists every file in this archive.
- The sibling `.zip.sha256` lists the archive itself.

## License

The mod code is MIT-licensed; see [`LICENSE.md`](LICENSE.md). The two bundled libraries
(`Archipelago.MultiClient.Net`, `Newtonsoft.Json`) are MIT-licensed and their notices are
in [`THIRD-PARTY-NOTICES.md`](THIRD-PARTY-NOTICES.md). Game content is not covered by
these licenses: this archive contains no game asset, game DLL, extracted JavaScript, game
data table or save.
