# Mind levels and mind crystals (issue #77)

> Issue: [#77](https://github.com/Magelon-png/BBEeArchipelagoMod/issues/77).
> Discovery: [`../discovery/23-archipelago-items.md`](../discovery/23-archipelago-items.md)
> §5, §11; [`../discovery/24-archipelago-locations.md`](../discovery/24-archipelago-locations.md)
> §14. Dependencies: #74 (ledger/handlers), #70 (JS runtime), #72 (check sending),
> #73 (`slot_data` maps), #75 (character firewall), #87 (mode availability).

The game calls the system **Conscious** (the UI says mind). It is save-level, not
per-character. V1 makes the mind progression AP-owned: a Progressive Mind Upgrade counter
raises the effective level cap. The **raw** level fires the 49 mind-level checks (levels
2..50); the **effective** level is what the game applies (attrs, slots, effects). Each of the
42 PC mind crystals is a desired-state item that gates usability. A crystal the game
unlocks is still only a game unlock; it does nothing until the AP item arrives.

> **World-side 1.2.0 (2026-11-29).** The world now owns 49 mind-level checks (levels 2..50;
> level 1 is the save's start value, #116) and 39 crystal checks (crystals 24, 33 and 45 are
> granted at login by NPC quests, #115). The 42 crystal **items** and the 10 mind copies are
> unchanged. Crystal locations also obey the per-crystal zone gates from #117; see
> [`117-crystal-zone-rules.md`](117-crystal-zone-rules.md). The mod-side halves ship in this
> mod release: the watcher, adoption and `slot_data` contract use `2..50` and skip the three
> quest-granted crystal locations.
>
> **World-side 1.3.0 (2026-11-30, #136).** The 49 checks keep their ids and names but the AP
> world now paces them in six zone tiers: levels 2-9 open with the first run, 10-17 need
> one progressive zone copy, and so on through 42-50 with five copies (#140 replaced the
> five `Zone N Access` items). The tiers are a contiguous chain, and the rule has no crystal
> or effective-level requirement. The mod-side watcher,
> adoption and raw-prefix sender are unchanged; only the generator placement behind these
> checks changed. See [`52-apworld-regions.md`](52-apworld-regions.md).

## Files

| File | Responsibility |
|---|---|
| `Mind/ApMindPolicy.cs` | Pure effective-level policy `min(raw, 5 × copies, 50)` plus raw-level milestones 2..50, level keys, crystal keys. Unit-tested. |
| `Mind/ApMindCatalog.cs` | The frozen 42 PC crystal ids, the 3 quest-granted ids (24/33/45), the 11 Advanced boss-kill ids (#152) and the 88 handled location keys (49 levels + 39 crystals). |
| `Mind/ApMindItemHandlers.cs` | `MindUpgrade` and `MindCrystal` handlers. They only validate and let #74 advance the ledger; the game mutation is JS. |
| `Mind/ApMindBridge.cs` | C# wrapper for `mind.arm`, `mind.apply`, `mind.state` and the diagnostics currency grant. |
| `Mind/ApMindWatcher.cs` | 1 Hz scheduler/location sender: pushes copies/crystals, reads raw level and owned crystals, sends the 49 level and 39 crystal checks. |
| `Mind/ApMindCurrencyProbe.cs` | Debug-only `Home` currency grant for the runtime test (#122; moved off F2 by #131). |
| `js/bbee_mind.js` | The game override: effective attributes, crystal slot/effects/score and equip gates, `AP item required to equip` detail text, login sanitize, the #152 Extreme → Advanced boss-kill task credit, and diagnostics. |

## Effective level

```
effectiveMindLevel = min(consciousInfo.level, 5 × mindUpgradeCopies, 50)
```

* `mindUpgradeCopies` is the #74 ledger counter (0..10), never the raw item count or a
  UI event counter. The 11th copy is a ledger no-op and still advances the cursor.
* The raw `consciousInfo.level` is never rewritten. The game may reach 52 or 91; the
  **raw** value is what fires the 49 level locations (`2..50`), while the
  **effective** value is what the game applies.
* With **0 copies**, leveling the raw mind level still fires the raw-level locations
  from level 2 up, but the game applies nothing: `effective = 0`, so attrs, slots and
  crystal effects stay off until the first `Progressive Mind Upgrade` arrives. The
  watcher logs `mind raw level is N: raw-level locations 2..N still fire, but effective=0
  ...` once a minute to make this visible (never at level 1, which fires nothing).
* `ModelPlayer.GetConsciousLevelAttr()` returns the attrs for the effective level (an
  empty list at 0).
* `ConsciousCrystalSlotConf.unlockLevel` checks use the effective level. A slot above the
  cap stays locked even if the raw level is high. The slot list is re-locked from the
  effective level after the vanilla `SetSelect`; the `ConsciousSlot` overview and
  `ConsciousLevelUp` slot strip are re-locked after their native refresh too, so every
  screen agrees. An equip click into a raw-unlocked but cap-locked slot is refused
  client-side with
  `Crystal slot <n> needs effective mind level <unlock> (AP cap <effective>)`, so it never posts the
  request that would log an HTTP error or mutate the local slot map.

The 49 mind-level locations are `bbee_mind_level_2..50` (level 1 is the save's start value
and is not a check, #116). The AP world paces them in six zone tiers (#136); the mod-side
sender still reads the raw level and uses the same keys. They are sent in order when the
**raw** level reaches `n`; the
1 Hz watcher is the catch-up path after a level-up. Adoption sends the raw prefix
`2..raw` once per save load; the AP client/server checked set absorbs a reconnect, and
values above 50 are never sent. The watcher logs the raw and effective values together so a
0-copy save is not mistaken for a broken sender.
[#90](90-ledger-adoption.md) follows the same raw-prefix rule for existing saves.

## Mind crystals

* 42 items `bbee_item_mind_crystal_<crystalId>` are a desired-state set in the ledger.
* 39 locations `bbee_mind_crystal_<crystalId>` fire on **first acquisition** of the game
  crystal (`HasConsciousCrystal` false → true). A level-up 1→3 is not a new location.
  Crystals 24 (Straightforward), 33 (Plenty of Chances) and 45 (Mixture Replenishment) are
  granted by NPC quests when a save starts and have no check (#115); their items stay in
  the pool. A located crystal whose in-game unlock needs a zone also requires that
  `Zone N Access` item in logic (#117). A full "complete every quest" write would add
  `GetFromNpc` crystals 15/23/34/43, which **do** have checks; see
  [Discovery 46 §5.4](../discovery/46-complete-tutorial-quests.md#54-checkcrystalstatus-a-ids-from-b).
* The game may unlock/purchase a crystal (fragments, task, quest reward); the purchase
  remains **visibly unlocked** in the crystal list. The AP item only gates **equipping**:
  * `ModifyCrystalSlot` rejects a crystal whose item is missing (toast
    `AP item required to equip`) and a slot above the effective cap;
  * `Crystal.GetDesc`/`GetDescWithNextLevel` replace the detail text with
    `AP item required to equip` while the game owns the crystal but the AP item is
    missing, and restore the native description when the item arrives;
  * the equip click is refused client-side before the server call for the same reason;
  * `GetConsciousCrystalEffects` and `GetConsciousCrystalScore` skip unusable equipped
    crystals;
  * slots that become unusable are cleared at login and whenever the AP set changes
    (`sanitizeSlots`), including the stale `DB.ConsciousCrystal.equiped` flag, so a
    missing-item crystal cannot look equipped.
* **Story task precompletion:** a crystal can be bought only after its in-game task and
  currency. Quest/narrative/progression tasks (`GetFromNpc`, `UnlockP0Mode`,
  `CollectMplot`, `ComposePnPlot`, `GetMplotFragment`, `TriggerP0PlotP1Result`,
  `CollectP0Ending`, `CollectStdPlot`, `CollectArcPlot`, `ReadConsoleEnding`,
  `FinishNewbieTutorial`) are set to `Finished` on arm/login and mirrored into
  `DB.Player.ConsciousTask`, so the player only needs the currency for those crystals.
  Combat/economy tasks (`KillP0ModeP1Boss`, `MaxCombo`, shop/flask tasks, etc.) remain
  the player's in-game actions, with one cross-mode exception below.
* **Extreme → Advanced boss-kill credit (#152):** 11 pool crystals use the
  `KillP0ModeP1Boss` task family with the Advanced (internal `Master`) mode parameter:
  Violent Impact (3), Trap Resistance (5), Indestructible (6), Infiltration (10),
  Defensive Combo (16), Emotional Value (20), Respite (21), Discount (22), Take
  Initiative (25), Vengeful Wrath (47) and Solo Performance (51). A boss defeat in an
  **individual** Mind Training session running on **Extreme** also advances the matching
  Advanced-mode task through the native `TaskUtil.CheckTask` path (Crystal scope), so the
  player model and `DB.Player.ConsciousTask` both update and the crystal screen/RedPoint
  refresh without a relog. The credit is the same scope as an Advanced kill (same task
  type, mode parameter and boss) and runs once per kill on the boss-defeat edge; the
  1 Hz poll never credits, so a restored finished boss room cannot double-count. The
  crystal stays locked until purchased (native currency, AP item and equip gates are
  unchanged). Normal requirements are never satisfied by an Extreme kill, and Advanced
  and Normal kills behave exactly as before. `bbee_mind.js` resolves the live set from
  `ConsciousCrystalConf` and F1 `mind=` reports `advancedBoss=<live>/<frozen>`,
  `advancedBossMismatch`, `crossCredits` and `lastCrossCredit`; the frozen list in
  `ApMindCatalog.AdvancedBossTaskCrystalIds` is checked against the CSV by
  `ApMindPolicyTests`.
* The PC pool is `Misc.consciousMisc.poolId` (42 crystals). A save crystal outside the
  pool is logged and ignored; it gets no location and cannot be equipped. A pool/conf
  mismatch is logged in F1; the 11 conf-only ids are expected and are not items or
  locations.
* `MindCrystal <id>` items outside the frozen 42-id pool are rejected by the item handler
  instead of being half-applied.
* **Display names:** the AP item and location names use the game's localized
  `ConsciousCrystal_<id>` name (the same string the toast uses). The committed
  `docs/data/23-mind_crystals.csv`, `23-item_catalog.csv` and `24-location_catalog.csv`
  now contain the 42 captured names (for example `Bloodthirst`, `Respite`,
  `Flow State`); the stable keys remain `bbee_item_mind_crystal_<id>` /
  `bbee_mind_crystal_<id>`. The one-time runtime dump (`crystal name id=… text=…`) stays
  in the module for future game updates. The captured set has no duplicate item names; if
  a future update introduces one, the id is appended to keep AP names unique.

## Debug currency key

Crystal unlocking and upgrading spend the live `ConsciousCrystalConf` costs; mind levels
spend the current `ConsciousLevelConf` cost. The crystal **upgrade** currency
(`ConsciousCrystalFrag` in the current live table) is used only for crystal levels:
level 2 costs **2** units and level 3 costs **3** units. It is not an unlock or
mind-level currency. [#80](80-buffered-filler.md) plans to add AP (`Currency_1`) and
Fragmented Mind fillers so the same economies can be topped up by the item pool. For a
test save, enable:

```ini
; Debug builds only (#122); a Release build does not bind [Diagnostics].
[Diagnostics]
MindCurrencyProbe = true
MindCurrencyProbeKey = Home
MindCurrencyAmount = 10000
```

Press **Home** in a loaded AP save (the login/guide-status seam is not required; the save
must be loaded and the mind module armed). If the
Conscious tables were not yet loaded when the save was read, the watcher logs
`waiting for conscious tables` and re-applies once they are visible. It reads the live
costs and grants `MindCurrencyAmount` of:

* every resource in the current `ConsciousLevelConf` level-up cost;
* every pool crystal’s level-1 unlock cost;
* every owned crystal’s next-level upgrade cost.

It filters `Item 4001/4091/4092`, refreshes the change pack, and logs
`currency probe granted amount=… resources=… levelCosts=… unlockCosts=… upgradeCosts=…`.
`ConsciousCrystalFrag` is granted only when it appears in one of those live costs (it is a
crystal **upgrade** currency, not a universal unlock or mind-level currency). This is
Debug-only and disabled by default (#122).

## Diagnostics

F1/startup print `mind=…`:

* `armed`, `patched`, `patchParts`, `login`;
* `raw`, `copies`, `effective`;
* `apCrystals`, `owned`, `equippedUsable`;
* `pool`, `conf`, `confOnly`, `outside`, `mismatch`;
* `lockBlocks`, `sanitized`, `storyTasks` (precompleted task count), `sent=levels:…/crystals:…`,
  `errors`, `lastAction`, `lastError`.

`ApMindWatcher.HandledLocationKeys` advertises all 88 keys to the #73 drift report.
The `mind=` row also reports `questGranted=3 skipped=N`: the three NPC quest-granted crystals
(24/33/45) that the save owns and that produce no check.

## Acceptance checklist

- Fresh save, 0 copies: effective 0, no mind attrs/effects; raw-level checks still fire
  (raw 1 → no check; raw 3 → checks 2–3).
- 1 copy + raw 3: effective 3, checks 2–3, attrs level 3.
- Raw 10 + 1 copy: effective 5, checks **2–10**, slots above 5 locked, attrs capped at 5.
- 2 copies: effective 10, checks 2–10 (catch-up exactly once).
- Raw 50 + 10 copies: all 49 checks; reload adoption sends `2..50` once.
- Raw 52 + 0 copies: checks `2..50`, effective 0; + 10 copies: checks stay `2..50`,
  never `1/51/52`.
- A fresh save shows no `bbee_mind_level_1` and F1 `sent=levels:0` until raw level 2.
- F2 **Progression** shows `Effective mind level: min(raw, 5 × copies, 50)` with the raw
  level and `copies/10`; zero copies explains that raw-level checks still fire but
  attributes do not, and no watcher snapshot shows a waiting line. F1 `progress=` carries
  the same value as `mind=effective/raw copies=n` (#177).
- The three quest-granted crystals (24/33/45) are owned at login and send no location.
  The #173 new-save bootstrap also completes quest 10, but `bbee_mind.js` v5 drops the
  native `GetFromNpc` grant of crystal 23 "Domination" on the `PlayerInitialize`
  `AddResource` path, so **Domination is not owned at login**; it must be bought, and its
  location fires on that acquisition. F1 shows `questGranted=3 skipped=3`,
  `patchParts=…,questGrant`, and no `unknown location key` warning.
- A crystal purchased without its AP item stays visibly unlocked but is not equippable,
  shows `AP item required to equip`, and has no effect; after the item it is usable. The
  unlock location fires once.
- A raw level 53 / 0-copy save shows the slots locked at effective 0. Equipping a crystal
  shows `Crystal slot 1 needs effective mind level 5 (AP cap 0)` without an HTTP error or a
  local slot mutation; after one `Progressive Mind Upgrade` (effective 5), slot 1 unlocks
  and the owned crystal equips normally.
- A story-task crystal (for example `GetFromNpc`/“Night and Dawn”) is unlockable with
  currency only; the task is `Finished` in the model and the DB mirror. A combat/economy
  task still requires its in-game action.
- A pool mismatch is logged; an outside-pool save crystal is ignored.
- No duplicate checks on reload/reconnect.

## Verification

- `dotnet build` Debug/Release: 0 warnings / 0 errors.
- `dotnet test`: **196 passed, 0 failed** (9 mind policy/catalog cases plus the
  existing suite).
- `node --check js/bbee_mind.js`: OK.
- A Node mock harness validated effective 3/5/10, raw milestones, missing-item
  description/equip rejection, slot-above-cap rejection, effects/score skipping, the
  currency grant, and the vanilla inert path.
- The regenerated test room's spoiler lists `Mind Crystal - Bloodthirst`, `… - Respite`,
  `… — Flow State`, etc.; the AP server data package accepts the real item names
  (`/send BBEETest "Bloodthirst"` resolves to the crystal item).
- In-game runtime pass: pending; use the checklist above plus the Home currency key.
