using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;

namespace BbEeArchipelagoMod.Traps;

/// <summary>One Archipelago trap duration tier (discovery 23 §6.2).</summary>
public enum ApTrapTier
{
    /// <summary>Not a trap tier.</summary>
    None,

    /// <summary>Five room finishes.</summary>
    Short,

    /// <summary>One to five distinct debuffs, each for five room finishes (#159).</summary>
    Burst,

    /// <summary>Until the current dungeon phase changes. Legacy only (#159).</summary>
    Zone,

    /// <summary>Until the Breed run ends.</summary>
    Run
}

/// <summary>
/// One pool-1 debuff from <c>Data/traps.json</c>. Game ids live in this mod file, never in
/// the AP world; the world only sends one of the three trap item keys (#79).
/// </summary>
public sealed class ApTrapDefinition
{
    public ApTrapDefinition(
        string id,
        string display,
        int severity,
        IReadOnlyList<ApTrapTier> tiers,
        string message,
        int buffId,
        bool disabled)
    {
        Id = id;
        Display = display;
        Severity = severity;
        Tiers = tiers;
        Message = message;
        BuffId = buffId;
        Disabled = disabled;
    }

    public string Id { get; }
    public string Display { get; }
    public int Severity { get; }
    public IReadOnlyList<ApTrapTier> Tiers { get; }
    public string Message { get; }
    public int BuffId { get; }

    /// <summary>
    /// Kept in the catalog for documentation/diagnostics but never selected; an active
    /// row is expired at the next safe boundary. No shipped entry sets it. It exists for
    /// local overrides and for disabling a debuff after a safety finding (for example, an
    /// effect whose spawned actors can block room completion).
    /// </summary>
    public bool Disabled { get; }

    public bool Allows(ApTrapTier tier) => Tiers.Contains(tier);

    public override string ToString() => $"{Id}:{BuffId}(S{Severity})";
}

/// <summary>
/// Pure parser for the embedded/overridable trap catalog. Invalid entries are skipped and
/// reported so a bad local override never removes every usable trap. The live
/// <c>Xlsx.BreedDungeonSanBuffLevelConf</c> and localization check is JavaScript-side
/// (the C# assembly has no game table access on the test path).
/// </summary>
public sealed class ApTrapCatalog
{
    public const int CurrentVersion = 1;

    /// <summary>Valid <c>severity</c> range in <c>Data/traps.json</c> (1..3).</summary>
    public const int MinSeverity = 1;
    public const int MaxSeverity = 3;

    private ApTrapCatalog(IReadOnlyList<ApTrapDefinition> traps, IReadOnlyList<string> warnings)
    {
        Traps = traps;
        Warnings = warnings;
        _byId = traps.ToDictionary(trap => trap.Id, StringComparer.Ordinal);
    }

    public IReadOnlyList<ApTrapDefinition> Traps { get; }
    public IReadOnlyList<string> Warnings { get; }

    private readonly Dictionary<string, ApTrapDefinition> _byId;

    public bool TryGet(string? id, out ApTrapDefinition trap)
    {
        if (!string.IsNullOrEmpty(id) && _byId.TryGetValue(id, out var found))
        {
            trap = found;
            return true;
        }

        trap = null!;
        return false;
    }

    public static ApTrapCatalog Parse(string? json, out IReadOnlyList<string> warnings)
    {
        var skipped = new List<string>();
        warnings = skipped;

        if (string.IsNullOrWhiteSpace(json))
            throw new FormatException("the trap catalog is empty");

        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;
        if (root.ValueKind != JsonValueKind.Object)
            throw new FormatException("the trap catalog is not a JSON object");

        var version = ReadInt(root, "version");
        if (version != CurrentVersion)
            throw new FormatException($"trap catalog version {version} is not supported (expected {CurrentVersion})");

        if (!root.TryGetProperty("traps", out var trapsElement) || trapsElement.ValueKind != JsonValueKind.Array)
            throw new FormatException("the trap catalog has no traps array");

        var traps = new List<ApTrapDefinition>();
        var ids = new HashSet<string>(StringComparer.Ordinal);
        var buffIds = new HashSet<int>();

        foreach (var element in trapsElement.EnumerateArray())
        {
            if (element.ValueKind != JsonValueKind.Object)
            {
                skipped.Add("skipped a trap entry that is not an object");
                continue;
            }

            var id = ReadString(element, "id").Trim();
            if (string.IsNullOrEmpty(id))
            {
                skipped.Add("skipped a trap with an empty id");
                continue;
            }

            if (!ids.Add(id))
            {
                skipped.Add($"skipped duplicate trap id '{id}'");
                continue;
            }

            var display = ReadString(element, "display").Trim();
            if (display.Length == 0)
            {
                skipped.Add($"skipped trap '{id}': display is empty");
                continue;
            }

            var severity = ReadInt(element, "severity");
            if (severity < MinSeverity || severity > MaxSeverity)
            {
                skipped.Add($"skipped trap '{id}': severity {severity} is outside {MinSeverity}..{MaxSeverity}");
                continue;
            }

            if (!TryReadTiers(element, out var tiers, out var tierError))
            {
                skipped.Add($"skipped trap '{id}': {tierError}");
                continue;
            }

            if (!TryReadBuffId(element, out var buffId, out var effectError))
            {
                skipped.Add($"skipped trap '{id}': {effectError}");
                continue;
            }

            if (!buffIds.Add(buffId))
            {
                skipped.Add($"skipped trap '{id}': buffId {buffId} is already used by another trap");
                continue;
            }

            var message = ReadString(element, "message").Trim();
            if (message.Length == 0)
                message = "Trap: " + display + " {duration}.";

            var disabled = ReadBool(element, "disabled");
            traps.Add(new ApTrapDefinition(id, display, severity, tiers, message, buffId, disabled));
        }

        if (traps.Count == 0)
            throw new FormatException("the trap catalog has no valid trap entries");

        return new ApTrapCatalog(traps, skipped);
    }

    public static ApTrapTier ParseTier(string? value)
        => value switch
        {
            "short" => ApTrapTier.Short,
            "burst" => ApTrapTier.Burst,
            "zone" => ApTrapTier.Zone,
            "run" => ApTrapTier.Run,
            _ => ApTrapTier.None
        };

    public static string TierName(ApTrapTier tier)
        => tier switch
        {
            ApTrapTier.Short => "short",
            ApTrapTier.Burst => "burst",
            ApTrapTier.Zone => "zone",
            ApTrapTier.Run => "run",
            _ => string.Empty
        };

    public static string DurationText(ApTrapTier tier)
        => tier switch
        {
            ApTrapTier.Short => "for 5 rooms",
            ApTrapTier.Burst => "for 5 rooms",
            ApTrapTier.Zone => "until the end of this zone",
            ApTrapTier.Run => "until the end of this run",
            _ => string.Empty
        };

    private static bool TryReadTiers(JsonElement root, out IReadOnlyList<ApTrapTier> tiers, out string error)
    {
        tiers = Array.Empty<ApTrapTier>();
        error = string.Empty;

        if (!root.TryGetProperty("tiers", out var element) || element.ValueKind != JsonValueKind.Array)
        {
            error = "tiers must be an array";
            return false;
        }

        var parsed = new List<ApTrapTier>();
        foreach (var item in element.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.String)
            {
                error = "tiers must contain strings";
                return false;
            }

            var tier = ParseTier(item.GetString());
            if (tier == ApTrapTier.None)
            {
                error = $"unknown tier '{item.GetString()}'";
                return false;
            }

            if (!parsed.Contains(tier))
                parsed.Add(tier);
        }

        if (parsed.Count == 0)
        {
            error = "tiers must not be empty";
            return false;
        }

        tiers = parsed;
        return true;
    }

    private static bool TryReadBuffId(JsonElement root, out int buffId, out string error)
    {
        buffId = 0;
        error = string.Empty;

        if (!root.TryGetProperty("effects", out var effects) || effects.ValueKind != JsonValueKind.Array)
        {
            error = "effects must be an array";
            return false;
        }

        var count = 0;
        foreach (var effect in effects.EnumerateArray())
        {
            if (effect.ValueKind != JsonValueKind.Object)
            {
                error = "effects must contain objects";
                return false;
            }

            var kind = ReadString(effect, "kind");
            if (!string.Equals(kind, "san_debuff", StringComparison.Ordinal))
            {
                error = $"effect kind '{kind}' is not supported in V1";
                return false;
            }

            var candidate = ReadInt(effect, "buffId");
            if (candidate <= 0)
            {
                error = "san_debuff buffId must be positive";
                return false;
            }

            if (count > 0)
            {
                error = "V1 traps must have exactly one effect";
                return false;
            }

            buffId = candidate;
            count++;
        }

        if (count == 0)
        {
            error = "effects must not be empty";
            return false;
        }

        return true;
    }

    private static bool ReadBool(JsonElement root, string property)
        => root.TryGetProperty(property, out var value) && value.ValueKind == JsonValueKind.True;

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
