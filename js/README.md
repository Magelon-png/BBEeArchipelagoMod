# External JavaScript overrides

This folder is copied next to `BbEeArchipelagoMod.dll`. `ApJsLoader` reads every
`**/*.js` file here at startup and logs its path, byte size, SHA-256 and the optional
`@version` marker from the first lines.

Rules:

- Game-override JS lives here, never inline in C#.
- A JS file must be a self-contained expression that can be evaluated with
  `Puerts.JsEnv.Eval<string>(...)`. Return a short status string when possible.
- Editing a file is picked up on the next game launch. V1 has no hot reload.
- A missing file requested through `ApJsLoader.Require("name.js")` is logged as an
  error and throws; consumers must fail loudly instead of silently disabling a feature.

## Shipped files

| File | Purpose |
|---|---|
| `foundation.js` | Namespace/version marker that proves the external folder was packaged. |
| `bbee_runtime.js` | Runtime integration (#70) + native UI bridge (#88): `bbee.ap.*` namespace, feature-module registry, `TsDataSaveManager` lifecycle wrappers, JSON host, Breed run snapshot, `ui.toast`/`ui.dialog`. |

`bbee_runtime.js` is wrapped by `ApJsBridge` as
`(function (require) { try { … } catch (e) { … } })(require)` and returns its health
JSON. It is installed once per Puerts environment after `GameGlobal.IsReady`. It is
idempotent: a second install (plugin reload or scene change) reuses
`globalThis.__bbee_ap` and never wraps `LoadData`/`UnloadData` twice.

Feature files (#72+) must not patch `LoadData` again; instead they call:

```js
bbee.ap.register("zones", function (ap) {
    return {
        // C# can call module methods through:
        // { "method": "module.invoke", "args": { "name": "zones", "method": "..." } }
    };
});
```

Never keep a C# object reference in JS across scenes; re-resolve through `require`.
