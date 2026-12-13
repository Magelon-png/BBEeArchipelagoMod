using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using BbEeArchipelagoMod.Items;

namespace BbEeArchipelagoMod.Bosses;

/// <summary>
/// Pure parser for the route payload committed by <c>js/bbee_bosses.js</c> (#186). Every
/// numeric range is checked here so a malformed or older JS module can never persist a
/// route outside zones 1–4 or with a guessed boss identity.
/// </summary>
public static class ApBossRouteUpdate
{
    private const int RunIdMaxLength = 96;
    private const int StageIdxMaxLength = 128;
    private const int NameMaxLength = 96;

    public static bool TryParse(
        string? json,
        out ApLedgerBossRoute? route,
        out string error)
    {
        route = null;
        error = string.Empty;

        if (string.IsNullOrWhiteSpace(json))
        {
            error = "the boss route payload is empty";
            return false;
        }

        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(json);
        }
        catch (JsonException exception)
        {
            error = $"the boss route payload is not valid JSON: {exception.Message}";
            return false;
        }

        using (document)
        {
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                error = "the boss route payload is not an object";
                return false;
            }

            var runId = ReadString(root, "runId").Trim();
            if (runId.Length == 0)
            {
                error = "the boss route has no runId";
                return false;
            }

            if (runId.Length > RunIdMaxLength)
                runId = runId[..RunIdMaxLength];

            if (!root.TryGetProperty("entries", out var entriesNode)
                || entriesNode.ValueKind != JsonValueKind.Array)
            {
                error = "the boss route has no entries array";
                return false;
            }

            var entries = new List<ApLedgerBossRouteEntry>();
            var keys = new HashSet<string>(StringComparer.Ordinal);

            foreach (var node in entriesNode.EnumerateArray())
            {
                if (node.ValueKind != JsonValueKind.Object)
                {
                    error = "the boss route contains a non-object entry";
                    return false;
                }

                var phase = ReadInt(node, "phase");
                if (!ApBossRoutePolicy.IsRoutePhase(phase))
                {
                    error = $"the boss route entry phase {phase} is outside " +
                            $"{ApBossRoutePolicy.FirstZone}..{ApBossRoutePolicy.LastZone}";
                    return false;
                }

                var stageIndex = ReadInt(node, "stageIndex");
                if (stageIndex <= 0 || stageIndex > 64)
                {
                    error = $"the boss route entry stage {stageIndex} is outside 1..64";
                    return false;
                }

                var roomType = ReadInt(node, "roomType");
                if (!ApBossRoutePolicy.IsRouteRoomType(roomType))
                {
                    error = $"the boss route entry room type {roomType} is not Boss/FinalBoss";
                    return false;
                }

                var theme = ReadInt(node, "theme");
                if (theme < 0 || theme > 100000)
                {
                    error = $"the boss route entry theme {theme} is outside 0..100000";
                    return false;
                }

                var stageIdx = ReadString(node, "stageIdx").Trim();
                if (stageIdx.Length == 0 || stageIdx.Length > StageIdxMaxLength)
                {
                    error = "the boss route entry stageIdx is empty or too long";
                    return false;
                }

                var bossId = ReadInt(node, "bossId");
                if (bossId <= 0)
                {
                    error = $"the boss route entry bossId {bossId} is not positive";
                    return false;
                }

                var name = ReadString(node, "name").Trim();
                if (name.Length > NameMaxLength)
                    name = name[..NameMaxLength];

                var key = $"{phase}:{stageIndex}:{roomType}:{theme}";
                if (!keys.Add(key))
                {
                    error = $"the boss route repeats {key}";
                    return false;
                }

                entries.Add(new ApLedgerBossRouteEntry
                {
                    Phase = phase,
                    StageIndex = stageIndex,
                    RoomType = roomType,
                    Theme = theme,
                    StageIdx = stageIdx,
                    BossId = bossId,
                    Name = name
                });
            }

            if (entries.Count == 0)
            {
                error = "the boss route has no valid entries";
                return false;
            }

            if (entries.Count > ApBossRoutePolicy.MaxEntries)
            {
                error = $"the boss route has {entries.Count} entries " +
                        $"(max {ApBossRoutePolicy.MaxEntries})";
                return false;
            }

            route = new ApLedgerBossRoute
            {
                RunId = runId,
                ActorId = ReadInt(root, "actorId"),
                DungeonId = ReadInt(root, "dungeonId"),
                ModeId = ReadInt(root, "modeId"),
                Seed = ReadLong(root, "seed"),
                Entries = entries
                    .OrderBy(entry => entry.Phase)
                    .ThenBy(entry => entry.StageIndex)
                    .ThenBy(entry => entry.RoomType)
                    .ThenBy(entry => entry.Theme)
                    .ToList()
            };
            return true;
        }
    }

    private static int ReadInt(JsonElement root, string property)
    {
        if (!root.TryGetProperty(property, out var value))
            return 0;

        if (value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out var number))
            return number;

        if (value.ValueKind == JsonValueKind.String
            && int.TryParse(
                value.GetString(),
                NumberStyles.Integer,
                CultureInfo.InvariantCulture,
                out number))
        {
            return number;
        }

        return 0;
    }

    private static long ReadLong(JsonElement root, string property)
    {
        if (!root.TryGetProperty(property, out var value))
            return 0;

        if (value.ValueKind == JsonValueKind.Number && value.TryGetInt64(out var number))
            return number;

        if (value.ValueKind == JsonValueKind.String
            && long.TryParse(
                value.GetString(),
                NumberStyles.Integer,
                CultureInfo.InvariantCulture,
                out number))
        {
            return number;
        }

        return 0;
    }

    private static string ReadString(JsonElement root, string property)
        => root.TryGetProperty(property, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString() ?? string.Empty
            : string.Empty;
}
