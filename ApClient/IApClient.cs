using System;
using System.Collections.Generic;
using BbEeArchipelagoMod.Items;

namespace BbEeArchipelagoMod.Client;

/// <summary>Client status sent to the server (discovery 22 §4.6/#10).</summary>
public enum ApClientStatus
{
    Connected,
    Ready,
    Playing,
    Goal
}

/// <summary>
/// Read-only session information for the UI and diagnostics. It is a snapshot: it
/// never exposes the library session, a socket, item objects or the password.
/// </summary>
public interface ISessionInfo
{
    ApClientState State { get; }
    bool IsConnected { get; }
    string Seed { get; }
    string SlotName { get; }
    int Team { get; }
    int Slot { get; }
    string Game { get; }
    string WorldVersion { get; }
    string Host { get; }
    int Port { get; }
    bool UseTls { get; }
    int ItemsReceived { get; }
    int LocationsChecked { get; }
    int PendingChecks { get; }
    long LastItemIndex { get; }
    string LastError { get; }
    int BackoffSeconds { get; }
    DateTimeOffset? ConnectedAt { get; }
    long Generation { get; }

    /// <summary>
    /// True when the server-side <c>DataStorage</c> client status for this slot was read
    /// at least once on this connection (#83).
    /// </summary>
    bool ServerGoalKnown { get; }

    /// <summary>
    /// True when the server-side client status is <c>ClientGoal</c> (#83). The clear
    /// watcher uses it to mark the local goal flag without resending.
    /// </summary>
    bool ServerGoalAchieved { get; }

    /// <summary>
    /// Shallow copy of the login <c>slot_data</c> for #73. It is data, not the library
    /// session; values may be primitives or Newtonsoft JTokens.
    /// </summary>
    IReadOnlyDictionary<string, object?>? SlotData { get; }

    /// <summary>
    /// The validated <c>slot_data</c> contract. Null while disconnected or in a legacy
    /// test room that does not publish slot_data; feature modules use its id maps.
    /// </summary>
    ApSlotData? SlotDataModel { get; }

    string Describe();
}

/// <summary>Immutable <see cref="ISessionInfo"/> snapshot.</summary>
public sealed class ApSessionInfo : ISessionInfo
{
    public ApSessionInfo(
        ApClientState state,
        bool isConnected,
        string seed,
        string slotName,
        int team,
        int slot,
        string game,
        string worldVersion,
        string host,
        int port,
        bool useTls,
        int itemsReceived,
        int locationsChecked,
        int pendingChecks,
        long lastItemIndex,
        string lastError,
        int backoffSeconds,
        DateTimeOffset? connectedAt,
        long generation,
        IReadOnlyDictionary<string, object?>? slotData,
        ApSlotData? slotDataModel,
        bool serverGoalKnown,
        bool serverGoalAchieved)
    {
        State = state;
        IsConnected = isConnected;
        Seed = seed ?? string.Empty;
        SlotName = slotName ?? string.Empty;
        Team = team;
        Slot = slot;
        Game = game ?? string.Empty;
        WorldVersion = worldVersion ?? string.Empty;
        Host = host ?? string.Empty;
        Port = port;
        UseTls = useTls;
        ItemsReceived = itemsReceived;
        LocationsChecked = locationsChecked;
        PendingChecks = pendingChecks;
        LastItemIndex = lastItemIndex;
        LastError = lastError ?? string.Empty;
        BackoffSeconds = backoffSeconds;
        ConnectedAt = connectedAt;
        Generation = generation;
        SlotData = slotData;
        SlotDataModel = slotDataModel;
        ServerGoalKnown = serverGoalKnown;
        ServerGoalAchieved = serverGoalAchieved;
    }

    public ApClientState State { get; }
    public bool IsConnected { get; }
    public string Seed { get; }
    public string SlotName { get; }
    public int Team { get; }
    public int Slot { get; }
    public string Game { get; }
    public string WorldVersion { get; }
    public string Host { get; }
    public int Port { get; }
    public bool UseTls { get; }
    public int ItemsReceived { get; }
    public int LocationsChecked { get; }
    public int PendingChecks { get; }
    public long LastItemIndex { get; }
    public string LastError { get; }
    public int BackoffSeconds { get; }
    public DateTimeOffset? ConnectedAt { get; }
    public long Generation { get; }
    public IReadOnlyDictionary<string, object?>? SlotData { get; }
    public ApSlotData? SlotDataModel { get; }
    public bool ServerGoalKnown { get; }
    public bool ServerGoalAchieved { get; }

    public string Describe()
        => $"state={State} connected={IsConnected} generation={Generation} " +
           $"seed={(string.IsNullOrEmpty(Seed) ? "<unset>" : Seed)} " +
           $"slot={(string.IsNullOrEmpty(SlotName) ? "<unset>" : SlotName)} " +
           $"team={Team} slotNumber={Slot} world={WorldVersion} " +
           $"items={ItemsReceived} checks={LocationsChecked} pendingChecks={PendingChecks} " +
           $"serverGoal={(ServerGoalAchieved ? "achieved" : ServerGoalKnown ? "known" : "unknown")} " +
           $"backoff={BackoffSeconds}s " +
           $"lastError={(string.IsNullOrEmpty(LastError) ? "none" : LastError)}";
}

/// <summary>
/// The mod's only Archipelago transport facade (issue #72). Feature modules and the
/// UI use this interface; the <c>Archipelago.MultiClient.Net</c> session remains
/// private to <see cref="ApClient"/>.
/// </summary>
public interface IApClient
{
    /// <summary>Read-only session snapshot.</summary>
    ISessionInfo Session { get; }

    /// <summary>
    /// Ordered in-memory <c>ReceivedItems</c> stream for #74. It is a live view owned
    /// by the client's Unity-thread pump; consumers must not mutate it.
    /// </summary>
    ApItemStream ItemStream { get; }

    /// <summary>
    /// True once this connection delivered a valid <c>ReceivedItems</c> packet. The
    /// applier must not treat an empty stream as a shorter stream before that replay
    /// has had a chance to arrive (#74).
    /// </summary>
    bool ItemStreamReady { get; }

    /// <summary>
    /// Requests the full <c>index: 0</c> item replay (the server answers a
    /// <c>Sync</c> with the complete inventory). Adoption uses it so a partial
    /// starting-inventory packet cannot be mistaken for the whole stream (#90).
    /// </summary>
    bool RequestItemSync();

    /// <summary>Forces a reconnect after a manual disconnect or a terminal block.</summary>
    bool Reconnect();

    /// <summary>Stops the current session and suppresses auto-connect until <see cref="Reconnect"/>.</summary>
    void Disconnect(string reason);

    /// <summary>
    /// Queues one location check. The id stays pending across a disconnect and is
    /// re-sent after the next login; duplicates are absorbed locally and by the server.
    /// </summary>
    bool CheckLocation(long locationId);

    /// <summary>Queues a batch of location checks with the same rules as <see cref="CheckLocation"/>.</summary>
    bool CheckLocations(IEnumerable<long> locationIds);

    /// <summary>
    /// True when the authoritative server checked set for this connection already contains
    /// the location. Used by #83 to merge already-sent clears and avoid a duplicate goal.
    /// </summary>
    bool IsLocationChecked(long locationId);

    /// <summary>
    /// True when the mod has queued the location but the server has not confirmed it yet
    /// (#131). <see cref="ISessionInfo.PendingChecks"/> is only a count; this is the
    /// read-only per-id view the progress screen needs. It never changes the sender.
    /// </summary>
    bool IsLocationPending(long locationId);

    /// <summary>Sends the goal status packet after the clear location (#83).</summary>
    bool SendGoalAchieved();

    /// <summary>Sends a client status update.</summary>
    bool SendClientStatus(ApClientStatus status);

    /// <summary>Creates hints through the bounded sender (#89).</summary>
    bool CreateHints(IReadOnlyCollection<long> locations, int playerSlot, ApHintStatus status = ApHintStatus.Unspecified);

    /// <summary>
    /// Last hint snapshot for the slot/team (#102). It is replaced atomically on the
    /// Unity main thread; an empty list means no hints or no subscription yet.
    /// </summary>
    IReadOnlyList<ApHint> Hints { get; }

    /// <summary>
    /// Requests a server-side hint for an item name (#102). AP 0.6.8 resolves the
    /// name, applies the hint cost and broadcasts the result; the mod only sends
    /// <c>!hint &lt;name&gt;</c> through the bounded sender. Refused while disconnected
    /// or when the name is empty, too long or contains control characters.
    /// </summary>
    bool RequestHint(string itemName);

    /// <summary>Sends a DeathLink bounce. Never queued across a disconnect (#85).</summary>
    bool SendDeathLink(string? cause = null);

    /// <summary>Sends a chat line through the bounded sender.</summary>
    bool Say(string text);
}
