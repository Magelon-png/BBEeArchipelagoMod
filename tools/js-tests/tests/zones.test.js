"use strict";

const { suite, test, equal, ok } = require("../lib/harness");
const { createSandbox } = require("../lib/sandbox");

// #81/#78: the finished-phase observer emits one Zone event per actor/phase, and the
// zone gate forces a loss instead of entering a locked phase. The wrappers are inert
// while disarmed and always keep the vanilla return value.

function makeRun(overrides) {
    return Object.assign({
        actorId: 100101,
        dungeonId: 1001,
        currentPhase: 1,
        modeId: 2,
        curPhaseInfo: { phaseIndex: 1, theme: 7, finished: true },
        dungeon: { finished: false }
    }, overrides || {});
}

function load(options) {
    const opts = options || {};
    const run = opts.run || makeRun();

    const BattleBreedRun = function () {};
    BattleBreedRun.prototype.RequestFinishStageData = async function () {
        this.finishedCalls = (this.finishedCalls || 0) + 1;
        return "vanilla-finish";
    };
    Object.setPrototypeOf(run, BattleBreedRun.prototype);
    BattleBreedRun.SilentInstance = run;
    BattleBreedRun.Quit = function (mode) {
        this.quitMode = mode;
        return "vanilla-quit";
    };
    BattleBreedRun.FinishPhase = async function () {
        return "vanilla-finish-phase";
    };

    const BattleBreedRunUtil = {
        RequestSelectBlessReward: async function () {
            return "vanilla-reward";
        },
        RequestEnterNextPhase: async function () {
            this.enterCalls = (this.enterCalls || 0) + 1;
            return "vanilla-enter";
        }
    };

    const BattleBreed = function () {};
    BattleBreed.prototype.breedStageInit = function () {
        return "vanilla-stage";
    };

    const battle = { BattleClassName: "BattleBreed", Battle: {} };

    const modules = {
        "GamePlay/BattleBreedRun/BattleBreedRun": BattleBreedRun,
        "GamePlay/BattleBreedRun/BattleBreedRunUtil": { BattleBreedRunUtil },
        "GamePlay/BattleBreedRun/BattleBreedRunBase": {
            BattleBreedRunQuitMode: { LoseQuit: 2 }
        },
        "GamePlay/Battle/BattleBreed": BattleBreed,
        "GamePlay/Battle/BattleJs": { Instance: battle },
        "Gen/Xlsx": {
            Xlsx: { BreedDungeonConf: { Get: () => ({ maxPhase: 4 }) } }
        }
    };

    const sandbox = createSandbox({ modules });
    sandbox.loadAll();
    const api = sandbox.api("zones");
    ok(api, "zones module");
    return { sandbox, api, run, BattleBreedRun, BattleBreedRunUtil };
}

function zoneEvents(sandbox, outcome) {
    return sandbox.outbox.filter((entry) => {
        if (entry.type !== "Zone") {
            return false;
        }
        return outcome ? JSON.parse(entry.json).outcome === outcome : true;
    });
}

suite("zones", () => {
    test("a finished phase emits one Zone completion", async () => {
        const { sandbox, api, run } = load();
        const armed = api.arm({ enabled: true, zones: [2, 3, 4] });
        equal(armed.patched, true, "completion wrappers installed");
        sandbox.clearOutbox();

        const result = await run.RequestFinishStageData();
        equal(result, "vanilla-finish", "return value preserved");

        const events = zoneEvents(sandbox, "completed");
        equal(events.length, 1, "one completion");
        const payload = JSON.parse(events[0].json);
        equal(payload.actorId, 100101, "actor");
        equal(payload.phaseIndex, 1, "phase");
        equal(payload.theme, 7, "theme");
        equal(payload.maxPhase, 4, "max phase");
        equal(payload.source, "finishStage", "source");

        await run.RequestFinishStageData();
        equal(zoneEvents(sandbox, "completed").length, 1, "per actor/phase dedupe");
    });

    test("a locked next zone emits the finished check then forces a loss", async () => {
        const { sandbox, api, run, BattleBreedRun, BattleBreedRunUtil } = load({
            run: makeRun({ currentPhase: 2, curPhaseInfo: { phaseIndex: 2, theme: 8, finished: true } })
        });
        api.arm({ enabled: true, zones: [2] });
        sandbox.clearOutbox();

        const result = await BattleBreedRunUtil.RequestEnterNextPhase();

        equal(result, true, "caller sees the quit signal");
        equal(BattleBreedRun.quitMode, 2, "LoseQuit");
        equal(zoneEvents(sandbox, "completed").length, 1, "finished phase check first");
        const forced = zoneEvents(sandbox, "forced-loss");
        equal(forced.length, 1, "forced loss event");
        const payload = JSON.parse(forced[0].json);
        equal(payload.zone, 3, "locked zone");
        equal(payload.from, 2, "finished zone");
        equal(BattleBreedRunUtil.enterCalls || 0, 0, "the locked phase is never entered");
    });

    test("an unlocked transition calls the vanilla next-phase path", async () => {
        const { api, run, BattleBreedRunUtil } = load({
            run: makeRun({ currentPhase: 2, curPhaseInfo: { phaseIndex: 2, theme: 8, finished: true } })
        });
        api.arm({ enabled: true, zones: [2, 3] });

        const result = await BattleBreedRunUtil.RequestEnterNextPhase();

        equal(result, "vanilla-enter", "vanilla result");
        equal(BattleBreedRunUtil.enterCalls, 1, "vanilla path ran");
    });

    test("a disarmed module never observes or gates", async () => {
        const { sandbox, api, run, BattleBreedRunUtil } = load({
            run: makeRun({ currentPhase: 2, curPhaseInfo: { phaseIndex: 2, theme: 8, finished: true } })
        });
        api.arm({ enabled: false, zones: [2] });
        sandbox.clearOutbox();

        await run.RequestFinishStageData();
        const result = await BattleBreedRunUtil.RequestEnterNextPhase();

        equal(zoneEvents(sandbox).length, 0, "no zone event");
        equal(result, "vanilla-enter", "vanilla result");
    });
});
