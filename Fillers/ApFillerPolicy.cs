using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using BbEeArchipelagoMod.Client;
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

/// <summary>One buffered lobby filler receipt pushed to the JS module.</summary>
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

    /// <summary>How many received copies or ledger receipts this effect covers.</summary>
    public int Charges { get; set; }

    /// <summary>
    /// Total resource amount for <c>ep</c>/<c>ap</c>/<c>frag</c>. A Repair Kit is one
    /// usable run healing-flask charge (<c>1</c>) per <see cref="Charges"/>; the JS caps
    /// the grant at the native flask maximum.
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

/// <summary>Permanent EP/Repair Kit counts found in an applied stream prefix (#165).</summary>
public readonly record struct ApFillerReceivedCount(int ExchangePoints, int RepairKits);

/// <summary>
/// Pure filler application rules (#80/#165).
///
/// <list type="bullet">
/// <item><c>runStart</c> (the first room of a new individual Mind Training session):
/// grants the permanent received EP (<c>ep × 200</c>) and Repair Kit
/// (<c>min(heal, native flask capacity)</c>) amounts. Nothing is consumed. A restored
/// session is skipped because its persisted run state already contains the grant.</item>
/// <item><c>meta</c> (safe lobby tick): every pending AP/Fragmented Mind receipt. These
/// stay one-shot save-level currencies and are never consumed mid-run.</item>
/// </list>
///
/// The JS module mirrors the table when the injected bridge is unreachable (the same
/// environment limitation as #75/#79). The C# ledger only removes the stream indexes the
/// JS reports as applied; permanent counts are never decremented.
/// </summary>
public static class ApFillerPolicy
{
    public const string RunStartBoundary = "runStart";
    public const string MetaBoundary = "meta";

    /// <summary>
    /// Counts the permanent EP/Repair Kit receipts in the first <paramref name="count"/>
    /// items of an applied stream prefix (#165). The applier uses this once on a
    /// pre-#165 save; it never mutates game state.
    /// </summary>
    public static ApFillerReceivedCount CountReceivedInPrefix(
        IReadOnlyList<ApItemRecord> items,
        ApSlotData slotData,
        int count)
    {
        if (items == null || slotData == null)
            return new ApFillerReceivedCount(0, 0);

        var limit = Math.Clamp(count, 0, items.Count);
        var ep = 0;
        var heal = 0;
        for (var index = 0; index < limit; index++)
        {
            var item = items[index];
            if (!slotData.TryGetItemKey(item.ItemId, out var keyText)
                || !ApItemKey.TryParse(keyText, out var key)
                || key.Family != ApItemFamily.Filler)
            {
                continue;
            }

            if (key.FillerKind == ApItemKey.FillerExchangePoints)
                ep++;
            else if (key.FillerKind == ApItemKey.FillerRepairKit)
                heal++;
        }

        return new ApFillerReceivedCount(ep, heal);
    }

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

        if (string.Equals(boundary, RunStartBoundary, StringComparison.Ordinal))
        {
            var run = ReadObject(root, "run");
            var inRun = run.ValueKind == JsonValueKind.Object && ReadBool(run, "inRun");
            var battleClass = run.ValueKind == JsonValueKind.Object
                ? ReadString(run, "battleClass")
                : string.Empty;
            var finished = run.ValueKind == JsonValueKind.Object && ReadBool(run, "finished");
            var restored = run.ValueKind == JsonValueKind.Object && ReadBool(run, "restored");
            var granted = run.ValueKind == JsonValueKind.Object && ReadBool(run, "granted");

            if (!inRun || !string.Equals(battleClass, "BattleBreed", StringComparison.Ordinal))
            {
                decision.Action = "waiting for an individual Mind Training session";
                return decision;
            }

            if (finished)
            {
                decision.Action = "session finished: no filler applied";
                return decision;
            }

            if (restored)
            {
                decision.Action = "restored session: permanent filler grant skipped";
                return decision;
            }

            if (granted)
            {
                decision.Action = "permanent filler grant already applied";
                return decision;
            }

            var received = ReadObject(root, "received");
            var ep = received.ValueKind == JsonValueKind.Object ? ReadInt(received, "ep", 0) : 0;
            var heal = received.ValueKind == JsonValueKind.Object ? ReadInt(received, "heal", 0) : 0;

            AddPermanentEffect(
                decision,
                ApItemKey.FillerExchangePoints,
                ep,
                amounts.Ep,
                "ep at session start");
            AddPermanentEffect(
                decision,
                ApItemKey.FillerRepairKit,
                heal,
                1,
                "repair kits at session start");

            if (decision.Action.Length == 0)
                decision.Action = "no permanent filler received";
            return decision;
        }

        if (string.Equals(boundary, MetaBoundary, StringComparison.Ordinal))
        {
            var run = ReadObject(root, "run");
            var inRun = run.ValueKind == JsonValueKind.Object && ReadBool(run, "inRun");
            var lobby = ReadBool(root, "lobby");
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

    private static void AddPermanentEffect(
        ApFillerDecision decision,
        string kind,
        int charges,
        int perReceipt,
        string action)
    {
        var count = Math.Max(0, charges);
        if (count == 0)
            return;

        decision.Effects.Add(new ApFillerEffect
        {
            Kind = kind,
            Charges = count,
            Amount = CheckedAmount(count, perReceipt, decision)
        });

        decision.Action = decision.Action.Length == 0
            ? action
            : decision.Action + "; " + action;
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
