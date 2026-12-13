"use strict";

const { suite, test, equal, ok, includes } = require("../lib/harness");
const { createSandbox } = require("../lib/sandbox");

// #173: a fresh AP save writes the C#-owned guide/quest plan once. The plan is passed
// through bootstrap.arm; the JS module must not keep the old partial quest chain.

const REWARD = 4;
const DIALOGUE = 30000;

function makeModules(options) {
    const opts = options || {};
    const counters = {
        forcePosts: 0,
        socketGuidePosts: 0,
        refreshes: 0,
        saves: 0,
        handIns: 0,
        tutorialChecks: 0,
        newbieMirror: 0,
        dialogueUnlocks: 0,
        questStates: {},
        guideProgs: {},
        crystals: typeof opts.crystals === "number" ? opts.crystals : 3
    };

    function GuideManager() { }
    GuideManager.prototype.GetStatusFromServer = function () {
        return Promise.resolve("server-status");
    };
    GuideManager.Instance = new GuideManager();
    GuideManager.Instance.CurProgs = counters.guideProgs;
    GuideManager.Instance.GetGuideProgByIndex = function (key) {
        return counters.guideProgs[key] || 0;
    };
    GuideManager.Instance.ForceSendStatus = function () {
        counters.forcePosts += 1;
        return Promise.resolve(true);
    };
    GuideManager.Instance.SetAndSendGuideProg = function (key, value) {
        counters.socketGuidePosts += 1;
        counters.guideProgs[key] = value;
        return Promise.resolve(true);
    };

    const quests = {
        Quests: {},
        createQuest(id) {
            const quest = { questId: id, state: 0, needFinishPrompt: false };
            this.Quests[id] = quest;
            counters.questStates[id] = 0;
            return quest;
        },
        GetQuestState(id) {
            const quest = this.Quests[id];
            return quest ? quest.state : 0;
        },
        HandIn(id) {
            counters.handIns += 1;
        }
    };

    const dialogue = {
        plotDialogue: {},
        dialogueUnlocked(id) {
            return !!this.plotDialogue[id];
        },
        UnlockDialogue(id) {
            counters.dialogueUnlocks += 1;
            this.plotDialogue[id] = { finished: false };
        }
    };

    const player = {
        baseActorPack: { dict: { 100101: {} } },
        heatRecord: { currentLevel: 0 },
        GetOwnBaseActorCount() {
            return 1;
        },
        GetBreedDungeonRecord() {
            return { normal_try_times: typeof opts.normalTryTimes === "number" ? opts.normalTryTimes : 0 };
        },
        GetDungeonAvailableMode() {
            return [1, 2, 4];
        },
        AddDungeonAvailableMode() { },
        GetDungeonMode() {
            return 4;
        },
        GetItemCount() {
            return 0;
        },
        GetConsciousCrystalCount() {
            return counters.crystals;
        }
    };

    const saveManager = {
        loaded: true,
        Instance: {
            _isSaving: false,
            ManualSave() {
                counters.saves += 1;
            }
        }
    };

    const taskUtil = {
        CheckTask() {
            counters.tutorialChecks += 1;
        }
    };

    const questNetwork = {
        GetQuests() {
            counters.refreshes += 1;
            return Promise.resolve(true);
        }
    };

    const util = {
        SetPlayerData(key, value) {
            if (key === "NewbieTutorial" && value === true) {
                counters.newbieMirror += 1;
            }
        },
        GetPlayerData() {
            return false;
        }
    };

    const guideUtils = {
        GetTotalBreedTimes() {
            return 0;
        },
        GetGuideLockStatus() {
            return { LockParts: [], LockPlotFragment: false, LockHeat: false };
        }
    };

    const questStateNames = {
        0: "None",
        1: "Unlock",
        2: "InProgress",
        3: "Finished",
        4: "Reward",
        None: 0,
        Unlock: 1,
        InProgress: 2,
        Finished: 3,
        Reward: 4
    };

    return {
        counters,
        quests,
        dialogue,
        modules: {
            "GamePlay/Guide/GuideManager": { default: GuideManager },
            "GamePlay/Guide/GuideUtils": { GuideUtils: guideUtils },
            "Core/Util": { U: util },
            "Server/Module/Task": { TaskUtil: taskUtil },
            "Server/Model/Player": { ModelPlayer: { Instance: player } },
            "Server/Model/Quest": { ModelQuest: { Instance: quests } },
            "Server/Model/PlotDialogue": { ModelPlotDialogue: { Instance: dialogue } },
            "GamePlay/Quest/QuestNetWorkHandler": questNetwork,
            "Manager/TsDataSaveManager": { default: saveManager },
            "GamePlay/Battle/BattleJs": {
                default: { Instance: { BattleClassName: "BattleLobby" } }
            },
            "Misc": {
                Misc: { lobbySceneMisc: { elevator2fRequireTask: "8_3" } }
            },
            "DataBinding": {
                DB: { Quest: { QuestData: { FinishedList: {} } } }
            },
            "Gen/pbdef": {
                ETaskScope: { All: 0 },
                ETaskType: { FinishNewbieTutorial: 156 },
                EQuestState: questStateNames,
                EBreedDungeonMode: {
                    1: "Normal",
                    2: "Master",
                    4: "Expert",
                    Normal: 1,
                    Master: 2,
                    Expert: 4
                }
            }
        }
    };
}

const PLAN = {
    dialogue: DIALOGUE,
    dialogues: [DIALOGUE, 90200, 90301],
    guides: [
        { key: "GuideNewbie", value: 1 },
        { key: "GuideBreed", value: 4 },
        { key: "TipHpLow", value: 1 }
    ],
    quests: [1, 2, 3],
    questAudit: [1, 2, 3, 10],
    omittedQuests: [10]
};

function bootstrapSandbox(options) {
    const opts = options || {};
    const setup = makeModules(opts);
    const sandbox = createSandbox({ modules: setup.modules });
    sandbox.evaluate("bbee_bootstrap.js");
    const api = sandbox.api("bootstrap");
    api.arm({
        enabled: opts.armed === false ? false : true,
        seed: "seed",
        team: 0,
        slot: 1,
        slotName: "Test",
        startingCharacter: 100101,
        dialogue: PLAN.dialogue,
        dialogues: PLAN.dialogues,
        guides: PLAN.guides,
        quests: PLAN.quests,
        questAudit: PLAN.questAudit,
        omittedQuests: PLAN.omittedQuests
    });
    return { sandbox, api, setup };
}

function guideInstance(sandbox) {
    return sandbox.context.require("GamePlay/Guide/GuideManager").default.Instance;
}

suite("bootstrap / complete tutorial and quest plan", () => {
    test("a fresh save writes the plan once", async () => {
        const { sandbox, api, setup } = bootstrapSandbox();
        const guide = guideInstance(sandbox);

        await guide.GetStatusFromServer();

        equal(setup.counters.forcePosts, 2, "tutorial + full guide map posts");
        equal(guide.CurProgs.GuideNewbie, 1, "tutorial flag");
        equal(guide.CurProgs.GuideBreed, 4, "GuideBreed target");
        equal(guide.CurProgs.TipHpLow, 1, "TipHpLow target");
        equal(setup.quests.Quests[1].state, REWARD, "quest 1 Reward");
        equal(setup.quests.Quests[2].state, REWARD, "quest 2 Reward");
        equal(setup.quests.Quests[3].state, REWARD, "quest 3 Reward");
        equal(setup.quests.Quests[1].needFinishPrompt, false, "no claim prompt");
        equal(setup.quests.Quests[10], undefined, "omitted quest is untouched");
        equal(setup.counters.handIns, 0, "HandIn is never called");
        equal(setup.dialogue.plotDialogue[DIALOGUE].finished, true, "dialogue 30000 finished");
        equal(setup.dialogue.plotDialogue[90200].finished, true, "Ocmic wake dialogue 90200 finished");
        equal(setup.dialogue.plotDialogue[90301].finished, true, "Neo dialogue 90301 finished");
        equal(setup.counters.refreshes, 1, "one GetQuests refresh");
        equal(setup.counters.saves, 1, "one ManualSave");
        equal(setup.counters.tutorialChecks, 1, "tutorial achievement check");
        equal(setup.counters.newbieMirror, 1, "NewbieTutorial mirror");

        const state = api.state();
        equal(state.guidesDone, 3, "guides done");
        equal(state.guidesTotal, 3, "guides total");
        equal(state.questsReward, 3, "quests Reward");
        equal(state.questsTotal, 4, "quest audit total");
        includes(state.questHist, "Reward:3", "histogram");
        equal(state.questOmitted, 1, "omitted count");
        equal(state.questOmittedIds, "10", "omitted ids");
        equal(state.crystals, 3, "crystal count");
    });

    test("a second login is idempotent", async () => {
        const { sandbox, api, setup } = bootstrapSandbox();
        const guide = guideInstance(sandbox);

        await guide.GetStatusFromServer();
        const firstPosts = setup.counters.forcePosts;
        const firstRefreshes = setup.counters.refreshes;
        const firstSaves = setup.counters.saves;

        await guide.GetStatusFromServer();

        equal(setup.counters.forcePosts, firstPosts, "no second guide post");
        equal(setup.counters.refreshes, firstRefreshes, "no second quest refresh");
        equal(setup.counters.saves, firstSaves, "no second save");
        equal(api.state().lobbyApplied, true, "lobby marked open");
    });

    test("an existing progressed save is untouched", async () => {
        const { sandbox, api, setup } = bootstrapSandbox({ normalTryTimes: 1 });
        setup.dialogue.plotDialogue[90200] = { finished: true };
        setup.dialogue.plotDialogue[90301] = { finished: true };
        const guide = guideInstance(sandbox);
        guide.CurProgs.GuideNewbie = 1;

        await guide.GetStatusFromServer();

        equal(setup.counters.forcePosts, 0, "no guide post");
        equal(setup.counters.refreshes, 0, "no quest refresh");
        equal(setup.counters.saves, 0, "no save");
        equal(Object.keys(setup.quests.Quests).length, 0, "no quest created");
    });

    test("a vanilla save is untouched", async () => {
        const { sandbox, api, setup } = bootstrapSandbox({ armed: false });
        const guide = guideInstance(sandbox);

        await guide.GetStatusFromServer();

        equal(setup.counters.forcePosts, 0, "no guide post");
        equal(setup.counters.refreshes, 0, "no quest refresh");
        equal(setup.counters.saves, 0, "no save");
        equal(Object.keys(setup.quests.Quests).length, 0, "no quest created");
        equal(api.state().armed, false, "disarmed");
    });

    test("the lobby mind-level dialogues are completed", async () => {
        const setup = makeModules();
        const sandbox = createSandbox({ modules: setup.modules });
        sandbox.evaluate("bbee_bootstrap.js");
        const api = sandbox.api("bootstrap");
        api.arm({
            enabled: true,
            seed: "seed",
            team: 0,
            slot: 1,
            slotName: "Test",
            startingCharacter: 100101,
            dialogue: DIALOGUE,
            dialogues: [DIALOGUE, 90200, 90301],
            guides: [{ key: "GuideNewbie", value: 1 }],
            quests: [1],
            questAudit: [1],
            omittedQuests: []
        });
        const guide = guideInstance(sandbox);
        guide.CurProgs.GuideNewbie = 1;

        await guide.GetStatusFromServer();

        equal(setup.dialogue.plotDialogue[DIALOGUE].finished, true, "dialogue 30000");
        equal(setup.dialogue.plotDialogue[90200].finished, true, "Ocmic wake dialogue 90200");
        equal(setup.dialogue.plotDialogue[90301].finished, true, "Neo dialogue 90301");
    });

    test("an existing AP save gets the lobby dialogues repaired", async () => {
        const { sandbox, api, setup } = bootstrapSandbox({ normalTryTimes: 1 });
        setup.dialogue.plotDialogue[90301] = { finished: false };
        const guide = guideInstance(sandbox);
        guide.CurProgs.GuideNewbie = 1;

        await guide.GetStatusFromServer();

        equal(setup.dialogue.plotDialogue[90200].finished, true, "Ocmic wake dialogue added");
        equal(setup.dialogue.plotDialogue[90301].finished, true, "Neo dialogue repaired");
        equal(setup.dialogue.plotDialogue[30000], undefined, "30000 is not added");
        equal(setup.counters.saves, 1, "one save for the repair");
    });

    test("an empty plan fails closed instead of using the old chain", async () => {
        const setup = makeModules();
        const sandbox = createSandbox({ modules: setup.modules });
        sandbox.evaluate("bbee_bootstrap.js");
        const api = sandbox.api("bootstrap");
        api.arm({
            enabled: true,
            seed: "seed",
            team: 0,
            slot: 1,
            slotName: "Test",
            startingCharacter: 100101,
            dialogue: DIALOGUE,
            guides: [],
            quests: [],
            questAudit: [],
            omittedQuests: []
        });
        const guide = guideInstance(sandbox);
        guide.CurProgs.GuideNewbie = 1;

        await guide.GetStatusFromServer();

        equal(setup.counters.forcePosts, 0, "no guide post");
        equal(Object.keys(setup.quests.Quests).length, 0, "no quest created");
        ok(api.state().errors > 0, "the empty plan is reported");
    });

    test("a restart with the plan already applied is a no-op", async () => {
        const first = bootstrapSandbox();
        const firstGuide = guideInstance(first.sandbox);

        // First login on a fresh save applies the whole plan.
        await firstGuide.GetStatusFromServer();
        equal(first.setup.counters.saves, 1, "the first login saved once");

        // A game restart is a fresh JS environment over the same persisted save: every
        // plan quest is already Reward with no claim prompt, the guides hold their
        // targets and the lobby dialogues are already finished.
        const again = bootstrapSandbox();
        const againGuide = guideInstance(again.sandbox);
        for (const quest of Object.values(first.setup.quests.Quests)) {
            const restored = again.setup.quests.createQuest(quest.questId);
            restored.state = REWARD;
            restored.needFinishPrompt = false;
        }
        againGuide.CurProgs.GuideNewbie = 1;
        againGuide.CurProgs.GuideBreed = 4;
        againGuide.CurProgs.TipHpLow = 1;
        again.setup.dialogue.plotDialogue[DIALOGUE] = { finished: true };
        again.setup.dialogue.plotDialogue[90200] = { finished: true };
        again.setup.dialogue.plotDialogue[90301] = { finished: true };

        await againGuide.GetStatusFromServer();

        equal(again.setup.counters.forcePosts, 0, "no guide post on restart");
        equal(again.setup.counters.refreshes, 0, "no quest refresh on restart");
        equal(again.setup.counters.saves, 0, "no save on restart");
        equal(again.setup.counters.handIns, 0, "HandIn is never called");
        equal(again.api.state().lobbyApplied, true, "the lobby is still marked open");
        equal(again.api.state().errors, 0, "a no-op pass reports no error");
    });
});
