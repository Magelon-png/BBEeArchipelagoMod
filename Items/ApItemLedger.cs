using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using BbEeArchipelagoMod.Potential;
using BbEeArchipelagoMod.Tactics;

namespace BbEeArchipelagoMod.Items;

/// <summary>
/// The save-resident item ledger (discovery 17 §3.4, issue #74). It lives inside
/// <c>ModelClientCustomData.customData["bbee_ap"]</c>, so it rolls back with the save
/// and can never get ahead of the game state. Only the cursor, the prefix hash and the
/// AP-owned desired state are persisted; the item list itself is rebuilt from the
/// server replay.
/// </summary>
public sealed class ApItemLedger
{
    public const int CurrentSchemaVersion = 1;
    public const string CustomDataKey = "bbee_ap";
    public const int MindUpgradeCap = 10;

    /// <summary>
    /// Upper bound for the monotonic <c>qualifiedClears</c> counter. It only guards the
    /// persisted integer against a corrupt/overflowing input; no real seed needs this many.
    /// </summary>
    private const int QualifiedClearsCap = 9999;

    /// <summary>Maximum persisted run id length (truncated beyond this).</summary>
    private const int RunIdMaxLength = 96;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        WriteIndented = false
    };

    [JsonPropertyName("schemaVersion")]
    public int SchemaVersion { get; set; } = CurrentSchemaVersion;

    [JsonPropertyName("seed")]
    public string Seed { get; set; } = string.Empty;

    [JsonPropertyName("team")]
    public int Team { get; set; }

    [JsonPropertyName("slot")]
    public int Slot { get; set; }

    [JsonPropertyName("slotName")]
    public string SlotName { get; set; } = string.Empty;

    /// <summary>The one-time character grant identity (#75); never an item id.</summary>
    [JsonPropertyName("startingCharacter")]
    public int StartingCharacter { get; set; }

    /// <summary>
    /// The seed's <c>potential_handling</c> mode (#138). It is persisted so an offline
    /// restart keeps <c>auto_grant</c> instead of silently falling back to offers. Old
    /// ledgers default to <c>add_to_pool</c>.
    /// </summary>
    [JsonPropertyName("potentialHandling")]
    public string PotentialHandling { get; set; } = ApPotentialMode.AddToPool;

    /// <summary>Number of stream items whose effects are applied in this save.</summary>
    [JsonPropertyName("lastAppliedIndex")]
    public int LastAppliedIndex { get; set; }

    /// <summary><c>fnv1a64:...</c> hash of the applied prefix.</summary>
    [JsonPropertyName("appliedHash")]
    public string AppliedHash { get; set; } = ApItemHash.EmptyHashText;

    [JsonPropertyName("characters")]
    public List<int> Characters { get; set; } = new();

    [JsonPropertyName("potentialLines")]
    public List<ApLedgerPotentialLine> PotentialLines { get; set; } = new();

    [JsonPropertyName("mindCrystals")]
    public List<int> MindCrystals { get; set; } = new();

    /// <summary>
    /// Progressive Zone Access copies received (#140). The copy count is the
    /// contiguous zone chain: copy N unlocks zone N+1, so it derives the unlocked
    /// zones 2..count+1. One item family, at most five copies.
    /// </summary>
    [JsonPropertyName("progressiveZoneAccess")]
    public int ProgressiveZoneAccess { get; set; }

    /// <summary>
    /// The pre-2.0.0 per-zone set. It is only read to migrate a save that still
    /// holds it; new saves write <see cref="ProgressiveZoneAccess"/> instead.
    /// </summary>
    [JsonPropertyName("zoneAccess")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public List<int>? LegacyZoneAccess { get; set; }

    /// <summary>Copies of Progressive Zone Access the catalog defines.</summary>
    public const int ProgressiveZoneAccessCap = 5;

    /// <summary>The unlocked zones 2..N derived from the copy count (#140).</summary>
    [JsonIgnore]
    public IReadOnlyList<int> ZoneAccess
    {
        get
        {
            var copies = Math.Clamp(ProgressiveZoneAccess, 0, ProgressiveZoneAccessCap);
            var zones = new int[copies];
            for (var index = 0; index < copies; index++)
                zones[index] = index + 2;
            return zones;
        }
    }

    [JsonPropertyName("mindUpgradeCopies")]
    public int MindUpgradeCopies { get; set; }

    /// <summary>
    /// Heat Regulator copies received (#108 owner decision). Copy n lowers the
    /// shared Advanced/Extreme Entropy floor to max(0, cap - cap/10*n). One
    /// definition, at most ten copies; the item is useful and never logic.
    /// </summary>
    [JsonPropertyName("heatRegulators")]
    public int HeatRegulators { get; set; }

    public const int HeatRegulatorCap = 20;

    /// <summary>True when the Advanced Mode item was received (#108 mode ladder).</summary>
    [JsonPropertyName("advancedMode")]
    public bool AdvancedModeUnlocked { get; set; }

    /// <summary>True when the Normal Mode item was received (#108 mode ladder).</summary>
    [JsonPropertyName("normalMode")]
    public bool NormalModeUnlocked { get; set; }

    /// <summary>
    /// Escape death copies received (#162). The count is permanent and never consumed;
    /// the JS run-start seam sets <c>ExtraRebornMax</c> to it on every session.
    /// </summary>
    [JsonPropertyName("rebornLives")]
    public int RebornLives { get; set; }

    public const int RebornLifeCap = 3;

    /// <summary>
    /// Progressive Tactic Rarity copies received (#163). The guaranteed floor is
    /// <see cref="TacticRarityFloor"/>; the value is never consumed.
    /// </summary>
    [JsonPropertyName("tacticRarity")]
    public int TacticRarity { get; set; }

    public const int TacticRarityCap = ApTacticRarity.MaxCopies;

    /// <summary>The tactic rarity floor: 1 at 0 copies, 4 at the cap.</summary>
    [JsonIgnore]
    public int TacticRarityFloor
        => ApTacticRarity.Floor(TacticRarity);

    /// <summary>
    /// Permanent EP/Repair Kit counts for this save+slot (#165). They are the number of
    /// copies ever received, never consumed; the session-start seam grants the whole
    /// amount again on every individual Mind Training session.
    /// </summary>
    [JsonPropertyName("fillerReceived")]
    public ApLedgerFillerReceived? FillerReceived { get; set; }

    /// <summary>
    /// True once the permanent counts are known to cover the whole applied prefix. A
    /// pre-#165 ledger has no counts; the applier seeds them from the server item stream
    /// on the first connected load and sets this flag.
    /// </summary>
    [JsonPropertyName("fillerReceivedMigrated")]
    public bool FillerReceivedMigrated { get; set; }

    [JsonPropertyName("fillerBalances")]
    public ApLedgerFillerBalances FillerBalances { get; set; } = new();

    [JsonPropertyName("pendingTraps")]
    public List<ApLedgerTrap> PendingTraps { get; set; } = new();

    [JsonPropertyName("activeTraps")]
    public List<ApLedgerTrap> ActiveTraps { get; set; } = new();

    /// <summary>Monotonic room-finish counter for the short trap budget (#79).</summary>
    [JsonPropertyName("roomCounter")]
    public int RoomCounter { get; set; }

    /// <summary>Last room key counted by the trap module, for idempotent room finishes (#79).</summary>
    [JsonPropertyName("trapRoomKey")]
    public string TrapRoomKey { get; set; } = string.Empty;

    /// <summary>
    /// The zone 1–4 boss route pinned at the start of the current run (#186). It survives a
    /// save/reload so the remaining boss rooms use the same stage choices.
    /// </summary>
    [JsonPropertyName("bossRoute")]
    public ApLedgerBossRoute? BossRoute { get; set; }

    [JsonPropertyName("bufferedFillers")]
    public List<ApLedgerFiller> BufferedFillers { get; set; } = new();

    /// <summary>Distinct characters that cleared a run in this seed+slot (#83).</summary>
    [JsonPropertyName("clearedActors")]
    public List<int> ClearedActors { get; set; } = new();

    /// <summary>True once the Archipelago goal was queued or the server reports ClientGoal (#83).</summary>
    [JsonPropertyName("victorySent")]
    public bool VictorySent { get; set; }

    /// <summary>
    /// Distinct characters whose clear qualified for the goal (#149). It is kept
    /// separate from <see cref="ClearedActors"/> because a clear below the seed's
    /// difficulty/Entropy filter still sends its location but must not advance the
    /// goal.
    /// </summary>
    [JsonPropertyName("qualifiedActors")]
    public List<int> QualifiedActors { get; set; } = new();

    /// <summary>
    /// Monotonic count of qualified clear events for <c>total_clears</c> (#149). A
    /// repeat clear of one character counts once per run, never twice for the same
    /// run after a reload.
    /// </summary>
    [JsonPropertyName("qualifiedClears")]
    public int QualifiedClears { get; set; }

    /// <summary>
    /// The run identity of the last counted clear. A restored/adopted run keeps the
    /// same identity, so it is not counted twice.
    /// </summary>
    [JsonPropertyName("lastGoalRun")]
    public string LastGoalRun { get; set; } = string.Empty;

    /// <summary>
    /// Clears that still have to be evaluated against the goal filters (#149). They
    /// are kept as raw run facts so a clear earned offline is evaluated once the
    /// seed's options are known.
    /// </summary>
    [JsonPropertyName("pendingGoalClears")]
    public List<ApLedgerGoalClear> PendingGoalClears { get; set; } = new();

    public const int GoalClearQueueCap = 128;

    [JsonPropertyName("unmappedItems")]
    public List<ApLedgerUnmappedItem> UnmappedItems { get; set; } = new();

    [JsonPropertyName("adopted")]
    public bool Adopted { get; set; }

    [JsonPropertyName("updatedAt")]
    public string UpdatedAt { get; set; } = string.Empty;

    [JsonIgnore]
    public ApItemLedgerIdentity Identity
        => new(Seed, Team, Slot, SlotName, StartingCharacter);

    /// <summary>Creates a brand-new ledger with no applied item and an empty prefix hash.</summary>
    public static ApItemLedger Create(
        string seed,
        int team,
        int slot,
        string slotName,
        int startingCharacter)
        => new()
        {
            SchemaVersion = CurrentSchemaVersion,
            Seed = seed ?? string.Empty,
            Team = team,
            Slot = slot,
            SlotName = slotName ?? string.Empty,
            StartingCharacter = startingCharacter,
            LastAppliedIndex = 0,
            AppliedHash = ApItemHash.EmptyHashText,
            FillerReceived = new ApLedgerFillerReceived(),
            FillerReceivedMigrated = true,
            UpdatedAt = UtcNow()
        };

    /// <summary>
    /// Parses a persisted ledger. Both <c>schemaVersion</c> (current) and the
    /// POC-era <c>schema</c> field are accepted, but the value must be exactly 1.
    /// </summary>
    public static bool TryParse(string? json, out ApItemLedger ledger, out string error)
    {
        ledger = null!;
        error = string.Empty;

        if (string.IsNullOrWhiteSpace(json))
        {
            error = "the ledger is empty";
            return false;
        }

        try
        {
            using var document = JsonDocument.Parse(json);
            if (document.RootElement.ValueKind != JsonValueKind.Object)
            {
                error = "the ledger is not a JSON object";
                return false;
            }

            var schema = ReadSchema(document.RootElement);
            if (schema != CurrentSchemaVersion)
            {
                error = schema <= 0
                    ? "the ledger has no schemaVersion"
                    : $"ledger schema {schema} is not supported (expected {CurrentSchemaVersion})";
                return false;
            }

            var parsed = JsonSerializer.Deserialize<ApItemLedger>(json, JsonOptions);
            if (parsed == null)
            {
                error = "the ledger could not be deserialized";
                return false;
            }

            parsed.SchemaVersion = CurrentSchemaVersion;
            parsed.Normalize();

            if (!parsed.Validate(out error))
                return false;

            ledger = parsed;
            return true;
        }
        catch (JsonException exception)
        {
            error = $"the ledger is not valid JSON: {exception.Message}";
            return false;
        }
    }

    public string Serialize()
    {
        Normalize();
        return JsonSerializer.Serialize(this, JsonOptions);
    }

    /// <summary>Returns true when the identity was written for the first time.</summary>
    public bool TryFillIdentity(ApItemLedgerIdentity current)
    {
        if (!string.IsNullOrEmpty(Seed) || !string.IsNullOrEmpty(SlotName))
            return false;

        Seed = current.Seed;
        Team = current.Team;
        Slot = current.Slot;
        SlotName = current.SlotName;
        StartingCharacter = current.StartingCharacter;
        Touch();
        return true;
    }

    public bool TryValidateIdentity(ApItemLedgerIdentity current, out string reason)
    {
        reason = string.Empty;

        if (!string.Equals(Seed, current.Seed, StringComparison.Ordinal))
        {
            reason =
                $"the save ledger belongs to seed '{Seed}', but the server seed is '{current.Seed}'";
            return false;
        }

        if (Team != current.Team || Slot != current.Slot)
        {
            reason =
                $"the save ledger belongs to team {Team} slot {Slot}, but the server identity is " +
                $"team {current.Team} slot {current.Slot}";
            return false;
        }

        if (!string.Equals(SlotName, current.SlotName, StringComparison.Ordinal))
        {
            reason =
                $"the save ledger belongs to slot '{SlotName}', but the server slot is " +
                $"'{current.SlotName}'";
            return false;
        }

        if (StartingCharacter != 0
            && current.StartingCharacter != 0
            && StartingCharacter != current.StartingCharacter)
        {
            reason =
                $"the save ledger was created for starting character {StartingCharacter}, but " +
                $"this seed uses {current.StartingCharacter}";
            return false;
        }

        return true;
    }

    /// <summary>
    /// Records one unmapped item id once and returns true when the list changed. The
    /// applier stops the cursor before the item (issue #74 acceptance), so the entry is
    /// also the repair queue for a later mod version.
    /// </summary>
    public bool RecordUnmapped(long itemId, string? name, int streamIndex)
    {
        UnmappedItems ??= new List<ApLedgerUnmappedItem>();

        var existing = UnmappedItems.FirstOrDefault(entry => entry.ItemId == itemId);
        if (existing != null)
        {
            // The cursor stops before an unmapped item, so the same stream position is
            // offered on every retry. Only a later, different occurrence is a new copy.
            if (existing.FirstStreamIndex == streamIndex)
                return false;

            existing.Count++;
            Touch();
            return true;
        }

        UnmappedItems.Add(new ApLedgerUnmappedItem
        {
            ItemId = itemId,
            Name = string.IsNullOrWhiteSpace(name) ? $"Item {itemId}" : name.Trim(),
            FirstStreamIndex = streamIndex,
            Count = 1
        });
        Touch();
        return true;
    }

    public void SetCursor(int lastAppliedIndex, string appliedHash)
    {
        LastAppliedIndex = Math.Max(0, lastAppliedIndex);
        AppliedHash = string.IsNullOrEmpty(appliedHash) ? ApItemHash.EmptyHashText : appliedHash;
        Touch();
    }

    /// <summary>
    /// Applies the AP-owned desired state for one item. This is deliberately
    /// independent of the game effect handler: sets/counters are idempotent, and the
    /// one-shot queues are keyed by the stream index (so a replay is a no-op). Returns
    /// true when the ledger changed.
    /// </summary>
    public bool ApplyDesiredState(ApItemKey key, int streamIndex)
    {
        switch (key.Family)
        {
            case ApItemFamily.Character:
                if (key.ActorId <= 0 || Characters.Contains(key.ActorId))
                    return false;
                Characters.Add(key.ActorId);
                break;

            case ApItemFamily.Potential:
                if (key.ActorId <= 0 || key.OrderId <= 0)
                    return false;
                var line = new ApLedgerPotentialLine { ActorId = key.ActorId, OrderId = key.OrderId };
                if (PotentialLines.Contains(line))
                    return false;
                PotentialLines.Add(line);
                break;

            case ApItemFamily.MindUpgrade:
                if (MindUpgradeCopies >= MindUpgradeCap)
                    return false;
                MindUpgradeCopies++;
                break;

            case ApItemFamily.MindCrystal:
                if (key.CrystalId <= 0 || MindCrystals.Contains(key.CrystalId))
                    return false;
                MindCrystals.Add(key.CrystalId);
                break;

            case ApItemFamily.ZoneAccess:
                // Pre-2.0.0 receipt: the retired per-zone item maps onto the
                // progressive copy count (zone N needed N-1 copies).
                if (key.Zone is < 2 or > 6)
                    return false;
                var required = key.Zone - 1;
                if (ProgressiveZoneAccess >= required)
                    return false;
                ProgressiveZoneAccess = required;
                break;

            case ApItemFamily.ProgressiveZoneAccess:
                if (ProgressiveZoneAccess >= ProgressiveZoneAccessCap)
                    return false;
                ProgressiveZoneAccess++;
                break;

            case ApItemFamily.HeatRegulator:
                if (HeatRegulators >= HeatRegulatorCap)
                    return false;
                HeatRegulators++;
                break;

            case ApItemFamily.AdvancedMode:
                if (AdvancedModeUnlocked)
                    return false;
                AdvancedModeUnlocked = true;
                break;

            case ApItemFamily.NormalMode:
                if (NormalModeUnlocked)
                    return false;
                NormalModeUnlocked = true;
                break;

            case ApItemFamily.RebornLife:
                if (RebornLives >= RebornLifeCap)
                    return false;
                RebornLives++;
                break;

            case ApItemFamily.TacticRarity:
                if (TacticRarity >= TacticRarityCap)
                    return false;
                TacticRarity++;
                break;

            case ApItemFamily.Trap:
                if (PendingTraps.Any(trap => trap.StreamIndex == streamIndex))
                    return false;
                PendingTraps.Add(new ApLedgerTrap
                {
                    StreamIndex = streamIndex,
                    TrapId = key.Key,
                    Tier = key.TrapTier,
                    State = "pending"
                });
                break;

            case ApItemFamily.Filler:
                // EP and Repair Kit are permanent received counts (#165): every copy is
                // granted again at the start of each session and is never consumed.
                if (ApItemKey.IsPermanentFillerKind(key.FillerKind))
                {
                    FillerReceived ??= new ApLedgerFillerReceived();
                    if (key.FillerKind == ApItemKey.FillerExchangePoints)
                        FillerReceived.ExchangePoints++;
                    else
                        FillerReceived.RepairKits++;
                    RecomputeFillerBalances();
                    break;
                }

                if (BufferedFillers.Any(filler => filler.StreamIndex == streamIndex))
                    return false;

                if (!ApItemKey.IsKnownFillerKind(key.FillerKind))
                    return false;

                BufferedFillers.Add(new ApLedgerFiller
                {
                    StreamIndex = streamIndex,
                    Kind = key.FillerKind,
                    Amount = 1,
                    State = "buffered"
                });

                RecomputeFillerBalances();
                break;

            default:
                return false;
        }

        Touch();
        return true;
    }

    public void Touch() => UpdatedAt = UtcNow();

    /// <summary>
    /// Records one distinct character clear (#83). Returns true when the set changed, so
    /// a repeat clear of the same character is a no-op and cannot advance the goal.
    /// </summary>
    public bool TryAddClearedActor(int actorId)
    {
        ClearedActors ??= new List<int>();
        if (actorId <= 0 || ClearedActors.Contains(actorId))
            return false;

        ClearedActors.Add(actorId);
        Touch();
        return true;
    }

    /// <summary>Marks the goal as sent (#83). Returns true when the flag changed.</summary>
    public bool TryMarkVictorySent()
    {
        if (VictorySent)
            return false;

        VictorySent = true;
        Touch();
        return true;
    }

    /// <summary>
    /// Queues one clear event for the goal filter (#149). The raw run facts are
    /// persisted so a clear earned offline is evaluated once the seed's options are
    /// known. A run id, when present, dedupes the same run across polls/reloads.
    /// <paramref name="adopted"/> is the caller's replay decision for a completion with
    /// no run id: the watcher passes true only when the actor's clear was already
    /// recorded (the poll normally wins the race against the <c>Quit</c> edge).
    /// </summary>
    public bool QueueGoalClear(int actorId, int dungeonMode, int heat, string? runId, bool adopted)
    {
        PendingGoalClears ??= new List<ApLedgerGoalClear>();
        if (actorId <= 0)
            return false;

        var key = TrimRunId(runId);
        if (!string.IsNullOrEmpty(key)
            && PendingGoalClears.Any(entry => entry != null && entry.RunId == key))
        {
            return false;
        }

        PendingGoalClears.Add(new ApLedgerGoalClear
        {
            ActorId = actorId,
            ModeId = dungeonMode,
            Heat = Math.Max(0, heat),
            RunId = key,
            Adopted = adopted
        });

        if (PendingGoalClears.Count > GoalClearQueueCap)
        {
            PendingGoalClears.RemoveRange(
                0, PendingGoalClears.Count - GoalClearQueueCap);
        }

        Touch();
        return true;
    }

    /// <summary>
    /// Records the filter decision for one queued clear (#149). A qualified clear
    /// adds its actor to the qualified set and, unless it is the run already
    /// counted, increments the monotonic clear counter. A below-filter clear is
    /// simply not recorded: its clear location is unaffected. <paramref name="adopted"/>
    /// is the caller's replay decision for a completion without a run id: the watcher
    /// maps the first poll-detected clear of an actor to false so it counts once.
    /// </summary>
    public bool RecordQualifiedClear(int actorId, string? runId, bool adopted)
    {
        QualifiedActors ??= new List<int>();
        var changed = false;

        if (actorId > 0 && !QualifiedActors.Contains(actorId))
        {
            QualifiedActors.Add(actorId);
            changed = true;
        }

        var key = TrimRunId(runId);
        var counts = string.IsNullOrEmpty(key)
            ? !adopted
            : !string.Equals(key, LastGoalRun, StringComparison.Ordinal);
        if (counts)
        {
            QualifiedClears = Math.Clamp(QualifiedClears + 1, 0, QualifiedClearsCap);
            LastGoalRun = key;
            changed = true;
        }

        if (changed)
            Touch();

        return changed;
    }

    /// <summary>Removes one evaluated goal-clear entry. Returns true when it existed.</summary>
    public bool RemoveGoalClear(ApLedgerGoalClear? entry)
    {
        if (entry == null || PendingGoalClears == null)
            return false;

        if (!PendingGoalClears.Remove(entry))
            return false;

        Touch();
        return true;
    }

    /// <summary>
    /// Raises the monotonic qualified-clear counter to a lower bound recovered from the
    /// qualified actor set (#149 follow-up). Returns true when the counter moved.
    /// </summary>
    public bool RaiseQualifiedClears(int minimum)
    {
        var target = Math.Clamp(minimum, 0, QualifiedClearsCap);
        if (target <= QualifiedClears)
            return false;

        QualifiedClears = target;
        Touch();
        return true;
    }

    /// <summary>
    /// Removes the filler receipts the JS module reported as applied (#80). The game
    /// effect already happened in the same JS turn, so this must stay a plain removal:
    /// a duplicate index or a stale report is a no-op and can never double-apply.
    /// Returns the number of receipts actually removed.
    /// </summary>
    public int ConsumeFillers(IEnumerable<int> streamIndexes)
    {
        if (streamIndexes == null)
            return 0;

        var indexes = new HashSet<int>();
        foreach (var index in streamIndexes)
        {
            if (index >= 0)
                indexes.Add(index);
        }

        if (indexes.Count == 0)
            return 0;

        var removed = BufferedFillers.RemoveAll(filler => indexes.Contains(filler.StreamIndex));
        if (removed <= 0)
            return 0;

        RecomputeFillerBalances();
        Touch();
        return removed;
    }

    /// <summary>
    /// Derives the diagnostic balances: EP/Repair Kit are the permanent received counts
    /// (#165), AP/Fragmented Mind are the pending lobby receipts (#80).
    /// </summary>
    public void RecomputeFillerBalances()
    {
        FillerReceived ??= new ApLedgerFillerReceived();
        FillerReceived.Normalize();
        FillerBalances.ExchangePoints = FillerReceived.ExchangePoints;
        FillerBalances.RepairKits = FillerReceived.RepairKits;
        FillerBalances.AbilityPoints = BufferedFillers.Count(
            filler => filler.Kind == ApItemKey.FillerAbilityPoints);
        FillerBalances.Fragments = BufferedFillers.Count(
            filler => filler.Kind == ApItemKey.FillerFragments);
    }

    /// <summary>
    /// Seeds the permanent EP/Repair counts from the applied stream prefix (#165) and
    /// marks the migration complete. The values only move forward, so a live receipt that
    /// was already counted is never lost and a replay cannot double-count. Returns true
    /// when the ledger changed.
    /// </summary>
    public bool SetFillerReceivedFromStream(int exchangePoints, int repairKits)
    {
        FillerReceived ??= new ApLedgerFillerReceived();
        var changed = false;

        if (exchangePoints > FillerReceived.ExchangePoints)
        {
            FillerReceived.ExchangePoints = exchangePoints;
            changed = true;
        }

        if (repairKits > FillerReceived.RepairKits)
        {
            FillerReceived.RepairKits = repairKits;
            changed = true;
        }

        if (!FillerReceivedMigrated)
        {
            FillerReceivedMigrated = true;
            changed = true;
        }

        if (changed)
        {
            RecomputeFillerBalances();
            Touch();
        }

        return changed;
    }

    public string Describe()
        => $"schema={SchemaVersion} seed={(string.IsNullOrEmpty(Seed) ? "<unset>" : Seed)} " +
           $"team={Team} slot={Slot} cursor={LastAppliedIndex} hash={AppliedHash} " +
           $"chars={Characters.Count} potentials={PotentialLines.Count} " +
           $"potentialHandling={PotentialHandling} " +
           $"crystals={MindCrystals.Count} progressiveZones={ProgressiveZoneAccess} " +
           $"mindCopies={MindUpgradeCopies} heatRegulators={HeatRegulators} " +
           $"advancedMode={AdvancedModeUnlocked} normalMode={NormalModeUnlocked} " +
           $"rebornLives={RebornLives} tacticRarity={TacticRarity}/{TacticRarityFloor} " +
           $"traps={PendingTraps.Count}/{ActiveTraps.Count} roomCounter={RoomCounter} " +
           $"bossRoute={(BossRoute == null ? "none" : BossRoute.Entries.Count.ToString())} " +
           $"fillers={BufferedFillers.Count} " +
           $"filler=ep{FillerBalances.ExchangePoints}/heal{FillerBalances.RepairKits}" +
           $"/ap{FillerBalances.AbilityPoints}/frag{FillerBalances.Fragments} " +
           $"fillerReceivedMigrated={FillerReceivedMigrated} " +
           $"clears={ClearedActors.Count} victorySent={VictorySent} " +
           $"qualified={QualifiedActors.Count}/{QualifiedClears} " +
           $"goalQueue={PendingGoalClears.Count} " +
           $"unmapped={UnmappedItems.Count} " +
           $"adopted={Adopted}";

    private static int ReadSchema(JsonElement root)
    {
        if (root.TryGetProperty("schemaVersion", out var current)
            && current.ValueKind == JsonValueKind.Number
            && current.TryGetInt32(out var value))
        {
            return value;
        }

        if (root.TryGetProperty("schema", out var legacy)
            && legacy.ValueKind == JsonValueKind.Number
            && legacy.TryGetInt32(out value))
        {
            return value;
        }

        return 0;
    }

    private void Normalize()
    {
        Seed ??= string.Empty;
        SlotName ??= string.Empty;
        TrapRoomKey ??= string.Empty;
        PotentialHandling = ApPotentialMode.Normalize(PotentialHandling);
        AppliedHash = string.IsNullOrEmpty(AppliedHash) ? ApItemHash.EmptyHashText : AppliedHash;
        Characters ??= new List<int>();
        PotentialLines ??= new List<ApLedgerPotentialLine>();
        MindCrystals ??= new List<int>();
        MigrateLegacyZoneAccess();
        FillerBalances ??= new ApLedgerFillerBalances();
        PendingTraps ??= new List<ApLedgerTrap>();
        ActiveTraps ??= new List<ApLedgerTrap>();
        BossRoute?.Normalize();
        BufferedFillers ??= new List<ApLedgerFiller>();
        ClearedActors ??= new List<int>();
        UnmappedItems ??= new List<ApLedgerUnmappedItem>();

        PotentialLines.RemoveAll(line => line == null);
        foreach (var line in PotentialLines)
            line.Normalize();

        PendingTraps.RemoveAll(trap => trap == null);
        ActiveTraps.RemoveAll(trap => trap == null);
        foreach (var trap in PendingTraps)
            trap.Normalize();
        foreach (var trap in ActiveTraps)
            trap.Normalize();

        BufferedFillers.RemoveAll(filler => filler == null);
        foreach (var filler in BufferedFillers)
            filler.Normalize();
        MigrateLegacyFillerReceipts();

        ClearedActors.RemoveAll(actorId => actorId <= 0);
        ClearedActors = ClearedActors.Distinct().OrderBy(actorId => actorId).ToList();

        QualifiedActors ??= new List<int>();
        QualifiedActors.RemoveAll(actorId => actorId <= 0);
        QualifiedActors = QualifiedActors.Distinct().OrderBy(actorId => actorId).ToList();
        QualifiedClears = Math.Clamp(QualifiedClears, 0, QualifiedClearsCap);
        LastGoalRun = TrimRunId(LastGoalRun);

        PendingGoalClears ??= new List<ApLedgerGoalClear>();
        PendingGoalClears.RemoveAll(entry => entry == null);
        foreach (var entry in PendingGoalClears)
        {
            entry.RunId = TrimRunId(entry.RunId);
            entry.Heat = Math.Max(0, entry.Heat);
        }

        if (PendingGoalClears.Count > GoalClearQueueCap)
        {
            PendingGoalClears.RemoveRange(
                0, PendingGoalClears.Count - GoalClearQueueCap);
        }

        UnmappedItems.RemoveAll(unmapped => unmapped == null);
        foreach (var unmapped in UnmappedItems)
            unmapped.Normalize();

        MindUpgradeCopies = Math.Clamp(MindUpgradeCopies, 0, MindUpgradeCap);
        HeatRegulators = Math.Clamp(HeatRegulators, 0, HeatRegulatorCap);
        RebornLives = Math.Clamp(RebornLives, 0, RebornLifeCap);
        TacticRarity = Math.Clamp(TacticRarity, 0, TacticRarityCap);
        RoomCounter = Math.Max(0, RoomCounter);
        FillerBalances.Normalize();
        RecomputeFillerBalances();
    }

    /// <summary>
    /// Maps a pre-2.0.0 <c>zoneAccess</c> set onto the progressive copy count
    /// (#140). The count is the contiguous chain 2,3,4,...; a gap ends the chain
    /// because the progressive item cannot skip a zone. The legacy field is then
    /// dropped so the next save writes only <c>progressiveZoneAccess</c>.
    /// </summary>
    private void MigrateLegacyZoneAccess()
    {
        var legacy = LegacyZoneAccess;
        if (ProgressiveZoneAccess <= 0 && legacy is { Count: > 0 })
        {
            var zones = new HashSet<int>(legacy);
            var copies = 0;
            while (zones.Contains(copies + 2))
                copies++;
            ProgressiveZoneAccess = Math.Clamp(copies, 0, ProgressiveZoneAccessCap);
        }

        LegacyZoneAccess = null;
        ProgressiveZoneAccess = Math.Clamp(
            ProgressiveZoneAccess, 0, ProgressiveZoneAccessCap);
    }

    /// <summary>
    /// Migrates a pre-#165 ledger (#165). A save written before the permanent counts
    /// existed may still hold pending EP/Repair Kit receipts; they become the initial
    /// received counts, which is the best offline lower bound. The migration flag stays
    /// false so the connected applier can raise the counts from the full item stream.
    /// </summary>
    private void MigrateLegacyFillerReceipts()
    {
        if (FillerReceived != null)
        {
            FillerReceived.Normalize();
            return;
        }

        var received = new ApLedgerFillerReceived
        {
            ExchangePoints = BufferedFillers.Count(
                filler => filler.Kind == ApItemKey.FillerExchangePoints),
            RepairKits = BufferedFillers.Count(
                filler => filler.Kind == ApItemKey.FillerRepairKit)
        };

        BufferedFillers.RemoveAll(
            filler => filler.Kind is ApItemKey.FillerExchangePoints
                or ApItemKey.FillerRepairKit);

        FillerReceived = received;
        FillerReceivedMigrated = false;
    }

    private bool Validate(out string error)
    {
        error = string.Empty;

        if (LastAppliedIndex < 0)
        {
            error = "lastAppliedIndex must not be negative";
            return false;
        }

        if (string.IsNullOrEmpty(Seed))
        {
            error = "the ledger seed is empty";
            return false;
        }

        if (string.IsNullOrEmpty(SlotName))
        {
            error = "the ledger slotName is empty";
            return false;
        }

        if (Team < 0 || Slot < 0)
        {
            error = "the ledger team/slot is invalid";
            return false;
        }

        if (!ApItemHash.TryParse(AppliedHash, out _))
        {
            error = $"the appliedHash '{AppliedHash}' is not a valid fnv1a64 value";
            return false;
        }

        if (StartingCharacter < 0)
        {
            error = "startingCharacter must not be negative";
            return false;
        }

        if (!ApPotentialMode.IsKnown(PotentialHandling))
        {
            error = $"potentialHandling '{PotentialHandling}' is not a supported mode";
            return false;
        }

        return true;
    }

    private static string UtcNow()
        => DateTimeOffset.UtcNow.ToString("O", CultureInfo.InvariantCulture);

    private static string TrimRunId(string? runId)
    {
        if (string.IsNullOrWhiteSpace(runId))
            return string.Empty;

        var value = runId.Trim();
        return value.Length <= RunIdMaxLength ? value : value[..RunIdMaxLength];
    }
}

/// <summary>Identity fields copied from the login and stored in the save ledger.</summary>
public readonly record struct ApItemLedgerIdentity(
    string Seed,
    int Team,
    int Slot,
    string SlotName,
    int StartingCharacter)
{
    public override string ToString()
        => $"seed={Seed} team={Team} slot={Slot} name={SlotName} starting={StartingCharacter}";
}

public sealed class ApLedgerPotentialLine
{
    [JsonPropertyName("actorId")]
    public int ActorId { get; set; }

    [JsonPropertyName("orderId")]
    public int OrderId { get; set; }

    internal void Normalize()
    {
    }

    public override bool Equals(object? obj)
        => obj is ApLedgerPotentialLine other
           && ActorId == other.ActorId
           && OrderId == other.OrderId;

    public override int GetHashCode()
        => HashCode.Combine(ActorId, OrderId);

    public override string ToString() => $"{ActorId}:{OrderId}";
}

/// <summary>One queued or active trap. The stream index is the one-shot identity.</summary>
public sealed class ApLedgerTrap
{
    [JsonPropertyName("streamIndex")]
    public int StreamIndex { get; set; }

    [JsonPropertyName("trapId")]
    public string TrapId { get; set; } = string.Empty;

    [JsonPropertyName("tier")]
    public string Tier { get; set; } = string.Empty;

    [JsonPropertyName("state")]
    public string State { get; set; } = "pending";

    /// <summary>Game debuff id once #79 applies the trap.</summary>
    [JsonPropertyName("buffId")]
    public int? BuffId { get; set; }

    /// <summary>Remaining-rooms/run-scoped expiry owned by #79.</summary>
    [JsonPropertyName("expiresAt")]
    public int? ExpiresAt { get; set; }

    [JsonPropertyName("severity")]
    public int? Severity { get; set; }

    /// <summary>Player-facing name cached from the mod catalog for diagnostics/toasts.</summary>
    [JsonPropertyName("display")]
    public string Display { get; set; } = string.Empty;

    internal void Normalize()
    {
        TrapId ??= string.Empty;
        Tier ??= string.Empty;
        State ??= "pending";
        Display ??= string.Empty;
        Severity = Severity is null ? null : Math.Clamp(Severity.Value, 1, 3);
        if (ExpiresAt is < 0)
            ExpiresAt = 0;
    }

    public override string ToString() => $"{TrapId}@{StreamIndex}({State})";
}

/// <summary>
/// The per-run zone 1–4 boss route (#186). The route is computed once at session start
/// from the game's own deterministic sequence; it is not a location or an item.
/// </summary>
public sealed class ApLedgerBossRoute
{
    /// <summary>
    /// Mod-owned run key (<c>run-&lt;timestamp&gt;-&lt;actor&gt;-&lt;random&gt;</c>, #186). The game has no
    /// stable cross-restart run identity: <c>baseInfo.seed</c> is 0 for single-player and
    /// <c>baseInfo.beginTimestamp</c> is rewritten on load and after every room (discovery 40).
    /// </summary>
    [JsonPropertyName("runId")]
    public string RunId { get; set; } = string.Empty;

    [JsonPropertyName("actorId")]
    public int ActorId { get; set; }

    [JsonPropertyName("dungeonId")]
    public int DungeonId { get; set; }

    [JsonPropertyName("modeId")]
    public int ModeId { get; set; }

    /// <summary>The dungeon seed the route was computed from (0 when the build omits it).</summary>
    [JsonPropertyName("seed")]
    public long Seed { get; set; }

    [JsonPropertyName("entries")]
    public List<ApLedgerBossRouteEntry> Entries { get; set; } = new();

    internal void Normalize()
    {
        RunId ??= string.Empty;
        Entries ??= new List<ApLedgerBossRouteEntry>();
        Entries.RemoveAll(entry => entry == null);
        foreach (var entry in Entries)
            entry.Normalize();
    }

    public override string ToString() => $"route:{RunId}({Entries.Count})";
}

/// <summary>One pinned boss room: zone, stage index, room type and theme.</summary>
public sealed class ApLedgerBossRouteEntry
{
    [JsonPropertyName("phase")]
    public int Phase { get; set; }

    [JsonPropertyName("stageIndex")]
    public int StageIndex { get; set; }

    [JsonPropertyName("roomType")]
    public int RoomType { get; set; }

    [JsonPropertyName("theme")]
    public int Theme { get; set; }

    [JsonPropertyName("stageIdx")]
    public string StageIdx { get; set; } = string.Empty;

    [JsonPropertyName("bossId")]
    public int BossId { get; set; }

    /// <summary>Game-provided localized boss name for the F2 tab.</summary>
    [JsonPropertyName("name")]
    public string Name { get; set; } = string.Empty;

    internal void Normalize()
    {
        StageIdx ??= string.Empty;
        Name ??= string.Empty;
        Phase = Math.Clamp(Phase, 0, 6);
        StageIndex = Math.Clamp(StageIndex, 0, 64);
        Theme = Math.Max(0, Theme);
        BossId = Math.Max(0, BossId);
    }

    public override string ToString() => $"z{Phase}/s{StageIndex}/{StageIdx}#{BossId}";
}

/// <summary>One queued filler receipt. It is consumed at a run boundary by #80.</summary>
public sealed class ApLedgerFiller
{
    [JsonPropertyName("streamIndex")]
    public int StreamIndex { get; set; }

    /// <summary><c>ep</c>, <c>heal</c>, <c>ap</c> or <c>frag</c>.</summary>
    [JsonPropertyName("kind")]
    public string Kind { get; set; } = string.Empty;

    [JsonPropertyName("amount")]
    public int Amount { get; set; } = 1;

    [JsonPropertyName("state")]
    public string State { get; set; } = "buffered";

    internal void Normalize()
    {
        Kind ??= string.Empty;
        State ??= "buffered";
        if (Amount < 1)
            Amount = 1;
    }

    public override string ToString() => $"{Kind}@{StreamIndex}({Amount})";
}

/// <summary>
/// Permanent received EP/Repair Kit counts (#165). They are AP ledger counters, not the
/// live game balance: every session start grants the whole amount again and the counts
/// are never decremented.
/// </summary>
public sealed class ApLedgerFillerReceived
{
    [JsonPropertyName("ep")]
    public int ExchangePoints { get; set; }

    [JsonPropertyName("heal")]
    public int RepairKits { get; set; }

    internal void Normalize()
    {
        ExchangePoints = Math.Max(0, ExchangePoints);
        RepairKits = Math.Max(0, RepairKits);
    }
}

/// <summary>
/// Diagnostic filler balances: EP/Repair Kit are the permanent received counts (#165),
/// AP/Fragmented Mind are the pending lobby receipts (#80).
/// </summary>
public sealed class ApLedgerFillerBalances
{
    [JsonPropertyName("ep")]
    public int ExchangePoints { get; set; }

    [JsonPropertyName("heal")]
    public int RepairKits { get; set; }

    /// <summary>Ability Points (<c>EResourceType.Currency</c> id 1).</summary>
    [JsonPropertyName("ap")]
    public int AbilityPoints { get; set; }

    /// <summary>Fragmented Mind (<c>EResourceType.ConsciousCrystalFrag</c>).</summary>
    [JsonPropertyName("frag")]
    public int Fragments { get; set; }

    internal void Normalize()
    {
        ExchangePoints = Math.Max(0, ExchangePoints);
        RepairKits = Math.Max(0, RepairKits);
        AbilityPoints = Math.Max(0, AbilityPoints);
        Fragments = Math.Max(0, Fragments);
    }
}

/// <summary>One clear event waiting for the goal-filter decision (#149).</summary>
public sealed class ApLedgerGoalClear
{
    [JsonPropertyName("actorId")]
    public int ActorId { get; set; }

    [JsonPropertyName("modeId")]
    public int ModeId { get; set; }

    /// <summary>The run's baked Entropy total (0..100).</summary>
    [JsonPropertyName("heat")]
    public int Heat { get; set; }

    /// <summary>A run identity that survives a reload; empty when the game exposes none.</summary>
    [JsonPropertyName("runId")]
    public string RunId { get; set; } = string.Empty;

    /// <summary>
    /// True when the completion is a replay of an already-recorded clear. It keeps the
    /// historical JSON name; the watcher passes the replay decision, not the raw poll
    /// flag (#149 follow-up).
    /// </summary>
    [JsonPropertyName("adopted")]
    public bool Adopted { get; set; }

    public override string ToString()
        => $"actor={ActorId} mode={ModeId} heat={Heat} " +
           $"run={(string.IsNullOrEmpty(RunId) ? "-" : RunId)} replay={Adopted}";
}

/// <summary>One item id the catalog could not map; the cursor stops before it (#74).</summary>
public sealed class ApLedgerUnmappedItem
{
    [JsonPropertyName("itemId")]
    public long ItemId { get; set; }

    [JsonPropertyName("name")]
    public string Name { get; set; } = string.Empty;

    [JsonPropertyName("firstIndex")]
    public int FirstStreamIndex { get; set; }

    [JsonPropertyName("count")]
    public int Count { get; set; } = 1;

    internal void Normalize()
    {
        Name ??= string.Empty;
        if (Count < 1)
            Count = 1;
    }

    public override string ToString() => $"{ItemId}@{FirstStreamIndex}x{Count}";
}
