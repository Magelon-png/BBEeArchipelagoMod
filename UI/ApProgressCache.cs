using System;

namespace BbEeArchipelagoMod.UI;

/// <summary>
/// Last progress snapshot for a seed/team/slot (#131). The server checked set is only
/// authoritative for the current connection, so the last live model is cached and shown
/// with an explicit offline marker instead of pretending it is live. The key is the
/// session identity, not the generation: a manual disconnect increments the generation,
/// and dropping the snapshot there would hide exactly the data the player wants to read.
/// The generation is stored for diagnostics and to answer "was this captured on this
/// connection?".
/// </summary>
public sealed class ApProgressCache
{
    private ApProgressModel? _model;
    private string _key = string.Empty;
    private long _generation;

    public bool HasValue => _model != null;

    public long Generation => _generation;

    public static string KeyOf(string? seed, int team, int slot)
        => $"{(seed ?? string.Empty).Trim()}|{team}|{slot}";

    public bool TryGet(string key, out ApProgressModel model)
    {
        if (_model != null && string.Equals(_key, key ?? string.Empty, StringComparison.Ordinal))
        {
            model = _model;
            return true;
        }

        model = null!;
        return false;
    }

    public void Store(string key, long generation, ApProgressModel model)
    {
        if (model == null)
            return;

        _key = key ?? string.Empty;
        _generation = generation;
        _model = model;
    }

    public void Reset()
    {
        _model = null;
        _key = string.Empty;
        _generation = 0;
    }
}
