"use strict";

const { suite, test, equal, ok, assert } = require("../lib/harness");
const { createSandbox, moduleFiles } = require("../lib/sandbox");

// The registry names are the C#-visible module ids (ApJsBridge calls "clear.arm",
// "difficulty.ensure", ...). A rename here silently orphans a feature in C#.
const EXPECTED_MODULES = [
    "adoption",
    "bootstrap",
    "bosses",
    "characters",
    "clear",
    "colours",
    "deathlink",
    "difficulty",
    "filler",
    "mind",
    "potential",
    "reborn",
    "tactic_rarity",
    "tactics",
    "traps",
    "zones"
];

// Modules whose state is valid without a loaded save. `adoption` intentionally reports
// ok=false until the save snapshot is available.
const STATE_OK = {
    adoption: false
};

suite("registry", () => {
    test("the shipped feature files match the expected module list", () => {
        const files = moduleFiles().map((file) => file.replace(/^bbee_/, "").replace(/\.js$/, ""));
        equal(JSON.stringify(files.sort()), JSON.stringify(EXPECTED_MODULES.slice().sort()),
            "bbee_*.js files");
    });

    test("the runtime installs the registry with every game module missing", () => {
        const sandbox = createSandbox();
        ok(sandbox.ap, "bbee.ap");
        equal(sandbox.ap.moduleOrder.length, 0, "moduleOrder before any feature file");
    });

    test("every feature module registers without an error", () => {
        const sandbox = createSandbox();
        sandbox.loadAll();
        equal(sandbox.ap.moduleOrder.length, EXPECTED_MODULES.length, "module count");
        for (const name of EXPECTED_MODULES) {
            const module = sandbox.modules[name];
            ok(module, "module " + name + " registered");
            equal(module.installed, true, "module " + name + " installed");
            equal(module.error, null, "module " + name + " error");
        }
        equal(sandbox.errors.length, 0, "runtime error list");
    });

    test("arm(false) and state() are safe for every module with no game modules", () => {
        const sandbox = createSandbox();
        sandbox.loadAll();
        for (const name of EXPECTED_MODULES) {
            const api = sandbox.api(name);
            ok(api, name + " api");
            if (typeof api.arm === "function") {
                const armed = api.arm({ enabled: false });
                ok(armed && typeof armed === "object", name + " arm result");
                equal(armed.ok, true, name + " arm ok");
            }
            ok(typeof api.state === "function", name + " has state()");
            const state = api.state();
            ok(state && typeof state === "object", name + " state result");
            equal(state.ok, STATE_OK[name] === false ? false : true, name + " state ok");
            equal(state.errors || 0, 0, name + " state errors");
        }
    });

    test("re-evaluating a feature file does not duplicate the module", () => {
        const sandbox = createSandbox();
        const file = "bbee_clear.js";
        sandbox.evaluate(file);
        sandbox.evaluate(file);
        equal(sandbox.ap.moduleOrder.filter((name) => name === "clear").length, 1,
            "clear module count");
        equal(sandbox.modules.clear.error, null, "clear module error");
    });

    test("state() reports the module version", () => {
        const sandbox = createSandbox();
        sandbox.loadAll();
        for (const name of EXPECTED_MODULES) {
            const state = sandbox.api(name).state();
            if (typeof state.version === "undefined") {
                continue;
            }
            assert(/^\d+$/.test(String(state.version)),
                name + " version is not an integer string: " + String(state.version));
        }
    });
});
