using System;

namespace BbEeArchipelagoMod.Potential;

/// <summary>
/// The <c>potential_handling</c> values (#138). The option is logic-neutral: it only
/// decides whether a received Potential line is offered during a Mind Training session
/// (<c>add_to_pool</c>, the #76 behaviour) or granted as soon as the character owns the
/// line (<c>auto_grant</c>).
/// </summary>
public static class ApPotentialMode
{
    /// <summary>Today's #76 behaviour: a received line can be offered.</summary>
    public const string AddToPool = "add_to_pool";

    /// <summary>Grant every received line instead of offering it.</summary>
    public const string AutoGrant = "auto_grant";

    public static bool IsKnown(string? mode)
        => string.Equals(mode, AddToPool, StringComparison.Ordinal)
           || string.Equals(mode, AutoGrant, StringComparison.Ordinal);

    public static bool IsAutoGrant(string? mode)
        => string.Equals(mode, AutoGrant, StringComparison.Ordinal);

    /// <summary>
    /// Missing means <c>add_to_pool</c>: a 1.3.x seed predates the option and must never
    /// inherit the 1.4 new-seed default. An unknown value is returned unchanged so the
    /// ledger/option validators can reject it instead of silently downgrading it.
    /// </summary>
    public static string Normalize(string? mode)
        => string.IsNullOrWhiteSpace(mode) ? AddToPool : mode!;
}
