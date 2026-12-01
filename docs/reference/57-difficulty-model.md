# AP world difficulty model (#57)

> Issue: [#57](https://github.com/Magelon-png/BBEeArchipelagoMod/issues/57).
> Scope revision: [#87](https://github.com/Magelon-png/BBEeArchipelagoMod/issues/87) (V1 ships only
> `difficulty_model: normal`; `native_heat` retired).
> Follow-ups: [#108](https://github.com/Magelon-png/BBEeArchipelagoMod/issues/108) owns the 2.1.0
> mod-side heat lock; the world-side 2.1.0 `progressive_entropy` value is
> [#126](https://github.com/Magelon-png/BBEeArchipelagoMod/issues/126).
>
> **Naming:** `progressive_entropy` is the 2.1.0 model value. It is the same design
> previously drafted as `forced_max`; the rename is name-only. Historical discovery
> documents and old CHANGELOG entries keep the old name.
> Status: implemented and verified against Archipelago **0.6.8**.
>
> Sibling documents: [options/starting character](51-apworld-options.md),
> [regions/rules](52-apworld-regions.md), [`slot_data`](63-slot-data.md),
> [Normal/Advanced/Extreme availability](87-difficulty-lock.md),
> [packaging](61-apworld-packaging.md).
>
> Design references: [discovery 20 §4/§8](../discovery/20-difficulty-model.md),
> [discovery 38 §2.4/§4.3/§6/§7.1](../discovery/38-archipelago-regions.md),
> [discovery 37 §5.4](../discovery/37-universal-tracker.md).

## 1. Revised V1 scope

Issue #57 originally specified `difficulty_model: native_heat | forced_max`; the second
value is now `progressive_entropy`. The two values switched how Advanced and Extreme
became available in logic.

That scope was revised by [#87](https://github.com/Magelon-png/BBEeArchipelagoMod/issues/87)
(2026-11-27). **The current release ships one model, `normal`:** Normal, Advanced and
Extreme are available from the start, so zones 5 and 6 need only their fourth and fifth
progressive zone copies plus the existing crystal/mind budget, with no difficulty gate.
`native_heat` is retired and
is not a valid value anywhere. `progressive_entropy` is reserved for 2.1.0 and is also
rejected by the 2.0.0 world, player template and `slot_data` validator.

Why the revision:

| Original model | Why it left V1 |
|---|---|
| `native_heat` | Its zones 5/6 rules were conservative *game-state* proxies ("Advanced after a run record", "Extreme after a clear"). Universal Tracker sees items, not heat state, so the proxies were untrackable ([discovery 37 §5.4](../discovery/37-universal-tracker.md)), and the player can open Advanced/Extreme by normal play, which the proxy never proved. |
| `progressive_entropy` (drafted as `forced_max`) | Its meaning is *runtime forcing*: max heat training, an Advanced 50-heat budget, a full live Extreme preset, Extreme as the default mode and a read-only heat menu. That is mod work, and the first #87 implementation of the heat forcing reproduced the terminal preset-stuck defect, so it moved to 2.1.0 ([#108](https://github.com/Magelon-png/BBEeArchipelagoMod/issues/108)). |

The decision that makes the simplification safe is that **the goal never needs a difficulty
gate**: victory is three distinct clears, and any character clears a Normal run at zone 4 with
`Zone 2/3/4 Access` + the zone-4 crystal/mind budget. Advanced and Extreme only own optional
content (zones 5/6, the three shared bosses), so *making them always available* is strictly more
permissive than the old proxies and cannot strand a location.

| Model | V1 status | Zones 5/6 rule |
|---|---|---|
| `native_heat` | retired — rejected | none (the value is rejected, no rule exists) |
| `normal` | **shipped** | progressive zone copy + zone-4 crystal/mind budget; difficulty part always true |
| `progressive_entropy` | 2.1.0 — rejected in 2.0.0 | identical to `normal` in logic; adds mod-side heat forcing |

## 2. Acceptance mapping

The left column restates the original #57 acceptance from the pre-revision design
(discovery 38 §2.4, §4.3, §6, §7.1). The right column is the V1 evidence that satisfies,
supersedes or obsoletes it.

| Original #57 acceptance (pre-#87) | Revised V1 evidence | Status |
|---|---|---|
| `difficulty_model` exposes `native_heat` and `progressive_entropy` | `DifficultyModel` exposes exactly one choice, `normal` (value `1`), and defaults to it. `from_text`/`from_any` raise `KeyError` for `native_heat`, `progressive_entropy` (drafted as `forced_max`) and their retired numeric values. | **superseded** (`native_heat` retired, `progressive_entropy` → 2.1.0) |
| `native_heat`: zone 5 reachable after the post-first-run proxy, zone 6 after the post-clear proxy | The value does not exist; no rule consults a run/clear milestone for zones 5/6. | **obsolete** |
| `progressive_entropy`: zones 5/6 and the shared bosses reachable with their access items and no run/clear proxy | Shipped by `normal`: `can_use_advanced`/`can_use_extreme` always return `True`, so the fourth progressive zone copy + 20 crystals + 4 Progressive Mind Upgrade copies reach zone 5, Susanoo, and the fifth copy reaches zone 6 and Extreme Bosses. The zone 5/6 entrance rules evaluate `True` on a state that holds only those items, with both milestone events explicitly uncollected. | **met** (revised equivalent) |
| `slot_data.options.difficulty_model` published for the mod and Universal Tracker | `slot_data.build_slot_data` publishes `options.difficulty_model: "normal"`; `validate_slot_data` accepts it and rejects `native_heat`/`progressive_entropy`; `restore_slot_data` round-trips it (UT path). | **met** |
| No difficulty/heat item in V1 | The 239-definition catalog has no item whose name or key contains `heat`, `regulator` or `difficulty`; the future regulator id `6207001` is unused. | **met** |
| `accessibility` defaults to `full` | `BBeeAccessibility.default == Accessibility.option_full` (key `full`); the owner switched the default from `minimal` on 2026-11-29. | **met** |
| The player template explains the model without internal jargon | `TemplateYamlTest` asserts the `difficulty_model` block lists Advanced/Extreme "from the start", never `native_heat`/`progressive_entropy`/heat-budget text, and the whole file contains neither internal `Master` nor `Expert`. | **met** |
| The model is trackable and the region graph is unchanged by it | One `slot_data` string drives the mod and UT; the graph, ids and goal are identical for every model. | **met** |

Tests: [`worlds/bbee/test/test_difficulty.py`](../../worlds/bbee/test/test_difficulty.py)
(option surface, `slot_data` contract, no-difficulty-items rule, V1 defaults, zone 5/6
reachability), plus the existing `test_options.py`, `test_rules.py` and `test_slot_data.py`.

## 3. Option and `slot_data` contract

```python
class DifficultyModel(Choice):
    display_name = "Difficulty Model"
    option_normal = 1
    default = option_normal
```

| Surface | Value |
|---|---|
| YAML key / template | `difficulty_model: normal` (single entry: `normal: 50`) |
| `DifficultyModel.options` | `{"normal": 1}` |
| `DifficultyModel.name_lookup` | `{1: "normal"}` |
| `slot_data.options.difficulty_model` | `"normal"` (str) |
| `slot_data.DIFFICULTY_MODEL_KEYS` | `frozenset({"normal"})` |
| Validation failure mode | `SlotDataError("options.difficulty_model: unexpected …")` |
| UT restore | `restore_slot_data` maps the published key back to the option value |

`DIFFICULTY_MODEL_KEYS` and the option class are the only two places that know the model list;
the world, the mod and Universal Tracker must never disagree about it. The 2.1.0
`progressive_entropy` value is therefore a two-line world change (option value + key set)
plus its tests, not a rule change. The matching client must also accept the value in
`ApSlotData.DifficultyModelValues`; an older client blocks an unknown value.

The rules that consume the model are reduced to two constants in
[`worlds/bbee/rules.py`](../../worlds/bbee/rules.py):

```python
def can_use_advanced(world, state) -> bool:  # V1 normal model: Advanced is always available.
    return True

def can_use_extreme(world, state) -> bool:   # V1 normal model: Extreme is always available.
    return True
```

`zone_entry_rule` still gates zone 5 on the fourth progressive zone copy + 20 crystals and
20 effective mind levels (4 Progressive Mind Upgrade copies) and zone 6 on the fifth copy,
so the difficulty model
is *availability only*; it is not a substitute for the zone-access chain and it never removes a
gate.

## 4. No difficulty items in 2.0.0, and 2.1.0 ownership

2.0.0 ships **no** difficulty, heat or regulator item. The catalog stays at 239 definitions / 356
placed copies (N=17), the `6206000+` zone-access range is untouched, and the ids reserved for the
optional future Heat Regulator ladder (`6207001+`) stay unused. `difficulty_model` is a switch in
`slot_data`, never an item stream, so it cannot be a sphere-shaping input.

Two follow-ups own the rest, and they must not be mixed:

| Owner | Scope |
|---|---|
| [#108](https://github.com/Magelon-png/BBEeArchipelagoMod/issues/108) (mod, 2.1.0) | Force the heat preset: the Advanced 50-heat budget, a full live Extreme preset (**97** in the current build while the cap is 100 — never assert 100), Extreme as the default mode, and a read-only/guarded heat menu. Max heat training and the Expert buffs already ship in 2.0.0 (#87 follow-up). |
| [#126](https://github.com/Magelon-png/BBEeArchipelagoMod/issues/126) (world, 2.1.0) | Deliver the `progressive_entropy` option value and its `slot_data` publication so the mod and Universal Tracker see the same model; update the template and this document; add the option/`slot_data` tests; re-verify the UT restore path. |

The world-side 2.1.0 issue keeps the 2.0.0 logic unchanged: zones 5/6 and the three shared
bosses are already reachable with their progressive zone copies, and the #44 seed simulation
measured that the model is not a goal accelerant (the 3-clear goal is a Normal zone-4
clear either way). 2.1.0 adds **no** difficulty items either — the Heat Regulator ladder
remains an opt-in design from
[discovery 20 §5](../discovery/20-difficulty-model.md), not part of `progressive_entropy`.

## Verification

- `AP_TEST_WORLDS=bbee PYTHONHASHSEED=0 python -m pytest worlds/bbee/test -q`:
  **172 passed, 6760 subtests** against Archipelago 0.6.8 (at the time of writing), including the
  20 new tests / 739 subtests in `test_difficulty.py`.
- The option exposes one value and defaults to it; `native_heat`, `progressive_entropy`,
  `random`-alias surprises and the retired numeric values cannot select a second model.
- `build_slot_data` publishes `normal`, `validate_slot_data` accepts the full payload and rejects
  the retired `native_heat` and the reserved `progressive_entropy`, and `restore_slot_data`
  round-trips the model.
- No catalog item mentions `heat`, `regulator` or `difficulty`; id `6207001` is free.
- Zones 5/6, `Susanoo` and `Extreme Bosses` are reachable from a fresh `CollectionState` with the
  access items and the zone-4 crystal/mind budget, and the zone 5/6 rules still return `True` with
  the `Post First Run`/`Post Clear` events removed.
- The player template lists Advanced/Extreme "from the start" and contains no internal mode name
  and no heat-budget text.

## Pitfalls

1. **`random` is not a second model.** AP's `Choice.from_text("random")` resolves through
   `name_lookup`; with one value it can only produce `normal`. Do not "re-add" a random sentinel
   when `progressive_entropy` lands.
2. **A milestone event is not a difficulty proxy.** `Post First Run` is swept automatically as
   soon as zone 1 is reachable, so an entrance rule that depends on it silently stops being a
   gate. The zone 5/6 rules must not read those events (the reachability test asserts exactly
   that).
3. **Keep the model list in one place.** The option class and `DIFFICULTY_MODEL_KEYS` must agree;
   a mismatch makes the mod reject an otherwise valid seed at connect.
4. **The model is availability, not gate removal.** The progressive zone copies and the
   crystal/mind budget stay required; `normal` only removes the difficulty precondition.
5. **2.1.0 forcing is mod-side.** Adding `progressive_entropy` to the world must not add a
   heat write, an item or a region edge;
   [#108](https://github.com/Magelon-png/BBEeArchipelagoMod/issues/108) owns every runtime
   effect.
6. **Player-facing text uses Advanced/Extreme.** Internal `Master`/`Expert` belong in code
   identifiers and discovery documents only.
