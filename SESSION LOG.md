# SESSION LOG

Project memory for **BBEeArchipelagoMod** — BlazBlue Entropy Effect Archipelago mod.

Rules:

- One entry per milestone / GitHub issue, not per prompt.
- Explain the **why** (decisions, trade-offs, discoveries), not the **what**.
- Never include personal or sensitive information (paths belong in `CONFIG.md`).
- Newest entry on top.

---

## 2026-11-22 — Issue #4: The tutorial is the first guide, not a mode

### Decision: the tutorial flag is guide progress, not a tutorial record

There is no `TutorialCompleted` boolean. The scripted battle (`BattleTutorial`, fixed hero
`102901`) is the first entry of the **guide** system, and the login gate
(`Login.enterLobbyAct91Plot`) reads `GuideManager.GetGuideProgByIndex("GuideNewbie")`.
The authoritative flag is therefore `ModelTutorial.tutorialSteps["GuideNewbie"] = 1` in
the slot save (`SMPlayerTutorial`). The guide row is `GuideOpen` id `BreedNewbie`, which
is deliberately unopenable: `openEvent=[]`, `openUi=""`, and `reqs` is a
`BreedFinishCount >= 99999` sentinel. It exists only so the login gate has a progress key.

We also found `customData["NewbieTutorial"]` (a `STClientCustomData` map entry, JSON text
`"true"`), but it is **write-only**: no JS or C# reader in this build. It is a mirror kept
for consistency with `SkipTutorial`/`NewbieTutorialEnd` and the archive-delete reset, not
a gate. The design must not rely on it.

### Decision: mark complete at login, not in the battle

`Login.StartGame` loads the save before `OnLoginSuccess`, and `OnLoginSuccess` awaits
`GuideManager.GetStatusFromServer()` **before** `enterLobbyAct91Plot`. A postfix on
`GuideManager.prototype.GetStatusFromServer` is the only seam that is both late enough
(the progress map is loaded) and early enough (the gate has not run). Patching the
prototype at boot covers the first login; patching an instance after the fact would not.

A C#/offline-save write was rejected: the model is a JS `DataSaveWrapper`, and hand-writing
an LZ4-framed protobuf slot the game did not produce is fragile. The mod already needs JS
bridges for zones (discovery 07), so this adds no new dependency.

### Decision: mirror `BattleTutorial.SkipTutorial`, not just the flag

The in-game Skip button (added by the "players can now choose to skip the new-player
tutorial" patch) is the supported skip path. It does three things: set `GuideNewbie=1`,
set `NewbieTutorial=true`, and call
`TaskUtil.CheckTask(ETaskScope.All, ETaskType.FinishNewbieTutorial, 1)` from
`QuitToLobby`. The login bypass branch does **not** run the task check, so raw flag writing
would leave the tutorial achievement locked. Runtime data showed exactly one side effect:
`AchievementConf` id `9101` (`type=156`, maxProgress 1, `xboxId=2`, PS true). There is no
`TaskConf` row of that type and `GuideOpenRewardConf` is empty, so nothing else is granted.

### Pitfall found: `FinishSteps` replaces the whole map

`ModelTutorial.FinishSteps(finishSteps, res)` assigns
`this.data.tutorialSteps = DeepCopy(finishSteps)` — it does not merge. The game only ever
posts the full `CurProgs` map (`ForceSendStatus`), so a partial post such as
`{GuideNewbie:1}` would erase every other guide's progress. The implementation must use
`SetAndSendGuideProg` (which posts all of `CurProgs`), never a hand-built partial map.

### Decision: do not touch `stdTryTimes`

The tutorial is also naturally suppressed once `stdTryTimes >= 1`, because the gate checks
`ContentUnlockConf` tag `91Newbie_StdDungeonTimes<1` (type 27 `StdDungeonTimes < 1`). But
that is a run statistic, not the tutorial flag. Skipping the tutorial leaves the first
Normal run on the newbie dungeon `1000` (`BreedPrepareUI` selects the `newbie` tag while
`stdTryTimes < 1`), which is exactly what vanilla does after the tutorial win. Faking the
run count would corrupt stats for no benefit.

### Console data inconsistency recorded

The console code reads/writes `GuideNewbieConsole`, but the `BreedNewbieConsole`
`GuideOpen` row has `progIndex = "GuideNewbie"`; no row uses `GuideNewbieConsole`. Since
V1 is PC-only, this is documented and deferred.

### Verification choice: read-only probe

The user chose a read-only probe. It confirmed the live completed state
(`GuideNewbie=1`, `NewbieTutorial="true"`, `stdTryTimes=8`), the table contents (103
guides, empty reward table, 356 tasks, 95 achievements, 479 content unlocks, newbie
dungeons `1000`/`3000`) and the pre-login/post-login seam. The skip write itself was
deliberately **not** exercised on the vanilla save during the exploration phase; it was
validated separately by the POC on a new save (below).
One probe bug: the `IsUnlock` replay used `U.ContentUnlockUtil` instead of the module
export, so the runtime unlock value was `undefined`; the unlock was derived from the
`ContentUnlockConf` row and `stdTryTimes` instead. The probe DLL was removed afterwards.

### Validation: the skip works on a new save

A throwaway POC (`BbEeTutorialSkipPoc`, outside the repo) installed the
`GetStatusFromServer` postfix at boot and ran the three writes only when
`GuideNewbie < 1`. On a brand-new save it logged `install=patched`, then
`skipped|before=0|after=1|steps=1|curProg=1|battleStarted=false|error=`; the user
confirmed the game landed in the lobby with no tutorial. This proves the seam, that the
tutorial battle is never created (the `CreateTutorialBattle` wrapper never fired), and
that the flags persist in the new save. The POC was removed afterwards.

The read-only probe choice still stands for the exploration phase: it established the
flags and tables without touching the vanilla save, and the POC was the deliberate,
reversible write test on a new slot.

---

## 2026-11-22 — Issue #7: Zone completion is a run phase, not a save record

### Decision: "zone" = run phase (depth level)

The game has no "zone" concept. A Breed run is a sequence of phases ("depth levels"),
each with a theme, rooms and a boss. The player-facing UI literally says
`Depth Level-NN`. The V1 plan's "10 zones per character" was a pre-discovery guess and
did not match the game: a single run has `maxPhase` 4 (Normal), 5 (Master) or 6 (Expert),
so the union is **6 depth zones per character**. We corrected the V1 milestone to 6 and
use `phaseIndex` (1–6) as the zone id; the theme stays metadata. Zones 5 and 6 are
gated by Master and Expert respectively.

### Decision: completion is detected on the reward, not on the boss kill

The first probe session showed the phase flag going from
`roomFinished=true, roomRewarded=false, finished=false` to `finished=true` only after the
reward was picked. `RequestFinishStageData` never reports `phaseFinished` for a
reward-gated last room, because the server only sets it once the room is `rewarded`.
Wrapping only the room-finish call would therefore miss every depth whose boss offers a
reward — which is all of them in practice. The recommended hooks are
`RequestFinishStageData` **and** `RequestSelectBlessReward`, with
`RequestEnterNextPhase` as a confirmation edge.

### Decision: no save-based reconstruction

`STBreedDungeonRecord` only keeps per-dungeon and per-actor aggregates. There is no
"character X cleared depth N" entry, and the previous phase object is scrubbed
(`phaseIndex/theme/finished = null`) as soon as the next phase opens. This killed the
alternative design of reading completion from the save after the fact; the mod must
persist the AP check itself and reconcile only by adoption at run entry.

### Verification lesson: named vs default JS exports

The first probe resolved `BattleBreedRunUtil` as `module.default`, but the module exports
it as a named symbol (`exports.BattleBreedRunUtil`). The wrappers silently did not install
(`patch: ok:FinishStageData,Quit`), which is why a probe must log the list of wrappers it
actually installed, not just "patch installed". The corrected probe verified the exact
order: `ServerGetReward` → `SelectReward` (client flag flips) → `ServerEnterPhase` →
`EnterNextPhase`, and confirmed that death (`Quit(mode=2)`) produces no completion.

### Not verified

Restore adoption (run reloaded with an already-finished current phase), the final depth
(`Quit(WinQuit)` / `Phase6FinalQuit`), and Team/Co-op exclusion remain reasoned from code
only. They are listed as open items in the discovery's §10.

---

## 2026-11-21 — Issue #6: Save isolation MVP validated (POC removed)

### Why an MVP in the main plugin instead of a probe

The discovery had proven the mechanism on a throwaway probe, but not that the game's real
login/save/reload flow behaves when the namespace is active. The acceptance criteria were
about what the *player* sees, so the smallest production-shaped implementation was put in
the actual plugin: two Harmony prefixes, one namespace constant, one config switch.

The MVP deliberately does **not** include the sidecar, per-slot provenance or the
last-known-good copy yet. It answers one question only: can the vanilla and AP save trees
be made mutually invisible without breaking either? Anything that mutates progression
must not be built on an unproven storage layer.

### Result

* Installed: all 10 save slots empty, new run wrote `Ap/Save/1`, vanilla files
  byte-identical. `Settings/` still shared, as intended.
* DLL removed: the usual save came back and the game wrote to it; `Ap/` untouched.
* Both criteria confirmed by the user, not just by file inspection.

### Decisions worth remembering

1. **The mode is a boot-time config, not a runtime toggle.** The prefix is registered in
   `BasePlugin.Load()`, before `TsConfigDataManager.Start` reads `PlayerData` and
   `Save/CloudData`. A toggle would split in-memory state across two namespaces.
2. **Bootstrap is lazy but deterministic.** The first path lookup calls
   `TryGetAccountWritablePath("")` (never rewritten) and creates `Ap/Save`, `Ap/Backup`,
   `Ap/ColdBackup`. This avoids composing the platform/account path in the mod and avoids
   depending on `TryMake` semantics.
3. **`Settings/` stays vanilla.** Only `Save/`, `Backup/`, `ColdBackup/`, `Debug/` and
   `PlayerData` are rewritten. Settings are account-scoped but not progression.
4. **The plugin was left uninstalled** after validation so the user's vanilla game works;
   re-enabling is a DLL copy, which also makes the "installed vs removed" acceptance
   trivial to reproduce.

### The POC was removed from the code

The MVP lived in `SaveIsolation.cs` plus the plugin wiring only long enough to run the
acceptance test. It was deleted afterwards (the plugin is back to the stub and the csproj
to its original references) so the repository stays at the discovery stage: the
implementation gets its own issue and starts clean. The measured behaviour is preserved in
discovery 06 §7.1, including the exact hook shape (§3.3) and bootstrap (§4.2), so the POC
can be recreated from the document without re-running the investigation.

The `<account>/Ap` tree created during the test was left on disk; it is inert while the
plugin is not installed.

### Follow-ups recorded in discovery 06 §6/§7.1

Session sidecar, per-slot provenance, last-known-good copy, and a re-check of
`Ap/Save/Backup` after a normal exit (the async cloud copy was missing once).

## 2026-11-21 — Issue #6: Discovery — separate Archipelago saves

### Why a namespace and not a reserved slot

Reserving a vanilla slot (e.g. slot 10) would still expose the AP save to vanilla: the
player can select it, overwrite it, delete it, or load it after disabling the mod. The
goal is that neither side can even *see* the other, so the decision was to move the whole
save tree to a different directory instead of sharing the slot table.

The save system made this cheap: every path is produced by two static helpers
(`AssetManagerBase.TryGetAccountWritablePath` / `TryMakeAccountWritablePath`) from a
small set of relative keys (`Save/…`, `Backup/…`, `ColdBackup/…`, `Debug/…`,
`PlayerData`, `Save/CloudData`). Prepending `Ap/` to those keys isolates slots, backups,
cold backups and the active-slot marker in one place.

### Why C# and not a JS patch

`ArchiveEnv` (JS) builds the paths, but `TsConfigDataManager` (also JS) calls the same two
C# statics, and `SettingsManager` calls them from C# before the JS environments are
guaranteed to exist. A Harmony prefix installed in `BasePlugin.Load()` is active before
the first lookup (verified) and is independent of the multi-`JsEnv` problem from issue
#2. The prefix rewrites the *relative key* and lets the original run: it preserves the
`false` result the method returns before the account is resolved, and avoids rebuilding
platform-specific absolute paths.

### Discoveries that shaped the design

1. **The save has no version field.** It is a plain protobuf `DataSave`; compatibility
   relies on merge-by-model-name and `Initialize()` for missing models. Renamed models
   are silently dropped. The mod therefore records the game version in its own sidecar
   and keeps a pre-update copy instead of pretending the game can detect a mismatch.
2. **A corrupt slot is "a new save" to `ServerModel.Load`.** `ArchiveIO.LoadFromFile`
   returns `null` on decode errors, so the game would start fresh and overwrite on the
   next autosave. `ArchiveStrategy.ValidateArchive()` at login is the only guard; the AP
   namespace inherits it but should not rely on it alone.
3. **`PlayerData` holds `ActiveArchive` and lives outside the slot files.** Redirecting it
   is required for the two modes to remember different active slots; the cost is that
   AP mode has its own agreement/update-log state (shown once).
4. **`Settings/` goes through the same helpers.** A blanket redirect would move user
   settings too, and that key is resolved before the account is ready (returns `false`).
   Hence an explicit allowlist.
5. **Steam Auto-Cloud only tracks `Save/`.** AP saves under `Ap/` are local-only; this is
   a deliberate trade-off (vanilla cloud safety) and must be in the user docs.
6. **The game ships its own save↔JSON tooling** (`ArchiveDebug.DeserializeArchive` /
   `SerializeArchive`) — future save experiments do not need a custom protobuf decoder.

### Verification

A throwaway probe (built outside the repo, removed afterwards) logged every path lookup
and save write, decoded a real slot offline (LZ4 frame → `DataSave`, 30 models), and
proved both hook variants with one-shot rewrites that never ran while the game was
saving. Also confirmed that `TryGet` resolves paths that do not exist yet, so the rewrite
works on a fresh namespace.

### Not verified

End-to-end AP-mode session (write, quit, reload) and the game's export/import service on
an AP save. Both are listed as open items in the discovery's §7 and are implementation
tasks, not blockers for the design.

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
