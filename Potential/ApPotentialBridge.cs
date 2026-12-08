using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using BbEeArchipelagoMod.Runtime;

namespace BbEeArchipelagoMod.Potential;

/// <summary>One snapshot of the JS potential module (#76).</summary>
public sealed class ApPotentialSnapshot
{
    public bool Ok { get; init; }
    public bool Armed { get; init; }
    public bool Patched { get; init; }
    public string PatchParts { get; init; } = string.Empty;
    public string Mode { get; init; } = ApPotentialMode.AddToPool;
    public bool OfferClosed { get; init; }
    public int RawLines { get; init; }
    public int EffectiveLines { get; init; }
    public int ClosureExtra { get; init; }
    public int ConfRows { get; init; }
    public int OrderRows { get; init; }
    public int PoolRows { get; init; }
    public int LastActor { get; init; }
    public IReadOnlyList<int> LastOffer { get; init; } = Array.Empty<int>();
    public IReadOnlyList<int> LastOrders { get; init; } = Array.Empty<int>();
    public int LastFiltered { get; init; }
    public int DamageId { get; init; }
    public bool DamageLeaked { get; init; }
    public int DamageBlocked { get; init; }
    public int Offers { get; init; }
    public int EmptyOffers { get; init; }
    public int GeneratorCalls { get; init; }
    public int BreedCalls { get; init; }
    public int LastCallActor { get; init; }
    public bool LastCallFiltered { get; init; }
    public IReadOnlyList<string> GrantedLines { get; init; } = Array.Empty<string>();
    public int GrantedRows { get; init; }
    public int GrantedSkipped { get; init; }
    public int GrantRunUid { get; init; }
    public int GrantRunActor { get; init; }
    public IReadOnlyList<int> GrantActors { get; init; } = Array.Empty<int>();
    public IReadOnlyList<int> CompletedCombos { get; init; } = Array.Empty<int>();
    public string LastGrant { get; init; } = string.Empty;
    public int RecordCalls { get; init; }
    public string LastRecord { get; init; } = string.Empty;
    public int TriggerRefreshes { get; init; }
    public string LastTrigger { get; init; } = string.Empty;
    public int Errors { get; init; }
    public string LastError { get; init; } = string.Empty;
    public string LastAction { get; init; } = string.Empty;

    public string DiagnosticsKey
        => $"{Armed}|{Patched}|{RawLines}|{EffectiveLines}|{ClosureExtra}|{ConfRows}|{OrderRows}|" +
           $"{LastActor}|{string.Join(",", LastOffer)}|{LastFiltered}|{DamageId}|{DamageLeaked}|" +
           $"{DamageBlocked}|{Offers}|{EmptyOffers}|{GeneratorCalls}|{BreedCalls}|" +
           $"{LastCallActor}|{LastCallFiltered}|{Errors}|{LastError}|{LastAction}|" +
           $"{Mode}|{OfferClosed}|{string.Join(",", GrantedLines)}|{GrantedRows}|" +
           $"{GrantedSkipped}|{GrantRunUid}|{GrantRunActor}|{string.Join(",", GrantActors)}|{string.Join(",", CompletedCombos)}|" +
           $"{LastGrant}|{RecordCalls}|{LastRecord}|{TriggerRefreshes}|{LastTrigger}";

    public string Describe()
        => $"armed={Armed} patched={Patched} parts={(PatchParts.Length == 0 ? "none" : PatchParts)} " +
           $"mode={Mode} offerClosed={OfferClosed} " +
           $"lines=raw:{RawLines}/effective:{EffectiveLines} closureExtra={ClosureExtra} " +
           $"tables=conf:{ConfRows}/orders:{OrderRows}/pool:{PoolRows} " +
           $"lastActor={LastActor} offer={DescribeIds(LastOffer)} orders={DescribeIds(LastOrders)} " +
           $"filtered={LastFiltered} damage={DamageId} leaked={DamageLeaked} damageBlocks={DamageBlocked} " +
           $"offers={Offers} empty={EmptyOffers} " +
           $"granted=lines:{GrantedLines.Count}/rows:{GrantedRows}/skipped:{GrantedSkipped} " +
           $"run={GrantRunUid}/{GrantRunActor} actors={DescribeIds(GrantActors)} " +
           $"combos={DescribeIds(CompletedCombos)} " +
           $"lastGrant={(LastGrant.Length == 0 ? "none" : LastGrant)} " +
           $"record={RecordCalls}/{LastRecord} " +
           $"triggers={TriggerRefreshes}/{LastTrigger} " +
           $"calls=breed:{BreedCalls}/generator:{GeneratorCalls} " +
           $"lastCall={LastCallActor}/filtered:{LastCallFiltered} errors={Errors} " +
           $"lastAction={(LastAction.Length == 0 ? "none" : LastAction)} " +
           $"lastError={(LastError.Length == 0 ? "none" : LastError)}";

    private static string DescribeIds(IReadOnlyList<int> ids)
        => ids.Count == 0 ? "[]" : "[" + string.Join(",", ids) + "]";
}

/// <summary>
/// The save's ever-obtained potential history, mapped to AP order ids (#131). It is
/// history, never AP ownership (#90, discovery 23 §10); the progress screen uses it only
/// to flag a line that the save has but the slot never received.
/// </summary>
public sealed class ApPotentialHistory
{
    public bool Ok { get; init; }
    public string Reason { get; init; } = string.Empty;
    public string Source { get; init; } = string.Empty;
    public IReadOnlyDictionary<int, IReadOnlyCollection<int>> Orders { get; init; } =
        new Dictionary<int, IReadOnlyCollection<int>>();

    public static ApPotentialHistory Unavailable(string reason)
        => new() { Ok = false, Reason = string.IsNullOrEmpty(reason) ? "unavailable" : reason };
}

/// <summary>
/// C# wrapper around the <c>potential</c> module of <c>js/bbee_potential.js</c> (#76).
/// It pushes the ledger-owned line set into the server JS environment and reads the
/// offer diagnostics. The game override itself is JavaScript.
/// </summary>
public static class ApPotentialBridge
{
    private const int TimeoutMs = 1000;

    public static bool Arm(
        bool enabled,
        IReadOnlyCollection<ApPotentialLine> lines,
        string mode = ApPotentialMode.AddToPool)
    {
        var ordered = lines
            .Where(line => line.ActorId > 0 && line.OrderId > 0)
            .Distinct()
            .OrderBy(line => line.ActorId)
            .ThenBy(line => line.OrderId)
            .ToArray();

        var args = JsonSerializer.Serialize(new
        {
            enabled,
            mode = ApPotentialMode.Normalize(mode),
            lines = ordered.Select(line => new { actorId = line.ActorId, orderId = line.OrderId })
        });

        return TryCall("potential.arm", args, out var root, out _)
               && GetBool(root, "ok")
               && (!enabled || GetBool(root, "patched"));
    }

    public static ApPotentialSnapshot? State()
    {
        if (!TryCall("potential.state", "{}", out var root, out _) || !GetBool(root, "ok"))
            return null;

        return new ApPotentialSnapshot
        {
            Ok = true,
            Armed = GetBool(root, "armed"),
            Patched = GetBool(root, "patched"),
            PatchParts = GetString(root, "patchParts"),
            Mode = ApPotentialMode.Normalize(GetString(root, "mode")),
            OfferClosed = GetBool(root, "offerClosed"),
            RawLines = GetInt(root, "rawLines"),
            EffectiveLines = GetInt(root, "effectiveLines"),
            ClosureExtra = GetInt(root, "closureExtra"),
            ConfRows = GetInt(root, "confRows"),
            OrderRows = GetInt(root, "orderRows"),
            PoolRows = GetInt(root, "poolRows"),
            LastActor = GetInt(root, "lastActor"),
            LastOffer = GetIntArray(root, "lastOffer"),
            LastOrders = GetIntArray(root, "lastOrders"),
            LastFiltered = GetInt(root, "lastFiltered"),
            DamageId = GetInt(root, "damageId"),
            DamageLeaked = GetBool(root, "damageLeaked"),
            DamageBlocked = GetInt(root, "damageBlocked"),
            Offers = GetInt(root, "offers"),
            EmptyOffers = GetInt(root, "emptyOffers"),
            GeneratorCalls = GetInt(root, "generatorCalls"),
            BreedCalls = GetInt(root, "breedCalls"),
            LastCallActor = GetInt(root, "lastCallActor"),
            LastCallFiltered = GetBool(root, "lastCallFiltered"),
            GrantedLines = GetStringArray(root, "grantedLines"),
            GrantedRows = GetInt(root, "grantedRows"),
            GrantedSkipped = GetInt(root, "grantedSkipped"),
            GrantRunUid = GetInt(root, "grantRunUid"),
            GrantRunActor = GetInt(root, "grantRunActor"),
            GrantActors = GetIntArray(root, "grantActors"),
            CompletedCombos = GetIntArray(root, "completedCombos"),
            LastGrant = GetString(root, "lastGrant"),
            RecordCalls = GetInt(root, "recordCalls"),
            LastRecord = GetString(root, "lastRecord"),
            TriggerRefreshes = GetInt(root, "triggerRefreshes"),
            LastTrigger = GetString(root, "lastTrigger"),
            Errors = GetInt(root, "errors"),
            LastError = GetString(root, "lastError"),
            LastAction = GetString(root, "lastAction")
        };
    }

    /// <summary>
    /// Reads the save's per-actor potential history (#131). The JS module maps each
    /// stored potential row id to its <c>orderId</c> list, so the result is comparable
    /// with the ledger's <c>(actorId, orderId)</c> lines. Callers must throttle it:
    /// the progress screen reads this at 1 Hz and only while it is open.
    /// </summary>
    public static ApPotentialHistory ReadHistory()
    {
        if (!TryCall("potential.history", "{}", out var root, out var detail))
            return ApPotentialHistory.Unavailable(detail);

        if (!GetBool(root, "ok"))
        {
            return ApPotentialHistory.Unavailable(
                GetString(root, "reason") is { Length: > 0 } reason ? reason : detail);
        }

        var orders = new Dictionary<int, IReadOnlyCollection<int>>();
        if (root.ValueKind == JsonValueKind.Object
            && root.TryGetProperty("actors", out var actors)
            && actors.ValueKind == JsonValueKind.Array)
        {
            foreach (var actor in actors.EnumerateArray())
            {
                if (actor.ValueKind != JsonValueKind.Object
                    || !actor.TryGetProperty("actorId", out var actorIdElement)
                    || !actorIdElement.TryGetInt32(out var actorId)
                    || actorId <= 0)
                {
                    continue;
                }

                if (orders.ContainsKey(actorId))
                    continue;

                var values = actor.TryGetProperty("orders", out var ordersElement)
                    ? GetIntArray(ordersElement)
                    : Array.Empty<int>();

                if (values.Count > 0)
                    orders[actorId] = values;
            }
        }

        return new ApPotentialHistory
        {
            Ok = true,
            Source = GetString(root, "source"),
            Orders = orders
        };
    }

    private static bool TryCall(
        string method,
        string args,
        out JsonElement root,
        out string detail)
    {
        root = default;
        detail = string.Empty;

        var accepted = ApJsBridge.TryRequestAny(
            "module.invoke",
            BuildModuleRequest(method, args),
            payload => PayloadHasOk(payload),
            out var raw,
            out _,
            TimeoutMs);

        if (string.IsNullOrEmpty(raw))
        {
            detail = string.IsNullOrEmpty(ApJsBridge.BlockingError)
                ? "the JS potential module did not answer"
                : ApJsBridge.BlockingError;
            return false;
        }

        try
        {
            using var document = JsonDocument.Parse(raw);
            root = document.RootElement.Clone();
        }
        catch (JsonException exception)
        {
            detail = $"invalid potential-module JSON: {exception.Message}";
            return false;
        }

        if (!accepted && GetBool(root, "ok") == false)
        {
            detail = GetString(root, "reason");
            return true;
        }

        return accepted;
    }

    private static bool PayloadHasOk(string? payload)
    {
        if (string.IsNullOrEmpty(payload))
            return false;

        try
        {
            using var document = JsonDocument.Parse(payload);
            return GetBool(document.RootElement, "ok");
        }
        catch (JsonException)
        {
            return false;
        }
    }

    private static string BuildModuleRequest(string method, string args)
    {
        var parts = method.Split('.');
        var module = parts.Length == 2 ? parts[0] : "potential";
        var name = parts.Length == 2 ? parts[1] : method;

        return "{\"name\":" + JsonSerializer.Serialize(module) +
               ",\"method\":" + JsonSerializer.Serialize(name) +
               ",\"args\":" + args + "}";
    }

    private static bool GetBool(JsonElement root, string property)
        => root.ValueKind == JsonValueKind.Object
           && root.TryGetProperty(property, out var value)
           && value.ValueKind == JsonValueKind.True;

    private static int GetInt(JsonElement root, string property)
        => root.ValueKind == JsonValueKind.Object
           && root.TryGetProperty(property, out var value)
           && value.TryGetInt32(out var number)
            ? number
            : 0;

    private static string GetString(JsonElement root, string property)
        => root.ValueKind == JsonValueKind.Object
           && root.TryGetProperty(property, out var value)
           && value.ValueKind == JsonValueKind.String
            ? value.GetString() ?? string.Empty
            : string.Empty;

    private static IReadOnlyList<string> GetStringArray(JsonElement root, string property)
    {
        if (root.ValueKind != JsonValueKind.Object
            || !root.TryGetProperty(property, out var value)
            || value.ValueKind != JsonValueKind.Array)
        {
            return Array.Empty<string>();
        }

        var items = new List<string>();
        foreach (var element in value.EnumerateArray())
        {
            if (element.ValueKind == JsonValueKind.String)
            {
                var text = element.GetString();
                if (!string.IsNullOrEmpty(text))
                    items.Add(text);
            }
        }
        return items;
    }

    private static IReadOnlyList<int> GetIntArray(JsonElement root, string property)
    {        if (root.ValueKind != JsonValueKind.Object
            || !root.TryGetProperty(property, out var value)
            || value.ValueKind != JsonValueKind.Array)
        {
            return Array.Empty<int>();
        }

        return GetIntArray(value);
    }

    private static IReadOnlyList<int> GetIntArray(JsonElement value)
    {
        if (value.ValueKind != JsonValueKind.Array)
            return Array.Empty<int>();

        var items = new List<int>();
        foreach (var element in value.EnumerateArray())
        {
            if (element.TryGetInt32(out var number) && number > 0)
                items.Add(number);
        }
        return items;
    }
}
