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
4. Act accordingly

Maintenance:
- **SESSION LOG.md**: 1 entry per milestone / github issue. Contains architecture decisions, design choices, discoveries, ... Explain the **why**, not the **what**. Do not add a log for each prompt in a conversation.
- **STATUS.md**: Updated at the end of a session or before a commit.
- Never include personal or sensitive information

## Terminology and lexicon

Read `LEXICON.md` before writing any player-facing text (player template, option
descriptions, UI strings, dialogs/toasts, user guides, player-visible errors, PR/issue
summaries).

- Use the **user-facing English name** on player-facing surfaces. Internal `Master` is
  **Advanced**; internal `Expert` is **Extreme**.
- Internal names are allowed in code identifiers, AP ids/keys, data-table names, debug
  logs and historical discovery documents.
- When both names are useful, write **Advanced** (internal `Master`), never the reverse.
- If a term is not in the confirmed table, do not invent a translation; ask or verify
  against the game's English UI and add it to `LEXICON.md`.
- Extreme is normally unlocked by clearing an Advanced run with at least 50 heat. V1
  supports only the `normal` difficulty model: the mod makes Normal/Advanced/Extreme
  available from the start. There is no `native_heat` world option in V1. `forced_max`
  is the V1.1 heat lock
  ([#108](https://github.com/Magelon-png/BBEeArchipelagoMod/issues/108)).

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

## Development directives

- When you need the user to test the plugin, provide the user with instructions. Ask the user if they want the mod copied in the plugin folder before testing. Never launch the game by yourself.
- Always make sure the current working branch is up-to-date with the remote state before starting to work.