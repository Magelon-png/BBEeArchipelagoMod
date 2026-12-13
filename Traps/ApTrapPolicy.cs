using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace BbEeArchipelagoMod.Traps;

/// <summary>One trap receipt waiting for a safe room boundary.</summary>
public sealed class ApTrapPending
{
    public int StreamIndex { get; set; }
    public string TrapId { get; set; } = string.Empty;
    public string Tier { get; set; } = string.Empty;

    [JsonIgnore]
    public ApTrapTier ParsedTier => ApTrapCatalog.ParseTier(Tier);
}

/// <summary>One AP-owned debuff currently injected in the run model.</summary>
public sealed class ApTrapActive
{
    public int StreamIndex { get; set; }
    public string TrapId { get; set; } = string.Empty;
    public string Tier { get; set; } = string.Empty;
    public int BuffId { get; set; }
    public int ExpiresAt { get; set; }
    public int Severity { get; set; }
    public string Display { get; set; } = string.Empty;

    [JsonIgnore]
    public ApTrapTier ParsedTier => ApTrapCatalog.ParseTier(Tier);
}

/// <summary>One UI notification produced by a trap decision.</summary>
public sealed class ApTrapNotice
{
    public string Kind { get; set; } = string.Empty;
    public string Trap { get; set; } = string.Empty;
    public string Display { get; set; } = string.Empty;
    public string Tier { get; set; } = string.Empty;
    public int Rooms { get; set; }
    public int BuffId { get; set; }

    /// <summary>Debuffs applied by one aggregated burst notice (#159); 1 otherwise.</summary>
    public int Count { get; set; } = 1;

    public string Message { get; set; } = string.Empty;
}

/// <summary>Pure decision returned to <c>js/bbee_traps.js</c>.</summary>
public sealed class ApTrapDecision
{
    public bool Ok { get; set; }
    public string Event { get; set; } = string.Empty;
    public string Action { get; set; } = string.Empty;
    public int RoomCounter { get; set; }
    public string LastRoomKey { get; set; } = string.Empty;
    public List<ApTrapActive> Active { get; set; } = new();
    public List<int> Consumed { get; set; } = new();
    public List<int> RemoveBuffIds { get; set; } = new();
    public List<ApTrapActive> Add { get; set; } = new();
    public List<ApTrapNotice> Notices { get; set; } = new();
    public List<string> Errors { get; set; } = new();
}

/// <summary>
/// Pure trap lifecycle rules (#79). C# owns the ledger, selection and safety budget; the
/// JavaScript wrapper applies the returned add/remove operations inside the game's
/// room-finish path and commits the resulting state with <c>TrapCommit</c>.
///
/// Short and burst traps expire after five room finishes (a burst receipt applies one to
/// five distinct debuffs that all share the same budget), zone traps when the phase
/// changes and run traps at <c>runEnd</c>. There is no active-count or severity budget;
/// duplicate buff ids are excluded from the same receipt instead of merging.
/// </summary>
public static class ApTrapPolicy
{
    public const int ShortRooms = 5;

    /// <summary>Maximum distinct debuffs one burst receipt applies (#159).</summary>
    public const int BurstMaxCount = 5;

    /// <summary>
    /// Per-room/per-phase RNG mix factors. They are arbitrary odd multipliers whose only
    /// job is to keep the stream for a seed distinct across rooms and phases; the result is
    /// not a game balance value, so changing them reshuffles which debuff a receipt picks.
    /// </summary>
    private const int SeedRoomFactor = 397;
    private const int SeedPhaseFactor = 31;

    /// <summary>
    /// Severity budget by duration (discovery 23 §6.2 / reference 79): short and burst
    /// receipts may draw any catalog severity (1..3); zone and run receipts, which live
    /// longer, stop at severity 2. The JS mirror uses the same values; `JsParityTests`
    /// keeps the two tables in sync.
    /// </summary>
    public const int ShortAndBurstMaxSeverity = 3;
    public const int ZoneAndRunMaxSeverity = 2;

    /// <summary>
    /// Native <c>BuffRound.effectRound</c> value written by <c>js/bbee_traps.js</c>: high
    /// enough that the game never expires the row by rounds; the C# room/phase budget is
    /// the only expiry. Kept here so the JS/C# contract has one named value.
    /// </summary>
    public const int EffectRoundNeverExpires = 999;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    public static string Evaluate(string? requestJson, ApTrapCatalog? catalog)
    {
        ApTrapDecision decision;
        try
        {
            decision = EvaluateRequest(requestJson, catalog);
        }
        catch (Exception exception)
        {
            decision = new ApTrapDecision
            {
                Ok = false,
                Action = "failed",
                Errors = { $"{exception.GetType().Name}: {exception.Message}" }
            };
        }

        return JsonSerializer.Serialize(decision, JsonOptions);
    }

    public static ApTrapDecision EvaluateRequest(string? requestJson, ApTrapCatalog? catalog)
    {
        if (catalog == null)
        {
            return new ApTrapDecision
            {
                Ok = false,
                Action = "no-catalog",
                Errors = { "the trap catalog is unavailable" }
            };
        }

        using var document = JsonDocument.Parse(string.IsNullOrWhiteSpace(requestJson) ? "{}" : requestJson);
        var root = document.RootElement;

        var eventName = ReadString(root, "event");
        var decision = new ApTrapDecision
        {
            Ok = true,
            Event = eventName,
            RoomCounter = Math.Max(0, ReadInt(root, "roomCounter")),
            LastRoomKey = ReadString(root, "lastRoomKey")
        };

        if (!ReadBool(root, "enabled"))
        {
            decision.Action = "disabled";
            return decision;
        }

        ReadState(root, out var pending, out var active, out var validBuffIds, out var hasValidBuffIds, out var foreignBuffIds, out var seed);
        decision.Active = active.ToList();

        var run = root.TryGetProperty("run", out var runElement) && runElement.ValueKind == JsonValueKind.Object
            ? runElement
            : default;
        var inRun = run.ValueKind == JsonValueKind.Object && ReadBool(run, "inRun");
        var battleClass = ReadString(run, "battleClass");
        var phaseIndex = ReadInt(run, "phaseIndex");
        var stageIndex = ReadInt(run, "stageIndex");
        var finished = ReadBool(run, "finished");

        if (string.Equals(eventName, "runEnd", StringComparison.Ordinal))
        {
            decision.Active.Clear();
            decision.RoomCounter = 0;
            decision.LastRoomKey = string.Empty;
            decision.Action = "run end: active traps cleared";
            return decision;
        }

        if (!inRun
            || (!string.IsNullOrEmpty(battleClass)
                && !string.Equals(battleClass, "BattleBreed", StringComparison.Ordinal)))
        {
            decision.Action = "waiting for an individual Breed run";
            return decision;
        }

        // A catalog entry can be disabled after a safety finding (for example, an effect
        // that spawns extra enemy actors and can block room completion). Remove it from
        // the model on the next safe boundary and clear it from the ledger.
        ExpireDisabled(decision, catalog);

        if (string.Equals(eventName, "stageInit", StringComparison.Ordinal))
        {
            // Remove a zone trap before the new phase's native applySanBuffs() runs, so
            // it cannot leak one room into the next zone.
            decision.Active = Expire(
                decision.Active,
                0,
                phaseIndex,
                includeShort: false,
                out var removedAtStage);
            foreach (var trap in removedAtStage)
                decision.RemoveBuffIds.Add(trap.BuffId);
            AddExpiredNotices(decision.Notices, removedAtStage);

            decision.Action = removedAtStage.Count == 0
                ? "stage init: no expired trap"
                : $"stage init: expired {removedAtStage.Count} trap(s)";
            return decision;
        }

        if (!string.Equals(eventName, "roomFinish", StringComparison.Ordinal))
        {
            decision.Action = "ignored event " + (eventName.Length == 0 ? "<none>" : eventName);
            return decision;
        }

        if (finished)
        {
            decision.Action = "run finished: no new trap";
            return decision;
        }

        var roomKey = BuildRoomKey(phaseIndex, stageIndex);
        if (!string.Equals(roomKey, decision.LastRoomKey, StringComparison.Ordinal))
        {
            decision.RoomCounter += 1;
            decision.LastRoomKey = roomKey;
        }

        // Expire with the freshly incremented room counter (the fifth room finish).
        decision.Active = Expire(
            decision.Active,
            decision.RoomCounter,
            phaseIndex,
            includeShort: true,
            out var removedActive);
        foreach (var trap in removedActive)
        {
            if (!decision.RemoveBuffIds.Contains(trap.BuffId))
                decision.RemoveBuffIds.Add(trap.BuffId);
        }
        AddExpiredNotices(decision.Notices, removedActive);

        var applied = TryApplyPending(
            decision,
            pending,
            validBuffIds,
            hasValidBuffIds,
            foreignBuffIds,
            catalog,
            phaseIndex,
            seed);
        decision.Action = applied == 0
            ? $"room {decision.RoomCounter}: no trap applied"
            : $"room {decision.RoomCounter}: applied {applied} trap(s)";
        return decision;
    }

    public static string PlanSignature(
        bool enabled,
        int roomCounter,
        string? lastRoomKey,
        IEnumerable<ApTrapPending>? pending,
        IEnumerable<ApTrapActive>? active)
    {
        if (!enabled)
            return "disabled";

        var pendingText = (pending ?? Array.Empty<ApTrapPending>())
            .OrderBy(trap => trap.StreamIndex)
            .Select(trap => $"{trap.StreamIndex}:{trap.Tier}");
        var activeText = (active ?? Array.Empty<ApTrapActive>())
            .OrderBy(trap => trap.StreamIndex)
            .Select(trap => $"{trap.StreamIndex}:{trap.BuffId}:{trap.Tier}:{trap.ExpiresAt}:{trap.Severity}");

        return $"traps:r{roomCounter}:k{lastRoomKey ?? string.Empty}:" +
               $"p[{string.Join(",", pendingText)}]:a[{string.Join(",", activeText)}]";
    }

    private static int TryApplyPending(
        ApTrapDecision decision,
        IReadOnlyList<ApTrapPending> pending,
        IReadOnlySet<int> validBuffIds,
        bool hasValidBuffIds,
        IReadOnlySet<int> foreignBuffIds,
        ApTrapCatalog catalog,
        int phaseIndex,
        int seed)
    {
        if (pending.Count == 0)
            return 0;

        var random = new Random(
            unchecked(seed
                      ^ (decision.RoomCounter * SeedRoomFactor)
                      ^ (phaseIndex * SeedPhaseFactor)));
        var applied = 0;

        foreach (var receipt in pending.OrderBy(trap => trap.StreamIndex))
        {
            var tier = receipt.ParsedTier;
            if (tier == ApTrapTier.None)
            {
                decision.Consumed.Add(receipt.StreamIndex);
                decision.Errors.Add($"pending trap {receipt.StreamIndex} has an unknown tier '{receipt.Tier}'");
                continue;
            }

            var cap = tier is ApTrapTier.Short or ApTrapTier.Burst
                ? ShortAndBurstMaxSeverity
                : ZoneAndRunMaxSeverity;
            var candidates = catalog.Traps
                .Where(trap => !trap.Disabled)
                .Where(trap => trap.Severity <= cap && trap.Allows(tier))
                .Where(trap => hasValidBuffIds && validBuffIds.Contains(trap.BuffId)
                               || !hasValidBuffIds)
                .ToList();

            if (candidates.Count == 0)
            {
                decision.Errors.Add(
                    $"pending trap {receipt.StreamIndex} ({receipt.Tier}) has no validated pool-1 debuff");
                continue;
            }

            // A duplicate effect is rerolled: only buffs that are not already active are
            // eligible. If every usable buff is active (or excluded by a foreign model
            // row), the receipt stays queued instead of merging or rerolling forever.
            var activeBuffIds = new HashSet<int>(decision.Active.Select(trap => trap.BuffId));
            var eligible = candidates
                .Where(candidate => !activeBuffIds.Contains(candidate.BuffId))
                .Where(candidate => !foreignBuffIds.Contains(candidate.BuffId))
                .ToList();

            if (eligible.Count == 0)
            {
                decision.Errors.Add(
                    $"pending trap {receipt.StreamIndex} ({receipt.Tier}) has no fresh debuff " +
                    "(all usable effects are already active or excluded)");
                continue;
            }

            if (tier == ApTrapTier.Burst)
            {
                // #159: one receipt applies a uniformly random 1..5 distinct debuffs, all
                // sharing the short five-room budget. Fewer than N fresh debuffs means the
                // available count is applied and the receipt is still consumed.
                var take = Math.Min(random.Next(1, BurstMaxCount + 1), eligible.Count);
                var expiresAt = decision.RoomCounter + ShortRooms;
                foreach (var picked in PickDistinct(eligible, take, random))
                {
                    var burst = new ApTrapActive
                    {
                        StreamIndex = receipt.StreamIndex,
                        TrapId = picked.Id,
                        Tier = ApTrapCatalog.TierName(tier),
                        BuffId = picked.BuffId,
                        ExpiresAt = expiresAt,
                        Severity = picked.Severity,
                        Display = picked.Display
                    };
                    decision.Active.Add(burst);
                    decision.Add.Add(burst);
                }

                decision.Notices.Add(BurstNotice(take));
                decision.Consumed.Add(receipt.StreamIndex);
                applied++;
                continue;
            }

            var choice = eligible[random.Next(eligible.Count)];
            var active = new ApTrapActive
            {
                StreamIndex = receipt.StreamIndex,
                TrapId = choice.Id,
                Tier = ApTrapCatalog.TierName(tier),
                BuffId = choice.BuffId,
                ExpiresAt = tier switch
                {
                    ApTrapTier.Short => decision.RoomCounter + ShortRooms,
                    ApTrapTier.Zone => phaseIndex,
                    _ => 0
                },
                Severity = choice.Severity,
                Display = choice.Display
            };
            decision.Active.Add(active);
            decision.Add.Add(active);
            decision.Notices.Add(AppliedNotice(choice, tier));

            decision.Consumed.Add(receipt.StreamIndex);
            applied++;
        }

        return applied;
    }

    /// <summary>Draws <paramref name="count"/> distinct candidates without replacement.</summary>
    private static List<ApTrapDefinition> PickDistinct(
        IReadOnlyList<ApTrapDefinition> eligible,
        int count,
        Random random)
    {
        var pool = new List<ApTrapDefinition>(eligible);
        var picked = new List<ApTrapDefinition>(count);
        for (var index = 0; index < count && pool.Count > 0; index++)
        {
            var pick = random.Next(pool.Count);
            picked.Add(pool[pick]);
            pool.RemoveAt(pick);
        }

        return picked;
    }

    private static void ExpireDisabled(ApTrapDecision decision, ApTrapCatalog catalog)
    {
        var kept = new List<ApTrapActive>(decision.Active.Count);
        foreach (var trap in decision.Active)
        {
            if (catalog.TryGet(trap.TrapId, out var definition) && definition.Disabled)
            {
                decision.RemoveBuffIds.Add(trap.BuffId);
                decision.Notices.Add(ExpiredNotice(trap));
                continue;
            }

            kept.Add(trap);
        }

        decision.Active = kept;
    }

    private static List<ApTrapActive> Expire(
        IReadOnlyList<ApTrapActive> active,
        int roomCounter,
        int phaseIndex,
        bool includeShort,
        out List<ApTrapActive> removed)
    {
        var kept = new List<ApTrapActive>(active.Count);
        removed = new List<ApTrapActive>();

        foreach (var trap in active)
        {
            var expired = trap.ParsedTier switch
            {
                ApTrapTier.Short => includeShort && trap.ExpiresAt > 0 && roomCounter >= trap.ExpiresAt,
                ApTrapTier.Burst => includeShort && trap.ExpiresAt > 0 && roomCounter >= trap.ExpiresAt,
                ApTrapTier.Zone => phaseIndex > 0 && trap.ExpiresAt != phaseIndex,
                _ => false
            };

            if (expired)
                removed.Add(trap);
            else
                kept.Add(trap);
        }

        return kept;
    }

    private static ApTrapNotice AppliedNotice(ApTrapDefinition definition, ApTrapTier tier)
    {
        var rooms = tier is ApTrapTier.Short or ApTrapTier.Burst ? ShortRooms : 0;
        return new ApTrapNotice
        {
            Kind = "applied",
            Trap = definition.Display,
            Display = definition.Display,
            Tier = ApTrapCatalog.TierName(tier),
            Rooms = rooms,
            BuffId = definition.BuffId,
            Count = 1,
            Message = FormatMessage(definition, tier)
        };
    }

    /// <summary>One aggregated notice for a whole burst receipt (#159).</summary>
    private static ApTrapNotice BurstNotice(int count)
    {
        var noun = count == 1 ? "debuff" : "debuffs";
        return new ApTrapNotice
        {
            Kind = "applied",
            Trap = "Trap: Debuff Burst",
            Display = "Debuff Burst",
            Tier = ApTrapCatalog.TierName(ApTrapTier.Burst),
            Rooms = ShortRooms,
            BuffId = 0,
            Count = count,
            Message = $"Trap: Debuff Burst - {count} {noun} for {ShortRooms} rooms."
        };
    }

    private static ApTrapNotice ExpiredNotice(ApTrapActive trap)
    {
        var display = string.IsNullOrEmpty(trap.Display) ? trap.TrapId : trap.Display;
        return new ApTrapNotice
        {
            Kind = "expired",
            Trap = display,
            Display = display,
            Tier = trap.Tier,
            Rooms = 0,
            BuffId = trap.BuffId,
            Message = "Trap expired: " + display
        };
    }

    /// <summary>The player-facing trap name of a tier, mirroring the applied notices.</summary>
    private static (string Trap, string Display) TierDisplayName(ApTrapTier tier)
        => tier switch
        {
            ApTrapTier.Short => ("Trap: Short Debuff", "Short Debuff"),
            ApTrapTier.Burst => ("Trap: Debuff Burst", "Debuff Burst"),
            ApTrapTier.Zone => ("Trap: Zone Debuff", "Zone Debuff"),
            ApTrapTier.Run => ("Trap: Run Debuff", "Run Debuff"),
            _ => (string.Empty, string.Empty)
        };

    /// <summary>
    /// One notice per expiring tier group (#159 follow-up): a burst receipt applies several
    /// debuffs at once and they expire together as one aggregated toast, not one per row.
    /// A single row keeps the historical per-debuff notice.
    /// </summary>
    private static void AddExpiredNotices(List<ApTrapNotice> notices, IReadOnlyList<ApTrapActive> removed)
    {
        foreach (var group in removed.GroupBy(trap => trap.ParsedTier))
        {
            var count = group.Count();
            if (count == 1)
            {
                notices.Add(ExpiredNotice(group.First()));
                continue;
            }

            var (trapName, display) = TierDisplayName(group.Key);
            if (trapName.Length == 0)
                trapName = display = $"{group.Count()} active trap(s)";
            notices.Add(new ApTrapNotice
            {
                Kind = "expired",
                Trap = trapName,
                Display = display,
                Tier = ApTrapCatalog.TierName(group.Key),
                Rooms = 0,
                BuffId = 0,
                Count = count,
                Message = $"Trap expired: {trapName} - {count} debuffs"
            });
        }
    }

    public static string FormatMessage(ApTrapDefinition definition, ApTrapTier tier)
        => definition.Message.Replace("{duration}", ApTrapCatalog.DurationText(tier), StringComparison.Ordinal);

    private static string BuildRoomKey(int phaseIndex, int stageIndex)
        => phaseIndex.ToString(CultureInfo.InvariantCulture) + ":" +
           stageIndex.ToString(CultureInfo.InvariantCulture);

    private static void ReadState(
        JsonElement root,
        out IReadOnlyList<ApTrapPending> pending,
        out IReadOnlyList<ApTrapActive> active,
        out IReadOnlySet<int> validBuffIds,
        out bool hasValidBuffIds,
        out IReadOnlySet<int> foreignBuffIds,
        out int seed)
    {
        var pendingList = new List<ApTrapPending>();
        if (root.TryGetProperty("pending", out var pendingElement)
            && pendingElement.ValueKind == JsonValueKind.Array)
        {
            foreach (var element in pendingElement.EnumerateArray())
            {
                pendingList.Add(new ApTrapPending
                {
                    StreamIndex = ReadInt(element, "streamIndex"),
                    TrapId = ReadString(element, "trapId"),
                    Tier = ReadString(element, "tier")
                });
            }
        }

        var activeList = new List<ApTrapActive>();
        if (root.TryGetProperty("active", out var activeElement)
            && activeElement.ValueKind == JsonValueKind.Array)
        {
            foreach (var element in activeElement.EnumerateArray())
            {
                activeList.Add(new ApTrapActive
                {
                    StreamIndex = ReadInt(element, "streamIndex"),
                    TrapId = ReadString(element, "trapId"),
                    Tier = ReadString(element, "tier"),
                    BuffId = ReadInt(element, "buffId"),
                    ExpiresAt = ReadInt(element, "expiresAt"),
                    Severity = ReadInt(element, "severity"),
                    Display = ReadString(element, "display")
                });
            }
        }

        var validElement = default(JsonElement);
        hasValidBuffIds = root.TryGetProperty("validBuffIds", out validElement)
                          && validElement.ValueKind == JsonValueKind.Array;
        validBuffIds = ReadIntSet(validElement);

        var foreignElement = default(JsonElement);
        root.TryGetProperty("foreignBuffIds", out foreignElement);
        foreignBuffIds = ReadIntSet(foreignElement);
        seed = ReadInt(root, "seed");

        pending = pendingList;
        active = activeList;
    }

    private static IReadOnlySet<int> ReadIntSet(JsonElement element)
    {
        var result = new HashSet<int>();
        if (element.ValueKind != JsonValueKind.Array)
            return result;

        foreach (var item in element.EnumerateArray())
        {
            if (item.ValueKind == JsonValueKind.Number && item.TryGetInt32(out var value) && value > 0)
                result.Add(value);
        }

        return result;
    }

    private static bool ReadBool(JsonElement root, string property)
        => root.ValueKind == JsonValueKind.Object
           && root.TryGetProperty(property, out var value)
           && value.ValueKind == JsonValueKind.True;

    private static int ReadInt(JsonElement root, string property)
        => root.ValueKind == JsonValueKind.Object
           && root.TryGetProperty(property, out var value)
           && value.ValueKind == JsonValueKind.Number
           && value.TryGetInt32(out var number)
            ? number
            : 0;

    private static string ReadString(JsonElement root, string property)
        => root.ValueKind == JsonValueKind.Object
           && root.TryGetProperty(property, out var value)
           && value.ValueKind == JsonValueKind.String
            ? value.GetString() ?? string.Empty
            : string.Empty;
}
