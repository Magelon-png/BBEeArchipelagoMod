# Run clear and victory (issue #83)

> Issue: [#83](https://github.com/Magelon-png/BBEeArchipelagoMod/issues/83).
> Discovery: [`../discovery/09-run-completion.md`](../discovery/09-run-completion.md)
> §1–§4, §8 and [`../discovery/10-victory-condition.md`](../discovery/10-victory-condition.md)
> §2–§4, §8.
> Dependencies: #70 (JS runtime), #72 (client/goal/status), #74 (save ledger), #73
> (`slot_data` location ids), #81/#82 (ordering).

A clear is a **winning individual Mind Training session whose final phase is resolved**.
It queues one `bbee_<actorId>_clear` location. The AP clear location also requires
**four `Progressive Zone Access` copies** (#140 owner decision), even though a Normal run
can finish zone 4 with three copies in-game; the mod still sends the check when the run
is won, and `ApClearPolicy.GoalReached`/`ShouldSendGoal` wait for the fourth copy before
sending the goal. After the seed's victory condition is met in the same seed+slot, the
mod sends exactly one Archipelago `ClientGoal` status update. The default condition is
**three distinct characters**; since 3.1.0 the seed can select `specific_character` or
`total_clears` and require a minimum run difficulty/Entropy (#149, see
[`149-victory-conditions.md`](149-victory-conditions.md)). Deaths, manual quits,
timeouts, the results screen, Co-op/Team and the #78 forced zone loss never produce a
clear or a goal.

## Files

| File | Responsibility |
|---|---|
| `Clear/ApClearCatalog.cs` | Frozen V1 clear contract: the 17 actors, `bbee_<actorId>_clear` and the goal count (3). Also advertises the 17 keys to #73 drift. |
| `Clear/ApClearPolicy.cs` | Pure winning-quit/resolved-run rule, goal threshold, goal-send gate and arm signature. Unit-tested. |
| `Clear/ApClearBridge.cs` | C# wrapper for `clear.arm` / `clear.state`; parses the live run facts and the JS completion outbox. |
| `Clear/ApVictoryReporter.cs` | `IVictoryReporter`; the production implementation wraps `IApClient.SendGoalAchieved()` (which wraps `ArchipelagoSession.SetGoalAchieved()`). |
| `Clear/ApClearWatcher.cs` | 1 Hz scheduler and the only clear-location/goal sender. Handles the `Clear` event on the main-thread drain. |
| `js/bbee_clear.js` | Wraps `BattleBreedRun.Quit`, emits one `Clear` event per run, and polls a restored finished final phase. |

## Clear detection

`js/bbee_clear.js` installs one idempotent wrapper:

```js
BattleBreedRun.Quit = function (mode) {
    // emit before the vanilla call
    return original.apply(this, arguments);
};
```

An event is emitted only when **all** of these hold:

1. the module is armed (`clear.arm` from C#);
2. `BattleBreedRun.SilentInstance` exists and `BattleJs.Instance.BattleClassName` is
   `"BattleBreed"` (individual only, Co-op/Team excluded);
3. `mode` is `WinQuit` (1) or `Phase6FinalQuit` (3) on the quit edge, or the run is a
   restored final phase (adoption);
4. the run is resolved: `dungeon.finished == true`, **or**
   `currentPhase >= maxPhase && curPhaseInfo.finished`. The second branch is required
   because the client's `dungeon.finished` can still be `false` at the `Quit` edge
   (discovery 09 §7.4);
5. the actor id is one of the 17 catalog actors;
6. the same run has not already emitted (a per-run marker).

`LoseQuit`, `MenuQuit`, a timeout that does not finish the final phase, the results screen
and the #78 forced loss therefore never emit. `Quit` is observed **before** the vanilla
call, so the event precedes the result screen and `BreedDungeonBalance`.

## Poll adoption and the `Quit` race

The 1 Hz `clear.state` call runs the same resolved-run check against
`BattleBreedRun.SilentInstance`. It emits an `adopted: true` completion for **any** resolved
final phase it sees, not only a restored run: a live finish that resolves the last phase is
normally observed by the 1 Hz poll before the player leaves the result screen and the game
calls `BattleBreedRun.Quit(WinQuit)`. The per-run marker then suppresses the later `Quit`
event.

The poll emits `adopted: true` for a poll completion (the winning `Quit` mode is absent)
and `restored: true` only when the run was already resolved at its first observation this
session. A run first observed mid-run is live, so a final-phase poll completion still counts
even when it is a same-character repeat.

C# therefore uses `restored` (not `adopted`) for the replay rule:

- the clear location is only queued when the server does not already have it;
- the completion is deduped per run in memory (the stable run id, else the JS run-object
  `runSeq`, else the saved cleared-actor set), so the poll snapshot and the drained event
  cannot record it twice;
- `total_clears` counts a live completion and a restored first clear; a restored run of an
  already-recorded actor is a replay and does not count;
- a pre-3.2.3 ledger whose adopted first clear was never counted is repaired once:
  `qualifiedClears` is raised to the declared distinct qualified-actor count (a lower bound);
- `distinct_characters`/`specific_character` use the qualified actor set and are unaffected.

## Clear location and AP state

`ApClearWatcher`:

1. re-validates the event with `ApClearPolicy.IsClear` (the JS filter is not trusted);
2. maps the key through `slot_data.location_ids`;
3. queues `CheckLocation` **before** adding the actor to the ledger (ordering);
4. records the actor in the save ledger (`clearedActors`), which commits on the normal
   applier `ManualSave` boundary;
5. merges clear locations the server already has into the ledger on connect, so a crash
   between the check send and the ledger save cannot lose the character from the goal count.

A clear observed while disconnected is still recorded in the ledger; its location is sent
on the next connected poll. The **goal** is never queued across a disconnect.

## Victory

The goal is the selected victory condition (#149). The default is three distinct actors
in `clearedActors`; `specific_character` needs the named actor's qualified clear and
`total_clears` needs `goal_clear_count` qualified clears. Only characters whose clear key
is declared by the seed (`slot_data.location_ids`) count: an excluded DLC actor cannot be
played (the character firewall) and has no clear location, so it must not advance the
world's completion rule.

1. the clear location is queued first;
2. the actor is added to the ledger and the clear is queued for the goal filter;
3. on the **next 1 Hz poll**, the pending clears are judged against the seed's minimum
   difficulty/Entropy; only a qualified clear advances the goal progress;
4. when the client is connected and the save is safe, `ApClearPolicy.ShouldSendGoal`
   allows one `SendGoalAchieved()`;
5. `victorySent` is persisted in the ledger and `IVictoryReporter.ReportGoal()` is called
   once.

Guards:

| Guard | Effect |
|---|---|
| `qualifiedActors`/`qualifiedClears` | a below-filter clear does not advance the goal; a repeated character only counts once for `distinct_characters` |
| `lastGoalRun` + adopted replay rule | a run with a stable id is counted once; without one, the first clear of an actor counts and a replay does not |
| ledger `victorySent` | a fourth clear, a reload or a reconnect does not send a second goal |
| server `ClientGoal` | on connect `DataStorage.GetClientStatusAsync(slot, team)` is read; a `ClientGoal` result marks `victorySent` without a resend |
| connected + safe gate | no goal while disconnected, no goal from the socket callback, no goal from the game's `Quit` path |
| location first | the clear check is in the sender queue before the `StatusUpdate` packet |

The goal emits the existing `Victory` UI event (`dialog.victory`,
`Victory! You cleared the seed with {count} characters.`). The UI is only an
acknowledgement; a UI failure cannot prevent the status update.

## Diagnostics (F1)

`clear=…` reports armed/patched parts, live run facts
(`actor/dungeon/phase/max/mode/heat/heatSrc/runId/runSeq/restored/finished/dungeonFinished/class`),
`emitted/completed`,
`qualified=<distinct>/<clears>`, the selected goal
(`goal=<condition>:<progress>/<required>`), `min=<tier> minHeat=<n>`,
`copies=N/4`, `victory=no|pending|sent` and the last clear's filter decision
(`lastClear=actor=… mode=… heat=… qualified=… replay=…`). Every queued clear logs
`goal clear actor=… mode=… heat=… qualified=…`. The goal logs
`sent goal achieved after <condition> <progress>/<required>`.

## In-game acceptance pass

Use a clean room with the release DLL + the full `js/` folder (including `bbee_clear.js`)
in `BepInEx/plugins/BbEeArchipelagoMod/`, then restart the game.

1. **Three distinct clears.** Clear a Normal run with three different characters. Each
   clear logs one `clear check queued`; the third also logs `goal pending` and then
   `sent goal achieved`. The server console shows the clears first and exactly one
   `ClientGoal` (`Victory`).
2. **Fourth clear.** A fourth character clear queues its own clear location and logs no
   second goal. F1 stays `victory=sent`. If the room's goal release already marks the
   remaining locations checked, the correct result is `already recorded` with no new
   check; the new-location half then needs a room where the fourth clear location is still
   unchecked.
3. **Duplicate/reconnect.** Repeat a character that already cleared; no location and no
   goal. Reload the game; F1 shows `cleared` unchanged and `victory=sent`, and the server
   receives nothing new.
4. **Non-clears.** A death (`LoseQuit`), a pause-menu quit (`MenuQuit`), a timeout and the
   #78 forced zone loss produce no clear and no goal.
5. **Final-phase restore adoption.** After the final room is rewarded, close the game
   abruptly (do not use give-up), relaunch and load the run. The first `clear.state` poll
   adopts the actor once; F1/server show exactly one clear and no duplicate goal.
6. **Co-op/Team.** Start a Co-op/Team run; no clear and no goal.
7. **Boss independence.** A Normal clear without Susanoo still counts; the clear does not
   require any #82 boss check.
8. **Win screen.** Confirm `BattleUIFinish.ShowWin` has no unhandled
   `RedPointData.UpdateConscious … reading 'state'` rejection (the #79 delegation).

**Result (2026-11-29):** Test 1 passed in seed `24249469815865304824`, slot 2. The save
already had two clears (`103501` Mai Natsume, `103701` ICEY); the restored final phase of
`101801` Platinum the Trinity was adopted (`source=poll:poll`), then the log showed
`cleared 3/3 [101801,103501,103701]` and exactly one `sent goal achieved`. The ledger
committed `clears=3 victorySent=True`, and later item saves (cursor 235/348) kept the flag
and logged no second goal. The `native dialog 'victory' closed without a result` warning is
the normal close path, not a goal failure.

**Fourth-clear result (Es `103401`):** no second goal was sent. In this test setup the
goal completion releases/checks the remaining locations, so all 16 entitled clear
locations were already on the server; Es was a restored-final-phase adoption
(`adopted from the AP server checked set location=6301014`) and the log correctly records
`already recorded`. A post-goal clear therefore cannot be a new location under that
behaviour. This is a test-environment limitation, not a watcher defect: the
distinct-fourth-clear policy is covered by `ApClearPolicyTests` and the JS harness; in-game
evidence needs a server/tool that does not mark all remaining locations checked on goal.
Naoto `103101` is not entitled in that 3-DLC room (the DLC is not owned), so it is not a
candidate.

**Non-clear endings (2026-11-29):** a death with actor `102801` (phase 1, killer `350501`)
sent only a DeathLink (the room has `death_link: true`) and no `[AP:Clear]` line; a
pause-menu quit returned to the lobby through `PDAssistant`/`DialogBox` with no
`[AP:Clear]` line. The ledger stayed `clears=16 victorySent=True` through both. In a
saturated room the evidence is the absence of `clear actor=…` (logged even for an
already-recorded actor); a fresh room would additionally prove no location is queued.

**#78 forced-loss result (2026-11-29):** the required no-clear/no-DeathLink/no-goal
behavior passed. Removing Zone 2 with the repair probe
(`before=[2,3,4,5,6] after=[3,4,5,6]`) and finishing Zone 1 produced the native
`Zone 2 locked - find Zone 2 Access` toast and returned to the lobby. There was no
`[AP:Clear]`, no `[AP:DeathLink] sent` and no new goal; the ledger stayed
`clears=16 victorySent=True zones=4`. The JS `[Zones]` warn line did not reach
`LogOutput.log` in this run, so `lastSource` is not in the log; F1 `zones=…` carries
`forced=1 lastZone=2 lastFrom=1 lastSource=finishPhase|enterPhase`. An unrelated game-side
`unhandledRejection` (`Cannot read properties of null (reading 'BuffMgr')`) appears during
the forced-loss transition and does not affect the clear/goal.

**Time-out result (2026-11-29):** the phase timeout drained HP toward 2% and produced no
`[AP:Clear]` line or goal. The later DeathLink send was a separate death path. A timeout
does not resolve a phase, so it cannot emit a clear.

## Diagnostics-only clear probe

`Diagnostics/ClearProbe` adds one completed clear to the save ledger so the
disconnected-goal test does not require three full runs. It is disabled by default,
must never be enabled in normal play, and exists only in **Debug** builds (#122).

```ini
; Debug builds only; a Release build has no [Diagnostics] section.
[Diagnostics]
ClearProbe = true
ClearProbeKey = Insert
ClearProbeActor = 0
```

- One hotkey press calls `ApItemApplier.RecordClearActor`; the normal `ApClearWatcher` is
  still the only sender.
- While connected, the next watcher poll queues that actor's clear location. The goal is
  still only evaluated after three distinct clears.
- While disconnected, the actor is only recorded in the ledger. No clear location and no
  goal are sent; on reconnect the watcher queues the location and evaluates the goal.
- `ClearProbeActor = 0` picks the first catalog actor without a clear. When connected, an
  actor whose clear key is not declared by `slot_data` is refused; set
  `ClearProbeActor` to an entitled id when testing a disconnected third clear.

Disconnected-goal recipe: press the probe twice while connected (2/3), disconnect, press
it once (3/3, no goal), reconnect. Expect exactly one goal on the first connected poll,
with the third clear location queued first.

**Disconnected-goal result (2026-11-29, room `76353725874627961854`):** passed. The probe
added two clears while connected (`clear check queued actor=100101/100201`, `cleared 2/3`,
no goal); the client was manually disconnected; the third probe reported
`connected=False` with no location/goal; manual reconnect queued `actor=100301
location=6301003 source=state`, then `cleared 3/3`, `goal pending`, exactly one
`sent goal achieved`, and `victorySent=True`. Later stream items did not resend the goal.

### Deferred R1/R2 restore tests (from #81/#78)

These two tests share the run-clear/restore flow and must not be confused with a clear or
a victory:

- **R1 — #81 zone completion adoption on restore.** With Zone 2 Access, clear zone 1 and
  stop at the next-phase room select; close the game abruptly (not give-up); relaunch,
  connect and continue the run. Expect `zone 1 completed … source poll` and at most one
  zone-1 check. A second reload sends nothing new.
- **R2 — #78 zone-access restore gate.** With Zone 2 Access, clear one room in zone 2 and
  close abruptly. Remove Zone 2 with `Diagnostics/ZoneRepairProbe` (F7,
  `ZoneRepairZone = 2`), confirm F1 `zones=[5]` and `dirty=False`, then relaunch and load
  the run. Expect the native “Zone 2 locked - find Zone 2 Access” message, a forced loss
  with `lastSource=stageInit`, and **no** clear and **no** victory.

Both are diagnostics-only; turn the repair probe off after R2.

**Status (2026-11-29):** R2 was owner-validated earlier; the available log only contains
the live Zone 1→2 forced loss, so its `lastSource=stageInit` evidence is not in this log.
R1 is also owner-validated: the log shows the restored run entering `SceneFight` with Zone
2 unlocked and no forced loss, but the Zone 1 check was already on the server so there is
no `zone check queued` line, and the JS `zone 1 completed` line did not reach
`LogOutput.log`. A fresh room with an unchecked Zone 1 would give the explicit line.

## Out of scope

The world's goal rule (#52/#54) is the base condition; the configurable victory
conditions and the qualified-clear filters are #149. The UI dialog styling is #88.
