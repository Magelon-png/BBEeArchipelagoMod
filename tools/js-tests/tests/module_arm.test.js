"use strict";

const { suite, test, equal } = require("../lib/harness");
const { createSandbox } = require("../lib/sandbox");

// Arm-payload normalisation for the modules whose 1 Hz state feeds the C# watchers.
// These are pure input-bound checks: a malformed zone/boss list or a regulator count
// must never widen the feature.

function load(name) {
    const sandbox = createSandbox({ modules: {} });
    sandbox.loadAll();
    return sandbox.api(name);
}

suite("module arm payloads", () => {
    test("zones keeps only the ordered 2..6 gate set", () => {
        const api = load("zones");
        const armed = api.arm({ enabled: true, zones: [6, 2, 3, 3, 1, 7, 0] });
        equal(armed.armed, true, "armed");
        equal(JSON.stringify(armed.zones), JSON.stringify([2, 3, 6]), "normalised zones");
        // A disarmed arm with no zone list publishes an empty gate set.
        equal(JSON.stringify(api.arm({ enabled: false }).zones), JSON.stringify([]), "disarm clears");
    });

    test("bosses keeps the positive shared/zone/combined entries", () => {
        const api = load("bosses");
        const armed = api.arm({
            enabled: true,
            shared: [503301, 0, -1],
            zoneBosses: [
                { bossId: 350601, zone: 1 },
                { bossId: 0, zone: 2 },
                { bossId: 355202, zone: 99 }
            ],
            combined: [
                { bossId: 358101, zone: 3 },
                { bossId: 358101, zone: 0 }
            ]
        });
        equal(armed.armed, true, "armed");
        equal(armed.shared.length, 1, "one shared boss");
        equal(armed.zoneBosses.length, 1, "one valid zone boss");
        equal(armed.combined.length, 1, "one valid combined boss");
        equal(api.state().shared[0], 503301, "shared id");
        equal(api.state().zoneBosses[0], 350601, "zone boss id");
        equal(api.state().combined[0], 358101, "combined id");

        const off = api.arm({ enabled: false });
        equal(off.armed, false, "disarmed");
        equal(off.shared.length, 0, "disarming clears the list");
    });

    test("difficulty normalises the regulator ladder and the forced flag", () => {
        const api = load("difficulty");
        const forced = api.arm({
            enabled: true,
            model: "progressive_entropy",
            allowForced: true,
            regulators: 25,
            regulatorMax: 20,
            startingMinimumEntropy: 150,
            entropyStep: 7
        });
        equal(forced.forced, true, "progressive seed is forced");
        equal(forced.plan.regulators, 20, "clamped to max");
        equal(forced.plan.regulatorMax, 20, "max kept");
        equal(forced.plan.startingMinimumEntropy, 100, "starting entropy clamped");
        equal(forced.plan.entropyStep, 10, "invalid step falls back to 10");

        const normal = api.arm({
            enabled: true,
            model: "normal",
            allowForced: true,
            regulators: 3
        });
        equal(normal.forced, false, "a normal seed is never forced");
        equal(normal.plan.regulators, 3, "copies still published for diagnostics");

        const disarmed = api.arm({ enabled: false, model: "progressive_entropy", allowForced: true });
        equal(disarmed.forced, false, "disarmed is never forced");

        // #185: an existing progressive save is held before the item ledger is read, so
        // C# arms with allowForced=false and a null-ledger 0 count; the JS record guard
        // must stay inert until the ledger re-arms with the real copy count.
        const held = api.arm({
            enabled: true,
            model: "progressive_entropy",
            allowForced: false,
            regulators: 0
        });
        equal(held.forced, false, "the hold is never forced");
        equal(held.plan.regulators, 0, "the null-ledger count is only diagnostics");

        // The ledger arrives: the plan re-arms with the real copies and the forced path
        // resumes without a module reload.
        const released = api.arm({
            enabled: true,
            model: "progressive_entropy",
            allowForced: true,
            regulators: 25,
            regulatorMax: 20
        });
        equal(released.forced, true, "re-armed once the ledger reports the copies");
        equal(released.plan.regulators, 20, "released count clamped");
    });
});
