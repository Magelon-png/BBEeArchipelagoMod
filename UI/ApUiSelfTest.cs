using System;
using System.Text.Json;
using BbEeArchipelagoMod.Config;
using BbEeArchipelagoMod.Runtime;
using UnityEngine;

namespace BbEeArchipelagoMod.UI;

/// <summary>
/// Diagnostics-only event injector used to validate the #88 surface before #72/#74
/// can publish real AP events. It is disabled by default
/// (<c>Diagnostics/UiSelfTest</c>) and does not touch the AP session, the save or the
/// game; it only publishes synthetic <see cref="ApEvent"/>s on the normal bus.
/// </summary>
public static class ApUiSelfTest
{
    private const string HotkeyId = "ui.selftest";
    private static int _step;

    public static void Register(ApConfig config)
    {
        if (!config.UiSelfTest.Value)
            return;

        if (!ApHotkeys.TryParse(config.UiSelfTestKey.Value, out var key))
        {
            ApLog.Warn("UI", $"invalid Diagnostics/UiSelfTestKey '{config.UiSelfTestKey.Value}'; falling back to F10.");
            key = KeyCode.F10;
        }

        ApHotkeys.Register(
            HotkeyId,
            key,
            Cycle,
            () => !ApUiBlocking.Blocking
                  && !ApUiBlocking.Transitioning
                  && !ApUiHost.HasOpenDialog
                  && !ApUiHost.IsSettingsOpen);
        ApLog.Warn("UI", $"UI self-test enabled on {key}; synthetic events only.");
    }

    public static void Unregister() => ApHotkeys.Unregister(HotkeyId);

    private static void Cycle()
    {
        _step = _step % 12 + 1;
        ApLog.Info("UI", $"self-test step {_step}");

        switch (_step)
        {
            case 1:
                Publish(ApEventType.Connecting, "self-test", "selftest connecting",
                    new { seed = "SELFTEST", slot = "SelfTest", team = 0 });
                break;
            case 2:
                Publish(ApEventType.Connected, "self-test", "selftest connected",
                    new
                    {
                        seed = "SELFTEST",
                        slot = "SelfTest",
                        team = 0,
                        items = 3,
                        checks = 4,
                        host = "localhost",
                        port = 38281,
                        tls = false,
                        game = ApConfig.DefaultGame
                    });
                break;
            case 3:
                Publish(ApEventType.ItemReceived, "self-test", "selftest item",
                    new
                    {
                        item = "Selftest Progression",
                        player = "Archipelago",
                        classification = "progression",
                        index = 1,
                        replay = false,
                        total = 1
                    });
                break;
            case 4:
                Publish(ApEventType.ItemReceived, "self-test", "selftest replay item",
                    new
                    {
                        item = "Selftest Replay Item",
                        classification = "useful",
                        index = 0,
                        replay = true,
                        total = 1
                    });
                break;
            case 5:
                Publish(ApEventType.LocationChecked, "self-test", "selftest location",
                    new { location = "Selftest Location", local = true, count = 5 });
                break;
            case 6:
                Publish(ApEventType.TrapQueued, "self-test", "selftest trap queued",
                    new { trap = "Selftest Trap", rooms = 5 });
                break;
            case 7:
                Publish(ApEventType.TrapApplied, "self-test", "selftest trap applied",
                    new { trap = "Selftest Trap", rooms = 5 });
                break;
            case 8:
                Publish(ApEventType.DeathLink, "self-test", "selftest deathlink",
                    new { source = "Selftest Player" });
                break;
            case 9:
                Publish(ApEventType.Error, "self-test", "selftest fatal error",
                    new { message = "Selftest fatal error", fatal = true });
                break;
            case 10:
                Publish(ApEventType.Victory, "self-test", "selftest victory",
                    new { count = 3 });
                break;
            case 11:
                Publish(ApEventType.Disconnected, "self-test", "selftest disconnect",
                    new { state = "Backoff", reason = "selftest", seconds = 4 });
                break;
            default:
                Publish(ApEventType.Adopted, "self-test", "selftest adopted",
                    new { locations = 10, effects = 5 });
                break;
        }
    }

    private static void Publish(ApEventType type, string source, string message, object payload)
    {
        try
        {
            ApEventBus.Publish(new ApEvent(
                type,
                source,
                message,
                key: "selftest:" + type,
                json: JsonSerializer.Serialize(payload)));
        }
        catch (Exception exception)
        {
            ApLog.Exception("UI", "self-test publish failed", exception);
        }
    }
}
