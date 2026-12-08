# Discovery 24a — Additional location candidates

> Companion to [discovery 24](24-archipelago-locations.md). **Tactics collected was adopted
> into V1 on 2026-11-23 and replaced on 2026-11-25**: 10 shared threshold checks, one every 15
> tactics up to 150, 298 valid tactics in the dump (297 live), V1 now **162 locations**. The other
> candidates in this document remain future/optional.
>
> Goal: identify other stable, persisted game milestones that could become Archipelago
> locations later, with the exact signal and the reason to include or reject each one.
>
> Status: **analysis done; tactics adopted** — most candidates are read from the save models
> already documented in discoveries 07/08/09/11/19/24. Exact collection sizes (tactic count,
> combo count, music count, …) are data-driven and must be dumped from the game tables before
> freezing a table. The tactics table was dumped: **335 rows, 298 valid** (198 single-series +
> 100 dual-series; 37 invalid).

## 0. How to judge a candidate

A good additional location is:

1. **Stable and persisted** — a real save field, not a one-frame UI value.
2. **Event-driven or monotonic** — one clear edge, ideally a counter that only goes up.
3. **Not already covered** — do not duplicate a zone, boss, clear or mind-level check.
4. **Not purely skill-based** — “max combo 999” and “no-damage clear” are poor AP logic; they
   are optional challenge checks at best.
5. **Data-driven** — the complete list/count must come from a game table, so it can be versioned
   and generated, not hand-maintained.
6. **Idempotent** — threshold/adoption rules can be expressed with the standard AP state and a
   session set (discovery 24 §8).

## 1. Summary

| Candidate | Game source | Scope | Size | Recommendation |
|---|---|---|---:|---|
| **Tactics collected** (distinct blesses/strategies) | `dungeonInfo.record.blessSelect` | save/global | 298 valid (`BlessConf` 335 rows / 37 invalid) | **Adopted into V1** — 10 checks (every 15 up to 150), see discovery 24 §15 |
| **Tactic series completed** | `seriesBlessCount` + `blessSelect` per series | save/global | one per `EBlessSeriesType` | **Strong**; small, readable set |
| Hidden potential combos | `dungeonInfo.record.potentialCombo`, `allHiddenActor` | save + per character | `PotentialComboConf` rows | **Strong but obscure**; future |
| Potential collection per character | `potentialSelectList[actorId].list` | per character | 171 normal lines / character | **Optional capstone**; overlaps potential items |
| Bestiary / distinct bosses | `bossRecordMap`, `dungeonBossRecordMap`, `killedBosses` | save/global | all `BossId` families | Future; includes non-V1 bosses |
| Areas/themes visited | `modePhaseThemeRecord` | save/global | `SceneThemeConfig` themes | Low; persistence needs a re-check |
| Challenge records | `actorRecordMap` (`maxCombo`, `maxScore`, `minUseTime`), `BossRecord` | per character | threshold-based | Optional challenge mode only |
| Future modes | Boss Rush, Battle Challenge, Explore, Dead Cell, ICEY, PvP/team | mode-specific | large | Future; separate mode gates |
| Cosmetics | music, avatars, skins, decorations | save/global | table-driven | Low; mostly side effects |
| Achievements / tasks / story | `TaskConf`, `ModelTask`, `QuestConf`, `PlotDialogueConf` | save/global | hundreds | Not as individual locations; use their counters as thresholds |
| Mind crystals | `consciousCrystalPack.dict` | save/global | PC pool `N` | Already documented as a future mode in discovery 24 §14.3 |

## 2. Tactics collected — adopted into V1

This was the best additional location family and is now part of V1. The game already has a
first-class collection UI and persisted data: **298 valid tactics in the dump (297 live)**, 10
shared threshold checks, one every 15 tactics up to 150 (`15`, `30`, `45`, `60`, `75`, `90`,
`105`, `120`, `135`, `150`). The V1 details, trigger and pitfalls are in discovery 24 §15; this
section records the candidate analysis and the dump.

### 2.1 What the game stores

* `dungeonInfo.record.blessSelect` — a map `blessId → highest quality`. A key with a value
  `> 0` means the tactic has been collected; `0`/absent means it has not. This is the collection.
* `dungeonInfo.record.seriesBlessCount` — a map `seriesId → count` for single-series tactics.
  Dual-series tactics increment `dungeonInfo.record.multiBlessCount` instead.
* `BlessConf` — the tactic table; `BlessConf.All.filter(e => !e.invalid)` is the full valid set.
* `BlessQualityConf` — quality/trigger data; not needed for the count.
* The `BlessCollection` window (`window/blesscollection.js`) exposes exactly:
  * `CurCount = Object.keys(blessSelect).length` (the UI’s `TotalProgress`);
  * `BlessTasks = TaskConf.All.filter(type == SelectMdiffrentBless)` sorted by `maxProgress`;
  * per-series tabs and the collected/not-collected list.

### 2.2 The signal

| Field | Value |
|---|---|
| Count | `validBlessIds.filter(id => blessSelect[id] > 0).length` (the UI uses the raw key count; invalid rows and 0-valued legacy keys must not count) |
| Event | `ModelPlayer.UpdateBlessRecord(blesses, actorId)` (called by `selectBless`, and at `BreedDungeonBalance`); or a 1 Hz poll of `DB.Player.BreedDungeon.Value.record.blessSelect` |
| Scope | **save/global**, not per character (`blessSelect` has no actor key) |
| Persistence | the game save; AP state per seed+slot for the checks |
| Dedupe | threshold `n`; the count only increases when a **new** tactic id is recorded |
| Adoption | on login, send every threshold `<= current count` once |
| Total | `BlessConf.All.filter(e => !e.invalid).length` (data-driven) |

The normal path is `UpdateBlessRecord`: for each selected tactic whose id is absent
(`blessSelect[id] == 0`), it inserts the id and increments the matching counter
(`seriesBlessCount` for single-series, `multiBlessCount` for dual-series). A repeat selection
does nothing. That makes the count a clean monotonic metric.

### 2.3 Thresholds

**Adopted:** `15, 30, 45, 60, 75, 90, 105, 120, 135, 150` (10 checks, one every 15 tactics up
to 150; no `all` check). The current `TaskConf` dump did not expose rows of type
`SelectMdiffrentBless` (99), so the set is project-chosen, not copied from the game's task table.
If a later dump finds those tasks, compare their `maxProgress` values and version the table if
they should replace the fixed set.

The table must be frozen and published in `slot_data`. Fixed integer thresholds survive a game
update that adds/invalidates tactics.

Run-time note (2026-11-25): the installed build's `BlessConf.All.filter(!invalid)` returned
**297** valid rows, one fewer than the offline extraction (298). The ladder is fixed and capped
at 150, so the difference does not change any key; implementation must count the live valid set.
Details and the adoption-preview POC: discovery 24 §15.7.

### 2.4 Location keys

```
bbee_tactics_15
bbee_tactics_30
bbee_tactics_45
bbee_tactics_60
bbee_tactics_75
bbee_tactics_90
bbee_tactics_105
bbee_tactics_120
bbee_tactics_135
bbee_tactics_150     # final check; no `all` key
```

Display name: `Tactics Collected — <n>`.

Do not use the game’s task ids for the key: the task table can change; the integer threshold is
stable.

### 2.5 Why it is a good location

* It is **already collected and persisted** by the game; no extra mod state.
* It is **global** (one set of checks, not 17 × N), so the location count stays manageable.
* It rewards normal play across many runs and characters without requiring a specific character
  or route.
* The game itself shows the progress, so the player can see why a check fired.
* It is **not** covered by zones, bosses, clears or mind levels.

### 2.6 Pitfalls

* **`UnlockBless()`**: the server has `UnlockBless()` that fills every missing `blessSelect` key
  with a random 3/4 value. This is a bulk unlock path (GM/story/console); if it is reachable, it
  would complete the collection instantly. Verify the call sites; if it is a legitimate path,
  either exclude it from the count or treat it as adoption, not as N new tactic events.
* **Dual-series tactics**: `UpdateBlessRecord` only increments `seriesBlessCount` for
  single-series tactics; dual-series tactics increment `multiBlessCount` and do not belong to a
  single series tab. A per-series location must define how dual tactics count; the total count
  is unaffected.
* **Invalid/legacy rows**: filter `BlessConf.invalid`; do not count rows the collection UI hides.
* **Save isolation**: use the per-AP-slot save from discovery 06; a shared save would adopt a
  large collection into every slot.

## 3. Tactic series completed

`BlessCollection` has one tab per `EBlessSeriesType`, and `seriesBlessCount` persists the count
per single-series tactic. A location per series is a small, readable completion set:

```
bbee_tactics_series_<seriesId>     # when every valid tactic in that series is collected
```

or N-per-series thresholds if the series are large. The series list and counts are
`BlessSeriesType` + `XlsxUtils.BlessesBySeries`; do not hardcode the count. Dual tactics need
an explicit policy (same as §2.6). This is a good complement to the total count: the player
completes a series, not just a number.

## 4. Hidden potential combos

`dungeonInfo.record.potentialCombo` is a list of completed hidden combos; `allHiddenActor` is the
list of characters for which all hidden combos are found. The game’s `PotentialComboConf` rows
are per actor, and `PotentialUtil.GetPotentialComboActions(actorId)` enumerates the expected
combos. This is a **collection system not covered by potential-line items**.

| Field | Value |
|---|---|
| Signal | a combo id is appended to `potentialCombo`; `allHiddenActor` gains the actor when every expected combo is present |
| Scope | save/global list + per-actor completion |
| Hook | `ModelPlayer.UpdatePotentialRecord` / the `OpenPotentialCombos` UI path; or poll `potentialCombo`/`allHiddenActor` |
| Keys | `bbee_potential_combo_<comboId>` (per combo) or `bbee_potential_combos_<actorId>` (per actor completion) |
| Count | `PotentialComboConf` rows / `GetPotentialComboActions` (data-driven) |
| Recommendation | strong future “collection sanity” addition; obscure but deterministic |

The per-actor capstone (`allHiddenActor`) is only 17 checks and is easy to explain. The per-combo
version is larger and may be too granular; choose one model.

## 5. Potential collection per character

`dungeonInfo.record.potentialSelectList[actorId].list` is the “ever obtained” history for that
character; `GetPotentialRecordCount` counts it, and the character-detail potential page shows
it. A “collect N distinct potentials with character X” location is feasible.

The problem is **overlap**: potential lines are already items in V1. A collection threshold
adds a second check for the same content and could make the player re-select lines they already
own. It is better as a **capstone** (“collect all normal lines with character X”) than as many
thresholds. If the world wants one check per character, use the per-actor “all lines” state,
not per-line counts. Mark as optional.

## 6. Bestiary / distinct bosses

`dungeonInfo.record.bossRecordMap[stageIdx]` and `dungeonBossRecordMap[dungeonId].map[stageIdx]`
persist boss kills; `killedBosses` is a global theme list. Resolve `stageIdx` through
`SceneStageBase` (follow `RelatedSceneName`) to the stable `BossId`; the bestiary family is
`floor(BossId / 100)` and the display order is `Serial`.

A “bestiary” location family could be:

* one per boss family (`bbee_bestiary_<familyId>`), or
* one per named V1 boss (already covered), or
* one “all Breed bosses” capstone.

The catch: `bossRecordMap` excludes Expert dungeons (the code only pushes `bossRecordMap` when
`mode != Expert`); for Expert use `dungeonBossRecordMap`. The bestiary also includes non-Breed
and non-V1 bosses; a Breed-only filter needs the `dungeonId`/`stageIdx` sets. This is a good
future completionist family, not V1.

## 7. Areas / themes visited

`dungeonInfo.record.modePhaseThemeRecord` is a `mode_phase → themes` history. A “visit each area”
location family would use `SceneThemeConfig.themeId` / `elemSuffix` and the phase table. It is
attractive because the areas are recognizable (Night City, Research Base, Ruins, Sakura City,
Space Alpha, Void Domain), but:

* discovery 07 observed `modePhaseThemeRecord` still empty at depth 2; it is written later or by
  a different path, so the persistence timing needs a re-check;
* the theme is already metadata on the zone location, and the phase-3 branches are the same
  depth, so “visit area” would mostly duplicate zone progress;
* the full theme set includes other dungeons/platforms.

Recommendation: **low priority**; re-verify the record first. If added, one location per theme
family (not per phase branch), global, with adoption from the record.

## 8. Challenge / record milestones

`actorRecordMap[actorId]` stores `tryTimes`, `finishTimes`, `finishIds[]`, `maxCombo`,
`maxContinousKill`, `maxScore`, `minUseTime`; `BossRecord` stores `killTimes`,
`perfectKillTimes`, `minFinishTime`. A location for a threshold (e.g. “max combo 200”, “clear
under 10 minutes”, “perfect-kill a boss”) is technically detectable, but it is **skill-based**,
not a progression gate. It also encourages degenerate play and is hard to validate in AP logic.

Recommendation: **optional challenge mode only**, never V1 logic. Prefer the game’s own
`BattleChallenge` mode if challenge checks are wanted.

## 9. Future modes

The following have their own models/counters but are outside the V1 individual-Breed gate:

| Mode | Signal / model | Possible locations |
|---|---|---|
| Boss Rush | `ModelBattleBossRush.GetBossRushMaxProgress()` / `GetCurrentStatus()` | clear Boss Rush with a character; reach stage N |
| Battle Challenge | `ModelBattleChallenge.GetMaxFinishChallengeId()`, `FinishP0IdBattleChallengeMtimes` | clear challenge id N; no-damage challenge |
| Explore | `ModelExploreDungeon` | explore clear / depth |
| Dead Cell | `BattleDeadCell` / Dead Cell model | clear Dead Cell |
| ICEY | `BattleIcey` / `BattleIceyUtil` | ICEY-specific milestones |
| PvP / team | `BattleRandomStagePvp`, `BattleTeamBreed`, `BattleCoopBreed`, `BattleTeamBossRush`, `BattleCoopBossRush` | PvP/team wins, team boss rush |

These need a separate discovery and a mode-gate design; do not mix them into the Breed location
table.

## 10. Cosmetics

* Music: `musicPack.musics` / `musicTrackPack.musicTracks`, `GetMusicCount`,
  `GetMusicTrackCount`, `CheckMusicPlayerStatus`. Tracks unlock from actor ownership (5/8),
  DLC/content tags, and quests; mostly a side effect of other progression.
* Avatars/skins: `avatarPack.avatars`, `skinPack.skins`, `GetOwnAvatarCount`,
  `ChangeAvatar`/`ChangeSkin`; cosmetic, gacha/DLC-driven. Character **colours** are the
  140 `SkinUnlockConf` rows with `type = 250` and `skinType = 1`; 83 are non-DLC and 65 are
  safely grantable. They are a separate feature from the 408 avatar-cosmetic rows and are
  documented in [Discovery 47](47-non-dlc-colours.md).
* Decorations: `decorationPack`.

A “collect N music tracks” location is feasible but low value: it fires from character/quest
progression, not from a distinct gameplay action. Avatars/skins are worse (DLC/gacha). Keep
these out of V1; at most a single “music collection” capstone in a future cosmetic mode.

## 11. Achievements, tasks and story

`TaskConf` has hundreds of rows (`Achievement`, `Task`, `Quest` scopes); `ModelTask` and
`QuestConf`/`PlotDialogueConf` track them. Individual achievement/task/story locations would:

* duplicate the game’s own checklist and the locations above;
* be huge and unstable across updates;
* include PvP/team/story/platform-specific rows out of V1 scope.

Recommendation: **do not add individual achievement/task locations**. Use the game’s task
counters as thresholds where they match a real collection (e.g. `SelectMdiffrentBless` for
tactics, `OwnMconsciousCrystal` for crystals), and optionally add one “all achievements”
capstone in a future meta-mode.

## 12. Recommended roadmap

1. **V1:** tactics collected — 10 checks, one every 15 tactics up to 150 (current valid set
   298, discovery 24 §15).
2. **Near-term “collection sanity” mode** (not V1):
   * tactic series completion;
   * hidden potential combos per character (choose per-actor capstone vs per-combo).
   ~20–30 checks, all global/per-actor but not per-run.
3. **Future completionist families**:
   * bestiary / boss families;
   * areas/themes once `modePhaseThemeRecord` is verified;
   * challenge records (optional, skill-based).
4. **Future modes**:
   * Boss Rush, Battle Challenge, Explore, Dead Cell, ICEY, PvP/team — separate discoveries and
     mode gates.
5. **Not recommended**:
   * individual achievements/tasks/story;
   * cosmetic gacha;
   * skill-only records as V1 logic.

The V1 table stays at **162** (152 + 10 tactics). Any addition must be a new versioned
`locations.json` and a new `slot_data` map; never renumber the existing keys.

## 13. Open data / validation

The exact sizes and names are not frozen here. Before implementing any candidate, dump the
relevant tables and the save fields:

| Candidate | Tables / fields to dump |
|---|---|
| Tactics | **done:** `BlessConf` 335 rows / 298 valid (37 invalid; 198 single + 100 dual); `TaskConf` did not expose type `SelectMdiffrentBless` (99) in the current dump; `blessSelect`, `seriesBlessCount` |
| Tactic series | `XlsxUtils.BlessesBySeries`, `BlessSeriesType`, `seriesBlessCount` |
| Hidden combos | `PotentialComboConf`, `PotentialUtil.GetPotentialComboActions`, `potentialCombo`, `allHiddenActor` |
| Potential collection | `BaseActorPotentialConf`, `potentialSelectList`, `GetPotentialRecordCount` |
| Bestiary | `SceneStageBase` (`BossId`, `RelatedSceneName`, `Serial`), `bossRecordMap`, `dungeonBossRecordMap`, `killedBosses` |
| Areas | `SceneThemeConfig`, `BreedDungeonPhaseConf`, `modePhaseThemeRecord` |
| Challenge | `actorRecordMap`, `BossRecord`, `BattleChallenge`/`BossRush` models |
| Cosmetics | `MusicConf`, `SkinUnlockConf`, `AvatarConfig`, `musicPack`, `skinPack`, `avatarPack` |

## 14. Acceptance tests (tactics now V1; other collections future)

The tactics tests (1–4) are V1 acceptance tests in discovery 24 §12.4 (18–21). The rest are for
future collection modes.

1. A new tactic increases the count by 1; a duplicate tactic does not.
2. Reaching a threshold sends exactly one check; a later duplicate/replay does not.
3. Adoption on a save with N tactics sends all thresholds `<= N` once.
4. A tactic unlocked by a bulk `UnlockBless` path is either excluded or adopted once, not fired
   as N separate events.
5. Tactic series completion fires once per series; dual-series policy is explicit.
6. Hidden combo completion fires once per combo/actor; adoption handles a save that already has
   it.
7. The bestiary location (if added) resolves `stageIdx → BossId → family` and filters to the
   intended Breed/dungeon set.
8. Save isolation: a shared save across AP slots does not adopt the collection into the wrong
   slot.

## 15. Evidence index

| Symbol / file | Why |
|---|---|
| `window/blesscollection.js` (`CurCount`, `BlessTasks`, `validBlesses`, `RefreshProgress`) | exact tactics collection UI and count |
| Local `BlessConf` table dump (not committed) | 335 rows, 298 valid (37 invalid), 198 single-series + 100 dual-series; series 1–8 distribution |
| `TaskConf` table dump (not committed) | 354 rows; current dump did not expose `SelectMdiffrentBless` (type 99) |
| `ModelPlayer.UpdateBlessRecord`, `GetSelectedBless`, `UnlockBless`, `CheckBlessSeriesAch` | persistence and update paths |
| `STBreedDungeonRecord.blessSelect`, `seriesBlessCount`, `potentialSelectList`, `potentialCombo`, `bossRecordMap`, `dungeonBossRecordMap` | save fields |
| `TaskConf` type `SelectMdiffrentBless` | game’s own tactic thresholds |
| `PotentialComboConf`, `PotentialUtil.GetPotentialComboActions`, `allHiddenActor` | hidden combo collection |
| `PageActorPotential` / `CurrentActorDetailUtil` | potential collection UI |
| `pagebossbase.js`, `monsterprofile.js`, `SceneStageBase` | bestiary grouping and boss identity |
| `MusicConf`, `MusicPlayerUtil`, `ModelPlayer.GetMusicCount` | music collection |
| `SkinUnlockConf`, `AvatarConfig`, `ModelPlayer.GetOwnAvatarCount` | cosmetic collections |
| `docs/discovery/24-archipelago-locations.md` | V1 location model, AP state, adoption rules |
| `docs/discovery/07-zone-completion.md` | `modePhaseThemeRecord` timing caveat |
| `docs/discovery/11-potential-selection.md` | potential line model and offer path |
| `docs/discovery/19-unlock-game-features.md` | login re-derivation and task/achievement behavior |
