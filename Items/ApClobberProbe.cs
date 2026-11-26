using System;
using System.Text.Json;
using BbEeArchipelagoMod.Config;
using BbEeArchipelagoMod.Runtime;
using UnityEngine;

namespace BbEeArchipelagoMod.Items;

/// <summary>
/// Diagnostics-only #74 POC A clobber probe. It writes a harmless field through the
/// game's <c>U.SetClientData</c> whole-object path and saves immediately, so the next
/// relaunch can prove that <c>bbee_ap</c> survived the mirror write. Disabled by
/// default (<c>Diagnostics/ClobberProbe</c>).
/// </summary>
public static class ApClobberProbe
{
    private const string HotkeyId = "items.clobber";

    public static void Register(ApConfig config)
    {
        if (!config.ClobberProbe.Value)
            return;

        if (!ApHotkeys.TryParse(config.ClobberProbeKey.Value, out var key))
        {
            ApLog.Warn(
                "Items",
                $"invalid Diagnostics/ClobberProbeKey '{config.ClobberProbeKey.Value}'; falling back to F7.");
            key = KeyCode.F7;
        }

        ApHotkeys.Register(
            HotkeyId,
            key,
            Run,
            () => GameGate.IsSaveLoaded && ApJsBridge.IsReady);

        ApLog.Warn(
            "Items",
            $"clobber probe enabled on {key}; diagnostics only (writes ClientCustomData and saves).");
    }

    public static void Unregister() => ApHotkeys.Unregister(HotkeyId);

    private static void Run()
    {
        if (!ApJsBridge.IsReady)
        {
            ApLog.Warn("Items", "clobber probe: the JS bridge is not ready.");
            return;
        }

        if (!GameGate.IsSaveLoaded)
        {
            ApLog.Warn("Items", "clobber probe: no save is loaded.");
            return;
        }

        if (!ApJsBridge.TryRequest("items.clobberProbe", null, out var raw)
            || string.IsNullOrEmpty(raw))
        {
            ApLog.Warn("Items", "clobber probe: no JS environment answered.");
            return;
        }

        try
        {
            using var document = JsonDocument.Parse(raw);
            var root = document.RootElement;
            var ok = root.TryGetProperty("ok", out var okElement)
                     && okElement.ValueKind == JsonValueKind.True;
            var reason = root.TryGetProperty("reason", out var reasonElement)
                         && reasonElement.ValueKind == JsonValueKind.String
                ? reasonElement.GetString() ?? string.Empty
                : string.Empty;

            if (ok)
            {
                ApLog.Info(
                    "Items",
                    "clobber probe ok: ClientCustomData was posted and saved; relaunch and verify the ledger cursor/hash");
            }
            else
            {
                ApLog.Warn("Items", $"clobber probe failed: {reason}");
            }
        }
        catch (Exception exception)
        {
            ApLog.Warn(
                "Items",
                $"clobber probe: invalid JS result: {exception.GetType().Name}: {exception.Message}");
        }
    }
}
