# Archipelago login screen (issue #89)

Implementation reference for the title-screen Archipelago login. The screen edits
only the connection credentials; the **server is the seed and DeathLink authority**,
and the AP client (#72) applies them after login.

## 1. Source layout

| Path | Responsibility |
|---|---|
| `UI/ApSettingsScreen.cs` | Runtime uGUI login panel: server (`host:port`), optional password, slot; keyboard/mouse editing, inline validation, title-only gate. |
| `UI/ApUiInputIsolation.cs` | `ScriptRequire | LogView` re-application, active `InputGroup` disable/restore, cursor save/restore. |
| `UI/ApUiHost.cs` | Opens/closes the login screen, applies the credentials, exposes `RequestGameReloadCaches` (title seed switch) and `RequestGameReload` (full Boss Rush reset fallback). |
| `Config/ApLoginSettings.cs` | Login draft/validation (`host:port` is parsed by the screen; the record stores host, port, TLS, slot, password). |
| `Config/ApSecrets.cs` | Session-only password (never persisted or logged). |
| `Config/ApConfig.cs` | Hidden server-seed cache, one-write login commit, legacy-key scrubbing, `UI/SettingsHotkey`. |
| `Config/ApMode.cs` | AP is active when the slot is set; `Ap/_pending/` is used until a server seed is cached. |
| `Saves/ApSaveIsolation.cs` | `TryApplyConnectedSeed` (server seed switch + namespace bootstrap), `TrySwitchNamespace`. |
| `Saves/ApSavePaths.cs` | `Reconfigure`/`Disable` for the deliberate in-process namespace change. |
| `ApClient/ApClientConfig.cs` | Client snapshot: `ApMode.Enabled`, server seed cache, `ApSecrets.Password`, always-on DeathLink tag. |
| `ApClient/ApClient.cs` | Server-seed switch + cache + client restart + `game.reloadCaches`; `slot_data.death_link` gate. |
| `Runtime/ApRuntimeHost.cs` | `RestartClient()` after a login/credential/seed change. |
| `worlds/bbee/slot_data.py` | Publishes `death_link` top-level and in `options`. |
| `js/bbee_runtime.js` | `game.reloadCaches` (title seed switch: account-cache reload + active-slot invalidation) and `game.reload` (full Boss Rush reset, kept for later use). |
| `Data/ui_strings.json` | English login labels/errors, F1 pending/restart markers. |

## 2. Login screen

### First-run auto-open (the #14 behavior)

When the login draft is not valid (`ApLoginSettings.TryValidate` fails, for example no
slot or an empty/invalid server), or the room is marked `General/PasswordRequired` and
the session secret is empty, `ApUiHost.MaybeAutoOpenLogin` opens the login screen
automatically **as soon as `UIManager.Instance` and `TMP_Settings.defaultFontAsset`
exist**, without waiting for `GameGlobal.IsReady` or `SceneLogin`. This mirrors the
#14 POC: the screen can appear during `SceneEntry`, before the title is interactive.
It stays open across the startup scenes `SceneEntry -> SceneTransition -> ScenePatch ->
SceneLogin` (the input isolation is re-applied every 50 ms), closes if a non-startup
scene loads, and is not re-opened
later in the same session after the player closes it. F9 still opens the screen
manually on the title after it has been closed.

`ApUiHost.RequestLoginOpen` is the force-open path. The AP client calls it on the
**first startup connection failure** (network timeout/backoff, terminal refusal, or an
invalid slot/game/password), even when the saved host/slot looked valid. The screen
opens with the client error text and waits for the error dialog/startup scene; it never
switches a save that is already loaded. A later failure after a successful session does
not reopen it.

`F9` (`UI/SettingsHotkey`) is registered by `ApUiHost`. `ApSettingsScreen.CanOpen`
is the validated #14 title-only gate for the manual key:

- `SceneLogin` + `Login` window;
- not `GameArchive`, `Lobby`, `DialogBox`, `Loading`, `GameSettings`;
- `GameGlobal.IsReady`, no loaded save, no blocking/transition and no queued native dialog.

Fields:

1. **Server** — one combined `host:port` field. Accepted forms:
   `archipelago.gg:38281`, `archipelago.gg`, `ws://host:port`,
   `wss://host:port`. The default scheme is **`wss://`** and the default port is
   **38281**; local/LAN users type `ws://` explicitly. IPv6 uses `[addr]:port`.
2. **Password** — optional, masked, session-only.
3. **Slot name** — required for an active connection. An empty slot disables
   Archipelago at the next launch.

Save first applies the credentials, switches the namespace and restarts the AP client,
then keeps the screen open while the client connects. It closes only when the client
reports `Connected` with the active seed; a terminal refusal shows the client error and
leaves the screen open so the player can fix the value. An empty slot (AP disabled)
closes immediately. While connecting, the screen shows `Connecting…` or the backoff
retry status; `Esc`/Cancel releases the screen without stopping the client's retry.

The seed, DeathLink, AP enable, auto-connect and TLS are **not** fields.

Input isolation uses the validated POC recipe: `ScriptRequire | LogView` reapplied
every 50 ms, every enabled `GamePlay.InputGroup` disabled and restored, cursor saved
and restored, a full-screen raycast blocker and a `GraphicRaycaster`. No second
`EventSystem` is created. Keyboard V1: `Tab`/`Shift+Tab` and `Up`/`Down` move,
`Left`/`Right`/`Home`/`End` edit, `Backspace`/`Delete` delete, `Ctrl+V` pastes,
`Enter` saves, `Esc` cancels. Mouse click selects a field or activates a button.
Gamepad text entry is deferred; the screen still blocks gamepad input from the title.

## 3. Password is session-only

The `Client/Password` config entry is removed. The screen writes the password to
`ApSecrets` only; the AP client (#72) reads it from there. Legacy `[Client] Password`
lines are scrubbed on load and after every save. The password never appears in the
config, logs, `ap-session.json` or the save. The summary prints only
`password=<not persisted set=True|False>`.

`General/PasswordRequired` is a non-secret reminder (never the password). A legacy
non-empty password sets it during migration; a successful login stores
`!string.IsNullOrEmpty(session password)`; an `InvalidPassword` refusal sets it. The
first-run gate uses it together with an empty `ApSecrets` to reopen the login screen
on the next launch.

`[General] EnableArchipelago`, `[General] AutoConnect` and `[Client] DeathLink` are
also legacy keys and are scrubbed: AP is active when the slot is set, auto-connect is
always on, and DeathLink comes from the server's `slot_data`.

## 4. Seed, DeathLink and `Ap/_pending/`

The seed is not a login field. Boot behavior:

| Slot | Cached server seed | Boot namespace |
|---|---|---|
| empty | — | vanilla (AP inactive) |
| set | valid | `Ap/<cachedSeed>/` |
| set | missing/invalid | `Ap/_pending/` |

`Ap/_pending/` is a shared staging tree used only before the AP client knows the
server seed. It is never written to the config as the cached seed.

The AP client (#72) flow after login:

1. Read `RoomState.Seed` and `slot_data` (including `death_link`).
2. Call `ApSaveIsolation.TryApplyConnectedSeed(seed, out changed, out reason)`.
   This switches/bootstraps `Ap/<serverSeed>/`; the first login usually moves from
   `_pending` to the server seed. A corrupt/newer/mismatched sidecar rolls back.
3. Call `ApConfig.SetCachedSeed(seed, out error)` so the next boot goes directly to
   the server tree.
4. Call `ApRuntimeHost.RestartClient()` so the client re-creates its config snapshot
   with the server seed and session password.
5. Call `ApUiHost.RequestGameReloadCaches("server seed")`. This runs
   `TsConfigDataManager.ReloadAccountScopedCaches()` and
   `ArchiveEnv.InvalidateActiveSlotCache()` only; the title stays interactive and the
   next **Start** loads the server-seed save. Do **not** call the full
   `TsGameGlobal.ForceReloadGame()` reset here: it starts `Login.StartGame()` itself and
   can leave the title/update-log flow waiting. The full reset remains available for a
   future loaded-save case.
6. Enable DeathLink from `slot_data.death_link`; no local config is involved. The
   client always subscribes to the `DeathLink` tag but gates send/receive on the slot
   value. The world publishes `death_link` top-level and in `options`.

The login screen itself updates the live namespace when the slot/host identity
changes, but it runs before a save is loaded, so it does not need to reset the game:
the next Start uses `Ap/_pending/` (or the cached seed). For the server seed it also
reloads the account caches without reloading the title. If the AP client connects
after play has already started, `TryApplyConnectedSeed` refuses and the restart marker
is shown instead.

## 5. Config

| Entry | Meaning |
|---|---|
| `General/Seed` | Hidden server-provided seed cache. Not user-editable. |
| `General/PasswordRequired` | Non-secret reminder that the room needs a password. |
| `Client/Host`, `Client/Port`, `Client/UseTls` | Written from the combined server field. |
| `Client/SlotName` | Empty disables AP. |
| `Client/Game` | AP game name (advanced; default `BlazBlue Entropy Effect`). |
| `UI/SettingsHotkey` | Login hotkey, default `F9`. |

The password is not a config entry. Timeouts/backoff/debug entries remain for #72.
`Diagnostics/ClientSelfTestKey` (Debug builds only since #122) is migrated from the old
`F9` default to `F12` because
`F9` is the login hotkey.

## 6. F1 status

The details panel shows:

- `Config source` = `BepInEx config <path>`;
- active `Seed`: the cached seed or `pending login`;
- `Seed source` = `AP server after login` while on `_pending`;
- `Restart` + `restart required` only when the cache reload/reset fallback failed
  (`ApMode.RestartRequired`).

## 7. Runtime validation checklist

The screen was **not** launched by the agent. **Test 1 passed on 2026-11-26** against
the local Docker AP 0.6.8 room (`127.0.0.1:38281`, slot `BBEETest`): an unreachable
`archipelago.gg` config opened the screen with the error, an `InvalidSlot` typo kept it
open across `ScenePatch/SceneTransition/SceneLogin`, the corrected login applied seed
`99839687692885328572`, reloaded the account caches, closed the screen, and Start loaded
`isNew=False slot=1`; the game reached `SceneFight/SceneLobby` without the full-reset
softlock. **Test 2 also passed:** with a cached seed and reachable room, the launch did
not auto-open; F1/F9 opened/closed on `SceneLogin`, and Save while already connected
closed without restarting the client; Start loaded `isNew=False slot=1` into the lobby.
**Test 3 also passed:** the password room auto-opened the screen after relaunch with
an empty session password; wrong passwords kept it open with `InvalidPassword`; the
correct password connected. A queued `disconnected-fatal` dialog from the failed
attempt is now cleared on `Connected` and on every successful login save.
**Test 4 also passed:** clearing the slot disabled AP and used vanilla immediately;
relaunch with no slot auto-opened the login screen across the startup scenes;
reconfiguring `127.0.0.1:38281` + `BBEETest` re-armed `_pending`, applied the server seed
and reloaded caches. **Test 5 also passed:** `ClientSelfTestKey=F9` migrated to `F12`;
`ui.settings -> F9` and `client.selftest.check -> F12` were registered together, F12
sent a self-test check and F9 still opened the login screen. **Test 6 also passed:**
`Client/Game=ChecksFinder` produced `InvalidGame` and auto-opened the screen with the
server error; the screen cannot edit `Game` (advanced config). Cancel closes the screen
and F9 reopens it; whether an unconfigured first-run screen should be cancellable is an
open owner decision. **Follow-up:** the owner chose a confirmation — Cancel/Esc shows an
in-canvas "close anyway?" prompt (Stay/Close) when the draft is invalid, the login failed
or a connection is running, and a valid draft closes immediately. Save with a cleared
slot asks before disabling AP. Prompts log `login confirmation shown/dismissed/accepted
reason=…`; runtime pass pending. **Fix:** `TryValidate` accepts an empty slot, so
`HasValidDraft` also required `IsActive`; a cleared slot now always asks, and every close
logs `login close requested source=…` / `login screen closed reason=…`. **Test 7c
passed:** Esc and mouse Cancel both prompt with `validDraft=False`, Stay keeps the
screen, Close logs `reason=confirmed-close` with no save, a valid draft closes as
`reason=valid-draft`, and Save with a cleared slot asks `reason=disable` before
`active=False`.

1. With no slot configured, launch the game: the login screen must appear during
   startup (before the title is interactive) and stay open across
   `SceneEntry -> SceneTransition -> ScenePatch -> SceneLogin`. The gamepad cannot
   operate the title behind it.
2. After closing or saving, press `F9` on the initial title: the screen opens fully
   black, keyboard/mouse edit fields, and `Esc` closes/restores input.
3. `F9` does nothing on save select, lobby, settings, loading or in a run.
4. Save server/password/slot: the screen must stay open with `Connecting…` until the
   client reports `Connected`, then close. A wrong password/slot must keep it open with
   the client error. The password is not in `BbEeArchipelagoMod.cfg` and does not
   prefill after relaunch. Host/port/slot persist.
5. Invalid server/port/slot is rejected inline. An empty slot saves as “AP disabled”.
6. With a slot but no cached seed, the log shows `Ap/_pending/`; the next Start uses
   `_pending` (no game reset needed from the login screen).
7. The client connects, reports the server seed, switches to `Ap/<serverSeed>/`,
   caches it, restarts itself and reloads PlayerData/CloudData. The title stays usable;
   the next Start loads the server-seed save. DeathLink follows `slot_data.death_link`.
8. A password-protected room sets `General/PasswordRequired`; the next launch opens
   the login screen even though host/slot are valid, because the session password is
   empty. Entering it restarts the client without a process restart.
9. Changing the slot/host/password on the title restarts the client; changing the
   slot/host clears the seed cache and arms `Ap/_pending/` for the next server login.

Known limits:

- The screen is title-only by design; it is not a save-select or in-game editor.
  After an ending the game can return to `SceneLogin` with `TsDataSaveManager.loaded`
  still true; F9 stays inactive until the next launch.
- Gamepad text entry is deferred.
- DeathLink requires the server world's `slot_data.death_link` (the updated world
  publishes it). An older world is treated as DeathLink-off. Tested against two real
  rooms: `true` logs `DeathLink received from '…' cause='…'` and shows the toast;
  `false` logs `DeathLink bounce ignored: slot_data.death_link is false/absent.` The
  send hook and the forced death are the separate DeathLink implementation issue —
  `SendDeathLink` currently has no caller and a received bounce is toast-only.
- If the client connects only after the player already started a save, the server seed
  cannot be applied; the restart marker is shown instead.
- A namespace must contain the vanilla `ColdBackup/<slot>` folders: the title's
  `HasColdBackup` calls `Directory.GetFiles` without an `Exists` check, and a throw there
  hides the whole title menu. `TryBootstrap` mirrors them (fallback `1..10`); verified in
  Test 9 (`ColdBackup slots mirrored=10`, Start stayed usable).
