using System;
using System.Collections.Generic;
using System.Text.Json;

namespace BbEeArchipelagoMod.Adoption;

/// <summary>One per-actor clear aggregate read from the save (corroboration only, #83).</summary>
public readonly record struct ApAdoptionClearRecord(int ActorId, int FinishTimes);

/// <summary>
/// Read-only save facts gathered by <c>js/bbee_adoption.js</c> for existing-save adoption
/// (#90). The snapshot is deliberately small: it carries only the game-save state that
/// adoption is allowed to corroborate, never a mutation.
///
/// <para>
/// The rules come from issue #90 and were narrowed by the owner (2026-11-29):
/// mind locations follow #77's raw prefix (not the effective level), only the three
/// shared bosses are adopted, clear aggregates are log-only corroboration (#83), and the
/// zones are never adopted from the save.
/// </para>
/// </summary>
public sealed class ApAdoptionSnapshot
{
    /// <summary>False when the game model was not visible yet; the caller retries.</summary>
    public bool Ok { get; init; }

    /// <summary>Reason for <see cref="Ok"/> == false (for example <c>player-model-unavailable</c>).</summary>
    public string Reason { get; init; } = string.Empty;

    /// <summary>The runtime's observed <c>isNew</c>, when known; never used to skip consent.</summary>
    public bool? IsNewSave { get; init; }

    public IReadOnlyList<int> OwnedActors { get; init; } = Array.Empty<int>();

    /// <summary>Raw <c>consciousInfo.level</c>; the raw prefix fires the #77 level checks.</summary>
    public int RawMindLevel { get; init; }

    /// <summary>Owned mind crystals from <c>consciousCrystalPack.dict</c>.</summary>
    public IReadOnlyList<int> OwnedCrystals { get; init; } = Array.Empty<int>();

    /// <summary>True when the boss and tactics tables were visible for this read.</summary>
    public bool TablesReady { get; init; }

    /// <summary>Live valid <c>BlessConf</c> row count (diagnostics only).</summary>
    public int ValidTactics { get; init; }

    /// <summary>Collected valid tactics from <c>blessSelect</c> (the threshold input).</summary>
    public int CollectedTactics { get; init; }

    /// <summary>
    /// Distinct <c>BossId</c> values resolved from the save's boss record maps through
    /// <c>SceneStageBase.Get</c>. Zone bosses are ignored by the policy because the save
    /// cannot bind them to an actor.
    /// </summary>
    public IReadOnlyList<int> BossIds { get; init; } = Array.Empty<int>();

    /// <summary>Per-actor clear aggregates; corroboration only (never a location, #83).</summary>
    public IReadOnlyList<ApAdoptionClearRecord> Clears { get; init; } = Array.Empty<ApAdoptionClearRecord>();

    public int Errors { get; init; }
    public string LastError { get; init; } = string.Empty;
    public string LastAction { get; init; } = string.Empty;

    public string Describe()
        => $"ok={Ok} isNew={(IsNewSave.HasValue ? IsNewSave.Value.ToString() : "unknown")} " +
           $"actors={OwnedActors.Count} raw={RawMindLevel} crystals={OwnedCrystals.Count} " +
           $"tactics={CollectedTactics}/{ValidTactics} bosses={BossIds.Count} " +
           $"clears={Clears.Count} errors={Errors} " +
           $"reason={(string.IsNullOrEmpty(Reason) ? "none" : Reason)} " +
           $"lastError={(string.IsNullOrEmpty(LastError) ? "none" : LastError)}";

    /// <summary>Parses one <c>adoption.read</c> payload. Never throws.</summary>
    public static bool TryParse(string? json, out ApAdoptionSnapshot snapshot, out string error)
    {
        snapshot = new ApAdoptionSnapshot();
        error = string.Empty;

        if (string.IsNullOrWhiteSpace(json))
        {
            error = "the adoption reader returned no payload";
            return false;
        }

        try
        {
            using var document = JsonDocument.Parse(json);
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                error = "the adoption-read payload is not a JSON object";
                return false;
            }

            var ok = GetBool(root, "ok");
            var reason = GetString(root, "reason");
            if (!ok)
            {
                error = string.IsNullOrEmpty(reason)
                    ? "the adoption reader is not ready"
                    : reason;
                snapshot = new ApAdoptionSnapshot
                {
                    Ok = false,
                    Reason = error,
                    IsNewSave = GetNullableBool(root, "isNew"),
                    Errors = GetInt(root, "errors"),
                    LastError = GetString(root, "lastError"),
                    LastAction = GetString(root, "lastAction")
                };
                return false;
            }

            snapshot = new ApAdoptionSnapshot
            {
                Ok = true,
                IsNewSave = GetNullableBool(root, "isNew"),
                OwnedActors = GetIntArray(root, "ownedActors"),
                RawMindLevel = GetInt(root, "rawMindLevel"),
                OwnedCrystals = GetIntArray(root, "ownedCrystals"),
                TablesReady = GetBool(root, "tablesReady"),
                ValidTactics = GetInt(root, "validTactics"),
                CollectedTactics = GetInt(root, "collectedTactics"),
                BossIds = GetIntArray(root, "bossIds"),
                Clears = GetClears(root),
                Errors = GetInt(root, "errors"),
                LastError = GetString(root, "lastError"),
                LastAction = GetString(root, "lastAction")
            };
            return true;
        }
        catch (JsonException exception)
        {
            error = $"invalid adoption-read JSON: {exception.Message}";
            return false;
        }
    }

    private static IReadOnlyList<ApAdoptionClearRecord> GetClears(JsonElement root)
    {
        if (!root.TryGetProperty("clears", out var value) || value.ValueKind != JsonValueKind.Array)
            return Array.Empty<ApAdoptionClearRecord>();

        var clears = new List<ApAdoptionClearRecord>();
        foreach (var element in value.EnumerateArray())
        {
            if (element.ValueKind != JsonValueKind.Object)
                continue;

            var actorId = GetInt(element, "actorId");
            var finishTimes = GetInt(element, "finishTimes");
            if (actorId > 0)
                clears.Add(new ApAdoptionClearRecord(actorId, finishTimes));
        }

        return clears;
    }

    private static bool GetBool(JsonElement root, string property)
        => root.TryGetProperty(property, out var value) && value.ValueKind == JsonValueKind.True;

    private static bool? GetNullableBool(JsonElement root, string property)
    {
        if (!root.TryGetProperty(property, out var value))
            return null;

        return value.ValueKind switch
        {
            JsonValueKind.True => true,
            JsonValueKind.False => false,
            _ => null
        };
    }

    private static int GetInt(JsonElement root, string property)
    {
        if (!root.TryGetProperty(property, out var value))
            return 0;

        if (value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out var number))
            return number;

        // Protobuf int64 map values can be serialized as strings by the game runtime.
        if (value.ValueKind == JsonValueKind.String
            && int.TryParse(value.GetString(), out var parsed))
        {
            return parsed;
        }

        return 0;
    }

    private static string GetString(JsonElement root, string property)
        => root.TryGetProperty(property, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString() ?? string.Empty
            : string.Empty;

    private static IReadOnlyList<int> GetIntArray(JsonElement root, string property)
    {
        if (!root.TryGetProperty(property, out var value) || value.ValueKind != JsonValueKind.Array)
            return Array.Empty<int>();

        var items = new List<int>();
        foreach (var element in value.EnumerateArray())
        {
            if (element.ValueKind == JsonValueKind.Number && element.TryGetInt32(out var number))
            {
                if (number > 0)
                    items.Add(number);
            }
            else if (element.ValueKind == JsonValueKind.String
                     && int.TryParse(element.GetString(), out var parsed)
                     && parsed > 0)
            {
                items.Add(parsed);
            }
        }

        return items;
    }
}
