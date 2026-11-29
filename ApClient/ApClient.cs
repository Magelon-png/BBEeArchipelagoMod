using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Archipelago.MultiClient.Net;
using Archipelago.MultiClient.Net.Enums;
using Archipelago.MultiClient.Net.Models;
using Archipelago.MultiClient.Net.Packets;
using BbEeArchipelagoMod.Config;
using BbEeArchipelagoMod.Dlc;
using BbEeArchipelagoMod.Items;
using BbEeArchipelagoMod.Runtime;
using BbEeArchipelagoMod.Saves;
using BbEeArchipelagoMod.UI;
using Newtonsoft.Json.Linq;

namespace BbEeArchipelagoMod.Client;

/// <summary>
/// Production Archipelago client facade (issue #72). It owns the state machine, the
/// connect worker, the packet inbox, the sender worker and the reconnect policy. The
/// raw <see cref="ArchipelagoSession"/> is never exposed: consumers use
/// <see cref="IApClient"/> and <see cref="ISessionInfo"/>, and receive state through
/// the #70 event bus.
/// </summary>
public sealed class ApClient : IApClient
{
    private static readonly int[] BackoffSequence = { 1, 2, 4, 8, 15, 30 };
    private const int InboxCapacity = 4096;
    private const int BufferedPacketCapacity = 4096;
    private const int MaxChecksPerPacket = 500;
    private const int ReplayWindowMilliseconds = 3000;

    private static ApClient? _instance;

    public static IApClient? Current => _instance;

    private readonly ApClientConfig _config;
    private readonly ApItemStream _itemStream = new();
    private readonly ConcurrentQueue<ApInboxEntry> _inbox = new();
    private readonly List<ApInboxEntry> _buffered = new();
    private readonly HashSet<long> _pendingChecks = new();
    private readonly HashSet<long> _sentChecks = new();
    private readonly HashSet<long> _serverChecked = new();
    private readonly Random _random = new();

    private int _inboxCount;
    private long _droppedInbox;

    private ApClientState _state;
    private string _lastError = string.Empty;
    private int _backoffSeconds = -1;
    private long _nextRetryTicks;
    private int _backoffAttempt;
    private long _generation;
    private int _serverClientStatus = -1;
    private long _connectStartedTicks;
    private long _lastBackoffEventTicks;
    private string _lastBackoffEventReason = string.Empty;
    private bool _manualDisconnect;
    private bool _forceConnectOnce;
    private volatile bool _shutdown;
    private bool _streamReplayOpen;
    private long _streamReplayUntilTicks;
    private bool _itemStreamReady;
    private bool _seedSwitchPending;
    private bool _everConnected;
    private bool _startupLoginPrompted;

    private ArchipelagoSession? _session;
    private ApSender? _sender;
    private ApSessionIdentity? _identity;
    private IReadOnlyDictionary<string, object?>? _slotData;
    private ApSlotData? _slotDataModel;
    private HashSet<long>? _declaredLocationIds;
    private ApDriftReport? _drift;
    private volatile bool _messageLogSubscribed;
    private ArchipelagoSession? _messageLogSession;
    private Archipelago.MultiClient.Net.Helpers.MessageLogHelper.MessageReceivedHandler? _messageLogHandler;
    private ArchipelagoSession? _checkedLocationsSession;
    private Archipelago.MultiClient.Net.Helpers.LocationCheckHelper.CheckedLocationsUpdatedHandler? _checkedLocationsHandler;
    private IReadOnlyList<ApHint> _hintsSnapshot = Array.Empty<ApHint>();
    private int _dlcRetryCount;
    private int _itemsReceived;
    private int _locationsChecked;
    private long _lastItemIndex = -1;
    private DateTimeOffset? _connectedAt;

    private ApClient(ApClientConfig config)
    {
        _config = config ?? throw new ArgumentNullException(nameof(config));

        if (!config.Enabled)
        {
            _state = ApClientState.Disabled;
            return;
        }

        if (!config.TryValidate(out var reason))
        {
            _state = ApClientState.Blocked;
            _lastError = reason;
            ApLog.Error("Client", $"BLOCKED at boot: {reason}.");
            return;
        }

        if (ApSaveIsolation.State == ApSaveState.Blocked)
        {
            _state = ApClientState.Blocked;
            _lastError = ApSaveIsolation.BlockingMessage;
            ApLog.Error("Client", $"BLOCKED at boot: {_lastError}.");
            return;
        }

        _state = ApClientState.Idle;
    }

    /// <summary>Creates the singleton. Must run on the Unity main thread after the event bus.</summary>
    public static void Initialize(ApClientConfig config)
    {
        Shutdown();
        ApProgressService.Reset();
        _instance = new ApClient(config);
        ApLog.Info("Client", $"facade ready {config.Describe()}");
        ApLog.Info("Client", $"state={_instance._state} save={ApSaveIsolation.State}");
    }

    /// <summary>Unity main-thread pump; called once per frame by <see cref="ApRuntimeHost"/>.</summary>
    public static void Tick() => _instance?.Pump();

    public static void Shutdown()
    {
        var instance = _instance;
        _instance = null;
        instance?.DisposeClient();
    }

    /// <summary>One-line diagnostics for F1/startup; safe on the main thread.</summary>
    public static string Describe()
    {
        var client = _instance;
        if (client == null)
            return "state=<none>";

        return $"state={client._state} generation={client._generation} " +
               $"backoff={client._backoffSeconds}s attempt={client._backoffAttempt} " +
               $"items={client._itemsReceived} stream={client._itemStream.Count} " +
               $"checks={client._locationsChecked} " +
               $"pendingChecks={client._pendingChecks.Count} " +
               $"inbox={client._inboxCount} dropped={client._droppedInbox} " +
               $"slotData={(client._slotDataModel == null ? "none" : "ok")} " +
               $"hints={client._hintsSnapshot.Count} " +
               $"drift={(client._drift == null ? "none" : client._drift.Describe())} " +
               $"unmappedItems={ApDrift.UnmappedItemCount} " +
               $"error={(string.IsNullOrEmpty(client._lastError) ? "none" : client._lastError)}";
    }

    public ApItemStream ItemStream => _itemStream;
    public bool ItemStreamReady => _itemStreamReady;
    public IReadOnlyList<ApHint> Hints => _hintsSnapshot;

    public ISessionInfo Session
        => new ApSessionInfo(
            _state,
            _state == ApClientState.Connected && _session != null,
            _identity?.Seed ?? _config.Seed,
            _identity?.SlotName ?? _config.SlotName,
            _identity?.Team ?? -1,
            _identity?.Slot ?? -1,
            _config.Game,
            _identity?.WorldVersion ?? string.Empty,
            _config.Host,
            _config.Port,
            _config.UseTls,
            _itemsReceived,
            _locationsChecked,
            _pendingChecks.Count,
            _lastItemIndex,
            _lastError,
            _backoffSeconds,
            _connectedAt,
            _generation,
            _slotData,
            _slotDataModel,
            _state == ApClientState.Connected && _serverClientStatus >= 0,
            _state == ApClientState.Connected
            && _serverClientStatus == (int)ArchipelagoClientState.ClientGoal);

    private static IReadOnlyDictionary<string, object?>? CopySlotData(Dictionary<string, object>? slotData)
    {
        if (slotData == null)
            return null;

        var copy = new Dictionary<string, object?>(StringComparer.Ordinal);
        foreach (var pair in slotData)
            copy[pair.Key] = pair.Value;

        return copy;
    }

    // ---------------------------------------------------------------- public API

    public bool Reconnect()
    {
        if (_shutdown || !_config.Enabled)
            return false;

        _manualDisconnect = false;
        _forceConnectOnce = true;
        _backoffAttempt = 0;
        _backoffSeconds = -1;
        _lastError = string.Empty;

        if (_state is ApClientState.Connected or ApClientState.Connecting)
        {
            _generation++;
            StopSender();
            DetachSessionEvents();
            CloseSession(_session);
            _session = null;
            _slotData = null;
            _slotDataModel = null;
            ClearBuffered();
            _itemStream.Reset();
            _itemStreamReady = false;
            _connectedAt = null;
            _streamReplayOpen = false;
        }

        _state = ApClientState.Idle;
        _nextRetryTicks = 0;
        ApLog.Info("Client", "manual reconnect requested.");
        return true;
    }

    public void Disconnect(string reason)
    {
        if (_shutdown)
            return;

        _manualDisconnect = true;
        _forceConnectOnce = false;
        _generation++;
        StopSender();
        DetachSessionEvents();
        CloseSession(_session);
        _session = null;
        _slotData = null;
        _slotDataModel = null;
        ClearBuffered();
        _itemStream.Reset();
        _itemStreamReady = false;
        _connectedAt = null;
        _streamReplayOpen = false;
        _state = ApClientState.Idle;
        _backoffSeconds = -1;
        _lastError = string.IsNullOrEmpty(reason) ? string.Empty : reason;

        ApLog.Info("Client", $"disconnected manually ({_lastError}).");
        Publish("Disconnected", "Idle", _lastError, fatal: false, seconds: -1);
    }

    public bool CheckLocations(IEnumerable<long> locationIds)
    {
        if (locationIds == null || _shutdown)
            return false;

        if (_state is ApClientState.Disabled or ApClientState.Blocked)
        {
            ApLog.Warn("Client", $"location check refused: client is {_state}.");
            return false;
        }

        if (!ApSaveIsolation.IsSafeForApState)
        {
            ApLog.Warn(
                "Client",
                $"location check refused: namespace is {ApSaveIsolation.State} " +
                $"({ApSaveIsolation.BlockReason}); AP state must not be applied.");
            return false;
        }

        var accepted = new List<long>();
        foreach (var id in locationIds)
        {
            if (id <= 0)
                continue;

            // #73: a validated BbEe seed only accepts ids from its own location map.
            // The null branch is a defensive fallback; a room without slot_data is
            // blocked before the session becomes Connected.
            var declared = _declaredLocationIds;
            if (declared != null && !declared.Contains(id))
            {
                ApLog.RateLimited(
                    $"unknown-location:{id}",
                    TimeSpan.FromSeconds(10),
                    "Client",
                    $"refused location {id}: it is not in slot_data.location_ids for this seed.");
                continue;
            }

            if (_serverChecked.Contains(id))
                continue;

            if (!_pendingChecks.Add(id))
                continue;

            accepted.Add(id);
        }

        if (accepted.Count == 0)
            return false;

        foreach (var id in accepted)
            PublishLocationChecked(id);

        FlushChecks();
        return true;
    }

    public bool CheckLocation(long locationId) => CheckLocations(new[] { locationId });

    public bool IsLocationChecked(long locationId)
        => locationId > 0 && _serverChecked.Contains(locationId);

    public bool IsLocationPending(long locationId)
        => locationId > 0
           && _pendingChecks.Contains(locationId)
           && !_serverChecked.Contains(locationId);

    public bool SendGoalAchieved() => SendStatus(ArchipelagoClientState.ClientGoal);

    public bool SendClientStatus(ApClientStatus status)
        => SendStatus(Map(status));

    public bool CreateHints(
        IReadOnlyCollection<long> locations,
        int playerSlot,
        ApHintStatus status = ApHintStatus.Unspecified)
    {
        if (locations == null || locations.Count == 0)
            return false;

        var packet = new CreateHintsPacket
        {
            Locations = locations.Where(id => id > 0).Distinct().ToArray(),
            Player = playerSlot,
            Status = Map(status)
        };

        return packet.Locations.Length > 0 && EnqueueSend("create-hints", packet);
    }

    public bool SendDeathLink(string? cause = null)
    {
        if (_state != ApClientState.Connected || _session == null)
        {
            ApLog.Warn("Client", "DeathLink not sent: not connected (never queued across a disconnect).");
            return false;
        }

        if (!ServerDeathLinkEnabled)
        {
            ApLog.Info("Client", "DeathLink not sent: slot_data.death_link is false/absent.");
            return false;
        }

        var source = _identity?.SlotName ?? _config.SlotName;
        var packet = new BouncePacket
        {
            Tags = new List<string> { "DeathLink" },
            Data = new Dictionary<string, JToken>
            {
                ["time"] = new JValue(DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() / 1000.0),
                ["source"] = new JValue(source),
                ["cause"] = new JValue(cause ?? string.Empty)
            }
        };

        return EnqueueSend("deathlink", packet);
    }

    public bool Say(string text)
    {
        if (string.IsNullOrWhiteSpace(text))
            return false;

        return EnqueueSend("say", new SayPacket { Text = text });
    }

    public bool RequestHint(string itemName)
    {
        if (_shutdown)
            return false;

        var name = (itemName ?? string.Empty).Trim();
        if (name.Length == 0)
        {
            ApLog.Warn("Client", "hint request refused: the item name is empty.");
            return false;
        }

        if (name.Length > 64)
        {
            ApLog.Warn("Client", $"hint request refused: the item name is {name.Length} characters (max 64).");
            return false;
        }

        foreach (var character in name)
        {
            if (char.IsControl(character))
            {
                ApLog.Warn("Client", "hint request refused: the item name contains a control character.");
                return false;
            }
        }

        if (_state != ApClientState.Connected || _session == null)
        {
            ApLog.Warn("Client", "hint request refused: not connected.");
            return false;
        }

        // AP 0.6.8 resolves the name, applies the hint cost and broadcasts the Hint
        // packet. The mod never scoutes or builds a hint itself.
        return Say("!hint " + name);
    }

    // ---------------------------------------------------------------- main pump

    private void Pump()
    {
        if (_shutdown || _seedSwitchPending)
            return;

        try
        {
            var now = Environment.TickCount64;
            PumpWatchdog(now);
            PumpSendWatchdog(now);

            var budget = Math.Max(1, _config.MaxPacketsPerFrame);
            for (var processed = 0; processed < budget; processed++)
            {
                if (!_inbox.TryDequeue(out var entry))
                    break;

                Interlocked.Decrement(ref _inboxCount);
                Handle(entry);

                if (_seedSwitchPending)
                    return;
            }

            PumpAutomation(now);

            if (_state == ApClientState.Connected)
                FlushChecks();
        }
        catch (Exception exception)
        {
            ApLog.Exception("Client", "pump failed", exception);
            ReportError($"client pump failed: {exception.GetType().Name}: {exception.Message}", fatal: false);
        }
    }

    private void PumpWatchdog(long now)
    {
        if (_state != ApClientState.Connecting)
            return;

        var elapsed = (now - _connectStartedTicks) / 1000.0;
        if (elapsed < _config.ConnectTimeoutSeconds)
            return;

        ScheduleBackoff(
            $"connect timed out after {_config.ConnectTimeoutSeconds}s; the abandoned " +
            "library call is discarded when it returns.");
    }

    private void PumpSendWatchdog(long now)
    {
        if (_state != ApClientState.Connected)
            return;

        var sender = _sender;
        if (sender == null)
            return;

        var since = sender.SendingSinceTicks;
        if (since <= 0)
            return;

        var elapsed = (now - since) / 1000.0;
        var limit = _config.SendTimeoutSeconds + 2;
        if (elapsed < limit)
            return;

        // The sender's own Wait(timeout) is the primary signal. This watchdog exists
        // because the library's task can remain pending in the IL2CPP runtime; never
        // leave the player with a session that accepts sends but never completes one.
        ScheduleBackoff(
            $"send watchdog: no send completion after {elapsed:0.0}s (limit {limit}s)");
    }

    private void PumpAutomation(long now)
    {
        if (_manualDisconnect || _shutdown)
            return;

        if (_state == ApClientState.Idle)
        {
            if (!_config.AutoConnect && !_forceConnectOnce)
                return;

            if (ApSaveIsolation.State == ApSaveState.Blocked)
            {
                // #88 owns the save-blocked dialog; publishing a second fatal event here
                // would duplicate it. The client still exposes Blocked through ISessionInfo.
                Block(ApSaveIsolation.BlockingMessage, publish: false);
                return;
            }

            if (ApSaveIsolation.State is ApSaveState.Ready or ApSaveState.Foreign)
            {
                StartConnect();
                return;
            }

            // Pending/Disabled: GameGlobal (and the account root) is not ready yet.
            return;
        }

        if (_state == ApClientState.Backoff && now >= _nextRetryTicks)
            StartConnect();
    }

    private void StartConnect()
    {
        _forceConnectOnce = false;

        Uri uri;
        try
        {
            uri = _config.BuildUri();
        }
        catch (Exception exception)
        {
            Block($"invalid Client endpoint: {exception.GetType().Name}: {exception.Message}");
            return;
        }

        _generation++;
        var generation = _generation;
        _serverClientStatus = -1;
        _state = ApClientState.Connecting;
        _lastError = string.Empty;
        _backoffSeconds = -1;
        _connectStartedTicks = Environment.TickCount64;
        ClearBuffered();
        _itemStream.Reset();
        _itemStreamReady = false;

        ApLog.Info(
            "Client",
            $"connect generation={generation} uri={uri.Scheme}://{uri.Host}:{uri.Port} " +
            $"slot='{_config.SlotName}' game='{_config.Game}' deathLink={_config.DeathLink} " +
            $"timeout={_config.ConnectTimeoutSeconds}s");

        Publish("Connecting", "Connecting", "Connecting to the Archipelago server.", fatal: false, seconds: -1,
            ("seed", ApMode.Seed),
            ("slot", _config.SlotName),
            ("game", _config.Game),
            ("host", _config.Host),
            ("port", _config.Port),
            ("tls", _config.UseTls));

        var config = _config;
        Task.Run(() => ConnectWorker(generation, config));
    }

    // ---------------------------------------------------------------- connect worker

    private void ConnectWorker(long generation, ApClientConfig config)
    {
        ArchipelagoSession? session = null;

        try
        {
            session = ArchipelagoSessionFactory.CreateSession(config.BuildUri());

            // Subscribe before login: the Connected packet and the index-0 replay are
            // sent immediately after the handshake and must not be missed.
            session.Socket.PacketReceived += packet => CopyPacket(generation, packet);
            session.Socket.SocketClosed += reason => Enqueue(
                ApInboxKind.SocketClosed,
                generation,
                string.IsNullOrEmpty(reason) ? "the socket was closed" : reason);
            session.Socket.ErrorReceived += (exception, message) => Enqueue(
                ApInboxKind.SocketError,
                generation,
                BuildSocketError(exception, message));
            session.Socket.SocketOpened += () => Enqueue(ApInboxKind.SocketOpened, generation, null);

            var tags = config.DeathLink ? new[] { "DeathLink" } : Array.Empty<string>();
            var password = string.IsNullOrEmpty(config.Password) ? null : config.Password;

            var result = session.TryConnectAndLogin(
                config.Game,
                config.SlotName,
                ItemsHandlingFlags.AllItems,
                new Version(0, 6, 8),
                tags,
                null,
                password,
                requestSlotData: true);

            if (!result.Successful)
            {
                var failure = result as LoginFailure;
                var classification = Classify(failure, config);

                // Non-terminal failures are retried by the backoff loop; only a
                // terminal refusal (bad slot/game/password) is an error.
                if (classification.Terminal)
                {
                    ApLog.Error(
                        "Client",
                        $"login failed generation={generation} terminal=True " +
                        $"reason={classification.Reason} " +
                        $"codes=[{string.Join(",", failure?.ErrorCodes ?? Array.Empty<ConnectionRefusedError>())}]");
                }
                else
                {
                    ApLog.Warn(
                        "Client",
                        $"login failed generation={generation} terminal=False " +
                        $"reason={classification.Reason} (retrying)");
                }

                var refusalCodes = failure?.ErrorCodes ?? Array.Empty<ConnectionRefusedError>();
                if (refusalCodes.Contains(ConnectionRefusedError.InvalidPassword))
                {
                    ApRuntimeHost.Post(() =>
                        global::BbEeArchipelagoMod.Plugin.Configuration?
                            .SetPasswordRequired(true, out _));
                }

                Enqueue(
                    ApInboxKind.ConnectFailure,
                    generation,
                    new ApConnectFailure(classification.Reason, classification.Terminal));
                CloseSession(session);
                return;
            }

            var login = (LoginSuccessful)result;
            var seed = session.RoomState?.Seed ?? string.Empty;
            var worldVersion = ReadSlotString(login.SlotData, "world_version");
            if (string.IsNullOrEmpty(worldVersion))
                worldVersion = ApVersion.WorldVersion;

            var identity = new ApSessionIdentity(
                seed,
                config.SlotName,
                login.Team,
                login.Slot,
                config.Game,
                worldVersion,
                ApSaveIsolation.GameVersion);

            long[] checkedLocations;
            long[] missingLocations;
            try
            {
                checkedLocations = session.Locations.AllLocationsChecked.ToArray();
                missingLocations = session.Locations.AllMissingLocations.ToArray();
            }
            catch
            {
                checkedLocations = Array.Empty<long>();
                missingLocations = Array.Empty<long>();
            }

            ApLog.Info("Client", $"login ok generation={generation} {identity.Describe()}");

            Enqueue(
                ApInboxKind.ConnectSuccess,
                generation,
                new ApConnectSuccess(session, identity, checkedLocations, missingLocations, login.SlotData));
        }
        catch (Exception exception)
        {
            var inner = exception.GetBaseException();
            ApLog.Exception("Client", $"connect worker generation={generation} failed", exception);
            Enqueue(
                ApInboxKind.ConnectFailure,
                generation,
                new ApConnectFailure(
                    $"connection failed: {inner.GetType().Name}: {inner.Message}",
                    terminal: false));
            CloseSession(session);
        }
    }

    // ---------------------------------------------------------------- inbox handling

    private void Handle(ApInboxEntry entry)
    {
        if (entry.Generation != _generation)
        {
            HandleStale(entry);
            return;
        }

        if (_state == ApClientState.Connecting && IsBufferedKind(entry.Kind))
        {
            Buffer(entry);
            return;
        }

        switch (entry.Kind)
        {
            case ApInboxKind.Packet:
                if (_state == ApClientState.Connected)
                    ProcessPacket(entry.Payload);
                break;

            case ApInboxKind.ConnectSuccess:
                OnConnectSuccess((ApConnectSuccess)entry.Payload!);
                break;

            case ApInboxKind.ConnectFailure:
                OnConnectFailure((ApConnectFailure)entry.Payload!);
                break;

            case ApInboxKind.SendFailed:
                OnSendFailed(entry.Payload as string ?? "send failed");
                break;

            case ApInboxKind.SocketOpened:
                ApLog.Info("Client", $"socket opened generation={_generation}");
                break;

            case ApInboxKind.SocketClosed:
                OnSocketClosed(entry.Payload as string ?? "the socket was closed");
                break;

            case ApInboxKind.SocketError:
                OnSocketError(entry.Payload as ApSocketErrorData);
                break;

            case ApInboxKind.DeathLink:
                OnDeathLink((ApDeathLinkData)entry.Payload!);
                break;

            case ApInboxKind.PrintJson:
                OnPrintJson((ApPrintJsonData)entry.Payload!);
                break;

            case ApInboxKind.Hints:
                OnHints((ApHintsData)entry.Payload!);
                break;

            case ApInboxKind.ServerChecks:
                MergeServerChecks(entry.Payload as long[]);
                break;
        }
    }

    private void HandleStale(ApInboxEntry entry)
    {
        if (entry.Kind == ApInboxKind.ConnectSuccess
            && entry.Payload is ApConnectSuccess success)
        {
            ApLog.Warn(
                "Client",
                $"discarding stale login generation={entry.Generation} current={_generation}.");
            CloseSession(success.Session);
        }
    }

    private static bool IsBufferedKind(ApInboxKind kind)
        => kind is ApInboxKind.Packet or ApInboxKind.DeathLink or ApInboxKind.PrintJson or ApInboxKind.Hints;

    private void Buffer(ApInboxEntry entry)
    {
        if (_buffered.Count >= BufferedPacketCapacity)
        {
            _droppedInbox++;
            ApLog.RateLimited(
                "client-buffer-full",
                TimeSpan.FromSeconds(10),
                "Client",
                $"connect buffer full; dropped={_droppedInbox}");
            return;
        }

        _buffered.Add(entry);
    }

    private void ClearBuffered() => _buffered.Clear();

    private void OnConnectSuccess(ApConnectSuccess success)
    {
        if (_state != ApClientState.Connecting)
        {
            ApLog.Warn("Client", "login finished outside the connecting state; discarding the session.");
            CloseSession(success.Session);
            return;
        }

        // The login credentials were accepted. Any later contract/DLC failure must not
        // open the login screen; the specific dialog owns that failure.
        _everConnected = true;

        // #73: the slot_data contract and DLC entitlement are validated before any
        // save-namespace switch, reload or item application. A seed with a missing pack
        // must not create or load the AP save.
        var activation = TryActivateSlotContract(success, out var reason, out var slot);
        if (activation != ApSlotActivation.Ok)
        {
            CloseSession(success.Session);

            if (activation == ApSlotActivation.Retry)
                ScheduleBackoff(reason);
            else
                Block(reason, publish: false);

            return;
        }

        if (!TryValidateIdentity(success, out reason))
        {
            CloseSession(success.Session);

            if (_seedSwitchPending)
            {
                ClearBuffered();
                ApplyServerSeedAndReload(success.Identity.Seed);
                return;
            }

            Block(reason);
            return;
        }

        _session = success.Session;
        _identity = success.Identity;
        _slotData = CopySlotData(success.SlotData);
        _slotDataModel = slot;
        _declaredLocationIds = new HashSet<long>(slot!.LocationIds.Keys);
        _state = ApClientState.Connected;
        _lastError = string.Empty;
        _backoffSeconds = -1;
        _backoffAttempt = 0;
        _connectedAt = DateTimeOffset.UtcNow;
        _streamReplayOpen = true;
        _streamReplayUntilTicks = Environment.TickCount64 + ReplayWindowMilliseconds;
        _sentChecks.Clear();
        _lastBackoffEventTicks = 0;
        _lastBackoffEventReason = string.Empty;

        AttachSessionEvents(success.Session, success.Identity, _generation);
        QueryServerClientStatus(success.Session, success.Identity, _generation);

        PersistPasswordRequirement(!string.IsNullOrEmpty(_config.Password));

        ApplyServerChecks(success.CheckedLocations);

        _drift = ApDrift.Compare(
            slot,
            success.CheckedLocations,
            success.MissingLocations,
            ApWatchers.HandledLocationKeys());
        LogDrift(_drift);
        if (_drift.HasUnknownServerLocations)
            ApUiEvents.ShowDriftWarning(_drift.UnknownServerLocations.Count);

        try
        {
            StartSender(success.Session);
        }
        catch (Exception exception)
        {
            ApLog.Exception("Client", "sender worker could not start", exception);
            ScheduleBackoff($"sender worker could not start: {exception.Message}");
            return;
        }

        ApLog.Info(
            "Client",
            $"connected generation={_generation} {success.Identity.Describe()} " +
            $"checked={success.CheckedLocations.Length} missing={success.MissingLocations.Length}");

        // The Connected packet is normally buffered before this entry, but the login
        // task can complete while the socket thread is still copying it. Pre-apply its
        // check set so the first Connected event already carries the server counts; the
        // buffered packet itself still logs and flushes when it is processed.
        var connected = FindBufferedConnected();
        if (connected != null)
            ApplyServerChecks(connected.CheckedLocations);

        Publish(
            "Connected",
            "Connected",
            $"Connected to seed {success.Identity.Seed}.",
            fatal: false,
            seconds: -1,
            ("seed", success.Identity.Seed),
            ("slot", success.Identity.SlotName),
            ("slotNumber", success.Identity.Slot),
            ("team", success.Identity.Team),
            ("game", success.Identity.Game),
            ("worldVersion", success.Identity.WorldVersion),
            ("slotSchema", slot!.SchemaVersion),
            ("slotWorld", slot.WorldVersion.ToString()),
            ("slotCatalog", slot.CatalogVersion),
            ("startingCharacter", slot.StartingCharacter),
            ("dlcCharacters", slot.DlcCharacters.Count),
            ("items", _itemsReceived),
            ("checks", _locationsChecked),
            ("host", _config.Host),
            ("port", _config.Port),
            ("tls", _config.UseTls));

        foreach (var entry in _buffered)
            HandleBuffered(entry);

        ClearBuffered();
        FlushChecks();
        RecordIdentity(success.Identity);
    }

    private void HandleBuffered(ApInboxEntry entry)
    {
        switch (entry.Kind)
        {
            case ApInboxKind.Packet:
                ProcessPacket(entry.Payload);
                break;
            case ApInboxKind.DeathLink:
                OnDeathLink((ApDeathLinkData)entry.Payload!);
                break;
            case ApInboxKind.PrintJson:
                OnPrintJson((ApPrintJsonData)entry.Payload!);
                break;
        }
    }

    private ApConnectedData? FindBufferedConnected()
    {
        foreach (var entry in _buffered)
        {
            if (entry.Kind == ApInboxKind.Packet && entry.Payload is ApConnectedData connected)
                return connected;
        }

        return null;
    }

    private void OnConnectFailure(ApConnectFailure failure)
    {
        MaybePromptLoginOnFailure(failure.Reason);

        if (failure.Terminal)
        {
            Block(failure.Reason);
            return;
        }

        ScheduleBackoff(failure.Reason);
    }

    private void MaybePromptLoginOnFailure(string reason)
    {
        if (_shutdown || _everConnected || _startupLoginPrompted)
            return;

        _startupLoginPrompted = true;
        ApLog.Info(
            "Client",
            $"startup connection failed; opening the login screen ({reason})");
        ApRuntimeHost.Post(() =>
            global::BbEeArchipelagoMod.UI.ApUiHost.RequestLoginOpen(reason));
    }

    private void OnSendFailed(string reason)
    {
        if (_state != ApClientState.Connected)
            return;

        ScheduleBackoff($"send failed: {reason}");
    }

    private void OnSocketClosed(string reason)
    {
        if (_state == ApClientState.Connected)
        {
            ScheduleBackoff($"the socket was closed ({reason}).");
            return;
        }

        if (_state == ApClientState.Connecting)
            ApLog.Info("Client", $"socket closed while connecting ({reason}); waiting for the login result.");
    }

    private void OnSocketError(ApSocketErrorData? error)
    {
        if (error == null)
            return;

        ApLog.Warn("Client", $"socket error fatal={error.Fatal}: {error.ExceptionType}: {error.Message}");

        if (error.Fatal && _state == ApClientState.Connected)
            ScheduleBackoff($"socket error: {error.ExceptionType}: {error.Message}");
    }

    private void ProcessPacket(object? payload)
    {
        switch (payload)
        {
            case ApConnectedData connected:
                ApplyConnectedSnapshot(connected);
                break;

            case ApReceivedItemsData received:
                OnReceivedItems(received);
                break;
        }
    }

    private void ApplyConnectedSnapshot(ApConnectedData connected)
    {
        _locationsChecked = connected.CheckedLocations.Length;
        ApplyServerChecks(connected.CheckedLocations);

        ApLog.Info(
            "Client",
            $"server snapshot team={connected.Team} slot={connected.Slot} " +
            $"checked={connected.CheckedLocations.Length} missing={connected.MissingLocations.Length}");

        FlushChecks();
    }

    private void ApplyServerChecks(IEnumerable<long> checkedLocations)
    {
        // Connected.checked_locations is the authoritative set for this session, so the
        // reconnect snapshot replaces the local mirror instead of growing it.
        _serverChecked.Clear();

        foreach (var id in checkedLocations)
        {
            _serverChecked.Add(id);
            _pendingChecks.Remove(id);
            _sentChecks.Remove(id);
        }

        _locationsChecked = _serverChecked.Count;
    }

    /// <summary>
    /// Merges the newly confirmed ids from a <c>RoomUpdate</c> (#131). A RoomUpdate carries
    /// only the new checks, so this must grow the mirror, not replace it. The pending/sent
    /// entries are removed here, which is what turns a queued check into "checked".
    /// </summary>
    private void MergeServerChecks(IEnumerable<long>? confirmed)
    {
        if (confirmed == null)
            return;

        var added = 0;
        foreach (var id in confirmed)
        {
            if (id <= 0)
                continue;

            if (_serverChecked.Add(id))
                added++;

            _pendingChecks.Remove(id);
            _sentChecks.Remove(id);
        }

        _locationsChecked = _serverChecked.Count;

        if (added > 0)
            ApLog.Js($"server confirmed checks new={added} total={_serverChecked.Count}");
    }

    private void OnReceivedItems(ApReceivedItemsData received)
    {
        // The first ReceivedItems after a login is the server's full replay. AP 0.6.8
        // sends no packet at all for an empty stream, so a later live item would stay
        // flagged as replay forever. The window bounds the replay phase: a packet after
        // it is a live item even at index 0 (#75).
        var replay = _streamReplayOpen
                     && received.Index == 0
                     && Environment.TickCount64 <= _streamReplayUntilTicks;
        _streamReplayOpen = false;

        var records = new ApItemRecord[received.Items.Length];
        for (var index = 0; index < received.Items.Length; index++)
        {
            var item = received.Items[index];
            records[index] = new ApItemRecord(item.ItemId, item.LocationId, item.PlayerId, item.Flags);
        }

        var previousCount = _itemStream.Count;
        var update = _itemStream.Accept(received.Index, records);

        switch (update)
        {
            case ApItemStreamUpdate.Gap:
                ApLog.Warn(
                    "Client",
                    $"item stream gap: packet index={received.Index} stream={previousCount}; " +
                    "requesting a full Sync replay and ignoring this packet.");
                RequestSync();
                return;

            case ApItemStreamUpdate.Overlap:
                _itemStreamReady = true;
                ApLog.Info(
                    "Client",
                    $"item stream duplicate: packet index={received.Index} stream={previousCount}; ignored.");
                return;

            case ApItemStreamUpdate.Ignored:
                return;
        }

        _itemStreamReady = true;
        _itemsReceived = _itemStream.Count;
        if (_itemStream.Count > 0)
            _lastItemIndex = _itemStream.Count - 1;

        // A replay/replace publishes every item again, but the ledger cursor makes
        // that a no-op for applied positions. An overlap-extended append publishes
        // only the tail that was not already in the stream.
        var publishStart = update == ApItemStreamUpdate.Replaced
            ? 0
            : Math.Max(0, previousCount - received.Index);

        for (var index = publishStart; index < received.Items.Length; index++)
        {
            var streamIndex = received.Index + index;
            PublishItemReceived(received.Items[index], streamIndex, replay);
        }

        ApItemApplier.NotifyItemsAvailable();
    }

    /// <summary>Requests the full <c>index: 0</c> replay after a gap/overlap mismatch.</summary>
    private void RequestSync() => RequestItemSync();

    /// <summary>
    /// Forces the full <c>index: 0</c> item replay. The server answers a <c>Sync</c>
    /// with the complete inventory; adoption uses it to avoid freezing a partial
    /// starting-inventory packet (#90).
    /// </summary>
    public bool RequestItemSync()
    {
        if (_state != ApClientState.Connected || _session == null)
            return false;

        // The server answers a Sync with index 0. Flag it as a replay before sending so
        // the UI suppresses toasts for items that the ledger already owns (#17/#74).
        _streamReplayOpen = true;
        _streamReplayUntilTicks = Environment.TickCount64 + ReplayWindowMilliseconds;
        if (!EnqueueSend("sync", new SyncPacket()))
        {
            _streamReplayOpen = false;
            ApLog.Warn("Client", "could not request an item stream Sync replay.");
            return false;
        }

        ApLog.Info("Client", "requested an item stream Sync replay; the next index 0 is a replay.");
        return true;
    }

    private void PublishItemReceived(ApItemData item, int streamIndex, bool replay)
    {
        var name = ResolveItemName(item.ItemId);
        var player = ResolvePlayerName(item.PlayerId);
        var classification = Classify(item.Flags);

        string? key = null;
        if (_slotDataModel != null && _slotDataModel.TryGetItemKey(item.ItemId, out var mapped))
            key = mapped;

        var unmapped = _slotDataModel != null && string.IsNullOrEmpty(key);
        if (unmapped)
        {
            ApDrift.RecordUnmappedItem(item.ItemId, name, streamIndex);
            ApLog.Warn(
                "Client",
                $"unmapped item id {item.ItemId} ('{name}') at index {streamIndex}; the item " +
                "ledger stops before it and records it for a later mod version.");
        }

        ApLog.ItemStream(
            $"index={streamIndex} replay={replay} item={name} ({item.ItemId}) " +
            $"key={(string.IsNullOrEmpty(key) ? "<unmapped>" : key)} " +
            $"location={item.LocationId} player={item.PlayerId} flags={item.Flags}");

        Publish(
            "ItemReceived",
            replay ? "Replay item" : "Item received",
            $"Item received: {name}",
            fatal: false,
            seconds: -1,
            ("item", name),
            ("itemId", item.ItemId),
            ("itemKey", key ?? string.Empty),
            ("unmapped", unmapped),
            ("locationId", item.LocationId),
            ("player", player),
            ("classification", classification),
            ("index", streamIndex),
            ("replay", replay),
            ("total", streamIndex + 1));
    }

    private void PublishLocationChecked(long locationId)
    {
        var name = ResolveLocationName(locationId);
        Publish(
            "LocationChecked",
            "Location checked",
            $"Location checked: {name}",
            fatal: false,
            seconds: -1,
            ("location", name),
            ("locationId", locationId),
            ("local", true),
            ("checked", true),
            ("count", _serverChecked.Count + _pendingChecks.Count));
    }

    private bool ServerDeathLinkEnabled
        => _slotDataModel?.DeathLink == true;

    private void OnDeathLink(ApDeathLinkData data)
    {
        // A DeathLink is only valid on the live session. If the socket closed between
        // the packet callback and this pump, drop it: a link is never queued for the
        // next connection (discovery 12 §6.6).
        if (_state != ApClientState.Connected || _session == null)
        {
            ApLog.Info("Client", "DeathLink bounce ignored: the session is not connected.");
            return;
        }

        if (string.IsNullOrEmpty(data.Source))
            return;

        if (!ServerDeathLinkEnabled)
        {
            ApLog.Info("Client", "DeathLink bounce ignored: slot_data.death_link is false/absent.");
            return;
        }

        // The server broadcasts a bounce back to its sender. The library's service also
        // filters its own last send, but the mod parses Bounce packets directly (#72),
        // so this explicit own-source filter is the one that prevents a self echo.
        var self = _identity?.SlotName ?? _config.SlotName;
        if (!string.IsNullOrEmpty(self)
            && string.Equals(data.Source.Trim(), self.Trim(), StringComparison.OrdinalIgnoreCase))
        {
            ApLog.Info("Client", $"DeathLink bounce ignored: '{data.Source}' is this slot.");
            return;
        }

        ApLog.Info("Client", $"DeathLink received from '{data.Source}' cause='{data.Cause}'");
        Publish(
            "DeathLink",
            "DeathLink",
            $"DeathLink received from {data.Source}",
            fatal: false,
            seconds: -1,
            ("source", data.Source),
            ("cause", data.Cause));
    }

    private void OnPrintJson(ApPrintJsonData data)
    {
        var message = data.Message;
        if (message == null || string.IsNullOrEmpty(message.Text))
            return;

        ApLog.Packet($"server message ({message.KindRaw}/{message.Kind}): {message.Text}");
        var fields = message.ToFields();
        var extra = new (string Key, object? Value)[fields.Count];
        for (var index = 0; index < fields.Count; index++)
            extra[index] = (fields[index].Key, fields[index].Value);

        Publish("PrintJson", "Server message", message.Text, fatal: false, seconds: -1, extra);
    }

    // ---------------------------------------------------------------- message log and hints

    /// <summary>
    /// Subscribes the typed message log and the hint feed for one session (#101/#102).
    /// Runs on the Unity main thread after the session is validated; the callbacks it
    /// installs run on the socket/task threads and only copy values into the inbox.
    /// </summary>
    private void AttachSessionEvents(ArchipelagoSession session, ApSessionIdentity identity, long generation)
    {
        DetachSessionEvents();

        _messageLogSession = session;
        _messageLogHandler = message => OnMessageLogReceived(message, generation);

        try
        {
            session.MessageLog.OnMessageReceived += _messageLogHandler;
            _messageLogSubscribed = true;
            ApLog.Info("Client", "server message log subscribed (typed MessageLog).");
        }
        catch (Exception exception)
        {
            _messageLogHandler = null;
            _messageLogSession = null;
            _messageLogSubscribed = false;
            ApLog.Exception("Client", "server message log subscription failed; raw PrintJson fallback stays active", exception);
        }

        _hintsSnapshot = Array.Empty<ApHint>();
        try
        {
            session.Hints.TrackHints(
                hints => OnHintsReceived(hints, generation),
                retrieveCurrentlyUnlockedHints: true,
                slot: identity.Slot,
                team: identity.Team);
            ApLog.Info("Client", $"hint feed subscribed slot={identity.Slot} team={identity.Team}.");
        }
        catch (Exception exception)
        {
            ApLog.Exception("Client", "hint feed subscription failed; the Hints tab stays empty", exception);
        }

        // #131: the server answers a LocationChecks packet with a RoomUpdate that carries
        // only the newly confirmed ids. The library exposes that set through
        // CheckedLocationsUpdated; without it the local mirror would stay frozen at the
        // login snapshot and a queued check could never become "checked".
        _checkedLocationsSession = session;
        _checkedLocationsHandler = (ids) => OnServerChecksUpdated(ids, generation);
        try
        {
            session.Locations.CheckedLocationsUpdated += _checkedLocationsHandler;
            ApLog.Info("Client", "server checked-locations feed subscribed.");
        }
        catch (Exception exception)
        {
            _checkedLocationsSession = null;
            _checkedLocationsHandler = null;
            ApLog.Exception("Client", "checked-locations subscription failed; pending checks stay pending until the next login", exception);
        }
    }

    /// <summary>
    /// Reads the server-side client status for this slot once per connection (#83). The
    /// asynchronous API is required: the synchronous overload blocks and throws inside a
    /// socket callback. The continuation only stores an int; the watcher reads it on the
    /// Unity thread and never sends the goal from this callback.
    /// </summary>
    private void QueryServerClientStatus(
        ArchipelagoSession session,
        ApSessionIdentity identity,
        long generation)
    {
        _serverClientStatus = -1;
        try
        {
            session.DataStorage
                .GetClientStatusAsync(identity.Slot, identity.Team)
                .ContinueWith(
                    task =>
                    {
                        if (Interlocked.Read(ref _generation) != generation)
                            return;

                        if (task.IsCanceled || task.IsFaulted)
                        {
                            ApLog.Warn(
                                "Client",
                                $"server client status query failed: " +
                                $"{task.Exception?.GetBaseException().Message ?? "canceled"}");
                            return;
                        }

                        var status = task.Result;
                        _serverClientStatus = (int)status;
                        ApLog.Info("Client", $"server client status={status}");
                    },
                    TaskContinuationOptions.ExecuteSynchronously);
        }
        catch (Exception exception)
        {
            ApLog.Exception("Client", "server client status query could not start", exception);
        }
    }

    private void DetachSessionEvents()
    {
        var session = _messageLogSession;
        var handler = _messageLogHandler;
        _messageLogSession = null;
        _messageLogHandler = null;
        _messageLogSubscribed = false;
        _hintsSnapshot = Array.Empty<ApHint>();

        if (session != null && handler != null)
        {
            try
            {
                session.MessageLog.OnMessageReceived -= handler;
            }
            catch
            {
                // The session may already be disposed; no action needed.
            }
        }

        var checkedSession = _checkedLocationsSession;
        var checkedHandler = _checkedLocationsHandler;
        _checkedLocationsSession = null;
        _checkedLocationsHandler = null;

        if (checkedSession == null || checkedHandler == null)
            return;

        try
        {
            checkedSession.Locations.CheckedLocationsUpdated -= checkedHandler;
        }
        catch
        {
            // The session may already be disposed; no action needed.
        }
    }

    /// <summary>
    /// Socket thread: copy the newly confirmed location ids and enqueue them. The pump
    /// merges them into the authoritative checked set on the Unity thread (#131).
    /// </summary>
    private void OnServerChecksUpdated(
        System.Collections.ObjectModel.ReadOnlyCollection<long> ids,
        long generation)
    {
        try
        {
            if (ids == null || ids.Count == 0)
                return;

            var copy = new long[ids.Count];
            for (var index = 0; index < ids.Count; index++)
                copy[index] = ids[index];

            Enqueue(ApInboxKind.ServerChecks, generation, copy);
        }
        catch (Exception exception)
        {
            ApLog.Exception("Client", "checked-locations callback failed", exception);
        }
    }

    /// <summary>Socket/task thread: copy the typed message and enqueue; no other work.</summary>
    private void OnMessageLogReceived(
        Archipelago.MultiClient.Net.MessageLog.Messages.LogMessage message,
        long generation)
    {
        try
        {
            Enqueue(ApInboxKind.PrintJson, generation, new ApPrintJsonData(ApServerMessage.FromLogMessage(message)));
        }
        catch (Exception exception)
        {
            ApLog.Exception("Client", "message log callback failed", exception);
        }
    }

    /// <summary>Socket/task thread: copy the raw hint models and enqueue; names resolve on the pump.</summary>
    private void OnHintsReceived(Archipelago.MultiClient.Net.Models.Hint[]? hints, long generation)
    {
        try
        {
            var source = hints ?? Array.Empty<Archipelago.MultiClient.Net.Models.Hint>();
            var copy = new ApHintData[source.Length];
            for (var index = 0; index < source.Length; index++)
            {
                var hint = source[index];
                copy[index] = new ApHintData(
                    hint.ItemId,
                    hint.LocationId,
                    hint.ReceivingPlayer,
                    hint.FindingPlayer,
                    (int)hint.Status,
                    hint.Found,
                    (int)hint.ItemFlags);
            }

            Enqueue(ApInboxKind.Hints, generation, new ApHintsData(copy));
        }
        catch (Exception exception)
        {
            ApLog.Exception("Client", "hint feed callback failed", exception);
        }
    }

    /// <summary>Unity main thread: resolve names and replace the hint snapshot atomically.</summary>
    private void OnHints(ApHintsData data)
    {
        var list = new List<ApHint>(data.Hints.Length);
        foreach (var hint in data.Hints)
        {
            // The item belongs to the receiving player's world; the location belongs to
            // the finding player's world. Cross-game ids must be resolved in that game.
            var receivingGame = ResolveGame(hint.ReceivingPlayerSlot);
            var findingGame = ResolveGame(hint.FindingPlayerSlot);

            list.Add(new ApHint(
                hint.ItemId,
                ResolveItemName(hint.ItemId, receivingGame),
                hint.LocationId,
                ResolveLocationName(hint.LocationId, findingGame),
                hint.ReceivingPlayerSlot,
                ResolveHintPlayerName(hint.ReceivingPlayerSlot),
                hint.FindingPlayerSlot,
                ResolveHintPlayerName(hint.FindingPlayerSlot),
                MapHintStatus(hint.Status),
                hint.Found,
                Classify(hint.Flags)));
        }

        _hintsSnapshot = list.ToArray();

        var rows = new List<Dictionary<string, object?>>(list.Count);
        foreach (var hint in list)
        {
            rows.Add(new Dictionary<string, object?>(StringComparer.Ordinal)
            {
                ["item"] = hint.ItemName,
                ["itemId"] = hint.ItemId,
                ["location"] = hint.LocationName,
                ["locationId"] = hint.LocationId,
                ["receivingPlayer"] = hint.ReceivingPlayerName,
                ["receivingSlot"] = hint.ReceivingPlayerSlot,
                ["findingPlayer"] = hint.FindingPlayerName,
                ["findingSlot"] = hint.FindingPlayerSlot,
                ["status"] = hint.Status.ToString(),
                ["found"] = hint.Found,
                ["classification"] = hint.Classification
            });
        }

        ApLog.Info("Client", $"hints updated count={rows.Count}");
        Publish(
            "HintsChanged",
            "Hints",
            $"{rows.Count} hints",
            fatal: false,
            seconds: -1,
            ("count", rows.Count),
            ("hints", rows));
    }

    private static ApHintStatus MapHintStatus(int status)
        => (Archipelago.MultiClient.Net.Enums.HintStatus)status switch
        {
            Archipelago.MultiClient.Net.Enums.HintStatus.Found => ApHintStatus.Found,
            Archipelago.MultiClient.Net.Enums.HintStatus.NoPriority => ApHintStatus.NoPriority,
            Archipelago.MultiClient.Net.Enums.HintStatus.Avoid => ApHintStatus.Avoid,
            Archipelago.MultiClient.Net.Enums.HintStatus.Priority => ApHintStatus.Priority,
            _ => ApHintStatus.Unspecified
        };

    // ---------------------------------------------------------------- state transitions

    private void ScheduleBackoff(string reason)
    {
        if (_shutdown)
            return;

        MaybePromptLoginOnFailure(reason);

        _generation++;
        StopSender();
        DetachSessionEvents();
        CloseSession(_session);
        _session = null;
        _slotData = null;
        _slotDataModel = null;
        ClearBuffered();
        _itemStream.Reset();
        _itemStreamReady = false;
        _connectedAt = null;
        _streamReplayOpen = false;
        _state = ApClientState.Backoff;
        _lastError = string.IsNullOrEmpty(reason) ? "disconnected" : reason;

        _backoffAttempt = Math.Min(_backoffAttempt + 1, BackoffSequence.Length);
        var delay = ComputeBackoff(_backoffAttempt);
        _backoffSeconds = Math.Max(1, (int)Math.Round(delay.TotalSeconds));
        _nextRetryTicks = Environment.TickCount64 + (long)(delay.TotalSeconds * 1000);

        ApLog.Warn("Client", $"backoff {_backoffSeconds}s reason={_lastError}");

        // The chip is synced from ISessionInfo every second; do not toast every retry
        // (discovery 22 §6.2 asks for one transient notification, not one per attempt).
        var now = Environment.TickCount64;
        if (now - _lastBackoffEventTicks >= 30_000
            || !string.Equals(_lastBackoffEventReason, _lastError, StringComparison.Ordinal))
        {
            _lastBackoffEventTicks = now;
            _lastBackoffEventReason = _lastError;
            Publish("Disconnected", "Backoff", _lastError, fatal: false, seconds: _backoffSeconds);
        }
    }

    private void Block(string reason, bool publish = true)
    {
        if (_shutdown)
            return;

        _generation++;
        StopSender();
        DetachSessionEvents();
        CloseSession(_session);
        _session = null;
        _slotData = null;
        _slotDataModel = null;
        ClearBuffered();
        _itemStream.Reset();
        _itemStreamReady = false;
        _connectedAt = null;
        _streamReplayOpen = false;
        _state = ApClientState.Blocked;
        _lastError = string.IsNullOrEmpty(reason) ? "blocked" : reason;
        _backoffSeconds = -1;

        ApLog.Error("Client", $"BLOCKED: {_lastError}");

        if (publish)
            Publish("Disconnected", "Blocked", _lastError, fatal: true, seconds: -1);
    }

    private TimeSpan ComputeBackoff(int attempt)
    {
        var index = Math.Clamp(attempt - 1, 0, BackoffSequence.Length - 1);
        var nominal = BackoffSequence[index];
        nominal = Math.Max(_config.ReconnectInitialSeconds, nominal);
        nominal = Math.Min(_config.ReconnectMaxSeconds, nominal);

        var jitter = 0.8 + _random.NextDouble() * 0.4;
        return TimeSpan.FromSeconds(Math.Max(0.25, nominal * jitter));
    }

    private void ReportError(string message, bool fatal)
    {
        if (fatal)
        {
            Block(message);
            return;
        }

        ApLog.Error("Client", message);
        Publish("Error", "Client error", message, fatal: false, seconds: -1);
    }

    // ---------------------------------------------------------------- identity / sidecar

    private bool TryValidateIdentity(ApConnectSuccess success, out string reason)
    {
        if (!ApSaveIsolation.TryApplyConnectedSeed(
                success.Identity.Seed,
                out var namespaceChanged,
                out reason))
        {
            return false;
        }

        if (namespaceChanged)
        {
            // The first login moved Ap/_pending/ -> Ap/<serverSeed>/. Do not install
            // this session: persist the seed and reload the game, then a fresh client
            // reconnects against the server namespace.
            _seedSwitchPending = true;
            reason = string.Empty;
            return false;
        }

        var load = ApSessionSidecar.Load(ApSaveIsolation.ApRoot, ApMode.Seed);
        if (load.Status != ApSidecarStatus.Ok || load.File == null)
        {
            ApLog.Warn(
                "Client",
                $"session identity is not validated: sidecar is {load.Status} ({load.Detail}); " +
                "no identity will be written until the namespace is Ready.");
            reason = string.Empty;
            return true;
        }

        var file = load.File;
        var mismatch = ApSessionIdentity.DescribeMismatch(
            file.Game,
            file.SlotName,
            file.Team,
            file.Slot,
            success.Identity);

        if (!string.IsNullOrEmpty(mismatch))
        {
            reason =
                $"{mismatch}. The {ApSaveIsolation.ApRoot} save namespace belongs to another " +
                "session; AP state will not be applied. Use the matching server/slot or move " +
                "the folder.";
            return false;
        }

        reason = string.Empty;
        return true;
    }

    private enum ApSlotActivation
    {
        Ok,
        Retry,
        Block
    }

    /// <summary>
    /// Parses and validates the login slot_data, checks DLC entitlement and decides
    /// whether the session may become Connected (#73). It runs on the Unity main
    /// thread; the caller closes the session and applies the returned action.
    /// </summary>
    private ApSlotActivation TryActivateSlotContract(
        ApConnectSuccess success,
        out string reason,
        out ApSlotData? slot)
    {
        slot = null;
        reason = string.Empty;

        if (!ApDlcEntitlement.EnsureCatalog())
        {
            reason = $"the DLC data file is invalid: {ApDlcEntitlement.LoadError}";
            ApUiEvents.ShowSlotDataError(reason);
            return ApSlotActivation.Block;
        }

        if (!ApSlotData.TryParse(
                success.SlotData,
                ApDlcEntitlement.Catalog!,
                out var parsed,
                out var error,
                out var warning))
        {
            reason = $"slot_data rejected ({error.Code}): {error.Message}";
            ApLog.Error("Client", reason);
            ApUiEvents.ShowSlotDataError(error.Message);
            return ApSlotActivation.Block;
        }

        if (!string.IsNullOrEmpty(warning))
        {
            ApLog.Warn("Client", warning);
            ApUiEvents.ShowWorldVersionWarning(
                parsed.WorldVersion.ToString(),
                ApSlotDataContract.InstalledWorldVersion.ToString());
        }
        else if (parsed.WorldVersion.CompareTo(ApSlotDataContract.InstalledWorldVersion) != 0)
        {
            // Patch differences and older server minors are compatible by policy:
            // keep them out of the player-facing log (and do not toast).
            ApLog.Debug(
                "Client",
                $"world_version {parsed.WorldVersion} differs from installed " +
                $"{ApSlotDataContract.InstalledWorldVersion}; compatible within major " +
                $"{ApSlotDataContract.InstalledWorldVersion.Major}.");
        }

        var dlc = ApDlcEntitlement.Check(parsed);
        switch (dlc.Status)
        {
            case ApDlcCheckStatus.Missing:
                reason = $"blocked: {dlc.Message}";
                ApLog.Error("Client", reason);
                ApDlcEntitlement.ShowBlockingDialog(dlc);
                return ApSlotActivation.Block;

            case ApDlcCheckStatus.NotReady:
            case ApDlcCheckStatus.CheckFailed:
            {
                _dlcRetryCount++;
                var limit = dlc.Status == ApDlcCheckStatus.NotReady ? 5 : 3;
                if (_dlcRetryCount >= limit)
                {
                    reason = $"{dlc.Message} (after {_dlcRetryCount} attempts)";
                    ApUiEvents.ShowFatalError(reason);
                    return ApSlotActivation.Block;
                }

                reason = dlc.Message;
                ApLog.Warn("Client", $"DLC check retry {_dlcRetryCount}/{limit}: {reason}");
                return ApSlotActivation.Retry;
            }
        }

        _dlcRetryCount = 0;
        slot = parsed;
        ApLog.Info("DLC", dlc.Message);
        ApLog.Info("Client", $"slot_data accepted {parsed.Describe()}");
        return ApSlotActivation.Ok;
    }

    private static void LogDrift(ApDriftReport drift)
    {
        if (drift.UnknownServerLocations.Count > 0)
        {
            var preview = string.Join(",", drift.UnknownServerLocations.Take(20));
            ApLog.Warn(
                "Client",
                $"drift: {drift.UnknownServerLocations.Count} server location(s) are not in " +
                $"slot_data.location_ids: {preview}. These checks are disabled.");
        }

        if (drift.DeclaredLocationsAbsentFromServer.Count > 0)
        {
            ApLog.Info(
                "Client",
                $"drift: {drift.DeclaredLocationsAbsentFromServer.Count} catalog location(s) " +
                "are not placed in this seed (excluded actors); they are disabled.");
        }

        if (drift.UnhandledCount > 0)
        {
            ApLog.Info(
                "Client",
                $"drift: {drift.UnhandledCount}/{drift.DeclaredLocationCount} declared " +
                "locations have no watcher yet.");
        }
    }

    private void PersistPasswordRequirement(bool required)
    {
        var config = global::BbEeArchipelagoMod.Plugin.Configuration;
        if (config != null && !config.SetPasswordRequired(required, out var error))
            ApLog.Warn("Client", $"password-required flag not saved: {error}");
    }

    private void ApplyServerSeedAndReload(string seed)
    {
        var config = global::BbEeArchipelagoMod.Plugin.Configuration;
        if (config != null && !config.SetCachedSeed(seed, out var cacheError))
            ApLog.Warn("Client", $"server seed cache not saved: {cacheError}");

        PersistPasswordRequirement(!string.IsNullOrEmpty(_config.Password));

        ApLog.Info(
            "Client",
            $"server seed '{seed}' applied; restarting the client and reloading account caches");

        ApRuntimeHost.Post(ApRuntimeHost.RestartClient);
        global::BbEeArchipelagoMod.UI.ApUiHost.RequestGameReloadCaches("server seed");
    }

    private void RecordIdentity(ApSessionIdentity identity)
    {
        if (ApSaveIsolation.State != ApSaveState.Ready)
        {
            ApLog.Info(
                "Client",
                $"session identity not recorded: namespace is {ApSaveIsolation.State} " +
                "(adoption/#90 owns a foreign tree).");
            return;
        }

        var saveSlot = GameGate.SaveSlot;
        if (!ApSaveIsolation.RecordSessionIdentity(
                identity.Game,
                identity.SlotName,
                identity.Team,
                identity.Slot,
                identity.WorldVersion,
                string.IsNullOrEmpty(saveSlot) ? null : saveSlot))
        {
            ApLog.Warn("Client", "session identity could not be written to ap-session.json.");
        }
    }

    // ---------------------------------------------------------------- checks / sender

    private void FlushChecks()
    {
        if (_state != ApClientState.Connected || _session == null || _pendingChecks.Count == 0)
            return;

        var ids = _pendingChecks
            .Where(id => !_sentChecks.Contains(id))
            .Take(MaxChecksPerPacket)
            .ToArray();

        if (ids.Length == 0)
            return;

        var packet = new LocationChecksPacket { Locations = ids };
        if (!EnqueueSend("location-checks", packet))
            return;

        foreach (var id in ids)
            _sentChecks.Add(id);

        ApLog.ItemStream($"queued checks={ids.Length} pending={_pendingChecks.Count}");
    }

    private bool EnqueueSend(string kind, params ArchipelagoPacketBase[] packets)
    {
        var sender = _sender;
        if (_state != ApClientState.Connected || sender == null || _session == null)
            return false;

        return sender.TryEnqueue(new ApSendJob(_generation, kind, packets));
    }

    private void StartSender(ArchipelagoSession session)
    {
        StopSender();

        var sender = new ApSender(
            session,
            _generation,
            _config.SendTimeoutSeconds,
            OnSenderFailure);
        _sender = sender;
        sender.Start();
        ApLog.Info("Client", $"sender worker started generation={_generation} timeout={_config.SendTimeoutSeconds}s");
    }

    private void StopSender()
    {
        var sender = _sender;
        _sender = null;
        sender?.Dispose();
    }

    private void OnSenderFailure(long generation, string reason)
        => Enqueue(ApInboxKind.SendFailed, generation, reason);

    private bool SendStatus(ArchipelagoClientState status)
        => EnqueueSend("status-update", new StatusUpdatePacket { Status = status });

    private static ArchipelagoClientState Map(ApClientStatus status)
        => status switch
        {
            ApClientStatus.Ready => ArchipelagoClientState.ClientReady,
            ApClientStatus.Playing => ArchipelagoClientState.ClientPlaying,
            ApClientStatus.Goal => ArchipelagoClientState.ClientGoal,
            _ => ArchipelagoClientState.ClientConnected
        };

    private static HintStatus Map(ApHintStatus status)
        => status switch
        {
            ApHintStatus.NoPriority => HintStatus.NoPriority,
            ApHintStatus.Avoid => HintStatus.Avoid,
            ApHintStatus.Priority => HintStatus.Priority,
            ApHintStatus.Found => HintStatus.Found,
            _ => HintStatus.Unspecified
        };

    // ---------------------------------------------------------------- packet copying

    private void CopyPacket(long generation, ArchipelagoPacketBase packet)
    {
        if (packet == null)
            return;

        try
        {
            switch (packet)
            {
                case ConnectedPacket connected:
                    Enqueue(
                        ApInboxKind.Packet,
                        generation,
                        new ApConnectedData(
                            connected.Team,
                            connected.Slot,
                            Copy(connected.LocationsChecked),
                            Copy(connected.MissingChecks),
                            connected.SlotData));
                    break;

                case ReceivedItemsPacket received:
                {
                    var source = received.Items ?? Array.Empty<NetworkItem>();
                    var items = new ApItemData[source.Length];
                    for (var index = 0; index < source.Length; index++)
                    {
                        var item = source[index];
                        items[index] = new ApItemData(
                            item.Item,
                            item.Location,
                            item.Player,
                            (int)item.Flags);
                    }

                    Enqueue(ApInboxKind.Packet, generation, new ApReceivedItemsData(received.Index, items));
                    break;
                }

                case BouncePacket bounce when HasDeathLinkTag(bounce):
                    Enqueue(
                        ApInboxKind.DeathLink,
                        generation,
                        new ApDeathLinkData(
                            ReadData(bounce, "source"),
                            ReadData(bounce, "cause")));
                    break;

                case PrintJsonPacket print:
                    if (_messageLogSubscribed)
                    {
                        // The typed MessageLog already copied this packet; do not publish twice.
                        ApLog.Packet($"packet PrintJson (typed log active) type={print.MessageType}");
                        break;
                    }

                    Enqueue(
                        ApInboxKind.PrintJson,
                        generation,
                        new ApPrintJsonData(BuildMessageText(print), print.MessageType?.ToString()));
                    break;

                case RoomInfoPacket room:
                    ApLog.Packet($"room info seed='{room.SeedName}' tags=[{string.Join(",", room.Tags ?? Array.Empty<string>())}]");
                    break;

                case InvalidPacketPacket:
                    ApLog.Error("Client", "the server rejected a packet (InvalidPacket).");
                    break;

                default:
                    ApLog.Packet($"packet {packet.PacketType}");
                    break;
            }
        }
        catch (Exception exception)
        {
            ApLog.Exception("Client", $"packet copy failed for {packet.PacketType}", exception);
        }
    }

    private static long[] Copy(long[]? values)
        => values == null ? Array.Empty<long>() : (long[])values.Clone();

    private static bool HasDeathLinkTag(BouncePacket bounce)
        => bounce.Tags != null
           && bounce.Tags.Any(tag => string.Equals(tag, "DeathLink", StringComparison.Ordinal));

    private static string ReadData(BouncePacket bounce, string key)
    {
        if (bounce.Data == null || !bounce.Data.TryGetValue(key, out var token) || token == null)
            return string.Empty;

        return token.Type == JTokenType.String
            ? token.Value<string>() ?? string.Empty
            : token.ToString();
    }

    private static string BuildMessageText(PrintJsonPacket packet)
    {
        if (packet.Data == null || packet.Data.Length == 0)
            return string.Empty;

        return string.Concat(packet.Data.Select(part => part?.Text));
    }

    private static ApSocketErrorData BuildSocketError(Exception? exception, string? message)
    {
        var type = exception?.GetType();
        var fatal = type != null
                    && (typeof(System.Net.WebSockets.WebSocketException).IsAssignableFrom(type)
                        || typeof(System.IO.IOException).IsAssignableFrom(type)
                        || type == typeof(ObjectDisposedException)
                        || type == typeof(InvalidOperationException));

        return new ApSocketErrorData(
            type?.Name ?? "Error",
            string.IsNullOrEmpty(message) ? exception?.Message ?? "unknown" : message,
            fatal);
    }

    private static string ReadSlotString(Dictionary<string, object>? slotData, string key)
    {
        if (slotData == null || !slotData.TryGetValue(key, out var value) || value == null)
            return string.Empty;

        return value switch
        {
            string text => text,
            JValue token => token.ToString(CultureInfo.InvariantCulture),
            JToken token => token.ToString(),
            _ => Convert.ToString(value, CultureInfo.InvariantCulture) ?? string.Empty
        };
    }

    private (bool Terminal, string Reason) Classify(LoginFailure? failure, ApClientConfig config)
    {
        var codes = failure?.ErrorCodes ?? Array.Empty<ConnectionRefusedError>();
        var errors = failure?.Errors ?? Array.Empty<string>();

        foreach (var code in codes)
        {
            switch (code)
            {
                case ConnectionRefusedError.InvalidSlot:
                    return (true,
                        $"Archipelago slot '{config.SlotName}' was not found on " +
                        $"{config.Host}:{config.Port}.");
                case ConnectionRefusedError.InvalidGame:
                    return (true,
                        $"The server slot '{config.SlotName}' is not for game '{config.Game}'.");
                case ConnectionRefusedError.InvalidPassword:
                    return (true, "The Archipelago room password was rejected.");
                case ConnectionRefusedError.IncompatibleVersion:
                    return (true,
                        "The Archipelago client and server versions are incompatible " +
                        "(the mod speaks protocol 0.6.8).");
                case ConnectionRefusedError.InvalidItemsHandling:
                    return (true,
                        "The server rejected the item handling flags; this is a mod build error.");
                case ConnectionRefusedError.SlotAlreadyTaken:
                    return (false,
                        "The Archipelago slot is already in use by another client; retrying.");
                default:
                    return (false,
                        $"Archipelago refused the connection: {JoinErrors(errors)}");
            }
        }

        return (false, JoinErrors(errors));
    }

    private static string JoinErrors(string[] errors)
        => errors.Length == 0 ? "the server did not report a reason" : string.Join("; ", errors);

    // ---------------------------------------------------------------- helpers

    private string ResolveItemName(long itemId)
        => ResolveItemName(itemId, _config.Game);

    private string ResolveItemName(long itemId, string? game)
    {
        try
        {
            return _session?.Items.GetItemName(itemId, game) ?? $"Item: {itemId}";
        }
        catch
        {
            return $"Item: {itemId}";
        }
    }

    private string ResolveGame(int playerSlot)
    {
        try
        {
            var game = _session?.Players.GetPlayerInfo(playerSlot)?.Game;
            return string.IsNullOrEmpty(game) ? _config.Game : game!;
        }
        catch
        {
            return _config.Game;
        }
    }

    private string ResolvePlayerName(int playerSlot)
    {
        try
        {
            if (_session != null && playerSlot == _session.ConnectionInfo.Slot)
                return string.Empty;

            return _session?.Players.GetPlayerName(playerSlot) ?? string.Empty;
        }
        catch
        {
            return string.Empty;
        }
    }

    private string ResolveHintPlayerName(int playerSlot)
    {
        try
        {
            return _session?.Players.GetPlayerName(playerSlot) ?? string.Empty;
        }
        catch
        {
            return string.Empty;
        }
    }

    private string ResolveLocationName(long locationId)
        => ResolveLocationName(locationId, _config.Game);

    private string ResolveLocationName(long locationId, string? game)
    {
        try
        {
            return _session?.Locations.GetLocationNameFromId(locationId, game)
                   ?? $"Location: {locationId}";
        }
        catch
        {
            return $"Location: {locationId}";
        }
    }

    private static string Classify(int flags)
    {
        var value = (ItemFlags)flags;

        if ((value & ItemFlags.Trap) != 0)
            return "trap";

        if ((value & ItemFlags.Advancement) != 0)
            return "progression";

        if ((value & ItemFlags.NeverExclude) != 0)
            return "useful";

        return "filler";
    }

    private void Enqueue(ApInboxKind kind, long generation, object? payload)
    {
        if (_shutdown)
            return;

        var count = Interlocked.Increment(ref _inboxCount);
        if (count > InboxCapacity && IsBufferedKind(kind))
        {
            Interlocked.Decrement(ref _inboxCount);
            _droppedInbox++;
            ApLog.RateLimited(
                "client-inbox-full",
                TimeSpan.FromSeconds(10),
                "Client",
                $"inbox full ({InboxCapacity}); dropped={_droppedInbox}");
            return;
        }

        _inbox.Enqueue(new ApInboxEntry(kind, generation, payload));
    }

    private void Publish(
        string eventType,
        string message,
        string detail,
        bool fatal,
        int seconds,
        params (string Key, object? Value)[] extra)
    {
        var type = ParseEventType(eventType);
        if (type == null)
            return;

        try
        {
            var payload = new Dictionary<string, object?>
            {
                ["state"] = StateName(),
                ["eventType"] = eventType,
                ["message"] = string.IsNullOrEmpty(detail) ? message : detail,
                ["reason"] = detail,
                ["fatal"] = fatal,
                ["seconds"] = seconds
            };

            foreach (var (key, value) in extra)
                payload[key] = value;

            var json = JsonSerializer.Serialize(payload);
            ApEventBus.Publish(type.Value, "client", message, json: json);
        }
        catch (Exception exception)
        {
            ApLog.Exception("Client", $"could not publish {eventType}", exception);
        }
    }

    private string StateName()
        => _state switch
        {
            ApClientState.Disabled => "Disabled",
            ApClientState.Idle => "Idle",
            ApClientState.Connecting => "Connecting",
            ApClientState.Connected => "Connected",
            ApClientState.Backoff => "Backoff",
            _ => "Blocked"
        };

    private static ApEventType? ParseEventType(string name)
        => name switch
        {
            "Connecting" => ApEventType.Connecting,
            "Connected" => ApEventType.Connected,
            "Disconnected" => ApEventType.Disconnected,
            "ItemReceived" => ApEventType.ItemReceived,
            "LocationChecked" => ApEventType.LocationChecked,
            "DeathLink" => ApEventType.DeathLink,
            "Error" => ApEventType.Error,
            "PrintJson" => ApEventType.PrintJson,
            "HintsChanged" => ApEventType.HintsChanged,
            _ => null
        };

    private static void CloseSession(ArchipelagoSession? session)
    {
        if (session == null)
            return;

        Task.Run(() =>
        {
            try
            {
                var disconnect = session.Socket.DisconnectAsync();
                if (!disconnect.Wait(TimeSpan.FromSeconds(2)))
                    ApLog.Packet("session close timed out; the socket is abandoned.");
            }
            catch (Exception exception)
            {
                ApLog.Packet($"session close failed: {exception.GetType().Name}: {exception.Message}");
            }
        });
    }

    private void DisposeClient()
    {
        if (_shutdown)
            return;

        _shutdown = true;
        _generation++;
        StopSender();
        DetachSessionEvents();
        CloseSession(_session);
        _session = null;
        _identity = null;
        _slotData = null;
        _slotDataModel = null;
        _declaredLocationIds = null;
        _drift = null;
        _dlcRetryCount = 0;
        ApDrift.Reset();
        ClearBuffered();
        _inbox.Clear();
        _inboxCount = 0;
        _state = ApClientState.Disabled;
        _connectedAt = null;
        _streamReplayOpen = false;
        _pendingChecks.Clear();
        _sentChecks.Clear();
        _serverChecked.Clear();
    }
}
