# Tactics threshold locations (issue #84)

> Issue: [#84](https://github.com/Magelon-png/BBEeArchipelagoMod/issues/84).
> Discoveries: [`../discovery/24-archipelago-locations.md`](../discovery/24-archipelago-locations.md)
> §15; [`../discovery/24a-additional-location-candidates.md`](../discovery/24a-additional-location-candidates.md)
> §2.
> Dependencies: #70 (JS runtime), #72 (check sending), #73 (`slot_data` location ids),
> #77 (the save-global model read pattern).
>
> The run-level tactic set (`fesActor.blesses`) has **no owned/equipped cap**; the
> `BlessSelectLimit` heat punish locks offer cards, not owned tactics
> ([Discovery 45](../discovery/45-tactic-limit.md)).
>
> The tactic offer/selection model, the quality/gradation split and the guaranteed-minimum
> rarity seam are documented in [Discovery 44](../discovery/44-tactic-rarity.md). The
> implemented item (every selectable card at the floor) is
> [`163-tactic-rarity.md`](163-tactic-rarity.md).

The game's **Tactics** are the in-run blesses/strategies. The collection is persisted
save-globally in `dungeonInfo.record.blessSelect` as `blessId → highest quality`; it is not
per character. V1 exposes ten shared threshold checks, one every 15 tactics up to 150:

| Key | Display name |
|---|---|
| `bbee_tactics_15` | Tactics Collected - 15 |
| `bbee_tactics_30` | Tactics Collected - 30 |
| `bbee_tactics_45` | Tactics Collected - 45 |
| `bbee_tactics_60` | Tactics Collected - 60 |
| `bbee_tactics_75` | Tactics Collected - 75 |
| `bbee_tactics_90` | Tactics Collected - 90 |
| `bbee_tactics_105` | Tactics Collected - 105 |
| `bbee_tactics_120` | Tactics Collected - 120 |
| `bbee_tactics_135` | Tactics Collected - 135 |
| `bbee_tactics_150` | Tactics Collected - 150 |

There is no `all` threshold; tactics beyond 150 add no check. The world already owns all ten
numeric ids and publishes them in `slot_data.location_ids`, so this issue changes no world
data.

## Files

| File | Responsibility |
|---|---|
| `Tactics/ApTacticsCatalog.cs` | The frozen ten thresholds, the canonical key format and the ten handled keys for #73 drift. Pure. |
| `Tactics/ApTacticsPolicy.cs` | The valid-collection count, the crossed-threshold prefix and the stable arm signature. Pure and unit-tested. |
| `Tactics/ApTacticsBridge.cs` | C# wrapper for `tactics.arm` / `tactics.apply` / `tactics.state`; parses the live count and diagnostics. |
| `Tactics/ApTacticsWatcher.cs` | 1 Hz scheduler and the only location sender. Adopts the prefix on load/reconnect. |
| `js/bbee_tactics.js` | Reads the live valid set and the save's `blessSelect`, and wraps the two server-model seams. |

## The count

```
Xlsx.BlessConf.All.filter(row => !row.invalid)          // live valid ids
    .filter(row => blessSelect[row.id] > 0).length      // collected valid ids
```

Rules:

* the valid set is computed from the **live** `BlessConf.All`; the offline dump has 298 rows
  and the live 2026-11-25 build 297, so the watcher never assumes a constant;
* `invalid` rows are excluded before counting, even when `UnlockBless()` filled their keys;
* a key with quality `0` (or a negative/malformed quality) is not collected;
* a repeated/re-selected tactic only raises its quality, so it does not change the count;
* the count is save-global; there is no actor key and no per-tactic event.

The count is read through `ModelPlayer.Instance.dungeonInfo.record.blessSelect` and falls
back to `DB.Player.BreedDungeon.Value.record.blessSelect` when the player split model is not
readable.

## Observed seams

`js/bbee_tactics.js` installs two idempotent, return-preserving wrappers and one poll:

1. `Server/Model/Player.ModelPlayer.prototype.UpdateBlessRecord` — postfix, the primary
   seam called by `selectBless` and `BreedDungeonBalance`; it re-reads the count only.
2. `ModelPlayer.prototype.UnlockBless` — postfix, the bulk/GM/story fill path. It only
   re-reads the resulting count, so a bulk unlock adopts the crossed thresholds (at most the
   ten fixed ones) instead of generating hundreds of events.
3. `tactics.state` (1 Hz) — the same read. It is the fallback for a missed wrapper, a save
   restored after login, or a late-loaded `ModelPlayer`.

Every patch is inert while `armed=false`, so a vanilla save is untouched. No wrapper changes
an argument or a return value.

## Sending, dedupe and adoption

`ApTacticsWatcher` computes the crossed prefix with `ApTacticsPolicy.ThresholdsCrossed`, keeps
only thresholds not claimed in this save, resolves each key through
`slot_data.location_ids`, and sends the batch with `IApClient.CheckLocations`.

* Adoption: on save load/reconnect every threshold `<= current valid count` is sent once. A
  save with 50 valid tactics sends `15/30/45`; a new tactic at 51 sends nothing until 60.
* Dedupe: the per-save C# claim set plus the AP client's checked/pending sets. The 1 Hz poll
  and a repeated tactic cannot re-send.
* A false `CheckLocations` answer while connected means “already checked/pending”; the keys
  are claimed so the poll does not retry forever. While disconnected nothing is claimed, so
  the next connected poll sends the prefix once.
* The watcher is gated on AP mode, a loaded save **and a loaded save ledger**. The
  tactics collection itself is pure game-save progression, but since #90 no check is sent
  while the ledger adoption is pending or declined: a declined adoption must not apply AP
  state. A new save creates its ledger on the first applier tick, and an adopted save loads
  it during the adoption batch, so the checks follow the normal/adopted ledger.

## Diagnostics

F1/startup prints `tactics=…`:

* `armed`, `patched`, `parts` (`updateBless,unlockBless`);
* the pushed `thresholds=[…]`;
* `valid` (live valid rows), `collected` and `crossed=[…]`;
* `save`, `updateSeen`, `bulkSeen`, `source` (`arm/updateBlessRecord/unlockBless/poll`);
* `sent` (checks queued this session), `errors`, `lastAction`, `lastError`.

A count change logs
`tactics count collected=… valid=… crossed=[…] source=…`; every sent batch logs
`sent N tactics threshold location(s) up to count=…`.

## Acceptance checklist

- A new valid tactic crossing 15 sends `bbee_tactics_15`; a duplicate tactic does not change
  the count.
- A save with 50 valid tactics sends 15/30/45 once; a new tactic at 51 sends nothing until 60.
- Reaching 150 sends `bbee_tactics_150`; no check fires above 150.
- Invalid rows do not count; a quality-0 legacy key does not count.
- A bulk `UnlockBless()` is adopted as the resulting count (the crossed thresholds at most
  once), not as one event per tactic.
- The live valid set is `BlessConf.All.filter(!invalid)`; a 297-row build still sends only
  the fixed thresholds it crosses.
- Reload/reconnect does not duplicate checks; a disconnected count is sent once on reconnect.

## Verification

- `dotnet test`: **279 passed** (10 new catalog/policy cases).
- Debug/Release: 0 warnings / 0 errors.
- `node --check js/bbee_tactics.js`: OK (node:22 Docker).
- Node mock harness: 14/15 boundary, duplicate quality, invalid and quality-0 exclusion,
  50/51/60 prefix, bulk unlock adoption, 151-cap, DB fallback, disarmed inert path.
- No world change: the ten keys and numeric ids are already in the catalog/slot_data.
- In-game pass (2026-11-28, copied vanilla slot 1 placed in AP temporary slot 4):
  `collected=73 valid=297 crossed=[15,30,45,60]` sent once; the server received
  `Tactics Collected - 15/30/45/60`; a save reload re-read the count but sent nothing
  again. The item ledger was in `AdoptionRequired` (#90), as expected for the copied save,
  and did not block the watcher. The wrapper/bulk/150+ paths remain unit/harness coverage.
