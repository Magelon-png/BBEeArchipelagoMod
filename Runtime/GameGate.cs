using System;
using System.Text.Json;
using BbEeArchipelagoMod.Config;
using BbEeArchipelagoMod.Saves;
using GamePlay;

namespace BbEeArchipelagoMod.Runtime;

/// <summary>
/// The mod's single game gate (#70). C# answers the per-battle question (the exact
/// <see cref="BattleContextBase.BattleJsClass"/>) and the JS runtime answers the
/// wider per-run question (<c>BattleBreedRun.SilentInstance</c> and the run base),
/// refreshed at 1 Hz. Only an <b>individual</b> Breed run passes; Co-op
/// (<c>BattleCoopBreed</c>) and Team are excluded.
/// </summary>
public static class GameGate
{
    public const string IndividualBreedBattleClass = "GamePlay/Battle/BattleBreed";
    public const string CoopBreedBattleClass = "GamePlay/Battle/BattleCoopBreed";
    public const string TeamBreedBattleClass = "GamePlay/Battle/BattleTeamBreed";

    private const int JsPollIntervalMs = 1000;

    private static long _nextJsPollAt;
    private static JsGateSnapshot _js = JsGateSnapshot.Empty;

    /// <summary><c>GameGlobal.IsReady</c>; safe before the singleton exists.</summary>
    public static bool IsGameReady
    {
        get
        {
            try
            {
                var game = global::GameGlobal.Instance;
                return game != null && game.IsReady;
            }
            catch
            {
                return false;
            }
        }
    }

    /// <summary>AP mode is enabled and the seed was valid at boot.</summary>
    public static bool IsApMode => ApMode.IsArmed;

    /// <summary>
    /// The complete AP gate: mode armed, save namespace ready, a save loaded, the JS
    /// runtime healthy, and no blocking install error. Feature modules must consult
    /// this before mutating game state.
    /// </summary>
    public static bool IsSafeForApState
        => ApMode.IsArmed
           && ApSaveIsolation.IsSafeForApState
           && IsSaveLoaded
           && ApJsBridge.IsReady
           && ApJsBridge.BlockingError == null;

    public static bool IsSaveLoaded { get; private set; }
    public static bool? IsNewSave { get; private set; }
    public static string SaveSlot { get; private set; } = string.Empty;

    /// <summary>Increments on every save load/unload; feature scopes use it to re-adopt.</summary>
    public static int SaveGeneration { get; private set; }

    /// <summary>The exact game dispatch key for the current battle, or empty.</summary>
    public static string BattleClass
    {
        get
        {
            try
            {
                var battle = BattleBase.Cur;
                var context = battle?.BattleContextBase;
                return context?.BattleJsClass ?? string.Empty;
            }
            catch
            {
                // Battle teardown can invalidate the IL2CPP object between the checks.
                return string.Empty;
            }
        }
    }

    public static bool IsIndividualBreedBattle
        => string.Equals(BattleClass, IndividualBreedBattleClass, StringComparison.Ordinal);

    public static bool IsCoopBreedBattle
        => string.Equals(BattleClass, CoopBreedBattleClass, StringComparison.Ordinal);

    public static bool IsTeamBreedBattle
        => string.Equals(BattleClass, TeamBreedBattleClass, StringComparison.Ordinal);

    /// <summary>
    /// Individual Breed, either in a battle (C# string) or in the run scope before the
    /// first room / in a rest room (JS singleton). Co-op and Team never pass.
    /// </summary>
    public static bool IsIndividualBreedRun
        => IsIndividualBreedBattle || _js.Individual;

    /// <summary>True for a run-scope object of any Breed flavor (diagnostics only).</summary>
    public static bool IsAnyBreedRun
        => _js.BreedRunBase || _js.BreedRun || _js.CoopRun || _js.TeamRun || BattleClass.Contains("Breed", StringComparison.Ordinal);

    public static bool IsCoopBreedRun => IsCoopBreedBattle || _js.CoopRun;
    public static bool IsTeamBreedRun => IsTeamBreedBattle || _js.TeamRun;

    public static GameGateSnapshot Current => new(
        BattleClass: BattleClass,
        InBreedBattle: IsIndividualBreedBattle,
        IndividualRun: _js.Individual,
        BreedRun: _js.BreedRun,
        BreedRunBase: _js.BreedRunBase,
        CoopRun: _js.CoopRun,
        TeamRun: _js.TeamRun,
        ActorId: _js.ActorId,
        DungeonId: _js.DungeonId,
        PhaseIndex: _js.PhaseIndex,
        PhaseFinished: _js.PhaseFinished,
        ModeId: _js.ModeId,
        SaveLoaded: IsSaveLoaded,
        IsNewSave: IsNewSave,
        SaveSlot: SaveSlot,
        GameReady: IsGameReady,
        JsReady: ApJsBridge.IsReady);

    /// <summary>Main-thread pump: refreshes the JS run snapshot once per second.</summary>
    public static void Tick()
    {
        if (!ApRuntimeHost.IsMainThread)
        {
            ApRuntimeHost.Post(Tick);
            return;
        }

        var now = Environment.TickCount64;
        if (now < _nextJsPollAt)
            return;

        _nextJsPollAt = now + JsPollIntervalMs;
        if (!ApJsBridge.IsReady)
        {
            _js = JsGateSnapshot.Empty;
            return;
        }

        // Multiple envs may answer; the game env is the one that reports a live run.
        var payloads = ApJsBridge.RequestAll("gate.snapshot");
        var candidate = JsGateSnapshot.Empty;
        var found = false;

        foreach (var payload in payloads)
        {
            var parsed = ParseSnapshot(payload);
            if (!found)
            {
                candidate = parsed;
                found = true;
            }

            if (parsed.BreedRun || parsed.BreedRunBase || parsed.CoopRun || parsed.TeamRun)
            {
                candidate = parsed;
                found = true;
                break;
            }
        }

        _js = found ? candidate : JsGateSnapshot.Empty;
    }

    /// <summary>Forces the next <see cref="Tick"/> to refresh (scene change).</summary>
    public static void Invalidate()
    {
        _nextJsPollAt = 0;
        if (!ApRuntimeHost.IsMainThread)
            ApRuntimeHost.Post(Invalidate);
    }

    internal static void OnSaveLoaded(bool? isNew, string slot)
    {
        IsSaveLoaded = true;
        IsNewSave = isNew;
        SaveSlot = slot ?? string.Empty;
        SaveGeneration++;
        _nextJsPollAt = 0;

        ApLog.Info(
            "Gate",
            $"save loaded isNew={(isNew.HasValue ? isNew.Value.ToString() : "<unknown>")} " +
            $"slot={(string.IsNullOrEmpty(SaveSlot) ? "<unset>" : SaveSlot)}");

        ApEventBus.Publish(
            ApEventType.SaveLoaded,
            "js",
            $"Save loaded (isNew={(isNew.HasValue ? isNew.Value.ToString() : "unknown")}).",
            json: BuildSavePayload());

        ApWatchers.OnSaveLoaded(isNew == true);
    }

    internal static void OnSaveUnloaded(string slot)
    {
        IsSaveLoaded = false;
        IsNewSave = null;
        SaveSlot = slot ?? string.Empty;
        SaveGeneration++;
        _js = JsGateSnapshot.Empty;
        _nextJsPollAt = 0;

        ApLog.Info("Gate", "save unloaded");
        ApEventBus.Publish(ApEventType.SaveUnloaded, "js", "Save unloaded.", json: BuildSavePayload());
        ApWatchers.OnSaveUnloaded();
    }

    public static void Shutdown()
    {
        IsSaveLoaded = false;
        IsNewSave = null;
        SaveSlot = string.Empty;
        _js = JsGateSnapshot.Empty;
        _nextJsPollAt = 0;
    }

    public static string Describe()
    {
        var snapshot = Current;
        return $"breedBattle={snapshot.InBreedBattle} individualRun={snapshot.IndividualRun} " +
               $"runBase={snapshot.BreedRunBase} coop={snapshot.CoopRun} team={snapshot.TeamRun} " +
               $"actor={snapshot.ActorId} dungeon={snapshot.DungeonId} " +
               $"phase={snapshot.PhaseIndex} mode={snapshot.ModeId} " +
               $"saveLoaded={snapshot.SaveLoaded}";
    }

    private static string BuildSavePayload()
        => JsonSerializer.Serialize(new
        {
            loaded = IsSaveLoaded,
            isNew = IsNewSave,
            slot = SaveSlot
        });

    private static JsGateSnapshot ParseSnapshot(string payload)
    {
        try
        {
            using var document = JsonDocument.Parse(payload);
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
                return JsGateSnapshot.Empty;

            return new JsGateSnapshot(
                BreedRun: GetBool(root, "breedRun"),
                BreedRunBase: GetBool(root, "breedRunBase"),
                CoopRun: GetBool(root, "coopRun"),
                TeamRun: GetBool(root, "teamRun"),
                Individual: GetBool(root, "individual"),
                ActorId: GetInt(root, "actorId"),
                DungeonId: GetInt(root, "dungeonId"),
                PhaseIndex: GetInt(root, "phaseIndex", -1),
                PhaseFinished: GetBool(root, "phaseFinished"),
                ModeId: GetInt(root, "modeId", -1));
        }
        catch (Exception exception)
        {
            ApLog.RateLimited(
                "gate-snapshot",
                TimeSpan.FromSeconds(10),
                "Gate",
                $"invalid JS gate snapshot: {exception.GetType().Name}: {exception.Message}");
            return JsGateSnapshot.Empty;
        }
    }

    private static bool GetBool(JsonElement element, string property)
        => element.TryGetProperty(property, out var value) && value.ValueKind == JsonValueKind.True;

    private static int GetInt(JsonElement element, string property, int fallback = 0)
        => element.TryGetProperty(property, out var value) && value.TryGetInt32(out var number) ? number : fallback;

    private sealed record JsGateSnapshot(
        bool BreedRun,
        bool BreedRunBase,
        bool CoopRun,
        bool TeamRun,
        bool Individual,
        int ActorId,
        int DungeonId,
        int PhaseIndex,
        bool PhaseFinished,
        int ModeId)
    {
        public static readonly JsGateSnapshot Empty = new(false, false, false, false, false, 0, 0, -1, false, -1);
    }
}

/// <summary>Immutable snapshot shared by watchers, the item applier and the UI.</summary>
public sealed record GameGateSnapshot(
    string BattleClass,
    bool InBreedBattle,
    bool IndividualRun,
    bool BreedRun,
    bool BreedRunBase,
    bool CoopRun,
    bool TeamRun,
    int ActorId,
    int DungeonId,
    int PhaseIndex,
    bool PhaseFinished,
    int ModeId,
    bool SaveLoaded,
    bool? IsNewSave,
    string SaveSlot,
    bool GameReady,
    bool JsReady)
{
    public bool InIndividualBreed => InBreedBattle || IndividualRun;
}
