"use strict";

const { suite, test, equal, ok } = require("../lib/harness");
const { createSandbox } = require("../lib/sandbox");

// #85: one outgoing DeathLink per run on the real death edge, no echo after an applied
// link, and the receive gate only acts on an individual unfinished run. These tests
// exercise the wrapper and the settle path without a live game.

function run(overrides) {
    return Object.assign({
        actorId: 100101,
        dungeonId: 1001,
        currentPhase: 1,
        modeId: 2,
        curPhaseInfo: { phaseIndex: 1, finished: false },
        dungeon: { finished: false }
    }, overrides || {});
}

function load(options) {
    const opts = options || {};
    const self = { Attr: { IsHPZero: false } };
    const BattleBreed = function () {};
    BattleBreed.prototype.NotifyPlayerDie = function (dead, killer) {
        this.died = { dead, killer };
        return "vanilla-death";
    };

    const battle = Object.create(BattleBreed.prototype);
    battle.BattleClassName = "BattleBreed";
    battle.Battle = { PlayerSelf: self, BattleState: 2 };

    const BattleBreedRun = function () {};
    BattleBreedRun.SilentInstance = opts.run || run();
    BattleBreedRun.Quit = function (mode) {
        this.quitMode = mode;
        return "vanilla-quit";
    };

    const modules = {
        "GamePlay/Battle/BattleBreed": BattleBreed,
        "GamePlay/Battle/BattleJs": { Instance: battle },
        "GamePlay/BattleBreedRun/BattleBreedRun": BattleBreedRun,
        "Server/Model/BreedDungeon": {
            ModelBreedDungeon: {
                Instance: { baseInfo: { id: 1001, mode: 2 } }
            }
        },
        "Gen/Xlsx": {
            Xlsx: { BreedDungeonConf: { Get: () => ({ maxPhase: 6 }) } }
        }
    };

    const sandbox = createSandbox({ modules });
    sandbox.loadAll();
    const api = sandbox.api("deathlink");
    ok(api, "deathlink module");
    return { sandbox, api, battle, self, BattleBreedRun };
}

function links(sandbox) {
    return sandbox.outbox.filter((entry) => entry.type === "DeathLink");
}

suite("deathlink", () => {
    test("a real local death emits one outgoing link per run", () => {
        const { sandbox, api, battle, self } = load();
        equal(api.arm({ enabled: true, generation: 1 }).patched, true, "death wrapper installed");
        sandbox.clearOutbox();

        equal(battle.NotifyPlayerDie(self, { BaseID: 777 }), "vanilla-death", "return value preserved");

        const events = links(sandbox);
        equal(events.length, 1, "one outgoing link");
        const payload = JSON.parse(events[0].json);
        equal(payload.direction, "outgoing", "direction");
        equal(payload.outcome, "local-death", "outcome");
        equal(payload.actorId, 100101, "actor");
        equal(payload.phaseIndex, 1, "phase");
        equal(payload.killer, 777, "killer BaseID");
        equal(payload.generation, 1, "generation");

        battle.NotifyPlayerDie(self, "again");
        equal(links(sandbox).length, 1, "same run never emits twice");
    });

    test("another actor's death and a finished run are not sent", () => {
        const { sandbox, api, battle, self, BattleBreedRun } = load();
        api.arm({ enabled: true, generation: 1 });
        sandbox.clearOutbox();

        battle.NotifyPlayerDie({ Attr: { IsHPZero: false } }, "other");
        equal(links(sandbox).length, 0, "no link for another actor");

        BattleBreedRun.SilentInstance = run({ dungeon: { finished: true } });
        battle.NotifyPlayerDie(self, "finished");
        equal(links(sandbox).length, 0, "no link after the run finished");
    });

    test("a disarmed module never sends", () => {
        const { sandbox, api, battle, self } = load();
        api.arm({ enabled: false });
        sandbox.clearOutbox();

        battle.NotifyPlayerDie(self, "killer");

        equal(links(sandbox).length, 0, "no link while disarmed");
    });

    test("an incoming link applies once and suppresses the local echo", () => {
        const { sandbox, api, battle, self, BattleBreedRun } = load();
        api.arm({ enabled: true, generation: 1 });
        sandbox.clearOutbox();

        const result = api.apply({ source: "Alice", cause: "Alice died" });
        equal(result.ok, true, "apply ok");
        equal(result.applied, true, "applied");
        equal(result.kind, "non-fight", "rest-room path");
        equal(BattleBreedRun.quitMode, 2, "LoseQuit");
        equal(api.state().suppress, true, "suppression marker set");

        battle.NotifyPlayerDie(self, "echo");
        equal(links(sandbox).length, 0, "the received kill is never echoed");
        equal(api.state().suppressedDeaths, 1, "suppressed once");
    });

    test("the receive gate drops a finished run and a disarmed module", () => {
        const { api, BattleBreedRun } = load();
        api.arm({ enabled: true, generation: 1 });

        BattleBreedRun.SilentInstance = run({ dungeon: { finished: true } });
        const finished = api.apply({ source: "Alice", cause: "x" });
        equal(finished.applied, false, "finished run rejected");
        equal(finished.reason, "run-finished", "reason");

        api.arm({ enabled: false });
        const disabled = api.apply({ source: "Alice", cause: "x" });
        equal(disabled.applied, false, "disarmed rejected");
        equal(disabled.reason, "disabled", "reason");
    });
});
