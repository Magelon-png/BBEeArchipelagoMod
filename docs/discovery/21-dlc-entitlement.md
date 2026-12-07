# Discovery 21 — DLC ownership and characters the player cannot use

> Issue: [Magelon-png/BBEeArchipelagoMod#21](https://github.com/Magelon-png/BBEeArchipelagoMod/issues/21)
>
> Goal: find out how the game decides that a DLC is owned/installed, map DLC packs to
> characters, find every place the game reacts to unowned DLC, and define an early-warning
> flow for Archipelago seeds that contain a character the player cannot use.
>
> Status: **done** — entitlement API, DLC→character table and the enforcement points were
> mapped from the JS/C# metadata, and a read-only in-game probe confirmed the Steam
> entitlement results, the `ContentUnlockConf` rows and the login grant/DLC-lock behaviour
> (§6). The probe was removed afterwards.

## 0. Answers at a glance

| Issue question | Answer |
|---|---|
| How does the game determine DLC ownership? | `SdkManager.IsDlcInstalled(ulong)` (C#), called from JS through `U.GetSingleton(csharp.SdkManager)`. On Steam it is the platform store entitlement check (the build ships the Steamworks `SteamApps.BIsDlcInstalled` primitive, i.e. **owned and installed**; Steam has no owned-only query). |
| How are DLC characters identified? | Rows of `BaseActorConf` with `unlockType = 4` (`EResourceUnlockType.Dlc`) and a `DLC_*` content tag. The four PC DLC characters are Rachel (`100401`), Hazama (`101401`), Bullet (`102201`) and Naoto (`103101`). Each has per-platform DLC ids (`steamDlcId`, `wegameDlcId`, `nsDlcId`, `psDlcId`). |
| Is there a stable id table? | Yes: `BaseActorConf`, `ContentUnlockConf` (platform-gated DLC conditions) and `SkinUnlockConf`. The Steam ids are real store app ids and were confirmed against the Steam store (§3.2). |
| Where is entitlement checked? | At login (`ModelPlayer.CheckActor` grants/revokes), at run entry (`ModelBreedDungeon.BreedDungeonEnter` → `EErrorCode.Dlclimit=650`), in Boss Rush and Challenge entry, in the hero-select UI (`lockByDlc` / purchase button), and for DLC skins and music. `ApiResourceConvert` does **not** check DLC — only the UI does. |
| What happens if a save contains an unowned DLC character? | At the next login `CheckActor` deletes the actor. If that actor is the current Breed/Explore/Boss Rush actor, the run is cleared. If the actor is somehow selected, `BreedDungeonEnter` refuses with `Dlclimit` ("no dlc"). No crash or save corruption. |
| Can the mod detect the problem early without touching the save? | **Yes.** `SdkManager.IsDlcInstalled` and the xlsx tables are read-only and available before/at login. With a `slot_data` contract the check can run before the AP save is created or loaded. |
| Warning surface and remediation? | A blocking **native `DialogBox`** at connect (see discovery 14), plus a warning log, listing missing packs and characters, with "open DLC page" and "disconnect" actions. Remediation: buy/install the pack and restart, or regenerate the seed without those characters. A warning-only mode can be a config switch, but the default should block because the seed can be unwinnable. |
| Where does the check belong — mod, AP world, or both? | **Both.** The AP world cannot see the player's store entitlements, so it can only validate a self-declared `dlc_owned` list and publish the included DLC characters in `slot_data` at generation time. The mod performs the authoritative runtime check and blocks before applying items. |
| Partial ownership and platform variants? | Check **per character**, never a global "DLC owned" flag. Steam, WeGame, PlayStation and Switch use the platform id in `BaseActorConf`; Taptap PC uses ids in `ContentUnlockConf`; Xbox PC, mobile and Harmony PC take different paths and are **not** covered by the Steam result. There is no EA App variant in this build. |

**Recommendation:** treat DLC ownership as a hard prerequisite. Publish the selected DLC
characters in `slot_data`, validate them at connect with
`SdkManager.IsDlcInstalled(GetActorDLCId(actorId))`, and refuse to start the AP session
when one is missing. Do not grant the character item, do not enter the save, and never try
to bypass the game's `Dlclimit` check. Also remember that `CheckActor` **auto-grants every
installed DLC character** at login, so installed DLC leaks characters into the AP character
pool unless #3 blocks that path.

## 1. Summary

DLC is not a separate "account flag". It is evaluated from the same content-gate system as
the rest of the game, but with one extra condition type:

1. **The API is `SdkManager.IsDlcInstalled(ulong)`.**
   `ContentUnlockUtil.CheckCondition` (`core/util.js`) handles
   `EResourceUnlockType.Dlc = 4` by calling
   `U.GetSingleton(csharp.SdkManager).IsDlcInstalled(BigInt(param))`. On Steam that is the
   store entitlement check; the probe confirmed it agrees with the Steam library
   (Rachel/Hazama/Bullet installed, Naoto not).
2. **The character table is `BaseActorConf`.** A DLC character has `unlockType = 4`, a
   non-zero platform DLC id and a content tag such as `DLC_RC`. The tag is backed by
   `ContentUnlockConf` rows, one per store/platform, each combining a platform macro with
   a DLC id condition.
3. **`CheckActor` is the enforcement point on the save.** At every login it grants
   DLC actors whose tag is unlocked (`needInit=true`) and deletes any owned actor whose tag
   is locked. Everything else — the hero select, run entry, Boss Rush, Challenge — reads
   the same tag.
4. **DLC characters are auto-granted when the DLC is installed.** That is vanilla
   behaviour (buying the pack should give the character), but it conflicts with the AP
   character-item model. It belongs to #3, not to this discovery, but it makes #21 a
   prerequisite: an AP DLC character item is unusable without the pack, and an installed
   pack grants the character without the item.
5. **The only pre-generation place for the check is the YAML.** Generation runs on the AP
   server, which cannot see the player's Steam account. The world can only validate a
   declared `dlc_owned` list and embed the included DLC characters in `slot_data`; the mod
   must verify at connect.

## 2. Entitlement API

### 2.1 The public API

| Layer | API | Notes |
|---|---|---|
| JS | `U.GetSingleton(csharp.SdkManager).IsDlcInstalled(dlcId)` | `dlcId` is a `ulong`/BigInt; called with a platform DLC id from the xlsx tables. |
| C# | `SdkManager.IsDlcInstalled(ulong dlcId) : bool` | Final override; public and reachable from a Harmony mod. |
| C# (native) | `SdkInterface.IsDlcInstalled(ulong dlcId) : bool` | Abstract platform interface implemented by the native SDK. |
| JS / C# | `SdkManager.TryInstallDlc(ulong dlcId, bool silent = false)` | Asks the platform to install the DLC. |
| JS / C# | `SdkManager.LoginRestorePurchase()` | Called once in `ModelPlayer.Login`; restores non-consumable purchases on platforms that need it. |
| JS | `U.GetActorDLCId(actorId)` | Reads `BaseActorConf` and returns the id for `SdkManager.Platform`: Steam → `steamDlcId`, WeGame → `wegameDlcId`, Switch → `nsDlcId`, PlayStation → `psDlcId`. Returns `-1` for non-DLC actors and for platforms it does not handle. |
| JS | `U.CheckShowDlcOurchaseBox()` | `true` for Steam, WeGame, PlayStation and Switch; `false` for Xbox/mobile/Harmony/Taptap. |
| JS | `U.ShowPurchaseDlcDiaBoxById(dlcId)` | Yes/No dialog; opens `SdkInterface.LaunchBrowserType.OpenDlcPage` with `dlcId.toString()` — the id is the **platform store product id**. |
| C# (Steam) | `Steamworks.SteamApps.BIsDlcInstalled(AppId_t)` | The Steamworks primitive underneath; `GetDLCCount()` / `BGetDLCDataByIndex` can enumerate the app's DLC list but do not report ownership. |

### 2.2 What "owned" means

On Steam, the matching Steamworks primitive is `ISteamApps::BIsDlcInstalled`, which
returns true when the user **owns and has installed** the DLC. There is no supported
"owned but not installed" query; the game uses the same state for both. The native
`SdkInterface` implementation runs underneath `SdkManager`; the wrapper is shipped in this
build and the observed results matched the Steam library. For BBEE this is effectively
"owned", because the DLC is an entitlement that unlocks content already shipped in the
base game.

On PlayStation and Switch the same call reflects the platform entitlement (and
`LoginRestorePurchase` refreshes non-consumable purchases on PSN). On WeGame it is the
WeGame entitlement. On mobile/Ohos, DLC conditions are bypassed entirely
(`NOAH.Predefine.IsOhos` returns `true` before the call), and the mobile path uses
`ActorConfig.paid` + `ResourceConvertConf` instead. None of this is V1 (PC only).

### 2.3 The trap: `lockByDlc` is not "DLC missing"

`BattlePrepareUtil.GetBaseActorUnlockState(actorId)` (`battleprepareutil.js`) sets:

```js
lockByDlc = EResourceUnlockType.Dlc == (ArcPlotAsMainPlot ? t.unlockTypeConsole : t.unlockType)
```

It does **not** call `IsDlcInstalled`. Therefore:

* `lockByDlc == true` only means "this actor is a DLC actor"; it is also true when the DLC
  is installed but the actor has not been granted yet (observed on Rachel/Hazama/Bullet at
  the title screen, before login).
* The missing-DLC signal is `ActorUtil.IsDlcLock(actorId)`, which evaluates the actor's
  `contentTag`, or `!SdkManager.IsDlcInstalled(GetActorDLCId(actorId))`.
* `SceneUIHeroSelect.CheckCanUnlock` returns false when `lockByDlc` is true, so the UI
  never lets the player spend `4001` on a DLC character. The cost row still lists `4001`
  ×1 (see §4.4).

The runtime probe showed all three states on one screen:

| Actor | `unlockType` | `contentTag` unlock | `IsDlcInstalled(platformId)` | `lockByDlc` | `IsDlcLock` |
|---|---|---:|---:|---:|---:|
| Rachel `100401` | 4 | true | true | true before login, false after | false |
| Hazama `101401` | 4 | true | true | true before login, false after | false |
| Bullet `102201` | 4 | true | true | true before login, false after | false |
| Naoto `103101` | 4 | **false** | **false** | true | **true** |

## 3. DLC → character mapping

### 3.1 The PC DLC characters

`BaseActorConf` has 17 rows in this build; four have `unlockType = 4` (DLC). The `DLC_*`
tag is the authoritative content gate; the DLC ids are store product ids. A future build
can add rows, so enumerate the table rather than hard-coding four.

| Actor id | Character | Content tag | Steam DLC id | WeGame DLC id | Taptap PC id |
|---:|---|---|---:|---:|---:|
| `100401` | Rachel Alucard | `DLC_RC` | `3085820` | `2002208` | `552` |
| `101401` | Hazama | `DLC_HZ` | `3422870` | `2002374` | `555` |
| `102201` | Bullet | `DLC_BL` | `3681910` | `2002474` | `556` |
| `103101` | Naoto Kurogane | `DLC_NT` | `4212180` | `2002667` | `557` |

The Steam ids are real store apps and were confirmed with the Steam store API:

| Steam app | Store name | Full game |
|---:|---|---:|
| `3085820` | BlazBlue Entropy Effect - Rachel Character Pack | `2273430` |
| `3422870` | BlazBlue Entropy Effect - Hazama Character Pack | `2273430` |
| `3681910` | BlazBlue Entropy Effect - Bullet Character Pack | `2273430` |
| `4212180` | BlazBlue Entropy Effect - Naoto Character Pack | `2273430` |

Each pack contains exactly one Prototype (character) plus cosmetic extras (palettes,
avatar, avatar trail). There is no "all characters" season pass row in `BaseActorConf`;
a store bundle simply grants the individual app ids, and Steam reports each one through
`BIsDlcInstalled`. Partial ownership is therefore normal and must be checked per
character.

The four rows are also the only `BaseActorConf` rows with non-zero DLC ids. ICEY
(`103701`) and The Prisoner (`103801`) are `unlockType = 6` (server/special) and cost
`4091`/`4092`; they are **not** DLC characters. All other 11 rows are
`unlockType = 0` and cost `4001`.

### 3.2 `ContentUnlockConf` rows (the actual gate)

`ContentUnlockUtil.IsUnlock(...tags)` returns true when **any** tag has a row whose
conditions all pass. For a DLC character the actor carries several alternative tags; on a
PC store build only the matching store row can pass:

```text
DLC_RC  Platform Pc + Macro USING_STEAM + Dlc 3085820   (needInit=true)
DLC_RC  Platform Pc + Macro USING_WEGAME + Dlc 2002208  (needInit=true)
DLC_RC  Platform Pc + Macro USING_TAPTAPPC + Dlc 552    (needInit=true)
DLC_RC  Platform Pc + Macro UNITY_EDITOR                 (needInit=true; editor only)
DLC_RC  Macro USING_TRIAL                                (needInit=false; trial build)
```

The same pattern exists for `DLC_HZ`, `DLC_BL`, `DLC_NT` and their `Task_*` twins. The
`needInit=true` flag is what makes `CheckActor` auto-grant the character when the tag is
unlocked.

The console rows are separate and use `GameConsole` + `UNITY_PS5` / `UNITY_SWITCH` with
different ids (`9100001`–`9100044`, `1`–`44`). `DLCIdToPlatformDLCIdConf` maps those
console ids to SKU names (`GREATACTGAMEDLC1`, …); **it has no PC role** and no JS reader
in this build.

### 3.3 Other DLC content (not characters)

The same table also defines non-character DLC. These do not affect the AP character pool,
but a complete warning should mention them if the seed ever includes cosmetics/music:

| Tag | Steam id | Contains |
|---|---:|---|
| `DLC_FIRST` | `2771130` | Launch Exclusive Content (avatars, wallpapers, art book, Soundtrack X) |
| `DLC_MusicA` | `2771140` | Soundtrack A |
| `DLC_MusicB` | `2872920` | Soundtrack B (free; installed on the tested profile) |
| `DLC_MusicC` | `4372020` | Soundtrack C |
| `DLC_BBEEX_X_Palette` | `4372140` | collaboration palette |

DLC **skins and avatars** are handled by `SkinUnlockConf` and a different path:
`ModelPlayer.CheckAvatarSkinRecordWithDLC` reads `s.steamDlcId` **unconditionally** (not
through `SdkManager.Platform`), so on non-Steam platforms a DLC skin may fail or be
granted wrongly. This is a game-side limitation, not an AP one; record it and do not build
platform-general skin logic on it.

## 4. Where the game checks DLC

### 4.1 Login: `ModelPlayer.CheckActor`

`ModelPlayer.Login` calls `CheckActor()` before `InitDungeonMode`, `LoginRestorePurchase`
and the rest of the login migrations (`server/model/player.js`). The relevant logic is:

```js
Xlsx.BaseActorConf.All.forEach(e => {
  if (e.contentTag.length == 0) return;
  const count = this.GetBaseActorCount(e.actorId);
  const s = ContentUnlockUtil.IsUnlock(...e.contentTag);
  if (s.unlock) {
    if (s.needInit && count == 0)
      this.AddResource(PlayerInitialize, BaseActor(e.actorId));
  } else if (count == 1) {
    delete this.baseActorPack.dict[e.actorId];
    // if that actor is the active Breed/Explore run actor: clear/reset the run
    // if that actor is the active Boss Rush fes actor: clear Boss Rush
  }
});
```

Consequences:

1. **Grant:** every installed DLC character is granted on login, free and without the AP
   item (`needInit=true`). The probe confirmed Rachel/Hazama/Bullet appear in the owned
   actors after login on a vanilla save.
2. **Revoke:** a DLC character whose pack is missing is deleted from the save. The probe
   confirmed Naoto was absent and `IsDlcLock=true`.
3. **Run loss:** if the deleted character is the current `ModelBreedDungeon` actor, the
   dungeon is cleared (`BreedDungeon.Clear()`), and the Explore dungeon is reset if it was
   initialized. Boss Rush is cleared if it was using that actor. This is more than a
   missing character: an in-progress run can be wiped.
4. There is no exception, crash or error dialog; the actor simply disappears.

### 4.2 Run entry: `ModelBreedDungeon.BreedDungeonEnter`

`BreedDungeonEnter` validates every selected actor (main, FES factors, co-op partner):

```js
for (const id of [actorId, ...factorActorUid.map(uid => GetFesActor(uid).id), otherActorId, ...]) {
  const conf = Xlsx.BaseActorConf.Get(id);
  if (conf.contentTag.length > 0 && !ContentUnlockUtil.IsUnlock(...conf.contentTag).unlock)
    return ServerUtils.MakeRet(false, EErrorCode.Dlclimit, "no dlc");
}
```

`EErrorCode.Dlclimit` is `650`. This is the hard stop for a run: a DLC character whose
pack is missing cannot enter a run even if the mod forced the actor into the save.

### 4.3 Other entry points

The same `contentTag` + `Dlclimit` check exists in:

| Path | Function |
|---|---|
| Boss Rush (solo/co-op) | `ModelBattleBossRush.InitBossRush` (`server/model/battlelbossrush.js`) |
| Battle Challenge | `ModelBattleChallenge.Enter` (`server/model/battlechallenge.js`) |
| FES actor selection UI | `SceneUIFesSelect` / `ActorUtil` (DLC pages use `FesActorPageUnlockConf`, not character rows) |

Team and co-op Breed go through the same `BreedDungeonEnter` with `otherActorId`, so the
check covers them too.

### 4.4 Hero select and the `4001` economy

* `BattlePrepareUtil.GetBaseActorUnlockState` returns `{locked, lockByDlc, reqDecoder…}`.
* `SceneUIHeroSelect.OnBtnChange` shows the DLC purchase button when `lockByDlc` and hides
  the money row; `OnUnlockClick` opens `ShowDlcBox` (`ShowPurchaseDlcDiaBoxById`).
* `CheckCanUnlock` returns false when `lockByDlc`, so the `ApiResourceConvert` UI path
  cannot spend `4001` on a DLC character even though `ResourceConvertConf` still lists
  `4001` ×1 for all four.
* The server handler `HandleApiResourceConvert` (`server/views/resconverter.js`) checks only
  the table row and the resources; it does **not** check DLC. A mod that calls
  `ApiResourceConvert` directly, or `ChangeBaseActor`/`AddResource`, bypasses the UI gate
  and creates an actor that login or run entry will revoke/reject.

### 4.5 Skins, avatars and music

* `ModelPlayer.CheckAvatarSkinRecord` iterates `SkinUnlockConf`; DLC rows are processed by
  `CheckAvatarSkinRecordWithDLC`, which grants the skin/avatar when
  `SdkManager.IsDlcInstalled(skin.steamDlcId)` and otherwise records it as locked. Note the
  hard-coded `steamDlcId` (see §3.3). The same pass **revokes** every skin/avatar whose
  `contentTag` gate fails at each login, so a console/DLC colour must never be granted;
  [Discovery 47](47-non-dlc-colours.md) classifies the 140 character colours (83 non-DLC,
  65 safely grantable).
* `ModelPlayer.CheckMusicPlayerStatus` and `MusicPlayerUtil` treat
  `EMusicUnlockType.DlcOnly` as "visible only when the DLC is installed"; `DLC_MusicB` was
  installed on the tested profile.
* These do not affect the AP character pool, but they show the same entitlement API and
  the same auto-grant pattern.

## 5. What happens with an unowned DLC character in a save

The sequence on an existing save that owns a DLC actor but no longer has the pack:

1. Save loads; `ModelPlayer.Login` runs `CheckActor`.
2. `ContentUnlockUtil.IsUnlock(DLC_*)` is false; the actor is deleted from
   `baseActorPack.dict`.
3. If the actor is the current run's actor, `BreedDungeon.Clear()` runs and Explore is
   reset; Boss Rush is cleared if it used that actor.
4. The hero select shows the character as locked by DLC; it cannot be selected or
   unlocked with `4001`.
5. If a mod or an old save somehow selects it, `BreedDungeonEnter` returns
   `Dlclimit` / "no dlc" and the run does not start.

There is no crash and no save corruption, but there **is data loss** if a run was in
progress with that character. For an AP seed this can also be a soft-lock: the character
item can never be used, and if the seed's logic requires that character or the victory
requires a number of usable characters, the seed is unwinnable.

## 6. Runtime verification

### 6.1 Method

A throwaway read-only BepInEx probe (`BbEeDlcProbe`, built outside the repository and
removed after the session) evaluated one JS snapshot per `JsEnv` after `GameGlobal.IsReady`
and wrote `BepInEx/config/BbEeDlcProbe/env0-0.json` (title) and `env0-1.json` (lobby). It
only read:

* `NOAH.Criteria` / `NOAH.Predefine` flags and `SdkManager` state;
* every `BaseActorConf` row: ids, `unlockType`, `contentTag`, platform DLC ids,
  `GetActorDLCId`, `IsDlcInstalled`, `DB.BaseActor` ownership, `ContentUnlockUtil.IsUnlock`,
  `ActorUtil.IsDlcLock` and `BattlePrepareUtil.GetBaseActorUnlockState`;
* every `ContentUnlockConf` row with a DLC condition or a `DLC_*`/`*_Phy_` tag;
* `SkinUnlockConf` DLC rows, `FesActorPageUnlockConf`, the four `ResourceConvertConf` rows
  and the relevant localization strings.

No model was written, no item was granted, and the plugin folder is empty again.

### 6.2 Confirmed values (Steam profile)

| Fact | Observed |
|---|---|
| Platform | `Steam` (`platform=1`, `IsSteam=true`, no Xbox/PS/mobile/Ohos/Switch) |
| SDK | `present=true`, `initialized=true`, `loggedIn=true`, `isCrack=false` |
| DLC purchase box | `CheckShowDlcOurchaseBox=true` |
| DLC actors | Rachel `100401`, Hazama `101401`, Bullet `102201`, Naoto `103101`; all `unlockType=4`, `needInit` false on the row but `contentUnlock.needInit=true` |
| Installed packs | Rachel `3085820`, Hazama `3422870`, Bullet `3681910` → `true`; Naoto `4212180` → `false` |
| Content gates | `DLC_RC`/`DLC_HZ`/`DLC_BL` unlock true; `DLC_NT` unlock false; `isDlcLock` false/true accordingly |
| Save ownership | after login: Noel, Rachel, Hazama, Bullet, RM, Es, Mai; **Naoto absent** |
| UI state | `lockByDlc=true` for all four before login; false for the three installed packs after login; Naoto remains `lockByDlc=true` and `isDlcLock=true` |
| `ResourceConvertConf` | all four DLC actors: `Item 4001` ×1 |
| FES pages | 1 default page + score pages 10k/30k; no DLC page in this build |
| `DLCIdToPlatformDLCIdConf` | 44 console rows (`9100001`→`GREATACTGAMEDLC1`, …); no PC ids, `xboxDlcId` empty |
| Localization | `Dlc_PurchaseTip = "Unlock with relevant DLC"`; `Dlc_TryPurchaseDlc` opens the store ("Would you like to open Steam now?…") |

The probe also showed `IsDlcInstalled` returning `true` for a few small ids that only appear
in Switch-gated rows. That is not a BBEE entitlement; `IsDlcInstalled` is a generic
platform license check and does not verify that the id belongs to this game. **Only
evaluate ids from rows whose platform macro applies.**

### 6.3 Not verified

* WeGame, PlayStation, Switch and Taptap entitlement results (no access).
* Xbox PC / GameCore: the `XBOXPC_Phy_BASE_NOT_INIT` tag has no DLC condition. If that
  platform macro is active, the tag alone unlocks the actor, so the character may be
  granted without a DLC check. This is reasoned from the table and needs a separate
  runtime test if Xbox support is ever added.
* Mobile/Ohos: DLC conditions are bypassed (`IsOhos` returns true) and the mobile economy
  is `ActorConfig.paid`; out of V1 scope.
* A **fresh** save with a missing DLC was not created. The tested profile already had the
  three packs installed, which is why Naoto was the only DLC-locked case. The actual
  deletion/revocation path in `CheckActor` was reasoned from the code, not exercised (no
  owned actor had a missing pack).

## 7. Recommended early-warning flow

### 7.1 Contract between the AP world and the mod

The world should include the character selection in `slot_data`, because the mod cannot
infer the seed's item pool from the AP protocol:

```json
{
  "characters": [100101, 100401, 101401, 102201],
  "starting_character": 100101,
  "dlc_characters": [
    {"actorId": 100401, "name": "Rachel Alucard", "steamDlcId": 3085820, "wegameDlcId": 2002208},
    {"actorId": 101401, "name": "Hazama",         "steamDlcId": 3422870, "wegameDlcId": 2002374}
  ]
}
```

`dlc_characters` is derived by the world from the same generated data it uses for items;
it is authoritative for "which included characters are DLC", not for "which are owned".
`starting_character` must be part of the list and is the most urgent case: if it is a
missing DLC character, the player cannot start a run at all.

### 7.2 World-side (generation time — the only pre-generation check)

The AP server cannot query the player's Steam account, so the best available check is a
declaration:

* Add an option such as `dlc_owned` (a list/set of the four packs) or a set of
  per-character toggles, with clear YAML descriptions naming the Steam packs.
* In `generate_early`, if a character in `characters` or `starting_character` is a DLC
  character and is not in `dlc_owned`, raise an `OptionError` with the pack name. This
  catches the mistake **before** the multiworld is generated, which is the issue's
  preferred place.
* Publish the final `characters` / `starting_character` / `dlc_characters` in `slot_data`.
* Keep the self-declaration honest in the docs: it is a convenience, not a security
  boundary. The mod check is the authority.

### 7.3 Mod-side (connect time — authoritative)

Run this before creating/loading the AP save and before applying any item:

1. Wait until `GameGlobal.IsReady` and `SdkManager.Instance != null`
   (`IsInitialized()` true); the probe had both at the title screen. The call is a native
   platform call, so run it on the Unity main thread: the AP client's background thread
   must queue the check instead of calling it directly.
2. For each entry in `slot_data.dlc_characters`:
   * `ulong id = SdkManager.Platform switch { Steam => steamDlcId, WeGame => wegameDlcId, PlayStation => psDlcId, NintendoSwitch => nsDlcId, _ => 0 }`.
   * `bool owned = id != 0 && SdkManager.Instance.IsDlcInstalled(id)`.
   * Cross-check with `ActorUtil.IsDlcLock(actorId)` when the JS tables are available; a
     disagreement means the mod's data file is out of date and is worth logging.
3. Build the missing list. If it is non-empty:
   * **Default: block.** Do not start the AP session, do not load/create the AP save,
     do not apply items. Show the modal (§7.4) and disconnect.
   * Optional `DlcValidationMode = Warn`: allow the session but mark the affected
     characters as "unavailable" and never grant their items. Only use this for debugging;
     it can produce an unwinnable seed.
4. Also check **before login** for saves that already own DLC characters: if
   `ActorUtil.IsDlcLock(actorId)` is true for an owned actor, warn that `CheckActor` will
   remove it and may clear the current run. This is read-only and does not need the seed.
5. When a DLC character item arrives later (legacy world without `dlc_characters`), check
   the entitlement **before** calling `ChangeBaseActor`/`AddResource`. If missing, keep the
   item unapplied/pending and show the same warning; do not let the game revoke it on the
   next login.

The earliest possible point is the title screen, before login: `SdkManager` is already
initialized, and nothing in the check writes the save. The only missing input is the seed
selection, which arrives at AP connect.

### 7.4 Warning surface

Use a blocking native `DialogBox` (see discovery 14), not a game toast:

```text
Archipelago: missing character DLC
──────────────────────────────────
This seed includes characters from DLC you do not own:
  • Rachel Alucard  — BlazBlue Entropy Effect - Rachel Character Pack (Steam 3085820)
  • Naoto Kurogane  — BlazBlue Entropy Effect - Naoto Character Pack  (Steam 4212180)

The game cannot grant or use these Prototypes. The seed may be unwinnable,
and an in-progress run that uses one of them can be cleared on the next login.

[Open DLC page]  [Disconnect]
```

* The "Open DLC page" action can call
  `SdkManager.LaunchSdkBrowser(OpenDlcPage, id.ToString(), "")` or plain
  `U.ShowPurchaseDlcDiaBoxById(id)`, one per missing pack.
* Log a single `[AP][DLC]` warning with actor ids, pack ids and the platform; do not log
  account names or Steam ids of the user.
* Keep the dialog modal and blocking by default: an AP seed with a missing starting
  character cannot start, and a seed with missing character items can be unwinnable.

### 7.5 Remediation text

* Buy and install the missing pack in the store, restart the game (the entitlement is read
  at login), then reconnect.
* Or regenerate the seed with those characters disabled: remove them from the character
  list / `starting_character`, or set the YAML `dlc_owned` option so the world excludes
  them at generation time.
* Never edit the save to force the actor; `CheckActor` will remove it and the run entry
  will return `Dlclimit`.

## 8. Where the check belongs

| Layer | Can it check ownership? | What it should do |
|---|---|---|
| AP world / YAML | **No** — generation runs server-side and has no access to the player's store account. | Validate a self-declared `dlc_owned`, exclude unowned DLC characters from generation, publish `dlc_characters` and `starting_character` in `slot_data`. |
| Mod / client | **Yes** — `SdkManager.IsDlcInstalled` is a local platform call. | Authoritative check at connect, before save load/apply; block by default; warn on already-owned save actors; re-check on item receipt. |
| Both | — | The world prevents most mistakes at generation time; the mod catches lies, changed libraries and old seeds. This is the recommended split. |

There is no supported way to "report ownership to the server before generation" in
Archipelago. The server does not expose the player's machine, and `slot_data` is produced
by the world at generation time. Do not try to validate entitlement in the world beyond the
declaration.

## 9. Platform variants and partial ownership

| Platform | `SdkManager.Platform` | Character id source | Purchase UI | Status |
|---|---|---|---|---|
| Steam | `Steam` | `BaseActorConf.steamDlcId` | yes (`OpenDlcPage`) | **verified** |
| Steam China | `SteamChina` / `IsSteamChina()` | `steamDlcId` via `ContentUnlockConf` | `GetActorDLCId` does **not** handle `SteamChina` (returns -1) | reasoned; use the table id directly |
| WeGame | `Wegame` | `BaseActorConf.wegameDlcId` | yes | table + store id, not runtime-tested |
| PlayStation | `PlayStation` | `BaseActorConf.psDlcId` | yes; `LoginRestorePurchase` | table only |
| Nintendo Switch | `NintendoSwitch` | `BaseActorConf.nsDlcId` | yes | table only |
| Taptap PC | `TaptapPc` | `ContentUnlockConf` ids `552`–`557`; `GetActorDLCId` returns -1 | no (`CheckShowDlcOurchaseBox=false`) | table only |
| Xbox PC / GameCore | `Xbox` / `IsXboxEdition` | no `BaseActorConf` field; `XBOXPC_Phy_*` tag | no | **different path; not covered** |
| Mobile / Ohos | `Mobile` / `IsOhos` | `ActorConfig.paid` + `ResourceConvertConf`; DLC conditions bypassed | mobile store | out of V1 |

Partial ownership: check each character independently. The four packs are separate store
apps; owning Rachel does not imply owning Naoto. A Steam bundle simply grants the
individual apps, and `BIsDlcInstalled` reports each one separately. There is no global
"BBEE DLC" flag.

"EA" (as written in the issue) does not exist for this game. The stores in this build are
Steam, WeGame, Taptap, PlayStation, Switch, Xbox and mobile.

## 10. Pitfalls

1. **`lockByDlc` does not mean "DLC missing".** It means "DLC actor", and it is true even
   when the pack is installed but the actor is not granted yet. Use `IsDlcLock` or
   `IsDlcInstalled`.
2. **`CheckActor` auto-grants installed DLC characters at login.** This bypasses AP
   character items. #3 must block the DLC `needInit` grant (or the AP seed must exclude
   DLC characters). Do not treat the vanilla owned set as the AP starting set.
3. **`CheckActor` can clear a run.** Revoking a DLC actor deletes the actor and clears the
   Breed/Explore dungeon using it. A missing DLC is not just "one character unavailable";
   it can destroy an in-progress run.
4. **`ApiResourceConvert` has no DLC check.** The UI refuses `lockByDlc` characters, but
   the server handler does not. A mod that grants the actor directly bypasses the gate and
   will be revoked at the next login or rejected at run entry.
5. **`Dlclimit` is the run gate.** `EErrorCode.Dlclimit = 650` is returned by
   `BreedDungeonEnter`, Boss Rush and Challenge. Force-granting the actor does not make the
   run start.
6. **`IsDlcInstalled` is a generic platform licence check.** It returned true for small ids
   that only exist in Switch rows. Only use ids from the platform-matched
   `ContentUnlockConf`/`BaseActorConf` rows.
7. **`GetActorDLCId` does not handle every platform.** It switches only on
   Steam/WeGame/Switch/PlayStation, and not `SteamChina`, `TaptapPc`, `Xbox` or mobile.
   Read the matching table field or `ContentUnlockConf` row instead of assuming.
8. **`CheckAvatarSkinRecordWithDLC` hard-codes `steamDlcId`.** Do not copy this pattern for
   cross-platform character checks.
9. **`DLCIdToPlatformDLCIdConf` is console packaging metadata.** Its `platformDlcId` values
   are SKU names, not numeric PC store ids; it has no JS reader.
10. **The trial/editor rows auto-unlock DLC.** `USING_TRIAL` and `UNITY_EDITOR` rows have
    no DLC condition. Do not run the entitlement check on a trial/editor build and assume
    it reflects a retail account.
11. **`IsDlcInstalled` answers owned+installed, not "owned but not downloaded".** On Steam
    the DLC content is in the base game, so this is fine; on other stores it may be a
    different state.
12. **`LoginRestorePurchase` runs after `CheckActor`.** On platforms where purchases are
    restored at login, `CheckActor` has already evaluated the tags. Do not rely on a
    restore that happens later in the same login for the first check.

## 11. Evidence index

### C# (from `dlls/`, metadata; inspected with `ilspycmd` in Docker)

| Symbol | Assembly / notes |
|---|---|
| `SdkManager : SingletonBehaviour<SdkManager>` | `Assembly-CSharp`; `Platform`, `IsDlcInstalled(ulong)`, `TryInstallDlc(ulong,bool)`, `IsInitialized()`, `IsLoggedIn`, `LoginRestorePurchase()`, `LaunchSdkBrowser` |
| `SdkInterface` | `Assembly-CSharp`; abstract native `IsDlcInstalled(ulong)`, `TryInstallDlc(ulong,bool)` |
| `Steamworks.SteamApps` | `com.rlabrecque.steamworks.net.dll`; `BIsDlcInstalled(AppId_t)`, `GetDLCCount()`, `BGetDLCDataByIndex(...)` |
| `NOAH.Criteria` | `NOAH.Native.Runtime`; `ArcPlotAsMainPlot`, `UseArcPlot`, `UseMobileData`, `UseXboxLive`, `IsXboxEdition` |
| `NOAH.Predefine` | `Assembly-CSharp`/NOAH; `IsSteam`, `IsXbox`, `IsPS5`, `IsMobile`, `IsOhos`, `IsSwitch`, `IsConsole` |
| `DLCIdToPlatformDLCIdConf` | `Assembly-CSharp` protobuf; `dlcId`, `platformDlcId`, `xboxDlcId` (console SKU names) |

### JS (decrypted `js_dump`)

| Symbol | File |
|---|---|
| `GetActorDLCId`, `GetSkinDLCId`, `GetSkinDLCByUnlockConf`, `ShowPurchaseDlcDiaBoxById`, `CheckShowDlcOurchaseBox`, `ContentUnlockUtil.IsUnlock` / `CheckTag` | `core/util.js` |
| `ActorUtil.IsDlcLock`, `UnlockedFesActorPageCount`, DLC page tips | `core/actorutil.js` |
| `BattlePrepareUtil.GetBaseActorUnlockState` | `gameplay/battlebreedprepare/battleprepareutil.js` |
| `SceneUIHeroSelect.CheckCanUnlock`, `OnUnlockClick`, `OnBtnChange`, `ShowDlcBox` | `gameplay/battlebreedprepare/sceneuiheroselect.js` |
| `ModelPlayer.Login`, `CheckActor`, `ChangeBaseActor`, `CheckAvatarSkinRecord`, `CheckAvatarSkinRecordWithDLC`, `CheckMusicPlayerStatus` | `server/model/player.js` |
| `ModelBreedDungeon.BreedDungeonEnter` | `server/model/breeddungeon.js` |
| `ModelBattleBossRush.InitBossRush` | `server/model/battlelbossrush.js` |
| `ModelBattleChallenge.Enter` | `server/model/battlechallenge.js` |
| `HandleApiResourceConvert` (no DLC check) | `server/views/resconverter.js` |
| `EResourceUnlockType.Dlc=4`, `DistributePlatform`, `EErrorCode.Dlclimit=650`, `BaseActorConf`, `ContentUnlockConf`, `SkinUnlockConf`, `DLCIdToPlatformDLCIdConf` | `gen/pbdef.js` |
| Table classes | `gen/xlsx.js` |

### Runtime probe (outside the repository, removed)

* `BbEeDlcProbe` — read-only DLL + JS snapshot; output `env0-0.json` (title) and
  `env0-1.json` (after login), kept outside the repo because they contain save-specific
  ownership data.
* Steam store API confirmed the four Steam app ids (`3085820`, `3422870`, `3681910`,
  `4212180`) and their pack names.

## 12. Implementation checklist

For the AP client / character implementation:

1. Add `dlc_characters` (actor id, display name, platform ids) to the shared data file and
   to `slot_data`; include `characters` and `starting_character`.
2. At connect, before creating/loading the AP save, wait for `SdkManager.Instance` and run
   the per-character entitlement check. Block on missing packs by default.
3. Show a blocking native dialog with names, pack names, store ids and remediation; log one
   warning. Offer "open DLC page" and "disconnect".
4. On item receipt for a DLC character, re-check before `ChangeBaseActor`/`AddResource`.
   Keep the item pending if missing; never force the actor.
5. At login, warn if an owned save actor is DLC-locked (the game is about to revoke it and
   may clear the run). This is read-only.
6. Block `CheckActor`'s DLC `needInit` auto-grant (or exclude DLC characters from the AP
   pool) so installed DLC does not bypass AP character items (#3).
7. Add a debug log with `SdkManager.Platform`, `IsDlcInstalled` results and the
   `BaseActorConf`/`ContentUnlockConf` ids used; never log account names.
8. YAML side: add `dlc_owned`, validate at `generate_early`, and document the pack names.
9. Acceptance test on Steam:
   * with all four packs: no warning; DLC characters behave like any other AP item;
   * with one pack missing: connect is blocked, the missing pack/name is correct, no save
     is created/modified, the DLC actor is not granted;
   * a seed that selects a missing DLC as `starting_character` is blocked before login;
   * an installed pack does not auto-grant the character when the AP item has not arrived.

## 13. Cross-issue notes

* **#3 / #5 (characters)** — DLC characters are auto-granted by `CheckActor` when the pack
  is installed, and revoked when it is missing. #3 must gate that path to keep characters
  AP-controlled; #5's starting character must be DLC-checked. #21 supplies the ownership
  check and the mapping.
* **#22 (AP client)** — `slot_data` must carry `characters`, `starting_character` and
  `dlc_characters`; the connect flow must run the DLC check before the AP save is
  created/loaded.
* **#23 / #24 (items/locations)** — character items for missing DLC must not be applied;
  locations that require those characters must not be reachable in the seed.
* **#14 (UI)** — the warning dialog belongs in the native game `DialogBox`; it must be modal and
  available before the in-game lobby is created.
* **#19 (story-free unlock)** — independent; DLC revocation happens in `CheckActor` and is
  not story-driven.
* **#20 (difficulty/heat)** — independent.
* **#9 / #8 (run/boss detection)** — `BreedDungeonEnter` only checks DLC content tags;
  no impact on the run lifecycle hooks.
