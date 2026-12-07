using System;
using System.Collections.Generic;
using System.Text.Json;
using BbEeArchipelagoMod.Runtime;

namespace BbEeArchipelagoMod.Difficulty;

/// <summary>The session facts pushed into <c>js/bbee_difficulty.js</c>.</summary>
public readonly record struct ApDifficultyPlan(
    bool Enabled,
    string Seed,
    int Team,
    int Slot,
    string SlotName,
    string DifficultyModel,
    bool AllowForced,
    int HeatRegulators,
    bool ModeLadder,
    bool AdvancedUnlocked,
    bool NormalUnlocked,
    int StartingMinimumEntropy,
    int EntropyStep,
    int RegulatorMax)
{
    public string Signature
        => $"{(Enabled ? 1 : 0)}|{Seed}|{Team}|{Slot}|{SlotName}|{DifficultyModel}|" +
           $"{(AllowForced ? 1 : 0)}|{HeatRegulators}|{(ModeLadder ? 1 : 0)}|" +
           $"{(AdvancedUnlocked ? 1 : 0)}|{(NormalUnlocked ? 1 : 0)}|" +
           $"{StartingMinimumEntropy}|{EntropyStep}|{RegulatorMax}";

    public override string ToString()
        => $"enabled={Enabled} seed={(string.IsNullOrEmpty(Seed) ? "<none>" : Seed)} " +
           $"team={Team} slot={Slot} " +
           $"model={(string.IsNullOrEmpty(DifficultyModel) ? "<unknown>" : DifficultyModel)} " +
           $"forcedAllowed={AllowForced} regulators={HeatRegulators} " +
           $"modeLadder={ModeLadder} advanced={AdvancedUnlocked} normal={NormalUnlocked} " +
           $"start={StartingMinimumEntropy} step={EntropyStep} max={RegulatorMax}";
}

/// <summary>One <c>difficulty.ensure</c> answer. The JS module owns the game writes.</summary>
public readonly record struct ApDifficultyEnsureOutcome(
    bool Ok,
    string Decision,
    bool Applied,
    bool Saved,
    string Mode,
    int MissingModel,
    int MissingDb,
    int ExpertUnlocked,
    int ExpertTotal,
    int ExpertAdded,
    int HeatLevel,
    int HeatLevelMax,
    int HeatLevelAdded,
    bool SavePending,
    string Reason,
    bool Forced,
    string Model,
    int PresetMaster,
    int PresetExpert,
    int SelectedMaster,
    int SelectedExpert,
    int Cap,
    bool HeatMenuOpen,
    bool ModeSeeded,
    int ModeDecision,
    string ModeSource,
    int HeatRegulators,
    int FloorTarget,
    bool ModeLadder,
    bool AdvancedUnlocked,
    bool NormalUnlocked)
{
    public static ApDifficultyEnsureOutcome Failure(string reason)
        => new(false, "unavailable", false, false, string.Empty, 0, 0, 0, 0, 0, 0, 0, 0, false,
            reason ?? string.Empty, false, string.Empty, 0, 0, 0, 0, 0, false, false, -1,
            string.Empty, 0, 0, false, false, false);
}

/// <summary>Snapshot of the JS difficulty module, used by diagnostics and F1.</summary>
public sealed class ApDifficultySnapshot
{
    public bool Armed { get; init; }
    public bool Patched { get; init; }
    public string PatchParts { get; init; } = string.Empty;
    public bool LoginSeen { get; init; }
    public bool Applied { get; init; }
    public bool Busy { get; init; }
    public bool SavePending { get; init; }
    public bool SaveLoaded { get; init; }
    public string SessionKey { get; init; } = string.Empty;
    public string Seed { get; init; } = string.Empty;
    public IReadOnlyList<string> AvailableModes { get; init; } = Array.Empty<string>();
    public IReadOnlyList<string> DbAvailableModes { get; init; } = Array.Empty<string>();
    public int MissingModel { get; init; }
    public int MissingDb { get; init; }
    public string Mode { get; init; } = string.Empty;
    public int PlayerMode { get; init; } = -1;
    public int DbMode { get; init; } = -1;
    public IReadOnlyList<int> UnlockedModes { get; init; } = Array.Empty<int>();
    public int ExtremeMode { get; init; }
    public int MaxPhase { get; init; }
    public int HeatLevel { get; init; }
    public int HeatLevelUi { get; init; }
    public int HeatLevelMax { get; init; }
    public int HeatLevelAdded { get; init; }
    public int ModesAdded { get; init; }
    public int DbModesAdded { get; init; }
    public int ExpertUnlocked { get; init; }
    public int ExpertTotal { get; init; }
    public int ExpertLocked { get; init; }
    public int ExpertAdded { get; init; }
    public int ExpertUiChanged { get; init; }
    public string DifficultyModel { get; init; } = string.Empty;
    public bool AllowForced { get; init; }
    public bool Forced { get; init; }
    public int PresetMaster { get; init; }
    public int PresetExpert { get; init; }
    public int SelectedMaster { get; init; }
    public int SelectedExpert { get; init; }
    public int Cap { get; init; }
    public int HeatRegulators { get; init; }
    public int FloorTarget { get; init; }
    public bool ModeLadder { get; init; }
    public bool AdvancedUnlocked { get; init; }
    public bool NormalUnlocked { get; init; }
    public bool HeatMenuOpen { get; init; }
    public bool DungeonActive { get; init; }
    public bool ModeSeeded { get; init; }
    public int ModeDecision { get; init; } = -1;
    public string ModeSource { get; init; } = string.Empty;
    public int PresetApplied { get; init; }
    public int HeatReapplied { get; init; }
    public int HeatMenuBlocked { get; init; }
    public int HeatRewardsDropped { get; init; }
    public int SaveBlocked { get; init; }
    public int Applies { get; init; }
    public int Saves { get; init; }
    public int Errors { get; init; }
    public int DiagnosticErrors { get; init; }
    public string LastError { get; init; } = string.Empty;
    public string LastAction { get; init; } = string.Empty;

    public string DiagnosticsKey
        => $"{PatchParts}|{LoginSeen}|{Applied}|{Busy}|{SavePending}|{SaveLoaded}|{SessionKey}|" +
           $"{string.Join(",", AvailableModes)}|{string.Join(",", DbAvailableModes)}|" +
           $"{MissingModel}|{MissingDb}|{Mode}|{PlayerMode}|{DbMode}|" +
           $"{string.Join(",", UnlockedModes)}|{ExtremeMode}|{MaxPhase}|" +
           $"{HeatLevel}|{HeatLevelUi}|{HeatLevelMax}|{HeatLevelAdded}|" +
           $"{ModesAdded}|{DbModesAdded}|{ExpertUnlocked}|{ExpertTotal}|{ExpertLocked}|{ExpertAdded}|{ExpertUiChanged}|" +
           $"{DifficultyModel}|{AllowForced}|{Forced}|{PresetMaster}|{PresetExpert}|{SelectedMaster}|{SelectedExpert}|{Cap}|" +
           $"{HeatRegulators}|{FloorTarget}|" +
           $"{ModeLadder}|{AdvancedUnlocked}|{NormalUnlocked}|" +
           $"{HeatMenuOpen}|{DungeonActive}|{ModeSeeded}|{ModeDecision}|{ModeSource}|{PresetApplied}|{HeatReapplied}|{HeatMenuBlocked}|" +
           $"{HeatRewardsDropped}|{SaveBlocked}|" +
           $"{Applies}|{Saves}|{Errors}|{LastError}|{LastAction}";

    public string Describe()
        => $"armed={Armed} patched={Patched} parts={(PatchParts.Length == 0 ? "none" : PatchParts)} " +
           $"login={LoginSeen} applied={Applied} busy={Busy} savePending={SavePending} " +
           $"modes=[{string.Join(",", AvailableModes)}] dbModes=[{string.Join(",", DbAvailableModes)}] " +
           $"missing=model:{MissingModel}/db:{MissingDb} mode={(Mode.Length == 0 ? "<none>" : Mode)} " +
           $"savedMode={PlayerMode} dbMode={DbMode} unlocked=[{string.Join(",", UnlockedModes)}] " +
           $"extreme={ExtremeMode} maxPhase={MaxPhase} heat={HeatLevel}/{HeatLevelMax} uiHeat={HeatLevelUi} heatAdded={HeatLevelAdded} " +
           $"added=model:{ModesAdded}/db:{DbModesAdded} " +
           $"expert={ExpertUnlocked}/{ExpertTotal} locked={ExpertLocked} expertAdded={ExpertAdded} expertUi={ExpertUiChanged} " +
           $"model={(DifficultyModel.Length == 0 ? "<unknown>" : DifficultyModel)} forced={Forced} allowForced={AllowForced} " +
           $"preset=master:{PresetMaster}/expert:{PresetExpert} selected=master:{SelectedMaster}/expert:{SelectedExpert} cap={Cap} " +
           $"regulators={HeatRegulators} floor={FloorTarget} " +
           $"modeLadder={ModeLadder} advanced={AdvancedUnlocked} normal={NormalUnlocked} " +
           $"menu={HeatMenuOpen} run={DungeonActive} modeSeeded={ModeSeeded} " +
           $"modeChoice={ModeDecision} modeSource={(ModeSource.Length == 0 ? "none" : ModeSource)} " +
           $"presets={PresetApplied} reapplied={HeatReapplied} blocked={HeatMenuBlocked}/{SaveBlocked} " +
           $"heatRewardsDropped={HeatRewardsDropped} " +
           $"applies={Applies} saves={Saves} errors={Errors} " +
           $"lastAction={(LastAction.Length == 0 ? "none" : LastAction)} " +
           $"lastError={(LastError.Length == 0 ? "none" : LastError)}";
}

/// <summary>
/// C# wrapper around the <c>difficulty</c> module of <c>js/bbee_difficulty.js</c>.
/// The module unlocks Normal/Advanced/Extreme, the Expert Mode buffs and the training
/// level (#87); for a <c>progressive_entropy</c> seed it also applies and guards the
/// heat preset and the saved/default mode (#108, #158). Every call is main-thread only
/// and synchronous through the #70 JS bridge.
/// </summary>
public static class ApDifficultyBridge
{
    private const int TimeoutMs = 1000;

    public static bool Arm(ApDifficultyPlan plan, out string detail)
    {
        detail = string.Empty;
        var args = JsonSerializer.Serialize(new
        {
            enabled = plan.Enabled,
            seed = plan.Seed,
            team = plan.Team,
            slot = plan.Slot,
            slotName = plan.SlotName,
            model = plan.DifficultyModel,
            allowForced = plan.AllowForced,
            regulators = plan.HeatRegulators,
            modeLadder = plan.ModeLadder,
            advancedUnlocked = plan.AdvancedUnlocked,
            normalUnlocked = plan.NormalUnlocked,
            startingMinimumEntropy = plan.StartingMinimumEntropy,
            entropyStep = plan.EntropyStep,
            regulatorMax = plan.RegulatorMax
        });

        if (!TryCall("difficulty.arm", args, out var root, out detail))
            return false;

        if (!GetBool(root, "ok"))
            return false;

        if (!GetBool(root, "patched"))
        {
            detail = "the difficulty login patch is not installed";
            return false;
        }

        return true;
    }

    public static ApDifficultyEnsureOutcome Ensure(ApDifficultyModeDecision? modeDecision = null)
    {
        var args = modeDecision is { } decision
            ? JsonSerializer.Serialize(new
            {
                mode = decision.Mode,
                modeSource = decision.SourceText
            })
            : "{}";

        if (!TryCall("difficulty.ensure", args, out var root, out var detail))
            return ApDifficultyEnsureOutcome.Failure(detail);

        if (!GetBool(root, "ok"))
        {
            var reason = GetString(root, "reason");
            return ApDifficultyEnsureOutcome.Failure(
                reason.Length == 0 ? "the difficulty module did not answer" : reason);
        }

        return new ApDifficultyEnsureOutcome(
            true,
            GetString(root, "decision"),
            GetBool(root, "applied"),
            GetBool(root, "saved"),
            GetString(root, "mode"),
            GetInt(root, "missingModel"),
            GetInt(root, "missingDb"),
            GetInt(root, "expertUnlocked"),
            GetInt(root, "expertTotal"),
            GetInt(root, "expertAdded"),
            GetInt(root, "heatLevel"),
            GetInt(root, "heatLevelMax"),
            GetInt(root, "heatLevelAdded"),
            GetBool(root, "savePending"),
            GetString(root, "reason"),
            GetBool(root, "forced"),
            GetString(root, "model"),
            GetInt(root, "presetMaster"),
            GetInt(root, "presetExpert"),
            GetInt(root, "selectedMaster"),
            GetInt(root, "selectedExpert"),
            GetInt(root, "cap"),
            GetBool(root, "heatMenuOpen"),
            GetBool(root, "modeSeeded"),
            GetInt(root, "modeDecision"),
            GetString(root, "modeSource"),
            GetInt(root, "regulators"),
            GetInt(root, "floorTarget"),
            GetBool(root, "modeLadder"),
            GetBool(root, "advancedUnlocked"),
            GetBool(root, "normalUnlocked"));
    }

    public static ApDifficultySnapshot? Snapshot()
    {
        if (!TryCall("difficulty.state", "{}", out var root, out _))
            return null;

        if (!GetBool(root, "ok"))
            return null;

        var plan = root.TryGetProperty("plan", out var planElement)
                   && planElement.ValueKind == JsonValueKind.Object
            ? planElement
            : default;

        return new ApDifficultySnapshot
        {
            Armed = GetBool(root, "armed"),
            Patched = GetBool(root, "patched"),
            PatchParts = GetString(root, "patchParts"),
            LoginSeen = GetBool(root, "loginSeen"),
            Applied = GetBool(root, "applied"),
            Busy = GetBool(root, "busy"),
            SavePending = GetBool(root, "savePending"),
            SaveLoaded = GetBool(root, "saveLoaded"),
            SessionKey = GetString(root, "sessionKey"),
            Seed = plan.ValueKind == JsonValueKind.Object ? GetString(plan, "seed") : string.Empty,
            AvailableModes = GetStringArray(root, "availableModes"),
            DbAvailableModes = GetStringArray(root, "dbAvailableModes"),
            MissingModel = GetInt(root, "missingModel"),
            MissingDb = GetInt(root, "missingDb"),
            Mode = GetString(root, "mode"),
            PlayerMode = GetInt(root, "playerMode", -1),
            DbMode = GetInt(root, "dbMode", -1),
            UnlockedModes = GetIntArray(root, "unlockedModes"),
            ExtremeMode = GetInt(root, "extremeMode"),
            MaxPhase = GetInt(root, "maxPhase"),
            HeatLevel = GetInt(root, "heatLevel"),
            HeatLevelUi = GetInt(root, "heatLevelUi"),
            HeatLevelMax = GetInt(root, "heatLevelMax"),
            HeatLevelAdded = GetInt(root, "heatLevelAdded"),
            ModesAdded = GetInt(root, "modesAdded"),
            DbModesAdded = GetInt(root, "dbModesAdded"),
            ExpertUnlocked = GetInt(root, "expertUnlocked"),
            ExpertTotal = GetInt(root, "expertTotal"),
            ExpertLocked = GetInt(root, "expertLocked"),
            ExpertAdded = GetInt(root, "expertAdded"),
            ExpertUiChanged = GetInt(root, "expertUiChanged"),
            DifficultyModel = GetString(root, "model"),
            AllowForced = GetBool(root, "allowForced"),
            Forced = GetBool(root, "forced"),
            PresetMaster = GetInt(root, "presetMaster"),
            PresetExpert = GetInt(root, "presetExpert"),
            SelectedMaster = GetInt(root, "selectedMaster"),
            SelectedExpert = GetInt(root, "selectedExpert"),
            Cap = GetInt(root, "cap"),
            HeatRegulators = GetInt(root, "regulators"),
            FloorTarget = GetInt(root, "floorTarget"),
            ModeLadder = GetBool(root, "modeLadder"),
            AdvancedUnlocked = GetBool(root, "advancedUnlocked"),
            NormalUnlocked = GetBool(root, "normalUnlocked"),
            HeatMenuOpen = GetBool(root, "heatMenuOpen"),
            DungeonActive = GetBool(root, "dungeonActive"),
            ModeSeeded = GetBool(root, "modeSeeded"),
            ModeDecision = GetInt(root, "modeDecision", -1),
            ModeSource = GetString(root, "modeSource"),
            PresetApplied = GetInt(root, "presetApplied"),
            HeatReapplied = GetInt(root, "heatReapplied"),
            HeatMenuBlocked = GetInt(root, "heatMenuBlocked"),
            HeatRewardsDropped = GetInt(root, "heatRewardsDropped"),
            SaveBlocked = GetInt(root, "saveBlocked"),
            Applies = GetInt(root, "applies"),
            Saves = GetInt(root, "saves"),
            Errors = GetInt(root, "errors"),
            DiagnosticErrors = GetInt(root, "diagnosticErrors"),
            LastError = GetString(root, "lastError"),
            LastAction = GetString(root, "lastAction")
        };
    }

    private static bool TryCall(
        string method,
        string args,
        out JsonElement root,
        out string detail)
    {
        root = default;
        detail = string.Empty;

        var accepted = ApJsBridge.TryRequestAny(
            "module.invoke",
            BuildModuleRequest(method, args),
            payload => PayloadHasOk(payload),
            out var raw,
            out _,
            TimeoutMs);

        if (string.IsNullOrEmpty(raw))
        {
            detail = string.IsNullOrEmpty(ApJsBridge.BlockingError)
                ? "the JS difficulty module did not answer"
                : ApJsBridge.BlockingError;
            return false;
        }

        try
        {
            using var document = JsonDocument.Parse(raw);
            root = document.RootElement.Clone();
        }
        catch (JsonException exception)
        {
            detail = $"invalid difficulty-module JSON: {exception.Message}";
            return false;
        }

        if (!accepted && GetBool(root, "ok") == false)
        {
            detail = GetString(root, "reason");
            return true;
        }

        return accepted;
    }

    private static bool PayloadHasOk(string? payload)
    {
        if (string.IsNullOrEmpty(payload))
            return false;

        try
        {
            using var document = JsonDocument.Parse(payload);
            return GetBool(document.RootElement, "ok");
        }
        catch (JsonException)
        {
            return false;
        }
    }

    private static string BuildModuleRequest(string method, string args)
    {
        var parts = method.Split('.');
        var module = parts.Length == 2 ? parts[0] : "difficulty";
        var name = parts.Length == 2 ? parts[1] : method;

        return "{\"name\":" + JsonSerializer.Serialize(module) +
               ",\"method\":" + JsonSerializer.Serialize(name) +
               ",\"args\":" + args + "}";
    }

    private static bool GetBool(JsonElement root, string property)
        => root.ValueKind == JsonValueKind.Object
           && root.TryGetProperty(property, out var value)
           && value.ValueKind == JsonValueKind.True;

    private static int GetInt(JsonElement root, string property)
        => GetInt(root, property, 0);

    private static int GetInt(JsonElement root, string property, int fallback)
        => root.ValueKind == JsonValueKind.Object
           && root.TryGetProperty(property, out var value)
           && value.TryGetInt32(out var number)
            ? number
            : fallback;

    private static string GetString(JsonElement root, string property)
        => root.ValueKind == JsonValueKind.Object
           && root.TryGetProperty(property, out var value)
           && value.ValueKind == JsonValueKind.String
            ? value.GetString() ?? string.Empty
            : string.Empty;

    private static IReadOnlyList<string> GetStringArray(JsonElement root, string property)
    {
        if (root.ValueKind != JsonValueKind.Object
            || !root.TryGetProperty(property, out var value)
            || value.ValueKind != JsonValueKind.Array)
        {
            return Array.Empty<string>();
        }

        var items = new List<string>();
        foreach (var element in value.EnumerateArray())
        {
            if (element.ValueKind == JsonValueKind.String)
                items.Add(element.GetString() ?? string.Empty);
        }

        return items;
    }

    private static IReadOnlyList<int> GetIntArray(JsonElement root, string property)
    {
        if (root.ValueKind != JsonValueKind.Object
            || !root.TryGetProperty(property, out var value)
            || value.ValueKind != JsonValueKind.Array)
        {
            return Array.Empty<int>();
        }

        var items = new List<int>();
        foreach (var element in value.EnumerateArray())
        {
            if (element.ValueKind == JsonValueKind.Number && element.TryGetInt32(out var number))
                items.Add(number);
        }

        return items;
    }
}
