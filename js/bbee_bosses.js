// @version 6
// bbee_bosses.js — V1 boss completion checks (#82), the #146 sibling credit, the #154
// combined zone-3 boss credit, the #152 Extreme→Advanced crystal credit and the #186
// per-run zone 1–4 boss route pin.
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
//
// v5 (#186) pins the zone 1–4 boss route at the start of an AP-armed individual Mind
// Training session. `BreedDungeonEnter` post computes every zone `Boss` room choice from
// the game's own `PseudoRandomGenerator` sequence, commits the route to the save ledger and
// `randomStageIdx` returns the pinned stage key when the room is entered. The phase-3
// theme branch is precomputed per theme; the selected theme uses its own entry. The phase
// 5/6 shared bosses (Susanoo, Take-Mikazuchi, Izanami) are deliberately excluded.
//
// v6 narrows the pin to the same individual-session gate as the compute path: a
// Co-op/Team (or any non single/newbie) model inherits the wrapped `randomStageIdx` and
// must keep the vanilla roll even while an individual route is armed. The first Boss room
// of a phase now mirrors vanilla's `mustStageList` pool order (vanilla only rolls
// `stageList` when that list is empty).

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
            version: "6",
            armed: false,
            shared: {},
            zoneBosses: {},
            combined: {},
            patched: false,
            patches: {
                finishStage: false,
                reward: false,
                bossRecord: false,
                routeEnter: false,
                routeStage: false
            },
            route: null,
            persistedRoute: null,
            routeScope: "",
            routeSource: "none",
            routePatched: false,
            routeDirty: false,
            routeCommits: 0,
            routePins: 0,
            routeMisses: 0,
            lastRoutePinKey: "",
            lastRouteAction: "",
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

        function emitEvent(message, key, json, type) {
            if (!runtime || typeof runtime.push !== "function") {
                return false;
            }

            try {
                runtime.push(type || "Boss", message, key, JSON.stringify(json));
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

        // ------------------------------------------------------------ boss route (#186)

        function asNumber(value, fallback) {
            if (typeof value === "number" && isFinite(value))
                return value;
            if (typeof value === "string" && value.length > 0) {
                var parsed = Number(value);
                return isFinite(parsed) ? parsed : fallback;
            }
            return fallback;
        }

        function pbdef() {
            var module = tryRequire("Gen/pbdef");
            return module || null;
        }

        function coreUtil() {
            var module = tryRequire("Core/Util");
            if (!module) {
                return null;
            }
            return module.U || (module.default && module.default.U) || null;
        }

        function breedDungeonClass() {
            var module = tryRequire("Server/Model/BreedDungeon");
            if (!module) {
                return null;
            }
            return module.ModelBreedDungeon
                || (module.default && module.default.ModelBreedDungeon)
                || null;
        }

        function preparePhases() {
            var module = tryRequire("Server/Model/BreedDungeonPreparePhases");
            if (!module) {
                return null;
            }
            var Type = module.ModelBreedDungeonPreparePhases
                || (module.default && module.default.ModelBreedDungeonPreparePhases)
                || null;
            return Type && Type.Instance && Type.Instance.Data
                ? Type.Instance.Data.preparePhases
                : null;
        }

        function liveDungeonModel() {
            var Type = breedDungeonClass();
            if (!Type || !Type.Instance) {
                return null;
            }
            return Type.Instance;
        }

        // The game has no stable cross-restart run id: `baseInfo.seed` is 0 for
        // single-player and `beginTimestamp` is rewritten on load and every room finish
        // (discovery 40). The route therefore owns a mod-generated key that is committed
        // with it and reused by the restore arm.
        function newRunKey(model) {
            var base = model && model.baseInfo;
            var actorId = asInt(base && base.actorId, 0);
            var random = Math.floor(Math.random() * 1000000000);
            return "run-" + String(Date.now()) + "-" + String(actorId) + "-" + String(random);
        }

        function routeSeedOf(model) {
            var base = model && model.baseInfo;
            var seed = asNumber(base && base.seed, 0);
            if (seed > 0) {
                return seed;
            }
            // Vanilla's PseudoRandomGenerator seeds from the clock when the dungeon seed is
            // absent. An AP run must still be stable across the room-finish boundary, so use
            // the run start identity instead and log it once.
            var fallback = asNumber(base && base.beginTimestamp, 0);
            if (fallback > 0) {
                return fallback;
            }
            return Math.max(1, asNumber(base && base.actorId, 1) * 1000003 + 17);
        }

        function isBossRoomType(roomType) {
            return roomType === BOSS_ROOM || roomType === FINAL_BOSS_ROOM;
        }

        function roomConfigOf(model, roomType, theme, stageIndex) {
            var X = xlsx();
            var conf = X && X.BreedDungeonRoomConf;
            if (!conf || typeof conf.Get !== "function") {
                return null;
            }

            var row = null;
            try {
                row = conf.Get(roomType, theme, stageIndex);
            } catch (error) {
                return null;
            }
            if (!row) {
                return null;
            }

            // Mirror the native PhemeReplace pass (`refreshRoomsBaseInfo`).
            var P = pbdef();
            var replaceType = P && P.EBreedDungeonFunction
                ? P.EBreedDungeonFunction.PhemeReplace
                : undefined;
            if (replaceType === undefined || !model || typeof model.dungeonFunctions !== "function") {
                return row;
            }

            try {
                var functions = model.dungeonFunctions(replaceType) || [];
                for (var index = 0; index < functions.length; index++) {
                    var replace = functions[index] && functions[index].phemeReplace;
                    if (!replace || replace.roomType !== roomType || replace.oldTheme !== theme) {
                        continue;
                    }
                    var replaced = conf.Get(roomType, replace.newTheme, row.stageIndex);
                    if (replaced) {
                        return replaced;
                    }
                }
            } catch (error) {
                // A missing function table is a late-load state; the base row is enough.
            }

            return row;
        }

        function stageRowsOf(ids) {
            var X = xlsx();
            var table = X && X.SceneStageBase;
            var rows = [];
            if (!table || typeof table.Get !== "function" || !ids) {
                return rows;
            }

            for (var index = 0; index < ids.length; index++) {
                var id = ids[index];
                if (id === undefined || id === null) {
                    continue;
                }
                try {
                    var row = table.Get(String(id));
                    if (row) {
                        rows.push(row);
                    }
                } catch (error) {
                    // Skip a stage id the installed build does not know.
                }
            }

            return rows;
        }

        function bossIdOfRow(row) {
            var X = xlsx();
            var table = X && X.SceneStageBase;
            if (!row || !table || typeof table.Get !== "function") {
                return 0;
            }

            try {
                var resolved = row;
                if (row.RelatedSceneName && String(row.RelatedSceneName).length > 0) {
                    var related = table.Get(String(row.RelatedSceneName));
                    if (related) {
                        resolved = related;
                    }
                }
                return asInt(resolved.BossId, 0);
            } catch (error) {
                return 0;
            }
        }

        function killedBossIds(model) {
            var result = [];
            var killed = model && model.rewardInfo ? model.rewardInfo.dungeonBossKilled : null;
            if (!killed || !killed.length) {
                return result;
            }

            for (var index = 0; index < killed.length; index++) {
                var bossId = bossIdOf(killed[index]);
                if (bossId > 0 && result.indexOf(bossId) < 0) {
                    result.push(bossId);
                }
            }
            return result;
        }

        function bossNameOf(bossId) {
            var U = coreUtil();
            if (U && typeof U.GetLocale === "function") {
                try {
                    var text = U.GetLocale("Monster_" + String(bossId));
                    var value = text === undefined || text === null ? "" : String(text);
                    if (value.length > 0 && value !== "Monster_" + String(bossId)) {
                        return value;
                    }
                } catch (error) {
                }
            }
            return "Boss " + String(bossId);
        }

        // The game's ServerUtils.PseudoRandomGenerator: a 1664525/1013904223 LCG with
        // float normalisation. `randomStageIdx` creates a fresh instance per boss room and
        // calls ShuffleArray then RandomChoice; reproducing that order is what makes the
        // pinned route mirror vanilla.
        function RouteRandom(seed) {
            this.seed = seed || 1;
        }

        RouteRandom.prototype.next = function () {
            this.seed = (1664525 * this.seed + 1013904223) % 4294967295;
            return this.seed / 4294967295;
        };

        RouteRandom.prototype.shuffle = function (values) {
            for (var index = values.length - 1; index > 0; index--) {
                var pick = Math.floor(this.next() * (index + 1));
                var swap = values[pick];
                values[pick] = values[index];
                values[index] = swap;
            }
        };

        RouteRandom.prototype.choice = function (values) {
            return values[Math.floor(this.next() * values.length)];
        };

        function chooseRouteEntry(model, phase, stageIndex, roomType, theme, seed) {
            var row = roomConfigOf(model, roomType, theme, stageIndex);
            if (!row) {
                return null;
            }

            // Vanilla's boss branch rolls the FIRST Boss room of a phase from
            // `mustStageList` (the room-placement call passes a "no boss room placed yet"
            // flag) and only uses `stageList` when that list is empty; a FinalBoss room
            // is placed through the plain call and rolls `stageList` first
            // (`ModelBreedDungeon.randomStageIdx`). Mirror that order so the pinned
            // route draws from the same pool vanilla would.
            var candidates;
            if (roomType === BOSS_ROOM) {
                candidates = stageRowsOf(row.mustStageList);
                if (candidates.length === 0) {
                    candidates = stageRowsOf(row.stageList);
                }
            } else {
                candidates = stageRowsOf(row.stageList);
                if (candidates.length === 0) {
                    candidates = stageRowsOf(row.mustStageList);
                }
            }
            if (candidates.length === 0) {
                return null;
            }

            // Vanilla removes bosses already killed in this run before choosing. Zone 1–4
            // pools are disjoint, so this is a no-op at session start and still correct if
            // the model is rebuilt mid-run.
            var killed = killedBossIds(model);
            var fresh = candidates.filter(function (candidate) {
                return killed.indexOf(bossIdOfRow(candidate)) < 0;
            });
            if (fresh.length > 0) {
                candidates = fresh;
            }

            var random = new RouteRandom(seed * phase);
            random.shuffle(candidates);
            var chosen = random.choice(candidates);
            if (!chosen || chosen.Idx === undefined || chosen.Idx === null) {
                return null;
            }

            var stageIdx = String(chosen.Idx);
            var bossId = bossIdOf(stageIdx);
            if (bossId <= 0) {
                return null;
            }

            return {
                phase: phase,
                stageIndex: stageIndex,
                roomType: roomType,
                theme: theme,
                stageIdx: stageIdx,
                bossId: bossId,
                name: bossNameOf(bossId)
            };
        }

        function computeRoute(model, runId) {
            if (!model || !model.baseInfo) {
                return null;
            }

            var X = xlsx();
            var dungeonConf = X && X.BreedDungeonConf;
            var phaseConf = X && X.BreedDungeonPhaseConf;
            var prepared = preparePhases();
            if (!dungeonConf || !phaseConf || !prepared || prepared.length === 0) {
                return null;
            }

            var dungeonId = asInt(model.Id, 0) || asInt(model.baseInfo.id, 0);
            var conf = null;
            try {
                conf = dungeonConf.Get(dungeonId);
            } catch (error) {
                return null;
            }
            if (!conf) {
                return null;
            }

            var maxPhase = asInt(conf.maxPhase, 0);
            var lastPhase = Math.min(4, maxPhase);
            if (lastPhase < 1) {
                return null;
            }

            var seed = routeSeedOf(model);
            var entries = [];
            var seen = {};

            for (var phase = 1; phase <= lastPhase; phase++) {
                var preparedPhase = prepared[phase - 1];
                if (!preparedPhase || !preparedPhase.roomRandomed) {
                    continue;
                }

                var phaseRow = null;
                try {
                    phaseRow = phaseConf.Get(dungeonId, phase);
                } catch (error) {
                    phaseRow = null;
                }
                var themes = phaseRow && phaseRow.themes && phaseRow.themes.length
                    ? phaseRow.themes
                    : [0];

                var stages = Object.keys(preparedPhase.roomRandomed);
                for (var stageCursor = 0; stageCursor < stages.length; stageCursor++) {
                    var stageIndex = parseInt(stages[stageCursor], 10);
                    if (!isFinite(stageIndex) || stageIndex <= 0) {
                        continue;
                    }

                    var roomList = preparedPhase.roomRandomed[stages[stageCursor]];
                    var rooms = roomList && roomList.rooms ? roomList.rooms : [];
                    for (var roomCursor = 0; roomCursor < rooms.length; roomCursor++) {
                        var roomType = asInt(rooms[roomCursor] && rooms[roomCursor].roomType, 0);
                        if (!isBossRoomType(roomType)) {
                            continue;
                        }

                        for (var themeCursor = 0; themeCursor < themes.length; themeCursor++) {
                            var theme = asInt(themes[themeCursor], 0);
                            var entry = chooseRouteEntry(
                                model,
                                phase,
                                stageIndex,
                                roomType,
                                theme,
                                seed);
                            if (!entry) {
                                continue;
                            }

                            var key = entry.phase + ":" + entry.stageIndex + ":" +
                                entry.roomType + ":" + entry.theme;
                            if (seen[key]) {
                                continue;
                            }
                            seen[key] = true;
                            entries.push(entry);
                        }
                    }
                }
            }

            if (entries.length === 0) {
                return null;
            }

            return {
                runId: runId,
                actorId: asInt(model.baseInfo.actorId, 0),
                dungeonId: dungeonId,
                modeId: asInt(model.baseInfo.mode, 0),
                seed: seed,
                entries: entries,
                source: "computed"
            };
        }

        function normalizeRoute(route) {
            if (!route || !route.runId || !Array.isArray(route.entries)) {
                return null;
            }

            var entries = [];
            for (var index = 0; index < route.entries.length; index++) {
                var entry = route.entries[index];
                if (!entry || asInt(entry.phase, 0) < 1 || asInt(entry.phase, 0) > 4) {
                    continue;
                }
                entries.push({
                    phase: asInt(entry.phase, 0),
                    stageIndex: asInt(entry.stageIndex, 0),
                    roomType: asInt(entry.roomType, 0),
                    theme: asInt(entry.theme, 0),
                    stageIdx: String(entry.stageIdx || ""),
                    bossId: asInt(entry.bossId, 0),
                    name: String(entry.name || "")
                });
            }

            if (entries.length === 0) {
                return null;
            }

            return {
                runId: String(route.runId),
                actorId: asInt(route.actorId, 0),
                dungeonId: asInt(route.dungeonId, 0),
                modeId: asInt(route.modeId, 0),
                seed: asNumber(route.seed, 0),
                entries: entries,
                source: "persisted"
            };
        }

        function routePayload(route) {
            return {
                outcome: "route",
                runId: route.runId,
                actorId: route.actorId,
                dungeonId: route.dungeonId,
                modeId: route.modeId,
                seed: route.seed,
                entries: route.entries
            };
        }

        function commitRoute(route) {
            if (!route || !route.entries || route.entries.length === 0) {
                return false;
            }

            var json = JSON.stringify(routePayload(route));
            var target = bridge();
            if (target && typeof target.BossRouteCommit === "function") {
                try {
                    if (target.BossRouteCommit(json)) {
                        state.routeDirty = false;
                        state.routeCommits += 1;
                        return true;
                    }
                } catch (error) {
                    recordError("bosses.routeCommit", error);
                }
            }

            state.routeDirty = true;
            if (emitEvent(
                "boss route " + route.runId,
                "boss-route:" + route.runId,
                routePayload(route),
                "BossRoute")) {
                state.routeDirty = false;
                state.routeCommits += 1;
                return true;
            }
            return false;
        }

        function adoptRoute(model) {
            if (!state.armed || !model) {
                return null;
            }

            // #186 scope: the pin path sees every `ModelBreedDungeon`-derived instance
            // (the Co-op/Team second model inherits the wrapped `randomStageIdx`), so the
            // same single/newbie dungeon gate as the compute path keeps those sessions on
            // the vanilla roll even while an individual route is armed.
            var conf = null;
            try {
                conf = model.conf;
            } catch (error) {
                conf = null;
            }
            if (!conf || (conf.tag !== "single" && conf.tag !== "newbie")) {
                return null;
            }

            // A restored run has no live start moment to match against; the ledger route is
            // the only source and single-player has one active run. A new run replaces it in
            // `onSessionStart` before any boss room can be entered.
            if (!state.route && state.persistedRoute) {
                state.route = state.persistedRoute;
                state.routeSource = "persisted";
            }

            return state.route;
        }

        function onSessionStart(model) {
            if (!model) {
                return;
            }

            if (!state.armed) {
                // The run can start before the first `bosses.arm`; remember it so the arm
                // can compute the route while the prepared phases are still available.
                model.__bbeeBossRoutePending = true;
                return;
            }

            model.__bbeeBossRoutePending = false;

            var conf = null;
            try {
                conf = model.conf;
            } catch (error) {
                conf = null;
            }
            if (!conf || (conf.tag !== "single" && conf.tag !== "newbie")) {
                return;
            }

            // A new run always gets a new mod-owned key and a fresh route; a restore never
            // reaches this hook and uses the persisted route from `bosses.arm`.
            var route = computeRoute(model, newRunKey(model));
            if (!route) {
                state.route = null;
                state.routeSource = "none";
                state.routeDirty = false;
                state.lastRouteAction = "route: no boss room in the prepared phases";
                return;
            }

            state.route = route;
            state.routeSource = "computed";
            state.routeDirty = false;
            state.lastRoutePinKey = "";
            commitRoute(route);
            state.lastRouteAction = "route: pinned " + route.entries.length +
                " zone boss(es) run=" + route.runId + " seed=" + route.seed;
            log("info", state.lastRouteAction);
        }

        function mobileStageIdx(stageIdx) {
            var csharp = tryRequire("csharp");
            var predef = csharp && csharp.NOAH ? csharp.NOAH.Predefine : null;
            var mobile = predef && (predef.IsMobile || predef.IsOhos);
            return mobile ? stageIdx + "_M" : stageIdx;
        }

        function routeEntryFor(model, roomConfig) {
            var route = adoptRoute(model);
            if (!route || !route.entries || route.entries.length === 0) {
                return null;
            }

            var phaseInfo = model && model.currentPhaseInfo ? model.currentPhaseInfo : null;
            var phase = asInt(phaseInfo && phaseInfo.phaseIndex, asInt(model && model.currentPhase, 0));
            var theme = asInt(phaseInfo && phaseInfo.theme, 0);
            var stageIndex = asInt(roomConfig && roomConfig.stageIndex, 0);
            var roomType = asInt(roomConfig && roomConfig.roomType, 0);

            var fallback = null;
            for (var index = 0; index < route.entries.length; index++) {
                var entry = route.entries[index];
                if (entry.phase !== phase
                    || entry.stageIndex !== stageIndex
                    || entry.roomType !== roomType) {
                    continue;
                }
                if (entry.theme === theme) {
                    return entry;
                }
                if (!fallback) {
                    fallback = entry;
                }
            }

            // A single entry for the room is unambiguous even when the theme field is not
            // populated yet; two theme variants must match exactly or vanilla runs.
            var count = 0;
            for (var cursor = 0; cursor < route.entries.length; cursor++) {
                var candidate = route.entries[cursor];
                if (candidate.phase === phase
                    && candidate.stageIndex === stageIndex
                    && candidate.roomType === roomType) {
                    count += 1;
                }
            }
            return count === 1 ? fallback : null;
        }

        function stageListContains(roomConfig, stageIdx) {
            var lists = [roomConfig && roomConfig.stageList, roomConfig && roomConfig.mustStageList];
            for (var listIndex = 0; listIndex < lists.length; listIndex++) {
                var list = lists[listIndex];
                if (!list) {
                    continue;
                }
                for (var index = 0; index < list.length; index++) {
                    if (String(list[index]) === String(stageIdx)) {
                        return true;
                    }
                }
            }
            return false;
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
            var Dungeon = breedDungeonClass();
            var dungeonProto = Dungeon && Dungeon.prototype;

            // -- #186: compute the route once the run's prepared phases exist.
            state.patches.routeEnter = wrapMethod(
                dungeonProto,
                "BreedDungeonEnter",
                "__bbeeBossesRouteEnter",
                function (original) {
                    return function () {
                        var self = this;
                        var result = original.apply(this, arguments);

                        function afterEnter() {
                            try {
                                onSessionStart(self);
                            } catch (error) {
                                recordError("bosses.routeEnter", error);
                            }
                        }

                        if (result && typeof result.then === "function") {
                            return result.then(function (value) {
                                afterEnter();
                                return value;
                            });
                        }

                        afterEnter();
                        return result;
                    };
                });

            // -- #186: return the pinned stage key for a zone Boss room instead of rolling.
            state.patches.routeStage = wrapMethod(
                dungeonProto,
                "randomStageIdx",
                "__bbeeBossesRouteStage",
                function (original) {
                    return function (roomConfig) {
                        try {
                            if (state.armed) {
                                var entry = routeEntryFor(this, roomConfig);
                                if (entry && stageListContains(roomConfig, entry.stageIdx)) {
                                    state.routePins += 1;
                                    state.lastRouteAction = "route: pinned zone " + entry.phase +
                                        " stage " + entry.stageIndex + " -> " + entry.stageIdx +
                                        " (" + entry.bossId + ")";
                                    var pinKey = entry.phase + ":" + entry.stageIndex + ":" +
                                        entry.roomType + ":" + entry.theme;
                                    if (state.lastRoutePinKey !== pinKey) {
                                        state.lastRoutePinKey = pinKey;
                                        log("info", state.lastRouteAction);
                                    }
                                    return mobileStageIdx(entry.stageIdx);
                                }
                                if (entry) {
                                    state.routeMisses += 1;
                                    state.lastRouteAction = "route: pinned stage " +
                                        entry.stageIdx + " is not in the room's stage list";
                                }
                            }
                        } catch (error) {
                            recordError("bosses.routeStage", error);
                        }

                        return original.apply(this, arguments);
                    };
                });

            state.routePatched = state.patches.routeEnter && state.patches.routeStage;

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
            var D = breedDungeonClass();
            var dungeonProto = D && D.prototype;

            return !!(proto
                && proto.RequestFinishStageData
                && proto.RequestFinishStageData.__bbeeBossesFinishStage
                && U
                && U.RequestSelectBlessReward
                && U.RequestSelectBlessReward.__bbeeBossesReward
                && dungeonProto
                && dungeonProto.BreedDungeonEnter
                && dungeonProto.BreedDungeonEnter.__bbeeBossesRouteEnter
                && dungeonProto.randomStageIdx
                && dungeonProto.randomStageIdx.__bbeeBossesRouteStage);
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

            var scope = String(args && args.scope ? args.scope : "");
            if (state.routeScope !== scope) {
                state.routeScope = scope;
                state.route = null;
                state.routeSource = "none";
                state.routeDirty = false;
            }

            state.persistedRoute = normalizeRoute(args && args.route);
            if (!state.armed) {
                state.route = null;
                state.routeSource = "none";
                state.routeDirty = false;
                state.persistedRoute = null;
            } else {
                var liveModel = liveDungeonModel();
                adoptRoute(liveModel);
                if (liveModel && liveModel.__bbeeBossRoutePending) {
                    onSessionStart(liveModel);
                }

                // The first commit can land before the ledger is loaded; retry until the
                // arm plan carries the same route.
                if (state.route
                    && state.routeSource === "computed"
                    && (!state.persistedRoute
                        || state.persistedRoute.runId !== state.route.runId)) {
                    commitRoute(state.route);
                }
            }

            var patched = installPatches();
            state.lastAction = state.armed
                ? "armed shared=" + Object.keys(state.shared).length +
                  " zoneBosses=" + Object.keys(state.zoneBosses).length +
                  " combined=" + Object.keys(state.combined).length +
                  " route=" + state.routeSource
                : "disarmed";
            log("info", state.lastAction);

            return {
                ok: true,
                armed: state.armed,
                patched: patched,
                patchParts: patchParts(),
                routePatched: state.routePatched,
                routeSource: state.routeSource,
                routeRunId: state.route ? state.route.runId : "",
                routeEntries: state.route ? state.route.entries.slice(0) : [],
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
                    || bossRecordPatchPending()
                    || !state.routePatched)) {
                try {
                    installPatches();
                } catch (error) {
                    recordError("bosses.install", error);
                }
            }

            if (state.armed) {
                if (state.routeDirty && state.route) {
                    try {
                        commitRoute(state.route);
                    } catch (error) {
                        recordError("bosses.routeRetry", error);
                    }
                }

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
                routePatched: state.routePatched,
                routeSource: state.routeSource,
                routeRunId: state.route ? state.route.runId : "",
                routeEntries: state.route ? state.route.entries.slice(0) : [],
                routeCommits: state.routeCommits,
                routePins: state.routePins,
                routeMisses: state.routeMisses,
                lastRouteAction: state.lastRouteAction,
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
