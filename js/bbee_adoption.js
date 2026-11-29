// @version 1
// bbee_adoption.js — read-only save snapshot for existing-save adoption (#90).
//
// Adoption is a user-consented hand-off, never a replay. This module only reads the
// loaded save and returns the facts the C# adoption policy may corroborate:
//
//   * owned actors from `baseActorPack.dict` (no grant and no revoke);
//   * the raw mind level (`consciousInfo.level`, the #77 raw prefix input);
//   * owned mind crystals from `consciousCrystalPack.dict`;
//   * the live valid tactics count from `blessSelect` + `BlessConf.All`;
//   * the distinct `BossId`s resolved from `bossRecordMap`/`dungeonBossRecordMap`
//     through `SceneStageBase.Get` (string stage keys, never parseInt);
//   * per-actor `actorRecordMap` clear aggregates (corroboration for logs only, #83).
//
// It never mutates the save, never sends an AP packet and never installs a wrapper.
// The C# side (`Adoption/ApAdoptionService.cs`) owns the consent prompt, the ledger
// rebuild, the one `ManualSave` and the summary dialog.

"use strict";

(function (ap) {
    if (!ap || typeof ap.register !== "function") {
        return;
    }

    if (typeof ap.getModule === "function" && ap.getModule("adoption")) {
        return;
    }

    ap.register("adoption", function (runtime) {
        var state = {
            version: "1",
            reads: 0,
            errors: 0,
            lastError: "",
            lastAction: "",
            lastOk: false,
            lastTablesReady: false
        };

        // ------------------------------------------------------------ helpers

        function tryRequire(name) {
            try {
                return require(name);
            } catch (error) {
                return null;
            }
        }

        function asInt(value, fallback) {
            if (typeof value === "number" && isFinite(value)) {
                return value | 0;
            }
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

        function recordError(where, error) {
            state.errors += 1;
            state.lastError = where + ": " + errorText(error);
            try {
                console.error("[Adoption] " + state.lastError);
            } catch (ignored) {
            }
        }

        function ownKeys(map) {
            var keys = [];
            if (!map || typeof map !== "object") {
                return keys;
            }
            for (var key in map) {
                if (Object.prototype.hasOwnProperty.call(map, key)) {
                    keys.push(key);
                }
            }
            return keys;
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

        function record() {
            try {
                var player = playerInstance();
                var dungeon = player && player.dungeonInfo;
                return dungeon && dungeon.record ? dungeon.record : null;
            } catch (error) {
                recordError("adoption.record", error);
                return null;
            }
        }

        // ------------------------------------------------------------ save readers

        function ownedActors() {
            try {
                var player = playerInstance();
                var dict = player && player.baseActorPack && player.baseActorPack.dict;
                var actors = [];
                var seen = {};
                var keys = ownKeys(dict);
                for (var index = 0; index < keys.length; index++) {
                    var actorId = asInt(keys[index], 0);
                    if (actorId > 0 && !seen[actorId]) {
                        seen[actorId] = true;
                        actors.push(actorId);
                    }
                }
                return actors;
            } catch (error) {
                recordError("adoption.actors", error);
                return [];
            }
        }

        function rawMindLevel() {
            try {
                var player = playerInstance();
                return player && player.consciousInfo
                    ? asInt(player.consciousInfo.level, 0)
                    : 0;
            } catch (error) {
                recordError("adoption.mind", error);
                return 0;
            }
        }

        function ownedCrystals() {
            try {
                var player = playerInstance();
                var pack = player && player.consciousCrystalPack;
                var dict = pack && pack.dict;
                var crystals = [];
                var seen = {};
                var keys = ownKeys(dict);
                for (var index = 0; index < keys.length; index++) {
                    var entry = dict[keys[index]];
                    var id = asInt(entry && entry.id, asInt(keys[index], 0));
                    if (id > 0 && !seen[id]) {
                        seen[id] = true;
                        crystals.push(id);
                    }
                }
                return crystals;
            } catch (error) {
                recordError("adoption.crystals", error);
                return [];
            }
        }

        function tactics() {
            var result = { validTotal: 0, collected: 0, ready: false };
            try {
                var X = xlsx();
                var rows = X && X.BlessConf && X.BlessConf.All;
                if (!rows || typeof rows.length !== "number" || rows.length === 0) {
                    return result;
                }

                var save = record();
                var map = save ? save.blessSelect : null;
                var valid = {};
                var collected = 0;
                for (var index = 0; index < rows.length; index++) {
                    var row = rows[index];
                    if (!row || row.invalid) {
                        continue;
                    }

                    var id = asInt(row.id, 0);
                    if (id <= 0 || valid[id]) {
                        continue;
                    }

                    valid[id] = true;
                    result.validTotal += 1;
                    if (map && asInt(map[id], 0) > 0) {
                        collected += 1;
                    }
                }

                result.collected = collected;
                result.ready = true;
                return result;
            } catch (error) {
                recordError("adoption.tactics", error);
                return result;
            }
        }

        function resolveBossId(stageKey) {
            var key = stageKey == null ? "" : String(stageKey);
            if (!key) {
                return 0;
            }

            var X = xlsx();
            var table = X && X.SceneStageBase;
            if (!table || typeof table.Get !== "function") {
                return 0;
            }

            try {
                // `stageIdx` is a string stage key (`Stage05/boss_suea`); parseInt
                // resolves nothing (discovery 24 §4.3). Follow RelatedSceneName so the
                // boss_suea/boss_sueam variants collapse to one BossId.
                var row = table.Get(key);
                if (row && row.RelatedSceneName && String(row.RelatedSceneName).length) {
                    row = table.Get(String(row.RelatedSceneName));
                }
                return row ? asInt(row.BossId, 0) : 0;
            } catch (error) {
                recordError("adoption.bossId", error);
                return 0;
            }
        }

        function bossIds(save, tablesReady) {
            var found = [];
            var seen = {};

            function addStage(stageKey) {
                if (!tablesReady) {
                    return;
                }
                var bossId = resolveBossId(stageKey);
                if (bossId > 0 && !seen[bossId]) {
                    seen[bossId] = true;
                    found.push(bossId);
                }
            }

            try {
                if (!save) {
                    return found;
                }

                var stages = ownKeys(save.bossRecordMap);
                for (var index = 0; index < stages.length; index++) {
                    addStage(stages[index]);
                }

                // dungeonBossRecordMap is dungeonId -> { map: { stageKey: record } }.
                // Some game builds expose the inner map directly; accept both shapes.
                var dungeons = save.dungeonBossRecordMap;
                var dungeonKeys = ownKeys(dungeons);
                for (var d = 0; d < dungeonKeys.length; d++) {
                    var entry = dungeons[dungeonKeys[d]];
                    var inner = entry && entry.map ? entry.map : entry;
                    var innerKeys = ownKeys(inner);
                    for (var i = 0; i < innerKeys.length; i++) {
                        addStage(innerKeys[i]);
                    }
                }
            } catch (error) {
                recordError("adoption.bosses", error);
            }

            return found;
        }

        function clearRecords(save) {
            var clears = [];
            try {
                if (!save) {
                    return clears;
                }

                var map = save.actorRecordMap;
                var keys = ownKeys(map);
                for (var index = 0; index < keys.length; index++) {
                    var entry = map[keys[index]];
                    var actorId = asInt(entry && entry.id, asInt(keys[index], 0));
                    if (actorId <= 0) {
                        continue;
                    }
                    clears.push({
                        actorId: actorId,
                        finishTimes: asInt(entry && entry.finishTimes, 0)
                    });
                }
            } catch (error) {
                recordError("adoption.clears", error);
            }
            return clears;
        }

        // ------------------------------------------------------------ public API

        function read() {
            state.reads += 1;
            state.lastOk = false;

            try {
                var player = playerInstance();
                if (!player) {
                    state.lastAction = "player model unavailable";
                    return {
                        ok: false,
                        reason: "player-model-unavailable",
                        errors: state.errors,
                        lastError: state.lastError,
                        lastAction: state.lastAction
                    };
                }

                var save = record();
                var tacticData = tactics();
                var X = xlsx();
                var tablesReady = !!(
                    X
                    && X.SceneStageBase
                    && typeof X.SceneStageBase.Get === "function"
                    && tacticData.ready
                );

                var actors = ownedActors();
                var crystals = ownedCrystals();
                var bosses = bossIds(save, tablesReady);
                var clears = clearRecords(save);

                state.lastOk = true;
                state.lastTablesReady = tablesReady;
                state.lastAction = "read actors=" + actors.length +
                    " raw=" + rawMindLevel() +
                    " crystals=" + crystals.length +
                    " tactics=" + tacticData.collected + "/" + tacticData.validTotal +
                    " bosses=" + bosses.length +
                    " clears=" + clears.length +
                    " tables=" + tablesReady;

                return {
                    ok: true,
                    version: state.version,
                    isNew: runtime && runtime.lifecycle ? runtime.lifecycle.isNew : null,
                    ownedActors: actors,
                    rawMindLevel: rawMindLevel(),
                    ownedCrystals: crystals,
                    validTactics: tacticData.validTotal,
                    collectedTactics: tacticData.collected,
                    bossIds: bosses,
                    clears: clears,
                    tablesReady: tablesReady,
                    saveSeen: !!save,
                    errors: state.errors,
                    lastError: state.lastError,
                    lastAction: state.lastAction
                };
            } catch (error) {
                recordError("adoption.read", error);
                state.lastAction = "read failed";
                return {
                    ok: false,
                    reason: "read-failed",
                    errors: state.errors,
                    lastError: state.lastError,
                    lastAction: state.lastAction
                };
            }
        }

        function snapshot() {
            return {
                ok: state.lastOk,
                version: state.version,
                reads: state.reads,
                tablesReady: state.lastTablesReady,
                errors: state.errors,
                lastError: state.lastError,
                lastAction: state.lastAction
            };
        }

        return {
            read: read,
            state: snapshot
        };
    });
})(globalThis.bbee && globalThis.bbee.ap);
