"""The production Archipelago world for BlazBlue Entropy Effect."""

from __future__ import annotations

from collections.abc import Mapping
from typing import Any

from BaseClasses import ItemClassification, Region
from Options import OptionError, OptionGroup
from worlds.AutoWorld import WebWorld, World

from . import data, items, locations, regions, rules, slot_data
from .options import (
    BBeeOptions,
    DifficultyModel,
    DifficultyUnlocks,
    DlcOwned,
    GoalCharacterCount,
    GoalClearCount,
    GoalMinimumDifficulty,
    GoalMinimumHeat,
    GoalSpecificCharacter,
    IncludeCollabCharacters,
    PotentialHandling,
    ProgressiveEntropyStep,
    StartingCharacter,
    StartingMinimumEntropy,
    TrapPercentage,
    VictoryCondition,
)


class BbEeWebWorld(WebWorld):
    """WebHost metadata for the option creator."""

    option_groups = [
        OptionGroup(
            "Characters",
            [DlcOwned, IncludeCollabCharacters, StartingCharacter],
        ),
        OptionGroup(
            "Victory Goal",
            [
                VictoryCondition,
                GoalCharacterCount,
                GoalSpecificCharacter,
                GoalClearCount,
                GoalMinimumDifficulty,
                GoalMinimumHeat,
            ],
        ),
        OptionGroup(
            "Difficulty and Entropy",
            [
                DifficultyModel,
                DifficultyUnlocks,
                StartingMinimumEntropy,
                ProgressiveEntropyStep,
            ],
        ),
        OptionGroup(
            "Items and Traps",
            [PotentialHandling, TrapPercentage],
        ),
    ]


class BbEeWorld(World):
    """BlazBlue Entropy Effect — Breed runs as an Archipelago game.

    The logic is a linear six-zone chain per entitled character.  The starting
    character is drawn per slot from the entitled actor set and precollected as
    an event item (code ``None``) for logic only; the mod grants it from
    ``slot_data.starting_character``.  The victory condition is the selected
    ``victory_condition`` (#149); the default is three distinct character clears.
    """

    game = data.GAME

    options_dataclass = BBeeOptions
    options: BBeeOptions

    web = BbEeWebWorld()

    item_name_to_id = data.ITEM_NAME_TO_ID
    location_name_to_id = data.LOCATION_NAME_TO_ID

    origin_region_name = "Menu"

    # Universal Tracker support (discovery 37): UT regenerates from slot_data.
    ut_can_gen_without_yaml = True

    entitled_actors: list[int]
    placed_characters: list[int]
    dlc_characters: list[int]
    starting_actor: int
    goal_actor: int

    zone_regions: dict[tuple[int, int], Region]
    mind_tier_regions: list[Region]
    crystal_regions: dict[int, Region]
    tactics_region: Region
    susanoo_region: Region
    extreme_boss_region: Region
    post_first_run_region: Region
    post_clear_region: Region
    clear_locations: list[Any]
    created_location_keys: set[str]
    event_locations: dict[str, Any]

    # ------------------------------------------------------------------
    # Generation setup
    # ------------------------------------------------------------------

    def generate_early(self) -> None:
        passthrough = getattr(self.multiworld, "re_gen_passthrough", None) or {}
        server_slot_data = passthrough.get(self.game)
        if server_slot_data:
            # Universal Tracker path: restore every logic-affecting option and
            # the per-slot random result before anything is created.
            slot_data.restore_slot_data(self, server_slot_data)
        else:
            self._apply_yaml_options()
        self._precollect_starting_character()
        if bool(self.options.difficulty_unlocks.value) and (
            self.options.difficulty_model.current_key != "progressive_entropy"
        ):
            raise OptionError(
                "difficulty_unlocks requires difficulty_model: progressive_entropy"
            )
        self._set_early_items()

    def _set_early_items(self) -> None:
        # #140 owner decision: only the first Progressive Zone Access copy is an
        # early item. The other four copies are normal pool items, so the access
        # rules decide where they land; the copy count still gates the zone
        # chain, and the crystal/Mind counts in ``zone_entry_rule`` are AP access
        # rules, not a reason to hand out every zone at the start.
        self.multiworld.early_items[self.player][
            data.PROGRESSIVE_ZONE_ACCESS_ITEM.name
        ] = 1

    def _apply_yaml_options(self) -> None:
        owned_tags = set(self.options.dlc_owned.value)
        self.entitled_actors = data.entitled_actors(
            owned_tags, bool(self.options.include_collab_characters.value)
        )
        if not self.entitled_actors:
            raise OptionError(
                "No entitled actors: enable at least one DLC pack or "
                "include_collab_characters."
            )

        chosen = int(self.options.starting_character.value)
        if chosen == 0:
            # Draw from the entitled set, never from every defined option: AP's
            # built-in random can pick an unowned DLC actor.
            self.starting_actor = self.random.choice(self.entitled_actors)
        elif chosen in self.entitled_actors:
            self.starting_actor = chosen
        else:
            dlc_tag = data.DLC_TAG_BY_ACTOR.get(chosen)
            if dlc_tag is not None:
                raise OptionError(
                    f"starting_character {dlc_tag} ({chosen}) requires "
                    f"'{dlc_tag}' in dlc_owned; add it or choose another actor. "
                    f"Entitled actors: {sorted(self.entitled_actors)}"
                )
            if chosen in data.COLLAB_ACTORS:
                raise OptionError(
                    f"starting_character {data.ACTOR_NAMES[chosen]} ({chosen}) "
                    "requires include_collab_characters: true; enable it or "
                    "choose another actor. "
                    f"Entitled actors: {sorted(self.entitled_actors)}"
                )
            raise OptionError(
                f"starting_character {chosen} is not a known entitled actor. "
                f"Entitled actors: {sorted(self.entitled_actors)}"
            )

        # Reflect the resolved draw in the option so the spoiler/logs show the
        # actual actor instead of the "random" sentinel.
        self.options.starting_character.value = self.starting_actor
        self.placed_characters = [
            actor for actor in self.entitled_actors if actor != self.starting_actor
        ]
        self.dlc_characters = [
            actor for actor in self.entitled_actors if actor in data.DLC_ACTORS
        ]
        self._resolve_goal()

    def _resolve_goal(self) -> None:
        """Validate the victory condition and resolve the specific character.

        The goal filters (minimum difficulty/Entropy) are client-side: the world
        cannot see a run's mode or Entropy, so it only models the base clear
        condition here. The mod is authoritative for the two filters.
        """

        condition = self.options.victory_condition.current_key
        self.goal_actor = 0

        if condition == "distinct_characters":
            count = int(self.options.goal_character_count.value)
            if not 1 <= count <= len(self.entitled_actors):
                raise OptionError(
                    "goal_character_count "
                    f"{count} is outside 1..{len(self.entitled_actors)}, the number of "
                    "characters these options entitle you to; lower the count or add "
                    "a DLC pack to dlc_owned / enable include_collab_characters"
                )
            # Only specific_character uses this option; keep the resolved value
            # honest for the other conditions (a leftover YAML value must not
            # reach the spoiler).
            self.options.goal_specific_character.value = 0
            return

        if condition == "total_clears":
            count = int(self.options.goal_clear_count.value)
            if not 1 <= count <= 99:
                raise OptionError(
                    f"goal_clear_count {count} is outside 1..99; set a count in that range"
                )
            self.options.goal_specific_character.value = 0
            return

        if condition != "specific_character":  # pragma: no cover - Choice guards this
            raise OptionError(
                f"victory_condition {condition!r} is not a supported condition"
            )

        chosen = int(self.options.goal_specific_character.value)
        if chosen == 0:
            # Draw from the entitled set, never from every defined option: AP's
            # built-in random can pick an unowned DLC actor.
            self.goal_actor = self.random.choice(self.entitled_actors)
        elif chosen in self.entitled_actors:
            self.goal_actor = chosen
        else:
            dlc_tag = data.DLC_TAG_BY_ACTOR.get(chosen)
            if dlc_tag is not None:
                raise OptionError(
                    f"goal_specific_character {dlc_tag} ({chosen}) requires "
                    f"'{dlc_tag}' in dlc_owned; add it or choose another actor. "
                    f"Entitled actors: {sorted(self.entitled_actors)}"
                )
            if chosen in data.COLLAB_ACTORS:
                raise OptionError(
                    f"goal_specific_character {data.ACTOR_NAMES[chosen]} ({chosen}) "
                    "requires include_collab_characters: true; enable it or "
                    "choose another actor. "
                    f"Entitled actors: {sorted(self.entitled_actors)}"
                )
            raise OptionError(
                f"goal_specific_character {chosen} is not a known entitled actor. "
                f"Entitled actors: {sorted(self.entitled_actors)}"
            )

        # Reflect the resolved draw in the option so the spoiler/logs show the
        # actual actor instead of the "random" sentinel.
        self.options.goal_specific_character.value = self.goal_actor

    def _precollect_starting_character(self) -> None:
        definition = data.CHARACTER_ITEM_BY_ACTOR[self.starting_actor]
        # Event item: code None, never sent in start_inventory and never placed
        # (discovery 37 §5.2).
        self.multiworld.push_precollected(
            items.BBeeItem(
                definition.name,
                ItemClassification.progression,
                None,
                self.player,
            )
        )

    # ------------------------------------------------------------------
    # World API steps
    # ------------------------------------------------------------------

    def create_regions(self) -> None:
        regions.create_all_regions(self)
        locations.create_all_locations(self)

    def create_items(self) -> None:
        items.create_all_items(self)

    def set_rules(self) -> None:
        rules.set_all_rules(self)

    def create_item(self, name: str) -> items.BBeeItem:
        return items.create_item(self, name)

    def get_filler_item_name(self) -> str:
        return items.get_filler_item_name(self)

    def fill_slot_data(self) -> Mapping[str, Any]:
        return slot_data.build_slot_data(self)
