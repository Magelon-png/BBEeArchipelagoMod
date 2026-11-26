using System;
using System.IO;
using BbEeArchipelagoMod.Config;
using BbEeArchipelagoMod.Runtime;
using NOAH.Asset;

namespace BbEeArchipelagoMod.Saves;

/// <summary>Lifecycle state of the <c>Ap/&lt;seed&gt;/</c> save namespace.</summary>
public enum ApSaveState
{
    /// <summary>AP mode is off; the vanilla save tree is untouched.</summary>
    Disabled,

    /// <summary>Armed and waiting for <c>GameGlobal.IsReady</c> to bootstrap the tree.</summary>
    Pending,

    /// <summary>Namespace bootstrapped and consistent; AP state may be applied.</summary>
    Ready,

    /// <summary>Save files exist without a sidecar; adoption is required before AP state.</summary>
    Foreign,

    /// <summary>The namespace cannot be used safely; no item or check may be applied.</summary>
    Blocked
}

/// <summary>
/// Owns the per-seed save namespace: bootstrap, sidecar provenance, the foreign-save
/// guard and the last-known-good copy taken before the first save after a game
/// version change (issue #71, discovery 06 §4.2–§4.4/§5).
/// </summary>
public static class ApSaveIsolation
{
    private const int BootstrapRetryMilliseconds = 250;
    private const int GameVersionRetryLogSeconds = 60;

    private static readonly object Sync = new();

    private static bool _initialized;
    private static bool _bootstrapped;
    private static long _lastBootstrapAttempt;

    public static ApSaveState State { get; private set; } = ApSaveState.Disabled;

    /// <summary>Human-readable reason for the current <see cref="ApSaveState.Blocked"/>.</summary>
    public static string BlockReason { get; private set; } = string.Empty;

    /// <summary>Resolved <c>&lt;account&gt;/Ap/&lt;seed&gt;/</c> folder, or empty before bootstrap.</summary>
    public static string ApRoot { get; private set; } = string.Empty;

    /// <summary>Game version observed at bootstrap, or empty when unavailable.</summary>
    public static string GameVersion { get; private set; } = string.Empty;

    /// <summary>True when the save tree needs explicit adoption before AP state is applied.</summary>
    public static bool RequiresAdoption => State == ApSaveState.Foreign;

    /// <summary>Gate used by the ledger/applier: only a consistent namespace may be mutated.</summary>
    public static bool IsSafeForApState => State == ApSaveState.Ready;

    /// <summary>Message for the eventual blocking dialog (#88); empty when not blocked.</summary>
    public static string BlockingMessage
        => State == ApSaveState.Blocked
            ? $"AP save isolation is blocked: {BlockReason}"
            : string.Empty;

    /// <summary>
    /// Boot-time decision. Runs after <see cref="ApMode.Initialize"/> and before the
    /// game resolves account paths. Invalid seeds disable the rewrite and block the mod
    /// instead of silently falling back to the vanilla tree.
    /// </summary>
    public static void Initialize()
    {
        lock (Sync)
        {
            if (_initialized)
                return;

            _initialized = true;

            if (!ApMode.Enabled)
            {
                State = ApSaveState.Disabled;
                ApLog.Info("Save", "AP mode disabled; vanilla save paths remain active.");
                return;
            }

            if (!ApMode.IsArmed)
            {
                Block($"configured seed is unusable ({ApMode.InvalidReason})");
                return;
            }

            if (!ApSavePaths.Configure(ApMode.Seed, out var reason))
            {
                Block(reason);
                return;
            }

            State = ApSaveState.Pending;
            ApLog.Info(
                "Save",
                $"waiting for GameGlobal.IsReady to bootstrap {ApSavePaths.RelativeRoot} " +
                "(vanilla Save/PlayerData stay untouched).");
        }
    }

    /// <summary>
    /// Called from the Unity main thread. Retries the bootstrap until the account root
    /// is ready; cheap while the state is not <see cref="ApSaveState.Pending"/>.
    /// </summary>
    public static void Tick()
    {
        if (!_initialized || _bootstrapped || State != ApSaveState.Pending)
            return;

        var now = Environment.TickCount64;
        if (now - _lastBootstrapAttempt < BootstrapRetryMilliseconds)
            return;

        _lastBootstrapAttempt = now;

        try
        {
            TryBootstrap();
        }
        catch (Exception exception)
        {
            _bootstrapped = true;
            Block($"bootstrap failed: {exception.GetType().Name}: {exception.Message}");
        }
    }

    /// <summary>
    /// Validates the seed reported by the AP server before any item or check is
    /// applied. A mismatch is a connection-level block; the namespace itself is fine.
    /// </summary>
    public static bool ValidateConnectedSeed(string? connectedSeed, out string reason)
    {
        if (!ApMode.Enabled)
        {
            reason = "AP mode is disabled";
            return false;
        }

        if (!ApMode.IsArmed)
        {
            reason = $"the configured seed is unusable ({ApMode.InvalidReason})";
            return false;
        }

        if (State != ApSaveState.Ready && State != ApSaveState.Foreign)
        {
            reason = $"the save namespace is {State} ({BlockReason})";
            return false;
        }

        var normalized = (connectedSeed ?? string.Empty).Trim();
        if (!string.Equals(normalized, ApMode.Seed, StringComparison.Ordinal))
        {
            reason =
                $"connected seed '{normalized}' does not match the configured seed '{ApMode.Seed}'";
            ApLog.Error("Save", $"BLOCKED: {reason}. No item or check will be applied.");
            return false;
        }

        reason = string.Empty;
        return true;
    }

    /// <summary>
    /// Records a successful login in the sidecar for support/diagnostics. The ledger
    /// stays authoritative; this never creates a sidecar for a foreign tree.
    /// </summary>
    public static bool RecordSession(string? slotKey, string? slotName, int team)
    {
        if (State != ApSaveState.Ready || string.IsNullOrEmpty(ApRoot))
        {
            ApLog.Warn(
                "Save",
                $"session not recorded: namespace is {State} ({BlockReason}).");
            return false;
        }

        var load = ApSessionSidecar.Load(ApRoot, ApMode.Seed);
        if (load.Status != ApSidecarStatus.Ok || load.File == null)
        {
            ApLog.Warn("Save", $"session not recorded: sidecar is {load.Status} ({load.Detail}).");
            return false;
        }

        ApSessionSidecar.RecordSlot(load.File, slotKey, slotName, team);
        if (!ApSessionSidecar.Write(ApRoot, load.File))
        {
            ApLog.Warn("Save", "session not recorded: sidecar write failed.");
            return false;
        }

        return true;
    }

    /// <summary>
    /// Records the login identity (#72) in <c>ap-session.json</c>: game, slot name,
    /// team, AP slot and world version. Only a Ready namespace may be written; a
    /// foreign tree is owned by adoption (#90). The game save slot is optional because
    /// the client can connect before a save is chosen.
    /// </summary>
    public static bool RecordSessionIdentity(
        string? game,
        string? slotName,
        int team,
        int slot,
        string? worldVersion,
        string? gameSaveSlot)
    {
        if (State != ApSaveState.Ready || string.IsNullOrEmpty(ApRoot))
        {
            ApLog.Warn(
                "Save",
                $"session identity not recorded: namespace is {State} ({BlockReason}).");
            return false;
        }

        var load = ApSessionSidecar.Load(ApRoot, ApMode.Seed);
        if (load.Status != ApSidecarStatus.Ok || load.File == null)
        {
            ApLog.Warn(
                "Save",
                $"session identity not recorded: sidecar is {load.Status} ({load.Detail}).");
            return false;
        }

        var file = load.File;
        file.Game = game ?? string.Empty;
        file.SlotName = slotName ?? string.Empty;
        file.Team = team;
        file.Slot = slot;
        file.WorldVersion = string.IsNullOrEmpty(worldVersion) ? null : worldVersion;

        if (!string.IsNullOrEmpty(gameSaveSlot))
            ApSessionSidecar.RecordSlot(file, gameSaveSlot, slotName, team);

        if (!ApSessionSidecar.Write(ApRoot, file))
        {
            ApLog.Warn("Save", "session identity not recorded: sidecar write failed.");
            return false;
        }

        ApLog.Info(
            "Save",
            $"session identity recorded: game={file.Game} slot={file.SlotName} " +
            $"team={team} apSlot={slot} world={(string.IsNullOrEmpty(worldVersion) ? "<unset>" : worldVersion)}");
        return true;
    }

    /// <summary>Called when the save-path hook cannot be installed.</summary>
    public static void NotifyHookUnavailable(string reason) => Block(reason);

    /// <summary>
    /// Called by adoption (#90) after explicit user consent, when the namespace was
    /// detected as foreign. Creates the sidecar without touching the saves.
    /// </summary>
    public static bool AcceptForeignNamespace()
    {
        if (State == ApSaveState.Ready)
            return true;

        if (State != ApSaveState.Foreign || string.IsNullOrEmpty(ApRoot))
        {
            ApLog.Warn(
                "Save",
                $"cannot adopt a {State} namespace ({BlockReason}).");
            return false;
        }

        var created = ApSessionSidecar.Create(ApMode.Seed, GameVersion);
        if (!ApSessionSidecar.Write(ApRoot, created))
        {
            Block($"cannot write {ApSessionSidecar.FileName} while adopting {ApRoot}.");
            return false;
        }

        State = ApSaveState.Ready;
        ApLog.Info("Save", $"namespace adopted: {ApRoot} (seed '{ApMode.Seed}').");
        return true;
    }

    /// <summary>Plugin unload cleanup. The Harmony patches are removed separately.</summary>
    public static void Shutdown()
    {
        lock (Sync)
        {
            _initialized = false;
            _bootstrapped = false;
            State = ApSaveState.Disabled;
            BlockReason = string.Empty;
            ApRoot = string.Empty;
            GameVersion = string.Empty;
            ApSavePaths.Reset();
        }
    }

    private static void TryBootstrap()
    {
        if (!IsGameReady())
            return;

        if (!ApSavePaths.TryResolveApRoot(out var apRoot))
        {
            ApLog.RateLimited(
                "save-bootstrap-root",
                TimeSpan.FromSeconds(GameVersionRetryLogSeconds),
                "Save",
                "account root is not resolvable yet; will retry.");
            return;
        }

        ApRoot = apRoot;
        _bootstrapped = true;

        try
        {
            Directory.CreateDirectory(Path.Combine(apRoot, "Save"));
            Directory.CreateDirectory(Path.Combine(apRoot, "Backup"));
            Directory.CreateDirectory(Path.Combine(apRoot, "ColdBackup"));
        }
        catch (Exception exception)
        {
            Block($"cannot create the AP save tree at {apRoot}: {exception.Message}");
            return;
        }

        GameVersion = DetectGameVersion();
        BootstrapNamespace(apRoot);
    }

    private static void BootstrapNamespace(string apRoot)
    {
        var load = ApSessionSidecar.Load(apRoot, ApMode.Seed);

        switch (load.Status)
        {
            case ApSidecarStatus.Missing:
                BootstrapMissingSidecar(apRoot);
                return;

            case ApSidecarStatus.Corrupt:
                Block($"ap-session.json is corrupt: {load.Detail}");
                return;

            case ApSidecarStatus.UnsupportedSchema:
                Block(
                    $"ap-session.json was written by a newer plugin: {load.Detail}. " +
                    "Use a matching plugin version or back up the seed folder.");
                return;

            case ApSidecarStatus.SeedMismatch:
                Block(
                    $"{load.Detail}. The folder was renamed/moved or another seed wrote it; " +
                    "the save tree was not touched.");
                return;

            case ApSidecarStatus.Ok when load.File != null:
                ApplyGameVersion(apRoot, load.File);
                State = ApSaveState.Ready;
                ApLog.Info(
                    "Save",
                    $"namespace ready: {apRoot} (seed '{ApMode.Seed}', " +
                    $"game={DescribeVersion(GameVersion)}, slots={load.File.Slots.Count}, " +
                    $"sidecar={ApSessionSidecar.FileName}).");
                return;

            default:
                Block($"unexpected sidecar state {load.Status}.");
                return;
        }
    }

    private static void BootstrapMissingSidecar(string apRoot)
    {
        if (HasSlotFiles(apRoot))
        {
            State = ApSaveState.Foreign;
            ApLog.Error(
                "Save",
                $"FOREIGN: {apRoot} contains save slots but no {ApSessionSidecar.FileName}. " +
                "This is an imported or pre-isolation save; adoption is required before any " +
                "AP item or check is applied. The save tree was not modified.");
            return;
        }

        var created = ApSessionSidecar.Create(ApMode.Seed, GameVersion);
        if (!ApSessionSidecar.Write(apRoot, created))
        {
            Block($"cannot create {ApSessionSidecar.FileName} in {apRoot}.");
            return;
        }

        State = ApSaveState.Ready;
        ApLog.Info(
            "Save",
            $"namespace ready: {apRoot} (seed '{ApMode.Seed}', " +
            $"game={DescribeVersion(GameVersion)}, sidecar created).");
    }

    private static void ApplyGameVersion(string apRoot, ApSessionFile file)
    {
        if (string.IsNullOrEmpty(GameVersion))
        {
            ApLog.RateLimited(
                "save-game-version-unknown",
                TimeSpan.FromSeconds(GameVersionRetryLogSeconds),
                "Save",
                "game version is unavailable; the last-known-good version check is deferred.");
            return;
        }

        if (string.IsNullOrEmpty(file.GameVersion))
        {
            file.GameVersion = GameVersion;
            ApSessionSidecar.Write(apRoot, file);
            ApLog.Info("Save", $"recorded game version {GameVersion} in the sidecar.");
            return;
        }

        if (string.Equals(file.GameVersion, GameVersion, StringComparison.Ordinal))
            return;

        var previous = file.GameVersion;

        if (HasSlotFiles(apRoot))
        {
            if (!TryCreateLastKnownGoodCopy(apRoot, previous))
            {
                ApLog.Warn(
                    "Save",
                    $"game version changed {previous} -> {GameVersion}, but the " +
                    "last-known-good copy failed. The sidecar version is left unchanged " +
                    "so the copy is retried on the next launch.");
                return;
            }

            file.LastKnownGoodVersion = previous;
            file.LastKnownGoodAt = ApSessionSidecar.UtcNow();
        }

        file.GameVersion = GameVersion;
        if (!ApSessionSidecar.Write(apRoot, file))
        {
            ApLog.Warn("Save", "could not persist the new game version in the sidecar.");
            return;
        }

        ApLog.Info("Save", $"game version changed {previous} -> {GameVersion}; sidecar updated.");
    }

    /// <summary>
    /// Copies the current save tree next to the saves before the first write after a
    /// game update. The game's own backup/repair only covers corruption, not a format
    /// change, so this is the recovery point (discovery 06 §2.6/§5).
    /// </summary>
    private static bool TryCreateLastKnownGoodCopy(string apRoot, string previousVersion)
    {
        var stamp = DateTime.UtcNow.ToString("yyyyMMddTHHmmssZ");
        var destination = Path.Combine(apRoot, "LastKnownGood", stamp);

        try
        {
            Directory.CreateDirectory(destination);

            var saveSource = Path.Combine(apRoot, "Save");
            if (Directory.Exists(saveSource))
                CopyDirectory(saveSource, Path.Combine(destination, "Save"));

            CopyFileIfExists(Path.Combine(apRoot, "PlayerData"), Path.Combine(destination, "PlayerData"));
            CopyFileIfExists(
                Path.Combine(apRoot, ApSessionSidecar.FileName),
                Path.Combine(destination, ApSessionSidecar.FileName));

            ApLog.Info(
                "Save",
                $"last-known-good copy before version change {previousVersion} -> {GameVersion}: " +
                destination);
            return true;
        }
        catch (Exception exception)
        {
            ApLog.Exception("Save", $"last-known-good copy failed ({destination})", exception);
            return false;
        }
    }

    private static bool IsGameReady()
    {
        try
        {
            var game = global::GameGlobal.Instance;
            return game != null && game.IsReady;
        }
        catch
        {
            // The singleton is not initialized yet; retry on the next tick.
            return false;
        }
    }

    private static string DetectGameVersion()
    {
        try
        {
            return AssetManagerBase.Instance?.FullVersion ?? string.Empty;
        }
        catch
        {
            return string.Empty;
        }
    }

    private static bool HasSlotFiles(string apRoot)
    {
        var saveDirectory = Path.Combine(apRoot, "Save");

        try
        {
            if (!Directory.Exists(saveDirectory))
                return false;

            foreach (var path in Directory.EnumerateFiles(saveDirectory))
            {
                var name = Path.GetFileName(path);

                // SafeRead falls back to "<slot>.bak"; treat it as the same slot.
                if (name.EndsWith(".bak", StringComparison.OrdinalIgnoreCase))
                    name = name[..^4];

                // Slot files are "1".."10" with no extension. Save/CloudData and the
                // game's cloud copies under Save/Backup are not slot files.
                if (int.TryParse(name, out var slot) && slot is >= 1 and <= 10)
                    return true;
            }
        }
        catch (Exception exception)
        {
            ApLog.Exception("Save", $"failed to enumerate {saveDirectory}", exception);
        }

        return false;
    }

    private static void CopyDirectory(string source, string destination)
    {
        foreach (var path in Directory.EnumerateDirectories(source, "*", SearchOption.AllDirectories))
        {
            var relative = Path.GetRelativePath(source, path);
            Directory.CreateDirectory(Path.Combine(destination, relative));
        }

        foreach (var path in Directory.EnumerateFiles(source, "*", SearchOption.AllDirectories))
        {
            var relative = Path.GetRelativePath(source, path);
            var target = Path.Combine(destination, relative);
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Copy(path, target, true);
        }
    }

    private static void CopyFileIfExists(string source, string destination)
    {
        if (File.Exists(source))
            File.Copy(source, destination, true);
    }

    private static string DescribeVersion(string version)
        => string.IsNullOrEmpty(version) ? "<unknown>" : version;

    private static void Block(string reason)
    {
        State = ApSaveState.Blocked;
        BlockReason = reason;
        ApLog.Error("Save", $"BLOCKED: {reason}");
    }
}
