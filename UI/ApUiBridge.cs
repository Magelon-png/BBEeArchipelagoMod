using System;
using System.Collections.Concurrent;
using System.Text.Json;
using BbEeArchipelagoMod.Runtime;
using Il2CppInterop.Runtime.Injection;

namespace BbEeArchipelagoMod.UI;

public readonly record struct ApUiDialogResult(string RequestId, bool Ok);

/// <summary>
/// Thin UI-side bridge to the game's native notification channel (#88). It reuses
/// the #70 per-<c>Puerts.JsEnv</c> install and JSON request host instead of
/// evaluating a second JavaScript runtime: <c>js/bbee_runtime.js</c> exposes
/// <c>ui.toast</c> and <c>ui.dialog</c>, which call <c>Core/WindowUtil</c>.
/// No game-override JavaScript lives in C# (project rule).
/// </summary>
public static class ApUiBridge
{
    private static readonly ConcurrentQueue<ApUiDialogResult> Results = new();

    private static bool _registered;
    private static long _lastFailureLogAt;

    public static bool BridgeTypeRegistered => _registered;

    public static int PendingResultCount => Results.Count;

    /// <summary>Registers the injected static type used by JS dialog callbacks.</summary>
    public static void Initialize()
    {
        if (_registered)
            return;

        while (Results.TryDequeue(out _))
        {
        }

        try
        {
            if (!ClassInjector.IsTypeRegisteredInIl2Cpp<ApUiBridgeResult>())
                ClassInjector.RegisterTypeInIl2Cpp<ApUiBridgeResult>();

            _registered = true;
            ApLog.Info("UI", "C# dialog result bridge registered (ApUiBridgeResult)");
        }
        catch (Exception exception)
        {
            _registered = false;
            ApLog.Warn(
                "UI",
                "ClassInjector registration failed for ApUiBridgeResult; native dialogs " +
                $"will time out: {exception.GetType().Name}: {exception.Message}");
        }
    }

    /// <summary>
    /// Shows a native <c>MessageRoller</c> toast. Returns false when no game
    /// environment answered; the caller falls back to the overlay text.
    /// </summary>
    public static bool TryShowToast(string text, float duration, bool force)
    {
        if (string.IsNullOrEmpty(text) || !ApJsBridge.IsReady)
            return false;

        var args = JsonSerializer.Serialize(new
        {
            text,
            duration = Math.Clamp(duration, 1f, 10f),
            force
        });

        ApLog.Js($"ui.toast '{ApUiTheme.Truncate(text, 100)}' duration={Math.Clamp(duration, 1f, 10f):0.#} force={force}");

        if (!ApJsBridge.TryRequest("ui.toast", args, out var raw)
            || string.IsNullOrEmpty(raw))
        {
            LogFailure("ui.toast");
            return false;
        }

        // ApJsBridge returns the inner method result, not the envelope. A toast can
        // fail inside the game (WindowUtil/MessageRoller) while the request itself
        // succeeded; treat that as a native failure so the overlay fallback runs.
        if (!IsOkResult(raw, out var reason))
        {
            ApLog.Warn("UI", $"native toast rejected: {reason}");
            return false;
        }

        ApLog.Info("UI", $"native toast queued '{ApUiTheme.Truncate(text, 80)}'");
        return true;
    }

    private static bool IsOkResult(string raw, out string reason)
    {
        reason = string.Empty;
        try
        {
            using var document = JsonDocument.Parse(raw);
            var root = document.RootElement;
            if (root.TryGetProperty("ok", out var ok)
                && ok.ValueKind == JsonValueKind.True)
            {
                return true;
            }

            reason = root.TryGetProperty("reason", out var reasonElement)
                     && reasonElement.ValueKind == JsonValueKind.String
                ? reasonElement.GetString() ?? "ok=false"
                : "ok=false";
            return false;
        }
        catch (Exception exception)
        {
            reason = $"invalid toast JSON: {exception.GetType().Name}: {exception.Message}";
            return false;
        }
    }

    /// <summary>
    /// Shows one native <c>DialogBox</c>. The JS side resolves the dialog and calls
    /// <see cref="ApUiBridgeResult.DialogResult"/>; the host owns serialization.
    /// </summary>
    public static bool TryShowDialog(string requestId, string text, bool yesNo)
    {
        if (string.IsNullOrEmpty(requestId) || string.IsNullOrEmpty(text) || !ApJsBridge.IsReady)
            return false;

        var args = JsonSerializer.Serialize(new { requestId, text, yesNo });

        ApLog.Js($"ui.dialog id={requestId} yesNo={yesNo} '{ApUiTheme.Truncate(text, 100)}'");

        if (!ApJsBridge.TryRequest("ui.dialog", args, out var raw)
            || string.IsNullOrEmpty(raw))
        {
            ApLog.Warn("UI", $"native dialog unavailable for id={requestId}: no-answer");
            LogFailure("ui.dialog");
            return false;
        }

        if (!IsOkResult(raw, out var reason))
        {
            ApLog.Warn($"UI", $"native dialog unavailable for id={requestId}: {reason}");
            LogFailure("ui.dialog");
            return false;
        }

        ApLog.Info("UI", $"native dialog shown id={requestId} yesNo={yesNo}");
        return true;
    }

    /// <summary>
    /// Polls the native dialog result. The game's JS callback and Puerts timers have
    /// proven unreliable for the Yes/No result, so the UI host reads
    /// <c>DialogBox.windowResult</c> through this request instead (#88/#90).
    /// </summary>
    public static bool TryPollDialog(
        string requestId,
        out bool settled,
        out bool accepted,
        out string reason)
    {
        settled = false;
        accepted = false;
        reason = string.Empty;

        if (string.IsNullOrEmpty(requestId) || !ApJsBridge.IsReady)
            return false;

        var args = JsonSerializer.Serialize(new { requestId });
        if (!ApJsBridge.TryRequest("ui.dialogPoll", args, out var raw)
            || string.IsNullOrEmpty(raw))
        {
            return false;
        }

        try
        {
            using var document = JsonDocument.Parse(raw);
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object
                || !root.TryGetProperty("ok", out var ok)
                || ok.ValueKind != JsonValueKind.True)
            {
                return false;
            }

            settled = root.TryGetProperty("settled", out var settledElement)
                      && settledElement.ValueKind == JsonValueKind.True;
            accepted = root.TryGetProperty("accepted", out var acceptedElement)
                       && acceptedElement.ValueKind == JsonValueKind.True;
            if (root.TryGetProperty("reason", out var reasonElement)
                && reasonElement.ValueKind == JsonValueKind.String)
            {
                reason = reasonElement.GetString() ?? string.Empty;
            }

            return true;
        }
        catch (Exception exception)
        {
            reason = $"invalid dialog-poll JSON: {exception.GetType().Name}: {exception.Message}";
            return false;
        }
    }

    /// <summary>Drains the JS dialog callbacks on the Unity main thread.</summary>
    public static void DrainResults(Action<ApUiDialogResult> handler)
    {
        if (handler == null)
            return;

        while (Results.TryDequeue(out var result))
            handler(result);
    }

    public static void Shutdown()
    {
        while (Results.TryDequeue(out _))
        {
        }
    }

    internal static void OnDialogResult(string? requestId, bool ok)
    {
        if (string.IsNullOrEmpty(requestId))
            return;

        ApLog.Info("UI", $"native dialog result id={requestId} ok={ok}");
        Results.Enqueue(new ApUiDialogResult(requestId, ok));
    }

    private static void LogFailure(string method)
    {
        var now = Environment.TickCount64;
        if (now - _lastFailureLogAt < 10000)
            return;

        _lastFailureLogAt = now;
        ApLog.RateLimited(
            "ui-js-call",
            TimeSpan.FromSeconds(10),
            "UI",
            $"native UI call '{method}' failed; falling back to the overlay");
    }
}

/// <summary>
/// Static entry points called by <c>bbee_runtime.js</c> through Puerts' <c>csharp</c>
/// module. Derives from <see cref="Il2CppSystem.Object"/> for the same reason as
/// <c>ApJsBridgeResult</c>: IL2CPP cannot inject a plain managed base type.
/// </summary>
public sealed class ApUiBridgeResult : Il2CppSystem.Object
{
    public ApUiBridgeResult()
    {
    }

    public static void DialogResult(string requestId, bool ok)
        => ApUiBridge.OnDialogResult(requestId, ok);

    public static void Log(string level, string message)
        => ApJsBridge.OnJsLog(level, message);

    /// <summary>Called by the JS reset promise when the in-process reload fails.</summary>
    public static void GameReloadFailed(string reason)
        => ApUiHost.OnGameReloadFailed(reason);

    /// <summary>Backward-compatible alias for the first #89 JS name.</summary>
    public static void SettingsReloadFailed(string reason)
        => ApUiHost.OnGameReloadFailed(reason);
}
