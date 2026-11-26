using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using BbEeArchipelagoMod.Runtime;

namespace BbEeArchipelagoMod.Data;

/// <summary>
/// Reads a data JSON file with the documented precedence: an override under
/// <c>BepInEx/config/BbEeArchipelagoMod/</c> wins; the embedded copy is the default.
/// This is the only embedded fallback in the mod (JS overrides are always external).
/// </summary>
public static class ApDataFiles
{
    public const string TrapsFile = "traps.json";
    public const string UiStringsFile = "ui_strings.json";
    public const string DlcFile = "dlc.json";

    public static string ReadText(string fileName)
    {
        if (TryReadOverride(fileName, out var text, out var path))
        {
            ApLog.Info("Data", $"loaded override {fileName} path={path} sha256={Hash(text)}");
            return text;
        }

        try
        {
            using var stream = OpenEmbedded(fileName);
            using var reader = new StreamReader(stream, Encoding.UTF8);
            text = reader.ReadToEnd();
            ApLog.Info("Data", $"loaded embedded {fileName} sha256={Hash(text)}");
            return text;
        }
        catch (Exception exception)
        {
            ApLog.Error("Data", $"missing embedded data file '{fileName}': {exception.Message}");
            throw;
        }
    }

    /// <summary>
    /// Reads both shipped data files once at startup. This proves the embedded
    /// resources made it into the assembly and that an override is readable.
    /// </summary>
    public static bool VerifyEmbedded()
    {
        var ok = true;
        foreach (var fileName in new[] { TrapsFile, UiStringsFile, DlcFile })
        {
            try
            {
                ReadText(fileName);
            }
            catch (Exception exception)
            {
                ok = false;
                ApLog.Exception("Data", $"data file '{fileName}' is unavailable", exception);
            }
        }

        if (ok)
            ApLog.Info("Data", "embedded data files verified");

        return ok;
    }

    public static bool TryReadOverride(string fileName, out string text, out string path)
    {
        text = string.Empty;
        path = ApPaths.ConfigFile(fileName);

        try
        {
            if (!File.Exists(path))
                return false;

            text = File.ReadAllText(path, Encoding.UTF8);
            return true;
        }
        catch (Exception exception)
        {
            ApLog.Exception("Data", $"failed to read override {path}; falling back to the embedded default", exception);
            return false;
        }
    }

    private static Stream OpenEmbedded(string fileName)
    {
        var assembly = typeof(ApDataFiles).Assembly;
        var resourceName = assembly.GetManifestResourceNames()
            .FirstOrDefault(name => name.EndsWith("." + fileName, StringComparison.OrdinalIgnoreCase));

        if (resourceName == null)
        {
            ApLog.Error("Data", $"embedded resource for '{fileName}' not found.");
            throw new FileNotFoundException($"Embedded resource not found: {fileName}", fileName);
        }

        return assembly.GetManifestResourceStream(resourceName)
            ?? throw new FileNotFoundException($"Embedded resource stream is null: {resourceName}", fileName);
    }

    private static string Hash(string text)
        => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text))).ToLowerInvariant();
}
