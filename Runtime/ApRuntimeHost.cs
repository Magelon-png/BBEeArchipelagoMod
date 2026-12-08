using System;
using System.Collections.Concurrent;
using BbEeArchipelagoMod.Bootstrap;
using BbEeArchipelagoMod.Bosses;
using BbEeArchipelagoMod.Characters;
using BbEeArchipelagoMod.Clear;
using BbEeArchipelagoMod.Client;
using BbEeArchipelagoMod.Colours;
using BbEeArchipelagoMod.Config;
using BbEeArchipelagoMod.DeathLink;
using BbEeArchipelagoMod.Difficulty;
#if BBEE_DIAGNOSTICS
using BbEeArchipelagoMod.Diagnostics;
#endif
using BbEeArchipelagoMod.Dlc;
using BbEeArchipelagoMod.Fillers;
using BbEeArchipelagoMod.Items;
using BbEeArchipelagoMod.Mind;
using BbEeArchipelagoMod.Potential;
using BbEeArchipelagoMod.Reborn;
using BbEeArchipelagoMod.Saves;
using BbEeArchipelagoMod.Tactics;
using BbEeArchipelagoMod.Traps;
using BbEeArchipelagoMod.UI;
using BbEeArchipelagoMod.Zones;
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

    private static ApConfig? _configuration;
    private static int _mainThreadId = -1;
    private bool _disposed;
    private bool _duplicate;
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
    public static void Configure(ApConfig config)
    {
        _configuration = config;
    }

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
            _duplicate = true;
            ApLog.Warn("Runtime", "duplicate ApRuntimeHost; destroying the new instance.");
            Destroy(this);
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

        InitializeClient();

        SubscribeScenes();
        RegisterGateProbes();
        ApLog.Info("Runtime", $"host ready at {DateTimeOffset.UtcNow:O}");
    }

    private static void InitializeClient()
    {
        // Load the mod-owned game ids once; a bad override is logged and traps stay
        // queued instead of injecting a guessed id.
        ApTrapCatalogRuntime.EnsureLoaded();

        // Character ownership is independent of the AP socket: the ledger can be
        // applied offline from the save and the login grant must never fall back to a
        // no-op handler because the client failed to start.
        ApItemHandlers.Register(new ApCharacterItemHandler());
        ApItemHandlers.Register(new ApMindUpgradeItemHandler());
        ApItemHandlers.Register(new ApMindCrystalItemHandler());
        ApItemHandlers.Register(new ApPotentialLineItemHandler());
        ApItemHandlers.Register(new ApZoneAccessItemHandler());
        ApItemHandlers.Register(new ApHeatRegulatorItemHandler());
        ApItemHandlers.Register(new ApModeUnlockItemHandler(ApItemFamily.AdvancedMode));
        ApItemHandlers.Register(new ApModeUnlockItemHandler(ApItemFamily.NormalMode));
        ApItemHandlers.Register(new ApRebornLifeItemHandler());
        ApItemHandlers.Register(new ApTacticRarityItemHandler());
        ApItemHandlers.Register(new ApTrapItemHandler());
        ApItemHandlers.Register(new ApFillerItemHandler());
        ApWatchers.Register(new ApMindWatcher());
        ApWatchers.Register(new ApPotentialWatcher());
        ApWatchers.Register(new ApZonesWatcher());
        ApWatchers.Register(new ApBossesWatcher());
        ApWatchers.Register(new ApTacticsWatcher());
        ApWatchers.Register(new ApTrapsWatcher());
        ApWatchers.Register(new ApFillerWatcher());
        ApWatchers.Register(new ApRebornWatcher());
        ApWatchers.Register(new ApTacticRarityWatcher());
        ApWatchers.Register(new ApDeathLinkWatcher());
        ApWatchers.Register(new ApClearWatcher());
        ApWatchers.Register(new ApColoursWatcher());
        ApCharacterService.Initialize();
        ApBootstrapService.Initialize();
        ApDifficultyService.Initialize();

        var config = _configuration;
        if (config == null)
        {
            ApLog.Warn("Runtime", "AP client not initialized: configuration is unavailable.");
            return;
        }

        try
        {
            // Parse the DLC table at boot so a bad override fails loudly in the log
            // instead of only at the first login (#73).
            ApDlcEntitlement.EnsureCatalog();
            ApClient.Initialize(ApClientConfig.From(config));
#if BBEE_DIAGNOSTICS
            ApClientSelfTest.Register(config);
            ApClobberProbe.Register(config);
            ApCharacterRepairProbe.Register(config);
            ApCharacterTokenProbe.Register(config);
            ApMindCurrencyProbe.Register(config);
            ApZoneRepairProbe.Register(config);
            ApRoomFinishProbe.Register(config);
            ApClearProbe.Register(config);
            BreedGodMode.Register(config);
            BreedRebornProbe.Register(config);
#endif
        }
        catch (Exception exception)
        {
            ApLog.Exception("Runtime", "AP client initialization failed", exception);
        }
    }

    /// <summary>
    /// Recreates the AP client from the current config/secret/mode snapshot. Used by
    /// the login screen after a credential change and by the server-seed switch (#89/#72).
    /// </summary>
    public static void RestartClient()
    {
        if (!IsMainThread)
        {
            Post(RestartClient);
            return;
        }

        try
        {
#if BBEE_DIAGNOSTICS
            ApClientSelfTest.Unregister();
            ApClobberProbe.Unregister();
            ApCharacterRepairProbe.Unregister();
            ApCharacterTokenProbe.Unregister();
            ApMindCurrencyProbe.Unregister();
            ApZoneRepairProbe.Unregister();
            ApRoomFinishProbe.Unregister();
            ApClearProbe.Unregister();
            BreedGodMode.Unregister();
            BreedRebornProbe.Unregister();
#endif
            ApItemApplier.Reset();
            ApCharacterService.Reset();
            ApBootstrapService.Reset();
            ApDifficultyService.Reset();
            ApClient.Shutdown();
            InitializeClient();
        }
        catch (Exception exception)
        {
            ApLog.Exception("Runtime", "AP client restart failed", exception);
        }
    }

    private void Update()
    {
        if (_disposed || _duplicate)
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
            ApClient.Tick();
            ApCharacterService.Tick();
            ApBootstrapService.Tick();
            ApDifficultyService.Tick();
            ApItemApplier.Tick();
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
        if (_duplicate)
            return;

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
            ApItemApplier.Shutdown();
            ApCharacterService.Shutdown();
            ApBootstrapService.Shutdown();
            ApDifficultyService.Shutdown();
#if BBEE_DIAGNOSTICS
            ApCharacterRepairProbe.Unregister();
            ApCharacterTokenProbe.Unregister();
            ApMindCurrencyProbe.Unregister();
            ApZoneRepairProbe.Unregister();
            ApRoomFinishProbe.Unregister();
            ApClearProbe.Unregister();
            BreedGodMode.Unregister();
            BreedRebornProbe.Unregister();
            ApClobberProbe.Unregister();
#endif
            ApClient.Shutdown();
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

        // #88 owns the modal probe (known blocking window/input lock). Hotkeys and
        // later dialogs can share the same answer instead of duplicating window names.
        ApGuards.SetModalUiProbe(() => ApUiBlocking.Blocking || ApUiBlocking.Transitioning);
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

        // Zone completions go to the sender before the UI consumes the same event, so a
        // finished-zone check is queued even when the access gate is about to force the
        // run's loss (#81/#78).
        ApZonesWatcher.HandleEvent(apEvent);

        // Boss defeats are queued before the same event reaches the UI, so a boss room
        // that also ends the zone/run still checks the boss first (#82).
        ApBossesWatcher.HandleEvent(apEvent);

        // Trap state is committed before the UI consumer so the ledger and the model
        // mutation share the same drain (#79).
        ApTrapsWatcher.HandleEvent(apEvent);

        // Filler consumption is the same contract for EP / Repair Kit room-start
        // effects and the mind-currency lobby tick (#80).
        ApFillerWatcher.HandleEvent(apEvent);

        // DeathLink is applied before the UI consumer so the forced loss and the toast
        // share the same main-thread drain (#85). A local death is sent here; a received
        // bounce never forwards.
        ApDeathLinkWatcher.HandleEvent(apEvent);

        // A run clear is recorded and its location queued before the UI/dialog consumes
        // the same drain; the goal itself is evaluated on the next 1 Hz poll (#83).
        ApClearWatcher.HandleEvent(apEvent);

        // The UI is a consumer, not a second bus. Forwarding here keeps the
        // single-drain ordering guarantee from #70.
        ApUiHost.HandleEvent(apEvent);
    }
}
