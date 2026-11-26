using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using BbEeArchipelagoMod.Client;
using BbEeArchipelagoMod.Data;
using BbEeArchipelagoMod.Runtime;
using BbEeArchipelagoMod.UI;

namespace BbEeArchipelagoMod.Dlc;

/// <summary>Outcome of the connect-time DLC entitlement check (#73).</summary>
public enum ApDlcCheckStatus
{
    /// <summary>Everything the seed needs is installed (or cannot be verified on this platform).</summary>
    Ok,

    /// <summary><c>SdkManager</c> is not ready yet; the client should retry after a backoff.</summary>
    NotReady,

    /// <summary>The native entitlement call failed; the client should back off, then block.</summary>
    CheckFailed,

    /// <summary>A character pack required by this seed is missing. Blocking.</summary>
    Missing
}

/// <summary>One pack considered by the check.</summary>
public sealed class ApDlcPackState
{
    public ApDlcPackState(
        ApDlcPack pack,
        bool neededBySeed,
        bool declared,
        ApDlcPlatform platform,
        bool hasStoreId,
        ulong storeId,
        bool installed)
    {
        Pack = pack;
        NeededBySeed = neededBySeed;
        Declared = declared;
        Platform = platform;
        HasStoreId = hasStoreId;
        StoreId = storeId;
        Installed = installed;
    }

    public ApDlcPack Pack { get; }
    public bool NeededBySeed { get; }
    public bool Declared { get; }
    public ApDlcPlatform Platform { get; }
    public bool HasStoreId { get; }
    public ulong StoreId { get; }
    public bool Installed { get; }
}

/// <summary>The result of <see cref="ApDlcEntitlement.Check"/>.</summary>
public sealed class ApDlcCheckResult
{
    public ApDlcCheckResult(
        ApDlcCheckStatus status,
        string message,
        string details,
        IReadOnlyList<ApDlcPackState> packs)
    {
        Status = status;
        Message = message ?? string.Empty;
        Details = details ?? string.Empty;
        Packs = packs ?? Array.Empty<ApDlcPackState>();
    }

    public ApDlcCheckStatus Status { get; }
    public string Message { get; }
    public string Details { get; }
    public IReadOnlyList<ApDlcPackState> Packs { get; }

    public bool IsBlocking
        => Status is ApDlcCheckStatus.Missing or ApDlcCheckStatus.CheckFailed;

    public IReadOnlyList<ApDlcPackState> MissingNeeded
        => Packs.Where(state => state.NeededBySeed && state.HasStoreId && !state.Installed).ToArray();

    public IReadOnlyList<ApDlcPackState> MissingDeclared
        => Packs.Where(state => state.Declared && !state.NeededBySeed && state.HasStoreId && !state.Installed)
            .ToArray();

    public IReadOnlyList<ApDlcPackState> UnverifiableNeeded
        => Packs.Where(state => state.NeededBySeed && !state.HasStoreId).ToArray();
}

/// <summary>
/// Authoritative character-DLC entitlement check (discovery 21 §7.3). It runs on the
/// Unity main thread because <c>SdkManager.IsDlcInstalled</c> is a native platform call,
/// blocks the AP session before any item/save work when a needed pack is missing, and
/// never grants or forces an actor. Installed DLC alone never satisfies an AP character
/// item (#75 enforces the item gate).
/// </summary>
public static class ApDlcEntitlement
{
    private static readonly object Sync = new();
    private static ApDlcCatalog? _catalog;
    private static string _loadError = string.Empty;

    public static ApDlcCatalog? Catalog => _catalog;
    public static string LoadError => _loadError;

    /// <summary>Loads and validates the shipped/overridden DLC table once.</summary>
    public static bool EnsureCatalog()
    {
        lock (Sync)
        {
            if (_catalog != null)
                return true;

            if (!string.IsNullOrEmpty(_loadError))
                return false;

            try
            {
                var json = ApDataFiles.ReadText(ApDlcCatalog.FileName);
                if (!ApDlcCatalog.TryParse(json, out var catalog, out var error))
                {
                    _loadError = error;
                    ApLog.Error("DLC", $"DLC table rejected: {error}");
                    return false;
                }

                _catalog = catalog;
                _loadError = string.Empty;
                ApLog.Info(
                    "DLC",
                    $"catalog loaded packs={catalog.Packs.Count} " +
                    $"tags=[{string.Join(",", catalog.Tags.OrderBy(tag => tag, StringComparer.Ordinal))}]");
                return true;
            }
            catch (Exception exception)
            {
                _loadError = $"{exception.GetType().Name}: {exception.Message}";
                ApLog.Exception("DLC", "DLC table could not be loaded", exception);
                return false;
            }
        }
    }

    /// <summary>
    /// Checks every pack the seed uses and every pack the YAML declared. Must be called
    /// on the Unity main thread.
    /// </summary>
    public static ApDlcCheckResult Check(ApSlotData slot)
    {
        if (slot == null)
            return Failure(ApDlcCheckStatus.CheckFailed, "the slot_data contract is unavailable", "DLC check failed: no slot_data.");

        if (!EnsureCatalog())
        {
            return Failure(
                ApDlcCheckStatus.CheckFailed,
                $"the DLC data file is unavailable ({_loadError})",
                $"The mod's DLC data file could not be read: {_loadError}");
        }

        if (!ApRuntimeHost.IsMainThread)
        {
            return Failure(
                ApDlcCheckStatus.NotReady,
                "the DLC entitlement check must run on the Unity main thread",
                "DLC check deferred: it must run on the Unity main thread.");
        }

        SdkManager sdk;
        try
        {
            sdk = SdkManager.Instance;
        }
        catch (Exception exception)
        {
            return Failure(
                ApDlcCheckStatus.CheckFailed,
                $"SdkManager is unavailable ({exception.GetType().Name}: {exception.Message})",
                "The game's platform SDK is unavailable; DLC ownership cannot be verified.");
        }

        if (sdk == null || !sdk.IsInitialized())
        {
            return Failure(
                ApDlcCheckStatus.NotReady,
                "SdkManager is not initialized yet",
                "The platform SDK is not ready yet; the DLC check will retry.");
        }

        ApDlcPlatform platform;
        try
        {
            var platformValue = sdk.Platform;
            if (platformValue == DistributePlatform.None)
            {
                return Failure(
                    ApDlcCheckStatus.NotReady,
                    "the store platform is not initialized yet",
                    "The store platform is not ready yet; the DLC check will retry.");
            }

            platform = MapPlatform(platformValue);
        }
        catch (Exception exception)
        {
            return Failure(
                ApDlcCheckStatus.CheckFailed,
                $"the platform identifier failed ({exception.GetType().Name}: {exception.Message})",
                "The game's store platform could not be identified; DLC ownership cannot be verified.");
        }

        var catalog = _catalog!;
        var entitled = new HashSet<int>(slot.Characters) { slot.StartingCharacter };
        var declaredTags = new HashSet<string>(slot.Options.DlcOwned, StringComparer.Ordinal);
        var states = new List<ApDlcPackState>();

        foreach (var pack in catalog.Packs)
        {
            var needed = entitled.Contains(pack.ActorId);
            var declared = declaredTags.Contains(pack.Tag);
            if (!needed && !declared)
                continue;

            if (!pack.TryGetStoreId(platform, out var storeId))
            {
                states.Add(new ApDlcPackState(pack, needed, declared, platform, false, 0, false));
                continue;
            }

            bool installed;
            try
            {
                installed = sdk.IsDlcInstalled(storeId);
            }
            catch (Exception exception)
            {
                return Failure(
                    ApDlcCheckStatus.CheckFailed,
                    $"the store entitlement call failed for {pack.Character} " +
                    $"({exception.GetType().Name}: {exception.Message})",
                    $"{pack.Character}: the store entitlement call failed.\n" +
                    $"{exception.GetType().Name}: {exception.Message}");
            }

            states.Add(new ApDlcPackState(pack, needed, declared, platform, true, storeId, installed));
        }

        var missingNeeded = states.Where(state => state.NeededBySeed && state.HasStoreId && !state.Installed).ToArray();
        if (missingNeeded.Length > 0)
        {
            var details = BuildDetails(missingNeeded);
            var names = string.Join(", ", missingNeeded.Select(state => state.Pack.Character));
            ApLog.Error(
                "DLC",
                $"missing character DLC platform={ApDlcCatalog.PlatformDisplayName(platform)} " +
                $"packs=[{string.Join(",", missingNeeded.Select(state => state.Pack.DescribeStoreId(platform)))}] " +
                $"actors=[{string.Join(",", missingNeeded.Select(state => state.Pack.ActorId))}]");

            return new ApDlcCheckResult(
                ApDlcCheckStatus.Missing,
                $"missing character DLC: {names}",
                details,
                states);
        }

        var missingDeclared = states.Where(state => state.Declared && !state.NeededBySeed && state.HasStoreId && !state.Installed).ToArray();
        if (missingDeclared.Length > 0)
        {
            ApLog.Warn(
                "DLC",
                $"declared DLC is not installed but is not used by this seed: " +
                $"[{string.Join(",", missingDeclared.Select(state => state.Pack.Tag))}]");
            ApUiEvents.ShowDlcDeclaredMissing(
                string.Join(", ", missingDeclared.Select(state => state.Pack.Character)));
        }

        var unverifiable = states.Where(state => state.NeededBySeed && !state.HasStoreId).ToArray();
        if (unverifiable.Length > 0)
        {
            ApLog.Warn(
                "DLC",
                $"cannot verify character DLC on platform " +
                $"{ApDlcCatalog.PlatformDisplayName(platform)} (no store id in the mod's data): " +
                $"[{string.Join(",", unverifiable.Select(state => state.Pack.Tag))}]. Allowing the session.");
        }

        return new ApDlcCheckResult(
            ApDlcCheckStatus.Ok,
            $"DLC entitlement ok platform={ApDlcCatalog.PlatformDisplayName(platform)}",
            string.Empty,
            states);
    }

    /// <summary>
    /// Re-check used before granting a DLC character item (#75). A non-DLC actor is
    /// always allowed. A platform with no known store id is allowed with a warning
    /// because ownership cannot be proven from the PC tables.
    /// </summary>
    public static bool IsActorEntitled(int actorId, out string reason)
    {
        reason = string.Empty;

        if (!EnsureCatalog())
        {
            reason = $"the DLC data file is unavailable ({_loadError})";
            return false;
        }

        if (!_catalog!.TryGetByActor(actorId, out var pack))
            return true;

        if (!ApRuntimeHost.IsMainThread)
        {
            reason = "the DLC check must run on the Unity main thread";
            return false;
        }

        try
        {
            var sdk = SdkManager.Instance;
            if (sdk == null || !sdk.IsInitialized())
            {
                reason = "SdkManager is not initialized";
                return false;
            }

            var platform = MapPlatform(sdk.Platform);
            if (platform == ApDlcPlatform.Unknown)
            {
                reason = "the store platform is not identified yet";
                return false;
            }

            if (!pack.TryGetStoreId(platform, out var storeId))
            {
                ApLog.Warn(
                    "DLC",
                    $"cannot verify {pack.Character} on {ApDlcCatalog.PlatformDisplayName(platform)}; " +
                    "no store id is known.");
                return true;
            }

            if (sdk.IsDlcInstalled(storeId))
                return true;

            reason = $"{pack.Character} requires {pack.PackName} ({pack.DescribeStoreId(platform)})";
            return false;
        }
        catch (Exception exception)
        {
            reason = $"{exception.GetType().Name}: {exception.Message}";
            return false;
        }
    }

    /// <summary>Shows the blocking DLC dialog; Yes opens the first missing pack page.</summary>
    public static void ShowBlockingDialog(ApDlcCheckResult result)
    {
        if (result == null || !result.IsBlocking)
            return;

        var first = result.MissingNeeded.FirstOrDefault();
        if (first == null)
        {
            ApUiEvents.ShowDlcMissing(result.Details, null);
            return;
        }

        ApUiEvents.ShowDlcMissing(
            result.Details,
            ok =>
            {
                ApLog.Info("DLC", $"DLC dialog result ok={ok}");
                if (ok)
                    OpenStorePage(first);
            });
    }

    private static void OpenStorePage(ApDlcPackState state)
    {
        if (!state.HasStoreId)
            return;

        try
        {
            var sdk = SdkManager.Instance;
            if (sdk == null)
                return;

            sdk.LaunchSdkBrowser(
                SdkInterface.LaunchBrowserType.OpenDlcPage,
                state.StoreId.ToString(CultureInfo.InvariantCulture),
                string.Empty);
            ApLog.Info(
                "DLC",
                $"opened store page for {state.Pack.Character} " +
                $"({state.Pack.DescribeStoreId(state.Platform)})");
        }
        catch (Exception exception)
        {
            ApLog.Warn(
                "DLC",
                $"could not open the store page for {state.Pack.Character}: " +
                $"{exception.GetType().Name}: {exception.Message}; trying install.");
            try
            {
                SdkManager.Instance?.TryInstallDlc(state.StoreId);
            }
            catch (Exception installException)
            {
                ApLog.Warn(
                    "DLC",
                    $"could not request install for {state.Pack.Character}: " +
                    $"{installException.GetType().Name}: {installException.Message}");
            }
        }
    }

    private static string BuildDetails(IReadOnlyList<ApDlcPackState> missing)
    {
        var builder = new StringBuilder();
        foreach (var state in missing)
        {
            if (builder.Length > 0)
                builder.Append('\n');

            builder.Append("  - ")
                .Append(state.Pack.Character)
                .Append(" - ")
                .Append(state.Pack.PackName)
                .Append(" (")
                .Append(state.Pack.DescribeStoreId(state.Platform))
                .Append(')');
        }

        return builder.ToString();
    }

    private static ApDlcCheckResult Failure(ApDlcCheckStatus status, string message, string details)
        => new(status, message, details, Array.Empty<ApDlcPackState>());

    private static ApDlcPlatform MapPlatform(DistributePlatform platform)
        => platform switch
        {
            DistributePlatform.Steam => ApDlcPlatform.Steam,
            DistributePlatform.SteamChina => ApDlcPlatform.SteamChina,
            DistributePlatform.Wegame => ApDlcPlatform.Wegame,
            DistributePlatform.TaptapPc => ApDlcPlatform.TaptapPc,
            DistributePlatform.PlayStation => ApDlcPlatform.PlayStation,
            DistributePlatform.NintendoSwitch => ApDlcPlatform.NintendoSwitch,
            DistributePlatform.Xbox => ApDlcPlatform.Xbox,
            DistributePlatform.Mobile => ApDlcPlatform.Mobile,
            DistributePlatform.HarmonyPc => ApDlcPlatform.HarmonyPc,
            _ => ApDlcPlatform.Unknown
        };
}
