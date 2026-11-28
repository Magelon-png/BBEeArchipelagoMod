using System;
using System.Collections.Generic;
using System.Text.Json;

namespace BbEeArchipelagoMod.Traps;

/// <summary>
/// Trap state returned by <c>js/bbee_traps.js</c> after it applied a decision. It is a
/// delta for pending traps (only consumed stream indexes are removed) and a full
/// replacement for the AP-owned active list, so an item that arrived after the policy
/// call is never lost.
/// </summary>
public sealed class ApTrapStateUpdate
{
    public int RoomCounter { get; init; }
    public string LastRoomKey { get; init; } = string.Empty;
    public IReadOnlyList<int> Consumed { get; init; } = Array.Empty<int>();
    public IReadOnlyList<ApTrapActive> Active { get; init; } = Array.Empty<ApTrapActive>();

    public static bool TryParse(string? json, out ApTrapStateUpdate update, out string error)
    {
        update = new ApTrapStateUpdate();
        error = string.Empty;

        if (string.IsNullOrWhiteSpace(json))
        {
            error = "the trap state is empty";
            return false;
        }

        try
        {
            using var document = JsonDocument.Parse(json);
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                error = "the trap state is not a JSON object";
                return false;
            }

            var consumed = new List<int>();
            if (root.TryGetProperty("consumed", out var consumedElement)
                && consumedElement.ValueKind == JsonValueKind.Array)
            {
                foreach (var item in consumedElement.EnumerateArray())
                {
                    if (item.ValueKind == JsonValueKind.Number
                        && item.TryGetInt32(out var value)
                        && value >= 0)
                    {
                        consumed.Add(value);
                    }
                }
            }

            var active = new List<ApTrapActive>();
            if (root.TryGetProperty("active", out var activeElement)
                && activeElement.ValueKind == JsonValueKind.Array)
            {
                foreach (var element in activeElement.EnumerateArray())
                {
                    if (element.ValueKind != JsonValueKind.Object)
                        continue;

                    var buffId = ReadInt(element, "buffId");
                    if (buffId <= 0)
                    {
                        error = "an active trap has no positive buffId";
                        return false;
                    }

                    active.Add(new ApTrapActive
                    {
                        StreamIndex = ReadInt(element, "streamIndex"),
                        TrapId = ReadString(element, "trapId"),
                        Tier = ReadString(element, "tier"),
                        BuffId = buffId,
                        ExpiresAt = ReadInt(element, "expiresAt"),
                        Severity = ReadInt(element, "severity"),
                        Display = ReadString(element, "display")
                    });
                }
            }

            update = new ApTrapStateUpdate
            {
                RoomCounter = Math.Max(0, ReadInt(root, "roomCounter")),
                LastRoomKey = ReadString(root, "lastRoomKey"),
                Consumed = consumed,
                Active = active
            };
            return true;
        }
        catch (JsonException exception)
        {
            error = $"the trap state is not valid JSON: {exception.Message}";
            return false;
        }
    }

    private static int ReadInt(JsonElement root, string property)
        => root.TryGetProperty(property, out var value)
           && value.ValueKind == JsonValueKind.Number
           && value.TryGetInt32(out var number)
            ? number
            : 0;

    private static string ReadString(JsonElement root, string property)
        => root.TryGetProperty(property, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString() ?? string.Empty
            : string.Empty;
}
