"""Static catalog for the BlazBlue Entropy Effect Archipelago world.

The tables in this module are generated from the committed catalogs in
``docs/data`` by ``tools/apworld/generate_world_data.py``.  The generated blocks
are the *only* place where the numeric AP ids and canonical keys live; the rest
of the world derives its structures from them.

Regeneration (from the repository root)::

    python tools/apworld/generate_world_data.py --write

The test suite regenerates the blocks and fails when this file is stale.
"""

from __future__ import annotations

from dataclasses import dataclass
from math import ceil

GAME = "BlazBlue Entropy Effect"
WORLD_ID = "bbee"

ZONES: tuple[int, ...] = (1, 2, 3, 4, 5, 6)
MIND_LEVELS_PER_BAND = 5
MIND_LEVEL_CAP = 50
MIND_TIER_COUNT = len(ZONES)
TACTICS_THRESHOLDS: tuple[int, ...] = (15, 30, 45, 60, 75, 90, 105, 120, 135, 150)
SHARED_BOSS_IDS: tuple[int, ...] = (503301, 503601, 503401)

POST_FIRST_RUN_EVENT = "Post First Run"
POST_CLEAR_EVENT = "Post Clear"


def mind_level_tier(level: int) -> int:
    """Return the zone tier (1..``MIND_TIER_COUNT``) that paces a raw Mind level.

    The 49 level checks (2..50) are split into six tiers aligned with the six
    zones, spread as evenly as possible: 8/8/8/8/8/9.  Deriving the tier from
    ``MIND_LEVEL_CAP`` and ``ZONES`` keeps the split correct if either changes.
    """

    if level < 2 or level > MIND_LEVEL_CAP:
        raise ValueError(f"Mind level {level} has no tier (valid: 2..{MIND_LEVEL_CAP})")
    return min(
        MIND_TIER_COUNT,
        ceil((level - 1) * MIND_TIER_COUNT / (MIND_LEVEL_CAP - 1)),
    )


MIND_LEVEL_TIER: dict[int, int] = {
    level: mind_level_tier(level) for level in range(2, MIND_LEVEL_CAP + 1)
}
MIND_TIER_LEVELS: dict[int, tuple[int, ...]] = {
    tier: tuple(level for level, level_tier in MIND_LEVEL_TIER.items() if level_tier == tier)
    for tier in ZONES
}
MIND_TIER_SIZES: tuple[int, ...] = tuple(
    len(MIND_TIER_LEVELS[tier]) for tier in ZONES
)

# Retired ids and keys are never reused (append-only contract, discovery 23 §10.1
# and discovery 24 §9).  They are kept here so the catalog tests can assert it.
RETIRED_ITEM_IDS: frozenset[int] = frozenset(
    {
        6200018,
        # The five distinct zone keys were replaced by one Progressive Zone
        # Access item (#140).  Their ids and keys are never reused.
        6206001,
        6206002,
        6206003,
        6206004,
        6206005,
        # The zone trap was replaced by the 5-room debuff burst (#159).  Its id
        # and key are never reused; a 4.x ledger may still hold a legacy row.
        6204002,
    }
)
RETIRED_LOCATION_IDS: frozenset[int] = frozenset(
    {6304001, 6306019, 6306022, 6306033, 6307001}
)
RETIRED_ITEM_KEYS: frozenset[str] = frozenset(
    {
        "bbee_item_bootstrap_character",
        "bbee_item_zone_access_2",
        "bbee_item_zone_access_3",
        "bbee_item_zone_access_4",
        "bbee_item_zone_access_5",
        "bbee_item_zone_access_6",
        "bbee_item_trap_zone",
    }
)
RETIRED_LOCATION_KEYS: frozenset[str] = frozenset(
    {
        "bbee_start",
        "bbee_mind_level_1",
        "bbee_mind_crystal_24",
        "bbee_mind_crystal_33",
        "bbee_mind_crystal_45",
    }
)


class CatalogError(ValueError):
    """The committed catalogs are inconsistent with the world's contract."""


@dataclass(frozen=True)
class ItemDef:
    item_id: int
    key: str
    name: str
    category: str
    max_copies: int


@dataclass(frozen=True)
class LocationDef:
    location_id: int
    key: str
    name: str
    family: str
    character: int | None


# ---------------------------------------------------------------------------
# Items (generated from docs/data/23-item_catalog.csv)
# ---------------------------------------------------------------------------

ITEM_ROWS: tuple[tuple[int, str, str, str, int], ...] = (
    # BEGIN GENERATED ITEM_ROWS
    (6200001, 'bbee_item_character_100101', 'Character: Ragna the Bloodedge', 'progression', 1),
    (6200002, 'bbee_item_character_100201', 'Character: Jin Kisaragi', 'progression', 1),
    (6200003, 'bbee_item_character_100301', 'Character: Noel Vermillion', 'progression', 1),
    (6200004, 'bbee_item_character_100401', 'Character: Rachel Alucard', 'progression', 1),
    (6200005, 'bbee_item_character_100501', 'Character: Taokaka', 'progression', 1),
    (6200006, 'bbee_item_character_101101', 'Character: Hakumen', 'progression', 1),
    (6200007, 'bbee_item_character_101401', 'Character: Hazama', 'progression', 1),
    (6200008, 'bbee_item_character_101801', 'Character: Platinum the Trinity', 'progression', 1),
    (6200009, 'bbee_item_character_102201', 'Character: Bullet', 'progression', 1),
    (6200010, 'bbee_item_character_102501', 'Character: Kokonoe', 'progression', 1),
    (6200011, 'bbee_item_character_102801', 'Character: Λ-No.11-', 'progression', 1),
    (6200012, 'bbee_item_character_102901', 'Character: Hibiki Kohaku', 'progression', 1),
    (6200013, 'bbee_item_character_103101', 'Character: Naoto Kurogane', 'progression', 1),
    (6200014, 'bbee_item_character_103401', 'Character: Es', 'progression', 1),
    (6200015, 'bbee_item_character_103501', 'Character: Mai Natsume', 'progression', 1),
    (6200016, 'bbee_item_character_103701', 'Character: ICEY', 'progression', 1),
    (6200017, 'bbee_item_character_103801', 'Character: The Prisoner', 'progression', 1),
    (6201001, 'bbee_item_potential_100101_1', 'Ragna the Bloodedge - Attack', 'useful', 1),
    (6201002, 'bbee_item_potential_100101_2', 'Ragna the Bloodedge - Inferno Divider', 'useful', 1),
    (6201003, 'bbee_item_potential_100101_4', 'Ragna the Bloodedge - Heavy Strike', 'useful', 1),
    (6201004, 'bbee_item_potential_100101_7', 'Ragna the Bloodedge - Carnage Scissors', 'useful', 1),
    (6201005, 'bbee_item_potential_100101_8', 'Ragna the Bloodedge - Blood Scythe', 'useful', 1),
    (6201006, 'bbee_item_potential_100101_9', 'Ragna the Bloodedge - Black Onslaught', 'useful', 1),
    (6201007, 'bbee_item_potential_100101_10', 'Ragna the Bloodedge - Devoured by Darkness', 'useful', 1),
    (6201008, 'bbee_item_potential_100101_13', 'Ragna the Bloodedge - Jump', 'useful', 1),
    (6201009, 'bbee_item_potential_100101_19', 'Ragna the Bloodedge - Dash', 'useful', 1),
    (6201010, 'bbee_item_potential_100101_20', 'Ragna the Bloodedge - Dash Attack', 'useful', 1),
    (6201011, 'bbee_item_potential_100101_23', 'Ragna the Bloodedge - Universal Enhancement', 'useful', 1),
    (6201012, 'bbee_item_potential_100201_2', 'Jin Kisaragi - Fubuki /Sekkajin', 'useful', 1),
    (6201013, 'bbee_item_potential_100201_4', 'Jin Kisaragi - Hyouten Danka', 'useful', 1),
    (6201014, 'bbee_item_potential_100201_6', 'Jin Kisaragi - Crystal Moonstorm', 'useful', 1),
    (6201015, 'bbee_item_potential_100201_7', 'Jin Kisaragi - Touga Hyoujin', 'useful', 1),
    (6201016, 'bbee_item_potential_100201_8', 'Jin Kisaragi - Hiyoku Getsumei', 'useful', 1),
    (6201017, 'bbee_item_potential_100201_9', 'Jin Kisaragi - Kokuujin: Yukikaze', 'useful', 1),
    (6201018, 'bbee_item_potential_100201_10', 'Jin Kisaragi - Rengoku Hyouya', 'useful', 1),
    (6201019, 'bbee_item_potential_100201_13', 'Jin Kisaragi - Jump', 'useful', 1),
    (6201020, 'bbee_item_potential_100201_19', 'Jin Kisaragi - Dash', 'useful', 1),
    (6201021, 'bbee_item_potential_100201_23', 'Jin Kisaragi - Universal Enhancement Ⅱ', 'useful', 1),
    (6201022, 'bbee_item_potential_100201_31', 'Jin Kisaragi - Universal Enhancement Ⅰ', 'useful', 1),
    (6201023, 'bbee_item_potential_100301_1', 'Noel Vermillion - Attack', 'useful', 1),
    (6201024, 'bbee_item_potential_100301_2', 'Noel Vermillion - Type XIII: Revolver Blast', 'useful', 1),
    (6201025, 'bbee_item_potential_100301_8', 'Noel Vermillion - Quick Reload', 'useful', 1),
    (6201026, 'bbee_item_potential_100301_9', 'Noel Vermillion - Shroud Fall', 'useful', 1),
    (6201027, 'bbee_item_potential_100301_10', 'Noel Vermillion - Zero-gun: Sleipnir', 'useful', 1),
    (6201028, 'bbee_item_potential_100301_13', 'Noel Vermillion - Jump', 'useful', 1),
    (6201029, 'bbee_item_potential_100301_19', 'Noel Vermillion - Dash', 'useful', 1),
    (6201030, 'bbee_item_potential_100301_23', 'Noel Vermillion - Universal Enhancement', 'useful', 1),
    (6201031, 'bbee_item_potential_100301_31', 'Noel Vermillion - Zero-gun: Fenrir/Bullet Rain', 'useful', 1),
    (6201032, 'bbee_item_potential_100401_1', 'Rachel Alucard - Attack', 'useful', 1),
    (6201033, 'bbee_item_potential_100401_2', 'Rachel Alucard - Tiny Lobelia', 'useful', 1),
    (6201034, 'bbee_item_potential_100401_7', 'Rachel Alucard - Sword Iris', 'useful', 1),
    (6201035, 'bbee_item_potential_100401_8', 'Rachel Alucard - Tempest Dahlia', 'useful', 1),
    (6201036, 'bbee_item_potential_100401_9', 'Rachel Alucard - Clownish Calendula', 'useful', 1),
    (6201037, 'bbee_item_potential_100401_13', 'Rachel Alucard - Jump', 'useful', 1),
    (6201038, 'bbee_item_potential_100401_19', 'Rachel Alucard - Dash', 'useful', 1),
    (6201039, 'bbee_item_potential_100401_21', 'Rachel Alucard - Ivy Blossom', 'useful', 1),
    (6201040, 'bbee_item_potential_100401_22', 'Rachel Alucard - George XIII', 'useful', 1),
    (6201041, 'bbee_item_potential_100401_23', 'Rachel Alucard - Universal Enhancement', 'useful', 1),
    (6201042, 'bbee_item_potential_100401_31', 'Rachel Alucard - Silpheed', 'useful', 1),
    (6201043, 'bbee_item_potential_100401_32', 'Rachel Alucard - Connecting to Congenital Border', 'useful', 1),
    (6201044, 'bbee_item_potential_100501_2', 'Taokaka - Fervent Kaka Knock!', 'useful', 1),
    (6201045, 'bbee_item_potential_100501_3', 'Taokaka - Watch your feet!', 'useful', 1),
    (6201046, 'bbee_item_potential_100501_4', 'Taokaka - Heavy Strike', 'useful', 1),
    (6201047, 'bbee_item_potential_100501_7', 'Taokaka - Spinny-Spinny!', 'useful', 1),
    (6201048, 'bbee_item_potential_100501_8', 'Taokaka - Falling Cat!', 'useful', 1),
    (6201049, 'bbee_item_potential_100501_9', 'Taokaka - Attack Meow Pow!', 'useful', 1),
    (6201050, 'bbee_item_potential_100501_15', 'Taokaka - Jump', 'useful', 1),
    (6201051, 'bbee_item_potential_100501_19', 'Taokaka - Dash', 'useful', 1),
    (6201052, 'bbee_item_potential_100501_21', 'Taokaka - Dancing Edge', 'useful', 1),
    (6201053, 'bbee_item_potential_100501_33', 'Taokaka - Almost Becoming Two!', 'useful', 1),
    (6201054, 'bbee_item_potential_101101_1', 'Hakumen - Kandachi', 'useful', 1),
    (6201055, 'bbee_item_potential_101101_4', 'Hakumen - Zantetsu / Kandachi', 'useful', 1),
    (6201056, 'bbee_item_potential_101101_7', 'Hakumen - Kokuujin: Yukikaze', 'useful', 1),
    (6201057, 'bbee_item_potential_101101_9', 'Hakumen - Kokuujin: Jinrai', 'useful', 1),
    (6201058, 'bbee_item_potential_101101_10', 'Hakumen - Kokuujin: Shippu', 'useful', 1),
    (6201059, 'bbee_item_potential_101101_13', 'Hakumen - Jump', 'useful', 1),
    (6201060, 'bbee_item_potential_101101_19', 'Hakumen - Isaha', 'useful', 1),
    (6201061, 'bbee_item_potential_101101_21', 'Hakumen - Yanagi', 'useful', 1),
    (6201062, 'bbee_item_potential_101101_22', 'Hakumen - Shiden', 'useful', 1),
    (6201063, 'bbee_item_potential_101101_23', 'Hakumen - Universal Enhancement', 'useful', 1),
    (6201064, 'bbee_item_potential_101401_1', 'Hazama - Vengeful Viper', 'useful', 1),
    (6201065, 'bbee_item_potential_101401_2', "Hazama - Serpent's Snare [2]", 'useful', 1),
    (6201066, 'bbee_item_potential_101401_3', "Hazama - Serpent's Snare [3]", 'useful', 1),
    (6201067, 'bbee_item_potential_101401_7', "Hazama - The Serpent's Unholy Wrath", 'useful', 1),
    (6201068, 'bbee_item_potential_101401_8', "Hazama - Serpent's Infernal Rapture", 'useful', 1),
    (6201069, 'bbee_item_potential_101401_9', 'Hazama - Horde of Hungry Souls', 'useful', 1),
    (6201070, 'bbee_item_potential_101401_13', 'Hazama - Jump / Dash', 'useful', 1),
    (6201071, 'bbee_item_potential_101401_23', 'Hazama - Universal Enhancement', 'useful', 1),
    (6201072, 'bbee_item_potential_101401_31', 'Hazama - Ouroboros', 'useful', 1),
    (6201073, 'bbee_item_potential_101801_1', 'Platinum the Trinity - Fortune Star', 'useful', 1),
    (6201074, 'bbee_item_potential_101801_7', 'Platinum the Trinity - Magical Symphony', 'useful', 1),
    (6201075, 'bbee_item_potential_101801_8', 'Platinum the Trinity - Dream Sally', 'useful', 1),
    (6201076, 'bbee_item_potential_101801_9', 'Platinum the Trinity - Cure Dot Typhoon', 'useful', 1),
    (6201077, 'bbee_item_potential_101801_13', 'Platinum the Trinity - Jump', 'useful', 1),
    (6201078, 'bbee_item_potential_101801_19', 'Platinum the Trinity - Dash', 'useful', 1),
    (6201079, 'bbee_item_potential_101801_20', 'Platinum the Trinity - Dash Attack', 'useful', 1),
    (6201080, 'bbee_item_potential_101801_31', 'Platinum the Trinity - Precious Rune', 'useful', 1),
    (6201081, 'bbee_item_potential_101801_39', 'Platinum the Trinity - Prismatic Signal', 'useful', 1),
    (6201082, 'bbee_item_potential_102201_1', 'Bullet - Attack', 'useful', 1),
    (6201083, 'bbee_item_potential_102201_4', 'Bullet - Piercing Engage', 'useful', 1),
    (6201084, 'bbee_item_potential_102201_7', 'Bullet - Cannon Vent Slam', 'useful', 1),
    (6201085, 'bbee_item_potential_102201_8', 'Bullet - Snap Hands Fist', 'useful', 1),
    (6201086, 'bbee_item_potential_102201_13', 'Bullet - Jump', 'useful', 1),
    (6201087, 'bbee_item_potential_102201_19', 'Bullet - Dash', 'useful', 1),
    (6201088, 'bbee_item_potential_102201_21', 'Bullet - After Burner', 'useful', 1),
    (6201089, 'bbee_item_potential_102201_31', 'Bullet - Universal Enhancement', 'useful', 1),
    (6201090, 'bbee_item_potential_102201_34', 'Bullet - Lock On', 'useful', 1),
    (6201091, 'bbee_item_potential_102201_36', 'Bullet - Blast Cartridge', 'useful', 1),
    (6201092, 'bbee_item_potential_102201_37', 'Bullet - Hard Kill Bringer', 'useful', 1),
    (6201093, 'bbee_item_potential_102501_1', 'Kokonoe - Attack', 'useful', 1),
    (6201094, 'bbee_item_potential_102501_2', 'Kokonoe - Broken Bunker Assault v3.14', 'useful', 1),
    (6201095, 'bbee_item_potential_102501_3', 'Kokonoe - Universal Enhancement', 'useful', 1),
    (6201096, 'bbee_item_potential_102501_7', 'Kokonoe - Furious Decimator Avalanche v2.19', 'useful', 1),
    (6201097, 'bbee_item_potential_102501_8', "Kokonoe - Heaven's Judgement vE.83", 'useful', 1),
    (6201098, 'bbee_item_potential_102501_9', 'Kokonoe - Banishing Rays v7.10', 'useful', 1),
    (6201099, 'bbee_item_potential_102501_10', 'Kokonoe - Meteor Carpet Storm vE.24', 'useful', 1),
    (6201100, 'bbee_item_potential_102501_13', 'Kokonoe - Jump', 'useful', 1),
    (6201101, 'bbee_item_potential_102501_19', 'Kokonoe - Dash', 'useful', 1),
    (6201102, 'bbee_item_potential_102801_1', 'Λ-No.11- - Attack', 'useful', 1),
    (6201103, 'bbee_item_potential_102801_2', 'Λ-No.11- - Sword Summoner EX', 'useful', 1),
    (6201104, 'bbee_item_potential_102801_4', 'Λ-No.11- - Heavy Strike', 'useful', 1),
    (6201105, 'bbee_item_potential_102801_7', 'Λ-No.11- - Sword Summoner EX Elysium', 'useful', 1),
    (6201106, 'bbee_item_potential_102801_8', 'Λ-No.11- - Luminous Slave EX', 'useful', 1),
    (6201107, 'bbee_item_potential_102801_9', 'Λ-No.11- - Calamity Sword', 'useful', 1),
    (6201108, 'bbee_item_potential_102801_10', 'Λ-No.11- - Legacy Edge', 'useful', 1),
    (6201109, 'bbee_item_potential_102801_13', 'Λ-No.11- - Jump', 'useful', 1),
    (6201110, 'bbee_item_potential_102801_19', 'Λ-No.11- - Dash', 'useful', 1),
    (6201111, 'bbee_item_potential_102801_21', 'Λ-No.11- - Corsair Sabre', 'useful', 1),
    (6201112, 'bbee_item_potential_102801_22', 'Λ-No.11- - Act Parcer Tri: Cavalier', 'useful', 1),
    (6201113, 'bbee_item_potential_102801_23', 'Λ-No.11- - Universal Enhancement', 'useful', 1),
    (6201114, 'bbee_item_potential_102901_1', 'Hibiki Kohaku - Attack', 'useful', 1),
    (6201115, 'bbee_item_potential_102901_2', 'Hibiki Kohaku - Double Wing Rapid Cyclone', 'useful', 1),
    (6201116, 'bbee_item_potential_102901_4', 'Hibiki Kohaku - Heavy Strike', 'useful', 1),
    (6201117, 'bbee_item_potential_102901_7', 'Hibiki Kohaku - Oblivion Glaive', 'useful', 1),
    (6201118, 'bbee_item_potential_102901_8', 'Hibiki Kohaku - Pulverizing Fin', 'useful', 1),
    (6201119, 'bbee_item_potential_102901_9', 'Hibiki Kohaku - Black Thunder: "Ran', 'useful', 1),
    (6201120, 'bbee_item_potential_102901_10', 'Hibiki Kohaku - Endlos Lace', 'useful', 1),
    (6201121, 'bbee_item_potential_102901_15', 'Hibiki Kohaku - Jump', 'useful', 1),
    (6201122, 'bbee_item_potential_102901_19', 'Hibiki Kohaku - Dash', 'useful', 1),
    (6201123, 'bbee_item_potential_102901_21', 'Hibiki Kohaku - Dual Wing Double Smash', 'useful', 1),
    (6201124, 'bbee_item_potential_102901_22', 'Hibiki Kohaku - Staggering Cuts', 'useful', 1),
    (6201125, 'bbee_item_potential_102901_24', 'Hibiki Kohaku - Shadow Heel', 'useful', 1),
    (6201126, 'bbee_item_potential_103101_1', 'Naoto Kurogane - Attack', 'useful', 1),
    (6201127, 'bbee_item_potential_103101_2', 'Naoto Kurogane - Inferno Crusader', 'useful', 1),
    (6201128, 'bbee_item_potential_103101_7', 'Naoto Kurogane - Divine Reaper', 'useful', 1),
    (6201129, 'bbee_item_potential_103101_8', 'Naoto Kurogane - Divine Smasher', 'useful', 1),
    (6201130, 'bbee_item_potential_103101_13', 'Naoto Kurogane - Jump', 'useful', 1),
    (6201131, 'bbee_item_potential_103101_19', 'Naoto Kurogane - Dash', 'useful', 1),
    (6201132, 'bbee_item_potential_103101_20', 'Naoto Kurogane - Banishing Fang', 'useful', 1),
    (6201133, 'bbee_item_potential_103101_23', 'Naoto Kurogane - Universal Enhancement', 'useful', 1),
    (6201134, 'bbee_item_potential_103101_38', 'Naoto Kurogane - Blood Repulser', 'useful', 1),
    (6201135, 'bbee_item_potential_103101_39', 'Naoto Kurogane - Bloodedge', 'useful', 1),
    (6201136, 'bbee_item_potential_103401_1', 'Es - Attack', 'useful', 1),
    (6201137, 'bbee_item_potential_103401_2', 'Es - Type:Slasher "Mordred', 'useful', 1),
    (6201138, 'bbee_item_potential_103401_7', 'Es - Crest Arts', 'useful', 1),
    (6201139, 'bbee_item_potential_103401_8', 'Es - Type:Slasher "Bedivere', 'useful', 1),
    (6201140, 'bbee_item_potential_103401_13', 'Es - Jump', 'useful', 1),
    (6201141, 'bbee_item_potential_103401_18', 'Es - Type:Assaulter "Tristan', 'useful', 1),
    (6201142, 'bbee_item_potential_103401_19', 'Es - Dash', 'useful', 1),
    (6201143, 'bbee_item_potential_103401_21', 'Es - Type:Slasher "Gawain', 'useful', 1),
    (6201144, 'bbee_item_potential_103401_22', 'Es - Type:Slasher "Galahad', 'useful', 1),
    (6201145, 'bbee_item_potential_103401_23', 'Es - Universal Enhancement', 'useful', 1),
    (6201146, 'bbee_item_potential_103501_3', 'Mai Natsume - Thousand Spears', 'useful', 1),
    (6201147, 'bbee_item_potential_103501_4', 'Mai Natsume - Ayanishiki', 'useful', 1),
    (6201148, 'bbee_item_potential_103501_7', 'Mai Natsume - Exseal', 'useful', 1),
    (6201149, 'bbee_item_potential_103501_8', 'Mai Natsume - Maple Gust', 'useful', 1),
    (6201150, 'bbee_item_potential_103501_9', 'Mai Natsume - Falling Cherry Blossom Tempest', 'useful', 1),
    (6201151, 'bbee_item_potential_103501_13', 'Mai Natsume - Jump', 'useful', 1),
    (6201152, 'bbee_item_potential_103501_17', 'Mai Natsume - Airborne Attack', 'useful', 1),
    (6201153, 'bbee_item_potential_103501_19', 'Mai Natsume - Dash', 'useful', 1),
    (6201154, 'bbee_item_potential_103501_29', 'Mai Natsume - Floral Blizzard Blossom', 'useful', 1),
    (6201155, 'bbee_item_potential_103701_1', 'ICEY - Attack', 'useful', 1),
    (6201156, 'bbee_item_potential_103701_2', 'ICEY - Jump', 'useful', 1),
    (6201157, 'bbee_item_potential_103701_3', 'ICEY - Pummel', 'useful', 1),
    (6201158, 'bbee_item_potential_103701_4', 'ICEY - Electron Flow', 'useful', 1),
    (6201159, 'bbee_item_potential_103701_5', 'ICEY - Dance of Death', 'useful', 1),
    (6201160, 'bbee_item_potential_103701_8', 'ICEY - Lysis', 'useful', 1),
    (6201161, 'bbee_item_potential_103701_9', 'ICEY - Overload', 'useful', 1),
    (6201162, 'bbee_item_potential_103701_10', 'ICEY - Dash', 'useful', 1),
    (6201163, 'bbee_item_potential_103701_11', 'ICEY - Universal Enhancement', 'useful', 1),
    (6201164, 'bbee_item_potential_103701_12', 'ICEY - Integration', 'useful', 1),
    (6201165, 'bbee_item_potential_103801_1', 'The Prisoner - Weapon Backpack I', 'useful', 1),
    (6201166, 'bbee_item_potential_103801_7', 'The Prisoner - Skill Backpack I', 'useful', 1),
    (6201167, 'bbee_item_potential_103801_13', 'The Prisoner - Jump / Dash', 'useful', 1),
    (6201168, 'bbee_item_potential_103801_23', 'The Prisoner - Mutations', 'useful', 1),
    (6201169, 'bbee_item_potential_103801_39', 'The Prisoner - Backpack II', 'useful', 1),
    (6201170, 'bbee_item_potential_103801_40', 'The Prisoner - Universal Enhancement', 'useful', 1),
    (6201171, 'bbee_item_potential_103801_41', 'The Prisoner - Line 41', 'useful', 1),
    (6202001, 'bbee_item_mind_upgrade', 'Progressive Mind Upgrade', 'useful', 10),
    (6203001, 'bbee_item_mind_crystal_2', 'Bloodthirst', 'useful', 1),
    (6203002, 'bbee_item_mind_crystal_3', 'Violent Impact', 'useful', 1),
    (6203003, 'bbee_item_mind_crystal_4', 'Giant Slayer', 'useful', 1),
    (6203004, 'bbee_item_mind_crystal_5', 'Trap Resistance', 'useful', 1),
    (6203005, 'bbee_item_mind_crystal_6', 'Indestructible', 'useful', 1),
    (6203006, 'bbee_item_mind_crystal_7', 'Strong Momentum', 'useful', 1),
    (6203007, 'bbee_item_mind_crystal_8', 'Blind Rage', 'useful', 1),
    (6203008, 'bbee_item_mind_crystal_10', 'Infiltration', 'useful', 1),
    (6203009, 'bbee_item_mind_crystal_13', 'Exhilaration', 'useful', 1),
    (6203010, 'bbee_item_mind_crystal_14', 'Not Dead Yet', 'useful', 1),
    (6203011, 'bbee_item_mind_crystal_15', 'Concussive Strikes', 'useful', 1),
    (6203012, 'bbee_item_mind_crystal_16', 'Defensive Combo', 'useful', 1),
    (6203013, 'bbee_item_mind_crystal_17', 'Perseverance', 'useful', 1),
    (6203014, 'bbee_item_mind_crystal_18', 'The More The Merrier', 'useful', 1),
    (6203015, 'bbee_item_mind_crystal_20', 'Emotional Value', 'useful', 1),
    (6203016, 'bbee_item_mind_crystal_21', 'Respite', 'useful', 1),
    (6203017, 'bbee_item_mind_crystal_22', 'Discount', 'useful', 1),
    (6203018, 'bbee_item_mind_crystal_23', 'Domination', 'useful', 1),
    (6203019, 'bbee_item_mind_crystal_24', 'Straightforward', 'useful', 1),
    (6203020, 'bbee_item_mind_crystal_25', 'Take Initiative', 'useful', 1),
    (6203021, 'bbee_item_mind_crystal_28', 'Compliment of Death', 'useful', 1),
    (6203022, 'bbee_item_mind_crystal_33', 'Plenty of Chances', 'useful', 1),
    (6203023, 'bbee_item_mind_crystal_34', 'Blooming Vigor', 'useful', 1),
    (6203024, 'bbee_item_mind_crystal_35', 'Expanded Foundation', 'useful', 1),
    (6203025, 'bbee_item_mind_crystal_36', 'Chance Boost: Light', 'useful', 1),
    (6203026, 'bbee_item_mind_crystal_37', 'Chance Boost: Ice', 'useful', 1),
    (6203027, 'bbee_item_mind_crystal_38', 'Chance Boost: Fire', 'useful', 1),
    (6203028, 'bbee_item_mind_crystal_39', 'Chance Boost: Lightning', 'useful', 1),
    (6203029, 'bbee_item_mind_crystal_40', 'Chance Boost: Dark', 'useful', 1),
    (6203030, 'bbee_item_mind_crystal_41', 'Chance Boost: Poison', 'useful', 1),
    (6203031, 'bbee_item_mind_crystal_42', 'Chance Boost: Blade', 'useful', 1),
    (6203032, 'bbee_item_mind_crystal_43', 'Curse to Boon', 'useful', 1),
    (6203033, 'bbee_item_mind_crystal_45', 'Mixture Replenishment', 'useful', 1),
    (6203034, 'bbee_item_mind_crystal_46', 'Mixture Enhancement', 'useful', 1),
    (6203035, 'bbee_item_mind_crystal_47', 'Vengeful Wrath', 'useful', 1),
    (6203036, 'bbee_item_mind_crystal_48', 'Starting Well-off', 'useful', 1),
    (6203037, 'bbee_item_mind_crystal_51', 'Solo Performance', 'useful', 1),
    (6203038, 'bbee_item_mind_crystal_52', 'Perennial', 'useful', 1),
    (6203039, 'bbee_item_mind_crystal_53', 'Terminal Predator', 'useful', 1),
    (6203040, 'bbee_item_mind_crystal_54', 'Recycling Expert', 'useful', 1),
    (6203041, 'bbee_item_mind_crystal_55', 'Legacy Protocol', 'useful', 1),
    (6203042, 'bbee_item_mind_crystal_56', 'Flow State', 'useful', 1),
    (6204001, 'bbee_item_trap_short', 'Trap: Short Debuff', 'trap', 27),
    (6204003, 'bbee_item_trap_run', 'Trap: Run Debuff', 'trap', 14),
    (6204004, 'bbee_item_trap_burst', 'Trap: Debuff Burst', 'trap', 20),
    (6205001, 'bbee_item_filler_ep', 'Filler: Exchange Points', 'filler', 28),
    (6205002, 'bbee_item_filler_heal', 'Filler: Repair Kit', 'filler', 27),
    (6205003, 'bbee_item_filler_ap', 'Filler: AP', 'filler', 14),
    (6205004, 'bbee_item_filler_frag', 'Filler: Fragmented Mind', 'filler', 14),
    (6206006, 'bbee_item_progressive_zone_access', 'Progressive Zone Access', 'progression', 5),
    (6207001, 'bbee_item_heat_regulator', 'Progressive Entropy Reduction', 'progression', 20),
    (6207002, 'bbee_item_advanced_mode', 'Advanced Mode', 'progression', 1),
    (6207003, 'bbee_item_normal_mode', 'Normal Mode', 'progression', 1),
    (6208001, 'bbee_item_reborn_life', 'Escape death', 'useful', 3),
    (6208002, 'bbee_item_tactic_rarity', 'Tactic Rarity', 'useful', 3),
    # END GENERATED ITEM_ROWS
)

ITEM_DEFS: tuple[ItemDef, ...] = tuple(ItemDef(*row) for row in ITEM_ROWS)
ITEM_BY_KEY: dict[str, ItemDef] = {item.key: item for item in ITEM_DEFS}
ITEM_BY_NAME: dict[str, ItemDef] = {item.name: item for item in ITEM_DEFS}
ITEM_NAME_TO_ID: dict[str, int] = {item.name: item.item_id for item in ITEM_DEFS}

# Normal potential lines: (actorId, orderId, itemKey).  The 17 order-99 damage
# rows are not items.
POTENTIAL_ROWS: tuple[tuple[int, int, str], ...] = (
    # BEGIN GENERATED POTENTIAL_ROWS
    (100101, 1, 'bbee_item_potential_100101_1'),
    (100101, 2, 'bbee_item_potential_100101_2'),
    (100101, 4, 'bbee_item_potential_100101_4'),
    (100101, 7, 'bbee_item_potential_100101_7'),
    (100101, 8, 'bbee_item_potential_100101_8'),
    (100101, 9, 'bbee_item_potential_100101_9'),
    (100101, 10, 'bbee_item_potential_100101_10'),
    (100101, 13, 'bbee_item_potential_100101_13'),
    (100101, 19, 'bbee_item_potential_100101_19'),
    (100101, 20, 'bbee_item_potential_100101_20'),
    (100101, 23, 'bbee_item_potential_100101_23'),
    (100201, 2, 'bbee_item_potential_100201_2'),
    (100201, 4, 'bbee_item_potential_100201_4'),
    (100201, 6, 'bbee_item_potential_100201_6'),
    (100201, 7, 'bbee_item_potential_100201_7'),
    (100201, 8, 'bbee_item_potential_100201_8'),
    (100201, 9, 'bbee_item_potential_100201_9'),
    (100201, 10, 'bbee_item_potential_100201_10'),
    (100201, 13, 'bbee_item_potential_100201_13'),
    (100201, 19, 'bbee_item_potential_100201_19'),
    (100201, 23, 'bbee_item_potential_100201_23'),
    (100201, 31, 'bbee_item_potential_100201_31'),
    (100301, 1, 'bbee_item_potential_100301_1'),
    (100301, 2, 'bbee_item_potential_100301_2'),
    (100301, 8, 'bbee_item_potential_100301_8'),
    (100301, 9, 'bbee_item_potential_100301_9'),
    (100301, 10, 'bbee_item_potential_100301_10'),
    (100301, 13, 'bbee_item_potential_100301_13'),
    (100301, 19, 'bbee_item_potential_100301_19'),
    (100301, 23, 'bbee_item_potential_100301_23'),
    (100301, 31, 'bbee_item_potential_100301_31'),
    (100401, 1, 'bbee_item_potential_100401_1'),
    (100401, 2, 'bbee_item_potential_100401_2'),
    (100401, 7, 'bbee_item_potential_100401_7'),
    (100401, 8, 'bbee_item_potential_100401_8'),
    (100401, 9, 'bbee_item_potential_100401_9'),
    (100401, 13, 'bbee_item_potential_100401_13'),
    (100401, 19, 'bbee_item_potential_100401_19'),
    (100401, 21, 'bbee_item_potential_100401_21'),
    (100401, 22, 'bbee_item_potential_100401_22'),
    (100401, 23, 'bbee_item_potential_100401_23'),
    (100401, 31, 'bbee_item_potential_100401_31'),
    (100401, 32, 'bbee_item_potential_100401_32'),
    (100501, 2, 'bbee_item_potential_100501_2'),
    (100501, 3, 'bbee_item_potential_100501_3'),
    (100501, 4, 'bbee_item_potential_100501_4'),
    (100501, 7, 'bbee_item_potential_100501_7'),
    (100501, 8, 'bbee_item_potential_100501_8'),
    (100501, 9, 'bbee_item_potential_100501_9'),
    (100501, 15, 'bbee_item_potential_100501_15'),
    (100501, 19, 'bbee_item_potential_100501_19'),
    (100501, 21, 'bbee_item_potential_100501_21'),
    (100501, 33, 'bbee_item_potential_100501_33'),
    (101101, 1, 'bbee_item_potential_101101_1'),
    (101101, 4, 'bbee_item_potential_101101_4'),
    (101101, 7, 'bbee_item_potential_101101_7'),
    (101101, 9, 'bbee_item_potential_101101_9'),
    (101101, 10, 'bbee_item_potential_101101_10'),
    (101101, 13, 'bbee_item_potential_101101_13'),
    (101101, 19, 'bbee_item_potential_101101_19'),
    (101101, 21, 'bbee_item_potential_101101_21'),
    (101101, 22, 'bbee_item_potential_101101_22'),
    (101101, 23, 'bbee_item_potential_101101_23'),
    (101401, 1, 'bbee_item_potential_101401_1'),
    (101401, 2, 'bbee_item_potential_101401_2'),
    (101401, 3, 'bbee_item_potential_101401_3'),
    (101401, 7, 'bbee_item_potential_101401_7'),
    (101401, 8, 'bbee_item_potential_101401_8'),
    (101401, 9, 'bbee_item_potential_101401_9'),
    (101401, 13, 'bbee_item_potential_101401_13'),
    (101401, 23, 'bbee_item_potential_101401_23'),
    (101401, 31, 'bbee_item_potential_101401_31'),
    (101801, 1, 'bbee_item_potential_101801_1'),
    (101801, 7, 'bbee_item_potential_101801_7'),
    (101801, 8, 'bbee_item_potential_101801_8'),
    (101801, 9, 'bbee_item_potential_101801_9'),
    (101801, 13, 'bbee_item_potential_101801_13'),
    (101801, 19, 'bbee_item_potential_101801_19'),
    (101801, 20, 'bbee_item_potential_101801_20'),
    (101801, 31, 'bbee_item_potential_101801_31'),
    (101801, 39, 'bbee_item_potential_101801_39'),
    (102201, 1, 'bbee_item_potential_102201_1'),
    (102201, 4, 'bbee_item_potential_102201_4'),
    (102201, 7, 'bbee_item_potential_102201_7'),
    (102201, 8, 'bbee_item_potential_102201_8'),
    (102201, 13, 'bbee_item_potential_102201_13'),
    (102201, 19, 'bbee_item_potential_102201_19'),
    (102201, 21, 'bbee_item_potential_102201_21'),
    (102201, 31, 'bbee_item_potential_102201_31'),
    (102201, 34, 'bbee_item_potential_102201_34'),
    (102201, 36, 'bbee_item_potential_102201_36'),
    (102201, 37, 'bbee_item_potential_102201_37'),
    (102501, 1, 'bbee_item_potential_102501_1'),
    (102501, 2, 'bbee_item_potential_102501_2'),
    (102501, 3, 'bbee_item_potential_102501_3'),
    (102501, 7, 'bbee_item_potential_102501_7'),
    (102501, 8, 'bbee_item_potential_102501_8'),
    (102501, 9, 'bbee_item_potential_102501_9'),
    (102501, 10, 'bbee_item_potential_102501_10'),
    (102501, 13, 'bbee_item_potential_102501_13'),
    (102501, 19, 'bbee_item_potential_102501_19'),
    (102801, 1, 'bbee_item_potential_102801_1'),
    (102801, 2, 'bbee_item_potential_102801_2'),
    (102801, 4, 'bbee_item_potential_102801_4'),
    (102801, 7, 'bbee_item_potential_102801_7'),
    (102801, 8, 'bbee_item_potential_102801_8'),
    (102801, 9, 'bbee_item_potential_102801_9'),
    (102801, 10, 'bbee_item_potential_102801_10'),
    (102801, 13, 'bbee_item_potential_102801_13'),
    (102801, 19, 'bbee_item_potential_102801_19'),
    (102801, 21, 'bbee_item_potential_102801_21'),
    (102801, 22, 'bbee_item_potential_102801_22'),
    (102801, 23, 'bbee_item_potential_102801_23'),
    (102901, 1, 'bbee_item_potential_102901_1'),
    (102901, 2, 'bbee_item_potential_102901_2'),
    (102901, 4, 'bbee_item_potential_102901_4'),
    (102901, 7, 'bbee_item_potential_102901_7'),
    (102901, 8, 'bbee_item_potential_102901_8'),
    (102901, 9, 'bbee_item_potential_102901_9'),
    (102901, 10, 'bbee_item_potential_102901_10'),
    (102901, 15, 'bbee_item_potential_102901_15'),
    (102901, 19, 'bbee_item_potential_102901_19'),
    (102901, 21, 'bbee_item_potential_102901_21'),
    (102901, 22, 'bbee_item_potential_102901_22'),
    (102901, 24, 'bbee_item_potential_102901_24'),
    (103101, 1, 'bbee_item_potential_103101_1'),
    (103101, 2, 'bbee_item_potential_103101_2'),
    (103101, 7, 'bbee_item_potential_103101_7'),
    (103101, 8, 'bbee_item_potential_103101_8'),
    (103101, 13, 'bbee_item_potential_103101_13'),
    (103101, 19, 'bbee_item_potential_103101_19'),
    (103101, 20, 'bbee_item_potential_103101_20'),
    (103101, 23, 'bbee_item_potential_103101_23'),
    (103101, 38, 'bbee_item_potential_103101_38'),
    (103101, 39, 'bbee_item_potential_103101_39'),
    (103401, 1, 'bbee_item_potential_103401_1'),
    (103401, 2, 'bbee_item_potential_103401_2'),
    (103401, 7, 'bbee_item_potential_103401_7'),
    (103401, 8, 'bbee_item_potential_103401_8'),
    (103401, 13, 'bbee_item_potential_103401_13'),
    (103401, 18, 'bbee_item_potential_103401_18'),
    (103401, 19, 'bbee_item_potential_103401_19'),
    (103401, 21, 'bbee_item_potential_103401_21'),
    (103401, 22, 'bbee_item_potential_103401_22'),
    (103401, 23, 'bbee_item_potential_103401_23'),
    (103501, 3, 'bbee_item_potential_103501_3'),
    (103501, 4, 'bbee_item_potential_103501_4'),
    (103501, 7, 'bbee_item_potential_103501_7'),
    (103501, 8, 'bbee_item_potential_103501_8'),
    (103501, 9, 'bbee_item_potential_103501_9'),
    (103501, 13, 'bbee_item_potential_103501_13'),
    (103501, 17, 'bbee_item_potential_103501_17'),
    (103501, 19, 'bbee_item_potential_103501_19'),
    (103501, 29, 'bbee_item_potential_103501_29'),
    (103701, 1, 'bbee_item_potential_103701_1'),
    (103701, 2, 'bbee_item_potential_103701_2'),
    (103701, 3, 'bbee_item_potential_103701_3'),
    (103701, 4, 'bbee_item_potential_103701_4'),
    (103701, 5, 'bbee_item_potential_103701_5'),
    (103701, 8, 'bbee_item_potential_103701_8'),
    (103701, 9, 'bbee_item_potential_103701_9'),
    (103701, 10, 'bbee_item_potential_103701_10'),
    (103701, 11, 'bbee_item_potential_103701_11'),
    (103701, 12, 'bbee_item_potential_103701_12'),
    (103801, 1, 'bbee_item_potential_103801_1'),
    (103801, 7, 'bbee_item_potential_103801_7'),
    (103801, 13, 'bbee_item_potential_103801_13'),
    (103801, 23, 'bbee_item_potential_103801_23'),
    (103801, 39, 'bbee_item_potential_103801_39'),
    (103801, 40, 'bbee_item_potential_103801_40'),
    (103801, 41, 'bbee_item_potential_103801_41'),
    # END GENERATED POTENTIAL_ROWS
)

# PC-pool mind crystals: (crystalId, itemKey).
CRYSTAL_ROWS: tuple[tuple[int, str], ...] = (
    # BEGIN GENERATED CRYSTAL_ROWS
    (2, 'bbee_item_mind_crystal_2'),
    (3, 'bbee_item_mind_crystal_3'),
    (4, 'bbee_item_mind_crystal_4'),
    (5, 'bbee_item_mind_crystal_5'),
    (6, 'bbee_item_mind_crystal_6'),
    (7, 'bbee_item_mind_crystal_7'),
    (8, 'bbee_item_mind_crystal_8'),
    (10, 'bbee_item_mind_crystal_10'),
    (13, 'bbee_item_mind_crystal_13'),
    (14, 'bbee_item_mind_crystal_14'),
    (15, 'bbee_item_mind_crystal_15'),
    (16, 'bbee_item_mind_crystal_16'),
    (17, 'bbee_item_mind_crystal_17'),
    (18, 'bbee_item_mind_crystal_18'),
    (20, 'bbee_item_mind_crystal_20'),
    (21, 'bbee_item_mind_crystal_21'),
    (22, 'bbee_item_mind_crystal_22'),
    (23, 'bbee_item_mind_crystal_23'),
    (24, 'bbee_item_mind_crystal_24'),
    (25, 'bbee_item_mind_crystal_25'),
    (28, 'bbee_item_mind_crystal_28'),
    (33, 'bbee_item_mind_crystal_33'),
    (34, 'bbee_item_mind_crystal_34'),
    (35, 'bbee_item_mind_crystal_35'),
    (36, 'bbee_item_mind_crystal_36'),
    (37, 'bbee_item_mind_crystal_37'),
    (38, 'bbee_item_mind_crystal_38'),
    (39, 'bbee_item_mind_crystal_39'),
    (40, 'bbee_item_mind_crystal_40'),
    (41, 'bbee_item_mind_crystal_41'),
    (42, 'bbee_item_mind_crystal_42'),
    (43, 'bbee_item_mind_crystal_43'),
    (45, 'bbee_item_mind_crystal_45'),
    (46, 'bbee_item_mind_crystal_46'),
    (47, 'bbee_item_mind_crystal_47'),
    (48, 'bbee_item_mind_crystal_48'),
    (51, 'bbee_item_mind_crystal_51'),
    (52, 'bbee_item_mind_crystal_52'),
    (53, 'bbee_item_mind_crystal_53'),
    (54, 'bbee_item_mind_crystal_54'),
    (55, 'bbee_item_mind_crystal_55'),
    (56, 'bbee_item_mind_crystal_56'),
    # END GENERATED CRYSTAL_ROWS
)

# Per-crystal zone requirement (issue #117): (crystalId, zone).  A located
# crystal that is not listed only follows the band rule; zone 1 is free.
CRYSTAL_RULE_ROWS: tuple[tuple[int, int], ...] = (
    # BEGIN GENERATED CRYSTAL_RULE_ROWS
    (2, 3),
    (3, 1),
    (4, 2),
    (5, 1),
    (6, 2),
    (8, 3),
    (10, 2),
    (13, 3),
    (16, 3),
    (17, 3),
    (18, 4),
    (20, 3),
    (21, 4),
    (22, 4),
    (25, 5),
    (28, 1),
    (35, 3),
    (36, 3),
    (37, 3),
    (38, 3),
    (39, 3),
    (40, 3),
    (41, 3),
    (42, 3),
    (47, 5),
    (51, 5),
    # END GENERATED CRYSTAL_RULE_ROWS
)

ACTORS: tuple[int, ...] = tuple(
    int(item.key.rsplit("_", 1)[1])
    for item in ITEM_DEFS
    if item.key.startswith("bbee_item_character_")
)
ACTOR_SET: frozenset[int] = frozenset(ACTORS)

ACTOR_NAMES: dict[int, str] = {
    actor: ITEM_BY_KEY[f"bbee_item_character_{actor}"].name.removeprefix("Character: ")
    for actor in ACTORS
}

CHARACTER_ITEM_BY_ACTOR: dict[int, ItemDef] = {
    actor: ITEM_BY_KEY[f"bbee_item_character_{actor}"] for actor in ACTORS
}

# The four PC DLC packs (discovery 21 §3.1).  ICEY (103701) and The Prisoner
# (103801) are unlockType=6 collab characters, not DLC; they are controlled by
# ``include_collab_characters``.
DLC_ACTOR_BY_TAG: dict[str, int] = {
    "Rachel": 100401,
    "Hazama": 101401,
    "Bullet": 102201,
    "Naoto": 103101,
}
DLC_TAGS: tuple[str, ...] = tuple(DLC_ACTOR_BY_TAG)
DLC_ACTORS: frozenset[int] = frozenset(DLC_ACTOR_BY_TAG.values())
DLC_TAG_BY_ACTOR: dict[int, str] = {
    actor: tag for tag, actor in DLC_ACTOR_BY_TAG.items()
}
COLLAB_ACTORS: frozenset[int] = frozenset((103701, 103801))

# The contiguous zone chain is one item family (#140): copy N unlocks zone N+1.
# The five pre-2.0.0 per-zone items are retired, never reused.
PROGRESSIVE_ZONE_ACCESS_ITEM: ItemDef = ITEM_BY_KEY[
    "bbee_item_progressive_zone_access"
]


def zone_access_copies(zone: int) -> int:
    """Copies of Progressive Zone Access needed to unlock ``zone`` (1 is free)."""

    if zone not in ZONES:
        raise ValueError(f"zone {zone} is not one of {ZONES}")
    return zone - 1


# The clear check is paced at the zone-5 copy threshold: four copies, one more
# than entering zone 4 needs (#140 owner decision).  A Normal run can still
# finish zone 4 with three copies in-game; the AP logic is deliberately stricter
# for the clear check and the victory goal.
CLEAR_ZONE_ACCESS_COPIES = zone_access_copies(5)


POTENTIAL_ITEM_BY_KEY: dict[str, ItemDef] = {
    key: ITEM_BY_KEY[key] for _, _, key in POTENTIAL_ROWS
}
POTENTIAL_ITEMS_BY_ACTOR: dict[int, tuple[ItemDef, ...]] = {
    actor: tuple(
        POTENTIAL_ITEM_BY_KEY[key]
        for potential_actor, _order, key in POTENTIAL_ROWS
        if potential_actor == actor
    )
    for actor in ACTORS
}

MIND_UPGRADE_ITEM: ItemDef = ITEM_BY_KEY["bbee_item_mind_upgrade"]
HEAT_REGULATOR_ITEM: ItemDef = ITEM_BY_KEY["bbee_item_heat_regulator"]
ADVANCED_MODE_ITEM: ItemDef = ITEM_BY_KEY["bbee_item_advanced_mode"]
NORMAL_MODE_ITEM: ItemDef = ITEM_BY_KEY["bbee_item_normal_mode"]
REBORN_LIFE_ITEM: ItemDef = ITEM_BY_KEY["bbee_item_reborn_life"]
TACTIC_RARITY_ITEM: ItemDef = ITEM_BY_KEY["bbee_item_tactic_rarity"]

CRYSTAL_ITEM_BY_ID: dict[int, ItemDef] = {
    crystal_id: ITEM_BY_KEY[key] for crystal_id, key in CRYSTAL_ROWS
}
CRYSTAL_ID_BY_ITEM_KEY: dict[str, int] = {key: crystal_id for crystal_id, key in CRYSTAL_ROWS}

# Crystal priority order comes from 23-mind_crystals.csv (highest priority first).
# Locations are grouped into five-crystal bands; one band is expected to be
# collected per zone.  The band does not depend on the crystal items themselves.
CRYSTAL_PRIORITY: tuple[int, ...] = tuple(CRYSTAL_ITEM_BY_ID)
CRYSTAL_BAND_SIZE = 5
CRYSTAL_BAND_BY_ID: dict[int, int] = {
    crystal_id: index // CRYSTAL_BAND_SIZE + 1
    for index, crystal_id in enumerate(CRYSTAL_PRIORITY)
}
CRYSTAL_BAND_COUNT = (len(CRYSTAL_PRIORITY) + CRYSTAL_BAND_SIZE - 1) // CRYSTAL_BAND_SIZE

# Per-crystal zone gate from 23-mind_crystals.csv (issue #117).  Zone 1 is free,
# so its entries have no effective requirement; the mode column is V1.1 data.
CRYSTAL_RULE_ZONE: dict[int, int] = dict(CRYSTAL_RULE_ROWS)

TRAP_ITEM_KEYS: tuple[str, ...] = (
    "bbee_item_trap_short",
    "bbee_item_trap_burst",
    "bbee_item_trap_run",
)
TRAP_ITEMS: tuple[ItemDef, ...] = tuple(ITEM_BY_KEY[key] for key in TRAP_ITEM_KEYS)

FILLER_ITEM_KEYS: tuple[str, ...] = (
    "bbee_item_filler_ep",
    "bbee_item_filler_heal",
    "bbee_item_filler_ap",
    "bbee_item_filler_frag",
)
FILLER_ITEMS: tuple[ItemDef, ...] = tuple(ITEM_BY_KEY[key] for key in FILLER_ITEM_KEYS)

# ---------------------------------------------------------------------------
# Locations (generated from docs/data/24-location_catalog.csv)
# ---------------------------------------------------------------------------

LOCATION_ROWS: tuple[tuple[int, str, str, str, int | None], ...] = (
    # BEGIN GENERATED LOCATION_ROWS
    (6300001, 'bbee_100101_zone_1', 'Ragna the Bloodedge - Zone 1', 'zone', 100101),
    (6300002, 'bbee_100101_zone_2', 'Ragna the Bloodedge - Zone 2', 'zone', 100101),
    (6300003, 'bbee_100101_zone_3', 'Ragna the Bloodedge - Zone 3', 'zone', 100101),
    (6300004, 'bbee_100101_zone_4', 'Ragna the Bloodedge - Zone 4', 'zone', 100101),
    (6300005, 'bbee_100101_zone_5', 'Ragna the Bloodedge - Zone 5', 'zone', 100101),
    (6300006, 'bbee_100101_zone_6', 'Ragna the Bloodedge - Zone 6', 'zone', 100101),
    (6300007, 'bbee_100201_zone_1', 'Jin Kisaragi - Zone 1', 'zone', 100201),
    (6300008, 'bbee_100201_zone_2', 'Jin Kisaragi - Zone 2', 'zone', 100201),
    (6300009, 'bbee_100201_zone_3', 'Jin Kisaragi - Zone 3', 'zone', 100201),
    (6300010, 'bbee_100201_zone_4', 'Jin Kisaragi - Zone 4', 'zone', 100201),
    (6300011, 'bbee_100201_zone_5', 'Jin Kisaragi - Zone 5', 'zone', 100201),
    (6300012, 'bbee_100201_zone_6', 'Jin Kisaragi - Zone 6', 'zone', 100201),
    (6300013, 'bbee_100301_zone_1', 'Noel Vermillion - Zone 1', 'zone', 100301),
    (6300014, 'bbee_100301_zone_2', 'Noel Vermillion - Zone 2', 'zone', 100301),
    (6300015, 'bbee_100301_zone_3', 'Noel Vermillion - Zone 3', 'zone', 100301),
    (6300016, 'bbee_100301_zone_4', 'Noel Vermillion - Zone 4', 'zone', 100301),
    (6300017, 'bbee_100301_zone_5', 'Noel Vermillion - Zone 5', 'zone', 100301),
    (6300018, 'bbee_100301_zone_6', 'Noel Vermillion - Zone 6', 'zone', 100301),
    (6300019, 'bbee_100401_zone_1', 'Rachel Alucard - Zone 1', 'zone', 100401),
    (6300020, 'bbee_100401_zone_2', 'Rachel Alucard - Zone 2', 'zone', 100401),
    (6300021, 'bbee_100401_zone_3', 'Rachel Alucard - Zone 3', 'zone', 100401),
    (6300022, 'bbee_100401_zone_4', 'Rachel Alucard - Zone 4', 'zone', 100401),
    (6300023, 'bbee_100401_zone_5', 'Rachel Alucard - Zone 5', 'zone', 100401),
    (6300024, 'bbee_100401_zone_6', 'Rachel Alucard - Zone 6', 'zone', 100401),
    (6300025, 'bbee_100501_zone_1', 'Taokaka - Zone 1', 'zone', 100501),
    (6300026, 'bbee_100501_zone_2', 'Taokaka - Zone 2', 'zone', 100501),
    (6300027, 'bbee_100501_zone_3', 'Taokaka - Zone 3', 'zone', 100501),
    (6300028, 'bbee_100501_zone_4', 'Taokaka - Zone 4', 'zone', 100501),
    (6300029, 'bbee_100501_zone_5', 'Taokaka - Zone 5', 'zone', 100501),
    (6300030, 'bbee_100501_zone_6', 'Taokaka - Zone 6', 'zone', 100501),
    (6300031, 'bbee_101101_zone_1', 'Hakumen - Zone 1', 'zone', 101101),
    (6300032, 'bbee_101101_zone_2', 'Hakumen - Zone 2', 'zone', 101101),
    (6300033, 'bbee_101101_zone_3', 'Hakumen - Zone 3', 'zone', 101101),
    (6300034, 'bbee_101101_zone_4', 'Hakumen - Zone 4', 'zone', 101101),
    (6300035, 'bbee_101101_zone_5', 'Hakumen - Zone 5', 'zone', 101101),
    (6300036, 'bbee_101101_zone_6', 'Hakumen - Zone 6', 'zone', 101101),
    (6300037, 'bbee_101401_zone_1', 'Hazama - Zone 1', 'zone', 101401),
    (6300038, 'bbee_101401_zone_2', 'Hazama - Zone 2', 'zone', 101401),
    (6300039, 'bbee_101401_zone_3', 'Hazama - Zone 3', 'zone', 101401),
    (6300040, 'bbee_101401_zone_4', 'Hazama - Zone 4', 'zone', 101401),
    (6300041, 'bbee_101401_zone_5', 'Hazama - Zone 5', 'zone', 101401),
    (6300042, 'bbee_101401_zone_6', 'Hazama - Zone 6', 'zone', 101401),
    (6300043, 'bbee_101801_zone_1', 'Platinum the Trinity - Zone 1', 'zone', 101801),
    (6300044, 'bbee_101801_zone_2', 'Platinum the Trinity - Zone 2', 'zone', 101801),
    (6300045, 'bbee_101801_zone_3', 'Platinum the Trinity - Zone 3', 'zone', 101801),
    (6300046, 'bbee_101801_zone_4', 'Platinum the Trinity - Zone 4', 'zone', 101801),
    (6300047, 'bbee_101801_zone_5', 'Platinum the Trinity - Zone 5', 'zone', 101801),
    (6300048, 'bbee_101801_zone_6', 'Platinum the Trinity - Zone 6', 'zone', 101801),
    (6300049, 'bbee_102201_zone_1', 'Bullet - Zone 1', 'zone', 102201),
    (6300050, 'bbee_102201_zone_2', 'Bullet - Zone 2', 'zone', 102201),
    (6300051, 'bbee_102201_zone_3', 'Bullet - Zone 3', 'zone', 102201),
    (6300052, 'bbee_102201_zone_4', 'Bullet - Zone 4', 'zone', 102201),
    (6300053, 'bbee_102201_zone_5', 'Bullet - Zone 5', 'zone', 102201),
    (6300054, 'bbee_102201_zone_6', 'Bullet - Zone 6', 'zone', 102201),
    (6300055, 'bbee_102501_zone_1', 'Kokonoe - Zone 1', 'zone', 102501),
    (6300056, 'bbee_102501_zone_2', 'Kokonoe - Zone 2', 'zone', 102501),
    (6300057, 'bbee_102501_zone_3', 'Kokonoe - Zone 3', 'zone', 102501),
    (6300058, 'bbee_102501_zone_4', 'Kokonoe - Zone 4', 'zone', 102501),
    (6300059, 'bbee_102501_zone_5', 'Kokonoe - Zone 5', 'zone', 102501),
    (6300060, 'bbee_102501_zone_6', 'Kokonoe - Zone 6', 'zone', 102501),
    (6300061, 'bbee_102801_zone_1', 'Λ-No.11- - Zone 1', 'zone', 102801),
    (6300062, 'bbee_102801_zone_2', 'Λ-No.11- - Zone 2', 'zone', 102801),
    (6300063, 'bbee_102801_zone_3', 'Λ-No.11- - Zone 3', 'zone', 102801),
    (6300064, 'bbee_102801_zone_4', 'Λ-No.11- - Zone 4', 'zone', 102801),
    (6300065, 'bbee_102801_zone_5', 'Λ-No.11- - Zone 5', 'zone', 102801),
    (6300066, 'bbee_102801_zone_6', 'Λ-No.11- - Zone 6', 'zone', 102801),
    (6300067, 'bbee_102901_zone_1', 'Hibiki Kohaku - Zone 1', 'zone', 102901),
    (6300068, 'bbee_102901_zone_2', 'Hibiki Kohaku - Zone 2', 'zone', 102901),
    (6300069, 'bbee_102901_zone_3', 'Hibiki Kohaku - Zone 3', 'zone', 102901),
    (6300070, 'bbee_102901_zone_4', 'Hibiki Kohaku - Zone 4', 'zone', 102901),
    (6300071, 'bbee_102901_zone_5', 'Hibiki Kohaku - Zone 5', 'zone', 102901),
    (6300072, 'bbee_102901_zone_6', 'Hibiki Kohaku - Zone 6', 'zone', 102901),
    (6300073, 'bbee_103101_zone_1', 'Naoto Kurogane - Zone 1', 'zone', 103101),
    (6300074, 'bbee_103101_zone_2', 'Naoto Kurogane - Zone 2', 'zone', 103101),
    (6300075, 'bbee_103101_zone_3', 'Naoto Kurogane - Zone 3', 'zone', 103101),
    (6300076, 'bbee_103101_zone_4', 'Naoto Kurogane - Zone 4', 'zone', 103101),
    (6300077, 'bbee_103101_zone_5', 'Naoto Kurogane - Zone 5', 'zone', 103101),
    (6300078, 'bbee_103101_zone_6', 'Naoto Kurogane - Zone 6', 'zone', 103101),
    (6300079, 'bbee_103401_zone_1', 'Es - Zone 1', 'zone', 103401),
    (6300080, 'bbee_103401_zone_2', 'Es - Zone 2', 'zone', 103401),
    (6300081, 'bbee_103401_zone_3', 'Es - Zone 3', 'zone', 103401),
    (6300082, 'bbee_103401_zone_4', 'Es - Zone 4', 'zone', 103401),
    (6300083, 'bbee_103401_zone_5', 'Es - Zone 5', 'zone', 103401),
    (6300084, 'bbee_103401_zone_6', 'Es - Zone 6', 'zone', 103401),
    (6300085, 'bbee_103501_zone_1', 'Mai Natsume - Zone 1', 'zone', 103501),
    (6300086, 'bbee_103501_zone_2', 'Mai Natsume - Zone 2', 'zone', 103501),
    (6300087, 'bbee_103501_zone_3', 'Mai Natsume - Zone 3', 'zone', 103501),
    (6300088, 'bbee_103501_zone_4', 'Mai Natsume - Zone 4', 'zone', 103501),
    (6300089, 'bbee_103501_zone_5', 'Mai Natsume - Zone 5', 'zone', 103501),
    (6300090, 'bbee_103501_zone_6', 'Mai Natsume - Zone 6', 'zone', 103501),
    (6300091, 'bbee_103701_zone_1', 'ICEY - Zone 1', 'zone', 103701),
    (6300092, 'bbee_103701_zone_2', 'ICEY - Zone 2', 'zone', 103701),
    (6300093, 'bbee_103701_zone_3', 'ICEY - Zone 3', 'zone', 103701),
    (6300094, 'bbee_103701_zone_4', 'ICEY - Zone 4', 'zone', 103701),
    (6300095, 'bbee_103701_zone_5', 'ICEY - Zone 5', 'zone', 103701),
    (6300096, 'bbee_103701_zone_6', 'ICEY - Zone 6', 'zone', 103701),
    (6300097, 'bbee_103801_zone_1', 'The Prisoner - Zone 1', 'zone', 103801),
    (6300098, 'bbee_103801_zone_2', 'The Prisoner - Zone 2', 'zone', 103801),
    (6300099, 'bbee_103801_zone_3', 'The Prisoner - Zone 3', 'zone', 103801),
    (6300100, 'bbee_103801_zone_4', 'The Prisoner - Zone 4', 'zone', 103801),
    (6300101, 'bbee_103801_zone_5', 'The Prisoner - Zone 5', 'zone', 103801),
    (6300102, 'bbee_103801_zone_6', 'The Prisoner - Zone 6', 'zone', 103801),
    (6301001, 'bbee_100101_clear', 'Ragna the Bloodedge - Clear', 'clear', 100101),
    (6301002, 'bbee_100201_clear', 'Jin Kisaragi - Clear', 'clear', 100201),
    (6301003, 'bbee_100301_clear', 'Noel Vermillion - Clear', 'clear', 100301),
    (6301004, 'bbee_100401_clear', 'Rachel Alucard - Clear', 'clear', 100401),
    (6301005, 'bbee_100501_clear', 'Taokaka - Clear', 'clear', 100501),
    (6301006, 'bbee_101101_clear', 'Hakumen - Clear', 'clear', 101101),
    (6301007, 'bbee_101401_clear', 'Hazama - Clear', 'clear', 101401),
    (6301008, 'bbee_101801_clear', 'Platinum the Trinity - Clear', 'clear', 101801),
    (6301009, 'bbee_102201_clear', 'Bullet - Clear', 'clear', 102201),
    (6301010, 'bbee_102501_clear', 'Kokonoe - Clear', 'clear', 102501),
    (6301011, 'bbee_102801_clear', 'Λ-No.11- - Clear', 'clear', 102801),
    (6301012, 'bbee_102901_clear', 'Hibiki Kohaku - Clear', 'clear', 102901),
    (6301013, 'bbee_103101_clear', 'Naoto Kurogane - Clear', 'clear', 103101),
    (6301014, 'bbee_103401_clear', 'Es - Clear', 'clear', 103401),
    (6301015, 'bbee_103501_clear', 'Mai Natsume - Clear', 'clear', 103501),
    (6301016, 'bbee_103701_clear', 'ICEY - Clear', 'clear', 103701),
    (6301017, 'bbee_103801_clear', 'The Prisoner - Clear', 'clear', 103801),
    (6302001, 'bbee_100101_zoneboss_350601', 'Ragna the Bloodedge - Zone 1: Watcher', 'zone_boss', 100101),
    (6302002, 'bbee_100101_zoneboss_355202', 'Ragna the Bloodedge - Zone 1: Sweeper', 'zone_boss', 100101),
    (6302003, 'bbee_100101_zoneboss_353001', 'Ragna the Bloodedge - Zone 2: Tree of Origin', 'zone_boss', 100101),
    (6302004, 'bbee_100101_zoneboss_353101', 'Ragna the Bloodedge - Zone 2: Sand Serpent', 'zone_boss', 100101),
    (6302005, 'bbee_100101_zoneboss_351601', 'Ragna the Bloodedge - Zone 3: Defiling Eye', 'zone_boss', 100101),
    (6302006, 'bbee_100101_zoneboss_352101', 'Ragna the Bloodedge - Zone 3: Arakune', 'zone_boss', 100101),
    (6302007, 'bbee_100101_zoneboss_356201', 'Ragna the Bloodedge - Zone 4: Oread', 'zone_boss', 100101),
    (6302008, 'bbee_100101_zoneboss_356801', 'Ragna the Bloodedge - Zone 4: Nan-Fire Bite', 'zone_boss', 100101),
    (6302009, 'bbee_100201_zoneboss_350601', 'Jin Kisaragi - Zone 1: Watcher', 'zone_boss', 100201),
    (6302010, 'bbee_100201_zoneboss_355202', 'Jin Kisaragi - Zone 1: Sweeper', 'zone_boss', 100201),
    (6302011, 'bbee_100201_zoneboss_353001', 'Jin Kisaragi - Zone 2: Tree of Origin', 'zone_boss', 100201),
    (6302012, 'bbee_100201_zoneboss_353101', 'Jin Kisaragi - Zone 2: Sand Serpent', 'zone_boss', 100201),
    (6302013, 'bbee_100201_zoneboss_351601', 'Jin Kisaragi - Zone 3: Defiling Eye', 'zone_boss', 100201),
    (6302014, 'bbee_100201_zoneboss_352101', 'Jin Kisaragi - Zone 3: Arakune', 'zone_boss', 100201),
    (6302015, 'bbee_100201_zoneboss_356201', 'Jin Kisaragi - Zone 4: Oread', 'zone_boss', 100201),
    (6302016, 'bbee_100201_zoneboss_356801', 'Jin Kisaragi - Zone 4: Nan-Fire Bite', 'zone_boss', 100201),
    (6302017, 'bbee_100301_zoneboss_350601', 'Noel Vermillion - Zone 1: Watcher', 'zone_boss', 100301),
    (6302018, 'bbee_100301_zoneboss_355202', 'Noel Vermillion - Zone 1: Sweeper', 'zone_boss', 100301),
    (6302019, 'bbee_100301_zoneboss_353001', 'Noel Vermillion - Zone 2: Tree of Origin', 'zone_boss', 100301),
    (6302020, 'bbee_100301_zoneboss_353101', 'Noel Vermillion - Zone 2: Sand Serpent', 'zone_boss', 100301),
    (6302021, 'bbee_100301_zoneboss_351601', 'Noel Vermillion - Zone 3: Defiling Eye', 'zone_boss', 100301),
    (6302022, 'bbee_100301_zoneboss_352101', 'Noel Vermillion - Zone 3: Arakune', 'zone_boss', 100301),
    (6302023, 'bbee_100301_zoneboss_356201', 'Noel Vermillion - Zone 4: Oread', 'zone_boss', 100301),
    (6302024, 'bbee_100301_zoneboss_356801', 'Noel Vermillion - Zone 4: Nan-Fire Bite', 'zone_boss', 100301),
    (6302025, 'bbee_100401_zoneboss_350601', 'Rachel Alucard - Zone 1: Watcher', 'zone_boss', 100401),
    (6302026, 'bbee_100401_zoneboss_355202', 'Rachel Alucard - Zone 1: Sweeper', 'zone_boss', 100401),
    (6302027, 'bbee_100401_zoneboss_353001', 'Rachel Alucard - Zone 2: Tree of Origin', 'zone_boss', 100401),
    (6302028, 'bbee_100401_zoneboss_353101', 'Rachel Alucard - Zone 2: Sand Serpent', 'zone_boss', 100401),
    (6302029, 'bbee_100401_zoneboss_351601', 'Rachel Alucard - Zone 3: Defiling Eye', 'zone_boss', 100401),
    (6302030, 'bbee_100401_zoneboss_352101', 'Rachel Alucard - Zone 3: Arakune', 'zone_boss', 100401),
    (6302031, 'bbee_100401_zoneboss_356201', 'Rachel Alucard - Zone 4: Oread', 'zone_boss', 100401),
    (6302032, 'bbee_100401_zoneboss_356801', 'Rachel Alucard - Zone 4: Nan-Fire Bite', 'zone_boss', 100401),
    (6302033, 'bbee_100501_zoneboss_350601', 'Taokaka - Zone 1: Watcher', 'zone_boss', 100501),
    (6302034, 'bbee_100501_zoneboss_355202', 'Taokaka - Zone 1: Sweeper', 'zone_boss', 100501),
    (6302035, 'bbee_100501_zoneboss_353001', 'Taokaka - Zone 2: Tree of Origin', 'zone_boss', 100501),
    (6302036, 'bbee_100501_zoneboss_353101', 'Taokaka - Zone 2: Sand Serpent', 'zone_boss', 100501),
    (6302037, 'bbee_100501_zoneboss_351601', 'Taokaka - Zone 3: Defiling Eye', 'zone_boss', 100501),
    (6302038, 'bbee_100501_zoneboss_352101', 'Taokaka - Zone 3: Arakune', 'zone_boss', 100501),
    (6302039, 'bbee_100501_zoneboss_356201', 'Taokaka - Zone 4: Oread', 'zone_boss', 100501),
    (6302040, 'bbee_100501_zoneboss_356801', 'Taokaka - Zone 4: Nan-Fire Bite', 'zone_boss', 100501),
    (6302041, 'bbee_101101_zoneboss_350601', 'Hakumen - Zone 1: Watcher', 'zone_boss', 101101),
    (6302042, 'bbee_101101_zoneboss_355202', 'Hakumen - Zone 1: Sweeper', 'zone_boss', 101101),
    (6302043, 'bbee_101101_zoneboss_353001', 'Hakumen - Zone 2: Tree of Origin', 'zone_boss', 101101),
    (6302044, 'bbee_101101_zoneboss_353101', 'Hakumen - Zone 2: Sand Serpent', 'zone_boss', 101101),
    (6302045, 'bbee_101101_zoneboss_351601', 'Hakumen - Zone 3: Defiling Eye', 'zone_boss', 101101),
    (6302046, 'bbee_101101_zoneboss_352101', 'Hakumen - Zone 3: Arakune', 'zone_boss', 101101),
    (6302047, 'bbee_101101_zoneboss_356201', 'Hakumen - Zone 4: Oread', 'zone_boss', 101101),
    (6302048, 'bbee_101101_zoneboss_356801', 'Hakumen - Zone 4: Nan-Fire Bite', 'zone_boss', 101101),
    (6302049, 'bbee_101401_zoneboss_350601', 'Hazama - Zone 1: Watcher', 'zone_boss', 101401),
    (6302050, 'bbee_101401_zoneboss_355202', 'Hazama - Zone 1: Sweeper', 'zone_boss', 101401),
    (6302051, 'bbee_101401_zoneboss_353001', 'Hazama - Zone 2: Tree of Origin', 'zone_boss', 101401),
    (6302052, 'bbee_101401_zoneboss_353101', 'Hazama - Zone 2: Sand Serpent', 'zone_boss', 101401),
    (6302053, 'bbee_101401_zoneboss_351601', 'Hazama - Zone 3: Defiling Eye', 'zone_boss', 101401),
    (6302054, 'bbee_101401_zoneboss_352101', 'Hazama - Zone 3: Arakune', 'zone_boss', 101401),
    (6302055, 'bbee_101401_zoneboss_356201', 'Hazama - Zone 4: Oread', 'zone_boss', 101401),
    (6302056, 'bbee_101401_zoneboss_356801', 'Hazama - Zone 4: Nan-Fire Bite', 'zone_boss', 101401),
    (6302057, 'bbee_101801_zoneboss_350601', 'Platinum the Trinity - Zone 1: Watcher', 'zone_boss', 101801),
    (6302058, 'bbee_101801_zoneboss_355202', 'Platinum the Trinity - Zone 1: Sweeper', 'zone_boss', 101801),
    (6302059, 'bbee_101801_zoneboss_353001', 'Platinum the Trinity - Zone 2: Tree of Origin', 'zone_boss', 101801),
    (6302060, 'bbee_101801_zoneboss_353101', 'Platinum the Trinity - Zone 2: Sand Serpent', 'zone_boss', 101801),
    (6302061, 'bbee_101801_zoneboss_351601', 'Platinum the Trinity - Zone 3: Defiling Eye', 'zone_boss', 101801),
    (6302062, 'bbee_101801_zoneboss_352101', 'Platinum the Trinity - Zone 3: Arakune', 'zone_boss', 101801),
    (6302063, 'bbee_101801_zoneboss_356201', 'Platinum the Trinity - Zone 4: Oread', 'zone_boss', 101801),
    (6302064, 'bbee_101801_zoneboss_356801', 'Platinum the Trinity - Zone 4: Nan-Fire Bite', 'zone_boss', 101801),
    (6302065, 'bbee_102201_zoneboss_350601', 'Bullet - Zone 1: Watcher', 'zone_boss', 102201),
    (6302066, 'bbee_102201_zoneboss_355202', 'Bullet - Zone 1: Sweeper', 'zone_boss', 102201),
    (6302067, 'bbee_102201_zoneboss_353001', 'Bullet - Zone 2: Tree of Origin', 'zone_boss', 102201),
    (6302068, 'bbee_102201_zoneboss_353101', 'Bullet - Zone 2: Sand Serpent', 'zone_boss', 102201),
    (6302069, 'bbee_102201_zoneboss_351601', 'Bullet - Zone 3: Defiling Eye', 'zone_boss', 102201),
    (6302070, 'bbee_102201_zoneboss_352101', 'Bullet - Zone 3: Arakune', 'zone_boss', 102201),
    (6302071, 'bbee_102201_zoneboss_356201', 'Bullet - Zone 4: Oread', 'zone_boss', 102201),
    (6302072, 'bbee_102201_zoneboss_356801', 'Bullet - Zone 4: Nan-Fire Bite', 'zone_boss', 102201),
    (6302073, 'bbee_102501_zoneboss_350601', 'Kokonoe - Zone 1: Watcher', 'zone_boss', 102501),
    (6302074, 'bbee_102501_zoneboss_355202', 'Kokonoe - Zone 1: Sweeper', 'zone_boss', 102501),
    (6302075, 'bbee_102501_zoneboss_353001', 'Kokonoe - Zone 2: Tree of Origin', 'zone_boss', 102501),
    (6302076, 'bbee_102501_zoneboss_353101', 'Kokonoe - Zone 2: Sand Serpent', 'zone_boss', 102501),
    (6302077, 'bbee_102501_zoneboss_351601', 'Kokonoe - Zone 3: Defiling Eye', 'zone_boss', 102501),
    (6302078, 'bbee_102501_zoneboss_352101', 'Kokonoe - Zone 3: Arakune', 'zone_boss', 102501),
    (6302079, 'bbee_102501_zoneboss_356201', 'Kokonoe - Zone 4: Oread', 'zone_boss', 102501),
    (6302080, 'bbee_102501_zoneboss_356801', 'Kokonoe - Zone 4: Nan-Fire Bite', 'zone_boss', 102501),
    (6302081, 'bbee_102801_zoneboss_350601', 'Λ-No.11- - Zone 1: Watcher', 'zone_boss', 102801),
    (6302082, 'bbee_102801_zoneboss_355202', 'Λ-No.11- - Zone 1: Sweeper', 'zone_boss', 102801),
    (6302083, 'bbee_102801_zoneboss_353001', 'Λ-No.11- - Zone 2: Tree of Origin', 'zone_boss', 102801),
    (6302084, 'bbee_102801_zoneboss_353101', 'Λ-No.11- - Zone 2: Sand Serpent', 'zone_boss', 102801),
    (6302085, 'bbee_102801_zoneboss_351601', 'Λ-No.11- - Zone 3: Defiling Eye', 'zone_boss', 102801),
    (6302086, 'bbee_102801_zoneboss_352101', 'Λ-No.11- - Zone 3: Arakune', 'zone_boss', 102801),
    (6302087, 'bbee_102801_zoneboss_356201', 'Λ-No.11- - Zone 4: Oread', 'zone_boss', 102801),
    (6302088, 'bbee_102801_zoneboss_356801', 'Λ-No.11- - Zone 4: Nan-Fire Bite', 'zone_boss', 102801),
    (6302089, 'bbee_102901_zoneboss_350601', 'Hibiki Kohaku - Zone 1: Watcher', 'zone_boss', 102901),
    (6302090, 'bbee_102901_zoneboss_355202', 'Hibiki Kohaku - Zone 1: Sweeper', 'zone_boss', 102901),
    (6302091, 'bbee_102901_zoneboss_353001', 'Hibiki Kohaku - Zone 2: Tree of Origin', 'zone_boss', 102901),
    (6302092, 'bbee_102901_zoneboss_353101', 'Hibiki Kohaku - Zone 2: Sand Serpent', 'zone_boss', 102901),
    (6302093, 'bbee_102901_zoneboss_351601', 'Hibiki Kohaku - Zone 3: Defiling Eye', 'zone_boss', 102901),
    (6302094, 'bbee_102901_zoneboss_352101', 'Hibiki Kohaku - Zone 3: Arakune', 'zone_boss', 102901),
    (6302095, 'bbee_102901_zoneboss_356201', 'Hibiki Kohaku - Zone 4: Oread', 'zone_boss', 102901),
    (6302096, 'bbee_102901_zoneboss_356801', 'Hibiki Kohaku - Zone 4: Nan-Fire Bite', 'zone_boss', 102901),
    (6302097, 'bbee_103101_zoneboss_350601', 'Naoto Kurogane - Zone 1: Watcher', 'zone_boss', 103101),
    (6302098, 'bbee_103101_zoneboss_355202', 'Naoto Kurogane - Zone 1: Sweeper', 'zone_boss', 103101),
    (6302099, 'bbee_103101_zoneboss_353001', 'Naoto Kurogane - Zone 2: Tree of Origin', 'zone_boss', 103101),
    (6302100, 'bbee_103101_zoneboss_353101', 'Naoto Kurogane - Zone 2: Sand Serpent', 'zone_boss', 103101),
    (6302101, 'bbee_103101_zoneboss_351601', 'Naoto Kurogane - Zone 3: Defiling Eye', 'zone_boss', 103101),
    (6302102, 'bbee_103101_zoneboss_352101', 'Naoto Kurogane - Zone 3: Arakune', 'zone_boss', 103101),
    (6302103, 'bbee_103101_zoneboss_356201', 'Naoto Kurogane - Zone 4: Oread', 'zone_boss', 103101),
    (6302104, 'bbee_103101_zoneboss_356801', 'Naoto Kurogane - Zone 4: Nan-Fire Bite', 'zone_boss', 103101),
    (6302105, 'bbee_103401_zoneboss_350601', 'Es - Zone 1: Watcher', 'zone_boss', 103401),
    (6302106, 'bbee_103401_zoneboss_355202', 'Es - Zone 1: Sweeper', 'zone_boss', 103401),
    (6302107, 'bbee_103401_zoneboss_353001', 'Es - Zone 2: Tree of Origin', 'zone_boss', 103401),
    (6302108, 'bbee_103401_zoneboss_353101', 'Es - Zone 2: Sand Serpent', 'zone_boss', 103401),
    (6302109, 'bbee_103401_zoneboss_351601', 'Es - Zone 3: Defiling Eye', 'zone_boss', 103401),
    (6302110, 'bbee_103401_zoneboss_352101', 'Es - Zone 3: Arakune', 'zone_boss', 103401),
    (6302111, 'bbee_103401_zoneboss_356201', 'Es - Zone 4: Oread', 'zone_boss', 103401),
    (6302112, 'bbee_103401_zoneboss_356801', 'Es - Zone 4: Nan-Fire Bite', 'zone_boss', 103401),
    (6302113, 'bbee_103501_zoneboss_350601', 'Mai Natsume - Zone 1: Watcher', 'zone_boss', 103501),
    (6302114, 'bbee_103501_zoneboss_355202', 'Mai Natsume - Zone 1: Sweeper', 'zone_boss', 103501),
    (6302115, 'bbee_103501_zoneboss_353001', 'Mai Natsume - Zone 2: Tree of Origin', 'zone_boss', 103501),
    (6302116, 'bbee_103501_zoneboss_353101', 'Mai Natsume - Zone 2: Sand Serpent', 'zone_boss', 103501),
    (6302117, 'bbee_103501_zoneboss_351601', 'Mai Natsume - Zone 3: Defiling Eye', 'zone_boss', 103501),
    (6302118, 'bbee_103501_zoneboss_352101', 'Mai Natsume - Zone 3: Arakune', 'zone_boss', 103501),
    (6302119, 'bbee_103501_zoneboss_356201', 'Mai Natsume - Zone 4: Oread', 'zone_boss', 103501),
    (6302120, 'bbee_103501_zoneboss_356801', 'Mai Natsume - Zone 4: Nan-Fire Bite', 'zone_boss', 103501),
    (6302121, 'bbee_103701_zoneboss_350601', 'ICEY - Zone 1: Watcher', 'zone_boss', 103701),
    (6302122, 'bbee_103701_zoneboss_355202', 'ICEY - Zone 1: Sweeper', 'zone_boss', 103701),
    (6302123, 'bbee_103701_zoneboss_353001', 'ICEY - Zone 2: Tree of Origin', 'zone_boss', 103701),
    (6302124, 'bbee_103701_zoneboss_353101', 'ICEY - Zone 2: Sand Serpent', 'zone_boss', 103701),
    (6302125, 'bbee_103701_zoneboss_351601', 'ICEY - Zone 3: Defiling Eye', 'zone_boss', 103701),
    (6302126, 'bbee_103701_zoneboss_352101', 'ICEY - Zone 3: Arakune', 'zone_boss', 103701),
    (6302127, 'bbee_103701_zoneboss_356201', 'ICEY - Zone 4: Oread', 'zone_boss', 103701),
    (6302128, 'bbee_103701_zoneboss_356801', 'ICEY - Zone 4: Nan-Fire Bite', 'zone_boss', 103701),
    (6302129, 'bbee_103801_zoneboss_350601', 'The Prisoner - Zone 1: Watcher', 'zone_boss', 103801),
    (6302130, 'bbee_103801_zoneboss_355202', 'The Prisoner - Zone 1: Sweeper', 'zone_boss', 103801),
    (6302131, 'bbee_103801_zoneboss_353001', 'The Prisoner - Zone 2: Tree of Origin', 'zone_boss', 103801),
    (6302132, 'bbee_103801_zoneboss_353101', 'The Prisoner - Zone 2: Sand Serpent', 'zone_boss', 103801),
    (6302133, 'bbee_103801_zoneboss_351601', 'The Prisoner - Zone 3: Defiling Eye', 'zone_boss', 103801),
    (6302134, 'bbee_103801_zoneboss_352101', 'The Prisoner - Zone 3: Arakune', 'zone_boss', 103801),
    (6302135, 'bbee_103801_zoneboss_356201', 'The Prisoner - Zone 4: Oread', 'zone_boss', 103801),
    (6302136, 'bbee_103801_zoneboss_356801', 'The Prisoner - Zone 4: Nan-Fire Bite', 'zone_boss', 103801),
    (6303001, 'bbee_boss_503301', 'Susanoo', 'shared_boss', None),
    (6303002, 'bbee_boss_503601', 'Take-Mikazuchi', 'shared_boss', None),
    (6303003, 'bbee_boss_503401', 'Izanami', 'shared_boss', None),
    (6304002, 'bbee_mind_level_2', 'Mind Upgrade - Level 2', 'mind_level', None),
    (6304003, 'bbee_mind_level_3', 'Mind Upgrade - Level 3', 'mind_level', None),
    (6304004, 'bbee_mind_level_4', 'Mind Upgrade - Level 4', 'mind_level', None),
    (6304005, 'bbee_mind_level_5', 'Mind Upgrade - Level 5', 'mind_level', None),
    (6304006, 'bbee_mind_level_6', 'Mind Upgrade - Level 6', 'mind_level', None),
    (6304007, 'bbee_mind_level_7', 'Mind Upgrade - Level 7', 'mind_level', None),
    (6304008, 'bbee_mind_level_8', 'Mind Upgrade - Level 8', 'mind_level', None),
    (6304009, 'bbee_mind_level_9', 'Mind Upgrade - Level 9', 'mind_level', None),
    (6304010, 'bbee_mind_level_10', 'Mind Upgrade - Level 10', 'mind_level', None),
    (6304011, 'bbee_mind_level_11', 'Mind Upgrade - Level 11', 'mind_level', None),
    (6304012, 'bbee_mind_level_12', 'Mind Upgrade - Level 12', 'mind_level', None),
    (6304013, 'bbee_mind_level_13', 'Mind Upgrade - Level 13', 'mind_level', None),
    (6304014, 'bbee_mind_level_14', 'Mind Upgrade - Level 14', 'mind_level', None),
    (6304015, 'bbee_mind_level_15', 'Mind Upgrade - Level 15', 'mind_level', None),
    (6304016, 'bbee_mind_level_16', 'Mind Upgrade - Level 16', 'mind_level', None),
    (6304017, 'bbee_mind_level_17', 'Mind Upgrade - Level 17', 'mind_level', None),
    (6304018, 'bbee_mind_level_18', 'Mind Upgrade - Level 18', 'mind_level', None),
    (6304019, 'bbee_mind_level_19', 'Mind Upgrade - Level 19', 'mind_level', None),
    (6304020, 'bbee_mind_level_20', 'Mind Upgrade - Level 20', 'mind_level', None),
    (6304021, 'bbee_mind_level_21', 'Mind Upgrade - Level 21', 'mind_level', None),
    (6304022, 'bbee_mind_level_22', 'Mind Upgrade - Level 22', 'mind_level', None),
    (6304023, 'bbee_mind_level_23', 'Mind Upgrade - Level 23', 'mind_level', None),
    (6304024, 'bbee_mind_level_24', 'Mind Upgrade - Level 24', 'mind_level', None),
    (6304025, 'bbee_mind_level_25', 'Mind Upgrade - Level 25', 'mind_level', None),
    (6304026, 'bbee_mind_level_26', 'Mind Upgrade - Level 26', 'mind_level', None),
    (6304027, 'bbee_mind_level_27', 'Mind Upgrade - Level 27', 'mind_level', None),
    (6304028, 'bbee_mind_level_28', 'Mind Upgrade - Level 28', 'mind_level', None),
    (6304029, 'bbee_mind_level_29', 'Mind Upgrade - Level 29', 'mind_level', None),
    (6304030, 'bbee_mind_level_30', 'Mind Upgrade - Level 30', 'mind_level', None),
    (6304031, 'bbee_mind_level_31', 'Mind Upgrade - Level 31', 'mind_level', None),
    (6304032, 'bbee_mind_level_32', 'Mind Upgrade - Level 32', 'mind_level', None),
    (6304033, 'bbee_mind_level_33', 'Mind Upgrade - Level 33', 'mind_level', None),
    (6304034, 'bbee_mind_level_34', 'Mind Upgrade - Level 34', 'mind_level', None),
    (6304035, 'bbee_mind_level_35', 'Mind Upgrade - Level 35', 'mind_level', None),
    (6304036, 'bbee_mind_level_36', 'Mind Upgrade - Level 36', 'mind_level', None),
    (6304037, 'bbee_mind_level_37', 'Mind Upgrade - Level 37', 'mind_level', None),
    (6304038, 'bbee_mind_level_38', 'Mind Upgrade - Level 38', 'mind_level', None),
    (6304039, 'bbee_mind_level_39', 'Mind Upgrade - Level 39', 'mind_level', None),
    (6304040, 'bbee_mind_level_40', 'Mind Upgrade - Level 40', 'mind_level', None),
    (6304041, 'bbee_mind_level_41', 'Mind Upgrade - Level 41', 'mind_level', None),
    (6304042, 'bbee_mind_level_42', 'Mind Upgrade - Level 42', 'mind_level', None),
    (6304043, 'bbee_mind_level_43', 'Mind Upgrade - Level 43', 'mind_level', None),
    (6304044, 'bbee_mind_level_44', 'Mind Upgrade - Level 44', 'mind_level', None),
    (6304045, 'bbee_mind_level_45', 'Mind Upgrade - Level 45', 'mind_level', None),
    (6304046, 'bbee_mind_level_46', 'Mind Upgrade - Level 46', 'mind_level', None),
    (6304047, 'bbee_mind_level_47', 'Mind Upgrade - Level 47', 'mind_level', None),
    (6304048, 'bbee_mind_level_48', 'Mind Upgrade - Level 48', 'mind_level', None),
    (6304049, 'bbee_mind_level_49', 'Mind Upgrade - Level 49', 'mind_level', None),
    (6304050, 'bbee_mind_level_50', 'Mind Upgrade - Level 50', 'mind_level', None),
    (6305001, 'bbee_tactics_15', 'Tactics Collected - 15', 'tactics', None),
    (6305002, 'bbee_tactics_30', 'Tactics Collected - 30', 'tactics', None),
    (6305003, 'bbee_tactics_45', 'Tactics Collected - 45', 'tactics', None),
    (6305004, 'bbee_tactics_60', 'Tactics Collected - 60', 'tactics', None),
    (6305005, 'bbee_tactics_75', 'Tactics Collected - 75', 'tactics', None),
    (6305006, 'bbee_tactics_90', 'Tactics Collected - 90', 'tactics', None),
    (6305007, 'bbee_tactics_105', 'Tactics Collected - 105', 'tactics', None),
    (6305008, 'bbee_tactics_120', 'Tactics Collected - 120', 'tactics', None),
    (6305009, 'bbee_tactics_135', 'Tactics Collected - 135', 'tactics', None),
    (6305010, 'bbee_tactics_150', 'Tactics Collected - 150', 'tactics', None),
    (6306001, 'bbee_mind_crystal_2', 'Mind Crystal - Bloodthirst', 'mind_crystal', None),
    (6306002, 'bbee_mind_crystal_3', 'Mind Crystal - Violent Impact', 'mind_crystal', None),
    (6306003, 'bbee_mind_crystal_4', 'Mind Crystal - Giant Slayer', 'mind_crystal', None),
    (6306004, 'bbee_mind_crystal_5', 'Mind Crystal - Trap Resistance', 'mind_crystal', None),
    (6306005, 'bbee_mind_crystal_6', 'Mind Crystal - Indestructible', 'mind_crystal', None),
    (6306006, 'bbee_mind_crystal_7', 'Mind Crystal - Strong Momentum', 'mind_crystal', None),
    (6306007, 'bbee_mind_crystal_8', 'Mind Crystal - Blind Rage', 'mind_crystal', None),
    (6306008, 'bbee_mind_crystal_10', 'Mind Crystal - Infiltration', 'mind_crystal', None),
    (6306009, 'bbee_mind_crystal_13', 'Mind Crystal - Exhilaration', 'mind_crystal', None),
    (6306010, 'bbee_mind_crystal_14', 'Mind Crystal - Not Dead Yet', 'mind_crystal', None),
    (6306011, 'bbee_mind_crystal_15', 'Mind Crystal - Concussive Strikes', 'mind_crystal', None),
    (6306012, 'bbee_mind_crystal_16', 'Mind Crystal - Defensive Combo', 'mind_crystal', None),
    (6306013, 'bbee_mind_crystal_17', 'Mind Crystal - Perseverance', 'mind_crystal', None),
    (6306014, 'bbee_mind_crystal_18', 'Mind Crystal - The More The Merrier', 'mind_crystal', None),
    (6306015, 'bbee_mind_crystal_20', 'Mind Crystal - Emotional Value', 'mind_crystal', None),
    (6306016, 'bbee_mind_crystal_21', 'Mind Crystal - Respite', 'mind_crystal', None),
    (6306017, 'bbee_mind_crystal_22', 'Mind Crystal - Discount', 'mind_crystal', None),
    (6306018, 'bbee_mind_crystal_23', 'Mind Crystal - Domination', 'mind_crystal', None),
    (6306020, 'bbee_mind_crystal_25', 'Mind Crystal - Take Initiative', 'mind_crystal', None),
    (6306021, 'bbee_mind_crystal_28', 'Mind Crystal - Compliment of Death', 'mind_crystal', None),
    (6306023, 'bbee_mind_crystal_34', 'Mind Crystal - Blooming Vigor', 'mind_crystal', None),
    (6306024, 'bbee_mind_crystal_35', 'Mind Crystal - Expanded Foundation', 'mind_crystal', None),
    (6306025, 'bbee_mind_crystal_36', 'Mind Crystal - Chance Boost: Light', 'mind_crystal', None),
    (6306026, 'bbee_mind_crystal_37', 'Mind Crystal - Chance Boost: Ice', 'mind_crystal', None),
    (6306027, 'bbee_mind_crystal_38', 'Mind Crystal - Chance Boost: Fire', 'mind_crystal', None),
    (6306028, 'bbee_mind_crystal_39', 'Mind Crystal - Chance Boost: Lightning', 'mind_crystal', None),
    (6306029, 'bbee_mind_crystal_40', 'Mind Crystal - Chance Boost: Dark', 'mind_crystal', None),
    (6306030, 'bbee_mind_crystal_41', 'Mind Crystal - Chance Boost: Poison', 'mind_crystal', None),
    (6306031, 'bbee_mind_crystal_42', 'Mind Crystal - Chance Boost: Blade', 'mind_crystal', None),
    (6306032, 'bbee_mind_crystal_43', 'Mind Crystal - Curse to Boon', 'mind_crystal', None),
    (6306034, 'bbee_mind_crystal_46', 'Mind Crystal - Mixture Enhancement', 'mind_crystal', None),
    (6306035, 'bbee_mind_crystal_47', 'Mind Crystal - Vengeful Wrath', 'mind_crystal', None),
    (6306036, 'bbee_mind_crystal_48', 'Mind Crystal - Starting Well-off', 'mind_crystal', None),
    (6306037, 'bbee_mind_crystal_51', 'Mind Crystal - Solo Performance', 'mind_crystal', None),
    (6306038, 'bbee_mind_crystal_52', 'Mind Crystal - Perennial', 'mind_crystal', None),
    (6306039, 'bbee_mind_crystal_53', 'Mind Crystal - Terminal Predator', 'mind_crystal', None),
    (6306040, 'bbee_mind_crystal_54', 'Mind Crystal - Recycling Expert', 'mind_crystal', None),
    (6306041, 'bbee_mind_crystal_55', 'Mind Crystal - Legacy Protocol', 'mind_crystal', None),
    (6306042, 'bbee_mind_crystal_56', 'Mind Crystal - Flow State', 'mind_crystal', None),
    # END GENERATED LOCATION_ROWS
)

LOCATION_DEFS: tuple[LocationDef, ...] = tuple(LocationDef(*row) for row in LOCATION_ROWS)
LOCATION_BY_KEY: dict[str, LocationDef] = {loc.key: loc for loc in LOCATION_DEFS}
LOCATION_BY_NAME: dict[str, LocationDef] = {loc.name: loc for loc in LOCATION_DEFS}
LOCATION_NAME_TO_ID: dict[str, int] = {loc.name: loc.location_id for loc in LOCATION_DEFS}

# Zone bosses: (zone, bossId) for both bosses of each zone 1..4.
ZONE_BOSS_ROWS: tuple[tuple[int, int], ...] = (
    # BEGIN GENERATED ZONE_BOSS_ROWS
    (1, 350601),
    (1, 355202),
    (2, 353001),
    (2, 353101),
    (3, 351601),
    (3, 352101),
    (4, 356201),
    (4, 356801),
    # END GENERATED ZONE_BOSS_ROWS
)

BOSS_ZONE: dict[int, int] = {boss_id: zone for zone, boss_id in ZONE_BOSS_ROWS}

ZONE_LOCATION: dict[tuple[int, int], LocationDef] = {}
ZONE_BOSS_LOCATIONS: dict[tuple[int, int], tuple[LocationDef, ...]] = {}
CLEAR_LOCATION: dict[int, LocationDef] = {}
SHARED_BOSS_LOCATIONS: dict[int, LocationDef] = {}
MIND_LEVEL_LOCATION: dict[int, LocationDef] = {}
TACTICS_LOCATION: dict[int, LocationDef] = {}
CRYSTAL_LOCATION: dict[int, LocationDef] = {}

for _loc in LOCATION_DEFS:
    _key = _loc.key
    if _loc.family == "zone":
        _actor = int(_key.removeprefix("bbee_").rsplit("_zone_", 1)[0])
        _zone = int(_key.rsplit("_", 1)[1])
        ZONE_LOCATION[(_actor, _zone)] = _loc
    elif _loc.family == "clear":
        CLEAR_LOCATION[int(_key.removeprefix("bbee_").removesuffix("_clear"))] = _loc
    elif _loc.family == "shared_boss":
        SHARED_BOSS_LOCATIONS[int(_key.removeprefix("bbee_boss_"))] = _loc
    elif _loc.family == "mind_level":
        MIND_LEVEL_LOCATION[int(_key.removeprefix("bbee_mind_level_"))] = _loc
    elif _loc.family == "tactics":
        TACTICS_LOCATION[int(_key.removeprefix("bbee_tactics_"))] = _loc
    elif _loc.family == "mind_crystal":
        CRYSTAL_LOCATION[int(_key.removeprefix("bbee_mind_crystal_"))] = _loc
    elif _loc.family != "zone_boss":  # pragma: no cover - catalog guard
        raise CatalogError(f"Unknown location family {_loc.family!r} for {_loc.key!r}")

for _loc in LOCATION_DEFS:
    if _loc.family != "zone_boss":
        continue
    _actor_part, _boss_part = _loc.key.removeprefix("bbee_").rsplit("_zoneboss_", 1)
    _actor, _boss = int(_actor_part), int(_boss_part)
    _zone = BOSS_ZONE[_boss]
    ZONE_BOSS_LOCATIONS[(_actor, _zone)] = (
        *ZONE_BOSS_LOCATIONS.get((_actor, _zone), ()),
        _loc,
    )

ZONE_BOSS_LOCATIONS = {
    key: tuple(sorted(value, key=lambda entry: entry.location_id))
    for key, value in ZONE_BOSS_LOCATIONS.items()
}

ZONE_BOSSES_BY_ZONE: dict[int, tuple[int, ...]] = {
    zone: tuple(sorted(boss for boss, boss_zone in BOSS_ZONE.items() if boss_zone == zone))
    for zone in range(1, 5)
}


def actor_name(actor: int) -> str:
    return ACTOR_NAMES[actor]


def region_zone_name(actor: int, zone: int) -> str:
    return f"{actor_name(actor)} Zone {zone}"


def region_crystal_name(crystal_id: int) -> str:
    return f"Mind Crystal {crystal_id}"


def region_mind_tier_name(tier: int) -> str:
    return f"Mind Zone {tier}"


def entitled_actors(dlc_owned: set[str], include_collab_characters: bool) -> list[int]:
    """Return the dynamic entitled actor set from the player-declared DLC list."""
    excluded = {DLC_ACTOR_BY_TAG[tag] for tag in DLC_TAGS if tag not in dlc_owned}
    if not include_collab_characters:
        excluded |= COLLAB_ACTORS
    return [actor for actor in ACTORS if actor not in excluded]


def validate_catalog() -> None:
    """Fail loudly when the committed catalog no longer matches the contract."""

    if len(ITEM_DEFS) != 244:
        raise CatalogError(f"expected 244 item definitions, got {len(ITEM_DEFS)}")
    if PROGRESSIVE_ZONE_ACCESS_ITEM.max_copies != len(ZONES) - 1:
        raise CatalogError(
            "Progressive Zone Access must have one copy per zone beyond zone 1"
        )
    if HEAT_REGULATOR_ITEM.max_copies != 20:
        raise CatalogError(
            "Progressive Entropy Reduction needs 20 copies (100 starting / 5 step max)"
        )
    if HEAT_REGULATOR_ITEM.category != "progression":
        raise CatalogError(
            "Progressive Entropy Reduction must be progression (advancement for fill); "
            "no rule may gate on it"
        )
    if ADVANCED_MODE_ITEM.max_copies != 1 or ADVANCED_MODE_ITEM.category != "progression":
        raise CatalogError("Advanced Mode must be one progression item")
    if NORMAL_MODE_ITEM.max_copies != 1 or NORMAL_MODE_ITEM.category != "progression":
        raise CatalogError("Normal Mode must be one progression item")
    if any(key.startswith("bbee_item_zone_access_") for key in ITEM_BY_KEY):
        raise CatalogError("a per-zone access item is still in the active catalog")
    # The separator is the spaced ASCII hyphen; the em dash is banned in names (#155).
    if any("\u2014" in item.name for item in ITEM_DEFS):
        raise CatalogError("an item name contains an em dash (U+2014); use an ASCII hyphen")
    if any("\u2014" in location.name for location in LOCATION_DEFS):
        raise CatalogError("a location name contains an em dash (U+2014); use an ASCII hyphen")
    if len(ITEM_NAME_TO_ID) != len(ITEM_DEFS):
        raise CatalogError("duplicate item names in the catalog")
    if len(ITEM_BY_KEY) != len(ITEM_DEFS):
        raise CatalogError("duplicate item keys in the catalog")

    if len(LOCATION_DEFS) != 356:
        raise CatalogError(f"expected 356 locations, got {len(LOCATION_DEFS)}")
    if len(LOCATION_NAME_TO_ID) != len(LOCATION_DEFS):
        raise CatalogError("duplicate location names in the catalog")
    if len(LOCATION_BY_KEY) != len(LOCATION_DEFS):
        raise CatalogError("duplicate location keys in the catalog")

    if len(ACTORS) != 17:
        raise CatalogError(f"expected 17 actors, got {len(ACTORS)}")
    if set(ACTORS) != set(CHARACTER_ITEM_BY_ACTOR):
        raise CatalogError("actor character-item table is incomplete")
    if sum(len(items) for items in POTENTIAL_ITEMS_BY_ACTOR.values()) != 171:
        raise CatalogError("expected 171 normal potential lines")
    if len(CRYSTAL_ITEM_BY_ID) != 42:
        raise CatalogError(f"expected 42 crystals, got {len(CRYSTAL_ITEM_BY_ID)}")
    if len(CRYSTAL_LOCATION) != 39:
        raise CatalogError(f"expected 39 crystal locations, got {len(CRYSTAL_LOCATION)}")
    if not set(CRYSTAL_LOCATION) <= set(CRYSTAL_BAND_BY_ID):
        raise CatalogError("a crystal location has no band")
    if not set(CRYSTAL_RULE_ZONE) <= set(CRYSTAL_LOCATION):
        raise CatalogError("a crystal zone rule has no crystal location")
    if CRYSTAL_BAND_COUNT != 9:
        raise CatalogError(f"expected 9 crystal bands, got {CRYSTAL_BAND_COUNT}")
    if len(MIND_LEVEL_LOCATION) != 49:
        raise CatalogError(f"expected 49 mind levels, got {len(MIND_LEVEL_LOCATION)}")
    if set(MIND_LEVEL_LOCATION) != set(range(2, MIND_LEVEL_CAP + 1)):
        raise CatalogError("mind levels are not 2..50")
    if set(MIND_LEVEL_TIER) != set(range(2, MIND_LEVEL_CAP + 1)):
        raise CatalogError("every mind level 2..50 must map to a zone tier")
    if MIND_TIER_SIZES != (8, 8, 8, 8, 8, 9):
        raise CatalogError(f"unexpected mind tier sizes: {MIND_TIER_SIZES}")
    if set(TACTICS_LOCATION) != set(TACTICS_THRESHOLDS):
        raise CatalogError("tactics thresholds do not match the V1 policy")
    if set(SHARED_BOSS_LOCATIONS) != set(SHARED_BOSS_IDS):
        raise CatalogError("shared boss locations do not match the V1 policy")
    if len(ZONE_LOCATION) != 17 * 6:
        raise CatalogError(f"expected 102 zone locations, got {len(ZONE_LOCATION)}")
    if len(ZONE_BOSS_LOCATIONS) != 17 * 4:
        raise CatalogError(f"expected 68 zone-boss region groups, got {len(ZONE_BOSS_LOCATIONS)}")
    if any(
        len(ZONE_BOSS_LOCATIONS.get((actor, zone), ())) != 2
        for actor in ACTORS
        for zone in range(1, 5)
    ):
        raise CatalogError("every actor/zone 1..4 must have exactly two zone bosses")
    if any(len(ZONE_BOSSES_BY_ZONE.get(zone, ())) != 2 for zone in range(1, 5)):
        raise CatalogError("every zone 1..4 must have exactly two boss ids")
    if len(CLEAR_LOCATION) != 17:
        raise CatalogError(f"expected 17 clear locations, got {len(CLEAR_LOCATION)}")

    if RETIRED_ITEM_IDS & {item.item_id for item in ITEM_DEFS}:
        raise CatalogError("a retired item id was reused")
    if RETIRED_LOCATION_IDS & {loc.location_id for loc in LOCATION_DEFS}:
        raise CatalogError("a retired location id was reused")
    if RETIRED_ITEM_KEYS & set(ITEM_BY_KEY):
        raise CatalogError("a retired item key was reused")
    if RETIRED_LOCATION_KEYS & set(LOCATION_BY_KEY):
        raise CatalogError("a retired location key was reused")

    item_ids = [item.item_id for item in ITEM_DEFS]
    if len(item_ids) != len(set(item_ids)):
        raise CatalogError("duplicate item ids in the catalog")
    location_ids = [loc.location_id for loc in LOCATION_DEFS]
    if len(location_ids) != len(set(location_ids)):
        raise CatalogError("duplicate location ids in the catalog")


validate_catalog()
