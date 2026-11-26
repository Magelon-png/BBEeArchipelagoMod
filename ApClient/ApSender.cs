using System;
using System.Collections.Concurrent;
using System.Threading;
using System.Threading.Tasks;
using Archipelago.MultiClient.Net;
using Archipelago.MultiClient.Net.Packets;
using BbEeArchipelagoMod.Runtime;

namespace BbEeArchipelagoMod.Client;

/// <summary>One bounded send request built on the Unity thread.</summary>
internal sealed class ApSendJob
{
    public ApSendJob(long generation, string kind, params ArchipelagoPacketBase[] packets)
    {
        Generation = generation;
        Kind = kind;
        Packets = packets ?? Array.Empty<ArchipelagoPacketBase>();
    }

    public long Generation { get; }
    public string Kind { get; }
    public ArchipelagoPacketBase[] Packets { get; }
}

/// <summary>
/// Dedicated sender worker (discovery 22 §4.4). The library's blocking send path
/// never completes on a closed socket, so every packet goes through
/// <c>SendPacketAsync</c> with an explicit timeout. A timeout reports failure to the
/// main thread, which discards the session and reconnects.
/// </summary>
internal sealed class ApSender : IDisposable
{
    private const int QueueCapacity = 256;

    private readonly BlockingCollection<ApSendJob> _jobs =
        new(new ConcurrentQueue<ApSendJob>(), QueueCapacity);

    private readonly ArchipelagoSession _session;
    private readonly long _generation;
    private readonly int _timeoutSeconds;
    private readonly Action<long, string> _onFailure;
    private readonly Thread _thread;
    private int _disposed;
    private long _sendingSinceTicks;

    public ApSender(
        ArchipelagoSession session,
        long generation,
        int timeoutSeconds,
        Action<long, string> onFailure)
    {
        _session = session ?? throw new ArgumentNullException(nameof(session));
        _generation = generation;
        _timeoutSeconds = Math.Max(1, timeoutSeconds);
        _onFailure = onFailure ?? throw new ArgumentNullException(nameof(onFailure));
        _thread = new Thread(Run)
        {
            IsBackground = true,
            Name = "AP-Sender-" + generation
        };
    }

    public void Start() => _thread.Start();

    /// <summary>
    /// Epoch ms when the current send started, or 0 when idle. The Unity pump reads
    /// this as a second line of defence: if the library's send task never completes and
    /// <see cref="Task.Wait(TimeSpan)"/> does not return in this runtime, the session is
    /// still invalidated instead of hanging the player forever.
    /// </summary>
    public long SendingSinceTicks => Interlocked.Read(ref _sendingSinceTicks);

    /// <summary>Never blocks the caller; a full queue drops the job and keeps state for a retry.</summary>
    public bool TryEnqueue(ApSendJob job)
    {
        if (job == null || Volatile.Read(ref _disposed) != 0)
            return false;

        try
        {
            return _jobs.TryAdd(job);
        }
        catch (InvalidOperationException)
        {
            return false;
        }
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
            return;

        try
        {
            _jobs.CompleteAdding();
        }
        catch
        {
            // Best effort only.
        }
    }

    private void Run()
    {
        try
        {
            foreach (var job in _jobs.GetConsumingEnumerable())
            {
                foreach (var packet in job.Packets)
                {
                    Task send;
                    try
                    {
                        send = _session.Socket.SendPacketAsync(packet);
                    }
                    catch (Exception exception)
                    {
                        Fail($"send setup failed ({Describe(job)}): {exception.GetType().Name}: {exception.Message}");
                        return;
                    }

                    bool completed;
                    Interlocked.Exchange(ref _sendingSinceTicks, Environment.TickCount64);
                    try
                    {
                        completed = send.Wait(TimeSpan.FromSeconds(_timeoutSeconds));
                    }
                    catch (AggregateException exception)
                    {
                        var inner = exception.GetBaseException();
                        Fail($"send failed ({Describe(job)}): {inner.GetType().Name}: {inner.Message}");
                        return;
                    }
                    finally
                    {
                        Interlocked.Exchange(ref _sendingSinceTicks, 0);
                    }

                    if (!completed)
                    {
                        Fail($"send timed out after {_timeoutSeconds}s ({Describe(job)})");
                        return;
                    }
                }

                ApLog.Packet(
                    $"sent {Describe(job)} generation={_generation} packets={job.Packets.Length}");
            }
        }
        catch (ObjectDisposedException)
        {
            // Normal shutdown.
        }
        catch (InvalidOperationException)
        {
            // Normal shutdown while the consuming enumerable was completing.
        }
        catch (Exception exception)
        {
            Fail($"sender loop failed: {exception.GetType().Name}: {exception.Message}");
        }
    }

    private void Fail(string reason)
    {
        try
        {
            _onFailure(_generation, reason);
        }
        catch (Exception exception)
        {
            ApLog.Exception("Client", "sender failure callback failed", exception);
        }
    }

    private static string Describe(ApSendJob job)
        => string.IsNullOrEmpty(job.Kind) ? "packet" : job.Kind;
}
