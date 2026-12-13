# AP world difficulty model (#57, #126)

> Issue: [#57](https://github.com/Magelon-png/BBEeArchipelagoMod/issues/57).
> Scope revision: [#87](https://github.com/Magelon-png/BBEeArchipelagoMod/issues/87)
> (`native_heat` retired; 2.0.0 ships `normal`).
> 2.1.0 value: [#126](https://github.com/Magelon-png/BBEeArchipelagoMod/issues/126)
> (world) and [#108](https://github.com/Magelon-png/BBEeArchipelagoMod/issues/108)
> (mod runtime).
>
> **Naming:** `progressive_entropy` is the 2.1.0 model value. It is the same design
> previously drafted as `forced_max`; the rename is name-only. Historical discovery
> documents and old CHANGELOG entries keep the old name.
> Status: 2.1.0 model, 2.2.0 Progressive Entropy Reduction and the 3.0.0 optional mode
> ladder (`difficulty_unlocks`) implemented and verified against Archipelago **0.6.8**.
>
> Sibling documents: [options/starting character](51-apworld-options.md),
> [regions/rules](52-apworld-regions.md), [`slot_data`](63-slot-data.md),
> [Normal/Advanced/Extreme availability](87-difficulty-lock.md),
> [progressive Entropy runtime](108-progressive-entropy.md),
> [packaging](61-apworld-packaging.md).
>
> Design references: [discovery 20 §4/§8](../discovery/20-difficulty-model.md),
> [discovery 38 §2.4/§4.3/§6/§7.1](../discovery/38-archipelago-regions.md),
> [discovery 37 §5.4](../discovery/37-universal-tracker.md).

## 1. Scope history

Issue #57 originally specified `difficulty_model: native_heat | forced_max`; the second
value is now `progressive_entropy`. The two values switched how Advanced and Extreme
became available in logic.

That scope was revised by [#87](https://github.com/Magelon-png/BBEeArchipelagoMod/issues/87)
(2026-11-27). The 2.0.0 release shipped one model, `normal`: Normal, Advanced and
Extreme are available from the start, so zones 5 and 6 need only their fourth and fifth
progressive zone copies plus the existing crystal/mind budget, with no difficulty gate.
`native_heat` is retired and is not a valid value anywhere. `progressive_entropy` was
reserved for 2.1.0 and rejected by the 2.0.0 world, player template and `slot_data`
validator.

[#126](https://github.com/Magelon-png/BBEeArchipelagoMod/issues/126) ships the 2.1.0
value. Its **locations and access rules are identical to `normal`**; since #170 the item
pool differs by the regulator copies (a `normal` seed places 0, a `progressive_entropy`
seed places the derived count), so the trap/filler split and the spheres shift slightly.
The value is a published contract so the mod knows to apply the progressive Entropy setup
(#108), and Universal Tracker can restore it. A 2.0.0 world or client still rejects the
value; the apworld and the mod ship together in 2.1.0.

Why `native_heat` was removed:

| Original model | Why it left the option surface |
|---|---|
| `native_heat` | Its zones 5/6 rules were conservative *game-state* proxies ("Advanced after a run record", "Extreme after a clear"). Universal Tracker sees items, not heat state, so the proxies were untrackable ([discovery 37 §5.4](../discovery/37-universal-tracker.md)), and the player can open Advanced/Extreme by normal play, which the proxy never proved. |
| `progressive_entropy` (drafted as `forced_max`) | Its meaning is *runtime setup*: the shared Progressive Entropy Reduction floor for **both Advanced and Extreme** (`max(0, starting_minimum_entropy − step × copies)`; default 100 at 0 copies, 90, 80, … 0 at 10; the discovery's 50 Advanced budget and 97/98 sum were corrected by the owner on 2026-12-01), Extreme as the **new-save** default (an existing save keeps its saved unlocked mode, #158) and a guarded heat menu. That is mod work, first reproduced the terminal preset-stuck defect, and moved to 2.1.0/2.2.0 ([#108](https://github.com/Magelon-png/BBEeArchipelagoMod/issues/108)). |

The decision that makes the simplification safe is that **the goal never needs a
difficulty gate**: the default victory is three distinct clears, and any character clears a Normal
run at zone 4 with `Progressive Zone Access` copies + the zone-4 crystal/mind budget.
Advanced and Extreme only own optional content (zones 5/6, the three shared bosses), so
*making them always available* is strictly more permissive than the old proxies and
cannot strand a location.

| Model | Status | Zones 5/6 rule |
|---|---|---|
| `native_heat` | retired — rejected | none (the value is rejected, no rule exists) |
| `normal` | **shipped** (2.0.0) | progressive zone copy + zone-4 crystal/mind budget; difficulty part always true |
| `progressive_entropy` | **shipped** (2.1.0) | identical to `normal` in logic; adds the mod-side runtime setup |

## 2. Acceptance mapping

The left column restates the original #57 acceptance from the pre-revision design
(discovery 38 §2.4, §4.3, §6, §7.1). The right column is the current evidence.

| Original #57 acceptance (pre-#87) | Current evidence | Status |
|---|---|---|
| `difficulty_model` exposes `native_heat` and `progressive_entropy` | `DifficultyModel` exposes `normal` (1) and `progressive_entropy` (2), and defaults to `normal`. `from_text`/`from_any` raise `KeyError` for `native_heat`, the never-shipped `forced_max`, and the retired numeric slots 0 and 3. | **superseded** (`native_heat` retired; `progressive_entropy` shipped in 2.1.0) |
| `native_heat`: zone 5 reachable after the post-first-run proxy, zone 6 after the post-clear proxy | The value does not exist; no rule consults a run/clear milestone for zones 5/6. | **obsolete** |
| `progressive_entropy`: zones 5/6 and the shared bosses reachable with their access items and no run/clear proxy | `can_use_extreme` always returns `True`; `can_use_advanced` returns `True` unless `difficulty_unlocks` is on. The progressive zone copies + 20 crystals + 4 Progressive Mind Upgrade copies reach zone 5, Susanoo, and the fifth copy reaches zone 6 and Extreme Bosses. The zone 5/6 entrance rules evaluate `True` with both milestone events explicitly uncollected. With `difficulty_unlocks` on and no Advanced Mode item, Susanoo is reached from zone 6 (the Extreme phase-6 route) instead of the Advanced phase-5 route (`test_rules.py::ModeLadderRulesTest`). | **met** |
| `slot_data.options.difficulty_model` published for the mod and Universal Tracker | `build_slot_data` publishes the chosen key; `validate_slot_data` accepts `normal` and `progressive_entropy` and rejects `native_heat`/`forced_max`; `restore_slot_data` round-trips both (UT path). | **met** |
| No logic-gating difficulty item by default | 2.2.0 adds exactly one `progression` Progressive Entropy Reduction (a configured copy count, `6207001`); no location or goal depends on it. 3.0.0's two `progression` unlock items exist but are absent from the pool unless `difficulty_unlocks` is on. | **met (3.0.0)** |
| `accessibility` defaults to `full` | `BBeeAccessibility.default == Accessibility.option_full` (key `full`); the owner switched the default from `minimal` on 2026-11-29. | **met** |
| The player template explains the model without internal jargon | `TemplateYamlTest` and `test_player_text.py` assert the `difficulty_model` block lists Advanced/Extreme "from the start", names both values, never `native_heat`/`forced_max`, and the whole file contains neither internal `Master` nor `Expert`. | **met** |
| The model is trackable and the region graph is unchanged by it | One `slot_data` string drives the mod and UT; the graph, ids and goal are identical for every model. `test_generation.py::test_difficulty_model_is_logic_neutral` compares locations, pool, spheres and placements for both values at N=17/15/13. | **met** |
| Generation equivalence on the 2.0.0 baseline | A `normal` and a `progressive_entropy` seed with the same options produce the same 356/326/296 locations and access rules. They differ only in the regulator placement: `normal` places 0 and `progressive_entropy` places the derived count (10 for 100/10), with the freed slots filled by traps/filler (#170). Both keep zero unreachable locations under `full`. The 3.0.0 `difficulty_unlocks` seed is covered separately for reachability. | **met** |

Tests: [`worlds/bbee/test/test_difficulty.py`](../../worlds/bbee/test/test_difficulty.py)
(option surface, `slot_data` contract, no-difficulty-items rule, defaults, zone 5/6
reachability), plus `test_generation.py`, `test_options.py`, `test_slot_data.py`,
`test_universal_tracker.py`, `test_player_text.py` and `test_packaging.py`.

## 3. Option and `slot_data` contract

```python
class DifficultyModel(Choice):
    display_name = "Difficulty Model"
    option_normal = 1
    option_progressive_entropy = 2
    default = option_normal
```

| Surface | Value |
|---|---|
| YAML key / template | `difficulty_model`: `normal: 50`, `progressive_entropy: 0` (default `normal`) |
| `DifficultyModel.options` | `{"normal": 1, "progressive_entropy": 2}` |
| `DifficultyModel.name_lookup` | `{1: "normal", 2: "progressive_entropy"}` |
| `slot_data.options.difficulty_model` | `"normal"` or `"progressive_entropy"` (str) |
| `slot_data.DIFFICULTY_MODEL_KEYS` | `frozenset({"normal", "progressive_entropy"})` |
| Validation failure mode | `SlotDataError("options.difficulty_model: unexpected …")` |
| UT restore | `restore_slot_data` maps the published key back to the option value |

`DIFFICULTY_MODEL_KEYS` and the option class are the only two places that know the model
list; the world, the mod and Universal Tracker must never disagree about it. The client
mirrors the allow-list in `ApSlotData.DifficultyModelValues`, so a 2.0.0 client blocks a
`progressive_entropy` seed instead of warning.

The rules that consume the model live in
[`worlds/bbee/rules.py`](../../worlds/bbee/rules.py):

```python
def can_use_normal(world, state) -> bool:    # difficulty_unlocks: Normal Mode item.
    return True                              # otherwise always available.

def can_use_advanced(world, state) -> bool:  # difficulty_unlocks: Advanced Mode item.
    return True                              # otherwise always available.

def can_use_extreme(world, state) -> bool:   # both models: Extreme is always available.
    return True
```

When `difficulty_unlocks` is on, `clear_rule` is an OR over the unlocked modes (Normal
Mode + the four-copy clear, Advanced Mode + the zone-5 entry, or Extreme + the zone-6
entry), so the AP clear can be earned on the easiest unlocked difficulty. The zone chain
itself stays mode-agnostic: Extreme is always available and reaches zone 6, so the unlock
items never hide zone 5/6 checks from an Extreme player.

`zone_entry_rule` still gates zone 5 on the fourth progressive zone copy + 20 crystals and
20 effective mind levels (4 Progressive Mind Upgrade copies) and zone 6 on the fifth copy,
so the difficulty model is *availability only*; it is not a substitute for the
zone-access chain and it never removes a gate.

## 4. Runtime ownership and the 2.2.0 Progressive Entropy Reduction

2.2.0 adds **one** difficulty-adjacent item: the **Progressive Entropy Reduction**
(`bbee_item_heat_regulator`, id `6207001`, `progression`). No location or goal depends on
the item; it only lowers the shared Advanced/Extreme Entropy floor. The default is
100 at 0 copies, 90, 80, … 0 at 10.

3.0.0 makes the ladder configurable: `starting_minimum_entropy` (0..100, default 100)
sets the floor before any copy, and `progressive_entropy_step` (10 default or 5) sets the
per-copy reduction. The floor is `max(0, starting − step × copies)` and the world places
`ceil(starting / step)` copies (0 when starting is 0). A `normal` seed ignores both
options, publishes the effective 100/10 values, and places 0 copies (#170).

3.0.0 adds the optional mode ladder behind `difficulty_unlocks` (default off, only with
`progressive_entropy`): two more append-only `progression` items, **Advanced Mode**
(`6207002`) and **Normal Mode** (`6207003`), one copy each. With the option on the player
starts on Extreme and the two items are added to the pool; with it off they are absent and
the three modes stay available. The catalog is **242 definitions** / 356 placed copies
(N=17), `catalog_version` **4**; the pool always equals the location count.

The runtime is the mod's job, and the split is deliberate:

| Owner | Scope |
|---|---|
| [#126](https://github.com/Magelon-png/BBEeArchipelagoMod/issues/126) (world, 2.1.0) | Publish `progressive_entropy` and its `slot_data`, accept/restore it, update the template and this document, and prove generation equivalence. |
| [#108](https://github.com/Magelon-png/BBEeArchipelagoMod/issues/108) (mod, 2.1.0/2.2.0/3.0.0) | Apply the shared Entropy floor to **both Advanced and Extreme**: the regulator count and the seed's starting minimum/step set `floor = max(0, starting − step·n)`, the preset is composed to it, an existing save keeps its saved unlocked mode and a new save starts on Extreme ([#158](https://github.com/Magelon-png/BBEeArchipelagoMod/issues/158)), the menu stays editable, saving below the floor is refused, and the heat rewards are audited. Max heat training and the Expert buffs already shipped in 2.0.0 (#87 follow-up). 3.0.0 also adds the optional `difficulty_unlocks` mode ladder (Extreme start, Advanced/Normal items). |

The world-side change keeps the logic unchanged: zones 5/6 and the three shared bosses
are already reachable with their progressive zone copies. The regulator copies are
append-only `progression` items, not a new gate; the Progressive Entropy Reduction ladder from
[discovery 20 §5](../discovery/20-difficulty-model.md) is implemented as the 2.2.0
floor item; the optional 3.0.0 mode ladder adds the two unlock items behind
`difficulty_unlocks`.

See [`108-progressive-entropy.md`](108-progressive-entropy.md) for the client contract.

## Verification

- `AP_TEST_WORLDS=bbee PYTHONHASHSEED=0 python -m pytest worlds/bbee/test -q`:
  **284 passed / 9,391 subtests** against Archipelago 0.6.8.
- The option exposes both values and defaults to `normal`; `native_heat`, `forced_max`
  and the retired numeric slots cannot select a model.
- `build_slot_data` publishes either value, `validate_slot_data` accepts both and rejects
  the retired names, and `restore_slot_data` round-trips both.
- No catalog item mentions `heat`, `regulator` or `difficulty`; id `6207001` is free.
- A `normal` and a `progressive_entropy` seed with the same options produce the same
  locations, item pool, spheres and placements at N=17/15/13, with no unreachable
  locations under `full`.
- Zones 5/6, `Susanoo` and `Extreme Bosses` are reachable from a fresh `CollectionState`
  with the access items and the zone-4 crystal/mind budget for either model.
- The player template lists both values and Advanced/Extreme "from the start" and contains
  no internal mode name.
- `difficulty_unlocks` defaults to off, is rejected with `OptionError` on a `normal`
  model, and the three-seed ladder smoke test reaches the goal under `full` and `minimal`
  with both unlock items in the pool.
- `python tools/apworld/check_versions.py --check` and `dotnet test` pass at 3.0.0.

## Pitfalls

1. **`random` is not a third model.** AP's `Choice.from_text("random")` picks one of the
   two shipped values; it cannot select a retired or reserved one.
2. **A milestone event is not a difficulty proxy.** `Post First Run` is swept
   automatically as soon as zone 1 is reachable, so an entrance rule that depends on it
   silently stops being a gate. The zone 5/6 rules must not read those events.
3. **Keep the model list in one place.** The option class, `DIFFICULTY_MODEL_KEYS` and the
   client `DifficultyModelValues` must agree; a mismatch makes the mod reject an otherwise
   valid seed at connect.
4. **The model is availability, not gate removal.** The progressive zone copies and the
   crystal/mind budget stay required; `progressive_entropy` only switches the runtime
   setup.
5. **The Entropy setup is mod-side; the ladder is world-side.** `progressive_entropy`
   itself adds no heat write, item or region edge. `difficulty_unlocks: true` does add two
   progression items and changes `can_use_*`/`clear_rule`, so it must be restored by UT
   and is rejected outside `progressive_entropy`.
6. **Player-facing text uses Advanced/Extreme.** Internal `Master`/`Expert` belong in code
   identifiers and discovery documents only.
