using System;
using System.Collections.Generic;
using System.Text.Json;
using BbEeArchipelagoMod.Runtime;

namespace BbEeArchipelagoMod.Clear;

/// <summary>One run-clear completion emitted by <c>js/bbee_clear.js</c> (#83).</summary>
public sealed class ApClearCompletion
{
    public int ActorId { get; init; }
    public int DungeonId { get; init; }
    public int CurrentPhase { get; init; }
    public int MaxPhase { get; init; }
    public int ModeId { get; init; }

    /// <summary>
    /// The run's baked Entropy total (0..100). It comes from the server
    /// <c>ModelBreedDungeon.baseInfo.heat</c> for a live run; the client
    /// <c>dungeon.baseInfo.heat</c> copy is only populated after a restore.
    /// </summary>
    public int Heat { get; init; }

    /// <summary>Where <see cref="Heat"/> was read: <c>model</c> or <c>run</c>.</summary>
    public string HeatSource { get; init; } = string.Empty;

    /// <summary>A run identity that survives a reload; empty when the game exposes none.</summary>
    public string RunId { get; init; } = string.Empty;

    /// <summary>
    /// The JS run-object sequence. It is stable for one run across a re-arm and is
    /// used for the session dedupe when the game exposes no run id (#149).
    /// </summary>
    public int RunSeq { get; init; }

    public int QuitMode { get; init; }
    public bool DungeonFinished { get; init; }
    public bool PhaseFinished { get; init; }
    public bool Adopted { get; init; }

    /// <summary>
    /// True when the run was already resolved at its first observation this session. A
    /// live final-phase finish is not restored even when the 1 Hz poll detects it, so it
    /// still counts for <c>total_clears</c> (#149 follow-up).
    /// </summary>
    public bool Restored { get; init; }

    public string Source { get; init; } = string.Empty;
}

/// <summary>One snapshot of the JS clear module (#83).</summary>
public sealed class ApClearSnapshot
{
    public bool Ok { get; init; }
    public bool Armed { get; init; }
    public bool Patched { get; init; }
    public string PatchParts { get; init; } = string.Empty;

    // Live run facts (individual Breed only).
    public int CurrentActor { get; init; }
    public int DungeonId { get; init; }
    public int CurrentPhase { get; init; }
    public int MaxPhase { get; init; }
    public int ModeId { get; init; }
    public int Heat { get; init; }
    public string HeatSource { get; init; } = string.Empty;
    public string RunId { get; init; } = string.Empty;
    public int RunSeq { get; init; }
    public bool Restored { get; init; }
    public bool PhaseFinished { get; init; }
    public bool DungeonFinished { get; init; }
    public string BattleClass { get; init; } = string.Empty;

    public int Emitted { get; init; }
    public IReadOnlyList<ApClearCompletion> Completed { get; init; } = Array.Empty<ApClearCompletion>();

    public int Errors { get; init; }
    public string LastError { get; init; } = string.Empty;
    public string LastAction { get; init; } = string.Empty;

    public string Describe()
        => $"armed={Armed} patched={Patched} parts={(PatchParts.Length == 0 ? "none" : PatchParts)} " +
           $"run=actor:{CurrentActor}/dungeon:{DungeonId}/phase:{CurrentPhase}/max:{MaxPhase}/" +
           $"mode:{ModeId}/heat:{Heat}/heatSrc:{(HeatSource.Length == 0 ? "none" : HeatSource)}/" +
           $"runId:{(RunId.Length == 0 ? "none" : RunId)}/" +
           $"runSeq:{RunSeq}/restored:{Restored}/finished:{PhaseFinished}/dungeonFinished:{DungeonFinished} " +
           $"class:{(BattleClass.Length == 0 ? "none" : BattleClass)} " +
           $"emitted={Emitted} completed={Completed.Count} " +
           $"errors={Errors} lastAction={(LastAction.Length == 0 ? "none" : LastAction)} " +
           $"lastError={(LastError.Length == 0 ? "none" : LastError)}";
}

/// <summary>
/// C# wrapper around the <c>clear</c> module of <c>js/bbee_clear.js</c> (#83). The clear
/// detection lives in JavaScript; this class is the scheduler and the location sender.
/// </summary>
public static class ApClearBridge
{
    private const int TimeoutMs = 1000;

    public static bool Arm(bool enabled)
    {
        var args = JsonSerializer.Serialize(new { enabled });

        return TryCall("clear.arm", args, out var root, out _)
               && GetBool(root, "ok")
               && (!enabled || GetBool(root, "patched"));
    }

    public static ApClearSnapshot? State()
    {
        if (!TryCall("clear.state", "{}", out var root, out _) || !GetBool(root, "ok"))
            return null;

        return new ApClearSnapshot
        {
            Ok = true,
            Armed = GetBool(root, "armed"),
            Patched = GetBool(root, "patched"),
            PatchParts = GetString(root, "patchParts"),
            CurrentActor = GetInt(root, "currentActor"),
            DungeonId = GetInt(root, "dungeonId"),
            CurrentPhase = GetInt(root, "currentPhase"),
            MaxPhase = GetInt(root, "maxPhase"),
            ModeId = GetInt(root, "modeId"),
            Heat = GetInt(root, "heat"),
            HeatSource = GetString(root, "heatSource"),
            RunId = GetString(root, "runId"),
            RunSeq = GetInt(root, "runSeq"),
            Restored = GetBool(root, "restored"),
            PhaseFinished = GetBool(root, "phaseFinished"),
            DungeonFinished = GetBool(root, "dungeonFinished"),
            BattleClass = GetString(root, "battleClass"),
            Emitted = GetInt(root, "emitted"),
            Completed = GetCompletions(root, "completed"),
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
                ? "the JS clear module did not answer"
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
            detail = $"invalid clear-module JSON: {exception.Message}";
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
        var module = parts.Length == 2 ? parts[0] : "clear";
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

    private static IReadOnlyList<ApClearCompletion> GetCompletions(JsonElement root, string property)
    {
        if (root.ValueKind != JsonValueKind.Object
            || !root.TryGetProperty(property, out var value)
            || value.ValueKind != JsonValueKind.Array)
        {
            return Array.Empty<ApClearCompletion>();
        }

        var items = new List<ApClearCompletion>();
        foreach (var element in value.EnumerateArray())
        {
            items.Add(new ApClearCompletion
            {
                ActorId = GetInt(element, "actorId"),
                DungeonId = GetInt(element, "dungeonId"),
                CurrentPhase = GetInt(element, "currentPhase"),
                MaxPhase = GetInt(element, "maxPhase"),
                ModeId = GetInt(element, "modeId"),
                Heat = GetInt(element, "heat"),
                HeatSource = GetString(element, "heatSource"),
                RunId = GetString(element, "runId"),
                RunSeq = GetInt(element, "runSeq"),
                QuitMode = GetInt(element, "quitMode"),
                DungeonFinished = GetBool(element, "dungeonFinished"),
                PhaseFinished = GetBool(element, "phaseFinished"),
                Adopted = GetBool(element, "adopted"),
                Restored = GetBool(element, "restored"),
                Source = GetString(element, "source")
            });
        }
        return items;
    }
}
