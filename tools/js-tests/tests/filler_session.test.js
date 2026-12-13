"use strict";

const { suite, test, equal, ok } = require("../lib/harness");
const { createSandbox } = require("../lib/sandbox");

// #165: EP and Repair Kit are permanent received counts. The module grants the whole
// amount once at the first room of every new individual Mind Training session, never
// consumes it, skips a restored session, and keeps AP/Fragmented Mind as lobby buffered
// one-shot currencies.

const ATTR = {
    HealthFlaskCount: 92,
    HealthFlaskUseCount: 97,
    HealthFlaskCountMax: 98,
    ExtraHealthFlaskCount: 99
};

function fesActor(options) {
    const opts = options || {};
    const count = typeof opts.count === "number" ? opts.count : 2;
    const capacity = typeof opts.capacity === "number" ? opts.capacity : 6;
    return {
        id: 100101,
        baseAttrs: [
            { type: ATTR.HealthFlaskCount, value: count },
            { type: ATTR.HealthFlaskCountMax, value: capacity }
        ],
        activeAttrs: [
            { type: ATTR.HealthFlaskUseCount, value: 0 },
            { type: ATTR.ExtraHealthFlaskCount, value: 0 }
        ]
    };
}

function attrValue(fes, type, active) {
    const list = active ? fes.activeAttrs : fes.baseAttrs;
    const row = list.find((entry) => entry.type === type);
    return row ? row.value : 0;
}

function setAttr(fes, type, value, active) {
    const list = active ? fes.activeAttrs : fes.baseAttrs;
    const row = list.find((entry) => entry.type === type);
    if (row) {
        row.value = value;
    } else {
        list.push({ type: type, value: value });
    }
}

function makeModel(fes) {
    return {
        initialized: true,
        finished: false,
        baseInfo: { id: 1001, heat: 0 },
        actorInfo: { fesActor: fes },
        resourceInfo: { count: {} },
        addResource(type, amount) {
            this.resourceInfo.count[type] = (this.resourceInfo.count[type] || 0) + amount;
        }
    };
}

function makeAttr(fes) {
    const count = attrValue(fes, ATTR.HealthFlaskCount, false);
    const use = attrValue(fes, ATTR.HealthFlaskUseCount, true);
    const extra = attrValue(fes, ATTR.ExtraHealthFlaskCount, true);
    return {
        HealthFlaskUseCount: use,
        ExtraHealthFlask: extra,
        MaxHealthFlask: count,
        HealthFlaskRemainCount: count - use + extra,
        SetExtraHealthFlaskCount(value) {
            this.ExtraHealthFlask = value;
            this.HealthFlaskRemainCount = this.MaxHealthFlask - this.HealthFlaskUseCount + value;
        }
    };
}

function makeModules(options) {
    const opts = options || {};
    const fes = opts.fes || fesActor(opts);
    const model = opts.model || makeModel(fes);

    function BattleBreed() { }
    BattleBreed.prototype.breedSelfPlayerLoad = function () {
        this.Battle = { PlayerSelf: { Attr: makeAttr(fes) } };
        return "native-load";
    };
    BattleBreed.prototype.breedStageInit = function () {
        return "native-stage";
    };

    function BattleBreedRun() { }
    const run = new BattleBreedRun();
    run.actorId = 100101;
    run.dungeonId = 1001;
    run.currentPhase = 1;
    run.curPhaseInfo = { phaseIndex: 1, currentStageIndex: 0, finished: false };
    run.dungeon = {
        finished: false,
        actorInfo: { fesActor: fes },
        resourceInfo: model.resourceInfo
    };
    run.enterData = { dungeon: run.dungeon };
    BattleBreedRun.SilentInstance = run;
    BattleBreedRun.prototype.SetStartData = function () {
        return "native-start";
    };
    BattleBreedRun.NotifyServerForRestore = function () {
        return Promise.resolve(true);
    };

    const player = {
        resources: {},
        AddResource(reason, id, resource) {
            this.resources[resource.type] = (this.resources[resource.type] || 0) + resource.count;
        },
        GetChangePack() {
            return { list: [] };
        }
    };

    return {
        BattleBreed,
        BattleBreedRun,
        model,
        run,
        fes,
        player,
        modules: {
            "GamePlay/Battle/BattleBreed": { default: BattleBreed },
            "GamePlay/Battle/BattleJs": {
                default: {
                    Instance: {
                        BattleClassName: opts.battleClass || "BattleBreed",
                        Battle: opts.battle || { PlayerSelf: { Attr: makeAttr(fes) } }
                    }
                }
            },
            "GamePlay/BattleBreedRun/BattleBreedRun": { default: BattleBreedRun },
            "GamePlay/BattleBreedRun/BattleBreedRunBase": {
                default: { SilentInstance: run }
            },
            "GamePlay/BattleBreedPrepare/BattlePrepareRun": {
                SilentInstance: opts.prepare ? {} : null
            },
            "Server/Model/BreedDungeon": { ModelBreedDungeon: { Instance: model } },
            "Server/Model/Player": { ModelPlayer: { Instance: player } },
            "Server/Module/Actor": {
                FesActorUtils: {
                    GetFesActorAttrByType: attrValue,
                    SetFesActorAttrByType: setAttr
                }
            },
            "Gen/pbdef": {
                EAttrType: ATTR,
                EBreedDungeonResType: { Coin: 5 },
                EResourceType: { Currency: 1, ConsciousCrystalFrag: 2 },
                EResourceChangeReason: { Gm: 1 },
                STResource: function STResource(data) {
                    this.type = data.type;
                    this.id = data.id;
                    this.count = data.count;
                }
            },
            "Gen/Xlsx": {
                Xlsx: {
                    BreedDungeonConf: {
                        Get: () => ({ maxPhase: 6 })
                    }
                }
            },
            "DataBinding": {
                DB: {
                    BreedDungeon: { Value: opts.restoredDatabase ? {} : null },
                    Battle: { ResNumChange: { Invoke() { } } }
                }
            },
            "Core/ResourceChange": { RC: { UpdateChanges() { } } }
        }
    };
}

function fillerSandbox(options) {
    const opts = options || {};
    const setup = makeModules(opts);
    const sandbox = createSandbox({ modules: setup.modules });
    sandbox.evaluate("bbee_filler.js");
    const api = sandbox.api("filler");
    api.arm({
        enabled: opts.armed === false ? false : true,
        scope: "test",
        amounts: { ep: 200, ap: 10000, frag: 2 },
        received: opts.received || { ep: 0, heal: 0 },
        pending: opts.pending || []
    });
    return { sandbox, api, setup };
}

function newBattle(sandbox) {
    const module = sandbox.context.require("GamePlay/Battle/BattleBreed");
    const Type = module && module.default ? module.default : module;
    return new Type();
}

suite("filler / permanent session grant", () => {
    test("a new session grants the received EP and kits once", () => {
        const { sandbox, api, setup } = fillerSandbox({
            count: 2,
            capacity: 10,
            received: { ep: 3, heal: 4 }
        });

        const battle = newBattle(sandbox);
        battle.breedSelfPlayerLoad();

        equal(setup.model.resourceInfo.count[5], 600, "EP grant");
        equal(attrValue(setup.fes, ATTR.ExtraHealthFlaskCount, true), 4, "kit grant");
        equal(battle.Battle.PlayerSelf.Attr.ExtraHealthFlask, 4, "player sees the kits");
        equal(api.state().sessionGranted, true, "session granted");

        // A second room of the same session must not grant again.
        battle.breedSelfPlayerLoad();
        equal(setup.model.resourceInfo.count[5], 600, "EP not repeated");
        equal(attrValue(setup.fes, ATTR.ExtraHealthFlaskCount, true), 4, "kits not repeated");
    });

    test("a mid-session receipt applies only at the next session", () => {
        const { sandbox, api, setup } = fillerSandbox({
            count: 2,
            capacity: 10,
            received: { ep: 1, heal: 1 }
        });

        const battle = newBattle(sandbox);
        battle.breedSelfPlayerLoad();
        equal(setup.model.resourceInfo.count[5], 200, "first session EP");
        equal(attrValue(setup.fes, ATTR.ExtraHealthFlaskCount, true), 1, "first session kit");

        // A live receipt re-arms the module with a bigger permanent count.
        api.arm({
            enabled: true,
            scope: "test",
            amounts: { ep: 200, ap: 10000, frag: 2 },
            received: { ep: 4, heal: 3 },
            pending: []
        });
        battle.breedSelfPlayerLoad();
        equal(setup.model.resourceInfo.count[5], 200, "mid-session EP is not retroactive");
        equal(attrValue(setup.fes, ATTR.ExtraHealthFlaskCount, true), 1,
            "mid-session kit is not retroactive");

        // A new run resets the native fesActor and gets the new amount.
        setAttr(setup.fes, ATTR.ExtraHealthFlaskCount, 0, true);
        setup.run.SetStartData({ breedDungeonId: 1001 });
        setup.run.dungeon.actorInfo.fesActor = setup.fes;
        battle.breedSelfPlayerLoad();
        equal(setup.model.resourceInfo.count[5], 1000, "next session EP");
        equal(attrValue(setup.fes, ATTR.ExtraHealthFlaskCount, true), 3, "next session kit");
    });

    test("a restored session is skipped", () => {
        const { sandbox, setup } = fillerSandbox({
            count: 2,
            capacity: 10,
            restoredDatabase: true,
            received: { ep: 5, heal: 5 }
        });

        setup.run.SetStartData(null, null, {});
        const battle = newBattle(sandbox);
        battle.breedSelfPlayerLoad();

        equal(setup.model.resourceInfo.count[5], undefined, "no EP on restore");
        equal(attrValue(setup.fes, ATTR.ExtraHealthFlaskCount, true), 0, "no kit on restore");
    });

    test("the real NotifyServerForRestore reload path is skipped", async () => {
        const { sandbox, setup } = fillerSandbox({
            count: 2,
            capacity: 10,
            received: { ep: 5, heal: 5 }
        });

        // A live session starts and grants once.
        setup.run.SetStartData({ breedDungeonId: 1001 });
        const battle = newBattle(sandbox);
        battle.breedSelfPlayerLoad();
        equal(setup.model.resourceInfo.count[5], 1000, "live session EP");
        equal(attrValue(setup.fes, ATTR.ExtraHealthFlaskCount, true), 5, "live session kit");

        // The game reloads mid-run: the real restore wrapper (not a hand-fed flag)
        // marks the same run object restored with a fresh session token.
        await setup.BattleBreedRun.NotifyServerForRestore();
        equal(setup.run.__bbeeFillerRestored, true, "the restore wrapper marked the run");

        battle.breedSelfPlayerLoad();
        equal(setup.model.resourceInfo.count[5], 1000, "no second EP after the reload");
        equal(attrValue(setup.fes, ATTR.ExtraHealthFlaskCount, true), 5, "no second kit");
    });

    test("the kit grant is capped by the native flask maximum", () => {
        const { sandbox, setup } = fillerSandbox({
            count: 2,
            capacity: 4,
            received: { ep: 0, heal: 99 }
        });

        const battle = newBattle(sandbox);
        battle.breedSelfPlayerLoad();
        equal(attrValue(setup.fes, ATTR.ExtraHealthFlaskCount, true), 2, "capped at capacity");
    });

    test("zero received is a no-op", () => {
        const { sandbox, setup } = fillerSandbox({
            count: 2,
            capacity: 10,
            received: { ep: 0, heal: 0 }
        });

        const battle = newBattle(sandbox);
        battle.breedSelfPlayerLoad();
        equal(setup.model.resourceInfo.count[5], undefined, "no EP");
        equal(attrValue(setup.fes, ATTR.ExtraHealthFlaskCount, true), 0, "no kit");
    });

    test("a disarmed module never grants", () => {
        const { sandbox, setup } = fillerSandbox({
            count: 2,
            capacity: 10,
            armed: false,
            received: { ep: 5, heal: 5 }
        });

        const battle = newBattle(sandbox);
        battle.breedSelfPlayerLoad();
        equal(setup.model.resourceInfo.count[5], undefined, "no EP");
        equal(attrValue(setup.fes, ATTR.ExtraHealthFlaskCount, true), 0, "no kit");
    });

    test("a Co-op / Team class never grants", () => {
        const { sandbox, setup } = fillerSandbox({
            count: 2,
            capacity: 10,
            battleClass: "BattleTeamBreed",
            received: { ep: 5, heal: 5 }
        });

        const battle = newBattle(sandbox);
        battle.breedSelfPlayerLoad();
        equal(setup.model.resourceInfo.count[5], undefined, "no EP");
        equal(attrValue(setup.fes, ATTR.ExtraHealthFlaskCount, true), 0, "no kit");
    });

    test("AP and Fragmented Mind stay lobby buffered one-shot currencies", () => {
        const { sandbox, api, setup } = fillerSandbox({
            battleClass: "BattleLobby",
            pending: [
                { streamIndex: 1, kind: "ap" },
                { streamIndex: 2, kind: "ap" },
                { streamIndex: 3, kind: "frag" }
            ]
        });

        const result = api.apply();
        equal(result.consumed.length, 3, "three lobby receipts consumed");
        equal(setup.player.resources[1], 20000, "AP applied");
        equal(setup.player.resources[2], 2, "Fragmented Mind applied");
    });
});
