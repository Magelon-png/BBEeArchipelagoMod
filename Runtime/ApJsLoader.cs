using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;

namespace BbEeArchipelagoMod.Runtime;

/// <summary>One external JS override read from the plugin's <c>js/</c> folder.</summary>
public sealed class ApJsFile
{
    public ApJsFile(string name, string fullPath, string text, string sha256, string? declaredVersion)
    {
        Name = name;
        FullPath = fullPath;
        Text = text;
        Sha256 = sha256;
        DeclaredVersion = declaredVersion;
    }

    /// <summary>Path relative to <c>js/</c>, using forward slashes.</summary>
    public string Name { get; }

    public string FullPath { get; }
    public string Text { get; }
    public string Sha256 { get; }
    public string? DeclaredVersion { get; }
    public int Length => Text.Length;

    public override string ToString()
        => $"{Name} ({Length} chars, sha256 {Sha256}, version {DeclaredVersion ?? "<none>"})";
}

/// <summary>
/// Loads the mod's game-override JavaScript from disk. JS is never embedded in the
/// C# assembly: the plugin folder must carry the <c>js/</c> files next to the DLL.
/// Data JSON is the only embedded fallback (see <see cref="Data.ApDataFiles"/>).
/// </summary>
public sealed class ApJsLoader : IDisposable
{
    private readonly Dictionary<string, ApJsFile> _files = new(StringComparer.OrdinalIgnoreCase);
    private bool _disposed;

    public ApJsLoader(string pluginDirectory)
    {
        Directory = Path.Combine(pluginDirectory ?? string.Empty, "js");
    }

    public string Directory { get; }

    public IReadOnlyDictionary<string, ApJsFile> Files => _files;

    public int Count => _files.Count;

    /// <summary>
    /// Re-scans <c>js/**/*.js</c>, caches the text and logs path, size, declared
    /// version and SHA-256. Call once at startup; a file edit is picked up on the
    /// next launch (there is no hot reload in V1).
    /// </summary>
    public void Refresh()
    {
        ThrowIfDisposed();
        _files.Clear();

        if (!System.IO.Directory.Exists(Directory))
        {
            ApLog.Warn("JS", $"external JS folder not found: {Directory}");
            return;
        }

        IEnumerable<string> paths;
        try
        {
            paths = System.IO.Directory.EnumerateFiles(Directory, "*.js", SearchOption.AllDirectories)
                .OrderBy(path => path, StringComparer.OrdinalIgnoreCase)
                .ToArray();
        }
        catch (Exception exception)
        {
            ApLog.Exception("JS", $"failed to enumerate {Directory}", exception);
            return;
        }

        foreach (var path in paths)
        {
            try
            {
                var text = File.ReadAllText(path, Encoding.UTF8);
                var relative = Path.GetRelativePath(Directory, path).Replace('\\', '/');
                var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text))).ToLowerInvariant();
                var file = new ApJsFile(relative, path, text, hash, ParseDeclaredVersion(text));

                _files[relative] = file;
                ApLog.Info(
                    "JS",
                    $"loaded {relative} path={path} bytes={Encoding.UTF8.GetByteCount(text)} " +
                    $"sha256={hash} version={file.DeclaredVersion ?? "<none>"}");
            }
            catch (Exception exception)
            {
                ApLog.Exception("JS", $"failed to read {path}", exception);
            }
        }

        ApLog.Info("JS", $"loaded {_files.Count} external script(s) from {Directory}");
    }

    public bool TryGet(string name, [NotNullWhen(true)] out ApJsFile? file)
    {
        ThrowIfDisposed();

        name = NormalizeName(name);
        if (_files.TryGetValue(name, out file))
            return true;

        // Allow consumers to ask for "bbee_runtime.js" even when the file lives in a
        // subfolder; the first match wins and duplicates are logged by Refresh().
        var match = _files.Values.FirstOrDefault(
            candidate => string.Equals(Path.GetFileName(candidate.Name), name, StringComparison.OrdinalIgnoreCase));

        file = match;
        return match != null;
    }

    /// <summary>
    /// Returns a required override or throws after logging a loud error. Use it for
    /// feature files whose absence would silently disable game behaviour.
    /// </summary>
    public ApJsFile Require(string name)
    {
        if (TryGet(name, out var file))
            return file;

        var path = Path.Combine(Directory, NormalizeName(name));
        ApLog.Error(
            "JS",
            $"required JS override '{name}' is missing ({path}). " +
            "Copy the complete js/ folder next to the plugin DLL; game overrides are never embedded in C#.");

        throw new FileNotFoundException($"Required Archipelago JS override not found: {path}", path);
    }

    public string ReadText(string name) => Require(name).Text;

    public void Dispose()
    {
        if (_disposed)
            return;

        _disposed = true;
        _files.Clear();
        ApLog.Info("JS", "loader disposed");
    }

    private static string NormalizeName(string name)
        => (name ?? string.Empty).Trim().Replace('\\', '/').TrimStart('/');

    private static string? ParseDeclaredVersion(string text)
    {
        using var reader = new StringReader(text);
        for (var index = 0; index < 12; index++)
        {
            var line = reader.ReadLine();
            if (line == null)
                break;

            const string marker = "@version";
            var markerIndex = line.IndexOf(marker, StringComparison.OrdinalIgnoreCase);
            if (markerIndex < 0)
                continue;

            var value = line[(markerIndex + marker.Length)..].Trim().TrimStart(':').Trim();
            return string.IsNullOrEmpty(value) ? null : value;
        }

        return null;
    }

    private void ThrowIfDisposed()
    {
        if (_disposed)
            throw new ObjectDisposedException(nameof(ApJsLoader));
    }
}
