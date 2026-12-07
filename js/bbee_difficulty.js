// @version 5
// bbee_difficulty.js — Normal/Advanced/Extreme availability, Expert buff unlock and the
// progressive Entropy setup (#87, #108, #158).
//
// Installed after bbee_bootstrap.js in the same Puerts environment. It owns the
// difficulty contract:
//   * add Normal, Advanced (internal Master) and Extreme (internal Expert) to
//     `ModelPlayer.baseInfo.availableMode` when missing;
//   * mirror the complete list into `DB.Heat.AvailableMode`, because the lobby
//     pedestal and `HeatChooseDifficulty` read the DB, not the model;
//   * unlock every Expert Mode buff (`heatRecord.expertModeUnlock` and the
//     `DB.Heat.ExpertModeHeatDatas.ExpertBuffList` `IsLock` flags) and raise the
//     heat-training level;
//   * for a `progressive_entropy` seed only, apply the progressive Entropy preset at
//     login/new save, keep the player's saved unlocked mode (Extreme is the default
//     only for a new save or when no valid mode exists), rehydrate `DB.Heat` locally
//     and guard the native heat menu and model writes so a save below the preset is
//     refused;
//   * drop Item 4001/4091/4092 heat rewards at the source (the #75 AddResource firewall
//     remains the authoritative guard);
//   * expose the mode/expert/heat state for diagnostics.
//
// A `normal` seed keeps the V1 behaviour: no preset, no default-mode write and the
// native editable heat menu. The preset is a floor, not a ceiling: the player may
// redistribute the options or make the run harder. A run in progress keeps its baked
// heat/mode; the preset applies to the next run.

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
            version: "5",
            armed: false,
            forced: false,
            allowForced: false,
            model: "",
            regulators: 0,
            floorTarget: 0,
            startingMinimumEntropy: 100,
            entropyStep: 10,
            regulatorMax: 10,
            modeLadder: false,
            advancedUnlocked: false,
            normalUnlocked: false,
            patched: false,
            guards: "",
            loginSeen: false,
            applied: false,
            busy: false,
            savePending: false,
            sessionKey: "",
            plan: { seed: "", team: -1, slot: -1, slotName: "", model: "" },
            planSignature: "",
            modesAdded: 0,
            dbModesAdded: 0,
            expertAdded: 0,
            expertUiChanged: 0,
            heatLevelAdded: 0,
            presetMaster: 0,
            presetExpert: 0,
            selectedMaster: 0,
            selectedExpert: 0,
            cap: 0,
            modeSeededKey: "",
            modeDecision: -1,
            modeSource: "",
            modeWrites: 0,
            presetApplied: 0,
            heatReapplied: 0,
            heatMenuBlocked: 0,
            heatRewardsDropped: 0,
            saveBlocked: 0,
            applies: 0,
            saves: 0,
            errors: 0,
            diagnosticErrors: 0,
            lastError: "",
            lastAction: "",
            lastForcedSkip: "",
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

        // Player-facing names (AGENTS.md / LEXICON.md): the internal Master is
        // "Advanced" and the internal Expert is "Extreme". Diagnostics keep the
        // internal names; anything a player can read must use these.
        function displayModeName(value) {
            var name = modeName(value);
            if (name === "Master") {
                return "Advanced";
            }
            if (name === "Expert") {
                return "Extreme";
            }
            return name;
        }

        // Internal enum names must never reach a player-facing toast. The game
        // localizes ModeLocked_2/ModeLocked_4 with the internal names in some
        // languages, so remap the two tokens in every queued message.
        function renameModeTokens(text) {
            if (typeof text !== "string") {
                return text;
            }
            return text
                .replace(/\bMaster\b/g, "Advanced")
                .replace(/\bExpert\b/g, "Extreme");
        }

        function patchToastNames() {
            var W = windowUtilType();
            if (!W || typeof W.QueueMessages !== "function") {
                return false;
            }
            if (W.QueueMessages.__bbeeToastNames) {
                return true;
            }
            var original = W.QueueMessages;
            var wrapped = function (text, seconds) {
                return original.call(W, renameModeTokens(text), seconds);
            };
            wrapped.__bbeeToastNames = true;
            W.QueueMessages = wrapped;
            return true;
        }

        function saveLoaded() {
            var DSM = saveManager();
            return !!(DSM && DSM.loaded === true);
        }

        // ------------------------------------------------- progressive entropy (#108)

        // The reference composition's cap is the live `GetTotalHeatVal()`; the owner
        // corrected 2026-12-01: both Advanced and Extreme can select up to that cap,
        // so the old discovery 50 budget and 97/98 preset are not used.
        var HEAT_REWARD_ITEMS = [4001, 4091, 4092];

        function modeId(name) {
            var P = pbdef();
            return P && P.EBreedDungeonMode && typeof P.EBreedDungeonMode[name] === "number"
                ? P.EBreedDungeonMode[name]
                : -1;
        }

        function advancedMode() {
            return modeId("Master");
        }

        function extremeMode() {
            return modeId("Expert");
        }

        function heatMenuType() {
            var module = tryRequire("GamePlay/Heat/HeatMenu");
            if (!module) {
                return null;
            }
            return module.HeatMenu
                || (module.default && (module.default.HeatMenu || module.default))
                || null;
        }

        function uiUtilType() {
            return unwrap(tryRequire("Core/UIUtil"));
        }

        function windowUtilType() {
            return unwrap(tryRequire("Core/WindowUtil"));
        }

        function utilType() {
            return unwrap(tryRequire("Core/Util"));
        }

        function heatNetworkHandlerType() {
            return unwrap(tryRequire("GamePlay/Heat/HeatNetWorkHandler"));
        }

        function heatDataDefine() {
            return unwrap(tryRequire("GamePlay/Heat/HeatDataDefine"));
        }

        function heatMenuOpen() {
            try {
                var UI = uiUtilType();
                var menu = heatMenuType();
                if (!UI || typeof UI.FindWindow !== "function" || !menu) {
                    return false;
                }
                return !!UI.FindWindow(menu);
            } catch (error) {
                recordDiagnosticError(error);
                return false;
            }
        }

        function dungeonActive() {
            try {
                var module = tryRequire("Server/Model/BreedDungeon");
                var type = module && (module.ModelBreedDungeon
                    || (module.default && (module.default.ModelBreedDungeon || module.default)));
                return !!(type && type.Instance && type.Instance.initialized === true);
            } catch (error) {
                recordDiagnosticError(error);
                return false;
            }
        }

        function modeAvailable(mode) {
            var available = dbModes();
            // An empty list means the DB has not loaded yet; do not block on it.
            return available.length === 0 || available.indexOf(mode) >= 0;
        }

        function queueNative(text, seconds) {
            try {
                var W = windowUtilType();
                if (W && typeof W.QueueMessages === "function") {
                    W.QueueMessages(text, seconds || 2);
                    return true;
                }
            } catch (error) {
                recordDiagnosticError(error);
            }
            return false;
        }

        function nativeModeLockedMessage(mode) {
            try {
                var U = utilType();
                if (U && typeof U.GetLocale === "function") {
                    var text = U.GetLocale("ModeLocked_" + mode);
                    if (text && text !== "ModeLocked_" + mode) {
                        return renameModeTokens(text);
                    }
                }
            } catch (error) {
                recordDiagnosticError(error);
            }
            return "Mode not unlocked: " + displayModeName(mode);
        }

        function totalHeatCap(mods) {
            try {
                var module = tryRequire("Misc");
                var M = module && (module.Misc || (module.default && module.default.Misc));
                var map = M && M.heatMisc ? M.heatMisc.levelMaxSanMap : null;
                if (!map) {
                    return 0;
                }
                var values = Object.keys(map).map(function (key) {
                    return asInt(map[key], 0);
                });
                return values.length === 0 ? 0 : Math.max.apply(null, values);
            } catch (error) {
                recordDiagnosticError(error);
                return 0;
            }
        }

        // The xlsx table Get takes a log level as its last argument:
        // 0 = console.error, 1 = warn, 2 = info, anything else = silent. The preset
        // search deliberately probes levels that have no HeatPunishConf row, so use
        // the silent level; otherwise every miss floods LogOutput.log (tens of
        // thousands of "HeatPunishConf ... not found" errors).
        var QUIET_TABLE_LOOKUP = 3;

        function sanFor(mods, id, level, mode) {
            try {
                var table = mods.xlsx.HeatPunishConf;
                if (!table || typeof table.Get !== "function") {
                    return 0;
                }
                var row = table.Get(
                    asInt(id, 0), asInt(level, 0), mode, QUIET_TABLE_LOOKUP);
                return row ? asInt(row.san, 0) : 0;
            } catch (error) {
                recordDiagnosticError(error);
                return 0;
            }
        }

        function heatRecordMap(player, mode) {
            try {
                var select = player && player.heatRecord ? player.heatRecord.selectMap : null;
                if (!select) {
                    return {};
                }
                var map = mode === extremeMode()
                    ? select.expertPunishLevelMap
                    : select.punishLevelMap;
                return map || {};
            } catch (error) {
                recordDiagnosticError(error);
                return {};
            }
        }

        function heatRecordEffects(player, mode) {
            try {
                var effect = player && player.heatRecord ? player.heatRecord.effectMap : null;
                if (!effect) {
                    return {};
                }
                var map = mode === extremeMode()
                    ? effect.expertHeatEffectSwitchMap
                    : effect.heatEffectSwitchMap;
                return map || {};
            } catch (error) {
                recordDiagnosticError(error);
                return {};
            }
        }

        function recordTotal(mods, map, mode) {
            var total = 0;
            if (!map) {
                return 0;
            }
            for (var key in map) {
                if (!Object.prototype.hasOwnProperty.call(map, key)) {
                    continue;
                }
                var level = asInt(map[key], 0);
                if (level > 0) {
                    // Game request/record maps use string keys ("101"), while the table
                    // lookup needs the numeric id; asInt only accepts numbers.
                    var id = parseInt(key, 10);
                    if (!isFinite(id) || id <= 0) {
                        continue;
                    }
                    total += sanFor(mods, id, level, mode);
                }
            }
            return total;
        }

        function heatRegulatorMax() {
            return Math.max(0, Math.min(20, asInt(state.regulatorMax, 10)));
        }

        function heatRegulatorCount() {
            return Math.max(0, Math.min(heatRegulatorMax(), asInt(state.regulators, 0)));
        }

        // The shared Advanced/Extreme floor from the seed's starting minimum and
        // per-copy step: max(0, starting - step * copies). Defaults are 100/10,
        // i.e. 0 copies = 100, 10 copies = 0.
        function heatFloorTarget(mods) {
            var starting = Math.max(
                0, Math.min(100, asInt(state.startingMinimumEntropy, 100)));
            var step = asInt(state.entropyStep, 10) === 5 ? 5 : 10;
            return Math.max(0, starting - step * heatRegulatorCount());
        }

        // Deterministic preset for both modes. Start every punish row at maxLevel,
        // then choose the per-row reductions that bring the total to the floor target
        // (the live cap at 0 regulators; 90, 80, ... 0 as regulators arrive). The DP
        // processes later rows first, so the reductions fall on the later economy/UI
        // rows like the in-game menu.
        function composePreset(mods, mode, targetOverride) {
            var rows = mods.xlsx.HeatConf && mods.xlsx.HeatConf.All
                ? mods.xlsx.HeatConf.All
                : [];
            var level = currentHeatLevel(mods.player);
            var map = {};
            var entries = [];
            var maxTotal = 0;

            for (var index = 0; index < rows.length; index++) {
                var row = rows[index];
                if (!row || row.mode !== mode || asInt(row.unlockLevel, 0) > level) {
                    continue;
                }
                var rowId = asInt(row.id, 0);
                if (rowId <= 0) {
                    continue;
                }
                var maxLevel = asInt(row.maxLevel, 0);
                if (maxLevel <= 0) {
                    map[String(rowId)] = 0;
                    continue;
                }
                var san = sanFor(mods, rowId, maxLevel, mode);
                map[String(rowId)] = maxLevel;
                maxTotal += san;
                entries.push({
                    id: rowId,
                    maxLevel: maxLevel,
                    level: maxLevel,
                    sort: asInt(row.sort, 0)
                });
            }

            entries.sort(function (left, right) {
                return left.sort !== right.sort
                    ? left.sort - right.sort
                    : left.id - right.id;
            });

            var total = maxTotal;
            var cap = totalHeatCap(mods);
            var target = targetOverride !== undefined && targetOverride !== null
                ? Math.max(0, asInt(targetOverride, 0))
                : (cap > 0 ? Math.min(cap, maxTotal) : maxTotal);
            target = Math.min(target, maxTotal);

            function recompute() {
                total = 0;
                for (var entryIndex = 0; entryIndex < entries.length; entryIndex++) {
                    var entry = entries[entryIndex];
                    map[String(entry.id)] = entry.level;
                    if (entry.level > 0) {
                        total += sanFor(mods, entry.id, entry.level, mode);
                    }
                }
            }

            if (total > target) {
                var delta = total - target;
                var count = entries.length;

                // DP over a tail of rows: keep the earlier rows at max and find an exact
                // reduction of `delta` in the last `k` rows. k is tried from 1 upward, so
                // the preset lowers the later economy/UI rows first (the in-game menu
                // layout) and leaves the combat rows at max.
                function solveTail(startIndex, wantedDelta) {
                    var dp = new Array(wantedDelta + 1);
                    dp[0] = [];
                    for (var rowIndex = count - 1; rowIndex >= startIndex; rowIndex--) {
                        var entry = entries[rowIndex];
                        var maxSan = sanFor(mods, entry.id, entry.maxLevel, mode);
                        var next = new Array(wantedDelta + 1);
                        for (var d = 0; d <= wantedDelta; d++) {
                            if (!dp[d]) {
                                continue;
                            }
                            for (var chosenLevel = 0;
                                chosenLevel <= entry.maxLevel;
                                chosenLevel++) {
                                var reduction = maxSan - sanFor(
                                    mods, entry.id, chosenLevel, mode);
                                if (reduction > wantedDelta) {
                                    continue;
                                }
                                var nextDelta = d + reduction;
                                if (nextDelta <= wantedDelta && !next[nextDelta]) {
                                    var choice = dp[d].slice();
                                    choice.unshift(chosenLevel);
                                    next[nextDelta] = choice;
                                }
                            }
                        }
                        dp = next;
                    }
                    return dp[wantedDelta] || null;
                }

                var solved = null;
                var solvedStart = 0;
                for (var k = 1; k <= count; k++) {
                    solved = solveTail(count - k, delta);
                    if (solved) {
                        solvedStart = count - k;
                        break;
                    }
                }

                if (!solved) {
                    // No exact sum in any tail: use the closest <= cap over all rows.
                    var fallbackSolved = null;
                    var fallbackDelta = delta;
                    for (var tryDelta = delta; tryDelta >= 0; tryDelta--) {
                        fallbackSolved = solveTail(0, tryDelta);
                        if (fallbackSolved) {
                            fallbackDelta = tryDelta;
                            break;
                        }
                    }
                    solved = fallbackSolved;
                    solvedStart = 0;
                }

                if (solved) {
                    for (var applyIndex = 0; applyIndex < solved.length; applyIndex++) {
                        entries[solvedStart + applyIndex].level = solved[applyIndex];
                    }
                    recompute();
                }
            }

            var effects = {};
            var effectRows = mods.xlsx.HeatEffectConf && mods.xlsx.HeatEffectConf.All
                ? mods.xlsx.HeatEffectConf.All
                : [];
            for (var effectIndex = 0; effectIndex < effectRows.length; effectIndex++) {
                var effect = effectRows[effectIndex];
                if (effect && effect.mode === mode) {
                    effects[String(asInt(effect.id, 0))] = asInt(effect.sanMin, 0) <= total;
                }
            }

            return {
                map: map,
                effects: effects,
                total: total,
                maxTotal: maxTotal,
                cap: cap,
                modeCap: cap > 0 ? cap : maxTotal,
                last: entries.slice(-4).map(function (entry) {
                    return entry.id + ":" + entry.level;
                }).join(",")
            };
        }

        function presetFor(mode) {
            var mods = modules();
            return mods ? composePreset(mods, mode, heatFloorTarget(mods)) : null;
        }

        // The maximum a mode may keep: the live cap for both Advanced and Extreme
        // (owner correction 2026-12-01; the discovery's 50 Advanced budget is retired).
        // A saved selection above this is invalid and is replaced by the preset.
        function presetCap(mode, preset) {
            if (preset && typeof preset.modeCap === "number" && preset.modeCap > 0) {
                return preset.modeCap;
            }
            return preset && preset.cap > 0 ? preset.cap : (preset ? preset.maxTotal : 0);
        }

        function dbHeatData(mode) {
            try {
                var binding = db();
                if (!binding || !binding.Heat) {
                    return null;
                }
                var holder = mode === extremeMode()
                    ? binding.Heat.ExpertModeHeatDatas
                    : binding.Heat.MasterModeHeatDatas;
                return holder ? holder.Value : null;
            } catch (error) {
                recordDiagnosticError(error);
                return null;
            }
        }

        // Rebuild the DB mirror from the model maps without a save request. The native
        // HeatMenu reads these objects; leaving them stale is what makes a loaded preset
        // look unsaved (the POC's preset-stuck defect).
        function rehydrateDbHeat(mods, mode) {
            var map = heatRecordMap(mods.player, mode);
            var effects = heatRecordEffects(mods.player, mode);
            var data = dbHeatData(mode);
            if (data) {
                var debuffs = data.DebuffList || [];
                for (var debuffIndex = 0; debuffIndex < debuffs.length; debuffIndex++) {
                    var debuff = debuffs[debuffIndex];
                    var debuffId = String(asInt(debuff && debuff.id, 0));
                    if (Object.prototype.hasOwnProperty.call(map, debuffId)) {
                        debuff.Level = asInt(map[debuffId], 0);
                    }
                }
                var buffs = data.BuffList || [];
                for (var buffIndex = 0; buffIndex < buffs.length; buffIndex++) {
                    var buff = buffs[buffIndex];
                    var buffId = String(asInt(buff && buff.id, 0));
                    if (Object.prototype.hasOwnProperty.call(effects, buffId)) {
                        buff.IsOpen = !!effects[buffId];
                    }
                }
                return true;
            }

            // A save whose InitHeat has not run yet: build the DB value from the tables.
            try {
                var HH = heatNetworkHandlerType();
                var HD = heatDataDefine();
                var binding = db();
                if (!HH || !HD || !binding || !binding.Heat) {
                    return false;
                }
                var built = HH.UpdateHeatDebuffAndBuff(map, effects, mode);
                if (!built) {
                    return false;
                }
                if (mode === extremeMode()) {
                    var previousExpert = binding.Heat.ExpertModeHeatDatas
                        ? binding.Heat.ExpertModeHeatDatas.Value
                        : null;
                    binding.Heat.ExpertModeHeatDatas.Value = new HD.ExpertHeatData(
                        built.debuffList,
                        built.buffList,
                        previousExpert ? previousExpert.ExpertBuffList : []);
                } else {
                    var previousMaster = binding.Heat.MasterModeHeatDatas
                        ? binding.Heat.MasterModeHeatDatas.Value
                        : null;
                    binding.Heat.MasterModeHeatDatas.Value = new HD.HeatData(
                        built.debuffList,
                        built.buffList,
                        previousMaster ? previousMaster.RewardRecords : []);
                }
                return true;
            } catch (error) {
                recordError("difficulty.rehydrate", error);
                return false;
            }
        }

        function writePreset(mods, mode, preset) {
            if (!preset) {
                return false;
            }
            try {
                var record = {
                    isExpert: mode === extremeMode(),
                    heatLevelMap: preset.map,
                    heatEffectSwitchMap: preset.effects
                };
                var result = typeof mods.player.SetHeatLevelAndEffectRecord === "function"
                    ? mods.player.SetHeatLevelAndEffectRecord(record)
                    : null;
                if (result && result.success === false) {
                    state.lastError = "the game rejected the progressive Entropy preset: "
                        + (result.msg || result.code || "unknown");
                    log("error", state.lastError);
                    return false;
                }
                state.presetApplied += 1;
                log("info", "progressive Entropy preset written mode=" + modeName(mode)
                    + " total=" + preset.total + " max=" + preset.maxTotal
                    + " cap=" + preset.cap + " last=" + preset.last);
                return true;
            } catch (error) {
                recordError("difficulty.preset", error);
                return false;
            }
        }

        function playerMode(mods) {
            try {
                return mods && mods.player && typeof mods.player.GetDungeonMode === "function"
                    ? asInt(mods.player.GetDungeonMode(), -1)
                    : -1;
            } catch (error) {
                recordDiagnosticError(error);
                return -1;
            }
        }

        function dbBattleMode(mods) {
            try {
                var value = mods && mods.db && mods.db.Heat && mods.db.Heat.CurBattleMode
                    ? mods.db.Heat.CurBattleMode.Value
                    : null;
                return value === null || value === undefined ? -1 : asInt(value, -1);
            } catch (error) {
                recordDiagnosticError(error);
                return -1;
            }
        }

        // #158: C# decides whether this session keeps the saved mode or seeds Extreme
        // (new save, invalid/locked mode) and passes that decision with
        // `difficulty.ensure`. The JS validates it against the live unlocked set and
        // writes the model/DB exactly once per session. It must never decide "Extreme"
        // on its own at login, otherwise a deliberate Advanced/Normal choice is lost.
        function applyModeDecision(mods, decision) {
            var outcome = { decided: false, changed: false, mode: -1, source: "" };
            if (!state.forced) {
                return outcome;
            }
            if (dungeonActive() || heatMenuOpen()) {
                state.lastForcedSkip = dungeonActive() ? "run-active" : "menu-open";
                return outcome;
            }

            var key = state.sessionKey + "|" + state.model;
            if (key === state.modeSeededKey) {
                outcome.mode = state.modeDecision;
                outcome.source = state.modeSource;
                return outcome;
            }

            var wanted = decision ? asInt(decision.mode, -1) : -1;
            if (wanted <= 0) {
                return outcome;
            }

            var allowed = unlockedModes();
            var source = decision && typeof decision.source === "string"
                ? decision.source
                : "plan";
            if (allowed.indexOf(wanted) < 0) {
                // A locked/invalid plan must never be selected. Extreme is the ladder's
                // permanent mode, so it is the only safe fallback.
                wanted = extremeMode();
                source = "fallback";
            }
            if (wanted <= 0 || allowed.indexOf(wanted) < 0) {
                return outcome;
            }

            var wrotePlayer = false;
            try {
                if (playerMode(mods) !== wanted) {
                    if (typeof mods.player.SetDungeonMode !== "function") {
                        return outcome;
                    }
                    mods.player.SetDungeonMode(wanted);
                    wrotePlayer = true;
                }
                if (dbBattleMode(mods) !== wanted && mods.db.Heat && mods.db.Heat.CurBattleMode) {
                    mods.db.Heat.CurBattleMode.Value = wanted;
                }
            } catch (error) {
                recordError("difficulty.modeDecision", error);
                return outcome;
            }

            state.modeSeededKey = key;
            state.modeDecision = wanted;
            state.modeSource = source;
            if (wrotePlayer) {
                state.modeWrites += 1;
            }

            outcome.decided = true;
            outcome.changed = wrotePlayer;
            outcome.mode = wanted;
            outcome.source = source;
            log("info", "mode " + (source === "saved" ? "restored" : "seeded")
                + " mode=" + modeName(wanted) + " source=" + source
                + " wrote=" + (wrotePlayer ? "model" : "none"));
            return outcome;
        }

        function applyForced(mods, source, requestedMode) {
            var outcome = {
                presetChanged: false,
                modeSeeded: false,
                modeChanged: false,
                modeDecision: state.modeDecision,
                modeSource: state.modeSource,
                presetMaster: state.presetMaster,
                presetExpert: state.presetExpert,
                selectedMaster: state.selectedMaster,
                selectedExpert: state.selectedExpert,
                cap: state.cap,
                regulators: heatRegulatorCount(),
                floorTarget: state.floorTarget,
                startingMinimumEntropy: state.startingMinimumEntropy,
                entropyStep: state.entropyStep,
                regulatorMax: state.regulatorMax
            };
            if (!state.forced) {
                return outcome;
            }

            var advanced = advancedMode();
            var expert = extremeMode();
            var floorTarget = heatFloorTarget(mods);
            state.floorTarget = floorTarget;
            var advancedPreset = composePreset(mods, advanced, floorTarget);
            var expertPreset = composePreset(mods, expert, floorTarget);
            state.presetMaster = advancedPreset.total;
            state.presetExpert = expertPreset.total;
            state.cap = expertPreset.cap;
            outcome.presetMaster = advancedPreset.total;
            outcome.presetExpert = expertPreset.total;
            outcome.cap = expertPreset.cap;
            outcome.regulators = heatRegulatorCount();
            outcome.floorTarget = floorTarget;

            // The mode decision comes from the C# policy with `difficulty.ensure`:
            // keep the saved mode, or seed Extreme for a new/invalid save. It is a
            // per-session write, never a per-tick override.
            var modeDecision = applyModeDecision(mods, requestedMode);
            outcome.modeSeeded = modeDecision.decided;
            outcome.modeChanged = modeDecision.changed;
            if (modeDecision.mode > 0) {
                outcome.modeDecision = modeDecision.mode;
            }
            if (modeDecision.source.length > 0) {
                outcome.modeSource = modeDecision.source;
            }

            if (dungeonActive() || heatMenuOpen()) {
                // A live run keeps its baked heat/mode and the player is editing the
                // menu; never rewrite either under them.
                state.lastForcedSkip = dungeonActive() ? "run-active" : "menu-open";
                return outcome;
            }

            var advancedCurrent = recordTotal(
                mods, heatRecordMap(mods.player, advanced), advanced);
            var expertCurrent = recordTotal(
                mods, heatRecordMap(mods.player, expert), expert);
            state.selectedMaster = advancedCurrent;
            state.selectedExpert = expertCurrent;
            outcome.selectedMaster = advancedCurrent;
            outcome.selectedExpert = expertCurrent;

            if (advancedPreset.maxTotal > 0
                && (advancedCurrent < advancedPreset.total
                    || advancedCurrent > presetCap(advanced, advancedPreset))) {
                outcome.presetChanged = writePreset(
                    mods, advanced, advancedPreset) || outcome.presetChanged;
            }
            if (expertPreset.maxTotal > 0
                && (expertCurrent < expertPreset.total
                    || expertCurrent > presetCap(expert, expertPreset))) {
                outcome.presetChanged = writePreset(
                    mods, expert, expertPreset) || outcome.presetChanged;
            }

            rehydrateDbHeat(mods, advanced);
            rehydrateDbHeat(mods, expert);
            state.selectedMaster = recordTotal(
                mods, heatRecordMap(mods.player, advanced), advanced);
            state.selectedExpert = recordTotal(
                mods, heatRecordMap(mods.player, expert), expert);
            outcome.selectedMaster = state.selectedMaster;
            outcome.selectedExpert = state.selectedExpert;
            state.lastForcedSkip = "";
            return outcome;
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

        // The mode ladder is opt-in (#108): Extreme is the starting mode and
        // Advanced/Normal are added only when their items arrive. Without the
        // option all three modes are available, exactly like the normal model.
        function unlockedModes() {
            var P = pbdef();
            if (!state.modeLadder) {
                return requiredModes();
            }
            if (!P || !P.EBreedDungeonMode) {
                return [];
            }

            var result = [];
            if (state.normalUnlocked) {
                result.push(P.EBreedDungeonMode.Normal);
            }
            if (state.advancedUnlocked) {
                result.push(P.EBreedDungeonMode.Master);
            }
            result.push(P.EBreedDungeonMode.Expert);
            return result;
        }

        function sameModes(left, right) {
            return left.length === right.length
                && missing(left, right).length === 0
                && missing(right, left).length === 0;
        }

        function applyModeLadder(player, binding, wanted) {
            if (!state.modeLadder || wanted.length === 0) {
                return { model: 0, db: 0 };
            }

            var modelChanged = 0;
            var current = modelModes();
            if (!sameModes(current, wanted)) {
                try {
                    player.baseInfo.availableMode = wanted.slice(0);
                    modelChanged = 1;
                } catch (error) {
                    recordError("difficulty.modeLadderModel", error);
                }
            }

            var dbChanged = 0;
            if (!sameModes(dbModes(), wanted) && binding.Heat && binding.Heat.AvailableMode) {
                try {
                    binding.Heat.AvailableMode.Value = wanted.slice(0);
                    dbChanged = 1;
                } catch (error) {
                    recordError("difficulty.modeLadderDb", error);
                }
            }

            return { model: modelChanged, db: dbChanged };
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
                state.modeSeededKey = "";
                state.modeDecision = -1;
                state.modeSource = "";
                state.lastForcedSkip = "";
                state.lastDecision = null;
            } catch (error) {
                recordError("difficulty.session", error);
            }
        }

        function applyModes(source, requestedMode) {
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
                var wanted = unlockedModes();
                if (wanted.length === 0) {
                    return { applied: false, decision: "wait-for-tables", reason: "the mode table is not loaded" };
                }

                var modelAdded = 0;
                var dbAdded = 0;
                if (state.modeLadder) {
                    var ladder = applyModeLadder(mods.player, mods.db, wanted);
                    modelAdded = ladder.model;
                    dbAdded = ladder.db;
                } else {
                    modelAdded = ensureModelModes(mods.player, wanted);
                    dbAdded = ensureDbModes(mods.db, wanted);
                }
                var expert = ensureExpertBuffs(mods);
                var heat = ensureHeatLevel(mods);
                var forced = applyForced(mods, source, requestedMode);
                var changed = modelAdded > 0 || dbAdded > 0 || expert.modelAdded > 0
                    || heat.added > 0 || forced.presetChanged || forced.modeChanged;
                var uiChanged = expert.uiChanged > 0;

                state.modesAdded += modelAdded;
                state.dbModesAdded += dbAdded;
                state.expertAdded += expert.modelAdded;
                state.expertUiChanged += expert.uiChanged;
                state.heatLevelAdded += heat.added;
                state.applied = true;
                state.lastDecision = {
                    source: source,
                    decision: changed ? "modes+expert+heat+entropy" : "ready",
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
                        + "/" + heat.max
                        + " forced=" + (state.forced ? "on" : "off")
                        + " preset=" + forced.presetMaster + "/" + forced.presetExpert
                        + " floor=" + forced.floorTarget
                        + " regulators=" + forced.regulators
                        + " selected=" + forced.selectedMaster + "/" + forced.selectedExpert
                        + " modeSeeded=" + forced.modeSeeded
                        + " modeChoice=" + forced.modeDecision
                        + " modeSource=" + (forced.modeSource.length > 0 ? forced.modeSource : "none");
                    log("info", "difficulty ensured source=" + source + " " + state.lastAction);
                    if (changed) {
                        trySave(source);
                    }
                } else {
                    state.lastAction = "modes already available"
                        + " expert=" + expert.unlocked + "/" + expert.total
                        + " heat=" + heat.to + "/" + heat.max
                        + " forced=" + (state.forced ? "on" : "off")
                        + (state.lastForcedSkip.length > 0 ? " skip=" + state.lastForcedSkip : "");
                }

                return {
                    applied: changed || uiChanged,
                    decision: "modes+expert+heat+entropy",
                    mode: names(dbModes()).join(","),
                    missingModel: missing(modelModes(), wanted).length,
                    missingDb: missing(dbModes(), wanted).length,
                    expertUnlocked: expert.unlocked,
                    expertTotal: expert.total,
                    expertAdded: expert.modelAdded,
                    heatLevel: heat.to,
                    heatLevelMax: heat.max,
                    heatLevelAdded: heat.added,
                    forced: state.forced,
                    model: state.model,
                    presetMaster: forced.presetMaster,
                    presetExpert: forced.presetExpert,
                    selectedMaster: forced.selectedMaster,
                    selectedExpert: forced.selectedExpert,
                    cap: forced.cap,
                    regulators: forced.regulators,
                    floorTarget: forced.floorTarget,
                    heatMenuOpen: heatMenuOpen(),
                    modeSeeded: forced.modeSeeded,
                    modeDecision: forced.modeDecision,
                    modeSource: forced.modeSource,
                    saved: !state.savePending,
                    reason: changed
                        ? "Normal/Advanced/Extreme, the Expert buffs, the heat training level and the progressive Entropy setup were added"
                        : "Normal/Advanced/Extreme, the Expert buffs, the heat training level and the progressive Entropy setup are already available"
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
            patchToastNames();
            var parts = [];
            if (state.patched) {
                parts.push("login");
            }
            if (installRecordGuard()) {
                parts.push("record");
            }
            if (installHeatMenuGuard()) {
                parts.push("menu");
            }
            if (installModeGuard()) {
                parts.push("mode");
            }
            if (installHeatRewardGuard()) {
                parts.push("reward");
            }
            state.guards = parts.join("+");
            return state.patched;
        }

        function installRecordGuard() {
            try {
                var type = playerType();
                var proto = type && type.prototype;
                if (!proto || typeof proto.SetHeatLevelAndEffectRecord !== "function") {
                    return false;
                }
                if (proto.SetHeatLevelAndEffectRecord.__bbeeDifficultyRecordGuard) {
                    return true;
                }

                var original = proto.SetHeatLevelAndEffectRecord;
                var wrapped = function (record) {
                    try {
                        if (state.armed && state.forced && record) {
                            var mods = modules();
                            if (mods) {
                                var mode = record.isExpert ? extremeMode() : advancedMode();
                                var total = recordTotal(mods, record.heatLevelMap, mode);
                                var preset = composePreset(mods, mode, heatFloorTarget(mods));
                                if (preset.total > 0
                                    && (total < preset.total
                                        || total > presetCap(mode, preset))) {
                                    // A login rehydrate or an external caller tried to
                                    // save below the floor; substitute the preset.
                                    state.heatReapplied += 1;
                                    log("info", "Entropy outside the preset re-applied mode="
                                        + modeName(mode) + " total=" + total
                                        + " floor=" + preset.total);
                                    record = {
                                        isExpert: !!record.isExpert,
                                        heatLevelMap: preset.map,
                                        heatEffectSwitchMap: preset.effects
                                    };
                                }
                            }
                        }
                    } catch (error) {
                        recordError("difficulty.recordGuard", error);
                    }
                    return original.call(this, record);
                };
                wrapped.__bbeeDifficultyRecordGuard = true;
                proto.SetHeatLevelAndEffectRecord = wrapped;
                return true;
            } catch (error) {
                recordError("difficulty.recordGuardInstall", error);
                return false;
            }
        }

        // Save-and-exit validation. The menu stays open when the viewed mode is not
        // available or the viewed total is below the progressive preset; a valid
        // composition (at or above the floor) closes and persists normally.
        function installHeatMenuGuard() {
            try {
                var type = heatMenuType();
                var proto = type && type.prototype;
                if (!proto || typeof proto.OnBackClick !== "function") {
                    return false;
                }
                if (proto.OnBackClick.__bbeeDifficultyMenuGuard) {
                    return true;
                }

                var original = proto.OnBackClick;
                var wrapped = async function () {
                    try {
                        if (state.armed && state.forced && !this.readonlyMode) {
                            var mode = this.CurBattleMode;
                            if (!modeAvailable(mode)) {
                                state.heatMenuBlocked += 1;
                                queueNative(nativeModeLockedMessage(mode));
                                log("warn", "heat menu save blocked: mode not unlocked "
                                    + modeName(mode));
                                return;
                            }

                            if (mode === advancedMode() || mode === extremeMode()) {
                                var mods = modules();
                                var preset = mods
                                    ? composePreset(mods, mode, heatFloorTarget(mods))
                                    : null;
                                var H = heatUtilType();
                                var debuffs = typeof this.GetHeatDebuff === "function"
                                    ? this.GetHeatDebuff()
                                    : null;
                                var total = preset && H
                                    ? H.GetCurHeatVal(debuffs, mode)
                                    : 0;
                                if (preset && preset.total > 0 && total < preset.total) {
                                    state.heatMenuBlocked += 1;
                                    queueNative("Minimum Entropy required: "
                                        + preset.total + " (current " + total + ")");
                                    log("warn", "heat menu save blocked: total=" + total
                                        + " floor=" + preset.total);
                                    return;
                                }
                            }
                        }
                    } catch (error) {
                        recordError("difficulty.menuGuard", error);
                    }
                    return original.apply(this, arguments);
                };
                wrapped.__bbeeDifficultyMenuGuard = true;
                proto.OnBackClick = wrapped;
                return true;
            } catch (error) {
                recordError("difficulty.menuGuardInstall", error);
                return false;
            }
        }

        // Backstop for any explicit mode switch; all three modes are available in
        // 2.1.0, so this only fires if a future lock removes one from the list.
        function installModeGuard() {
            try {
                var type = heatNetworkHandlerType();
                if (!type || typeof type.SwitchBattleModeStatus !== "function") {
                    return false;
                }
                if (type.SwitchBattleModeStatus.__bbeeDifficultyModeGuard) {
                    return true;
                }

                var original = type.SwitchBattleModeStatus;
                var wrapped = function (mode) {
                    try {
                        var P = pbdef();
                        if (state.armed && state.forced && P && P.EBreedDungeonMode
                            && mode !== null && mode !== undefined
                            && mode !== P.EBreedDungeonMode.None
                            && !modeAvailable(mode)) {
                            state.saveBlocked += 1;
                            queueNative(nativeModeLockedMessage(mode));
                            log("warn", "mode switch blocked: mode not unlocked "
                                + modeName(mode));
                            return Promise.resolve();
                        }
                    } catch (error) {
                        recordError("difficulty.modeGuard", error);
                    }
                    return original.apply(this, arguments);
                };
                wrapped.__bbeeDifficultyModeGuard = true;
                type.SwitchBattleModeStatus = wrapped;
                return true;
            } catch (error) {
                recordError("difficulty.modeGuardInstall", error);
                return false;
            }
        }

        // Heat-reward audit (#20 §7.2): a max-Entropy run must never grant a character
        // currency token. The #75 AddResource firewall is the authoritative guard; this
        // drops the reward at the source too, so the F1 counter proves the audit.
        function installHeatRewardGuard() {
            try {
                var module = tryRequire("Server/Model/ExploreDungeon");
                var type = module && (module.ModelExploreDungeon
                    || (module.default && (module.default.ModelExploreDungeon || module.default)));
                var proto = type && type.prototype;
                if (!proto || typeof proto.checkHeatReward !== "function") {
                    return false;
                }
                if (proto.checkHeatReward.__bbeeDifficultyRewardGuard) {
                    return true;
                }

                var original = proto.checkHeatReward;
                var wrapped = function () {
                    var result = original.apply(this, arguments);
                    try {
                        var P = pbdef();
                        if (state.armed && result && P && P.EResourceType
                            && result.type === P.EResourceType.Item
                            && HEAT_REWARD_ITEMS.indexOf(asInt(result.id, 0)) >= 0) {
                            state.heatRewardsDropped += 1;
                            log("info", "dropped heat reward item id="
                                + asInt(result.id, 0));
                            return null;
                        }
                    } catch (error) {
                        recordDiagnosticError(error);
                    }
                    return result;
                };
                wrapped.__bbeeDifficultyRewardGuard = true;
                proto.checkHeatReward = wrapped;
                return true;
            } catch (error) {
                recordError("difficulty.rewardGuardInstall", error);
                return false;
            }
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
            state.model = args && typeof args.model === "string" ? args.model : "";
            state.startingMinimumEntropy = args
                ? Math.max(0, Math.min(100, asInt(args.startingMinimumEntropy, 100)))
                : 100;
            state.entropyStep = args && asInt(args.entropyStep, 10) === 5 ? 5 : 10;
            state.regulatorMax = args
                ? Math.max(0, Math.min(20, asInt(args.regulatorMax, 10)))
                : 10;
            state.regulators = args
                ? Math.max(0, Math.min(state.regulatorMax, asInt(args.regulators, 0)))
                : 0;
            state.modeLadder = !!(args && args.modeLadder === true);
            state.advancedUnlocked = !!(args && args.advancedUnlocked === true);
            state.normalUnlocked = !!(args && args.normalUnlocked === true);
            state.allowForced = !!(args && args.allowForced === true);
            state.forced = state.armed
                && state.allowForced
                && state.model === "progressive_entropy";
            state.plan = {
                seed: args && typeof args.seed === "string" ? args.seed : "",
                team: args ? asInt(args.team, -1) : -1,
                slot: args ? asInt(args.slot, -1) : -1,
                slotName: args && typeof args.slotName === "string" ? args.slotName : "",
                model: state.model,
                allowForced: state.allowForced,
                regulators: state.regulators,
                modeLadder: state.modeLadder,
                advancedUnlocked: state.advancedUnlocked,
                normalUnlocked: state.normalUnlocked,
                startingMinimumEntropy: state.startingMinimumEntropy,
                entropyStep: state.entropyStep,
                regulatorMax: state.regulatorMax
            };

            state.planSignature = state.plan.seed + "|" + state.plan.team + "|" + state.plan.slot;
            var patched = installPatches();

            return {
                ok: true,
                armed: state.armed,
                forced: state.forced,
                model: state.model,
                patched: patched,
                patchParts: state.guards.length > 0 ? state.guards : "none",
                plan: state.plan
            };
        }

        function ensure(args) {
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
                var requestedMode = args && asInt(args.mode, -1) > 0
                    ? {
                        mode: asInt(args.mode, -1),
                        source: typeof args.modeSource === "string"
                            ? args.modeSource
                            : "plan"
                    }
                    : null;
                var outcome = applyModes("ensure", requestedMode);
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
                    forced: !!outcome.forced,
                    model: outcome.model || state.model,
                    presetMaster: outcome.presetMaster || 0,
                    presetExpert: outcome.presetExpert || 0,
                    selectedMaster: outcome.selectedMaster || 0,
                    selectedExpert: outcome.selectedExpert || 0,
                    cap: outcome.cap || 0,
                    heatMenuOpen: !!outcome.heatMenuOpen,
                    modeSeeded: !!outcome.modeSeeded,
                    modeDecision: outcome.modeDecision > 0
                        ? outcome.modeDecision
                        : state.modeDecision,
                    modeSource: outcome.modeSource || state.modeSource,
                    regulators: outcome.regulators || 0,
                    floorTarget: outcome.floorTarget || 0,
                    modeLadder: state.modeLadder,
                    advancedUnlocked: state.advancedUnlocked,
                    normalUnlocked: state.normalUnlocked,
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

            var wanted = unlockedModes();
            var model = modelModes();
            var mirrored = dbModes();
            var binding = db();
            var current = binding && binding.Heat && binding.Heat.CurBattleMode
                ? binding.Heat.CurBattleMode.Value
                : null;
            var modeContext = { player: playerInstance(), db: binding };
            var savedMode = playerMode(modeContext);
            var dbMode = dbBattleMode(modeContext);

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

            var presetMaster = state.presetMaster;
            var presetExpert = state.presetExpert;
            var selectedMaster = state.selectedMaster;
            var selectedExpert = state.selectedExpert;
            var cap = state.cap;
            try {
                var heatMods = modules();
                if (heatMods) {
                    var floorTarget = heatFloorTarget(heatMods);
                    state.floorTarget = floorTarget;
                    var expertPreset = composePreset(heatMods, extremeMode(), floorTarget);
                    var advancedPreset = composePreset(heatMods, advancedMode(), floorTarget);
                    presetMaster = advancedPreset.total;
                    presetExpert = expertPreset.total;
                    cap = expertPreset.cap;
                    selectedMaster = recordTotal(
                        heatMods,
                        heatRecordMap(heatMods.player, advancedMode()),
                        advancedMode());
                    selectedExpert = recordTotal(
                        heatMods,
                        heatRecordMap(heatMods.player, extremeMode()),
                        extremeMode());
                }
            } catch (error) {
                recordDiagnosticError(error);
            }

            return {
                ok: true,
                version: state.version,
                armed: state.armed,
                patched: state.patched,
                patchParts: state.guards.length > 0 ? state.guards : "none",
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
                playerMode: savedMode,
                dbMode: dbMode,
                unlockedModes: wanted.slice(0),
                extremeMode: extremeMode(),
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
                model: state.model,
                forced: state.forced,
                allowForced: state.allowForced,
                presetMaster: presetMaster,
                presetExpert: presetExpert,
                selectedMaster: selectedMaster,
                selectedExpert: selectedExpert,
                cap: cap,
                regulators: heatRegulatorCount(),
                floorTarget: state.floorTarget,
                startingMinimumEntropy: state.startingMinimumEntropy,
                entropyStep: state.entropyStep,
                regulatorMax: state.regulatorMax,
                modeLadder: state.modeLadder,
                advancedUnlocked: state.advancedUnlocked,
                normalUnlocked: state.normalUnlocked,
                heatMenuOpen: heatMenuOpen(),
                dungeonActive: dungeonActive(),
                modeSeeded: state.modeSeededKey.length > 0,
                modeDecision: state.modeDecision,
                modeSource: state.modeSource,
                modeWrites: state.modeWrites,
                presetApplied: state.presetApplied,
                heatReapplied: state.heatReapplied,
                heatMenuBlocked: state.heatMenuBlocked,
                heatRewardsDropped: state.heatRewardsDropped,
                forcedSkip: state.lastForcedSkip,
                saveBlocked: state.saveBlocked,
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
