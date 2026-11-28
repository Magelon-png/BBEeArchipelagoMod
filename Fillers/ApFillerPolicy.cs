using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using BbEeArchipelagoMod.Items;

namespace BbEeArchipelagoMod.Fillers;

/// <summary>
/// Per-item effect amounts. They are pushed to <c>js/bbee_filler.js</c> in the
/// <c>filler.arm</c> payload so the JS never hardcodes a game balance value.
/// </summary>
public sealed class ApFillerAmounts
{
    /// <summary>Exchange Points granted per EP receipt.</summary>
    public int Ep { get; set; } = 200;

    /// <summary>Ability Points (<c>EResourceType.Currency</c> id 1) per AP receipt.</summary>
    public int Ap { get; set; } = 10000;

    /// <summary>Fragmented Mind (<c>EResourceType.ConsciousCrystalFrag</c>) per receipt.</summary>
    public int Frag { get; set; } = 2;
}

/// <summary>
/// The live V1 amounts, shared by the watcher (<c>filler.arm</c>) and the synchronous
/// <c>FillerPolicy</c> bridge so both paths use exactly the same numbers.
/// </summary>
public static class ApFillerAmountsShared
{
    public static ApFillerAmounts Current { get; } = new();
}

/// <summary>One buffered filler receipt pushed to the JS module.</summary>
public sealed class ApFillerPending
{
    public int StreamIndex { get; set; }
    public string Kind { get; set; } = string.Empty;
}

/// <summary>One ledger receipt the JS must remove after applying it.</summary>
public sealed class ApFillerConsumed
{
    public int StreamIndex { get; set; }
    public string Kind { get; set; } = string.Empty;
}

/// <summary>One game effect the JS applies in a single batch.</summary>
public sealed class ApFillerEffect
{
    public string Kind { get; set; } = string.Empty;

    /// <summary>How many ledger receipts this effect consumes.</summary>
    public int Charges { get; set; }

    /// <summary>
    /// Total resource amount for <c>ep</c>/<c>ap</c>/<c>frag</c>. A Repair Kit is one
    /// usable run healing-flask charge (<c>1</c>).
    /// </summary>
    public long Amount { get; set; }
}

/// <summary>Pure decision returned to <c>js/bbee_filler.js</c>.</summary>
public sealed class ApFillerDecision
{
    public bool Ok { get; set; }
    public string Boundary { get; set; } = string.Empty;
    public string Action { get; set; } = string.Empty;
    public List<ApFillerConsumed> Consumed { get; set; } = new();
    public List<ApFillerEffect> Effects { get; set; } = new();
    public List<string> Errors { get; set; } = new();
}

/// <summary>
/// Pure filler application rules (#80). The ledger queues one receipt per stream index;
/// this table decides which receipts may be consumed at a safe game boundary:
///
/// <list type="bullet">
/// <item><c>runLoad</c> (before the room player is created): one Repair Kit = +1 run
/// healing-flask charge, only while the flask count is below its maximum;</item>
/// <item><c>stageInit</c> (room-start postfix): every pending EP receipt, summed;</item>
/// <item><c>meta</c> (safe lobby tick): every pending AP/Fragmented Mind receipt (they are
/// save-level currencies, never consumed mid-run, and a run end does not clear them).</item>
/// </list>
///
/// The JS module mirrors the table when the injected bridge is unreachable (the same
/// environment limitation as #75/#79); a disagreement is harmless because the C# ledger
/// remains the authority and only removes the stream indexes the JS reports as applied.
/// </summary>
public static class ApFillerPolicy
{
    public const string RunLoadBoundary = "runLoad";
    public const string RunTickBoundary = "runTick";
    public const string StageInitBoundary = "stageInit";
    public const string MetaBoundary = "meta";

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    public static string Evaluate(string? requestJson, ApFillerAmounts? amounts)
    {
        ApFillerDecision decision;
        try
        {
            decision = EvaluateRequest(requestJson, amounts);
        }
        catch (Exception exception)
        {
            decision = new ApFillerDecision
            {
                Ok = false,
                Action = "failed",
                Errors = { $"{exception.GetType().Name}: {exception.Message}" }
            };
        }

        return JsonSerializer.Serialize(decision, JsonOptions);
    }

    public static ApFillerDecision EvaluateRequest(string? requestJson, ApFillerAmounts? amounts)
    {
        amounts ??= new ApFillerAmounts();

        using var document = JsonDocument.Parse(
            string.IsNullOrWhiteSpace(requestJson) ? "{}" : requestJson);
        var root = document.RootElement;

        var boundary = ReadString(root, "boundary");
        var decision = new ApFillerDecision
        {
            Ok = true,
            Boundary = boundary
        };

        ReadPending(root, out var pending);
        var run = ReadObject(root, "run");
        var inRun = run.ValueKind == JsonValueKind.Object && ReadBool(run, "inRun");
        var battleClass = run.ValueKind == JsonValueKind.Object ? ReadString(run, "battleClass") : string.Empty;
        var finished = run.ValueKind == JsonValueKind.Object && ReadBool(run, "finished");
        var lobby = ReadBool(root, "lobby");
        var flaskRemain = ReadInt(root, "flaskRemain", -1);
        var flaskMax = ReadInt(root, "flaskMax", -1);

        foreach (var receipt in pending)
        {
            if (!ApItemKey.IsKnownFillerKind(receipt.Kind))
            {
                decision.Consumed.Add(new ApFillerConsumed
                {
                    StreamIndex = receipt.StreamIndex,
                    Kind = receipt.Kind
                });
                decision.Errors.Add(
                    $"buffered filler {receipt.StreamIndex} has an unknown kind " +
                    $"'{receipt.Kind}'; the receipt is dropped");
            }
        }

        if (string.Equals(boundary, RunLoadBoundary, StringComparison.Ordinal))
        {
            if (!inRun || !string.Equals(battleClass, "BattleBreed", StringComparison.Ordinal))
            {
                decision.Action = "waiting for an individual Breed room load";
                return decision;
            }

            if (finished)
            {
                decision.Action = "run finished: no filler applied";
                return decision;
            }

            if (pending.Any(receipt => string.Equals(receipt.Kind, ApItemKey.FillerRepairKit, StringComparison.Ordinal)))
            {
                TryAddRepairKit(decision, pending, flaskRemain, flaskMax, "repair kit at room load");
            }
            else
            {
                decision.Action = "no Repair Kit pending";
            }

            return decision;
        }

        if (string.Equals(boundary, RunTickBoundary, StringComparison.Ordinal))
        {
            if (!inRun || !string.Equals(battleClass, "BattleBreed", StringComparison.Ordinal))
            {
                decision.Action = "waiting for an individual Breed run";
                return decision;
            }

            if (finished)
            {
                decision.Action = "run finished: no filler applied";
                return decision;
            }

            AddGroup(
                decision,
                pending,
                ApItemKey.FillerExchangePoints,
                amounts.Ep,
                "ep at run tick");
            TryAddRepairKit(decision, pending, flaskRemain, flaskMax, "repair kit at run tick");

            if (decision.Action.Length == 0)
                decision.Action = "no run filler pending";
            return decision;
        }

        if (string.Equals(boundary, StageInitBoundary, StringComparison.Ordinal))
        {
            if (!inRun || !string.Equals(battleClass, "BattleBreed", StringComparison.Ordinal))
            {
                decision.Action = "waiting for an individual Breed room start";
                return decision;
            }

            if (finished)
            {
                decision.Action = "run finished: no filler applied";
                return decision;
            }

            AddGroup(
                decision,
                pending,
                ApItemKey.FillerExchangePoints,
                amounts.Ep,
                "ep at room start");

            if (decision.Action.Length == 0)
                decision.Action = "no Exchange Points pending";
            return decision;
        }

        if (string.Equals(boundary, MetaBoundary, StringComparison.Ordinal))
        {
            if (!lobby || inRun)
            {
                decision.Action = "waiting for a safe lobby tick";
                return decision;
            }

            AddGroup(
                decision,
                pending,
                ApItemKey.FillerAbilityPoints,
                amounts.Ap,
                "ap at lobby");
            AddGroup(
                decision,
                pending,
                ApItemKey.FillerFragments,
                amounts.Frag,
                "frag at lobby");

            if (decision.Action.Length == 0)
                decision.Action = "no lobby meta filler pending";
            return decision;
        }

        decision.Ok = false;
        decision.Errors.Add($"unknown filler boundary '{boundary}'");
        decision.Action = "unknown boundary";
        return decision;
    }

    private static bool TryAddRepairKit(
        ApFillerDecision decision,
        IReadOnlyList<ApFillerPending> pending,
        int flaskRemain,
        int flaskMax,
        string action)
    {
        var heal = pending
            .Where(receipt => string.Equals(receipt.Kind, ApItemKey.FillerRepairKit, StringComparison.Ordinal))
            .OrderBy(receipt => receipt.StreamIndex)
            .FirstOrDefault();

        if (heal == null)
            return false;

        if (flaskRemain < 0 || flaskMax <= 0)
        {
            AppendAction(decision, "flask count unavailable: Repair Kit stays queued");
            return false;
        }

        if (flaskRemain >= flaskMax)
        {
            AppendAction(decision, "flasks are full: Repair Kit stays queued");
            return false;
        }

        decision.Consumed.Add(new ApFillerConsumed
        {
            StreamIndex = heal.StreamIndex,
            Kind = ApItemKey.FillerRepairKit
        });
        decision.Effects.Add(new ApFillerEffect
        {
            Kind = ApItemKey.FillerRepairKit,
            Charges = 1,
            Amount = 1
        });
        AppendAction(decision, action);
        return true;
    }

    private static void AppendAction(ApFillerDecision decision, string text)
    {
        decision.Action = decision.Action.Length == 0
            ? text
            : decision.Action + "; " + text;
    }

    private static void AddGroup(
        ApFillerDecision decision,
        IReadOnlyList<ApFillerPending> pending,
        string kind,
        int perReceipt,
        string action)
    {
        var receipts = pending
            .Where(receipt => string.Equals(receipt.Kind, kind, StringComparison.Ordinal))
            .OrderBy(receipt => receipt.StreamIndex)
            .ToList();

        if (receipts.Count == 0)
            return;

        foreach (var receipt in receipts)
        {
            decision.Consumed.Add(new ApFillerConsumed
            {
                StreamIndex = receipt.StreamIndex,
                Kind = kind
            });
        }

        decision.Effects.Add(new ApFillerEffect
        {
            Kind = kind,
            Charges = receipts.Count,
            Amount = CheckedAmount(receipts.Count, perReceipt, decision)
        });

        decision.Action = decision.Action.Length == 0
            ? action
            : decision.Action + "; " + action;
    }

    private static long CheckedAmount(int charges, int perReceipt, ApFillerDecision decision)
    {
        try
        {
            return checked((long)charges * Math.Max(0, perReceipt));
        }
        catch (OverflowException)
        {
            decision.Errors.Add(
                $"filler amount overflow ({charges} x {perReceipt}); the effect is clamped");
            return long.MaxValue / 4;
        }
    }

    private static void ReadPending(JsonElement root, out List<ApFillerPending> pending)
    {
        pending = new List<ApFillerPending>();
        if (!root.TryGetProperty("pending", out var element) || element.ValueKind != JsonValueKind.Array)
            return;

        foreach (var item in element.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.Object)
                continue;

            pending.Add(new ApFillerPending
            {
                StreamIndex = ReadInt(item, "streamIndex", -1),
                Kind = ReadString(item, "kind")
            });
        }

        pending = pending
            .Where(receipt => receipt.StreamIndex >= 0)
            .OrderBy(receipt => receipt.StreamIndex)
            .ToList();
    }

    private static JsonElement ReadObject(JsonElement root, string property)
        => root.ValueKind == JsonValueKind.Object
           && root.TryGetProperty(property, out var value)
           && value.ValueKind == JsonValueKind.Object
            ? value
            : default;

    private static bool ReadBool(JsonElement root, string property)
        => root.ValueKind == JsonValueKind.Object
           && root.TryGetProperty(property, out var value)
           && value.ValueKind == JsonValueKind.True;

    private static int ReadInt(JsonElement root, string property, int fallback = 0)
        => root.ValueKind == JsonValueKind.Object
           && root.TryGetProperty(property, out var value)
           && value.TryGetInt32(out var number)
            ? number
            : fallback;

    private static string ReadString(JsonElement root, string property)
        => root.ValueKind == JsonValueKind.Object
           && root.TryGetProperty(property, out var value)
           && value.ValueKind == JsonValueKind.String
            ? value.GetString() ?? string.Empty
            : string.Empty;
}
