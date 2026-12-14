# External JavaScript overrides

This folder is copied next to `BbEeArchipelagoMod.dll`. `ApJsLoader` reads every
`**/*.js` file here at startup and logs its path, byte size, SHA-256 and the optional
`@version` marker from the first lines.

> How the files are installed, called and observed (transport envelopes, install chunk,
> per-module method contract, fallback matrix, and the checklists for adding a module or
> a bridge) is documented in [`../docs/js-bridge.md`](../docs/js-bridge.md).

Rules:

- Game-override JS lives here, never inline in C#.
- A JS file must be a self-contained expression that can be evaluated with
  `Puerts.JsEnv.Eval<string>(...)`. Return a short status string when possible.
- Editing a file is picked up on the next game launch. V1 has no hot reload.
- A missing file requested through `ApJsLoader.Require("name.js")` is logged as an
  error and throws; consumers must fail loudly instead of silently disabling a feature.
- The JS files ship in both build configurations. The C# probes that call the
  diagnostics-only entry points below (clobber, currency grant, repair/token removal,
  room finish) are compiled out of Release (#122), so those entry points stay unreachable
  in a release build.

## Shipped files

| File | Purpose |
|---|---|
| `foundation.js` | Namespace/version marker that proves the external folder was packaged. |
| `bbee_runtime.js` | Runtime integration (#70) + native UI bridge (#88) + item ledger save plumbing (#74): `bbee.ap.*` namespace, feature-module registry, `TsDataSaveManager` lifecycle wrappers, JSON host, Breed run snapshot, `ui.toast`/`ui.dialog`, `items.ledger.read`/`items.commit` (DB mirror required; missing mirror hard-fails) and the diagnostics-only `items.clobberProbe`. |
| `bbee_characters.js` | Character ownership firewall and starting-character grant (#75): `ModelPlayer.AddResource` firewall, `Item 4001/4091/4092` cleanup, `HandleApiResourceConvert(.Status)` block, login-seam grant and the idempotent per-item character grant. It registers the `characters` module and asks C# (`ApJsBridgeResult.CharacterPolicy`) for the decision. |
| `bbee_colours.js` | Non-DLC character colours (#176): reads `SkinUnlockConf`, keeps the durable free rows of owned actors (`BASE`/`BASE_NOT_INIT`, no platform DLC id, no `DLC_*` tag) — including the 16 boss-rush `FightReward` colours — and grants them through `AddResource(Skin)` in a `ModelPlayer.Login` postfix plus an idempotent post-login `ensure`. DLC, collaboration, platform-only (NS2), quest-gated and unowned-actor rows are never granted. It registers the `colours` module. |
| `bbee_bootstrap.js` | Story-free bootstrap (#86/#173, v2): `GuideManager.prototype.GetStatusFromServer` postfix, tutorial skip, the complete 54-key PC guide map and the safe 35-quest subset (plus dialogue 30000), `GuideUtils.GetTotalBreedTimes` pedestal patch, `IModeSelect`/`DecorationFloorPlat` force-enable, prep-room guard and the late `BattleTutorial.SkipTutorial` fallback. It registers the `bootstrap` module, asks C# (`ApJsBridgeResult.BootstrapPolicy`) for the decision and receives the authoritative guide/quest plan in `bootstrap.arm`. |
| `bbee_difficulty.js` | Mode availability, Expert buff/heat-training unlock and the progressive Entropy setup (#87, #108, #158, v5): adds Normal/Advanced/Extreme to `baseInfo.availableMode` and mirrors the list into `DB.Heat.AvailableMode`; unlocks every `ExpertModeConf` buff in `heatRecord.expertModeUnlock` and clears the active/DB `ExpertBuffList` `IsLock` flags without changing `IsOpen`/`currentExpertMode`; raises `heatRecord.currentLevel` to the last `HeatLevelConf` row. For a `progressive_entropy` seed only, it also writes the shared Advanced/Extreme preset at the **Progressive Entropy Reduction floor** (`max(0, startingMinimumEntropy − entropyStep × regulators)`, default 100/10; all rows at max, reduced to the floor), applies the C# mode decision once per session (keep the saved unlocked mode, seed Extreme only for a new/invalid/locked save), rehydrates `DB.Heat` locally, guards the menu/model save below the floor or above the cap and drops Item 4001/4091/4092 heat rewards. With `difficulty_unlocks` it starts on Extreme and rewrites the available-mode list as the `Advanced Mode`/`Normal Mode` items arrive. The preset probes use the table's silent log level so a missing HeatPunishConf row never floods the log. A `normal` seed keeps the 2.0.0 behaviour. |
| `bbee_mind.js` | Mind levels/crystals (#77, v5): raw-level checks vs `min(raw, 5 × copies, 50)` effective attrs; crystal slot/effects/score/equip-click gates; purchased crystals stay unlocked and show `AP item required to equip` until the item arrives; the slot list, overview and level-up strip are re-locked from the effective cap to avoid raw-level HTTP errors; login sanitize (slot map + `DB.ConsciousCrystal.equiped`); one-time localized crystal-name dump; diagnostics-only currency grant. v4 (#152) resolves the 11 Advanced-mode boss-kill crystals from the live tables and lets an Extreme boss defeat advance the matching task through the native `TaskUtil.CheckTask` path. v5 drops the `PlayerInitialize` `GetFromNpc` grant of the C#-supplied suppressed ids (`23` "Domination") so the #173 quest 10 completion cannot hand out a located crystal for free. The item ledger owns the copies/crystal set; C# pushes it through `mind.arm`/`mind.apply`. |
| `bbee_potential.js` | Potential-line gating and `auto_grant` (#76/#138, v4): wraps `OrderPotentialRandomGenerator.RandomAllOrderPotential` with a temporary `ActorPotentialPool` swap, gates the order-99 damage filler, expands cross-line `preLabels` transitively and scopes the filter to `ModelBreedDungeon` so Dead Cell/Explore/PvP keep vanilla pools. `add_to_pool` keeps that offer filter; `auto_grant` grants every received line's rows through `FesActorUtils.AddPotential`, closes the offer pool and tops restored runs up at 1 Hz. In Co-op and online Team it reconciles **both** FesActors (`ModelBreedDungeon` and `ModelSecondBreedDungeon`) against each actor's own received lines. The item ledger owns the `actorId → orderId` line set; C# pushes the mode and the set through `potential.arm`. The read-only `potential.history` entry point (#131) expands the save's `potentialSelectList` row ids to order ids for the progress screen. |
| `bbee_zones.js` | Zone completion checks (#81) and the shared zone-access gate (#78): observe-only wrappers on `RequestFinishStageData`/`RequestSelectBlessReward`/`RequestEnterNextPhase`/`FinishPhase`, one `Zone` event per `(actor, phase)`, and the `FinishPhase`/`RequestEnterNextPhase`/`breedStageInit` gate that forces a loss instead of entering a zone without its `Zone N Access` item. The ledger owns the unlocked-zone set; C# pushes it through `zones.arm`. |
| `bbee_bosses.js` | Boss completion checks (#82) and the per-run zone 1–4 route (#186, v6): observe-only wrappers on `RequestFinishStageData`/`RequestSelectBlessReward`, one `Boss` event per V1 boss location with a monotonic kill `seq` and a per-run-object dedupe (the run seed is unavailable in some builds), `SceneStageBase` resolution with `RelatedSceneName`, and a logging-only `UpdateDungeonBossRecord` cross-check. C# pushes the frozen 3 shared + 8 zone-boss whitelists through `bosses.arm`; the C# watcher turns a repeat Advanced/Extreme kill of an already-collected zone boss into the sibling check (#146) and the Gearhulk into both zone-3 checks (#154). v4 (#152) forwards an Extreme boss defeat on the finish edge to `mind.creditExtremeBossKill`. v5 (#186) computes the zone 1–4 boss route after `BreedDungeonEnter`, commits it to the ledger and pins `randomStageIdx`; phase 5/6 shared bosses are excluded. v6 keeps the pin on the same individual-session gate as the compute path (a Co-op/Team model inherits the wrapped `randomStageIdx` and must stay vanilla) and mirrors vanilla's `mustStageList` pool order for the first Boss room of a phase. |
| `bbee_tactic_rarity.js` | Guaranteed tactic rarity (#163): postfix wrap of `ModelBreedDungeon.BuildDungeonBlessReward`, raising **every selectable** card below the floor (`min(4, copies + 1)`) while preserving the `quality - oldQuality` QualityPoint delta. Never touches ids, order, locks or `blessSelect`. It registers the `tactic_rarity` module. |
| `bbee_tactics.js` | Tactics threshold checks (#84): reads the save-global `blessSelect` count against the live `BlessConf.All.filter(!invalid)` set, wraps `ModelPlayer.UpdateBlessRecord` and the bulk `UnlockBless` path (adopt the resulting count only), and falls back to the 1 Hz `tactics.state` poll. C# pushes the frozen ten thresholds through `tactics.arm`. |
| `bbee_traps.js` | Trap effects (#79, v4): wraps `ModelBreedDungeon.UpdateBuffInfo` to expire and inject the pool-1 debuffs at the room-finish boundary, `BattleBreed.breedStageInit` to expire a legacy zone trap before the native `applySanBuffs` and to toast the applied/expired trap, and the run-end seams. A short receipt applies one debuff and a burst receipt applies 1-5 distinct debuffs with one five-room budget and one aggregated notice (#159); v4 expires a tier's rows as one aggregated notice too, so a burst shows one expiry toast instead of one per debuff. The run-finished gate uses `curPhaseInfo.finished` on the final phase (the client dungeon copy only carries `finished` after a restore). The ledger owns `pendingTraps`, `activeTraps` and the monotonic room counter; C# pushes them through `traps.arm` and the JS commits the post-mutation state through `TrapCommit`/`TrapState`. |
| `bbee_reborn.js` | Escape death (internal `Reborn`) grant (#162): prefix write of `EAttrType.ExtraRebornMax` on the run fesActor before `BattleBreed.breedSelfPlayerLoad` creates the player, plus the probe-proven `SetExtraRebornCount` postfix assertion on the live player. Both steps set the permanent count; a run reset or a finished/Co-op session is skipped. It registers the `reborn` module. |
| `bbee_filler.js` | Filler items (#80/#165, v5): EP and Repair Kit are permanent received counts granted once at the first room of every new individual Mind Training session (EP through the run's server model + client map/HUD; the kit raises the fesActor/player `ExtraHealthFlaskCount` up to the native flask maximum). A restored session is skipped, a mid-session receipt waits for the next session, and nothing is consumed. AP/Fragmented Mind remain one-shot lobby currencies. `runFinished` reads the server `ModelBreedDungeon.finished` (identity-guarded) and the final phase, because the client dungeon copy never gets `finished` on a live run. The ledger owns the permanent counts and the AP/Frag pending receipts; C# pushes them through `filler.arm`, the tick returns its consumed list from `filler.apply` and the lobby hooks report it with `FillerState`. |
| `bbee_deathlink.js` | DeathLink (#85, v2): wraps `BattleBreed.prototype.NotifyPlayerDie` for one outgoing local-death event per run (filtered to `dead == Battle.PlayerSelf`), and `deathlink.apply` gates a received link on an individual Breed run that is not finished (`runFinished`: the final phase, or the restore-only dungeon copy). A live fight uses `MannulBattleLose`; rest/shop/event rooms, reward selection and the boss show use `BattleBreedRun.Quit(LoseQuit)` after recycling `PDAssistant`. `suppress` is set before the kill, kept through the run end and cleared only when the next run starts. C# pushes the session generation through `deathlink.arm` and acks sent entries. |
| `bbee_clear.js` | Run clear checks and victory progress (#83, #149; v4): wraps `BattleBreedRun.Quit` for `WinQuit`/`Phase6FinalQuit` and emits one `Clear` event when the run is resolved (`dungeon.finished` or the final phase is finished). The 1 Hz `clear.state` poll adopts **any** resolved final phase; `adopted` means "poll-detected" and `restored` means "already resolved at the first observation", so a live poll finish still counts for `total_clears`. The completion carries the run's baked Entropy read from the server `ModelBreedDungeon.Instance.baseInfo.heat` (guarded by dungeon id/mode; the client `dungeon.baseInfo.heat` is only populated after a restore and is the fallback, with `heatSource=model|run`), the run id (`dungeon.baseInfo.seed`, usually empty in this build), the JS run-object `runSeq` and the `restored` flag. `LoseQuit`, `MenuQuit`, timeouts, the results screen and Co-op/Team never emit. C# owns the `bbee_<actorId>_clear` check, the per-seed cleared/qualified sets and the one-shot goal for the selected victory condition. |
| `bbee_adoption.js` | Read-only existing-save snapshot (#90): owned actors (`baseActorPack.dict`), raw mind level, owned pool crystals, the live valid tactics count, distinct `BossId`s resolved from `bossRecordMap`/`dungeonBossRecordMap` through `SceneStageBase.Get` (string keys, `RelatedSceneName`), and per-actor clear aggregates (corroboration only). It installs no wrapper and never mutates the save; C# owns the consent prompt, the ledger rebuild, the single save and the summary. |

`bbee_characters.js` is evaluated by `ApJsBridge` **after** `bbee_runtime.js`, in the same
wrapper and environment, so it reuses the runtime's module registry and the existing
`require`. A character-file failure is logged and leaves the core runtime healthy; the C#
`ApCharacterService` reports the missing firewall in F1 instead of silently leaking
characters.

`bbee_bootstrap.js` is evaluated after `bbee_colours.js` in the same wrapper. A
bootstrap-file failure leaves the runtime, the character firewall and the colour grant
healthy; the C# `ApBootstrapService` reports the missing tutorial/lobby bootstrap in F1.
The guide/quest plan is not hardcoded in JS: `bootstrap.arm` carries the C# 54-guide map
and the 35-quest write set, and an empty plan fails closed instead of writing the old
partial chain.

`bbee_colours.js` is evaluated after `bbee_characters.js` in the same wrapper, so its
`Login` postfix runs after the starting-character grant and the owned-actor check sees the
granted character. A colour-file failure is cosmetic only; `ApColoursWatcher` reports the
missing module in F1.

`bbee_difficulty.js` is evaluated after `bbee_bootstrap.js` in the same wrapper, so its
`GetStatusFromServer` postfix runs after the bootstrap postfix. It unlocks the three
modes in the model and the DB mirror, and for a `progressive_entropy` seed it also
applies and guards the progressive Entropy preset (#108); a `normal` seed keeps the 2.0.0
behaviour. A difficulty-file failure leaves the runtime, the character firewall and the
bootstrap healthy; the C# `ApDifficultyService` reports the missing mode availability in
F1.

`bbee_mind.js` is evaluated after `bbee_difficulty.js` in the same wrapper. It installs
the effective-mind and crystal usability patches; C# arms it with the ledger-owned copies
and crystal set. A mind-file failure leaves the rest of the mod healthy and
`ApMindWatcher` reports the missing gates in F1.

`bbee_potential.js` is evaluated after `bbee_mind.js` in the same wrapper. It installs
the Breed offer-pool filter; C# arms it with the ledger-owned potential-line set. A
potential-file failure leaves the rest of the mod healthy and `ApPotentialWatcher`
reports the missing gate in F1. Its `history` method is read-only: the progress screen
(#131) calls it at 1 Hz only while open, and it never writes the save or sends a packet.

`bbee_zones.js` is evaluated after `bbee_potential.js` in the same wrapper. It installs
the zone completion observers and the shared zone-access gate; C# arms it with the
ledger-owned zone set. A zones-file failure leaves the rest of the mod healthy and
`ApZonesWatcher` reports the missing checks/gate in F1.

`bbee_bosses.js` is evaluated after `bbee_zones.js` in the same wrapper, so its
`RequestFinishStageData`/`RequestSelectBlessReward` observers wrap the zone observer and
the zone/run check is queued first. It installs the boss-room observers and the optional
logging-only `UpdateDungeonBossRecord` cross-check; C# arms it with the frozen 3 shared and
8 zone-boss whitelists. On an Extreme boss defeat it calls the already-installed `mind`
module (`creditExtremeBossKill`) only from the finish edge, never the 1 Hz poll. A
bosses-file failure leaves the rest of the mod healthy and `ApBossesWatcher` reports the
missing checks in F1.

`bbee_tactics.js` is evaluated after `bbee_bosses.js` in the same wrapper. It installs the
save-global tactics count read and the optional `UpdateBlessRecord`/`UnlockBless` wrappers;
C# arms it with the frozen ten thresholds. The 1 Hz `tactics.state` poll is always the
fallback, so a missing wrapper does not block adoption. A tactics-file failure leaves the
rest of the mod healthy and `ApTacticsWatcher` reports the missing checks in F1.

`bbee_tactic_rarity.js` is evaluated after `bbee_tactics.js` in the same wrapper. It
patches the local server model's final offer assignment; `ApTacticRarityWatcher` reports
a missing module in F1.

`bbee_traps.js` is evaluated after `bbee_tactic_rarity.js` in the same wrapper. It installs the
trap room-finish/stage-init/run-end seams; C# arms it with the catalog and the
ledger-owned pending/active traps. The module calls the optional synchronous
`TrapPolicy`/`TrapCommit` bridge when the injected type is visible and keeps a local
decision mirror plus the `TrapState` event fallback when it is not. A traps-file failure
leaves the rest of the mod healthy and `ApTrapsWatcher` reports the missing module in F1.

`bbee_filler.js` is evaluated after `bbee_traps.js` in the same wrapper. It installs the
run-start identity hooks, the `breedSelfPlayerLoad` prefix (EP + Repair Kit session
grant) and the `breedStageInit` postfix retry, and is armed with the ledger-owned
permanent counts, the per-item amounts and the AP/Fragmented Mind pending receipts. The
optional synchronous `FillerPolicy` bridge is only an optimisation: a local mirror
implements the same `runStart`/`meta` table. The lobby tick commits through the
`filler.apply` return value and the room hooks through the `FillerState` event. A
filler-file failure leaves the rest of the mod healthy and `ApFillerWatcher` reports the
missing module in F1.

`bbee_deathlink.js` is evaluated after `bbee_filler.js` in the same wrapper. It installs
the `BattleBreed.NotifyPlayerDie` wrapper (send) and the `deathlink.apply` gate (receive).
C# arms it with the current AP generation, which clears the local outbox on a reconnect
so a death from a previous session is never queued. The JS module owns the battle-state
matrix (fight vs non-fight) and the suppress marker; C# owns the AP send and the
`slot_data.death_link` gate. A deathlink-file failure leaves the rest of the mod healthy
and `ApDeathLinkWatcher` reports the missing module in F1.

`bbee_clear.js` is evaluated after `bbee_deathlink.js` in the same wrapper. It installs
the `BattleBreedRun.Quit` observer and the 1 Hz adoption poll. C# owns the clear location,
the save-ledger cleared set and the one-shot goal; the JS never sends an AP packet. A
clear-file failure leaves the rest of the mod healthy and `ApClearWatcher` reports the
missing observer in F1.

`bbee_adoption.js` is evaluated after `bbee_clear.js` in the same wrapper. It is a
read-only module (`read`/`state`): it installs no patch, never writes the save and never
sends a packet. `ApAdoptionService` uses it for the existing-save consent flow; a
missing script blocks adoption (the ledger is never replayed instead).

The character module API is `arm`, `state`, `ensureStarting`, `grantActor`, `isOwned` and
the diagnostics-only `removeActor` (used by `Characters/ApCharacterRepairProbe.cs`). The
colours module API is `arm`, `ensure` and `state`. The
bootstrap module API is `arm`, `ensure` and `state`. The difficulty module API is `arm`,
`ensure` and `state`. The mind module API is `arm`, `apply`, `state` and the
diagnostics-only `debugGrantCurrency`. The potential module API is `arm`, `apply`,
`history` and `state`. The zones module API is `arm`, `apply` and `state`. The bosses module API is
`arm`, `apply` and `state`. The tactics module API is `arm`, `apply` and `state`. The traps
module API is `arm`, `apply` and `state`. The tactic-rarity module API is `arm`, `apply`
and `state`. The reborn module API is `arm`, `apply` and `state`. The filler module API is
`arm`, `apply` and `state`. The deathlink module API is `arm`, `apply`, `ack` and `state`. The clear module
API is `arm`, `apply` and `state`. The adoption module API is `read` and `state`.

`bbee_runtime.js` is wrapped by `ApJsBridge` as
`(function (require) { try { … } catch (e) { … } })(require)` and returns its health
JSON. It is installed once per Puerts environment after `GameGlobal.IsReady`. It is
idempotent: a second install (plugin reload or scene change) reuses
`globalThis.__bbee_ap` and never wraps `LoadData`/`UnloadData` twice.

Feature files (#72+) must not patch `LoadData` again; instead they call:

```js
bbee.ap.register("zones", function (ap) {
    return {
        // C# can call module methods through:
        // { "method": "module.invoke", "args": { "name": "zones", "method": "..." } }
    };
});
```

Never keep a C# object reference in JS across scenes; re-resolve through `require`.

## Item ledger (#74)

`bbee_runtime.js` owns the only calls that touch
`ModelClientCustomData.customData["bbee_ap"]`:

- `items.ledger.read` returns `{found, ledger}` from `ServerModel.LoadCustomData`;
- `items.commit` writes the ledger with `ServerModel.SaveCustomData`, refreshes
  `DB.ClientCustomData.Value` from `ModelClientCustomData.Instance.Copy()`, runs the
  registered refresh hooks once, then calls `TsDataSaveManager.Instance.ManualSave()`.
  It refuses while `_isSaving` is true so C# can retry on the next tick.

C# (`Items/ApItemApplier.cs`) owns the ordered stream, cursor, prefix hash and item
handlers. Feature handlers register a post-batch mirror refresh with
`bbee.ap.registerItemRefresh(fn)`; #75/#80 use that for `RC.UpdateChanges`.

## Testing (#149 follow-up)

Three layers protect these scripts:

- `dotnet test` — `JsHardeningTests` scans every file for the contracts a string can prove:
  the module id matches the file name, `@version` matches the reported version, every
  script is installed by `ApJsBridge`, every `tryRequire` target is in the verified fixture,
  every C#-parsed field is published by its module, and the dangerous client-copy reads
  (`dungeon.finished`, `baseInfo.heat`, `baseInfo.seed`, `run.phaseFinished`) stay inside a
  classified registry with their fallback.
- `node tools/js-tests/run.js` — loads the real `bbee_runtime.js` plus every feature module
  in a sandbox with no game modules (breadth), arms/disarms every module, and pins the
  live/restore data-source paths (clear heat, finished detection, deathlink gate, filler
  boundary) plus the tactics/clear/deathlink/characters seams. 109 tests.
- `node --check js/*.js` — syntax only.

The data-source audit and the verified fill paths are documented in
[`docs/discovery/42-javascript-data-sources.md`](../docs/discovery/42-javascript-data-sources.md).
