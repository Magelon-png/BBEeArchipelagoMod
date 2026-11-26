# Discovery 06 — Separate Archipelago saves from normal saves

> Issue: [Magelon-png/BBEeArchipelagoMod#6](https://github.com/Magelon-png/BBEeArchipelagoMod/issues/6)
>
> Goal: make Archipelago runs use their own save storage so they can never
> overwrite, corrupt, or be confused with the player's vanilla saves — and document the
> save format, the isolation point, and the migration/versioning risks.
>
> Status: **done** — format and hook verified on disk and in-game, and confirmed by a
> temporary MVP that isolated real saves (§7.1). The MVP was removed after validation; the
> repository keeps the discovery only.
>
> Production implementation: [`docs/reference/71-save-isolation.md`](../reference/71-save-isolation.md)
> (`Ap/<seed>/` path hooks, boot state machine, sidecar, last-known-good copy).

## 0. Answers at a glance

| Issue question | Answer |
|---|---|
| Where and how are saves stored (path, slot naming, format, encryption)? | `<persistentDataPath>/<platform>/<accountId>/Save/<slot>`, slots `1..10` with **no extension**. Each file is an **LZ4 frame** whose payload is a protobuf `DataSave` (`gen/pbdef.js`). No encryption on slot files; the auxiliary JSON files (`PlayerData`, `CloudData`, `GameData`) are NOAH-obfuscated, not encrypted. |
| Can the mod force a distinct save slot/profile for Archipelago without touching vanilla slots? | **Yes, with a separate path namespace.** All save IO goes through two C# statics, `NOAH.Asset.AssetManagerBase.TryGetAccountWritablePath` / `TryMakeAccountWritablePath`. Rewriting their *relative key* (`Save/…` → `Ap/<seed>/Save/…`) moves every slot file, backup, cold backup and the active-slot marker under `<account>/Ap/<seed>/`, while vanilla keeps using `Save/`. Verified in-game (§7). The per-seed folder is the V1 requirement (2026-11-25 owner decision), so different seeds never share slots or `ActiveArchive`. |
| Is the save path influenced by anything the mod can override at runtime? | Yes: the two statics above are the single choke point (two small Harmony prefixes). The slot index is `ArchiveEnv.ActiveSlot` (JS static), persisted as `ActiveArchive` in the account's `PlayerData`. Both are overridable, but only the path hook is needed. |
| How are save metadata displayed in the save select UI — can AP saves be labeled? | `WidgetArchive.SetData(summary)` renders: local date/time, duration, challenge `id/total`, Breed try count, best actor (highest score), max score. There is **no free-text field** and no per-slot name. With a namespace, the whole save-select screen is AP, so a screen-level label (the V1 mod UI overlay; see #14) is sufficient; a per-slot label would need a JS patch of `WidgetArchive`. |
| What happens on version mismatch or a save created without the mod? | The save format has **no version field**. Compatibility relies on protobuf merge + `Initialize()` for missing models, so additive changes are tolerated. An unreadable save is treated as "no save" by `ServerModel.Load` (the game would start a fresh one), but `ArchiveStrategy.ValidateArchive()` repairs from `Save/Backup`/`.bak` and offers cold-backup recovery at login first. A save created without the mod simply lives in the other namespace and is never seen. |

**Recommendation:** decide AP mode and the AP seed at boot from the connection settings, then
prepend `Ap/<seed>/` to the relative save keys in a Harmony **prefix** on
`TryGetAccountWritablePath`/`TryMakeAccountWritablePath`. Do not hardcode slot numbers,
do not touch the save payload, and keep the AP session identity in a sidecar file inside
`Ap/<seed>/`.

## 1. Summary

The game has **no save abstraction the mod must reimplement**. It has:

1. a per-account writable root (`<persistentDataPath>/<platform>/<accountId>/`);
2. a tiny set of relative keys (`Save/1`, `Backup/1`, `ColdBackup/1/<ts>`, `PlayerData`, …);
3. one pair of static C# helpers that turns a relative key into an absolute path.

Because every save, backup and restore path is built through those helpers, the mod can
give Archipelago an entirely separate directory tree by translating the relative key.
Nothing in the save payload, the UI, or the platform layer needs to change.

```
vanilla:  <account>/Save/1                            (slot 1)
          <account>/Backup/1                          (hot backup)
          <account>/Save/Backup/1                     (cloud copy)
          <account>/ColdBackup/1/1771153358           (history)
          <account>/PlayerData                        (ActiveArchive, misc flags)

AP mode:  <account>/Ap/<seed>/Save/1
          <account>/Ap/<seed>/Backup/1
          <account>/Ap/<seed>/Save/Backup/1
          <account>/Ap/<seed>/ColdBackup/1/1771153358
          <account>/Ap/<seed>/PlayerData
          <account>/Ap/<seed>/ap-session.json           (mod-owned sidecar)
```

`<seed>` is the Archipelago room seed. It must be known **before** the game resolves
`PlayerData`/save paths (see §4.1), so it is an explicit connection setting, not something
discovered after login. One seed = one isolated save tree with its own ten slots;
different seeds are fully separate and can coexist on the same account.

The vanilla tree is never opened while AP mode is on, and the AP tree is never opened
while it is off. That is stronger than reserving a vanilla slot: a reserved slot is
visible, overwritable and loadable in vanilla; a namespace is not.

## 2. Save storage model

### 2.1 Path resolution

```
%USERPROFILE%\AppData\LocalLow\91Act\<Game>\        Unity Application.persistentDataPath
  └── <platform>\                                   NOAH.Native.IO.GetWritablePath()
        ├── GameData                                (shared JSON, NOAH-obfuscated)
        ├── GameVersionInfo                         (shared, NOAH-obfuscated)
        └── <accountId>\                            AssetManager.AccountID
              ├── PlayerData                        (JSON, NOAH-obfuscated)
              ├── Settings\                         (plain JSON)
              ├── Save\                             ← slot files
              ├── Backup\                           ← hot backups
              ├── Save\Backup\                      ← game's own cloud copies
              └── ColdBackup\<slot>\<timestamp>\    ← history
```

* `<platform>` is `Steam` on the Steam build. The writable root is platform-specific
  (the other store builds have their own branches), so the mod never constructs it.
* `<accountId>` is the platform account id (`AssetManager.AccountID`, getter on
  `NOAH.Asset.AssetManager`). On Steam it is the 32-bit Steam account id, **not** the
  SteamID64. Verified: `AccountID` becomes a non-empty numeric string early in boot.
* `<Game>` is the product folder under `91Act`; the Linux/Proton path is
  `<steamapps>/compatdata/<appid>/pfx/drive_c/users/<user>/AppData/LocalLow/...`.

The game formats paths with mixed separators (`…\Steam\116…` + `Save/1`); Windows
accepts it. The mod must therefore **not** rebuild paths from parts — it only rewrites
the relative key and lets the game compose the rest.

### 2.2 Slot model

* `ArchiveEnv.ArchiveCount = 10` (JS static, hardcoded).
* `ArchiveEnv.ActiveSlot` (JS static, default `1`) is read from
  `U.GetPlayerData("ActiveArchive", 1)` and written back when the player confirms a slot
  in the save-select window.
* Slot file name = the slot number as text, no extension: `Save/1` … `Save/10`.
* `ArchiveStrategy.GetArchiveMap()` reads slots `1..ArchiveCount` on every UI refresh.
* `TsDataSaveManager.LoadData()` loads `ArchivePath(ActiveSlot)` at login; a missing
  file is not an error, it means "new save".

`PlayerData` lives **outside** the slot files, so the active slot is per account and not
per save. That is why the namespace must also cover `PlayerData` if the two modes are
to remember different active slots (see §4.3).

### 2.3 File format

**One slot file = one LZ4 frame containing one `DataSave` protobuf.** No header, no
encryption, no per-file metadata.

Verified on a real slot file:

```
offset  bytes                                             decoded
    0   04 22 4d 18                                      LZ4 frame magic 0x184D2204
    4   68 40 82 4d 00 00 00 00 00 00 8b 5a 2f 00 00     FLG=0x68 BD=0x40, content size
                                                          (19 842), header checksum,
                                                          block size (12 122)
   19   f7 0e                                            block token, literal run (29 B)
   21   0a 08 41 75 74 6f 53 61 76 65                    DataSave field 1 (id) "AutoSave"
   31   12 89 03 0a 0b 4d 6f 64 65 6c 50 6c 61 79 65 72  field 2 (messages), Message{type="ModelPlayer"}
```

* Container: LZ4 frame, standard magic `04 22 4D 18`; block-independent, content size
  present. The game decompresses it with `lz4.DecompressWithRet` (`ArchiveIO.LoadFromFile`).
* Payload: `DataSave` from `gen/pbdef.js`, encoded with the game's `PBEncode`.
* Nothing identifies the game version, the mod, or the AP session.

`DataSave` schema (field numbers from `gen/pbdef.js`, confirmed by decoding a real save):

| Type | Field | Meaning |
|---|---|---|
| `DataSave` | `1 string id` | always `"AutoSave"` for a new save; used as the `saveId` passed to `Model.Initialize` for models missing from the file |
| | `2 repeated Message messages` | one entry per game model (see 2.4) |
| | `5 Summary summary` | save-select metadata |
| | `6 uint32 savedTimes` | number of times the game has saved |
| | `7 bool finalBossPass` | gates the "inherit" feature |
| | `8 bool inheritEaData` | EA/cross-promo migration flag |
| `Message` | `1 string type` | model name, e.g. `"ModelPlayer"` |
| | `2 bytes data` | serialized model protobuf |
| `Summary` | `1 uint32 timestamp` | UTC seconds |
| | `2 uint32 duration` | total play time, seconds |
| | `3 uint32 fesActorTotalScoreMax` | best total score |
| | `4 Breed breedNormal` | `{1 finishTimes, 2 tryTimes}` |
| | `5 Breed breedMaster` | same |
| | `6 Challenge challenge` | `{1 id, 2 finishTimes}` |
| | `7 uint32 bestFesActorId` | actor id of the best score |
| | `8 uint32 bestFesActorScore` | that score |
| | `9 BossRush bossRush` | `{1 finishTimes}` (oneof in the generated code) |

### 2.4 What a save contains

A real slot decoded to **30 model messages**:

```
ModelPlayer, ModelBreedDungeon, ModelTutorial, ModelExploreDungeon, ModelPlotDialogue,
ModelBattleChallenge, ModelClientCustomData, ModelAchievement, ModelTask, ModelNotepad,
ModelMessageBoard, ModelQuest, ModelBattleBossRush, ModelSecondBreedDungeon, ModelDeadCell,
ModelPlayerNewSummary, ModelPlayerNewFesActorPack, ModelBreedDungeonPreparePhases,
ModelPlayerNewItemPack, ModelPlayerNewBaseActorPack, ModelPlayerNewCurrencyPack,
ModelPlayerNewDungeonInfo, ModelPlayerNewSkinPack, ModelPlayerNewConsciousCrystalPack,
ModelPlayerNewExtraState, ModelPlayerNewHeatRecord, ModelPlayerNewMusicPack,
ModelPlayerNewConsciousInfo, ModelPlayerNewBossRushRecord, ModelPlayerNewRecord
```

This is the whole persistent game state: progression, currencies, unlocks, records,
dialogue flags, achievements, tasks, the in-progress dungeon. The mod's
character/potential mutations land in `ModelPlayer*` and `ModelPlayerNew*`, i.e. exactly
the state vanilla would misread.

Serialization is per model (`DataSaveCore.DataSaveWrapper.SerializeToBytes` /
`MergeFromBytes`), and models are merged **by name**, so:

* adding a model to the save is backward/forward compatible (unknown entries are
  ignored by `ModelManager.Load`);
* a missing model is initialized with `Initialize(saveId)`, not an error.

### 2.5 Auxiliary files

| File | Format | Purpose |
|---|---|---|
| `PlayerData` | JSON, NOAH-obfuscated (`AssetManagerBase.WriteString(..., NOAH.Util.Salt)`) | `ActiveArchive` (active slot), last-update-log cursor, agreement revision; also carries the slot-scoped keys (`NewbieTutorial`, `PvpPlayed`, `PveTeamMatch_SelectedFinalBoss`) whose persistence goes through `SaveCustomData` (server API) |
| `Save/CloudData` | JSON, NOAH-obfuscated | cloud-save keys (`EndingRecord`, `EndingStyle`, log history, special actor unlock) |
| `<platform>/GameData` | JSON, NOAH-obfuscated | shared (not per account) UI state; no progression |
| `Settings/GameSettings`, `Settings/GraphicSettings` | plain JSON | account-scoped settings |

The NOAH layer is the same obfuscation used for assets (`FastObfuscateBytes`, salt
`NOAH.Util.Salt`). It is applied by `ReadString`/`WriteString` on the C# side; the mod
does not need to touch it because it only redirects paths.

Steam Auto-Cloud leaves a `steam_autocloud.vdf` only in `Global/` and in the account's
`Save/`, so those are the directories it tracks. **Assume the AP tree under `Ap/` is not
synced** until the app's cloud configuration is checked; treat AP saves as local-only and
tell the player to back up `Ap/`.

### 2.6 Save lifecycle

| Moment | Code |
|---|---|
| Boot | `TsConfigDataManager.Start`: `GameData` via `GetWritablePath`; `PlayerData` and `Save/CloudData` via **`TryMakeAccountWritablePath`** (the two paths the game materializes at boot; `Save/` normally exists because of the latter) |
| Login | `ArchiveStrategy.ValidateArchive()` repairs unreadable slots from `Save/Backup` / `Backup`; `InitHistory()` creates the `ColdBackup/<slot>` tree; `ValidateArchiveByHistory()` may offer a cold-backup recovery dialog |
| Start game | `Login.StartGame` → `TsDataSaveManager.Instance.LoadData()` → `ArchiveStrategy.LoadArchive(ActiveSlot)` → `ServerModel.Load(...)`; a missing file starts a new save |
| Autosave | `TsDataSaveManager.Update`: after **5 dirty changes or >1 s** since the last save → `ServerModel.SaveAsync` → `ArchiveStrategy.SaveArchive(archive, ActiveSlot)` |
| Manual save | `TsDataSaveManager.ManualSave()` / `SaveData(true)` from explicit UI triggers (PDA prompt, lobby wait, debug window) |
| Write | `ArchiveIO.SaveToFile` → `DataSaveManager.SaveDataSave(path, DataSaveWrapper)`; `SafeWriteDataSave` wraps the async/native strategy |
| Backup copies | `ArchiveStrategy.SaveArchive` also calls `ColdBackup`, `Backup` and `CloudBackup` (skipped only on Xbox) |
| Read | `Util.U.SafeRead` (falls back to `<path>.bak` if the main file is gone) → `ArchiveIO.LoadFromFile` → LZ4 → `PBDecode(DataSave)` |
| Malformed | `Login.StartGame` catches the exception, shows `MALFORMED_ARCHIVE`, and offers cold-backup recovery |

Note the dangerous default: `ArchiveIO.LoadFromFile` returns `null` on a decode error,
and `ServerModel.Load(null, …)` treats that as a **new** save. The game's
`ValidateArchive()` pass at login is the only thing standing between a corrupt file and
an overwrite. This matters for the mod: **the AP sidecar should keep its own copy of the
last known-good save** (or at least a copy before a game-version change).

## 3. The single path choke point

### 3.1 The two methods

`NOAH.Asset.AssetManagerBase` (`NOAH.Asset.Runtime.dll`, implementation `NOAH.Asset.AssetManager`
in `Assembly-CSharp`) declares:

```csharp
public static bool TryGetAccountWritablePath(string relativePath, out string path);
public static bool TryMakeAccountWritablePath(string relativePath, out string path);
```

* `TryGet*` is called from JS by `Archive/ArchiveEnv` for **every** save-tree path.
* `TryMake*` is the "materialize" variant; `TsConfigDataManager` uses it for
  `PlayerData` and `Save/CloudData`.
* Both are plain managed statics on the IL2CPP side, so a Harmony prefix sees them
  before the game composes the absolute path.

Observed call inventory during one session (deduplicated):

```
TryGetAccountWritablePath("Settings/")        (also hit by C# SettingsManager; returns false very early)
TryMakeAccountWritablePath("Settings/")
TryGetAccountWritablePath("PlayerData")
TryMakeAccountWritablePath("PlayerData")
TryGetAccountWritablePath("Save/CloudData")
TryMakeAccountWritablePath("Save/CloudData")
TryGetAccountWritablePath("Save/")
TryGetAccountWritablePath("Save/<n>")
TryGetAccountWritablePath("Backup/")
TryGetAccountWritablePath("Backup/<n>")
TryGetAccountWritablePath("Save/Backup/")
TryGetAccountWritablePath("Save/Backup/<n>")
TryGetAccountWritablePath("ColdBackup/")
TryGetAccountWritablePath("ColdBackup/<n>/")
TryGetAccountWritablePath("Debug/")
```

That is the complete relative-key vocabulary of the save system on the Steam build.
`Settings/` is the only account-scoped key that is **not** save data, which is why the
hook must use an explicit allowlist rather than a blanket redirect.

### 3.2 Why this and not the alternatives

| Alternative | Why not |
|---|---|
| Reserve a vanilla slot (e.g. slot 10) | Visible in the vanilla save UI, deletable, overwritable, and loadable in vanilla once the mod is disabled — exactly the corruption we must prevent. Slot numbering is also shared with cold backups. |
| Patch `ArchiveEnv` in JS | Needs Puerts, may run in several `JsEnv`s, and misses the C# callers (`TsConfigDataManager`, `SettingsManager`) that are hit before/without the JS env. The C# hook is installed at `Plugin.Load`, before the JS environments exist (verified). |
| Override `AssetManager.AccountID` | Account id is account identity, not a storage detail; other systems read it. Too broad. |
| Override `NOAH.Native.IO.GetWritablePath` | Redirects patch/asset caches, logs and the shared `GameData` too. Too broad. |
| Separate OS user / Steam account | Outside the mod's control. |
| Store a marker inside the `DataSave` | No free-form field. `id` is consumed by `Model.Initialize`; `Notepad`/`ClientCustomData` are game content; `Summary` has no string field. |
| Encrypt/obfuscate the slot file further | Would break `ArchiveStrategy` backups, `ArchiveDebug`, the game's own import/export and the cloud service. Unnecessary once paths are separate. |

### 3.3 Hook shape

Rewrite the **relative key**, then let the original run. This preserves the method's
success/failure semantics (it returns `false` before the account is resolved, e.g. the
first `Settings/` call) and works for both real keys and not-yet-existing paths.

```csharp
internal static class ApPaths
{
    // Set once at Plugin.Load, before TsConfigDataManager.Start. Empty = AP mode off/blocked.
    private static string Prefix = "";

    public static bool Configure(string seed)
    {
        if (string.IsNullOrWhiteSpace(seed) || !IsSafePathSegment(seed))
            return false;
        Prefix = $"Ap/{seed}/";
        return true;
    }

    // Keys that belong to the save tree. Everything else (Settings/, future keys)
    // stays untouched.
    private static readonly string[] Roots = { "Save/", "Backup/", "ColdBackup/", "Debug/" };

    public static string Rewrite(string relative)
    {
        if (Prefix.Length == 0 || string.IsNullOrEmpty(relative))
            return relative;

        if (relative == "PlayerData")
            return Prefix + relative;

        foreach (var root in Roots)
            if (relative.StartsWith(root, StringComparison.Ordinal))
                return Prefix + relative;

        return relative;
    }
}

[HarmonyPatch(typeof(NOAH.Asset.AssetManagerBase), nameof(NOAH.Asset.AssetManagerBase.TryGetAccountWritablePath))]
internal static class TryGetPathPatch
{
    [HarmonyPrefix]
    private static void Prefix(ref string __0) => __0 = ApPaths.Rewrite(__0);
}

[HarmonyPatch(typeof(NOAH.Asset.AssetManagerBase), nameof(NOAH.Asset.AssetManagerBase.TryMakeAccountWritablePath))]
internal static class TryMakePathPatch
{
    [HarmonyPrefix]
    private static void Prefix(ref string __0) => __0 = ApPaths.Rewrite(__0);
}
```

`Save/Backup/…` is covered by the `Save/` rule; `ColdBackup/<n>/…` by `ColdBackup/`.
Both `TryGet` and `TryMake` must be patched; patching only `TryGet` would leave
`PlayerData` and `Save/CloudData` in vanilla. `IsSafePathSegment` rejects separators,
`.`/`..`, control characters and an empty seed so the rewrite cannot escape `Ap/`.

## 4. Recommended isolation strategy

### 4.1 Mode selection

* The namespace is `Ap/<seed>/`, chosen at **plugin load** from the connection settings
  (`EnableArchipelago = true` + the AP `seed`), before `TsConfigDataManager.Start`.
* The seed must be explicit: it is the AP room seed the player is about to join, not a
  value discovered after login. The wiring may be a BepInEx config value or the in-game
  connection screen, but it must be persisted before the process starts. The mod validates
  `Connected.seed` against it at login and blocks on a mismatch.
* If AP mode is enabled but the seed is missing/invalid, **do not rewrite any path and do
  not load a save**. Log and show a blocking message (native dialog or the pre-menu
  settings screen); falling back to the vanilla tree would mix AP and vanilla saves.
* The mode must be fixed before `TsConfigDataManager.Start` runs (it loads `PlayerData`
  and `Save/CloudData`). `BasePlugin.Load()` is early enough — verified: patches were
  active before the first `Settings/` lookup.
* **Superseded by #89 (2026-11-26):** the seed is no longer a boot-time user setting.
  AP is active when `Client/SlotName` is set; with no cached server seed the mod boots
  into the `Ap/_pending/` staging tree, the AP client reads `RoomState.Seed` at login,
  caches it, and switches to `Ap/<serverSeed>/` with the in-process `game.reload` reset.
  Vanilla is still never mixed with an AP tree; `_pending` is the only shared pre-login
  namespace. A mid-session switch is only safe before a save is loaded; the client
  refuses it after `TsDataSaveManager.loaded` and surfaces the restart fallback.
* Multiple seeds coexist as sibling folders. A slot identity (seed/team/slot name) is
  recorded per save in the #17 ledger; the per-seed sidecar records the room/slot it was
  used with. A different slot name inside the same seed is allowed and still shares the
  ten-slot save tree; the ledger catches a slot mismatch before items are applied.

### 4.2 Namespace bootstrap

`TryGet` does **not** create directories, but it resolves paths that do not exist yet
(verified: `TryGet("__probe_missing__/")` → `true` with a joined path). The game uses the
`TryMake` variant for the two files it materializes at boot (`PlayerData`,
`Save/CloudData`), which is why the `Save/` directory normally exists before the first
save. The mod should not depend on either behavior for its own tree.

For the AP tree, make the bootstrap explicit once the account is ready
(`GameGlobal.IsReady`, or as soon as `AssetManager.AccountID` is non-empty):

```csharp
// account root resolved by the game (no path composition in the mod)
if (AssetManagerBase.TryGetAccountWritablePath("", out var accountRoot))
{
    var apRoot = Path.Combine(accountRoot, "Ap", seed);
    Directory.CreateDirectory(Path.Combine(apRoot, "Save"));
    Directory.CreateDirectory(Path.Combine(apRoot, "Backup"));
    Directory.CreateDirectory(Path.Combine(apRoot, "ColdBackup"));
}
```

Do this **before** the login screen is usable. Do not assume `TryMake` recursion; making
these roots explicit costs nothing and removes the dependency on game internals.

### 4.3 Session sidecar

The namespace is self-contained but says nothing about *which* Archipelago room/slot it
was played with. Store that next to the saves, not inside them:

```
<account>/Ap/<seed>/ap-session.json
{
  "schemaVersion": 1,
  "seed": "1234567890",
  "slots": {
    "1": { "slotName": "PlayerName", "team": 0, "lastSeen": "2026-11-25T20:14:00Z" }
  },
  "gameVersion": "<AssetManager.FullVersion at creation>",
  "createdAt": "2026-11-21T22:39:00Z"
}
```

Rules:

* Write it atomically (temp + rename) when the AP save namespace is first used and on
  each successful login (update the slot entry/lastSeen).
* On boot with AP mode on: the seed is already the folder name, so a sidecar seed mismatch
  means a corrupted/moved folder; **do not touch the save tree** and show the mismatch.
  At login, if the connected seed differs from the configured seed, block before applying
  items/checks.
* If the file is missing but `Ap/<seed>/Save/*` exists, treat the namespace as foreign
  (the player imported a save with the game's own import feature, §4.6); require explicit
  adoption before applying items/checks.
* The mod's own progress state (checked locations, received items) stays in the save's
  `bbee_ap` ledger (#17); the sidecar is only namespace/session provenance.

A per-seed folder is now the V1 design, not a future extension: it gives independent
save trees and `ActiveArchive` per seed, and makes "back up this seed" a single directory
copy.

### 4.4 Save-select UI

With the namespace active, the vanilla save-select window (`GameArchive_Standalone`)
is showing **only AP slots**; its 10 slots, copy/paste, inherit, delete, recover and
import/export all operate on `Ap/<seed>/`.

* Show the AP session (seed / slot / connection state) in the V1 mod UI overlay
  (see #14) while the login or save-select screen is open. That is enough labeling:
  there is no ambiguity because vanilla slots are not visible.
* If a per-slot marker is wanted, patch `WidgetArchive.SetData` (JS) and append a suffix
  to `TextId`/`TextLastSaveTime`; it is presentation only. Do not rely on it for
  correctness.
* The "Open archive dir" button (Windows) resolves through the same hook, so it opens
  the per-seed AP folder — convenient for users, and a good manual backup path.

### 4.5 What still belongs to vanilla

* `Settings/GameSettings`, `Settings/GraphicSettings` — account-scoped but **not** save
  data; leave them shared (allowlist excludes `Settings/`).
* `<platform>/GameData` — shared, non-account, no progression.
* Steam Auto-Cloud — metadata exists for `Global/` and the account's `Save/`; AP saves are
  local-only unless the app's cloud config says otherwise. Document this in the
  user-facing README.

### 4.6 Interactions with the game's own features

* Copy/paste/inherit/delete/recover inside the AP namespace are safe and useful (they
  are the same code paths, just a different directory).
* Export/import (`GameArchive.ExportArchive`/`ImportArchive`) uploads/downloads **raw
  slot files** through the game's service. An imported non-AP save lands in the AP
  namespace and looks like any other slot: the namespace-level sidecar cannot tell it
  apart. Keep per-slot provenance (e.g. `slot → save fingerprint` inside
  `ap-session.json`) and warn before applying AP state to a slot without one.
* `ArchiveDebug.DeserializeArchive(path)` / `SerializeArchive(path)` are shipped helpers
  that convert a save to/from JSON through the game's own models. They are the easiest
  way to inspect an AP save without reimplementing protobuf (`Debug/ArchiveDeserialize`,
  also redirected by the hook).
* `ArchiveStrategy.ValidateArchive()` may delete and restore files it cannot read. That
  behaviour is inherited by the AP namespace; it is a feature (repair), but it also
  means the mod should keep its own last-known-good copy for the "game update changed
  the format" case.

## 5. Failure modes and migration

| Scenario | Result / handling |
|---|---|
| AP mode off, AP tree present | Vanilla never opens `Ap/`; files stay untouched and invisible. Nothing to migrate. |
| AP mode on, empty seed tree | Login shows 10 empty slots; starting one creates a fresh save inside `Ap/<seed>/`. The sidecar is written on first use. |
| AP mode on, no seed configured | No path rewrite and no AP save; blocking message. Never fall back to the vanilla tree silently. |
| Mod removed / plugin disabled | `Ap/` is orphaned but intact. Vanilla is unaffected. Re-enable to see it again. |
| Save created without the mod, imported into `Ap/<seed>/` | Namespace sidecar is unchanged, so a per-slot fingerprint map is the only detector; warn and require adoption before applying AP state. Never merge silently. |
| Different AP seed | Different folder (`Ap/<other-seed>/`); no shared slots, no collision. The configured seed is validated against `Connected.seed`. |
| Same seed, different slot/team | Same save tree; the in-save ledger records seed/slot/team and blocks a mismatched save before applying items. |
| Corrupt AP slot file | `ValidateArchive` repairs from `Save/Backup` / `Backup` (`.bak` fallback in `SafeRead`) and the login path offers cold-backup recovery; otherwise `LoadFromFile` returns null and the game would start a fresh save — hence the mod's own snapshot. |
| Game update changes the save format | No version field in `DataSave`; additive protobuf changes are tolerated, model renames silently drop data. Record `gameVersion` in the sidecar and warn (do not block) when it differs; keep a pre-update copy. |
| Steam Cloud | AP saves are **probably not** synced (Auto-Cloud only shows metadata for `Save/`); verify and document manual backup of `Ap/<seed>/`. |
| Multiple Steam accounts | `Ap/` lives inside the per-account root, so isolation is automatically per user. |
| Team/Co-op Breed or PvP | Not in V1 scope; if ever enabled, they use the same `Save/` tree and would follow the mode flag. |

Versioning the sidecar: bump `schemaVersion` whenever its meaning changes; a sidecar with
a newer schema than the plugin understands must be treated as foreign (read-only).

## 6. Implementation checklist (for the implementation issue)

Steps 1–3 were prototyped in a temporary POC during validation (§7.1); the POC is not in
the repository, so the implementation issue starts from a clean tree. The remaining steps
are the production hardening.

1. `Hooks/SavePaths.cs`: Harmony prefixes on both account-writable-path statics, using
   the allowlist in §3.3 and the configured `Ap/<seed>/` prefix; no-op when AP mode is off
   or the seed is missing/invalid.
2. `ApMode.cs`: mode + seed read at `Plugin.Load`; expose `IsApMode` and `Seed`; log the
   decision once. Refuse AP mode without a safe seed.
3. Bootstrap the `Ap/<seed>/` roots at `GameGlobal.IsReady` (§4.2), before the login screen.
4. Sidecar read/validate/write (§4.3), atomic, with `schemaVersion` + `gameVersion` + the
   per-slot `{slotName, team, lastSeen}` map.
5. Expose the resolved per-seed AP directory in the mod UI (F1 panel, see #14) and log the
   first save path once per session (useful for support).
6. Keep a "last known good" copy of the AP slot before the first save after a game
   version change.
7. Validate `Connected.seed` against the configured seed and the ledger identity before
   applying any item/check; block on mismatch.
8. Tests to run manually: AP mode on (write, quit, reload), AP mode off (vanilla tree
   untouched), fresh seed namespace, two seeds side by side, missing seed, corrupted AP
   slot, imported foreign save. Each mode/seed switch is a separate launch.

## 7. Runtime verification

**Method.** A throwaway BepInEx plugin (`BbeeSaveProbe`, built outside this repository,
installed in `BepInEx/plugins`, removed after the session) with:

* Harmony postfixes logging every `TryGetAccountWritablePath` / `TryMakeAccountWritablePath`
  call, the `AccountID` getter, and every `DataSaveManager` write/copy destination;
* a JS probe evaluated in every `JsEnv` reporting `ArchiveEnv` / `ArchiveStrategy` /
  `TsDataSaveManager` state and the decoded header of slot 1;
* two controlled prefixes: one rewriting the **relative key**, one replacing the
  **resolved path**, each enabled only for a single direct call made by the probe (so no
  game code path ran with a synthetic path);
* offline decoding of a copied slot file with a small LZ4-frame + protobuf reader.

**Observed**

| # | Check | Result |
|---|---|---|
| 1 | Writable root | `<LocalLow>/91Act/<Game>/Steam` |
| 2 | Account id | non-empty numeric string (`AssetManager.AccountID`), folder equals `<account>` |
| 3 | Slot file | `<account>/Save/1`; slot tree = `Save/`, `Backup/`, `Save/Backup/`, `ColdBackup/<n>/` |
| 4 | Write path | `DataSaveManager.SaveDataSave("<account>/Save/1")`, then `SafeCopy` to `Backup/1` and `Save/Backup/1` |
| 5 | Slot file format | LZ4 frame `04 22 4D 18`; 12 145 B on disk → 19 842 B protobuf; `id = "AutoSave"`, 30 models |
| 6 | Summary | timestamp / duration / challenge / breed tries / best actor / score all decode as in §2.3 |
| 7 | Hot/cold backups | same LZ4 + `DataSave` format; cold backup name = UTC seconds, one per history entry |
| 8 | JS model | `archiveCount = 10`, `activeSlot = 1`, `saved = [1]`, `LoadArchive(1)` returns 30 models; `TsDataSaveManager.loaded` becomes `true` only after `LoadData()` (starting the game) |
| 9 | Account keys | `TryGet("")` → account root; `TryGet("Save/")`, `"Backup/"`, `"Save/Backup/"`, `"ColdBackup/"`, `"ColdBackup/1/"`, `"Debug/"`, `"PlayerData"`, `"Save/CloudData"`, `"Settings/"` all resolve |
| 10 | Missing path | `TryGet("__probe_missing__/")` → `true` and a joined path (no existence check) |
| 11 | Relative-key rewrite | `Save/` → `<account>/ProbeRewrite/Save/`; `Save/7` → `<account>/ProbeRewrite/Save/7`; `Backup/7` untouched (rule was `Save/` only) |
| 12 | Resolved-path rewrite | prefix returning a synthetic path → `ok = true`, `PROBE_REDIRECT/Save/` |
| 13 | Hook timing | patches active before the first account-path call (plugin load precedes `TsConfigDataManager.Start`) |

No file or directory was created by the tests (checked after the session), and the probe
was uninstalled afterwards.

### 7.1 MVP validation (acceptance test)

A temporary minimal implementation was built for the acceptance test and then removed from
the repository (the plugin stub is unchanged). It consisted of the two prefixes in §3.3,
the bootstrap in §4.2, and a `General/EnableArchipelago` config switch (default `true`).
The results below are the evidence that the design works; recreating the POC for the
implementation issue is a matter of those two pieces.

**Session A — plugin installed (acceptance 1).**

* Log: `[AP] Archipelago save isolation is ENABLED` and
  `[AP] Archipelago save namespace ready: …\Ap`, with no errors.
* Save-select showed **10 empty slots**; the usual save was not listed.
* Starting a new run in slot 01 created `Ap/Save/1` (4 191 B) and `Ap/Backup/1`; the slot
  decodes as a valid fresh `DataSave` (30 models) and differs from the vanilla save.
* Vanilla `Save/1`, `Backup/1`, `Save/Backup/1` and `PlayerData` stayed **byte-identical**
  to the snapshot taken before the test; `Settings/` was still written to the vanilla
  account, confirming the allowlist.

**Session B — plugin DLL removed (acceptance 2).**

* No plugin lines in the log.
* Save-select showed the usual save again; the game wrote `Save/1`
  (12 327 → 12 326 B), i.e. vanilla was really using its own tree.
* `Ap/Save/1` was unchanged (identical hash), so the AP tree was not touched.

**Observations for the implementation issue.**

* The MVP used the legacy single `Ap/` namespace. **Superseded 2026-11-25:** the
  production namespace is `Ap/<seed>/`; the path hook, bootstrap and sidecar take the seed
  from the connection settings. Re-run the MVP acceptance against a seed folder.
* `Ap/Save/Backup/1` was not present after the session although the directory was
  created; the hot `Ap/Backup/1` was. The cloud copy is async, so this is most likely an
  exit-before-flush artifact, but it should be re-checked as `Ap/<seed>/Save/Backup/1`.
* No sidecar/session binding exists yet (§4.3); the MVP only proves path isolation.
* The MVP writes nothing to the vanilla tree, including `PlayerData`, so `ActiveArchive`
  is per namespace as designed.
* The `Ap/` tree created during the test was left on disk (outside this repository). It is
  inert while the plugin is not installed; delete `<account>/Ap` to clean it up.

**Not verified at runtime**

* A full AP-mode session writing, quitting and reloading a save inside `Ap/<seed>/`. The
  MVP validated writing and reading a fresh AP save (§7.1) but did not reload it in a
  second launch.
* Two seeds side by side; missing/invalid seed refusal.
* `TryMake` directory creation inside a fresh `Ap/<seed>/` tree (the mod creates the roots
  explicitly, §4.2; the MVP did not exercise the game-only path).
* Behaviour of the game's export/import service when pointed at an AP save (no network
  session was exercised).
* Non-Steam platforms (Xbox Live, EA, 91) — the hook is account-relative and should be
  portable, but their `<platform>` directory and cloud flags differ.

## 8. Pitfalls

1. **Do not redirect every account key.** `Settings/` also goes through these methods; a
   blanket rewrite would move user settings (and any future account-scoped key) into the
   AP tree. Use the allowlist.
2. **Do not synthesize the absolute path.** The account root includes the platform
   directory and the account id and uses mixed separators; rewrite the relative key and
   let the game compose it.
3. **Do not force `ok = true`.** The real method returns `false` until the account is
   resolved (observed on the first `Settings/` call). A prefix must fall through to the
   original when it is not rewriting.
4. **Patch both `TryGet` and `TryMake`.** `PlayerData` and `Save/CloudData` are only ever
   created through `TryMake`; patching one method leaks `ActiveArchive` between modes.
5. **The mode must be decided before the game loads `PlayerData`.** That happens at
   `TsConfigDataManager.Start`, right after plugin load. A mid-session toggle mixes
   in-memory state from two namespaces.
6. **The seed must be known at boot.** `Connected.seed` arrives too late. Take it from the
   persisted connection settings; a missing/invalid seed disables AP mode instead of
   falling back to vanilla or a shared `Ap/` folder.
7. **Sanitize the seed path segment.** Reject separators, `.`/`..` and control characters;
   the seed is used in a filesystem path.
8. **`TryGet` resolves missing paths but does not create them.** Create the `Ap/<seed>/`
   roots yourself; do not assume the first save will create the tree.
9. **A missing or corrupt slot is "a new save" to `ServerModel.Load`.** The only
   protection is the game's `ValidateArchive` pass; keep an independent copy before
   version changes.
10. **`PlayerData` is not per-slot.** Redirecting it gives each seed its own
    `ActiveArchive` (and a separate agreement/update-log state) — that is intended, but it
    means the player may see the agreement/update dialog once per seed.
11. **Steam Cloud will probably not cover `Ap/`.** Do not promise cloud backups for AP
    saves.
12. **The save payload has no version and no free-text field.** Do not attempt to mark AP
    saves by editing `DataSave`; use the sidecar.
13. **`ArchiveCount` is a hardcoded JS static (10).** Do not change it to "hide" slots;
    the namespace already hides everything from vanilla.

## 9. Evidence index

C# (from `dlls/`, Il2CppInterop metadata + runtime probe):

| Symbol | Where |
|---|---|
| `NOAH.Asset.AssetManagerBase.TryGetAccountWritablePath(string, out string)` / `TryMakeAccountWritablePath` | `NOAH.Asset.Runtime.dll` |
| `NOAH.Asset.AssetManager.AccountID` (virtual getter), `FullVersion` | `Assembly-CSharp`, `NOAH.Asset.Runtime` |
| `NOAH.Native.IO.GetWritablePath()` | `NOAH.Native.Runtime.dll` |
| `DataSaveManager.SaveDataSave / SyncSaveDataSave / SafeCopy / SyncSafeCopy / GMSaveToWindowsLocal` | `Assembly-CSharp` |
| `DataStorage.DataSaveWrapper.BuildDataSave(bytes)` / `(type, bytes)` | `Assembly-CSharp` |
| `NOAH.Criteria.Use91CloudSave`, `UseXboxLive` | `NOAH.Native.Runtime.dll` |
| `NOAH.Util.Salt`, `AssetManagerBase.ReadString/WriteString` | `NOAH.Core.Runtime.dll` / `NOAH.Asset.Runtime.dll` |

JS (from the decrypted `js_dump`):

| Symbol | File |
|---|---|
| `ArchiveEnv.ArchiveCount`, `ActiveSlot`, `ArchivePath`, `BackupDir`, `ColdBackupSlotDir`, `GetAccountWritablePath` | `archive/archiveenv.js` |
| `ArchiveStrategy.HasArchive`, `GetArchiveMap`, `SaveArchive`, `DeleteArchive`, `ValidateArchive`, `Backup`, `CloudBackup`, `ColdBackup`, `InitHistory` | `archive/archivestrategy.js` |
| `ArchiveIO.SaveToFile`, `LoadFromFile`, `DecompressSave`, `GetColdBackupFileList` | `archive/archiveio.js` |
| `ArchiveDebug.DeserializeArchive` / `SerializeArchive` | `archive/archivedebug.js` |
| `TsDataSaveManager` (autosave cadence, `LoadData`, `ManualSave`) | `manager/tsdatasavemanager.js` |
| `TsConfigDataManager.Start` (`PlayerData`, `Save/CloudData`, `GameData`) | `manager/tsconfigdatamanager.js` |
| `Login.StartGame` (load + `MALFORMED_ARCHIVE` recovery), `DoLogin` | `window/login.js` |
| `Login_Standalone.InitWindow` (`ValidateArchive`, `InitHistory`) | `window/login_standalone.js` |
| `GameArchive_Standalone` (10 slots, copy/inherit/delete/recover/import/export) | `window/gamearchive_standalone.js` |
| `WidgetArchive.SetData` (displayed metadata), `WidgetArchiveBase.SetSummary` | `window/widgetarchive.js`, `window/widgetarchivebase.js` |
| `ServerModel.Load/Save/SaveAsync/CreateInitDataSave/GenerateSummary/setModelMessage` | `server/model/modelmanager.js` |
| `DataSave` / `DataSave.Message` / `DataSave.Summary` schema | `gen/pbdef.js` |
| `U.SafeRead` (`.bak` fallback), `SafeWriteDataSave`, `PlayerDataKeysThatNeedsToStoreToSlotSaveFile` | `core/util.js` |
| `GameCacheData.PlayerData` / `GameCacheData.CloudData` (shape of the two account JSON files) | `sharedata/gamecachedata.js` |

On-disk evidence (paths shown as placeholders, machine-specific paths stay in `CONFIG.md`):

```
<account>/Save/1                      LZ4 frame -> DataSave, id "AutoSave", 30 models
<account>/Backup/1                    same content (hot backup)
<account>/Save/Backup/1               same content (game cloud copy)
<account>/ColdBackup/1/1771153358     same format, older save
<account>/PlayerData                  "NOAH" + obfuscated JSON (ActiveArchive)
<account>/Save/CloudData              "NOAH" + obfuscated JSON
<platform>/GameData                   "NOAH" + obfuscated JSON
<account>/Settings/GameSettings       plain JSON
```
