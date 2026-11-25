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
- `foundation.js` is the small namespace/version marker used by the runtime
  integration (#70). Feature files will add their own scripts (`bbee_runtime.js`,
  `bbee_difficulty.js`, watchers, ...).
