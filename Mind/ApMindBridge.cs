using System;
using System.Collections.Generic;
using System.Text.Json;
using BbEeArchipelagoMod.Runtime;

namespace BbEeArchipelagoMod.Mind;

public readonly record struct ApMindCrystal(int Id, int Level);

/// <summary>One snapshot of the JS mind module (#77).</summary>
public sealed class ApMindSnapshot
{
    public bool Ok { get; init; }
    public bool Armed { get; init; }
    public bool Patched { get; init; }
    public string PatchParts { get; init; } = string.Empty;
    public bool LoginSeen { get; init; }
    public int Copies { get; init; }
    public int RawLevel { get; init; }
    public int EffectiveLevel { get; init; }
    public IReadOnlyList<int> ApCrystals { get; init; } = Array.Empty<int>();
    public IReadOnlyList<ApMindCrystal> OwnedCrystals { get; init; } = Array.Empty<ApMindCrystal>();
    public IReadOnlyList<int> EquippedUsable { get; init; } = Array.Empty<int>();
    public IReadOnlyList<int> PoolCrystals { get; init; } = Array.Empty<int>();
    public IReadOnlyList<int> ConfCrystals { get; init; } = Array.Empty<int>();
    public IReadOnlyList<int> ConfOnlyCrystals { get; init; } = Array.Empty<int>();
    public IReadOnlyList<int> OutsidePool { get; init; } = Array.Empty<int>();
    public IReadOnlyList<int> PoolMismatch { get; init; } = Array.Empty<int>();
    public string PoolSignature { get; init; } = string.Empty;
    public int PoolId { get; init; }
    public int ConfRows { get; init; }
    public int PoolRows { get; init; }
    public int LevelRows { get; init; }
    public int LevelRevision { get; init; }
    public int CrystalRevision { get; init; }
    public int Sanitized { get; init; }
    public int PrecompletedTasks { get; init; }
    public int TaskCoverage { get; init; }
    public int LockedAttempts { get; init; }
    /// <summary>#152: live Advanced-mode boss-kill crystals resolved from the game tables.</summary>
    public IReadOnlyList<int> AdvancedBossCrystals { get; init; } = Array.Empty<int>();
    /// <summary>#152: the frozen `rule_mode = Master` ids pushed by C#.</summary>
    public int AdvancedBossExpected { get; init; }
    /// <summary>#152: ids that differ between the live resolution and the frozen list.</summary>
    public int AdvancedBossMismatch { get; init; }
    /// <summary>#152: crystals advanced by an Extreme-mode boss defeat.</summary>
    public int CrossModeCredits { get; init; }
    public string LastCrossCredit { get; init; } = string.Empty;
    public int Errors { get; init; }
    public string LastError { get; init; } = string.Empty;
    public string LastAction { get; init; } = string.Empty;

    public string DiagnosticsKey
        => $"{Armed}|{Patched}|{LoginSeen}|{Copies}|{RawLevel}|{EffectiveLevel}|" +
           $"{string.Join(",", ApCrystals)}|{CrystalSummary(OwnedCrystals)}|{string.Join(",", EquippedUsable)}|" +
           $"{PoolSignature}|{PoolId}|{ConfRows}|{PoolRows}|{LevelRows}|{LevelRevision}|{CrystalRevision}|{Sanitized}|{PrecompletedTasks}|{TaskCoverage}|{LockedAttempts}|" +
           $"{string.Join(",", AdvancedBossCrystals)}|{AdvancedBossExpected}|{AdvancedBossMismatch}|{CrossModeCredits}|{LastCrossCredit}|" +
           $"{Errors}|{LastError}|{LastAction}";
    public string Describe()
        => $"armed={Armed} patched={Patched} parts={(PatchParts.Length == 0 ? "none" : PatchParts)} " +
           $"login={LoginSeen} raw={RawLevel} copies={Copies} effective={EffectiveLevel} " +
           $"apCrystals={ApCrystals.Count} owned={OwnedCrystals.Count} equippedUsable={EquippedUsable.Count} " +
           $"pool={PoolCrystals.Count} conf={ConfCrystals.Count} confOnly={ConfOnlyCrystals.Count} " +
           $"outside={OutsidePool.Count} mismatch={PoolMismatch.Count} " +
           $"tables=conf:{ConfRows}/pool:{PoolRows}/level:{LevelRows} poolId={PoolId} " +
           $"lockBlocks={LockedAttempts} sanitized={Sanitized} storyTasks={PrecompletedTasks} " +
           $"taskCoverage={TaskCoverage} " +
           $"advancedBoss={AdvancedBossCrystals.Count}/{AdvancedBossExpected} " +
           $"advancedBossMismatch={AdvancedBossMismatch} crossCredits={CrossModeCredits} " +
           $"lastCrossCredit={(LastCrossCredit.Length == 0 ? "none" : LastCrossCredit)} " +
           $"errors={Errors} " +
           $"lastAction={(LastAction.Length == 0 ? "none" : LastAction)} " +
           $"lastError={(LastError.Length == 0 ? "none" : LastError)}";

    private static string CrystalSummary(IReadOnlyList<ApMindCrystal> crystals)
    {
        var parts = new List<string>(crystals.Count);
        foreach (var crystal in crystals)
            parts.Add($"{crystal.Id}@{crystal.Level}");
        return string.Join(",", parts);
    }
}

/// <summary>
/// C# wrapper around the <c>mind</c> module of <c>js/bbee_mind.js</c> (#77). It pushes
/// the ledger-owned cap/crystal set and reads the game state for the location watcher.
/// </summary>
public static class ApMindBridge
{
    private const int TimeoutMs = 1000;

    public static bool Arm(bool enabled, int copies, IReadOnlyCollection<int> crystals)
    {
        var args = JsonSerializer.Serialize(new
        {
            enabled = enabled,
            copies = copies,
            crystals = crystals,
            questGrantSuppressedCrystals = ApMindCatalog.QuestGrantSuppressedCrystalIds,
            advancedBossCrystals = ApMindCatalog.AdvancedBossTaskCrystalIds
        });

        return TryCall("mind.arm", args, out var root, out _)
               && GetBool(root, "ok")
               && (!enabled || GetBool(root, "patched"));
    }

    public static bool Apply(int copies, IReadOnlyCollection<int> crystals)
    {
        var args = JsonSerializer.Serialize(new
        {
            copies = copies,
            crystals = crystals,
            questGrantSuppressedCrystals = ApMindCatalog.QuestGrantSuppressedCrystalIds,
            advancedBossCrystals = ApMindCatalog.AdvancedBossTaskCrystalIds
        });

        return TryCall("mind.apply", args, out var root, out _)
               && GetBool(root, "ok")
               && GetBool(root, "patched");
    }

    public static ApMindSnapshot? State()
    {
        if (!TryCall("mind.state", "{}", out var root, out _) || !GetBool(root, "ok"))
            return null;

        return new ApMindSnapshot
        {
            Ok = true,
            Armed = GetBool(root, "armed"),
            Patched = GetBool(root, "patched"),
            PatchParts = GetString(root, "patchParts"),
            LoginSeen = GetBool(root, "loginSeen"),
            Copies = GetInt(root, "copies"),
            RawLevel = GetInt(root, "rawLevel"),
            EffectiveLevel = GetInt(root, "effectiveLevel"),
            ApCrystals = GetIntArray(root, "apCrystals"),
            OwnedCrystals = GetCrystals(root, "ownedCrystals"),
            EquippedUsable = GetIntArray(root, "equippedUsable"),
            PoolCrystals = GetIntArray(root, "poolCrystals"),
            ConfCrystals = GetIntArray(root, "confCrystals"),
            ConfOnlyCrystals = GetIntArray(root, "confOnlyCrystals"),
            OutsidePool = GetIntArray(root, "outsidePool"),
            PoolMismatch = GetIntArray(root, "poolMismatch"),
            PoolSignature = GetString(root, "poolSignature"),
            PoolId = GetInt(root, "poolId"),
            ConfRows = GetInt(root, "confRows"),
            PoolRows = GetInt(root, "poolRows"),
            LevelRows = GetInt(root, "levelRows"),
            LevelRevision = GetInt(root, "levelRevision"),
            CrystalRevision = GetInt(root, "crystalRevision"),
            Sanitized = GetInt(root, "sanitized"),
            PrecompletedTasks = GetInt(root, "precompletedTasks"),
            TaskCoverage = GetInt(root, "taskCoverage"),
            LockedAttempts = GetInt(root, "lockedAttempts"),
            AdvancedBossCrystals = GetIntArray(root, "advancedBossCrystals"),
            AdvancedBossExpected = GetInt(root, "advancedBossExpected"),
            AdvancedBossMismatch = GetInt(root, "advancedBossMismatch"),
            CrossModeCredits = GetInt(root, "crossModeCredits"),
            LastCrossCredit = GetString(root, "lastCrossCredit"),
            Errors = GetInt(root, "errors"),
            LastError = GetString(root, "lastError"),
            LastAction = GetString(root, "lastAction")
        };
    }

    public static bool DebugGrantCurrency(int amount, out JsonElement root, out string reason)
    {
        reason = string.Empty;
        var args = JsonSerializer.Serialize(new { amount });
        if (!TryCall("mind.debugGrantCurrency", args, out root, out _))
        {
            reason = "the JS mind module did not answer";
            return false;
        }

        if (!GetBool(root, "ok"))
        {
            reason = GetString(root, "reason");
            return false;
        }

        return true;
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
                ? "the JS mind module did not answer"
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
            detail = $"invalid mind-module JSON: {exception.Message}";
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
        var module = parts.Length == 2 ? parts[0] : "mind";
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

    private static IReadOnlyList<ApMindCrystal> GetCrystals(JsonElement root, string property)
    {
        if (root.ValueKind != JsonValueKind.Object
            || !root.TryGetProperty(property, out var value)
            || value.ValueKind != JsonValueKind.Array)
        {
            return Array.Empty<ApMindCrystal>();
        }

        var items = new List<ApMindCrystal>();
        foreach (var element in value.EnumerateArray())
        {
            if (element.ValueKind == JsonValueKind.Object
                && element.TryGetProperty("id", out var idElement)
                && idElement.TryGetInt32(out var id)
                && id > 0)
            {
                var level = element.TryGetProperty("level", out var levelElement)
                            && levelElement.TryGetInt32(out var parsedLevel)
                    ? parsedLevel
                    : 0;
                items.Add(new ApMindCrystal(id, level));
            }
        }
        return items;
    }
}
