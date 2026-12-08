# Discovery 46 — Complete every tutorial flag and quest on a new AP save

> Issue: [#172](https://github.com/Magelon-png/BBEeArchipelagoMod/issues/172) — *Discovery:
> complete all tutorial flags and quests on a new AP save*.
>
> **Numbering note.** Issue #172 asked for `43-complete-tutorial-quests.md`. Documents 40, 41
> and 42 were already assigned when the issue was written, and 43
> (`43-reborn-life.md`) and 44 (`44-tactic-rarity.md`) landed before this one, so it is
> **Discovery 46**.
>
> **Status:** code-read against the extracted JS dump of game `1.1.2.147452.0` plus the
> decoded `QuestConf` / `QuestDialogue` / `DBSGuideConf` / `GuideOpen` / `ContentUnlockConf` /
> `Misc` tables. **No production change; no save mutation.** Every claim is tagged:
>
> * **(a)** proven from code or from the decoded tables;
> * **(b)** taken from an existing owner probe or reference document (cited);
> * **(c)** needs a runtime probe — listed in [Open questions / probes](#open-questions--probes).
>
> Sibling documents: [bootstrap](../reference/86-bootstrap.md),
> [04 tutorial skip](04-tutorial-skip.md), [19 unlock game features](19-unlock-game-features.md),
> [mind](../reference/77-mind.md), [crystal zone rules](../reference/117-crystal-zone-rules.md),
> [character firewall](../reference/75-character-firewall.md).

## 0. Answers at a glance

| # | Question | Answer |
|---:|---|---|
| 1 | Every tutorial/guide completion flag, value and writer | There is exactly **one** store: `ModelTutorial.tutorialSteps` (`SMPlayerTutorial`), keyed by `GuideOpen.progIndex`. The 103 `GuideOpen` rows give **69 PC rows → 55 PC keys → 54 real completion flags** (one row has `progValue=0` and is already "finished"). The writer is `GuideManager.SetAndSendGuideProg` / `EndGuide` / `ForceSendStatus`; the tutorial alone uses `GuideNewbie=1`. `stdTryTimes`, `normal_try_times`, `tryTimes`/`GetTotalBreedTimes` are **run counters**, not flags. `DBSGuideConf`'s 24 rows are **not** tutorial flags at all: they are record-derived collection cards driven by console-quest content tags and are unreachable on PC except one `BlessCollectAll` card. |
| 2 | Can all guides be written in one whole-map call? | **Yes.** There is no map setter, but `CurProgs[key]=value` for every key followed by **one** `ForceSendStatus()` posts the complete map — that is the game's own `SideLoader.SetGuideProgress` path (a). Side effects: `AllOpenGuides` becomes empty, so no guide window, tip, quick-guide or audio tip ever starts; no task, achievement or reward is granted (`FinishSteps` calls `AddResource(TutorialReward, 0)` with an empty list, and `GuideOpenRewardConf` is empty — b). The only visible loss is the first-lobby intro dialogue `10000` (`FirstLobbyEnterPC`, `progIndex=GuideBreed=1`). |
| 3 | All PC quests, classification, exclusions | **71 PC rows** = 34 main (`questType=1`) + 26 branch (`2`) + 11 final (`3`); full table in [Appendix A](#appendix-a--71-pc-quests). 175 total rows = 71 PC + **72 mobile** (same ids, plus 221/222, without 231) + **32 console** (ids `91100..912100`). Mobile/console rows must be excluded: `GetCurrentQuestInfo` filters by `DB.PlatformXlsxVal` and the save map is keyed by bare id. |
| 4 | Safest terminal state | **`Reward` + `needFinishPrompt=false`.** `Reward` is the only state `copyCorrectQuest` does not re-derive (a). `Finished` is re-checked on every login: 55 of the 71 PC quests would be demoted to `InProgress` (their gameplay targets are unmet); the 16 dialogue-only quests would survive but stay in the quest menu as "claim me" entries. `HandIn` is never needed and must never be called. |
| 5 | Cascade / reward safety | Writing **all 71** to `Reward` makes `ModelQuest.CheckQuestStatus` a no-op (every earlier main quest hits the `state == Reward → continue` branch), so nothing is handed in. `RecoverPlayerStatus` still *attempts* one `Item 4001` (quest 5 `Reward` + exactly one actor + zero analyzers) but the #75 firewall drops it. `CheckCrystalStatus` is the real problem: it grants **7** quest crystals instead of 3. No `BaseActor`/potential reward exists; `FesActor`, `4091`/`4092`, currency, decorations and item `9001` are `HandIn`-only and therefore never granted. The 32-quest partial set is GO **provided probe P1 confirms** that no written quest is the `ConsciousCrystalConf.params[0]` of crystal `15/23/34/43`; if P1 disagrees, exclude the offending quest (a for the `QuestConf` reward rows, c for `ConsciousCrystalConf.params[0]`). |
| 6 | AP firewall | `Item 4001` stays **0** (attempt dropped by #75, visible as `droppedToken`). `4091`/`4092` stay **0**. Crystals go from **3** (#115's observed set) to **7**: `15, 23, 34, 43` join `24, 33, 45`, and the four extra ones **do** have locations, so a full write breaches #115/#77 unless the frozen set grows. #75 and the ledger are untouched. The partial 32-quest set is GO **provided P1 confirms** that no written quest is the `params[0]` of `15/23/34/43`; if P1 disagrees, exclude the offending quest (a for the `QuestConf` reward rows, c for `ConsciousCrystalConf.params[0]`). |
| 7 | Dialogue 30000 | **Still needed, and still enough**, as long as quest **32** is *not* written. Row 105 of `LobbySwitchConfig` (`DialogNotFinish 30000 → PlotFragmentLock`) and `plotFragmentMisc.dropConditions` (`PreDialog 30000 Any` **+** `NotQuestState 32 Reward`) make 30000 the plot-fragment switch. Writing quest 32 flips rows 106/108 on, which **re-locks** plot fragments and shows the ending door — a regression, not a gain. |
| 8 | Authoritative new-save predicate | `TsDataSaveManager.LoadData` computes `isNew = !ArchiveStrategy.HasArchive(ActiveSlot)` and the runtime mirrors it as `lifecycle.isNew` / `GameGate.IsNewSave` (a). It is true for exactly **one** load, so it is the *authority* but not the gate. Gate on `armed && saveLoaded && loginSeen && normal_try_times === 0 && <set not already complete> && !lobbyApplied`; existing saves are protected by `armed` (#71 isolation) and by `normal_try_times != 0`. |
| 9 | Write seam and idempotence | The existing `GuideManager.prototype.GetStatusFromServer` postfix is still the right seam (quests are fetched before it, the lobby is created after it). After the writes: `await QuestNetWorkHandler.GetQuests()` (mandatory) then `TsDataSaveManager.Instance.ManualSave()`. A save while `_isSaving` is retried because `SavePending` is part of `ApBootstrapSnapshot.EnsureKey`. A restart re-finds every key at its target value and posts nothing. |
| 10 | UI and diagnostics | No claim prompts: `Reward` quests land in `rewardQuestId`/`FinishedList`, which is **not** `QuestList`, and `ShowQuestRedTip` only iterates `QuestList` with `needFinishPrompt`. Proposed F1 additions: `guides=<done>/<total>`, `quests=<reward>/<pc>`, `questHist={…}`, `crystals=<owned>`, `tokens=<dropped>`, plus the existing `item4001`. |
| 11 | Recommendation | **Guide map: GO** (54 keys, one `ForceSendStatus`). **Quest map: partial GO** — write the 10 main quests up to **quest 9** plus the 22 branch quests (`1001–1012`, `2000–2007`, `3100`, `3101`) = **32 of 71**. **NO-GO for the full 71** until #115's frozen crystal set grows to 7 and the `ICEY_PHASE_*` / plot-fragment consequences are accepted. |

---

## 1. The three systems that look like "tutorial flags"

### 1.1 `ModelTutorial` is the only completion store (a)

| Property | Value |
|---|---|
| Model | `Server/Model/Tutorial` → `ModelTutorial extends DataSaveWrapper` |
| Protobuf | `SMPlayerTutorial` (`playerId`, `tutorialSteps`, `rewardedSteps`, `lastStepFinishedTimestamp`) |
| Accessors | `get FinishedSteps()` = `data.tutorialSteps`; `get RewardedSteps()` = `data.rewardedSteps` |
| Server write | `ModelTutorial.FinishSteps(map, res)` — `data.tutorialSteps = U.DeepCopy(map)` (**replaces the whole map**), raises `rewardedSteps` to the same values, then `ModelPlayer.AddResource(TutorialReward, 0)` |
| Client write | `GuideManager.SetAndSendGuideProg(key, value)` → `CurProgs[key] = value` → `ForceSendStatus()` → posts **all** of `CurProgs` |
| Read | `GuideManager.GetStatusFromServer` copies `res.finishedSteps` into `CurProgs`; `GetGuideProgByIndex(key)`; `IsGuideFinished(row)` = `prog >= progValue` |

Everything a "tutorial flag" can be lives in that one map. There is no second tutorial
record: `customData["NewbieTutorial"]` has **no reader** in this build (b, discovery 04 §3.2).

### 1.2 What is a run counter, not a flag (a)

| Field | Model | Role | Why it is not a completion flag |
|---|---|---|---|
| `stdTryTimes` | `ModelPlayerNewDungeonInfo.dungeonInfo.record` | finished standard runs | Only feeds `ContentUnlockConf` `91Newbie_StdDungeonTimes<1`; no guide key |
| `arcTryTimes` | same | finished console runs | console only |
| `normal_try_times` | `GetBreedDungeonRecord()` | normal dungeon attempts | #86 fresh-save predicate; `RecoverPlayerStatus`, `elevatorUnlock*` |
| `record.tryTimes[dungeonId]` | same | per-dungeon attempts | summed by `GuideUtils.GetTotalBreedTimes()` for the `IModeSelect` pedestal |
| `heatRecord`, `modeMaxHeat`, `actorMaxHeat` | `ModelPlayerNewHeatRecord` | difficulty records | #20/#87 |

`normal_try_times` is the value the bootstrap already uses; none of these should be written
by a "complete all quests" pass.

### 1.3 `DBSGuideConf` (24 rows) is not a tutorial table (a)

`DBSGuideConf` is consumed only by `server/views/record.js` (`RefreshStatus` / `ConsumeStatus`)
and `window/dbsguide.js`. The status is stored in `SMPlayerExtraState.DBSGuideStatus`
(`curGuideStstus`, `blessCollectAll`, `consciousUnlock`, `consciousLevelUp`, `fesActorScore`,
`bossrushScore`) and is **recomputed from run records**; nothing reads or writes
`tutorialSteps`.

| Unlock tag of the row | Rows | Reachable on PC |
|---|---:|---|
| `QUEST_91600_FINISH`, `QUEST_91900_FINISH`, `QUEST_911600_FINISH`, `QUEST_912100_FINISH(_NOT)`, `QUEST_912100_FINISH_NOT_AND_911800_FINISH`, `QUEST_91700_FINISH`, `QUEST_91800_FINISH`, `QUEST_911800_FINISH` | 19 (ids 1, 2, 3, 5–13, 17–23) | **No** — those are platform-3 quests (`91100..912100`), never created on a PC save |
| `BASE` | 4 (ids 4, 14, 15, 16) | 14 (`Console_Phy_HeroCanBeUnlcok`) and 16 (`XboxPC_Phy_HeroCanBeUnlcok`) are console/Xbox `contentTag`s; 15 needs `PC_Phy_HeroCanBeUnlcok` (more than one `Item 4001`, blocked by #75); **only row 4** (`BlessCollectAll`, `contentTag BASE`) can apply today |
| `FinalTrialSkin_Shop` | 1 (id 24) | PC condition is `CurrentPlatform Pc` **and** `PassFinalBoss` (36), so it needs the final boss |

Verdict: the 24 rows contribute **zero** writable completion flags and zero side effects for
this issue. Any row that can appear is derived from real runs.

### 1.4 `GuideOpen` — 103 rows → 69 PC rows → 55 PC keys → 54 completion flags (a)

Two platform filters matter:

* `refillGuideBuf` keeps a row when `enablePc` is non-zero (the PC branch of
  `IsMobile` / `UseArcPlot`);
* `IsGuideFinished(row)` compares `CurProgs[progIndex] >= progValue`, so a key is "complete"
  at its **maximum** `progValue` across the PC rows that share it.

The full flag set is in [Appendix B](#appendix-b--54-pc-guide-completion-flags). The 19 keys
that are **not** PC-enabled and must be excluded are: `BreedResult`, `ConsoleFinalBossPrepare`,
`ConsoleTipCellsFinished`, `ConsoleTipDBSGuideOpen`, `ConsoleTipIceyFinished`,
`FirstLobbyEnter` (mobile), `GuideBreedConsole`, `LargeScreen`, `PlotConsole`,
`TipChangeHeatConsole`, `TipChipOpen`, `TipCoopBreedConsole`, `TipCrossOverOpenConsole`,
`TipDoubleBless`, `TipHeatOpenConsole`, `TipOverload`, `TipShowStage3BUnlockTipArcPlot`,
`TipToGetPlotConsole`, `UnlockFirstActor`.

`TeamPvePhaseFiveFinalBossSelectTip` is PC-enabled with `progValue = 0`, so
`IsGuideFinished` is already true; it is not a flag and must not be written (writing 0 is a
no-op anyway).

### 1.5 Who increments a key (a)

| Path | Scope | Notes |
|---|---|---|
| `GuideManager.EndGuide(id)` | one row | `FindById` only sees **unfinished, platform-enabled** rows, then `SetAndSendGuideProg(progIndex, progValue)` |
| `GuideManager.OnNotifyEvent` → `startQuickGuideImp` | one row | quick guides call `EndGuide` after showing the tip |
| `GuideUIBase` close handlers | one row | the guide window's own "done" path |
| `BattleTutorial.SkipTutorial` / `NewbieTutorialEnd` | `GuideNewbie=1` | the path #86 mirrors |
| `SideLoader.SetGuideProgress(map)` | whole map | assigns `CurProgs` then `ForceSendStatus()` — the only whole-map writer |
| `SideLoader.ResetAllGuides()` / `TrialVersionUtil.ReplayTutorial` | inverse | zeroes `CurProgs` and posts |
| server `ModelTutorial.FinishSteps` | whole map | replaces `tutorialSteps` with the posted map |

`SetAndSendGuideProg` is **monotonic** (`if (value <= current) return`), so raising a key can
never lower another.

---

## 2. A whole-map guide write is possible (a)

```js
var g = GuideManager.Instance;
for (var key in map) {
    if (g.GetGuideProgByIndex(key) < map[key]) { g.CurProgs[key] = map[key]; }
}
await g.ForceSendStatus();          // one POST, complete map, then refillGuideBuf()
```

That is exactly `SideLoader.SetGuideProgress` (`CurProgs[k]=v` loop + `ForceSendStatus`).
`SetAndSendGuideProg` cannot take a map: it accepts one `(index, value)` and posts the whole
map anyway, so 54 calls would be 54 POSTs (correct but noisy).

### 2.1 Side effects

| Effect | Verdict | Evidence |
|---|---|---|
| Guide windows / tips / quick guides / audio tips | **gone** — `AllOpenGuides` (unfinished ∩ platform) becomes empty, so `OnNotifyEvent` finds no candidate | (a) `refillGuideBuf`, `OnNotifyEvent` |
| Guide rewards | none — `FinishSteps` calls `AddResource(TutorialReward, 0)` with an empty resource list; `GuideOpenRewardConf` is empty in this build | (a) + (b) discovery 04 §6.1 |
| Tasks / achievements | none — no `CheckTask` on this path; `AchievementConf` has no guide-driven row | (a) `EndGuide`, `ForceSendStatus` |
| Analytics | `AnalyticUtil.ReportFinishStep(key, value)` once per changed key | (a) `FinishSteps` |
| First-lobby intro dialogue `10000` | **never plays** (`FirstLobbyEnterPC`, `progIndex=GuideBreed=1`; writing `GuideBreed=4` finishes it) | (a) `GuideOpen` row |
| Lobby locks | no change: the only `GuideNotPassed` rows (`104 BreedPrep1`, `107 HeatMenuOpen`) reference ids that do not exist, and `GuidePassed` treats a missing row as passed | (a) `GuideUtils.CheckGuideReq` + (b) discovery 19 §2.1 |
| `DB.GuideProgressChanged` | **not** fired by a direct `CurProgs` assignment (only `SetAndSendGuideProg` fires it); its only consumer is `BattleLobbyLockSwitch.onGuideChange → RefreshStage` | (a) |
| `refillGuideBuf` | runs after the POST, so the in-memory "open" list is rebuilt | (a) |
| Save persistence | `Views.MakeResponse` marks the save dirty (a); still call `ManualSave` once for determinism | (a) |

Because `GuideProgressChanged` is not fired by the direct path, either call
`SetAndSendGuideProg` for the keys that matter, or accept that the lobby lock refresh happens
on the next `RefreshStage` (the #86 wrapper forces the pedestal there anyway).

---

## 3. Quest inventory (summary; full table in Appendix A)

* **71 PC rows**, all `platform === 1` (a). Sorted by `id` they are the 34 `isMainQuest`
  rows (1–12, 14–32, 61, 231, 271), 26 `questType=2` branch rows (`1001–1012`, `2000–2007`,
  `3000–3003`, `3100–3101`) and 11 `questType=3` final rows (`6001–6011`).
* `XlsxUtils.MainQuestList.get(PC)` is built by iterating `QuestConf.All` **in table order**
  and collecting `isMainQuest` ids. The decoded table order is
  `1,2,3,4,5,6,61,7,8,9,10,11,12,14,15,16,17,18,19,20,21,22,23,231,24,25,26,27,271,28,29,30,31,32`
  — identical to the #86 chain for its first nine entries (a). This list is what
  `CheckQuestStatus` indexes into, so any partial write must respect *this* order.
* **72 mobile rows**: the same ids as PC **plus `221`, `222`, minus `231`**. They must not be
  written by a PC pass. `GetCurrentQuestInfo` only creates rows for
  `e.platform == DB.PlatformXlsxVal.Value`, and the save map is keyed by bare id, so writing
  `221`/`222` on PC would create orphan entries that no view can resolve.
* **32 console rows**: `91100..912100` (`questMisc.initQuestIdConsole = 91100`). Console-only;
  excluded. They are also the ids behind the `DBSGuideConf` unlock tags.
* **Unlock conditions actually used** (a): `EUnlockType.PreDialog=20` (quest 3000, dialogue
  `90701 Any`), `QuestState=61` (3001/3002/3003 require `15`/`20`/`28` at `4`), `PassFinalBoss=62`
  (6001–6011), `NoDeadCell=64` (3101). A direct `Reward` write bypasses all four — that is a
  fabricated state, not an error, but quest 3000 exists only after dialogue `90701`.

### 3.1 Special rows

| Rows | Why they are special |
|---|---|
| `1, 5, 6, 10, 15, 20, 24, 28, 1003, 1007` | reward `Item 4001` ×1 (10 analyzers) — `HandIn`-only, #75 drops them anyway |
| `4, 7, 9, 10, 14, 18, 22` | reward `ConsciousCrystal` 45, 24, 33, 23, 34, 15, 43 — **also** granted by `CheckCrystalStatus` at login |
| `8` | reward `ConsciousCrystalFrag` ×5 — `HandIn`-only |
| `3000, 3001, 3002` | reward `FesActor` 1037011/2/3 (ICEY trial pages) — `HandIn`-only, **not** filtered by the #75 firewall |
| `3003, 3101` | reward `Item 4091` / `4092` (ICEY / The Prisoner) — `HandIn`-only, dropped by #75 |
| `2000–2007`, `30` | reward `Decoration` ×1 each |
| `6001–6011` | `questType=3`, `unlock PassFinalBoss`, reward `Item 9001` ×1/×2 |
| `16` of 71 | only `NpcDialog` targets → `isTargetAchieve` ignores them, so `Finished` would be stable |
| no PC row | no `BaseActor`, no `Plot`/`PlotFragment`, no potential reward |

---

## 4. Terminal state: `Reward`, never `Finished`, never `HandIn`

### 4.1 `copyCorrectQuest` re-derives `Finished` on every login (a)

```js
copyCorrectQuest(q) {
  if (q.state == InProgress || q.state == Finished) {
    row = QuestConf.Get(q.questId, platform, 3);
    if (!row) return [null, false];
    ok = isTargetAchieve(row, q);
    if (q.state == InProgress) { SetQuestFinish(q, ok); return [copy, ok]; }
    /* Finished */ if (!ok) { q.state = InProgress; q.needFinishPrompt = false; }
    return [copy, !ok];
  }
  return [DeepCopy(q), false];
}
```

* `Reward` is returned untouched and pushed into **`rewardQuestIds`**.
* `isTargetAchieve` **skips `EQuestTargetType.NpcDialog` (1)**. So:
  * the **16** quests whose only target is dialogue survive `Finished`;
  * the **55** others are demoted to `InProgress`, appear in the quest menu with 0 progress,
    and can never be completed.
* `SetQuestFinish(q, true)` fires `DB.Quest.Finished` and sets `needFinishPrompt = true`
  (except for `initQuestId`), which is exactly the "claim me" surface we do not want.

### 4.2 What the UI does with each state (a)

| Surface | `Reward` | `Finished` |
|---|---|---|
| Quest menu list (`DB.Quest.QuestData.QuestList`) | absent (`rewardQuestId` goes to `FinishedList`) | **listed** |
| Quest menu empty text | `Quest_FinishAll` when every PC quest is `Reward` (`HasQuest() == false`) | irrelevant |
| NPC bubble (`HandleQuestNpcTip`) | none | `Scene/Bubble_Box_TH_003` |
| NPC interact target (`UpdateStatusData`) | falls through to `Func`/`Dialog` | `"Quest"` |
| Take/hand-in dialogue (`FindQuests`) | absent | present |
| `ShowQuestRedTip` | not iterated | iterated; `needFinishPrompt` rows are POSTed away and one side prompt is shown (`BattleLobby.handleMessage`) |
| Lobby locks that ask for `Finished` | satisfied: `QueryQuestStatus` maps "in `FinishedList`" → `Reward`, and `misc.lobbySceneMisc.elevator2fRequireTask` (`8_3` / `8_4`) accepts `4` | satisfied too (state 3) |
| `CheckQuestStatus` | `continue` (no cascade) | **trigger** — treated as "furthest main quest reached" |

`DB.Quest.QuestData.FinishedList` is a misleading name: it holds the **`Reward`** ids
(`rewardQuestId` is passed as the constructor's second argument). `QueryQuestStatus` returns
`Reward` for anything in it.

### 4.3 Verdict

`state = Reward`, `needFinishPrompt = false`, entry created with `createQuest(id)` when
missing. `progress`, `record` and `takeTimestamp` stay at their defaults; no reader looks at
them for a `Reward` quest.

---

## 5. Cascade and reward safety with every PC quest written

### 5.1 `CheckQuestStatus` (a)

```js
CheckQuestStatus() {
  const list = XlsxUtils.MainQuestList.get(platform);
  const reached = Object.values(Quests)
    .filter(q => list.includes(q.questId) && q.state >= Finished)
    .map(q => list.indexOf(q.questId)).sort((a, b) => a - b);
  if (!reached.length) return;
  const last = reached[reached.length - 1];
  for (let i = 0; i < last; i++) {
    const q = Quests[list[i]];
    if (q) { if (q.state == Reward) continue; } else UnlockQuest(list[i]);
    SetQuestFinish(Quests[list[i]], true);
    HandIn(list[i]);                       // <-- grants the whole reward list
  }
  if (Quests[list[last]].state == InProgress) { /* reset record + progress */ }
}
```

Consequences:

* **All 34 mains `Reward`** → every index before the last (0…32) hits `continue`, and the
  last slot (index 33, quest 32) is `Reward` too. **Zero `HandIn`.** This is the only write
  set in which the cascade provably cannot fire.
* **A missing or non-`Reward` quest in the middle** (`10`, `14`, `18`, `22`, …) is force
  finished **and handed in** as soon as any *later* main quest is `Reward`.
* **A missing suffix** is safe: the loop stops at the furthest reached index. Writing mains
  `1…9` and nothing after is therefore cascade-free even though 24 mains are missing.
* If a main quest is created by the cascade, `UnlockQuest` sets `state = Unlock` and then
  `SetQuestFinish` + `HandIn` run in the same pass — `HandIn` calls
  `ModelPlayer.AddResource(Quest, ...row.reward)`.

### 5.2 Reward grants are `HandIn`-only, with two exceptions (a)

| Resource | Source | Granted by a direct `Reward` write? |
|---|---|---|
| `Item 4001` ×10, `4091`, `4092` | `HandIn` → `AddResource(Quest, …)` | **No** (and #75 drops them anyway) |
| `Currency 1` ×23 650 total | `HandIn` | No |
| `Decoration` ×9, `Item 9001` ×14 | `HandIn` | No |
| `FesActor` 1037011/2/3 | `HandIn` | No — **and the #75 firewall would not stop it** |
| `ConsciousCrystal` 15/23/24/33/34/43/45 | `HandIn` **and** `CheckCrystalStatus` | **Yes, at the next login, via `CheckCrystalStatus`** |
| `ConsciousCrystalFrag` ×5 | `HandIn` | No |
| `BaseActor`, potential | — | no such reward exists |

### 5.3 `RecoverPlayerStatus` (a)

```js
RecoverPlayerStatus() {
  if (ModelQuest.GetQuestState(5) == Reward) {
    const tokens = GetItemCount(4001), actors = Object.values(baseActorPack.dict).length;
    if (tokens == 0 && actors == 1) AddResource(PlayerInitialize, 0, {Item, 4001, 1});
  }
}
```

Every AP new save after #75 owns **exactly one** actor and **zero** analyzers, so once quest 5
is `Reward` (already true in the #86 chain) the guard fires on **every** login. The #75
`ModelPlayer.AddResource` firewall deletes `Item 4001` "from any source", so the wallet stays
0 and the drop is counted (`droppedToken`). This is worth a diagnostics assertion because it
is the one place where a *vanilla* rule tries to hand out an AP currency.

### 5.4 `CheckCrystalStatus` (a, ids from b)

```js
for (const row of ConsciousCrystalConf.All)
  if (row.platform == PC && !HasConsciousCrystal(row.id)
      && row.type == ETaskType.GetFromNpc
      && ModelQuest.GetQuestState(parseInt(row.params[0])) == Reward)
    AddResource(PlayerInitialize, 0, {ConsciousCrystal, row.id, 1});
```

The seven `GetFromNpc` crystals are `15, 23, 24, 33, 34, 43, 45` (b, discovery
117 §"Why these checks are excluded"; `15` is explicitly quest 18). Their quests are
`18, 10, 7, 9, 14, 22, 4` by the `ConsciousCrystal` reward rows in `QuestConf` (a), but the
code enforces `ConsciousCrystalConf.params[0]`, which is item **(c)** for every row — probe
P1 below is what makes the two mappings agree. Writing all 71 puts **all seven** reward quests
in `Reward`, so all seven crystals are granted at the next login regardless of the mapping.

The grant is idempotent by crystal id and runs before `ModelQuest.CheckQuestStatus` in
`ModelPlayer.Login`, so it sees the persisted `Reward` states.

### 5.5 Content unlocks: only main quests flip a tag (a)

`ContentUnlockConf` has **71 rows** with a `QuestState` condition (console-quest rows for
`91100..912100`, PC content rows for the rest). Every id in the `1..32` range has a
`QUEST_<id>_FINISH` tag (`QuestState <id> >= 4`); **31** of those ids are real PC quests —
`13` does not exist in `QuestConf`, so `QUEST_13_FINISH` can never fire. `QUEST_1_FINISH_NOT`
is the inverse. **No** tag exists for `61`, `231`, `271`, `1001–1012`, `2000–2007`,
`3000–3003`, `3100–3101` or `6001–6011`.

Two extra tags compose quest checks:

| Tag | Condition | Effect of a full write |
|---|---|---|
| `ICEY_PHASE_1` | `QuestState 8 >= 4` **and** `QuestState 3000 >= 1` | unlocked |
| `ICEY_PHASE_2/3/4` | `15`/`20`/`28 >= 4` **and** `3001`/`3002`/`3003 >= 1` | unlocked |
| `BUFA_18_QUEST`, `BUFA_30_QUEST` | `QuestState 18/30 >= 4` | unlocked |
| `QUEST_14_FINISH_AND_BattleChallengeFinish<31` | `14 == 4` and a challenge row | not satisfied (challenge record is real) |

So a full write **unlocks 31 `QUEST_*_FINISH` tags plus the four `ICEY_PHASE_*` tags**. The
consumers of a tag are data-driven (`PlotDialogueConf.conditions`, `LobbySwitchConfig`
`ContentUnlockTag`, `TaskConf`, shop/guide data). Which rows flip is a table question, not a
code question — item **(c)**.

### 5.6 Lobby rows that a full write turns back on (b + a)

`LobbySwitchConfig` (12 PC rows, discovery 19 §2.1) plus `Misc`:

| Row | Check | Effect |
|---|---|---|
| 102 / 103 | `QuestStatus 8 == Finished` / `Reward` | unlocks `F02R` (wanted) |
| 105 | `DialogNotFinish 30000` | clears `PlotFragmentLock` (wanted) |
| **106** | `QuestStatus 32 == Reward` | **sets `PlotFragmentLock = true`** |
| **108** | `QuestStatus 32 == Reward` | **switches F2 to the `Ending` door** |
| 111 / 112 | `QuestStatus 2000 == Finished` / `Reward` | unlocks `F1_2Achievement` (wanted) |
| `plotFragmentMisc.dropConditions` | `PreDialog 30000 Any` **and** `NotQuestState 32 Reward` | plot fragments stop dropping once quest 32 is `Reward` |

Writing **quest 32** therefore cancels the #86 story opening. Writing everything *except* 32
keeps the station open and the plot fragments dropping.

---

## 6. AP firewall after a new save

### 6.1 Expected counts

| Quantity | #86 today (first session) | #86 today (2nd login) | Full 71 write (2nd login) |
|---|---:|---:|---:|
| `Item 4001` | 0 | 0 (1 attempt dropped) | 0 (1 attempt dropped) |
| `Item 4091` / `4092` | 0 | 0 | 0 |
| Quest crystals owned | 0 | 3 (per #115; see note) | **7** |
| `FesActor` from quests | 0 | 0 | 0 |
| Decorations from quests | 0 | 0 | 0 |
| Currency from quests | 0 | 0 | 0 |
| `Item 9001` | 0 | 0 | 0 |
| Owned `BaseActor` | #75 grant only | same | same |
| Potentials | AP pool only | same | same |

The 3 crystals in column 3 are the ones #115 observed on a bootstrapped save, and **that
total cannot be explained by the `QuestConf` reward rows alone**: with the #86 chain
(`1,2,3,4,5,6,61,7,8` — quest 8 rewards only `ConsciousCrystalFrag` ×5 and quest 9 is not
written) the reward rows give **2** crystals, `45` (quest 4) and `24` (quest 7). Quest 9
grants `33`, so either `ConsciousCrystalConf.params[0]` for `33` is a quest inside the chain
(e.g. 8), or #115's three-crystal observation came from a progressed save. **P1 must also
explain the third crystal**, not just the four extra ones. The exact `params[0]` split is item
**(c)** (a for the `QuestConf` reward rows); the full-write total of **7** does not depend on
it, because all seven reward quests become `Reward`.

### 6.2 Does the full write bypass #75 / #77 / #115?

* **#75 (characters): no bypass.** No quest reward is a `BaseActor`. `Item 4001/4091/4092`
  are dropped by the `ModelPlayer.AddResource` firewall from every source, including
  `RecoverPlayerStatus` and `HandIn`. The conversion block and the DLC refusal are untouched.
* **#77 (mind): no item bypass, but a diagnostics mismatch.** Crystal *items* still gate
  equipping, so a granted crystal is visible but unusable until its AP item arrives. However
  `ApMindCatalog.QuestGrantedCrystalIds` is frozen to `{24, 33, 45}` and `SendCrystals` only
  skips those. With a full write, `15/23/34/43` are owned **and have locations**, so the
  watcher sends **4 extra checks** on the first login after the write while `questGranted=3`
  and `skipped` stay at 3 — the F1 line under-reports the quest-granted set by four.
* **#115 (quest-granted crystal locations): bypassed.** The world catalog removed the
  locations of exactly three crystals. A full write adds four more that still have
  locations. That is the single hard blocker for the full set.

---

## 7. Dialogue and story

* **Dialogue `30000` is still needed** and is now the *only* plot-fragment switch that a quest
  write does not already satisfy (b `LobbySwitchConfig` 105 + a
  `plotFragmentMisc.dropConditions`). Keep the existing
  `UnlockDialogue(30000)` + `finished = true` write.
* **Quest 32 must not be written** (see §5.6), otherwise row 106 re-locks plot fragments and
  row 108 shows the ending door.
* Marking `30000` finished also feeds `TaskUtil.CheckTask(TriggerP0PlotP1Result, 1, …ids)`
  from `GetPlayerPlotDialogue()`, the same side effect #86 already has today.
* **Visible plot side effects of a full write**: 31 `QUEST_*_FINISH` tags unlock, so
  `ModelPlotDialogue.checkPlotDialogue` creates an unfinished entry for every dialogue whose
  conditions now pass — the station fills with story NPC dialogue markers. `FilterPlatformDialogues`
  still removes content-locked rows. Dialogue rewards are empty in this build (b), and
  `PromoteDialogue` is only reached by actually talking, so no reward is granted by the write.
* **`GameFuncExclude`** (`QuestUtil.CheckExlcudeByAssignQuest`) hides NPC functions
  (`EnterChallenge`, `PDABless`, `Open_PveTeamMatch`, `EnterFinalBossSu`, …) when the listed
  quest is in `FinishedList` at or above a state. Completing every quest can therefore
  *remove* lobby NPC interactions. The table is not decoded — item **(c)**.
* No achievement or task is progressed by a quest write (`CheckTask` is only called from
  dialogue/task paths, not from state assignment).

---

## 8. New-save detection

| Candidate | Where | Behaviour (a) | Verdict |
|---|---|---|---|
| `lifecycle.isNew` / `GameGate.IsNewSave` | `js/bbee_runtime.js` wraps `TsDataSaveManager.LoadData` and evaluates `!ArchiveStrategy.HasArchive(ActiveSlot)` **before** the load | `true` for exactly one load of a never-written slot; `null` after `UnloadData` | authoritative for "this is a brand-new save file", unusable as a retry predicate |
| `normal_try_times === 0` | `ModelPlayer.GetBreedDungeonRecord()` | stays `0` until the first normal run ends | the durable predicate #86 already uses |
| `lobbyApplied` | JS `state`, reset by `syncSaveState()` on a `loads`/`slot` change | one write per save load | idempotence within a session |
| `GuideNewbie >= 1` | `GuideManager` | set by the same pass | tutorial dedupe only |
| all keys at target | JS, computed | — | the natural "already done" test |

**Recommended predicate.**

```
armed
&& saveLoaded
&& loginSeen
&& normal_try_times === 0
&& <the target set is not already complete>
&& !lobbyApplied
```

`lifecycle.isNew` is intentionally *not* part of the gate: it is the authority that the slot
file did not exist (log it, and use it to explain the state), but it is `false` on the second
load of the same fresh save, which must still be able to finish a failed pass. The
`not already complete` test carries that retry instead.

* A progressed save is protected twice: `armed` is false for a vanilla save (#71 namespace
  isolation), and `normal_try_times != 0` stops the work predicate after the first finished
  run.
* A brand-new AP save that fails mid-write is retried on the next load **and** on the next
  ensure pass in the same session (`EnsureKey` includes `SavePending`).
* A save with 0 runs that was already bootstrapped posts nothing: every key already matches.

---

## 9. Write seam and idempotence

1. **Seam.** `GuideManager.prototype.GetStatusFromServer` postfix, awaited, result returned
   unchanged. `Login.OnLoginSuccess` fetches quests **before** it and calls
   `enterLobbyAct91Plot` **after** it (b, discovery 04 §7.1). Unchanged.
2. **Order inside the pass.**
   1. tutorial (`GuideNewbie`, task, `NewbieTutorial`) — existing;
   2. quest map (main order, then branch), `createQuest` when missing, `state = Reward`,
      `needFinishPrompt = false`;
   3. dialogue `30000` unlock + `finished`;
   4. guide map + one `ForceSendStatus()`;
   5. `await QuestNetWorkHandler.GetQuests()`;
   6. `TsDataSaveManager.Instance.ManualSave()`.
3. **Why `GetQuests()` is mandatory.** Without it the client `DB.Quest.QuestData` still holds
   the pre-seam states, so `GuideUtils.GetGuideLockStatus`, the elevator row and
   `F1_2Achievement` stay stale until some later refresh (b, discovery 19 §4.7).
4. **Save.** `ManualSave()` is synchronous and does not consult the autosave guard, so the
   bootstrap checks `_isSaving === true` first and keeps `savePending` when it is busy. The C#
   `EnsureKey` includes `SavePending`, so the pass is scheduled again.
5. **Restart dedupe.** A second login finds `CurProgs[*] >= progValue` for all 54 keys and
   `state == Reward` for all written quests, so `changed` is empty: no POST, no save,
   `lastAction` has no `lobby`/`skipped`. The write is a pure function of the target map.
6. **Failure handling.** A guide POST failure logs `ApiTutorial set error` and leaves
   `CurProgs` mutated locally but unsaved — the next pass raises the map again (monotonic, so
   a retry is harmless). A quest write has no error path (it is a local assignment); the
   `GetQuests` refresh is the verification.

---

## 10. UI and diagnostics

### 10.1 UI

* **No claim prompts.** `Reward` quests are not in `QuestList`, and `ShowQuestRedTip` only
  looks at `QuestList` rows with `needFinishPrompt`. `needFinishPrompt = false` is therefore
  belt-and-braces, not the mechanism.
* **Quest menu**: empty with `Quest_FinishAll` text only when *every* PC quest is `Reward`.
  A partial set shows the remaining quests normally.
* **NPCs**: `Reward` quests produce no bubble and no `"Quest"` interact target.
* **Guide UI**: nothing ever opens again (no more tutorial tips).

### 10.2 Proposed F1 / startup fields

Extend the `bootstrap=` row (`ApBootstrapSnapshot.Describe`) with:

| Field | Value |
|---|---|
| `guides=<done>/<total>` | PC keys at or above `progValue` / 54 |
| `quests=<reward>/<pc>` | quests in `Reward` / 71 |
| `questHist={Reward:n,Unlock:n,InProgress:n,Finished:n,None:n}` | over the 71 PC ids |
| `written=<list>` | ids created/written by this pass (bounded, e.g. first 8 + count) |
| `crystals=<n>` | `GetConsciousCrystalCount()` (expect 0 on the write session, 3/7 after) |
| `item4001=<n>` | existing |
| `tokens=<dropped>` | cross-reference `characters=… droppedToken=…` so the `RecoverPlayerStatus` attempt is visible |
| `errors` / `lastError` | existing |

Add the same summary to the startup log line (once per `SaveSlot|IsNewSave|DiagnosticsKey`)
and keep `DiagnosticsKey`/`EnsureKey` in sync when the new fields change state.

---

## 11. Proven vs needs probe

| Claim | Level |
|---|---|
| 71 PC / 72 mobile / 32 console rows; 34/26/11 split; table order = `MainQuestList` | (a) tables |
| Guide flag set = 55 PC keys, 54 real, `progValue` per key | (a) tables |
| `DBSGuideConf` is record-derived, console-tag driven, not in `tutorialSteps` | (a) code + tables |
| Whole-map write = `CurProgs` + `ForceSendStatus` | (a) `SideLoader.SetGuideProgress` |
| `Reward` is stable; `Finished` is re-derived and demoted | (a) `copyCorrectQuest` |
| `CheckQuestStatus` cascade and the `continue` escape | (a) `ModelQuest.CheckQuestStatus` |
| `RecoverPlayerStatus` 4001 condition; firewall drops it | (a) code + (b) #75 |
| `CheckCrystalStatus` grants every `GetFromNpc` crystal whose quest is `Reward` | (a) code |
| The 7 crystal ids and the 4 extra | (b) #117 + (a) `QuestConf` rewards; **row `params[0]` = (c)** |
| 31 `QUEST_*_FINISH` tags, `ICEY_PHASE_*`, `BUFA_*` | (a) `ContentUnlockConf` |
| Rows 106/108 re-lock plot fragments / ending door | (b) #19 §2.1 + (a) `Misc.plotFragmentMisc` |
| `isNew = !HasArchive` before `LoadData` | (a) `js/bbee_runtime.js` |
| No quest write grants a task/achievement | (a) code (no `CheckTask` on that path) |
| `GameFuncExclude` hides NPC functions on quest completion | (a) condition code; **the rows = (c)** |
| In-game behaviour of a full 71 write | **(c)** — never executed |

---

## Recommendation

### Guide map — GO

Write all **54** keys from [Appendix B](#appendix-b--54-pc-guide-completion-flags) with one
`ForceSendStatus()` (raise-only guard). Exclude the 19 non-PC keys and
`TeamPvePhaseFiveFinalBossSelectTip` (`progValue = 0`).

Expected result: `AllOpenGuides` empty, no tutorial/tip UI for the rest of the save, no task
or reward, `guide=54/54`.

### Quest map — partial GO (32 of 71)

**Write (32):**

```
main:   1, 2, 3, 4, 5, 6, 61, 7, 8, 9          (in this order)
branch: 1001,1002,1003,1004,1005,1006,1007,1008,1009,1010,1011,1012
        2000,2001,2002,2003,2004,2005,2006,2007
        3100,3101
```

**Do not write (39):**

| Excluded | Count | Reason |
|---|---:|---|
| main `10, 11, 12, 14, 15, 16, 17, 18, 19, 20, 21, 22, 23, 231, 24, 25, 26, 27, 271, 28, 29, 30, 31` | 23 | cascade-unsafe as a *middle* omission once any later main is `Reward`; they also carry crystals `23/34/15/43` (10/14/18/22) and 21 of the 31 content tags |
| main `32` | 1 | re-locks plot fragments (row 106) and shows the ending door (row 108) |
| `3000, 3001, 3002, 3003` | 4 | fabricate an `Explore`-gated chain; with quest 8 already `Reward` this unlocks `ICEY_PHASE_1` (and 2–4 as soon as their mains are written) |
| `6001–6011` | 11 | `PassFinalBoss`-gated `FinaQuest` state that vanilla never produces; no reader found, but no benefit either |

Why this set is safe:

* the furthest main quest reached is **9**, so `CheckQuestStatus` only walks `1,2,3,4,5,6,61,7,8`
  and every one is already `Reward` → no `HandIn`, no `4001`, no currency (a);
* the only crystals whose quests are `Reward` are `45` (quest 4), `24` (quest 7) and `33`
  (quest 8 or 9 — both are in this set), i.e. the three #115 already tolerates; `15/23/34/43`
  stay out. **This bullet is conditional on probe P1**: it is derived from the
  `QuestConf` `ConsciousCrystal` reward rows, while `CheckCrystalStatus` enforces
  `ConsciousCrystalConf.params[0]`. The set is GO *provided P1 confirms* that no written
  quest is the `params[0]` of crystal `15/23/34/43`; if P1 disagrees, exclude the offending
  quest (a for the `QuestConf` reward rows, c for `ConsciousCrystalConf.params[0]`);
* only **9** `QUEST_*_FINISH` tags flip (`1..9`); no `BUFA_*`, no `ICEY_PHASE_*`;
* quest 32 stays out, so plot fragments keep dropping and the station stays open;
* `HasQuest()` stays true, so the quest menu is normal and shows the next vanilla step
  (`10`, plus `1001` and `2001`, which become `Unlock` because their prerequisites are now
  `Reward`). That is three available quests, not spam.

**Prerequisite gap (benign).** Twelve of the 22 branch quests have a `preQuestId` that points
at a main quest this set deliberately does not write: `1002`→12, `1003`→14, `1004`→18,
`1005`→20, `1006`→20, `1007`→22, `1008`→24, `1009`→28, `1010`→28, `1011`→22, `1012`→26 and
`2000`→20 (`1001`→8, `2001–2007`→`2000`, `3100`→6 and `3101`→`3100` are satisfied). This is
stable and harmless because a `Reward` child is terminal (`copyCorrectQuest` only re-derives
`InProgress`/`Finished`, and `GetCurrentQuestInfo` never validates `preQuestId` for an existing
`Reward` entry) and because **no `QUEST_<id>_FINISH` tag exists for branch quests** (§5.5), so
nothing unlocks early. No code path treats a `Reward` child of a non-`Reward` parent as an
error: `preQuestComplete` is only consulted when creating an `Unlock` entry and by
`QuestNeedUnlock` inside `HandIn`, both of which simply return false/no-op for a `Reward`
child. The one visible consequence is cosmetic and delayed: `Reward` quests are not in
`QuestList`, so nothing looks odd on the first login (only `10`, `1001` and `2001` appear as
`Unlock`). The inconsistency surfaces later, as the player completes main 12/14/18/20/22/24/26/28:
the matching branch quest (`1002`, `1003`, `1004`, `1005`/`1006`, `1007`/`1011`, `1008`,
`1009`/`1010`, `1012`, `2000`) is already `Reward`, so it is never offered and its take-dialogue
never plays. Keep the ids; no removal is warranted.

### Write order

1. tutorial (existing): `CheckTask(FinishNewbieTutorial)`, `SetPlayerData("NewbieTutorial")`,
   `SetAndSendGuideProg("GuideNewbie", 1)`;
2. quests in `MainQuestList` order, then the branch list; `createQuest` if missing;
   `state = Reward`; `needFinishPrompt = false`;
3. dialogue `30000`: `UnlockDialogue(30000)` if absent, then `finished = true`;
4. guide map (54 keys) + one `ForceSendStatus()`;
5. `await QuestNetWorkHandler.GetQuests()`;
6. `TsDataSaveManager.Instance.ManualSave()` (skip + keep `savePending` while `_isSaving`).

### Verdict

| Variant | Go / no-go |
|---|---|
| Guides: all 54 PC keys | **GO** |
| Quests: 32-quest set above | **GO** |
| Quests: 47 (`+ 3000–3003, 6001–6011`) | **Not yet** — needs the `ICEY_PHASE_*` and `GameFuncExclude` probe |
| Quests: all 71 | **NO-GO** — breaches #115 (4 new crystal checks), re-locks plot fragments (quest 32) and flips the whole `QUEST_*_FINISH` surface |
| Offline / not armed | **NO-GO** — every write is gated by `armed` |

**Owner decision (2026-12-07):** the 32-quest partial GO is accepted; #173 implements it
(54 guide keys + the 32 quests above). Full 71 remains no-go until #115 grows and the quest-32
regression is resolved.

**Owner follow-up (2026-12-08):** quests **10** ("Power of Mind Crystal"), **11**
("Abnormal IO") and **12** ("Unlimited Potential") are added to the implemented set, so
the live bootstrap writes **35 of 71** quests and omits **36**. Quest 10's reward would
make crystal **23** quest-granted as well; unlike 24/33/45 it has an AP location, so
`bbee_mind.js` v5 drops that `PlayerInitialize` grant and the crystal must be bought
normally (the location then fires on that acquisition). Quests 11/12 grant only currency
and add no crystal. The analysis above is left as the original 32-quest recommendation.

---

## Appendix A — 71 PC quests

`platform === 1` only. `target` uses `EQuestTargetType`; `unlock` uses `EUnlockType`
(`20 PreDialog`, `61 QuestState`, `62 PassFinalBoss`, `64 NoDeadCell`). Rewards are
`HandIn`-only unless noted in §5.2.

| id | preQuestId | isMain | questType | unlock | target | reward | class |
|---:|---:|:--:|---:|---|---|---|---|
| 1 | 0 | yes | 1 | — | NpcDialog≥1 | Item 4001×1 | Main/dialogue-only |
| 2 | 1 | yes | 1 | — | BreedMtimes≥1 | Currency 1×300 | Main/gameplay |
| 3 | 2 | yes | 1 | — | NpcDialog≥1 | Currency 1×100 | Main/dialogue-only |
| 4 | 3 | yes | 1 | — | ConsciousUpToMlevel≥5 | Crystal 45×1 | Main/gameplay |
| 5 | 4 | yes | 1 | — | NpcDialog≥1 | Item 4001×1 | Main/dialogue-only |
| 6 | 5 | yes | 1 | — | BreedWithFesActorMtimes(1)≥1 | Item 4001×1 | Main/gameplay |
| 7 | 61 | yes | 1 | — | FinishBreedPhaseMtimes(1)≥1 | Currency 1×500, Crystal 24×1 | Main/gameplay |
| 8 | 7 | yes | 1 | — | OwnFesActorScore(200)≥1 | CrystalFrag 1×5 | Main/gameplay |
| 9 | 8 | yes | 1 | — | NpcDialog≥1 | Crystal 33×1 | Main/dialogue-only |
| 10 | 9 | yes | 1 | — | BreedWithCrystalMtimes(1)≥1 | Item 4001×1, Crystal 23×1 | Main/gameplay |
| 11 | 10 | yes | 1 | — | NpcDialog≥1 | Currency 1×100 | Main/dialogue-only |
| 12 | 11 | yes | 1 | — | GetPotential≥5 | Currency 1×300 | Main/gameplay |
| 14 | 12 | yes | 1 | — | BattleChallengeIdMtimes(1)≥1 | Currency 1×300, Crystal 34×1 | Main/gameplay |
| 15 | 14 | yes | 1 | — | OwnFesActorScore(500)≥1 | Item 4001×1 | Main/gameplay |
| 16 | 15 | yes | 1 | — | NpcDialog≥1 | Currency 1×100 | Main/dialogue-only |
| 17 | 16 | yes | 1 | — | ActiveDiffFaction(5)≥5 | Currency 1×300 | Main/gameplay |
| 18 | 17 | yes | 1 | — | FinishBreedPhaseMtimes(3)≥1 | Currency 1×600, Crystal 15×1 | Main/gameplay |
| 19 | 18 | yes | 1 | — | NpcDialog≥1 | Currency 1×100 | Main/dialogue-only |
| 20 | 19 | yes | 1 | — | OwnFesActorScore(800)≥3 | Item 4001×1 | Main/gameplay |
| 21 | 20 | yes | 1 | — | NpcDialog≥1 | Currency 1×100 | Main/dialogue-only |
| 22 | 21 | yes | 1 | — | FinishBreedHeat(1)≥1 | Currency 1×800, Crystal 43×1 | Main/gameplay |
| 23 | 22 | yes | 1 | — | NpcDialog≥1 | Currency 1×100 | Main/dialogue-only |
| 24 | 231 | yes | 1 | — | OwnFesActorScore(1000)≥3 | Item 4001×1 | Main/gameplay |
| 25 | 24 | yes | 1 | — | NpcDialog≥1 | Currency 1×100 | Main/dialogue-only |
| 26 | 25 | yes | 1 | — | FinishBreedHeat(20)≥1 | Currency 1×1000 | Main/gameplay |
| 27 | 26 | yes | 1 | — | NpcDialog≥1 | Currency 1×100 | Main/dialogue-only |
| 28 | 271 | yes | 1 | — | OwnFesActorScore(1300)≥5 | Item 4001×1 | Main/gameplay |
| 29 | 28 | yes | 1 | — | NpcDialog≥1 | Currency 1×100 | Main/dialogue-only |
| 30 | 29 | yes | 1 | — | BossRushStage5(0)≥1 | Decoration 10013×1 | Main/gameplay |
| 31 | 30 | yes | 1 | — | NpcDialog≥1 | Currency 1×100 | Main/dialogue-only |
| 32 | 31 | yes | 1 | — | OwnFesActorScore(1500)≥5 | Currency 1×1500 | Main/gameplay |
| 61 | 6 | yes | 1 | — | NpcDialog≥1 | Currency 1×100 | Main/dialogue-only |
| 231 | 23 | yes | 1 | — | IceyFinishPhase(1)≥1 | Currency 1×200 | Main/gameplay |
| 271 | 27 | yes | 1 | — | FinishBreedHeat(50)≥1 | Currency 1×900 | Main/gameplay |
| 1001 | 8 | no | 2 | — | OwnAvatar≥3 | Currency 1×3000 | Branch/gameplay |
| 1002 | 12 | no | 2 | — | ConsciousUpToMlevel≥25 | Currency 1×2500 | Branch/gameplay |
| 1003 | 14 | no | 2 | — | SelectDiffBless≥50 | Item 4001×1 | Branch/gameplay |
| 1004 | 18 | no | 2 | — | OwnCrystal≥5 | Currency 1×2500 | Branch/gameplay |
| 1005 | 20 | no | 2 | — | BattleChallengeIdMtimes(5)≥1 | Currency 1×1000 | Branch/gameplay |
| 1006 | 20 | no | 2 | — | UnlockBaseActor≥5 | Currency 1×1000 | Branch/gameplay |
| 1007 | 22 | no | 2 | — | TotalDiffPotential≥30 | Item 4001×1 | Branch/gameplay |
| 1008 | 24 | no | 2 | — | ShopBuyMtimes≥15 | Currency 1×1500 | Branch/gameplay |
| 1009 | 28 | no | 2 | — | CostExchangePoint≥10000 | Currency 1×1500 | Branch/gameplay |
| 1010 | 28 | no | 2 | — | CostAcePoint≥10000 | Currency 1×1500 | Branch/gameplay |
| 1011 | 22 | no | 2 | — | EnterSpecialRoom≥1 | Currency 1×400 | Branch/gameplay |
| 1012 | 26 | no | 2 | — | KillAlphaBossHeat(3,0)≥1 | Currency 1×900 | Branch/gameplay |
| 2000 | 20 | no | 2 | — | NpcDialog≥1 | Decoration 10002×1 | Branch/dialogue-only |
| 2001 | 2000 | no | 2 | — | FinishAchievementTask≥5 | Decoration 10012×1 | Branch/gameplay |
| 2002 | 2001 | no | 2 | — | FinishAchievementTask≥10 | Decoration 10022×1 | Branch/gameplay |
| 2003 | 2002 | no | 2 | — | FinishAchievementTask≥15 | Decoration 10032×1 | Branch/gameplay |
| 2004 | 2003 | no | 2 | — | FinishAchievementTask≥20 | Decoration 10042×1 | Branch/gameplay |
| 2005 | 2004 | no | 2 | — | FinishAchievementTask≥25 | Decoration 10052×1 | Branch/gameplay |
| 2006 | 2005 | no | 2 | — | FinishAchievementTask≥30 | Decoration 10062×1 | Branch/gameplay |
| 2007 | 2006 | no | 2 | — | FinishAchievementTask≥50 | Decoration 10082×1 | Branch/gameplay |
| 3000 | 8 | no | 2 | PreDialog(90701,Any) | FinishExploreMtimes(1)≥1 | FesActor 1037011×1 | Branch/gameplay |
| 3001 | 3000 | no | 2 | QuestState(15,4) | FinishExploreMtimes(2)≥1 | FesActor 1037012×1 | Branch/gameplay |
| 3002 | 3001 | no | 2 | QuestState(20,4) | FinishExploreMtimes(3)≥1 | FesActor 1037013×1 | Branch/gameplay |
| 3003 | 3002 | no | 2 | QuestState(28,4) | FinishExploreMtimes(4)≥1 | Item 4091×1 | Branch/gameplay |
| 3100 | 6 | no | 2 | — | NpcDialog≥1 | Currency 1×50 | Branch/dialogue-only |
| 3101 | 3100 | no | 2 | NoDeadCell | BossRushNo(9191)≥1 | Item 4092×1 | Branch/gameplay |
| 6001 | 32 | no | 3 | PassFinalBoss | BossRushStage≥1 | Item 9001×1 | Fina/gameplay |
| 6002 | 6001 | no | 3 | PassFinalBoss | BossRushStage2≥5 | Item 9001×2 | Fina/gameplay |
| 6003 | 32 | no | 3 | PassFinalBoss | ConsciousUpToMlevel≥91 | Item 9001×1 | Fina/gameplay |
| 6004 | 6003 | no | 3 | PassFinalBoss | OwnCrystal≥42 | Item 9001×1 | Fina/gameplay |
| 6005 | 6004 | no | 3 | PassFinalBoss | MaxLevelCrystal≥42 | Item 9001×1 | Fina/gameplay |
| 6006 | 32 | no | 3 | PassFinalBoss | BossRushStage3≥3 | Item 9001×1 | Fina/gameplay |
| 6007 | 6006 | no | 3 | PassFinalBoss | BossRushStage3≥7 | Item 9001×2 | Fina/gameplay |
| 6008 | 32 | no | 3 | PassFinalBoss | BossRushStage4≥1 | Item 9001×1 | Fina/gameplay |
| 6009 | 6008 | no | 3 | PassFinalBoss | BossRushStage4≥9 | Item 9001×2 | Fina/gameplay |
| 6010 | 32 | no | 3 | PassFinalBoss | FinishBreedHeat(100)≥1 | Item 9001×1 | Fina/gameplay |
| 6011 | 6010 | no | 3 | PassFinalBoss | BossRushStage5(100)≥1 | Item 9001×1 | Fina/gameplay |

Excluded from this appendix: the **72 mobile** rows (`platform === 2`, same ids plus `221`,
`222`, without `231`) and the **32 console** rows (`platform === 3`, ids `91100..912100`).

---

## Appendix B — 54 PC guide completion flags

`enablePc === 1` rows of `GuideOpen`, grouped by `progIndex`, completion value = the highest
`progValue`. `TeamPvePhaseFiveFinalBossSelectTip = 0` is listed last and is not a flag.

| guide key (`progIndex`) | complete at | PC rows that set it |
|---|---:|---|
| `ActorUnlock` | 1 | ActorUnlock=1 |
| `BattleChallenge` | 2 | BattleChallengeOpen=1, BattleChallengeReplay=2 |
| `BattleCoopBreedRoomSelect` | 1 | BattleCoopBreedRoomSelect=1 |
| `BossRushMatchEnter` | 1 | BossRushMatchEnter=1 |
| `BreedContract` | 1 | BreedContract=1 |
| `BreedEliteEvent` | 1 | BreedEliteEvent=1 |
| `BreedEvent` | 1 | BreedEvent=1 |
| `BreedGamble` | 1 | BreedGamble=1 |
| `BreedHpShop` | 1 | BreedHpShop=1 |
| `BreedPotentialRoom` | 1 | PotentialGain=1 |
| `BreedRestRoom` | 1 | BreedRestRoom=1 |
| `BreedRoomSelect` | 1 | BreedRoomSelect=1 |
| `BreedRoomSelectMulti` | 1 | BreedRoomSelectMulti=1 |
| `BreedShop` | 1 | BreedShop=1 |
| `ChoosePreferedBless` | 1 | ChoosePreferedBless=1 |
| `Collection` | 1 | CollectionOpen=1 |
| `ConsciousCrystal` | 1 | ConsciousCrystal=1 |
| `ConsciousLevel` | 1 | ConsciousOpen=1 |
| `CoopBossRushSelectCharacters` | 1 | CoopBossRushSelectCharacters=1 |
| `CoopBossRushSelectRewards` | 1 | CoopBossRushSelectRewards=1 |
| `CoopBreedFinish` | 1 | CoopBreedFinish=1 |
| `CoopDeviceBinding` | 1 | CoopDeviceBinding=1 |
| `CoopSelectInherits` | 1 | CoopSelectInherits=1 |
| `CoopSelectPotential` | 1 | CoopSelectPotential=1 |
| `FinalSkin` | 1 | FinalSkin=1 |
| `GuideBreed` | 4 | FirstLobbyEnterPC=1, BreedPrep1PC=2, BreedPrep2PC=3, BreedPrep3PC=4, BreedPrep1PCTrial=1, BreedPrep2PCTrial=2 |
| `GuideNewbie` | 1 | BreedNewbie=1 |
| `PveShop` | 1 | PveShopOpen=1 |
| `PveTeamMatchEnter` | 1 | PveTeamMatchEnter=1 |
| `PveTeamMatchUnlock` | 1 | PveTeamMatchUnlock=1 |
| `PveTeamMatch_FirstSelectRoom` | 1 | PveTeamMatch_FirstSelectRoom=1 |
| `PvpBless` | 1 | PvpBless=1 |
| `PvpEnter` | 1 | PvpEnter=1 |
| `PvpHealthFlask` | 1 | PvpHealthFlask=1 |
| `PvpPackageOpen` | 1 | PvpPackageOpen=1 |
| `PvpPotentialEquip` | 1 | PvpPotentialEquip=1 |
| `PvpSelfDie` | 1 | PvpSelfDie=1 |
| `PvpShop` | 1 | PvpShop=1 |
| `PvpSummonSkill` | 1 | PvpSummonSkill=1 |
| `PvpWin` | 1 | PvpWin=1 |
| `SanDebuff` | 1 | SanDebuff=1 |
| `Teacher` | 1 | BreedPrep3TeacherPC=1, BreedPrep3TeacherTrial=1 |
| `TipBattleStart` | 1 | TipBattleStart=1 |
| `TipChangeFesTab` | 1 | TipChangeFesTab=1 |
| `TipChangeHeat` | 3 | TipChangeHeatPc=1, TipChangeHeatPc2=2, TipHeatAutoExpertPc=3 |
| `TipHeatOpenPc` | 1 | TipHeatOpenPc=1 |
| `TipHpLow` | 1 | TipHpLow=1 |
| `TipJumpDown` | 3 | TipJumpDown1=1, TipJumpDown2=2, TipJumpDown3=3 |
| `TipJumpDownEx` | 3 | TipJumpDown4=1, TipJumpDown5=2, TipJumpDown6=3 |
| `TipPhase3BUnlocked` | 1 | TipPhase3BUnlocked=1 |
| `TipRemoveDebuff` | 1 | TipRemoveDebuff=1 |
| `TipShowStage3BUnlockTip` | 1 | TipShowStage3BUnlockTip=1 |
| `TipTeacherSkill` | 1 | TipTeacherSkill=1, TipTeacherSkillTrial=1 |
| `TipUltraSkill` | 1 | TipUltraSkill=1 |
| *(not a flag)* `TeamPvePhaseFiveFinalBossSelectTip` | 0 | already `finished` at `progValue = 0` |

---

## Open questions / probes

All probes are **read-only first**. The one write probe needs owner approval, a throwaway AP
slot, and the slot is deleted afterwards.

### P1 — Resolve the crystal → quest mapping (read-only, safe on any save)

Evaluate in every `JsEnv` once `DB.PlatformXlsxVal.Value` is PC and `ConsciousCrystalConf` is
loaded; write `BepInEx/config/BbEeQuestProbe/crystals-env<N>.json`:

```js
const P = require("Gen/pbdef"), X = require("Gen/Xlsx");
rows = X.ConsciousCrystalConf.All
  .filter(r => r.platform === P.EPlatformType.Pc && r.type === P.ETaskType.GetFromNpc)
  .map(r => ({ id: r.id, level: r.level, quest: parseInt(r.params[0]),
               questState: DB.Quest.QuestData.Value?.FinishedList?.includes(parseInt(r.params[0]))
                           ? "Reward" : String(require("Server/Model/Quest").ModelQuest.Instance.GetQuestState(parseInt(r.params[0]))) }));
```

Expected: `15→18, 23→10, 24→7, 33→9, 34→14, 43→22, 45→4`. If the set or mapping differs,
§5.4/§6.2 and the safe-subset boundary must be recomputed: **any** written quest that turns
out to be the `params[0]` of `15/23/34/43` must leave the recommended set, and if `33`'s quest
is not 8 or 9 the #86 `3`-crystal observation needs its own explanation.

### P2 — Which content tags a completion flips (read-only)

Same probe, no write: for each `ContentUnlockConf` row whose tag matches `/^QUEST_\d+_FINISH$/`,
print `tag`, `quest id`, and whether `ContentUnlockUtil.IsUnlock(tag).unlock` is true **before**
the write and on the session **after** it. Also dump the `GameFuncExclude` rows
(`func`, `platform`, `questExclude[]`) so §7's NPC-function list is exact rather than
code-reasoned.

### P3 — Reversible write probe on a brand-new AP save

1. Create a **new AP save slot** (never the existing one); note the slot number.
2. Baseline: capture the F1 `bootstrap=` row and `crystals`/`item4001`/`owned` for the first
   session (all zeros, `guide=0/54`, `quests=0/71`).
3. Enable a Debug-only probe (must live under `Diagnostics/`, compiled out of Release, #122)
   that runs exactly the [Recommendation](#recommendation) write set once, logs
   `before/after` per key, and calls `GetQuests()` + `ManualSave()`.
4. Same session: assert 32 quests `Reward`, 54 guide keys at `progValue`,
   `lobbyWrites=1`, `saves=1`, `errors=0`, `item4001=0`, and that the quest menu shows
   `10`, `1001`, `2001` as `Unlock` with no claim prompt.
5. Quit and reload: assert **no** second write (`lobbyWrites` unchanged, `saves=0`),
   `crystals == 3`, `tokens` incremented by at most 1, `lockPlot=false`, `lockParts=[]`,
   `quest8=Reward`, and the station/elevator/run side usable.
6. Delete the throwaway slot from the archive UI and remove the probe.

Go/no-go for the **32-quest** set is blocked on P1 (the crystal mapping); the 47- and 71-quest
variants additionally need P2 and the reload crystal count in step 5.

### P4 — Does `GuideBreed = 4` remove the first-lobby dialogue? (write probe, same slot)

Before writing the guide map, confirm that dialogue `10000` fires on a brand-new save and that
after the map it does not. If the owner wants that intro, exclude `GuideBreed` from the guide
map (the tutorial skip only needs `GuideNewbie`).

---

## Files inspected

Repository:

| File | Use |
|---|---|
| `docs/reference/86-bootstrap.md` | current seam, write set, pitfalls |
| `docs/discovery/04-tutorial-skip.md` | `GuideNewbie`, `FinishSteps`, whole-map constraint |
| `docs/discovery/19-unlock-game-features.md` | `HandIn`/cascade/`CheckCrystalStatus` traps, lobby rows, reward audit |
| `docs/discovery/42-javascript-data-sources.md` | document format, evidence style |
| `docs/reference/75-character-firewall.md` | `AddResource` token drop, character ownership |
| `docs/reference/77-mind.md`, `docs/reference/117-crystal-zone-rules.md` | quest-granted crystal set and locations |
| `docs/architecture.md` | pump order, save lifecycle, safety invariants |
| `LEXICON.md` | player-facing names (Advanced/Extreme/Mind Training) |
| `js/bbee_bootstrap.js` | current tutorial/lobby/pedestal write, `trySave`, `EnsureKey` |
| `js/bbee_runtime.js` | `lifecycle.isNew` (`!HasArchive`), load/unload wrappers |
| `Bootstrap/ApBootstrapPolicy.cs`, `Bootstrap/ApBootstrapService.cs`, `Bootstrap/ApBootstrapBridge.cs` | decision table, ensure pass, snapshot/diagnostics |
| `Mind/ApMindWatcher.cs`, `Mind/ApMindCatalog.cs` | `questGranted=3`, `SendCrystals` skip |

Game JS dump (`1.1.2.147452.0`):

| Symbol | File |
|---|---|
| `GuideManager` (`GetStatusFromServer`, `SetAndSendGuideProg`, `ForceSendStatus`, `refillGuideBuf`, `IsGuideFinished`, `EndGuide`, `CurProgs`, `AllOpenGuides`) | `gameplay/guide/guidemanager.js` |
| `ModelTutorial` (`FinishedSteps`, `RewardedSteps`, `FinishSteps`, `IsConsciousOpen`) | `server/model/tutorial.js` |
| `ModelQuest` (`GetCurrentQuestInfo`, `copyCorrectQuest`, `isTargetAchieve`, `preQuestComplete`, `createQuest`, `UnlockQuest`, `SetQuestFinish`, `HandIn`, `FinishPrompted`, `CheckQuestStatus`, `HasQuest`) | `server/model/quest.js` |
| `QuestNetWorkHandler` (`GetQuests`, `UpdateQuest`, `ShowQuestRedTip`, `SubmitQuest`) | `gameplay/quest/questnetworkhandler.js` |
| `QuestUtil` (`QueryQuestStatus`, `HandleQuestNpcTip`, `FindQuests`, `GetHasTaskTipInteractObjIDSet`, `CheckExlcudeByAssignQuest`, `ChangeQuestStatus`) | `gameplay/quest/questutil.js` |
| `QuestData` (`QuestList`, `FinishedList`) | `gameplay/quest/questdatadefine.js` |
| `HandleApiQuest*` | `server/views/quest.js` |
| `ModelPlayer` (`Login`, `CheckCrystalStatus`, `RecoverPlayerStatus`, `AddResource`, `CheckActor`) | `server/model/player.js` |
| `ModelPlotDialogue` (`checkPlotDialogue`, `UnlockDialogue`, `PromoteDialogue`, `GetPlayerPlotDialogue`) | `server/model/plotdialogue.js` |
| `GuideUtils` (`GetGuideLockStatus`, `CheckGuideReq`, `GetTotalBreedTimes`), `GuidePreCheckFunc` | `gameplay/guide/guideutils.js`, `gameplay/guide/guideprecheckfunc.js` |
| `SideLoader.SetGuideProgress` / `ResetAllGuides` | `sideloader/slguide.js` |
| `TaskUtil.CheckTask` (matchers, `FinishNewbieTutorial`) | `server/module/task.js` |
| `TsDataSaveManager` (`LoadData`, `ManualSave`, `_isSaving`, autosave) | `manager/tsdatasavemanager.js` |
| `Views.MakeResponse` / `MakeResponseOrigin` | `server/views/viewbase.js` |
| `CommonUtils.CheckUnlocked` / `CheckCondition` | `server/module/common.js` |
| `ContentUnlockUtil.IsUnlock`, `CheckTag` | `core/util.js` |
| `XlsxUtils.MainQuestList` | `server/module/xlsxutils.js` |
| `DBSGuideStatus` (`RefreshStatus`, `ConsumeStatus`) | `server/views/record.js`, `window/dbsguide.js` |
| Enums `EQuestState`, `EQuestTargetType`, `EQuestType`, `EResourceType`, `EUnlockType`, `EResourceUnlockType`, `EDBSGuideType` | `gen/pbdef.js` |

Decoded tables (`/tmp/opencode/tables/out/json/`): `questconf.json` (175),
`questdialog.json` (381), `dbsguideconf.json` (24), `guideopen.json` (103),
`contentunlockconf.json` (479), `misc.json`.

---

## Cross-links to add

Not applied (discovery only).

1. **`docs/reference/86-bootstrap.md`** — in *"### Fully open lobby"*, after the bullet
   "*`await QuestNetWorkHandler.GetQuests()` runs after the writes …*", add:
   > A full 71-quest write is **not** a drop-in replacement for this chain: it grants four
   > more quest crystals and flips every `QUEST_<id>_FINISH` content tag. See
   > [`../discovery/46-complete-tutorial-quests.md`](../discovery/46-complete-tutorial-quests.md)
   > §5 and §6.

2. **`docs/reference/86-bootstrap.md`** — in *"## Pitfalls"* item 10, after
   "*… Keep the vanilla grant and never emit their unlock locations;*" add:
   > A complete-quest write would raise that set from three to seven crystals (`15, 23, 34,
   > 43`); Discovery 46 §6.2 explains why the chain must stop at quest 9 until #115 is
   > revisited.

3. **`docs/discovery/04-tutorial-skip.md`** — in *"### 6.2 Must be granted manually"*, after
   the `NewbieTutorial` mirror row, add:
   > `GuideNewbie` is one of **54** PC guide completion flags; the full inventory, with each
   > completion value, is
   > [`46-complete-tutorial-quests.md`](46-complete-tutorial-quests.md) Appendix B.

4. **`docs/discovery/19-unlock-game-features.md`** — in *"## 7. What breaks if story flags
   are written"*, after item 1, add:
   > A *complete* quest write additionally unlocks 31 `QUEST_<id>_FINISH` content tags, the
   > four `ICEY_PHASE_*` tags and (via quest 32) re-locks plot fragments; see
   > [`46-complete-tutorial-quests.md`](46-complete-tutorial-quests.md) §5.5 and §5.6.

5. **`docs/reference/77-mind.md`** — in *"## Mind crystals"*, after the sentence
   "*Crystals 24 (Straightforward), 33 (Plenty of Chances) and 45 (Mixture Replenishment) are
   granted by NPC quests …*", add:
   > That frozen three-id set assumes the #86 quest chain only; a complete-quest bootstrap
   > would own `15, 23, 34, 43` as well, and those still have locations
   > ([`../discovery/46-complete-tutorial-quests.md`](../discovery/46-complete-tutorial-quests.md)
   > §6.2).

6. **`docs/reference/117-crystal-zone-rules.md`** — in *"## Why these checks are excluded"*,
   after "*The other four `GetFromNpc` pool crystals (15, 23, 34, 43) are out of scope until
   their own quests reach `Reward`.*", add:
   > A quest-completion bootstrap would put those four quests (`18, 10, 14, 22`) in `Reward`
   > and fire their locations on the first login; Discovery 46 §5.4 and §6.2 size the
   > consequence.
