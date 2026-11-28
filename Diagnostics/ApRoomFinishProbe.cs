using BbEeArchipelagoMod.Config;
using BbEeArchipelagoMod.Runtime;
using BbEeArchipelagoMod.UI;
using BbEeArchipelagoMod.Zones;
using UnityEngine;

namespace BbEeArchipelagoMod.Diagnostics;

/// <summary>
/// Diagnostics-only recovery hotkey. It calls <c>BattleBreedRun.FinishStage()</c> through
/// the zones JS module for the current individual Breed room. This is the vanilla
/// room-completion path (rewards/phase transition included); it exists to recover a room
/// that fails to detect that all enemies are dead, for example a room left stuck by an
/// unsafe trap effect. Disabled by default (<c>Diagnostics/RoomFinishProbe</c>); never
/// enable it in normal play.
/// </summary>
public static class ApRoomFinishProbe
{
    private const string HotkeyId = "diagnostics.roomFinish";

    public static void Register(ApConfig config)
    {
        if (!config.RoomFinishProbe.Value)
            return;

        if (!ApHotkeys.TryParse(config.RoomFinishProbeKey.Value, out var key))
        {
            ApLog.Warn(
                "RoomFinish",
                $"invalid Diagnostics/RoomFinishProbeKey '{config.RoomFinishProbeKey.Value}'; " +
                "falling back to F6.");
            key = KeyCode.F6;
        }

        ApHotkeys.Register(
            HotkeyId,
            key,
            Run,
            () => GameGate.IsSaveLoaded);

        ApLog.Warn(
            "RoomFinish",
            $"current-room finish probe enabled on {key}; diagnostics only (calls the " +
            "vanilla BattleBreedRun.FinishStage for the current room).");
    }

    public static void Unregister() => ApHotkeys.Unregister(HotkeyId);

    private static void Run()
    {
        if (ApZonesBridge.FinishRoom(out var detail))
        {
            ApLog.Info("RoomFinish", $"room-finish probe: {detail}");
            ApUiEvents.ShowToast("Debug: room finish requested", force: true);
            return;
        }

        ApLog.Warn("RoomFinish", $"room-finish probe failed: {detail}");
        ApUiEvents.ShowToast(
            string.IsNullOrEmpty(detail)
                ? "Debug: room finish failed"
                : "Debug: room finish failed (" + detail + ")",
            force: true);
    }
}
