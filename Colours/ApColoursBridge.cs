using System;
using System.Text.Json;
using BbEeArchipelagoMod.Runtime;

namespace BbEeArchipelagoMod.Colours;

/// <summary>One snapshot of the JS colour module (#176).</summary>
public sealed class ApColoursSnapshot
{
    public bool Ok { get; init; }
    public string Version { get; init; } = string.Empty;
    public bool Armed { get; init; }
    public bool Patched { get; init; }
    public bool LoginSeen { get; init; }

    /// <summary>All character-colour rows in the live table (140).</summary>
    public int Total { get; init; }

    /// <summary>Durable non-DLC rows for an owned actor (65 on a full save).</summary>
    public int Grantable { get; init; }

    public int Owned { get; init; }
    public int Granted { get; init; }
    public int SkippedDlc { get; init; }
    public int SkippedPlatform { get; init; }
    public int SkippedActor { get; init; }
    public int SkippedGate { get; init; }
    public int Passes { get; init; }
    public int Errors { get; init; }
    public int LastGrant { get; init; }
    public string LastError { get; init; } = string.Empty;
    public string LastAction { get; init; } = string.Empty;

    public string Describe()
        => $"armed={Armed} patched={Patched} login={LoginSeen} " +
           $"total={Total} grantable={Grantable} owned={Owned} granted={Granted} " +
           $"skippedDlc={SkippedDlc} skippedPlatform={SkippedPlatform} " +
           $"skippedActor={SkippedActor} skippedGate={SkippedGate} " +
           $"passes={Passes} errors={Errors} " +
           $"last={(LastGrant == 0 ? "none" : LastGrant.ToString())}";
}

/// <summary>
/// C# wrapper around the <c>colours</c> module of <c>js/bbee_colours.js</c> (#176).
/// The game-table read, the non-DLC filter and the native grant are JavaScript; this
/// class only arms the module and reads its diagnostics.
/// </summary>
public static class ApColoursBridge
{
    private const int TimeoutMs = 1000;

    public static bool Arm(bool enabled, out string detail)
    {
        detail = string.Empty;

        if (!TryCall("colours.arm", JsonSerializer.Serialize(new { enabled }), out var root, out detail))
            return false;

        if (!GetBool(root, "ok"))
            return false;

        if (!GetBool(root, "patched"))
        {
            detail = "the colour Login patch is not installed";
            return false;
        }

        return true;
    }

    /// <summary>Runs the idempotent post-login pass; safe to call on every poll.</summary>
    public static ApColoursEnsureOutcome Ensure()
    {
        if (!TryCall("colours.ensure", "{}", out var root, out var detail))
            return new ApColoursEnsureOutcome(false, "unavailable", detail);

        return new ApColoursEnsureOutcome(
            GetBool(root, "ok"),
            GetString(root, "decision"),
            GetString(root, "reason"));
    }

    public static ApColoursSnapshot? Snapshot()
    {
        if (!TryCall("colours.state", "{}", out var root, out _))
            return null;

        if (!GetBool(root, "ok"))
            return null;

        return new ApColoursSnapshot
        {
            Ok = true,
            Version = GetString(root, "version"),
            Armed = GetBool(root, "armed"),
            Patched = GetBool(root, "patched"),
            LoginSeen = GetBool(root, "loginSeen"),
            Total = GetInt(root, "total"),
            Grantable = GetInt(root, "grantable"),
            Owned = GetInt(root, "owned"),
            Granted = GetInt(root, "granted"),
            SkippedDlc = GetInt(root, "skippedDlc"),
            SkippedPlatform = GetInt(root, "skippedPlatform"),
            SkippedActor = GetInt(root, "skippedActor"),
            SkippedGate = GetInt(root, "skippedGate"),
            Passes = GetInt(root, "passes"),
            Errors = GetInt(root, "errors"),
            LastGrant = GetInt(root, "lastGrant"),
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
                ? "the JS colour module did not answer"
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
            detail = $"invalid colour-module JSON: {exception.Message}";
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
        var module = parts.Length == 2 ? parts[0] : "colours";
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

/// <summary>One <c>colours.ensure</c> answer.</summary>
public readonly record struct ApColoursEnsureOutcome(
    bool Ok,
    string Decision,
    string Reason);
