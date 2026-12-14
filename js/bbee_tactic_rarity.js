// @version 1
// bbee_tactic_rarity.js — progressive guaranteed tactic rarity (#163).
//
// Discovery 44 owns this contract. Every received Tactic Rarity copy raises the
// guaranteed tactic rarity floor by one tier: `floor = min(4, copies + 1)`, so 0 copies is
// inert (every offer already satisfies quality 1) and 3 copies guarantee quality 4.
//
// Seam: a postfix wrap of `ModelBreedDungeon.prototype.BuildDungeonBlessReward`. That is
// the single final assignment of the built, sorted, locked `PreferedBless` offer, and the
// local JS server model is the authority (the server validates only the index and the lock
// type, then applies `rewards[index].skill` verbatim). A client-side raise would desync
// `blessSelect`; this wrapper mutates the server model before the response serialises.
//
// Semantics (owner decision 2026-12-07): **every selectable card** is raised to the floor.
// The native offer count, ids, order, series restrictions, `BlessSelectLimit` locks and
// `BlessConf.invalid` filtering are untouched. A card's `quality - oldQuality` delta is
// preserved so the `QualityPoint` refund/payment stays exactly vanilla, and `oldQuality`
// is lowered with it so the card does not render a phantom "upgrade" arrow.
//
// The wrapper never grants a tactic, never writes `blessSelect`, never changes the
// collection count and never fires a threshold check. It is inert while disarmed and
// always returns the native result.

"use strict";

(function (ap) {
    if (!ap || typeof ap.register !== "function") {
        return;
    }

    if (typeof ap.getModule === "function" && ap.getModule("tactic_rarity")) {
        return;
    }

    ap.register("tactic_rarity", function (runtime) {
        var MAX_FLOOR = 4;

        var state = {
            version: "1",
            armed: false,
            scope: "",
            copies: 0,
            floor: 1,
            patched: false,
            patches: {
                buildReward: false
            },
            offers: 0,
            raisedOffers: 0,
            raisedCards: 0,
            skippedAlready: 0,
            skippedNoSelectable: 0,
            skippedNotBreed: 0,
            skippedNoOffer: 0,
            skippedWrongType: 0,
            skippedInert: 0,
            last: "",
            lastAction: "idle",
            errors: 0,
            lastError: ""
        };

        var bridgeType = null;
        var bridgeFailedAt = 0;

        // ------------------------------------------------------------ helpers

        function tryRequire(name) {
            try {
                return require(name);
            } catch (error) {
                return null;
            }
        }

        function unwrap(module) {
            return module && module.default ? module.default : module;
        }

        function asInt(value, fallback) {
            return typeof value === "number" && isFinite(value) ? value | 0 : fallback;
        }

        function errorText(error) {
            try {
                return String((error && (error.stack || error.message)) || error || "unknown");
            } catch (ignored) {
                return "unknown";
            }
        }

        function bridge() {
            if (bridgeType) {
                return bridgeType;
            }

            var now = Date.now();
            if (bridgeFailedAt && now - bridgeFailedAt < 5000) {
                return null;
            }

            try {
                var csharp = tryRequire("csharp");
                var root = csharp && csharp.BbEeArchipelagoMod;
                var type = root && root.Runtime && root.Runtime.ApJsBridgeResult;
                if (type) {
                    bridgeType = type;
                    bridgeFailedAt = 0;
                    return type;
                }
            } catch (error) {
                // The injected type may not be visible; keep working silently.
            }

            bridgeFailedAt = now;
            return null;
        }

        function log(level, message) {
            var text = "[TacticRarity] " + String(message || "");
            var target = bridge();
            if (target && typeof target.Log === "function") {
                try {
                    target.Log(level, text);
                    return;
                } catch (ignored) {
                }
            }

            try {
                console.log(text);
            } catch (ignored) {
            }
        }

        function recordError(where, error) {
            state.errors += 1;
            state.lastError = where + ": " + errorText(error);
            log("error", state.lastError);
        }

        // ------------------------------------------------------------ game modules

        function modelClass() {
            var module = tryRequire("Server/Model/BreedDungeon");
            return module && (module.ModelBreedDungeon
                || (module.default && module.default.ModelBreedDungeon));
        }

        function battleJsClass() {
            return unwrap(tryRequire("GamePlay/Battle/BattleJs"));
        }

        function battleClassNow() {
            try {
                var BattleJs = battleJsClass();
                return BattleJs && BattleJs.Instance
                    ? String(BattleJs.Instance.BattleClassName || "")
                    : "";
            } catch (error) {
                return "";
            }
        }

        function pbdef() {
            var module = tryRequire("Gen/pbdef");
            return module && (module.default ? module.default : module);
        }

        // ------------------------------------------------------------ floor

        function floorOf(copies) {
            var clamped = Math.max(0, Math.min(3, asInt(copies, 0)));
            return Math.min(MAX_FLOOR, clamped + 1);
        }

        function skip(reason) {
            switch (reason) {
                case "already-at-floor":
                    state.skippedAlready += 1;
                    break;
                case "no-selectable":
                    state.skippedNoSelectable += 1;
                    break;
                case "not-breed":
                    state.skippedNotBreed += 1;
                    break;
                case "no-offer":
                    state.skippedNoOffer += 1;
                    break;
                case "wrong-type":
                    state.skippedWrongType += 1;
                    break;
                default:
                    state.skippedInert += 1;
                    break;
            }

            state.lastAction = "skipped " + reason;
        }

        function raiseOffer(model) {
            if (!state.armed) {
                return;
            }

            var className = battleClassNow();
            if (className && className !== "BattleBreed") {
                skip("not-breed");
                return;
            }

            var defs = pbdef();
            var prefered = defs && defs.EBreedDungeonStageSelectRewardType
                ? asInt(defs.EBreedDungeonStageSelectRewardType.PreferedBless, 1)
                : 1;

            var rewardInfo = model && model.rewardInfo ? model.rewardInfo : null;
            var items = rewardInfo ? rewardInfo.stageSelectRewards : null;
            if (!items || !items.rewards || items.rewards.length === 0) {
                skip("no-offer");
                return;
            }

            if (asInt(items.rewardType, 0) !== prefered) {
                skip("wrong-type");
                return;
            }

            state.offers += 1;

            if (state.floor <= 1) {
                skip("inert");
                return;
            }

            var selectable = 0;
            var below = [];
            var before = [];

            for (var index = 0; index < items.rewards.length; index++) {
                var reward = items.rewards[index];
                var skill = reward ? reward.skill : null;
                var id = skill ? asInt(skill.id, 0) : 0;
                var locked = asInt(reward ? reward.lockType : 0, 0) !== 0;
                var quality = skill ? asInt(skill.quality, 0) : 0;
                before.push(String(quality));

                if (skill && id > 0 && !locked) {
                    selectable += 1;
                    if (quality < state.floor) {
                        below.push({ skill: skill, quality: quality });
                    }
                }
            }

            if (selectable === 0) {
                skip("no-selectable");
                return;
            }

            if (below.length === 0) {
                skip("already-at-floor");
                return;
            }

            var lastId = 0;
            for (var cardIndex = 0; cardIndex < below.length; cardIndex++) {
                var card = below[cardIndex];
                var delta = card.quality - asInt(card.skill.oldQuality, card.quality);
                if (delta < 0) {
                    delta = 0;
                }

                card.skill.quality = state.floor;
                card.skill.oldQuality = Math.max(0, state.floor - delta);
                lastId = asInt(card.skill.id, 0);
                state.raisedCards += 1;

                log("info", "tactic rarity floor=" + String(state.floor) +
                    " raised id=" + String(lastId) +
                    " quality " + String(card.quality) + "->" + String(state.floor) +
                    " oldQuality " + String(card.quality - delta) +
                    "->" + String(card.skill.oldQuality));
            }

            var after = [];
            for (var afterIndex = 0; afterIndex < items.rewards.length; afterIndex++) {
                var afterReward = items.rewards[afterIndex];
                after.push(String(afterReward && afterReward.skill
                    ? asInt(afterReward.skill.quality, 0)
                    : 0));
            }

            state.raisedOffers += 1;
            state.last = "floor:" + String(state.floor) +
                " cards:" + String(below.length) +
                " before:[" + before.join(",") + "]" +
                " after:[" + after.join(",") + "]" +
                " lastId:" + String(lastId);
            state.lastAction = "raised " + String(below.length) + " card(s) to " +
                String(state.floor);
        }

        // ------------------------------------------------------------ patches

        function wrapMethod(owner, name, marker, makeWrapper) {
            if (!owner || typeof owner[name] !== "function") {
                return false;
            }

            if (owner[name][marker]) {
                return true;
            }

            var original = owner[name];
            owner[name] = makeWrapper(original);
            owner[name][marker] = true;
            return true;
        }

        function installPatchesImpl() {
            var Model = modelClass();

            state.patches.buildReward = wrapMethod(
                Model && Model.prototype,
                "BuildDungeonBlessReward",
                "__bbeeTacticRarityBuild",
                function (original) {
                    return function () {
                        var result = original.apply(this, arguments);

                        try {
                            raiseOffer(this);
                        } catch (error) {
                            recordError("tacticrarity.build", error);
                        }

                        return result;
                    };
                });

            state.patched = state.patches.buildReward;
            return state.patched;
        }

        function installPatches() {
            try {
                return installPatchesImpl();
            } catch (error) {
                state.patched = false;
                recordError("tacticrarity.patches", error);
                return false;
            }
        }

        function patchesStillInstalled() {
            var Model = modelClass();
            return !!(Model
                && Model.prototype
                && Model.prototype.BuildDungeonBlessReward
                && Model.prototype.BuildDungeonBlessReward.__bbeeTacticRarityBuild);
        }

        function patchParts() {
            return state.patches.buildReward ? "buildDungeonReward" : "none";
        }

        // ------------------------------------------------------------ public API

        function applyArm(args) {
            state.armed = !!(args && args.enabled);
            state.scope = args && args.scope ? String(args.scope) : "";
            state.copies = Math.max(0, Math.min(3, asInt(args && args.copies, 0)));
            var requested = asInt(args && args.floor, floorOf(state.copies));
            state.floor = Math.max(1, Math.min(MAX_FLOOR, requested));

            var patched = installPatches();
            state.lastAction = state.armed
                ? "armed floor=" + String(state.floor) +
                  " copies=" + String(state.copies) + " patched=" + String(patched)
                : "disarmed";
            log("info", state.lastAction);

            return {
                ok: true,
                armed: state.armed,
                patched: patched,
                patchParts: patchParts(),
                copies: state.copies,
                floor: state.floor
            };
        }

        function snapshot() {
            if (state.armed && (!state.patched || !patchesStillInstalled())) {
                try {
                    installPatches();
                } catch (error) {
                    recordError("tacticrarity.install", error);
                }
            }

            return {
                ok: true,
                version: state.version,
                armed: state.armed,
                patched: state.patched,
                patchParts: patchParts(),
                copies: state.copies,
                floor: state.floor,
                offers: state.offers,
                raisedOffers: state.raisedOffers,
                raisedCards: state.raisedCards,
                skippedAlready: state.skippedAlready,
                skippedNoSelectable: state.skippedNoSelectable,
                skippedNotBreed: state.skippedNotBreed,
                skippedNoOffer: state.skippedNoOffer,
                skippedWrongType: state.skippedWrongType,
                skippedInert: state.skippedInert,
                last: state.last,
                lastAction: state.lastAction,
                errors: state.errors,
                lastError: state.lastError
            };
        }

        try {
            installPatches();
        } catch (error) {
            recordError("tacticrarity.install", error);
        }

        return {
            arm: applyArm,
            apply: applyArm,
            state: snapshot
        };
    });
})(globalThis.bbee && globalThis.bbee.ap);
