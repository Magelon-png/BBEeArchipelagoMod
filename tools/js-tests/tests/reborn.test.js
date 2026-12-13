"use strict";

const { suite, test, equal, ok, includes } = require("../lib/harness");
const { createSandbox } = require("../lib/sandbox");

// Discovery 43 / #162: the Escape death grant. The module writes
// `EAttrType.ExtraRebornMax` on the run fesActor before `breedSelfPlayerLoad` creates the
// player, then asserts the probe-proven `SetExtraRebornCount` on the live player.
// Both steps set the value; neither adds, so a per-room seam never refunds a used reborn.

const ACTOR = 103401;
const EXTRA_REBORN_MAX = 121;

function makeAttr(extra) {
    return {
        ExtraRebornCount: extra,
        sets: [],
        SetExtraRebornCount(value) {
            this.ExtraRebornCount = value;
            this.sets.push(value);
        }
    };
}

function makeFesActor(extra) {
    return {
        id: ACTOR,
        activeAttrs: [{ type: EXTRA_REBORN_MAX, value: extra }]
    };
}

function fesExtra(fes) {
    const row = fes.activeAttrs.find((attr) => attr.type === EXTRA_REBORN_MAX);
    return row ? row.value : 0;
}

function makeRun(options) {
    const opts = options || {};
    return {
        actorId: ACTOR,
        dungeonId: 1001,
        currentPhase: 1,
        curPhaseInfo: {
            phaseIndex: 1,
            currentStageIndex: typeof opts.stage === "number" ? opts.stage : 0,
            finished: !!opts.finished
        },
        dungeon: { finished: !!opts.dungeonFinished, actorInfo: { fesActor: opts.fes || null } },
        enterData: {
            dungeon: {
                actorInfo: { fesActor: opts.fes || null }
            }
        }
    };
}

function makeModules(run, options) {
    const opts = options || {};
    const BattleBreed = function BattleBreed() { };

    BattleBreed.prototype.breedSelfPlayerLoad = function () {
        // The native method mirrors SyncAttr + CreatePlayerSelf: the player is created
        // from the run fesActor's active attrs.
        const fes = run && run.enterData && run.enterData.dungeon
            ? run.enterData.dungeon.actorInfo.fesActor
            : null;
        const extra = fes ? fesExtra(fes) : 0;
        this.Battle = {
            PlayerSelf: {
                Attr: makeAttr(opts.forcePlayerExtra === undefined ? extra : opts.forcePlayerExtra)
            }
        };
        return "native-ok";
    };

    return {
        "GamePlay/Battle/BattleBreed": { default: BattleBreed },
        "GamePlay/Battle/BattleJs": {
            default: {
                Instance: { BattleClassName: opts.battleClass || "BattleBreed" }
            }
        },
        "GamePlay/BattleBreedRun/BattleBreedRun": {
            default: { SilentInstance: run, Quit() { } }
        },
        "Server/Module/Actor": {
            FesActorUtils: {
                SetFesActorAttrByType(fes, type, value, active) {
                    const list = active ? fes.activeAttrs : fes.baseAttrs;
                    const row = list.find((attr) => attr.type === type);
                    if (row) {
                        row.value = value;
                        return;
                    }
                    list.push({ type: type, value: value });
                },
                GetFesActorAttrByType(fes, type, active) {
                    const list = active ? fes.activeAttrs : fes.baseAttrs;
                    const row = list.find((attr) => attr.type === type);
                    return row ? row.value : 0;
                }
            }
        },
        "Gen/pbdef": { EAttrType: { ExtraRebornMax: EXTRA_REBORN_MAX } }
    };
}

function rebornSandbox(run, options) {
    const opts = options || {};
    const sandbox = createSandbox({ modules: makeModules(run, opts) });
    sandbox.evaluate("bbee_reborn.js");
    const api = sandbox.api("reborn");
    api.arm({ enabled: opts.armed === false ? false : true, scope: "test", lives: opts.lives || 0 });
    return { sandbox, api };
}

function newBattle(sandbox) {
    const module = sandbox.context.require("GamePlay/Battle/BattleBreed");
    const Type = module && module.default ? module.default : module;
    return new Type();
}

suite("reborn", () => {
    test("the prefix writes the fesActor attr and the postfix sets the player count", () => {
        const fes = makeFesActor(0);
        const run = makeRun({ fes });
        const { sandbox, api } = rebornSandbox(run, { lives: 2 });
        const battle = newBattle(sandbox);

        equal(battle.breedSelfPlayerLoad(), "native-ok", "native return");
        equal(fesExtra(fes), 2, "fesActor ExtraRebornMax");
        equal(battle.Battle.PlayerSelf.Attr.ExtraRebornCount, 2, "player ExtraRebornCount");
        equal(api.state().grants, 1, "grants");
        equal(api.state().calls, 1, "calls");
    });

    test("a restored room grants the same count", () => {
        const fes = makeFesActor(0);
        const run = makeRun({ fes, stage: 4 });
        const { sandbox } = rebornSandbox(run, { lives: 1 });
        const battle = newBattle(sandbox);

        battle.breedSelfPlayerLoad();
        equal(battle.Battle.PlayerSelf.Attr.ExtraRebornCount, 1, "restored grant");
    });

    test("the grant sets, never adds, across rooms", () => {
        const fes = makeFesActor(0);
        const run = makeRun({ fes });
        const { sandbox } = rebornSandbox(run, { lives: 3 });

        const first = newBattle(sandbox);
        first.breedSelfPlayerLoad();
        run.curPhaseInfo.currentStageIndex = 1;
        const second = newBattle(sandbox);
        second.breedSelfPlayerLoad();

        equal(second.Battle.PlayerSelf.Attr.ExtraRebornCount, 3, "second room count");
        equal(fesExtra(fes), 3, "fesActor count after the round trip");
        equal(second.Battle.PlayerSelf.Attr.sets.length, 0,
            "the postfix must not correct an already-correct count");
    });

    test("a mid-run re-arm sets the new count on the next room", () => {
        // The watcher re-arms when a live receipt raises the ledger count mid-run; the
        // next room must SET the new value (never keep the stale arm, never add).
        const fes = makeFesActor(0);
        const run = makeRun({ fes });
        const { sandbox, api } = rebornSandbox(run, { lives: 1 });

        const first = newBattle(sandbox);
        first.breedSelfPlayerLoad();
        equal(fesExtra(fes), 1, "first room count");

        api.arm({ enabled: true, scope: "test", lives: 2 });

        run.curPhaseInfo.currentStageIndex = 1;
        const second = newBattle(sandbox);
        second.breedSelfPlayerLoad();

        equal(fesExtra(fes), 2, "the next room sets the new count");
        equal(second.Battle.PlayerSelf.Attr.ExtraRebornCount, 2, "player sees the new count");
        equal(second.Battle.PlayerSelf.Attr.sets.length, 0,
            "an already-correct count is not corrected again");
    });

    test("zero copies never writes the attr", () => {
        const fes = makeFesActor(0);
        const run = makeRun({ fes });
        const { sandbox } = rebornSandbox(run, { lives: 0 });
        const battle = newBattle(sandbox);

        battle.breedSelfPlayerLoad();
        equal(fesExtra(fes), 0, "fesActor stays 0");
        equal(battle.Battle.PlayerSelf.Attr.ExtraRebornCount, 0, "player stays 0");
    });

    test("the postfix heals a build where the attr did not reach the player", () => {
        const fes = makeFesActor(0);
        const run = makeRun({ fes });
        const { sandbox } = rebornSandbox(run, { lives: 2, forcePlayerExtra: 0 });
        const battle = newBattle(sandbox);

        battle.breedSelfPlayerLoad();
        equal(battle.Battle.PlayerSelf.Attr.ExtraRebornCount, 2, "postfix self-heal");
        equal(battle.Battle.PlayerSelf.Attr.sets.length, 1, "one correction");
    });

    test("a missing fesActor still heals the live player", () => {
        const run = makeRun({ fes: null });
        const { sandbox } = rebornSandbox(run, { lives: 1, forcePlayerExtra: 0 });
        const battle = newBattle(sandbox);

        battle.breedSelfPlayerLoad();
        equal(battle.Battle.PlayerSelf.Attr.ExtraRebornCount, 1, "player grant without fesActor");
    });

    test("a finished session is skipped", () => {
        const fes = makeFesActor(0);
        const run = makeRun({ fes, finished: true });
        const { sandbox } = rebornSandbox(run, { lives: 2 });
        const battle = newBattle(sandbox);

        battle.breedSelfPlayerLoad();
        equal(fesExtra(fes), 0, "no fesActor write");
        equal(sandbox.api("reborn").state().grants, 0, "no grant recorded");
    });

    test("Co-op / Team never receive the grant", () => {
        const fes = makeFesActor(0);
        const run = makeRun({ fes });
        const { sandbox } = rebornSandbox(run, { lives: 2, battleClass: "BattleCoopBreed" });
        const battle = newBattle(sandbox);

        battle.breedSelfPlayerLoad();
        equal(fesExtra(fes), 0, "no fesActor write");
        equal(sandbox.api("reborn").state().grants, 0, "no grant");
    });

    test("a disarmed module never writes", () => {
        const fes = makeFesActor(0);
        const run = makeRun({ fes });
        const { sandbox } = rebornSandbox(run, { lives: 2, armed: false });
        const battle = newBattle(sandbox);

        battle.breedSelfPlayerLoad();
        equal(fesExtra(fes), 0, "no fesActor write");
        equal(sandbox.api("reborn").state().grants, 0, "no grant");
    });

    test("state reports the expected diagnostics", () => {
        const fes = makeFesActor(0);
        const run = makeRun({ fes });
        const { sandbox } = rebornSandbox(run, { lives: 3 });
        newBattle(sandbox).breedSelfPlayerLoad();

        const state = sandbox.api("reborn").state();
        equal(state.ok, true, "ok");
        equal(state.armed, true, "armed");
        equal(state.lives, 3, "lives");
        equal(state.lastFes, 3, "lastFes");
        equal(state.lastPlayer, 3, "lastPlayer");
        includes(state.lastAction, "session grant", "lastAction");
        equal(state.errors, 0, "errors");
    });
});
