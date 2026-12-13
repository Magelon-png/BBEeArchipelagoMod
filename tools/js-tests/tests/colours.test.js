"use strict";

const { suite, test, equal, ok, assert } = require("../lib/harness");
const { createSandbox } = require("../lib/sandbox");

// Discovery 47 / #176: the colour grant must be limited to the durable non-DLC rows of
// owned characters. These tests pin the filter, the idempotence guards and the
// login/ensure seams against a synthetic table; they never touch the real game.

const SKIN = 250;
const ACTOR_SKIN = 1;
const RAGNA = 100101;
const JIN = 100201;

function colour(id, options) {
    const opts = options || {};
    return Object.assign({
        id,
        type: SKIN,
        skinType: ACTOR_SKIN,
        contentTag: ["BASE"],
        steamDlcId: "0",
        wegameDlcId: "0",
        nsDlcId: "0",
        psDlcId: "0",
        tappcDlcId: "0"
    }, opts);
}

function table() {
    return [
        colour(100101020),
        colour(100101040, { contentTag: ["BASE_NOT_INIT"] }),
        colour(100101070, { contentTag: ["DLC_RC"], steamDlcId: "3085820" }),
        colour(100101130, { contentTag: ["DLC_BBEEX_X_Palette"], psDlcId: "4372140" }),
        colour(100101030, { contentTag: ["PreOrderReward_Console", "BASE_NOT_INIT"] }),
        colour(100101220, { contentTag: ["NS2Edition_Gift"] }),
        colour(100201030, {
            contentTag: ["UNLOCKCOUNT_11", "RC_Color1_Console"]
        }),
        colour(100201090, { contentTag: ["QUEST_91700_FINISH"] }),
        colour(100201020, { contentTag: ["BASE_NOT_INIT"] }),
        colour(100301020, { contentTag: ["BASE"] }),
        colour(100301030, {
            contentTag: ["BASEACTORUNLOCK_HZ", "BASE_NOT_INIT"]
        })
    ];
}

function makePlayer(options) {
    const opts = options || {};
    const ownedSkins = {};
    for (const id of opts.skins || []) {
        ownedSkins[id] = true;
    }
    const actors = {};
    for (const id of opts.actors || [RAGNA]) {
        actors[id] = 1;
    }

    const player = {
        baseActorPack: { dict: actors },
        granted: [],
        calls: 0,
        GetBaseActorCount(id) {
            return actors[id] === 1 ? 1 : 0;
        },
        GetSkinCount(id) {
            return ownedSkins[id] ? 1 : 0;
        },
        AddResource(reason, param, resource) {
            this.calls += 1;
            if (resource && resource.type === SKIN && !ownedSkins[resource.id]) {
                ownedSkins[resource.id] = true;
                this.granted.push(resource.id);
            }
            return [];
        },
        GetChangePack() {
            return { list: this.granted.length === 0 ? [] : [{ resEx: {} }] };
        },
        owns(id) {
            return !!ownedSkins[id];
        }
    };

    return player;
}

function PlayerType(player) {
    const Type = function () {};
    Type.prototype = {
        Login: function () {
            return "vanilla-login";
        },
        AddResource: function () {
            return [];
        }
    };
    Type.Instance = player;
    Object.setPrototypeOf(player, Type.prototype);
    return Type;
}

function makeModules(player, options) {
    const opts = options || {};
    const changes = { calls: 0 };
    const modules = {
        "Gen/pbdef": {
            EResourceType: { Skin: SKIN, BaseActor: 20, Item: 10 },
            ESkinType: { ActorSkin: ACTOR_SKIN, AvatarSuit: 2 },
            EResourceChangeReason: { Gm: 1 },
            STResource: function (fields) {
                Object.assign(this, fields || {});
            }
        },
        "Gen/Xlsx": {
            Xlsx: {
                SkinUnlockConf: { All: opts.rows || table() }
            }
        },
        "Server/Model/Player": { ModelPlayer: PlayerType(player) },
        "Manager/TsDataSaveManager": { loaded: opts.saveLoaded !== false },
        "Core/ResourceChange": {
            RC: {
                UpdateChanges() {
                    changes.calls += 1;
                }
            }
        }
    };

    return { modules, changes };
}

function load(options) {
    const opts = options || {};
    const player = makePlayer(opts);
    const built = makeModules(player, opts);
    const sandbox = createSandbox({ modules: built.modules });
    sandbox.loadAll();
    const api = sandbox.api("colours");
    ok(api, "colours module");
    return { sandbox, api, player, changes: built.changes };
}

suite("colours", () => {
    test("the durable non-DLC filter keeps only free PC colours of owned actors", () => {
        const { api, player } = load();
        const armed = api.arm({ enabled: true });
        equal(armed.ok, true, "arm ok");
        equal(armed.patched, true, "patched");

        player.Login();

        equal(JSON.stringify(player.granted.sort()), JSON.stringify([100101020, 100101030, 100101040]),
            "granted ids");

        const state = api.state();
        equal(state.total, 11, "total colour rows");
        equal(state.grantable, 3, "grantable rows");
        equal(state.granted, 3, "granted rows");
        equal(state.owned, 0, "owned before the pass");
        equal(state.skippedDlc, 2, "DLC rows");
        equal(state.skippedPlatform, 2, "platform-only rows");
        equal(state.skippedGate, 1, "quest row");
        equal(state.skippedActor, 3, "unowned actor rows");
        equal(state.errors, 0, "errors");
    });

    test("every platform DLC id field rejects an otherwise durable row", () => {
        // Discovery 47: `hasAnyDlcId` checks all five platform fields, not just
        // `steamDlcId`; a BASE-tagged row carrying any of them is still a DLC row.
        const rows = [
            colour(100101210),
            colour(100101211, { wegameDlcId: "9001" }),
            colour(100101212, { nsDlcId: "7002" }),
            colour(100101213, { tappcDlcId: "5003" })
        ];
        const { api, player } = load({ rows });
        api.arm({ enabled: true });

        player.Login();

        equal(JSON.stringify(player.granted), JSON.stringify([100101210]),
            "only the row without any platform id is granted");

        const state = api.state();
        equal(state.total, 4, "total colour rows");
        equal(state.skippedDlc, 3, "the wegame/ns/tappc rows are DLC-skipped");
        equal(state.skippedPlatform, 0, "no console-tag rows in this table");
        equal(state.errors, 0, "errors");
    });

    test("an already-owned colour is never re-granted", () => {
        const { api, player } = load({ skins: [100101020] });
        api.arm({ enabled: true });
        player.Login();

        equal(JSON.stringify(player.granted), JSON.stringify([100101040, 100101030]), "only the missing ids");

        const state = api.state();
        equal(state.owned, 1, "already owned");
        equal(state.granted, 2, "newly granted");
    });

    test("the login pass and the post-login ensure are idempotent", () => {
        const { api, player, changes } = load();
        api.arm({ enabled: true });

        player.Login();
        equal(player.granted.length, 3, "login grant");

        const first = api.ensure();
        equal(first.ok, true, "ensure ok");
        equal(changes.calls, 0, "no change pack when nothing was granted");

        const second = api.ensure();
        equal(second.decision, "already-done", "second ensure is a no-op");
        equal(player.granted.length, 3, "no duplicate grant");
    });

    test("a character acquired after login gets its colours on the next ensure", () => {
        const { api, player, changes } = load({ skins: [100101020, 100101030, 100101040] });
        api.arm({ enabled: true });

        api.ensure();
        equal(player.owns(100201020), false, "Jin colour not granted while Jin is unowned");
        equal(changes.calls, 0, "no change pack when nothing was granted");

        player.baseActorPack.dict[JIN] = 1;
        const outcome = api.ensure();
        equal(outcome.ok, true, "second ensure ok");
        equal(player.owns(100201020), true, "Jin colour granted");
        equal(changes.calls, 1, "the change pack was applied once");
    });

    test("a disarmed module never grants", () => {
        const { api, player } = load();
        api.arm({ enabled: false });
        player.Login();

        equal(player.granted.length, 0, "no grant while disarmed");
        equal(api.state().armed, false, "armed flag");
    });

    test("a missing colour table leaves the module inactive instead of guessing", () => {
        const player = makePlayer({});
        const sandbox = createSandbox({
            modules: {
                "Gen/pbdef": {
                    EResourceType: { Skin: SKIN },
                    ESkinType: { ActorSkin: ACTOR_SKIN },
                    EResourceChangeReason: { Gm: 1 },
                    STResource: function (fields) {
                        Object.assign(this, fields || {});
                    }
                },
                "Server/Model/Player": { ModelPlayer: PlayerType(player) },
                "Manager/TsDataSaveManager": { loaded: true }
            }
        });
        sandbox.loadAll();
        const tableless = sandbox.api("colours");
        const armed = tableless.arm({ enabled: true });
        equal(armed.patched, true, "the Login seam is patched but has no table to read");

        const outcome = tableless.ensure();
        equal(outcome.ok, false, "ensure refuses without the table");
        ok(outcome.reason.length > 0, "reason is reported");

        const state = tableless.state();
        equal(state.ok, true, "the module still reports a snapshot");
        equal(state.total, 0, "no row was invented");
        equal(state.granted, 0, "nothing was granted");
        equal(player.granted.length, 0, "no game mutation");
    });

    test("the module reports its version and no errors on a clean pass", () => {
        const { api, player } = load();
        api.arm({ enabled: true });
        player.Login();

        const state = api.state();
        equal(state.version, "1", "version");
        equal(state.errors, 0, "errors");
        equal(state.passes, 1, "one pass");
        equal(state.lastGrant, 100101030, "last granted id");
    });
});
