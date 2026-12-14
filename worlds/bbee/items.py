"""Item definitions, classifications and per-seed pool composition."""

from __future__ import annotations

from typing import Any

from BaseClasses import Item, ItemClassification
from Options import OptionError

from . import data

CHARACTER_NAMES = frozenset(item.name for item in data.CHARACTER_ITEM_BY_ACTOR.values())
ZONE_ACCESS_NAMES = frozenset({data.PROGRESSIVE_ZONE_ACCESS_ITEM.name})
MIND_GATE_NAMES = frozenset(
    (data.MIND_UPGRADE_ITEM.name, *(item.name for item in data.CRYSTAL_ITEM_BY_ID.values()))
)
HEAT_REGULATOR_NAMES = frozenset({data.HEAT_REGULATOR_ITEM.name})
MODE_UNLOCK_NAMES = frozenset(
    {data.ADVANCED_MODE_ITEM.name, data.NORMAL_MODE_ITEM.name}
)
# Fixed useful families that never gate a location (#162, #163).
FIXED_USEFUL_NAMES = frozenset(
    {data.REBORN_LIFE_ITEM.name, data.TACTIC_RARITY_ITEM.name}
)
POTENTIAL_NAMES = frozenset(
    item.name for items in data.POTENTIAL_ITEMS_BY_ACTOR.values() for item in items
)
TRAP_NAMES = frozenset(item.name for item in data.TRAP_ITEMS)
FILLER_NAMES = frozenset(item.name for item in data.FILLER_ITEMS)


class BBeeItem(Item):
    game = data.GAME


def _classification_for(item: data.ItemDef) -> ItemClassification:
    if item.name in CHARACTER_NAMES or item.name in ZONE_ACCESS_NAMES:
        return ItemClassification.progression
    if item.name in MODE_UNLOCK_NAMES:
        return ItemClassification.progression
    if item.name in MIND_GATE_NAMES:
        # The catalog calls these ``useful``, but they gate their own locations.
        # CollectionState only collects advancement items and ``full`` only
        # protects them, so the world contract is progression | useful
        # (discovery 38 §5.7.5).
        return ItemClassification.progression | ItemClassification.useful
    if item.name in HEAT_REGULATOR_NAMES:
        # The regulator lowers the Entropy floor. It is progression for fill
        # (owner decision 2026-12-01) but no access rule gated on it.
        return ItemClassification.progression
    if item.name in FIXED_USEFUL_NAMES:
        # Escape death (#162) and Tactic Rarity (#163) are useful upgrades that
        # never gate a location, a goal or a rule.
        return ItemClassification.useful
    if item.name in POTENTIAL_NAMES:
        return ItemClassification.useful
    if item.name in TRAP_NAMES:
        return ItemClassification.trap
    if item.name in FILLER_NAMES:
        return ItemClassification.filler
    raise KeyError(f"Unknown item classification for {item.name!r}")


def create_item(world: Any, name: str) -> BBeeItem:
    definition = data.ITEM_BY_NAME.get(name)
    if definition is None:
        raise KeyError(f"Unknown item {name!r}")
    return BBeeItem(name, _classification_for(definition), definition.item_id, world.player)


def _split(total: int, weights: tuple[int, ...]) -> list[int]:
    """Largest-remainder split so the parts always sum to ``total``."""
    if total <= 0:
        return [0] * len(weights)
    weight_sum = sum(weights)
    raw = [total * weight / weight_sum for weight in weights]
    parts = [int(value) for value in raw]
    remainder = total - sum(parts)
    order = sorted(
        range(len(weights)), key=lambda index: raw[index] - parts[index], reverse=True
    )
    for index in order[:remainder]:
        parts[index] += 1
    return parts


def _repeat_trap_items(total: int) -> list[str]:
    parts = _split(total, tuple(item.max_copies for item in data.TRAP_ITEMS))
    return [
        item.name
        for item, count in zip(data.TRAP_ITEMS, parts)
        for _ in range(count)
    ]


def _repeat_filler_items(total: int) -> list[str]:
    parts = _split(total, tuple(item.max_copies for item in data.FILLER_ITEMS))
    return [
        item.name
        for item, count in zip(data.FILLER_ITEMS, parts)
        for _ in range(count)
    ]


def heat_regulator_settings(world: Any) -> tuple[int, int, int]:
    """Effective ``(starting minimum, step, copy count)`` for this seed.

    The player options only apply to ``progressive_entropy``. A ``normal`` seed
    publishes the effective 100/10 defaults for diagnostics but places **no**
    regulator copies: the item only affects the progressive Entropy floor (#170).
    The copy count is ``ceil(starting / step)`` so the floor can reach 0; a starting
    value of 0 places no copies.
    """

    if world.options.difficulty_model.current_key != "progressive_entropy":
        return 100, 10, 0

    starting = max(0, min(100, int(world.options.starting_minimum_entropy.value)))
    step = int(world.options.progressive_entropy_step.value)
    if step not in (5, 10):
        step = 10
    copies = 0 if starting <= 0 else (starting + step - 1) // step
    return starting, step, copies


def create_all_items(world: Any) -> None:
    """Build the per-seed pool so its length always equals the location count."""

    pool: list[str] = []

    for actor in world.included_actors:
        if actor != world.starting_actor:
            pool.append(data.CHARACTER_ITEM_BY_ACTOR[actor].name)
        pool.extend(item.name for item in data.POTENTIAL_ITEMS_BY_ACTOR[actor])

    # The first copy is registered in ``early_items``; these five are the whole
    # family in the normal pool, so the access rules decide the other placements
    # (#140, owner decision).
    pool.extend(
        [data.PROGRESSIVE_ZONE_ACCESS_ITEM.name]
        * data.PROGRESSIVE_ZONE_ACCESS_ITEM.max_copies
    )
    pool.extend([data.MIND_UPGRADE_ITEM.name] * data.MIND_UPGRADE_ITEM.max_copies)
    pool.extend(item.name for _, item in sorted(data.CRYSTAL_ITEM_BY_ID.items()))
    # The regulator copies lower the shared Advanced/Extreme Entropy floor. The
    # count is derived from the effective starting minimum and step (default
    # 100/10 -> 10 copies); they are progression for fill but never gate a
    # location. Each copy replaces one trap/filler slot. A ``normal`` seed places
    # no copies at all (#170), so those slots stay traps/filler.
    _, _, regulator_copies = heat_regulator_settings(world)
    pool.extend([data.HEAT_REGULATOR_ITEM.name] * regulator_copies)
    if bool(world.options.difficulty_unlocks.value):
        pool.extend(
            [data.ADVANCED_MODE_ITEM.name, data.NORMAL_MODE_ITEM.name]
        )
    # Fixed useful families (#162, #163). Each copy replaces one trap/filler
    # slot, so the pool length still equals the location count.
    pool.extend([data.REBORN_LIFE_ITEM.name] * data.REBORN_LIFE_ITEM.max_copies)
    pool.extend([data.TACTIC_RARITY_ITEM.name] * data.TACTIC_RARITY_ITEM.max_copies)

    location_count = sum(
        1
        for location in world.multiworld.get_locations(world.player)
        if location.address is not None
    )
    remaining = location_count - len(pool)
    if remaining < 0:
        raise OptionError(
            f"The logic item pool ({len(pool)}) is larger than the location count "
            f"({location_count}) for N={len(world.included_actors)}."
        )

    trap_percentage = int(world.options.trap_percentage.value)
    trap_count = (remaining * trap_percentage + 50) // 100
    filler_count = remaining - trap_count
    pool.extend(_repeat_trap_items(trap_count))
    pool.extend(_repeat_filler_items(filler_count))

    if len(pool) != location_count:
        raise OptionError(
            f"Item pool ({len(pool)}) and location count ({location_count}) differ; "
            f"remaining={remaining}, traps={trap_count}, filler={filler_count}."
        )

    world.multiworld.itempool += [create_item(world, name) for name in pool]


def get_filler_item_name(world: Any) -> str:
    """Return a repeatable filler for core-driven replacements.

    Exchange Points is the first catalog filler.  It is safe to place any number
    of times and never affects logic.
    """

    return data.FILLER_ITEMS[0].name
