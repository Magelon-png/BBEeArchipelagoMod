using System;
using System.Collections.Generic;
using System.Text.Json;
using BbEeArchipelagoMod.Runtime;

namespace BbEeArchipelagoMod.DeathLink;

/// <summary>One local death waiting for the C# sender.</summary>
public sealed class ApDeathLinkOutgoing
{
    public int RunSeq { get; init; }
    public int ActorId { get; init; }
    public int DungeonId { get; init; }
    public int PhaseIndex { get; init; }
    public int ModeId { get; init; }
    public int Killer { get; init; }
    public bool DungeonFinished { get; init; }
    public long Generation { get; init; }
    public string Source { get; init; } = string.Empty;
}

/// <summary>The incoming link currently being applied (diagnostics only).</summary>
public sealed class ApDeathLinkIncoming
{
    public string Source { get; init; } = string.Empty;
    public string Cause { get; init; } = string.Empty;
    public string Kind { get; init; } = string.Empty;
    public long At { get; init; }
}

/// <summary>One snapshot of the JS DeathLink module (#85).</summary>
public sealed class ApDeathLinkSnapshot
{
    public bool Ok { get; init; }
    public bool Armed { get; init; }
    public bool Patched { get; init; }
    public string PatchParts { get; init; } = string.Empty;
    public long Generation { get; init; }

    // Suppression / one-kill lock.
    public bool Suppress { get; init; }
    public bool Applying { get; init; }
    public int SuppressRunSeq { get; init; }
    public ApDeathLinkIncoming? LastIncoming { get; init; }

    // Live individual Breed facts.
    public int RunSeq { get; init; }
    public int CurrentActor { get; init; }
    public int DungeonId { get; init; }
    public int PhaseIndex { get; init; }
    public int ModeId { get; init; }
    public bool DungeonFinished { get; init; }
    public int BattleState { get; init; }
    public string BattleClass { get; init; } = string.Empty;

    // Counters and diagnostics.
    public int LocalDeaths { get; init; }
    public int SuppressedDeaths { get; init; }
    public int Incoming { get; init; }
    public int Applied { get; init; }
    public string LastApplyKind { get; init; } = string.Empty;
    public string LastApplyReason { get; init; } = string.Empty;
    public IReadOnlyList<ApDeathLinkOutgoing> Outbox { get; init; } = Array.Empty<ApDeathLinkOutgoing>();
    public int Errors { get; init; }
    public string LastError { get; init; } = string.Empty;
    public string LastAction { get; init; } = string.Empty;

    public string DiagnosticsKey
        => $"{Armed}|{Patched}|{Generation}|{Suppress}|{Applying}|{RunSeq}|" +
           $"{CurrentActor}|{DungeonId}|{PhaseIndex}|{DungeonFinished}|{LocalDeaths}|" +
           $"{Incoming}|{Applied}|{Outbox.Count}|{Errors}|{LastError}|{LastAction}";

    public string Describe()
        => $"armed={Armed} patched={Patched} parts={(PatchParts.Length == 0 ? "none" : PatchParts)} " +
           $"generation={Generation} suppress={Suppress} applying={Applying} " +
           $"suppressRun={SuppressRunSeq} " +
           $"incoming={(LastIncoming == null ? "none" : LastIncoming.Source + "/" + LastIncoming.Kind)} " +
           $"run={RunSeq}/actor:{CurrentActor}/dungeon:{DungeonId}/idx:{PhaseIndex}/mode:{ModeId}/" +
           $"finished:{DungeonFinished}/state:{BattleState}/" +
           $"class:{(BattleClass.Length == 0 ? "none" : BattleClass)} " +
           $"deaths={LocalDeaths} suppressed={SuppressedDeaths} " +
           $"incomingCount={Incoming} applied={Applied} " +
           $"lastKind={(LastApplyKind.Length == 0 ? "none" : LastApplyKind)} " +
           $"lastReason={(LastApplyReason.Length == 0 ? "none" : LastApplyReason)} " +
           $"outbox={Outbox.Count} errors={Errors} " +
           $"lastAction={(LastAction.Length == 0 ? "none" : LastAction)} " +
           $"lastError={(LastError.Length == 0 ? "none" : LastError)}";
}

/// <summary>Result of one <c>deathlink.apply</c> call.</summary>
public sealed class ApDeathLinkApplyResult
{
    public ApDeathLinkApplyResult(bool ok, bool applied, string kind, string reason)
    {
        Ok = ok;
        Applied = applied;
        Kind = kind;
        Reason = reason;
    }

    public bool Ok { get; }
    public bool Applied { get; }
    public string Kind { get; }
    public string Reason { get; }
}

/// <summary>
/// C# wrapper around the <c>deathlink</c> module of <c>js/bbee_deathlink.js</c> (#85).
/// It arms the JS observer/applier, forwards one incoming link to the main-thread apply
/// path and acknowledges outgoing local-death entries so the 1 Hz poll cannot replay
/// them. The game mutation is JavaScript; this class never touches the battle itself.
/// </summary>
public static class ApDeathLinkBridge
{
    private const int TimeoutMs = 1000;

    public static bool Arm(bool enabled, long generation)
    {
        var args = JsonSerializer.Serialize(new
        {
            enabled,
            generation
        });

        return TryCall("deathlink.arm", args, out var root, out _)
               && GetBool(root, "ok");
    }

    /// <summary>
    /// Applies one received link on the current main thread. The JS gate decides between
    /// a live-fight <c>MannulBattleLose</c> and a non-fight <c>Quit(LoseQuit)</c>, or drops
    /// the link when there is no in-run state left.
    /// </summary>
    public static ApDeathLinkApplyResult Apply(string source, string cause, out string detail)
    {
        detail = string.Empty;
        var args = JsonSerializer.Serialize(new
        {
            source,
            cause
        });

        if (!TryCall("deathlink.apply", args, out var root, out detail))
            return new ApDeathLinkApplyResult(false, false, string.Empty, detail);

        return new ApDeathLinkApplyResult(
            GetBool(root, "ok"),
            GetBool(root, "applied"),
            GetString(root, "kind"),
            GetString(root, "reason"));
    }

    /// <summary>Consumes one outgoing entry; an acknowledged death is never replayed.</summary>
    public static bool Ack(int runSeq)
    {
        if (runSeq <= 0)
            return false;

        var args = JsonSerializer.Serialize(new { runSeq });
        return TryCall("deathlink.ack", args, out var root, out _)
               && GetBool(root, "ok");
    }

    public static ApDeathLinkSnapshot? State()
    {
        if (!TryCall("deathlink.state", "{}", out var root, out _) || !GetBool(root, "ok"))
            return null;

        return new ApDeathLinkSnapshot
        {
            Ok = true,
            Armed = GetBool(root, "armed"),
            Patched = GetBool(root, "patched"),
            PatchParts = GetString(root, "patchParts"),
            Generation = GetLong(root, "generation"),
            Suppress = GetBool(root, "suppress"),
            Applying = GetBool(root, "applying"),
            SuppressRunSeq = GetInt(root, "suppressRunSeq"),
            LastIncoming = GetIncoming(root, "lastIncoming"),
            RunSeq = GetInt(root, "runSeq"),
            CurrentActor = GetInt(root, "currentActor"),
            DungeonId = GetInt(root, "dungeonId"),
            PhaseIndex = GetInt(root, "phaseIndex"),
            ModeId = GetInt(root, "modeId"),
            DungeonFinished = GetBool(root, "dungeonFinished"),
            BattleState = GetInt(root, "battleState", -1),
            BattleClass = GetString(root, "battleClass"),
            LocalDeaths = GetInt(root, "localDeaths"),
            SuppressedDeaths = GetInt(root, "suppressedDeaths"),
            Incoming = GetInt(root, "incoming"),
            Applied = GetInt(root, "applied"),
            LastApplyKind = GetString(root, "lastApplyKind"),
            LastApplyReason = GetString(root, "lastApplyReason"),
            Outbox = GetOutbox(root, "outbox"),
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
                ? "the JS deathlink module did not answer"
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
            detail = $"invalid deathlink-module JSON: {exception.Message}";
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
        var module = parts.Length == 2 ? parts[0] : "deathlink";
        var name = parts.Length == 2 ? parts[1] : method;

        return "{\"name\":" + JsonSerializer.Serialize(module) +
               ",\"method\":" + JsonSerializer.Serialize(name) +
               ",\"args\":" + args + "}";
    }

    private static ApDeathLinkIncoming? GetIncoming(JsonElement root, string property)
    {
        if (root.ValueKind != JsonValueKind.Object
            || !root.TryGetProperty(property, out var value)
            || value.ValueKind != JsonValueKind.Object)
        {
            return null;
        }

        return new ApDeathLinkIncoming
        {
            Source = GetString(value, "source"),
            Cause = GetString(value, "cause"),
            Kind = GetString(value, "kind"),
            At = GetLong(value, "at")
        };
    }

    private static IReadOnlyList<ApDeathLinkOutgoing> GetOutbox(JsonElement root, string property)
    {
        if (root.ValueKind != JsonValueKind.Object
            || !root.TryGetProperty(property, out var value)
            || value.ValueKind != JsonValueKind.Array)
        {
            return Array.Empty<ApDeathLinkOutgoing>();
        }

        var items = new List<ApDeathLinkOutgoing>();
        foreach (var element in value.EnumerateArray())
        {
            if (element.ValueKind != JsonValueKind.Object)
                continue;

            var runSeq = GetInt(element, "runSeq");
            if (runSeq <= 0)
                continue;

            items.Add(new ApDeathLinkOutgoing
            {
                RunSeq = runSeq,
                ActorId = GetInt(element, "actorId"),
                DungeonId = GetInt(element, "dungeonId"),
                PhaseIndex = GetInt(element, "phaseIndex"),
                ModeId = GetInt(element, "modeId"),
                Killer = GetInt(element, "killer"),
                DungeonFinished = GetBool(element, "dungeonFinished"),
                Generation = GetLong(element, "generation"),
                Source = GetString(element, "source")
            });
        }

        return items;
    }

    private static bool GetBool(JsonElement root, string property)
        => root.ValueKind == JsonValueKind.Object
           && root.TryGetProperty(property, out var value)
           && value.ValueKind == JsonValueKind.True;

    private static int GetInt(JsonElement root, string property, int fallback = 0)
        => root.ValueKind == JsonValueKind.Object
           && root.TryGetProperty(property, out var value)
           && value.TryGetInt32(out var number)
            ? number
            : fallback;

    private static long GetLong(JsonElement root, string property, long fallback = 0)
        => root.ValueKind == JsonValueKind.Object
           && root.TryGetProperty(property, out var value)
           && value.TryGetInt64(out var number)
            ? number
            : fallback;

    private static string GetString(JsonElement root, string property)
        => root.ValueKind == JsonValueKind.Object
           && root.TryGetProperty(property, out var value)
           && value.ValueKind == JsonValueKind.String
            ? value.GetString() ?? string.Empty
            : string.Empty;
}
