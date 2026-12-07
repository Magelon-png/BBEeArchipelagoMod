# Discovery 02 — Detect when the player enters Breed mode

> Issue: [Magelon-png/BBEeArchipelagoMod#2](https://github.com/Magelon-png/BBEeArchipelagoMod/issues/2)
>
> Goal: find a reliable way for the mod to know that the player is inside the game's
> **Breed** mode (individual runs), and document where the check belongs in the mod
> lifecycle.
>
> Status: **done** — individual and Co-op Breed verified in-game; Team Breed is
> static-only and deferred to
> [#48](https://github.com/Magelon-png/BBEeArchipelagoMod/issues/48) (see §7).

## 0. Answers at a glance

| Issue question | Answer |
|---|---|
| Which global/singleton/manager holds the current game mode, and how is it set? | There is no game-mode singleton. Each mode's JS sets a mode-specific string on `GamePlay.BattleContextBase.BattleJsClass` before `SceneFight.CreateBattleBase(...)` creates the battle. Breed = `"GamePlay/Battle/BattleBreed"`. |
| Is there a scene name, state machine, or event fired on entering/leaving Breed? | No scene-name signal (all fights share `SceneFight`). There is a clear call boundary: `SceneFight.CreateBattleBase` on entry, `SceneFight.Exit` / `SceneFight.OnDestroy` on leave. JS-side: `BattleBreedRun.CreateInstance()` / `DestroyInstance()`. |
| Can it be detected at load time (save loaded directly into a run) as well as from a menu? | Yes. Restoring a run goes through the same `BreedPrepareUI` → `ClientApiBreedDungeonEnter` → `BattleBreedRun.StartPrepareData` → `SceneFight.CreateBattleBase` path; observed identical `BattleJsClass` (see §7 row 7). |
| How does it behave for individual vs. team/other variants? | `BattleJsClass` differs per variant (`BattleBreed` / `BattleTeamBreed` / `BattleCoopBreed` / `BattleExplore` / ...). `BattleBreedRunBase.SilentInstance` is shared with Team/Coop; `BattleBreedRun.SilentInstance` is individual-only. **Co-op Breed is runtime-verified** (2026-11-25, §7.1): only the base getter is set. Team Breed remains static-only (§7.2, #48). |

## 1. Summary

Breed is **not** a global flag. It is expressed by two independent pieces of state:

| Layer | State | Meaning |
|---|---|---|
| C# | `GamePlay.BattleContextBase.BattleJsClass` | which JS battle script the current fight scene runs, e.g. `"GamePlay/Battle/BattleBreed"` |
| JS | `GamePlay/BattleBreedRun/BattleBreedRun.SilentInstance` | the live individual-Breed run object, or `null` |

Both are mode-specific, so both distinguish Breed from every other mode without
guesswork. The **recommended approach is the C# one**, because it needs no Puerts
interop:

```csharp
// postfix on SceneFight.CreateBattleBase(BattleContextBase)
bool inBreedBattle = param.BattleJsClass == "GamePlay/Battle/BattleBreed";
```

with `SceneFight.Exit` / `SceneFight.OnDestroy` as the "left Breed" edge. Verified
in-game: the hook fires exactly once per Breed battle and the string is always exact.

`BattleBreedRun.SilentInstance` is the recommended **fallback / run-scope signal**: it
is reachable through Puerts and, unlike `BattleBreedRunBase.SilentInstance`, it is
*not* shared with Team Breed or Co-op Breed. Co-op Breed was verified at runtime on
2026-11-25 (§7.1); Team Breed remains source-only (§7.2).

## 2. The mode model

The game does not have a "current game mode" enum. Instead, every game mode ships
its own JS battle script, and the only thing that connects them is the
`BattleContextBase` handed to the fight scene. The JS sets a mode-specific string:

| `BattleJsClass` | Mode |
|---|---|
| `GamePlay/Battle/BattleBreed` | **Breed (individual)** — V1 target |
| `GamePlay/Battle/BattleTeamBreed` | Team Breed |
| `GamePlay/Battle/BattleCoopBreed` | Co-op Breed |
| `GamePlay/Battle/BattlePrepare` | Breed preparation room (set by `BattlePrepareRun`) — **not observed** in the verification session |
| `GamePlay/Battle/BattleLobby` | Lobby / character-select room (observed after quitting a run) |
| `GamePlay/Battle/BattleExplore` | Explore mode |
| `GamePlay/Battle/BattleTutorial` / `BattleTutorial_Console` | Tutorial |
| `GamePlay/Battle/BattleTraining` | Training (debug portal) |
| `GamePlay/Battle/BattleChallenge` | Challenge |
| `GamePlay/Battle/BattleCJBoss` | CJ boss |
| `GamePlay/Battle/BattleFinalBoss` | Final boss |
| `GamePlay/Battle/BattleTeamBossRush` | Team Boss Rush |
| `GamePlay/Battle/BattleCoopBossRush` | Co-op Boss Rush |
| `GamePlay/Battle/BattleRandomStagePvp` | PvP |
| `GamePlay/Battle/BattleConsolePrepare` | Console lobby |
| `GamePlay/Battle/BattleTryout` | Try-out |
| `GamePlay/Battle/BattlePotentialTest` | Potential test (debug) |
| `GamePlay/BattleDeadCell/BattleDeadCell` | Dead Cell |
| `GamePlay/BattleIcey/BattleIcey` | ICEY |

The Breed *run* additionally carries a difficulty-ish mode value that is **not** the
same thing as the game mode:

```
EBreedDungeonMode { None = 0, Normal = 1, Master = 2, Easy = 3, Expert = 4 }
```

reachable from JS as `BattleBreedRun.SilentInstance.modeId`
(`=> dungeon.baseInfo.mode`). `BattleJsExternCall.IsBreedEasyMode()` is literally
`BattleBreedRunBase.SilentInstance?.modeId == 3`.

> Pitfall: "mode" in this codebase almost always means `EBreedDungeonMode`
> (difficulty), not "Breed vs Explore vs PvP". The game-mode distinction lives in
> `BattleJsClass`.

## 3. Candidate signals

### 3.1 `BattleContextBase.BattleJsClass` (C#) — **primary**

- Type: `GamePlay.BattleContextBase` (class, `[Serializable]`, in `Assembly-CSharp`)
- Member: `public string BattleJsClass`
- Sibling fields: `HeroID`, `SkinID`, `RandSeed`, `Stage`, `DefaultMonsterLevel`,
  `DefaultMonsterBossLevel`, `TestMonsterLevelStageIndex`, `TestStageList`,
  `IsWorld`, `UseDynamicMap`, `WorldName`, `EditorCameraZLevelSet`, `DisableCamera`
- Mode-specific by construction: see the table in §2.

### 3.2 `SceneFight.CreateBattleBase(BattleContextBase)` (C#) — **the Breed funnel**

- Type: `SceneFight : NOAH.Scene.ISceneBase<SceneFight>` (global namespace, `Assembly-CSharp`)
- Member: `public BattleBase CreateBattleBase(BattleContextBase param)`
- Called from JS by `Gameplay/Battle/BattlePreloader` (`BattlePreloader.LoadBattleEx`)
  **after** the stage is preloaded, via `U.GetSingleton(csharp.SceneFight)`.
- This is the funnel for **every battle that runs in the fight scene**: all Breed
  variants, Explore, Tutorial, Training, the PvP random-stage script and so on. One
  postfix therefore observes every mode, and the `BattleJsClass` comparison is what
  separates Breed from the rest.
- Counterpart scenes have their own copy of the method: `SceneLobby`, `SceneWait`,
  `ScenePvpBreed`. Individual Breed never uses them.
- Related members on the same type: `BattleBase` (property, public getter),
  `Exit()` (public override `Task`), `OnDestroy()`, `Enter()`, `Tick(float)`.

### 3.3 `BattleBase.Cur` (C#) — polled variant

- Type: `GamePlay.BattleBase`
- Members: `public static BattleBase Cur { get; }`,
  `public BattleContextBase BattleContextBase { get; }`
- Lets you read the active battle without any hook:

```csharp
var jsClass = BattleBase.Cur?.BattleContextBase?.BattleJsClass;
```

- **`Cur` must never be tested for null to mean "not in a battle".** Verified: in the
  lobby it holds a live `BattleLobby` battle. Compare the `BattleJsClass` string
  instead.

### 3.4 `BattleJs.Instance.BattleClassName` (JS) — the game's own dispatcher

- Module: `GamePlay/Battle/BattleJs`, default export `BattleJs`
- Member: `get BattleClassName()` — same discriminator as `BattleJsClass`, but without
  the `GamePlay/Battle/` prefix (`"BattleBreed"`, `"BattleLobby"`, `"BattleExplore"`, ...).
- The game itself switches on this value in several places, which makes it the most
  idiomatic JS-side check:

```js
require('GamePlay/Battle/BattleJs').default.Instance?.BattleClassName === 'BattleBreed'
```

- Full observed inventory: `BattleBreed`, `BattleChallenge`, `BattleCJBoss`,
  `BattleConsoleLobby`, `BattleConsolePrepare`, `BattleCoopBossRush`,
  `BattleCoopBreed`, `BattleDeadCell`, `BattleExplore`, `BattleFinalBoss`,
  `BattleIcey`, `BattleJs`, `BattleLiteDialog`, `BattleLobby`, `BattlePotentialTest`,
  `BattleRandomStagePvp`, `BattleTeamBossRush`, `BattleTeamBreed`, `BattleTraining`,
  `BattleTryout`, `BattleTutorial`, `BattleWaitStagePvp`.

### 3.5 `BattleBreedRun.SilentInstance` (JS) — fallback

- Module: `GamePlay/BattleBreedRun/BattleBreedRun`, default export `BattleBreedRun`
- Set by `BattleBreedRun.CreateInstance()` (`s_instance` + `BattleBreedRunBase.s_instanceBase`),
  cleared by `BattleBreedRun.DestroyInstance()`.
- `BattleBreedRunBase.SilentInstance` is **shared** with `BattleTeamBreedRun` and
  `BattleCoopBreedRun` (they assign the same `s_instanceBase`), so do **not** use the
  base class getter to mean "individual Breed". Runtime-verified for Co-op (§7.1);
  Team is static-only (§7.2).
- Lifetime starts earlier than `BattleJsClass`: `CreateInstance()` runs when the
  enter-dungeon request is handled (`BreedPrepareUI` →
  `BattleBreedRun.StartPrepareData`). Verified: the run object already existed while
  the game was still on `SceneLogin`, with no battle created yet.

### 3.6 `DungeonUtil.GetSelfPlayerDungeon()` (JS) — mode-agnostic helper

- Module: `Core/DungeonUtil`, default export `DungeonUtil`
- Cascade implemented by the game:
  `BattleBreedRun.SilentInstance → BattleExploreRun.SilentInstance →
   BattleTeamBreedRun.SilentInstance → BattleCoopBreedRun.SilentInstance`
- Useful to answer "is a dungeon run active at all", unusable alone to answer
  "is it Breed".

## 4. Entry paths

### 4.1 Start from the menu (fresh run)

```
BreedPrepareUI.RequireEnterDungeon
  → ClientApiBreedDungeonEnter / ApiBreedDungeonEnter   (server round-trip)
  → BattleBreedRun.StartPrepareData(req, res, null)     (JS singleton now exists)
    → BattleBreedRun.CreateInstance()
  → BattlePrepareRun.Start() → BattleJsClass = "GamePlay/Battle/BattlePrepare"   (*)
  → player walks to the fight door
  → BattleBreedRun.StartEnter() → EndEnter() → EnterPhaseStage()
    → BattleBreedRun.CreateBattle(stage)
      → new BattleContextBase { BattleJsClass = "GamePlay/Battle/BattleBreed" }
      → BattlePreloader.LoadBattleEx → SceneFight.CreateBattleBase(ctx)
```

`(*)` This step was **not** observed in the verification session: entering from the
main menu went straight from `SceneLogin` to `SceneFight`. The `BattlePrepare` battle
exists in the code but the observed pre-run state used the lobby
(`BattleJsClass == "GamePlay/Battle/BattleLobby"`). Either way it does not affect the
gate, because neither value is `"GamePlay/Battle/BattleBreed"`.

### 4.2 Loaded directly into a run

Resuming goes through the **same** `BreedPrepareUI` → `ClientApiBreedDungeonEnter`
path (the run state is server-side), so `StartPrepareData` restores the dungeon and
`BattleJsClass` ends up `"GamePlay/Battle/BattleBreed"` exactly as in 4.1. The
in-dungeon restore helpers (`EnterOnRestore`, `RestoreFromStage`,
`RestoreFromHalfWay*`) are internal to the run and do not bypass `CreateBattle`.

Practical consequence: a hook on `SceneFight.CreateBattleBase` covers both paths
without special-casing.

### 4.3 Leaving

```
BattleBreedRun.Quit(BattleBreedRunQuitMode)   // MenuQuit=0, WinQuit=1, LoseQuit=2, Phase6FinalQuit=3
  → QuitToPrep() / BattleResultUtil.OnBreedQuitNormal
  → BattleBreedRun.DestroyInstance()
      → Uninit(); BattleBreedRun.s_instance = null; BattleBreedRunBase.s_instanceBase = null
SceneFight.Exit() → SceneFight.OnDestroy()
```

Both the JS singleton and the C# battle were already cleared by the time the lobby was
active (verified, §7 row 5). The probe did not instrument the *relative* order of
`DestroyInstance()` versus `SceneFight.Exit()`, so do not depend on one firing before
the other: if a mod needs both edges, subscribe to both and treat them as idempotent.

## 5. Recommended approach

**Use `SceneFight.CreateBattleBase` as the edge trigger, and `BattleBase.Cur` as the
reconciliation poll.**

1. Install a Harmony **postfix** on `SceneFight.CreateBattleBase(BattleContextBase)`.
2. In the postfix, set `InBreed = param.BattleJsClass == "GamePlay/Battle/BattleBreed"`.
3. Install a **postfix** on `SceneFight.Exit` and `SceneFight.OnDestroy`, and clear
   `InBreed` there.
4. As a safety net (missed edge, scene reload, hot reload), re-derive the flag by
   comparing `BattleBase.Cur?.BattleContextBase?.BattleJsClass` to
   `"GamePlay/Battle/BattleBreed"` on a low-frequency tick. Do **not** use
   `BattleBase.Cur == null` as the negative case: `Cur` stays populated with a
   `BattleLobby` battle while the player is in the lobby.

`CreateBattleBase` also exists on `SceneLobby`, `SceneWait` and `ScenePvpBreed`.
Hooking `SceneFight` covers every fight-scene battle — including the PvP random-stage
script and the tutorial — so the `BattleJsClass` comparison, not the hook target, is
what confines the gate to Breed. Hooking `SceneFight` only is still the right scope:
individual Breed never originates from the other scene classes.

Why this and not the JS singleton:

- No Puerts dependency: works even before the JS environments are created and
  survives JS reloads.
- Immune to the multi-`JsEnv` problem reported by the reference project. (Not
  exercised here: only one environment exposed the game modules. This is a design
  margin, not an observed failure.)
- `BattleJsClass` is the game's own dispatch key, so it cannot drift from the
  actual battle implementation that is running.

Why not a scene-name check:

- All fight scenes are the same Unity scene (`SceneFight`); the mode is only in the
  `BattleContextBase` data. A scene name cannot distinguish Breed from Explore or
  PvP.

## 6. Where the check lives in the mod lifecycle

| Moment | What is already available | What to do |
|---|---|---|
| `Plugin.Load()` | Harmony, `dlls/` interop types | register the patches; **do not** try to read the mode |
| `GameGlobal.IsReady` | JS environments, data tables | safe point for anything that needs JS (`Eval`, `require`) |
| `SceneFight.CreateBattleBase` postfix | `BattleContextBase` fully populated | this is the "entered a battle of mode X" event |
| `SceneFight.Exit` / `OnDestroy` | battle being torn down | "left the battle" event |
| `BattleBreedRun.DestroyInstance()` | run object about to die | "run ended" event (JS only) |

Recommended placement for V1:

- The **activation gate** (`InBreedBattle`) is updated by the two `SceneFight` patches
  and lives in the plugin, not in the game state.
- Location checks, item grants, traps and DeathLink all consult the gate before
  acting.
- For "run started / run ended" semantics (as opposed to "in a battle"), use the JS
  singleton transition, because the run scope is wider than the battle scope: the run
  object already exists while the enter-dungeon request is being resolved, and it dies
  when the player quits to the lobby (§7 rows 2 and 5).

So: **two gates, not one.**

```
InBreedBattle  -> BattleJsClass == "GamePlay/Battle/BattleBreed"       (per-room, C#)
InBreedRun     -> BattleBreedRun.SilentInstance != null                (whole run, JS)
```

`InBreedRun` is a superset of `InBreedBattle`: it turns on before the first battle
exists and covers the lobby-to-first-room transition (verified, §7).

## 7. Runtime verification

**Method.** A throwaway BepInEx plugin (`BbeeBreedProbe`, built outside this
repository and installed into `BepInEx/plugins`) that logs:

- Harmony postfixes on `SceneFight.CreateBattleBase`, `SceneFight.Exit`,
  `SceneFight.OnDestroy` (argument `BattleJsClass`, `HeroID`, `Stage`, result type);
- the active Unity scene name on change;
- a 1 Hz poll of `BattleBase.Cur`, `SceneFight.Instance.BattleBase`, `GameGlobal.IsReady`;
- a JS probe evaluated in every `JsEnv.jsEnvs` entry for
  `BattleBreedRun.SilentInstance`, `BattleBreedRun.modeId`,
  `BattleBreedRunBase.SilentInstance`, `BattleTeamBreedRun.SilentInstance`,
  `BattleCoopBreedRun.SilentInstance` and `DungeonUtil.GetSelfPlayerDungeon()`.

**Observed timeline** (one session; "present" = non-null):

| # | Scenario | Active scene | `BattleJsClass` | `BattleBreedRun.SilentInstance` | `DungeonUtil` | `modeId` |
|---|---|---|---|---|---|---|
| 1 | Main menu | `SceneLogin` | `null` | `null` | `null` | `null` |
| 2 | Enter-dungeon request resolved, still on `SceneLogin` | `SceneLogin` | `null` | **present** | present | 2 (`Master`) |
| 3 | Breed run, rest room `Rest/Passage_San` | `SceneFight` | `GamePlay/Battle/BattleBreed` | present | present | 2 |
| 4 | Breed run, stage `Stage01/111033` | `SceneFight` | `GamePlay/Battle/BattleBreed` | present | present | 2 |
| 5 | Quit to lobby | `SceneLobby` | `GamePlay/Battle/BattleLobby` | `null` | `null` | `null` |
| 6 | Back to main menu | `SceneLogin` | `null` | `null` | `null` | `null` |
| 7 | **Continue a run from a save file** | `SceneFight` | `GamePlay/Battle/BattleBreed` | present | present | 2 |

### Confirmed

1. **`SceneFight.CreateBattleBase` is the Breed entry funnel.** It fired exactly once
   per Breed battle with
   `jsClass="GamePlay/Battle/BattleBreed"`, `hero=100301`, `result=GamePlay.BattleBase`,
   for both a fresh run (rows 3–4) and a save-restore (row 7).
2. **The C# string is exact and unambiguous.** No other value was ever observed on
   `SceneFight`; the lobby uses `GamePlay/Battle/BattleLobby` and never goes through
   `SceneFight`.
3. **Leaving is edge-triggered too.** `SceneFight.Exit` → `SceneFight.OnDestroy` fired
   on every run exit, before the next scene was active.
4. **Restore-from-save needs no special case.** Row 7 went through the same
   `CreateBattleBase` with the same string, confirming §4.2.
5. **`BattleBreedRun.SilentInstance` is a strict superset of the battle signal.** It is
   already present while the enter-dungeon request is being resolved (row 2, still on
   `SceneLogin`, no battle yet) and disappears when the player quits to the lobby
   (row 5). That is exactly the "run scope" needed for location/item logic.
6. **`BattleBase.Cur` is not a battle-existence test.** In the lobby it is a live
   `BattleLobby` battle (row 5), not `null`. Compare the string, never the nullness.
7. **`modeId` is difficulty, not mode.** The probe run reported `2` = `Master`
   (matching `gen/pbdef.js`), which is also why `IsBreedEasyMode()` (`== 3`, `Easy`)
   was false. Do not gate the mod on it.
8. **Only one Puerts environment existed during the run** (`js0`), and no probe error
   was logged. The reference project reports multiple environments in some situations,
   so the JS signal stays documented as the fallback — but the multi-environment case
   was **not** exercised here.

### 7.1 Co-op Breed (runtime verified 2026-11-25)

**Method.** The same throwaway probe shape was rebuilt for
[#16](https://github.com/Magelon-png/BBEeArchipelagoMod/issues/16)
(`BbEeBreedProbe.dll`, built outside this repository and installed into
`BepInEx/plugins`; the owner chose a throwaway probe and a disposable vanilla save).
It logged the same C# hooks and JS signals, plus
`BattleCoopBreedRun.SilentInstance`, `BattleTeamBreedRun.SilentInstance`,
`BattleBreedRun.modeId`, `DungeonUtil.GetSelfPlayerDungeon()` and the
`Xlsx.GameFuncExclude` entry.

The Co-op / Team buttons are gated by
`QuestUtil.CheckExlcudeByAssignQuest("Open_PveTeamMatch")`: the live
`GameFuncExclude` row requires quest `6` to reach state `4` (`Reward`) on platforms
`1` and `2`, and hides both `BtnTeamPve` and `BtnCoopPve` until then. The tested save
already had quest `6` at `Reward` (`gate=false`, 12 finished quests), so the Co-op
button was visible without the probe's F6 bypass. The probe's `SupportDualMode` read
failed (`csharp` is not a global in that JS environment; use `require("csharp")`),
but the two-controller dual-input bind succeeded and the run started.

**Observed timeline** (one session, Co-op on Master; `modeId` is difficulty):

| # | Scenario | Active scene | `BattleJsClass` | `BattleBreedRun.SilentInstance` | `BattleBreedRunBase.SilentInstance` | `BattleCoopBreedRun.SilentInstance` | `DungeonUtil` |
|---|---|---|---|---|---|---|---|
| C1 | Co-op prep resolved, still in the lobby | `SceneLobby` | `GamePlay/Battle/BattleLobby` | `null` | **present** (`modeId=2`) | **present** | present (`STBreedDungeon`) |
| C2 | Co-op run, first battle | `SceneFight` | `GamePlay/Battle/BattleCoopBreed` | **`null`** | present (`modeId=2`) | present | present |
| C3 | Quit Co-op to the lobby | `SceneLobby` | `GamePlay/Battle/BattleLobby` | `null` | `null` | `null` | `null` |
| C4 | Individual run, next battle | `SceneFight` | `GamePlay/Battle/BattleBreed` | **present** (`modeId=2`) | present | `null` | present |

**Confirmed.**

1. **The C# gate is exact in Co-op.** `CreateBattleBase` fired with
   `class=GamePlay/Battle/BattleCoopBreed`, `hero=100301`, `stage=Stage01/2111079`,
   `result=GamePlay.BattleBase`. The recommended gate
   (`BattleJsClass == "GamePlay/Battle/BattleBreed"`) is therefore `false` in a
   Co-op battle.
2. **`BattleBreedRun.SilentInstance` is individual-only in practice.** Throughout the
   Co-op run it was `null`, while `BattleBreedRunBase.SilentInstance` was present and
   reported the same `modeId=2`.
3. **The run-scope signal started before the battle.** C1 (still in the lobby) already
   had the base and Co-op instances; the individual timeline behaves the same way
   (§7 row 2).
4. **No leak across Co-op → individual.** Quitting the Co-op run cleared the base and
   Co-op instances (C3). The subsequent individual run then reported
   `breed=true`, `coop=false`, `cls=BattleBreed` and
   `CreateBattleBase class=GamePlay/Battle/BattleBreed` (C4), so the Co-op signal did
   not survive into the individual run.
5. **`DungeonUtil.GetSelfPlayerDungeon()` is mode-agnostic.** It returned the Co-op
   dungeon (`STBreedDungeon`) in both C1 and C2; use the subclass getters or
   `BattleJsClass`, not this helper alone.
6. **`modeId` is still difficulty.** Co-op ran on `Master` (`2`), the same values as
   the individual session; do not gate the mod on it.
7. **Leaving is edge-triggered in Co-op too.** `SceneFight.Exit` and
   `SceneFight.OnDestroy` fired on quit, before the lobby was active.

Not covered: a Co-op clear/result path, save-restore inside Co-op, and the boss/final
room.

### 7.2 Team Breed (static-only; V1.1)

Team Breed needs online PvE matchmaking with a second player/account, so it could not
be exercised in this session. Its exclusion rests on the same static evidence:
`BattleTeamBreedRun` assigns `BattleBreedRunBase.s_instanceBase` (so the *base* getter
sees it) but keeps its own `s_instance` (so `BattleBreedRun.SilentInstance` does not),
and it uses `BattleJsClass == "GamePlay/Battle/BattleTeamBreed"`. The same probe logs
`BattleTeamBreedRun.SilentInstance` and `BattleBreedRunBase.SilentInstance`, so the
runtime check is cheap once a teammate is available; the verification is tracked by
[#48](https://github.com/Magelon-png/BBEeArchipelagoMod/issues/48) for V1.1.

Co-op/Team feature parity (checks, goal, DeathLink, traps/fillers/reborn/rarity and the
attribution model) is planned in
[Discovery 49](49-coop-team-parity.md).

### Not verified at runtime

- **Team Breed** (online matchmaking) — see §7.2 and #48.
- **`BattlePrepare`** (set by `BattlePrepareRun`) was never created in either session;
  entering from the main menu went straight to `SceneFight`. The "preparation room" in
  this flow is the lobby's `BattleLobby`, not `BattlePrepare`.

## 8. Pitfalls

1. **`BattleBreedRunBase.SilentInstance` is not individual-only.** Team and Co-op
   Breed assign the same `s_instanceBase`. Use `BattleBreedRun.SilentInstance`
   (subclass static) or `BattleJsClass`. Co-op was verified at runtime (§7.1); Team is
   static-only (§7.2).
2. **`EBreedDungeonMode` is not the game mode.** It is the run's difficulty
   (`None/Normal/Master/Easy/Expert`). The verified session ran on `Master` (`2`), so
   any check like `modeId == Easy` would silently disable the mod. Never gate on it.
3. **`BattleBase.Cur` survives the fight scene.** In the lobby it holds a
   `BattleLobby` battle, not `null`. Treat "not in a battle" as
   `BattleJsClass != "GamePlay/Battle/BattleBreed"`, never as `Cur == null`.
4. **"Pre-run" is not `BattlePrepare`.** In the verified flow the pre-run room is the
   lobby with `BattleJsClass == "GamePlay/Battle/BattleLobby"`. `BattlePrepare` exists
   in the code (`BattlePrepareRun`) but was not reached.
5. **Multiple Puerts environments are possible.** `JsEnv.jsEnvs` may hold several;
   during verification only one existed, so a JS probe must still iterate all of them
   and tolerate failures. This is the main reason the JS signal is the fallback and not
   the primary one.
6. **`SceneFight` is not synonymous with Breed.** Every fight-scene battle goes through
   `SceneFight.CreateBattleBase` (Explore, Tutorial, PvP random stage, ...), and
   `SceneLobby`, `SceneWait`, `ScenePvpBreed` declare the same method. The hook tells
   you *that* a battle started; only the `BattleJsClass` string tells you *which* mode.
7. **Do not patch `SceneFight.CreateBattleBase` to *replace* the battle.** The mod
   only needs to observe; mutating the context is unnecessary and risks breaking
   other modes.

## 9. Evidence index

C# (from `dlls/Assembly-CSharp.dll`, Il2CppInterop metadata):

| Symbol | Where |
|---|---|
| `GamePlay.BattleContextBase` | `Assembly-CSharp`, `GamePlay` |
| `SceneFight.CreateBattleBase(BattleContextBase)` | `Assembly-CSharp`, global namespace |
| `SceneFight.BattleBase`, `Exit()`, `OnDestroy()` | same |
| `GamePlay.BattleBase.Cur`, `.BattleContextBase` | `Assembly-CSharp`, `GamePlay` |
| `NOAH.Scene.ISceneBase<T>.Instance` (→ `SceneFight.Instance`) | `Assembly-CSharp` |
| `SceneLobby` / `SceneWait` / `ScenePvpBreed` also declare `CreateBattleBase` | `Assembly-CSharp` |
| `EBreedDungeonMode` (`None/Normal/Master/Easy/Expert` = `0..4`) | `Assembly-CSharp`, confirmed in `gen/pbdef.js` |
| `GameGlobal.IsReady` / `IsLoading` | `Assembly-CSharp`, global namespace |

JS (from the decrypted `js_dump`):

| Symbol | File |
|---|---|
| `BattleBreedRun`, `CreateInstance`, `DestroyInstance`, `Start`, `StartPrepareData`, `StartEnter`, `EnterPhaseStage`, `CreateBattle`, `Quit` | `gameplay/battlebreedrun/battlebreedrun.js` |
| `BattleBreedRunBase.SilentInstance`, `modeId`, `dungeon`, `currentPhase`, `currentStageIndex` | `gameplay/battlebreedrun/battlebreedrunbase.js` |
| `BattleCoopBreedRun.s_instance` (own static; base `s_instanceBase` shared) | `gameplay/battlecoopbreedrun/battlecoopbreedrun.js` |
| `BattleTeamBreedRun.s_instance` (own static; base `s_instanceBase` shared) | `gameplay/battleteambreedrun/battleteambreedrun.js` |
| `QuestUtil.CheckExlcudeByAssignQuest`, `Xlsx.GameFuncExclude` (`Open_PveTeamMatch` → quest 6 / `Reward`) | `gameplay/quest/questutil.js`, `gen/xlsx.js` |
| `BattleModule/ModuleEnterPrepare` (`BtnTeamPve` / `BtnCoopPve` visibility) | `gameplay/battle/battlemodule/moduleenterprepare.js` |
| `PveTeamMatchPrepareUI.debugMode` (solo-team debug flow) | `window/pvp/pveteammatchprepareui.js` |
| `BattlePrepareRun.Start` / `CreateBattle` (`BattlePrepare`) | `gameplay/battlebreedprepare/battlepreparerun.js` |
| `BattlePreloader.LoadBattleEx` → `SceneFight.CreateBattleBase` | `gameplay/battle/battlepreloader.js` |
| `BreedPrepareUI` → `ApiBreedDungeonEnter` → `StartPrepareData` | `window/breedprepareui.js` |
| `DungeonUtil.GetSelfPlayerDungeon` | `core/dungeonutil.js` |
| `BattleJs.Instance.BattleClassName` (game's own dispatcher) | `gameplay/battle/battlejs.js` |
| `IsBreedEasyMode` (`BattleBreedRunBase.SilentInstance?.modeId == 3`) | `gameplay/battle/battlejsexterncall.js` |
