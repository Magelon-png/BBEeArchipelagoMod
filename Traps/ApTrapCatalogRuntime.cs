using System;
using BbEeArchipelagoMod.Data;
using BbEeArchipelagoMod.Runtime;

namespace BbEeArchipelagoMod.Traps;

/// <summary>
/// Process-lifetime holder for the embedded/overridable <c>traps.json</c>. Loading is
/// explicit so the parser can stay pure for the test project.
/// </summary>
public static class ApTrapCatalogRuntime
{
    private static readonly object Sync = new();
    private static ApTrapCatalog? _catalog;
    private static string _lastError = string.Empty;

    public static ApTrapCatalog? Current
    {
        get
        {
            lock (Sync)
                return _catalog;
        }
    }

    public static string LastError
    {
        get
        {
            lock (Sync)
                return _lastError;
        }
    }

    public static ApTrapCatalog? EnsureLoaded()
    {
        lock (Sync)
        {
            if (_catalog != null)
                return _catalog;

            try
            {
                var text = ApDataFiles.ReadText(ApDataFiles.TrapsFile);
                _catalog = ApTrapCatalog.Parse(text, out var warnings);
                _lastError = string.Empty;
                ApLog.Info("Traps", $"trap catalog loaded traps={_catalog.Traps.Count}");
                foreach (var warning in warnings)
                    ApLog.Warn("Traps", warning);
                return _catalog;
            }
            catch (Exception exception)
            {
                _lastError = $"{exception.GetType().Name}: {exception.Message}";
                // The 1 Hz watcher retries the load on every poll; a broken catalog is a
                // persistent condition, so the repeated failure is rate-limited (F1 keeps
                // `catalogUnavailable` and `LastError` on every attempt).
                ApLog.RateLimited(
                    "traps-catalog-load",
                    TimeSpan.FromSeconds(30),
                    "Traps",
                    $"the trap catalog could not be loaded: {_lastError}");
                return null;
            }
        }
    }

    public static void Reset()
    {
        lock (Sync)
        {
            _catalog = null;
            _lastError = string.Empty;
        }
    }
}
