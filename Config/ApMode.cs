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

    public static bool Enabled { get; private set; }
    public static string Seed { get; private set; } = string.Empty;
    public static bool IsArmed { get; private set; }
    public static string InvalidReason { get; private set; } = string.Empty;

    public static void Initialize(ApConfig config)
    {
        Enabled = config.EnableArchipelago.Value;
        Seed = (config.Seed.Value ?? string.Empty).Trim();
        IsArmed = false;
        InvalidReason = string.Empty;

        if (!Enabled)
        {
            ApLog.Info("Mode", "Archipelago mode disabled; vanilla save paths are unchanged.");
            return;
        }

        if (!IsValidSeed(Seed, out var reason))
        {
            InvalidReason = reason;
            ApLog.Error(
                "Mode",
                $"Archipelago mode is enabled but the seed is invalid ({reason}); " +
                "AP save isolation will refuse to arm. Set General/Seed to the room seed.");
            return;
        }

        IsArmed = true;
        ApLog.Info("Mode", $"Archipelago mode armed with seed '{Seed}'.");
    }

    /// <summary>
    /// True when the live config already names a different seed than the one this
    /// process armed. The namespace cannot move mid-session; #89 uses this for the
    /// "restart required" warning.
    /// </summary>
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
