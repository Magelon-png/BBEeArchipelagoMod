// @version 1
// bbee_tactics.js — V1 tactics-collected threshold checks (#84).
//
// Tactics (the in-run blesses) are a save-global collection stored in
// `dungeonInfo.record.blessSelect` as `blessId -> highest quality`. V1 exposes ten fixed
// shared thresholds (15, 30, ... 150). The count is the live valid set:
//
//     Xlsx.BlessConf.All.filter(row => !row.invalid)
//         .filter(row => blessSelect[row.id] > 0).length
//
// The offline dump has 298 valid rows and the live build 297; the implementation always
// counts the live table and never copies the dump's number. Invalid rows never count, and a
// legacy key with quality 0 is not collected. A duplicate/re-selected tactic does not change
// the count.
//
// The primary seam is `ModelPlayer.prototype.UpdateBlessRecord` (the server method called by
// `selectBless` and `BreedDungeonBalance`). The follow-up `UnlockBless()` bulk path fills every
// missing row; the wrapper only re-reads the resulting count, so a bulk unlock adopts at most
// the crossed thresholds instead of generating one event per tactic. The 1 Hz `tactics.state`
// call runs the same read, so a missed wrapper or a restored save is still adopted. Every
// patch is inert while `armed=false`, and no return value is changed.

"use strict";

(function (ap) {
    if (!ap || typeof ap.register !== "function") {
        return;
    }

    if (typeof ap.getModule === "function" && ap.getModule("tactics")) {
        return;
    }

    ap.register("tactics", function (runtime) {
        var state = {
            version: "1",
            armed: false,
            thresholds: [],
            patched: false,
            patches: {
                updateBless: false,
                unlockBless: false
            },
            validTotal: 0,
            collected: 0,
            crossed: [],
            saveSeen: false,
            updateSeen: false,
            bulkSeen: false,
            refreshSource: "none",
            lastLoggedCount: -1,
            lastLoggedValid: -1,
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
            var text = "[Tactics] " + String(message || "");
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

        function modelPlayerClass() {
            var module = tryRequire("Server/Model/Player");
            if (!module) {
                return null;
            }

            return module.ModelPlayer
                || (module.default && module.default.ModelPlayer)
                || (typeof module.default === "function" ? module.default : null)
                || (typeof module === "function" ? module : null)
                || null;
        }

        function playerInstance() {
            var type = modelPlayerClass();
            return type && type.Instance ? type.Instance : null;
        }

        function db() {
            var binding = tryRequire("DataBinding");
            return binding && (binding.DB || (binding.default && binding.default.DB)) || null;
        }

        function xlsx() {
            var module = tryRequire("Gen/Xlsx");
            if (!module) {
                return null;
            }
            // Gen/Xlsx exports the table namespace as `Xlsx` (the #77 runtime finding).
            return module.Xlsx
                || (module.default && module.default.Xlsx)
                || module.default
                || null;
        }

        // ------------------------------------------------------------ collection read

        function validIds() {
            var X = xlsx();
            var rows = X && X.BlessConf && X.BlessConf.All;
            if (!rows || typeof rows.length !== "number" || rows.length === 0) {
                // The table is not loaded yet; this is not "zero valid tactics".
                return null;
            }

            var ids = [];
            for (var index = 0; index < rows.length; index++) {
                var row = rows[index];
                if (!row || row.invalid) {
                    continue;
                }

                var id = asInt(row.id, 0);
                if (id > 0) {
                    ids.push(id);
                }
            }
            return ids;
        }

        function blessSelectMap() {
            try {
                var player = playerInstance();
                var info = player && player.dungeonInfo;
                var map = info && info.record ? info.record.blessSelect : null;
                if (map && typeof map === "object") {
                    return { map: map, source: "player" };
                }
            } catch (error) {
                recordError("tactics.player", error);
            }

            try {
                var D = db();
                var node = D && D.Player && D.Player.BreedDungeon;
                var value = node && node.Value;
                var record = value && value.record;
                var map = record ? record.blessSelect : null;
                if (map && typeof map === "object") {
                    return { map: map, source: "db" };
                }
            } catch (error) {
                recordError("tactics.db", error);
            }

            return null;
        }

        function countValid(ids, map) {
            var seen = {};
            var count = 0;
            for (var index = 0; index < ids.length; index++) {
                var id = ids[index];
                var key = String(id);
                if (seen[key]) {
                    continue;
                }
                seen[key] = true;
                if (asInt(map[key], 0) > 0) {
                    count += 1;
                }
            }
            return count;
        }

        function crossedOf(count) {
            var crossed = [];
            for (var index = 0; index < state.thresholds.length; index++) {
                var threshold = state.thresholds[index];
                if (threshold <= count) {
                    crossed.push(threshold);
                }
            }
            return crossed;
        }

        function describeIds(ids) {
            return ids.length === 0 ? "[]" : "[" + ids.join(",") + "]";
        }

        function refresh(source) {
            if (!state.armed) {
                return state;
            }

            state.refreshSource = source || "poll";
            try {
                var ids = validIds();
                if (!ids) {
                    return state;
                }

                var mapping = blessSelectMap();
                state.saveSeen = !!mapping;
                state.validTotal = ids.length;
                state.collected = mapping ? countValid(ids, mapping.map) : 0;
                state.crossed = crossedOf(state.collected);

                var changed = state.collected !== state.lastLoggedCount
                    || state.validTotal !== state.lastLoggedValid;
                if (changed) {
                    state.lastLoggedCount = state.collected;
                    state.lastLoggedValid = state.validTotal;
                    log("info",
                        "tactics count collected=" + state.collected +
                        " valid=" + state.validTotal +
                        " crossed=" + describeIds(state.crossed) +
                        " source=" + state.refreshSource +
                        (mapping ? "" : " (save map not visible)"));
                }

                state.lastAction = "count " + state.collected + "/" + state.validTotal +
                    " crossed " + describeIds(state.crossed) +
                    " source " + state.refreshSource;
            } catch (error) {
                recordError("tactics.refresh", error);
            }

            return state;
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
                recordError("tactics.patches", error);
                return false;
            }
        }

        function installPatchesImpl() {
            var ModelPlayer = modelPlayerClass();
            var proto = ModelPlayer && ModelPlayer.prototype;

            // -- primary seam: the server method records each newly selected tactic. The
            // postfix only re-reads the count; the return value is unchanged.
            state.patches.updateBless = wrapMethod(
                proto,
                "UpdateBlessRecord",
                "__bbeeTacticsUpdateBless",
                function (original) {
                    return function () {
                        var result = original.apply(this, arguments);
                        if (state.armed) {
                            state.updateSeen = true;
                            refresh("updateBlessRecord");
                        }
                        return result;
                    };
                });

            // -- bulk/GM path: fills every missing row. It must adopt the resulting count,
            // never one event per filled key.
            state.patches.unlockBless = wrapMethod(
                proto,
                "UnlockBless",
                "__bbeeTacticsUnlockBless",
                function (original) {
                    return function () {
                        var result = original.apply(this, arguments);
                        if (state.armed) {
                            state.bulkSeen = true;
                            refresh("unlockBless");
                            log("info",
                                "bulk UnlockBless observed; thresholds are adopted from the " +
                                "resulting count");
                        }
                        return result;
                    };
                });

            // The server model may load after the first arm. The 1 Hz poll is already a
            // fallback, so a missing wrapper does not block the checks.
            state.patched = state.patches.updateBless;
            return state.patched;
        }

        function patchesStillInstalled() {
            var ModelPlayer = modelPlayerClass();
            var proto = ModelPlayer && ModelPlayer.prototype;
            return !!(proto
                && proto.UpdateBlessRecord
                && proto.UpdateBlessRecord.__bbeeTacticsUpdateBless);
        }

        function unlockPatchPending() {
            return !!modelPlayerClass()
                && !state.patches.unlockBless;
        }

        function patchParts() {
            var parts = [];
            if (state.patches.updateBless)
                parts.push("updateBless");
            if (state.patches.unlockBless)
                parts.push("unlockBless");
            return parts.length > 0 ? parts.join(",") : "none";
        }

        // ------------------------------------------------------------ public API

        function applyTactics(args) {
            state.armed = !!(args && args.enabled);
            state.updateSeen = false;
            state.bulkSeen = false;
            state.lastLoggedCount = -1;
            state.lastLoggedValid = -1;

            var thresholds = args && Array.isArray(args.thresholds) ? args.thresholds : [];
            state.thresholds = [];
            for (var index = 0; index < thresholds.length; index++) {
                var threshold = asInt(thresholds[index], 0);
                if (threshold > 0) {
                    state.thresholds.push(threshold);
                }
            }
            state.thresholds.sort(function (left, right) {
                return left - right;
            });

            var patched = installPatches();
            refresh("arm");

            state.lastAction = state.armed
                ? "armed thresholds=" + describeIds(state.thresholds)
                : "disarmed";
            log("info", state.lastAction);

            return {
                ok: true,
                armed: state.armed,
                patched: patched,
                patchParts: patchParts(),
                thresholds: state.thresholds.slice(0),
                validTotal: state.validTotal,
                collected: state.collected,
                crossed: state.crossed.slice(0),
                saveSeen: state.saveSeen
            };
        }

        function snapshot() {
            // Game modules can load after the first arm; re-run the idempotent installer so
            // a late `ModelPlayer` is still wrapped. The poll read below does not depend on
            // the wrappers.
            if (state.armed
                && (!state.patched
                    || !patchesStillInstalled()
                    || unlockPatchPending())) {
                try {
                    installPatches();
                } catch (error) {
                    recordError("tactics.install", error);
                }
            }

            if (state.armed) {
                refresh("poll");
            }

            return {
                ok: true,
                version: state.version,
                armed: state.armed,
                patched: state.patched,
                patchParts: patchParts(),
                thresholds: state.thresholds.slice(0),
                validTotal: state.validTotal,
                collected: state.collected,
                crossed: state.crossed.slice(0),
                saveSeen: state.saveSeen,
                updateSeen: state.updateSeen,
                bulkSeen: state.bulkSeen,
                refreshSource: state.refreshSource,
                errors: state.errors,
                lastError: state.lastError,
                lastAction: state.lastAction
            };
        }

        try {
            installPatches();
        } catch (error) {
            recordError("tactics.install", error);
        }

        return {
            arm: applyTactics,
            apply: function () {
                refresh("apply");
                return snapshot();
            },
            state: snapshot
        };
    });
})(globalThis.bbee && globalThis.bbee.ap);
