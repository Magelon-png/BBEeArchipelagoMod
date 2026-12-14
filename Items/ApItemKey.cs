using System;
using System.Globalization;

namespace BbEeArchipelagoMod.Items;

/// <summary>V1 item families routed by the item applier (#74).</summary>
public enum ApItemFamily
{
    Unknown,
    Character,
    Potential,
    MindUpgrade,
    MindCrystal,
    Trap,
    Filler,
    ZoneAccess,
    ProgressiveZoneAccess,
    HeatRegulator,
    AdvancedMode,
    NormalMode,
    RebornLife,
    TacticRarity
}

/// <summary>
/// Parsed form of one canonical <c>slot_data.item_ids</c> key. The key is the stable
/// contract (discovery 23 §10.1); numeric ids are looked up first and the key is never
/// guessed. Keeping the parser in one pure type lets #75–#80 register one handler per
/// family without re-implementing the prefix rules.
/// </summary>
public readonly record struct ApItemKey(
    string Key,
    ApItemFamily Family,
    int ActorId,
    int OrderId,
    int CrystalId,
    int Zone,
    string TrapTier,
    string FillerKind)
{
    public const string CharacterPrefix = "bbee_item_character_";
    public const string PotentialPrefix = "bbee_item_potential_";
    public const string MindUpgradeKey = "bbee_item_mind_upgrade";
    public const string MindCrystalPrefix = "bbee_item_mind_crystal_";
    public const string TrapPrefix = "bbee_item_trap_";
    public const string FillerPrefix = "bbee_item_filler_";
    public const string ZoneAccessPrefix = "bbee_item_zone_access_";
    public const string ProgressiveZoneAccessKey = "bbee_item_progressive_zone_access";
    public const string HeatRegulatorKey = "bbee_item_heat_regulator";
    public const string AdvancedModeKey = "bbee_item_advanced_mode";
    public const string NormalModeKey = "bbee_item_normal_mode";
    public const string RebornLifeKey = "bbee_item_reborn_life";
    public const string TacticRarityKey = "bbee_item_tactic_rarity";

    /// <summary>The four V1 filler kinds (#80/#165).</summary>
    public const string FillerExchangePoints = "ep";
    public const string FillerRepairKit = "heal";
    public const string FillerAbilityPoints = "ap";
    public const string FillerFragments = "frag";

    public static bool IsKnownFillerKind(string? kind)
        => kind is FillerExchangePoints or FillerRepairKit
            or FillerAbilityPoints or FillerFragments;

    /// <summary>
    /// EP and Repair Kit are permanent received counts (#165): they are granted at every
    /// session start. AP and Fragmented Mind stay one-shot lobby currencies.
    /// </summary>
    public static bool IsPermanentFillerKind(string? kind)
        => kind is FillerExchangePoints or FillerRepairKit;

    public static ApItemKey Unknown(string? key = null)
        => new(key ?? string.Empty, ApItemFamily.Unknown, 0, 0, 0, 0, string.Empty, string.Empty);

    public static bool TryParse(string? key, out ApItemKey parsed)
    {
        parsed = Unknown(key);
        if (string.IsNullOrEmpty(key))
            return false;

        if (TryParseSuffix(key, CharacterPrefix, out var actor) && actor > 0)
        {
            parsed = parsed with { Family = ApItemFamily.Character, ActorId = actor };
            return true;
        }

        if (key.StartsWith(PotentialPrefix, StringComparison.Ordinal))
        {
            var suffix = key[PotentialPrefix.Length..].Split('_');
            if (suffix.Length == 2
                && int.TryParse(suffix[0], NumberStyles.None, CultureInfo.InvariantCulture, out actor)
                && int.TryParse(suffix[1], NumberStyles.None, CultureInfo.InvariantCulture, out var order)
                && actor > 0
                && order > 0)
            {
                parsed = parsed with
                {
                    Family = ApItemFamily.Potential,
                    ActorId = actor,
                    OrderId = order
                };
                return true;
            }

            return false;
        }

        if (string.Equals(key, MindUpgradeKey, StringComparison.Ordinal))
        {
            parsed = parsed with { Family = ApItemFamily.MindUpgrade };
            return true;
        }

        if (TryParseSuffix(key, MindCrystalPrefix, out var crystal) && crystal > 0)
        {
            parsed = parsed with { Family = ApItemFamily.MindCrystal, CrystalId = crystal };
            return true;
        }

        if (key.StartsWith(TrapPrefix, StringComparison.Ordinal))
        {
            var tier = key[TrapPrefix.Length..];
            // `zone` stays parseable for a pre-5.x ledger row; the catalog no
            // longer generates it (#159).
            if (tier is "short" or "burst" or "zone" or "run")
            {
                parsed = parsed with { Family = ApItemFamily.Trap, TrapTier = tier };
                return true;
            }

            return false;
        }

        if (key.StartsWith(FillerPrefix, StringComparison.Ordinal))
        {
            var kind = key[FillerPrefix.Length..];
            if (IsKnownFillerKind(kind))
            {
                parsed = parsed with { Family = ApItemFamily.Filler, FillerKind = kind };
                return true;
            }

            return false;
        }

        if (string.Equals(key, ProgressiveZoneAccessKey, StringComparison.Ordinal))
        {
            parsed = parsed with { Family = ApItemFamily.ProgressiveZoneAccess };
            return true;
        }

        if (string.Equals(key, HeatRegulatorKey, StringComparison.Ordinal))
        {
            parsed = parsed with { Family = ApItemFamily.HeatRegulator };
            return true;
        }

        if (string.Equals(key, AdvancedModeKey, StringComparison.Ordinal))
        {
            parsed = parsed with { Family = ApItemFamily.AdvancedMode };
            return true;
        }

        if (string.Equals(key, NormalModeKey, StringComparison.Ordinal))
        {
            parsed = parsed with { Family = ApItemFamily.NormalMode };
            return true;
        }

        if (string.Equals(key, RebornLifeKey, StringComparison.Ordinal))
        {
            parsed = parsed with { Family = ApItemFamily.RebornLife };
            return true;
        }

        if (string.Equals(key, TacticRarityKey, StringComparison.Ordinal))
        {
            parsed = parsed with { Family = ApItemFamily.TacticRarity };
            return true;
        }

        if (TryParseSuffix(key, ZoneAccessPrefix, out var zone) && zone is >= 2 and <= 6)
        {
            // Pre-2.0.0 keys. The catalog blocks those seeds, but the ledger can
            // still read an old receipt and map it onto the progressive count.
            parsed = parsed with { Family = ApItemFamily.ZoneAccess, Zone = zone };
            return true;
        }

        return false;
    }

    public static ApItemFamily FamilyOf(string? key)
        => TryParse(key, out var parsed) ? parsed.Family : ApItemFamily.Unknown;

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

    public override string ToString()
        => $"{Family}:{Key}";
}
