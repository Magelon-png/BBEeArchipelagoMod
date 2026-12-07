"use strict";

const { suite, test, equal, ok, assert } = require("../lib/harness");
const { createSandbox } = require("../lib/sandbox");

// Discovery 42: the client `BattleBreedRun.enterData.dungeon` is a fresh STBreedDungeon.
// `SetStartData` copies the request/response phase fields but never `heat`, `seed` or
// `finished`; only a restored run assigns the loaded server dungeon. These tests pin the
// fallbacks that every module must keep.

const ACTOR = 103401;
const DUNGEON = 1002;

function makeRun(options) {
    const opts = options || {};
    return {
        actorId: ACTOR,
        dungeonId: DUNGEON,
        modeId: 2,
        currentPhase: typeof opts.currentPhase === "number" ? opts.currentPhase : 1,
        curPhaseInfo: {
            finished: !!opts.phaseFinished,
            phaseIndex: typeof opts.currentPhase === "number" ? opts.currentPhase : 1
        },
        dungeon: {
            baseInfo: { heat: typeof opts.clientHeat === "number" ? opts.clientHeat : 0 },
            finished: !!opts.dungeonFinished,
            actorInfo: { fesActor: { id: ACTOR } }
        }
    };
}

function makeModel(options) {
    const opts = options || {};
    return {
        initialized: opts.initialized === false ? false : true,
        baseInfo: {
            id: typeof opts.id === "number" ? opts.id : DUNGEON,
            mode: typeof opts.mode === "number" ? opts.mode : 2,
            heat: typeof opts.heat === "number" ? opts.heat : 0
        },
        finished: !!opts.finished
    };
}

function battleMocks(run, options) {
    const opts = options || {};
    const modules = {
        "GamePlay/BattleBreedRun/BattleBreedRun": {
            default: { SilentInstance: run, Quit() { } }
        },
        "GamePlay/Battle/BattleJs": {
            default: {
                Instance: {
                    BattleClassName: opts.battleClass || "BattleBreed",
                    Battle: {
                        PlayerSelf: { Attr: { IsHPZero: false } },
                        BattleState: typeof opts.battleState === "number" ? opts.battleState : 1
                    },
                    BreedUI: { CsObj: {} },
                    UIMain: {},
                    MannulBattleLose() {
                        return { then() { } };
                    }
                }
            }
        },
        "GamePlay/BattleBreedRun/BattleBreedRunBase": {
            BattleBreedRunQuitMode: { LoseQuit: 2, WinQuit: 1, Phase6FinalQuit: 3 }
        },
        "Gen/Xlsx": {
            Xlsx: { BreedDungeonConf: { Get: () => ({ maxPhase: 5 }) } }
        }
    };
    if (opts.model) {
        modules["Server/Model/BreedDungeon"] = {
            ModelBreedDungeon: { Instance: opts.model }
        };
    }
    return modules;
}

function events(sandbox, type) {
    return sandbox.ap.outbox
        .filter((event) => event.type === type)
        .map((event) => JSON.parse(event.json));
}

suite("data sources / clear", () => {
    function clearSandbox(run, options) {
        const opts = options || {};
        const sandbox = createSandbox({ modules: battleMocks(run, opts) });
        sandbox.evaluate("bbee_clear.js");
        const api = sandbox.api("clear");
        api.arm({ enabled: true });
        return { sandbox, api };
    }

    test("a live run reads the baked Entropy from the server model", () => {
        const run = makeRun();
        const { api } = clearSandbox(run, { model: makeModel({ heat: 11 }) });
        const state = api.state();
        equal(state.heat, 11, "heat");
        equal(state.heatSource, "model", "heatSource");
    });

    test("a restored run falls back to the loaded dungeon copy", () => {
        const run = makeRun({ clientHeat: 61 });
        const { api } = clearSandbox(run);
        const state = api.state();
        equal(state.heat, 61, "heat");
        equal(state.heatSource, "run", "heatSource");
    });

    test("a stale server model from another dungeon is never read", () => {
        const run = makeRun();
        const { api } = clearSandbox(run, { model: makeModel({ id: 1003, heat: 100 }) });
        const state = api.state();
        equal(state.heat, 0, "heat");
        equal(state.heatSource, "run", "heatSource");
    });

    test("the first model read is cached when the model is cleared later", () => {
        const run = makeRun();
        const model = makeModel({ heat: 11 });
        const { api } = clearSandbox(run, { model });
        equal(api.state().heat, 11, "first read");
        model.baseInfo = { id: 0, mode: 0, heat: 0 };
        const state = api.state();
        equal(state.heat, 11, "cached heat");
        equal(state.heatSource, "model", "cached source");
    });

    test("a live final phase is resolved even when dungeon.finished is false", () => {
        const run = makeRun({ currentPhase: 5, phaseFinished: true, dungeonFinished: false });
        const { sandbox, api } = clearSandbox(run, { model: makeModel({ heat: 11 }) });
        const state = api.state();
        equal(state.phaseFinished, true, "phaseFinished");
        equal(state.dungeonFinished, false, "dungeonFinished");
        const clear = events(sandbox, "Clear")[0];
        ok(clear, "Clear event");
        equal(clear.phaseFinished, true, "event phaseFinished");
        equal(clear.heat, 11, "event heat");
        equal(clear.actorId, ACTOR, "event actor");
    });

    test("an unfinished run emits no clear event", () => {
        const run = makeRun({ currentPhase: 2, phaseFinished: false });
        const { sandbox, api } = clearSandbox(run, { model: makeModel({ heat: 11 }) });
        api.state();
        equal(events(sandbox, "Clear").length, 0, "clear events");
    });
});

suite("data sources / deathlink", () => {
    function deathlinkSandbox(run, options) {
        const sandbox = createSandbox({ modules: battleMocks(run, options) });
        sandbox.evaluate("bbee_deathlink.js");
        const api = sandbox.api("deathlink");
        api.arm({ enabled: true, generation: 1 });
        return { sandbox, api };
    }

    test("an incoming link is refused on a live finished final phase", () => {
        const run = makeRun({ currentPhase: 5, phaseFinished: true, dungeonFinished: false });
        const { api } = deathlinkSandbox(run);
        const result = api.apply({ source: "test" });
        equal(result.applied, false, "applied");
        equal(result.reason, "run-finished", "reason");
    });

    test("an incoming link is applied during a live fight", () => {
        const run = makeRun({ currentPhase: 2, phaseFinished: false });
        const { api } = deathlinkSandbox(run);
        const result = api.apply({ source: "test" });
        equal(result.applied, true, "applied");
        equal(result.kind, "fight", "kind");
    });
});

suite("data sources / filler", () => {
    function fillerSandbox(run, options) {
        const opts = options || {};
        const modules = battleMocks(run, opts);
        modules["Server/Model/BreedDungeon"] = {
            ModelBreedDungeon: {
                Instance: opts.model || {
                    initialized: true,
                    baseInfo: { id: DUNGEON, mode: 2 },
                    finished: false
                }
            }
        };
        const sandbox = createSandbox({ modules });
        sandbox.evaluate("bbee_filler.js");
        const api = sandbox.api("filler");
        api.arm({ enabled: true });
        return { sandbox, api };
    }

    test("runTick reports a live finished final phase", () => {
        const run = makeRun({ currentPhase: 5, phaseFinished: true });
        const { api } = fillerSandbox(run);
        const tick = api.apply();
        equal(tick.inRun, true, "inRun");
        equal(tick.finished, true, "finished");
    });

    test("runTick reports an in-progress run as unfinished", () => {
        const run = makeRun({ currentPhase: 2, phaseFinished: false });
        const { api } = fillerSandbox(run);
        equal(api.apply().finished, false, "finished");
    });

    test("the server model finished flag also counts", () => {
        const run = makeRun({ currentPhase: 4, phaseFinished: false });
        const { api } = fillerSandbox(run, {
            model: { initialized: true, baseInfo: { id: DUNGEON, mode: 2 }, finished: true }
        });
        equal(api.apply().finished, true, "finished");
    });
});
