# Zone access gate (issue #78)

> Issue: [#78](https://github.com/Magelon-png/BBEeArchipelagoMod/issues/78).
> Discoveries: [`../discovery/23-archipelago-items.md`](../discovery/23-archipelago-items.md)
> §3.3; [`../discovery/24-archipelago-locations.md`](../discovery/24-archipelago-locations.md)
> §3.4, §12.4; [`../discovery/07-zone-completion.md`](../discovery/07-zone-completion.md) §3.
> Dependencies: #74 (ledger), #81 (finished-zone check), #70 (runtime), #87 (modes).
> Coordinates with #83 (clear/victory) and #85 (DeathLink).

Zone 1 is always free. Entering zone `n` (2..6) requires **`n − 1` copies of the shared
Progressive Zone Access item** in the save ledger (#140). The item does not teleport or
mutate a run: the gate is evaluated at the phase transition and at a restored room entry.
A missing copy ends the run with a loss after the finished zone's check is queued; the
locked phase is never entered and no clear is granted.

## Files

| File | Responsibility |
|---|---|
| `Zones/ApZonePolicy.cs` | Pure decision table (`Allow` / `Clear` / `Locked`), zone 1 free, restore rule, canonical set and arm signature. |
| `Zones/ApZoneAccessItemHandler.cs` | `ProgressiveZoneAccess` family handler: validates the 0..5 copy count and lets #74 advance the ledger. No game mutation, no save write. |
| `Zones/ApZonesWatcher.cs` | Pushes the derived zone set (`zones.arm`), reads the gate diagnostics and sends #81 checks. |
| `js/bbee_zones.js` | The gate itself: three patches (`FinishPhase`, `RequestEnterNextPhase`, `breedStageInit`). |
| `Items/ApItemApplier.cs` | `ZoneAccess` accessor (derived from the copy count) and the diagnostics-only copy-count reduction used by the restore probe. |
| `Zones/ApZoneRepairProbe.cs` | Debug-only probe (#122) to remove a zone from the live ledger for the restore test. Default off. |
| `UI/ApUiEvents.cs` | `Zone` event → native zone-locked toast from `ui_strings.json`. |

The #74 ledger owns the copy count (0..5) and derives zones 2..count+1; `zones.arm`
receives that derived set, so the JavaScript gate needs no change beyond the comment. A
copy beyond five is a ledger no-op and still advances the cursor. A zone is never adopted
from the save's `currentPhase`: only the live AP item set counts.

## Decision table

| Situation | Decision |
|---|---|
| `currentPhase >= maxPhase` (run's final phase) | **Clear**: vanilla `WinQuit` / `Phase6FinalQuit`. Normal ends at zone 4 without the fourth copy; Master ends at zone 5 without the fifth copy. |
| `currentPhase < maxPhase` and `copy count >= currentPhase` | **Allow**: vanilla virtual stage / next phase. |
| `currentPhase < maxPhase` and the next zone's copy is missing | **Locked**: finished-zone check first, native message, `Quit(LoseQuit)`. |
| Restored room in zone `>= 2` whose copy is missing | **Locked** at the next `breedStageInit`. |
| Unknown run/dungeon/`maxPhase` | **Allow**: never force a loss without facts. |
| Zone 1 | Always free. |

Two copies cannot reach zone 4: the count is contiguous, so the run still ends at the
first missing zone.

## Seams and ordering

1. `BattleBreedRun.FinishPhase` (static, async): the phase is finished and the next virtual
   stage has not been created. If the next zone is locked, the module emits the finished
   zone's completion first, sends the forced-loss `Zone` event, awaits
   `BattleBreedRun.Quit(LoseQuit)` and returns without the vanilla path.
2. `BattleBreedRunUtil.RequestEnterNextPhase` (async): the actual server transition. Same
   check before the server call; a locked gate returns `true` (callers treat a truthy result
   as "quit/error") and skips the original. This also covers a restore at a phase boundary.
3. `BattleBreed.prototype.breedStageInit` (restore gate): a room is starting. If
   `currentPhase >= 2` and its own item is missing, force the same loss. The vanilla init
   runs first, so the battle/result path exists; the room never grants checks or loot.

The #81 completion emit is called **before** every forced loss in the first two seams (and
as a backstop in the third), so the finished zone's check is queued independently of the
loss. The C# `Zone` completion is drained and sent before the UI consumes the forced-loss
event.

One forced loss per run: the module tags the run object and remembers its sequence, so
overlapping seams cannot quit twice. A new run gets a new sequence.

## What does not happen

- no `dungeon.finished`, no victory, no `SetGoalAchieved`;
- no DeathLink signal: the gate calls the vanilla `Quit(LoseQuit)` only. #85 must ignore a
  loss whose `zones.state().lastForcedSource` is set (the event JSON also carries
  `outcome:"forced-loss"`);
- no duplicate finished-zone check: the loss path never emits a new `(actor, phase)` beyond
  the deduped completion;
- no save write: the ledger is the only persistent state.

## Player-facing message

The forced-loss event is `{"outcome":"forced-loss","zone":2,"from":1,...}`. `UI/ApUiEvents`
calls `ShowZoneLocked(zone)`, which logs and toasts the `toast.zone_locked` string from
`Data/ui_strings.json` ("Zone {zone} locked - earn more Progressive Zone Access"). The JS
module does not hard-code player-facing text.

## Diagnostics

F1 `zones=…` shows `zones=[…]`, the live run facts, `forced`, `lastZone`, `lastFrom`,
`lastSource`, `pending` and the observer counters. A forced loss logs
`forced loss: zone N locked (from M, source …)`.

The Debug-only `Diagnostics/ZoneRepairProbe` (default off, key `F7`; do not enable
together with `ClobberProbe`, which also defaults to F7; absent from Release, #122)
lowers the live copy count so the chosen zone is locked and lets the next applier tick
commit it. Set `Diagnostics/ZoneRepairZone` to choose the zone; `0` lowers the count by
one. It exists so a run can be restored in a zone whose copy is gone.

## Acceptance checklist

- Fresh run (zone 1) starts with 0 copies.
- Finish zone 1 without the first copy → zone-1 check queued, forced loss at the
  transition, no zone-2 room, no clear.
- Receive the first copy → the next run enters zone 2 normally; repeat for copies 2..5.
- A Normal run finishes zone 4 with three copies; the AP *clear check* additionally
  needs the fourth copy (#140), so the goal waits for it while the run itself still ends
  normally at zone 4.
- Restore a run in zone 3 with fewer than two copies → forced loss at the next stage init;
  the save does not grant the zone.
- A locked transition never triggers DeathLink or victory.
- No duplicate zone check from the forced-loss path.
- A run with three copies reaches a Normal clear normally.

## Verification

- `dotnet test`: **220 passed, 0 failed** (catalog, policy matrix, handler).
- Debug/Release: 0 warnings / 0 errors.
- `node --check js/bbee_zones.js`: OK.
- Node mock harness: locked zone 1→2 (completion first, one `LoseQuit`, vanilla skipped),
  unlocked transition, Normal/Master final-phase clear, Master/Expert missing items,
  restore in a locked/unlocked zone, `RequestEnterNextPhase` return value, same-run dedupe,
  disarmed path and Co-op/Team exclusion.
- In-game pass: see `STATUS.md` (God mode enabled, zone items sent from the server
  console).
