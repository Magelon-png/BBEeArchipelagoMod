using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using BbEeArchipelagoMod.Runtime;

namespace BbEeArchipelagoMod.Tactics;

/// <summary>One snapshot of the JS tactics module (#84).</summary>
public sealed class ApTacticsSnapshot
{
    public bool Ok { get; init; }
    public bool Armed { get; init; }
    public bool Patched { get; init; }
    public string PatchParts { get; init; } = string.Empty;
    public IReadOnlyList<int> Thresholds { get; init; } = Array.Empty<int>();
    public int ValidTotal { get; init; }
    public int Collected { get; init; }
    public IReadOnlyList<int> Crossed { get; init; } = Array.Empty<int>();
    public bool SaveSeen { get; init; }
    public bool UpdateSeen { get; init; }
    public bool BulkSeen { get; init; }
    public string RefreshSource { get; init; } = string.Empty;
    public int Errors { get; init; }
    public string LastError { get; init; } = string.Empty;
    public string LastAction { get; init; } = string.Empty;

    public string DiagnosticsKey
        => $"{Armed}|{Patched}|{ValidTotal}|{Collected}|{string.Join(",", Crossed)}|" +
           $"{SaveSeen}|{UpdateSeen}|{BulkSeen}|{RefreshSource}|{Errors}|{LastError}|{LastAction}";

    public string Describe()
        => $"armed={Armed} patched={Patched} parts={(PatchParts.Length == 0 ? "none" : PatchParts)} " +
           $"thresholds={DescribeIds(Thresholds)} valid={ValidTotal} collected={Collected} " +
           $"crossed={DescribeIds(Crossed)} save={SaveSeen} updateSeen={UpdateSeen} " +
           $"bulkSeen={BulkSeen} source={(RefreshSource.Length == 0 ? "none" : RefreshSource)} " +
           $"errors={Errors} lastAction={(LastAction.Length == 0 ? "none" : LastAction)} " +
           $"lastError={(LastError.Length == 0 ? "none" : LastError)}";

    private static string DescribeIds(IReadOnlyList<int> ids)
        => ids.Count == 0 ? "[]" : "[" + string.Join(",", ids) + "]";
}

/// <summary>
/// C# wrapper around the <c>tactics</c> module of <c>js/bbee_tactics.js</c> (#84). It pushes
/// the frozen threshold list and reads the save-global valid/collected count. The game read
/// is JavaScript; this class is the scheduler and the only location sender.
/// </summary>
public static class ApTacticsBridge
{
    private const int TimeoutMs = 1000;

    public static bool Arm(bool enabled, IReadOnlyCollection<int> thresholds)
    {
        var ordered = (thresholds ?? Array.Empty<int>())
            .Where(threshold => threshold > 0)
            .Distinct()
            .OrderBy(threshold => threshold)
            .ToArray();

        var args = JsonSerializer.Serialize(new
        {
            enabled,
            thresholds = ordered
        });

        return TryCall("tactics.arm", args, out var root, out _)
               && GetBool(root, "ok");
    }

    /// <summary>Forces a re-read of the live tables/save (used before the first arm settles).</summary>
    public static bool Apply()
        => TryCall("tactics.apply", "{}", out var root, out _) && GetBool(root, "ok");

    public static ApTacticsSnapshot? State()
    {
        if (!TryCall("tactics.state", "{}", out var root, out _) || !GetBool(root, "ok"))
            return null;

        return new ApTacticsSnapshot
        {
            Ok = true,
            Armed = GetBool(root, "armed"),
            Patched = GetBool(root, "patched"),
            PatchParts = GetString(root, "patchParts"),
            Thresholds = GetIntArray(root, "thresholds"),
            ValidTotal = GetInt(root, "validTotal"),
            Collected = GetInt(root, "collected"),
            Crossed = GetIntArray(root, "crossed"),
            SaveSeen = GetBool(root, "saveSeen"),
            UpdateSeen = GetBool(root, "updateSeen"),
            BulkSeen = GetBool(root, "bulkSeen"),
            RefreshSource = GetString(root, "refreshSource"),
            Errors = GetInt(root, "errors"),
            LastError = GetString(root, "lastError"),
            LastAction = GetString(root, "lastAction")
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
                ? "the JS tactics module did not answer"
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
            detail = $"invalid tactics-module JSON: {exception.Message}";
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
        var module = parts.Length == 2 ? parts[0] : "tactics";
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

    private static IReadOnlyList<int> GetIntArray(JsonElement root, string property)
    {
        if (root.ValueKind != JsonValueKind.Object
            || !root.TryGetProperty(property, out var value)
            || value.ValueKind != JsonValueKind.Array)
        {
            return Array.Empty<int>();
        }

        var items = new List<int>();
        foreach (var element in value.EnumerateArray())
        {
            if (element.TryGetInt32(out var number) && number > 0)
                items.Add(number);
        }
        return items;
    }
}
