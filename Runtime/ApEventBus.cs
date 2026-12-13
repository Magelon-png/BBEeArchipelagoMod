using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Threading;

namespace BbEeArchipelagoMod.Runtime;

/// <summary>
/// Event families consumed by the UI, the item applier and later feature modules.
/// The list is the #70 contract; <see cref="SaveLoaded"/>, <see cref="SaveUnloaded"/>
/// and <see cref="SceneChanged"/> are runtime extensions needed by the same pump.
/// </summary>
public enum ApEventType
{
    Connecting,
    Connected,
    Disconnected,
    ItemReceived,
    LocationChecked,
    TrapQueued,
    TrapApplied,
    TrapState,
    FillerState,
    DeathLink,
    Victory,
    Error,
    Adopted,
    Boss,
    BossRoute,
    Zone,
    Clear,
    SaveLoaded,
    SaveUnloaded,
    SceneChanged,
    PrintJson,
    HintsChanged
}

/// <summary>
/// One event on the mod's single ordered stream. <see cref="Json"/> is an opaque,
/// already-serialized payload; consumers own its schema. <see cref="Key"/> is the
/// optional dedupe/correlation key and <see cref="Source"/> names the producer
/// (for example <c>js</c>, <c>client</c>, <c>watcher:zones</c>).
/// </summary>
public sealed class ApEvent
{
    public ApEvent(
        ApEventType type,
        string source,
        string message,
        string? key = null,
        string? json = null)
    {
        Type = type;
        Source = string.IsNullOrEmpty(source) ? "runtime" : source;
        Message = message ?? string.Empty;
        Key = key ?? string.Empty;
        Json = json;
        TimestampUtc = DateTimeOffset.UtcNow;
        ThreadId = Environment.CurrentManagedThreadId;
    }

    public ApEventType Type { get; }
    public string Source { get; }
    public string Message { get; }
    public string Key { get; }
    public string? Json { get; }
    public DateTimeOffset TimestampUtc { get; }
    public int ThreadId { get; }

    public override string ToString()
        => $"{TimestampUtc:O} {Type} from={Source} key={(string.IsNullOrEmpty(Key) ? "-" : Key)} {Message}";
}

/// <summary>
/// Thread-safe producer queue and Unity-thread consumer. Producers (socket workers,
/// JS callbacks, watchers) only enqueue; <see cref="Drain"/> executes handlers on the
/// main thread with a per-frame budget. Nothing in this type touches UnityEngine, so
/// publishing from a background thread is safe.
/// </summary>
public static class ApEventBus
{
    private const int DefaultBudget = 64;

    private static readonly ConcurrentQueue<ApEvent> Queue = new();
    private static int _mainThreadId = -1;
    private static long _published;
    private static long _handled;
    private static long _dropped;
    private static bool _offThreadDrainReported;

    public static void Initialize()
    {
        _mainThreadId = Environment.CurrentManagedThreadId;
        Queue.Clear();
        _published = 0;
        _handled = 0;
        _dropped = 0;
        _offThreadDrainReported = false;
    }

    public static bool IsMainThread
        => _mainThreadId >= 0 && Environment.CurrentManagedThreadId == _mainThreadId;

    public static int PendingCount => Queue.Count;
    public static long PublishedCount => _published;
    public static long HandledCount => _handled;

    /// <summary>
    /// Enqueues one event. Safe from any thread. The queue is capped so a runaway
    /// producer cannot exhaust memory; overflow is reported as a dropped count.
    /// </summary>
    public static void Publish(ApEvent apEvent)
    {
        if (apEvent == null)
            return;

        if (Queue.Count >= 4096)
        {
            _dropped++;
            ApLog.RateLimited(
                "event-overflow",
                TimeSpan.FromSeconds(10),
                "Event",
                $"event queue overflow; dropped={_dropped} (last was {apEvent.Type} from {apEvent.Source})");
            return;
        }

        Queue.Enqueue(apEvent);
        _published++;
    }

    public static void Publish(
        ApEventType type,
        string source,
        string message,
        string? key = null,
        string? json = null)
        => Publish(new ApEvent(type, source, message, key, json));

    /// <summary>
    /// Drains up to <paramref name="budget"/> events on the Unity thread. A handler
    /// exception is logged and does not stop the batch.
    /// </summary>
    public static void Drain(Action<ApEvent> handler, int budget = DefaultBudget)
    {
        if (handler == null)
            return;

        if (!IsMainThread)
        {
            if (!_offThreadDrainReported)
            {
                _offThreadDrainReported = true;
                ApLog.Error(
                    "Event",
                    "Drain was called off the Unity thread; events are queued and will be " +
                    "delivered by the main-thread pump.");
            }

            return;
        }

        if (budget <= 0)
            budget = DefaultBudget;

        for (var index = 0; index < budget; index++)
        {
            if (!Queue.TryDequeue(out var apEvent))
                return;

            Interlocked.Increment(ref _handled);

            try
            {
                handler(apEvent);
            }
            catch (Exception exception)
            {
                ApLog.Exception("Event", $"handler failed for {apEvent}", exception);
            }
        }
    }

    public static void Shutdown()
    {
        Queue.Clear();
        _mainThreadId = -1;
        _offThreadDrainReported = false;
    }

    /// <summary>Snapshot for the diagnostics hotkey; never drains.</summary>
    public static IReadOnlyList<ApEvent> Peek(int max)
    {
        if (max <= 0)
            return Array.Empty<ApEvent>();

        var result = new List<ApEvent>(Math.Min(max, Queue.Count));
        foreach (var apEvent in Queue)
        {
            if (result.Count >= max)
                break;

            result.Add(apEvent);
        }

        return result;
    }
}
