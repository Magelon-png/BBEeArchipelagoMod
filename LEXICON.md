# Lexicon — internal names and user-facing names

This file is the terminology contract for **player-facing text**. It exists because the
game's code and data use internal names that are not the names shown in the English UI.

## How to use it

- **Player-facing surfaces** use the user-facing name: the player YAML/template, option
  descriptions, in-game UI strings, dialogs/toasts, README/user guides, error messages
  shown to players, and issue/PR summaries aimed at players.
- **Internal-only surfaces** may keep the internal name: code identifiers, AP numeric
  ids and keys, data-table columns, debug logs, historical discovery documents.
- If both names must appear, put the user-facing name first and the internal name in
  parentheses, for example: **Advanced** (internal `Master`).
- If a term is missing from the confirmed table, **do not invent a translation**. Ask the
  owner or check the game's English UI and add it here.

## Confirmed mappings

| Internal / design name | User-facing English | Notes |
|---|---|---|
| `Master` (`EBreedDungeonMode.Master`, `modeId=2`) | **Advanced** | The game's English UI name. |
| `Expert` (`EBreedDungeonMode.Expert`, `modeId=4`) | **Extreme** | The game's English UI name. Extreme is unlocked by clearing an Advanced run with at least 50 heat. |
| `Normal` (`EBreedDungeonMode.Normal`, `modeId=1`) | **Normal** | Same name in the UI. |
| individual Breed mode (`BattleBreed`, `BattleBreedRun`) | **Mind Training session** | The game's English UI name (owner-confirmed 2026-11-30). Use for the run/session concept; `Breed` stays an internal name. |
| `curse` (trap design term) | **debuff** | The game's own debuff-pool terminology (#164). The game-provided Mind Crystal name **Curse to Boon** is the explicit exception and is never renamed. |

Do **not** use `Master` or `Expert` in the player template or user-facing docs. The
generated-template test rejects them. Do not use `Breed` / `Breed run` on a player-facing
surface either: write **Mind Training session**. The same test rejects `Breed` in the
template.

## Project terms without a verified English UI mapping

These are safe in internal/reference documentation. Check the game's English UI before
using them in a player-facing surface, and update this table with the verified name.

| Project / internal term | Current usage | Status |
|---|---|---|
| `zone` / `phaseIndex` (run depth 1..6) | zones 1–6, `Zone N Access` | project/AP term; game UI name not verified |
| heat level / `progressive_entropy` (formerly `forced_max`) | Entropy, progressive entropy | the game's data calls `baseInfo.heat` the "Entropy/heat level" (Extreme rows read "Entropy ≥ 15"); `forced_max` is the retired draft name and belongs only in historical notes |
| `consciousInfo.level` / "Conscious" | Mind, mind levels, Progressive Mind Upgrade | mod/project term; game UI name not verified |
| `ConsciousCrystalPool` / mind crystal | Mind Crystal | project term; game UI name not verified |
| `blessSelect` / `BlessConf` | Tactics, tactics thresholds | project term; game UI name not verified |
| `BlessConf.quality` (1..4) | tactic rarity | project term for the card rarity axis (Discovery 44 §3.1); the game shows a badge, not a label |
| `RebornMax` / `ExtraRebornMax` / `RebornRemain` | Reborn Life | the AP item name proposed in #160; the game's English UI label is not yet verified (Discovery 43 §10) |
| `BaseActorPotentialConf` / potential line | Potential | project term; game UI name not verified |
| `EBreedDungeonResType.Coin` | Exchange Points (EP) | confirmed in discovery 23 |
| `EAttrType.HealthFlaskCount` / health flask | Repair Kit | run healing charge; the filler item is `Filler: Repair Kit`; game UI name not re-verified |
| `EResourceType.Currency` id `1` | AP (Mind Upgrade currency) | game UI name not re-verified for V1; use "AP" in item names and effect text |
| `EResourceType.ConsciousCrystalFrag` | Fragmented Mind (Mind Crystal upgrade currency) | matches the V1 item name `Filler: Fragmented Mind` |
| `debuffPool 1` / `BreedDungeonSanBuff` | Trap / debuff effect | project term; UI effect names come from the game's localization |

## Rules for this repository

1. New player-facing option docstrings and template comments must use the confirmed
   user-facing names.
2. New user-facing docs should link to this file rather than restating a private mapping.
3. Historical discovery documents may keep internal names; do not rewrite them just to
   change terminology.
4. AP ids, keys and data-table names are stable contracts; never rename them for a
   localization change.
