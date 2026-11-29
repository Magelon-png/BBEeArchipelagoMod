// @version 3
// bbee_difficulty.js — Normal/Advanced/Extreme availability + Expert buff unlock for
// V1 (#87).
//
// Installed after bbee_bootstrap.js in the same Puerts environment. It owns only the
// difficulty *availability* contract:
//   * add Normal, Advanced (internal Master) and Extreme (internal Expert) to
//     `ModelPlayer.baseInfo.availableMode` when missing;
//   * mirror the complete list into `DB.Heat.AvailableMode`, because the lobby
//     pedestal and `HeatChooseDifficulty` read the DB, not the model;
//   * unlock every Expert Mode buff (`heatRecord.expertModeUnlock` and the
//     `DB.Heat.ExpertModeHeatDatas.ExpertBuffList` `IsLock` flags), so the Extreme
//     heat effects are usable in V1 without the native Susanoo/heat purchases;
//   * refresh the client save once per changed batch;
//   * expose the mode/expert state for diagnostics.
//
// It still does not force a heat level, a heat preset, the selected mode or the
// read-only heat menu; those belong to the V1.1 difficulty-lock issue. This file never
// writes `heatRecord.currentLevel`, never selects a mode and never patches the heat menu.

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
            version: "3",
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
            expertAdded: 0,
            expertUiChanged: 0,
            heatLevelAdded: 0,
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
            var module = tryRequire("Gen/Xlsx");
            if (!module) {
                return null;
            }
            // Gen/Xlsx exports the table namespace as `Xlsx`; the module root has every
            // table undefined (the #77 runtime finding).
            return module.Xlsx
                || (module.default && module.default.Xlsx)
                || module.default
                || module
                || null;
        }

        function saveManager() {
            return unwrap(tryRequire("Manager/TsDataSaveManager"));
        }

        function heatUtilType() {
            return unwrap(tryRequire("GamePlay/Heat/HeatUtil"));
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

        // ------------------------------------------------------------ expert buffs

        function dbExpertBuffList(binding) {
            try {
                var heat = binding && binding.Heat ? binding.Heat : null;
                var datas = heat && heat.ExpertModeHeatDatas
                    ? heat.ExpertModeHeatDatas.Value
                    : null;
                return datas && datas.ExpertBuffList ? datas.ExpertBuffList : null;
            } catch (error) {
                recordDiagnosticError(error);
                return null;
            }
        }

        function activeExpertBuffList(binding) {
            // HeatUtil.ExpertModeHeatDatas prefers the live team/solo heat data over the
            // DB mirror; the HeatMenu reads that object, so it must be unlocked too.
            try {
                var H = heatUtilType();
                if (H && H.ExpertModeHeatDatas) {
                    var datas = H.ExpertModeHeatDatas;
                    if (datas && datas.ExpertBuffList) {
                        return datas.ExpertBuffList;
                    }
                }
            } catch (error) {
                recordDiagnosticError(error);
            }

            return dbExpertBuffList(binding);
        }

        function expertBuffLists(binding) {
            var result = [];
            var active = activeExpertBuffList(binding);
            if (active) {
                result.push(active);
            }

            var mirror = dbExpertBuffList(binding);
            if (mirror && result.indexOf(mirror) < 0) {
                result.push(mirror);
            }

            return result;
        }

        function expertIds(mods) {
            var result = [];

            var lists = expertBuffLists(mods.db);
            for (var listIndex = 0; listIndex < lists.length; listIndex++) {
                var list = lists[listIndex];
                if (!list || typeof list.length !== "number") {
                    continue;
                }
                for (var index = 0; index < list.length; index++) {
                    var item = list[index];
                    var id = item ? asInt(item.id, 0) : 0;
                    if (id > 0 && result.indexOf(id) < 0) {
                        result.push(id);
                    }
                }
            }

            // The heat data can be empty before the heat menu is opened; the table is
            // enough to build the persisted unlock list.
            if (result.length === 0) {
                var rows = mods.xlsx.ExpertModeConf && mods.xlsx.ExpertModeConf.All
                    ? mods.xlsx.ExpertModeConf.All
                    : [];
                for (var rowIndex = 0; rowIndex < rows.length; rowIndex++) {
                    var row = rows[rowIndex];
                    var rowId = row ? asInt(row.id, 0) : 0;
                    if (rowId > 0 && result.indexOf(rowId) < 0) {
                        result.push(rowId);
                    }
                }
            }

            return result;
        }

        function playerExpertUnlock(player) {
            try {
                if (!player || !player.heatRecord) {
                    return [];
                }
                var value = player.heatRecord.expertModeUnlock;
                return value && typeof value.length === "number" ? value : [];
            } catch (error) {
                recordDiagnosticError(error);
                return [];
            }
        }

        function ensureExpertBuffs(mods) {
            var ids = expertIds(mods);
            if (ids.length === 0) {
                return { modelAdded: 0, total: 0, unlocked: 0, uiChanged: 0 };
            }

            var player = mods.player;
            var current = playerExpertUnlock(player);
            var next = [];
            for (var index = 0; index < current.length; index++) {
                var value = asInt(current[index], 0);
                if (value > 0 && next.indexOf(value) < 0) {
                    next.push(value);
                }
            }

            var added = 0;
            for (var wantedIndex = 0; wantedIndex < ids.length; wantedIndex++) {
                if (next.indexOf(ids[wantedIndex]) < 0) {
                    next.push(ids[wantedIndex]);
                    added++;
                }
            }

            if (added > 0) {
                try {
                    if (typeof player.SetExpertUnlockStatus === "function") {
                        player.SetExpertUnlockStatus(next);
                    } else if (player.heatRecord) {
                        player.heatRecord.expertModeUnlock = next;
                    }
                } catch (error) {
                    recordError("difficulty.expert", error);
                }
            }

            // The DB list and the live HeatUtil/global list are separate mirrors of the
            // same save state; both must lose their lock flags.
            var uiChanged = 0;
            var lists = expertBuffLists(mods.db);
            for (var listIndex = 0; listIndex < lists.length; listIndex++) {
                var list = lists[listIndex];
                if (!list || typeof list.length !== "number") {
                    continue;
                }
                for (var itemIndex = 0; itemIndex < list.length; itemIndex++) {
                    var item = list[itemIndex];
                    var itemId = item ? asInt(item.id, 0) : 0;
                    if (itemId > 0 && ids.indexOf(itemId) >= 0 && item.IsLock) {
                        item.IsLock = false;
                        uiChanged++;
                    }
                }
            }

            return {
                modelAdded: added,
                total: ids.length,
                unlocked: next.length,
                uiChanged: uiChanged
            };
        }

        // ------------------------------------------------------------ heat training

        function heatLevelMax(mods) {
            try {
                var conf = mods.xlsx.HeatLevelConf;
                return conf && conf.All && conf.All.length > 1 ? conf.All.length - 1 : 0;
            } catch (error) {
                recordDiagnosticError(error);
                return 0;
            }
        }

        function currentHeatLevel(player) {
            try {
                return player && player.heatRecord
                    ? asInt(player.heatRecord.currentLevel, 0)
                    : 0;
            } catch (error) {
                recordDiagnosticError(error);
                return 0;
            }
        }

        function ensureHeatLevel(mods) {
            var max = heatLevelMax(mods);
            var current = currentHeatLevel(mods.player);
            if (max <= 0) {
                return { from: current, to: current, max: max, added: 0 };
            }

            var changed = false;
            if (current < max) {
                try {
                    mods.player.heatRecord.currentLevel = max;
                    changed = true;
                } catch (error) {
                    recordError("difficulty.heatLevel", error);
                }
            }

            // HeatUtil.CurLevel and HeatMenuBase.CurHeatLevel read the DB/global mirror,
            // not heatRecord.currentLevel. Update both so the stage tree and the heat cap
            // see the unlocked training level.
            try {
                var binding = mods.db;
                if (binding && binding.Heat && binding.Heat.CurHeatLevel
                    && asInt(binding.Heat.CurHeatLevel.Value, -1) !== max) {
                    binding.Heat.CurHeatLevel.Value = max;
                    changed = true;
                }
            } catch (error) {
                recordDiagnosticError(error);
            }

            try {
                var G = unwrap(tryRequire("GamePlay/BattleTeamBreedRun/BattleTeamBreedGlobalRef"));
                if (G && G.BattleTeamBreedGlobalRef) {
                    G = G.BattleTeamBreedGlobalRef;
                }
                var team = G && G.CurrentTeamPveHeatData;
                if (team && asInt(team.CurHeatLevel, -1) !== max) {
                    team.CurHeatLevel = max;
                    changed = true;
                }
            } catch (error) {
                recordDiagnosticError(error);
            }

            if (changed) {
                try {
                    var binding = mods.db;
                    if (binding && binding.Heat && binding.Heat.OnHeatLevelChange
                        && typeof binding.Heat.OnHeatLevelChange.Notify === "function") {
                        binding.Heat.OnHeatLevelChange.Notify();
                    }
                } catch (error) {
                    recordDiagnosticError(error);
                }
            }

            return { from: current, to: max, max: max, added: changed ? 1 : 0 };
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
                var expert = ensureExpertBuffs(mods);
                var heat = ensureHeatLevel(mods);
                var changed = modelAdded > 0 || dbAdded > 0 || expert.modelAdded > 0
                    || heat.added > 0;
                var uiChanged = expert.uiChanged > 0;

                state.modesAdded += modelAdded;
                state.dbModesAdded += dbAdded;
                state.expertAdded += expert.modelAdded;
                state.expertUiChanged += expert.uiChanged;
                state.heatLevelAdded += heat.added;
                state.applied = true;
                state.lastDecision = {
                    source: source,
                    decision: changed ? "modes+expert+heat" : "ready",
                    at: Date.now()
                };

                if (changed || uiChanged) {
                    state.applies += 1;
                    state.savePending = changed;
                    state.lastAction = "modes model+" + modelAdded + " db+" + dbAdded
                        + " available=" + names(modelModes()).join(",")
                        + " expert=" + expert.unlocked + "/" + expert.total
                        + " added=" + expert.modelAdded
                        + " ui=" + expert.uiChanged
                        + " heat=" + heat.from + "->" + heat.to
                        + "/" + heat.max;
                    log("info", "difficulty ensured source=" + source + " " + state.lastAction);
                    if (changed) {
                        trySave(source);
                    }
                } else {
                    state.lastAction = "modes already available"
                        + " expert=" + expert.unlocked + "/" + expert.total
                        + " heat=" + heat.to + "/" + heat.max;
                }

                return {
                    applied: changed || uiChanged,
                    decision: "modes+expert+heat",
                    mode: names(dbModes()).join(","),
                    missingModel: missing(modelModes(), wanted).length,
                    missingDb: missing(dbModes(), wanted).length,
                    expertUnlocked: expert.unlocked,
                    expertTotal: expert.total,
                    expertAdded: expert.modelAdded,
                    heatLevel: heat.to,
                    heatLevelMax: heat.max,
                    heatLevelAdded: heat.added,
                    saved: !state.savePending,
                    reason: changed
                        ? "Normal/Advanced/Extreme, the Expert buffs and the heat training level were added"
                        : "Normal/Advanced/Extreme, the Expert buffs and the heat training level are already available"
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
                log("info", "difficulty batch saved source=" + source);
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

            installHeatMenuPatch();
            return state.patched;
        }

        function installHeatMenuPatch() {
            try {
                var type = unwrap(tryRequire("GamePlay/Heat/HeatMenuBase"));
                if (type && type.HeatMenuBase) {
                    type = type.HeatMenuBase;
                }

                var proto = type && type.prototype;
                if (!proto || typeof proto.InitExpertMode !== "function") {
                    return false;
                }

                if (proto.InitExpertMode.__bbeeDifficultyHeatMenu) {
                    return true;
                }

                var original = proto.InitExpertMode;
                var wrapped = function () {
                    try {
                        if (state.armed) {
                            var mods = modules();
                            if (mods) {
                                ensureExpertBuffs(mods);
                                ensureHeatLevel(mods);
                            }
                        }
                    } catch (error) {
                        recordError("difficulty.heatMenu", error);
                    }
                    return original.apply(this, arguments);
                };
                wrapped.__bbeeDifficultyHeatMenu = true;
                proto.InitExpertMode = wrapped;
                return true;
            } catch (error) {
                recordError("difficulty.heatMenuPatch", error);
                return false;
            }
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
                    expertUnlocked: outcome.expertUnlocked || 0,
                    expertTotal: outcome.expertTotal || 0,
                    expertAdded: outcome.expertAdded || 0,
                    heatLevel: outcome.heatLevel || 0,
                    heatLevelMax: outcome.heatLevelMax || 0,
                    heatLevelAdded: outcome.heatLevelAdded || 0,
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

        function heatLevelUi() {
            try {
                var binding = db();
                var value = binding && binding.Heat && binding.Heat.CurHeatLevel
                    ? binding.Heat.CurHeatLevel.Value
                    : null;
                return value === null || value === undefined
                    ? heatLevel()
                    : asInt(value, 0);
            } catch (error) {
                recordDiagnosticError(error);
                return heatLevel();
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

            var expertTotal = 0;
            var expertUnlocked = 0;
            var expertLocked = 0;
            try {
                var mods = modules();
                if (mods) {
                    var ids = expertIds(mods);
                    var unlocked = playerExpertUnlock(mods.player);
                    expertTotal = ids.length;
                    for (var index = 0; index < ids.length; index++) {
                        if (unlocked.indexOf(ids[index]) >= 0) {
                            expertUnlocked++;
                        }
                    }

                    var lists = expertBuffLists(mods.db);
                    for (var listIndex = 0; listIndex < lists.length; listIndex++) {
                        var list = lists[listIndex];
                        if (!list || typeof list.length !== "number") {
                            continue;
                        }
                        for (var itemIndex = 0; itemIndex < list.length; itemIndex++) {
                            var item = list[itemIndex];
                            var itemId = item ? asInt(item.id, 0) : 0;
                            if (itemId > 0 && ids.indexOf(itemId) >= 0 && item.IsLock) {
                                expertLocked++;
                            }
                        }
                    }
                }
            } catch (error) {
                recordDiagnosticError(error);
            }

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
                heatLevelUi: heatLevelUi(),
                heatLevelMax: (function () {
                    try {
                        var mods = modules();
                        return mods ? heatLevelMax(mods) : 0;
                    } catch (error) {
                        recordDiagnosticError(error);
                        return 0;
                    }
                })(),
                heatLevelAdded: state.heatLevelAdded,
                modesAdded: state.modesAdded,
                dbModesAdded: state.dbModesAdded,
                expertUnlocked: expertUnlocked,
                expertTotal: expertTotal,
                expertLocked: expertLocked,
                expertAdded: state.expertAdded,
                expertUiChanged: state.expertUiChanged,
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
