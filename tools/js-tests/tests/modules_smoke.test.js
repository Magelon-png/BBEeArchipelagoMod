"use strict";

const { suite, test, equal, ok } = require("../lib/harness");
const { createSandbox } = require("../lib/sandbox");

// Baseline coverage for the feature modules that had no committed Node suite. Each
// module must survive an environment without any game modules, keep every wrapper inert
// while disarmed, and report a truthful `patched=false` when it cannot install. The
// seam-specific suites (tactics/clear/deathlink/characters) cover the wrapper behaviour.

const MODULES = [
    "characters",
    "difficulty",
    "zones",
    "bosses",
    "tactics",
    "clear",
    "deathlink"
];

function load(name) {
    const sandbox = createSandbox({ modules: {} });
    sandbox.loadAll();
    const api = sandbox.api(name);
    ok(api, name + " module registered");
    return { sandbox, api };
}

suite("feature module smoke", () => {
    for (const name of MODULES) {
        test(name + " arms, disarms and reports state without the game modules", () => {
            const { sandbox, api } = load(name);
            sandbox.clearOutbox();

            const off = api.arm({ enabled: false });
            equal(off.ok, true, "disarm ok");
            equal(off.armed, false, "disarmed");
            equal(api.state().armed, false, "state disarmed");
            equal(sandbox.outbox.length, 0, "a disarmed arm emits nothing");

            const on = api.arm({ enabled: true });
            equal(on.ok, true, "arm ok");
            equal(on.armed, true, "armed");
            equal(on.patched, false, "no wrapper without its game modules");
            equal(api.state().armed, true, "state armed");
            equal(api.state().errors || 0, 0, "no install error");
            equal(sandbox.outbox.length, 0, "arming emits nothing");
        });
    }

    test("adoption read/state tolerate a missing game save", () => {
        const { sandbox, api } = load("adoption");
        sandbox.clearOutbox();

        const read = api.read();
        equal(read.ok, false, "no snapshot without the game models");
        const state = api.state();
        equal(state.ok, false, "state follows the read");
        equal(sandbox.outbox.length, 0, "no event");
    });
});
