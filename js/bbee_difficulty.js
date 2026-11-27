// @version 2
// bbee_difficulty.js — Normal/Advanced/Extreme availability for V1 (#87).
//
// Installed after bbee_bootstrap.js in the same Puerts environment. It owns only the
// difficulty *availability* contract:
//   * add Normal, Advanced (internal Master) and Extreme (internal Expert) to
//     `ModelPlayer.baseInfo.availableMode` when missing;
//   * mirror the complete list into `DB.Heat.AvailableMode`, because the lobby
//     pedestal and `HeatChooseDifficulty` read the DB, not the model;
//   * refresh the client save once per changed batch;
//   * expose the mode state for diagnostics.
//
// Heat training, heat presets, the Expert default, the read-only heat menu and the
// save-and-exit guards belong to the V1.1 difficulty-lock issue. This file never
// touches `heatRecord`, never selects a mode and never patches the heat menu.

"use strict";

(function (ap) {
    if (!ap || typeof ap.register !== "function") {
        return;
    }

    // A plugin reload reuses the runtime and the prototype patches stay installed.
    if (typeof ap.getModule === "function" && ap.getModule("difficulty")) {
        return;
    }

    ap.register("difficulty", function (runtime) {
        var state = {
            version: "2",
            armed: false,
            patched: false,
            loginSeen: false,
            applied: false,
            busy: false,
            savePending: false,
            sessionKey: "",
            plan: { seed: "", team: -1, slot: -1, slotName: "" },
            planSignature: "",
            modesAdded: 0,
            dbModesAdded: 0,
            applies: 0,
            saves: 0,
            errors: 0,
            diagnosticErrors: 0,
            lastError: "",
            lastAction: "",
            lastDecision: null
        };

        var bridgeType = null;
        var bridgeFailedAt = 0;
        var resolved = null;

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
                // The injected type is registered before the JS install; retry later.
            }

            bridgeFailedAt = now;
            return null;
        }

        function log(level, message) {
            var text = "[Difficulty] " + String(message || "");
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

        function recordDiagnosticError(error) {
            state.diagnosticErrors += 1;
            if (state.diagnosticErrors === 1) {
                recordError("difficulty.diagnostics", error);
            }
        }

        // ------------------------------------------------------------ game modules

        function playerType() {
            var module = tryRequire("Server/Model/Player");
            return module
                && (module.ModelPlayer
                    || (module.default && module.default.ModelPlayer)
                    || (typeof module.default === "function" ? module.default : null)
                    || (typeof module === "function" ? module : null))
                || null;
        }

        function playerInstance() {
            var type = playerType();
            return type && type.Instance ? type.Instance : null;
        }

        function db() {
            var binding = tryRequire("DataBinding");
            return binding && (binding.DB || (binding.default && binding.default.DB)) || null;
        }

        function pbdef() {
            return unwrap(tryRequire("Gen/pbdef"));
        }

        function xlsx() {
            return unwrap(tryRequire("Gen/Xlsx"));
        }

        function saveManager() {
            return unwrap(tryRequire("Manager/TsDataSaveManager"));
        }

        function guideManagerType() {
            return unwrap(tryRequire("GamePlay/Guide/GuideManager"));
        }

        function modules() {
            if (resolved) {
                return resolved;
            }

            var player = playerInstance();
            var binding = db();
            var P = pbdef();
            var X = xlsx();
            if (!player || !binding || !binding.Heat || !P || !P.EBreedDungeonMode || !X) {
                return null;
            }

            resolved = {
                player: player,
                db: binding,
                pbdef: P,
                xlsx: X
            };
            return resolved;
        }

        function modeName(value) {
            var P = pbdef();
            if (P && P.EBreedDungeonMode && P.EBreedDungeonMode[value]) {
                return P.EBreedDungeonMode[value];
            }
            return String(value);
        }

        function saveLoaded() {
            var DSM = saveManager();
            return !!(DSM && DSM.loaded === true);
        }

        // ------------------------------------------------------------ mode lists

        function requiredModes() {
            var P = pbdef();
            if (!P || !P.EBreedDungeonMode) {
                return [];
            }

            var wanted = [
                P.EBreedDungeonMode.Normal,
                P.EBreedDungeonMode.Master,
                P.EBreedDungeonMode.Expert
            ];
            var result = [];
            for (var index = 0; index < wanted.length; index++) {
                if (typeof wanted[index] === "number" && result.indexOf(wanted[index]) < 0) {
                    result.push(wanted[index]);
                }
            }
            return result;
        }

        function modelModes() {
            try {
                var player = playerInstance();
                if (!player || typeof player.GetDungeonAvailableMode !== "function") {
                    return [];
                }
                return player.GetDungeonAvailableMode() || [];
            } catch (error) {
                recordDiagnosticError(error);
                return [];
            }
        }

        function dbModes() {
            try {
                var binding = db();
                var value = binding && binding.Heat && binding.Heat.AvailableMode
                    ? binding.Heat.AvailableMode.Value
                    : null;
                if (!value || typeof value.length !== "number") {
                    return [];
                }
                var result = [];
                for (var index = 0; index < value.length; index++) {
                    result.push(value[index]);
                }
                return result;
            } catch (error) {
                recordDiagnosticError(error);
                return [];
            }
        }

        function names(values) {
            var result = [];
            for (var index = 0; index < values.length; index++) {
                result.push(modeName(values[index]));
            }
            return result;
        }

        function missing(present, wanted) {
            var result = [];
            for (var index = 0; index < wanted.length; index++) {
                if (present.indexOf(wanted[index]) < 0) {
                    result.push(wanted[index]);
                }
            }
            return result;
        }

        function ensureModelModes(player, wanted) {
            if (!player || typeof player.AddDungeonAvailableMode !== "function"
                || typeof player.GetDungeonAvailableMode !== "function") {
                return 0;
            }

            var present = player.GetDungeonAvailableMode() || [];
            var absent = missing(present, wanted);
            for (var index = 0; index < absent.length; index++) {
                player.AddDungeonAvailableMode(absent[index]);
            }
            return absent.length;
        }

        function ensureDbModes(binding, wanted) {
            if (!binding || !binding.Heat || !binding.Heat.AvailableMode) {
                return 0;
            }

            var present = dbModes();
            var absent = missing(present, wanted);
            if (absent.length === 0) {
                return 0;
            }

            var next = present.slice(0);
            for (var index = 0; index < absent.length; index++) {
                next.push(absent[index]);
            }
            binding.Heat.AvailableMode.Value = next;
            return absent.length;
        }

        // ------------------------------------------------------------ application

        function syncSession() {
            try {
                var lifecycle = runtime && runtime.lifecycle;
                if (!lifecycle) {
                    return;
                }

                var key = String(lifecycle.loads || 0) + "|" + String(lifecycle.slot || "");
                if (key === state.sessionKey) {
                    return;
                }

                state.sessionKey = key;
                state.loginSeen = false;
                state.applied = false;
                state.savePending = false;
                state.busy = false;
                state.lastDecision = null;
            } catch (error) {
                recordError("difficulty.session", error);
            }
        }

        function applyModes(source) {
            if (!state.armed) {
                return { applied: false, decision: "disabled", reason: "Archipelago is inactive" };
            }
            if (!saveLoaded()) {
                return { applied: false, decision: "wait-for-save", reason: "the save is not loaded" };
            }
            if (!state.loginSeen) {
                return { applied: false, decision: "wait-for-login", reason: "the login seam has not run" };
            }

            var mods = modules();
            if (!mods) {
                return { applied: false, decision: "wait-for-module", reason: "the player/DB modules are unavailable" };
            }

            try {
                var wanted = requiredModes();
                if (wanted.length === 0) {
                    return { applied: false, decision: "wait-for-tables", reason: "the mode table is not loaded" };
                }

                var modelAdded = ensureModelModes(mods.player, wanted);
                var dbAdded = ensureDbModes(mods.db, wanted);
                var changed = modelAdded > 0 || dbAdded > 0;

                state.modesAdded += modelAdded;
                state.dbModesAdded += dbAdded;
                state.applied = true;
                state.lastDecision = {
                    source: source,
                    decision: changed ? "modes" : "ready",
                    at: Date.now()
                };

                if (changed) {
                    state.applies += 1;
                    state.savePending = true;
                    state.lastAction = "modes model+" + modelAdded + " db+" + dbAdded
                        + " available=" + names(modelModes()).join(",");
                    log("info", "difficulty modes completed source=" + source + " " + state.lastAction);
                    trySave(source);
                } else {
                    state.lastAction = "modes already available";
                }

                return {
                    applied: changed,
                    decision: "modes",
                    mode: names(dbModes()).join(","),
                    missingModel: missing(modelModes(), wanted).length,
                    missingDb: missing(dbModes(), wanted).length,
                    saved: !state.savePending,
                    reason: changed
                        ? "Normal/Advanced/Extreme were added"
                        : "Normal/Advanced/Extreme are already available"
                };
            } catch (error) {
                recordError("difficulty.apply", error);
                return { applied: false, decision: "error", reason: errorText(error) };
            }
        }

        function trySave(source) {
            var DSM = saveManager();
            if (!DSM || DSM.loaded !== true || !DSM.Instance
                || typeof DSM.Instance.ManualSave !== "function") {
                state.savePending = true;
                return false;
            }

            if (DSM.Instance._isSaving === true) {
                state.savePending = true;
                return false;
            }

            try {
                DSM.Instance.ManualSave();
                state.savePending = false;
                state.saves += 1;
                log("info", "difficulty mode batch saved source=" + source);
                return true;
            } catch (error) {
                state.savePending = true;
                recordError("difficulty.save", error);
                return false;
            }
        }

        // ------------------------------------------------------------ login seam

        function installPatches() {
            try {
                var GM = guideManagerType();
                if (GM && GM.prototype && typeof GM.prototype.GetStatusFromServer === "function") {
                    if (!GM.prototype.GetStatusFromServer.__bbeeDifficultyWrapper) {
                        var originalStatus = GM.prototype.GetStatusFromServer;
                        var wrappedStatus = async function () {
                            // Never alter or swallow the original result/error.
                            var result = await originalStatus.apply(this, arguments);
                            try {
                                onLoginSeam(this);
                            } catch (error) {
                                recordError("difficulty.login", error);
                            }
                            return result;
                        };
                        wrappedStatus.__bbeeDifficultyWrapper = true;
                        GM.prototype.GetStatusFromServer = wrappedStatus;
                    }
                    state.patched = true;
                } else {
                    state.patched = false;
                }
            } catch (error) {
                state.patched = false;
                recordError("difficulty.patches", error);
            }

            return state.patched;
        }

        function onLoginSeam(guide) {
            syncSession();
            state.loginSeen = true;

            if (!state.armed) {
                return;
            }

            installPatches();
            applyModes("login");
        }

        // ------------------------------------------------------------ public API

        function arm(args) {
            state.armed = !!(args && args.enabled);
            state.plan = {
                seed: args && typeof args.seed === "string" ? args.seed : "",
                team: args ? asInt(args.team, -1) : -1,
                slot: args ? asInt(args.slot, -1) : -1,
                slotName: args && typeof args.slotName === "string" ? args.slotName : ""
            };

            state.planSignature = state.plan.seed + "|" + state.plan.team + "|" + state.plan.slot;
            var patched = installPatches();

            return {
                ok: true,
                armed: state.armed,
                patched: patched,
                patchParts: patched ? "login" : "none",
                plan: state.plan
            };
        }

        function ensure() {
            syncSession();

            if (!state.armed) {
                return {
                    ok: true,
                    decision: "disabled",
                    applied: false,
                    savePending: false,
                    reason: "Archipelago is inactive"
                };
            }

            if (!saveLoaded()) {
                return {
                    ok: true,
                    decision: "wait-for-save",
                    applied: false,
                    savePending: false,
                    reason: "the save is not loaded"
                };
            }

            installPatches();

            if (state.busy) {
                return {
                    ok: true,
                    decision: "busy",
                    applied: false,
                    savePending: state.savePending,
                    reason: "a difficulty pass is already running"
                };
            }

            state.busy = true;
            try {
                var outcome = applyModes("ensure");
                var saved = false;
                if (state.savePending) {
                    saved = trySave("ensure");
                }
                return {
                    ok: true,
                    decision: outcome.decision,
                    applied: !!outcome.applied,
                    saved: saved,
                    mode: outcome.mode || "",
                    missingModel: outcome.missingModel || 0,
                    missingDb: outcome.missingDb || 0,
                    savePending: state.savePending,
                    reason: outcome.reason
                };
            } finally {
                state.busy = false;
            }
        }

        function currentModeName() {
            try {
                var binding = db();
                var value = binding && binding.Heat && binding.Heat.CurBattleMode
                    ? binding.Heat.CurBattleMode.Value
                    : null;
                return value === null || value === undefined ? "" : modeName(value);
            } catch (error) {
                recordDiagnosticError(error);
                return "";
            }
        }

        function heatLevel() {
            try {
                var player = playerInstance();
                return player && player.heatRecord
                    ? asInt(player.heatRecord.currentLevel, 0)
                    : 0;
            } catch (error) {
                recordDiagnosticError(error);
                return 0;
            }
        }

        function maxPhaseFor(mode) {
            try {
                var mods = modules();
                var confs = mods && mods.xlsx.BreedDungeonConf ? mods.xlsx.BreedDungeonConf.All : [];
                for (var index = 0; index < confs.length; index++) {
                    var conf = confs[index];
                    if (conf && conf.tag === "single" && conf.mode === mode) {
                        return asInt(conf.maxPhase, 0);
                    }
                }
            } catch (error) {
                recordDiagnosticError(error);
            }
            return 0;
        }

        function snapshot() {
            syncSession();
            installPatches();

            var wanted = requiredModes();
            var model = modelModes();
            var mirrored = dbModes();
            var binding = db();
            var current = binding && binding.Heat && binding.Heat.CurBattleMode
                ? binding.Heat.CurBattleMode.Value
                : null;

            return {
                ok: true,
                version: state.version,
                armed: state.armed,
                patched: state.patched,
                patchParts: state.patched ? "login" : "none",
                loginSeen: state.loginSeen,
                applied: state.applied,
                busy: state.busy,
                savePending: state.savePending,
                plan: state.plan,
                sessionKey: state.sessionKey,
                saveLoaded: saveLoaded(),
                availableModes: names(model),
                dbAvailableModes: names(mirrored),
                missingModel: missing(model, wanted).length,
                missingDb: missing(mirrored, wanted).length,
                mode: current === null || current === undefined ? "" : modeName(current),
                maxPhase: current === null || current === undefined ? 0 : maxPhaseFor(current),
                heatLevel: heatLevel(),
                modesAdded: state.modesAdded,
                dbModesAdded: state.dbModesAdded,
                applies: state.applies,
                saves: state.saves,
                errors: state.errors,
                diagnosticErrors: state.diagnosticErrors,
                lastError: state.lastError,
                lastAction: state.lastAction
            };
        }

        // Install as early as possible. An unavailable guide module is retried on
        // every arm/snapshot/ensure call; C# keeps the plan armed until patched.
        try {
            installPatches();
        } catch (error) {
            recordError("difficulty.install", error);
        }

        return {
            arm: arm,
            ensure: ensure,
            state: snapshot
        };
    });
})(globalThis.bbee && globalThis.bbee.ap);
