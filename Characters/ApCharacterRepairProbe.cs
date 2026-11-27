using System;
using BbEeArchipelagoMod.Config;
using BbEeArchipelagoMod.Items;
using BbEeArchipelagoMod.Runtime;
using UnityEngine;

namespace BbEeArchipelagoMod.Characters;

/// <summary>
/// Diagnostics-only #75 repair probe. It removes the save ledger's starting actor from
/// the live split pack through <c>CostResource</c>, so the service's next ensure pass
/// sees a ledger committed to an actor the save no longer owns and has to repair it.
/// Disabled by default (<c>Diagnostics/CharacterRepairProbe</c>); it must never be
/// enabled in normal play.
/// </summary>
public static class ApCharacterRepairProbe
{
    private const string HotkeyId = "characters.repairProbe";

    public static void Register(ApConfig config)
    {
        if (!config.CharacterRepairProbe.Value)
            return;

        if (!ApHotkeys.TryParse(config.CharacterRepairProbeKey.Value, out var key))
        {
            ApLog.Warn(
                "Characters",
                $"invalid Diagnostics/CharacterRepairProbeKey " +
                $"'{config.CharacterRepairProbeKey.Value}'; falling back to F6.");
            key = KeyCode.F6;
        }

        ApHotkeys.Register(
            HotkeyId,
            key,
            Run,
            () => GameGate.IsSaveLoaded && ApJsBridge.IsReady);

        ApLog.Warn(
            "Characters",
            $"repair probe enabled on {key}; diagnostics only (removes the ledger's " +
            "starting character so the repair grant can run).");
    }

    public static void Unregister() => ApHotkeys.Unregister(HotkeyId);

    private static void Run()
    {
        if (!ApJsBridge.IsReady || !GameGate.IsSaveLoaded)
        {
            ApLog.Warn("Characters", "repair probe: the JS bridge or the save is not ready.");
            return;
        }

        var actorId = ApItemApplier.StartingCharacter;
        if (actorId <= 0)
        {
            ApLog.Warn("Characters", "repair probe: no ledger starting character is loaded.");
            return;
        }

        var outcome = ApCharacterBridge.RemoveActor(actorId);
        if (!outcome.Ok)
        {
            ApLog.Warn(
                "Characters",
                $"repair probe failed for actor={actorId}: {outcome.Reason} " +
                $"(before={outcome.Before} after={outcome.After})");
            return;
        }

        ApLog.Info(
            "Characters",
            $"repair probe removed actor={outcome.ActorId} " +
            $"(before={outcome.Before} after={outcome.After}); the ensure pass should re-grant it");
    }
}
