# Hints tab: live hint list and hint requests (issue #102)

> Issue: [#102](https://github.com/Magelon-png/BBEeArchipelagoMod/issues/102).
> Design: [`14-ui-poc-implementation.md`](14-ui-poc-implementation.md) §5, §8.2–§8.5, §15.3,
> [`../discovery/37-universal-tracker.md`](../discovery/37-universal-tracker.md) §6,
> [`../discovery/14-in-game-ui.md`](../discovery/14-in-game-ui.md) §4, §8.2.
> Depends on: [`101-ap-log-panel.md`](101-ap-log-panel.md) (modal shell, structured messages),
> [`72-ap-client.md`](72-ap-client.md) (bounded sender, `Say`), [`63-slot-data.md`](63-slot-data.md) (`item_keys`).

AP 0.6.8 resolves hints **server-side**. `MultiServer.ClientMessageProcessor._cmd_hint`
looks the item name up in this game's datapackage, applies the hint cost, creates/updates
the hint and broadcasts `Hint` packets. The mod therefore does not scout, does not build a
location map and does not implement `CreateHints` for this feature: it sends
`Say("!hint <name>")` and renders the result. The seed's `slot_data.item_keys` keys are
the 241 AP item names the server resolves, so autocompletion has no new data source.

## Files

| File | Responsibility |
|---|---|
| `ApClient/ApHint.cs` | Transport-neutral `ApHint` DTO and `ApHintStatus` (library-free). |
| `ApClient/ApClientInbox.cs` | `ApHintData`/`ApHintsData`: the minimal copied fields that cross the socket/task boundary. |
| `ApClient/ApClient.cs` | `TrackHints` subscription per session, `Hints` snapshot, `HintsChanged` event, `RequestHint`. |
| `Runtime/ApEventBus.cs` | `ApEventType.HintsChanged`. |
| `UI/ApUiLog.cs` | `ApHintRow`, the hint buffer (`SetHints`/`ClearHints`) and its loading state. |
| `UI/ApHintSearch.cs` | Pure case-insensitive autocompletion (5 proposals) and the status label/colour mapping. |
| `UI/ApUiLogPanel.cs` | Fourth tab, hint rows, search field, proposals, status line, `Up`/`Down`/`Enter`/`F8`/`Esc`. |
| `UI/ApUiTextInput.cs` | Reusable manual single-line input (shared with #103). |
| `UI/ApUiEvents.cs` | Parses `HintsChanged` into rows; clears the list on connect/disconnect; `NoteLocalCommand`. |
| `Data/ui_strings.json` | v6 hint labels, empty/loading states, placeholder, errors and toasts. |

## Client contract

- After login (one per generation) `ApClient` calls
  `session.Hints.TrackHints(OnHints, retrieveCurrentlyUnlockedHints: true, slot: ownSlot, team: ownTeam)`.
  The library invokes the callback from the socket thread and from the initial retrieval
  task; on a reconnect the new session is subscribed again. A seed switch clears the
  snapshot and reloads it.
- `OnHintsReceived` copies only ids/flags/status into `ApHintData` and enqueues
  `ApInboxKind.Hints` with the generation. It never touches Unity, the save, the JS
  runtime or the ledger.
- The main pump (`OnHints`) resolves names and replaces `_hintsSnapshot` in one
  assignment, then publishes `ApEventType.HintsChanged` with the snapshot as JSON.
- Names are resolved in the owning world's game: the item in the **receiving** player's
  game, the location in the **finding** player's game (`PlayerInfo.Game`). A missing name
  becomes `Item: <id>` / `Location: <id>`; nothing is guessed.
- `IApClient.RequestHint(string itemName)` trims one single line, rejects empty/control/over
  64 characters, requires `Connected`, and sends `!hint <name>` through the existing
  bounded sender. The server owns lookup, cost and dedupe; the mod does not create hints.

`ApHint` exposes item id/name, location id/name, receiving and finding player slot/name,
`ApHintStatus` (`Unspecified`, `NoPriority`, `Avoid`, `Priority`, `Found`) and the found
flag. The item classification comes from the hint's `ItemFlags` so the row can use the POC
colour palette.

## UI

The Hints tab is the fourth tab of the log panel (#101), cycled with `F11`:

- 7 hint rows above a `932×32` search field, a status line and up to 5 proposal rows.
- Row: `HH:mm  Item → Location, for Player — status`, item coloured by classification,
  status coloured found = green, priority = yellow, avoid = red, no priority/not found =
  grey. Status labels: `found`, `not found`, `priority`, `avoid`, `no priority`.
- Empty state: "No hints yet - search below or use !hint in chat." A loading state
  ("Loading hints…") is shown for the first 10 s after opening while the initial
  `TrackHints` retrieval is in flight; an empty answer then falls back to the empty state.
- Search: case-insensitive substring over `slot_data.item_keys` keys, max 5 proposals,
  selection clamped after every edit and reset when the query changes, no-match line for
  an empty result. `Up`/`Down` select, `Enter`/`F8` request, `Esc` clears the query (a
  second `Esc` closes the panel). The query clears after a request.
- A request with no connection or no `slot_data` writes a red local line in the panel and
  sends nothing. An accepted request shows "Hint requested: <item>", clears the field and
  adds a `Hint request` row to the Server events tab; the list updates when the server's
  `Hint`/`CommandResult` arrives. No local hint row is fabricated.
- The field only takes keys while the Hints tab is active; switching tabs blurs it. Input
  isolation and the raycaster follow the log panel rules (only while open). A runtime tab
  switch applies the Hints-tab visibility immediately (field + proposals), so the search
  is available as soon as the tab is selected, not only after reopening the panel.

## Configuration and strings

No new hotkey: the tab uses `F3`/`F11` from #101. `slot_data.item_keys` is read from
`ApClient.Current.Session.SlotDataModel`; a room without `slot_data` disables the search
with `hint.error.no_slot_data` instead of guessing names.

`Data/ui_strings.json` v6 adds `log.tab.hints`, `log.empty.hints`, `hint.loading`,
`hint.search.*`, `hint.status.*`, `hint.error.*`, `hint.requested`,
`toast.hint_requested` and `log.label.hint_request`. English only; player-facing terms
follow `LEXICON.md`.

## Tests

`ApHintSearchTests` covers case-insensitive substring matching, empty query, the 5-proposal
cap, selection clamping, selection reset on query change, no match, duplicate candidates,
and the `ApHintStatus` → label/colour mapping. The suite is part of
`dotnet test` (155 passed, 0 failed).

## Runtime evidence (first in-game pass, 2026-11-26)

Room `98140285677669190941` had no hints (`hints updated count=0`), but the owner confirmed
the Hints tab and its search field are visible immediately after selecting the tab with
F11/mouse, including after the runtime tab-visibility fix. `LogOutput.log` shows
`hint feed subscribed slot=1 team=0`, `hints updated count=0`, and the Hints tab in the
`log panel tab=…` sequence.

**Still to observe:** a room with active hints (found and not-found rows, 100-row scroll), an
actual `!hint` round trip from the search field, an unaffordable/already-hinted request,
a reconnect re-subscribe without duplicates, and a seed-switch reload.
