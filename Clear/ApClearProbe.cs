using System;
using System.Linq;
using BbEeArchipelagoMod.Client;
using BbEeArchipelagoMod.Config;
using BbEeArchipelagoMod.Items;
using BbEeArchipelagoMod.Runtime;
using UnityEngine;

namespace BbEeArchipelagoMod.Clear;

/// <summary>
/// Diagnostics-only #83 test aid: one hotkey adds a completed clear to the save ledger,
/// so the disconnected-goal test does not require three full runs. The normal clear
/// watcher is still the only sender: while connected its next poll queues the clear
/// location; while disconnected the actor is only recorded, and the location/goal wait
/// for the next connected poll.
///
/// Disabled by default (<c>Diagnostics/ClearProbe</c>); never enable in normal play.
/// </summary>
public static class ApClearProbe
{
    private const string HotkeyId = "clear.probe";
    private const string LogCategory = "ClearProbe";

    private static int _actorOverride;

    public static void Register(ApConfig config)
    {
        if (!config.ClearProbe.Value)
            return;

        if (!ApHotkeys.TryParse(config.ClearProbeKey.Value, out var key))
        {
            ApLog.Warn(
                LogCategory,
                $"invalid Diagnostics/ClearProbeKey '{config.ClearProbeKey.Value}'; " +
                "falling back to Insert.");
            key = KeyCode.Insert;
        }

        _actorOverride = config.ClearProbeActor.Value;
        ApHotkeys.Register(
            HotkeyId,
            key,
            Run,
            () => GameGate.IsSaveLoaded && ApItemApplier.LedgerLoaded);

        ApLog.Warn(
            LogCategory,
            $"clear probe enabled on {key}; diagnostics only (adds one completed clear " +
            $"to the ledger, actor={( _actorOverride > 0 ? _actorOverride.ToString() : "first-uncleared")}).");
    }

    public static void Unregister() => ApHotkeys.Unregister(HotkeyId);

    private static void Run()
    {
        if (!GameGate.IsSaveLoaded || !ApItemApplier.LedgerLoaded)
        {
            ApLog.Warn(LogCategory, "clear probe: the save or the ledger is not ready.");
            return;
        }

        var actorId = _actorOverride > 0
            ? _actorOverride
            : ApClearPolicy.NextUnclearedActor(ApItemApplier.ClearedActors);

        if (actorId <= 0)
        {
            ApLog.Warn(LogCategory, "clear probe: every catalog actor already has a clear.");
            return;
        }

        if (!ApClearCatalog.IsKnownActor(actorId))
        {
            ApLog.Warn(LogCategory, $"clear probe: actor {actorId} is not a known clear actor.");
            return;
        }

        var client = ApClient.Current;
        var session = client?.Session;
        var connected = session?.IsConnected == true;

        // When connected, refuse an actor whose clear location is not in this seed. A
        // disconnected probe cannot validate it; the watcher will still skip the
        // undeclared key on reconnect.
        if (connected && session?.SlotDataModel != null)
        {
            var key = ApClearCatalog.LocationKey(actorId);
            if (!session.SlotDataModel.LocationIds.Values.Contains(key, StringComparer.Ordinal))
            {
                ApLog.Warn(
                    LogCategory,
                    $"clear probe: actor {actorId} ({key}) is not in this seed; choose a " +
                    "ClearProbeActor that is entitled.");
                return;
            }
        }

        var added = ApItemApplier.RecordClearActor(actorId);
        var count = ApItemApplier.ClearedActors.Count;
        if (!added)
        {
            ApLog.Warn(
                LogCategory,
                $"clear probe: actor {actorId} already has a clear; count={count}/3.");
            return;
        }

        ApLog.Warn(
            LogCategory,
            $"clear probe added actor={actorId} count={count}/3 connected={connected}" +
            (connected
                ? "; the watcher will queue the clear location on the next poll"
                : "; the location stays pending and no goal is sent while disconnected"));
    }
}
