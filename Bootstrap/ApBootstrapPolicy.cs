using System;
using System.Text.Json;

namespace BbEeArchipelagoMod.Bootstrap;

/// <summary>
/// Facts gathered by <c>js/bbee_bootstrap.js</c> at the login seam and on the post-login
/// ensure pass. All values are cheap gameplay reads; no mutation happens here.
/// </summary>
public readonly record struct ApBootstrapInput(
    bool Armed,
    bool SaveLoaded,
    bool LoginSeen,
    bool TutorialBattleActive,
    int GuideNewbie,
    int NormalTryTimes,
    int OwnedActorCount,
    bool LobbyApplied)
{
    public bool TutorialPending => GuideNewbie < 1;

    public bool FreshSave => NormalTryTimes == 0;

    public bool HasCharacter => OwnedActorCount > 0;
}

/// <summary>
/// One bootstrap decision. The JS module owns the game mutations; this only decides what
/// is safe to do next, so the rule can be unit-tested without the game.
/// </summary>
public readonly record struct ApBootstrapDecision(
    bool SkipTutorial,
    bool SkipActiveTutorialBattle,
    bool OpenLobby,
    bool BlockPrepRoom,
    string Label,
    string Reason)
{
    public bool ShouldAct => SkipTutorial || SkipActiveTutorialBattle || OpenLobby;
}

/// <summary>
/// Pure decision table for issue #86 (discovery 04 §7/§12 and discovery 19 §5.5).
///
/// <list type="number">
/// <item>AP disabled → no-op (vanilla saves are untouched);</item>
/// <item>save not loaded → wait;</item>
/// <item>no owned base actor → the prep room stays closed until #75 grants the
///       <c>slot_data</c> starting character;</item>
/// <item>a tutorial battle is already active → skip it (the late-install fallback;
///       the lobby bootstrap may need one restart);</item>
/// <item>the login seam has not run yet → wait (the guide progress map is not loaded
///       before <c>GetStatusFromServer</c>);</item>
/// <item><c>GuideNewbie &lt; 1</c> → mirror the vanilla tutorial skip;</item>
/// <item>a fresh save (<c>normal_try_times == 0</c>) that has not been bootstrapped →
///       open the lobby story chain.</item>
/// </list>
/// </summary>
public static class ApBootstrapPolicy
{
    public const string LabelDisabled = "disabled";
    public const string LabelWaitForSave = "wait-for-save";
    public const string LabelWaitForLogin = "wait-for-login";
    public const string LabelLateTutorial = "late-tutorial";
    public const string LabelTutorialAndLobby = "tutorial+lobby";
    public const string LabelTutorial = "tutorial";
    public const string LabelLobby = "lobby";
    public const string LabelPrepBlocked = "prep-blocked";
    public const string LabelReady = "ready";
    public const string LabelInvalid = "invalid";

    public static ApBootstrapDecision Decide(ApBootstrapInput input)
    {
        if (!input.Armed)
        {
            return Result(
                false,
                false,
                false,
                false,
                LabelDisabled,
                "Archipelago is inactive; the vanilla save is not touched");
        }

        if (!input.SaveLoaded)
        {
            return Result(
                false,
                false,
                false,
                false,
                LabelWaitForSave,
                "the save is not loaded");
        }

        var blockPrepRoom = !input.HasCharacter;

        if (input.TutorialBattleActive)
        {
            return Result(
                false,
                true,
                false,
                blockPrepRoom,
                LabelLateTutorial,
                "the tutorial battle is already active; skip it and re-run the lobby " +
                "bootstrap after the next login");
        }

        if (!input.LoginSeen)
        {
            return Result(
                false,
                false,
                false,
                blockPrepRoom,
                LabelWaitForLogin,
                "GetStatusFromServer has not produced the guide progress map yet");
        }

        var skipTutorial = input.TutorialPending;
        var openLobby = input.FreshSave && !input.LobbyApplied;

        if (skipTutorial && openLobby)
        {
            return Result(
                true,
                false,
                true,
                blockPrepRoom,
                LabelTutorialAndLobby,
                "fresh save: complete the tutorial and open the lobby story chain");
        }

        if (skipTutorial)
        {
            return Result(
                true,
                false,
                false,
                blockPrepRoom,
                LabelTutorial,
                "GuideNewbie is not complete");
        }

        if (openLobby)
        {
            return Result(
                false,
                false,
                true,
                blockPrepRoom,
                LabelLobby,
                "fresh save: open the lobby story chain");
        }

        if (blockPrepRoom)
        {
            return Result(
                false,
                false,
                false,
                true,
                LabelPrepBlocked,
                "no base actor is owned; the slot_data starting character has not been granted");
        }

        return Result(
            false,
            false,
            false,
            false,
            LabelReady,
            "the bootstrap state is already valid");
    }

    /// <summary>
    /// Synchronous bridge entry point used by <c>js/bbee_bootstrap.js</c>. Returns a
    /// compact JSON answer; a malformed request can never enable an action.
    /// </summary>
    public static string Evaluate(string? requestJson)
    {
        try
        {
            using var document = JsonDocument.Parse(requestJson ?? "{}");
            var root = document.RootElement;

            var input = new ApBootstrapInput(
                Armed: GetBool(root, "enabled"),
                SaveLoaded: GetBool(root, "saveLoaded"),
                LoginSeen: GetBool(root, "loginSeen"),
                TutorialBattleActive: GetBool(root, "tutorialBattleActive"),
                GuideNewbie: GetInt(root, "guideNewbie"),
                NormalTryTimes: GetInt(root, "normalTryTimes"),
                OwnedActorCount: GetInt(root, "ownedActorCount"),
                LobbyApplied: GetBool(root, "lobbyApplied"));

            var decision = Decide(input);

            return JsonSerializer.Serialize(new
            {
                ok = true,
                decision = decision.Label,
                skipTutorial = decision.SkipTutorial,
                skipActiveBattle = decision.SkipActiveTutorialBattle,
                openLobby = decision.OpenLobby,
                blockPrep = decision.BlockPrepRoom,
                reason = decision.Reason
            });
        }
        catch (Exception exception)
        {
            return JsonSerializer.Serialize(new
            {
                ok = false,
                decision = LabelInvalid,
                skipTutorial = false,
                skipActiveBattle = false,
                openLobby = false,
                blockPrep = true,
                reason = $"the bootstrap policy failed: {exception.GetType().Name}: {exception.Message}"
            });
        }
    }

    private static ApBootstrapDecision Result(
        bool skipTutorial,
        bool skipActiveTutorialBattle,
        bool openLobby,
        bool blockPrepRoom,
        string label,
        string reason)
        => new(
            skipTutorial,
            skipActiveTutorialBattle,
            openLobby,
            blockPrepRoom,
            label,
            reason ?? string.Empty);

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
}
