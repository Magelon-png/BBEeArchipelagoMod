# Implementation plan — progressive Entropy preset race after an unclean quit

> Status: **implemented** (#185) on `fix/difficulty-ledger-race`.
> Issue: [#185](https://github.com/Magelon-png/BBEeArchipelagoMod/issues/185), from the
> 2026-12-09 in-game report.
> Scope: client-only fix for `progressive_entropy` seeds on an **existing** save.
> No catalog, `slot_data`, schema or world-logic change.

## 1. Problem

On an existing `progressive_entropy` save, a valid Entropy composition can be replaced by
the seed's preset when the game is restarted, especially after an `Alt+F4` during a Mind
Training session. The run itself keeps its baked Entropy; the reset is only visible in the
lobby terminal after the session.

The report is reproducible in the current `BepInEx/LogOutput.log`. The decisive sequence is:

```text
difficulty armed plan={... model=progressive_entropy regulators=0 ... start=10 step=10 max=1}
[AP:Items] ledger read ... heatRegulators=1 ...
state ... selected=master:10/expert:10 ... regulators=1 floor=0
lastAction=... preset=10/10 floor=10 regulators=0 selected=0/0 ... reapplied=1
```

The seed has `start=10`, `step=10`, one regulator, so the correct floor is **0**. The
record guard and the login preset pass instead used **10** (the 0-regulator floor) and
wrote the 0-regulator preset.

## 2. Root cause

The forced progressive path is allowed before the item ledger is read:

1. `ApDifficultyService.BuildPlan()` sets
   `allowForced = GameGate.IsSafeForApState` and
   `regulators = ApItemApplier.HeatRegulators`.
   `GameGate.IsSafeForApState` does **not** require `ApItemApplier.LedgerLoaded`.
2. Before the ledger is read, `ApItemApplier.HeatRegulators` is `0` (the null-ledger
   fallback). The plan is armed with `regulators=0`, `allowForced=true`.
3. In JS, `state.forced` becomes true, so the
   `ModelPlayer.SetHeatLevelAndEffectRecord` guard and `applyForced()` are active.
4. The native login heat save (`HeatNetWorkHandler.InitHeat` → `SaveCurHeat` /
   `SaveCurExpertHeat` → `SetHeatLevelAndEffectRecord`) arrives. The guard computes the
   preset with `heatFloorTarget()` from the stale `state.regulators` (0 → floor 10) and
   replaces the player's valid lower composition (0) with the 10 preset
   (`reapplied=1`).
5. The ledger is read a moment later, `regulators=1`, floor 0, but the wrong composition
   has already been written and saved.

`Alt+F4` is not the direct cause. It changes the timing of the login heat save and makes the
race visible in the terminal. A normal restart can hit the same window.

This violates the documented contract: the preset is a **floor**, and a composition at or
above the floor must be preserved (`docs/reference/108-progressive-entropy.md` §4, §5, §7).

## 3. Fix design

### 3.1 Required: wait for the ledger before forcing

Add a pure policy so the decision is unit-testable and the service stays thin.

New file `Difficulty/ApDifficultyForcedPolicy.cs`:

```csharp
public static class ApDifficultyForcedPolicy
{
    public static bool Allow(
        bool safeGate,
        string? difficultyModel,
        bool isNewSave,
        bool ledgerLoaded)
    {
        if (!safeGate)
            return false;

        // The forced path only exists for a progressive seed; a normal seed keeps the
        // availability pass, but `state.forced` is already false in JS.
        if (!string.Equals(
                difficultyModel,
                "progressive_entropy",
                StringComparison.Ordinal))
        {
            return true;
        }

        // An existing save owns a composition; never evaluate the floor until the ledger
        // has supplied the regulator count. A new save has no composition to preserve
        // and must keep the current new-save preset behaviour.
        return isNewSave || ledgerLoaded;
    }
}
```

Wire it in `Difficulty/ApDifficultyService.BuildPlan()`:

- Remove the early `var allowForced = GameGate.IsSafeForApState;`.
- In the connected branch, after `model` is read:

  ```csharp
  var allowForced = ApDifficultyForcedPolicy.Allow(
      GameGate.IsSafeForApState,
      model,
      GameGate.IsNewSave == true,
      ApItemApplier.LedgerLoaded);
  ```

- In the offline/cached branch, apply the same call with `cached`.
- Keep the `!ApMode.Enabled` plan (`allowForced=false`) unchanged.

Why this is sufficient:

- `ApDifficultyPlan.Signature` includes `AllowForced` and `HeatRegulators`, so the plan
  re-arms as soon as the ledger is read. The JS `state.forced` then becomes true with the
  correct regulator count.
- The record guard keys off `state.forced`; while false, it cannot substitute a preset.
- `applyForced` returns immediately while `state.forced` is false.
- The availability/Expert/heat-level pass in `applyModes()` does **not** depend on
  `state.forced`, so the 2.0.0 setup is not delayed.
- A new save keeps today's behaviour (`isNewSave == true` bypasses the ledger wait).

### 3.2 Diagnostics

Add one rate-limited C# log line when the forced path is held for the ledger, so a future
report is immediately explainable:

```text
[Difficulty] waiting for the item ledger before the progressive Entropy preset
  (model=progressive_entropy)
```

Keep the existing `difficulty=` plan row (`forcedAllowed=False regulators=0`) as the
diagnostic evidence. Do not add a new JS contract field unless a second race is found.

### 3.3 What not to change

- The floor arithmetic (`max(0, starting - step * copies)`), the preset composition, the
  `Minimum Entropy required` menu guard, the mode policy and the `SwitchBattleModeStatus`
  guard are correct and stay as-is.
- Do not change `GameGate.IsSafeForApState`; other modules rely on its current meaning.
- Do not add a per-tick forced write; the existing login + ensure passes are enough.
- Do not patch native `CheckHeatRecord`. It is the game's own invalid-record recovery. If a
  future probe shows it also wipes a *valid* composition, that is a separate investigation
  and possibly a saved-mirror/sidecar feature.

### 3.4 Optional follow-up (not in this fix)

- Waive the ledger wait for a **new save with start-inventory regulators** as well. Today a
  new save can apply the 0-regulator preset before the start-inventory regulator is
  counted. There is no in-game report for it; keep the current behaviour unless the owner
  wants exact first-run counts.
- Add a JS `ledgerReady` arm field as defense in depth if a second early call site appears.
  The C# plan is the single source of truth while this is the only consumer.

## 4. Files

| File | Change |
|---|---|
| `Difficulty/ApDifficultyForcedPolicy.cs` | New pure policy: `Allow(safeGate, model, isNewSave, ledgerLoaded)`. |
| `Difficulty/ApDifficultyService.cs` | Use the policy in `BuildPlan()` for both the connected and cached branches; add the rate-limited wait log. |
| `tests/BbEeArchipelagoMod.Tests/BbEeArchipelagoMod.Tests.csproj` | Include the new policy file in the pure-source list. |
| `tests/BbEeArchipelagoMod.Tests/ApDifficultyForcedPolicyTests.cs` | New matrix: safe/unsafe, progressive/normal/unknown model, new/existing save, ledger loaded/not loaded. |
| `docs/reference/108-progressive-entropy.md` | Document the ledger-ready gate in §5/§7, add the acceptance case and a pitfall. |
| `docs/reference/74-item-ledger.md` | Optional one-line dependency note: the difficulty plan consumes `heatRegulators` and must wait for `LedgerLoaded`. |
| `STATUS.md`, `SESSION LOG.md` | Update only when the implementation is done, not in the plan commit. |
| `CHANGELOG.md` (root and world) | Only when release-bound; the current 4.0.0 is unreleased. |

No `js/bbee_difficulty.js` change is required for the required fix, so no JS module version
bump.

## 5. Tests

### 5.1 Pure policy tests

`ApDifficultyForcedPolicyTests`:

| Case | Expected |
|---|---|
| safe, `progressive_entropy`, existing save, ledger not loaded | **false** |
| safe, `progressive_entropy`, existing save, ledger loaded | **true** |
| safe, `progressive_entropy`, new save, ledger not loaded | **true** |
| safe, `normal`, ledger not loaded | **true** (forced is inert in JS) |
| safe, empty/unknown model, ledger not loaded | **true** (forced is inert in JS) |
| unsafe gate, any model | **false** |
| late install (`isNewSave` false), ledger not loaded | **false** |

Also pin the plan signature: changing `AllowForced` from false to true must change
`ApDifficultyPlan.Signature`, so the bridge re-arms. If the record is not compiled into the
test project, add a small signature assertion through the policy tests or a pure helper;
do not pull `ApDifficultyBridge` (game-dependent) into the test project.

### 5.2 Existing tests

- `dotnet test` Debug and Release (all existing suites).
- `node tools/js-tests/run.js` unchanged; run it to prove the JS surface is untouched.
- `node --check` on all `js/*.js` if any JS file is touched (not expected).
- `check_versions.py --check` unchanged (no version bump in the fix commit unless it is
  folded into a release bump).

### 5.3 Regression shape

The critical regression is not a pure unit test: it is the login order. Add a short
owner-facing log check to the acceptance list:

- On the first `difficulty armed plan` after a save load, `forcedAllowed` must be `False`
  while `regulators=0`, and the first forced pass must show the real regulator count.
- No `progressive Entropy preset written` line with the 0-regulator floor may appear before
  the ledger read.

## 6. Validation

Automated:

```text
dotnet build -c Debug
dotnet build -c Release
dotnet test -c Debug
dotnet test -c Release

# Node is run from Docker (CONFIG.md):
docker run --rm -v "$PWD":/work -w /work node:22-alpine node tools/js-tests/run.js
```

If a release-bound patch is included:

```text
python tools/apworld/check_versions.py --check
python tools/apworld/generate_world_data.py --check
python tools/apworld/build_apworld.py
python tools/apworld/verify_apworld.py
```

Do not hand-edit `ApClient/Generated/ApClientVersions.g.cs`.

## 7. Versioning and release

- **No catalog, `slot_data`, schema or world-logic change**; this is a client-only
  behaviour fix.
- If 4.0.0 is still unreleased, fold the fix into 4.0.0 and do not invent an extra version.
- If 4.0.0 has shipped, apply the **patch** rule from `docs/reference/versioning.md`: bump
  the world/plugin pair so the apworld and mod stay matched for Universal Tracker's
  checksum, then run `check_versions.py --write/--check`.
- No new item, location, id, key or option.

## 8. Owner in-game matrix

1. **Exact report:** existing `progressive_entropy` save with a custom composition above
   the floor → start a Mind Training session → `Alt+F4` mid-run → relaunch → restore →
   complete the session. The lobby terminal must show the custom composition, not the
   0-regulator preset. F1 must show `regulators=<real count>` and the correct `floor`; no
   `reapplied` for the valid composition.
2. **Normal quit control:** same composition, quit to the lobby/menu normally, relaunch and
   reconnect; composition preserved.
3. **No completion:** relaunch and stay in the lobby; the first `difficulty armed plan`
   must show `forcedAllowed=False` until the ledger read, then the forced pass with the
   correct floor. No wrong preset write.
4. **Correct floor still enforced:** deliberately set a composition below the **correct**
   floor (after the ledger is ready) and save; the native menu/record guard must still
   refuse or replace it.
5. **Above cap:** a composition above the cap is still replaced/refused.
6. **New save:** a new save still seeds the preset (no change).
7. **`normal` seed:** no preset write, no mode write, saved mode preserved.
8. **Log audit:** `BepInEx/LogOutput.log` has no `progressive Entropy preset written` with
   the 0-regulator floor before the `ledger read` line, and no new `[Error]` lines.

## 9. Risks and rollback

| Risk | Mitigation |
|---|---|
| The forced pass is delayed until the ledger loads; a player could open the pedestal in that short window and save below the floor. | The ledger load happens during login, before the lobby is usable; the record guard still blocks below-floor saves once armed. Verify in the matrix. |
| The ledger never loads (corrupt/unavailable). | The preset is a floor, not a gate; failing open is safer than writing a wrong preset. Add the rate-limited log for diagnosis. |
| A new save with start-inventory regulators keeps the 0-regulator preset. | Pre-existing edge case; keep current new-save behaviour, note as a follow-up. |
| The plan signature/re-arm does not fire when the ledger loads. | `AllowForced` and `HeatRegulators` are both in `ApDifficultyPlan.Signature`; add a signature assertion and verify F1 shows the re-arm. |
| The native `CheckHeatRecord` wipes a valid composition for another reason. | Out of scope; the log evidence points to the stale floor. If the owner matrix still shows a wipe, open a separate investigation (saved-mirror/sidecar). |

Rollback is a single revert of the policy wiring; the executor should keep the fix isolated
to `BuildPlan()` + the new pure file so it can be reverted without touching the preset
math.

## 10. Open questions

1. Should the ledger wait also apply to a brand-new save with start-inventory regulators?
   (Recommended: not in this fix; separate probe.)
2. Is a JS `ledgerReady` arm field wanted for defense in depth, or is the C# gate enough?
   (Recommended: C# only until a second early call site is found.)
3. Do we need a saved-mirror/sidecar to recover a composition already overwritten by the
   game's native validation? (Out of scope; needs a probe of `CheckHeatRecord`.)

## 11. Branch and commit

- Branch: `fix/difficulty-ledger-race` (local, from `staging/4.0.0`).
- Commit: `fix(difficulty): wait for the item ledger before forcing the Entropy preset`
  with the agent trailer.
- The implementation follows §3.1–§3.3 exactly; no JS change and no version bump.
