# STATUS

_Last updated: 2026-11-22 — issue #21 completed (DLC entitlement discovery)_

## Now

**Issue #21 — DLC ownership and unusable characters: DONE (discovery, runtime-verified).**

Deliverable: [`docs/discovery/21-dlc-entitlement.md`](docs/discovery/21-dlc-entitlement.md)
— entitlement API, DLC→character table, every enforcement point, runtime probe results and
the recommended early-warning flow.

Key results (static analysis + read-only Steam probe):

1. **Entitlement API is `SdkManager.IsDlcInstalled(ulong)`.** JS calls it through
   `ContentUnlockUtil` for `EResourceUnlockType.Dlc = 4`; on Steam it is the Steamworks
   `BIsDlcInstalled` check (owned **and installed**). `U.GetActorDLCId` picks the platform
   id from `BaseActorConf`.
2. **Four PC DLC characters**, each with its own pack: Rachel `100401` (Steam `3085820`),
   Hazama `101401` (`3422870`), Bullet `102201` (`3681910`), Naoto `103101` (`4212180`).
   WeGame ids and Taptap ids are in the doc; the Steam ids were confirmed against the
   store.
3. **`lockByDlc` is not "DLC missing"** — it only marks a DLC actor and is true even when
   the pack is installed. The missing-DLC signal is `ActorUtil.IsDlcLock(actorId)` or
   `!SdkManager.IsDlcInstalled(GetActorDLCId(actorId))`.
4. **`CheckActor` is the save enforcement.** It auto-grants every installed DLC character
   at login (`needInit=true`) and deletes an owned actor whose pack is missing. If that
   actor is the active run, the run is cleared. The probe confirmed Rachel/Hazama/Bullet
   owned and Naoto DLC-locked (`isDlcLock=true`).
5. **Run entry is a hard gate.** `BreedDungeonEnter`, Boss Rush and Challenge return
   `EErrorCode.Dlclimit = 650` for an actor whose content tag is locked. Force-granting the
   actor does not let the run start.
6. **`ApiResourceConvert` has no DLC check**; only the hero-select UI refuses
   (`CheckCanUnlock` / `lockByDlc`). A direct `ChangeBaseActor`/`AddResource` bypasses the
   UI and is revoked at login or rejected at run entry.
7. **The check can be read-only and early.** `SdkManager` is initialized at the title
   screen; with `slot_data` carrying `characters` / `starting_character` /
   `dlc_characters`, the mod can block before the AP save is created. The AP world can only
   validate a declared `dlc_owned` list at generation time; the mod is the authority.
8. **A missing starting DLC is an immediate block**; a missing character item can make the
   seed unwinnable, and uninstalling a pack can clear an in-progress run. Default should be
   a blocking warning, not a toast.

The probe (`BbEeDlcProbe`) was removed; `BepInEx/plugins` is empty again. Output stayed
outside the repo.

### Previously — issue #19: unlock game features without story progress (DONE)

Deliverable: [`docs/discovery/19-unlock-game-features.md`](docs/discovery/19-unlock-game-features.md)
— gate inventory, lobby table, quest/dialogue traps, character economy audit, re-derive
matrix, validation results and implementation checklist.

Key results (static analysis + read-only probe + write MVP):

1. **The Breed loop needs no story unlock.** Runs, save slots, the character menu, the
   potential selection and Normal/Master modes do not read quest or dialogue state. The
   only fresh-save lobby locks are `F02R` (newbie-side bounds), `F1_2Achievement` (camera
   region) and `PlotFragmentLock` (story boxes). The run entrance, mode pedestal and prep
   teleporter are on the reachable side of the `F02R` clamp (x ≥ -9.5; they are at
   x ≈ 32/20/151).
2. **The fully open lobby variant was validated.** On a 0-run save the MVP skipped the
   tutorial, wrote the main chain 1–8/61 plus quest 2000 as `Reward` **directly** (no
   `HandIn`), finished dialogue 30000, refreshed the client quest DB, patched the pedestal
   gate, and reached `LockParts=[]`, `LockPlotFragment=false`. The user confirmed the
   station, run/prep, character selection, potential selection and pedestal worked.
3. **No AP item was granted.** `Item 4001` stayed 0; the MVP did not hand out analyzers or
   story rewards. The test save already owned 3 actors (not character-empty), so the
   Hibiki-grant branch was not exercised.
4. **The real conflict is the character economy.** Characters are bought with
   `Item 4001` (default), `4091` (ICEY) or `4092` (Prisoner) via the prep-room
   `ApiResourceConvert` path. Ten quests award `4001`; no quest/task reward grants a
   `BaseActor`. #5 must supply the starting character and #3 must block the conversion.
5. **`LobbySwitchConfig` has 12 PC rows**; two are dead (missing guide ids), and
   `EnterBreedLock`/`HeatSystemUnlock`/`LockHeat` are unused. The floor-2 elevator is gated
   by `elevator2fRequireTask = "8_3|8_4"` (quest 8).
6. **Quest flags are fragile**: `Finished` is demoted on load if targets are unmet;
   `CheckQuestStatus` auto-hand-ins earlier main quests; `QuestDebug` is a no-op on PC;
   `FinishAllDialogue` is all-or-nothing. The MVP avoided the cascade by writing the chain
   in order to `Reward`.
7. **Boot-time implementation traps**: the client quest DB is fetched before
   `GetStatusFromServer` (call `QuestNetWorkHandler.GetQuests()` after writes);
   `ManualSave` is `TsDataSaveManager.Instance.ManualSave()` (not the class); a
   server-side character grant needs `ResourceChange.RC.UpdateChanges`; the pedestal needs
   the `GetTotalBreedTimes` patch, not a fake run record.
8. **No completed-save path**: `CreateInitDataSave` is empty; `InheritArchive` copies
   progression (including characters); `gameFinished`/`newGameRound` are dead fields.

The MVP and probe were removed; `BepInEx/plugins` is clean again. Persistence across a
relaunch was not explicitly re-tested (autosave rewrote slot 2 after the MVP).

## Done recently

- **#21 — DLC entitlement** (discovery, runtime-verified): [`docs/discovery/21-dlc-entitlement.md`](docs/discovery/21-dlc-entitlement.md)
  — `SdkManager.IsDlcInstalled`, four DLC characters, `CheckActor` grant/revoke,
  `Dlclimit` run gate, blocking early-warning flow.
- **#19 — story-free unlock** (discovery + MVP): [`docs/discovery/19-unlock-game-features.md`](docs/discovery/19-unlock-game-features.md)
  — Breed loop is story-free; fully open lobby validated with targeted `Reward` writes;
  character-currency audit.
- **#4 — tutorial handling** (discovery): [`docs/discovery/04-tutorial-skip.md`](docs/discovery/04-tutorial-skip.md)
  — flags, login gate, supported skip, achievement 9101.
- **#7 — zone completion** (closed via PR #25): [`docs/discovery/07-zone-completion.md`](docs/discovery/07-zone-completion.md)
  — zone = run phase, completion on `curPhaseInfo.finished`, 6 depth zones per character.
- **#6 — save isolation** (discovery + MVP): [`docs/discovery/06-save-isolation.md`](docs/discovery/06-save-isolation.md)
- **#2 — Breed mode detection** (discovery): [`docs/discovery/02-breed-mode-detection.md`](docs/discovery/02-breed-mode-detection.md)

## Next

1. Validate the discoveries 02/04/06/07/19/21, then pick the next discovery issue:
   - #9 — detect when a run is completed successfully
   - #8 — detect when a boss is defeated
   Both build on the run/phase lifecycle from discoveries 02 and 07.
2. Create the zone-location implementation issue from discovery 07 §13: JS wrappers,
   baseline/adopt, poll fallback, AP-state dedupe (6 zones per character, depth 1–6).
3. Create the tutorial-skip implementation issue from discovery 04 §12: postfix on
   `GuideManager.GetStatusFromServer`, mirror `BattleTutorial.SkipTutorial`, grant
   achievement 9101.
4. Create the V1 bootstrap implementation issue from discovery 19 §5.5/§11: choose
   minimal vs fully-open variant, tutorial skip, targeted quest/dialogue writes,
   `GetQuests` refresh, starting character + `RC.UpdateChanges`, pedestal patch,
   `ManualSave`, and fresh-save acceptance (coordinate with #3/#5/#20/#21).

## Later

- Character / potential application (#3, #11)
- DLC validation at connect + `slot_data` contract (#21 implementation)
- Victory condition (#10), DeathLink (#12), traps (#13), in-game UI (#14)
- Hibiki default unlock (#5)
- Save-isolation implementation from discovery 06 §6

## Fast context retrieval

| What | Where |
|---|---|
| Machine-specific paths | `CONFIG.md` (**never commit**) |
| Project memory / decisions | `SESSION LOG.md` |
| V1 scope | `docs/V1 milestones.md` |
| Breed mode discovery | `docs/discovery/02-breed-mode-detection.md` |
| Tutorial flags / skip | `docs/discovery/04-tutorial-skip.md` |
| Save format / isolation | `docs/discovery/06-save-isolation.md` |
| Zone completion / phases | `docs/discovery/07-zone-completion.md` |
| Story-free unlock / character economy | `docs/discovery/19-unlock-game-features.md` |
| DLC entitlement / unusable DLC characters | `docs/discovery/21-dlc-entitlement.md` |
| Game IL2CPP assemblies | `dlls/` (151 dummies, metadata only, no method bodies) |
| Decrypted game JS | `<game>/BepInEx/config/BBEntropyEffectMinimalRepro/js_dump/` (1,034 modules) |
| Reference material | external `BBEntropyEffectPlugin` checkout — local path in `CONFIG.md` |

### Key technical facts (short version)

- Engine: Unity IL2CPP + Puerts/V8. Game logic is **JavaScript**, not C#.
- The JS is NOAH-encrypted; it can only be read through the game's own
  `Js.RuntimeLoader.ReadFile`, hence the `js_dump` folder.
- The C# assemblies in `dlls/` are Il2CppInterop dummies: full type/member/enum
  metadata, no method bodies. They are enough to find types and hook targets, **not**
  behaviour.
- `BattleJsClass` (`GamePlay.BattleContextBase`) is the game's own string enum of
  battle modes and is the cheapest reliable mode signal.
- Puerts may run several environments (`JsEnv.jsEnvs`). In the verification sessions
  only one of them exposed the game modules, so a JS probe must iterate all of them.
- Save slot files have **no version field**; a corrupt/missing slot is treated as a new
  save by `ServerModel.Load` after `ArchiveStrategy.ValidateArchive` had its chance to
  restore a backup.
- A Breed run is a sequence of phases ("depth levels"); `phaseIndex` is the depth id and
  `phase.finished` is the zone signal. Older phase objects are scrubbed when the next
  phase opens.
- `BattleBreedRunUtil` is a **named export** (`exports.BattleBreedRunUtil`), not a
  default export; a JS wrapper that resolves `.default` silently does nothing.
- Lobby gating is data-driven (`LobbySwitchConfig` → `GuideUtils.GetGuideLockStatus` →
  `BattleLobbyLockSwitch`); `EnterBreedLock`/`HeatSystemUnlock` are unused in this build.
- Characters are unlocked with `Item 4001`/`4091`/`4092` in the prep-room hero select, not
  by story flags; `CheckActor` re-derives DLC actors on login, **auto-grants** installed DLC
  characters and **revokes** them (and clears their active run) when the pack is missing.
- DLC ownership is `SdkManager.IsDlcInstalled(ulong)`; `U.GetActorDLCId(actorId)` picks the
  platform id from `BaseActorConf`. `lockByDlc` only means "DLC actor", not "DLC missing";
  use `ActorUtil.IsDlcLock` or `IsDlcInstalled`. Run entry rejects locked actors with
  `EErrorCode.Dlclimit = 650`.
- Quest `Reward` is stable across login; quest `Finished` can be demoted, and
  `CheckQuestStatus` auto-hand-ins earlier main quests (with rewards). Write the chain in
  order to `Reward` to avoid the cascade.
- At the `GetStatusFromServer` seam the client quest DB is already loaded: after a quest
  write, call `QuestNetWorkHandler.GetQuests()` before the lobby is created.
- `TsDataSaveManager.ManualSave` is an instance method (`Instance.ManualSave()`); a
  server-side character grant needs `ResourceChange.RC.UpdateChanges(list)` for
  `DB.BaseActor`; the mode pedestal needs the `GuideUtils.GetTotalBreedTimes` gate patch.
