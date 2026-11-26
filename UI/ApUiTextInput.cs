using System;
using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace BbEeArchipelagoMod.UI;

/// <summary>
/// Reusable single-line manual text input (#102/#103), extracted from the validated
/// #14/#89 recipe: a 1x1 sprite <see cref="Image"/> plus TMP text, <c>UnityEngine.Input</c>
/// editing, a drawn caret and no <c>TMP_InputField</c>. Keyboard and mouse only: no
/// gamepad text entry and no IME in V1. The caller owns the modal/input isolation.
/// </summary>
public sealed class ApUiTextInput : IDisposable
{
    private static readonly Color NormalField = new(0.10f, 0.11f, 0.15f, 0.98f);
    private static readonly Color FocusedField = new(0.18f, 0.25f, 0.34f, 0.99f);
    private static readonly Color NormalText = new(0.93f, 0.94f, 0.96f, 1f);
    private static readonly Color PlaceholderText = new(0.58f, 0.62f, 0.68f, 1f);

    private const int MaxVisibleCharacters = 96;

    private readonly ApUiTheme _theme;
    private readonly StringBuilder _builder = new();

    private GameObject? _root;
    private Image? _background;
    private TextMeshProUGUI? _label;

    private string _value = string.Empty;
    private int _caret;
    private bool _focused;
    private bool _disposed;

    public ApUiTextInput(
        ApUiTheme theme,
        Transform parent,
        string name,
        int maxLength = 255,
        float fontSize = 17f)
    {
        _theme = theme ?? throw new ArgumentNullException(nameof(theme));
        MaxLength = Math.Clamp(maxLength, 1, 4096);
        FontSize = fontSize;

        _root = _theme.CreateUi(name, parent);
        _background = _theme.AddImage(_root, NormalField);
        _background.raycastTarget = true;

        var textGo = _theme.CreateUi(name + "Text", _root.transform);
        _label = _theme.AddText(
            textGo,
            fontSize,
            TextAlignmentOptions.MidlineLeft,
            wrap: false,
            overflow: TextOverflowModes.Ellipsis);
        ApUiTheme.Stretch(textGo.GetComponent<RectTransform>(), 12f, 4f, 12f, 4f);

        Placeholder = string.Empty;
        Refresh();
    }

    public RectTransform Rect => _root!.GetComponent<RectTransform>();
    public GameObject? Root => _root;
    public string Value => _value;
    public int MaxLength { get; }
    public float FontSize { get; }
    public bool Focused => _focused;
    public string Placeholder { get; set; } = string.Empty;

    /// <summary>Places the field against the top edge of its parent; x is centred.</summary>
    public void SetAnchoredTop(float topY, float width, float height)
    {
        if (_root == null)
            return;

        ApUiTheme.SetRect(
            _root.GetComponent<RectTransform>(),
            new Vector2(0.5f, 1f),
            new Vector2(0.5f, 1f),
            new Vector2(0.5f, 1f),
            new Vector2(0f, topY),
            new Vector2(width, height));
    }

    public void SetActive(bool active)
    {
        if (_root != null && _root.activeSelf != active)
            _root.SetActive(active);
    }

    public void SetValue(string? value)
    {
        _value = Sanitize(value);
        _caret = _value.Length;
        Refresh();
    }

    public void Focus()
    {
        if (_focused)
            return;

        _focused = true;
        _caret = _value.Length;
        Refresh();
    }

    public void Blur()
    {
        if (!_focused)
            return;

        _focused = false;
        Refresh();
    }

    public bool ContainsScreenPoint(Vector2 screenPoint)
    {
        if (_root == null || !_root.activeInHierarchy)
            return false;

        try
        {
            return RectTransformUtility.RectangleContainsScreenPoint(Rect, screenPoint, null);
        }
        catch
        {
            return false;
        }
    }

    /// <summary>
    /// Processes editing keys while focused: Backspace/Delete, Left/Right, Home/End and
    /// printable characters. Enter/Escape/Up/Down/Tab are handled by the panel.
    /// Returns true when the text changed.
    /// </summary>
    public bool HandleEditing()
    {
        if (!_focused || _disposed)
            return false;

        var changed = false;

        if (Input.GetKeyDown(KeyCode.Backspace) && _caret > 0)
        {
            _value = _value.Remove(_caret - 1, 1);
            _caret--;
            changed = true;
        }
        else if (Input.GetKeyDown(KeyCode.Delete) && _caret < _value.Length)
        {
            _value = _value.Remove(_caret, 1);
            changed = true;
        }
        else if (Input.GetKeyDown(KeyCode.LeftArrow))
        {
            _caret = Math.Max(0, _caret - 1);
        }
        else if (Input.GetKeyDown(KeyCode.RightArrow))
        {
            _caret = Math.Min(_value.Length, _caret + 1);
        }
        else if (Input.GetKeyDown(KeyCode.Home))
        {
            _caret = 0;
        }
        else if (Input.GetKeyDown(KeyCode.End))
        {
            _caret = _value.Length;
        }

        foreach (var character in Input.inputString)
        {
            if (char.IsControl(character))
                continue;

            if (_value.Length >= MaxLength)
                break;

            _value = _value.Insert(_caret, character.ToString());
            _caret++;
            changed = true;
        }

        _caret = Math.Clamp(_caret, 0, _value.Length);

        if (changed)
            Refresh();

        return changed;
    }

    public void Refresh()
    {
        if (_background != null)
            _background.color = _focused ? FocusedField : NormalField;

        if (_label == null)
            return;

        if (_value.Length == 0 && !_focused)
        {
            _label.color = PlaceholderText;
            _label.text = ApUiTheme.Escape(Placeholder);
            return;
        }

        _label.color = NormalText;

        var display = _value;
        var caret = _caret;

        if (_focused)
        {
            display = display.Insert(Math.Clamp(_caret, 0, display.Length), "|");
            caret = Math.Clamp(_caret, 0, _value.Length);
            if (_value.Length > MaxVisibleCharacters)
            {
                var keepFrom = Math.Max(0, caret - MaxVisibleCharacters + 8);
                if (keepFrom > 0)
                    display = display[keepFrom..];
            }
        }

        _builder.Clear();
        if (string.IsNullOrEmpty(display) && _focused)
        {
            _builder.Append('|');
        }
        else
        {
            _builder.Append(ApUiTheme.Escape(display));
        }

        _label.text = _builder.ToString();
    }

    private string Sanitize(string? value)
    {
        if (string.IsNullOrEmpty(value))
            return string.Empty;

        var builder = new StringBuilder(Math.Min(value.Length, MaxLength));
        foreach (var character in value)
        {
            if (char.IsControl(character))
                continue;

            builder.Append(character);
            if (builder.Length >= MaxLength)
                break;
        }

        return builder.ToString();
    }

    public void Dispose()
    {
        if (_disposed)
            return;

        _disposed = true;
        _focused = false;
        _label = null;
        _background = null;

        if (_root != null)
        {
            UnityEngine.Object.Destroy(_root);
            _root = null;
        }
    }
}
