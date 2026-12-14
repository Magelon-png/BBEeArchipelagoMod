"""Access rules and region connections (discovery 38 §4/§7.1).

No entrance rule calls ``state.can_reach(...)``.  The discovery 44 simulation
proved that unregistered ``can_reach`` inside an entrance rule makes the fill
run-order dependent.  Milestones are ordinary event items instead: every zone 1
region reaches ``Post First Run`` and every zone 4 region reaches ``Post Clear``.
"""

from __future__ import annotations

from collections.abc import Callable
from typing import Any

from BaseClasses import CollectionState

from . import data

Rule = Callable[[CollectionState], bool]


def has_item(world: Any, item_name: str, count: int = 1) -> Rule:
    player = world.player
    return lambda state: state.has(item_name, player, count)


def character_rule(world: Any, actor: int) -> Rule:
    return has_item(world, data.CHARACTER_ITEM_BY_ACTOR[actor].name)


def can_use_normal(world: Any, state: CollectionState) -> bool:
    if not bool(world.options.difficulty_unlocks.value):
        return True
    return state.has(data.NORMAL_MODE_ITEM.name, world.player)


def can_use_advanced(world: Any, state: CollectionState) -> bool:
    if not bool(world.options.difficulty_unlocks.value):
        return True
    return state.has(data.ADVANCED_MODE_ITEM.name, world.player)


def can_use_extreme(world: Any, state: CollectionState) -> bool:
    # Extreme is the starting difficulty in both models.
    return True


def crystal_count(state: CollectionState, player: int) -> int:
    """Number of distinct mind crystals collected (0..42)."""

    return sum(
        1
        for item in data.CRYSTAL_ITEM_BY_ID.values()
        if state.has(item.name, player)
    )


def mind_level_count(state: CollectionState, player: int) -> int:
    """Effective mind levels from Progressive Mind Upgrade copies (0..50)."""

    copies = state.count(data.MIND_UPGRADE_ITEM.name, player)
    return min(copies * data.MIND_LEVELS_PER_BAND, data.MIND_LEVEL_CAP)


def zone_entry_rule(world: Any, zone: int) -> Rule:
    player = world.player
    copies = data.zone_access_copies(zone)
    if zone == 6:
        # The 5-crystals/5-levels assumption stops once zone 5 is unlocked.
        return lambda state: state.has(
            data.PROGRESSIVE_ZONE_ACCESS_ITEM.name, player, copies
        ) and can_use_extreme(world, state)

    # Zones 2..5 assume five crystals and five mind levels per preceding zone.
    required = data.MIND_LEVELS_PER_BAND * (zone - 1)
    if zone == 5:
        # The zone chain represents the maximal (Extreme) progression, which is
        # always available. The Advanced Mode item only gates the Advanced *clear*
        # (see ``clear_rule``); it must not hide zone-5/6 checks from an Extreme
        # player who has not unlocked the easier mode.
        return lambda state: (
            state.has(data.PROGRESSIVE_ZONE_ACCESS_ITEM.name, player, copies)
            and crystal_count(state, player) >= required
            and mind_level_count(state, player) >= required
        )
    return lambda state: (
        state.has(data.PROGRESSIVE_ZONE_ACCESS_ITEM.name, player, copies)
        and crystal_count(state, player) >= required
        and mind_level_count(state, player) >= required
    )


def mind_tier_rule(world: Any, tier: int) -> Rule:
    """Entrance rule for the 49 mind-level locations (2..50), split by zone tier.

    Tier 1 opens with the first-run milestone, because the Mind system opens
    after the first run. Each later tier requires ``tier - 1`` copies of the
    Progressive Zone Access item, and the region chain makes that requirement
    contiguous: holding two copies cannot open tier 4 without the lower tiers.
    The rule deliberately adds no crystal or effective-level requirement;
    ``zone_entry_rule`` already owns that pacing, and the progressive copies are
    the tier pacer.

    ``Progressive Mind Upgrade`` copies cap the *effective* level used by the
    game (attrs, slots, effects); they never gate the raw-level checks.
    """

    if tier == 1:
        return has_item(world, data.POST_FIRST_RUN_EVENT)
    return has_item(
        world,
        data.PROGRESSIVE_ZONE_ACCESS_ITEM.name,
        data.zone_access_copies(tier),
    )


def crystal_band_rule(world: Any, band: int) -> Rule:
    """One five-crystal band per zone; the crystal item no longer gates it.

    Band 1 follows the first run, bands 2..5 reuse the matching zone entry rule
    (including the five-crystals/five-levels pacing), and the remaining bands are
    post-clear completion content.
    """

    if band == 1:
        return has_item(world, data.POST_FIRST_RUN_EVENT)
    if band <= 5:
        return zone_entry_rule(world, band)
    return has_item(world, data.POST_CLEAR_EVENT)


def crystal_location_rule(world: Any, crystal_id: int) -> Rule:
    """Band pacing plus the per-crystal zone gate (issue #117).

    The band rule keeps the 5-crystals-per-zone pacing.  A crystal whose in-game
    unlock needs a zone additionally requires the matching Progressive Zone
    Access copy count (#140); zone 1 is free, and the recorded mode is V1.1 data
    only (all modes are available from the start in V1).
    """

    band_rule = crystal_band_rule(world, data.CRYSTAL_BAND_BY_ID[crystal_id])
    zone = data.CRYSTAL_RULE_ZONE.get(crystal_id)
    if zone is None or zone == 1:
        return band_rule
    player = world.player
    copies = data.zone_access_copies(zone)
    return lambda state: band_rule(state) and state.has(
        data.PROGRESSIVE_ZONE_ACCESS_ITEM.name, player, copies
    )


def clear_rule(world: Any) -> Rule:
    """The run clear needs the zone-5 copy threshold (#140 owner decision).

    Four copies, one more than entering zone 4. A Normal run can still finish
    zone 4 with three copies in-game, so a player may earn the check "early";
    the AP goal uses the conservative four-copy requirement.

    With ``difficulty_unlocks`` the clear is an OR over the unlocked modes:
    Normal Mode + the four-copy clear, Advanced Mode + the zone-5 entry, or the
    always-available Extreme + the zone-6 entry (five copies). The zone chain itself
    stays mode-agnostic, because Extreme is always available and reaches zone 6.
    """

    if not bool(world.options.difficulty_unlocks.value):
        return has_item(
            world,
            data.PROGRESSIVE_ZONE_ACCESS_ITEM.name,
            data.CLEAR_ZONE_ACCESS_COPIES,
        )

    player = world.player
    normal_clear = lambda state: can_use_normal(world, state) and state.has(
        data.PROGRESSIVE_ZONE_ACCESS_ITEM.name,
        player,
        data.CLEAR_ZONE_ACCESS_COPIES,
    )
    zone_five = zone_entry_rule(world, 5)
    advanced_clear = lambda state: can_use_advanced(world, state) and zone_five(state)
    extreme_clear = zone_entry_rule(world, 6)
    return lambda state: (
        normal_clear(state) or advanced_clear(state) or extreme_clear(state)
    )


def tactics_rule(world: Any) -> Rule:
    return has_item(world, data.POST_CLEAR_EVENT)


def connect_all_regions(world: Any) -> None:
    """Connect the region graph; one chain per included actor."""

    menu = world.get_region("Menu")

    for actor in world.included_actors:
        zone_one = world.zone_regions[(actor, 1)]
        menu.connect(
            zone_one,
            f"Menu -> {data.region_zone_name(actor, 1)}",
            rule=character_rule(world, actor),
        )
        for zone in range(2, 7):
            previous = world.zone_regions[(actor, zone - 1)]
            current = world.zone_regions[(actor, zone)]
            previous.connect(
                current,
                f"{data.region_zone_name(actor, zone - 1)} -> "
                f"{data.region_zone_name(actor, zone)}",
                rule=zone_entry_rule(world, zone),
            )

        zone_one.connect(
            world.post_first_run_region,
            f"{data.region_zone_name(actor, 1)} -> Post First Run",
        )
        world.zone_regions[(actor, 4)].connect(
            world.post_clear_region,
            f"{data.region_zone_name(actor, 4)} -> Post Clear",
        )
        # Susanoo is the phase-5 final boss on Advanced (Master) and can be the
        # phase-6 final boss on Extreme. The zone-5 path therefore needs Advanced
        # access; on an Extreme-only seed (the Advanced Mode item is absent from the
        # mode ladder) the boss is reached from zone 6 instead. See Discovery 48 for
        # the Extreme phase-6 route.
        world.zone_regions[(actor, 5)].connect(
            world.susanoo_region,
            f"{data.region_zone_name(actor, 5)} -> Susanoo",
            rule=lambda state: can_use_advanced(world, state),
        )
        world.zone_regions[(actor, 6)].connect(
            world.susanoo_region,
            f"{data.region_zone_name(actor, 6)} -> Susanoo (Extreme route)",
            rule=lambda state: not can_use_advanced(world, state),
        )
        world.zone_regions[(actor, 6)].connect(
            world.extreme_boss_region,
            f"{data.region_zone_name(actor, 6)} -> Extreme Bosses",
        )

    for tier, region in enumerate(world.mind_tier_regions, start=1):
        if tier == 1:
            menu.connect(
                region,
                f"Menu -> {data.region_mind_tier_name(tier)}",
                rule=mind_tier_rule(world, tier),
            )
        else:
            world.mind_tier_regions[tier - 2].connect(
                region,
                f"{data.region_mind_tier_name(tier - 1)} -> "
                f"{data.region_mind_tier_name(tier)}",
                rule=mind_tier_rule(world, tier),
            )

    for crystal_id, region in world.crystal_regions.items():
        menu.connect(
            region,
            f"Menu -> {data.region_crystal_name(crystal_id)}",
            rule=crystal_location_rule(world, crystal_id),
        )

    menu.connect(world.tactics_region, "Menu -> Tactics", rule=tactics_rule(world))


def set_completion_rule(world: Any) -> None:
    """Build the completion rule for the selected victory condition (#149).

    The world can only inspect ``clear`` locations: it cannot see a run's mode or
    Entropy. The base condition is therefore modelled here (distinct/specific/
    total) and the mod applies the difficulty/Entropy qualification filters when
    it sends the goal. The world rule must stay achievable, so ``total_clears``
    caps at the number of clear locations.

    ``can_reach`` is safe in a completion rule (discovery 38 §4.2, discovery 44).
    """

    condition = world.options.victory_condition.current_key

    if condition == "specific_character":
        goal_name = data.CLEAR_LOCATION[world.goal_actor].name
        goal_location = next(
            location
            for location in world.clear_locations
            if location.name == goal_name
        )
        world.set_completion_rule(lambda state: state.can_reach(goal_location))
        return

    if condition == "total_clears":
        required = min(
            int(world.options.goal_clear_count.value), len(world.clear_locations)
        )
    else:
        required = int(world.options.goal_character_count.value)

    world.set_completion_rule(
        lambda state: sum(
            1 for location in world.clear_locations if state.can_reach(location)
        )
        >= required
    )


def set_all_rules(world: Any) -> None:
    """Connect the graph and set the completion rule for the selected goal.

    Victory is a goal, not a location or a region: it adds no AP location and no
    item. Each clear location also carries the four-copy clear rule (#140), so the
    goal needs four Progressive Zone Access copies even though a Normal run can
    finish zone 4 with three.
    """

    connect_all_regions(world)
    # Every clear location is gated at the four-copy threshold, so the goal needs
    # four Progressive Zone Access copies.
    for location in world.clear_locations:
        location.access_rule = clear_rule(world)
    set_completion_rule(world)
