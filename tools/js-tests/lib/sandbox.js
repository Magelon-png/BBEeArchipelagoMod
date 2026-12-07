"use strict";

// Loads the shipped game-override scripts into a Node `vm` sandbox with a controllable
// `require` map. The real `bbee_runtime.js` is evaluated first (the C# bridge wraps it in
// the same `(function (require) { ... })(require)` shape), so the registry, outbox and
// error list are the real ones.
//
// A missing game module throws from `require`, exactly like the Puerts env when the game
// module is not loadable yet. That is the important default: every module must survive it.

const fs = require("fs");
const path = require("path");
const vm = require("vm");

const JS_DIR = path.resolve(__dirname, "..", "..", "..", "js");
const RUNTIME_FILE = "bbee_runtime.js";

function moduleFiles() {
    return fs.readdirSync(JS_DIR)
        .filter((name) => name.startsWith("bbee_") && name.endsWith(".js") && name !== RUNTIME_FILE)
        .sort();
}

function read(file) {
    return fs.readFileSync(path.join(JS_DIR, file), "utf8");
}

function createSandbox(options) {
    const opts = options || {};
    const provided = opts.modules || {};
    const missing = [];

    const context = {
        console: opts.console || console,
        Date,
        JSON,
        Math,
        setTimeout,
        clearTimeout
    };
    context.globalThis = context;
    context.__bbee_ap_env_id = typeof opts.envId === "number" ? opts.envId : 0;
    context.require = function require(name) {
        if (Object.prototype.hasOwnProperty.call(provided, name)) {
            return provided[name];
        }
        missing.push(name);
        throw new Error("no module " + name);
    };

    vm.createContext(context);
    vm.runInContext(
        "(function (require) {\n" + read(RUNTIME_FILE) + "\n})(globalThis.require);",
        context,
        { filename: RUNTIME_FILE });

    const ap = context.bbee && context.bbee.ap;
    if (!ap) {
        throw new Error("bbee_runtime.js did not install globalThis.bbee.ap");
    }

    function evaluate(file) {
        vm.runInContext(read(file), context, { filename: file });
    }

    function loadAll() {
        for (const file of moduleFiles()) {
            evaluate(file);
        }
        return ap;
    }

    return {
        context: context,
        ap: ap,
        modules: ap.modules,
        outbox: ap.outbox,
        errors: ap.errors,
        missingModules: missing,
        evaluate: evaluate,
        loadAll: loadAll,
        api: function (name) {
            return ap.getModule(name);
        },
        clearOutbox: function () {
            ap.outbox.splice(0, ap.outbox.length);
        }
    };
}

module.exports = { createSandbox, moduleFiles, JS_DIR, RUNTIME_FILE };
