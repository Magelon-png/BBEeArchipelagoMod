# BBEeArchipelagoMod

Archipelago implementation for Blazblue Entropy Effect

## Preliminary project configuration

The configuration of the project is stored in the `CONFIG.md` file. This file should never be commited, and its information is considered as sensitive information that should not be commited.

When starting a conversation read the content of `CONFIG.md` and verify that the following information is present in it:

1. The path to the game directory
2. The path to the game's JavaScript files extracted.
3. The preferred method of inspecting DLLs.

If not present, ask the user to provide the missing information and refuse to start until they are provided.

If the JavaScript files are missing, propose the user to build and use the following project https://github.com/Magelon-png/BbEeExtractJsFiles to dump the JavaScript files.

## Persistent session memory - TO READ WHEN STARTING A NEW SESSION

This repository contains *its own versioned project memory* (Conversation memory is unreliable and can't replace those files).

When:

- Starting a new conversation
- Starting a new session
- Compacting a conversation with `/compact`
- Clearing a conversation with `/clear`

1. Read `STATUS.md` - *Where are we*: Now / next / Later + fast context retrieval
2. Read `SESSION LOG.md` - *Project memory*: milestones, decision, rule changes, ...
3. Read `LEXICON.md` - *Terminology*: internal names vs user-facing English names
4. Read `docs/reference/versioning.md` - *Version policy*: semver rules, single source of truth, compatibility matrix and release checklist
5. Read `docs/architecture.md` - *How the plugin fits together*: layers, threads, contracts, flows and the extension guide
6. Read `docs/reference/91-v1-acceptance.md` - *V1 evidence*: the acceptance matrix, known limitations and release checklist
7. Act accordingly

Maintenance:
- **SESSION LOG.md**: 1 entry per milestone / github issue. Contains architecture decisions, design choices, discoveries, ... Explain the **why**, not the **what**. Do not add a log for each prompt in a conversation.
- **STATUS.md**: Updated at the end of a session or before a commit.
- Never include personal or sensitive information

## Terminology and lexicon

Read `LEXICON.md` before writing any player-facing text (player template, option
descriptions, UI strings, dialogs/toasts, user guides, player-visible errors, PR/issue
summaries).

- Use the **user-facing English name** on player-facing surfaces. Internal `Master` is
  **Advanced**; internal `Expert` is **Extreme**; internal `Breed run` is
  **Mind Training session**.
- Internal names are allowed in code identifiers, AP ids/keys, data-table names, debug
  logs and historical discovery documents.
- When both names are useful, write **Advanced** (internal `Master`), never the reverse.
- If a term is not in the confirmed table, do not invent a translation; ask or verify
  against the game's English UI and add it to `LEXICON.md`.
- Extreme is normally unlocked by clearing an Advanced run with at least 50 heat. V1
  supports only the `normal` difficulty model: the mod makes Normal/Advanced/Extreme
  available from the start. There is no `native_heat` world option in V1.
  `progressive_entropy` (formerly drafted as `forced_max`) is the 2.1.0 heat lock
  ([#108](https://github.com/Magelon-png/BBEeArchipelagoMod/issues/108),
  [#126](https://github.com/Magelon-png/BBEeArchipelagoMod/issues/126)).

## Follow up => Github issues (source of truth for the plan)

- Github repository https://github.com/Magelon-png/BBEeArchipelagoMod
- Detailed description of the plan in issues and PRs
- Atomic issues: 1 issue = 1 deliverable. Either done or not done. Do not deliver partial work.
- Language: English

## Workflow git

- All pull requests on the source repository should target the `dev` branch
- Never commit or push unless the user ask for it. This directive can be overridden if the user's AGENT.md contradicts it.
- All PRs and commits assisted by a coding agent should be signed with the fact that a coding agent was involved, along the model used by the coding agent.

## Project directives

- Always ask the user to validate the work before creating pull requests.
- `docs/` contains the project documentation.
- When performing discovery tasks. Discoveries that can be useful in the future should be documented.
- Do not commit or push any game asset (dlls, extracted javascript, game data files). Such content is copyrighted.
- The plugin's C# code shouldn't contain any inline javascript. If you need to write javascript to override game code, write it in a separate file that will be published with the mod dlls. The content of the JS file can be loaded by C# at runtime.
- Any version bump must follow `docs/reference/versioning.md`. Update the world source (`worlds/bbee/version.py`, `archipelago.json`, `CHANGELOG.md`), regenerate the client contract with `tools/apworld/check_versions.py --write`, regenerate the `slot_data` fixtures when the catalog/options changed, bump the plugin version when the client changed, and update the reference tables in the same change. Do not hand-edit `ApClient/Generated/ApClientVersions.g.cs`.

## Text punctuation

- Never use the em dash character (U+2014) in this repository. Use an ASCII hyphen
  `-`. For item and location names, the separator is `" - "` (`Name - Suffix`). This
  applies to code, comments, docs, player-facing text and commit messages. The AP world
  and mod test suites guard item/location names against U+2014.

## Development directives

- When you need the user to test the plugin, provide the user with instructions. Ask the user if they want the mod copied in the plugin folder before testing. Never launch the game by yourself.
- Always make sure the current working branch is up-to-date with the remote state before starting to work.
- Publishable mod artifacts are produced only by `tools/release/build_mod_release.py` and verified with `--verify`. Never hand-zip `bin/`, never commit `dist/`, `build/`, `bin/`, `obj/` or a game DLL, and keep the release manifest/checksums with the artifact.

## Diagnostics-only code and Release builds

Diagnostics probes, cheats, test grants and self-tests are development aids. They must be
**compiled out of `Release`** and must never be enabled in normal play.

- Mechanism: `BbEeArchipelagoMod.csproj` defines `BBEE_DIAGNOSTICS` and removes the
  diagnostics sources from the compilation when `BbeeEnableDiagnostics != true`. The
  switch defaults to **Debug only**; override it solely for a throwaway local test build
  with `dotnet build -c Release -p:BbeeEnableDiagnostics=true`.
- Any diagnostics-only class **must** live under `Diagnostics/` or be named `*Probe.cs` /
  `*SelfTest.cs`, so the Release exclusion keeps applying automatically.
- Every `[Diagnostics]` config binding, probe registration and diagnostics hotkey must sit
  inside `#if BBEE_DIAGNOSTICS` (or in one of the excluded files). A Release build must not
  bind the `[Diagnostics]` section, register a diagnostics hotkey, install a cheat hook, or
  advertise a probe in F1/startup/config.
- `tests/BbEeArchipelagoMod.Tests/DiagnosticsReleaseGuardTests.cs` enforces the exclusion
  and the binding/hotkey guards; update it deliberately if a new production hotkey is
  added.
