# Existing-save adoption and mismatch UX (issue #90)

> Issue: [#90](https://github.com/Magelon-png/BBEeArchipelagoMod/issues/90).
> Design: [`../discovery/17-item-receipt-idempotency.md`](../discovery/17-item-receipt-idempotency.md)
> §4.4/§5/§6, [`../discovery/24-archipelago-locations.md`](../discovery/24-archipelago-locations.md)
> §8/§12.4/§15.7, [`../discovery/23-archipelago-items.md`](../discovery/23-archipelago-items.md) §9,
> [`../discovery/05-default-character-unlock.md`](../discovery/05-default-character-unlock.md) §4.5.
> Ledger: [`74-item-ledger.md`](74-item-ledger.md). UI: [`88-ui-and-messaging.md`](88-ui-and-messaging.md).
> Families: [`75-character-firewall.md`](75-character-firewall.md), [`76-potential-gating.md`](76-potential-gating.md),
> [`77-mind.md`](77-mind.md), [`81-zone-watcher.md`](81-zone-watcher.md), [`82-boss-location-watcher.md`](82-boss-location-watcher.md),
> [`83-run-clear-victory.md`](83-run-clear-victory.md), [`84-tactics.md`](84-tactics.md).

A save may exist without a usable `bbee_ap` ledger: it was created before the mod was
installed, it was imported, the ledger was removed, or the first login was missed. Replaying
the whole item stream would re-grant characters, re-queue traps and re-apply fillers. Adoption
rebuilds the AP-owned state from what the save and the already-received AP stream can prove,
skips one-shot effects, moves the cursor to the stream end, and warns the player once.

## Files

| File | Responsibility |
|---|---|
| `Adoption/ApAdoptionSnapshot.cs` | Pure parser for the read-only save snapshot (`adoption.read`). |
| `Adoption/ApAdoptionPolicy.cs` | Pure family plan (locations) and the adopted-ledger rebuild from the stream prefix. |
| `Adoption/ApAdoptionBridge.cs` | C# wrapper for the `adoption` JS module. |
| `Adoption/ApAdoptionService.cs` | Main-thread consent/flow/outbox; hands the rebuilt ledger to the applier. |
| `Items/ApUnmappedRepairPolicy.cs` | Pure repair/prune plan for `unmappedItems` once an id becomes known. |
| `js/bbee_adoption.js` | Read-only save snapshot; no wrappers, no mutation, no packets. |
| `Items/ApItemApplier.cs` | Starts the flow on the `Adoption` start-policy result, performs the one commit/save, runs the repair pass, publishes the summary. |
| `UI/ApUiEvents.cs` | Native consent prompt, mismatch dialog, unknown-item warning, summary dialog. |
| `Data/ui_strings.json` | `dialog.adopt_foreign`, `dialog.adopt_mismatch`, `toast.adopt_unknown`, `toast.unmapped_item`. |

## Detection

`ApLedgerStartPolicy` already separates a brand-new save from an existing one. The adoption
flow is entered only for `Adoption`:

| Situation | Action |
|---|---|
| New save (`isNew == true`) and a ready namespace | `NewSave`: ledger at cursor 0, full replay (unchanged). |
| Existing save without `bbee_ap` | Adoption (prompt → rebuild → one save). |
| Late JS install (the load seam was missed) | Adoption; the save is never guessed as new. |
| Foreign namespace (`ApSaveIsolation.Foreign`) | The `dialog.adopt_foreign` prompt creates the sidecar first; adoption then runs. |
| Ledger present, identity matches | Normal cursor/hash validation and tail apply. |
| Seed/team/slot/slot name/starting character mismatch | Block + `dialog.adopt_mismatch`; nothing is applied. |
| Ledger schema too new or corrupt | Block + `dialog.adopt_mismatch`. |
| Save cursor ahead of the server stream | `BLOCK_AHEAD` + `dialog.adopt_mismatch`. |
| Changed prefix hash | `BLOCK_HASH` + `dialog.adopt_mismatch`. |
| Unknown item id in the adopted prefix | Recorded in `unmappedItems`, counted in the warning. |

A mismatched or foreign **ledger** is never overwritten: the acceptance rule is "blocks
before applying anything". Only a *missing* ledger is adopted.

## Family rules (owner decisions, 2026-11-29)

| Family | Adoption source | Result |
|---|---|---|
| Characters | `baseActorPack.dict` | Record the owned actors in the ledger as data. No grant during adoption and no revoke. The starting character is still the one-time `slot_data` grant (#75). |
| Potentials | Not `potentialSelectList` history | Only the `Potential` items already present in the AP stream prefix rebuild `potentialLines`. |
| Mind levels | `consciousInfo.level` | Raw prefix `2..min(raw, 50)` (#77 rule + #116). The effective level (`min(raw, 5 × copies, 50)`) stays the attrs/slots/effects cap. This is the owner's resolution of the issue-vs-#77 conflict: #77's validated raw prefix wins. |
| Mind crystals | `consciousCrystalPack.dict` | Owned crystals in the 42-id PC pool send their unlock location once, except the three NPC quest-granted ids (24/33/45, #115). Out-of-pool/conf-only ids are logged and never become items or locations. The AP item set stays stream-derived (usability is not granted by ownership). |
| Tactics | Live `BlessConf.All.filter(!invalid)` + `blessSelect` | Send every crossed fixed threshold once (15, 30, … 150). Invalid rows and quality 0 do not count. |
| Bosses | `bossRecordMap` + `dungeonBossRecordMap` | Resolve stage keys as **strings** through `SceneStageBase.Get` (following `RelatedSceneName`); variants collapse to one `BossId`. Adopt only the three shared bosses (`503301`, `503601`, `503401`) because they are actor-independent. `killedBosses`/`randomedBoss` are never read. |
| Clears | `actorRecordMap[actor].finishTimes` | Corroboration only (logged). `finishTimes > 0` does not send a clear location and is not a goal-count authority (#83). |
| Zones | Never from the save | Only the live phase edge (#81). |
| Traps / fillers | The stream prefix | Counted as skipped one-shot effects; never queued and never replayed. The buffer starts empty. |
| Zone access / potential / mind / crystal **items** | The AP stream prefix | Desired-state sets are rebuilt because they are AP items that were already received; no game effect runs during the rebuild. |

## Flow

1. `ApItemApplier` detects `ApLedgerStartAction.Adoption` and calls `ApAdoptionService.Begin`.
2. The service waits for the connected session and `GameGate.IsSafeForApState`.
3. The native Yes/No prompt (`dialog.adopt`) records consent. Decline leaves the save
   untouched and blocked from AP state for this save load.
4. The service requests a full `Sync` replay (the server answers with one `index: 0`
   packet containing the complete inventory) and waits until the in-memory stream count
   has been stable for 3 s. The login replay can start with the starting-inventory
   packet; adopting that partial prefix would let the rest run as a live tail and
   re-grant characters/re-apply traps. A genuinely empty stream sends no packet
   (AP 0.6.8), so an empty view is accepted only after a 10 s connected grace window.
5. `adoption.read` returns the readonly snapshot. The boss/tactics tables get a 3 s grace
   window so the first frames do not produce a partial plan.
6. `ApAdoptionPolicy.BuildLedger` creates the ledger with the current session identity,
   rebuilds the desired-state sets from the stream, records owned actors, skips trap/filler
   receipts, records unknown items, sets `lastAppliedIndex = stream.Count`, sets the prefix
   hash and `adopted = true`. The prefix is frozen at the read; a live item received during
   the flow stays in the normal tail and is applied normally afterwards.
7. The applier commits the ledger through `items.commit` (mirror required) and performs **one**
   `ManualSave`. This is the same #74 batch boundary.
8. After the save, the corroborated location keys are queued once. The outbox retries across
   a disconnect and drops keys that are not in `slot_data.location_ids` (logged, never guessed).
9. The single summary dialog reports adopted locations and skipped one-shot effects; unknown
   items add one warning toast.

**Important distinction:** the adopted prefix is the **pre-existing inventory** (for the
2026-11-29 imported save, the 4 starting items). The 43 corroborated locations are sent as
checks after the ledger commit; in a solo room the server answers those checks with the items
placed there (characters, traps, fillers, zone access, …). Those rewards are applied as
**live** items and advance the cursor afterwards. They are not a replay of pre-adoption
effects. The `effects=0` summary means the pre-existing prefix had no trap/filler; rewards
earned by the checks legitimately apply afterwards.

The location watchers (mind, tactics) continue to run their own 1 Hz adoption/catch-up; the AP
client dedupes checked/pending ids, and the adoption outbox is the only path for the shared
boss corroboration (the boss watcher is live-edge only).

## `unmappedItems` repair

`ApUnmappedRepairPolicy` walks the append-only queue once the slot data learns an id:

| Recorded position | Action |
|---|---|
| The ledger was adopted past it and the family is a desired-state family | Apply the handler + desired state from the recorded stream position, then remove the entry. |
| The ledger was adopted past it and the family is trap/filler | Remove the entry; a historical one-shot effect is never replayed. |
| The normal cursor already passed it | Remove the entry; the stream walk already applied it. |
| The cursor is still at/before it | Keep it; the normal engine applies it when it reaches it. |
| The stream no longer matches the recorded item | Keep it and never guess. |
| Still unknown | Keep it. |

## Diagnostics

F1/startup adds `adoption=…`:

```
phase=Completed reason=existing save without an item ledger consent=accepted prompt=True
snapshot=ok=True isNew=False actors=7 raw=32 crystals=2 tactics=73/297 bosses=2 clears=2 ...
plan=locations=77 effects=4 characters=7 mind=32 crystals=2 tactics=4 bosses=1 ... 
pendingKeys=0 sent=38 error=none
```

`ledger=` keeps `adopted=True`, the cursor/hash and `unmapped=N`. Every adoption decision logs
the save facts, the plan, the ignored out-of-pool crystals and the queued/skipped keys.

## Tests

`dotnet test` covers (314 tests):

* raw mind prefix at 52 → 50 locations; never 51/52;
* out-of-pool crystal ignored; pool crystals counted;
* tactics 50 → 15/30/45 only; 51 still 45;
* shared boss dedupe/variant collapse in the JS harness; zone bosses filtered in C#;
* `finishTimes == 0` never corroborates a clear; clear aggregates never create a location;
* adoption records owned actors, rebuilds potential/mind/crystal/zone sets, skips trap/filler
  and sets cursor/hash/`adopted`;
* unknown item recorded for the repair queue;
* empty-stream adoption is an empty adopted ledger;
* repair plan applies a now-known adopted receipt, prunes effects and normal-past entries, and
  keeps out-of-range/mismatched/unknown entries;
* snapshot parsing for strings/arrays/clears and ok=false reasons.

`node --check js/bbee_adoption.js` and a Node mock harness cover the full save facts, the
missing player (retry), missing tables (partial plan) and read-only/idempotent reads.

## Results — 2026-11-29 (in-game)

Room `21193290946636893040` (`BBEETest`), imported vanilla slot 1 in a fresh namespace
without `ap-session.json` or `bbee_ap`.

| Check | Result |
|---|---|
| Foreign namespace prompt | Shown once; accepted; sidecar created. |
| Native Yes/No result | `native dialog poll settled … accepted=True reason=result` for both prompts (the JS callback/Puerts timer path had failed). |
| Adoption consent | Accepted; `adoption plan ready locations=43 … characters=7 mind=32 crystals=6 tactics=4 bosses=1 clearCorroborations=2`. |
| Adopted prefix | `cursor=4` (the 4 pre-existing starting items); `adopted=True`; one `ledger saved`. |
| Corroborated locations | 43 checks queued once (32 mind, 6 crystals, 4 tactics, 1 shared boss). |
| Checks' rewards | The 39 reward items arrived afterwards as live items; applied once, cursor 43, `replay skipped 43/43`. |
| Pre-existing effects | `effects=0` (the prefix had no trap/filler); no historical effect was replayed. |
| Ledger consistency | No `BLOCK_HASH`/`BLOCK_AHEAD`; the next replay at cursor 43 matched. |
| Second load | Namespace `ready`, `ledger read cursor=43 adopted=True`, `replay skipped 43/43`, `checked=43`; no adoption prompt/summary, no `applied index=`, no item toasts. **Pass.** |
| Decline path | `poll settled accepted=False`, no ledger/summary. The first run exposed the tactics watcher sending 4 checks; now gated on `ApItemApplier.LedgerLoaded`. Retest: `checked=0` on connect and no tactics/check line. **Pass.** |
| Mismatch path | A save with the #83 ledger (`seed 2424…`, slot 2) in the 2119 namespace: `ledger read seed=2424…`, `BLOCKED: the save ledger belongs to seed '2424…', but the server seed is '2119…'`, `adopt-mismatch` dialog, no `applied`/save. Item toasts for the blocked replay are now suppressed. **Pass.** |
| Unknown-id repair | Synthetic room: start inventory `6200999` absent from the first `slot_data`; adoption recorded `unmapped=1`. Restarted with `6200999 → bbee_item_character_102201`: `unmapped repair resolved=1 applied=1 remaining=0`, `replay skipped 44/44`, `ledger saved … unmapped=0 adopted=True`. **Pass.** |
| Stale-save safety | A previous run's ledger (`cursor=61`, old hash) correctly produced `BLOCK_HASH` before the namespace was reset; that was the stale save, not an adoption defect. |

The only unrelated log noise is the game's
`unhandledRejection … reading 'Recycling'` while an abandoned native dialog is recycled
during a scene transition (#88 known behavior), not the ledger/adoption path.

## Unknown-id fixture (manual test 4)

The world never sends an id that is absent from `slot_data.item_ids`, so this test needs a
modified multidata. Recipe used on 2026-11-29:

1. Load `multidata.archipelago` with AP's `Utils.restricted_loads(zlib.decompress(data[1:]))`.
2. Set `precollected_items[slot] = [6200999]`.
3. Save as **unknown** with `bytes([3]) + zlib.compress(Utils.restricted_dumps(obj))`.
4. For the **known** variant, replace the unused catalog id `6200009` with `6200999` and keep
   its `bbee_item_character_102201` key (`item_ids` count stays 239 and the `item_keys` set is
   unchanged), then save the same way.
5. Start the unknown room; adopt the imported save. It records
   `unmapped item id 6200999 at index 0`, `adopted=True`, `unmapped=1`.
6. Restart the room with the known multidata. To reproduce the same stream (the phase-1
   44-item prefix), connect a protocol client as the slot and send the same 43 location checks
   (`6304001..6304032`, crystals `6306001/…/6306033`, tactics `6305001..6305004`, boss
   `6303001`); the server sorts the rewards by item id, matching the ledger hash.
7. Load the save: `unmapped repair resolved=1 applied=1 remaining=0`, `replay skipped
   44/44`, `ledger saved … unmapped=0`.

`6200999` is in the character id range; `6206999` would be a zone-access id and the known
`bbee_item_character_*` key is rejected by `ApSlotData` before the repair runs.

## In-game acceptance (fresh checklist)

Use an existing non-AP save copied into a **fresh** AP namespace (do not copy the
`bbee_ap` key). The item ledger must be absent.

1. Connect on the title, load the copied save. Expected: `adoption required`, one
   `dialog.adopt` prompt; decline leaves the save untouched and the status at
   `AP: adoption required`.
2. Accept. Expected: `adoption plan ready …`, one `ledger saved cursor=<pre-existing
   inventory> … adopted=True`, the summary dialog (no item toasts for the pre-existing
   inventory), then the 43 checks are queued. In a solo room the server may answer those
   checks with reward items; those apply as live items and advance the cursor afterwards.
3. The tactics and mind prefixes are sent once; a second load sends nothing new and shows no
   second summary. The shared boss check is queued once.
4. Characters are not re-granted and no owned actor is revoked. Traps/fillers from before the
   adoption do not fire.
5. A foreign/copied ledger with a different seed/team/slot, a shorter stream or an edited
   prefix shows `dialog.adopt_mismatch` and applies nothing.
6. An unknown id in the adopted prefix appears in `unmapped=N` and the warning toast; a later
   build with the id in `slot_data.item_ids` resolves it through the repair pass.

## Known limitations / deliberate deviations

* **Mind adoption uses the raw prefix** (`2..min(raw, 50)`), not the issue's
  `min(raw, 5 × copies, 50)` effective prefix. The owner chose to keep #77's validated rule;
  the effective value remains the attrs/slots/effects cap. Level 1 is the save's start value
  and is not a check (#116).
* **Clear aggregates are log-only**, following #83. Adopted clears do not send locations and
  do not advance the three-character goal.
* **Zone bosses are not adopted** even when `bossRecordMap` contains them: the save cannot
  bind a zone boss to a character. Only the three shared bosses are actor-independent.
* Adoption requires a connected session because the cursor is anchored to the current server
  replay. An offline save stays in `AdoptionRequired`; it is never guessed.
* A declined adoption is sticky for the loaded save; reload the save or restart to retry.
