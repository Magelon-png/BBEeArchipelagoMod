namespace BbEeArchipelagoMod;

/// <summary>
/// The game's <c>EBreedDungeonMode</c> ids, named with the user-facing English names
/// (<see href="../LEXICON.md">LEXICON.md</see>). The game table still calls
/// <see cref="Advanced"/> <c>Master</c> and <see cref="Extreme"/> <c>Expert</c>.
///
/// These are <b>game mode ids</b>, not <see cref="Clear.ApGoalDifficulty"/> ranks. The
/// ids are not contiguous (<see cref="Easy"/> = 3, <see cref="Extreme"/> = 4) while the
/// goal rank is ordered: <c>Any = 0 &lt; Normal = 1 &lt; Advanced = 2 &lt; Extreme = 3</c>.
/// A raw <c>4</c> means game mode Extreme and goal rank Extreme (<c>3</c>); it never
/// means "rank 4".
///
/// This is the single place the numbers live (#169). The wire and save contracts keep
/// their <c>modeId</c> property names; only internal constants and parameters use these
/// names.
/// </summary>
public static class DungeonMode
{
    /// <summary>No mode / a mode that could not be read (<c>EBreedDungeonMode.None</c>).</summary>
    public const int None = 0;

    /// <summary>Normal (<c>EBreedDungeonMode.Normal</c>).</summary>
    public const int Normal = 1;

    /// <summary>Advanced, internal <c>Master</c> (<c>EBreedDungeonMode.Master</c>).</summary>
    public const int Advanced = 2;

    /// <summary>Easy: present in the game enum but not an AP goal tier.</summary>
    public const int Easy = 3;

    /// <summary>Extreme, internal <c>Expert</c> (<c>EBreedDungeonMode.Expert</c>).</summary>
    public const int Extreme = 4;
}
