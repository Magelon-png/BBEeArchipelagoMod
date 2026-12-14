# Discovery 43 — Reborn Life: grant seam, lifetime, cap and copies

> Issue: [#160](https://github.com/Magelon-png/BBEeArchipelagoMod/issues/160) —
> "Reborn Life grant seam, lifetime, cap, copies". Consumed by
> [#162](https://github.com/Magelon-png/BBEeArchipelagoMod/issues/162).
>
> **Status:** code-read against the extracted JS dump of game `1.1.2.147452.0`; one
> `ActorAttrMgr` metadata read from `dlls/Assembly-CSharp.dll` (`ilspycmd`, Docker). The
> only runtime evidence is the existing owner probe (§5, §6).
>
> **Scope:** discovery only — how a new **Reborn Life** item would add one extra reborn per
> Mind Training session, where the write belongs, how long the value lives, what the game caps
> and how the ledger owns the copies. **No production change; no save mutation.** No item,
> ledger field, JS module, catalog row or world rule is added here.
>
> Issue #160 asked for `40-reborn-life.md`; the number moved because 40-42 were assigned to
> later discoveries. This is the canonical document.
>
> Evidence tags used in this document: **(a)** proven in the JS/C# code (file + method +
> excerpt), **(b)** confirmed by an existing owner in-game probe (cited doc section), **(c)**
> unknown without a runtime probe.

## 0. Answers at a glance

| # | Question | Answer |
|---|---|---|
| 1 | Earliest safe grant seam | `BattleBreed.prototype.breedSelfPlayerLoad`, wrapped **before** the original: set `EAttrType.ExtraRebornMax` on `BattleBreedRun.Instance.enterData.dungeon.actorInfo.fesActor` so the room player is created with it by `SyncAttr()`. It is defined on the individual class only, runs in every room **and** on a restored run, and survives the fesActor round-trip. `BreedDungeonEnter` is earlier but is shared with Team Breed and is not used by a restore; `breedStageInit` is later than the player creation; a watcher tick is last. |
| 2 | Per-run lifetime | `ExtraRebornCount` **resets at every run start**: `ModelBreedDungeon.BreedDungeonEnter` calls `clear()` (fresh `STBreedDungeon`) and generates a new `STFesActor` whose `ExtraRebornMax` active attr is `0`. It **survives room transitions, player recreation and save+reload** because the value is uploaded with the room request, stored in the server dungeon `FesActor.activeAttrs`, returned in the next response and re-applied to the new player. |
| 3 | Stacking and cap | **Additive**: the native reborn blessing is `EAttrType.RebornMax` (a base attr), the AP grant is `EAttrType.ExtraRebornMax` (an active attr); both are merged into the same `ActorAttrBaseSet` and both feed `RebornRemain`. Multiple AP copies stack as one count. The only JS-visible game-side clamp is **999** (`GetActorMaxAttrValue(ExtraRebornMax)`), applied silently by the server at the next room boundary. The design cap belongs to the mod (recommended 3). |
| 4 | HUD | There is **no JS refresh call** for reborn, and none is needed: the reborn panel is C# (`BattleUIPlayerStatusV2.PanelReborn` / `TextRebornCount` / `m_lastRebornCount` / `RefreshReborn`), and its refresh is widget-internal (native `Update`). Writing the attr *before* player creation means the first `ShowPlayerStatus` already sees it. The stale `RebornMax` is acceptable **if** the widget displays the remaining count (inference — needs a visual probe). |
| 5 | DeathLink ordering | **Owner-confirmed** (2026-11-28): `F5` set `extra=0->1 remain=0->1`; the first death revived and **sent nothing**, the next death sent. An AP reborn is the same counter, so it delays a DeathLink identically. An *incoming* DeathLink is not affected: it kills through `MannulBattleLose`/`Quit(LoseQuit)`, never HP, so it consumes no reborn. |
| 6 | Scoping | `breedSelfPlayerLoad`/`breedStageInit` exist only on `BattleBreed`; `BattleTeamBreed` and `BattleCoopBreed` extend `BattleBreedBase` and do **not** inherit them. Combined with `BattleJsClass == "GamePlay/Battle/BattleBreed"` / `BattleClassName == "BattleBreed"` and the `BattleBreedRun.SilentInstance` gate, Co-op, Team, Explore, Challenge, Tryout, CJBoss, Boss Rush, PvP and the lobby are excluded. |
| 7 | Ledger and adoption | A **permanent received-copy counter** (never consumed), additive to schema 1: `rebornLives`, clamped to the family cap. It is a *desired-state* family: `index: 0` replay cannot re-add (the cursor is past it), adoption rebuilds it from the stream prefix (like zone access / mind copies), and an offline start reads it from the save. A copy received mid-run applies at the next `breedSelfPlayerLoad` (next room), not retroactively; it is never lost. |
| 8 | Pool size / weight | **3 copies**, `useful`, fixed (`poolRole: mandatory`, `maxCopies: 3`, no weight). At N=17 it takes 3 of the 112 trap/filler slots (4.0.0 normal budget `T+F = 14N-126+E`). Rationale: the fresh-run base reborn is **0** (owner probe), so 3 copies means 3 revives per session — strong but finite; each extra life dilutes DeathLink, so a larger pool would make the link a non-event. |
| 9 | Player-facing name | **Reborn Life** as the AP item name (owner's proposal in #160). The game's English UI label for the resource is **not verified**: the localization tables are data assets, not part of the JS dump. Internally the game calls it `RebornMax` / `ExtraRebornMax` / `RebornRemain`. Add it to `LEXICON.md` only after checking the English UI. |

## 1. The attribute model (what the game already has)

Three different things share the "reborn" name; confusing them is the main risk in this
feature.

| Concept | Where it lives | Evidence |
|---|---|---|
| `RebornMax` | native getter, **base** attr `EAttrType.RebornMax` (`113`) | **(a)** `gen/pbdef.js` enum; `ilspycmd` shows `get_RebornMax` as an `il2cpp_runtime_invoke` method |
| `ExtraRebornCount` | **plain int field** on `ActorAttrMgr` (`ExtraRebornCount`), persisted as the **active** attr `EAttrType.ExtraRebornMax` (`121`) | **(a)** `ilspycmd`: `NativeFieldInfoPtr_ExtraRebornCount` + `get/set` at a fixed offset; `gameplay/battlebreedrun/battlebreedrunutil.js` uploads it as type `121` |
| `RebornUseCount` / `RebornRemain` | native getters over the consumed/remaining count | **(a)** `ilspycmd`; **(b)** `god-mode.md` §12: `remain` moved, `max` did not |

The game itself round-trips the extra count through the *fesActor*, not through a save field
of its own:

```js
// gameplay/battlebreedrun/battlebreedrunutil.js — GetUploadActiveAttr (verbatim fragment)
(t=new pbdef_1.STAttr).type=csharp_1.EAttrType.RebornUsed,t.value=e.Attr.RebornUseCount,a.push(t),
(t=new pbdef_1.STAttr).type=csharp_1.EAttrType.ExtraRebornMax,t.value=e.Attr.ExtraRebornCount,a.push(t),
```

That mapping is the whole mechanism: `ExtraRebornMax` **is** the persisted form of
`ExtraRebornCount`. It is also why the write in §2 must target the fesActor.

`ExtraRebornMax` is a first-class active attribute on the server side:

```js
// server/module/actor.js — ACTIVE_ATTR_TYPE
Array(..., P.EAttrType.SkillKillCount8359, P.EAttrType.FinishRoomAddDamR, P.EAttrType.ExtraRebornMax)
```

and every generated fesActor gets one, defaulted to `0`:

```js
// server/module/actor.js — FesActorUtils.Generate
s.baseAttrs.push(...MergeAttr(...a.attr));
for (l of n.ACTIVE_ATTR_TYPE) s.activeAttrs.push(P.STAttr.create({ type: l, value: GetActorAttrDefaultValue(s, l) }));
// GetActorMinAttrValue: case San / case Hp: … ; default: return 0   → ExtraRebornMax = 0
```

**Proven:** the attribute exists, is per-player, is uploaded and restored by the game, and a
fresh fesActor starts at 0. **Not provable from the dummies:** that `ActorAttrMgr.InitAttr` /
`CreatePlayerSelf` maps attr `121` into the `ExtraRebornCount` field (native body). That single
link is the only assumption in this document; §13 gives the probe.

## 2. The grant seam

### 2.1 The per-room call order

`BattleBreed.BattleInit` is what C# calls through `JsBattleInit` for every individual Breed
battle (i.e. every room, including the virtual stages, because `CreateBattle` defaults
`BattleJsClass` to `BattleBreed`):

```js
// gameplay/battle/battlebreed.js — BattleInit
this.refreshHeatStatus(), this.commonInit(), this.createUI(),
this.RestRoom = new BattleBreedRestRoom(this), this.commonStageLoad(),
this.breedSelfPlayerLoad(),      // ← player is created here
this.breedStagePreInit(), this.commonStageInit(),
this.breedStageInit(),           // ← stage buffs / HUD stage init
this.ManualRefreshPlotFragNumber(), this.BindNetworkHandlers()
```

`breedSelfPlayerLoad` builds the player from the run's fesActor:

```js
// gameplay/battle/battlebreed.js — breedSelfPlayerLoad
var e = BattleBreedRun.Instance, t = e.SyncAttr(),   // fesActor → ActorAttrBaseSet
    a = this.CreatePlayerSelf(this.Battle.BattleContextBase.HeroID, …, "stand", t)
```

```js
// gameplay/battle/battlebreedrun/battlebreedrun.js — SyncAttr
SyncAttr() {
  var e = this.enterData?.dungeon?.actorInfo.fesActor;
  return (e = e && BattleUtils.FesActorMergeBaseActiveAttrs(e))
    ? (this.AttrSetWrapper.Apply(null, e), this.AttrSetWrapper.Shared) : null;
}
```

`BattleJs.CreatePlayerSelf(hero, pos, action, attrBaseSet)` forwards the set to
`BattleBase.CreatePlayerSelf(int heroID, Fp2 bornPos, string bornAction, string skinName,
ActorAttrBaseSet attrBaseSet, …)` (metadata), so `activeAttrs` — including
`ExtraRebornMax` — reach the `ActorAttrMgr` at construction.

### 2.2 Why the prefix of `breedSelfPlayerLoad`

| Seam | Player exists? | Individual only? | Restored run? | Verdict |
|---|---|---|---|---|
| `ModelBreedDungeon.prototype.BreedDungeonEnter` | server fesActor only | **no** — `BattleTeamBreedRun` posts the same `ApiBreedDungeonEnter` | **no** — a restore goes through `ApiBreedDungeonLoad` | rejected alone |
| `breedSelfPlayerLoad` **prefix** (fesActor) | not yet, but it is the input of the creation | **yes** — method exists only on `BattleBreed` | yes | **recommended** |
| `breedSelfPlayerLoad` postfix (`SetExtraRebornCount`) | yes | yes | yes | fallback / self-heal |
| `breedStageInit` postfix | yes | yes | yes | later than needed; use for verification only |
| watcher tick after the run exists | yes, but after the room may already be live | n/a | n/a | last resort |

The prefix is also the only seam that makes the HUD correct **on the first frame**: the player
is created with the value instead of being corrected after `ShowPlayerStatus`.

### 2.3 Restored runs

A restore does **not** call `BreedDungeonEnter`; it installs the loaded dungeon and re-enters
the stage:

```js
// gameplay/battlebreedrun/battlebreedrun.js — NotifyServerForRestore
static async NotifyServerForRestore(e) {
  var t = BattleBreedRun.CreateInstance(), … (t.enterData.dungeon = e) …
  e = await this.GameGlobal.Request(ClientApiBreedDungeonLoad.ApiBreedDungeonLoad).PostAsync(null);
  return !e.err && (e.res.fesActor && (t.enterData.dungeon.actorInfo.fesActor = e.res.fesActor), …);
}
// RestoreFromStage → EnterPhaseStage → CreateBattle → BattleInit → breedSelfPlayerLoad
```

So the recommended seam runs on a restored run as well, and it re-asserts the desired count
instead of stacking a second one.

## 3. Lifetime: reset, transitions, reload, recreation

### 3.1 Reset at every run start — proven

```js
// server/model/breeddungeon.js — BreedDungeonEnter
this.clear(),                                  // this.data = STBreedDungeon.create()
this.baseInfo.id = t.breedDungeonId, …
i = this.initializeActorInfo(t.actorId, t.factorActorUid, e.attrDelta);
// initializeActorInfo → initializeFesActor → FesActorUtils.Generate(uid, baseActor)
```

`Generate` builds a brand-new `STFesActor` from `BaseActorAttrConf` (not from the previous
run's fesActor), so `ExtraRebornMax` is `0` and `RebornUsed` is `0` at the start of every run.
The run-end player object is destroyed with the battle anyway. **A new run never inherits the
previous run's extra reborns.**

### 3.2 Room transitions and player recreation — proven round-trip

Every room boundary uploads the live player's attributes and the server writes them into its
own `FesActor`:

```js
// gameplay/battlebreedrun/battlebreedrunutil.js — RequestEnterNextRoom
var e = { activeAttrs: B.GetUploadActiveAttr(n.Battle.PlayerSelf), selectRoomIndex: e };
… r.dungeon.actorInfo.fesActor = r.dungeon.actorInfo.fesActor = a.res.fesActor,   // (sic)
   BattleUtils.PlayerRefreshAttrFromFesActor(n.Battle.PlayerSelf, a.res.fesActor)
```

```js
// gameplay/battlebreedrun/battlebreedrun.js — FinishRoom response
g.enterData.dungeon.actorInfo.fesActor = c.res.fesActor,
BattleUtils.PlayerRefreshAttrFromFesActor(t.Battle.PlayerSelf, c.res.fesActor),
g.finishRoomAttrDelta = c.res.attrDelta
```

```js
// server/model/breeddungeon.js — FinishRoom / BreedDungeonEnterRoom
Actor_1.FesActorUtils.FillActiveAttrsWithReq(this.FesActor, ...t.activeAttrs)
```

So the extra survives the next room's `breedSelfPlayerLoad`, **provided the count is set, not
added**: `RebornUseCount` is uploaded separately as `RebornUsed`, so `remain = RebornMax +
ExtraRebornCount − RebornUseCount`-style behaviour keeps the consumed count across rooms.
Adding +1 per room would therefore refund every used reborn — a design rule, not an
implementation detail.

### 3.3 Save + reload — proven

`ModelBreedDungeon` is a `Core/DataSave` model (`class ModelBreedDungeon extends DataSave_`),
whose `data` is the `STBreedDungeon` protobuf serialized into the save:

```js
// core/datasave.js — DataSaveWrapper.SerializeToBytes
var t = (0, ProtobufTools_1.PBEncodeNotSafe)(this.originData); … this.dataBytes = t;
```

The restore response returns the persisted fesActor verbatim:

```js
// server/model/breeddungeon.js — Load
Load(e) { return this.initialized ? (…, e.fesActor = Util_1.U.DeepCopy(this.FesActor), …) : … }
```

So an extra reborn that was uploaded at least once is still there after a restart, minus the
already consumed ones. A grant that happens **after** the last upload (i.e. inside a room, no
boundary yet) is not persisted; the seam re-asserts it at the next room, so the only loss is a
crash inside one room.

### 3.4 What `breedStageInit` does **not** do

`breedStageInit` applies san/mode/contract buffs, resets the timer and calls
`BreedUI.OnStageInit()`; it does not create the player (`breedSelfPlayerLoad` already did). A
"player recreation at `breedStageInit`" does not exist in this build: all recreations go
through `CreatePlayerSelf` with a fesActor-derived attr set (`breedSelfPlayerLoad`,
`PlayerRefreshAttrFromFesActor`, `ChangePlayerSelf`).

## 4. Stacking, cap and above-cap behaviour

| Case | Behaviour | Evidence |
|---|---|---|
| Native reborn blessing | `RebornMax` (base attr) — a different type from `ExtraRebornMax`, so both are summed into the `ActorAttrBaseSet` and both feed the remaining count | **(a)** `FesActorMergeBaseActiveAttrs` merges `baseAttrs` then `activeAttrs` by type; the probe showed `max=0`, `remain=1` with one extra |
| A bless pick mid-run | `setFesActorStatus` rewrites only a whitelist (`MaxHp`, `AtkBase`, `HealthFlaskCount`, `MaxMpAdd2`, `HpRateEq`, `MaxMpAdd3`, `RebornMax`) into **baseAttrs**, so it does not clobber the AP `ExtraRebornMax` active attr | **(a)** `server/model/breeddungeon.js` `setFesActorStatus` |
| N AP copies | one count, `ExtraRebornMax = N`; no per-copy objects | **(a)** the attr is a single int |
| Room transition | uploaded (`GetUploadActiveAttr`) → server `FillActiveAttrsWithReq` → returned → re-applied | **(a)** §3.2 |
| Game-side hard cap | **999**, `case P.EAttrType.ExtraRebornMax: return 999;` in the server `GetActorMaxAttrValue`; the fill clamps `a.value = Math.min(a.value, GetActorMaxAttrValue(t, a.type))` | **(a)** `server/module/actor.js` |
| Above the cap | silent clamp to 999 at the next room boundary; no error, no toast, the player simply loses the excess | **(a)** the clamp has no error path; **(c)** the visible behaviour is unprobed (a 1000-value grant is not worth an in-game test) |
| Mod-side cap | the ledger clamps the copy count (recommended 3); the 4th+ copy is a no-op, like the 11th Progressive Mind Upgrade | precedent **(a)** `Items/ApItemLedger.cs` `MindUpgradeCopies >= MindUpgradeCap → return false` |
| Contract that forbids reborns | the game itself shows `Contract_ForbidReborn` when `0 < RebornRemain`; an AP reborn is then wasted/forbidden exactly like a native one | **(a)** `gameplay/battle/battlebreed.js` (`ContractUtil.CheckHaveForbidHealthFlask(...) && 0 < this.Battle.PlayerSelf.Attr.RebornRemain`) |

The 999 clamp is not the balance cap — it is far above anything a pool should place. The
effective cap is the mod's own ledger cap.

## 5. HUD

The reborn display is C#, not JS:

| Member (`GamePlay.BattleUIPlayerStatusV2`) | Note |
|---|---|
| `enum RebornShowMode`, `m_ShowReborn` | Challenge / Tryout / FinalBoss / PvP set `Hide` (`window/battle/battleuichallengemode.js`, `battleuitryoutmode.js`, `battleuifinalbossmode.js`, `battlerandomstagepvp.js`); individual Breed keeps the default |
| `PanelReborn`, `TextRebornCount`, `RebornShowXBeforeText`, `RebornPlPrompt` | the bound widgets |
| `m_lastRebornCount`, `RefreshReborn()` (protected virtual), `Update()` | the widget refreshes itself when the number changes |

Consequences:

- There is **no JS HUD refresh entry point** for reborn. A grep for `Reborn` across
  `window/` returns only the buy-effect trigger (`battleui.js` `RebornMax` → `FXRebornFlyDest`),
  the four `ShowReborn = Hide` switches, and the co-op-only `RebornText` hint in
  `battleuidualoneplayerstatus.js`. Nothing must be called from the module;
  `UIMain.ShowPlayerStatus(self)` is already part of the creation.
- Because the recommended seam sets the value **before** `CreatePlayerSelf`, the first
  `ShowPlayerStatus` renders the final count. This is the strongest argument for the prefix
  over a postfix `SetExtraRebornCount`.
- The stale `RebornMax` from `god-mode.md` §12 is acceptable **only if** the widget shows
  `RebornRemain`; the field name `m_lastRebornCount` + a per-frame refresh is consistent with
  that, but the body is native. See the probe in §13.

## 6. DeathLink ordering

**(b)** Owner in-game pass, 2026-11-28 (`STATUS.md` §"DeathLink", `god-mode.md` §12):
`F5` → `extra=0->1 max=0->0 remain=0->1 used=0->0`; "the reborn death did not send (the next
death did)".

The AP grant uses the same counter, so:

| Event | Result |
|---|---|
| Natural HP-zero with an AP reborn left | C# `PlayerObj.OnHPZero` consumes it, `NotifyPlayerDie` is not reached → `js/bbee_deathlink.js` emits nothing |
| Natural HP-zero with no reborn left | `NotifyPlayerDie(dead == Battle.PlayerSelf)` → one outgoing link |
| Incoming DeathLink | `MannulBattleLose` (fight) / `Quit(LoseQuit)` (non-fight); neither touches HP, so **no reborn is consumed** and the link cannot be absorbed |

`js/bbee_deathlink.js` reads `self.Attr.IsHPZero` only as a gate, never `RebornRemain`, so no
module change is implied by this item.

## 7. Scoping

| Check | Evidence |
|---|---|
| `breedSelfPlayerLoad` / `breedStageInit` are defined on `BattleBreed` only | **(a)** `class BattleBreed extends BattleBreedBase_`; `grep -c breedSelfPlayerLoad battlebreedbase.js` = 0; `BattleTeamBreed`/`BattleCoopBreed` extend `BattleBreedBase` and have 0 occurrences |
| Battle class gate | **(a)** `BattleContextBase.BattleJsClass == "GamePlay/Battle/BattleBreed"`; JS `BattleClassName == "BattleBreed"` |
| Run scope | **(a)** `BattleBreedRun.SilentInstance` (individual-only; the base singleton is shared with Team/Co-op) |
| Explore / Tutorial / Challenge / Tryout / CJBoss / Boss Rush / PvP | **(a)** own `BattleJsClass` and own base classes; the reborn UI is hidden or `RebornMax` forced to 0 in Challenge / Tryout / CJBoss (discovery 12 §1.2) |
| Lobby / prep / results | **(a)** no `BattleBreed` battle, no `BattleBreedRun.SilentInstance` |

Patching `BattleBreed.prototype` is therefore structurally individual-only: it cannot reach a
Co-op/Team battle even if a base singleton leaks.

## 8. Ledger model

**Recommended field (additive to schema 1):** `rebornLives` — the number of Reborn Life copies
received, `0..RebornLifeCap`, never consumed, never reset by a run.

Precedent: the two other "copy count" families (`mindUpgradeCopies`, `heatRegulators`) are
desired-state counters with `Apply` → `min(cap, copies + 1)` and a `Normalize` clamp
(`Items/ApItemLedger.cs`).

| Situation | Behaviour | Evidence |
|---|---|---|
| Receipt | `rebornLives = min(RebornLifeCap, rebornLives + 1)`; the handler validates only, the JS reads the count | **(a)** same shape as `ApHeatRegulatorItemHandler` |
| `index: 0` replay | cursor is past the items, nothing is re-added | **(a)** `ApItemApplyEngine` / `ApItemLedger` "one-shot items are never re-enqueued from an index:0 replay" |
| Reconnect | replay skips the prefix; no change | **(a)** |
| Adoption | desired-state family rebuilt from the stream prefix, like zone access / mind copies: "no game effect runs during the rebuild" | **(a)** `90-ledger-adoption.md` §Family rules |
| Offline start | the count lives in the save; the JS applies it at the next run with no server connection | **(a)** save-resident ledger |
| Mid-run receipt | applied at the **next** `breedSelfPlayerLoad` (next room), not retroactively; never dropped | design decision, see below |
| Failure to apply | the item is already in the ledger; the next room re-asserts the count, so a missed seam self-heals | design decision |

The counter must be **set**, not incremented, at the seam. Mid-run application is a side
effect of the per-room seam; it is safe (it only adds an unused revive) and it avoids a second
run-scoped state machine.

## 9. Pool size, weight and balance

Budget in 4.0.0 (`53-apworld-items.md`, `STATUS.md` #170): with a `normal` seed
`T + F = 14N − 126 + E`, i.e. **112** trap/filler slots at N=17 (102 with 10 regulators). A
fixed family placed by `items.build_item_pool` reduces `remaining` and therefore the
trap/filler slots one-for-one.

| Copy count | Revives per session (base 0) | Slots taken at N=17 | Assessment |
|---:|---:|---:|---|
| 1 | 1 | 1 | barely noticeable over 6 zones; not worth a family |
| **3** | **3** | **3 (≈3% of 112)** | **recommended**: a real safety net, still finite |
| 5 | 5 | 5 | DeathLink becomes a non-event (4+ deaths before a send) |

**Recommendation: 3 copies, `category: useful`, `poolRole: mandatory` (fixed), `maxCopies: 3`,
no weight.** Weighted/filler placement is rejected because a random count makes the DeathLink
and difficulty balance unpredictable, and the copy count is exactly what the balance argument
is about.

Classification: `useful`, not `progression` — the item never gates a location, and it is not
required by the goal. It is also not `filler` (it is not a harmless economy item, and filler
weights are shared by four kinds).

**Proposed catalog row (for #162, not added here):** a new `6208xxx` family block next to the
other run-scoped fixed families (`6206xxx` zone access, `6207xxx` regulator/modes), e.g.
`6208001,bbee_item_reborn_life,Reborn Life,useful,3,mandatory,…`. The id is a *proposal*; the
world owner assigns it and bumps `catalog_version` in #162.

## 10. Naming

- AP item name: **Reborn Life** (owner proposal, #160). Player-facing text must follow
  `LEXICON.md`: a Mind Training session is the session, not a "Breed run".
- Internal/AP key: `bbee_item_reborn_life` (pattern of the existing keys).
- Game vocabulary: `RebornMax` (native blessing), `ExtraRebornMax` / `ExtraRebornCount`
  (the extra stack), `RebornUseCount` / `RebornRemain` (consumed / remaining), widget
  `PanelReborn` / `TextRebornCount`. The **English UI label is not in the JS dump**
  (localization is data-driven), so it cannot be confirmed here.
- Do not write "revive", "resurrection" or "extra life" on a player-facing surface until the
  in-game English label is checked; `Reborn Life` is the project name, not a verified game
  term.

## 11. What is proven vs what needs a probe

**Proven in code (a):** the attribute types and ids; the fesActor round-trip; the per-run
reset; the save persistence; the 999 clamp; the individual-only prototype; the C# HUD members;
the DeathLink kill paths; the ledger precedents.

**Owner-confirmed (b):** `SetExtraRebornCount(+1)` → `remain +1`, `max` unchanged, the first
HP-zero revives and sends nothing; a fresh run starts with `max=0`.

**Needs a probe (c):**

1. that `ExtraRebornMax` in the fesActor attr set lands in `Attr.ExtraRebornCount` at player
   creation (the only unproven link; the game's own upload/restore depends on it, so a failure
   would also be a vanilla bug);
2. whether the HUD panel shows the extra revive (remaining count) or only `RebornMax`;
3. the visible above-999 behaviour (not worth testing in-game);
4. the English UI name of the resource.

## 12. Recommendation

**Seam:** wrap `BattleBreed.prototype.breedSelfPlayerLoad` once, per JS environment, with the
same shape as `js/bbee_filler.js` (`__bbeeRebornPlayerLoad` marker, inert while `armed=false`):

```text
pre:   run = BattleBreedRun.SilentInstance;
       if (run && !run.dungeon.finished) {                    // write only; always call the original
         fes = run.enterData.dungeon.actorInfo.fesActor;
         if (fes) FesActorUtils.SetFesActorAttrByType(fes, EAttrType.ExtraRebornMax, lives, true);
       }
call:  original.apply(this, arguments);          // SyncAttr + CreatePlayerSelf
post:  attr = this.Battle && this.Battle.PlayerSelf && this.Battle.PlayerSelf.Attr;
       if (attr && attr.ExtraRebornCount !== lives) attr.SetExtraRebornCount(lives);   // probe-proven API
```

- `SetFesActorAttrByType(..., true)` writes `activeAttrs` (the server clamp of 999 then applies
  at the next upload; the mod cap is far below).
- The post step is the self-heal for the unproven attr→field mapping and for a null fesActor.
- Both steps **set**; never `+1`.
- Guard: `GameGate.IsIndividualBreedRun` semantics in JS — `BattleClassName === "BattleBreed"`
  and a live `BattleBreedRun.SilentInstance`; no write in the lobby, prep, results, Explore,
  Challenge, Tryout, CJBoss, Boss Rush, PvP, Co-op or Team.

**Write:** `EAttrType.ExtraRebornMax` on the run fesActor (authoritative, persisted by the
game's own upload), plus the probe-proven `SetExtraRebornCount` assertion on the live player.

**Copy count / weight:** 3 copies, `useful`, fixed, no weight (§9); ledger cap 3.

**Ledger model:** permanent received-copy counter `rebornLives` in schema 1, desired-state
family, rebuilt from the stream prefix on adoption, never consumed, applied at the next room
start (and so at every run start), never replayed from `index: 0`.

**No HUD call:** none exists and none is needed; verify the panel visually.

## 13. Open questions / probes

All probes are reversible with a Debug-only build; none writes the save.

| # | Question | Exact probe | Pass criteria |
|---|---|---|---|
| P1 | Does the fesActor `ExtraRebornMax` create the field? | Debug build, `[Diagnostics] RebornProbe` **off**; add a temporary probe that, at `breedSelfPlayerLoad` pre, sets `ExtraRebornMax = 1` on the run fesActor, and logs `PlayerSelf.Attr.ExtraRebornCount` / `RebornRemain` / `RebornUseCount` in the post. Start a fresh run. | `extra=1`, `remain=1` right after creation (no key press) |
| P2 | Does the HUD show it? | Same run, look at the reborn panel before the first fight. | panel shows 1 (not 0/hidden) |
| P3 | Is it consumed once? | Take one hit to zero HP, then check the panel and the probe log. | revive happens, panel drops to 0, `RebornUseCount` +1, **no DeathLink sent** |
| P4 | Does it survive a room? | Enter room 2 with 0 used; log the post in room 2. | `extra=1` still |
| P5 | Does it survive save+reload? | Quit to title mid-run (after at least one room finish), continue, log the first room. | `extra=1` still, `used` preserved |
| P6 | Reset on a new run? | Finish/quit the run, start a new one, log the first room with the probe disabled. | `extra=0` |
| P7 | Stacking with a native reborn blessing | Take a native reborn bless (in-run), then grant 1 AP extra; log all three values. | `remain = native + 1 − used` |
| P8 | English UI name | Hover/open the reborn panel in the English client; read the label/tooltip. | record the exact string in `LEXICON.md` |

P1 is the gate for #162: if it fails, the fallback write is `SetExtraRebornCount` in the
postfix only (proven by **(b)**), at the cost of a one-frame HUD lag and no first-room
persistence until the room boundary.

## 14. Files inspected

**Game (JS dump, `1.1.2.147452.0`)**

| File | Used for |
|---|---|
| `gameplay/battle/battlebreed.js` | `BattleInit` order, `breedSelfPlayerLoad`, `breedStageInit`, `Contract_ForbidReborn` |
| `gameplay/battle/battlebreedbase.js` | `BattleBreedBase` (no player-load method) |
| `gameplay/battle/battlejs.js` | `CreatePlayerSelf` wrapper, `JsBattleInit` binding |
| `gameplay/battlebreedrun/battlebreedrun.js` | `SyncAttr`, `SetStartData`, `FinishRoom` response, `NotifyServerForRestore`, `RestoreFromStage` |
| `gameplay/battlebreedrun/battlebreedrunutil.js` | `GetUploadActiveAttr`, `RequestEnterNextRoom` |
| `gameplay/battlebreedrun/battlebreedrunbase.js` | `finishRoomAttrDelta` declaration |
| `server/model/secondbreeddungeon.js` | `SyncMainFesActor` (which attrs the second player inherits; `ExtraRebornMax` is not in its switch) |
| `server/struct/clientrequeststruct.js` | `ApiBreedDungeonEnter` / `ApiBreedDungeonFinishRoom` req/res shapes |
| `gameplay/battle/battlecoopbreed.js`, `battleteambreed.js`, `battleexplore.js` | scoping |
| `window/battle/battleuichallengemode.js`, `battleuitryoutmode.js`, `battleuifinalbossmode.js`, `battlerandomstagepvp.js` | `ShowReborn = Hide` |
| `window/battle/battleui.js`, `battleuidualoneplayerstatus.js` | reborn buy effect / hint text only |
| `server/model/breeddungeon.js` | `clear`, `BreedDungeonEnter`, `initializeFesActor`, `setFesActorStatus`, `FinishRoom`, `BreedDungeonEnterRoom`, `Load` |
| `server/module/actor.js` | `Generate`, `ACTIVE_ATTR_TYPE`, `GetActorMaxAttrValue`, `FillActiveAttrsWithReq`, `SetFesActorAttrByType` |
| `server/views/dungeon.js` | enter / finish-room handlers |
| `core/util.js`, `core/datasave.js`, `gameplay/attr/attrgroup.js` | client attr merge, save serialization, `ActorAttrBaseSetWrapper` |
| `gen/pbdef.js` | `EAttrType.ExtraRebornMax = 121`, `RebornMax = 113`, `RebornUsed = 114` |

**C# (`dlls/Assembly-CSharp.dll`, `ilspycmd` in Docker)**

| Type | Used for |
|---|---|
| `GamePlay.ActorAttrMgr` | `ExtraRebornCount` field, `SetExtraRebornCount`, `RebornMax`, `RebornRemain`, `RebornUseCount`, `IsHPZero`, `UpdateCachedAttr` |
| `GamePlay.BattleBase` | `CreatePlayerSelf(... ActorAttrBaseSet ...)`, `PlayerSelf` |
| `GamePlay.ActorAttrBaseSet`, `GamePlay.ActorCreateAttr` | attr set / `InitFromHeroIdAndAttrBaseSet` |
| `GamePlay.BattleUIPlayerStatusV2` | `PanelReborn`, `TextRebornCount`, `m_lastRebornCount`, `RefreshReborn`, `Update` |

**Repository**

`AGENTS.md`, `CONFIG.md`, `LEXICON.md`, `docs/architecture.md`,
`docs/discovery/02-breed-mode-detection.md`, `docs/discovery/12-deathlink.md` §1.2,
`docs/discovery/40-breed-run-identity.md`, `docs/discovery/42-javascript-data-sources.md`,
`docs/reference/53-apworld-items.md`, `docs/reference/74-item-ledger.md`,
`docs/reference/79-traps.md`, `docs/reference/80-buffered-filler.md`,
`docs/reference/90-ledger-adoption.md`, `docs/reference/god-mode.md` §12,
`Diagnostics/BreedRebornProbe.cs`, `Runtime/GameGate.cs`, `Items/ApItemLedger.cs`,
`Items/ApHeatRegulatorItemHandler.cs`, `js/bbee_deathlink.js`, `js/bbee_filler.js`,
`docs/data/23-item_catalog.csv`, `worlds/bbee/items.py`, `worlds/bbee/data.py`, `STATUS.md`.

## 15. Cross-links to add

| Target | Section | Exact sentence to insert |
|---|---|---|
| `docs/discovery/12-deathlink.md` | §1.2 (after the reborn paragraph) | "The seam, lifetime and cap of an **item-granted** extra reborn (`EAttrType.ExtraRebornMax`, restored through the run fesActor) are documented in [Discovery 43](43-reborn-life.md)." |
| `docs/reference/god-mode.md` | §12 (after the `extra=0->1 max=0->0 remain=0->1 used=0->0` paragraph) | "The production shape of this grant (write `ExtraRebornMax` into the run fesActor before `breedSelfPlayerLoad` creates the player) and its lifetime/cap are documented in [Discovery 43](../discovery/43-reborn-life.md)." |
| `docs/reference/80-buffered-filler.md` | "Implementation" (after the `breedSelfPlayerLoad` prefix bullet) | "The full per-room order is `refreshHeatStatus → commonInit → createUI → commonStageLoad → breedSelfPlayerLoad → breedStagePreInit → commonStageInit → breedStageInit`; the player is created **only** in `breedSelfPlayerLoad` ([Discovery 43 §2.1](../discovery/43-reborn-life.md#21-the-per-room-call-order))." |
| `docs/reference/74-item-ledger.md` | "Application order" desired-state table | "Reborn Life (#160) adds `rebornLives = min(3, copies + 1)`, a never-consumed counter applied at the next `breedSelfPlayerLoad` ([Discovery 43](../discovery/43-reborn-life.md))." |
| `LEXICON.md` | "Project terms without a verified English UI mapping" | "\`RebornMax\` / \`ExtraRebornMax\` / \`RebornRemain\` | Reborn Life | the AP item name proposed in #160; the game's English UI label is not yet verified (Discovery 43 §10)." |
