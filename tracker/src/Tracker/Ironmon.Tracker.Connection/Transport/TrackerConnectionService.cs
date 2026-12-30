using System.Net;
using System.Net.Sockets;
using System.Text.Json;
using Ironmon.Tracker.Collection;
using Ironmon.Tracker.Connection.Nicknames;
using Ironmon.Tracker.Connection.Obtainability;
using Ironmon.Tracker.Connection.Presentation;

namespace Ironmon.Tracker.Connection.Transport;

/// <summary>
/// Accepts one persistent game connection on the tracker loopback endpoint.
/// </summary>
public sealed class TrackerConnectionService : IAsyncDisposable
{
    private const string ObtainabilityIncompleteErrorCode = "obtainability_incomplete";
    private static readonly TimeSpan ObtainabilityPrecalculationInterval = TimeSpan.FromMilliseconds(250);
    private readonly Lock _lifecycleSync = new();
    private readonly TrackerDiagnosticAccessNotifier? _diagnosticAccessNotifier;
    private readonly TrackerDiagnosticsStore _diagnostics;
    private readonly TrackerGameEventProcessor _events;
    private readonly TrackerConnectionOptions _options;
    private readonly TrackerRequestSession _requests;
    private readonly TrackerConnectionState _state;
    private readonly GameplayCollectionStore? _collection;
    private readonly INicknameExchange? _nicknames;
    private CancellationTokenSource? _cancellation;
    private TcpListener? _listener;
    private FusionRecipeServer? _fusionRecipes;
    private Task? _runTask;
    private bool _disposed;

    /// <summary>
    /// Initializes the tracker connection service.
    /// </summary>
    /// <param name="options">The listener and handshake options.</param>
    /// <param name="diagnostics">The bounded connection and protocol diagnostic store.</param>
    /// <param name="state">The shared connection state.</param>
    /// <param name="runState">The shared live run state.</param>
    /// <param name="knowledge">The tracker-owned discovery and annotation store.</param>
    /// <param name="areaDiscoveries">The tracker-owned area discovery store.</param>
    /// <param name="completedRuns">The tracker-owned completed-run recipe archive.</param>
    /// <param name="diagnosticAccess">The current signed diagnostic access, when configured.</param>
    /// <param name="collection">The independent gameplay collector, when configured.</param>
    /// <param name="nicknames">The paired naming app, when the tracker supports nickname suggestions.</param>
    /// <exception cref="ArgumentNullException">Thrown when an argument is null.</exception>
    public TrackerConnectionService(TrackerConnectionOptions options, TrackerDiagnosticsStore diagnostics, TrackerConnectionState state, TrackerRunState runState, TrackerKnowledgeStore knowledge, AreaDiscoveryStore areaDiscoveries, CompletedRunArchive completedRuns, DiagnosticAccessService? diagnosticAccess = null, GameplayCollectionStore? collection = null, INicknameExchange? nicknames = null)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(diagnostics);
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(runState);
        ArgumentNullException.ThrowIfNull(knowledge);
        ArgumentNullException.ThrowIfNull(areaDiscoveries);
        ArgumentNullException.ThrowIfNull(completedRuns);
        _options = options;
        _diagnostics = diagnostics;
        _requests = new TrackerRequestSession(diagnostics);
        Requests = new TrackerRequestClient(_requests, options, state, areaDiscoveries, diagnosticAccess, knowledge);
        _state = state;
        _collection = collection;
        _nicknames = nicknames;
        _events = new TrackerGameEventProcessor(state, runState, knowledge, areaDiscoveries, completedRuns, _requests, Requests);
        if (diagnosticAccess is not null)
            _diagnosticAccessNotifier = new TrackerDiagnosticAccessNotifier(diagnosticAccess, diagnostics, state, _requests, Requests);
    }

    /// <summary>
    /// Gets the actual bound loopback port after the listener starts.
    /// </summary>
    public int BoundPort { get; private set; }

    /// <summary>
    /// Gets the validated game request client attached to this connection.
    /// </summary>
    public TrackerRequestClient Requests { get; }

    /// <summary>
    /// Gets whether both the tracker launch mode and connected game authorize debug access.
    /// </summary>
    public bool DebugAuthorized => Requests.DebugAuthorized;

    /// <summary>
    /// Starts listening for the game without blocking the calling thread.
    /// </summary>
    /// <exception cref="ObjectDisposedException">Thrown after the service is disposed.</exception>
    public void Start()
    {
        lock (_lifecycleSync)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            if (_runTask is not null)
                return;

            try
            {
                _cancellation = new CancellationTokenSource();
                _listener = new TcpListener(IPAddress.Loopback, _options.Port);
                _listener.Start();
                BoundPort = ((IPEndPoint)_listener.LocalEndpoint).Port;
                _fusionRecipes = new FusionRecipeServer(FusionRecipeServer.PipeNameForPort(BoundPort), Requests.FusionMappings);
                _fusionRecipes.Start();
                _state.Publish(TrackerConnectionStatus.Waiting);
                _diagnostics.RecordLifecycle(TrackerDiagnosticConstants.Listening, $"{IPAddress.Loopback}:{BoundPort}");
                _runTask = RunAsync(_listener, _cancellation.Token);
            }
            catch (Exception exception) when (exception is SocketException or IOException or UnauthorizedAccessException)
            {
                _fusionRecipes?.Dispose();
                _fusionRecipes = null;
                _listener?.Stop();
                _cancellation?.Dispose();
                _cancellation = null;
                _listener = null;
                BoundPort = 0;
                _state.Publish(TrackerConnectionStatus.Error, lastError: exception.Message);
                _diagnostics.RecordError(exception);
            }
        }
    }

    /// <summary>
    /// Stops accepting and processing game connections.
    /// </summary>
    /// <returns>A task representing listener shutdown.</returns>
    public async ValueTask StopAsync()
    {
        Task? runTask;
        ValueTask recipeShutdown;
        CancellationTokenSource? cancellation;
        lock (_lifecycleSync)
        {
            runTask = _runTask;
            cancellation = _cancellation;
            _runTask = null;
            _cancellation = null;
            cancellation?.Cancel();
            _listener?.Stop();
            _listener = null;
            recipeShutdown = _fusionRecipes?.DisposeAsync() ?? ValueTask.CompletedTask;
            _fusionRecipes = null;
            BoundPort = 0;
        }

        await recipeShutdown.ConfigureAwait(false);
        if (runTask is null)
            return;

        await runTask.ConfigureAwait(false);
        cancellation?.Dispose();
        _state.Publish(TrackerConnectionStatus.Stopped);
        _diagnostics.RecordLifecycle(TrackerDiagnosticConstants.Stopped, "Tracker listener stopped.");
    }

    /// <summary>
    /// Stops the listener and releases lifecycle resources.
    /// </summary>
    /// <returns>A task representing asynchronous disposal.</returns>
    public async ValueTask DisposeAsync()
    {
        if (_disposed)
            return;

        if (_diagnosticAccessNotifier is not null)
            await _diagnosticAccessNotifier.DisposeAsync().ConfigureAwait(false);

        await StopAsync().ConfigureAwait(false);
        _requests.Dispose();
        _disposed = true;
    }

    /// <summary>
    /// Accepts and processes game clients until listener shutdown.
    /// </summary>
    /// <param name="listener">The active loopback listener.</param>
    /// <param name="cancellationToken">The token that stops the listener.</param>
    /// <returns>A task representing the listener loop.</returns>
    private async Task RunAsync(TcpListener listener, CancellationToken cancellationToken)
    {
        while (!cancellationToken.IsCancellationRequested)
        {
            TcpClient client;
            try
            {
                client = await listener.AcceptTcpClientAsync(cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                break;
            }
            catch (SocketException) when (cancellationToken.IsCancellationRequested)
            {
                break;
            }
            catch (ObjectDisposedException) when (cancellationToken.IsCancellationRequested)
            {
                break;
            }

            try
            {
                await HandleClientAsync(client, cancellationToken).ConfigureAwait(false);
                if (!cancellationToken.IsCancellationRequested)
                {
                    _state.Publish(TrackerConnectionStatus.Waiting);
                    _diagnostics.RecordLifecycle(TrackerDiagnosticConstants.Disconnected, "Game connection closed.");
                }
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception exception) when (exception is IOException or SocketException or TrackerProtocolException)
            {
                _state.Publish(TrackerConnectionStatus.Error, lastError: exception.Message);
                _diagnostics.RecordError(exception);
            }
            finally
            {
                client.Dispose();
            }
        }
    }

    /// <summary>
    /// Completes the handshake and processes one persistent game connection.
    /// </summary>
    /// <remarks>
    /// Negotiates diagnostic access and enables simple move-power completion only for matching catalog fingerprints.
    /// </remarks>
    /// <param name="client">The accepted loopback game client.</param>
    /// <param name="cancellationToken">The token that stops the connection.</param>
    /// <returns>A task representing the client connection.</returns>
    private async Task HandleClientAsync(TcpClient client, CancellationToken cancellationToken)
    {
        client.NoDelay = true;
        _state.Publish(TrackerConnectionStatus.Handshaking);
        _diagnostics.RecordLifecycle(TrackerDiagnosticConstants.Handshaking, client.Client.RemoteEndPoint?.ToString() ?? "Loopback game client");
        NetworkStream stream = client.GetStream();
        using TrackerMessageReader reader = new(stream, leaveOpen: true);
        await using TrackerMessageWriter writer = new(stream, leaveOpen: true);

        TrackerMessage handshakeMessage = await ReadHandshakeAsync(reader, cancellationToken).ConfigureAwait(false);
        _diagnostics.RecordIncoming(handshakeMessage);
        GameHandshakePayload game = ValidateGameHandshake(handshakeMessage);
        writer.LookupRequestEncoding = game.LookupRequestEncoding;
        _events.SelectRun(game.RunId);
        Requests.ObtainabilityProgress.Reset();
        IReadOnlyList<string> diagnosticCapabilities = Requests.GetNegotiatedDiagnosticCapabilities(game);
        await using TrackerNicknameBridge? naming = _nicknames is not null && game.NicknameProtocolVersion == 1 && game.ManagementProtocolVersion == RunManagementProtocol.Version && !string.IsNullOrEmpty(game.SessionId)
            ? new(_nicknames, game.SessionId, _requests, _state, _diagnostics)
            : null;
        TrackerHandshakePayload tracker = new(_options.TrackerVersion, _options.DebugRequested, _options.AutoSelectStarter, _options.MaximumStarterBaseStatTotal, _options.FavoriteSpeciesIds, diagnosticCapabilities)
        {
            Features = _options.Features,
            AutomaticReset = _options.AutomaticReset,
            ToggleSpeed = _options.ToggleSpeed,
            CollectionProtocolVersion = _collection is null ? 0 : GameplayCollectionProtocol.Version,
            CollectionCompressionVersion = _collection is null ? 0 : GameplayCollectionProtocol.CompressionVersion,
            AchievementProtocolVersion = _collection is null ? 0 : GameplayCollectionProtocol.AchievementVersion,
            AchievementOverlayVersion = _collection is not null && Requests.HasAchievementOverlay && game.AchievementOverlayVersion == GameplayCollectionProtocol.AchievementOverlayVersion ? GameplayCollectionProtocol.AchievementOverlayVersion : 0,
            ManagementProtocolVersion = game.ManagementProtocolVersion == RunManagementProtocol.Version ? RunManagementProtocol.Version : 0,
            RivalFusionWorkerVersion = RivalFusionWorkPayload.CurrentVersion,
            WardrobeProtocolVersion = game.WardrobeProtocolVersion == Ironmon.Tracker.Protocol.Wardrobe.WardrobeProtocol.Version ? Ironmon.Tracker.Protocol.Wardrobe.WardrobeProtocol.Version : 0,
            WardrobeAchievementRewardsVersion = _collection is not null && game.WardrobeAchievementRewardsVersion == Ironmon.Tracker.Protocol.Wardrobe.WardrobeRewardProtocol.Version ? Ironmon.Tracker.Protocol.Wardrobe.WardrobeRewardProtocol.Version : 0,
            SessionId = game.SessionId,
            SimpleMovePowerSupported = TrackerSimpleMovePowerPresentation.SupportsCatalogue(game.SimpleMovePowerCatalogueFingerprint),
            DefenseDamageProfileVersion = TrackerDefenseDamageProfilePresentation.SupportedVersion(game.DefenseDamageProfileVersion),
            DoublesRosterVersion = game.DoublesRosterVersion == 1 ? 1 : 0,
            NicknameSettings = naming?.InitialSettings,
            SimpleMovePowerCatalogueFingerprint = TrackerSimpleMovePowerPresentation.SupportsCatalogue(game.SimpleMovePowerCatalogueFingerprint) ? game.SimpleMovePowerCatalogueFingerprint : null,
            GameRoot = game.GameRoot
        };
        TrackerMessage trackerHandshake = TrackerMessageFactory.CreateEvent(TrackerEvents.TrackerConnected, TrackerProtocol.InitialEventSequence, tracker, game.RunId, game.BattleId);
        await writer.WriteAsync(trackerHandshake, cancellationToken).ConfigureAwait(false);
        _diagnostics.RecordOutgoing(trackerHandshake);

        string requestId = Guid.NewGuid().ToString(TrackerProtocol.RequestIdFormat);
        Dictionary<string, object?> emptyPayload = [];
        TrackerMessage request = TrackerMessageFactory.CreateRequest(requestId, TrackerCommands.CurrentState, emptyPayload, game.RunId, game.BattleId);
        await writer.WriteAsync(request, cancellationToken).ConfigureAwait(false);
        _diagnostics.RecordOutgoing(request);
        _requests.Connect(writer);

        _state.Publish(TrackerConnectionStatus.Connected, game);
        Requests.Wardrobe.Connect(game);
        _diagnostics.RecordLifecycle(TrackerDiagnosticConstants.Connected, $"Infinite Fusion {game.GameVersion} · Ironmon {game.IronmonVersion}");

        using CancellationTokenSource precalculationCancellation = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        Task precalculation = RunObtainabilityPrecalculationAsync(precalculationCancellation.Token);
        Task heartbeat = game.ManagementProtocolVersion == RunManagementProtocol.Version
            ? RunHeartbeatAsync(game.SessionId, precalculationCancellation.Token)
            : Task.CompletedTask;
        try
        {
            naming?.Connect();
            await ReadMessagesAsync(reader, requestId, game, naming, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            precalculationCancellation.Cancel();
            try
            {
                await Task.WhenAll(precalculation, heartbeat).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (precalculationCancellation.IsCancellationRequested)
            {
            }

            Requests.ObtainabilityProgress.Reset();
            Requests.Wardrobe.Disconnect();
            ClearRequestSession();
        }
    }

    /// <summary>
    /// Sends independent heartbeats even while game requests are busy.
    /// </summary>
    /// <param name="sessionId">The connected game process identity.</param>
    /// <param name="cancellationToken">Stops heartbeats when this connection ends.</param>
    /// <returns>A task representing the heartbeat loop until the connection is canceled or an event write fails.</returns>
    private async Task RunHeartbeatAsync(string? sessionId, CancellationToken cancellationToken)
    {
        using PeriodicTimer timer = new(TimeSpan.FromSeconds(1));
        while (await timer.WaitForNextTickAsync(cancellationToken).ConfigureAwait(false))
            await _requests.SendEventAsync(RunManagementProtocol.HeartbeatEvent, new { SessionId = sessionId }, null, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Advances authorized active-run obtainability in small tracker-driven batches while the game remains connected.
    /// </summary>
    /// <param name="cancellationToken">The token that stops work for the current game connection.</param>
    /// <returns>A task representing the background polling loop.</returns>
    private async Task RunObtainabilityPrecalculationAsync(CancellationToken cancellationToken)
    {
        while (!cancellationToken.IsCancellationRequested)
        {
            TrackerConnectionSnapshot snapshot = _state.Snapshot;
            string? runId = snapshot.CurrentState?.RunId ?? snapshot.Game?.RunId;
            bool runCompleted = snapshot.CurrentState?.CompletedRun is not null;
            bool activeRunPrepared = Requests.ObtainabilityProgress
                .GetActiveRunSnapshot(runId)
                .Status == TrackerObtainabilityProgressStatus.Complete;

            bool precalculationEligible = IsActiveRunObtainabilityPrecalculationEligible(
                snapshot.CurrentState?.IronmonActive == true,
                snapshot.CurrentState?.ActiveRunPreparationReady == true,
                runCompleted,
                runId,
                activeRunPrepared ? runId : Requests.PausedPreparationRunId,
                Requests.ArchiveObtainabilityPrecalculationSelected);

            if (precalculationEligible)
            {
                try
                {
                    await Requests.AdvanceActiveRunPreparationAsync(foreground: false, cancellationToken: cancellationToken).ConfigureAwait(false);
                }
                catch (Exception exception) when (exception is IOException or InvalidOperationException or TimeoutException or TrackerProtocolException)
                {
                    _diagnostics.RecordError(exception);
                }
            }
            await Task.Delay(ObtainabilityPrecalculationInterval, cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// Determines whether a response has exhausted every phase that background precalculation may advance.
    /// </summary>
    /// <param name="response">The current game-owned obtainability state.</param>
    /// <returns>True when background polling should stop for the run; otherwise false.</returns>
    internal static bool IsObtainabilityPrecalculationFinished(PokemonObtainabilityResponsePayload response)
    {
        ArgumentNullException.ThrowIfNull(response);
        return response.Complete || response.BackgroundComplete;
    }

    /// <summary>
    /// Determines whether the connected active run may receive automatic background preparation.
    /// </summary>
    /// <param name="ironmonActive">Whether the connected game reports an active Ironmon mode.</param>
    /// <param name="preparationReady">Whether the game has reached the safe background-preparation boundary.</param>
    /// <param name="runCompleted">Whether the current run has already completed.</param>
    /// <param name="runId">The connected run identifier.</param>
    /// <param name="excludedRunId">The run identifier already prepared or stopped by a terminal failure.</param>
    /// <param name="archiveSelected">Whether an explicitly expanded archived run owns preparation.</param>
    /// <returns>True when active-run background preparation may advance; otherwise false.</returns>
    internal static bool IsActiveRunObtainabilityPrecalculationEligible(bool ironmonActive, bool preparationReady, bool runCompleted, string? runId, string? excludedRunId, bool archiveSelected)
    {
        return ironmonActive
            && preparationReady
            && !runCompleted
            && !string.IsNullOrWhiteSpace(runId)
            && runId != excludedRunId
            && !archiveSelected;

    }

    /// <summary>
    /// Determines whether a rejected obtainability request represents a terminal adapter failure for the run.
    /// </summary>
    /// <param name="exception">The rejected tracker request or deterministic native-worker failure.</param>
    /// <returns>True when polling the same run cannot make further progress.</returns>
    internal static bool IsObtainabilityPrecalculationTerminalFailure(Exception exception)
    {
        ArgumentNullException.ThrowIfNull(exception);
        return exception is InvalidOperationException
            || exception is TrackerProtocolException protocolException
                && protocolException.ErrorCode is ObtainabilityIncompleteErrorCode or TrackerErrorCodes.InvalidQuery or TrackerErrorCodes.ResponseTooLarge;
    }

    /// <summary>
    /// Reads the first client message within the configured handshake timeout.
    /// </summary>
    /// <param name="reader">The persistent message reader.</param>
    /// <param name="cancellationToken">The token that stops the connection.</param>
    /// <returns>The non-null handshake message.</returns>
    /// <exception cref="TrackerProtocolException">Thrown when the client closes before its handshake.</exception>
    private async Task<TrackerMessage> ReadHandshakeAsync(TrackerMessageReader reader, CancellationToken cancellationToken)
    {
        using CancellationTokenSource timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(_options.HandshakeTimeout);
        try
        {
            TrackerMessage? message = await reader.ReadAsync(timeout.Token).ConfigureAwait(false);
            return message ?? throw new TrackerProtocolException("The game closed before sending its handshake.");
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw new TrackerProtocolException("The game handshake timed out.");
        }
    }

    /// <summary>
    /// Validates and deserializes the game handshake event.
    /// </summary>
    /// <param name="message">The first client message.</param>
    /// <returns>The validated game handshake.</returns>
    /// <exception cref="TrackerProtocolException">Thrown when the message is not a game handshake.</exception>
    private static GameHandshakePayload ValidateGameHandshake(TrackerMessage message)
    {
        if (message.Type != TrackerMessageType.Event || message.Event != TrackerEvents.GameConnected)
            throw new TrackerProtocolException("The first game message must be game_connected.");

        const string historyFormat = "run_history_format";
        if (message.Payload.ValueKind != JsonValueKind.Object
            || !message.Payload.TryGetProperty(historyFormat, out JsonElement format)
            || format.ValueKind != JsonValueKind.Number
            || !format.TryGetInt32(out int version)
            || version != GameHandshakePayload.CurrentRunHistoryFormat)
        {
            throw new TrackerProtocolException("This game uses an incompatible Ironmon run format. Update the game and start a new Ironmon save.");
        }

        return TrackerJson.DeserializePayload<GameHandshakePayload>(message.Payload);
    }

    /// <summary>
    /// Reads messages until the game disconnects and applies connection-level responses.
    /// </summary>
    /// <param name="reader">The persistent message reader.</param>
    /// <param name="currentStateRequestId">The current-state correlation identifier.</param>
    /// <param name="game">The connected game's handshake.</param>
    /// <param name="naming">The optional nickname exchange for this game session.</param>
    /// <param name="cancellationToken">The token that stops the connection.</param>
    /// <returns>A task representing the persistent read loop.</returns>
    private async Task ReadMessagesAsync(TrackerMessageReader reader, string currentStateRequestId, GameHandshakePayload game, TrackerNicknameBridge? naming, CancellationToken cancellationToken)
    {
        string? rewardSessionId = game.WardrobeAchievementRewardsVersion == Ironmon.Tracker.Protocol.Wardrobe.WardrobeRewardProtocol.Version ? game.SessionId : null;
        using GameplayCollectionReceiver? collection = _collection is null ? null : new(_collection, _requests, _diagnostics, game.AchievementProtocolVersion == GameplayCollectionProtocol.AchievementVersion, rewardSessionId);
        if (collection is not null)
            await collection.SendWardrobeRewardsAsync(game.RunId, cancellationToken).ConfigureAwait(false);

        while (!cancellationToken.IsCancellationRequested)
        {
            TrackerMessage? message = await reader.ReadAsync(cancellationToken).ConfigureAwait(false);
            if (message is null)
                return;

            _diagnostics.RecordIncoming(message);
            if (message.Type == TrackerMessageType.Event)
            {
                if (message.Event is TrackerEvents.NicknameRequested or TrackerEvents.NicknameCompleted)
                {
                    if (naming is not null)
                        await naming.HandleAsync(message, cancellationToken).ConfigureAwait(false);

                    continue;
                }

                if (message.Event is GameplayCollectionProtocol.AchievementOverlayStart or GameplayCollectionProtocol.AchievementOverlayFrame or GameplayCollectionProtocol.AchievementOverlayStop)
                {
                    await Requests.HandleAchievementOverlayAsync(message, _collection, game, cancellationToken).ConfigureAwait(false);
                    continue;
                }

                if (message.Event is GameplayCollectionProtocol.Batch or GameplayCollectionProtocol.CompressedBatch or GameplayCollectionProtocol.Chunk or GameplayCollectionProtocol.AchievementPoll or GameplayCollectionProtocol.AchievementAcknowledged or Ironmon.Tracker.Protocol.Wardrobe.WardrobeRewardProtocol.Acknowledged)
                {
                    if (collection is not null)
                        await collection.ProcessAsync(message, cancellationToken).ConfigureAwait(false);

                    continue;
                }

                if (naming is not null && message.Event == TrackerEvents.RunStarted && message.RunId != _state.Snapshot.CurrentState?.RunId)
                    await naming.CancelAllAsync().ConfigureAwait(false);

                await _events.ProcessAsync(message, game, cancellationToken).ConfigureAwait(false);
                continue;
            }

            if (message.Type == TrackerMessageType.Response && message.RequestId != currentStateRequestId)
            {
                _requests.TryComplete(message);
                continue;
            }

            if (message.Type != TrackerMessageType.Response || message.RequestId != currentStateRequestId)
                continue;

            if (message.Success != true)
                throw new TrackerProtocolException(message.Error?.Message ?? "The current_state request failed.");

            GameCurrentStatePayload currentState = TrackerGameEventProcessor.ReadSnapshot(message.Payload);
            _events.RecoverCurrentState(game, currentState);
        }
    }

    /// <summary>
    /// Clears the active request writer and fails outstanding requests after disconnection.
    /// </summary>
    private void ClearRequestSession()
    {
        Requests.Disconnect();
    }
}
