"use strict";

const { suite, test, equal, ok } = require("../lib/harness");
const { createSandbox } = require("../lib/sandbox");

// Potential handling in Co-op and online Team runs. auto_grant (#138) must reconcile
// both FesActors (ModelBreedDungeon = P1, ModelSecondBreedDungeon = P2) against the
// local ledger's per-actor lines, and the add_to_pool offer filter must still apply.

const P1 = 100101;
const P2 = 100201;

function actor(id, uid) {
    return { id: id, uid: uid, potentials: [] };
}

function owned(actorObject) {
    return actorObject.potentials.map((row) => row.id).sort((left, right) => left - right);
}

function makeModel(actorObject) {
    return {
        initialized: true,
        FesActor: actorObject,
        potentialRandomGenerator: {
            updated: [],
            UpdatePotential(potential) {
                this.updated.push(potential.id);
            }
        }
    };
}

function build(options) {
    const opts = options || {};
    const first = actor(P1, 11);
    const second = actor(P2, 22);
    const firstModel = makeModel(first);
    const secondModel = makeModel(second);

    const BreedDungeon = function BreedDungeon() { };
    BreedDungeon._instance = firstModel;
    const SecondBreedDungeon = function SecondBreedDungeon() { };
    SecondBreedDungeon.prototype = Object.create(BreedDungeon.prototype);
    SecondBreedDungeon._instance = secondModel;

    const orderPool = new Map([
        [P1, new Map([[1, [{ id: 1001, rank: 1 }, { id: 1002, rank: 2 }]]])],
        [P2, new Map([[2, [{ id: 2001, rank: 1 }]]])]
    ]);
    const potentialPool = new Map([
        [P1, [{ id: 1001, preLabels: [] }, { id: 1002, preLabels: [] }, { id: 1003, preLabels: [] }]],
        [P2, [{ id: 2001, preLabels: [] }, { id: 2002, preLabels: [] }]]
    ]);

    const Generator = function Generator(actorId) {
        this._actorId = actorId;
    };
    // The module's wrapper swaps `ActorPotentialPool` for the duration of the native
    // call, so reading the live map here proves the filter that was applied.
    Generator.prototype.RandomAllOrderPotential = function () {
        const pool = potentialPool.get(this._actorId) || [];
        return pool.slice(0, 3);
    };

    const modules = {
        "Server/Model/BreedDungeon": { ModelBreedDungeon: BreedDungeon },
        "Server/Model/SecondBreedDungeon": { ModelSecondBreedDungeon: SecondBreedDungeon },
        "Server/Module/Actor": {
            FesActorUtils: {
                AddPotential(target, potential) {
                    target.potentials.push({ id: potential.id });
                }
            }
        },
        "Gen/pbdef": {
            STPotential: function STPotential(value) {
                this.id = value.id;
            }
        },
        "Server/Module/XlsxUtils": {
            XlsxUtils: {
                ActorPotentialOrderPool: orderPool,
                ActorPotentialPool: potentialPool,
                ActorDamagePotential: new Map([[P1, 1099], [P2, 2099]])
            }
        },
        "Gen/Xlsx": {
            Xlsx: {
                BaseActorPotentialConf: { All: [] },
                PotentialComboConf: { All: [] }
            }
        },
        "Server/Module/Potential": {
            PotentialUtils: { OrderPotentialRandomGenerator: Generator }
        },
        "GamePlay/BattleCoopBreedRun/BattleCoopBreedRun": {
            default: { SilentInstance: { actorId: P1, dungeonId: 1002 } }
        }
    };

    const sandbox = createSandbox({ modules: modules });
    sandbox.evaluate("bbee_potential.js");
    const api = sandbox.api("potential");

    return { sandbox, api, first, second, secondModel, Generator, potentialPool };
}

function arm(api, mode, lines) {
    return api.arm({ enabled: true, mode: mode, lines: lines });
}

suite("potential / co-op grant", () => {
    test("auto_grant grants each actor its own received line", () => {
        const setup = build();
        arm(setup.api, "auto_grant", [
            { actorId: P1, orderId: 1 },
            { actorId: P2, orderId: 2 }
        ]);

        setup.api.state();

        equal(JSON.stringify(owned(setup.first)), JSON.stringify([1001, 1002]), "P1 rows");
        equal(JSON.stringify(owned(setup.second)), JSON.stringify([2001]), "P2 rows");

        const state = setup.api.state();
        equal(JSON.stringify(state.grantActors), JSON.stringify([P1, P2]), "grantActors");
        equal(state.grantedRows, 3, "granted rows");
    });

    test("a second actor without received lines gets nothing", () => {
        const setup = build();
        arm(setup.api, "auto_grant", [{ actorId: P1, orderId: 1 }]);

        setup.api.state();

        equal(JSON.stringify(owned(setup.first)), JSON.stringify([1001, 1002]), "P1 rows");
        equal(JSON.stringify(owned(setup.second)), JSON.stringify([]), "P2 rows");
        equal(setup.api.state().grantedRows, 2, "granted rows");
    });

    test("the grant is idempotent across polls", () => {
        const setup = build();
        arm(setup.api, "auto_grant", [
            { actorId: P1, orderId: 1 },
            { actorId: P2, orderId: 2 }
        ]);

        setup.api.state();
        setup.api.state();
        setup.api.state();

        equal(JSON.stringify(owned(setup.first)), JSON.stringify([1001, 1002]), "P1 rows");
        equal(JSON.stringify(owned(setup.second)), JSON.stringify([2001]), "P2 rows");
        equal(setup.secondModel.potentialRandomGenerator.updated.length, 1, "P2 generator updates");
    });

    test("add_to_pool never grants a whole line", () => {
        const setup = build();
        arm(setup.api, "add_to_pool", [{ actorId: P1, orderId: 1 }]);

        setup.api.state();

        equal(JSON.stringify(owned(setup.first)), JSON.stringify([]), "P1 rows");
        equal(JSON.stringify(owned(setup.second)), JSON.stringify([]), "P2 rows");
    });
});

suite("potential / co-op offers", () => {
    test("add_to_pool keeps the line's rows in the offer pool", () => {
        const setup = build();
        arm(setup.api, "add_to_pool", [{ actorId: P1, orderId: 1 }]);

        const generator = new setup.Generator(P1);
        const offers = generator.RandomAllOrderPotential(3, [], []);

        equal(JSON.stringify(offers.map((row) => row.id)), JSON.stringify([1001, 1002]), "offers");
        equal(setup.api.state().offers, 1, "offers counted");
        equal(setup.api.state().lastFiltered, 1, "filtered rows");
    });

    test("auto_grant closes the offer pool in a Co-op context too", () => {
        const setup = build();
        arm(setup.api, "auto_grant", [{ actorId: P1, orderId: 1 }]);

        const generator = new setup.Generator(P1);
        const offers = generator.RandomAllOrderPotential(3, [], []);

        equal(offers.length, 0, "no offers");
        equal(setup.api.state().lastOffer.length, 0, "last offer empty");
        equal(setup.api.state().emptyOffers, 1, "empty offer counted");
    });
});
