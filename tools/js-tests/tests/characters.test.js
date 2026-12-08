"use strict";

const { suite, test, equal, ok } = require("../lib/harness");
const { createSandbox } = require("../lib/sandbox");

// #75: the character firewall drops base-actor and character-currency grants unless the
// mod's own grant path is active, and the login seam grants the planned starting
// character exactly once. The C# policy is the authority in the game; these tests pin the
// local fail-safe mirror the JS uses when the bridge is unavailable.

const BASE_ACTOR = 20;
const ITEM = 10;

function load(options) {
    const opts = options || {};
    const calls = { changes: 0 };

    const Player = function () {};
    Player.prototype = {
        Login() {
            this.logins = (this.logins || 0) + 1;
            return "vanilla-login";
        },
        AddResource(reason, reasonParam) {
            const args = Array.prototype.slice.call(arguments, 2);
            for (const resource of args) {
                if (!resource) {
                    continue;
                }
                if (resource.type === BASE_ACTOR) {
                    this.baseActorPack.dict[resource.id] = 1;
                }
            }
            return [];
        },
        GetBaseActorCount(id) {
            return this.baseActorPack.dict[id] === 1 ? 1 : 0;
        },
        GetChangePack() {
            return { list: [] };
        }
    };

    const player = Object.create(Player.prototype);
    player.baseActorPack = { dict: {} };
    Player.Instance = player;

    const modules = {
        "Gen/pbdef": {
            EResourceType: { BaseActor: BASE_ACTOR, Item: ITEM },
            EResourceChangeReason: { Gm: 1 },
            STResource: function (fields) {
                Object.assign(this, fields || {});
            }
        },
        "Server/Model/Player": { ModelPlayer: Player },
        "Server/Model/ModelManager": {
            ServerModel: {
                HasCustomData() {
                    return false;
                },
                LoadCustomData() {
                    return null;
                }
            }
        },
        "Core/ResourceChange": {
            RC: {
                UpdateChanges() {
                    calls.changes += 1;
                }
            }
        }
    };

    const sandbox = createSandbox({ modules });
    sandbox.loadAll();
    const api = sandbox.api("characters");
    ok(api, "characters module");
    return { sandbox, api, player, Player, calls };
}

suite("characters", () => {
    test("the login seam grants the planned starting character once", () => {
        const { api, player } = load();
        const armed = api.arm({
            enabled: true,
            seed: "seed",
            team: 0,
            slot: 1,
            startingCharacter: 100101
        });
        equal(armed.ok, true, "arm ok");
        equal(armed.patched, true, "firewall installed");

        player.Login();
        equal(player.baseActorPack.dict[100101], 1, "starting character granted");
        equal(api.state().grants, 1, "one grant");

        player.Login();
        equal(api.state().grants, 1, "already owned, no second grant");
        equal(api.state().lastDecision.decision, "already-owned", "decision");
    });

    test("the firewall drops an out-of-band base-actor grant", () => {
        const { api, player } = load();
        api.arm({ enabled: true, startingCharacter: 100101 });
        player.Login();
        const before = player.baseActorPack.dict[100201];

        player.AddResource(1, 0, { type: BASE_ACTOR, id: 100201, count: 1 });

        equal(player.baseActorPack.dict[100201], before, "grant dropped");
        equal(api.state().droppedActorGrants, 1, "drop counted");
    });

    test("the firewall drops the character currency but not ordinary items", () => {
        const { api, player } = load();
        api.arm({ enabled: true, startingCharacter: 0 });
        player.Login();

        player.AddResource(1, 0, { type: ITEM, id: 4001, count: 1 });
        player.AddResource(1, 0, { type: ITEM, id: 4002, count: 1 });

        equal(api.state().droppedTokenGrants, 1, "only the character currency dropped");
    });

    test("a disarmed module leaves AddResource untouched", () => {
        const { api, player } = load();
        api.arm({ enabled: false });

        player.AddResource(1, 0, { type: BASE_ACTOR, id: 100201, count: 1 });

        equal(player.baseActorPack.dict[100201], 1, "vanilla grant passes");
        equal(api.state().droppedActorGrants, 0, "nothing dropped");
    });
});
