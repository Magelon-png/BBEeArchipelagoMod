# Discovery 45 — The native tactics limit: there is no owned/equipped cap, only an offer lock

> Issue: [#166](https://github.com/Magelon-png/BBEeArchipelagoMod/issues/166).
> Issue #166 asked for `42-tactic-limit.md`; 40-42 were already assigned, so this is
> Discovery 45.
>
> **Status:** code-read against the extracted JS dump of game `1.1.2.147452.0`; no
> production change; no save mutation.
>
> **Verdict in one line:** the game has **no native per-session cap on the number of tactics
> a player can own or equip**. The `BlessSelectLimit` heat punish is a **card-lock count on
> the 3-card offer**, not an owned-tactic cap. There is therefore no field to raise and no
> seam to raise it through — recommending **no-go** for a *limit* item. The owner closed
> #166/#167 as **not planned** on 2026-12-07. A different tactics
> item — **Tactic Ascension** (raise an owned tactic's quality) — is natively supported and
> feasible; it is not a cap and is documented in §14.

## 0. Answers at a glance

| # | Question | Answer |
|---|---|---|
| 1 | Which limit is it? | **None exists.** No constant, `Misc` field, `BlessLimit` field, `BlessConf`/`BlessQualityConf` row, `blessUseCount`/`UsedBlesses` length check or UI list size caps the number of owned tactics. `conf.blessLimit` has only `maxQuality`/`maxGradation`; `Misc.blessMisc` has only `gradeWeightAddRate`/`maxBlessSeriesCount`/`maxBlessQuality`. |
| 2 | The closest native numbers | Offer size **3** (`Misc.blessRandomMisc.preferredBlessRandomCount`, hard-coded `3 - s.length` for upgrade fill); card **locks** from heat/conflicts (`ERewardLockType`); valid pool **297**; inherited at run start **≤2** (`breedScoreInheritCount {400:1, 600:2}`). None of them is an owned-tactics cap. |
| 3 | Where enforced | Nowhere. `FesActorUtils.AddBless` pushes unconditionally (dedupe by id, quality raise only). `BreedDungeonGetReward` validates only `selectIndex < rewards.length` and `lockType == None`. `selectBless` applies the chosen card with no count check, then calls `ModelPlayer.UpdateBlessRecord` (collection only). |
| 4 | Client vs server authority | The **local JS server model** is the authority for the run's tactics (`ModelBreedDungeon.Instance.FesActor`); the client copy `run.enterData.dungeon.actorInfo.fesActor` is replaced by the server's `DeepCopy` on every reward response. No remote validation exists for a single-player run. |
| 5 | Scope and lifetime | The owned set (`fesActor.blesses`) is **per run**, lives in `STBreedDungeon.actorInfo`, survives room changes and a restored run, and dies with the run. `UsedBlesses` (client array) is per battle scene; it is merged into the dungeon's `actorInfo.blessUseCount` at every room finish. |
| 6 | Does it differ by difficulty/heat/character/mode? | The **cap** does not exist, so it cannot vary. The **offer** varies: mode changes `maxPhase` only; heat shifts quality weights and can lock cards (`BlessSelectLimit`); character changes nothing in this path. |
| 7 | `BlessSelectLimit` relationship | **Separate and unrelated to any owned count.** `EHeatPunishType.BlessSelectLimit` (value **12**) appears in **4** `HeatPunishConf` rows (mode 2 and mode 4, levels 1–2, `san` 2/6, effects `[4401]`/`[4402]`), whose decoded `BreedDungeonFunctionConf` rows have `choiceLock.count` 1 and 2. `heatutil.js` maps it to `BreedDungeonFunctionConf.Get(effects[0]).choiceLock.count`, and `BuildBlessRewardLock` turns that count into `ERewardLockType.Heat` on the offer cards. It locks **choices**, never reduces the number of cards or owned tactics. (Value 11 is `PotentialSelectLimit`, the same code branch on a different screen.) |
| 8 | Safe raise seam | **None.** There is no cap value to write. Granting extra tactics would be a different feature: it must be written on the **server model** (`ModelBreedDungeon.Instance.FesActor`), because a client-only `blesses.push` is overwritten by the next reward response; and nothing reads a count, so "raising" is a no-op. |
| 9 | Maximum increase | **Undefined / not applicable.** Any "extra slot" number would be invented. |
| 10 | UI capacity above a hypothetical cap | The in-run tactics list is a `ScrollRect` sized from `blesses.length` (`WidgetActorBless` → `UIUtil.ReserveChildren`), so it grows. The HUD banner animation (`WidgetBattleBlessShow`) and the pre-run summary (`WidgetFesActorSelect.UpdateBlesses`, 5 group slots) are prefab-bounded and silently omit the overflow — but nothing in the game creates that overflow. |
| 11 | Timing (mid-session vs next session) | **Moot.** No cap → no raise. A mid-session *grant* written on the client is erased at the next room; a grant written on the server model is echoed back and survives until the run ends. |
| 12 | Collection independence | Confirmed by construction: `blessSelect` is written only by `ModelPlayer.UpdateBlessRecord` from `selectBless` and `BreedDungeonBalance`; no cap change touches it, the valid count, the qualities or the ten thresholds 15..150. |
| 13 | Mode scope | Individual Mind Training only (`BattleClassName === "BattleBreed"` + `BattleBreedRunBase.SilentInstance`); Co-op/Team use different senders, Explore/Challenge/Boss Rush/Dead Cell/Icey/PvP/lobby never call this offer path. |
| 14 | Bottleneck / go-no-go | The owned cap is **not** a bottleneck because it does not exist; extra slots would have nothing to fill. **No-go**: do not implement a "tactic limit" item, do not spend a useful-pool slot. |

## 1. What "owned" and "equipped" mean in the data model

Four different objects are easy to confuse. Only the first is the run's tactic set.

| Name | Type | Owner | Meaning (code-proven) |
|---|---|---|---|
| `fesActor.blesses` | `STBless[]` | `STBreedDungeon.actorInfo.fesActor` (server model + client copy) | Every tactic the run owns: `{id, quality, source, active, history[]}`. **Unbounded.** |
| `blesses[i].active` | bool | same | "Reachable in the tactic tree": recomputed by `FactionBlessRandomGenerator.RefreshBlessActive()` from `preLabels`/`truePre` ownership (`server/module/bless.js`). Not a slot. |
| `fesActor.inheritBlesses` | `STBless[]` | same | Tactics carried from the previous run, ≤ `GetInheritBlessCountByBreedScore(score)`; `Misc.breedDungeonMisc.breedScoreInheritCount {400:1, 600:2}`. This is the only "equip-like" number in the game. |
| `dungeon.actorInfo.blessUseCount` | `map<id, 1>` | same | Which tactics were **used** this run; assembled at each `RequestFinishStageData` from the dungeon map plus the client `UsedBlesses` array. |
| `BattleJs.UsedBlesses` | `number[]` | client battle scene | `MarkBlessUsed(id)` pushes the id and disables its trigger nodes (`FindTriggerByIdxRange(10*id, 10*id+9)`). Reset per battle scene. |
| `dungeonInfo.record.blessSelect` | `map<id, quality>` | save (`ModelPlayer`) | The **save-global collection**, written by `UpdateBlessRecord`. Unrelated to the run set (Discovery 24 §15). |

`AddBless` (`server/module/actor.js`) is the single add path:

```js
AddBless(t,e,r){ if(e && Xlsx.BlessConf.Get(e.id)){
  var a=t.blesses.find(t=>t.id==e.id);
  a ? (a.quality<e.quality && (a.quality=e.quality, a.history.push(...e.history)))
    : t.blesses.push(e),
  r&&0<r&&(t.activeBlesses[e.id]=new STActiveBless({...}))}}
```

There is no `length`, `>=`, `slice` or counter anywhere in it.

## 2. Every candidate cap, examined

| Candidate | Where | What it really is | Verdict |
|---|---|---|---|
| `Misc.blessMisc` | decoded `misc.json` | Exactly three fields: `gradeWeightAddRate {1:10000,2:15000,3:60000,4:200000}`, `maxBlessSeriesCount = 7`, `maxBlessQuality = 4`. Matches `BlessMisc` in `gen/pbdef.js` (fields 1–3). | **No count field.** |
| `BreedDungeonConf.blessLimit` | `.prototype.maxQuality` / `.prototype.maxGradation` (`gen/pbdef.js` — exactly those two fields); `BreedDungeonConf.Types.BlessLimit` exists in `dlls/Assembly-CSharp.dll` metadata with `MaxQuality` | Quality/gradation ceiling used by `BuildNormalBlessReward`, `BuildBlessRewardQuality`, `blessFilter`, `IsBlessCanUp` | **No count field.** |
| `Misc.blessRandomMisc.maxCountByLabel` | `misc.json`, `BlessRandomMisc` field 122 | 62 labels → `1` or `2` | **No JS consumer**: `grep -rla "maxCountByLabel"` over the whole dump matches only `gen/pbdef.js`. Dead config in the JS pipeline (a C#-side consumer cannot be excluded from metadata — probe 6). |
| `BlessConf.unique` / `uniqueLabel` | `blessconf.json` | All 297 valid rows have `unique:false`, `uniqueLabel:0` | Not a mechanism in this build. |
| `blessUseCount` / `UsedBlesses` | `battlebreedrun.js`, `battlebreed.js`, `battlejs.js` | See §1; `push` / map assignment only | **No length check.** |
| `BlessQualityConf` | 1340 rows | 4 quality rows per id | No count. |
| `BlessScreenGridConf` | 486 rows (series/col/row/blessId) | Collection-wall layout consumed by `widget/widgetcapitalscreen.js` | Fixed **collection** layout, not a run cap. |
| `blessSelect` | save record | `map<id, quality>` | Collection, not a run cap. |
| UI list sizes | `widget/widgetactorbless.js`, `widget/widgetbattleblessshow.js`, `window/battle/battlechoosestrategy.js` | Dynamic scroll / prefab cells | Not enforced game-side (§7). |

## 3. The enforcement path, run start → cap check (there is none)

```text
BreedPrepareUI ──► ApiBreedDungeonEnter ──► ModelBreedDungeon.BreedDungeonEnter
   create FesActor.blesses = []            (inheritBlesses added with active=false)
        │
        ▼ per room
checkReward[Async] ──► refreshBlessReward[Async]
   RandomBlessFromAvailableFaction(Misc.blessRandomMisc.preferredBlessRandomCount = 3, …)
   RandomBlessCanUpdate(3 - s.length, …)          // upgrade cards fill up to 3
   BuildFillBlesses → BuildNormalBlessReward → BuildBlessRewardQuality
   → BuildBlessRewardLock (heat/BlessChoiceLock + SpecialBlessLock)
   → SortBlessReward → BuildDungeonBlessReward    // stageSelectRewards = 3 cards
        │
        ▼ player picks
RequestSelectBlessReward(index) ──► ApiBreedDungeonSelectReward (LocalRest handler)
BreedDungeonGetReward(req,res):
   if (selectIndex >= rewards.length)      -> BreedDungeonRewardIndexInvalid
   if (!skip && rewards[selectIndex].lockType != None) -> "reward been lock"
   // nothing else is validated
   selectBless(index, EBreedDungeonBlessSource.Preferred)
        AddBless(FesActor, skill)            // unbounded push
        DelBless(FesActor, replaceSkill)     // swap, only when the card replaces one
        NewRefreshBlessActive(...)
        ModelPlayer.UpdateBlessRecord(FesActor.blesses, FesActor.id)   // collection only
   res.fesActor = DeepCopy(this.FesActor)   // whole array, no length limit
        │
        ▼ client
dungeon.rewardInfo.stageSelectRewards = res.stageSelectRewards
dungeon.actorInfo.fesActor            = res.fesActor
```

Every step that could have carried a cap was read: the two validations in
`BreedDungeonGetReward` are the **only** rejections in the whole path.

## 4. `BlessSelectLimit` — the exact relationship

`BlessSelectLimit` is a **heat punish type**, value **12** in `EHeatPunishType`
(`gen/pbdef.js`). It is not an owned-tactic cap, not an offer-count reduction, and not a
field of `BlessConf`/`Misc`. (`PotentialSelectLimit` is value 11; the two flow through the
same `heatutil.js` branch but apply to different screens.)

**Data (decoded `heatpunishconf.json`, 120 rows):**

```json
[{"effects":[4401],"id":10,"level":1,"mode":2,"san":2,"type":12},
 {"effects":[4402],"id":10,"level":2,"mode":2,"san":6,"type":12},
 {"effects":[4401],"id":10,"level":1,"mode":4,"san":2,"type":12},
 {"effects":[4402],"id":10,"level":2,"mode":4,"san":6,"type":12}]
```

Four rows: Advanced (`mode 2`) and Extreme (`mode 4`), each with level 1 (`san` 2, effect
`4401`) and level 2 (`san` 6, effect `4402`). The two levels exist so the punish can escalate.
The lock counts are decoded from `breeddungeonfunctionconf.json`:

```json
[{"id":4401,"type":52,"choiceLock":{"quality":[],"gradation":[],"count":1,"lockNotSelect":false}},
 {"id":4402,"type":52,"choiceLock":{"quality":[],"gradation":[],"count":2,"lockNotSelect":false}}]
```

So level 1 locks **one** of the three offer cards and level 2 locks **two**; `type 52` is
`EBreedDungeonFunction.BlessChoiceLock`. Normal has no heat, so Normal never has this punish.

**Consumption:**

```js
// gameplay/heat/heatutil.js — display + value
case EHeatPunishType.ShopGoodsLimit: case EHeatPunishType.PotentialSelectLimit:
case EHeatPunishType.BlessSelectLimit:
  return Xlsx.BreedDungeonFunctionConf.Get(r.effects[0])?.choiceLock?.count ?? 0;
// ... and in the heat list it is rendered as "-" + value

// server/model/breeddungeon.js — enforcement on the offer
BuildBlessRewardLock(e,t){ let o=0; var s=this.dungeonFunctions(EBreedDungeonFunction.BlessChoiceLock);
  if(0<s.length) o=s[0].choiceLock.count; if(e.length<=o) o=e.length-1;
  for(let e=0;e<o;e++){ /* set lockType = ERewardLockType.Heat on o cards */ }
  // SpecialBlessLock additionally locks by choiceLock.gradation and choiceLock.quality
}
```

So the chain is `HeatPunishConf.type=12 → BreedDungeonFunctionConf[4401/4402].choiceLock.count →
BuildBlessRewardLock → ERewardLockType.Heat`. The function type it reads is
`EBreedDungeonFunction.BlessChoiceLock = 52`; the offer-count function
`EBreedDungeonFunction.BlessOptionCount = 40` also exists in the enum but has **no JS consumer**
(`grep -rla "BlessOptionCount"` matches nothing outside `gen/pbdef.js`). All cards locked ⇒
`BreedDungeonGetReward` discards the offer and grants nothing (Discovery 44 §2).

A second, unrelated use of the same name exists: `EDungeonSpecialEffectCondition.NextP0BlessSelectLimit`,
a room-event condition counter that `updateSpecialEffectInfo` decrements on a `PreferedBless`
selection and `checkRoomEvents` evaluates. It is an event condition, not a cap. Do not
conflate the two (the enum name collides; the types do not).

**Interaction with the mod's difficulty regulator:** `js/bbee_difficulty.js` composes the
heat preset from `HeatPunishConf.san` sums and lowers the **tail** rows first (the in-game
menu order, economy/UI last). `BlessSelectLimit` therefore may already be dropped at a low
`progressive_entropy` target and kept at a high one. Any future item that touched this would
silently fight the regulator — another reason not to build one.

## 5. The structural limits that look like a cap but are not

1. **Offer size 3.** `Misc.blessRandomMisc.preferredBlessRandomCount = 3` for new cards and a
   hard-coded `3 - s.length` for upgrade fill; the window renders one prefab card per index.
   This limits *choices per room*, not owned tactics.
2. **Card locks** (`ERewardLockType`): `Heat` (BlessSelectLimit/SpecialBlessLock), `Inactivated`,
   `FactionConflict`, `TriggerGroupConflict`, `NoMaster`, `NoBless`, `MaxQuality`. Locking only
   marks a card unselectable.
3. **Tactic-tree gate.** `FactionBlessRandomGenerator.blessFilter` requires
   `preLabels.every(label => ownLabels.has(label))`, so a graded tactic cannot appear before its
   parent. `RefreshBlessActive` re-derives `active` from the same labels. This gates *offers*,
   not the count: 51 valid gradation-1 rows have empty `preLabels` and are always offerable.
4. **Trigger-group exclusivity.** Valid tactics by `BlessConf.triggerGroup`:
   `{0:246, 1:11, 2:13, 3:7, 4:13, 5:7}` — no row uses `Always(11)`/`Behit(12)`. Only 55 of 297
   rows are group-bound; the 246 `None` rows are grouped by faction in the UI. `UpdateBless`
   contains a delete path (a new tactic whose `triggerGroup` is already mapped to another faction
   removes that faction's first entry from the generator's mirror) and `selectBless` calls
   `DelBless` only for an explicit `replaceSkill`. Both are **swaps**, not caps.
5. **Pool size** 297 valid tactics (`blessconf.json`: 336 rows, 39 `invalid`) — the absolute
   ceiling of *distinct* ids, not of per-run ownership.
6. **Inheritance** ≤2 (`breedScoreInheritCount`) — the only per-run "equipped" number.

## 6. Scope, lifetime, restore and reconnect

* **Per run.** `fesActor.blesses` is part of `STBreedDungeon.actorInfo.fesActor` and is written
  back by `setFesActorStatus` (`data.actorInfo.fesActor.blesses = e.blesses`). It survives room
  and phase transitions and a restored run; it is gone when the run is cleared or abandoned.
* **Not per save.** The save keeps only `record.blessSelect` (the collection).
* **Restore.** The restore path assigns the loaded `STBreedDungeon` (Discovery 42 §0), so the
  owned set comes back exactly as the server model persisted it.
* **Reconnect.** Nothing AP-side holds the run's tactics; a reconnect neither rebuilds nor resets
  them. The offer itself also lives in the server model (Discovery 44 §8).
* **`UsedBlesses`** is per battle scene (`BattleJs.UsedBlesses=[]`) and is merged into
  `actorInfo.blessUseCount` at every room finish; `IsBlessAlreadyUsed` checks the array and the
  dungeon map, so a scene reload does not lose the "already used" knowledge.

## 7. UI capacity

| Surface | File | Capacity behaviour |
|---|---|---|
| In-run tactics list (player detail / PDA) | `widget/widgetactorbless.js` | `ScrollRect` + `UIUtil.ReserveChildren(this.R.Blesses, a.length, …)` — one row per owned tactic, **grows with the set**. |
| HUD "tactic gained" banner | `widget/widgetbattleblessshow.js` | Fixed `LayerList`/center cells; renders while `r < blesses.length`, so an overflow is **silently not drawn**. `OnlyLayer1` is `blesses.length <= 6` — animation timing, not a cap. Only tactics with `preLabels.length > 0` are shown. |
| Pre-run / character-select summary | `window/battlepreparefesactor.js` → `WidgetFesActorSelect.UpdateBlesses` | Reserves exactly `EPlayerTriggerGroup.Summon = 5` group slots and 5 dual slots; groups are `triggerGroup 1..5` or the faction's group. The live data has no group above 5, so all valid rows fit. |
| Tactic offer window | `window/battle/battlechoosestrategy.js` | `listCardRef` is built from the prefab's children; `GetDataIndex` clamps to `stragegyCount`. The server always builds 3 cards, so 3 cells suffice. A 4th card would have no cell. |
| Collection window | `window/blesscollection.js` | `WrapContentBless.SetSize(ShowBlessCur.length)` — dynamic; `CurCount = Object.keys(blessSelect).length` (raw keys, as documented in 24 §15.4). The collection **wall** (`widget/widgetcapitalscreen.js`) uses the 486-row `BlessScreenGridConf`. |

Nothing in this table breaks from a larger *owned* set; the only fixed cells are in surfaces that
are already bounded by other game rules (offer = 3, trigger groups = 5).

## 8. Where a raise *would* go, and why it cannot

* There is no cap variable, so there is nothing to write at run start (`BreedDungeonEnter`),
  `breedStageInit`, the selection screen or a watcher tick.
* The values that *are* per-run are read-only observations: `FesActor.blesses.length`,
  `Object.keys(actorInfo.blessUseCount).length`.
* If the owner ever wanted **more tactics per run** (a different feature), the only write that
  survives is on the **server model** — `ModelBreedDungeon.Instance.FesActor` via
  `FesActorUtils.AddBless` — because `BreedDungeonGetReward`/`BreedDungeonFinishRoom` replace the
  client copy with `DeepCopy(this.FesActor)`. A client-only push into
  `BattleBreedRun.SilentInstance.dungeon.actorInfo.fesActor.blesses` is erased at the next room.
  That path would also bypass `UpdateBlessRecord`, the QualityPoint economy and the
  trigger-node creation (`NewTriggerNodeByBless`), so it is not a "cap raise" and is out of scope
  for #166.

## 9. Timing, stacking and "already above the cap"

All three questions presuppose a numeric cap. Since none exists:

* **Mid-session receipt vs next session:** no difference — a copy cannot change a value that is
  never read.
* **Stacking / maximum:** without a field there is no maximum; any number would be invented, so
  the +1-per-copy owner rule has no anchor.
* **A save already above the cap:** impossible by definition; a restored run simply restores
  however many tactics it owns, and `AddBless` keeps adding.

## 10. Collection independence

Raising (or rather: not raising) a run cap cannot move the collection, because the two paths do
not share a field:

* collection writes: `ModelPlayer.UpdateBlessRecord(blesses, actorId)`, called from
  `ModelBreedDungeon.selectBless` and `BreedDungeonBalance` only; it writes
  `dungeonInfo.record.blessSelect[id] = max(old, quality)` and the series counters;
* the run set is `STBreedDungeon.actorInfo.fesActor.blesses`;
* the tactics watcher counts `BlessConf.All.filter(!invalid).filter(id => blessSelect[id] > 0)`
  and the ten fixed thresholds 15..150 (`docs/reference/84-tactics.md`).

So `blessSelect`, the valid count (297 in this dump), the quality values and the ten thresholds
are untouched by anything in this document.

Note for completeness: the game itself has collection tasks of type `ETaskType.SelectMdiffrentBless`,
read by `BlessCollection.BlessTasks` from `TaskConf` (not part of the decoded table set). The
project's 15..150 ladder is still project-chosen (24 §15.6); this discovery does not change it.

## 11. Mode scope and exclusions

Individual Mind Training only, using the existing module gate:
`String(BattleJs.Instance.BattleClassName) === "BattleBreed"` and
`BattleBreedRunBase.SilentInstance` present (same gate as `js/bbee_zones.js`, `bbee_filler.js`,
`bbee_bosses.js`).

| Scope | Reason |
|---|---|
| Co-op | separate sender/util (`battlecoopbreedsend.js`, `battlecoopbreedrunblessshoputil.js`) |
| Team | `battleteambreedrunblessshoputil.js`, `BattleTeamBreed` class |
| Explore | `BattleExplore` + its own buy-bless path |
| Challenge / Boss Rush / Dead Cell / Icey | no `ModelBreedDungeon` `PreferedBless` offer |
| PvP | `battlerandomstagepvp.js` has its own generator |
| Lobby / menu | no run instance, so no offer and no owned set |

## 12. Evaluation: is the owned cap a bottleneck?

**No, because it does not exist.** The item cannot do anything a player would notice.

Supporting estimate (code-based, no invented numbers):

* one tactic per bless pick; an offer is always 3 cards and grants exactly 1;
* picks come from `Breed`-reward rooms and `PreferedBless` devices per phase, plus the
  pending-reward chain `TakeExistingDeviceReward` (≤9 iterations) and room-event `AddBless`
  (auto-grants `addBless.count` at once);
* rooms per phase and per run are data (`BreedDungeonPhaseConf` / `BreedDungeonRoomConf`, not in
  the decoded set); `maxPhase` is 4/5/6 for Normal/Advanced/Extreme (Discovery 20 §0), so a run
  offers roughly one tactic per bless room across 4–6 phases;
* the 2026-11-25 POC save had **73** valid tactics collected and only 4 actors / 2 clears
  (Discovery 24 §15.7) — a collection accumulated over several runs, not a per-run ceiling.

So a run ends with a handful of tactics, well inside everything the UI can render, and no player
ever hits a "you cannot take another tactic" wall. Even if a slot were granted, it would not
change an offer, a lock, a quality or a collection value.

**Go/no-go: no-go.** Do not add `progressive_tactic_limit`, a ledger field, an item key or a new
JS module. If the owner wants more tactics per run, that is a different design (offer count or
free grants) and it would need the prefab card capacity (probe 3) and an economy decision first.

## 13. Proven vs probe

**Proven in code (a):** the absence of any owned-count check in `AddBless`, `selectBless`,
`BreedDungeonGetReward`, `setFesActorStatus` and the reward builders; the `BlessLimit` /
`BlessMisc` / `BlessRandomMisc` field sets; `maxCountByLabel` having no JS consumer;
`BlessSelectLimit` = `EHeatPunishType` value 12 → effects 4401/4402 → `choiceLock.count`
1/2 → `BuildBlessRewardLock`; the triggerGroup/gradation/label data facts (297 valid, 246 `None`,
51 gradation-1, no `unique` rows); the UI capacity behaviour of the five surfaces in §7.

**From existing owner probes / docs (b):** the local JS server authority and the
client-copy-vs-server-model rule (Discovery 42 §0); the 3-card offer, the `BlessSelectLimit`
card-lock model and the delivered-card path (Discovery 44 §1–§3); `blessSelect` semantics, the
297 live valid rows and the 73-tactic save (Discovery 24 §15.1, §15.7); `blessUseCount` as the
run-level "used" map (Discovery 24 §17); `maxPhase` 4/5/6 by mode (Discovery 20 §0).

**Needs a runtime probe (c):** see below. Nothing in the "no cap" conclusion depends on a probe;
the probes exist to falsify it hard, and to size the UI if the owner ever revisits the
"more tactics" idea.

## 14. Alternative: a Tactic Ascension reward (not a new room type)

If the design goal is a tactics-domain useful item, the game already implements
**ascension**: upgrade an owned tactic's `quality` (rarity/effect tier) while keeping the
same `id`. A white (quality 1) tactic becomes blue (quality 2), etc. This is a different
feature from #166's nonexistent cap, but it is the natural replacement for the *item* in
#167.

### 14.1 What the game already provides

| Building block | Evidence |
|---|---|
| `EBreedDungeonStageSelectRewardType.UpgradeBless = 6` | the offer type the client already renders (Discovery 44 §1). |
| `ModelBreedDungeon.refreshBlessUpReward(t)` | adds `t` QualityPoint, picks owned tactics with `RandomBlessCanUpdate(blessUpgradeRandomCount, …)`, raises each `skill.quality` to `min(4, quality + banked QualityPoint)`, then `selectBless` charges `quality - oldQuality` QualityPoint; the id is unchanged. |
| `EBreedDungeonRoomRewardType.BlessQualityUp = 3` | `checkReward` sees a pending count, calls `refreshBlessUpReward(1)`, consumes one count and returns the offer. Room events, elite rewards and fight-reward replacement can add the count. |
| `EBreedDungeonDeviceType.BlessUpgrade = 7` | `BreedDungeonOpenDevice` → `refreshBlessUpReward(device.upCount)`. Two devices exist (2301 `upCount 2`, 2302 `upCount 1`) and are placed in **Shop** rooms (`roomType 12`). |
| UI | `BattleChooseStrategy` already renders `UpgradeBless` cards with `oldQuality → quality`; no new UI is needed. |

### 14.2 “New room type” vs “new room reward”

A genuinely new `EBreedDungeonRoomType` is **not** feasible with the mod's DLL + JS
packaging: the enum is compiled in C#/JS, and the client selects a room prefab/scene/icon
per type; the mod ships no Unity assets. What *is* feasible is a new room **behavior** on
an existing type:

| Option | How | Cost / fit |
|---|---|---|
| **A. Inject `BlessQualityUp` into a chosen room** | before `checkReward`, call `ModelBreedDungeon.Instance.addRewardCount(BlessQualityUp, 1)` for one eligible room per zone (fight/elite; never boss/final) | smallest change; native offer/UI; the room keeps its normal type |
| **B. Force a `BlessUpgrade` device** | add device 2301/2302 to a Shop room's `deviceIds` or force its pool | visible shop interaction; the player pays `selectCost`; more intrusive |
| **C. Item-driven offer** | buffer a token in the ledger; at the next safe room call `refreshBlessUpReward(1)` and open the selection | no room change; needs a safe UI trigger |
| **D. True new room type** | new enum member + prefab + scene + localization | **no** — compiled enum and C#/native consumers; see below |

**Do not add an enum value.** `EBreedDungeonRoomType` is a compiled C# enum (24 values) and the
JS copy is a plain object; **40 JS files** reference it and further C#/native consumers switch on
it. A new value would need a patch at every consumer plus a prefab/scene; one missed switch falls
through to no icon/name, the wrong scene, or no reward. Enums cannot be inherited, and a C#/
IL2CPP enum cannot gain a member at runtime.

The room model already has an orthogonal discriminator: `STBreedDungeonRoom.rewardType`
(`EBreedDungeonRoomRewardType`). `CheckRoomTypeReward` falls through to
`checkRoomReward(room)` for every non-boss room, and that function switches on `rewardType` and
adds the `BlessQualityUp` count regardless of `roomType`. So:

| Variant | Result |
|---|---|
| `roomType = Fight`, `rewardType = BlessQualityUp` | **Native**: the client already renders `RoomReward_3` / `IcomRoomReward_3`, and it is a normal fight room. No UI patch needed. |
| `roomType = Potential`, `rewardType = BlessQualityUp` | Reuses the Potential room's visuals, but `DungeonUtils.FightRooms` excludes Potential (it is a **non-fight** room). The reward count still adds; only the four label/icon functions in `battlebreedselectroomitem.js` and `widgetbreedroom.js` need a `rewardType` branch to show “Tactic Ascension” instead of “Potential”. Probe the non-fight finish flow first. |

That is the practical answer to “inherited type + inject everywhere”: use the existing
`rewardType` axis and patch **two UI files**, not 40 enum consumers.

So “a room that grants an ascension” is possible; “a new room type” is not. Option A is the
closest to the request and reuses the native reward pipeline.

### 14.3 Recommended shape if adopted

- Item **Tactic Ascension** (`bbee_item_tactic_ascension`), `useful`, **3 copies** (quality
  1→4 is the only span; a 4th copy is a no-op).
- Each copy buffers **one** `BlessQualityUp` reward; at the next eligible room (not boss,
  final, or a room with no upgradable tactic) inject one count. The native `checkReward`
  builds the offer and the player picks the tactic; the same id gains one quality tier.
- Guard: inject only when `FesActor.blesses` has an upgradable tactic (`quality <
  maxQuality`, active, not a maxed gradation-4 line). `checkReward` consumes the count even
  when `refreshBlessUpReward` returns false, so a blind injection can waste the item.
- Decide the QualityPoint rule. The native reward adds **1** QualityPoint, but the offer
  raises by the **banked** QualityPoint total and charges that delta. If the intent is
  exactly one tier, cap the delta at 1 (or zero the banked points for the offer); otherwise
  a saved QualityPoint balance turns one copy into a multi-tier jump.
- Scope: individual Mind Training only; Co-op/Team use separate dungeon models. No
  `blessSelect`/threshold change: ascension raises an owned tactic's quality, not the
  collection count. No AP logic, character or mind gate is touched.

### 14.4 Verdict

Feasible and native; **not** a replacement for the missing #166 cap, but a credible
replacement for #167's *item* if the owner wants a tactics-domain useful item. It should be
its own discovery/issue (**Tactic Ascension**) rather than folded into #166.

## Recommendation

1. **Closed as not planned** (owner, 2026-12-07) for issue #166: there is no native owned/equipped tactics cap to raise, therefore no
   safe raise seam, no maximum and no progressive copy count (the +1-per-copy rule has no
   anchor).
2. **Do not** add a ledger field, item key, JS module or diagnostics row. Keep
   `BlessSelectLimit` untouched: it belongs to the heat composition (`progressive_entropy`), and
   the regulator already lowers or keeps it by design.
3. **Record the finding**: if the design conversation resurfaces as "more tactics per run", the
   only viable seam is a server-model grant or a bigger offer, both of which need an owner
   decision and a UI-capacity probe first.
4. **If a tactics item is still wanted**, use **Tactic Ascension** (§14), which the game already
   supports natively; it is a different feature and needs its own issue, not #166.

## Open questions / probes

Every probe is read-only and reversible; none writes the save. Probes 1–2 are Debug-only
diagnostics (`Diagnostics/*Probe.cs`, compiled out of Release); probe 5 is the only one that
mutates anything, and only inside a throwaway save.

1. **Falsify "no cap" (gameplay, no code).** On a throwaway AP slot, play a Mind Training session
   taking a tactic at every offer. Log at run end
   `BattleBreedRun.SilentInstance.dungeon.actorInfo.fesActor.blesses.length`,
   `Object.keys(...actorInfo.fesActor.activeBlesses).length`,
   `Object.keys(...actorInfo.blessUseCount).length` and the number of offers seen. Expect no
   rejection message at any point. If the game ever refuses an offer with an error code, capture
   `EErrorCode` — that would be the cap and would overturn §2.
2. **HUD overflow.** With the same run, log `WidgetBattleBlessShow.LayerList` child counts and
   `blesses.length` when the banner plays. Confirms whether the overflow is only visual (§7).
3. **Offer card capacity.** In `BattleChooseStrategy.SetContent`, log
   `this.listCardRef.size` and `this.stragegyCount`. Expected `3` cells / `3` cards; a 4th card
   would be unrenderable. Relevant only to the "bigger offer" alternative.
4. **Live `BlessSelectLimit` values.** Log `Xlsx.BreedDungeonFunctionConf.Get(4401)` and
   `.Get(4402)`: confirm the decoded `type` 52 (`BlessChoiceLock`) with `choiceLock.count` 1 and
   2 on the live table. This is a drift check; the mechanism is already code-proven.
5. **Trigger-node capacity.** Grant a large number of tactics via a Debug cheat (server model,
   throwaway save) and log whether `GamePlay.PlayerTriggerMgr.NewTriggerNode` returns `null`
   after N. A C#-side trigger table is the only place a *hard* ceiling could still hide; the JS
   has none.
6. **`maxCountByLabel` consumer.** With a Debug probe, log whether any code path rejects a second
   tactic sharing a label listed in `Misc.blessRandomMisc.maxCountByLabel`. Expected: never
   (no JS reader); a rejection would mean a C# consumer exists.
7. **Restored run.** Take tactics, quit to menu, restore, log `blesses.length` before/after.
   Expected: identical, no clamp (§6).
8. **Native ascension offer.** On a throwaway run with an owned quality-1 tactic and no banked
   QualityPoint, call `refreshBlessUpReward(1)` (or use device 2301) and log
   `rewards.map(r => ({id:r.skill.id, q:r.skill.quality, oq:r.skill.oldQuality, lock:r.lockType}))`.
   Expected: the same ids, `oq=1`, `q=2`, `rewardType=UpgradeBless`. Select one and confirm
   `blesses[id].quality=2` and a net-zero QualityPoint change.
9. **Injected room reward.** In a Debug hook, call `addRewardCount(BlessQualityUp, 1)` before
   `checkReward` in one fight room. Confirm the ascension offer opens, the count is consumed and
   no other room reward is lost.
10. **Banked QualityPoint.** With 3 banked QualityPoint, use one `BlessQualityUp` reward. Confirm
    whether the offer jumps by 3 tiers and charges 3; this decides the one-tier vs multi-tier
    rule in §14.3.
11. **No upgradable tactic.** With every owned tactic at quality 4, inject one count and confirm
    `checkReward` consumes it with no offer (the guard in §14.3 is then mandatory).
12. **Potential-asset ascension room.** Create one room with `roomType = Potential` and
    `rewardType = BlessQualityUp` for a run, finish it, and log `CheckRoomTypeReward` →
    `getRewardCount(BlessQualityUp)` → `stageSelectRewards.rewardType`. Confirm the non-fight
    room finish reaches `checkReward`, and whether the native name is still `RoomTypeRuby_10`
    before the label patch.

## Files inspected

| File | Use |
|---|---|
| `server/module/actor.js` | `AddBless`, `AddInheritBless`, `NewRefreshBlessActive` — no cap |
| `server/module/bless.js` | `FactionBlessRandomGenerator`: `blessFilter`, `RefreshBlessActive`, `UpdateBless` (delete/swap path), `RandomBlessFromAvailableFaction`, `RandomBlessCanUpdate`, `BuildBlessResult` |
| `server/model/breeddungeon.js` | `refreshBlessReward[Async]`, `Build*BlessReward`, `BuildBlessRewardLock`, `selectBless`, `BreedDungeonGetReward`, `BreedDungeonBalance`, `setFesActorStatus`, `generatePhase`, `phaseConf` |
| `server/model/player.js` | `UpdateBlessRecord`, `UnlockBless` |
| `server/views/dungeon.js` | `HandleApiBreedDungeonSelectReward` → `BreedDungeonGetReward` |
| `gameplay/battlebreedrun/battlebreedrun.js` | `RequestFinishStageData` (`blessUseCount` assembly), `TakeExistingDeviceReward` |
| `gameplay/battlebreedrun/battlebreedrunutil.js` | `RequestSelectBlessReward` (local API post) |
| `gameplay/battle/battlejs.js` | `UsedBlesses=[]`, `MarkBlessUsed`, `IsBlessAlreadyUsed` |
| `gameplay/battle/battlebreed.js` | `IsBlessAlreadyUsed` (array + dungeon map) |
| `gameplay/heat/heatutil.js` | `BlessSelectLimit` → `choiceLock.count`, `LegacyTacticsExtension` (`FesBlessSwitch`, Expert buff) |
| `widget/widgetactorbless.js` | in-run tactics list (`ScrollRect` + `ReserveChildren`) |
| `widget/widgetbattleblessshow.js` | HUD banner, `LayerList`, `OnlyLayer1 = length <= 6` |
| `widget/widgetfesactorselect.js`, `widget/blessgroupslot.js`, `widget/blessslot.js`, `window/battlepreparefesactor.js` | pre-run summary, 5 trigger-group slots, group rank icon |
| `window/battle/battlechoosestrategy.js` | offer window, prefab card map, `GetDataIndex` |
| `window/blesscollection.js`, `widget/widgetcapitalscreen.js` | collection count (`Object.keys`), 486-row wall |
| `gameplay/playertrigger/playertriggerutil.js` | `NewTriggerNodeByBless` (C# trigger node) |
| `gen/pbdef.js` | `BlessMisc`, `BlessRandomMisc`, `BlessLimit`, `EHeatPunishType`, `EBreedDungeonFunction`, `EPlayerTriggerGroup` |
| `gen/pbdef.js` (search) + repo `dlls/Assembly-CSharp.dll` | no `MaxBlessCount` / owned-count field in the metadata |
| decoded tables | `blessconf.json` (336/39/297), `blessqualityconf.json` (1340), `blessscreengridconf.json` (486), `heatpunishconf.json` (120), `breeddungeonfunctionconf.json` (547), `breeddungeonroomconf.json` (3896), `breeddungeondeviceconf.json` (143), `breeddungeondevicepool.json` (46), `misc.json` |
| repo: `js/bbee_tactics.js`, `js/bbee_difficulty.js`, `Difficulty/ApDifficultyModePolicy.cs`, `Runtime/ApDiagnostics.cs`, `docs/reference/84-tactics.md`, Discovery 44 | module/regulator/diagnostics/gate patterns |

## Cross-links to add

Do **not** apply these in this discovery pass.

| Target | Section | One-line sentence |
|---|---|---|
| `docs/reference/84-tactics.md` | top blockquote (after the Discovery 44 link) | The run's owned-tactic set has no native cap and `BlessSelectLimit` only locks offer cards — see [`../discovery/45-tactic-limit.md`](../discovery/45-tactic-limit.md). |
| `docs/discovery/24-archipelago-locations.md` | §15.1 (after the `blessSelect` table) | `fesActor.blesses` is a separate, unbounded per-run array; only [Discovery 45](45-tactic-limit.md) §1–§2 documents which field holds it and why it is not capped. |
| `docs/discovery/24-archipelago-locations.md` | §17.3 (after the `blessUseCount` bullet) | `blessUseCount` is a set of used tactics with no length check; the run set it is built from is examined in [Discovery 45](45-tactic-limit.md) §3–§6. |
| `docs/discovery/20-difficulty-model.md` | §5.3 (priority list, `BlessSelectLimit` row) | `BlessSelectLimit` is a card-lock count on the tactic offer (`BreedDungeonFunctionConf.choiceLock.count`), not an owned-tactic cap — see [`45-tactic-limit.md`](45-tactic-limit.md) §4. |
| `docs/discovery/44-tactic-rarity.md` | §3.4 (heading paragraph) | The owned-tactic side of the same screen has no cap at all; see [`45-tactic-limit.md`](45-tactic-limit.md) §2–§3. |
| `docs/reference/74-item-ledger.md` | Known limitations | No ledger field represents a tactic cap, because the game exposes no such cap ([`../discovery/45-tactic-limit.md`](../discovery/45-tactic-limit.md) Recommendation). |
