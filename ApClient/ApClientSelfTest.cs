using BbEeArchipelagoMod.Config;
using BbEeArchipelagoMod.Runtime;
using UnityEngine;

namespace BbEeArchipelagoMod.Client;

/// <summary>
/// Diagnostics-only sender injector (#72). It queues one numeric location check on a
/// hotkey so the sender, pending-check reconciliation and send-timeout paths can be
/// exercised before the real location watchers (#81+) exist. It is disabled by default
/// (<c>Diagnostics/ClientSelfTest</c>) and never touches the save, the UI or the game.
/// </summary>
public static class ApClientSelfTest
{
    private const string HotkeyId = "client.selftest.check";
    private const string TimeoutHotkeyId = "client.selftest.timeout";
    private const int TimeoutPayloadBytes = 2_000_000;
    private static long _nextOffset;

    public static void Register(ApConfig config)
    {
        if (!config.ClientSelfTest.Value)
            return;

        if (!ApHotkeys.TryParse(config.ClientSelfTestKey.Value, out var key))
        {
            ApLog.Warn(
                "Client",
                $"invalid Diagnostics/ClientSelfTestKey '{config.ClientSelfTestKey.Value}'; falling back to F9.");
            key = KeyCode.F9;
        }

        var timeoutKey = KeyCode.F8;
        if (!ApHotkeys.TryParse(config.ClientSelfTestTimeoutKey.Value, out timeoutKey))
        {
            ApLog.Warn(
                "Client",
                $"invalid Diagnostics/ClientSelfTestTimeoutKey '{config.ClientSelfTestTimeoutKey.Value}'; falling back to F8.");
            timeoutKey = KeyCode.F8;
        }

        var locationId = config.ClientSelfTestLocationId.Value;
        _nextOffset = 0;
        ApHotkeys.Register(HotkeyId, key, () => Send(locationId), ApGuards.WhenGameReady);
        ApHotkeys.Register(TimeoutHotkeyId, timeoutKey, SendTimeout, ApGuards.WhenGameReady);
        ApLog.Warn(
            "Client",
            $"client self-test enabled on {key} firstLocation={locationId} (increments per press) " +
            $"and {timeoutKey} send-timeout; diagnostics only.");
    }

    public static void Unregister()
    {
        ApHotkeys.Unregister(HotkeyId);
        ApHotkeys.Unregister(TimeoutHotkeyId);
    }

    private static void Send(long firstLocationId)
    {
        var client = ApClient.Current;
        if (client == null)
        {
            ApLog.Warn("Client", "client self-test: facade is not created.");
            return;
        }

        // Each press uses a fresh id so the live, queued and timeout tests can be run
        // without editing the config or restarting the game.
        var locationId = firstLocationId + _nextOffset;
        _nextOffset++;

        var accepted = client.CheckLocation(locationId);
        var session = client.Session;
        ApLog.Info(
            "Client",
            $"self-test check location={locationId} accepted={accepted} state={session.State} " +
            $"pending={session.PendingChecks} checks={session.LocationsChecked}");
    }

    private static void SendTimeout()
    {
        var client = ApClient.Current;
        if (client == null)
        {
            ApLog.Warn("Client", "client self-test: facade is not created.");
            return;
        }

        var payload = new string('x', TimeoutPayloadBytes);
        var accepted = client.Say(payload);
        var session = client.Session;
        ApLog.Info(
            "Client",
            $"self-test send-timeout payload={payload.Length} accepted={accepted} state={session.State}");
    }
}
