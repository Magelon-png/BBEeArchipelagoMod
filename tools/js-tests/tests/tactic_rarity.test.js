"use strict";

const { suite, test, equal, ok, includes } = require("../lib/harness");
const { createSandbox } = require("../lib/sandbox");

// Discovery 44 / #163: the progressive Tactic Rarity floor. Owner decision 2026-12-07:
// **every selectable card** is raised to the floor. Locked cards, the offer count, the
// card ids and the order are never touched, and the `quality - oldQuality` delta is
// preserved so the QualityPoint economy is unchanged.

const PREFERED_BLESS = 1;

function makeReward(id, quality, options) {
    const opts = options || {};
    return {
        skill: { id: id, quality: quality, oldQuality: typeof opts.oldQuality === "number" ? opts.oldQuality : quality },
        lockType: typeof opts.lock === "number" ? opts.lock : 0
    };
}

function makeModules(options) {
    const opts = options || {};
    const Model = function Model() { };

    Model.prototype.BuildDungeonBlessReward = function (rewards) {
        this.rewardInfo = {
            stageSelectRewards: {
                rewardType: typeof opts.rewardType === "number" ? opts.rewardType : PREFERED_BLESS,
                rewards: rewards
            }
        };
        return "native-offer";
    };

    return {
        "Server/Model/BreedDungeon": { ModelBreedDungeon: Model },
        "Gen/pbdef": { EBreedDungeonStageSelectRewardType: { PreferedBless: PREFERED_BLESS } },
        "GamePlay/Battle/BattleJs": {
            default: { Instance: { BattleClassName: opts.battleClass || "BattleBreed" } }
        }
    };
}

function raritySandbox(options) {
    const opts = options || {};
    const sandbox = createSandbox({ modules: makeModules(opts) });
    sandbox.evaluate("bbee_tactic_rarity.js");
    const api = sandbox.api("tactic_rarity");
    api.arm({
        enabled: opts.armed === false ? false : true,
        scope: "test",
        copies: typeof opts.copies === "number" ? opts.copies : 1,
        floor: typeof opts.floor === "number" ? opts.floor : 2
    });
    return { sandbox, api };
}

function newModel(sandbox) {
    const module = sandbox.context.require("Server/Model/BreedDungeon");
    const Type = module.ModelBreedDungeon;
    return new Type();
}

function qualities(model) {
    return model.rewardInfo.stageSelectRewards.rewards.map((reward) => reward.skill.quality);
}

function oldQualities(model) {
    return model.rewardInfo.stageSelectRewards.rewards.map((reward) => reward.skill.oldQuality);
}

function ids(model) {
    return model.rewardInfo.stageSelectRewards.rewards.map((reward) => reward.skill.id);
}

suite("tactic rarity", () => {
    test("every selectable card is raised to the floor", () => {
        const { sandbox } = raritySandbox({ floor: 2 });
        const model = newModel(sandbox);

        const rewards = [
            makeReward(101, 1),
            makeReward(102, 1, { lock: 2 }),
            makeReward(103, 3)
        ];
        equal(model.BuildDungeonBlessReward(rewards), "native-offer", "native return");
        equal(JSON.stringify(qualities(model)), JSON.stringify([2, 1, 3]), "qualities");
        equal(JSON.stringify(ids(model)), JSON.stringify([101, 102, 103]), "ids unchanged");
    });

    test("a locked card is never raised", () => {
        const { sandbox } = raritySandbox({ floor: 4 });
        const model = newModel(sandbox);
        model.BuildDungeonBlessReward([makeReward(201, 1, { lock: 2 })]);

        equal(qualities(model)[0], 1, "locked quality");
        equal(sandbox.api("tactic_rarity").state().skippedNoSelectable, 1, "no-selectable");
    });

    test("the quality - oldQuality delta is preserved", () => {
        const { sandbox } = raritySandbox({ floor: 4 });
        const model = newModel(sandbox);
        model.BuildDungeonBlessReward([makeReward(301, 2, { oldQuality: 1 })]);

        equal(qualities(model)[0], 4, "quality");
        equal(oldQualities(model)[0], 3, "oldQuality keeps the delta");
    });

    test("an offer already at the floor is untouched", () => {
        const { sandbox } = raritySandbox({ floor: 2 });
        const model = newModel(sandbox);
        model.BuildDungeonBlessReward([makeReward(401, 2), makeReward(402, 3)]);

        equal(JSON.stringify(qualities(model)), JSON.stringify([2, 3]), "qualities");
        equal(sandbox.api("tactic_rarity").state().skippedAlready, 1, "already-at-floor");
    });

    test("zero copies is inert", () => {
        const { sandbox } = raritySandbox({ copies: 0, floor: 1 });
        const model = newModel(sandbox);
        model.BuildDungeonBlessReward([makeReward(501, 1)]);

        equal(qualities(model)[0], 1, "quality");
        equal(sandbox.api("tactic_rarity").state().skippedInert, 1, "inert");
    });

    test("an upgrade offer type is never touched", () => {
        const { sandbox } = raritySandbox({ floor: 4, rewardType: 6 });
        const model = newModel(sandbox);
        model.BuildDungeonBlessReward([makeReward(601, 1)]);

        equal(qualities(model)[0], 1, "upgrade quality");
        equal(sandbox.api("tactic_rarity").state().skippedWrongType, 1, "wrong-type");
    });

    test("a non-Breed battle class is skipped", () => {
        const { sandbox } = raritySandbox({ floor: 4, battleClass: "BattleCoopBreed" });
        const model = newModel(sandbox);
        model.BuildDungeonBlessReward([makeReward(701, 1)]);

        equal(qualities(model)[0], 1, "co-op quality");
        equal(sandbox.api("tactic_rarity").state().skippedNotBreed, 1, "not-breed");
    });

    test("a disarmed module never raises", () => {
        const { sandbox } = raritySandbox({ floor: 4, armed: false });
        const model = newModel(sandbox);
        model.BuildDungeonBlessReward([makeReward(801, 1)]);

        equal(qualities(model)[0], 1, "disarmed quality");
        equal(sandbox.api("tactic_rarity").state().raisedCards, 0, "raised cards");
    });

    test("a re-render of the same offer does not raise twice", () => {
        const { sandbox, api } = raritySandbox({ floor: 3 });
        const model = newModel(sandbox);
        const rewards = [makeReward(901, 1)];

        model.BuildDungeonBlessReward(rewards);
        equal(qualities(model)[0], 3, "first raise");
        const raisedAfterFirst = api.state().raisedCards;

        // A re-render rebuilds the rewardInfo from the already-raised array.
        model.BuildDungeonBlessReward(model.rewardInfo.stageSelectRewards.rewards);
        equal(qualities(model)[0], 3, "second render");
        equal(api.state().raisedCards, raisedAfterFirst, "no second raise");
        equal(api.state().skippedAlready, 1, "already-at-floor recorded");
    });

    test("a reroll builds a fresh offer that raises again", () => {
        // The already-at-floor guard matches the SAME offer; a reroll is a fresh array
        // with fresh ids and must be evaluated and raised independently.
        const { sandbox, api } = raritySandbox({ floor: 3 });
        const model = newModel(sandbox);

        model.BuildDungeonBlessReward([makeReward(1101, 1), makeReward(1102, 2)]);
        equal(JSON.stringify(qualities(model)), JSON.stringify([3, 3]), "first offer raised");
        const raisedAfterFirst = api.state().raisedCards;

        model.BuildDungeonBlessReward([makeReward(1201, 1), makeReward(1202, 1)]);
        equal(JSON.stringify(qualities(model)), JSON.stringify([3, 3]), "the reroll raises again");
        equal(api.state().raisedCards, raisedAfterFirst + 2, "both reroll cards raised");
        equal(api.state().raisedOffers, 2, "two raised offers");
    });

    test("state reports floor, copies and the last offer", () => {
        const { sandbox } = raritySandbox({ copies: 2, floor: 3 });
        const model = newModel(sandbox);
        model.BuildDungeonBlessReward([makeReward(1001, 1), makeReward(1002, 4)]);

        const state = sandbox.api("tactic_rarity").state();
        equal(state.ok, true, "ok");
        equal(state.floor, 3, "floor");
        equal(state.copies, 2, "copies");
        equal(state.raisedCards, 1, "raised cards");
        equal(state.raisedOffers, 1, "raised offers");
        includes(state.last, "before:[1,4]", "last before");
        includes(state.last, "after:[3,4]", "last after");
        equal(state.errors, 0, "errors");
    });

    test("an empty offer is reported, not raised", () => {
        const { sandbox } = raritySandbox({ floor: 2 });
        const model = newModel(sandbox);
        model.BuildDungeonBlessReward([]);

        equal(sandbox.api("tactic_rarity").state().skippedNoOffer, 1, "no-offer");
        ok(model.rewardInfo.stageSelectRewards, "native offer kept");
    });
});
