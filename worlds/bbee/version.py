"""Version numbers shared by the world, ``slot_data`` and the mod contract."""

# Bump when the shape of ``slot_data`` changes incompatibly.
SCHEMA_VERSION = 1

# Bump when ids/keys are appended or a game-table rebalance changes the
# catalog.  Retired ids and keys are never reused.
CATALOG_VERSION = 1

# Must match ``archipelago.json``; bump on every release of the apworld.
WORLD_VERSION = "1.4.0"

# Pinned compatibility target (issue #22/#61).
MINIMUM_AP_VERSION = "0.6.8"
