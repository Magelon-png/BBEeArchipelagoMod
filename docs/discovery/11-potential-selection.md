# Discovery 11 — Potential selection, its offer pipeline and item gating

> Issue: [Magelon-png/BBEeArchipelagoMod#11](https://github.com/Magelon-png/BBEeArchipelagoMod/issues/11)
>
> Goal: ensure potentials that have not been received as Archipelago items do not appear in
> the in-run potential selection, and document the UI build path, the authoritative gating
> point and a filter that keeps the existing layout intact.
>
> Status: **done** — the offer pipeline, the absence of a persistent unlock flag, the line
> grouping, the `fillDamagePotential` leak, the fixed card layout and every other potential
> source are documented from the JS dump and the game tables, then verified in-game with a
> throwaway probe and a forced-offer POC (§9). Both were removed afterwards.

## 0. Answers at a glance

| Question | Answer |
|---|---|
| How is the potential list for the selection UI built? | Server-side. `ModelBreedDungeon.refreshPotentialReward()` calls `PotentialUtils.OrderPotentialRandomGenerator.RandomAllOrderPotential(count, refreshRecord, excluded)` and stores the result in `rewardInfo.stageSelectRewards`. The client only renders that list. |
| Where does the client read it? | `BattleBreedRunBlessShopUtil` / the rest-room path receive the server `stageSelectRewards` and open `BattleChoosePotential`; `SetContent` maps each reward to a `WidgetPotentialCard` slot. There is **no client-side unlock check**. |
| What marks a potential as unlocked? | **Nothing in this build.** `BaseActorPotentialConf` has no unlock flag with a reader (`unlockTotalCount` exists only in the protobuf schema). The only soft gate is `preLabels`, and it is a per-run prerequisite filter. There is no persistent per-account potential unlock. |
| Can we gate on an existing flag? | No. AP must own the unlock state. The save only keeps an "ever obtained" history (`dungeonInfo.record.potentialSelectList[actorId].list`), used by the collection UI and completion tasks. |
| What is a "potential line"? | An `(actorId, orderId)` pair in `BaseActorPotentialConf`. All potentials in one pair share the same name/icon and the in-battle HUD groups them with `PotentialUtil.GetPotentialGroups` by `orderId[0]`. There are **188 pairs**: 171 non-damage lines and 17 "Potential Unleashed" (order `99`) lines. |
| Is it safer to filter the source, patch the predicate or hide entries? | **Filter the source collection** at `OrderPotentialRandomGenerator.RandomAllOrderPotential` (and gate `fillDamagePotential`). Patching `preLabels` alone does not remove locked IDs; hiding built cards leaves the server list selectable by index and does not stop direct requests. |
| Can specific potentials be forced to appear? | **Yes.** Replacing the sampler result for Noel with `[5521,5522,5523]` made all three cards Dash, and the client rendered exactly those ids (`rewards=3`, `slots=3`, §9.5). This is the same seam the AP filter uses. |
| Are there layout/capacity assumptions? | Yes: the prefab has **three fixed card slots** and `GetIndexArray` only supports 3, 2 and 1 rewards. Fewer rewards render empty non-selectable cards; 0 must never reach the window. Do not sample more than 3. |
| Do locked potentials leak elsewhere? | Yes, as information: the character-detail potential page, combo windows, tooltips, `GenFesActorFromSeed` previews, Dead Cell drops, ICEY mode, PvP and GM/debug paths. The two `init` potentials (ICEY / Prisoner) are a real starting loadout. None of these are the Breed offer path. |
| What should an AP item unlock? | **One item per normal `(actorId, orderId)` line** (171 items), keeping the vanilla `preLabels` sequence inside a line. This matches the game's own line names and the HUD grouping. The 17 damage lines (order `99`) are a separate policy decision (§6.4). |

**Recommendation:** keep the AP line set in the mod/AP state, filter the server candidate
pool for the active actor before `RandomAllOrderPotential` samples, gate
`fillDamagePotential` with the same predicate, and scope the filter to Breed / Co-op Breed.
Do not patch the client window and do not remove cards after they are built.

## 1. Relationship to discovery 03 and V1

Discovery 03 §8 established the premise:

* potentials have no persistent unlock state;
* the offer pool is the static `BaseActorPotentialConf`, filtered per run by the run's own
  labels;
* the only persistent structure is the per-actor `potentialSelectList` history;
* AP potential items need offer-pool interception or a direct in-run grant.

This document answers the follow-up questions from issue #11: the exact UI build path, the
line data, the authoritative gating point, the layout limits and the leak inventory. It does
**not** choose the AP item names or the world's seed logic; §6 gives the recommended mapping.

V1 scope (`docs/V1 milestones.md`) says "potential lines are randomized and unlocked through
progression items". The line model in §3.2 is the data model behind that sentence.

## 2. The data model

### 2.1 `BaseActorPotentialConf`

The table has 562 rows for the 17 PC actors. The fields that matter:

| Field | Type | Meaning / use |
|---|---|---|
| `id` | uint | potential id (`STPotential.id`), also the item payload id |
| `actorId` | uint | owning actor |
| `rank` | uint | display/order rank inside the character |
| `label` | uint[] | labels this potential adds once owned; usually `[id]` |
| `preLabels` | uint[] | labels that must already be owned before this potential can be offered |
| `orderId` | uint[] | the potential line(s) this row belongs to; `99` is the damage line |
| `triggerInfo` | `STTrigger` | the skill/trigger shown by the card; damage rows have none |
| `new` | bool | content-update marker, **not** a line-entry or unlock flag |
| `init` | bool | granted at run start by `FesActorUtils.Generate` |
| `invalid` | bool | static invalid row; all 562 rows are `invalid = 0` in this build |
| `isDamageSkill` | bool | the 17 "Potential Unleashed" rows (order `99`) |
| `unlockTotalCount` | uint | present in the protobuf schema, **no reader** in the JS dump |

The table is loaded once into `XlsxUtils`:

```js
// server/module/XlsxUtils.js, initPotential()
for (const t of Xlsx.BaseActorPotentialConf.All) {
    if (t.invalid) continue;
    if (t.isDamageSkill) {
        XlsxUtils.ActorDamagePotential.set(t.actorId, t.id);
        continue;
    }
    XlsxUtils.ActorPotentialPool.get(t.actorId).push(new MiniPotentialConf(t));
    for (const o of t.orderId) {
        XlsxUtils.ActorPotentialOrderPool.get(t.actorId).get(o).push(t);
        if (t.new) XlsxUtils.ActorNewPotentialOrder.get(t.actorId).push(o);
    }
    XlsxUtils.ActorPotentialCount.set(t.actorId, count + 1);
}
```

`MiniPotentialConf` keeps only `{ id, labels, preLabels }`. It does **not** keep `orderId`;
line filtering therefore has to use `ActorPotentialOrderPool` or the full conf table, not
the sampled pool object.

### 2.2 There is no persistent unlock

| Candidate signal | Verdict |
|---|---|
| `BaseActorPotentialConf.unlockTotalCount` | Dead field: only protobuf encode/decode boilerplate, no game-code reader. |
| `BaseActorPotentialConf.invalid` | Static removal; all rows valid. Not AP state. |
| `BaseActorPotentialConf.init` | Starting loadout for ICEY (6531) and The Prisoner (6831) only. |
| `BaseActorPotentialConf.new` | Content-version marker used by the unused `RandomNewOrderPotential` / `RandomAllOrderPotentialOld` helpers. Not a gate. |
| `preLabels` | Per-run prerequisite filter. It is not persistent and says nothing about AP receipt. |
| `dungeonInfo.record.potentialSelectList[actorId].list` | "Ever obtained" history for the collection UI, combo/hidden-effect tasks and `GetPotentialRecordCount`. It is written by `UpdatePotentialRecord` after selection; it does not filter offers. |
| UI `State.SelfGot / HistoryGot / NeverGet / Cur / Record` | Computed display states from the current `FesActor.potentials` and the history. Not persisted unlock flags. |

Ownership inside a run is `FesActor.potentials`, which starts empty (except the two `init`
rows) and is appended by `FesActorUtils.AddPotential`. It disappears with the run.

Consequence: **AP must keep the potential unlock set itself**. The AP client already owns
the received-item list; the mod only needs to keep that set visible to the server JS
environment that runs the offer generator. No game-save write is needed.

### 2.3 Starting loadout

```js
// server/module/Actor.js, FesActorUtils.Generate
Xlsx.BaseActorPotentialConf.All
    .filter(t => t.actorId === actor.id)
    .forEach(t => { if (t.init) AddPotential(s, new STPotential({ id: t.id })); });
```

Only two rows have `init = 1`:

| Actor | Potential | Line |
|---|---|---|
| ICEY `103701` | `6531` | order `3` |
| The Prisoner `103801` | `6831` | order `40` |

Every other PC actor starts a run with **zero** potentials. `GenFesActorFromSeed` (used by
character-detail previews, combo windows, training and CJ Boss) is **not** the run actor and
does add all of the actor's potentials; it must not be used as evidence of a starting
loadout.

### 2.4 The character table (17 PC actors)

| `actorId` | Name | Normal potentials | Lines (incl. damage) |
|---|---|---:|---:|
| `100101` | Ragna the Bloodedge | 32 | 12 |
| `100201` | Jin Kisaragi | 33 | 12 |
| `100301` | Noel Vermillion | 28 | 10 |
| `100401` | Rachel Alucard | 44 | 13 |
| `100501` | Taokaka | 33 | 11 |
| `101101` | Hakumen | 30 | 11 |
| `101401` | Hazama | 30 | 10 |
| `101801` | Platinum the Trinity | 32 | 10 |
| `102201` | Bullet | 32 | 12 |
| `102501` | Kokonoe | 30 | 10 |
| `102801` | Λ-No.11- | 34 | 13 |
| `102901` | Hibiki Kohaku | 38 | 13 |
| `103101` | Naoto Kurogane | 32 | 11 |
| `103401` | Es | 27 | 11 |
| `103501` | Mai Natsume | 25 | 10 |
| `103701` | ICEY | 32 | 11 |
| `103801` | The Prisoner | 33 | 8 |
| **Total** | | **545** | **188** |

The normal count excludes the 17 damage potentials (`orderId = 99`, `isDamageSkill = 1`).
The line count includes the damage line. The actor and line names used below come from a
local potential-name dump generated for this analysis; the dump is not committed (see §11).

## 3. The line model

### 3.1 Why `orderId` is the line

`orderId` is not an arbitrary random-pool key:

* every `(actorId, orderId)` group contains exactly one potential **name/icon**;
* the in-battle HUD builds the potential icon row from the owned potentials with
  `PotentialUtil.GetPotentialGroups(fesActor.potentials)`, which groups by
  `BaseActorPotentialConf.Get(id).orderId[0]`;
* the collection/tree UI uses the same potential groups for display;
* the `orderId` pool (`ActorPotentialOrderPool`) is the only structure that keeps the
  line grouping after `MiniPotentialConf` drops it.

Example (Ragna `100101`):

| `orderId` | Line name | Potentials |
|---:|---|---|
| `1` | Attack | `5300`, `5301`, `5333` |
| `2` | Inferno Divider | `5303`, `5304`, `5305`, `5306`, `5334` |
| `4` | Heavy Strike | `5307`, `5308` |
| `7` | Carnage Scissors | `5309`, `5311`, `5312` |
| `8` | Blood Scythe | `5313`, `5314`, `5315` |
| `9` | Black Onslaught | `5316`, `5317` |
| `10` | Devoured by Darkness | `5318`, `5320` |
| `13` | Jump | `5321`, `5322`, `5324` |
| `19` | Dash | `5325`, `5326`, `5327` |
| `20` | Dash Attack | `5328`, `5329`, `5330` |
| `23` | Universal Enhancement | `5310`, `5331`, `5332` |
| `99` | Potential Unleashed | `5340` |

The full per-actor line list is in §11.2.

### 3.2 Line sizes and the multi-line exception

| Line size (potentials) | Number of actor-lines |
|---:|---:|
| 1 | 25 |
| 2 | 33 |
| 3 | 69 |
| 4 | 50 |
| 5 | 9 |
| 9 | 1 |
| 11 | 1 |

One row has two `orderId` values: Hazama `101401` potential `6606` is in orders `2` and `3`.
It is therefore counted in both line pools, and an item for either line would make it
eligible. The AP world should not count it twice in the item pool; use the line as the
unlock key and let the row belong to both.

### 3.3 `preLabels` still matters

`preLabels` is the vanilla in-run sequence. 223 references point to a potential in the same
line; 35 point to another line; 6 are not potential ids at all (combo/other labels):

| Potential | `preLabels` | Note |
|---|---|---|
| `5831` | `5826`, `58310` | `58310` is not a `BaseActorPotentialConf` id |
| `6143` | `61430` | not a potential id |
| `6113` | `61045` | not a potential id |
| `6606` | `66045`, `6624` | `66045` is not a potential id |
| `6829` | `68043`, `682832` | both non-potential labels |
| `6830` | `68003`, `682832` | both non-potential labels |

Examples of cross-line references: `5211 (Platinum) <- 5201`, `5404 (Jin) <- 5431`,
`6416/6419/6420 (Rachel) <- 6438`, `6904/6911/6917/6918/6931 (Naoto)`.

Two sane policies for the AP implementation:

1. **Keep vanilla `preLabels`.** Unlocking a line makes its rows eligible, but the player
   still has to take the line's root before its follow-ups appear. A cross-line prerequisite
   means the world must also unlock (and the player must take) the prerequisite line, or the
   mod should add the prerequisite lines automatically when it unlocks a line.
2. **Bypass `preLabels` for AP-unlocked rows.** An item for a line makes the whole line
   available immediately. This is simpler to reason about, but it ignores the internal
   rank order and can offer a line's strongest row first.

Recommendation for V1: policy 1, with a line-prerequisite closure computed by the mod or
the world. The 6 non-potential labels should be treated as satisfied when their row's own
line is unlocked; otherwise those rows can never be offered.

`new` is **not** part of this decision. The `randomNewOrderPotential` / `randomOldOrderPotential`
helpers that consume `new` are never called in this build.

## 4. The offer pipeline

### 4.1 Server: the reward list is generated, not filtered by the UI

```js
// server/model/BreedDungeon.js
CanPotentialRandom() {
    return !!this.FesActor &&
        0 < this.potentialRandomGenerator
              .RandomAllOrderPotential(1, [], this.rewardInfo.potentialNotOccur).length;
}

refreshPotentialReward(e = false) {
    // ... push potentialNotOccur + PotentialRandomLimitConf.limit ...
    const offers = this.potentialRandomGenerator.RandomAllOrderPotential(
        Misc.potentialRandomMisc.potentialRandomCount,
        e ? this.rewardInfo.potentialRefreshRecord : [],
        excluded);
    if (offers.length === 0) return false;
    // ... map to STBreedDungeonStageReward, apply PotentialChoiceLock/Heat ...
    this.rewardInfo.stageSelectRewards = new STBreedDungeonStageSelectRewards({
        rewards, rewardType: EBreedDungeonStageSelectRewardType.Potential, ...
    });
    return true;
}
```

`RandomAllOrderPotential` is the only sampler for the normal pool:

```js
RandomAllOrderPotential(count, preferred = [], excluded = []) {
    let pool = XlsxUtils.ActorPotentialPool.get(this._actorId);
    if (!pool) return [];
    const fallback = [];
    pool = pool.filter(p =>
        !this._currentPotential.has(p.id) &&
        p.preLabels.every(label => this._ownLabels.has(label)) &&
        !(excluded.includes(p.id) ||
          (preferred.includes(p.id) && (fallback.push(p), true))));
    if (pool.length < count) pool.push(...U.RandomSample(fallback, count - pool.length));
    const result = U.RandomSample(pool, count).map(p => new STPotential({ id: p.id }));
    this.fillDamagePotential(result, count);
    return result;
}
```

`U.RandomSample` is `RandomShuffle(array).slice(0, count)`; if the pool is smaller than
`count`, it returns the whole pool. The UI must therefore cope with 1 or 2 offers.

`fillDamagePotential` is a separate injection path:

```js
fillDamagePotential(result, count) {
    if (this._isNoDamagePotential || count <= result.length) return;
    const damageId = XlsxUtils.ActorDamagePotential.get(this._actorId);
    if (damageId) result.push(new STPotential({ id: damageId }));
}
```

It never consults `ActorPotentialPool`, `preLabels` or AP state. A pool-only filter will
still leak the actor's damage potential whenever fewer than `count` normal rows are
available. This is the most important trap in the whole issue.

### 4.2 Who calls the generator

| Caller | Purpose |
|---|---|
| `ModelBreedDungeon.refreshPotentialReward` | room reward, shop device, rest-room `Potential` device, refresh button |
| `ModelBreedDungeon.CanPotentialRandom` | decides whether a Skill room/device can be generated at all |
| `ModelBreedDungeon.generatePhase` | converts a Skill room to another type when no potential can random |
| `BattleDeadCellDropItemMgr` / `DropMgr` | Dead Cell kill drops (separate mode) |
| `window/gm/gmaddfesactor.js` | GM "add potentials" debug |

All of these reach the same sampler. A wrapper at the prototype catches the first four; the
GM path is debug-only.

### 4.3 Client: one window, fixed card slots

```js
// gameplay/battlebreedrun/BattleBreedRunBlessShopUtil.js
if (shop.CurrentShopItems.rewardType === EBreedDungeonStageSelectRewardType.Potential) {
    const w = UIUtil.AcquireWindow(BattleChoosePotential);
    w.ShopDataSrc = shop;
    w.SetContent(shop.CurrentShopItems, dungeon.actorInfo.fesActor, EChooseStragetyMode.Breed);
    await w.WaitSelectConfirm();
    w.ExitShop();
}
```

`BattleChoosePotential.SetupWindow` resolves the prefab's `ListPotential` children once:

```js
this.listCardRef = [];
UIUtil.TraverseChildren(this.R.ListPotential, (obj, index) => {
    const card = U.GetBindObj(obj, WidgetPotentialCard);
    card.rootWindow = this;
    this.listCardRef[index] = card;
});
```

`SetContent` / `RefreshListCard` map rewards to the fixed slots:

```js
GetIndexArray(selected) {
    return this.strategy.rewards.length === 3 ? this.indexMap.get(selected)       // [0,1,2] etc.
         : this.strategy.rewards.length === 2 ? this.indexMap2.get(selected)      // [1,0,-1] etc.
         : [-1, 0, -1];                                                            // 1 card: middle
}
```

`GetStrategy(index)` converts a server reward to a `RuntimeData.StrategyInfo`:

```js
const conf = X.BaseActorPotentialConf.Get(reward.skill.id);
strategy.Id = (conf?.triggerInfo ?? reward.skill).id;
strategy.bless = [reward.skill];
strategy.Lock = reward.lockType;
```

`WidgetPotentialCard.SetStrategy` renders an empty texture for `Id === 0`; `CanRefSelect`
treats `Id === 0` and non-`None` `Lock` as not selectable. Nothing in the client checks
whether the potential is unlocked by the game or by AP.

### 4.4 Selection goes back to the server by index

```js
// client confirm
this.ShopDataSrc.FuncRequestConfirmSelect(null, this.m_selectedIndex, false);
// -> ClientApiBreedDungeonGetReward.post { selectIndex }
```

```js
// server/model/BreedDungeon.js
selectPotential(index) {
    const rewards = this.rewardInfo.stageSelectRewards;
    if (index >= rewards.rewards.length) return MakeRet(false, ClientParamInvalid, ...);
    const potential = PotentialUtils.SkillToPotential(rewards.rewards[index].skill);
    FesActorUtils.AddPotential(this.FesActor, potential);
    this.potentialRandomGenerator.UpdatePotential(potential);
    this.rewardInfo.stageSelectRewards = STBreedDungeonStageSelectRewards.create();
    QuestUtil.CheckTarget(EQuestTargetType.GetMpotential, 1);
    TaskUtil.CheckTask(All, GetGeP0PotentialInP1Phase, 1, this.FesActor.potentials.length, phaseIndex);
    ModelPlayer.Instance.UpdatePotentialRecord(this.FesActor.potentials.map(p => p.id), this.FesActor.id);
    return MakeRet(true);
}
```

The server validates the **index**, not the potential id or AP entitlement. The server-side
reward list is therefore the authoritative allow-list. This is why hiding cards after the
list is built is not enough: a direct or modified request can still select a hidden index.

## 5. Where to gate

### 5.1 Recommended: filter the candidate pool inside the sampler

The tactic offer follows the same authority rule — the local JS server model builds the list
and validates only the index — see
[Discovery 44 §2](44-tactic-rarity.md#2-authority).

```js
const XU = require('Server/Module/XlsxUtils').XlsxUtils;
const { PotentialUtils } = require('Server/Module/Potential');
const proto = PotentialUtils.OrderPotentialRandomGenerator.prototype;

const originalRandom = proto.RandomAllOrderPotential;
proto.RandomAllOrderPotential = function (count, preferred, excluded) {
    const actorId = this._actorId;
    const pool = XU.ActorPotentialPool.get(actorId);
    if (!pool || !AP.isPotentialFilterActive()) {
        return originalRandom.apply(this, arguments);
    }

    const filtered = pool.filter(p => AP.isUnlocked(actorId, p.id));
    XU.ActorPotentialPool.set(actorId, filtered);
    try {
        return originalRandom.apply(this, arguments);
    } finally {
        XU.ActorPotentialPool.set(actorId, pool); // always restore, even on throw
    }
};

const originalFillDamage = proto.fillDamagePotential;
proto.fillDamagePotential = function (result, count) {
    const damageId = XU.ActorDamagePotential.get(this._actorId);
    if (damageId && !AP.isUnlocked(this._actorId, damageId)) return;
    return originalFillDamage.apply(this, arguments);
};
```

Why a temporary pool swap instead of reimplementing the method:

* the vanilla method contains the preferred/fallback logic and `preLabels` filter; a copy
  would drift when the game updates;
* `RandomAllOrderPotential` calls `pool.filter(...)` first, so the array we install is not
  mutated by `RandomShuffle`; restoring the original array is safe;
* `CanPotentialRandom` and every other caller go through the same wrapper, so room
  generation, shop, rest room and refresh all see the same unlocked pool;
* the `finally` block restores state if the vanilla method throws.

### 5.2 Gate `fillDamagePotential` separately

The temporary pool swap does **not** include the damage potential: `ActorDamagePotential` is
a separate map and `fillDamagePotential` ignores the pool. If the AP state has not unlocked
the actor's order-`99` line, the damage row must be dropped. Conversely, if it is unlocked,
the vanilla filler behavior is preserved.

If V1 does not want to model damage potentials as items, keep them unconditional and document
that "Potential Unleashed" is a vanilla filler, not an AP-gated line.

### 5.3 Starting `init` potentials

The two `init` rows are added by `FesActorUtils.Generate`, before any offer is generated.
If the AP state does not include those rows:

```js
const actorUtils = require('Server/Module/Actor').FesActorUtils;
const originalGenerate = actorUtils.Generate;
actorUtils.Generate = function (uid, actor) {
    const fes = originalGenerate.apply(this, arguments);
    if (fes) fes.potentials = fes.potentials.filter(p => AP.isUnlocked(actor.id, p.id));
    return fes;
};
```

This is the only way a locked potential can enter the run without a selection; do not forget
it if ICEY/Prisoner are in the seed. If the AP world treats those two rows as character
identity, leave them unconditional and exclude them from the item pool.

### 5.4 Why not the alternatives

| Alternative | Why it fails |
|---|---|
| Hide/disable cards after `BattleChoosePotential` builds them | The server list still contains the locked ids; the client sends only an index; a direct request or a modified client can select them. The detail panel and navigation also see them. |
| Patch `CheckCanUnlock` / UI predicates | Those are display helpers. `BreedDungeonGetReward` does not check them. |
| Filter `preLabels` only | It does not remove locked ids from the pool; an unlocked line with no root could still be sampled if its `preLabels` are ignored. |
| Filter `stageSelectRewards` after `refreshPotentialReward` | The RNG already sampled; the fallback and `fillDamagePotential` have already run; you would have to re-run the sampler and could still end with 0/1 cards. |
| Patch `selectPotential` to reject locked ids | The locked id was already shown; the player loses the reward and the run state may be inconsistent. |
| Replace `ChangeBaseActor` / `AddPotential` | Those are grant paths, not offer paths; they would also break legitimate non-AP grants and side effects. |

## 6. Recommended AP mapping

### 6.1 One item per line

Decision: one AP item per **normal** `(actorId, orderId)` pair — **171 line items**. The 17
"Potential Unleashed" damage lines are handled separately (§6.4):

* 171 non-damage line items, plus optionally 17 damage items if the world wants full control;
* item identity is `actorId:orderId` (stable data key), not the display name (some names are
  shared, e.g. Hazama's two "Serpent's Snare" orders `2` and `3`);
* display name: `<Actor> — <LineName>` from the local name dump or from the game's
  `PotentialUtil.GetPotentialName` at runtime;
* the item does **not** grant a potential immediately; it makes the line's rows eligible for
  future offers in the current and later runs (the AP state is persistent, the run actor is
  not);
* if the world sends a line while a run is active, the next offer/refresh can include it;
  no save write is required.

Why not one item per potential: 545 normal rows is a very large item pool, and most rows are
ranks/variants of the same line. The line is the game's own unit (name/icon/HUD grouping).

Why not one item per actor: 17 items would leave the player with every line after one item
and remove the intended progression.

### 6.2 Filter predicate

```js
AP.isUnlocked(actorId, potentialId) {
    const conf = X.BaseActorPotentialConf.Get(potentialId);
    if (!conf || conf.actorId !== actorId) return false;

    // Line model: any of the row's orderIds may be unlocked.
    if (!AP.unlockedLines.get(actorId)?.some(o => conf.orderId.includes(o))) return false;

    // Optional preLabels policy:
    //  - keep vanilla: rely on the generator's _ownLabels check;
    //  - closed: also require all preLabels to be labels of unlocked rows,
    //    or add the prerequisite lines to unlockedLines.
    return true;
}
```

If the mod keeps vanilla `preLabels`, the generator's own filter runs *after* the pool swap
and blocks follow-ups until the line's root is owned. That is the recommended behavior.

If the mod bypasses `preLabels`, the whole line can appear on the first offer. That is a
policy choice for the items issue; it is not required by the UI.

### 6.3 Cross-line prerequisites

The 35 cross-line `preLabels` references mean a line can contain a row that requires a
potential from another line. The AP world must either:

1. include the prerequisite line in the same seed and unlock both, or
2. let the mod expand the unlock set transitively through `preLabels` when it receives a
   line item, or
3. accept that those rows are unreachable and document it.

The 6 non-potential `preLabels` (§3.3) have no possible in-run source; the mod should treat
them as satisfied when their row's own line is unlocked, otherwise those rows are permanently
invisible.

### 6.4 Damage and `init` lines

| Case | Recommendation |
|---|---|
| Order `99` damage row | Include the 17 damage lines in the item pool if the world wants full control; otherwise keep the row unconditional as the vanilla filler and document it. |
| ICEY `6531` / Prisoner `6831` `init` rows | Exclude from items and keep unconditional (character identity), or include the lines and strip the rows in `Generate` when locked. |
| Order `99` while no normal line is unlocked | With the damage line locked, the pool is empty, `refreshPotentialReward` returns `false`, and the room/device generation falls back to another reward type. This is correct but must be tested on a fresh AP save. |

> **Amendment (2026-11-27, #76).** V1 gates the order-99 damage row by the same line
> predicate and the world ships no order-99 items, so the filler is disabled in AP runs.
> The `init` rows are kept unconditional as character identity rather than gated in
> `FesActorUtils.Generate`. Cross-line `preLabels` are expanded transitively by the mod.
> See [`../reference/76-potential-gating.md`](../reference/76-potential-gating.md).

### 6.5 Empty pool and fallback behavior

`refreshPotentialReward` returns `false` when the sampler returns no rows. The callers:

* room generation (`generatePhase`) converts the Skill room to another reward type when
  `CanPotentialRandom()` is false;
* a rest-room `Potential` device is filtered out by the same `CanPotentialRandom()` check;
* `BreedDungeonRoomFinish` returns `BreedDungeonPotentialRandomPotentialFailed` if a
  `potentialReward` is requested and no offer exists.

So an empty unlocked set is safe at the room-generation level. The implementation should
still guard the UI path: never call `BattleChoosePotential.SetContent` with an empty
`rewards` array (see §7.2).

## 7. UI layout and capacity

### 7.1 The prefab has three slots

`BattleChoosePotential.SetupWindow` binds every child of `ListPotential` once. The prefab in
this build has three cards; the code never creates or destroys cards. `GetIndexArray`
supports:

| Rewards | Mapping | Result |
|---:|---|---|
| 3 | `indexMap` by selected index | all three slots used, selected card in the centre |
| 2 | `indexMap2` | two cards, one slot shows the empty texture |
| 1 | `[-1, 0, -1]` | one selectable card in the middle, two empty |
| 0 | `[-1, 0, -1]` | all slots empty; `ShowPotentialDetail` would read `GetStrategy(-1).bless[0]` and throw |

`WidgetPotentialCard.SetStrategy` renders the empty texture
`UI/Texture/SelectivePotential/ImgPotentialityPanel4` for `Id === 0`; `CanRefSelect` rejects
empty and heat-locked cards. `GetDefaultIndex` returns the first non-empty, non-locked card.

### 7.2 Server count

The server samples `Misc.potentialRandomMisc.potentialRandomCount` (runtime value recorded in
§9). The UI is built for at most 3; `GetIndexArray` falls into the one-card branch for any
value other than 2 or 3. **Do not raise the sample count above 3** without adding prefab
slots and extending `indexMap`/`indexMap2`.

### 7.3 Heat locks and refresh

`refreshPotentialReward` can mark some cards with `ERewardLockType.Heat` using
`PotentialChoiceLock`. It clamps the lock count to `offers.length - 1`, so at least one card
stays selectable. Filtering a pool down to one row therefore yields one unlocked card, not a
dead window. The refresh button uses `potentialCanRefreshCount`; the AP filter does not change
the refresh economy.

### 7.4 No layout change needed

Because the server never returns more than the prefab supports, and the UI already handles
1 and 2 cards with empty slots, **the recommended filter keeps the layout intact**. The only
new invariant is: never pass 0 rewards to the window.

## 8. Other potential sources and leaks

The Breed offer path is the only path that decides which potentials appear in a run. These
other paths either show information or belong to other modes:

| Path | What it does | AP impact |
|---|---|---|
| `PageActorPotential` / `CurrentActorDetailUtil.Open("TabPotential")` | Builds every `ActionTrees` root from `ActorActionConf` (`!close`) and shows action/potential state from the current run or the history. | Information leak: every line is browsable even if AP-locked. Hide by filtering `ActionTrees`/`GetActionTrees` if full fog is wanted. |
| `PotentialUtil.OpenPotentialCombos*`, `WidgetActionTreeDetail`, tooltips | Read static combo/action tables and show any potential id. | Information leak only. |
| `GenFesActorFromSeed` | Preview actor with **all** actor potentials, used by character detail, combo windows, training, CJ Boss. | Not a run actor; no gameplay unlock. Do not mistake its `potentials` for ownership. |
| `BattleDeadCellDropItemMgr` / `DropMgr` | Dead Cell mode calls `RandomAllOrderPotential` for kill drops. | A global wrapper would filter Dead Cell too; scope by mode if V1 excludes it. |
| `BattleIceyUtil.ShowPotentialWindow` | ICEY mode builds a single reward from its static reward list, not from the Breed generator. | Separate mode; a Breed-only wrapper leaves it untouched. |
| `PvpPagePotentialSelect` | PvP reads `Xlsx.BaseActorPotentialPool.Get(heroId).potentials` and lets the player choose up to 8. | Separate mode; not affected by the server generator wrapper. |
| `window/gm/gmaddfesactor.js`, `battleuidebugframe.js`, `sideloader/slserver.js TestIcey` | Debug/GM add random/all potentials. | Not player paths. |
| `FesActorUtils.Generate` | Adds the two `init` rows. | Real starting-loadout leak; gate as in §5.3. |
| `ModelPlayer.UpdatePotentialRecord` | Persists "ever obtained" history and fires `GetMdiffrentPotentials` / `TotalGetMdifferentPotential` / hidden-effect tasks. | The record can contain AP-locked rows from before the filter was installed; it is history, not an offer gate. Existing saves need an adoption policy. |
| `GetPotentialRecordCount` / `GetAllPotentialInBreed` | Completion counters based on distinct history ids. | If not every line is unlocked, the "all potentials" task may be unreachable; document the seed logic. |

The client window itself does not leak locked rows **if the server list is filtered**: it has
no independent pool or table lookup for the offer cards. The only client-side potential
tables are for the detail/collection pages.

## 9. Runtime verification (probe)

### 9.1 What the probe checks

A throwaway `BbEePotentialProbe` plugin (built outside the repository, installed only for one
session) wraps the pipeline without changing offers:

* `OrderPotentialRandomGenerator.RandomAllOrderPotential` — logs actor, current potentials,
  pool size, offered ids and order ids;
* `ModelBreedDungeon.refreshPotentialReward` — logs the generated `stageSelectRewards`, lock
  types and run-local exclusion lists;
* `BattleChoosePotential.SetContent` / `RefreshListCard` — logs `rewards.length`, prefab
  `listCardRef.length` and the per-slot `StrategyInfo.Id`s;
* `FesActorUtils.Generate` — logs the starting potentials of a new run actor;
* a read-only self-test that temporarily restricts `ActorPotentialPool` to one line and
  restores it in a `finally` block:
  * Ragna line `1` (Attack, three pre-free roots) → a full three-card offer;
  * Ragna line `2` (Inferno Divider) with no current potentials → only `5303` is eligible;
  * Ragna line `2` with `5303` current → `5304/5305/5306/5334` are eligible;
  * Ragna line `99` (damage) → checks whether `5340` is injected by
    `fillDamagePotential` when no normal line is unlocked;
* logs `Misc.potentialRandomMisc.potentialRandomCount`.

The self-test runs automatically after the tables are loaded. The live offer log requires one
normal Breed run to the first potential choice.

### 9.2 How to run it

1. Install the probe DLL in the game's `BepInEx/plugins/` (one file, read-only; no save
   writes).
2. Launch the game and start a Breed run with any character (Ragna is the self-test actor).
3. Reach the first potential selection and open the cards; select one.
4. Quit the game and provide the `[AP-POT]` lines from `BepInEx/LogOutput.log`.
5. Remove the probe DLL afterwards; it is not part of the repository.

### 9.3 Results

The probe ran on one game session (one normal Breed run with Noel `100301` to the first
potential choice). The log lines:

```text
[AP-POT] misc.potentialRandomCount=3
[AP-POT] selftest actor=100101 line=1 pool=32 linePool=3 current=
  base=[5328,5300,5322] filtered=[5300,5333,5301] filteredOrders=[1,1,1]
  damageId=5340 damageLeaked=false
[AP-POT] selftest actor=100101 line=2 pool=32 linePool=5 current=
  base=[5333,5311,5308] filtered=[5303,5340] filteredOrders=[2,99]
  damageId=5340 damageLeaked=true
[AP-POT] selftest actor=100101 line=2 pool=32 linePool=5 current=5303
  base=[5310,5306,5312] filtered=[5305,5334,5306] filteredOrders=[2,2,2]
  damageId=5340 damageLeaked=false
[AP-POT] selftest actor=100101 line=99 pool=32 linePool=0 current=
  base=[5300,5322,5317] filtered=[5340] filteredOrders=[99]
  damageId=5340 damageLeaked=true
[AP-POT] selftest-done
[AP-POT] fesactor.generate actor=100301 potentials=[]
[AP-POT] gen actor=100301 count=1 pool=28 current=[] offer=[5522] orders=[19]
[AP-POT] gen actor=100301 count=1 pool=28 current=[] offer=[5503] orders=[2]
[AP-POT] gen actor=100301 count=3 pool=28 current=[]
  offer=[5502,5518,5515] orders=[1,10,9]
[AP-POT] refresh actor=100301 ok=true type=3 current=[]
  offer=[5502,5518,5515] locks=[0,0,0] notOccur=[] refreshRecord=[]
[AP-POT] ui.set rewards=3 slots=3 ids=[5502,5518,5515]
[AP-POT] ui.refresh slots=3 cards=[55151,55021,55181] selected=0 rewards=3
[AP-POT] ui.refresh slots=3 cards=[55021,55181,55151] selected=1 rewards=3
[AP-POT] ui.refresh slots=3 cards=[55181,55151,55021] selected=2 rewards=3
```

Interpretation:

| Line | Meaning |
|---|---|
| `misc.potentialRandomCount=3` | the server samples three rewards; the UI prefab has exactly three slots |
| `line=1 ... filtered=[5300,5333,5301]`, `damageLeaked=false` | a line with three pre-free roots produces a full three-card offer; no damage filler is needed |
| `line=2 current= ... filtered=[5303,5340]`, `damageLeaked=true` | **confirmed:** a pool-only filter still injects the damage potential `5340` because `fillDamagePotential` ignores `ActorPotentialPool` |
| `line=2 current=5303 ... filtered=[5305,5334,5306]`, `damageLeaked=false` | after the root is owned, the line's four follow-ups are eligible and the sampler returns three; vanilla `preLabels` sequencing is intact |
| `line=99 ... filtered=[5340]`, `damageLeaked=true` | with no normal line, `fillDamagePotential` alone produces the one-card damage offer; it must be gated separately |
| `fesactor.generate actor=100301 potentials=[]` | a normal actor starts a run with zero potentials |
| `gen actor=100301 count=1 ...` | `CanPotentialRandom`/refresh probes use count 1 before the live offer; the pool is the full 28 normal potentials |
| `refresh actor=100301 ok=true type=3 ... offer=[5502,5518,5515]` | the live room produced three Potential rewards, all within the actor's normal pool, with no locks |
| `ui.set rewards=3 slots=3` | the live window has three fixed slots; the server list and the prefab agree |
| `ui.refresh cards=[55151,55021,55181]` | the card `StrategyInfo.Id` is the **trigger id**, not the potential id (`5502 → 55021`, `5518 → 55181`, `5515 → 55151`); the cards rotate with `GetIndexArray` as expected |

What the runtime confirmed beyond static reading:

1. **`fillDamagePotential` is a real leak.** Filtering only `ActorPotentialPool` leaves the
   damage row in the offer whenever the filtered line has fewer than three eligible rows.
   The implementation must gate `fillDamagePotential` (or model order `99` as an item).
2. **`preLabels` sequencing works as read.** With `5303` owned, the Inferno Divider line
   offered `5305/5334/5306` and nothing outside the line.
3. **The starting loadout is empty for a normal actor.** Noel's run actor was generated with
   `potentials=[]`.
4. **The UI is three fixed slots.** The live offer had `rewards=3`, `slots=3`; the card ids
   shown by `ui.refresh` are trigger ids, so tests must compare `StrategyInfo.Id` to
   `BaseActorPotentialConf.triggerInfo.id`, not to the potential id.
5. **The normal offer uses the full pool.** Noel's first potential offer came from all 28
   normal rows, with no locks and no run-local exclusions.

### 9.4 Not verified at runtime

* A 2-card or 1-card live offer. The self-test produced a 2-card result
  (`[5303,5340]`) and the one-card damage result (`[5340]`), but the window was not opened
  with those lists; the `GetIndexArray` branches for 2 and 1 remain code-read only.
* A live offer produced by the AP whitelist filter itself. The forced-offer POC (§9.5)
  replaced the sampler result, but it did not exercise the AP line set or the temporary
  pool swap.
* ICEY/Prisoner `init` rows in `FesActorUtils.Generate` (the test run was Noel).
* Dead Cell / Explore / PvP / ICEY potential paths.
* A refresh/shop/rest-room offer after a filter shrinks the pool to zero; the
  `CanPotentialRandom`/`refreshPotentialReward === false` fallback is code-read only.

### 9.5 Forced-offer POC (specific potentials)

A second throwaway POC (`BbEeForceDashPoc`) replaced `RandomAllOrderPotential` for Noel
`100301` with three specific Dash-line potentials: `5521`, `5522`, `5523` (the three
pre-free rows; `5529` is the follow-up). The goal was not to implement the AP filter, but to
prove that the **server sampler is the point that decides what the UI shows**.

```text
[AP-DASH] force-dash actor=100301 count=1 ids=[5521]
[AP-DASH] force-dash actor=100301 count=1 ids=[5521]
[AP-DASH] force-dash actor=100301 count=3 ids=[5521,5522,5523]
[AP-DASH] refresh actor=100301 ok=true rewards=[5521,5522,5523] type=3
[AP-DASH] ui.set rewards=3 slots=3 ids=[5521,5522,5523]
```

Interpretation:

* the two `count=1` calls are the `CanPotentialRandom` checks before the live offer; forcing
  one Dash id kept the room generation check true;
* the live `refresh` produced exactly the three forced ids and the client rendered them in
  the three fixed slots;
* this confirms the whitelist filter can be implemented at the same seam. The production
  implementation should still use the temporary `ActorPotentialPool` swap (§5.1) so the
  vanilla `preLabels`/fallback path survives; the POC replaced the return value directly
  only to make the test unambiguous;
* it does **not** test the AP line set, a 1/2-card layout, or selection of a follow-up such
  as `5529`; those remain implementation/acceptance checks.

## 10. Pitfalls

1. **There is no unlock flag.** Do not look for one in `BaseActorPotentialConf` or the save;
   AP must supply the state.
2. **`MiniPotentialConf` drops `orderId`.** Filter the pool with `ActorPotentialOrderPool`
   or the full conf, not with the sampled object.
3. **`fillDamagePotential` bypasses the pool.** A pool-only filter leaks the damage row.
4. **`preLabels` is not an unlock graph.** 35 refs cross lines; 6 refs are not potential
   ids. Decide the policy and document unreachable rows.
5. **`new` is not a line entry.** The `Random*OrderPotential` methods that use it are dead in
   this build.
6. **The client only sends an index.** Hiding cards post-build is not a gate.
7. **The prefab has three slots.** Do not sample more; handle 1/2 with empty cards and never
   pass 0.
8. **`U.RandomSample` mutates only its filtered copy.** The temporary pool swap is safe, but
   still restore in `finally`.
9. **`CanPotentialRandom` is the room-generation gate.** If the filtered pool is empty, rooms
   and devices must not be created; the existing code already checks it.
10. **Starting `init` rows bypass the offers.** Gate `FesActorUtils.Generate` or accept them.
11. **Other modes share the generator.** Scope the filter to Breed / Co-op Breed if Dead Cell
    or Explore must keep vanilla pools.
12. **The history is not an unlock.** `potentialSelectList` may contain rows from before the
    filter; do not use it as the AP state.
13. **The AP state must reach the server JS env.** The offer generator runs in the server
    model, not the client window; a client-only set is not visible there.
14. **No game-save write is required.** The AP client already persists the item set; write
    only if the project chooses a sidecar for offline/reconnect behavior.

## 11. Evidence

### 11.1 Tables

Extracted read-only from `data/xlsx/*.ab` with UnityPy and decoded with the game's own
protobuf schemas; the English names come from the game's localization tables.

| Table | Used for |
|---|---|
| `BaseActorPotentialConf` | 562 rows, 17 actors, labels/preLabels, orderId lines, `new`, `init`, `isDamageSkill` |
| `ActorActionConf` | root action trees and `relationId` used by the collection UI |
| `PotentialComboConf` | combo rows and hidden-effect counters referenced by `UpdatePotentialRecord` |
| `Localization` | potential and line names; a local name dump was used for this document but is not committed |

### 11.2 Per-actor lines

Format: `orderId = line name (potential count)`. Order `99` is the damage line.

- **Ragna `100101`**: `1=Attack(3)`, `2=Inferno Divider(5)`, `4=Heavy Strike(2)`,
  `7=Carnage Scissors(3)`, `8=Blood Scythe(3)`, `9=Black Onslaught(2)`,
  `10=Devoured by Darkness(2)`, `13=Jump(3)`, `19=Dash(3)`, `20=Dash Attack(3)`,
  `23=Universal Enhancement(3)`, `99=Potential Unleashed(1)`
- **Jin `100201`**: `2=Fubuki /Sekkajin(3)`, `4=Hyouten Danka(4)`,
  `6=Crystal Moonstorm(4)`, `7=Touga Hyoujin(2)`, `8=Hiyoku Getsumei(4)`,
  `9=Kokuujin: Yukikaze(4)`, `10=Rengoku Hyouya(1)`, `13=Jump(2)`, `19=Dash(3)`,
  `23=Universal Enhancement Ⅱ(3)`, `31=Universal Enhancement Ⅰ(3)`, `99=Potential Unleashed(1)`
- **Noel `100301`**: `1=Attack(3)`, `2=Type XIII: Revolver Blast(4)`,
  `8=Quick Reload(3)`, `9=Shroud Fall(3)`, `10=Zero-gun: Sleipnir(2)`, `13=Jump(2)`,
  `19=Dash(4)`, `23=Universal Enhancement(3)`, `31=Zero-gun: Fenrir/Bullet Rain(4)`,
  `99=Potential Unleashed(1)`
- **Rachel `100401`**: `1=Attack(4)`, `2=Tiny Lobelia(3)`, `7=Sword Iris(3)`,
  `8=Tempest Dahlia(2)`, `9=Clownish Calendula(2)`, `13=Jump(4)`, `19=Dash(5)`,
  `21=Ivy Blossom(5)`, `22=George XIII(5)`, `23=Universal Enhancement(4)`,
  `31=Silpheed(4)`, `32=Connecting to Congenital Border(3)`, `99=Potential Unleashed(1)`
- **Taokaka `100501`**: `2=Fervent Kaka Knock!(4)`, `3=Watch your feet!(3)`,
  `4=Heavy Strike(3)`, `7=Spinny-Spinny!(3)`, `8=Falling Cat!(4)`,
  `9=Attack Meow Pow!(3)`, `15=Jump(3)`, `19=Dash(4)`, `21=Dancing Edge(3)`,
  `33=Almost Becoming Two!(3)`, `99=Potential Unleashed(1)`
- **Hakumen `101101`**: `1=Kandachi(3)`, `4=Zantetsu / Kandachi(4)`,
  `7=Kokuujin: Yukikaze(3)`, `9=Kokuujin: Jinrai(1)`, `10=Kokuujin: Shippu(3)`,
  `13=Jump(3)`, `19=Isaha(3)`, `21=Yanagi(4)`, `22=Shiden(4)`,
  `23=Universal Enhancement(2)`, `99=Potential Unleashed(1)`
- **Hazama `101401`**: `1=Vengeful Viper(4)`, `2=Serpent's Snare(3)`,
  `3=Serpent's Snare(1)`, `7=The Serpent's Unholy Wrath(4)`,
  `8=Serpent's Infernal Rapture(3)`, `9=Horde of Hungry Souls(2)`, `13=Jump / Dash(4)`,
  `23=Universal Enhancement(5)`, `31=Ouroboros(5)`, `99=Potential Unleashed(1)`
- **Platinum `101801`**: `1=Fortune Star(2)`, `7=Magical Symphony(2)`, `8=Dream Sally(4)`,
  `9=Cure Dot Typhoon(4)`, `13=Jump(4)`, `19=Dash(4)`, `20=Dash Attack(2)`,
  `31=Precious Rune(5)`, `39=Prismatic Signal(5)`, `99=Potential Unleashed(1)`
- **Bullet `102201`**: `1=Attack(3)`, `4=Piercing Engage(3)`, `7=Cannon Vent Slam(3)`,
  `8=Snap Hands Fist(3)`, `13=Jump(3)`, `19=Dash(3)`, `21=After Burner(3)`,
  `31=Universal Enhancement(3)`, `34=Lock On(3)`, `36=Blast Cartridge(3)`,
  `37=Hard Kill Bringer(2)`, `99=Potential Unleashed(1)`
- **Kokonoe `102501`**: `1=Attack(3)`, `2=Broken Bunker Assault v3.14(4)`, `3=Universal Enhancement(5)`,
  `7=Furious Decimator Avalanche v2.19(4)`, `8=Heaven's Judgement vE.83(4)`,
  `9=Banishing Rays v7.10(3)`, `10=Meteor Carpet Storm vE.24(1)`, `13=Jump(4)`,
  `19=Dash(2)`, `99=Potential Unleashed(1)`
- **Λ-No.11- `102801`**: `1=Attack(3)`, `2=Sword Summoner EX(2)`, `4=Heavy Strike(2)`,
  `7=Sword Summoner EX Elysium(3)`, `8=Luminous Slave EX(4)`, `9=Calamity Sword(2)`,
  `10=Legacy Edge(3)`, `13=Jump(3)`, `19=Dash(2)`, `21=Corsair Sabre(3)`,
  `22=Act Parcer Tri: Cavalier(3)`, `23=Universal Enhancement(4)`, `99=Potential Unleashed(1)`
- **Hibiki `102901`**: `1=Attack(3)`, `2=Double Wing Rapid Cyclone(4)`, `4=Heavy Strike(2)`,
  `7=Oblivion Glaive(3)`, `8=Pulverizing Fin(4)`, `9=Black Thunder: "Ran"(1)`,
  `10=Endlos Lace(4)`, `15=Jump(3)`, `19=Dash(2)`, `21=Dual Wing Double Smash(4)`,
  `22=Staggering Cuts(4)`, `24=Shadow Heel(4)`, `99=Potential Unleashed(1)`
- **Naoto `103101`**: `1=Attack(3)`, `2=Inferno Crusader(4)`, `7=Divine Reaper(3)`,
  `8=Divine Smasher(3)`, `13=Jump(3)`, `19=Dash(4)`, `20=Banishing Fang(3)`,
  `23=Universal Enhancement(3)`, `38=Blood Repulser(3)`, `39=Bloodedge(3)`,
  `99=Potential Unleashed(1)`
- **Es `103401`**: `1=Attack(2)`, `2=Type:Slasher "Mordred"(4)`, `7=Crest Arts(2)`,
  `8=Type:Slasher "Bedivere"(2)`, `13=Jump(2)`, `18=Type:Assaulter "Tristan"(2)`,
  `19=Dash(2)`, `21=Type:Slasher "Gawain"(4)`, `22=Type:Slasher "Galahad"(4)`,
  `23=Universal Enhancement(3)`, `99=Potential Unleashed(1)`
- **Mai `103501`**: `3=Thousand Spears(2)`, `4=Ayanishiki(4)`, `7=Exseal(3)`,
  `8=Maple Gust(2)`, `9=Falling Cherry Blossom Tempest(1)`, `13=Jump(2)`,
  `17=Airborne Attack(4)`, `19=Dash(3)`, `29=Floral Blizzard Blossom(4)`,
  `99=Potential Unleashed(1)`
- **ICEY `103701`**: `1=Attack(4)`, `2=Jump(3)`, `3=Pummel(4)`, `4=Electron Flow(2)`,
  `5=Dance of Death(4)`, `8=Lysis(3)`, `9=Overload(2)`, `10=Dash(3)`,
  `11=Universal Enhancement(4)`, `12=Integration(3)`, `99=Potential Unleashed(1)`
- **The Prisoner `103801`**: `1=Weapon Backpack I(4)`, `7=Skill Backpack I(11)`,
  `13=Jump / Dash(4)`, `23=Mutations(9)`, `39=Backpack II(1)`, `40=Universal Enhancement(3)`,
  `41=Backpack III(1)`, `99=Potential Unleashed(1)`

### 11.3 JS / data index

| Symbol | File |
|---|---|
| `BaseActorPotentialConf`, `OrderPotentialRandomGenerator`, `RandomAllOrderPotential`, `fillDamagePotential`, `UpdatePotential` | `server/module/potential.js` |
| `XlsxUtils.initPotential`, `ActorPotentialPool`, `ActorPotentialOrderPool`, `ActorDamagePotential`, `MiniPotentialConf` | `server/module/xlsxutils.js` |
| `ModelBreedDungeon.refreshPotentialReward`, `CanPotentialRandom`, `selectPotential`, `BreedDungeonGetReward` | `server/model/breeddungeon.js` |
| `FesActorUtils.Generate`, `AddPotential` | `server/module/actor.js` |
| `ModelPlayer.UpdatePotentialRecord`, `GetPotentialRecordCount`, `GetPotentialBlessRecord` | `server/model/player.js` |
| `BattleChoosePotential`, `BattleChoosePotential_Standard`, `BattleChoosePotential_Mobile` | `window/battle/battlechoosepotential*.js` |
| `WidgetPotentialCard` | `widget/widgetpotentialcard.js` |
| `BattleBreedRunBlessShopUtil.InteractBlessShop` | `gameplay/battlebreedrun/battlebreedrunblessshoputil.js` |
| `PageActorPotential`, `DataActorActions` | `window/currentactordetail/pageactorpotential.js`, `window/potential/dataactoraction.js` |
| `PotentialUtil.GetPotentialGroups`, `GetPotentialName`, `GetActionTrees` | `core/potentialutil.js` |
| `PvpPagePotentialSelect` | `window/pvp/prepareuipages/pvppagepotentialselect.js` |
| `BattleDeadCellDropItemMgr`, `BattleDeadCellDropMgr` | `gameplay/battledeadcell/` |
| `BattleIceyUtil.ShowPotentialWindow` | `gameplay/battleicey/battleiceyutil.js` |
| `EBreedDungeonStageSelectRewardType.Potential`, `ERewardLockType`, `ETaskType.GetGeP0PotentialInP1Phase` | `gen/pbdef.js` |
| `BaseActorPotentialConf` raw data and line names | `data/xlsx/baseactorpotentialconf.ab`; local name dump (not committed) |

### 11.4 Runtime evidence

* `BbEePotentialProbe` — throwaway BepInEx plugin, built outside the repository, installed
  for one session and removed afterwards. It only wraps and logs; it did not write save
  data. Log lines are in `BepInEx/LogOutput.log` (`[AP-POT]`).
* Session: one normal Breed run with Noel `100301` to the first potential choice, plus the
  automatic Ragna `100101` self-test. The live offer had `rewards=3`, `slots=3`,
  `locks=[0,0,0]`; the self-test reproduced the `fillDamagePotential` leak.
* `BbEeForceDashPoc` — second throwaway POC, built outside the repository and removed after
  the session. It replaced the Noel sampler result with `[5521,5522,5523]`; the live offer
  logged `rewards=[5521,5522,5523]` and `ui.set ... slots=3 ids=[5521,5522,5523]`. This
  proves the server sampler controls the cards; it is not a whitelist implementation.
* The probe log is reproduced in §9.3; the exact card ids in `ui.refresh` are trigger ids
  (`triggerInfo.id`), not potential ids. The forced-offer log is in §9.5.

## 12. Implementation checklist

1. Keep the AP line set in the AP state (`actorId -> Set<orderId>`), updated on item
   receipts; expose it to the server JS environment.
2. Wrap `OrderPotentialRandomGenerator.prototype.RandomAllOrderPotential` with the temporary
   `ActorPotentialPool` swap; restore in `finally`.
3. Wrap `fillDamagePotential` with the same `isUnlocked` check (damage line `99`).
4. If ICEY/Prisoner `init` rows must be gated, filter them in `FesActorUtils.Generate`.
5. Scope the filter to Breed / Co-op Breed; leave Dead Cell, Explore, PvP and ICEY modes
   alone unless they are in V1 scope.
6. Never pass an empty `rewards` array to `BattleChoosePotential`; rely on
   `CanPotentialRandom`/`refreshPotentialReward === false` and the existing room/device
   fallback.
7. Decide the damage-line policy: 17 extra items or unconditional vanilla filler.
8. Decide the cross-line `preLabels` policy: world-side prerequisite lines, transitive
   closure in the mod, or documented unreachable rows.
9. Keep `UpdatePotentialRecord` and its task/quest side effects; do not use the history as
   the AP state.
10. Acceptance tests on a fresh AP save:
    * a run with no unlocked line generates no potential card and no Skill room/device;
    * with one line item, the first offer contains only rows from that line (plus the
    vanilla damage filler only if its line is unlocked);
    * a forced Noel offer `[5521,5522,5523]` renders three Dash cards (confirmed by the POC,
    §9.5);
    * the offer always has 1–3 cards and the layout shows empty slots correctly;
    * refresh/shop/rest-room offers obey the same filter;
    * a direct `BreedDungeonGetReward` index cannot select a locked row because the server
    list contains only unlocked rows;
    * the character-detail page still shows the full tree unless a separate UI fog patch is
    chosen;
    * ICEY/Prisoner `init` rows behave as decided;
    * an existing save's `potentialSelectList` history does not re-enable locked rows.

## 13. Open questions

1. Granularity is decided: one item per normal line (171). The remaining question is the 17
   damage lines (order `99`): separate items, or leave them as the vanilla filler.
2. Should a line item make the whole line available immediately, or keep the vanilla
   `preLabels` sequence? (Recommendation: keep the sequence.)
3. Are ICEY/Prisoner `init` rows character identity (always on) or AP items?
4. Should the collection/detail UI be fogged too, or is the information leak acceptable?
5. Should Dead Cell / Explore / PvP inherit the AP filter in a later milestone?
