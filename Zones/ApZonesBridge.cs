using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using BbEeArchipelagoMod.Runtime;

namespace BbEeArchipelagoMod.Zones;

/// <summary>One zone completion emitted by the JS watcher (#81).</summary>
public sealed class ApZoneCompletion
{
    public int ActorId { get; init; }
    public int PhaseIndex { get; init; }
    public int Theme { get; init; }
    public int DungeonId { get; init; }
    public int MaxPhase { get; init; }
    public string Source { get; init; } = string.Empty;
}

/// <summary>One snapshot of the JS zone module (#81 observer + #78 gate).</summary>
public sealed class ApZonesSnapshot
{
    public bool Ok { get; init; }
    public bool Armed { get; init; }
    public bool Patched { get; init; }
    public string PatchParts { get; init; } = string.Empty;
    public IReadOnlyList<int> Zones { get; init; } = Array.Empty<int>();

    // Live run facts (individual Breed only).
    public int CurrentActor { get; init; }
    public int DungeonId { get; init; }
    public int CurrentPhase { get; init; }
    public int PhaseIndex { get; init; }
    public int Theme { get; init; }
    public int MaxPhase { get; init; }
    public bool PhaseFinished { get; init; }
    public string BattleClass { get; init; } = string.Empty;

    // Observer (#81).
    public int Emitted { get; init; }
    public IReadOnlyList<ApZoneCompletion> Completed { get; init; } = Array.Empty<ApZoneCompletion>();

    // Gate (#78).
    public int ForcedLosses { get; init; }
    public int LastForcedZone { get; init; }
    public int LastForcedFrom { get; init; }
    public string LastForcedSource { get; init; } = string.Empty;
    public bool LossPending { get; init; }

    public int Errors { get; init; }
    public string LastError { get; init; } = string.Empty;
    public string LastAction { get; init; } = string.Empty;

    public string DiagnosticsKey
        => $"{Armed}|{Patched}|{string.Join(",", Zones)}|{CurrentActor}|{DungeonId}|" +
           $"{CurrentPhase}|{PhaseIndex}|{PhaseFinished}|{Emitted}|{ForcedLosses}|" +
           $"{LastForcedZone}|{LossPending}|{Errors}|{LastError}|{LastAction}";

    public string Describe()
        => $"armed={Armed} patched={Patched} parts={(PatchParts.Length == 0 ? "none" : PatchParts)} " +
           $"zones={DescribeIds(Zones)} " +
           $"run=actor:{CurrentActor}/dungeon:{DungeonId}/phase:{CurrentPhase}/idx:{PhaseIndex}/" +
           $"theme:{Theme}/max:{MaxPhase}/finished:{PhaseFinished} class:{(BattleClass.Length == 0 ? "none" : BattleClass)} " +
           $"emitted={Emitted} completed={Completed.Count} " +
           $"forced={ForcedLosses} lastZone={LastForcedZone} lastFrom={LastForcedFrom} " +
           $"lastSource={(LastForcedSource.Length == 0 ? "none" : LastForcedSource)} pending={LossPending} " +
           $"errors={Errors} lastAction={(LastAction.Length == 0 ? "none" : LastAction)} " +
           $"lastError={(LastError.Length == 0 ? "none" : LastError)}";

    private static string DescribeIds(IReadOnlyList<int> ids)
        => ids.Count == 0 ? "[]" : "[" + string.Join(",", ids) + "]";
}

/// <summary>
/// C# wrapper around the <c>zones</c> module of <c>js/bbee_zones.js</c> (#81/#78). It
/// pushes the ledger-owned unlocked-zone set into the server JS environment and reads
/// the observer/gate diagnostics. Both the completion detection and the access gate are
/// JavaScript; this class is the scheduler and the location sender.
/// </summary>
public static class ApZonesBridge
{
    private const int TimeoutMs = 1000;

    public static bool Arm(bool enabled, IReadOnlyCollection<int> zones)
    {
        var ordered = ApZonePolicy.Normalize(zones);
        var args = JsonSerializer.Serialize(new
        {
            enabled,
            zones = ordered
        });

        return TryCall("zones.arm", args, out var root, out _)
               && GetBool(root, "ok")
               && (!enabled || GetBool(root, "patched"));
    }

    /// <summary>
    /// Diagnostics-only recovery: asks the JS module to call the vanilla
    /// <c>BattleBreedRun.FinishStage()</c> for the current room.
    /// </summary>
    public static bool FinishRoom(out string detail)
    {
        var accepted = TryCall("zones.finishRoom", "{}", out var root, out detail);
        if (!accepted)
            return false;

        if (!GetBool(root, "ok"))
        {
            detail = GetString(root, "reason");
            return false;
        }

        detail = "room finish started";
        return true;
    }

    public static ApZonesSnapshot? State()
    {
        if (!TryCall("zones.state", "{}", out var root, out _) || !GetBool(root, "ok"))
            return null;

        return new ApZonesSnapshot
        {
            Ok = true,
            Armed = GetBool(root, "armed"),
            Patched = GetBool(root, "patched"),
            PatchParts = GetString(root, "patchParts"),
            Zones = GetIntArray(root, "zones"),
            CurrentActor = GetInt(root, "currentActor"),
            DungeonId = GetInt(root, "dungeonId"),
            CurrentPhase = GetInt(root, "currentPhase"),
            PhaseIndex = GetInt(root, "phaseIndex"),
            Theme = GetInt(root, "theme"),
            MaxPhase = GetInt(root, "maxPhase"),
            PhaseFinished = GetBool(root, "phaseFinished"),
            BattleClass = GetString(root, "battleClass"),
            Emitted = GetInt(root, "emitted"),
            Completed = GetCompletions(root, "completed"),
            ForcedLosses = GetInt(root, "forcedLosses"),
            LastForcedZone = GetInt(root, "lastForcedZone"),
            LastForcedFrom = GetInt(root, "lastForcedFrom"),
            LastForcedSource = GetString(root, "lastForcedSource"),
            LossPending = GetBool(root, "lossPending"),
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
                ? "the JS zones module did not answer"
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
            detail = $"invalid zones-module JSON: {exception.Message}";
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
        var module = parts.Length == 2 ? parts[0] : "zones";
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

    private static IReadOnlyList<ApZoneCompletion> GetCompletions(JsonElement root, string property)
    {
        if (root.ValueKind != JsonValueKind.Object
            || !root.TryGetProperty(property, out var value)
            || value.ValueKind != JsonValueKind.Array)
        {
            return Array.Empty<ApZoneCompletion>();
        }

        var items = new List<ApZoneCompletion>();
        foreach (var element in value.EnumerateArray())
        {
            items.Add(new ApZoneCompletion
            {
                ActorId = GetInt(element, "actorId"),
                PhaseIndex = GetInt(element, "phaseIndex"),
                Theme = GetInt(element, "theme"),
                DungeonId = GetInt(element, "dungeonId"),
                MaxPhase = GetInt(element, "maxPhase"),
                Source = GetString(element, "source")
            });
        }
        return items;
    }
}
