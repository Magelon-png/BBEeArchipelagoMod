// @version 4
// bbee_bosses.js — V1 boss completion checks (#82), the #146 sibling credit, the #154
// combined zone-3 boss credit and the #152 Extreme→Advanced crystal credit.
//
// A boss is a room, not an enemy. The observer wraps the two documented room-finish
// seams (`RequestFinishStageData`, `RequestSelectBlessReward`) and, after the call
// settles, scans the current phase's finished rooms. A room counts when it is finished,
// its roomType is Boss (6) or FinalBoss (21), and its `stageIdx` resolves to a V1 BossId
// through `SceneStageBase.Get` (following `RelatedSceneName`, never parseInt).
//
// The armed whitelists come from C# (`bosses.arm`): the three shared zone-5/6 bosses
// (`bbee_boss_<BossId>`), the eight zone 1–4 bosses
// (`bbee_<actorId>_zoneboss_<BossId>`) and the combined bosses. A zone boss only counts in
// its own zone. A combined boss (the zone-3 Gearhulk) has no location of its own; it emits
// a `bbee_<actorId>_combined_<BossId>` event and C# credits the zone's two bosses. The
// observer pushes one `Boss` event per killed location; the 1 Hz `bosses.state` poll runs
// the same emit function so a missed wrapper or a restored run is recovered. It never
// changes a return value. The optional `UpdateDungeonBossRecord` wrapper is a logging-only
// cross-check.
//
// v2 (#146) adds a per-run dedupe and a monotonic kill sequence. The same boss can appear
// in later runs; the C# watcher turns a repeat kill of an already-collected zone boss in
// Advanced/Extreme into the sibling check, and the sequence stops a 1 Hz replay of the
// first kill from being mistaken for a repeat.
//
// v3 (#154) arms the combined zone-3 boss (the Gearhulk) and emits it once per run with the
// same sequence. C# re-validates the boss identity and queues both zone-3 keys.
//
// v4 (#152) hands every Extreme (internal `Expert`) boss defeat observed on the finish edge
// to the mind module, which advances the matching Advanced-mode (internal `Master`) crystal
// task through the native TaskUtil path. The 1 Hz poll is excluded so a restored finished
// boss room cannot credit twice; the per-run boss dedupe is kept for the edge calls.

"use strict";

(function (ap) {
    if (!ap || typeof ap.register !== "function") {
        return;
    }

    if (typeof ap.getModule === "function" && ap.getModule("bosses")) {
        return;
    }

    ap.register("bosses", function (runtime) {
        var BOSS_ROOM = 6;
        var FINAL_BOSS_ROOM = 21;
        var ZONE_FIRST = 1;
        var ZONE_LAST = 4;
        var MAX_COMPLETIONS = 32;
        var MODE_EXPERT = 4;

        var state = {
            version: "4",
            armed: false,
            shared: {},
            zoneBosses: {},
            combined: {},
            patched: false,
            patches: {
                finishStage: false,
                reward: false,
                bossRecord: false
            },
            currentActor: 0,
            dungeonId: 0,
            currentPhase: 0,
            phaseIndex: 0,
            maxPhase: 0,
            modeId: 0,
            runId: "",
            battleClass: "",
            emitted: {},
            emittedCount: 0,
            emittedRunSeq: 0,
            runBosses: {},
            creditRunSeq: 0,
            runCredits: {},
            mindCredits: 0,
            lastMindCredit: "",
            runSeq: 0,
            kills: 0,
            killSeq: 0,
            completed: [],
            lastBoss: null,
            errors: 0,
            lastError: "",
            lastAction: ""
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
            var text = "[Bosses] " + String(message || "");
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
                runtime.push("Boss", message, key, JSON.stringify(json));
                return true;
            } catch (error) {
                recordError("bosses.push", error);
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

        function battleJsClass() {
            return unwrap(tryRequire("GamePlay/Battle/BattleJs"));
        }

        function modelPlayerClass() {
            var module = tryRequire("Server/Model/Player");
            if (!module) {
                return null;
            }

            return module.ModelPlayer
                || (module.default && module.default.ModelPlayer)
                || null;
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

        function bossIdOf(stageIdx) {
            var key = stageIdx == null ? "" : String(stageIdx);
            if (!key) {
                return 0;
            }

            var X = xlsx();
            var table = X && X.SceneStageBase;
            if (!table || typeof table.Get !== "function") {
                return 0;
            }

            try {
                // `stageIdx` is a string stage key (`Stage05/boss_suea`); passing
                // parseInt(stageIdx) resolves nothing (discovery 24 §4.3).
                var row = table.Get(key);
                if (row && row.RelatedSceneName && String(row.RelatedSceneName).length) {
                    row = table.Get(row.RelatedSceneName);
                }

                return row ? asInt(row.BossId, 0) : 0;
            } catch (error) {
                recordError("bosses.bossId", error);
                return 0;
            }
        }

        // ------------------------------------------------------------ run facts

        function battleClassOf() {
            try {
                var BattleJs = battleJsClass();
                return BattleJs && BattleJs.Instance
                    ? String(BattleJs.Instance.BattleClassName || "")
                    : "";
            } catch (error) {
                return "";
            }
        }

        // A run identity the save keeps across a reload, used for diagnostics. The
        // dungeon base info seed is absent in some builds (F1 runId:none); the per-run
        // dedupe therefore uses the run object's sequence, not this value.
        function runIdOf(run) {
            try {
                var baseInfo = run && run.dungeon && run.dungeon.baseInfo;
                var seed = baseInfo && baseInfo.seed;
                if (seed === undefined || seed === null) {
                    return "";
                }
                var text = String(seed);
                return text === "0" ? "" : text;
            } catch (error) {
                return "";
            }
        }

        // A per-run object sequence. A new run is a new BattleBreedRun instance, so its
        // map starts empty even when `baseInfo.seed` is unavailable. This is the same
        // identity the clear watcher uses (#149); the session counter is never reset by
        // `applyBosses`, so a re-arm mid-run keeps the current run's dedupe.
        function runSeqOf(run) {
            if (!run.__bbeeBossesRunSeq) {
                state.runSeq += 1;
                run.__bbeeBossesRunSeq = state.runSeq;
            }
            return run.__bbeeBossesRunSeq;
        }

        function individualRun() {
            var B = breedRunClass();
            if (!B) {
                return null;
            }

            var run = B.SilentInstance;
            if (!run) {
                return null;
            }

            // Co-op and Team have their own run classes; the individual singleton plus
            // the battle dispatch key exclude them even if a base singleton leaks.
            var className = battleClassOf();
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
                maxPhase: maxPhaseOf(dungeonId),
                modeId: asInt(run && run.modeId, 0),
                runId: runIdOf(run),
                runSeq: runSeqOf(run),
                battleClass: battleClassOf()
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
            state.maxPhase = facts.maxPhase;
            state.modeId = facts.modeId;
            state.runId = facts.runId;
            state.battleClass = facts.battleClass;
        }

        // ------------------------------------------------------------ template

        function locationKeyOf(facts, roomType, bossId) {
            if (!state.armed || !facts) {
                return "";
            }

            if (state.shared[String(bossId)]) {
                return "bbee_boss_" + bossId;
            }

            if (roomType !== BOSS_ROOM) {
                return "";
            }

            // A combined boss (zone-3 Gearhulk) emits a per-run/per-actor observer key.
            // It is not an AP location; C# credits both zone bosses from the boss identity.
            var combinedZone = state.combined[String(bossId)];
            if (combinedZone !== undefined && combinedZone !== null) {
                if (asInt(combinedZone, 0) !== facts.phaseIndex) {
                    return "";
                }

                return "bbee_" + facts.actorId + "_combined_" + bossId;
            }

            if (facts.phaseIndex < ZONE_FIRST || facts.phaseIndex > ZONE_LAST) {
                return "";
            }

            var zone = state.zoneBosses[String(bossId)];
            if (zone === undefined || zone === null || asInt(zone, 0) !== facts.phaseIndex) {
                return "";
            }

            return "bbee_" + facts.actorId + "_zoneboss_" + bossId;
        }

        // #152: an Extreme boss defeat also advances the matching Advanced-mode crystal
        // task. The mind module owns the live table resolution and the native
        // TaskUtil.CheckTask call; this module only forwards the boss, mode and run facts.
        // Only the finish edge is used: the 1 Hz poll re-observes a restored finished boss
        // room, which must not credit a second time.
        function creditMind(facts, bossId, stageIdx, roomType, source) {
            if (!state.armed || !facts || facts.modeId !== MODE_EXPERT) {
                return;
            }

            if (source === "poll") {
                return;
            }

            var runSeq = asInt(facts.runSeq, 0);
            if (runSeq !== state.creditRunSeq) {
                state.creditRunSeq = runSeq;
                state.runCredits = {};
            }

            if (state.runCredits[String(bossId)]) {
                return;
            }
            state.runCredits[String(bossId)] = true;

            var mind = typeof ap.getModule === "function" ? ap.getModule("mind") : null;
            if (!mind || typeof mind.creditExtremeBossKill !== "function") {
                return;
            }

            var result = null;
            try {
                result = mind.creditExtremeBossKill({
                    bossId: bossId,
                    modeId: facts.modeId,
                    actorId: facts.actorId,
                    dungeonId: facts.dungeonId,
                    phaseIndex: facts.phaseIndex,
                    runId: facts.runId,
                    runSeq: runSeq,
                    stageIdx: stageIdx,
                    roomType: roomType,
                    battleClass: facts.battleClass,
                    source: source || "edge"
                });
            } catch (error) {
                recordError("bosses.mindCredit", error);
                return;
            }

            if (!result || !result.credited) {
                return;
            }

            state.mindCredits += result.crystals > 0 ? result.crystals : 1;
            state.lastMindCredit = String(result.describe || "");
        }

        function emitBoss(facts, room, roomType, source) {
            var stageIdx = room && room.stageIdx != null ? String(room.stageIdx) : "";
            if (!stageIdx) {
                return false;
            }

            var bossId = bossIdOf(stageIdx);
            if (bossId <= 0) {
                return false;
            }

            // The crystal credit is independent of the AP boss whitelist (it mirrors the
            // native game task), so it runs before the location key gate.
            creditMind(facts, bossId, stageIdx, roomType, source);

            var key = locationKeyOf(facts, roomType, bossId);
            if (!key) {
                return false;
            }

            // One emit per (run, location). A new run is a new run object, so its map is
            // empty even when `dungeon.baseInfo.seed` is unavailable; C# turns a repeat of
            // an already-collected zone boss into the sibling credit (#146).
            var runSeq = asInt(facts.runSeq, 0);
            if (runSeq !== state.emittedRunSeq) {
                state.emittedRunSeq = runSeq;
                state.runBosses = {};
            }

            if (state.runBosses[key]) {
                return false;
            }

            state.runBosses[key] = true;

            var repeat = !!state.emitted[key];
            state.emitted[key] = true;
            state.killSeq += 1;
            state.kills += 1;
            if (!repeat) {
                state.emittedCount += 1;
            }

            var completion = {
                outcome: "completed",
                seq: state.killSeq,
                repeat: repeat,
                runId: facts.runId || "",
                runSeq: runSeq,
                actorId: facts.actorId,
                dungeonId: facts.dungeonId,
                phaseIndex: facts.phaseIndex,
                maxPhase: facts.maxPhase,
                stageIdx: stageIdx,
                bossId: bossId,
                family: Math.floor(bossId / 100),
                roomType: roomType,
                modeId: facts.modeId,
                battleClass: facts.battleClass,
                finished: true,
                source: source || "edge",
                key: key
            };

            state.completed.push(completion);
            if (state.completed.length > MAX_COMPLETIONS) {
                state.completed.shift();
            }

            state.lastBoss = completion;
            state.lastAction = "boss " + bossId + " defeated (actor " + facts.actorId +
                ", phase " + facts.phaseIndex + ", roomType " + roomType +
                ", repeat " + repeat + ", source " + completion.source + ")";

            emitEvent(
                state.lastAction,
                "boss:" + key,
                completion);

            log("info",
                "boss event actor=" + completion.actorId +
                " dungeon=" + completion.dungeonId +
                " phase=" + completion.phaseIndex +
                " maxPhase=" + completion.maxPhase +
                " stageIdx=" + completion.stageIdx +
                " bossId=" + completion.bossId +
                " family=" + completion.family +
                " roomType=" + completion.roomType +
                " mode=" + completion.modeId +
                " seq=" + completion.seq +
                " repeat=" + completion.repeat +
                " finished=True source=" + completion.source +
                " key=" + completion.key);

            return true;
        }

        function observeRun(source) {
            var run = individualRun();
            if (!run || !state.armed) {
                return null;
            }

            var facts = runFacts(run);
            updateRun(facts);

            var phase = run.curPhaseInfo;
            var rooms = phase && phase.rooms ? phase.rooms : null;
            if (!rooms) {
                return facts;
            }

            for (var index = 0; index < rooms.length; index++) {
                var room = rooms[index];
                if (!room || !room.finished) {
                    continue;
                }

                var roomType = asInt(room.roomType, 0);
                if (roomType !== BOSS_ROOM && roomType !== FINAL_BOSS_ROOM) {
                    continue;
                }

                emitBoss(facts, room, roomType, source);
            }

            return facts;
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
                recordError("bosses.patches", error);
                return false;
            }
        }

        function installPatchesImpl() {
            var B = breedRunClass();
            var proto = B && B.prototype;
            var U = breedRunUtil();
            var ModelPlayer = modelPlayerClass();

            // -- observer: room finish (the boss room is finished here).
            state.patches.finishStage = wrapMethod(
                proto,
                "RequestFinishStageData",
                "__bbeeBossesFinishStage",
                function (original) {
                    return async function () {
                        var result = await original.apply(this, arguments);
                        observeRun("finishStage");
                        return result;
                    };
                });

            // -- observer: reward selection (a safe re-scan point when the state settles).
            state.patches.reward = wrapMethod(
                U,
                "RequestSelectBlessReward",
                "__bbeeBossesReward",
                function (original) {
                    return async function () {
                        var result = await original.apply(this, arguments);
                        observeRun("reward");
                        return result;
                    };
                });

            // -- optional rollout cross-check, logging only (never a primary signal).
            state.patches.bossRecord = wrapMethod(
                ModelPlayer && ModelPlayer.prototype,
                "UpdateDungeonBossRecord",
                "__bbeeBossesRecord",
                function (original) {
                    return function (stageIdx, perfect, useTime, dungeonId) {
                        var result = original.apply(this, arguments);
                        if (state.armed) {
                            try {
                                var bossId = bossIdOf(stageIdx);
                                if (bossId > 0) {
                                    log("info",
                                        "boss record dungeon=" + asInt(dungeonId, 0) +
                                        " stageIdx=" + String(stageIdx) +
                                        " bossId=" + bossId +
                                        " family=" + Math.floor(bossId / 100) +
                                        " perfect=" + !!perfect +
                                        " useTime=" + asInt(useTime, 0));
                                }
                            } catch (error) {
                                recordError("bosses.record", error);
                            }
                        }
                        return result;
                    };
                });

            state.patched = state.patches.finishStage && state.patches.reward;
            return state.patched;
        }

        function patchesStillInstalled() {
            var B = breedRunClass();
            var proto = B && B.prototype;
            var U = breedRunUtil();

            return !!(proto
                && proto.RequestFinishStageData
                && proto.RequestFinishStageData.__bbeeBossesFinishStage
                && U
                && U.RequestSelectBlessReward
                && U.RequestSelectBlessReward.__bbeeBossesReward);
        }

        function bossRecordPatchPending() {
            // The server-model class can load after the first arm. Retry the optional
            // logging-only wrapper when it becomes visible.
            return !!modelPlayerClass() && !state.patches.bossRecord;
        }

        function patchParts() {
            var parts = [];
            if (state.patches.finishStage)
                parts.push("finishStage");
            if (state.patches.reward)
                parts.push("reward");
            if (state.patches.bossRecord)
                parts.push("bossRecord");
            return parts.length > 0 ? parts.join(",") : "none";
        }

        // ------------------------------------------------------------ public API

        function applyBosses(args) {
            state.armed = !!(args && args.enabled);
            state.shared = {};
            state.zoneBosses = {};
            state.combined = {};
            state.emitted = {};
            state.emittedCount = 0;
            state.completed = [];
            state.lastBoss = null;
            state.runId = "";
            state.battleClass = "";

            var shared = args && Array.isArray(args.shared) ? args.shared : [];
            for (var index = 0; index < shared.length; index++) {
                var sharedId = asInt(shared[index], 0);
                if (sharedId > 0) {
                    state.shared[String(sharedId)] = true;
                }
            }

            var zoneBosses = args && Array.isArray(args.zoneBosses) ? args.zoneBosses : [];
            for (var zoneIndex = 0; zoneIndex < zoneBosses.length; zoneIndex++) {
                var entry = zoneBosses[zoneIndex];
                if (!entry) {
                    continue;
                }

                var bossId = asInt(entry.bossId, 0);
                var zone = asInt(entry.zone, 0);
                if (bossId > 0 && zone >= ZONE_FIRST && zone <= ZONE_LAST) {
                    state.zoneBosses[String(bossId)] = zone;
                }
            }

            var combined = args && Array.isArray(args.combined) ? args.combined : [];
            for (var combinedIndex = 0; combinedIndex < combined.length; combinedIndex++) {
                var combinedEntry = combined[combinedIndex];
                if (!combinedEntry) {
                    continue;
                }

                var combinedBossId = asInt(combinedEntry.bossId, 0);
                var combinedZone = asInt(combinedEntry.zone, 0);
                if (combinedBossId > 0 && combinedZone >= ZONE_FIRST && combinedZone <= ZONE_LAST) {
                    state.combined[String(combinedBossId)] = combinedZone;
                }
            }

            var patched = installPatches();
            state.lastAction = state.armed
                ? "armed shared=" + Object.keys(state.shared).length +
                  " zoneBosses=" + Object.keys(state.zoneBosses).length +
                  " combined=" + Object.keys(state.combined).length
                : "disarmed";
            log("info", state.lastAction);

            return {
                ok: true,
                armed: state.armed,
                patched: patched,
                patchParts: patchParts(),
                shared: Object.keys(state.shared).map(function (value) {
                    return asInt(value, 0);
                }).sort(function (left, right) {
                    return left - right;
                }),
                zoneBosses: Object.keys(state.zoneBosses).map(function (value) {
                    return asInt(value, 0);
                }).sort(function (left, right) {
                    return left - right;
                }),
                combined: Object.keys(state.combined).map(function (value) {
                    return asInt(value, 0);
                }).sort(function (left, right) {
                    return left - right;
                })
            };
        }

        function snapshot() {
            // Game modules can load after the first arm; re-run the idempotent installer
            // so a late `BattleBreedRun`/`BattleBreedRunUtil` is still wrapped.
            if (state.armed
                && (!state.patched
                    || !patchesStillInstalled()
                    || bossRecordPatchPending())) {
                try {
                    installPatches();
                } catch (error) {
                    recordError("bosses.install", error);
                }
            }

            if (state.armed) {
                try {
                    observeRun("poll");
                } catch (error) {
                    recordError("bosses.poll", error);
                }
            }

            return {
                ok: true,
                version: state.version,
                armed: state.armed,
                patched: state.patched,
                patchParts: patchParts(),
                shared: Object.keys(state.shared).map(function (value) {
                    return asInt(value, 0);
                }).sort(function (left, right) {
                    return left - right;
                }),
                zoneBosses: Object.keys(state.zoneBosses).map(function (value) {
                    return asInt(value, 0);
                }).sort(function (left, right) {
                    return left - right;
                }),
                combined: Object.keys(state.combined).map(function (value) {
                    return asInt(value, 0);
                }).sort(function (left, right) {
                    return left - right;
                }),
                currentActor: state.currentActor,
                dungeonId: state.dungeonId,
                currentPhase: state.currentPhase,
                phaseIndex: state.phaseIndex,
                maxPhase: state.maxPhase,
                modeId: state.modeId,
                runId: state.runId,
                runSeq: state.emittedRunSeq,
                battleClass: state.battleClass,
                emitted: state.emittedCount,
                kills: state.kills,
                mindCredits: state.mindCredits,
                lastMindCredit: state.lastMindCredit,
                completed: state.completed.slice(0),
                lastBoss: state.lastBoss,
                errors: state.errors,
                lastError: state.lastError,
                lastAction: state.lastAction
            };
        }

        try {
            installPatches();
        } catch (error) {
            recordError("bosses.install", error);
        }

        return {
            arm: applyBosses,
            apply: applyBosses,
            state: snapshot
        };
    });
})(globalThis.bbee && globalThis.bbee.ap);
