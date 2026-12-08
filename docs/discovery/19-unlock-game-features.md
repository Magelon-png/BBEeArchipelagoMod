# Discovery 19 — Unlock game features without story progress

> Issue: [Magelon-png/BBEeArchipelagoMod#19](https://github.com/Magelon-png/BBEeArchipelagoMod/issues/19)
>
> Goal: determine how the mod can put a save into a state where every game feature needed
> by V1 is usable without the player having to play through the story, quests or dialogue,
> while keeping the randomized content (characters, potential lines) item-controlled.
>
> Status: **done** — the gating systems were mapped from the JS dump, the actual gate rows
> were dumped with a read-only in-game probe (§4), and a throwaway MVP validated a 0-run
> save end to end (§4.7). The core finding is that the **Breed loop is story-free**: runs,
> save slots, the character menu, the potential selection and Normal/Master do not read
> story state. Opening the **whole station** is optional and needs only a small, targeted
> story write; that variant was validated by the MVP.

## 0. Answers at a glance

| Issue question | Answer |
|---|---|
| What does the game gate behind story/quest progress that V1 actually needs? | **Nothing in the Breed loop.** Runs, save slots, the character menu, the potential selection and the Normal/Master difficulty path do not read quest or dialogue state. The only fresh-save story locks in the lobby are `F02R` (playable bounds), `F1_2Achievement` (camera region) and `PlotFragmentLock` (story drop boxes); the run entrance and the mode pedestal are on the unlocked side of `F02R` (§4.4). If the product wants the **whole station** open, the minimal targeted writes in §5.5 were validated by the MVP (§4.7). |
| Where are those gates stored? | Two data-driven systems in the slot save: `ModelQuest` (`SMPlayerQuest`) and `ModelPlotDialogue` (`SMPlayerPlotDialogue`), plus `ModelTutorial` (guide progress, discovery 04), `ModelPlayer`/`STPlayerBase` and the `ModelPlayerNew*` split models (characters, heat, records). The gate *rules* are xlsx tables (`LobbySwitchConfig`, `QuestConf`, `PlotDialogueConf`, `ContentUnlockConf`, `Misc`), not code. |
| Which flags are boolean "done" gates and which are counters/sequences? | Boolean: dialogue `finished`, quest `Reward` (terminal), `baseInfo.isStage3bUnlock` (latched), `DataSave.finalBossPass`. Counters/sequences: `heatRecord`, `stdTryTimes`/`tryTimes`, `availableMode`, `resTag`, `counterpartCount`, `groupFinishCount`, `quest.progress[]`. Setting counters has side effects (first dungeon, tutorial, expert unlock, 3B, achievements). |
| Can the game be driven through its own completion path instead of force-setting flags? Which is safer? | `ModelQuest.HandIn` is the game's path, but it **grants the reward list** — including `Item 4001`, the character-unlock currency. `ModelPlotDialogue.FinishAllDialogue()` is real (the GM "skip life" button uses it), but its quest half (`QuestDebug`) is **stripped on PC**. Driving through `HandIn` is therefore *less* safe for an AP save than not writing story at all. |
| What breaks if dialogue/quest flags are set without the content being seen? | Forced `Finished` quests are demoted to `InProgress` on the next login when their targets are unmet; forcing a late main quest makes `CheckQuestStatus` auto-hand-in every earlier main quest (with rewards); `HandIn` hands out 4001 analyzers; `FinishAllDialogue` marks all 312 dialogues (including console ones) and can be partially undone by the mutex cleanup; `CheckTask`/`FinishTargetTask` fire global achievements. See §7. |
| Does the game re-lock or re-derive gates on load, or is the save authoritative? | Mixed. Finished flags and packs persist, but availability is re-derived every login: quest `Unlock` states, dialogue availability, tasks, DLC/special actors (`CheckActor` can **revoke**), modes (`InitDungeonMode`), master heat (`FixModeHeat`), 3B latch and quest-reward crystals. `Reward` quests are stable; `Finished` ones are not. See §6. |
| Which unlocks must **not** be granted here because they are AP items? | All 17 base actors (characters) and all potential lines. Characters are unlocked with the `Prototype Analyzer` currency (`Item 4001`) or the special items `4091`/`4092`; no quest or task rewards grant a `BaseActor`, but ten quests grant `4001`. Potential lines are not grantable by any resource at all. See §3.2 and §5.3. |
| Is there a single "new game plus"/"completed save" initialization path? | **No.** `ServerModel.CreateInitDataSave()` creates an empty save; `ArchiveStrategy.InheritArchive` / `ServerModel.Inherit` copy selected fields from an existing save according to `ArchiveInheritFields` (19 models, almost all progression); `ModelPlayer.Login()` runs the additive migrations. None is an "unlock everything" API. `STPlayerBase.gameFinished`/`newGameRound` exist but have no reader. See §8. |

**Recommendation:** for the minimal V1 loop, keep the story untouched. The only mandatory
story bypass remains the tutorial skip from discovery 04. V1 also needs a starting
character, which is issue #5's job because the vanilla first character is bought with
quest 1's analyzer. If the lobby must be fully open, use the validated targeted sequence in
§5.5 (direct `Reward` writes for the main chain up to quest 8 plus quest 2000, dialogue
30000 finished, a client quest refresh, and the `GetTotalBreedTimes` pedestal patch). Do
not use `HandIn`, `FinishAllDialogue` or raw `Finished` quest writes in the boot path.

## 1. Summary

The issue assumed that V1 could be blocked by story gates on modes, menus or systems. In
this build that assumption does **not** hold for the Breed loop:

1. **Lobby access is data-driven but mostly cosmetic.** `LobbySwitchConfig` has only 12 PC
   rows. Two rows are dead (they reference guide ids that do not exist), two supported ops
   (`EnterBreedLock`, `HeatSystemUnlock`) are never used by the data, and the rest gate
   story-side bounds, the ending door, a light, a camera region and plot-fragment drops.
   None gates the run entrance, the prep room, the character select, the potential
   selection, a save slot or the Normal/Master modes.
2. **Quests and dialogues are story content, not infrastructure.** They gate story UI and
   story rewards, and the character-unlock currency is one of those rewards. The minimal
   move is to leave them alone; if the whole station must be open, use the small targeted
   writes in §5.5, which the MVP validated without granting rewards.
3. **The character economy is the real conflict.** Every default character costs one
   `Item 4001`; the four DLC characters require DLC ownership; ICEY costs `4091` and The
   Prisoner costs `4092`. Ten quests award a total of ten `4001`, and the PvE shop sells
   more. A story fast-forward that calls `HandIn` would hand the player free character
   unlocks behind the AP item stream.
4. **Potential lines have no story gate.** The offer pool is the static
   `BaseActorPotentialConf` filtered by `preLabels`; there is no account-level "unlocked"
   state. Only the AP filter (#11) controls them.
5. **Modes/heat are record-derived, not story-derived.** `InitDungeonMode` re-adds Normal
   at every login and Master/Expert from the heat record; Expert requires max actor heat
   ≥ 50 (`heatMisc.expertUnlockHeat`). This is issue #20's area, but it means #19 must not
   touch it.
6. **Save slots are fixed.** `ArchiveEnv.ArchiveCount = 10`, with no unlock condition.
7. **The fully-open-lobby variant works.** The MVP (§4.7) skipped the tutorial on a 0-run
   save, wrote the minimal story state in §5.5, and the user confirmed the whole station,
   run entrance, prep room, character selection, potential selection and menus were
   available from the lobby. No analyzer was granted (`4001` stayed 0).

The probe produced the table data the issue asked for (§4). Two runtime facts matter for
implementation: the fresh-save `F02R` clamp keeps the run side reachable (§4.4), and the
first character normally comes from quest 1's `4001` (§3.2). The MVP added four more:
the client quest DB must be refreshed after a boot-time quest write, `DB.BaseActor` needs
`ResourceChange` after a server-side character grant, `ManualSave` is an instance method,
and the mode pedestal needs the `GetTotalBreedTimes` gate patch (all in §4.7).

## 2. How gating works

### 2.1 Lobby: `LobbySwitchConfig` → `GuideLockStatus` → `BattleLobbyLockSwitch`

`GuideUtils.GetGuideLockStatus()` (`gameplay/guide/guideutils.js`) evaluates every
`LobbySwitchConfig` row and produces:

```js
{ LockParts: [], LockHeat: true, LockPlotFragment: false }
```

* a row applies when **all** its `checks` pass;
* `op` is a `LobbySwitchOpType`:
  `StagePartLock=2`, `StagePartUnlock=1`, `PlotFragmentLock=3`, `HeatSystemUnlock=4`;
* `StagePartLock` pushes `opParam` into `LockParts`, `StagePartUnlock` removes it;
* `HeatSystemUnlock` sets `LockHeat=false`;
* `PlotFragmentLock` sets `LockPlotFragment=true`.

`BattleLobbyLockSwitch.RefreshStage` (`gameplay/battle/battlelobbylockswitch.js`) consumes
the result:

| Part | Effect when locked |
|---|---|
| `F02R` | Sets the player/camera bounds to `BoundsNewbie1` (if the region exists) and clamps the player to `x >= -9.5` on `MapF2`. |
| `FloorNewComing` | Shows the `FloorNewComing` floor variant instead of `Floor`. |
| `F1_2Achievement` | Uses the `CamRegionFloor2a` camera region instead of `CamRegionFloor2`. |
| `F2Ending` | Shows the `Ending` door instead of `Normal` on F2. |
| `EnterBreedLock` | Switches `RunPrepareSwitch` to `Locked` and disables the `IModeSelect` interactable. **No row uses it.** |
| `IModeSelectVFX` | Enables the tip VFX on the `IModeSelect` pedestal. |
| `IORed` | Swaps a light (`Light` → `LightEnd`). |
| `HeatSystemUnlock` | Sets `LockHeat=false`. **No row uses it, and `LockHeat` has no reader** (§9). |

The check types (`LobbySwitchCheckType`) that appear in the PC table are
`DialogFinish=1`, `DialogNotFinish=2`, `QuestStatus=3`, `GuidePassed=4`,
`GuideNotPassed=5`, `BreedFinishCount=11`, `BreedModeOpen=14`, `HeatOpen=21`,
`ContentUnlockTag=31`. `QuestStatus` compares against `EQuestState` names and uses
`QuestUtil.QueryQuestStatus`, which returns `Reward` for a handed-in quest, else the
stored state. `DialogFinish` uses the client `TsDialogManager` view of the server dialogue
map.

#### The whole PC table (12 rows)

`op` values: 1 = unlock, 2 = lock, 3 = plot fragment lock.

| id | checks | op | opParam | applies on a fresh save? |
|---:|---|---|---|---|
| 101 | *(none)* | 2 | `F02R` | **yes** (always) |
| 102 | `QuestStatus 8 == Finished` | 1 | `F02R` | no |
| 103 | `QuestStatus 8 == Reward` | 1 | `F02R` | no |
| 104 | `GuideNotPassed "BreedPrep1"` | 2 | `FloorNewComing` | **dead** — no guide row with id `BreedPrep1` |
| 105 | `DialogNotFinish 30000` | 3 | — | **yes** (dialogue 30000 is created unfinished) |
| 106 | `QuestStatus 32 == Reward` | 3 | — | no |
| 107 | `HeatOpen` **and** `GuideNotPassed "HeatMenuOpen"` | 2 | `IModeSelectVFX` | **dead** — no guide row with id `HeatMenuOpen` |
| 108 | `QuestStatus 32 == Reward` | 2 | `F2Ending` | no |
| 109 | `DialogFinish` any of `30210..30260` **and** `DialogNotFinish` any of `30269..30300` | 2 | `IORed` | no |
| 110 | *(none)* | 2 | `F1_2Achievement` | **yes** (always) |
| 111 | `QuestStatus 2000 == Finished` | 1 | `F1_2Achievement` | no |
| 112 | `QuestStatus 2000 == Reward` | 1 | `F1_2Achievement` | no |

Fresh-save result: `LockParts = ["F02R", "F1_2Achievement"]`, `LockPlotFragment = true`,
`LockHeat = true` (dead). The tested save (quest 8 Reward, dialogue 30000 finished) had
`LockParts = ["F1_2Achievement"]`, `LockPlotFragment = false`, which matches the table.

What the surviving locks mean for V1:

* `F02R` clamps the player to `x >= -9.5` and keeps them on the newbie side. The run
  entrance (`RunPrepareSwitch`, x ≈ 32), the mode pedestal (`IModeSelect`, x ≈ 20) and the
  prep teleporter (`EndRun`, x ≈ 151) are all on the reachable side. The floor-2 elevator
  switch (x ≈ -36.7) is not — that is the story side. See §4.4.
* `F1_2Achievement` is a **camera region** selection (`CamRegionFloor2` vs
  `CamRegionFloor2a`), not a gameplay lock.
* `PlotFragmentLock` suppresses `Item 8001` (`breedDungeonMisc.plotfragmentBoxId`) drops
  in runs; plot fragments are story collectibles, not V1 items.

`FloorNewComing`, `IModeSelectVFX`, `F2Ending` and `IORed` are cosmetic/story-side.
`EnterBreedLock` is supported by the code but unused by the data, so the run entrance is
never story-locked in this build.

### 2.2 Floor 2 elevator

`BattleLobby.RefreshLockRegion` (`gameplay/battle/battlelobby.js`) reads
`Misc.lobbySceneMisc.elevator2fRequireTask`. The runtime value is `"8_3|8_4"`:

```js
// 8_3|8_4  →  quest 8 in state Finished (3) or Reward (4)
for (const part of value.split("|")) {
    const [questId, state] = part.split("_").map(Number);
    if (QuestUtil.Instance.QueryQuestStatus(questId) === state) unlocked = true;
}
```

So the elevator to floor 2 opens when **quest 8** (`OwnMfesActorWithScoreGeP0 >= 200`,
i.e. the first real run) is finished or handed in. It is locked on a fresh save and
unlocked on the tested save (quest 8 is in `DB.Quest.QuestData.FinishedList`). The same
quest also releases `F02R` (rows 102/103).

`lobbySceneMisc` also carries `elevatorUnlockBreedTimes = 2` and
`elevatorUnlockScore = 225`, but no JS reader was found; treat them as legacy or C#-only.

This gate does not matter for V1: the run side is reachable without floor 2 (the geometry
in §4.4 shows the run entrance on the accessible side), and the only things beyond the
elevator are story/NPC areas.

### 2.3 Quests: `ModelQuest`

* **Save model**: `ModelQuest` → `SMPlayerQuest`
  (`playerId`, `quests: map<uint32, STQuest>`, `targetRecords`, `questVersion`).
* **Quest record** `STQuest`: `questId`, `state` (`EQuestState`), `progress[]`,
  `takeTimestamp`, `needFinishPrompt`, `record[]`.
* **State machine** (`EQuestState`): `None=0`, `Unlock=1`, `InProgress=2`,
  `Finished=3`, `Reward=4`.
* **Table**: `QuestConf` (`id`, `platform`, `unlock: EUnlockType[]`, `preQuestId`,
  `target[]`, `reward: STResource[]`, `priority`, `takeAutoTrigger`, `finishAutoTrigger`,
  `dialogData[]`, `isMainQuest`, `questType`). 71 PC rows in this build; the main chain is
  the `XlsxUtils.MainQuestList` sequence (34 rows: 1–32 except 13, plus 61, 231 and 271),
  with side chains `1001..1012`, `2000..2007`, `3000..3003`, `3100..3101`, `6001..6011`.
* **Start**: `Misc.questMisc.initQuestId = 1` (`initQuestIdConsole = 91100`).
* **Availability**: `ModelQuest.GetCurrentQuestInfo()` creates an `Unlock` entry for every
  PC quest whose `preQuestId` is complete (its state is `Reward`) and whose `unlock`
  conditions pass (`CommonUtils.CheckUnlocked`, `EUnlockType`). It then re-derives
  `Finished` states from targets and returns `[quests, rewardQuestIds]`.
* **Completion paths**:
  * `ModelQuest.HandIn(id)` — the game's reward path: requires `Finished` or all targets
    met, sets `state = Reward`, calls `ModelPlayer.AddResource(...row.reward)`, unlocks
    child quests, refreshes target records. It is what `HandleApiQuestHandIn` uses.
  * `ModelQuest.SetQuestFinish(quest, true)` — sets `Finished` and triggers
    `DB.Quest.Finished` (used by gameplay targets and `QuestUtil.FinishQuestByEvent`).
  * `ModelQuest.QuestDebug` / `QuestOutput` — **empty stubs on PC** (see §9). The GM
    window's "skip life" button therefore only runs `FinishAllDialogue`; its quest loop is
    a no-op.
* **Migration**: `ModelQuest.CheckQuestStatus()` (called from `ModelPlayer.Login`) finds
  the furthest main quest in `Finished`/`Reward` and force-finishes + **hand-ins** every
  earlier main quest in `MainQuestList`. This is a cascade trap (§7).

### 2.4 Dialogues: `ModelPlotDialogue`

* **Save model**: `ModelPlotDialogue` → `SMPlayerPlotDialogue`
  (`plotDialogue: map<uint32, PlotDialogue>` with `id`, `currentStep`, `finished`,
  `options`, `result`; `counterpartCount`; `discardPlots`; `groupFinishCount`;
  `rejectDialog`).
* **Table**: `PlotDialogueConf` — 312 rows in this build; PC clients receive 30 on the
  tested save after platform/content filtering. Fields used for gating:
  `dialogueId`, `conditions: EUnlockType[]`, `contentTag`, `mutexGroup`, `priority`,
  `forceMutexDialogue`, `cost`, `reward`, `rewardResult`, `autoTrigger`, `realDialogueId`.
* **Availability**: `ModelPlotDialogue.checkPlotDialogue()` creates an entry for every
  dialogue whose `conditions` pass (`CommonUtils.CheckUnlocked`), applies mutex/discard
  rules, and is called by `GetPlayerPlotDialogue()` on every server response.
* **Client filtering**: `FilterPlatformDialogues` in `server/views/plot.js` deletes
  dialogue entries whose `contentTag` is locked (e.g. `PlotDialogue1` = PC,
  `PlotDialogue2` = console/demo). This filters the response, not the save model.
* **Completion**: `ModelPlotDialogue.PromoteDialogue` is the played path. It sets
  `finished`, increments `groupFinishCount`, applies `cost`/`reward` when the chosen
  result is in `rewardResult`, fires `ReadConsoleEnding`/`TriggerP0PlotP1Result` tasks, and
  runs `CheckArcPlotFinish`.
* **Dev path**: `ModelPlotDialogue.FinishAllDialogue()` marks **every** `PlotDialogueConf`
  row `finished` with `currentStep=0`, `options=[]`, no `result`, no `groupFinishCount`,
  no counterpart counts, and **no rewards**. It is real (used by the GM window), but it is
  not the same as watching the content, and the force-mutex cleanup can later delete some
  of the entries it created. It is not a V1 requirement.

### 2.5 `ContentUnlockConf`: derived content tags

`ContentUnlockUtil.IsUnlock(...tags)` (`core/util.js`) is the generic content gate. It
looks up all `ContentUnlockConf` rows for a tag and returns unlocked if **any row's
conditions all pass** (conditions support `not`). It is *derived*, not a stored flag.
Only `CheckActor` reads the tag's `needInit` to grant a DLC actor; `InitPlayerRes` grants
its resource whenever the tag itself is unlocked.

* 479 rows in this build; 155 unique tags were locked on the tested save.
* Condition type histogram (rows): `Platform=355`, `Macro=328`, `Dlc=187`,
  `QuestState=80`, `CurrentPlatform=23`, `BaseActorUnlockCount=13`, `BaseActorUnlock=8`,
  `ActorCanUnlock=8`, `ConsciousLevel=8`, `ConsciousUnlockCount=5`, `Publisher=5`,
  `DungeonTimes=5`, `CurrentMode=3`, `TaskState=2`, `PassFinalBoss=2`,
  `BattleChallengeFinish=2`, `FinishExpertCount=2`, `MasterHeat=2`,
  `StdDungeonTimes=1`, `ArcDungeonTimes=1`, `DemoPlayed=1`, `ConsciousSlotEmpty=1`,
  `ExpertHeat=1`, `Heat=1`, `PublisherExclude=1` (plus one malformed condition row with
  no type).
* The locked tags on the tested save are DLC/mobile/console variants, colour variants,
  `QUEST_*_FINISH`, `ICEY_PHASE_*`, `EXPERT_UNLOCK`, `MAX_HEAT_100`,
  `ConsciousLevel` bands, `DungeonTimes>8/10`, `CurrentMode_*`,
  `PC_Phy_HeroCanBeUnlcok`, `FirstCheck3B`/`NormalCheck3B`.
* **None of them gates a V1 system.** They gate DLC/platform content (issue #21),
  story/quest UI, heat/conscious UI and cosmetic variants. `EXPERT_UNLOCK` and
  `MAX_HEAT_100` are difficulty-side (issue #20), not story.
* The colour-variant tags are the non-DLC palette rows analysed in
  [Discovery 47](47-non-dlc-colours.md): 140 character colours, 83 non-DLC, 81 safely
  grantable (including the 16 boss-rush colours, corrected by #176). They remain cosmetic
  and grant no AP state or logic.
* `PC_Phy_HeroCanBeUnlcok` is `CurrentPlatform Pc` + `ActorCanUnlock` (more than one
  `4001` and at least one listed actor not owned). It is a *UI hint* for the character
  unlock button, not the unlock itself.

### 2.6 Modes and heat

Storage is in `ModelPlayer` / `STPlayerBase` / `ModelPlayerNewHeatRecord`:

* `baseInfo.availableMode[]` and `baseInfo.currentMode` (`EBreedDungeonMode`:
  `None=0`, `Normal=1`, `Master=2`, `Easy=3`, `Expert=4`).
* `heatRecord.currentLevel`, `modeMaxHeat{Master,Expert}`, `actorMaxHeat`.

Load-time behavior (`ModelPlayer.Login`):

* `InitDungeonMode()` **always adds Normal**, adds Master when
  `heatRecord.currentLevel > 0`, and adds Expert when the max actor heat is
  `>= Misc.heatMisc.expertUnlockHeat` (`50`); if `currentMode` is `None`/`Easy` it selects
  Normal (assist mode on, the new-save default) or Master/Expert.
* `FixModeHeat()` overwrites `heatRecord.modeMaxHeat[Master]` with the max actor heat on
  **every login**.
* Expert mode is heat-gated; `EXPERT_UNLOCK` (`TaskState 3019 == 2`) only hides/shows
  tasks, and `heatMisc.expertUnlockContentTag` has no JS reader.
* Stage 3B (`isStage3bUnlock`) is latched from `FirstCheck3B` (`!MasterHeat<75` **or**
  `FinishExpertCount >= 1`) on the first login and `NormalCheck3B`
  (`!MasterHeat<75` and `!ExpertHeat<25`) afterwards — heat/record based, not story.

The `IModeSelect` pedestal interactable also needs `totalBreedTimes > 0`
(`GuideUtils.GetTotalBreedTimes()` = sum of the client `BreedDungeon.record.tryTimes`).
That is vanilla (no mode change before the first run), not a story gate, and it is
irrelevant to #20's programmatic override. For the fully open lobby MVP, the gate was
satisfied with a client-only wrapper returning `max(1, value)` — no run record was faked
(§4.7).

### 2.7 Characters and the analyzer economy

**Storage.** `ModelPlayerNewBaseActorPack.baseActorPack.dict` (split from
`ModelPlayer.data.baseActorPack`), `STBaseActor { id, timestamp }`. Owned = key present.

**Sources.**

* `ChangeBaseActor(actorId, count, param)` (`server/model/player.js`) adds/removes the
  actor and fires `GetMbaseActor`/`UnlockP0BaseActor` tasks and `UnlockMbaseActor` quest
  targets.
* `UpdateResource(EResourceType.BaseActor)` is the resource-handler route.
* `CheckActor()` (login) grants actors whose `BaseActorConf.contentTag` is unlocked and
  `needInit=true` (DLC actors), and **deletes** an owned actor when its content tag becomes
  locked. This is the DLC revocation path.

**Natural unlock.** The prep-room hero select (`SceneUIHeroSelect.OnUnlockClick` →
`ApiResourceConvert` → `server/views/resconverter.js` → `ChangeBaseActor`). The cost comes
from `ResourceConvertConf`:

| Actor(s) | Cost |
|---|---|
| 11 non-DLC, non-special characters | `Item 4001` × 1 (Prototype Analyzer) |
| 4 DLC characters (100401, 101401, 102201, 103101) | DLC ownership (`unlockType=4`) is checked first; the cost row still lists `4001` × 1 |
| 103701 ICEY | `Item 4091` × 1 |
| 103801 The Prisoner | `Item 4092` × 1 |

`BaseActorConf.unlockType`: `0` = default (analyzer), `4` = DLC, `6` = server/special.
`unlocked=1` for every row — it is not the owned flag.

**Reward audit** (runtime tables, PC).

* `QuestConf`: no `BaseActor` (type 20) rewards. Ten quests award `Item 4001` ×1
  (quests 1, 5, 6, 10, 15, 20, 24, 28, 1003, 1007); quests 3000/3001/3002 award a
  pre-made `FesActor` (ICEY trial); quests 3003/3101 award `4091`/`4092`.
* `TaskConf`: rewards are skins (250), decorations (300), music (301/302) only. No
  `BaseActor`/`FesActor`.
* `PlayerInitRes`: `BaseActor` grants only under `TrialVersionContent`/`DemoVersionContent`
  (locked on a full PC build). `PlotDialogue1` contains an `Item 4001` entry **without a
  count** — verify it grants 0 before relying on it.
* `Quest 1` (the initial quest) awards one `4001`: that is the vanilla first character.
  `RecoverPlayerStatus()` also grants one `4001` when `QuestState 5 == Reward`, exactly
  one owned actor and no analyzer — another reason not to hand-in quest 5 blindly.

### 2.8 Potentials

No story gate and no account-level "potential unlocked" state:

* `BaseActorPotentialConf` (562 rows in the reference dump) is loaded into
  `XlsxUtils.ActorPotentialPool`; `PotentialUtils.OrderPotentialRandomGenerator.RandomAllOrderPotential`
  filters by `preLabels` and by what the current run already picked.
* `BaseActorConf.potentialPoolId` selects the pool per actor.
* There is no `EResourceType` for potentials, and no quest/task reward grants one.
* The only control point is the offer filter (#11) and, for PvP, `BaseActorPotentialPool`.

### 2.9 Save slots

`ArchiveEnv.ArchiveCount = 10` is a static constant. `GameArchive*` reads/writes slots
1–10; no `ContentUnlockConf`, quest or guide check appears in the archive UI. Slot
isolation is discovery 06's namespace (`Ap/Save/<slot>`), not a story feature.

### 2.10 Things that look like gates but are not

| Symbol | Reality |
|---|---|
| `STPlayerBase.gameFinished` | Defined, **no reader in JS**. |
| `STPlayerBase.newGameRound` | Defined, **no reader**. |
| `GuideLockStatus.LockHeat` | Only written by `HeatSystemUnlock`, **no reader**; also no row uses op 4. |
| `LobbySwitchOpType.StagePartLock "EnterBreedLock"` | Supported by `BattleLobbyLockSwitch`, **no table row uses it**. |
| `GuideOpen "BreedPrep1"`, `"HeatMenuOpen"` | Referenced by `LobbySwitchConfig` 104/107 but **do not exist** as guide ids; those rows never apply. |
| `ModelQuest.QuestDebug` / `QuestOutput` | Empty stubs on PC (GM "skip life" quest loop is dead). |
| `GameFuncExclude` / `CheckExlcudeByAssignQuest` | Gates NPC dialogue functions (e.g. team match), not the Breed loop. |
| `GuideOpen.reqs` | Controls whether a tip is *ready*; it does not gate the systems the tip describes. |

## 3. What gates V1 actually needs

### 3.1 Feature map

| V1 feature | Gate found | Verdict |
|---|---|---|
| Enter the lobby / save | none (login + slot) | no story write |
| Save slots (10) | none | no story write |
| Enter a Breed run | `RunPrepareSwitch` (no lock row), `BreedDungeonEnter` validates only DLC content tags | **not story-gated** |
| Breed prepare room | `EndRun` teleporter, no quest check | not story-gated |
| Character select | ownership + analyzer currency (`4001`/`4091`/`4092`) | item-controlled, not story |
| Potential selection | static pool + `preLabels` | no story gate; AP filter (#11) |
| Normal mode | `InitDungeonMode` always adds Normal | no story write |
| Master / Expert | heat record, `expertUnlockHeat=50`, `EXPERT_UNLOCK` task visibility | #20, not story |
| Difficulty / 3B | heat records, `FirstCheck3B`/`NormalCheck3B` | #20, not story |
| In-game menus / PDA | no story gate (collection tips are guides) | no story write |
| Story content | quests/dialogues/plot fragments | out of V1 scope |

### 3.2 The only real story dependency: the first character

On a full PC save, `PlayerInitRes` grants no `BaseActor`. The first character is bought
with quest 1's `Item 4001` (target: talk to the NPC; reward: one analyzer), and
`RecoverPlayerStatus` adds a safety analyzer after quest 5 if the player still has exactly
one actor and none. If the mod suppresses quest rewards or skips story, it **must** grant
the starting character itself (issue #5). That is the whole story dependency of V1.

### 3.3 Do not grant

* `BaseActor` (characters) — AP items (#3/#5, DLC handling #21).
* Potential lines — AP items (#11).
* `Item 4001`/`4091`/`4092` en masse — these are character currency, not filler.
* `FesActor` trial rewards (ICEY preview) — they bypass the character item flow.

## 4. Runtime verification

### 4.1 Method

A throwaway read-only BepInEx probe (`BbEeStoryGateProbe`, built outside the repository,
removed after the session) evaluated a JS snapshot in every `JsEnv` every 5 s and wrote
`BepInEx/config/BbEeStoryGateProbe/env<N>.json`. It only read tables, live models,
`GuideUtils.GetGuideLockStatus()`, `GuideUtils.CheckGuideReq`, `ContentUnlockUtil.IsUnlock`,
`CommonUtils.CheckUnlocked`, `HeatUtil.ModeOpen`, `ActorUtil.IsDlcLock` and map geometry.
It never called a mutating API. The plugin was removed and `BepInEx/plugins` is empty again.

Two sessions were needed. The first one is kept as a negative lesson: it resolved
`ContentUnlockUtil` as `U.ContentUnlockUtil` (undefined — the same mistake as discovery 04
§9.4) and missed `Misc.lobbySceneMisc`. The second run fixed both and added the map
geometry, `ResourceConvertConf`, the real `GetTotalBreedTimes()` and the client dungeon
record.

### 4.2 Tables dumped

| Table | Rows | Relevance |
|---|---:|---|
| `LobbySwitchConfig` | 12 | all lobby locks (§2.1) |
| `QuestConf` | 71 PC rows | quest chain, rewards, targets |
| `PlotDialogueConf` | 312 all-platform rows | dialogue availability, rewards, content tags |
| `ContentUnlockConf` | 479 | derived content tags |
| `TaskConf` | 121 PC rows | conditions, visibility, rewards |
| `PlayerInitRes` | 45 | initial grants |
| `BaseActorConf` | 17 | character unlock types, DLC tags |
| `ResourceConvertConf` | 17 actor rows | character unlock costs |
| `ArchiveInheritFields` | 19 | "inherit" (NG+) field copy |
| `FesActorPageUnlockConf` | 3 | saved fes-actor pages (30/page, score 10k/30k) |
| `HeatLevelConf` | 11 | heat ladder |
| `ExpertModeConf` | 5 | expert buff costs |
| `BreedDungeonConf` | 7 PC rows | run dungeons/modes |
| `Misc` | 1 row | `questMisc`, `heatMisc`, `lobbySceneMisc`, `plotFragmentMisc`, … |

`Misc` values worth remembering:

```text
questMisc.initQuestId             = 1
questMisc.initQuestIdConsole      = 91100
lobbySceneMisc.elevator2fRequireTask = "8_3|8_4"
plotFragmentMisc.dropConditions   = PreDialog 30000 Any + NotQuestState 32 Reward
heatMisc.expertUnlockHeat         = 50
heatMisc.expertUnlockContentTag   = "EXPERT_UNLOCK"   (no JS reader)
breedDungeonMisc.expertWinQuestId = 30
breedDungeonMisc.plotfragmentBoxId = 8001
firstCheckStage3b / normalCheckStage3b = "FirstCheck3B" / "NormalCheck3B"
```

### 4.3 Live state on the tested save (context, no personal data)

| Item | Value |
|---|---|
| Quest states | 12 `Reward` (1–10, 61, 3100), 1 `Finished` (11), 2 `InProgress` (3000, 3101), 1 `Unlock` (1001) |
| `DB.Quest.QuestData.FinishedList` | includes 8, so `F02R`/elevator are unlocked |
| Dialogues | 30 served, 16 finished |
| Runs | `stdTryTimes = 8` (`tryTimes` 1000:1, 1002:7) |
| Owned base actors | 7 (100301, 100401, 101401, 102201, 102801, 103401, 103501) |
| Fes actors | 8 |
| Modes | available `[Easy, Normal, Master]`, current `Master` |
| Heat | level 1, master heat 5, expert heat 0 |
| `GuideLockStatus` | `LockParts=["F1_2Achievement"]`, `LockPlotFragment=false`, `LockHeat=true` |
| Lobby stage | `BattleLobby` / `Test/Capital_F1_2` |

### 4.4 Fresh-save geometry

The run side is reachable while `F02R` is locked. Measured on the tested save (the map
elements do not move between saves):

| Element | x |
|---|---:|
| `BoundsBase` x range | -102.1 … 157.9 |
| `BoundsNewbie1` | absent on this stage (`null`) |
| `ElevatorF2Switch` | -36.7 |
| `IModeSelect` (heat pedestal) | 20.0 |
| `RunPrepareSwitch` | 32.0 |
| `EndRun` (prep teleporter) | 151.2 |

`BattleLobbyLockSwitch` clamps the player to `x >= -9.5` while `F02R` is locked (the
`BoundsNewbie1` rect is optional; the clamp is unconditional inside the `MapF2` branch).
The elevator/story side is left of the clamp; the mode pedestal, run switch and prep
teleporter are right of it. The player is never stranded: if the avatar spot is left of
-10.5, the code snaps it to -9.5 on entry.

This is code + geometry evidence. A functional test (fresh AP save with the tutorial
skipped → walk to the run entrance → start a run) is still recommended as the acceptance
check for the implementation issue.

### 4.5 Confirmed by the probe

1. `LobbySwitchConfig` has exactly 12 PC rows; rows 104 and 107 are dead; `EnterBreedLock`
   and `HeatSystemUnlock` are unused (§2.1).
2. `elevator2fRequireTask = "8_3|8_4"` and the tested save satisfies it.
3. No quest or task reward contains `EResourceType.BaseActor`; ten quests award `4001`.
4. Character unlock costs are `4001` ×1 (15 rows: 11 non-DLC + 4 DLC), `4091` (ICEY),
   `4092` (Prisoner).
5. `PlayerInitRes` only grants base actors for trial/demo tags.
6. `BaseActorConf` DLC actors revoke on a missing DLC (`Naoto` was `contentOk=0`,
   `dlcLock=1`, `owned=0`; installed DLC actors were owned).
7. `ContentUnlockConf` locked tags on the tested save are all story/DLC/heat/cosmetic.
8. `STPlayerBase` has `availableMode`/`currentMode`, and login re-adds modes.
9. `Misc` contains the elevator, init quest, plot-fragment and heat values above.

### 4.6 Not verified

* A brand-new save **without any story write** (the minimal variant) was not walked. The
  MVP wrote the targeted story state before the lobby (§4.7), so the `F02R`-locked run
  side remains code + geometry evidence.
* The **starting-character grant** was not exercised: the MVP slot already owned three
  actors, so the `startCharacter` step returned `already-owned` (§4.7).
* **Persistence across a relaunch** was not explicitly tested. The MVP's `ManualSave` call
  used the wrong API (`saved=false`), but the autosave still rewrote slot 2 (4457 bytes at
  14:49) after the tutorial/quest requests.
* `FinishAllDialogue` was not executed (it is a write).
* The `HandIn` reward cascade was not executed (it is a write); it is reasoned from
  `ModelQuest.HandIn` + `CheckQuestStatus`.
* Console (`UseArcPlot`) paths were not exercised; V1 is PC-only.
* Team/Co-op and Boss Rush/Explore were not exercised.

### 4.7 MVP validation (0-run save, fully open lobby)

A throwaway BepInEx plugin (`BbEeStoryFreeMvp`, built outside the repository, removed after
the session) validated the **targeted-write** variant on a newly created 0-run save. It was
installed at boot and patched `GuideManager.prototype.GetStatusFromServer` (the discovery
04 seam).

What it did, in order:

1. Skip the tutorial exactly like discovery 04 (`GuideNewbie=1`, `NewbieTutorial=true`,
   `CheckTask(All, FinishNewbieTutorial, 1)`).
2. Only when `GetBreedDungeonRecord().normal_try_times === 0`, write the minimal story
   state: main quests `[1,2,3,4,5,6,61,7,8]` and side quest `2000` to `Reward` **directly**
   (`createQuest` if missing, `state=4`, `needFinishPrompt=false`), never `Finished` and
   never `HandIn`.
3. Mark dialogue `30000` finished (`UnlockDialogue` if missing, then `finished=true`).
4. Refresh the client quest DB with `QuestNetWorkHandler.GetQuests()`.
5. If the save owned no character: grant Hibiki (`AddResource(BaseActor, 102901)`) and
   apply the returned change pack with `ResourceChange.RC.UpdateChanges`.
6. Patch `GuideUtils.GetTotalBreedTimes` to return `max(1, value)` (client only) so the
   `IModeSelect` pedestal is interactable before the first run.
7. Persist through the normal autosave path.

The plugin only wrote on a save with `normal_try_times === 0`, so the existing save was
never touched.

Observed state on the test save (0 runs; it already owned 3 actors, so it was not a
character-empty slot):

| Signal | Before | After |
|---|---|---|
| `normalTryTimes` | 0 (`fresh=true`) | 0 (no run yet) |
| `GuideNewbie` | 0 | 1 |
| quest 8 | 0 | 4 (`Reward`) |
| quest 2000 | 0 | 4 (`Reward`) |
| dialogue 30000 (server + client) | false | true |
| `GuideLockStatus.LockParts` | — | `[]` |
| `LockPlotFragment` | — | false |
| `GuideUtils.GetTotalBreedTimes()` | 0 | 1 (patched for the pedestal) |
| `Item 4001` | 0 | **0** (no analyzer granted) |
| owned base actors | 3 | 3 (`startCharacter=already-owned`) |
| lobby stage | — | `Test/Capital_F1_2` |

The user confirmed the in-game acceptance: the tutorial was skipped, the lobby was reached,
the station/elevator side was open, the run entrance and prep room worked, the character
selection worked, the difficulty pedestal was usable, and the potential selection appeared
in a run.

Implementation findings from the MVP:

* **The client quest DB is stale at the `GetStatusFromServer` seam.**
  `Login.OnLoginSuccess` calls `QuestNetWorkHandler.GetQuests()` **before**
  `GuideManager.GetStatusFromServer()`. A quest write at the seam is not visible to the
  lobby locks until `GetQuests()` is called again; without the refresh, `F02R`, the
  elevator and `F1_2Achievement` stay locked. The MVP called `GetQuests()` inside the
  postfix.
* **A character granted server-side does not reach `DB.BaseActor` by itself.** Apply the
  change list returned by `AddResource` with `ResourceChange.RC.UpdateChanges(list)`, or
  the prep-room hero select still sees the actor as `fake`/locked.
* **`ManualSave` is an instance method.** The MVP called `TsDataSaveManager.ManualSave()`
  on the class and logged `saved=false`; the correct call is
  `TsDataSaveManager.Instance.ManualSave()` (or `Instance.SaveData()`). The autosave still
  wrote slot 2 after the tutorial/quest requests, but the implementation must call the
  instance explicitly if it wants a deterministic flush.
* **`CheckQuestStatus` did not cascade** because the chain was written in order to
  `Reward`; it skips quests already in `Reward`. The MVP logged no `HandIn` and no
  analyzers.
* **The pedestal is not a story gate.** It only needed the `GetTotalBreedTimes` wrapper;
  no `tryTimes`/`stdTryTimes` record was written.
* **The MVP slot already owned 3 actors** (it was not character-empty), so the
  `startCharacter=already-owned` branch ran. The Hibiki grant path remains to be tested in
  the implementation issue.
* **The save file was rewritten by autosave.** `Save/2` was rewritten at 14:49 (4457
  bytes) after the MVP; the content was not decoded and a relaunch was not performed in
  the session.

## 5. Recommended approach

### 5.1 Minimal variant: do not write story

For the minimal V1 loop, the story bootstrap is **empty**:

1. Keep the tutorial skip from discovery 04 (`GuideNewbie = 1` at
   `GuideManager.GetStatusFromServer`).
2. Do not touch `ModelQuest`, `ModelPlotDialogue`, `ModelTutorial` (other than the
   tutorial), `ModelTask`, `stdTryTimes`, `finalBossPass` or the lobby locks.
3. Let the player keep the vanilla story (lobby NPCs, story quests). AP only replaces
   characters and potential lines; story content can stay untouched and unrewarded.
4. Grant the starting character through the character item flow (#5). Do not depend on
   quest 1's analyzer.
5. Block the natural character unlock path (#3): the prep-room
   `ApiResourceConvert`/`ChangeBaseActor` route and the analyzer sources (`4001`, `4091`,
   `4092`). Keep DLC characters aligned with installed DLC (#21).

### 5.2 If a future build does gate a V1 feature

Only then consider a **targeted** write. Preferred order:

1. **Prefer the smallest data-driven switch.** For the lobby, that means satisfying the
   specific `LobbySwitchConfig` check (e.g. quest 8 `Reward`) rather than marking the whole
   story. This is exactly the recipe validated in §4.7/§5.5.
2. **Prefer dialogue `finished` over quest progress.** `FinishAllDialogue` has no reward
   side effects, but it marks all 312 rows, including console content, and the mutex
   cleanup can drop some. If only a few dialogues matter, set `finished=true` on those
   entries and call `TsDialogManager.RequireServerInfo()`.
3. **If a quest must be completed, set it to `Reward` directly, never only `Finished`.**
   `Reward` is stable across login; `Finished` is re-validated and can be demoted. Direct
   `Reward` skips `HandIn`, so no `4001`/currency/decorations are granted and child quests
   are unlocked by the next `GetCurrentQuestInfo`.
4. **Never set a late main quest in isolation.** `CheckQuestStatus` will hand-in every
   earlier main quest and grant their rewards on the next login. Either set the chain in
   order or suppress the reward grants.
5. **Never call `HandIn` in the bootstrap** unless the reward list is filtered for
   AP-controlled resources.
6. **Do not write the save payload offline.** Use the JS models and let the autosave flush
   (discovery 06).

### 5.3 Reward audit and AP-controlled content

| Source | Contains characters? | Contains analyzer/character currency? | Other |
|---|---|---|---|
| `QuestConf.reward` | no `BaseActor` | 10 × `4001`; 1 × `4091`; 1 × `4092` | currency, conscious crystals, plot fragments, decorations, 3 `FesActor` trial rewards |
| `TaskConf.reward` | no | no | skins, decorations, music |
| `PlayerInitRes` | only trial/demo | `PlotDialogue1` has a count-less `4001` entry | coins, plot fragment 1001 |
| `ResourceConvertConf` | costs `4001`/`4091`/`4092` | — | unlock path |
| `PlotDialogueConf.reward` | no | no | the table has no rewards in this build |

**AP-controlled:** all base actors, all potential lines, the starting character. The
mod must intercept the character-unlock conversion, not just remove one currency.

### 5.4 Difficulty / modes (cross-issue #20)

`InitDungeonMode` re-adds modes and `FixModeHeat` overwrites `modeMaxHeat[Master]` at
login. Any difficulty bootstrap must patch those re-derivations (or set the underlying
actor heat) rather than writing `modeMaxHeat` once. `FirstCheck3B`/`NormalCheck3B` are
heat-based and latched; `EXPERT_UNLOCK` is a task-visibility tag, not the expert-mode
gate. This is #20's deliverable; #19 only records that none of it is story.

### 5.5 Validated variant: fully open lobby

Use this only if the product wants the whole station accessible from the first login
rather than just the V1 loop. It is the sequence the MVP (§4.7) validated on a 0-run save.
It does not grant story rewards, analyzers or AP items.

1. **Install the tutorial skip** from discovery 04 at
   `GuideManager.prototype.GetStatusFromServer` (postfix, async).
2. **Gate the write on a fresh save**: `ModelPlayer.GetBreedDungeonRecord().normal_try_times === 0`.
   This leaves an existing/progressed save untouched.
3. **Write the minimal story state directly, in chain order**:
   * main quests `[1, 2, 3, 4, 5, 6, 61, 7, 8]` and side quest `2000`;
   * `createQuest(id)` when missing; `state = Reward` (4); `needFinishPrompt = false`;
   * **never** `Finished` and **never** `HandIn`. Writing the chain in order prevents
     `CheckQuestStatus` from cascading and handing in the earlier quests (which would grant
     `4001`/currency).
4. **Finish dialogue `30000`**: `UnlockDialogue(30000)` if missing, then `finished = true`.
   Do not use `FinishAllDialogue`.
5. **Refresh the client quest DB**: `await QuestNetWorkHandler.GetQuests()`. This is
   mandatory: `Login.OnLoginSuccess` fetches quests *before* `GetStatusFromServer`, so
   without the refresh the lobby locks still see the old states.
6. **Starting character, only if `GetOwnBaseActorCount() === 0`**: grant Hibiki
   (`AddResource(PlayerInitialize, 0, STResource{type:BaseActor, id:102901, count:1})`) and
   apply the returned change list with `ResourceChange.RC.UpdateChanges(list)` so
   `DB.BaseActor` sees it. This branch was **not** exercised by the MVP; test it.
7. **Make the mode pedestal usable** without faking records: wrap
   `GuideUtils.GetTotalBreedTimes` to return `max(1, value)`. It only controls the
   `IModeSelect` interactable/`FloorPlat` visibility, not the save record.
8. **Persist deterministically**: `TsDataSaveManager.Instance.ManualSave()` (instance
   method; `SaveData()` marks dirty and lets autosave flush). The MVP called
   `TsDataSaveManager.ManualSave()` on the class and logged `saved=false`; the autosave
   still wrote the slot, but the implementation should use the instance.
9. **Verify/log**: `GuideNewbie`, quest 8/2000, dialogue 30000, owned actor count,
   `GetItemCount(4001)` (must stay 0), `GuideLockStatus`, `GetTotalBreedTimes`, modes.
10. **Acceptance test** on a brand-new save: tutorial skipped, lobby reached, station
    open, run entrance/prep room/character select/potential selection/pedestal usable,
    `4001` still 0, and the state survives a quit/reload.

Observed MVP result: `GuideNewbie 0→1`, quest 8/2000 `0→4`, dialogue 30000 `false→true`,
`LockParts=[]`, `LockPlotFragment=false`, `GetTotalBreedTimes 0→1`, `4001 0→0`, lobby
`Test/Capital_F1_2`; user confirmed the acceptance. The slot already had 3 actors, so the
Hibiki branch returned `already-owned`; see §4.6/§4.7 for the remaining checks.

## 6. Re-lock / re-derive on load

| Thing | Where | On login | Consequence |
|---|---|---|---|
| Quest availability | `GetCurrentQuestInfo` | Creates `Unlock` entries from `preQuestId` + `unlock` | Missing entries reappear; a forced `None` can come back as `Unlock` |
| `Finished` quests | `copyCorrectQuest` | Demotes to `InProgress` if targets are unmet | Only `Reward` is stable |
| Earlier main quests | `CheckQuestStatus` | Force-finish + `HandIn` earlier main quests | **Grants rewards** (4001/currency) |
| Dialogue availability | `checkPlotDialogue` | Creates available entries, applies mutex/discard | `finished` persists; unlocked-but-unfinished can persist |
| Content-locked dialogues | `FilterPlatformDialogues` | Removed from the client response | Model entry survives |
| DLC actors | `CheckActor` | Grant/revoke by `contentTag` | AP-granted DLC actor can be **revoked** |
| Modes | `InitDungeonMode` | Adds Normal/Master/Expert | Additive; never removes |
| Master heat | `FixModeHeat` | Overwrites with max actor heat | A forced `modeMaxHeat` is lost |
| Stage 3B | `CheckStage3BUnlockStatus` | Latches from heat conditions | No re-lock once true |
| Crystals | `CheckCrystalStatus` | Grants quest-reward crystals | Idempotent by crystal id |
| Tasks | `RefreshTasks` | Creates tasks, auto-grants finished rewards | Task rewards are global |
| Initial resources | `InitPlayerResource` | Grants `PlayerInitRes` once per `contentTag` | `resTag` prevents repeats |
| Initial plot fragment | `CheckInitPlotFrag` | Grants 1001 if no plot/fragment | Cosmetic |
| Safety analyzer | `RecoverPlayerStatus` | Grants `4001` if quest 5 Reward + 1 actor + no analyzer | AP conflict if quests are forced |

> **2026-11-29 annotation (#115).** The `CheckCrystalStatus` grant is visible in practice: the
> #86 bootstrap puts the main quest chain in `EQuestState.Reward`, so crystals 24
> (Straightforward), 33 (Plenty of Chances) and 45 (Mixture Replenishment) are granted for
> free on the second login and would fire their checks. The owner keeps the vanilla grant (no
> firewall, no save rewrite) and removes their **locations** from the catalog instead; the
> items stay because the AP item still gates equipping. The mod has a frozen exclusion set
> (`{24, 33, 45}`) and reports `questGranted=3 skipped=N` in F1; it never logs an
> `unknown location key` warning for them. The other four `GetFromNpc` pool crystals are out
> of scope until their own quests reach `Reward`.

**Client-side refresh is separate.** A quest write made at `GetStatusFromServer` is not
visible to the lobby checks until `QuestNetWorkHandler.GetQuests()` runs again, because
`OnLoginSuccess` fetches quests before that seam. The MVP had to call it explicitly
(§4.7).

## 7. What breaks if story flags are written

1. **`HandIn` grants characters' currency.** Ten quests give `4001`; `HandIn` calls
   `AddResource` on the whole reward list. A "complete all quests" bootstrap would unlock
   characters outside the AP item stream.
2. **`CheckQuestStatus` cascades.** Setting one late main quest to `Reward` makes the next
   login mark and hand-in every earlier main quest. This is easy to trigger accidentally
   and grants rewards.
3. **`Finished` is not stable.** `copyCorrectQuest` re-checks targets for `Finished`
   quests and demotes them. A forced `Finished` for a cut-scene quest will revert.
4. **`FinishAllDialogue` is all-or-nothing.** It marks console and content-locked rows,
   loses `result`/counterpart/group data, and the mutex cleanup can delete some entries.
   It does not grant dialogue rewards (the `reward` arrays are empty in this build), but it
   can leave the ending/plot UI in a state the player never saw.
5. **`CheckTask`/`FinishTargetTask` are global.** They progress achievements and grant
   task rewards (skins/music/decorations) and can trigger `FinishMachievementTask` quest
   targets.
6. **`stdTryTimes` is not a story flag.** It controls the tutorial (`91Newbie_...`), the
   first Normal dungeon (`1000`), and records. Faking it changes the run, not just the UI.
7. **`finalBossPass` is the ending/inherit flag.** Setting it enables the ending/settings
   path and the save "inherit" UI; it is not needed for V1.
8. **DLC actors are re-derived.** `CheckActor` deletes an actor whose content tag is
   locked; the AP character grant must respect DLC ownership (#21).
9. **`FixModeHeat` overwrites difficulty state** on every login; see §5.4.
10. **The MVP confirmed the safe path.** Writing the main chain in order to `Reward`
    without `HandIn` kept `4001` at 0 and opened the lobby locks (§4.7).
11. **A full quest write is not safe.** [Discovery 46](46-complete-tutorial-quests.md)
    enumerated all 71 PC quests and found two hard blockers: `CheckCrystalStatus` would
    grant four extra `GetFromNpc` crystals that still have locations (15/23/34/43), and
    quest 32 re-locks plot fragments and shows the ending door. The largest safe set is the
    32-quest subset in §Recommendation there.

## 8. "Completed save" / new game plus

There is no single unlock-all path.

| Path | What it does | Why it is not reusable |
|---|---|---|
| `ServerModel.CreateInitDataSave()` | Empty `DataSave` with all models initialized | It is the *empty* save, not a completed one |
| `ArchiveStrategy.InheritArchive(from, to)` + `ServerModel.Inherit` | Creates an init save and copies fields listed in `ArchiveInheritFields` (19 models: `baseActorPack`, `fesActorPack`, `conscious*`, `dungeonInfo.record`, `heatRecord`, `availableMode/currentMode`, skins, music, tasks, achievements, …) | It copies the AP-controlled progression (characters and progression records, including potential-combo records); using it would duplicate them. It is the archive "Inherit" action, not a story skip |
| `ModelPlayer.Login()` migrations | `InitPlayerResource`, `CheckActor`, `CheckQuestStatus`, `InitDungeonMode`, `FixModeHeat`, `CheckStage3BUnlockStatus`, `InitCrystalTask`, … | Additive, not a completion path; some steps hand in quests |
| GM `OnFinishAllDialogue` (`window/gmwindow.js`) | Marks all dialogues finished; quest loop calls `QuestDebug` which is **empty on PC** | Quest half is dead; dialogue half is all-or-nothing |
| `STPlayerBase.gameFinished` / `newGameRound` | Fields exist in the schema | No reader in this build |

`DataSave.finalBossPass` is set from `ModelClientCustomData.finalBossPass`, which is set by
`BattleFinalBossRun` after the final boss. It gates the plot-drop-after-final setting and
the inherit feature, not the run loop.

## 9. Pitfalls

1. **`ContentUnlockUtil` is its own module export.** Use
   `require('Core/Util').ContentUnlockUtil`, not `U.ContentUnlockUtil` (the latter is
   `undefined`; this probe repeated the discovery 04 §9.4 mistake).
2. **`QuestUtil.QueryQuestStatus` is an instance method.** Use
   `QuestUtil.Instance.QueryQuestStatus(id)`. The probe's static call was an error; the
   correct status can also be derived from `DB.Quest.QuestData` (`FinishedList` → `Reward`,
   else `QuestList` state, else `None`).
3. **Dead gate rows exist.** `LobbySwitchConfig` 104/107 reference guide ids
   `BreedPrep1`/`HeatMenuOpen` that do not exist; `FindById` returns `null` and the row
   never applies. Do not "fix" them by creating guides.
4. **`LockHeat` and `HeatSystemUnlock` are dead.** No reader and no row.
5. **`EnterBreedLock` is dead data.** The run entrance is never story-locked in this build.
6. **`QuestDebug`/`QuestOutput` are stubs on PC.** The GM "skip life" button only marks
   dialogues.
7. **`gameFinished`/`newGameRound` are dead fields.**
8. **`Finished` ≠ persisted.** Use `Reward` for a terminal state; `Finished` is re-validated.
9. **`CheckQuestStatus` auto-hand-ins.** See §7.
10. **The first character is quest 1's `4001`.** AP must supply it (#5).
11. **`PlayerInitRes` has a count-less `4001` entry.** Do not assume it grants an analyzer.
12. **`FesActorPageUnlock` pages are score-based** (10k/30k, 30 per page), not story; they
    are saved fes-actor slots, not the base-character roster.
13. **DLC characters are re-derived/revoked** by `CheckActor`; see #21.
14. **`InitDungeonMode`/`FixModeHeat` re-derive at login**; see #20.
15. **The client quest DB is stale at the `GetStatusFromServer` seam.** Call
    `QuestNetWorkHandler.GetQuests()` after a quest write, before the lobby is created.
16. **`ManualSave` is an instance method.** Use `TsDataSaveManager.Instance.ManualSave()`,
    not `TsDataSaveManager.ManualSave()`.
17. **A server-side character grant does not update `DB.BaseActor`.** Apply the change list
    with `ResourceChange.RC.UpdateChanges(list)`.
18. **The mode pedestal is not a story gate.** Patch `GuideUtils.GetTotalBreedTimes` to
    `max(1, value)` instead of writing `tryTimes`/`stdTryTimes`.
19. **The Hibiki grant branch was not exercised by the MVP** (the slot already owned 3
    actors); test it in the implementation issue.

## 10. Evidence index

JS (decrypted `js_dump`):

| Symbol | File |
|---|---|
| `GuideUtils.GetGuideLockStatus`, `CheckGuideReq`, `GetTotalBreedTimes` | `gameplay/guide/guideutils.js` |
| `BattleLobbyLockSwitch.RefreshStage` | `gameplay/battle/battlelobbylockswitch.js` |
| `BattleLobby.RefreshLockRegion` (elevator) | `gameplay/battle/battlelobby.js` |
| `Lobby.OnIModeSelectClick`, `HeatUtil.OpenHeat` | `window/lobby.js`, `gameplay/heat/heatutil.js` |
| `ModelQuest` (`GetCurrentQuestInfo`, `HandIn`, `SetQuestFinish`, `CheckQuestStatus`, `QuestDebug`) | `server/model/quest.js` |
| Quest API handlers | `server/views/quest.js`, `gameplay/quest/questnetworkhandler.js` |
| `QuestUtil.QueryQuestStatus`, `CheckExlcudeByAssignQuest` | `gameplay/quest/questutil.js` |
| `ModelPlotDialogue` (`FinishAllDialogue`, `PromoteDialogue`, `checkPlotDialogue`) | `server/model/plotdialogue.js` |
| Dialogue server filter | `server/views/plot.js` |
| `ContentUnlockUtil` / `U` | `core/util.js` |
| `CommonUtils.CheckUnlocked`, `DropPlotFragment` | `server/module/common.js` |
| `ModelPlayer.Login`, `InitDungeonMode`, `FixModeHeat`, `CheckActor`, `ChangeBaseActor`, `CheckStage3BUnlockStatus`, `CheckCrystalStatus`, `RecoverPlayerStatus` | `server/model/player.js` |
| Character unlock UI | `gameplay/battlebreedprepare/sceneuiheroselect.js`, `battleprepareutil.js` |
| `HandleApiResourceConvert` | `server/views/resconverter.js` |
| `HandleApiBreedDungeonEnter`, `ModelBreedDungeon.BreedDungeonEnter` | `server/views/dungeon.js`, `server/model/breeddungeon.js` |
| `ServerModel.CreateInitDataSave`, `Inherit` | `server/model/modelmanager.js` |
| `ArchiveStrategy.InheritArchive` | `archive/archivestrategy.js` |
| `ArchiveEnv.ArchiveCount` | `archive/archiveenv.js` |
| `ModelTask.RefreshTasks`, `FinishTargetTask` | `server/model/task.js` |
| GM "skip life" / heat | `window/gmwindow.js` |
| `Misc` row | `misc.js` (`Xlsx.Misc.All[0]`) |
| Enums `EQuestState`, `EUnlockType`, `LobbySwitchCheckType`, `LobbySwitchOpType`, `EBreedDungeonMode`, `EResourceUnlockType`, `EResourceType` | `gen/pbdef.js` |
| Table schemas `QuestConf`, `PlotDialogueConf`, `LobbySwitchConfig`, `ContentUnlockConf`, `TaskConf`, `BaseActorConf`, `ResourceConvertConf`, `ArchiveInheritFields`, `SMPlayerQuest`, `SMPlayerPlotDialogue`, `STPlayerBase` | `gen/pbdef.js` |

Runtime probe (outside the repository, removed):

* `BbEeStoryGateProbe` — read-only DLL + JS snapshot; output `env0-first.json`
  (pre-login) and `env0.json` (lobby) kept outside the repo (they contain save-specific
  data and must not be committed).

Runtime MVP (outside the repository, removed):

* `BbEeStoryFreeMvp` — write MVP described in §4.7/§5.5; state
  `state-env0.json` and `[MVP]` log lines kept outside the repo. The plugin was removed;
  `BepInEx/plugins` is empty.

## 11. Implementation checklist

For the V1 bootstrap:

1. **Choose the variant.**
   * *Minimal* (§5.1): tutorial skip only; no story writes. The run side is reachable
     behind the `F02R` clamp (§4.4).
   * *Fully open lobby* (§5.5): the MVP-validated sequence. Use this if the product wants
     the whole station open from the first login.
2. Keep the tutorial skip from discovery 04.
3. Add a startup diagnostic (debug log) with: `GuideUtils.GetGuideLockStatus()`,
   `ModelPlayer.GetDungeonAvailableMode()`, `heatRecord.currentLevel`, owned actor count,
   `stdTryTimes`, `elevator2fRequireTask` and quest 8 state. These are the values that
   explain a "stuck" save in support.
4. If fully open: write the main chain `[1,2,3,4,5,6,61,7,8]` + `2000` to `Reward` in
   order, finish dialogue 30000, then `await QuestNetWorkHandler.GetQuests()`. Never
   `HandIn`, never `Finished`, never `FinishAllDialogue`.
5. If fully open: patch `GuideUtils.GetTotalBreedTimes` to `max(1, value)` for the pedestal
   (client only).
6. Ensure a starting character exists before the prep room (#5). If granting it
   server-side, apply the change list with `ResourceChange.RC.UpdateChanges`; do not rely
   on quest 1's `4001`. The Hibiki branch was not exercised by the MVP; test it.
7. Persist with `TsDataSaveManager.Instance.ManualSave()` (or `SaveData()`); the class-level
   call does nothing.
8. Intercept the natural character unlock (`ApiResourceConvert` /
   `ChangeBaseActor`) and the analyzer sources (`4001`, `4091`, `4092`) (#3, #21).
9. Filter potential offers against the AP item state (#11); there is no story gate to
   clear.
10. Keep save isolation (#6) on; all of this is per-save and must not touch vanilla.
11. Handle difficulty/heat in #20 by patching `InitDungeonMode`/`FixModeHeat` or by setting
    the underlying heat state, not by a one-shot `modeMaxHeat` write.
12. Acceptance test on a **fresh AP save with the tutorial skipped**:
    * lobby is reached (proven by #4 and the MVP);
    * fully-open variant: station/elevator open, run entrance and prep room work,
      character selection works, potential selection works, pedestal is interactable;
    * minimal variant: walk to the run entrance without touching story state (`F02R`
      clamp; §4.4);
    * `Item 4001` stays 0 (no analyzer), and only AP-granted characters exist;
    * the character unlock button/shop cannot unlock a character;
    * a potential offer contains only AP-unlocked lines;
    * the state survives a quit/reload (the MVP did not explicitly re-test this).

If a future build moves the run entrance behind `F02R` or the elevator, revisit §5.2:

* satisfy the specific `LobbySwitchConfig` check (quest 8 `Reward`) **without** `HandIn`;
* or set the needed dialogues `finished` (targeted, not `FinishAllDialogue`);
* never set a late main quest in isolation; never call `HandIn` unfiltered; never write
  `Finished` alone; never write the save offline.

## 12. Cross-issue notes

* **#4 (tutorial)** — the skip is the only mandatory story bypass; `stdTryTimes` stays
  untouched, so the first Normal run still uses dungeon `1000`.
* **#3 / #5 (characters)** — characters are bought with `4001`/`4091`/`4092`; ten quests
  award `4001`. The first character is quest 1's analyzer. #3 must block the convert path;
  #5 must supply the starting character. The MVP's slot already owned 3 actors, so the
  Hibiki grant branch was not exercised.
* **#21 (DLC)** — `CheckActor` grants/revokes DLC actors from `contentTag`; a missing DLC
  revokes an AP-granted actor on the next login.
* **#11 (potentials)** — no story state; only the offer filter.
* **#20 (difficulty)** — heat/mode gates are record-derived and re-derived at login;
  `EXPERT_UNLOCK` is task visibility, not the expert-mode gate (`expertUnlockHeat=50`).
  The MVP only patched the pedestal's `totalBreedTimes` gate; it did not force heat/Expert.
* **#9 / #8 (run/boss detection)** — unaffected; `BreedDungeonEnter` validates only DLC
  content tags, not story.
