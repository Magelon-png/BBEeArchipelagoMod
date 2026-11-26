using System;
using System.Collections.Generic;
using System.Text.Json;

namespace BbEeArchipelagoMod.Items;

/// <summary>Result of reading <c>bbee_ap</c> from every installed JS environment.</summary>
public enum ApLedgerReadStatus
{
    /// <summary>No usable answer yet (transient); retry and eventually block.</summary>
    Retry,

    /// <summary>The key is absent: a new save or an existing save that needs adoption.</summary>
    Missing,

    /// <summary>A valid schema-v1 ledger was found.</summary>
    Found,

    /// <summary>The key exists but the ledger is unreadable or unsupported: block.</summary>
    Corrupt
}

/// <summary>
/// Parses the <c>items.ledger.read</c> payloads. Pure so the missing/corrupt/found and
/// multi-environment rules are unit-testable without Unity or Puerts.
/// </summary>
public sealed class ApLedgerReadResult
{
    private ApLedgerReadResult(
        ApLedgerReadStatus status,
        ApItemLedger? ledger,
        string mirror,
        string error)
    {
        Status = status;
        Ledger = ledger;
        Mirror = string.IsNullOrEmpty(mirror) ? "unknown" : mirror;
        Error = error ?? string.Empty;
    }

    public ApLedgerReadStatus Status { get; }
    public ApItemLedger? Ledger { get; }
    public string Mirror { get; }
    public string Error { get; }

    public bool IsBlocking => Status == ApLedgerReadStatus.Corrupt;

    public static ApLedgerReadResult Parse(IReadOnlyList<string?>? payloads)
    {
        ApItemLedger? found = null;
        var sawMissing = false;
        var sawCorrupt = false;
        var mirror = "unknown";
        var firstError = string.Empty;

        if (payloads != null)
        {
            foreach (var raw in payloads)
            {
                if (string.IsNullOrWhiteSpace(raw))
                    continue;

                try
                {
                    using var document = JsonDocument.Parse(raw);
                    var root = document.RootElement;
                    if (root.ValueKind != JsonValueKind.Object)
                    {
                        firstError = "the ledger-read payload is not a JSON object";
                        continue;
                    }

                    if (root.TryGetProperty("ok", out var okElement)
                        && okElement.ValueKind == JsonValueKind.False)
                    {
                        firstError = ReadString(root, "reason")
                                     ?? ReadString(root, "error")
                                     ?? "the JS ledger reader returned ok=false";
                        continue;
                    }

                    var payloadMirror = ReadString(root, "mirror");
                    if (!string.IsNullOrEmpty(payloadMirror)
                        && (payloadMirror == "ok" || mirror == "unknown"))
                        mirror = payloadMirror;

                    var thisFound = root.TryGetProperty("found", out var foundElement)
                                    && foundElement.ValueKind == JsonValueKind.True;
                    if (!thisFound)
                    {
                        sawMissing = true;
                        continue;
                    }

                    var corrupt = root.TryGetProperty("corrupt", out var corruptElement)
                                  && corruptElement.ValueKind == JsonValueKind.True;
                    if (corrupt)
                    {
                        sawCorrupt = true;
                        firstError = ReadString(root, "reason")
                                     ?? "the saved ledger is marked corrupted";
                        continue;
                    }

                    if (!root.TryGetProperty("ledger", out var ledgerElement)
                        || ledgerElement.ValueKind != JsonValueKind.Object)
                    {
                        sawCorrupt = true;
                        firstError = ReadString(root, "reason")
                                     ?? "the JS reader returned found=true without a ledger object";
                        continue;
                    }

                    if (!ApItemLedger.TryParse(
                            ledgerElement.GetRawText(),
                            out var ledger,
                            out var parseError))
                    {
                        sawCorrupt = true;
                        firstError = parseError;
                        continue;
                    }

                    // The first valid ledger wins; a non-game environment cannot have a
                    // different bbee_ap, but keep the rule deterministic.
                    found ??= ledger;
                }
                catch (Exception exception)
                {
                    firstError = $"invalid ledger-read JSON: {exception.GetType().Name}: {exception.Message}";
                }
            }
        }

        if (found != null)
            return new ApLedgerReadResult(ApLedgerReadStatus.Found, found, mirror, string.Empty);

        if (sawCorrupt)
        {
            return new ApLedgerReadResult(
                ApLedgerReadStatus.Corrupt,
                null,
                mirror,
                string.IsNullOrEmpty(firstError) ? "the saved ledger is corrupted" : firstError);
        }

        if (sawMissing)
            return new ApLedgerReadResult(ApLedgerReadStatus.Missing, null, mirror, string.Empty);

        return new ApLedgerReadResult(
            ApLedgerReadStatus.Retry,
            null,
            mirror,
            string.IsNullOrEmpty(firstError) ? "no environment answered the ledger read" : firstError);
    }

    private static string? ReadString(JsonElement element, string property)
        => element.TryGetProperty(property, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;
}
