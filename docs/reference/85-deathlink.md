# DeathLink (issue #85)

> Issue: [#85](https://github.com/Magelon-png/BBEeArchipelagoMod/issues/85).
> Discovery: [`../discovery/12-deathlink.md`](../discovery/12-deathlink.md) §1–§6, §10.
> Dependencies: #70 (JS runtime), #72 (client facade), #88 (native toast).

V1 DeathLink sends one link when the player **really dies** in an individual Breed run,
applies an incoming link through the game's own forced-death paths, and never echoes a
link-caused death. It never sends from `Quit(LoseQuit)`, never forwards a received link and
never queues a link across a disconnect.

## Files

| File | Responsibility |
|---|---|
| `DeathLink/ApDeathLinkPolicy.cs` | Pure gate, own-source filter, per-run key, session-generation rule, incoming decision and the outgoing cause sentence. Unit-tested. |
| `DeathLink/ApDeathLinkBridge.cs` | C# wrapper for `deathlink.arm` / `deathlink.apply` / `deathlink.ack` / `deathlink.state`; parses the snapshot and the local outbox. |
| `DeathLink/ApDeathLinkWatcher.cs` | 1 Hz scheduler and the only sender. Sends the local death event once, forwards an incoming link once. |
| `js/bbee_deathlink.js` | Wraps `BattleBreed.prototype.NotifyPlayerDie` (send) and implements the battle-state apply matrix (receive) plus the suppress marker. |

## Send path

`BattleBreed.prototype.NotifyPlayerDie(dead, killer)` is the only send hook. It is called by
the C# death pipeline **after** a reborn has been consumed, so a revive never sends. The
wrapper filters `dead == this.Battle.PlayerSelf` and emits one `DeathLink` event per run
with `runSeq`, `actorId`, `dungeonId`, `phaseIndex`, `modeId`, `killer`,
`dungeonFinished` and the armed session generation.

`ApDeathLinkWatcher` then:

1. requires AP mode, a connected session and `slot_data.death_link == true`;
2. requires the armed generation to equal the current session generation;
3. refuses a finished run (`run.dungeon.finished`) or an invalid run id;
4. dedupes on `deathlink:run:<runSeq>`;
5. calls `IApClient.SendDeathLink(cause)` exactly once and acknowledges the JS entry.

`Quit(LoseQuit)` is never a send signal: the API-error give-up and the internal forced-loss
path share it with a real death (discovery 12 §1.3). Pause **Abort** / **Return to title**
do not call `NotifyPlayerDie`, so they cannot send.

The outgoing cause is a full sentence, for example
`Alice died in a Mind Training session at depth 3 on Advanced`. Difficulty uses the player-facing names
**Normal / Advanced / Extreme** (internal `Master` / `Expert` never leak). The actor id,
dungeon id and killer are logged locally, not sent.

## Receive path

The client always sends the `DeathLink` login tag; the world's `death_link` option is
authoritative (`slot_data.death_link`). A bounce is parsed per session from the socket
`BouncePacket` (the mod's #72 facade already owns packet parsing); a new session is a new
subscription, which is the service recreation the issue asks for. A bounce is dropped when
the session is no longer connected, when the slot has the option off, or when the source is
this slot.

`ApDeathLinkPolicy.EvaluateIncoming` then requires a safe AP namespace and a connected
session. `js/bbee_deathlink.js` performs the game-state gate **at apply time**:

| State | Signal | Action |
|---|---|---|
| Lobby, prep, other modes | no `BattleBreed` or another `BattleClassName` | drop |
| No run / no dungeon | `BattleBreedRun.SilentInstance` missing, Co-op/Team | drop |
| Finished run | `run.dungeon.finished == true` | drop (the clear is secured) |
| Live fight | `BattleClassName == "BattleBreed"`, `BattleState == Run`, live self, HUD | `MannulBattleLose()` |
| Rest / shop / event, reward selection, boss show | `BattleState == End` | `BattleBreedRun.Quit(LoseQuit)` |
| Self already at HP zero | `PlayerSelf.Attr.IsHPZero` | drop |
| Intro / unknown battle state | `BattleState == NotStart` or unknown | drop |

`MannulBattleLose` is the game's own forced-loss implementation; `Quit(LoseQuit)` is the
run-end method for the states where there is no fight to lose. The pause window is recycled
first with `UIUtil.RecycleWindowByName("PDAssistant", true)`, whose `Uninit` restores
`TimeScale`; without it the 2 s `MannulBattleLose` delay can stall behind the pause.

Both kill paths bypass `NotifyPlayerDie`, so the loop is structurally impossible. The
`suppress`/`applying`/`lastIncoming` markers are set **before** the kill as defense in depth.
`suppress` is kept through the run end and cleared only when the next run starts (a new run
sequence), so a second death notification in the same run cannot escape. A rejection from
the kill promise clears the markers because the kill did not complete.

The local message is exactly `DeathLink received from {source}` from
`Data/ui_strings.json` (`toast.deathlink`). The raw AP `cause` is logged and is used only for
outgoing links; it is never displayed locally. The JS `NotifyPlayerDie` wrapper emits an
outgoing `DeathLink` event with `direction: "outgoing"`; the UI ignores that event, so a
natural local death does not show a received-link toast (the watcher still sends it).

## No queue across a disconnect

A DeathLink is ephemeral. The JS outbox exists only to recover a stranded event inside the
same live session:

* `deathlink.arm` carries the AP session generation; a generation change or a disarm
  clears the outbox and the per-run emit set;
* `deathlink.ack` removes an entry after one send **attempt**, successful or not;
* the 1 Hz `deathlink.state` drain re-sends only an unacknowledged entry whose generation
  still matches the current session;
* a local death captured while disconnected is never armed (the watcher disarms), and one
  that races the disconnect is acknowledged and dropped on the failed send.

A received link is applied in the same main-thread event drain. It is never stored for a
later run: a link that arrives in the lobby, in another mode or after the run is finished is
dropped.

## Diagnostics

F1/startup prints `deathlink=…`:

* `armed`, `patched`, `parts` (`notifyPlayerDie`), `generation`;
* `suppress`, `applying`, `suppressRun`, the last incoming `source/kind`;
* live run `run/actor/dungeon/idx/mode/finished/state/class`;
* `deaths`, `suppressed`, `incomingCount`, `applied`, `lastKind`, `lastReason`, `outbox`;
* `sent`, `received`, `applied`, `dropped`, `armedGen`, `errors`, `lastAction`, `lastError`.

A sent link logs
`sent DeathLink source='…' cause='…' actor=… dungeon=… phase=… mode=… killer=… run=…`.
A received link logs the applied kind or the drop reason. A malformed event is rate-limited.

## Acceptance checklist

- A natural final death in a fight sends exactly one link; a reborn/HP-zero-with-reborn
  does not (the game only calls `NotifyPlayerDie` after reborns are spent).
- A local death caused by an incoming link sends no echo (kill paths bypass the hook plus
  the suppress marker).
- An incoming link in a live fight calls `MannulBattleLose`; in a rest/shop/event room,
  reward selection or boss show it calls `Quit(LoseQuit)`.
- `run.dungeon.finished == true` drops the link instead of turning the clear into a loss.
- Pause Abort / Return to title never send.
- `slot_data.death_link == false` receives and sends nothing; the client also drops an
  own-source bounce.
- A link received while disconnected is not applied on reconnect and a local death from the
  old generation is not sent.
- The in-game text is exactly `DeathLink received from {source}`.

## Verification

- `dotnet test`: **289 passed** (10 new policy cases plus the existing 279).
- Debug build: 0 warnings / 0 errors.
- `node --check js/bbee_deathlink.js`: OK (node:22 in Docker).
- Node mock harness: disarmed inert, one send per run, repeated notification dedupe, ack,
  fight `MannulBattleLose`, non-fight `Quit(LoseQuit)`, pause recycle, suppress/no-echo,
  second-link drop, next-run suppression clear, finished-run drop, no-run drop, disabled
  drop, generation-change outbox clear, Co-op class exclusion.
- Reborn test aid (**Debug builds only**, #122): `Diagnostics/RebornProbe` (default off)
  on `Diagnostics/RebornProbeKey` (default `F5`) adds one `ExtraRebornCount` to the
  current individual Breed player; see [`god-mode.md`](god-mode.md) §12. Neither the entry
  nor the probe exists in a Release build.
- Second-slot bounce: `tools/apworld/send_deathlink.py` connects to a running room as
  `BBEEDeath`, announces the `DeathLink` tag and sends one real `Bounce`; it does not need a
  second game client. Run it inside the server image:
  `docker run --rm --network host -v "$PWD:/repo:ro" --entrypoint python bbee-ap-server:0.6.8 /repo/tools/apworld/send_deathlink.py --ap-path /ap --address ws://127.0.0.1:38283 --slot-name BBEEDeath`.
- In-game/real-server pass (2026-11-28, room `24249469815865304824`):
  natural death sent once (`sent DeathLink … run=1/2`) and the own bounce was ignored;
  F5 logged `extra=0->1 max=0->0 remain=0->1`, the reborn death did not send and the next
  death did; an incoming `BBEEDeath` bounce applied `kind=fight` in a fight and
  `kind=non-fight` in a non-fight state; a lobby link dropped `not-breed-battle`. The
  captured last-launch log does not contain the boss-boundary/Abort/disconnect cases; those
  were owner-validated separately.
- UI follow-up: a local outgoing `DeathLink` event (`direction=outgoing`) is ignored by the
  UI toast so a natural death no longer shows `DeathLink received from notifyPlayerDie`.
  Validated 2026-11-28: the natural death still sent once (`source=poll`) and no false toast
  appeared.
