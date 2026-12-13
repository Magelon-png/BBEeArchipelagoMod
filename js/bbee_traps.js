// @version 4
// bbee_traps.js — V1 trap application (#79).
//
// The AP world sends one of three effect items (`trap_short`, `trap_burst`,
// `trap_run`). C# queues each receipt in the save ledger; this module injects the debuffs
// at a room-finish boundary, expires them from an AP-owned budget, and never touches the
// game from the socket callback or a menu. A burst receipt applies one to five distinct
// pool-1 debuffs that all share the same five-room budget (#159). v4 expires a tier's
// rows as ONE aggregated notice, so a burst toast happens once instead of once per debuff.
//
// The model's `buffInfo.sanDebuffsRound` is authoritative. Entries are added once by
// `buffId`; the run copy is assigned the same array when the objects differ, and removal
// is by `buffId` (never by object identity). The decision table lives in C# when the
// injected bridge is visible; a local mirror keeps the feature working when it is not,
// and the resulting state is committed through `TrapState`/`TrapCommit`.

"use strict";

(function (ap) {
    if (!ap || typeof ap.register !== "function") {
        return;
    }

    if (typeof ap.getModule === "function" && ap.getModule("traps")) {
        return;
    }

    ap.register("traps", function (runtime) {
        var SHORT_ROOMS = 5;
        var BURST_MAX = 5;
        var MAX_CONSUMED = 1024;
        // Severity budget by duration (reference 79): short/burst may draw 1..3, the
        // longer-lived zone/run receipts stop at 2. Mirrors ApTrapPolicy in C#.
        var SHORT_BURST_MAX_SEVERITY = 3;
        var LONG_LIVED_MAX_SEVERITY = 2;
        // The native BuffRound row must outlive every room; the C# budget owns the real
        // expiry, so a row created here gets the game's "never expires by rounds" value.
        var TRAP_EFFECT_ROUND = 999;

        var state = {
            version: "4",
            armed: false,
            scope: "",
            loaded: false,
            patched: false,
            patches: {
                updateBuffInfo: false,
                stageInit: false,
                clear: false,
                quit: false
            },
            catalog: [],
            pending: [],
            active: [],
            consumed: {},
            consumedCount: 0,
            roomCounter: 0,
            lastRoomKey: "",
            notices: [],
            valid: 0,
            invalid: 0,
            disabled: 0,
            invalidIds: [],
            invalidLogged: {},
            validationKey: "",
            runPhase: 0,
            battleClass: "",
            applied: 0,
            extended: 0,
            expired: 0,
            lastBurstCount: 0,
            gameRemoved: 0,
            skipped: 0,
            calls: 0,
            commitPending: false,
            lastCommitAt: 0,
            errors: 0,
            lastError: "",
            lastAction: "",
            lastMissingKey: "",
            bridgeMissing: false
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
                    state.bridgeMissing = false;
                    return type;
                }
            } catch (error) {
                // The injected type may not be visible; the local mirror is used.
            }

            bridgeFailedAt = now;
            state.bridgeMissing = true;
            return null;
        }

        function log(level, message) {
            var text = "[Traps] " + String(message || "");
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

        function emitEvent(type, message, key, json) {
            if (!runtime || typeof runtime.push !== "function") {
                return false;
            }

            try {
                runtime.push(type, message, key, JSON.stringify(json));
                return true;
            } catch (error) {
                recordError("traps.push", error);
                return false;
            }
        }

        // ------------------------------------------------------------ game modules

        function breedRunClass() {
            return unwrap(tryRequire("GamePlay/BattleBreedRun/BattleBreedRun"));
        }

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

        function modelClass() {
            var module = tryRequire("Server/Model/BreedDungeon");
            return module && (module.ModelBreedDungeon || (module.default && module.default.ModelBreedDungeon));
        }

        function pbdef() {
            var module = tryRequire("Gen/pbdef");
            return module && (module.default ? module.default : module);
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

        function localization() {
            try {
                var csharp = tryRequire("csharp");
                var manager = csharp && csharp.Localization && csharp.Localization.LocalizationManager;
                if (!manager) {
                    return null;
                }

                var instance = manager.Instance || manager.instance;
                if (instance) {
                    return instance;
                }

                var U = unwrap(tryRequire("Core/Util"));
                if (U && typeof U.GetSingleton === "function") {
                    return U.GetSingleton(manager);
                }

                return manager;
            } catch (error) {
                return null;
            }
        }

        function maxPhaseOf(dungeonId) {
            var X = xlsx();
            var conf = X && X.BreedDungeonConf;
            if (!conf || dungeonId <= 0) {
                return 0;
            }

            try {
                var all = conf.All;
                if (all && all.length) {
                    for (var index = 0; index < all.length; index++) {
                        var candidate = all[index];
                        if (asInt(candidate.breedDungeonId, 0) === dungeonId) {
                            return asInt(candidate.maxPhase, 0);
                        }
                    }
                    return 0;
                }

                var row = typeof conf.Get === "function" ? conf.Get(dungeonId, 0) : null;
                return row ? asInt(row.maxPhase, 0) : 0;
            } catch (error) {
                return 0;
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

            if (className && className !== "BattleBreed") {
                return null;
            }

            return run;
        }

        function runFacts(run) {
            var phase = run && run.curPhaseInfo ? run.curPhaseInfo : null;
            var currentPhase = asInt(run && run.currentPhase, 0);
            var dungeonId = asInt(run && run.dungeonId, 0);
            var maxPhase = maxPhaseOf(dungeonId);
            var phaseFinished = false;
            try {
                phaseFinished = !!(phase && phase.finished);
            } catch (error) {
                phaseFinished = false;
            }

            var finished = false;
            try {
                finished = !!(run && run.dungeon && run.dungeon.finished === true);
            } catch (error) {
                finished = false;
            }
            if (!finished && phaseFinished && maxPhase > 0 && currentPhase >= maxPhase) {
                finished = true;
            }

            return {
                inRun: !!run,
                actorId: asInt(run && run.actorId, 0),
                dungeonId: dungeonId,
                currentPhase: currentPhase,
                phaseIndex: phase ? asInt(phase.phaseIndex, currentPhase) : currentPhase,
                stageIndex: asInt(phase && phase.currentStageIndex, 0),
                maxPhase: maxPhase,
                phaseFinished: phaseFinished,
                finished: finished
            };
        }

        function battleClassNow() {
            try {
                var BattleJs = battleJsClass();
                return BattleJs && BattleJs.Instance
                    ? String(BattleJs.Instance.BattleClassName || "")
                    : "";
            } catch (error) {
                return "";
            }
        }

        function updateRun(facts) {
            if (!facts) {
                return;
            }
            state.runPhase = facts.phaseIndex;
            state.battleClass = battleClassNow();
        }

        // ------------------------------------------------------------ live catalog

        function markInvalid(entry, reason) {
            state.invalid += 1;
            var id = entry && entry.id ? String(entry.id) : String(entry && entry.buffId);
            if (state.invalidIds.indexOf(id) < 0) {
                state.invalidIds.push(id);
            }
            if (state.invalidLogged[id] !== true) {
                state.invalidLogged[id] = true;
                log("warn", "skipped trap " + id + ": " + reason);
            }
        }

        function validateCatalog() {
            var X = xlsx();
            var conf = X && X.BreedDungeonSanBuffLevelConf;
            var all = conf && conf.All ? conf.All : null;
            var key = all ? String(all.length) + ":" + String(state.catalog.length) : "none";
            if (key === state.validationKey && all && all.length > 0) {
                return;
            }

            state.validationKey = key;
            state.valid = 0;
            state.invalid = 0;
            state.disabled = 0;
            state.invalidIds = [];

            if (!all || all.length === 0) {
                state.validationKey = "";
                return;
            }

            var loc = localization();
            if (!loc || typeof loc.IsExist !== "function") {
                state.validationKey = "";
                return;
            }

            for (var index = 0; index < state.catalog.length; index++) {
                var entry = state.catalog[index];
                if (entry && entry.disabled === true) {
                    state.disabled += 1;
                    continue;
                }
                var buffId = asInt(entry.buffId, 0);
                if (buffId <= 0) {
                    markInvalid(entry, "missing buffId");
                    continue;
                }

                var row = null;
                for (var rowIndex = 0; rowIndex < all.length; rowIndex++) {
                    var candidate = all[rowIndex];
                    if (asInt(candidate.buffId, 0) === buffId && asInt(candidate.level, 0) === 1) {
                        row = candidate;
                        break;
                    }
                }

                if (!row) {
                    markInvalid(entry, "no level-1 BreedDungeonSanBuffLevelConf row");
                    continue;
                }

                var trigger = row.trigger || row.envTrigger;
                var triggerId = trigger ? asInt(trigger.id, 0) : 0;
                if (triggerId <= 0) {
                    markInvalid(entry, "no trigger/envTrigger id");
                    continue;
                }

                var nameKey = "TriggerName_" + String(triggerId);
                var descKey = "TriggerDesc_" + String(triggerId);
                if (!loc.IsExist(nameKey) || !loc.IsExist(descKey)) {
                    markInvalid(entry, "missing " + nameKey + "/" + descKey);
                    continue;
                }

                state.valid += 1;
            }

            // A missing table/localization row can be a late-load state; retry instead of
            // permanently marking the catalog invalid.
            if (state.invalid > 0) {
                state.validationKey = "";
            }
        }

        function validBuffIds() {
            validateCatalog();
            var result = [];
            if (state.valid === 0) {
                return result;
            }

            var X = xlsx();
            var conf = X && X.BreedDungeonSanBuffLevelConf;
            var all = conf && conf.All ? conf.All : [];
            var loc = localization();
            if (!loc) {
                return result;
            }

            for (var index = 0; index < state.catalog.length; index++) {
                var entry = state.catalog[index];
                if (entry && entry.disabled === true) {
                    continue;
                }
                var buffId = asInt(entry.buffId, 0);
                var row = null;
                for (var rowIndex = 0; rowIndex < all.length; rowIndex++) {
                    var candidate = all[rowIndex];
                    if (asInt(candidate.buffId, 0) === buffId && asInt(candidate.level, 0) === 1) {
                        row = candidate;
                        break;
                    }
                }
                if (!row) {
                    continue;
                }
                var trigger = row.trigger || row.envTrigger;
                var triggerId = trigger ? asInt(trigger.id, 0) : 0;
                if (triggerId <= 0) {
                    continue;
                }
                if (loc.IsExist("TriggerName_" + String(triggerId))
                    && loc.IsExist("TriggerDesc_" + String(triggerId))) {
                    result.push(buffId);
                }
            }

            return result;
        }

        // ------------------------------------------------------------ model helpers

        function modelBuffIds(model) {
            try {
                var list = model && model.buffInfo ? model.buffInfo.sanDebuffsRound : null;
                if (!list || !list.length) {
                    return [];
                }
                var ids = [];
                for (var index = 0; index < list.length; index++) {
                    var buffId = asInt(list[index] && list[index].buffId, 0);
                    if (buffId > 0) {
                        ids.push(buffId);
                    }
                }
                return ids;
            } catch (error) {
                return [];
            }
        }

        function foreignBuffIds(model) {
            var owned = {};
            for (var index = 0; index < state.active.length; index++) {
                var buffId = asInt(state.active[index].buffId, 0);
                if (buffId > 0) {
                    owned[String(buffId)] = true;
                }
            }

            return modelBuffIds(model).filter(function (buffId) {
                return owned[String(buffId)] !== true;
            });
        }

        function applyDecisionToModel(model, decision) {
            if (!model || !decision) {
                return false;
            }

            var remove = {};
            var removeIds = decision.removeBuffIds || [];
            for (var index = 0; index < removeIds.length; index++) {
                remove[String(asInt(removeIds[index], 0))] = true;
            }

            var buff = model.buffInfo;
            if (!buff) {
                return false;
            }

            var list = buff.sanDebuffsRound || [];
            if (removeIds.length > 0) {
                var kept = [];
                for (var rowIndex = 0; rowIndex < list.length; rowIndex++) {
                    var row = list[rowIndex];
                    var rowBuffId = asInt(row && row.buffId, 0);
                    if (remove[String(rowBuffId)] !== true) {
                        kept.push(row);
                    }
                }
                list = kept;
            }

            var additions = decision.add || [];
            if (additions.length > 0) {
                var P = pbdef();
                if (!P || !P.BuffRound || typeof P.BuffRound.create !== "function") {
                    recordError("traps.apply", "Gen/pbdef BuffRound is unavailable");
                    return false;
                }

                var present = {};
                for (var presentIndex = 0; presentIndex < list.length; presentIndex++) {
                    var presentId = asInt(list[presentIndex] && list[presentIndex].buffId, 0);
                    if (presentId > 0) {
                        present[String(presentId)] = true;
                    }
                }

                for (var addIndex = 0; addIndex < additions.length; addIndex++) {
                    var buffId = asInt(additions[addIndex].buffId, 0);
                    if (buffId <= 0 || present[String(buffId)] === true) {
                        continue;
                    }
                    list.push(P.BuffRound.create({ buffId: buffId, effectRound: TRAP_EFFECT_ROUND }));
                    present[String(buffId)] = true;
                }
            }

            buff.sanDebuffsRound = list;

            // The run copy is often a different object (and sometimes a different array).
            // Share the authoritative list instead of pushing a second row.
            var run = individualRun();
            var runBuff = run && run.dungeon && run.dungeon.buffInfo;
            if (runBuff && runBuff !== buff && runBuff.sanDebuffsRound !== list) {
                runBuff.sanDebuffsRound = list;
            }

            return true;
        }

        function refreshTrapHud() {
            try {
                var BattleJs = battleJsClass();
                var battle = BattleJs && BattleJs.Instance;
                var ui = battle && battle.BreedUI;
                var widget = ui && ui.WidgetBreedStatus;
                if (widget && typeof widget.RefreshSanBuffsAndRoomBuff === "function") {
                    widget.RefreshSanBuffsAndRoomBuff();
                    return true;
                }
            } catch (error) {
                recordError("traps.hud", error);
            }
            return false;
        }

        // The game can remove a curse early: the zone-clear/rest-room RemoveSanDebuff
        // device removes one row from sanDebuffsRound, and a rest/shop can do the same.
        // The model is authoritative, so a still-active AP trap whose buffId vanished is
        // gone; clear it from the ledger so it stops consuming an active slot/budget.
        function reconcileGameRemoved(model, decision) {
            if (!model || !decision || !decision.active || decision.active.length === 0) {
                return 0;
            }

            var present = {};
            var ids = modelBuffIds(model);
            for (var index = 0; index < ids.length; index++) {
                present[String(ids[index])] = true;
            }

            var kept = [];
            var removed = 0;
            for (var activeIndex = 0; activeIndex < decision.active.length; activeIndex++) {
                var trap = decision.active[activeIndex];
                var buffId = asInt(trap.buffId, 0);
                if (buffId <= 0 || present[String(buffId)] === true) {
                    kept.push(trap);
                    continue;
                }

                removed += 1;
                state.gameRemoved += 1;
                var display = String(trap.display || trap.trapId || buffId);
                decision.notices = decision.notices || [];
                decision.notices.push({
                    kind: "expired",
                    trap: display,
                    display: display,
                    tier: String(trap.tier || ""),
                    rooms: 0,
                    buffId: buffId,
                    message: "Trap removed by the game: " + display
                });
                log("info", "trap " + display + " (buff " + String(buffId) +
                    ") was removed by the game at room " + String(state.roomCounter));
            }

            if (removed > 0) {
                decision.active = kept;
                state.lastAction = "game removed " + String(removed) +
                    " active trap(s) at room " + String(state.roomCounter);
            }
            return removed;
        }

        // ------------------------------------------------------------ local policy mirror

        function tierOf(value) {
            if (value === "short" || value === "burst" || value === "zone" || value === "run") {
                return value;
            }
            return "";
        }

        function durationText(tier) {
            if (tier === "short") {
                return "for 5 rooms";
            }
            if (tier === "burst") {
                return "for 5 rooms";
            }
            if (tier === "zone") {
                return "until the end of this zone";
            }
            if (tier === "run") {
                return "until the end of this run";
            }
            return "";
        }

        function formatMessage(entry, tier) {
            var message = String(entry.message || ("Trap: " + String(entry.display || "") + " {duration}."));
            return message.replace("{duration}", durationText(tier));
        }

        function appliedNotice(entry, tier) {
            return {
                kind: "applied",
                trap: entry.display,
                display: entry.display,
                tier: tier,
                rooms: (tier === "short" || tier === "burst") ? SHORT_ROOMS : 0,
                count: 1,
                buffId: asInt(entry.buffId, 0),
                message: formatMessage(entry, tier)
            };
        }

        // One aggregated notice for a whole burst receipt (#159).
        function burstNotice(count) {
            var noun = count === 1 ? "debuff" : "debuffs";
            return {
                kind: "applied",
                trap: "Trap: Debuff Burst",
                display: "Debuff Burst",
                tier: "burst",
                rooms: SHORT_ROOMS,
                count: count,
                buffId: 0,
                message: "Trap: Debuff Burst - " + String(count) + " " + noun +
                    " for " + String(SHORT_ROOMS) + " rooms."
            };
        }

        function expiredNotice(trap) {
            var display = trap.display || trap.trapId || "trap";
            return {
                kind: "expired",
                trap: display,
                display: display,
                tier: trap.tier || "",
                rooms: 0,
                buffId: asInt(trap.buffId, 0),
                count: 1,
                message: "Trap expired: " + display
            };
        }

        // The player-facing trap name of a tier, mirroring the applied notices.
        function tierTrapName(tier) {
            if (tier === "short") {
                return { trap: "Trap: Short Debuff", display: "Short Debuff" };
            }
            if (tier === "burst") {
                return { trap: "Trap: Debuff Burst", display: "Debuff Burst" };
            }
            if (tier === "zone") {
                return { trap: "Trap: Zone Debuff", display: "Zone Debuff" };
            }
            if (tier === "run") {
                return { trap: "Trap: Run Debuff", display: "Run Debuff" };
            }
            return null;
        }

        // One notice per expiring tier group (#159 follow-up): a burst receipt applies
        // several debuffs at once and they expire together as one aggregated toast. A
        // single row keeps the historical per-debuff notice.
        function pushExpiredNotices(notices, removed) {
            var groups = {};
            var order = [];
            for (var index = 0; index < removed.length; index++) {
                var tier = String(removed[index].tier || "");
                if (!groups[tier]) {
                    groups[tier] = [];
                    order.push(tier);
                }
                groups[tier].push(removed[index]);
            }
            for (var groupIndex = 0; groupIndex < order.length; groupIndex++) {
                var tier = order[groupIndex];
                var rows = groups[tier];
                if (rows.length === 1) {
                    notices.push(expiredNotice(rows[0]));
                    continue;
                }
                var names = tierTrapName(tier) ||
                    { trap: String(rows.length) + " active trap(s)", display: tier };
                notices.push({
                    kind: "expired",
                    trap: names.trap,
                    display: names.display,
                    tier: tier,
                    rooms: 0,
                    buffId: 0,
                    count: rows.length,
                    message: "Trap expired: " + names.trap + " - " + String(rows.length) +
                        " debuffs"
                });
            }
        }

        function isDisabledTrap(trap) {
            var trapId = trap && trap.trapId ? String(trap.trapId) : "";
            var buffId = asInt(trap && trap.buffId, 0);
            for (var index = 0; index < state.catalog.length; index++) {
                var entry = state.catalog[index];
                if (!entry || entry.disabled !== true) {
                    continue;
                }
                if ((trapId && String(entry.id) === trapId)
                    || (buffId > 0 && asInt(entry.buffId, 0) === buffId)) {
                    return true;
                }
            }
            return false;
        }

        function expireActive(active, roomCounter, phaseIndex, includeShort) {
            var kept = [];
            var removed = [];

            for (var index = 0; index < active.length; index++) {
                var trap = active[index];
                var tier = tierOf(trap.tier);
                var expired = isDisabledTrap(trap);
                if (!expired && (tier === "short" || tier === "burst") && includeShort) {
                    expired = asInt(trap.expiresAt, 0) > 0
                        && roomCounter >= asInt(trap.expiresAt, 0);
                } else if (!expired && tier === "zone") {
                    expired = phaseIndex > 0 && asInt(trap.expiresAt, 0) !== phaseIndex;
                }

                if (expired) {
                    removed.push(trap);
                } else {
                    kept.push(trap);
                }
            }

            return { kept: kept, removed: removed };
        }

        function cloneActive(active) {
            var result = [];
            for (var index = 0; index < active.length; index++) {
                var trap = active[index];
                result.push({
                    streamIndex: asInt(trap.streamIndex, 0),
                    trapId: String(trap.trapId || ""),
                    tier: String(trap.tier || ""),
                    buffId: asInt(trap.buffId, 0),
                    expiresAt: asInt(trap.expiresAt, 0),
                    severity: asInt(trap.severity, 0),
                    display: String(trap.display || "")
                });
            }
            return result;
        }

        function localPolicy(request) {
            var decision = {
                ok: true,
                event: request.event,
                action: "",
                roomCounter: asInt(request.roomCounter, 0),
                lastRoomKey: String(request.lastRoomKey || ""),
                active: cloneActive(request.active || []),
                consumed: [],
                removeBuffIds: [],
                add: [],
                notices: [],
                errors: []
            };

            if (!request.enabled) {
                decision.action = "disabled";
                return decision;
            }

            if (request.event === "runEnd") {
                decision.active = [];
                decision.roomCounter = 0;
                decision.lastRoomKey = "";
                decision.action = "run end: active traps cleared";
                return decision;
            }

            var run = request.run || {};
            if (!run.inRun
                || (run.battleClass && run.battleClass !== "BattleBreed")) {
                decision.action = "waiting for an individual Breed run";
                return decision;
            }

            var phaseIndex = asInt(run.phaseIndex, 0);

            if (request.event === "stageInit") {
                var atStage = expireActive(decision.active, 0, phaseIndex, false);
                decision.active = atStage.kept;
                for (var stageIndex = 0; stageIndex < atStage.removed.length; stageIndex++) {
                    var removedTrap = atStage.removed[stageIndex];
                    decision.removeBuffIds.push(asInt(removedTrap.buffId, 0));
                }
                pushExpiredNotices(decision.notices, atStage.removed);
                decision.action = atStage.removed.length === 0
                    ? "stage init: no expired trap"
                    : "stage init: expired " + String(atStage.removed.length) + " trap(s)";
                return decision;
            }

            if (request.event !== "roomFinish") {
                decision.action = "ignored event " + String(request.event || "<none>");
                return decision;
            }

            if (run.finished) {
                decision.action = "run finished: no new trap";
                return decision;
            }

            var roomKey = String(asInt(run.phaseIndex, 0)) + ":" + String(asInt(run.stageIndex, 0));
            if (roomKey !== decision.lastRoomKey) {
                decision.roomCounter += 1;
                decision.lastRoomKey = roomKey;
            }

            var atRoom = expireActive(decision.active, decision.roomCounter, phaseIndex, true);
            decision.active = atRoom.kept;
            for (var roomIndex = 0; roomIndex < atRoom.removed.length; roomIndex++) {
                var expiredTrap = atRoom.removed[roomIndex];
                var expiredBuffId = asInt(expiredTrap.buffId, 0);
                if (decision.removeBuffIds.indexOf(expiredBuffId) < 0) {
                    decision.removeBuffIds.push(expiredBuffId);
                }
            }
            pushExpiredNotices(decision.notices, atRoom.removed);

            var pending = (request.pending || []).slice(0).sort(function (left, right) {
                return asInt(left.streamIndex, 0) - asInt(right.streamIndex, 0);
            });

            if (pending.length === 0) {
                decision.action = "room " + String(decision.roomCounter) + ": no trap applied";
                return decision;
            }

            var valid = {};
            var validList = request.validBuffIds || [];
            for (var validIndex = 0; validIndex < validList.length; validIndex++) {
                valid[String(asInt(validList[validIndex], 0))] = true;
            }

            var foreign = {};
            var foreignList = request.foreignBuffIds || [];
            for (var foreignIndex = 0; foreignIndex < foreignList.length; foreignIndex++) {
                foreign[String(asInt(foreignList[foreignIndex], 0))] = true;
            }

            var appliedCount = 0;
            for (var pendingIndex = 0; pendingIndex < pending.length; pendingIndex++) {
                var receipt = pending[pendingIndex];
                var tier = tierOf(receipt.tier);
                if (!tier) {
                    decision.consumed.push(asInt(receipt.streamIndex, 0));
                    decision.errors.push("pending trap " + String(receipt.streamIndex) + " has an unknown tier");
                    continue;
                }

                var cap = (tier === "short" || tier === "burst")
                    ? SHORT_BURST_MAX_SEVERITY
                    : LONG_LIVED_MAX_SEVERITY;
                var eligible = [];
                for (var catalogIndex = 0; catalogIndex < state.catalog.length; catalogIndex++) {
                    var entry = state.catalog[catalogIndex];
                    if (entry && entry.disabled === true) {
                        continue;
                    }
                    var entryBuffId = asInt(entry.buffId, 0);
                    if (asInt(entry.severity, 0) > cap) {
                        continue;
                    }
                    if ((entry.tiers || []).indexOf(tier) < 0) {
                        continue;
                    }
                    if (valid[String(entryBuffId)] !== true) {
                        continue;
                    }

                    var existing = false;
                    for (var activeIndex = 0; activeIndex < decision.active.length; activeIndex++) {
                        if (asInt(decision.active[activeIndex].buffId, 0) === entryBuffId) {
                            existing = true;
                            break;
                        }
                    }

                    // Duplicate effects are rerolled, never merged.
                    if (existing) {
                        continue;
                    }

                    if (foreign[String(entryBuffId)] === true) {
                        continue;
                    }

                    // No active-count or severity budget; all fresh debuffs are eligible.
                    eligible.push(entry);
                }

                if (eligible.length === 0) {
                    decision.errors.push(
                        "pending trap " + String(receipt.streamIndex) + " (" + tier +
                        ") has no fresh debuff (all usable effects are already active or excluded)");
                    continue;
                }

                if (tier === "burst") {
                    // #159: a uniformly random 1..5 distinct debuffs, all sharing the
                    // short five-room budget. Fewer than N fresh debuffs applies the
                    // available count and still consumes the receipt.
                    var wanted = 1 + Math.floor(Math.random() * BURST_MAX);
                    var take = Math.min(wanted, eligible.length);
                    var burstPool = eligible.slice(0);
                    var burstExpiry = decision.roomCounter + SHORT_ROOMS;
                    for (var pickIndex = 0; pickIndex < take; pickIndex++) {
                        var picked = burstPool.splice(
                            Math.floor(Math.random() * burstPool.length), 1)[0];
                        var burstTrap = {
                            streamIndex: asInt(receipt.streamIndex, 0),
                            trapId: String(picked.id || ""),
                            tier: "burst",
                            buffId: asInt(picked.buffId, 0),
                            expiresAt: burstExpiry,
                            severity: asInt(picked.severity, 0),
                            display: String(picked.display || "")
                        };
                        decision.active.push(burstTrap);
                        decision.add.push(burstTrap);
                    }

                    decision.notices.push(burstNotice(take));
                    decision.consumed.push(asInt(receipt.streamIndex, 0));
                    appliedCount += 1;
                    continue;
                }

                var choice = eligible[Math.floor(Math.random() * eligible.length)];
                var activeTrap = {
                    streamIndex: asInt(receipt.streamIndex, 0),
                    trapId: String(choice.id || ""),
                    tier: tier,
                    buffId: asInt(choice.buffId, 0),
                    expiresAt: tier === "short" ? decision.roomCounter + SHORT_ROOMS : (tier === "zone" ? phaseIndex : 0),
                    severity: asInt(choice.severity, 0),
                    display: String(choice.display || "")
                };
                decision.active.push(activeTrap);
                decision.add.push(activeTrap);
                decision.notices.push(appliedNotice(choice, tier));
                appliedCount += 1;

                decision.consumed.push(asInt(receipt.streamIndex, 0));
            }

            decision.action = appliedCount === 0
                ? "room " + String(decision.roomCounter) + ": no trap applied"
                : "room " + String(decision.roomCounter) + ": applied " +
                  String(appliedCount) + " trap(s)";
            return decision;
        }

        // ------------------------------------------------------------ decision plumbing

        function buildRequest(model, eventName) {
            var run = individualRun();
            var facts = runFacts(run);
            updateRun(facts);
            var phase = run && run.curPhaseInfo ? run.curPhaseInfo : null;

            return {
                enabled: state.armed,
                event: eventName,
                seed: (Date.now() ^ (state.roomCounter * 2654435761)) | 0,
                run: {
                    inRun: !!run,
                    actorId: facts.actorId,
                    dungeonId: facts.dungeonId,
                    phaseIndex: phase ? asInt(phase.phaseIndex, facts.currentPhase) : facts.currentPhase,
                    stageIndex: phase ? asInt(phase.currentStageIndex, 0) : 0,
                    maxPhase: facts.maxPhase,
                    finished: facts.finished,
                    battleClass: battleClassNow()
                },
                roomCounter: state.roomCounter,
                lastRoomKey: state.lastRoomKey,
                pending: state.pending,
                active: state.active,
                validBuffIds: validBuffIds(),
                foreignBuffIds: model ? foreignBuffIds(model) : []
            };
        }

        function decide(model, eventName) {
            state.calls += 1;
            var request = buildRequest(model, eventName);
            var target = bridge();
            if (target && typeof target.TrapPolicy === "function") {
                try {
                    var raw = target.TrapPolicy(JSON.stringify(request));
                    if (raw) {
                        var parsed = JSON.parse(String(raw));
                        if (parsed && parsed.ok) {
                            return parsed;
                        }
                        if (parsed && parsed.errors && parsed.errors.length) {
                            state.lastError = String(parsed.errors[0]);
                        }
                    }
                } catch (error) {
                    recordError("traps.policy", error);
                }
            }

            return localPolicy(request);
        }

        function pushState(decision) {
            var payload = {
                roomCounter: asInt(decision.roomCounter, 0),
                lastRoomKey: String(decision.lastRoomKey || ""),
                consumed: decision.consumed || [],
                active: decision.active || []
            };

            var target = bridge();
            if (target && typeof target.TrapCommit === "function") {
                try {
                    if (target.TrapCommit(JSON.stringify(payload))) {
                        state.commitPending = false;
                        return;
                    }
                } catch (error) {
                    recordError("traps.commit", error);
                }
            }

            state.commitPending = true;
            state.lastCommitAt = Date.now();
            emitEvent(
                "TrapState",
                "trap state room=" + String(payload.roomCounter),
                "trap-state:" + String(payload.roomCounter) + ":" + String(payload.consumed.join(",")),
                payload);
        }

        function commitDecision(decision, applied) {
            if (!decision || !decision.ok) {
                return false;
            }

            var consumed = decision.consumed || [];
            for (var index = 0; index < consumed.length; index++) {
                var streamIndex = asInt(consumed[index], -1);
                if (streamIndex < 0) {
                    continue;
                }
                if (state.consumed[String(streamIndex)] !== true) {
                    state.consumed[String(streamIndex)] = true;
                    state.consumedCount += 1;
                }
            }

            if (state.consumedCount > MAX_CONSUMED) {
                state.consumed = {};
                state.consumedCount = 0;
            }

            var kept = [];
            for (var pendingIndex = 0; pendingIndex < state.pending.length; pendingIndex++) {
                var receipt = state.pending[pendingIndex];
                if (state.consumed[String(asInt(receipt.streamIndex, -1))] !== true) {
                    kept.push(receipt);
                }
            }
            state.pending = kept;
            state.active = cloneActive(decision.active || []);
            state.roomCounter = asInt(decision.roomCounter, 0);
            state.lastRoomKey = String(decision.lastRoomKey || "");

            var notices = decision.notices || [];
            for (var noticeIndex = 0; noticeIndex < notices.length; noticeIndex++) {
                var notice = notices[noticeIndex];
                if (notice.kind === "expired") {
                    state.expired += 1;
                } else if (applied && String(notice.tier || "") !== "" &&
                    String(decision.action || "").indexOf("extended") >= 0) {
                    state.extended += 1;
                } else if (applied) {
                    state.applied += 1;
                    if (String(notice.tier || "") === "burst") {
                        state.lastBurstCount = asInt(notice.count, 0);
                    }
                }
                state.notices.push(notice);
            }

            if (decision.errors && decision.errors.length > 0) {
                state.lastError = String(decision.errors[0]);
                state.skipped += decision.errors.length;
                for (var errorIndex = 0; errorIndex < decision.errors.length; errorIndex++) {
                    log("warn", decision.errors[errorIndex]);
                }
            }

            if (decision.action) {
                state.lastAction = decision.action;
            }

            pushState(decision);
            return true;
        }

        function flushNotices() {
            if (!state.notices.length) {
                return;
            }

            var notices = state.notices;
            state.notices = [];
            for (var index = 0; index < notices.length; index++) {
                var notice = notices[index];
                var expired = notice.kind === "expired";
                emitEvent(
                    "TrapApplied",
                    notice.message || ("Trap: " + String(notice.trap || "")),
                    "trap:" + String(notice.kind || "applied") + ":" +
                        String(asInt(notice.buffId, 0)) + ":" + String(state.roomCounter),
                    {
                        trap: notice.trap,
                        display: notice.display,
                        tier: notice.tier,
                        rooms: asInt(notice.rooms, 0),
                        count: asInt(notice.count, 1),
                        expired: expired,
                        message: notice.message
                    });
            }
        }

        // ------------------------------------------------------------ hooks

        function onRoomFinish(model) {
            if (!state.armed) {
                return;
            }

            var run = individualRun();
            if (!run) {
                return;
            }

            var decision = decide(model, "roomFinish");
            if (!decision || !decision.ok) {
                return;
            }

            var applied = applyDecisionToModel(model, decision);
            if (!applied && (decision.add || []).length > 0) {
                recordError("traps.roomFinish", "the model buff list could not be updated");
                return;
            }

            if (applied) {
                reconcileGameRemoved(model, decision);
            }

            commitDecision(decision, (decision.add || []).length > 0
                || String(decision.action || "").indexOf("extended") >= 0);
        }

        function onStageInit() {
            if (!state.armed) {
                return;
            }

            var run = individualRun();
            if (!run) {
                return;
            }

            var model = modelClass() && modelClass().Instance;
            var decision = decide(model, "stageInit");
            if (!decision || !decision.ok) {
                return;
            }

            if (model) {
                var applied = applyDecisionToModel(model, decision);
                if (applied) {
                    reconcileGameRemoved(model, decision);
                }
            }
            commitDecision(decision, false);
        }

        function onRunEnd(source) {
            if (!state.armed) {
                return;
            }

            var run = individualRun();
            if (run && run.__bbeeTrapRunEnded) {
                return;
            }
            if (run) {
                run.__bbeeTrapRunEnded = true;
            }

            var decision = decide(null, "runEnd");
            if (!decision || !decision.ok) {
                return;
            }

            commitDecision(decision, false);
            flushNotices();
            state.lastAction = "run end (" + String(source || "event") + ")";
            log("info", state.lastAction);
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
                recordError("traps.patches", error);
                return false;
            }
        }

        function installPatchesImpl() {
            var Model = modelClass();
            var proto = Model && Model.prototype;
            var BattleBreed = battleBreedClass();
            var B = breedRunClass();

            state.patches.updateBuffInfo = wrapMethod(
                proto,
                "UpdateBuffInfo",
                "__bbeeTrapsUpdateBuffInfo",
                function (original) {
                    return function () {
                        var result = original.apply(this, arguments);
                        try {
                            onRoomFinish(this);
                        } catch (error) {
                            recordError("traps.roomFinish", error);
                        }
                        return result;
                    };
                });

            state.patches.stageInit = wrapMethod(
                BattleBreed && BattleBreed.prototype,
                "breedStageInit",
                "__bbeeTrapsStageInit",
                function (original) {
                    return function () {
                        try {
                            onStageInit();
                        } catch (error) {
                            recordError("traps.stageInit", error);
                        }

                        var result = original.apply(this, arguments);

                        try {
                            flushNotices();
                        } catch (error) {
                            recordError("traps.notices", error);
                        }

                        // The native HUD list is rebuilt at stage init; refresh it
                        // after the native path so a still-active AP curse is not
                        // dropped from the visible list at a phase transition.
                        if (state.active.length > 0) {
                            refreshTrapHud();
                        }

                        return result;
                    };
                });

            state.patches.clear = wrapMethod(
                proto,
                "clear",
                "__bbeeTrapsClear",
                function (original) {
                    return function () {
                        var result = original.apply(this, arguments);
                        try {
                            onRunEnd("clear");
                        } catch (error) {
                            recordError("traps.runEnd", error);
                        }
                        return result;
                    };
                });

            state.patches.quit = wrapMethod(
                B,
                "Quit",
                "__bbeeTrapsQuit",
                function (original) {
                    return function () {
                        try {
                            return original.apply(this, arguments);
                        } finally {
                            try {
                                onRunEnd("quit");
                            } catch (error) {
                                recordError("traps.runEnd", error);
                            }
                        }
                    };
                });

            state.patched = state.patches.updateBuffInfo && state.patches.stageInit;
            return state.patched;
        }

        function patchesStillInstalled() {
            var Model = modelClass();
            var proto = Model && Model.prototype;
            var BattleBreed = battleBreedClass();
            var B = breedRunClass();

            return !!(proto
                && proto.UpdateBuffInfo
                && proto.UpdateBuffInfo.__bbeeTrapsUpdateBuffInfo
                && BattleBreed
                && BattleBreed.prototype
                && BattleBreed.prototype.breedStageInit
                && BattleBreed.prototype.breedStageInit.__bbeeTrapsStageInit);
        }

        function patchParts() {
            var parts = [];
            if (state.patches.updateBuffInfo)
                parts.push("updateBuffInfo");
            if (state.patches.stageInit)
                parts.push("stageInit");
            if (state.patches.clear)
                parts.push("clear");
            if (state.patches.quit)
                parts.push("quit");
            return parts.length > 0 ? parts.join(",") : "none";
        }

        // ------------------------------------------------------------ public API

        function applyArm(args) {
            state.armed = !!(args && args.enabled);
            var scope = args && args.scope ? String(args.scope) : "";
            var changedScope = scope !== state.scope;
            state.scope = scope;
            state.catalog = args && Array.isArray(args.catalog) ? args.catalog : [];

            var pending = args && Array.isArray(args.pending) ? args.pending : [];
            var active = args && Array.isArray(args.active) ? args.active : [];

            if (!state.armed || changedScope || !state.loaded) {
                state.consumed = {};
                state.consumedCount = 0;
                state.active = cloneActive(active);
                state.roomCounter = args ? asInt(args.roomCounter, 0) : 0;
                state.lastRoomKey = args ? String(args.lastRoomKey || "") : "";
                state.loaded = true;
            }

            var merged = [];
            for (var index = 0; index < pending.length; index++) {
                var receipt = pending[index];
                var streamIndex = asInt(receipt.streamIndex, -1);
                if (streamIndex < 0 || state.consumed[String(streamIndex)] === true) {
                    continue;
                }
                merged.push({
                    streamIndex: streamIndex,
                    trapId: String(receipt.trapId || ""),
                    tier: String(receipt.tier || "")
                });
            }
            state.pending = merged;

            var patched = installPatches();
            state.lastAction = state.armed
                ? "armed pending=" + String(state.pending.length) +
                  " active=" + String(state.active.length)
                : "disarmed";
            log("info", state.lastAction);

            return {
                ok: true,
                armed: state.armed,
                patched: patched,
                patchParts: patchParts(),
                pending: state.pending.length,
                active: state.active.length
            };
        }

        function snapshot() {
            if (state.armed && (!state.patched || !patchesStillInstalled())) {
                try {
                    installPatches();
                } catch (error) {
                    recordError("traps.install", error);
                }
            }

            // The C#-visible path commits immediately; this only keeps the 1 Hz poll
            // from leaving a stale local notice after an unavailable bridge.
            if (state.commitPending && Date.now() - state.lastCommitAt > 2500) {
                commitDecision({
                    ok: true,
                    event: "sync",
                    action: "",
                    roomCounter: state.roomCounter,
                    lastRoomKey: state.lastRoomKey,
                    active: state.active,
                    consumed: [],
                    removeBuffIds: [],
                    add: [],
                    notices: [],
                    errors: []
                }, false);
                state.commitPending = false;
            }

            validateCatalog();

            var model = modelClass() && modelClass().Instance;
            var modelBuffs = model ? modelBuffIds(model) : [];

            return {
                ok: true,
                version: state.version,
                armed: state.armed,
                patched: state.patched,
                patchParts: patchParts(),
                catalog: state.catalog.length,
                valid: state.valid,
                invalid: state.invalid,
                disabled: state.disabled,
                invalidIds: state.invalidIds.join(","),
                pending: state.pending.length,
                active: state.active.length,
                roomCounter: state.roomCounter,
                runPhase: state.runPhase,
                battleClass: state.battleClass,
                pendingBuffIds: state.pending.map(function (trap) {
                    return String(trap.streamIndex) + ":" + String(trap.tier);
                }).join(","),
                activeBuffIds: state.active.map(function (trap) {
                    return String(asInt(trap.buffId, 0)) + ":" + String(trap.tier);
                }).join(","),
                modelBuffIds: modelBuffs.map(function (buffId) {
                    return String(asInt(buffId, 0));
                }).join(","),
                applied: state.applied,
                extended: state.extended,
                expired: state.expired,
                lastBurstCount: state.lastBurstCount,
                gameRemoved: state.gameRemoved,
                skipped: state.skipped,
                commitPending: state.commitPending,
                errors: state.errors,
                lastError: state.lastError,
                lastAction: state.lastAction
            };
        }

        try {
            installPatches();
        } catch (error) {
            recordError("traps.install", error);
        }

        return {
            arm: applyArm,
            apply: applyArm,
            state: snapshot
        };
    });
})(globalThis.bbee && globalThis.bbee.ap);
