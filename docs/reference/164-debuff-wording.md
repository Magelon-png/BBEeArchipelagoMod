# Trap wording: curse → debuff (#164)

> Issue: [#164](https://github.com/Magelon-png/BBEeArchipelagoMod/issues/164).
> Terminology contract: [`LEXICON.md`](../../LEXICON.md).

## Change

The player-facing word **curse** is replaced by **debuff** in the trap display names and
trap copy. Item keys and numeric ids do not change (the retired zone trap is #159).

| Before | After |
|---|---|
| `Trap: Short Curse` | `Trap: Short Debuff` |
| `Trap: Run Curse` | `Trap: Run Debuff` |
| `Trap: Zone Curse` | **retired** by #159 (nothing to rename) |
| `Trap: Curse Burst` (draft) | `Trap: Debuff Burst` |

`LEXICON.md` now maps the trap design term `curse` → **debuff** and records that
**Curse to Boon** (Mind Crystal 43) is a game-provided name and the explicit exception.

## Explicitly unchanged

- `Curse to Boon` in `docs/data/23-mind_crystals.csv`,
  `docs/data/24-location_catalog.csv`, `worlds/bbee/data.py`, the fixtures and every doc
  that quotes the crystal name.
- The internal keys `bbee_item_trap_short`, `bbee_item_trap_run`,
  `bbee_item_trap_zone` and `bbee_item_trap_burst`, and their numeric ids.
- Historical discovery documents (`13-traps.md`, `23-archipelago-items.md`).

## Guards

- `worlds/bbee/test/test_catalog.py::TrapNameDebuffTest` rejects `curse` in any active
  trap name and pins `Curse to Boon`.
- The catalog, fixture and UI-string name guards already apply to the regenerated data.

## Files

- `docs/data/23-item_catalog.csv`, `worlds/bbee/data.py` (regenerated)
- `docs/reference/79-traps.md`, `docs/guides/playing.md` (no occurrences),
  `worlds/bbee/docs/en_BlazBlue Entropy Effect.md` (trap table and "What do traps do?")
- `LEXICON.md`, both CHANGELOGs

## Migration

Old YAML names no longer resolve; use the **Debuff** names. Ids and keys still map, so an
existing save is unaffected.
