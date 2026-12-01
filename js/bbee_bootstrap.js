// @version 1
// bbee_bootstrap.js — story-free bootstrap for a fresh Archipelago save (#86).
//
// Installed next to bbee_runtime.js and bbee_characters.js, once per Puerts
// environment. It owns:
//   * the tutorial skip at GuideManager.prototype.GetStatusFromServer (postfix, async),
//   * the owner-validated "fully open lobby" story write for a fresh save,
//   * the client-only GuideUtils.GetTotalBreedTimes pedestal patch,
//   * the prep-room guard that waits for the #75 starting-character grant,
//   * the late-install BattleTutorial.SkipTutorial fallback.
//
// The decision table lives in C# (Bootstrap/ApBootstrapPolicy) and is reached through
// ApJsBridgeResult.BootstrapPolicy. The local mirror only runs when that bridge is
// unreachable; it must never invent a grant or write a different story chain.

"use strict";

(function (ap) {
    if (!ap || typeof ap.register !== "function") {
        return;
    }

    // A plugin reload reuses the runtime and the prototype patches stay installed.
    if (typeof ap.getModule === "function" && ap.getModule("bootstrap")) {
        return;
    }

    ap.register("bootstrap", function (runtime) {
        var QUEST_CHAIN = [1, 2, 3, 4, 5, 6, 61, 7, 8];
        var SIDE_QUEST = 2000;
        var DIALOGUE_ID = 30000;
        var TUTORIAL_KEY = "GuideNewbie";

        var state = {
            version: "1",
            armed: false,
            patched: false,
            tutorialPatched: false,
            pedestalPatched: false,
            lobbyLockPatched: false,
            prepPatched: false,
            sessionKey: "",
            loginSeen: false,
            tutorialSkipped: false,
            lobbyApplied: false,
            questRefreshPending: false,
            busy: false,
            savePending: false,
            prepBlocked: 0,
            lateSkips: 0,
            tutorialSkips: 0,
            lobbyWrites: 0,
            modesAdded: 0,
            saves: 0,
            pedestalForced: 0,
            errors: 0,
            diagnosticErrors: 0,
            lastError: "",
            lastAction: "",
            lastDecision: null,
            realBreedTimes: 0,
            plan: { seed: "", team: -1, slot: -1, slotName: "", startingCharacter: 0 },
            policyFallbackLogged: false
        };

        var bridgeType = null;
        var bridgeFailedAt = 0;
        var runPromise = null;
        var originalTotalBreedTimes = null;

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
            var text = "[Bootstrap] " + String(message || "");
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
                recordError("bootstrap.diagnostics", error);
            }
        }

        // ------------------------------------------------------------ game modules

        function guideManagerType() {
            return unwrap(tryRequire("GamePlay/Guide/GuideManager"));
        }

        function util() {
            var module = tryRequire("Core/Util");
            return module && (module.U || (module.default && module.default.U)) || null;
        }

        function guideUtilsType() {
            var module = tryRequire("GamePlay/Guide/GuideUtils");
            return module && (module.GuideUtils || (module.default && module.default.GuideUtils)) || null;
        }

        function battleLobbyLockType() {
            var module = tryRequire("GamePlay/Battle/BattleLobbyLockSwitch");
            return module
                && (module.BattleLobbyLockSwitch
                    || (module.default && module.default.BattleLobbyLockSwitch))
                || null;
        }

        function moduleEnterPrepareType() {
            return unwrap(tryRequire("GamePlay/Battle/BattleModule/ModuleEnterPrepare"));
        }

        function pbdef() {
            return unwrap(tryRequire("Gen/pbdef"));
        }

        function taskUtil() {
            var module = tryRequire("Server/Module/Task");
            return module && (module.TaskUtil || (module.default && module.default.TaskUtil)) || null;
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

        function questModel() {
            var module = tryRequire("Server/Model/Quest");
            var model = module
                && (module.ModelQuest
                    || (module.default && module.default.ModelQuest)
                    || (typeof module.default === "function" ? module.default : null)
                    || (typeof module === "function" ? module : null));
            return model && model.Instance ? model.Instance : null;
        }

        function dialogueModel() {
            var module = tryRequire("Server/Model/PlotDialogue");
            var model = module
                && (module.ModelPlotDialogue
                    || (module.default && module.default.ModelPlotDialogue)
                    || (typeof module.default === "function" ? module.default : null)
                    || (typeof module === "function" ? module : null));
            return model && model.Instance ? model.Instance : null;
        }

        function questNetworkHandler() {
            return unwrap(tryRequire("GamePlay/Quest/QuestNetWorkHandler"));
        }

        function saveManager() {
            return unwrap(tryRequire("Manager/TsDataSaveManager"));
        }

        function battleJsType() {
            return unwrap(tryRequire("GamePlay/Battle/BattleJs"));
        }

        function miscData() {
            var module = tryRequire("Misc");
            return module && (module.Misc || (module.default && module.default.Misc)) || null;
        }

        function playerInstance() {
            var type = playerType();
            return type && type.Instance ? type.Instance : null;
        }

        function guideInstance() {
            var type = guideManagerType();
            return type && type.Instance ? type.Instance : null;
        }

        // ------------------------------------------------------------ facts

        function saveLoaded() {
            var DSM = saveManager();
            return !!(DSM && DSM.loaded === true);
        }

        function ownedActorCount() {
            try {
                var player = playerInstance();
                if (!player) {
                    return 0;
                }

                if (typeof player.GetOwnBaseActorCount === "function") {
                    return asInt(player.GetOwnBaseActorCount(), 0);
                }

                var dict = player.baseActorPack && player.baseActorPack.dict;
                return dict ? Object.keys(dict).length : 0;
            } catch (error) {
                recordDiagnosticError(error);
                return 0;
            }
        }

        function hasCharacter() {
            return ownedActorCount() > 0;
        }

        function guideNewbie() {
            try {
                var guide = guideInstance();
                return guide && typeof guide.GetGuideProgByIndex === "function"
                    ? asInt(guide.GetGuideProgByIndex(TUTORIAL_KEY), 0)
                    : 0;
            } catch (error) {
                recordDiagnosticError(error);
                return 0;
            }
        }

        function normalTryTimes() {
            try {
                var player = playerInstance();
                if (!player || typeof player.GetBreedDungeonRecord !== "function") {
                    return 0;
                }

                var record = player.GetBreedDungeonRecord();
                return record ? asInt(record.normal_try_times, 0) : 0;
            } catch (error) {
                recordDiagnosticError(error);
                return 0;
            }
        }

        function tutorialBattleActive() {
            try {
                var battleJs = battleJsType();
                var instance = battleJs && battleJs.Instance;
                return !!instance && instance.BattleClassName === "BattleTutorial";
            } catch (error) {
                recordDiagnosticError(error);
                return false;
            }
        }

        function newbieTutorialFlag() {
            try {
                var U = util();
                if (!U || typeof U.GetPlayerData !== "function") {
                    return false;
                }

                var value = U.GetPlayerData("NewbieTutorial");
                if (typeof value === "boolean") {
                    return value;
                }
                if (typeof value === "string") {
                    return value.toLowerCase() === "true";
                }
                return !!value;
            } catch (error) {
                recordDiagnosticError(error);
                return false;
            }
        }

        function questDataReady() {
            try {
                var binding = tryRequire("DataBinding");
                var DB = binding && binding.DB;
                var quest = DB && DB.Quest;
                var data = quest && quest.QuestData;
                return !!(data && data.FinishedList);
            } catch (error) {
                return false;
            }
        }

        function lockStatus() {
            var result = { parts: [], plot: false, heat: true };

            // GuideUtils.GetGuideLockStatus reads DB.Quest.QuestData.FinishedList.
            // That table is absent before login and can be transiently null while a
            // save is still being rebuilt after a scene transition. Return neutral
            // defaults instead of recording a false diagnostic error.
            if (!state.loginSeen || !saveLoaded() || !questDataReady()) {
                return result;
            }

            try {
                var guideUtils = guideUtilsType();
                if (!guideUtils || typeof guideUtils.GetGuideLockStatus !== "function") {
                    return result;
                }

                var status = guideUtils.GetGuideLockStatus();
                if (status) {
                    result.parts = Array.isArray(status.LockParts) ? status.LockParts.slice(0) : [];
                    result.plot = !!status.LockPlotFragment;
                    result.heat = !!status.LockHeat;
                }
            } catch (error) {
                // A scene transition can clear QuestData between the guard and the
                // native call; that is a transient, not a feature error.
                if (questDataReady()) {
                    recordDiagnosticError(error);
                }
            }

            return result;
        }

        function modeName(value) {
            var P = pbdef();
            if (P && P.EBreedDungeonMode && P.EBreedDungeonMode[value]) {
                return P.EBreedDungeonMode[value];
            }
            return String(value);
        }

        function questStateName(value) {
            var P = pbdef();
            if (P && P.EQuestState && P.EQuestState[value]) {
                return P.EQuestState[value];
            }
            return String(value);
        }

        function availableModes() {
            try {
                var player = playerInstance();
                if (!player || typeof player.GetDungeonAvailableMode !== "function") {
                    return [];
                }

                var modes = player.GetDungeonAvailableMode();
                if (!modes || typeof modes.length !== "number") {
                    return [];
                }

                var names = [];
                for (var index = 0; index < modes.length; index++) {
                    names.push(modeName(modes[index]));
                }
                return names;
            } catch (error) {
                recordDiagnosticError(error);
                return [];
            }
        }

        function currentModeName() {
            try {
                var player = playerInstance();
                if (!player || typeof player.GetDungeonMode !== "function") {
                    return "";
                }
                return modeName(player.GetDungeonMode());
            } catch (error) {
                recordDiagnosticError(error);
                return "";
            }
        }

        function questState(id) {
            try {
                var quests = questModel();
                if (!quests || typeof quests.GetQuestState !== "function") {
                    return "";
                }
                return questStateName(quests.GetQuestState(id));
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

        function itemCount(itemId) {
            try {
                var player = playerInstance();
                return player && typeof player.GetItemCount === "function"
                    ? asInt(player.GetItemCount(itemId), 0)
                    : 0;
            } catch (error) {
                recordDiagnosticError(error);
                return 0;
            }
        }

        function elevatorRequireTask() {
            try {
                var misc = miscData();
                return misc && misc.lobbySceneMisc && typeof misc.lobbySceneMisc.elevator2fRequireTask === "string"
                    ? misc.lobbySceneMisc.elevator2fRequireTask
                    : "";
            } catch (error) {
                recordDiagnosticError(error);
                return "";
            }
        }

        function totalBreedTimes() {
            try {
                if (originalTotalBreedTimes) {
                    return asInt(originalTotalBreedTimes.call(guideUtilsType()), 0);
                }

                var guideUtils = guideUtilsType();
                if (guideUtils && typeof guideUtils.GetTotalBreedTimes === "function") {
                    return asInt(guideUtils.GetTotalBreedTimes(), 0);
                }
                return state.realBreedTimes;
            } catch (error) {
                recordDiagnosticError(error);
                return state.realBreedTimes;
            }
        }

        function gatherFacts() {
            return {
                enabled: state.armed,
                saveLoaded: saveLoaded(),
                loginSeen: state.loginSeen,
                tutorialBattleActive: tutorialBattleActive(),
                guideNewbie: guideNewbie(),
                normalTryTimes: normalTryTimes(),
                ownedActorCount: ownedActorCount(),
                lobbyApplied: state.lobbyApplied
            };
        }

        // ------------------------------------------------------------ policy

        // Fail-safe mirror of Bootstrap/ApBootstrapPolicy. The injected bridge is the
        // authority; this only runs when it cannot be reached.
        function decideLocally(facts) {
            if (!facts.enabled) {
                return local(false, false, false, false, "disabled",
                    "Archipelago is inactive; the vanilla save is not touched");
            }

            if (!facts.saveLoaded) {
                return local(false, false, false, false, "wait-for-save",
                    "the save is not loaded");
            }

            var blockPrep = facts.ownedActorCount <= 0;

            if (facts.tutorialBattleActive) {
                return local(false, true, false, blockPrep, "late-tutorial",
                    "the tutorial battle is already active; skip it and re-run the lobby "
                    + "bootstrap after the next login");
            }

            if (!facts.loginSeen) {
                return local(false, false, false, blockPrep, "wait-for-login",
                    "GetStatusFromServer has not produced the guide progress map yet");
            }

            var skipTutorial = facts.guideNewbie < 1;
            var openLobby = facts.normalTryTimes === 0 && !facts.lobbyApplied;

            if (skipTutorial && openLobby) {
                return local(true, false, true, blockPrep, "tutorial+lobby",
                    "fresh save: complete the tutorial and open the lobby story chain");
            }
            if (skipTutorial) {
                return local(true, false, false, blockPrep, "tutorial",
                    "GuideNewbie is not complete");
            }
            if (openLobby) {
                return local(false, false, true, blockPrep, "lobby",
                    "fresh save: open the lobby story chain");
            }
            if (blockPrep) {
                return local(false, false, false, true, "prep-blocked",
                    "no base actor is owned; the slot_data starting character has not been granted");
            }

            return local(false, false, false, false, "ready",
                "the bootstrap state is already valid");
        }

        function local(skipTutorial, skipActiveBattle, openLobby, blockPrep, decision, reason) {
            return {
                ok: true,
                decision: decision,
                skipTutorial: skipTutorial,
                skipActiveBattle: skipActiveBattle,
                openLobby: openLobby,
                blockPrep: blockPrep,
                reason: reason
            };
        }

        function evaluate(facts) {
            var target = bridge();
            if (target && typeof target.BootstrapPolicy === "function") {
                try {
                    var parsed = JSON.parse(target.BootstrapPolicy(JSON.stringify(facts)));
                    if (parsed && parsed.ok === true
                        && typeof parsed.skipTutorial === "boolean"
                        && typeof parsed.openLobby === "boolean") {
                        return parsed;
                    }

                    if (parsed && parsed.ok === false && !state.policyFallbackLogged) {
                        state.policyFallbackLogged = true;
                        log("warn", "C# bootstrap policy rejected the request; using the local "
                            + "fail-safe rule: " + (parsed.reason || "unknown"));
                    }
                } catch (error) {
                    if (!state.policyFallbackLogged) {
                        state.policyFallbackLogged = true;
                        recordError("bootstrap.policy", error);
                        log("warn", "C# bootstrap policy unavailable; using the local fail-safe rule");
                    }
                }
            } else if (!state.policyFallbackLogged) {
                state.policyFallbackLogged = true;
                log("warn", "C# bootstrap policy bridge unavailable; using the local fail-safe rule");
            }

            return decideLocally(facts);
        }

        // ------------------------------------------------------------ patches

        function installPatches() {
            try {
                return installPatchesImpl();
            } catch (error) {
                state.patched = false;
                recordError("bootstrap.patches", error);
                return false;
            }
        }

        function installPatchesImpl() {
            var GM = guideManagerType();
            var U = util();
            var GU = guideUtilsType();
            var P = pbdef();

            if (!GM || !GM.prototype || typeof GM.prototype.GetStatusFromServer !== "function"
                || !U || !GU || !P) {
                state.patched = false;
                return false;
            }

            if (!GM.prototype.GetStatusFromServer.__bbeeBootstrapWrapper) {
                var originalStatus = GM.prototype.GetStatusFromServer;
                var wrappedStatus = async function () {
                    // Never alter or swallow the original result/error: the login gate
                    // depends on the resolved value and the game handles a rejection.
                    var result = await originalStatus.apply(this, arguments);
                    try {
                        await onLoginSeam(this);
                    } catch (error) {
                        recordError("bootstrap.login", error);
                    }
                    return result;
                };
                wrappedStatus.__bbeeBootstrapWrapper = true;
                GM.prototype.GetStatusFromServer = wrappedStatus;
                state.tutorialPatched = true;
            } else {
                state.tutorialPatched = true;
            }

            if (typeof GU.GetTotalBreedTimes === "function"
                && !GU.GetTotalBreedTimes.__bbeeBootstrapWrapper) {
                var originalBreedTimes = GU.GetTotalBreedTimes;
                originalTotalBreedTimes = originalBreedTimes;
                var wrappedBreedTimes = function () {
                    var value = asInt(originalBreedTimes.apply(this, arguments), 0);
                    state.realBreedTimes = value;
                    return state.armed ? Math.max(1, value) : value;
                };
                wrappedBreedTimes.__bbeeBootstrapWrapper = true;
                GU.GetTotalBreedTimes = wrappedBreedTimes;
            }
            state.pedestalPatched = !!(GU.GetTotalBreedTimes
                && GU.GetTotalBreedTimes.__bbeeBootstrapWrapper);

            var BLL = battleLobbyLockType();
            if (BLL && BLL.prototype && typeof BLL.prototype.RefreshStage === "function"
                && !BLL.prototype.RefreshStage.__bbeeBootstrapWrapper) {
                var originalRefresh = BLL.prototype.RefreshStage;
                var wrappedRefresh = function () {
                    var result = originalRefresh.apply(this, arguments);
                    if (state.armed) {
                        try {
                            forcePedestal(this && this.Owner);
                        } catch (error) {
                            recordError("bootstrap.pedestal", error);
                        }
                    }
                    return result;
                };
                wrappedRefresh.__bbeeBootstrapWrapper = true;
                BLL.prototype.RefreshStage = wrappedRefresh;
            }
            state.lobbyLockPatched = !!(BLL && BLL.prototype && BLL.prototype.RefreshStage
                && BLL.prototype.RefreshStage.__bbeeBootstrapWrapper);

            state.prepPatched = installPrepGuard();
            state.patched = state.tutorialPatched && state.pedestalPatched;

            return state.patched;
        }

        function forcePedestal(owner) {
            var battle = owner && owner.Battle;
            var map = battle && battle.MapMgr;
            if (!map || typeof map.FindMapElementByName !== "function") {
                return false;
            }

            var U = util();
            var csharp = tryRequire("csharp");
            var interactableType = csharp && csharp.GamePlay && csharp.GamePlay.InteractableObj;

            var pedestal = map.FindMapElementByName("IModeSelect");
            if (pedestal && U && typeof U.GetComponent === "function" && interactableType) {
                var interactable = U.GetComponent(pedestal.transform, interactableType);
                if (interactable) {
                    interactable.enabled = true;
                }
            }

            var floorPlat = map.FindMapElementByName("DecorationFloorPlat");
            if (floorPlat && floorPlat.gameObject) {
                floorPlat.gameObject.SetActive(true);
            }

            state.pedestalForced += 1;
            return true;
        }

        function installPrepGuard() {
            var MEP = moduleEnterPrepareType();
            if (!MEP || !MEP.prototype) {
                return false;
            }

            var names = ["BreedPrepareEndRun", "BreedPrepareStartRun"];
            for (var index = 0; index < names.length; index++) {
                wrapPrepMethod(MEP.prototype, names[index]);
            }

            return typeof MEP.prototype.BreedPrepareEndRun === "function"
                && !!MEP.prototype.BreedPrepareEndRun.__bbeeBootstrapWrapper;
        }

        function wrapPrepMethod(proto, name) {
            if (typeof proto[name] !== "function" || proto[name].__bbeeBootstrapWrapper) {
                return;
            }

            var original = proto[name];
            var wrapped = async function () {
                if (state.armed && !hasCharacter()) {
                    state.prepBlocked += 1;
                    log("warn", "prep room entry blocked (" + name
                        + "): no base actor is owned; waiting for the #75 starting-character grant");
                    return;
                }

                return original.apply(this, arguments);
            };
            wrapped.__bbeeBootstrapWrapper = true;
            proto[name] = wrapped;
        }

        // ------------------------------------------------------------ bootstrap actions

        function syncSaveState() {
            try {
                var lifecycle = runtime && runtime.lifecycle;
                if (!lifecycle) {
                    return;
                }

                var key = String(lifecycle.loads || 0) + "|" + String(lifecycle.slot || "");
                if (state.sessionKey === key) {
                    return;
                }

                // The login flags belong to one save load. The runtime owns LoadData, so
                // compare its counter instead of patching LoadData again.
                state.sessionKey = key;
                state.loginSeen = false;
                state.tutorialSkipped = false;
                state.lobbyApplied = false;
                state.questRefreshPending = false;
                state.savePending = false;
                state.busy = false;
                state.lastDecision = null;
            } catch (error) {
                recordError("bootstrap.session", error);
            }
        }

        async function onLoginSeam(guide) {
            syncSaveState();
            state.loginSeen = true;

            if (!state.armed) {
                return;
            }

            installPatches();
            await runBootstrap("login");
        }

        async function runBootstrap(source) {
            // The login seam waits for any post-login ensure pass already running so the
            // story write is never skipped by a busy flag.
            while (runPromise) {
                try {
                    await runPromise;
                } catch (ignored) {
                }
            }

            var current = execute(source);
            runPromise = current;
            state.busy = true;
            try {
                return await current;
            } finally {
                state.busy = false;
                runPromise = null;
            }
        }

        async function execute(source) {
            syncSaveState();

            if (!state.armed) {
                return result("disabled", false, false, false, false, false,
                    "Archipelago is inactive");
            }

            if (!saveLoaded()) {
                return result("wait-for-save", false, false, false, false, false,
                    "the save is not loaded");
            }

            installPatches();

            var facts = gatherFacts();
            var decision = evaluate(facts);
            state.lastDecision = {
                source: source,
                decision: String(decision.decision || "unknown"),
                reason: String(decision.reason || ""),
                skipTutorial: !!decision.skipTutorial,
                skipActiveBattle: !!decision.skipActiveBattle,
                openLobby: !!decision.openLobby,
                blockPrep: !!decision.blockPrep,
                at: Date.now()
            };

            var skipped = false;
            var skippedBattle = false;
            var opened = false;

            if (decision.skipActiveBattle) {
                skippedBattle = await skipActiveBattle(source);
            } else {
                if (decision.skipTutorial) {
                    skipped = await skipTutorial(source);
                }
                if (decision.openLobby) {
                    opened = await writeLobby(source);
                }
            }

            var modes = state.loginSeen ? ensureModes() : { changed: false };
            if (modes.changed) {
                state.savePending = true;
            }

            var saved = false;
            if (state.savePending) {
                saved = trySave(source);
            }

            state.lastAction = decision.decision
                + (skipped ? " skipped" : "")
                + (skippedBattle ? " late-skip" : "")
                + (opened ? " lobby" : "")
                + (modes.changed ? " modes" : "")
                + (saved ? " saved" : "");

            return result(
                String(decision.decision || "unknown"),
                skipped,
                skippedBattle,
                opened,
                !!decision.blockPrep,
                saved,
                String(decision.reason || ""));
        }

        function result(decision, skippedTutorial, skippedBattle, openedLobby, blockPrep, saved, reason) {
            return {
                ok: true,
                decision: decision,
                skippedTutorial: !!skippedTutorial,
                skippedBattle: !!skippedBattle,
                openedLobby: !!openedLobby,
                blockPrep: !!blockPrep,
                saved: !!saved,
                reason: String(reason || "")
            };
        }

        async function skipTutorial(source) {
            var guide = guideInstance();
            var task = taskUtil();
            var U = util();
            var P = pbdef();

            if (!guide || !task || typeof task.CheckTask !== "function"
                || !U || typeof U.SetPlayerData !== "function" || !P) {
                recordError("bootstrap.tutorial", new Error("the tutorial modules are unavailable"));
                return false;
            }

            try {
                var before = guideNewbie();
                if (before >= 1) {
                    state.tutorialSkipped = true;
                    return false;
                }

                // Mirror BattleTutorial.SkipTutorial/QuitToLobby: the task check is the
                // only persistent side effect the tutorial would have granted.
                task.CheckTask(
                    P.ETaskScope.All,
                    P.ETaskType.FinishNewbieTutorial,
                    1);
                U.SetPlayerData("NewbieTutorial", true);

                // SetAndSendGuideProg posts the WHOLE CurProgs map; never post a partial
                // map or the server would replace every other guide entry.
                await guide.SetAndSendGuideProg(TUTORIAL_KEY, 1);

                var after = guideNewbie();
                state.tutorialSkipped = after >= 1;
                state.savePending = true;
                if (state.tutorialSkipped) {
                    state.tutorialSkips += 1;
                }

                log("info", "tutorial marked complete before=" + before + " after=" + after
                    + " source=" + source);
                return state.tutorialSkipped;
            } catch (error) {
                recordError("bootstrap.tutorial", error);
                return false;
            }
        }

        async function skipActiveBattle(source) {
            var battleJs = battleJsType();
            var instance = battleJs && battleJs.Instance;
            if (!instance || instance.BattleClassName !== "BattleTutorial"
                || typeof instance.SkipTutorial !== "function") {
                return false;
            }

            try {
                state.lateSkips += 1;
                log("info", "tutorial battle is already active; calling SkipTutorial source=" + source);
                await instance.SkipTutorial();
                state.tutorialSkipped = true;
                state.savePending = true;
                log("info", "tutorial battle skipped; the lobby bootstrap may need one restart");
                return true;
            } catch (error) {
                recordError("bootstrap.lateTutorial", error);
                return false;
            }
        }

        async function writeLobby(source) {
            if (state.lobbyApplied) {
                return false;
            }

            if (normalTryTimes() !== 0) {
                state.lobbyApplied = true;
                log("info", "lobby story write skipped: the save is not fresh (normalTryTimes="
                    + normalTryTimes() + ")");
                return false;
            }

            var quests = questModel();
            var dialogue = dialogueModel();
            var P = pbdef();
            if (!quests || !dialogue || !P || !P.EQuestState) {
                recordError("bootstrap.lobby", new Error("the quest/dialogue model is unavailable"));
                return false;
            }

            try {
                var map = quests.Quests;
                var changed = [];
                var index;

                // The main chain is written in order. Every entry is Reward before the
                // next one is touched, so CheckQuestStatus on the next login never
                // force-finishes/hands-in an earlier quest (which would grant 4001).
                for (index = 0; index < QUEST_CHAIN.length; index++) {
                    var questId = QUEST_CHAIN[index];
                    var quest = map[questId];
                    if (!quest) {
                        quest = quests.createQuest(questId);
                        changed.push(questId + ":create");
                    }

                    if (quest && quest.state !== P.EQuestState.Reward) {
                        quest.state = P.EQuestState.Reward;
                        quest.needFinishPrompt = false;
                        changed.push(questId);
                    }
                }

                // The elevator/F02R row is driven by quest 8; 2000 completes the
                // owner-validated side chain from discovery 19 §5.5.
                var side = map[SIDE_QUEST];
                if (!side) {
                    side = quests.createQuest(SIDE_QUEST);
                    changed.push(SIDE_QUEST + ":create");
                }
                if (side && side.state !== P.EQuestState.Reward) {
                    side.state = P.EQuestState.Reward;
                    side.needFinishPrompt = false;
                    changed.push(SIDE_QUEST);
                }

                var unlocked = typeof dialogue.dialogueUnlocked === "function"
                    && dialogue.dialogueUnlocked(DIALOGUE_ID);
                if (!unlocked && typeof dialogue.UnlockDialogue === "function") {
                    dialogue.UnlockDialogue(DIALOGUE_ID);
                    changed.push("dialogue:" + DIALOGUE_ID + ":unlock");
                }

                var entry = dialogue.plotDialogue && dialogue.plotDialogue[DIALOGUE_ID];
                if (entry && !entry.finished) {
                    entry.finished = true;
                    changed.push("dialogue:" + DIALOGUE_ID);
                }

                if (changed.length > 0) {
                    state.questRefreshPending = true;
                    state.savePending = true;
                    state.lobbyWrites += 1;
                    log("info", "lobby story opened (" + changed.join(",") + ") source=" + source);
                } else {
                    log("info", "lobby story already open; no quest/dialogue write source=" + source);
                }

                if (state.questRefreshPending) {
                    // Login.OnLoginSuccess fetched quests BEFORE this seam, so the lobby
                    // locks still see the old states until this client refresh runs.
                    await refreshQuests();
                    state.questRefreshPending = false;
                }

                state.lobbyApplied = true;
                return changed.length > 0;
            } catch (error) {
                recordError("bootstrap.lobby", error);
                return false;
            }
        }

        async function refreshQuests() {
            var handler = questNetworkHandler();
            if (!handler || typeof handler.GetQuests !== "function") {
                recordError("bootstrap.refreshQuests", new Error("QuestNetWorkHandler is unavailable"));
                return false;
            }

            await handler.GetQuests();
            return true;
        }

        // #108 mode ladder: the readiness pass must not re-add the locked modes.
        // The difficulty module owns the plan; ask it for the current ladder state.
        // Before that module is armed, fall back to the full list (2.0.0 behaviour)
        // and let its apply pass remove the locked modes.
        function wantedModes() {
            var P = pbdef();
            if (!P || !P.EBreedDungeonMode) {
                return [];
            }

            var all = [
                P.EBreedDungeonMode.Normal,
                P.EBreedDungeonMode.Master,
                P.EBreedDungeonMode.Expert
            ];
            var difficulty = typeof ap.getModule === "function"
                ? ap.getModule("difficulty")
                : null;
            if (!difficulty || typeof difficulty.state !== "function") {
                return all;
            }

            var snapshot = null;
            try {
                snapshot = difficulty.state();
            } catch (error) {
                return all;
            }
            if (!snapshot || snapshot.modeLadder !== true) {
                return all;
            }

            var start = snapshot.startMode;
            var ladder = [];
            if (start === "normal" || snapshot.normalUnlocked) {
                ladder.push(P.EBreedDungeonMode.Normal);
            }
            if (start === "advanced" || snapshot.advancedUnlocked) {
                ladder.push(P.EBreedDungeonMode.Master);
            }
            if (start === "extreme" || snapshot.extremeUnlocked) {
                ladder.push(P.EBreedDungeonMode.Expert);
            }
            return ladder;
        }

        function ensureModes() {
            var player = playerInstance();
            var P = pbdef();
            if (!player || !P || !P.EBreedDungeonMode
                || typeof player.AddDungeonAvailableMode !== "function") {
                return { changed: false };
            }

            var wanted = wantedModes();
            var changed = false;
            var current = typeof player.GetDungeonAvailableMode === "function"
                ? player.GetDungeonAvailableMode()
                : null;

            for (var index = 0; index < wanted.length; index++) {
                var mode = wanted[index];
                if (typeof mode !== "number") {
                    continue;
                }

                if (current && typeof current.indexOf === "function" && current.indexOf(mode) >= 0) {
                    continue;
                }

                player.AddDungeonAvailableMode(mode);
                changed = true;
            }

            if (changed) {
                state.modesAdded += 1;
                log("info", "available dungeon modes completed: " + availableModes().join(","));
            }

            return { changed: changed };
        }

        function modesMissing() {
            var player = playerInstance();
            var P = pbdef();
            if (!player || !P || !P.EBreedDungeonMode
                || typeof player.GetDungeonAvailableMode !== "function") {
                return false;
            }

            var current = player.GetDungeonAvailableMode() || [];
            if (typeof current.indexOf !== "function") {
                return false;
            }
            var wanted = wantedModes();
            for (var index = 0; index < wanted.length; index++) {
                if (typeof wanted[index] === "number" && current.indexOf(wanted[index]) < 0) {
                    return true;
                }
            }

            return false;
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
                log("info", "bootstrap batch saved source=" + source);
                return true;
            } catch (error) {
                state.savePending = true;
                recordError("bootstrap.save", error);
                return false;
            }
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

            var patched = installPatches();

            return {
                ok: true,
                armed: state.armed,
                patched: patched,
                patchParts: patchParts(),
                plan: state.plan
            };
        }

        function ensure() {
            syncSaveState();

            if (!state.armed) {
                return {
                    ok: true,
                    decision: "disabled",
                    started: false,
                    skipTutorial: false,
                    skipActiveBattle: false,
                    openLobby: false,
                    blockPrep: false,
                    savePending: false,
                    reason: "Archipelago is inactive"
                };
            }

            if (!saveLoaded()) {
                return {
                    ok: true,
                    decision: "wait-for-save",
                    started: false,
                    skipTutorial: false,
                    skipActiveBattle: false,
                    openLobby: false,
                    blockPrep: false,
                    savePending: false,
                    reason: "the save is not loaded"
                };
            }

            installPatches();

            if (state.busy) {
                return {
                    ok: true,
                    decision: "busy",
                    started: false,
                    skipTutorial: false,
                    skipActiveBattle: false,
                    openLobby: false,
                    blockPrep: false,
                    savePending: state.savePending,
                    reason: "a bootstrap pass is already running"
                };
            }

            var facts = gatherFacts();
            var decision = evaluate(facts);
            var needs = !!decision.skipTutorial || !!decision.skipActiveBattle
                || !!decision.openLobby || state.savePending
                || state.questRefreshPending
                || (facts.loginSeen && modesMissing());

            if (needs) {
                runBootstrap("ensure").catch(function (error) {
                    recordError("bootstrap.ensure", error);
                });
            }

            return {
                ok: true,
                decision: String(decision.decision || "unknown"),
                started: needs,
                skipTutorial: !!decision.skipTutorial,
                skipActiveBattle: !!decision.skipActiveBattle,
                openLobby: !!decision.openLobby,
                blockPrep: !!decision.blockPrep,
                savePending: state.savePending,
                reason: String(decision.reason || "")
            };
        }

        function patchParts() {
            var parts = [];
            if (state.tutorialPatched) {
                parts.push("tutorial");
            }
            if (state.pedestalPatched) {
                parts.push("pedestal");
            }
            if (state.lobbyLockPatched) {
                parts.push("lobbyLock");
            }
            if (state.prepPatched) {
                parts.push("prep");
            }
            return parts.length > 0 ? parts.join(",") : "none";
        }

        function snapshot() {
            syncSaveState();
            installPatches();

            var locks = lockStatus();
            var decision = state.lastDecision;

            return {
                ok: true,
                version: state.version,
                armed: state.armed,
                patched: state.patched,
                patchParts: patchParts(),
                tutorialPatched: state.tutorialPatched,
                pedestalPatched: state.pedestalPatched,
                lobbyLockPatched: state.lobbyLockPatched,
                prepPatched: state.prepPatched,
                loginSeen: state.loginSeen,
                tutorialSkipped: state.tutorialSkipped,
                lobbyApplied: state.lobbyApplied,
                questRefreshPending: state.questRefreshPending,
                busy: state.busy,
                savePending: state.savePending,
                prepBlocked: state.prepBlocked,
                lateSkips: state.lateSkips,
                tutorialSkips: state.tutorialSkips,
                lobbyWrites: state.lobbyWrites,
                modesAdded: state.modesAdded,
                saves: state.saves,
                pedestalForced: state.pedestalForced,
                policyFallback: state.policyFallbackLogged,
                plan: state.plan,
                sessionKey: state.sessionKey,
                saveLoaded: saveLoaded(),
                tutorialBattleActive: tutorialBattleActive(),
                guideNewbie: guideNewbie(),
                newbieTutorial: newbieTutorialFlag(),
                ownedActors: ownedActorCount(),
                stdTryTimes: normalTryTimes(),
                heatLevel: heatLevel(),
                modes: availableModes(),
                currentMode: currentModeName(),
                lockParts: locks.parts,
                lockPlotFragment: locks.plot,
                lockHeat: locks.heat,
                elevatorRequire: elevatorRequireTask(),
                quest8: questState(8),
                totalBreedTimes: totalBreedTimes(),
                item4001: itemCount(4001),
                lastDecision: decision,
                lastAction: state.lastAction,
                errors: state.errors,
                diagnosticErrors: state.diagnosticErrors,
                lastError: state.lastError
            };
        }

        // Install as early as possible. An unavailable game module is retried on every
        // arm/snapshot/ensure call; the C# service keeps the plan armed until patched.
        try {
            installPatches();
        } catch (error) {
            recordError("bootstrap.install", error);
        }

        return {
            arm: arm,
            ensure: ensure,
            state: snapshot
        };
    });
})(globalThis.bbee && globalThis.bbee.ap);
