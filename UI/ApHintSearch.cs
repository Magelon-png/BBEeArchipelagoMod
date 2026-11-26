using System;
using System.Collections.Generic;
using BbEeArchipelagoMod.Client;

namespace BbEeArchipelagoMod.UI;

/// <summary>
/// UI-string keys and colours for the hint statuses (#102). Kept next to the pure
/// search so the label mapping is unit-tested without UnityEngine.
/// </summary>
public static class ApHintLabels
{
    public static string TextKey(ApHintStatus status, bool found)
    {
        if (found)
            return "hint.status.found";

        return status switch
        {
            ApHintStatus.Priority => "hint.status.priority",
            ApHintStatus.Avoid => "hint.status.avoid",
            ApHintStatus.NoPriority => "hint.status.no_priority",
            ApHintStatus.Found => "hint.status.found",
            _ => "hint.status.not_found"
        };
    }

    public static string Accent(ApHintStatus status, bool found)
        => found || status == ApHintStatus.Found
            ? "#6BE08A"
            : status switch
            {
                ApHintStatus.Priority => "#FFD75E",
                ApHintStatus.Avoid => "#FF6B6B",
                _ => "#9AA3B2"
            };
}

/// <summary>
/// Case-insensitive autocompletion over the seed's AP item names (#102). Pure C#:
/// the field lives in the panel, the model is unit-tested. There is no scouting and
/// no name guess: the candidates are exactly <c>slot_data.item_keys</c> keys.
/// </summary>
public sealed class ApHintSearch
{
    public const int MaxProposals = 5;

    private readonly List<string> _candidates = new();
    private readonly List<string> _proposals = new();

    public string Query { get; private set; } = string.Empty;

    public int Selection { get; private set; }

    public IReadOnlyList<string> Proposals => _proposals;

    public int CandidateCount => _candidates.Count;

    public bool HasProposals => _proposals.Count > 0;

    public string? Selected
        => _proposals.Count == 0
            ? null
            : _proposals[Math.Clamp(Selection, 0, _proposals.Count - 1)];

    /// <summary>Replaces the candidate names (deduplicated, ordinal-ignore-case sorted).</summary>
    public void SetCandidates(IEnumerable<string>? names)
    {
        _candidates.Clear();
        if (names != null)
        {
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var name in names)
            {
                var value = (name ?? string.Empty).Trim();
                if (value.Length == 0 || !seen.Add(value))
                    continue;

                _candidates.Add(value);
            }
        }

        _candidates.Sort(StringComparer.OrdinalIgnoreCase);
        Rebuild();
    }

    /// <summary>Sets the query, resets the selection and recomputes the five proposals.</summary>
    public void SetQuery(string? query)
    {
        var next = (query ?? string.Empty).Replace("\r", string.Empty).Replace("\n", string.Empty);
        if (string.Equals(Query, next, StringComparison.Ordinal))
            return;

        Query = next;
        Selection = 0;
        Rebuild();
    }

    /// <summary>Moves the selection by <paramref name="delta"/>, clamped to the proposals.</summary>
    public void Move(int delta)
    {
        if (_proposals.Count == 0)
        {
            Selection = 0;
            return;
        }

        Selection = Math.Clamp(Selection + delta, 0, _proposals.Count - 1);
    }

    /// <summary>Clears the query, the proposals and the selection.</summary>
    public void Clear()
    {
        Query = string.Empty;
        Selection = 0;
        _proposals.Clear();
    }

    private void Rebuild()
    {
        _proposals.Clear();
        Selection = 0;

        var query = Query.Trim();
        if (query.Length == 0)
            return;

        foreach (var candidate in _candidates)
        {
            if (candidate.IndexOf(query, StringComparison.OrdinalIgnoreCase) < 0)
                continue;

            _proposals.Add(candidate);
            if (_proposals.Count >= MaxProposals)
                break;
        }
    }
}
