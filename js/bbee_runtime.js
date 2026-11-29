// @version 4
// bbee_runtime.js — Archipelago runtime for BlazBlue Entropy Effect.
//
// Installed once per Puerts environment by Runtime/ApJsBridge.cs. This file owns:
//   * the per-env namespace and feature-module registry (bbee.ap.*),
//   * the TsDataSaveManager.LoadData/UnloadData lifecycle wrappers,
//   * the JSON request/response host used by C# (Eval<string>),
//   * the individual-Breed run snapshot (BattleBreedRun.SilentInstance),
//   * the native UI bridge (WindowUtil toasts/dialogs, #88).
//
// No game override is embedded in C#. Feature modules (#72+) register themselves
// through bbee.ap.register(name, installer) and never patch game code from C#.
//
// The C# wrapper evaluates this file inside:
//   (function (require) { try { <this file> } catch (e) { ... } })(typeof require === "function" ? require : null)
// so a top-level `return` is the install result consumed by ApJsBridge.

"use strict";

var RUNTIME_VERSION = "4";
var SCHEMA_VERSION = "1";
var MAX_OUTBOX = 256;
var MAX_ERRORS = 25;

if (typeof require !== "function") {
    return JSON.stringify({ ok: false, reason: "no-require" });
}

var envId = typeof globalThis.__bbee_ap_env_id === "number" ? globalThis.__bbee_ap_env_id : -1;

// ---------------------------------------------------------------------------
// Helpers
// ---------------------------------------------------------------------------

function tryRequire(name) {
    try {
        return require(name);
    } catch (error) {
        return null;
    }
}

function unwrapDefault(module) {
    return module && module.default ? module.default : module;
}

function errorText(error) {
    try {
        if (!error) {
            return "unknown";
        }
        return String(error.stack || error.message || error);
    } catch (ignored) {
        return "unknown";
    }
}

function asInt(value, fallback) {
    return typeof value === "number" && isFinite(value) ? value | 0 : fallback;
}

// ---------------------------------------------------------------------------
// Existing installation: reuse the same namespace so JS wrappers installed by an
// earlier host keep a live target, and re-bind only the C# wake-up path.
// ---------------------------------------------------------------------------

var existing = globalThis.__bbee_ap;
if (existing && existing.runtimeVersion === RUNTIME_VERSION && typeof existing.rebind === "function") {
    try {
        existing.rebind();
        existing.notifyHost();
        return existing.healthJson(true);
    } catch (error) {
        try {
            console.warn("[AP-JS] reusing the existing runtime failed:", errorText(error));
        } catch (ignored) {
        }
    }
}

// ---------------------------------------------------------------------------
// Runtime state
// ---------------------------------------------------------------------------

var runtime = {
    runtimeVersion: RUNTIME_VERSION,
    schemaVersion: SCHEMA_VERSION,
    env: envId,
    installedAt: Date.now(),
    modules: Object.create(null),
    moduleOrder: [],
    outbox: [],
    errors: [],
    itemRefreshHooks: [],
    lifecycle: {
        loaded: false,
        isNew: null,
        slot: "",
        loads: 0,
        unloads: 0,
        lateInstall: false
    }
};

var lifecycleWrapped = false;
var bridge = null;
var bridgeFailedAt = 0;
var errorTimes = Object.create(null);

globalThis.__bbee_ap = runtime;
globalThis.bbee = globalThis.bbee || {};
globalThis.bbee.ap = runtime;

function recordError(where, error) {
    var entry = {
        where: String(where || "unknown"),
        error: errorText(error),
        at: Date.now()
    };

    runtime.errors.push(entry);
    if (runtime.errors.length > MAX_ERRORS) {
        runtime.errors.splice(0, runtime.errors.length - MAX_ERRORS);
    }

    // gate.snapshot runs once per second; an unavailable module must not flood the
    // C# event bus and the log with the same failure.
    var key = entry.where;
    var now = Date.now();
    var last = errorTimes[key] || 0;
    if (now - last < 10000) {
        return;
    }
    errorTimes[key] = now;

    try {
        console.error("[AP-JS] " + entry.where + ": " + entry.error);
    } catch (ignored) {
    }

    runtime.push("Error", entry.where + ": " + entry.error, "js-error:" + entry.where, null);
}

function resolveBridge() {
    if (bridge) {
        return bridge;
    }

    var now = Date.now();
    if (bridgeFailedAt && now - bridgeFailedAt < 5000) {
        return null;
    }

    try {
        var csharp = tryRequire("csharp");
        var namespace = csharp && csharp.BbEeArchipelagoMod;
        var type = namespace && namespace.Runtime && namespace.Runtime.ApJsBridgeResult;
        if (type) {
            bridge = type;
            bridgeFailedAt = 0;
            return bridge;
        }
    } catch (error) {
        // The injected type may not be visible yet; the 1 Hz outbox drain covers it.
    }

    bridgeFailedAt = now;
    return null;
}

// ---------------------------------------------------------------------------
// Native UI bridge (#88): WindowUtil toasts/dialogs.
// ---------------------------------------------------------------------------

var uiBridge = null;
var uiBridgeFailedAt = 0;

function resolveUiBridge() {
    if (uiBridge) {
        return uiBridge;
    }

    var now = Date.now();
    if (uiBridgeFailedAt && now - uiBridgeFailedAt < 5000) {
        return null;
    }

    try {
        var csharp = tryRequire("csharp");
        var root = csharp && csharp.BbEeArchipelagoMod;
        var type = root && root.UI && root.UI.ApUiBridgeResult;
        if (type) {
            uiBridge = type;
            uiBridgeFailedAt = 0;
            return uiBridge;
        }
    } catch (error) {
        // The injected type may not be visible yet; C# times the dialog out.
    }

    uiBridgeFailedAt = now;
    return null;
}

function uiToast(args) {
    var WU = unwrapDefault(tryRequire("Core/WindowUtil"));
    if (!WU || typeof WU.QueueMessages !== "function") {
        return { ok: false, reason: "no-window-util" };
    }

    var text = String((args && args.text) || "");
    if (!text) {
        return { ok: false, reason: "empty-text" };
    }

    var duration = typeof (args && args.duration) === "number" && isFinite(args.duration)
        ? args.duration
        : 2;
    if (duration < 1) {
        duration = 1;
    }
    if (duration > 10) {
        duration = 10;
    }

    try {
        WU.QueueMessages(text, duration, !!(args && args.force));
        return { ok: true };
    } catch (error) {
        recordError("ui.toast", error);
        return { ok: false, reason: "toast-failed", error: errorText(error) };
    }
}

var pendingDialogs = Object.create(null);

function normalizeDialogResult(value) {
    if (typeof value === "boolean") {
        return value;
    }
    if (typeof value === "number") {
        return value !== 0;
    }
    var text = String(value == null ? "" : value).toUpperCase();
    return text !== "NO"
        && text !== "CANCEL"
        && text !== "CLOSE"
        && text !== "FALSE"
        && text !== "0";
}

function uiDialogPoll(args) {
    var requestId = String((args && args.requestId) || "");
    var entry = requestId ? pendingDialogs[requestId] : null;
    if (!entry) {
        // The dedicated bridge may have already delivered this result; C# keeps
        // waiting for its queued callback instead of treating this as a decline.
        return { ok: true, settled: false, reason: "not-pending" };
    }

    if (entry.settled) {
        return { ok: true, settled: true, accepted: !!entry.accepted };
    }

    var value = entry.box ? entry.box.windowResult : null;
    if (value !== null && value !== undefined) {
        entry.finish(normalizeDialogResult(value));
        return { ok: true, settled: true, accepted: !!entry.accepted };
    }

    // The native callback is unreliable in this build and Puerts timers may not
    // tick, so C# polls this method. Only conclude "closed" after a short grace and
    // several consecutive missing polls.
    if (Date.now() - entry.createdAt >= 2000) {
        try {
            var UIUtil = unwrapDefault(tryRequire("Core/UIUtil"));
            var DialogBox = unwrapDefault(tryRequire("Window/DialogBox"));
            var open = !!(UIUtil && DialogBox && UIUtil.FindWindow(DialogBox));
            if (!open) {
                entry.missing += 1;
                if (entry.missing >= 3) {
                    entry.finish(!entry.yesNo);
                    return {
                        ok: true,
                        settled: true,
                        accepted: !!entry.accepted,
                        reason: "closed"
                    };
                }
            } else {
                entry.missing = 0;
            }
        } catch (error) {
            recordError("ui.dialog.pollState", error);
        }
    }

    return { ok: true, settled: false };
}

function uiDialog(args) {
    var UIUtil = unwrapDefault(tryRequire("Core/UIUtil"));
    var DialogBox = unwrapDefault(tryRequire("Window/DialogBox"));
    var pbdef = unwrapDefault(tryRequire("Gen/pbdef"));

    if (!UIUtil || !DialogBox || !pbdef || !pbdef.DialogType) {
        return { ok: false, reason: "no-window-util" };
    }

    var text = String((args && args.text) || "");
    var requestId = String((args && args.requestId) || "");
    if (!text || !requestId) {
        return { ok: false, reason: "missing-argument" };
    }

    var now = Date.now();
    for (var oldKey in pendingDialogs) {
        if (now - pendingDialogs[oldKey].createdAt > 300000) {
            delete pendingDialogs[oldKey];
        }
    }

    var yesNo = !!(args && args.yesNo);
    var entry = {
        requestId: requestId,
        yesNo: yesNo,
        box: null,
        settled: false,
        accepted: false,
        missing: 0,
        createdAt: now,
        finish: null
    };

    var timer = null;

    function finish(ok) {
        if (entry.settled) {
            return;
        }

        entry.settled = true;
        entry.accepted = !!ok;

        if (timer !== null) {
            clearInterval(timer);
            timer = null;
        }

        // Best-effort bridge delivery; the C# `ui.dialogPoll` path is the primary
        // result channel, so a missing/invisible injected type is not fatal.
        var target = resolveUiBridge();
        try {
            if (target && typeof target.DialogResult === "function") {
                target.DialogResult(requestId, entry.accepted);
                return;
            }

            var fallback = resolveBridge();
            if (fallback && typeof fallback.DialogResult === "function") {
                fallback.DialogResult(requestId, entry.accepted);
                return;
            }

            if (fallback && typeof fallback.Log === "function") {
                fallback.Log("warn", "dialog result bridge unavailable; " + requestId);
            }
        } catch (error) {
            recordError("ui.dialog.result", error);
        }
    }

    entry.finish = finish;

    try {
        // Do not stack a second DialogBox: the game only allows one.
        var box = UIUtil.FindWindow(DialogBox);
        if (box) {
            return { ok: false, reason: "dialog-box-busy" };
        }

        box = UIUtil.AcquireWindow(DialogBox);
        if (!box) {
            return { ok: false, reason: "dialog-box-acquire-failed" };
        }

        entry.box = box;
        pendingDialogs[requestId] = entry;

        // The window keeps the last result; reset it so a close path that does not
        // call SetWindowResult cannot report a stale answer from a previous dialog.
        box.windowResult = null;

        var mode = yesNo ? pbdef.DialogType.YesNo : pbdef.DialogType.Confirm;
        box.Show(
            mode,
            text,
            function (result) {
                finish(normalizeDialogResult(result));
            },
            {});

        // Secondary path: the game calls the callback after RecycleWindow, and that
        // path has been unreliable in this build. Poll the window as well; C# polls
        // `ui.dialogPoll` independently if the Puerts timer does not tick.
        var ticks = 0;
        timer = setInterval(function () {
            ticks += 1;
            try {
                if (entry.settled) {
                    return;
                }

                if (entry.box && entry.box.windowResult !== null
                    && entry.box.windowResult !== undefined) {
                    finish(normalizeDialogResult(entry.box.windowResult));
                    return;
                }

                if (ticks < 5) {
                    return;
                }

                if (UIUtil.FindWindow(DialogBox)) {
                    if (ticks > 1800) {
                        finish(false);
                    }
                    return;
                }

                finish(!yesNo);
            } catch (error) {
                recordError("ui.dialog.poll", error);
                finish(false);
            }
        }, 100);

        return { ok: true, requestId: requestId };
    } catch (error) {
        delete pendingDialogs[requestId];

        if (timer !== null) {
            clearInterval(timer);
            timer = null;
        }

        recordError("ui.dialog", error);
        return { ok: false, reason: "dialog-failed", error: errorText(error) };
    }
}

// ---------------------------------------------------------------------------
// In-process game reset (#89/#72). After login the AP client applies the
// server seed and needs the next login to read the new Ap/<seed>/ tree. The
// game already has a supported full reset used by Boss Rush: reset bindings, reload the
// account-scoped caches, invalidate the cached active slot, then
// TsGameGlobal.ForceReloadGame() -> SceneLogin + Login.StartGame().
// ---------------------------------------------------------------------------

// The title-first login only needs the account caches re-read from the new
// namespace. ForceReloadGame() is the Boss Rush full reset and can leave the
// title/update-log/start flow waiting; do not use it before the save is loaded.
function gameReloadCaches() {
    try {
        var TsConfigDataManager = unwrapDefault(tryRequire("Manager/TsConfigDataManager"));
        var ArchiveEnv = unwrapDefault(tryRequire("Archive/ArchiveEnv"));

        if (!TsConfigDataManager || !TsConfigDataManager.Instance
            || typeof TsConfigDataManager.Instance.ReloadAccountScopedCaches !== "function") {
            throw new Error("no-cache-reload-api");
        }

        TsConfigDataManager.Instance.ReloadAccountScopedCaches();

        // ActiveSlot is a JS-side cache backed by PlayerData; the cache points at
        // the old namespace until it is cleared.
        if (ArchiveEnv && typeof ArchiveEnv.InvalidateActiveSlotCache === "function") {
            ArchiveEnv.InvalidateActiveSlotCache();
        }

        return { ok: true, caches: true };
    } catch (error) {
        recordError("game.reloadCaches", error);
        throw error;
    }
}

// ---------------------------------------------------------------------------
// Item ledger (#74). The save-resident authority is
// ModelClientCustomData.customData["bbee_ap"]; C# owns the stream/prefix checks
// and calls these two methods on the Unity main thread. No socket callback ever
// reaches this code.
// ---------------------------------------------------------------------------

var ITEMS_LEDGER_KEY = "bbee_ap";

// DataBinding.js exports DB as a named export (`exports.DB = DB`); there is no
// default export. Resolving the module object directly leaves DB.ClientCustomData
// undefined and silently skips the mirror refresh (#74 POC A clobber check).
function itemsDbMirror() {
    var DataBinding = tryRequire("DataBinding");
    return DataBinding && DataBinding.DB && DataBinding.DB.ClientCustomData
        ? DataBinding.DB
        : null;
}

function itemsReadLedger() {
    var ModelManager = unwrapDefault(tryRequire("Server/Model/ModelManager"));
    var ServerModel = ModelManager && ModelManager.ServerModel;
    var mirror = itemsDbMirror() ? "ok" : "missing";

    if (!ServerModel || typeof ServerModel.LoadCustomData !== "function") {
        return { ok: false, reason: "no-model-manager", mirror: mirror };
    }

    var present = null;
    try {
        present = typeof ServerModel.HasCustomData === "function"
            ? ServerModel.HasCustomData(ITEMS_LEDGER_KEY)
            : null;
    } catch (error) {
        recordError("items.ledger.present", error);
        return {
            ok: false,
            reason: "ledger-presence-failed",
            error: errorText(error),
            mirror: mirror
        };
    }

    if (present === false) {
        return { ok: true, found: false, mirror: mirror };
    }

    try {
        var data = ServerModel.LoadCustomData(ITEMS_LEDGER_KEY);
        if (typeof data === "string") {
            try {
                data = JSON.parse(data);
            } catch (ignored) {
                return {
                    ok: true,
                    found: true,
                    ledger: null,
                    corrupt: true,
                    reason: "the saved ledger is not valid JSON",
                    mirror: mirror
                };
            }
        }

        if (!data) {
            if (present === true) {
                return {
                    ok: true,
                    found: true,
                    ledger: null,
                    corrupt: true,
                    reason: "the saved ledger is empty or unreadable",
                    mirror: mirror
                };
            }

            return { ok: true, found: false, mirror: mirror };
        }

        if (typeof data !== "object" || Array.isArray(data)) {
            return {
                ok: true,
                found: true,
                ledger: null,
                corrupt: true,
                reason: "the saved ledger is not an object",
                mirror: mirror
            };
        }

        return { ok: true, found: true, ledger: data, mirror: mirror };
    } catch (error) {
        recordError("items.ledger.read", error);
        if (present === true) {
            return {
                ok: true,
                found: true,
                ledger: null,
                corrupt: true,
                reason: "the saved ledger could not be decoded",
                error: errorText(error),
                mirror: mirror
            };
        }

        // The game could not tell us whether the key exists; retry instead of
        // misclassifying an existing save as a new one.
        return {
            ok: false,
            reason: "ledger-read-failed",
            error: errorText(error),
            mirror: mirror
        };
    }
}

function itemsRefresh() {
    var hooks = runtime.itemRefreshHooks || [];
    var applied = 0;

    for (var index = 0; index < hooks.length; index++) {
        try {
            hooks[index]();
            applied += 1;
        } catch (error) {
            recordError("items.refresh", error);
        }
    }

    return { ok: true, hooks: applied };
}

// Diagnostics-only: exercise the game's whole-object U.SetClientData path, then save.
// This is the POC A clobber probe; it must never run in normal play.
function itemsClobberProbe() {
    var DSM = unwrapDefault(tryRequire("Manager/TsDataSaveManager"));
    var Util = tryRequire("Core/Util");
    var U = Util && (Util.U || (Util.default && Util.default.U)
        || (typeof Util.SetClientData === "function" ? Util : null));

    if (!DSM || !DSM.loaded || !DSM.Instance) {
        return { ok: false, reason: "save-not-loaded" };
    }

    if (DSM.Instance._isSaving === true) {
        return { ok: false, reason: "saving" };
    }

    if (!U || typeof U.SetClientData !== "function") {
        return { ok: false, reason: "no-set-client-data" };
    }

    try {
        var value = null;
        U.SetClientData(function (data) {
            data.isPlotDropAfterFinal = !data.isPlotDropAfterFinal;
            value = data.isPlotDropAfterFinal;
        });

        DSM.Instance.ManualSave();
        return { ok: true, field: "isPlotDropAfterFinal", value: !!value };
    } catch (error) {
        recordError("items.clobberProbe", error);
        return { ok: false, reason: "probe-failed", error: errorText(error) };
    }
}

function itemsCommit(args) {
    var DSM = unwrapDefault(tryRequire("Manager/TsDataSaveManager"));
    var ModelManager = unwrapDefault(tryRequire("Server/Model/ModelManager"));
    var ServerModel = ModelManager && ModelManager.ServerModel;

    if (!DSM || !DSM.loaded) {
        return { ok: false, reason: "save-not-loaded" };
    }

    if (!DSM.Instance || typeof DSM.Instance.ManualSave !== "function") {
        return { ok: false, reason: "no-save-manager" };
    }

    if (DSM.Instance._isSaving === true) {
        return { ok: false, reason: "saving" };
    }

    if (!ServerModel || typeof ServerModel.SaveCustomData !== "function") {
        return { ok: false, reason: "no-model-manager" };
    }

    // Never write the ledger without a live DB mirror: a later U.SetClientData would
    // overwrite the model from the stale mirror and drop bbee_ap.
    var DB = itemsDbMirror();
    if (!DB) {
        return { ok: false, reason: "db-mirror-missing" };
    }

    var ClientCustomData = unwrapDefault(tryRequire("Server/Model/ClientCustomData"));
    var Model = ClientCustomData && ClientCustomData.ModelClientCustomData;
    if (!Model || !Model.Instance || typeof Model.Instance.Copy !== "function") {
        return { ok: false, reason: "no-model-copy" };
    }

    var ledger = args && args.ledger;
    if (!ledger || typeof ledger !== "object") {
        return { ok: false, reason: "missing-ledger" };
    }

    try {
        // SaveCustomData updates the serialized model but not the DB mirror. Without
        // this refresh a later U.SetClientData(whole object) can drop bbee_ap.
        ServerModel.SaveCustomData(ITEMS_LEDGER_KEY, ledger);
        DB.ClientCustomData.Value = Model.Instance.Copy();

        if (args && args.refresh) {
            try {
                itemsRefresh();
            } catch (error) {
                recordError("items.refresh", error);
            }
        }

        // One synchronous save per batch. The async autosave can snapshot a torn mix
        // of models; ManualSave uses ServerModel.Save().
        DSM.Instance.ManualSave();
        return { ok: true, mirror: "ok" };
    } catch (error) {
        recordError("items.commit", error);
        return { ok: false, reason: "commit-failed", error: errorText(error) };
    }
}

function gameReload() {
    try {
        var TsGameGlobal = unwrapDefault(tryRequire("Manager/TsGameGlobal"));
        var TsConfigDataManager = unwrapDefault(tryRequire("Manager/TsConfigDataManager"));
        var ArchiveEnv = unwrapDefault(tryRequire("Archive/ArchiveEnv"));
        var DataBinding = tryRequire("DataBinding");
        var TsDataSaveManager = unwrapDefault(tryRequire("Manager/TsDataSaveManager"));

        if (!TsGameGlobal || !TsGameGlobal.Instance
            || typeof TsGameGlobal.Instance.ForceReloadGame !== "function") {
            throw new Error("no-reload-api");
        }

        if (TsDataSaveManager && TsDataSaveManager.loaded) {
            throw new Error("save-loaded");
        }

        if (DataBinding && typeof DataBinding.ResetDataBinding === "function") {
            DataBinding.ResetDataBinding();
        }

        if (TsConfigDataManager && TsConfigDataManager.Instance
            && typeof TsConfigDataManager.Instance.ReloadAccountScopedCaches === "function") {
            TsConfigDataManager.Instance.ReloadAccountScopedCaches();
        }

        // ActiveSlot is a JS-side cache backed by PlayerData; the cache points at
        // the old namespace until it is cleared.
        if (ArchiveEnv && typeof ArchiveEnv.InvalidateActiveSlotCache === "function") {
            ArchiveEnv.InvalidateActiveSlotCache();
        }

        var promise = TsGameGlobal.Instance.ForceReloadGame();
        if (promise && typeof promise.catch === "function") {
            promise.catch(function (error) {
                recordError("game.reload", error);

                // The scene load has already started; C# must surface the restart
                // fallback instead of pretending the namespace switch is live.
                try {
                    var target = resolveUiBridge();
                    if (target && typeof target.GameReloadFailed === "function") {
                        target.GameReloadFailed(errorText(error));
                    } else if (target && typeof target.SettingsReloadFailed === "function") {
                        target.SettingsReloadFailed(errorText(error));
                    }
                } catch (ignored) {
                }
            });
        }

        return { ok: true, started: true };
    } catch (error) {
        recordError("game.reload", error);
        throw error;
    }
}

runtime.push = function (type, message, key, json) {
    var event = {
        type: String(type || "Error"),
        message: String(message || ""),
        key: key ? String(key) : "",
        json: json === undefined || json === null ? null : json
    };

    runtime.outbox.push(event);
    if (runtime.outbox.length > MAX_OUTBOX) {
        runtime.outbox.splice(0, runtime.outbox.length - MAX_OUTBOX);
    }

    runtime.notifyHost();
};

runtime.notifyHost = function () {
    var target = resolveBridge();
    if (!target || typeof target.Push !== "function") {
        return false;
    }

    try {
        target.Push("");
        return true;
    } catch (error) {
        bridge = null;
        bridgeFailedAt = Date.now();
        return false;
    }
};

function notifySaveState() {
    var payload = JSON.stringify({
        loaded: !!runtime.lifecycle.loaded,
        isNew: runtime.lifecycle.isNew,
        slot: runtime.lifecycle.slot,
        loads: runtime.lifecycle.loads,
        unloads: runtime.lifecycle.unloads
    });

    var target = resolveBridge();
    if (target && typeof target.SaveState === "function") {
        try {
            target.SaveState(payload);
            return;
        } catch (error) {
            bridge = null;
            bridgeFailedAt = Date.now();
        }
    }

    // Late fallback: the C# 1 Hz drain applies the same payload.
    runtime.push(
        runtime.lifecycle.loaded ? "SaveLoaded" : "SaveUnloaded",
        "lifecycle fallback (C# bridge unavailable)",
        "lifecycle",
        payload);
}

runtime.reportRuntime = function () {
    var target = resolveBridge();
    if (!target || typeof target.Runtime !== "function") {
        return false;
    }

    try {
        target.Runtime(runtime.healthJson(false));
        return true;
    } catch (error) {
        bridge = null;
        bridgeFailedAt = Date.now();
        return false;
    }
};

// ---------------------------------------------------------------------------
// Feature module registry (#72+)
// ---------------------------------------------------------------------------

runtime.register = function (name, installer) {
    if (!name) {
        throw new Error("a module name is required");
    }

    var module = runtime.modules[name];
    if (module) {
        // A previous installer may have thrown before marking the module installed
        // (for example a game module was not loadable yet). Re-run it instead of
        // leaving the feature permanently dead.
        if (module.installed || typeof installer !== "function") {
            return module;
        }
    } else {
        module = {
            name: String(name),
            installed: false,
            error: null,
            api: null
        };

        runtime.modules[name] = module;
        runtime.moduleOrder.push(module.name);
    }

    try {
        if (typeof installer === "function") {
            module.api = installer(runtime) || null;
        }
        module.error = null;
        module.installed = true;
    } catch (error) {
        module.error = errorText(error);
        recordError("module:" + name, error);
    }

    return module;
};

runtime.hasModule = function (name) {
    return !!runtime.modules[name] && runtime.modules[name].installed;
};

runtime.getModule = function (name) {
    var module = runtime.modules[name];
    return module && module.installed ? module.api : null;
};

// Keep a stable alias for feature files that prefer registerModule().
runtime.registerModule = runtime.register;

// #75/#80 register a post-grant mirror refresh (RC.UpdateChanges/DB) here. The
// applier calls it once per committed ledger batch, never per item.
runtime.registerItemRefresh = function (hook) {
    if (typeof hook !== "function") {
        throw new Error("an item refresh hook must be a function");
    }

    runtime.itemRefreshHooks.push(hook);
    return runtime.itemRefreshHooks.length;
};

// ---------------------------------------------------------------------------
// TsDataSaveManager lifecycle wrappers
// ---------------------------------------------------------------------------

function installLifecycleWrappers() {
    var DSM = unwrapDefault(tryRequire("Manager/TsDataSaveManager"));
    if (!DSM || !DSM.prototype) {
        return false;
    }

    if (DSM.__bbeeWrappedVersion === RUNTIME_VERSION) {
        lifecycleWrapped = true;
        return true;
    }

    if (DSM.prototype.LoadData && DSM.prototype.LoadData.__bbeeWrapper === RUNTIME_VERSION) {
        DSM.__bbeeWrappedVersion = RUNTIME_VERSION;
        lifecycleWrapped = true;
        return true;
    }

    var state = globalThis.__bbee_ap_wrappers = globalThis.__bbee_ap_wrappers || {};
    state.originals = state.originals || {};

    if (typeof state.originals.loadData !== "function" || state.originals.loadData.__bbeeWrapper) {
        state.originals.loadData = DSM.prototype.LoadData;
    }
    if (typeof state.originals.unloadData !== "function" || state.originals.unloadData.__bbeeWrapper) {
        state.originals.unloadData = DSM.prototype.UnloadData;
    }

    var wrappedLoadData = function () {
        var isNew = null;
        var slot = "";

        try {
            var strategy = unwrapDefault(tryRequire("Archive/ArchiveStrategy"));
            var archiveEnv = unwrapDefault(tryRequire("Archive/ArchiveEnv"));
            if (strategy && archiveEnv && typeof strategy.HasArchive === "function") {
                isNew = !strategy.HasArchive(archiveEnv.ActiveSlot);
                slot = String(archiveEnv.ActiveSlot);
            }
        } catch (error) {
            recordError("load.isNew", error);
        }

        var result = state.originals.loadData.apply(this, arguments);

        runtime.lifecycle.loaded = true;
        runtime.lifecycle.isNew = isNew;
        runtime.lifecycle.slot = slot;
        runtime.lifecycle.loads += 1;
        notifySaveState();

        return result;
    };
    wrappedLoadData.__bbeeWrapper = RUNTIME_VERSION;

    var wrappedUnloadData = function () {
        var result = state.originals.unloadData.apply(this, arguments);

        runtime.lifecycle.loaded = false;
        runtime.lifecycle.isNew = null;
        runtime.lifecycle.unloads += 1;
        notifySaveState();

        return result;
    };
    wrappedUnloadData.__bbeeWrapper = RUNTIME_VERSION;

    DSM.prototype.LoadData = wrappedLoadData;
    DSM.prototype.UnloadData = wrappedUnloadData;

    DSM.__bbeeWrappedVersion = RUNTIME_VERSION;
    lifecycleWrapped = true;
    return true;
}

function detectLateInstall() {
    try {
        var DSM = unwrapDefault(tryRequire("Manager/TsDataSaveManager"));
        if (DSM && DSM.loaded === true && runtime.lifecycle.loads === 0) {
            runtime.lifecycle.loaded = true;
            runtime.lifecycle.lateInstall = true;
            runtime.push(
                "Error",
                "runtime installed after the save was loaded; the load event was missed",
                "late-install",
                null);
            // The C# gate must still learn that a save is loaded so #74 can enter
            // its adoption fallback instead of waiting forever for a LoadData event.
            notifySaveState();
        }
    } catch (error) {
        recordError("lateInstall", error);
    }
}

// ---------------------------------------------------------------------------
// Individual-Breed gate (JS scope)
// ---------------------------------------------------------------------------

function gateSnapshot() {
    var snapshot = {
        env: envId,
        breedRun: false,
        breedRunBase: false,
        coopRun: false,
        teamRun: false,
        individual: false,
        actorId: 0,
        dungeonId: 0,
        phaseIndex: -1,
        phaseFinished: false,
        modeId: -1
    };

    try {
        var B = unwrapDefault(tryRequire("GamePlay/BattleBreedRun/BattleBreedRun"));
        var Base = unwrapDefault(tryRequire("GamePlay/BattleBreedRun/BattleBreedRunBase"));
        var Coop = unwrapDefault(tryRequire("GamePlay/BattleCoopBreedRun/BattleCoopBreedRun"));
        var Team = unwrapDefault(tryRequire("GamePlay/BattleTeamBreedRun/BattleTeamBreedRun"));

        var breedRun = B && B.SilentInstance ? B.SilentInstance : null;
        var breedBase = Base && Base.SilentInstance ? Base.SilentInstance : null;
        var coopRun = Coop && Coop.SilentInstance ? Coop.SilentInstance : null;
        var teamRun = Team && Team.SilentInstance ? Team.SilentInstance : null;

        snapshot.breedRun = !!breedRun;
        snapshot.breedRunBase = !!breedBase;
        snapshot.coopRun = !!coopRun;
        snapshot.teamRun = !!teamRun;
        snapshot.individual = !!breedRun && !coopRun && !teamRun;

        var run = breedRun || breedBase || null;
        if (run) {
            snapshot.actorId = asInt(run.actorId, 0);
            snapshot.dungeonId = asInt(run.dungeonId, 0);
            snapshot.modeId = asInt(run.modeId, -1);

            if (typeof run.currentPhase === "number") {
                snapshot.phaseIndex = asInt(run.currentPhase, -1);
            } else if (run.curPhaseInfo && typeof run.curPhaseInfo.phaseIndex === "number") {
                snapshot.phaseIndex = asInt(run.curPhaseInfo.phaseIndex, -1);
            }

            snapshot.phaseFinished = !!(run.curPhaseInfo && run.curPhaseInfo.finished);
        }
    } catch (error) {
        recordError("gate.snapshot", error);
    }

    return snapshot;
}

runtime.gateSnapshot = gateSnapshot;

// ---------------------------------------------------------------------------
// Host request/response
// ---------------------------------------------------------------------------

function invokeModule(args) {
    var name = args && args.name;
    var method = args && args.method;
    var module = runtime.modules[name];
    var api = module && module.api;

    if (!api || typeof api[method] !== "function") {
        throw new Error("module method not found: " + name + "." + method);
    }

    return api[method](args ? args.args : undefined);
}

function handle(requestJson) {
    var id = 0;

    try {
        var request = JSON.parse(requestJson);
        id = request && typeof request.id === "number" ? request.id : 0;
        var method = String((request && request.method) || "");
        var result;

        switch (method) {
            case "ping":
                result = { pong: true, env: envId, version: RUNTIME_VERSION };
                break;
            case "health":
                result = JSON.parse(runtime.healthJson(false));
                break;
            case "gate.snapshot":
                result = gateSnapshot();
                break;
            case "lifecycle.state":
                result = {
                    loaded: !!runtime.lifecycle.loaded,
                    isNew: runtime.lifecycle.isNew,
                    slot: runtime.lifecycle.slot,
                    loads: runtime.lifecycle.loads,
                    unloads: runtime.lifecycle.unloads,
                    lateInstall: runtime.lifecycle.lateInstall
                };
                break;
            case "lifecycle.install":
                result = {
                    installed: installLifecycleWrappers(),
                    lateInstall: !!runtime.lifecycle.lateInstall
                };
                break;
            case "events.drain":
                result = runtime.outbox.splice(0, runtime.outbox.length);
                break;
            case "ui.toast":
                result = uiToast(request.args || {});
                break;
            case "ui.dialog":
                result = uiDialog(request.args || {});
                break;
            case "ui.dialogPoll":
                result = uiDialogPoll(request.args || {});
                break;
            case "items.ledger.read":
                result = itemsReadLedger();
                break;
            case "items.commit":
                result = itemsCommit(request.args || {});
                break;
            case "items.clobberProbe":
                result = itemsClobberProbe();
                break;
            case "items.refresh":
                result = itemsRefresh();
                break;
            case "game.reloadCaches":
                result = gameReloadCaches();
                break;
            case "game.reload":
            case "settings.reload":
                result = gameReload();
                break;
            case "modules.list":
                result = runtime.moduleOrder.slice(0);
                break;
            case "module.invoke":
                result = invokeModule(request.args || {});
                break;
            default:
                return JSON.stringify({ id: id, ok: false, error: "unknown method: " + method });
        }

        return JSON.stringify({ id: id, ok: true, result: result });
    } catch (error) {
        return JSON.stringify({ id: id, ok: false, error: errorText(error) });
    }
}

runtime.healthJson = function (already) {
    return JSON.stringify({
        ok: true,
        already: !!already,
        version: RUNTIME_VERSION,
        schema: SCHEMA_VERSION,
        env: envId,
        modules: runtime.moduleOrder.length,
        moduleNames: runtime.moduleOrder.slice(0),
        wrappers: lifecycleWrapped,
        lateInstall: !!runtime.lifecycle.lateInstall,
        bridge: !!resolveBridge(),
        lifecycle: {
            loaded: !!runtime.lifecycle.loaded,
            isNew: runtime.lifecycle.isNew,
            slot: runtime.lifecycle.slot,
            loads: runtime.lifecycle.loads,
            unloads: runtime.lifecycle.unloads
        },
        errors: runtime.errors.slice(-5)
    });
};

runtime.handle = handle;
runtime.rebind = function () {
    uiBridge = null;
    uiBridgeFailedAt = 0;

    try {
        installLifecycleWrappers();
    } catch (error) {
        recordError("rebind.lifecycle", error);
    }

    detectLateInstall();
    runtime.notifyHost();
};

runtime.host = {
    handle: handle,
    ping: function () {
        return handle(JSON.stringify({ id: 0, method: "ping" }));
    }
};

// ---------------------------------------------------------------------------
// Install
// ---------------------------------------------------------------------------

try {
    installLifecycleWrappers();
} catch (error) {
    recordError("install.lifecycle", error);
}

detectLateInstall();

runtime.reportRuntime();

return runtime.healthJson(false);
