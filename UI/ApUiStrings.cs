using System;
using System.Collections.Generic;
using System.Text.Json;
using BbEeArchipelagoMod.Data;
using BbEeArchipelagoMod.Runtime;

namespace BbEeArchipelagoMod.UI;

/// <summary>
/// English-only string table for the mod UI (#88). The table is the embedded
/// <c>Data/ui_strings.json</c> with the documented config override precedence; the
/// mod deliberately has no language switcher and never reads the game language for
/// its own text. Game-provided names still come from the game's localization.
/// </summary>
public sealed class ApUiStrings
{
    private readonly Dictionary<string, string> _values;
    private readonly HashSet<string> _missing = new(StringComparer.Ordinal);

    private ApUiStrings(Dictionary<string, string> values)
    {
        _values = values;
    }

    /// <summary>Loads the single <c>en</c> table. A malformed file falls back to keys.</summary>
    public static ApUiStrings Load()
    {
        var values = new Dictionary<string, string>(StringComparer.Ordinal);

        try
        {
            var text = ApDataFiles.ReadText(ApDataFiles.UiStringsFile);
            using var document = JsonDocument.Parse(text);
            var root = document.RootElement;

            if (root.TryGetProperty("strings", out var strings)
                && strings.ValueKind == JsonValueKind.Object
                && strings.TryGetProperty("en", out var english)
                && english.ValueKind == JsonValueKind.Object)
            {
                foreach (var property in english.EnumerateObject())
                {
                    if (property.Value.ValueKind == JsonValueKind.String)
                        values[property.Name] = property.Value.GetString() ?? string.Empty;
                }
            }
            else
            {
                ApLog.Error("UI", "ui_strings.json has no strings.en table; falling back to keys.");
            }
        }
        catch (Exception exception)
        {
            ApLog.Exception("UI", "failed to load ui_strings.json; falling back to keys", exception);
        }

        ApLog.Info("UI", $"ui strings loaded count={values.Count} language=en");
        return new ApUiStrings(values);
    }

    /// <summary>Returns a string, or the key itself when it is missing.</summary>
    public string Get(string key)
    {
        if (string.IsNullOrEmpty(key))
            return string.Empty;

        if (_values.TryGetValue(key, out var value))
            return value;

        if (_missing.Add(key))
            ApLog.Warn("UI", $"missing UI string '{key}'");

        return key;
    }

    /// <summary>Replaces <c>{name}</c> placeholders. Unknown placeholders are left intact.</summary>
    public string Format(string key, params (string Name, object? Value)[] args)
    {
        var text = Get(key);
        if (args == null || args.Length == 0)
            return text;

        foreach (var (name, value) in args)
            text = text.Replace("{" + name + "}", value?.ToString() ?? string.Empty, StringComparison.Ordinal);

        return text;
    }
}
