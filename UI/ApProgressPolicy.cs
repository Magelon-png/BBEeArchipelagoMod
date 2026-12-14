using System;
using System.Collections.Generic;
using System.Linq;
using BbEeArchipelagoMod.Bosses;
using BbEeArchipelagoMod.Clear;
using BbEeArchipelagoMod.Mind;
using BbEeArchipelagoMod.Potential;
using BbEeArchipelagoMod.Tactics;

namespace BbEeArchipelagoMod.UI;

/// <summary>State of one location row in the progress screen (#131).</summary>
public enum ApProgressStatus
{
    /// <summary>Not checked and not queued.</summary>
    Missing,

    /// <summary>Queued by a watcher; the server has not confirmed it yet.</summary>
    Pending,

    /// <summary>Present in the authoritative server checked set for this connection.</summary>
    Checked
}

/// <summary>Which family a <see cref="ApProgressSection"/> lists.</summary>
public enum ApProgressKind
{
    Zones,
    ZoneBosses,
    Clear,
    MindLevels,
    MindCrystals,
    Tactics,
    SharedBosses
}

/// <summary>The F2 tabs (#178/#186). The order is the click/keyboard cycle order.</summary>
public enum ApProgressTab
{
    Characters,
    Shared,
    Bosses,
    Progression
}

/// <summary>Pure tab order/name helpers shared by the screen and the tests (#178).</summary>
public static class ApProgressTabs
{
    private static readonly ApProgressTab[] TabOrder =
    {
        ApProgressTab.Characters,
        ApProgressTab.Shared,
        ApProgressTab.Bosses,
        ApProgressTab.Progression
    };

    public static IReadOnlyList<ApProgressTab> Order => TabOrder;
    public static int Count => TabOrder.Length;

    public static string NameKey(ApProgressTab tab)
        => tab switch
        {
            ApProgressTab.Characters => ApProgressUiKeys.TabCharacters,
            ApProgressTab.Shared => ApProgressUiKeys.TabShared,
            ApProgressTab.Bosses => ApProgressUiKeys.TabBosses,
            _ => ApProgressUiKeys.TabProgression
        };

    public static ApProgressTab Next(ApProgressTab tab)
        => TabOrder[(IndexOf(tab) + 1) % Count];

    public static ApProgressTab Previous(ApProgressTab tab)
        => TabOrder[(IndexOf(tab) - 1 + Count) % Count];

    private static int IndexOf(ApProgressTab tab)
    {
        var index = Array.IndexOf(TabOrder, tab);
        return index < 0 ? 0 : index;
    }
}

/// <summary>The player-facing keys owned by the #177/#178 rows (#88 table).</summary>
public static class ApProgressUiKeys
{
    public const string TabCharacters = "progress.tab.characters";
    public const string TabShared = "progress.tab.shared";
    public const string TabBosses = "progress.tab.bosses";
    public const string TabProgression = "progress.tab.progression";

    public const string Mind = "progress.progression.mind";
    public const string MindZero = "progress.progression.mind.zero";
    public const string MindWaiting = "progress.progression.mind.waiting";
    public const string ZoneAccess = "progress.progression.zone_access";
    public const string ZoneAccessNone = "progress.progression.zone_access.none";
    public const string HeatRegulator = "progress.progression.heat_regulator";
    public const string Difficulties = "progress.progression.difficulties";
    public const string Items = "progress.progression.items";
    public const string RebornLife = "progress.progression.reborn_life";
    public const string TacticRarity = "progress.progression.tactic_rarity";
    public const string Filler = "progress.progression.filler";

    public const string BossRoute = "progress.boss.heading";
    public const string BossNote = "progress.boss.note";
    public const string BossWaiting = "progress.boss.waiting";
    public const string BossRow = "progress.boss.row";
    public const string BossUnknown = "progress.boss.unknown";

    /// <summary>Every row key the Progression tab can format (offline/empty states included).</summary>
    public static IReadOnlyList<string> ProgressionRows { get; } = new[]
    {
        Mind,
        MindZero,
        MindWaiting,
        ZoneAccess,
        ZoneAccessNone,
        HeatRegulator,
        Difficulties,
        Items,
        RebornLife,
        TacticRarity,
        Filler
    };

    /// <summary>Every key the Bosses tab can format (#186).</summary>
    public static IReadOnlyList<string> BossRows { get; } = new[]
    {
        BossRoute,
        BossNote,
        BossWaiting,
        BossRow,
        BossUnknown
    };
}

/// <summary>One location row (seed-derived key, display name, status).</summary>
public sealed class ApProgressEntry
{
    public ApProgressEntry(string key, string name, long locationId, ApProgressStatus status)
    {
        Key = key ?? string.Empty;
        Name = name ?? string.Empty;
        LocationId = locationId;
        Status = status;
    }

    public string Key { get; }
    public string Name { get; }
    public long LocationId { get; }
    public ApProgressStatus Status { get; }
}

/// <summary>One potential line: AP ownership (received) vs the save's ever-obtained history.</summary>
public sealed class ApPotentialProgress
{
    public ApPotentialProgress(int actorId, int orderId, string name, bool received, bool inHistory)
    {
        ActorId = actorId;
        OrderId = orderId;
        Name = name ?? string.Empty;
        Received = received;
        InHistory = inHistory;
    }

    public int ActorId { get; }
    public int OrderId { get; }
    public string Name { get; }
    public bool Received { get; }
    public bool InHistory { get; }

    /// <summary>
    /// The save history has the line but the slot never received the item. This is the
    /// only dangerous direction: the history is *not* AP ownership (discovery 23 §10).
    /// Received-but-not-yet-taken is the normal state and is never a mismatch.
    /// </summary>
    public bool Mismatch => InHistory && !Received;
}

/// <summary>Per-character progress derived from <c>slot_data</c> + the live checked set.</summary>
public sealed class ApActorProgress
{
    public ApActorProgress(
        int actorId,
        string name,
        bool inSeed,
        IReadOnlyList<ApProgressEntry> zones,
        IReadOnlyList<ApProgressEntry> zoneBosses,
        ApProgressEntry? clear,
        IReadOnlyList<ApPotentialProgress> potentials)
    {
        ActorId = actorId;
        Name = name ?? string.Empty;
        InSeed = inSeed;
        Zones = zones ?? Array.Empty<ApProgressEntry>();
        ZoneBosses = zoneBosses ?? Array.Empty<ApProgressEntry>();
        Clear = clear;
        Potentials = potentials ?? Array.Empty<ApPotentialProgress>();

        var rows = new List<ApProgressEntry>(Zones.Count + ZoneBosses.Count + (Clear == null ? 0 : 1));
        rows.AddRange(Zones);
        rows.AddRange(ZoneBosses);
        if (Clear != null)
            rows.Add(Clear);

        Locations = rows;
        LocationChecked = rows.Count(row => row.Status == ApProgressStatus.Checked);
        LocationPending = rows.Count(row => row.Status == ApProgressStatus.Pending);
        PotentialReceived = Potentials.Count(line => line.Received);
        PotentialMismatch = Potentials.Count(line => line.Mismatch);
    }

    public int ActorId { get; }
    public string Name { get; }

    /// <summary>False when the actor has no zone location in this seed (DLC/option removed).</summary>
    public bool InSeed { get; }

    public IReadOnlyList<ApProgressEntry> Zones { get; }
    public IReadOnlyList<ApProgressEntry> ZoneBosses { get; }
    public ApProgressEntry? Clear { get; }
    public IReadOnlyList<ApPotentialProgress> Potentials { get; }

    public IReadOnlyList<ApProgressEntry> Locations { get; }
    public int LocationChecked { get; }
    public int LocationPending { get; }
    public int LocationTotal => Locations.Count;

    public int PotentialTotal => Potentials.Count;
    public int PotentialReceived { get; }
    public int PotentialMismatch { get; }
}

/// <summary>A shared location family with its derived counts.</summary>
public sealed class ApProgressSection
{
    public ApProgressSection(ApProgressKind kind, IReadOnlyList<ApProgressEntry> entries)
    {
        Kind = kind;
        Entries = entries ?? Array.Empty<ApProgressEntry>();
    }

    public ApProgressKind Kind { get; }
    public IReadOnlyList<ApProgressEntry> Entries { get; }
    public int Checked => Entries.Count(row => row.Status == ApProgressStatus.Checked);
    public int Pending => Entries.Count(row => row.Status == ApProgressStatus.Pending);
    public int Total => Entries.Count;
}

/// <summary>
/// The shared Progressive Zone Access status (#140). It is an item family, not a
/// location family: the copy count derives the unlocked zones and the clear requirement.
/// </summary>
public sealed class ApZoneAccessProgress
{
    public ApZoneAccessProgress(int copies, int maxCopies, int required)
    {
        MaxCopies = Math.Max(1, maxCopies);
        Copies = Math.Clamp(copies, 0, MaxCopies);
        Required = Math.Clamp(required, 0, MaxCopies);

        var zones = new int[Copies];
        for (var index = 0; index < Copies; index++)
            zones[index] = index + 2;
        UnlockedZones = zones;
    }

    public int Copies { get; }
    public int MaxCopies { get; }
    public int Required { get; }
    public IReadOnlyList<int> UnlockedZones { get; }
    public bool ClearReady => Copies >= Required;
}

/// <summary>
/// The shared Progressive Entropy Reduction ladder (#108): received copies and the
/// minimum Entropy floor they allow (1 copy = 90, … 10 copies = 0). A `normal` seed
/// has no AP Entropy floor (#170), so <see cref="Applies"/> is false and the screen
/// omits the line.
/// </summary>
public sealed class ApHeatRegulatorProgress
{
    public ApHeatRegulatorProgress(
        int copies,
        int maxCopies,
        int startingMinimumEntropy,
        int step,
        bool applies)
    {
        Applies = applies;
        MaxCopies = Math.Max(0, maxCopies);
        Copies = Math.Clamp(copies, 0, MaxCopies);
        StartingMinimumEntropy = Math.Clamp(startingMinimumEntropy, 0, 100);
        Step = step == 5 ? 5 : 10;
        Floor = applies ? Math.Max(0, StartingMinimumEntropy - Step * Copies) : 0;
    }

    /// <summary>True only for a `progressive_entropy` seed.</summary>
    public bool Applies { get; }

    public int Copies { get; }
    public int MaxCopies { get; }
    public int StartingMinimumEntropy { get; }
    public int Step { get; }
    public int Floor { get; }
}

/// <summary>
/// The effective mind level (#177): the save's raw level, the ledger's Progressive Mind
/// Upgrade copies and the game's applied cap. <see cref="Available"/> is false until the
/// mind watcher has published a snapshot for the current save, so the screen can say
/// "waiting" instead of claiming level 0.
/// </summary>
public sealed class ApMindProgress
{
    public ApMindProgress(int? rawLevel, int copies)
    {
        MaxCopies = ApMindPolicy.MaxCopies;
        Copies = Math.Clamp(copies, 0, MaxCopies);
        Available = rawLevel.HasValue;
        RawLevel = Math.Max(0, rawLevel ?? 0);
        EffectiveCap = ApMindPolicy.EffectiveCap(Copies);
        EffectiveLevel = Available ? ApMindPolicy.EffectiveLevel(RawLevel, Copies) : 0;
    }

    /// <summary>True when the live/cached watcher snapshot supplied the raw level.</summary>
    public bool Available { get; }

    public int RawLevel { get; }
    public int Copies { get; }
    public int MaxCopies { get; }

    /// <summary><c>min(raw, 5 × copies, 50)</c>; 0 while unavailable.</summary>
    public int EffectiveLevel { get; }

    /// <summary>The copy-derived cap before the overall 50-level cap.</summary>
    public int EffectiveCap { get; }

    /// <summary>The overall V1 mind-level cap (50).</summary>
    public int LevelCap => ApMindPolicy.LevelCap;
}

/// <summary>The difficulties available for a new run (#108 mode ladder).</summary>
public sealed class ApDifficultyProgress
{
    public ApDifficultyProgress(bool modeLadder, bool normalUnlocked, bool advancedUnlocked)
    {
        ModeLadder = modeLadder;
        NormalUnlocked = !modeLadder || normalUnlocked;
        AdvancedUnlocked = !modeLadder || advancedUnlocked;
    }

    /// <summary>True when Advanced/Normal are item-gated.</summary>
    public bool ModeLadder { get; }

    public bool NormalUnlocked { get; }
    public bool AdvancedUnlocked { get; }

    /// <summary>Extreme is the starting difficulty in both models.</summary>
    public bool ExtremeUnlocked => true;
}

/// <summary>
/// The shared Escape death status (#162): received copies and the extra reborns granted at
/// every Mind Training session start.
/// </summary>
public sealed class ApRebornLifeProgress
{
    public ApRebornLifeProgress(int copies, int maxCopies)
    {
        MaxCopies = Math.Max(0, maxCopies);
        Copies = Math.Clamp(copies, 0, MaxCopies);
    }

    public int Copies { get; }
    public int MaxCopies { get; }

    /// <summary>Extra reborns every individual Mind Training session starts with.</summary>
    public int Grant => Copies;
}

/// <summary>
/// The shared filler status (#165): permanent EP/Repair Kit received counts and the amount
/// granted at every individual Mind Training session start.
/// </summary>
public sealed class ApFillerProgress
{
    public ApFillerProgress(
        int exchangePoints,
        int repairKits,
        int sessionExchangePoints,
        int sessionRepairKits)
    {
        ExchangePoints = Math.Max(0, exchangePoints);
        RepairKits = Math.Max(0, repairKits);
        SessionExchangePoints = Math.Max(0, sessionExchangePoints);
        SessionRepairKits = Math.Max(0, sessionRepairKits);
    }

    public int ExchangePoints { get; }
    public int RepairKits { get; }
    public int SessionExchangePoints { get; }
    public int SessionRepairKits { get; }
}

/// <summary>The game's four tactic card tiers, from quality 1 (white) to 4 (gold).</summary>
public enum ApTacticRarityTier
{
    White = 1,
    Blue = 2,
    Purple = 3,
    Gold = 4
}

/// <summary>
/// The shared progressive Tactic Rarity status (#163): received copies and the guaranteed
/// rarity floor (<c>min(4, copies + 1)</c>).
/// </summary>
public sealed class ApTacticRarityProgress
{
    public ApTacticRarityProgress(int copies, int maxCopies)
    {
        MaxCopies = Math.Max(0, maxCopies);
        Copies = Math.Clamp(copies, 0, MaxCopies);
    }

    public int Copies { get; }
    public int MaxCopies { get; }

    /// <summary>The guaranteed tactic rarity floor; 1 at 0 copies.</summary>
    public int Floor => ApTacticRarity.Floor(Copies);

    /// <summary>The guaranteed tier named by the F2 row; white at 0 copies.</summary>
    public ApTacticRarityTier FloorTier => (ApTacticRarityTier)Floor;
}

/// <summary>The shared goal row: the selected condition and its progress (#149).</summary>
public sealed class ApGoalProgress
{
    public ApGoalProgress(
        ApGoalCondition condition,
        int cleared,
        int required,
        int specificActorId,
        string specificActorName,
        ApGoalDifficulty minimumDifficulty,
        int minimumHeat,
        bool victorySent)
    {
        Condition = condition;
        Cleared = Math.Max(0, cleared);
        Required = Math.Max(1, required);
        SpecificActorId = specificActorId;
        SpecificActorName = specificActorName ?? string.Empty;
        MinimumDifficulty = minimumDifficulty;
        MinimumHeat = Math.Clamp(minimumHeat, 0, 100);
        VictorySent = victorySent;
    }

    public ApGoalCondition Condition { get; }
    public int Cleared { get; }
    public int Required { get; }
    public int SpecificActorId { get; }
    public string SpecificActorName { get; }
    public ApGoalDifficulty MinimumDifficulty { get; }
    public int MinimumHeat { get; }
    public bool VictorySent { get; }

    public bool Reached => Cleared >= Required;

    /// <summary>
    /// True when the F2 goal line must use the "Any difficulty" filter template. The line
    /// keys on the difficulty, not on the accepts-every-clear goal decision: an
    /// <see cref="ApGoalDifficulty.Any"/> seed with a minimum Entropy still accepts only
    /// hot-enough clears and must never render "Minimum Any".
    /// </summary>
    public bool UsesAnyDifficultyFilter
        => MinimumDifficulty == ApGoalDifficulty.Any;
}

/// <summary>Everything the #131 screen renders. Built purely from <c>slot_data</c> and live state.</summary>
public sealed class ApProgressModel
{
    public ApProgressModel(
        IReadOnlyList<ApActorProgress> actors,
        ApMindProgress mindProgress,
        ApProgressSection mindLevels,
        ApProgressSection mindCrystals,
        ApProgressSection tactics,
        ApProgressSection sharedBosses,
        ApGoalProgress goal,
        ApZoneAccessProgress zoneAccess,
        ApHeatRegulatorProgress heatRegulator,
        ApRebornLifeProgress rebornLife,
        ApTacticRarityProgress tacticRarity,
        ApFillerProgress filler,
        ApDifficultyProgress difficulties,
        bool live,
        DateTimeOffset capturedAt,
        int unknownKeys)
    {
        Actors = actors ?? Array.Empty<ApActorProgress>();
        MindProgress = mindProgress;
        MindLevels = mindLevels;
        MindCrystals = mindCrystals;
        Tactics = tactics;
        SharedBosses = sharedBosses;
        Goal = goal;
        ZoneAccess = zoneAccess;
        HeatRegulator = heatRegulator;
        RebornLife = rebornLife;
        TacticRarity = tacticRarity;
        Filler = filler;
        Difficulties = difficulties;
        Live = live;
        CapturedAt = capturedAt;
        UnknownKeys = unknownKeys;

        SharedSections = new[] { mindLevels, mindCrystals, tactics, sharedBosses };
        ActorChecked = Actors.Sum(actor => actor.LocationChecked);
        ActorPending = Actors.Sum(actor => actor.LocationPending);
        ActorTotal = Actors.Sum(actor => actor.LocationTotal);
        SharedChecked = SharedSections.Sum(section => section.Checked);
        SharedPending = SharedSections.Sum(section => section.Pending);
        SharedTotal = SharedSections.Sum(section => section.Total);
        PotentialReceived = Actors.Sum(actor => actor.PotentialReceived);
        PotentialTotal = Actors.Sum(actor => actor.PotentialTotal);
        PotentialMismatches = Actors.Sum(actor => actor.PotentialMismatch);
        LocationChecked = ActorChecked + SharedChecked;
        LocationPending = ActorPending + SharedPending;
        LocationTotal = ActorTotal + SharedTotal;
    }

    public IReadOnlyList<ApActorProgress> Actors { get; }

    /// <summary>Effective mind level, raw level and Progressive Mind Upgrade copies (#177).</summary>
    public ApMindProgress MindProgress { get; }

    public ApProgressSection MindLevels { get; }
    public ApProgressSection MindCrystals { get; }
    public ApProgressSection Tactics { get; }
    public ApProgressSection SharedBosses { get; }
    public ApGoalProgress Goal { get; }

    /// <summary>Shared Progressive Zone Access copies, unlocked zones and clear requirement (#140).</summary>
    public ApZoneAccessProgress ZoneAccess { get; }

    /// <summary>Shared Progressive Entropy Reduction copies and the minimum Entropy (#108).</summary>
    public ApHeatRegulatorProgress HeatRegulator { get; }

    /// <summary>Shared Escape death copies and the per-session extra revives (#162).</summary>
    public ApRebornLifeProgress RebornLife { get; }

    /// <summary>Shared progressive Tactic Rarity copies and the guaranteed floor (#163).</summary>
    public ApTacticRarityProgress TacticRarity { get; }

    /// <summary>Shared permanent EP/Repair Kit counts and the per-session grant (#165).</summary>
    public ApFillerProgress Filler { get; }

    /// <summary>Currently unlocked difficulties (#108 mode ladder).</summary>
    public ApDifficultyProgress Difficulties { get; }

    /// <summary>True when the model comes from the current connection, false for a cached copy.</summary>
    public bool Live { get; }

    /// <summary>
    /// Returns the same snapshot with the source flag rebased. The cache stores the model
    /// built while live; serving it after a disconnect must not keep claiming "live".
    /// The data (actors, sections, goal, timestamp) is shared, so the copy is cheap.
    /// </summary>
    public ApProgressModel WithLive(bool live)
        => live == Live
            ? this
            : new ApProgressModel(
                Actors,
                MindProgress,
                MindLevels,
                MindCrystals,
                Tactics,
                SharedBosses,
                Goal,
                ZoneAccess,
                HeatRegulator,
                RebornLife,
                TacticRarity,
                Filler,
                Difficulties,
                live,
                CapturedAt,
                UnknownKeys);

    public DateTimeOffset CapturedAt { get; }

    /// <summary>Location keys the policy did not recognise (debug only).</summary>
    public int UnknownKeys { get; }

    public IReadOnlyList<ApProgressSection> SharedSections { get; }

    public bool HasSlotData => LocationTotal > 0;

    public int LocationChecked { get; }
    public int LocationPending { get; }
    public int LocationTotal { get; }

    public int ActorChecked { get; }
    public int ActorPending { get; }
    public int ActorTotal { get; }
    public int SharedChecked { get; }
    public int SharedPending { get; }
    public int SharedTotal { get; }

    public int PotentialReceived { get; }
    public int PotentialTotal { get; }
    public int PotentialMismatches { get; }
}

/// <summary>
/// Inputs of <see cref="ApProgressPolicy.Build"/>. The maps are passed directly (not an
/// <c>ApSlotData</c>) so the model can be built and tested without a parsed contract, and
/// so a synthetic key can prove the unknown-key path.
/// </summary>
public sealed class ApProgressInput
{
    public IReadOnlyDictionary<long, string>? LocationIds { get; init; }
    public IReadOnlyDictionary<string, string>? LocationKeys { get; init; }
    public IReadOnlyDictionary<long, string>? ItemIds { get; init; }
    public IReadOnlyDictionary<string, string>? ItemKeys { get; init; }

    public Func<long, bool>? IsChecked { get; init; }
    public Func<long, bool>? IsPending { get; init; }

    /// <summary>Ledger-owned AP potential lines (received items).</summary>
    public IReadOnlyCollection<ApPotentialLine> ReceivedPotentials { get; init; } = Array.Empty<ApPotentialLine>();

    /// <summary>Save history mapped by actor to order ids; supplied only while the screen is open.</summary>
    public IReadOnlyDictionary<int, IReadOnlyCollection<int>>? HistoryPotentials { get; init; }

    public IReadOnlyCollection<int> ClearedActors { get; init; } = Array.Empty<int>();

    /// <summary>Distinct characters whose clear qualified for the goal (#149).</summary>
    public IReadOnlyCollection<int> QualifiedActors { get; init; } = Array.Empty<int>();

    /// <summary>Monotonic qualified clear count for <c>total_clears</c> (#149).</summary>
    public int QualifiedClears { get; init; }

    public bool VictorySent { get; init; }

    /// <summary>
    /// The seed's included characters (#153): <c>starting_character</c> plus
    /// <c>characters</c>. When set, actors outside it are not built at all (#171), so
    /// they never appear in the list, detail pane or totals. When null (no slot_data
    /// yet), the local-ledger fallback still names an actor from a received line.
    /// </summary>
    public IReadOnlyCollection<int>? IncludedCharacters { get; init; }

    /// <summary>The selected victory condition and its parameters (#149).</summary>
    public ApGoalCondition GoalCondition { get; init; } = ApGoalCondition.DistinctCharacters;
    public int GoalCharacterCount { get; init; } = 3;
    public int GoalSpecificActor { get; init; }
    public int GoalClearCount { get; init; } = 3;
    public ApGoalDifficulty GoalMinimumDifficulty { get; init; } = ApGoalDifficulty.Any;
    public int GoalMinimumHeat { get; init; }

    /// <summary>Ledger-owned Progressive Zone Access copies (#140).</summary>
    public int ZoneAccessCopies { get; init; }
    public int ZoneAccessMaxCopies { get; init; } = 5;
    public int ZoneAccessRequiredCopies { get; init; } = 4;

    /// <summary>
    /// The save's raw mind level from <c>ApMindWatcher.LastSnapshot</c>; null until the
    /// watcher has published a snapshot for the current save (#177).
    /// </summary>
    public int? MindRawLevel { get; init; }

    /// <summary>Ledger-owned Progressive Mind Upgrade copies (#177).</summary>
    public int MindCopies { get; init; }

    /// <summary>Ledger-owned Progressive Entropy Reduction copies and the Entropy cap (#108).</summary>
    public int HeatRegulatorCopies { get; init; }
    public int HeatRegulatorMaxCopies { get; init; } = 10;
    public int HeatStartingMinimumEntropy { get; init; } = 100;
    public int HeatStep { get; init; } = 10;

    /// <summary>Ledger-owned Escape death copies (#162).</summary>
    public int RebornLifeCopies { get; init; }
    public int RebornLifeMaxCopies { get; init; } = 3;

    /// <summary>Ledger-owned progressive Tactic Rarity copies (#163).</summary>
    public int TacticRarityCopies { get; init; }
    public int TacticRarityMaxCopies { get; init; } = 3;

    /// <summary>Permanent EP/Repair Kit received counts and the per-session grant (#165).</summary>
    public int FillerExchangePoints { get; init; }
    public int FillerRepairKits { get; init; }
    public int FillerSessionExchangePoints { get; init; }
    public int FillerSessionRepairKits { get; init; }

    /// <summary>
    /// True when the seed applies the progressive Entropy floor (#108). A `normal`
    /// seed has no AP minimum Entropy, so the progress line is omitted (#170).
    /// </summary>
    public bool ProgressiveEntropy { get; init; }

    /// <summary>True when the seed item-gates Advanced/Normal (#108 mode ladder).</summary>
    public bool ModeLadder { get; init; }
    public bool AdvancedModeUnlocked { get; init; }
    public bool NormalModeUnlocked { get; init; }

    public bool Live { get; init; }
    public DateTimeOffset CapturedAt { get; init; } = DateTimeOffset.UtcNow;
}

/// <summary>
/// Pure per-character/shared progress model for #131. Every total is derived from the
/// seed's own <c>location_ids</c>/<c>item_ids</c>; catalog counts are never hardcoded
/// (catalog 1.2.0 already removed Mind level 1 and the three quest-granted crystals, and
/// a seed can omit DLC actors). The catalogs are used only to map zone-boss ids to zones.
/// </summary>
public static class ApProgressPolicy
{
    private const string CharacterItemPrefix = "bbee_item_character_";
    private const string PotentialItemPrefix = "bbee_item_potential_";
    private const string ZonePrefix = "bbee_";
    private const string SharedBossPrefix = "bbee_boss_";
    private const string MindLevelPrefix = "bbee_mind_level_";
    private const string MindCrystalPrefix = "bbee_mind_crystal_";
    private const string TacticsPrefix = "bbee_tactics_";

    public static ApProgressModel Build(ApProgressInput? input)
    {
        input ??= new ApProgressInput();

        var checkedFn = input.IsChecked ?? (_ => false);
        var pendingFn = input.IsPending ?? (_ => false);
        var included = input.IncludedCharacters == null
            ? null
            : new HashSet<int>(input.IncludedCharacters);

        // The slot maps are display -> key. `Reverse` builds key -> display for the
        // rows, while the scans below iterate the canonical keys (ItemIds when present).
        var itemByKey = Reverse(input.ItemKeys);
        var locationByKey = Reverse(input.LocationKeys);
        var itemKeys = input.ItemIds != null
            ? input.ItemIds.Values.ToArray()
            : itemByKey.Keys.ToArray();

        var actorZones = new Dictionary<int, List<ApProgressEntry>>();
        var actorBosses = new Dictionary<int, List<ApProgressEntry>>();
        var actorClears = new Dictionary<int, ApProgressEntry>();
        var mindLevels = new List<ApProgressEntry>();
        var mindCrystals = new List<ApProgressEntry>();
        var tactics = new List<ApProgressEntry>();
        var sharedBosses = new List<ApProgressEntry>();
        var unknown = 0;

        if (input.LocationIds != null)
        {
            foreach (var pair in input.LocationIds)
            {
                var key = pair.Value;
                var name = locationByKey.TryGetValue(key, out var label) ? label : key;
                var status = StatusOf(pair.Key, checkedFn, pendingFn);

                if (TryParseShared(key, out var sharedKind))
                {
                    var entry = new ApProgressEntry(key, name, pair.Key, status);
                    switch (sharedKind)
                    {
                        case ApProgressKind.MindLevels:
                            mindLevels.Add(entry);
                            break;
                        case ApProgressKind.MindCrystals:
                            mindCrystals.Add(entry);
                            break;
                        case ApProgressKind.Tactics:
                            tactics.Add(entry);
                            break;
                        default:
                            sharedBosses.Add(entry);
                            break;
                    }

                    continue;
                }

                if (TryParseActorKey(key, out var actorId, out var family))
                {
                    if (included != null && !included.Contains(actorId))
                        continue;

                    var entry = new ApProgressEntry(key, name, pair.Key, status);
                    switch (family)
                    {
                        case ApProgressKind.Zones:
                            Bucket(actorZones, actorId).Add(entry);
                            break;
                        case ApProgressKind.ZoneBosses:
                            Bucket(actorBosses, actorId).Add(entry);
                            break;
                        default:
                            actorClears[actorId] = entry;
                            break;
                    }

                    continue;
                }

                unknown++;
            }
        }

        var received = new HashSet<ApPotentialLine>(
            (input.ReceivedPotentials ?? Array.Empty<ApPotentialLine>())
            .Where(line => line.ActorId > 0 && line.OrderId > 0));

        var history = BuildHistory(input.HistoryPotentials);
        var potentialNames = PotentialNames(itemKeys, itemByKey, included);
        var actorNames = ActorNames(itemKeys, itemByKey, locationByKey);
        var actors = new List<ApActorProgress>();

        foreach (var actorId in KnownActors(itemKeys, received, actorZones, actorBosses, actorClears))
        {
            // #171: a subset seed must not render the eligible-but-excluded actors. The
            // full catalog item/item-key maps still contain them, so filter the actor set;
            // a received line for an excluded actor is not ownership in this seed.
            if (included != null && !included.Contains(actorId))
                continue;

            var zones = actorZones.TryGetValue(actorId, out var zoneRows)
                ? zoneRows.OrderBy(row => ZoneSuffix(row.Key)).ToList()
                : new List<ApProgressEntry>();
            var bosses = actorBosses.TryGetValue(actorId, out var bossRows)
                ? bossRows
                    .OrderBy(row => ZoneOfBossKey(row.Key))
                    .ThenBy(row => BossSuffix(row.Key))
                    .ToList()
                : new List<ApProgressEntry>();
            actorClears.TryGetValue(actorId, out var clear);

            var lines = new List<ApPotentialProgress>();
            if (potentialNames.TryGetValue(actorId, out var byOrder))
            {
                history.TryGetValue(actorId, out var historyOrders);

                foreach (var pair in byOrder.OrderBy(pair => pair.Key))
                {
                    var line = new ApPotentialLine(actorId, pair.Key);
                    lines.Add(new ApPotentialProgress(
                        actorId,
                        pair.Key,
                        pair.Value,
                        received.Contains(line),
                        historyOrders != null && historyOrders.Contains(pair.Key)));
                }
            }

            // A received line that the seed's item pool does not describe is still shown:
            // it is ownership the screen must not hide. (A validated seed cannot do this,
            // but an unmapped-id repair or a future catalog could.)
            foreach (var line in received)
            {
                if (line.ActorId != actorId || lines.Any(row => row.OrderId == line.OrderId))
                    continue;

                lines.Add(new ApPotentialProgress(actorId, line.OrderId, string.Empty, true, false));
            }

            var ordered = lines.OrderBy(row => row.OrderId).ToList();
            var inSeed = included == null ? zones.Count > 0 : included.Contains(actorId);
            actors.Add(new ApActorProgress(
                actorId,
                actorNames.TryGetValue(actorId, out var actorName) ? actorName : string.Empty,
                inSeed,
                zones,
                bosses,
                clear,
                ordered));
        }

        var goalSettings = new ApGoalSettings(
            input.GoalCondition,
            input.GoalCharacterCount,
            input.GoalSpecificActor,
            input.GoalClearCount,
            input.GoalMinimumDifficulty,
            input.GoalMinimumHeat);
        var effectiveQualified = ApClearPolicy.EffectiveQualifiedActors(
            goalSettings, input.QualifiedActors, input.ClearedActors);
        var goalProgress = ApClearPolicy.QualifiedProgress(
            goalSettings, effectiveQualified, input.QualifiedClears);
        var goalActorName = goalSettings.Condition == ApGoalCondition.SpecificCharacter
            && actorNames.TryGetValue(goalSettings.SpecificActor, out var goalName)
                ? goalName
                : string.Empty;

        return new ApProgressModel(
            actors,
            new ApMindProgress(input.MindRawLevel, input.MindCopies),
            new ApProgressSection(
                ApProgressKind.MindLevels,
                mindLevels.OrderBy(row => NumericSuffix(row.Key, MindLevelPrefix)).ToList()),
            new ApProgressSection(
                ApProgressKind.MindCrystals,
                mindCrystals.OrderBy(row => NumericSuffix(row.Key, MindCrystalPrefix)).ToList()),
            new ApProgressSection(
                ApProgressKind.Tactics,
                tactics.OrderBy(row => NumericSuffix(row.Key, TacticsPrefix)).ToList()),
            new ApProgressSection(
                ApProgressKind.SharedBosses,
                sharedBosses.OrderBy(row => NumericSuffix(row.Key, SharedBossPrefix)).ToList()),
            new ApGoalProgress(
                goalSettings.Condition,
                goalProgress,
                goalSettings.RequiredProgress,
                goalSettings.SpecificActor,
                goalActorName,
                goalSettings.MinimumDifficulty,
                goalSettings.MinimumHeat,
                input.VictorySent),
            new ApZoneAccessProgress(
                input.ZoneAccessCopies,
                input.ZoneAccessMaxCopies,
                input.ZoneAccessRequiredCopies),
            new ApHeatRegulatorProgress(
                input.HeatRegulatorCopies,
                input.HeatRegulatorMaxCopies,
                input.HeatStartingMinimumEntropy,
                input.HeatStep,
                input.ProgressiveEntropy),
            new ApRebornLifeProgress(
                input.RebornLifeCopies,
                input.RebornLifeMaxCopies),
            new ApTacticRarityProgress(
                input.TacticRarityCopies,
                input.TacticRarityMaxCopies),
            new ApFillerProgress(
                input.FillerExchangePoints,
                input.FillerRepairKits,
                input.FillerSessionExchangePoints,
                input.FillerSessionRepairKits),
            new ApDifficultyProgress(
                input.ModeLadder,
                input.NormalModeUnlocked,
                input.AdvancedModeUnlocked),
            input.Live,
            input.CapturedAt,
            unknown);
    }

    // ------------------------------------------------------------------ parsing

    private static bool TryParseShared(string key, out ApProgressKind kind)
    {
        if (TryNumericSuffix(key, MindLevelPrefix, out _))
        {
            kind = ApProgressKind.MindLevels;
            return true;
        }

        if (TryNumericSuffix(key, MindCrystalPrefix, out _))
        {
            kind = ApProgressKind.MindCrystals;
            return true;
        }

        if (TryNumericSuffix(key, TacticsPrefix, out _))
        {
            kind = ApProgressKind.Tactics;
            return true;
        }

        if (TryNumericSuffix(key, SharedBossPrefix, out _))
        {
            kind = ApProgressKind.SharedBosses;
            return true;
        }

        kind = ApProgressKind.MindLevels;
        return false;
    }

    private static bool TryParseActorKey(string key, out int actorId, out ApProgressKind kind)
    {
        actorId = 0;
        kind = ApProgressKind.Zones;

        if (!key.StartsWith(ZonePrefix, StringComparison.Ordinal))
            return false;

        var parts = key[ZonePrefix.Length..].Split('_');
        if (parts.Length == 2 && string.Equals(parts[1], "clear", StringComparison.Ordinal))
        {
            if (!int.TryParse(parts[0], out actorId) || actorId <= 0)
                return false;

            kind = ApProgressKind.Clear;
            return true;
        }

        if (parts.Length != 3 || !int.TryParse(parts[0], out actorId) || actorId <= 0)
            return false;

        if (string.Equals(parts[1], "zone", StringComparison.Ordinal)
            && int.TryParse(parts[2], out var zone)
            && zone is >= 1 and <= 6)
        {
            kind = ApProgressKind.Zones;
            return true;
        }

        if (string.Equals(parts[1], "zoneboss", StringComparison.Ordinal)
            && int.TryParse(parts[2], out var boss)
            && boss > 0)
        {
            kind = ApProgressKind.ZoneBosses;
            return true;
        }

        return false;
    }

    private static int ZoneSuffix(string key)
    {
        var index = key.IndexOf("_zone_", StringComparison.Ordinal);
        return index < 0 || !int.TryParse(key[(index + "_zone_".Length)..], out var zone)
            ? int.MaxValue
            : zone;
    }

    private static int BossSuffix(string key)
    {
        const string marker = "_zoneboss_";
        var index = key.IndexOf(marker, StringComparison.Ordinal);
        return index < 0 || !int.TryParse(key[(index + marker.Length)..], out var boss)
            ? int.MaxValue
            : boss;
    }

    private static int ZoneOfBossKey(string key)
    {
        var bossId = BossSuffix(key);
        return ApBossCatalog.TryZoneOfBoss(bossId, out var zone) ? zone : int.MaxValue;
    }

    private static int NumericSuffix(string key, string prefix)
        => TryNumericSuffix(key, prefix, out var value) ? value : int.MaxValue;

    private static bool TryNumericSuffix(string key, string prefix, out int value)
    {
        value = 0;
        return key.StartsWith(prefix, StringComparison.Ordinal)
               && int.TryParse(key[prefix.Length..], out value)
               && value > 0;
    }

    private static ApProgressStatus StatusOf(long id, Func<long, bool> isChecked, Func<long, bool> isPending)
    {
        if (isChecked(id))
            return ApProgressStatus.Checked;

        return isPending(id) ? ApProgressStatus.Pending : ApProgressStatus.Missing;
    }

    private static List<ApProgressEntry> Bucket(
        Dictionary<int, List<ApProgressEntry>> map,
        int actorId)
    {
        if (!map.TryGetValue(actorId, out var rows))
        {
            rows = new List<ApProgressEntry>();
            map[actorId] = rows;
        }

        return rows;
    }

    // ------------------------------------------------------------------ names

    private static Dictionary<string, string> Reverse(IReadOnlyDictionary<string, string>? names)
    {
        var reversed = new Dictionary<string, string>(StringComparer.Ordinal);
        if (names == null)
            return reversed;

        foreach (var pair in names)
        {
            if (!string.IsNullOrEmpty(pair.Key) && !string.IsNullOrEmpty(pair.Value))
                reversed[pair.Value] = pair.Key;
        }

        return reversed;
    }

    private static Dictionary<int, Dictionary<int, string>> PotentialNames(
        IReadOnlyCollection<string> itemKeys,
        IReadOnlyDictionary<string, string> namesByKey,
        IReadOnlySet<int>? included)
    {
        var actors = new Dictionary<int, Dictionary<int, string>>();

        foreach (var key in itemKeys)
        {
            if (!key.StartsWith(PotentialItemPrefix, StringComparison.Ordinal))
                continue;

            var parts = key[PotentialItemPrefix.Length..].Split('_');
            if (parts.Length != 2
                || !int.TryParse(parts[0], out var actorId)
                || !int.TryParse(parts[1], out var orderId)
                || actorId <= 0 || orderId <= 0)
            {
                continue;
            }

            if (included != null && !included.Contains(actorId))
                continue;

            if (!actors.TryGetValue(actorId, out var orders))
            {
                orders = new Dictionary<int, string>();
                actors[actorId] = orders;
            }

            orders[orderId] = namesByKey.TryGetValue(key, out var name) ? name : string.Empty;
        }

        return actors;
    }

    private static Dictionary<int, string> ActorNames(
        IReadOnlyCollection<string> itemKeys,
        IReadOnlyDictionary<string, string> itemNamesByKey,
        IReadOnlyDictionary<string, string> locationNamesByKey)
    {
        var names = new Dictionary<int, string>();

        foreach (var key in itemKeys)
        {
            if (!key.StartsWith(CharacterItemPrefix, StringComparison.Ordinal))
                continue;

            if (!int.TryParse(key[CharacterItemPrefix.Length..], out var actorId) || actorId <= 0)
                continue;

            names[actorId] = itemNamesByKey.TryGetValue(key, out var character)
                ? StripCharacterPrefix(character)
                : string.Empty;
        }

        // A location name such as "Ragna the Bloodedge - Zone 1" is a reliable fallback
        // when the character item name is missing (or the world changes the item name).
        foreach (var pair in locationNamesByKey)
        {
            var key = pair.Key;
            if (!key.StartsWith(ZonePrefix, StringComparison.Ordinal))
                continue;

            var parts = key[ZonePrefix.Length..].Split('_');
            if (parts.Length != 3
                || !string.Equals(parts[1], "zone", StringComparison.Ordinal)
                || !int.TryParse(parts[0], out var actorId)
                || actorId <= 0
                || names.ContainsKey(actorId))
            {
                continue;
            }

            var display = pair.Value;
            var dash = display.IndexOf(" - ", StringComparison.Ordinal);
            if (dash > 0)
                names[actorId] = display[..dash];
        }

        return names;
    }

    private static string StripCharacterPrefix(string name)
    {
        const string prefix = "Character: ";
        return name.StartsWith(prefix, StringComparison.Ordinal) ? name[prefix.Length..] : name;
    }

    private static IEnumerable<int> KnownActors(
        IReadOnlyCollection<string> itemKeys,
        IReadOnlySet<ApPotentialLine> received,
        Dictionary<int, List<ApProgressEntry>> actorZones,
        Dictionary<int, List<ApProgressEntry>> actorBosses,
        Dictionary<int, ApProgressEntry> actorClears)
    {
        var actors = new SortedSet<int>();

        foreach (var key in itemKeys)
        {
            if (key.StartsWith(CharacterItemPrefix, StringComparison.Ordinal)
                && int.TryParse(key[CharacterItemPrefix.Length..], out var actorId)
                && actorId > 0)
            {
                actors.Add(actorId);
            }
            else if (key.StartsWith(PotentialItemPrefix, StringComparison.Ordinal))
            {
                var parts = key[PotentialItemPrefix.Length..].Split('_');
                if (parts.Length == 2 && int.TryParse(parts[0], out actorId) && actorId > 0)
                    actors.Add(actorId);
            }
        }

        actors.UnionWith(actorZones.Keys);
        actors.UnionWith(actorBosses.Keys);
        actors.UnionWith(actorClears.Keys);
        actors.UnionWith(received.Select(line => line.ActorId));
        return actors;
    }

    private static Dictionary<int, HashSet<int>> BuildHistory(
        IReadOnlyDictionary<int, IReadOnlyCollection<int>>? history)
    {
        var map = new Dictionary<int, HashSet<int>>();
        if (history == null)
            return map;

        foreach (var pair in history)
        {
            if (pair.Key <= 0 || pair.Value == null)
                continue;

            map[pair.Key] = new HashSet<int>(pair.Value.Where(order => order > 0));
        }

        return map;
    }
}
