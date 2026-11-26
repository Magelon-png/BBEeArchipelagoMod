using System;
using System.IO;
using BbEeArchipelagoMod.Config;
using BbEeArchipelagoMod.Runtime;
using NOAH.Asset;

namespace BbEeArchipelagoMod.Saves;

/// <summary>
/// Per-seed save namespace (<c>Ap/&lt;seed&gt;/</c>) and the relative-key rewrite
/// used by the account-writable-path hooks (discovery 06 §3.3/§4).
/// </summary>
/// <remarks>
/// The namespace is fixed at boot from <see cref="ApMode.Seed"/>; changing the seed
/// therefore requires a game restart. Nothing here composes an absolute path: the
/// game's own <see cref="AssetManagerBase"/> helpers resolve the account root, so the
/// platform directory and the account id keep their native form.
/// </remarks>
public static class ApSavePaths
{
    /// <summary>Top-level folder under the account root that holds every AP seed.</summary>
    public const string NamespaceRoot = "Ap";

    // Save-tree keys that may be redirected. "Settings/" is deliberately absent: it is
    // account-scoped but is not save data and must stay shared (discovery 06 §3.1).
    private static readonly string[] SaveRoots =
    {
        "Save/", "Save\\",
        "Backup/", "Backup\\",
        "ColdBackup/", "ColdBackup\\",
        "Debug/", "Debug\\"
    };

    private const string PlayerDataKey = "PlayerData";

    private static bool _configured;
    private static string _seed = string.Empty;
    private static string _prefix = string.Empty;

    public static bool IsConfigured => _configured;

    /// <summary>The seed that owns the active namespace, or empty when inactive.</summary>
    public static string Seed => _seed;

    /// <summary>Relative prefix (for example <c>Ap/123456/</c>) or empty when inactive.</summary>
    public static string Prefix => _prefix;

    /// <summary>Relative namespace root (<c>Ap/&lt;seed&gt;/</c>) or empty when inactive.</summary>
    public static string RelativeRoot => _configured ? $"{NamespaceRoot}/{_seed}/" : string.Empty;

    /// <summary>
    /// Configures the namespace once, at <see cref="Plugin.Load"/> time. An empty or
    /// unsafe seed is rejected so the rewrite can never escape <c>Ap/</c>.
    /// </summary>
    public static bool Configure(string? seed, out string reason)
    {
        seed = seed?.Trim();

        if (_configured)
        {
            if (string.Equals(_seed, seed, StringComparison.Ordinal))
            {
                reason = string.Empty;
                return true;
            }

            reason = "the save namespace is fixed at boot; restart the game to change the seed";
            ApLog.Error(
                "Save",
                $"seed change ignored ('{_seed}' -> '{seed ?? "<unset>"}'): {reason}.");
            return false;
        }

        if (!ApMode.IsValidSeed(seed, out var invalid))
        {
            reason = $"invalid seed ({invalid})";
            ApLog.Error("Save", $"cannot configure the save namespace: {reason}.");
            return false;
        }

        _seed = seed!;
        _prefix = $"{NamespaceRoot}/{_seed}/";
        _configured = true;
        reason = string.Empty;

        ApLog.Info("Save", $"save namespace configured: {_prefix} (relative to the account root).");
        return true;
    }

    /// <summary>
    /// Switches the namespace at runtime after the login/server seed changed (#89/#72).
    /// The caller must be on the Unity main thread, before the game reload reads the
    /// new tree.
    /// </summary>
    public static bool Reconfigure(string? seed, out string reason)
    {
        seed = seed?.Trim();

        if (!ApMode.IsValidSeed(seed, out var invalid))
        {
            reason = $"invalid seed ({invalid})";
            return false;
        }

        _seed = seed!;
        _prefix = $"{NamespaceRoot}/{_seed}/";
        _configured = true;
        reason = string.Empty;

        ApLog.Info("Save", $"save namespace reconfigured: {_prefix} (relative to the account root).");
        return true;
    }

    /// <summary>Returns to vanilla paths when AP mode is disabled in-process.</summary>
    public static void Disable()
    {
        if (!_configured)
            return;

        ApLog.Info("Save", "save namespace disabled; relative paths use the vanilla tree.");
        _configured = false;
        _seed = string.Empty;
        _prefix = string.Empty;
    }

    /// <summary>Drops the namespace. Only used on plugin unload.</summary>
    public static void Reset()
    {
        _configured = false;
        _seed = string.Empty;
        _prefix = string.Empty;
    }

    /// <summary>
    /// Rewrites an account-relative key. Returns the input unchanged when AP mode is
    /// inactive, when the key is outside the save-tree allowlist, or when it already
    /// carries the namespace (idempotent for internal resolution calls).
    /// </summary>
    public static string Rewrite(string? relativePath)
    {
        if (string.IsNullOrEmpty(relativePath))
            return relativePath ?? string.Empty;

        if (!_configured || IsAlreadyNamespaced(relativePath))
            return relativePath;

        if (string.Equals(relativePath, PlayerDataKey, StringComparison.Ordinal))
            return _prefix + relativePath;

        foreach (var root in SaveRoots)
        {
            if (relativePath.StartsWith(root, StringComparison.Ordinal))
                return _prefix + relativePath;
        }

        return relativePath;
    }

    /// <summary>
    /// Resolves the absolute per-seed folder through the game's own account helper.
    /// Returns false while the account root is not ready; the caller retries.
    /// </summary>
    public static bool TryResolveApRoot(out string apRoot)
    {
        apRoot = string.Empty;

        if (!_configured)
            return false;

        if (!TryResolveAccountRoot(out var accountRoot))
            return false;

        // The seed is a validated single path segment, so Path.Combine cannot
        // escape the account root. The account root itself is game-owned.
        apRoot = Path.Combine(accountRoot, NamespaceRoot, _seed);
        return true;
    }

    /// <summary>
    /// Resolves the game's account root (the parent of <c>Ap/</c>) with the same
    /// helper the game uses, so the caller can mirror the vanilla save skeleton.
    /// </summary>
    public static bool TryResolveAccountRoot(out string accountRoot)
    {
        accountRoot = string.Empty;

        try
        {
            if (!AssetManagerBase.TryGetAccountWritablePath(string.Empty, out var root)
                || string.IsNullOrEmpty(root))
            {
                return false;
            }

            accountRoot = root;
            return true;
        }
        catch (Exception exception)
        {
            ApLog.Exception("Save", "failed to resolve the account root", exception);
            return false;
        }
    }

    private static bool IsAlreadyNamespaced(string relativePath)
        => relativePath.StartsWith(_prefix, StringComparison.Ordinal)
           || string.Equals(relativePath, NamespaceRoot, StringComparison.Ordinal)
           || relativePath.StartsWith(NamespaceRoot + "/", StringComparison.Ordinal)
           || relativePath.StartsWith(NamespaceRoot + "\\", StringComparison.Ordinal);
}
