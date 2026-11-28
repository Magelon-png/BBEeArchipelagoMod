using System.Collections.Generic;
using System.Text.Json;

namespace BbEeArchipelagoMod.Fillers;

/// <summary>
/// Parses the <c>FillerState</c>/<c>filler.apply</c> payload produced by
/// <c>js/bbee_filler.js</c> (#80). Only the consumed stream indexes cross the boundary:
/// the JS already applied the game effects and reports exactly what it used, so the
/// ledger removes one buffered receipt per index and never re-applies a charge.
/// </summary>
public static class ApFillerStateUpdate
{
    public sealed class Update
    {
        private static readonly JsonSerializerOptions JsonOptions = new()
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase
        };

        /// <summary>Stream indexes the JS applied; the ledger must remove them.</summary>
        public List<int> Consumed { get; } = new();

        /// <summary>Optional human-readable summary for the AP log.</summary>
        public string Action { get; set; } = string.Empty;

        /// <summary>Round-trips through <see cref="TryParse"/> (the C# commit path).</summary>
        public string ToJson()
            => JsonSerializer.Serialize(new { consumed = Consumed, action = Action }, JsonOptions);
    }

    public static bool TryParse(string? json, out Update update, out string error)
    {
        update = new Update();
        error = string.Empty;

        if (string.IsNullOrWhiteSpace(json))
        {
            error = "the filler state payload is empty";
            return false;
        }

        try
        {
            using var document = JsonDocument.Parse(json);
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                error = "the filler state payload is not a JSON object";
                return false;
            }

            if (root.TryGetProperty("action", out var action)
                && action.ValueKind == JsonValueKind.String)
            {
                update.Action = action.GetString() ?? string.Empty;
            }

            if (!root.TryGetProperty("consumed", out var consumed))
                return true;

            if (consumed.ValueKind != JsonValueKind.Array)
            {
                error = "the filler state 'consumed' field is not an array";
                return false;
            }

            foreach (var element in consumed.EnumerateArray())
            {
                if (element.ValueKind != JsonValueKind.Number
                    || !element.TryGetInt32(out var index))
                {
                    error = "the filler state 'consumed' field contains a non-integer index";
                    return false;
                }

                if (index >= 0 && !update.Consumed.Contains(index))
                    update.Consumed.Add(index);
            }

            return true;
        }
        catch (JsonException exception)
        {
            error = $"invalid filler state JSON: {exception.Message}";
            return false;
        }
    }
}
