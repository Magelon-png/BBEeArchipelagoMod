using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Text.Json;
using System.Threading;
using BbEeArchipelagoMod.Bootstrap;
using BbEeArchipelagoMod.Characters;
using BbEeArchipelagoMod.Fillers;
using BbEeArchipelagoMod.Items;
using BbEeArchipelagoMod.Traps;
using BbEeArchipelagoMod.UI;
using Il2CppInterop.Runtime.Injection;
using Puerts;

namespace BbEeArchipelagoMod.Runtime;

/// <summary>
/// C# side of the JS bridge (#70). Installs <c>js/bbee_runtime.js</c> in every live
/// Puerts environment, sends JSON requests through <c>Eval&lt;string&gt;</c> and receives
/// JS-originated events through an injected static type. All calls are main-thread
/// only; a background caller is queued through <see cref="ApRuntimeHost.Post"/> by the
/// public facade that needs it.
/// </summary>
public static class ApJsBridge
{
    public const string RuntimeFile = "bbee_runtime.js";
    public const string CharacterRuntimeFile = "bbee_characters.js";
    public const string ColourRuntimeFile = "bbee_colours.js";
    public const string BootstrapRuntimeFile = "bbee_bootstrap.js";
    public const string DifficultyRuntimeFile = "bbee_difficulty.js";
    public const string MindRuntimeFile = "bbee_mind.js";
    public const string PotentialRuntimeFile = "bbee_potential.js";
    public const string ZonesRuntimeFile = "bbee_zones.js";
    public const string BossesRuntimeFile = "bbee_bosses.js";
    public const string TacticsRuntimeFile = "bbee_tactics.js";
    public const string TacticRarityRuntimeFile = "bbee_tactic_rarity.js";
    public const string TrapsRuntimeFile = "bbee_traps.js";
    public const string FillerRuntimeFile = "bbee_filler.js";
    public const string RebornRuntimeFile = "bbee_reborn.js";
    public const string DeathLinkRuntimeFile = "bbee_deathlink.js";
    public const string ClearRuntimeFile = "bbee_clear.js";
    public const string AdoptionRuntimeFile = "bbee_adoption.js";
    private const int DefaultTimeoutMs = 250;
    private const int InstallRetryMs = 500;
    private const int FailedEnvRetryMs = 5000;
    private const int BlockingFailureThreshold = 5;

    private static readonly HashSet<int> InstalledEnvs = new();
    private static readonly HashSet<int> ModuleLessEnvs = new();
    private static readonly HashSet<int> WrappersPending = new();
    private static readonly Dictionary<int, EnvFailure> FailedEnvs = new();

    private static ApJsLoader? _loader;
    private static string? _runtimeScript;
    private static string? _characterScript;
    private static string? _colourScript;
    private static string? _bootstrapScript;
    private static string? _difficultyScript;
    private static string? _mindScript;
    private static string? _potentialScript;
    private static string? _zonesScript;
    private static string? _bossesScript;
    private static string? _tacticsScript;
    private static string? _tacticRarityScript;
    private static string? _trapsScript;
    private static string? _fillerScript;
    private static string? _rebornScript;
    private static string? _deathLinkScript;
    private static string? _clearScript;
    private static string? _adoptionScript;
    private static long _initializedAt;
    private static long _nextInstallAt;
    private static long _nextWrapperCheckAt;
    private static long _nextDrainAt;
    private static long _nextRequestId;
    private static bool _startedLogged;
    private static bool _drainRequested;
    private static bool _offThreadReported;

    public static string? BlockingError { get; private set; }
    public static bool LateInstall { get; private set; }
    public static bool BridgeTypeRegistered { get; private set; }
    public static bool IsReady => InstalledEnvs.Count > 0;
    public static int InstalledEnvCount => InstalledEnvs.Count;
    public static int KnownEnvCount { get; private set; }
    public static string RuntimeVersion { get; private set; } = string.Empty;

    public static void Initialize(ApJsLoader loader)
    {
        _loader = loader;
        _runtimeScript = null;
        _characterScript = null;
        _colourScript = null;
        _bootstrapScript = null;
        _difficultyScript = null;
        _mindScript = null;
        _potentialScript = null;
        _zonesScript = null;
        _bossesScript = null;
        _tacticsScript = null;
        _tacticRarityScript = null;
        _trapsScript = null;
        _fillerScript = null;
        _rebornScript = null;
        _deathLinkScript = null;
        _clearScript = null;
        _adoptionScript = null;
        InstalledEnvs.Clear();
        ModuleLessEnvs.Clear();
        WrappersPending.Clear();
        FailedEnvs.Clear();
        BlockingError = null;
        LateInstall = false;
        RuntimeVersion = string.Empty;
        _startedLogged = false;
        _drainRequested = false;
        _offThreadReported = false;
        _initializedAt = Environment.TickCount64;
        _nextInstallAt = 0;
        _nextWrapperCheckAt = 0;
        _nextDrainAt = 0;

        RegisterBridgeType();

        try
        {
            _runtimeScript = loader.Require(RuntimeFile).Text;
            ApLog.Info("JS", $"runtime script ready ({RuntimeFile}, {_runtimeScript.Length} chars)");
        }
        catch (Exception exception)
        {
            BlockingError = $"{RuntimeFile} is missing or unreadable: {exception.Message}";
            ApLog.Error("JS", $"js install blocked: {BlockingError}");
            ApEventBus.Publish(
                ApEventType.Error,
                "js",
                "The Archipelago JS runtime is missing; AP features are disabled.",
                key: "js-runtime-missing");
        }

        try
        {
            _characterScript = loader.Require(CharacterRuntimeFile).Text;
            ApLog.Info(
                "JS",
                $"character script ready ({CharacterRuntimeFile}, {_characterScript.Length} chars)");
        }
        catch (Exception exception)
        {
            // The runtime itself still works; the character firewall and the starting
            // grant are disabled and the service reports it. This is not silent.
            ApLog.Error(
                "JS",
                $"{CharacterRuntimeFile} is missing or unreadable; character ownership " +
                $"firewall/grant disabled: {exception.Message}");
            ApEventBus.Publish(
                ApEventType.Error,
                "js",
                "The character firewall script is missing; character ownership is not AP-controlled.",
                key: "js-characters-missing");
        }

        try
        {
            _colourScript = loader.Require(ColourRuntimeFile).Text;
            ApLog.Info(
                "JS",
                $"colour script ready ({ColourRuntimeFile}, {_colourScript.Length} chars)");
        }
        catch (Exception exception)
        {
            // Cosmetic only: the rest of the mod remains usable and the watcher reports
            // the missing module in F1.
            ApLog.Error(
                "JS",
                $"{ColourRuntimeFile} is missing or unreadable; the non-DLC colour " +
                $"grant is disabled: {exception.Message}");
            ApEventBus.Publish(
                ApEventType.Error,
                "js",
                "The colour script is missing; non-DLC character colours are not granted.",
                key: "js-colours-missing");
        }

        try
        {
            _bootstrapScript = loader.Require(BootstrapRuntimeFile).Text;
            ApLog.Info(
                "JS",
                $"bootstrap script ready ({BootstrapRuntimeFile}, {_bootstrapScript.Length} chars)");
        }
        catch (Exception exception)
        {
            // Tutorial skip and the fully-open lobby are disabled; the rest of the mod
            // remains usable and the bootstrap service reports the missing script.
            ApLog.Error(
                "JS",
                $"{BootstrapRuntimeFile} is missing or unreadable; tutorial skip and the " +
                $"open-lobby bootstrap are disabled: {exception.Message}");
            ApEventBus.Publish(
                ApEventType.Error,
                "js",
                "The bootstrap script is missing; the tutorial and the fully open lobby are not AP-controlled.",
                key: "js-bootstrap-missing");
        }

        try
        {
            _difficultyScript = loader.Require(DifficultyRuntimeFile).Text;
            ApLog.Info(
                "JS",
                $"difficulty script ready ({DifficultyRuntimeFile}, {_difficultyScript.Length} chars)");
        }
        catch (Exception exception)
        {
            // The forced heat state and the read-only menu are disabled; the rest of the
            // mod remains usable and the difficulty service reports the missing script.
            ApLog.Error(
                "JS",
                $"{DifficultyRuntimeFile} is missing or unreadable; the forced difficulty " +
                $"state and the heat menu guards are disabled: {exception.Message}");
            ApEventBus.Publish(
                ApEventType.Error,
                "js",
                "The difficulty script is missing; heat and the difficulty menu are not AP-controlled.",
                key: "js-difficulty-missing");
        }

        try
        {
            _mindScript = loader.Require(MindRuntimeFile).Text;
            ApLog.Info(
                "JS",
                $"mind script ready ({MindRuntimeFile}, {_mindScript.Length} chars)");
        }
        catch (Exception exception)
        {
            ApLog.Error(
                "JS",
                $"{MindRuntimeFile} is missing or unreadable; mind cap/check and crystal " +
                $"usability are disabled: {exception.Message}");
            ApEventBus.Publish(
                ApEventType.Error,
                "js",
                "The mind script is missing; mind levels and crystals are not AP-controlled.",
                key: "js-mind-missing");
        }

        try
        {
            _potentialScript = loader.Require(PotentialRuntimeFile).Text;
            ApLog.Info(
                "JS",
                $"potential script ready ({PotentialRuntimeFile}, {_potentialScript.Length} chars)");
        }
        catch (Exception exception)
        {
            ApLog.Error(
                "JS",
                $"{PotentialRuntimeFile} is missing or unreadable; potential-line gating is " +
                $"disabled: {exception.Message}");
            ApEventBus.Publish(
                ApEventType.Error,
                "js",
                "The potential script is missing; Mind Training potential offers are not AP-controlled.",
                key: "js-potential-missing");
        }

        try
        {
            _zonesScript = loader.Require(ZonesRuntimeFile).Text;
            ApLog.Info(
                "JS",
                $"zones script ready ({ZonesRuntimeFile}, {_zonesScript.Length} chars)");
        }
        catch (Exception exception)
        {
            ApLog.Error(
                "JS",
                $"{ZonesRuntimeFile} is missing or unreadable; zone checks and zone-access " +
                $"gating are disabled: {exception.Message}");
            ApEventBus.Publish(
                ApEventType.Error,
                "js",
                "The zones script is missing; zone checks and zone access are not AP-controlled.",
                key: "js-zones-missing");
        }

        try
        {
            _bossesScript = loader.Require(BossesRuntimeFile).Text;
            ApLog.Info(
                "JS",
                $"bosses script ready ({BossesRuntimeFile}, {_bossesScript.Length} chars)");
        }
        catch (Exception exception)
        {
            ApLog.Error(
                "JS",
                $"{BossesRuntimeFile} is missing or unreadable; boss checks are disabled: " +
                $"{exception.Message}");
            ApEventBus.Publish(
                ApEventType.Error,
                "js",
                "The bosses script is missing; boss locations are not AP-controlled.",
                key: "js-bosses-missing");
        }

        try
        {
            _tacticsScript = loader.Require(TacticsRuntimeFile).Text;
            ApLog.Info(
                "JS",
                $"tactics script ready ({TacticsRuntimeFile}, {_tacticsScript.Length} chars)");
        }
        catch (Exception exception)
        {
            ApLog.Error(
                "JS",
                $"{TacticsRuntimeFile} is missing or unreadable; tactics threshold checks are " +
                $"disabled: {exception.Message}");
            ApEventBus.Publish(
                ApEventType.Error,
                "js",
                "The tactics script is missing; tactics threshold locations are not AP-controlled.",
                key: "js-tactics-missing");
        }

        try
        {
            _tacticRarityScript = loader.Require(TacticRarityRuntimeFile).Text;
            ApLog.Info(
                "JS",
                $"tactic rarity script ready ({TacticRarityRuntimeFile}, {_tacticRarityScript.Length} chars)");
        }
        catch (Exception exception)
        {
            ApLog.Error(
                "JS",
                $"{TacticRarityRuntimeFile} is missing or unreadable; the guaranteed tactic " +
                $"rarity floor is disabled: {exception.Message}");
            ApEventBus.Publish(
                ApEventType.Error,
                "js",
                "The tactic rarity script is missing; tactic offers are not AP-adjusted.",
                key: "js-tacticrarity-missing");
        }

        try
        {
            _trapsScript = loader.Require(TrapsRuntimeFile).Text;
            ApLog.Info(
                "JS",
                $"traps script ready ({TrapsRuntimeFile}, {_trapsScript.Length} chars)");
        }
        catch (Exception exception)
        {
            ApLog.Error(
                "JS",
                $"{TrapsRuntimeFile} is missing or unreadable; trap effects are disabled: " +
                $"{exception.Message}");
            ApEventBus.Publish(
                ApEventType.Error,
                "js",
                "The traps script is missing; Archipelago trap items stay queued.",
                key: "js-traps-missing");
        }

        try
        {
            _fillerScript = loader.Require(FillerRuntimeFile).Text;
            ApLog.Info(
                "JS",
                $"filler script ready ({FillerRuntimeFile}, {_fillerScript.Length} chars)");
        }
        catch (Exception exception)
        {
            ApLog.Error(
                "JS",
                $"{FillerRuntimeFile} is missing or unreadable; filler items stay " +
                $"unapplied: {exception.Message}");
            ApEventBus.Publish(
                ApEventType.Error,
                "js",
                "The filler script is missing; Archipelago filler items stay unapplied.",
                key: "js-fillers-missing");
        }

        try
        {
            _rebornScript = loader.Require(RebornRuntimeFile).Text;
            ApLog.Info(
                "JS",
                $"reborn script ready ({RebornRuntimeFile}, {_rebornScript.Length} chars)");
        }
        catch (Exception exception)
        {
            ApLog.Error(
                "JS",
                $"{RebornRuntimeFile} is missing or unreadable; the Escape death grant is " +
                $"disabled: {exception.Message}");
            ApEventBus.Publish(
                ApEventType.Error,
                "js",
                "The reborn script is missing; Escape death copies grant no extra revive.",
                key: "js-reborn-missing");
        }

        try
        {
            _deathLinkScript = loader.Require(DeathLinkRuntimeFile).Text;
            ApLog.Info(
                "JS",
                $"deathlink script ready ({DeathLinkRuntimeFile}, {_deathLinkScript.Length} chars)");
        }
        catch (Exception exception)
        {
            ApLog.Error(
                "JS",
                $"{DeathLinkRuntimeFile} is missing or unreadable; DeathLink is disabled: " +
                $"{exception.Message}");
            ApEventBus.Publish(
                ApEventType.Error,
                "js",
                "The DeathLink script is missing; DeathLink is not AP-controlled.",
                key: "js-deathlink-missing");
        }

        try
        {
            _clearScript = loader.Require(ClearRuntimeFile).Text;
            ApLog.Info(
                "JS",
                $"clear script ready ({ClearRuntimeFile}, {_clearScript.Length} chars)");
        }
        catch (Exception exception)
        {
            ApLog.Error(
                "JS",
                $"{ClearRuntimeFile} is missing or unreadable; run clears and victory are " +
                $"disabled: {exception.Message}");
            ApEventBus.Publish(
                ApEventType.Error,
                "js",
                "The clear script is missing; run clears and victory are not AP-controlled.",
                key: "js-clear-missing");
        }

        try
        {
            _adoptionScript = loader.Require(AdoptionRuntimeFile).Text;
            ApLog.Info(
                "JS",
                $"adoption script ready ({AdoptionRuntimeFile}, {_adoptionScript.Length} chars)");
        }
        catch (Exception exception)
        {
            ApLog.Error(
                "JS",
                $"{AdoptionRuntimeFile} is missing or unreadable; existing-save adoption " +
                $"cannot read the save: {exception.Message}");
            ApEventBus.Publish(
                ApEventType.Error,
                "js",
                "The adoption script is missing; an existing save cannot be adopted.",
                key: "js-adoption-missing");
        }
    }

    /// <summary>
    /// Main-thread pump. Retries the per-<c>JsEnv</c> install until every environment
    /// that exposes <c>require</c> accepted the runtime, then drains JS events.
    /// </summary>
    public static void Tick()
    {
        if (_runtimeScript == null || _loader == null)
            return;

        if (!ApRuntimeHost.IsMainThread)
        {
            ApRuntimeHost.Post(Tick);
            return;
        }

        var now = Environment.TickCount64;

        if (now >= _nextInstallAt)
        {
            _nextInstallAt = now + InstallRetryMs;
            TryInstallAll(now);
        }

        if (!IsReady)
            return;

        // Push() is the fast wake-up, but the injected static can be unavailable
        // (ClassInjector/Puerts). Drain on a 1 Hz timer as well so lifecycle and
        // watcher events are never stranded in the JS outbox.
        if (_drainRequested || now >= _nextDrainAt)
        {
            _drainRequested = false;
            _nextDrainAt = now + 1000;
            DrainJsEvents();
        }

        if (now >= _nextWrapperCheckAt)
        {
            _nextWrapperCheckAt = now + 1000;
            CheckPendingWrappers();
        }
    }

    /// <summary>Forces an install scan (new scene or a new JsEnv may have appeared).</summary>
    public static void OnSceneChanged()
    {
        _nextInstallAt = 0;
        // A module-less environment may become module-capable after a scene swap;
        // give it one more install attempt.
        ModuleLessEnvs.Clear();
        if (!ApRuntimeHost.IsMainThread)
            ApRuntimeHost.Post(OnSceneChanged);
    }

    /// <summary>
    /// Sends one request to the first environment that answers. Returns false when no
    /// environment is ready or every environment failed. <paramref name="timeoutMs"/>
    /// measures the call and reports a slow JS chunk; <c>Eval</c> is synchronous and
    /// cannot be aborted from C#.
    /// </summary>
    public static bool TryRequest(
        string method,
        string? argsJson,
        out string? resultJson,
        int timeoutMs = DefaultTimeoutMs)
    {
        resultJson = null;
        if (!IsReady)
            return false;

        if (!ApRuntimeHost.IsMainThread)
        {
            if (!_offThreadReported)
            {
                _offThreadReported = true;
                ApLog.Error("JS", $"request '{method}' was attempted off the Unity thread and ignored.");
            }

            return false;
        }

        var envs = ResolveEnvs();
        foreach (var env in envs)
        {
            if (!InstalledEnvs.Contains(env.Idx))
                continue;

            var response = Invoke(env, method, argsJson, timeoutMs);
            if (response is { Ok: true })
            {
                resultJson = response.Result;
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Sends one request to the installed environments until a payload is accepted.
    /// Use this for operations that must run in the game environment (for example the
    /// item ledger commit) when a non-game environment may answer first with an inner
    /// <c>ok:false</c> payload. <paramref name="resultJson"/> keeps the last envelope-ok
    /// payload when nothing is accepted, so the caller can report its reason.
    /// </summary>
    public static bool TryRequestAny(
        string method,
        string? argsJson,
        Func<string?, bool> accept,
        out string? resultJson,
        out int envIndex,
        int timeoutMs = DefaultTimeoutMs)
    {
        if (accept == null)
            throw new ArgumentNullException(nameof(accept));

        resultJson = null;
        envIndex = -1;
        if (!IsReady)
            return false;

        if (!ApRuntimeHost.IsMainThread)
        {
            if (!_offThreadReported)
            {
                _offThreadReported = true;
                ApLog.Error("JS", $"request '{method}' was attempted off the Unity thread and ignored.");
            }

            return false;
        }

        foreach (var env in ResolveEnvs())
        {
            if (!InstalledEnvs.Contains(env.Idx))
                continue;

            var response = Invoke(env, method, argsJson, timeoutMs);
            if (response is not { Ok: true })
                continue;

            resultJson = response.Result;
            envIndex = env.Idx;
            if (accept(response.Result))
                return true;
        }

        return false;
    }

    /// <summary>
    /// Sends the same request to every installed environment and returns the successful
    /// payloads (used by <c>events.drain</c>, where each env owns its own outbox).
    /// </summary>
    public static IReadOnlyList<string> RequestAll(
        string method,
        string? argsJson = null,
        int timeoutMs = DefaultTimeoutMs)
    {
        if (!IsReady || !ApRuntimeHost.IsMainThread)
            return Array.Empty<string>();

        var results = new List<string>();
        foreach (var env in ResolveEnvs())
        {
            if (!InstalledEnvs.Contains(env.Idx))
                continue;

            var response = Invoke(env, method, argsJson, timeoutMs);
            if (response is { Ok: true, Result: not null })
                results.Add(response.Result);
        }

        return results;
    }

    public static void Shutdown()
    {
        // The JS wrappers are intentionally left in place: they guard themselves with a
        // version marker and are re-adopted by the next host instance. Only the C#
        // bookkeeping is dropped, so a plugin reload never keeps a stale env reference.
        InstalledEnvs.Clear();
        ModuleLessEnvs.Clear();
        WrappersPending.Clear();
        FailedEnvs.Clear();
        _loader = null;
        _runtimeScript = null;
        _characterScript = null;
        _colourScript = null;
        _bootstrapScript = null;
        _difficultyScript = null;
        _mindScript = null;
        _potentialScript = null;
        _zonesScript = null;
        _bossesScript = null;
        _tacticsScript = null;
        _tacticRarityScript = null;
        _trapsScript = null;
        _rebornScript = null;
        _drainRequested = false;
        _nextInstallAt = 0;
        ApLog.Info("JS", "bridge shut down");
    }

    // ---------------------------------------------------------------------
    // JS -> C# entry points. These are called from the injected static type and
    // may therefore arrive on the JS/Unity thread; background delivery is queued.
    // ---------------------------------------------------------------------

    internal static void OnJsPush(string? payload)
    {
        _ = payload; // The payload is a wake-up token; the ordered batch is drained.
        if (!ApRuntimeHost.IsMainThread)
        {
            ApRuntimeHost.Post(() => OnJsPush(null));
            return;
        }

        _drainRequested = true;
    }

    internal static void OnJsSaveState(string? payload)
    {
        if (!ApRuntimeHost.IsMainThread)
        {
            ApRuntimeHost.Post(() => OnJsSaveState(payload));
            return;
        }

        if (string.IsNullOrEmpty(payload))
            return;

        try
        {
            using var document = JsonDocument.Parse(payload);
            var root = document.RootElement;
            var loaded = root.TryGetProperty("loaded", out var loadedElement) && loadedElement.ValueKind == JsonValueKind.True;
            var slot = root.TryGetProperty("slot", out var slotElement) && slotElement.ValueKind == JsonValueKind.String
                ? slotElement.GetString() ?? string.Empty
                : string.Empty;

            bool? isNew = null;
            if (root.TryGetProperty("isNew", out var isNewElement))
            {
                if (isNewElement.ValueKind == JsonValueKind.True)
                    isNew = true;
                else if (isNewElement.ValueKind == JsonValueKind.False)
                    isNew = false;
            }

            if (loaded)
                GameGate.OnSaveLoaded(isNew, slot);
            else
                GameGate.OnSaveUnloaded(slot);
        }
        catch (Exception exception)
        {
            ApLog.Exception("JS", "invalid save-state payload", exception);
        }
    }

    internal static void OnJsRuntime(string? payload)
    {
        if (string.IsNullOrEmpty(payload))
            return;

        try
        {
            using var document = JsonDocument.Parse(payload);
            var root = document.RootElement;

            if (root.TryGetProperty("ok", out var okElement) && okElement.ValueKind == JsonValueKind.False)
            {
                var error = GetString(root, "error") ?? GetString(root, "reason") ?? "unknown";
                BlockingError = $"the JS runtime failed in JsEnv: {error}";
                ApLog.Error("JS", BlockingError);
                ApEventBus.Publish(ApEventType.Error, "js", BlockingError, key: "js-runtime-failed");
                return;
            }

            if (root.TryGetProperty("version", out var versionElement) && versionElement.ValueKind == JsonValueKind.String)
                RuntimeVersion = versionElement.GetString() ?? string.Empty;

            if (root.TryGetProperty("lateInstall", out var lateElement) && lateElement.ValueKind == JsonValueKind.True)
            {
                LateInstall = true;
                ApLog.Warn(
                    "JS",
                    "late install: the save was loaded before the runtime was installed; " +
                    "the first load was not observed and must be adopted, never guessed as new.");
                ApEventBus.Publish(
                    ApEventType.Adopted,
                    "js",
                    "JS runtime installed after the save was loaded; adoption is required.",
                    key: "js-late-install");
            }

            ApLog.Js($"runtime health env={GetInt(root, "env")} {payload}");
        }
        catch (Exception exception)
        {
            ApLog.Exception("JS", "invalid runtime-health payload", exception);
        }
    }

    internal static void OnJsLog(string? level, string? message)
    {
        message = message ?? string.Empty;
        if (message.Length == 0)
            return;

        switch ((level ?? string.Empty).Trim().ToLowerInvariant())
        {
            case "error":
                ApLog.Error("JS", message);
                break;
            case "warn":
                ApLog.Warn("JS", message);
                break;
            default:
                ApLog.Js(message);
                break;
        }
    }

    // ---------------------------------------------------------------------
    // Installation
    // ---------------------------------------------------------------------

    private static void TryInstallAll(long now)
    {
        if (BlockingError is not null && IsReady)
            BlockingError = null;

        List<JsEnv> envs;
        try
        {
            envs = ResolveEnvs();
        }
        catch (Exception exception)
        {
            ApLog.RateLimited("js-envs", TimeSpan.FromSeconds(10), "JS", $"cannot enumerate JsEnv.jsEnvs: {exception.Message}");
            return;
        }

        KnownEnvCount = envs.Count;
        if (envs.Count == 0)
        {
            ApLog.RateLimited(
                "js-no-env",
                TimeSpan.FromSeconds(30),
                "JS",
                "waiting for Puerts.JsEnv.jsEnvs to contain an environment");
            return;
        }

        // Drop bookkeeping for environments that were destroyed by the game.
        var liveIndices = envs.Select(env => env.Idx).ToHashSet();
        InstalledEnvs.RemoveWhere(index => !liveIndices.Contains(index));
        ModuleLessEnvs.RemoveWhere(index => !liveIndices.Contains(index));
        WrappersPending.RemoveWhere(index => !liveIndices.Contains(index));
        foreach (var stale in FailedEnvs.Keys.Where(index => !liveIndices.Contains(index)).ToArray())
            FailedEnvs.Remove(stale);

        if (!GameGate.IsGameReady)
        {
            ApLog.RateLimited(
                "js-wait-ready",
                TimeSpan.FromSeconds(30),
                "JS",
                "waiting for GameGlobal.IsReady before installing the runtime");
            return;
        }

        if (!_startedLogged)
        {
            _startedLogged = true;
            ApLog.Info("JS", $"js install start envs={envs.Count} (waiting for every environment)");
        }

        foreach (var env in envs)
        {
            if (InstalledEnvs.Contains(env.Idx))
                continue;

            if (FailedEnvs.TryGetValue(env.Idx, out var failure) && failure.RetryAt > now)
                continue;

            var started = Stopwatch.GetTimestamp();
            var response = InvokeScript(env, BuildInstallChunk(env.Idx), "bbee_runtime_install");

            if (response is null)
            {
                failure = failure ?? new EnvFailure();
                failure.Count++;
                failure.RetryAt = now + FailedEnvRetryMs;
                failure.LastError = "install chunk returned no response";
                FailedEnvs[env.Idx] = failure;
                continue;
            }

            if (!response.Ok)
            {
                if (string.Equals(response.Reason, "no-require", StringComparison.OrdinalIgnoreCase))
                {
                    // Server-side or otherwise module-less environments are expected;
                    // do not treat them as broken or block on them.
                    ModuleLessEnvs.Add(env.Idx);
                    FailedEnvs.Remove(env.Idx);
                    ApLog.Js($"env={env.Idx} has no game modules; runtime not installed there");
                    continue;
                }

                failure = failure ?? new EnvFailure();
                failure.Count++;
                failure.RetryAt = now + FailedEnvRetryMs;
                failure.LastError = response.Error ?? response.Reason ?? "unknown install failure";
                FailedEnvs[env.Idx] = failure;

                ApLog.Error("JS", $"js install failed env={env.Idx} attempts={failure.Count}: {failure.LastError}");

                if (!failure.PublishedError)
                {
                    failure.PublishedError = true;
                    ApEventBus.Publish(
                        ApEventType.Error,
                        "js",
                        $"JS runtime install failed in environment {env.Idx}.",
                        key: $"js-install-{env.Idx}");
                }

                if (failure.Count >= BlockingFailureThreshold)
                    BlockingError = $"the JS runtime could not be installed in environment {env.Idx}: {failure.LastError}";

                continue;
            }

            FailedEnvs.Remove(env.Idx);
            InstalledEnvs.Add(env.Idx);
            if (response.WrappersInstalled)
                WrappersPending.Remove(env.Idx);
            else
                WrappersPending.Add(env.Idx);

            if (!string.IsNullOrEmpty(response.Version))
                RuntimeVersion = response.Version;

            var elapsedMs = (long)((Stopwatch.GetTimestamp() - started) * 1000.0 / Stopwatch.Frequency);
            var sinceStart = now - _initializedAt;

            // The acceptance log line: it must precede any save-load line on a normal launch.
            ApLog.Info(
                "JS",
                $"js install env={env.Idx} version={response.Version ?? "<none>"} " +
                $"already={response.Already} modules={response.ModuleCount} " +
                $"wrappers={(response.WrappersInstalled ? "yes" : "no")} " +
                $"bridge={(response.Bridge ? "yes" : "no")} " +
                $"lateInstall={response.LateInstall} eval={elapsedMs}ms sinceStart={sinceStart}ms");

            if (response.LateInstall)
            {
                LateInstall = true;
                ApLog.Warn(
                    "JS",
                    "js install happened after the save was already loaded; the load event " +
                    "was missed and adoption is required (late-install fallback path).");
            }
        }

        if (!IsReady && FailedEnvs.Count == 0 && ModuleLessEnvs.Count == envs.Count)
        {
            BlockingError = "no JsEnv exposed the game modules (require is unavailable everywhere)";
            ApLog.Error("JS", BlockingError);
        }
        else if (IsReady && BlockingError is not null)
        {
            ApLog.Info("JS", "js install recovered; clearing the blocking error");
            BlockingError = null;
        }
    }

    /// <summary>
    /// The core TS manager can be missing when the first install runs. Rebind the
    /// lifecycle wrapper until every env reports it installed instead of permanently
    /// losing save-load events.
    /// </summary>
    private static void CheckPendingWrappers()
    {
        if (WrappersPending.Count == 0)
            return;

        foreach (var env in ResolveEnvs())
        {
            if (!WrappersPending.Contains(env.Idx))
                continue;

            var response = Invoke(env, "lifecycle.install", null, DefaultTimeoutMs);
            if (response is not { Ok: true, Result: not null })
                continue;

            try
            {
                using var document = JsonDocument.Parse(response.Result);
                var installed = document.RootElement.TryGetProperty("installed", out var element)
                                && element.ValueKind == JsonValueKind.True;
                if (!installed)
                    continue;

                WrappersPending.Remove(env.Idx);
                ApLog.Warn(
                    "JS",
                    $"lifecycle wrappers installed late in env={env.Idx}; a save load that " +
                    "happened before this point must be adopted");
                ApEventBus.Publish(
                    ApEventType.Adopted,
                    "js",
                    "Save lifecycle wrappers installed late; adoption may be required.",
                    key: "js-late-wrappers");
            }
            catch (Exception exception)
            {
                ApLog.Exception("JS", "invalid lifecycle.install response", exception);
            }
        }
    }

    private static string BuildInstallChunk(int envId)
    {
        var builder = new System.Text.StringBuilder(4096);
        builder.Append("(function(require){\ntry {\n");
        builder.Append("globalThis.__bbee_ap_env_id = ").Append(envId).Append(";\n");

        // The runtime keeps its own install result. Feature files install after it, in
        // the same environment and with the same require, so a feature failure can never
        // take down the core runtime or its health payload.
        builder.Append("var __bbeeRuntimeJson = (function(require){\n")
            .Append(_runtimeScript)
            .Append("\n})(require);\n");

        if (!string.IsNullOrEmpty(_characterScript))
        {
            builder.Append("try {\n(function(require){\n")
                .Append(_characterScript)
                .Append("\n})(require);\n")
                .Append("} catch (__bbeeCharacterError) {\n")
                .Append("try { console.error('[AP-JS] character module install failed: ' + ")
                .Append("String((__bbeeCharacterError && (__bbeeCharacterError.stack || ")
                .Append("__bbeeCharacterError.message)) || __bbeeCharacterError)); } catch (__bbeeIgnored) {}\n")
                .Append("}\n");
        }

        if (!string.IsNullOrEmpty(_colourScript))
        {
            builder.Append("try {\n(function(require){\n")
                .Append(_colourScript)
                .Append("\n})(require);\n")
                .Append("} catch (__bbeeColourError) {\n")
                .Append("try { console.error('[AP-JS] colour module install failed: ' + ")
                .Append("String((__bbeeColourError && (__bbeeColourError.stack || ")
                .Append("__bbeeColourError.message)) || __bbeeColourError)); } catch (__bbeeIgnored) {}\n")
                .Append("}\n");
        }

        if (!string.IsNullOrEmpty(_bootstrapScript))
        {
            builder.Append("try {\n(function(require){\n")
                .Append(_bootstrapScript)
                .Append("\n})(require);\n")
                .Append("} catch (__bbeeBootstrapError) {\n")
                .Append("try { console.error('[AP-JS] bootstrap module install failed: ' + ")
                .Append("String((__bbeeBootstrapError && (__bbeeBootstrapError.stack || ")
                .Append("__bbeeBootstrapError.message)) || __bbeeBootstrapError)); } catch (__bbeeIgnored) {}\n")
                .Append("}\n");
        }

        if (!string.IsNullOrEmpty(_difficultyScript))
        {
            builder.Append("try {\n(function(require){\n")
                .Append(_difficultyScript)
                .Append("\n})(require);\n")
                .Append("} catch (__bbeeDifficultyError) {\n")
                .Append("try { console.error('[AP-JS] difficulty module install failed: ' + ")
                .Append("String((__bbeeDifficultyError && (__bbeeDifficultyError.stack || ")
                .Append("__bbeeDifficultyError.message)) || __bbeeDifficultyError)); } catch (__bbeeIgnored) {}\n")
                .Append("}\n");
        }

        if (!string.IsNullOrEmpty(_mindScript))
        {
            builder.Append("try {\n(function(require){\n")
                .Append(_mindScript)
                .Append("\n})(require);\n")
                .Append("} catch (__bbeeMindError) {\n")
                .Append("try { console.error('[AP-JS] mind module install failed: ' + ")
                .Append("String((__bbeeMindError && (__bbeeMindError.stack || ")
                .Append("__bbeeMindError.message)) || __bbeeMindError)); } catch (__bbeeIgnored) {}\n")
                .Append("}\n");
        }

        if (!string.IsNullOrEmpty(_potentialScript))
        {
            builder.Append("try {\n(function(require){\n")
                .Append(_potentialScript)
                .Append("\n})(require);\n")
                .Append("} catch (__bbeePotentialError) {\n")
                .Append("try { console.error('[AP-JS] potential module install failed: ' + ")
                .Append("String((__bbeePotentialError && (__bbeePotentialError.stack || ")
                .Append("__bbeePotentialError.message)) || __bbeePotentialError)); } catch (__bbeeIgnored) {}\n")
                .Append("}\n");
        }

        if (!string.IsNullOrEmpty(_zonesScript))
        {
            builder.Append("try {\n(function(require){\n")
                .Append(_zonesScript)
                .Append("\n})(require);\n")
                .Append("} catch (__bbeeZonesError) {\n")
                .Append("try { console.error('[AP-JS] zones module install failed: ' + ")
                .Append("String((__bbeeZonesError && (__bbeeZonesError.stack || ")
                .Append("__bbeeZonesError.message)) || __bbeeZonesError)); } catch (__bbeeIgnored) {}\n")
                .Append("}\n");
        }

        if (!string.IsNullOrEmpty(_bossesScript))
        {
            builder.Append("try {\n(function(require){\n")
                .Append(_bossesScript)
                .Append("\n})(require);\n")
                .Append("} catch (__bbeeBossesError) {\n")
                .Append("try { console.error('[AP-JS] bosses module install failed: ' + ")
                .Append("String((__bbeeBossesError && (__bbeeBossesError.stack || ")
                .Append("__bbeeBossesError.message)) || __bbeeBossesError)); } catch (__bbeeIgnored) {}\n")
                .Append("}\n");
        }

        if (!string.IsNullOrEmpty(_tacticsScript))
        {
            builder.Append("try {\n(function(require){\n")
                .Append(_tacticsScript)
                .Append("\n})(require);\n")
                .Append("} catch (__bbeeTacticsError) {\n")
                .Append("try { console.error('[AP-JS] tactics module install failed: ' + ")
                .Append("String((__bbeeTacticsError && (__bbeeTacticsError.stack || ")
                .Append("__bbeeTacticsError.message)) || __bbeeTacticsError)); } catch (__bbeeIgnored) {}\n")
                .Append("}\n");
        }

        if (!string.IsNullOrEmpty(_tacticRarityScript))
        {
            builder.Append("try {\n(function(require){\n")
                .Append(_tacticRarityScript)
                .Append("\n})(require);\n")
                .Append("} catch (__bbeeTacticRarityError) {\n")
                .Append("try { console.error('[AP-JS] tactic rarity module install failed: ' + ")
                .Append("String((__bbeeTacticRarityError && (__bbeeTacticRarityError.stack || ")
                .Append("__bbeeTacticRarityError.message)) || __bbeeTacticRarityError)); } catch (__bbeeIgnored) {}\n")
                .Append("}\n");
        }

        if (!string.IsNullOrEmpty(_trapsScript))
        {
            builder.Append("try {\n(function(require){\n")
                .Append(_trapsScript)
                .Append("\n})(require);\n")
                .Append("} catch (__bbeeTrapsError) {\n")
                .Append("try { console.error('[AP-JS] traps module install failed: ' + ")
                .Append("String((__bbeeTrapsError && (__bbeeTrapsError.stack || ")
                .Append("__bbeeTrapsError.message)) || __bbeeTrapsError)); } catch (__bbeeIgnored) {}\n")
                .Append("}\n");
        }

        if (!string.IsNullOrEmpty(_fillerScript))
        {
            builder.Append("try {\n(function(require){\n")
                .Append(_fillerScript)
                .Append("\n})(require);\n")
                .Append("} catch (__bbeeFillerError) {\n")
                .Append("try { console.error('[AP-JS] filler module install failed: ' + ")
                .Append("String((__bbeeFillerError && (__bbeeFillerError.stack || ")
                .Append("__bbeeFillerError.message)) || __bbeeFillerError)); } catch (__bbeeIgnored) {}\n")
                .Append("}\n");
        }

        if (!string.IsNullOrEmpty(_rebornScript))
        {
            builder.Append("try {\n(function(require){\n")
                .Append(_rebornScript)
                .Append("\n})(require);\n")
                .Append("} catch (__bbeeRebornError) {\n")
                .Append("try { console.error('[AP-JS] reborn module install failed: ' + ")
                .Append("String((__bbeeRebornError && (__bbeeRebornError.stack || ")
                .Append("__bbeeRebornError.message)) || __bbeeRebornError)); } catch (__bbeeIgnored) {}\n")
                .Append("}\n");
        }

        if (!string.IsNullOrEmpty(_deathLinkScript))
        {
            builder.Append("try {\n(function(require){\n")
                .Append(_deathLinkScript)
                .Append("\n})(require);\n")
                .Append("} catch (__bbeeDeathLinkError) {\n")
                .Append("try { console.error('[AP-JS] deathlink module install failed: ' + ")
                .Append("String((__bbeeDeathLinkError && (__bbeeDeathLinkError.stack || ")
                .Append("__bbeeDeathLinkError.message)) || __bbeeDeathLinkError)); } catch (__bbeeIgnored) {}\n")
                .Append("}\n");
        }

        if (!string.IsNullOrEmpty(_clearScript))
        {
            builder.Append("try {\n(function(require){\n")
                .Append(_clearScript)
                .Append("\n})(require);\n")
                .Append("} catch (__bbeeClearError) {\n")
                .Append("try { console.error('[AP-JS] clear module install failed: ' + ")
                .Append("String((__bbeeClearError && (__bbeeClearError.stack || ")
                .Append("__bbeeClearError.message)) || __bbeeClearError)); } catch (__bbeeIgnored) {}\n")
                .Append("}\n");
        }

        if (!string.IsNullOrEmpty(_adoptionScript))
        {
            builder.Append("try {\n(function(require){\n")
                .Append(_adoptionScript)
                .Append("\n})(require);\n")
                .Append("} catch (__bbeeAdoptionError) {\n")
                .Append("try { console.error('[AP-JS] adoption module install failed: ' + ")
                .Append("String((__bbeeAdoptionError && (__bbeeAdoptionError.stack || ")
                .Append("__bbeeAdoptionError.message)) || __bbeeAdoptionError)); } catch (__bbeeIgnored) {}\n")
                .Append("}\n");
        }

        builder.Append("return __bbeeRuntimeJson;\n")
            .Append("} catch (e) { return JSON.stringify({ok:false,reason:'error',error:String((e&&e.stack)||e)}); }\n")
            .Append("})(typeof require === 'function' ? require : null)");

        return builder.ToString();
    }

    // ---------------------------------------------------------------------
    // Eval plumbing
    // ---------------------------------------------------------------------

    private static JsResponse? Invoke(JsEnv env, string method, string? argsJson, int timeoutMs)
    {
        var id = Interlocked.Increment(ref _nextRequestId);
        var requestJson = BuildRequest(id, method, argsJson);
        var chunk = "globalThis.bbee.ap.host.handle(" + JsonSerializer.Serialize(requestJson) + ")";

        var started = Stopwatch.GetTimestamp();
        var response = InvokeScript(env, chunk, $"bbee_req_{id}");
        var elapsedMs = (long)((Stopwatch.GetTimestamp() - started) * 1000.0 / Stopwatch.Frequency);

        if (elapsedMs > timeoutMs)
        {
            ApLog.RateLimited(
                $"js-slow:{method}",
                TimeSpan.FromSeconds(10),
                "JS",
                $"request '{method}' took {elapsedMs}ms (budget {timeoutMs}ms) in env={env.Idx}; " +
                "Eval is synchronous and cannot be aborted");
        }

        if (response is null)
            return null;

        if (!response.Ok)
            ApLog.RateLimited(
                $"js-req-fail:{method}:{env.Idx}",
                TimeSpan.FromSeconds(10),
                "JS",
                $"request '{method}' failed in env={env.Idx}: {response.Error ?? response.Reason ?? "unknown"}");

        return response;
    }

    private static JsResponse? InvokeScript(JsEnv env, string chunk, string chunkName)
    {
        try
        {
            var raw = env.Eval<string>(chunk, chunkName);
            if (string.IsNullOrEmpty(raw))
                return null;

            return ParseResponse(raw);
        }
        catch (Exception exception)
        {
            ApLog.RateLimited(
                $"js-eval:{chunkName}:{env.Idx}",
                TimeSpan.FromSeconds(5),
                "JS",
                $"Eval failed env={env.Idx} chunk={chunkName}: {exception.GetType().Name}: {exception.Message}");
            return new JsResponse(
                false,
                null,
                $"Eval failed: {exception.Message}",
                "error",
                null,
                false,
                0,
                false,
                false,
                false);
        }
    }

    private static JsResponse? ParseResponse(string raw)
    {
        try
        {
            using var document = JsonDocument.Parse(raw);
            var root = document.RootElement;

            var ok = root.TryGetProperty("ok", out var okElement) && okElement.ValueKind == JsonValueKind.True;
            var error = GetString(root, "error");
            var reason = GetString(root, "reason");
            var version = GetString(root, "version");

            string? result = null;
            if (root.TryGetProperty("result", out var resultElement))
                result = resultElement.GetRawText();

            var already = root.TryGetProperty("already", out var alreadyElement) && alreadyElement.ValueKind == JsonValueKind.True;
            var modules = GetInt(root, "modules");
            var wrappers = root.TryGetProperty("wrappers", out var wrappersElement)
                           && wrappersElement.ValueKind == JsonValueKind.True;
            var lateInstall = root.TryGetProperty("lateInstall", out var lateElement) && lateElement.ValueKind == JsonValueKind.True;
            var bridge = root.TryGetProperty("bridge", out var bridgeElement) && bridgeElement.ValueKind == JsonValueKind.True;

            return new JsResponse(ok, result, error, reason, version, already, modules, wrappers, lateInstall, bridge);
        }
        catch (Exception exception)
        {
            ApLog.RateLimited(
                "js-parse",
                TimeSpan.FromSeconds(10),
                "JS",
                $"invalid JSON from JS: {exception.Message}; raw={Truncate(raw, 240)}");
            return null;
        }
    }

    private static string BuildRequest(long id, string method, string? argsJson)
    {
        using var buffer = new System.IO.MemoryStream();
        using (var writer = new Utf8JsonWriter(buffer))
        {
            writer.WriteStartObject();
            writer.WriteNumber("id", id);
            writer.WriteString("method", method ?? string.Empty);
            if (!string.IsNullOrEmpty(argsJson))
            {
                writer.WritePropertyName("args");
                using var argsDocument = JsonDocument.Parse(argsJson);
                argsDocument.RootElement.WriteTo(writer);
            }

            writer.WriteEndObject();
        }

        return System.Text.Encoding.UTF8.GetString(buffer.ToArray());
    }

    private static List<JsEnv> ResolveEnvs()
    {
        var result = new List<JsEnv>();
        try
        {
            var envs = JsEnv.jsEnvs;
            if (envs == null)
                return result;

            var count = envs.Count;
            for (var index = 0; index < count; index++)
            {
                var env = envs[index];
                if (env != null)
                    result.Add(env);
            }
        }
        catch (Exception exception)
        {
            ApLog.RateLimited(
                "js-envs-resolve",
                TimeSpan.FromSeconds(10),
                "JS",
                $"cannot read JsEnv.jsEnvs: {exception.GetType().Name}: {exception.Message}");
        }

        return result;
    }

    private static void DrainJsEvents()
    {
        _drainRequested = false;

        foreach (var raw in RequestAll("events.drain"))
        {
            try
            {
                using var document = JsonDocument.Parse(raw);
                if (document.RootElement.ValueKind != JsonValueKind.Array)
                    continue;

                foreach (var element in document.RootElement.EnumerateArray())
                {
                    var typeText = GetString(element, "type") ?? "Error";
                    var message = GetString(element, "message") ?? string.Empty;
                    var key = GetString(element, "key");
                    var json = GetString(element, "json");
                    var type = Enum.TryParse<ApEventType>(typeText, true, out var parsed)
                        ? parsed
                        : ApEventType.Error;

                    // Lifecycle has a fast direct channel; when it fell back to the
                    // outbox, apply its payload here before publishing a single event.
                    if ((type == ApEventType.SaveLoaded || type == ApEventType.SaveUnloaded)
                        && !string.IsNullOrEmpty(json))
                    {
                        OnJsSaveState(json);
                        continue;
                    }

                    ApEventBus.Publish(type, "js", message, key, json);
                }
            }
            catch (Exception exception)
            {
                ApLog.Exception("JS", "failed to parse drained JS events", exception);
            }
        }
    }

    private static void RegisterBridgeType()
    {
        try
        {
            if (!ClassInjector.IsTypeRegisteredInIl2Cpp<ApJsBridgeResult>())
                ClassInjector.RegisterTypeInIl2Cpp<ApJsBridgeResult>();

            BridgeTypeRegistered = true;
            ApLog.Info("JS", "C# result bridge registered (ApJsBridgeResult)");
        }
        catch (Exception exception)
        {
            BridgeTypeRegistered = false;
            ApLog.Warn(
                "JS",
                "ClassInjector registration failed; JS events fall back to the 1 Hz " +
                $"Eval outbox drain: {exception.GetType().Name}: {exception.Message}");
        }
    }

    private static string? GetString(JsonElement element, string property)
        => element.TryGetProperty(property, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;

    private static int GetInt(JsonElement element, string property)
        => element.TryGetProperty(property, out var value) && value.TryGetInt32(out var number) ? number : 0;

    private static string Truncate(string value, int max)
        => value.Length <= max ? value : value[..max] + "...";

    private sealed class EnvFailure
    {
        public int Count;
        public long RetryAt;
        public string LastError = string.Empty;
        public bool PublishedError;
    }

    private sealed record JsResponse(
        bool Ok,
        string? Result,
        string? Error,
        string? Reason,
        string? Version,
        bool Already,
        int ModuleCount,
        bool WrappersInstalled,
        bool LateInstall,
        bool Bridge);
}

/// <summary>
/// Static entry points called by <c>bbee_runtime.js</c> through Puerts' <c>csharp</c>
/// module. <see cref="ClassInjector"/> makes the type visible to IL2CPP; every method
/// is a no-op-safe queue push so a JS callback never runs game logic on an unexpected
/// thread. The class derives from <see cref="Il2CppSystem.Object"/> because IL2CPP
/// cannot inject a type whose base is a plain managed <c>System.Object</c>.
/// </summary>
public sealed class ApJsBridgeResult : Il2CppSystem.Object
{
    public ApJsBridgeResult()
    {
    }

    /// <summary>Wake-up signal: the C# pump drains the JS outbox on the next tick.</summary>
    public static void Push(string payload) => ApJsBridge.OnJsPush(payload);

    /// <summary>Immediate lifecycle signal (<c>TsDataSaveManager.LoadData/UnloadData</c>).</summary>
    public static void SaveState(string payload) => ApJsBridge.OnJsSaveState(payload);

    /// <summary>Install/health result, used by the bridge for late-install detection.</summary>
    public static void Runtime(string payload) => ApJsBridge.OnJsRuntime(payload);

    /// <summary>Bridge logger; routes through <see cref="ApLog"/> categories.</summary>
    public static void Log(string level, string message) => ApJsBridge.OnJsLog(level, message);

    /// <summary>
    /// Fallback dialog result channel used when the dedicated UI bridge type is not
    /// visible to Puerts. Keeps a native dialog from waiting for its C# timeout.
    /// </summary>
    public static void DialogResult(string requestId, bool ok)
        => ApUiBridge.OnDialogResult(requestId, ok);

    /// <summary>
    /// Synchronous starting-character decision used by <c>js/bbee_characters.js</c>
    /// at the login seam (#75). The JS side passes the plan/ledger/owned facts; the
    /// rule and the DLC entitlement check stay in C#. Returns a compact JSON result.
    /// </summary>
    public static string CharacterPolicy(string requestJson)
        => ApCharacterPolicy.Evaluate(requestJson);

    /// <summary>
    /// Synchronous bootstrap decision used by <c>js/bbee_bootstrap.js</c> at the login
    /// seam and on the post-login ensure pass (#86). The JS side gathers the gameplay
    /// facts; the decision table and its unit tests live in
    /// <see cref="ApBootstrapPolicy"/>.
    /// </summary>
    public static string BootstrapPolicy(string requestJson)
        => ApBootstrapPolicy.Evaluate(requestJson);

    /// <summary>
    /// Synchronous trap decision used by <c>js/bbee_traps.js</c> when the injected bridge
    /// is visible (#79). The JS module has a local mirror, so an unreachable bridge
    /// degrades to the same rules instead of dropping traps.
    /// </summary>
    public static string TrapPolicy(string requestJson)
        => ApTrapPolicyBridge.Policy(requestJson);

    /// <summary>
    /// Synchronous trap ledger commit used by <c>js/bbee_traps.js</c> when visible. The
    /// JS module also publishes a <c>TrapState</c> event as the fallback path.
    /// </summary>
    public static bool TrapCommit(string stateJson)
        => ApTrapPolicyBridge.Commit(stateJson);

    /// <summary>
    /// Synchronous boss-route commit used by <c>js/bbee_bosses.js</c> at session start
    /// (#186). The JS module also publishes a <c>BossRoute</c> event as the fallback path.
    /// </summary>
    public static bool BossRouteCommit(string routeJson)
        => ApItemApplier.ApplyBossRoute(routeJson, out _);

    /// <summary>
    /// Synchronous filler decision used by <c>js/bbee_filler.js</c> when the injected
    /// bridge is visible (#80). The JS module has a local mirror, so an unreachable bridge
    /// degrades to the same rules instead of dropping or double-applying a receipt.
    /// </summary>
    public static string FillerPolicy(string requestJson)
        => ApFillerPolicy.Evaluate(requestJson, ApFillerAmountsShared.Current);
}
