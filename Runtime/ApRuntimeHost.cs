using System;
using System.Collections.Concurrent;
using BbEeArchipelagoMod.Config;
using BbEeArchipelagoMod.Saves;
using UnityEngine;

namespace BbEeArchipelagoMod.Runtime;

/// <summary>
/// MonoBehaviour runtime host. BepInEx's <see cref="BepInEx.Unity.IL2CPP.BasePlugin"/>
/// is not a Unity object, so the mod creates this persistent component from
/// <see cref="Plugin.Load"/>. It owns the main-thread queue, the hotkey poll and the
/// external JS loader; later issues attach their watchers and UI to it.
/// </summary>
public sealed class ApRuntimeHost : MonoBehaviour
{
    private const int MainThreadBudgetPerFrame = 64;
    private static readonly ConcurrentQueue<Action> PendingMainThread = new();

    private static ApConfig? _pendingConfig;
    private bool _disposed;
    private bool _started;

    public static ApRuntimeHost? Instance { get; private set; }
    public static ApJsLoader? JsLoader { get; private set; }

    /// <summary>Called by <see cref="Plugin.Load"/> before <c>AddComponent</c>.</summary>
    public static void Configure(ApConfig config) => _pendingConfig = config;

    /// <summary>
    /// Queues work for the Unity main thread. Socket callbacks and background
    /// workers must use this instead of touching game objects directly.
    /// </summary>
    public static void Post(Action action)
    {
        if (action == null)
            return;

        PendingMainThread.Enqueue(action);
    }

    /// <summary>Destroys the host and releases its services. Safe to call twice.</summary>
    public static void Shutdown()
    {
        var instance = Instance;
        if (instance == null)
        {
            DisposeServices();
            return;
        }

        try
        {
            instance.Dispose();
        }
        catch (Exception exception)
        {
            ApLog.Exception("Runtime", "host dispose failed", exception);
        }

        if (Instance == instance)
            Instance = null;

        try
        {
            Destroy(instance.gameObject);
        }
        catch (Exception exception)
        {
            ApLog.Exception("Runtime", "host destroy failed", exception);
        }
    }

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            ApLog.Warn("Runtime", "duplicate ApRuntimeHost; destroying the new instance.");
            Destroy(gameObject);
            return;
        }

        Instance = this;
        DontDestroyOnLoad(gameObject);

        try
        {
            JsLoader = new ApJsLoader(ApPaths.PluginDirectory);
            JsLoader.Refresh();
            // The shipped marker is required: it proves the external js/ folder made it
            // through packaging. Feature modules call Require() for their own files.
            JsLoader.Require("foundation.js");
        }
        catch (Exception exception)
        {
            ApLog.Exception("Runtime", "JS loader creation failed", exception);
        }

        RegisterDiagnosticsHotkey();
        ApLog.Info("Runtime", $"host ready at {DateTimeOffset.UtcNow:O}");
    }

    private void Update()
    {
        if (_disposed)
            return;

        if (!_started)
        {
            _started = true;
            ApDiagnostics.LogSummary("first frame");
        }

        try
        {
            ApSaveIsolation.Tick();
            ApHotkeys.Poll();
            DrainMainThreadQueue();
        }
        catch (Exception exception)
        {
            // Never let an exception escape Update into Unity.
            ApLog.Exception("Runtime", "Update failed", exception);
        }
    }

    private void OnDestroy()
    {
        Dispose();
        if (Instance == this)
            Instance = null;
    }

    private void Dispose()
    {
        if (_disposed)
            return;

        _disposed = true;

        try
        {
            ApHotkeys.Clear();
            ApGuards.SetBreedRunProbe(null);
            ApGuards.SetTitleScreenProbe(null);
            ApGuards.SetGameReadyProbe(null);
            ApGuards.SetModalUiProbe(null);
        }
        catch (Exception exception)
        {
            ApLog.Exception("Runtime", "hotkey cleanup failed", exception);
        }

        DisposeServices();
        ApLog.Info("Runtime", "host disposed");
    }

    private static void DisposeServices()
    {
        try
        {
            JsLoader?.Dispose();
        }
        catch (Exception exception)
        {
            ApLog.Exception("Runtime", "JS loader dispose failed", exception);
        }
        finally
        {
            JsLoader = null;
            PendingMainThread.Clear();
        }
    }

    private static void DrainMainThreadQueue()
    {
        for (var processed = 0; processed < MainThreadBudgetPerFrame; processed++)
        {
            if (!PendingMainThread.TryDequeue(out var action))
                return;

            try
            {
                action();
            }
            catch (Exception exception)
            {
                ApLog.Exception("Runtime", "main-thread action failed", exception);
            }
        }
    }

    private static void RegisterDiagnosticsHotkey()
    {
        var configured = _pendingConfig?.Hotkey.Value;
        if (!ApHotkeys.TryParse(configured, out var key))
        {
            ApLog.Warn("Hotkey", $"invalid UI/Hotkey '{configured}'; falling back to F1.");
            key = KeyCode.F1;
        }

        // #88 replaces this registration with the read-only details panel. The guard
        // plumbing is exercised here so later keys can opt into scene/mode checks.
        ApHotkeys.Register(
            "core.diagnostics",
            key,
            () => ApDiagnostics.LogSummary("hotkey"),
            ApGuards.NotBlockedByModal);
    }
}
