using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using BbEeArchipelagoMod.Dlc;
using BbEeArchipelagoMod.Potential;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace BbEeArchipelagoMod.Client;

/// <summary>
/// Compiled-in expectations for the mod side of the <c>slot_data</c> contract
/// (docs/reference/63-slot-data.md). The three version constants come from the
/// generated <c>ApClient/Generated/ApClientVersions.g.cs</c> file, which is produced
/// from <c>worlds/bbee/version.py</c>; the world is the single source of truth for
/// the version numbers. A world release that changes any id/catalog shape must bump
/// <c>schema_version</c> or <c>catalog_version</c> so this validator can block instead
/// of misreading a seed.
/// </summary>
public static partial class ApSlotDataContract
{
    public const int ActorCount = 17;
    public const int ItemCount = 244;

    public const int LocationCount = 356;

    public const long ItemIdMin = 6200001;
    public const long ItemIdMax = 6208999;
    public const long LocationIdMin = 6300001;
    public const long LocationIdMax = 6306999;

    public const long RetiredItemId = 6200018;
    public const long RetiredLocationId = 6307001;
    public const string RetiredItemKey = "bbee_item_bootstrap_character";
    public const string RetiredLocationKey = "bbee_start";

    /// <summary>
    /// Location ids/keys removed by a catalog bump. Catalog 1.2.0 retired the bootstrap
    /// location, Mind Upgrade level 1 (#116) and the three quest-granted crystal
    /// locations (#115). They are never reused.
    /// </summary>
    public static readonly IReadOnlySet<long> RetiredLocationIds = new HashSet<long>
    {
        6307001L, // bbee_start (pre-V1 bootstrap)
        6304001L, // bbee_mind_level_1 (#116)
        6306019L, // bbee_mind_crystal_24 (#115)
        6306022L, // bbee_mind_crystal_33 (#115)
        6306033L  // bbee_mind_crystal_45 (#115)
    };

    public static readonly IReadOnlySet<string> RetiredLocationKeys =
        new HashSet<string>(StringComparer.Ordinal)
        {
            "bbee_start",
            "bbee_mind_level_1",
            "bbee_mind_crystal_24",
            "bbee_mind_crystal_33",
            "bbee_mind_crystal_45"
        };

    public const int CollabActorIcey = 103701;
    public const int CollabActorPrisoner = 103801;

    /// <summary>
    /// Lowercase <c>character_list</c> key to actor id. It is the same naming
    /// scheme as <c>starting_character</c> and <c>goal_specific_character</c>.
    /// </summary>
    public static readonly IReadOnlyDictionary<string, int> CharacterOptionActors =
        new Dictionary<string, int>(StringComparer.Ordinal)
        {
            ["ragna"] = 100101,
            ["jin"] = 100201,
            ["noel"] = 100301,
            ["rachel"] = 100401,
            ["taokaka"] = 100501,
            ["hakumen"] = 101101,
            ["hazama"] = 101401,
            ["platinum"] = 101801,
            ["bullet"] = 102201,
            ["kokonoe"] = 102501,
            ["lambda"] = 102801,
            ["hibiki"] = 102901,
            ["naoto"] = 103101,
            ["es"] = 103401,
            ["mai"] = 103501,
            ["icey"] = 103701,
            ["prisoner"] = 103801
        };

    public static readonly ApWorldVersion InstalledWorldVersion =
        ApWorldVersion.ParseContract(WorldVersion);
}

/// <summary>
/// A semantic <c>world_version</c>. Major must match. Within a major version the
/// policy is direction-aware: an older or newer patch is silent, an older server
/// minor is silent (this client understands older data), and only a newer server
/// minor warns because the seed may use features this client does not know.
/// </summary>
public readonly record struct ApWorldVersion(int Major, int Minor, int Patch)
    : IComparable<ApWorldVersion>
{
    public static bool TryParse(string? text, out ApWorldVersion version)
    {
        version = default;
        if (string.IsNullOrWhiteSpace(text))
            return false;

        var parts = text.Split('.');
        if (parts.Length != 3)
            return false;

        var numbers = new int[3];
        for (var index = 0; index < 3; index++)
        {
            if (!int.TryParse(
                    parts[index],
                    NumberStyles.None,
                    CultureInfo.InvariantCulture,
                    out numbers[index]))
            {
                return false;
            }
        }

        version = new ApWorldVersion(numbers[0], numbers[1], numbers[2]);
        return true;
    }

    public static ApWorldVersion ParseContract(string text)
        => TryParse(text, out var version)
            ? version
            : throw new FormatException($"'{text}' is not a semantic version");

    public bool IsCompatibleWith(ApWorldVersion installed) => Major == installed.Major;

    public int CompareTo(ApWorldVersion other)
    {
        var major = Major.CompareTo(other.Major);
        if (major != 0)
            return major;

        var minor = Minor.CompareTo(other.Minor);
        return minor != 0 ? minor : Patch.CompareTo(other.Patch);
    }

    public override string ToString()
        => $"{Major.ToString(CultureInfo.InvariantCulture)}." +
           $"{Minor.ToString(CultureInfo.InvariantCulture)}." +
           $"{Patch.ToString(CultureInfo.InvariantCulture)}";
}

/// <summary>The logic-neutral world options published in <c>slot_data.options</c>.</summary>
public sealed class ApSlotOptions
{
    public const string GoalConditionDistinctCharacters = "distinct_characters";
    public const string GoalConditionSpecificCharacter = "specific_character";
    public const string GoalConditionTotalClears = "total_clears";

    public const string GoalDifficultyAny = "any";
    public const string GoalDifficultyNormal = "normal";
    public const string GoalDifficultyAdvanced = "advanced";
    public const string GoalDifficultyExtreme = "extreme";

    public const string CharacterSelectionAll = "all";
    public const string CharacterSelectionRandom = "random";
    public const string CharacterSelectionManual = "manual";

    public ApSlotOptions(
        string accessibility,
        string difficultyModel,
        bool includeCollabCharacters,
        IReadOnlyList<string> dlcOwned,
        int trapPercentage,
        bool deathLink,
        string potentialHandling = ApPotentialMode.AddToPool,
        bool difficultyUnlocks = false,
        int startingMinimumEntropy = 100,
        int progressiveEntropyStep = 10,
        int progressiveEntropyItems = 10,
        string victoryCondition = GoalConditionDistinctCharacters,
        int goalCharacterCount = 3,
        int goalSpecificCharacter = 0,
        int goalClearCount = 3,
        string goalMinimumDifficulty = GoalDifficultyAny,
        int goalMinimumHeat = 0,
        string characterSelection = CharacterSelectionAll,
        int characterCount = 17,
        IReadOnlyList<string>? characterList = null)
    {
        Accessibility = accessibility ?? string.Empty;
        DifficultyModel = difficultyModel ?? string.Empty;
        IncludeCollabCharacters = includeCollabCharacters;
        DlcOwned = dlcOwned ?? Array.Empty<string>();
        TrapPercentage = trapPercentage;
        DeathLink = deathLink;
        PotentialHandling = ApPotentialMode.Normalize(potentialHandling);
        DifficultyUnlocks = difficultyUnlocks;
        StartingMinimumEntropy = startingMinimumEntropy;
        ProgressiveEntropyStep = progressiveEntropyStep;
        ProgressiveEntropyItems = string.Equals(
            DifficultyModel,
            "progressive_entropy",
            StringComparison.Ordinal)
            ? progressiveEntropyItems
            : 0;
        VictoryCondition = IsKnownGoalCondition(victoryCondition)
            ? victoryCondition
            : GoalConditionDistinctCharacters;
        GoalCharacterCount = goalCharacterCount;
        GoalSpecificCharacter = goalSpecificCharacter;
        GoalClearCount = goalClearCount;
        GoalMinimumDifficulty = IsKnownGoalDifficulty(goalMinimumDifficulty)
            ? goalMinimumDifficulty
            : GoalDifficultyAny;
        GoalMinimumHeat = Math.Clamp(goalMinimumHeat, 0, 100);
        CharacterSelection = IsKnownCharacterSelection(characterSelection)
            ? characterSelection
            : CharacterSelectionAll;
        CharacterCount = Math.Clamp(characterCount, 1, 17);
        CharacterList = characterList ?? Array.Empty<string>();
    }

    public string Accessibility { get; }
    public string DifficultyModel { get; }
    public bool IncludeCollabCharacters { get; }
    public IReadOnlyList<string> DlcOwned { get; }
    public int TrapPercentage { get; }
    public bool DeathLink { get; }

    /// <summary>The seed's <c>potential_handling</c> mode (#138).</summary>
    public string PotentialHandling { get; }

    /// <summary>True when Advanced/Normal are item-gated (#108 mode ladder).</summary>
    public bool DifficultyUnlocks { get; }

    /// <summary>The shared Entropy floor before any regulator copy (0..100).</summary>
    public int StartingMinimumEntropy { get; }

    /// <summary>How much one regulator copy lowers the floor (5 or 10).</summary>
    public int ProgressiveEntropyStep { get; }

    /// <summary>
    /// How many Progressive entropy reduction items this seed places. Always 0 for a
    /// <c>normal</c> seed (#170); a legacy normal payload's 10 is accepted but
    /// normalized to 0.
    /// </summary>
    public int ProgressiveEntropyItems { get; }

    /// <summary>The seed's victory condition (#149).</summary>
    public string VictoryCondition { get; }

    /// <summary>Required distinct characters for the <c>distinct_characters</c> goal.</summary>
    public int GoalCharacterCount { get; }

    /// <summary>The resolved goal actor for <c>specific_character</c>, else 0.</summary>
    public int GoalSpecificCharacter { get; }

    /// <summary>Required clears for the <c>total_clears</c> goal.</summary>
    public int GoalClearCount { get; }

    /// <summary>The lowest run difficulty that counts (<c>any</c>/<c>normal</c>/…).</summary>
    public string GoalMinimumDifficulty { get; }

    /// <summary>The minimum run Entropy total (0..100) that counts.</summary>
    public int GoalMinimumHeat { get; }

    /// <summary>How the seed picked its included characters (#153).</summary>
    public string CharacterSelection { get; }

    /// <summary>The requested random-selection size; ignored by all/manual.</summary>
    public int CharacterCount { get; }

    /// <summary>The normalized lowercase manual selection keys, sorted by the world.</summary>
    public IReadOnlyList<string> CharacterList { get; }

    public static bool IsKnownCharacterSelection(string? value)
        => value is CharacterSelectionAll
            or CharacterSelectionRandom
            or CharacterSelectionManual;

    public static bool IsKnownGoalCondition(string? value)
        => value is GoalConditionDistinctCharacters
            or GoalConditionSpecificCharacter
            or GoalConditionTotalClears;

    public static bool IsKnownGoalDifficulty(string? value)
        => value is GoalDifficultyAny
            or GoalDifficultyNormal
            or GoalDifficultyAdvanced
            or GoalDifficultyExtreme;

    public bool IsModeLadder => DifficultyUnlocks;

    public bool IsAccessibilityFull
        => string.Equals(Accessibility, "full", StringComparison.Ordinal);

    public bool IsNormalDifficulty
        => string.Equals(DifficultyModel, "normal", StringComparison.Ordinal);

    /// <summary>
    /// True when the seed asks the mod to apply the progressive Entropy setup (#108).
    /// The logic is identical to <c>normal</c>; only the client behaviour differs.
    /// </summary>
    public bool IsProgressiveEntropy
        => string.Equals(DifficultyModel, "progressive_entropy", StringComparison.Ordinal);

    public bool IsAutoGrant
        => ApPotentialMode.IsAutoGrant(PotentialHandling);
}

/// <summary>
/// One validated, immutable <c>slot_data</c> payload. The world publishes id maps; the
/// mod maps every id through them and never guesses a number (issue #73).
/// </summary>
public sealed class ApSlotData
{
    internal ApSlotData(
        int schemaVersion,
        ApWorldVersion worldVersion,
        int catalogVersion,
        int startingCharacter,
        IReadOnlyList<int> characters,
        IReadOnlyList<int> dlcCharacters,
        bool deathLink,
        ApSlotOptions options,
        IReadOnlyDictionary<long, string> itemIds,
        IReadOnlyDictionary<string, string> itemKeys,
        IReadOnlyDictionary<long, string> locationIds,
        IReadOnlyDictionary<string, string> locationKeys,
        IReadOnlyDictionary<string, string> trapItems,
        IReadOnlyDictionary<int, string> zoneAccessItems,
        IReadOnlySet<int> knownActors,
        int eligibleCharacters)
    {
        SchemaVersion = schemaVersion;
        WorldVersion = worldVersion;
        CatalogVersion = catalogVersion;
        StartingCharacter = startingCharacter;
        Characters = characters;
        DlcCharacters = dlcCharacters;
        DeathLink = deathLink;
        Options = options;
        ItemIds = itemIds;
        ItemKeys = itemKeys;
        LocationIds = locationIds;
        LocationKeys = locationKeys;
        TrapItems = trapItems;
        ZoneAccessItems = zoneAccessItems;
        KnownActors = knownActors;
        EligibleCharacters = eligibleCharacters;
    }

    public int SchemaVersion { get; }
    public ApWorldVersion WorldVersion { get; }
    public int CatalogVersion { get; }
    public int StartingCharacter { get; }
    public IReadOnlyList<int> Characters { get; }
    public IReadOnlyList<int> DlcCharacters { get; }
    public bool DeathLink { get; }
    public ApSlotOptions Options { get; }
    public IReadOnlyDictionary<long, string> ItemIds { get; }
    public IReadOnlyDictionary<string, string> ItemKeys { get; }
    public IReadOnlyDictionary<long, string> LocationIds { get; }
    public IReadOnlyDictionary<string, string> LocationKeys { get; }
    public IReadOnlyDictionary<string, string> TrapItems { get; }
    public IReadOnlyDictionary<int, string> ZoneAccessItems { get; }
    public IReadOnlySet<int> KnownActors { get; }

    /// <summary>The number of characters the options entitle (before the seed subset).</summary>
    public int EligibleCharacters { get; }

    public bool TryGetItemKey(long itemId, out string key)
        => ItemIds.TryGetValue(itemId, out key!);

    public bool TryGetLocationKey(long locationId, out string key)
        => LocationIds.TryGetValue(locationId, out key!);

    public bool ContainsLocation(long locationId) => LocationIds.ContainsKey(locationId);

    public string Describe()
    {
        var included = Characters.Count + 1;
        return $"schema={SchemaVersion} world={WorldVersion} catalog={CatalogVersion} " +
               $"starting={StartingCharacter} characters={Characters.Count} " +
               $"dlc={DlcCharacters.Count} deathLink={DeathLink} " +
               $"selection={Options.CharacterSelection} eligible={EligibleCharacters} " +
               $"included={included} excluded={EligibleCharacters - included} " +
               $"potentialHandling={Options.PotentialHandling} " +
               $"goal={Options.VictoryCondition} " +
               $"items={ItemIds.Count} locations={LocationIds.Count}";
    }

    public static bool TryParse(
        IReadOnlyDictionary<string, object>? raw,
        ApDlcCatalog dlc,
        out ApSlotData data,
        out ApSlotDataError error,
        out string? warning)
        => TryParse(raw, dlc, ApSlotDataContract.InstalledWorldVersion, out data, out error, out warning);

    public static bool TryParse(
        IReadOnlyDictionary<string, object>? raw,
        ApDlcCatalog dlc,
        ApWorldVersion installedWorld,
        out ApSlotData data,
        out ApSlotDataError error,
        out string? warning)
    {
        data = null!;
        warning = null;
        error = default;

        if (dlc == null)
            return Fail(out error, "dlc", "the mod's DLC table is unavailable");

        if (raw == null)
        {
            return Fail(
                out error,
                "missing",
                "The server did not send slot_data. This mod only supports BlazBlue Entropy " +
                "Effect seeds generated by the bbee apworld.");
        }

        JObject root;
        try
        {
            root = ToJObject(raw);
        }
        catch (Exception exception)
        {
            return Fail(out error, "shape", $"slot_data is not a JSON object: {exception.Message}");
        }

        if (!RequireExactFields(root, RequiredFields, OptionalFields, "slot_data", out error))
            return false;

        if (!TryReadInt(root, "schema_version", "schema_version", out var schemaVersion, out error)
            || !TryReadString(root, "world_version", "world_version", out var worldVersionText, out error)
            || !TryReadInt(root, "catalog_version", "catalog_version", out var catalogVersion, out error))
        {
            return false;
        }

        if (schemaVersion != ApSlotDataContract.SchemaVersion)
        {
            return Fail(
                out error,
                "schema_version",
                $"Unsupported slot_data schema {schemaVersion}; this mod supports " +
                $"{ApSlotDataContract.SchemaVersion}. Update the mod or use a seed from the " +
                "matching apworld.");
        }

        if (!ApWorldVersion.TryParse(worldVersionText, out var worldVersion))
        {
            return Fail(
                out error,
                "world_version",
                $"slot_data.world_version '{worldVersionText}' is not a semantic version " +
                "(expected major.minor.patch).");
        }

        if (!worldVersion.IsCompatibleWith(installedWorld))
        {
            return Fail(
                out error,
                "world_version",
                $"World version mismatch: the seed was generated by apworld {worldVersion}, but " +
                $"this mod was built for apworld {installedWorld}. Major versions must match; " +
                "update the mod or use a matching apworld seed.");
        }

        // Same major. Only a newer server minor may carry features this client does
        // not know; an older minor or any patch difference is compatible silently.
        if (worldVersion.Minor > installedWorld.Minor)
        {
            warning =
                $"The seed uses apworld {worldVersion}, which is newer than this mod's " +
                $"apworld {installedWorld}. The mod should be updated to use the new " +
                "features; continuing without blocking item flow.";
        }

        if (catalogVersion != ApSlotDataContract.CatalogVersion)
        {
            return Fail(
                out error,
                "catalog_version",
                $"Unsupported catalog version {catalogVersion}; this mod supports " +
                $"{ApSlotDataContract.CatalogVersion}. Update the mod or use a seed from the " +
                "matching apworld.");
        }

        if (!TryReadIdMap(root["item_ids"], "item_ids", out var itemIds, out error)
            || !TryReadNameMap(root["item_keys"], "item_keys", out var itemKeys, out error)
            || !TryReadIdMap(root["location_ids"], "location_ids", out var locationIds, out error)
            || !TryReadNameMap(root["location_keys"], "location_keys", out var locationKeys, out error))
        {
            return false;
        }

        if (itemIds.Count != ApSlotDataContract.ItemCount)
        {
            return Fail(
                out error,
                "item_ids",
                $"item_ids has {itemIds.Count} entries; catalog {catalogVersion} requires " +
                $"{ApSlotDataContract.ItemCount}.");
        }

        if (locationIds.Count != ApSlotDataContract.LocationCount)
        {
            return Fail(
                out error,
                "location_ids",
                $"location_ids has {locationIds.Count} entries; catalog {catalogVersion} requires " +
                $"{ApSlotDataContract.LocationCount}.");
        }

        if (!RequireSameKeySet(itemIds, itemKeys, "item_ids", "item_keys", out error)
            || !RequireSameKeySet(locationIds, locationKeys, "location_ids", "location_keys", out error))
        {
            return false;
        }

        if (itemIds.ContainsKey(ApSlotDataContract.RetiredItemId)
            || itemIds.Values.Contains(ApSlotDataContract.RetiredItemKey, StringComparer.Ordinal))
        {
            return Fail(out error, "retired", "slot_data contains a retired item id or key.");
        }

        if (locationIds.Keys.Any(ApSlotDataContract.RetiredLocationIds.Contains)
            || locationIds.Values.Any(ApSlotDataContract.RetiredLocationKeys.Contains))
        {
            return Fail(out error, "retired", "slot_data contains a retired location id or key.");
        }

        if (!ValidateItemFamilies(itemIds, out var knownActors, out error))
            return false;

        if (!ValidateLocationFamilies(locationIds, knownActors, out var crystalLocationIds, out error))
            return false;

        if (!ValidateCrystalItemLocationPairing(itemIds, crystalLocationIds, out error))
            return false;

        if (!TryReadInt(root, "starting_character", "starting_character", out var starting, out error)
            || !TryReadIntArray(root["characters"], "characters", out var characters, out error)
            || !TryReadIntArray(root["dlc_characters"], "dlc_characters", out var dlcCharacters, out error))
        {
            return false;
        }

        bool? deathLink = null;
        if (root["death_link"] != null)
        {
            if (!TryReadBool(root, "death_link", "death_link", out var parsedDeathLink, out error))
                return false;

            deathLink = parsedDeathLink;
        }

        if (characters.Contains(starting))
        {
            return Fail(
                out error,
                "starting_character",
                "starting_character must not appear in characters.");
        }

        var included = new HashSet<int>(characters) { starting };
        foreach (var actor in included)
        {
            if (!knownActors.Contains(actor))
            {
                return Fail(
                    out error,
                    "characters",
                    $"actor {actor} has no character item in item_ids.");
            }
        }

        if (!ValidateOptions(
                root["options"],
                starting,
                included,
                knownActors,
                dlc,
                deathLink,
                out var options,
                out var eligibleCharacters,
                out var optionsWarning,
                out error))
        {
            return false;
        }

        if (!string.IsNullOrEmpty(optionsWarning))
        {
            warning = string.IsNullOrEmpty(warning)
                ? optionsWarning
                : warning + " " + optionsWarning;
        }

        if (!ValidateDlcEntitlement(starting, included, dlcCharacters, options, dlc, out error))
            return false;

        if (!TryReadTrapItems(root["trap_items"], itemIds, out var trapItems, out error)
            || !TryReadZoneAccess(root["zone_access_items"], itemIds, out var zoneAccess, out error))
        {
            return false;
        }

        data = new ApSlotData(
            schemaVersion,
            worldVersion,
            catalogVersion,
            starting,
            characters,
            dlcCharacters,
            options.DeathLink,
            options,
            itemIds,
            itemKeys,
            locationIds,
            locationKeys,
            trapItems,
            zoneAccess,
            knownActors,
            eligibleCharacters);

        return true;
    }

    /// <summary>Convenience overload for tests and the fixture exporter.</summary>
    public static bool TryParseJson(
        string? json,
        ApDlcCatalog dlc,
        out ApSlotData data,
        out ApSlotDataError error,
        out string? warning)
    {
        data = null!;
        error = default;
        warning = null;

        if (string.IsNullOrWhiteSpace(json))
        {
            return Fail(out error, "missing", "slot_data is empty");
        }

        try
        {
            var token = JToken.Parse(json);
            if (token is not JObject root)
            {
                return Fail(out error, "shape", "slot_data is not a JSON object");
            }

            var raw = new Dictionary<string, object>(StringComparer.Ordinal);
            foreach (var property in root.Properties())
                raw[property.Name] = property.Value;

            return TryParse(raw, dlc, out data, out error, out warning);
        }
        catch (JsonException exception)
        {
            return Fail(out error, "shape", $"slot_data is not valid JSON: {exception.Message}");
        }
    }

    // ---------------------------------------------------------------- validation

    private static readonly string[] RequiredFields =
    {
        "schema_version",
        "world_version",
        "catalog_version",
        "starting_character",
        "characters",
        "dlc_characters",
        "options",
        "item_ids",
        "item_keys",
        "location_ids",
        "location_keys",
        "trap_items",
        "zone_access_items"
    };

    /// <summary>
    /// Backward-compatible fields added by a later world minor release. They are
    /// validated when present and defaulted when absent, so an older seed of the same
    /// major version keeps working.
    /// </summary>
    private static readonly string[] OptionalFields = { "death_link" };

    private static readonly string[] RequiredOptionFields =
    {
        "accessibility",
        "difficulty_model",
        "include_collab_characters",
        "dlc_owned",
        "trap_percentage"
    };

    private static readonly string[] OptionalOptionFields =
    {
        "death_link",
        "potential_handling",
        "difficulty_unlocks",
        "starting_minimum_entropy",
        "progressive_entropy_step",
        "progressive_entropy_items",
        "victory_condition",
        "goal_character_count",
        "goal_specific_character",
        "goal_clear_count",
        "goal_minimum_difficulty",
        "goal_minimum_heat",
        "character_selection",
        "character_count",
        "character_list"
    };

    private static readonly string[] AccessibilityValues = { "full", "minimal" };
    private static readonly string[] DifficultyModelValues = { "normal", "progressive_entropy" };

    private static bool ValidateItemFamilies(
        IReadOnlyDictionary<long, string> itemIds,
        out HashSet<int> knownActors,
        out ApSlotDataError error)
    {
        knownActors = new HashSet<int>();
        error = default;

        var counts = new Dictionary<ItemFamily, int>();
        var potentialKeys = new HashSet<string>(StringComparer.Ordinal);
        var crystalIds = new HashSet<int>();
        var zoneAccessKeys = new HashSet<string>(StringComparer.Ordinal);

        foreach (var pair in itemIds)
        {
            var family = ItemFamilyOf(pair.Key);
            counts[family] = counts.TryGetValue(family, out var count) ? count + 1 : 1;
            var key = pair.Value;

            switch (family)
            {
                case ItemFamily.Character:
                    if (!TryParseSuffix(key, CharacterPrefix, out var actor) || actor <= 0)
                        return Fail(out error, "item_ids", $"item id {pair.Key} has an invalid character key '{key}'.");
                    if (!knownActors.Add(actor))
                        return Fail(out error, "item_ids", $"duplicate character actor {actor} in item_ids.");
                    break;

                case ItemFamily.Potential:
                    if (!key.StartsWith(PotentialPrefix, StringComparison.Ordinal)
                        || !TryParseTwoSuffixes(key, PotentialPrefix, out var potentialActor, out var order)
                        || potentialActor <= 0 || order <= 0
                        || !potentialKeys.Add(key))
                    {
                        return Fail(out error, "item_ids", $"item id {pair.Key} has an invalid potential key '{key}'.");
                    }
                    break;

                case ItemFamily.Mind:
                    if (!string.Equals(key, MindUpgradeKey, StringComparison.Ordinal))
                        return Fail(out error, "item_ids", $"item id {pair.Key} must map to '{MindUpgradeKey}'.");
                    break;

                case ItemFamily.Crystal:
                    if (!TryParseSuffix(key, CrystalItemPrefix, out var crystalId) || crystalId <= 0)
                        return Fail(out error, "item_ids", $"item id {pair.Key} has an invalid crystal key '{key}'.");
                    if (!crystalIds.Add(crystalId))
                        return Fail(out error, "item_ids", $"duplicate mind crystal {crystalId} in item_ids.");
                    break;

                case ItemFamily.Trap:
                    if (!key.StartsWith(TrapPrefix, StringComparison.Ordinal))
                        return Fail(out error, "item_ids", $"item id {pair.Key} has an invalid trap key '{key}'.");
                    break;

                case ItemFamily.Filler:
                    if (!key.StartsWith(FillerPrefix, StringComparison.Ordinal)
                        || key[FillerPrefix.Length..] is not ("ep" or "heal" or "ap" or "frag"))
                    {
                        return Fail(out error, "item_ids", $"item id {pair.Key} has an invalid filler key '{key}'.");
                    }
                    break;

                case ItemFamily.ZoneAccess:
                    if (!string.Equals(key, ProgressiveZoneAccessKey, StringComparison.Ordinal))
                        return Fail(out error, "item_ids", $"item id {pair.Key} must map to '{ProgressiveZoneAccessKey}'.");
                    if (!zoneAccessKeys.Add(key))
                        return Fail(out error, "item_ids", $"duplicate progressive zone-access key '{key}'.");
                    break;

                case ItemFamily.HeatRegulator:
                    if (!string.Equals(key, HeatRegulatorKey, StringComparison.Ordinal))
                        return Fail(out error, "item_ids", $"item id {pair.Key} must map to '{HeatRegulatorKey}'.");
                    break;

                case ItemFamily.AdvancedMode:
                    if (!string.Equals(key, AdvancedModeKey, StringComparison.Ordinal))
                        return Fail(out error, "item_ids", $"item id {pair.Key} must map to '{AdvancedModeKey}'.");
                    break;

                case ItemFamily.NormalMode:
                    if (!string.Equals(key, NormalModeKey, StringComparison.Ordinal))
                        return Fail(out error, "item_ids", $"item id {pair.Key} must map to '{NormalModeKey}'.");
                    break;

                case ItemFamily.RebornLife:
                    if (!string.Equals(key, RebornLifeKey, StringComparison.Ordinal))
                        return Fail(out error, "item_ids", $"item id {pair.Key} must map to '{RebornLifeKey}'.");
                    break;

                case ItemFamily.TacticRarity:
                    if (!string.Equals(key, TacticRarityKey, StringComparison.Ordinal))
                        return Fail(out error, "item_ids", $"item id {pair.Key} must map to '{TacticRarityKey}'.");
                    break;

                default:
                    return Fail(
                        out error,
                        "item_ids",
                        $"item id {pair.Key} is outside the documented catalog ranges " +
                        $"({ApSlotDataContract.ItemIdMin}..{ApSlotDataContract.ItemIdMax}).");
            }
        }

        if (!RequireCount(counts, ItemFamily.Character, 17, "character", out error)
            || !RequireCount(counts, ItemFamily.Potential, 171, "potential", out error)
            || !RequireCount(counts, ItemFamily.Mind, 1, "mind", out error)
            || !RequireCount(counts, ItemFamily.Crystal, 42, "mind crystal", out error)
            || !RequireCount(counts, ItemFamily.Trap, 3, "trap", out error)
            || !RequireCountAny(counts, ItemFamily.Filler, new[] { 2, 4 }, "filler", out error)
            || !RequireCount(counts, ItemFamily.ZoneAccess, 1, "progressive zone access", out error)
            || !RequireCount(counts, ItemFamily.HeatRegulator, 1, "heat regulator", out error)
            || !RequireCount(counts, ItemFamily.AdvancedMode, 1, "advanced mode", out error)
            || !RequireCount(counts, ItemFamily.NormalMode, 1, "normal mode", out error)
            || !RequireCount(counts, ItemFamily.RebornLife, 1, "reborn life", out error)
            || !RequireCount(counts, ItemFamily.TacticRarity, 1, "tactic rarity", out error))
        {
            return false;
        }

        if (knownActors.Count != 17)
            return Fail(out error, "item_ids", $"expected 17 character actors, got {knownActors.Count}.");

        return true;
    }

    private static bool ValidateLocationFamilies(
        IReadOnlyDictionary<long, string> locationIds,
        IReadOnlySet<int> knownActors,
        out HashSet<int> crystalIds,
        out ApSlotDataError error)
    {
        crystalIds = new HashSet<int>();
        error = default;

        var counts = new Dictionary<LocationFamily, int>();
        var zonesByActor = new Dictionary<int, HashSet<int>>();
        var clearActors = new HashSet<int>();
        var zoneBossCounts = new Dictionary<int, int>();
        var mindLevels = new HashSet<int>();

        foreach (var pair in locationIds)
        {
            var family = LocationFamilyOf(pair.Key);
            counts[family] = counts.TryGetValue(family, out var count) ? count + 1 : 1;
            var key = pair.Value;

            switch (family)
            {
                case LocationFamily.Zone:
                {
                    if (!TryParseZoneKey(key, out var actor, out var zone) || !knownActors.Contains(actor))
                        return Fail(out error, "location_ids", $"location id {pair.Key} has an invalid zone key '{key}'.");

                    if (!zonesByActor.TryGetValue(actor, out var zones))
                    {
                        zones = new HashSet<int>();
                        zonesByActor[actor] = zones;
                    }

                    if (!zones.Add(zone))
                        return Fail(out error, "location_ids", $"actor {actor} has duplicate zone {zone}.");
                    break;
                }

                case LocationFamily.Clear:
                {
                    if (!key.StartsWith("bbee_", StringComparison.Ordinal)
                        || !key.EndsWith("_clear", StringComparison.Ordinal))
                    {
                        return Fail(out error, "location_ids", $"location id {pair.Key} has an invalid clear key '{key}'.");
                    }

                    var parts = key.Split('_');
                    if (parts.Length != 3
                        || !int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out var actor)
                        || actor <= 0
                        || !knownActors.Contains(actor))
                    {
                        return Fail(out error, "location_ids", $"location id {pair.Key} has an invalid clear key '{key}'.");
                    }

                    if (!clearActors.Add(actor))
                        return Fail(out error, "location_ids", $"duplicate clear for actor {actor}.");
                    break;
                }

                case LocationFamily.ZoneBoss:
                {
                    if (!key.StartsWith("bbee_", StringComparison.Ordinal)
                        || !key.Contains("_zoneboss_", StringComparison.Ordinal))
                    {
                        return Fail(out error, "location_ids", $"location id {pair.Key} has an invalid zone-boss key '{key}'.");
                    }

                    var parts = key.Split('_');
                    if (parts.Length != 4
                        || !string.Equals(parts[2], "zoneboss", StringComparison.Ordinal)
                        || !int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out var actor)
                        || !int.TryParse(parts[3], NumberStyles.None, CultureInfo.InvariantCulture, out var boss)
                        || actor <= 0 || boss <= 0 || !knownActors.Contains(actor))
                    {
                        return Fail(out error, "location_ids", $"location id {pair.Key} has an invalid zone-boss key '{key}'.");
                    }

                    zoneBossCounts[actor] = zoneBossCounts.TryGetValue(actor, out var bossCount)
                        ? bossCount + 1
                        : 1;
                    break;
                }

                case LocationFamily.SharedBoss:
                {
                    if (!TryParseSuffix(key, "bbee_boss_", out var boss) || boss <= 0)
                        return Fail(out error, "location_ids", $"location id {pair.Key} has an invalid shared-boss key '{key}'.");
                    break;
                }

                case LocationFamily.MindLevel:
                {
                    // Level 1 is the save's start value; the world publishes 2..50 (#116).
                    if (!TryParseSuffix(key, "bbee_mind_level_", out var level) || level is < 2 or > 50)
                        return Fail(out error, "location_ids", $"location id {pair.Key} has an invalid mind-level key '{key}'.");
                    if (!mindLevels.Add(level))
                        return Fail(out error, "location_ids", $"duplicate mind level {level}.");
                    break;
                }

                case LocationFamily.Tactics:
                {
                    if (!TryParseSuffix(key, "bbee_tactics_", out var threshold) || threshold <= 0)
                        return Fail(out error, "location_ids", $"location id {pair.Key} has an invalid tactics key '{key}'.");
                    break;
                }

                case LocationFamily.MindCrystal:
                {
                    if (!TryParseSuffix(key, CrystalLocationPrefix, out var crystal) || crystal <= 0)
                        return Fail(out error, "location_ids", $"location id {pair.Key} has an invalid crystal key '{key}'.");
                    if (!crystalIds.Add(crystal))
                        return Fail(out error, "location_ids", $"duplicate mind-crystal location {crystal}.");
                    break;
                }

                default:
                    return Fail(
                        out error,
                        "location_ids",
                        $"location id {pair.Key} is outside the documented catalog ranges " +
                        $"({ApSlotDataContract.LocationIdMin}..{ApSlotDataContract.LocationIdMax}).");
            }
        }

        if (!RequireCount(counts, LocationFamily.Zone, 102, "zone", out error)
            || !RequireCount(counts, LocationFamily.Clear, 17, "clear", out error)
            || !RequireCount(counts, LocationFamily.ZoneBoss, 136, "zone-boss", out error)
            || !RequireCount(counts, LocationFamily.SharedBoss, 3, "shared-boss", out error)
            || !RequireCount(counts, LocationFamily.MindLevel, 49, "mind-level", out error)
            || !RequireCount(counts, LocationFamily.Tactics, 10, "tactics", out error)
            || !RequireCount(counts, LocationFamily.MindCrystal, 39, "mind-crystal", out error))
        {
            return false;
        }

        foreach (var actor in knownActors)
        {
            if (!zonesByActor.TryGetValue(actor, out var zones)
                || zones.Count != 6
                || !zones.SetEquals(new[] { 1, 2, 3, 4, 5, 6 }))
            {
                return Fail(out error, "location_ids", $"actor {actor} does not have exactly zones 1..6.");
            }

            if (!clearActors.Contains(actor))
                return Fail(out error, "location_ids", $"actor {actor} has no clear location.");

            if (!zoneBossCounts.TryGetValue(actor, out var bosses) || bosses != 8)
                return Fail(out error, "location_ids", $"actor {actor} does not have exactly 8 zone-boss locations.");
        }

        return true;
    }

    private static bool ValidateCrystalItemLocationPairing(
        IReadOnlyDictionary<long, string> itemIds,
        IReadOnlySet<int> crystalLocationIds,
        out ApSlotDataError error)
    {
        error = default;

        var itemCrystalIds = new HashSet<int>();
        foreach (var key in itemIds.Values)
        {
            if (key.StartsWith(CrystalItemPrefix, StringComparison.Ordinal)
                && TryParseSuffix(key, CrystalItemPrefix, out var crystalId))
            {
                itemCrystalIds.Add(crystalId);
            }
        }

        if (!crystalLocationIds.IsSubsetOf(itemCrystalIds))
        {
            return Fail(
                out error,
                "location_ids",
                "a mind-crystal location has no matching crystal item.");
        }

        // Crystals without a location are the NPC quest-granted ones (#115): they stay
        // items that gate equipping but are free at login. The 42 items and 39 locations
        // counts above pin the exact set.
        return true;
    }

    private static bool ValidateOptions(
        JToken? token,
        int starting,
        IReadOnlySet<int> included,
        IReadOnlySet<int> allActors,
        ApDlcCatalog dlc,
        bool? topLevelDeathLink,
        out ApSlotOptions options,
        out int eligibleCharacters,
        out string optionsWarning,
        out ApSlotDataError error)
    {
        options = null!;
        eligibleCharacters = 0;
        optionsWarning = string.Empty;
        error = default;

        if (token is not JObject root)
            return Fail(out error, "options", "options must be an object.");

        // An option added by a newer world minor is additive and logic-neutral, so an
        // older client connects and keeps its default instead of blocking the minor
        // upgrade (docs/reference/versioning.md, #138).
        var actual = new HashSet<string>(
            root.Properties().Select(property => property.Name),
            StringComparer.Ordinal);
        var missing = RequiredOptionFields
            .Where(name => !actual.Contains(name))
            .OrderBy(name => name, StringComparer.Ordinal)
            .ToArray();
        if (missing.Length > 0)
            return Fail(out error, "options", $"missing field(s): {Join(missing)}.");

        var allowed = new HashSet<string>(RequiredOptionFields, StringComparer.Ordinal);
        allowed.UnionWith(OptionalOptionFields);
        var unknown = actual
            .Except(allowed, StringComparer.Ordinal)
            .OrderBy(name => name, StringComparer.Ordinal)
            .ToArray();
        if (unknown.Length > 0)
        {
            optionsWarning =
                $"The seed uses option field(s) this mod does not know ({Join(unknown)}); " +
                "the mod uses the default behaviour for them. Updating the mod is recommended.";
        }

        if (!TryReadString(root, "accessibility", "options.accessibility", out var accessibility, out error)
            || !TryReadString(root, "difficulty_model", "options.difficulty_model", out var difficulty, out error)
            || !TryReadBool(root, "include_collab_characters", "options.include_collab_characters", out var includeCollab, out error)
            || !TryReadStringArray(root["dlc_owned"], "options.dlc_owned", out var dlcOwned, out error)
            || !TryReadInt(root, "trap_percentage", "options.trap_percentage", out var trapPercentage, out error))
        {
            return false;
        }

        var characterSelection = ApSlotOptions.CharacterSelectionAll;
        if (root["character_selection"] != null
            && !TryReadString(
                root,
                "character_selection",
                "options.character_selection",
                out characterSelection,
                out error))
        {
            return false;
        }

        var characterCount = 17;
        if (root["character_count"] != null
            && !TryReadInt(
                root,
                "character_count",
                "options.character_count",
                out characterCount,
                out error))
        {
            return false;
        }

        var characterList = new List<string>();
        if (root["character_list"] != null
            && !TryReadStringArray(
                root["character_list"],
                "options.character_list",
                out characterList,
                out error))
        {
            return false;
        }

        var potentialHandling = ApPotentialMode.AddToPool;
        if (root["potential_handling"] != null)
        {
            if (!TryReadString(
                    root,
                    "potential_handling",
                    "options.potential_handling",
                    out potentialHandling,
                    out error))
            {
                return false;
            }

            if (!ApPotentialMode.IsKnown(potentialHandling))
            {
                return Fail(
                    out error,
                    "options.potential_handling",
                    $"unexpected potential_handling '{potentialHandling}'.");
            }
        }

        var difficultyUnlocks = false;
        if (root["difficulty_unlocks"] != null)
        {
            if (!TryReadBool(
                    root,
                    "difficulty_unlocks",
                    "options.difficulty_unlocks",
                    out difficultyUnlocks,
                    out error))
            {
                return false;
            }
        }

        var startingMinimumEntropy = 100;
        if (root["starting_minimum_entropy"] != null
            && !TryReadInt(
                root,
                "starting_minimum_entropy",
                "options.starting_minimum_entropy",
                out startingMinimumEntropy,
                out error))
        {
            return false;
        }

        var progressiveEntropyStep = 10;
        if (root["progressive_entropy_step"] != null
            && !TryReadInt(
                root,
                "progressive_entropy_step",
                "options.progressive_entropy_step",
                out progressiveEntropyStep,
                out error))
        {
            return false;
        }

        var progressiveEntropyItems =
            string.Equals(difficulty, "progressive_entropy", StringComparison.Ordinal)
                ? (startingMinimumEntropy <= 0
                    ? 0
                    : (startingMinimumEntropy + progressiveEntropyStep - 1) / progressiveEntropyStep)
                : 0;
        if (root["progressive_entropy_items"] != null
            && !TryReadInt(
                root,
                "progressive_entropy_items",
                "options.progressive_entropy_items",
                out progressiveEntropyItems,
                out error))
        {
            return false;
        }

        var victoryCondition = ApSlotOptions.GoalConditionDistinctCharacters;
        if (root["victory_condition"] != null
            && !TryReadString(
                root,
                "victory_condition",
                "options.victory_condition",
                out victoryCondition,
                out error))
        {
            return false;
        }

        var goalCharacterCount = 3;
        if (root["goal_character_count"] != null
            && !TryReadInt(
                root,
                "goal_character_count",
                "options.goal_character_count",
                out goalCharacterCount,
                out error))
        {
            return false;
        }

        var goalSpecificCharacter = 0;
        if (root["goal_specific_character"] != null
            && !TryReadInt(
                root,
                "goal_specific_character",
                "options.goal_specific_character",
                out goalSpecificCharacter,
                out error))
        {
            return false;
        }

        var goalClearCount = 3;
        if (root["goal_clear_count"] != null
            && !TryReadInt(
                root,
                "goal_clear_count",
                "options.goal_clear_count",
                out goalClearCount,
                out error))
        {
            return false;
        }

        var goalMinimumDifficulty = ApSlotOptions.GoalDifficultyAny;
        if (root["goal_minimum_difficulty"] != null
            && !TryReadString(
                root,
                "goal_minimum_difficulty",
                "options.goal_minimum_difficulty",
                out goalMinimumDifficulty,
                out error))
        {
            return false;
        }

        var goalMinimumHeat = 0;
        if (root["goal_minimum_heat"] != null
            && !TryReadInt(
                root,
                "goal_minimum_heat",
                "options.goal_minimum_heat",
                out goalMinimumHeat,
                out error))
        {
            return false;
        }

        var deathLink = topLevelDeathLink ?? false;
        if (root["death_link"] != null)
        {
            if (!TryReadBool(root, "death_link", "options.death_link", out var optionsDeathLink, out error))
                return false;

            if (topLevelDeathLink.HasValue && topLevelDeathLink.Value != optionsDeathLink)
            {
                return Fail(
                    out error,
                    "death_link",
                    "death_link and options.death_link disagree.");
            }

            deathLink = optionsDeathLink;
        }

        if (!AccessibilityValues.Contains(accessibility, StringComparer.Ordinal))
            return Fail(out error, "options.accessibility", $"unexpected accessibility '{accessibility}'.");

        if (!DifficultyModelValues.Contains(difficulty, StringComparer.Ordinal))
            return Fail(out error, "options.difficulty_model", $"unexpected difficulty_model '{difficulty}'.");

        if (trapPercentage is < 0 or > 100)
            return Fail(out error, "options.trap_percentage", "trap_percentage must be 0..100.");

        if (startingMinimumEntropy is < 0 or > 100)
            return Fail(
                out error,
                "options.starting_minimum_entropy",
                "starting_minimum_entropy must be 0..100.");

        if (progressiveEntropyStep is not (5 or 10))
            return Fail(
                out error,
                "options.progressive_entropy_step",
                "progressive_entropy_step must be 5 or 10.");

        if (string.Equals(difficulty, "normal", StringComparison.Ordinal))
        {
            // #170: a normal seed places no regulator. Accept 0 (4.0.0) and the
            // legacy 10 from a pre-#170 normal seed; any other value is drift.
            if (progressiveEntropyItems is not (0 or 10))
            {
                return Fail(
                    out error,
                    "options.progressive_entropy_items",
                    "expected 0 (legacy 10) for difficulty_model 'normal', " +
                    $"got {progressiveEntropyItems}.");
            }
        }
        else
        {
            var expectedEntropyItems =
                startingMinimumEntropy <= 0
                    ? 0
                    : (startingMinimumEntropy + progressiveEntropyStep - 1) / progressiveEntropyStep;
            if (progressiveEntropyItems != expectedEntropyItems)
            {
                return Fail(
                    out error,
                    "options.progressive_entropy_items",
                    $"expected {expectedEntropyItems}, got {progressiveEntropyItems}.");
            }
        }

        if (!ApSlotOptions.IsKnownCharacterSelection(characterSelection))
            return Fail(
                out error,
                "options.character_selection",
                $"unexpected character_selection '{characterSelection}'.");

        if (characterCount is < 1 or > 17)
            return Fail(
                out error,
                "options.character_count",
                "character_count must be 1..17.");

        var seenCharacters = new HashSet<string>(StringComparer.Ordinal);
        foreach (var key in characterList)
        {
            if (!ApSlotDataContract.CharacterOptionActors.ContainsKey(key))
                return Fail(
                    out error,
                    "options.character_list",
                    $"unknown character key '{key}'.");

            if (!seenCharacters.Add(key))
                return Fail(
                    out error,
                    "options.character_list",
                    $"duplicate character key '{key}'.");
        }

        if (!ApSlotOptions.IsKnownGoalCondition(victoryCondition))
        {
            return Fail(
                out error,
                "options.victory_condition",
                $"unexpected victory_condition '{victoryCondition}'.");
        }

        if (goalCharacterCount is < 1 or > 17)
        {
            return Fail(
                out error,
                "options.goal_character_count",
                "goal_character_count must be 1..17.");
        }

        if (string.Equals(
                victoryCondition,
                ApSlotOptions.GoalConditionDistinctCharacters,
                StringComparison.Ordinal)
            && goalCharacterCount > included.Count)
        {
            return Fail(
                out error,
                "options.goal_character_count",
                $"{goalCharacterCount} exceeds the {included.Count} included characters.");
        }

        if (string.Equals(
                victoryCondition,
                ApSlotOptions.GoalConditionSpecificCharacter,
                StringComparison.Ordinal))
        {
            if (!included.Contains(goalSpecificCharacter))
            {
                return Fail(
                    out error,
                    "options.goal_specific_character",
                    $"{goalSpecificCharacter} is not an included character.");
            }
        }
        else if (goalSpecificCharacter != 0)
        {
            return Fail(
                out error,
                "options.goal_specific_character",
                "expected 0 unless victory_condition is specific_character.");
        }

        if (goalClearCount is < 1 or > 99)
        {
            return Fail(
                out error,
                "options.goal_clear_count",
                "goal_clear_count must be 1..99.");
        }

        if (!ApSlotOptions.IsKnownGoalDifficulty(goalMinimumDifficulty))
        {
            return Fail(
                out error,
                "options.goal_minimum_difficulty",
                $"unexpected goal_minimum_difficulty '{goalMinimumDifficulty}'.");
        }

        if (goalMinimumHeat is < 0 or > 100)
        {
            return Fail(
                out error,
                "options.goal_minimum_heat",
                "goal_minimum_heat must be 0..100.");
        }

        var seenTags = new HashSet<string>(StringComparer.Ordinal);
        foreach (var tag in dlcOwned)
        {
            if (!dlc.Tags.Contains(tag))
                return Fail(out error, "options.dlc_owned", $"unknown DLC tag '{tag}'.");

            if (!seenTags.Add(tag))
                return Fail(out error, "options.dlc_owned", $"duplicate DLC tag '{tag}'.");
        }

        // Eligibility comes from the full catalog plus the options; the seed's
        // characters are a subset of it (#153).
        var eligible = new HashSet<int>(allActors);
        foreach (var pack in dlc.Packs)
        {
            if (!dlcOwned.Contains(pack.Tag, StringComparer.Ordinal))
                eligible.Remove(pack.ActorId);
        }
        if (!includeCollab)
        {
            eligible.Remove(ApSlotDataContract.CollabActorIcey);
            eligible.Remove(ApSlotDataContract.CollabActorPrisoner);
        }
        eligibleCharacters = eligible.Count;

        if (!eligible.Contains(starting))
        {
            return Fail(
                out error,
                "starting_character",
                $"starting_character {starting} is not eligible from options.dlc_owned " +
                "and options.include_collab_characters.");
        }

        var outside = included.Where(actor => !eligible.Contains(actor)).OrderBy(actor => actor).ToArray();
        if (outside.Length > 0)
        {
            return Fail(
                out error,
                "characters",
                $"{string.Join(", ", outside)} is not eligible from options.dlc_owned " +
                "and options.include_collab_characters.");
        }

        if (characterSelection == ApSlotOptions.CharacterSelectionAll)
        {
            if (!new HashSet<int>(included).SetEquals(eligible))
                return Fail(
                    out error,
                    "characters",
                    "character_selection 'all' must include every eligible actor.");

            if (characterList.Count > 0)
                return Fail(
                    out error,
                    "options.character_list",
                    "character_list must be empty with character_selection 'all'.");
        }
        else if (characterSelection == ApSlotOptions.CharacterSelectionRandom)
        {
            if (included.Count != characterCount)
                return Fail(
                    out error,
                    "options.character_count",
                    $"expected {included.Count} included actors, got {characterCount}.");

            if (characterList.Count > 0)
                return Fail(
                    out error,
                    "options.character_list",
                    "character_list must be empty with character_selection 'random'.");
        }
        else
        {
            if (characterList.Count == 0)
                return Fail(
                    out error,
                    "options.character_list",
                    "character_list must name at least one character in 'manual' mode.");

            var listed = characterList
                .Select(key => ApSlotDataContract.CharacterOptionActors[key])
                .OrderBy(actor => actor)
                .ToArray();
            var inSeed = included.OrderBy(actor => actor).ToArray();
            if (!listed.SequenceEqual(inSeed))
                return Fail(
                    out error,
                    "options.character_list",
                    "character_list does not match characters/starting_character.");
        }

        if (dlc.TryGetByActor(starting, out _)
            && !dlcOwned.Contains(dlc.TagByActor[starting], StringComparer.Ordinal))
        {
            return Fail(
                out error,
                "starting_character",
                $"starting_character {starting} is a DLC actor that is not declared in dlc_owned.");
        }

        options = new ApSlotOptions(
            accessibility,
            difficulty,
            includeCollab,
            dlcOwned,
            trapPercentage,
            deathLink,
            potentialHandling,
            difficultyUnlocks,
            startingMinimumEntropy,
            progressiveEntropyStep,
            progressiveEntropyItems,
            victoryCondition,
            goalCharacterCount,
            goalSpecificCharacter,
            goalClearCount,
            goalMinimumDifficulty,
            goalMinimumHeat,
            characterSelection,
            characterCount,
            characterList);
        return true;
    }

    private static bool ValidateDlcEntitlement(
        int starting,
        IReadOnlySet<int> included,
        IReadOnlyList<int> dlcCharacters,
        ApSlotOptions options,
        ApDlcCatalog dlc,
        out ApSlotDataError error)
    {
        error = default;

        var seen = new HashSet<int>();
        foreach (var actor in dlcCharacters)
        {
            if (!dlc.TryGetByActor(actor, out _))
                return Fail(out error, "dlc_characters", $"actor {actor} is not a known DLC actor.");

            if (!seen.Add(actor))
                return Fail(out error, "dlc_characters", $"duplicate DLC actor {actor}.");

            if (!included.Contains(actor))
                return Fail(out error, "dlc_characters", $"DLC actor {actor} is not in characters/starting_character.");
        }

        var declaredActors = new HashSet<int>();
        foreach (var tag in options.DlcOwned)
        {
            if (dlc.TryGetByTag(tag, out var pack))
                declaredActors.Add(pack.ActorId);
        }

        if (!seen.IsSubsetOf(declaredActors))
        {
            return Fail(
                out error,
                "dlc_characters",
                "dlc_characters contains an actor that is not declared in options.dlc_owned.");
        }

        var includedDlc = new HashSet<int>(
            included.Where(actor => dlc.TryGetByActor(actor, out _)));
        if (!includedDlc.SetEquals(seen))
        {
            return Fail(
                out error,
                "dlc_characters",
                "dlc_characters does not match the DLC actors in characters/starting_character.");
        }

        if (dlc.TryGetByActor(starting, out var startingPack)
            && !options.DlcOwned.Contains(startingPack.Tag, StringComparer.Ordinal))
        {
            return Fail(
                out error,
                "starting_character",
                $"starting_character {starting} is not declared as owned in options.dlc_owned.");
        }

        return true;
    }

    private static bool TryReadTrapItems(
        JToken? token,
        IReadOnlyDictionary<long, string> itemIds,
        out IReadOnlyDictionary<string, string> trapItems,
        out ApSlotDataError error)
    {
        trapItems = null!;
        error = default;

        if (!TryReadNameMap(token, "trap_items", out var map, out error))
            return false;

        if (map.Count != 3)
            return Fail(out error, "trap_items", $"trap_items must contain 3 entries, got {map.Count}.");

        var trapKeys = new HashSet<string>(
            itemIds.Values.Where(key => key.StartsWith(TrapPrefix, StringComparison.Ordinal)),
            StringComparer.Ordinal);

        if (!trapKeys.SetEquals(map.Values))
            return Fail(out error, "trap_items", "trap_items does not match the trap item keys in item_ids.");

        trapItems = map;
        return true;
    }

    private static bool TryReadZoneAccess(
        JToken? token,
        IReadOnlyDictionary<long, string> itemIds,
        out IReadOnlyDictionary<int, string> zoneAccess,
        out ApSlotDataError error)
    {
        zoneAccess = null!;
        error = default;

        if (token is not JObject root)
            return Fail(out error, "zone_access_items", "zone_access_items must be an object.");

        var map = new Dictionary<int, string>();
        var expectedZones = new HashSet<int> { 2, 3, 4, 5, 6 };
        var actualZones = new HashSet<int>();

        foreach (var property in root.Properties())
        {
            if (!int.TryParse(property.Name, NumberStyles.None, CultureInfo.InvariantCulture, out var zone)
                || zone is < 2 or > 6)
            {
                return Fail(
                    out error,
                    "zone_access_items",
                    $"zone_access_items has an unexpected key '{property.Name}'.");
            }

            if (property.Value.Type != JTokenType.String)
                return Fail(out error, "zone_access_items", $"zone_access_items[{zone}] must be a string.");

            var key = property.Value.Value<string>() ?? string.Empty;
            if (!string.Equals(key, ProgressiveZoneAccessKey, StringComparison.Ordinal))
            {
                return Fail(
                    out error,
                    "zone_access_items",
                    $"zone {zone} must map to '{ProgressiveZoneAccessKey}', got '{key}'.");
            }

            if (!itemIds.Values.Contains(key, StringComparer.Ordinal))
                return Fail(out error, "zone_access_items", $"zone {zone} key '{key}' is not in item_ids.");

            map[zone] = key;
            actualZones.Add(zone);
        }

        if (!actualZones.SetEquals(expectedZones))
            return Fail(out error, "zone_access_items", "zone_access_items must contain zones 2..6.");

        zoneAccess = map;
        return true;
    }

    // ---------------------------------------------------------------- primitives

    private const string CharacterPrefix = "bbee_item_character_";
    private const string PotentialPrefix = "bbee_item_potential_";
    private const string MindUpgradeKey = "bbee_item_mind_upgrade";
    private const string CrystalItemPrefix = "bbee_item_mind_crystal_";
    private const string TrapPrefix = "bbee_item_trap_";
    private const string FillerPrefix = "bbee_item_filler_";
    private const string ProgressiveZoneAccessKey = "bbee_item_progressive_zone_access";
    private const string HeatRegulatorKey = "bbee_item_heat_regulator";
    private const string AdvancedModeKey = "bbee_item_advanced_mode";
    private const string NormalModeKey = "bbee_item_normal_mode";
    private const string RebornLifeKey = "bbee_item_reborn_life";
    private const string TacticRarityKey = "bbee_item_tactic_rarity";
    private const string CrystalLocationPrefix = "bbee_mind_crystal_";

    private enum ItemFamily
    {
        Character,
        Potential,
        Mind,
        Crystal,
        Trap,
        Filler,
        ZoneAccess,
        HeatRegulator,
        AdvancedMode,
        NormalMode,
        RebornLife,
        TacticRarity,
        Unknown
    }

    private static ItemFamily ItemFamilyOf(long id)
        => id switch
        {
            >= 6200001 and <= 6200999 => ItemFamily.Character,
            >= 6201001 and <= 6201999 => ItemFamily.Potential,
            >= 6202001 and <= 6202999 => ItemFamily.Mind,
            >= 6203001 and <= 6203999 => ItemFamily.Crystal,
            >= 6204001 and <= 6204999 => ItemFamily.Trap,
            >= 6205001 and <= 6205999 => ItemFamily.Filler,
            >= 6206001 and <= 6206999 => ItemFamily.ZoneAccess,
            6207001 => ItemFamily.HeatRegulator,
            6207002 => ItemFamily.AdvancedMode,
            6207003 => ItemFamily.NormalMode,
            6208001 => ItemFamily.RebornLife,
            6208002 => ItemFamily.TacticRarity,
            _ => ItemFamily.Unknown
        };

    private enum LocationFamily
    {
        Zone,
        Clear,
        ZoneBoss,
        SharedBoss,
        MindLevel,
        Tactics,
        MindCrystal,
        Unknown
    }

    private static LocationFamily LocationFamilyOf(long id)
        => id switch
        {
            >= 6300001 and <= 6300999 => LocationFamily.Zone,
            >= 6301001 and <= 6301999 => LocationFamily.Clear,
            >= 6302001 and <= 6302999 => LocationFamily.ZoneBoss,
            >= 6303001 and <= 6303999 => LocationFamily.SharedBoss,
            >= 6304001 and <= 6304999 => LocationFamily.MindLevel,
            >= 6305001 and <= 6305999 => LocationFamily.Tactics,
            >= 6306001 and <= 6306999 => LocationFamily.MindCrystal,
            _ => LocationFamily.Unknown
        };

    private static bool TryParseSuffix(string key, string prefix, out int value)
    {
        value = 0;
        if (!key.StartsWith(prefix, StringComparison.Ordinal))
            return false;

        return int.TryParse(
            key[prefix.Length..],
            NumberStyles.None,
            CultureInfo.InvariantCulture,
            out value);
    }

    private static bool TryParseTwoSuffixes(string key, string prefix, out int first, out int second)
    {
        first = 0;
        second = 0;
        if (!key.StartsWith(prefix, StringComparison.Ordinal))
            return false;

        var parts = key[prefix.Length..].Split('_');
        return parts.Length == 2
               && int.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out first)
               && int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out second);
    }

    private static bool TryParseZoneKey(string key, out int actor, out int zone)
    {
        actor = 0;
        zone = 0;

        var parts = key.Split('_');
        if (parts.Length != 4
            || !string.Equals(parts[0], "bbee", StringComparison.Ordinal)
            || !string.Equals(parts[2], "zone", StringComparison.Ordinal))
        {
            return false;
        }

        return int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out actor)
               && int.TryParse(parts[3], NumberStyles.None, CultureInfo.InvariantCulture, out zone)
               && zone is >= 1 and <= 6;
    }

    private static bool RequireCount<TFamily>(
        IReadOnlyDictionary<TFamily, int> counts,
        TFamily family,
        int expected,
        string label,
        out ApSlotDataError error)
        where TFamily : notnull
    {
        error = default;
        var actual = counts.TryGetValue(family, out var count) ? count : 0;
        if (actual == expected)
            return true;

        return Fail(out error, "catalog", $"expected {expected} {label} entries, got {actual}.");
    }

    /// <summary>
    /// Accepts one of the known catalog sizes for an append-only family (#80 filler:
    /// 2 entries before the mind currencies, 4 after). A corrupted map still fails because
    /// every other family keeps its exact count.
    /// </summary>
    private static bool RequireCountAny<TFamily>(
        IReadOnlyDictionary<TFamily, int> counts,
        TFamily family,
        IReadOnlyCollection<int> expected,
        string label,
        out ApSlotDataError error)
        where TFamily : notnull
    {
        error = default;
        var actual = counts.TryGetValue(family, out var count) ? count : 0;
        if (expected.Contains(actual))
            return true;

        return Fail(
            out error,
            "catalog",
            $"expected {string.Join("/", expected)} {label} entries, got {actual}.");
    }

    private static bool RequireExactFields(
        JObject source,
        IReadOnlyCollection<string> required,
        IReadOnlyCollection<string> optional,
        string field,
        out ApSlotDataError error)
    {
        error = default;

        var actual = new HashSet<string>(source.Properties().Select(property => property.Name), StringComparer.Ordinal);
        var missing = required.Where(name => !actual.Contains(name)).OrderBy(name => name, StringComparer.Ordinal).ToArray();
        if (missing.Length > 0)
            return Fail(out error, field, $"missing field(s): {Join(missing)}.");

        var allowed = new HashSet<string>(required, StringComparer.Ordinal);
        allowed.UnionWith(optional);
        var extra = actual.Except(allowed, StringComparer.Ordinal).OrderBy(name => name, StringComparer.Ordinal).ToArray();
        if (extra.Length > 0)
            return Fail(out error, field, $"unexpected field(s): {Join(extra)}.");

        return true;
    }

    private static bool RequireSameKeySet(
        IReadOnlyDictionary<long, string> idMap,
        IReadOnlyDictionary<string, string> nameMap,
        string idField,
        string nameField,
        out ApSlotDataError error)
    {
        error = default;

        if (nameMap.Count != idMap.Count)
        {
            return Fail(
                out error,
                nameField,
                $"{nameField} has {nameMap.Count} entries but {idField} has {idMap.Count}.");
        }

        var idKeys = new HashSet<string>(idMap.Values, StringComparer.Ordinal);
        var nameKeys = new HashSet<string>(nameMap.Values, StringComparer.Ordinal);

        if (!idKeys.SetEquals(nameKeys))
        {
            var missing = idKeys.Except(nameKeys, StringComparer.Ordinal).Take(5).ToArray();
            var extra = nameKeys.Except(idKeys, StringComparer.Ordinal).Take(5).ToArray();
            return Fail(
                out error,
                nameField,
                $"{nameField} does not describe the same keys as {idField} " +
                $"(missing=[{Join(missing)}], extra=[{Join(extra)}]).");
        }

        return true;
    }

    private static bool TryReadIdMap(
        JToken? token,
        string field,
        out Dictionary<long, string> map,
        out ApSlotDataError error)
    {
        map = new Dictionary<long, string>();
        error = default;

        if (token is not JObject root)
            return Fail(out error, field, $"{field} must be an object.");

        var keys = new HashSet<string>(StringComparer.Ordinal);
        foreach (var property in root.Properties())
        {
            if (!long.TryParse(property.Name, NumberStyles.None, CultureInfo.InvariantCulture, out var id)
                || id <= 0
                || !string.Equals(id.ToString(CultureInfo.InvariantCulture), property.Name, StringComparison.Ordinal))
            {
                return Fail(out error, field, $"{field} has a non-canonical numeric key '{property.Name}'.");
            }

            var max = field == "item_ids"
                ? ApSlotDataContract.ItemIdMax
                : ApSlotDataContract.LocationIdMax;
            var min = field == "item_ids"
                ? ApSlotDataContract.ItemIdMin
                : ApSlotDataContract.LocationIdMin;

            if (id < min || id > max)
                return Fail(out error, field, $"{field} id {id} is outside {min}..{max}.");

            if (property.Value.Type != JTokenType.String)
                return Fail(out error, field, $"{field}[{id}] must be a string key.");

            var key = property.Value.Value<string>() ?? string.Empty;
            if (key.Length == 0)
                return Fail(out error, field, $"{field}[{id}] must not be empty.");

            if (!keys.Add(key))
                return Fail(out error, field, $"{field} has duplicate key '{key}'.");

            map[id] = key;
        }

        return true;
    }

    private static bool TryReadNameMap(
        JToken? token,
        string field,
        out Dictionary<string, string> map,
        out ApSlotDataError error)
    {
        map = new Dictionary<string, string>(StringComparer.Ordinal);
        error = default;

        if (token is not JObject root)
            return Fail(out error, field, $"{field} must be an object.");

        foreach (var property in root.Properties())
        {
            if (property.Name.Length == 0)
                return Fail(out error, field, $"{field} has an empty name.");

            if (property.Value.Type != JTokenType.String)
                return Fail(out error, field, $"{field}['{property.Name}'] must be a string key.");

            var key = property.Value.Value<string>() ?? string.Empty;
            if (key.Length == 0)
                return Fail(out error, field, $"{field}['{property.Name}'] must not be empty.");

            map[property.Name] = key;
        }

        return true;
    }

    private static bool TryReadIntArray(
        JToken? token,
        string field,
        out List<int> values,
        out ApSlotDataError error)
    {
        values = new List<int>();
        error = default;

        if (token is not JArray array)
            return Fail(out error, field, $"{field} must be an array.");

        var seen = new HashSet<int>();
        foreach (var item in array)
        {
            if (item.Type != JTokenType.Integer)
                return Fail(out error, field, $"{field} must contain integers.");

            var value = item.Value<long>();
            if (value is < int.MinValue or > int.MaxValue)
                return Fail(out error, field, $"{field} value {value} is out of range.");

            var actor = (int)value;
            if (!seen.Add(actor))
                return Fail(out error, field, $"{field} contains duplicate {actor}.");

            values.Add(actor);
        }

        return true;
    }

    private static bool TryReadStringArray(
        JToken? token,
        string field,
        out List<string> values,
        out ApSlotDataError error)
    {
        values = new List<string>();
        error = default;

        if (token is not JArray array)
            return Fail(out error, field, $"{field} must be an array.");

        foreach (var item in array)
        {
            if (item.Type != JTokenType.String)
                return Fail(out error, field, $"{field} must contain strings.");

            var value = item.Value<string>() ?? string.Empty;
            if (value.Length == 0)
                return Fail(out error, field, $"{field} must not contain empty strings.");

            values.Add(value);
        }

        return true;
    }

    private static bool TryReadInt(
        JObject source,
        string name,
        string field,
        out int value,
        out ApSlotDataError error)
    {
        value = 0;
        error = default;

        var token = source[name];
        if (token == null || token.Type != JTokenType.Integer)
            return Fail(out error, field, $"{field} must be an integer.");

        var number = token.Value<long>();
        if (number is < int.MinValue or > int.MaxValue)
            return Fail(out error, field, $"{field} value {number} is out of range.");

        value = (int)number;
        return true;
    }

    private static bool TryReadString(
        JObject source,
        string name,
        string field,
        out string value,
        out ApSlotDataError error)
    {
        value = string.Empty;
        error = default;

        var token = source[name];
        if (token == null || token.Type != JTokenType.String)
            return Fail(out error, field, $"{field} must be a string.");

        value = token.Value<string>() ?? string.Empty;
        if (value.Length == 0)
            return Fail(out error, field, $"{field} must not be empty.");

        return true;
    }

    private static bool TryReadBool(
        JObject source,
        string name,
        string field,
        out bool value,
        out ApSlotDataError error)
    {
        value = false;
        error = default;

        var token = source[name];
        if (token == null || token.Type != JTokenType.Boolean)
            return Fail(out error, field, $"{field} must be a boolean.");

        value = token.Value<bool>();
        return true;
    }

    private static JObject ToJObject(IReadOnlyDictionary<string, object> raw)
    {
        var root = new JObject();
        foreach (var pair in raw)
        {
            var value = pair.Value;
            root[pair.Key] = value == null
                ? JValue.CreateNull()
                : value as JToken ?? JToken.FromObject(value);
        }

        return root;
    }

    private static string Join(IEnumerable<string> values)
    {
        var text = string.Join(", ", values);
        return text.Length == 0 ? "<none>" : text;
    }

    private static bool Fail(out ApSlotDataError error, string code, string message)
    {
        error = new ApSlotDataError(code, message);
        return false;
    }
}

/// <summary>A typed slot_data rejection. <see cref="Code"/> is a stable log key.</summary>
public readonly record struct ApSlotDataError(string Code, string Message)
{
    public bool IsEmpty => string.IsNullOrEmpty(Code) && string.IsNullOrEmpty(Message);

    public override string ToString()
        => string.IsNullOrEmpty(Code) ? Message : $"{Code}: {Message}";
}
