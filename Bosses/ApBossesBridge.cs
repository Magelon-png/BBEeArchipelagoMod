using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using BbEeArchipelagoMod.Items;
using BbEeArchipelagoMod.Runtime;

namespace BbEeArchipelagoMod.Bosses;

/// <summary>One boss defeat emitted by the JS watcher (#82).</summary>
public sealed class ApBossCompletion
{
    public int ActorId { get; init; }
    public int DungeonId { get; init; }
    public int PhaseIndex { get; init; }
    public int MaxPhase { get; init; }
    public int RoomType { get; init; }
    public int BossId { get; init; }
    public int Family { get; init; }
    public int ModeId { get; init; }

    /// <summary>Monotonic kill sequence from the module (#146); 0 on a pre-v2 module.</summary>
    public int Seq { get; init; }

    /// <summary>True when the module had already emitted this key in an earlier run.</summary>
    public bool Repeat { get; init; }

    /// <summary>Reload-stable run identity (<c>dungeon.baseInfo.seed</c>); may be empty.</summary>
    public string RunId { get; init; } = string.Empty;

    public string BattleClass { get; init; } = string.Empty;
    public string StageIdx { get; init; } = string.Empty;
    public string Key { get; init; } = string.Empty;
    public bool Finished { get; init; }
    public string Source { get; init; } = string.Empty;
}

/// <summary>One pinned zone boss in the JS module's route snapshot (#186).</summary>
public sealed class ApBossRouteSnapshotEntry
{
    public int Phase { get; init; }
    public int StageIndex { get; init; }
    public int RoomType { get; init; }
    public int Theme { get; init; }
    public string StageIdx { get; init; } = string.Empty;
    public int BossId { get; init; }
    public string Name { get; init; } = string.Empty;
}

/// <summary>One snapshot of the JS boss module (#82).</summary>
public sealed class ApBossesSnapshot
{
    public bool Ok { get; init; }
    public string Version { get; init; } = string.Empty;
    public bool Armed { get; init; }
    public bool Patched { get; init; }
    public string PatchParts { get; init; } = string.Empty;
    public IReadOnlyList<int> SharedBossIds { get; init; } = Array.Empty<int>();
    public IReadOnlyList<int> ZoneBossIds { get; init; } = Array.Empty<int>();
    public IReadOnlyList<int> CombinedBossIds { get; init; } = Array.Empty<int>();

    // Live run facts (individual Breed only).
    public int CurrentActor { get; init; }
    public int DungeonId { get; init; }
    public int CurrentPhase { get; init; }
    public int PhaseIndex { get; init; }
    public int MaxPhase { get; init; }
    public int ModeId { get; init; }
    public string RunId { get; init; } = string.Empty;
    public int RunSeq { get; init; }
    public string BattleClass { get; init; } = string.Empty;

    public int Emitted { get; init; }
    public int Kills { get; init; }
    public IReadOnlyList<ApBossCompletion> Completed { get; init; } =
        Array.Empty<ApBossCompletion>();

    /// <summary>True when the module installed its route-compute/pin wrappers (#186).</summary>
    public bool RoutePatched { get; init; }

    /// <summary><c>computed</c>, <c>persisted</c>, <c>none</c> or <c>stale</c>.</summary>
    public string RouteSource { get; init; } = "none";
    public string RouteRunId { get; init; } = string.Empty;
    public IReadOnlyList<ApBossRouteSnapshotEntry> RouteEntries { get; init; } =
        Array.Empty<ApBossRouteSnapshotEntry>();

    public int Errors { get; init; }
    public string LastError { get; init; } = string.Empty;
    public string LastAction { get; init; } = string.Empty;

    public string Describe()
        => $"version={(Version.Length == 0 ? "none" : Version)} " +
           $"armed={Armed} patched={Patched} parts={(PatchParts.Length == 0 ? "none" : PatchParts)} " +
           $"shared={DescribeIds(SharedBossIds)} zone={DescribeIds(ZoneBossIds)} " +
           $"combinedIds={DescribeIds(CombinedBossIds)} " +
           $"run=actor:{CurrentActor}/dungeon:{DungeonId}/phase:{CurrentPhase}/idx:{PhaseIndex}/" +
           $"max:{MaxPhase}/mode:{ModeId}/runId:{(RunId.Length == 0 ? "none" : RunId)}/" +
           $"runSeq:{RunSeq} class:{(BattleClass.Length == 0 ? "none" : BattleClass)} " +
           $"emitted={Emitted} kills={Kills} completed={Completed.Count} " +
           $"routePatched={RoutePatched} route={(RouteSource.Length == 0 ? "none" : RouteSource)}/" +
           $"{(RouteRunId.Length == 0 ? "none" : RouteRunId)}/entries:{RouteEntries.Count} " +
           $"errors={Errors} lastAction={(LastAction.Length == 0 ? "none" : LastAction)} " +
           $"lastError={(LastError.Length == 0 ? "none" : LastError)}";

    private static string DescribeIds(IReadOnlyList<int> ids)
        => ids.Count == 0 ? "[]" : "[" + string.Join(",", ids) + "]";
}

/// <summary>
/// C# wrapper around the <c>bosses</c> module of <c>js/bbee_bosses.js</c> (#82). It pushes
/// the frozen shared/zone boss whitelists into the server JS environment and reads the
/// observer diagnostics. The room detection is JavaScript; this class is the scheduler and
/// the only location sender.
/// </summary>
public static class ApBossesBridge
{
    private const int TimeoutMs = 1000;

    public static bool Arm(
        bool enabled,
        IReadOnlyCollection<int> sharedBossIds,
        IReadOnlyCollection<ApZoneBossEntry> zoneBosses,
        IReadOnlyCollection<ApCombinedBossEntry>? combinedBosses = null,
        ApLedgerBossRoute? route = null,
        string scope = "")
    {
        var shared = (sharedBossIds ?? Array.Empty<int>())
            .Where(id => id > 0)
            .Distinct()
            .OrderBy(id => id)
            .ToArray();

        var zone = (zoneBosses ?? Array.Empty<ApZoneBossEntry>())
            .Where(entry => entry.BossId > 0 && entry.Zone > 0)
            .OrderBy(entry => entry.Zone)
            .ThenBy(entry => entry.BossId)
            .Select(entry => new { bossId = entry.BossId, zone = entry.Zone })
            .ToArray();

        var combined = (combinedBosses ?? Array.Empty<ApCombinedBossEntry>())
            .Where(entry => entry.BossId > 0 && entry.Zone > 0)
            .OrderBy(entry => entry.Zone)
            .ThenBy(entry => entry.BossId)
            .Select(entry => new { bossId = entry.BossId, zone = entry.Zone })
            .ToArray();

        var args = JsonSerializer.Serialize(new
        {
            enabled,
            scope = scope ?? string.Empty,
            shared,
            zoneBosses = zone,
            combined,
            route = route == null
                ? null
                : new
                {
                    runId = route.RunId,
                    actorId = route.ActorId,
                    dungeonId = route.DungeonId,
                    modeId = route.ModeId,
                    seed = route.Seed,
                    entries = route.Entries.Select(entry => new
                    {
                        phase = entry.Phase,
                        stageIndex = entry.StageIndex,
                        roomType = entry.RoomType,
                        theme = entry.Theme,
                        stageIdx = entry.StageIdx,
                        bossId = entry.BossId,
                        name = entry.Name
                    }).ToArray()
                }
        });

        return TryCall("bosses.arm", args, out var root, out _)
               && GetBool(root, "ok")
               && (!enabled || GetBool(root, "patched"));
    }

    public static ApBossesSnapshot? State()
    {
        if (!TryCall("bosses.state", "{}", out var root, out _) || !GetBool(root, "ok"))
            return null;

        return new ApBossesSnapshot
        {
            Ok = true,
            Version = GetString(root, "version"),
            Armed = GetBool(root, "armed"),
            Patched = GetBool(root, "patched"),
            PatchParts = GetString(root, "patchParts"),
            SharedBossIds = GetIntArray(root, "shared"),
            ZoneBossIds = GetIntArray(root, "zoneBosses"),
            CombinedBossIds = GetIntArray(root, "combined"),
            CurrentActor = GetInt(root, "currentActor"),
            DungeonId = GetInt(root, "dungeonId"),
            CurrentPhase = GetInt(root, "currentPhase"),
            PhaseIndex = GetInt(root, "phaseIndex"),
            MaxPhase = GetInt(root, "maxPhase"),
            ModeId = GetInt(root, "modeId"),
            RunId = GetString(root, "runId"),
            RunSeq = GetInt(root, "runSeq"),
            BattleClass = GetString(root, "battleClass"),
            Emitted = GetInt(root, "emitted"),
            Kills = GetInt(root, "kills"),
            Completed = GetCompletions(root, "completed"),
            RoutePatched = GetBool(root, "routePatched"),
            RouteSource = GetString(root, "routeSource"),
            RouteRunId = GetString(root, "routeRunId"),
            RouteEntries = GetRouteEntries(root, "routeEntries"),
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
                ? "the JS bosses module did not answer"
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
            detail = $"invalid bosses-module JSON: {exception.Message}";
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
        var module = parts.Length == 2 ? parts[0] : "bosses";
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

    private static IReadOnlyList<ApBossCompletion> GetCompletions(
        JsonElement root,
        string property)
    {
        if (root.ValueKind != JsonValueKind.Object
            || !root.TryGetProperty(property, out var value)
            || value.ValueKind != JsonValueKind.Array)
        {
            return Array.Empty<ApBossCompletion>();
        }

        var items = new List<ApBossCompletion>();
        foreach (var element in value.EnumerateArray())
        {
            items.Add(new ApBossCompletion
            {
                ActorId = GetInt(element, "actorId"),
                DungeonId = GetInt(element, "dungeonId"),
                PhaseIndex = GetInt(element, "phaseIndex"),
                MaxPhase = GetInt(element, "maxPhase"),
                RoomType = GetInt(element, "roomType"),
                BossId = GetInt(element, "bossId"),
                Family = GetInt(element, "family"),
                ModeId = GetInt(element, "modeId"),
                Seq = GetInt(element, "seq"),
                Repeat = GetBool(element, "repeat"),
                RunId = GetString(element, "runId"),
                BattleClass = GetString(element, "battleClass"),
                StageIdx = GetString(element, "stageIdx"),
                Key = GetString(element, "key"),
                Finished = GetBool(element, "finished"),
                Source = GetString(element, "source")
            });
        }
        return items;
    }

    private static IReadOnlyList<ApBossRouteSnapshotEntry> GetRouteEntries(
        JsonElement root,
        string property)
    {
        if (root.ValueKind != JsonValueKind.Object
            || !root.TryGetProperty(property, out var value)
            || value.ValueKind != JsonValueKind.Array)
        {
            return Array.Empty<ApBossRouteSnapshotEntry>();
        }

        var items = new List<ApBossRouteSnapshotEntry>();
        foreach (var element in value.EnumerateArray())
        {
            items.Add(new ApBossRouteSnapshotEntry
            {
                Phase = GetInt(element, "phase"),
                StageIndex = GetInt(element, "stageIndex"),
                RoomType = GetInt(element, "roomType"),
                Theme = GetInt(element, "theme"),
                StageIdx = GetString(element, "stageIdx"),
                BossId = GetInt(element, "bossId"),
                Name = GetString(element, "name")
            });
        }
        return items;
    }
}
