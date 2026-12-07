// @version 2
// bbee_deathlink.js — V1 DeathLink (#85).
//
// Send: wraps `BattleBreed.prototype.NotifyPlayerDie` in every JsEnv and emits one
// `DeathLink` event per run when `dead == this.Battle.PlayerSelf`. This is the game's
// final-death edge, after reborns are spent. The wrapper never sends from
// `BattleBreedRun.Quit(LoseQuit)`: the API-error give-up and the internal forced-loss
// path share it with a real death (discovery 12 §1.3/§2).
//
// Receive: `deathlink.apply` gates on an individual Breed run that is not finished. In a
// live fight (`BattleState == Run`, live self, HUD) it calls `MannulBattleLose`; in a
// rest/shop/event room, reward selection or boss-death show (`BattleState == End`) it
// calls `BattleBreedRun.Quit(LoseQuit)`. It recycles `PDAssistant` first so the pause
// window's `Uninit` restores `TimeScale`. Both kill paths bypass `NotifyPlayerDie`, and
// `suppress` is set before the kill as defense-in-depth against an echo.
//
// The module is inert while `armed=false`. `suppress` is kept through the run end and
// cleared only when the next run starts, so a DeathLink-caused death can never be sent
// back to the multiverse. There is no queue across a disconnect: C# acks (or drops) every
// outgoing entry, and a new AP generation clears the local outbox.

"use strict";

(function (ap) {
    if (!ap || typeof ap.register !== "function") {
        return;
    }

    if (typeof ap.getModule === "function" && ap.getModule("deathlink")) {
        return;
    }

    ap.register("deathlink", function (runtime) {
        var MAX_OUTBOX = 8;

        var state = {
            version: "2",
            armed: false,
            generation: 0,
            patched: false,
            patches: {
                notifyPlayerDie: false
            },
            suppress: false,
            applying: false,
            suppressRunSeq: 0,
            applyingRunSeq: 0,
            lastIncoming: null,
            runSeqCounter: 0,
            runSeq: 0,
            currentActor: 0,
            dungeonId: 0,
            phaseIndex: 0,
            modeId: 0,
            dungeonFinished: false,
            battleState: -1,
            battleClass: "",
            localDeaths: 0,
            suppressedDeaths: 0,
            lastOutgoing: null,
            outbox: [],
            emitted: {},
            emittedCount: 0,
            incoming: 0,
            applied: 0,
            lastApplyKind: "",
            lastApplyReason: "",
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
            if (value && typeof value.value__ === "number" && isFinite(value.value__))
                return value.value__ | 0;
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
            var text = "[DeathLink] " + String(message || "");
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
                runtime.push("DeathLink", message, key, JSON.stringify(json));
                return true;
            } catch (error) {
                recordError("deathlink.push", error);
                return false;
            }
        }

        // ------------------------------------------------------------ game modules

        function breedRunClass() {
            return unwrap(tryRequire("GamePlay/BattleBreedRun/BattleBreedRun"));
        }

        function breedRunBaseModule() {
            return tryRequire("GamePlay/BattleBreedRun/BattleBreedRunBase");
        }

        function quitModes() {
            var module = breedRunBaseModule();
            return module && module.BattleBreedRunQuitMode ? module.BattleBreedRunQuitMode : null;
        }

        function battleJsClass() {
            return unwrap(tryRequire("GamePlay/Battle/BattleJs"));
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

        // The client `enterData.dungeon` copy never gets `finished` (only the loaded
        // dungeon does after a restore), so a live run must also fall back to the final
        // phase signal (`curPhaseInfo.finished`). Discovery 42.
        function runFinished(run) {
            if (!run) {
                return false;
            }

            try {
                if (run.dungeon && run.dungeon.finished === true) {
                    return true;
                }
            } catch (error) {
            }

            try {
                var phase = run.curPhaseInfo;
                var current = asInt(run.currentPhase, 0);
                var max = maxPhaseOf(asInt(run.dungeonId, 0));
                return !!(phase && phase.finished) && max > 0 && current >= max;
            } catch (error) {
                return false;
            }
        }

        function battleJsInstance() {
            try {
                var BattleJs = battleJsClass();
                return BattleJs && BattleJs.Instance ? BattleJs.Instance : null;
            } catch (error) {
                return null;
            }
        }

        function battleBreedClass() {
            var direct = unwrap(tryRequire("GamePlay/Battle/BattleBreed"));
            if (direct) {
                return direct;
            }

            // The battle module can be registered late; the active instance's
            // constructor is the same BattleBreed class once a Breed battle exists.
            try {
                var instance = battleJsInstance();
                if (instance && String(instance.BattleClassName || "") === "BattleBreed") {
                    return instance.constructor || null;
                }
                return null;
            } catch (error) {
                return null;
            }
        }

        function battleStateOf(battle) {
            if (!battle) {
                return -1;
            }

            try {
                var value = battle.BattleState;
                var csharp = tryRequire("csharp");
                var BattleState = csharp && csharp.GamePlay ? csharp.GamePlay.BattleState : null;
                if (BattleState) {
                    if (value == BattleState.Run) {
                        return 1;
                    }
                    if (value == BattleState.End) {
                        return 2;
                    }
                    if (value == BattleState.NotStart) {
                        return 0;
                    }
                }

                return asInt(value, -1);
            } catch (error) {
                return -1;
            }
        }

        function selfHpZero(self) {
            try {
                return !!(self && self.Attr && self.Attr.IsHPZero);
            } catch (error) {
                return false;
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
                var instance = battleJsInstance();
                className = instance ? String(instance.BattleClassName || "") : "";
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

        function runSeqOf(run) {
            if (!run) {
                return 0;
            }

            if (!run.__bbeeDeathLinkRunSeq) {
                state.runSeqCounter += 1;
                run.__bbeeDeathLinkRunSeq = state.runSeqCounter;
            }
            return run.__bbeeDeathLinkRunSeq;
        }

        function runFacts(run, killer) {
            var phase = run && run.curPhaseInfo ? run.curPhaseInfo : null;
            var instance = battleJsInstance();
            var currentPhase = asInt(run && run.currentPhase, 0);

            return {
                runSeq: runSeqOf(run),
                actorId: asInt(run && run.actorId, 0),
                dungeonId: asInt(run && run.dungeonId, 0),
                phaseIndex: phase ? asInt(phase.phaseIndex, currentPhase) : currentPhase,
                modeId: asInt(run && run.modeId, 0),
                dungeonFinished: runFinished(run),
                battleClass: instance ? String(instance.BattleClassName || "") : "",
                battleState: instance && instance.Battle ? battleStateOf(instance.Battle) : -1,
                killer: asInt(killer && killer.BaseID, 0)
            };
        }

        function refreshRunMarkers(run) {
            var seq = 0;

            if (run) {
                var facts = runFacts(run);
                seq = facts.runSeq;
                state.runSeq = facts.runSeq;
                state.currentActor = facts.actorId;
                state.dungeonId = facts.dungeonId;
                state.phaseIndex = facts.phaseIndex;
                state.modeId = facts.modeId;
                state.dungeonFinished = facts.dungeonFinished;
                state.battleState = facts.battleState;
                state.battleClass = facts.battleClass;

                // The marker belongs to the run that received the link. A new run is the
                // only place where suppression may be cleared (discovery 12 §4.3).
                if (state.suppress && seq > 0 && seq !== state.suppressRunSeq) {
                    state.suppress = false;
                    state.applying = false;
                    state.suppressRunSeq = 0;
                    state.applyingRunSeq = 0;
                    state.lastIncoming = null;
                    state.lastAction = "suppression cleared for run " + seq;
                    log("info", state.lastAction);
                }
            } else {
                state.runSeq = 0;
                state.currentActor = 0;
                state.dungeonId = 0;
                state.phaseIndex = 0;
                state.modeId = 0;
                state.dungeonFinished = false;
                state.battleState = -1;
                state.battleClass = "";

                // No run left: the one-kill lock can fall, but `suppress` stays until
                // the next run starts.
                state.applying = false;
                state.applyingRunSeq = 0;
            }

            return seq;
        }

        // ------------------------------------------------------------ send path

        function emitLocalDeath(facts) {
            if (!state.armed) {
                return false;
            }

            if (facts.dungeonFinished) {
                return false;
            }

            if (facts.battleClass && facts.battleClass !== "BattleBreed") {
                return false;
            }

            var key = "deathlink:run:" + facts.runSeq;
            if (state.emitted[key]) {
                return false;
            }

            state.emitted[key] = true;
            state.emittedCount += 1;

            var entry = {
                runSeq: facts.runSeq,
                actorId: facts.actorId,
                dungeonId: facts.dungeonId,
                phaseIndex: facts.phaseIndex,
                modeId: facts.modeId,
                killer: facts.killer,
                dungeonFinished: facts.dungeonFinished,
                generation: state.generation,
                source: "notifyPlayerDie",
                at: Date.now()
            };

            state.localDeaths += 1;
            state.lastOutgoing = entry;
            state.outbox.push(entry);
            if (state.outbox.length > MAX_OUTBOX)
                state.outbox.splice(0, state.outbox.length - MAX_OUTBOX);
            state.lastAction = "local death run " + facts.runSeq + " (actor " +
                facts.actorId + ", phase " + facts.phaseIndex + ")";

            emitEvent(
                "local death (actor " + facts.actorId + ", phase " + facts.phaseIndex + ")",
                key,
                {
                    direction: "outgoing",
                    outcome: "local-death",
                    runSeq: entry.runSeq,
                    actorId: entry.actorId,
                    dungeonId: entry.dungeonId,
                    phaseIndex: entry.phaseIndex,
                    modeId: entry.modeId,
                    killer: entry.killer,
                    dungeonFinished: entry.dungeonFinished,
                    generation: entry.generation,
                    source: entry.source
                });

            log("info", state.lastAction);
            return true;
        }

        function onPlayerDie(owner, dead, killer) {
            try {
                if (!state.armed) {
                    return;
                }

                var battle = owner && owner.Battle;
                if (!battle || !dead || dead != battle.PlayerSelf) {
                    return;
                }

                var run = individualRun();
                if (!run) {
                    return;
                }

                refreshRunMarkers(run);
                if (state.suppress) {
                    state.suppressedDeaths += 1;
                    state.lastAction = "suppressed a local death caused by a received DeathLink";
                    log("warn", state.lastAction);
                    return;
                }

                emitLocalDeath(runFacts(run, killer));
            } catch (error) {
                recordError("deathlink.notifyPlayerDie", error);
            }
        }

        // ------------------------------------------------------------ receive path

        function canApply(run) {
            var instance = battleJsInstance();
            if (!instance) {
                return { ok: false, why: "not-breed-battle" };
            }

            if (String(instance.BattleClassName || "") !== "BattleBreed") {
                return { ok: false, why: "not-breed-battle" };
            }

            var battle = instance.Battle;
            if (!battle) {
                return { ok: false, why: "no-battle" };
            }

            if (!run) {
                return { ok: false, why: "no-run" };
            }

            var dungeon = null;
            try {
                dungeon = run.dungeon;
            } catch (error) {
                dungeon = null;
            }

            if (!dungeon) {
                return { ok: false, why: "no-dungeon" };
            }

            if (runFinished(run)) {
                return { ok: false, why: "run-finished" };
            }

            var self = battle.PlayerSelf;
            if (selfHpZero(self)) {
                return { ok: false, why: "self-dead" };
            }

            var battleState = battleStateOf(battle);
            if (battleState === 1) {
                if (!self) {
                    return { ok: false, why: "self-dead" };
                }

                if (!instance.BreedUI || !instance.BreedUI.CsObj || !instance.UIMain) {
                    return { ok: false, why: "ui-not-ready" };
                }

                if (typeof instance.MannulBattleLose !== "function") {
                    return { ok: false, why: "no-method" };
                }

                return { ok: true, kind: "fight", runSeq: runSeqOf(run), run: run };
            }

            if (battleState === 2) {
                // Rest/shop/event room, room reward, reward selection or boss-death show.
                return { ok: true, kind: "non-fight", runSeq: runSeqOf(run), run: run };
            }

            return { ok: false, why: "battle-state-" + battleState };
        }

        function recyclePauseWindow() {
            try {
                var UIUtil = unwrap(tryRequire("Core/UIUtil"));
                if (UIUtil && typeof UIUtil.RecycleWindowByName === "function") {
                    UIUtil.RecycleWindowByName("PDAssistant", true);
                }
            } catch (error) {
                // The pause window is not open; no action needed.
            }
        }

        function onApplyRejected(error) {
            recordError("deathlink.apply.async", error);

            // The kill did not complete. Do not keep suppressing a natural death in the
            // same run; a run that already ended cannot echo anyway.
            var current = individualRun();
            var seq = current ? runSeqOf(current) : 0;
            if (state.suppress && (seq === 0 || seq === state.suppressRunSeq)) {
                state.applying = false;
                state.suppress = false;
                state.suppressRunSeq = 0;
                state.applyingRunSeq = 0;
                state.lastIncoming = null;
            }
        }

        function applyDeathLink(args) {
            var source = args && typeof args.source === "string" ? args.source : "";
            var cause = args && typeof args.cause === "string" ? args.cause : "";

            if (!state.armed) {
                state.lastApplyReason = "disabled";
                return { ok: true, applied: false, kind: "", reason: state.lastApplyReason };
            }

            var run = individualRun();
            refreshRunMarkers(run);

            if (state.applying) {
                state.lastApplyReason = "already-applying";
                return { ok: true, applied: false, kind: "", reason: state.lastApplyReason };
            }

            var gate;
            try {
                gate = canApply(run);
            } catch (error) {
                recordError("deathlink.gate", error);
                state.lastApplyReason = "gate-error";
                return { ok: true, applied: false, kind: "", reason: state.lastApplyReason };
            }

            if (!gate.ok) {
                state.lastApplyReason = gate.why;
                state.lastAction = "dropped DeathLink from " + source + ": " + gate.why;
                log("info", state.lastAction);
                return { ok: true, applied: false, kind: "", reason: gate.why };
            }

            var instance = battleJsInstance();
            var Run = breedRunClass();

            // Set the markers before the kill so a death notification observed during
            // the death show cannot enqueue an echo.
            state.applying = true;
            state.suppress = true;
            state.suppressRunSeq = gate.runSeq;
            state.applyingRunSeq = gate.runSeq;
            state.lastIncoming = {
                source: source,
                cause: cause,
                kind: gate.kind,
                at: Date.now()
            };
            state.incoming += 1;
            state.lastApplyKind = gate.kind;
            state.lastApplyReason = "";
            state.lastAction = "applying " + gate.kind + " DeathLink from " + source;
            log("warn", state.lastAction);

            recyclePauseWindow();

            try {
                var promise = gate.kind === "fight"
                    ? instance.MannulBattleLose()
                    : (function () {
                        var modes = quitModes();
                        var loseQuit = modes && modes.LoseQuit !== undefined ? modes.LoseQuit : 2;
                        return Run.Quit(loseQuit);
                    })();

                if (promise && typeof promise.then === "function") {
                    promise.then(function () {
                        // The run end is handled by the marker refresh; `suppress` stays
                        // until the next run starts.
                    }, onApplyRejected);
                }
            } catch (error) {
                // The kill did not start; do not keep suppressing a later natural death.
                state.applying = false;
                state.suppress = false;
                state.suppressRunSeq = 0;
                state.applyingRunSeq = 0;
                state.lastIncoming = null;
                recordError("deathlink.apply", error);
                state.lastApplyReason = "apply-failed";
                return { ok: true, applied: false, kind: "", reason: state.lastApplyReason };
            }

            state.applied += 1;
            return { ok: true, applied: true, kind: gate.kind, reason: "" };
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
                recordError("deathlink.patches", error);
                return false;
            }
        }

        function installPatchesImpl() {
            var B = battleBreedClass();
            state.patches.notifyPlayerDie = wrapMethod(
                B && B.prototype,
                "NotifyPlayerDie",
                "__bbeeDeathLinkNotifyPlayerDie",
                function (original) {
                    return function (dead, killer) {
                        try {
                            onPlayerDie(this, dead, killer);
                        } catch (error) {
                            recordError("deathlink.notifyPlayerDie", error);
                        }
                        return original.apply(this, arguments);
                    };
                });

            state.patched = state.patches.notifyPlayerDie;
            return state.patched;
        }

        function patchesStillInstalled() {
            var B = battleBreedClass();
            return !!(B
                && B.prototype
                && B.prototype.NotifyPlayerDie
                && B.prototype.NotifyPlayerDie.__bbeeDeathLinkNotifyPlayerDie);
        }

        function patchParts() {
            return state.patches.notifyPlayerDie ? "notifyPlayerDie" : "none";
        }

        // ------------------------------------------------------------ public API

        function applyArm(args) {
            var enabled = !!(args && args.enabled);
            var generation = asInt(args && args.generation, 0);
            var generationChanged = generation !== state.generation;

            state.armed = enabled;
            state.generation = generation;

            // A new AP session must never inherit a pre-reconnect local death. The
            // suppression marker itself is kept: a received link may be killing the run
            // while the socket reconnects, and only the next run may clear it.
            if (!enabled || generationChanged) {
                state.outbox = [];
                state.emitted = {};
                state.emittedCount = 0;
            }

            var patched = installPatches();
            state.lastAction = enabled
                ? "armed generation=" + generation
                : "disarmed";
            log("info", state.lastAction);

            return {
                ok: true,
                armed: state.armed,
                patched: patched,
                patchParts: patchParts(),
                generation: state.generation
            };
        }

        function acknowledge(args) {
            var runSeq = asInt(args && args.runSeq, 0);
            if (runSeq <= 0) {
                return { ok: true, removed: 0 };
            }

            var kept = [];
            for (var index = 0; index < state.outbox.length; index++) {
                if (asInt(state.outbox[index].runSeq, 0) !== runSeq) {
                    kept.push(state.outbox[index]);
                }
            }

            var removed = state.outbox.length - kept.length;
            state.outbox = kept;
            return { ok: true, removed: removed };
        }

        function snapshot() {
            var run = individualRun();
            refreshRunMarkers(run);

            // Game modules can load after the first arm; re-run the idempotent
            // installer so a late `BattleBreed` is still wrapped.
            if (state.armed && (!state.patched || !patchesStillInstalled())) {
                try {
                    installPatches();
                } catch (error) {
                    recordError("deathlink.install", error);
                }
            }

            return {
                ok: true,
                version: state.version,
                armed: state.armed,
                patched: state.patched,
                patchParts: patchParts(),
                generation: state.generation,
                suppress: state.suppress,
                applying: state.applying,
                suppressRunSeq: state.suppressRunSeq,
                lastIncoming: state.lastIncoming,
                runSeq: state.runSeq,
                currentActor: state.currentActor,
                dungeonId: state.dungeonId,
                phaseIndex: state.phaseIndex,
                modeId: state.modeId,
                dungeonFinished: state.dungeonFinished,
                battleState: state.battleState,
                battleClass: state.battleClass,
                localDeaths: state.localDeaths,
                suppressedDeaths: state.suppressedDeaths,
                lastOutgoing: state.lastOutgoing,
                outbox: state.outbox.slice(0),
                incoming: state.incoming,
                applied: state.applied,
                lastApplyKind: state.lastApplyKind,
                lastApplyReason: state.lastApplyReason,
                errors: state.errors,
                lastError: state.lastError,
                lastAction: state.lastAction
            };
        }

        try {
            installPatches();
        } catch (error) {
            recordError("deathlink.install", error);
        }

        return {
            arm: applyArm,
            apply: applyDeathLink,
            ack: acknowledge,
            state: snapshot
        };
    });
})(globalThis.bbee && globalThis.bbee.ap);
