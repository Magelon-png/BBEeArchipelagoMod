using System;
using Il2CppInterop.Runtime;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace BbEeArchipelagoMod.UI;

/// <summary>
/// Runtime uGUI construction helpers for the display-only Archipelago overlay (#88).
/// The validated POC pattern is preserved: a root Screen Space - Overlay canvas, TMP
/// with the game's default font, and a real 1x1 sprite/material on every runtime
/// <see cref="Image"/> (a null-sprite Image renders nothing in this build).
/// </summary>
public sealed class ApUiTheme : IDisposable
{
    private Texture2D? _whiteTexture;
    private Sprite? _whiteSprite;
    private bool _disposed;

    public ApUiTheme()
    {
        _whiteTexture = new Texture2D(1, 1, TextureFormat.RGBA32, false);
        _whiteTexture.SetPixel(0, 0, Color.white);
        _whiteTexture.Apply();
        _whiteTexture.hideFlags = HideFlags.HideAndDontSave;

        _whiteSprite = Sprite.Create(
            _whiteTexture,
            new Rect(0, 0, 1, 1),
            new Vector2(0.5f, 0.5f),
            1f);
        _whiteSprite.hideFlags = HideFlags.HideAndDontSave;

        Material = ResolveGameMaterial();
    }

    public Sprite? WhiteSprite => _whiteSprite;

    /// <summary>A game UI material when one can be found; the white sprite alone is enough.</summary>
    public Material? Material { get; }

    public GameObject CreateRoot(string name)
    {
        var root = new GameObject(name, RectTransformTypes());
        UnityEngine.Object.DontDestroyOnLoad(root);
        return root;
    }

    public GameObject CreateUi(string name, Transform? parent)
    {
        var go = new GameObject(name, RectTransformTypes());
        go.AddComponent<CanvasRenderer>();
        if (parent != null)
            go.transform.SetParent(parent, false);
        return go;
    }

    public Image AddImage(GameObject go, Color color)
    {
        var image = go.AddComponent<Image>();
        image.sprite = _whiteSprite;
        image.type = Image.Type.Simple;
        image.preserveAspect = false;
        image.raycastTarget = false;
        if (Material != null)
            image.material = Material;
        image.color = color;
        return image;
    }

    public TextMeshProUGUI AddText(
        GameObject go,
        float fontSize,
        TextAlignmentOptions alignment,
        bool wrap = false,
        TextOverflowModes overflow = TextOverflowModes.Ellipsis,
        float lineSpacing = 0f)
    {
        var text = go.AddComponent<TextMeshProUGUI>();
        text.font = TMP_Settings.defaultFontAsset;
        text.fontSize = fontSize;
        text.color = Color.white;
        text.alignment = alignment;
        text.raycastTarget = false;
        text.enableWordWrapping = wrap;
        text.overflowMode = overflow;
        text.lineSpacing = lineSpacing;
        text.text = string.Empty;
        return text;
    }

    public static void SetRect(
        RectTransform rect,
        Vector2 anchorMin,
        Vector2 anchorMax,
        Vector2 pivot,
        Vector2 anchoredPosition,
        Vector2 size)
    {
        rect.anchorMin = anchorMin;
        rect.anchorMax = anchorMax;
        rect.pivot = pivot;
        rect.anchoredPosition = anchoredPosition;
        rect.sizeDelta = size;
    }

    public static void Stretch(RectTransform rect, float left, float bottom, float right, float top)
    {
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.pivot = new Vector2(0.5f, 0.5f);
        rect.offsetMin = new Vector2(left, bottom);
        rect.offsetMax = new Vector2(-right, -top);
    }

    /// <summary>Escapes TMP rich-text delimiters and flattens line breaks in game text.</summary>
    public static string Escape(string? value) => EscapeCore(value, keepLineBreaks: false);

    /// <summary>Escapes TMP rich-text delimiters but preserves <c>\n</c> (login errors).</summary>
    public static string EscapeMultiline(string? value) => EscapeCore(value, keepLineBreaks: true);

    private static string EscapeCore(string? value, bool keepLineBreaks)
    {
        if (string.IsNullOrEmpty(value))
            return string.Empty;

        return value
            .Replace("<", "\u2039", StringComparison.Ordinal)
            .Replace(">", "\u203A", StringComparison.Ordinal)
            .Replace("\r", " ", StringComparison.Ordinal)
            .Replace("\n", keepLineBreaks ? "\n" : " ", StringComparison.Ordinal);
    }

    public static string Truncate(string? value, int max)
    {
        if (string.IsNullOrEmpty(value))
            return string.Empty;

        if (value.Length <= max)
            return value;

        return value[..Math.Max(0, max - 3)] + "...";
    }

    private static Il2CppReferenceArray<Il2CppSystem.Type> RectTransformTypes()
    {
        var types = new Il2CppReferenceArray<Il2CppSystem.Type>(1);
        types[0] = Il2CppType.Of<RectTransform>();
        return types;
    }

    private static Material? ResolveGameMaterial()
    {
        try
        {
            var window = NOAH.UI.UIManager.Instance?.FindWindow("InputLock");
            if (window == null)
                return null;

            var image = window.GetComponent<Image>();
            return image != null ? image.material : null;
        }
        catch
        {
            return null;
        }
    }

    public void Dispose()
    {
        if (_disposed)
            return;

        _disposed = true;

        if (_whiteSprite != null)
        {
            UnityEngine.Object.Destroy(_whiteSprite);
            _whiteSprite = null;
        }

        if (_whiteTexture != null)
        {
            UnityEngine.Object.Destroy(_whiteTexture);
            _whiteTexture = null;
        }
    }
}
