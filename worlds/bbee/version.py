"""Version numbers shared by the world, ``slot_data`` and the mod contract."""

# Bump when the shape of ``slot_data`` changes incompatibly.  The client
# requires an exact match; a schema bump is therefore a breaking release.
SCHEMA_VERSION = 3

# Bump when ids/keys are appended or a game-table rebalance changes the
# catalog.  The client requires an exact catalog match, so this is also a
# breaking release (see docs/reference/versioning.md).  Retired ids and keys
# are never reused.
CATALOG_VERSION = 4

# Must match ``archipelago.json``; bump on every release of the apworld.
WORLD_VERSION = "3.0.0"

# Pinned compatibility target (issue #22/#61).
MINIMUM_AP_VERSION = "0.6.8"
