// @version 4
// bbee_filler.js — V1 buffered filler application (#80).
//
// The AP world sends four one-shot filler kinds. C# queues every receipt in the save
// ledger and pushes the queue here; this module applies them only at safe boundaries:
//
//   * ep    -> +200 Exchange Points at a Breed room start (all pending receipts summed);
//   * heal  -> +1 usable Repair Kit (a run healing-flask charge) while the room player is
//              created, only while the flask count is below its maximum;
//   * ap    -> +10000 Ability Points (the Mind Upgrade currency) on a safe lobby tick;
//   * frag  -> +2 Fragmented Mind (the Mind Crystal upgrade currency) on a lobby tick.
//
// EP/Repair are run-scoped and stay queued outside a Breed run. AP/Frag are save-level
// meta currencies: a run end never clears them, and they are applied at the first lobby
// tick after the run. Nothing is applied from the socket callback, the preparation room,
// the results screen or after `dungeon.finished`.
//
// The Repair Kit increments the run fesActor `EAttrType.HealthFlaskCount` in the
// `breedSelfPlayerLoad` prefix, so the room player is created with the extra flask and
// the room-finish active-info keeps it. It never calls `Attr.SetHP`.
//
// The decision table is evaluated by C# (`FillerPolicy`) when the injected bridge is
// visible; a local mirror keeps the feature working when it is not (the same #75/#79
// environment limitation). The C# ledger only removes the stream indexes reported by
// this module, so a duplicate report is a no-op and never re-applies a charge.

"use strict";

(function (ap) {
    if (!ap || typeof ap.register !== "function") {
        return;
    }

    if (typeof ap.getModule === "function" && ap.getModule("filler")) {
        return;
    }

    ap.register("filler", function (runtime) {
        var MAX_CONSUMED = 4096;
        var RETRY_COMMIT_MS = 2500;

        var state = {
            version: "4",
            armed: false,
            scope: "",
            loaded: false,
            patched: false,
            patches: {
                playerLoad: false,
                stageInit: false
            },
            pending: [],
            consumed: {},
            consumedCount: 0,
            epAmount: 200,
            apAmount: 10000,
            fragAmount: 2,
            applied: { ep: 0, heal: 0, ap: 0, frag: 0 },
            pendingCommit: null,
            commitAt: 0,
            calls: 0,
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

        function asNumber(value, fallback) {
            if (typeof value === "number" && isFinite(value))
                return value;
            if (typeof value === "string") {
                var parsed = parseFloat(value);
                return isFinite(parsed) ? parsed : fallback;
            }
            return fallback;
        }

        function clampAmount(value) {
            var number = asInt(value, 0);
            if (number < 0)
                return 0;
            return Math.min(number, 1000000000);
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
                // The injected type may not be visible; the local mirror is used.
            }

            bridgeFailedAt = now;
            return null;
        }

        function log(level, message) {
            var text = "[Fillers] " + String(message || "");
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
                recordError("filler.push", error);
                return false;
            }
        }

        // ------------------------------------------------------------ game modules

        function pbdef() {
            return unwrap(tryRequire("Gen/pbdef"));
        }

        function db() {
            var binding = tryRequire("DataBinding");
            return binding && (binding.DB || (binding.default && binding.default.DB)) || null;
        }

        function resourceChange() {
            var module = tryRequire("Core/ResourceChange");
            return module && (module.RC || (module.default && module.default.RC)) || null;
        }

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

        function modelClass() {
            var module = tryRequire("Server/Model/BreedDungeon");
            return module && (module.ModelBreedDungeon || (module.default && module.default.ModelBreedDungeon));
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

        function fesActorUtils() {
            var module = tryRequire("Server/Module/Actor");
            if (!module) {
                return null;
            }

            return module.FesActorUtils
                || (module.default && module.default.FesActorUtils)
                || null;
        }

        function runBaseClass() {
            return unwrap(tryRequire("GamePlay/BattleBreedRun/BattleBreedRunBase"));
        }

        function breedRunClass() {
            return unwrap(tryRequire("GamePlay/BattleBreedRun/BattleBreedRun"));
        }

        function battleJsClass() {
            return unwrap(tryRequire("GamePlay/Battle/BattleJs"));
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

        function prepareRunActive() {
            var module = unwrap(tryRequire("GamePlay/BattleBreedPrepare/BattlePrepareRun"));
            if (module && module.SilentInstance) {
                return true;
            }

            try {
                var BattleJs = battleJsClass();
                var battle = BattleJs && BattleJs.Instance && BattleJs.Instance.Battle;
                var context = battle && battle.BattleContextBase;
                return !!context
                    && String(context.BattleJsClass || "") === "GamePlay/Battle/BattlePrepare";
            } catch (error) {
                return false;
            }
        }

        function battleClassNameNow() {
            try {
                var BattleJs = battleJsClass();
                return BattleJs && BattleJs.Instance
                    ? String(BattleJs.Instance.BattleClassName || "")
                    : "";
            } catch (error) {
                return "";
            }
        }

        function battleNow() {
            try {
                var BattleJs = battleJsClass();
                return BattleJs && BattleJs.Instance ? BattleJs.Instance.Battle : null;
            } catch (error) {
                return null;
            }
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

            var className = battleClassNameNow();
            if (className && className !== "BattleBreed") {
                return null;
            }

            return run;
        }

        function runFinished(run) {
            if (!run) {
                return false;
            }

            // The client `enterData.dungeon` copy never gets `finished` in this build; it
            // only carries the loaded dungeon after a restore. Read the server model that
            // the run lifecycle marks finished, then fall back to the final phase signal.
            // Discovery 42.
            try {
                if (run.dungeon && run.dungeon.finished === true) {
                    return true;
                }
            } catch (error) {
            }

            try {
                var Model = modelClass();
                var model = Model && Model.Instance;
                if (model && model.initialized === true
                    && asInt(model.baseInfo && model.baseInfo.id, 0) === asInt(run.dungeonId, 0)
                    && model.finished === true) {
                    return true;
                }
            } catch (error) {
            }

            try {
                var phase = run.curPhaseInfo;
                var current = asInt(run.currentPhase, 0);
                var max = maxPhaseOf(asInt(run.dungeonId, 0));
                return !!(phase && phase.finished) && max > 0 && current >= max;
            } catch (error) {
                return false;
            }
        }

        // A safe meta boundary is the lobby itself: the lobby battle is live, neither the
        // preparation room nor a Breed run is active, and no result/cutscene is between.
        function inLobby() {
            if (individualRun() || prepareRunActive()) {
                return false;
            }

            return battleClassNameNow() === "BattleLobby";
        }

        function currentFesActor() {
            var run = individualRun();
            var fes = run && run.dungeon && run.dungeon.actorInfo
                ? run.dungeon.actorInfo.fesActor
                : null;
            if (fes) {
                return fes;
            }

            var Model = modelClass();
            var model = Model && Model.Instance;
            return model && model.actorInfo ? model.actorInfo.fesActor : null;
        }

        function liveFlaskFacts() {
            var battle = battleNow();
            var attr = battle && battle.PlayerSelf && battle.PlayerSelf.Attr;
            if (!attr) {
                return flaskFacts(currentFesActor());
            }

            var use = asInt(attr.HealthFlaskUseCount, 0);
            var extra = asInt(attr.ExtraHealthFlask, 0);
            var max = asInt(attr.MaxHealthFlask, 0);
            var remain = asInt(attr.HealthFlaskRemainCount, -1);
            if (remain < 0) {
                remain = Math.max(0, max - use + extra);
            }

            return {
                remain: Math.max(0, remain),
                max: max,
                count: max,
                use: use,
                extra: extra
            };
        }

        // The run's healing flasks when no battle player exists: the fesActor capacity
        // minus the used count plus contract extras. The HUD max is the capacity
        // (`MaxHealthFlask` / `HealthFlaskCount`); `HealthFlaskCountMax` is only the
        // absolute attr clamp and must not be used here.
        function flaskFacts(fes) {
            var Fes = fesActorUtils();
            var P = pbdef();
            if (!Fes || !P || !P.EAttrType || !fes
                || typeof Fes.GetFesActorAttrByType !== "function") {
                return { remain: -1, max: -1, count: -1, use: 0, extra: 0 };
            }

            try {
                var count = asInt(Fes.GetFesActorAttrByType(fes, P.EAttrType.HealthFlaskCount, false), 0);
                var use = asInt(Fes.GetFesActorAttrByType(fes, P.EAttrType.HealthFlaskUseCount, true), 0);
                var extra = asInt(Fes.GetFesActorAttrByType(fes, P.EAttrType.ExtraHealthFlaskCount, true), 0);
                return {
                    remain: Math.max(0, count - use + extra),
                    max: count,
                    count: count,
                    use: use,
                    extra: extra
                };
            } catch (error) {
                return { remain: -1, max: -1, count: -1, use: 0, extra: 0 };
            }
        }

        // One usable Repair Kit: refill a used flask. The caller already checked
        // remain < max, which in the game model means at least one flask was used.
        function grantRepairKitToFesActor(fes, Fes, P) {
            var count = asInt(Fes.GetFesActorAttrByType(fes, P.EAttrType.HealthFlaskCount, false), 0);
            var use = asInt(Fes.GetFesActorAttrByType(fes, P.EAttrType.HealthFlaskUseCount, true), 0);
            if (use > 0) {
                Fes.SetFesActorAttrByType(fes, P.EAttrType.HealthFlaskUseCount, use - 1, true);
            } else {
                Fes.SetFesActorAttrByType(fes, P.EAttrType.HealthFlaskCount, count + 1, false);
            }
            return true;
        }

        // ------------------------------------------------------------ effects

        function applyExchangePoints(amount) {
            var value = Math.max(0, asInt(amount, 0));
            if (value <= 0) {
                return false;
            }

            var P = pbdef();
            var Model = modelClass();
            var model = Model && Model.Instance;
            var run = individualRun();
            if (!P || !P.EBreedDungeonResType || !model || !model.initialized || !run) {
                return false;
            }

            if (typeof model.addResource !== "function") {
                return false;
            }

            model.addResource(P.EBreedDungeonResType.Coin, value);

            // The client run object holds a protobuf copy of the server resource map;
            // the vanilla debug frame copies it back the same way.
            try {
                var RunBase = runBaseClass();
                var clientRun = RunBase && RunBase.SilentInstance;
                var clientDungeon = clientRun && clientRun.dungeon;
                if (clientDungeon && clientDungeon.resourceInfo && model.resourceInfo) {
                    clientDungeon.resourceInfo.count = model.resourceInfo.count;
                }
            } catch (error) {
                recordError("filler.epSync", error);
            }

            try {
                var binding = db();
                if (binding && binding.Battle && binding.Battle.ResNumChange
                    && typeof binding.Battle.ResNumChange.Invoke === "function") {
                    binding.Battle.ResNumChange.Invoke();
                }
            } catch (error) {
                recordError("filler.epHud", error);
            }

            return true;
        }

        // Adds one usable Repair Kit (a run healing-flask charge). In a live room it
        // refills a used flask, or adds an extra usable flask when none was used; at the
        // room-load prefix it updates the fesActor so the player is created with it. It
        // never heals HP directly.
        function applyRepairKit() {
            var facts = liveFlaskFacts();
            if (facts.max <= 0 || facts.remain < 0 || facts.remain >= facts.max) {
                return false;
            }

            var battle = battleNow();
            var attr = battle && battle.PlayerSelf && battle.PlayerSelf.Attr;
            if (attr) {
                try {
                    if (facts.use > 0 && typeof attr.SetHealthFlaskUseCount === "function") {
                        attr.SetHealthFlaskUseCount(facts.use - 1);
                        return true;
                    }

                    if (typeof attr.SetExtraHealthFlaskCount === "function") {
                        attr.SetExtraHealthFlaskCount(facts.extra + 1);
                        return true;
                    }

                    return false;
                } catch (error) {
                    recordError("filler.repairKitLive", error);
                    return false;
                }
            }

            var Fes = fesActorUtils();
            var P = pbdef();
            var clientFes = currentFesActor();
            if (!Fes || !P || !P.EAttrType || !clientFes
                || typeof Fes.GetFesActorAttrByType !== "function"
                || typeof Fes.SetFesActorAttrByType !== "function") {
                return false;
            }

            var Model = modelClass();
            var model = Model && Model.Instance;
            var serverFes = model && model.actorInfo ? model.actorInfo.fesActor : null;

            try {
                grantRepairKitToFesActor(clientFes, Fes, P);
                if (serverFes && serverFes !== clientFes) {
                    grantRepairKitToFesActor(serverFes, Fes, P);
                }
            } catch (error) {
                recordError("filler.repairKit", error);
                return false;
            }

            return true;
        }

        function applyPlayerResource(type, amount) {
            var value = Math.max(0, asInt(amount, 0));
            if (value <= 0) {
                return false;
            }

            var P = pbdef();
            var player = playerInstance();
            if (!P || !player || typeof player.AddResource !== "function") {
                return false;
            }

            var resource;
            try {
                resource = new P.STResource({ type: type, id: 1, count: value });
            } catch (error) {
                recordError("filler.resource", error);
                return false;
            }

            try {
                player.AddResource(P.EResourceChangeReason.Gm, 0, resource);
            } catch (error) {
                recordError("filler.resource", error);
                return false;
            }

            try {
                var pack = typeof player.GetChangePack === "function" ? player.GetChangePack() : null;
                var rc = resourceChange();
                if (pack && pack.list && pack.list.length > 0 && rc
                    && typeof rc.UpdateChanges === "function") {
                    rc.UpdateChanges(pack.list);
                }
            } catch (error) {
                recordError("filler.resourceMirror", error);
            }

            return true;
        }

        function applyAbilityPoints(amount) {
            var P = pbdef();
            return !!P && !!P.EResourceType
                && applyPlayerResource(P.EResourceType.Currency, amount);
        }

        function applyFragments(amount) {
            var P = pbdef();
            return !!P && !!P.EResourceType
                && applyPlayerResource(P.EResourceType.ConsciousCrystalFrag, amount);
        }

        // ------------------------------------------------------------ decision table

        function cloneConsumed(consumed) {
            var result = [];
            for (var index = 0; index < consumed.length; index++) {
                result.push({
                    streamIndex: asInt(consumed[index].streamIndex, -1),
                    kind: String(consumed[index].kind || "")
                });
            }
            return result;
        }

        function addGroup(decision, pending, kind, perReceipt, label) {
            var receipts = [];
            for (var index = 0; index < pending.length; index++) {
                if (String(pending[index].kind) === kind) {
                    receipts.push(pending[index]);
                }
            }

            if (receipts.length === 0) {
                return;
            }

            for (var receiptIndex = 0; receiptIndex < receipts.length; receiptIndex++) {
                decision.consumed.push({
                    streamIndex: asInt(receipts[receiptIndex].streamIndex, -1),
                    kind: kind
                });
            }

            decision.effects.push({
                kind: kind,
                charges: receipts.length,
                amount: Math.min(receipts.length * Math.max(0, perReceipt), 1000000000)
            });

            decision.action = decision.action
                ? decision.action + "; " + label
                : label;
        }

        function localDecide(request) {
            var decision = {
                ok: true,
                boundary: String(request.boundary || ""),
                action: "",
                consumed: [],
                effects: [],
                errors: []
            };

            var pending = (request.pending || []).slice(0).sort(function (left, right) {
                return asInt(left.streamIndex, 0) - asInt(right.streamIndex, 0);
            });

            var known = { ep: true, heal: true, ap: true, frag: true };
            for (var index = 0; index < pending.length; index++) {
                var kind = String(pending[index].kind || "");
                if (known[kind] !== true) {
                    decision.consumed.push({
                        streamIndex: asInt(pending[index].streamIndex, -1),
                        kind: kind
                    });
                    decision.errors.push(
                        "buffered filler " + String(pending[index].streamIndex) +
                        " has an unknown kind '" + kind + "'; the receipt is dropped");
                }
            }

            var run = request.run || {};
            var inRun = !!run.inRun;
            var finished = !!run.finished;

            if (decision.boundary === "runLoad") {
                if (!inRun || String(run.battleClass || "") !== "BattleBreed") {
                    decision.action = "waiting for an individual Breed room load";
                    return decision;
                }

                if (finished) {
                    decision.action = "run finished: no filler applied";
                    return decision;
                }

                for (var healIndex = 0; healIndex < pending.length; healIndex++) {
                    if (String(pending[healIndex].kind) !== "heal") {
                        continue;
                    }

                    var remain = asInt(request.flaskRemain, -1);
                    var max = asInt(request.flaskMax, -1);
                    if (remain < 0 || max <= 0) {
                        decision.action = "flask count unavailable: Repair Kit stays queued";
                        return decision;
                    }

                    if (remain >= max) {
                        decision.action = "flasks are full: Repair Kit stays queued";
                        return decision;
                    }

                    decision.consumed.push({
                        streamIndex: asInt(pending[healIndex].streamIndex, -1),
                        kind: "heal"
                    });
                    decision.effects.push({ kind: "heal", charges: 1, amount: 1 });
                    decision.action = "repair kit at room load";
                    return decision;
                }

                decision.action = "no Repair Kit pending";
                return decision;
            }

            if (decision.boundary === "runTick") {
                if (!inRun || String(run.battleClass || "") !== "BattleBreed") {
                    decision.action = "waiting for an individual Breed run";
                    return decision;
                }

                if (finished) {
                    decision.action = "run finished: no filler applied";
                    return decision;
                }

                addGroup(decision, pending, "ep", state.epAmount, "ep at run tick");

                for (var tickHeal = 0; tickHeal < pending.length; tickHeal++) {
                    if (String(pending[tickHeal].kind) !== "heal") {
                        continue;
                    }

                    var tickRemain = asInt(request.flaskRemain, -1);
                    var tickMax = asInt(request.flaskMax, -1);
                    if (tickRemain < 0 || tickMax <= 0) {
                        decision.action = decision.action
                            ? decision.action + "; flask count unavailable: Repair Kit stays queued"
                            : "flask count unavailable: Repair Kit stays queued";
                        return decision;
                    }

                    if (tickRemain >= tickMax) {
                        decision.action = decision.action
                            ? decision.action + "; flasks are full: Repair Kit stays queued"
                            : "flasks are full: Repair Kit stays queued";
                        return decision;
                    }

                    decision.consumed.push({
                        streamIndex: asInt(pending[tickHeal].streamIndex, -1),
                        kind: "heal"
                    });
                    decision.effects.push({ kind: "heal", charges: 1, amount: 1 });
                    decision.action = decision.action
                        ? decision.action + "; repair kit at run tick"
                        : "repair kit at run tick";
                    return decision;
                }

                if (!decision.action) {
                    decision.action = "no run filler pending";
                }
                return decision;
            }

            if (decision.boundary === "stageInit") {
                if (!inRun || String(run.battleClass || "") !== "BattleBreed") {
                    decision.action = "waiting for an individual Breed room start";
                    return decision;
                }

                if (finished) {
                    decision.action = "run finished: no filler applied";
                    return decision;
                }

                addGroup(decision, pending, "ep", state.epAmount, "ep at room start");

                if (!decision.action) {
                    decision.action = "no Exchange Points pending";
                }
                return decision;
            }

            if (decision.boundary === "meta") {
                if (!request.lobby || inRun) {
                    decision.action = "waiting for a safe lobby tick";
                    return decision;
                }

                addGroup(decision, pending, "ap", state.apAmount, "ap at lobby");
                addGroup(decision, pending, "frag", state.fragAmount, "frag at lobby");

                if (!decision.action) {
                    decision.action = "no lobby meta filler pending";
                }
                return decision;
            }

            decision.ok = false;
            decision.action = "unknown boundary";
            decision.errors.push("unknown filler boundary '" + decision.boundary + "'");
            return decision;
        }

        function decide(request) {
            state.calls += 1;
            var target = bridge();
            if (target && typeof target.FillerPolicy === "function") {
                try {
                    var raw = target.FillerPolicy(JSON.stringify(request));
                    if (raw) {
                        var parsed = JSON.parse(String(raw));
                        if (parsed && parsed.ok) {
                            parsed.consumed = parsed.consumed || [];
                            parsed.effects = parsed.effects || [];
                            parsed.errors = parsed.errors || [];
                            return parsed;
                        }
                        if (parsed && parsed.errors && parsed.errors.length) {
                            state.lastError = String(parsed.errors[0]);
                        }
                    }
                } catch (error) {
                    recordError("filler.policy", error);
                }
            }

            return localDecide(request);
        }

        // ------------------------------------------------------------ boundaries

        function buildRequest(boundary) {
            var run = individualRun();
            var facts = boundary === "runLoad"
                ? flaskFacts(currentFesActor())
                : (boundary === "runTick" ? liveFlaskFacts() : null);
            return {
                boundary: boundary,
                lobby: boundary === "meta" ? inLobby() : false,
                flaskRemain: facts ? facts.remain : -1,
                flaskMax: facts ? facts.max : -1,
                run: {
                    inRun: !!run,
                    battleClass: battleClassNameNow(),
                    finished: runFinished(run)
                },
                pending: state.pending.map(function (receipt) {
                    return {
                        streamIndex: asInt(receipt.streamIndex, -1),
                        kind: String(receipt.kind || "")
                    };
                })
            };
        }

        function applyEffect(effect) {
            var kind = String(effect && effect.kind || "");
            var amount = asInt(effect && effect.amount, 0);
            if (kind === "ep") {
                return applyExchangePoints(amount);
            }
            if (kind === "heal") {
                return applyRepairKit();
            }
            if (kind === "ap") {
                return applyAbilityPoints(amount);
            }
            if (kind === "frag") {
                return applyFragments(amount);
            }
            return false;
        }

        function runBoundary(boundary) {
            if (!state.armed || state.pending.length === 0) {
                return [];
            }

            var request = buildRequest(boundary);
            var decision = decide(request);
            if (!decision || !decision.ok) {
                return [];
            }

            var applied = {};
            var failed = {};
            var effects = decision.effects || [];
            for (var index = 0; index < effects.length; index++) {
                var effect = effects[index];
                var kind = String(effect && effect.kind || "");
                if (!kind) {
                    continue;
                }

                if (applyEffect(effect)) {
                    applied[kind] = true;
                } else {
                    failed[kind] = true;
                    state.lastError = "the " + kind + " filler could not be applied at this boundary";
                }
            }

            var consumed = [];
            var consumedList = decision.consumed || [];
            for (var consumedIndex = 0; consumedIndex < consumedList.length; consumedIndex++) {
                var entry = consumedList[consumedIndex];
                var entryKind = String(entry && entry.kind || "");
                var streamIndex = asInt(entry && entry.streamIndex, -1);
                if (streamIndex < 0) {
                    continue;
                }

                // Unknown kinds have no effect and are always dropped; a known kind is
                // removed only when its game effect actually happened.
                if (entryKind === "" || failed[entryKind] === true) {
                    continue;
                }

                consumed.push(streamIndex);
                if (state.consumed[String(streamIndex)] !== true) {
                    state.consumed[String(streamIndex)] = true;
                    state.consumedCount += 1;
                }

                if (applied[entryKind] === true || entryKind === "heal") {
                    state.applied[entryKind] = (state.applied[entryKind] || 0) + 1;
                }
            }

            if (state.consumedCount > MAX_CONSUMED) {
                state.consumed = {};
                state.consumedCount = 0;
            }

            if (consumed.length > 0) {
                var kept = [];
                for (var pendingIndex = 0; pendingIndex < state.pending.length; pendingIndex++) {
                    var receipt = state.pending[pendingIndex];
                    if (state.consumed[String(asInt(receipt.streamIndex, -1))] !== true) {
                        kept.push(receipt);
                    }
                }
                state.pending = kept;

                var action = String(decision.action || "");
                state.lastAction = action;
                commitConsumed(consumed, action);
            }

            var errors = decision.errors || [];
            for (var errorIndex = 0; errorIndex < errors.length; errorIndex++) {
                log("warn", errors[errorIndex]);
            }

            return consumed;
        }

        function commitConsumed(consumed, action) {
            var payload = { consumed: consumed, action: action || "" };
            var key = "filler-state:" + consumed.join(",");

            if (!emitEvent(
                "FillerState",
                "filler state consumed=" + consumed.join(","),
                key,
                payload)) {
                state.pendingCommit = payload;
                state.commitAt = Date.now();
                return;
            }

            state.pendingCommit = payload;
            state.commitAt = Date.now();
            log("info", "applied filler consumed=" + consumed.join(",") +
                (action ? " (" + action + ")" : ""));
        }

        function retryCommit() {
            if (!state.pendingCommit || Date.now() - state.commitAt < RETRY_COMMIT_MS) {
                return;
            }

            var payload = state.pendingCommit;
            state.pendingCommit = null;
            emitEvent(
                "FillerState",
                "filler state retry consumed=" + payload.consumed.join(","),
                "filler-state-retry:" + payload.consumed.join(","),
                payload);
        }

        // ------------------------------------------------------------ hooks

        function onPlayerLoad() {
            if (!state.armed) {
                return;
            }

            if (!individualRun()) {
                return;
            }

            runBoundary("runLoad");
        }

        function onStageInit() {
            if (!state.armed) {
                return;
            }

            if (!individualRun()) {
                return;
            }

            runBoundary("stageInit");
        }

        // ------------------------------------------------------------ patches

        function installPatches() {
            try {
                var BattleBreed = battleBreedClass();
                var proto = BattleBreed && BattleBreed.prototype;
                if (!proto
                    || typeof proto.breedSelfPlayerLoad !== "function"
                    || typeof proto.breedStageInit !== "function") {
                    state.patched = false;
                    return false;
                }

                if (!proto.breedSelfPlayerLoad.__bbeeFillerPlayerLoad) {
                    var originalPlayerLoad = proto.breedSelfPlayerLoad;
                    proto.breedSelfPlayerLoad = function () {
                        try {
                            onPlayerLoad();
                        } catch (error) {
                            recordError("filler.playerLoad", error);
                        }
                        return originalPlayerLoad.apply(this, arguments);
                    };
                    proto.breedSelfPlayerLoad.__bbeeFillerPlayerLoad = true;
                }

                if (!proto.breedStageInit.__bbeeFillerStageInit) {
                    var original = proto.breedStageInit;
                    proto.breedStageInit = function () {
                        var result = original.apply(this, arguments);
                        try {
                            onStageInit();
                        } catch (error) {
                            recordError("filler.stageInit", error);
                        }
                        return result;
                    };
                    proto.breedStageInit.__bbeeFillerStageInit = true;
                }

                state.patches.playerLoad = true;
                state.patches.stageInit = true;
                state.patched = true;
                return true;
            } catch (error) {
                state.patched = false;
                recordError("filler.patches", error);
                return false;
            }
        }

        function patchesStillInstalled() {
            var BattleBreed = battleBreedClass();
            return !!(BattleBreed
                && BattleBreed.prototype
                && BattleBreed.prototype.breedSelfPlayerLoad
                && BattleBreed.prototype.breedSelfPlayerLoad.__bbeeFillerPlayerLoad
                && BattleBreed.prototype.breedStageInit
                && BattleBreed.prototype.breedStageInit.__bbeeFillerStageInit);
        }

        function patchParts() {
            var parts = [];
            if (state.patches.playerLoad)
                parts.push("playerLoad");
            if (state.patches.stageInit)
                parts.push("stageInit");
            return parts.length > 0 ? parts.join(",") : "none";
        }

        // ------------------------------------------------------------ public API

        function applyArm(args) {
            state.armed = !!(args && args.enabled);
            var scope = args && args.scope ? String(args.scope) : "";
            var changedScope = scope !== state.scope;
            state.scope = scope;

            var amounts = args && args.amounts ? args.amounts : {};
            state.epAmount = clampAmount(asNumber(amounts.ep, state.epAmount));
            state.apAmount = clampAmount(asNumber(amounts.ap, state.apAmount));
            state.fragAmount = clampAmount(asNumber(amounts.frag, state.fragAmount));

            var pending = args && Array.isArray(args.pending) ? args.pending : [];

            if (!state.armed || changedScope || !state.loaded) {
                state.consumed = {};
                state.consumedCount = 0;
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
                    kind: String(receipt.kind || "")
                });
            }
            state.pending = merged;

            var patched = installPatches();
            state.lastAction = state.armed
                ? "armed pending=" + String(state.pending.length)
                : "disarmed";

            return {
                ok: true,
                armed: state.armed,
                patched: patched,
                patchParts: patchParts(),
                pending: state.pending.length
            };
        }

        function applyTick() {
            var consumed = [];
            var run = individualRun();
            if (run && !runFinished(run) && !prepareRunActive()) {
                consumed = consumed.concat(runBoundary("runTick"));
            }

            if (inLobby()) {
                consumed = consumed.concat(runBoundary("meta"));
            }

            return {
                ok: true,
                armed: state.armed,
                lobby: inLobby(),
                inRun: !!run,
                finished: run ? runFinished(run) : false,
                consumed: consumed,
                action: state.lastAction
            };
        }

        function snapshot() {
            if (state.armed && (!state.patched || !patchesStillInstalled())) {
                try {
                    installPatches();
                } catch (error) {
                    recordError("filler.install", error);
                }
            }

            retryCommit();

            var pendingKinds = [];
            for (var index = 0; index < state.pending.length; index++) {
                pendingKinds.push(
                    String(state.pending[index].streamIndex) + ":" +
                    String(state.pending[index].kind));
            }

            var run = individualRun();
            var facts = liveFlaskFacts();
            return {
                ok: true,
                version: state.version,
                armed: state.armed,
                patched: state.patched,
                patchParts: patchParts(),
                pending: state.pending.length,
                pendingKinds: pendingKinds.join(","),
                lobby: inLobby(),
                inRun: !!run,
                battleClass: battleClassNameNow(),
                flaskRemain: facts.remain,
                flaskMax: facts.max,
                flaskCount: facts.count,
                flaskUse: facts.use,
                appliedEp: state.applied.ep || 0,
                appliedHeal: state.applied.heal || 0,
                appliedAp: state.applied.ap || 0,
                appliedFrag: state.applied.frag || 0,
                epAmount: state.epAmount,
                apAmount: state.apAmount,
                fragAmount: state.fragAmount,
                calls: state.calls,
                errors: state.errors,
                lastError: state.lastError,
                lastAction: state.lastAction
            };
        }

        try {
            installPatches();
        } catch (error) {
            recordError("filler.install", error);
        }

        return {
            arm: applyArm,
            apply: applyTick,
            state: snapshot
        };
    });
})(globalThis.bbee && globalThis.bbee.ap);
