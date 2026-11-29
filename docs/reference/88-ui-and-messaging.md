# In-game UI and native messaging (issue #88)

Implementation reference for the V1 in-game surface: a display-only uGUI status
chip/dot, a read-only F1 details panel, native `WindowUtil` toasts/dialogs, an
English-only string table and the blocking-window rules. The AP client (#72), the
item ledger (#74), the feature watchers (#73+), the login screen (#89) and the
adoption flow (#90) consume this layer; they do not build their own UI.

## 1. Source layout

| Path | Responsibility |
|---|---|
| `UI/ApUiEvents.cs` | Event processor, UI state snapshot, notice queue, batching groups, replay/adoption/error rules and the public `ApUiEvents.Show*` facade. |
| `UI/ApUiHost.cs` | Persistent `MonoBehaviour` pump: readiness wait, 4 Hz blocking probe, 1 Hz state sync, notice/dialog dispatch, hotkeys and scene cleanup. |
| `UI/ApUiOverlay.cs` | Runtime `ScreenSpaceOverlay` canvas, status chip/dot, F1 panel and fallback toast. |
| `UI/ApUiTheme.cs` | uGUI/TMP construction helpers, the 1x1 white sprite, the game UI material and safe text escaping. |
| `UI/ApUiStrings.cs` | Loads the single `en` table from `Data/ui_strings.json` (embedded default, config override). |
| `UI/ApUiBlocking.cs` | Known blocking-window/transition/input-lock probe. |
| `UI/ApUiBridge.cs` | UI side of the native bridge (`ui.toast`, `ui.dialog`) and the injected `ApUiBridgeResult`. |
| `UI/ApUiSelfTest.cs` | Debug-only synthetic event injector (#122), disabled by default. |
| `js/bbee_runtime.js` | External JS runtime (version 4) now exposes the `ui.toast` and `ui.dialog` host methods plus the #74 item ledger plumbing. |
| `Data/ui_strings.json` | English-only message catalog and panel labels. |

The runtime bridge remains `Runtime/ApJsBridge.cs`; the UI does **not** evaluate a
second JavaScript runtime. `UI/ApUiBridge.cs` reuses the #70 per-`JsEnv` install and
`Eval<string>` request host. The project rule "no game-override JavaScript in C#"
is preserved: the `WindowUtil` calls live in the external `js/bbee_runtime.js`.

## 2. Boot and pump

`Plugin.Load` creates `ApUiHost` with `AddComponent<ApUiHost>()` after the runtime
host and makes its object persistent. `ApUiHost`:

1. loads the English string table and registers `ApUiBridgeResult` with
   `ClassInjector`;
2. subscribes to `NOAH.Scene.SceneManager.PostSceneLoad`/`PreSceneUnload` and
   registers the details hotkey;
3. in `Update`, waits for `GameGlobal.IsReady`, `UIManager.Instance`,
   `TMP_Settings.instance` and `TMP_Settings.defaultFontAsset` before building;
4. probes blocking windows at 4 Hz, merges the boot/config environment once per
   second, drains notices, serializes dialogs and refreshes the overlay;
5. closes the panel and abandons an open dialog on scene unload; on plugin unload it
   unregisters its hotkeys, destroys the canvas and resets the UI state.

The runtime host forwards every drained `ApEvent` to `ApUiHost.HandleEvent`; there
is still exactly one `ApEventBus` drain. The UI never reads the socket/session
directly and producers never touch uGUI.

## 3. Display-only overlay

- Root canvas: separate `DontDestroyOnLoad` object, `ScreenSpaceOverlay`,
  `sortingOrder = 30000`, `CanvasScaler` from
  `UIManager.GetReferenceResolution()`, `MatchWidthOrHeight = 0.5`.
- `UI/Scale` divides the reference resolution (scale 2 = twice the UI size).
  `UI/Anchor` moves the chip/dot between the four corners with a 24 unit margin.
- No `GraphicRaycaster`, no raycast targets and no second `EventSystem`.
- Every runtime `Image` gets the 1x1 white sprite and, when available, the game's
  `InputLock` UI material; a null-sprite `Image` renders nothing in this build.
- TMP always uses `TMP_Settings.defaultFontAsset`.

Visibility:

| Situation | Chip | Run dot | F1 panel |
|---|---|---|---|
| Title / save select / lobby | `UI/ShowStatusChip` | hidden | closed by default |
| Individual Breed run | `UI/ShowInRunChip` (default off) | shown when the text chip is off | available |
| Blocking window / transition | hidden | hidden | closed/hidden |
| `UI/Enabled = false` | hidden | hidden | hidden |

The chip shows the connection line, `Seed | Slot | Team`, `items | checks` and a
coloured dot. The F1 panel is read-only and shows the build configuration
(`Debug`/`Release`), connection, seed/slot/team, server, game, AP path, save state,
item/check counts, traps, filler buffer, last error, replay marker, recent
items/checks and the Universal Tracker hint. `F1` (or `UI/Hotkey`) also writes the
usual `[AP:Diag] summary reason=ui.details` line.

## 4. Blocking-window rules

`ApUiBlocking` treats these as blocking only when the window is **actually visible**
(`activeInHierarchy`, `Inited`, not `Recycling`, and not faded out): `DialogBox`,
`Loading`, `FullScreenMovie`, `PromptDetail`, an opaque `WindowBlackEdge`, and the
game input locks `AsyncLoading`, `GameLoading` and `Cinema`. `InputLock` is acquired at
boot, so it is tested by its flags rather than by window existence. `Transitioning`
(loading/movie/black edge/cutscenes) excludes native dialogs and is used to
delay/cancel dialogs; `Blocking` also hides the chip while a dialog is open.

`MessageTipWithAudio` is a tutorial/audio tip, not a modal, so it does **not** hide
the chip or block F1. A bare `LockFlag.Dialog` is likewise not enough: the game can
leave it set after a story dialog while no visible `DialogBox` exists. The title, save
select and lobby are full-screen but are deliberately **not** blocking. The probe
logs `reason=` (`window:DialogBox`, `reason=input:transition`, or `reason=none`) so a
false positive is identifiable.

Runtime finding (2026-11-26): a stale `DialogBox` acquired during the story/lobby flow
made the lobby report `blocking=True transitioning=False top=Lobby`, hiding the chip
and refusing F1. The visible-window rule fixed it; the lobby now logs
`blocking=False ... reason=none`, the chip is visible, and F1 opens.

The probe also feeds `ApGuards.ModalUiProbe`, so other hotkeys share the same
answer. `ApUiHost` hides the overlay before opening its own native dialog, so the
topmost custom canvas can never sit above the game's `DialogBox`.

## 5. Native bridge

`js/bbee_runtime.js` (version 4) adds the `bbee.ap.host.handle` UI methods:

| Method | JS behaviour |
|---|---|
| `ui.toast` | `require("Core/WindowUtil")` → `QueueMessages(text, duration, force)`. |
| `ui.dialog` | Acquires `Window/DialogBox` directly, shows it, polls its window/`windowResult`, and calls `ApUiBridgeResult.DialogResult(requestId, ok)`. |

C# serializes dialogs: one active, fatal dialogs first, duplicate keys suppressed
for 60 s, at most 8 queued, a 180 s timeout and a 180 s safety net. The JS side
acquires the `DialogBox` directly (after checking that no dialog is already open),
resets `windowResult`, shows it, and polls `UIUtil.FindWindow(DialogBox)` every
100 ms. When the window is gone it reports `windowResult` (true/false); a window that
does not record a result resolves true for OK and false for Yes/No. This avoids the
unreliable callback/Promise result paths in this build. A 0.5 s cooldown after a
result lets the game recycle the `DialogBox`. If the `DialogBox` disappears without
the poll reporting (or a scene tears it down), a C# `FindWindow("DialogBox")` check
clears the active slot after one second, so the overlay and F10 cannot stay blocked
forever. A scene unload abandons the active dialog; only **persistent** critical
dialogs (save-blocked, adoption, DLC, identity, real fatal/victory) are re-queued, up
to three attempts. Self-test events are non-persistent, so a synthetic fatal dialog
never repeats across a scene transition. If the native call fails, the dialog is
logged and shown as a fallback overlay toast; a yes/no callback receives `false`
(the safe default). `ApJsBridgeResult.DialogResult` is a secondary result channel in
case the dedicated injected type is not visible to Puerts. Toasts use
`QueueMessagesNoRepeat` unless `force` is set (DeathLink, disconnect, errors), and are
queued while loading/transitioning/dialog state is active. The C# toast path parses
the **inner** JS `{ok:...}` result: a native `WindowUtil.QueueMessages` failure now
falls back to the overlay toast instead of being treated as success by the request
envelope. Successful/failed/fallback toasts are logged (`native toast queued`,
`native toast rejected`, `toast fallback`), and live item notices log
`item toast queued`.

Runtime finding (2026-11-26): a live item could be applied with no visible toast
because the native toast result was not inspected. After the fix, a live
`Filler: Exchange Points` logged `item toast queued` + `native toast queued` and the
toast was confirmed on screen; replay items still produce no toast.

`ApUiEvents` applies the message catalog and batching rules:

- live item notices are grouped and collapsed to
  `Received N items: first (+N-1 more)`;
- consecutive location notices collapse to
  `Checked N locations: first (+N-1 more)` (only when `UI/ShowLocationToasts` is on);
- an item replay (`replay:true`, or `ApUiEvents.SetReplay(true)`) updates counts and
  the F1 history but never toasts;
- adoption produces one consent prompt, one summary dialog and (when items are unknown)
  one warning toast, not a stream of toasts (#90);
- routine toasts are dropped before forced ones when `UI/MaxQueuedEvents` is full.

## 6. Event payload contract

Each `ApEvent` carries `Message` as the human fallback; `Json` is optional and
tolerant (missing fields keep the current state). Producers should publish on the
`ApEventBus` on the main thread or any thread (the bus queues).

| Type | JSON fields |
|---|---|
| `Connecting` | `seed`, `slot`, `team` (optional) |
| `Connected` | `seed`, `slot`, `team`, `items`, `checks`, `host`, `port`, `tls`, `game` |
| `Disconnected` | `state` (`Idle`/`Backoff`/`Blocked`), `reason`, `seconds`, `fatal` |
| `ItemReceived` | `item`, `player`, `classification`, `index`, `replay`, `total` |
| `LocationChecked` | `location`, `item`, `player`, `local`, `count` |
| `TrapQueued` | `trap`, `rooms`, `tier` |
| `TrapApplied` | `trap`, `rooms`, `expired`, `tier`, `message` (catalog text; falls back to `toast.trap`/`toast.trap_active`) |
| `TrapState` | `roomCounter`, `lastRoomKey`, `consumed`, `active` (JS → ledger; not rendered) |
| `DeathLink` | `source` (or `player`), `cause` |
| `Error` | `message`, `fatal` |
| `Victory` | `count` (or `characters`) |
| `Adopted` | `locations`, `effects` (both present = completed summary; absent = late-install “adoption required”) |
| `SaveLoaded` | `loaded`, `isNew`, `slot` |

`replay:true` is authoritative for the item stream. A bare `index:0` without a
`replay` flag is also treated as replay (the server's initial stream); a live item
that really is the first item must set `replay:false` or omit `index`. `total` (if
present) sets the item counter instead of incrementing, which keeps a reconnect
replay consistent.
The public `ApUiEvents.Show*` methods exist for features that need a dialog/toast
without inventing an event: `ShowDlcMissing`, `ShowFatalError`,
`ShowIdentityMismatch`, `ShowInfo`, `ShowDecision`, `ShowToast`, `ShowVictory`,
`ShowAdoptionPrompt`, `ShowAdoptionMismatch`, `ShowAdoptionSummary`,
`ShowAdoptionUnknown`, `ShowUnmappedItems`, `ShowZoneLocked`, plus `SetReplay` and
`SetFillerBuffer`. The adoption prompt is a Yes/No dialog whose callback records
consent in `ApAdoptionService`; the summary is published as an `Adopted` event with
`locations`/`effects`.

## 7. Configuration

Existing `UI/Enabled`, `UI/ShowStatusChip`, `UI/ShowInRunChip`, `UI/Hotkey`,
`UI/Scale`, `UI/Anchor` and `UI/NativeToasts` are reused. New entries:

| Entry | Default | Meaning |
|---|---|---|
| `UI/ShowLocationToasts` | `false` | Toast local location checks; F1 always records them. |
| `UI/ToastDurationItem` | `2` | Item toast duration in seconds (1–10). |
| `UI/ToastDurationEvent` | `3` | Connection/trap/DeathLink/error duration (1–10). |
| `UI/MaxQueuedEvents` | `64` | UI notice queue cap (8–512); routine toasts drop first. |
| `UI/ProgressHotkey` | `F2` | Read-only per-character progress screen (#131). |
| `Diagnostics/UiSelfTest` | `false` | Enable the synthetic UI event hotkey (**Debug only**, #122). |
| `Diagnostics/UiSelfTestKey` | `F10` | KeyCode for the self-test (**Debug only**, #122). |

The AP modals share one imperative host: `ApUiHost.AnyPanelOpen` covers the log
(#101), the chat (#103) and the progress screen (#131), so opening one refuses the
others and native dialogs keep their precedence. The progress screen is documented in
[`131-progress-screen.md`](131-progress-screen.md); it is read-only and never sends a
check, creates a hint or writes the save.

The self-test is diagnostics-only and is not compiled into a Release build. Pressing the
key cycles through a synthetic
connect, a live item, a replay item (must not toast), a location, a queued/applied
trap, a DeathLink, a fatal error dialog, a victory dialog, a disconnect and an
adoption summary. It never touches the AP session, save or game.

## 8. Validation and known limits

Build: `dotnet build -c Debug` and `-c Release` both produce **0 warnings / 0
errors**. The JS runtime passes `node --check` and `ui_strings.json` parses as JSON.

First runtime pass and full surface validation (2026-11-26, `LogOutput.log`): `ui
strings loaded count=64`, `C# dialog result bridge registered (ApUiBridgeResult)`,
`js install env=0 version=2 … bridge=yes`, `overlay built sort=30000
refRes=2560x1440 raycast=no`, `UI surface available`, F1/F10 registered and self-test
steps 1–12 executed. With `seed=test71` the namespace was Ready; the chip appeared on
`SceneLogin` and `SceneLobby` and hid during blocking transitions. The fatal, victory
and adoption dialogs were shown by self-test steps 9/10/12; after closing, `native
dialog '…' closed without a result; clearing` restored `visibility chip=True …
dialog=False` and F10 resumed. The user also confirmed the location toast with
`UI/ShowLocationToasts=true`, the chip hiding with the in-run dot during an individual
Breed run, the chip returning in the lobby, and resolution/`UI/Scale`/`UI/Anchor`
changes without breaking the overlay. The earlier `AP: blocked` was `enabled=True
seed=<unset>` (`[AP:Save] BLOCKED: configured seed is unusable (missing)`), not a UI
defect.

The pass exposed and fixed: startup/critical dialog re-queue rules (persistent only),
F10 blocked while `ApUiHost.HasOpenDialog`, `[HideFromIl2Cpp]` for private UI methods,
and the direct `DialogBox`/`windowResult` poll plus the C# closure safety net.

**2026-11-29 (#90):** the JS callback and the Puerts `setInterval` poll proved unreliable
for Yes/No results — the host logged `closed without a result` and defaulted the answer
to `false`, which declined the adoption consent. The primary result path is now a
C#-driven `ui.dialogPoll` call every 100 ms in `ApUiHost.PumpDialogs`: it reads
`DialogBox.windowResult` in the game environment and returns `{settled, accepted}`.
Confirm-only dialogs keep the old close-without-result fallback; a Yes/No dialog is
never auto-declined while the native result is missing.

Runtime validation requires the game to be launched by the user. Check for:
`[AP:UI] C# dialog result bridge registered`, `[AP:UI] overlay built sort=30000 …`,
the chip on the title/save-select/lobby, the run dot with the chip hidden, `F1`
opening/closing the panel without stealing input, and (with `Diagnostics/UiSelfTest`
on) native toasts/dialogs plus the replay item producing no toast.

Suggested manual pass:

1. Build Release, copy the whole output folder (DLL, AP client DLLs, `js/`) to
   `BepInEx/plugins/BbEeArchipelagoMod/`.
2. Launch once with `UI/Enabled=true`; confirm the chip and `F1` panel. The chip is
   `AP: idle`/`AP: waiting for save` because #72 has not landed.
3. Set `UI/ShowLocationToasts=true` and `Diagnostics/UiSelfTest=true`; press `F10`
   twelve times (close each native dialog before the next press). Step 4 (replay
   item) must not toast; steps 6–8 show trap/DeathLink toasts; steps 9–10 show native
   error/victory dialogs; step 12 shows the adoption summary. The chip/panel must
   hide while a native dialog is visible.
4. Enter an individual Breed run; the chip must disappear and the small dot remain.
   Return to the lobby; the chip returns.
5. Change the window resolution; the canvas rescales. Change `UI/Anchor`/`UI/Scale`
   and reload the config if you want to test the layout without relaunching.

Known limits / next owners:

- The AP client (#72) has not landed: the UI currently shows `AP: idle` and the
  configured seed/slot; real connection data arrives with #72's events.
- The adoption prompt is now wired to #90: accepting a foreign-folder prompt calls
  `ApSaveIsolation.AcceptForeignNamespace()`, and the separate missing-ledger prompt is
  handled by `ApAdoptionService` (consent, rebuild, one save, summary).
- DLC/missing-pack and identity-mismatch dialogs are exposed but have no caller
  until #21/#72.
- #89 owns the login screen and input isolation; it can call
  `ApUiHost.SetExternalModal(true/false)` to hide this overlay while its own modal
  screen is open and reuse `ApUiTheme`/`ApUiStrings` for construction and text.
- A scene unload abandons an active dialog without calling its callback; native
  dialogs are not expected to survive a scene change.
- The self-test is the only way to exercise toasts/dialogs before #72; leave it
  disabled in normal play.
