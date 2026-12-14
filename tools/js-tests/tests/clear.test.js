"use strict";

const { suite, test, equal, ok } = require("../lib/harness");
const { createSandbox } = require("../lib/sandbox");

// #83: one Clear event on a winning resolved Quit, never on a loss/menu quit, with the
// baked Entropy read from the server model and a per-run dedupe. The run-sequence field
// is the contract the C# goal path consumes.

function run(overrides) {
    return Object.assign({
        actorId: 100101,
        dungeonId: 1001,
        currentPhase: 4,
        modeId: 2,
        curPhaseInfo: { phaseIndex: 4, finished: true },
        dungeon: { finished: true, baseInfo: { seed: 0, heat: 51 } }
    }, overrides || {});
}

function load(options) {
    const opts = options || {};
    const BattleBreedRun = function () {};
    BattleBreedRun.SilentInstance = opts.run || run();
    BattleBreedRun.Quit = function (mode) {
        this.quitMode = mode;
        return "vanilla-quit";
    };

    const modules = {
        "GamePlay/BattleBreedRun/BattleBreedRun": BattleBreedRun,
        "GamePlay/Battle/BattleJs": { Instance: { BattleClassName: "BattleBreed" } },
        "Server/Model/BreedDungeon": {
            ModelBreedDungeon: {
                Instance: { baseInfo: { id: 1001, mode: 2, heat: 51 } }
            }
        },
        "Gen/Xlsx": {
            Xlsx: { BreedDungeonConf: { Get: () => ({ maxPhase: 4 }) } }
        }
    };

    const sandbox = createSandbox({ modules });
    sandbox.loadAll();
    const api = sandbox.api("clear");
    ok(api, "clear module");
    return { sandbox, api, BattleBreedRun };
}

function clearEvents(sandbox) {
    return sandbox.outbox.filter((entry) => entry.type === "Clear");
}

suite("clear", () => {
    test("a resolved WinQuit emits one Clear with the baked model Entropy", () => {
        const { sandbox, api, BattleBreedRun } = load();
        equal(api.arm({ enabled: true }).patched, true, "quit wrapper installed");
        sandbox.clearOutbox();

        equal(BattleBreedRun.Quit(1), "vanilla-quit", "return value preserved");

        const events = clearEvents(sandbox);
        equal(events.length, 1, "one clear event");
        const payload = JSON.parse(events[0].json);
        equal(payload.outcome, "clear", "outcome");
        equal(payload.actorId, 100101, "actor");
        equal(payload.heat, 51, "model heat");
        equal(payload.heatSource, "model", "heat source");
        equal(payload.quitMode, 1, "quit mode");
        equal(payload.runSeq > 0, true, "run sequence");
        equal(payload.source, "quit", "live quit is not a restore");
    });

    test("a lose or menu quit never emits and the vanilla call still runs", () => {
        const { sandbox, api, BattleBreedRun } = load();
        api.arm({ enabled: true });
        sandbox.clearOutbox();

        equal(BattleBreedRun.Quit(2), "vanilla-quit", "lose quit returned");
        equal(BattleBreedRun.Quit(0), "vanilla-quit", "menu quit returned");

        equal(clearEvents(sandbox).length, 0, "no clear event");
        equal(BattleBreedRun.quitMode, 0, "vanilla method still ran");
    });

    test("the same run is never counted twice", () => {
        const { sandbox, api, BattleBreedRun } = load();
        api.arm({ enabled: true });
        sandbox.clearOutbox();

        BattleBreedRun.Quit(1);
        BattleBreedRun.Quit(1);

        equal(clearEvents(sandbox).length, 1, "per-run dedupe");
        equal(api.state().completed.length, 1, "one completion");
    });

    test("a new run emits its own clear", () => {
        const { sandbox, api, BattleBreedRun } = load();
        api.arm({ enabled: true });
        sandbox.clearOutbox();

        BattleBreedRun.Quit(1);
        BattleBreedRun.SilentInstance = run({ actorId: 100201 });
        BattleBreedRun.Quit(1);

        equal(clearEvents(sandbox).length, 2, "two runs");
        const actors = clearEvents(sandbox).map((entry) => JSON.parse(entry.json).actorId);
        equal(JSON.stringify(actors), JSON.stringify([100101, 100201]), "both actors");
    });

    test("a disarmed module never observes a quit", () => {
        const { sandbox, api, BattleBreedRun } = load();
        api.arm({ enabled: false });
        sandbox.clearOutbox();

        BattleBreedRun.Quit(1);

        equal(clearEvents(sandbox).length, 0, "no clear while disarmed");
        equal(api.state().armed, false, "state disarmed");
    });
});
