using BbEeArchipelagoMod.Clear;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace BbEeArchipelagoMod.Tests;

/// <summary>
/// #169: the shared <see cref="DungeonMode"/> table is the only place the game's
/// <c>EBreedDungeonMode</c> numbers live, and it must keep mapping to the same
/// <see cref="ApGoalDifficulty"/> ranks as before. The game ids are not contiguous, so
/// these exact values are pinned.
/// </summary>
[TestClass]
public sealed class DungeonModeTests
{
    [TestMethod]
    public void GameModeIdsArePinnedToTheGameEnum()
    {
        Assert.AreEqual(0, DungeonMode.None);
        Assert.AreEqual(1, DungeonMode.Normal);
        Assert.AreEqual(2, DungeonMode.Advanced); // internal Master
        Assert.AreEqual(3, DungeonMode.Easy);
        Assert.AreEqual(4, DungeonMode.Extreme); // internal Expert
    }

    [DataTestMethod]
    [DataRow(DungeonMode.None, 0)]
    [DataRow(DungeonMode.Normal, 1)]
    [DataRow(DungeonMode.Advanced, 2)]
    [DataRow(DungeonMode.Easy, 0)]
    [DataRow(DungeonMode.Extreme, 3)]
    [DataRow(99, 0)]
    [DataRow(-1, 0)]
    public void DifficultyRankMappingIsPinned(int dungeonMode, int expectedRank)
        => Assert.AreEqual(expectedRank, ApClearPolicy.DifficultyRank(dungeonMode));

    [TestMethod]
    public void GameModeValueIsNotTheGoalRank()
    {
        // Extreme is game mode 4 but goal rank 3, while Easy is game mode 3 and rank 0.
        Assert.AreEqual(4, DungeonMode.Extreme);
        Assert.AreEqual(
            (int)ApGoalDifficulty.Extreme,
            ApClearPolicy.DifficultyRank(DungeonMode.Extreme));
        Assert.AreEqual(3, DungeonMode.Easy);
        Assert.AreEqual(
            (int)ApGoalDifficulty.Any,
            ApClearPolicy.DifficultyRank(DungeonMode.Easy));
    }
}
