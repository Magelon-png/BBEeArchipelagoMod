using System;
using System.Collections.Generic;
using System.Linq;
using BbEeArchipelagoMod.Bosses;
using BbEeArchipelagoMod.Clear;
using BbEeArchipelagoMod.Client;
using BbEeArchipelagoMod.Items;
using BbEeArchipelagoMod.Mind;
using BbEeArchipelagoMod.Tactics;

namespace BbEeArchipelagoMod.Adoption;

/// <summary>What one adoption rebuild found and applied.</summary>
public sealed record ApAdoptionSummary(
    int Locations,
    int Effects,
    int Characters,
    int MindLevels,
    int Crystals,
    int QuestGrantedCrystals,
    int Tactics,
    int Bosses,
    int ClearCorroborations,
    int UnknownItems)
{
    public string Describe()
        => $"locations={Locations} effects={Effects} characters={Characters} " +
           $"mind={MindLevels} crystals={Crystals} questGranted={QuestGrantedCrystals} " +
           $"tactics={Tactics} bosses={Bosses} " +
           $"clearCorroborations={ClearCorroborations} unknown={UnknownItems}";
}

/// <summary>
/// The location set adoption detected in the save. Only families that the save can prove
/// are included: the raw mind prefix (#77/#116), owned pool crystals that have a location
/// (the three NPC quest-granted ones do not, #115), the crossed tactics thresholds, and the
/// three shared bosses. Zone checks and clears are never adopted (live-edge only;
/// #81/#82/#83).
/// </summary>
public sealed record ApAdoptionPlan(
    ApAdoptionSummary Summary,
    IReadOnlyList<int> OwnedActors,
    IReadOnlyList<int> CrystalIds,
    IReadOnlyList<int> TacticsThresholds,
    IReadOnlyList<int> SharedBossIds,
    IReadOnlyList<int> CorroboratedClearActors,
    IReadOnlyList<int> IgnoredCrystals,
    IReadOnlyList<string> LocationKeys)
{
    public string Describe()
        => $"{Summary.Describe()} keys={LocationKeys.Count} " +
           $"actors=[{string.Join(",", OwnedActors)}] " +
           $"crystals=[{string.Join(",", CrystalIds)}] " +
           $"tactics=[{string.Join(",", TacticsThresholds)}] " +
           $"bosses=[{string.Join(",", SharedBossIds)}] " +
           $"clears=[{string.Join(",", CorroboratedClearActors)}] " +
           $"ignoredCrystals=[{string.Join(",", IgnoredCrystals)}]";
}

/// <summary>The adopted ledger plus the final summary (counts include the stream scan).</summary>
public sealed record ApAdoptionBuildResult(ApItemLedger Ledger, ApAdoptionSummary Summary);

/// <summary>
/// Pure existing-save adoption rules (#90). The caller supplies the read-only save
/// snapshot, the server item stream and the slot data; this class never touches the game.
///
/// <para>
/// Adoption is a hand-off, not a replay: the desired-state sets are rebuilt from the AP
/// item stream that was already received, the owned characters are recorded as data (no
/// grant, no revoke), and the one-shot trap/filler receipts are skipped. The cursor moves
/// to the stream end in the same commit so no effect can be replayed later.
/// </para>
/// </summary>
public static class ApAdoptionPolicy
{
    /// <summary>Builds the location/set plan from the save facts. No mutation.</summary>
    public static ApAdoptionPlan Plan(ApAdoptionSnapshot snapshot)
    {
        if (snapshot == null)
            throw new ArgumentNullException(nameof(snapshot));

        var ownedActors = Distinct(snapshot.OwnedActors);
        var mindLevels = ApMindPolicy.RawLevelMilestones(snapshot.RawMindLevel);
        var ownedCrystals = Distinct(snapshot.OwnedCrystals);
        var crystalIds = ownedCrystals
            .Where(ApMindCatalog.HasLocation)
            .OrderBy(id => id)
            .ToArray();
        var questGrantedCrystals = ownedCrystals
            .Where(ApMindCatalog.IsQuestGrantedCrystal)
            .ToArray();
        var ignoredCrystals = ownedCrystals
            .Where(id => !ApMindCatalog.IsKnownCrystal(id))
            .ToArray();
        var tactics = ApTacticsPolicy.ThresholdsCrossed(
            Math.Max(0, snapshot.CollectedTactics));
        var sharedBosses = ApBossCatalog.SharedBossIds
            .Where(shared => snapshot.BossIds.Contains(shared))
            .ToArray();
        var clears = Distinct(
                snapshot.Clears
                    .Where(clear => clear.FinishTimes > 0 && ApClearCatalog.IsKnownActor(clear.ActorId))
                    .Select(clear => clear.ActorId))
            .OrderBy(actor => actor)
            .ToArray();

        var keys = new List<string>(mindLevels.Count + crystalIds.Length + tactics.Count + sharedBosses.Length);
        foreach (var level in mindLevels)
            keys.Add(ApMindPolicy.LevelKey(level));
        foreach (var crystalId in crystalIds)
            keys.Add(ApMindPolicy.CrystalKey(crystalId));
        foreach (var threshold in tactics)
            keys.Add(ApTacticsCatalog.LocationKey(threshold));
        foreach (var bossId in sharedBosses)
            keys.Add(ApBossCatalog.SharedLocationKey(bossId));

        var distinctKeys = Distinct(keys);
        var summary = new ApAdoptionSummary(
            Locations: distinctKeys.Count,
            Effects: 0,
            Characters: ownedActors.Count,
            MindLevels: mindLevels.Count,
            Crystals: crystalIds.Length,
            QuestGrantedCrystals: questGrantedCrystals.Length,
            Tactics: tactics.Count,
            Bosses: sharedBosses.Length,
            ClearCorroborations: clears.Length,
            UnknownItems: 0);

        return new ApAdoptionPlan(
            summary,
            ownedActors,
            crystalIds,
            tactics,
            sharedBosses,
            clears,
            ignoredCrystals,
            distinctKeys);
    }

    /// <summary>
    /// Rebuilds the save ledger from the AP stream prefix and the save plan. The caller
    /// must have validated the session identity and read the full replay (or proven the
    /// stream empty). One-shot effects are counted, never queued; unknown items are
    /// recorded in <see cref="ApItemLedger.UnmappedItems"/> for a later repair.
    /// <paramref name="adoptCount"/> freezes the prefix that existed when the save was
    /// read; a live item received during the flow stays in the normal tail and is applied
    /// normally afterwards.
    /// </summary>
    public static ApAdoptionBuildResult BuildLedger(
        ApItemLedgerIdentity identity,
        ApItemStream stream,
        ApSlotData slotData,
        ApAdoptionPlan plan,
        int adoptCount = -1)
    {
        if (stream == null)
            throw new ArgumentNullException(nameof(stream));
        if (slotData == null)
            throw new ArgumentNullException(nameof(slotData));
        if (plan == null)
            throw new ArgumentNullException(nameof(plan));

        var ledger = ApItemLedger.Create(
            identity.Seed,
            identity.Team,
            identity.Slot,
            identity.SlotName,
            identity.StartingCharacter);

        foreach (var actorId in plan.OwnedActors)
        {
            if (actorId > 0 && !ledger.Characters.Contains(actorId))
                ledger.Characters.Add(actorId);
        }

        var effects = 0;
        var unknown = 0;
        var count = adoptCount < 0 ? stream.Count : Math.Clamp(adoptCount, 0, stream.Count);
        for (var index = 0; index < count; index++)
        {
            var item = stream.Items[index];
            if (!slotData.TryGetItemKey(item.ItemId, out var keyText)
                || !ApItemKey.TryParse(keyText, out var key))
            {
                var recorded = ledger.RecordUnmapped(item.ItemId, null, index);
                if (recorded)
                    unknown += 1;
                continue;
            }

            if (key.Family == ApItemFamily.Filler
                && ApItemKey.IsPermanentFillerKind(key.FillerKind))
            {
                // EP/Repair Kit are permanent received counts (#165): adoption rebuilds
                // them from the prefix like the other desired-state families.
                ledger.ApplyDesiredState(key, index);
                continue;
            }

            if (IsOneShotEffect(key.Family))
            {
                // Traps and the AP/Fragmented Mind fillers are historical effects;
                // adoption must not re-apply them and must not queue them for a later
                // boundary either.
                effects += 1;
                continue;
            }

            ledger.ApplyDesiredState(key, index);
        }

        ledger.SetCursor(count, stream.PrefixHashText(count));
        ledger.FillerReceivedMigrated = true;
        ledger.Adopted = true;
        ledger.Touch();

        var summary = plan.Summary with { Effects = effects, UnknownItems = unknown };
        return new ApAdoptionBuildResult(ledger, summary);
    }

    /// <summary>One-shot item families that adoption skips instead of queuing.</summary>
    public static bool IsOneShotEffect(ApItemFamily family)
        => family is ApItemFamily.Trap or ApItemFamily.Filler;

    private static IReadOnlyList<int> Distinct(IEnumerable<int> values)
        => values.Where(value => value > 0).Distinct().OrderBy(value => value).ToArray();

    private static IReadOnlyList<string> Distinct(IEnumerable<string> values)
        => values.Where(value => !string.IsNullOrEmpty(value))
            .Distinct(StringComparer.Ordinal)
            .ToArray();
}
