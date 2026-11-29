using System;
using System.Text.Json;
using BbEeArchipelagoMod.Runtime;

namespace BbEeArchipelagoMod.Adoption;

/// <summary>
/// C# wrapper around the <c>adoption</c> module of <c>js/bbee_adoption.js</c> (#90). It
/// only reads the save facts; the consent prompt, the ledger rebuild and the single save
/// remain in <see cref="ApAdoptionService"/> and the item applier.
/// </summary>
public static class ApAdoptionBridge
{
    private const int TimeoutMs = 1000;

    /// <summary>Reads one snapshot. Returns false when no environment answered yet.</summary>
    public static bool TryRead(out ApAdoptionSnapshot snapshot, out string detail)
    {
        snapshot = new ApAdoptionSnapshot();
        detail = string.Empty;

        var accepted = ApJsBridge.TryRequestAny(
            "module.invoke",
            BuildModuleRequest("adoption.read", "{}"),
            PayloadHasOk,
            out var raw,
            out _,
            TimeoutMs);

        if (string.IsNullOrEmpty(raw))
        {
            detail = string.IsNullOrEmpty(ApJsBridge.BlockingError)
                ? "the JS adoption module did not answer"
                : ApJsBridge.BlockingError;
            return false;
        }

        if (!ApAdoptionSnapshot.TryParse(raw, out snapshot, out detail))
        {
            // An ok=false payload is a retryable "model not visible yet" answer, not a
            // malformed payload; keep the parsed snapshot for its reason/action.
            if (!accepted && snapshot.Reason.Length == 0)
                detail = "the JS adoption module returned an unusable payload";
            return false;
        }

        return accepted || snapshot.Ok;
    }

    private static bool PayloadHasOk(string? payload)
    {
        if (string.IsNullOrEmpty(payload))
            return false;

        try
        {
            using var document = JsonDocument.Parse(payload);
            return document.RootElement.ValueKind == JsonValueKind.Object
                   && document.RootElement.TryGetProperty("ok", out var ok)
                   && ok.ValueKind == JsonValueKind.True;
        }
        catch (JsonException)
        {
            return false;
        }
    }

    private static string BuildModuleRequest(string method, string args)
    {
        var separator = method.IndexOf('.');
        var module = separator > 0 ? method[..separator] : "adoption";
        var name = separator > 0 ? method[(separator + 1)..] : method;

        return "{\"name\":" + JsonSerializer.Serialize(module) +
               ",\"method\":" + JsonSerializer.Serialize(name) +
               ",\"args\":" + args + "}";
    }
}
