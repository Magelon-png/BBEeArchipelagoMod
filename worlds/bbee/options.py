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

from .data import ACTOR_NAMES, DLC_TAGS


class BBeeAccessibility(Accessibility):
    """How many checks the generator guarantees to be reachable.

    ``full`` (default) guarantees every check in the seed. ``minimal`` guarantees
    only the victory goal, so optional checks may be out of reach.
    """

    default = Accessibility.option_full


class DlcOwned(OptionSet):
    """The PC DLC character packs you own.

    Valid values: Rachel, Hazama, Bullet, Naoto.

    List only the packs you actually own. An unlisted pack is left out of the
    seed entirely: no character, no zones, no bosses and no clear check for it.
    An empty list means no DLC. The mod checks the real installation when it
    connects.

    This option also limits which characters **Starting Character** and
    **Goal Character** can name, and the maximum **Goal Character Count**.
    It does not disable those options.
    """

    display_name = "DLC Owned"
    valid_keys = frozenset(DLC_TAGS)


class IncludeCollabCharacters(DefaultOnToggle):
    """Include the collab characters ICEY and The Prisoner.

    Both play the same Mind Training sessions as the other characters. Turning
    this off removes both characters and their checks from the seed.

    This option also limits which characters **Starting Character** and
    **Goal Character** can name, and the maximum **Goal Character Count**.
    It does not disable those options.
    """

    display_name = "Include Collab Characters"


class VictoryCondition(Choice):
    """How the seed is won.

    ``distinct_characters`` (default): clear with a number of different characters.
    ``goal_character_count`` sets how many.

    ``specific_character``: one clear with the character named in
    ``goal_specific_character``, or a random entitled character when that option is
    ``random``.

    ``total_clears``: a number of clears with no character requirement, so repeating
    the same character counts. ``goal_clear_count`` sets how many.

    Every clear still sends its own check and rewards. The difficulty and Entropy
    filters only decide whether a clear counts towards the victory goal.

    Only the extra option for the selected condition is used; the other goal
    options are ignored.
    """

    display_name = "Victory Condition"
    option_distinct_characters = 0
    option_specific_character = 1
    option_total_clears = 2
    default = option_distinct_characters


class GoalCharacterCount(Range):
    """How many different characters must clear for ``distinct_characters``.

    Used only with **Victory Condition** set to ``distinct_characters``; ignored
    for ``specific_character`` and ``total_clears``.

    The default is 3. The maximum is the number of characters the seed includes,
    so an excluded character cannot be required.
    """

    display_name = "Goal Character Count"
    range_start = 1
    range_end = 17
    default = 3


class GoalClearCount(Range):
    """How many clears the goal needs for ``total_clears``.

    Used only with **Victory Condition** set to ``total_clears``; ignored for
    ``distinct_characters`` and ``specific_character``.

    Repeating the same character counts, so the value may be higher than the number
    of characters in the seed. The default is 3.
    """

    display_name = "Goal Clear Count"
    range_start = 1
    range_end = 99
    default = 3


class GoalMinimumDifficulty(Choice):
    """The lowest run difficulty that counts towards the victory goal.

    Used with every **Victory Condition**; changing the goal does not disable
    this option.

    ``any`` (default) accepts every clear. ``normal``, ``advanced`` and ``extreme``
    accept only a clear at that difficulty or harder. A clear below the required
    difficulty still sends its own check and rewards; it only does not count towards
    the goal.

    Advanced is the second difficulty and Extreme the third; a clear on Extreme also
    satisfies ``advanced``.
    """

    display_name = "Goal Minimum Difficulty"
    option_any = 0
    option_normal = 1
    option_advanced = 2
    option_extreme = 3
    default = option_any


class GoalMinimumHeat(Range):
    """The lowest run Entropy that counts towards the victory goal.

    Used with every **Victory Condition**; changing the goal does not disable
    this option.

    This is the Entropy total shown in the Entropy menu, from 0 to 100, not the
    training level. ``0`` (default) accepts every clear. A clear below the value
    still sends its own check and rewards; it only does not count towards the goal.
    """

    display_name = "Goal Minimum Entropy"
    range_start = 0
    range_end = 100
    default = 0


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

    Used only with **Difficulty Model** set to ``progressive_entropy``. With
    ``normal`` this option stops generation with an error; it is not ignored.

    Off (default): Normal, Advanced and Extreme are available from the start, as in
    the normal difficulty model.

    On: the player starts with Extreme only. Advanced Mode and Normal Mode are
    progression items in the pool, and the AP clear can be earned on the easiest
    unlocked mode.
    """

    display_name = "Progressive Difficulty Unlocks"
    default = 0


class StartingMinimumEntropy(Range):
    """The shared Entropy floor before any Progressive Entropy Reduction copy.

    Used only with **Difficulty Model** set to ``progressive_entropy``. Ignored
    when **Difficulty Model** is ``normal``: the seed publishes the effective 100/10
    values but places no regulator copies (#170).

    ``100`` (default) starts the floor at the live Entropy cap. Each Progressive
    entropy reduction copy lowers it by ``progressive_entropy_step`` until it reaches
    0. ``0`` places no copies at all.
    """

    display_name = "Starting Minimum Entropy"
    range_start = 0
    range_end = 100
    default = 100


class ProgressiveEntropyStep(Choice):
    """How much one Progressive Entropy Reduction copy lowers the floor.

    Used only with **Difficulty Model** set to ``progressive_entropy``. Ignored
    when **Difficulty Model** is ``normal``, which places no copies. ``10`` (default)
    lowers the floor by 10 per copy; ``5`` lowers it by 5, so the world places twice as
    many copies for the same starting minimum.
    """

    display_name = "Progressive Entropy Step"
    option_10 = 10
    option_5 = 5
    default = option_10


class ActorChoice(Choice):
    """Base for a choice over the 17 player characters, plus a ``random`` sentinel.

    ``generate_early`` resolves the sentinel from the entitled actor set, so a
    random draw can never pick an unowned DLC pack or a disabled collab
    character.
    """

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
    def from_text(cls, text: str) -> "ActorChoice":
        if text.strip().lower() in {"random", "0"}:
            return cls(0)
        return super().from_text(text)


# Lowercase option key -> actor id.  ``starting_character``, ``goal_specific_character``
# and ``character_list`` all use this one naming scheme.
CHARACTER_OPTION_VALUES: dict[str, int] = dict(ActorChoice.options)


class CharacterSelection(Choice):
    """How the seed chooses the characters it includes.

    ``all`` (default): every character your options entitle you to is included.
    This keeps the previous behaviour.

    ``random``: ``character_count`` eligible characters are drawn with the seed's
    random generator. The same seed always produces the same set.

    ``manual``: ``character_list`` names the included characters. The list is
    authoritative and ``character_count`` is ignored.

    A character you do not own can never be included, whichever mode you pick.
    """

    display_name = "Character Selection"
    option_all = 0
    option_manual = 2
    default = option_all

    @classmethod
    def from_text(cls, text: str) -> "CharacterSelection":
        if text.strip().lower() == "random":
            return cls(1)
        return super().from_text(text)

    @classmethod
    def from_any(cls, data) -> "CharacterSelection":
        if isinstance(data, str) and data.strip().lower() == "random":
            return cls(1)
        return super().from_any(data)


# ``Choice`` reserves the text ``random`` for its own sentinel and refuses a
# manually assigned ``option_random``.  Add it after class creation so the mode is
# still spelled ``random`` in YAML and ``current_key`` returns it.
CharacterSelection.options["random"] = 1
CharacterSelection.name_lookup[1] = "random"


class CharacterCount(Range):
    """How many characters a ``random`` selection includes.

    This counts the starting character too. ``all`` uses every eligible
    character and ``manual`` uses the list length, so the option is only read by
    ``random``. The default is 17, so a random draw with every pack owned is the
    same set as ``all``.
    """

    display_name = "Character Count"
    range_start = 1
    range_end = 17
    default = 17


class CharacterList(OptionSet):
    """The characters included by a ``manual`` selection.

    Use the same lowercase names as ``starting_character``: ``ragna``, ``noel``,
    ``icey`` and so on. Every listed character must be eligible from
    ``dlc_owned`` and ``include_collab_characters``. An empty list, an unknown
    name or a duplicate stops generation in ``manual`` mode.
    """

    display_name = "Character List"
    valid_keys = frozenset(CHARACTER_OPTION_VALUES)

    def __init__(self, value=(), random_str: str | None = None):
        entries = [value] if isinstance(value, str) else list(value)
        normalized: list[str] = []
        for entry in entries:
            text = str(entry).strip()
            key = text.lower()
            if key not in CHARACTER_OPTION_VALUES:
                matches = [
                    candidate
                    for candidate, actor in CHARACTER_OPTION_VALUES.items()
                    if ACTOR_NAMES[actor].casefold() == text.casefold()
                ]
                if len(matches) == 1:
                    key = matches[0]
            normalized.append(key)
        self.duplicate_keys = len(normalized) != len(set(normalized))
        super().__init__(normalized, random_str)


class StartingCharacter(ActorChoice):
    """The character your slot starts with.

    ``random`` draws one from the characters the seed includes, so it follows
    ``character_selection`` and ``character_list``. A DLC character is only
    eligible when its pack is listed in ``dlc_owned``, and ICEY or The Prisoner
    only when ``include_collab_characters`` is on.

    Naming an ineligible or excluded character stops generation with an error
    instead of substituting another character.
    """

    display_name = "Starting Character"


class GoalSpecificCharacter(ActorChoice):
    """The character to clear when the victory condition is ``specific_character``.

    Used only with **Victory Condition** set to ``specific_character``; ignored
    for ``distinct_characters`` and ``total_clears``.

    ``random`` draws one from the characters the seed includes, and the resolved
    character is shown in game, so you always know which clear you need.

    Naming an ineligible or excluded character stops generation with an error
    instead of substituting another character.
    """

    display_name = "Goal Character"


# Archipelago's ``Choice`` metaclass refuses a manually assigned ``option_random``
# attribute.  Add the sentinel after class creation so the generated template
# still shows ``random`` and ``current_key``/``from_any`` behave like a normal
# choice.  ``generate_early`` resolves the sentinel from the entitled actor set.
StartingCharacter.options["random"] = 0
StartingCharacter.name_lookup[0] = "random"
GoalSpecificCharacter.options["random"] = 0
GoalSpecificCharacter.name_lookup[0] = "random"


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
    character_selection: CharacterSelection
    character_count: CharacterCount
    character_list: CharacterList
    difficulty_model: DifficultyModel
    difficulty_unlocks: DifficultyUnlocks
    starting_minimum_entropy: StartingMinimumEntropy
    progressive_entropy_step: ProgressiveEntropyStep
    starting_character: StartingCharacter
    potential_handling: PotentialHandling
    victory_condition: VictoryCondition
    goal_character_count: GoalCharacterCount
    goal_specific_character: GoalSpecificCharacter
    goal_clear_count: GoalClearCount
    goal_minimum_difficulty: GoalMinimumDifficulty
    goal_minimum_heat: GoalMinimumHeat
    trap_percentage: TrapPercentage
