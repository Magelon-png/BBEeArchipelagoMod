using System;
using BbEeArchipelagoMod.Config;
using BbEeArchipelagoMod.Runtime;
using UnityEngine;

namespace BbEeArchipelagoMod.Characters;

/// <summary>
/// Diagnostics-only #75 token probe. It grants one character unlock token
/// (<c>Item 4001</c>) through the mod's allow flag so the hero-select conversion block
/// can be exercised without weakening the normal <c>AddResource</c> firewall.
/// Disabled by default (<c>Diagnostics/CharacterTokenProbe</c>); never enable it in
/// normal play.
/// </summary>
public static class ApCharacterTokenProbe
{
    private const string HotkeyId = "characters.tokenProbe";
    private const int ItemId = 4001;

    public static void Register(ApConfig config)
    {
        if (!config.CharacterTokenProbe.Value)
            return;

        if (!ApHotkeys.TryParse(config.CharacterTokenProbeKey.Value, out var key))
        {
            ApLog.Warn(
                "Characters",
                $"invalid Diagnostics/CharacterTokenProbeKey " +
                $"'{config.CharacterTokenProbeKey.Value}'; falling back to F5.");
            key = KeyCode.F5;
        }

        ApHotkeys.Register(
            HotkeyId,
            key,
            Run,
            () => GameGate.IsSaveLoaded && ApJsBridge.IsReady);

        ApLog.Warn(
            "Characters",
            $"token probe enabled on {key}; diagnostics only (grants one Item {ItemId} " +
            "so the conversion block can be tested).");
    }

    public static void Unregister() => ApHotkeys.Unregister(HotkeyId);

    private static void Run()
    {
        if (!ApJsBridge.IsReady || !GameGate.IsSaveLoaded)
        {
            ApLog.Warn("Characters", "token probe: the JS bridge or the save is not ready.");
            return;
        }

        var outcome = ApCharacterBridge.GrantToken(ItemId);
        if (!outcome.Ok)
        {
            ApLog.Warn(
                "Characters",
                $"token probe failed for Item {outcome.ItemId}: {outcome.Reason} " +
                $"(before={outcome.Before} after={outcome.After})");
            return;
        }

        ApLog.Info(
            "Characters",
            $"token probe granted Item {outcome.ItemId} " +
            $"(before={outcome.Before} after={outcome.After}); open the hero select and try " +
            "to unlock a locked character");
    }
}
