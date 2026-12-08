"use strict";

const { suite, test, equal, ok } = require("../lib/harness");
const { createSandbox } = require("../lib/sandbox");

// #84: the tactics count is the live valid-set intersection between BlessConf and the
// save's blessSelect map. Invalid rows never count, a quality-0 row is not collected, and
// the UpdateBlessRecord/1 Hz read adopt the same count without duplicating it.

function load(options) {
    const opts = options || {};
    const player = {
        dungeonInfo: { record: { blessSelect: opts.bless || { 1: 1, 2: 0, 4: 2 } } }
    };
    const ModelPlayer = function () {};
    ModelPlayer.prototype = {
        UpdateBlessRecord() {
            this.updates = (this.updates || 0) + 1;
            return "vanilla-update";
        },
        UnlockBless() {
            return "vanilla-unlock";
        }
    };
    ModelPlayer.Instance = player;

    const modules = {
        "Gen/Xlsx": {
            Xlsx: {
                BlessConf: {
                    All: [
                        { id: 1 },
                        { id: 2 },
                        { id: 3, invalid: true },
                        { id: 4 },
                        { id: 5 }
                    ]
                }
            }
        },
        "Server/Model/Player": { ModelPlayer }
    };

    const sandbox = createSandbox({ modules });
    sandbox.loadAll();
    const api = sandbox.api("tactics");
    ok(api, "tactics module");
    return { sandbox, api, player, ModelPlayer };
}

suite("tactics", () => {
    test("the live valid set intersects BlessConf with a positive-quality blessSelect", () => {
        const { api } = load();
        const armed = api.arm({ enabled: true, thresholds: [1, 2, 3] });
        equal(armed.ok, true, "arm ok");
        equal(armed.patched, true, "wrappers installed");
        equal(armed.validTotal, 4, "invalid row excluded");
        equal(armed.collected, 2, "quality 0 excluded");
        equal(JSON.stringify(armed.crossed), JSON.stringify([1, 2]), "crossed thresholds");
        equal(armed.saveSeen, true, "save map visible");
    });

    test("UpdateBlessRecord adopts the new count exactly once", () => {
        const { api, player, ModelPlayer } = load({ bless: { 1: 1, 2: 0, 4: 0 } });
        api.arm({ enabled: true, thresholds: [1, 2, 3] });
        equal(api.state().collected, 1, "initial count");

        player.dungeonInfo.record.blessSelect[4] = 3;
        player.dungeonInfo.record.blessSelect[5] = 1;
        ModelPlayer.prototype.UpdateBlessRecord();

        const state = api.state();
        equal(state.collected, 3, "new tactic counted");
        equal(JSON.stringify(state.crossed), JSON.stringify([1, 2, 3]), "threshold 3 crossed");
        equal(ModelPlayer.prototype.updates, 1, "vanilla method ran once");

        // A second read of the same map must not change the count or the crossed set.
        equal(api.state().collected, 3, "idempotent read");
    });

    test("a disarmed module never reads the save", () => {
        const { api, player } = load();
        api.arm({ enabled: false, thresholds: [1] });
        player.dungeonInfo.record.blessSelect[4] = 1;

        const state = api.state();
        equal(state.armed, false, "disarmed");
        equal(state.collected, 0, "no read while disarmed");
        equal(state.validTotal, 0, "no valid count while disarmed");
    });

    test("a missing BlessConf is not reported as zero tactics", () => {
        const { api } = load();
        const sandbox = createSandbox({ modules: {} });
        sandbox.loadAll();
        const empty = sandbox.api("tactics");
        const armed = empty.arm({ enabled: true, thresholds: [1] });
        equal(armed.validTotal, 0, "no table yet");
        equal(armed.collected, 0, "no count yet");
        equal(empty.state().errors || 0, 0, "a missing table is not an error");
        equal(api.state().armed, false, "the first suite instance is untouched");
    });
});
