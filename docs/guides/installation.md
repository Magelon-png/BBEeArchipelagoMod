# Installing the Archipelago mod

This guide installs the client mod. For how to connect and play, read
[Playing](playing.md). The world page
([`en_BlazBlue Entropy Effect.md`](../../worlds/bbee/docs/en_BlazBlue%20Entropy%20Effect.md))
explains what the seed randomizes.

## What you need

| Requirement | V1 value |
|---|---|
| Game | PC (Steam) *BlazBlue Entropy Effect*; validated on build `1.1.2.147452.0` |
| Mod loader | **BepInEx 6 IL2CPP** (development build; the mod is built against `6.0.0-be.793`) |
| Archipelago | **0.6.8** on the server/generator |
| World | `bbee.apworld` **4.0.0** (installed on the server or used to generate the seed) |
| Mod | `BbEeArchipelagoMod` **4.0.0** |
| Optional DLC | Rachel, Hazama, Bullet, Naoto — declare only what you own |
| Optional collab | ICEY and The Prisoner (included by default) |

The mod is **not** a BepInEx 5 plugin. Use a BepInEx 6 IL2CPP build; a BepInEx 5
install will not load it.

## 1. Install BepInEx

1. Close the game.
2. Install BepInEx 6 IL2CPP for this game by following the BepInEx documentation
   (<https://docs.bepinex.dev/>). The important points are:
   - it is the **IL2CPP** variant;
   - it is BepInEx **6** (the `BepInEx/core` folder contains `BepInEx.Unity.IL2CPP.dll`);
   - launch the game once so BepInEx creates `BepInEx/plugins`, `BepInEx/config` and
     `BepInEx/interop`, then close it.
3. Check that `BepInEx/LogOutput.log` exists and the game starts normally.

If the game does not start with BepInEx alone, fix that first. The mod cannot fix a
broken loader installation.

## 2. Install the mod

The release archive is laid out so its contents can be copied over the **game folder**.
It adds a `BbEeArchipelagoMod-<version>/` wrapper; this is what it contains:

```text
BlazBlueEntropyEffect/
  BepInEx/
    plugins/
      BbEeArchipelagoMod/
        BbEeArchipelagoMod.dll
        Archipelago.MultiClient.Net.dll
        Newtonsoft.Json.dll
        js/
          foundation.js
          bbee_runtime.js
          bbee_characters.js
          bbee_colours.js
          bbee_bootstrap.js
          bbee_difficulty.js
          bbee_mind.js
          bbee_potential.js
          bbee_zones.js
          bbee_bosses.js
          bbee_tactics.js
          bbee_traps.js
          bbee_filler.js
          bbee_deathlink.js
          bbee_clear.js
          bbee_adoption.js
          README.md
```

Steps:

1. Close the game.
2. Download the release archive for **4.0.0**.
3. Open the archive and copy the `BbEeArchipelagoMod-<version>/BepInEx` folder over the
   game folder, so that `BepInEx/plugins/BbEeArchipelagoMod/` appears under the game
   folder. Keep the `js/` folder next to the DLL and do not rename the plugin folder.
4. Start the game.

The three DLLs and the `js/` folder are one unit:

- `BbEeArchipelagoMod.dll` is the plugin.
- `Archipelago.MultiClient.Net.dll` (**6.7.1**) is the Archipelago client library.
- `Newtonsoft.Json.dll` is the matching copy bundled by that package; do not replace it
  with a random newer copy.
- `js/` contains the game overrides. The C# assembly intentionally has no inline
  game-override JavaScript.

You do **not** need to install Archipelago, MultiClient or Newtonsoft separately.

## 3. First launch check

Start the game and open `BepInEx/LogOutput.log`. A healthy load contains lines similar
to:

```text
[AP:Core] [T1] loading plugin=4.0.0 schema=4 world=4.0.0 catalog=5
[AP:Core] [T1] plugin directory=...\BepInEx\plugins\BbEeArchipelagoMod
[AP:Data] [T1] embedded data files verified
[AP:JS]   [T1] loaded 16 external script(s) from ...\js
[AP:Runtime] [T1] host ready at ...
[AP:UI]   [T1] UI host ready at ...
```

You can open the details panel with **F1** and check the `Build` line
(`Debug`/`Release`) and the version values.

If the mod is not loaded, the log has no `[AP:` lines. In that case check:

- the BepInEx version and variant (6 IL2CPP);
- the plugin folder path and that the DLL is directly inside
  `BepInEx/plugins/BbEeArchipelagoMod/`;
- that the archive was not extracted into a nested duplicate folder.

## 4. Configure the connection

The connection is configured **in game**, not by editing files by hand.

On the title screen press **F9** (or wait for the first-run prompt). The login screen
asks for:

| Field | Example | Notes |
|---|---|---|
| Server | `archipelago.gg:38281` or `wss://archipelago.gg:38281` | `wss://` is the default; use `ws://` for a local room |
| Password | *(optional)* | Never written to disk or to the log |
| Slot name | your player name | An empty slot disables the mod |

Press **Save**. The mod connects, reads the seed's `slot_data`, validates the DLC and
world version, creates the `Ap/<seed>/` save namespace and reloads the account caches.
You can then start or continue an AP save.

The same screen is the place to change the host/slot later; it is only available on
the title screen.

### Config file

The mod also creates `BepInEx/config/BbEeArchipelagoMod.cfg`. The in-game screen writes
the same values. Manual editing is only needed for advanced settings (hotkeys, UI
scale, reconnect timing, diagnostics). The password is intentionally **not** a config
entry.

## 5. Update or uninstall

### Update

1. Close the game.
2. Replace the contents of `BepInEx/plugins/BbEeArchipelagoMod/` with the new release.
3. Keep `BepInEx/config/BbEeArchipelagoMod.cfg` and your `Ap/<seed>/` saves.
4. Start the game.

Check the release notes for a world-version bump. A newer server minor warns; a major
mismatch blocks until the mod or the seed matches.

### Uninstall

1. Close the game.
2. Delete `BepInEx/plugins/BbEeArchipelagoMod/`.
3. Optionally delete `BepInEx/config/BbEeArchipelagoMod.cfg`.

Your vanilla saves are untouched. AP saves live in a separate `Ap/<seed>/` folder; they
are only read by the mod, so you can keep or delete them independently.

## 6. Copyright and files

The mod does not ship any game asset: no game DLL, no extracted JavaScript, no game
data table and no save. The `js/` folder contains only the mod's own override scripts.
Do not publish game files when reporting an issue.
