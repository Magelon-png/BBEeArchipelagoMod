using System;
using System.Linq;
using BbEeArchipelagoMod.Config;
using BbEeArchipelagoMod.Items;
using BbEeArchipelagoMod.Runtime;
using UnityEngine;

namespace BbEeArchipelagoMod.Zones;

/// <summary>
/// Diagnostics-only #78 restore probe. It removes one shared zone from the live ledger so
/// a save can be restored in a zone whose access item is no longer present; the access
/// gate then has to force the loss at the next stage init. The next applier tick commits
/// the ledger, so the removal survives a relaunch. Disabled by default
/// (<c>Diagnostics/ZoneRepairProbe</c>); never enable it in normal play.
/// </summary>
public static class ApZoneRepairProbe
{
    private const string HotkeyId = "zones.repairProbe";
    private static int _zone;

    public static void Register(ApConfig config)
    {
        if (!config.ZoneRepairProbe.Value)
            return;

        if (!ApHotkeys.TryParse(config.ZoneRepairProbeKey.Value, out var key))
        {
            ApLog.Warn(
                "Zones",
                $"invalid Diagnostics/ZoneRepairProbeKey '{config.ZoneRepairProbeKey.Value}'; " +
                "falling back to F7.");
            key = KeyCode.F7;
        }

        _zone = config.ZoneRepairZone.Value;
        ApHotkeys.Register(
            HotkeyId,
            key,
            Run,
            () => GameGate.IsSaveLoaded && ApItemApplier.LedgerLoaded);

        ApLog.Warn(
            "Zones",
            $"repair probe enabled on {key}; diagnostics only (lowers the progressive " +
            $"zone copy count so {(_zone is >= 2 and <= 6 ? $"zone {_zone}" : "the highest unlocked zone")} " +
            "is locked, for the restore gate test).");
    }

    public static void Unregister() => ApHotkeys.Unregister(HotkeyId);

    private static void Run()
    {
        if (!GameGate.IsSaveLoaded || !ApItemApplier.LedgerLoaded)
        {
            ApLog.Warn("Zones", "repair probe: the save or the ledger is not ready.");
            return;
        }

        var unlocked = ApItemApplier.ZoneAccess;
        var zone = _zone is >= 2 and <= 6
            ? _zone
            : unlocked.Count == 0
                ? 0
                : unlocked.Max();

        if (zone == 0)
        {
            ApLog.Warn("Zones", "repair probe: the ledger has no unlocked zones to remove.");
            return;
        }

        var before = string.Join(",", unlocked.OrderBy(value => value));
        if (!ApItemApplier.RemoveZoneForDiagnostics(zone))
        {
            ApLog.Warn(
                "Zones",
                $"repair probe: zone {zone} is already locked (before=[{before}]).");
            return;
        }

        var after = string.Join(",", ApItemApplier.ZoneAccess.OrderBy(value => value));
        ApLog.Info(
            "Zones",
            $"repair probe locked zone {zone} (before=[{before}] after=[{after}]); " +
            "the next applier tick commits it. Quit and restore a run in that zone.");
    }
}
