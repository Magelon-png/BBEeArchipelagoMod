using System;
using System.Collections.Generic;
using BbEeArchipelagoMod.Client;
using BbEeArchipelagoMod.Config;
using BbEeArchipelagoMod.Runtime;
using NOAH.UI;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace BbEeArchipelagoMod.UI;

/// <summary>
/// Title-only Archipelago login screen (#89). It edits exactly three values: a combined
/// <c>host:port</c> field (optional <c>ws://</c>/<c>wss://</c> scheme, <c>wss://</c> by
/// default), an optional password, and the slot name. The seed and DeathLink are not
/// login fields: the AP server provides them after connection (#72). The password is
/// masked and kept in <see cref="ApSecrets"/> only.
/// </summary>
public sealed class ApSettingsScreen : IDisposable
{
    private const float PanelWidth = 860f;
    private const float PanelHeight = 430f;
    private const float RowHeight = 44f;
    private const float RowGap = 12f;
    private const float RowStart = -96f;
    private const float LabelLeft = 32f;
    private const float LabelWidth = 240f;
    private const float ValueLeft = 288f;
    private const float ValueWidth = 540f;
    private const int DefaultPort = 38281;

    private static readonly Color NormalField = new(0.10f, 0.11f, 0.15f, 0.98f);
    private static readonly Color FocusedField = new(0.18f, 0.25f, 0.34f, 0.99f);
    private static readonly Color SaveColor = new(0.16f, 0.52f, 0.34f, 0.99f);
    private static readonly Color SaveFocused = new(0.22f, 0.66f, 0.44f, 0.99f);
    private static readonly Color CancelColor = new(0.22f, 0.23f, 0.27f, 0.99f);
    private static readonly Color CancelFocused = new(0.36f, 0.38f, 0.44f, 0.99f);

    private readonly ApUiStrings _strings;
    private readonly ApConfig _config;
    private readonly Func<ApLoginSettings, string?> _onSave;
    private readonly List<Row> _rows = new();

    private ApUiTheme? _theme;
    private GameObject? _root;
    private Canvas? _canvas;
    private CanvasScaler? _scaler;
    private Transform? _panelTransform;
    private TextMeshProUGUI? _errorText;
    private GameObject? _confirmRoot;
    private TextMeshProUGUI? _confirmText;
    private Image? _confirmStayImage;
    private Image? _confirmCloseImage;
    private TextMeshProUGUI? _confirmStayText;
    private TextMeshProUGUI? _confirmCloseText;
    private Action? _confirmAccept;

    private Vector2 _baseReference = new(1920f, 1080f);
    private bool _open;
    private bool _disposed;
    private bool _awaitingConnect;
    private bool _hasError;
    private bool _confirmOpen;
    private int _confirmFocus;
    private string _confirmReason = string.Empty;
    private string _lastStatus = string.Empty;
    private int _focus;
    private int _caret;

    public ApSettingsScreen(
        ApUiStrings strings,
        ApConfig config,
        Func<ApLoginSettings, string?> onSave)
    {
        _strings = strings;
        _config = config;
        _onSave = onSave;
    }

    public bool IsOpen => _open;

    /// <summary>True when this instance was opened by the first-run gate, not F9.</summary>
    public bool AutoOpened { get; private set; }

    /// <summary>
    /// Title-only entry gate from the validated #14 POC. A loaded save is allowed:
    /// the game can return to <c>SceneLogin</c> without calling <c>UnloadData</c>
    /// (observed after a blocked reconnect), and F9 must still open the login screen
    /// to reconnect. The scene/Login-window/dialog checks below keep it title-only.
    /// </summary>
    public static bool CanOpen()
    {
        try
        {
            if (!ApRuntimeHost.IsMainThread)
                return false;

            if (!GameGate.IsGameReady)
                return false;

            var ui = UIManager.Instance;
            if (ui == null || TMP_Settings.instance == null || TMP_Settings.defaultFontAsset == null)
                return false;

            var scene = NOAH.Scene.SceneBase.CurrentScene;
            if (scene == null || !string.Equals(scene.SceneName, "SceneLogin", StringComparison.Ordinal))
                return false;

            if (ui.FindWindow("Login") == null)
                return false;
            if (ui.FindWindow("GameArchive") != null)
                return false;
            if (ui.FindWindow("Lobby") != null)
                return false;
            if (ui.FindWindow("DialogBox") != null)
                return false;
            if (ui.FindWindow("Loading") != null)
                return false;
            if (ui.FindWindow("GameSettings") != null)
                return false;

            ApUiBlocking.Refresh();
            if (ApUiBlocking.Transitioning)
                return false;

            // UpdateLog/MessageTipWithAudio/NewbieAudioSettings can hold an input lock
            // on the title without being a modal DialogBox; F9 must still work there.
            if (ApUiBlocking.Blocking && !ApUiBlocking.IsTitleInfoNonBlocking)
                return false;

            if (ApUiHost.HasOpenDialog)
                return false;

            return true;
        }
        catch (Exception exception)
        {
            ApLog.RateLimited(
                "login-can-open",
                TimeSpan.FromSeconds(10),
                "UI",
                $"login entry probe failed: {exception.GetType().Name}: {exception.Message}");
            return false;
        }
    }

    /// <summary>
    /// First-run gate from the #14 POC. Unlike <see cref="CanOpen"/> it does not wait
    /// for GameGlobal/SceneLogin/Login: the screen builds as soon as UIManager and TMP
    /// exist, before the title is interactive, and survives the startup scene change.
    /// </summary>
    public static bool CanAutoOpen()
    {
        try
        {
            if (!ApRuntimeHost.IsMainThread)
                return false;

            if (GameGate.IsSaveLoaded || ApUiHost.HasOpenDialog)
                return false;

            var ui = UIManager.Instance;
            if (ui == null || TMP_Settings.instance == null || TMP_Settings.defaultFontAsset == null)
                return false;

            // The first-run screen belongs to the startup/title flow only. An empty
            // scene is allowed because the scene can still be initializing.
            var scene = NOAH.Scene.SceneBase.CurrentScene?.SceneName ?? string.Empty;
            if (!ApUiHost.IsStartupScene(scene))
                return false;

            // Do not cover a native dialog. Loading/movie transitions are deliberately
            // allowed: the POC opened the blocker before SceneLogin was interactive.
            return ui.FindWindow("DialogBox") == null;
        }
        catch (Exception exception)
        {
            ApLog.RateLimited(
                "login-can-auto-open",
                TimeSpan.FromSeconds(10),
                "UI",
                $"login auto-open probe failed: {exception.GetType().Name}: {exception.Message}");
            return false;
        }
    }

    public void Open(bool autoOpened = false)
    {
        if (_open)
            return;

        try
        {
            AutoOpened = autoOpened;
            Build();
            _open = true;
            _focus = 0;
            _caret = TextRow?.Text.Length ?? 0;
            RefreshAll();
            ApUiInputIsolation.Begin();
            ApLog.Info("UI", $"login screen open source={ApUiTheme.Escape(_config.File.ConfigFilePath)}");
        }
        catch (Exception exception)
        {
            ApLog.Exception("UI", "login screen build failed", exception);
            DisposeUi();
            throw;
        }
    }

    public void Close(string reason = "unspecified")
    {
        if (!_open && _root == null)
            return;

        _open = false;
        AutoOpened = false;
        _awaitingConnect = false;
        ApUiInputIsolation.End();
        DisposeUi();
        ApLog.Info("UI", $"login screen closed reason={reason}");
    }

    public void Tick(double now)
    {
        if (!_open)
            return;

        ApUiInputIsolation.Tick(now);
        CheckConnection();

        if (!_open)
            return;

        HandleMouse();
        HandleKeyboard();
        RefreshAll();
    }

    private void CheckConnection()
    {
        if (!_awaitingConnect)
            return;

        var client = ApClient.Current;
        if (client == null)
        {
            SetStatus(_strings.Get("login.connecting"));
            return;
        }

        var session = client.Session;
        switch (session.State)
        {
            case ApClientState.Connected:
                // A pending seed switches the namespace in the client and reloads the
                // game; the final connected session is the one that matches ApMode.
                if (string.Equals(session.Seed, ApMode.Seed, StringComparison.Ordinal))
                {
                    ApUiEvents.ShowToast(_strings.Get("login.connected"));
                    Close("connected");
                }
                else
                {
                    SetStatus(_strings.Get("login.connecting"));
                }

                return;

            case ApClientState.Blocked:
                _awaitingConnect = false;
                SetError(string.IsNullOrEmpty(session.LastError)
                    ? _strings.Get("login.error.connect_failed")
                    : session.LastError);
                return;

            case ApClientState.Backoff:
                SetStatus(_strings.Format(
                    "login.connecting_retry",
                    ("error", string.IsNullOrEmpty(session.LastError)
                        ? _strings.Get("login.error.connect_failed")
                        : session.LastError),
                    ("seconds", Math.Max(0, session.BackoffSeconds))));
                return;

            case ApClientState.Disabled:
                _awaitingConnect = false;
                SetError(_strings.Get("login.error.client_disabled"));
                return;

            default:
                SetStatus(_strings.Get("login.connecting"));
                return;
        }
    }

    public void Dispose()
    {
        if (_disposed)
            return;

        _disposed = true;
        Close("dispose");
    }

    private Row? TextRow => _focus >= 0 && _focus < _rows.Count ? _rows[_focus] : null;

    private void Build()
    {
        _theme = new ApUiTheme();
        _root = _theme.CreateRoot("BbEeArchipelagoLogin");

        _canvas = _root.AddComponent<Canvas>();
        _canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        _canvas.sortingOrder = 31000;

        _scaler = _root.AddComponent<CanvasScaler>();
        _scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        _scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
        _scaler.matchWidthOrHeight = 0.5f;

        _root.AddComponent<GraphicRaycaster>();
        ReadReferenceResolution();
        var scale = Mathf.Clamp(_config.Scale.Value, 0.5f, 2f);
        _scaler.referenceResolution = _baseReference / scale;

        var blocker = _theme.CreateUi("Blocker", _root.transform);
        var blockerImage = _theme.AddImage(blocker, Color.black);
        blockerImage.raycastTarget = true;
        ApUiTheme.Stretch(blocker.GetComponent<RectTransform>(), 0f, 0f, 0f, 0f);

        var panel = _theme.CreateUi("Panel", _root.transform);
        var panelImage = _theme.AddImage(panel, new Color(0.07f, 0.08f, 0.11f, 0.99f));
        panelImage.raycastTarget = true;
        ApUiTheme.SetRect(
            panel.GetComponent<RectTransform>(),
            new Vector2(0.5f, 0.5f),
            new Vector2(0.5f, 0.5f),
            new Vector2(0.5f, 0.5f),
            Vector2.zero,
            new Vector2(PanelWidth, PanelHeight));

        _panelTransform = panel.transform;
        BuildHeader(panel.transform);

        AddText("Server", "login.server", FormatServer(_config), 192, RowKind.Text, 0);
        AddText("Password", "login.password", ApSecrets.Password, 128, RowKind.Password, 1);
        AddText("SlotName", "login.slot", _config.SlotName.Value ?? string.Empty, 64, RowKind.Text, 2);

        BuildFooter(panel.transform);
        BuildConfirm();
        ApLog.Info(
            "UI",
            $"login screen built refRes={_baseReference.x:0}x{_baseReference.y:0} " +
            $"rows={_rows.Count} sort=31000");
    }

    private void BuildHeader(Transform panel)
    {
        if (_theme == null)
            return;

        var titleGo = _theme.CreateUi("Title", panel);
        var title = _theme.AddText(titleGo, 28f, TextAlignmentOptions.MidlineLeft);
        title.text = _strings.Get("login.title");
        ApUiTheme.SetRect(
            titleGo.GetComponent<RectTransform>(),
            new Vector2(0f, 1f),
            new Vector2(0f, 1f),
            new Vector2(0f, 1f),
            new Vector2(LabelLeft, -18f),
            new Vector2(PanelWidth - LabelLeft * 2f, 34f));

        var subtitleGo = _theme.CreateUi("Subtitle", panel);
        var subtitle = _theme.AddText(subtitleGo, 15f, TextAlignmentOptions.MidlineLeft);
        subtitle.text = _strings.Get("login.subtitle");
        subtitle.color = new Color(0.72f, 0.75f, 0.80f, 1f);
        ApUiTheme.SetRect(
            subtitleGo.GetComponent<RectTransform>(),
            new Vector2(0f, 1f),
            new Vector2(0f, 1f),
            new Vector2(0f, 1f),
            new Vector2(LabelLeft, -52f),
            new Vector2(PanelWidth - LabelLeft * 2f, 22f));
    }

    private void AddText(string key, string labelKey, string value, int maxLength, RowKind kind, int index)
    {
        if (_theme == null)
            return;

        var top = RowStart - index * (RowHeight + RowGap);

        var labelGo = _theme.CreateUi($"Label_{key}", PanelTransform);
        var label = _theme.AddText(labelGo, 18f, TextAlignmentOptions.MidlineLeft);
        label.text = _strings.Get(labelKey);
        ApUiTheme.SetRect(
            labelGo.GetComponent<RectTransform>(),
            new Vector2(0f, 1f),
            new Vector2(0f, 1f),
            new Vector2(0f, 1f),
            new Vector2(LabelLeft, top),
            new Vector2(LabelWidth, RowHeight));

        var boxGo = _theme.CreateUi($"Value_{key}", PanelTransform);
        var boxImage = _theme.AddImage(boxGo, NormalField);
        boxImage.raycastTarget = true;
        ApUiTheme.SetRect(
            boxGo.GetComponent<RectTransform>(),
            new Vector2(0f, 1f),
            new Vector2(0f, 1f),
            new Vector2(0f, 1f),
            new Vector2(ValueLeft, top),
            new Vector2(ValueWidth, RowHeight));

        var valueGo = _theme.CreateUi("Text", boxGo.transform);
        var valueText = _theme.AddText(valueGo, 18f, TextAlignmentOptions.MidlineLeft);
        ApUiTheme.Stretch(valueGo.GetComponent<RectTransform>(), 10f, 6f, 10f, 6f);

        _rows.Add(new Row
        {
            Key = key,
            LabelKey = labelKey,
            Kind = kind,
            Text = value ?? string.Empty,
            MaxLength = maxLength,
            Background = boxImage,
            Value = valueText,
            ValueRect = boxGo.GetComponent<RectTransform>()
        });
    }

    private void BuildFooter(Transform panel)
    {
        if (_theme == null)
            return;

        var errorGo = _theme.CreateUi("Error", panel);
        _errorText = _theme.AddText(errorGo, 16f, TextAlignmentOptions.MidlineLeft, wrap: true);
        _errorText.color = new Color(1f, 0.38f, 0.38f, 1f);
        ApUiTheme.SetRect(
            errorGo.GetComponent<RectTransform>(),
            new Vector2(0f, 1f),
            new Vector2(0f, 1f),
            new Vector2(0f, 1f),
            new Vector2(LabelLeft, -264f),
            new Vector2(PanelWidth - LabelLeft * 2f, 44f));

        var hintGo = _theme.CreateUi("Hint", panel);
        var hint = _theme.AddText(hintGo, 14f, TextAlignmentOptions.MidlineLeft);
        hint.text = _strings.Get("login.hint");
        hint.color = new Color(0.62f, 0.66f, 0.72f, 1f);
        ApUiTheme.SetRect(
            hintGo.GetComponent<RectTransform>(),
            new Vector2(0f, 1f),
            new Vector2(0f, 1f),
            new Vector2(0f, 1f),
            new Vector2(LabelLeft, -316f),
            new Vector2(PanelWidth - LabelLeft * 2f, 22f));

        AddButton("Save", "login.save", SaveColor, SaveFocused, ValueLeft, -342f);
        AddButton("Cancel", "login.cancel", CancelColor, CancelFocused, ValueLeft + 275f, -342f);
    }

    private void AddButton(string key, string labelKey, Color color, Color focused, float left, float top)
    {
        if (_theme == null)
            return;

        var go = _theme.CreateUi($"Button_{key}", PanelTransform);
        var image = _theme.AddImage(go, color);
        image.raycastTarget = true;
        ApUiTheme.SetRect(
            go.GetComponent<RectTransform>(),
            new Vector2(0f, 1f),
            new Vector2(0f, 1f),
            new Vector2(0f, 1f),
            new Vector2(left, top),
            new Vector2(250f, 46f));

        var textGo = _theme.CreateUi("Text", go.transform);
        var text = _theme.AddText(textGo, 18f, TextAlignmentOptions.Center);
        text.text = _strings.Get(labelKey);
        ApUiTheme.Stretch(textGo.GetComponent<RectTransform>(), 8f, 4f, 8f, 4f);

        _rows.Add(new Row
        {
            Key = key,
            LabelKey = labelKey,
            Kind = key == "Save" ? RowKind.Save : RowKind.Cancel,
            Background = image,
            Value = text,
            ValueRect = go.GetComponent<RectTransform>(),
            Normal = color,
            Focused = focused
        });
    }

    private void BuildConfirm()
    {
        if (_theme == null || _root == null)
            return;

        _confirmRoot = _theme.CreateUi("ConfirmClose", _root.transform);
        var blocker = _theme.AddImage(_confirmRoot, new Color(0f, 0f, 0f, 0.72f));
        blocker.raycastTarget = true;
        ApUiTheme.Stretch(_confirmRoot.GetComponent<RectTransform>(), 0f, 0f, 0f, 0f);

        var panel = _theme.CreateUi("ConfirmPanel", _confirmRoot.transform);
        var panelImage = _theme.AddImage(panel, new Color(0.07f, 0.08f, 0.11f, 0.99f));
        panelImage.raycastTarget = true;
        ApUiTheme.SetRect(
            panel.GetComponent<RectTransform>(),
            new Vector2(0.5f, 0.5f),
            new Vector2(0.5f, 0.5f),
            new Vector2(0.5f, 0.5f),
            Vector2.zero,
            new Vector2(620f, 210f));

        var textGo = _theme.CreateUi("ConfirmText", panel.transform);
        _confirmText = _theme.AddText(
            textGo,
            18f,
            TextAlignmentOptions.Center,
            wrap: true);
        ApUiTheme.SetRect(
            textGo.GetComponent<RectTransform>(),
            new Vector2(0.5f, 1f),
            new Vector2(0.5f, 1f),
            new Vector2(0.5f, 1f),
            new Vector2(0f, -24f),
            new Vector2(560f, 96f));

        _confirmStayImage = AddConfirmButton(
            panel.transform,
            "ConfirmStay",
            _strings.Get("login.confirm_stay"),
            50f,
            out _confirmStayText);
        _confirmCloseImage = AddConfirmButton(
            panel.transform,
            "ConfirmClose",
            _strings.Get("login.confirm_close"),
            330f,
            out _confirmCloseText);

        SetActive(_confirmRoot, false);
    }

    private Image? AddConfirmButton(
        Transform parent,
        string name,
        string label,
        float left,
        out TextMeshProUGUI? text)
    {
        text = null;

        if (_theme == null)
            return null;

        var go = _theme.CreateUi(name, parent);
        var image = _theme.AddImage(go, CancelColor);
        image.raycastTarget = true;
        ApUiTheme.SetRect(
            go.GetComponent<RectTransform>(),
            new Vector2(0f, 0f),
            new Vector2(0f, 0f),
            new Vector2(0f, 0f),
            new Vector2(left, 24f),
            new Vector2(240f, 46f));

        var textGo = _theme.CreateUi("Text", go.transform);
        text = _theme.AddText(textGo, 18f, TextAlignmentOptions.Center);
        text.text = label;
        ApUiTheme.Stretch(textGo.GetComponent<RectTransform>(), 8f, 4f, 8f, 4f);

        return image;
    }

    /// <summary>
    /// In-canvas confirmation. <paramref name="accept"/> runs only when the player
    /// picks the second button; the first button just dismisses the prompt.
    /// </summary>
    private void OpenConfirm(
        string message,
        string reason,
        string stayLabel,
        string acceptLabel,
        Action accept)
    {
        if (_confirmRoot == null)
            return;

        _confirmOpen = true;
        _confirmFocus = 0;
        _confirmReason = reason;
        _confirmAccept = accept;
        if (_confirmText != null)
            _confirmText.text = ApUiTheme.Escape(message);

        if (_confirmStayText != null)
            _confirmStayText.text = stayLabel;

        if (_confirmCloseText != null)
            _confirmCloseText.text = acceptLabel;

        SetActive(_confirmRoot, true);
        RefreshConfirm();
        ApLog.Info("UI", $"login confirmation shown reason={reason} accept='{acceptLabel}'");
    }

    private void CloseConfirm()
    {
        if (_confirmOpen)
            ApLog.Info("UI", $"login confirmation dismissed reason={_confirmReason}");

        _confirmOpen = false;
        _confirmReason = string.Empty;
        _confirmAccept = null;
        SetActive(_confirmRoot, false);
    }

    private void ConfirmAccept()
    {
        var reason = _confirmReason;
        var accept = _confirmAccept;
        _confirmOpen = false;
        _confirmReason = string.Empty;
        _confirmAccept = null;
        SetActive(_confirmRoot, false);

        ApLog.Info("UI", $"login confirmation accepted reason={reason}");
        accept?.Invoke();
    }

    private void RefreshConfirm()
    {
        if (_confirmStayImage != null)
        {
            _confirmStayImage.color = _confirmFocus == 0 ? SaveFocused : CancelColor;
        }

        if (_confirmCloseImage != null)
        {
            _confirmCloseImage.color = _confirmFocus == 1 ? SaveFocused : CancelColor;
        }
    }

    /// <summary>
    /// Cancel/Esc path. A valid, connected login closes immediately; an incomplete,
    /// failed or in-progress login asks before closing so it cannot be dismissed by
    /// accident.
    /// </summary>
    public void RequestClose(string source = "host")
    {
        if (_confirmOpen)
        {
            CloseConfirm();
            return;
        }

        ApLog.Info(
            "UI",
            $"login close requested source={source} connecting={_awaitingConnect} " +
            $"error={_hasError} validDraft={HasValidDraft()}");

        if (_awaitingConnect)
        {
            OpenConfirm(
                _strings.Get("login.confirm_close_connecting"),
                "connecting",
                _strings.Get("login.confirm_stay"),
                _strings.Get("login.confirm_close"),
                () => Close("confirmed-close"));
            return;
        }

        if (_hasError)
        {
            OpenConfirm(
                _strings.Get("login.confirm_close_error"),
                "error",
                _strings.Get("login.confirm_stay"),
                _strings.Get("login.confirm_close"),
                () => Close("confirmed-close"));
            return;
        }

        if (!HasValidDraft())
        {
            OpenConfirm(
                _strings.Get("login.confirm_close_unconfigured"),
                "unconfigured",
                _strings.Get("login.confirm_stay"),
                _strings.Get("login.confirm_close"),
                () => Close("confirmed-close"));
            return;
        }

        Close("valid-draft");
    }

    /// <summary>
    /// A draft is safe to dismiss only when it would actually connect: a valid, active
    /// login. An empty slot is a valid "disable AP" draft for Save, but closing on it
    /// silently drops the setup, so it asks first.
    /// </summary>
    private bool HasValidDraft()
    {
        if (!TryParseServer(RowsText("Server"), out var host, out var port, out var useTls, out _))
            return false;

        var draft = new ApLoginSettings(
            host,
            port,
            useTls,
            RowsText("SlotName"),
            RowsText("Password"));

        return draft.IsActive && draft.TryValidate(out _);
    }

    private Transform PanelTransform
        => _panelTransform ?? _root!.transform;

    private void HandleKeyboard()
    {
        if (_confirmOpen)
        {
            HandleConfirmKeyboard();
            return;
        }

        if (_awaitingConnect)
        {
            if (Input.GetKeyDown(KeyCode.Escape))
                RequestClose("escape");

            return;
        }

        if (Input.GetKeyDown(KeyCode.Escape))
        {
            RequestClose("escape");
            return;
        }

        if (Input.GetKeyDown(KeyCode.Tab))
        {
            MoveFocus(Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift) ? -1 : 1);
            return;
        }

        if (Input.GetKeyDown(KeyCode.UpArrow))
        {
            MoveFocus(-1);
            return;
        }

        if (Input.GetKeyDown(KeyCode.DownArrow))
        {
            MoveFocus(1);
            return;
        }

        if (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter))
        {
            ActivateFocused();
            return;
        }

        var row = TextRow;
        if (row == null)
            return;

        if (row.Kind is RowKind.Save or RowKind.Cancel)
        {
            if (Input.GetKeyDown(KeyCode.Space))
                ActivateFocused();
            return;
        }

        HandleTextEditing(row);
    }

    private void HandleConfirmKeyboard()
    {
        if (Input.GetKeyDown(KeyCode.Escape))
        {
            CloseConfirm();
            return;
        }

        if (Input.GetKeyDown(KeyCode.LeftArrow)
            || Input.GetKeyDown(KeyCode.RightArrow)
            || Input.GetKeyDown(KeyCode.Tab))
        {
            _confirmFocus = 1 - _confirmFocus;
            RefreshConfirm();
            return;
        }

        if (!Input.GetKeyDown(KeyCode.Return)
            && !Input.GetKeyDown(KeyCode.KeypadEnter)
            && !Input.GetKeyDown(KeyCode.Space))
        {
            return;
        }

        if (_confirmFocus == 0)
            CloseConfirm();
        else
            ConfirmAccept();
    }

    private void HandleTextEditing(Row row)
    {
        var control = Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl);

        if (control && Input.GetKeyDown(KeyCode.V))
        {
            Paste(row);
            return;
        }

        if (Input.GetKeyDown(KeyCode.Backspace) && _caret > 0)
        {
            row.Text = row.Text.Remove(_caret - 1, 1);
            _caret--;
            ClearError();
        }
        else if (Input.GetKeyDown(KeyCode.Delete) && _caret < row.Text.Length)
        {
            row.Text = row.Text.Remove(_caret, 1);
            ClearError();
        }
        else if (Input.GetKeyDown(KeyCode.LeftArrow))
        {
            _caret = Math.Max(0, _caret - 1);
        }
        else if (Input.GetKeyDown(KeyCode.RightArrow))
        {
            _caret = Math.Min(row.Text.Length, _caret + 1);
        }
        else if (Input.GetKeyDown(KeyCode.Home))
        {
            _caret = 0;
        }
        else if (Input.GetKeyDown(KeyCode.End))
        {
            _caret = row.Text.Length;
        }

        foreach (var character in Input.inputString)
        {
            if (char.IsControl(character))
                continue;

            if (row.Text.Length >= row.MaxLength)
                break;

            row.Text = row.Text.Insert(_caret, character.ToString());
            _caret++;
            ClearError();
        }

        _caret = Math.Clamp(_caret, 0, row.Text.Length);
    }

    private void Paste(Row row)
    {
        string clipboard;
        try
        {
            clipboard = GUIUtility.systemCopyBuffer ?? string.Empty;
        }
        catch
        {
            return;
        }

        foreach (var character in clipboard)
        {
            if (char.IsControl(character))
                continue;

            if (row.Text.Length >= row.MaxLength)
                break;

            row.Text = row.Text.Insert(_caret, character.ToString());
            _caret++;
        }

        ClearError();
    }

    private void HandleMouse()
    {
        if (!Input.GetMouseButtonDown(0))
            return;

        if (_confirmOpen)
        {
            HandleConfirmMouse();
            return;
        }

        if (_awaitingConnect)
        {
            var cancel = _rows.Find(row => row.Kind == RowKind.Cancel);
            if (cancel?.ValueRect != null
                && RectTransformUtility.RectangleContainsScreenPoint(
                    cancel.ValueRect,
                    Input.mousePosition,
                    null))
            {
                RequestClose("mouse");
            }

            return;
        }

        foreach (var row in _rows)
        {
            if (row.ValueRect == null)
                continue;

            if (!RectTransformUtility.RectangleContainsScreenPoint(row.ValueRect, Input.mousePosition, null))
                continue;

            _focus = _rows.IndexOf(row);
            _caret = row.Kind is RowKind.Text or RowKind.Password ? row.Text.Length : 0;

            switch (row.Kind)
            {
                case RowKind.Save:
                    Submit();
                    return;
                case RowKind.Cancel:
                    RequestClose("mouse");
                    return;
            }

            RefreshAll();
            return;
        }
    }

    private void HandleConfirmMouse()
    {
        if (_confirmStayImage != null
            && RectTransformUtility.RectangleContainsScreenPoint(
                _confirmStayImage.rectTransform,
                Input.mousePosition,
                null))
        {
            CloseConfirm();
            return;
        }

        if (_confirmCloseImage != null
            && RectTransformUtility.RectangleContainsScreenPoint(
                _confirmCloseImage.rectTransform,
                Input.mousePosition,
                null))
        {
            ConfirmAccept();
        }
    }

    private void MoveFocus(int delta)
    {
        if (_rows.Count == 0)
            return;

        _focus = (_focus + delta + _rows.Count) % _rows.Count;
        var row = _rows[_focus];
        _caret = row.Kind is RowKind.Text or RowKind.Password ? row.Text.Length : 0;
        RefreshAll();
    }

    private void ActivateFocused()
    {
        var row = TextRow;
        if (row == null)
            return;

        switch (row.Kind)
        {
            case RowKind.Save:
                Submit();
                return;
            case RowKind.Cancel:
                RequestClose("keyboard");
                return;
            default:
                Submit();
                return;
        }
    }

    private void Submit()
    {
        ClearError();

        if (!TryParseServer(RowsText("Server"), out var host, out var port, out var useTls, out var errorKey))
        {
            SetError(_strings.Get(errorKey));
            FocusField("Server");
            return;
        }

        var draft = new ApLoginSettings(
            host,
            port,
            useTls,
            RowsText("SlotName"),
            RowsText("Password"));

        if (!draft.TryValidate(out var validation) && validation != null)
        {
            var message = validation.Detail == null
                ? _strings.Get(validation.StringKey)
                : _strings.Format(validation.StringKey, ("reason", validation.Detail));
            SetError(message);
            FocusField(validation.Field);
            return;
        }

        if (!draft.IsActive && !string.IsNullOrWhiteSpace(_config.SlotName.Value))
        {
            // Clearing the slot disables AP and forgets the cached server seed; ask
            // first so an accidental Save does not silently drop the setup.
            OpenConfirm(
                _strings.Get("login.confirm_disable"),
                "disable",
                _strings.Get("login.confirm_cancel"),
                _strings.Get("login.confirm_disable_action"),
                () => ApplyLogin(draft));
            return;
        }

        ApplyLogin(draft);
    }

    private void ApplyLogin(ApLoginSettings draft)
    {
        string? error;
        try
        {
            error = _onSave(draft);
        }
        catch (Exception exception)
        {
            ApLog.Exception("UI", "login save failed", exception);
            error = _strings.Get("login.error.config_save");
        }

        if (!string.IsNullOrEmpty(error))
        {
            SetError(error);
            return;
        }

        if (!draft.IsActive)
        {
            ApUiEvents.ShowToast(_strings.Get("login.saved"));
            Close("saved-inactive");
            return;
        }

        // Keep the screen open until the AP client reaches a successful session.
        _awaitingConnect = true;
        SetStatus(_strings.Get("login.connecting"));
    }

    /// <summary>Shows a connection/client failure on the already-open screen.</summary>
    public void ShowError(string message) => SetError(message);

    private void SetError(string message)
    {
        _hasError = true;
        if (_errorText != null)
        {
            _errorText.text = ApUiTheme.EscapeMultiline(message);
            _errorText.color = new Color(1f, 0.38f, 0.38f, 1f);
        }

        _lastStatus = string.Empty;
        ApLog.Info("UI", $"login validation: {ApUiTheme.Truncate(message, 160)}");
    }

    private void SetStatus(string message)
    {
        _hasError = false;
        if (_errorText != null)
        {
            _errorText.text = ApUiTheme.Escape(message);
            _errorText.color = new Color(0.72f, 0.78f, 0.88f, 1f);
        }

        if (string.Equals(_lastStatus, message, StringComparison.Ordinal))
            return;

        _lastStatus = message;
        ApLog.Info("UI", $"login status: {ApUiTheme.Truncate(message, 160)}");
    }

    private void ClearError()
    {
        _hasError = false;
        if (_errorText != null)
            _errorText.text = string.Empty;

        _lastStatus = string.Empty;
    }

    private void FocusField(string key)
    {
        var index = _rows.FindIndex(row => string.Equals(row.Key, key, StringComparison.Ordinal));
        if (index < 0)
            return;

        _focus = index;
        var row = _rows[index];
        _caret = row.Kind is RowKind.Text or RowKind.Password ? row.Text.Length : 0;
        RefreshAll();
    }

    private string RowsText(string key)
        => _rows.Find(row => string.Equals(row.Key, key, StringComparison.Ordinal))?.Text ?? string.Empty;

    private void RefreshAll()
    {
        for (var index = 0; index < _rows.Count; index++)
            RefreshRow(_rows[index], index == _focus);
    }

    private void RefreshRow(Row row, bool focused)
    {
        if (row.Background == null || row.Value == null)
            return;

        if (row.Kind is RowKind.Save or RowKind.Cancel)
        {
            row.Background.color = focused ? row.Focused : row.Normal;
            return;
        }

        if (row.Kind == RowKind.Password)
        {
            var masked = new string('*', row.Text.Length);
            if (focused)
            {
                var caret = Math.Clamp(_caret, 0, masked.Length);
                masked = masked[..caret] + "|" + masked[caret..];
            }

            row.Value.text = masked;
            row.Value.color = Color.white;
        }
        else if (focused)
        {
            var caret = Math.Clamp(_caret, 0, row.Text.Length);
            row.Value.text =
                ApUiTheme.Escape(row.Text[..caret]) +
                "|" +
                ApUiTheme.Escape(row.Text[caret..]);
            row.Value.color = Color.white;
        }
        else if (row.Text.Length == 0)
        {
            row.Value.text = _strings.Get("login.value.empty");
            row.Value.color = new Color(0.58f, 0.62f, 0.68f, 1f);
        }
        else
        {
            row.Value.text = ApUiTheme.Escape(row.Text);
            row.Value.color = Color.white;
        }

        row.Background.color = focused ? FocusedField : NormalField;
    }

    private void ReadReferenceResolution()
    {
        try
        {
            var resolution = UIManager.Instance?.GetReferenceResolution() ?? Vector2.zero;
            if (resolution.x >= 100f && resolution.y >= 100f)
                _baseReference = resolution;
        }
        catch (Exception exception)
        {
            ApLog.RateLimited(
                "login-reference-resolution",
                TimeSpan.FromSeconds(10),
                "UI",
                $"login reference resolution unavailable: {exception.GetType().Name}: {exception.Message}");
        }
    }

    /// <summary>
    /// Parses the combined server field. Accepted forms:
    /// <c>host:port</c>, <c>host</c>, <c>ws://host:port</c>, <c>wss://host:port</c>.
    /// The default scheme is <c>wss://</c> and the default port is 38281.
    /// </summary>
    public static bool TryParseServer(
        string? input,
        out string host,
        out int port,
        out bool useTls,
        out string errorKey)
    {
        host = string.Empty;
        port = DefaultPort;
        useTls = true;
        errorKey = "login.error.server_invalid";

        var text = (input ?? string.Empty).Trim();
        if (text.Length == 0)
        {
            errorKey = "login.error.server_required";
            return false;
        }

        foreach (var character in text)
        {
            if (char.IsWhiteSpace(character))
                return false;
        }

        var scheme = "wss";
        var schemeIndex = text.IndexOf("://", StringComparison.Ordinal);
        if (schemeIndex >= 0)
        {
            scheme = text[..schemeIndex].ToLowerInvariant();
            text = text[(schemeIndex + 3)..];

            if (scheme != "ws" && scheme != "wss")
                return false;
        }

        useTls = scheme == "wss";

        if (text.Length == 0
            || text.Contains('/')
            || text.Contains('?')
            || text.Contains('#'))
        {
            return false;
        }

        string portText;

        if (text.StartsWith('['))
        {
            var close = text.IndexOf(']');
            if (close < 0)
                return false;

            host = text[1..close];
            var tail = text[(close + 1)..];
            if (tail.Length == 0)
            {
                portText = DefaultPort.ToString();
            }
            else
            {
                if (tail[0] != ':')
                    return false;

                portText = tail[1..];
            }
        }
        else
        {
            var colon = text.LastIndexOf(':');
            if (colon >= 0)
            {
                host = text[..colon];
                portText = text[(colon + 1)..];
            }
            else
            {
                host = text;
                portText = DefaultPort.ToString();
            }
        }

        if (host.Length == 0)
            return false;

        if (!int.TryParse(portText, out port) || port < 1 || port > 65535)
        {
            port = DefaultPort;
            errorKey = "login.error.port_invalid";
            return false;
        }

        errorKey = string.Empty;
        return true;
    }

    public static string FormatServer(ApConfig config)
    {
        var host = (config.Host.Value ?? string.Empty).Trim();
        if (host.Contains(':') && !host.StartsWith('['))
            host = "[" + host + "]";

        return $"{(config.UseTls.Value ? "wss" : "ws")}://{host}:{config.Port.Value}";
    }

    private static void SetActive(GameObject? go, bool active)
    {
        if (go != null && go.activeSelf != active)
            go.SetActive(active);
    }

    private void DisposeUi()
    {
        if (_root != null)
        {
            UnityEngine.Object.Destroy(_root);
            _root = null;
        }

        _canvas = null;
        _scaler = null;
        _panelTransform = null;
        _errorText = null;
        _confirmRoot = null;
        _confirmText = null;
        _confirmStayImage = null;
        _confirmCloseImage = null;
        _confirmOpen = false;
        _confirmReason = string.Empty;
        _rows.Clear();
        _theme?.Dispose();
        _theme = null;
    }

    private enum RowKind
    {
        Text,
        Password,
        Save,
        Cancel
    }

    private sealed class Row
    {
        public string Key = string.Empty;
        public string LabelKey = string.Empty;
        public RowKind Kind;
        public string Text = string.Empty;
        public int MaxLength;
        public Image? Background;
        public TextMeshProUGUI? Value;
        public RectTransform? ValueRect;
        public Color Normal;
        public Color Focused;
    }
}
