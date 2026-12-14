# Discovery 49 — Co-op / online Team parity: scope, gaps and attribution

> Status: **design/discovery only** — no production code, no catalog or `slot_data`
> change. This document is the plan for a follow-up PR series; it is not an
> implementation.
>
> Related: [`02-breed-mode-detection.md`](02-breed-mode-detection.md) §7.1 (Co-op
> runtime) and §7.2 (Team static-only), #16/#48; [`43-reborn-life.md`](43-reborn-life.md);
> [`44-tactic-rarity.md`](44-tactic-rarity.md);
> [`../reference/76-potential-gating.md`](../reference/76-potential-gating.md);
> [`../reference/79-traps.md`](../reference/79-traps.md);
> [`../reference/82-boss-location-watcher.md`](../reference/82-boss-location-watcher.md);
> [`../reference/83-run-clear-victory.md`](../reference/83-run-clear-victory.md);
> [`../reference/85-deathlink.md`](../reference/85-deathlink.md);
> [`../reference/91-v1-acceptance.md`](../reference/91-v1-acceptance.md).

## 0. Summary

"Full parity" means every AP feature works in **Co-op Breed** and **online Team
Breed**, not only in individual Mind Training sessions:

- checks: zones, zone bosses, shared bosses, clear;
- goal: the selected victory condition;
- client effects: traps, fillers, Escape death (internal `Reborn`), Tactic Rarity, potentials;
- DeathLink and the zone-access gate.

**Already working:** login/ledger/item stream, difficulty/heat, character firewall,
non-DLC colours, F2/F3/F4, and — since the co-op potentials change — `potential_handling`
for both FesActors. A Team run with Rachel and Noel granted all 12 Rachel lines, left
Noel (no received lines in that slot) untouched and completed normally.

**Gated today:** every check, the goal, DeathLink, traps, fillers, Escape death (internal `Reborn`), Tactic
Rarity and the zone-access gate. The common cause is the same pair of gates:

```js
BattleBreedRun.SilentInstance != null && BattleClassName === "BattleBreed"
```

Co-op and Team use their own run classes and battle dispatch keys (Discovery 02 §7.1/
§7.2), so those gates are false.

The hard problem is **not** the gate. The run is **shared**, while the AP slot and the
item ledger are **per player**. Parity is therefore mostly an *attribution* design:
which events belong to the local player's slot, and which shared effects are safe.

## 1. Current state by feature

| Feature | Gate today | Co-op / Team today | Notes |
|---|---|---|---|
| Login, ledger, items, UI | save/login | **works** | independent of the run |
| Difficulty / heat | login/menu | **works** | mode is per save |
| Character firewall, colours | login | **works** | |
| Potentials | `isBreedContext()` accepts `breedRun`/`coopRun`/`teamRun` | **works** | both FesActors, per actorId |
| Zone checks | JS `BattleBreedRun.SilentInstance` + `BattleBreed` | blocked | `bbee_zones.js` |
| Zone bosses | same + `battleClassOf()` | blocked | `bbee_bosses.js` |
| Shared bosses | same | blocked | `bbee_bosses.js` |
| Clear + goal | JS `BattleBreedRun.Quit`/`dungeon.finished` + class | blocked | `bbee_clear.js` |
| DeathLink | JS `BattleBreed.NotifyPlayerDie` + class | blocked | `bbee_deathlink.js` |
| Traps | `BattleBreed.breedStageInit` + `BattleBreedRun` | blocked | `bbee_traps.js` |
| Fillers | `BattleBreed.breedSelfPlayerLoad` + `BattleBreedRun` | blocked | `bbee_filler.js` |
| Escape death (internal `Reborn`) | `BattleBreed.breedSelfPlayerLoad` | blocked | the seam is not on the Co-op/Team classes |
| Tactic Rarity | `battleClassNow() === BattleBreed` | blocked | the model patch is shared |
| Zone access / forced loss | JS zones + C# `GameGate.IsIndividualBreedRun` | blocked | forcing a shared loss is a policy question |
| F2 progress | slot data + ledger | **works** | per included actor |

`Runtime/GameGate` already exposes `IsCoopBreedRun`/`IsTeamBreedRun` and the JS
`runtime.gateSnapshot()` already reports `breedRun`, `breedRunBase`, `coopRun`,
`teamRun`, `actorId`, `dungeonId`, `phaseIndex`, `phaseFinished` and `modeId`. The
signals exist; the feature modules simply reject them.

## 2. Runtime model (verified vs static)

**Verified in Co-op** (Discovery 02 §7.1, 2026-11-25):

- `BattleJsClass` is `GamePlay/Battle/BattleCoopBreed`; the individual class is false.
- `BattleBreedRun.SilentInstance` stays `null`; `BattleBreedRunBase.SilentInstance` is
  present, with `modeId` = difficulty (not a mode discriminator).
- `BattleCoopBreedRun.SilentInstance` is present; quitting clears both; a following
  individual run reports `breed=true`, `coop=false`, so there is no leak.
- `DungeonUtil.GetSelfPlayerDungeon()` returns the shared `STBreedDungeon`; it is
  **not** a mode discriminator.
- The Co-op button is gated by the `Open_PveTeamMatch` quest (`6` at `Reward`).

**Static only** (Discovery 02 §7.2, #48):

- Team uses `BattleTeamBreedRun` / `GamePlay/Battle/BattleTeamBreed`; it assigns the
  shared `s_instanceBase` but keeps its own `s_instance`.
- No online Team runtime pass exists yet.

**Not covered even for Co-op:** the clear/result path, save-restore inside the run,
the boss/final room, and the second player's model after a reconnect.

**Models:** `ModelBreedDungeon` (P1) and `ModelSecondBreedDungeon` (P2) are separate
singletons; the second extends the first. `SyncMainFesActor` copies attrs, skills and
blesses to P2 but **not** potentials. The potentials pass already reads both. The
`STBreedDungeon` itself is the shared run state.

## 3. Attribution model (recommendation)

Each client runs its own mod and owns **one AP slot and one ledger**. The recommendation
is therefore:

1. **Act only for the local actor.** Do not send checks or apply per-player effects for
   the partner's actor. The partner's client does that for its own slot.
2. **Identify the local actor** from the run, not from the model pair:
   `runtime.gateSnapshot().actorId` reads `BattleBreedRun.SilentInstance.actorId` or
   `BattleBreedRunBase.SilentInstance.actorId`. Co-op has the base instance with an
   actorId; that is the candidate. Team is the same shape (static). **Probe P1 confirms
   it.**
3. **No host-for-both.** If one player has no mod, that player's slot does not progress.
   Cross-slot state exchange is out of scope.
4. **Shared events are observed by both clients.** Each client sends only its own
   actor's check for the same zone/boss/clear event. This is naturally idempotent per
   slot and needs no coordination.
5. **Never act on the partner's character.** In particular, no potential/colour/reborn
   grant for an actor whose `actorId` is not the local one, even if the shared model
   exposes it (the potentials pass already follows this rule).

Open question: if the local actor is **not** in the seed's included set (a subset seed),
what should a Co-op run do? Recommendation: the run is outside the slot's character
scope; send no checks and apply no per-player effects, but leave the shared run intact.

## 4. Per-feature plan

### 4.1 Zone checks
Accept `coopRun`/`teamRun`/`breedRunBase` in the zone module, take the **local actor**
from the run, and keep the existing completion edge. The shared dungeon should expose
the same phase/stage fields; P2 verifies. Do not send for the partner's actor.

### 4.2 Zone-boss and shared-boss checks
Same scope change. The per-character boss location uses the local actor; the shared
boss locations are once per seed and each client sends its own slot's check. The #146
sibling credit and #154 combined credit policies are per actor and should keep working;
verify the run-id/replay dedupe on a shared run (P4).

### 4.3 Clear and goal
Blocked by the Co-op result path (P3): `BattleBreedRun.Quit` is individual-only, and the
shared run's quit/result may be on `BattleCoopBreedRun`/`BattleTeamBreedRun` or only in
the shared dungeon's `finished` flag. Plan:

- observe the same finish signal the run uses (final phase and/or the shared dungeon);
- attach the **local actor** to the clear;
- keep the mode/heat filters; the heat source for a Co-op run must be probed (P2);
- count only the local actor's clear in the ledger and the goal;
- a restored Co-op run must not double-count (the #149/`runSeq` rules).

### 4.4 DeathLink
Policy decision. An incoming link currently ends the local run (`MannulBattleLose`/
`Quit`); in Co-op that ends the **shared** run for both players. Options:

- keep DeathLink individual-only (recommended for the first parity release);
- apply it to the local player only, accepting that the shared run ends;
- team-aware DeathLink (out of scope: needs cross-client coordination).

Outgoing local death in a Co-op run: one link per run, the existing `suppress` logic.

### 4.5 Traps
The debuff pool (`buffInfo.sanDebuffsRound`) is part of the shared run, so an AP trap on
the local model affects **both** players. Options:

- skip traps in Co-op/Team (recommended first step; an AP slot cannot consent the
  partner);
- apply them team-wide only if both players use the same seed/slot (not knowable
  locally);
- apply only to the local player if the game exposes a per-player san-buff list (P7).

### 4.6 Fillers
Split by currency:

- **AP / Fragmented Mind** are save-level; they are safe to apply for the local slot in
  the lobby (already independent of the run).
- **Repair Kit** refills the local player's flask; apply to the local actor's attr only.
- **Exchange Points** are run currency; the shared run may share them. Decision needed
  (local-only vs team-wide). The existing filler module already resolves the player from
  the model; no run-class gate is strictly needed for the lobby path.

### 4.7 Escape death (internal `Reborn`)
The seam `BattleBreed.prototype.breedSelfPlayerLoad` does not exist on the Co-op/Team
classes. Plan: patch the common player-load seam (or each Breed class) and write
`ExtraRebornMax` on the **local** FesActor; the second model's actor must not receive the
local slot's count. Same set-not-add rule as the individual path.

### 4.8 Tactic Rarity
The offer builder (`ModelBreedDungeon.BuildDungeonBlessReward`) is model-level and the
second model inherits the patch. Plan: accept `coopRun`/`teamRun` in the class gate and
raise the local offer only. Confirm which model builds each player's offer (P6) so the
partner's offer is not raised by the local slot's copies.

### 4.9 Zone access and the forced loss
The zone gate ends the run at the transition when the copy is missing. In Co-op/Team
that is a **shared** loss caused by one player's item state. Recommendation: do not
enforce the zone gate in Co-op/Team (treat the zone chain as unlocked) until a
cross-slot agreement design exists. This is an owner decision.

### 4.10 Already working
Difficulty/heat, colours, character firewall, F2/F3/F4 and the ledger do not need parity
work. F2 already lists only the seed's included actors; a Co-op partner outside the seed
should not appear.

## 5. Probes needed

| # | Question | Probe | Pass criteria |
|---|---|---|---|
| P1 | Is the local actor available in Co-op/Team? | Log `gateSnapshot().actorId`, `BattleBreedRunBase.SilentInstance.actorId`, `BattleCoopBreedRun`/`BattleTeamBreedRun.actorId` and both models' `FesActor.id` in a Co-op and a Team run. | exactly one candidate equals the character the local player controls |
| P2 | Which dungeon/model carries the baked heat and the phase/stage in Co-op/Team? | Log `ModelBreedDungeon`/`ModelSecondBreedDungeon`/`BattleBreedRunBase` `baseInfo.heat`, `currentPhase`, `curPhaseInfo` in a Co-op run. | one authoritative source; heat is non-zero |
| P3 | Which signal ends a Co-op/Team run? | Log `BattleCoopBreedRun`/`BattleTeamBreedRun` quit/finish, `dungeon.finished`, final phase, and the result screen in a completed Co-op run. | one deterministic finish edge that survives a reload |
| P4 | Boss/final room and shared-boss checks in Co-op | Complete a zone-4 boss and a zone-5/6 shared boss in Co-op; log boss ids, room type and actor. | the local actor's check is queued once; no partner check |
| P5 | Save-restore inside Co-op | Quit to the menu mid-run, restore, log the run/model/phase signals. | same actor/phase; no double clear |
| P6 | Which model builds each player's tactic offer? | Log `BuildDungeonBlessReward` model identity and the actor for both offers. | the local slot only raises the local offer |
| P7 | Is `sanDebuffsRound` shared or per player? | Log both models' `buffInfo.sanDebuffsRound` before/after a trap. | shared or local, states the trap policy |
| P8 | Incoming DeathLink in Co-op | Send a link from the server console during a Co-op fight. | documents whether the shared run ends |
| P9 | Team runtime | Repeat P1–P4 with a second online account. | Team facts confirmed |

Probes are Debug-only, compiled out of Release, and follow the existing
`Diagnostics/`/`*Probe.cs` rule.

## 6. Proposed phases and atomic issues

1. **Phase 0 — this document + P1/P2.** Decide the local actor source and the shared
   heat/phase source.
2. **Phase 1 — run-scope helper.** Add a single JS/C# `BreedRunScope` predicate that
   accepts individual, Co-op and Team and exposes the local actor. Replace the ad-hoc
   `BattleBreedRun.SilentInstance && BattleClassName === "BattleBreed"` checks module by
   module; no behaviour change for individual runs.
3. **Phase 2 — client gameplay parity.** Escape death (local FesActor), Tactic Rarity
   (local offer), fillers (local/save split), traps per the §4.5 decision. Potentials
   are done.
4. **Phase 3 — checks.** Zones, zone bosses, shared bosses for the local actor; P4.
5. **Phase 4 — clear and goal.** Co-op/Team finish signal, local actor clear, mode/heat
   filters, restore dedupe; P3/P5.
6. **Phase 5 — policy.** DeathLink and the zone-access forced loss; P8; owner decisions.

Each phase should be its own issue and PR, with the individual run re-tested as a
regression gate (the existing 490-test suite plus the JS harness).

## 7. Risks and non-goals

- **No cross-slot coordination.** No host-for-both checks, no shared item routing, no
  partner ledger access.
- **Shared-loss griefing.** Zone access and DeathLink can end the partner's run; both are
  policy decisions, not technical ones.
- **Shared effect ambiguity.** Traps and Exchange Points are run-level; applying the
  local slot's items can affect the partner. The first parity release should prefer the
  conservative choice.
- **Team runtime is unverified.** Do not ship Team parity based on static evidence alone.
- **No catalog/slot_data change.** This is client-only; versioning follows the normal
  client rule (fold into an unreleased release or a patch/minor, never a catalog bump).
- **Universal Tracker** is unaffected: the seed and `slot_data` are unchanged.

## 8. Decisions requested

1. Attribution: local-only checks (recommended) vs host-for-both.
2. Traps in Co-op/Team: skip (recommended first) vs team-wide vs local-only (P7).
3. Exchange Points: local-only vs shared run currency.
4. DeathLink: keep individual-only (recommended first) vs local-player link in Co-op.
5. Zone access: do not enforce in Co-op/Team (recommended) vs enforce a shared loss.
6. Whether Phase 2 (client gameplay) may ship before checks/goal, so the modes get some
   AP value early.

## 9. Files inspected

- `Runtime/GameGate.cs`, `js/bbee_runtime.js` (`gateSnapshot`), `Runtime/ApRuntimeHost.cs`
- `js/bbee_zones.js`, `js/bbee_bosses.js`, `js/bbee_clear.js`, `js/bbee_deathlink.js`,
  `js/bbee_traps.js`, `js/bbee_filler.js`, `js/bbee_reborn.js`,
  `js/bbee_tactic_rarity.js`, `js/bbee_potential.js`
- `Potential/ApPotentialBridge.cs`, `Potential/ApPotentialWatcher.cs`,
  `Reborn/ApRebornWatcher.cs`, `Tactics/ApTacticRarityWatcher.cs`
- `docs/discovery/02-breed-mode-detection.md` §7.1/§7.2 (from the #16 branch),
  `docs/discovery/43-reborn-life.md`, `docs/discovery/44-tactic-rarity.md`,
  `docs/reference/76`, `79`, `82`, `83`, `85`, `91`
- The 2026-12-07 Co-op potentials pass (`STATUS.md`, `SESSION LOG.md`) and the owner
  Team run (Rachel/Noel).
