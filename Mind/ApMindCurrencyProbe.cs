using System;
using System.Collections.Generic;
using System.Text.Json;
using BbEeArchipelagoMod.Config;
using BbEeArchipelagoMod.Runtime;
using UnityEngine;

namespace BbEeArchipelagoMod.Mind;

/// <summary>
/// Diagnostics-only #77 currency probe. It grants the mind-level/crystal currencies so
/// the crystal unlock flow can be exercised without playing the economy loop. Disabled
/// by default (<c>Diagnostics/MindCurrencyProbe</c>); the amount is
/// <c>Diagnostics/MindCurrencyAmount</c>.
/// </summary>
public static class ApMindCurrencyProbe
{
    private const string HotkeyId = "mind.currencyProbe";
    private static int _amount = 10000;

    public static void Register(ApConfig config)
    {
        if (!config.MindCurrencyProbe.Value)
            return;

        if (!ApHotkeys.TryParse(config.MindCurrencyProbeKey.Value, out var key))
        {
            ApLog.Warn(
                "Mind",
                $"invalid Diagnostics/MindCurrencyProbeKey " +
                $"'{config.MindCurrencyProbeKey.Value}'; falling back to Home.");
            key = KeyCode.Home;
        }

        _amount = Math.Max(1, Math.Min(1_000_000, config.MindCurrencyAmount.Value));
        ApHotkeys.Register(
            HotkeyId,
            key,
            Run,
            () => GameGate.IsSaveLoaded && ApJsBridge.IsReady);

        ApLog.Warn(
            "Mind",
            $"currency probe enabled on {key}; diagnostics only (grants {_amount} of the " +
            "live mind-level, crystal unlock and crystal upgrade costs).");
    }

    public static void Unregister() => ApHotkeys.Unregister(HotkeyId);

    private static void Run()
    {
        if (!ApJsBridge.IsReady || !GameGate.IsSaveLoaded)
        {
            ApLog.Warn("Mind", "currency probe: the JS bridge or the save is not ready.");
            return;
        }

        if (!ApMindBridge.DebugGrantCurrency(_amount, out var root, out var failure))
        {
            ApLog.Warn(
                "Mind",
                $"currency probe failed: " +
                (failure.Length == 0 ? "the JS mind module did not grant currency." : failure));
            return;
        }

        try
        {
            var amount = root.TryGetProperty("amount", out var amountElement)
                         && amountElement.TryGetInt32(out var parsedAmount)
                ? parsedAmount
                : _amount;
            var granted = root.TryGetProperty("granted", out var grantedElement)
                          && grantedElement.ValueKind == JsonValueKind.Array
                ? grantedElement.GetArrayLength()
                : 0;
            var raw = root.TryGetProperty("rawLevel", out var rawElement)
                      && rawElement.TryGetInt32(out var rawLevel)
                ? rawLevel
                : 0;
            var levelCosts = 0;
            var unlockCosts = 0;
            var upgradeCosts = 0;
            if (root.TryGetProperty("sources", out var sourcesElement)
                && sourcesElement.ValueKind == JsonValueKind.Object)
            {
                levelCosts = Int(sourcesElement, "level");
                unlockCosts = Int(sourcesElement, "unlock");
                upgradeCosts = Int(sourcesElement, "upgrade");
            }

            ApLog.Info(
                "Mind",
                $"currency probe granted amount={amount} resources={granted} " +
                $"levelCosts={levelCosts} unlockCosts={unlockCosts} upgradeCosts={upgradeCosts} " +
                $"rawLevel={raw}; open the Conscious screen and unlock/upgrade a crystal");

            if (root.TryGetProperty("costs", out var costsElement)
                && costsElement.ValueKind == JsonValueKind.Array)
            {
                var parts = new List<string>();
                foreach (var entry in costsElement.EnumerateArray())
                {
                    if (entry.ValueKind != JsonValueKind.Object
                        || !entry.TryGetProperty("source", out var sourceElement)
                        || sourceElement.ValueKind != JsonValueKind.String
                        || !entry.TryGetProperty("type", out var typeElement)
                        || !typeElement.TryGetInt32(out var type)
                        || !entry.TryGetProperty("id", out var costIdElement)
                        || !costIdElement.TryGetInt32(out var costId)
                        || !entry.TryGetProperty("count", out var countElement)
                        || !countElement.TryGetInt32(out var count))
                    {
                        continue;
                    }

                    parts.Add($"{sourceElement.GetString()}:{type}:{costId}={count}");
                }

                if (parts.Count > 0)
                    ApLog.Info("Mind", "currency probe costs " + string.Join(", ", parts));
            }

            if (root.TryGetProperty("names", out var namesElement)
                && namesElement.ValueKind == JsonValueKind.Array)
            {
                var named = 0;
                foreach (var entry in namesElement.EnumerateArray())
                {
                    if (entry.ValueKind != JsonValueKind.Object
                        || !entry.TryGetProperty("id", out var idElement)
                        || !idElement.TryGetInt32(out var crystalId)
                        || !entry.TryGetProperty("text", out var textElement)
                        || textElement.ValueKind != JsonValueKind.String)
                    {
                        continue;
                    }

                    var text = textElement.GetString();
                    if (string.IsNullOrWhiteSpace(text))
                        continue;

                    named += 1;
                    ApLog.Info("Mind", $"crystal name id={crystalId} text={text}");
                }

                if (named == 0)
                {
                    ApLog.Warn(
                        "Mind",
                        "crystal names were empty; the localization table was probably " +
                        "not loaded yet. Press F2 again after opening the Conscious screen.");
                }
            }
        }
        catch (Exception exception)
        {
            ApLog.Warn(
                "Mind",
                $"currency probe: invalid JS result: {exception.GetType().Name}: {exception.Message}");
        }
    }

    private static int Int(JsonElement root, string property)
        => root.TryGetProperty(property, out var value) && value.TryGetInt32(out var number)
            ? number
            : 0;
}
