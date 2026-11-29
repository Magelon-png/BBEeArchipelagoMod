using System;
using System.Text;
using BbEeArchipelagoMod.Config;
using BbEeArchipelagoMod.Items;
using BbEeArchipelagoMod.Runtime;
using BbEeArchipelagoMod.Saves;
using NOAH.UI;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace BbEeArchipelagoMod.UI;

/// <summary>
/// Runtime-built, display-only uGUI surface (#88): the status chip, the in-run dot,
/// the read-only F1 details panel and a small fallback toast used only when the
/// native <c>MessageRoller</c> is unavailable. No <c>GraphicRaycaster</c>, no
/// raycast targets and no second <c>EventSystem</c>: the game's input is untouched.
/// </summary>
public sealed class ApUiOverlay : IDisposable
{
    private readonly ApConfig _config;
    private readonly ApUiStrings _strings;
    private readonly ApUiTheme _theme;
    private readonly StringBuilder _panelText = new();

    private GameObject? _root;
    private Canvas? _canvas;
    private CanvasScaler? _scaler;
    private Vector2 _baseReference = new(1920f, 1080f);

    private GameObject? _chipRoot;
    private Image? _chipDot;
    private TextMeshProUGUI? _chipText;
    private TextMeshProUGUI? _chipHotkeys;

    private GameObject? _dotRoot;
    private Image? _dotImage;

    private GameObject? _panelRoot;
    private TextMeshProUGUI? _panelTitle;
    private TextMeshProUGUI? _panelBody;
    private TextMeshProUGUI? _panelFooter;

    private GameObject? _fallbackRoot;
    private TextMeshProUGUI? _fallbackText;

    private bool _panelOpen;
    private bool _dialogOpen;
    private bool _built;
    private bool _disposed;
    private bool _chipHotkeysLogged;

    private int _lastChipVersion = -1;
    private int _lastPanelVersion = -1;
    private double _nextChipRefresh;
    private double _nextPanelRefresh;

    private string _fallbackMessage = string.Empty;
    private double _fallbackUntil;
    private string _layoutAnchor = string.Empty;
    private float _layoutScale = float.NaN;
    private bool _visibilityInitialized;
    private bool _lastShowChip;
    private bool _lastShowDot;
    private bool _lastShowPanel;
    private bool _lastShowFallback;

    public ApUiOverlay(ApUiStrings strings, ApConfig config)
    {
        _strings = strings;
        _config = config;
        _theme = new ApUiTheme();
    }

    public bool IsAlive => _built && !_disposed && _root != null;

    public bool IsPanelOpen => _panelOpen;

    public void Build()
    {
        if (_built)
            return;

        _root = _theme.CreateRoot("BbEeArchipelagoOverlay");

        _canvas = _root.AddComponent<Canvas>();
        _canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        _canvas.sortingOrder = 30000;

        _scaler = _root.AddComponent<CanvasScaler>();
        _scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        _scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
        _scaler.matchWidthOrHeight = 0.5f;

        ReadReferenceResolution();
        ApplyScale();

        BuildChip();
        BuildRunDot();
        BuildPanel();
        BuildFallbackToast();

        _built = true;
        ApplyLayout();

        ApLog.Info("UI", $"overlay built sort=30000 refRes={_baseReference.x:0}x{_baseReference.y:0} raycast=no");
    }

    /// <summary>Main-thread frame update. Text is repainted only on state changes.</summary>
    public void Tick(
        double now,
        ApUiState state,
        bool inRun,
        bool blocked,
        bool transitioning,
        bool dialogOpen)
    {
        if (!IsAlive)
            return;

        ApplyLayout();

        var enabled = _config.UiEnabled.Value;
        // A blocked AP session is actionable information: keep the chip/panel visible
        // even while the game's title/login window reports blocking, unless a dialog or
        // a real transition owns the screen.
        var connectionBlocked = state.Connection == ApUiConnectionState.Blocked;
        var hide = (blocked && !connectionBlocked) || transitioning || dialogOpen;
        var showPanel = enabled && !hide && _panelOpen;
        var showChip = enabled && !hide && !showPanel
                       && (inRun ? _config.ShowInRunChip.Value : _config.ShowStatusChip.Value);
        var showDot = enabled && !hide && !showPanel && inRun && !showChip;

        SetActive(_chipRoot, showChip);
        SetActive(_dotRoot, showDot);
        SetActive(_panelRoot, showPanel);

        if (_dotImage != null)
            _dotImage.color = DotColor(EffectiveConnection(state));

        var showFallback = enabled
                           && !hide
                           && !_panelOpen
                           && !string.IsNullOrEmpty(_fallbackMessage)
                           && now < _fallbackUntil;

        if (!_visibilityInitialized
            || _lastShowChip != showChip
            || _lastShowDot != showDot
            || _lastShowPanel != showPanel
            || _lastShowFallback != showFallback)
        {
            _visibilityInitialized = true;
            _lastShowChip = showChip;
            _lastShowDot = showDot;
            _lastShowPanel = showPanel;
            _lastShowFallback = showFallback;
            ApLog.Info(
                "UI",
                $"visibility chip={showChip} dot={showDot} panel={showPanel} fallback={showFallback} " +
                $"blocked={blocked} transitioning={transitioning} dialog={dialogOpen} inRun={inRun}");
        }

        SetActive(_fallbackRoot, showFallback);

        if (showChip && (state.Version != _lastChipVersion || now >= _nextChipRefresh))
        {
            RefreshChip(state);
            _lastChipVersion = state.Version;
            _nextChipRefresh = now + 1.0;
        }

        if (showPanel && (state.Version != _lastPanelVersion || now >= _nextPanelRefresh))
        {
            RefreshPanel(state);
            _lastPanelVersion = state.Version;
            _nextPanelRefresh = now + 0.5;
        }
    }

    public void ShowFallbackToast(string text, float duration)
    {
        if (!_built || string.IsNullOrEmpty(text))
            return;

        _fallbackMessage = ApUiTheme.Truncate(ApUiTheme.Escape(text), 180);
        _fallbackUntil = Time.unscaledTimeAsDouble + Math.Max(1.0, duration);

        if (_fallbackText != null)
            _fallbackText.text = _fallbackMessage;
    }

    public void TogglePanel()
    {
        if (_panelOpen)
        {
            ClosePanel();
            return;
        }

        _panelOpen = true;
        _lastPanelVersion = -1;
    }

    public void OpenPanel()
    {
        _panelOpen = true;
        _lastPanelVersion = -1;
    }

    public void ClosePanel() => _panelOpen = false;

    /// <summary>Hides the overlay immediately while one of our native dialogs is open.</summary>
    public void SetDialogOpen(bool open) => _dialogOpen = open;

    public void OnSceneLoaded()
    {
        _panelOpen = false;
        _dialogOpen = false;
        _layoutAnchor = string.Empty;
        _layoutScale = float.NaN;
        if (_canvas != null)
            _canvas.sortingOrder = 30000;
        ReadReferenceResolution();
        ApplyScale();
        ApplyLayout();
    }

    public void Dispose()
    {
        if (_disposed)
            return;

        _disposed = true;
        _built = false;
        _panelOpen = false;

        if (_root != null)
        {
            UnityEngine.Object.Destroy(_root);
            _root = null;
        }

        _canvas = null;
        _scaler = null;
        _chipRoot = null;
        _chipDot = null;
        _chipText = null;
        _chipHotkeys = null;
        _dotRoot = null;
        _dotImage = null;
        _panelRoot = null;
        _panelTitle = null;
        _panelBody = null;
        _panelFooter = null;
        _fallbackRoot = null;
        _fallbackText = null;

        _theme.Dispose();
        ApLog.Info("UI", "overlay destroyed");
    }

    private void BuildChip()
    {
        if (_root == null)
            return;

        _chipRoot = _theme.CreateUi("StatusChip", _root.transform);
        _theme.AddImage(_chipRoot, new Color(0.09f, 0.10f, 0.14f, 0.86f));

        var dot = _theme.CreateUi("StatusDot", _chipRoot.transform);
        _chipDot = _theme.AddImage(dot, DotColor(ApUiConnectionState.Idle));
        ApUiTheme.SetRect(
            dot.GetComponent<RectTransform>(),
            new Vector2(0f, 1f),
            new Vector2(0f, 1f),
            new Vector2(0f, 1f),
            new Vector2(14f, -14f),
            new Vector2(14f, 14f));

        var textGo = _theme.CreateUi("StatusText", _chipRoot.transform);
        _chipText = _theme.AddText(
            textGo,
            17f,
            TextAlignmentOptions.TopLeft,
            wrap: false,
            overflow: TextOverflowModes.Ellipsis,
            lineSpacing: 2f);
        ApUiTheme.Stretch(textGo.GetComponent<RectTransform>(), 38f, 30f, 12f, 10f);

        // The shortcut bar is a separate label at the bottom so a third text line plus
        // a fourth shortcut line can never compete for the same clipped text area.
        var hotkeysGo = _theme.CreateUi("StatusHotkeys", _chipRoot.transform);
        _chipHotkeys = _theme.AddText(
            hotkeysGo,
            13f,
            TextAlignmentOptions.MidlineLeft,
            wrap: false,
            overflow: TextOverflowModes.Ellipsis);
        _chipHotkeys.color = new Color(0.60f, 0.64f, 0.72f, 1f);
        var hotkeysRect = hotkeysGo.GetComponent<RectTransform>();
        hotkeysRect.anchorMin = new Vector2(0f, 0f);
        hotkeysRect.anchorMax = new Vector2(1f, 0f);
        hotkeysRect.pivot = new Vector2(0.5f, 0f);
        hotkeysRect.anchoredPosition = new Vector2(0f, 8f);
        hotkeysRect.sizeDelta = new Vector2(-26f, 18f);
    }

    private void BuildRunDot()
    {
        if (_root == null)
            return;

        _dotRoot = _theme.CreateUi("RunDot", _root.transform);
        _dotImage = _theme.AddImage(_dotRoot, DotColor(ApUiConnectionState.Idle));
    }

    private void BuildPanel()
    {
        if (_root == null)
            return;

        _panelRoot = _theme.CreateUi("DetailsPanel", _root.transform);
        _theme.AddImage(_panelRoot, new Color(0.04f, 0.05f, 0.08f, 0.94f));

        var titleGo = _theme.CreateUi("Title", _panelRoot.transform);
        _panelTitle = _theme.AddText(
            titleGo,
            26f,
            TextAlignmentOptions.MidlineLeft,
            wrap: false,
            overflow: TextOverflowModes.Ellipsis);
        ApUiTheme.SetRect(
            titleGo.GetComponent<RectTransform>(),
            new Vector2(0f, 1f),
            new Vector2(1f, 1f),
            new Vector2(0.5f, 1f),
            new Vector2(0f, -16f),
            new Vector2(0f, 38f));
        var titleRect = titleGo.GetComponent<RectTransform>();
        titleRect.offsetMin = new Vector2(28f, titleRect.offsetMin.y);
        titleRect.offsetMax = new Vector2(-28f, titleRect.offsetMax.y);

        var bodyGo = _theme.CreateUi("Body", _panelRoot.transform);
        _panelBody = _theme.AddText(
            bodyGo,
            16f,
            TextAlignmentOptions.TopLeft,
            wrap: false,
            overflow: TextOverflowModes.Ellipsis,
            lineSpacing: 2f);
        ApUiTheme.Stretch(bodyGo.GetComponent<RectTransform>(), 28f, 52f, 28f, 66f);

        var footerGo = _theme.CreateUi("Footer", _panelRoot.transform);
        _panelFooter = _theme.AddText(
            footerGo,
            15f,
            TextAlignmentOptions.MidlineRight,
            wrap: false,
            overflow: TextOverflowModes.Ellipsis);
        ApUiTheme.SetRect(
            footerGo.GetComponent<RectTransform>(),
            new Vector2(0f, 0f),
            new Vector2(1f, 0f),
            new Vector2(0.5f, 0f),
            new Vector2(0f, 14f),
            new Vector2(0f, 26f));
        var footerRect = footerGo.GetComponent<RectTransform>();
        footerRect.offsetMin = new Vector2(28f, footerRect.offsetMin.y);
        footerRect.offsetMax = new Vector2(-28f, footerRect.offsetMax.y);

        SetActive(_panelRoot, false);
    }

    private void BuildFallbackToast()
    {
        if (_root == null)
            return;

        _fallbackRoot = _theme.CreateUi("FallbackToast", _root.transform);
        _theme.AddImage(_fallbackRoot, new Color(0.09f, 0.10f, 0.14f, 0.90f));

        var textGo = _theme.CreateUi("Text", _fallbackRoot.transform);
        _fallbackText = _theme.AddText(
            textGo,
            18f,
            TextAlignmentOptions.Center,
            wrap: false,
            overflow: TextOverflowModes.Ellipsis);
        ApUiTheme.Stretch(textGo.GetComponent<RectTransform>(), 14f, 8f, 14f, 8f);

        SetActive(_fallbackRoot, false);
    }

    private void RefreshChip(ApUiState state)
    {
        if (_chipText == null)
            return;

        if (_chipDot != null)
            _chipDot.color = DotColor(EffectiveConnection(state));

        if (_dotImage != null)
            _dotImage.color = DotColor(EffectiveConnection(state));

        var seed = SeedText(string.IsNullOrEmpty(ApMode.Seed) ? state.Seed : ApMode.Seed);
        var slot = ShortSlot(state.Slot);

        _chipText.text =
            StatusText(state) + "\n" +
            _strings.Format(
                "status.seed_slot_team",
                ("seed", seed),
                ("slot", slot),
                ("team", state.Team)) + "\n" +
            _strings.Format(
                "status.items_checks",
                ("items", state.ItemsReceived),
                ("checks", state.LocationsChecked));

        if (_chipHotkeys != null)
        {
            _chipHotkeys.text = HotkeyBarText();

            if (!_chipHotkeysLogged)
            {
                _chipHotkeysLogged = true;
                ApLog.Info("UI", $"chip shortcuts '{_chipHotkeys.text}'");
            }
        }

        ApLog.Js($"chip status='{StatusText(state)}' seed='{seed}' slot='{slot}' items={state.ItemsReceived} checks={state.LocationsChecked}");
    }

    private void RefreshPanel(ApUiState state)
    {
        if (_panelBody == null)
            return;

        _panelText.Clear();
        AppendField("panel.connection", StatusText(state));
        AppendField(
            "panel.build",
            _strings.Get(ApVersion.IsDebugBuild ? "panel.build.debug" : "panel.build.release"));
        AppendField(
            "panel.seed",
            SeedText(string.IsNullOrEmpty(ApMode.Seed) ? state.Seed : ApMode.Seed));
        if (ApMode.IsPendingSeed)
            AppendField("panel.seed_source", _strings.Get("panel.seed_source_server"));
        if (RestartRequired())
            AppendField("panel.restart", _strings.Get("panel.restart_required"));
        AppendField("panel.config_source", ConfigSourceText());
        AppendField("panel.slot", Value(state.Slot));
        AppendField("panel.team", state.Team.ToString());
        AppendField(
            "panel.server",
            $"{Value(state.Host)}:{state.Port} ({(state.Tls ? "wss" : "ws")})");
        AppendField("panel.game", Value(state.Game));
        AppendField("panel.ap_path", Value(state.ApPath));
        AppendField(
            "panel.save",
            SaveText(state));
        AppendField("panel.items", state.ItemsReceived.ToString());
        AppendField("panel.checks", state.LocationsChecked.ToString());
        AppendField("panel.traps", TrapsText(state));
        AppendField(
            "panel.filler",
            string.IsNullOrEmpty(state.FillerBuffer)
                ? _strings.Get("panel.none")
                : ApUiTheme.Escape(state.FillerBuffer));
        AppendField(
            "panel.last_error",
            string.IsNullOrEmpty(state.LastError)
                ? _strings.Get("panel.none")
                : ApUiTheme.Escape(ApUiTheme.Truncate(state.LastError, 120)));

        if (state.Replay)
            _panelText.Append(_strings.Get("panel.replay")).Append('\n');

        _panelText.Append('\n');
        _panelText.Append("<b>").Append(_strings.Get("panel.recent_items")).Append("</b>\n");
        if (state.RecentItems.Count == 0)
        {
            _panelText.Append("  ").Append(_strings.Get("panel.none")).Append('\n');
        }
        else
        {
            for (var index = 0; index < state.RecentItems.Count && index < 2; index++)
            {
                var item = state.RecentItems[index];
                _panelText
                    .Append("  \u00B7 <color=")
                    .Append(ItemColor(item.Type))
                    .Append('>')
                    .Append(ApUiTheme.Escape(ApUiTheme.Truncate(item.Name, 64)))
                    .Append("</color>");

                if (!string.IsNullOrEmpty(item.Detail))
                    _panelText.Append(" (").Append(ApUiTheme.Escape(ApUiTheme.Truncate(item.Detail, 28))).Append(')');

                _panelText.Append('\n');
            }
        }

        _panelText.Append('\n');
        _panelText.Append("<b>").Append(_strings.Get("panel.recent_checks")).Append("</b>\n");
        if (state.RecentChecks.Count == 0)
        {
            _panelText.Append("  ").Append(_strings.Get("panel.none")).Append('\n');
        }
        else
        {
            for (var index = 0; index < state.RecentChecks.Count && index < 2; index++)
            {
                _panelText
                    .Append("  \u00B7 ")
                    .Append(ApUiTheme.Escape(ApUiTheme.Truncate(state.RecentChecks[index].Name, 72)))
                    .Append('\n');
            }
        }

        _panelText.Append('\n');
        _panelText.Append(ApUiTheme.Escape(_strings.Get("panel.tracker_hint")));
        _panelText.Append('\n');
        _panelText.Append("<color=#9AA3B2>")
            .Append(ApUiTheme.Escape(HotkeyBarText(includeProgress: true)))
            .Append("</color>");

        _panelBody.text = _panelText.ToString();

        if (_panelTitle != null)
            _panelTitle.text = _strings.Get("panel.title");

        if (_panelFooter != null)
            _panelFooter.text = _strings.Format("panel.footer", ("key", _config.Hotkey.Value));
    }

    private void AppendField(string labelKey, string value)
    {
        _panelText
            .Append("<b>")
            .Append(_strings.Get(labelKey))
            .Append("</b>  ")
            .Append(value)
            .Append('\n');
    }

    /// <summary>Active shortcuts shown on the chip and in the F1 details panel.</summary>
    private string HotkeyBarText(bool includeProgress = false)
        => _strings.Format(
            includeProgress ? "hotkey.bar.panel" : "hotkey.bar",
            ("details", ApUiTheme.Escape(_config.Hotkey.Value)),
            ("progress", ApUiTheme.Escape(_config.ProgressHotkey.Value)),
            ("log", ApUiTheme.Escape(_config.LogHotkey.Value)),
            ("chat", ApUiTheme.Escape(_config.ChatHotkey.Value)),
            ("login", ApUiTheme.Escape(_config.SettingsHotkey.Value)));

    private static bool RestartRequired() => ApMode.RestartRequired;

    private string SeedText(string? seed)
    {
        if (ApMode.IsPendingSeed)
            return _strings.Get("status.seed_pending");

        return Value(seed);
    }

    private string ConfigSourceText()
    {
        var path = _config.File.ConfigFilePath;
        return _strings.Get("panel.config_source.bepinex") + " " +
               ApUiTheme.Escape(ApUiTheme.Truncate(path, 96));
    }

    private string SaveText(ApUiState state)
    {
        var text = state.SaveLoaded
            ? _strings.Format("panel.save_loaded", ("slot", Value(state.SaveSlot)))
            : _strings.Get("panel.save_not_loaded");

        if (state.SaveState == ApSaveState.Foreign || state.SaveState == ApSaveState.Blocked)
            text += " [" + state.SaveState + "]";

        return text;
    }

    private string TrapsText(ApUiState state)
    {
        if (state.Traps.Count == 0)
            return _strings.Get("panel.none");

        var builder = new StringBuilder();
        for (var index = 0; index < state.Traps.Count && index < 3; index++)
        {
            if (index > 0)
                builder.Append(", ");

            var trap = state.Traps[index];
            builder
                .Append(ApUiTheme.Escape(ApUiTheme.Truncate(trap.Name, 32)))
                .Append(" (")
                .Append(ApUiTheme.Escape(trap.Status));

            if (trap.Rooms > 0)
                builder.Append(", ").Append(trap.Rooms).Append(" rooms");

            builder.Append(')');
        }

        return builder.ToString();
    }

    private string StatusText(ApUiState state)
    {
        if (!ApMode.Enabled)
            return _strings.Get("status.disabled");

        if (state.SaveState == ApSaveState.Blocked || state.Connection == ApUiConnectionState.Blocked)
            return _strings.Get("status.blocked");

        if (state.SaveState == ApSaveState.Foreign || ApItemApplier.RequiresAdoption)
            return _strings.Get("status.adoption_required");

        switch (state.Connection)
        {
            case ApUiConnectionState.Disabled:
                return _strings.Get("status.disabled");
            case ApUiConnectionState.Connecting:
                return _strings.Get("status.connecting");
            case ApUiConnectionState.Connected:
                return _strings.Get("status.connected");
            case ApUiConnectionState.Backoff:
                return state.BackoffSeconds >= 0
                    ? _strings.Format("status.backoff_seconds", ("seconds", state.BackoffSeconds))
                    : _strings.Get("status.backoff");
            case ApUiConnectionState.Idle:
                return state.SaveLoaded
                    ? _strings.Get("status.idle")
                    : _strings.Get("status.waiting_save");
            default:
                return _strings.Get("status.idle");
        }
    }

    private void ApplyLayout()
    {
        if (!_built || _root == null)
            return;

        var anchor = _config.Anchor.Value ?? string.Empty;
        var scaleValue = _config.Scale.Value;
        if (string.Equals(anchor, _layoutAnchor, StringComparison.Ordinal)
            && Math.Abs(scaleValue - _layoutScale) < 0.001f)
        {
            return;
        }

        _layoutAnchor = anchor;
        _layoutScale = scaleValue;
        ApplyScale();

        ResolveAnchor(anchor, out var anchorMin, out var anchorMax, out var pivot, out var position);

        if (_chipRoot != null)
        {
            ApUiTheme.SetRect(
                _chipRoot.GetComponent<RectTransform>(),
                anchorMin,
                anchorMax,
                pivot,
                position,
                new Vector2(460f, 124f));
        }

        if (_dotRoot != null)
        {
            ApUiTheme.SetRect(
                _dotRoot.GetComponent<RectTransform>(),
                anchorMin,
                anchorMax,
                pivot,
                position,
                new Vector2(12f, 12f));
        }

        if (_fallbackRoot != null)
        {
            ApUiTheme.SetRect(
                _fallbackRoot.GetComponent<RectTransform>(),
                new Vector2(0.5f, 1f),
                new Vector2(0.5f, 1f),
                new Vector2(0.5f, 1f),
                new Vector2(0f, -24f),
                new Vector2(680f, 56f));
        }

        if (_panelRoot != null)
        {
            ApUiTheme.SetRect(
                _panelRoot.GetComponent<RectTransform>(),
                new Vector2(0.5f, 0.5f),
                new Vector2(0.5f, 0.5f),
                new Vector2(0.5f, 0.5f),
                Vector2.zero,
                new Vector2(980f, 640f));
        }
    }

    private void ApplyScale()
    {
        if (_scaler == null)
            return;

        var scale = Mathf.Clamp(_config.Scale.Value, 0.5f, 2f);
        _scaler.referenceResolution = _baseReference / scale;
    }

    private void ReadReferenceResolution()
    {
        try
        {
            var ui = UIManager.Instance;
            if (ui == null)
                return;

            var resolution = ui.GetReferenceResolution();
            if (resolution.x >= 100f && resolution.y >= 100f)
                _baseReference = resolution;
        }
        catch (Exception exception)
        {
            ApLog.RateLimited(
                "ui-reference-resolution",
                TimeSpan.FromSeconds(10),
                "UI",
                $"reference resolution unavailable: {exception.GetType().Name}: {exception.Message}");
        }
    }

    private static void ResolveAnchor(
        string? anchor,
        out Vector2 anchorMin,
        out Vector2 anchorMax,
        out Vector2 pivot,
        out Vector2 position)
    {
        const float margin = 24f;
        var value = (anchor ?? string.Empty).Trim().ToLowerInvariant();

        switch (value)
        {
            case "top-left":
                anchorMin = anchorMax = new Vector2(0f, 1f);
                pivot = new Vector2(0f, 1f);
                position = new Vector2(margin, -margin);
                break;
            case "bottom-left":
                anchorMin = anchorMax = new Vector2(0f, 0f);
                pivot = new Vector2(0f, 0f);
                position = new Vector2(margin, margin);
                break;
            case "bottom-right":
                anchorMin = anchorMax = new Vector2(1f, 0f);
                pivot = new Vector2(1f, 0f);
                position = new Vector2(-margin, margin);
                break;
            default:
                anchorMin = anchorMax = new Vector2(1f, 1f);
                pivot = new Vector2(1f, 1f);
                position = new Vector2(-margin, -margin);
                break;
        }
    }

    private static Color DotColor(ApUiConnectionState state)
        => state switch
        {
            ApUiConnectionState.Connected => new Color(0.30f, 0.85f, 0.45f, 1f),
            ApUiConnectionState.Connecting => new Color(1.00f, 0.80f, 0.25f, 1f),
            ApUiConnectionState.Backoff => new Color(1.00f, 0.55f, 0.20f, 1f),
            ApUiConnectionState.Blocked => new Color(1.00f, 0.30f, 0.30f, 1f),
            ApUiConnectionState.Idle => new Color(0.65f, 0.68f, 0.72f, 1f),
            _ => new Color(0.40f, 0.42f, 0.46f, 1f)
        };

    private static ApUiConnectionState EffectiveConnection(ApUiState state)
        => state.SaveState == ApSaveState.Blocked
            ? ApUiConnectionState.Blocked
            : state.SaveState == ApSaveState.Foreign
                ? ApUiConnectionState.Backoff
                : state.Connection;

    private static string ItemColor(ApUiItemType type)
        => type switch
        {
            ApUiItemType.Progression => "#C77DFF",
            ApUiItemType.Useful => "#4FA3FF",
            ApUiItemType.Filler => "#40E0E0",
            ApUiItemType.Trap => "#FF4D4D",
            _ => "#D9DEE6"
        };

    private static string ShortSlot(string? slot)
    {
        var value = ApUiTheme.Escape(slot);
        if (value.Length <= 16)
            return string.IsNullOrEmpty(value) ? "unset" : value;

        return value[..13] + "...";
    }

    private static string Value(string? text)
        => string.IsNullOrEmpty(text) ? "unset" : ApUiTheme.Escape(text);

    private static void SetActive(GameObject? go, bool active)
    {
        if (go != null && go.activeSelf != active)
            go.SetActive(active);
    }
}
