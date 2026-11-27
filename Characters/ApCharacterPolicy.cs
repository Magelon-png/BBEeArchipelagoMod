using System;
using System.Collections.Generic;
using System.Text.Json;
using BbEeArchipelagoMod.Dlc;

namespace BbEeArchipelagoMod.Characters;

/// <summary>
/// Game-facing evaluator of <see cref="ApCharacterStartPolicy"/> (#75). The JS login
/// seam cannot check the DLC entitlement through the mod's C# table by itself, so it
/// hands the facts to this synchronous bridge entry point. The only game call is
/// <see cref="ApDlcEntitlement.IsActorEntitled"/> on the Unity main thread; the rule
/// itself is <see cref="ApCharacterStartPolicy"/>.
/// </summary>
public static class ApCharacterPolicy
{
    /// <summary>
    /// Evaluates one decision request. Returns a compact JSON result:
    /// <c>{ok, decision, grant, actorId, repair, entitled, reason}</c>. A malformed
    /// request never grants anything.
    /// </summary>
    public static string Evaluate(string? requestJson)
    {
        try
        {
            using var document = JsonDocument.Parse(requestJson ?? "{}");
            var root = document.RootElement;

            var input = new ApCharacterStartInput(
                Armed: GetBool(root, "enabled"),
                HasLedger: GetBool(root, "hasLedger"),
                LedgerActorId: GetInt(root, "ledgerActor"),
                LedgerSeed: GetString(root, "ledgerSeed"),
                LedgerTeam: GetInt(root, "ledgerTeam"),
                LedgerSlot: GetInt(root, "ledgerSlot"),
                PlannedActorId: GetInt(root, "plannedActor"),
                PlanSeed: GetString(root, "planSeed"),
                PlanTeam: GetInt(root, "planTeam"),
                PlanSlot: GetInt(root, "planSlot"),
                OwnedActors: GetIntArray(root, "owned"),
                Entitled: false);

            var target = ApCharacterStartPolicy.ResolveTarget(input);
            var entitled = target <= 0 || ApDlcEntitlement.IsActorEntitled(target, out _);
            var result = ApCharacterStartPolicy.Decide(input with { Entitled = entitled });

            return JsonSerializer.Serialize(new
            {
                ok = true,
                decision = result.Label,
                grant = result.ShouldGrant,
                actorId = result.ActorId,
                repair = result.Repair,
                entitled,
                reason = result.Reason
            });
        }
        catch (Exception exception)
        {
            return JsonSerializer.Serialize(new
            {
                ok = false,
                decision = "unavailable",
                grant = false,
                actorId = 0,
                repair = false,
                entitled = false,
                reason = $"the character policy failed: {exception.GetType().Name}: {exception.Message}"
            });
        }
    }

    private static bool GetBool(JsonElement root, string property)
        => root.TryGetProperty(property, out var value) && value.ValueKind == JsonValueKind.True;

    private static int GetInt(JsonElement root, string property)
        => root.TryGetProperty(property, out var value) && value.TryGetInt32(out var number)
            ? number
            : 0;

    private static string GetString(JsonElement root, string property)
        => root.TryGetProperty(property, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString() ?? string.Empty
            : string.Empty;

    private static IReadOnlyList<int> GetIntArray(JsonElement root, string property)
    {
        if (!root.TryGetProperty(property, out var value) || value.ValueKind != JsonValueKind.Array)
            return Array.Empty<int>();

        var actors = new List<int>();
        foreach (var element in value.EnumerateArray())
        {
            if (element.TryGetInt32(out var actor) && actor > 0)
                actors.Add(actor);
        }

        return actors;
    }
}
