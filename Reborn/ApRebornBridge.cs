using System;
using System.Text.Json;
using BbEeArchipelagoMod.Runtime;

namespace BbEeArchipelagoMod.Reborn;

/// <summary>One snapshot of the JS Escape death module (#162).</summary>
public sealed class ApRebornSnapshot
{
    public bool Ok { get; init; }
    public bool Armed { get; init; }
    public bool Patched { get; init; }
    public string PatchParts { get; init; } = string.Empty;
    public int Lives { get; init; }
    public int Calls { get; init; }
    public int Grants { get; init; }
    public int Rooms { get; init; }
    public int LastFes { get; init; }
    public int LastPlayer { get; init; }
    public int Errors { get; init; }
    public string LastError { get; init; } = string.Empty;
    public string LastAction { get; init; } = string.Empty;

    public string DiagnosticsKey
        => $"{Armed}|{Patched}|{Lives}|{Calls}|{Grants}|{Rooms}|{LastFes}|{LastPlayer}|" +
           $"{Errors}|{LastError}|{LastAction}";

    public string Describe()
        => $"armed={Armed} patched={Patched} parts={(PatchParts.Length == 0 ? "none" : PatchParts)} " +
           $"lives={Lives} calls={Calls} grants={Grants} rooms={Rooms} " +
           $"fes={LastFes} player={LastPlayer} " +
           $"errors={Errors} lastAction={(LastAction.Length == 0 ? "none" : LastAction)} " +
           $"lastError={(LastError.Length == 0 ? "none" : LastError)}";
}

/// <summary>
/// C# wrapper around <c>js/bbee_reborn.js</c> (#162). It pushes the permanent received
/// copy count; the session-start grant is JavaScript.
/// </summary>
public static class ApRebornBridge
{
    private const int TimeoutMs = 1000;

    public static bool Arm(bool enabled, string scope, int lives, out string detail)
    {
        var args = JsonSerializer.Serialize(new
        {
            enabled,
            scope = scope ?? string.Empty,
            lives
        });

        return TryCall("reborn.arm", args, out var root, out detail)
               && GetBool(root, "ok")
               && (!enabled || GetBool(root, "patched"));
    }

    public static ApRebornSnapshot? State()
    {
        if (!TryCall("reborn.state", "{}", out var root, out _) || !GetBool(root, "ok"))
            return null;

        return new ApRebornSnapshot
        {
            Ok = true,
            Armed = GetBool(root, "armed"),
            Patched = GetBool(root, "patched"),
            PatchParts = GetString(root, "patchParts"),
            Lives = GetInt(root, "lives"),
            Calls = GetInt(root, "calls"),
            Grants = GetInt(root, "grants"),
            Rooms = GetInt(root, "rooms"),
            LastFes = GetInt(root, "lastFes"),
            LastPlayer = GetInt(root, "lastPlayer"),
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
                ? "the JS reborn module did not answer"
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
            detail = $"invalid reborn-module JSON: {exception.Message}";
            return false;
        }

        if (!accepted && !GetBool(root, "ok"))
        {
            detail = GetString(root, "reason");
            return false;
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
        var module = parts.Length == 2 ? parts[0] : "reborn";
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
