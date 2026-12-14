using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using BbEeArchipelagoMod.Items;
using BbEeArchipelagoMod.Runtime;

namespace BbEeArchipelagoMod.Traps;

/// <summary>One snapshot of the JS trap module (#79).</summary>
public sealed class ApTrapsSnapshot
{
    public bool Ok { get; init; }
    public bool Armed { get; init; }
    public bool Patched { get; init; }
    public string PatchParts { get; init; } = string.Empty;
    public int Catalog { get; init; }
    public int Valid { get; init; }
    public int Invalid { get; init; }
    public int Disabled { get; init; }
    public string InvalidIds { get; init; } = string.Empty;
    public int Pending { get; init; }
    public int Active { get; init; }
    public int RoomCounter { get; init; }
    public int RunPhase { get; init; }
    public string BattleClass { get; init; } = string.Empty;
    public string PendingBuffIds { get; init; } = string.Empty;
    public string ActiveBuffIds { get; init; } = string.Empty;
    public string ModelBuffIds { get; init; } = string.Empty;
    public int Applied { get; init; }
    public int Extended { get; init; }
    public int Expired { get; init; }
    public int LastBurstCount { get; init; }
    public int GameRemoved { get; init; }
    public int Skipped { get; init; }
    public bool CommitPending { get; init; }
    public int Errors { get; init; }
    public string LastError { get; init; } = string.Empty;
    public string LastAction { get; init; } = string.Empty;

    public string DiagnosticsKey
        => $"{Armed}|{Patched}|{Catalog}|{Valid}|{Invalid}|{Disabled}|{InvalidIds}|{Pending}|{Active}|{RoomCounter}|" +
           $"{ActiveBuffIds}|{ModelBuffIds}|{RunPhase}|{Applied}|{Extended}|{Expired}|{GameRemoved}|{Skipped}|{CommitPending}|" +
           $"{Errors}|{LastError}|{LastAction}";

    public string Describe()
        => $"armed={Armed} patched={Patched} parts={(PatchParts.Length == 0 ? "none" : PatchParts)} " +
           $"catalog={Catalog}/valid:{Valid}/invalid:{Invalid}/disabled:{Disabled}" +
           $"{(InvalidIds.Length == 0 ? string.Empty : "/invalidIds:" + InvalidIds)} " +
           $"pending={Pending} active={Active} roomCounter={RoomCounter} phase={RunPhase} " +
           $"class={(BattleClass.Length == 0 ? "none" : BattleClass)} " +
           $"activeBuffs=[{ActiveBuffIds}] modelBuffs=[{ModelBuffIds}] pendingBuffs=[{PendingBuffIds}] " +
           $"applied={Applied} extended={Extended} expired={Expired} " +
           $"lastBurst={LastBurstCount} " +
           $"gameRemoved={GameRemoved} skipped={Skipped} " +
           $"commitPending={CommitPending} " +
           $"errors={Errors} lastAction={(LastAction.Length == 0 ? "none" : LastAction)} " +
           $"lastError={(LastError.Length == 0 ? "none" : LastError)}";
}

/// <summary>
/// C# wrapper around <c>js/bbee_traps.js</c> (#79). It pushes the catalog and the ledger
/// state and reads diagnostics. The JS module calls back synchronously through
/// <see cref="ApTrapPolicyBridge"/> for the decision and the ledger commit.
/// </summary>
public static class ApTrapsBridge
{
    private const int TimeoutMs = 1000;

    public static bool Arm(
        bool enabled,
        string scope,
        ApTrapCatalog? catalog,
        IReadOnlyList<ApLedgerTrap> pending,
        IReadOnlyList<ApLedgerTrap> active,
        int roomCounter,
        string lastRoomKey)
    {
        var args = JsonSerializer.Serialize(new
        {
            enabled,
            scope = scope ?? string.Empty,
            catalog = catalog == null
                ? Array.Empty<object>()
                : catalog.Traps.Select(trap => (object)new
                {
                    id = trap.Id,
                    display = trap.Display,
                    severity = trap.Severity,
                    tiers = trap.Tiers.Select(ApTrapCatalog.TierName).ToArray(),
                    message = trap.Message,
                    buffId = trap.BuffId,
                    disabled = trap.Disabled
                }).ToArray(),
            pending = pending.Select(trap => new
            {
                streamIndex = trap.StreamIndex,
                trapId = trap.TrapId,
                tier = trap.Tier
            }).ToArray(),
            active = active.Select(trap => new
            {
                streamIndex = trap.StreamIndex,
                trapId = trap.TrapId,
                tier = trap.Tier,
                buffId = trap.BuffId ?? 0,
                expiresAt = trap.ExpiresAt ?? 0,
                severity = trap.Severity ?? 0,
                display = trap.Display
            }).ToArray(),
            roomCounter,
            lastRoomKey
        });

        return TryCall("traps.arm", args, out var root, out _)
               && GetBool(root, "ok")
               && (!enabled || GetBool(root, "patched"));
    }

    public static ApTrapsSnapshot? State()
    {
        if (!TryCall("traps.state", "{}", out var root, out _) || !GetBool(root, "ok"))
            return null;

        return new ApTrapsSnapshot
        {
            Ok = true,
            Armed = GetBool(root, "armed"),
            Patched = GetBool(root, "patched"),
            PatchParts = GetString(root, "patchParts"),
            Catalog = GetInt(root, "catalog"),
            Valid = GetInt(root, "valid"),
            Invalid = GetInt(root, "invalid"),
            Disabled = GetInt(root, "disabled"),
            InvalidIds = GetString(root, "invalidIds"),
            Pending = GetInt(root, "pending"),
            Active = GetInt(root, "active"),
            RoomCounter = GetInt(root, "roomCounter"),
            RunPhase = GetInt(root, "runPhase"),
            BattleClass = GetString(root, "battleClass"),
            PendingBuffIds = GetString(root, "pendingBuffIds"),
            ActiveBuffIds = GetString(root, "activeBuffIds"),
            ModelBuffIds = GetString(root, "modelBuffIds"),
            Applied = GetInt(root, "applied"),
            Extended = GetInt(root, "extended"),
            Expired = GetInt(root, "expired"),
            LastBurstCount = GetInt(root, "lastBurstCount"),
            GameRemoved = GetInt(root, "gameRemoved"),
            Skipped = GetInt(root, "skipped"),
            CommitPending = GetBool(root, "commitPending"),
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
                ? "the JS traps module did not answer"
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
            detail = $"invalid traps-module JSON: {exception.Message}";
            return false;
        }

        if (!accepted && !GetBool(root, "ok"))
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
        var module = parts.Length == 2 ? parts[0] : "traps";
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
}
