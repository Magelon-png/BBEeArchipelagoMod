# Non-DLC character colours (issue #176)

> Issue: [#176](https://github.com/Magelon-png/BBEeArchipelagoMod/issues/176).
> Discovery: [`../discovery/47-non-dlc-colours.md`](../discovery/47-non-dlc-colours.md)
> (model, inventory and the grant path).
> Related: [`75-character-firewall.md`](75-character-firewall.md) (the login seam),
> [`../discovery/21-dlc-entitlement.md`](../discovery/21-dlc-entitlement.md) §4.5.

On an AP save, every durable non-DLC character colour of an owned character is granted
through the vanilla resource path. DLC colours, collaboration palettes and platform-only
rows stay locked. Cosmetic only: no AP item, location, `slot_data` field, save-schema or
wire change, and no effect on logic.

## Files

| File | Responsibility |
|---|---|
| `js/bbee_colours.js` | The only game-override JS: `SkinUnlockConf` read, non-DLC filter, `ModelPlayer.Login` postfix and the idempotent grant. |
| `Colours/ApColoursBridge.cs` | C# wrapper around `colours.arm`, `colours.ensure` and `colours.state`. |
| `Colours/ApColoursWatcher.cs` | 1 Hz owner: arms the module, runs the post-login ensure, reports F1 diagnostics. |
| `Runtime/ApJsBridge.cs` | Loads and installs `bbee_colours.js` after `bbee_characters.js`. |
| `Runtime/ApRuntimeHost.cs` / `Runtime/ApDiagnostics.cs` | Register/tick the watcher and add the `colours=…` F1/startup line. |
| `tools/js-tests/tests/colours.test.js` | Synthetic-table filter, idempotence and missing-table harness. |

## What is granted

A row qualifies when **all** of these hold:

```text
SkinUnlockConf.type      == EResourceType.Skin (250)
SkinUnlockConf.skinType  == ESkinType.ActorSkin (1)
steamDlcId == wegameDlcId == nsDlcId == psDlcId == tappcDlcId == 0
no contentTag starts with "DLC_"          (covers DLC_BBEEX_X_Palette)
contentTag contains "BASE" or "BASE_NOT_INIT"
the leading actor id (id / 1000) is owned by the save
```

That is **81 rows** on the retail table (17 `BASE` + 64 `BASE_NOT_INIT`), for the owned
actors only. It includes the **16 boss-rush colours** (the English "Trial of Glory" row):
they carry `PreOrderReward_Console` *and* `BASE_NOT_INIT`, and the tag list is an OR-gate,
so the `BASE_NOT_INIT` gate passes on PC and the row is durable. A console/mobile tag only
skips a row that has no passing PC gate. The filter is computed from the live table; no id
list is hard-coded, so a game update cannot silently mis-grant.

Deliberately excluded:

| Subset | Rows | Why |
|---|---:|---|
| DLC packs (`3085820`, `3422870`, `3681910`, `4212180`) | 26 | Purchase required. |
| Collaboration palette (`4372140`, `DLC_BBEEX_X_Palette`) | 14 | DLC. |
| `NS2Edition_Gift` (Platinum `101801220`) | 1 | No passing PC gate; hidden by `Not_NS2Edition`. |
| `QUEST_*` co-op colours | 17 | Must not fake quest progression. |
| `BASEACTORUNLOCK_PT` (Platinum colour 03) | 1 | The game grants it itself when Platinum is owned. |

An unowned character's colours are skipped; they are picked up on the next pass after the
character item is received.

## Flow

1. **Arm** — `ApColoursWatcher` arms the module whenever a slot is configured
   (`ApMode.Enabled`), offline included. Colours are not AP state, so a reconnect or an
   unloaded ledger does not gate them.
2. **Login seam** — the `ModelPlayer.Login` postfix (installed after the character
   firewall's postfix) reads the table and the owned actors, then grants each missing
   qualifying id with
   `AddResource(Gm, 0, new STResource({ type: Skin, id, count: 1 }))`.
   The login response deep-copies `skinPack`, so `DB.Skin` (the colour picker) is correct
   without an extra round trip.
3. **Post-login ensure** — `colours.ensure` runs once per save/owned-actor set. It covers
   a login that ran before the JS install and a character received later in the same
   session; it drains `GetChangePack()` into `RC.UpdateChanges` so the picker updates
   immediately. The next poll in the same scope is a no-op.
4. **Idempotence** — `GetSkinCount(id) !== 0` skips an owned row before `AddResource`, so
   a second login/reload adds no duplicate id and no `delta 0` change entry.

The pass never writes `skinPack.skins`, `profile.actorSkinMap`, a `ContentUnlockConf` tag,
a DLC entitlement, a task, a quest, an achievement or a `4001` resource. Selecting a
colour remains the vanilla `ApiSkinEdit` path.

## Safety notes

- Every one of the five platform DLC id fields is checked. `CheckAvatarSkinRecordWithDLC`
  hard-codes `steamDlcId` and is **not** copied; `U.GetSkinDLCId` is platform-specific and
  unnecessary because "any non-zero platform id" is strictly safer.
- Only owned actors are considered. A granted row whose gate did not pass is deleted by
  `CheckAvatarSkinRecord` at the next login, and that deletion also drops the actor's
  whole `actorSkinMap` selection entry; the `BASE`/`BASE_NOT_INIT` filter makes that
  impossible.
- Character colours fire no task: the `CollectP0CountP1Paint` branch in `ChangeSkin` is
  guarded by an `AvatarSkinConf` row, which no character colour has.
- A vanilla save is untouched: the module is inert while disarmed.

## Diagnostics

F1/startup (`ApDiagnostics`) and the `Colours` log category report:

```text
colours=armed=True patched=True login=True total=140 grantable=81 owned=0 granted=81
        skippedDlc=40 skippedPlatform=1 skippedActor=N skippedGate=18 passes=1 errors=0 last=…
```

| Field | Meaning |
|---|---|
| `total` | Character-colour rows in the live table (140). |
| `grantable` | Durable non-DLC rows for an owned actor (81 on a full save). |
| `owned` | Grantable rows already owned before the last pass. |
| `granted` | Rows granted this session. |
| `skippedDlc` / `skippedPlatform` / `skippedGate` | Rows rejected by the DLC, platform-only and gate rules (40 / 1 / 18). |
| `skippedActor` | Durable rows skipped because the actor is not owned. |
| `passes` / `errors` / `last` | Passes this session, failures and the last granted id. |

A single `Colours` info line is written when the granted total changes; a failure is
rate-limited. There is no per-colour log spam.

## Tests

- `tools/js-tests/tests/colours.test.js` — synthetic table with DLC-id, DLC-tag,
  console, pre-order, quest, unowned-actor and valid rows; asserts the granted set and
  every skip count, the login pass, already-owned rows, the double-`ensure` no-op, a
  character acquired after login, the disarmed path and a missing-table refusal.
- `JsHardeningTests` — module registration/version, the `ApJsBridge` install constant, the
  `ApColoursBridge` → `bbee_colours.js` field contract and the verified game modules.
- `dotnet test` Debug/Release and `node --check js/*.js`.

## Acceptance mapping

| Acceptance line | Evidence |
|---|---|
| Every durable non-DLC PC colour of an owned character is owned after the login pass | Login-seam pass + harness filter matrix |
| DLC / collaboration / platform-exclusive rows stay locked | `isDlcRow` / `isPlatformOnlyRow` + harness rows |
| No avatar, music, decoration, `4001`, task, achievement or quest reward | Only `EResourceType.Skin` via `AddResource`; Discovery 47 §5 |
| Idempotent across login, reconnect, reload, restart | `GetSkinCount` guard + `already-done` ensure key |
| Vanilla save untouched | `armed` gate; F1 shows `armed=False` |
| F1 totals, skipped counts and errors | `colours=…` summary |
| Non-DLC scope documented | this file + Discovery 47 |

The in-game colour-menu pass (every durable colour selectable, every DLC colour still
locked, no duplicate after a reload) is an owner check on the release build.
