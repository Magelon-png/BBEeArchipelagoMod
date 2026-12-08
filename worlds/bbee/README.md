# BlazBlue Entropy Effect — Archipelago world

V1 Archipelago world for *BlazBlue Entropy Effect* Mind Training sessions.

* 356 locations at N=17; 296–356 with the dynamic entitled actor set.
* 244 item definitions; the placed pool always matches the location count.
* Six-zone chain per character; one shared **Progressive Zone Access** item (five copies).
* Configurable victory goal (#149); default: 3 distinct clears, any difficulty.
* YAML-less Universal Tracker support via `slot_data`.

The catalog and ids are append-only. In the project repository, see:

* `docs/reference/50-apworld-skeleton.md` — skeleton, manifest and catalog maps
* `docs/reference/51-apworld-options.md` — options, entitled set and starting character
* `docs/reference/52-apworld-regions.md` — region graph and access rules
* `docs/reference/53-apworld-items.md` — item pool and dynamic-N budget
* `docs/reference/54-apworld-locations.md` — location catalog and region assignment
* `docs/reference/55-generation-tests.md` — generation acceptance suite, determinism and sphere bands
* `docs/reference/56-mutation-tests.md` — logic mutation tests and the rule drift they pin
* `docs/reference/57-difficulty-model.md` — V1 difficulty model, zone gates and retired options
* `docs/reference/58-dlc-entitlement.md` — DLC packs, collab characters and the entitled set matrix
* `docs/reference/59-universal-tracker.md` — YAML-less Universal Tracker support
* `docs/reference/62-multiworld-tests.md` — mixed-world, item-link and progression-balancing tests
* `docs/reference/63-slot-data.md` — wire contract and drift rules
* `docs/reference/64-goal-pacing.md` — goal pacing analysis and the early-items options
* `docs/reference/65-ci.md` — the AP world CI workflows and their local equivalents
* `docs/reference/61-apworld-packaging.md` — packaging and compatibility
* `docs/reference/117-crystal-zone-rules.md` — 1.2.0 location set and per-crystal zone rules (#115/#116/#117)

Player documentation ships with the world: [`docs/en_BlazBlue Entropy Effect.md`](docs/en_BlazBlue%20Entropy%20Effect.md)
is the game-info page the web host renders, and it is packaged into `bbee.apworld`
as `bbee/docs/en_BlazBlue Entropy Effect.md`. The complete copy-paste option file is
[`docs/bbee-sample.yaml`](docs/bbee-sample.yaml), packaged next to that page.

The world is MIT-licensed: `LICENSE.md` ships as `bbee/LICENSE.md`, and the build fails
without it. The archive bundles no third-party code; game names and ids reproduced for
compatibility are not covered by that license.
