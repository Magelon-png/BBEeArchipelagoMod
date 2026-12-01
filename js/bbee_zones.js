// @version 1
// bbee_zones.js — V1 zone completion checks (#81) and the shared zone-access gate (#78).
//
// Observer (#81): wraps the three documented completion seams (`RequestFinishStageData`,
// `RequestSelectBlessReward`, `RequestEnterNextPhase`) plus `FinishPhase`, observes
// `curPhaseInfo.finished` and pushes one `Zone` event per `(actorId, phaseIndex)`. The
// 1 Hz `state` call is the same emit function, so a missed wrapper is recovered without a
// second source of truth. It never changes a return value.
//
// Gate (#78/#140): the item ledger owns the Progressive Zone Access copy count (pushed by
// C# through `zones.arm` as the derived unlocked zone set). Zone 1 is always free; zones
// 2..6 unlock in order as copy 1..5 arrive, because the C# side expands the copy count to
// zones 2..count+1. A locked transition sends the finished zone's check first, shows a native message
// (C# renders `toast.zone_locked` from the `Zone` event) and calls
// `BattleBreedRun.Quit(LoseQuit)` instead of entering the locked phase. A restored run
// whose current zone is locked is forced out at the next `breedStageInit`. Nothing here
// touches the save or grants a clear.

"use strict";

(function (ap) {
    if (!ap || typeof ap.register !== "function") {
        return;
    }

    if (typeof ap.getModule === "function" && ap.getModule("zones")) {
        return;
    }

    ap.register("zones", function (runtime) {
        var ZONE_FIRST = 1;
        var ZONE_LAST = 6;
        var MAX_COMPLETIONS = 24;

        var state = {
            version: "1",
            armed: false,
            zones: {},
            patched: false,
            patches: {
                finishStage: false,
                reward: false,
                enterPhase: false,
                finishPhase: false,
                stageInit: false
            },
            currentActor: 0,
            dungeonId: 0,
            currentPhase: 0,
            phaseIndex: 0,
            theme: 0,
            maxPhase: 0,
            phaseFinished: false,
            battleClass: "",
            emitted: {},
            emittedCount: 0,
            completed: [],
            forcedLosses: 0,
            lastForcedZone: 0,
            lastForcedFrom: 0,
            lastForcedSource: "",
            lastLossRunSeq: 0,
            runSeq: 0,
            lossPending: false,
            errors: 0,
            lastError: "",
            lastAction: "",
            lastLogKey: "",
            lastLogAt: 0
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
            if (typeof value === "number" && isFinite(value))
                return value | 0;
            if (typeof value === "string") {
                var parsed = parseInt(value, 10);
                return isFinite(parsed) ? parsed | 0 : fallback;
            }
            return fallback;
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
                // The injected type may not be visible yet; C# still reads `state`.
            }

            bridgeFailedAt = now;
            return null;
        }

        function log(level, message) {
            var text = "[Zones] " + String(message || "");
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

        function emitEvent(message, key, json) {
            if (!runtime || typeof runtime.push !== "function") {
                return false;
            }

            try {
                runtime.push("Zone", message, key, JSON.stringify(json));
                return true;
            } catch (error) {
                recordError("zones.push", error);
                return false;
            }
        }

        // ------------------------------------------------------------ game modules

        function breedRunClass() {
            return unwrap(tryRequire("GamePlay/BattleBreedRun/BattleBreedRun"));
        }

        function breedRunUtil() {
            var module = tryRequire("GamePlay/BattleBreedRun/BattleBreedRunUtil");
            if (!module) {
                return null;
            }

            return module.BattleBreedRunUtil
                || (module.default && module.default.BattleBreedRunUtil)
                || null;
        }

        function breedRunBaseModule() {
            return tryRequire("GamePlay/BattleBreedRun/BattleBreedRunBase");
        }

        function quitModes() {
            var module = breedRunBaseModule();
            return module && module.BattleBreedRunQuitMode ? module.BattleBreedRunQuitMode : null;
        }

        function battleBreedClass() {
            var direct = unwrap(tryRequire("GamePlay/Battle/BattleBreed"));
            if (direct) {
                return direct;
            }

            // The battle module can be registered late; the active instance's
            // constructor is the same BattleBreed class once a Breed battle exists.
            try {
                var BattleJs = battleJsClass();
                var instance = BattleJs && BattleJs.Instance;
                if (instance && String(instance.BattleClassName || "") === "BattleBreed") {
                    return instance.constructor || null;
                }
                return null;
            } catch (error) {
                return null;
            }
        }

        function battleJsClass() {
            return unwrap(tryRequire("GamePlay/Battle/BattleJs"));
        }

        function xlsx() {
            var module = tryRequire("Gen/Xlsx");
            if (!module) {
                return null;
            }
            // Gen/Xlsx exports the table namespace as `Xlsx`; the module root has every
            // table undefined (the #77 runtime finding).
            return module.Xlsx
                || (module.default && module.default.Xlsx)
                || module.default
                || null;
        }

        function maxPhaseOf(dungeonId) {
            var X = xlsx();
            var conf = X && X.BreedDungeonConf;
            if (!conf || typeof conf.Get !== "function" || dungeonId <= 0) {
                return 0;
            }

            try {
                var row = conf.Get(dungeonId);
                return row ? asInt(row.maxPhase, 0) : 0;
            } catch (error) {
                return 0;
            }
        }

        // ------------------------------------------------------------ run facts

        function individualRun() {
            var B = breedRunClass();
            if (!B) {
                return null;
            }

            var run = B.SilentInstance;
            if (!run) {
                return null;
            }

            var className = "";
            try {
                var BattleJs = battleJsClass();
                className = BattleJs && BattleJs.Instance
                    ? String(BattleJs.Instance.BattleClassName || "")
                    : "";
            } catch (error) {
                className = "";
            }

            // Co-op and Team have their own run classes; the individual singleton plus
            // the battle dispatch key exclude them even if a base singleton leaks.
            if (className && className !== "BattleBreed") {
                return null;
            }

            return run;
        }

        function runFacts(run) {
            var phase = run && run.curPhaseInfo ? run.curPhaseInfo : null;
            var currentPhase = asInt(run && run.currentPhase, 0);
            var dungeonId = asInt(run && run.dungeonId, 0);

            return {
                actorId: asInt(run && run.actorId, 0),
                dungeonId: dungeonId,
                currentPhase: currentPhase,
                phaseIndex: phase ? asInt(phase.phaseIndex, currentPhase) : currentPhase,
                theme: phase ? asInt(phase.theme, 0) : 0,
                finished: !!(phase && phase.finished),
                maxPhase: maxPhaseOf(dungeonId)
            };
        }

        function updateRun(facts) {
            if (!facts) {
                return;
            }

            state.currentActor = facts.actorId;
            state.dungeonId = facts.dungeonId;
            state.currentPhase = facts.currentPhase;
            state.phaseIndex = facts.phaseIndex;
            state.theme = facts.theme;
            state.maxPhase = facts.maxPhase;
            state.phaseFinished = facts.finished;

            try {
                var BattleJs = battleJsClass();
                state.battleClass = BattleJs && BattleJs.Instance
                    ? String(BattleJs.Instance.BattleClassName || "")
                    : "";
            } catch (error) {
                state.battleClass = "";
            }
        }

        function runSeqOf(run) {
            if (!run.__bbeeZoneRunSeq) {
                state.runSeq += 1;
                run.__bbeeZoneRunSeq = state.runSeq;
            }
            return run.__bbeeZoneRunSeq;
        }

        // ------------------------------------------------------------ observer (#81)

        function emitFinished(facts, source) {
            if (!state.armed || !facts)
                return false;
            if (facts.actorId <= 0 || !facts.finished)
                return false;
            if (facts.phaseIndex < ZONE_FIRST || facts.phaseIndex > ZONE_LAST)
                return false;

            var key = String(facts.actorId) + ":" + String(facts.phaseIndex);
            if (state.emitted[key])
                return false;

            state.emitted[key] = true;
            state.emittedCount += 1;

            var completion = {
                actorId: facts.actorId,
                phaseIndex: facts.phaseIndex,
                theme: facts.theme,
                dungeonId: facts.dungeonId,
                maxPhase: facts.maxPhase,
                source: source || "edge"
            };

            state.completed.push(completion);
            if (state.completed.length > MAX_COMPLETIONS)
                state.completed.shift();

            state.lastAction = "zone " + facts.phaseIndex + " completed (actor " +
                facts.actorId + ", source " + completion.source + ")";

            emitEvent(
                "zone " + facts.phaseIndex + " completed (actor " + facts.actorId + ")",
                "zone-complete:" + key,
                {
                    outcome: "completed",
                    actorId: facts.actorId,
                    phaseIndex: facts.phaseIndex,
                    theme: facts.theme,
                    dungeonId: facts.dungeonId,
                    maxPhase: facts.maxPhase,
                    source: completion.source
                });

            log("info", state.lastAction);
            return true;
        }

        function observeRun(source) {
            var run = individualRun();
            if (!run) {
                return null;
            }

            var facts = runFacts(run);
            updateRun(facts);
            emitFinished(facts, source);
            return { run: run, facts: facts };
        }

        function pollPhase() {
            observeRun("poll");
        }

        // ------------------------------------------------------------ diagnostics

        function finishCurrentRoom() {
            var B = breedRunClass();
            var run = B && (B.SilentInstance || B.Instance);
            if (!run) {
                return { ok: false, reason: "no individual Breed run" };
            }

            if (!run.currentRoom) {
                return { ok: false, reason: "the run has no current room" };
            }

            if (run.currentRoom.finished) {
                return { ok: false, reason: "the current room is already finished" };
            }

            try {
                var result = run.FinishStage();
                if (result && typeof result.then === "function") {
                    result.then(function () {
                        log("info", "room-finish probe completed");
                    }, function (error) {
                        recordError("zones.finishRoom", error);
                    });
                }
                return { ok: true, started: true };
            } catch (error) {
                recordError("zones.finishRoom", error);
                return { ok: false, reason: errorText(error) };
            }
        }

        // ------------------------------------------------------------ access gate (#78)

        function isUnlocked(zone) {
            if (zone <= ZONE_FIRST) {
                return true;
            }
            if (zone < ZONE_FIRST || zone > ZONE_LAST) {
                return false;
            }
            return state.zones[String(zone)] === true;
        }

        function transitionTarget(facts) {
            if (!state.armed || !facts)
                return { decision: "allow" };
            if (!facts.finished)
                return { decision: "allow" };
            if (facts.actorId <= 0 || facts.currentPhase <= 0 || facts.maxPhase <= 0)
                return { decision: "allow" };
            if (facts.currentPhase >= facts.maxPhase)
                return { decision: "clear" };

            var nextZone = facts.currentPhase + 1;
            return isUnlocked(nextZone)
                ? { decision: "allow" }
                : { decision: "locked", zone: nextZone };
        }

        function notifyLocked(facts, lockedZone, source) {
            state.lastForcedZone = lockedZone;
            state.lastForcedFrom = facts.currentPhase;
            state.lastForcedSource = source || "unknown";
            state.lastAction = "forced loss: zone " + lockedZone + " locked (from " +
                facts.currentPhase + ", source " + state.lastForcedSource + ")";

            emitEvent(
                "zone " + lockedZone + " locked (from " + facts.currentPhase + ")",
                "zone-locked:" + lockedZone + ":" + state.lastForcedSource,
                {
                    outcome: "forced-loss",
                    zone: lockedZone,
                    from: facts.currentPhase,
                    actorId: facts.actorId,
                    dungeonId: facts.dungeonId,
                    maxPhase: facts.maxPhase,
                    source: state.lastForcedSource
                });

            log("warn", state.lastAction);
        }

        function forceLoss(run, facts, lockedZone, source) {
            if (!state.armed || !run || !facts) {
                return false;
            }

            var seq = runSeqOf(run);
            if (state.lastLossRunSeq === seq) {
                return true;
            }

            var B = breedRunClass();
            var modes = quitModes();
            if (!B || !modes) {
                recordError("zones.forceLoss", "the Breed run class or quit modes are unavailable");
                return false;
            }

            state.lastLossRunSeq = seq;
            state.lossPending = true;
            state.forcedLosses += 1;
            notifyLocked(facts, lockedZone, source);

            try {
                var result = B.Quit(modes.LoseQuit);
                if (result && typeof result.then === "function") {
                    result.then(function () {
                        state.lossPending = false;
                    }, function (error) {
                        state.lossPending = false;
                        recordError("zones.quit", error);
                    });
                } else {
                    state.lossPending = false;
                }
            } catch (error) {
                state.lossPending = false;
                recordError("zones.quit", error);
            }

            return true;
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

        function installPatches() {
            try {
                return installPatchesImpl();
            } catch (error) {
                state.patched = false;
                recordError("zones.patches", error);
                return false;
            }
        }

        function installPatchesImpl() {
            var B = breedRunClass();
            var proto = B && B.prototype;
            var U = breedRunUtil();
            var BattleBreed = battleBreedClass();

            // -- observer: room finish (finished may flip for a no-reward phase).
            state.patches.finishStage = wrapMethod(
                proto,
                "RequestFinishStageData",
                "__bbeeZonesFinishStage",
                function (original) {
                    return async function () {
                        var result = await original.apply(this, arguments);
                        observeRun("finishStage");
                        return result;
                    };
                });

            // -- observer: bless/reward selection (finished flips for reward phases).
            state.patches.reward = wrapMethod(
                U,
                "RequestSelectBlessReward",
                "__bbeeZonesReward",
                function (original) {
                    return async function () {
                        var result = await original.apply(this, arguments);
                        observeRun("reward");
                        return result;
                    };
                });

            // -- observer + gate: next phase. Emit the finished phase before the call
            // (the next-phase response scrubs the previous phase object) and before any
            // forced loss, so the finished zone's check is queued first.
            state.patches.enterPhase = wrapMethod(
                U,
                "RequestEnterNextPhase",
                "__bbeeZonesEnterPhase",
                function (original) {
                    return async function () {
                        var observed = observeRun("enterPhase");
                        if (observed) {
                            var target = transitionTarget(observed.facts);
                            if (target.decision === "locked") {
                                forceLoss(observed.run, observed.facts, target.zone, "enterPhase");
                                // Callers treat a truthy result as "quit/error" and stop.
                                return true;
                            }
                        }

                        var result = await original.apply(this, arguments);
                        observeRun("enterPhaseConfirm");
                        return result;
                    };
                });

            // -- observer + gate: phase finished. Final phase is a vanilla clear.
            state.patches.finishPhase = wrapMethod(
                B,
                "FinishPhase",
                "__bbeeZonesFinishPhase",
                function (original) {
                    return async function () {
                        var observed = observeRun("finishPhase");
                        if (observed) {
                            var target = transitionTarget(observed.facts);
                            if (target.decision === "locked") {
                                forceLoss(observed.run, observed.facts, target.zone, "finishPhase");
                                // Skip the vanilla virtual stage / next-phase setup.
                                return;
                            }
                        }

                        return original.apply(this, arguments);
                    };
                });

            // -- restore gate: a room is starting. Zone 1 is free; a restored run in a
            // locked zone ends with the same loss before the fight matters.
            state.patches.stageInit = wrapMethod(
                BattleBreed && BattleBreed.prototype,
                "breedStageInit",
                "__bbeeZonesStageInit",
                function (original) {
                    return function () {
                        var result = original.apply(this, arguments);
                        var observed = observeRun("stageInit");
                        if (observed
                            && observed.facts.currentPhase >= 2
                            && !isUnlocked(observed.facts.currentPhase)) {
                            forceLoss(
                                observed.run,
                                observed.facts,
                                observed.facts.currentPhase,
                                "stageInit");
                        }
                        return result;
                    };
                });

            state.patched = state.patches.finishStage
                && state.patches.reward
                && state.patches.enterPhase
                && state.patches.finishPhase
                && state.patches.stageInit;
            return state.patched;
        }

        function patchesStillInstalled() {
            var B = breedRunClass();
            var proto = B && B.prototype;
            var U = breedRunUtil();
            var BattleBreed = battleBreedClass();

            return !!(proto
                && proto.RequestFinishStageData
                && proto.RequestFinishStageData.__bbeeZonesFinishStage
                && U
                && U.RequestSelectBlessReward
                && U.RequestSelectBlessReward.__bbeeZonesReward
                && U.RequestEnterNextPhase
                && U.RequestEnterNextPhase.__bbeeZonesEnterPhase
                && B
                && B.FinishPhase
                && B.FinishPhase.__bbeeZonesFinishPhase
                && BattleBreed
                && BattleBreed.prototype
                && BattleBreed.prototype.breedStageInit
                && BattleBreed.prototype.breedStageInit.__bbeeZonesStageInit);
        }

        function patchParts() {
            var parts = [];
            if (state.patches.finishStage)
                parts.push("finishStage");
            if (state.patches.reward)
                parts.push("reward");
            if (state.patches.enterPhase)
                parts.push("enterPhase");
            if (state.patches.finishPhase)
                parts.push("finishPhase");
            if (state.patches.stageInit)
                parts.push("stageInit");
            return parts.length > 0 ? parts.join(",") : "none";
        }

        // ------------------------------------------------------------ public API

        function applyZones(args) {
            state.armed = !!(args && args.enabled);
            state.zones = {};
            state.emitted = {};
            state.emittedCount = 0;
            state.completed = [];
            state.lastLossRunSeq = 0;
            state.lossPending = false;

            var zones = args && Array.isArray(args.zones) ? args.zones : [];
            var ordered = [];
            for (var index = 0; index < zones.length; index++) {
                var zone = asInt(zones[index], 0);
                if (zone < 2 || zone > ZONE_LAST)
                    continue;
                if (state.zones[String(zone)])
                    continue;
                state.zones[String(zone)] = true;
                ordered.push(zone);
            }
            ordered.sort(function (left, right) { return left - right; });

            var patched = installPatches();
            state.lastAction = state.armed
                ? "armed zones=[" + ordered.join(",") + "]"
                : "disarmed";
            log("info", state.lastAction);

            return {
                ok: true,
                armed: state.armed,
                patched: patched,
                patchParts: patchParts(),
                zones: ordered
            };
        }

        function snapshot() {
            // Game modules can load after the first arm; re-run the idempotent
            // installer so a late `BattleBreedRun`/`BattleBreed` is still wrapped.
            if (state.armed && (!state.patched || !patchesStillInstalled())) {
                try {
                    installPatches();
                } catch (error) {
                    recordError("zones.install", error);
                }
            }

            if (state.armed) {
                try {
                    pollPhase();
                } catch (error) {
                    recordError("zones.poll", error);
                }
            }

            return {
                ok: true,
                version: state.version,
                armed: state.armed,
                patched: state.patched,
                patchParts: patchParts(),
                zones: Object.keys(state.zones)
                    .map(function (value) { return asInt(value, 0); })
                    .sort(function (left, right) { return left - right; }),
                currentActor: state.currentActor,
                dungeonId: state.dungeonId,
                currentPhase: state.currentPhase,
                phaseIndex: state.phaseIndex,
                theme: state.theme,
                maxPhase: state.maxPhase,
                phaseFinished: state.phaseFinished,
                battleClass: state.battleClass,
                emitted: state.emittedCount,
                completed: state.completed.slice(0),
                forcedLosses: state.forcedLosses,
                lastForcedZone: state.lastForcedZone,
                lastForcedFrom: state.lastForcedFrom,
                lastForcedSource: state.lastForcedSource,
                lossPending: state.lossPending,
                errors: state.errors,
                lastError: state.lastError,
                lastAction: state.lastAction
            };
        }

        try {
            installPatches();
        } catch (error) {
            recordError("zones.install", error);
        }

        return {
            arm: applyZones,
            apply: applyZones,
            state: snapshot,
            finishRoom: finishCurrentRoom
        };
    });
})(globalThis.bbee && globalThis.bbee.ap);
