using System;
using BbEeArchipelagoMod.Client;
using BbEeArchipelagoMod.Runtime;

namespace BbEeArchipelagoMod.Clear;

/// <summary>
/// Reports the Archipelago goal through the transport facade (#83). The production
/// implementation never touches the socket directly; <see cref="IApClient.SendGoalAchieved"/>
/// wraps <c>ArchipelagoSession.SetGoalAchieved()</c> and the bounded sender.
/// </summary>
public interface IVictoryReporter
{
    /// <summary>Queues one <c>ClientGoal</c> status update. False when it was not queued.</summary>
    bool ReportGoal();
}

/// <summary>Production reporter; one instance is owned by the clear watcher.</summary>
public sealed class ApVictoryReporter : IVictoryReporter
{
    private readonly Func<IApClient?> _clientProvider;

    public ApVictoryReporter(Func<IApClient?>? clientProvider = null)
    {
        _clientProvider = clientProvider ?? (() => ApClient.Current);
    }

    public bool ReportGoal()
    {
        try
        {
            var client = _clientProvider();
            return client != null && client.SendGoalAchieved();
        }
        catch (Exception exception)
        {
            ApLog.Exception("Clear", "victory report failed", exception);
            return false;
        }
    }
}
