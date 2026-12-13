// @version 1
// bbee_reborn.js — Escape death grant (#162; internal `Reborn`).
//
// Discovery 43 owns this contract. Each received Escape death copy grants one extra
// reborn at the start of every individual Mind Training session, for the whole session,
// without being consumed. The count is a permanent ledger value pushed in by the watcher;
// this module never adds one per room.
//
// Seam (`BattleBreed.prototype.breedSelfPlayerLoad`):
//   pre:   write `EAttrType.ExtraRebornMax = lives` on the run fesActor, so the room
//          player is created with it by `SyncAttr()`/`CreatePlayerSelf` and the HUD is
//          correct on the first frame;
//   call:  the native player load;
//   post:  the probe-proven `ActorAttrMgr.SetExtraRebornCount(lives)` self-heal for a
//          build where the active attr does not reach the native field.
//
// Both steps SET the value; neither adds. A run reset (`BreedDungeonEnter`) builds a fresh
// fesActor with `ExtraRebornMax = 0`, and the game uploads/restores the attr through its
// own room responses, so the value survives rooms and a save+reload but never leaks into
// the next run. A copy received mid-run applies at the next room, not retroactively.
//
// Scope: `breedSelfPlayerLoad` exists only on `BattleBreed`, so Co-op, Team, Explore,
// Challenge, Boss Rush, PvP and the lobby never reach this seam. The battle-class gate is
// a second guard.

"use strict";

(function (ap) {
    if (!ap || typeof ap.register !== "function") {
        return;
    }

    if (typeof ap.getModule === "function" && ap.getModule("reborn")) {
        return;
    }

    ap.register("reborn", function (runtime) {
        var state = {
            version: "1",
            armed: false,
            scope: "",
            lives: 0,
            patched: false,
            patches: {
                playerLoad: false
            },
            calls: 0,
            grants: 0,
            rooms: 0,
            lastFes: -1,
            lastPlayer: -1,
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
            var text = "[Reborn] " + String(message || "");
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

        function battleBreedClass() {
            var direct = unwrap(tryRequire("GamePlay/Battle/BattleBreed"));
            if (direct) {
                return direct;
            }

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

        function breedRunClass() {
            return unwrap(tryRequire("GamePlay/BattleBreedRun/BattleBreedRun"));
        }

        function fesActorUtils() {
            var module = tryRequire("Server/Module/Actor");
            if (!module) {
                return null;
            }

            return module.FesActorUtils
                || (module.default && module.default.FesActorUtils)
                || null;
        }

        function pbdef() {
            var module = tryRequire("Gen/pbdef");
            return module && (module.default ? module.default : module);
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

            var className = "";
            try {
                var BattleJs = battleJsClass();
                className = BattleJs && BattleJs.Instance
                    ? String(BattleJs.Instance.BattleClassName || "")
                    : "";
            } catch (error) {
                className = "";
            }

            if (className && className !== "BattleBreed") {
                return null;
            }

            return run;
        }

        function runFinished(run) {
            try {
                return !!(run && run.curPhaseInfo && run.curPhaseInfo.finished);
            } catch (error) {
                return false;
            }
        }

        // ------------------------------------------------------------ grant

        function runFesActor(run) {
            try {
                var dungeon = run && run.enterData ? run.enterData.dungeon : null;
                return dungeon && dungeon.actorInfo ? dungeon.actorInfo.fesActor : null;
            } catch (error) {
                return null;
            }
        }

        function writeFesActor(run) {
            if (!state.armed || state.lives <= 0) {
                return;
            }

            var fes = runFesActor(run);
            if (!fes) {
                return;
            }

            var P = pbdef();
            var utils = fesActorUtils();
            if (!P || !P.EAttrType || !utils || typeof utils.SetFesActorAttrByType !== "function") {
                return;
            }

            utils.SetFesActorAttrByType(fes, P.EAttrType.ExtraRebornMax, state.lives, true);
            state.lastFes = asInt(
                typeof utils.GetFesActorAttrByType === "function"
                    ? utils.GetFesActorAttrByType(fes, P.EAttrType.ExtraRebornMax, true)
                    : state.lives,
                state.lives);
        }

        function assertPlayer(battle) {
            if (!state.armed) {
                return;
            }

            // Same scope gate as the pre-step: never touch a finished session or a
            // Co-op/Team battle.
            var run = individualRun();
            if (!run || runFinished(run)) {
                return;
            }

            var attr = null;
            try {
                attr = battle && battle.Battle && battle.Battle.PlayerSelf
                    ? battle.Battle.PlayerSelf.Attr
                    : null;
            } catch (error) {
                attr = null;
            }

            if (!attr) {
                return;
            }

            state.rooms += 1;
            if (state.lives > 0
                && typeof attr.SetExtraRebornCount === "function"
                && asInt(attr.ExtraRebornCount, -1) !== state.lives) {
                attr.SetExtraRebornCount(state.lives);
            }

            state.lastPlayer = asInt(attr.ExtraRebornCount, 0);
            state.grants += 1;
            state.lastAction = "session grant lives=" + String(state.lives) +
                " extra=" + String(state.lastPlayer);

            if (state.grants === 1) {
                log("info", state.lastAction);
            }
        }

        function onPlayerLoad(battle) {
            state.calls += 1;

            var run = individualRun();
            if (!run || runFinished(run)) {
                return;
            }

            writeFesActor(run);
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
            var BattleBreed = battleBreedClass();

            state.patches.playerLoad = wrapMethod(
                BattleBreed && BattleBreed.prototype,
                "breedSelfPlayerLoad",
                "__bbeeRebornPlayerLoad",
                function (original) {
                    return function () {
                        try {
                            onPlayerLoad(this);
                        } catch (error) {
                            recordError("reborn.pre", error);
                        }

                        var result = original.apply(this, arguments);

                        try {
                            assertPlayer(this);
                        } catch (error) {
                            recordError("reborn.post", error);
                        }

                        return result;
                    };
                });

            state.patched = state.patches.playerLoad;
            return state.patched;
        }

        function installPatches() {
            try {
                return installPatchesImpl();
            } catch (error) {
                state.patched = false;
                recordError("reborn.patches", error);
                return false;
            }
        }

        function patchesStillInstalled() {
            var BattleBreed = battleBreedClass();
            return !!(BattleBreed
                && BattleBreed.prototype
                && BattleBreed.prototype.breedSelfPlayerLoad
                && BattleBreed.prototype.breedSelfPlayerLoad.__bbeeRebornPlayerLoad);
        }

        function patchParts() {
            return state.patches.playerLoad ? "playerLoad" : "none";
        }

        // ------------------------------------------------------------ public API

        function applyArm(args) {
            state.armed = !!(args && args.enabled);
            state.scope = args && args.scope ? String(args.scope) : "";
            state.lives = Math.max(0, asInt(args && args.lives, 0));

            if (!state.armed) {
                state.grants = 0;
                state.rooms = 0;
                state.lastFes = -1;
                state.lastPlayer = -1;
            }

            var patched = installPatches();
            state.lastAction = state.armed
                ? "armed lives=" + String(state.lives) + " patched=" + String(patched)
                : "disarmed";
            log("info", state.lastAction);

            return {
                ok: true,
                armed: state.armed,
                patched: patched,
                patchParts: patchParts(),
                lives: state.lives
            };
        }

        function snapshot() {
            if (state.armed && (!state.patched || !patchesStillInstalled())) {
                try {
                    installPatches();
                } catch (error) {
                    recordError("reborn.install", error);
                }
            }

            return {
                ok: true,
                version: state.version,
                armed: state.armed,
                patched: state.patched,
                patchParts: patchParts(),
                lives: state.lives,
                calls: state.calls,
                grants: state.grants,
                rooms: state.rooms,
                lastFes: state.lastFes,
                lastPlayer: state.lastPlayer,
                errors: state.errors,
                lastError: state.lastError,
                lastAction: state.lastAction
            };
        }

        try {
            installPatches();
        } catch (error) {
            recordError("reborn.install", error);
        }

        return {
            arm: applyArm,
            apply: applyArm,
            state: snapshot
        };
    });
})(globalThis.bbee && globalThis.bbee.ap);
