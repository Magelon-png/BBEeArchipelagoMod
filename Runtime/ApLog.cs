using System;
using System.Collections.Concurrent;
using BepInEx.Logging;

namespace BbEeArchipelagoMod.Runtime;

/// <summary>
/// Small logging facade for the mod. Every line carries a category and the managed
/// thread id so support logs can tell the Unity/JS thread from a socket worker.
/// Secrets are never accepted by these helpers; use <see cref="MaskSecret"/> when a
/// value must be reported as a status only.
/// </summary>
public static class ApLog
{
    private const string Prefix = "[AP";
    private static readonly ConcurrentDictionary<string, long> LastRateLimited = new(StringComparer.Ordinal);
    private static ManualLogSource? _sink;

    public static bool VerbosePacketLog { get; set; }
    public static bool VerboseJsLog { get; set; }
    public static bool LogItemStream { get; set; }

    public static void Initialize(ManualLogSource sink)
    {
        _sink = sink ?? throw new ArgumentNullException(nameof(sink));
    }

    public static void Info(string category, string message) => Write(LogLevel.Info, category, message);

    public static void Warn(string category, string message) => Write(LogLevel.Warning, category, message);

    public static void Error(string category, string message) => Write(LogLevel.Error, category, message);

    public static void Debug(string category, string message) => Write(LogLevel.Debug, category, message);

    public static void Exception(string category, string message, Exception exception)
    {
        Error(category, $"{message}: {exception.GetType().Name}: {exception.Message}");
        Debug(category, exception.ToString());
    }

    /// <summary>Packet-level logging, enabled by <c>Diagnostics/VerbosePacketLog</c>.</summary>
    public static void Packet(string message)
    {
        if (VerbosePacketLog)
            Info("Packet", message);
    }

    /// <summary>JS-level logging, enabled by <c>Diagnostics/VerboseJsLog</c>.</summary>
    public static void Js(string message)
    {
        if (VerboseJsLog)
            Info("JS", message);
    }

    /// <summary>Ordered item-stream logging, enabled by <c>Diagnostics/LogItemStream</c>.</summary>
    public static void ItemStream(string message)
    {
        if (LogItemStream)
            Info("Item", message);
    }

    /// <summary>
    /// Logs at most once per interval for the same key. Use it for per-frame or
    /// packet-burst conditions instead of flooding LogOutput.log.
    /// </summary>
    public static void RateLimited(string key, TimeSpan interval, string category, string message)
    {
        var now = Environment.TickCount64;
        var intervalMs = (long)Math.Max(0, interval.TotalMilliseconds);

        if (LastRateLimited.TryGetValue(key, out var last) && now - last < intervalMs)
            return;

        LastRateLimited[key] = now;
        Info(category, message);
    }

    /// <summary>Reports whether a secret is configured without revealing it.</summary>
    public static string MaskSecret(string? value)
        => string.IsNullOrEmpty(value) ? "<unset>" : "<set>";

    /// <summary>Masks a value while keeping a short, non-sensitive prefix for diagnostics.</summary>
    public static string MaskValue(string? value, int visiblePrefix = 2)
    {
        if (string.IsNullOrEmpty(value))
            return "<unset>";

        if (value.Length <= visiblePrefix)
            return new string('*', value.Length);

        return value[..visiblePrefix] + new string('*', value.Length - visiblePrefix);
    }

    private static void Write(LogLevel level, string category, string message)
    {
        var sink = _sink;
        if (sink == null)
            return;

        var line = $"{Prefix}:{category}] [T{Environment.CurrentManagedThreadId}] {message}";

        switch (level)
        {
            case LogLevel.Error:
                sink.LogError(line);
                break;
            case LogLevel.Warning:
                sink.LogWarning(line);
                break;
            case LogLevel.Debug:
                sink.LogDebug(line);
                break;
            default:
                sink.LogInfo(line);
                break;
        }
    }
}
