// @version 4
// bbee_potential.js — Potential-line gating and auto-grant (#76, #138).
//
// The item ledger is the authority: the AP potential-line set (actorId -> orderId)
// is pushed by C# (`potential.arm`) together with the seed's `potential_handling`
// mode:
//   * add_to_pool (#76): only rows whose line is unlocked may enter
//     `ActorPotentialPool`; the cross-line `preLabels` closure is expanded;
//   * auto_grant (#138): every row of every received line for the active Breed
//     FesActor(s) is granted with `FesActorUtils.AddPotential` at session start, on a
//     restored run (1 Hz top-up) and as soon as a line arrives; the offer filter is
//     armed with an empty allow-list, so no Potential offer appears.
// The order-99 damage filler is gated by the same predicate in both modes. Co-op and
// online Team runs reconcile both FesActors (`ModelBreedDungeon` and
// `ModelSecondBreedDungeon`) independently, each against its own actorId's received
// lines. No save write is needed for ownership: the ledger is persistent AP state, the
// run's `potentialSelectList` history is not.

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
            version: "4",
            armed: false,
            patched: false,
            mode: "add_to_pool",
            offerClosed: false,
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
            grantRunUid: 0,
            grantRunActor: 0,
            grantUids: {},
            grantActors: [],
            grantedLines: [],
            grantedRows: 0,
            grantedSkipped: 0,
            completedCombos: [],
            lastGrant: "",
            recordCalls: 0,
            lastRecord: "",
            triggerRefreshes: 0,
            lastTrigger: "",
            triggerBuiltUid: 0,
            triggerBuiltUids: {},
            errors: 0,
            lastError: "",
            lastAction: "",
            lastLogKey: "",
            lastLogAt: 0,
            patches: {
                generator: false,
                damage: false,
                breed: false,
                ui: false,
                trigger: false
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

        function secondBreedType() {
            var module = tryRequire("Server/Model/SecondBreedDungeon");
            if (!module) {
                return null;
            }
            return module.ModelSecondBreedDungeon
                || (module.default && module.default.ModelSecondBreedDungeon)
                || null;
        }

        function isSecondModel(model) {
            if (!model)
                return false;
            try {
                var second = secondBreedType();
                if (second && typeof second === "function" && model instanceof second)
                    return true;
            } catch (ignored) {
            }
            try {
                return !!model.IsMulti;
            } catch (ignored) {
                return false;
            }
        }

        // The individual model is `ModelBreedDungeon.Instance`. Read the private
        // `_instance` instead of the getter so a reconcile in the lobby cannot
        // construct a blank model.
        function validModel(model) {
            if (!model)
                return null;
            try {
                if (!model.FesActor || !model.initialized)
                    return null;
            } catch (ignored) {
                return null;
            }
            return model;
        }

        function liveIndividualModel() {
            var Breed = breedDungeonType();
            var model = validModel(Breed && Breed._instance ? Breed._instance : null);
            if (!model || isSecondModel(model))
                return null;
            return model;
        }

        // Co-op/Team run a second player through `ModelSecondBreedDungeon` (a subclass
        // of `ModelBreedDungeon`). Its static `_instance` is separate, so both FesActors
        // can be reconciled in the same run. The live run gate keeps a stale model from
        // a previous co-op/team run out of an individual run.
        function liveSecondModel() {
            var gate = typeof runtime.gateSnapshot === "function"
                ? runtime.gateSnapshot()
                : null;
            if (!gate || (!gate.coopRun && !gate.teamRun))
                return null;

            var Second = secondBreedType();
            return validModel(Second && Second._instance ? Second._instance : null);
        }

        function liveModels() {
            var models = [];
            var first = liveIndividualModel();
            if (first)
                models.push(first);
            var second = liveSecondModel();
            if (second && second !== first)
                models.push(second);
            return models;
        }

        function reconcileAll(reason) {
            var models = liveModels();
            var changed = false;
            for (var index = 0; index < models.length; index++) {
                try {
                    if (reconcile(models[index], reason))
                        changed = true;
                } catch (error) {
                    recordError("potential.reconcile", error);
                }
            }
            return changed;
        }

        // Returns the live model whose FesActor is the given actor (the trigger builder
        // is called per actor in a Co-op/Team run).
        function liveModelFor(actor) {
            var models = liveModels();
            for (var index = 0; index < models.length; index++) {
                if (models[index].FesActor === actor)
                    return models[index];
            }
            return null;
        }

        function fesActorUtils() {
            var module = unwrap(tryRequire("Server/Module/Actor"));
            return module && (module.FesActorUtils || module) || null;
        }

        function stPotentialType() {
            var module = unwrap(tryRequire("Gen/pbdef"));
            return module && module.STPotential ? module.STPotential : null;
        }

        function battleJsType() {
            return unwrap(tryRequire("GamePlay/Battle/BattleJs"));
        }

        function potentialComboConf() {
            var X = xlsx();
            return X && X.PotentialComboConf && X.PotentialComboConf.All
                ? X.PotentialComboConf.All
                : null;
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
            // #138: an auto_grant run owns every received row, so the offer sampler
            // must see an empty allow-list. The same contract now applies to Co-op and
            // online Team runs: a line that was granted whole must not be offered.
            if (state.mode === "auto_grant")
                return [];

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
                    if (state.armed && state.mode === "auto_grant") {
                        try {
                            reconcile(this, label);
                        } catch (error) {
                            recordError("potential.reconcile", error);
                        }
                    }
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

            state.patches.ui = installUiComboPatch();
            state.patches.trigger = installBattleTriggerPatch();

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
            if (state.patches.ui)
                parts.push("ui");
            if (state.patches.trigger)
                parts.push("trigger");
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

        // ------------------------------------------------------------ auto-grant (#138)

        function addGrantedLine(actorId, orderId) {
            var key = String(actorId) + ":" + String(orderId);
            if (state.grantedLines.indexOf(key) < 0)
                state.grantedLines.push(key);
        }

        function resetGrantCounters() {
            state.grantedLines = [];
            state.grantedRows = 0;
            state.grantedSkipped = 0;
            state.completedCombos = [];
            state.lastGrant = "";
            state.triggerBuiltUid = 0;
            state.triggerBuiltUids = {};
        }

        // The grant counters are per run, not per actor. A Co-op/Team run reconciles two
        // FesActors in the same run, so a new actor must not wipe the other actor's
        // counters; only a familiar actor with a new FesActor uid starts a new run.
        function enterGrantScope(uid, actorId) {
            var key = String(actorId);
            var known = state.grantUids[key];
            var value = asInt(uid, 0);

            if (typeof known === "number" && known !== value) {
                state.grantUids = {};
                resetGrantCounters();
            }

            state.grantUids[key] = value;
            state.grantActors = Object.keys(state.grantUids)
                .map(function (actor) { return asInt(actor, 0); })
                .sort(function (left, right) { return left - right; });
            state.grantRunUid = value;
            state.grantRunActor = asInt(actorId, 0);
            return true;
        }

        function ownedPotentialIds(actor) {
            var owned = {};
            var list = actor && Array.isArray(actor.potentials) ? actor.potentials : [];
            for (var index = 0; index < list.length; index++) {
                var id = asInt(list[index] && list[index].id, 0);
                if (id > 0)
                    owned[String(id)] = true;
            }
            return owned;
        }

        function findActiveCombos(actorId, owned) {
            var conf = potentialComboConf();
            var combos = [];
            if (!conf)
                return combos;

            for (var index = 0; index < conf.length; index++) {
                var row = conf[index];
                if (!row || asInt(row.actorId, 0) !== asInt(actorId, 0))
                    continue;

                var potentials = row.potentials || [];
                if (potentials.length === 0)
                    continue;

                var complete = true;
                for (var entry = 0; entry < potentials.length; entry++) {
                    if (!owned[String(asInt(potentials[entry], 0))]) {
                        complete = false;
                        break;
                    }
                }

                if (complete) {
                    var comboId = asInt(row.id, 0);
                    if (comboId > 0)
                        combos.push(comboId);
                }
            }
            return combos;
        }

        function refreshPotentialHud(actor) {
            var actorId = asInt(actor && actor.id, 0);
            try {
                var player = playerInstance();
                if (player && typeof player.UpdatePotentialRecord === "function") {
                    var ids = [];
                    var list = actor && Array.isArray(actor.potentials) ? actor.potentials : [];
                    for (var index = 0; index < list.length; index++) {
                        var id = asInt(list[index] && list[index].id, 0);
                        if (id > 0)
                            ids.push(id);
                    }
                    player.UpdatePotentialRecord(ids, actorId);
                    state.recordCalls += 1;
                    state.lastRecord = "ok actor=" + actorId + " rows=" + ids.length;
                } else {
                    state.lastRecord = "player-missing actor=" + actorId;
                }
            } catch (error) {
                state.lastRecord = "error " + errorText(error);
                recordError("potential.record", error);
            }

            try {
                var Battle = battleJsType();
                var ui = Battle && Battle.Instance ? Battle.Instance.UIMain : null;
                if (ui && typeof ui.RefreshBlessStatusUI === "function")
                    ui.RefreshBlessStatusUI(true);
            } catch (error) {
                recordError("potential.refresh", error);
            }
        }

        // The actor-detail/Potential screen caches `DataActorActions.ObtainedActions`
        // when it is built. A grant can complete a combo after that cache exists, so
        // recompute the combo relationIds from the live `FesActor.potentials` before
        // the screen draws them (#138, hidden effects).
        // `BattleJs.AddPlayerTriggersFromFesActor` copies every potential trigger into
        // the player's TriggerMgr. On a restored run that build can happen before the
        // 1 Hz top-up, leaving hidden-effect triggers out of the fight. Reconcile the
        // same live actor before the original reads `FesActor.potentials` (#138).
        function installBattleTriggerPatch() {
            var Battle = battleJsType();
            if (!Battle || !Battle.prototype
                || typeof Battle.prototype.AddPlayerTriggersFromFesActor !== "function"
                || Battle.prototype.AddPlayerTriggersFromFesActor.__bbeePotentialTrigger) {
                return false;
            }

            var original = Battle.prototype.AddPlayerTriggersFromFesActor;
            var patched = function (target, actor) {
                if (state.armed && state.mode === "auto_grant") {
                    try {
                        var model = liveModelFor(actor);
                        if (model)
                            reconcile(model, "battle-trigger");
                    } catch (error) {
                        recordError("potential.triggers", error);
                    }
                }
                var result = original.apply(this, arguments);
                var uid = asInt(actor && actor.uid, 0);
                state.triggerBuiltUid = uid;
                if (uid > 0)
                    state.triggerBuiltUids[String(uid)] = true;
                return result;
            };
            patched.__bbeePotentialTrigger = true;
            Battle.prototype.AddPlayerTriggersFromFesActor = patched;
            return true;
        }

        // Mirrors `BattlePotentialTest.OnPotentialChanged`: remove the potential
        // trigger nodes and let the native builder re-add every owned row. This is
        // the supported way to apply a late grant to a live battle (#138).
        function refreshPotentialTriggers(model, reason) {
            var Battle = battleJsType();
            var instance = Battle && Battle.Instance ? Battle.Instance : null;
            var battle = instance ? instance.Battle : null;
            if (!battle || !model || !model.FesActor)
                return false;

            // The native builder has not run for this run yet; it will include the new
            // rows itself. Track per actor so a Co-op/Team second player is not skipped
            // because the other actor built last.
            var builtUid = asInt(model.FesActor.uid, 0);
            if (state.triggerBuiltUids[String(builtUid)] !== true)
                return false;

            var cs = tryRequire("csharp");
            var enumSource = cs && cs.GamePlay && cs.GamePlay.PlayerTriggerNodeSource;
            if (!enumSource || enumSource.Potential === undefined)
                return false;

            var actor = model.FesActor;
            var actorId = asInt(actor.id, 0);
            var players = [];
            var seen = {};

            function addPlayer(player) {
                if (!player || !player.TriggerMgr)
                    return;
                var key = String(player.BaseID || actorId);
                if (seen[key])
                    return;
                seen[key] = true;
                if (asInt(player.BaseID, 0) === 0 || asInt(player.BaseID, 0) === actorId)
                    players.push(player);
            }

            try {
                addPlayer(battle.PlayerSelf);
            } catch (error) {
                recordError("potential.triggers.self", error);
            }

            try {
                if (typeof battle.GetAllMainPlayersForDualMode === "function") {
                    var list = battle.GetAllMainPlayersForDualMode(true);
                    for (var index = 0; index < list.Count; index++)
                        addPlayer(list.get_Item(index));
                }
            } catch (error) {
                recordError("potential.triggers.players", error);
            }

            if (players.length === 0)
                return false;

            var refreshed = 0;
            for (var playerIndex = 0; playerIndex < players.length; playerIndex++) {
                var player = players[playerIndex];
                try {
                    var existing = player.TriggerMgr.FindTriggersBySource(enumSource.Potential);
                    for (var triggerIndex = 0; triggerIndex < existing.Count; triggerIndex++)
                        player.TriggerMgr.RemoveTriggerNodeByIdx(existing.get_Item(triggerIndex).Id);

                    instance.AddPlayerTriggersFromFesActor(player, actor);
                    if (player.SkillMgr && typeof player.SkillMgr.MarkSkillChainNeedRebuild === "function")
                        player.SkillMgr.MarkSkillChainNeedRebuild();
                    refreshed += 1;
                } catch (error) {
                    recordError("potential.triggers.refresh", error);
                }
            }

            if (refreshed > 0) {
                state.triggerRefreshes += refreshed;
                state.lastTrigger = "actor=" + actorId + " players=" + refreshed + " reason=" + String(reason || "");
                try {
                    var ui = instance.UIMain;
                    if (ui && typeof ui.RefreshBlessStatusUI === "function")
                        ui.RefreshBlessStatusUI(true);
                } catch (error) {
                    recordError("potential.triggers.ui", error);
                }
            }
            return refreshed > 0;
        }

        function installUiComboPatch() {
            var module = tryRequire("Window/Potential/DataActorAction");            var Type = module
                && (module.DataActorActions
                    || (module.default && module.default.DataActorActions));
            if (!Type || !Type.prototype
                || typeof Type.prototype.GetObtainedComboActions !== "function"
                || Type.prototype.GetObtainedComboActions.__bbeePotentialCombo) {
                return false;
            }

            var original = Type.prototype.GetObtainedComboActions;
            var patched = function () {
                var result = original.call(this);
                try {
                    var actor = this.FesActor;
                    var conf = potentialComboConf();
                    if (!actor || !Array.isArray(actor.potentials) || !conf)
                        return result;

                    var owned = {};
                    for (var index = 0; index < actor.potentials.length; index++) {
                        var id = asInt(actor.potentials[index] && actor.potentials[index].id, 0);
                        if (id > 0)
                            owned[String(id)] = true;
                    }

                    var obtained = this.ObtainedActions instanceof Set
                        ? this.ObtainedActions
                        : new Set(this.ObtainedActions || []);
                    var comboActions = result instanceof Set ? result : new Set(result || []);
                    var actorId = asInt(actor.id, 0);

                    for (var comboIndex = 0; comboIndex < conf.length; comboIndex++) {
                        var combo = conf[comboIndex];
                        if (!combo || asInt(combo.actorId, 0) !== actorId)
                            continue;

                        var potentials = combo.potentials || [];
                        if (potentials.length === 0)
                            continue;

                        var complete = true;
                        for (var entry = 0; entry < potentials.length; entry++) {
                            if (!owned[String(asInt(potentials[entry], 0))]) {
                                complete = false;
                                break;
                            }
                        }

                        if (!complete)
                            continue;

                        var relations = combo.relationId || [];
                        for (var relationIndex = 0; relationIndex < relations.length; relationIndex++) {
                            var relation = asInt(relations[relationIndex], 0);
                            if (relation <= 0)
                                continue;
                            obtained.add(relation);
                            comboActions.add(relation);
                        }
                    }

                    this.ObtainedActions = obtained;
                    this.ObtainedComboActions = comboActions;
                    return comboActions;
                } catch (error) {
                    recordError("potential.uicombo", error);
                    return result;
                }
            };
            patched.__bbeePotentialCombo = true;
            Type.prototype.GetObtainedComboActions = patched;
            return true;
        }

        // Reconcile the live individual run against the ledger-owned lines. It is
        // additive and idempotent: `AddPotential` dedupes by id, so reconnect, reload,
        // adoption, a restored half-run and duplicate receipts never grant twice.
        function reconcile(model, reason) {
            if (!state.armed || state.mode !== "auto_grant")
                return false;

            model = model || liveIndividualModel();
            if (!model)
                return false;

            var actor = model.FesActor;
            if (!actor)
                return false;

            var actorId = asInt(actor.id, 0);
            if (actorId <= 0)
                return false;

            var XU = xlsxUtils();
            var orderMap = XU && XU.ActorPotentialOrderPool
                ? XU.ActorPotentialOrderPool.get(actorId)
                : null;
            if (!orderMap)
                return false;

            var utils = fesActorUtils();
            var Potential = stPotentialType();
            if (!utils || typeof utils.AddPotential !== "function" || !Potential)
                return false;

            var uid = asInt(actor.uid, 0);
            enterGrantScope(uid, actorId);

            var lines = state.raw[actorKey(actorId)] || {};
            var orders = [];
            for (var order in lines) {
                if (!Object.prototype.hasOwnProperty.call(lines, order))
                    continue;
                var orderId = asInt(order, 0);
                if (orderId > 0)
                    orders.push(orderId);
            }
            orders.sort(function (left, right) {
                return left - right;
            });

            if (orders.length === 0)
                return false;

            var damageId = XU && XU.ActorDamagePotential
                ? asInt(XU.ActorDamagePotential.get(actorId), 0)
                : 0;
            var owned = ownedPotentialIds(actor);
            var generator = null;
            try {
                generator = model.potentialRandomGenerator;
            } catch (error) {
                recordError("potential.generator", error);
            }

            var added = 0;
            var skipped = 0;
            var linesTouched = 0;
            var beforeCombos = findActiveCombos(actorId, owned);

            for (var lineIndex = 0; lineIndex < orders.length; lineIndex++) {
                var line = orders[lineIndex];
                var rows = orderMap.get(line) || [];
                var addedForLine = 0;

                for (var rowIndex = 0; rowIndex < rows.length; rowIndex++) {
                    var row = rows[rowIndex];
                    var id = asInt(row && row.id, 0);
                    if (id <= 0 || id === damageId)
                        continue;
                    if (owned[String(id)]) {
                        skipped += 1;
                        continue;
                    }

                    utils.AddPotential(actor, new Potential({ id: id }));
                    owned[String(id)] = true;
                    added += 1;
                    addedForLine += 1;

                    if (generator && typeof generator.UpdatePotential === "function") {
                        try {
                            generator.UpdatePotential(new Potential({ id: id }));
                        } catch (error) {
                            recordError("potential.update", error);
                        }
                    }
                }

                if (addedForLine > 0) {
                    addGrantedLine(actorId, line);
                    linesTouched += 1;
                }
            }

            state.grantedRows += added;
            state.grantedSkipped = skipped;

            if (added > 0) {
                var active = findActiveCombos(actorId, owned);
                state.completedCombos = [];
                for (var comboIndex = 0; comboIndex < active.length; comboIndex++) {
                    if (beforeCombos.indexOf(active[comboIndex]) < 0)
                        state.completedCombos.push(active[comboIndex]);
                }
                refreshPotentialHud(actor);
                if (reason === "poll" || reason === "arm") {
                    try {
                        refreshPotentialTriggers(model, reason);
                    } catch (error) {
                        recordError("potential.triggers", error);
                    }
                }
                state.lastGrant = "actor=" + actorId
                    + " lines=" + linesTouched
                    + " rows=" + added
                    + " skipped=" + skipped
                    + " combos=" + state.completedCombos.length
                    + " reason=" + String(reason || "reconcile");
                state.lastAction = "grant " + state.lastGrant;
                log("info", "grant " + state.lastGrant);
            }

            return added > 0;
        }

        // ------------------------------------------------------------ public API

        function applyLines(args) {
            state.armed = !!(args && args.enabled);
            state.mode = args && args.mode === "auto_grant" ? "auto_grant" : "add_to_pool";
            state.offerClosed = state.armed && state.mode === "auto_grant";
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

            if (state.armed && state.mode === "auto_grant") {
                try {
                    reconcileAll("arm");
                } catch (error) {
                    recordError("potential.reconcile", error);
                }
            }

            state.lastAction = state.armed
                ? "armed mode=" + state.mode + " raw=" + state.rawLines
                    + " effective=" + state.effectiveLines
                : "disarmed";

            return {
                ok: true,
                armed: state.armed,
                mode: state.mode,
                offerClosed: state.offerClosed,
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

            // Restored runs never re-enter BreedDungeonEnter, so the 1 Hz snapshot is
            // the top-up path for a line received before the run was restored (#138).
            if (state.armed && state.mode === "auto_grant") {
                try {
                    reconcileAll("poll");
                } catch (error) {
                    recordError("potential.reconcile", error);
                }
            }

            if (state.armed && !state.patches.ui) {
                try {
                    state.patches.ui = installUiComboPatch();
                } catch (error) {
                    recordError("potential.uipatch", error);
                }
            }

            if (state.armed && !state.patches.trigger) {
                try {
                    state.patches.trigger = installBattleTriggerPatch();
                } catch (error) {
                    recordError("potential.triggerpatch", error);
                }
            }

            var counts = tableCounts();
            return {
                ok: true,
                version: state.version,
                armed: state.armed,
                patched: state.patched,
                patchParts: patchParts(),
                mode: state.mode,
                offerClosed: state.offerClosed,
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
                grantRunUid: state.grantRunUid,
                grantRunActor: state.grantRunActor,
                grantActors: state.grantActors.slice(0),
                grantedLines: state.grantedLines.slice(0),
                grantedRows: state.grantedRows,
                grantedSkipped: state.grantedSkipped,
                completedCombos: state.completedCombos.slice(0),
                lastGrant: state.lastGrant,
                recordCalls: state.recordCalls,
                lastRecord: state.lastRecord,
                triggerRefreshes: state.triggerRefreshes,
                lastTrigger: state.lastTrigger,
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
