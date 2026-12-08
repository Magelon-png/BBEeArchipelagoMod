using System;
using System.Collections.Generic;
using System.Linq;
using BbEeArchipelagoMod.Client;
using BbEeArchipelagoMod.Clear;
using BbEeArchipelagoMod.Fillers;
using BbEeArchipelagoMod.Items;
using BbEeArchipelagoMod.Mind;
using BbEeArchipelagoMod.Potential;

namespace BbEeArchipelagoMod.UI;

/// <summary>
/// Adapter between the live client/ledger and the pure <see cref="ApProgressPolicy"/>
/// (#131). It owns the one cached snapshot for the seed/team/slot so the screen can keep
/// showing the last known state (clearly marked offline) after a disconnect, and it builds
/// the F1 summary without reading JavaScript.
/// </summary>
public static class ApProgressService
{
    private static readonly ApProgressCache Cache = new();

    private static ApPotentialHistory? _lastHistory;
    private static string _lastHistoryKey = string.Empty;
    private static string _lastKey = string.Empty;

    /// <summary>The most recently built model, live or cached.</summary>
    public static ApProgressModel? Last { get; private set; }

    /// <summary>True when a snapshot exists for the current session identity.</summary>
    public static bool HasSnapshot
        => (Last != null && string.Equals(_lastKey, Key(), StringComparison.Ordinal))
           || Cache.TryGet(Key(), out _);

    /// <summary>
    /// Builds a fresh live model and caches it. The caller supplies the save history
    /// because only the open screen reads it (1 Hz through
    /// <see cref="ApPotentialBridge.ReadHistory"/>). When the session has no slot_data
    /// (title, reconnect, blocked room), the last cached snapshot for the same identity
    /// is returned instead of an empty model.
    /// </summary>
    public static ApProgressModel? Capture(ApPotentialHistory? history)
    {
        var client = ApClient.Current;
        var session = client?.Session;
        if (session == null)
            return Cached();

        var key = Key(session);
        if (history is { Ok: true })
        {
            _lastHistory = history;
            _lastHistoryKey = key;
        }

        var savedHistory = string.Equals(_lastHistoryKey, key, StringComparison.Ordinal)
            ? _lastHistory
            : null;

        var model = Build(client!, session, savedHistory, live: session.IsConnected);
        if (model.Live)
        {
            Cache.Store(key, session.Generation, model);
            Remember(key, model);
            return model;
        }

        if (model.HasSlotData)
        {
            Remember(key, model);
            return model;
        }

        if (Cache.TryGet(key, out var cached))
            return cached.WithLive(false);

        Remember(key, model);
        return model;
    }

    /// <summary>The cached snapshot for the current identity, or the last built model.</summary>
    public static ApProgressModel? Cached()
    {
        var key = Key();
        if (Cache.TryGet(key, out var cached))
            return cached.WithLive(false);

        return Last != null && string.Equals(_lastKey, key, StringComparison.Ordinal)
            ? Last.WithLive(false)
            : null;
    }

    /// <summary>
    /// Builds a summary-only live model for F1 (no save-history read, no UI access).
    /// It reuses the cached history when it belongs to the same session identity.
    /// </summary>
    public static ApProgressModel? Current() => Capture(history: null);

    /// <summary>
    /// F1/startup row value (<c>open=… chars=…/… shared=…/… mismatches=N source=…</c>).
    /// The caller prefixes <c>progress=</c>, like the other watcher rows.
    /// </summary>
    public static string Describe()
    {
        var model = Current();
        var source = "none";
        if (model != null)
            source = model.Live ? "live" : "cache";

        var open = ApUiHost.IsProgressOpen;
        var hotkey = Plugin.Configuration?.ProgressHotkey.Value ?? "F2";

        if (model == null)
        {
            return $"open={open} chars=0/0 shared=0/0 mismatches=0 source={source} " +
                   $"mind=waiting copies=0 potentials=0/0 hotkey={hotkey}";
        }

        var mind = model.MindProgress;
        var mindText = mind.Available ? $"{mind.EffectiveLevel}/{mind.RawLevel}" : "waiting";
        return $"open={open} chars={model.ActorChecked}/{model.ActorTotal} " +
               $"shared={model.SharedChecked}/{model.SharedTotal} " +
               $"mismatches={model.PotentialMismatches} source={source} " +
               $"mind={mindText} copies={mind.Copies} " +
               $"potentials={model.PotentialReceived}/{model.PotentialTotal} " +
               $"hotkey={hotkey}";
    }

    /// <summary>Drops the snapshot (new client/session lifecycle).</summary>
    public static void Reset()
    {
        Cache.Reset();
        Last = null;
        _lastKey = string.Empty;
        _lastHistory = null;
        _lastHistoryKey = string.Empty;
    }

    private static void Remember(string key, ApProgressModel model)
    {
        Last = model;
        _lastKey = key;
    }

    private static ApProgressModel Build(
        IApClient client,
        ISessionInfo session,
        ApPotentialHistory? history,
        bool live)
    {
        var slot = session.SlotDataModel;
        var filler = ApItemApplier.FillerReceived;
        var fillerAmounts = ApFillerAmountsShared.Current;

        return ApProgressPolicy.Build(new ApProgressInput
        {
            LocationIds = slot?.LocationIds,
            LocationKeys = slot?.LocationKeys,
            ItemIds = slot?.ItemIds,
            ItemKeys = slot?.ItemKeys,
            IncludedCharacters = slot == null
                ? null
                : new[] { slot.StartingCharacter }.Concat(slot.Characters).ToArray(),
            IsChecked = client.IsLocationChecked,
            IsPending = client.IsLocationPending,
            ReceivedPotentials = ApItemApplier.PotentialLines
                .Select(line => new ApPotentialLine(line.ActorId, line.OrderId))
                .ToArray(),
            HistoryPotentials = history is { Ok: true } ? history.Orders : null,
            ClearedActors = ApItemApplier.ClearedActors,
            QualifiedActors = ApItemApplier.QualifiedActors,
            QualifiedClears = ApItemApplier.QualifiedClears,
            VictorySent = ApItemApplier.VictorySent,
            GoalCondition = ParseGoalCondition(slot),
            GoalCharacterCount = slot?.Options.GoalCharacterCount ?? 3,
            GoalSpecificActor = slot?.Options.GoalSpecificCharacter ?? 0,
            GoalClearCount = slot?.Options.GoalClearCount ?? 3,
            GoalMinimumDifficulty = ParseGoalDifficulty(slot),
            GoalMinimumHeat = slot?.Options.GoalMinimumHeat ?? 0,
            ZoneAccessCopies = ApItemApplier.ZoneAccess.Count,
            ZoneAccessMaxCopies = ApItemLedger.ProgressiveZoneAccessCap,
            ZoneAccessRequiredCopies = ApClearCatalog.RequiredZoneAccessCopies,
            MindRawLevel = ApMindWatcher.LastSnapshot?.RawLevel,
            MindCopies = ApItemApplier.MindUpgradeCopies,
            HeatRegulatorCopies = ApItemApplier.HeatRegulators,
            HeatRegulatorMaxCopies = slot?.Options.ProgressiveEntropyItems ?? 10,
            HeatStartingMinimumEntropy = slot?.Options.StartingMinimumEntropy ?? 100,
            HeatStep = slot?.Options.ProgressiveEntropyStep ?? 10,
            RebornLifeCopies = ApItemApplier.RebornLives,
            RebornLifeMaxCopies = ApItemLedger.RebornLifeCap,
            TacticRarityCopies = ApItemApplier.TacticRarity,
            TacticRarityMaxCopies = ApItemLedger.TacticRarityCap,
            FillerExchangePoints = filler.ExchangePoints,
            FillerRepairKits = filler.RepairKits,
            FillerSessionExchangePoints = filler.ExchangePoints * Math.Max(0, fillerAmounts.Ep),
            FillerSessionRepairKits = filler.RepairKits,
            ProgressiveEntropy = slot?.Options.IsProgressiveEntropy == true,
            ModeLadder = slot?.Options.IsModeLadder == true,
            AdvancedModeUnlocked = ApItemApplier.AdvancedModeUnlocked,
            NormalModeUnlocked = ApItemApplier.NormalModeUnlocked,
            Live = live && slot != null,
            CapturedAt = DateTimeOffset.UtcNow
        });
    }

    private static string Key()
    {
        var session = ApClient.Current?.Session;
        return session == null ? string.Empty : Key(session);
    }

    private static ApGoalCondition ParseGoalCondition(ApSlotData? slot)
        => slot != null
           && ApGoalSettings.TryParseCondition(
               slot.Options.VictoryCondition, out var condition)
            ? condition
            : ApGoalCondition.DistinctCharacters;

    private static ApGoalDifficulty ParseGoalDifficulty(ApSlotData? slot)
        => slot != null
           && ApGoalSettings.TryParseDifficulty(
               slot.Options.GoalMinimumDifficulty, out var difficulty)
            ? difficulty
            : ApGoalDifficulty.Any;

    private static string Key(ISessionInfo session)
        => ApProgressCache.KeyOf(session.Seed, session.Team, session.Slot);
}
