# Discovery 47 — Character colours: what they are, and the non-DLC set that can be granted safely

> Issue: [Magelon-png/BBEeArchipelagoMod#175](https://github.com/Magelon-png/BBEeArchipelagoMod/issues/175).
>
> Numbering note: issue #175 asked for `44-non-dlc-colours.md`; 40–42 were already assigned,
> so this is **Discovery 47**.
>
> **Status:** code-read against the extracted JS dump of game `1.1.2.147452.0` plus the
> decoded `SkinUnlockConf` / `AvatarSkinConf` / `ClientSkinConf` / `ContentUnlockConf`
> tables. No production change; no save mutation; no live probe was run.
>
> Claim tags used below: **(a)** proven from code or the decoded tables, **(b)** proven by an
> existing owner probe (cited), **(c)** needs a runtime probe (listed in *Open questions*).

> **Post-implementation correction (#176, 2026-12-07):** the 16 boss-rush colours
> (`unlockType 5 FightReward`, the English "Trial of Glory" row) carry
> `PreOrderReward_Console` **and** `BASE_NOT_INIT`. The tag list is an OR-gate, so
> `BASE_NOT_INIT` passes on PC and those rows are durable. The implemented grant set is
> therefore **81** rows (65 + 16 boss-rush), not 65; the console-tag exclusion below
> applies only to the NS2 gift row (`101801220`, no PC gate).

## 0. Answers at a glance

| # | Question | Answer |
|---|---|---|
| 1 | What is a "colour"? | A **character skin** = one `SkinUnlockConf` row with `type = EResourceType.Skin (250)` and `skinType = ESkinType.ActorSkin (1)`, paired 1:1 with a `ClientSkinConf` row (same id) that carries the UI name/tint. Ownership is `skinPack.skins`; the *selected* colour is `profile.actorSkinMap[actorId].skins`. `ContentUnlockConf` is only the gate (`contentTag` / `hideContentTag`), never a colour store. |
| 2 | Inventory | 140 character-colour rows over all 17 actors (id `100101020`–`103801090`). `SkinUnlockConf` has 567 rows: 19 avatars (`type 210`) + 548 skins (`type 250`) = 140 actor colours + 408 avatar cosmetics. `ClientSkinConf` has exactly the 548 `type 250` ids. No colour exists as a `ContentUnlockConf` tag alone. |
| 3 | "Non-DLC" | No platform DLC id on the row (all five of `steam/wegame/ns/ps/tappcDlcId` are `0`) **and** no `DLC_*` / collaboration tag **and** no console-only tag (`*_Console`, `PreOrderReward_Console`, `NS2Edition_Gift`) **and** no mobile-only tag (`UNLOCKCOUNT_11/14`, `BASEACTORUNLOCK_HZ/BL/NT`). That is **83 rows**. Platform-exclusive free colours do **not** count: on Steam they never pass the gate and are revoked at login. |
| 4 | Storage and grant | Owned: `skinPack.skins` (`PlayerSplitStruct.ModelPlayerNewSkinPack`, a split save pack). Selected: `profile.actorSkinMap`. Native grant: `ModelPlayer.AddResource(reason, 0, new STResource({type: EResourceType.Skin, id, count:1}))` → `SkinResourceHandler` → `ModelPlayer.ChangeSkin` → `skinPack.skins.push(id)`. Login response carries `skinPack`; a mid-session grant needs `GetChangePack()` + `RC.UpdateChanges(list)` to reach `DB.Skin`. |
| 5 | Side effects | `ChangeSkin` pushes the id and, **only for avatar rows** (`AvatarSkinConf` with `position == 0`), fires `ETaskType.CollectP0CountP1Paint`. Character colours fire **no** task, quest, achievement, reward or `4001`. No DLC re-derivation (only `ChangeBaseActor` calls `CheckAvatarSkinRecord`). Resource history is a no-op (`RecordResourceHistory(){}`). |
| 6 | UI gating | `HeroSkin` / `WidgetChangeSkin` list `ClientSkinConf` grouped by `heroId`, hide rows whose `hideContentTag` unlocks, and read ownership **only** from `DB.Skin` (`AvatarUtil.IsSkinUnlocked`). No `ContentUnlockConf` check for the lock icon. A granted row therefore shows as unlocked immediately, but a row whose `contentTag` does not unlock is deleted again by `CheckAvatarSkinRecord` at the **next login**. |
| 7 | Scope | All AP saves, at every login (a postfix on `ModelPlayer.Login`, the same seam as the starting character). Not new-save-only: it is idempotent and the request says "unlock", not "new save". Offline works (no AP traffic); a reconnect does not re-login, so no re-grant; adoption is unaffected (colours are not AP state). |
| 8 | DLC safety | Filter on **all five** platform id fields, not `steamDlcId` alone — `CheckAvatarSkinRecordWithDLC` hard-codes `steamDlcId` and `U.GetSkinDLCId` switches on `SdkManager.Platform`; neither is copied. Also skip `DLC_BBEEX_X_Palette` (`4372140`), the 40 DLC rows, the 17 console-only rows and colours of actors the save does not own. |
| 9 | Idempotence | Guard `GetSkinCount(id) === 0`; `ChangeSkin` is already a `delta 0` no-op otherwise, but an unguarded call still appends a `delta 0` entry to the change pack. No task spam exists for colours. A character grant calls `CheckAvatarSkinRecord`, which keeps every granted row whose gate passes. |
| 10 | Diagnostics | `colours=total/owned/granted` plus `skippedDlc`, `skippedPlatform`, `skippedActor`, `skippedGate`, `errors`, `lastGrant`. |
| 11 | Recommendation | Grant the **65** rows whose `contentTag` is `BASE` or `BASE_NOT_INIT` (both Pc-unlocked, `needInit = false`) for owned actors, through `AddResource(… EResourceType.Skin …)` at the login seam. Do not grant the 18 gate-conditional rows, the 40 DLC rows or the 17 console rows. Appendix A lists the set. |

## 1. What a "colour" is

The English word is ambiguous in this build; four different objects can look like a "colour".

| Object | Table / field | What it actually is | Is it a character colour? |
|---|---|---|---|
| `SkinUnlockConf` `type 250`, `skinType 1` | `SkinUnlockConf` (567 rows) | The unlock rule **and** the identity of one character palette. `skinType` is `ESkinType`: `0 None`, `1 ActorSkin`, `2 AvatarSuit`, `3 AvatarTail`, `4 AvatarPartColor`. | **Yes** (140 rows) |
| `ClientSkinConf` | 548 rows, same ids as the `type 250` rows | The display record: `heroId`, `skinName` (internal), `skinNameDisplay` (the number/sprite the UI shows), `color`, `vfxTintColor`, `effectSubPath`. | It is the colour's UI face, not ownership |
| `AvatarSkinConf` | 410 rows (`id` = avatar art row, `heroId` = the `avatarPack` id) | Companion-avatar art and colour slots (`position 0..5`, `color[]`). Used by `AvatarSkinWindow`. | No — avatar cosmetics |
| `ContentUnlockConf` | 479 rows, 193 tags | The generic gate. Colour rows reference it through `contentTag` and `hideContentTag`. | No — it is the gate |

The 1:1 pairing is exact **(a)**: `ClientSkinConf` and the `SkinUnlockConf` `type 250` rows
share the same 548 ids in both directions (0 ids missing either way).

`SkinUnlockConf.type` is `EResourceType`, not an unlock enum **(a)**: `gen/pbdef.js`
declares `EResourceType.Avatar = 210` and `EResourceType.Skin = 250`, and the table's own
`type` field is exactly `210` or `250`.

### Proven vs probe

- (a) Table shapes, enum values and the 1:1 id pairing: decoded JSON + `gen/pbdef.js`.
- (a) `skinType` meanings: `$root.ESkinType` in `gen/pbdef.js`
  (`ActorSkin=1`, `AvatarSuit=2`, `AvatarTail=3`, `AvatarPartColor=4`).
- (c) The **player-facing English name** of this screen is not settled; see *Open questions*.

## 2. Inventory

### 2.1 `SkinUnlockConf` (567 rows)

| `type` | `skinType` | Rows | Meaning |
|---|---|---:|---|
| 210 (`Avatar`) | 0 | 19 | Companion avatars, one per `AvatarSkinConf.heroId` |
| 250 (`Skin`) | 1 (`ActorSkin`) | **140** | **Character colours** |
| 250 (`Skin`) | 2 (`AvatarSuit`) | 34 | Avatar suit |
| 250 (`Skin`) | 3 (`AvatarTail`) | 85 | Avatar tail |
| 250 (`Skin`) | 4 (`AvatarPartColor`) | 289 | Avatar part colour |

The 408 avatar-cosmetic rows (`skinType` 2/3/4) have ids that all exist in `AvatarSkinConf`
(`100000`–`110010101`); the 140 character colours have **no** id in `AvatarSkinConf` **(a)**.

### 2.2 The 140 character colours

- id range `100101020` – `103801090`; the leading six digits are the `actorId`, the last
  three are an ordinal (`020`, `030`, …). ICEY (`103701`) and The Prisoner (`103801`) use the
  literal names `default`, `02`, `05` instead of ordinals.
- `displayGroup` is `0` everywhere except the 14 `DLC_RC` rows (`2`); the only reader found
  is `core/resourceutil.js`, which uses it to dedupe mobile "gift" entries by
  `unlockTypeMobile`. It has no PC role **(a)**.
- `needInit` is `false` on **all 140** rows **(a)**, so the login pass never auto-grants a
  colour.
- `hideContentTag` is `[]` on 139 rows; the NS2 gift row `101801220` carries
  `["Not_NS2Edition"]`, whose single `ContentUnlockConf` row is `not Macro UNITY_SWITCH2`
  — true on PC, so that row is hidden on PC **(a)**.

Counts per actor **(a)**:

| Actor | id | colours (all) | non-DLC | durable (`BASE`/`BASE_NOT_INIT`) |
|---|---|---:|---:|---:|
| Ragna | `100101` | 9 | 5 | 4 |
| Jin | `100201` | 8 | 5 | 4 |
| Noel | `100301` | 9 | 6 | 5 |
| Rachel (DLC) | `100401` | 8 | 5 | 4 |
| Taokaka | `100501` | 10 | 5 | 4 |
| Hakumen | `101101` | 9 | 5 | 4 |
| Hazama (DLC) | `101401` | 9 | 5 | 4 |
| Platinum | `101801` | 7 | 6 | 4 |
| Bullet (DLC) | `102201` | 9 | 5 | 4 |
| Kokonoe | `102501` | 8 | 5 | 4 |
| Λ-No.11- | `102801` | 9 | 5 | 4 |
| Hibiki | `102901` | 8 | 5 | 4 |
| Naoto (DLC) | `103101` | 8 | 4 | 3 |
| Es | `103401` | 10 | 5 | 4 |
| Mai | `103501` | 10 | 5 | 4 |
| ICEY | `103701` | 5 | 4 | 3 |
| The Prisoner | `103801` | 4 | 3 | 2 |
| **Total** | | **140** | **83** | **65** |

UI names are `ClientSkinConf.skinNameDisplay`: the ordinals `01`…`05`, plus the literal
sprites `DeadCells`, `FinalChanllege` (game spelling), `hzDLC`, `blDLC`, `ntDLC`,
`ConsoleRelease`, `NoIceyStyle`, `IceyNanfireStyle`, `IceyNoStyle`, `NS2`. The UI prints
`String(Number(skinNameDisplay))` when numeric and loads `UI/Atlas/Skin/Skin/PC_ImgSkin_<name>`
otherwise **(a)**.

### 2.3 What is *not* a colour

- `ContentUnlockConf` alone: no colour is defined only by a tag. The 40 `*_ColorN_Console`
  tags and `DLC_BBEEX_X_Palette` are tags **inside** colour rows' `contentTag` **(a)**.
- `avatarPack.avatars` / `AvatarSkinConf`: companion-avatar appearance, 19 + 408 rows.
- `profile.actorSkinMap`: the *selection*, not ownership (see §4).

## 3. "Non-DLC" defined from the tables

### 3.1 The fields that matter

A `SkinUnlockConf` row is a colour's complete unlock rule. Four field groups decide
"needs a purchase":

| Field group | Values seen on the 140 colour rows | Meaning |
|---|---|---|
| `steamDlcId`, `wegameDlcId`, `nsDlcId`, `psDlcId`, `tappcDlcId` | `0` on 100 rows; `3085820` (14), `3422870` (4), `3681910` (4), `4212180` (4), `4372140` (14) on 40 rows | per-store product ids |
| `contentTag[]` | `BASE`, `BASE_NOT_INIT`, `QUEST_*`, `DLC_RC/HZ/BL/NT`, `DLC_BBEEX_X_Palette`, `UNLOCKCOUNT_11/14`, `BASEACTORUNLOCK_HZ/BL/NT/PT`, `PreOrderReward_Console`, `NS2Edition_Gift`, `*_ColorN_Console` | OR-gate, evaluated by `ContentUnlockUtil.IsUnlock(...tags)` |
| `unlockType` / `unlockParam` | `[]` (17), `1` Resource (15), `5` FightReward (17), `7` BaseActorUnlock (1), `10` AchievementTaskReward (19), `23` DeadCellResource (13), `34` CoopModeUnlock (17) | how the game hands the row out |
| `hideContentTag[]` | empty except `Not_NS2Edition` | visibility only |

`ContentUnlockUtil.IsUnlock(...tags)` returns true when **any** tag has a row whose
conditions all pass; a row with an empty tag list never passes **(a)**.

### 3.2 What each colour tag means on PC **(a)**

| Tag | Rows | Conditions | PC result |
|---|---:|---|---|
| `BASE` | 17 | `Platform Pc` (plus Mobile / GameConsole / Xbox-PC variants) | **always unlocked** |
| `BASE_NOT_INIT` | 48 | `Platform Pc` (…) | **always unlocked**, never auto-granted |
| `QUEST_91700_FINISH` / `QUEST_6_FINISH` | 17 | `QuestState` `(91700,4)` / `(6,4)` | unlocked only after those quests |
| `DLC_RC` | 14 | `Pc + USING_STEAM + Dlc 3085820` | Rachel pack (Steam) |
| `DLC_HZ` | 4 | `Pc + USING_STEAM + Dlc 3422870` | Hazama pack |
| `DLC_BL` | 4 | `Pc + USING_STEAM + Dlc 3681910` | Bullet pack |
| `DLC_NT` | 4 | `Pc + USING_STEAM + Dlc 4212180` | Naoto pack |
| `DLC_BBEEX_X_Palette` | 14 | `Pc + USING_STEAM + Dlc 4372140` | collaboration palette pack |
| `UNLOCKCOUNT_11` / `UNLOCKCOUNT_14` | 14 / 14 | `Platform Mobile` only | **never** on PC |
| `BASEACTORUNLOCK_HZ/BL/NT` | 4 / 4 / 4 | `Platform Mobile` only | **never** on PC |
| `BASEACTORUNLOCK_PT` | 1 | `Pc + BaseActorUnlock(101801)` | Platinum owned |
| `PreOrderReward_Console` | 16 | `GameConsole + UNITY_PS5 + Dlc 9200001` | console only |
| `NS2Edition_Gift` | 1 | `GameConsole + UNITY_SWITCH2` | console only |
| `*_ColorN_Console` (40 tags) | 40 | `GameConsole`, or `Pc + Macro ACT91_GAMECORE_XBOX_PC` | Xbox PC / console only |

Note the two traps:

1. `unlockType` arrays are **per platform** (`unlockType` = PC, `unlockTypeMobile`,
   `unlockTypeConsole`). A row can be `Dlc` on PC and `BaseActorUnlockCount` on mobile; the
   PC reader is `unlockType` / `unlockParam` only **(a)**.
2. The DLC colours are **cross-character sets**. Buying the Rachel pack (14 rows) or the
   collaboration palette (14 rows) adds one colour to fourteen different actors; the Hazama,
   Bullet and Naoto packs add one colour to four actors each. It is *not* "the DLC
   character's own colours".

### 3.3 The classification rule and its counts **(a)**

```
colour row                     : SkinUnlockConf.type == 250 && skinType == 1        -> 140
DLC            (excluded)      : any of the five *DlcId != 0                        ->  40
console-only   (excluded)      : contentTag contains *_Console,
                                 PreOrderReward_Console or NS2Edition_Gift          ->  17
mobile-only    (folded into the console exclusion via the same tag test)
non-DLC        (candidate)     : everything else                                    ->  83
  durable      (grantable now) : contentTag contains BASE or BASE_NOT_INIT          ->  65
  gate-conditional             : QUEST_* (17) or BASEACTORUNLOCK_PT (1)             ->  18
```

`40 + 17 + 83 = 140` and `65 + 18 = 83` **(a)**.

Concrete examples:

- `100101020` Ragna colour `01`: tag `["BASE"]`, no DLC id → **durable**.
- `100101040` Ragna colour `04`: tag `["BASE_NOT_INIT"]`, `unlockType [10]` with param
  `1016` (achievement task reward) → **durable**, but the game's own route is the task.
- `100101070` Ragna colour `03`: tag `["UNLOCKCOUNT_11","DLC_RC","RC_Color1_Console"]`,
  `steamDlcId 3085820` → **DLC, excluded**.
- `100101130` Ragna `ConsoleRelease`: `steamDlcId 4372140` (`DLC_BBEEX_X_Palette`) →
  **DLC, excluded** (collaboration palette).
- `100101030` Ragna colour `02`: tag `["PreOrderReward_Console","BASE_NOT_INIT"]`, no DLC id.
  The `BASE_NOT_INIT` tag *does* pass on PC, so the row is technically unlocked — but it is a
  console pre-order reward, so it is excluded by the console-tag rule. Platinum's equivalent
  (`101801030`) has `["BASE_NOT_INIT"]` only and is therefore in the durable set.
- `101801070` Platinum colour `03`: tag `["BASEACTORUNLOCK_PT"]`, `BaseActorUnlock(101801)` →
  non-DLC, but conditional on owning Platinum; the native login pass already grants it when
  `CheckAvatarSkinRecordWithBaseActorUnlock` sees the actor owned.

### 3.4 Do platform-exclusive but free colours count?

**No (a).** They are free of a *purchase*, but their gate can never pass on the Steam PC
build: `PreOrderReward_Console` needs `GameConsole + UNITY_PS5`, `NS2Edition_Gift` needs
`UNITY_SWITCH2`, and the `*_ColorN_Console` tags need `GameConsole` or
`Pc + ACT91_GAMECORE_XBOX_PC`. `CheckAvatarSkinRecord` deletes every skin whose gate fails,
so granting one only produces a colour that vanishes at the next login.

### Proven vs probe

- (a) Every tag/condition row and every count above comes from
  `contentunlockconf.json` + `skinunlockconf.json` + the `IsUnlock` contract in `core/util.js`.
- (b) The Steam behaviour (which packs are installed, `CheckActor`/`IsDlcInstalled` agree
  with Steam) is already confirmed in Discovery 21 §6.2.
- (c) Whether any *retail* PC sku ships a `ACT91_GAMECORE_XBOX_PC` macro outside Xbox PC is
  not verifiable here; the filter does not depend on it.

## 4. Storage and the native grant path

### 4.1 Three different stores **(a)**

| Store | Type | Writer | Meaning |
|---|---|---|---|
| `skinPack.skins` | split save pack `STPlayerNewSkinPack` | `ChangeSkin` (the only writer) | **ownership** |
| `profile.actorSkinMap[actorId].skins` | `STPlayerProfile.SkinList` | `SetSkins` (from `ApiSkinEdit`) | **selection** per actor (also `secondActorSkinMap`, `arcActorSkinMap`) |
| `DB.Skin` | client data binding | `RC.Init(playerInfo.skinPack)` at login, `RC.UpdateChanges(...)` later | what the UI reads |

`HandleApiSkinEdit` (`server/views/avatar.js`) validates ownership with
`GetSkinCount(skin)` and then only writes `SetSkins`; it never grants. Selecting a colour is
therefore a separate, safe operation.

### 4.2 The grant call **(a)**

```js
// ModelPlayer (server model)
AddResource(reason, reasonParam, new STResource({ type: EResourceType.Skin, id, count: 1 }))
  -> ResourceAPI.changeResource
  -> SkinResourceHandler.AddResource
  -> ModelPlayer.ChangeSkin(id, count, param)
       if (GetSkinCount(id) === 0) skinPack.skins.push(id)
       if (conf.unlockType.includes(EResourceUnlockType.Resource))
              && AvatarSkinConf.Get(id, 3)?.position === 0
           TaskUtil.CheckTask(ETaskScope.All, ETaskType.CollectP0CountP1Paint, 1, id)
  -> MakeChange({ resEx: { res, payload: { skin } } })
```

Three details matter:

- `AddResource`'s second argument is the reason **param**, not the id.
- `ChangeSkin` returns `delta 0` when the id is already owned, and the change is still
  appended to the change list — so the caller must guard with `GetSkinCount`.
- `SkinUnlockConf.Get(id)` returning `null` makes `ChangeSkin` a silent no-op (unknown ids
  are not created), which is a useful safety net.

### 4.3 What updates the save and the UI **(a)**

| Moment | What happens |
|---|---|
| Login seam (postfix on `ModelPlayer.Login`) | `HandleApiPlayerLogin.post` calls `Login()` then `BuildResponse`, which deep-copies the live `ModelPlayerNewSkinPack.Instance.skinPack` into `playerInfo.skinPack`. A grant made inside Login is therefore in the login response; the client's `RC.Init` populates `DB.Skin`. No `RC.UpdateChanges` call is needed. |
| After login (item receipt / any time) | The server model changes only; the client mirror does not. Call `GetChangePack()` and pass `pack.list` to `RC.UpdateChanges(list)`, which routes a `Skin` payload to `DB.Skin.SetData(id)`. |
| Persistence | `skinPack` is a split pack of the player save (like `baseActorPack`), so it is written by the normal save write; this is the same mechanism the login-seam starting-character grant relies on (Discovery 03 §6.3, §9). |

The 140 colour rows have **`needInit = false`**, so `CheckAvatarSkinRecord` never
auto-grants a colour at login. There is no vanilla "grant all colours" call to piggyback on.

### 4.4 The related native paths (for reference, not to reuse)

| `unlockType` | Native trigger | Rows |
|---|---|---:|
| `1 Resource` | `ApiResourceConvert` with `targetId = convertRelationId` (15 rows have a non-zero one), cost from `ResourceConvertConf` | 15 |
| `5 FightReward` | `BossRushRewardConf.firstReward` → `battleuifinishbossrush.js` | 17 |
| `7 BaseActorUnlock` | `CheckAvatarSkinRecordWithBaseActorUnlock` at login | 1 |
| `10 AchievementTaskReward` | task reward (`unlockParam` = task id) | 19 |
| `23 DeadCellResource` | Dead Cell chest (`DeadCellChestConf` → `battledeadcellutils.js`) | 13 |
| `34 CoopModeUnlock` | quest-gated (`QUEST_*`) | 17 |
| `2 Giftcode` | `ApiClientRedeemGiftCode` / `ApiGetSkins` | 0 colours |

Every native path ends in the same `AddResource(..., Skin, ...)`, and `skinPack.skins` has
exactly one writer (`server/model/player.js`) **(a)**.

### Proven vs probe

- (a) `SkinResourceHandler`, `ChangeSkin`, `SetSkins`, `HandleApiSkinEdit`,
  `HandleApiPlayerLogin.BuildResponse` and `RC.UpdateChanges`' `Skin` branch are all in the
  dump.
- (b) The "server model ≠ client mirror, apply the change pack after login" rule is already
  proven for characters in Discovery 03 §2.2/§9; skin uses the same `RC` plumbing.
- (c) That the post-login save write actually contains the granted ids (not just the model)
  should be confirmed once on a copy (probe P3).

## 5. Side effects

| Effect | Fires for a character colour? | Evidence |
|---|---|---|
| Task / achievement (`CollectP0CountP1Paint`) | **No.** The task is guarded by `AvatarSkinConf.Get(id,3)?.position === 0`, and no character-colour id exists in `AvatarSkinConf` (0 of 140). | (a) `ChangeSkin`, `AvatarSkinConf` |
| Quest target (`OwnMavatar`) | **No** — that is `ChangeAvatar`, not `ChangeSkin`. | (a) |
| Rewards (items, music, decorations) | **No.** `ChangeSkin` only pushes the id. | (a) |
| `4001` / `4091` / `4092` | **No.** The skin path never calls `CostResource`; the `ResourceConvert` cost is only charged by the UI handler, which the mod does not call. | (a) |
| DLC entitlement re-derivation | **No.** Only `ChangeBaseActor` / `HandleGMAddResEvent` call `CheckAvatarSkinRecord`; `ChangeSkin` does not. | (a) |
| Resource history | **No.** `ModelPlayer.RecordResourceHistory(e){}` is empty and `GetResourceHistoryCount` returns `0`. | (a) |
| AP logic (characters, potentials, mind, crystals) | **No.** Colours are not in `slot_data`, the ledger or any AP policy. | (a) |
| `profile.actorSkinMap` | **Indirect.** `CheckAvatarSkinRecord` deletes the **whole** `actorSkinMap[actorId]` entry when *any* of its selected skins is in the locked list, then the game falls back to `HeroConfig.skin[0]`. Granting only durable rows makes this impossible. | (a) |

The one real hazard is therefore not a reward or a task: it is that a colour whose gate does
not pass is deleted at the next login, and if the player had selected it, the actor's whole
selection entry is dropped.

### Proven vs probe

- (a) All rows above are direct code reads.
- (c) Whether the client shows an "unlocked!" toast for a skin delivered in the login
  response (`WindowUtil.ShowResourceList`) is cosmetic only; not required.

## 6. UI gating

`HeroSkin` (lobby) and `WidgetChangeSkin` (prep room, dual-mode aware) are the two colour
pickers and behave identically **(a)**:

1. Build the list from `Xlsx.ClientSkinConf.All`, grouped by `heroId`, skipping a row when
   `ContentUnlockUtil.IsUnlock(...SkinUnlockConf.Get(id).hideContentTag).unlock` is true.
   → `hideContentTag` is the **only** tag the picker evaluates.
2. Lock icon: `isUnlocked = AvatarUtil.IsSkinUnlocked(id)` =
   `DataBinding.DB.Skin.GetData(id) != null`. Nothing else.
3. Unlock button: `AvatarUtil.SkinUtil.GetUnlockInfo(id)` → `{cost, canUnlock, firstUnlockType}`
   where `cost` comes from `ResourceConvertConf.Get(convertRelationId)?.cost[0]` for
   `unlockType 1` rows only; `firstUnlockType === Dlc` shows the store button
   (`U.GetSkinDLCId` is platform-matched).
4. Confirm: `ApiSkinEdit { actorId: heroId, skins: [id] }` → `SetSkins`.

Answers:

- **Pack alone?** Yes. A row present in `skinPack.skins` (and therefore `DB.Skin`) renders
  unlocked regardless of its `contentTag`.
- **Would a granted row still appear locked?** Not in the same session. At the next login
  `CheckAvatarSkinRecord` deletes it if the gate fails, and it reappears locked.
- **`needInit`?** All 140 colour rows are `needInit = false`; nothing to handle. Setting it
  true would make the game re-grant the row at every login, which is unnecessary noise.

### Proven vs probe

- (a) Both pickers and `AvatarUtil.IsSkinUnlocked` / `GetUnlockInfo` are in the dump; the
  `hideContentTag` filter and the `DB.Skin` lock test are literal.
- (c) The rendered English labels (`ActorSkin_*`, `HeroSkin_*` locale keys) are not in the
  dump; the wording must be read from the game UI.

## 7. Scope

**Recommendation: every AP save, at every login**, in the same `ModelPlayer.Login` postfix
that already carries the starting-character grant.

| Situation | Behaviour |
|---|---|
| New AP save | First login grants the 65; later logins are no-ops. |
| Existing AP save with progress | Same grant; rows already owned via gameplay are skipped, never removed. |
| Vanilla save / AP not armed | No grant (the mod stays inert, exactly like the character firewall). |
| Offline / AP server unreachable | Works: the grant is local game-model work and depends on no AP traffic. |
| Reconnect (`/connect`) | The AP connect path does not reload the player save, so no `Login()` runs → no re-grant and no duplicate. If the session ever re-runs login, the `GetSkinCount` guard makes it a no-op. |
| Save reload / character switch | A reload runs `Login` again → grant; a character switch runs `CheckAvatarSkinRecord` (not `Login`) → no grant, no duplication. |
| Adoption | Unaffected: colours are not part of the ledger, the slot plan or the ownership mirror. |

Why not "new save only": the issue asks to unlock colours for the player, the operation is
idempotent and cheap (65 array lookups), and the alternative leaves every existing save
without the feature for no benefit. Why not "any time": the login seam delivers the change
in the login response, so the UI is correct without an extra change-pack round trip.

## 8. DLC safety

The filter **must** reject a row when any of these is true:

1. any of `steamDlcId`, `wegameDlcId`, `nsDlcId`, `psDlcId`, `tappcDlcId` is non-zero
   (40 rows). Checking only `steamDlcId` would classify a WeGame/Switch/PS/TapTap-only pack
   row as free.
2. any `contentTag` is `DLC_*` or `DLC_BBEEX_X_Palette` (belt and braces; the id check
   already covers them).
3. any `contentTag` is console-only: `*_Console`, `PreOrderReward_Console`,
   `NS2Edition_Gift` (17 rows).
4. the row's actor is not owned by the save (4 DLC actors + The Prisoner/ICEY are special;
   the issue asks not to grant an unowned character's colours).
5. the row's gate is not satisfied on PC (`BASE` / `BASE_NOT_INIT` present, or
   `ContentUnlockUtil.IsUnlock(...contentTag).unlock` for the conditional rows).

`CheckAvatarSkinRecordWithDLC` is **not** a model to copy: it reads `s.steamDlcId`
unconditionally and would mis-grant on non-Steam platforms (Discovery 21 §3.3, §10.8). The
platform-correct helper is `U.GetSkinDLCId(id)`, which switches on `SdkManager.Platform`;
the filter above does not need either, because "any non-zero platform id" is strictly safer
than "the current platform's id".

## 9. Idempotence

| Re-entry | Result |
|---|---|
| Second login | The row is in `skinPack.skins`; the guard skips it. If the guard were missing, `ChangeSkin` would still return `delta 0` (no duplicate id, no visual change) but would add a `delta 0` entry to the change pack. |
| Reconnect | No login, no grant. |
| Save reload | Login runs; guard skips everything already owned; `CheckAvatarSkinRecord` keeps the durable rows. |
| Character grant | `ChangeBaseActor` → `CheckAvatarSkinRecord` re-evaluates all rows; durable rows stay, conditional rows that are still gated are removed (which is why they are not granted). |
| Adoption | No skin work at all. |

There is no task, quest or reward to spam, because character colours have none (§5).

## 10. Diagnostics

Proposed F1/startup line, in the existing `characters=…` style:

```text
colours total=140 owned=NN granted=N skipped_dlc=40 skipped_platform=17
        skipped_actor=N skipped_gate=18 errors=0 last=<id|none>
```

| Field | Meaning |
|---|---|
| `total` | rows that pass the "colour" filter (140) |
| `owned` | `GetSkinCount(id) > 0` before the pass |
| `granted` | rows granted this session (idempotent: 0 after the first pass) |
| `skipped_dlc` | rows rejected by any platform DLC id / `DLC_*` tag (40) |
| `skipped_platform` | rows rejected as console-only (17) |
| `skipped_actor` | rows skipped because the actor is not owned |
| `skipped_gate` | rows skipped because their gate is not satisfied (the 18) |
| `errors` | failed `AddResource` / missing table lookups |
| `last` | last granted id, so a player report is actionable |

Never log the full id list at info level; a debug-only dump can list it once.

## Recommendation

Grant **only the durable non-DLC subset**: `SkinUnlockConf` rows with

```
type == EResourceType.Skin (250)
&& skinType == ESkinType.ActorSkin (1)
&& steamDlcId == 0 && wegameDlcId == 0 && nsDlcId == 0
&& psDlcId == 0 && tappcDlcId == 0
&& !contentTag.any(t => t.startsWith("DLC_") || t === "DLC_BBEEX_X_Palette")
&& !contentTag.any(t => /_Console$/.test(t) || t === "PreOrderReward_Console"
                                          || t === "NS2Edition_Gift")
&& (contentTag.includes("BASE") || contentTag.includes("BASE_NOT_INIT"))
&& GetBaseActorCount(rowActorId) > 0          // owned actor only
```

= **65 rows** (Appendix A). Grant each through the vanilla path, once, at the login seam:

> **Correction (#176):** the console-tag clause above is too broad. The 16 boss-rush
> `FightReward` rows carry `PreOrderReward_Console` + `BASE_NOT_INIT`, so the PC gate
> passes and they are durable; do not exclude them. The implemented set is **81** rows.

```js
if (player.GetSkinCount(id) === 0) {
    player.AddResource(P.EResourceChangeReason.Gm, 0,
        new P.STResource({ type: P.EResourceType.Skin, id: id, count: 1 }));
}
// inside a ModelPlayer.Login postfix: no RC.UpdateChanges (the login response carries skinPack)
```

Do **not** call `ApiResourceConvert`, `ApiSkinEdit`, `CheckAvatarSkinRecord`, or write
`skinPack.skins` / `profile.actorSkinMap` directly.

Deliberately excluded:

| Subset | Rows | Why |
|---|---:|---|
| DLC packs (`3085820`, `3422870`, `3681910`, `4212180`) | 26 | purchase required; not multi-platform safe to detect |
| Collaboration palette (`DLC_BBEEX_X_Palette`, `4372140`) | 14 | DLC |
| Console pre-order / NS2 / `*_Console` | 17 | gate never passes on Steam PC → revoked at login |
| `QUEST_*` co-op colours | 17 | gate is a quest state; must not fake progression |
| `BASEACTORUNLOCK_PT` (Platinum) | 1 | the game already grants it at login when Platinum is owned |

If a future pass wants the conditional rows, the rule is: grant a conditional row **only
when `ContentUnlockUtil.IsUnlock(...contentTag).unlock` is already true** — that is the
`skipped_gate == 0` variant of the same filter and it stays revocation-proof by construction.

A consequence worth stating in the PR: this unlocks **colours, not avatars, music,
decorations or DLC**. Suspected default colours (`BASE`, 17 rows) may already be owned on
every save; the grant is then a no-op for them (probe P1).

## Appendix A — non-DLC colour set

83 non-DLC rows; **65 durable** (`BASE`/`BASE_NOT_INIT`) are the recommended grant set,
marked **G**; 18 gate-conditional rows are marked `gated`.

| Actor | Durable (`G`) ids (display) | Gated ids |
|---|---|---|
| `100101` Ragna | `100101020`(01), `100101040`(04), `100101110`(DeadCells), `100101210`(FinalChanllege) | `100101090`(05) |
| `100201` Jin | `100201020`(01), `100201040`(04), `100201110`(DeadCells), `100201210`(FinalChanllege) | `100201090`(05) |
| `100301` Noel | `100301020`(01), `100301040`(04), `100301080`(NoIceyStyle), `100301110`(DeadCells), `100301210`(FinalChanllege) | `100301090`(05) |
| `100401` Rachel | `100401020`(01), `100401040`(04), `100401110`(DeadCells), `100401210`(FinalChanllege) | `100401090`(05) |
| `100501` Taokaka | `100501020`(01), `100501040`(04), `100501110`(DeadCells), `100501210`(FinalChanllege) | `100501090`(05) |
| `101101` Hakumen | `101101020`(01), `101101040`(04), `101101110`(DeadCells), `101101210`(FinalChanllege) | `101101090`(05) |
| `101401` Hazama | `101401020`(01), `101401040`(04), `101401110`(DeadCells), `101401210`(FinalChanllege) | `101401090`(05) |
| `101801` Platinum | `101801020`(01), `101801030`(02), `101801040`(04), `101801210`(FinalChanllege) | `101801070`(03, BaseActorUnlock), `101801090`(05) |
| `102201` Bullet | `102201020`(01), `102201040`(04), `102201110`(DeadCells), `102201210`(FinalChanllege) | `102201090`(05) |
| `102501` Kokonoe | `102501020`(01), `102501040`(04), `102501110`(DeadCells), `102501210`(FinalChanllege) | `102501090`(05) |
| `102801` Λ-No.11- | `102801020`(01), `102801040`(04), `102801110`(DeadCells), `102801210`(FinalChanllege) | `102801090`(05) |
| `102901` Hibiki | `102901020`(01), `102901040`(04), `102901110`(DeadCells), `102901210`(FinalChanllege) | `102901090`(05) |
| `103101` Naoto | `103101020`(01), `103101040`(04), `103101210`(FinalChanllege) | `103101090`(05) |
| `103401` Es | `103401020`(01), `103401040`(04), `103401110`(DeadCells), `103401210`(FinalChanllege) | `103401090`(05) |
| `103501` Mai | `103501020`(01), `103501040`(04), `103501110`(DeadCells), `103501210`(FinalChanllege) | `103501090`(05) |
| `103701` ICEY | `103701020`(01), `103701040`(IceyNanfireStyle), `103701050`(IceyNoStyle) | `103701090`(05) |
| `103801` The Prisoner | `103801020`(01), `103801040`(03) | `103801090`(05) |

Totals **(a)**: durable 65 (17 `BASE` + 48 `BASE_NOT_INIT`), gated 18 (17 `QUEST_*` +
1 `BASEACTORUNLOCK_PT`), non-DLC 83, all colours 140.

Durable set as one id list (65):

```
100101020 100101040 100101110 100101210
100201020 100201040 100201110 100201210
100301020 100301040 100301080 100301110 100301210
100401020 100401040 100401110 100401210
100501020 100501040 100501110 100501210
101101020 101101040 101101110 101101210
101401020 101401040 101401110 101401210
101801020 101801030 101801040 101801210
102201020 102201040 102201110 102201210
102501020 102501040 102501110 102501210
102801020 102801040 102801110 102801210
102901020 102901040 102901110 102901210
103101020 103101040 103101210
103401020 103401040 103401110 103401210
103501020 103501040 103501110 103501210
103701020 103701040 103701050
103801020 103801040
```

## Appendix B — excluded colours (for review, not for granting)

| Group | Rows | ids |
|---|---:|---|
| `DLC_RC` (`3085820`) | 14 | `100101070 100201070 100301070 100401070 100501070 101101070 101401070 102501070 102801070 102901070 103401070 103501070 102201070 103101070` |
| `DLC_HZ` (`3422870`) | 4 | `100101080 101101080 101401080 102801080` |
| `DLC_BL` (`3681910`) | 4 | `100501100 103401100 103501100 102201100` |
| `DLC_NT` (`4212180`) | 4 | `100501120 103401120 103501120 103101120` |
| `DLC_BBEEX_X_Palette` (`4372140`) | 14 | `100101130 100201130 100301130 100401130 100501130 101101130 101401130 102501130 102801130 102901130 103401130 103501130 102201130 103101130` |
| Console pre-order (`PreOrderReward_Console`) | 16 | `100101030 100201030 100301030 100401030 100501030 101101030 101401030 102501030 102801030 102901030 103401030 103501030 103701030 102201030 103801030 103101030` |
| NS2 gift (`NS2Edition_Gift`) | 1 | `101801220` |

## Open questions / probes

All probes are read-only or run on a save **copy**; none was executed for this document.

1. **(c) Default colours.** `InitPlayerRes` grants every `PlayerInitRes` row whose
   `contentTag` unlocks, once per tag (tracked in `baseInfo.resTag`). That is the likely
   source of the 17 `BASE` colours on a fresh save, but `PlayerInitRes` is not in the
   decoded dump.
   *Probe P1 (read-only):* after login, log
   `Xlsx.PlayerInitRes.All.filter(r => r.res && r.res.type === 250)` and
   `ModelPlayer.Instance.GetSkins()`, plus `Object.entries(baseInfo.resTag)`. Expect the 17
   `*020` ids on a fresh save. No write; remove the probe afterwards.
2. **(c) English UI name.** The picker is `HeroSkin` / `ChangeSkin` and the locale keys are
   `ActorSkin_*`, `HeroSkin_*`, `AvatarSkin_UnlockType_*`; the literal English strings are
   not in the dump. Owner check on the character-select screen; then add the mapping to
   `LEXICON.md` (do not invent a name). Needed before any player-facing text.
3. **(c) Durability of a login-seam grant.** On a **copy** of a save, grant the 65 set in a
   throwaway test build (`-p:BbeeEnableDiagnostics=true`), record
   `skinPack.skins.length`, quit and relog, record it again. Expect no loss and no gain.
   Restore the copy afterwards.
4. **(c) `RemoteServerSkinrUnlock` persistence.** `U.PLAYER_DATA_SKIN_UNLOCK` is written by
   the gift-code and remote-unlock handlers and is neither in
   `PlayerDataKeysThatNeedsToStoreToSlotSaveFile` nor
   `PlayerDataKeysThatNeedsToStoreToCloudSaveFile`, so on PC it looks session-scoped. It is
   **not** needed for the recommendation (durable rows need no exception list) — confirm
   only if someone later wants the conditional rows.
5. **(c) Conditional rows.** Verify that `QUEST_91700_FINISH` / `QUEST_6_FINISH` really
   correspond to finished co-op quests on a PC save (`ModelQuest.GetQuestState(91700)`,
   `GetQuestState(6)`) before considering the "gate already passes" variant.
6. **(c) Xbox PC sku.** The `*_ColorN_Console` tags have a `Pc + ACT91_GAMECORE_XBOX_PC`
   row; if this mod ever ships on that sku, the console exclusion must be revisited
   per platform.

## Files inspected

Docs: `docs/architecture.md`, `docs/discovery/42-javascript-data-sources.md`,
`docs/discovery/21-dlc-entitlement.md` §3.2/§4.5, `docs/discovery/03-character-unlock.md`
§2.2/§5/§6, `docs/discovery/19-unlock-game-features.md` §2.5,
`docs/discovery/24a-additional-location-candidates.md` §10, `docs/reference/73-slot-data-dlc-drift.md`,
`docs/reference/74-item-ledger.md`, `docs/reference/75-character-firewall.md`, `LEXICON.md`.

Game JS (`js_dump`): `gen/pbdef.js` (`EResourceType`, `ESkinType`, `EResourceUnlockType`,
`EResourceChangeReason`, `SkinUnlockConf`), `gen/xlsx.js` (`SkinUnlockConf.Get`,
`AvatarSkinConf.Get`), `core/util.js` (`ContentUnlockUtil`, `GetSkinDLCId`,
`Set/GetPlayerData`, player-data key sets), `server/model/player.js`
(`Login`, `AddResource`, `ChangeSkin`, `ChangeAvatar`, `SetSkins`, `CheckAvatarSkinRecord`,
`CheckAvatarSkinRecordWith*`, `InitPlayerRes`, `HandleGMAddResEvent`),
`server/resource/resource.js`, `server/resource/handlers.js` (`SkinResourceHandler`),
`server/model/playersplitstruct.js` (`ModelPlayerNewSkinPack`), `server/views/login.js`
(`BuildResponse`), `server/views/avatar.js` (`HandleApiSkinEdit`), `server/views/pay.js`,
`server/views/common.js`, `core/resourcechange.js` (`UpdateChanges`, `Skin` binding),
`core/resourceutil.js` (`displayGroup`), `gameplay/avatarutil.js` (`IsSkinUnlocked`,
`GetUnlockInfo`, `GetUnlockRes`), `window/heroskin.js`, `window/widgetchangeskin.js`,
`window/avatarskinwindow.js`, `window/battle/battleuifinishbossrush.js`,
`gameplay/battledeadcell/battledeadcellutils.js`.

Decoded tables: `skinunlockconf.json` (567), `clientskinconf.json` (548),
`avatarskinconf.json` (410), `contentunlockconf.json` (479).

## Cross-links to add

Do **not** apply as part of this discovery; these are the edits the follow-up (#176 or the
documentation pass) should make.

1. `docs/discovery/21-dlc-entitlement.md` §4.5, after the
   "`ModelPlayer.CheckAvatarSkinRecordWithDLC` … hard-coded `steamDlcId`" bullet, add:
   > The 140 character colours, their non-DLC classification and the safe grant path are in
   > [Discovery 47](47-non-dlc-colours.md); it confirms that a colour whose gate does not
   > pass is deleted from `skinPack.skins` at every login.
2. `docs/discovery/19-unlock-game-features.md` §2.5, after the sentence
   "The locked tags on the tested save are DLC/mobile/console variants, colour variants, …",
   add:
   > The "colour variants" are the 40 `*_ColorN_Console` tags and `DLC_BBEEX_X_Palette`
   > (`4372140`); they live inside `SkinUnlockConf` colour rows and gate cosmetics only — see
   > [Discovery 47](47-non-dlc-colours.md).
3. `docs/discovery/24a-additional-location-candidates.md` §10, after
   "Avatars/skins are worse (DLC/gacha). Keep these out of V1;", add:
   > Character colours are a separate model from avatars (`SkinUnlockConf` `skinType 1` vs
   > `AvatarSkinConf`); their inventory, non-DLC subset and grant path are in
   > [Discovery 47](47-non-dlc-colours.md).
