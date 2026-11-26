using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Newtonsoft.Json.Linq;

namespace BbEeArchipelagoMod.Dlc;

/// <summary>
/// Store platform used to pick a character-pack id. It mirrors the game's
/// <c>DistributePlatform</c> values that the mod can validate (discovery 21 §3.1/§9).
/// </summary>
public enum ApDlcPlatform
{
    Unknown,
    Steam,
    SteamChina,
    Wegame,
    TaptapPc,
    PlayStation,
    NintendoSwitch,
    Xbox,
    Mobile,
    HarmonyPc
}

/// <summary>
/// One character DLC pack: the world tag, the actor it unlocks and the per-platform
/// store product ids. The ids are game/store data; the AP world only carries the tag.
/// </summary>
public sealed class ApDlcPack
{
    public ApDlcPack(
        string tag,
        int actorId,
        string character,
        string packName,
        IReadOnlyDictionary<ApDlcPlatform, ulong> storeIds)
    {
        Tag = tag ?? string.Empty;
        ActorId = actorId;
        Character = character ?? string.Empty;
        PackName = packName ?? string.Empty;
        StoreIds = storeIds ?? new Dictionary<ApDlcPlatform, ulong>();
    }

    public string Tag { get; }
    public int ActorId { get; }
    public string Character { get; }
    public string PackName { get; }
    public IReadOnlyDictionary<ApDlcPlatform, ulong> StoreIds { get; }

    /// <summary>
    /// Resolves the store product id for a platform. Steam China uses the Steam id
    /// (the content-unlock row does the same); Taptap PC has its own ContentUnlockConf
    /// id. A platform with no known id returns false, which the caller treats as
    /// "cannot verify", never as "not installed".
    /// </summary>
    public bool TryGetStoreId(ApDlcPlatform platform, out ulong storeId)
    {
        var key = platform switch
        {
            ApDlcPlatform.Steam or ApDlcPlatform.SteamChina => ApDlcPlatform.Steam,
            ApDlcPlatform.Wegame => ApDlcPlatform.Wegame,
            ApDlcPlatform.TaptapPc => ApDlcPlatform.TaptapPc,
            _ => ApDlcPlatform.Unknown
        };

        if (key == ApDlcPlatform.Unknown)
        {
            storeId = 0;
            return false;
        }

        return StoreIds.TryGetValue(key, out storeId) && storeId > 0;
    }

    public string DescribeStoreId(ApDlcPlatform platform)
        => TryGetStoreId(platform, out var id)
            ? $"{ApDlcCatalog.PlatformDisplayName(platform)} {id.ToString(CultureInfo.InvariantCulture)}"
            : $"{ApDlcCatalog.PlatformDisplayName(platform)} id unknown";
}

/// <summary>
/// The mod-side character DLC table (embedded <c>Data/dlc.json</c>, overridable under
/// the mod config folder). It is pure data and can be unit-tested without the game.
/// </summary>
public sealed class ApDlcCatalog
{
    public const string FileName = "dlc.json";
    public const int SupportedVersion = 1;

    private ApDlcCatalog(
        int version,
        IReadOnlyList<ApDlcPack> packs,
        IReadOnlyDictionary<string, ApDlcPack> byTag,
        IReadOnlyDictionary<int, ApDlcPack> byActor)
    {
        Version = version;
        Packs = packs;
        ByTag = byTag;
        ByActor = byActor;
        Tags = new HashSet<string>(byTag.Keys, StringComparer.Ordinal);
        Actors = new HashSet<int>(byActor.Keys);
        TagByActor = byActor.ToDictionary(pair => pair.Key, pair => pair.Value.Tag);
    }

    public int Version { get; }
    public IReadOnlyList<ApDlcPack> Packs { get; }
    public IReadOnlySet<string> Tags { get; }
    public IReadOnlySet<int> Actors { get; }
    public IReadOnlyDictionary<int, string> TagByActor { get; }

    private IReadOnlyDictionary<string, ApDlcPack> ByTag { get; }
    private IReadOnlyDictionary<int, ApDlcPack> ByActor { get; }

    public bool TryGetByTag(string? tag, out ApDlcPack pack)
    {
        if (!string.IsNullOrEmpty(tag) && ByTag.TryGetValue(tag, out var found))
        {
            pack = found;
            return true;
        }

        pack = null!;
        return false;
    }

    public bool TryGetByActor(int actorId, out ApDlcPack pack)
        => ByActor.TryGetValue(actorId, out pack!);

    /// <summary>Parses and validates the shipped data file. Never touches the game.</summary>
    public static bool TryParse(string? json, out ApDlcCatalog catalog, out string error)
    {
        catalog = null!;
        error = string.Empty;

        if (string.IsNullOrWhiteSpace(json))
        {
            error = "the DLC data file is empty";
            return false;
        }

        JObject root;
        try
        {
            root = JObject.Parse(json);
        }
        catch (Exception exception)
        {
            error = $"the DLC data file is not valid JSON: {exception.Message}";
            return false;
        }

        var versionToken = root["version"];
        if (versionToken == null || versionToken.Type != JTokenType.Integer)
        {
            error = "dlc.json: 'version' must be an integer";
            return false;
        }

        var version = versionToken.Value<int>();
        if (version != SupportedVersion)
        {
            error = $"dlc.json: unsupported version {version} (the mod supports {SupportedVersion})";
            return false;
        }

        if (root["packs"] is not JArray packsToken)
        {
            error = "dlc.json: 'packs' must be an array";
            return false;
        }

        var packs = new List<ApDlcPack>();
        var byTag = new Dictionary<string, ApDlcPack>(StringComparer.Ordinal);
        var byActor = new Dictionary<int, ApDlcPack>();

        var index = 0;
        foreach (var token in packsToken)
        {
            var field = $"packs[{index++}]";
            if (token is not JObject packToken)
            {
                error = $"dlc.json: {field} must be an object";
                return false;
            }

            if (!TryReadString(packToken, "tag", field, out var tag, out error)
                || !TryReadInt(packToken, "actorId", field, out var actorId, out error)
                || !TryReadString(packToken, "character", field, out var character, out error)
                || !TryReadString(packToken, "pack", field, out var packName, out error))
            {
                return false;
            }

            if (actorId <= 0)
            {
                error = $"dlc.json: {field}.actorId must be positive";
                return false;
            }

            if (byTag.ContainsKey(tag))
            {
                error = $"dlc.json: duplicate tag '{tag}'";
                return false;
            }

            if (byActor.ContainsKey(actorId))
            {
                error = $"dlc.json: duplicate actorId {actorId}";
                return false;
            }

            if (packToken["storeIds"] is not JObject storeToken)
            {
                error = $"dlc.json: {field}.storeIds must be an object";
                return false;
            }

            var storeIds = new Dictionary<ApDlcPlatform, ulong>();
            foreach (var property in storeToken.Properties())
            {
                var platform = ParsePlatform(property.Name);
                if (platform == ApDlcPlatform.Unknown || platform is ApDlcPlatform.PlayStation
                    or ApDlcPlatform.NintendoSwitch or ApDlcPlatform.Xbox or ApDlcPlatform.Mobile
                    or ApDlcPlatform.HarmonyPc)
                {
                    error = $"dlc.json: {field}.storeIds has unknown platform '{property.Name}'";
                    return false;
                }

                if (property.Value.Type != JTokenType.Integer)
                {
                    error = $"dlc.json: {field}.storeIds.{property.Name} must be an integer";
                    return false;
                }

                var storeId = property.Value.Value<long>();
                if (storeId <= 0)
                {
                    error = $"dlc.json: {field}.storeIds.{property.Name} must be positive";
                    return false;
                }

                storeIds[platform] = (ulong)storeId;
            }

            if (storeIds.Count == 0)
            {
                error = $"dlc.json: {field}.storeIds must contain at least one platform";
                return false;
            }

            var pack = new ApDlcPack(tag, actorId, character, packName, storeIds);
            packs.Add(pack);
            byTag[tag] = pack;
            byActor[actorId] = pack;
        }

        if (packs.Count == 0)
        {
            error = "dlc.json: 'packs' must not be empty";
            return false;
        }

        catalog = new ApDlcCatalog(version, packs, byTag, byActor);
        return true;
    }

    /// <summary>Maps the JSON legend keys and the game's platform names.</summary>
    public static ApDlcPlatform ParsePlatform(string? name)
        => (name ?? string.Empty).Trim().ToLowerInvariant() switch
        {
            "steam" => ApDlcPlatform.Steam,
            "steamchina" or "steam_china" => ApDlcPlatform.SteamChina,
            "wegame" => ApDlcPlatform.Wegame,
            "taptap" or "taptapc" or "taptappc" => ApDlcPlatform.TaptapPc,
            "playstation" or "ps" or "ps5" => ApDlcPlatform.PlayStation,
            "switch" or "nintendoswitch" => ApDlcPlatform.NintendoSwitch,
            "xbox" => ApDlcPlatform.Xbox,
            "mobile" => ApDlcPlatform.Mobile,
            "harmony" or "harmonypc" => ApDlcPlatform.HarmonyPc,
            _ => ApDlcPlatform.Unknown
        };

    public static string PlatformDisplayName(ApDlcPlatform platform)
        => platform switch
        {
            ApDlcPlatform.Steam => "Steam",
            ApDlcPlatform.SteamChina => "Steam China",
            ApDlcPlatform.Wegame => "WeGame",
            ApDlcPlatform.TaptapPc => "Taptap PC",
            ApDlcPlatform.PlayStation => "PlayStation",
            ApDlcPlatform.NintendoSwitch => "Switch",
            ApDlcPlatform.Xbox => "Xbox",
            ApDlcPlatform.Mobile => "Mobile",
            ApDlcPlatform.HarmonyPc => "Harmony PC",
            _ => "unknown platform"
        };

    private static bool TryReadString(
        JObject source,
        string name,
        string field,
        out string value,
        out string error)
    {
        value = string.Empty;
        error = string.Empty;

        var token = source[name];
        if (token == null || token.Type != JTokenType.String)
        {
            error = $"dlc.json: {field}.{name} must be a string";
            return false;
        }

        value = token.Value<string>()?.Trim() ?? string.Empty;
        if (value.Length == 0)
        {
            error = $"dlc.json: {field}.{name} must not be empty";
            return false;
        }

        return true;
    }

    private static bool TryReadInt(
        JObject source,
        string name,
        string field,
        out int value,
        out string error)
    {
        value = 0;
        error = string.Empty;

        var token = source[name];
        if (token == null || token.Type != JTokenType.Integer)
        {
            error = $"dlc.json: {field}.{name} must be an integer";
            return false;
        }

        value = token.Value<int>();
        return true;
    }
}
