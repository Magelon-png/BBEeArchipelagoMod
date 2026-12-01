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
    """How Advanced and Extreme difficulty are made available.

    Only ``normal`` is generated: Normal, Advanced and Extreme are available from
    the start, and no item or check requires you to play a specific difficulty.
    """

    display_name = "Difficulty Model"
    option_normal = 1
    default = option_normal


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
    starting_character: StartingCharacter
    potential_handling: PotentialHandling
    trap_percentage: TrapPercentage
