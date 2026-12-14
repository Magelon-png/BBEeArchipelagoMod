# Discovery 24 — The V1 Archipelago location list

> Issue: [Magelon-png/BBEeArchipelagoMod#24](https://github.com/Magelon-png/BBEeArchipelagoMod/issues/24)
>
> Goal: produce the definitive V1 location list and the exact in-game signal that checks each
> one, with the persistence and dedupe rules that make every location fire exactly once and
> only on the real event.
>
> Status: **done** — static analysis plus the local runtime table dump. The detection hooks are
> runtime-verified in discoveries 07 (zones), 08 (bosses: Susanoo live; Take-Mikazuchi/Izanami
> from the table dump) and 09 (clear); this document fixes the location set they feed. The
> **shared-boss** model was adopted on 2026-11-23: zones and clears are per character, the three
> bosses are shared, and the first-run newbie clear and the two special actors are included. V1
> has **360 game locations**: 122 character/boss/clear checks, **136 per-character zone-boss**
> checks (17 × 8: two possible bosses in each of zones 1–4), **50** shared **mind-level** checks,
> 10 shared **tactics-collected** checks (one every 15 tactics up to 150) and **42 mind-crystal
> unlock** checks. There is **no bootstrap location**: the first character comes from
> `slot_data.starting_character`, not from a check, so the seed total is **360**. The 2026-11-25
> review raised the mind cap from 30 to 50, brought mind crystals (items and locations) into V1
> and replaced the documented tactic-type idea with per-character zone-boss kills.

## 0. Answers at a glance

| Issue question | Answer |
|---|---|
| What is the canonical zone list per character — same six or character-specific routes? | **The same six depth levels for every character.** A zone is a run phase (`phaseIndex` 1..6). The phase table is keyed by `(breedDungeonId, phaseIndex)` and has no actor column; the character is only `dungeon.baseInfo.actorId`. There are no character-specific routes. |
| Where does the game define zone ids? | `BreedDungeonPhaseConf` (keyed by dungeon + phase, with `themes[]`), `BreedDungeonConf.maxPhase` (4 Normal, 5 Master, 6 Expert), and the live `STBreedDungeonPhase.phaseIndex` / `STBreedDungeon.baseInfo.currentPhase`. `theme` is the area variant and is **not** a location. |
| Are zone completions per character, per run, or global? How is "character X cleared zone N" persisted? | Completion is **live and per run/phase**: `curPhaseInfo.finished`. The save has **no per-zone record** (`STBreedDungeonRecord` only has per-dungeon/per-actor aggregates), so the AP layer must track `(actorId, phaseIndex)` itself. |
| Are the three zone-5/6 bosses per character or shared? | The **content is shared**: the same three `BossId`s appear for every character, in the same phase/dungeon configuration, and the game records boss kills **globally** (`bossRecordMap`, `dungeonBossRecordMap`, `killedBosses`, `ETaskScope.All`). V1 uses **3 shared boss locations** for zones 5/6 (owner decision, 2026-11-23). The zone 1–4 bosses are a separate **per-character** family (§16). |
| Can a boss be fought outside its zone? Should repeat kills count? | In **individual Breed** a boss room is part of a phase plan; a V1 boss only appears in the phase that declares it. The same boss can be killed again in later runs, but a location is sent **once** per AP seed+slot. Boss Rush, Challenge, story bosses, PvP and team/co-op modes are excluded by the `BattleBreedRun`/`BattleBreed` gate. |
| What exactly counts as a clear, and is it per character? | A **winning quit** (`WinQuit=1` or `Phase6FinalQuit=3`) **and** a finished final phase (`dungeon.finished` or `currentPhase >= maxPhase && curPhaseInfo.finished`). It is per character and deduped; death, manual quit, timeout, a crash and the result screen are not clears. |
| Stable ids/names and game updates | Canonical keys use stable game data: `bbee_<actorId>_zone_<n>` (1..6), `bbee_<actorId>_zoneboss_<BossId>` (zones 1–4), `bbee_boss_<BossId>` (shared zone 5/6), `bbee_<actorId>_clear`, `bbee_mind_level_<n>`, `bbee_mind_crystal_<crystalId>`. Every location also has a **numeric AP id** (`locationId`, range `6300000–6400000`; catalog `docs/data/24-location_catalog.csv`). The **world owns the ids** and publishes `slot_data.location_ids`; the plugin never guesses numbers. Never use localized names, themes or `stageIdx` in the key. Append new keys/ids, never renumber. |
| Idempotency: where is "already checked" stored? | On the **AP server**, per seed+slot (`session.Locations.AllLocationsChecked`), plus a per-session `HashSet` in the mod for wrapper+poll double-fire. There is **no in-save location ledger**; the game save is only corroboration/adoption, never the authority. |
| Early vs late locations; accessibility model | Zones 1–4 are available on Normal; zone 5 needs Master (or Expert); zone 6 needs Expert. Susanoo is a Master phase-5 final boss (and has an Expert phase-6 configuration); Take-Mikazuchi and Izanami are Expert phase-6 rooms. The world must not assume every character can reach Expert unless #20 (forced maximum difficulty) is implemented; otherwise Expert is gated by heat progression. |
| What is deliberately excluded? | Themes, difficulties and dungeon templates as separate locations; **other** ordinary phase bosses (Reki, Nine the Phantom, Floating Mind, Nan-01 and the zone-5 bonus pool); boss families; perfect/timeout finishes; repeat kills; Boss Rush/Challenge/story/PvP/team/co-op/Explore/Dead Cell/ICEY modes; achievements/tasks; potential lines, character unlocks, currency and traps (those are items/effects); tactic-type checks (documented future, §17); victory (a goal, not a location). |
| Are mind upgrades locations and items? | **Yes, both.** The save-level mind/“Conscious” level is **91 rows in the live `ConsciousLevelConf`**; V1 contributes **50 shared raw-level locations** (`bbee_mind_level_<n>`, n=1..50, raw clamped at 50) and uses the **effective cap** `min(raw, 5 × copies, 50)` for game attrs/slots/effects. The item side is one **Progressive Mind Upgrade** item with **10 copies**, each copy unlocking 5 effective levels (10 × 5 = 50). The raw game level may rise above 50 (table has 91 rows); the **raw** level fires the 50 checks and the **effective** level is what the game applies (§14). |
| What are the mind crystal locations? | **V1, 42 shared locations.** One location per PC-pool crystal unlock (`bbee_mind_crystal_<crystalId>`) plus one item per crystal (`bbee_item_mind_crystal_<crystalId>`) to gate usability. The PC pool is 42 crystals; a first acquisition fires the location once, and a crystal level-up (1→2→3) does not. See §14.3. |

> **2026-11-29 annotation (#115/#116/#117).** The catalog is now **356 locations at N=17**:
> **49** mind-level checks (`2..50`; level 1 is the save's start value), **39** crystal checks
> (crystals 24/33/45 are quest-granted at login), and the per-actor/zone/shared/tactics rows
> unchanged. Crystal locations also carry the per-crystal zone gates from #117 (the in-game
> unlock zone plus the owner's Zone 3 Access gate); the mode is recorded for V1.1 only. The
> 42 crystal **items** and the 10 mind copies are unchanged.
| Are zone 1–4 bosses locations? | **Yes, 136 V1 locations: 17 characters × 8 bosses.** Each of zones 1–4 has a 50/50 pair: Watcher/Sweeper, Sand Serpent/Tree of Origin, Defiling Eye/Arakune, Nan-Fire Bite/Oread. A location fires when that character's run finishes the boss room with the matching `BossId`. The game's boss records are global, so these are **per-character live-edge** checks, not save-adoptable. See §16. |
| Are tactic-type checks V1? | **No** (2026-11-25 review). The “use 5 different tactics of the same type” family (119 potential checks) was removed from V1 and is documented as a future candidate in §17. |
| Are tactics collected locations? | **Yes, in V1.** The save-level tactics/bless collection (`dungeonInfo.record.blessSelect`) has **298 valid tactics in the current dump** (335 rows, 37 `invalid`; 198 single-series + 100 dual-series) and **297 in the live 2026-11-25 build** (§15.7). V1 adds **10 shared threshold checks, one every 15 tactics up to 150**: `15`, `30`, `45`, `60`, `75`, `90`, `105`, `120`, `135`, `150` (`bbee_tactics_<n>`). The per-character **zone-boss** family is separate (§16); the 119 tactic-type checks are documented but not V1 (§17). The threshold count is save-global, not per character; adoption sends every threshold `<= current count` once. There is no `all` threshold. |

## 1. The location model

Four concepts exist in the game and only three of them are locations:

| Concept | Game state | Granularity | V1 location? |
|---|---|---|---|
| **Zone** | `STBreedDungeonPhase.finished` / `curPhaseInfo.finished`; `phaseIndex`; `theme` | per run, per depth | **yes, per character** |
| **Boss** | `curPhaseInfo.rooms[i].roomType` (`Boss=6`, `FinalBoss=21`) and `SceneStageBase.BossId` | per run, per room | **yes, shared** (adopted) |
| **Clear** | `dungeon.finished` + `BattleBreedRun.Quit(mode)` | per run, per character | **yes, per character** |
| **Mind level** | `ModelPlayer.consciousInfo.level` / `ConsciousLevelConf` (1..91) | per save, global | **yes, shared (V1, 1..50)** |
| **Tactics collected** | `dungeonInfo.record.blessSelect` (valid ids) | per save, global | **yes, shared (V1)** |
| **Zone boss** | `curPhaseInfo.rooms[i]` (`roomType = Boss`), `SceneStageBase.BossId` | per run, per character | **yes, per character (V1, 8 bosses)** |
| **Mind crystal** | `consciousCrystalPack.dict[id]` (first acquisition) | per save, per crystal | **yes, shared (V1)** |
| **Victory** | AP goal: 3 distinct characters cleared | per seed+slot | **no — goal, not a location** |

The game's own bookkeeping is the reason for the model:

| Store | What it proves | Consequence |
|---|---|---|
| `STBreedDungeonRecord.actorRecordMap[actorId].finishTimes` / `finishIds[]` | a character has finished runs, aggregate only | cannot identify the AP seed or the depth; **not** an AP location source |
| `STBreedDungeonRecord.finishTimes[dungeonId]` | a dungeon template was finished | not per character; not a location |
| `STBreedDungeonRecord.bossRecordMap[stageIdx]` / `dungeonBossRecordMap[dungeonId]` / `dungeonInfo.killedBosses` | a boss room was killed at some point | **global**, no actor key → supports shared boss locations |
| `STBreedDungeonPhase.finished` (live) | this phase is complete now | zone signal; must be read at the edge, then persisted in AP state |
| `baseInfo.phases[]` | phase history | **lossy**: previous phases are scrubbed when the next phase opens |

### 1.1 V1 model — adopted (360 locations, all game events)

| Set | Count |
|---|---:|
| 17 characters × 6 zones | 102 |
| 3 shared bosses (Susanoo, Take-Mikazuchi, Izanami) | 3 |
| 17 characters × 1 clear | 17 |
| 50 shared mind levels (`mind_level_1..50`) | 50 |
| 10 shared tactics thresholds (`tactics_*`, every 15 up to 150) | 10 |
| 17 characters × 8 zone bosses (`<actorId>_zoneboss_<BossId>`) | 136 |
| 42 shared mind-crystal unlocks | 42 |
| **Total** | **360** |

The 2026-11-25 review expanded the model: mind levels 30→50, mind crystals (items + locations)
back in V1, and **136 per-character zone-boss checks** (Watcher/Sweeper, Sand Serpent/Tree of
Origin, Defiling Eye/Arakune, Nan-Fire Bite/Oread). The tactic-type family is documented but not
V1. A bootstrap location is **not** needed: the first character is `slot_data.starting_character`
granted at login (discovery 23 §3.2), so it is not a check and consumes no item. Every location
is therefore a real game event, and the item count equals the location count (360).

### 1.2 Rejected alternative — 3 bosses per character

This was the pre-decision milestone wording, updated with the 2026-11-25 counts. It is kept for
reference only:

| Set | Count |
|---|---:|
| 17 characters × 6 zones | 102 |
| 17 characters × 3 bosses | 51 |
| 17 characters × 1 clear | 17 |
| 50 shared mind levels | 50 |
| 10 shared tactics thresholds | 10 |
| 17 characters × 8 zone bosses | 136 |
| 42 shared mind-crystal unlocks | 42 |
| **Total** | **408** |

The tactic-type family is not part of this count.

The mechanical facts are identical; only the boss identity key changes. §4.4 and §12 record
why the shared model was adopted instead.

## 2. Character roster

The V1 roster is the 17 `BaseActorConf` rows already used by the plugin
([`docs/data/actor_names.txt`](../data/actor_names.txt)). The four PC DLC characters are
Rachel `100401`, Hazama `101401`, Bullet `102201` and Naoto `103101`; ICEY `103701` and The
Prisoner `103801` are `special` actors with their own content/mode. DLC ownership is a
**connect-time gate** (discovery 21), not a reason to drop locations from the seed. The two
special actors **are included** in the 17-character location set (owner decision,
2026-11-23) and were **verified to start a normal Breed run** (2026-11-25); #23 keeps them as
randomized items. Their zones/clear follow the same pattern.

| actorId | Character | Canonical keys (zones + clear) |
|---|---|---|
| `100101` | Ragna the Bloodedge | `bbee_100101_zone_1` … `bbee_100101_zone_6`, `bbee_100101_clear` |
| `100201` | Jin Kisaragi | `bbee_100201_zone_1` … `bbee_100201_zone_6`, `bbee_100201_clear` |
| `100301` | Noel Vermillion | `bbee_100301_zone_1` … `bbee_100301_zone_6`, `bbee_100301_clear` |
| `100401` | Rachel Alucard | `bbee_100401_zone_1` … `bbee_100401_zone_6`, `bbee_100401_clear` |
| `100501` | Taokaka | `bbee_100501_zone_1` … `bbee_100501_zone_6`, `bbee_100501_clear` |
| `101101` | Hakumen | `bbee_101101_zone_1` … `bbee_101101_zone_6`, `bbee_101101_clear` |
| `101401` | Hazama | `bbee_101401_zone_1` … `bbee_101401_zone_6`, `bbee_101401_clear` |
| `101801` | Platinum the Trinity | `bbee_101801_zone_1` … `bbee_101801_zone_6`, `bbee_101801_clear` |
| `102201` | Bullet | `bbee_102201_zone_1` … `bbee_102201_zone_6`, `bbee_102201_clear` |
| `102501` | Kokonoe | `bbee_102501_zone_1` … `bbee_102501_zone_6`, `bbee_102501_clear` |
| `102801` | Λ-No.11- | `bbee_102801_zone_1` … `bbee_102801_zone_6`, `bbee_102801_clear` |
| `102901` | Hibiki Kohaku | `bbee_102901_zone_1` … `bbee_102901_zone_6`, `bbee_102901_clear` |
| `103101` | Naoto Kurogane | `bbee_103101_zone_1` … `bbee_103101_zone_6`, `bbee_103101_clear` |
| `103401` | Es | `bbee_103401_zone_1` … `bbee_103401_zone_6`, `bbee_103401_clear` |
| `103501` | Mai Natsume | `bbee_103501_zone_1` … `bbee_103501_zone_6`, `bbee_103501_clear` |
| `103701` | ICEY | `bbee_103701_zone_1` … `bbee_103701_zone_6`, `bbee_103701_clear` |
| `103801` | The Prisoner | `bbee_103801_zone_1` … `bbee_103801_zone_6`, `bbee_103801_clear` |

The **character identity is the base actor id** (`dungeon.baseInfo.actorId`), which equals
`BattleBreedRunBase.actorId` and `BattleContextBase.HeroID` (discovery 07 §7.1). Do not use the
per-run `FesActor.uid` or the dungeon template id.

## 3. Zone locations (6 per character)

### 3.1 What a zone is

A zone is a **depth level / phase**, identified by `phaseIndex` (1-based). The same six depths
exist for every character:

| Dungeon | Tag | Mode | `maxPhase` | Phase themes (metadata) |
|---|---|---:|---:|---|
| `1000` | newbie | Normal (1) | 4 | `1111`, `123`, `132`, `144` |
| `1001` | single | Normal (1) | 4 | `111`, `123`, `132`, `144` |
| `1002` | single | Master (2) | 5 | `211`, `223`, `232`/`2312`, `244`, `255` |
| `1003` | single | Expert (4) | 6 | `216`, `226`, `236`/`2316`, `246`, `256`, `266` |

Verified from the local `BbEeRunPoc` table dump (`BreedDungeonConf` + `BreedDungeonPhaseConf`,
19 phase rows for the four PC dungeons). `theme` is the area variant: phase 3 has two branches
(`232`/`2312`, `236`/`2316`) and phase 5 is the New Explore variant (`255`/`256`). Clearing
either branch completes the same depth; the theme is **not** a location.

The phase table is keyed by `(breedDungeonId, phaseIndex)` and has no actor column:
`BreedDungeonPhaseConf.Get(breedDungeonId, phase)`. That is the structural proof that the zone
list is the same for every character and that the route is not character-specific.

### 3.2 Zone location pattern

| Field | Value |
|---|---|
| Canonical key | `bbee_<actorId>_zone_<n>`, `n = 1..6` |
| Display name | `<Character> — Zone <n>` |
| Character | the run's `actorId` |
| Trigger source | `curPhaseInfo.finished` becomes `true` with `curPhaseInfo.phaseIndex == n`; detected after `RequestFinishStageData`, after `RequestSelectBlessReward` (reward-gated last room), confirmed by `RequestEnterNextPhase`, with a 1 Hz poll fallback |
| Persistence | AP state for the connected seed+slot; a session `HashSet<(actorId, n)>`; **not** the game save |
| Dedupe rule | `(actorId, phaseIndex)`; repeat runs and wrapper+poll double-fire are ignored |
| Adoption | at run entry/restore, if `curPhaseInfo.finished` is already true and the AP state does not contain the key, adopt and send once; otherwise ignore |

The detection details, exact call order and pitfalls are in discovery 07 §6 and §13. The
important facts for this location list:

* Completion flips on the **reward** when a reward is pending, not on the last-room kill.
* The previous phase object is **scrubbed** when the next phase opens; detect at completion
  time, never from `baseInfo.phases[]` history.
* The final phase has no `RequestEnterNextPhase`; it is detected from `curPhaseInfo.finished` /
  `dungeon.finished` and the clear path (§5).
* A death mid-phase emits nothing; a depth already cleared before the death was already sent.
* The newbie dungeon `1000` uses the same four depths; it is a normal Breed run for the zone
  signal (no separate newbie zone locations). After the first run the game selects the
  `single` dungeons, so `1000` can only contribute the first character's zones 1–4.

### 3.3 Difficulty is not part of the location

Clearing depth 3 on Normal, Master or Expert is the **same** location. The same applies to the
newbie dungeon's depths and to the phase-3 theme branches. The difficulty (`EBreedDungeonMode`)
and theme are metadata for support logs; only the selector `(actorId, phaseIndex)` matters.

### 3.4 Zone-access gate (item-side, affects zone locations)

Zone 1 is always open. Zones 2–6 require the shared progression items `Zone 2 Access` … `Zone 6
Access` (discovery 23 §3.3). The gate is evaluated at the **phase transition**:

* After finishing zone n, before entering zone n+1, check the AP ledger for the next zone's
  access item. If present, continue normally; if absent, show a native message/dialog, ensure the
  finished zone's check (and any boss/clear check already earned) has been emitted, then call
  `BattleBreedRun.Quit(LoseQuit)` instead of entering the locked phase. The locked phase is never
  loaded; the run ends with a loss, not a clear, and must not echo a DeathLink.
* A restored run whose `currentPhase >= 2` has no matching access item ends at the next
  `breedStageInit` (before the room starts). The save's `currentPhase` never grants a zone.
* Zone 4 is the final phase on Normal, so a Normal clear does **not** need Zone 5 Access. Master
  needs Zone 5; Expert needs Zones 5 and 6.
* The zone location for the **finished** zone is still sent; the locked zone contributes no
  location, boss or loot.
* A receipt received during the transition race is resolved by the main-thread order: the gate
  checks the ledger at the transition, so the item must be applied before the transition event.

## 4. Boss locations (3 shared, adopted)

### 4.1 The three V1 bosses

Only three named bosses are V1 locations. A boss is a **room**, not a standalone enemy:
`roomType` is `Boss = 6` or `FinalBoss = 21`; the room's `stageIdx` resolves to
`SceneStageBase.BossId` (follow `RelatedSceneName` when non-empty). The stable identity is the
**full `BossId`**; `Math.floor(BossId / 100)` is the bestiary family and is not a location.

| Boss | `BossId` | Family | Stage marker(s) | Where it appears (PC) | Evidence |
|---|---:|---:|---|---|---|
| **Susanoo** | `503301` | `5033` | `Stage05/boss_sueam`, `Stage05/boss_suea`, `Stage06/boss_suea_s` | Master phase 5 final boss (`boss_sueam`); configured as an Expert phase-6 `FinalBoss` variant (`boss_suea_s`) | live Master run: `Stage05/boss_sueam`, phase 5, `roomType=21`, `loc=Susanoo`; table dump |
| **Take-Mikazuchi** | `503601` | `5036` | `Stage06/boss_ta` | Expert phase 6, `roomType=6` (Boss) at stage index 5 | table dump (`SceneStageBase` + `BreedDungeonRoomConf`) |
| **Izanami** | `503401` | `5034` | `Stage06/boss_mi` (and `boss_mi_twin`) | Expert phase 6, `roomType=21` (FinalBoss) at stage index 6; JS special-cases `boss_mi` on Expert phase 6 | table dump; `BattleBreedRun.FinishPhase` special case |
| Reki (not V1) | `353201` | `3532` | `Stage05/boss_leiji` | Expert phase 5 final boss candidate | table dump |
| Nine the Phantom (not V1) | `503701` | `5037` | `Stage05/boss_ph` | Expert phase 5 final boss candidate | table dump |

The local `BreedDungeonRoomConf` dump (328 boss/final-boss rows) shows the PC single themes:

| Theme (dungeon/phase) | V1 boss rooms |
|---|---|
| `255` — Master phase 5 | `FinalBoss`: `Stage05/boss_sueam` → Susanoo `503301` |
| `256` — Expert phase 5 | `FinalBoss`: `Stage05/boss_leiji` / `Stage05/boss_ph` → Reki `353201` / Nine `503701` (**not V1**) |
| `266` — Expert phase 6 | `Boss`: `Stage06/boss_ta` → Take-Mikazuchi `503601`; `FinalBoss`: `Stage06/boss_mi` → Izanami `503401`; a `FinalBoss` config row for `Stage06/boss_suea_s` → Susanoo `503301` also exists at stage index 5 |

The phase-6 room layout is data-driven: the `boss_suea_s`, `boss_ta` and `boss_mi` rows are
different stage-index/room-type configurations. The `stageIndex` values in the table are
configuration keys, not a guarantee that one phase physically contains all three rooms; the
exact Expert phase-6 plan was not played in this session. The detector must not assume "stage 6
is the final boss" or "the final boss is always Izanami"; it must inspect the finished room's
`roomType` and resolved `BossId` against the whitelist. This is the same rule discovery 08
already established.

### 4.2 Why the boss content is shared, not character-specific

The game's own records are global:

* `UpdateDungeonBossRecord(stageIdx, perfect, useTime, dungeonId)` writes
  `dungeonBossRecordMap[dungeonId].map[stageIdx]` and `bossRecordMap[stageIdx]`; neither is
  keyed by actor.
* `RecordKilledBosses(theme)` pushes into `dungeonInfo.killedBosses`, a single global list.
* The boss bestiary groups by `BossId` family, and the kill tasks are `ETaskScope.All`.
* The three bosses appear in the same `BreedDungeonRoomConf` rows for every character; the
  character is only the run's `actorId`.

There is therefore no game state that says "character X killed Susanoo" — the game itself
treats boss defeat as global. The per-character location model is a project choice, not a game
fact.

### 4.3 Detection

The boss check is an extension of the zone watcher (discovery 08 §4):

1. Wrap `BattleBreedRun.prototype.RequestFinishStageData` and
   `BattleBreedRunUtil.RequestSelectBlessReward` (observe only).
2. After the call settles, read the current room:
   `curPhaseInfo.rooms[curPhaseInfo.currentStageIndex - 1]`.
3. Require `room.finished` and `room.roomType ∈ {6, 21}`.
4. Resolve `BossId` via `SceneStageBase.Get(room.stageIdx)` and follow `RelatedSceneName`.
5. Keep only `503301`, `503601`, `503401`; ignore every other boss room for the **shared**
   zone-5/6 family. The zone 1–4 bosses (Watcher, Sweeper, Sand Serpent, Tree of Origin, Defiling
   Eye, Arakune, Nan-Fire Bite, Oread) use the separate per-character detector in §16.
6. Emit the boss key with `actorId`, `dungeonId`, `phase`, `maxPhase`, `stageIdx`, `BossId`,
   `family`, `roomType` for support; the AP location key itself does **not** contain the actor
   in the shared model.

A boss room is finished before the phase reward and before `Quit`; the boss check is therefore
sent before the zone/clear check. `RequestSelectBlessReward` is a safe re-scan point when the
room state settles after a reward, but the boss room is already `finished` on the room edge.

**Pitfall (POC, 2026-11-25): `stageIdx` is a stage-key string, not an integer.** The save maps
`bossRecordMap` / `dungeonBossRecordMap[dungeonId].map` are keyed by the same string the run
stores (`Stage05/boss_suea`, `Stage01/m_boss_mountain`, …). Passing `parseInt(stageIdx)` to
`SceneStageBase.Get` queries `NaN` and silently resolves nothing. Adoption must pass the raw key;
the live wrapper already has `room.stageIdx` as that string. Two recorded variants
(`Stage05/boss_suea` and `Stage05/boss_sueam`) resolve to the same `BossId=503301`, which is the
expected "stage variant → one location" behavior.

### 4.4 Shared vs per-character: decision

**Adopted: 3 shared boss locations (owner decision, 2026-11-23).**

| Model | Key | Count | Pros | Cons |
|---|---|---:|---|---|
| **Shared** (adopted) | `bbee_boss_<BossId>` | 3 | Matches the game's global boss records; one Expert run can check all three; no requirement to play Expert on all 17 characters | A boss kill with any character counts; the character is only metadata |
| Per-character (rejected) | `bbee_<actorId>_boss_<BossId>` | 51 | Every character has a complete 10-location "sheet"; stronger per-character completion | Every character must reach Expert phase 6 (and Susanoo's phase) to get its 3 boss checks; 48 extra checks that the game itself does not track per character |

The shared model keeps the milestone's intent (zones and clears are per character, the goal is
3 character clears) while removing a grind the game does not model. The per-character table is
kept in §6/§12 only as a rejected alternative; the detector and AP state use the shared key.

### 4.5 Repeat kills, retries and other modes

* The same boss can be killed in later runs; the AP state already contains the key, so the
  check is sent once per seed+slot.
* A retry after death does **not** finish the boss room, so the successful retry is the first
  event; no duplicate is possible from the failed attempt.
* Restore on a finished boss room: adopt once if the AP state lacks the key; otherwise ignore.
* Boss Rush, Challenge, story boss stages (`boss_su3`, `boss_suea_s3`), PvP (`FinalBossSelectFes`),
  team/co-op Breed, Explore and Dead Cell have their own boss fights. The
  `BattleBreedRun.SilentInstance` / `BattleJsClass == "GamePlay/Battle/BattleBreed"` gate rejects
  them before any check (discoveries 02 and 08).
* An ordinary phase boss (`Boss` room type) is **not** a V1 location; only the whitelist
  above counts.

## 5. Clear location (1 per character)

| Field | Value |
|---|---|
| Canonical key | `bbee_<actorId>_clear` |
| Display name | `<Character> — Clear` |
| Character | the run's `actorId` |
| Trigger source | `BattleBreedRun.Quit(mode)` with `mode ∈ {WinQuit=1, Phase6FinalQuit=3}` **and** `dungeon.finished` (or `currentPhase >= maxPhase && curPhaseInfo.finished`) |
| Persistence | AP state for the seed+slot; session `HashSet<actorId>`; the game's `actorRecordMap[actorId].finishTimes` is corroboration only |
| Dedupe rule | `actorId`; repeat clears are ignored |
| Adoption | on restore, if `currentPhase >= maxPhase && curPhaseInfo.finished`, adopt once if absent; do **not** use `OnBreedQuitNormal(true)` as the primary edge (the restore path calls it with `win=true`) |

A clear is independent of the V1 bosses: a Normal run (max phase 4) can award the clear and
zones 1–4 without touching a V1 boss. The clear is a **winning quit plus a finished final
phase**, not a death (`LoseQuit`), a manual give-up (`MenuQuit`), a timeout, a crash or the
result screen. The details and the false-positive traps are in discovery 09 §3.

The clear location is sent **before** the victory check. The victory itself is not a location:
it is the AP goal when the set of distinct cleared actors reaches 3 (discovery 10). A clear in
the newbie dungeon `1000` **counts** as a legitimate first-run clear (owner decision,
2026-11-23); the filter on `dungeonId`/`tag` (`single` only) remains a possible world option but
is not the V1 default.

## 6. The complete V1 location table

The table below is complete by pattern; the character table in §2 enumerates every
`zone_1..6` and `clear` key for all 17 actors, §4.1 enumerates the three boss keys, §14 details
the 50 mind-level and 42 crystal keys, and §16 details the 136 zone-boss keys.

| Location type | Canonical key | Display name | Character | Trigger source | Persistence | Dedupe rule |
|---|---|---|---|---|---|---|
| Zone | `bbee_<actorId>_zone_<n>` (n=1..6) | `<Character> — Zone <n>` | that `actorId` | `curPhaseInfo.finished` for the current phase; wrappers on `RequestFinishStageData`, `RequestSelectBlessReward`; confirm on `RequestEnterNextPhase`; 1 Hz poll | AP state (seed+slot) + session set | `(actorId, phaseIndex)` |
| Boss (shared, adopted) | `bbee_boss_<BossId>` | `<BossName>` | shared (any) | finished room with `roomType ∈ {6,21}` and resolved `BossId` in the V1 whitelist | AP state + session set; server boss records are corroboration only | `BossId` |
| Clear | `bbee_<actorId>_clear` | `<Character> — Clear` | that `actorId` | winning `Quit` + finished final phase | AP state + session set; actor record is corroboration only | `actorId` |
| Mind level (V1) | `bbee_mind_level_<n>` (n=1..50) | `Mind Upgrade — Level <n>` | shared (save-level) | raw mind level reaches `n`; `ModelPlayer.ConsciousLevelUp` / `ClientApiConsciousLevelUp` edge + poll on `DB.Player.Conscious.Value.level` | AP state + session set; `consciousInfo.level` is corroboration/adoption | `n` (prefix adoption) |
| Tactics collected (V1) | `bbee_tactics_<n>` (n=15/30/45/60/75/90/105/120/135/150) | `Tactics Collected — <n>` | shared (save-level) | valid `dungeonInfo.record.blessSelect` count reaches `n`; `ModelPlayer.UpdateBlessRecord` or poll `DB.Player.BreedDungeon.Value.record.blessSelect` | AP state + session set; `blessSelect` is corroboration/adoption | `n` (prefix adoption) |
| Zone boss (V1) | `bbee_<actorId>_zoneboss_<BossId>` | `<Character> — Zone <n>: <BossName>` | that `actorId` | finished `Boss` room in phase 1–4 with resolved `BossId` in the 8-boss whitelist; `RequestFinishStageData` / `RequestSelectBlessReward` edge + poll | AP state + session set; the game’s boss records are **global**, so no per-character save adoption | `(actorId, BossId)` |
| Mind crystal (V1) | `bbee_mind_crystal_<crystalId>` | `Mind Crystal — <name>` | shared (save-level) | first acquisition of `crystalId` (`ChangeConsciousCrystal` / `GetTargetConsciousCrystal` / `GetNewConsciousCrystal`); `HasConsciousCrystal` | AP state + session set; `consciousCrystalPack.dict` is corroboration/adoption | `crystalId` |

### 6.1 Full enumeration

The 17 rows of §2 give the full 17 × 7 = 119 character keys (102 zones + 17 clears). Add the
3 shared boss keys:

```
bbee_boss_503301   # Susanoo
bbee_boss_503601   # Take-Mikazuchi
bbee_boss_503401   # Izanami
```

Add the 50 shared mind-level keys:

```
bbee_mind_level_1
...
bbee_mind_level_50
```

Add the 10 shared tactics thresholds (one every 15 tactics, up to 150):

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
bbee_tactics_150     # final check; no `all` threshold
```

Add the 136 per-character zone-boss keys (17 actors × 8 bosses; the `BossId` determines the
zone, so the key does not need `zone_<n>`):

```
# Zone 1
bbee_<actorId>_zoneboss_350601   # Watcher
bbee_<actorId>_zoneboss_355202   # Sweeper
# Zone 2
bbee_<actorId>_zoneboss_353101   # Sand Serpent
bbee_<actorId>_zoneboss_353001   # Tree of Origin
# Zone 3
bbee_<actorId>_zoneboss_351601   # Defiling Eye
bbee_<actorId>_zoneboss_352101   # Arakune
# Zone 4
bbee_<actorId>_zoneboss_356801   # Nan-Fire Bite
bbee_<actorId>_zoneboss_356201   # Oread
```

Add the 42 mind-crystal unlock keys (`bbee_mind_crystal_<crystalId>` for the 42 PC-pool crystals;
the ids are frozen in discovery 23 §5.2 / `docs/data/23-mind_crystals.csv`).

Total: **360 locations, all game events**. There is no non-game bootstrap check: the first
character is `slot_data.starting_character`, granted at login (discovery 23 §3.2). The 3 zone-5/6
shared bosses remain separate; the 136 zone 1–4 bosses are per character. The tactic-type family
is not part of this total (documented in §17).

### 6.2 Numeric AP location ids

Archipelago locations are integers on the wire; a canonical key alone is not a location. Every
one of the 360 locations has a stable positive `locationId` in **`6300000–6400000`** (separate
from the item range `6200000–6300000`):

| Range | Family | Used |
|---|---|---:|
| `6300000–6300999` | Zones | `6300001–6300102` |
| `6301000–6301999` | Clears | `6301001–6301017` |
| `6302000–6302999` | Zone 1–4 bosses | `6302001–6302136` |
| `6303000–6303999` | Shared zone-5/6 bosses | `6303001–6303003` |
| `6304000–6304999` | Mind levels | `6304001–6304050` |
| `6305000–6305999` | Tactics thresholds | `6305001–6305010` |
| `6306000–6306999` | Mind-crystal unlocks | `6306001–6306042` |
| `6307000–6399999` | Reserved (id `6307001` retired with `bbee_start`) | — |

The frozen catalog is
[`docs/data/24-location_catalog.csv`](../data/24-location_catalog.csv) (`locationId`, key,
name, family, character). The world owns the ids; the plugin sends the numeric location id and
never allocates or guesses one. New content appends the next free id in its range; removal
retires the id, never renumbers or reuses it. Item and location ids are separate namespaces and
their V1 ranges do not overlap.

### 6.3 Counting rule

The location count must be derived from the same `locations.json` that both the world and the
plugin use. Do not derive it from the game roster at runtime: new DLC/new bosses/new mind levels
must be a table version bump, not a silent count change. The V1 **50** mind levels are a policy
cap (the live `ConsciousLevelConf` has 91 rows); a future level 51 would be a new key, not a
renumber.

## 7. Detection hook map

Every location is observed, never mutated, from the JS side; the C# side only provides the
mode gate and the `HeroID` cross-check.

| Location | Primary hook | Exact signal | Fallback / confirmation | Discovery |
|---|---|---|---|---|
| Zone | `BattleBreedRun.prototype.RequestFinishStageData` post-await | `curPhaseInfo.finished && curPhaseInfo.phaseIndex == n` | `RequestSelectBlessReward` (reward-pending last room); `RequestEnterNextPhase` (previous phase); 1 Hz poll with baseline | 07 §6 |
| Boss | `RequestFinishStageData` / `RequestSelectBlessReward` post-await | current room `finished`; `roomType ∈ {6,21}`; resolved `BossId ∈ {503301, 503601, 503401}` | server `UpdateDungeonBossRecord` cross-check during rollout only | 08 §4 |
| Clear | `BattleBreedRun.Quit` static wrapper | `mode ∈ {1,3}` and `dungeon.finished` (or `currentPhase >= maxPhase && curPhaseInfo.finished`) | `OnBreedQuitNormal(true)` is **not** a primary edge (restore false positive); adopt on restore | 09 §3 |
| Victory (not a location) | after the clear | `clearedActors.Count >= 3` and `!victorySent` | `DataStorage.GetClientStatus(slot) == ClientGoal` on connect | 10 §3 |
| Mind level | `ModelPlayer.ConsciousLevelUp(target)` / client `ClientApiConsciousLevelUp` | raw `consciousInfo.level` reaches `n` (capped at 50); effective level only controls attrs/slots/effects | poll `DB.Player.Conscious.Value.level` at 1 Hz; adoption sends the raw prefix | §14.1 |
| Tactics collected | `ModelPlayer.UpdateBlessRecord(blesses, actorId)` | valid `blessSelect` count reaches a threshold | 1 Hz poll of `DB.Player.BreedDungeon.Value.record.blessSelect`; adoption sends thresholds `<= current` | §15 |
| Zone boss | `RequestFinishStageData` / `RequestSelectBlessReward` post-await | current room `finished`, `roomType = 6` (Boss), `phaseIndex` 1–4, resolved `BossId` in the 8-boss whitelist | poll the current room while the run exists; adopt on restore if the room is already finished | §16 |
| Mind crystal | `ChangeConsciousCrystal` / `GetTargetConsciousCrystal` / `GetNewConsciousCrystal` | first acquisition of `crystalId` (`HasConsciousCrystal` false → true) | login adoption over `consciousCrystalPack.dict` | §14.3 |

**Ordering:** boss and zone checks at their room/phase edge; the clear at the `Quit` edge; the
victory after the third clear location. All go through the AP client's main-thread queue; the
socket thread only enqueues. This is the same threading rule as discovery 22.

**Mode gate:** only individual Breed — `BattleJsClass == "GamePlay/Battle/BattleBreed"` and
`BattleBreedRun.SilentInstance != null`. Team/co-op, Explore, Boss Rush, Challenge, PvP, the
tutorial and story battles fail this gate.

**Installation:** one watcher per `JsEnv.jsEnvs` entry, after `GameGlobal.IsReady`, observing
only. A late/partial install is covered by the poll baseline; log the installed wrapper list.

**Save-level vs run-level:** mind levels, tactics-collected thresholds and crystal unlocks are
save-level and can fire in the lobby/menu; they do not depend on the Breed mode gate. Zone and
zone-boss checks are run-level and require the Breed mode gate. Both kinds run on the main-thread
pump and use the same AP state/dedupe rules.

## 8. Idempotency, persistence and reconnect

### 8.1 Where "already checked" lives

| Layer | What | Authority |
|---|---|---|
| AP server | checked locations for the connected seed+slot (`session.Locations.AllLocationsChecked`) | **authoritative** |
| Mod session | `HashSet<canonicalKey>` for wrapper+poll double-fire | fast path only |
| Game save | `actorRecordMap`, `bossRecordMap`, `killedBosses`, `finishIds[]` | **not** authoritative: global/aggregate, not seed-bound, no per-zone or per-character boss entry |
| Local config/sidecar | optional offline queue of unsent checks | convenience only; never used to suppress a check the server still wants |

Location checks are **not** the #17 item cursor. #17's `bbee_ap` ledger is for exactly-once
item application; location checks are idempotent at the AP server and need no in-save cursor.
Do not put location state into `ModelClientCustomData`.

Mind levels, crystals and the tactic collection are **game-save progression**, not AP item
receipts. The game save (`consciousInfo.level`, `consciousCrystalPack.dict`,
`dungeonInfo.record.blessSelect`) is the source for adoption; the AP item set is the source for
what is *effective/usable*. On login, the mod compares the two and sends the missing raw-level
checks, owned-crystal checks or crossed tactics thresholds once. It never grants a mind effect
or crystal use solely because the save has it.

### 8.2 Scenario matrix

| Scenario | Zone | Boss | Clear | Rule |
|---|---|---|---|---|
| First clear of depth n | send once | — | — | normal edge |
| First kill of a V1 boss | — | send once | — | normal edge, after room finish |
| First winning quit | — | — | send once | after final reward |
| Repeat depth / boss / clear | ignore | ignore | ignore | AP state contains the key |
| Reward pending on the last room | send after reward | boss already sent | send after reward | `RequestSelectBlessReward` path |
| Death mid-phase | no check | boss if its room was finished | no clear | `finished` stays false |
| Manual quit | no check | boss if its room was finished | no clear | `MenuQuit` is not a clear |
| Next zone locked | finished zone check sent | boss of finished zone only | forced loss, no clear | missing `Zone N Access`; `Quit(LoseQuit)` at the transition; locked phase never loads |
| Restore with a finished phase/boss room | adopt once if absent | adopt once if absent | adopt once if final phase finished | baseline + AP state |
| Alt-F4 after the last room before the reward | possibly lost | already sent | not yet a clear | adoption on next load if the phase is still current and finished |
| Reconnect after checks | no resend | no resend | no resend | `AllLocationsChecked` + session set |
| Server/world identity mismatch | block | block | block | #17/#22 identity rule |
| Duplicate wrapper + poll | one send | one send | one send | session set |
| Raw mind level rises | send each newly reached `n` | — | — | raw level fires the checks |
| Progressive mind item received with a pre-leveled save | do not resend level checks; effective attrs/slots change | — | — | copies cap effects, not checks |
| Raw mind level loaded above 50 | send `1..50` | — | — | 50 is the check cap |
| New tactic collected | send each crossed tactics threshold | — | — | valid `blessSelect` count |
| Save loaded with N tactics | send all thresholds `<= N` once | — | — | adoption prefix |
| Duplicate tactic / bulk `UnlockBless` | send only newly crossed thresholds | — | — | not N separate events; §15.4 |
| Crystal unlocked/loaded | — | send each owned `crystalId` once | — | adoption over `consciousCrystalPack.dict` |
| Zone-boss room finished | send `(actorId, BossId)` once | — | — | boss room edge; adoption only while the run is active (the save records are global) |

### 8.3 Queueing while disconnected

The check emitter should enqueue into the AP client's bounded check queue and let the client
send on reconnect. The AP server ignores duplicate checks, so a re-send after an uncertain
send is safe. Do not block the game thread on the socket; do not drop a check merely because
the socket is in `Backoff` (discovery 22). The clear and victory ordering must be preserved in
the queue: clear location before the goal.

## 9. Stable ids, names and versioning

### 9.1 Canonical keys vs numeric AP ids

* The canonical keys above are the **contract** between the world and the plugin. They are
  human-readable, stable and used in logs, `slot_data`, AP state and tests.
* Mind keys are `bbee_mind_level_<n>` (n=1..50) and `bbee_mind_crystal_<crystalId>` in V1. The
  numeric `n`/`crystalId` are game-data identities, not names.

> **2026-11-29 annotation (#116).** The shipped catalog uses `bbee_mind_level_<n>` for
> `n=2..50`; level 1 is not a check. The key format is unchanged.
* Tactics keys are `bbee_tactics_<n>` for the fixed thresholds (15, 30, …, 150). The key uses
  the threshold, not the tactic id; the collection is global, not per tactic. There is no `all`
  key: the last check is `bbee_tactics_150`.
* Zone-boss keys are `bbee_<actorId>_zoneboss_<BossId>`; the `BossId` is the game's stable monster
  id (350601/355202/353101/353001/351601/352101/356801/356201), not a localized name.
* AP wire locations are integers. The **world owns the numeric ids** from a frozen
  `locations.json` / `24-location_catalog.csv` (`locationId`, ranges `6300000–6400000`); the
  plugin must not invent or hash numbers.
* The world publishes `slot_data.location_ids` (numeric id → canonical key) for all 360 V1
  locations, plus `location_keys` as a name/key fallback and a table version/hash. The plugin
  builds the reverse key→id map and validates that every key it can emit is present; a missing
  key is logged and skipped, not guessed.
* If the project prefers an embedded map instead of `slot_data`, the plugin and world must ship
  the same versioned file and compare hashes at connect. The world remains the authority.

### 9.2 What may change safely

| Change | Rule |
|---|---|
| New character | append 6 zone keys + 1 clear key with **new** ids; never renumber |
| New boss | append one shared boss key with its `BossId`; keep the old whitelist |
| New phase/depth beyond 6 | new `zone_7+` keys, table version bump |
| New mind level above 50 | new `bbee_mind_level_51+` keys, table version bump |
| New mind crystal | new `bbee_mind_crystal_<id>` key and matching item; pool version bump |
| Crystal pool/platform change | `ConsciousCrystalPool` list version bump; missing/extra crystals block or warn (§14.3) |
| New tactic / valid count change | fixed 15-step thresholds up to 150 stay valid; no key changes; append a new threshold only with a table version bump |
| New zone boss | new `bbee_<actorId>_zoneboss_<BossId>` keys for every actor; table version bump |
| Tactic `invalid` flag change | recompute the valid set; do not renumber the threshold keys |
| Game renames a stage/theme/locale | no key change; the key uses `BossId`/`phaseIndex`/`actorId` |
| Boss stage variant (`boss_su` → `boss_suea`) | no key change; resolve through `SceneStageBase.RelatedSceneName` |
| Actor id change (unlikely) | compatibility map + new keys; never silently remap an old id |
| Model switch shared ↔ per-character | **breaking**: new ids for the new keys, version bump; do not reuse old ids |

### 9.3 Display names

Display names are presentation, not identity. Use the English roster names from
`docs/data/actor_names.txt` and the English boss names (`Susanoo`, `Take-Mikazuchi`,
`Izanami`). The AP world may localize its own UI; the canonical key never changes. Do not use
the game's localized names or the Chinese config names in keys.

## 10. Reachability and accessibility

### 10.1 Early / late map

| Location | Minimum difficulty | Notes |
|---|---|---|
| Zones 1–4 | Normal | Newbie `1000` or single `1001`; first run is `1000` until `stdTryTimes >= 1`; Zones 2–4 require their access items |
| Zone 5 | Master or Expert | Master `1002` phase 5 theme `255`; Expert `1003` phase 5 theme `256`; requires Zone 5 Access |
| Zone 6 | Expert | `1003` phase 6 theme `266` only; requires Zones 5–6 Access |
| Zone 1–4 bosses | Normal+ | one of the two per zone per run (50/50); per character |
| Susanoo | Master or Expert | live Master phase-5 final (`boss_sueam`); Expert phase-6 config row (`boss_suea_s`) |
| Take-Mikazuchi | Expert | `1003` phase 6 `Boss` room |
| Izanami | Expert | `1003` phase 6 `FinalBoss` room |
| Clear | any individual Breed | Normal clear ends at zone 4 and does not need Zone 5 Access; the clear signal does not require a V1 boss |

A single **Expert** run per character can award zones 1–6, the clear, and the Expert phase-6
boss rooms that the run's layout actually contains (the table dump has Take-Mikazuchi and
Izanami); Susanoo is guaranteed on a Master run and is also configured on Expert phase 6, so a
second run may be needed if the phase-6 layout does not include the Susanoo variant. The
shared-boss model does not require Expert on every character; the per-character alternative
does.

### 10.2 Difficulty gating and the #20 dependency

The native game does **not** offer Expert on a fresh save:

* `ModelPlayer.InitDungeonMode` adds `Normal`; it adds `Master` only when the heat level is
  above 0, and `Expert` only when the maximum per-actor heat reaches
  `Misc.heatMisc.expertUnlockHeat`.
* `BattleUIFinish.GetModeUnlocked` unlocks `Expert` after a Master win at that heat threshold.
* `HeatUtil.ModeOpen(mode)` is `DB.Heat.AvailableMode.Value` membership.

Issue #20's design ("difficulty starts at maximum and progressive items lower it") changes
this: the mod must force the maximum difficulty (and/or add the modes to `availableMode`) so
Expert is reachable from the start. **The location logic must not depend on which of the two
designs wins**: the world should treat zones 5/6 and the Expert bosses as logically reachable
when #20's forced-maximum behavior is installed, and as heat-gated otherwise. If #20 is not
implemented in V1, the world's `accessibility` model has to account for the heat unlock or the
seed may contain unreachable locations.

> **#20 resolution (2026-11-25):** V1 `forced_max` is a **soft maximum**: heat training and
> selection are locked at max and the mode defaults to Expert, but Normal/Master stay selectable.
> A clear happens at the mode's final phase (Normal 4, Master 5, Expert 6), so hard-locking
> Expert would move the clear to zone 6 and require `Zone 5/6 Access`; the V1 goal therefore
> stays the Normal zone-4 clear from #38. No difficulty items are in the V1 pool; the 10-copy
> Heat Regulator ladder is V1.1 and `useful`, not a location gate. See
> [20-difficulty-model.md](20-difficulty-model.md) §4/§8.

### 10.3 Character and item gates

* Each character's zone/clear locations require that character's AP item (the starting
  character is granted; the others are items). This is the per-character region gate for #38.
* DLC characters require the pack; a missing pack blocks the seed at connect (#21), it does not
  drop the locations.
* Potential lines are items; they are not formal location gates, but #38 may require some for
  survivability. The location set itself does not depend on them.
* A run is a **linear phase sequence**, not a free zone select: to reach zone n, the player must
  complete phases 1..n-1 in the same run. The region model should chain the six zones per
  character rather than offering them independently, and gate each step on `Zone n Access`.
* Zones 2–6 require the corresponding **shared zone-access item** (discovery 23 §3.3). If the
  next zone is locked, the run ends at the transition with a forced loss; it is not a clear.
* Shared bosses are a global region: any character's Expert run can check them; no per-character
  boss gate is needed.
* Mind levels are a save-level ladder. One **Progressive Mind Upgrade** item has **10 copies**;
  each copy raises the effective cap by 5. The raw game level can rise above 50 (the live table
  has 91 rows); the **raw** level fires the 50 level checks, while
  `min(rawLevel, 5 × copies, 50)` only controls the applied attrs/slots/effects. The levels
  themselves still require in-game level-ups; copies do not gate the checks.
* Zone 2–6 Access are shared progression items; a receipt unlocks the zone for every character.
  The run gate is at the phase transition; a locked transition force-ends the run.
* Tactics collected is a save-level collection of 297–298 valid tactics (298 in the offline
  dump, 297 live on 2026-11-25); the 10 thresholds (every
  15 tactics up to 150) are independent of characters and difficulty. The player collects them
  by selecting tactics in runs; no AP item gates the collection itself.
* Zone-boss checks are per character: each requires a run with that character that finishes the
  zone 1–4 boss room with the matching `BossId`. The pair in each zone is random per run (50/50),
  so a character may need multiple runs to see both bosses. No AP item gates them.
* Mind crystals are **V1**: the crystal item gates usability, and the 42 unlock locations are
  shared/save-level. A crystal unlocked without its item is not usable; the location fires on the
  first acquisition.

### 10.4 Accessibility model

The V1 location set is **not** a subset of "10 per character": with the adopted model each
character has 6 zones + 1 clear + **8 zone-boss checks**, plus the shared 3 zone-5/6 bosses, 50
mind levels, 10 tactics thresholds and 42 crystal unlocks. The world should not assume that all
of a character's checks are on one run, and should not require a boss for a clear. Under
`accessibility: full`, all **360 checks** are assumed reachable; under
`minimal`, the goal (3 distinct clears) is the only guaranteed path, and the remaining checks
are optional. #38 owns the final spheres, `progression_balancing` and the difficulty-item
ladder. The starting character is not a check: it is guaranteed by `slot_data` and is the
baseline character that makes the first region reachable (discovery 23 §3.2).

## 11. What is deliberately excluded from V1

| Excluded | Why |
|---|---|
| Themes, difficulty variants, dungeon templates as separate locations | A zone is a depth level; the same depth on Normal/Master/Expert and either phase-3 branch is one location. |
| Zone 7–10 / "10 depths per character" | The PC dungeons have `maxPhase` 4/5/6; the union is 6. The old 10-depth figure was pre-discovery. |
| Other phase bosses (Reki, Nine the Phantom, Floating Mind, Nan-01, the zone-5 bonus pool) | The **8 zone 1–4 bosses are V1** (Watcher, Sweeper, Sand Serpent, Tree of Origin, Defiling Eye, Arakune, Nan-Fire Bite, Oread); the remaining phase bosses are content, not AP locations. The 3 zone-5/6 bosses stay shared. |
| Boss families (`BossId / 100`), stage variants, perfect/timeout finishes | Same boss, same location; the full `BossId` is the identity and the finish quality is metadata. |
| Team/co-op Breed | V1 is individual only; `BattleBreedRun.SilentInstance` is individual-only (discovery 02/16). |
| Explore, Boss Rush, Challenge, PvP, Dead Cell, ICEY mode, tutorial, story bosses | Different battle classes/modes; the `BattleBreed`/`BattleBreedRun` gate rejects them. Story stages can contain `boss_su`/`boss_mi` strings but not a Breed run. |
| Achievements, tasks, music, avatars/skins, currency | Not run milestones; character economy is handled by the item/character issues, not locations. |
| Potential lines | Items (discovery 11), not locations. |
| Character unlocks | Items (discovery 03/05/23), not locations. |
| Mind-level costs/resources | The level-up cost is in-game progression; the AP item is the effective cap. The raw-level milestones are locations; the effective level only changes the applied game effects. |
| Traps and DeathLink | Effects, not locations (discoveries 12/13). |
| Victory | AP goal (`SetGoalAchieved`) after 3 distinct clears, not a location (discovery 10). |
| Newbie dungeon `1000` as a separate location set | Its depths map to the same `zone_1..4` keys; no separate locations. Its clear **counts** as the first-run clear (adopted); a `tag=single` filter remains a possible world option. |
| DLC characters | Not excluded: locations are conditional on the pack; a missing pack blocks the seed (#21). |
| ICEY / The Prisoner | Special actors; included if #23 includes them as randomizable characters; no separate location type. |

**Zone bosses** (§16) and **tactics collected** (§15) are part of V1. The **tactic-type used**
family was removed from V1 and is documented in §17. The remaining candidates (per-tactic
collection, hidden potential combos, bestiary, areas, challenge records, future modes, cosmetics)
are evaluated in [`24a-additional-location-candidates.md`](24a-additional-location-candidates.md);
they are not part of the **360-game-location** V1 table.

## 12. World impact and decisions

### 12.1 Counts

| Model | Zones | Shared bosses | Zone bosses | Clears | Mind levels | Tactics thresholds | Crystals | Game total |
|---|---:|---:|---:|---:|---:|---:|---:|---:|
| Shared zone-5/6 bosses (adopted) | 102 | 3 | 136 | 17 | 50 | 10 | 42 | **360** |
| Per-character zone-5/6 bosses (rejected) | 102 | 51 | 136 | 17 | 50 | 10 | 42 | **408** |

The per-character zone-5/6 boss alternative is rejected; it is shown only as a count reference.
The seed total equals the game total (**360**): there is no bootstrap check, because the starting
character is configuration (`slot_data.starting_character`), not a location.

### 12.2 Region-model hints for #38

* One region per character, containing a linear `zone_1 → zone_6` chain and the clear event.
* The character's AP item gates entry to that region.
* A shared boss region with three checks; gate it on at least one character item (and Expert
  access under #20's design).
* Zones 5/6 and the Expert bosses need an Expert-access rule; do not hide them behind
  per-character heat unless #20 is not implemented.
* A save-level **mind region** with the 50-level raw ladder. The ten Progressive Mind Upgrade
  copies cap the effective attrs/slots/effects but do not gate the level checks; the first-run
  milestone opens the ladder.
* A save-level **crystal region** with 42 unlock checks; the matching crystal item gates
  usability. A character is not required.
* A save-level **tactics region** with the 10 thresholds (every 15 tactics up to 150); the player
  reaches them by collecting distinct tactics in runs. No character or item gate is needed for
  the collection itself.
* A **per-character zone-boss region** with 8 checks per character (2 bosses in each of zones
  1–4); each requires a run with that character that finishes the matching boss room. The pair in
  each zone is 50/50, so repeat runs are expected. This is separate from the shared zone-5/6
  boss region.
* The tactic-type region (7 checks per character) is documented in §17 but is not part of V1.
* The victory event is `clearedActors >= 3`, not a location; it is checked after the third
  clear check.

### 12.3 Decisions taken (2026-11-23, amended 2026-11-25)

1. **Boss model:** **shared** for the three zone-5/6 bosses — `bbee_boss_<BossId>`, 3 locations.
   The zone 1–4 bosses are a separate **per-character** family: 17 × 8 = 136 locations
   (`bbee_<actorId>_zoneboss_<BossId>`). With the 50 mind levels, 10 tactics checks, 136 zone
   bosses and 42 crystal unlocks V1 is **360** locations, and the seed total is also 360. The
   per-character zone-5/6 boss alternative (408) is rejected.
2. **Newbie clear:** the first-run `1000` clear **counts**. `tag=single` remains a possible
   world option, not the default.
3. **Special actors:** ICEY and The Prisoner are **included and verified** to start a normal
   Breed run (2026-11-25); the location table stays at 17 characters and #23 keeps them as
   randomized items.
4. **Susanoo phase:** the Master phase-5 kill is the primary source; the Expert phase-6
   `boss_suea_s` row is an alternate. Do not require a specific phase.
5. **Boss semantics:** any whitelisted boss room counts (Take-Mikazuchi is a `Boss` room), not
   only `FinalBoss`.
6. **Numeric ids / `slot_data`:** the world publishes `slot_data.location_ids` (numeric id →
   key, range 6300000–6400000); the plugin reverses it, validates every key it can emit and
   never guesses.
7. **Disconnected checks:** queue and re-send on reconnect; the AP server dedupes.
8. **Mind upgrades (V1):** **50** shared level locations, one **Progressive Mind Upgrade** item
   with **10 copies** (5 effective levels each). The raw game level can rise above 50 (live table:
   91 rows); the effective level is `min(rawLevel, 5 × copies, 50)` and gates the attrs/effects.
   Level locations fire on the raw level.
9. **Mind crystals (V1):** 42 crystal items **and** 42 per-crystal unlock locations. The item
   gates usability; the location fires on first acquisition.
10. **Crystal gating point:** gate use, not the game's unlock action; the game may show the
    crystal as unlocked but the mod must reject equip/effects until the item is received.
11. **Tactics collected (V1):** 10 shared thresholds, one every 15 tactics up to 150 — 15, 30, 45,
    60, 75, 90, 105, 120, 135, 150. Count only valid `BlessConf` ids in `blessSelect`; adoption
    sends all thresholds `<= current` once; the bulk `UnlockBless` path is excluded/adopted, not
    fired as N events. No `all` threshold in V1.
12. **Zone access (V1, 2026-11-25 review):** 5 shared progression items, `Zone 2 Access` …
    `Zone 6 Access`. Zone 1 is free. A run that would enter a zone without its item ends at the
    transition with a forced loss; a restored run in a locked zone ends at the next stage init.
    A Normal clear needs Zone 2–4 Access; 5–6 are for Master/Expert.
13. **Zone 1–4 boss checks (V1, 2026-11-25 review):** 17 characters × 8 bosses = 136 locations.
    Each zone has a 50/50 pair: Watcher/Sweeper (1), Sand Serpent/Tree of Origin (2), Defiling
    Eye/Arakune (3), Nan-Fire Bite/Oread (4). A check fires when that character's run finishes
    the matching boss room; the game's boss records are global, so the check is live-edge only.
    The tactic-type family (119 potential checks) was removed from V1 and is documented in §17.

### 12.4 Acceptance tests

1. Normal run with character A and Zones 2–4 Access: zones 1–4 + clear; no V1 boss checks.
2. Master run with A and Zone 5 Access: zone 5; Susanoo check; no zone 6.
3. Expert run with A and Zones 5–6 Access: zones 1–6; the Expert phase-6 boss checks the layout contains
   (Take-Mikazuchi and Izanami in the table-dump layout); clear; exactly one each.
4. Zone access: finish zone 1 without Zone 2 Access → zone-1 check sent, then forced loss at
   the transition; no zone-2 room, no clear. Receive Zone 2 Access → the next run enters zone 2.
   Repeat 3–6; a Normal run ends at zone 4 without needing Zone 5.
5. Zone access restore: restore a run in zone 3 without Zone 3 Access → forced loss at the next
   stage init; the save does not grant the zone.
6. Re-run any of the above: zero duplicate checks.
7. Death mid-run: no clear; already-finished zones/bosses still checked.
8. Manual quit: no clear.
9. Restore after the final reward: clear adopted once; no duplicate.
10. Reconnect after checks: `AllLocationsChecked` prevents re-send; queued checks sent.
11. Different character: shared bosses are not re-sent; that character's zones/clear are new.
12. Three distinct clears: victory after the third clear, clear location first, no duplicate
    `SetGoalAchieved`.
13. Disconnect during a check: queued, sent on reconnect, no duplicate.
14. Fresh save with 0 Progressive Mind Upgrades: effective mind level 0; no mind attrs/effects,
    but raw-level checks still fire (raw 3 → checks 1–3).
15. First Progressive Mind Upgrade + game mind level 3: effective 3; checks 1–3; attrs level 3.
16. Game mind level 10 with 1 item: effective 5; checks **1–10**; attrs level 5; slots with
    `unlockLevel > 5` locked.
17. Second Progressive Mind Upgrade: effective 10; level checks were already 1–10; attrs level 10.
18. Game mind level 50 with 10 items: all 50 checks; reload adoption sends the 1..50 prefix once.
19. Mind crystal: purchase a crystal in-game without its item → still shown unlocked, but not
    equippable, no effect, and `AP item required to equip` in the detail; receive the item →
    usable and the native description returns. The unlock location fires once. Pool mismatch
    (missing/extra crystal) is logged/blocked per §14.3.
20. Tactics: a new valid tactic crossing 15 sends `bbee_tactics_15`; a duplicate tactic does
    not change the count.
21. Tactics adoption: a save with 50 valid tactics sends 15/30/45 once; a new tactic at 51
    sends nothing until 60.
22. Tactics cap: reaching 150 valid tactics sends `bbee_tactics_150`; no check fires above 150
    and invalid `BlessConf` rows do not count.
23. Bulk `UnlockBless`: a collection filled in bulk is adopted as already-collected (no 298
    individual sends); the 10 thresholds are sent at most once.
24. Mind clamp: a save with `consciousInfo.level = 52` adopts `1..50` and never `51/52`,
    regardless of copies; copies only change the effective attrs/slots/effects.
25. Live valid set: the tactics count is computed from `BlessConf.All.filter(!invalid)` at
    runtime; a build with 297 valid rows still sends only the fixed thresholds it crosses.
26. Boss/clear adoption from the save: `bossRecordMap` keys are passed to `SceneStageBase.Get`
    as strings (never `parseInt`), `killedBosses`/`randomedBoss` do not create a check on their
    own, and `actorRecordMap` entries with `finishTimes == 0` do not adopt a clear.
27. Adoption preview sums: the POC's 2026-11-25 save reports 4 adoptable (tactics) + 3
    corroborated (1 boss + 2 clears) = 7 of the 162 game candidates that existed then; the
    expanded zone-boss/crystal/mind checks were not covered by that POC.
28. Zone boss: a run with character A finishes the zone-1 boss and the resolved `BossId` is
    Watcher `350601` → `bbee_A_zoneboss_350601` fires once; a second run that rolls Sweeper
    `355202` fires the other zone-1 check; repeat kills do not re-send.
29. Zone-boss adoption: restore a run whose current zone-1 boss room is already finished →
    the check is adopted once; after the run ends, the global `bossRecordMap` cannot prove which
    character killed it, so no check is derived from the save.
## 13. Evidence index

### 13.1 Local runtime table dump (not committed)

`BbEeRunPoc/tables_env0.json` (outside the repository) contains:

| Array | Rows | Used for |
|---|---:|---|
| `dungeons` | 4 | PC single/newbie `BreedDungeonConf`: `1000`/`1001` maxPhase 4, `1002` maxPhase 5, `1003` maxPhase 6; modes 1/1/2/4; tags newbie/single |
| `phases` | 19 | `BreedDungeonPhaseConf` themes per dungeon/phase; the phase-3 branches and phase-5 New Explore |
| `bossRooms` | 328 | `BreedDungeonRoomConf` boss/final-boss rows: `stageList`, `mustStageList`, `theme`, `stageIndex`, `roomType` |
| `bossStages` | 86 | `SceneStageBase` rows with `BossId`, `resolvedBossId`, `family`, `RelatedSceneName`, `Mode`, `loc`/`locFamily`; the V1 boss ids and stage markers |

The tactics count comes from a separate local extraction of the game's `data/xlsx/blessconf.ab`
(335 rows, 298 valid: 37 `invalid`; 198 single-series + 100 dual-series; series 1–8 = 29/28/29/29/
27/26/29/1 in the offline dump). The live 2026-11-25 build is **336 rows / 39 invalid / 297
valid**, with series 1–7 = 29/28/29/29/27/26/29 and **no valid Universal (8)** rows; dual-series
tactics are 100. The 10 thresholds (every 15 tactics up to 150) are project-chosen; `TaskConf`
(356 live rows) does not expose `SelectMdiffrentBless` (type 99) in this build. Neither table
dump is committed.

For the future tactic-type checks (not V1), `AchievementConf` has 7 live rows of type 91
(`GetP0SeriesBlessGeP1`), one per series 1–7, with the series' valid count as the second param;
`XlsxUtils.BlessesBySeries` maps only single-series tactics, while `AllBlessesBySeries` includes
duals under their first series. The V1 rule counts any used tactic whose `series` array contains
the type (duals toward both), per the 2026-11-25 owner decision.

### 13.1b Runtime adoption preview (POC, 2026-11-25)

`BbEeLocationReportPoc` (throwaway, outside the repository, removed after validation) read the
loaded save through `ModelPlayer`, `ClientCustomData` and `Xlsx` and printed the adoption
candidates. It made no writes and no network calls. The observed values and the rule changes are
in §15.7; the user confirmed the reported locations matched the save.

### 13.2 JS symbols

| Symbol | File |
|---|---|
| `BreedDungeonPhaseConf.Get`, `BreedDungeonConf.Get`, `BreedDungeonRoomConf.Get`, `SceneStageBase.Get` | `gen/xlsx.js`, `gen/pbdef.js` |
| `BattleBreedRun.RequestFinishStageData`, `FinishPhase`, `Quit`, `RestoreFromHalfWay` | `gameplay/battlebreedrun/battlebreedrun.js` |
| `BattleBreedRunBase.curPhaseInfo`, `currentPhase`, `currentRoomConf`, `actorId` | `gameplay/battlebreedrun/battlebreedrunbase.js` |
| `BattleBreedRunUtil.RequestSelectBlessReward`, `RequestEnterNextPhase` | `gameplay/battlebreedrun/battlebreedrunutil.js` |
| `ModelBreedDungeon.generatePhase`, `phaseFinished`, `phaseRewarded`, `finished`, `getBossId`, `UpdateBuffInfo` | `server/model/breeddungeon.js` |
| `ModelPlayer.UpdateDungeonBossRecord`, `RecordKilledBosses`, `UpdateDungeonActorRecord`, `InitDungeonMode` | `server/model/player.js` |
| `BattleUIFinish.GetModeUnlocked` | `window/battle/battleuifinish.js` |
| `HeatUtil.ModeOpen` | `gameplay/heat/heatutil.js` |
| `ConsciousLevelConf`, `ConsciousCrystalConf`, `ConsciousCrystalSlotConf`, `ConsciousCrystalPool`, `STConsciousCrystal` | `gen/pbdef.js`, `gen/xlsx.js` |
| `ModelPlayer.ConsciousLevelUp`, `ChangeConsciousCrystal`, `GetTargetConsciousCrystal`, `GetNewConsciousCrystal`, `ModifyCrystalSlot`, `GetConsciousLevelAttr`, `GetConsciousCrystalEffects`, `CheckCrystalStatus`, `InitCrystalTask` | `server/model/player.js` |
| `ConsciousLevelUp`, `ConsciousEquip`, `ConsciousGroup`, `ConsciousSlot`, `ConsciousUtil` | `window/conscious/*.js` |
| `ModelPlayer.UpdateBlessRecord`, `GetSelectedBless`, `UnlockBless`, `CheckBlessSeriesAch`; `blessSelect`, `seriesBlessCount`; `BlessConf` | `server/model/player.js`, `gen/pbdef.js` |
| `BattleBreed.UsedBlesses`, `MarkBlessUsed`, `IsBlessAlreadyUsed`; `blessUseCount`; `XlsxUtils.BlessesBySeries`, `MultiSeriesBlesses`, `AllBlessesBySeries`; `EBlessSeriesType` | `gameplay/battle/battlebase.js`, `server/module/xlsxutils.js`, `gen/pbdef.js` |
| `AchievementConf` type 91 rows (`GetP0SeriesBlessGeP1`) | `gen/pbdef.js` |
| `BlessCollection.CurCount`, `BlessTasks`, `validBlesses`, `RefreshProgress` | `window/blesscollection.js` |

### 13.3 Related discoveries and issues

| Topic | Reference |
|---|---|
| Mode gate / individual Breed | [`02-breed-mode-detection.md`](02-breed-mode-detection.md) |
| Zone signal / phase model / scrubbing | [`07-zone-completion.md`](07-zone-completion.md) |
| Boss signal / 3-boss whitelist | [`08-boss-defeat.md`](08-boss-defeat.md) |
| Clear signal / quit modes / adoption | [`09-run-completion.md`](09-run-completion.md) |
| Victory goal / double-send guard | [`10-victory-condition.md`](10-victory-condition.md) |
| AP state / item cursor (contrast) | [`17-item-receipt-idempotency.md`](17-item-receipt-idempotency.md) |
| AP client / threading | [`22-archipelago-client.md`](22-archipelago-client.md) |
| Difficulty max / progressive lowering | issue #20 |
| Region graph / access rules | issue #38 |
| Item list / mind item gating | issue #23 |
| Additional location candidates (series, combos, bestiary) | [`24a-additional-location-candidates.md`](24a-additional-location-candidates.md) |

## 14. Mind upgrades and mind crystals

The game calls this system **Conscious** (“mind” in the UI). It is **save-level, not
per-character**: `ModelPlayer.consciousInfo.level` is one number for the whole profile, and
`consciousCrystalPack.dict` is one crystal collection for the profile. **Both** the mind-level
part and the crystal part are V1 (2026-11-25 review): 50 mind levels, 10 progressive copies, 42
crystal items and 42 crystal unlock locations.

### 14.1 The game model

| Piece | Game state | Notes |
|---|---|---|
| Mind level | `ModelPlayer.consciousInfo.level`; `ConsciousLevelConf` rows `level`, `attr`, `cost`, `effects` | **91 rows in the live build** (2026-11-25); V1 uses a **50-level policy cap** (`min(raw, 5 × copies, 50)`). Level 1 is the base (`ModelPlayer.Login` sets it when 0). The **saved value can exceed 50** (observed 32 on 2026-11-25), so reads must clamp to 50. `ConsciousLevelUp(target)` requires `target == level + 1`, costs `ConsciousLevelConf.Get(level).cost`, then sets the level. Crystal slots still unlock only at 5/10/15/20/25/30. |
| Mind attrs | `ModelPlayer.GetConsciousLevelAttr()` returns `ConsciousLevelConf.Get(level).attr` | Applied to the run at `BreedDungeonEnter` / `ModelBreedDungeon` setup via `FesActorUtils.AddAttr`. |
| Crystal collection | `ModelPlayerNewConsciousCrystalPack.consciousCrystalPack.dict[id]` → `STConsciousCrystal {id, level, timestamp, new}` | A crystal has levels 1..3; `ConsciousCrystalConf` has a row per `(id, level, platform)`. |
| Crystal unlock | `GetTargetConsciousCrystal(id)` / `GetNewConsciousCrystal()` → `ChangeConsciousCrystal(id)` | `GetTargetConsciousCrystal` checks `ConsciousCrystalConf.Get(id, 1, platform).cost`, the crystal's task state, and the pool; `GetNewConsciousCrystal` spends fragments for a random unowned crystal from the pool. `ChangeConsciousCrystal` inserts the crystal at level 1. |
| Crystal upgrade | `ConsciousCrystalLevelUp(id, targetLevel)` | `ConsciousCrystalConf.Get(id, level, platform).cost`; level 2 costs **2** `ConsciousCrystalFrag` and level 3 costs **3** (maximum). The fragment currency is upgrade-only, not an unlock/level currency. |
| Crystal slots | `consciousInfo.slotCrystalMap`; `ConsciousCrystalSlotConf {id, unlockLevel}` | `ModifyCrystalSlot` rejects a crystal not owned and a slot whose `unlockLevel > consciousInfo.level`; it also prevents the same crystal in two slots. |
| Crystal effects | `GetConsciousCrystalEffects()`, `GetConsciousCrystalScore()` | Iterate equipped crystals and read `ConsciousCrystalConf.Get(id, level, platform).effects/score`. |
| Crystal pool | `ConsciousCrystalPool {poolId, crystalId, priority}`; `Misc.consciousMisc.poolId` (PC) / `mobilePoolId` | The pool defines which crystals exist for the platform; `GetAllCrystal` lists the pool sorted by priority. |

The client UI is `window/conscious/*` (`ConsciousLevelUp`, `ConsciousEquip`,
`ConsciousGroup`, `ConsciousSlot`); the client API wrappers are
`ClientApiConsciousLevelUp`, `ClientApiConsciousCrystalLevelUp`,
`ClientApiConsciousCrystal`, and `ClientApiConsciousModifyCrystalSlot`.

### 14.2 V1 mind-level locations and the progressive item

> **2026-11-29 annotation (#116).** The shipped catalog is **49 locations**, `2..50`: level 1
> is the save's start value (`ModelPlayer.Login` sets it) and never fires. The mod watcher and
> adoption send the raw prefix `2..min(rawLevel, 50)`. The table below keeps the historical
> `1..50` enumeration.

**Locations (50, historical; 49 shipped):**

```
bbee_mind_level_1
bbee_mind_level_2
...
bbee_mind_level_50
```

Display name: `Mind Upgrade — Level <n>`. Trigger: the **raw** mind level
`consciousInfo.level` reaches `n` (capped at 50). Persistence: AP state per seed+slot; the
game's `consciousInfo.level` is the adoption source. Dedupe: `n`; adoption sends the raw prefix
`1..min(rawLevel, 50)` once on login/reconnect.

**Effective level (what the game applies):**

```
effectiveMindLevel = min(consciousInfo.level, 5 × progressiveMindUpgradeItemsReceived, 50)
```

The `50` clamp is required: the live `ConsciousLevelConf` has **91** rows, but V1 only defines
50 level locations. The raw value can be 52 or 91; the location prefix stops at 50.

`progressiveMindUpgradeItemsReceived` is the applied count from the #17 `bbee_ap` item ledger
(the replay-safe count), not the raw `ReceivedItems` length and not a UI event counter. The same
ledger supplies the crystal-item set for the usability gate.

* 0 items → effective 0: no mind attrs/effects, but the raw-level checks still fire.
* 1 item → effective cap 5: attrs/slots/effects use levels 1–5.
* 2 items → effective cap 10.
* …
* 10 items → effective cap 50.

The item is one AP item name, **Progressive Mind Upgrade**, with **10 copies** (one copy is one
progressive step). It is `useful`/power, not required for the V1 victory (3 character clears).
Receiving the item does not grant levels by itself: the player still levels the mind in-game;
the item raises the **cap on what the game applies**. Raw leveling is in-game progression and
is what fires the checks.

**Implementation gate:**

* `ModelPlayer.GetConsciousLevelAttr()` must return the attrs for
  `min(level, 5 × items)`; with 0 items it returns an empty list (no mind attrs).
* `ConsciousCrystalSlotConf.unlockLevel` checks must use the effective level, not the raw
  `consciousInfo.level`; a slot above the cap stays locked. (The six slots unlock at
  5/10/15/20/25/30; levels 31–50 do not add slots.)
* The UI should show the effective cap next to the raw level (e.g. `15 / AP cap 10`) so the
  player understands why a level is not applying.
* The location watcher emits `mind_level_n` when the **raw** level crosses `n`, in order. The
  1 Hz poll on `DB.Player.Conscious.Value.level` plus the `ConsciousLevelUp` wrapper is the
  safety net. A copy arriving with a pre-leveled save changes the effective attrs/slots but
  does **not** resend level checks.
* Adoption: if the save is already at raw level 20, send `1..20` once even with 0 copies; the
  effective cap still limits attrs/slots/effects to 0.
* The save must be the per-AP-slot save from discovery 06. A shared game save across AP slots
  would let a high mind level adopt checks into another slot; save isolation is the guard, not
  the AP state.

### 14.3 Mind crystals (V1: 42 items + 39 locations)

> **2026-11-29 annotation (#115).** Crystals 24 (Straightforward), 33 (Plenty of Chances) and
> 45 (Mixture Replenishment) are granted by `CheckCrystalStatus` when the #86-forced NPC quests
> reach `Reward`, i.e. on the login after the bootstrap write. The grant is kept, but those
> three have **no location** (frozen exclusion set in the mod); the 42 items and the equip gate
> are unchanged. The shipped catalog therefore has 39 crystal locations.

The 2026-11-25 review brought the crystal system into V1. There is one item and one unlock
location per PC-pool crystal.

**Location keys and names:**

```
bbee_mind_crystal_<crystalId>
```

Display name: `Mind Crystal — <localized crystal name>` (use `ResourceUtil.GetName` /
`ConsciousCrystalConf` data; the key is the numeric `crystalId`). Trigger: the first acquisition
of `crystalId` (`HasConsciousCrystal(id)` false → true) through
`GetTargetConsciousCrystal`, `GetNewConsciousCrystal`, or the quest-reward path in
`CheckCrystalStatus`. A crystal level-up (1→2→3) is **not** a new location; only the unlock is.
Dedupe: `crystalId`; adoption sends every owned crystal once on login.

**Items and usability (V1 requirement):** one item per crystal,
`bbee_item_mind_crystal_<crystalId>`. The game may unlock/purchase a crystal in-game
(fragments, task, quest reward); the purchase remains **visibly unlocked** in the list. The
AP item only gates **equipping**, not the unlock action:

* `ModifyCrystalSlot` must reject an equipped crystal id whose item is not received with the
  message `AP item required to equip`.
* `Crystal.GetDesc` / `GetDescWithNextLevel` replace the detail text with
  `AP item required to equip` while the game owns the crystal but the AP item is missing; the
  native description returns when the item is received.
* The equip click is refused client-side before the server call, and the slot UI keeps the
  crystal visible as unlocked.
* `GetConsciousCrystalEffects` / `GetConsciousCrystalScore` must skip equipped crystals whose
  item is not received.
* Do not block `GetTargetConsciousCrystal` / `GetNewConsciousCrystal`: the user requirement is
  **usability**, so the gate is equip/effects, not the purchase action.

**Pool sanity:** the PC pool is `Misc.consciousMisc.poolId = 2`; the crystal list is 42
`ConsciousCrystalPool` rows for that pool joined to `ConsciousCrystalConf` rows with
`platform = 1`. The world and plugin use the same frozen list:

* every pool crystal has exactly one `mind_crystal` location and one crystal item;
* a save crystal outside the pool is logged and ignored (or blocked in strict mode);
* a missing pool crystal is a table/version mismatch, not silently skipped;
* a platform/pool change (mobile/console) is a separate table, not a merge.

**Count:** the live PC pool is **42** crystals (`2..56` minus
`1, 9, 11, 12, 19, 26, 27, 29, 30, 31, 32`); `ConsciousCrystalConf` has 53 PC ids × 3 levels and
the 11 conf-only ids get no item/location. The 42 locations are included in the 360 game total.
The data table is `docs/data/23-mind_crystals.csv`.

### 14.4 Open implementation questions for #23

1. One **Progressive Mind Upgrade** item with **10 copies** (recommended) vs ten distinct items.
2. Effective-cap gate for **effects** (recommended); the raw level may rise and remains the
   source for the 50 level checks. Hard-capping the level-up API is not used.
3. The live PC pool is frozen at **42**; the 11 conf-only ids are excluded. The localized crystal
   names are a runtime UI detail (`ConsciousCrystal_<id>`), not the AP item identity.
4. **Resolved 2026-11-27:** mind-level checks follow the raw level and do **not** require a
   progressive item. The copies are `useful` power (effective attrs/slots), not check access.
5. Display the raw level and the AP effective cap separately; do not block the in-game
   level-up. The raw level keeps firing checks even when the effective cap is lower.
6. Quest-reward crystals (`CheckCrystalStatus` grants them on login) and crystals obtained before
   the AP item: equip/effects are gated, and the unlock location is still sent once.
7. The 50 mind-level and 42 crystal checks are optional for the goal under `minimal`; under
   `full` they are reachable without mind copies (the level checks follow the raw level).

## 15. Tactics collected (V1)

The game's “Tactics” are the in-run blesses/strategies. The collection is persisted in the
save, has a first-class UI (`BlessCollection`), and is **save-global**, not per character. V1
adds 10 threshold checks, one every 15 tactics up to 150.

### 15.1 What the game stores

| Field | Meaning |
|---|---|
| `dungeonInfo.record.blessSelect` | map `blessId → highest quality`; a value `> 0` means the tactic has been collected |
| `dungeonInfo.record.seriesBlessCount` | per single-series counts; dual-series tactics increment `multiBlessCount` |
| `BlessConf` | the tactic table; `invalid` rows are hidden by the collection UI |
| `window/blesscollection.js` | `CurCount`, `validBlesses`, per-series tabs, `TotalProgress` |

The local table dump resolved the current PC table:

```
BlessConf rows          335
  invalid                37
  valid                 298
     single-series      198
     dual-series        100
  pvpInvalid            245 (a PvP flag, not a collection exclusion)
series distribution     1=29, 2=28, 3=29, 4=29, 5=27, 6=26, 7=29, 8=1
```

The collection count is therefore **298 valid tactics in this dump**, not 335 and not the raw
`blessSelect` key count if legacy/bulk keys exist. The 10 thresholds are fixed and independent
of the total; there is no `all` threshold.

**Runtime check (POC, 2026-11-25):** the live build's `BlessConf.All.filter(r => !r.invalid)`
returned **297** valid rows, not 298. One row differs from the offline extraction (which row is
not identified; the extraction may be one build/one platform behind). The ladder is unaffected —
the thresholds are fixed and capped at 150 — but the implementation must count the **live**
valid set, never a constant copied from the dump. (The tested save had 73 `blessSelect` keys, all
valid and all `> 0`, so the two extra filters changed nothing there.)

The **run-level** owned set (`STBreedDungeon.actorInfo.fesActor.blesses`) is a different object
and has no length check anywhere in the add/select path; there is no owned-tactics cap to raise
([Discovery 45](45-tactic-limit.md)).

### 15.2 V1 locations

| Key | Display name | Trigger |
|---|---|---|
| `bbee_tactics_15` | Tactics Collected — 15 | 15 valid tactics |
| `bbee_tactics_30` | Tactics Collected — 30 | 30 valid tactics |
| `bbee_tactics_45` | Tactics Collected — 45 | 45 valid tactics |
| `bbee_tactics_60` | Tactics Collected — 60 | 60 valid tactics |
| `bbee_tactics_75` | Tactics Collected — 75 | 75 valid tactics |
| `bbee_tactics_90` | Tactics Collected — 90 | 90 valid tactics |
| `bbee_tactics_105` | Tactics Collected — 105 | 105 valid tactics |
| `bbee_tactics_120` | Tactics Collected — 120 | 120 valid tactics |
| `bbee_tactics_135` | Tactics Collected — 135 | 135 valid tactics |
| `bbee_tactics_150` | Tactics Collected — 150 | 150 valid tactics |

The thresholds are fixed 15-step integers so the keys survive a game update that adds or
invalidates tactics. The last V1 check is 150; tactics beyond 150 do not add checks. The count
selector is `validIds.filter(id => blessSelect[id] > 0).length`, not
`Object.keys(blessSelect).length`.

### 15.3 Trigger, persistence and adoption

* Primary hook: wrap `ModelPlayer.UpdateBlessRecord(blesses, actorId)` (the server method called
  by `selectBless` and `BreedDungeonBalance`). It increments the collection only when a selected
  tactic id is not already present at that quality.
* Fallback: a 1 Hz poll of `DB.Player.BreedDungeon.Value.record.blessSelect` and the valid-id
  set. The `BlessCollection` UI computes the same count.
* Persistence: the game save; AP state per seed+slot for the checks. Never write a separate
  location ledger.
* Dedupe: threshold `n`; the count is monotonic (new ids only).
* Adoption: on login, send every threshold `<= current valid count` once. A save with 50 valid
  tactics sends 15/30/45; a new tactic at 51 sends nothing until 60.
* Save isolation: use the per-AP-slot save from discovery 06; a shared save would adopt the
  collection into every slot.

### 15.4 Pitfalls

* **`UnlockBless()`**: this server method fills **every** missing `BlessConf` key (including
  invalid rows) with a random 3/4. It is a bulk/GM/story path. If it is reachable, the
  collection completes instantly; the AP layer should either exclude it or treat the result as
  adoption (send the thresholds once), not as N new tactic events. Verify its call sites before
  enabling the checks.
* **Invalid rows**: `BlessConf.invalid` rows are not shown by `BlessCollection`; they must not
  count toward the 298. The raw `blessSelect` key count can include them after `UnlockBless`.
* **Quality 0 / legacy keys**: a key with quality 0 is not collected; count only `> 0`.
* **Dual-series tactics**: `seriesBlessCount` only counts single-series tactics; dual tactics
  increment `multiBlessCount`. The **total** count includes both (198 + 100 = 298), so the
  total thresholds are unaffected. A future per-series mode must define dual handling.
* **`BlessCollection.CurCount`** uses the raw key count; the AP check uses the valid-id
  intersection. Do not copy the UI count blindly.
* **New tactics / `invalid` changes**: the fixed 15-step thresholds up to 150 remain stable; a
  table version bump is only required if a new threshold above 150 is added.

### 15.5 Why not per-character or per-tactic

* `blessSelect` is save-global; the game does not store “character X collected tactic Y”. A
  per-character version would need a new mod-side table and would diverge from the game.
* One location per tactic would be 298 checks, duplicate the game's collection UI, and overlap
  the 10 thresholds. The threshold model is compact and readable.
* Per-series completion is a separate candidate (discovery 24a §3); it is not part of this V1
  addition.

### 15.6 Open data / verification

* The current `TaskConf` dump did not expose rows of type `SelectMdiffrentBless` (99); the 10
  thresholds (every 15 tactics up to 150) are therefore project-chosen, not copied from the
  game's task table. If a later dump finds the game's collection tasks, compare their
  `maxProgress` values and version the table if they should replace the fixed set.
* Verify `UnlockBless` call sites on PC (GM/story/console); decide exclude vs adopt.
* Verify the `blessSelect` update is visible in `DB.Player.BreedDungeon` at the selection edge
  or only after the change pack; the hook is primary, the poll is fallback.
* Re-dump `BlessConf` after a game update; confirm valid count and series distribution.

### 15.7 Runtime validation — adoption preview POC (2026-11-25)

A throwaway read-only plugin (`BbEeLocationReportPoc`, removed after the test) read the user's
live save through the game's own JS models and printed the keys adoption would send. It never
wrote the save, mutated a model or connected to a server.

**Observed save:**

| Value | Result |
|---|---|
| Owned actors | 7 (`100301`, `100401`, `101401`, `102201`, `102801`, `103401`, `103501`) |
| `BlessConf.All` valid rows | **297** (the offline extraction said 298; see §15.1) |
| `blessSelect` keys / valid collected | 73 / 73 (no invalid or quality-0 keys) |
| Tactics thresholds crossed | `15`, `30`, `45`, `60` → 4 keys |
| `bbee_ap` ledger | **absent** |
| `consciousInfo.level` | **32** (above the V1 30 cap; the live table has 91 rows) |
| Progressive mind copies / effective level | 0 / 0; raw 32 → 32 raw-level keys (effective effects 0) |
| `bossRecordMap` | 15 stage-key strings, 11 distinct `BossId`s |
| V1 bosses corroborated | **1** (`503301` Susanoo, via `Stage05/boss_suea` and `Stage05/boss_sueam`) |
| `killedBosses` themes | 0 (empty) |
| `randomedBoss` V1 encounters | 1 (`503301`) |
| `actorRecordMap` | 4 actors: `100301:2`, `100401:0`, `103401:2`, `103501:0` |
| Clear keys corroborated | 2 (`bbee_100301_clear`, `bbee_103401_clear`) |
| Zone keys | 0 (no per-zone save record) |
| Candidates | 4 adoptable + 3 corroborated = 7 of the 162 game locations that existed then (before the 2026-11-25 expansions) |

**Findings that change or sharpen the implementation rules:**

1. **Tactics: count the live valid set.** 297 at runtime vs 298 in the dump. Fixed thresholds are
   unaffected, but adoption/watchers must not hard-code 298, and a threshold count check must be
   computed from `BlessConf.All`. The 15-step boundary is confirmed: 73 collected stops at 60.
2. **Mind: clamp the raw prefix to 50 (V1 cap).** `consciousInfo.level` was **32**, so the raw
   value can exceed the old 30 policy; the live table has 91 rows. The raw prefix is
   `min(raw, 50)`; the effective value `min(raw, 5 × copies, 50)` is only for attrs/slots/effects.
   The 2026-11-27 correction means a save at raw 32 with 0 copies adopts `1..32` (not zero
   checks) while the game applies no mind attrs.
3. **Bosses: the record map key is a stage-key string.** `bossRecordMap` /
   `dungeonBossRecordMap[dungeonId].map` are keyed by `Stage05/boss_suea`, not by an integer.
   `parseInt` + `SceneStageBase.Get` silently yields `NaN`. Pass the raw key and follow
   `RelatedSceneName`; variants resolving to the same `BossId` are one location (confirmed by
   `boss_suea`/`boss_sueam` → `503301`).
4. **Bosses: `killedBosses` alone is not enough.** The tested save had 15 `bossRecordMap` entries
   but an empty `killedBosses`, and only the record maps corroborated Susanoo. `randomedBoss`
   proves an encounter, not a kill. Adoption should use `bossRecordMap` +
   `dungeonBossRecordMap`, and treat `killedBosses`/`randomedBoss` as extra hints only.
5. **Clears: use `finishTimes > 0`, not key presence.** `actorRecordMap` contained actors with
   `finishTimes == 0` (a record is created on attempt), so a key-presence check would over-adopt
   clears. This is corroboration only; the real clear is the winning-quit edge.
6. **Zones remain non-adoptable.** The save had run data and clears but no per-zone record, as
   designed; zone checks can only come from the live phase edge.

**Not verified by the POC:** Take-Mikazuchi/Izanami kills (none on this save), a non-empty
`bbee_ap` ledger, a live tactics selection crossing a threshold, the `UnlockBless` path, and the
Expert phase-6 records (`dungeonBossRecordMap` had 2 dungeon keys but no V1 boss). The POC's
first run also showed the `NaN` boss-key bug above; the fixed build validated the resolution.

## 16. Zone 1–4 boss locations (V1, 2026-11-25 review)

Each of zones 1–4 has **two possible bosses**, chosen 50/50 per run. A character can therefore
check up to 8 boss locations (4 zones × 2 bosses); the other 8 need repeat runs. The pair is the
same content for every character; the location is **per character** because the check is bound to
the run's `actorId`.

### 16.1 The eight bosses

| Zone | Boss | `BossId` | Stage key(s) | Other boss in the zone |
|---:|---|---:|---|---|
| 1 | Watcher | `350601` | `Stage01/boss_mountain` (`m_`/`s_`/`twin` variants) | Sweeper `355202` |
| 1 | Sweeper | `355202` | `Stage01/boss_drill` (`m_`/`s_`/`twin` variants) | Watcher `350601` |
| 2 | Sand Serpent | `353101` | `Stage03/boss_gss` / `113_bossgss` (resolves to `boss_gss`) | Tree of Origin `353001` |
| 2 | Tree of Origin | `353001` | `Stage03/boss_bigtree` (`m_`/`s_`/`twin` variants) | Sand Serpent `353101` |
| 3 | Defiling Eye | `351601` | `Stage02/boss_ar02` (`m_`/`s_`/`twin` variants) | Arakune `352101` |
| 3 | Arakune | `352101` | `Stage02/boss_arboss2` (`m_`/`s_`/`twin` variants) | Defiling Eye `351601` |
| 4 | Nan-Fire Bite | `356801` | `Stage04/boss_nanfire` (`m_`/`s_`/`twin` variants) | Oread `356201` |
| 4 | Oread | `356201` | `Stage04/boss_ore` (`m_`/`s_`/`twin` variants) | Nan-Fire Bite `356801` |

The pair per phase is in `BreedDungeonRoomConf` (`roomType = Boss`, `stageList` has the two
candidates). The same content is used across Normal/Master/Expert; the `m_`/`s_` stage variants
resolve to the same `BossId` through `SceneStageBase.RelatedSceneName` / the shared id. The wiki
confirms the 50/50 pairs: Stage 1 Watcher/Sweeper, Stage 2 Sand Serpent/Tree of Origin, Stage 3
Defiling Eye/Arakune, Stage 4 Nan-Fire Bite/Oread. The frozen table is
[`docs/data/24-zone_bosses.csv`](../data/24-zone_bosses.csv).

### 16.2 Location keys and trigger

| Field | Value |
|---|---|
| Canonical key | `bbee_<actorId>_zoneboss_<BossId>` |
| Display name | `<Character> — Zone <n>: <BossName>` |
| Character | the run's `actorId` |
| Trigger | the current room is `finished`, `roomType = Boss (6)`, `phaseIndex` is 1–4, and the resolved `BossId` is in the 8-boss whitelist; the `BossId` determines the zone (cross-check `phaseIndex`) |
| Persistence | AP state per seed+slot + session set; the game's `bossRecordMap`/`dungeonBossRecordMap` are **global**, not per character |
| Dedupe | `(actorId, BossId)`; a repeat kill or another difficulty is ignored |
| Adoption | only while the run still exists: on restore, if the current zone's boss room is already finished, send once. After the run ends there is no per-character boss record, so the location is live-edge only |

The 17 × 8 = **136** keys are included in the 360 game locations. Bosses encountered in the zone-5
bonus pool (Floating Mind, Nan-01, previous-stage bosses) do **not** count; the trigger requires
`phaseIndex` 1–4 and the zone's `Boss` room.

### 16.3 Hook and pitfalls

* Primary hook: `BattleBreedRun.prototype.RequestFinishStageData` post-await (and
  `RequestSelectBlessReward` for the reward-gated last room). Read
  `curPhaseInfo.rooms[curPhaseInfo.currentStageIndex - 1]`; require `room.finished`,
  `room.roomType == 6`, and `curPhaseInfo.phaseIndex` 1–4.
* Resolve `BossId` with `SceneStageBase.Get(room.stageIdx)`; **pass the raw stage-key string**,
  never `parseInt` (the save maps are keyed by `Stage05/boss_suea`-style strings; discovery 24
  §4.3 POC).
* Keep the 8-id whitelist; do not treat every `Boss` room as a location (Reki, Nine, the zone-5
  bonus pool and the twin/co-op variants are excluded by the mode/phase gate).
* The game's `bossRecordMap` is global and cannot prove which character killed the boss. Do not
  adopt per-character checks from it; only the live run's `actorId` + finished room is valid.
* Repeat kills in later runs are ignored by `(actorId, BossId)`; a different difficulty is the
  same location.
* A failed/retried boss does not set `finished`; the successful kill is the first edge.

## 17. Tactic-type checks (documented, not V1)

> **Not part of V1** (owner review 2026-11-25: replaced by the zone-boss family in §16). Kept
> here because the data and the design are reusable for a future version.

A per-character check for “use 5 different tactics of the same type”. This would be separate from
the save-level collection thresholds in §15: it is **run-level** and **character-bound**.

### 17.1 The seven types

The live `BlessConf` has 7 valid single-series types. `EBlessSeriesType` also defines
`Universal = 8` and `Dual = 9`, but `Dual` is a property of dual-series rows, not a type, and the
live table has **no valid Universal tactics**.

| series | Type | Valid single-series tactics | Valid tactics including duals |
|---:|---|---:|---:|
| 1 | Fire | 29 | 56 |
| 2 | Ice | 28 | 56 |
| 3 | Electricity | 29 | 62 |
| 4 | Toxin | 29 | 52 |
| 5 | Umbra | 27 | 58 |
| 6 | Light | 26 | 57 |
| 7 | Blade | 29 | 56 |

`BlessConf` rows have a `series` array: length 1 for single-series, length 2 for dual-series
(the game's `BlessesBySeries` maps only singles; `AllBlessesBySeries` maps by the first series).
The proposed rule counts **any** used tactic whose `series` contains the type, so a dual
Fire/Blade tactic counts toward both Fire and Blade.

### 17.2 Location keys and trigger (if implemented later)

| Field | Value |
|---|---|
| Canonical key | `bbee_<actorId>_tactics_<series>`, series = 1..7 |
| Display name | `<Character> — 5 <Type> Tactics` (Fire, Ice, …, Blade) |
| Character | the run's `actorId` |
| Trigger | in a single run, **5 distinct used tactics** whose `BlessConf.series` contains the type; `blessUseCount` (a map `tacticId → 1`) is set from `BattleBreed.UsedBlesses` at each room finish (and persisted in the dungeon's `actorInfo`) |
| Persistence | AP state per seed+slot + session set; `blessUseCount` is run-state corroboration/adoption only |
| Dedupe | `(actorId, series)`; a second run is ignored |
| Adoption | only while the run still exists; after the run ends the per-run map is gone |

The would-be total is 17 × 7 = **119** checks. The trigger is a **used** tactic (the game's
`MarkBlessUsed`/`UsedBlesses`), not merely a selected reward.

### 17.3 Hook and pitfalls

* Primary hook: `BreedDungeonRoomFinish` / `ModelBreedDungeon.BreedDungeonRoomFinish` after the
  request carries `blessUseCount`, or the `UpdateBuffInfo` boundary.
* Fallback: a 1 Hz poll of `run.enterData.dungeon.actorInfo.blessUseCount` while
  `BattleBreedRun.SilentInstance` exists.
* The map is a set (`id → 1`); count distinct ids, not activations.
* Duals count toward each series they contain, if the future mode keeps the owner decision.
* Only individual Breed counts; team/co-op, Explore, Boss Rush, Challenge and other modes are
  rejected by the mode gate.
* The selected reward list (`selectedBlesses`) is **not** the source; use `blessUseCount`.
* The run's `blessUseCount` is per run and cleared with the dungeon; do not adopt from
  `dungeonInfo.record.blessSelect` (save-global collection, a different concept).
* There is no owned/equipped tactic cap in this path: `AddBless` pushes unconditionally and
  the reward handler validates only the index and the card lock
  ([Discovery 45](45-tactic-limit.md)). The tactic offer/selection model that a hook would
  wrap is in [Discovery 44 §1](44-tactic-rarity.md#1-screen-and-model).
