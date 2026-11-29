// @version 2
// bbee_potential.js — V1 potential-line gating for Breed offers (#76).
//
// The item ledger is the authority: the AP potential-line set (actorId -> orderId)
// is pushed by C# (`potential.arm`). This module filters the server-side offer
// sampler in the game:
//   * only rows whose line is unlocked may enter `ActorPotentialPool`;
//   * the order-99 damage filler is gated by the same predicate;
//   * cross-line `preLabels` are expanded transitively to prerequisite lines, and
//     non-potential labels are treated as satisfied;
//   * the filter is scoped to `ModelBreedDungeon` calls (Dead Cell / Explore / PvP
//     keep the vanilla pools);
//   * an empty unlocked set produces no offer and therefore no Skill room/device,
//     because the vanilla `CanPotentialRandom`/`refreshPotentialReward` fallback is
//     left in place.
// It exposes the last offer/line state for C# diagnostics. No save write is needed:
// the ledger is persistent AP state, the run's `potentialSelectList` history is not.

"use strict";

(function (ap) {
    if (!ap || typeof ap.register !== "function") {
        return;
    }

    if (typeof ap.getModule === "function" && ap.getModule("potential")) {
        return;
    }

    ap.register("potential", function (runtime) {
        var DAMAGE_ORDER = 99;

        var state = {
            version: "2",
            armed: false,
            patched: false,
            raw: {},
            effective: {},
            rawLines: 0,
            effectiveLines: 0,
            closureExtra: 0,
            closureDirty: true,
            breedDepth: 0,
            context: "",
            lastActor: 0,
            lastOffer: [],
            lastOrders: [],
            lastFiltered: 0,
            lastContext: "",
            damageId: 0,
            damageLeaked: false,
            damageBlocked: 0,
            offers: 0,
            emptyOffers: 0,
            generatorCalls: 0,
            breedCalls: 0,
            lastCallActor: 0,
            lastCallFiltered: false,
            errors: 0,
            lastError: "",
            lastAction: "",
            lastLogKey: "",
            lastLogAt: 0,
            patches: {
                generator: false,
                damage: false,
                breed: false
            }
        };

        var bridgeType = null;
        var bridgeFailedAt = 0;
        var lastPoolLogged = "";
        var confById = null;
        var confByIdSource = null;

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
            var text = "[Potential] " + String(message || "");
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

        function potentialUtils() {
            var module = unwrap(tryRequire("Server/Module/Potential"));
            return module && (module.PotentialUtils || module) || null;
        }

        function generatorType() {
            var utils = potentialUtils();
            return utils && utils.OrderPotentialRandomGenerator || null;
        }

        function xlsxUtils() {
            var module = unwrap(tryRequire("Server/Module/XlsxUtils"));
            return module && (module.XlsxUtils || module) || null;
        }

        function xlsx() {
            var module = tryRequire("Gen/Xlsx");
            if (!module) {
                return null;
            }
            // Gen/Xlsx exports the table namespace as `Xlsx`; the module root has
            // every table undefined (the #77 runtime finding).
            return module.Xlsx
                || (module.default && module.default.Xlsx)
                || module.default
                || null;
        }

        function potentialConf() {
            var X = xlsx();
            return X && X.BaseActorPotentialConf ? X.BaseActorPotentialConf : null;
        }

        // `BaseActorPotentialConf.Get(label)` logs a game error when the label is
        // not a potential id (the six combo/other preLabels). Build the lookup from
        // `All` once so the closure can probe labels without producing those errors.
        function potentialConfById() {
            var conf = potentialConf();
            if (!conf || !conf.All)
                return null;
            if (confById && confByIdSource === conf.All)
                return confById;

            var map = {};
            for (var index = 0; index < conf.All.length; index++) {
                var row = conf.All[index];
                if (row && asInt(row.id, 0) > 0)
                    map[String(row.id)] = row;
            }
            confById = map;
            confByIdSource = conf.All;
            return confById;
        }

        function breedDungeonType() {
            var module = tryRequire("Server/Model/BreedDungeon");
            if (!module) {
                return null;
            }
            return module.ModelBreedDungeon
                || (module.default && module.default.ModelBreedDungeon)
                || (typeof module.default === "function" ? module.default : null)
                || null;
        }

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

        // ------------------------------------------------------------ line set

        function actorKey(actorId) {
            return String(asInt(actorId, 0));
        }

        function isLineUnlocked(actorId, orderId) {
            var orders = state.effective[actorKey(actorId)];
            return !!orders && orders[String(asInt(orderId, 0))] === true;
        }

        function cloneRaw() {
            var copy = {};
            for (var actor in state.raw) {
                if (!Object.prototype.hasOwnProperty.call(state.raw, actor))
                    continue;
                copy[actor] = {};
                for (var order in state.raw[actor]) {
                    if (Object.prototype.hasOwnProperty.call(state.raw[actor], order))
                        copy[actor][order] = true;
                }
            }
            return copy;
        }

        function countLines(lines) {
            var count = 0;
            for (var actor in lines) {
                if (!Object.prototype.hasOwnProperty.call(lines, actor))
                    continue;
                for (var order in lines[actor]) {
                    if (Object.prototype.hasOwnProperty.call(lines[actor], order))
                        count += 1;
                }
            }
            return count;
        }

        // Expand the unlocked line set through the rows' cross-line `preLabels`.
        // The generator keeps the vanilla `preLabels` order inside a line; this only
        // makes sure a row whose prerequisite lives in another line is not dead.
        function recomputeClosure() {
            var X = xlsx();
            var XU = xlsxUtils();
            var confMap = potentialConfById();
            var confRows = X && X.BaseActorPotentialConf && X.BaseActorPotentialConf.All
                ? X.BaseActorPotentialConf.All.length
                : 0;
            var orderPoolReady = XU && XU.ActorPotentialOrderPool
                && (typeof XU.ActorPotentialOrderPool.size !== "number"
                    || XU.ActorPotentialOrderPool.size > 0);

            // `Gen/Xlsx` can be visible before `XlsxUtils.InitXlsxUtilsCache` has
            // built the order/pool maps (the #77 runtime finding). Keep the raw set
            // and retry from the 1 Hz snapshot instead of caching an empty closure.
            if (confRows === 0 || !confMap || !orderPoolReady) {
                state.effective = cloneRaw();
                state.effectiveLines = countLines(state.effective);
                state.closureExtra = 0;
                state.closureDirty = true;
                return false;
            }

            var effective = cloneRaw();
            var extra = 0;

            for (var actor in state.raw) {
                if (!Object.prototype.hasOwnProperty.call(state.raw, actor))
                    continue;

                var orderMap = XU.ActorPotentialOrderPool.get(asInt(actor, 0));
                if (!orderMap)
                    continue;

                var queue = [];
                for (var rawOrder in state.raw[actor]) {
                    if (Object.prototype.hasOwnProperty.call(state.raw[actor], rawOrder))
                        queue.push(asInt(rawOrder, 0));
                }

                var visited = {};
                while (queue.length > 0) {
                    var order = queue.shift();
                    if (visited[String(order)])
                        continue;
                    visited[String(order)] = true;

                    var rows = orderMap.get(order) || [];
                    for (var rowIndex = 0; rowIndex < rows.length; rowIndex++) {
                        var row = rows[rowIndex];
                        if (!row)
                            continue;

                        var conf = row;
                        var preLabels = conf.preLabels || [];
                        for (var labelIndex = 0; labelIndex < preLabels.length; labelIndex++) {
                            var pre = confMap[String(preLabels[labelIndex])];
                            if (!pre) {
                                // A handful of preLabels are combo/other labels, not
                                // potentials. They have no in-run source and are
                                // treated as satisfied (discovery 11 §3.3).
                                continue;
                            }

                            if (asInt(pre.actorId, 0) !== asInt(actor, 0)) {
                                // Another actor's potential cannot be owned in this
                                // run; treat it as satisfied instead of dead-locking.
                                continue;
                            }

                            var preOrders = pre.orderId || [];
                            for (var preIndex = 0; preIndex < preOrders.length; preIndex++) {
                                var preOrder = asInt(preOrders[preIndex], 0);
                                if (preOrder <= 0)
                                    continue;
                                if (!effective[actor][String(preOrder)]) {
                                    effective[actor][String(preOrder)] = true;
                                    extra += 1;
                                    queue.push(preOrder);
                                }
                            }
                        }
                    }
                }
            }

            state.effective = effective;
            state.effectiveLines = countLines(effective);
            state.closureExtra = extra;
            state.closureDirty = false;
            return true;
        }

        function ensureClosure() {
            if (state.closureDirty)
                recomputeClosure();
        }

        // ------------------------------------------------------------ pool filter

        function allowedPotentialIds(actorId) {
            var XU = xlsxUtils();
            var orderMap = XU && XU.ActorPotentialOrderPool
                ? XU.ActorPotentialOrderPool.get(actorId)
                : null;
            var orders = state.effective[actorKey(actorId)] || {};
            var allowed = {};

            if (!orderMap)
                return allowed;

            for (var order in orders) {
                if (!Object.prototype.hasOwnProperty.call(orders, order))
                    continue;
                var rows = orderMap.get(asInt(order, 0)) || [];
                for (var index = 0; index < rows.length; index++) {
                    if (rows[index] && asInt(rows[index].id, 0) > 0)
                        allowed[String(rows[index].id)] = true;
                }
            }
            return allowed;
        }

        // Keep the vanilla preLabels for prerequisites that can be owned in this run;
        // drop non-potential and cross-actor labels (they would block forever).
        function effectivePreLabels(actorId, mini) {
            var labels = mini && mini.preLabels ? mini.preLabels : [];
            if (!labels || labels.length === 0)
                return labels;

            var confMap = potentialConfById();
            if (!confMap)
                return labels;

            var kept = [];
            var changed = false;
            for (var index = 0; index < labels.length; index++) {
                var pre = confMap[String(labels[index])];
                if (!pre || asInt(pre.actorId, 0) !== asInt(actorId, 0)) {
                    changed = true;
                    continue;
                }

                var preOrders = pre.orderId || [];
                var unlocked = false;
                for (var orderIndex = 0; orderIndex < preOrders.length; orderIndex++) {
                    if (isLineUnlocked(actorId, preOrders[orderIndex])) {
                        unlocked = true;
                        break;
                    }
                }

                if (!unlocked) {
                    changed = true;
                    continue;
                }

                kept.push(labels[index]);
            }

            return changed ? kept : labels;
        }

        function cloneMini(mini, preLabels) {
            var XU = xlsxUtils();
            if (XU && typeof XU.MiniPotentialConf === "function") {
                return new XU.MiniPotentialConf({
                    id: mini.id,
                    label: mini.labels,
                    preLabels: preLabels
                });
            }

            var clone = Object.create(Object.getPrototypeOf(mini));
            clone.id = mini.id;
            clone.labels = mini.labels;
            clone.preLabels = preLabels;
            return clone;
        }

        function buildFilteredPool(actorId, pool) {
            var allowed = allowedPotentialIds(actorId);
            var filtered = [];

            for (var index = 0; index < pool.length; index++) {
                var mini = pool[index];
                if (!mini || !allowed[String(mini.id)])
                    continue;

                var preLabels = effectivePreLabels(actorId, mini);
                filtered.push(preLabels === mini.preLabels
                    ? mini
                    : cloneMini(mini, preLabels));
            }

            return filtered;
        }

        function isBreedContext() {
            if (state.breedDepth > 0)
                return true;

            // The Breed model can be loaded slightly after the first arm. A live
            // individual/co-op/team Breed run is still an unambiguous scope, while
            // Dead Cell/Explore/PvP expose their own run classes and stay vanilla.
            try {
                var gate = typeof runtime.gateSnapshot === "function"
                    ? runtime.gateSnapshot()
                    : null;
                return !!(gate && (gate.breedRun || gate.coopRun || gate.teamRun));
            } catch (error) {
                return false;
            }
        }

        function shouldFilter(actorId) {
            return state.armed && asInt(actorId, 0) > 0 && isBreedContext();
        }

        // ------------------------------------------------------------ diagnostics

        function orderIdsOf(potentialIds) {
            var confMap = potentialConfById();
            var orders = [];
            if (!confMap)
                return orders;

            for (var index = 0; index < potentialIds.length; index++) {
                var row = confMap[String(potentialIds[index])];
                var rowOrders = row && row.orderId ? row.orderId : [];
                for (var orderIndex = 0; orderIndex < rowOrders.length; orderIndex++) {
                    var order = asInt(rowOrders[orderIndex], 0);
                    if (order > 0 && orders.indexOf(order) < 0)
                        orders.push(order);
                }
            }
            return orders;
        }

        function recordOffer(actorId, poolSize, filteredSize, result, context) {
            var ids = [];
            var offers = result || [];
            for (var index = 0; index < offers.length; index++) {
                if (offers[index] && asInt(offers[index].id, 0) > 0)
                    ids.push(asInt(offers[index].id, 0));
            }

            var XU = xlsxUtils();
            var damageId = XU && XU.ActorDamagePotential
                ? asInt(XU.ActorDamagePotential.get(actorId), 0)
                : 0;
            var leaked = damageId > 0
                && ids.indexOf(damageId) >= 0
                && !isLineUnlocked(actorId, DAMAGE_ORDER);

            state.lastActor = actorId;
            state.lastOffer = ids;
            state.lastOrders = orderIdsOf(ids);
            state.lastFiltered = poolSize - filteredSize;
            state.lastContext = context || "";
            state.damageId = damageId;
            state.damageLeaked = leaked;
            state.offers += 1;
            if (ids.length === 0)
                state.emptyOffers += 1;

            state.lastAction = "offer actor=" + actorId
                + " offers=" + ids.length
                + " filtered=" + state.lastFiltered
                + (leaked ? " damage-leak" : "");

            if (leaked) {
                log("warn", "damage potential leaked despite the gate: actor=" + actorId
                    + " damage=" + damageId);
            }

            var key = actorId + "|" + ids.join(",") + "|" + filteredSize + "|" + leaked;
            var now = Date.now();
            if (key !== state.lastLogKey || now - state.lastLogAt >= 5000) {
                state.lastLogKey = key;
                state.lastLogAt = now;
                log("info", "offer actor=" + actorId
                    + " context=" + (state.lastContext || "direct")
                    + " pool=" + poolSize + "->" + filteredSize
                    + " offers=[" + ids.join(",") + "]"
                    + " orders=[" + state.lastOrders.join(",") + "]"
                    + " damage=" + damageId
                    + " leaked=" + leaked);
            }

            var poolKey = poolSize + "|" + filteredSize;
            if (poolKey !== lastPoolLogged) {
                lastPoolLogged = poolKey;
                log("info", "pool actor=" + actorId
                    + " raw=" + poolSize + " filtered=" + filteredSize
                    + " lines=effective:" + state.effectiveLines
                    + " closureExtra=" + state.closureExtra);
            }
        }

        // ------------------------------------------------------------ patches

        function wrapBreedMethod(proto, name, label) {
            if (!proto || typeof proto[name] !== "function"
                || proto[name].__bbeePotentialScope) {
                return !!(proto && proto[name] && proto[name].__bbeePotentialScope);
            }

            var original = proto[name];
            var wrapped = function () {
                var previous = state.context;
                state.context = label;
                state.breedCalls += 1;
                state.breedDepth += 1;
                try {
                    return original.apply(this, arguments);
                } finally {
                    state.breedDepth -= 1;
                    state.context = previous;
                }
            };
            wrapped.__bbeePotentialScope = true;
            proto[name] = wrapped;
            return true;
        }

        function installPatches() {
            try {
                return installPatchesImpl();
            } catch (error) {
                state.patched = false;
                recordError("potential.patches", error);
                return false;
            }
        }

        function installPatchesImpl() {
            var type = generatorType();
            if (type && type.prototype
                && typeof type.prototype.RandomAllOrderPotential === "function"
                && !type.prototype.RandomAllOrderPotential.__bbeePotentialWrapper) {
                var originalRandom = type.prototype.RandomAllOrderPotential;
                var random = function (count, preferred, excluded) {
                    var actorId = asInt(this._actorId, 0);
                    var filter = shouldFilter(actorId);
                    state.generatorCalls += 1;
                    state.lastCallActor = actorId;
                    state.lastCallFiltered = filter;
                    if (!filter) {
                        return originalRandom.apply(this, arguments);
                    }

                    var XU = xlsxUtils();
                    var pool = XU && XU.ActorPotentialPool
                        ? XU.ActorPotentialPool.get(actorId)
                        : null;
                    if (!pool) {
                        return originalRandom.apply(this, arguments);
                    }

                    ensureClosure();
                    var filtered = buildFilteredPool(actorId, pool);
                    XU.ActorPotentialPool.set(actorId, filtered);

                    var result;
                    try {
                        result = originalRandom.apply(this, arguments);
                    } finally {
                        // Always restore the vanilla pool, even if the sampler throws.
                        XU.ActorPotentialPool.set(actorId, pool);
                    }

                    recordOffer(actorId, pool.length, filtered.length, result, state.context);
                    return result;
                };
                random.__bbeePotentialWrapper = true;
                type.prototype.RandomAllOrderPotential = random;
            }
            state.patches.generator = !!(type && type.prototype
                && type.prototype.RandomAllOrderPotential
                && type.prototype.RandomAllOrderPotential.__bbeePotentialWrapper);

            if (type && type.prototype
                && typeof type.prototype.fillDamagePotential === "function"
                && !type.prototype.fillDamagePotential.__bbeePotentialWrapper) {
                var originalDamage = type.prototype.fillDamagePotential;
                var damage = function (result, count) {
                    var actorId = asInt(this._actorId, 0);
                    if (!shouldFilter(actorId)) {
                        return originalDamage.apply(this, arguments);
                    }

                    var XU = xlsxUtils();
                    var damageId = XU && XU.ActorDamagePotential
                        ? asInt(XU.ActorDamagePotential.get(actorId), 0)
                        : 0;
                    if (damageId > 0 && !isLineUnlocked(actorId, DAMAGE_ORDER)) {
                        // The order-99 row is not in the V1 line item set. The vanilla
                        // filler would otherwise leak whenever fewer than `count`
                        // normal rows are available (discovery 11 §4.1).
                        state.damageBlocked += 1;
                        return;
                    }

                    return originalDamage.apply(this, arguments);
                };
                damage.__bbeePotentialWrapper = true;
                type.prototype.fillDamagePotential = damage;
            }
            state.patches.damage = !!(type && type.prototype
                && type.prototype.fillDamagePotential
                && type.prototype.fillDamagePotential.__bbeePotentialWrapper);

            var Breed = breedDungeonType();
            var canRandom = wrapBreedMethod(Breed && Breed.prototype,
                "CanPotentialRandom", "canRandom");
            var refresh = wrapBreedMethod(Breed && Breed.prototype,
                "refreshPotentialReward", "refresh");
            state.patches.breed = !!(canRandom && refresh);

            state.patched = state.patches.generator
                && state.patches.damage
                && state.patches.breed;
            return state.patched;
        }

        function patchesStillInstalled() {
            var type = generatorType();
            var Breed = breedDungeonType();
            return !!(type && type.prototype
                && type.prototype.RandomAllOrderPotential
                && type.prototype.RandomAllOrderPotential.__bbeePotentialWrapper
                && type.prototype.fillDamagePotential
                && type.prototype.fillDamagePotential.__bbeePotentialWrapper
                && Breed && Breed.prototype
                && Breed.prototype.CanPotentialRandom
                && Breed.prototype.CanPotentialRandom.__bbeePotentialScope
                && Breed.prototype.refreshPotentialReward
                && Breed.prototype.refreshPotentialReward.__bbeePotentialScope);
        }

        function patchParts() {
            var parts = [];
            if (state.patches.generator)
                parts.push("generator");
            if (state.patches.damage)
                parts.push("damage");
            if (state.patches.breed)
                parts.push("breed");
            return parts.length > 0 ? parts.join(",") : "none";
        }

        // ------------------------------------------------------------ save history

        // The save keeps only an "ever obtained" history:
        //   dungeonInfo.record.potentialSelectList[actorId].list
        // The list holds BaseActorPotentialConf row ids, and one row covers one or more
        // order ids (row.orderId is an array). AP item identity is (actorId, orderId), so
        // this read expands each stored row through the table and returns order ids.
        // It is never used as ownership (discovery 23 §10); #131 only flags a history
        // line the slot never received.
        function potentialHistory() {
            var confMap = potentialConfById();
            if (!confMap || Object.keys(confMap).length === 0) {
                return {
                    ok: false,
                    reason: "the potential table is not loaded yet"
                };
            }

            var list = null;
            var source = "none";

            try {
                var player = playerInstance();
                var info = player && player.dungeonInfo;
                var records = info && info.record ? info.record.potentialSelectList : null;
                if (records && typeof records === "object") {
                    list = records;
                    source = "player";
                }
            } catch (error) {
                recordError("potential.history.player", error);
            }

            if (!list) {
                try {
                    var D = db();
                    var node = D && D.Player && D.Player.BreedDungeon;
                    var value = node && node.Value;
                    var record = value && value.record;
                    var records = record ? record.potentialSelectList : null;
                    if (records && typeof records === "object") {
                        list = records;
                        source = "db";
                    }
                } catch (error) {
                    recordError("potential.history.db", error);
                }
            }

            if (!list) {
                return {
                    ok: false,
                    reason: "the save potential history is not visible yet"
                };
            }

            var actors = [];
            for (var key in list) {
                if (!Object.prototype.hasOwnProperty.call(list, key))
                    continue;

                var actorId = asInt(key, 0);
                if (actorId <= 0)
                    continue;

                var entry = list[key];
                var ids = entry && Array.isArray(entry.list) ? entry.list : [];
                var orders = [];
                for (var index = 0; index < ids.length; index++) {
                    var row = confMap[String(asInt(ids[index], 0))];
                    var rowOrders = row && row.orderId ? row.orderId : [];
                    for (var orderIndex = 0; orderIndex < rowOrders.length; orderIndex++) {
                        var order = asInt(rowOrders[orderIndex], 0);
                        if (order > 0 && orders.indexOf(order) < 0)
                            orders.push(order);
                    }
                }

                if (orders.length > 0)
                    actors.push({ actorId: actorId, orders: orders });
            }

            actors.sort(function (left, right) {
                return left.actorId - right.actorId;
            });

            state.lastAction = "history actors=" + actors.length + " source=" + source;
            return {
                ok: true,
                version: state.version,
                source: source,
                actors: actors,
                errors: state.errors,
                lastError: state.lastError
            };
        }

        // ------------------------------------------------------------ public API

        function applyLines(args) {
            state.armed = !!(args && args.enabled);
            state.raw = {};
            state.rawLines = 0;

            var lines = args && Array.isArray(args.lines) ? args.lines : [];
            for (var index = 0; index < lines.length; index++) {
                var line = lines[index];
                var actorId = asInt(line && line.actorId, 0);
                var orderId = asInt(line && line.orderId, 0);
                if (actorId <= 0 || orderId <= 0)
                    continue;

                var actor = actorKey(actorId);
                if (!state.raw[actor])
                    state.raw[actor] = {};
                if (!state.raw[actor][String(orderId)]) {
                    state.raw[actor][String(orderId)] = true;
                    state.rawLines += 1;
                }
            }

            state.closureDirty = true;
            ensureClosure();
            var patched = installPatches();
            state.lastAction = state.armed
                ? "armed raw=" + state.rawLines + " effective=" + state.effectiveLines
                : "disarmed";

            return {
                ok: true,
                armed: state.armed,
                patched: patched,
                patchParts: patchParts(),
                rawLines: state.rawLines,
                effectiveLines: state.effectiveLines,
                closureExtra: state.closureExtra
            };
        }

        function tableCounts() {
            var X = xlsx();
            var XU = xlsxUtils();
            var confRows = X && X.BaseActorPotentialConf && X.BaseActorPotentialConf.All
                ? X.BaseActorPotentialConf.All.length
                : 0;
            var orderRows = 0;
            var poolRows = 0;

            if (XU && XU.ActorPotentialOrderPool) {
                XU.ActorPotentialOrderPool.forEach(function (map) {
                    if (!map || typeof map.forEach !== "function")
                        return;
                    map.forEach(function (rows) {
                        orderRows += rows ? rows.length : 0;
                    });
                });
            }

            if (XU && XU.ActorPotentialPool) {
                XU.ActorPotentialPool.forEach(function (rows) {
                    poolRows += rows ? rows.length : 0;
                });
            }

            return {
                confRows: confRows,
                orderRows: orderRows,
                poolRows: poolRows
            };
        }

        function snapshot() {
            // The Breed model or the Potential module can load after the first arm.
            // Re-run the idempotent installer so the scope/filter is present.
            if (state.armed && (!state.patched || !patchesStillInstalled())) {
                try {
                    installPatches();
                } catch (error) {
                    recordError("potential.install", error);
                }
            }

            if (state.closureDirty) {
                try {
                    recomputeClosure();
                } catch (error) {
                    recordError("potential.closure", error);
                }
            }

            var counts = tableCounts();
            return {
                ok: true,
                version: state.version,
                armed: state.armed,
                patched: state.patched,
                patchParts: patchParts(),
                rawLines: state.rawLines,
                effectiveLines: state.effectiveLines,
                closureExtra: state.closureExtra,
                confRows: counts.confRows,
                orderRows: counts.orderRows,
                poolRows: counts.poolRows,
                lastActor: state.lastActor,
                lastOffer: state.lastOffer.slice(0),
                lastOrders: state.lastOrders.slice(0),
                lastFiltered: state.lastFiltered,
                damageId: state.damageId,
                damageLeaked: state.damageLeaked,
                damageBlocked: state.damageBlocked,
                offers: state.offers,
                emptyOffers: state.emptyOffers,
                generatorCalls: state.generatorCalls,
                breedCalls: state.breedCalls,
                lastCallActor: state.lastCallActor,
                lastCallFiltered: state.lastCallFiltered,
                errors: state.errors,
                lastError: state.lastError,
                lastAction: state.lastAction
            };
        }

        try {
            installPatches();
        } catch (error) {
            recordError("potential.install", error);
        }

        return {
            arm: applyLines,
            apply: applyLines,
            history: potentialHistory,
            state: snapshot
        };
    });
})(globalThis.bbee && globalThis.bbee.ap);
