using System;
using System.Collections.Generic;
using System.Text.Json;
using BbEeArchipelagoMod.Runtime;

namespace BbEeArchipelagoMod.Characters;

/// <summary>The session facts the JS firewall/grant needs, pushed with <c>characters.arm</c>.</summary>
public readonly record struct ApCharacterPlan(
    bool Enabled,
    string Seed,
    int Team,
    int Slot,
    string SlotName,
    int StartingCharacter)
{
    public string Signature
        => $"{(Enabled ? 1 : 0)}|{Seed}|{Team}|{Slot}|{SlotName}|{StartingCharacter}";

    public override string ToString()
        => $"enabled={Enabled} seed={(string.IsNullOrEmpty(Seed) ? "<none>" : Seed)} " +
           $"team={Team} slot={Slot} starting={StartingCharacter}";
}

/// <summary>One <c>characters.grantActor</c>/<c>characters.ensureStarting</c> answer.</summary>
public readonly record struct ApCharacterGrantOutcome(
    bool Ok,
    string Decision,
    int ActorId,
    bool Granted,
    bool Owned,
    bool Repaired,
    string Reason,
    string Probe)
{
    public static ApCharacterGrantOutcome Failure(string reason)
        => new(false, "unavailable", 0, false, false, false, reason ?? string.Empty, string.Empty);
}

/// <summary>Result of the diagnostics-only actor removal (#75 repair probe).</summary>
public readonly record struct ApCharacterRemoveOutcome(
    bool Ok,
    int ActorId,
    bool Before,
    bool After,
    string Reason);

/// <summary>Result of the diagnostics-only unlock-token grant (#75 token probe).</summary>
public readonly record struct ApCharacterTokenOutcome(
    bool Ok,
    int ItemId,
    int Before,
    int After,
    string Reason);

/// <summary>Snapshot of the JS character module, used by diagnostics.</summary>
public sealed class ApCharacterSnapshot
{
    public bool Armed { get; init; }
    public bool Patched { get; init; }
    public bool LoginSeen { get; init; }
    public int OwnedCount { get; init; }
    public IReadOnlyList<int> OwnedActors { get; init; } = Array.Empty<int>();
    public string Decision { get; init; } = string.Empty;
    public int DecisionActorId { get; init; }
    public string DecisionReason { get; init; } = string.Empty;
    public long DecisionAt { get; init; }
    public int BlockedConversions { get; init; }
    public int DroppedActorGrants { get; init; }
    public int DroppedTokenGrants { get; init; }
    public int Grants { get; init; }
    public int Repairs { get; init; }
    public int Refusals { get; init; }
    public int Errors { get; init; }

    public string DecisionKey
        => $"{Decision}|{DecisionActorId}|{DecisionAt}";

    public string Describe()
        => $"armed={Armed} patched={Patched} login={LoginSeen} " +
           $"owned={OwnedCount}[{string.Join(",", OwnedActors)}] " +
           $"decision={Decision} actor={DecisionActorId} grants={Grants} repairs={Repairs} " +
           $"refusals={Refusals} droppedActor={DroppedActorGrants} " +
           $"droppedToken={DroppedTokenGrants} blockedConvert={BlockedConversions} " +
           $"errors={Errors}";
}

/// <summary>
/// C# wrapper around the <c>characters</c> module of <c>js/bbee_characters.js</c> (#75).
/// Every call is main-thread only and synchronous through the #70 JS bridge.
/// </summary>
public static class ApCharacterBridge
{
    private const int TimeoutMs = 1000;

    public static bool Arm(ApCharacterPlan plan, out string detail)
    {
        detail = string.Empty;
        var args = JsonSerializer.Serialize(new
        {
            enabled = plan.Enabled,
            seed = plan.Seed,
            team = plan.Team,
            slot = plan.Slot,
            slotName = plan.SlotName,
            startingCharacter = plan.StartingCharacter
        });

        if (!TryCall("characters.arm", args, out var root, out detail))
            return false;

        if (!GetBool(root, "ok"))
            return false;

        // Keep retrying until the firewall patches are installed: a login before that
        // point would not be protected.
        if (!GetBool(root, "patched"))
        {
            detail = "the character firewall patches are not installed";
            return false;
        }

        return true;
    }

    public static ApCharacterGrantOutcome EnsureStarting()
        => CallGrant("characters.ensureStarting", "{}");

    public static ApCharacterGrantOutcome GrantActor(int actorId)
        => CallGrant("characters.grantActor", JsonSerializer.Serialize(new { actorId }));

    /// <summary>True/false when the game answered; null when the module is unavailable.</summary>
    public static bool? IsOwned(int actorId)
    {
        if (!TryCall(
                "characters.isOwned",
                JsonSerializer.Serialize(new { actorId }),
                out var root,
                out _))
        {
            return null;
        }

        return GetBool(root, "ok") ? GetBool(root, "owned") : null;
    }

    /// <summary>
    /// Diagnostics-only (#75 repair probe): removes an owned actor through
    /// <c>CostResource</c> and updates the client mirror.
    /// </summary>
    public static ApCharacterRemoveOutcome RemoveActor(int actorId)
    {
        if (!TryCall(
                "characters.removeActor",
                JsonSerializer.Serialize(new { actorId }),
                out var root,
                out var detail))
        {
            return new ApCharacterRemoveOutcome(false, actorId, false, false, detail);
        }

        return new ApCharacterRemoveOutcome(
            GetBool(root, "ok"),
            GetInt(root, "actorId"),
            GetBool(root, "before"),
            GetBool(root, "after"),
            GetString(root, "reason"));
    }

    /// <summary>
    /// Diagnostics-only (#75 token probe): grants one character unlock token through the
    /// mod's allow flag so the hero-select conversion block can be exercised.
    /// </summary>
    public static ApCharacterTokenOutcome GrantToken(int itemId)
    {
        if (!TryCall(
                "characters.grantToken",
                JsonSerializer.Serialize(new { itemId }),
                out var root,
                out var detail))
        {
            return new ApCharacterTokenOutcome(false, itemId, 0, 0, detail);
        }

        return new ApCharacterTokenOutcome(
            GetBool(root, "ok"),
            GetInt(root, "itemId"),
            GetInt(root, "before"),
            GetInt(root, "after"),
            GetString(root, "reason"));
    }

    public static ApCharacterSnapshot? Snapshot()
    {
        if (!TryCall("characters.state", "{}", out var root, out _))
            return null;

        if (!GetBool(root, "ok"))
            return null;

        var decision = root.TryGetProperty("lastDecision", out var last)
                       && last.ValueKind == JsonValueKind.Object
            ? last
            : default;

        var owned = new List<int>();
        if (root.TryGetProperty("owned", out var ownedElement)
            && ownedElement.ValueKind == JsonValueKind.Array)
        {
            foreach (var element in ownedElement.EnumerateArray())
            {
                if (element.TryGetInt32(out var actor))
                    owned.Add(actor);
            }
        }

        return new ApCharacterSnapshot
        {
            Armed = GetBool(root, "armed"),
            Patched = GetBool(root, "patched"),
            LoginSeen = GetBool(root, "loginSeen"),
            OwnedCount = owned.Count,
            OwnedActors = owned,
            Decision = decision.ValueKind == JsonValueKind.Object ? GetString(decision, "decision") : string.Empty,
            DecisionActorId = decision.ValueKind == JsonValueKind.Object ? GetInt(decision, "actorId") : 0,
            DecisionReason = decision.ValueKind == JsonValueKind.Object ? GetString(decision, "reason") : string.Empty,
            DecisionAt = decision.ValueKind == JsonValueKind.Object ? GetLong(decision, "at") : 0,
            BlockedConversions = GetInt(root, "blockedConversions"),
            DroppedActorGrants = GetInt(root, "droppedActorGrants"),
            DroppedTokenGrants = GetInt(root, "droppedTokenGrants"),
            Grants = GetInt(root, "grants"),
            Repairs = GetInt(root, "repairs"),
            Refusals = GetInt(root, "refusals"),
            Errors = GetInt(root, "errors")
        };
    }

    private static ApCharacterGrantOutcome CallGrant(string method, string args)
    {
        if (!TryCall(method, args, out var root, out var detail))
            return ApCharacterGrantOutcome.Failure(detail);

        if (!GetBool(root, "ok"))
        {
            return ApCharacterGrantOutcome.Failure(
                GetString(root, "reason").Length == 0
                    ? "the character module did not answer"
                    : GetString(root, "reason"));
        }

        return new ApCharacterGrantOutcome(
            true,
            GetString(root, "decision"),
            GetInt(root, "actorId"),
            GetBool(root, "granted"),
            GetBool(root, "owned"),
            GetBool(root, "repair"),
            GetString(root, "reason"),
            GetString(root, "probe"));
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
                ? "the JS character module did not answer"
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
            detail = $"invalid character-module JSON: {exception.Message}";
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
        var module = parts.Length == 2 ? parts[0] : "characters";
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

    private static long GetLong(JsonElement root, string property)
        => root.ValueKind == JsonValueKind.Object
           && root.TryGetProperty(property, out var value)
           && value.TryGetInt64(out var number)
            ? number
            : 0;

    private static string GetString(JsonElement root, string property)
        => root.ValueKind == JsonValueKind.Object
           && root.TryGetProperty(property, out var value)
           && value.ValueKind == JsonValueKind.String
            ? value.GetString() ?? string.Empty
            : string.Empty;
}
