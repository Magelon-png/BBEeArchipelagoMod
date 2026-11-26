using System;
using System.Globalization;
using BbEeArchipelagoMod.Config;

namespace BbEeArchipelagoMod.Client;

/// <summary>
/// Immutable snapshot of the <c>Client</c> section used by the AP facade. The login
/// screen (#89) writes host/port/slot; the password comes from <see cref="ApSecrets"/>
/// and the seed is the server-provided cache in <see cref="ApMode"/>. The client is
/// restarted after a login/config change, so this snapshot never moves under a live
/// session.
/// </summary>
public sealed class ApClientConfig
{
    public bool Enabled { get; init; }
    public bool AutoConnect { get; init; }
    public string Seed { get; init; } = string.Empty;
    public string Host { get; init; } = string.Empty;
    public int Port { get; init; }
    public bool UseTls { get; init; }
    public string SlotName { get; init; } = string.Empty;
    public string Password { get; init; } = string.Empty;
    public string Game { get; init; } = ApConfig.DefaultGame;
    public bool DeathLink { get; init; }
    public int ConnectTimeoutSeconds { get; init; } = 10;
    public int SendTimeoutSeconds { get; init; } = 3;
    public int MaxPacketsPerFrame { get; init; } = 100;
    public int ReconnectInitialSeconds { get; init; } = 1;
    public int ReconnectMaxSeconds { get; init; } = 30;

    /// <summary>
    /// Builds the effective snapshot. <see cref="Enabled"/> and <see cref="Seed"/>
    /// come from <see cref="ApMode"/> (the boot-time decision), not from a possibly
    /// edited live file.
    /// </summary>
    public static ApClientConfig From(ApConfig config)
    {
        if (config == null)
            throw new ArgumentNullException(nameof(config));

        return new ApClientConfig
        {
            Enabled = ApMode.Enabled,
            AutoConnect = true,
            Seed = ApMode.Seed,
            Host = (config.Host.Value ?? string.Empty).Trim(),
            Port = config.Port.Value,
            UseTls = config.UseTls.Value,
            SlotName = (config.SlotName.Value ?? string.Empty).Trim(),
            Password = ApSecrets.Password,
            Game = string.IsNullOrWhiteSpace(config.Game.Value)
                ? ApConfig.DefaultGame
                : config.Game.Value.Trim(),
            // Always subscribe to the DeathLink tag so the server's slot_data can enable
            // it after login. Actual send/receive is gated on slot_data.death_link.
            DeathLink = true,
            ConnectTimeoutSeconds = config.ConnectTimeoutSeconds.Value,
            SendTimeoutSeconds = config.SendTimeoutSeconds.Value,
            MaxPacketsPerFrame = config.MaxPacketsPerFrame.Value,
            ReconnectInitialSeconds = config.ReconnectInitialSeconds.Value,
            ReconnectMaxSeconds = config.ReconnectMaxSeconds.Value
        };
    }

    /// <summary>Validates the connection half of the configuration without touching the network.</summary>
    public bool TryValidate(out string reason)
    {
        if (!Enabled)
        {
            reason = "Archipelago mode is disabled";
            return false;
        }

        if (string.IsNullOrWhiteSpace(Host))
        {
            reason = "Client/Host is empty";
            return false;
        }

        if (Host.Contains("://", StringComparison.Ordinal))
        {
            reason = "Client/Host must be a host name or IP address, not a URI";
            return false;
        }

        if (Port is < 1 or > 65535)
        {
            reason = $"Client/Port {Port} is outside 1-65535";
            return false;
        }

        if (string.IsNullOrWhiteSpace(SlotName))
        {
            reason = "Client/SlotName is empty";
            return false;
        }

        if (string.IsNullOrWhiteSpace(Game))
        {
            reason = "Client/Game is empty";
            return false;
        }

        if (ConnectTimeoutSeconds < 1)
        {
            reason = "Client/ConnectTimeoutSeconds must be at least 1";
            return false;
        }

        if (SendTimeoutSeconds < 1)
        {
            reason = "Client/SendTimeoutSeconds must be at least 1";
            return false;
        }

        if (MaxPacketsPerFrame < 1)
        {
            reason = "Client/MaxPacketsPerFrame must be at least 1";
            return false;
        }

        if (ReconnectInitialSeconds < 1 || ReconnectMaxSeconds < ReconnectInitialSeconds)
        {
            reason = "the reconnect backoff range is invalid";
            return false;
        }

        reason = string.Empty;
        return true;
    }

    /// <summary>
    /// Explicit <c>ws://</c>/<c>wss://</c> URI. The library's (host, port) overload
    /// probes TLS first and produces a failed handshake against every plain server
    /// (discovery 22 §3.2).
    /// </summary>
    public Uri BuildUri()
    {
        var builder = new UriBuilder
        {
            Scheme = UseTls ? "wss" : "ws",
            Host = Host,
            Port = Port
        };

        return builder.Uri;
    }

    /// <summary>Diagnostics string; never contains the password.</summary>
    public string Describe()
        => $"host={Host}:{Port} tls={UseTls} slot={SlotName} game={Game} " +
           $"seed={(string.IsNullOrEmpty(Seed) ? "<unset>" : Seed)} " +
           $"autoConnect={AutoConnect} deathLinkTag=always deathLinkSlot=server " +
           $"connectTimeout={ConnectTimeoutSeconds}s sendTimeout={SendTimeoutSeconds}s " +
           $"maxPacketsPerFrame={MaxPacketsPerFrame} " +
           $"backoff={ReconnectInitialSeconds}-{ReconnectMaxSeconds}s " +
           $"password={MaskedPassword()}";

    private string MaskedPassword()
        => string.IsNullOrEmpty(Password)
            ? "<unset>"
            : "<set:" + Password.Length.ToString(CultureInfo.InvariantCulture) + ">";
}
