"""Player options for the BlazBlue Entropy Effect world.

Option defaults follow discovery 38 §6.  ``accessibility`` is the standard AP
option but its V1 default is ``minimal``: the ``native_heat`` Master/Expert
proxies are conservative, so ``full`` is best-effort until the difficulty model
is exact.  Players who select ``forced_max`` should normally also select
``full``.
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
    """The standard accessibility option, defaulting to ``minimal`` for V1."""

    default = Accessibility.option_minimal


class DlcOwned(OptionSet):
    """The PC DLC character packs the player owns.

    An empty list means no DLC, so the four DLC actors and their 15 locations
    each are excluded.  This is the player-declared half of discovery 21; the
    mod still validates the actual install at connect.
    """

    display_name = "DLC Owned"
    valid_keys = frozenset(DLC_TAGS)


class IncludeCollabCharacters(DefaultOnToggle):
    """Include the collab characters ICEY (103701) and The Prisoner (103801).

    Both were verified to start a normal Breed run on 2026-11-25.  They are
    unlockType=6 collab characters, not DLC packs.
    """

    display_name = "Include Collab Characters"


class DifficultyModel(Choice):
    """How Master/Expert availability is modelled.

    ``native_heat`` uses the conservative post-first-run / post-clear proxies.
    ``forced_max`` is the #20 soft maximum: Master/Expert are available from the
    start, but the mode is not forced.
    """

    display_name = "Difficulty Model"
    option_native_heat = 0
    option_forced_max = 1
    default = option_native_heat


class StartingCharacter(Choice):
    """The per-slot starting character granted from ``slot_data``.

    ``random`` is resolved by the world in ``generate_early`` from the *entitled*
    actor set.  Archipelago's built-in ``random`` resolver would also pick
    unowned DLC actors, so this class deliberately keeps ``random`` as the
    sentinel ``0``.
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
    """The complete YAML option surface for the world."""

    accessibility: BBeeAccessibility
    dlc_owned: DlcOwned
    include_collab_characters: IncludeCollabCharacters
    difficulty_model: DifficultyModel
    starting_character: StartingCharacter
    trap_percentage: TrapPercentage
