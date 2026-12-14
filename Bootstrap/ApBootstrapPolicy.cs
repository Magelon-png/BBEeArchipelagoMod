using System;
using System.Collections.Generic;
using System.Linq;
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

    /// <summary>One PC guide completion flag and its target value (Discovery 46 Appendix B).</summary>
    public sealed record ApBootstrapGuide(string Key, int Value);

    /// <summary>
    /// The 54 PC guide completion flags (#173). The map is written raise-only with one
    /// whole-map <c>ForceSendStatus</c>; the 19 non-PC keys and the
    /// <c>TeamPvePhaseFiveFinalBossSelectTip</c> zero-value row are excluded.
    /// </summary>
    public static IReadOnlyList<ApBootstrapGuide> GuidePlan { get; } = new[]
    {
        new ApBootstrapGuide("ActorUnlock", 1),
        new ApBootstrapGuide("BattleChallenge", 2),
        new ApBootstrapGuide("BattleCoopBreedRoomSelect", 1),
        new ApBootstrapGuide("BossRushMatchEnter", 1),
        new ApBootstrapGuide("BreedContract", 1),
        new ApBootstrapGuide("BreedEliteEvent", 1),
        new ApBootstrapGuide("BreedEvent", 1),
        new ApBootstrapGuide("BreedGamble", 1),
        new ApBootstrapGuide("BreedHpShop", 1),
        new ApBootstrapGuide("BreedPotentialRoom", 1),
        new ApBootstrapGuide("BreedRestRoom", 1),
        new ApBootstrapGuide("BreedRoomSelect", 1),
        new ApBootstrapGuide("BreedRoomSelectMulti", 1),
        new ApBootstrapGuide("BreedShop", 1),
        new ApBootstrapGuide("ChoosePreferedBless", 1),
        new ApBootstrapGuide("Collection", 1),
        new ApBootstrapGuide("ConsciousCrystal", 1),
        new ApBootstrapGuide("ConsciousLevel", 1),
        new ApBootstrapGuide("CoopBossRushSelectCharacters", 1),
        new ApBootstrapGuide("CoopBossRushSelectRewards", 1),
        new ApBootstrapGuide("CoopBreedFinish", 1),
        new ApBootstrapGuide("CoopDeviceBinding", 1),
        new ApBootstrapGuide("CoopSelectInherits", 1),
        new ApBootstrapGuide("CoopSelectPotential", 1),
        new ApBootstrapGuide("FinalSkin", 1),
        new ApBootstrapGuide("GuideBreed", 4),
        new ApBootstrapGuide("GuideNewbie", 1),
        new ApBootstrapGuide("PveShop", 1),
        new ApBootstrapGuide("PveTeamMatchEnter", 1),
        new ApBootstrapGuide("PveTeamMatchUnlock", 1),
        new ApBootstrapGuide("PveTeamMatch_FirstSelectRoom", 1),
        new ApBootstrapGuide("PvpBless", 1),
        new ApBootstrapGuide("PvpEnter", 1),
        new ApBootstrapGuide("PvpHealthFlask", 1),
        new ApBootstrapGuide("PvpPackageOpen", 1),
        new ApBootstrapGuide("PvpPotentialEquip", 1),
        new ApBootstrapGuide("PvpSelfDie", 1),
        new ApBootstrapGuide("PvpShop", 1),
        new ApBootstrapGuide("PvpSummonSkill", 1),
        new ApBootstrapGuide("PvpWin", 1),
        new ApBootstrapGuide("SanDebuff", 1),
        new ApBootstrapGuide("Teacher", 1),
        new ApBootstrapGuide("TipBattleStart", 1),
        new ApBootstrapGuide("TipChangeFesTab", 1),
        new ApBootstrapGuide("TipChangeHeat", 3),
        new ApBootstrapGuide("TipHeatOpenPc", 1),
        new ApBootstrapGuide("TipHpLow", 1),
        new ApBootstrapGuide("TipJumpDown", 3),
        new ApBootstrapGuide("TipJumpDownEx", 3),
        new ApBootstrapGuide("TipPhase3BUnlocked", 1),
        new ApBootstrapGuide("TipRemoveDebuff", 1),
        new ApBootstrapGuide("TipShowStage3BUnlockTip", 1),
        new ApBootstrapGuide("TipTeacherSkill", 1),
        new ApBootstrapGuide("TipUltraSkill", 1)
    };

    /// <summary>
    /// The 35-quest safe subset (#173, Discovery 46 + the owner's 2026-12-08 additions of
    /// quest 10 "Power of Mind Crystal", quest 11 "Abnormal IO" and quest 12 "Unlimited
    /// Potential"): the thirteen mains through quest 12 in <c>MainQuestList</c> order,
    /// the twelve 1001–1012 branches, the eight 2000–2007 branches, and 3100/3101.
    /// Quest 32 and the four ICEY chain quests stay out.
    /// </summary>
    public static IReadOnlyList<int> QuestPlan { get; } = new[]
    {
        1, 2, 3, 4, 5, 6, 61, 7, 8, 9, 10, 11, 12,
        1001, 1002, 1003, 1004, 1005, 1006, 1007, 1008, 1009, 1010, 1011, 1012,
        2000, 2001, 2002, 2003, 2004, 2005, 2006, 2007,
        3100, 3101
    };

    /// <summary>
    /// Every PC quest id in the current build, used only for the F1 histogram and to
    /// report the intentionally omitted entries. The write plan is <see cref="QuestPlan"/>.
    /// </summary>
    public static IReadOnlyList<int> PcQuestIds { get; } = new[]
    {
        1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 14, 15, 16, 17, 18, 19, 20, 21, 22, 23,
        24, 25, 26, 27, 28, 29, 30, 31, 32, 61, 231, 271,
        1001, 1002, 1003, 1004, 1005, 1006, 1007, 1008, 1009, 1010, 1011, 1012,
        2000, 2001, 2002, 2003, 2004, 2005, 2006, 2007,
        3000, 3001, 3002, 3003,
        3100, 3101,
        6001, 6002, 6003, 6004, 6005, 6006, 6007, 6008, 6009, 6010, 6011
    };

    /// <summary>The PC quests intentionally left out of the new-save write (#173).</summary>
    public static IReadOnlyList<int> OmittedQuestIds { get; } = PcQuestIds
        .Where(id => !QuestPlan.Contains(id))
        .ToArray();

    public const int DialogueId = 30000;

    /// <summary>
    /// Plot dialogues completed on a fresh save. 30000 is the plot-fragment switch; 90200
    /// (LC_NEO_03) is the Ocmic wake dialogue that reveals the lobby mind-level screen next
    /// to Neo; 90301 is the Neo scene dialogue.
    /// </summary>
    public static IReadOnlyList<int> DialogueIds { get; } = new[] { DialogueId, 90200, 90301 };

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
