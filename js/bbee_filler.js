// @version 5
// bbee_filler.js — filler application (#80/#165).
//
// EP and Repair Kit are **permanent received counts**. The ledger counts every copy ever
// received for the save+slot and this module grants the whole amount again at the start
// of every individual Mind Training session:
//
//   * ep    -> epCount × 200 Exchange Points, once at the first room;
//   * heal  -> healCount Repair Kits, once at the first room, capped by the native flask
//              maximum (a kit is a usable healing-flask charge).
//
// Nothing is consumed. A receipt received during a session counts for the next session;
// a restored session is skipped because its persisted run state already contains the
// grant. AP and Fragmented Mind stay one-shot lobby currencies and are buffered until a
// safe lobby tick.
//
// The Repair Kit grant writes the run fesActor `EAttrType.ExtraHealthFlaskCount` before
// `breedSelfPlayerLoad` creates the player, so the room player is created with the extra
// flasks. A live retry (stage init / 1 Hz) updates the live player too, and the game's
// own room upload persists the active attr. It never calls `Attr.SetHP`.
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
            version: "5",
            armed: false,
            scope: "",
            loaded: false,
            patched: false,
            patches: {
                playerLoad: false,
                stageInit: false,
                runStart: false
            },
            pending: [],
            received: { ep: 0, heal: 0 },
            receivedLoaded: false,
            consumed: {},
            consumedCount: 0,
            epAmount: 200,
            apAmount: 10000,
            fragAmount: 2,
            applied: { ep: 0, heal: 0, ap: 0, frag: 0 },
            runToken: 0,
            session: null,
            lastGrant: "",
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
        // (`MaxHealthFlask` / `HealthFlaskCount`); `HealthFlaskCountMax` is the absolute
        // native clamp used as the per-session Repair Kit cap.
        function flaskFacts(fes) {
            var Fes = fesActorUtils();
            var P = pbdef();
            if (!Fes || !P || !P.EAttrType || !fes
                || typeof Fes.GetFesActorAttrByType !== "function") {
                return { remain: -1, max: -1, count: -1, use: 0, extra: 0, capacity: -1 };
            }

            try {
                var count = asInt(Fes.GetFesActorAttrByType(fes, P.EAttrType.HealthFlaskCount, false), 0);
                var use = asInt(Fes.GetFesActorAttrByType(fes, P.EAttrType.HealthFlaskUseCount, true), 0);
                var extra = asInt(Fes.GetFesActorAttrByType(fes, P.EAttrType.ExtraHealthFlaskCount, true), 0);
                var capacity = asInt(Fes.GetFesActorAttrByType(fes, P.EAttrType.HealthFlaskCountMax, false), 0);
                if (capacity <= 0) {
                    capacity = count;
                }
                return {
                    remain: Math.max(0, count - use + extra),
                    max: count,
                    count: count,
                    use: use,
                    extra: extra,
                    capacity: capacity
                };
            } catch (error) {
                return { remain: -1, max: -1, count: -1, use: 0, extra: 0, capacity: -1 };
            }
        }

        // ------------------------------------------------------------ run identity

        // A new run is identified by BattleBreedRun.SetStartData with an enter request;
        // a restore goes through NotifyServerForRestore (or SetStartData(null, …) for the
        // init restore). The singleton run object is reused, so a monotonic token is what
        // distinguishes one session from the next. Discovery 40: the game exposes no
        // stable single-player run id.
        function restoredDatabase() {
            var binding = db();
            var value = binding && binding.BreedDungeon ? binding.BreedDungeon.Value : null;
            return !!value;
        }

        function ensureRunToken(run) {
            if (!run || run.__bbeeFillerRunToken !== undefined) {
                return;
            }

            run.__bbeeFillerRunToken = ++state.runToken;
            run.__bbeeFillerRestored = restoredDatabase();
        }

        function sessionFor(run) {
            ensureRunToken(run);
            var token = run ? run.__bbeeFillerRunToken : 0;
            if (!state.session || state.session.token !== token) {
                state.session = {
                    token: token,
                    restored: !!(run && run.__bbeeFillerRestored === true),
                    ep: state.received.ep,
                    heal: state.received.heal,
                    grantedEp: false,
                    grantedHeal: false
                };
                state.lastGrant = "";
            }

            return state.session;
        }

        function installRunIdentityHooks() {
            var B = breedRunClass();
            if (!B) {
                return false;
            }

            var proto = B.prototype;
            if (proto && typeof proto.SetStartData === "function"
                && !proto.SetStartData.__bbeeFillerRunStart) {
                var originalSetStartData = proto.SetStartData;
                proto.SetStartData = function (request) {
                    var isNew = !!request;
                    this.__bbeeFillerRunToken = ++state.runToken;
                    this.__bbeeFillerRestored = !isNew;
                    return originalSetStartData.apply(this, arguments);
                };
                proto.SetStartData.__bbeeFillerRunStart = true;
            }

            if (typeof B.NotifyServerForRestore === "function"
                && !B.NotifyServerForRestore.__bbeeFillerRunRestore) {
                var originalRestore = B.NotifyServerForRestore;
                B.NotifyServerForRestore = async function () {
                    var result = await originalRestore.apply(this, arguments);
                    var run = B.SilentInstance;
                    if (run) {
                        run.__bbeeFillerRunToken = ++state.runToken;
                        run.__bbeeFillerRestored = true;
                    }
                    return result;
                };
                B.NotifyServerForRestore.__bbeeFillerRunRestore = true;
            }

            var installed = !!(proto
                && proto.SetStartData
                && proto.SetStartData.__bbeeFillerRunStart
                && B.NotifyServerForRestore
                && B.NotifyServerForRestore.__bbeeFillerRunRestore);
            state.patches.runStart = installed;
            return installed;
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

        // Grants up to `amount` usable Repair Kits (healing-flask charges) once per
        // session. The native flask maximum (`HealthFlaskCountMax`) is the cap; extra
        // copies beyond it have no effect this session. Returns the number actually
        // granted (0 is a valid cap result) or -1 when the flask facts are unavailable.
        function applyRepairKits(amount) {
            var value = Math.max(0, asInt(amount, 0));
            if (value <= 0) {
                return 0;
            }

            var Fes = fesActorUtils();
            var P = pbdef();
            var clientFes = currentFesActor();
            var Model = modelClass();
            var model = Model && Model.Instance;
            var serverFes = model && model.actorInfo ? model.actorInfo.fesActor : null;

            if (!Fes || !P || !P.EAttrType || !clientFes
                || typeof Fes.GetFesActorAttrByType !== "function"
                || typeof Fes.SetFesActorAttrByType !== "function") {
                return -1;
            }

            var clientFacts = flaskFacts(clientFes);
            if (clientFacts.capacity <= 0) {
                return -1;
            }

            var clientRoom = Math.max(
                0,
                clientFacts.capacity - (clientFacts.count - clientFacts.use + clientFacts.extra));
            var grant = Math.min(value, clientRoom);
            if (grant <= 0) {
                return 0;
            }

            try {
                Fes.SetFesActorAttrByType(
                    clientFes,
                    P.EAttrType.ExtraHealthFlaskCount,
                    clientFacts.extra + grant,
                    true);
            } catch (error) {
                recordError("filler.repairKitFes", error);
                return -1;
            }

            if (serverFes && serverFes !== clientFes) {
                try {
                    var serverFacts = flaskFacts(serverFes);
                    var serverRoom = serverFacts.capacity <= 0
                        ? 0
                        : Math.max(
                            0,
                            serverFacts.capacity
                            - (serverFacts.count - serverFacts.use + serverFacts.extra));
                    var serverGrant = Math.min(value, serverRoom);
                    if (serverGrant > 0) {
                        Fes.SetFesActorAttrByType(
                            serverFes,
                            P.EAttrType.ExtraHealthFlaskCount,
                            serverFacts.extra + serverGrant,
                            true);
                    }
                } catch (error) {
                    recordError("filler.repairKitServer", error);
                }
            }

            // A live retry (stage init / 1 Hz) must also update the current player. The
            // game's room upload persists the active attr at the next boundary.
            var battle = battleNow();
            var attr = battle && battle.PlayerSelf && battle.PlayerSelf.Attr;
            if (attr) {
                try {
                    var liveExtra = asInt(attr.ExtraHealthFlask, 0);
                    var liveRemain = asInt(attr.HealthFlaskRemainCount, -1);
                    var liveRoom = liveRemain >= 0
                        ? Math.max(0, clientFacts.capacity - liveRemain)
                        : grant;
                    var liveGrant = Math.min(value, liveRoom);
                    if (liveGrant > 0 && typeof attr.SetExtraHealthFlaskCount === "function") {
                        attr.SetExtraHealthFlaskCount(liveExtra + liveGrant);
                    }
                } catch (error) {
                    recordError("filler.repairKitLive", error);
                }
            }

            return grant;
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

        function addPermanent(decision, kind, charges, perReceipt, label) {
            var count = Math.max(0, asInt(charges, 0));
            if (count === 0) {
                return;
            }

            decision.effects.push({
                kind: kind,
                charges: count,
                amount: Math.min(count * Math.max(0, perReceipt), 1000000000)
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

            if (decision.boundary === "runStart") {
                if (!inRun || String(run.battleClass || "") !== "BattleBreed") {
                    decision.action = "waiting for an individual Mind Training session";
                    return decision;
                }

                if (run.finished) {
                    decision.action = "session finished: no filler applied";
                    return decision;
                }

                if (run.restored) {
                    decision.action = "restored session: permanent filler grant skipped";
                    return decision;
                }

                if (run.granted) {
                    decision.action = "permanent filler grant already applied";
                    return decision;
                }

                var received = request.received || {};
                addPermanent(decision, "ep", asInt(received.ep, 0), state.epAmount,
                    "ep at session start");
                addPermanent(decision, "heal", asInt(received.heal, 0), 1,
                    "repair kits at session start");

                if (!decision.action) {
                    decision.action = "no permanent filler received";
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

        function buildRequest(boundary, session) {
            var run = individualRun();
            var facts = boundary === "runStart" ? liveFlaskFacts() : null;
            var received = session
                ? { ep: session.ep, heal: session.heal }
                : { ep: state.received.ep, heal: state.received.heal };

            return {
                boundary: boundary,
                lobby: boundary === "meta" ? inLobby() : false,
                flaskRemain: facts ? facts.remain : -1,
                flaskMax: facts ? facts.max : -1,
                received: received,
                run: {
                    inRun: !!run,
                    battleClass: battleClassNameNow(),
                    finished: runFinished(run),
                    restored: session ? !!session.restored : false,
                    granted: session ? (session.grantedEp && session.grantedHeal) : false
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
                return applyRepairKits(amount) >= 0;
            }
            if (kind === "ap") {
                return applyAbilityPoints(amount);
            }
            if (kind === "frag") {
                return applyFragments(amount);
            }
            return false;
        }

        function runStartGrant() {
            if (!state.armed || !state.receivedLoaded) {
                return false;
            }

            var run = individualRun();
            if (!run || runFinished(run) || prepareRunActive()) {
                return false;
            }

            var session = sessionFor(run);
            if (session.restored) {
                state.lastAction = "session grant skipped (restored)";
                return false;
            }

            if (session.grantedEp && session.grantedHeal) {
                return false;
            }

            var request = buildRequest("runStart", session);
            var decision = decide(request);
            if (!decision || !decision.ok) {
                return false;
            }

            var effects = decision.effects || [];
            for (var index = 0; index < effects.length; index++) {
                var effect = effects[index];
                var kind = String(effect && effect.kind || "");
                if (kind === "ep") {
                    if (session.grantedEp) {
                        continue;
                    }
                    if (applyExchangePoints(asInt(effect.amount, 0))) {
                        session.grantedEp = true;
                    }
                } else if (kind === "heal") {
                    if (session.grantedHeal) {
                        continue;
                    }
                    var granted = applyRepairKits(asInt(effect.amount, 0));
                    if (granted >= 0) {
                        session.grantedHeal = true;
                    }
                }
            }

            if (session.ep <= 0) {
                session.grantedEp = true;
            }
            if (session.heal <= 0) {
                session.grantedHeal = true;
            }

            var done = session.grantedEp && session.grantedHeal;
            state.lastGrant = "ep=" + (session.grantedEp ? session.ep : 0) +
                " heal=" + (session.grantedHeal ? session.heal : 0);
            state.lastAction = done
                ? "session grant applied"
                : "session grant pending";
            return done;
        }

        function runBoundary(boundary) {
            if (!state.armed || state.pending.length === 0) {
                return [];
            }

            var request = buildRequest(boundary, null);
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

                if (applied[entryKind] === true) {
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

            runStartGrant();
        }

        function onStageInit() {
            if (!state.armed) {
                return;
            }

            if (!individualRun()) {
                return;
            }

            runStartGrant();
        }

        // ------------------------------------------------------------ patches

        function installPatches() {
            try {
                installRunIdentityHooks();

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
                state.patched = state.patches.playerLoad
                    && state.patches.stageInit
                    && state.patches.runStart;
                return state.patched;
            } catch (error) {
                state.patched = false;
                recordError("filler.patches", error);
                return false;
            }
        }

        function patchesStillInstalled() {
            var BattleBreed = battleBreedClass();
            var B = breedRunClass();
            return !!(BattleBreed
                && BattleBreed.prototype
                && BattleBreed.prototype.breedSelfPlayerLoad
                && BattleBreed.prototype.breedSelfPlayerLoad.__bbeeFillerPlayerLoad
                && BattleBreed.prototype.breedStageInit
                && BattleBreed.prototype.breedStageInit.__bbeeFillerStageInit
                && B
                && B.prototype
                && B.prototype.SetStartData
                && B.prototype.SetStartData.__bbeeFillerRunStart
                && B.NotifyServerForRestore
                && B.NotifyServerForRestore.__bbeeFillerRunRestore);
        }

        function patchParts() {
            var parts = [];
            if (state.patches.playerLoad)
                parts.push("playerLoad");
            if (state.patches.stageInit)
                parts.push("stageInit");
            if (state.patches.runStart)
                parts.push("runStart");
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

            var received = args && args.received ? args.received : {};
            state.received = {
                ep: clampAmount(asNumber(received.ep, state.received.ep)),
                heal: clampAmount(asNumber(received.heal, state.received.heal))
            };
            state.receivedLoaded = true;

            var pending = args && Array.isArray(args.pending) ? args.pending : [];

            if (!state.armed || changedScope || !state.loaded) {
                state.consumed = {};
                state.consumedCount = 0;
                state.session = null;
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
                ? "armed pending=" + String(state.pending.length) +
                  " received=ep" + state.received.ep + "/heal" + state.received.heal
                : "disarmed";

            return {
                ok: true,
                armed: state.armed,
                patched: patched,
                patchParts: patchParts(),
                pending: state.pending.length,
                receivedEp: state.received.ep,
                receivedHeal: state.received.heal
            };
        }

        function applyTick() {
            var consumed = [];
            runStartGrant();

            if (inLobby()) {
                consumed = consumed.concat(runBoundary("meta"));
            }

            var run = individualRun();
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
            var session = run && state.receivedLoaded ? sessionFor(run) : state.session;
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
                flaskCapacity: facts.capacity,
                appliedEp: state.applied.ep || 0,
                appliedHeal: state.applied.heal || 0,
                appliedAp: state.applied.ap || 0,
                appliedFrag: state.applied.frag || 0,
                epAmount: state.epAmount,
                apAmount: state.apAmount,
                fragAmount: state.fragAmount,
                receivedEp: state.received.ep,
                receivedHeal: state.received.heal,
                sessionEp: session ? session.ep : 0,
                sessionHeal: session ? session.heal : 0,
                sessionGranted: session ? (session.grantedEp && session.grantedHeal) : false,
                sessionRestored: session ? !!session.restored : false,
                lastGrant: state.lastGrant,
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
