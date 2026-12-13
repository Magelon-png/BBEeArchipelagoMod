# Per-character progress screen (issue #131)

> Issue: [#131](https://github.com/Magelon-png/BBEeArchipelagoMod/issues/131).
> Related: [`63-slot-data.md`](63-slot-data.md) (seed truth),
> [`74-item-ledger.md`](74-item-ledger.md) (potential ownership),
> [`76-potential-gating.md`](76-potential-gating.md) (line catalog and history),
> [`77-mind.md`](77-mind.md) (Mind levels/crystals),
> [`83-run-clear-victory.md`](83-run-clear-victory.md) (goal),
> [`84-tactics.md`](84-tactics.md), [`88-ui-and-messaging.md`](88-ui-and-messaging.md)
> (host/theme/strings), [`101-ap-log-panel.md`](101-ap-log-panel.md) (modal pattern).

Players could not answer “what is left on this character?” or “which potential lines am
I still missing?” without reading F1 diagnostics and log rows. The screen exposes the
same facts as a read-only modal: the 15 per-actor checks, every potential line with its
AP ownership and save-history state, the seed-global location families (Mind, crystals,
Tactics, shared bosses), and a Progression tab for the effective mind level, Zone access,
entropy, difficulties and goal.

## Files

| File | Responsibility |
|---|---|
| `UI/ApProgressPolicy.cs` | Pure model builder and row/status types. Groups location keys, derives every total from the seed, joins ledger lines with the save history and marks the mismatch direction. Linked into the test project. |
| `UI/ApProgressCache.cs` | Pure one-snapshot cache keyed by seed/team/slot. It stores the generation for diagnostics but does not invalidate on a disconnect (a disconnect increments the generation). Linked into the test project. |
| `UI/ApProgressService.cs` | Adapter: reads `ApClient`/`ApItemApplier`, builds live or cached models, owns the cache, and produces the F1 row. |
| `UI/ApProgressScreen.cs` | The modal: one row per included character + detail pane, and the Shared and Progression tabs; wheel/keyboard scrolling, input isolation, destroy on close. |
| `UI/ApUiHost.cs` | `ui.progress` hotkey, open/close, `IsProgressOpen`, `AnyPanelOpen`/`CanOpenPanel` precedence, panel tick/blocked/scene/unload handling. |
| `Config/ApConfig.cs` | `UI/ProgressHotkey` (default `F2`), conflict repair, the `MindCurrencyProbeKey` F2→Home migration. |
| `ApClient/IApClient.cs`, `ApClient/ApClient.cs` | Read-only `IsLocationPending(id)`; the per-session `CheckedLocationsUpdated` feed merges the server's confirmed ids into the checked mirror. The sender is unchanged. |
| `Potential/ApPotentialBridge.cs` | `ReadHistory()` around the new `potential.history` entry point. |
| `js/bbee_potential.js` | Read-only `potential.history` (`@version 2`): expands the save’s stored potential row ids to AP order ids. |
| `Data/ui_strings.json` | v20 English strings; no player-facing text is hardcoded in C#. |

## Data model

`ApProgressPolicy.Build(ApProgressInput)` is pure and takes the seed maps directly
(`LocationIds`, `LocationKeys`, `ItemIds`, `ItemKeys`) plus the checked/pending
predicates, the ledger lines, the optional history map and the clear facts. Taking maps
instead of an `ApSlotData` keeps the model testable and lets a synthetic key prove the
unknown-key path.

Rules:

- **Every total comes from the seed.** The policy does not contain 15, 102, 136, 171,
  49, 39 or 10. Catalog 1.2.0 already removed Mind level 1 and the three quest-granted
  crystals, and a seed can omit DLC actors; a frozen count would go stale.
- **Location families**: `bbee_<actor>_zone_<1..6>`, `bbee_<actor>_zoneboss_<boss>`,
  `bbee_<actor>_clear`, `bbee_boss_<id>`, `bbee_mind_level_<n>`,
  `bbee_mind_crystal_<id>` and `bbee_tactics_<n>`. The `ApBossCatalog` table is used only
  to put the eight zone bosses in zone order.
- **Unknown keys** are ignored and counted in `UnknownKeys` (debug only). A validated
  seed has none.
- **Included actor** = `starting_character` plus the seed's `characters` (#153). Actors
  outside that set are not built at all (#171): they are absent from the list, the
  detail pane and every total, even though the full catalog `item_keys` still contains
  their character and Potential items. A received Potential line for an excluded actor
  is not ownership in this seed.
- When no `slot_data` is available yet, the local-ledger fallback still lists an actor
  named by a received Potential line; once a live or cached seed snapshot exists, the
  included-set filter applies.
- **Statuses**: `Checked` = `IApClient.IsLocationChecked` (the authoritative server set
  for this connection); `Pending` = `IApClient.IsLocationPending` (queued by a watcher,
  not yet confirmed); `Missing` otherwise. Checked wins if both predicates are true.
  A pending check is never rendered as done. The server confirms checks with a
  `RoomUpdate`; `ApClient` now subscribes to `Locations.CheckedLocationsUpdated` and
  merges those ids on the pump, so the screen observes pending → checked without a
  reconnect. A re-login still replaces the whole set from `Connected.checked_locations`.
- **Potential lines**: parsed from the seed’s `bbee_item_potential_<actor>_<orderId>`
  item keys. The display name comes from `item_keys` (for example
  `Ragna the Bloodedge - Attack`); the fallback is `<actorId> - Potential <orderId>`.
  `received` = the #74 ledger set; `history` = the save’s ever-obtained list;
  **`mismatch` = history and not received**. Received-but-not-taken is the normal state
  and is never flagged. Within an included actor, a received line that the seed’s pool
  does not describe is still shown, because hiding ownership is worse than an unknown
  line.
- **Shared families**: Mind levels, Mind Crystals, Tactics and the three shared bosses.
  They have no character owner and are never duplicated per actor. The Shared tab shows
  only these location families; progression state lives on the Progression tab (#178).
- **Progression state**: the effective mind level (#177), Zone access, Progressive
  entropy reduction (omitted on a `normal` seed, #170), unlocked difficulties and the goal
  (`cleared N/3`, victory sent). Escape death, Tactic Rarity and the permanent filler
  counts are shown as item-upgrade rows on the same tab. These rows are client/ledger
  state, not seed locations.

### Why the history is read through JavaScript

`dungeonInfo.record.potentialSelectList[actorId].list` stores
`BaseActorPotentialConf` **row ids**, and one row covers one or more `orderId`s
(`row.orderId` is an array). AP item identity is `(actorId, orderId)`, so the mapping
must happen where the game table is available. `potential.history` expands each stored
row through `Xlsx.BaseActorPotentialConf.All` and returns
`{ ok, source, actors: [{ actorId, orders }] }`. It installs no wrapper, never writes the
save and never sends a packet; it returns `ok=false` with a reason while the model or the
table is unavailable.

The read happens **only while the screen is open**, throttled to 1 Hz, through
`ApPotentialBridge.ReadHistory()`. C# never contains inline JavaScript.

## Offline and cache behavior

The server checked set is authoritative only for the current connection. The screen
therefore caches the last live model by **seed/team/slot**:

- while connected and a `slot_data` is available, the 1 Hz model is live and replaces
  the cache;
- after a disconnect (or while a reconnect has no `slot_data` yet), the cached model is
  shown with `Last updated Ns/m ago (offline)`, never as live. The cache stores the model
  built while connected (its `Live` flag is `true`); `ApProgressService` returns it as
  `WithLive(false)` on every cache/fallback read, so the stored snapshot never changes
  and the rebased view is what the screen and F1 see;
- before any connection (or with a different seed/slot) there is no snapshot: the
  screen lists only local ledger rows (received potential lines) and shows
  `Connect to load progress.`;
- the generation is stored for diagnostics but is not part of the key, because a manual
  disconnect increments it and would hide exactly the snapshot the player wants to read.

## Layout and controls

The panel is 1120 × 700 at sorting order 30500, on `ApUiTheme`, with the #101 modal
rules (input isolation and `GraphicRaycaster` only while open, full destroy on close,
game keeps running behind it).

- **Characters tab**: one row per **included** character on the left and a scrollable
  detail pane on the right. Each row shows `Z z/6  B b/8  C marker  P p/total` and a
  `!N` mismatch badge. Excluded actors have no row (they are not in the seed; #171). The
  detail pane shows the actor summary, every zone, every zone boss, the clear and every
  potential line, with distinct checked/pending/missing markers and the history-only
  mismatch marker.
- **Shared tab**: the four shared location families only. Each family has a summary line
  followed by every location row with its checked/pending/missing marker. Progression
  rows are not duplicated here (#178).
- **Progression tab**: the effective mind level, Zone access, Progressive entropy
  reduction (only for a `progressive_entropy` seed), unlocked difficulties, the goal, and
  the item-upgrade rows (Escape death, Tactic Rarity, filler). The mind line is
  `Effective mind level: 5 (raw 10, 1/10 copies, cap 5/50)`; with zero copies it explains
  that raw-level checks still fire while attributes do not, and before the watcher has a
  snapshot it says waiting instead of claiming 0. The Zone access line shows the ledger's
  Progressive Zone Access copies (`copies/max`) and the derived unlocked zones
  (`2..copies+1`); it turns green once the clear threshold is met. The entropy line shows
  the received regulator count (`copies/max`) and the shared minimum Entropy it allows
  (`max(0, starting − step·copies)`). A `normal` seed has no AP Entropy floor, so the line
  is omitted entirely (#170). The difficulties line reflects the mode ladder: all three
  modes when `difficulty_unlocks` is off, otherwise Extreme plus the received
  Advanced/Normal unlocks. The Tactic Rarity row names the guaranteed tier instead of the
  raw quality number (`Tactic Rarity: 1/3 copies - Guaranteed blue tactics`; the tiers are
  the game's badge colours white, blue, purple and gold). The goal line shows the selected
  condition and its qualified progress plus the difficulty/Entropy filter (#149), for
  example
  `Goal: 2/5 distinct characters | Minimum Advanced, min Entropy 50`. All rows are client
  state, so they also render from the offline snapshot.
- **Tabs**: click a tab header; `Tab` cycles Characters → Shared → Bosses → Progression →
  Characters and Left/Right select the previous/next tab.
- **Scroll**: mouse wheel over the character list scrolls that list, otherwise the
  active pane; Up/Down and PageUp/PageDown scroll the active pane.
- **Close**: `F2` (or `UI/ProgressHotkey`) toggles it; `Esc` closes it.
- Only one AP modal is open at a time: `ApUiHost.AnyPanelOpen` now includes the progress
  screen, so the log (#101), chat (#103), settings (#89) and native dialogs keep their
  existing precedence.

## Hotkeys and configuration

| Entry | Default | Meaning |
|---|---|---|
| `UI/ProgressHotkey` | `F2` | Per-character progress screen. |
| `Diagnostics/MindCurrencyProbeKey` | `Home` | Debug-only currency grant; moved off F2 by #131. |

`ApConfig.ValidateUiHotkeys` validates the progress key after the details/login/log/chat
keys, so an invalid or colliding value is migrated to F2 with a warning instead of being
double-bound (and it never steals F3/F4/F11 from the existing panels). A Debug config that
still has `MindCurrencyProbeKey = F2` is migrated to `Home` on load. A Release build has no
`[Diagnostics]` section (#122).

## Diagnostics

F1/startup prints:

```
progress=open=false chars=0/356 shared=0/101 mismatches=0 source=live|cache|none mind=5/10 copies=1 potentials=0/171 hotkey=F2
```

`chars` and `shared` are the checked/total counts of the two location sections;
`mismatches` is the number of history-only potential lines; `source` is `live` on a
connected session, `cache` for the offline snapshot and `none` before the first snapshot.
`mind=effective/raw copies=n` is the same effective mind level the Progression tab shows;
`mind=waiting copies=n` means no watcher snapshot exists yet. Building the F1 row never
reads JavaScript.

## Tests

- `tests/.../ApProgressPolicyTests.cs`: per-actor grouping and statuses,
  seed-derived totals (255 actor + 101 shared = 356), retired keys absent, an actor
  without zone locations that keeps its potential lines in the no-slot-data fallback,
  the subset filter (#171: the n13 fixture lists 13 actors, excludes the four unowned
  DLC actors and counts only included Potential lines), the full 17-actor case,
  mismatch semantics (received/history/history-only/received-not-taken), unknown-key
  handling, checked-wins-over-pending, goal dedupe, the no-slot-data model, the cache’s
  identity keying, and the live→offline rebase (`WithLive`) that keeps the cached
  snapshot’s data but stops claiming "live" after a disconnect.
  #177 adds the `(raw, copies, effective)` matrix, the no-snapshot unavailable state, the
  copy cap and a case proving the value is independent of the checked Mind-level count.
  #178/#186 add the four-tab order/cycle/name test and a UI-string existence guard for every
  Progression row key.
- `DiagnosticsReleaseGuardTests.ProgressHotkeyIsProductionOnlyAndDebugProbeLeftF2`:
  the binding defaults and the single production registrar.
- `node --check js/bbee_potential.js` and a Node mock harness for `potential.history`
  (player path, DB fallback, missing save, missing table, no gate mutation).
- `dotnet build` Debug/Release 0 warnings / 0 errors; `dotnet test` passes.

## Known limits

- The screen is read-only: it sends no check, creates no hint, writes no save and does
  not mutate the game.
- The offline snapshot is the last live read. A check queued while disconnected appears
  as pending only in the live model after the reconnect; the cache is not rewritten
  offline.
- The potential history is the save’s “ever obtained” list, not ownership. Only the
  history-without-item direction is flagged; a line received but not yet taken is the
  normal state.
- In-game visual acceptance (font sizes, row clipping on ultrawide resolutions) is
  still an owner check; the pure model and the modal wiring are unit/build validated.
