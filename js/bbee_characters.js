// @version 1
// bbee_characters.js — character ownership firewall and starting-character grant (#75).
//
// Installed next to bbee_runtime.js once per Puerts environment. It owns:
//   * the ModelPlayer.AddResource firewall (BaseActor grants and the 4001/4091/4092
//     character currency are dropped unless the mod's own grant path is active),
//   * the HandleApiResourceConvert block (a hero-select conversion never costs or grants),
//   * the login-seam cleanup + one-time starting-character grant,
//   * the idempotent per-item character grant used by #74's Character handler.
//
// The one-grant-per-save rule and the DLC entitlement check stay in C#
// (ApCharacterStartPolicy / ApDlcEntitlement) and are reached synchronously through
// ApJsBridgeResult.CharacterPolicy. This file never embeds a rule C# cannot see.

"use strict";

(function (ap) {
    if (!ap || typeof ap.register !== "function") {
        return;
    }

    // A plugin reload reuses the runtime. The module and its prototype patches are
    // already installed, so a second installer must not wrap them again.
    if (typeof ap.getModule === "function" && ap.getModule("characters")) {
        return;
    }

    ap.register("characters", function (runtime) {
        var LEDGER_KEY = "bbee_ap";
        var CHARACTER_CURRENCY = [4001, 4091, 4092];

        var state = {
            version: "1",
            armed: false,
            patched: false,
            loginSeen: false,
            allowActorGrant: false,
            allowTokenGrant: false,
            plan: { seed: "", team: -1, slot: -1, slotName: "", startingCharacter: 0 },
            planAt: 0,
            lastDecision: null,
            blockedConversions: 0,
            droppedActorGrants: 0,
            droppedTokenGrants: 0,
            grants: 0,
            repairs: 0,
            refusals: 0,
            errors: 0,
            lastError: "",
            policyFallbackLogged: false,
            installLogged: false,
            unlockPatch: false,
            suppressUnlockAnimationUntil: 0
        };

        var resolved = null;
        var bridgeType = null;
        var bridgeFailedAt = 0;
        var loginMark = { loads: -1, slot: "" };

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

        function recordError(where, error) {
            state.errors += 1;
            state.lastError = where + ": " + errorText(error);
            log("error", state.lastError);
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
            var text = "[Character] " + String(message || "");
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

        // ------------------------------------------------------------ game modules

        function modules() {
            if (resolved && resolved.Complete) {
                return resolved;
            }

            var pbdef = unwrap(tryRequire("Gen/pbdef"));
            var xlsxModule = tryRequire("Gen/Xlsx");
            var xlsx = xlsxModule && (xlsxModule.Xlsx || unwrap(xlsxModule));
            var viewsModule = tryRequire("Server/Views/ResConverter");
            var viewsDefault = viewsModule && viewsModule.default;
            var viewBaseRaw = tryRequire("Server/Views/ViewBase");
            var views = (viewBaseRaw && viewBaseRaw.Views)
                || (viewBaseRaw && viewBaseRaw.default && viewBaseRaw.default.Views)
                || null;
            var playerRaw = tryRequire("Server/Model/Player");
            var playerType = (playerRaw && playerRaw.ModelPlayer)
                || (playerRaw && playerRaw.default && playerRaw.default.ModelPlayer)
                || (playerRaw && typeof playerRaw === "function" ? playerRaw : null);

            if (!pbdef || !pbdef.EResourceType || !pbdef.EResourceChangeReason) {
                return null;
            }

            var convert = viewsModule
                && (viewsModule.HandleApiResourceConvert
                    || (viewsDefault && viewsDefault.HandleApiResourceConvert));
            var convertStatus = viewsModule
                && (viewsModule.HandleApiResourceConvertStatus
                    || (viewsDefault && viewsDefault.HandleApiResourceConvertStatus));

            if (!playerType || !playerType.prototype) {
                return null;
            }

            resolved = {
                P: pbdef,
                Xlsx: xlsx || null,
                Views: views,
                Convert: convert || null,
                ConvertStatus: convertStatus || null,
                Player: playerType,
                Complete: !!(xlsx && views && convert && convertStatus)
            };
            return resolved;
        }

        function rc() {
            var module = tryRequire("Core/ResourceChange");
            return module && (module.RC || (module.default && module.default.RC)) || null;
        }

        function modelManager() {
            var module = tryRequire("Server/Model/ModelManager");
            return module && (module.ServerModel || (module.default && module.default.ServerModel)) || null;
        }

        function playerInstance() {
            var mods = modules();
            return mods && mods.Player && mods.Player.Instance ? mods.Player.Instance : null;
        }

        function ownedActors(player) {
            try {
                var dict = player && player.baseActorPack && player.baseActorPack.dict;
                if (!dict) {
                    return [];
                }

                return Object.keys(dict).map(function (key) {
                    return parseInt(key, 10);
                }).filter(function (value) {
                    return isFinite(value) && value > 0;
                });
            } catch (error) {
                recordError("characters.owned", error);
                return [];
            }
        }

        function readLedger() {
            var serverModel = modelManager();
            if (!serverModel || typeof serverModel.LoadCustomData !== "function") {
                return { ok: false, found: false, reason: "no-server-model" };
            }

            try {
                var present = null;
                try {
                    present = typeof serverModel.HasCustomData === "function"
                        ? serverModel.HasCustomData(LEDGER_KEY)
                        : null;
                } catch (presenceError) {
                    present = null;
                }

                if (present === false) {
                    return { ok: true, found: false };
                }

                var data = serverModel.LoadCustomData(LEDGER_KEY);
                if (typeof data === "string") {
                    try {
                        data = JSON.parse(data);
                    } catch (error) {
                        return { ok: false, found: true, reason: "invalid-ledger-json" };
                    }
                }

                if (!data || typeof data !== "object" || Array.isArray(data)) {
                    if (present === true) {
                        return { ok: false, found: true, reason: "the save ledger is not a JSON object" };
                    }

                    return { ok: true, found: false };
                }

                return { ok: true, found: true, ledger: data };
            } catch (error) {
                recordError("characters.ledger", error);
                return { ok: false, found: false, reason: "ledger-read-failed" };
            }
        }

        // ------------------------------------------------------------ firewall patches

        function baseActorResults(conf) {
            var results = [];

            function add(list) {
                if (!list || typeof list.length !== "number") {
                    return;
                }

                for (var index = 0; index < list.length; index++) {
                    var entry = list[index];
                    if (!entry) {
                        continue;
                    }

                    if (entry.type === undefined && entry.res) {
                        results.push(entry.res);
                    } else {
                        results.push(entry);
                    }
                }
            }

            add(conf && conf.res);
            add(conf && conf.limitConvert && conf.limitConvert.res);
            return results;
        }

        function hasBaseActorResult(conf, P) {
            var results = baseActorResults(conf);
            for (var index = 0; index < results.length; index++) {
                if (results[index] && results[index].type === P.EResourceType.BaseActor) {
                    return true;
                }
            }

            return false;
        }

        function blockConversion(request) {
            var mods = modules();
            if (!mods || !mods.Xlsx || !mods.Views || !mods.Xlsx.ResourceConvertConf) {
                return null;
            }

            try {
                var conf = mods.Xlsx.ResourceConvertConf.Get(request && request.targetId);
                if (!conf || !hasBaseActorResult(conf, mods.P)) {
                    return null;
                }

                state.blockedConversions += 1;
                state.suppressUnlockAnimationUntil = Date.now() + 3000;
                log("info", "blocked character conversion target=" + (request && request.targetId));

                // The game's hero-select coroutine neither handles an error response
                // (`t.res` is null) nor an empty success (it starts the unlock
                // animation and then reads a missing character). Suppress the animation
                // and return an empty pack: nothing is cost or granted, no softlock and
                // no game-side exception. The AP toast tells the player why.
                var empty = null;
                try {
                    empty = mods.P.STResourceChgPack.create();
                } catch (packError) {
                    empty = { list: [] };
                }

                return mods.Views.MakeResponseOrigin({ resChange: empty });
            } catch (error) {
                recordError("characters.convertBlock", error);
                return null;
            }
        }

        function installPatches() {
            if (state.patched) {
                return true;
            }

            var mods = modules();
            if (!mods) {
                return false;
            }

            try {
                var conversionReady = !!(mods.Xlsx && mods.Views && mods.Convert
                    && mods.ConvertStatus && mods.Xlsx.ResourceConvertConf);

                if (conversionReady && mods.Convert.prototype.post
                    && !mods.Convert.prototype.post.__bbeeCharacterWrapper) {
                    var originalPost = mods.Convert.prototype.post;
                    var wrappedPost = function (request) {
                        if (state.armed) {
                            var blocked = blockConversion(request);
                            if (blocked) {
                                log("info", "blocked character conversion target=" + (request && request.targetId));
                                return blocked;
                            }
                        }

                        return originalPost.apply(this, arguments);
                    };
                    wrappedPost.__bbeeCharacterWrapper = true;
                    mods.Convert.prototype.post = wrappedPost;
                }

                if (conversionReady && mods.ConvertStatus.prototype.post
                    && !mods.ConvertStatus.prototype.post.__bbeeCharacterWrapper) {
                    var originalStatus = mods.ConvertStatus.prototype.post;
                    var wrappedStatus = function (request) {
                        var result = originalStatus.apply(this, arguments);

                        if (!state.armed) {
                            return result;
                        }

                        try {
                            var conf = mods.Xlsx.ResourceConvertConf.Get(request && request.targetId);
                            if (conf && hasBaseActorResult(conf, mods.P)) {
                                // UI polish only: the authoritative block is post().
                                return mods.Views.MakeResponseOrigin({ ok: false });
                            }
                        } catch (error) {
                            recordError("characters.convertStatus", error);
                        }

                        return result;
                    };
                    wrappedStatus.__bbeeCharacterWrapper = true;
                    mods.ConvertStatus.prototype.post = wrappedStatus;
                }

                var playerProto = mods.Player.prototype;
                if (playerProto.AddResource && !playerProto.AddResource.__bbeeCharacterWrapper) {
                    var originalAdd = playerProto.AddResource;
                    var wrappedAdd = function (reason, reasonParam) {
                        if (!state.armed) {
                            return originalAdd.apply(this, arguments);
                        }

                        var kept = [];
                        var args = Array.prototype.slice.call(arguments, 2);
                        for (var index = 0; index < args.length; index++) {
                            var resource = args[index];
                            if (!resource) {
                                continue;
                            }

                            if (resource.type === mods.P.EResourceType.BaseActor
                                && !state.allowActorGrant) {
                                state.droppedActorGrants += 1;
                                log("info", "dropped character grant id=" + resource.id
                                    + " reason=" + reason);
                                continue;
                            }

                            if (resource.type === mods.P.EResourceType.Item
                                && CHARACTER_CURRENCY.indexOf(resource.id) >= 0
                                && !state.allowTokenGrant) {
                                state.droppedTokenGrants += 1;
                                continue;
                            }

                            kept.push(resource);
                        }

                        if (kept.length === 0) {
                            return [];
                        }

                        return originalAdd.apply(this, [reason, reasonParam].concat(kept));
                    };
                    wrappedAdd.__bbeeCharacterWrapper = true;
                    playerProto.AddResource = wrappedAdd;
                }

                if (playerProto.Login && !playerProto.Login.__bbeeCharacterWrapper) {
                    var originalLogin = playerProto.Login;
                    var wrappedLogin = function () {
                        var result = originalLogin.apply(this, arguments);

                        try {
                            onLogin(this);
                        } catch (error) {
                            recordError("characters.login", error);
                        }

                        return result;
                    };
                    wrappedLogin.__bbeeCharacterWrapper = true;
                    playerProto.Login = wrappedLogin;
                }

                try {
                    var heroModule = tryRequire("GamePlay/BattleBreedPrepare/SceneUIHeroSelect");
                    var heroType = heroModule
                        && (heroModule.SceneUIHeroSelect
                            || (heroModule.default && heroModule.default.SceneUIHeroSelect)
                            || heroModule.default);
                    var utilModule = tryRequire("Core/Util");
                    var U = utilModule && (utilModule.U || (utilModule.default && utilModule.default.U));

                    if (heroType && heroType.prototype && U
                        && typeof U.SetUIActionLock === "function"
                        && typeof heroType.prototype.onUnlockClick_DefaultPC === "function"
                        && !heroType.prototype.onUnlockClick_DefaultPC.__bbeeCharacterWrapper) {
                        var originalUnlockClick = heroType.prototype.onUnlockClick_DefaultPC;
                        var wrappedUnlockClick = async function () {
                            try {
                                return await originalUnlockClick.apply(this, arguments);
                            } catch (unlockError) {
                                // The hero-select coroutine does `t.res.resChange.list`
                                // without an error branch. Release the input lock it
                                // set before the request; no animation is started.
                                try {
                                    U.SetUIActionLock(false);
                                } catch (ignored) {
                                }

                                log("info", "hero-select unlock click aborted: " + errorText(unlockError));
                            }
                        };
                        wrappedUnlockClick.__bbeeCharacterWrapper = true;
                        heroType.prototype.onUnlockClick_DefaultPC = wrappedUnlockClick;

                        if (typeof heroType.prototype.playUnlockAnimation === "function"
                            && !heroType.prototype.playUnlockAnimation.__bbeeCharacterWrapper) {
                            var originalPlayUnlock = heroType.prototype.playUnlockAnimation;
                            var wrappedPlayUnlock = function () {
                                if (Date.now() < (state.suppressUnlockAnimationUntil || 0)) {
                                    try {
                                        U.SetUIActionLock(false);
                                    } catch (ignored) {
                                    }

                                    log("info", "suppressed the unlock animation for a blocked conversion");
                                    return;
                                }

                                return originalPlayUnlock.apply(this, arguments);
                            };
                            wrappedPlayUnlock.__bbeeCharacterWrapper = true;
                            heroType.prototype.playUnlockAnimation = wrappedPlayUnlock;
                        }

                        state.unlockPatch = true;
                    }
                } catch (patchError) {
                    recordError("characters.unlockPatch", patchError);
                }

                var playerPatched = !!(playerProto.AddResource.__bbeeCharacterWrapper
                    && playerProto.Login.__bbeeCharacterWrapper);

                state.patched = playerPatched && conversionReady;

                if (!state.installLogged) {
                    state.installLogged = true;
                    log("info", "firewall installed (AddResource, Login, conversion block="
                        + (conversionReady ? "yes" : "deferred")
                        + ", unlockCoroutine=" + (state.unlockPatch ? "patched" : "fallback") + ")");

                    if (!conversionReady) {
                        log("warn", "character conversion block is not ready yet; the "
                            + "AddResource firewall is active and the block will be retried");
                    }
                }

                return playerPatched;
            } catch (error) {
                recordError("characters.install", error);
                return false;
            }
        }

        // ------------------------------------------------------------ grant path

        function cleanupCurrency(player) {
            var removed = 0;
            try {
                var pack = player && player.itemPack;
                var dict = pack && pack.dict;
                if (!dict) {
                    return 0;
                }

                for (var index = 0; index < CHARACTER_CURRENCY.length; index++) {
                    var key = String(CHARACTER_CURRENCY[index]);
                    if (key in dict) {
                        delete dict[key];
                        removed += 1;
                    }
                }
            } catch (error) {
                recordError("characters.cleanup", error);
            }

            return removed;
        }

        function writeGrant(player, actorId, refresh) {
            var mods = modules();
            if (!mods) {
                return { granted: false, reason: "character modules are unavailable" };
            }

            if (!player || typeof player.GetBaseActorCount !== "function") {
                return { granted: false, reason: "the player model is unavailable" };
            }

            if (player.GetBaseActorCount(actorId) === 1) {
                return { granted: false, owned: true };
            }

            state.allowActorGrant = true;
            try {
                player.AddResource(
                    mods.P.EResourceChangeReason.Gm,
                    0,
                    new mods.P.STResource({
                        type: mods.P.EResourceType.BaseActor,
                        id: actorId,
                        count: 1
                    }));

                var owned = player.GetBaseActorCount(actorId) === 1;
                var pack = typeof player.GetChangePack === "function"
                    ? player.GetChangePack()
                    : null;

                // The login response carries the actor pack; a post-login grant must
                // apply the change pack so DB.BaseActor (the UI mirror) sees it.
                if (refresh && pack && pack.list && pack.list.length > 0) {
                    var changes = rc();
                    if (changes && typeof changes.UpdateChanges === "function") {
                        changes.UpdateChanges(pack.list);
                    }
                }

                return { granted: owned, owned: owned };
            } catch (error) {
                recordError("characters.grant", error);
                return { granted: false, reason: errorText(error) };
            } finally {
                state.allowActorGrant = false;
            }
        }

        // ------------------------------------------------------------ decision

        function isDlcLocked(actorId) {
            var module = tryRequire("Core/ActorUtil") || tryRequire("core/actorutil");
            var actorUtil = unwrap(module);
            if (actorUtil && typeof actorUtil.IsDlcLock === "function") {
                try {
                    return !!actorUtil.IsDlcLock(actorId);
                } catch (error) {
                    recordError("characters.dlcLock", error);
                }
            }

            // Cannot prove the pack is missing. #73 is the primary gate: a connected
            // seed with an uninstalled pack never reaches the login seam.
            return false;
        }

        // Runtime fail-safe mirror of ApCharacterStartPolicy. The C# decision is the
        // authority; this only runs when the injected bridge is unavailable (a Puerts
        // marshalling failure must not leave a fresh save without a character).
        function decideLocally(player, ledgerInfo) {
            var ledger = ledgerInfo && ledgerInfo.found ? ledgerInfo.ledger : null;
            var ledgerActor = ledger ? asInt(ledger.startingCharacter, 0) : 0;
            var ledgerSeed = ledger && typeof ledger.seed === "string" ? ledger.seed : "";
            var planActor = state.plan.startingCharacter | 0;
            var planSeed = state.plan.seed;
            var planIdentityKnown = state.plan.team >= 0 && state.plan.slot >= 0;

            if (ledger && ledgerSeed && planSeed
                && (ledgerSeed !== planSeed
                    || (planIdentityKnown
                        && (asInt(ledger.team, 0) !== (state.plan.team | 0)
                            || asInt(ledger.slot, 0) !== (state.plan.slot | 0))))) {
                return {
                    ok: true,
                    decision: "refuse-identity",
                    grant: false,
                    actorId: 0,
                    repair: false,
                    reason: "the save ledger belongs to another seed/team/slot"
                };
            }

            if (ledger && ledgerActor > 0 && planActor > 0 && ledgerActor !== planActor) {
                return {
                    ok: true,
                    decision: "refuse-different-character",
                    grant: false,
                    actorId: ledgerActor,
                    repair: false,
                    reason: "the save and the seed name different starting characters"
                };
            }

            var target = ledger && ledgerActor > 0 ? ledgerActor : planActor;
            if (target <= 0) {
                return {
                    ok: true,
                    decision: "wait-for-archipelago",
                    grant: false,
                    actorId: 0,
                    repair: false,
                    reason: "no starting character is known yet"
                };
            }

            if (player.GetBaseActorCount(target) === 1) {
                return {
                    ok: true,
                    decision: "already-owned",
                    grant: false,
                    actorId: target,
                    repair: false,
                    reason: "starting character already owned"
                };
            }

            if (isDlcLocked(target)) {
                return {
                    ok: true,
                    decision: "refuse-not-entitled",
                    grant: false,
                    actorId: target,
                    repair: false,
                    reason: "the character pack is not installed"
                };
            }

            var repair = !!(ledger && ledgerActor > 0);
            return {
                ok: true,
                decision: repair ? "repair" : "grant",
                grant: true,
                actorId: target,
                repair: repair,
                reason: repair ? "re-granting a lost starting character" : "granting the starting character"
            };
        }

        function decide(player, ledgerInfo) {
            if (!state.armed) {
                return { ok: true, decision: "disabled", grant: false, actorId: 0, reason: "" };
            }

            if (!ledgerInfo || ledgerInfo.ok !== true) {
                return {
                    ok: false,
                    decision: "unavailable",
                    grant: false,
                    actorId: 0,
                    reason: "the save ledger could not be read"
                };
            }

            var ledger = ledgerInfo.found ? ledgerInfo.ledger : null;
            var request = {
                enabled: state.armed,
                hasLedger: !!ledger,
                ledgerActor: ledger ? asInt(ledger.startingCharacter, 0) : 0,
                ledgerSeed: ledger && typeof ledger.seed === "string" ? ledger.seed : "",
                ledgerTeam: ledger ? asInt(ledger.team, 0) : 0,
                ledgerSlot: ledger ? asInt(ledger.slot, 0) : 0,
                plannedActor: state.plan.startingCharacter | 0,
                planSeed: state.plan.seed,
                planTeam: state.plan.team,
                planSlot: state.plan.slot,
                owned: ownedActors(player)
            };

            var target = bridge();
            if (target && typeof target.CharacterPolicy === "function") {
                try {
                    var parsed = JSON.parse(target.CharacterPolicy(JSON.stringify(request)));
                    if (parsed && typeof parsed.decision === "string") {
                        return parsed;
                    }
                } catch (error) {
                    if (!state.policyFallbackLogged) {
                        state.policyFallbackLogged = true;
                        recordError("characters.policy", error);
                        log("warn", "C# character policy unavailable; using the local fail-safe rule");
                    }
                }
            } else if (!state.policyFallbackLogged) {
                state.policyFallbackLogged = true;
                log("warn", "C# character policy bridge unavailable; using the local fail-safe rule");
            }

            return decideLocally(player, ledgerInfo);
        }

        function applyDecision(player, decision, refresh, source) {
            if (!decision) {
                return { decision: null, granted: false, owned: false };
            }

            state.lastDecision = {
                decision: String(decision.decision || "unknown"),
                actorId: asInt(decision.actorId, 0),
                reason: String(decision.reason || ""),
                source: source,
                at: Date.now()
            };

            if (decision.ok === false) {
                state.refusals += 1;
                log("warn", "starting-character decision unavailable: " + state.lastDecision.reason);
                return { decision: decision, granted: false, owned: false };
            }

            if (!decision.grant) {
                if (decision.decision && decision.decision.indexOf("refuse") === 0) {
                    state.refusals += 1;
                    log("warn", "starting-character grant refused: " + state.lastDecision.reason);
                } else if (decision.decision === "wait-for-archipelago") {
                    log("info", "no character fabricated: " + state.lastDecision.reason);
                }

                return { decision: decision, granted: false, owned: false };
            }

            var outcome = writeGrant(player, decision.actorId, refresh);
            if (outcome.granted) {
                state.grants += 1;
                if (decision.repair) {
                    state.repairs += 1;
                }

                log("info", "starting character " + (decision.repair ? "re-granted" : "granted")
                    + " actor=" + decision.actorId + " source=" + source);
            } else if (!outcome.owned) {
                recordError("characters.startGrant", outcome.reason || "grant-failed");
            }

            return { decision: decision, granted: !!outcome.granted, owned: !!outcome.owned };
        }

        function onLogin(player) {
            syncLoginState();
            state.loginSeen = true;

            if (!state.armed || !installPatches()) {
                return;
            }

            var removed = cleanupCurrency(player);
            if (removed > 0) {
                log("info", "removed character currency entries=" + removed);
            }

            var decision = decide(player, readLedger());
            applyDecision(player, decision, false, "login");
        }

        // ------------------------------------------------------------ public API

        function arm(args) {
            state.armed = !!(args && args.enabled);
            state.plan = {
                seed: args && typeof args.seed === "string" ? args.seed : "",
                team: args ? asInt(args.team, -1) : -1,
                slot: args ? asInt(args.slot, -1) : -1,
                slotName: args && typeof args.slotName === "string" ? args.slotName : "",
                startingCharacter: args ? asInt(args.startingCharacter, 0) : 0
            };
            state.planAt = Date.now();

            var patched = installPatches();

            return {
                ok: true,
                armed: state.armed,
                patched: patched,
                plan: state.plan
            };
        }

        function ensureStarting() {
            syncLoginState();

            if (!state.armed) {
                return {
                    ok: true,
                    decision: "disabled",
                    granted: false,
                    owned: false,
                    repair: false,
                    actorId: 0,
                    reason: "Archipelago is inactive"
                };
            }

            if (!installPatches()) {
                return {
                    ok: false,
                    decision: "unavailable",
                    granted: false,
                    reason: "the character firewall could not be installed"
                };
            }

            var player = playerInstance();
            if (!player) {
                return {
                    ok: false,
                    decision: "unavailable",
                    granted: false,
                    reason: "the player model is unavailable"
                };
            }

            var saveManager = unwrap(tryRequire("Manager/TsDataSaveManager"));
            if (!saveManager || saveManager.loaded !== true) {
                return { ok: true, decision: "wait-for-save", granted: false, reason: "the save is not loaded" };
            }

            // Also covers a login that ran before the patches were installed: the
            // character currency is never legitimate in an AP save.
            var removed = cleanupCurrency(player);
            if (removed > 0) {
                log("info", "removed character currency entries=" + removed);
            }

            // A post-login grant must be visible to DB.BaseActor; before RC.Init the
            // mirror does not exist, so wait for the next try instead of granting into
            // a state the login response will overwrite.
            if (!state.loginSeen && !baseActorMirrorReady()) {
                return { ok: true, decision: "wait-for-login", granted: false, reason: "the login has not completed" };
            }

            var ledgerInfo = readLedger();
            var decision = decide(player, ledgerInfo);
            var applied = applyDecision(player, decision, true, "ensure");

            return {
                ok: decision.ok !== false,
                decision: String(decision.decision || "unknown"),
                granted: !!applied.granted,
                owned: !!applied.owned || !!(decision.decision === "already-owned"),
                repair: !!(decision.repair && applied.granted),
                actorId: decision ? asInt(decision.actorId, 0) : 0,
                reason: decision ? String(decision.reason || "") : ""
            };
        }

        function baseActorMirrorReady() {
            try {
                var binding = tryRequire("DataBinding");
                var db = binding && (binding.DB || (binding.default && binding.default.DB));
                return !!(db && db.BaseActor);
            } catch (error) {
                return false;
            }
        }

        // loginSeen belongs to one save load. The runtime owns the LoadData wrapper,
        // so compare its lifecycle counter instead of patching LoadData again.
        function syncLoginState() {
            try {
                var lifecycle = runtime && runtime.lifecycle;
                if (!lifecycle) {
                    return;
                }

                if (loginMark.loads !== lifecycle.loads || loginMark.slot !== lifecycle.slot) {
                    loginMark = { loads: lifecycle.loads, slot: lifecycle.slot };
                    state.loginSeen = false;
                }
            } catch (error) {
                recordError("characters.loginState", error);
            }
        }

        function grantItem(args) {
            if (!state.armed) {
                return { ok: false, granted: false, owned: false, reason: "Archipelago is inactive" };
            }

            if (!installPatches()) {
                return { ok: false, granted: false, reason: "the character firewall could not be installed" };
            }

            var actorId = args ? asInt(args.actorId, 0) : 0;
            if (actorId <= 0) {
                return { ok: false, granted: false, reason: "invalid actor id" };
            }

            var player = playerInstance();
            if (!player) {
                return { ok: false, granted: false, reason: "the player model is unavailable" };
            }

            // Diagnostics for the duplicate/idempotency contract: the split pack is the
            // authority, so show why GetBaseActorCount answered the way it did. The C#
            // side logs this because the injected Log bridge is not always reachable.
            var probe = "";
            try {
                var dict = player.baseActorPack && player.baseActorPack.dict;
                var key = String(actorId);
                probe = "count=" + player.GetBaseActorCount(actorId)
                    + " in=" + !!(dict && key in dict)
                    + " own=" + !!(dict && Object.prototype.hasOwnProperty.call(dict, key))
                    + " keys=" + (dict ? Object.keys(dict).join(",") : "none");
            } catch (probeError) {
                probe = "probe-failed=" + errorText(probeError);
            }

            var outcome = writeGrant(player, actorId, true);

            // A successful grant also returns owned=true; check granted first or every
            // real grant is misreported as a duplicate (#75 diagnostics).
            if (outcome.granted) {
                state.grants += 1;
                log("info", "character item granted actor=" + actorId);
                return {
                    ok: true,
                    granted: true,
                    owned: true,
                    actorId: actorId,
                    reason: "",
                    probe: probe
                };
            }

            if (outcome.owned) {
                return {
                    ok: true,
                    granted: false,
                    owned: true,
                    actorId: actorId,
                    reason: "already owned",
                    probe: probe
                };
            }

            return {
                ok: false,
                granted: false,
                owned: false,
                actorId: actorId,
                reason: outcome.reason || "grant failed",
                probe: probe
            };
        }

        function isOwned(args) {
            var actorId = args ? asInt(args.actorId, 0) : 0;
            var player = playerInstance();
            if (!player || actorId <= 0) {
                return { ok: false, owned: false, reason: "the player model is unavailable" };
            }

            return { ok: true, owned: player.GetBaseActorCount(actorId) === 1, actorId: actorId };
        }

        // Diagnostics-only (#75 token probe): grant one unlock token through the same
        // AddResource path as the game, but with the firewall's allow flag set.
        function grantToken(args) {
            if (!state.armed) {
                return { ok: false, reason: "Archipelago is inactive" };
            }

            var mods = modules();
            var player = playerInstance();
            var itemId = args ? asInt(args.itemId, 4001) : 4001;
            if (!mods || !player || itemId <= 0) {
                return { ok: false, reason: "the character modules are unavailable" };
            }

            var before = player.GetItemCount(itemId);
            state.allowTokenGrant = true;
            try {
                player.AddResource(
                    mods.P.EResourceChangeReason.Gm,
                    0,
                    new mods.P.STResource({
                        type: mods.P.EResourceType.Item,
                        id: itemId,
                        count: 1
                    }));

                var after = player.GetItemCount(itemId);
                var pack = typeof player.GetChangePack === "function"
                    ? player.GetChangePack()
                    : null;
                if (pack && pack.list && pack.list.length > 0) {
                    var changes = rc();
                    if (changes && typeof changes.UpdateChanges === "function") {
                        changes.UpdateChanges(pack.list);
                    }
                }

                return { ok: after > before, itemId: itemId, before: before, after: after };
            } catch (error) {
                recordError("characters.grantToken", error);
                return {
                    ok: false,
                    itemId: itemId,
                    before: before,
                    after: player.GetItemCount(itemId),
                    reason: errorText(error)
                };
            } finally {
                state.allowTokenGrant = false;
            }
        }
        // vanilla CostResource path so the save loses it while the ledger keeps its
        // startingCharacter. The service's ensure pass then has to re-grant it.
        function removeActor(args) {
            if (!state.armed) {
                return { ok: false, reason: "Archipelago is inactive" };
            }

            var mods = modules();
            var player = playerInstance();
            var actorId = args ? asInt(args.actorId, 0) : 0;
            if (!mods || !player || actorId <= 0) {
                return { ok: false, reason: "the character modules are unavailable" };
            }

            var before = player.GetBaseActorCount(actorId) === 1;
            try {
                player.CostResource(
                    mods.P.EResourceChangeReason.Gm,
                    actorId,
                    new mods.P.STResource({
                        type: mods.P.EResourceType.BaseActor,
                        id: actorId,
                        count: 1
                    }));

                var after = player.GetBaseActorCount(actorId) === 1;
                var pack = typeof player.GetChangePack === "function"
                    ? player.GetChangePack()
                    : null;
                if (pack && pack.list && pack.list.length > 0) {
                    var changes = rc();
                    if (changes && typeof changes.UpdateChanges === "function") {
                        changes.UpdateChanges(pack.list);
                    }
                }

                return { ok: before && !after, actorId: actorId, before: before, after: after };
            } catch (error) {
                recordError("characters.removeActor", error);
                return {
                    ok: false,
                    actorId: actorId,
                    before: before,
                    after: player.GetBaseActorCount(actorId) === 1,
                    reason: errorText(error)
                };
            }
        }

        function snapshot() {
            syncLoginState();

            var player = playerInstance();
            var owned = ownedActors(player);
            var decision = state.lastDecision;

            return {
                ok: true,
                version: state.version,
                armed: state.armed,
                patched: state.patched,
                loginSeen: state.loginSeen,
                plan: state.plan,
                owned: owned,
                lastDecision: decision,
                blockedConversions: state.blockedConversions,
                droppedActorGrants: state.droppedActorGrants,
                droppedTokenGrants: state.droppedTokenGrants,
                grants: state.grants,
                repairs: state.repairs,
                refusals: state.refusals,
                errors: state.errors,
                lastError: state.lastError
            };
        }

        // Install as early as possible; an unavailable server module is retried on the
        // first arm/ensure/grant call (the character service pushes a plan every frame
        // until it is accepted).
        installPatches();

        return {
            arm: arm,
            state: snapshot,
            ensureStarting: ensureStarting,
            grantActor: grantItem,
            isOwned: isOwned,
            removeActor: removeActor,
            grantToken: grantToken
        };
    });
})(globalThis.bbee && globalThis.bbee.ap);
