using System;

namespace BbEeArchipelagoMod.Client;

/// <summary>
/// The identity of one successful login (issue #72, discovery 22 §2.3). It is the
/// value written to <c>ap-session.json</c> and checked before any item/check is
/// accepted: a different seed, slot name, team, slot or game is a different session,
/// not a reconnect.
/// </summary>
public sealed class ApSessionIdentity
{
    public ApSessionIdentity(
        string seed,
        string slotName,
        int team,
        int slot,
        string game,
        string worldVersion,
        string gameVersion)
    {
        Seed = seed ?? string.Empty;
        SlotName = slotName ?? string.Empty;
        Team = team;
        Slot = slot;
        Game = game ?? string.Empty;
        WorldVersion = worldVersion ?? string.Empty;
        GameVersion = gameVersion ?? string.Empty;
    }

    public string Seed { get; }
    public string SlotName { get; }
    public int Team { get; }
    public int Slot { get; }
    public string Game { get; }
    public string WorldVersion { get; }
    public string GameVersion { get; }

    public string Describe()
        => $"seed={(string.IsNullOrEmpty(Seed) ? "<unset>" : Seed)} " +
           $"slotName={(string.IsNullOrEmpty(SlotName) ? "<unset>" : SlotName)} " +
           $"team={Team} slot={Slot} game={Game} " +
           $"world={(string.IsNullOrEmpty(WorldVersion) ? "<unset>" : WorldVersion)} " +
           $"gameVersion={(string.IsNullOrEmpty(GameVersion) ? "<unset>" : GameVersion)}";

    /// <summary>Human-readable mismatch, or empty when the recorded identity agrees.</summary>
    public static string DescribeMismatch(
        string recordedGame,
        string recordedSlotName,
        int? recordedTeam,
        int? recordedSlot,
        ApSessionIdentity actual)
    {
        if (!string.IsNullOrEmpty(recordedGame)
            && !string.Equals(recordedGame, actual.Game, StringComparison.Ordinal))
        {
            return $"the namespace was recorded for game '{recordedGame}', but the server " +
                   $"slot uses '{actual.Game}'";
        }

        if (!string.IsNullOrEmpty(recordedSlotName)
            && !string.Equals(recordedSlotName, actual.SlotName, StringComparison.Ordinal))
        {
            return $"the namespace was recorded for slot '{recordedSlotName}', but Client/SlotName " +
                   $"is '{actual.SlotName}'";
        }

        if (recordedTeam.HasValue && recordedTeam.Value != actual.Team)
        {
            return $"the namespace was recorded for team {recordedTeam.Value}, but the server " +
                   $"reports team {actual.Team}";
        }

        if (recordedSlot.HasValue && recordedSlot.Value != actual.Slot)
        {
            return $"the namespace was recorded for slot {recordedSlot.Value}, but the server " +
                   $"reports slot {actual.Slot}";
        }

        return string.Empty;
    }
}
