# Discovery 05 — No character is unlocked at game start

> Issue: [Magelon-png/BBEeArchipelagoMod#5](https://github.com/Magelon-png/BBEeArchipelagoMod/issues/5)
>
> Goal (corrected): establish the **actual** starting character state of a fresh PC save,
> find every source that grants a character or a character-unlock currency, and define how
> the mod enforces "zero owned characters, including DLC" while the first character is
> provided by Archipelago.
>
> Status: **done** — the premise was corrected with table data from the game bundles and
> code from the JS dump, then validated end to end with a throwaway POC on a fresh AP save
> (§6). The POC was removed afterwards.
>
> **Amended (2026-11-25):** the `slot_data.starting_character` grant below is **adopted
> deliberately**, with one change: the actor is not a fixed choice but the **one drawn per slot**
> from the entitled actors (discovery 23 §3.2, which also defines the one-grant-per-save ledger
> rules). A short-lived alternative — a Bootstrap Character item locked at a `bbee_start`
> location — was implemented as a POC and then rejected in review because it added a fake
> location and coupled playability to the `index: 0` item replay. The firewall (`AddResource`
> filtering, `Item 4001/4091/4092`, DLC auto-grants, conversion block) and every finding in this
> document still apply.

## 0. Answers at a glance

| Question | Answer |
|---|---|
| Is Hibiki unlocked by default? | **No.** The tutorial is a scripted battle with a fixed `HeroID = 102901` (Hibiki) in `window/login.js`; it never grants the actor. That fixed tutorial hero is almost certainly why the old issue assumed Hibiki was unlocked. |
| What does a fresh PC save own? | **No character at all**, except **installed DLC characters**. On a retail PC build `PlayerInitRes` grants no `BaseActor` (only the trial/demo rows do). |
| Where is the "1 character unlock token" at the start? | It is the **Prototype Analyzer** `Item 4001` from **quest 1** (`QuestConf` id 1: target `NpcDialog`, reward `Item 4001` ×1). The intro sequence takes and hands in quest 1 automatically. `PlayerInitRes` only creates a **0-count** `4001` entry; it is not the token. |
| Why do DLC characters appear owned by default? | `ModelPlayer.CheckActor` auto-grants every actor whose `contentTag` is unlocked and `needInit=true`. Installed DLC characters have exactly that tag shape, so Rachel/Hazama/Bullet are granted at login without any Archipelago item. |
| Where is ownership stored? | `ModelPlayerNewBaseActorPack.baseActorPack.dict` (split from `ModelPlayer.data.baseActorPack`); a key present means owned (`STBaseActor`). |
| Can the DLC auto-grant be suppressed without losing the revoke behaviour? | **Yes.** `CheckActor` grants through `ModelPlayer.AddResource(PlayerInitialize, …, BaseActor)`. Filter that exact shape in an `AddResource` wrapper; the `else` branch that deletes actors whose content is locked keeps working. Filtering at `AddResource` also prevents the `ChangeBaseActor` side effects (tasks, quest targets, skin/music refresh) that a delete-afterwards wrapper would leave behind. |
| Can the vanilla token be suppressed? | **Yes.** Filter `Item 4001/4091/4092` in the same `AddResource` wrapper and clear any existing entries at login. This covers quest 1, quest 5, `RecoverPlayerStatus`, the PvE shop and the `PlayerInitRes` zero entry. Also block the conversion path (cross-issue #3). |
| How does the mod grant the first character? | At the `ModelPlayer.Login` postfix, call `AddResource(BaseActor, …, startingCharacter)` with a reason that the firewall does not drop (the POC used `EResourceChangeReason.Gm`). The login response is built after the postfix, so the actor pack already contains it. A grant made **after** login needs `ResourceChange.RC.UpdateChanges(list)` (discovery 19). |
| What happens with zero owned characters? | The UI is designed to stop the player: `ActorUtil.GetListSeedHero` marks every unowned actor `fake`, `SceneUIHeroSelect.PrepareData` selects the first non-fake actor or index 0, `BattlePrepareUtil.GetBaseActorUnlockState` reports `locked=true`, and `BtnConfirm` is hidden while `BtnUnlock` is shown. The player cannot start a run until the mod grants a character. |
| Does the server validate ownership at run entry? | **No.** `ModelBreedDungeon.BreedDungeonEnter` only validates the actor's DLC `contentTag`; it does not check `baseActorPack`. The ownership gate is the client `DB.BaseActor` + hero-select UI. Do not rely on the server as a safety net. |
| What are the V1 starting-character options? | **Random per slot** (default) and **player chosen** (YAML bias), over the entitled actors. There is no vanilla default. Both are the same mod path; the world decides the id and publishes `starting_character` in `slot_data`, and the other N−1 actors become character items (discovery 23 §3.2). Hibiki remains a normal possible choice, without special status. |

**Recommendation:** keep the AP save character-empty and grant exactly one
`starting_character` from `slot_data` at the login seam. Suppress all game-init
`BaseActor` grants and all character-unlock currency at `ModelPlayer.AddResource`, block the
vanilla `ApiResourceConvert` path (#3), and treat DLC ownership as a prerequisite (#21).
The runtime POC validated the whole sequence on a fresh AP save: only `102901` was owned,
the item pack was empty, and the tutorial was skipped.

## 1. Summary

The issue's original premise ("Hibiki is unlocked by default") was wrong. The actual
starting state has three separate facts, and they were previously conflated:

1. **No character is granted on a fresh PC save.** `PlayerInitRes` has 45 rows; on the
   retail PC platform the only applicable row (`contentTag = PlotDialogue1`) grants a plot
   fragment, 200 coins and an `Item 4001` with **no count**. The `BaseActor` rows are
   gated by `TrialVersionContent` / `DemoVersionContent`, which are not unlocked on a full
   PC build. A `4001` entry with count 0 is created, but it is not a usable token.
2. **The player gets one token from the story, not from the character system.** Quest 1
   (`QuestConf` id 1) targets an NPC dialogue and rewards `Item 4001` ×1. The intro sequence
   takes and hands in quest 1; the runtime log shows the reward arriving with
   `EResourceChangeReason.Quest = 680` immediately after the intro dialogue windows.
   That is the "1 character unlock token at the start".
3. **The only characters actually owned at the start are the installed DLC characters.**
   `ModelPlayer.CheckActor` auto-grants every actor whose `contentTag` is unlocked and
   `needInit=true`. On the test profile that granted Rachel `100401`, Hazama `101401` and
   Bullet `102201`; Naoto `103101` was not installed and stayed locked.

The tutorial battle shows Hibiki because `window/login.js` creates
`BattleContextBase { HeroID = 102901, BattleJsClass = "GamePlay/Battle/BattleTutorial" }`.
A fixed battle hero is not an owned actor. The POC confirmed this on a fresh save: after
login it owned nothing (`pre-owned=`), then owned only the AP-granted `102901`.

Consequently the enforcement is not "lock Hibiki". It is:

* suppress every game-init `BaseActor` grant (DLC included),
* suppress every character-unlock currency grant and clear any existing currency,
* grant the `slot_data.starting_character` from the mod,
* block the vanilla conversion path (cross-issue #3),
* keep the DLC entitlement check (cross-issue #21).

## 2. The actual starting state

### 2.1 `PlayerInitRes` grants no character on retail PC

The table was extracted from the game bundles and decoded with the game's own protobuf
schema (45 rows). The applicable PC row is:

| `contentTag` | Resource |
|---|---|
| `PlotDialogue1` | `PlotFragment` 1001 ×1 |
| `PlotDialogue1` | `Currency` 1 ×200 |
| `PlotDialogue1` | **`Item` 4001, no count (0)** |

Every `BaseActor` row in the table is gated by `TrialVersionContent` or
`DemoVersionContent` (15 + 3 rows). No full-PC tag grants a character.

`ModelPlayer.InitPlayerResource` applies a row when its `contentTag` is unlocked and its
tag is not yet in `baseInfo.resTag`:

```js
InitPlayerResource() {
    for (const row of Xlsx.PlayerInitRes.All) {
        if (!ContentUnlockUtil.IsUnlock(row.contentTag).unlock) continue;
        if (this.baseInfo.resTag.includes(row.contentTag)) continue;
        this.AddResource(PlayerInitialize, 0, row.res);
        ...
    }
}
```

The runtime log confirms the `4001` call:

```text
drop-currency-grant:4001:reason=10:count=0
```

`reason=10` is `EResourceChangeReason.PlayerInitialize`. The zero-count entry is a UI
placeholder, not an unlock token (`ChangeItem` creates a dict entry with `count = 0`).

### 2.2 The tutorial uses Hibiki, but does not unlock her

`window/login.js` (and `gameplay/trialversionutil.js`) creates the tutorial battle with:

```js
const ctx = new GamePlay.BattleContextBase();
ctx.HeroID = 102901;                                   // Hibiki
ctx.BattleJsClass = "GamePlay/Battle/BattleTutorial";   // or _Console
```

The battle is a scripted stage. No `ChangeBaseActor` / `AddResource(BaseActor)` call is
associated with it. This is the source of the wrong assumption: Hibiki is *visible and
playable in the tutorial*, not *owned*.

### 2.3 The starting token is quest 1's reward

`QuestConf` id 1:

```json
{
  "id": 1,
  "platform": "Pc",
  "target": [{ "type": "NpcDialog", "maxProgress": 1 }],
  "reward": [{ "type": "Item", "id": 4001, "count": 1 }],
  "priority": 1,
  "isMainQuest": true,
  "questType": "Main",
  "dialogData": [{ "handInNpcId": 402, "dialogGroup": 1 }]
}
```

`ModelQuest.GetCurrentQuestInfo` takes the configured init quest
(`Misc.questMisc.initQuestId = 1`) when it is missing:

```js
if (notTaken && Xlsx.QuestConf.Get(initQuestId, ...)) {
    this.Take(initQuestId);   // state = InProgress
}
```

The intro sequence completes it. The POC log shows the grant immediately after the
`PlotDialogue` / `QuestList` windows (the exact scripted hand-in trigger is game-side; quest 1
is the only applicable quest at that point):

```text
drop-currency-grant:4001:reason=680:count=1
```

`reason=680` is `EResourceChangeReason.Quest`; `ModelQuest.HandIn` calls
`AddResource(Quest, id, ...row.reward)`. At the login inside `ModelPlayer.Login` the quest
was still `None` (`quest1=0`); the hand-in happens later in the lobby intro. This matters:
**clearing the token only at save creation is not enough**, because the intro grants it
after login.

Other `4001`/`4091`/`4092` sources:

| Source | Grant | Notes |
|---|---|---|
| `QuestConf` | 10 quests × `4001` ×1 (1, 5, 6, 10, 15, 20, 24, 28, 1003, 1007) | quest 1 is the intro one; the rest are story |
| `QuestConf` | quests 3003/3101 → `4091`/`4092` ×1 | ICEY / The Prisoner |
| `ModelPlayer.RecoverPlayerStatus` | `4001` ×1 | only when quest 5 is `Reward`, exactly 1 owned actor and no analyzer |
| PvE shop | `4001` purchases | currency economy, not a story grant |
| `ModelPlayer.SetEaResourcePrototypeAnalyzer` | `4001` | EA-account inheritance/migration; bypasses `AddResource` |
| `PlayerInitRes` | `4001` count 0 | placeholder entry, not a token |

### 2.4 Installed DLC characters are the real default unlocks

`ModelPlayer.CheckActor` runs on every login:

```js
CheckActor() {
    Xlsx.BaseActorConf.All.forEach(e => {
        if (e.contentTag.length == 0) return;
        const count = this.GetBaseActorCount(e.actorId);
        const s = ContentUnlockUtil.IsUnlock(...e.contentTag);
        if (s.unlock) {
            if (s.needInit && count == 0)
                this.AddResource(PlayerInitialize, 0, BaseActor(e.actorId));
        } else if (count == 1) {
            delete this.baseActorPack.dict[e.actorId];
            // clear Breed/Explore/Boss Rush if the removed actor was active
        }
    });
}
```

The POC log shows the three installed DLC grants being dropped:

```text
drop-init-actor:100401:reason=10
drop-init-actor:101401:reason=10
drop-init-actor:102201:reason=10
```

This is vanilla behaviour ("buying the pack gives the character") but it bypasses the AP
character items. It is the only *actual* default character unlock in the game. Naoto
(`103101`) was not installed and was not granted; see discovery 21 for the entitlement
mapping and `lockByDlc` trap.

### 2.5 A zero-character save is intentionally stuck at hero select

`ActorUtil.GetListSeedHero` returns every `BaseActorConf` row and marks the ones without a
`DB.BaseActor` entry as `fake`:

```js
for (const conf of Xlsx.BaseActorConf.All) {
    let data = DB.BaseActor.GetData(conf.actorId);
    if (data == null) { data = new BaseActor({ id: conf.actorId }); data.fake = true; }
    else data.fake = false;
    ...
}
```

`SceneUIHeroSelect.PrepareData` selects the first non-fake hero, else index 0. With zero
owned actors, index 0 is a locked/fake hero. `BattlePrepareUtil.GetBaseActorUnlockState`
sets `locked = true` when `DB.BaseActor.GetData(id)` is missing, and `OnBtnChange` hides
`BtnConfirm` / `BtnFight` while showing `BtnUnlock`. The player therefore cannot start a
run without a character. The AP starting grant must happen before the prep room is used.

`ModelBreedDungeon.BreedDungeonEnter` is not a safety net: it only checks the actor's DLC
`contentTag`, then validates the run state. It does not check `baseActorPack`. A direct
server call with an unowned actor would be accepted; the UI is the ownership gate.

## 3. Every character / currency write path

| Path | Writes | Default on a fresh PC save? | Suppression / handling |
|---|---|---|---|
| `ModelPlayer.InitPlayerResource` (`PlayerInitRes`) | any `STResource` | only `4001` count 0 (PC row) | `AddResource` firewall; the zero entry is harmless but should stay out |
| `ModelPlayer.CheckActor` | `BaseActor` (`PlayerInitialize`) | **yes, installed DLC** | `AddResource` firewall for `BaseActor` + `PlayerInitialize`; keep its revoke branch |
| `ModelPlayer.RecoverPlayerStatus` | `4001` | no (needs quest 5 + 1 actor + no token) | item firewall; does not matter once quests are AP-safe |
| `ModelQuest.HandIn` | quest reward list | quest 1 during the intro (4001 ×1) | item firewall at `AddResource`; never rely on `HandIn` filtering alone |
| `HandleApiResourceConvert` → `ResConverter` → `CostResource`/`AddResource(BaseActor)` | `BaseActor`, costs `4001`/`4091`/`4092` | no (needs a token) | block the handler (#3); the UI also checks `lockByDlc`/`lockByReason` |
| `ModelPlayer.SetEaResourcePrototypeAnalyzer` | `4001` | no on Steam | clear currency at login; EA migration only |
| `ModelPlayer.InitRemoteData` | `BaseActor`/items from player data | mobile only | out of V1 |
| `QuestConf` 3000–3002 | `FesActor` trial (ICEY) | no | not a `BaseActor`; still bypasses the character flow, so #3/#23 should exclude it |
| GM/debug | any | no | development only; not a player path |

`BaseActorConf.unlocked = 1` is **not** ownership. It is a config flag; the owned state is
only the presence of a key in `baseActorPack.dict`.

## 4. Recommended enforcement

### 4.1 Filter at `ModelPlayer.AddResource`, not after `CheckActor`

The clean choke point is `ModelPlayer.prototype.AddResource`, because every game-init
character grant goes through it:

```js
const mp = require('Server/Model/Player').ModelPlayer.prototype;
const origAdd = mp.AddResource;

mp.AddResource = function (reason, reasonParam) {
    const keeps = [];
    for (const r of Array.prototype.slice.call(arguments, 2)) {
        if (!r) continue;
        // no game-init character grants (DLC, trial/demo, future needInit rows)
        if (r.type === EResourceType.BaseActor &&
            reason === EResourceChangeReason.PlayerInitialize) continue;
        // no character-unlock currency, from any source
        if (r.type === EResourceType.Item &&
            [4001, 4091, 4092].includes(r.id)) continue;
        keeps.push(r);
    }
    if (!keeps.length) return [];
    return origAdd.apply(this, [reason, reasonParam].concat(keeps));
};
```

Why this shape:

* `CheckActor`'s **revoke** branch (`delete baseActorPack.dict[...]`) is untouched, so an
  uninstalled DLC is still removed (and the active run still cleared).
* Filtering before the resource handler means `ChangeBaseActor` never runs for an
  auto-grant. Deleting the actor *after* `CheckActor` would still fire
  `GetMbaseActor`/`UnlockP0BaseActor` tasks and the `UnlockMbaseActor` quest target.
* The mod's own grant must use a reason the firewall does not drop. The POC used
  `EResourceChangeReason.Gm`; a dedicated allow flag is equally valid.
* `CostResource` is a different method, so legitimate costs are unaffected. The
  character-unlock conversion is blocked separately (#3).

### 4.2 Clear pre-existing currency at login

The firewall stops new grants but does not remove an entry that already exists (EA
inheritance, a save created before the mod, or a future grant path that bypasses
`AddResource`). Add a `ModelPlayer.Login` postfix that deletes `4001`/`4091`/`4092` from
`this.itemPack.dict` (and logs the count). This also removes the zero placeholder if the
firewall is ever relaxed.

### 4.3 Grant the AP starting character at the login seam

```js
const origLogin = mp.Login;
mp.Login = function () {
    const result = origLogin.apply(this, arguments);
    if (START_ACTOR > 0 && !this.GetBaseActorCount(START_ACTOR)) {
        this.AddResource(EResourceChangeReason.Gm, 0, new STResource({
            type: EResourceType.BaseActor, id: START_ACTOR, count: 1
        }));
    }
    return result;
};
```

Timing and plumbing:

* `HandleApiPlayerLogin.post` calls `ModelPlayer.Instance.Login()` and then
  `BuildResponse`, which copies `ModelPlayerNewBaseActorPack.baseActorPack` into the login
  response. A grant inside the postfix is therefore visible to `DB.BaseActor` without an
  extra change pack.
* A grant made **after** login (e.g. at `GuideManager.GetStatusFromServer`) must apply the
  returned change list with `ResourceChange.RC.UpdateChanges(list)` (discovery 19).
* The grant is idempotent: check ownership first. The POC granted the fixed test actor
  `102901`; production uses `slot_data.starting_character`.
* The grant still fires the normal `ChangeBaseActor` side effects (tasks, skin/music
  refresh). That is correct for a legitimate AP character.
* Do not grant the character with `PlayerInitialize`; the firewall would drop it.

### 4.4 Block the vanilla conversion

`ApiResourceConvert` is the only player-facing way to turn `4001`/`4091`/`4092` into a
character. The server handler has no ownership/DLC check; it only checks the table row and
the resources (discovery 21 §4.4). Block it in `HandleApiResourceConvert.prototype.post`
for any `BaseActorConf` target (or reject all conversion targets in AP mode). The UI will
show a normal error; no character is created. This is issue #3's job, but the token
firewall depends on it for defence in depth.

### 4.5 Existing saves and adoption

The POC used a **fresh** AP save (save namespace `Ap/`, discovery 06). A save created
before the mod, or inherited from vanilla, can already own characters. Do not blindly wipe
the pack: those could be legitimate AP-granted characters. Recommended V1 policy:

1. Track the AP-granted character set (received items + `starting_character`).
2. At AP adoption, remove owned actors that are not in that set; mirror the `CheckActor`
   revoke path for active Breed/Explore/Boss Rush runs.
3. If the save is not character-empty and the AP state cannot be reconstructed, refuse to
   adopt it and start a fresh AP save.

This was **not** exercised by the POC; it is an implementation task, not a discovery
blocker.

### 4.6 Starting-character options (V1)

> **Adopted model (2026-11-25):** discovery 23 §3.2. The actor is **drawn per slot** from the
> entitled actors and published as `slot_data.starting_character`; the other N−1 actors are the
> character items. Nothing is pre-collected on a fresh save: the login grant is what creates the
> first actor. A short-lived alternative (a Bootstrap Character item at a `bbee_start` location)
> was rejected. The table below describes the option surface that survived.

| Option | Who picks the id | Mod behaviour |
|---|---|---|
| Random per slot (default) | the AP world, per-slot RNG from (seed, slot) | grants `slot_data.starting_character` at login |
| Player chosen | the player in the YAML (fixed actor id) | the world excludes that actor from the pool and publishes it; the mod grants it at login |

There is no "vanilla default". Hibiki is a normal character that can be drawn or chosen; she has
no special unlock. The world must exclude unowned DLC from the entitled set (#21) and publish
`starting_character`, `characters` and `dlc_characters`; the mod validates
`starting_character ∉ characters`, grants it **once per save** (ledger-checked), and never
re-grants a different actor into an existing save. `characters` must not include the starting
actor.

## 5. Cross-issue notes

* **#3 (characters)** — this discovery supplies the default-state firewall; #3 owns the
  ongoing AP item application, the `ApiResourceConvert` block and the analyzer sources
  outside the character table (shop, quests).
* **#21 (DLC)** — the DLC auto-grant is the only real default character. #5 suppresses it;
  #21 still validates that an AP DLC character's pack is installed before login and
  rejects a missing starting DLC.
* **#19 (story-free unlock)** — the intro still hands in quest 1 (and grants `4001`). The
  firewall drops the reward; no story write is needed for the character path. The
  `GetTotalBreedTimes` pedestal patch from #19 is independent.
* **#4 (tutorial)** — the tutorial skip is required to reach the lobby without playing the
  fixed-Hibiki battle; it is not a character grant.
* **#22 (AP client)** — `slot_data` must carry `starting_character`; the mod grants it at
  login.
* **#23 (items)** — do not model `4001`/`4091`/`4092` as items. They are vanilla currency
  and are firewalled.
* **V1 milestone** — the "default (Hibiki)" option is removed; only Random / player chosen
  remain.

## 6. Runtime verification (POC)

### 6.1 Method

A throwaway BepInEx plugin (`BbEeCharacterDefaultPoc`, built outside the repository,
removed after the session) was installed on the Steam profile. It:

1. enabled the `Ap/` save namespace from discovery 06, so the test used a fresh AP save
   and the vanilla `Save/` tree was untouched;
2. installed a JS patch in every Puerts environment at boot:
   * the `AddResource` firewall (§4.1),
   * the `Login` cleanup + starting grant (§4.2/§4.3),
   * the tutorial skip from discovery 04,
   * the `ApiResourceConvert` block (§4.4);
3. granted the fixed test actor `102901` (Hibiki) as a stand-in for
   `slot_data.starting_character`;
4. logged every dropped grant and the final owned set.

The old `Ap/` tree from the #6 POC was moved aside first
(`Ap.poc6-backup-20261122`). The test tree was moved to
`Ap.issue5-test-20261122` afterwards; the plugin and its config were removed and
`BepInEx/plugins` is empty again.

### 6.2 Log evidence

```text
[AP-CHAR] save namespace Ap/ installed
[AP-CHAR] env 0: installed=firewall,tutorial,convert-block|log=
[AP-CHAR] env 0: installed=firewall,tutorial,convert-block|log=
  drop-currency-grant:4001:reason=10:count=0,
  drop-init-actor:100401:reason=10,
  drop-init-actor:101401:reason=10,
  drop-init-actor:102201:reason=10,
  quest1=0, pre-owned=, grant-start:102901, owned=102901, analyzer=0, tutorial-skip
[AP-CHAR] env 0: ... drop-currency-grant:4001:reason=680:count=1
```

Interpretation:

| Log | Meaning |
|---|---|
| `4001:reason=10:count=0` | `InitPlayerResource` created the zero placeholder; dropped |
| `100401/101401/102201:reason=10` | `CheckActor` auto-granted the installed DLC characters; dropped |
| `quest1=0` | quest 1 is still `None` at the login seam |
| `pre-owned=` | the save owned no character before the AP grant |
| `grant-start:102901` | the AP starting character was granted |
| `owned=102901` | only the AP character is owned |
| `analyzer=0` | no unlock currency |
| `tutorial-skip` | the fixed-Hibiki tutorial was bypassed |
| `4001:reason=680:count=1` | the intro handed in quest 1 and tried to grant the vanilla token; dropped |

### 6.3 Persisted save

The AP save (`Ap/Save/1`, 5213 bytes) was decoded after the session (LZ4 frame → `DataSave`
→ the game's protobuf types):

| Model | Value |
|---|---|
| `ModelPlayerNewBaseActorPack.baseActorPack.dict` | only `102901` (`STBaseActor`) |
| `ModelPlayerNewItemPack.itemPack` | `{}` (no `4001`) |
| `ModelQuest.quests[1]` | `state = Reward`, progress 1 |
| `ModelTutorial.tutorialSteps.GuideNewbie` | 1 |
| `ModelQuest.quests[2]` | `InProgress` (the normal chain advanced) |
| `ModelBreedDungeon.baseInfo` | `id = 1000` (newbie Normal), `mode = 1`, `actorId = 102901`, `currentPhase = 1`, `finished = false` |

The vanilla `Save/` files kept their original timestamps; the AP tree was the only write.

### 6.4 UI / session

The session reached the lobby with the tutorial skipped, and a run was started with the AP
character. The persisted `ModelBreedDungeon` records dungeon `1000` (newbie Normal), mode 1,
`actorId = 102901`, phase 1, not finished. The hero select had the AP character available
(the save proves it is the only non-fake actor) and no unlock currency. A screenshot-level
check of every locked portrait was not captured; the persisted pack and the `fake` logic in
§2.5 are the objective evidence.

### 6.5 Not verified

* Adoption of a save that already owns characters (the POC used a fresh AP save).
* A DLC character as the starting character (the test used Hibiki).
* A DLC actor granted by an AP item (§6.6 granted a base actor).
* Non-Steam entitlement paths.
* A UI screenshot showing every DLC portrait locked.

### 6.6 Post-login grant POC (2026-11-25)

A second throwaway plugin (`BbEeBootstrapPoc`, built outside the repository) ran **without**
the AP save namespace and **without** the firewall, i.e. on a plain retail profile. It polled
every second until the JS model was ready (`JsEnv.jsEnvs` → `Player.Instance` +
`DB.BaseActor` + `TsDataSaveManager.loaded`), then exposed three keys: F7 grant the
starting-character stand-in `102901`, F8 grant the normal-item stand-in `100101`, F9 report. The
grant is the production shape:

```js
Player.Instance.AddResource(P.EResourceChangeReason.Gm, 0,
  new P.STResource({ type: P.EResourceType.BaseActor, id: id, count: 1 }));
const pack = Player.Instance.GetChangePack();
if (pack && pack.list && pack.list.length) RC.UpdateChanges(pack.list);
```

The final session had **6 selectable characters**, and the count reconciles exactly with
this document:

| Source | Count |
|---|---:|
| DLC auto-grant at login (`CheckActor`, §2.4) | 3 |
| Quest-1 `Item 4001` token, spent on one purchase (§2.3) | 1 |
| F7 starting-character grant | 1 |
| F8 normal-character grant | 1 |
| **Total** | **6** |

```text
POC start: bootstrap=102901 normal=100101
auto: POC_AUTO_SKIP owned=[100301,100401,101401,102201,102801,103401,103501] selectable=7
bootstrap: POC_BOOTSTRAP id=102901 before=0 after=1 owned=[100401,101401,102201,102901] selectable=4
bootstrap: POC_BOOTSTRAP id=102901 before=1 after=1 owned=[100401,101401,102201,102901] selectable=4
normal: POC_NORMAL id=100101 before=0 after=1 owned=[100101,100401,101401,102201,102901] selectable=5
report: POC_REPORT owned=[100101,100301,100401,101401,102201,102901] selectable=6
```

The first `auto` line is a different, already-populated save (7 actors), so the auto-grant
correctly skipped it. The three grants below ran on a fresh slot whose only pre-owned actors
were the 3 DLC ones; `100301` appears in the final report without any POC grant, i.e. it was
bought with the quest-1 token during the session.

Findings:

1. **A character granted after login is usable immediately.** No restart, no relog, no
   scene reload: `AddResource` + `RC.UpdateChanges(GetChangePack().list)` is enough for the
   hero select to see it. This is the seam every per-seed character item, and the
   `slot_data.starting_character` grant, use.
2. **A duplicate grant is a no-op.** The second F7 logged `before=1 after=1`; ownership is a
   keyed map (`baseActorPack.dict`), so re-granting cannot create a second entry. Keep the
   AP-side mirror anyway, for revoke and adoption.
3. **Two independent ownership views agree.** `Player.Instance.baseActorPack.dict` (server
   model) and `DataBinding.DB.BaseActor` (client mirror, `Size()`/`Values()`) both reported
   the 6 owned actors. The cheap post-grant assertion is "server count == client count".
4. **Both vanilla leaks reproduce live on a retail profile.** 3 DLC actors were owned before
   any grant, and the intro handed out `4001` which was spent on a fourth. On an AP save
   that would be **4 characters the world never placed**, which breaks the one-character-
   per-slot contract (a purchased actor is an extra, unearned character). This confirms the
   §4 firewall is a V1 prerequisite, not a hardening nice-to-have.
5. **The firewall must not drop the mod's own reason.** The grant above uses `Gm`; the
   starting-character grant still has to run at the **login seam** (or before the first hero
   select), because zero owned actors hides `BtnConfirm` (§7.9) even though the post-login
   path works.

Caveat for future probes: this POC did not redirect saves (discovery 06), so it wrote the
grants into whatever save was loaded. Run it on a disposable slot only, or install the `Ap/`
namespace first.

## 7. Pitfalls

1. **The tutorial Hibiki is not ownership.** `HeroID = 102901` in `BattleTutorial` is a
   stage fixed hero; no `BaseActor` is written.
2. **`PlayerInitRes` creates a zero-count `4001`, not a token.** `ChangeItem` inserts the
   dict entry with `count = 0`; do not treat its presence as `GetItemCount > 0`.
3. **Quest 1 grants the real token after login.** The hand-in happens during the intro
   plot dialogue (`reason = 680`), so a one-shot save-creation cleanup misses it.
4. **Filter `AddResource`, not the result of `CheckActor`.** A delete-after wrapper leaves
   `GetMbaseActor`/`UnlockP0BaseActor` tasks and the `UnlockMbaseActor` quest target fired.
5. **Do not filter the mod's own grant.** Use a non-`PlayerInitialize` reason or an
   explicit allow flag; the POC used `Gm`.
6. **`lockByDlc` is not "DLC missing".** It only marks a DLC actor; use
   `ActorUtil.IsDlcLock` or `SdkManager.IsDlcInstalled` (discovery 21).
7. **Zero characters means no confirm button.** The hero select selects a fake actor and
   hides `BtnConfirm`; grant the starting character before the prep room is used.
8. **`BreedDungeonEnter` does not check ownership.** It only checks DLC content tags; the
   client `DB.BaseActor`/UI is the ownership gate.
9. **`RecoverPlayerStatus` is a second token source.** It grants `4001` when quest 5 is
   `Reward`, exactly one actor is owned and no analyzer is present.
10. **`SetEaResourcePrototypeAnalyzer` bypasses `AddResource`.** Clear currency at login if
    EA data is ever inherited.
11. **`BaseActorConf.unlocked = 1` is not ownership.** Only the key in `baseActorPack.dict`
    counts.
12. **Existing AP saves need an adoption policy.** Do not wipe AP-granted actors; track the
    granted set and mirror the revoke path if a non-AP actor must be removed.

## 8. Evidence index

### Tables (extracted read-only from `data/xlsx/*.ab`)

| Table | Used for |
|---|---|
| `PlayerInitRes` | 45 rows; only the PC `PlotDialogue1` row applies; `4001` has count 0; `BaseActor` rows are trial/demo |
| `QuestConf` | quest 1 = `NpcDialog` + `Item 4001` ×1; the other analyzer quests |
| `BaseActorConf` | 17 actors; DLC `contentTag`/`unlockType`; `unlocked` is not ownership |
| `ResourceConvertConf` | conversion costs `4001`/`4091`/`4092` |

### JS (`js_dump`)

| Symbol | File |
|---|---|
| `ModelPlayer.InitPlayerResource`, `CheckActor`, `RecoverPlayerStatus`, `AddResource`, `ChangeBaseActor`, `Login`, `SetEaResourcePrototypeAnalyzer` | `server/model/player.js` |
| `ModelPlayerNewBaseActorPack`, `ModelPlayerNewItemPack`, `ChangeItem` | `server/model/playersplitstruct.js` |
| `ModelQuest.GetCurrentQuestInfo`, `HandIn`, `CheckQuestStatus` | `server/model/quest.js` |
| Tutorial `HeroID = 102901` | `window/login.js`, `gameplay/trialversionutil.js` |
| `ActorUtil.GetListSeedHero` | `core/actorutil.js` |
| `SceneUIHeroSelect.PrepareData`, `CheckCanUnlock`, `OnBtnChange`, `OnUnlockClick` | `gameplay/battlebreedprepare/sceneuiheroselect.js` |
| `BattlePrepareUtil.GetBaseActorUnlockState` | `gameplay/battlebreedprepare/battleprepareutil.js` |
| `ModelBreedDungeon.BreedDungeonEnter` | `server/model/breeddungeon.js` |
| `HandleApiResourceConvert` | `server/views/resconverter.js` |
| `ResourceAPI.AddResource` / resource handlers | `server/resource/resource.js`, `server/resource/handlers.js` |
| Enums `EResourceType`, `EResourceChangeReason` (`PlayerInitialize=10`, `Quest=680`) | `gen/pbdef.js` |
| `PlayerInitRes`, `QuestConf`, `BaseActorConf`, `ResourceConvertConf` schemas | `gen/pbdef.js`, `gen/xlsx.js` |

### Runtime

* `BbEeCharacterDefaultPoc` — throwaway BepInEx plugin, built outside the repository,
  removed after the session. Log lines are in `BepInEx/LogOutput.log` (`[AP-CHAR]`).
* `BbEeBootstrapPoc` — throwaway BepInEx plugin for the post-login grant (§6.6), built
  outside the repository; `BepInEx/config/BbEeBootstrapPoc/poc.log` plus `[BOOTSTRAP_POC]`
  lines in `BepInEx/LogOutput.log`. Runs without the AP namespace: disposable slot only.
* The AP save was decoded outside the repository; the test tree is
  `Ap.issue5-test-20261122`, the old #6 test tree is `Ap.poc6-backup-20261122`.

## 9. Implementation checklist

1. Add `starting_character` to the `slot_data` contract and validate it against
   `characters` and `dlc_owned` (#21/#22): integer, known actor, entitled,
   `starting_character ∉ characters`.
2. Install the `AddResource` firewall for `BaseActor` + `PlayerInitialize` and for
   `Item 4001/4091/4092`.
3. Add the `Login` postfix: clear existing character currency, grant the
   `starting_character` with a non-`PlayerInitialize` reason, and record it in the
   `bbee_ap` ledger as the save's one-time start grant (refuse a changed actor later).
4. Block `HandleApiResourceConvert` for `BaseActor` targets (#3).
5. Keep `CheckActor`'s revoke branch and the DLC entitlement check (#21).
6. Add an adoption policy for saves that already own characters (fresh-save requirement
   for V1 is acceptable; never grant a second start character).
7. Update the V1 milestone: starting character = **drawn per slot** (default) or a fixed
   YAML actor; no vanilla default (Hibiki is a normal choice); the other N−1 actors are items.
8. Acceptance test on a fresh AP save:
   * zero owned actors before the AP grant;
   * only the `starting_character` owned after login;
   * DLC characters not owned even when the packs are installed;
   * `Item 4001/4091/4092` count 0;
   * the hero select cannot unlock anyone;
   * a run can start with the AP character;
   * the state survives a quit/reload;
   * a relaunch is a no-op and a changed `starting_character` is refused, not granted.
