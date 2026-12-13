"use strict";

const { suite, test, equal } = require("../lib/harness");
const { createSandbox } = require("../lib/sandbox");

// #173 follow-up: the bootstrap completes quest 10 "Power of Mind Crystal", and
// ModelPlayer.CheckCrystalStatus grants its GetFromNpc crystal (23 "Domination") with
// the PlayerInitialize reason. The mind module must drop that free grant while leaving
// a real purchase untouched. The reason values are the game's real pbdef enums
// (`gen/pbdef.js`: PlayerInitialize 10, ConsciousGetNewCrystal 692).

const CRYSTAL = 23;

const EResourceType = { ConsciousCrystal: 7 };
const EResourceChangeReason = { PlayerInitialize: 10, ConsciousGetNewCrystal: 692 };

function makeModules() {
    const calls = [];

    function Player() { }
    Player.prototype.AddResource = function (reason) {
        const resources = Array.prototype.slice.call(arguments, 2);
        calls.push({ reason, resources });
        return this.GetResourceChangeList();
    };
    Player.prototype.GetResourceChangeList = function () {
        return [];
    };

    const instance = new Player();
    instance.consciousInfo = { level: 1, slotCrystalMap: {}, crystalTask: {} };
    instance.consciousCrystalPack = { dict: {} };

    return {
        calls,
        instance,
        modules: {
            "Server/Model/Player": { ModelPlayer: Player },
            "DataBinding": {
                DB: {
                    PlatformXlsxVal: { Value: 0 },
                    ConsciousCrystal: { Values: () => [] },
                    Player: { Conscious: { Value: 1 } }
                }
            },
            "Gen/pbdef": {
                EResourceType,
                EResourceChangeReason,
                EErrorCode: { ClientParamInvalid: 1 },
                ETaskType: {},
                EAchievementState: {},
                STResource: function STResource(value) {
                    Object.assign(this, value || {});
                }
            },
            "Gen/Xlsx": {
                Xlsx: {
                    ConsciousCrystalConf: { All: [] },
                    ConsciousCrystalSlotConf: { All: [] },
                    ConsciousCrystalPool: { All: [] },
                    ConsciousLevelConf: { All: [] }
                }
            },
            "Core/Util": { U: { DeepCopy: (value) => value, GetCrystalPoolId: () => 0 } },
            "Misc": { Misc: { consciousMisc: { maxRecordCount: 0 }, endingMisc: { endings: [] } } }
        }
    };
}

function mindSandbox() {
    const setup = makeModules();
    const sandbox = createSandbox({ modules: setup.modules });
    sandbox.evaluate("bbee_mind.js");
    return { sandbox, setup, api: sandbox.api("mind") };
}

suite("mind / quest-grant suppression", () => {
    test("the PlayerInitialize grant of Domination is dropped", () => {
        const { sandbox, setup, api } = mindSandbox();
        api.arm({ enabled: true, copies: 0, crystals: [], questGrantSuppressedCrystals: [CRYSTAL] });
        const P = sandbox.context.require("Gen/pbdef");

        setup.instance.AddResource(
            P.EResourceChangeReason.PlayerInitialize,
            0,
            new P.STResource({ type: P.EResourceType.ConsciousCrystal, id: CRYSTAL, count: 1 }));

        equal(setup.calls.length, 0, "the quest grant never reaches the native AddResource");
        includesText(api.state().patchParts, "questGrant");
        includesText(api.state().lastAction, "suppressed quest-granted crystal(s) 23");
    });

    test("a real purchase still passes through", () => {
        const { sandbox, setup, api } = mindSandbox();
        api.arm({ enabled: true, copies: 0, crystals: [], questGrantSuppressedCrystals: [CRYSTAL] });
        const P = sandbox.context.require("Gen/pbdef");

        // The game's real crystal-purchase reason (`ConsciousGetNewCrystal`, pbdef 692),
        // verified against the dump: the suppression must not match it.
        setup.instance.AddResource(
            P.EResourceChangeReason.ConsciousGetNewCrystal,
            0,
            new P.STResource({ type: P.EResourceType.ConsciousCrystal, id: CRYSTAL, count: 1 }));

        equal(setup.calls.length, 1, "purchase reaches the native AddResource");
        equal(setup.calls[0].resources[0].id, CRYSTAL, "purchase crystal id");
    });

    test("other PlayerInitialize resources are kept", () => {
        const { sandbox, setup, api } = mindSandbox();
        api.arm({ enabled: true, copies: 0, crystals: [], questGrantSuppressedCrystals: [CRYSTAL] });
        const P = sandbox.context.require("Gen/pbdef");

        setup.instance.AddResource(
            P.EResourceChangeReason.PlayerInitialize,
            0,
            new P.STResource({ type: P.EResourceType.ConsciousCrystal, id: 24, count: 1 }));

        equal(setup.calls.length, 1, "crystal 24 is not suppressed");
        equal(setup.calls[0].resources[0].id, 24, "crystal 24 id");
    });
});

function includesText(actual, fragment) {
    if (String(actual).indexOf(fragment) < 0) {
        throw new Error("expected " + JSON.stringify(actual) + " to include "
            + JSON.stringify(fragment));
    }
}
