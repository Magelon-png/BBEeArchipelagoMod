using System;
using BbEeArchipelagoMod.Client;

namespace BbEeArchipelagoMod.DeathLink;

/// <summary>The answer for one incoming DeathLink bounce (V1, discovery 12 §6.4).</summary>
public enum ApDeathLinkIncomingDecision
{
    /// <summary>Forward the link to the JS apply path.</summary>
    Deliver,
    Disabled,
    NotConnected,
    InvalidSource,
    Self,
    Unsafe
}

/// <summary>
/// Pure rules for V1 DeathLink (#85). The client owns the wire and the slot gate; this
/// class decides whether a received bounce may be applied and renders the outgoing cause.
/// The game state matrix (live fight vs rest/reward/boss show) lives in
/// <c>js/bbee_deathlink.js</c> because only JavaScript can read the live run.
/// </summary>
public static class ApDeathLinkPolicy
{
    /// <summary>DeathLink is server-driven: the world's <c>death_link</c> option is authoritative.</summary>
    public static bool IsEnabled(bool connected, bool deathLink)
        => connected && deathLink;

    /// <summary>DeathLink is server-driven: the world's <c>death_link</c> option is authoritative.</summary>
    public static bool IsEnabled(bool connected, ApSlotData? slotData)
        => IsEnabled(connected, slotData?.DeathLink == true);

    /// <summary>
    /// The library/server broadcasts a bounce back to the sender. DeathLink is not a
    /// check: an own-source bounce must never reach the apply path or the UI.
    /// </summary>
    public static bool IsSelfSource(string? source, string? selfName)
        => !string.IsNullOrWhiteSpace(source)
           && !string.IsNullOrWhiteSpace(selfName)
           && string.Equals(source.Trim(), selfName.Trim(), StringComparison.OrdinalIgnoreCase);

    /// <summary>Per-run dedupe key. A DeathLink is sent at most once per run.</summary>
    public static string SendKey(int runSeq)
        => runSeq > 0 ? "deathlink:run:" + runSeq : string.Empty;

    /// <summary>
    /// Arm signature. The AP generation is part of the signature so a reconnect re-arms
    /// the module and drops any local death that was not sent before the disconnect.
    /// </summary>
    public static string PlanSignature(bool enabled, long generation)
        => enabled ? "enabled:" + generation : "disabled";

    /// <summary>A local death captured under an older session must not be sent on reconnect.</summary>
    public static bool IsCurrentGeneration(long sessionGeneration, long armedGeneration)
        => sessionGeneration > 0 && sessionGeneration == armedGeneration;

    /// <summary>True when one outgoing local death may be sent now.</summary>
    public static bool CanSend(
        bool enabled,
        bool connected,
        bool safe,
        long sessionGeneration,
        long armedGeneration,
        int runSeq,
        bool runFinished,
        bool alreadyClaimed)
        => enabled
           && connected
           && safe
           && IsCurrentGeneration(sessionGeneration, armedGeneration)
           && runSeq > 0
           && !runFinished
           && !alreadyClaimed;

    /// <summary>Decides whether a received bounce is forwarded to the JS apply path.</summary>
    public static ApDeathLinkIncomingDecision EvaluateIncoming(
        bool enabled,
        bool connected,
        bool safe,
        string? source,
        string? selfName)
    {
        if (!enabled)
            return ApDeathLinkIncomingDecision.Disabled;

        if (!connected)
            return ApDeathLinkIncomingDecision.NotConnected;

        if (string.IsNullOrWhiteSpace(source))
            return ApDeathLinkIncomingDecision.InvalidSource;

        if (IsSelfSource(source, selfName))
            return ApDeathLinkIncomingDecision.Self;

        if (!safe)
            return ApDeathLinkIncomingDecision.Unsafe;

        return ApDeathLinkIncomingDecision.Deliver;
    }

    /// <summary>
    /// Full sentence for other games' clients (discovery 12 §6.5). It never contains the
    /// raw incoming cause: the local cause is the sender's own description of their death.
    /// </summary>
    public static string BuildCause(string? slotName, int phase, int dungeonMode)
    {
        var who = string.IsNullOrWhiteSpace(slotName) ? "A player" : slotName.Trim();
        var depth = phase is >= 1 and <= 6 ? $" at depth {phase}" : string.Empty;
        var modeName = ModeName(dungeonMode);
        var suffix = modeName.Length == 0 ? string.Empty : $" on {modeName}";
        return $"{who} died in a Mind Training session{depth}{suffix}";
    }

    /// <summary>
    /// User-facing difficulty name for a <see cref="DungeonMode"/> value; internal
    /// <c>Master</c>/<c>Expert</c> never leak.
    /// </summary>
    public static string ModeName(int dungeonMode)
        => dungeonMode switch
        {
            DungeonMode.Normal => "Normal",
            DungeonMode.Advanced => "Advanced",
            DungeonMode.Extreme => "Extreme",
            _ => string.Empty
        };
}
