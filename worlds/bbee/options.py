"""Player options for the BlazBlue Entropy Effect world.

``accessibility`` is the standard AP option but its default is ``full``: the
V1 logic allows every check in a seed, and the completionist default matches
the measured production graph. ``minimal`` stays available for short,
goal-focused seeds.
"""

from __future__ import annotations

from dataclasses import dataclass

from Options import (
    Accessibility,
    Choice,
    DeathLinkMixin,
    DefaultOnToggle,
    OptionSet,
    PerGameCommonOptions,
    Range,
    Toggle,
)

from .data import DLC_TAGS


class BBeeAccessibility(Accessibility):
    """How many checks the generator guarantees to be reachable.

    ``full`` (default) guarantees every check in the seed. ``minimal`` guarantees
    only the three-clear goal, so optional checks may be out of reach.
    """

    default = Accessibility.option_full


class DlcOwned(OptionSet):
    """The PC DLC character packs you own.

    Valid values: Rachel, Hazama, Bullet, Naoto.

    List only the packs you actually own. An unlisted pack is left out of the
    seed entirely: no character, no zones, no bosses and no clear check for it.
    An empty list means no DLC. The mod checks the real installation when it
    connects.
    """

    display_name = "DLC Owned"
    valid_keys = frozenset(DLC_TAGS)


class IncludeCollabCharacters(DefaultOnToggle):
    """Include the collab characters ICEY and The Prisoner.

    Both play the same Mind Training sessions as the other characters. Turning
    this off removes both characters and their checks from the seed.
    """

    display_name = "Include Collab Characters"


class DifficultyModel(Choice):
    """How Advanced and Extreme difficulty are set up.

    ``normal``: Normal, Advanced and Extreme are available from the start, and the
    Entropy menu stays your own choice.

    ``progressive_entropy``: the same three modes are available from the start, and the
    mod applies the progressive Entropy setup: both Advanced and Extreme share the
    floor set by ``starting_minimum_entropy`` and lowered by each Progressive entropy
    reduction copy, Extreme is selected first, and saving the Entropy menu below that
    floor is refused.

    No item or check requires you to play a specific difficulty either way.
    """

    display_name = "Difficulty Model"
    option_normal = 1
    option_progressive_entropy = 2
    default = option_normal


class DifficultyUnlocks(Toggle):
    """Whether Advanced and Normal are unlocked by items.

    Off (default): Normal, Advanced and Extreme are available from the start, as in
    the normal difficulty model.

    On: the player starts with ``difficulty_unlock_start`` only (Extreme by default).
    The other two difficulties are progression items in the pool
    (Normal Mode / Advanced Mode / Extreme Mode), and the AP clear can be earned
    on any unlocked mode. Only available with
    ``difficulty_model: progressive_entropy``.
    """

    display_name = "Progressive Difficulty Unlocks"
    default = 0


class DifficultyUnlockStart(Choice):
    """Which difficulty is available from the start when ``difficulty_unlocks`` is on.

    The other two difficulties are unlocked by their one-copy progression items
    (Normal Mode, Advanced Mode, Extreme Mode). Only applied when
    ``difficulty_unlocks`` is on; the default keeps the 2.3.0 behaviour (Extreme
    only at the start).
    """

    display_name = "Progressive Difficulty Start"
    option_normal = 1
    option_advanced = 2
    option_extreme = 3
    default = option_extreme


class StartingMinimumEntropy(Range):
    """The shared Entropy floor before any Progressive entropy reduction copy.

    Only applied with ``difficulty_model: progressive_entropy``; a ``normal`` seed
    keeps the effective default (100 with a 10-point step).

    ``100`` (default) starts the floor at the live Entropy cap. Each Progressive
    entropy reduction copy lowers it by ``progressive_entropy_step`` until it reaches
    0. ``0`` places no copies at all.
    """

    display_name = "Starting Minimum Entropy"
    range_start = 0
    range_end = 100
    default = 100


class ProgressiveEntropyStep(Choice):
    """How much one Progressive entropy reduction copy lowers the floor.

    Only applied with ``difficulty_model: progressive_entropy``. ``10`` (default)
    lowers the floor by 10 per copy; ``5`` lowers it by 5, so the world places twice
    as many copies for the same starting minimum.
    """

    display_name = "Progressive Entropy Step"
    option_10 = 10
    option_5 = 5
    default = option_10


class StartingCharacter(Choice):
    """The character your slot starts with.

    ``random`` draws one from the characters your options entitle you to: a DLC
    character is only eligible when its pack is listed in ``dlc_owned``, and
    ICEY or The Prisoner only when ``include_collab_characters`` is on.

    Naming an ineligible character stops generation with an error instead of
    substituting another character.
    """

    display_name = "Starting Character"
    option_ragna = 100101
    option_jin = 100201
    option_noel = 100301
    option_rachel = 100401
    option_taokaka = 100501
    option_hakumen = 101101
    option_hazama = 101401
    option_platinum = 101801
    option_bullet = 102201
    option_kokonoe = 102501
    option_lambda = 102801
    option_hibiki = 102901
    option_naoto = 103101
    option_es = 103401
    option_mai = 103501
    option_icey = 103701
    option_prisoner = 103801
    default = 0

    @classmethod
    def from_text(cls, text: str) -> "StartingCharacter":
        if text.strip().lower() in {"random", "0"}:
            return cls(0)
        return super().from_text(text)


# Archipelago's ``Choice`` metaclass refuses a manually assigned ``option_random``
# attribute.  Add the sentinel after class creation so the generated template
# still shows ``random`` and ``current_key``/``from_any`` behave like a normal
# choice.  ``generate_early`` resolves the sentinel from the entitled actor set.
StartingCharacter.options["random"] = 0
StartingCharacter.name_lookup[0] = "random"


class PotentialHandling(Choice):
    """How received Potential lines are used in a Mind Training session.

    ``add_to_pool`` follows vanilla progression: each received Potential line becomes
    eligible for the session's potential rooms and offers. Selecting the line in a
    potential room, shop or other reward screen grants only one level inside that line;
    later levels follow the line's normal order. ``auto_grant`` grants the whole line
    (every level) for the character when a session starts, and immediately when the line
    arrives during a session; no Potential rooms or offers appear.

    The default is ``auto_grant``. Neither value changes which lines you receive.
    Co-op and Team sessions keep the offer behaviour.
    """

    display_name = "Potential Handling"
    option_add_to_pool = 0
    option_auto_grant = 50
    default = option_auto_grant


class TrapPercentage(Range):
    """Share of the remaining item slots that become traps.

    After characters, zone access, potentials, Mind upgrades and crystals are
    placed, the rest of the pool is traps and filler. This option sets the trap
    share; the rest becomes filler.

    The default is 50%. ``0`` turns every trap into filler and ``100`` turns
    every filler slot into a trap; the logic is identical either way.
    """

    display_name = "Trap Percentage"
    range_start = 0
    range_end = 100
    default = 50


@dataclass
class BBeeOptions(PerGameCommonOptions, DeathLinkMixin):
    """The complete YAML option surface for the world."""

    accessibility: BBeeAccessibility
    dlc_owned: DlcOwned
    include_collab_characters: IncludeCollabCharacters
    difficulty_model: DifficultyModel
    difficulty_unlocks: DifficultyUnlocks
    difficulty_unlock_start: DifficultyUnlockStart
    starting_minimum_entropy: StartingMinimumEntropy
    progressive_entropy_step: ProgressiveEntropyStep
    starting_character: StartingCharacter
    potential_handling: PotentialHandling
    trap_percentage: TrapPercentage
