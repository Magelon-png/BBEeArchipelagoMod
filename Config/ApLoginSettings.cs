using System;

namespace BbEeArchipelagoMod.Config;

/// <summary>
/// One editable snapshot of the login screen (#89). The seed and DeathLink are not
/// part of it: the AP server provides both after login (#72). AP is active when the
/// slot name is set; an empty slot disables Archipelago at the next launch.
/// </summary>
public sealed record ApLoginSettings(
    string Host,
    int Port,
    bool UseTls,
    string SlotName,
    string Password)
{
    public static ApLoginSettings FromConfig(ApConfig config)
        => new(
            config.Host.Value ?? string.Empty,
            config.Port.Value,
            config.UseTls.Value,
            config.SlotName.Value ?? string.Empty,
            ApSecrets.Password);

    public bool IsActive => NormalizedSlot.Length > 0;

    public string NormalizedHost => (Host ?? string.Empty).Trim();
    public string NormalizedSlot => (SlotName ?? string.Empty).Trim();

    /// <summary>
    /// Validates the login draft. Returns a string-table key and an optional detail.
    /// An empty slot is allowed: it means "do not use Archipelago".
    /// </summary>
    public bool TryValidate(out ApLoginValidationError? error)
    {
        var host = NormalizedHost;
        var slot = NormalizedSlot;
        var password = Password ?? string.Empty;

        if (Port < 1 || Port > 65535)
        {
            error = new ApLoginValidationError("Server", "login.error.port_range", null);
            return false;
        }

        if (password.Length > 128)
        {
            error = new ApLoginValidationError("Password", "login.error.password_length", null);
            return false;
        }

        if (host.Length == 0)
        {
            if (IsActive)
            {
                error = new ApLoginValidationError("Server", "login.error.server_required", null);
                return false;
            }
        }
        else if (!IsValidHost(host))
        {
            error = new ApLoginValidationError("Server", "login.error.server_invalid", null);
            return false;
        }

        if (slot.Length > 64 || ContainsControl(slot))
        {
            error = new ApLoginValidationError("SlotName", "login.error.slot_invalid", null);
            return false;
        }

        error = null;
        return true;
    }

    private static bool IsValidHost(string host)
    {
        if (host.Length > 128)
            return false;

        if (host.Contains("://", StringComparison.Ordinal)
            || host.Contains('/')
            || host.Contains('\\')
            || ContainsControl(host))
        {
            return false;
        }

        foreach (var character in host)
        {
            if (char.IsWhiteSpace(character))
                return false;
        }

        return true;
    }

    private static bool ContainsControl(string? value)
    {
        if (string.IsNullOrEmpty(value))
            return false;

        foreach (var character in value)
        {
            if (char.IsControl(character))
                return true;
        }

        return false;
    }
}

public sealed record ApLoginValidationError(string Field, string StringKey, string? Detail);
