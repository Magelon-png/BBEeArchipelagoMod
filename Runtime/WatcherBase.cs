using System;
using System.Collections.Generic;

namespace BbEeArchipelagoMod.Runtime;

/// <summary>
/// Base for every game-state watcher (#70). It supplies the four pieces every feature
/// needs: a single install attempt, a baseline/adoption gate, a 1 Hz poll fallback and
/// a per-save dedupe set. Feature modules (#73 onwards) derive from it and keep their
/// game reads inside <see cref="OnPoll"/> or a JS wrapper.
/// </summary>
public abstract class WatcherBase
{
    private readonly HashSet<string> _claimed = new(StringComparer.Ordinal);
    private bool _installAttempted;
    private bool _installFailed;
    private double _nextPollAt;

    protected WatcherBase(string name, double pollIntervalSeconds = 1.0)
    {
        if (string.IsNullOrWhiteSpace(name))
            throw new ArgumentException("A watcher name is required.", nameof(name));

        Name = name;
        PollIntervalSeconds = pollIntervalSeconds <= 0 ? 1.0 : pollIntervalSeconds;
    }

    public string Name { get; }
    public double PollIntervalSeconds { get; }
    public bool IsInstalled => _installAttempted && !_installFailed;
    public bool InstallFailed => _installFailed;
    public bool HasBaseline { get; private set; }
    public int ClaimCount => _claimed.Count;

    /// <summary>
    /// slot_data location keys this watcher can check (#73). The connect-time drift
    /// report uses it to distinguish "no watcher yet" from real drift. An empty list is
    /// valid while a feature is still being built.
    /// </summary>
    public virtual IEnumerable<string> HandledLocationKeys => Array.Empty<string>();

    /// <summary>True while AP may mutate game state (mode, save, JS runtime).</summary>
    protected static bool IsSafeForApState => GameGate.IsSafeForApState;

    /// <summary>
    /// Runs <see cref="OnInstall"/> exactly once for this watcher instance. A failed
    /// install is recorded and not retried automatically; the owner can call
    /// <see cref="RetryInstall"/> after fixing the cause.
    /// </summary>
    public void Install()
    {
        if (_installAttempted && !_installFailed)
            return;

        _installAttempted = true;
        _installFailed = false;

        try
        {
            OnInstall();
            ApLog.Info("Watcher", $"{Name} installed");
        }
        catch (Exception exception)
        {
            _installFailed = true;
            ApLog.Exception("Watcher", $"{Name} install failed", exception);
        }
    }

    public void RetryInstall()
    {
        _installAttempted = false;
        _installFailed = false;
        Install();
    }

    /// <summary>Called once from <see cref="ApRuntimeHost.Update"/>.</summary>
    public void Tick(double nowSeconds)
    {
        if (!IsInstalled)
            return;

        if (nowSeconds < _nextPollAt)
            return;

        _nextPollAt = nowSeconds + PollIntervalSeconds;

        try
        {
            OnPoll();
        }
        catch (Exception exception)
        {
            ApLog.RateLimited(
                $"watcher-poll:{Name}",
                TimeSpan.FromSeconds(10),
                "Watcher",
                $"{Name} poll failed: {exception.GetType().Name}: {exception.Message}");
        }
    }

    /// <summary>
    /// Marks the first observation of a run/save as a baseline. Adoption callbacks run
    /// once; a later restore does not re-send historical checks.
    /// </summary>
    public void EstablishBaseline(Action? adopt = null)
    {
        if (HasBaseline)
            return;

        HasBaseline = true;
        try
        {
            adopt?.Invoke();
        }
        catch (Exception exception)
        {
            ApLog.Exception("Watcher", $"{Name} adoption failed", exception);
        }
    }

    public void ResetBaseline()
    {
        HasBaseline = false;
    }

    /// <summary>Dedupe hook. Returns true the first time a key is claimed.</summary>
    protected bool TryClaim(string key)
    {
        if (string.IsNullOrEmpty(key))
            return false;

        return _claimed.Add(key);
    }

    protected bool HasClaimed(string key) => !string.IsNullOrEmpty(key) && _claimed.Contains(key);

    protected void ReleaseClaim(string key) => _claimed.Remove(key);

    protected void ResetClaims() => _claimed.Clear();

    protected void Publish(ApEventType type, string message, string? key = null, string? json = null)
        => ApEventBus.Publish(type, $"watcher:{Name}", message, key, json);

    protected virtual void OnInstall()
    {
    }

    /// <summary>1 Hz fallback; called on the Unity thread.</summary>
    protected virtual void OnPoll()
    {
    }

    protected virtual void OnSaveLoadedCore(bool isNew)
    {
    }

    protected virtual void OnSaveUnloadedCore()
    {
    }

    internal void NotifySaveLoaded(bool isNew)
    {
        // A new save starts a new dedupe and baseline scope.
        ResetClaims();
        ResetBaseline();

        try
        {
            OnSaveLoadedCore(isNew);
        }
        catch (Exception exception)
        {
            ApLog.Exception("Watcher", $"{Name} save-loaded hook failed", exception);
        }
    }

    internal void NotifySaveUnloaded()
    {
        ResetClaims();
        ResetBaseline();

        try
        {
            OnSaveUnloadedCore();
        }
        catch (Exception exception)
        {
            ApLog.Exception("Watcher", $"{Name} save-unloaded hook failed", exception);
        }
    }
}

/// <summary>Process-wide registry driven by the runtime host.</summary>
public static class ApWatchers
{
    private static readonly object Sync = new();
    private static readonly List<WatcherBase> Items = new();

    public static int Count
    {
        get
        {
            lock (Sync)
                return Items.Count;
        }
    }

    /// <summary>Registers and installs a watcher once; a same-name replacement wins.</summary>
    public static void Register(WatcherBase watcher)
    {
        if (watcher == null)
            return;

        lock (Sync)
        {
            Items.RemoveAll(item => string.Equals(item.Name, watcher.Name, StringComparison.Ordinal));
            Items.Add(watcher);
        }

        watcher.Install();
    }

    public static bool Unregister(string name)
    {
        lock (Sync)
            return Items.RemoveAll(item => string.Equals(item.Name, name, StringComparison.Ordinal)) > 0;
    }

    public static void Tick(double nowSeconds)
    {
        WatcherBase[] snapshot;
        lock (Sync)
            snapshot = Items.ToArray();

        foreach (var watcher in snapshot)
            watcher.Tick(nowSeconds);
    }

    public static void OnSaveLoaded(bool isNew)
    {
        foreach (var watcher in Snapshot())
            watcher.NotifySaveLoaded(isNew);
    }

    public static void OnSaveUnloaded()
    {
        foreach (var watcher in Snapshot())
            watcher.NotifySaveUnloaded();
    }

    public static void Clear()
    {
        lock (Sync)
            Items.Clear();
    }

    /// <summary>Union of the location keys every registered watcher handles (#73).</summary>
    public static IReadOnlySet<string> HandledLocationKeys()
    {
        var keys = new HashSet<string>(StringComparer.Ordinal);

        foreach (var watcher in Snapshot())
        {
            try
            {
                foreach (var key in watcher.HandledLocationKeys)
                {
                    if (!string.IsNullOrEmpty(key))
                        keys.Add(key);
                }
            }
            catch (Exception exception)
            {
                ApLog.Exception("Watcher", $"{watcher.Name} HandledLocationKeys failed", exception);
            }
        }

        return keys;
    }

    private static WatcherBase[] Snapshot()
    {
        lock (Sync)
            return Items.ToArray();
    }
}
