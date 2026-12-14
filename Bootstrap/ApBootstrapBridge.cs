using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using BbEeArchipelagoMod.Runtime;

namespace BbEeArchipelagoMod.Bootstrap;

/// <summary>The session facts pushed into <c>js/bbee_bootstrap.js</c>.</summary>
public readonly record struct ApBootstrapPlan(
    bool Enabled,
    string Seed,
    int Team,
    int Slot,
    string SlotName,
    int StartingCharacter)
{
    public string Signature
        => $"{(Enabled ? 1 : 0)}|{Seed}|{Team}|{Slot}|{SlotName}|{StartingCharacter}";

    public override string ToString()
        => $"enabled={Enabled} seed={(string.IsNullOrEmpty(Seed) ? "<none>" : Seed)} " +
           $"team={Team} slot={Slot} starting={StartingCharacter}";
}

/// <summary>One <c>bootstrap.ensure</c> answer. The actual pass is asynchronous in JS.</summary>
public readonly record struct ApBootstrapEnsureOutcome(
    bool Ok,
    string Decision,
    bool Started,
    bool SkipTutorial,
    bool SkipActiveBattle,
    bool OpenLobby,
    bool BlockPrep,
    bool SavePending,
    string Reason)
{
    public static ApBootstrapEnsureOutcome Failure(string reason)
        => new(false, "unavailable", false, false, false, false, false, false, reason ?? string.Empty);
}

/// <summary>Snapshot of the JS bootstrap module, used by diagnostics and F1.</summary>
public sealed class ApBootstrapSnapshot
{
    public bool Armed { get; init; }
    public bool Patched { get; init; }
    public string PatchParts { get; init; } = string.Empty;
    public bool TutorialPatched { get; init; }
    public bool PedestalPatched { get; init; }
    public bool LobbyLockPatched { get; init; }
    public bool PrepPatched { get; init; }
    public bool LoginSeen { get; init; }
    public bool TutorialSkipped { get; init; }
    public bool LobbyApplied { get; init; }
    public bool QuestRefreshPending { get; init; }
    public bool Busy { get; init; }
    public bool SavePending { get; init; }
    public bool PolicyFallback { get; init; }
    public int PrepBlocked { get; init; }
    public int LateSkips { get; init; }
    public int TutorialSkips { get; init; }
    public int LobbyWrites { get; init; }
    public int ModesAdded { get; init; }
    public int Saves { get; init; }
    public int PedestalForced { get; init; }
    public int Errors { get; init; }
    public int DiagnosticErrors { get; init; }
    public string LastError { get; init; } = string.Empty;
    public string LastAction { get; init; } = string.Empty;
    public string Seed { get; init; } = string.Empty;
    public string SessionKey { get; init; } = string.Empty;
    public bool SaveLoaded { get; init; }
    public bool TutorialBattleActive { get; init; }
    public int GuideNewbie { get; init; }
    public bool NewbieTutorial { get; init; }
    public int OwnedActors { get; init; }
    public int StdTryTimes { get; init; }
    public int HeatLevel { get; init; }
    public IReadOnlyList<string> Modes { get; init; } = Array.Empty<string>();
    public string CurrentMode { get; init; } = string.Empty;
    public IReadOnlyList<string> LockParts { get; init; } = Array.Empty<string>();
    public bool LockPlotFragment { get; init; }
    public bool LockHeat { get; init; }
    public string ElevatorRequire { get; init; } = string.Empty;
    public string Quest8 { get; init; } = string.Empty;
    public int TotalBreedTimes { get; init; }
    public int Item4001 { get; init; }
    public int GuidesDone { get; init; }
    public int GuidesTotal { get; init; }
    public int QuestsReward { get; init; }
    public int QuestsTotal { get; init; }
    public string QuestHist { get; init; } = string.Empty;
    public int QuestOmitted { get; init; }
    public string QuestOmittedIds { get; init; } = string.Empty;
    public int Crystals { get; init; }

    public string DiagnosticsKey
        => $"{PatchParts}|{LoginSeen}|{TutorialSkipped}|{LobbyApplied}|{QuestRefreshPending}|{Busy}|{SavePending}|" +
           $"{PrepBlocked}|{LateSkips}|{TutorialSkips}|{LobbyWrites}|{ModesAdded}|{Saves}|" +
           $"{Errors}|{LastError}|{LastAction}|{SaveLoaded}|{TutorialBattleActive}|" +
           $"{GuideNewbie}|{NewbieTutorial}|{OwnedActors}|{StdTryTimes}|{HeatLevel}|" +
           $"{string.Join(",", Modes)}|{CurrentMode}|{string.Join(",", LockParts)}|" +
           $"{LockPlotFragment}|{LockHeat}|{ElevatorRequire}|{Quest8}|{TotalBreedTimes}|{Item4001}|" +
           $"{GuidesDone}/{GuidesTotal}|{QuestsReward}/{QuestsTotal}|{QuestHist}|" +
           $"{QuestOmitted}|{QuestOmittedIds}|{Crystals}";

    public string EnsureKey
        => $"{SessionKey}|{SaveLoaded}|{LoginSeen}|{TutorialSkipped}|{LobbyApplied}|{QuestRefreshPending}|" +
           $"{Busy}|{SavePending}|{PrepBlocked}|{Errors}|{TutorialBattleActive}|{GuideNewbie}|" +
           $"{OwnedActors}|{StdTryTimes}|{string.Join(",", Modes)}|" +
           $"{GuidesDone}/{GuidesTotal}|{QuestsReward}/{QuestsTotal}|{Crystals}";

    public string Describe()
        => $"armed={Armed} patched={Patched} parts={(PatchParts.Length == 0 ? "none" : PatchParts)} " +
           $"login={LoginSeen} tutorial={(TutorialSkipped ? "done" : "pending")} " +
           $"lobby={(LobbyApplied ? "open" : "pending")} refreshPending={QuestRefreshPending} busy={Busy} savePending={SavePending} " +
           $"guide={GuideNewbie} newbie={NewbieTutorial} owned={OwnedActors} " +
           $"stdTry={StdTryTimes} heat={HeatLevel} modes=[{string.Join(",", Modes)}] " +
           $"current={CurrentMode} lock=[{string.Join(",", LockParts)}] " +
           $"lockPlot={LockPlotFragment} quest8={Quest8} elevator={(ElevatorRequire.Length == 0 ? "<none>" : ElevatorRequire)} " +
           $"totalRuns={TotalBreedTimes} item4001={Item4001} " +
           $"guides={GuidesDone}/{GuidesTotal} quests={QuestsReward}/{QuestsTotal} " +
           $"questHist={(QuestHist.Length == 0 ? "<none>" : QuestHist)} " +
           $"questOmitted={QuestOmitted}" +
           $"{(QuestOmittedIds.Length == 0 ? string.Empty : "(" + QuestOmittedIds + ")")} " +
           $"crystals={Crystals} prepBlocked={PrepBlocked} " +
           $"lateSkips={LateSkips} saves={Saves} policyFallback={PolicyFallback} errors={Errors} " +
           $"lastAction={(LastAction.Length == 0 ? "none" : LastAction)} " +
           $"lastError={(LastError.Length == 0 ? "none" : LastError)}";
}

/// <summary>
/// C# wrapper around the <c>bootstrap</c> module of <c>js/bbee_bootstrap.js</c> (#86).
/// Every call is main-thread only and synchronous through the #70 JS bridge.
/// </summary>
public static class ApBootstrapBridge
{
    private const int TimeoutMs = 1000;

    public static bool Arm(ApBootstrapPlan plan, out string detail)
    {
        detail = string.Empty;
        var args = JsonSerializer.Serialize(new
        {
            enabled = plan.Enabled,
            seed = plan.Seed,
            team = plan.Team,
            slot = plan.Slot,
            slotName = plan.SlotName,
            startingCharacter = plan.StartingCharacter,
            dialogue = ApBootstrapPolicy.DialogueId,
            dialogues = ApBootstrapPolicy.DialogueIds.ToArray(),
            guides = ApBootstrapPolicy.GuidePlan
                .Select(guide => new { key = guide.Key, value = guide.Value })
                .ToArray(),
            quests = ApBootstrapPolicy.QuestPlan.ToArray(),
            questAudit = ApBootstrapPolicy.PcQuestIds.ToArray(),
            omittedQuests = ApBootstrapPolicy.OmittedQuestIds.ToArray()
        });

        if (!TryCall("bootstrap.arm", args, out var root, out detail))
            return false;

        if (!GetBool(root, "ok"))
            return false;

        // Keep retrying until the tutorial/pedestal patches are installed: a login
        // before that point would start the vanilla tutorial.
        if (!GetBool(root, "patched"))
        {
            detail = "the bootstrap patches are not installed";
            return false;
        }

        return true;
    }

    public static ApBootstrapEnsureOutcome Ensure()
    {
        if (!TryCall("bootstrap.ensure", "{}", out var root, out var detail))
            return ApBootstrapEnsureOutcome.Failure(detail);

        if (!GetBool(root, "ok"))
        {
            return ApBootstrapEnsureOutcome.Failure(
                GetString(root, "reason").Length == 0
                    ? "the bootstrap module did not answer"
                    : GetString(root, "reason"));
        }

        return new ApBootstrapEnsureOutcome(
            true,
            GetString(root, "decision"),
            GetBool(root, "started"),
            GetBool(root, "skipTutorial"),
            GetBool(root, "skipActiveBattle"),
            GetBool(root, "openLobby"),
            GetBool(root, "blockPrep"),
            GetBool(root, "savePending"),
            GetString(root, "reason"));
    }

    public static ApBootstrapSnapshot? Snapshot()
    {
        if (!TryCall("bootstrap.state", "{}", out var root, out _))
            return null;

        if (!GetBool(root, "ok"))
            return null;

        var plan = root.TryGetProperty("plan", out var planElement)
                   && planElement.ValueKind == JsonValueKind.Object
            ? planElement
            : default;

        return new ApBootstrapSnapshot
        {
            Armed = GetBool(root, "armed"),
            Patched = GetBool(root, "patched"),
            PatchParts = GetString(root, "patchParts"),
            TutorialPatched = GetBool(root, "tutorialPatched"),
            PedestalPatched = GetBool(root, "pedestalPatched"),
            LobbyLockPatched = GetBool(root, "lobbyLockPatched"),
            PrepPatched = GetBool(root, "prepPatched"),
            LoginSeen = GetBool(root, "loginSeen"),
            TutorialSkipped = GetBool(root, "tutorialSkipped"),
            LobbyApplied = GetBool(root, "lobbyApplied"),
            QuestRefreshPending = GetBool(root, "questRefreshPending"),
            Busy = GetBool(root, "busy"),
            SavePending = GetBool(root, "savePending"),
            PolicyFallback = GetBool(root, "policyFallback"),
            PrepBlocked = GetInt(root, "prepBlocked"),
            LateSkips = GetInt(root, "lateSkips"),
            TutorialSkips = GetInt(root, "tutorialSkips"),
            LobbyWrites = GetInt(root, "lobbyWrites"),
            ModesAdded = GetInt(root, "modesAdded"),
            Saves = GetInt(root, "saves"),
            PedestalForced = GetInt(root, "pedestalForced"),
            Errors = GetInt(root, "errors"),
            DiagnosticErrors = GetInt(root, "diagnosticErrors"),
            LastError = GetString(root, "lastError"),
            LastAction = GetString(root, "lastAction"),
            Seed = plan.ValueKind == JsonValueKind.Object ? GetString(plan, "seed") : string.Empty,
            SessionKey = GetString(root, "sessionKey"),
            SaveLoaded = GetBool(root, "saveLoaded"),
            TutorialBattleActive = GetBool(root, "tutorialBattleActive"),
            GuideNewbie = GetInt(root, "guideNewbie"),
            NewbieTutorial = GetBool(root, "newbieTutorial"),
            OwnedActors = GetInt(root, "ownedActors"),
            StdTryTimes = GetInt(root, "stdTryTimes"),
            HeatLevel = GetInt(root, "heatLevel"),
            Modes = GetStringArray(root, "modes"),
            CurrentMode = GetString(root, "currentMode"),
            LockParts = GetStringArray(root, "lockParts"),
            LockPlotFragment = GetBool(root, "lockPlotFragment"),
            LockHeat = GetBool(root, "lockHeat"),
            ElevatorRequire = GetString(root, "elevatorRequire"),
            Quest8 = GetString(root, "quest8"),
            TotalBreedTimes = GetInt(root, "totalBreedTimes"),
            Item4001 = GetInt(root, "item4001"),
            GuidesDone = GetInt(root, "guidesDone"),
            GuidesTotal = GetInt(root, "guidesTotal"),
            QuestsReward = GetInt(root, "questsReward"),
            QuestsTotal = GetInt(root, "questsTotal"),
            QuestHist = GetString(root, "questHist"),
            QuestOmitted = GetInt(root, "questOmitted"),
            QuestOmittedIds = GetString(root, "questOmittedIds"),
            Crystals = GetInt(root, "crystals")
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
                ? "the JS bootstrap module did not answer"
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
            detail = $"invalid bootstrap-module JSON: {exception.Message}";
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
        var module = parts.Length == 2 ? parts[0] : "bootstrap";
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
        => root.ValueKind == JsonValueKind.Object
           && root.TryGetProperty(property, out var value)
           && value.TryGetInt32(out var number)
            ? number
            : 0;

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
}
