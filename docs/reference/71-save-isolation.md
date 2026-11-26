# Save isolation under `Ap/<seed>` (issue #71)

Implementation reference for the per-seed save namespace. It turns the discovery 06
design into the production path hook, sidecar and bootstrap. The AP connection, the
item ledger and adoption UX remain #72/#74/#90.

## 1. What is isolated

```
vanilla:  <account>/Save/<n>
          <account>/Backup/<n>
          <account>/Save/Backup/<n>
          <account>/ColdBackup/<n>/<ts>
          <account>/PlayerData
          <account>/Debug/...

AP mode:  <account>/Ap/<seed>/Save/<n>
          <account>/Ap/<seed>/Backup/<n>
          <account>/Ap/<seed>/Save/Backup/<n>
          <account>/Ap/<seed>/ColdBackup/<n>/<ts>
          <account>/Ap/<seed>/PlayerData
          <account>/Ap/<seed>/Debug/...
          <account>/Ap/<seed>/ap-session.json
          <account>/Ap/<seed>/LastKnownGood/<utc>/...
```

`Settings/` stays shared: it is account-scoped but is not save data (discovery 06
§3.1/§4.5). Nothing composes an absolute path; the game resolves the account root and
the mod only rewrites the account-relative key.

## 2. Boot sequence

| Moment | What happens |
|---|---|
| `Plugin.Load` | `ApConfig` is read; `ApMode.Initialize` activates AP when `Client/SlotName` is set. The seed is a hidden cache: a valid value selects `Ap/<seed>/`; an empty/invalid value selects `Ap/_pending/` until #72 learns the server seed. |
| `Plugin.Load` | `ApSaveIsolation.Initialize` validates the active seed and calls `ApSavePaths.Configure`. No slot leaves the prefix empty (vanilla). |
| `Plugin.Load` | `Hooks.SavePaths.Install` installs the two Harmony prefixes. A failure with a valid seed is a blocking error. |
| `TsConfigDataManager.Start` | The game resolves `PlayerData` and `Save/CloudData` through the patched statics; both land in `Ap/<seed>/`. |
| `ApRuntimeHost.Update` | `ApSaveIsolation.Tick` polls (4 Hz) until `GameGlobal.IsReady`. |
| First ready tick | Resolves the account root via `AssetManagerBase.TryGetAccountWritablePath("")`, creates `Save`, `Backup` and `ColdBackup`, then reads/creates the sidecar. |
| Login | #72 calls `ApSaveIsolation.TryApplyConnectedSeed(Connected.seed, out changed, ...)`, persists the cache with `ApConfig.SetCachedSeed`, restarts the client and calls `ApUiHost.RequestGameReload` when the namespace moved. |

The boot namespace is decided before the game can touch `PlayerData`/save paths. #89
changed the pre-login behavior: `Ap/_pending/` stages the account files until the
server seed is known, and the in-process reset (`game.reload`) moves the process to
`Ap/<serverSeed>/` without a restart.

## 3. Source layout

| Path | Responsibility |
|---|---|
| `Saves/ApSavePaths.cs` | Relative-key allowlist, `Ap/<seed>/` prefix, idempotent `Rewrite`, account-root resolution. |
| `Saves/ApSessionSidecar.cs` | `ap-session.json` DTOs, read/validate/normalize, atomic temp+rename write, per-slot login record. |
| `Saves/ApSaveIsolation.cs` | Namespace lifecycle, bootstrap, foreign/adoption state, game-version backup, connected-seed validation. |
| `Hooks/SavePaths.cs` | Harmony prefixes on `NOAH.Asset.AssetManagerBase.TryGetAccountWritablePath` and `TryMakeAccountWritablePath`. |
| `Runtime/ApDiagnostics.cs` | F1/startup summary now includes `save=`, `apDir=` and `saveBlock=`. |
| `Config/ApMode.cs` | Slot-based active state, cached/pending seed and runtime seed updates. |

The namespace class is `Saves/ApSavePaths` rather than the issue's `ApPaths` because
`Runtime/ApPaths` already owns the plugin/config folders (from #69). `Data/ui_strings.json`
gains `dialog.save_blocked` for the future blocking dialog (#88); #71 only exposes the
message.

## 4. The path hook

Both methods must be patched. `TryMake` is the one that materializes `PlayerData` and
`Save/CloudData`; patching only `TryGet` would leak `ActiveArchive` between modes.

```csharp
[HarmonyPrefix]
private static void Prefix(ref string __0) => __0 = ApSavePaths.Rewrite(__0);
```

Rules:

* `PlayerData` is rewritten exactly.
* `Save/`, `Backup/`, `ColdBackup/` and `Debug/` are rewritten by prefix (so
  `Save/Backup/<n>`, `ColdBackup/<n>/<ts>` are covered).
* Both `/` and `\` key forms are accepted.
* A key that already starts with `Ap/` (or the configured prefix) is returned
  unchanged, so the mod's own ability to resolve the AP folder does not double-prefix.
* `Settings/`, `GameData` and any future account key stay untouched.
* The prefix never forces `ok = true`; the original method keeps its success/failure
  semantics (it returns false before the account is resolved).
* A rewrite exception is caught and rate-limited; the original key is used instead of
  breaking the game's save IO.

The hook is installed even when AP mode is off; the prefix is a no-op without a
configured namespace.

## 5. Namespace state machine

`ApSaveIsolation.State`:

| State | Meaning | Effect |
|---|---|---|
| `Disabled` | AP mode off. | No rewrite; vanilla tree untouched. |
| `Pending` | Seed armed, waiting for `GameGlobal.IsReady`/account root. | Rewrite active; bootstrap retries. |
| `Ready` | Tree + sidecar consistent. | #74 may apply AP state; #72 may record the session. |
| `Foreign` | Slot files exist without `ap-session.json`. | No AP state; adoption (#90) required. |
| `Blocked` | Seed invalid, sidecar corrupt/newer/mismatched, or hook failure. | No AP state; the reason is logged and exposed. |

Gates for later issues:

* `ApSaveIsolation.IsSafeForApState` — only `Ready` allows ledger/applier mutations.
* `RequiresAdoption` — true in `Foreign`.
* `TryApplyConnectedSeed(...)` — applies the server seed: switches/bootstraps the
  namespace and updates `ApMode`; the caller persists the cache and requests the reset.
* `TrySwitchNamespace(...)` — live enable/disable or seed switch used by the login
  screen and the AP client.
* `AcceptForeignNamespace()` — adoption consent: creates the sidecar, `Foreign → Ready`.
* `RecordSession(slotKey, slotName, team)` — updates `ap-session.json` after login.
* `BlockingMessage` — fixed English fallback; #88 should prefer
  `dialog.save_blocked`.

When the seed is missing/invalid, the prefix is never configured, so the acceptance
rule "no path rewrite, no AP save" holds. The mod cannot replace the game's title
dialog by itself; the blocking state is the protection until #88 renders it.

## 6. `ap-session.json`

```json
{
  "schemaVersion": 1,
  "seed": "1234567890",
  "slots": {
    "1": { "slotName": "PlayerName", "team": 0, "lastSeen": "2026-11-26T10:14:00.0000000+00:00" }
  },
  "gameVersion": "1.0.0",
  "createdAt": "2026-11-26T10:07:12.0000000+00:00",
  "lastKnownGoodVersion": "0.9.1",
  "lastKnownGoodAt": "2026-11-26T10:07:12.0000000+00:00"
}
```

Rules:

* Written with a temporary file and `File.Move(..., overwrite: true)`.
* A newer `schemaVersion` is read-only and blocks; never overwritten.
* A seed mismatch with the folder/configuration blocks and does not touch the tree.
* A corrupt file blocks; it is not silently recreated.
* A missing file with slot files present is `Foreign`; a missing file without slot
  files is first use and gets a new sidecar.
* `Save/CloudData` and `Save/Backup/...` are not slot files. Slot detection accepts
  `1`..`10` and their `.bak` fallback only.
* `slots` is provenance for support; the authoritative progress state stays in the
  in-save `bbee_ap` ledger (#17/#74).

## 7. Foreign saves and imports

The sidecar-less case is detected at bootstrap. The game's export/import service can
also place a raw slot file into a namespace that already has a sidecar; detecting that
requires per-slot fingerprints tied to the game's save-completion hook. That hook
belongs to #74/#90 because it must coordinate with save ordering; #71 deliberately
does not guess from timestamps. Discovery 06 §4.6 remains the contract.

## 8. Last-known-good copy

The save format has no version field, so a game update can silently drop a model. At
bootstrap, if the sidecar's `gameVersion` differs from the running
`AssetManagerBase.FullVersion` **and** slot files exist:

1. copy `Save/` (including `Save/Backup`), `PlayerData` and `ap-session.json` to
   `Ap/<seed>/LastKnownGood/<utc>/`;
2. record `lastKnownGoodVersion` / `lastKnownGoodAt`;
3. update `gameVersion`.

If the copy fails, the sidecar version is left unchanged so the next launch retries;
the game is not blocked (a version change is a warning, discovery 06 §5). If the game
version is unavailable during bootstrap, the check is deferred.

## 9. Verification

Build (Debug and Release) is clean with 0 warnings/0 errors. The post-build target now
also rejects a copied `NOAH.*.dll` interop assembly.

Runtime launch matrix (each mode/seed change is a separate launch), run on
2026-11-26 with `LogOutput-test*-apsave.log`:

| # | Scenario | Result |
|---|---|---|
| 1 | AP off baseline: vanilla `Save/`, `Backup/`, `Save/Backup/`, `PlayerData`, `Settings/` untouched | Not run in this session; the missing-seed runs below also prove no rewrite. |
| 2 | AP on, seed `test71`: AP slots only; `Save/1` + `PlayerData` written under `Ap/test71` | **Verified.** `namespace ready ... (seed 'test71', sidecar created)`; `Ap/test71/Save/1`, `Backup/1`, `Save/Backup/1`, `PlayerData` and `ap-session.json` exist. |
| 3 | Relaunch reloads the same tree | **Verified.** The following `test71` launch found `Ap/test71/Save/1` and reported `save=Foreign` only because the sidecar had been deleted for test 8. |
| 4 | Two seeds side by side | **Verified.** `Ap/test71`, `Ap/test71b` and `Ap/test` each have their own `Save/`, `PlayerData` and sidecar. |
| 5 | Missing seed | #71 behavior: `BLOCKED: configured seed is unusable (missing)`. **Superseded by #89:** a configured slot with no cached seed now uses `Ap/_pending/`. |
| 6 | Connected seed mismatch | #89 switches to `Ap/<serverSeed>/`, caches it and requests `game.reload`; #72 owns the login call. |
| 7 | Corrupt slot repair | Not exercised; the hook does not interfere with the game's `ValidateArchive`. |
| 8 | Foreign tree: slot files, no sidecar | **Verified.** `FOREIGN: ... contains save slots but no ap-session.json`, `save=Foreign`. |
| 9 | Game version change with existing saves | **Verified.** `last-known-good copy before version change 0.0.0 -> 1.1.2.147452.0`, `LastKnownGood/20261126T082400Z/Save/1` + `PlayerData` + old sidecar. |
| 10 | Newer sidecar schema | **Verified.** `BLOCKED: ap-session.json was written by a newer plugin: schemaVersion 99`, file left untouched. |

Observed `[AP:Save]` evidence (paths abbreviated):

```text
save namespace configured: Ap/test71/ (relative to the account root).
account writable-path hooks installed (TryGet + TryMake).
namespace ready: <account>\Ap\test71 (seed 'test71', game=1.1.2.147452.0, sidecar created).
FOREIGN: <account>\Ap\test71 contains save slots but no ap-session.json.
BLOCKED: ap-session.json was written by a newer plugin: schemaVersion 99 ...
last-known-good copy before version change 0.0.0 -> 1.1.2.147452.0: ...\LastKnownGood\20261126T082400Z
BLOCKED: configured seed is unusable (missing)
```

Vanilla `Save/1`, `Backup/1`, `Save/Backup/1` kept their pre-test timestamps; the only
vanilla writes observed were `PlayerData`/`Save/CloudData` during the **missing-seed**
launch (where the design deliberately does not rewrite paths) and the shared
`Settings/GraphicSettings`, which is intentionally outside the namespace.

## 10. Known limits

* The game still shows its own title/login surface; #71 exposes the block but does not
  draw it. #88 owns the native dialog.
* Per-slot import fingerprints are deferred to #90 (see §7).
* Steam Auto-Cloud tracks the account's `Save/` directory, not `Ap/`; AP saves are
  local-only unless the app's cloud config changes. This is documented for the user
  README, not implemented here.
