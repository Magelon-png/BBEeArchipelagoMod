"""Player options for the reference BBEe world (issue #44).

Only the options that change logic or the item/location budget are modelled.
The production world will grow the remaining player-facing options; this file
is the simulation contract.
"""

from dataclasses import dataclass

from Options import Choice, DeathLinkMixin, DefaultOnToggle, OptionSet, PerGameCommonOptions, Range

from .data import DLC_TAGS


class DlcOwned(OptionSet):
    """The PC DLC character packs the player owns.

    Empty means no DLC, so the four DLC actors and their 15 locations each are
    excluded.  This is the player-declared half of discovery 21; the mod still
    validates the actual install at connect.
    """

    display_name = "DLC Owned"
    valid_keys = frozenset(DLC_TAGS)


class IncludeCollabCharacters(DefaultOnToggle):
    """Include the collab characters ICEY (103701) and The Prisoner (103801).

    Both were verified to start a normal Breed run on 2026-11-25.
    """

    display_name = "Include Collab Characters"


class DifficultyModel(Choice):
    """How Master/Expert availability is modelled.

    native_heat uses the conservative post-first-run / post-clear proxies.
    forced_max is the #20 soft maximum: Master/Expert are available from the
    start, but the mode is not forced.
    """

    display_name = "Difficulty Model"
    option_native_heat = 0
    option_forced_max = 1
    default = option_native_heat


class StartingCharacter(Choice):
    """The per-slot starting character granted from slot_data.

    ``random`` is Archipelago's built-in choice resolver: it picks one actor
    from the defined options during YAML rolling.  The drawn actor is
    precollected for logic and is not placed in the item pool.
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
    def from_text(cls, text: str):
        """Keep ``random`` as an unresolved 0 so the world can restrict the draw.

        Archipelago's built-in ``random`` resolver picks from every defined
        option, including DLC actors the slot does not own.  The world must draw
        from the entitled set instead.
        """
        if text.lower() == "random":
            return cls(0)
        return super().from_text(text)


class TrapPercentage(Range):
    """Share of the post-progression item budget that becomes traps.

    The V1 default split is 61 traps / 55 filler at N=17, i.e. 53% at 116 slots.
    0 turns every trap into filler; logic must be identical either way.
    """

    display_name = "Trap Percentage"
    range_start = 0
    range_end = 100
    default = 53


@dataclass
class BBeeOptions(PerGameCommonOptions, DeathLinkMixin):
    dlc_owned: DlcOwned
    include_collab_characters: IncludeCollabCharacters
    difficulty_model: DifficultyModel
    starting_character: StartingCharacter
    trap_percentage: TrapPercentage
