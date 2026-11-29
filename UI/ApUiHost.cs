using System;
using System.Collections.Generic;
using BbEeArchipelagoMod.Client;
using BbEeArchipelagoMod.Config;
using BbEeArchipelagoMod.Runtime;
using BbEeArchipelagoMod.Saves;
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
    private ApSettingsScreen? _settingsScreen;
    private ApUiLogPanel? _logPanel;
    private ApUiChat? _chatPanel;
    private ApProgressScreen? _progressScreen;
    private ApUiDialogRequest? _activeDialog;

    private bool _built;
    private bool _buildFailed;
    private bool _disposed;
    private bool _duplicate;
    private bool _dialogForceHidden;
    private bool _externalModal;
    private bool _autoOpenDone;
    private bool _loginOpenRequested;
    private string _loginOpenReason = string.Empty;

    private double _nextBlockProbe;
    private double _nextStateSync;
    private double _nextDialogAt;
    private double _nextDialogPollAt;
    private double _nextAutoOpenAttempt;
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

    /// <summary>True while the #89 connection-settings screen owns the input.</summary>
    public static bool IsSettingsOpen => _instance?._settingsScreen is { IsOpen: true };

    /// <summary>True while the AP log panel (#101/#102) owns the input.</summary>
    public static bool IsLogOpen => _instance?._logPanel is { IsOpen: true };

    /// <summary>True while the chat panel (#103) owns the input.</summary>
    public static bool IsChatOpen => _instance?._chatPanel is { IsOpen: true };

    /// <summary>True while the per-character progress screen (#131) owns the input.</summary>
    public static bool IsProgressOpen => _instance?._progressScreen is { IsOpen: true };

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
                        $"top={(string.IsNullOrEmpty(ApUiBlocking.TopWindowName) ? "none" : ApUiBlocking.TopWindowName)} " +
                        $"reason={(string.IsNullOrEmpty(ApUiBlocking.BlockingReason) ? "none" : ApUiBlocking.BlockingReason)}");
                }
            }

            if (now >= _nextStateSync)
            {
                _nextStateSync = now + StateSyncSeconds;
                if (_strings != null)
                    ApUiEvents.Configure(config, _strings);
                ApUiEvents.SyncEnvironment();
            }

            // The settings screen has its own canvas and input isolation; it must keep
            // working even when the display-only overlay is disabled.
            if (_settingsScreen != null)
            {
                _settingsScreen.Tick(now);

                if (!_settingsScreen.IsOpen)
                {
                    _settingsScreen.Dispose();
                    _settingsScreen = null;
                    SetExternalModal(false);
                }
            }

            MaybeAutoOpenLogin(now);
            TickPanels(now);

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
                    ApUiBlocking.Blocking && !ApUiBlocking.IsTitleInfoNonBlocking,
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
            if (apEvent.Type == ApEventType.Connected)
                ClearPendingConnectionErrors();

            ApUiEvents.Apply(apEvent);
        }
        catch (Exception exception)
        {
            ApLog.Exception("UI", "UI event handler failed", exception);
        }
    }

    private static void ClearPendingConnectionErrors()
    {
        ApUiEvents.ClearNoticeKey("disconnected-fatal");

        var instance = _instance;
        if (instance == null)
            return;

        RemoveDialogsByKey(instance._fatalDialogs, "disconnected-fatal");
        RemoveDialogsByKey(instance._normalDialogs, "disconnected-fatal");
        instance._recentDialogKeys.Remove("disconnected-fatal");
    }

    [HideFromIl2Cpp]
    private static void RemoveDialogsByKey(Queue<ApUiDialogRequest> queue, string key)
    {
        if (queue.Count == 0)
            return;

        var kept = new List<ApUiDialogRequest>(queue.Count);
        while (queue.Count > 0)
        {
            var dialog = queue.Dequeue();
            if (!string.Equals(dialog.Key, key, StringComparison.Ordinal))
                kept.Add(dialog);
        }

        foreach (var dialog in kept)
            queue.Enqueue(dialog);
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

        ClosePanels("ui disabled");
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
            ApLog.Info("UI", $"toast native '{ApUiTheme.Truncate(text, 80)}'");
            return;
        }

        ApLog.Info("UI", $"toast fallback '{ApUiTheme.Truncate(text, 80)}'");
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
            // The game's JS callback and Puerts timers have proven unreliable for the
            // native Yes/No result (the #88 safety net observed "closed without a
            // result"). Poll `DialogBox.windowResult` from C# every 100 ms; this is the
            // primary result path for the adoption consent (#90).
            if (now >= _nextDialogPollAt)
            {
                _nextDialogPollAt = now + 0.1;
                if (ApUiBridge.TryPollDialog(
                        _activeDialog.Id,
                        out var settled,
                        out var accepted,
                        out var pollReason))
                {
                    if (settled)
                    {
                        ApLog.Info(
                            "UI",
                            $"native dialog poll settled id={_activeDialog.Id} " +
                            $"accepted={accepted} reason={(string.IsNullOrEmpty(pollReason) ? "result" : pollReason)}");
                        FinishDialog(accepted);
                        return;
                    }
                }
            }

            // A confirm-only dialog can still be closed by a path that never reports a
            // result. Yes/No decisions must not be auto-declined here: the poll above
            // owns them, and a missing native callback would otherwise turn a click into
            // the opposite answer.
            if (!_activeDialog.YesNo
                && now - _activeDialog.StartedAt > 2.5
                && !IsDialogBoxOpen())
            {
                ApLog.Warn("UI", $"native dialog '{_activeDialog.Key}' closed without a result; clearing");
                FinishDialog(true);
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

        // A fatal persistent dialog may surface over the title/login window when no
        // game DialogBox is open; otherwise a blocking login/loading window would hide
        // the DLC/save/identity error indefinitely.
        var nextFatal = _fatalDialogs.Count > 0 ? _fatalDialogs.Peek() : null;
        var fatalOverTitle = nextFatal is { Fatal: true, Persistent: true }
                             && !ApUiBlocking.Transitioning
                             && !IsDialogBoxOpen()
                             && ApUiBlocking.IsTitleInfoWindow;

        if (_externalModal || !GameGate.IsGameReady || !ApJsBridge.IsReady)
            return;

        if ((ApUiBlocking.Blocking || ApUiBlocking.Transitioning) && !fatalOverTitle)
        {
            if (_fatalDialogs.Count > 0)
            {
                ApLog.RateLimited(
                    "dialog-wait",
                    TimeSpan.FromSeconds(10),
                    "UI",
                    $"dialog waiting: blocking={ApUiBlocking.Blocking} " +
                    $"transitioning={ApUiBlocking.Transitioning} " +
                    $"top={(string.IsNullOrEmpty(ApUiBlocking.TopWindowName) ? "none" : ApUiBlocking.TopWindowName)} " +
                    $"fatal={_fatalDialogs.Count} box={IsDialogBoxOpen()}");
            }

            return;
        }

        var request = DequeueDialog();
        if (request == null)
            return;

        request.StartedAt = now;
        _activeDialog = request;
        _nextDialogPollAt = 0;
        _dialogForceHidden = true;

        if (!ApUiBridge.TryShowDialog(request.Id, request.Text, request.YesNo))
        {
            _dialogForceHidden = false;
            _activeDialog = null;
            _nextDialogAt = now + 2.0;

            if (request.Fatal && request.Persistent && request.Attempts < 3)
            {
                request.Attempts++;
                _fatalDialogs.Enqueue(request);
                while (_fatalDialogs.Count > DialogQueueCap)
                    _fatalDialogs.Dequeue();

                ApLog.Warn(
                    "UI",
                    $"native dialog unavailable for '{request.Key}'; re-queued attempt {request.Attempts}");
                return;
            }

            ApLog.Warn("UI", $"native dialog unavailable; showing fallback for '{request.Key}'");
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
        _nextDialogPollAt = 0;
        ApLog.Info("UI", $"native dialog result id={result.RequestId} ok={result.Ok}");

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
        _nextDialogPollAt = 0;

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
        _nextDialogPollAt = 0;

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
                  && !AnyPanelOpen
                  && !ApUiBlocking.Blocking
                  && !ApUiBlocking.Transitioning);

        if (!ApHotkeys.TryParse(config.SettingsHotkey.Value, out var settingsKey))
        {
            ApLog.Warn("UI", $"invalid UI/SettingsHotkey '{config.SettingsHotkey.Value}'; falling back to F9.");
            settingsKey = KeyCode.F9;
        }

        ApHotkeys.Register(
            "ui.settings",
            settingsKey,
            ToggleSettings,
            () => IsSettingsOpen || (!_externalModal && !AnyPanelOpen && ApSettingsScreen.CanOpen()));

        var logKey = ParseHotkey(config.LogHotkey.Value, KeyCode.F3, "UI/LogHotkey");
        ApHotkeys.Register("ui.log", logKey, ToggleLog, CanOpenLog);

        var progressKey = ParseHotkey(config.ProgressHotkey.Value, KeyCode.F2, "UI/ProgressHotkey");
        ApHotkeys.Register(
            "ui.progress",
            progressKey,
            ToggleProgress,
            () => IsProgressOpen
                  || (_instance != null && _instance.CanOpenPanel()));

        var tabKey = ParseHotkey(config.LogTabHotkey.Value, KeyCode.F11, "UI/LogTabHotkey");
        ApHotkeys.Register(
            "ui.logtab",
            tabKey,
            CycleLogTab,
            () => IsLogOpen);

        var chatKey = ParseHotkey(config.ChatHotkey.Value, KeyCode.F4, "UI/ChatHotkey");
        ApHotkeys.Register("ui.chat", chatKey, ToggleChat, CanOpenChat);

#if BBEE_DIAGNOSTICS
        if (config.UiEnabled.Value)
            ApUiSelfTest.Register(config);
#endif
    }

    private static KeyCode ParseHotkey(string? value, KeyCode fallback, string label)
    {
        if (ApHotkeys.TryParse(value, out var key))
            return key;

        ApLog.Warn("UI", $"invalid {label} '{value}'; falling back to {fallback}.");
        return fallback;
    }

    private bool AnyPanelOpen
        => _logPanel is { IsOpen: true }
           || _chatPanel is { IsOpen: true }
           || _progressScreen is { IsOpen: true };

    /// <summary>True when a modal AP panel may take the input right now.</summary>
    private bool CanOpenPanel()
        => _built
           && _strings != null
           && !_externalModal
           && !AnyPanelOpen
           && _settingsScreen == null
           && _activeDialog == null
           && !ApUiBlocking.Transitioning
           && !(ApUiBlocking.Blocking && !ApUiBlocking.IsTitleInfoNonBlocking);

    private static bool CanOpenLog()
    {
        var instance = _instance;
        if (instance == null)
            return false;

        return instance._logPanel is { IsOpen: true } || instance.CanOpenPanel();
    }

    private static bool CanOpenChat()
    {
        var instance = _instance;
        if (instance == null)
            return false;

        return instance._chatPanel is { IsOpen: true } || instance.CanOpenPanel();
    }

    private static void ToggleLog()
    {
        var instance = _instance;
        if (instance == null || instance._strings == null)
            return;

        if (instance._logPanel is { IsOpen: true })
        {
            instance._logPanel.Close("hotkey");
            return;
        }

        if (!instance.CanOpenPanel())
            return;

        try
        {
            instance._logPanel ??= new ApUiLogPanel(instance._strings, Plugin.Configuration);
            SetExternalModal(true);
            instance._logPanel.Open();
        }
        catch (Exception exception)
        {
            ApLog.Exception("UI", "log panel could not be opened", exception);
            instance._logPanel?.Dispose();
            instance._logPanel = null;
            SetExternalModal(false);
        }
    }

    private static void ToggleChat()
    {
        var instance = _instance;
        if (instance == null || instance._strings == null)
            return;

        if (instance._chatPanel is { IsOpen: true })
        {
            instance._chatPanel.Close("hotkey");
            return;
        }

        if (!instance.CanOpenPanel())
            return;

        try
        {
            instance._chatPanel ??= new ApUiChat(instance._strings, Plugin.Configuration);
            SetExternalModal(true);
            instance._chatPanel.Open();
        }
        catch (Exception exception)
        {
            ApLog.Exception("UI", "chat panel could not be opened", exception);
            instance._chatPanel?.Dispose();
            instance._chatPanel = null;
            SetExternalModal(false);
        }
    }

    private static void ToggleProgress()
    {
        var instance = _instance;
        if (instance == null || instance._strings == null)
            return;

        if (instance._progressScreen is { IsOpen: true })
        {
            instance._progressScreen.Close("hotkey");
            return;
        }

        if (!instance.CanOpenPanel())
            return;

        try
        {
            instance._progressScreen ??= new ApProgressScreen(instance._strings, Plugin.Configuration);
            SetExternalModal(true);
            instance._progressScreen.Open();
        }
        catch (Exception exception)
        {
            ApLog.Exception("UI", "progress screen could not be opened", exception);
            instance._progressScreen?.Dispose();
            instance._progressScreen = null;
            SetExternalModal(false);
        }
    }

    private static void CycleLogTab()
    {
        var instance = _instance;
        if (instance?._logPanel is not { IsOpen: true })
            return;

        instance._logPanel.CycleTab();
    }

    /// <summary>
    /// Keeps the log/chat panels alive while open and closes them when a native dialog,
    /// a loading/movie transition or a real blocking window takes over. Closing always
    /// releases the input isolation and the raycaster.
    /// </summary>
    private void TickPanels(double now)
    {
        if (_logPanel != null)
        {
            if (!_logPanel.IsOpen)
            {
                _logPanel.Dispose();
                _logPanel = null;
                SetExternalModal(false);
            }
            else if (PanelsBlocked())
            {
                _logPanel.Close("blocked");
            }
            else
            {
                _logPanel.Tick(now);
            }
        }

        if (_chatPanel != null)
        {
            if (!_chatPanel.IsOpen)
            {
                _chatPanel.Dispose();
                _chatPanel = null;
                SetExternalModal(false);
            }
            else if (PanelsBlocked())
            {
                _chatPanel.Close("blocked");
            }
            else
            {
                _chatPanel.Tick(now);
            }
        }

        if (_progressScreen != null)
        {
            if (!_progressScreen.IsOpen)
            {
                _progressScreen.Dispose();
                _progressScreen = null;
                SetExternalModal(false);
            }
            else if (PanelsBlocked())
            {
                _progressScreen.Close("blocked");
            }
            else
            {
                _progressScreen.Tick(now);
            }
        }
    }

    private bool PanelsBlocked()
        => ApUiBlocking.Transitioning
           || (ApUiBlocking.Blocking && !ApUiBlocking.IsTitleInfoNonBlocking)
           || _activeDialog != null;

    private void ClosePanels(string reason)
    {
        if (_logPanel is { IsOpen: true })
            _logPanel.Close(reason);

        if (_chatPanel is { IsOpen: true })
            _chatPanel.Close(reason);

        if (_progressScreen is { IsOpen: true })
            _progressScreen.Close(reason);
    }

    private void DisposePanels()
    {
        try
        {
            _logPanel?.Dispose();
            _chatPanel?.Dispose();
            _progressScreen?.Dispose();
        }
        catch (Exception exception)
        {
            ApLog.Exception("UI", "panel dispose failed", exception);
        }
        finally
        {
            _logPanel = null;
            _chatPanel = null;
            _progressScreen = null;
        }
    }

    private static void ToggleSettings()
    {
        var instance = _instance;
        if (instance == null || instance._strings == null)
            return;

        if (instance._settingsScreen is { IsOpen: true })
        {
            instance._settingsScreen.RequestClose("hotkey");
            return;
        }

        OpenSettingsScreen(autoOpened: false);
    }

    /// <summary>
    /// First-run gate (#14): when no slot is configured, open the login screen as soon
    /// as UIManager/TMP exist, before GameGlobal/title are interactive. The screen stays
    /// open across the SceneEntry -> SceneLogin transition; it is not re-opened in the
    /// same session after the player closes it.
    /// </summary>
    private void MaybeAutoOpenLogin(double now)
    {
        if (_autoOpenDone || _settingsScreen is { IsOpen: true } || AnyPanelOpen)
            return;

        var config = Plugin.Configuration;
        if (config != null && !_loginOpenRequested)
        {
            // "Configured" means a slot plus a valid server/port identity. A bad
            // manual edit is exactly what the first-run screen should let the player fix.
            var login = ApLoginSettings.FromConfig(config);
            var needsPassword = config.PasswordRequired.Value && !ApSecrets.HasPassword;
            if (login.IsActive && login.TryValidate(out _) && !needsPassword)
            {
                _autoOpenDone = true;
                return;
            }
        }

        if (now < _nextAutoOpenAttempt)
            return;

        _nextAutoOpenAttempt = now + 1.0;

        if (!ApSettingsScreen.CanAutoOpen())
            return;

        if (OpenSettingsScreen(autoOpened: true))
        {
            ApLog.Info("UI", "auto-opened the login screen (login incomplete or password required)");
        }

        _autoOpenDone = true;
    }

    private static bool OpenSettingsScreen(bool autoOpened)
    {
        var instance = _instance;
        if (instance == null || instance._strings == null)
            return false;

        if (instance._settingsScreen is { IsOpen: true })
            return true;

        if (instance._externalModal || instance._activeDialog != null || instance.AnyPanelOpen)
            return false;

        if (!(autoOpened ? ApSettingsScreen.CanAutoOpen() : ApSettingsScreen.CanOpen()))
            return false;

        ApSettingsScreen? screen = null;

        try
        {
            SetExternalModal(true);
            screen = new ApSettingsScreen(
                instance._strings,
                Plugin.Configuration,
                instance.ApplySettings);
            instance._settingsScreen = screen;
            screen.Open(autoOpened);
            instance._autoOpenDone = true;
            instance._loginOpenRequested = false;

            if (!string.IsNullOrEmpty(instance._loginOpenReason))
            {
                screen.ShowError(instance._loginOpenReason);
                instance._loginOpenReason = string.Empty;
            }

            ApUiEvents.SyncEnvironment();
            return true;
        }
        catch (Exception exception)
        {
            ApLog.Exception("UI", "login screen could not be opened", exception);
            screen?.Dispose();
            if (instance._settingsScreen == screen)
                instance._settingsScreen = null;
            SetExternalModal(false);
            return false;
        }
    }

    /// <summary>
    /// Applies the three login fields. The seed is not part of this draft; the AP
    /// client (#72) applies the server seed and requests the game reload after login.
    /// Hidden from Il2Cpp: the injected wrapper cannot marshal <see cref="ApLoginSettings"/>.
    /// </summary>
    [HideFromIl2Cpp]
    private string? ApplySettings(ApLoginSettings draft)
    {
        var config = Plugin.Configuration;
        var strings = _strings;
        if (config == null || strings == null)
            return "The mod configuration is unavailable.";

        var previous = config.ReadLoginSettings();
        var previousCachedSeed = config.Seed.Value ?? string.Empty;
        var previousModeEnabled = ApMode.Enabled;
        var previousModeSeed = ApMode.Seed;
        var activeChanged = draft.IsActive != ApMode.Enabled;
        var identityChanged = !string.Equals(draft.NormalizedHost, previous.NormalizedHost, StringComparison.Ordinal)
                              || draft.Port != previous.Port
                              || draft.UseTls != previous.UseTls
                              || !string.Equals(draft.NormalizedSlot, previous.NormalizedSlot, StringComparison.Ordinal);

        if (!config.TryApplyLoginSettings(draft, out var errorKey))
            return strings.Get(errorKey);

        if (activeChanged || identityChanged)
        {
            // The login screen runs on the title before a save is loaded. Switching the
            // namespace here makes the next Start use Ap/_pending/ (or the cached seed);
            // the AP client then applies the real server seed and, if play already
            // started, requests the in-process reload.
            var targetSeed = draft.IsActive
                ? (ApMode.IsValidSeed(config.Seed.Value, out _)
                    ? (config.Seed.Value ?? string.Empty).Trim()
                    : ApMode.PendingSeed)
                : string.Empty;

            if (!ApSaveIsolation.TrySwitchNamespace(draft.IsActive, targetSeed, out var reason))
            {
                config.RestoreLoginSettings(previous, out _);
                config.SetCachedSeed(previousCachedSeed, out _);
                return strings.Format("login.error.namespace", ("reason", reason));
            }

            if (!ApMode.TryApplyRuntimeSettings(draft.IsActive, targetSeed, out var modeReason))
            {
                ApSaveIsolation.TrySwitchNamespace(previousModeEnabled, previousModeSeed, out _);
                ApMode.TryApplyRuntimeSettings(previousModeEnabled, previousModeSeed, out _);
                config.RestoreLoginSettings(previous, out _);
                config.SetCachedSeed(previousCachedSeed, out _);
                return strings.Format("login.error.namespace", ("reason", modeReason));
            }

            ApLog.Info(
                "UI",
                draft.IsActive
                    ? $"login switched the active namespace to {ApMode.Seed}; the next save load uses it."
                    : "login disabled Archipelago; the next save load uses vanilla paths.");
        }

        var passwordChanged = !string.Equals(
            draft.Password,
            previous.Password,
            StringComparison.Ordinal);
        var currentSession = ApClient.Current?.Session;
        var alreadyConnected = draft.IsActive
                               && !identityChanged
                               && !passwordChanged
                               && currentSession?.IsConnected == true
                               && string.Equals(
                                   currentSession.Seed,
                                   ApMode.Seed,
                                   StringComparison.Ordinal);

        if (!alreadyConnected)
            ApRuntimeHost.RestartClient();

        // A new login attempt supersedes any queued fatal dialog from the previous
        // failed attempt (including the disable-AP path, which has no Connected event).
        ClearPendingConnectionErrors();

        ApUiEvents.SyncEnvironment();
        return null;
    }

    /// <summary>
    /// Asks the first-run gate to reopen the login screen after a rejected
    /// slot/game/password. It waits for the error dialog to close and for the startup
    /// scene; it never switches a loaded save.
    /// </summary>
    public static void RequestLoginOpen(string reason)
    {
        var instance = _instance;
        if (instance == null)
            return;

        if (instance._settingsScreen is { IsOpen: true })
            return;

        instance.ClosePanels("login requested");
        instance._loginOpenRequested = true;
        instance._loginOpenReason = reason ?? string.Empty;
        instance._autoOpenDone = false;
        instance._nextAutoOpenAttempt = 0;
        ApLog.Info("UI", $"login screen requested: {reason}");
    }

    /// <summary>
    /// Re-reads PlayerData/CloudData from the new namespace without reloading the game.
    /// Used when the server seed changes on the title, before a save is loaded; the
    /// next Start uses the new save tree. The full <see cref="RequestGameReload"/> is
    /// the Boss Rush reset and is unsafe at the title.
    /// </summary>
    public static bool RequestGameReloadCaches(string reason)
    {
        if (!ApRuntimeHost.IsMainThread)
        {
            ApRuntimeHost.Post(() => RequestGameReloadCaches(reason));
            return true;
        }

        ApLog.Info("UI", $"account cache reload requested: {reason}");

        if (!ApJsBridge.TryRequest("game.reloadCaches", null, out _))
        {
            ApMode.MarkRestartRequired("the account-cache reload is unavailable");
            return false;
        }

        ApLog.Info("UI", "account caches reloaded from the server namespace");
        ApUiEvents.ShowToast(
            Strings?.Get("game.caches_reloaded")
            ?? "Using the server save folder.",
            force: true);
        return true;
    }

    /// <summary>
    /// Requests the game's in-process reset after the AP client switched the save
    /// namespace (#72). The reset is the game's own Boss Rush path; it is not a process
    /// restart. Returns false when the JS runtime cannot start it.
    /// </summary>
    public static bool RequestGameReload(string reason)
    {
        if (!ApRuntimeHost.IsMainThread)
        {
            ApRuntimeHost.Post(() => RequestGameReload(reason));
            return true;
        }

        ApLog.Info("UI", $"game reload requested: {reason}");

        if (!ApJsBridge.TryRequest("game.reload", null, out _))
        {
            ApMode.MarkRestartRequired("the in-process game reset is unavailable");
            ApUiEvents.ShowInfo(
                Strings?.Get("game.reload_failed")
                ?? "The game could not be reset. Restart it to use the new seed.",
                key: "game-reload-failed");
            return false;
        }

        ApUiEvents.ShowToast(
            Strings?.Get("game.reload_started")
            ?? "Resetting the game to the server save folder...",
            force: true);
        return true;
    }

    internal static void OnGameReloadFailed(string? reason)
    {
        var text = string.IsNullOrWhiteSpace(reason) ? "unknown error" : reason!;
        ApMode.MarkRestartRequired($"the in-process game reset failed: {text}");
        ApLog.Warn("UI", $"game reload failed: {text}");
        ApUiEvents.ShowInfo(
            Strings?.Format("game.reload_failed_detail", ("reason", text))
            ?? "The game could not be reset. Restart it to use the new seed.",
            key: "game-reload-failed");
    }

    internal static void OnSettingsReloadFailed(string? reason)
        => OnGameReloadFailed(reason);

    private static void ToggleDetails()
    {
        ApDiagnostics.LogSummary("ui.details");

        var instance = _instance;
        if (instance == null || !instance._built || instance._overlay == null)
            return;

        if (instance._externalModal
            || instance._activeDialog != null
            || ApUiBlocking.Transitioning)
        {
            return;
        }

        // A blocked session must remain inspectable even while the game's title/login
        // window reports a blocking input lock. Title info windows (update log, audio
        // tip, newbie settings) are also non-blocking when no real DialogBox is open.
        var titleInfo = ApUiBlocking.IsTitleInfoNonBlocking;
        if (ApUiBlocking.Blocking
            && !titleInfo
            && ApUiEvents.State.Connection != ApUiConnectionState.Blocked)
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

            if (_settingsScreen is { IsOpen: true, AutoOpened: true } && !IsStartupScene(scene))
            {
                ApLog.Warn("UI", $"auto-opened login screen closed in non-startup scene '{scene}'");
                _settingsScreen.Close("scene-nonstartup");
                _settingsScreen.Dispose();
                _settingsScreen = null;
                _externalModal = false;
            }

            if (_settingsScreen is { IsOpen: true } || AnyPanelOpen)
                ApUiInputIsolation.OnSceneChanged();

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

    internal static bool IsStartupScene(string? scene)
        => string.IsNullOrEmpty(scene)
           || scene.Contains("Entry", StringComparison.OrdinalIgnoreCase)
           || scene.Contains("Login", StringComparison.OrdinalIgnoreCase)
           || scene.Contains("Transition", StringComparison.OrdinalIgnoreCase)
           || scene.Contains("Patch", StringComparison.OrdinalIgnoreCase);

    private void OnSceneUnloading(string scene)
    {
        try
        {
            AbandonActiveDialog("scene unload");
            ClosePanels("scene-unload");

            // The first-run login is built before SceneLogin exists and must survive
            // the SceneEntry -> SceneLogin transition; the POC re-applied the input
            // isolation after the title initialized. F9-opened screens still close.
            if (_settingsScreen is { IsOpen: true, AutoOpened: true })
            {
                ApLog.Info("UI", "keeping the auto-opened login screen across the startup scene change");
                _overlay?.ClosePanel();
                _overlay?.SetDialogOpen(false);
                ApUiBlocking.Refresh();
                return;
            }

            _settingsScreen?.Close("scene-unload");
            _settingsScreen?.Dispose();
            _settingsScreen = null;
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
            ApHotkeys.Unregister("ui.settings");
            ApHotkeys.Unregister("ui.log");
            ApHotkeys.Unregister("ui.logtab");
            ApHotkeys.Unregister("ui.chat");
            ApHotkeys.Unregister("ui.progress");
#if BBEE_DIAGNOSTICS
            ApUiSelfTest.Unregister();
#endif
            DisposePanels();
            _settingsScreen?.Dispose();
            _settingsScreen = null;
            ApUiInputIsolation.End();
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
