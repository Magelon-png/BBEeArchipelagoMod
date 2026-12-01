# Plugin foundation (issue #69)

Implementation reference for the production plugin bootstrap. It replaces the
BepInEx stub with configuration, logging, a Unity runtime host, external JS loading
and packaging. Game hooks, the Archipelago socket, the ledger and the UI are separate
issues (#70–#90).

## 1. Source layout

| Path | Responsibility |
|---|---|
| `Plugin.cs` | `BasePlugin` entry point: config + `ApMode` snapshot before account paths, `AddComponent<ApRuntimeHost>()`, unload. |
| `Config/ApConfig.cs` | BepInEx config (`General`, `Client`, `UI`; the `Diagnostics` section is Debug-only, #122). Passwords are never logged. |
| `Config/ApMode.cs` | Boot-time snapshot (`Enabled`, `Seed`, `IsArmed`, `InvalidReason`) and seed path-segment validation. |
| `Runtime/ApRuntimeHost.cs` | Persistent `MonoBehaviour`: main-thread queue, hotkey poll, JS loader lifecycle. |
| `Runtime/ApHotkeys.cs` | Named, guarded `KeyCode` bindings and scene/mode guard probes for #70/#88. |
| `Runtime/ApJsLoader.cs` | Reads `js/**/*.js` from disk, caches text, logs path/size/`@version`/SHA-256, `Require()` fails loudly. |
| `Runtime/ApLog.cs` | `[AP:Category] [T<thread>]` logging, rate limiting, packet/JS/item-stream gates, secret masking. |
| `Runtime/ApVersion.cs` | Plugin version and `schema_version`/`world_version`/`catalog_version` constants. |
| `Runtime/ApPaths.cs` | Plugin, `js/` and `BepInEx/config/BbEeArchipelagoMod/` locations. |
| `Data/ApDataFiles.cs` | Embedded default + config override reader for data JSON. |
| `Data/traps.json` | Embedded trap catalog (pool-1 debuffs); #79 owns the game effect. |
| `Data/ui_strings.json` | Embedded UI strings (English `en` table only); #88 owns rendering. |
| `js/foundation.js` | External namespace/version marker; proves the external-JS path. |

`ApRuntimeHost` also exposes `ApRuntimeHost.Post(Action)` so socket workers can
enqueue work for the Unity thread. Nothing may apply items or touch game objects from
a background callback.

## 2. Build and packaging

```bash
dotnet build -c Release
# or, without the local dlls/ reference copy:
dotnet build -c Release -p:BbeeInteropDir=/path/to/game/BepInEx/interop

# Pure contract tests (no game DLLs, no Archipelago import):
dotnet test tests/BbEeArchipelagoMod.Tests/BbEeArchipelagoMod.Tests.csproj
```

The test project is in `BbEeArchipelagoMod.slnx`, so a solution build also compiles
it. The plugin project excludes `tests/**` from its own compile.

The output folder (`bin/Release/net6.0/`) contains:

- `BbEeArchipelagoMod.dll`
- `Archipelago.MultiClient.Net.dll` (6.7.1)
- `Newtonsoft.Json.dll` (the 11.0.0.0 copy bundled by the AP package)
- `js/` (`foundation.js`, `README.md`, and future feature scripts)

Game interop assemblies (`Assembly-CSharp`, `UnityEngine.*`, `Unity.TextMeshPro`,
`Localization`, `com.tencent.puerts.core`) are compile-only references
(`Private=false`). `dlls/` is git-ignored; the build target fails if a game assembly
leaks into the output, if the AP DLLs are missing, or if `js/foundation.js` was not
copied.

Deploy the **whole output folder** as a BepInEx plugin subfolder, for example:

```
BepInEx/plugins/BbEeArchipelagoMod/
  BbEeArchipelagoMod.dll
  Archipelago.MultiClient.Net.dll
  Newtonsoft.Json.dll
  js/...
```

The `js/` folder must sit next to the DLL. The C# assembly has no game-override
JavaScript.

For a publishable artifact use the release packager instead of copying `bin/` by hand:

```bash
python tools/release/build_mod_release.py --output dist
python tools/release/build_mod_release.py --verify dist
```

It builds `Release`, rejects leaked game DLLs and diagnostics types, lays the files out
for the plugin layout under a versioned release folder, writes `release-manifest.json` and
`SHA256SUMS`, and
produces a deterministic zip. The plugin version mirrors the world version from V1
(`3.0.0`); see [`tools/release/README.md`](../../tools/release/README.md) and
[`versioning.md`](versioning.md).

## 3. Config shape

The file is `BepInEx/config/BbEeArchipelagoMod.cfg` (the plugin GUID).

```ini
[General]
Seed =                 ; hidden server-seed cache (written after login)
PasswordRequired = false

[Client]
Host = archipelago.gg
Port = 38281
UseTls = true
SlotName =             ; empty disables Archipelago
Game = BlazBlue Entropy Effect
ConnectTimeoutSeconds = 10
SendTimeoutSeconds = 3
ReconnectInitialSeconds = 1
ReconnectMaxSeconds = 30
MaxPacketsPerFrame = 100
Debug = false

[UI]
Enabled = true
ShowStatusChip = true
ShowInRunChip = false
Hotkey = F1
Scale = 1
Anchor = top-right
NativeToasts = true

[Diagnostics]                    ; Debug builds only (#122)
VerbosePacketLog = false
VerboseJsLog = false
LogItemStream = false
```

The `[Diagnostics]` section is bound only in **Debug** builds since #122. The plugin
project sets `BBEE_DIAGNOSTICS` and removes `Diagnostics/**/*.cs`, `**/*Probe.cs` and
`**/*SelfTest.cs` from the Release compilation, so the entries, probe hotkeys and hooks
do not exist in a Release assembly. A Release build also removes a stale `[Diagnostics]`
section left in the config file by an earlier Debug build. See `AGENTS.md` for the rule.

`Seed` must be a single safe path segment (`A-Z a-z 0-9 - _ .`, no separators, no
`.`/`..`, no Windows-reserved names, at most 64 characters). The value is snapshotted
at `Plugin.Load`; a change needs a restart. `ApMode` exposes `IsArmed` and
`InvalidReason` for #71 to block instead of falling back to vanilla.

## 4. Data overrides

`traps.json` and `ui_strings.json` are embedded defaults. An override with the same
name under `BepInEx/config/BbEeArchipelagoMod/` wins and is logged with its SHA-256.
A malformed override is a consumer concern; the foundation only guarantees a readable
file and a fallback to the embedded copy when the override cannot be read.

The data catalog is intentionally not parsed in this issue. `traps.json` lists the 15
pool-1 individual debuffs from discovery 13; the AP world owns trap item names and
weights, the mod owns the game `buffId`s. `ui_strings.json` carries the message keys
from discovery 14 with the English (`en`) table only.

## 5. Hotkeys and guards

`ApHotkeys.Register(id, KeyCode, action, guard)` is polled by `ApRuntimeHost.Update`
on the Unity thread. Re-registering the same id replaces the old binding.

The foundation registers `core.diagnostics` on `UI/Hotkey` (F1 by default). It logs a
one-line summary (versions, AP mode/seed, JS count, scene, probe states, JS folder).
#88 replaces this registration with the read-only details panel.

`ApGuards` holds probes registered by the runtime integration (#70):

- `SetBreedRunProbe` → `IsBreedRun`, `NotInBreedRun`, `InBreedRun`
- `SetTitleScreenProbe` → `IsTitleScreen`, `OnTitleScreen`
- `SetGameReadyProbe` → `IsGameReady`, `WhenGameReady`
- `SetModalUiProbe` → `IsModalUiActive`, `NotBlockedByModal`

An unset probe is permissive (guards pass). A probe that throws is treated as false
(blocked) and rate-limited in the log. Negative guards (`NotInBreedRun`,
`NotBlockedByModal`) explicitly allow an unset probe; the positive state getters report
false when unset. This keeps the foundation usable before #70 and makes a broken probe
fail safe.

> Runtime finding (first launch): the initial implementation returned **true** for an
> unset `ModalUiProbe`, so `NotBlockedByModal()` became false and F1 was silently
> swallowed. The fix separates the positive state (`false` when unset) from the
> permissive guard helper.

## 6. Expected startup log

Normal lines (abridged):

```text
[AP:Core] [T1] loading plugin=3.0.0 schema=3 world=3.0.0 catalog=4
[AP:Core] [T1] plugin directory=.../BepInEx/plugins/BbEeArchipelagoMod
[AP:Core] [T1] enabled=False seed=<unset> ... password=<unset> ...
[AP:Data] [T1] loaded embedded traps.json sha256=...
[AP:Data] [T1] loaded embedded ui_strings.json sha256=...
[AP:Data] [T1] embedded data files verified
[AP:Mode] [T1] Archipelago mode disabled; vanilla save paths are unchanged.
[AP:JS] [T1] loaded foundation.js path=... sha256=... version=1
[AP:JS] [T1] loaded 15 external script(s) from .../js
[AP:Runtime] [T1] host ready at ...
[AP:Diag] [T1] summary reason=first frame ...
```

The password is **not** a config entry since #89: it is session-only in
`Config/ApSecrets.cs`, and the summary reports only
`password=<not persisted set=True|False>`. AP is active when `Client/SlotName` is set;
`Seed` is a hidden cache written by the AP client. Auto-connect is always on and
DeathLink comes from the server's `slot_data`.

## 7. Acceptance checklist

- [x] `dotnet build` succeeds with 0 warnings / 0 errors (Debug and Release).
- [x] Output contains the plugin DLL, `Archipelago.MultiClient.Net.dll`, the matching
      `Newtonsoft.Json.dll`, and `js/`; no game assembly is copied.
- [x] Config defaults are created by BepInEx; `ApConfig.Reload()` catches malformed
      files instead of throwing.
- [x] External JS is read from disk; `Require()` logs and throws when missing.
- [x] Logs carry category + managed thread id, optional packet/JS/item gates, and no
      password.
- [x] Runtime: loaded in BepInEx 6.0.0-be.793 / .NET 6, startup block observed, and F1
      produced `[AP:Diag] summary reason=hotkey` at `SceneLogin`. The external JS loader
      logged the on-disk path, size and SHA-256.
- [ ] Optional: edit `js/foundation.js`, relaunch and confirm a different SHA-256. The
      loader reads the file anew on every launch; this is a packaging smoke test only.
