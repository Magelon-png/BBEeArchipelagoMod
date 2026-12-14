using System;
using System.Text.Json;
using BbEeArchipelagoMod.Runtime;

namespace BbEeArchipelagoMod.Tactics;

/// <summary>One snapshot of the JS tactic-rarity module (#163).</summary>
public sealed class ApTacticRaritySnapshot
{
    public bool Ok { get; init; }
    public bool Armed { get; init; }
    public bool Patched { get; init; }
    public string PatchParts { get; init; } = string.Empty;
    public int Copies { get; init; }
    public int Floor { get; init; }
    public int Offers { get; init; }
    public int RaisedOffers { get; init; }
    public int RaisedCards { get; init; }
    public int SkippedAlready { get; init; }
    public int SkippedNoSelectable { get; init; }
    public int SkippedNotBreed { get; init; }
    public int SkippedNoOffer { get; init; }
    public int SkippedWrongType { get; init; }
    public int SkippedInert { get; init; }
    public string Last { get; init; } = string.Empty;
    public int Errors { get; init; }
    public string LastError { get; init; } = string.Empty;
    public string LastAction { get; init; } = string.Empty;

    public string DiagnosticsKey
        => $"{Armed}|{Patched}|{Copies}|{Floor}|{Offers}|{RaisedOffers}|{RaisedCards}|" +
           $"{SkippedAlready}|{SkippedNoSelectable}|{SkippedNotBreed}|{SkippedNoOffer}|" +
           $"{SkippedWrongType}|{SkippedInert}|{Last}|{Errors}|{LastError}|{LastAction}";

    public string Describe()
        => $"armed={Armed} patched={Patched} parts={(PatchParts.Length == 0 ? "none" : PatchParts)} " +
           $"floor={Floor} copies={Copies}/3 offers={Offers} raisedOffers={RaisedOffers} " +
           $"raisedCards={RaisedCards} " +
           $"skipped=already:{SkippedAlready}/noSelectable:{SkippedNoSelectable}/" +
           $"notBreed:{SkippedNotBreed}/noOffer:{SkippedNoOffer}/" +
           $"wrongType:{SkippedWrongType}/inert:{SkippedInert} " +
           $"last={(Last.Length == 0 ? "none" : Last)} " +
           $"errors={Errors} lastAction={(LastAction.Length == 0 ? "none" : LastAction)} " +
           $"lastError={(LastError.Length == 0 ? "none" : LastError)}";
}

/// <summary>
/// C# wrapper around <c>js/bbee_tactic_rarity.js</c> (#163). It pushes the derived floor;
/// the offer override is JavaScript.
/// </summary>
public static class ApTacticRarityBridge
{
    private const int TimeoutMs = 1000;

    public static bool Arm(bool enabled, string scope, int copies, int floor, out string detail)
    {
        var args = JsonSerializer.Serialize(new
        {
            enabled,
            scope = scope ?? string.Empty,
            copies,
            floor
        });

        return TryCall("tactic_rarity.arm", args, out var root, out detail)
               && GetBool(root, "ok")
               && (!enabled || GetBool(root, "patched"));
    }

    public static ApTacticRaritySnapshot? State()
    {
        if (!TryCall("tactic_rarity.state", "{}", out var root, out _) || !GetBool(root, "ok"))
            return null;

        return new ApTacticRaritySnapshot
        {
            Ok = true,
            Armed = GetBool(root, "armed"),
            Patched = GetBool(root, "patched"),
            PatchParts = GetString(root, "patchParts"),
            Copies = GetInt(root, "copies"),
            Floor = GetInt(root, "floor"),
            Offers = GetInt(root, "offers"),
            RaisedOffers = GetInt(root, "raisedOffers"),
            RaisedCards = GetInt(root, "raisedCards"),
            SkippedAlready = GetInt(root, "skippedAlready"),
            SkippedNoSelectable = GetInt(root, "skippedNoSelectable"),
            SkippedNotBreed = GetInt(root, "skippedNotBreed"),
            SkippedNoOffer = GetInt(root, "skippedNoOffer"),
            SkippedWrongType = GetInt(root, "skippedWrongType"),
            SkippedInert = GetInt(root, "skippedInert"),
            Last = GetString(root, "last"),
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
                ? "the JS tactic-rarity module did not answer"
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
            detail = $"invalid tactic-rarity-module JSON: {exception.Message}";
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
        var module = parts.Length == 2 ? parts[0] : "tactic_rarity";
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
