# Discovery 13 — Traps (temporary run debuffs)

> Issue: [Magelon-png/BBEeArchipelagoMod#13](https://github.com/Magelon-png/BBEeArchipelagoMod/issues/13)
>
> Goal: decide how Archipelago trap items become temporary, fair debuffs during an
> individual Breed run, which effect system to use, which debuffs are safe, and how the
> apply/cleanup lifecycle integrates with the exactly-once item receipt from discovery 17.
>
> Status: **discovery + two runtime POC retests (2026-11-23)** — the game's own run-debuff list
> was dumped, a debuff was injected through `ModelBreedDungeon.buffInfo.sanDebuffsRound`, it was
> re-applied by the game at the next room, and the POC's tracked entry expired after two rooms.
> The first retest used off-pool 8016/8017 and displayed `Trigger_8016` with localization/Xlsx
> errors; the second used pool-1 8027 and resolved the display (`More Damage Taken`), but exposed
> that the model and run `buffInfo` objects can share the same `sanDebuffsRound` array (the real
> duplicate root cause) and that the HUD list needs a second refresh in the room. The corrected
> POC passed the final retest: one `8027` row, the San trigger applied next room, expiry removed
> it, and the game log had no Xlsx or trap-localization errors. The 15-entry individual debuff
> pool was catalogued and its display strings were verified (8027 played; the rest code-level).

## 0. Answers at a glance

| Issue question | Answer |
|---|---|
| Which debuff/status systems exist? | Four layers: **in-battle buffs** (`GamePlay.BuffMgr`), **player trigger nodes** (`PlayerTriggerMgr`), **run-level buff lists** (`ModelBreedDungeon.buffInfo`), and **direct stats/resources** (`ActorAttrMgr`, `ModelBreedDungeon.resources`). Contracts (`specialEffectInfo`) are a fifth, condition-based layer and are out of V1. |
| Which one should traps use? | **Run-level debuffs in `buffInfo.sanDebuffsRound`**, chosen from the game's own debuff table (`BreedDungeonSanBuffLevelConf`) and re-applied by `BattleBreed.applySanBuffs()` every room. This is the same system the game uses for shop/rest curses: HUD-visible, saved with the run, and it survives room transitions. |
| Are effects persistent, timed or stackable? | `sanBuffsRound`/`sanDebuffsRound` are **run-persistent** (no automatic expiry) and saved with the dungeon; duplicates raise the level for the non-trigger effects (`GetSanBuffConfByType` counts them). `eventBuffsRound`/`eventDebuffsRound` are **room-counted** and auto-expire, but `eventDebuffsRound` is not shown in the individual-Breed HUD list. `BuffMgr` buffs are **per actor/room**, with a duration in seconds and per-`BuffConfig` stack rules. Trigger nodes are per actor and can have CD/duration in their own config. |
| Which are safe/non-soft-locking? | The game ships a curated 15-entry **individual debuff pool** (pool 1) for exactly this purpose: MP recovery down, enemy HP/armor up, damage taken up, intermittent damage, fewer rewards, etc. None blocks progression. The 8501+ challenge/heat debuffs (stun, HP-to-5%, "all negative effects") are **not** safe for V1. |
| How to apply only during a run? | Gate on `BattleClassName == "BattleBreed"`, a live `BattleBreedRun`, `run.dungeon.finished == false` and a room stage. Queue the trap when it arrives; add **buff** traps to the run model at the **room-finish boundary** (`ModelBreedDungeon.UpdateBuffInfo`), so the room-clear HUD refresh confirms them and `applySanBuffs()` activates them in the next room. Apply direct stat/resource effects at the next `breedStageInit` postfix, when the new player exists. Never apply in the lobby/prep/menu. |
| How to clean up? | Remove the AP-owned entries from `ModelBreedDungeon.buffInfo.sanDebuffsRound`; the next `applySanBuffs()` removes the trigger nodes. At run end `ModelBreedDungeon.clear()` replaces the whole `STBreedDungeon` (and its `buffInfo`) and the run copy is discarded. |
| What about a trap arriving in a menu or between runs? | Queue it in the in-save AP ledger and apply it at the next room start. Never apply from the AP callback. |
| How to avoid bricking a run? | Curated whitelist only, severity budget, max 2 active run debuffs, one new trap per room, duplicate debuffs extend duration instead of stacking, hard clamps on direct resource effects, and `run.dungeon.finished == false`. |
| Where do trap definitions live? | Effects/game ids in a **mod data file** (`traps.json`, embedded default + config override). The AP world owns item names/weights. Do **not** put game buff ids in the world; map item names (preferably via `slot_data`) to mod trap ids. |
| Verdict | **Use `sanDebuffsRound` + an AP-owned room budget.** Keep `BuffMgr` for rare short in-room effects and direct stats/resources for a small "resource" family. Do not use `eventDebuffsRound` for V1 because the individual HUD does not list it. |

## 1. What a "trap" can be in this game

### 1.1 The four usable layers

| Layer | Owner / lifetime | Duration model | HUD | Use for traps |
|---|---|---|---|---|
| `GamePlay.BuffMgr` (`AddBuff`/`Remove`) | `ActorBase.BuffMgr`; the player actor is recreated per room | Seconds (`Fp`), `BuffConfig` stack/coexist rules | Buff icon (if configured) | Short, punchy in-room effects (slow, input lock, MP drain). **Room-scoped.** |
| `GamePlay.PlayerTriggerMgr` (`AddTriggerNode`) | Player actor; re-applied from run state | Trigger's own CD/duration; node stays until removed | Trigger/buff list | Implementation detail of the run-debuff layer; not a standalone trap API. |
| `ModelBreedDungeon.buffInfo` lists | Local "server" model, saved in `DataSave` | `san*` = run-persistent; `event*`/chaos = room-counted | `sanBuffsRound`/`sanDebuffsRound` are listed | **Primary trap vehicle.** |
| `ActorAttrMgr` + run resources | Player actor / `ModelBreedDungeon.resourceInfo` | Immediate; actor stats room-scoped, FesActor stats/run resources persistent | HP/MP/San/coins/time bars | Resource and one-shot stat traps, with clamps. |

### 1.2 The recommended vehicle: the game's own run curses

`STBreedDungeon.BuffInfo` (in `Gen/pbdef`) has these lists:

| Field | Meaning | Auto-expiry |
|---|---|---|
| `sanBuffsRound` | positive run buffs (sanctity buffs) | no (some `DungeonFunction` entries are decremented explicitly) |
| `sanDebuffsRound` | **negative run debuffs (curses)** | no |
| `eventBuffsRound` | temporary positive event buffs | yes, `DungeonUtils.UpdateSanBuffRound` |
| `eventDebuffsRound` | temporary negative event debuffs | yes, inline `effectRound--` in `UpdateBuffInfo` |
| `chaosEventInfo` | elite-event chaos rewards/challenges | yes, `remainRound--` |
| `specialEffectInfo` | contract room conditions/buffs | condition-driven |

Each entry is a `BuffRound { buffId, effectRound, source }`. A `buffId` resolves through
`Xlsx.BreedDungeonSanBuffLevelConf.Get(buffId, level)` to a `PlayerTrigger` (or
`envTrigger`), or to one of the non-trigger effect types
(`EBreedDungeonSanBuffEffectType`: `ShopPriceUp`, `HpRecoveryDisable`,
`DungeonFunction`, `CalculateFightDamage`).

The game re-applies the four `*Round` lists at every battle stage:

```js
// gameplay/battle/battlebreed.js
breedStageInit() {
  // ... timeout, BattleWinProtect ...
  if (!a.virtualStage) {
    if (this.applySanBuffs(), a.currentRoom) { /* room triggers */ }
  }
}

applySanBuffs() {
  const self = this.Battle.PlayerSelf;
  const buff = BattleBreedRun.SilentInstance.dungeon.buffInfo;
  let list = GetSanBuffs(buff.sanBuffsRound)
    .concat(GetSanBuffs(buff.sanDebuffsRound))
    .concat(GetSanBuffs(buff.eventBuffsRound))
    .concat(GetSanBuffs(buff.eventDebuffsRound));
  const old = self.TriggerMgr.FindTriggersBySource(PlayerTriggerNodeSource.San, true);
  for (const node of old)
    if (!list.find(x => x.BuffId === node.BlessID))
      self.TriggerMgr.RemoveTriggerNodeByIdx(node.Id);
  for (const b of list) BattleFesActorBuffUtils.ApplyOneSanBuff(b, this.Battle);
}
```

`ApplyOneSanBuff` creates a `PlayerTriggerNode` with `Source = San` and
`BlessID = buffId`, or applies an `envTrigger` to the monster environment. This is why the
POC's injected debuff reappeared in the next room with a live trigger node.

### 1.3 What is not a trap

| Idea | Why not |
|---|---|
| Kill / HP-to-zero | That is DeathLink (#12), a different feature and a run-ending event. |
| Permanent stat write on `FesActor` | No clean revert; can brick a run and persists unexpectedly. Use trigger-based debuffs. |
| `eventDebuffsRound` as the default vehicle | It auto-expires correctly, but the individual-Breed HUD (`WidgetBattleBreedStatus.RefreshSanBuffsAndRoomBuff`) lists `sanBuffs/sanDebuffs/chaosEvent/specialEffect/eventBuffs` and **not** `eventDebuffsRound`. The effect works but is invisible. |
| Input lock without a timer | Can soft-lock a run; the game uses global action locks for cutscenes, not debuffs. Avoid in V1. |
| Removing player buffs/potentials | Out of trap scope and hard to restore. |

## 2. Effect APIs

### 2.1 In-battle buffs: `GamePlay.BuffMgr`

C# metadata (`dlls/Assembly-CSharp.dll`, Il2CppInterop dummies):

```csharp
public Buff AddBuff(
    string idx, Fp dur, Fp str, int stack,
    ActorBase caster = null,
    SkillActivateFixedPointWrap skact = null,
    string buffDamageId = null,
    Il2CppSystem.Object oParamSet = null);

public Buff AddBuff(BuffStartParam buffSP);
public void AddBuffQueued(BuffStartParam buffSP);
public Buff Find(string idx);
public bool BuffExist(string idx);
public void Remove(string idx);
public void RemoveAll();
public void RemoveAllQuiet();
public void ChangeBuffStack(string idx, int stack);
public Buff RemoveByTagMask(ulong tagmask);   // RemoveBySource / RemoveByCasterTag also exist
```

`BuffStartParam` carries `Idx`, `Duration`, `StrengthInit`, `Stack`, `Caster`, `Ssss`,
`ParamSet`. `Buff` exposes `Duration`, `TimeRemain`, `Strength`, `Stack`, `MaxStack`,
`CoexistLayerCount`, `TagMask`, `Source`, `Caster`, `Destroyed`, `Terminate()`.

`BuffConfig` (table row) carries the stacking policy:

| Field | Meaning |
|---|---|
| `AddReplaceType` | `AddStack`, `Reject`, `Replace`, `CoExist`, `ReplaceLessStr` |
| `TimeReplaceType` | `KeepTime`, `AddTime`, `KeepLonger`, `RestartAsNewDur` |
| `CoexistStrCalcType` | `SumStrength`, `MaxStrength`, `MinStrength` |
| `CoexistTimeType` | `Combine`, `FixedDuration` |
| `MaxStack`, `AllowAddToInvincipal`, `MaxArmorLevel` | caps |
| `Tags`, `TagMask` | removal/filter keys (`RemoveByTagMask`) |
| `LogicArray` (`BuffLogicConf[]`) | the actual effect: HP/MP, move/attack speed, input locks, stun, shield, attr change, resistance, AI, visual replacement, etc. |
| `DisplayConf`, `AudioCue`, `AddEffects` | icon/name/warning bar/audio |

The `BuffLogic_*` family in the assembly shows the available effect vocabulary:
`HpOverTime`, `HpChange`, `MpDecR`, `MPTimeRecoverRateAdd`, `MoveSpeedChange`,
`MoveSpeedChangeRatio`, `BuffSpeedChange`, `ActiveActSpeedChange`, `PassiveActSpeedChange`,
`AttrChange`, `ShieldChange`, `Stun`, `LockInputAttack`, `LockInputMove`,
`LockInputAttackUntilPress`, `BlockMove`, `ChangeAI`, `PauseAI`, `ReplaceAction`,
`ReplaceEffect`, `ReplaceAudio`, `HideBody`, `NoGravity`, `ChangeSan`, `ChangeSanOverTime`,
`ResistanceChange`, … Full list in the evidence index.

**Important lifetime:** the player actor is rebuilt for each room (`BattleBreedRun.CreateBattle`
/ `EnterPhaseStage` per stage), and `BuffMgr` belongs to the actor. A `BuffMgr` buff therefore
does **not** survive a room transition. Use it for a short in-room punch, or re-apply it from
the AP ledger at every room.

Example from the game itself (movement slow, 1 s, strength 0.96):

```js
// gameplay/... (BossDieEffectAndSlow)
player.BuffMgr.AddBuff("slow_all_buff", U.FloatToFp(1), U.FloatToFp(0.96), 1, caster);
```

Another example (`spShopLockInput`) locks input during a shop interaction:

```js
owner.BuffMgr.AddBuff("1202_noeffect", U.FloatToFp(999), U.FloatToFp(s), 1);
owner.BuffMgr.AddBuff("spShopLockInput", U.FloatToFp(999), U.FloatToFp(1), 1);
```

Those are useful examples, not a production trap list: the buff ids are game-internal and
must be curated from `BuffConfigMgr` at runtime.

### 2.2 Persistent trigger nodes: `PlayerTriggerMgr`

```csharp
public bool AddTriggerNode(PlayerTriggerNode node);
public void TriggerNodeStartOnInstantAdded(PlayerTriggerNode node);
public List<PlayerTriggerNode> FindTriggersBySource(PlayerTriggerNodeSource source, bool includeInactive = false);
public void RemoveTriggerNodeByIdx(int idx);
public void RemoveTriggerNodeByTag(string tag);
public static PlayerTriggerNode NewTriggerNode(int idx, int lv);
```

`PlayerTriggerNodeSource` values: `None`, `Persistant`, `Potential`, `Talent`, `Bless`,
`Royale`, `Cheat`, `Equip`, `San`, `RoomBuff`, `Plot`, `Chip`, `AttrToResDevice`,
`SpecicalRoom`, `Burst`, `TalentInherit`. The POC observed source `8` (`San`) on the
injected debuff.

`PlayerTriggerNode` carries `Id`, `Lvl`, `Source`, `BlessID`, `Icon`, `Tag`,
`TriggerGroup`, `Inactive`, `CDRemain`, `ParamSet`, `Conf`. A trigger can have its own CD and
duration logic; it is **not** a simple countdown API. The run-buff layer is the countdown
owner for traps.

### 2.3 Run-level buffs: `ModelBreedDungeon.buffInfo`

The local "server" model is a `DataSaveWrapper` registered in `ServerModel.createModelMap()`,
so it is one of the saved `DataSave` models:

```js
// server/model/breeddungeon.js
class ModelBreedDungeon extends DataSaveCore.DataSaveWrapper {
  get buffInfo() {
    this.data.buffInfo || (this.data.buffInfo = new P.STBreedDungeon.BuffInfo);
    this.data.buffInfo.eventBuffsRound  || (this.data.buffInfo.eventBuffsRound = []);
    this.data.buffInfo.eventDebuffsRound || (this.data.buffInfo.eventDebuffsRound = []);
    this.data.buffInfo.chaosEventInfo   || (this.data.buffInfo.chaosEventInfo = []);
    return this.data.buffInfo;
  }
  clear() { this.data = P.STBreedDungeon.create(); /* ... */ }
}
```

The client run works on `enterData.dungeon` (`BattleBreedRun.dungeon`). In most paths it is a
copy, but early in a run it can be the same object as the model (see the pitfall below); the
copy is refreshed from the model on every room-finish response:

```js
// gameplay/battlebreedrun/battlebreedrun.js, room finish
c.res.buffInfo && (g.enterData.dungeon.buffInfo = c.res.buffInfo);
```

**Pitfall found by the POC (twice):** `run.dungeon.buffInfo` is not reliably a deep copy.
Early in a run it can be the *same object* as `ModelBreedDungeon.Instance.buffInfo`; in the
second retest the two `buffInfo` objects were **different** but their `sanDebuffsRound`
properties were the **same array**. A container-level identity check is therefore not enough:
writing to both inserts the same entry twice through two different paths. The duplicate
immediately makes `GetSanBuffConfByType` count two entries and look up level 2, which does not
exist (`[Xlsx] BreedDungeonSanBuffLevelConf ... (buffId, level) 8027, 2`), and a later
single-entry removal leaves a stale trigger alive.

The robust recipe is:

1. mutate **one authoritative list** (`ModelBreedDungeon.Instance.buffInfo.sanDebuffsRound`);
2. dedupe by `buffId` before inserting; if the run already carries the debuff, extend its
   duration instead of adding a second row;
3. if the run copy is a different object, **assign the model list to it** (share the array)
   instead of pushing a copy;
4. remove by `buffId` (all AP-owned rows), not by object identity, because the game can replace
   `buffInfo` between rooms.

#### Adding a debuff

The game's own add path is `DungeonUtils.AddNewSanBuffDirect(dungeon, poolId, isDebuff)`:

```js
AddNewSanBuffDirect = function (dungeon, poolId, isDebuff = true, ...) {
  const pool = XlsxUtils.BreedDungeonSanBuffRandomPool.get(poolId);
  const list = isDebuff ? dungeon.buffInfo.sanDebuffsRound : dungeon.buffInfo.sanBuffsRound;
  // filter already-owned ids below BreedDungeonSanBuffMaxLevel, exclude dungeon excludes,
  // weighted pick, then:
  list.push(P.BuffRound.create({ buffId, effectRound }));
};
```

For an AP trap the buff id is chosen by the mod, not random:

```js
const M = require("Server/Model/BreedDungeon").ModelBreedDungeon.Instance;
const P = require("Gen/pbdef");
M.buffInfo.sanDebuffsRound.push(P.BuffRound.create({ buffId: 8027, effectRound: 2 }));
// mirror only if the run copy is a different object/array
```

`effectRound` is not decremented by the game for `sanDebuffsRound`; it is kept for
bookkeeping and for the entry to look like a normal `BuffRound`. The **AP layer owns the
duration** and removes the entry when the room budget is spent.

#### Removing a debuff

The game's removal path is `DungeonUtils.RandomRemoveSanBuff(dungeon, count, isDebuff)`; it
removes random entries by `buffId`. For an AP trap, remove the exact entries:

```js
M.buffInfo.sanDebuffsRound = M.buffInfo.sanDebuffsRound.filter(e => e !== ownedEntry);
// or by buffId when the trap owns exactly one entry:
M.buffInfo.sanDebuffsRound = M.buffInfo.sanDebuffsRound.filter(e => e.buffId !== trapBuffId);
```

The next `applySanBuffs()` sees the shorter list and removes the stale `San` trigger node.
The POC verified this path: `TRAP_REMOVE buffId=8017 model=true run=true`, and the San trigger
list returned to the previous value.

#### HUD

`WidgetBattleBreedStatus.RefreshSanBuffsAndRoomBuff()` feeds
`BattleUISanBuffList.RefreshSanBuffsAndRoomBuff(sanBuffs, sanDebuffs, roomBuff)` and the
debuff list is rendered from `sanDebuffsRound` via `BattleFesActorBuffUtils.GetSanBuffs`.
`RefreshSanBuffsAndRoomBuff` is called at battle start and after a room finish, so a trap
applied at a room start is visible without extra work; a mid-room POC injection calls it
explicitly.

**HUD timing trap:** `BattleUISanBuffListTouch.RefreshSanBuffs` calls
`ReserveBuffs(sanBuffs, sanDebuffs, !this.init)` and only then sets `this.init = true`. On the
**first** call the list is initialized in the collapsed/count-only state; the named list is
rendered on a **second** call. That is why the POC's mid-room trap was only confirmed when the
room finished (the room-finish refresh is the second call). A trap application should either
happen at a room start where the widget's own `Start`/room-finish refresh provides the second
call, or call `RefreshSanBuffsAndRoomBuff()` twice (or once more after a short delay) and show
a `WindowUtil.QueueMessages("Trap: …")` toast for immediate confirmation.

### 2.4 Direct stats and resources

`ActorAttrMgr` (player actor, room-scoped) exposes the bounded helpers:

```csharp
void SetHP(Fp value); void ChangeHPBy(Fp delta); void SetHPToMax();
void SetMP(Fp v, int order); void ChangeMPBy(Fp delta, int slot);
void SetSan(Fp value); void ChangeSanBy(Fp delta);
void SetShield(Fp v); void ChangeShieldBy(Fp delta, out Fp changeResult);
void SetRebornUseCount(int value); void SetHealthFlaskUseCount(int value);
bool GetResistance(...); void SetResistance(...);
```

`San` is an integer (`San`, `MinSan`, `MaxSan`); the observed
`Misc.breedDungeonMisc.sanBuffEffectConf.effectSanMax` is `300` and the POC run started at
`San = 0`. San contributes to the `ExtraDrop` rate through `BreedDungeonSanValueEffectConf`;
a San-loss trap is an economy debuff, not a combat kill.

Run resources live in `ModelBreedDungeon.resourceInfo.count` and are read by the client via
`BattleBreedRunBase.getResourceNum`:

```csharp
void addResource(EBreedDungeonResType type, int count, ...);
void costResource(EBreedDungeonResType type, int count);
int getResource(EBreedDungeonResType type);
```

`EBreedDungeonResType` includes `Coin = 5`, `Time = 13`, `Refresh = 14`, `Hashrate = 1`,
`TalentPoint = 2`, `HpEssence = 3`, `PotentialPoint = 4`, `QualityPoint = 6`.
`BattleBreedRunBase.extraCountDown` is the Time resource; a time trap must clamp it and skip
the final room.

`FesActorUtils` attributes (`EAttrType`) are the run-persistent character stats; avoid direct
writes for traps because there is no clean revert.

### 2.5 Visual and control effects

| Effect | API | Assessment |
|---|---|---|
| Message/toast | `WindowUtil.QueueMessages(text, priority)` | Always safe; use for "Trap: …" |
| Scene effect | `BattleScene.StartSceneEffect("Common/…")` | Mostly death/portal effects; not a generic visual layer |
| Fog | run debuff `8013` (`Entropy Fog`) | Visual/atmosphere, no damage; good "visual trap" |
| Butterfly swarm | run debuff `8014` (`Unwanted Attention`) | Visual, no damage; good "visual trap" |
| Movement slow | run debuff `8026` (`Heavy Body`) or `BuffMgr("slow_all_buff")` | Control-ish, mild |
| Input lock | `BuffLogic_LockInputAttack`/`LockInputMove` via a `BuffConfig` id, or `U.SetAllActionLock` | **Not V1**: needs a curated buff id; a manual toggle needs a hard timeout and scene cleanup |
| Stun on hit | run debuff `8502` (`Shock Protection`, 1.5 s) | Control, harsh, off the individual pool; default off |

## 3. Apply and cleanup lifecycle

### 3.1 State machine

```
AP ReceivedItems replay/live tail (#17)
    -> trap item matched to a mod trap id
    -> ledger: pendingTraps.push({ trapId, streamIndex })
    -> (no game effect yet; save ledger; optional "Trap queued" toast)
Room finish (ModelBreedDungeon.UpdateBuffInfo, before BuildFinishRes)
    -> expire AP traps whose room budget is spent (remove from model buffInfo)
    -> apply at most one pending BUFF trap to ModelBreedDungeon.buffInfo.sanDebuffsRound
    -> the BuildFinishRes copy carries it to the run; the room-clear HUD refresh,
       delta popup and next room's applySanBuffs() show/apply it
Next BattleBreed.breedStageInit postfix
    -> apply pending DIRECT stat/resource effects on the new PlayerSelf (toast)
    -> HUD refresh (twice) for direct effects if needed
Run end / Quit / death / manual quit
    -> ModelBreedDungeon.clear() resets the dungeon (and buffInfo)
    -> clear active traps; keep pending for the next run
```

The buff trap is deliberately applied at the **end** of a room, not mid-fight: the game's
HUD list and `ShowSanBuffGain/Lost` delta confirmation run at the room-clear boundary, and
`applySanBuffs()` runs at the next stage init. A trap therefore takes effect from the next
room and is confirmed on the room-clear screen. This avoids the mid-room HUD refresh problem
(§2.3) and the surprise of a debuff appearing between two attacks.

### 3.2 Where to hook

| Hook | Use |
|---|---|
| `ModelBreedDungeon.prototype.UpdateBuffInfo` post-original | Expire old traps and add the next pending **buff** trap; runs inside `BreedDungeonRoomFinish` before `BuildFinishRes`, so the response and the room-clear HUD include it |
| `BattleBreed.prototype.breedStageInit` postfix | Direct stat/resource effects once the next room's player exists; toast; optional HUD refresh |
| `BattleBreedRun.prototype.Quit` / `BreedDungeonBalance` | Clear active traps and per-run counters; the model's own `clear()` already resets `buffInfo` |
| AP `ItemReceived`/packet stream | Enqueue only; never touch Puerts/game objects from the socket thread |

Do **not** add a buff trap in the `breedStageInit` prefix just to make it "early": the HUD
widget is initialized in the collapsed state and only the room-clear refresh renders the named
list. Applying at room end is the supported, visible path. Direct effects cannot be applied at
room end because the next player actor does not exist yet; use the next `breedStageInit`
postfix for those.

### 3.3 Room budget and expiry

Do not decrement on `UpdateBuffInfo` blindly (the POC saw one call per room but the method is
also used by both the sync and async room-finish paths). Use a monotonic room key from the run:

- `run.curPhaseInfo.phaseIndex` + `run.currentPhaseInfo.currentStageIndex`, or
- an AP-owned `roomCounter` persisted in the ledger and incremented at each room finish.

Store `expiresAt` as a tuple/counter, not a mutable `roundsLeft` that two callbacks can
decrement twice. At the room-finish `UpdateBuffInfo`, first remove every AP-owned entry whose
`expiresAt <= now`, then add the next pending trap. The room-clear response/HUD then shows the
removal and the new trap, and the next `breedStageInit` applies the shorter/new list.

### 3.4 Menus, other modes, between runs

| State | Action |
|---|---|
| Lobby / title / prep (`BattleClassName != "BattleBreed"` or no run) | Keep pending; optional "Trap queued" toast; no game mutation |
| Pause / reward / rest / shop window during a run | Keep pending until the room-finish boundary (buff) or the next stage init (direct); never apply from the item callback |
| Results screen (`run` gone or `dungeon.finished`) | Keep pending for the next run; never apply |
| Other modes (Explore, Challenge, Boss Rush, Team/Co-op, PvP) | Keep pending; V1 traps are individual Breed only |
| Alt-F4 / restore prompt | The model is saved with the dungeon and the ledger is in the save; on restore the game re-applies the buffs. Pending traps are still pending |
| Multiple AP slots | The ledger is per save/slot, so trap state follows the slot; never read another slot's config file |

### 3.5 Exactly-once (#17 integration)

Traps are **effect items, not desired-state items**. They must not be re-applied from the
`index: 0` replay:

- On the full replay, only advance the cursor; do not enqueue historical traps.
- On adoption (existing save without a ledger), skip all one-shot effects (including traps),
  set the cursor to the current stream length and warn.
- When a trap is applied, persist `appliedSeq`/`pendingTraps` in `bbee_ap` in the same main-thread
  turn as the game mutation, then `TsDataSaveManager.Instance.ManualSave()` at the batch
  boundary.
- A save rollback removes both the game effect and the ledger entry (they share the save), so
  the item is replayed and may be applied again — correct, because the earlier effect was lost
  with the save.

## 4. Safety and anti-brick rules

### 4.1 Hard rules

1. **Curated whitelist only.** Default to the 15-entry individual debuff pool (§5.1). Do not
   ship 8501+ challenge debuffs, `Entropy Spiral` (8509, "obtain all negative effects"),
   `Life Strike` (8506, HP to 5%) or `Repair Protocol` (8511) as traps.
2. **No instant death, no HP zero, no permanent input lock, no "no heal forever".**
3. **Bounded direct effects:** coin/time/MP/San losses clamp to `0` (time floor 30 s), skip
   when the run is finished or in the final boss/reward, and never reduce HP directly in V1.
4. **Never apply in the lobby/prep/other modes.** The gate is run state, not the item arrival.
5. **One new trap per room**, max **2 active run debuffs**, severity budget **4** (S1=1,
   S2=2, S3=3).
6. **Duplicates extend the existing entry's duration**, they do not push a second `BuffRound`
   (which would raise the level for `ShopPriceUp`/`HpRecoveryDisable` via `GetSanBuffConfByType`).
7. **Respect `BreedDungeonSanBuffMaxLevel`** when a trap maps to a stacking family.
8. **No trap after `run.dungeon.finished`** (the clear is secured; #9/#12 use the same guard).

> **Implementation amendment (#79):** the owner removed the active-count and severity
> budget. Multiple queued traps may be applied in the same room finish, in stream order.
> A duplicate `buffId` is rerolled to a fresh debuff instead of merging; if all usable
> debuffs are already active, the receipt stays queued. The zone/run S3 exclusion remains.

### 4.2 Failure modes

| Failure | Guard |
|---|---|
| Model/run `buffInfo` are the same object | Compare identities; insert once; remove by buffId/all owned entries (POC bug) |
| Duplicate entries raise the effect level | Dedupe by buffId before adding |
| Trigger node remains after removal | Remove the entry, then call `applySanBuffs()`; it removes San nodes not in the list |
| Trap arrives while paused | Queue; apply at next stage init |
| Run ends with active traps | Model `clear()` resets everything; clear AP active state |
| Alt-F4 mid-room | Save/restore keeps model buffInfo; the next stage init re-applies |
| Traps replayed on reconnect | #17 cursor/adoption; do not apply historical trap items |
| Trap item unknown to this mod version | Log warning + optional toast; skip; do not crash |
| A rest/shop or zone clear removes the curse | `RandomRemoveSanBuff` / `RemoveSanDebuff` devices are vanilla; the zone-clear reward can remove 1 debuff. The trap ends early (fair); the ledger must reconcile the missing model row instead of keeping it active. |

## 5. Trap catalog

### 5.1 Individual Breed debuff pool (pool 1, 15 entries)

The game's own `BreedDungeonConf` has separate `buffPool` (positive) and `debuffPool`
(negative) ids. The POC catalog captured `buffPool` (2 for the individual dungeons
`1000`–`1003`, `3000`–`3004`; 12 for the alternate family `2001`–`2003`, `4001`–`4004`) but not
`debuffPool`. The pool contents identify the pairing: pool 1 is the 15-entry individual
debuff set, pool 11 is the same set plus three team-only debuffs (18 entries), and pools 2/12
are the positive sets (72/76 entries). All debuff-pool weights are 1000. This is the game's
curated curse list — the safest source for AP traps. Verify the `debuffPool` field on the
installed build before shipping (one table row per dungeon).

| buffId | Name | Effect | Suggested severity | Suggested rooms |
|---|---|---|---|---|
| 8002 | MP Recovery ↓ | MP recovery speed −30% | S1 | 3 |
| 8003 | HP Boost | Standard enemies +20% HP | S1 | 3 |
| 8009 | Afterlife Bomb | 30% chance on enemy death: explosive 200 damage | S2 | 2 |
| 8015 | Extra Armor | Standard enemies gain armor equal to 20% HP | S2 | 2 |
| 8020 | Tele-Hunter | Enemies teleport to you out of detection range, 5 s CD | S1 | 2 |
| 8024 | Skill DMG Reduction | Skill damage −30% | S2 | 2 |
| 8025 | Attack DMG Reduction | Attack damage −30% | S2 | 2 |
| 8027 | More Damage Taken | Damage taken +30% | S3 | 1–2 |
| 8031 | Legacy Recovery ↓ | Legacy cooldown +30% | S1 | 3 |
| 8038 | Chance High HP | 20% chance an enemy gains +50% HP | S1 | 3 |
| 8039 | Intermittent Thunder | Every 10 s: 100 damage lightning | S2 | 2 |
| 8040 | Intermittent Butterflies | Every 10 s: 100 damage, butterflies killable | S1 | 3 |
| 8053 | Mixture Less Effective | HP mixtures heal −50% | S2 | 2 |
| 8055 | Fewer Rewards | Exchange Points −10% | S1 | 3 |
| 8057 | Killstreak DMG Reduction | Below 3 killstreak: damage −30% | S1 | 2 |

Observation: the positive pool 2 has 72 entries (the run's "san buffs"); the negative pool has
only 15, all with names/descriptions in the localization table. The level config's
`modeRound.effectRound` is `999` for every pool-1 entry — the game treats them as
run-persistent, which is why the AP layer must own the room budget. `8016` (`ShopPriceUp`,
effectType 1) and `8017` (`HpRecoveryDisable`, effectType 2) are **not** in the individual
debuff pool; the POC used them because they are unambiguous non-trigger effect types. They
are valid extra traps if the mod wants an economy/heal variant, but they are off-pool. They
also have no localized `TriggerName_`/`TriggerDesc_` in this build: the HUD falls back to
`Trigger_<buffId>` and the game logs `[Localization] Missing localization` warnings. Do not
put them on the HUD path without a display override.

**8040 soft-lock attribution (corrected 2026-12-13).** V1 disabled `intermittent_butterflies`
(8040) because a room-completion block was attributed to its spawned actors
(`AI357201_empty`). The block was later traced to a **vanilla bug**: clearing a room very
fast can leave the room uncompleted until the player returns to the main menu. It
reproduces under God mode with no trap active, so the debuff is not the cause. 8040 is
selectable again in 4.0.0.

### 5.2 Extra candidates (off-pool, opt-in)

| buffId | Name | Effect | Category | Severity | Rooms |
|---|---|---|---|---|---|
| 8013 | Entropy Fog | Fog always in the battle space | Visual | S1 | 2 |
| 8014 | Unwanted Attention | Butterfly swarm chases the battle space | Visual | S1 | 2 |
| 8026 | Heavy Body | Movement speed reduced | Control/stat | S1 | 2 |
| 80411 | Mixture Disabled | HP mixtures disabled | Resource | S2 | 1 |
| 8502 | Shock Protection | Stunned 1.5 s when taking damage | Control | S3 | 1 |

Tiered variants exist for a few families and share one trigger id:
`80421`–`80424` More Damage Taken 25/50/75/100%, `80431`–`80434` Sturdy Enemies
50/100/150/200%, `80441`–`80444` Slower MP Recovery 30/45/60/75%, `80451`–`80454`
Legacy cooldown, `80471`–`80474` Heavier First Injury, `80481`–`80484` Max HP Reduced.
Because they share the trigger id, adding two tiers from the same family is redundant (the
second trigger node is the same id/level); use a single tier per family.

### 5.3 Direct traps (no buff table)

| Trap | Mechanism | Fair bounds | Severity | Duration |
|---|---|---|---|---|
| Coin tax | `ModelBreedDungeon.costResource(Coin, floor(current * 25%))` + mirror to run copy | floor 0; never negative | S1 | instant |
| Time tax | `costResource(Time, 30)` / `extraCountDown` | keep ≥ 30 s; skip final boss/reward | S2 | instant |
| San drain | `PlayerSelf.Attr.ChangeSanBy(U.FloatToFp(-50))` | clamp MinSan/MaxSan; lowers the ExtraDrop rate | S1 | until rest/shop recovery |
| MP drain | `ChangeMPBy` on one or all slots | never kills; MP regen resumes | S1 | instant |
| Shield break | `SetShield(0)` | only if shield > 0; cosmetic/combat | S1 | instant |
| Message-only | `WindowUtil.QueueMessages("Trap: …")` | always safe; use for unknown/visual | S0 | instant |

Do not write `FesActor` stats directly: there is no clean revert and they persist in the run.

### 5.4 Recommended V1 shortlist

A small, varied first set that covers the four requested families without a brick risk:

| Mod trap id | Source | Family | Severity | Rooms | Why |
|---|---|---|---|---|---|
| `mp_drought` | 8002 | stat | S1 | 3 | Felt by every build, never fatal |
| `enemy_vigor` | 8003 | stat (enemy) | S1 | 3 | Longer fights, no new damage |
| `enemy_armor` | 8015 | stat (enemy) | S2 | 2 | Punishes low-damage builds |
| `glass_frame` | 8027 | stat | S3 | 1 | The "danger" trap; short |
| `thunder_tithe` | 8039 | stat/environment | S2 | 2 | Visible, periodic battlefield hazard |
| `market_tax` | 8055 | resource | S1 | 3 | Economy pressure, no combat risk |
| `fog` | 8013 | visual | S1 | 2 | Atmosphere-only, safe |
| `heavy_body` | 8026 | control | S1 | 2 | Movement pressure, no input lock |
| `coin_tax` | direct | resource | S1 | instant | Immediate, clamped to 0 |
| `san_drain` | direct | resource | S1 | instant | Affects extra drops, not survival |

Start with these 10; the other pool-1 entries are ready to enable later. Do not ship the
8501+ challenge set as traps.

## 6. Trap definitions: where they live

### 6.1 Ownership split

| Data | Owner | Why |
|---|---|---|
| Trap list, weights, roll rules | AP world (Python) | The world decides what the multiworld contains |
| Item names/ids | AP world, published to the mod | The item stream only carries names |
| Game `buffId`/effect kind/duration/severity | **Mod data file** | Game ids are version-coupled; the world must not know them |
| Enabled/disabled, per-user overrides | Mod config | Local choice; never seed-critical |

### 6.2 Proposed `traps.json`

```json
{
  "version": 1,
  "traps": [
    {
      "id": "mp_drought",
      "display": "MP Drought",
      "severity": 1,
      "message": "Trap: MP recovery is reduced for 3 rooms.",
      "effects": [{ "kind": "san_debuff", "buffId": 8002, "rooms": 3 }]
    },
    {
      "id": "glass_frame",
      "display": "Glass Frame",
      "severity": 3,
      "message": "Trap: you take more damage for 2 rooms.",
      "effects": [{ "kind": "san_debuff", "buffId": 8027, "rooms": 2 }]
    },
    {
      "id": "toll",
      "display": "Toll",
      "severity": 1,
      "message": "Trap: you lose 25% of your coins.",
      "effects": [{ "kind": "coin_loss", "percent": 25 }]
    }
  ]
}
```

Validation at load:

- `id` unique, ASCII slug; `display` present.
- `severity` 1–3; `rooms` 1–5; at least one effect.
- `kind` known (`san_debuff`, `coin_loss`, `time_loss`, `san_loss`, `mp_loss`, `message`, …).
- `buffId` exists in `Xlsx.BreedDungeonSanBuffLevelConf`; warn if it is not in the configured
  `debuffPool`.
- Unknown keys/effects: log and ignore, never crash.

The file can be embedded as the default and overridden by
`BepInEx/config/BbEeArchipelagoMod/traps.json` (same schema). The override should merge by id,
not replace the whole table, unless `"replace": true`.

### 6.3 AP item mapping

Recommended:

- One item per trap id, e.g. `Trap: MP Drought`.
- At login the world publishes `slot_data.trap_items = { "Trap: MP Drought": "mp_drought" }`
  (or a list of `{ item, id }`). The mod maps by the exact item name.
- Fallback for a world without the map: slugify the item name (`Trap: MP Drought` →
  `mp_drought`) and look it up; log a miss.
- Unknown trap item: log + optional `WindowUtil.QueueMessages("Unknown trap ignored", 2)`;
  skip. Never apply a guessed buff id.
- `slot_data.trap_enabled` (or the existing V1 "traps enabled" flag) can disable the whole
  layer; a local config override is for debugging.

Do **not** send `buffId` values from the world. A game patch can renumber or rebalance the
table; the mod is the only component that can validate ids against the installed build.

## 7. Runtime POC

### 7.1 Setup

A throwaway `BbEeTrapPoc` plugin (outside the repo, removed afterwards) installs a JS probe in
every `Puerts.JsEnv` after the game boots. Hotkeys: **F9** catalog, **F10** inject next
candidate for 2 rooms, **F11** state, **F7** remove current. The test session used **F12** for
removal; the archived script was changed to F7 afterwards because F12 collides with a key
binding used during testing. Log: `BepInEx/config/BbEeTrapPoc/poc.log`.

The probe:

- dumps `Xlsx.BreedDungeonSanBuffLevelConf.All`, `BreedDungeonSanBuffPoolConf.All`,
  `BreedDungeonConf.All` and `Misc.breedDungeonMisc` keys;
- injects `BuffRound` entries into `ModelBreedDungeon.buffInfo.sanDebuffsRound` (and the run
  copy when distinct);
- calls `BattleBreed.applySanBuffs()` + `WidgetBreedStatus.RefreshSanBuffsAndRoomBuff()` for
  immediate feedback;
- logs `PlayerSelf.TriggerMgr.FindTriggersBySource(San)` and the run/resource state at every
  `breedStageInit`;
- decrements the POC trap on room finishes and removes it at 0.

### 7.2 Results (2026-11-23)

| Check | Result |
|---|---|
| Catalog load | 177 level-1 buffs, 177 unique; pools 1 (15), 2 (72), 11 (18), 12 (76); 14 dungeon rows; 6 pool-conf rows |
| `sanBuffEffectConf` | `{"effectSanMax":300}` (`effectSanMin` not serialized; San observed 0) |
| Run context | Noel Vermillion (`100301`), dungeon `1002`, Master (`mode=2`), room type `1` |
| Inject `8016` (ShopPriceUp, trigger `80161`) for 2 rooms | accepted; `modelBuffs`/`runBuffs` contained the entry; no exception |
| Next room | game's own `applySanBuffs()` produced `San` trigger `{id:80161, blessId:8016, source:8, inactive:false, lvl:1}` |
| Persistence | trap still present at the next stage init; the `BreedUI.WidgetBreedStatus` widget existed (`hudRefresh=true` in the POC state) |
| Expiry | `TRAP_EXPIRED buffId=8016 removed=true room=1:2:1` after two rooms; the remaining duplicate was a POC bug (see below) |
| Inject `8017` (HpRecoveryDisable, trigger `80171`) | accepted; no exception |
| Manual removal | `TRAP_REMOVE buffId=8017 model=true run=true`; the `8016` trigger remained; no crash |
| Lobby/prep | not exercised (the run started directly); the gate is code-level |

Localization note: the two off-pool candidates `8016` and `8017` returned the raw keys
`TriggerName_80161`/`TriggerDesc_80161` and `TriggerName_80171`/`TriggerDesc_80171` instead of
readable text. The 15 pool-1 entries all resolve to real names/descriptions in the catalog
(`MP Recovery ↓`, `More Damage Taken`, …), which is another reason to start the trap list from
the game's own debuff pool.

The first POC run also produced these game-log lines:

```
[Warning: Unity] [Localization] Missing localization: TriggerName_80161
[Warning: Unity] [Localization] Missing localization: TriggerDesc_80161
[Error: Unity] [Xlsx] 表格BreedDungeonSanBuffLevelConf中没有找到对应数据，主键：(buffId, level) 8016, 2
```

The HUD fallback displayed the debuff as `Trigger_8016`. The first line is the off-pool display
gap; the Xlsx error is the duplicate-entry bug below (two `8016` entries make the HUD/source
look up level 2, which does not exist). A correct trap uses a pool-1 id with a localized
`TriggerName_`/`TriggerDesc_` and a single level-1 entry.

### 7.3 POC bug found: the two `buffInfo` containers can be the same object

The POC wrote the entry to both `ModelBreedDungeon.Instance.buffInfo.sanDebuffsRound` and
`BattleBreedRun.SilentInstance.dungeon.buffInfo.sanDebuffsRound` unconditionally. In the test
run both paths hit the **same array**, so the entry was inserted twice. The first removal
removed one copy; the next room still had the duplicate and the trigger stayed alive. The
fixed POC compares the `buffInfo`/array identity and mirrors only when distinct, and removes
all owned entries by trap id. The production implementation must do the same.

This is not just cosmetic: `DungeonUtils.GetSanBuffConfByType` derives the effect level with
`Counter(buffId)` over `sanBuffsRound + sanDebuffsRound`, so a duplicate `ShopPriceUp` or
`HpRecoveryDisable` entry would silently increase the effect.

### 7.4 What was not verified

- The 15 pool-1 debuffs individually in-game (the POC used off-pool 8016/8017 in the first run
  and pool-1 8027 in the final run; the same `BuffRound` path applies all of them).
- User-visible HUD text for the other pool-1 debuffs (8027 was confirmed; the catalog resolves
  all 15 names/descriptions and the HUD source is `sanDebuffsRound`).
- Direct coin/time/San/MP traps.
- Visual traps 8013/8014, `Heavy Body` 8026, control/stun 8502.
- Boss/final-reward rooms and the `run.dungeon.finished` boundary.
- Alt-F4 restore, multiple AP slots, adoption and the real AP item stream.
- Team/Co-op modes (the run gate excludes them in V1).

### 7.5 Second retest (display check) and the real duplicate root cause

The first retest used off-pool `8016`; the HUD showed `Trigger_8016` and the log contained
`Missing localization: TriggerName_80161` plus the Xlsx level-2 error. A second POC build
injected pool-1 `8027` and resolved the display:

```
hud: buffId=8027 triggerId=80271
     name="More Damage Taken"
     desc="Damage taken is increased by <color=#3AFDFFFF>30%</color>."
```

So the `Trigger_8016` symptom is fixed by using a pool-1 id (and validating the localized
name/description before injecting). The Xlsx error was **not** fixed by the first identity
check: the second retest still produced two `8027` rows and
`[Xlsx] BreedDungeonSanBuffLevelConf ... (buffId, level) 8027, 2`. The two `buffInfo` objects
were different, but their `sanDebuffsRound` arrays were the same. An object-level check is
insufficient; the implementation must compare/dedupe at the list level (see §2.3).

The second retest also confirmed the HUD timing: the trap was only confirmed after the room
finished, because the first `RefreshSanBuffsAndRoomBuff()` initializes the list in the
collapsed state and the room-finish refresh is the second call (§2.3).

The corrected POC now:

- queues the selected trap, shows `Trap queued: <name> (applies at the next room)`, and applies
  it at the **room-finish boundary** inside `UpdateBuffInfo`, so the room-clear HUD/delta
  confirmation shows it and the next room's `applySanBuffs()` activates it;
- treats the model list as authoritative and dedupes by `buffId` (extends an existing entry
  instead of adding a second row);
- removes by `buffId` (and restores the original duration when it extended a game-owned row);
- skips candidates without a level-1 row or localized name/description;
- cleans the legacy `8016`/`8017` rows left by the first POC (POC-only; production never does).

The corrected build was deployed for the **final retest** (2026-11-23, fresh Noel Master run
`100301`/`1002`):

| Step | Observed |
|---|---|
| F10 | `TRAP_QUEUED buffId=8027` + `More Damage Taken` toast |
| Room clear | `TRAP_APPLIED_AT_ROOM_END buffId=8027 rounds=2 currentRound=2` |
| Next room | exactly **one** `8027` row in model/run; San trigger `{id:80271, blessId:8027, source:8, lvl:1}` |
| Expiry | `TRAP_EXPIRED buffId=8027 created=true removed=true`; model/run lists empty |
| Errors | **0** `BreedDungeonSanBuffLevelConf` errors, **0** `TriggerName_80271`/`TriggerDesc_80271` missing-localization warnings |

The HUD confirmation is on the **room-clear screen** (that is when `RefreshSanBuffsAndRoomBuff`
renders the named list), and the effect is active in the next room. This is the intended
lifecycle, not a delay: the trap is applied at the boundary where the game confirms it.
The only localization warnings in that session were unrelated (`Refreshes Remaining` from the
normal shop UI), not the trap.

## 8. Evidence index

### JS (game dump)

| Symbol | File |
|---|---|
| `BattleBreed.breedStageInit`, `applySanBuffs` | `gameplay/battle/battlebreed.js` |
| `BattleBreedRun.dungeon`, `enterData.dungeon.buffInfo = c.res.buffInfo`, `CreateBattle`, `EnterPhaseStage` | `gameplay/battlebreedrun/battlebreedrun.js` |
| `BattleBreedRunBase.getResourceNum`, `extraCountDown` | `gameplay/battlebreedrun/battlebreedrunbase.js` |
| `BattleFesActorBuffUtils.GetSanBuffs`, `ApplyOneSanBuff`, `ApplyOneEnvTrigger`, `ClearSanBuffs` | `gameplay/battle/battlefesactorbuffutils.js` |
| `BattleSanBuffUtils.DeltaSanBuffs`, `GetSanBuffRoundMax` | `gameplay/battle/battlesanbuffutils.js` |
| `DungeonUtils.AddNewSanBuffDirect`, `RandomRemoveSanBuff`, `GetSanBuffConfByType`, `UpdateSanBuffRound`, `GetAddRateBySanValue` | `server/module/dungeon.js` |
| `ModelBreedDungeon.buffInfo`, `UpdateBuffInfo`, `BreedDungeonRoomFinish`, `clear` | `server/model/breeddungeon.js` |
| `ServerModel.createModelMap` (saved model) | `server/model/modelmanager.js` |
| `WidgetBattleBreedStatus.RefreshSanBuffsAndRoomBuff` | `widget/widgetbattlebreedstatus.js` |
| `BattleUISanBuffList.RefreshSanBuffsAndRoomBuff` / debuff list | `window/battle/battleuisanbufflist.js`, `battleuisanbufflisttouch.js` |
| `PlayerTriggerUtil.GetTriggerDesc` / `getBuffName` / `getBuffDesc` | `gameplay/playertrigger/playertriggerutil.js` |
| `AddBuff("slow_all_buff", …)`, `spShopLockInput` | `gameplay/battle/…`, `gameplay/…` (grep `AddBuff`) |
| `BreedDungeonSanBuffPoolConf`, `BreedDungeonSanBuffLevelConf`, `BuffRound`, `STBreedDungeon.BuffInfo`, `BreedDungeonConf.debuffPool` | `gen/pbdef.js`, `gen/xlsx.js` |
| `EBreedDungeonSanBuffEffectType`, `EBreedDungeonResType`, `PlayerTriggerNodeSource` | `gen/pbdef.js` / `Assembly-CSharp.dll` |

### C# metadata (`dlls/`, Il2CppInterop dummies)

| Type | Members used |
|---|---|
| `GamePlay.BuffMgr` | `AddBuff`, `AddBuffQueued`, `Find`, `BuffExist`, `Remove`, `RemoveAll`, `RemoveAllQuiet`, `ChangeBuffStack`, `RemoveByTagMask`, `RemoveBySource`, `RemoveByCasterTag` |
| `GamePlay.Buff` | `Duration`, `TimeRemain`, `Strength`, `Stack`, `MaxStack`, `CoexistLayerCount`, `TagMask`, `Source`, `Caster`, `Terminate` |
| `GamePlay.BuffConfig` | `Idx`, `Name`, `AddReplaceType`, `TimeReplaceType`, `CoexistStrCalcType`, `CoexistTimeType`, `MaxStack`, `AllowAddToInvincipal`, `LogicArray`, `Tags`, `TagMask`, `DisplayConf` |
| `GamePlay.BuffStartParam` | `Idx`, `Duration`, `StrengthInit`, `Stack`, `Caster`, `Ssss`, `ParamSet` |
| `GamePlay.PlayerTriggerMgr` | `AddTriggerNode`, `TriggerNodeStartOnInstantAdded`, `FindTriggersBySource`, `RemoveTriggerNodeByIdx`, `RemoveTriggerNodeByTag`, `NewTriggerNode` |
| `GamePlay.PlayerTriggerNode` | `Id`, `Lvl`, `Source`, `BlessID`, `Icon`, `Tag`, `Inactive`, `CDRemain`, `ParamSet`, `Conf` |
| `GamePlay.ActorAttrMgr` | `SetHP`, `ChangeHPBy`, `SetMP`, `ChangeMPBy`, `SetSan`, `ChangeSanBy`, `SetShield`, `ChangeShieldBy`, `SetRebornUseCount`, `SetHealthFlaskUseCount`, `GetResistance`, `SetResistance` |
| `GamePlay.ActorBase` | `Attr`, `BuffMgr`, `TriggerMgr` |
| `Puerts.JsEnv` | `jsEnvs`, `Eval` / `Eval<T>` |

### POC

| Artifact | Content |
|---|---|
| `BbEeTrapPoc` (throwaway, outside repo) | C# plugin + `trap_poc.js`; hotkeys F9/F10/F11/F7 |
| `BepInEx/config/BbEeTrapPoc/poc.log` | catalog, `STAGE_INIT`, `TRAP_INJECT`, `TRAP_EXPIRED`, `TRAP_REMOVE` |
| Catalog summary | 177 buffs; 15 pool-1 debuffs; `sanBuffEffectConf.effectSanMax=300` |

## 9. Implementation checklist

1. Add a `trap` item contract to the AP world: one item per trap, stable names; publish
   `slot_data.trap_items` (item name → trap id) and the existing `traps_enabled` flag.
2. Add `traps.json` to the mod (embedded default + config override) with the 15 pool-1
   debuffs, severity, rooms and messages; validate against
   `Xlsx.BreedDungeonSanBuffLevelConf` and require a level-1 row plus a localized
   `TriggerName_`/`TriggerDesc_` before injecting (otherwise the HUD shows `Trigger_<id>` and
   the log spams localization warnings).
3. Extend the #17 ledger with `pendingTraps`, `activeTraps` (`trapId`, `buffId`, `expiresAt`,
   `severity`) and a monotonic `roomCounter`. Do **not** apply historical traps on replay or
   adoption.
4. Install a wrapper on `ModelBreedDungeon.prototype.UpdateBuffInfo` (post-original, inside the
   sync/async room-finish path): expire old traps, then add at most one pending buff trap to
   `sanDebuffsRound` before `BuildFinishRes` builds the room-clear response.
5. Install a `BattleBreed.prototype.breedStageInit` postfix for pending direct stat/resource
   effects (the next room's player exists there) and a `Trap: <name>` toast; call
   `WidgetBattleBreedStatus.RefreshSanBuffsAndRoomBuff()` twice only when a direct effect needs
   the HUD (the first call initializes the list collapsed).
6. Use the list-safe add/remove helper: mutate the model `sanDebuffsRound` as the authoritative
   list, dedupe by `buffId`, assign the model list to the run copy when the objects differ, and
   remove all AP-owned rows by `buffId` (the game can replace `buffInfo` between rooms). Never
   push the same `buffId` twice.
7. Enforce the gate: `BattleClassName == "BattleBreed"`, `run` exists,
   `run.dungeon.finished == false`, and a room stage. Queue otherwise.
8. Enforce the safety budget: severity ≤ 4, active ≤ 2, one new trap per room, duplicates
   extend duration, clamps on direct resources, no HP-zero/instant-kill/input-lock traps.
9. Save the ledger in `bbee_ap` in the same turn as the game mutation and call
   `TsDataSaveManager.Instance.ManualSave()` at the batch boundary.
10. On run end, clear active traps and the room counter; keep pending traps for the next run.
11. Test with the pool-1 debuffs (not 8016/8017), the `finished` boundary, alt-F4 restore,
    double trap items, adoption, and a real AP stream (#22).
