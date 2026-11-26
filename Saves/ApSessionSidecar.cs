using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using BbEeArchipelagoMod.Runtime;

namespace BbEeArchipelagoMod.Saves;

/// <summary>Outcome of reading <c>ap-session.json</c>.</summary>
public enum ApSidecarStatus
{
    /// <summary>A readable sidecar with a supported schema and the expected seed.</summary>
    Ok,

    /// <summary>No sidecar. The caller decides between first use and a foreign save tree.</summary>
    Missing,

    /// <summary>The file exists but cannot be parsed or has an invalid schema.</summary>
    Corrupt,

    /// <summary>The sidecar was written by a newer plugin; treat it as read-only.</summary>
    UnsupportedSchema,

    /// <summary>The sidecar belongs to a different seed than the folder/configuration.</summary>
    SeedMismatch
}

/// <summary>Read result; <see cref="File"/> is present for every status except missing/corrupt.</summary>
public readonly record struct ApSidecarLoad(ApSidecarStatus Status, ApSessionFile? File, string Detail);

/// <summary>One AP connection seen in a save slot of this seed.</summary>
public sealed class ApSessionSlot
{
    [JsonPropertyName("slotName")]
    public string SlotName { get; set; } = string.Empty;

    [JsonPropertyName("team")]
    public int Team { get; set; }

    [JsonPropertyName("lastSeen")]
    public string LastSeen { get; set; } = string.Empty;

    /// <summary>Diagnostic mirror of the save ledger cursor. Never the authority (#74).</summary>
    [JsonPropertyName("lastAppliedMirror")]
    public int? LastAppliedMirror { get; set; }

    /// <summary>Diagnostic mirror of the save ledger prefix hash. Never the authority.</summary>
    [JsonPropertyName("lastAppliedHash")]
    public string? LastAppliedHash { get; set; }

    /// <summary>True when the save ledger was adopted by #90; diagnostic only.</summary>
    [JsonPropertyName("ledgerAdopted")]
    public bool? LedgerAdopted { get; set; }
}

/// <summary>
/// On-disk provenance of an <c>Ap/&lt;seed&gt;/</c> folder. It records the room/slot
/// this tree was used with; the authoritative progress state stays in the in-save
/// ledger (discovery 06 §4.3, discovery 17).
/// </summary>
public sealed class ApSessionFile
{
    [JsonPropertyName("schemaVersion")]
    public int SchemaVersion { get; set; } = ApSessionSidecar.CurrentSchemaVersion;

    [JsonPropertyName("seed")]
    public string Seed { get; set; } = string.Empty;

    /// <summary>AP game name recorded on the first successful login (discovery 22 §2.3).</summary>
    [JsonPropertyName("game")]
    public string Game { get; set; } = string.Empty;

    /// <summary>Configured slot name recorded on the first successful login.</summary>
    [JsonPropertyName("slotName")]
    public string SlotName { get; set; } = string.Empty;

    /// <summary>AP team recorded on the first successful login; null when unknown.</summary>
    [JsonPropertyName("team")]
    public int? Team { get; set; }

    /// <summary>AP slot number recorded on the first successful login; null when unknown.</summary>
    [JsonPropertyName("slot")]
    public int? Slot { get; set; }

    /// <summary>World/slot_data version recorded on the first successful login.</summary>
    [JsonPropertyName("worldVersion")]
    public string? WorldVersion { get; set; }

    [JsonPropertyName("slots")]
    public Dictionary<string, ApSessionSlot> Slots { get; set; } = new(StringComparer.Ordinal);

    [JsonPropertyName("gameVersion")]
    public string GameVersion { get; set; } = string.Empty;

    [JsonPropertyName("createdAt")]
    public string CreatedAt { get; set; } = string.Empty;

    [JsonPropertyName("lastKnownGoodVersion")]
    public string? LastKnownGoodVersion { get; set; }

    [JsonPropertyName("lastKnownGoodAt")]
    public string? LastKnownGoodAt { get; set; }
}

/// <summary>
/// Reader and atomic writer for <c>&lt;account&gt;/Ap/&lt;seed&gt;/ap-session.json</c>.
/// This is the only mod-owned file outside the game's save models; a newer schema or a
/// seed mismatch is a blocking state, never a file to overwrite.
/// </summary>
public static class ApSessionSidecar
{
    public const string FileName = "ap-session.json";
    public const int CurrentSchemaVersion = 1;

    private static readonly object Sync = new();

    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    public static ApSidecarLoad Load(string apRoot, string expectedSeed)
    {
        if (string.IsNullOrEmpty(apRoot))
            return new ApSidecarLoad(ApSidecarStatus.Missing, null, "the AP root is not resolved yet");

        var path = Path.Combine(apRoot, FileName);

        lock (Sync)
        {
            return LoadUnlocked(path, expectedSeed);
        }
    }

    private static ApSidecarLoad LoadUnlocked(string path, string expectedSeed)
    {
        if (!File.Exists(path))
            return new ApSidecarLoad(ApSidecarStatus.Missing, null, $"missing ({path})");

        string text;
        try
        {
            text = File.ReadAllText(path, Encoding.UTF8);
        }
        catch (Exception exception)
        {
            return new ApSidecarLoad(
                ApSidecarStatus.Corrupt,
                null,
                $"unreadable: {exception.GetType().Name}: {exception.Message}");
        }

        ApSessionFile? file;
        try
        {
            file = JsonSerializer.Deserialize<ApSessionFile>(text, Options);
        }
        catch (Exception exception)
        {
            return new ApSidecarLoad(
                ApSidecarStatus.Corrupt,
                null,
                $"invalid JSON: {exception.GetType().Name}: {exception.Message}");
        }

        if (file == null)
            return new ApSidecarLoad(ApSidecarStatus.Corrupt, null, "the document is empty");

        if (file.SchemaVersion > CurrentSchemaVersion)
        {
            return new ApSidecarLoad(
                ApSidecarStatus.UnsupportedSchema,
                file,
                $"schemaVersion {file.SchemaVersion} is newer than the supported {CurrentSchemaVersion}");
        }

        if (file.SchemaVersion < 1)
        {
            return new ApSidecarLoad(
                ApSidecarStatus.Corrupt,
                file,
                $"schemaVersion {file.SchemaVersion} is invalid");
        }

        if (!string.Equals(file.Seed ?? string.Empty, expectedSeed, StringComparison.Ordinal))
        {
            return new ApSidecarLoad(
                ApSidecarStatus.SeedMismatch,
                file,
                $"sidecar seed '{file.Seed}' does not match '{expectedSeed}'");
        }

        Normalize(file, expectedSeed);
        return new ApSidecarLoad(ApSidecarStatus.Ok, file, string.Empty);
    }

    public static ApSessionFile Create(string seed, string? gameVersion)
        => new()
        {
            SchemaVersion = CurrentSchemaVersion,
            Seed = seed,
            Slots = new Dictionary<string, ApSessionSlot>(StringComparer.Ordinal),
            GameVersion = gameVersion ?? string.Empty,
            CreatedAt = UtcNow()
        };

    /// <summary>
    /// Writes the sidecar through a temporary file and a rename, so an interrupted
    /// write can never leave a truncated document behind.
    /// </summary>
    public static bool Write(string apRoot, ApSessionFile file)
    {
        if (file == null)
            throw new ArgumentNullException(nameof(file));

        if (string.IsNullOrEmpty(apRoot))
        {
            ApLog.Error("Save", $"refusing to write {FileName}: the AP root is not resolved.");
            return false;
        }

        var path = Path.Combine(apRoot, FileName);
        var temporary = path + ".tmp";

        lock (Sync)
        {
            try
            {
                Directory.CreateDirectory(apRoot);
                file.SchemaVersion = CurrentSchemaVersion;

                var json = JsonSerializer.Serialize(file, Options);
                File.WriteAllText(temporary, json, new UTF8Encoding(false));
                File.Move(temporary, path, true);
                return true;
            }
            catch (Exception exception)
            {
                ApLog.Exception("Save", $"failed to write {path}", exception);
                TryDelete(temporary);
                return false;
            }
        }
    }

    /// <summary>Updates (or creates) one slot entry. The key is the game save slot.</summary>
    public static void RecordSlot(ApSessionFile file, string? slotKey, string? slotName, int team)
    {
        slotKey = NormalizeSlotKey(slotKey);

        if (file.Slots == null)
            file.Slots = new Dictionary<string, ApSessionSlot>(StringComparer.Ordinal);

        if (!file.Slots.TryGetValue(slotKey, out var slot) || slot == null)
        {
            slot = new ApSessionSlot();
            file.Slots[slotKey] = slot;
        }

        slot.SlotName = slotName ?? string.Empty;
        slot.Team = team;
        slot.LastSeen = UtcNow();
    }

    /// <summary>
    /// Mirrors the save-resident ledger cursor for support diagnostics (#74). The
    /// sidecar is machine/save-namespace scoped and can be stale after a rollback; the
    /// applier never reads this value back as authority.
    /// </summary>
    public static void RecordLedgerMirror(
        ApSessionFile file,
        string? slotKey,
        int lastAppliedIndex,
        string? appliedHash,
        bool adopted)
    {
        if (file == null)
            return;

        slotKey = NormalizeSlotKey(slotKey);
        if (file.Slots == null)
            file.Slots = new Dictionary<string, ApSessionSlot>(StringComparer.Ordinal);

        if (!file.Slots.TryGetValue(slotKey, out var slot) || slot == null)
        {
            slot = new ApSessionSlot();
            file.Slots[slotKey] = slot;
        }

        slot.LastAppliedMirror = Math.Max(0, lastAppliedIndex);
        slot.LastAppliedHash = string.IsNullOrEmpty(appliedHash) ? null : appliedHash;
        slot.LedgerAdopted = adopted;
    }

    public static string UtcNow() => DateTimeOffset.UtcNow.ToString("O");

    private static void Normalize(ApSessionFile file, string expectedSeed)
    {
        file.Seed = expectedSeed;
        file.Game ??= string.Empty;
        file.SlotName ??= string.Empty;
        file.GameVersion ??= string.Empty;

        if (string.IsNullOrEmpty(file.CreatedAt))
            file.CreatedAt = UtcNow();

        if (file.Slots == null)
        {
            file.Slots = new Dictionary<string, ApSessionSlot>(StringComparer.Ordinal);
            return;
        }

        // A hand-edited/null entry must not crash a later login update.
        foreach (var key in new List<string>(file.Slots.Keys))
        {
            var slot = file.Slots[key];
            if (slot == null)
            {
                file.Slots.Remove(key);
                continue;
            }

            slot.SlotName ??= string.Empty;
            slot.LastSeen ??= string.Empty;
        }
    }

    private static string NormalizeSlotKey(string? slotKey)
    {
        slotKey = (slotKey ?? string.Empty).Trim();
        return slotKey.Length == 0 ? "1" : slotKey[..Math.Min(slotKey.Length, 32)];
    }

    private static void TryDelete(string path)
    {
        try
        {
            if (File.Exists(path))
                File.Delete(path);
        }
        catch
        {
            // Best effort only.
        }
    }
}
