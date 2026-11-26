using System;
using System.Collections.Generic;
using System.IO;
using BbEeArchipelagoMod.Runtime;

namespace BbEeArchipelagoMod.Config;

/// <summary>
/// Immutable-at-boot snapshot of AP mode. It is filled from the BepInEx config in
/// <see cref="Plugin.Load"/>, before the game resolves account paths, and is read by
/// the save-isolation hooks (#71) without touching the live <see cref="ApConfig"/>.
/// </summary>
public static class ApMode
{
    private static readonly HashSet<string> ReservedWindowsNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "CON", "PRN", "AUX", "NUL",
        "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9",
        "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9"
    };

    /// <summary>
    /// Shared staging namespace used before the AP server has provided its seed.
    /// </summary>
    public const string PendingSeed = "_pending";

    public static bool Enabled { get; private set; }
    public static string Seed { get; private set; } = string.Empty;
    public static bool IsArmed { get; private set; }
    public static string InvalidReason { get; private set; } = string.Empty;

    /// <summary>True when the active namespace is the pre-login staging tree.</summary>
    public static bool IsPendingSeed
        => Enabled && string.Equals(Seed, PendingSeed, StringComparison.Ordinal);

    /// <summary>
    /// Set when the in-process reset could not run (for example the JS runtime was
    /// unavailable). F1 shows the restart marker until the next launch.
    /// </summary>
    public static bool RestartRequired { get; private set; }
    public static string RestartReason { get; private set; } = string.Empty;

    public static void Initialize(ApConfig config)
    {
        // AP is active when a slot is configured. The seed is recovered from the
        // server after login and cached by the client.
        Enabled = !string.IsNullOrWhiteSpace(config.SlotName.Value);
        Seed = (config.Seed.Value ?? string.Empty).Trim();
        IsArmed = false;
        InvalidReason = string.Empty;
        RestartRequired = false;
        RestartReason = string.Empty;

        if (!Enabled)
        {
            ApLog.Info("Mode", "no slot configured; Archipelago is inactive and vanilla save paths are unchanged.");
            return;
        }

        IsArmed = true;

        if (!IsValidSeed(Seed, out var reason))
        {
            InvalidReason = reason;
            Seed = PendingSeed;
            ApLog.Info(
                "Mode",
                $"no cached server seed ({reason}); using the staging namespace " +
                $"Ap/{PendingSeed}/ until the client connects.");
            return;
        }

        ApLog.Info("Mode", $"Archipelago mode armed with cached server seed '{Seed}'.");
    }

    /// <summary>
    /// Applies the server/seed state after the save namespace has been switched or the
    /// AP client learned the server seed (#72/#89).
    /// </summary>
    public static bool TryApplyRuntimeSettings(bool enabled, string? seed, out string reason)
    {
        var normalized = (seed ?? string.Empty).Trim();

        if (enabled && normalized.Length == 0)
            normalized = PendingSeed;

        if (enabled && !IsValidSeed(normalized, out reason))
            return false;

        Enabled = enabled;
        Seed = normalized;
        IsArmed = enabled;
        InvalidReason = string.Empty;
        ClearRestartRequired();

        ApLog.Info(
            "Mode",
            enabled
                ? $"Archipelago mode re-armed in-process with seed '{Seed}'."
                : "Archipelago mode disabled in-process; vanilla save paths restored.");

        reason = string.Empty;
        return true;
    }

    public static void MarkRestartRequired(string reason)
    {
        RestartRequired = true;
        RestartReason = reason ?? string.Empty;
        ApLog.Warn("Mode", $"restart required: {RestartReason}");
    }

    public static void ClearRestartRequired()
    {
        RestartRequired = false;
        RestartReason = string.Empty;
    }

    /// <summary>True when the cached seed differs from the active runtime seed.</summary>
    public static bool IsSeedChanged(string? configuredSeed)
        => Enabled
           && !string.Equals(
               (configuredSeed ?? string.Empty).Trim(),
               Seed,
               StringComparison.Ordinal);

    /// <summary>
    /// Validates a seed as a single, safe path segment. The strict whitelist also
    /// rejects Windows-reserved names because the game ships a Windows build.
    /// </summary>
    public static bool IsValidSeed(string? seed, out string reason)
    {
        seed = seed?.Trim();

        if (string.IsNullOrEmpty(seed))
        {
            reason = "missing";
            return false;
        }

        if (seed.Length > 64)
        {
            reason = "longer than 64 characters";
            return false;
        }

        if (seed is "." or "..")
        {
            reason = "dot segments are not allowed";
            return false;
        }

        if (ReservedWindowsNames.Contains(seed))
        {
            reason = "reserved Windows file name";
            return false;
        }

        foreach (var character in seed)
        {
            if (character is >= 'a' and <= 'z' or >= 'A' and <= 'Z' or >= '0' and <= '9' or '-' or '_' or '.')
                continue;

            reason = character is '/' or '\\'
                ? "path separators are not allowed"
                : $"character U+{(int)character:X4} is not allowed";
            return false;
        }

        if (seed.EndsWith('.'))
        {
            reason = "a trailing dot is not allowed";
            return false;
        }

        if (Path.GetFileName(seed) != seed)
        {
            reason = "not a single path segment";
            return false;
        }

        reason = string.Empty;
        return true;
    }
}
