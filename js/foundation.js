// @version 1
// BbEe Archipelago runtime foundation marker.
//
// This file is deliberately external: ApJsLoader reads it from <plugin>/js/ at
// startup and logs its path, size, version and SHA-256. Game-override scripts
// (for example bbee_difficulty.js) follow the same convention and must never be
// embedded as C# strings.
//
// The runtime integration (#70) evaluates these files in every Puerts.JsEnv and
// builds the bbee.ap.* entry points on top of this namespace.
(function () {
    "use strict";

    var foundation = Object.freeze({
        name: "BbEeArchipelagoMod",
        schemaVersion: 1,
        worldVersion: "0.1.0",
        catalogVersion: 1
    });

    globalThis.bbeeApFoundation = foundation;
    return "bbee-foundation:" + foundation.name;
})();
