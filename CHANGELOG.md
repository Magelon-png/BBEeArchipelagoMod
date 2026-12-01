# Changelog

This file records the **client mod** releases. The Archipelago world has its own
changelog at [`worlds/bbee/CHANGELOG.md`](worlds/bbee/CHANGELOG.md); the two numbers
follow the same version from V1 onward (see
[`docs/reference/versioning.md`](docs/reference/versioning.md)).

## 2.0.0 — 2026-12-01

Ships with AP world **2.0.0**. **Breaking:** `schema_version`/`catalog_version` 2; an
older mod/seed pair is refused, so update the mod and the apworld together. The save
ledger still migrates its pre-2.0.0 `zoneAccess` list to the progressive copy count, but
an old seed's `slot_data` is refused by the version gate.

- The five `Zone N Access` items become one **Progressive Zone Access** item with five
  copies. Every copy unlocks the next zone in order (copy 1 → zone 2, … copy 5 → zone 6),
  so the item is a single progressive family instead of five keys that could all arrive
  at once. The zone chain is no longer registered as early items.
- The save ledger stores the copy count (`progressiveZoneAccess`) and derives the
  unlocked zones 2..count+1. A ledger written by an older mod with the per-zone
  `zoneAccess` list migrates to the contiguous copy count on load; a legacy per-zone
  receipt maps onto the same count.
- The zone gate (`js/bbee_zones.js`) receives the derived unlocked-zone set unchanged; a
  zone whose copy has not arrived still ends the run with the hostile quit.
- Catalog: 239 items / 356 locations, `catalog_version` 2. A 1.4.x seed is blocked by the
  exact catalog check, so the item maps never disagree.
- The clear condition now needs **four Progressive Zone Access copies** (#140). The world
  gates every clear location at four copies, and the client waits for the fourth copy
  before sending the goal (a run still ends normally at zone 4 with three). The Giant
  Slayer Mind Crystal additionally needs one copy (#142).
- The F2 progress screen's Shared tab shows a **Zone access** line: copies
  received/maximum, the derived unlocked zones and the clear requirement (green once the
  fourth copy is held).

## 1.4.0 — 2026-11-30

Ships with AP world **1.4.0**.

- New `potential_handling` option. The default `auto_grant` grants the whole received
  Potential line to the character starting a Mind Training session, and immediately when
  the line arrives during a session; no Potential rooms or offers appear. `add_to_pool`
  follows vanilla progression: a received line can be offered in a potential room, shop
  or other reward screen, and selecting it grants one level inside the line, not the
  whole line.
- The seed's mode is stored in the save ledger so offline play keeps it; a 1.3.x seed
  without the field connects as `add_to_pool`. Unknown `options.*` keys now warn instead
  of blocking, so an older client can still connect to a newer additive world minor.
- The grant covers the whole line (`BaseActorPotentialConf` rows for the order) and its
  hidden Potential combos through the native record path; the order-99 damage line is
  never granted. Co-op/Team keep `add_to_pool` in V1.
- No item, location or catalog change (243 items / 356 locations).

## 1.3.0 — 2026-11-30

Ships with AP world **1.3.0**.

- No client behavior change. Mind-level checks keep their ids, names and count; the world
  now paces them by the six zones instead of opening all 49 after the first run, and the
  mod reads the same `bbee_mind_level_<n>` keys unchanged.
- Player-facing option text and the shipped sample option file were cleaned up in the
  world; see [`worlds/bbee/CHANGELOG.md`](worlds/bbee/CHANGELOG.md).

## 1.2.1 — 2026-11-29

First public V1 release of the BlazBlue Entropy Effect Archipelago mod.

### Gameplay

- Individual Breed runs fully integrated with Archipelago: characters, 171 potential
  lines, 10 Progressive Mind Upgrade copies, 42 Mind crystals, five Zone Access items,
  traps and four filler items.
- Location checks for zones, 136 zone bosses, three shared bosses, run clears, 49 Mind
  levels, 39 Mind crystal unlocks and 10 Tactics thresholds (356 checks at 17
  characters).
- Three distinct character clears complete the goal; the goal is sent once.
- DeathLink send/receive with no echo, including the boss/reward boundary.
- Normal, Advanced and Extreme available from the start; no difficulty items in V1.
- Story-free bootstrap: tutorial skip, fully open lobby and pedestal.
- Existing-save adoption with explicit consent, mismatch blocking and unknown-item
  repair.
- In-game UI: status chip, F1 details, F2 progress screen, F3 event log, F4 chat and
  commands, F9 login.

### Reliability

- Per-seed save isolation under `Ap/<seed>/`; vanilla saves, settings and
  `PlayerData` stay untouched.
- Exactly-once item application through the save-resident ledger and stream prefix
  hash; unknown items are recorded instead of guessed.
- Strict `slot_data`, DLC entitlement and drift validation; a missing DLC pack blocks
  before the AP save is created.
- Version-aware connect policy; a newer server minor warns, a major mismatch blocks.
- Release builds contain no diagnostics probes, cheats or self-tests.

### Packaging

- The release artifact is built by
  [`tools/release/build_mod_release.py`](tools/release/build_mod_release.py) with a
  deterministic zip, a per-file `SHA256SUMS` and a machine-readable
  `release-manifest.json`.
- Player installation and play guides:
  [`docs/guides/installation.md`](docs/guides/installation.md) and
  [`docs/guides/playing.md`](docs/guides/playing.md).
- The V1 acceptance matrix and remaining manual checks are recorded in
  [`docs/reference/91-v1-acceptance.md`](docs/reference/91-v1-acceptance.md).

## 0.1.0 — 2026-11-26

First internal development build. It contained the plugin foundation, the AP client,
the item ledger, the location watchers and the in-game UI. It was never published as a
V1 release; the plugin version now mirrors the world version.
