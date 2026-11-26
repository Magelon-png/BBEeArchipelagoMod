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
| `bbee_runtime.js` | Runtime integration (#70) + native UI bridge (#88) + item ledger save plumbing (#74): `bbee.ap.*` namespace, feature-module registry, `TsDataSaveManager` lifecycle wrappers, JSON host, Breed run snapshot, `ui.toast`/`ui.dialog`, `items.ledger.read`/`items.commit` (DB mirror required; missing mirror hard-fails) and the diagnostics-only `items.clobberProbe`. |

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

## Item ledger (#74)

`bbee_runtime.js` owns the only calls that touch
`ModelClientCustomData.customData["bbee_ap"]`:

- `items.ledger.read` returns `{found, ledger}` from `ServerModel.LoadCustomData`;
- `items.commit` writes the ledger with `ServerModel.SaveCustomData`, refreshes
  `DB.ClientCustomData.Value` from `ModelClientCustomData.Instance.Copy()`, runs the
  registered refresh hooks once, then calls `TsDataSaveManager.Instance.ManualSave()`.
  It refuses while `_isSaving` is true so C# can retry on the next tick.

C# (`Items/ApItemApplier.cs`) owns the ordered stream, cursor, prefix hash and item
handlers. Feature handlers register a post-batch mirror refresh with
`bbee.ap.registerItemRefresh(fn)`; #75/#80 use that for `RC.UpdateChanges`.
