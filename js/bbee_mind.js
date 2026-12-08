// @version 5
// bbee_mind.js — V1 "Conscious" mind cap and mind-crystal usability (#77), the
// Extreme→Advanced boss-kill crystal credit (#152), and the quest-grant filter for
// crystals the world wants the player to acquire in-game (Domination, crystal 23).
//
// The item ledger is the authority: Progressive Mind Upgrade copies and the AP mind
// crystal set are pushed by C# (`mind.apply`). This module only enforces the effective
// cap and the usability gate in the game:
//   * effective level = min(raw consciousInfo.level, 5 * copies, 50);
//   * GetConsciousLevelAttr uses the effective level;
//   * ModifyCrystalSlot rejects a crystal without its AP item and a slot above the cap;
//   * GetConsciousCrystalEffects/Score skip unusable equipped crystals;
//   * slots that become unusable are cleared at login and whenever the AP set changes.
// It also exposes raw/effective/owned state for the C# location watcher and a
// diagnostics-only currency grant used to unlock crystals in a test save.
//
// v4 (#152) resolves the pool crystals whose in-game task is `KillP0ModeP1Boss` with the
// Advanced (internal `Master`) mode parameter, and lets an Extreme (internal `Expert`)
// boss defeat advance the same task through the native `TaskUtil.CheckTask` path. The
// crystal stays locked until purchased; this only completes the unlock condition.
//
// v5 drops the automatic `GetFromNpc` crystal grant for the ids C# marks as
// quest-grant-suppressed (crystal 23 "Domination"). The #173 bootstrap writes quest 10
// to `Reward`, and `ModelPlayer.CheckCrystalStatus` would otherwise add crystal 23 on
// the next login for free. The quest stays completed, but the crystal must be acquired
// in-game, so its location fires on a real purchase and the AP item keeps its meaning.

"use strict";

(function (ap) {
    if (!ap || typeof ap.register !== "function") {
        return;
    }

    if (typeof ap.getModule === "function" && ap.getModule("mind")) {
        return;
    }

    ap.register("mind", function (runtime) {
        var LEVELS_PER_COPY = 5;
        var LEVEL_CAP = 50;
        var MAX_COPIES = 10;
        // The vanilla slot allocation order (ConsciousEquip.SORT_ORDER) and the
        // scene display order (ORDER) are different. Keep both explicit.
        var SLOT_ALLOC_ORDER = [1, 2, 3, 4, 5, 6];
        var SLOT_UI_ORDER = [5, 3, 1, 2, 4, 6];
        // Frozen V1 PC pool (docs/data/23-mind_crystals.csv). The live table is
        // preferred; this is only a fallback when XlsxUtils initialised before the
        // lazy Xlsx table was materialised.
        var FALLBACK_POOL_IDS = [
            2, 3, 4, 5, 6, 7, 8, 10, 13, 14,
            15, 16, 17, 18, 20, 21, 22, 23, 24, 25,
            28, 33, 34, 35, 36, 37, 38, 39, 40, 41,
            42, 43, 45, 46, 47, 48, 51, 52, 53, 54,
            55, 56
        ];
        // v5: crystal 23 "Domination" is the `GetFromNpc` reward of quest 10, which the
        // #173 bootstrap completes. C# replaces this set with the authoritative list in
        // `mind.arm`/`mind.apply`; the fallback keeps the filter active at first login.
        var FALLBACK_QUEST_GRANT_SUPPRESSED = [23];

        var state = {
            version: "5",
            armed: false,
            patched: false,
            loginSeen: false,
            copies: 0,
            crystals: [],
            crystalSet: {},
            questGrantSuppressed: FALLBACK_QUEST_GRANT_SUPPRESSED.slice(0),
            questGrantSuppressedSet: crystalSetFrom(FALLBACK_QUEST_GRANT_SUPPRESSED),
            rawLevel: 0,
            effectiveLevel: 0,
            levelRevision: 0,
            crystalRevision: 0,
            sanitized: 0,
            precompletedTasks: 0,
            taskCoverage: 0,
            lockedAttempts: 0,
            poolSignature: "",
            poolId: 0,
            namesLogged: false,
            namesNextAt: 0,
            // #152: the frozen `rule_mode = Master` ids pushed by C#, the live
            // resolution and the cross-mode credit diagnostics.
            advancedBossExpected: [],
            advancedBossIds: [],
            advancedBossSignature: "",
            advancedBossLogged: "",
            advancedBossMismatch: 0,
            creditedKills: {},
            crossModeCredits: 0,
            lastCrossCredit: "",
            errors: 0,
            lastError: "",
            lastAction: "",
            patches: {
                login: false,
                attr: false,
                slot: false,
                effects: false,
                score: false,
                levelUp: false,
                crystal: false,
                questGrant: false,
                crystalUi: false,
                crystalDesc: false,
                slotUi: false,
                slotOverview: false,
                levelUpSlots: false,
                equipUi: false
            }
        };

        var bridgeType = null;
        var bridgeFailedAt = 0;
        var resolved = null;
        var lastPoolLogged = "";
        var lastToast = { text: "", at: 0 };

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

        // Protobuf/UI maps can carry numeric ids as strings; asInt would silently
        // drop them and bypass the crystal gate.
        function asId(value, fallback) {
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
                // The injected type is registered before the JS install; retry later.
            }

            bridgeFailedAt = now;
            return null;
        }

        function log(level, message) {
            var text = "[Mind] " + String(message || "");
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

        function toast(text) {
            var value = String(text || "");
            if (!value)
                return;

            var now = Date.now();
            if (value === lastToast.text && now - lastToast.at < 1000)
                return;
            lastToast = { text: value, at: now };

            try {
                runtime.host.handle(JSON.stringify({
                    id: 0,
                    method: "ui.toast",
                    args: { text: value, duration: 3, force: true }
                }));
            } catch (error) {
                recordError("mind.toast", error);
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
            // Gen/Xlsx exports the table namespace as `Xlsx` (the classes are lazy
            // getters on `exports.Xlsx`). Returning the module itself leaves every
            // table undefined, so the mind watcher would see conf=0/pool=0/level=0.
            return module.Xlsx
                || (module.default && module.default.Xlsx)
                || module.default
                || null;
        }

        function util() {
            var module = tryRequire("Core/Util");
            return module && (module.U || (module.default && module.default.U)) || null;
        }

        function miscData() {
            var module = tryRequire("Misc");
            return module && (module.Misc || (module.default && module.default.Misc)) || null;
        }

        function serverUtils() {
            return unwrap(tryRequire("Server/ServerUtils"));
        }

        function resourceChange() {
            var module = tryRequire("Core/ResourceChange");
            return module && (module.RC || (module.default && module.default.RC)) || null;
        }

        function guideManagerType() {
            return unwrap(tryRequire("GamePlay/Guide/GuideManager"));
        }

        function crystalType() {
            var module = tryRequire("Window/Conscious/ConsciousEquip");
            if (!module)
                return null;
            return module.Crystal
                || (module.default && module.default.Crystal)
                || null;
        }

        function windowDefault(name) {
            var module = tryRequire(name);
            if (!module)
                return null;
            return module.default || module;
        }

        function consciousEquipType() {
            return windowDefault("Window/Conscious/ConsciousEquip");
        }

        function selectedCrystalType() {
            var module = tryRequire("Window/Conscious/ConsciousEquip");
            if (!module)
                return null;
            return module.RefCrystal
                || (module.default && module.default.RefCrystal)
                || null;
        }

        function xlsxUtils() {
            return unwrap(tryRequire("Server/Module/XlsxUtils"));
        }

        function modules() {
            if (resolved) {
                return resolved;
            }

            var player = playerInstance();
            var binding = db();
            var P = pbdef();
            var X = xlsx();
            var U = util();
            var M = miscData();
            if (!player || !binding || !P || !X || !U || !M) {
                return null;
            }

            resolved = {
                player: player,
                db: binding,
                pbdef: P,
                xlsx: X,
                util: U,
                misc: M,
                serverUtils: serverUtils(),
                rc: resourceChange()
            };
            return resolved;
        }

        function platformValue() {
            try {
                var binding = db();
                return binding && binding.PlatformXlsxVal
                    ? binding.PlatformXlsxVal.Value
                    : 0;
            } catch (error) {
                return 0;
            }
        }

        function levelConf(level) {
            var X = xlsx();
            if (!X || !X.ConsciousLevelConf || !X.ConsciousLevelConf.All)
                return null;
            for (var index = 0; index < X.ConsciousLevelConf.All.length; index++) {
                var row = X.ConsciousLevelConf.All[index];
                if (row && row.level === level)
                    return row;
            }
            return null;
        }

        function crystalConf(id, level) {
            var X = xlsx();
            var platform = platformValue();
            if (!X || !X.ConsciousCrystalConf || !X.ConsciousCrystalConf.All)
                return null;
            for (var index = 0; index < X.ConsciousCrystalConf.All.length; index++) {
                var row = X.ConsciousCrystalConf.All[index];
                if (row && row.id === id && row.level === level && row.platform === platform)
                    return row;
            }
            return null;
        }

        function slotUnlockLevel(slotId) {
            var X = xlsx();
            if (!X || !X.ConsciousCrystalSlotConf || !X.ConsciousCrystalSlotConf.All)
                return 0;
            for (var index = 0; index < X.ConsciousCrystalSlotConf.All.length; index++) {
                var row = X.ConsciousCrystalSlotConf.All[index];
                if (row && row.id === slotId)
                    return asInt(row.unlockLevel, 0);
            }
            return 0;
        }

        function firstAvailableSlot(slotMap) {
            if (!slotMap)
                return 0;
            var raw = rawLevel();
            for (var index = 0; index < SLOT_ALLOC_ORDER.length; index++) {
                var slotId = SLOT_ALLOC_ORDER[index];
                if (asId(slotMap[slotId], 0) > 0)
                    continue;
                // The vanilla allocator only considers slots unlocked by the raw
                // game level; the AP cap then decides whether it is usable.
                if (slotUnlockLevel(slotId) <= raw)
                    return slotId;
            }
            return 0;
        }

        function rawLevel() {
            try {
                var player = playerInstance();
                return player && player.consciousInfo
                    ? asInt(player.consciousInfo.level, 0)
                    : 0;
            } catch (error) {
                recordError("mind.rawLevel", error);
                return 0;
            }
        }

        function effectiveLevel() {
            var raw = Math.max(0, rawLevel());
            var copies = Math.max(0, Math.min(MAX_COPIES, state.copies));
            return Math.min(Math.min(raw, copies * LEVELS_PER_COPY), LEVEL_CAP);
        }

        function crystalSetFrom(ids) {
            var set = {};
            for (var index = 0; index < ids.length; index++) {
                var id = asInt(ids[index], 0);
                if (id > 0)
                    set[String(id)] = true;
            }
            return set;
        }

        function isAllowedCrystal(id) {
            return state.crystalSet[String(id)] === true;
        }

        function ownedCrystals() {
            try {
                var player = playerInstance();
                var pack = player && player.consciousCrystalPack;
                var dict = pack && pack.dict;
                if (!dict)
                    return [];

                var result = [];
                for (var key in dict) {
                    if (!Object.prototype.hasOwnProperty.call(dict, key))
                        continue;
                    var entry = dict[key];
                    if (!entry)
                        continue;
                    result.push({
                        id: asId(entry.id, asId(key, 0)),
                        level: asInt(entry.level, 0)
                    });
                }
                return result;
            } catch (error) {
                recordError("mind.ownedCrystals", error);
                return [];
            }
        }

        function equippedSlots() {
            try {
                var player = playerInstance();
                var map = player && player.consciousInfo
                    ? player.consciousInfo.slotCrystalMap
                    : null;
                var result = {};
                if (!map)
                    return result;
                for (var key in map) {
                    if (!Object.prototype.hasOwnProperty.call(map, key))
                        continue;
                    var id = asId(map[key], 0);
                    if (id > 0)
                        result[String(key)] = id;
                }
                return result;
            } catch (error) {
                recordError("mind.equipped", error);
                return {};
            }
        }

        function poolIds() {
            try {
                var X = xlsx();
                var U = util();
                var XU = xlsxUtils();
                var M = miscData();
                var poolId = U && typeof U.GetCrystalPoolId === "function"
                    ? asInt(U.GetCrystalPoolId(), 0)
                    : 0;
                if (poolId <= 0 && M && M.consciousMisc)
                    poolId = asInt(M.consciousMisc.poolId, 0);
                state.poolId = poolId;

                if (XU && XU.ConsciousCrystalPoolById) {
                    var values = XU.ConsciousCrystalPoolById.get(poolId);
                    if (values && typeof values.length === "number") {
                        var direct = [];
                        for (var index = 0; index < values.length; index++) {
                            var value = asInt(values[index], 0);
                            if (value > 0 && direct.indexOf(value) < 0)
                                direct.push(value);
                        }
                        if (direct.length > 0)
                            return direct;
                    }
                }

                var rows = X && X.ConsciousCrystalPool && X.ConsciousCrystalPool.All
                    ? X.ConsciousCrystalPool.All
                    : [];
                var fallback = [];
                for (var rowIndex = 0; rowIndex < rows.length; rowIndex++) {
                    var row = rows[rowIndex];
                    if (row && row.poolId === poolId) {
                        var id = asInt(row.crystalId, asInt(row.id, 0));
                        if (id > 0 && fallback.indexOf(id) < 0)
                            fallback.push(id);
                    }
                }
                return fallback.length > 0 ? fallback : FALLBACK_POOL_IDS.slice(0);
            } catch (error) {
                recordError("mind.pool", error);
                return [];
            }
        }

        function confIds() {
            try {
                var X = xlsx();
                var platform = platformValue();
                var rows = X && X.ConsciousCrystalConf && X.ConsciousCrystalConf.All
                    ? X.ConsciousCrystalConf.All
                    : [];
                var ids = [];
                for (var index = 0; index < rows.length; index++) {
                    var row = rows[index];
                    if (row && row.platform === platform && ids.indexOf(row.id) < 0)
                        ids.push(row.id);
                }

                // A platform mismatch must not make the debug/currency path inert.
                // The live PC table is normally 53 ids; fall back to the unfiltered set
                // for diagnostics and let the pool/conf mismatch stay visible.
                if (ids.length === 0) {
                    for (var fallbackIndex = 0; fallbackIndex < rows.length; fallbackIndex++) {
                        var fallbackRow = rows[fallbackIndex];
                        if (fallbackRow && ids.indexOf(fallbackRow.id) < 0)
                            ids.push(fallbackRow.id);
                    }
                }
                return ids;
            } catch (error) {
                recordError("mind.conf", error);
                return [];
            }
        }

        function crystalName(id) {
            try {
                var U = util();
                return U && typeof U.GetLocale === "function"
                    ? String(U.GetLocale("ConsciousCrystal_" + id))
                    : "";
            } catch (error) {
                recordError("mind.crystalName", error);
                return "";
            }
        }

        function dumpCrystalNames(reason) {
            if (state.namesLogged) {
                return;
            }

            var ids = poolIds();
            if (ids.length === 0) {
                ids = confIds();
            }
            if (ids.length === 0) {
                return;
            }

            // The localization manager can be alive before its table is loaded; only
            // remember the dump once it actually resolved names, so a later apply
            // retries instead of permanently caching empty strings.
            var named = 0;
            for (var index = 0; index < ids.length; index++) {
                var text = crystalName(ids[index]);
                if (!text || text === "ConsciousCrystal_" + ids[index]) {
                    continue;
                }
                named += 1;
                log("info", "crystal name id=" + ids[index] + " text=" + text);
            }

            if (named > 0) {
                state.namesLogged = true;
                log("info", "crystal names dumped count=" + named + "/" + ids.length
                    + " reason=" + reason);
            }
        }

        function poolState() {
            var pool = poolIds();
            var conf = confIds();
            var owned = ownedCrystals();
            var outside = [];
            var confOnly = [];
            var mismatch = [];
            var index;
            var id;

            for (index = 0; index < pool.length; index++) {
                id = pool[index];
                if (conf.indexOf(id) < 0)
                    mismatch.push(id);
            }
            for (index = 0; index < conf.length; index++) {
                id = conf[index];
                if (pool.indexOf(id) < 0)
                    confOnly.push(id);
            }
            for (index = 0; index < owned.length; index++) {
                id = owned[index].id;
                if (pool.indexOf(id) < 0)
                    outside.push(id);
            }

            return {
                pool: pool,
                conf: conf,
                owned: owned,
                outside: outside,
                confOnly: confOnly,
                mismatch: mismatch
            };
        }

        // ------------------------------------------------------------ state / UI

        function notifyUi() {
            try {
                var binding = db();
                if (binding && binding.Player && binding.Player.Conscious
                    && typeof binding.Player.Conscious.Notify === "function") {
                    binding.Player.Conscious.Notify();
                }
                if (binding && binding.UIDirty
                    && binding.UIDirty.ConsciousCrystalInSlot
                    && typeof binding.UIDirty.ConsciousCrystalInSlot.Notify === "function") {
                    binding.UIDirty.ConsciousCrystalInSlot.Notify();
                }
            } catch (error) {
                recordError("mind.notify", error);
            }
        }

        function sanitizeSlots(reason) {
            try {
                var player = playerInstance();
                var map = player && player.consciousInfo
                    ? player.consciousInfo.slotCrystalMap
                    : null;
                if (!map)
                    return 0;

                var effective = effectiveLevel();
                var changed = 0;
                for (var slotKey in map) {
                    if (!Object.prototype.hasOwnProperty.call(map, slotKey))
                        continue;
                    var crystalId = asId(map[slotKey], 0);
                    if (crystalId <= 0)
                        continue;

                    var slotId = parseInt(slotKey, 10) || 0;
                    if (!isAllowedCrystal(crystalId) || slotUnlockLevel(slotId) > effective) {
                        map[slotKey] = 0;
                        changed += 1;
                    }
                }

                // The slot map is not the only equipped state: the crystal list reads
                // DB.ConsciousCrystal.equiped. A save made before adoption can keep a
                // stale "equipped" flag even after the slot itself was cleared, which
                // makes a missing-item crystal look equipped in the UI. Clear both views.
                var binding = db();
                var crystalValues = binding && binding.ConsciousCrystal
                    && typeof binding.ConsciousCrystal.Values === "function"
                    ? Array.from(binding.ConsciousCrystal.Values())
                    : [];
                var equippedIds = {};
                for (var equippedKey in map) {
                    if (!Object.prototype.hasOwnProperty.call(map, equippedKey))
                        continue;
                    var equippedId = asId(map[equippedKey], 0);
                    if (equippedId > 0)
                        equippedIds[equippedId] = true;
                }

                for (var valueIndex = 0; valueIndex < crystalValues.length; valueIndex++) {
                    var data = crystalValues[valueIndex];
                    if (!data || !data.equiped)
                        continue;
                    var dataId = asId(data.server && data.server.id, 0);
                    if (dataId <= 0)
                        continue;
                    if (!equippedIds[dataId] || !isAllowedCrystal(dataId)) {
                        data.equiped = false;
                        changed += 1;
                    }
                }

                if (changed > 0) {
                    state.sanitized += changed;
                    state.lastAction = "cleared " + changed
                        + " unusable crystal slot/equip flag(s) " + reason;
                    log("info", state.lastAction);
                    notifyUi();
                }
                return changed;
            } catch (error) {
                recordError("mind.sanitize", error);
                return 0;
            }
        }

        // A crystal unlock is a two-part gate: the game task and the currency. Story
        // tasks are not AP-controlled content, so they are precompleted; combat and
        // economy tasks remain the player's action. Only task families that are story
        // narrative/quests/progression are listed here, never combat milestones.
        var STORY_TASK_NAMES = [
            "GetFromNpc",
            "UnlockP0Mode",
            "CollectMplot",
            "ComposePnPlot",
            "GetMplotFragment",
            "TriggerP0PlotP1Result",
            "CollectP0Ending",
            "CollectStdPlot",
            "CollectArcPlot",
            "ReadConsoleEnding",
            "FinishNewbieTutorial"
        ];

        function storyTaskTypes() {
            var P = pbdef();
            var set = {};
            if (!P || !P.ETaskType) {
                return set;
            }
            for (var index = 0; index < STORY_TASK_NAMES.length; index++) {
                var name = STORY_TASK_NAMES[index];
                if (typeof P.ETaskType[name] === "number") {
                    set[P.ETaskType[name]] = true;
                }
            }
            return set;
        }

        // The crystal screen reads the task mirror from DB.Player.ConsciousTask, not the
        // player model. Keep both views consistent so a precompleted story task is
        // clickable without a second login.
        function mirrorTaskDb(binding, key, task) {
            try {
                var node = binding && binding.Player && binding.Player.ConsciousTask;
                if (!node || !task)
                    return;
                // Never create an empty task map: the game assigns the full server map
                // and RedPointData.UpdateConscious assumes every pool crystal has a row.
                if (!node.Value)
                    return;
                node.Value[key] = task;
                if (typeof node.Notify === "function")
                    node.Notify();
            } catch (error) {
                recordError("mind.taskMirror", error);
            }
        }

        // RedPointData.UpdateConscious iterates every crystal in the current pool and
        // dereferences its task row. A partial DB map (for example one created before
        // the server task response) makes the game throw after a run win. Fill only
        // missing rows from the player model, or a neutral None task, never overwriting
        // an existing row.
        function ensureTaskDbCoverage() {
            try {
                var mods = modules();
                if (!mods)
                    return 0;

                var node = mods.db && mods.db.Player && mods.db.Player.ConsciousTask;
                var value = node && node.Value;
                if (!value || typeof value !== "object")
                    return 0;

                var P = mods.pbdef;
                var X = mods.xlsx;
                var pool = X && X.ConsciousCrystalPool && X.ConsciousCrystalPool.All;
                if (!pool || !P || !P.STCrystalTask
                    || typeof P.STCrystalTask.create !== "function") {
                    return 0;
                }

                var info = mods.player && mods.player.consciousInfo;
                var source = info && info.crystalTask ? info.crystalTask : null;
                var none = P.EAchievementState
                    && typeof P.EAchievementState.None === "number"
                    ? P.EAchievementState.None
                    : 0;

                var changed = 0;
                for (var index = 0; index < pool.length; index++) {
                    var row = pool[index];
                    var crystalId = asInt(row && row.crystalId, 0);
                    if (crystalId <= 0)
                        continue;

                    var key = String(crystalId);
                    if (value[key])
                        continue;

                    var task = source && source[key];
                    if (!task) {
                        task = P.STCrystalTask.create({
                            id: crystalId,
                            progress: 0,
                            state: none
                        });
                    }
                    if (!task)
                        continue;

                    value[key] = task;
                    changed += 1;
                }

                if (changed > 0) {
                    state.taskCoverage += changed;
                    if (typeof node.Notify === "function")
                        node.Notify();
                    log("warn", "filled " + changed + " missing crystal task row(s) in DB");
                }
                return changed;
            } catch (error) {
                recordError("mind.taskCoverage", error);
                return 0;
            }
        }

        function precompleteStoryTasks(reason) {
            try {
                var mods = modules();
                if (!mods)
                    return 0;

                var player = mods.player;
                var info = player && player.consciousInfo;
                var P = mods.pbdef;
                var X = mods.xlsx;
                if (!info || !P || !P.ETaskType || !P.EAchievementState
                    || !P.STCrystalTask || !X.ConsciousCrystalConf
                    || !X.ConsciousCrystalConf.All) {
                    return 0;
                }

                var types = storyTaskTypes();
                var platform = platformValue();
                info.crystalTask = info.crystalTask || {};

                var changed = 0;
                for (var index = 0; index < X.ConsciousCrystalConf.All.length; index++) {
                    var conf = X.ConsciousCrystalConf.All[index];
                    if (!conf || conf.platform !== platform || !types[conf.type]) {
                        continue;
                    }

                    var key = String(conf.id);
                    var task = info.crystalTask[key];
                    var maxProgress = asInt(conf.maxProgress, 0);
                    if (!task) {
                        task = P.STCrystalTask.create({
                            id: conf.id,
                            progress: maxProgress,
                            state: P.EAchievementState.Finished
                        });
                        info.crystalTask[key] = task;
                        changed += 1;
                    } else if (task.state !== P.EAchievementState.Finished
                        || asInt(task.progress, 0) < maxProgress) {
                        task.state = P.EAchievementState.Finished;
                        task.progress = maxProgress;
                        changed += 1;
                    }

                    mirrorTaskDb(mods.db, key, task);
                }

                if (changed > 0) {
                    state.precompletedTasks += changed;
                    state.lastAction = "precompleted " + changed
                        + " story crystal task(s) " + reason;
                    log("info", state.lastAction);
                    notifyUi();
                }
                return changed;
            } catch (error) {
                recordError("mind.storyTasks", error);
                return 0;
            }
        }

        // ------------------------------------------------------------ #152 cross-mode credit

        function modeNameOf(modeId) {
            var P = pbdef();
            if (!P || !P.EBreedDungeonMode)
                return "";
            var name = P.EBreedDungeonMode[asInt(modeId, 0)];
            return name === undefined || name === null ? "" : String(name);
        }

        function taskUtil() {
            var module = tryRequire("Server/Module/Task");
            return module
                && (module.TaskUtil || (module.default && module.default.TaskUtil))
                || null;
        }

        function refreshRedPoint() {
            try {
                var module = unwrap(tryRequire("ShareData/RedPointData"));
                var red = module && (module.RedU || (module.default && module.default.RedU));
                if (!red || typeof red.UpdateConscious !== "function")
                    return;
                var result = red.UpdateConscious();
                if (result && typeof result.catch === "function") {
                    result.catch(function (error) {
                        recordError("mind.redPoint", error);
                    });
                }
            } catch (error) {
                recordError("mind.redPoint", error);
            }
        }

        // The live affected set: pool crystals whose level-1 conf row is the boss-kill
        // family with the Advanced (internal `Master`) mode parameter. `rule_mode = Master`
        // in docs/data/23-mind_crystals.csv is the committed authority; C# pushes those 11
        // ids so a live table change is visible instead of silently changing the rule.
        function advancedBossRows() {
            var X = xlsx();
            var P = pbdef();
            var empty = {
                rows: [],
                poolRows: [],
                ids: [],
                signature: "unavailable",
                mismatch: state.advancedBossExpected.length
            };
            if (!P || !P.ETaskType || !P.EBreedDungeonMode
                || typeof P.ETaskType.KillP0ModeP1Boss !== "number") {
                return empty;
            }

            var masterName = modeNameOf(P.EBreedDungeonMode.Master);
            if (!masterName)
                return empty;

            var type = P.ETaskType.KillP0ModeP1Boss;
            var platform = platformValue();
            var pool = poolIds();
            var all = X && X.ConsciousCrystalConf && X.ConsciousCrystalConf.All
                ? X.ConsciousCrystalConf.All
                : [];
            var rows = [];
            var poolRows = [];
            var ids = [];
            for (var index = 0; index < all.length; index++) {
                var row = all[index];
                if (!row || asInt(row.level, 0) !== 1)
                    continue;
                if (asInt(row.platform, -1) !== platform)
                    continue;
                if (asInt(row.type, 0) !== type)
                    continue;
                var params = row.params || [];
                if (!params.length || String(params[0]) !== masterName)
                    continue;
                rows.push(row);
                var id = asInt(row.id, 0);
                if (id > 0 && pool.indexOf(id) >= 0) {
                    poolRows.push(row);
                    if (ids.indexOf(id) < 0)
                        ids.push(id);
                }
            }

            var expected = state.advancedBossExpected;
            var mismatch = 0;
            for (var expectedIndex = 0; expectedIndex < expected.length; expectedIndex++) {
                if (ids.indexOf(asInt(expected[expectedIndex], 0)) < 0)
                    mismatch += 1;
            }
            for (var idIndex = 0; idIndex < ids.length; idIndex++) {
                var matched = false;
                for (var expectedCheck = 0; expectedCheck < expected.length; expectedCheck++) {
                    if (asInt(expected[expectedCheck], 0) === ids[idIndex]) {
                        matched = true;
                        break;
                    }
                }
                if (!matched)
                    mismatch += 1;
            }

            return {
                rows: rows,
                poolRows: poolRows,
                ids: ids,
                signature: platform + "|" + type + "|" + masterName + "|" + ids.join(","),
                mismatch: mismatch
            };
        }

        function refreshAdvancedBossRows(reason) {
            var resolved = advancedBossRows();
            state.advancedBossIds = resolved.ids.slice(0);
            state.advancedBossSignature = resolved.signature;
            state.advancedBossMismatch = resolved.mismatch;
            if (resolved.signature !== state.advancedBossLogged) {
                state.advancedBossLogged = resolved.signature;
                log(resolved.mismatch > 0 ? "warn" : "info",
                    "advanced boss-kill crystals resolved conf=" + resolved.rows.length +
                    " pool=" + resolved.ids.length +
                    " expected=" + state.advancedBossExpected.length +
                    " mismatch=" + resolved.mismatch +
                    " ids=" + resolved.ids.join(",") +
                    " reason=" + reason);
            }
            return resolved;
        }

        // The 11 pool crystals use `KillP0ModeP1Boss` with ["Master", bossId] params. The
        // native Advanced kill calls TaskUtil.CheckTask(All, KillP0ModeP1Boss, 1, "Master",
        // bossId); the Extreme kill calls it with "Expert" and never reaches those rows.
        // Calling the same check with the Crystal scope advances exactly the crystal tasks
        // an Advanced kill would, without touching achievements or quest tasks.
        function creditExtremeBossKill(args) {
            if (!state.armed)
                return { ok: false, credited: false, reason: "Archipelago is inactive" };

            var P = pbdef();
            if (!P || !P.EBreedDungeonMode || !P.ETaskType || !P.ETaskScope) {
                return { ok: false, credited: false, reason: "the task tables are unavailable" };
            }

            var modeId = asInt(args && args.modeId, 0);
            var expertMode = asInt(P.EBreedDungeonMode.Expert, 4);
            if (modeId !== expertMode)
                return { ok: true, credited: false, reason: "not Extreme" };

            var battleClass = args && args.battleClass ? String(args.battleClass) : "";
            if (battleClass && battleClass !== "BattleBreed")
                return { ok: true, credited: false, reason: "Co-op/Team" };

            var bossId = asInt(args && args.bossId, 0);
            if (bossId <= 0)
                return { ok: false, credited: false, reason: "no boss id" };

            var resolved = refreshAdvancedBossRows("credit");
            if (resolved.ids.length === 0)
                return { ok: true, credited: false, reason: "no Advanced boss-kill crystals" };

            var matching = [];
            for (var rowIndex = 0; rowIndex < resolved.poolRows.length; rowIndex++) {
                var row = resolved.poolRows[rowIndex];
                var params = row.params || [];
                // The native task matcher requires the exact same parameter list:
                // ["Master", "<bossId>"].
                if (params.length === 2 && String(params[1]) === String(bossId))
                    matching.push(row);
            }
            if (matching.length === 0)
                return { ok: true, credited: false, reason: "no matching crystal task" };

            // One credit per kill. The boss module already dedupes per run and never calls
            // this from the 1 Hz poll; this token is defence in depth for a replay.
            var runKey = args && args.runId
                ? "run:" + String(args.runId)
                : "seq:" + asInt(args && args.runSeq, 0);
            var token = runKey + ":" + bossId;
            if (state.creditedKills[token]) {
                return { ok: true, credited: false, reason: "already credited" };
            }
            state.creditedKills[token] = true;

            var mods = modules();
            var tasks = taskUtil();
            if (!mods || !tasks || typeof tasks.CheckTask !== "function") {
                return { ok: false, credited: false, reason: "the native task path is unavailable" };
            }

            var masterMode = asInt(P.EBreedDungeonMode.Master, 2);
            var masterName = modeNameOf(masterMode);
            var before = {};
            var entries = [];
            for (var index = 0; index < matching.length; index++) {
                var crystalId = asInt(matching[index].id, 0);
                if (crystalId <= 0)
                    continue;
                entries.push({
                    id: crystalId,
                    maxProgress: asInt(matching[index].maxProgress, 0)
                });
                var entry = typeof mods.player.GetCrystalTask === "function"
                    ? mods.player.GetCrystalTask(crystalId)
                    : null;
                var task = entry && entry.task
                    ? entry.task
                    : mods.player.consciousInfo
                        && mods.player.consciousInfo.crystalTask
                        ? mods.player.consciousInfo.crystalTask[String(crystalId)]
                        : null;
                before[crystalId] = task
                    ? { progress: asInt(task.progress, 0), state: task.state }
                    : null;
            }

            try {
                tasks.CheckTask(
                    P.ETaskScope.Crystal,
                    P.ETaskType.KillP0ModeP1Boss,
                    1,
                    masterName,
                    bossId);
            } catch (error) {
                recordError("mind.bossCredit", error);
                return { ok: false, credited: false, reason: errorText(error) };
            }

            var credited = [];
            var progress = [];
            for (var checkIndex = 0; checkIndex < entries.length; checkIndex++) {
                var current = entries[checkIndex];
                var rowId = current.id;
                var afterEntry = typeof mods.player.GetCrystalTask === "function"
                    ? mods.player.GetCrystalTask(rowId)
                    : null;
                var after = afterEntry && afterEntry.task
                    ? afterEntry.task
                    : mods.player.consciousInfo
                        && mods.player.consciousInfo.crystalTask
                        ? mods.player.consciousInfo.crystalTask[String(rowId)]
                        : null;
                if (!after)
                    continue;

                mirrorTaskDb(mods.db, String(rowId), after);
                var previous = before[rowId];
                var changed = !previous
                    || asInt(after.progress, 0) > previous.progress
                    || after.state !== previous.state;
                if (!changed)
                    continue;

                credited.push(rowId);
                progress.push(
                    rowId + "@" + asInt(after.progress, 0) +
                    "/" + current.maxProgress);
            }

            if (credited.length === 0) {
                notifyUi();
                return { ok: true, credited: false, reason: "already finished" };
            }

            state.crossModeCredits += credited.length;
            state.lastCrossCredit =
                "crystal:" + credited.join(",") +
                "/boss:" + bossId +
                "/runMode:" + modeId +
                "/targetMode:" + masterMode +
                "/actor:" + asInt(args && args.actorId, 0);

            log("info",
                "advanced boss-kill credit crystal=" + progress.join(",") +
                " boss=" + bossId +
                " runMode=" + modeId +
                " targetMode=" + masterMode + "(" + masterName + ")" +
                " actor=" + asInt(args && args.actorId, 0) +
                " dungeon=" + asInt(args && args.dungeonId, 0) +
                " phase=" + asInt(args && args.phaseIndex, 0) +
                " stage=" + String((args && args.stageIdx) || "") +
                " source=" + String((args && args.source) || "edge"));

            notifyUi();
            trySave("advanced boss-kill credit");
            refreshRedPoint();

            return {
                ok: true,
                credited: true,
                crystals: credited.length,
                ids: credited,
                describe: state.lastCrossCredit
            };
        }

        function trySave(source) {
            var DSM = unwrap(tryRequire("Manager/TsDataSaveManager"));
            if (!DSM || DSM.loaded !== true || !DSM.Instance
                || typeof DSM.Instance.ManualSave !== "function"
                || DSM.Instance._isSaving === true) {
                return false;
            }

            try {
                DSM.Instance.ManualSave();
                log("info", "mind batch saved source=" + source);
                return true;
            } catch (error) {
                recordError("mind.save", error);
                return false;
            }
        }

        function refresh(reason) {
            state.rawLevel = rawLevel();
            state.effectiveLevel = effectiveLevel();
            sanitizeSlots(reason);
            notifyUi();
        }

        function applyState(reason) {
            if (!state.armed) {
                state.rawLevel = rawLevel();
                state.effectiveLevel = 0;
                return;
            }

            state.rawLevel = rawLevel();
            state.effectiveLevel = effectiveLevel();
            var storyChanged = precompleteStoryTasks(reason);
            var slotChanged = sanitizeSlots(reason);
            if (storyChanged > 0 || slotChanged > 0)
                trySave(reason);
            notifyUi();

            var pool = poolState();
            if (pool.pool.length > 0 || pool.conf.length > 0)
                dumpCrystalNames(reason);
            var signature = pool.pool.length + "|" + pool.conf.length + "|" +
                pool.outside.length + "|" + pool.mismatch.length;
            state.poolSignature = signature;
            if (signature !== lastPoolLogged) {
                lastPoolLogged = signature;
                var level = "info";
                if (pool.mismatch.length > 0 || pool.outside.length > 0)
                    level = "warn";
                log(level, "crystal pool pool=" + pool.pool.length +
                    " conf=" + pool.conf.length +
                    " confOnly=" + pool.confOnly.length +
                    " outside=" + pool.outside.length +
                    " mismatch=" + pool.mismatch.length);
            }
        }

        function makeRet(success, code, message) {
            var mods = modules();
            var utils = mods && mods.serverUtils;
            if (utils && typeof utils.MakeRet === "function") {
                return utils.MakeRet(success, code, message);
            }

            return { success: !!success, code: code || 0, msg: message || "" };
        }

        function rejectMissingItem(crystalId) {
            state.lockedAttempts += 1;
            var message = "AP item required to equip";
            toast(message);
            log("warn", message + " (crystal " + crystalId + ")");
            var mods = modules();
            var code = mods && mods.pbdef.EErrorCode
                ? mods.pbdef.EErrorCode.ClientParamInvalid
                : 0;
            return makeRet(false, code, message);
        }

        function rejectSlotAboveCap(slotId, effective) {
            state.lockedAttempts += 1;
            var message = "Crystal slot " + slotId + " needs effective mind level " +
                slotUnlockLevel(slotId) + " (AP cap " + effective + ")";
            toast(message);
            log("warn", message);
            var mods = modules();
            var code = mods && mods.pbdef.EErrorCode
                ? mods.pbdef.EErrorCode.ClientParamInvalid
                : 0;
            return makeRet(false, code, message);
        }

        function isCrystalUsable(slotId, crystalId) {
            if (!isAllowedCrystal(crystalId))
                return false;
            if (slotUnlockLevel(slotId) > effectiveLevel())
                return false;
            var owned = ownedCrystals();
            for (var index = 0; index < owned.length; index++) {
                if (owned[index].id === crystalId)
                    return true;
            }
            return false;
        }

        // A purchased game crystal stays "unlocked" in the UI. The AP item only
        // gates equipping; use the live Level/Lock state so the description and the
        // click gate update immediately when the item arrives.
        function crystalApRequired(crystal) {
            return !!(state.armed
                && crystal
                && asInt(crystal.Level, 0) > 0
                && asId(crystal.Id, 0) > 0
                && !isAllowedCrystal(asId(crystal.Id, 0)));
        }

        // ------------------------------------------------------------ patches

        function installPatches() {
            try {
                return installPatchesImpl();
            } catch (error) {
                state.patched = false;
                recordError("mind.patches", error);
                return false;
            }
        }

        function installPatchesImpl() {
            var type = playerType();
            if (!type || !type.prototype) {
                state.patched = false;
                return false;
            }

            var proto = type.prototype;
            var U = util();
            var P = pbdef();
            if (!U || !P) {
                state.patched = false;
                return false;
            }

            if (typeof proto.GetConsciousLevelAttr === "function"
                && !proto.GetConsciousLevelAttr.__bbeeMindWrapper) {
                var originalAttr = proto.GetConsciousLevelAttr;
                proto.GetConsciousLevelAttr = function () {
                    if (!state.armed)
                        return originalAttr.apply(this, arguments);

                    var effective = effectiveLevel();
                    if (effective <= 0)
                        return [];
                    var conf = levelConf(effective);
                    if (!conf || !conf.attr)
                        return [];
                    return U.DeepCopy(conf.attr);
                };
                proto.GetConsciousLevelAttr.__bbeeMindWrapper = true;
            }
            state.patches.attr = !!(proto.GetConsciousLevelAttr
                && proto.GetConsciousLevelAttr.__bbeeMindWrapper);

            if (typeof proto.ModifyCrystalSlot === "function"
                && !proto.ModifyCrystalSlot.__bbeeMindWrapper) {
                var originalModify = proto.ModifyCrystalSlot;
                proto.ModifyCrystalSlot = function (map) {
                    if (!state.armed || !map)
                        return originalModify.apply(this, arguments);

                    var effective = effectiveLevel();
                    for (var slotKey in map) {
                        if (!Object.prototype.hasOwnProperty.call(map, slotKey))
                            continue;

                        var crystalId = asId(map[slotKey], 0);
                        if (crystalId <= 0)
                            continue;

                        if (!isAllowedCrystal(crystalId))
                            return rejectMissingItem(crystalId);

                        var slotId = parseInt(slotKey, 10) || 0;
                        if (slotUnlockLevel(slotId) > effective)
                            return rejectSlotAboveCap(slotId, effective);
                    }

                    return originalModify.apply(this, arguments);
                };
                proto.ModifyCrystalSlot.__bbeeMindWrapper = true;
            }
            state.patches.slot = !!(proto.ModifyCrystalSlot
                && proto.ModifyCrystalSlot.__bbeeMindWrapper);

            if (typeof proto.GetConsciousCrystalEffects === "function"
                && !proto.GetConsciousCrystalEffects.__bbeeMindWrapper) {
                var originalEffects = proto.GetConsciousCrystalEffects;
                proto.GetConsciousCrystalEffects = function () {
                    if (!state.armed)
                        return originalEffects.apply(this, arguments);

                    var effects = [];
                    var slots = equippedSlots();
                    var owned = ownedCrystals();
                    for (var slotKey in slots) {
                        if (!Object.prototype.hasOwnProperty.call(slots, slotKey))
                            continue;
                        var crystalId = slots[slotKey];
                        if (!isCrystalUsable(parseInt(slotKey, 10) || 0, crystalId))
                            continue;

                        var level = 0;
                        for (var index = 0; index < owned.length; index++) {
                            if (owned[index].id === crystalId)
                                level = owned[index].level;
                        }
                        var conf = crystalConf(crystalId, level);
                        if (conf && conf.effects)
                            effects.push.apply(effects, conf.effects);
                    }
                    return effects;
                };
                proto.GetConsciousCrystalEffects.__bbeeMindWrapper = true;
            }
            state.patches.effects = !!(proto.GetConsciousCrystalEffects
                && proto.GetConsciousCrystalEffects.__bbeeMindWrapper);

            if (typeof proto.GetConsciousCrystalScore === "function"
                && !proto.GetConsciousCrystalScore.__bbeeMindWrapper) {
                var originalScore = proto.GetConsciousCrystalScore;
                proto.GetConsciousCrystalScore = function () {
                    if (!state.armed)
                        return originalScore.apply(this, arguments);

                    var score = 0;
                    var slots = equippedSlots();
                    var owned = ownedCrystals();
                    for (var slotKey in slots) {
                        if (!Object.prototype.hasOwnProperty.call(slots, slotKey))
                            continue;
                        var crystalId = slots[slotKey];
                        if (!isCrystalUsable(parseInt(slotKey, 10) || 0, crystalId))
                            continue;

                        var level = 0;
                        for (var index = 0; index < owned.length; index++) {
                            if (owned[index].id === crystalId)
                                level = owned[index].level;
                        }
                        var conf = crystalConf(crystalId, level);
                        if (conf)
                            score += asInt(conf.score, 0);
                    }
                    return score;
                };
                proto.GetConsciousCrystalScore.__bbeeMindWrapper = true;
            }
            state.patches.score = !!(proto.GetConsciousCrystalScore
                && proto.GetConsciousCrystalScore.__bbeeMindWrapper);

            if (typeof proto.ConsciousLevelUp === "function"
                && !proto.ConsciousLevelUp.__bbeeMindWrapper) {
                var originalLevelUp = proto.ConsciousLevelUp;
                proto.ConsciousLevelUp = function () {
                    var result = originalLevelUp.apply(this, arguments);
                    if (state.armed && result && result.ret && result.ret.success) {
                        state.levelRevision += 1;
                        refresh("after level-up");
                    }
                    return result;
                };
                proto.ConsciousLevelUp.__bbeeMindWrapper = true;
            }
            state.patches.levelUp = !!(proto.ConsciousLevelUp
                && proto.ConsciousLevelUp.__bbeeMindWrapper);

            if (typeof proto.ChangeConsciousCrystal === "function"
                && !proto.ChangeConsciousCrystal.__bbeeMindWrapper) {
                var originalCrystal = proto.ChangeConsciousCrystal;
                proto.ChangeConsciousCrystal = function () {
                    var result = originalCrystal.apply(this, arguments);
                    if (state.armed) {
                        state.crystalRevision += 1;
                        refresh("after crystal unlock");
                    }
                    return result;
                };
                proto.ChangeConsciousCrystal.__bbeeMindWrapper = true;
            }
            state.patches.crystal = !!(proto.ChangeConsciousCrystal
                && proto.ChangeConsciousCrystal.__bbeeMindWrapper);

            // v5: `CheckCrystalStatus` grants every `GetFromNpc` crystal whose quest is
            // `Reward` with the PlayerInitialize reason. Drop the suppressed ids there so
            // the #173 quest write cannot hand out a located crystal for free. A real
            // purchase uses a different reason, so its location still fires.
            if (typeof proto.AddResource === "function"
                && !proto.AddResource.__bbeeMindWrapper) {
                var originalQuestGrantAdd = proto.AddResource;
                proto.AddResource = function (reason) {
                    if (!state.armed
                        || reason !== P.EResourceChangeReason.PlayerInitialize
                        || state.questGrantSuppressed.length === 0) {
                        return originalQuestGrantAdd.apply(this, arguments);
                    }

                    var args = Array.prototype.slice.call(arguments);
                    var resources = args.slice(2);
                    var kept = [];
                    var dropped = [];
                    for (var index = 0; index < resources.length; index++) {
                        var resource = resources[index];
                        var id = resource ? asId(resource.id, 0) : 0;
                        if (resource
                            && resource.type === P.EResourceType.ConsciousCrystal
                            && state.questGrantSuppressedSet[id]) {
                            dropped.push(id);
                        } else {
                            kept.push(resource);
                        }
                    }

                    if (dropped.length === 0)
                        return originalQuestGrantAdd.apply(this, arguments);

                    state.lastAction = "suppressed quest-granted crystal(s) " +
                        dropped.join(",");
                    log("info", state.lastAction + " reason=" + reason);
                    if (kept.length === 0) {
                        return typeof this.GetResourceChangeList === "function"
                            ? this.GetResourceChangeList()
                            : [];
                    }

                    return originalQuestGrantAdd.apply(
                        this,
                        args.slice(0, 2).concat(kept));
                };
                proto.AddResource.__bbeeMindWrapper = true;
            }
            state.patches.questGrant = !!(proto.AddResource
                && proto.AddResource.__bbeeMindWrapper);

            var Crystal = crystalType();
            if (Crystal && Crystal.prototype
                && typeof Crystal.prototype.Update === "function"
                && !Crystal.prototype.Update.__bbeeMindWrapper) {
                var originalCrystalUpdate = Crystal.prototype.Update;
                Crystal.prototype.Update = function () {
                    var result = originalCrystalUpdate.apply(this, arguments);
                    // Do not rewrite Lock: a crystal purchased in game must stay
                    // visibly unlocked. ApLocked is only diagnostic state; the
                    // description/equip gates below read the live AP set.
                    this.ApLocked = crystalApRequired(this);
                    return result;
                };
                Crystal.prototype.Update.__bbeeMindWrapper = true;
            }
            state.patches.crystalUi = !!(Crystal && Crystal.prototype
                && Crystal.prototype.Update
                && Crystal.prototype.Update.__bbeeMindWrapper);

            if (Crystal && Crystal.prototype
                && typeof Crystal.prototype.GetDesc === "function"
                && !Crystal.prototype.GetDesc.__bbeeMindWrapper) {
                var originalCrystalDesc = Crystal.prototype.GetDesc;
                Crystal.prototype.GetDesc = function () {
                    if (crystalApRequired(this))
                        return "AP item required to equip";
                    return originalCrystalDesc.apply(this, arguments);
                };
                Crystal.prototype.GetDesc.__bbeeMindWrapper = true;
            }

            if (Crystal && Crystal.prototype
                && typeof Crystal.prototype.GetDescWithNextLevel === "function"
                && !Crystal.prototype.GetDescWithNextLevel.__bbeeMindWrapper) {
                var originalCrystalNextDesc =
                    Crystal.prototype.GetDescWithNextLevel;
                Crystal.prototype.GetDescWithNextLevel = function () {
                    if (crystalApRequired(this))
                        return "AP item required to equip";
                    return originalCrystalNextDesc.apply(this, arguments);
                };
                Crystal.prototype.GetDescWithNextLevel.__bbeeMindWrapper = true;
            }
            state.patches.crystalDesc = !!(Crystal && Crystal.prototype
                && Crystal.prototype.GetDesc
                && Crystal.prototype.GetDesc.__bbeeMindWrapper
                && Crystal.prototype.GetDescWithNextLevel
                && Crystal.prototype.GetDescWithNextLevel.__bbeeMindWrapper);

            // The equip button is bound to this method. The server-side
            // ModifyCrystalSlot gate is authoritative; this early refusal keeps the
            // client from posting a crystal whose AP item is missing and makes the reason explicit.
            var Equip = consciousEquipType();
            var SelectedCrystal = selectedCrystalType();

            // The vanilla slot list uses the raw game level, so a high-level save
            // shows every slot unlocked even when the AP effective cap is lower.
            // Re-apply the lock state from the effective level after SetSelect.
            if (Equip && Equip.prototype
                && typeof Equip.prototype.SetSelect === "function"
                && !Equip.prototype.SetSelect.__bbeeMindWrapper) {
                var originalSetSelect = Equip.prototype.SetSelect;
                Equip.prototype.SetSelect = function () {
                    var result = originalSetSelect.apply(this, arguments);
                    if (state.armed && this.listSlotRef
                        && typeof this.listSlotRef.length === "number") {
                        var effective = effectiveLevel();
                        var unlocked = [];
                        for (var index = 0; index < this.listSlotRef.length; index++) {
                            var slotId = SLOT_UI_ORDER[index] || (index + 1);
                            var unlock = slotUnlockLevel(slotId);
                            var locked = unlock > effective;
                            if (this.listSlotRef[index]
                                && typeof this.listSlotRef[index].SetLock === "function") {
                                this.listSlotRef[index].SetLock(locked, unlock);
                            }
                            if (!locked)
                                unlocked.push(String(slotId));
                        }
                        if (this.listUnlockSlot)
                            this.listUnlockSlot = unlocked;
                    }
                    return result;
                };
                Equip.prototype.SetSelect.__bbeeMindWrapper = true;
            }
            state.patches.slotUi = !!(Equip && Equip.prototype
                && Equip.prototype.SetSelect
                && Equip.prototype.SetSelect.__bbeeMindWrapper);

            // The slot overview window (all equipped crystals) and the level-up
            // window both read the raw level for their lock state. Re-apply the
            // effective level after their native refresh so every screen agrees.
            var SlotWindow = windowDefault("Window/Conscious/ConsciousSlot");
            if (SlotWindow && SlotWindow.prototype
                && typeof SlotWindow.prototype.refreshUI === "function"
                && !SlotWindow.prototype.refreshUI.__bbeeMindWrapper) {
                var originalSlotRefresh = SlotWindow.prototype.refreshUI;
                SlotWindow.prototype.refreshUI = function () {
                    var result = originalSlotRefresh.apply(this, arguments);
                    if (state.armed && this.listRefSlot) {
                        var effective = effectiveLevel();
                        var unlocked = 0;
                        var equipped = 0;
                        for (var index = 0; index < this.listRefSlot.length; index++) {
                            var slot = this.listRefSlot[index];
                            if (!slot)
                                continue;
                            if (typeof slot.UpdateSlotLockState === "function")
                                slot.UpdateSlotLockState(effective);
                            if (typeof slot.UpdateEquipCC === "function")
                                slot.UpdateEquipCC(slot.equipCCId);
                            if (slot.unlock)
                                unlocked += 1;
                            if (asId(slot.equipCCId, 0) > 0)
                                equipped += 1;
                        }

                        var binding = db();
                        var total = binding && binding.ConsciousCrystal
                            && typeof binding.ConsciousCrystal.Size === "function"
                            ? binding.ConsciousCrystal.Size()
                            : 0;
                        if (typeof this.refreshEmptyCanEquipTip === "function") {
                            this.refreshEmptyCanEquipTip(
                                unlocked > equipped && total > equipped);
                        }
                    }
                    return result;
                };
                SlotWindow.prototype.refreshUI.__bbeeMindWrapper = true;
            }
            state.patches.slotOverview = !!(SlotWindow && SlotWindow.prototype
                && SlotWindow.prototype.refreshUI
                && SlotWindow.prototype.refreshUI.__bbeeMindWrapper);

            var LevelUpWindow = windowDefault("Window/Conscious/ConsciousLevelUp");
            if (LevelUpWindow && LevelUpWindow.prototype
                && typeof LevelUpWindow.prototype.refreshListSlot === "function"
                && !LevelUpWindow.prototype.refreshListSlot.__bbeeMindWrapper) {
                var originalLevelRefresh = LevelUpWindow.prototype.refreshListSlot;
                LevelUpWindow.prototype.refreshListSlot = function () {
                    var result = originalLevelRefresh.apply(this, arguments);
                    if (state.armed && this.listRef) {
                        var binding = db();
                        var map = binding && binding.Player
                            && binding.Player.Conscious && binding.Player.Conscious.Value
                            ? binding.Player.Conscious.Value.slotCrystalMap
                            : null;
                        var effective = effectiveLevel();
                        for (var index = 0; index < this.listRef.length; index++) {
                            var ref = this.listRef[index];
                            if (!ref || typeof ref.SetSlot !== "function")
                                continue;
                            var crystalId = map
                                ? asId(map[String(ref.slotId)], 0)
                                : 0;
                            ref.SetSlot(crystalId > 0, ref.unlockLevel > effective);
                        }

                        // The original return is the 0-based slot that just unlocked;
                        // suppress the "unlocked" toast when the AP cap still blocks it.
                        if (result >= 0 && this.listRef[result]
                            && this.listRef[result].unlockLevel > effective) {
                            result = -1;
                        }
                    }
                    return result;
                };
                LevelUpWindow.prototype.refreshListSlot.__bbeeMindWrapper = true;
            }
            state.patches.levelUpSlots = !!(LevelUpWindow && LevelUpWindow.prototype
                && LevelUpWindow.prototype.refreshListSlot
                && LevelUpWindow.prototype.refreshListSlot.__bbeeMindWrapper);

            if (Equip && Equip.prototype
                && typeof Equip.prototype.OnEquipClick === "function"
                && !Equip.prototype.OnEquipClick.__bbeeMindWrapper) {
                var originalEquipClick = Equip.prototype.OnEquipClick;
                Equip.prototype.OnEquipClick = function () {
                    if (state.armed) {
                        try {
                            var selected = SelectedCrystal
                                ? asInt(SelectedCrystal.SelectedIndex, -1)
                                : -1;
                            var crystal = selected >= 0 && this.listCrystal
                                ? this.listCrystal[selected]
                                : null;
                            // Allow unequipping a stale missing-item crystal; only
                            // the equip direction is blocked.
                            if (crystalApRequired(crystal) && !crystal.Equiped) {
                                return rejectMissingItem(asId(crystal.Id, 0));
                            }

                            // A high raw level unlocks slots in the vanilla UI even
                            // when the AP effective cap is lower. Refuse before the
                            // original mutates the local slot map and posts a request
                            // that the server will reject (the HTTP error noise).
                            if (crystal && !crystal.Lock && !crystal.Equiped) {
                                var player = playerInstance();
                                var slotMap = player && player.consciousInfo
                                    ? player.consciousInfo.slotCrystalMap
                                    : null;
                                var slotId = firstAvailableSlot(slotMap);
                                if (slotId > 0
                                    && slotUnlockLevel(slotId) > effectiveLevel()) {
                                    return rejectSlotAboveCap(
                                        slotId, effectiveLevel());
                                }
                            }
                        } catch (error) {
                            recordError("mind.equipClick", error);
                        }
                    }
                    return originalEquipClick.apply(this, arguments);
                };
                Equip.prototype.OnEquipClick.__bbeeMindWrapper = true;
            }
            state.patches.equipUi = !!(Equip && Equip.prototype
                && Equip.prototype.OnEquipClick
                && Equip.prototype.OnEquipClick.__bbeeMindWrapper);

            var GM = guideManagerType();
            if (GM && GM.prototype && typeof GM.prototype.GetStatusFromServer === "function"
                && !GM.prototype.GetStatusFromServer.__bbeeMindWrapper) {
                var originalStatus = GM.prototype.GetStatusFromServer;
                var wrappedStatus = async function () {
                    var result = await originalStatus.apply(this, arguments);
                    try {
                        state.loginSeen = true;
                        applyState("login");
                    } catch (error) {
                        recordError("mind.login", error);
                    }
                    return result;
                };
                wrappedStatus.__bbeeMindWrapper = true;
                GM.prototype.GetStatusFromServer = wrappedStatus;
            }
            state.patches.login = !!(GM && GM.prototype && GM.prototype.GetStatusFromServer
                && GM.prototype.GetStatusFromServer.__bbeeMindWrapper);

            state.patched = state.patches.attr
                && state.patches.slot
                && state.patches.effects
                && state.patches.score;
            return state.patched;
        }

        // ------------------------------------------------------------ public API

        function setQuestGrantSuppressed(args) {
            var source = args && Array.isArray(args.questGrantSuppressedCrystals)
                ? args.questGrantSuppressedCrystals
                : FALLBACK_QUEST_GRANT_SUPPRESSED;
            var ids = [];
            for (var index = 0; index < source.length; index++) {
                var id = asInt(source[index], 0);
                if (id > 0 && ids.indexOf(id) < 0)
                    ids.push(id);
            }
            state.questGrantSuppressed = ids;
            state.questGrantSuppressedSet = crystalSetFrom(ids);
        }

        function setAdvancedBossExpected(args) {
            var expected = args && Array.isArray(args.advancedBossCrystals)
                ? args.advancedBossCrystals
                : [];
            var ids = [];
            for (var index = 0; index < expected.length; index++) {
                var id = asInt(expected[index], 0);
                if (id > 0 && ids.indexOf(id) < 0)
                    ids.push(id);
            }
            if (ids.join(",") !== state.advancedBossExpected.join(","))
                state.advancedBossLogged = "";
            state.advancedBossExpected = ids;
        }

        function arm(args) {
            state.armed = !!(args && args.enabled);
            state.copies = Math.max(0, Math.min(MAX_COPIES, asInt(args && args.copies, 0)));
            var crystals = args && Array.isArray(args.crystals) ? args.crystals : [];
            state.crystals = crystals.slice(0);
            state.crystalSet = crystalSetFrom(state.crystals);
            setQuestGrantSuppressed(args);
            setAdvancedBossExpected(args);

            var patched = installPatches();
            applyState("arm");

            return {
                ok: true,
                armed: state.armed,
                patched: patched,
                patchParts: patchParts(),
                copies: state.copies,
                crystals: state.crystals.length,
                questGrantSuppressed: state.questGrantSuppressed.slice(0),
                effective: state.effectiveLevel,
                raw: state.rawLevel
            };
        }

        function apply(args) {
            state.copies = Math.max(0, Math.min(MAX_COPIES, asInt(args && args.copies, 0)));
            var crystals = args && Array.isArray(args.crystals) ? args.crystals : [];
            state.crystals = crystals.slice(0);
            state.crystalSet = crystalSetFrom(state.crystals);
            setQuestGrantSuppressed(args);
            setAdvancedBossExpected(args);

            var patched = installPatches();
            applyState("apply");

            return {
                ok: true,
                armed: state.armed,
                patched: patched,
                copies: state.copies,
                crystals: state.crystals.length,
                effective: state.effectiveLevel,
                raw: state.rawLevel,
                sanitized: state.sanitized
            };
        }

        function patchParts() {
            var parts = [];
            if (state.patches.login)
                parts.push("login");
            if (state.patches.attr)
                parts.push("attr");
            if (state.patches.slot)
                parts.push("slot");
            if (state.patches.effects)
                parts.push("effects");
            if (state.patches.score)
                parts.push("score");
            if (state.patches.levelUp)
                parts.push("levelUp");
            if (state.patches.crystal)
                parts.push("crystal");
            if (state.patches.questGrant)
                parts.push("questGrant");
            if (state.patches.crystalUi)
                parts.push("crystalUi");
            if (state.patches.crystalDesc)
                parts.push("crystalDesc");
            if (state.patches.slotUi)
                parts.push("slotUi");
            if (state.patches.slotOverview)
                parts.push("slotOverview");
            if (state.patches.levelUpSlots)
                parts.push("levelUpSlots");
            if (state.patches.equipUi)
                parts.push("equipUi");
            return parts.length > 0 ? parts.join(",") : "none";
        }

        function snapshot() {
            // The Conscious window module may load after the arm/login pass. Re-run the
            // idempotent patch installer so the crystal list lock and equip-click gate
            // are present even when the first arm happened before the module existed.
            if (state.armed && (!state.patches.crystalUi
                || !state.patches.crystalDesc || !state.patches.slotUi
                || !state.patches.slotOverview || !state.patches.levelUpSlots
                || !state.patches.equipUi)) {
                try {
                    installPatches();
                } catch (error) {
                    recordError("mind.uiPatches", error);
                }
            }

            if (!state.namesLogged && Date.now() >= state.namesNextAt) {
                state.namesNextAt = Date.now() + 5000;
                dumpCrystalNames("snapshot");
            }

            // The server assigns DB.Player.ConsciousTask after login; keep the map
            // complete for the game's RedPointData.UpdateConscious call at run end.
            if (state.armed)
                ensureTaskDbCoverage();

            // #152: re-resolve on the 1 Hz poll so a late Xlsx load or a platform change
            // updates the F1 count without waiting for the next arm.
            if (state.armed)
                refreshAdvancedBossRows("snapshot");

            var pool = poolState();
            var equipped = equippedSlots();
            var owned = pool.owned;
            var equippedUsable = [];
            for (var slotKey in equipped) {
                if (Object.prototype.hasOwnProperty.call(equipped, slotKey)) {
                    if (isCrystalUsable(parseInt(slotKey, 10) || 0, equipped[slotKey]))
                        equippedUsable.push(equipped[slotKey]);
                }
            }

            return {
                ok: true,
                version: state.version,
                armed: state.armed,
                patched: state.patched,
                patchParts: patchParts(),
                loginSeen: state.loginSeen,
                copies: state.copies,
                apCrystals: state.crystals.slice(0),
                questGrantSuppressed: state.questGrantSuppressed.slice(0),
                rawLevel: rawLevel(),
                effectiveLevel: state.armed ? effectiveLevel() : 0,
                ownedCrystals: owned,
                equipped: equipped,
                equippedUsable: equippedUsable,
                poolCrystals: pool.pool,
                confCrystals: pool.conf,
                confOnlyCrystals: pool.confOnly,
                outsidePool: pool.outside,
                poolMismatch: pool.mismatch,
                poolSignature: state.poolSignature,
                poolId: state.poolId,
                confRows: modules() && modules().xlsx.ConsciousCrystalConf
                    && modules().xlsx.ConsciousCrystalConf.All
                    ? modules().xlsx.ConsciousCrystalConf.All.length : 0,
                poolRows: modules() && modules().xlsx.ConsciousCrystalPool
                    && modules().xlsx.ConsciousCrystalPool.All
                    ? modules().xlsx.ConsciousCrystalPool.All.length : 0,
                levelRows: modules() && modules().xlsx.ConsciousLevelConf
                    && modules().xlsx.ConsciousLevelConf.All
                    ? modules().xlsx.ConsciousLevelConf.All.length : 0,
                levelRevision: state.levelRevision,
                crystalRevision: state.crystalRevision,
                sanitized: state.sanitized,
                precompletedTasks: state.precompletedTasks,
                taskCoverage: state.taskCoverage,
                lockedAttempts: state.lockedAttempts,
                advancedBossCrystals: state.advancedBossIds.slice(0),
                advancedBossExpected: state.advancedBossExpected.length,
                advancedBossMismatch: state.advancedBossMismatch,
                crossModeCredits: state.crossModeCredits,
                lastCrossCredit: state.lastCrossCredit,
                errors: state.errors,
                lastError: state.lastError,
                lastAction: state.lastAction
            };
        }

        function debugGrantCurrency(args) {
            if (!state.armed) {
                return { ok: false, reason: "Archipelago is inactive" };
            }

            var mods = modules();
            if (!mods) {
                return { ok: false, reason: "the mind modules are unavailable" };
            }

            var amount = Math.max(1, Math.min(1000000, asInt(args && args.amount, 10000)));
            var P = mods.pbdef;
            var resources = [];
            var costs = [];
            var seen = {};
            var sources = { level: 0, unlock: 0, upgrade: 0 };
            var blockedItems = [4001, 4091, 4092];

            var isBlocked = function (type, id) {
                return type === P.EResourceType.Item
                    && blockedItems.indexOf(id) >= 0;
            };

            var add = function (type, id, count, source) {
                if (typeof type !== "number" || id < 0 || count <= 0 || isBlocked(type, id))
                    return;
                var key = type + ":" + id;
                if (seen[key])
                    return;
                seen[key] = true;
                sources[source] = (sources[source] || 0) + 1;
                resources.push(new P.STResource({ type: type, id: id, count: count }));
            };

            var addCosts = function (cost, source) {
                if (!cost || typeof cost.length !== "number")
                    return;
                for (var index = 0; index < cost.length; index++) {
                    var resource = cost[index];
                    if (resource) {
                        var resourceId = asInt(resource.id, 0);
                        var resourceCount = asInt(resource.count, 0);
                        costs.push({
                            source: source,
                            type: resource.type,
                            id: resourceId,
                            count: resourceCount
                        });
                        add(
                            resource.type,
                            resourceId,
                            Math.max(amount, resourceCount),
                            source);
                    }
                }
            };

            try {
                dumpCrystalNames("currency");
                // Mind level-up uses ConsciousLevelConf.Get(level).cost.
                var current = levelConf(Math.max(1, rawLevel()));
                addCosts(current && current.cost, "level");

                // Every pool crystal's level-1 cost is its unlock currency.
                var pool = poolIds();
                for (var poolIndex = 0; poolIndex < pool.length; poolIndex++) {
                    var unlock = crystalConf(pool[poolIndex], 1);
                    addCosts(unlock && unlock.cost, "unlock");
                }

                // Every owned crystal's next-level cost is its upgrade currency.
                var owned = ownedCrystals();
                for (var ownedIndex = 0; ownedIndex < owned.length; ownedIndex++) {
                    if (owned[ownedIndex].level >= 3)
                        continue;
                    var upgrade = crystalConf(owned[ownedIndex].id, owned[ownedIndex].level + 1);
                    addCosts(upgrade && upgrade.cost, "upgrade");
                }

                if (resources.length === 0) {
                    return {
                        ok: false,
                        reason: "no currency resource is available (conf=" +
                            (mods.xlsx.ConsciousCrystalConf && mods.xlsx.ConsciousCrystalConf.All
                                ? mods.xlsx.ConsciousCrystalConf.All.length : 0) +
                            " pool=" + (pool ? pool.length : 0) +
                            " level=" + (mods.xlsx.ConsciousLevelConf
                                && mods.xlsx.ConsciousLevelConf.All
                                ? mods.xlsx.ConsciousLevelConf.All.length : 0) + ")"
                    };
                }

                mods.player.AddResource(P.EResourceChangeReason.Gm, 0, ...resources);
                var pack = typeof mods.player.GetChangePack === "function"
                    ? mods.player.GetChangePack()
                    : null;
                if (pack && pack.list && pack.list.length > 0 && mods.rc
                    && typeof mods.rc.UpdateChanges === "function") {
                    mods.rc.UpdateChanges(pack.list);
                }

                var granted = [];
                for (var grantedIndex = 0; grantedIndex < resources.length; grantedIndex++) {
                    var grantedResource = resources[grantedIndex];
                    granted.push({
                        type: grantedResource.type,
                        id: grantedResource.id,
                        count: grantedResource.count
                    });
                }

                var names = [];
                var nameIds = pool.length > 0 ? pool : confIds();
                for (var nameIndex = 0; nameIndex < nameIds.length; nameIndex++) {
                    names.push({
                        id: nameIds[nameIndex],
                        text: crystalName(nameIds[nameIndex])
                    });
                }

                log("warn", "debug currency granted amount=" + amount +
                    " resources=" + granted.length +
                    " level=" + sources.level +
                    " unlock=" + sources.unlock +
                    " upgrade=" + sources.upgrade);
                return {
                    ok: true,
                    amount: amount,
                    rawLevel: rawLevel(),
                    sources: sources,
                    costs: costs,
                    granted: granted,
                    names: names,
                    pack: pack && pack.list ? pack.list.length : 0
                };
            } catch (error) {
                recordError("mind.debugCurrency", error);
                return { ok: false, reason: errorText(error) };
            }
        }

        try {
            installPatches();
        } catch (error) {
            recordError("mind.install", error);
        }

        return {
            arm: arm,
            apply: apply,
            state: snapshot,
            creditExtremeBossKill: creditExtremeBossKill,
            debugGrantCurrency: debugGrantCurrency
        };
    });
})(globalThis.bbee && globalThis.bbee.ap);
