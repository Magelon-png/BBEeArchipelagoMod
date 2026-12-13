"use strict";

const { suite, test, equal, ok } = require("../lib/harness");
const { createSandbox } = require("../lib/sandbox");

// #186: the zone 1–4 boss route is computed once at session start, committed to the
// ledger and used by `randomStageIdx`. The phase-5/6 shared bosses are excluded.

const RUN_ID = "1700000000";
const DUNGEON = 1001;

function stage(idx, bossId) {
    return { Idx: idx, BossId: bossId, RelatedSceneName: "" };
}

function roomConfig(stageIndex, stageList, mustStageList) {
    return {
        roomType: 6,
        stageIndex: stageIndex,
        stageList: stageList,
        mustStageList: mustStageList || []
    };
}

function preparedFinalBossPhase(stageIndex) {
    return {
        phaseIndex: 1,
        theme: 0,
        currentStageIndex: 0,
        roomRandomed: {
            [String(stageIndex)]: { rooms: [{ roomType: 21 }] }
        }
    };
}

function preparedPhase(stageIndex, stageList) {
    return {
        phaseIndex: 1,
        theme: 0,
        currentStageIndex: 0,
        roomRandomed: {
            [String(stageIndex)]: { rooms: [{ roomType: 6 }, { roomType: 1 }] }
        }
    };
}

function makeModules(options) {
    const opts = options || {};
    const stages = opts.stages || {};
    const rooms = opts.rooms || {};
    const names = opts.names || {};
    const phases = opts.phases || [];
    const phaseThemes = opts.phaseThemes || {};

    const Model = function Model() {
        this.Id = DUNGEON;
        this.conf = { tag: "single", maxPhase: 4 };
        this.baseInfo = {
            id: DUNGEON,
            seed: 12345,
            beginTimestamp: RUN_ID,
            actorId: 100101,
            mode: 1
        };
        this.rewardInfo = { dungeonBossKilled: [] };
        this.currentPhaseInfo = { phaseIndex: 1, theme: 0 };
        this.currentPhase = 1;
        this.calls = 0;
    };
    Model.Instance = null;
    Model.prototype.dungeonFunctions = function () {
        return [];
    };
    Model.prototype.BreedDungeonEnter = function () {
        return Promise.resolve("entered");
    };
    Model.prototype.randomStageIdx = function (config) {
        this.calls += 1;
        return "vanilla:" + String(config.stageIndex);
    };

    const Prepare = function Prepare() { };
    Prepare.Instance = { Data: { preparePhases: phases } };

    return {
        "Server/Model/BreedDungeon": { ModelBreedDungeon: Model },
        "Server/Model/BreedDungeonPreparePhases": { ModelBreedDungeonPreparePhases: Prepare },
        "Gen/pbdef": { EBreedDungeonFunction: { PhemeReplace: 43 } },
        "Core/Util": { U: { GetLocale: (key) => names[key] || key } },
        "Gen/Xlsx": {
            Xlsx: {
                BreedDungeonConf: {
                    Get: (id) => (id === DUNGEON ? { tag: "single", maxPhase: 4 } : null)
                },
                BreedDungeonPhaseConf: {
                    Get: (id, phase) => ({ themes: [phaseThemes[phase] || 100 + phase] })
                },
                BreedDungeonRoomConf: {
                    Get: (roomType, theme, stageIndex) =>
                        rooms[String(stageIndex) + ":" + String(theme)]
                        || rooms[stageIndex]
                        || null
                },
                SceneStageBase: {
                    Get: (key) => stages[key] || null
                }
            }
        }
    };
}

function routeSetup(options) {
    const opts = options || {};
    const sandbox = createSandbox({ modules: makeModules(opts) });
    sandbox.evaluate("bbee_bosses.js");
    const api = sandbox.api("bosses");
    const Model = sandbox.context.require("Server/Model/BreedDungeon").ModelBreedDungeon;
    const model = new Model();
    Model.Instance = model;
    return { sandbox, api, Model, model };
}

function baseInputs() {
    const stages = {
        "Stage01/boss_a": stage("Stage01/boss_a", 350601),
        "Stage01/boss_b": stage("Stage01/boss_b", 355202),
        "Stage03/boss_a": stage("Stage03/boss_a", 353101),
        "Stage03/boss_b": stage("Stage03/boss_b", 353001)
    };
    return {
        stages,
        names: {
            Monster_350601: "Watcher",
            Monster_355202: "Sweeper",
            Monster_353101: "Sand Serpent",
            Monster_353001: "Tree of Origin"
        },
        rooms: {
            5: roomConfig(5, ["Stage01/boss_a", "Stage01/boss_b"])
        },
        phases: [preparedPhase(5), preparedPhase(5)]
    };
}

function armed(api, extra) {
    return api.arm(Object.assign({
        enabled: true,
        shared: [],
        zoneBosses: [],
        combined: []
    }, extra || {}));
}

suite("boss route", () => {
    test("a session start computes and commits the zone route", async () => {
        const inputs = baseInputs();
        inputs.rooms[5] = roomConfig(5, ["Stage01/boss_a", "Stage01/boss_b"]);
        const { sandbox, api, model } = routeSetup(inputs);

        armed(api);
        await model.BreedDungeonEnter();

        const state = api.state();
        ok(state.routePatched, "route wrappers installed");
        equal(state.routeEntries.length, 2, "one entry per prepared zone");
        equal(state.routeSource, "computed", "computed source");
        ok(state.routeEntries.every((entry) => entry.phase <= 4), "zones 1-4 only");
        equal(sandbox.outbox.filter((event) => event.type === "BossRoute").length, 1,
            "route committed through the fallback event");
    });

    test("a run that starts before the first arm is pinned when the arm arrives", async () => {
        const inputs = baseInputs();
        const { api, model } = routeSetup(inputs);

        // The game can start the session before the 1 Hz watcher arms the module.
        await model.BreedDungeonEnter();
        equal(api.state().routeEntries.length, 0, "no route while disarmed");

        armed(api);
        const state = api.state();
        equal(state.routeSource, "computed", "computed on the first arm");
        equal(state.routeEntries.length, 2, "route computed from the pending start");
    });

    test("randomStageIdx returns the pinned stage instead of a vanilla roll", async () => {
        const inputs = baseInputs();
        inputs.rooms[5] = roomConfig(5, ["Stage01/boss_a", "Stage01/boss_b"]);
        const { api, model } = routeSetup(inputs);

        armed(api);
        await model.BreedDungeonEnter();
        const pinned = api.state().routeEntries[0];

        model.currentPhaseInfo = { phaseIndex: 1, theme: 101 };
        const result = model.randomStageIdx(roomConfig(5, ["Stage01/boss_a", "Stage01/boss_b"]));

        equal(result, pinned.stageIdx, "pinned stage");
        equal(model.calls, 0, "vanilla was not called");
        equal(api.state().routePins, 1, "pin counter");
    });

    test("a disarmed session keeps the vanilla roll", async () => {
        const inputs = baseInputs();
        const { api, model } = routeSetup(inputs);

        armed(api, { enabled: false });
        const result = model.randomStageIdx(roomConfig(5, ["Stage01/boss_a", "Stage01/boss_b"]));

        equal(result, "vanilla:5", "vanilla fallback");
        equal(model.calls, 1, "vanilla called once");
    });

    function persistedSweeper() {
        return {
            runId: "run-restored-1",
            actorId: 100101,
            dungeonId: DUNGEON,
            modeId: 1,
            seed: 12345,
            entries: [
                {
                    phase: 1,
                    stageIndex: 5,
                    roomType: 6,
                    theme: 101,
                    stageIdx: "Stage01/boss_b",
                    bossId: 355202,
                    name: "Sweeper"
                }
            ]
        };
    }

    test("the persisted route wins on a restore without a new session start", () => {
        const inputs = baseInputs();
        inputs.rooms[5] = roomConfig(5, ["Stage01/boss_a", "Stage01/boss_b"]);
        const { api, model } = routeSetup(inputs);

        // Restore path: BreedDungeonEnter is never called; the ledger route is adopted.
        armed(api, { route: persistedSweeper() });
        model.currentPhaseInfo = { phaseIndex: 1, theme: 101 };

        equal(api.state().routeSource, "persisted", "persisted source");
        equal(api.state().routeEntries[0].stageIdx, "Stage01/boss_b", "persisted entry");
        equal(
            model.randomStageIdx(roomConfig(5, ["Stage01/boss_a", "Stage01/boss_b"])),
            "Stage01/boss_b",
            "persisted pin");
    });

    test("a full restart adopts the ledger route from a fresh JS environment", () => {
        const inputs = baseInputs();
        const { api, model } = routeSetup(inputs);

        // Fresh process: no computed route exists in memory, only the armed ledger route.
        armed(api, { route: persistedSweeper() });
        model.currentPhaseInfo = { phaseIndex: 1, theme: 101 };

        equal(api.state().routeSource, "persisted", "adopted after restart");
        equal(
            model.randomStageIdx(roomConfig(5, ["Stage01/boss_a", "Stage01/boss_b"])),
            "Stage01/boss_b",
            "restart pin");
    });

    test("a save switch clears the in-memory route", async () => {
        const inputs = baseInputs();
        inputs.rooms[5] = roomConfig(5, ["Stage01/boss_a", "Stage01/boss_b"]);
        const { api, model } = routeSetup(inputs);

        armed(api, { scope: "save-1" });
        await model.BreedDungeonEnter();
        const first = api.state().routeRunId;

        // Return to title and load a different save: the arm scope changes and the old
        // in-memory route must not pin the new run.
        armed(api, { scope: "save-2", route: persistedSweeper() });
        model.currentPhaseInfo = { phaseIndex: 1, theme: 101 };

        equal(api.state().routeSource, "persisted", "new save route adopted");
        equal(
            model.randomStageIdx(roomConfig(5, ["Stage01/boss_a", "Stage01/boss_b"])),
            "Stage01/boss_b",
            "new save route pinned");
        ok(first !== "run-restored-1", "old route was replaced");
    });

    test("a new session replaces the persisted route before the boss room", async () => {
        const inputs = baseInputs();
        inputs.rooms[5] = roomConfig(5, ["Stage01/boss_a", "Stage01/boss_b"]);
        const { api, model } = routeSetup(inputs);

        armed(api, { route: persistedSweeper() });
        await model.BreedDungeonEnter();
        model.currentPhaseInfo = { phaseIndex: 1, theme: 101 };

        const state = api.state();
        equal(state.routeSource, "computed", "new route computed");
        ok(state.routeRunId !== "run-restored-1", "new mod-owned run key");
        ok(state.routeEntries.length === 2, "full new route");
    });

    test("phase 5 and 6 boss rooms are never pinned", async () => {
        const inputs = baseInputs();
        inputs.phases = [
            preparedPhase(5),
            preparedPhase(5),
            preparedPhase(5),
            preparedPhase(5),
            preparedPhase(5),
            preparedPhase(5)
        ];
        const { api, model } = routeSetup(inputs);

        armed(api);
        await model.BreedDungeonEnter();

        const state = api.state();
        equal(state.routeEntries.length, 4, "four zone entries");
        ok(state.routeEntries.every((entry) => entry.phase <= 4), "no phase 5/6");
    });

    test("the same seed and prepared phases produce the same route", async () => {
        const first = baseInputs();
        const second = baseInputs();
        const one = routeSetup(first);
        const two = routeSetup(second);

        armed(one.api);
        armed(two.api);
        await one.model.BreedDungeonEnter();
        await two.model.BreedDungeonEnter();

        equal(
            JSON.stringify(one.api.state().routeEntries.map((entry) => entry.stageIdx)),
            JSON.stringify(two.api.state().routeEntries.map((entry) => entry.stageIdx)),
            "deterministic route");
    });

    test("a theme branch gets its own precomputed entry", async () => {
        const inputs = baseInputs();
        inputs.rooms = {
            "5:101": roomConfig(5, ["Stage01/boss_a", "Stage01/boss_b"]),
            "5:202": roomConfig(5, ["Stage01/boss_c"])
        };
        inputs.stages["Stage01/boss_c"] = stage("Stage01/boss_c", 358101);
        inputs.names.Monster_358101 = "The Lost Gearhulk";
        inputs.phaseThemes = { 1: 101, 2: 202 };
        inputs.phases = [preparedPhase(5), preparedPhase(5)];

        const { api, model } = routeSetup(inputs);
        armed(api);
        await model.BreedDungeonEnter();

        const entries = api.state().routeEntries;
        equal(entries.length, 2, "one entry per phase");
        equal(entries.find((entry) => entry.phase === 1).theme, 101, "phase 1 theme");
        equal(entries.find((entry) => entry.phase === 2).theme, 202, "phase 2 theme");
        equal(entries.find((entry) => entry.phase === 2).bossId, 358101, "theme-specific boss");
    });

    test("a Co-op or Team session keeps the vanilla roll", async () => {
        const inputs = baseInputs();
        inputs.rooms[5] = roomConfig(5, ["Stage01/boss_a", "Stage01/boss_b"]);
        const { api, model, Model } = routeSetup(inputs);

        // The individual session has a ledger route (the post-restart state).
        armed(api, { route: persistedSweeper() });
        model.currentPhaseInfo = { phaseIndex: 1, theme: 101 };

        // The Co-op/Team second model inherits the wrapped `randomStageIdx` but its
        // dungeon is not an individual session; it must keep the vanilla roll.
        const coop = new Model();
        coop.conf = { tag: "team", maxPhase: 6 };
        coop.currentPhaseInfo = { phaseIndex: 1, theme: 101 };

        equal(
            coop.randomStageIdx(roomConfig(5, ["Stage01/boss_a", "Stage01/boss_b"])),
            "vanilla:5",
            "co-op rolls vanilla");
        equal(api.state().routePins, 0, "no pin outside an individual session");

        // The individual model on the same live route still pins.
        equal(
            model.randomStageIdx(roomConfig(5, ["Stage01/boss_a", "Stage01/boss_b"])),
            "Stage01/boss_b",
            "the individual session keeps its route");
    });

    test("the first Boss room mirrors vanilla's mustStageList pool", async () => {
        const inputs = baseInputs();
        // Vanilla rolls the first Boss room of a phase from mustStageList and only
        // uses stageList when that list is empty (breeddungeon.js randomStageIdx).
        inputs.rooms[5] = roomConfig(5, ["Stage01/boss_a", "Stage01/boss_b"], ["Stage01/boss_b"]);
        const { api, model } = routeSetup(inputs);

        armed(api);
        await model.BreedDungeonEnter();

        const entries = api.state().routeEntries;
        equal(entries.length, 2, "both zones pinned");
        ok(
            entries.every((entry) => entry.stageIdx === "Stage01/boss_b"),
            "the must pool wins for a Boss room");

        model.currentPhaseInfo = { phaseIndex: 1, theme: 101 };
        equal(
            model.randomStageIdx(roomConfig(5, ["Stage01/boss_a", "Stage01/boss_b"], ["Stage01/boss_b"])),
            "Stage01/boss_b",
            "the pinned stage comes from the must pool");
    });

    test("a FinalBoss room keeps vanilla's stageList pool order", async () => {
        const inputs = baseInputs();
        inputs.phases = [preparedFinalBossPhase(5)];
        inputs.rooms[5] = {
            roomType: 21,
            stageIndex: 5,
            stageList: ["Stage01/boss_a"],
            mustStageList: ["Stage01/boss_b"]
        };
        const { api, model } = routeSetup(inputs);

        armed(api);
        await model.BreedDungeonEnter();

        const entries = api.state().routeEntries;
        equal(entries.length, 1, "one entry");
        equal(entries[0].roomType, 21, "FinalBoss room");
        equal(entries[0].stageIdx, "Stage01/boss_a", "stageList pool wins for a FinalBoss room");
    });
});
