using System;
using System.Collections.Generic;
using System.Text;
using BbEeArchipelagoMod.Client;
using BbEeArchipelagoMod.Config;
using BbEeArchipelagoMod.Runtime;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace BbEeArchipelagoMod.UI;

/// <summary>
/// Modal in-game chat and command panel (#103): a 200-line transcript window, a manual
/// input line, <c>/</c> local commands forwarded as the server's <c>!</c> commands, plain
/// chat, and local <c>/connect</c>, <c>/disconnect</c>, <c>/clear</c>. The transcript
/// lives in <see cref="ApUiEvents.Chat"/> and survives closing the panel. The game keeps
/// running behind the panel.
/// </summary>
public sealed class ApUiChat : IDisposable
{
    public const float PanelWidth = 980f;
    public const float PanelHeight = 620f;

    private const int VisibleRows = 14;
    private const float RowTop = -88f;
    private const float RowStep = 30f;
    private const float RowHeight = 28f;
    private const float InnerWidth = 932f;

    private static readonly Color PanelColor = new(0.04f, 0.05f, 0.08f, 0.97f);
    private const string DefaultSenderColor = "#B9C4D4";

    private static readonly List<string> History = new();
    private static int _historyIndex;

    private readonly ApUiStrings _strings;
    private readonly ApConfig _config;
    private readonly StringBuilder _rowText = new();

    private ApUiTheme? _theme;
    private GameObject? _root;
    private Canvas? _canvas;
    private CanvasScaler? _scaler;
    private GraphicRaycaster? _raycaster;
    private GameObject? _panel;
    private TextMeshProUGUI? _title;
    private TextMeshProUGUI? _newBelow;
    private TextMeshProUGUI? _footer;
    private ApUiTextInput? _input;

    private readonly TextMeshProUGUI?[] _rowLabels = new TextMeshProUGUI?[VisibleRows];

    private Vector2 _baseReference = new(1920f, 1080f);
    private bool _open;
    private bool _disposed;
    private bool _dirty = true;
    private int _lastVersion = -1;
    private int _tabCycle;
    private string _tabSource = string.Empty;

    public ApUiChat(ApUiStrings strings, ApConfig config)
    {
        _strings = strings ?? throw new ArgumentNullException(nameof(strings));
        _config = config ?? throw new ArgumentNullException(nameof(config));
    }

    public bool IsOpen => _open;

    /// <summary>Builds the panel and takes the input lock. Main thread only.</summary>
    public void Open()
    {
        if (_open)
            return;

        Build();
        _open = true;
        _dirty = true;
        _lastVersion = -1;
        ApUiInputIsolation.Begin();
        _input?.Focus();
        ApUiEvents.Chat.FollowLatest();
        _historyIndex = History.Count;

        ApLog.Info("UI", "chat panel open");
    }

    public void Close(string reason = "unspecified")
    {
        if (!_open && _root == null)
            return;

        _open = false;
        ApUiInputIsolation.End();
        DisposeUi();
        ApLog.Info("UI", $"chat panel closed reason={reason}");
    }

    public void Tick(double now)
    {
        if (!_open)
            return;

        ApUiInputIsolation.Tick(now);

        if (Input.GetMouseButtonDown(0) && _input != null && _input.ContainsScreenPoint(Input.mousePosition))
            _input.Focus();

        var scroll = 0f;
        try
        {
            scroll = Input.mouseScrollDelta.y;
        }
        catch
        {
            scroll = 0f;
        }

        if (scroll > 0.01f)
        {
            ApUiEvents.Chat.ScrollOlder(3);
            _dirty = true;
        }
        else if (scroll < -0.01f)
        {
            ApUiEvents.Chat.ScrollNewer(3);
            _dirty = true;
        }

        HandleKeyboard();
        Refresh();
        _input?.Refresh();
    }

    public void Dispose()
    {
        if (_disposed)
            return;

        _disposed = true;
        Close("dispose");
    }

    // ------------------------------------------------------------------ input

    private void HandleKeyboard()
    {
        if (!_open)
            return;

        if (Input.GetKeyDown(KeyCode.Escape))
        {
            if (_input != null && _input.Value.Length > 0)
            {
                _input.SetValue(string.Empty);
                _dirty = true;
                return;
            }

            Close("escape");
            return;
        }

        if (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter))
        {
            Submit();
            return;
        }

        if (Input.GetKeyDown(KeyCode.UpArrow))
        {
            RecallHistory(-1);
            return;
        }

        if (Input.GetKeyDown(KeyCode.DownArrow))
        {
            RecallHistory(1);
            return;
        }

        if (Input.GetKeyDown(KeyCode.Tab))
        {
            CompleteCommand();
            return;
        }

        if (_input != null && _input.HandleEditing())
            _tabCycle = 0;
    }

    private void Submit()
    {
        if (_input == null)
            return;

        var line = _input.Value.Trim();
        _input.SetValue(string.Empty);
        _tabCycle = 0;
        _tabSource = string.Empty;

        if (line.Length == 0)
            return;

        RememberLine(line);
        var action = ApChatCommands.Parse(line);
        var client = ApClient.Current;

        switch (action.Kind)
        {
            case ApChatActionKind.SendChat:
            {
                var sent = client != null && client.Say(action.ChatText);
                if (sent)
                {
                    AppendOwnLine(action.ChatText, ApChatEntryKind.Local, ApChatDelivery.Sent);
                    ApUiEvents.Chat.RecordLocal(action.ChatText, Time.unscaledTimeAsDouble);
                }
                else
                {
                    AppendOwnLine(action.ChatText, ApChatEntryKind.Error, ApChatDelivery.Failed);
                    ApUiEvents.ShowToast(_strings.Get("chat.error.not_connected"), force: true);
                }

                break;
            }

            case ApChatActionKind.SendServer:
            {
                if (!string.IsNullOrEmpty(action.LocalKey))
                    AppendSystem(_strings.Get(action.LocalKey), ApChatEntryKind.System);

                var sent = client != null && client.Say(action.ServerLine);
                if (sent)
                {
                    AppendOwnLine(action.RawLine.Trim(), ApChatEntryKind.Local, ApChatDelivery.Sent);
                    ApUiEvents.Chat.RecordLocal(action.ServerLine, Time.unscaledTimeAsDouble);
                    ApUiEvents.NoteLocalCommand(action.ServerLine, _strings.Get("log.label.command"));
                }
                else
                {
                    AppendOwnLine(action.RawLine.Trim(), ApChatEntryKind.Error, ApChatDelivery.Failed);
                    ApUiEvents.ShowToast(_strings.Get("chat.error.not_connected"), force: true);
                }

                break;
            }

            case ApChatActionKind.Local:
                AppendSystem(_strings.Get(action.LocalKey), ApChatEntryKind.Local);
                break;

            case ApChatActionKind.Reconnect:
            {
                var ok = client?.Reconnect() ?? false;
                AppendSystem(
                    _strings.Get(ok ? action.LocalKey : "chat.error.not_connected"),
                    ok ? ApChatEntryKind.Local : ApChatEntryKind.Error);
                break;
            }

            case ApChatActionKind.Disconnect:
            {
                if (client == null)
                {
                    AppendSystem(_strings.Get("chat.error.not_connected"), ApChatEntryKind.Error);
                    break;
                }

                client.Disconnect("requested in chat");
                AppendSystem(_strings.Get(action.LocalKey), ApChatEntryKind.Local);
                break;
            }

            case ApChatActionKind.Clear:
                ApUiEvents.Chat.Clear();
                ApLog.Info("UI", "chat transcript cleared by /clear");
                break;

            case ApChatActionKind.Refuse:
            default:
            {
                // Local only: never forwarded, echoed or written to the log panel. The
                // admin refusal deliberately drops the arguments.
                var text = action.LocalKey.Length > 0
                    ? _strings.Format(action.LocalKey, ("command", PrefixCommand(action)))
                    : _strings.Get("chat.local.unknown");

                AppendSystem(text, ApChatEntryKind.Error);
                break;
            }
        }

        _dirty = true;
    }

    private static string PrefixCommand(ApChatAction action)
    {
        if (string.IsNullOrEmpty(action.Command))
            return string.Empty;

        var raw = action.RawLine.TrimStart();
        var prefix = raw.Length > 0 && raw[0] is '/' or '!' ? raw[0] : '/';
        return prefix + action.Command;
    }

    private void RememberLine(string line)
    {
        if (History.Count == 0 || !string.Equals(History[^1], line, StringComparison.Ordinal))
        {
            History.Add(line);
            var cap = Math.Clamp(_config.ChatHistory.Value, 5, 50);
            while (History.Count > cap)
                History.RemoveAt(0);
        }

        _historyIndex = History.Count;
    }

    private void RecallHistory(int delta)
    {
        if (_input == null || History.Count == 0)
            return;

        var next = Math.Clamp(_historyIndex + delta, 0, History.Count);
        if (next == _historyIndex)
            return;

        _historyIndex = next;
        _input.SetValue(_historyIndex >= History.Count ? string.Empty : History[_historyIndex]);
        _dirty = true;
    }

    private void CompleteCommand()
    {
        if (_input == null)
            return;

        var source = _input.Value;
        if (!string.Equals(source, _tabSource, StringComparison.Ordinal))
        {
            _tabSource = source;
            _tabCycle = 0;
        }

        var completed = ApChatCommands.Complete(source, _tabCycle);
        if (completed == null)
            return;

        _tabCycle++;
        _input.SetValue(completed);
        _dirty = true;
    }

    // ------------------------------------------------------------------ transcript

    private void AppendOwnLine(string text, ApChatEntryKind kind, ApChatDelivery delivery)
        => ApUiEvents.Chat.Add(new ApChatEntry(
            ApChatLog.TimeText(),
            kind,
            OwnName(),
            text,
            own: true,
            color: delivery == ApChatDelivery.Failed ? "#FF6B6B" : "#7FB6FF",
            delivery: delivery));

    private void AppendSystem(string text, ApChatEntryKind kind)
        => ApUiEvents.Chat.Add(new ApChatEntry(
            ApChatLog.TimeText(),
            kind,
            string.Empty,
            text,
            own: false,
            color: kind == ApChatEntryKind.Error ? "#FF6B6B" : "#8C97A8"));

    private string OwnName()
    {
        var slot = ApClient.Current?.Session.SlotName;
        if (string.IsNullOrEmpty(slot))
            slot = _config.SlotName.Value;
        return string.IsNullOrEmpty(slot) ? _strings.Get("chat.you") : slot;
    }

    // ------------------------------------------------------------------ render

    private void Refresh()
    {
        if (!_open || _root == null)
            return;

        var chat = ApUiEvents.Chat;
        if (!_dirty && _lastVersion == chat.Version)
            return;

        _lastVersion = chat.Version;
        _dirty = false;

        var visible = chat.Visible(VisibleRows);
        var startRow = Math.Max(0, VisibleRows - visible.Count);

        for (var index = 0; index < VisibleRows; index++)
        {
            var label = _rowLabels[index];
            if (label == null)
                continue;

            var visibleIndex = index - startRow;
            if (visibleIndex < 0 || visibleIndex >= visible.Count)
            {
                label.text = string.Empty;
                continue;
            }

            label.text = FormatEntry(visible[visibleIndex]);
        }

        if (_newBelow != null)
        {
            _newBelow.text = chat.HasNewMessagesBelow
                ? _strings.Get("chat.new_below")
                : string.Empty;
        }

        if (_title != null)
            _title.text = _strings.Get("chat.title");

        if (_footer != null)
            _footer.text = _strings.Format("chat.footer", ("chat", _config.ChatHotkey.Value));
    }

    private string FormatEntry(ApChatEntry entry)
    {
        _rowText.Clear();
        _rowText.Append(entry.Time).Append("  ");

        var color = string.IsNullOrEmpty(entry.Color) ? DefaultSenderColor : entry.Color;

        switch (entry.Kind)
        {
            case ApChatEntryKind.Chat:
                if (!string.IsNullOrEmpty(entry.Sender))
                    _rowText.Append("<color=").Append(color).Append('>')
                        .Append(ApUiTheme.Escape(ApUiTheme.Truncate(entry.Sender, 28)))
                        .Append("</color>");
                if (!string.IsNullOrEmpty(entry.Sender))
                    _rowText.Append(": ");
                _rowText.Append(ApUiTheme.Escape(ApUiTheme.Truncate(entry.Text, 120)));
                break;

            case ApChatEntryKind.ServerChat:
                _rowText.Append("<color=#C8A2FF>").Append(_strings.Get("chat.server"))
                    .Append(":</color> ")
                    .Append(ApUiTheme.Escape(ApUiTheme.Truncate(entry.Text, 120)));
                break;

            case ApChatEntryKind.CommandResult:
                _rowText.Append("<color=#6BE08A>").Append(_strings.Get("chat.ap"))
                    .Append(":</color> ")
                    .Append(ApUiTheme.Escape(ApUiTheme.Truncate(entry.Text, 120)));
                break;

            case ApChatEntryKind.Error:
                _rowText.Append("<color=#FF6B6B>")
                    .Append(ApUiTheme.Escape(ApUiTheme.Truncate(entry.Text, 120)))
                    .Append("</color>");
                break;

            case ApChatEntryKind.Local:
                if (!string.IsNullOrEmpty(entry.Sender))
                    _rowText.Append("<color=").Append(color).Append('>')
                        .Append(ApUiTheme.Escape(ApUiTheme.Truncate(entry.Sender, 28)))
                        .Append("</color>: ");
                _rowText.Append(ApUiTheme.Escape(ApUiTheme.Truncate(entry.Text, 120)));
                break;

            default:
                _rowText.Append("<color=#8C97A8>")
                    .Append(ApUiTheme.Escape(ApUiTheme.Truncate(entry.Text, 120)))
                    .Append("</color>");
                break;
        }

        if (entry.Delivery == ApChatDelivery.Failed)
            _rowText.Append("  <color=#FF6B6B>").Append(_strings.Get("chat.not_sent")).Append("</color>");

        return _rowText.ToString();
    }

    // ------------------------------------------------------------------ build

    private void Build()
    {
        _theme = new ApUiTheme();
        _root = _theme.CreateRoot("BbEeArchipelagoChat");

        _canvas = _root.AddComponent<Canvas>();
        _canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        _canvas.sortingOrder = 30600;

        _scaler = _root.AddComponent<CanvasScaler>();
        _scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        _scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
        _scaler.matchWidthOrHeight = 0.5f;

        _raycaster = _root.AddComponent<GraphicRaycaster>();
        ReadReferenceResolution();
        _scaler.referenceResolution = _baseReference / Mathf.Clamp(_config.Scale.Value, 0.5f, 2f);

        var blocker = _theme.CreateUi("Blocker", _root.transform);
        var blockerImage = _theme.AddImage(blocker, new Color(0f, 0f, 0f, 0.55f));
        blockerImage.raycastTarget = true;
        ApUiTheme.Stretch(blocker.GetComponent<RectTransform>(), 0f, 0f, 0f, 0f);

        _panel = _theme.CreateUi("Panel", _root.transform);
        var panelImage = _theme.AddImage(_panel, PanelColor);
        panelImage.raycastTarget = true;
        ApUiTheme.SetRect(
            _panel.GetComponent<RectTransform>(),
            new Vector2(0.5f, 0.5f),
            new Vector2(0.5f, 0.5f),
            new Vector2(0.5f, 0.5f),
            Vector2.zero,
            new Vector2(PanelWidth, PanelHeight));

        BuildHeader(_panel.transform);
        BuildRows(_panel.transform);
        BuildInput(_panel.transform);
        BuildFooter(_panel.transform);
        _dirty = true;

        ApLog.Info(
            "UI",
            $"chat panel built refRes={_baseReference.x:0}x{_baseReference.y:0} sort=30600 " +
            $"maxLines={ApUiEvents.Chat.MaxLines}");
    }

    private void BuildHeader(Transform panel)
    {
        if (_theme == null)
            return;

        var titleGo = _theme.CreateUi("Title", panel);
        _title = _theme.AddText(titleGo, 26f, TextAlignmentOptions.MidlineLeft);
        _title.text = _strings.Get("chat.title");
        PlaceTop(titleGo.GetComponent<RectTransform>(), -18f, 34f);

        var subtitleGo = _theme.CreateUi("Subtitle", panel);
        var subtitle = _theme.AddText(subtitleGo, 14f, TextAlignmentOptions.MidlineLeft);
        subtitle.text = _strings.Get("chat.subtitle");
        subtitle.color = new Color(0.62f, 0.66f, 0.72f, 1f);
        PlaceTop(subtitleGo.GetComponent<RectTransform>(), -52f, 20f);
    }

    private void BuildRows(Transform panel)
    {
        if (_theme == null)
            return;

        for (var index = 0; index < VisibleRows; index++)
        {
            var rowGo = _theme.CreateUi("Row" + index, panel);
            var label = _theme.AddText(rowGo, 15f, TextAlignmentOptions.MidlineLeft);
            label.richText = true;
            PlaceTop(rowGo.GetComponent<RectTransform>(), RowTop - index * RowStep, RowHeight);
            _rowLabels[index] = label;
        }

        var newGo = _theme.CreateUi("NewBelow", panel);
        _newBelow = _theme.AddText(newGo, 14f, TextAlignmentOptions.MidlineRight);
        _newBelow.color = new Color(1.00f, 0.84f, 0.37f, 1f);
        PlaceTop(newGo.GetComponent<RectTransform>(), -510f, 18f);
    }

    private void BuildInput(Transform panel)
    {
        if (_theme == null)
            return;

        _input = new ApUiTextInput(_theme, panel, "ChatInput", maxLength: ApChatCommands.MaxLength, fontSize: 17f);
        _input.SetAnchoredTop(-534f, InnerWidth, 34f);
        _input.Placeholder = _strings.Get("chat.placeholder");
    }

    private void BuildFooter(Transform panel)
    {
        if (_theme == null)
            return;

        var footerGo = _theme.CreateUi("Footer", panel);
        _footer = _theme.AddText(footerGo, 14f, TextAlignmentOptions.MidlineRight);
        ApUiTheme.SetRect(
            footerGo.GetComponent<RectTransform>(),
            new Vector2(0f, 0f),
            new Vector2(1f, 0f),
            new Vector2(0.5f, 0f),
            new Vector2(0f, 12f),
            new Vector2(0f, 30f));
        var rect = footerGo.GetComponent<RectTransform>();
        rect.offsetMin = new Vector2(24f, rect.offsetMin.y);
        rect.offsetMax = new Vector2(-24f, rect.offsetMax.y);

        _footer.text = _strings.Format("chat.footer", ("chat", _config.ChatHotkey.Value));
    }

    private void PlaceTop(RectTransform rect, float topY, float height)
    {
        ApUiTheme.SetRect(
            rect,
            new Vector2(0.5f, 1f),
            new Vector2(0.5f, 1f),
            new Vector2(0.5f, 1f),
            new Vector2(0f, topY),
            new Vector2(InnerWidth, height));
    }

    private void ReadReferenceResolution()
    {
        try
        {
            var ui = NOAH.UI.UIManager.Instance;
            if (ui == null)
                return;

            var resolution = ui.GetReferenceResolution();
            if (resolution.x >= 100f && resolution.y >= 100f)
                _baseReference = resolution;
        }
        catch (Exception exception)
        {
            ApLog.RateLimited(
                "chat-reference-resolution",
                TimeSpan.FromSeconds(10),
                "UI",
                $"reference resolution unavailable: {exception.GetType().Name}: {exception.Message}");
        }
    }

    private void DisposeUi()
    {
        _input?.Dispose();
        _input = null;
        _title = null;
        _newBelow = null;
        _footer = null;

        for (var index = 0; index < _rowLabels.Length; index++)
            _rowLabels[index] = null;

        if (_root != null)
        {
            UnityEngine.Object.Destroy(_root);
            _root = null;
        }

        _panel = null;
        _canvas = null;
        _scaler = null;
        _raycaster = null;
        _theme?.Dispose();
        _theme = null;
    }
}
