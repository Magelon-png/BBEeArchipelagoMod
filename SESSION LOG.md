# SESSION LOG

Project memory for **BBEeArchipelagoMod** — BlazBlue Entropy Effect Archipelago mod.

Rules:

- One entry per milestone / GitHub issue, not per prompt.
- Explain the **why** (decisions, trade-offs, discoveries), not the **what**.
- Never include personal or sensitive information (paths belong in `CONFIG.md`).
- Newest entry on top.

---

## 2026-11-21 — Issue #2: Discovery — detect Breed mode

### Why discovery-first

The mod must only act inside Breed (individual runs). Every other V1 feature
(locations, items, traps, DeathLink) is meaningless or harmful in the wrong mode, so
the mode gate has to be settled before any hook work starts. It also forced us to
answer a question that shapes the whole architecture: **where does this game's logic
actually live?**

### Decision: treat the game as a JS codebase, not a C# one

The game is Unity IL2CPP with **Puerts/V8**: gameplay logic (dungeon flow, potential
offers, run state) is TypeScript compiled to JS, and the C# side is mostly a bridge
for rendering, assets, input and scene management. The JS modules are NOAH-encrypted
inside the asset bundles, so they can only be read through the game's own
`Js.RuntimeLoader.ReadFile`.

Consequence: `dlls/` (Il2CppInterop dummies) gives types/members/enum values but no
method bodies, so C# analysis can find *hook targets* but never *behaviour*.
Behaviour questions must be answered from `js_dump`. We therefore keep both sources
in the loop and document which one answered which question.

### Discovery: Breed is identified by a string, not by an enum

There is no "current game mode" singleton. Every mode ships its own JS battle script,
and the mode is transferred to the fight scene as a **string** in
`GamePlay.BattleContextBase.BattleJsClass` (`"GamePlay/Battle/BattleBreed"`,
`"GamePlay/Battle/BattleTeamBreed"`, `"GamePlay/Battle/BattleExplore"`, ...).

Chosen detection: a Harmony postfix on
`SceneFight.CreateBattleBase(BattleContextBase)` — the single funnel through which
every battle scene of every mode is created — comparing `BattleJsClass`.

Why not the alternatives:

- **Scene name**: all fights share one Unity scene (`SceneFight`); the mode lives only
  in the context data.
- **`BattleBreedRunBase.SilentInstance` (JS)**: shared with `BattleTeamBreedRun` and
  `BattleCoopBreedRun` — it cannot express "individual only".
- **`EBreedDungeonMode`**: this is the run *difficulty*
  (`None/Normal/Master/Easy/Expert`), a misleadingly-named trap that would silently
  mis-gate the mod.

### Decision: two gates, not one

`BattleJsClass` answers "is this battle a Breed battle" (per room), while
`BattleBreedRun.SilentInstance` answers "is a Breed run in progress" (includes the
preparation room, which uses `BattleJsClass == "GamePlay/Battle/BattlePrepare"`).

Both are needed: location/item logic wants the run scope, while anything that touches
the live battle wants the battle scope. Documented as `InBreedRun ⊃ InBreedBattle`.

### Cost avoided

Because `BattleJsClass` is reachable from pure C#, the mode gate needs **no Puerts
interop at plugin load time** and is immune to the multi-`JsEnv` problem reported by
the reference project.

### Verified in-game (and what the runtime contradicted)

A throwaway probe plugin was built outside the repo, installed in `BepInEx/plugins`
and used for one session (menu → fresh run → quit → restore from save). Results are in
§7 of the discovery doc. Three static assumptions were wrong or incomplete, and this
is why the runtime pass was worth it:

1. **`BattleBase.Cur` is not null outside a battle.** In the lobby it holds a
   `BattleLobby` battle. Any "not in a battle" check based on nullness would have
   silently kept the mod active in the lobby. The gate must compare the string.
2. **`SceneFight.CreateBattleBase` is not the only `CreateBattleBase`, and `SceneFight`
   is not synonymous with Breed.** `SceneLobby`, `SceneWait` and `ScenePvpBreed`
   declare it too, and every fight-scene battle (Explore, Tutorial, PvP random stage)
   goes through `SceneFight` as well. The hook only says *that* a battle started; only
   the `BattleJsClass` string says *which* mode. Hooking `SceneFight` is still the
   correct scope, since individual Breed never originates elsewhere.
3. **The run singleton is a superset of the battle signal,** and it exists before the
   first battle is created (while the enter-dungeon request is resolved). So the
   two-gate design is justified by measurement, not by theory: `InBreedRun ⊃
   InBreedBattle`.

Also worth remembering: `modeId` reported `2` (`Master`) during the test, which
confirms it is the run difficulty and not the mode — a check like `modeId == Easy`
would have disabled the mod outright.

### Not verified

Team and Co-op Breed were not unlocked on the test profile. Their exclusion is
therefore static-only (`BattleTeamBreedRun`/`BattleCoopBreedRun` set
`BattleBreedRunBase.s_instanceBase` but keep their own `s_instance`, and use distinct
`BattleJsClass` values). If a future issue needs certainty there, re-run the probe with
those modes available.
