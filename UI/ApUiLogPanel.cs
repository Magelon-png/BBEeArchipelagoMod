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
/// Modal AP log panel (#101) with a fourth Hints tab (#102): Received, Sent, Server
/// events and Hints, 13 visible rows of a 100-entry ring buffer, mouse-wheel scrolling
/// and the POC's autocompleting hint search. It is built on the shared
/// <see cref="ApUiTheme"/> at sorting order 30500, acquires
/// <see cref="ApUiInputIsolation"/> and a <see cref="GraphicRaycaster"/> only while it
/// is open, and is fully destroyed on close. The game keeps running behind it.
/// </summary>
public sealed class ApUiLogPanel : IDisposable
{
    public const float PanelWidth = 980f;
    public const float PanelHeight = 620f;

    private const int ListVisibleRows = 13;
    private const int HintVisibleRows = 7;
    private const int ProposalRows = 5;
    private const float RowTop = -112f;
    private const float RowStep = 30f;
    private const float RowHeight = 28f;
    private const float InnerWidth = 932f;

    private static readonly Color PanelColor = new(0.04f, 0.05f, 0.08f, 0.97f);
    private static readonly Color TabIdle = new(0.10f, 0.11f, 0.15f, 0.98f);
    private static readonly Color TabActive = new(0.18f, 0.25f, 0.34f, 0.99f);
    private static readonly Color ProposalIdle = new(0.08f, 0.09f, 0.12f, 0.90f);
    private static readonly Color ProposalActive = new(0.20f, 0.28f, 0.38f, 0.95f);

    private static ApLogTab _lastTab = ApLogTab.Received;

    private readonly ApUiStrings _strings;
    private readonly ApConfig _config;
    private readonly int[] _scroll = new int[4];
    private readonly List<string> _candidates = new();
    private readonly ApHintSearch _hintSearch = new();
    private readonly StringBuilder _rowText = new();

    private ApUiTheme? _theme;
    private GameObject? _root;
    private Canvas? _canvas;
    private CanvasScaler? _scaler;
    private GraphicRaycaster? _raycaster;
    private GameObject? _panel;
    private TextMeshProUGUI? _title;
    private TextMeshProUGUI? _footer;
    private TextMeshProUGUI? _searchStatus;

    private readonly TextMeshProUGUI?[] _tabLabels = new TextMeshProUGUI?[4];
    private readonly Image?[] _tabBackgrounds = new Image?[4];
    private readonly RectTransform?[] _tabRects = new RectTransform?[4];
    private readonly TextMeshProUGUI?[] _rowLabels = new TextMeshProUGUI?[ListVisibleRows];
    private readonly TextMeshProUGUI?[] _proposalLabels = new TextMeshProUGUI?[ProposalRows];
    private readonly Image?[] _proposalBackgrounds = new Image?[ProposalRows];
    private ApUiTextInput? _search;

    private ApLogTab _tab;
    private double _openAt;
    private Vector2 _baseReference = new(1920f, 1080f);
    private bool _open;
    private bool _disposed;
    private bool _dirty = true;
    private bool _searchError;
    private double _statusUntil;
    private int _lastAppliedVersion = -1;
    private ApUiConnectionState _lastConnection = ApUiConnectionState.Idle;
    private int _candidateCount = -1;

    public ApUiLogPanel(ApUiStrings strings, ApConfig config)
    {
        _strings = strings ?? throw new ArgumentNullException(nameof(strings));
        _config = config ?? throw new ArgumentNullException(nameof(config));
        _tab = _lastTab;
    }

    public bool IsOpen => _open;
    public ApLogTab Tab => _tab;

    public static string TabName(ApLogTab tab)
        => tab switch
        {
            ApLogTab.Received => "Received",
            ApLogTab.Sent => "Sent",
            ApLogTab.ServerEvents => "ServerEvents",
            _ => "Hints"
        };

    /// <summary>Last selected tab, for the diagnostics summary.</summary>
    public static string CurrentTabName => TabName(_lastTab);

    /// <summary>Builds the panel and takes the input lock. Main thread only.</summary>
    public void Open()
    {
        if (_open)
            return;

        Build();
        _open = true;
        _openAt = Time.unscaledTimeAsDouble;
        _dirty = true;
        _lastAppliedVersion = -1;
        RefreshCandidates(force: true);
        ApUiInputIsolation.Begin();
        if (_tab == ApLogTab.Hints)
            _search?.Focus();

        ApLog.Info("UI", $"log panel open tab={TabName(_tab)}");
    }

    public void Close(string reason = "unspecified")
    {
        if (!_open && _root == null)
            return;

        _open = false;
        ApUiInputIsolation.End();
        DisposeUi();
        ApLog.Info("UI", $"log panel closed reason={reason} tab={TabName(_tab)}");
    }

    public void CycleTab()
        => SetTab((ApLogTab)(((int)_tab + 1) % 4));

    /// <summary>
    /// Switches the active tab and re-applies the per-tab visibility (the Hints search
    /// field and proposal rows only exist on that tab). Build() applies it once; every
    /// runtime switch must apply it again or the hidden Hints widgets stay hidden.
    /// </summary>
    private void SetTab(ApLogTab tab)
    {
        if (_tab == tab)
            return;

        _tab = tab;
        _lastTab = tab;
        ApplyTabVisibility();
        _dirty = true;
        ApLog.Info("UI", $"log panel tab={TabName(_tab)}");
    }

    /// <summary>Main-thread frame update.</summary>
    public void Tick(double now)
    {
        if (!_open)
            return;

        ApUiInputIsolation.Tick(now);
        RefreshCandidates(force: false);
        HandleMouse();
        HandleKeyboard();
        Refresh();

        if (_open && _search != null && _tab == ApLogTab.Hints)
            _search.Refresh();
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
            if (_tab == ApLogTab.Hints && _hintSearch.Query.Length > 0)
            {
                ClearQuery();
                return;
            }

            Close("escape");
            return;
        }

        if (_tab != ApLogTab.Hints || _search == null)
            return;

        if (Input.GetKeyDown(KeyCode.UpArrow))
        {
            _hintSearch.Move(-1);
            _dirty = true;
            return;
        }

        if (Input.GetKeyDown(KeyCode.DownArrow))
        {
            _hintSearch.Move(1);
            _dirty = true;
            return;
        }

        if (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter) || Input.GetKeyDown(KeyCode.F8))
        {
            RequestSelectedHint();
            return;
        }

        if (_search.HandleEditing())
        {
            _hintSearch.SetQuery(_search.Value);
            _searchError = false;
            SetSearchStatus(string.Empty);
            _dirty = true;
        }
    }

    private void HandleMouse()
    {
        if (!_open)
            return;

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
            ScrollOlder(1);
        }
        else if (scroll < -0.01f)
        {
            ScrollNewer(1);
        }

        if (!Input.GetMouseButtonDown(0))
            return;

        var mouse = Input.mousePosition;

        for (var index = 0; index < 4; index++)
        {
            var rect = _tabRects[index];
            if (rect == null)
                continue;

            if (!Contains(rect, mouse))
                continue;

            var target = (ApLogTab)index;
            if (target == _tab)
                return;

            SetTab(target);
            return;
        }

        if (_tab == ApLogTab.Hints && _search != null && _search.ContainsScreenPoint(mouse))
            _search.Focus();
    }

    private void ScrollOlder(int lines)
    {
        var max = MaxScroll();
        if (max <= 0)
            return;

        var before = _scroll[(int)_tab];
        _scroll[(int)_tab] = Math.Min(max, before + lines);
        if (before != _scroll[(int)_tab])
            _dirty = true;
    }

    private void ScrollNewer(int lines)
    {
        var before = _scroll[(int)_tab];
        _scroll[(int)_tab] = Math.Max(0, before - lines);
        if (before != _scroll[(int)_tab])
            _dirty = true;
    }

    private int MaxScroll()
        => _tab == ApLogTab.Hints
            ? Math.Max(0, ApUiLog.HintCount - HintVisibleRows)
            : Math.Max(0, ListCount(_tab) - ListVisibleRows);

    private static int ListCount(ApLogTab tab)
        => tab switch
        {
            ApLogTab.Received => ApUiLog.ReceivedCount,
            ApLogTab.Sent => ApUiLog.SentCount,
            ApLogTab.ServerEvents => ApUiLog.EventCount,
            _ => ApUiLog.HintCount
        };

    private static bool Contains(RectTransform rect, Vector2 screenPoint)
    {
        try
        {
            return RectTransformUtility.RectangleContainsScreenPoint(rect, screenPoint, null);
        }
        catch
        {
            return false;
        }
    }

    // ------------------------------------------------------------------ search

    private void RefreshCandidates(bool force)
    {
        if (!force && ApUiEvents.State.Connection == _lastConnection)
            return;

        _lastConnection = ApUiEvents.State.Connection;

        var keys = ApClient.Current?.Session.SlotDataModel?.ItemKeys;
        if (keys == null)
        {
            _candidates.Clear();
            _candidateCount = 0;
            _hintSearch.SetCandidates(_candidates);
            _dirty = true;
            return;
        }

        if (!force && _candidateCount == keys.Count)
            return;

        _candidates.Clear();
        foreach (var name in keys.Keys)
            _candidates.Add(name);

        _candidateCount = _candidates.Count;
        _hintSearch.SetCandidates(_candidates);
        _dirty = true;
    }

    private void RequestSelectedHint()
    {
        if (_candidateCount <= 0)
        {
            SetSearchStatus(_strings.Get("hint.error.no_slot_data"), error: true);
            return;
        }

        var item = _hintSearch.Selected;
        if (string.IsNullOrEmpty(item))
        {
            SetSearchStatus(_strings.Get("hint.search.empty"), error: true);
            return;
        }

        var client = ApClient.Current;
        if (client == null || !client.Session.IsConnected)
        {
            SetSearchStatus(_strings.Get("hint.error.not_connected"), error: true);
            return;
        }

        if (!client.RequestHint(item))
        {
            SetSearchStatus(_strings.Get("hint.error.request_failed"), error: true);
            return;
        }

        _search?.SetValue(string.Empty);
        _hintSearch.Clear();
        SetSearchStatus(_strings.Format("hint.requested", ("item", item)), error: false);
        ApUiEvents.ShowToast(_strings.Format("toast.hint_requested", ("item", item)), force: true);
        ApUiEvents.NoteLocalCommand("!hint " + item, _strings.Get("log.label.hint_request"));
        _dirty = true;
    }

    private void ClearQuery()
    {
        _search?.SetValue(string.Empty);
        _hintSearch.Clear();
        _searchError = false;
        SetSearchStatus(string.Empty);
        _dirty = true;
    }

    private void SetSearchStatus(string text, bool error = false)
    {
        if (_searchStatus == null)
            return;

        _searchStatus.text = ApUiTheme.Escape(text);
        _searchStatus.color = error
            ? new Color(1.00f, 0.42f, 0.42f, 1f)
            : new Color(0.72f, 0.76f, 0.82f, 1f);
        _searchError = error;
        _statusUntil = Time.unscaledTimeAsDouble + 4.0;
    }

    // ------------------------------------------------------------------ build

    private void Build()
    {
        _theme = new ApUiTheme();
        _root = _theme.CreateRoot("BbEeArchipelagoLogPanel");

        _canvas = _root.AddComponent<Canvas>();
        _canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        _canvas.sortingOrder = 30500;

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
        BuildTabs(_panel.transform);
        BuildRows(_panel.transform);
        BuildHintsArea(_panel.transform);
        BuildFooter(_panel.transform);

        ApplyTabVisibility();
        _dirty = true;

        ApLog.Info(
            "UI",
            $"log panel built refRes={_baseReference.x:0}x{_baseReference.y:0} sort=30500 " +
            $"maxEntries={ApUiLog.MaxEntries} tab={TabName(_tab)}");
    }

    private void BuildHeader(Transform panel)
    {
        if (_theme == null)
            return;

        var titleGo = _theme.CreateUi("Title", panel);
        _title = _theme.AddText(titleGo, 26f, TextAlignmentOptions.MidlineLeft);
        _title.text = _strings.Get("log.title");
        PlaceTop(titleGo.GetComponent<RectTransform>(), -18f, 34f);

        var subtitleGo = _theme.CreateUi("Subtitle", panel);
        var subtitle = _theme.AddText(subtitleGo, 14f, TextAlignmentOptions.MidlineLeft);
        subtitle.text = _strings.Get("log.subtitle");
        subtitle.color = new Color(0.62f, 0.66f, 0.72f, 1f);
        PlaceTop(subtitleGo.GetComponent<RectTransform>(), -52f, 20f);
    }

    private void BuildTabs(Transform panel)
    {
        if (_theme == null)
            return;

        const float tabWidth = 224f;
        const float gap = 10f;

        for (var index = 0; index < 4; index++)
        {
            var tabGo = _theme.CreateUi("Tab" + index, panel);
            _tabBackgrounds[index] = _theme.AddImage(tabGo, TabIdle);
            _tabBackgrounds[index]!.raycastTarget = true;

            var rect = tabGo.GetComponent<RectTransform>();
            ApUiTheme.SetRect(
                rect,
                new Vector2(0f, 1f),
                new Vector2(0f, 1f),
                new Vector2(0f, 1f),
                new Vector2(24f + index * (tabWidth + gap), -76f),
                new Vector2(tabWidth, 30f));
            _tabRects[index] = rect;

            var labelGo = _theme.CreateUi("TabLabel" + index, tabGo.transform);
            var label = _theme.AddText(labelGo, 16f, TextAlignmentOptions.Center);
            ApUiTheme.Stretch(labelGo.GetComponent<RectTransform>(), 4f, 2f, 4f, 2f);
            _tabLabels[index] = label;
        }
    }

    private void BuildRows(Transform panel)
    {
        if (_theme == null)
            return;

        for (var index = 0; index < ListVisibleRows; index++)
        {
            var rowGo = _theme.CreateUi("Row" + index, panel);
            var label = _theme.AddText(rowGo, 16f, TextAlignmentOptions.MidlineLeft);
            label.richText = true;
            PlaceTop(rowGo.GetComponent<RectTransform>(), RowTop - index * RowStep, RowHeight);
            _rowLabels[index] = label;
        }
    }

    private void BuildHintsArea(Transform panel)
    {
        if (_theme == null)
            return;

        _search = new ApUiTextInput(_theme, panel, "HintSearch", maxLength: 64, fontSize: 17f);
        _search.SetAnchoredTop(-328f, InnerWidth, 32f);
        _search.Placeholder = _strings.Get("hint.search.placeholder");

        var statusGo = _theme.CreateUi("HintStatus", panel);
        _searchStatus = _theme.AddText(statusGo, 14f, TextAlignmentOptions.MidlineLeft);
        PlaceTop(statusGo.GetComponent<RectTransform>(), -364f, 20f);

        for (var index = 0; index < ProposalRows; index++)
        {
            var proposalGo = _theme.CreateUi("Proposal" + index, panel);
            _proposalBackgrounds[index] = _theme.AddImage(proposalGo, ProposalIdle);
            _proposalBackgrounds[index]!.raycastTarget = false;
            PlaceTop(proposalGo.GetComponent<RectTransform>(), -388f - index * 28f, 26f);

            var labelGo = _theme.CreateUi("ProposalLabel" + index, proposalGo.transform);
            var label = _theme.AddText(labelGo, 15f, TextAlignmentOptions.MidlineLeft);
            ApUiTheme.Stretch(labelGo.GetComponent<RectTransform>(), 12f, 1f, 8f, 1f);
            _proposalLabels[index] = label;
        }

        _search.SetActive(false);
        foreach (var background in _proposalBackgrounds)
        {
            if (background != null)
                background.gameObject.SetActive(false);
        }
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

        _footer.text = _strings.Format(
            "log.footer",
            ("log", _config.LogHotkey.Value),
            ("tab", _config.LogTabHotkey.Value));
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

    private void ApplyTabVisibility()
    {
        for (var index = 0; index < 4; index++)
        {
            if (_tabBackgrounds[index] != null)
                _tabBackgrounds[index]!.color = (ApLogTab)index == _tab ? TabActive : TabIdle;
        }

        var hints = _tab == ApLogTab.Hints;
        _search?.SetActive(hints);
        if (hints)
            _search?.Focus();
        else
            _search?.Blur();

        if (_searchStatus != null)
            _searchStatus.gameObject.SetActive(hints);

        foreach (var background in _proposalBackgrounds)
        {
            if (background != null)
                background.gameObject.SetActive(hints);
        }

        for (var index = 0; index < ListVisibleRows; index++)
        {
            if (_rowLabels[index] == null)
                continue;

            var visible = hints ? index < HintVisibleRows : true;
            var go = _rowLabels[index]!.gameObject;
            if (go.activeSelf != visible)
                go.SetActive(visible);
        }

        if (hints)
            RefreshHintProposals();
    }

    // ------------------------------------------------------------------ render

    private void Refresh()
    {
        if (!_open || _theme == null)
            return;

        if (!_dirty && _lastAppliedVersion == ApUiLog.Version)
            return;

        _lastAppliedVersion = ApUiLog.Version;
        _dirty = false;

        var max = MaxScroll();
        if (_scroll[(int)_tab] > max)
            _scroll[(int)_tab] = max;

        for (var index = 0; index < 4; index++)
        {
            var label = _tabLabels[index];
            if (label == null)
                continue;

            label.text = _strings.Format(
                TabKey((ApLogTab)index),
                ("count", ListCount((ApLogTab)index)));
            label.color = (ApLogTab)index == _tab
                ? new Color(1f, 1f, 1f, 1f)
                : new Color(0.72f, 0.76f, 0.82f, 1f);
        }

        if (_tab == ApLogTab.Hints)
            RenderHints();
        else
            RenderList(_tab);

        if (_title != null)
            _title.text = _strings.Get("log.title");

        if (_footer != null)
        {
            var tabName = _strings.Get(TabKey(_tab));
            var total = ListCount(_tab);
            var visible = _tab == ApLogTab.Hints ? HintVisibleRows : ListVisibleRows;
            var scroll = total <= visible
                ? string.Empty
                : _strings.Format(
                    "log.footer.scroll",
                    ("from", Math.Min(total, _scroll[(int)_tab] + 1)),
                    ("to", Math.Min(total, _scroll[(int)_tab] + visible)),
                    ("total", total));

            _footer.text = _strings.Format(
                "log.footer",
                ("log", _config.LogHotkey.Value),
                ("tab", _config.LogTabHotkey.Value)) +
                (scroll.Length == 0 ? string.Empty : "  |  " + scroll);
        }
    }

    private void RenderList(ApLogTab tab)
    {
        var rows = tab switch
        {
            ApLogTab.Received => ApUiLog.Received,
            ApLogTab.Sent => ApUiLog.Sent,
            _ => ApUiLog.Events
        };

        var offset = Math.Min(_scroll[(int)tab], Math.Max(0, rows.Count - 1));
        for (var index = 0; index < ListVisibleRows; index++)
        {
            var label = _rowLabels[index];
            if (label == null)
                continue;

            var rowIndex = index + offset;
            if (rowIndex >= rows.Count)
            {
                label.text = index == 0 && rows.Count == 0
                    ? ApUiTheme.Escape(_strings.Get(EmptyKey(tab)))
                    : string.Empty;
                if (index == 0 && rows.Count == 0)
                    label.color = new Color(0.62f, 0.66f, 0.72f, 1f);

                continue;
            }

            label.color = new Color(0.90f, 0.92f, 0.95f, 1f);
            label.text = FormatListRow(tab, rows[rowIndex]);
        }
    }

    private string FormatListRow(ApLogTab tab, ApLogEntry row)
    {
        _rowText.Clear();
        _rowText.Append(row.Time);

        switch (tab)
        {
            case ApLogTab.Received:
            {
                _rowText.Append("  <color=").Append(ApUiLog.ItemAccent(row.ItemType)).Append('>')
                    .Append(ApUiTheme.Escape(ApUiTheme.Truncate(row.Main, 58)))
                    .Append("</color>");
                if (!string.IsNullOrEmpty(row.Detail))
                    _rowText.Append("  <color=#8C97A8>").Append(_strings.Get("log.from"))
                        .Append(' ').Append(ApUiTheme.Escape(ApUiTheme.Truncate(row.Detail, 32))).Append("</color>");
                if (row.Replay)
                    _rowText.Append("  <color=#8C97A8>").Append(_strings.Get("log.replay")).Append("</color>");
                break;
            }

            case ApLogTab.Sent:
            {
                _rowText.Append("  ").Append(ApUiTheme.Escape(ApUiTheme.Truncate(row.Main, 80)));
                if (!string.IsNullOrEmpty(row.Detail))
                    _rowText.Append("  <color=#4FA3FF>").Append(_strings.Get("log.for"))
                        .Append(' ').Append(ApUiTheme.Escape(ApUiTheme.Truncate(row.Detail, 48))).Append("</color>");
                break;
            }

            default:
            {
                if (!string.IsNullOrEmpty(row.Label))
                    _rowText.Append("  <color=").Append(row.Accent).Append(">[")
                        .Append(ApUiTheme.Escape(row.Label)).Append("]</color>");
                _rowText.Append("  ").Append(ApUiTheme.Escape(row.Main));
                break;
            }
        }

        return _rowText.ToString();
    }

    private void RenderHints()
    {
        var rows = ApUiLog.Hints;
        var offset = Math.Min(_scroll[(int)ApLogTab.Hints], Math.Max(0, rows.Count - 1));

        for (var index = 0; index < HintVisibleRows; index++)
        {
            var label = _rowLabels[index];
            if (label == null)
                continue;

            if (rows.Count == 0)
            {
                var loading = ApUiLog.HintsLoading && Time.unscaledTimeAsDouble - _openAt < 10.0;
                label.color = new Color(0.62f, 0.66f, 0.72f, 1f);
                label.text = index == 0
                    ? ApUiTheme.Escape(_strings.Get(loading ? "hint.loading" : "log.empty.hints"))
                    : string.Empty;
                continue;
            }

            var rowIndex = index + offset;
            if (rowIndex >= rows.Count)
            {
                label.text = string.Empty;
                continue;
            }

            var row = rows[rowIndex];
            label.color = new Color(0.90f, 0.92f, 0.95f, 1f);

            _rowText.Clear();
            _rowText.Append(row.Time).Append("  <color=").Append(ApUiLog.ItemAccent(row.ItemType)).Append('>')
                .Append(ApUiTheme.Escape(ApUiTheme.Truncate(row.Item, 40))).Append("</color>");

            if (!string.IsNullOrEmpty(row.Location))
            {
                _rowText.Append(" <color=#8C97A8>\u2192</color> ")
                    .Append(ApUiTheme.Escape(ApUiTheme.Truncate(row.Location, 34)));
            }

            if (!string.IsNullOrEmpty(row.Player))
            {
                _rowText.Append(" <color=#8C97A8>").Append(_strings.Get("log.for"))
                    .Append(' ').Append(ApUiTheme.Escape(ApUiTheme.Truncate(row.Player, 24))).Append("</color>");
            }

            _rowText.Append(" <color=").Append(ApHintLabels.Accent(row.Status, row.Found)).Append(">")
                .Append(_strings.Get(ApHintLabels.TextKey(row.Status, row.Found))).Append("</color>");

            label.text = _rowText.ToString();
        }

        RefreshHintProposals();

        if (_searchStatus != null
            && !_searchError
            && string.IsNullOrEmpty(_hintSearch.Query)
            && Time.unscaledTimeAsDouble >= _statusUntil)
        {
            _searchStatus.text = _strings.Get("hint.search.hint_line");
            _searchStatus.color = new Color(0.62f, 0.66f, 0.72f, 1f);
        }
    }

    private void RefreshHintProposals()
    {
        var proposals = _hintSearch.Proposals;
        for (var index = 0; index < ProposalRows; index++)
        {
            var label = _proposalLabels[index];
            var background = _proposalBackgrounds[index];
            if (label == null || background == null)
                continue;

            if (index >= proposals.Count)
            {
                label.text = index == 0 && proposals.Count == 0 && _hintSearch.Query.Length > 0
                    ? _strings.Get("hint.search.no_match")
                    : string.Empty;
                label.color = new Color(0.62f, 0.66f, 0.72f, 0.95f);
                background.color = ProposalIdle;
                continue;
            }

            label.text = ApUiTheme.Escape(proposals[index]);
            label.color = new Color(0.92f, 0.94f, 0.97f, 1f);
            background.color = index == _hintSearch.Selection ? ProposalActive : ProposalIdle;
        }
    }

    private static string TabKey(ApLogTab tab)
        => tab switch
        {
            ApLogTab.Received => "log.tab.received",
            ApLogTab.Sent => "log.tab.sent",
            ApLogTab.ServerEvents => "log.tab.events",
            _ => "log.tab.hints"
        };

    private static string EmptyKey(ApLogTab tab)
        => tab switch
        {
            ApLogTab.Received => "log.empty.received",
            ApLogTab.Sent => "log.empty.sent",
            _ => "log.empty.events"
        };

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
                "log-reference-resolution",
                TimeSpan.FromSeconds(10),
                "UI",
                $"reference resolution unavailable: {exception.GetType().Name}: {exception.Message}");
        }
    }

    private void DisposeUi()
    {
        _search?.Dispose();
        _search = null;
        _searchStatus = null;
        _footer = null;
        _title = null;

        for (var index = 0; index < _tabLabels.Length; index++)
        {
            _tabLabels[index] = null;
            _tabBackgrounds[index] = null;
            _tabRects[index] = null;
        }

        for (var index = 0; index < _rowLabels.Length; index++)
            _rowLabels[index] = null;

        for (var index = 0; index < _proposalLabels.Length; index++)
        {
            _proposalLabels[index] = null;
            _proposalBackgrounds[index] = null;
        }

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
