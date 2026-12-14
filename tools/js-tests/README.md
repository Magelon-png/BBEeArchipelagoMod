# External JavaScript harness

Dependency-free tests for the game-override scripts in `js/`. They load the **real**
`bbee_runtime.js` plus the feature modules into a Node `vm` sandbox with a controllable
`require` map, so a module that only works when the game is fully loaded fails here.

This is the behavioural layer. The static contract layer lives in
`tests/BbEeArchipelagoMod.Tests/JsHardeningTests.cs` and runs on every `dotnet test`.

## Run

The host has no Node (see `CONFIG.md`); use the documented Docker image:

```bash
docker run --rm -v "$PWD":/work -w /work node:22-alpine node tools/js-tests/run.js
node tools/js-tests/run.js              # CI / a machine with Node
node tools/js-tests/run.js data-sources # one file
```

Add `node --check` for the harness itself when editing it:

```bash
docker run --rm -v "$PWD":/work -w /work node:22-alpine \
  sh -c 'for f in tools/js-tests/*.js tools/js-tests/lib/*.js tools/js-tests/tests/*.js; do node --check "$f" || exit 1; done'
```

## Verify the game-module allow-list (local only)

The dump is not in the repo. When it is available (see `CONFIG.md`), re-run:

```bash
docker run --rm -v "$PWD":/work \
  -v "/path/to/js_dump":/dump:ro -w /work node:22-alpine \
  node tools/js-tests/check-game-modules.js /dump
```

It proves every `tryRequire("…")` target exists in the game build and that the fixture has
no stale entry (`csharp` is the injected bridge and is exempt).

## Layout

- `lib/sandbox.js` — evaluates `bbee_runtime.js` (in the same `(function (require) {...})(require)`
  wrapper as `ApJsBridge`) and the feature files. Missing game modules throw, which is the
  important default: every module must survive an unavailable module.
- `lib/harness.js` — tiny `suite`/`test`/assert runner with a non-zero exit code on failure.
  A test body may be `async`; the runner awaits it (the bootstrap login seam is async).
- `tests/registry.test.js` — breadth: every script registers, every module arms and reports
  state with **no game modules**, re-evaluation is idempotent.
- `tests/data-sources.test.js` — the Discovery 42 regression class: live vs restored
  `dungeon.baseInfo.heat` (clear), live final phase vs `dungeon.finished` (clear, deathlink,
  filler). A new module that reads a client-copy field must add a case here.
- `tests/filler_session.test.js` — #165 permanent EP/Repair session grant, mid-session
  receipt, restored skip, flask cap and the unchanged AP/Fragmented Mind lobby path.
- `tests/bootstrap_plan.test.js` — #173 guide/quest plan write, no `HandIn`, idempotent
  restart, existing/vanilla save isolation and the F1 progress fields.
- `tests/mind_quest_grant.test.js` — #173 follow-up: `bbee_mind.js` v5 drops the
  `PlayerInitialize` grant of crystal 23 "Domination", while a real purchase and the other
  quest-granted crystals (24/33/45) still pass through.

## Adding a case

1. Add mocks for only the game modules the code path needs (see `battleMocks`).
2. Create a fresh sandbox per scenario; module state (suppression, dedupe markers, caches)
   is per run object and leaks across scenarios otherwise.
3. Assert both the value and the **source** (`heatSource`, `finished`, `runSeq`, ...) so a
   silent fallback to the wrong object is visible.

The static side also enforces the class of bug: a new `dungeon.finished`, `baseInfo.heat`,
`baseInfo.seed` or `run.phaseFinished` read must be classified in
`tests/BbEeArchipelagoMod.Tests/Fixtures/js-game-modules.json` before the suite goes green.
