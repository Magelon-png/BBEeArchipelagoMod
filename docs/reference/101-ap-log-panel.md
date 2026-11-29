# AP log panel with Received, Sent and Server events tabs (issue #101)

> Issue: [#101](https://github.com/Magelon-png/BBEeArchipelagoMod/issues/101).
> Design: [`../reference/14-ui-poc-implementation.md`](14-ui-poc-implementation.md) §5, §7, §8,
> [`../discovery/14-in-game-ui.md`](../discovery/14-in-game-ui.md) §4–§6.
> Related: [`88-ui-and-messaging.md`](88-ui-and-messaging.md) (host/canvas/theme/strings),
> [`72-ap-client.md`](72-ap-client.md) (event payloads), [`74-item-ledger.md`](74-item-ledger.md) (item stream index).
> Hints tab: [`102-hints-tab.md`](102-hints-tab.md). Chat panel: [`103-chat-and-commands.md`](103-chat-and-commands.md).

The POC's log surface was never shipped: #88 kept at most eight recent items/checks in
memory and rendered two of them, and `PrintJson` was reduced to one text line that the UI
dropped. This issue adds a modal, scrollable log with **Received**, **Sent**, **Server
events** and (from #102) **Hints** tabs, fed by the existing `ApEventBus`, with stable
dedupe keys across reconnects.

## Files

| File | Responsibility |
|---|---|
| `ApClient/ApServerMessage.cs` | Transport-neutral server-message DTO (`ApServerMessage`, `ApMessageSpan`, `ApServerMessageKind`), the `LogMessage` → DTO factory, and `TryParse`/`ToFields` for the event-bus JSON. |
| `ApClient/ApMessageColor.cs` | Library-free palette enum shared by the DTO and the UI. |
| `ApClient/ApClientInbox.cs` | `ApPrintJsonData` now carries the DTO; `ApInboxKind.Hints` is the #102 feed. |
| `ApClient/ApClient.cs` | Subscribes `session.MessageLog.OnMessageReceived` once per session, copies to the inbox on the socket thread, publishes `ApEventType.PrintJson` from the main pump, keeps the raw packet capture as a fallback. |
| `UI/ApUiLog.cs` | Pure unbounded row lists and dedupe keys (Received/Sent/Server events/Hints), item/severity/palette colours, `ApUiItemType`. |
| `UI/ApUiLogPanel.cs` | The modal panel: canvas at sorting order 30500, tabs, 13 rows, wheel scroll, Hints tab/search, footer, input isolation. |
| `UI/ApUiTextInput.cs` | Reusable manual single-line input (also used by #103). |
| `UI/ApHintSearch.cs` | Pure autocompletion model and status labels (also used by #102). |
| `UI/ApUiEvents.cs` | Appends every bus event to the log, parses the structured server message, owns the chat transcript, exposes `NoteLocalCommand`. |
| `UI/ApUiHost.cs` | F3/F11 hotkeys, open/close, blocking/dialog/scene/unload handling, `IsLogOpen`. |
| `Config/ApConfig.cs` | `UI/LogHotkey`, `UI/LogTabHotkey`; conflict repair. |
| `Data/ui_strings.json` | v6 English strings for the panel, server-event kinds and status lines. |
| `Runtime/ApDiagnostics.cs` | `[AP:Diag]` gains `log=… logTab=… chat=…`. |
| `UI/ApUiSelfTest.cs` | Steps 13/14 publish a structured chat and a hint snapshot for offline validation. |

## Structured server messages

`ApClient` subscribes `session.MessageLog.OnMessageReceived` in `OnConnectSuccess`, once per
session/generation. The callback runs on the socket/task thread and only builds the DTO
(strings/ids/enums) and enqueues `ApInboxKind.PrintJson`; the main pump publishes
`ApEventType.PrintJson` with the DTO serialized in `ApEvent.Json`.

`ApServerMessage` carries:

| Field | Meaning |
|---|---|
| `kind` / `kindRaw` | `ApServerMessageKind` and the AP message-type name (kept for #88 diagnostics compatibility). |
| `text` | Full sentence (all parts concatenated). |
| `message` | Chat body without the sender prefix (`Chat`/`ServerChat`). |
| `sender`, `senderSlot` | Player the message is about (chat sender, item sender, join/leave player). |
| `item`, `itemId`, `location`, `locationId` | First item/location part when present. |
| `found` | Hint found flag when present. |
| `spans[]` | `text`, palette `color`, `bold`, `underline`, `background`. |

`MessageLogHelper` splits multi-line `PrintJson` packets into one message per line, so the
log gets one row per line. The raw `PrintJsonPacket` capture is only used while the typed
subscription is absent (packets buffered during `Connecting`); it is suppressed on the
socket thread once `_messageLogSubscribed` is set, so a packet is never published twice.

The library's parsed `MessagePart` does not expose bold/underline, so those span flags are
always `false` in V1; the palette colour and the background flag are mapped.

## Buffers and dedupe keys

`ApUiLog` is process-lifetime only (no persistence; a relaunch starts empty) and keeps the
**full session history**: there is no per-tab entry cap. The panel renders only the visible
window, so extra rows do not cost per-frame rendering work.

| Tab | Added from | Dedupe key |
|---|---|---|
| Received | `ItemReceived` | the item-stream index; a full `index: 0` replay never duplicates. A row first seen in a replay is marked `(replay)`. |
| Sent | `LocationChecked` | the numeric location id; a queued check re-sent after a reconnect never duplicates. |
| Server events | connection/error/trap/DeathLink/adoption/victory/DLC/drift/structured messages/commands | none (every line is kept). |
| Hints | `HintsChanged` | the whole snapshot is replaced, so a reconnect/re-subscribe cannot duplicate. |

The Sent row shows the item the server reported for that location when known: `ItemReceived`
remembers `locationId → item name` and `AddSent` uses it if the `LocationChecked` payload has
no item. No item is fabricated when the location was never seen.

## Panel

- Full-screen black blocker at alpha 0.55, 980×620 panel, title/subtitle, four tabs with
  counts, 13 rows of 16 px TMP text with ellipsis, footer with key hints and a
  `from-to/total` scroll indicator.
- Tabs: mouse click, `F11` cycles, the selected tab survives closing. `F3` toggles and
  `Esc` closes (on Hints, `Esc` clears a non-empty search query first).
- Mouse wheel scrolls the active tab (configurable none; one line per notch).
- Rows are rebuilt from the buffers on `ApUiLog.Version` changes; new entries appear live
  while the panel is open.
- Every `Image` uses the shared 1×1 white sprite and the game UI material; TMP uses
  `TMP_Settings.defaultFontAsset`. The panel shares `ApUiTheme` and follows the validated
  #89 settings-screen pattern: it owns exactly one canvas and one raycaster while open and
  destroys them on close, so no duplicate or stale canvas survives a scene change, a
  close or a plugin reload; no second `EventSystem` is created.
- Input: `UI/ApUiInputIsolation` (re-applied every 50 ms), a `GraphicRaycaster` and the
  blocker only while the panel is open; closing restores input groups, cursor and locks.
  The canvas and all objects are destroyed on close.
- The panel closes itself when a native `DialogBox`, a loading/movie transition or a real
  blocking window appears; it also closes on `PreSceneUnload`, on UI disable and on plugin
  unload. It never opens over a native dialog or while another AP modal owns the input.
- The game keeps running behind the panel (footer line), matching the POC caveat.
- The status chip shows a dedicated bottom label with the active shortcuts (details /
  log / chat / login) so the log and chat panels are discoverable without reading the
  config; the F1 details panel repeats the same line and also lists the progress key
  (#131). The shortcut bar is a separate TMP label, not a fourth line of the clipped
  status text.
- Switching tabs re-applies the per-tab visibility immediately (the Hints search field and
  proposal rows are only active on the Hints tab); a runtime tab switch is equivalent to a
  fresh open, so the search never requires closing and reopening the panel.

## Hotkeys and configuration

| Key | Default | Notes |
|---|---|---|
| `UI/LogHotkey` | `F3` | Opens/closes the log; refused while blocked/transitioning. |
| `UI/LogTabHotkey` | `F11` | Cycles tabs only while the log is open. |

There is no `LogMaxEntries` setting anymore: the tabs keep the full session history and the
panel renders only the visible rows.

`ApConfig.ValidateUiHotkeys` rejects/migrates an invalid or duplicate log/chat hotkey
(details F1, login F9, progress F2, self-test F10, client self-test F12, timeout F8,
clobber F7 and the other new keys) and saves the repaired file with a warning. The
diagnostics keys only exist in Debug builds (#122).

Only one AP modal is open at a time: `ApUiHost.AnyPanelOpen` includes the log, the chat
(#103) and the progress screen (#131), and a native dialog or a real blocking window
closes the open panel. See [`131-progress-screen.md`](131-progress-screen.md).

`F8` is reserved by the Hints tab for "request the selected hint"; the Debug-only
send-timeout probe also defaults to `F8`, so enabling both at once is a conflict the player
can see in the config file.

## Diagnostics

`[AP:Diag]` now includes `log={received,sent,events,hints} logTab={tab} chat={lines,follow,offset}`,
plus `IsLogOpen`/`IsChatOpen`. The Debug-only self-test (F10, #122) publishes a structured
`Chat` message and a two-row hint snapshot in steps 13/14.

## Tests

`tests/BbEeArchipelagoMod.Tests` compiles the pure files (`ApUiLog`, `ApHintSearch`,
`ApChatCommands`, `ApChatLog`, `ApHint`, `ApMessageColor`) and covers: index/location dedupe,
replay marking, full-history retention (no cap), hint replacement, severity/item/palette
colours, the location→item note, and full reset.

`dotnet build` Debug/Release: 0 warnings / 0 errors. `dotnet test`: 155 passed, 0 failed.

## Runtime evidence (first in-game pass, 2026-11-26)

Room `98140285677669190941`, 3-pack, slot `BBEETest`, 2560×1440. The owner confirmed the
panels and the shortcut line. `LogOutput.log`:

- `log panel built refRes=2560x1440 sort=30500 tab=Received|Hints`,
  `log panel open tab=…`, `log panel tab=Sent|ServerEvents|Hints|Received`, and
  `log panel closed reason=hotkey|escape` — opening, all four tabs (F11/mouse), and both
  close paths work; the selected tab is remembered between opens.
- `settings input isolation on/off` around each open/close, and
  `visibility chip=False … dialog=True` while open / `chip=True` after close — the input
  isolation and the overlay hiding/restore path work.
- `chat panel built … sort=30600 maxLines=200`, `chat panel open`, `chat panel closed
  reason=hotkey` — F4 toggles the chat panel.
- `chip shortcuts 'F1: details | F3: log | F4: chat | F9: login'` — the top-right shortcut
  bar renders (owner-confirmed after the dedicated-label fix).
- `hints updated count=0` for this room (it had no hints): the Hints tab opened and its
  search field is visible after a runtime tab switch (the reported defect).

**Still to observe:** a live item and its replay in the Received tab, a check re-sent after
a reconnect, structured server messages with content, a native dialog over the panel, a
scene change and a resolution/scale change while the panel is open.

## Uncapped history (2026-11-29)

The first #83 pass exposed that Received, Sent and Server events stopped at 100 rows. The
100-entry ring buffer and `UI/LogMaxEntries` were removed. `ApUiLog` now keeps every row for
the process lifetime; the panel still renders only its 13 visible rows, so scrolling is the
only cost. Hints keep the whole server snapshot for the same reason. The retention test adds
150 Received / 120 Sent / 110 event / 150 hint rows and asserts every row is kept.
