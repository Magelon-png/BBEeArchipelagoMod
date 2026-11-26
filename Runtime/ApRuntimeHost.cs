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
    private static int _mainThreadId = -1;
    private bool _disposed;
    private bool _started;

    private Action<string>? _sceneLoadedAction;
    private Action<string>? _sceneUnloadedAction;
    private NOAH.Scene.SceneManager.SceneEvent? _sceneLoadedEvent;
    private NOAH.Scene.SceneManager.SceneEvent? _sceneUnloadedEvent;

    public static ApRuntimeHost? Instance { get; private set; }
    public static ApJsLoader? JsLoader { get; private set; }

    /// <summary>True when the caller is the Unity main thread (the JS/save thread).</summary>
    public static bool IsMainThread
        => _mainThreadId >= 0 && Environment.CurrentManagedThreadId == _mainThreadId;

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
        _mainThreadId = Environment.CurrentManagedThreadId;

        ApEventBus.Initialize();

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

        if (JsLoader != null)
            ApJsBridge.Initialize(JsLoader);

        SubscribeScenes();
        RegisterGateProbes();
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
            ApJsBridge.Tick();
            GameGate.Tick();
            ApWatchers.Tick(Time.unscaledTimeAsDouble);
            ApHotkeys.Poll();
            ApEventBus.Drain(HandleApEvent);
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
            UnsubscribeScenes();
            ApHotkeys.Clear();
            ApGuards.SetBreedRunProbe(null);
            ApGuards.SetTitleScreenProbe(null);
            ApGuards.SetGameReadyProbe(null);
            ApGuards.SetModalUiProbe(null);
        }
        catch (Exception exception)
        {
            ApLog.Exception("Runtime", "hotkey/scene cleanup failed", exception);
        }

        DisposeServices();
        ApLog.Info("Runtime", "host disposed");
    }

    private static void DisposeServices()
    {
        try
        {
            ApJsBridge.Shutdown();
            GameGate.Shutdown();
            ApWatchers.Clear();
            ApEventBus.Shutdown();
        }
        catch (Exception exception)
        {
            ApLog.Exception("Runtime", "module shutdown failed", exception);
        }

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

    private void SubscribeScenes()
    {
        try
        {
            _sceneLoadedAction = OnSceneLoaded;
            _sceneUnloadedAction = OnSceneUnloading;
            _sceneLoadedEvent = _sceneLoadedAction;
            _sceneUnloadedEvent = _sceneUnloadedAction;

            NOAH.Scene.SceneManager.PostSceneLoad += _sceneLoadedEvent;
            NOAH.Scene.SceneManager.PreSceneUnload += _sceneUnloadedEvent;
            ApLog.Info("Runtime", "scene listeners installed (PostSceneLoad, PreSceneUnload)");
        }
        catch (Exception exception)
        {
            ApLog.Exception("Runtime", "scene listeners could not be installed", exception);
        }
    }

    private void UnsubscribeScenes()
    {
        try
        {
            if (_sceneLoadedEvent != null)
                NOAH.Scene.SceneManager.PostSceneLoad -= _sceneLoadedEvent;
            if (_sceneUnloadedEvent != null)
                NOAH.Scene.SceneManager.PreSceneUnload -= _sceneUnloadedEvent;
        }
        catch (Exception exception)
        {
            ApLog.Exception("Runtime", "scene listener removal failed", exception);
        }
        finally
        {
            _sceneLoadedAction = null;
            _sceneUnloadedAction = null;
            _sceneLoadedEvent = null;
            _sceneUnloadedEvent = null;
        }
    }

    private static void OnSceneLoaded(string scene)
    {
        try
        {
            ApLog.Info("Runtime", $"scene loaded {(string.IsNullOrEmpty(scene) ? "<unknown>" : scene)}");
            GameGate.Invalidate();
            ApJsBridge.OnSceneChanged();
            ApEventBus.Publish(
                ApEventType.SceneChanged,
                "game",
                $"Scene loaded: {(string.IsNullOrEmpty(scene) ? "<unknown>" : scene)}",
                json: System.Text.Json.JsonSerializer.Serialize(new { scene, loaded = true }));
        }
        catch (Exception exception)
        {
            ApLog.Exception("Runtime", "PostSceneLoad handler failed", exception);
        }
    }

    private static void OnSceneUnloading(string scene)
    {
        try
        {
            ApLog.Info("Runtime", $"scene unloading {(string.IsNullOrEmpty(scene) ? "<unknown>" : scene)}");
            GameGate.Invalidate();
            ApEventBus.Publish(
                ApEventType.SceneChanged,
                "game",
                $"Scene unloading: {(string.IsNullOrEmpty(scene) ? "<unknown>" : scene)}",
                json: System.Text.Json.JsonSerializer.Serialize(new { scene, loaded = false }));
        }
        catch (Exception exception)
        {
            ApLog.Exception("Runtime", "PreSceneUnload handler failed", exception);
        }
    }

    private static void RegisterGateProbes()
    {
        ApGuards.SetBreedRunProbe(() => GameGate.IsIndividualBreedRun);
        ApGuards.SetGameReadyProbe(() => GameGate.IsGameReady);
    }

    private static void HandleApEvent(ApEvent apEvent)
    {
        switch (apEvent.Type)
        {
            case ApEventType.Error:
                ApLog.Error("Event", apEvent.ToString());
                break;
            default:
                ApLog.Js($"event {apEvent}");
                break;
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
