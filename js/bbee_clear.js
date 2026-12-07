// @version 4
// bbee_clear.js — V1 run-clear checks and victory progress (#83).
//
// The clear edge is `BattleBreedRun.Quit(WinQuit|Phase6FinalQuit)`, observed before the
// vanilla call so the event is emitted before the result screen / BreedDungeonBalance.
// The run is only a clear when it is resolved: `dungeon.finished`, or the run is on its
// last phase and `curPhaseInfo.finished` (the client's `dungeon.finished` can still be
// false at the Quit edge). LoseQuit, MenuQuit, timeouts and the results screen never emit.
//
// The 1 Hz `state` call adopts an already-finished final phase after a restore; the C#
// watcher dedupes it with the save ledger and the AP checked set. Co-op/Team runs are
// excluded by the individual `SilentInstance` + `BattleBreed` dispatch key.
//
// The goal is not sent here: C# owns the clear location, the per-seed clear set and the
// one-shot `SetGoalAchieved()` after the selected victory condition (#83/#149). The
// completion carries the run's baked Entropy (server `ModelBreedDungeon.baseInfo.heat`)
// and a run id (`dungeon.baseInfo.seed`) so the mod can apply the goal filters and avoid
// counting the same run twice after a reload.

"use strict";

(function (ap) {
    if (!ap || typeof ap.register !== "function") {
        return;
    }

    if (typeof ap.getModule === "function" && ap.getModule("clear")) {
        return;
    }

    ap.register("clear", function (runtime) {
        var WIN_QUIT = 1;
        var PHASE6_FINAL_QUIT = 3;
        var MAX_COMPLETIONS = 24;

        var state = {
            version: "4",
            armed: false,
            patched: false,
            patches: {
                quit: false
            },
            currentActor: 0,
            dungeonId: 0,
            currentPhase: 0,
            maxPhase: 0,
            modeId: 0,
            heat: 0,
            heatSource: "",
            runId: "",
            phaseFinished: false,
            dungeonFinished: false,
            battleClass: "",
            emitted: {},
            emittedCount: 0,
            completed: [],
            runSeq: 0,
            restored: false,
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
            var text = "[Clear] " + String(message || "");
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
                runtime.push("Clear", message, key, JSON.stringify(json));
                return true;
            } catch (error) {
                recordError("clear.push", error);
                return false;
            }
        }

        // ------------------------------------------------------------ game modules

        function breedRunClass() {
            return unwrap(tryRequire("GamePlay/BattleBreedRun/BattleBreedRun"));
        }

        function battleJsClass() {
            return unwrap(tryRequire("GamePlay/Battle/BattleJs"));
        }

        function breedDungeonClass() {
            var module = tryRequire("Server/Model/BreedDungeon");
            if (!module) {
                return null;
            }
            return module.ModelBreedDungeon
                || (module.default && module.default.ModelBreedDungeon)
                || (typeof module.default === "function" ? module.default : null)
                || null;
        }

        function xlsx() {
            var module = tryRequire("Gen/Xlsx");
            if (!module) {
                return null;
            }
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

        // The run's baked Entropy total. `ModelBreedDungeon.BreedDungeonEnter` accumulates
        // it once in `initHeatInfo` from the selected HeatPunishConf rows; it is the 0..100
        // value shown in the Entropy menu, not the 0..10 training level (#149).
        //
        // The client `BattleBreedRun.enterData.dungeon` is a fresh `STBreedDungeon` created
        // in `Init()`, and `SetStartData` never copies `heat` (the enter response has no
        // heat field). A run started in this session therefore reports 0 there; only the
        // restore path assigns the loaded dungeon object. Read the server model first and
        // keep the run copy as the restore/legacy fallback.
        function modelHeat(run) {
            try {
                var type = breedDungeonClass();
                var model = type && type.Instance ? type.Instance : null;
                var baseInfo = model && model.baseInfo;
                if (!baseInfo) {
                    return null;
                }
                // Identity guard: never read another dungeon's baked Entropy.
                var dungeonId = asInt(run && run.dungeonId, 0);
                if (dungeonId <= 0 || asInt(baseInfo.id, 0) !== dungeonId) {
                    return null;
                }
                var modeId = asInt(run && run.modeId, 0);
                if (modeId > 0 && asInt(baseInfo.mode, 0) !== modeId) {
                    return null;
                }
                return asInt(baseInfo.heat, 0);
            } catch (error) {
                recordError("clear.heatModel", error);
                return null;
            }
        }

        function runCopyHeat(run) {
            try {
                var baseInfo = run && run.dungeon && run.dungeon.baseInfo;
                return asInt(baseInfo && baseInfo.heat, 0);
            } catch (error) {
                return 0;
            }
        }

        function heatOf(run) {
            // Cache the first successful read on the run object. The completion is often
            // detected by the 1 Hz poll, which can run after the player left the result
            // screen and the server model was cleared; the baked value must survive that.
            if (run && typeof run.__bbeeClearHeat === "number") {
                state.heatSource = run.__bbeeClearHeatSource || "run";
                return run.__bbeeClearHeat;
            }

            var baked = modelHeat(run);
            if (baked !== null) {
                state.heatSource = "model";
                if (run) {
                    run.__bbeeClearHeat = baked;
                    run.__bbeeClearHeatSource = "model";
                }
                return baked;
            }

            var copy = runCopyHeat(run);
            state.heatSource = "run";
            if (run && copy > 0) {
                // A restored run: the loaded dungeon object carries the saved value.
                run.__bbeeClearHeat = copy;
                run.__bbeeClearHeatSource = "run";
            }
            return copy;
        }

        // A run identity that the save keeps across a reload. The dungeon base info
        // carries the run seed; when it is unavailable the mod falls back to the
        // adoption flag instead of inventing an id.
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
            var dungeon = run ? run.dungeon : null;
            var currentPhase = asInt(run && run.currentPhase, 0);
            var dungeonId = asInt(run && run.dungeonId, 0);
            var dungeonFinished = false;

            try {
                dungeonFinished = !!(dungeon && dungeon.finished);
            } catch (error) {
                dungeonFinished = false;
            }

            var heat = heatOf(run);

            return {
                actorId: asInt(run && run.actorId, 0),
                dungeonId: dungeonId,
                currentPhase: currentPhase,
                maxPhase: maxPhaseOf(dungeonId),
                modeId: asInt(run && run.modeId, 0),
                heat: heat,
                heatSource: state.heatSource,
                runId: runIdOf(run),
                phaseFinished: !!(phase && phase.finished),
                dungeonFinished: dungeonFinished
            };
        }

        function updateRun(facts) {
            if (!facts) {
                return;
            }

            state.currentActor = facts.actorId;
            state.dungeonId = facts.dungeonId;
            state.currentPhase = facts.currentPhase;
            state.maxPhase = facts.maxPhase;
            state.modeId = facts.modeId;
            state.heat = facts.heat;
            state.heatSource = facts.heatSource;
            state.runId = facts.runId;
            state.phaseFinished = facts.phaseFinished;
            state.dungeonFinished = facts.dungeonFinished;

            try {
                var BattleJs = battleJsClass();
                state.battleClass = BattleJs && BattleJs.Instance
                    ? String(BattleJs.Instance.BattleClassName || "")
                    : "";
            } catch (error) {
                state.battleClass = "";
            }
        }

        function isResolved(facts) {
            if (!facts) {
                return false;
            }
            return facts.dungeonFinished
                || (facts.maxPhase > 0
                    && facts.currentPhase >= facts.maxPhase
                    && facts.phaseFinished);
        }

        function isWinningMode(mode) {
            return mode === WIN_QUIT || mode === PHASE6_FINAL_QUIT;
        }

        function runSeqOf(run) {
            if (!run.__bbeeClearRunSeq) {
                state.runSeq += 1;
                run.__bbeeClearRunSeq = state.runSeq;
            }
            return run.__bbeeClearRunSeq;
        }

        // ------------------------------------------------------------ clear emitter

        function emitClear(run, facts, quitMode, adopted, source, restored) {
            if (!state.armed || !run || !facts)
                return false;
            if (facts.actorId <= 0)
                return false;
            if (!isResolved(facts))
                return false;
            if (!adopted && !isWinningMode(quitMode))
                return false;

            var seq = runSeqOf(run);
            var key = String(seq);
            if (state.emitted[key])
                return false;

            state.emitted[key] = true;
            state.emittedCount += 1;

            var completion = {
                actorId: facts.actorId,
                dungeonId: facts.dungeonId,
                currentPhase: facts.currentPhase,
                maxPhase: facts.maxPhase,
                modeId: facts.modeId,
                heat: facts.heat,
                heatSource: facts.heatSource,
                runId: facts.runId,
                runSeq: seq,
                quitMode: asInt(quitMode, 0),
                dungeonFinished: facts.dungeonFinished,
                phaseFinished: facts.phaseFinished,
                adopted: !!adopted,
                restored: !!restored,
                source: source || (adopted ? "adopt" : "quit")
            };

            state.completed.push(completion);
            if (state.completed.length > MAX_COMPLETIONS)
                state.completed.shift();

            state.lastAction = "clear actor=" + facts.actorId + " phase=" +
                facts.currentPhase + "/" + facts.maxPhase + " mode=" + facts.modeId +
                " heat=" + facts.heat + " heatSrc=" + facts.heatSource +
                " quit=" + completion.quitMode + " source=" + completion.source +
                " restored=" + completion.restored;

            emitEvent(
                "clear actor=" + facts.actorId + " phase=" + facts.currentPhase +
                    "/" + facts.maxPhase,
                "clear:" + key,
                {
                    outcome: "clear",
                    actorId: completion.actorId,
                    dungeonId: completion.dungeonId,
                    currentPhase: completion.currentPhase,
                    maxPhase: completion.maxPhase,
                    modeId: completion.modeId,
                    heat: completion.heat,
                    heatSource: completion.heatSource,
                    runId: completion.runId,
                    runSeq: completion.runSeq,
                    quitMode: completion.quitMode,
                    dungeonFinished: completion.dungeonFinished,
                    phaseFinished: completion.phaseFinished,
                    adopted: completion.adopted,
                    restored: completion.restored,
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
            return { run: run, facts: facts };
        }

        function observeQuit(mode) {
            if (!state.armed || !isWinningMode(mode))
                return;

            var observed = observeRun("quit");
            if (!observed)
                return;

            // A live Quit edge is never a restore.
            observed.run.__bbeeClearRestored = false;
            state.restored = false;
            emitClear(observed.run, observed.facts, mode, false, "quit", false);
        }

        // A run already resolved at its first observation this session is a restore. A
        // run first observed mid-run is live: a later final-phase finish counts even when
        // the 1 Hz poll notices it before the Quit edge. The marker lives on the run
        // object, so a re-arm keeps the classification.
        function classifyRestored(observed) {
            var run = observed.run;
            if (run.__bbeeClearRestored === undefined) {
                run.__bbeeClearRestored = isResolved(observed.facts);
            }
            state.restored = run.__bbeeClearRestored === true;
            return state.restored;
        }

        function pollRun(source) {
            if (!state.armed)
                return;

            var observed = observeRun(source || "poll");
            if (!observed) {
                state.currentActor = 0;
                state.dungeonId = 0;
                state.currentPhase = 0;
                state.maxPhase = 0;
                state.modeId = 0;
                state.heat = 0;
                state.heatSource = "";
                state.runId = "";
                state.phaseFinished = false;
                state.dungeonFinished = false;
                state.battleClass = "";
                state.restored = false;
                return;
            }

            var restored = classifyRestored(observed);
            emitClear(observed.run, observed.facts, 0, true, source || "poll", restored);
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
                recordError("clear.patches", error);
                return false;
            }
        }

        function installPatchesImpl() {
            var B = breedRunClass();

            // Emit before the vanilla Quit: the result screen, the server balance call
            // and the save write all happen inside the original.
            state.patches.quit = wrapMethod(
                B,
                "Quit",
                "__bbeeClearQuit",
                function (original) {
                    return function (mode) {
                        try {
                            observeQuit(asInt(mode, -1));
                        } catch (error) {
                            recordError("clear.quit", error);
                        }
                        return original.apply(this, arguments);
                    };
                });

            state.patched = state.patches.quit;
            return state.patched;
        }

        function patchesStillInstalled() {
            var B = breedRunClass();
            return !!(B && B.Quit && B.Quit.__bbeeClearQuit);
        }

        function patchParts() {
            return state.patches.quit ? "quit" : "none";
        }

        // ------------------------------------------------------------ public API

        function apply(args) {
            state.armed = !!(args && args.enabled);
            state.emitted = {};
            state.emittedCount = 0;
            state.completed = [];
            state.currentActor = 0;
            state.dungeonId = 0;
            state.currentPhase = 0;
            state.maxPhase = 0;
            state.modeId = 0;
            state.heat = 0;
            state.heatSource = "";
            state.runId = "";
            state.phaseFinished = false;
            state.dungeonFinished = false;
            state.battleClass = "";
            state.restored = false;

            var patched = installPatches();
            state.lastAction = state.armed ? "armed" : "disarmed";
            log("info", state.lastAction);

            return {
                ok: true,
                armed: state.armed,
                patched: patched,
                patchParts: patchParts()
            };
        }

        function snapshot() {
            // Game modules can load after the first arm; re-run the idempotent installer.
            if (state.armed && (!state.patched || !patchesStillInstalled())) {
                try {
                    installPatches();
                } catch (error) {
                    recordError("clear.install", error);
                }
            }

            if (state.armed) {
                try {
                    pollRun("poll");
                } catch (error) {
                    recordError("clear.poll", error);
                }
            }

            return {
                ok: true,
                version: state.version,
                armed: state.armed,
                patched: state.patched,
                patchParts: patchParts(),
                currentActor: state.currentActor,
                dungeonId: state.dungeonId,
                currentPhase: state.currentPhase,
                maxPhase: state.maxPhase,
                modeId: state.modeId,
                heat: state.heat,
                heatSource: state.heatSource,
                runId: state.runId,
                runSeq: state.runSeq,
                restored: state.restored,
                phaseFinished: state.phaseFinished,
                dungeonFinished: state.dungeonFinished,
                battleClass: state.battleClass,
                emitted: state.emittedCount,
                completed: state.completed.slice(0),
                errors: state.errors,
                lastError: state.lastError,
                lastAction: state.lastAction
            };
        }

        try {
            installPatches();
        } catch (error) {
            recordError("clear.install", error);
        }

        return {
            arm: apply,
            apply: apply,
            state: snapshot
        };
    });
})(globalThis.bbee && globalThis.bbee.ap);
