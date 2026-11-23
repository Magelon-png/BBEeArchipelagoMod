# Discovery 10 — Implement the Archipelago victory condition

> Issue: [Magelon-png/BBEeArchipelagoMod#10](https://github.com/Magelon-png/BBEeArchipelagoMod/issues/10)
>
> Goal: signal Archipelago victory once the V1 goal is met — **a run clear with 3 different
> characters** — exactly once, with a guard against reloads and reconnects.
>
> Status: **runtime-verified for the clear/death/manual-quit hand-off, the victory trigger,
> persistence and the reload guard**. A full run produced `RUN_CLEAR` and the tracker
> persisted `cleared=[100301]`; death and manual quit produced no clear; lowering the
> threshold to 1 produced `VICTORY_REACHED ... source=load`, and a reload then logged
> `victory already sent (load), no resend`. Three genuine character clears were not played; the
> count is the same validated threshold check. The real AP `SetGoalAchieved()` socket call still
> needs the AP client (`#22`).

## 0. Answers at a glance

| Issue question | Answer |
|---|---|
| What does the Archipelago client expose? | `Archipelago.MultiClient.Net.ArchipelagoSession.SetGoalAchieved()`. It sends `StatusUpdatePacket { Status = ArchipelagoClientState.ClientGoal }` (`status = 30`) to the server. The raw protocol equivalent is `{"cmd":"StatusUpdate","status":30}`. |
| Should victory fire immediately or later? | On the third distinct character's **successful run clear**, after the clear location has been sent. Emit on the next safe main-thread tick (or at the end of the `OnRunCleared` handler), not inside the middle of the game's `Quit`/result code. |
| Where is per-character clear state tracked? | In the mod/AP layer, keyed by the connected **seed + slot**; **not** in the game save. The save only has per-actor aggregate `finishTimes`/`finishIds[]`. The POC keeps a local JSON mirror for offline testing. |
| What happens if the player reloads after victory? | Check the AP server state first: `DataStorage.GetClientStatus(slot) == ArchipelagoClientState.ClientGoal`. If it is already `ClientGoal`, do nothing. If not, re-send only when local proof of 3 clears exists; `SetGoalAchieved` is idempotent server-side. |
| Should the in-game UI acknowledge victory? | Optional. The goal does not depend on it. Use the in-game UI issue (`#14`) or the AP message log; the POC logs only. |
| What if the AP client does not exist yet? | `#22` (basic client) is still open. The production code should depend on a small `IVictoryReporter` interface; the POC implements a logging reporter and the local 3-clear tracker. |

**Recommendation:** `OnRunCleared` → send the clear location → update the per-character set
→ if `count >= 3` and not already sent, call `session.SetGoalAchieved()` once; persist a
`victorySent` flag per seed+slot and also verify the server status on every connect.

## 1. The V1 goal

`docs/V1 milestones.md`:

```
Victory condition (Run clear with 3 characters)
```

A "character clear" is the `#9` event: a successful Breed run clear with actor `actorId`.
The goal is the **cardinality of the set of distinct actor ids** that have cleared, not the
number of clears (a character can clear repeatedly without advancing the goal).

Location and goal are separate:

| Concept | Owner | Signal |
|---|---|---|
| `bbee_<actorId>_clear` location | `#9` `OnRunCleared` | every first clear per character per seed+slot |
| Victory | `#10` goal tracker | `set(actorId).Count >= 3` |

The clear location must be sent **before** the victory check so the server sees the third
clear even if the goal packet arrives immediately afterwards.

## 2. The Archipelago client call

### 2.1 The library

The reference implementation in this workspace uses
`Archipelago.MultiClient.Net` (`Archipelago.MultiClient.Net.dll`), the same library used by
the other Archipelago mods in the workspace. The relevant API (verified by disassembling the
assembly with `ilspycmd`) is:

```csharp
// Archipelago.MultiClient.Net.ArchipelagoSession
public void SetGoalAchieved() => SetClientState(ArchipelagoClientState.ClientGoal);

public void SetClientState(ArchipelagoClientState state) {
    Socket.SendPacket(new StatusUpdatePacket { Status = state });
}

public enum ArchipelagoClientState {
    ClientUnknown = 0,
    ClientConnected = 5,
    ClientReady = 10,
    ClientPlaying = 20,
    ClientGoal = 30,
}
```

So the mod **must not** invent a custom packet. `SetGoalAchieved()` is the supported call and
it is available on the session object used for item/location traffic.

### 2.2 Timing

Recommended order inside `OnRunCleared`:

1. verify the run clear (`#9`);
2. add the character to the per-seed+slot clear set;
3. send the `bbee_<actorId>_clear` location;
4. if the set size is now `>= 3` and victory has not been sent, mark it sent and call
   `session.SetGoalAchieved()`.

Call it from the **main thread**, after the game's `Quit`/result flow has returned or on the
next `Update` tick. Do not call it synchronously in the middle of `BattleBreedRun.Quit` if the
send could block; the result screen and the server save are not required for the goal, but a
blocked game call is avoidable.

The clear location and the goal are independent of the result screen. If the player alt-F4s
after the final room, the runtime clear may be lost; the adoption rule in `#9` recovers it on
the next load if the save still has the finished final phase. The goal is then re-evaluated
from the restored clear set.

## 3. Persistence and the double-send guard

### 3.1 Where the clear set lives

| Layer | Key | Content |
|---|---|---|
| AP state | seed + slot | `set<actorId>` of characters that cleared this seed |
| AP DataStorage (optional) | seed + slot | `victory_sent` marker, if the world wants a durable marker beyond the server status |
| Local mirror (POC / offline) | config JSON | `cleared[]`, `victorySent`; used because there is no AP client yet |
| Game save | actor aggregate | **not** authoritative for the AP seed; do not use for victory |

The AP state is the source of truth. The local mirror only exists so the POC can validate the
trigger before `#22` is implemented.

### 3.2 The guards

A naive `if (clearCount >= 3) session.SetGoalAchieved();` on every clear has three bugs:

1. it can send again on every later clear;
2. it can send again after a reconnect/reload;
3. it can send before the third clear location has reached the server.

Use three layers:

```text
if (clearedActors.Add(actorId)) {
    session.Locations.CompleteLocationChecks(clearLocationId);
    if (clearedActors.Count >= 3 && !victorySent) {
        victorySent = true;                 // local + persisted per seed+slot
        session.SetGoalAchieved();          // StatusUpdate status=30
    }
}
```

| Guard | Purpose |
|---|---|
| `clearedActors` set | one clear per character; duplicate clears do not advance the count |
| `victorySent` flag | no duplicate goal packets from later clears in the same session |
| persisted seed+slot flag | no duplicate after reload |
| `DataStorage.GetClientStatus(slot) == ClientGoal` on connect | if the server already knows, never resend |
| send clear location first | the server has the third clear when the goal arrives |

`SetGoalAchieved()` is idempotent server-side (a second `StatusUpdate` with `ClientGoal` is
accepted), but the mod should still avoid spamming it and should not confuse the player with a
second victory banner.

### 3.3 Reload / reconnect

On every successful connect and whenever the session becomes ready:

1. read `session.DataStorage.GetClientStatus(session.ConnectionInfo.Slot)`;
2. if it is `ClientGoal`, set the local `victorySent` flag and stop;
3. otherwise, if the persisted clear set has 3 characters, call `SetGoalAchieved()` once and
   set the flag.

The server status is the authoritative "already won" signal; the local flag is only a
fast-path/cache. A fresh install with no local state but 3 clears in AP state should not
re-send unless the server status is not `ClientGoal`; in that case the server state is the
truth and re-sending is safe.

## 4. What victory should not do

| Anti-pattern | Why |
|---|---|
| Fire on every clear after the third | duplicate `StatusUpdate` packets and duplicate UI |
| Fire on the result screen | the result screen can be a loss; it can also be skipped |
| Use the game save's `finishTimes` as the clear set | aggregate, no AP seed, not per attempt |
| Use `m_isWin` without `dungeon.finished` | presentation flag, not authoritative |
| Send the goal before the clear location | the server may not have the third clear yet |
| Fire on a restore without checking AP state | re-send after every reload |
| Block the Unity main thread waiting for the socket | avoid a game hitch; send on the next tick |

## 5. UI acknowledgement

The goal is complete on the server even if the game shows nothing. For V1:

- log the victory (`VICTORY_REACHED` in the POC);
- optionally send a `Say` message (`session.Say("...")`) or show the in-game UI from `#14`;
- do not gate the goal on the UI; a UI failure must not prevent the `StatusUpdate`.

The POC deliberately implements only logging, so it can run before `#14`.

## 6. Evidence index

| Symbol | Source |
|---|---|
| `ArchipelagoSession.SetGoalAchieved()` | `Archipelago.MultiClient.Net.dll` (disassembled with `ilspycmd`) |
| `ArchipelagoSession.SetClientState(ArchipelagoClientState)` | same |
| `StatusUpdatePacket.Status` | `Archipelago.MultiClient.Net.Packets.StatusUpdatePacket` |
| `ArchipelagoClientState.ClientGoal = 30` | `Archipelago.MultiClient.Net.Enums.ArchipelagoClientState` |
| `DataStorage.GetClientStatus(slot)` | `Archipelago.MultiClient.Net` data-storage helper (used by the Outer Wilds mod for the same guard) |
| AP protocol `StatusUpdate` / status 30 | Archipelago server protocol |

## 7. Runtime POC

### 7.1 What the POC validates

The POC cannot connect to Archipelago yet (`#22` is open), so it validates the **local**
victory logic and the interaction with `#9`:

- `RUN_CLEAR` from the run tracker (`#9`);
- `RunTracker.OnEvent` adds the actor to `clearedActors`;
- after a threshold of distinct actors, logs
  `VICTORY_REACHED clears=... threshold=... -> would call SetGoalAchieved()`;
- persists `victory-state.json`:
  `{"cleared":[100301,...],"victorySent":true}`;
- reloads it at startup and logs whether the tracker was restored;
- a duplicate clear of an already-cleared actor logs `TRACKER duplicate-clear ... (deduped)`;
- a clear after `victorySent` logs `TRACKER victory already sent ... does not resend`.

This is exactly the production guard minus the actual socket call. The production
`IVictoryReporter` will replace the `VICTORY_REACHED` log with
`session.SetGoalAchieved()`.

### 7.2 Test procedure

Same session as `#9` (see `docs/discovery/09-run-completion.md` §7):

1. Start the game; the POC creates `BepInEx/config/BbEeRunPoc/victory-state.json` (or logs a
   fresh tracker).
2. For a full three-character test, clear three runs with three different characters. That is
   the real V1 acceptance test.
3. For a one-run plumbing test, set `[Poc] VictoryThreshold = 1` in
   `BepInEx/config/BbEeRunPoc.cfg` before the run. The first clear then logs
   `VICTORY_REACHED ... threshold=1`; this proves the trigger and persistence, not the count.
   Alternatively, with the existing `cleared=[100301]` state, set `VictoryThreshold = 1` and
   restart: the tracker re-evaluates on load and logs
   `VICTORY_REACHED ... source=load`, without another run.
4. Restart the game after the first clear and confirm the tracker reloads and does not resend
   (`TRACKER victory already sent ...`).
5. Send `BepInEx/config/BbEeRunPoc/poc.log` and `victory-state.json` with the other logs.

### 7.3 Acceptance checks

- Three distinct characters cleared → exactly one `VICTORY_REACHED`, `victorySent=true`.
- Fourth clear → no second `VICTORY_REACHED`.
- Duplicate clear of an already-counted character → `TRACKER duplicate-clear`, count unchanged.
- Reload after victory → `victory already sent`, no resend.
- Death/quit → no `RUN_CLEAR`, no victory progress.
- With threshold 1 → one `VICTORY_REACHED`; this is only a plumbing test.

### 7.4 Session 1 (partial): the tracker and clear hand-off are confirmed

The first full run with Noel Vermillion (`actor=100301`; see
[`docs/data/actor_names.txt`](../data/actor_names.txt)) produced:

```text
RUN_CLEAR|actor=100301|...|win=1
TRACKER new-clear actor=100301 total=1/3 clears=100301
```

`victory-state.json` then contained `{"cleared":[100301],"victorySent":false}`. No
`VICTORY_REACHED` was expected because the threshold is 3. This confirms the `#9` →
`#10` hand-off and the persistence format, but not the 3-clear trigger or the reload guard.

### 7.5 Session 2: non-clear endings do not advance the goal

The death run (`LoseQuit`, `dead=1`, `finished=0`) and the pause-menu quit (`manualQuit=1`)
produced no `RUN_CLEAR`; `victory-state.json` remained
`{"cleared":[100301],"victorySent":false}`. This confirms the `#9` → `#10` gate: only the
successful clear path can add a character.

### 7.6 Session 3: the victory trigger and reload guard are confirmed

With the existing `cleared=[100301]` state, `VictoryThreshold` was set to `1` and the game was
restarted:

```text
tracker: loaded clears=100301 victorySent=False
VICTORY_REACHED clears=100301 threshold=1 source=load -> would call SetGoalAchieved()
```

`victory-state.json` then became `{"cleared":[100301],"victorySent":true}`. On the next two
launches the tracker logged:

```text
tracker: loaded clears=100301 victorySent=True
TRACKER victory already sent (load), no resend
```

That validates the trigger, the persisted `victorySent` flag, the duplicate guard and the
reload guard. The same session also confirmed the **F8** fix (`GODMODE toggled ON/OFF (F8)`).

What this does **not** validate is the real 3-distinct-character count with three genuine
clears, or the actual `ArchipelagoSession.SetGoalAchieved()` socket call. The threshold was
lowered to 1 for the plumbing test and restored to 3 afterwards.

### 7.7 Not verified yet

Three real character clears, the real AP `SetGoalAchieved()` call and the server-side
`DataStorage.GetClientStatus(slot)` check are pending `#22`/a live AP session.

## 8. Implementation checklist

1. Add `IVictoryReporter` with `ReportGoal()`; production implementation wraps
   `ArchipelagoSession.SetGoalAchieved()`.
2. Track `clearedActors` per seed+slot in AP state (and in a local cache for offline/POC).
3. On `OnRunCleared` (`#9`): send the clear location first, then add the actor, then check the
   threshold.
4. Send `SetGoalAchieved()` only when `clearedActors.Count >= 3` and `victorySent == false`.
5. On connect/reconnect: read `DataStorage.GetClientStatus(slot)`; if `ClientGoal`, mark sent
   and do not resend.
6. Persist the flag per seed+slot; a new seed/slot starts empty.
7. Keep the victory send off the critical game path (next main-thread tick is fine).
8. Optional: send a `Say`/UI acknowledgement from `#14`; never block the goal on it.
9. Test with 3 distinct clears, a fourth clear, a duplicate, a death, a manual quit and a
   reload after victory.
