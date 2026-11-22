# Discovery 03 — Character unlocking, persistence and blocking

> Issue: [Magelon-png/BBEeArchipelagoMod#3](https://github.com/Magelon-png/BBEeArchipelagoMod/issues/3)
>
> Goal: learn how character unlocking works so the mod can (a) unlock a character when its
> Archipelago progression item is received, and (b) prevent the game from unlocking a
> character on its own.
>
> Status: **done** — persistence, every write path, the grant API, the block strategy and the
> side effects are documented from the JS dump and the game's protobuf schemas, then verified
> in-game with a throwaway POC on a fresh `Ap/` save (§9). The POC was removed afterwards.

## 0. Answers at a glance

| Question | Answer |
|---|---|
| Where is the "character unlocked" state persisted? | `ModelPlayerNewBaseActorPack.baseActorPack.dict[actorId] = STBaseActor { id, timestamp }` in the save slot. A key **is** ownership (`GetBaseActorCount` = `id.toString() in dict`). `BaseActorConf.unlocked = 1` is a config flag, not ownership. |
| Where does the client read it? | `DB.BaseActor` (a `DataBinding` map of `ResourceData.BaseActor`). It is filled at login by `RC.Init(playerInfo)` and updated afterwards by `RC.UpdateChanges(changePack.list)`. The server model and the client mirror are **two separate states**; updating one does not update the other. |
| What is the natural unlock trigger? | The prep-room hero select → `ClientApiResourceConvert` → `HandleApiResourceConvert.post` → `ResConverter.HandleStateLimitConvert` → `CostResource(370, targetId, cost)` + `AddResource(370, targetId, BaseActor)`. It costs `Item 4001` ×1, or `4091` (ICEY) / `4092` (The Prisoner). There is no story/zone/quest character unlock. |
| Why is it not enough to own a token? | Nothing else is checked: the server handler does no ownership/DLC check, and `BreedDungeonEnter` only checks the actor's DLC `contentTag`. The client `DB.BaseActor` + hero-select UI is the only ownership gate. |
| Can an unlock be granted programmatically? | **Yes.** `ModelPlayer.AddResource(reason, param, STResource{type: BaseActor, id, count: 1})` runs the exact vanilla unlock (`BaseActorResourceHandler` → `ChangeBaseActor`, with all side effects). Before login it is included in the login response; after login the returned change pack must be applied with `RC.UpdateChanges(list)`. |
| What is the cleanest way to suppress the natural unlock? | Block `HandleApiResourceConvert.prototype.post` for character rows (authoritative; no cost, no grant) **and** drop `BaseActor` grants in a `ModelPlayer.AddResource` firewall unless the AP grant path set an allow flag. Keep `CostResource` and `CheckActor`'s revoke branch untouched. The token firewall and login cleanup come from discovery 05. |
| Side effects beyond "selectable"? | `ChangeBaseActor` creates the `STBaseActor`, fires `TaskUtil.CheckTask(GetMbaseActor)`, `TaskUtil.CheckTask(UnlockP0BaseActor, actorId)` and `QuestUtil.CheckTarget(UnlockMbaseActor, 1)`, then re-derives avatar/skin and music unlocks. On PC the observable side effects are task 3059 (ICEY linkage achievement), Platinum's `BASEACTORUNLOCK_PT` avatar/skin, and the 5/8 non-special-actor music tracks. The `UnlockMbaseActor` quest is Mobile-only. |
| Are potential lines unlockable the same way? | **No.** Potentials have no persistent unlock state. The offer pool is the static `BaseActorPotentialConf`, filtered per run by the run's own labels. The only persistent structure is a per-actor "ever obtained" history (`potentialSelectList`) used for UI history and completion tasks. |

**Recommendation:** keep the AP save character-empty, block the conversion at the server
handler, firewall every `BaseActor` grant except the mod's own, and grant characters only
from received items with the vanilla `AddResource`/`ChangeBaseActor` path. The runtime POC
proved all four steps on one fresh save (§9).

## 1. Relationship to discovery 05 (avoiding duplicated data)

Discovery 05 already established the **starting state**: a fresh PC save owns no character,
the tutorial Hibiki is a fixed scripted hero, the "1 token" is quest 1's `Item 4001`, and
installed DLC characters are auto-granted by `CheckActor`. It also proposed the
`AddResource` firewall shape. Those results are **not repeated here**; this document covers
the other half of the task:

* the persistence model (server pack, client mirror, per-actor counters, history records),
* the complete inventory of `BaseActor` write paths,
* the exact conversion flow and its `ResourceConvertConf` rows,
* the programmatic grant API and its two seams (login vs post-login),
* the suppression strategy at the handler **and** at `AddResource`,
* the side effects of an unlock (tasks, quests, skins, music),
* a scoped treatment of potential lines.

Where this document and 05 overlap, 05 is the source for the starting-state facts and this
document is the source for the unlock mechanics. Discovery 19 owns the run/boot writes,
discovery 21 owns DLC entitlement.

## 2. Persistence model

### 2.1 Server model

`ModelPlayer` is a `DataSaveWrapper`. `Login()` starts with `BuildSplitStruct()`, which moves
the legacy `ModelPlayer` fields into dedicated split models and nulls the originals:

```js
BuildSplitStruct() {
    if (!ModelPlayerNewBaseActorPack.Instance.Data.baseActorPack) {
        ModelPlayerNewBaseActorPack.Instance.BuildBaseActorPack(this.data.baseActorPack);
        this.data.baseActorPack = null;
    }
    ... // itemPack, currencyPack, dungeonInfo, skinPack, extraState, ... same pattern
}
```

The ownership state therefore lives in one save model:

| Layer | Type | Content |
|---|---|---|
| Save model | `ModelPlayerNewBaseActorPack` | `STPlayerNewBaseActorPack` |
| Pack | `baseActorPack` | `STBaseActorPack { dict: { [actorId: string]: STBaseActor } }` |
| Entry | `STBaseActor` | `{ id: number, timestamp: number }` |

The saved slot decodes exactly like that (verified on `Ap/Save/1`, §9.4):

```json
{ "baseActorPack": { "dict": {
  "100101": { "id": 100101, "timestamp": 1795379071 },
  "103701": { "id": 103701, "timestamp": 1795379071 }
} } }
```

Ownership tests are string-keyed:

```js
GetBaseActorCount(actorId) {
    return actorId.toString() in this.baseActorPack.dict ? 1 : 0;
}
GetOwnBaseActorCount(excludeSpecial = false) {
    // counts keys, optionally skipping BaseActorConf.special actors
}
```

`timestamp` is `Number(NOAH.GameTime.utc)` at the moment `ChangeBaseActor` creates the
entry. It is cosmetic (used for the "new character" tag) and is not an unlock gate.

### 2.2 Client mirror

The UI never reads the server model. It reads `DB.BaseActor`:

| Moment | Code | Effect |
|---|---|---|
| Login response | `window/login.js` → `RC.Init(playerInfo)` → for each `<type>Pack` field, `Init()`/`Update(Object.values(dict))` | builds `DB.BaseActor` from `playerInfo.baseActorPack` |
| Any later change | `RC.UpdateChanges(changePack.list)` | creates/updates `DB.BaseActor` from the `resEx.payload.baseActor` entries |
| Hero-select seed | `ActorUtil.GetListSeedHero()` | `DB.BaseActor.GetData(id) == null` → `fake = true`; otherwise `fake = false`; also sets `dlc` and `serverLock` from `BaseActorConf.unlockType` |

This split is the single most important implementation trap: **a server-side grant is not
visible to the UI until the change pack is applied**. The runtime POC reproduced it: after a
direct handler call the server pack contained `100101` while `DB.BaseActor` still had 3
entries and `fake100101=fake` (§9.2 A). The vanilla UI works because
`onUnlockClick_DefaultPC` applies the response itself:

```js
t = await this.Request(ClientApiResourceConvert.ApiResourceConvert).PostAsync({ targetId, num: 1 });
RC.UpdateChanges(t.res.resChange.list);
```

### 2.3 Per-actor state that is not ownership

| Field | Where | Meaning | Gate for characters? |
|---|---|---|---|
| `extraState.resConvertState[actorId].callNum` | `ModelPlayerNewExtraState` | number of paid conversions for a `StateLimit` row (`Get/AddLimitResourceConvertCount`) | only for the vanilla conversion (the `maxConvertNum` check); the AP grant bypasses it |
| `dungeonInfo.record.potentialSelectList[actorId].list` | `ModelPlayerNewDungeonInfo` | every potential ever selected with that actor (UI history, completion tasks) | no |
| `profile.actorSkinMap` / `skinPack` / `avatarPack` | split packs | skins and avatars | no |
| `fesActorPack` | split pack | run actors, scores, per-run potentials | no |

Nothing deletes the per-actor records when an actor is removed. The only cleanup associated
with an actor is the run clear in `CheckActor`'s revoke branch (discovery 21).

### 2.4 The character table (17 PC actors)

Decoded from `data/xlsx/baseactorconf.ab` with the game's protobuf schema:

| `actorId` | Name | `unlockType` | `special` | Conversion cost |
|---|---|---|---|---|
| `100101` | Ragna | None | no | `4001` ×1 |
| `100201` | Jin | None | no | `4001` ×1 |
| `100301` | Noel | None | no | `4001` ×1 |
| `100401` | Rachel | **Dlc** (`DLC_RC`, Steam `3085820`) | no | `4001` ×1 |
| `100501` | Taokaka | None | no | `4001` ×1 |
| `101101` | Hakumen | None | no | `4001` ×1 |
| `101401` | Hazama | **Dlc** (`DLC_HZ`, Steam `3422870`) | no | `4001` ×1 |
| `101801` | Platinum | None | no | `4001` ×1 |
| `102201` | Bullet | **Dlc** (`DLC_BL`, Steam `3681910`) | no | `4001` ×1 |
| `102501` | Kokonoe | None | no | `4001` ×1 |
| `102801` | RM | None | no | `4001` ×1 |
| `102901` | Hibiki | None | no | `4001` ×1 |
| `103101` | Naoto | **Dlc** (`DLC_NT`, Steam `4212180`) | no | `4001` ×1 |
| `103401` | ES | None | no | `4001` ×1 |
| `103501` | Mai | None | no | `4001` ×1 |
| `103701` | ICEY | **Server** | **yes** | `4091` ×1 |
| `103801` | The Prisoner | **Server** | **yes** | `4092` ×1 |

All 17 rows have `unlocked = 1` (the config-level "this actor can be unlocked" flag) and
`contentTag = ["BASE_NOT_INIT"]` except the DLC actors, whose tag list also contains
`XBOXPC_Phy_BASE_NOT_INIT`, `MOBILE_Phy_BASE_NOT_INIT`, `CONSOLE_Phy_BASE_NOT_INIT` and the
`DLC_*` tag. `BaseActorConf.needInit` is **false for all 17**; the `needInit` used by
`CheckActor` comes from the content-tag row in `ContentUnlockConf`, not from this table.

`ContentUnlockConf` confirms why non-DLC actors are never auto-granted: `BASE_NOT_INIT` is a
`Platform(Pc)` condition with no `needInit`, while `DLC_*` rows are
`Platform(Pc) + Macro(USING_STEAM) + Dlc(<steamId>)` with `needInit = true`.

## 3. Every `BaseActor` write path

`EResourceType.BaseActor = 20`. Every grant funnels through
`ModelPlayer.AddResource` → `ResourceAPI.changeResource` → `BaseActorResourceHandler` →
`ModelPlayer.ChangeBaseActor`. The paths differ only in **who** calls it and with which
reason:

| Path | Call | Reason | PC-reachable | Nature |
|---|---|---|---|---|
| `ModelPlayer.CheckActor` | `AddResource(PlayerInitialize, 0, BaseActor)` when the content tag is unlocked and `needInit` | `10` | **yes** | auto-grant installed DLC at every login (discovery 05/21) |
| `HandleApiResourceConvert.post` | `CostResource(ResourceConvert, targetId, cost)` then `AddResource(ResourceConvert, targetId, res)` | `370` | **yes** | **the only player-facing unlock** (hero select) |
| AP starting-character grant (#5) | `Login` postfix `AddResource(Gm, 0, BaseActor)` | `1` | mod | one character at login |
| AP item grant (#3) | item receipt `AddResource(<reason>, 0, BaseActor)` | mod | mod | one character per AP item |
| `ModelPlayer.HandleGMAddResEvent` | `PaidActor` branch writes `DB.BaseActor` **directly** (no `AddResource`) + `CheckAvatarSkinRecord()` | — | debug | client-only, not persisted; GM console |
| `HandleApiRemoteUnlockBaseActor.postAsync` | `AddResource(RemoteServer, 0, BaseActor)` after a remote purchase | `720` | mobile/remote | paid actor through the remote service |
| `ModelPlayer.InitRemoteData` | `UpdateResource(BaseActor, map from PLAYER_DATA_ACTOR_UNLOCK)` | `10` | mobile | re-applies locally cached paid actors at login |
| `ModelBreedDungeon.SkipTo*` / `Finish` | `AddResource(Gm, 0, BaseActor)` if the actor is missing | `1` | debug | GM skip helpers |
| `ModelPlayer.ChangeBaseActor` | the shared implementation | caller | internal | creates/deletes `STBaseActor`, fires side effects |

There is **no** quest, task, story or zone path that grants a `BaseActor`. `QuestConf` and
`TaskConf` only grant the token (`4001`/`4091`/`4092`) or trigger the unlock, never the actor
itself.

## 4. The natural unlock: conversion

### 4.1 The flow

1. The hero-select window calls `BattlePrepareUtil.GetBaseActorUnlockState(actorId)`:
   `locked = DB.BaseActor.GetData(actorId) == null`; `lockByDlc = unlockType == Dlc`;
   `reqDecoderId/Count` come from `ResourceConvertConf.cost[0]`.
2. `CheckCanUnlock` / `CheckHeroCanUnlock` require `BaseActorConf.unlocked != 0`, `locked`,
   not `lockByDlc`, and enough tokens.
3. `OnUnlockClick` → `onUnlockClick_DefaultPC` posts `ClientApiResourceConvert` with
   `{ targetId: actorId, num: 1 }`.
4. `HandleApiResourceConvert.post` loads `Xlsx.ResourceConvertConf.Get(targetId)`, switches on
   `convertType`, and calls one of `ResConverter.HandleNormalConvert`,
   `HandleStateLimitConvert`, `HandleProbabilityConvert`.
5. If a result and a cost exist and `EnoughResource(...cost)`, it calls
   `CostResource(ResourceConvert, targetId, ...cost)` and
   `AddResource(ResourceConvert, targetId, ...res)`, copies `GetChangePack()` into the
   response, and saves (`Views.MakeResponse` → `TsDataSaveManager.Instance.SaveData`).
6. The UI applies `t.res.resChange.list` with `RC.UpdateChanges`, then plays the unlock
   animation.

All 17 character rows are `convertType = StateLimit`:

```json
{
  "id": 102901,
  "convertType": "StateLimit",
  "cost": [{ "type": "Item", "id": 4001, "count": 1 }],
  "limitConvert": {
    "res": [{ "res": { "type": "BaseActor", "id": 102901, "count": 1 },
              "maxConvertNum": 1, "costCount": [1] }]
  }
}
```

`HandleStateLimitConvert` refuses when `callNum + num > maxConvertNum`, so each character can
be bought once. The counter is `extraState.resConvertState[id].callNum` and is persisted
(§9.4: `{"100101":{"callNum":1}}`). `HandleApiResourceConvertStatus.post` exposes the same
check to the UI (`ok = callNum < maxConvertNum`). The conversion is the only place where the
`4001/4091/4092` economy meets the character model.

`ResourceConvertConf` has 467 rows; exactly 17 have a `BaseActor` result. A block keyed on the
**result type** is therefore precise and does not disturb currency/avatar/skin conversions.

### 4.2 Why blocking the UI is not enough

* `HandleApiResourceConvert.post` itself performs no ownership or DLC check; it trusts the
  table and the resources. A direct request unlocks anybody (discovery 21 §4.4).
* `HandleApiRemoteUnlockBaseActor` and `CheckActor` grant `BaseActor` **without** the
  conversion table at all.
* `HandleGMAddResEvent` edits `DB.BaseActor` directly for a paid actor (debug path).
* `ModelBreedDungeon.BreedDungeonEnter` only checks the DLC `contentTag`, not ownership
  (discovery 05 §2.5), so a granted actor is immediately usable.

The only robust choke point is the server handler plus `AddResource`.

## 5. The grant API

### 5.1 The call

`ChangeBaseActor` is the implementation behind the `BaseActorResourceHandler`:

```js
ChangeBaseActor(actorId, count, param) {
    const conf = Xlsx.BaseActorConf.Get(actorId);
    if (!conf) return { delta: 0 };
    let entry, delta = 0;
    if (actorId in this.baseActorPack.dict) {
        entry = this.baseActorPack.dict[actorId];
    } else {
        // mobile special-actor bookkeeping omitted
        entry = new STBaseActor({ id: actorId, timestamp: Number(NOAH.GameTime.utc) });
        this.baseActorPack.dict[actorId] = entry;
        count--;
        delta = 1;
        TaskUtil.CheckTask(ETaskScope.All, ETaskType.GetMbaseActor, 1);
        TaskUtil.CheckTask(ETaskScope.All, ETaskType.UnlockP0BaseActor, 1, actorId);
        QuestUtil.CheckTarget(EQuestTargetType.UnlockMbaseActor, 1);
        this.CheckAvatarSkinRecord();
        this.CheckMusicPlayerStatus();
    }
    if (count > 0) {
        // conf.transfer resources, scaled by count, reason BaseActorTransfer (100)
    } else if (count < 0) {
        delete this.baseActorPack.dict[actorId];
        delta = -1;
    }
    return { delta, baseActor: entry };
}
```

So the correct programmatic unlock is the public resource API, not a direct dict write:

```js
const P = require('Gen/pbdef');
const { ModelPlayer } = require('Server/Model/Player');
const { RC } = require('Core/ResourceChange');

const mp = ModelPlayer.Instance;
if (mp.GetBaseActorCount(actorId) === 0) {
    globalThis.__apActorGrant = true;                 // firewall allow flag
    try {
        mp.AddResource(P.EResourceChangeReason.Gm, actorId, new P.STResource({
            type: P.EResourceType.BaseActor,
            id: actorId,
            count: 1
        }));
        const pack = mp.GetChangePack();              // drains the change list
        if (pack.list.length) RC.UpdateChanges(pack.list);
    } finally {
        globalThis.__apActorGrant = false;
    }
}
```

### 5.2 The two seams

| Seam | What to do | Why |
|---|---|---|
| At `ModelPlayer.Login` (postfix) | `AddResource` only. Do **not** call `RC.UpdateChanges`. | `HandleApiPlayerLogin.post` calls `Login()` and then `BuildResponse`, which copies the split packs into the login response; `RC.Init` applies them on the client. Applying them again would double-apply. This is the `starting_character` seam (discovery 05 §4.3). |
| After login (item receipt / any time) | `AddResource`, then `GetChangePack()` + `RC.UpdateChanges(list)`. | The server model changes but the client mirror does not; the hero select reads `DB.BaseActor`. This is the AP item seam. |

`GetChangePack()` calls `fillChangePack()`, which **resets** the change list after converting
it. Call it once per grant batch and reuse the returned list. `AddResource` itself returns the
live `ResourceChange` objects; those are not the wire `STResourceChg` shape that
`RC.UpdateChanges` expects (`resEx.res` + `resEx.payload`), so do not pass the return value
directly.

### 5.3 Rules for the AP grant path

* **Idempotency:** check `GetBaseActorCount(actorId) === 0` first. A duplicate grant is
  harmless server-side (`ChangeBaseActor` takes the existing entry, `delta = 0`, no side
  effects) but it still produces a change entry and animates the UI.
* **Duplicate characters:** no character has a `transfer` list in this build, so a second
  copy grants nothing. The AP layer should never send a duplicate character item anyway.
* **DLC characters:** check `SdkManager.IsDlcInstalled(U.GetActorDLCId(actorId))` before
  granting (discovery 21). The game will revoke an owned DLC actor whose pack is missing at
  the next `CheckActor`, and run entry returns `EErrorCode.Dlclimit = 650`.
* **Special actors:** ICEY `103701` and The Prisoner `103801` have `special = true`; they are
  excluded from `GetOwnBaseActorCount(true)`, so they do not count toward the 5/8 music
  thresholds. They can still be granted like any other actor.
* **No `PlayerInitialize` reason:** if the firewall from discovery 05 is installed, that
  reason is filtered. Use a dedicated flag (recommended) or a reason the firewall allows.
* **UI refresh:** `DB.BaseActor` notifies its listeners, so an open hero-select list updates
  its data; the window does not necessarily rebuild the row states until it is reopened.
  The actor is selectable on the next prep-room entry.

## 6. Suppressing the natural unlock

The recommended design is layered. Each layer is independently sufficient for one class of
path; together they close the whole table in §3.

### 6.1 Layer 1 — block the conversion handler (authoritative)

```js
const X = require('Gen/Xlsx').Xlsx;
const Views = require('Server/Views/ViewBase').Views;
const { HandleApiResourceConvert } = require('Server/Views/ResConverter');

const origPost = HandleApiResourceConvert.prototype.post;
HandleApiResourceConvert.prototype.post = function (req) {
    const conf = req && X.ResourceConvertConf.Get(req.targetId);
    const results = conf
        ? [...(conf.res || []).map(r => r.res), ...((conf.limitConvert && conf.limitConvert.res) || []).map(r => r.res)]
        : [];
    if (results.some(r => r && r.type === P.EResourceType.BaseActor)) {
        return Views.MakeResponseScrollOrigin(
            P.EErrorCode.PlayerResourceNotEnough,
            'AP: character unlocks are item-controlled');
    }
    return origPost.apply(this, arguments);
};
```

Why here:

* it runs **before** `CostResource`, so the token is not consumed;
* it runs **before** `AddResource`, so no `ChangeBaseActor` side effect fires;
* it is the same seam for every platform's UI, and a direct request is rejected too.

Returning an error (rather than an empty result) keeps the client UI in its normal failure
path and does not corrupt the change pack. The runtime POC logged
`block-convert:102901` and `B convert 102901 err=err` with the token still at 1 (§9.2 B).

For UI polish, also wrap `HandleApiResourceConvertStatus.prototype.post` so `ok` is false for
character rows; the unlock button then looks unavailable instead of failing on click.

### 6.2 Layer 2 — `AddResource` firewall

Block every `BaseActor` grant unless the AP grant path set an allow flag:

```js
const mp = ModelPlayer.prototype;
const origAdd = mp.AddResource;
mp.AddResource = function (reason, reasonParam) {
    const kept = [];
    for (const r of Array.prototype.slice.call(arguments, 2)) {
        if (!r) continue;
        if (r.type === P.EResourceType.BaseActor && !globalThis.__apActorGrant) {
            log('drop-actor-grant:' + r.id + ':reason=' + reason);
            continue;
        }
        kept.push(r);
    }
    if (!kept.length) return [];
    return origAdd.apply(this, [reason, reasonParam].concat(kept));
};
```

This covers:

* `CheckActor`'s installed-DLC auto-grant (`PlayerInitialize`);
* `HandleApiRemoteUnlockBaseActor` (`RemoteServer`);
* `ModelBreedDungeon.SkipTo*` debug grants (`Gm`);
* any future path that grants a character.

What it must **not** break:

* `CostResource` is a separate method; removals and legitimate costs still work.
* `CheckActor`'s revoke branch (`delete baseActorPack.dict[...]` and run clear) is untouched.
* `ChangeBaseActor`'s `transfer` branch calls `ResourceAPI.Instance.AddResource` **directly**,
  bypassing `ModelPlayer.AddResource`. All 17 actors have an empty `transfer` list in this
  build, so it is moot; a future table change would not be filtered by this firewall.
* The AP grant sets `globalThis.__apActorGrant` around the call (including
  `CheckAvatarSkinRecord`/`CheckMusicPlayerStatus`, which nest `AddResource` calls for
  avatars/skins/music — those are typed `Avatar`/`Skin`/`Music`, not `BaseActor`, so the
  flag does not need to cover them).

The discovery 05 firewall (drop `BaseActor` + `PlayerInitialize` and `Item 4001/4091/4092`)
is a narrower version of the same idea. If both are installed, the union is: the 05 rules
stay, and the new rule adds every non-AP `BaseActor` grant.

### 6.3 Layer 3 — token firewall and login cleanup (discovery 05)

The conversion block alone stops the hero-select path, but the token economy is the reason
the path exists. Keep discovery 05's rules:

* drop `Item 4001/4091/4092` grants from any source in `AddResource`;
* clear existing entries at `ModelPlayer.Login` (quest 1's reward arrives after login, so a
  save-creation cleanup is not enough);
* do not model the tokens as AP items (discovery 19/23).

### 6.4 Layer 4 — DLC entitlement (discovery 21)

* Do not grant an AP DLC character whose pack is not installed; block the seed at connect.
* Keep `CheckActor`'s revoke branch.
* `BreedDungeonEnter` rejects a locked actor with `EErrorCode.Dlclimit = 650`; this is the
  server-side safety net if a DLC actor slips through.

### 6.5 What not to do

* **Do not block the UI only.** `CheckCanUnlock` is a display helper; the server handler is
  reachable directly.
* **Do not delete actors after `CheckActor`.** The grant already fired `ChangeBaseActor`
  side effects (tasks, quest target, skin/music re-derivation). Filter before the handler.
* **Do not block `CostResource`.** The conversion block already prevents the cost; a blanket
  cost block would break shops, plot composition, crystal upgrades, etc.
* **Do not replace `ChangeBaseActor`.** The mod's grants should use the vanilla path so the
  normal side effects happen.
* **Do not rely on the state limit.** `extraState.resConvertState` is persisted and would
  refuse a second conversion anyway, but the AP save starts with a clean counter.

## 7. Side effects of an unlock

`ChangeBaseActor`'s new-actor branch runs four side-effect calls. Their PC effect was checked
against the tables and the runtime POC:

| Side effect | Data | PC result | Action for the mod |
|---|---|---|---|
| `TaskUtil.CheckTask(All, GetMbaseActor, 1)` | `TaskConf` rows of type `GetMbaseActor` | **0 rows** in the PC table → no-op | none |
| `TaskUtil.CheckTask(All, UnlockP0BaseActor, 1, actorId)` | task `3059` (param `103701`, `achievementType = Linkage`, no reward) | POC: state `1 → 2` (Finished) when ICEY is granted; `CheckTask` syncs the platform achievement | acceptable; suppress only if the world wants AP-controlled achievements |
| `QuestUtil.CheckTarget(UnlockMbaseActor, 1)` | quest `1006` (target `UnlockMbaseActor` ×5, `platform = Mobile`, reward 1000 currency) | PC quests are filtered by `platform == Pc`, so no PC quest matches → no-op | none on PC |
| `CheckAvatarSkinRecord()` | `SkinUnlockConf` rows whose `contentTag` unlocks; PC-relevant: `BASEACTORUNLOCK_PT` for Platinum `101801` (`needInit = true`, condition `BaseActorUnlock(101801)`) | owning Platinum grants avatar `11001` + skin `101801070` at the grant/login | expected; these are Platinum's own extras |
| `CheckMusicPlayerStatus()` | `MusicConf` rows: 4 `UnlockActor` tracks (`90021/90022` at 5 non-special actors, `90023/90024` at 8; each row also carries a `DLC_MusicB` content tag, which is an alternative unlock) | the POC had 4 owned non-special actors → `music-before = 40`, `music-after = 40` | expected; the AP character count can unlock music earlier than vanilla |

Notes:

* The `ChangeBaseActor` calls run for **any** new actor, including an AP grant. That is
  correct: the player should get the same side effects as a vanilla unlock.
* The `unlockType`-based helpers `CheckAvatarSkinRecordWithBaseActorUnlock`,
  `...WithBaseActorUnlockCount` and `...WithDLC` exist but are **never called** in this
  build; PC goes through content tags. Do not write a suppression rule around them.
* DLC characters also trigger `CheckActor`'s revoke logic if their pack disappears, which
  clears the active Breed/Explore/Boss Rush run (discovery 21).
* The unlock does **not** grant a token, a skin outside the content-tag rules, a potential,
  or a run record.

## 8. Potential lines (scoped)

V1 also says "only character and potential lines are random, unlocked through progression
items". Potentials behave differently from characters and need their own implementation
issue.

### 8.1 There is no persistent potential unlock

| Fact | Evidence |
|---|---|
| The pool is the static `BaseActorPotentialConf` (`valid`, `label`, `preLabels`, `orderId`, `isDamageSkill`, `new`). | `XlsxUtils.InitXlsxUtilsCache` → `initPotential()` |
| Offers are filtered **per run**: `_currentPotential` is the run's `FesActor.potentials`, `_ownLabels` is the current offer's labels, plus `potentialNotOccur`, `PotentialRandomLimitConf` and refresh records. | `OrderPotentialRandomGenerator` in `Server/Module/Potential` |
| The offer list is rebuilt on selection/refresh by `ModelBreedDungeon.refreshPotentialReward()` → `RandomAllOrderPotential(...)`. | `server/model/breeddungeon.js` |
| The only persistent structure is `dungeonInfo.record.potentialSelectList[actorId].list`, written by `UpdatePotentialRecord(ids, actorId)`. It is an "ever obtained" record used for the UI history and completion tasks, **not** an offer filter. | `server/model/player.js` |
| A potential is granted inside a run with `FesActorUtils.AddPotential(fesActor, potential)` + `potentialRandomGenerator.UpdatePotential(potential)` + `UpdatePotentialRecord(...)`; this fires `GetMpotential` quest progress and several completion tasks. | `breeddungeon.js` select/reward path |

`BaseActorPotentialConf.unlockTotalCount` exists in the schema but has **no reader** in the
JS dump; it is not a current unlock mechanism.

### 8.2 What an AP potential item can control

The AP item cannot be "redeemed" like a character; there is no unlock flag to set. The
practical options are:

1. **Offer-pool interception (recommended).** Wrap `OrderPotentialRandomGenerator.prototype
   .RandomAllOrderPotential` (and the order variants used by the room reward) and restrict
   the candidate ids to the potential lines the AP state has received. The AP world sends
   potential items; the mod keeps a set and filters the candidates before the random sample.
2. **Direct grant at run start / on receipt in a run.** Add the received potential to the
   current `FesActor` with `FesActorUtils.AddPotential` and mark it through
   `UpdatePotentialRecord`. This bypasses the offer UI and is only sensible while a run is
   active.
3. **Do nothing at the item layer:** treat potential lines as part of the character's kit
   and randomize only which characters can be played. This is the smallest V1 scope, but it
   does not satisfy "potential lines are random items".

Whichever option is chosen, the mod must also accept the side effects of `UpdatePotentialRecord`
(`TotalGetMdifferentPotential` quest progress, hidden-effect combos, `CompleteMpotentialHiddenEffect`
task/quest counters) or explicitly skip them.

### 8.3 Cross-issue

Record this as a separate implementation issue; do not block #3 on it. Discovery 19 already
established that the potential offer pool has no story/account unlock state, which is the
premise this section confirms.

## 9. Runtime verification (POC)

### 9.1 Method

A throwaway `BbEeCharacterUnlockPoc` (built outside the repo, removed after the session):

1. enabled the `Ap/` save namespace from discovery 06, so the run used a fresh AP save and
   the vanilla `Save/` tree was untouched;
2. installed one idempotent JS probe in every Puerts environment that exposes `require`:
   * a toggleable `HandleApiResourceConvert.post` block (the §6.1 hook);
   * the tutorial skip from discovery 04 (so the lobby is reached without the scripted battle);
   * a one-shot self-test at the `GuideManager.GetStatusFromServer` postfix — after
     `RC.Init` and the guide status, before the lobby gate;
3. the self-test ran four scenarios on the same save:
   * **A** vanilla conversion of `100101` (Ragna), block **off**;
   * **B** vanilla conversion of `102901` (Hibiki), block **on**;
   * **C** AP-style grant of `103701` (ICEY) with `AddResource(Gm)` + `GetChangePack` +
     `RC.UpdateChanges`;
   * **D** duplicate grant of `103701`;
   * **E** `ActorUtil.GetListSeedHero()` view.

The old #5 `Ap/` tree had already been moved aside, so this was a new save. The test tree is
now `Ap.issue3-test-20261122`. The plugin DLL was removed from `BepInEx/plugins` afterwards.

### 9.2 Log evidence

```text
[AP-UNLOCK] env 0: state done=1|installed=convert-block,tutorial|log=
  tutorial-skip,
  start owned=100401,101401,102201 db=3 token=0 convert-conf=1/10:4001/1,
  fake-before 100101=fake 102901=fake,
  A token-before=1,
  A convert 100101 ok,
  A owned=100101,100401,101401,102201 db=3 token-after=0 fake100101=fake limit-count=1,
  B token-before=1,
  block-convert:102901,
  B convert 102901 err=err,
  B owned-before=100101,100401,101401,102201 owned-after=100101,100401,101401,102201
    db=3 token-after=1,
  C task3059-before=1 music-before=40,
  C grant 103701 deltas=20:103701:1,
  C owned=100101,100401,101401,102201,103701 db=4 fake103701=owned
    task3059-after=2 music-after=40,
  D duplicate 103701 deltas=20:103701:0,
  D owned=100101,100401,101401,102201,103701 count103701=1,
  E selectable=100401,101401,103701,102201
    locked=102901,100101,100301,102801,103401,100501,100201,102501,101101,103501,103801,103101,101801,
  F run-initialized=false actorId=0
```

Interpretation:

| Line | Meaning |
|---|---|
| `owned=100401,101401,102201` at start | `CheckActor` auto-granted the installed DLC characters (this POC did **not** install the #5 firewall, so the natural DLC leak is visible; discovery 05 suppresses it) |
| `db=3` | the client mirror matches the server pack at login |
| `convert-conf=1/10:4001/1` | runtime read of `ResourceConvertConf.Get(100101)`: `StateLimit`, cost `Item 4001` ×1, `maxConvertNum = 1` |
| **A** `convert 100101 ok`, `owned` includes `100101`, `db=3`, `fake100101=fake` | the handler unlocked server-side **without** the client mirror; the server model and `DB.BaseActor` are independent. `limit-count=1` is the persisted `resConvertState` entry |
| **B** `block-convert:102901`, `err=err`, owned unchanged, `token-after=1` | the block rejects before cost and grant; the token is not consumed |
| **C** `deltas=20:103701:1` (`20` = `BaseActor`), `db=4`, `fake103701=owned` | `AddResource` + `GetChangePack` + `RC.UpdateChanges` is the correct AP grant |
| **C** `task3059-before=1`, `after=2` | ICEY's `UnlockP0BaseActor` linkage achievement task advanced; no reward row |
| **C** `music-before=40`, `after=40` | 4 owned non-special actors; the 5/8 thresholds are not reached (ICEY is `special`) |
| **D** `deltas=20:103701:0`, `count103701=1` | a duplicate grant is a no-op: no second entry, no transfer resource (no actor has a `transfer` list) |
| **E** `selectable=100401,101401,103701,102201` | the client selectable set is exactly `DB.BaseActor`; `100101` is locked on the client despite being in the server pack (the A-scenario divergence) |
| **F** `run-initialized=false` | no run was started; `BreedDungeonEnter` was not exercised |

### 9.3 What the runtime confirmed that static reading alone did not

1. **The server/client split is real and observable.** A vanilla handler call unlocks
   server-side but leaves the hero select unchanged until `RC.UpdateChanges` runs. The
   vanilla UI does that; the mod must do it explicitly for post-login grants.
2. **The block returns a normal error and cannot be bypassed by the UI check.** The direct
   handler call was refused, no cost was paid, no actor appeared.
3. **ICEY's linkage task is a genuine side effect** of a programmatic grant (state `1 → 2`),
   even though no reward row exists.
4. **Duplicates are already idempotent server-side** (`delta = 0`), so the AP layer only
   needs its own dedupe for UI noise.
5. **`GetChangePack().list` is exactly what `RC.UpdateChanges` consumes**; the returned value
   of `AddResource` is not.

### 9.4 Persisted save

`Ap/Save/1` (4220 bytes on disk) was LZ4-decoded and protobuf-decoded after the session:

| Model / field | Value |
|---|---|
| `ModelPlayerNewBaseActorPack.baseActorPack.dict` | `100101`, `100401`, `101401`, `102201`, `103701` |
| `ModelPlayerNewItemPack.itemPack` | `{ 4001: 1 }` (the A conversion consumed one, B added one and was blocked) |
| `ModelPlayerNewExtraState.extraState.resConvertState` | `{ "100101": { "callNum": 1 } }` |
| `ModelTutorial.tutorialSteps.GuideNewbie` | `1` |
| `ModelQuest.quests[1]` | `state = Finished`, progress 1 (the intro hand-in; this POC did not install the #5 token firewall) |
| Run state | no run (`ModelBreedDungeon` empty) |

The vanilla `Save/1` (11,398 bytes) and `Save/2` (4,457 bytes) kept their original timestamps;
only the `Ap/` tree was written. The DLC actors are in the pack because #5's firewall was not
part of this POC; the AP-only save from #5 owns only the AP character.

### 9.5 Not verified

* A real UI click on the unlock button (the POC called the server handler directly; the UI
  path only adds `RC.UpdateChanges` afterwards).
* Granting a DLC character as an AP item (the POC granted ICEY, non-DLC).
* The 5/8 music thresholds crossing at runtime (only reasoned from `MusicConf` and the count).
* Platinum's `BASEACTORUNLOCK_PT` avatar/skin at runtime (reasoned from `ContentUnlockConf`
  and `SkinUnlockConf`).
* Platform paths other than Steam PC (remote unlock, mobile `InitRemoteData`, Taptap/Ohos).
* The AP item receipt path itself (no AP client in this repository yet, #22).
* Potential-line item delivery (no implementation; §8 is a design note).

## 10. Pitfalls

1. **Server model ≠ client mirror.** `AddResource` changes
   `ModelPlayerNewBaseActorPack.baseActorPack.dict`; the UI reads `DB.BaseActor`. Apply
   `RC.UpdateChanges` for post-login grants; at login the response does it.
2. **`GetChangePack()` drains.** It resets the change list inside `ModelPlayer`; call it
   once and reuse `pack.list`.
3. **Do not pass `AddResource`'s return value to `RC.UpdateChanges`.** It returns live
   `ResourceChange` objects; the client expects the wire `STResourceChg` objects from
   `GetChangePack().list`.
4. **`AddResource` forces `Math.abs(count)`.** A negative count is still added; removal goes
   through `CostResource` (and `ChangeBaseActor` deletes on a negative count).
5. **Keys are strings.** `GetBaseActorCount` uses `actorId.toString() in dict`; a numeric key
   check silently fails.
6. **A duplicate grant is silent.** `ChangeBaseActor` returns `delta = 0` and no transfer
   resource; the AP layer must dedupe.
7. **The conversion counter is persistent.** `extraState.resConvertState` makes a second
   vanilla conversion fail even without the mod, so the AP save must not rely on the counter
   for its own grants.
8. **Installed DLC leaks by default.** `CheckActor` grants every content-tag actor with
   `needInit`; discovery 05's firewall or the new `BaseActor` firewall is required.
9. **`unlockType`-based skin helpers are dead.** PC uses content tags; the `WithBaseActorUnlock*`
   helpers are never called.
10. **`HandleGMAddResEvent` bypasses the server model.** Its `PaidActor` branch writes
    `DB.BaseActor` directly and is not persisted; it is a debug console path, not a player
    path, but a firewall at `AddResource` does not cover it.
11. **`BreedDungeonEnter` does not check ownership.** Only the DLC content tag is checked;
    the client `DB.BaseActor` is the ownership gate.
12. **Blocking the handler is not enough if the token exists.** Keep discovery 05's token
    firewall and login cleanup so the hero select has nothing to spend.
13. **Unlock side effects are expected.** Tasks, Platinum's skin, and the music thresholds
    fire for an AP grant; do not suppress them unless the world wants to own achievements.
14. **`ChangeBaseActor` runs `CheckAvatarSkinRecord`/`CheckMusicPlayerStatus` synchronously.**
    Those nested grants are `Avatar`/`Skin`/`Music`, not `BaseActor`, so a `BaseActor`-only
    firewall does not block them.

## 11. Evidence index

### Tables (extracted read-only from `data/xlsx/*.ab`)

| Table | Used for |
|---|---|
| `BaseActorConf` | 17 actors, `unlocked`, `unlockType`, `contentTag`, `special`, `needInit`, DLC ids |
| `ResourceConvertConf` | 467 rows; 17 `StateLimit` character rows; costs `4001`/`4091`/`4092`; `maxConvertNum = 1` |
| `ContentUnlockConf` | `BASE_NOT_INIT` (no `needInit`), `DLC_*` (needInit + platform + Steam id), `BASEACTORUNLOCK_PT`, `UNLOCKCOUNT_5/8` |
| `TaskConf` | 356 tasks; `GetMbaseActor` = 0 rows; `UnlockP0BaseActor` = task 3059 (ICEY) |
| `SkinUnlockConf` | Platinum's `BASEACTORUNLOCK_PT` avatar/skin; `BaseActorUnlock` rows |
| `MusicConf` | 4 `UnlockActor` tracks at 5/8 non-special actors |
| `QuestConf` | quest 1's token (`4001`) and quest 1006 (`UnlockMbaseActor`, Mobile) |

### JS (`js_dump`)

| Symbol | File |
|---|---|
| `ModelPlayer.Login`, `BuildSplitStruct`, `AddResource`, `CostResource`, `ChangeBaseActor`, `CheckActor`, `GetBaseActorCount`, `GetOwnBaseActorCount`, `GetLimitResourceConvertCount`, `CheckAvatarSkinRecord`, `CheckMusicPlayerStatus`, `HandleGMAddResEvent`, `InitRemoteData` | `server/model/player.js` |
| `ModelPlayerNewBaseActorPack`, `ModelPlayerNewExtraState` | `server/model/playersplitstruct.js` |
| `ResourceAPI`, `ResourceUser`, `BaseActorResourceHandler` | `server/resource/resource.js`, `server/resource/handlers.js` |
| `RC.Init`, `RC.UpdateChanges` | `core/resourcechange.js` |
| `HandleApiResourceConvert`, `HandleApiResourceConvertStatus`, `ResConverter.HandleStateLimitConvert` | `server/views/resconverter.js`, `server/module/resconverter.js` |
| `HandleApiRemoteUnlockBaseActor` | `server/views/pay.js` |
| Hero-select `OnUnlockClick`, `CheckCanUnlock` | `gameplay/battlebreedprepare/sceneuiheroselect.js` |
| `BattlePrepareUtil.GetBaseActorUnlockState` | `gameplay/battlebreedprepare/battleprepareutil.js` |
| `ActorUtil.GetListSeedHero` | `core/actorutil.js` |
| `ContentUnlockUtil.IsUnlock` / `CheckTag` | `core/util.js` |
| `OrderPotentialRandomGenerator`, `RandomAllOrderPotential` | `server/module/potential.js` |
| `ModelBreedDungeon.refreshPotentialReward`, `BreedDungeonEnter` | `server/model/breeddungeon.js` |
| `UpdatePotentialRecord` | `server/model/player.js` |
| `TaskUtil.CheckTask`, `QuestUtil.CheckTarget` | `server/module/task.js`, `server/module/quest.js` |
| Enums `EResourceType.BaseActor = 20`, `EResourceChangeReason.ResourceConvert = 370`, `EConvertType.StateLimit`, `ETaskType.UnlockP0BaseActor`, `EQuestTargetType.UnlockMbaseActor` | `gen/pbdef.js` |

### Runtime

* `BbEeCharacterUnlockPoc` — throwaway BepInEx plugin, built outside the repository,
  removed after the session. Log lines are in `BepInEx/LogOutput.log` (`[AP-UNLOCK]`).
* Save evidence: `Ap/Save/1` decoded outside the repository; the test tree is
  `Ap.issue3-test-20261122`. The vanilla `Save/` files were untouched.

## 12. Implementation checklist

1. Block `HandleApiResourceConvert.post` for any conversion whose result contains a
   `BaseActor`; return an error, do not cost, do not grant.
2. Patch `HandleApiResourceConvertStatus.post` so the UI reports character rows as not
   convertible (polish, not security).
3. Add the `BaseActor` firewall at `ModelPlayer.AddResource`, gated by an AP allow flag.
4. Keep discovery 05's `Item 4001/4091/4092` firewall, login cleanup and starting-character
   grant; keep `CostResource` and `CheckActor`'s revoke branch.
5. Implement the AP item grant helper: idempotency check, DLC entitlement check (#21),
   `AddResource` with the allow flag, `GetChangePack()` + `RC.UpdateChanges`.
6. Choose the grant reason/flag contract with the AP client (#22): the starting character is
   granted in the `Login` postfix; item grants are applied post-login.
7. Keep the adoption policy from discovery 05 §4.5 for saves that already own characters
   (including vanilla `100101` created by a non-blocked client).
8. Treat potential lines as a separate issue (§8); do not gate characters on potentials.
9. Acceptance tests on a fresh AP save:
   * zero owned actors before the AP grant (with #5 installed);
   * the hero select cannot unlock anybody, even with a token injected;
   * a direct `ApiResourceConvert` request is refused and costs nothing;
   * an AP grant makes exactly one actor selectable (`DB.BaseActor` + `GetListSeedHero`);
   * no DLC actor is owned without the pack, and a DLC AP character is revoked if the pack
     disappears;
   * the state survives a quit/reload, and the vanilla save is untouched.
