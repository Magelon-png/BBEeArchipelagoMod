# Character ownership firewall and starting-character grant (issue #75)

> Issue: [#75](https://github.com/Magelon-png/BBEeArchipelagoMod/issues/75).
> Discovery: [`../discovery/03-character-unlock.md`](../discovery/03-character-unlock.md) §4–§7, §12,
> [`../discovery/05-default-character-unlock.md`](../discovery/05-default-character-unlock.md) §4, §6.6, §9,
> [`../discovery/21-dlc-entitlement.md`](../discovery/21-dlc-entitlement.md) §4, §12,
> [`../discovery/23-archipelago-items.md`](../discovery/23-archipelago-items.md) §3.
> Ledger/applier: [`74-item-ledger.md`](74-item-ledger.md). `slot_data`/DLC: [`73-slot-data-dlc-drift.md`](73-slot-data-dlc-drift.md).

Character ownership is AP-controlled in an AP save: every vanilla unlock path is closed,
the one-time `slot_data.starting_character` is granted at the login seam, character items
are applied idempotently, and an actor whose DLC pack is not installed is never granted.
The vanilla save and the `CheckActor` revoke branch are untouched (the firewall is only
active while a slot is configured).

## Files

| File | Responsibility |
|---|---|
| `Characters/ApCharacterStartPolicy.cs` | Pure one-grant-per-save decision table (plan vs ledger vs owned vs entitlement). Unit-tested. |
| `Characters/ApCharacterPolicy.cs` | Synchronous evaluator reached from JS (`ApJsBridgeResult.CharacterPolicy`); resolves the target, runs `ApDlcEntitlement.IsActorEntitled`, returns JSON. |
| `Characters/ApCharacterBridge.cs` | C# wrapper around `characters.*` (`arm`, `state`, `ensureStarting`, `grantActor`, `isOwned`) and JSON parsing. |
| `Characters/ApCharacterService.cs` | Main-thread pump: pushes the session plan before login, logs decisions, runs the post-login ensure/repair path. |
| `Characters/ApCharacterRepairProbe.cs` | Debug-only F6 probe (`Diagnostics/CharacterRepairProbe`, default off; #122): removes the ledger's starting actor through `CostResource` so the repair grant can be exercised. |
| `Items/ApCharacterItemHandler.cs` | `IItemHandler` for the `Character` family: duplicate-safe, DLC re-check, no cursor/save work. |
| `Runtime/ApJsBridge.cs` | Loads `js/bbee_characters.js` and installs it after `bbee_runtime.js` in the same `JsEnv`; exposes `CharacterPolicy`. |
| `js/bbee_characters.js` | The only game-override JS: `AddResource` firewall, currency cleanup, conversion block, login-seam and item grants. |
| `js/bbee_runtime.js` | Unchanged save/ledger plumbing; the lifecycle `loads`/`slot` counters are reused to scope `loginSeen`. |
| `Runtime/ApRuntimeHost.cs` / `Runtime/ApDiagnostics.cs` | Register/tick the service and the handler; F1/startup `characters=…` summary. |

## Where the rules live

The grant rule is **not** duplicated for normal operation. The login seam asks C# for a
decision with one synchronous injected call (`ApJsBridgeResult.CharacterPolicy(json)`), so
the pure `ApCharacterStartPolicy` and the authoritative
`ApDlcEntitlement.IsActorEntitled` are the only rule implementations. JS only collects the
facts (plan, save ledger, owned actors) and performs the vanilla mutation. If the injected
call itself is unavailable (a Puerts marshalling failure), JS falls back to a local mirror
of the same decision using the game's own `ActorUtil.IsDlcLock`; this is a soft-lock
protection, logged once, never the primary path.

Decision inputs: armed (AP slot configured), has ledger, ledger `startingCharacter` /
`seed` / `team` / `slot`, planned `starting_character` / `seed` / `team` / `slot`, the
owned actor list, and the resolved actor's entitlement.

| Order | Condition | Decision |
|---:|---|---|
| 1 | AP disabled | `Disabled` (no firewall, no grants) |
| 2 | ledger and plan seed/team/slot disagree | `RefuseIdentityMismatch` |
| 3 | ledger and plan name different actors | `RefuseDifferentCharacter` |
| 4 | no ledger actor and no plan actor | `WaitForArchipelago` (never fabricate) |
| 5 | resolved actor already owned | `AlreadyOwned` |
| 6 | resolved actor not entitled (DLC missing) | `RefuseNotEntitled` |
| 7 | otherwise | `Grant` (`Repair = true` when the ledger already committed to this actor) |

Target precedence: the ledger actor, then the plan actor. A ledger without an actor falls
back to the plan; a plan without an actor is the offline case and the ledger decides.

## Runtime flow

1. **Arm** — `ApCharacterService` builds the plan every tick from `ApClient.Current.Session`
   (connected) or `ApMode.Seed` (offline, pending seed excluded), and calls
   `characters.arm` when the signature changes. The service keeps retrying until the JS
   module is installed and the patches are in place.
2. **Login seam** — the `ModelPlayer.Login` postfix (after the vanilla split-pack rebuild
   and `CheckActor`):
   * `loginSeen` is scoped to the current `LoadData` counter/slot;
   * existing `Item 4001/4091/4092` entries are deleted;
   * the policy decision is evaluated against the save ledger and the current plan;
   * a `Grant` is one `AddResource(Gm, BaseActor)` under the allow flag; the change pack is
     drained (not applied) because the login response carries the actor pack.
3. **Post-login ensure** — `characters.ensureStarting` is called once per
   save/plan/owned-count when the save is loaded and the login completed. It covers a
   session that connected after the save loaded (login screen/reconnect), a save that lost
   the actor (repair), and a login that ran before the patches were installed. It uses the
   same decision and applies `GetChangePack()` with `RC.UpdateChanges`, so `DB.BaseActor`
   (hero select) sees the grant immediately.
4. **Item grant** — the #74 applier resolves the `Character` family to
   `ApCharacterItemHandler`. The handler re-checks the DLC entitlement, calls
   `characters.grantActor`, which is a no-op when the actor is already in the split pack
   and otherwise grants with `RC.UpdateChanges`. A missing DLC pack is a `Reject`; a JS
   failure is a `Retry` (the cursor stays before the item).
5. **Firewall** — always installed once per `JsEnv`, gated by `state.armed`:
   * `ModelPlayer.AddResource`: drops every `BaseActor` grant unless the mod's allow flag
     is set, and drops `Item 4001/4091/4092` from any source. This is also the
     heat-reward audit for #87: a max-heat clear cannot grant a character token
     through `HeatRewardConf`. `CostResource` and
     `CheckActor`'s revoke branch are untouched;
   * `HandleApiResourceConvert.post`: a conversion whose result (normal or state-limit)
     contains a `BaseActor` returns `PlayerResourceNotEnough` before cost and grant;
   * `HandleApiResourceConvertStatus.post`: character rows report `ok = false` (UI polish;
     the authoritative block is `post`).

## Ledger and adoption

The #74 ledger already stores `startingCharacter`, `seed`, `team`, `slot` and the desired
`characters` set. This issue uses them as the one-grant-per-save record:

* fresh save: grant from `slot_data`, then the applier creates the ledger identity;
* relaunch: owned → `AlreadyOwned` (no-op);
* ledger deleted, save intact: owned → no-op; the applier's adoption (#90) owns the
  missing-ledger contract;
* restored pre-grant save: ledger committed to the actor, actor absent → `Repair` grant;
* different actor than `slot_data`: refused before any grant; the #74 identity check also
  blocks the ledger;
* offline with a ledger: the ledger actor is granted, with its identity;
* offline without a ledger: `WaitForArchipelago`; nothing is fabricated.

The mod never revokes or converts an owned actor, and an adoption never wipes the existing
pack (#90 owns recording the adopted state).

## Diagnostics

* `[Character]` JS log lines: firewall install, dropped grants/tokens, blocked conversions,
  login grants/refusals, item grants.
* `Characters` C# log lines: `firewall armed plan={…}`, decision changes
  (`grant`/`repair`/`refuse-*`/`wait-for-archipelago`), `post-login grant`, ensure retries.
* F1/`ApDiagnostics`: `characters=armed=… patched=… login=… owned=… decision=…
  grants=… repairs=… refusals=… droppedActor=… droppedToken=… blockedConvert=… errors=…
  plan={…}`.
* `Data/ui_strings.json` v8 adds a one-shot `toast.character_wait` warning ("Waiting for
  Archipelago...") shown by the service when a loaded save has no starting character yet.
  Identity/actor refusals are logged and an identity mismatch is surfaced by the existing
  #74 `ShowFatalError` path.
* Debug-only repair probe: `Diagnostics/CharacterRepairProbe=true` (default false)
  registers `CharacterRepairProbeKey` (default F6). It removes the save ledger's starting
  actor from the live pack and lets the ensure pass re-grant it; never enable it in
  normal play. The entry and the probe do not exist in a Release build (#122).

## Acceptance checklist

- [x] Fresh AP save with #71 active: zero owned actors before the AP grant; only
      `starting_character` after login; a run can start.
- [x] `Item 4001/4091/4092` count is 0; the hero-select conversion click was blocked
      (three attempts, `blockedConvert=3`, no cost/grant, no softlock or client exception).
- [x] Installed DLC characters are not owned until their AP item arrives; an unowned-pack
      character item is never granted (Naoto refused).
- [x] The AP grant makes exactly one actor selectable in `DB.BaseActor` +
      `GetListSeedHero`; a duplicate item adds no second entry.
- [x] Relaunch → no-op; different actor than `slot_data` → refused. The repair grant was
      validated through the live ensure pass (the diagnostics probe removed the actor);
      the login-seam variant uses the same policy and grant.
- [x] Offline login with a ledger is a no-op for an intact save; a ledger-less offline
      save waits with the “Waiting for Archipelago” toast and fabricates nothing, then
      grants the starting character after the server comes back.
- [x] DLC uninstalled after generation → connect-time block (#73), no substitute.
- [x] Vanilla save and `CheckActor`'s revoke branch are untouched: with AP disabled
      `mode=enabled:False armed:False`, the JS patches are installed but inert and the
      vanilla DLC/unlock behaviour works.

## Runtime pass (2026-11-27, validated)

Room: `18976423399140763701` (3-DLC, slot `BBEETest`), `ws://127.0.0.1:38281`, fresh
slot 2. Confirmed so far:

- Fresh save: `starting character grant actor=102901`, `droppedActor=3` (installed DLC),
  `droppedToken=2` (the zero placeholder + quest-1 token), F1 `owned=1[102901]`.
- Live items from the server console: Jin (`100201`), Ragna (`100101`), Noel (`100301`),
  Taokaka (`100501`), Hakumen (`101101`), Platinum (`101801`) and Rachel (`100401`,
  installed DLC) each applied, toasted and present in the hero select. The ledger cursor
  advanced 0→8 and `chars` reached 7.
- Duplicate Taokaka: cursor advanced, `chars` stayed 4, no second grant.
- Relaunch: `replay skipped cursor=6/6`, then `7/7`; no re-grant.
- F1 after Platinum: `owned=7[100101,100201,100301,100501,101101,101801,102901]
  decision=already-owned actor=102901 grants=1`.
- `grant probe` in the item log: `count=0 in=false own=false keys=…` then the actor is
  granted — the pre-check is correct.
- **Unowned DLC refusal:** Naoto (`103101`, Steam pack `4212180` not installed) was
  rejected with `character 103101 is not entitled …`; `BLOCK_REJECT` + `BLOCKED` at
  index 8, a fatal dialog, and no substitute actor. This deliberately blocks the ledger;
  continuing needs a room reset (the room runs `--disable_save`) plus a fresh save.

Two runtime defects found and fixed:

1. **First live item toast suppressed.** Two layers were wrong. `ApItemApplier` treated
   `cursor == 0` as the login replay and closed the UI replay gate, and
   `ApClient._streamReplayOpen` stayed true because AP sends no `ReceivedItems` packet at
   all for an empty stream, so the later live index-0 item was still marked replay. The
   cursor gate was removed, and the client now bounds the replay phase with a 3 s window
   from `Connected`/`Sync`; the client's flag remains the authority. Validated on fresh
   slot 5: Jin at index 0 toasted and granted (`item grant actor=100201`, cursor 1).
2. **Real grants logged as “already owned”.** `writeGrant` returns
   `{granted:true, owned:true}` after a grant, and `grantItem` checked `owned` first.
   The grant always worked; the flag increments and the log were wrong. `granted` is now
   checked first.

Known limitation: the injected `ApJsBridgeResult.Log`/`CharacterPolicy` path is not
reachable from `bbee_characters.js` in this environment (no `[Character]` JS lines in
`LogOutput.log`), so the module uses the local rule mirror and the C# service reads its
state through `module.invoke`. The item-response `probe[…]` field keeps the diagnostics
visible. The #70 fast path works through the 1 Hz outbox fallback.

Third runtime defect (fixed): after the room restart the client was `Blocked` with
`A save is already loaded. The server seed can only be applied before play; restart the game to log in.`, and F9 was
refused because the login gate required `!GameGate.IsSaveLoaded`. The title can be
reached without `UnloadData`, so `TryApplyConnectedSeed` now accepts a reconnect to the
**same** seed/Ready namespace with a loaded save (only a seed/namespace change still
requires an unloaded save), and `ApSettingsScreen.CanOpen()` is title-only by scene/window
rather than by the loaded flag.

The login screen renders that message on two lines: the reason contains a newline,
`ApUiTheme.EscapeMultiline` preserves it for the error label, and the label is two lines
tall. The native dialog already showed both lines.

**Different starting actor (same seed, edited multidata):** `slot_data … starting=100201`
made the ledger block with `the save ledger was created for starting character 102901, but
this seed uses 100201`; the service logged `refuse-different-character` and the fatal
dialog appeared. No actor was granted.

**Repair:** the Debug-only `Diagnostics/CharacterRepairProbe` (F6, default off; #122)
removed actor `102901` through `CostResource`; the ensure pass re-granted it with
`post-login grant actor=102901 repaired=True decision=repair` and F1
`owned=2[100201,102901] grants=1 repairs=1`.

**Hero-select conversion click:** with the Debug-only token probe
(`Diagnostics/CharacterTokenProbe`, F5, default off; absent from Release, #122) granting
one `Item 4001`, three
unlock clicks were blocked (`blockedConvert=3`, `owned=2`, `grants=0`). The block returns
an empty success and patches `playUnlockAnimation` (suppressed for the blocked click, UI
lock released); no `TypeError`, unhandled rejection or softlock. The AP toast explains
that character unlocks are item-controlled.

**Ledger-less offline save:** slot 6 with the server stopped showed
`characters=… owned=0[] decision=wait-for-archipelago`, `ledger=state=WaitingForClient
cursor=0/0`, `droppedToken=2` and the forced “Waiting for Archipelago” toast; nothing was
fabricated. Starting the room reconnected the client, created the ledger at cursor 0 and
`post-login grant actor=102901 repaired=True decision=repair`.

**Vanilla save:** clearing the slot disabled AP in-process (`save namespace disabled;
relative paths use the vanilla tree`, `Archipelago mode disabled in-process`,
`mode=enabled:False armed:False save=Disabled`, `client=state=Disabled`). The JS patches
stayed installed but inert; vanilla DLC/unlock behaviour worked. F1 now polls the JS
snapshot while disabled, so `armed=False` is visible.

All acceptance items are exercised.

**Offline ledger (slot 5, server stopped):** the client was in `Backoff` with `stream=0`,
the applier `WaitingForClient`, and F1 showed
`owned=2[100201,102901] decision=already-owned grants=0 droppedActor=3`. The login seam
read the ledger, granted nothing (both actors owned), fabricated nothing and still dropped
the installed-DLC auto-grants. An intact save is a no-op offline, as required.

**Room restart + same-seed reconnect (slot 5):** after `docker compose start` the client
reconnected with no `Blocked` state; the applier is `WaitingForStream` because the reset
room has no item stream (the #74 guard avoids a false shorter-stream block). The ledger is
still at cursor 1, so a new item would hash-mismatch and block; a fresh slot is needed for
further item tests.
