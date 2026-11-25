Those are the milestones for the first version of the plugin.

- Game mode supported: Breed (Individual runs)
- Starting character: 2 options. Random, player chosen (no vanilla default; the mod
  grants the first character — see discovery 05)
- Character sanity (DLC characters only when the pack is owned; missing
  packs block the seed at connect — see discovery 21)
- Potential as items
- Mind upgrades: 30 shared level locations (`bbee_mind_level_1..30`); one Progressive Mind Upgrade item with 6 copies, each unlocking 5 effective levels. The raw level may rise (observed 32) but is clamped to 30, and effects/slots above `5 × copies` are disabled — see discovery 24 §14
- Mind crystals: one item per PC-pool crystal; a crystal unlocked in-game is not usable until its item is received. Crystal unlock locations are a future “mind crystal sanity” mode (documentation only, not V1)
- Tactics collected: 10 shared threshold locations, one every 15 tactics up to 150 (`15`, `30`, `45`, `60`, `75`, `90`, `105`, `120`, `135`, `150`; 298 valid in the dump, 297 live, no `all` check) — see discovery 24 §15
- Locations: 6 zones per character (run depth levels 1–6) + 3 shared bosses (Susanoo, Take-Mikazuchi, Izanami) + 1 clear per character + 30 shared mind levels + 10 tactics thresholds — 162 locations, see discovery 24
- Victory condition (Run clear with 3 characters)
- Randomized items: characters, potential lines, progressive mind upgrades, mind crystals and traps
- Deathlink enabled
- Traps enabled
- UI => in-game