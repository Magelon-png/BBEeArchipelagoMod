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
    CHARACTER_OPTION_VALUES,
    CharacterCount,
    CharacterList,
    CharacterSelection,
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
            [
                DlcOwned,
                IncludeCollabCharacters,
                CharacterSelection,
                CharacterCount,
                CharacterList,
                StartingCharacter,
            ],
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
    """BlazBlue Entropy Effect - Breed runs as an Archipelago game.

    The logic is a linear six-zone chain per included character. The starting
    character is drawn per slot from the included actor set and precollected as
    an event item (code ``None``) for logic only; the mod grants it from
    ``slot_data.starting_character``. The victory condition is the selected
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

    eligible_actors: list[int]
    included_actors: list[int]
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
        self.eligible_actors = data.entitled_actors(
            owned_tags, bool(self.options.include_collab_characters.value)
        )
        if not self.eligible_actors:
            raise OptionError(
                "No entitled actors: enable at least one DLC pack or "
                "include_collab_characters."
            )

        self.included_actors = self._resolve_included_actors()
        self._resolve_starting_character()

        # Reflect the resolved draw in the option so the spoiler/logs show the
        # actual actor instead of the "random" sentinel.
        self.options.starting_character.value = self.starting_actor
        self.placed_characters = [
            actor for actor in self.included_actors if actor != self.starting_actor
        ]
        self.dlc_characters = [
            actor for actor in self.included_actors if actor in data.DLC_ACTORS
        ]
        self._resolve_goal()

    def _resolve_included_actors(self) -> list[int]:
        """Resolve the seed's included set from the selection options.

        ``all`` keeps the previous behaviour (every eligible actor). ``random``
        and ``manual`` only narrow the eligible set, so an unowned DLC actor or a
        disabled collab character can never be included.
        """

        selection = self.options.character_selection.current_key

        if selection == "all":
            return list(self.eligible_actors)

        if selection == "random":
            count = int(self.options.character_count.value)
            if not 1 <= count <= len(self.eligible_actors):
                raise OptionError(
                    f"character_count {count} is outside 1..{len(self.eligible_actors)}, "
                    "the number of characters these options entitle you to; lower the "
                    "count or add a DLC pack to dlc_owned / enable "
                    "include_collab_characters"
                )
            return sorted(self.random.sample(self.eligible_actors, count))

        if selection != "manual":  # pragma: no cover - Choice guards this
            raise OptionError(
                f"character_selection {selection!r} is not a supported selection"
            )

        if bool(getattr(self.options.character_list, "duplicate_keys", False)):
            raise OptionError(
                "character_list contains a duplicate character; list each character once"
            )
        keys = sorted(self.options.character_list.value)
        if not keys:
            raise OptionError(
                "character_list is empty; add at least one character or use "
                "character_selection: all"
            )
        unknown = [key for key in keys if key not in CHARACTER_OPTION_VALUES]
        if unknown:
            raise OptionError(
                f"character_list has unknown character(s) {unknown}; use the lowercase "
                "names from the YAML template"
            )

        included: list[int] = []
        for key in keys:
            actor = CHARACTER_OPTION_VALUES[key]
            if actor not in self.eligible_actors:
                self._raise_ineligible("character_list", key, actor)
            included.append(actor)
        return sorted(included)

    def _resolve_starting_character(self) -> None:
        chosen = int(self.options.starting_character.value)
        if chosen == 0:
            # Draw from the included set, never from every defined option: AP's
            # built-in random can pick an actor the selection excluded.
            self.starting_actor = self.random.choice(self.included_actors)
        elif chosen in self.included_actors:
            self.starting_actor = chosen
        elif chosen in self.eligible_actors:
            raise OptionError(
                f"starting_character {data.ACTOR_NAMES[chosen]} ({chosen}) is eligible "
                "but not included by character_selection; add it to character_list or "
                "choose another actor. Included actors: "
                f"{sorted(self.included_actors)}"
            )
        else:
            self._raise_ineligible("starting_character", str(chosen), chosen)

    def _raise_ineligible(self, option: str, label: str, actor: int) -> None:
        dlc_tag = data.DLC_TAG_BY_ACTOR.get(actor)
        if dlc_tag is not None:
            raise OptionError(
                f"{option} {label} ({actor}) requires '{dlc_tag}' in dlc_owned; add it "
                f"or choose another actor. Eligible actors: {sorted(self.eligible_actors)}"
            )
        if actor in data.COLLAB_ACTORS:
            raise OptionError(
                f"{option} {label} ({data.ACTOR_NAMES[actor]}) requires "
                "include_collab_characters: true; enable it or choose another actor. "
                f"Eligible actors: {sorted(self.eligible_actors)}"
            )
        raise OptionError(
            f"{option} {label} ({actor}) is not a known eligible actor. "
            f"Eligible actors: {sorted(self.eligible_actors)}"
        )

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
            if not 1 <= count <= len(self.included_actors):
                raise OptionError(
                    "goal_character_count "
                    f"{count} is outside 1..{len(self.included_actors)}, the number of "
                    "characters this seed includes; lower the count or include more "
                    "characters with character_selection / character_count / "
                    "character_list"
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
            # Draw from the included set, never from every defined option: AP's
            # built-in random can pick an actor the selection excluded.
            self.goal_actor = self.random.choice(self.included_actors)
        elif chosen in self.included_actors:
            self.goal_actor = chosen
        elif chosen in self.eligible_actors:
            raise OptionError(
                f"goal_specific_character {data.ACTOR_NAMES[chosen]} ({chosen}) is "
                "eligible but not included by character_selection; add it to "
                "character_list or choose another actor. Included actors: "
                f"{sorted(self.included_actors)}"
            )
        else:
            self._raise_ineligible("goal_specific_character", str(chosen), chosen)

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
