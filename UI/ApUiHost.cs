using System;
using System.Collections.Generic;
using BbEeArchipelagoMod.Config;
using BbEeArchipelagoMod.Runtime;
using Il2CppInterop.Runtime.Attributes;
using NOAH.UI;
using TMPro;
using UnityEngine;

namespace BbEeArchipelagoMod.UI;

/// <summary>
/// Persistent UI pump (#88). Created from <see cref="Plugin.Load"/> with
/// <c>AddComponent&lt;ApUiHost&gt;()</c>. It waits for
/// <c>GameGlobal.IsReady</c>, <c>UIManager.Instance</c> and
/// <c>TMP_Settings.instance</c>, builds the overlay once, drains the UI notice queue,
/// serializes native dialogs, polls blocking windows at 4 Hz and closes the panel on
/// scene unload. All game and uGUI access is main-thread only.
/// </summary>
public sealed class ApUiHost : MonoBehaviour
{
    private const double BlockProbeSeconds = 0.25;
    private const double StateSyncSeconds = 1.0;
    private const double DialogTimeoutSeconds = 180.0;
    private const int NoticeBudgetPerFrame = 64;
    private const int PendingToastCap = 16;
    private const int DialogQueueCap = 8;

    private static ApUiHost? _instance;

    private readonly Queue<ApUiToast> _pendingToasts = new();
    private readonly Queue<ApUiDialogRequest> _fatalDialogs = new();
    private readonly Queue<ApUiDialogRequest> _normalDialogs = new();
    private readonly Dictionary<string, double> _recentDialogKeys = new(StringComparer.Ordinal);
    private readonly List<ApUiNotice> _batch = new(8);

    private ApUiStrings? _strings;
    private ApUiOverlay? _overlay;
    private ApUiDialogRequest? _activeDialog;

    private bool _built;
    private bool _buildFailed;
    private bool _disposed;
    private bool _duplicate;
    private bool _dialogForceHidden;
    private bool _externalModal;

    private double _nextBlockProbe;
    private double _nextStateSync;
    private double _nextDialogAt;
    private bool _lastBlocking;
    private bool _lastTransitioning;
    private long _dialogSequence;

    private Action<string>? _sceneLoadedAction;
    private Action<string>? _sceneUnloadedAction;
    private NOAH.Scene.SceneManager.SceneEvent? _sceneLoadedEvent;
    private NOAH.Scene.SceneManager.SceneEvent? _sceneUnloadedEvent;

    public static ApUiHost? Instance => _instance;

    /// <summary>True while one of our native dialogs is active or queued to show.</summary>
    public static bool HasOpenDialog
        => _instance != null && (_instance._activeDialog != null
                                 || _instance._fatalDialogs.Count > 0
                                 || _instance._normalDialogs.Count > 0);

    /// <summary>Loaded English table; exposed for #89's settings screen.</summary>
    public static ApUiStrings? Strings => _instance?._strings;

    public bool IsBuilt => _built;

    private void Awake()
    {
        if (_instance != null && _instance != this)
        {
            _duplicate = true;
            ApLog.Warn("UI", "duplicate ApUiHost; destroying the new instance.");
            Destroy(this);
            return;
        }

        _instance = this;
        DontDestroyOnLoad(gameObject);

        try
        {
            _strings = ApUiStrings.Load();
            ApUiBridge.Initialize();

            if (Plugin.Configuration != null)
                ApUiEvents.Configure(Plugin.Configuration, _strings);
        }
        catch (Exception exception)
        {
            ApLog.Exception("UI", "UI initialization failed", exception);
        }

        SubscribeScenes();
        RegisterHotkeys();
        ApLog.Info("UI", $"UI host ready at {DateTimeOffset.UtcNow:O}");
    }

    private void Update()
    {
        if (_disposed || _duplicate)
            return;

        try
        {
            var config = Plugin.Configuration;
            if (config == null)
                return;

            var now = Time.unscaledTimeAsDouble;

            if (now >= _nextBlockProbe)
            {
                _nextBlockProbe = now + BlockProbeSeconds;
                ApUiBlocking.Refresh();

                if (_lastBlocking != ApUiBlocking.Blocking
                    || _lastTransitioning != ApUiBlocking.Transitioning)
                {
                    _lastBlocking = ApUiBlocking.Blocking;
                    _lastTransitioning = ApUiBlocking.Transitioning;
                    ApLog.Info(
                        "UI",
                        $"blocking probe blocking={_lastBlocking} transitioning={_lastTransitioning} " +
                        $"top={(string.IsNullOrEmpty(ApUiBlocking.TopWindowName) ? "none" : ApUiBlocking.TopWindowName)}");
                }
            }

            if (now >= _nextStateSync)
            {
                _nextStateSync = now + StateSyncSeconds;
                if (_strings != null)
                    ApUiEvents.Configure(config, _strings);
                ApUiEvents.SyncEnvironment();
            }

            if (!config.UiEnabled.Value)
            {
                DestroyOverlay();
                return;
            }

            EnsureOverlay();
            ProcessDialogResults();
            ProcessNotices();
            PumpDialogs();
            FlushPendingToasts();

            if (_built && _overlay != null && _overlay.IsAlive)
            {
                _overlay.Tick(
                    now,
                    ApUiEvents.State,
                    GameGate.IsIndividualBreedRun,
                    ApUiBlocking.Blocking,
                    ApUiBlocking.Transitioning,
                    _dialogForceHidden || _externalModal);
            }
        }
        catch (Exception exception)
        {
            ApLog.RateLimited(
                "ui-update",
                TimeSpan.FromSeconds(10),
                "UI",
                $"update failed: {exception.GetType().Name}: {exception.Message}");
        }
    }

    private void OnDestroy()
    {
        if (_duplicate)
            return;

        DisposeHost();
        if (_instance == this)
            _instance = null;
    }

    /// <summary>Called by <see cref="Plugin.Unload"/> before the runtime host is torn down.</summary>
    public static void Shutdown()
    {
        var instance = _instance;
        if (instance == null)
            return;

        try
        {
            instance.DisposeHost();
        }
        catch (Exception exception)
        {
            ApLog.Exception("UI", "UI host dispose failed", exception);
        }

        if (_instance == instance)
            _instance = null;

        try
        {
            Destroy(instance.gameObject);
        }
        catch (Exception exception)
        {
            ApLog.Exception("UI", "UI host destroy failed", exception);
        }
    }

    /// <summary>Forwards one bus event to the UI processor; called on the main thread.</summary>
    public static void HandleEvent(ApEvent apEvent)
    {
        try
        {
            ApUiEvents.Apply(apEvent);
        }
        catch (Exception exception)
        {
            ApLog.Exception("UI", "UI event handler failed", exception);
        }
    }

    /// <summary>
    /// Hides the chip/dot/panel while another mod modal (for example #89's settings
    /// screen) owns the screen. The caller must always reset it to false on close.
    /// </summary>
    public static void SetExternalModal(bool open)
    {
        var instance = _instance;
        if (instance == null)
            return;

        instance._externalModal = open;
    }

    private void EnsureOverlay()
    {
        if (_built && _overlay != null && _overlay.IsAlive)
            return;

        if (_built)
        {
            _overlay?.Dispose();
            _overlay = null;
            _built = false;
        }

        if (_buildFailed || _strings == null)
            return;

        if (!IsGameUiReady())
            return;

        try
        {
            _overlay = new ApUiOverlay(_strings, Plugin.Configuration);
            _overlay.Build();
            _built = true;
            ApUiEvents.SyncEnvironment();
            ApLog.Info("UI", "UI surface available (chip, run dot, F1 panel, native bridge)");
        }
        catch (Exception exception)
        {
            _buildFailed = true;
            _overlay?.Dispose();
            _overlay = null;
            ApLog.Exception("UI", "overlay build failed; the UI is disabled for this session", exception);
        }
    }

    private static bool IsGameUiReady()
    {
        try
        {
            return GameGate.IsGameReady
                   && UIManager.Instance != null
                   && TMP_Settings.instance != null
                   && TMP_Settings.defaultFontAsset != null;
        }
        catch
        {
            return false;
        }
    }

    private static bool IsDialogBoxOpen()
    {
        try
        {
            return UIManager.Instance != null && UIManager.Instance.FindWindow("DialogBox") != null;
        }
        catch
        {
            return false;
        }
    }

    private void DestroyOverlay()
    {
        if (!_built && _overlay == null)
            return;

        _overlay?.Dispose();
        _overlay = null;
        _built = false;
        _dialogForceHidden = false;
        _externalModal = false;
        _pendingToasts.Clear();
        ApLog.Info("UI", "UI surface disabled by configuration");
    }

    private void ProcessNotices()
    {
        _batch.Clear();
        var group = ApUiBatchGroup.None;

        for (var index = 0; index < NoticeBudgetPerFrame; index++)
        {
            if (!ApUiEvents.TryDequeue(out var notice) || notice == null)
                break;

            if (notice.Kind == ApUiNoticeKind.Toast && notice.Group != ApUiBatchGroup.None)
            {
                if (group != notice.Group)
                {
                    FlushBatch();
                    group = notice.Group;
                }

                _batch.Add(notice);
                continue;
            }

            FlushBatch();
            group = ApUiBatchGroup.None;

            if (notice.Kind == ApUiNoticeKind.Toast)
                PushToast(notice.Text, notice.Duration, notice.Force);
            else
                EnqueueDialog(notice);
        }

        FlushBatch();
    }

    private void FlushBatch()
    {
        if (_batch.Count == 0)
            return;

        var first = _batch[0];
        string text;

        if (_batch.Count == 1)
        {
            text = first.Text;
        }
        else if (first.Group == ApUiBatchGroup.Item && _strings != null)
        {
            text = _strings.Format(
                "toast.items_batch",
                ("count", _batch.Count),
                ("first", first.Subject),
                ("more", _batch.Count - 1));
        }
        else if (_strings != null)
        {
            text = _strings.Format(
                "toast.locations_batch",
                ("count", _batch.Count),
                ("first", first.Subject),
                ("more", _batch.Count - 1));
        }
        else
        {
            text = first.Text;
        }

        var duration = first.Duration;
        for (var index = 1; index < _batch.Count; index++)
            duration = Math.Max(duration, _batch[index].Duration);

        PushToast(text, duration, first.Force);
        _batch.Clear();
    }

    private void PushToast(string text, float duration, bool force)
    {
        if (string.IsNullOrEmpty(text))
            return;

        if (ApUiBlocking.Blocking || ApUiBlocking.Transitioning || _dialogForceHidden || _externalModal || !GameGate.IsGameReady)
        {
            EnqueuePendingToast(new ApUiToast(text, duration, force));
            return;
        }

        ShowToastNow(text, duration, force);
    }

    private void ShowToastNow(string text, float duration, bool force)
    {
        if (Plugin.Configuration.NativeToasts.Value
            && ApUiBridge.TryShowToast(text, duration, force))
        {
            return;
        }

        _overlay?.ShowFallbackToast(text, duration);
    }

    [HideFromIl2Cpp]
    private void EnqueuePendingToast(ApUiToast toast)
    {
        _pendingToasts.Enqueue(toast);

        while (_pendingToasts.Count > PendingToastCap)
        {
            var items = _pendingToasts.ToArray();
            _pendingToasts.Clear();
            var dropped = false;

            foreach (var item in items)
            {
                if (!dropped && !item.Force)
                {
                    dropped = true;
                    continue;
                }

                _pendingToasts.Enqueue(item);
            }

            if (!dropped)
                break;
        }
    }

    private void FlushPendingToasts()
    {
        if (ApUiBlocking.Blocking || ApUiBlocking.Transitioning || _dialogForceHidden || _externalModal || !GameGate.IsGameReady)
            return;

        for (var index = 0; index < 4 && _pendingToasts.Count > 0; index++)
        {
            var toast = _pendingToasts.Dequeue();
            ShowToastNow(toast.Text, toast.Duration, toast.Force);
        }
    }

    [HideFromIl2Cpp]
    private void EnqueueDialog(ApUiNotice notice)
    {
        var now = Time.unscaledTimeAsDouble;
        var key = string.IsNullOrEmpty(notice.Key) ? notice.Text : notice.Key;

        if (IsDialogPendingOrActive(key))
            return;

        if (_recentDialogKeys.TryGetValue(key, out var shownAt) && now - shownAt < 60.0)
            return;

        if (_recentDialogKeys.Count > 64)
            _recentDialogKeys.Clear();

        var request = new ApUiDialogRequest(
            $"ui-{++_dialogSequence}",
            notice.Text,
            notice.Kind == ApUiNoticeKind.DialogYesNo,
            notice.OnDialogResult,
            key,
            notice.Fatal,
            notice.Persistent);

        var queue = notice.Fatal ? _fatalDialogs : _normalDialogs;
        queue.Enqueue(request);

        while (queue.Count > DialogQueueCap)
            queue.Dequeue();
    }

    private bool IsDialogPendingOrActive(string key)
    {
        if (_activeDialog != null && string.Equals(_activeDialog.Key, key, StringComparison.Ordinal))
            return true;

        foreach (var dialog in _fatalDialogs)
        {
            if (string.Equals(dialog.Key, key, StringComparison.Ordinal))
                return true;
        }

        foreach (var dialog in _normalDialogs)
        {
            if (string.Equals(dialog.Key, key, StringComparison.Ordinal))
                return true;
        }

        return false;
    }

    private void PumpDialogs()
    {
        var now = Time.unscaledTimeAsDouble;

        if (_activeDialog != null)
        {
            // The native DialogBox can be closed by a path that does not invoke the
            // JS callback (back/close input, scene teardown, engine edge cases). Once
            // it has had time to appear, a missing window means the dialog is gone;
            // clear the active slot so the overlay/F10 cannot stay blocked forever.
            if (now - _activeDialog.StartedAt > 1.0 && !IsDialogBoxOpen())
            {
                ApLog.Warn("UI", $"native dialog '{_activeDialog.Key}' closed without a result; clearing");
                FinishDialog(!_activeDialog.YesNo);
                return;
            }

            if (now - _activeDialog.StartedAt > DialogTimeoutSeconds)
            {
                ApLog.Warn("UI", $"native dialog '{_activeDialog.Key}' timed out after {DialogTimeoutSeconds:0}s");
                FinishDialog(false);
            }

            return;
        }

        if (now < _nextDialogAt)
            return;

        if (ApUiBlocking.Blocking || ApUiBlocking.Transitioning || _externalModal || !GameGate.IsGameReady || !ApJsBridge.IsReady)
            return;

        var request = DequeueDialog();
        if (request == null)
            return;

        request.StartedAt = now;
        _activeDialog = request;
        _dialogForceHidden = true;

        if (!ApUiBridge.TryShowDialog(request.Id, request.Text, request.YesNo))
        {
            ApLog.Warn("UI", $"native dialog unavailable; showing fallback for '{request.Key}'");
            _dialogForceHidden = false;
            _activeDialog = null;
            _nextDialogAt = now + 0.5;
            _overlay?.ShowFallbackToast(request.Text, 6f);
            request.OnResult?.Invoke(request.YesNo ? false : true);
            return;
        }

        _recentDialogKeys[request.Key] = now;
    }

    [HideFromIl2Cpp]
    private ApUiDialogRequest? DequeueDialog()
    {
        if (_fatalDialogs.Count > 0)
            return _fatalDialogs.Dequeue();

        if (_normalDialogs.Count > 0)
            return _normalDialogs.Dequeue();

        return null;
    }

    private void ProcessDialogResults()
    {
        if (ApUiBridge.PendingResultCount == 0)
            return;

        ApUiBridge.DrainResults(HandleDialogResult);
    }

    [HideFromIl2Cpp]
    private void HandleDialogResult(ApUiDialogResult result)
    {
        var active = _activeDialog;
        if (active == null || !string.Equals(active.Id, result.RequestId, StringComparison.Ordinal))
        {
            ApLog.Js($"ignored stale dialog result {result.RequestId} ok={result.Ok}");
            return;
        }

        _activeDialog = null;
        _dialogForceHidden = false;
        _nextDialogAt = Time.unscaledTimeAsDouble + 0.5;

        try
        {
            active.OnResult?.Invoke(result.Ok);
        }
        catch (Exception exception)
        {
            ApLog.Exception("UI", $"dialog callback '{active.Key}' failed", exception);
        }

        PumpDialogs();
    }

    private void FinishDialog(bool ok)
    {
        var active = _activeDialog;
        _activeDialog = null;
        _dialogForceHidden = false;
        _nextDialogAt = Time.unscaledTimeAsDouble + 0.5;

        if (active == null)
            return;

        try
        {
            active.OnResult?.Invoke(ok);
        }
        catch (Exception exception)
        {
            ApLog.Exception("UI", $"dialog callback '{active.Key}' failed", exception);
        }
    }

    private void AbandonActiveDialog(string reason)
    {
        var active = _activeDialog;
        _activeDialog = null;
        _dialogForceHidden = false;
        _nextDialogAt = Time.unscaledTimeAsDouble + 0.5;

        if (active == null)
            return;

        if (!active.Persistent)
        {
            ApLog.Js($"dialog '{active.Key}' abandoned ({reason}); not re-queued");
            return;
        }

        active.Attempts++;

        if (active.Attempts > 3)
        {
            ApLog.Warn("UI", $"dialog '{active.Key}' abandoned ({reason}) too many times; dropped");
            return;
        }

        var queue = active.Fatal ? _fatalDialogs : _normalDialogs;
        queue.Enqueue(active);

        while (queue.Count > DialogQueueCap)
            queue.Dequeue();

        ApLog.Warn("UI", $"dialog '{active.Key}' abandoned ({reason}); re-queued attempt {active.Attempts}");
    }

    private void RegisterHotkeys()
    {
        var config = Plugin.Configuration;
        if (config == null)
            return;

        if (!ApHotkeys.TryParse(config.Hotkey.Value, out var key))
        {
            ApLog.Warn("UI", $"invalid UI/Hotkey '{config.Hotkey.Value}'; falling back to F1.");
            key = KeyCode.F1;
        }

        ApHotkeys.Register(
            "ui.details",
            key,
            ToggleDetails,
            () => _activeDialog == null
                  && !_externalModal
                  && !ApUiBlocking.Blocking
                  && !ApUiBlocking.Transitioning);

        if (config.UiEnabled.Value)
            ApUiSelfTest.Register(config);
    }

    private static void ToggleDetails()
    {
        ApDiagnostics.LogSummary("ui.details");

        var instance = _instance;
        if (instance == null || !instance._built || instance._overlay == null)
            return;

        if (instance._externalModal
            || instance._activeDialog != null
            || ApUiBlocking.Blocking
            || ApUiBlocking.Transitioning)
        {
            return;
        }

        instance._overlay.TogglePanel();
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
            ApLog.Info("UI", "scene listeners installed (PostSceneLoad, PreSceneUnload)");
        }
        catch (Exception exception)
        {
            ApLog.Exception("UI", "scene listeners could not be installed", exception);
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
            ApLog.Exception("UI", "scene listener removal failed", exception);
        }
        finally
        {
            _sceneLoadedAction = null;
            _sceneUnloadedAction = null;
            _sceneLoadedEvent = null;
            _sceneUnloadedEvent = null;
        }
    }

    private void OnSceneLoaded(string scene)
    {
        try
        {
            ApLog.Info("UI", $"scene loaded {(string.IsNullOrEmpty(scene) ? "<unknown>" : scene)}");
            ApUiBlocking.Refresh();
            _overlay?.OnSceneLoaded();
            ApUiEvents.SyncEnvironment();
            FlushPendingToasts();
        }
        catch (Exception exception)
        {
            ApLog.Exception("UI", "PostSceneLoad UI handler failed", exception);
        }
    }

    private void OnSceneUnloading(string scene)
    {
        try
        {
            AbandonActiveDialog("scene unload");
            _externalModal = false;
            _overlay?.ClosePanel();
            _overlay?.SetDialogOpen(false);
            ApUiBlocking.Refresh();
            ApLog.Js($"scene unloading UI closed {(string.IsNullOrEmpty(scene) ? "<unknown>" : scene)}");
        }
        catch (Exception exception)
        {
            ApLog.Exception("UI", "PreSceneUnload UI handler failed", exception);
        }
    }

    private void DisposeHost()
    {
        if (_disposed)
            return;

        _disposed = true;

        try
        {
            UnsubscribeScenes();
            ApHotkeys.Unregister("ui.details");
            ApUiSelfTest.Unregister();
        }
        catch (Exception exception)
        {
            ApLog.Exception("UI", "hotkey/scene cleanup failed", exception);
        }

        try
        {
            _overlay?.Dispose();
        }
        catch (Exception exception)
        {
            ApLog.Exception("UI", "overlay dispose failed", exception);
        }
        finally
        {
            _overlay = null;
            _built = false;
            _externalModal = false;
            _pendingToasts.Clear();
            _fatalDialogs.Clear();
            _normalDialogs.Clear();
            _activeDialog = null;
            ApUiBridge.Shutdown();
            ApUiEvents.Reset();
        }

        ApLog.Info("UI", "UI host disposed");
    }

    private readonly record struct ApUiToast(string Text, float Duration, bool Force);

    private sealed class ApUiDialogRequest
    {
        public ApUiDialogRequest(
            string id,
            string text,
            bool yesNo,
            Action<bool>? onResult,
            string key,
            bool fatal,
            bool persistent)
        {
            Id = id;
            Text = text;
            YesNo = yesNo;
            OnResult = onResult;
            Key = key;
            Fatal = fatal;
            Persistent = persistent;
        }

        public string Id { get; }
        public string Text { get; }
        public bool YesNo { get; }
        public Action<bool>? OnResult { get; }
        public string Key { get; }
        public bool Fatal { get; }
        public bool Persistent { get; }
        public double StartedAt { get; set; }
        public int Attempts { get; set; }
    }
}
