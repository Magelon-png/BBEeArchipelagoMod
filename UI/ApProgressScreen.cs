using System;
using System.Collections.Generic;
using System.Linq;
using BbEeArchipelagoMod.Bosses;
using BbEeArchipelagoMod.Clear;
using BbEeArchipelagoMod.Client;
using BbEeArchipelagoMod.Config;
using BbEeArchipelagoMod.Items;
using BbEeArchipelagoMod.Potential;
using BbEeArchipelagoMod.Runtime;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace BbEeArchipelagoMod.UI;

/// <summary>
/// Read-only per-character Archipelago progress screen (#131). It is a modal like the
/// #101 log panel: canvas at sorting order 30500, input isolation and a
/// <see cref="GraphicRaycaster"/> only while open, mouse-wheel/keyboard scrolling and a
/// full destroy on close. It never sends a check, requests a hint, writes the save or
/// mutates the game.
///
/// Every total comes from the seed's own <c>slot_data</c> (see
/// <see cref="ApProgressPolicy"/>); the save's potential history is read at 1 Hz only
/// while the screen is open, and the last live snapshot is shown with an offline marker
/// after a disconnect.
/// </summary>
public sealed class ApProgressScreen : IDisposable
{
    public const float PanelWidth = 1120f;
    public const float PanelHeight = 700f;

    private const int MaxActorRows = 17;
    private const int DetailRows = 16;
    private const int SharedRows = 16;
    private const int BossRows = 12;
    private const int ProgressionRows = 16;

    private const float PanelTop = -134f;
    private const float PanelHeightPx = 514f;
    private const float LeftWidth = 400f;
    private const float RightLeft = 444f;
    private const float RightWidth = 652f;
    private const float RowStep = 29f;
    private const float RowHeight = 27f;
    private const float ActorRowStep = 28f;
    private const float ActorRowTop = -26f;

    private static readonly Color PanelColor = new(0.04f, 0.05f, 0.08f, 0.97f);
    private static readonly Color PaneColor = new(0.07f, 0.08f, 0.12f, 0.98f);
    private static readonly Color TabIdle = new(0.10f, 0.11f, 0.15f, 0.98f);
    private static readonly Color TabActive = new(0.18f, 0.25f, 0.34f, 0.99f);
    private static readonly Color RowIdle = new(0.08f, 0.09f, 0.13f, 0.90f);
    private static readonly Color RowActive = new(0.20f, 0.28f, 0.38f, 0.95f);
    private static readonly Color TextNormal = new(0.90f, 0.92f, 0.95f, 1f);
    private static readonly Color TextDim = new(0.62f, 0.66f, 0.72f, 1f);
    private static readonly Color TextHeader = new(0.62f, 0.78f, 1f, 1f);
    private static readonly Color CheckedColor = new(0.44f, 0.82f, 0.55f, 1f);
    private static readonly Color PendingColor = new(0.91f, 0.72f, 0.29f, 1f);
    private static readonly Color MissingColor = new(0.55f, 0.59f, 0.65f, 1f);
    private static readonly Color MismatchColor = new(0.91f, 0.39f, 0.39f, 1f);

    private readonly ApUiStrings _strings;
    private readonly ApConfig _config;

    private readonly List<ApProgressLine> _detailLines = new();
    private readonly List<ApProgressLine> _sharedLines = new();
    private readonly List<ApProgressLine> _bossLines = new();
    private readonly List<ApProgressLine> _progressionLines = new();

    private ApUiTheme? _theme;
    private GameObject? _root;
    private Canvas? _canvas;
    private CanvasScaler? _scaler;
    private GraphicRaycaster? _raycaster;
    private GameObject? _panel;
    private GameObject? _leftPane;
    private GameObject? _rightPane;
    private GameObject? _sharedPane;
    private GameObject? _bossPane;
    private GameObject? _progressionPane;
    private TextMeshProUGUI? _title;
    private TextMeshProUGUI? _subtitle;
    private TextMeshProUGUI? _source;
    private TextMeshProUGUI? _legend;
    private TextMeshProUGUI? _footer;

    private readonly TextMeshProUGUI?[] _tabLabels = new TextMeshProUGUI?[ApProgressTabs.Count];
    private readonly Image?[] _tabBackgrounds = new Image?[ApProgressTabs.Count];
    private readonly RectTransform?[] _tabRects = new RectTransform?[ApProgressTabs.Count];

    private readonly Image?[] _actorBackgrounds = new Image?[MaxActorRows];
    private readonly TextMeshProUGUI?[] _actorLabels = new TextMeshProUGUI?[MaxActorRows];
    private readonly RectTransform?[] _actorRects = new RectTransform?[MaxActorRows];

    private readonly TextMeshProUGUI?[] _detailLabels = new TextMeshProUGUI?[DetailRows];
    private readonly TextMeshProUGUI?[] _sharedLabels = new TextMeshProUGUI?[SharedRows];
    private readonly TextMeshProUGUI?[] _bossLabels = new TextMeshProUGUI?[BossRows];
    private readonly TextMeshProUGUI?[] _progressionLabels = new TextMeshProUGUI?[ProgressionRows];

    private RectTransform? _leftRect;
    private RectTransform? _rightRect;
    private RectTransform? _sharedRect;

    private ApProgressModel? _model;
    private int _selectedActor;
    private int _actorScroll;
    private int _detailScroll;
    private int _sharedScroll;
    private int _bossScroll;
    private int _progressionScroll;
    private ApProgressTab _tab;
    private int _lastUnknownKeys = -1;
    private double _nextModelAt;
    private double _nextChromeAt;
    private Vector2 _baseReference = new(1920f, 1080f);
    private bool _open;
    private bool _disposed;
    private bool _dirty = true;

    public ApProgressScreen(ApUiStrings strings, ApConfig config)
    {
        _strings = strings ?? throw new ArgumentNullException(nameof(strings));
        _config = config ?? throw new ArgumentNullException(nameof(config));
    }

    public bool IsOpen => _open;

    /// <summary>Builds the screen and takes the input lock. Main thread only.</summary>
    public void Open()
    {
        if (_open)
            return;

        Build();
        _open = true;
        _nextModelAt = 0;
        _nextChromeAt = 0;
        _dirty = true;
        RefreshModel(force: true);
        SelectDefaultActor();
        ApUiInputIsolation.Begin();

        ApLog.Info("UI", "progress screen open");
    }

    public void Close(string reason = "unspecified")
    {
        if (!_open && _root == null)
            return;

        _open = false;
        ApUiInputIsolation.End();
        DisposeUi();
        ApLog.Info("UI", $"progress screen closed reason={reason}");
    }

    /// <summary>Main-thread frame update.</summary>
    public void Tick(double now)
    {
        if (!_open)
            return;

        ApUiInputIsolation.Tick(now);
        HandleKeyboard();
        HandleMouse();
        RefreshModel(force: false);
        Refresh(now);
    }

    public void Dispose()
    {
        if (_disposed)
            return;

        _disposed = true;
        Close("dispose");
    }

    // ------------------------------------------------------------------ model

    private void RefreshModel(bool force)
    {
        var now = Time.unscaledTimeAsDouble;
        if (!force && now < _nextModelAt)
            return;

        _nextModelAt = now + 1.0;

        ApPotentialHistory? history = null;
        if (ApJsBridge.IsReady && GameGate.IsSaveLoaded && ApMode.Enabled)
            history = ApPotentialBridge.ReadHistory();

        var model = ApProgressService.Capture(history);
        if (model != null && !model.HasSlotData)
        {
            // Keep the last real snapshot when the current session has no slot_data yet
            // (title, reconnect, or a blocked room). The source line marks it offline.
            var cached = ApProgressService.Cached();
            if (cached is { HasSlotData: true })
                model = cached;
        }

        if (!ReferenceEquals(model, _model))
        {
            var previousActor = _selectedActor;
            _model = model;
            _dirty = true;

            if (previousActor > 0 && FindActor(previousActor) != null)
                _selectedActor = previousActor;
            else
                SelectDefaultActor();
        }

        if (model != null && model.UnknownKeys != _lastUnknownKeys)
        {
            _lastUnknownKeys = model.UnknownKeys;
            if (model.UnknownKeys > 0)
            {
                ApLog.Js(
                    $"progress ignored {model.UnknownKeys} unknown location key(s); " +
                    "they are not in any known family");
            }
        }
    }

    private void SelectDefaultActor()
    {
        if (_model == null)
            return;

        if (_selectedActor > 0 && FindActor(_selectedActor) != null)
            return;

        // #171: the actor list is the seed's included set, so the first row is valid.
        _selectedActor = _model.Actors.Count > 0 ? _model.Actors[0].ActorId : 0;
        _detailScroll = 0;
    }

    private ApActorProgress? FindActor(int actorId)
    {
        if (_model == null)
            return null;

        foreach (var actor in _model.Actors)
        {
            if (actor.ActorId == actorId)
                return actor;
        }

        return null;
    }

    // ------------------------------------------------------------------ input

    private void HandleKeyboard()
    {
        if (!_open)
            return;

        if (Input.GetKeyDown(KeyCode.Escape))
        {
            Close("escape");
            return;
        }

        if (Input.GetKeyDown(KeyCode.Tab))
        {
            SetTab(ApProgressTabs.Next(_tab));
            return;
        }

        if (Input.GetKeyDown(KeyCode.LeftArrow))
        {
            SetTab(ApProgressTabs.Previous(_tab));
            return;
        }

        if (Input.GetKeyDown(KeyCode.RightArrow))
        {
            SetTab(ApProgressTabs.Next(_tab));
            return;
        }

        var step = 1;
        if (Input.GetKeyDown(KeyCode.PageUp))
            step = -DetailRows;
        else if (Input.GetKeyDown(KeyCode.PageDown))
            step = DetailRows;
        else if (Input.GetKeyDown(KeyCode.UpArrow))
            step = -1;
        else if (!Input.GetKeyDown(KeyCode.DownArrow))
            return;

        Scroll(step);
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

        if (Math.Abs(scroll) > 0.01f)
        {
            var mouse = Input.mousePosition;
            var lines = scroll > 0 ? -2 : 2;
            if (_tab == ApProgressTab.Characters && _leftRect != null && Contains(_leftRect, mouse))
                ScrollActors(lines);
            else
                Scroll(lines);
        }

        if (!Input.GetMouseButtonDown(0))
            return;

        var point = Input.mousePosition;

        for (var index = 0; index < ApProgressTabs.Count; index++)
        {
            var rect = _tabRects[index];
            if (rect == null || !Contains(rect, point))
                continue;

            SetTab((ApProgressTab)index);
            return;
        }

        if (_tab != ApProgressTab.Characters)
            return;

        for (var index = 0; index < MaxActorRows; index++)
        {
            var rect = _actorRects[index];
            if (rect == null || !Contains(rect, point))
                continue;

            if (_model == null)
                return;

            var row = _actorScroll + index;
            if (row < 0 || row >= _model.Actors.Count)
                return;

            var actor = _model.Actors[row];
            if (_selectedActor != actor.ActorId)
            {
                _selectedActor = actor.ActorId;
                _detailScroll = 0;
                _dirty = true;
            }

            return;
        }
    }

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

    private void Scroll(int lines)
    {
        if (_tab == ApProgressTab.Shared)
        {
            var max = Math.Max(0, _sharedLines.Count - SharedRows);
            var before = _sharedScroll;
            _sharedScroll = Math.Clamp(before + lines, 0, max);
            if (before != _sharedScroll)
                _dirty = true;
            return;
        }

        if (_tab == ApProgressTab.Bosses)
        {
            var max = Math.Max(0, _bossLines.Count - BossRows);
            var before = _bossScroll;
            _bossScroll = Math.Clamp(before + lines, 0, max);
            if (before != _bossScroll)
                _dirty = true;
            return;
        }

        if (_tab == ApProgressTab.Progression)
        {
            var max = Math.Max(0, _progressionLines.Count - ProgressionRows);
            var before = _progressionScroll;
            _progressionScroll = Math.Clamp(before + lines, 0, max);
            if (before != _progressionScroll)
                _dirty = true;
            return;
        }

        var detailMax = Math.Max(0, _detailLines.Count - DetailRows);
        var beforeDetail = _detailScroll;
        _detailScroll = Math.Clamp(beforeDetail + lines, 0, detailMax);
        if (beforeDetail != _detailScroll)
            _dirty = true;
    }

    private void ScrollActors(int lines)
    {
        if (_model == null)
            return;

        var max = Math.Max(0, _model.Actors.Count - MaxActorRows);
        var before = _actorScroll;
        _actorScroll = Math.Clamp(before + lines, 0, max);
        if (before != _actorScroll)
            _dirty = true;
    }

    private void SetTab(ApProgressTab tab)
    {
        if (_tab == tab)
            return;

        _tab = tab;
        _dirty = true;
        ApplyTabVisibility();
        ApLog.Info("UI", $"progress screen tab={tab}");
    }

    // ------------------------------------------------------------------ build

    private void Build()
    {
        _theme = new ApUiTheme();
        _root = _theme.CreateRoot("BbEeArchipelagoProgress");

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
        BuildPanes(_panel.transform);
        BuildFooter(_panel.transform);
        ApplyTabVisibility();
        _dirty = true;

        ApLog.Info(
            "UI",
            $"progress screen built refRes={_baseReference.x:0}x{_baseReference.y:0} sort=30500 " +
            $"tab={TabName(_tab)}");
    }

    private void BuildHeader(Transform panel)
    {
        if (_theme == null)
            return;

        var titleGo = _theme.CreateUi("Title", panel);
        _title = _theme.AddText(titleGo, 26f, TextAlignmentOptions.MidlineLeft);
        _title.text = _strings.Get("progress.title");
        PlaceTop(titleGo.GetComponent<RectTransform>(), -18f, 34f);

        var subtitleGo = _theme.CreateUi("Subtitle", panel);
        _subtitle = _theme.AddText(subtitleGo, 14f, TextAlignmentOptions.MidlineLeft);
        _subtitle.color = TextDim;
        PlaceTop(subtitleGo.GetComponent<RectTransform>(), -52f, 20f);

        var sourceGo = _theme.CreateUi("Source", panel);
        _source = _theme.AddText(sourceGo, 14f, TextAlignmentOptions.MidlineRight);
        _source.color = TextDim;
        PlaceTop(sourceGo.GetComponent<RectTransform>(), -52f, 20f);

        var legendGo = _theme.CreateUi("Legend", panel);
        _legend = _theme.AddText(legendGo, 14f, TextAlignmentOptions.MidlineLeft);
        _legend.color = TextDim;
        PlaceTop(legendGo.GetComponent<RectTransform>(), -108f, 20f);

        _legend.text = _strings.Format(
            "progress.legend",
            ("checked", _strings.Get("progress.marker.checked")),
            ("pending", _strings.Get("progress.marker.pending")),
            ("missing", _strings.Get("progress.marker.missing")));
    }

    private void BuildTabs(Transform panel)
    {
        if (_theme == null)
            return;

        const float tabWidth = 180f;
        const float gap = 10f;

        for (var index = 0; index < ApProgressTabs.Count; index++)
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
                new Vector2(tabWidth, 28f));
            _tabRects[index] = rect;

            var labelGo = _theme.CreateUi("TabLabel" + index, tabGo.transform);
            var label = _theme.AddText(labelGo, 16f, TextAlignmentOptions.Center);
            label.text = _strings.Get(ApProgressTabs.NameKey((ApProgressTab)index));
            ApUiTheme.Stretch(labelGo.GetComponent<RectTransform>(), 4f, 2f, 4f, 2f);
            _tabLabels[index] = label;
        }
    }

    private void BuildPanes(Transform panel)
    {
        if (_theme == null)
            return;

        _leftPane = _theme.CreateUi("Characters", panel);
        _leftRect = _leftPane.GetComponent<RectTransform>();
        _theme.AddImage(_leftPane, PaneColor).raycastTarget = false;
        ApUiTheme.SetRect(
            _leftRect,
            new Vector2(0f, 1f),
            new Vector2(0f, 1f),
            new Vector2(0f, 1f),
            new Vector2(24f, PanelTop),
            new Vector2(LeftWidth, PanelHeightPx));

        _rightPane = _theme.CreateUi("Detail", panel);
        _rightRect = _rightPane.GetComponent<RectTransform>();
        _theme.AddImage(_rightPane, PaneColor).raycastTarget = false;
        ApUiTheme.SetRect(
            _rightRect,
            new Vector2(0f, 1f),
            new Vector2(0f, 1f),
            new Vector2(0f, 1f),
            new Vector2(RightLeft, PanelTop),
            new Vector2(RightWidth, PanelHeightPx));

        _sharedPane = _theme.CreateUi("Shared", panel);
        _sharedRect = _sharedPane.GetComponent<RectTransform>();
        _theme.AddImage(_sharedPane, PaneColor).raycastTarget = false;
        ApUiTheme.SetRect(
            _sharedRect,
            new Vector2(0f, 1f),
            new Vector2(0f, 1f),
            new Vector2(0f, 1f),
            new Vector2(24f, PanelTop),
            new Vector2(PanelWidth - 48f, PanelHeightPx));

        _bossPane = _theme.CreateUi("Bosses", panel);
        var bossRect = _bossPane.GetComponent<RectTransform>();
        _theme.AddImage(_bossPane, PaneColor).raycastTarget = false;
        ApUiTheme.SetRect(
            bossRect,
            new Vector2(0f, 1f),
            new Vector2(0f, 1f),
            new Vector2(0f, 1f),
            new Vector2(24f, PanelTop),
            new Vector2(PanelWidth - 48f, PanelHeightPx));

        _progressionPane = _theme.CreateUi("Progression", panel);
        var progressionRect = _progressionPane.GetComponent<RectTransform>();
        _theme.AddImage(_progressionPane, PaneColor).raycastTarget = false;
        ApUiTheme.SetRect(
            progressionRect,
            new Vector2(0f, 1f),
            new Vector2(0f, 1f),
            new Vector2(0f, 1f),
            new Vector2(24f, PanelTop),
            new Vector2(PanelWidth - 48f, PanelHeightPx));

        BuildActorRows(_leftPane.transform);
        BuildLineRows(_rightPane.transform, _detailLabels, RightWidth - 20f);
        BuildLineRows(_sharedPane.transform, _sharedLabels, PanelWidth - 68f);
        BuildLineRows(_bossPane.transform, _bossLabels, PanelWidth - 68f);
        BuildLineRows(_progressionPane.transform, _progressionLabels, PanelWidth - 68f);
    }

    private void BuildActorRows(Transform pane)
    {
        if (_theme == null)
            return;

        var legendGo = _theme.CreateUi("ActorLegend", pane);
        var legend = _theme.AddText(legendGo, 12f, TextAlignmentOptions.MidlineLeft);
        legend.color = TextDim;
        legend.text = _strings.Get("progress.char.legend");
        ApUiTheme.SetRect(
            legendGo.GetComponent<RectTransform>(),
            new Vector2(0f, 1f),
            new Vector2(0f, 1f),
            new Vector2(0f, 1f),
            new Vector2(8f, -4f),
            new Vector2(LeftWidth - 16f, 18f));

        for (var index = 0; index < MaxActorRows; index++)
        {
            var rowGo = _theme.CreateUi("Actor" + index, pane);
            _actorBackgrounds[index] = _theme.AddImage(rowGo, RowIdle);
            _actorBackgrounds[index]!.raycastTarget = true;

            var rect = rowGo.GetComponent<RectTransform>();
            ApUiTheme.SetRect(
                rect,
                new Vector2(0f, 1f),
                new Vector2(0f, 1f),
                new Vector2(0f, 1f),
                new Vector2(6f, ActorRowTop - index * ActorRowStep),
                new Vector2(LeftWidth - 12f, RowHeight));
            _actorRects[index] = rect;

            var labelGo = _theme.CreateUi("ActorLabel" + index, rowGo.transform);
            var label = _theme.AddText(labelGo, 13f, TextAlignmentOptions.MidlineLeft);
            ApUiTheme.Stretch(labelGo.GetComponent<RectTransform>(), 8f, 1f, 4f, 1f);
            _actorLabels[index] = label;
        }
    }

    private void BuildLineRows(Transform pane, TextMeshProUGUI?[] labels, float width)
    {
        if (_theme == null)
            return;

        for (var index = 0; index < labels.Length; index++)
        {
            var rowGo = _theme.CreateUi("Line" + index, pane);
            var label = _theme.AddText(rowGo, 15f, TextAlignmentOptions.MidlineLeft);
            label.richText = true;

            var rect = rowGo.GetComponent<RectTransform>();
            ApUiTheme.SetRect(
                rect,
                new Vector2(0f, 1f),
                new Vector2(0f, 1f),
                new Vector2(0f, 1f),
                new Vector2(10f, -6f - index * RowStep),
                new Vector2(width, RowHeight));
            labels[index] = label;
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
        _footer.text = _strings.Format("progress.footer", ("key", _config.ProgressHotkey.Value));
    }

    private void PlaceTop(RectTransform rect, float topY, float height)
        => PlaceTop(rect, topY, height, PanelWidth - 48f);

    private static void PlaceTop(RectTransform rect, float topY, float height, float width)
    {
        ApUiTheme.SetRect(
            rect,
            new Vector2(0f, 1f),
            new Vector2(0f, 1f),
            new Vector2(0f, 1f),
            new Vector2(24f, topY),
            new Vector2(width, height));
    }

    private void ApplyTabVisibility()
    {
        for (var index = 0; index < ApProgressTabs.Count; index++)
        {
            if (_tabBackgrounds[index] != null)
                _tabBackgrounds[index]!.color = (ApProgressTab)index == _tab ? TabActive : TabIdle;
        }

        var characters = _tab == ApProgressTab.Characters;
        if (_leftPane != null)
            _leftPane.SetActive(characters);
        if (_rightPane != null)
            _rightPane.SetActive(characters);
        if (_sharedPane != null)
            _sharedPane.SetActive(_tab == ApProgressTab.Shared);
        if (_bossPane != null)
            _bossPane.SetActive(_tab == ApProgressTab.Bosses);
        if (_progressionPane != null)
            _progressionPane.SetActive(_tab == ApProgressTab.Progression);

        _dirty = true;
    }

    // ------------------------------------------------------------------ render

    private void Refresh(double now)
    {
        if (!_open || _theme == null)
            return;

        if (now >= _nextChromeAt)
        {
            _nextChromeAt = now + 0.5;
            UpdateSubtitle();
            UpdateSource();
        }

        if (!_dirty)
            return;

        _dirty = false;

        switch (_tab)
        {
            case ApProgressTab.Characters:
                RenderCharacters();
                break;
            case ApProgressTab.Shared:
                RenderShared();
                break;
            case ApProgressTab.Bosses:
                RenderBosses();
                break;
            default:
                RenderProgression();
                break;
        }

        if (_footer != null)
        {
            _footer.text = _strings.Format(
                "progress.footer",
                ("key", _config.ProgressHotkey.Value));
        }
    }

    private void UpdateSubtitle()
    {
        if (_subtitle == null)
            return;

        var session = ApClient.Current?.Session;
        if (session == null)
        {
            _subtitle.text = string.Empty;
            return;
        }

        _subtitle.text = _strings.Format(
            "progress.subtitle",
            ("seed", ApUiTheme.Escape(session.Seed)),
            ("slot", ApUiTheme.Escape(session.SlotName)),
            ("team", session.Team));
    }

    private void UpdateSource()
    {
        if (_source == null)
            return;

        var model = _model;
        if (model == null || !model.HasSlotData)
        {
            _source.text = _strings.Get("progress.source.waiting");
            _source.color = TextDim;
            return;
        }

        if (model.Live)
        {
            _source.text = _strings.Get("progress.source.live");
            _source.color = CheckedColor;
            return;
        }

        var captured = Math.Max(0, (DateTimeOffset.UtcNow - model.CapturedAt).TotalSeconds);
        _source.color = PendingColor;
        _source.text = captured < 90
            ? _strings.Format("progress.source.seconds", ("seconds", Math.Max(0, (int)captured)))
            : _strings.Format("progress.source.minutes", ("minutes", Math.Max(1, (int)(captured / 60))));
    }

    private void RenderCharacters()
    {
        if (_model == null)
        {
            ClearActorRows();
            _detailLines.Clear();
            _detailLines.Add(new ApProgressLine(
                ApUiTheme.Escape(_strings.Get("progress.source.waiting")),
                TextDim));
            RenderLines(_detailLabels, _detailLines, ref _detailScroll);
            return;
        }

        RenderActorRows();
        BuildDetailLines(FindActor(_selectedActor));
        RenderLines(_detailLabels, _detailLines, ref _detailScroll);
    }

    private void RenderActorRows()
    {
        var actors = _model?.Actors ?? Array.Empty<ApActorProgress>();
        var max = Math.Max(0, actors.Count - MaxActorRows);
        if (_actorScroll > max)
            _actorScroll = max;

        for (var index = 0; index < MaxActorRows; index++)
        {
            var label = _actorLabels[index];
            var background = _actorBackgrounds[index];
            if (label == null || background == null)
                continue;

            var row = _actorScroll + index;
            if (row >= actors.Count)
            {
                label.text = string.Empty;
                background.color = RowIdle;
                continue;
            }

            var actor = actors[row];
            var selected = actor.ActorId == _selectedActor;
            background.color = selected ? RowActive : RowIdle;

            var name = string.IsNullOrEmpty(actor.Name)
                ? _strings.Format("progress.actor.fallback", ("actorId", actor.ActorId))
                : actor.Name;

            var badge = actor.PotentialMismatch > 0
                ? _strings.Format("progress.badge.mismatch", ("count", actor.PotentialMismatch))
                : string.Empty;

            label.text = _strings.Format(
                "progress.char.row",
                ("name", ApUiTheme.Escape(ApUiTheme.Truncate(name, 24))),
                ("zones", CountStatus(actor.Zones, ApProgressStatus.Checked)),
                ("zoneTotal", actor.Zones.Count),
                ("bosses", CountStatus(actor.ZoneBosses, ApProgressStatus.Checked)),
                ("bossTotal", actor.ZoneBosses.Count),
                ("clear", Marker(actor.Clear?.Status)),
                ("potentials", actor.PotentialReceived),
                ("potentialTotal", actor.PotentialTotal),
                ("badge", badge));

            label.color = TextNormal;
        }
    }

    private void ClearActorRows()
    {
        for (var index = 0; index < MaxActorRows; index++)
        {
            if (_actorLabels[index] != null)
                _actorLabels[index]!.text = string.Empty;
            if (_actorBackgrounds[index] != null)
                _actorBackgrounds[index]!.color = RowIdle;
        }
    }

    private void BuildDetailLines(ApActorProgress? actor)
    {
        _detailLines.Clear();

        if (actor == null)
        {
            _detailLines.Add(new ApProgressLine(
                ApUiTheme.Escape(_strings.Get("progress.empty.character")),
                TextDim));
            return;
        }

        var name = string.IsNullOrEmpty(actor.Name)
            ? _strings.Format("progress.actor.fallback", ("actorId", actor.ActorId))
            : actor.Name;

        _detailLines.Add(new ApProgressLine(ApUiTheme.Escape(name), TextHeader));
        _detailLines.Add(new ApProgressLine(
            _strings.Format(
                "progress.detail.summary",
                ("checked", actor.LocationChecked),
                ("total", actor.LocationTotal),
                ("pending", actor.LocationPending),
                ("potentials", actor.PotentialReceived),
                ("potentialTotal", actor.PotentialTotal),
                ("mismatches", actor.PotentialMismatch)),
            actor.PotentialMismatch > 0 ? MismatchColor : TextDim));

        AddSection("progress.section.zones", actor.Zones);
        AddSection("progress.section.bosses", actor.ZoneBosses);

        if (actor.Clear != null)
        {
            AddHeader("progress.section.clear");
            _detailLines.Add(LocationLine(
                actor.Clear.Status,
                _strings.Get(ClearKey(actor.Clear.Status))));
        }

        AddHeader("progress.section.potentials");
        if (actor.Potentials.Count == 0)
        {
            _detailLines.Add(new ApProgressLine(
                ApUiTheme.Escape(_strings.Get("progress.empty.potentials")),
                TextDim));
        }
        else
        {
            foreach (var line in actor.Potentials)
                _detailLines.Add(PotentialLine(line, actor.ActorId));
        }
    }

    private void AddSection(string headerKey, IReadOnlyList<ApProgressEntry> entries)
    {
        if (entries.Count == 0)
            return;

        AddHeader(headerKey);
        foreach (var entry in entries)
            _detailLines.Add(LocationLine(entry.Status, entry.Name));
    }

    private void AddHeader(string key)
        => _detailLines.Add(new ApProgressLine(_strings.Get(key), TextHeader));

    private ApProgressLine LocationLine(ApProgressStatus status, string name)
        => new(
            _strings.Format(
                "progress.detail.location",
                ("marker", ColoredMarker(status)),
                ("name", ApUiTheme.Escape(name))),
            status == ApProgressStatus.Checked ? CheckedColor
            : status == ApProgressStatus.Pending ? PendingColor
            : TextNormal);

    private ApProgressLine PotentialLine(ApPotentialProgress line, int actorId)
    {
        var name = string.IsNullOrEmpty(line.Name)
            ? _strings.Format(
                "progress.potential.fallback",
                ("actorId", actorId),
                ("orderId", line.OrderId))
            : line.Name;

        if (line.Mismatch)
        {
            return new ApProgressLine(
                _strings.Format(
                    "progress.potential.mismatch",
                    ("marker", Colorize(_strings.Get("progress.marker.mismatch"), MismatchColor)),
                    ("name", ApUiTheme.Escape(name))),
                MismatchColor);
        }

        return new ApProgressLine(
            _strings.Format(
                "progress.potential.received",
                ("marker", Colorize(
                    _strings.Get(line.Received ? "progress.marker.checked" : "progress.marker.missing"),
                    line.Received ? CheckedColor : MissingColor)),
                ("name", ApUiTheme.Escape(name))),
            line.Received ? CheckedColor : TextNormal);
    }

    private void RenderShared()
    {
        BuildSharedLines();
        RenderLines(_sharedLabels, _sharedLines, ref _sharedScroll);
    }

    private void RenderBosses()
    {
        BuildBossLines();
        RenderLines(_bossLabels, _bossLines, ref _bossScroll);
    }

    private void RenderProgression()
    {
        BuildProgressionLines();
        RenderLines(_progressionLabels, _progressionLines, ref _progressionScroll);
    }

    private void BuildBossLines()
    {
        _bossLines.Clear();

        var route = ApItemApplier.BossRoute;
        if (route == null || route.Entries.Count == 0)
        {
            _bossLines.Add(new ApProgressLine(
                _strings.Get(ApProgressUiKeys.BossWaiting),
                TextDim));
            return;
        }

        _bossLines.Add(new ApProgressLine(
            _strings.Get(ApProgressUiKeys.BossRoute),
            TextHeader));
        _bossLines.Add(new ApProgressLine(
            _strings.Get(ApProgressUiKeys.BossNote),
            TextDim));

        var rows = ApBossRoutePolicy.Rows(route);
        for (var zone = ApBossRoutePolicy.FirstZone;
             zone <= ApBossRoutePolicy.LastZone;
             zone++)
        {
            var row = rows.FirstOrDefault(candidate => candidate.Zone == zone);
            var bosses = row == null || row.Bosses.Length == 0
                ? _strings.Get(ApProgressUiKeys.BossUnknown)
                : ApUiTheme.Escape(row.Bosses);
            _bossLines.Add(new ApProgressLine(
                _strings.Format(
                    ApProgressUiKeys.BossRow,
                    ("zone", zone),
                    ("bosses", bosses)),
                row == null ? TextDim : TextNormal));
        }
    }

    private void BuildProgressionLines()
    {
        _progressionLines.Clear();

        if (_model == null)
        {
            _progressionLines.Add(new ApProgressLine(
                ApUiTheme.Escape(_strings.Get("progress.source.waiting")),
                TextDim));
            return;
        }

        var mind = _model.MindProgress;
        if (!mind.Available)
        {
            _progressionLines.Add(new ApProgressLine(
                _strings.Format(
                    ApProgressUiKeys.MindWaiting,
                    ("copies", mind.Copies),
                    ("max", mind.MaxCopies)),
                TextDim));
        }
        else if (mind.Copies == 0)
        {
            _progressionLines.Add(new ApProgressLine(
                _strings.Format(
                    ApProgressUiKeys.MindZero,
                    ("raw", mind.RawLevel),
                    ("max", mind.MaxCopies)),
                TextNormal));
        }
        else
        {
            _progressionLines.Add(new ApProgressLine(
                _strings.Format(
                    ApProgressUiKeys.Mind,
                    ("effective", mind.EffectiveLevel),
                    ("raw", mind.RawLevel),
                    ("copies", mind.Copies),
                    ("max", mind.MaxCopies),
                    ("cap", mind.EffectiveCap),
                    ("levelCap", mind.LevelCap)),
                mind.Copies >= mind.MaxCopies ? CheckedColor
                : mind.Copies > 0 ? PendingColor
                : TextNormal));
        }

        var zoneAccess = _model.ZoneAccess;
        var zonesText = zoneAccess.UnlockedZones.Count == 0
            ? _strings.Get(ApProgressUiKeys.ZoneAccessNone)
            : string.Join(",", zoneAccess.UnlockedZones);
        _progressionLines.Add(new ApProgressLine(
            _strings.Format(
                ApProgressUiKeys.ZoneAccess,
                ("copies", zoneAccess.Copies),
                ("max", zoneAccess.MaxCopies),
                ("zones", ApUiTheme.Escape(zonesText))),
            zoneAccess.ClearReady ? CheckedColor
            : zoneAccess.Copies > 0 ? PendingColor
            : TextNormal));

        var regulator = _model.HeatRegulator;
        if (regulator.Applies)
        {
            _progressionLines.Add(new ApProgressLine(
                _strings.Format(
                    ApProgressUiKeys.HeatRegulator,
                    ("copies", regulator.Copies),
                    ("max", regulator.MaxCopies),
                    ("floor", regulator.Floor)),
                regulator.Copies >= regulator.MaxCopies ? CheckedColor
                : regulator.Copies > 0 ? PendingColor
                : TextNormal));
        }

        _progressionLines.Add(new ApProgressLine(
            _strings.Format(
                ApProgressUiKeys.Difficulties,
                ("modes", ApUiTheme.Escape(UnlockedDifficulties(_model.Difficulties)))),
            TextNormal));

        var goal = _model.Goal;
        _progressionLines.Add(new ApProgressLine(
            GoalLine(goal),
            goal.Reached || goal.VictorySent ? CheckedColor : TextNormal));

        _progressionLines.Add(new ApProgressLine(
            _strings.Get(ApProgressUiKeys.Items),
            TextHeader));

        var reborn = _model.RebornLife;
        _progressionLines.Add(new ApProgressLine(
            _strings.Format(
                ApProgressUiKeys.RebornLife,
                ("copies", reborn.Copies),
                ("max", reborn.MaxCopies),
                ("grant", reborn.Grant)),
            reborn.Copies >= reborn.MaxCopies ? CheckedColor
            : reborn.Copies > 0 ? PendingColor
            : TextNormal));

        var rarity = _model.TacticRarity;
        _progressionLines.Add(new ApProgressLine(
            _strings.Format(
                ApProgressUiKeys.TacticRarity,
                ("copies", rarity.Copies),
                ("max", rarity.MaxCopies),
                ("rarity", TacticRarityName(rarity.FloorTier))),
            rarity.Copies >= rarity.MaxCopies ? CheckedColor
            : rarity.Copies > 0 ? PendingColor
            : TextNormal));

        var filler = _model.Filler;
        _progressionLines.Add(new ApProgressLine(
            _strings.Format(
                ApProgressUiKeys.Filler,
                ("ep", filler.ExchangePoints),
                ("repair", filler.RepairKits),
                ("grant", filler.SessionExchangePoints),
                ("repairGrant", filler.SessionRepairKits)),
            filler.ExchangePoints > 0 || filler.RepairKits > 0 ? PendingColor : TextNormal));
    }

    private void BuildSharedLines()
    {
        _sharedLines.Clear();

        if (_model == null)
        {
            _sharedLines.Add(new ApProgressLine(
                ApUiTheme.Escape(_strings.Get("progress.source.waiting")),
                TextDim));
            return;
        }

        foreach (var section in _model.SharedSections)
        {
            var name = _strings.Get(SectionKey(section.Kind));
            _sharedLines.Add(new ApProgressLine(
                _strings.Format(
                    "progress.shared.summary",
                    ("name", ApUiTheme.Escape(name)),
                    ("checked", section.Checked),
                    ("total", section.Total),
                    ("pending", section.Pending)),
                TextHeader));

            if (section.Entries.Count == 0)
            {
                _sharedLines.Add(new ApProgressLine(
                    _strings.Format("progress.shared.empty", ("name", ApUiTheme.Escape(name))),
                    TextDim));
                continue;
            }

            foreach (var entry in section.Entries)
            {
                _sharedLines.Add(new ApProgressLine(
                    _strings.Format(
                        "progress.shared.row",
                        ("marker", ColoredMarker(entry.Status)),
                        ("name", ApUiTheme.Escape(entry.Name))),
                    entry.Status == ApProgressStatus.Checked ? CheckedColor
                    : entry.Status == ApProgressStatus.Pending ? PendingColor
                    : TextNormal));
            }
        }

    }

    private string GoalLine(ApGoalProgress goal)
    {
        var filter = goal.UsesAnyDifficultyFilter
            ? _strings.Format("progress.goal.filter.any", ("heat", goal.MinimumHeat))
            : _strings.Format(
                "progress.goal.filter.tier",
                ("tier", DifficultyName(goal.MinimumDifficulty)),
                ("heat", goal.MinimumHeat));
        var state = _strings.Get(
            goal.VictorySent ? "progress.goal.sent" : "progress.goal.pending");

        switch (goal.Condition)
        {
            case ApGoalCondition.SpecificCharacter:
                var name = string.IsNullOrEmpty(goal.SpecificActorName)
                    ? _strings.Get("progress.goal.specific.fallback")
                    : ApUiTheme.Escape(goal.SpecificActorName);
                return _strings.Format(
                    "progress.goal.specific",
                    ("name", name),
                    ("cleared", goal.Cleared),
                    ("required", goal.Required),
                    ("filter", filter),
                    ("state", state));

            case ApGoalCondition.TotalClears:
                return _strings.Format(
                    "progress.goal.total",
                    ("cleared", goal.Cleared),
                    ("required", goal.Required),
                    ("filter", filter),
                    ("state", state));

            default:
                return _strings.Format(
                    "progress.goal.distinct",
                    ("cleared", goal.Cleared),
                    ("required", goal.Required),
                    ("filter", filter),
                    ("state", state));
        }
    }

    private string DifficultyName(ApGoalDifficulty difficulty)
        => difficulty switch
        {
            ApGoalDifficulty.Normal => _strings.Get("progress.difficulty.normal"),
            ApGoalDifficulty.Advanced => _strings.Get("progress.difficulty.advanced"),
            ApGoalDifficulty.Extreme => _strings.Get("progress.difficulty.extreme"),
            _ => _strings.Get("progress.difficulty.any")
        };

    /// <summary>The #163 F2 row names the guaranteed tier, not the raw quality number.</summary>
    private string TacticRarityName(ApTacticRarityTier tier)
        => tier switch
        {
            ApTacticRarityTier.White => _strings.Get("progress.rarity.white"),
            ApTacticRarityTier.Blue => _strings.Get("progress.rarity.blue"),
            ApTacticRarityTier.Purple => _strings.Get("progress.rarity.purple"),
            _ => _strings.Get("progress.rarity.gold")
        };

    private string UnlockedDifficulties(ApDifficultyProgress difficulties)
    {
        var modes = new List<string>(3);
        if (difficulties.NormalUnlocked)
            modes.Add(_strings.Get("progress.difficulty.normal"));
        if (difficulties.AdvancedUnlocked)
            modes.Add(_strings.Get("progress.difficulty.advanced"));
        if (difficulties.ExtremeUnlocked)
            modes.Add(_strings.Get("progress.difficulty.extreme"));
        return string.Join(", ", modes);
    }

    private static string SectionKey(ApProgressKind kind)
        => kind switch
        {
            ApProgressKind.MindLevels => "progress.shared.mind_levels",
            ApProgressKind.MindCrystals => "progress.shared.mind_crystals",
            ApProgressKind.Tactics => "progress.shared.tactics",
            _ => "progress.shared.bosses"
        };

    private static string ClearKey(ApProgressStatus status)
        => status switch
        {
            ApProgressStatus.Checked => "progress.detail.clear.checked",
            ApProgressStatus.Pending => "progress.detail.clear.pending",
            _ => "progress.detail.clear.missing"
        };

    private static int CountStatus(IReadOnlyList<ApProgressEntry> rows, ApProgressStatus status)
    {
        var count = 0;
        foreach (var row in rows)
        {
            if (row.Status == status)
                count++;
        }

        return count;
    }

    private string Marker(ApProgressStatus? status)
        => status switch
        {
            ApProgressStatus.Checked => _strings.Get("progress.marker.checked"),
            ApProgressStatus.Pending => _strings.Get("progress.marker.pending"),
            _ => _strings.Get("progress.marker.missing")
        };

    private string ColoredMarker(ApProgressStatus status)
    {
        var color = status == ApProgressStatus.Checked ? CheckedColor
            : status == ApProgressStatus.Pending ? PendingColor
            : MissingColor;
        return Colorize(Marker(status), color);
    }

    /// <summary>
    /// Wraps <paramref name="value"/> in a TMP colour tag. The screen composes the
    /// marker separately so the row text can be escaped before the tag is added.
    /// </summary>
    private static string Colorize(string? value, Color color)
        => string.Format(
            "<color=#{0:X2}{1:X2}{2:X2}>{3}</color>",
            (int)(Mathf.Clamp01(color.r) * 255f),
            (int)(Mathf.Clamp01(color.g) * 255f),
            (int)(Mathf.Clamp01(color.b) * 255f),
            value ?? string.Empty);

    private void RenderLines(
        TextMeshProUGUI?[] labels,
        IReadOnlyList<ApProgressLine> lines,
        ref int scroll)
    {
        var max = Math.Max(0, lines.Count - labels.Length);
        if (scroll > max)
            scroll = max;
        if (scroll < 0)
            scroll = 0;

        for (var index = 0; index < labels.Length; index++)
        {
            var label = labels[index];
            if (label == null)
                continue;

            var row = scroll + index;
            if (row >= lines.Count)
            {
                label.text = string.Empty;
                continue;
            }

            label.color = lines[row].Color;
            label.text = lines[row].Text;
        }
    }

    private static string TabName(ApProgressTab tab)
        => tab switch
        {
            ApProgressTab.Characters => "Characters",
            ApProgressTab.Shared => "Shared",
            ApProgressTab.Bosses => "Bosses",
            _ => "Progression"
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
                "progress-reference-resolution",
                TimeSpan.FromSeconds(10),
                "UI",
                $"reference resolution unavailable: {exception.GetType().Name}: {exception.Message}");
        }
    }

    private void DisposeUi()
    {
        _title = null;
        _subtitle = null;
        _source = null;
        _legend = null;
        _footer = null;
        _leftRect = null;
        _rightRect = null;
        _sharedRect = null;

        for (var index = 0; index < ApProgressTabs.Count; index++)
        {
            _tabLabels[index] = null;
            _tabBackgrounds[index] = null;
            _tabRects[index] = null;
        }

        for (var index = 0; index < MaxActorRows; index++)
        {
            _actorLabels[index] = null;
            _actorBackgrounds[index] = null;
            _actorRects[index] = null;
        }

        for (var index = 0; index < DetailRows; index++)
            _detailLabels[index] = null;

        for (var index = 0; index < SharedRows; index++)
            _sharedLabels[index] = null;

        for (var index = 0; index < BossRows; index++)
            _bossLabels[index] = null;

        for (var index = 0; index < ProgressionRows; index++)
            _progressionLabels[index] = null;

        if (_root != null)
        {
            UnityEngine.Object.Destroy(_root);
            _root = null;
        }

        _panel = null;
        _leftPane = null;
        _rightPane = null;
        _sharedPane = null;
        _bossPane = null;
        _progressionPane = null;
        _canvas = null;
        _scaler = null;
        _raycaster = null;
        _theme?.Dispose();
        _theme = null;

        _model = null;
        _detailLines.Clear();
        _sharedLines.Clear();
        _bossLines.Clear();
        _progressionLines.Clear();
        _actorScroll = 0;
        _detailScroll = 0;
        _sharedScroll = 0;
        _bossScroll = 0;
        _progressionScroll = 0;
    }

    private readonly record struct ApProgressLine(string Text, Color Color);
}
