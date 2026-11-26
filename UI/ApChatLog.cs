using System;
using System.Collections.Generic;
using System.Globalization;

namespace BbEeArchipelagoMod.UI;

/// <summary>Kind of one chat transcript line (#103).</summary>
public enum ApChatEntryKind
{
    Chat,
    ServerChat,
    CommandResult,
    System,
    Local,
    Error
}

/// <summary>Delivery state of a local line; a failed <c>Say</c> is shown as not sent.</summary>
public enum ApChatDelivery
{
    None,
    Sent,
    Failed
}

/// <summary>One immutable chat transcript line. Pure data, no UnityEngine types.</summary>
public sealed class ApChatEntry
{
    public ApChatEntry(
        string time,
        ApChatEntryKind kind,
        string sender,
        string text,
        bool own = false,
        string color = "",
        ApChatDelivery delivery = ApChatDelivery.None)
    {
        Time = time ?? string.Empty;
        Kind = kind;
        Sender = sender ?? string.Empty;
        Text = text ?? string.Empty;
        Own = own;
        Color = color ?? string.Empty;
        Delivery = delivery;
    }

    public string Time { get; }
    public ApChatEntryKind Kind { get; }
    public string Sender { get; }
    public string Text { get; }
    public bool Own { get; }
    public string Color { get; }
    public ApChatDelivery Delivery { get; }
}

/// <summary>
/// The chat transcript and its scroll/follow/echo state (#103). Pure C# so the ring
/// buffer, the follow rule and the 5 s own-echo dedupe are unit-tested. The panel owns
/// no history of its own: closing it does not clear the transcript.
/// </summary>
public sealed class ApChatLog
{
    public const int DefaultMaxLines = 200;
    public const int MinMaxLines = 50;
    public const int MaxMaxLines = 1000;
    public const double EchoWindowSeconds = 5.0;

    private readonly List<ApChatEntry> _entries = new();
    private readonly List<(string Text, double At)> _localLines = new();

    private int _maxLines;

    public ApChatLog(int maxLines = DefaultMaxLines)
    {
        _maxLines = Math.Clamp(maxLines, MinMaxLines, MaxMaxLines);
    }

    public int MaxLines => _maxLines;
    public int Count => _entries.Count;
    public int Version { get; private set; }

    /// <summary>True while the view follows the newest line.</summary>
    public bool Follow { get; private set; } = true;

    /// <summary>How many lines the view is scrolled back from the newest line.</summary>
    public int Offset { get; private set; }

    public bool HasNewMessagesBelow => Offset > 0;

    public void SetMaxLines(int maxLines)
    {
        var desired = Math.Clamp(maxLines, MinMaxLines, MaxMaxLines);
        if (desired == _maxLines)
            return;

        _maxLines = desired;
        Trim();
        Version++;
    }

    public void Add(ApChatEntry entry)
    {
        if (entry == null)
            return;

        _entries.Add(entry);

        if (Follow)
        {
            Offset = 0;
        }
        else
        {
            // Keep the viewed lines stable while new lines arrive below.
            Offset = Math.Min(Math.Max(0, _entries.Count - 1), Offset + 1);
        }

        Trim();
        Version++;
    }

    /// <summary>Remembers a line the player sent so the server's own echo can be dropped.</summary>
    public void RecordLocal(string text, double now)
    {
        var value = text ?? string.Empty;
        if (value.Length > 0)
            _localLines.Add((value, now));

        PruneEchoes(now);
    }

    /// <summary>
    /// True when the incoming chat is the server echo of a line this client sent within
    /// the last 5 seconds. The entry is consumed so a later identical line is not lost.
    /// </summary>
    public bool TryConsumeEcho(int senderSlot, int ownSlot, string text, double now)
    {
        if (ownSlot < 0 || senderSlot != ownSlot)
            return false;

        PruneEchoes(now);

        for (var index = 0; index < _localLines.Count; index++)
        {
            var local = _localLines[index];
            if (!string.Equals(local.Text, text, StringComparison.Ordinal))
                continue;

            _localLines.RemoveAt(index);
            return true;
        }

        return false;
    }

    public void ScrollOlder(int lines)
    {
        if (lines <= 0 || _entries.Count == 0)
            return;

        Offset = Math.Min(_entries.Count - 1, Offset + lines);
        Follow = Offset == 0;
        Version++;
    }

    public void ScrollNewer(int lines)
    {
        if (lines <= 0 || Offset == 0)
            return;

        Offset = Math.Max(0, Offset - lines);
        Follow = Offset == 0;
        Version++;
    }

    public void FollowLatest()
    {
        if (Offset == 0 && Follow)
            return;

        Offset = 0;
        Follow = true;
        Version++;
    }

    /// <summary>
    /// The window to render, oldest first (newest at the bottom). <paramref name="rows"/>
    /// is the visible row count; the window ends <see cref="Offset"/> lines before the
    /// newest line.
    /// </summary>
    public IReadOnlyList<ApChatEntry> Visible(int rows)
    {
        if (rows <= 0 || _entries.Count == 0)
            return Array.Empty<ApChatEntry>();

        var end = Math.Max(0, _entries.Count - Offset);
        var start = Math.Max(0, end - rows);
        if (end <= start)
            return Array.Empty<ApChatEntry>();

        return _entries.GetRange(start, end - start);
    }

    public void Clear()
    {
        _entries.Clear();
        _localLines.Clear();
        Offset = 0;
        Follow = true;
        Version++;
    }

    public string Describe()
        => $"lines={_entries.Count} follow={Follow} offset={Offset}";

    public static string TimeText()
        => DateTimeOffset.Now.ToString("HH:mm", CultureInfo.InvariantCulture);

    private void PruneEchoes(double now)
    {
        _localLines.RemoveAll(line => now - line.At > EchoWindowSeconds);
        if (_localLines.Count > 32)
            _localLines.RemoveRange(0, _localLines.Count - 32);
    }

    private void Trim()
    {
        if (_entries.Count <= _maxLines)
            return;

        var remove = _entries.Count - _maxLines;
        _entries.RemoveRange(0, remove);
        Offset = Math.Clamp(Offset, 0, Math.Max(0, _entries.Count - 1));
    }
}
