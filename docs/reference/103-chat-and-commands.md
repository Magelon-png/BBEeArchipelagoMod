# In-game chat and Archipelago commands (issue #103)

> Issue: [#103](https://github.com/Magelon-png/BBEeArchipelagoMod/issues/103).
> Design: [`14-ui-poc-implementation.md`](14-ui-poc-implementation.md) §5, §6.3, §7,
> [`../discovery/14-in-game-ui.md`](../discovery/14-in-game-ui.md) §1.4, §5,
> [`../discovery/22-archipelago-client.md`](../discovery/22-archipelago-client.md).
> Depends on: [`101-ap-log-panel.md`](101-ap-log-panel.md) (structured server messages, Server
> events tab, modal shell), [`102-hints-tab.md`](102-hints-tab.md) (`ApUiTextInput`), #72
> (`Say`, bounded sender).

`IApClient.Say()` existed since #72 but had no caller, and `PrintJson` was reduced to one
text line the UI dropped. There was no way to send a command, read other players' chat or
see the server's answer.

Two AP 0.6.8 facts drive this design:

1. **`!` is the server command prefix** (`MultiServer.ClientMessageProcessor`). `Say` sends
   the line; the server answers `PrintJson` type `CommandResult` (or `AdminCommandResult`).
2. **`/` is the desktop client's local prefix** (`CommonClient.ClientCommandProcessor`).
   Sending `/help` to the server is just chat and produces no answer. The requested
   `/help`, `/release` … UX therefore needs a local slash layer that maps `/cmd` to the
   equivalent `!cmd` and renders the `CommandResult`.

## Files

| File | Responsibility |
|---|---|
| `UI/ApChatCommands.cs` | Pure parser and Tab completion: `/` commands, `!` passthrough, plain chat, refusals. |
| `UI/ApChatLog.cs` | Pure 200-line ring buffer, follow/scroll state, 5 s own-echo dedupe, local-line tracking. |
| `UI/ApUiChat.cs` | The modal panel: transcript, input line, history, completion, rendering. |
| `UI/ApUiTextInput.cs` | Manual single-line input (from #102). |
| `UI/ApUiEvents.cs` | Structured `PrintJson` → transcript + Server events, command-result toast, `NoteLocalCommand`. |
| `UI/ApUiHost.cs` | `UI/ChatHotkey`, open/close, `IsChatOpen`, blocking/scene/unload handling. |
| `Config/ApConfig.cs` | `UI/ChatHotkey`, `UI/ChatMaxLines`, `UI/ChatHistory`; hotkey conflict repair. |
| `Data/ui_strings.json` | v6 chat labels, local replies, refusals, placeholder, footer. |

## Command layer

`ApChatCommands.Parse` trims the line and rejects empty input, control characters and lines
over 255 characters. The first token is the command (case-insensitive); the remainder is
the raw argument text, so `/hint Character: Ragna` and `/missing Zone 1` keep their spaces.
It returns a discriminated action (`SendServer`, `SendChat`, `Local`, `Reconnect`,
`Disconnect`, `Clear`, `Refuse`); the UI does no command-string parsing.

| Input | Action |
|---|---|
| `/help` | Local command header **and** exactly one `!help` send. |
| `/players`, `/status [tag]`, `/release`, `/collect`, `/countdown [s]`, `/remaining`, `/missing [filter]`, `/checked [filter]`, `/alias <name>`, `/hint <item>`, `/hint_location <loc>` | Forward `!<same command>` with the raw arguments. |
| `/connect` | `IApClient.Reconnect()`, local reply. |
| `/disconnect` | `IApClient.Disconnect("requested in chat")`, local reply. |
| `/clear` | Clear the transcript locally. |
| `/admin …` | Refused locally; **never** forwarded, echoed or written to the log (admin-password safety). The refusal line appears only in the chat transcript. |
| Any other `/cmd` | Local error listing `/help`; nothing is sent, so a typo cannot spam the room. |
| `!help`, `!hint …`, … | Forwarded verbatim (except `!admin`). |
| Plain text | Sent as chat. |

Disconnected sends are refused locally and are **not** queued across a disconnect; the
player sees the error and can resend. The parser is pure and unit-tested.

## Panel

- `F4` toggles a 980×620 modal panel at sorting order 30600; `Esc` closes. A full-screen
  blocker, `GraphicRaycaster` and `ApUiInputIsolation` exist only while open; closing
  restores input groups/cursor/locks and destroys every object.
- Transcript: 14 visible rows out of a 200-line ring buffer (`UI/ChatMaxLines`, clamp
  50–1000); the mouse wheel scrolls three lines, the view follows the newest line until
  the player scrolls up, and a "New messages below" line appears while scrolled. One row
  per message; server and player text is escaped and capped, so rich-text injection from
  names/messages is impossible.
- Input row: `UI/ApUiTextInput` (caret, Backspace/Delete, Left/Right, Home/End, 255-char
  cap), `Enter` sends, `Up`/`Down` recalls the last `UI/ChatHistory` lines (default 20,
  clamp 5–50), `Tab` completes `/` and `!` command names, `Esc` clears the input first and
  closes on a second press.
- Footer: `Enter send | Up/Down history | Tab complete | Esc clear/close`.
- Keyboard/mouse only (POC limitation): no `TMP_InputField`, no gamepad text entry and no
  IME in V1.

## Rendering and echo handling

The UI consumes the structured `ApServerMessage` from #101; it never parses text.

| Kind | Transcript |
|---|---|
| `Chat` | `Player: text` in the player's AP palette colour. |
| `ServerChat` | `Server: text`. |
| `CommandResult` / `AdminCommandResult` | `AP: text` in the AP colour. |
| `Hint`, `Tutorial`, `Join`, `Leave`, `Release`, `Collect`, `Goal`, `Countdown`, `ItemSend`, `ItemCheat`, `TagsChanged` | System line. |

All of these also appear in the log's Server events tab with their kind and colour. The
transcript lives in `ApUiEvents.Chat`; closing the panel does not clear it, and a relaunch
starts empty.

Echo rules:

- The player's own line is rendered immediately; if `Say` returns false it is marked
  `(not sent)` and no echo is expected.
- The server echoes the sent line as `Chat`; an echo from our own slot with the same text
  within 5 s is consumed and dropped, so the local line is not duplicated. `/help` records
  the sent `!help` (not the typed `/help`) so the command echo is matched too.
- No `!command` chat echo is duplicated before its `CommandResult`.

While the chat is closed, messages still go to the Server events tab. A
`CommandResult`/`AdminCommandResult` that answers a line the player sent within the last
30 s also shows a short "AP: …" toast, so a reply is not missed. Ordinary chat never
toasts and there is no unread badge in V1.

## Configuration and strings

| Key | Default | Clamp |
|---|---|---|
| `UI/ChatHotkey` | `F4` | must not collide with F1/F2/F3/F7/F8/F9/F10/F11/F12; repaired with a warning. |
| `UI/ChatMaxLines` | `200` | 50–1000. |
| `UI/ChatHistory` | `20` | 5–50. |

`Data/ui_strings.json` v6 adds `chat.title`, `chat.subtitle`, `chat.placeholder`,
`chat.footer`, `chat.new_below`, `chat.not_sent`, `chat.you`, `chat.server`, `chat.ap`,
`chat.local.*`, `chat.error.not_connected`, `toast.command_result` and the command labels.
English only; player-facing terms follow `LEXICON.md`.

## Threading

`Say` uses the bounded sender; all UI work is on the Unity main thread. The socket/task
threads only copy structured message fields into the client inbox (#101); no Unity, save
or JS access happens there. The transcript and the log are main-thread only.

## Tests

`ApChatCommandsTests` covers `/` vs `!`, case-insensitive names, raw arguments with spaces,
the `/help` header plus one send, unknown commands, `/admin` and `!admin` refusal, empty /
control / too-long input, `/connect`/`/disconnect`/`/clear`, command completion and the
absence of `admin` from completion. `ApChatLogTests` covers the 200-line cap, follow/scroll
state, stable windows while scrolled, `FollowLatest`, own-echo dedupe (slot and 5 s window),
clear and the cap clamps. `dotnet test`: 155 passed, 0 failed.

## Runtime evidence (first in-game pass, 2026-11-26)

Room `98140285677669190941` (3-pack, `BBEETest`, 2560×1440). `LogOutput.log`:
`chat panel built refRes=2560x1440 sort=30600 maxLines=200`, `chat panel open`,
`settings input isolation on`, `chat panel closed reason=hotkey`,
`settings input isolation off` — F4 toggles the panel and restores input. The owner
confirmed the panel opens/closes.

**Still to observe:** a `/help`, `/release`, `/remaining` round trip with the server reply,
a plain chat send, chat from a second slot, the echo dedupe, the 30 s command-result toast,
`/relase` refusal, `/clear`, `/connect`/`/disconnect`, `/admin` and `!admin` refusal, and a
256-character line rejection.
