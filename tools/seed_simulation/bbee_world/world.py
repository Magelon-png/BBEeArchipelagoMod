"""Reference Archipelago world for the BBEe V1 region graph (issue #44).

This is a *simulation reference*, not the shipped apworld.  It implements
discovery 38 §3/§4/§7.1 against the committed catalogs and runs through the real
Archipelago generator, fill and sphere code at version 0.6.8.

Logic items and the catalog classification
------------------------------------------
The catalog calls the Progressive Mind Upgrade and the 42 mind crystals
``useful``.  Archipelago's ``CollectionState`` only collects items whose
classification contains ``progression`` (``Item.advancement``), and the fill
only protects advancement items under ``accessibility: full``.  Because those
families gate their own locations, the reference world classifies them as
``progression | useful``.  This is the world contract the measured bands rely
on; the catalog labels do not change (see discovery 38 §5.7).
"""

from __future__ import annotations

from collections.abc import Mapping
from typing import Any

from BaseClasses import Item, ItemClassification, Location, Region
from Options import OptionError
from worlds.AutoWorld import World

from . import data
from .options import BBeeOptions, DifficultyModel

GAME = data.GAME

CHARACTER_NAMES = frozenset(item.name for item in data.CHARACTER_ITEM_BY_ACTOR.values())
ZONE_ACCESS_NAMES = frozenset(item.name for item in data.ZONE_ACCESS_ITEM_BY_ZONE.values())
MIND_GATE_NAMES = frozenset(
    (data.MIND_UPGRADE_ITEM.name, *(item.name for item in data.CRYSTAL_ITEM_BY_ID.values()))
)
POTENTIAL_NAMES = frozenset(
    item.name for items in data.POTENTIAL_ITEMS_BY_ACTOR.values() for item in items
)
TRAP_NAMES = frozenset(item.name for item in data.TRAP_ITEMS)
FILLER_NAMES = frozenset(item.name for item in data.FILLER_ITEMS)

ZONES = tuple(range(1, 7))
MIND_BAND_COUNT = 10
MIND_LEVELS_PER_BAND = 5


class BBeeLocation(Location):
    game = GAME


class BBeeItem(Item):
    game = GAME


class BBeeWorld(World):
    """BlazBlue Entropy Effect — V1 region-graph reference world."""

    game = GAME
    options_dataclass = BBeeOptions
    options: BBeeOptions
    item_name_to_id = dict(data.ITEM_NAME_TO_ID)
    location_name_to_id = dict(data.LOCATION_NAME_TO_ID)
    origin_region_name = "Menu"

    # ------------------------------------------------------------------
    # Generation setup
    # ------------------------------------------------------------------

    def generate_early(self) -> None:
        owned_tags = set(self.options.dlc_owned.value)
        self.entitled_actors: list[int] = data.entitled_actors(
            owned_tags, bool(self.options.include_collab_characters.value)
        )
        if not self.entitled_actors:
            raise OptionError("No entitled actors: enable at least one DLC pack or a non-DLC actor set.")

        chosen = int(self.options.starting_character.value)
        if chosen == 0:
            self.starting_actor = self.random.choice(self.entitled_actors)
        elif chosen in self.entitled_actors:
            self.starting_actor = chosen
        else:
            raise OptionError(
                f"starting_character {chosen} is not in the entitled actor set {sorted(self.entitled_actors)}"
            )

        # #37/#23: the starting character is a precollected *event* (code None),
        # never a coded item in start_inventory and never placed in the pool.
        self.multiworld.push_precollected(
            BBeeItem(
                data.CHARACTER_ITEM_BY_ACTOR[self.starting_actor].name,
                ItemClassification.progression,
                None,
                self.player,
            )
        )

    # ------------------------------------------------------------------
    # Regions and locations
    # ------------------------------------------------------------------

    def create_regions(self) -> None:
        menu = Region("Menu", self.player, self.multiworld)
        self.multiworld.regions.append(menu)

        self.zone_regions: dict[tuple[int, int], Region] = {}
        self.zone1_locations: list[Location] = []
        self.clear_locations: list[Location] = []

        for actor in self.entitled_actors:
            previous: Region = menu
            for zone in ZONES:
                region = Region(data.region_zone_name(actor, zone), self.player, self.multiworld)
                self.multiworld.regions.append(region)
                self.zone_regions[(actor, zone)] = region

                zone_location = self._add_location(region, data.ZONE_LOCATION[(actor, zone)])
                if zone == 1:
                    self.zone1_locations.append(zone_location)
                if zone <= 4:
                    for boss_location in data.ZONE_BOSS_LOCATIONS[(actor, zone)]:
                        self._add_location(region, boss_location)
                if zone == 4:
                    self.clear_locations.append(self._add_location(region, data.CLEAR_LOCATION[actor]))

                previous = region

        susanoo = Region("Susanoo", self.player, self.multiworld)
        self.multiworld.regions.append(susanoo)
        self._add_location(susanoo, data.SHARED_BOSS_LOCATIONS[503301])

        expert_bosses = Region("Expert Bosses", self.player, self.multiworld)
        self.multiworld.regions.append(expert_bosses)
        self._add_location(expert_bosses, data.SHARED_BOSS_LOCATIONS[503601])
        self._add_location(expert_bosses, data.SHARED_BOSS_LOCATIONS[503401])

        self.mind_band_regions: list[Region] = []
        for band in range(1, MIND_BAND_COUNT + 1):
            region = Region(f"Mind Band {band}", self.player, self.multiworld)
            self.multiworld.regions.append(region)
            self.mind_band_regions.append(region)
            first_level = (band - 1) * MIND_LEVELS_PER_BAND + 1
            for level in range(first_level, first_level + MIND_LEVELS_PER_BAND):
                location = data.MIND_LEVEL_LOCATION.get(level)
                if location is not None:
                    self._add_location(region, location)

        self.crystal_regions: dict[int, Region] = {}
        for crystal_id in sorted(data.CRYSTAL_LOCATION):
            region = Region(data.region_crystal_name(crystal_id), self.player, self.multiworld)
            self.multiworld.regions.append(region)
            self.crystal_regions[crystal_id] = region
            self._add_location(region, data.CRYSTAL_LOCATION[crystal_id])

        self.tactics_region = Region("Tactics", self.player, self.multiworld)
        self.multiworld.regions.append(self.tactics_region)
        for threshold in sorted(data.TACTICS_LOCATION):
            self._add_location(self.tactics_region, data.TACTICS_LOCATION[threshold])

        # Event regions carry the milestone rules, exactly as in discovery 38 §3.2.
        # They are connected from the zone regions below, so the entrance rules
        # are ordinary reachability and do not need AP indirect conditions.
        self.post_first_run_region = Region("Post First Run", self.player, self.multiworld)
        self.post_clear_region = Region("Post Clear", self.player, self.multiworld)
        self.multiworld.regions += [self.post_first_run_region, self.post_clear_region]
        self.post_first_run_region.add_event("Post First Run")
        self.post_clear_region.add_event("Post Clear")

        self.susanoo_region = susanoo
        self.expert_boss_region = expert_bosses

    def _add_location(self, region: Region, definition: data.LocationDef) -> Location:
        location = BBeeLocation(self.player, definition.name, definition.location_id, region)
        region.locations.append(location)
        return location

    # ------------------------------------------------------------------
    # Rules
    # ------------------------------------------------------------------

    def set_rules(self) -> None:
        menu = self.get_region("Menu")

        for actor in self.entitled_actors:
            character_name = data.CHARACTER_ITEM_BY_ACTOR[actor].name
            menu.connect(
                self.zone_regions[(actor, 1)],
                f"Menu -> {data.region_zone_name(actor, 1)}",
                lambda state, name=character_name: state.has(name, self.player),
            )
            for zone in range(2, 7):
                self.zone_regions[(actor, zone - 1)].connect(
                    self.zone_regions[(actor, zone)],
                    f"{data.region_zone_name(actor, zone - 1)} -> {data.region_zone_name(actor, zone)}",
                    self._zone_entry_rule(zone),
                )
            self.zone_regions[(actor, 1)].connect(
                self.post_first_run_region,
                f"{data.region_zone_name(actor, 1)} -> Post First Run",
            )
            self.zone_regions[(actor, 4)].connect(
                self.post_clear_region,
                f"{data.region_zone_name(actor, 4)} -> Post Clear",
            )
            self.zone_regions[(actor, 5)].connect(
                self.susanoo_region, f"{data.region_zone_name(actor, 5)} -> Susanoo"
            )
            self.zone_regions[(actor, 6)].connect(
                self.expert_boss_region, f"{data.region_zone_name(actor, 6)} -> Expert Bosses"
            )

        for band, region in enumerate(self.mind_band_regions, start=1):
            if band == 1:
                menu.connect(
                    region,
                    f"Menu -> Mind Band {band}",
                    lambda state: state.has(data.MIND_UPGRADE_ITEM.name, self.player, 1)
                    and state.has("Post First Run", self.player),
                )
            else:
                self.mind_band_regions[band - 2].connect(
                    region,
                    f"Mind Band {band - 1} -> Mind Band {band}",
                    lambda state, copies=band: state.has(data.MIND_UPGRADE_ITEM.name, self.player, copies),
                )

        for crystal_id, region in self.crystal_regions.items():
            item_name = data.CRYSTAL_ITEM_BY_ID[crystal_id].name
            menu.connect(
                region,
                f"Menu -> {data.region_crystal_name(crystal_id)}",
                lambda state, name=item_name: state.has(name, self.player)
                and state.has("Post First Run", self.player),
            )

        menu.connect(
            self.tactics_region,
            "Menu -> Tactics",
            lambda state: state.has("Post Clear", self.player),
        )

        # Completion is the 3-distinct-clear rule.  It is evaluated after a
        # sweep, so can_reach is safe here and does not gate an entrance.
        self.set_completion_rule(
            lambda state: sum(state.can_reach(location) for location in self.clear_locations) >= 3
        )

    def _zone_entry_rule(self, zone: int):
        item_name = data.ZONE_ACCESS_ITEM_BY_ZONE[zone].name
        if zone == 5:
            return lambda state: state.has(item_name, self.player) and self._can_use_master(state)
        if zone == 6:
            return lambda state: state.has(item_name, self.player) and self._can_use_expert(state)
        return lambda state: state.has(item_name, self.player)

    def _forced_max(self) -> bool:
        return int(self.options.difficulty_model.value) == DifficultyModel.option_forced_max

    def _can_use_master(self, state) -> bool:
        return self._forced_max() or state.has("Post First Run", self.player)

    def _can_use_expert(self, state) -> bool:
        return self._forced_max() or state.has("Post Clear", self.player)

    # ------------------------------------------------------------------
    # Items
    # ------------------------------------------------------------------

    def create_items(self) -> None:
        pool: list[str] = []

        for actor in self.entitled_actors:
            if actor != self.starting_actor:
                pool.append(data.CHARACTER_ITEM_BY_ACTOR[actor].name)
            pool.extend(item.name for item in data.POTENTIAL_ITEMS_BY_ACTOR[actor])

        pool.extend(item.name for _, item in sorted(data.ZONE_ACCESS_ITEM_BY_ZONE.items()))
        pool.extend([data.MIND_UPGRADE_ITEM.name] * data.MIND_UPGRADE_ITEM.max_copies)
        pool.extend(item.name for _, item in sorted(data.CRYSTAL_ITEM_BY_ID.items()))

        location_count = sum(
            1 for location in self.multiworld.get_locations(self.player) if location.address is not None
        )
        remaining = location_count - len(pool)
        if remaining < 0:
            raise OptionError(
                f"The logic item pool ({len(pool)}) is larger than the location count ({location_count})."
            )

        trap_percentage = int(self.options.trap_percentage.value)
        trap_count = (remaining * trap_percentage + 50) // 100
        filler_count = remaining - trap_count
        pool.extend(self._repeat_trap_items(trap_count))
        pool.extend(self._repeat_filler_items(filler_count))

        if len(pool) != location_count:
            raise OptionError(
                f"Item pool ({len(pool)}) and location count ({location_count}) differ; "
                f"remaining={remaining}, traps={trap_count}, filler={filler_count}."
            )

        self.multiworld.itempool += [self.create_item(name) for name in pool]

    @staticmethod
    def _split(total: int, weights: tuple[int, ...]) -> list[int]:
        """Largest-remainder split so the parts always sum to ``total``."""
        if total <= 0:
            return [0] * len(weights)
        weight_sum = sum(weights)
        raw = [total * weight / weight_sum for weight in weights]
        parts = [int(value) for value in raw]
        remainder = total - sum(parts)
        order = sorted(range(len(weights)), key=lambda index: raw[index] - parts[index], reverse=True)
        for index in order[:remainder]:
            parts[index] += 1
        return parts

    def _repeat_trap_items(self, total: int) -> list[str]:
        short, burst, run = self._split(total, (27, 20, 14))
        return (
            [data.TRAP_ITEMS[0].name] * short
            + [data.TRAP_ITEMS[1].name] * burst
            + [data.TRAP_ITEMS[2].name] * run
        )

    def _repeat_filler_items(self, total: int) -> list[str]:
        exchange, repair = self._split(total, (28, 27))
        return [data.FILLER_ITEMS[0].name] * exchange + [data.FILLER_ITEMS[1].name] * repair

    def create_item(self, name: str) -> BBeeItem:
        definition = data.ITEM_BY_NAME.get(name)
        if definition is None:
            return BBeeItem(name, ItemClassification.progression, None, self.player)
        if name in CHARACTER_NAMES or name in ZONE_ACCESS_NAMES:
            classification = ItemClassification.progression
        elif name in MIND_GATE_NAMES:
            # See the module docstring: these families gate locations, so they
            # must be advancement even though the catalog calls them useful.
            classification = ItemClassification.progression | ItemClassification.useful
        elif name in POTENTIAL_NAMES:
            classification = ItemClassification.useful
        elif name in TRAP_NAMES:
            classification = ItemClassification.trap
        elif name in FILLER_NAMES:
            classification = ItemClassification.filler
        else:  # pragma: no cover - the catalog is exhaustive
            raise KeyError(f"Unknown item classification for {name!r}")
        return BBeeItem(name, classification, definition.item_id, self.player)

    def get_filler_item_name(self) -> str:
        return data.FILLER_ITEMS[0].name

    @staticmethod
    def character_and_zone_item_names() -> frozenset[str]:
        """Item names that must be reachable early (goal-critical progression)."""
        return CHARACTER_NAMES | ZONE_ACCESS_NAMES

    # ------------------------------------------------------------------
    # Slot data
    # ------------------------------------------------------------------

    def fill_slot_data(self) -> Mapping[str, Any]:
        return {
            "schema_version": 1,
            "starting_character": self.starting_actor,
            "characters": list(self.entitled_actors),
            "dlc_owned": sorted(self.options.dlc_owned.value),
            "include_collab_characters": bool(self.options.include_collab_characters.value),
            "difficulty_model": int(self.options.difficulty_model.value),
            "trap_percentage": int(self.options.trap_percentage.value),
            "item_ids": {str(item.item_id): item.key for item in data.ITEM_DEFS},
            "location_ids": {str(location.location_id): location.key for location in data.LOCATION_DEFS},
        }
