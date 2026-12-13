"use strict";

const { suite, test, equal, ok } = require("../lib/harness");
const { createSandbox } = require("../lib/sandbox");

// #159: a burst receipt applies one to five distinct pool-1 debuffs at the same room
// finish, all sharing the short five-room budget. The sandbox has no C# bridge, so this
// exercises the JS local-policy mirror that is used when the bridge is unavailable.

const ACTOR = 103401;
const BURST_KEY = "bbee_item_trap_burst";

function debuff(id, severity) {
    return {
        id: "trap_" + id,
        display: "Debuff " + id,
        severity: severity || 1,
        tiers: ["short", "burst", "zone", "run"],
        message: "Trap: Debuff " + id + " {duration}.",
        buffId: id,
        disabled: false
    };
}

function makeRun(stage) {
    return {
        actorId: ACTOR,
        dungeonId: 1001,
        currentPhase: 1,
        curPhaseInfo: { phaseIndex: 1, currentStageIndex: stage, finished: false },
        dungeon: { finished: false }
    };
}

function modules(run, options) {
    const opts = options || {};
    const Model = function Model() { };
    Model.prototype.UpdateBuffInfo = function () {
        return true;
    };
    Model.Instance = null;

    const defs = opts.catalog || [debuff(8001), debuff(8002), debuff(8003), debuff(8004), debuff(8005), debuff(8006)];
    return {
        "Server/Model/BreedDungeon": { ModelBreedDungeon: Model },
        "GamePlay/BattleBreedRun/BattleBreedRun": {
            default: { SilentInstance: run, Quit() { } }
        },
        "GamePlay/Battle/BattleBreed": {
            default: {
                prototype: {
                    breedStageInit() {
                        return true;
                    }
                }
            }
        },
        "GamePlay/Battle/BattleJs": {
            default: { Instance: { BattleClassName: "BattleBreed" } }
        },
        "Gen/Xlsx": {
            Xlsx: {
                BreedDungeonConf: { All: [], Get: () => ({ maxPhase: 5 }) },
                BreedDungeonSanBuffLevelConf: {
                    All: defs.map((entry) => ({
                        buffId: entry.buffId,
                        level: 1,
                        trigger: { id: 9100 + entry.buffId }
                    }))
                }
            }
        },
        "Gen/pbdef": {
            BuffRound: {
                create(value) {
                    return { buffId: value.buffId, effectRound: value.effectRound };
                }
            }
        },
        "csharp": {
            Localization: {
                LocalizationManager: {
                    IsExist: () => true
                }
            }
        }
    };
}

function trapsSandbox(run, options) {
    const opts = options || {};
    const sandbox = createSandbox({ modules: modules(run, opts) });
    sandbox.evaluate("bbee_traps.js");
    const api = sandbox.api("traps");

    const Model = sandbox.context.require("Server/Model/BreedDungeon").ModelBreedDungeon;
    const model = new Model();
    model.buffInfo = {
        sanDebuffsRound: (opts.modelDebuffs || []).map((buffId) => ({ buffId: buffId, effectRound: 999 }))
    };
    Model.Instance = model;

    api.arm({
        enabled: opts.armed === false ? false : true,
        scope: "test",
        catalog: opts.catalog || [debuff(8001), debuff(8002), debuff(8003), debuff(8004), debuff(8005), debuff(8006)],
        pending: opts.pending || [{ streamIndex: 11, trapId: BURST_KEY, tier: "burst" }],
        active: opts.active || [],
        roomCounter: 0,
        lastRoomKey: ""
    });

    return { sandbox, api, model };
}

function appliedEvents(sandbox) {
    return sandbox.ap.outbox
        .filter((event) => event.type === "TrapApplied")
        .map((event) => JSON.parse(event.json));
}

// Trap notices are queued by the room-finish decision and flushed at the next stage
// init, which is where the native HUD refresh happens too.
function stageInit(sandbox) {
    const BattleBreed = sandbox.context.require("GamePlay/Battle/BattleBreed").default;
    BattleBreed.prototype.breedStageInit();
}

suite("traps / burst", () => {
    test("a burst receipt applies 1..5 distinct debuffs with one five-room budget", () => {
        const run = makeRun(0);
        const { sandbox, model } = trapsSandbox(run);

        model.UpdateBuffInfo();

        const rows = model.buffInfo.sanDebuffsRound;
        ok(rows.length >= 1 && rows.length <= 5, "burst count " + rows.length);
        const ids = rows.map((row) => row.buffId);
        equal(new Set(ids).size, ids.length, "distinct buffIds");

        const state = sandbox.api("traps").state();
        equal(state.active, rows.length, "active rows");
        equal(state.lastBurstCount, rows.length, "last burst count");
        for (const trap of state.activeBuffIds.split(",")) {
            ok(trap.endsWith(":burst"), "burst tier: " + trap);
        }
    });

    test("one aggregated applied notice is emitted per receipt", () => {
        const run = makeRun(0);
        const { sandbox, model } = trapsSandbox(run);

        model.UpdateBuffInfo();
        stageInit(sandbox);

        const notices = appliedEvents(sandbox);
        equal(notices.length, 1, "one notice");
        equal(notices[0].tier, "burst", "tier");
        equal(notices[0].rooms, 5, "rooms");
        equal(notices[0].trap, "Trap: Debuff Burst", "trap");
        ok(notices[0].count >= 1 && notices[0].count <= 5, "count " + notices[0].count);
    });

    test("the burst expires on the fifth later room and is gone on the sixth", () => {
        const run = makeRun(0);
        const { sandbox, model } = trapsSandbox(run);

        model.UpdateBuffInfo();
        const added = model.buffInfo.sanDebuffsRound.length;
        ok(added > 0, "initial burst");

        for (let stage = 1; stage <= 4; stage++) {
            run.curPhaseInfo.currentStageIndex = stage;
            model.UpdateBuffInfo();
            equal(model.buffInfo.sanDebuffsRound.length, added, "still active at room " + (stage + 1));
        }

        run.curPhaseInfo.currentStageIndex = 5;
        model.UpdateBuffInfo();
        equal(model.buffInfo.sanDebuffsRound.length, 0, "expired on the fifth later room");
        equal(sandbox.api("traps").state().active, 0, "active cleared");

        // The burst count is drawn by the unseeded JS fallback mirror (1..5), so this
        // test stays count-agnostic: a one-debuff burst must keep the per-debuff notice
        // and a multi-debuff burst must aggregate. The aggregated-notice contract is
        // pinned deterministically by the active-rows cases below.
    });

    test("a multi-row burst tier expires as one aggregated notice", () => {
        const run = makeRun(0);
        const { sandbox, model } = trapsSandbox(run, {
            pending: [],
            modelDebuffs: [8002, 8003, 8005],
            active: [
                { streamIndex: 1, trapId: "trap_8002", tier: "burst", buffId: 8002, expiresAt: 1, severity: 1, display: "Debuff 8002" },
                { streamIndex: 2, trapId: "trap_8003", tier: "burst", buffId: 8003, expiresAt: 1, severity: 1, display: "Debuff 8003" },
                { streamIndex: 3, trapId: "trap_8005", tier: "burst", buffId: 8005, expiresAt: 1, severity: 3, display: "Debuff 8005" }
            ]
        });

        model.UpdateBuffInfo();
        stageInit(sandbox);

        const events = appliedEvents(sandbox).filter((notice) => notice.expired);
        equal(events.length, 1, "one aggregated expiry notice");
        equal(events[0].trap, "Trap: Debuff Burst", "trap-level name");
        equal(events[0].count, 3, "count matches the expiring rows");
        equal(
            events[0].message,
            "Trap expired: Trap: Debuff Burst - 3 debuffs",
            "aggregated message");
        equal(sandbox.api("traps").state().active, 0, "active cleared");
    });

    test("a single expired row keeps the per-debuff notice", () => {
        const run = makeRun(0);
        const { sandbox, model } = trapsSandbox(run, {
            pending: [],
            modelDebuffs: [8002],
            active: [
                { streamIndex: 1, trapId: "trap_8002", tier: "short", buffId: 8002, expiresAt: 1, severity: 1, display: "Debuff 8002" }
            ]
        });

        model.UpdateBuffInfo();
        stageInit(sandbox);

        const events = appliedEvents(sandbox).filter((notice) => notice.expired);
        equal(events.length, 1, "one notice");
        equal(events[0].trap, "Debuff 8002", "per-debuff name");
        equal(events[0].count, 1, "count 1");
        equal(events[0].message, "Trap expired: Debuff 8002", "historical message");
        equal(sandbox.api("traps").state().active, 0, "active cleared");
    });

    test("a foreign model debuff is never reused", () => {
        const run = makeRun(0);
        const { model } = trapsSandbox(run, {
            catalog: [debuff(8001)],
            modelDebuffs: [8001]
        });

        model.UpdateBuffInfo();
        equal(model.buffInfo.sanDebuffsRound.length, 1, "model row untouched");
        equal(model.buffInfo.sanDebuffsRound[0].buffId, 8001, "foreign row kept");
    });

    test("no fresh debuff keeps the receipt queued", () => {
        const run = makeRun(0);
        const { sandbox, model } = trapsSandbox(run, {
            catalog: [debuff(8001)],
            modelDebuffs: [8001]
        });

        model.UpdateBuffInfo();
        const state = sandbox.api("traps").state();
        equal(state.pending, 1, "receipt stays queued");
        equal(state.active, 0, "nothing applied");
    });

    test("short traps are unchanged", () => {
        const run = makeRun(0);
        const { sandbox, model } = trapsSandbox(run, {
            pending: [{ streamIndex: 12, trapId: "bbee_item_trap_short", tier: "short" }]
        });

        model.UpdateBuffInfo();
        stageInit(sandbox);
        const notices = appliedEvents(sandbox);
        equal(notices.length, 1, "one notice");
        equal(notices[0].tier, "short", "tier");
        equal(notices[0].rooms, 5, "rooms");
        equal(sandbox.api("traps").state().active, 1, "one debuff");
    });

    test("a legacy zone trap still expires at the phase boundary", () => {
        const run = makeRun(0);
        const { sandbox, model } = trapsSandbox(run, {
            pending: [{ streamIndex: 13, trapId: "bbee_item_trap_zone", tier: "zone" }]
        });

        model.UpdateBuffInfo();
        equal(sandbox.api("traps").state().active, 1, "zone debuff applied");

        run.curPhaseInfo.phaseIndex = 2;
        run.currentPhase = 2;
        run.curPhaseInfo.currentStageIndex = 0;
        model.UpdateBuffInfo();
        equal(sandbox.api("traps").state().active, 0, "zone debuff expired on phase change");
    });
});
