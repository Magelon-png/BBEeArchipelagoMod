using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using BbEeArchipelagoMod.Items;
using BbEeArchipelagoMod.Runtime;

namespace BbEeArchipelagoMod.Fillers;

/// <summary>One snapshot of the JS filler module (#80).</summary>
public sealed class ApFillerSnapshot
{
    public bool Ok { get; init; }
    public bool Armed { get; init; }
    public bool Patched { get; init; }
    public string PatchParts { get; init; } = string.Empty;
    public int Pending { get; init; }
    public string PendingKinds { get; init; } = string.Empty;
    public bool Lobby { get; init; }
    public bool InRun { get; init; }
    public string BattleClass { get; init; } = string.Empty;
    public int FlaskRemain { get; init; }
    public int FlaskMax { get; init; }
    public int AppliedEp { get; init; }
    public int AppliedHeal { get; init; }
    public int AppliedAp { get; init; }
    public int AppliedFrag { get; init; }
    public int EpAmount { get; init; }
    public int ApAmount { get; init; }
    public int FragAmount { get; init; }
    public int ReceivedEp { get; init; }
    public int ReceivedHeal { get; init; }
    public int SessionEp { get; init; }
    public int SessionHeal { get; init; }
    public bool SessionGranted { get; init; }
    public bool SessionRestored { get; init; }
    public string LastGrant { get; init; } = string.Empty;
    public int Errors { get; init; }
    public string LastError { get; init; } = string.Empty;
    public string LastAction { get; init; } = string.Empty;

    public string DiagnosticsKey
        => $"{Armed}|{Patched}|{Pending}|{PendingKinds}|{Lobby}|{InRun}|{BattleClass}|" +
           $"{AppliedEp}|{AppliedHeal}|{AppliedAp}|{AppliedFrag}|" +
           $"{ReceivedEp}|{ReceivedHeal}|{SessionEp}|{SessionHeal}|{SessionGranted}|" +
           $"{SessionRestored}|{LastGrant}|{Errors}|{LastError}|{LastAction}";

    public string Describe()
        => $"armed={Armed} patched={Patched} parts={(PatchParts.Length == 0 ? "none" : PatchParts)} " +
           $"pending={Pending}" +
           $"{(PendingKinds.Length == 0 ? string.Empty : "[" + PendingKinds + "]")} " +
           $"lobby={Lobby} inRun={InRun} class={(BattleClass.Length == 0 ? "none" : BattleClass)} " +
           $"flask={FlaskRemain}/{FlaskMax} " +
           $"amounts=ep:{EpAmount}/ap:{ApAmount}/frag:{FragAmount} " +
           $"received=ep{ReceivedEp}/heal{ReceivedHeal} " +
           $"session=ep{SessionEp}/heal{SessionHeal} granted={SessionGranted} restored={SessionRestored} " +
           $"lastGrant={(LastGrant.Length == 0 ? "none" : LastGrant)} " +
           $"applied=ep{AppliedEp}/heal{AppliedHeal}/ap{AppliedAp}/frag{AppliedFrag} " +
           $"errors={Errors} lastAction={(LastAction.Length == 0 ? "none" : LastAction)} " +
           $"lastError={(LastError.Length == 0 ? "none" : LastError)}";
}

/// <summary>
/// C# wrapper around <c>js/bbee_filler.js</c> (#80/#165). It pushes the permanent
/// EP/Repair counts, the per-item amounts and the AP/Fragmented Mind pending receipts, and
/// calls the main-thread <c>filler.apply</c> tick; the lobby hooks report consumption
/// through the <c>FillerState</c> event instead (the injected bridge is not always
/// visible, the same #75/#79 environment limitation).
/// </summary>
public static class ApFillerBridge
{
    private const int TimeoutMs = 1000;

    public static bool Arm(
        bool enabled,
        string scope,
        ApFillerAmounts amounts,
        ApLedgerFillerReceived received,
        IReadOnlyList<ApLedgerFiller> pending)
    {
        amounts ??= new ApFillerAmounts();
        received ??= new ApLedgerFillerReceived();

        var args = JsonSerializer.Serialize(new
        {
            enabled,
            scope = scope ?? string.Empty,
            amounts = new
            {
                ep = amounts.Ep,
                ap = amounts.Ap,
                frag = amounts.Frag
            },
            received = new
            {
                ep = Math.Max(0, received.ExchangePoints),
                heal = Math.Max(0, received.RepairKits)
            },
            pending = pending.Select(filler => new
            {
                streamIndex = filler.StreamIndex,
                kind = filler.Kind
            }).ToArray()
        });

        return TryCall("filler.arm", args, out var root, out _)
               && GetBool(root, "ok")
               && (!enabled || GetBool(root, "patched"));
    }

    /// <summary>
    /// Asks the module to apply the save-level meta currencies on this main-thread tick.
    /// The module itself decides whether the game is in a safe lobby; the returned
    /// consumed list is the one the ledger must remove.
    /// </summary>
    public static ApFillerStateUpdate.Update? Apply()
    {
        if (!TryCall("filler.apply", "{}", out var root, out _) || !GetBool(root, "ok"))
            return null;

        var raw = root.GetRawText();
        return ApFillerStateUpdate.TryParse(raw, out var update, out _) ? update : null;
    }

    public static ApFillerSnapshot? State()
    {
        if (!TryCall("filler.state", "{}", out var root, out _) || !GetBool(root, "ok"))
            return null;

        return new ApFillerSnapshot
        {
            Ok = true,
            Armed = GetBool(root, "armed"),
            Patched = GetBool(root, "patched"),
            PatchParts = GetString(root, "patchParts"),
            Pending = GetInt(root, "pending"),
            PendingKinds = GetString(root, "pendingKinds"),
            Lobby = GetBool(root, "lobby"),
            InRun = GetBool(root, "inRun"),
            BattleClass = GetString(root, "battleClass"),
            FlaskRemain = GetInt(root, "flaskRemain"),
            FlaskMax = GetInt(root, "flaskMax"),
            AppliedEp = GetInt(root, "appliedEp"),
            AppliedHeal = GetInt(root, "appliedHeal"),
            AppliedAp = GetInt(root, "appliedAp"),
            AppliedFrag = GetInt(root, "appliedFrag"),
            EpAmount = GetInt(root, "epAmount"),
            ApAmount = GetInt(root, "apAmount"),
            FragAmount = GetInt(root, "fragAmount"),
            ReceivedEp = GetInt(root, "receivedEp"),
            ReceivedHeal = GetInt(root, "receivedHeal"),
            SessionEp = GetInt(root, "sessionEp"),
            SessionHeal = GetInt(root, "sessionHeal"),
            SessionGranted = GetBool(root, "sessionGranted"),
            SessionRestored = GetBool(root, "sessionRestored"),
            LastGrant = GetString(root, "lastGrant"),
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
                ? "the JS filler module did not answer"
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
            detail = $"invalid filler-module JSON: {exception.Message}";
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
        var module = parts.Length == 2 ? parts[0] : "filler";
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
