using Ironmon.Tracker.Connection.Obtainability;
using System.Buffers.Binary;
using System.IO.Pipes;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;

namespace Ironmon.Tracker.Tests.Connection;

/// <summary>
/// Verifies persistent loopback connection, handshake, recovery, and error behavior.
/// </summary>
public sealed partial class TrackerConnectionServiceTests : IDisposable
{
    private const string _starterScene = "run-2:starter-1";
    private const string _activeRunId = "active-run";
    private const string _archivedRunId = "archived-run";
    private const string _lookupResponseEncoding = "lookup_response_encoding";
    private const string _preparationTestGameVersion = "6.8.0";
    private const string _preparationTestIronmonVersion = "0.8.5";
    private const string _preparationTestTrackerVersion = "0.1.0";
    private const string _fusionPreparationFailureCode = "fusion_lookup_failed";
    private const string _testGenerationProfileId = "0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef";
    private const string _fourCategoryPoolMagic = "IRFPOOL3";
    private const string _startupIdentity = "startup-service";
    private const string _startupLoadingPhase = "loading_save";
    private const string _startupWorldPhase = "world_data";
    private const string _lateStartupIdentity = "older-startup-service";
    private static readonly TimeSpan _backgroundRequestTimeout = TimeSpan.FromSeconds(10);
    private readonly List<string> _roots = [];

    /// <summary>
    /// Initializes the tracker connection service tests.
    /// </summary>
    public TrackerConnectionServiceTests()
    {
    }

    /// <summary>
    /// Verifies recipe generation over the tracker's private pipe before the game handshake, including a disconnected client.
    /// </summary>
    /// <returns>Completion when the accepted prototype's complete recipe and inverse tables have been checked.</returns>
    [Fact]
    public async Task RecipePipeRecoversFromAbandonedAndInvalidRequestsBeforeHandshake()
    {
        TrackerConnectionOptions options = new(0, _preparationTestTrackerVersion, false, TimeSpan.FromSeconds(2));
        await using TrackerConnectionService service = new(options, new TrackerDiagnosticsStore(), new TrackerConnectionState(), new TrackerRunState(), CreateKnowledgeStore(), CreateAreaDiscoveryStore(), CreateCompletedRunArchive());
        service.Start();
        Assert.NotEqual(0, service.BoundPort);
        string name = FusionRecipeServer.PipeNameForPort(service.BoundPort);
        using CancellationTokenSource deadline = new(TimeSpan.FromMinutes(2));
        byte[] header = new byte[sizeof(int)];
        using (NamedPipeClientStream abandoned = new(".", name, PipeDirection.InOut, PipeOptions.Asynchronous))
        {
            await abandoned.ConnectAsync(deadline.Token);
            BinaryPrimitives.WriteInt32LittleEndian(header, 400);
            await abandoned.WriteAsync(header, deadline.Token);
        }
        using (NamedPipeClientStream invalid = new(".", name, PipeDirection.InOut, PipeOptions.Asynchronous))
        {
            await invalid.ConnectAsync(deadline.Token);
            BinaryPrimitives.WriteInt32LittleEndian(header, int.MaxValue);
            await invalid.WriteAsync(header, deadline.Token);
            await invalid.ReadExactlyAsync(header, deadline.Token);
            int errorLength = -BinaryPrimitives.ReadInt32LittleEndian(header);
            Assert.InRange(errorLength, 1, 4096);
            await invalid.ReadExactlyAsync(new byte[errorLength], deadline.Token);
        }

        using NamedPipeClientStream paused = new(".", name, PipeDirection.InOut, PipeOptions.Asynchronous);
        await paused.ConnectAsync(deadline.Token);
        BinaryPrimitives.WriteInt32LittleEndian(header, 400);
        await paused.WriteAsync(header, deadline.Token);

        using NamedPipeClientStream valid = new(".", name, PipeDirection.InOut, PipeOptions.Asynchronous);
        await valid.ConnectAsync(deadline.Token);
        PlayerFusionMappingWorkerCatalog catalog = PlayerFusionMappingWorkerCatalog.Load();
        byte[] request = CreateRecipeRequest(catalog);
        BinaryPrimitives.WriteInt32LittleEndian(header, request.Length);
        await valid.WriteAsync(header, deadline.Token);
        await valid.WriteAsync(request, deadline.Token);
        await valid.ReadExactlyAsync(header, deadline.Token);
        int normalCount = catalog.NormalSpeciesCount;
        int orderedSlots = normalCount * (normalCount + 1);
        int forwardCount = orderedSlots / 2;
        int mapBytes = 84 + sizeof(int) * (forwardCount + 2 * (orderedSlots + 1));
        Assert.Equal(mapBytes, BinaryPrimitives.ReadInt32LittleEndian(header));
        byte[] map = new byte[mapBytes];
        await valid.ReadExactlyAsync(map, deadline.Token);
        Assert.True(map.AsSpan(0, 8).SequenceEqual("IRFMAP04"u8));
        Assert.Equal(SHA256.HashData(request), map[8..40]);
        Assert.Equal(SHA256.HashData(map[..^32]), map[^32..]);
        foreach (PlayerFusionReferenceMapping reference in catalog.VerificationMappings)
        {
            int first = reference.FirstMaterialId;
            int index = (first - 1) * (2 * normalCount - first + 2) / 2 + reference.SecondMaterialId - first;
            Assert.Equal(reference.FirstResultId, BinaryPrimitives.ReadInt32LittleEndian(map.AsSpan(52 + index * sizeof(int))));
            int canonicalIndex = forwardCount + reference.FirstResultId;
            Assert.NotEqual(0, BinaryPrimitives.ReadInt32LittleEndian(map.AsSpan(52 + canonicalIndex * sizeof(int))));
        }

        await service.StopAsync().AsTask().WaitAsync(deadline.Token);
    }

    /// <summary>
    /// Verifies that a valid four-category recipe request cannot receive a map built with the current schedule.
    /// </summary>
    [Fact]
    public void RecipeMapRejectsFourCategoryPoolRequest()
    {
        byte[] request = CreateRecipeRequest(PlayerFusionMappingWorkerCatalog.Load());
        System.Text.Encoding.ASCII.GetBytes(_fourCategoryPoolMagic, request);
        Assert.Throws<InvalidDataException>(() => FusionRecipeMap.Generate(request, new PlayerFusionMappingCoordinator()));
    }

    /// <summary>
    /// Encodes the pinned production reference seed and sprite pool in the game's compact request format.
    /// </summary>
    /// <param name="catalog">The generated reference catalogue.</param>
    /// <returns>The complete little-endian pool request.</returns>
    private static byte[] CreateRecipeRequest(PlayerFusionMappingWorkerCatalog catalog)
    {
        using MemoryStream buffer = new();
        using BinaryWriter writer = new(buffer);
        writer.Write("IRFPOOL4"u8);
        writer.Write(catalog.VerificationSeed);
        writer.Write(catalog.NormalSpeciesCount);
        writer.Write(catalog.CustomFusionPoolVersion);
        writer.Write(catalog.CustomFusionPool.Count);
        writer.Write(System.Text.Encoding.ASCII.GetBytes(catalog.BaseStatSourceFingerprint));
        writer.Write(System.Text.Encoding.ASCII.GetBytes(catalog.CustomFusionPoolFingerprint));
        writer.Write(Convert.FromHexString(_testGenerationProfileId));
        byte[] membership = new byte[(catalog.NormalSpeciesCount * catalog.NormalSpeciesCount + 7) / 8];
        foreach (PlayerFusionTargetSpecies target in catalog.CustomFusionPool)
        {
            int position = ((target.PackedComponents >> 10) - 1) * catalog.NormalSpeciesCount + (target.PackedComponents & 1023) - 1;
            membership[position >> 3] |= (byte)(1 << (position & 7));
        }

        writer.Write(membership);
        return buffer.ToArray();
    }

    /// <summary>
    /// Verifies detached startup events arrive over the real receiver before current state and survive run recovery.
    /// </summary>
    /// <returns>Completion after startup stages, run identity preservation and disconnect cleanup are verified.</returns>
    [Fact]
    public async Task StartupStagesArriveWhileInitialCurrentStateRequestIsPending()
    {
        TrackerConnectionOptions options = new(0, _preparationTestTrackerVersion, false, TimeSpan.FromSeconds(2));
        TrackerConnectionState state = new();
        TrackerKnowledgeStore knowledge = CreateKnowledgeStore();
        await using TrackerConnectionService service = new(options, new TrackerDiagnosticsStore(), state, new TrackerRunState(), knowledge, CreateAreaDiscoveryStore(), CreateCompletedRunArchive());
        service.Start();
        using TcpClient client = new();
        await client.ConnectAsync(IPAddress.Loopback, service.BoundPort);
        using TrackerMessageReader reader = new(client.GetStream(), leaveOpen: true);
        await using TrackerMessageWriter writer = new(client.GetStream(), leaveOpen: true);
        GameHandshakePayload game = new(_preparationTestGameVersion, _preparationTestIronmonVersion, true, false, TrackerTestPaths.GameRoot, _activeRunId, null);
        await writer.WriteAsync(TrackerMessageFactory.CreateEvent(TrackerEvents.GameConnected, 0, game, _activeRunId));
        _ = await reader.ReadAsync().AsTask().WaitAsync(_backgroundRequestTimeout);
        TrackerMessage initial = Assert.IsType<TrackerMessage>(await reader.ReadAsync().AsTask().WaitAsync(_backgroundRequestTimeout));
        Assert.Equal(TrackerCommands.CurrentState, initial.Command);
        TaskCompletionSource running = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TaskCompletionSource world = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TaskCompletionSource complete = new(TaskCreationOptions.RunContinuationsAsynchronously);
        state.StartupPreparation.Changed += (_, _) =>
        {
            TrackerStartupPreparationSnapshot progress = state.StartupPreparation.Snapshot;
            if (progress.Status == TrackerStartupPreparationStatus.Running)
                running.TrySetResult();

            if (progress.Phase == _startupWorldPhase)
                world.TrySetResult();

            if (progress.Status == TrackerStartupPreparationStatus.Complete)
                complete.TrySetResult();
        };
        StartupPreparationProgressPayload startup = new() { PreparationId = _startupIdentity, Status = StartupPreparationProgressPayload.RunningStatus, Phase = _startupLoadingPhase };
        await writer.WriteAsync(TrackerMessageFactory.CreateEvent(TrackerEvents.StartupPreparationProgress, 0, startup, string.Empty));
        await running.Task.WaitAsync(_backgroundRequestTimeout);
        Assert.Null(state.Snapshot.CurrentState);
        Assert.Equal(_activeRunId, knowledge.RunId);
        GameCurrentStatePayload recovered = new(true, _archivedRunId, null, 77);
        await writer.WriteAsync(TrackerMessageFactory.CreateEvent(TrackerEvents.RunStarted, 77, recovered, _archivedRunId));
        await WaitForSnapshotAsync(state, snapshot => snapshot.CurrentState?.RunId == _archivedRunId);
        Assert.Equal(TrackerStartupPreparationStatus.Running, state.StartupPreparation.Snapshot.Status);
        await writer.WriteAsync(TrackerMessageFactory.CreateEvent(TrackerEvents.StartupPreparationProgress, 0, new StartupPreparationProgressPayload { PreparationId = _lateStartupIdentity, Status = StartupPreparationProgressPayload.CompleteStatus, Phase = _startupWorldPhase }, string.Empty));
        await writer.WriteAsync(TrackerMessageFactory.CreateEvent(TrackerEvents.StartupPreparationProgress, 0, new StartupPreparationProgressPayload { PreparationId = _startupIdentity, Status = StartupPreparationProgressPayload.RunningStatus, Phase = _startupWorldPhase }, string.Empty));
        await world.Task.WaitAsync(_backgroundRequestTimeout);
        Assert.Equal(_startupIdentity, state.StartupPreparation.Snapshot.PreparationId);
        Assert.Equal(TrackerStartupPreparationStatus.Running, state.StartupPreparation.Snapshot.Status);
        Assert.Equal(77, state.Snapshot.CurrentState?.Sequence);
        Assert.Equal(_archivedRunId, knowledge.RunId);
        await writer.WriteAsync(TrackerMessageFactory.CreateEvent(TrackerEvents.StartupPreparationProgress, 0, new StartupPreparationProgressPayload { PreparationId = _startupIdentity, Status = StartupPreparationProgressPayload.CompleteStatus, Phase = _startupWorldPhase }, string.Empty));
        await complete.Task.WaitAsync(_backgroundRequestTimeout);
        client.Close();
        await WaitForSnapshotAsync(state, snapshot => snapshot.Status == TrackerConnectionStatus.Waiting);
        Assert.Same(TrackerStartupPreparationSnapshot.Idle, state.StartupPreparation.Snapshot);
    }

    /// <summary>
    /// Negotiates title management and keeps heartbeats independent of pending requests.
    /// </summary>
    /// <returns>A task representing handshake, pending snapshot request, and heartbeat assertions over a loopback connection.</returns>
    [Fact]
    public async Task TitleManagementNegotiatesSessionAndHeartbeatsWhileRequestIsPending()
    {
        const string sessionId = "title-session";
        TrackerConnectionOptions options = new(0, _preparationTestTrackerVersion, false, TimeSpan.FromSeconds(2)) { Features = new() { BattleQuickItems = false, FavoriteClause = false, EnforceBstLimit = false }, MaximumStarterBaseStatTotal = 400 };
        TrackerConnectionState state = new();
        await using TrackerConnectionService service = new(options, new TrackerDiagnosticsStore(), state, new TrackerRunState(), CreateKnowledgeStore(), CreateAreaDiscoveryStore(), CreateCompletedRunArchive());
        service.Start();
        using TcpClient client = new();
        await client.ConnectAsync(IPAddress.Loopback, service.BoundPort);
        using TrackerMessageReader reader = new(client.GetStream(), leaveOpen: true);
        await using TrackerMessageWriter writer = new(client.GetStream(), leaveOpen: true);
        GameHandshakePayload game = new(_preparationTestGameVersion, _preparationTestIronmonVersion, false, false, TrackerTestPaths.GameRoot, null, null)
        {
            ManagementProtocolVersion = RunManagementProtocol.Version,
            SessionId = sessionId
        };

        await writer.WriteAsync(TrackerMessageFactory.CreateEvent(TrackerEvents.GameConnected, 0, game));
        TrackerMessage handshake = Assert.IsType<TrackerMessage>(await reader.ReadAsync().AsTask().WaitAsync(_backgroundRequestTimeout));
        TrackerHandshakePayload tracker = TrackerJson.DeserializePayload<TrackerHandshakePayload>(handshake.Payload);
        Assert.Equal(sessionId, tracker.SessionId);
        Assert.Equal(game.GameRoot, tracker.GameRoot);
        Assert.Equal(RunManagementProtocol.Version, tracker.ManagementProtocolVersion);
        Assert.True(tracker.AutomaticReset);
        Assert.Equal(options.Features, tracker.Features);
        Assert.Equal(400, tracker.MaximumStarterBaseStatTotal);
        TrackerMessage initial = Assert.IsType<TrackerMessage>(await reader.ReadAsync().AsTask().WaitAsync(_backgroundRequestTimeout));
        await writer.WriteAsync(TrackerMessageFactory.CreateResponse(initial.RequestId!, new GameCurrentStatePayload(false, null, null, 0)));
        Task<GameManagementPayload> pending = service.Requests.GetGameManagementAsync();
        TrackerMessage menuRequest = Assert.IsType<TrackerMessage>(await reader.ReadAsync().AsTask().WaitAsync(_backgroundRequestTimeout));
        Assert.Equal(RunManagementProtocol.SnapshotCommand, menuRequest.Command);
        TrackerMessage heartbeat = Assert.IsType<TrackerMessage>(await reader.ReadAsync().AsTask().WaitAsync(_backgroundRequestTimeout));
        Assert.Equal(RunManagementProtocol.HeartbeatEvent, heartbeat.Event);
        Assert.Equal(sessionId, heartbeat.Payload.GetProperty("session_id").GetString());
        Assert.False(pending.IsCompleted);
        GameManagementPayload menu = new() { ProtocolVersion = RunManagementProtocol.Version, State = RunManagementProtocol.MainMenuState, MenuId = sessionId, Slots = [new() { Slot = "File H", Manual = true, Revision = "empty" }] };
        await writer.WriteAsync(TrackerMessageFactory.CreateResponse(menuRequest.RequestId!, menu));
        Assert.Equal("File H", (await pending).Slots.Single().Slot);
    }

    /// <summary>
    /// Removes every temporary persistence root owned by the current test.
    /// </summary>
    public void Dispose()
    {
        foreach (string root in _roots)
        {
            if (Directory.Exists(root))
                Directory.Delete(root, true);
        }
    }

    /// <summary>
    /// Verifies background polling stops when the finite calculation reports completion.
    /// </summary>
    [Theory]
    [InlineData(false, false, false)]
    [InlineData(true, false, true)]
    [InlineData(false, true, true)]
    public void ObtainabilityPrecalculationRecognizesTerminalResponses(bool complete, bool backgroundComplete, bool expected)
    {
        PokemonObtainabilityResponsePayload response = new() { Complete = complete, BackgroundComplete = backgroundComplete };

        Assert.Equal(expected, TrackerConnectionService.IsObtainabilityPrecalculationFinished(response));
    }

    /// <summary>
    /// Verifies an adapter failure stops repeated background requests for the same run.
    /// </summary>
    [Fact]
    public void ObtainabilityPrecalculationRecognizesTerminalAdapterFailure()
    {
        TrackerProtocolException exception = new("obtainability_incomplete", "An acquisition source could not be classified.");

        Assert.True(TrackerConnectionService.IsObtainabilityPrecalculationTerminalFailure(exception));
        Assert.True(TrackerConnectionService.IsObtainabilityPrecalculationTerminalFailure(new TrackerProtocolException(TrackerErrorCodes.InvalidQuery, "The worker result is malformed.")));
        Assert.True(TrackerConnectionService.IsObtainabilityPrecalculationTerminalFailure(new InvalidOperationException("Deterministic worker failure.")));
        Assert.False(TrackerConnectionService.IsObtainabilityPrecalculationTerminalFailure(new TrackerProtocolException("timeout", "Try again.")));
    }

    /// <summary>
    /// Verifies that a completed current run cannot restart automatic background preparation.
    /// </summary>
    [Theory]
    [InlineData(true, false, false, true)]
    [InlineData(false, false, false, false)]
    [InlineData(true, true, false, false)]
    [InlineData(true, false, true, false)]
    public void ActiveRunPrecalculationRequiresAReadyIncompleteUnclaimedRun(bool preparationReady, bool runCompleted, bool archiveSelected, bool expected)
    {
        bool eligible = TrackerConnectionService.IsActiveRunObtainabilityPrecalculationEligible(
            ironmonActive: true,
            preparationReady: preparationReady,
            runCompleted: runCompleted,
            runId: _activeRunId,
            excludedRunId: null,
            archiveSelected: archiveSelected);

        Assert.Equal(expected, eligible);
    }

    /// <summary>
    /// Verifies connecting to a ready active run starts background preparation without opening Lookup.
    /// </summary>
    /// <remarks>
    /// The bounded receive allows shared-runner scheduling delays while the request assertions verify automatic preparation.
    /// </remarks>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ReadyActiveRunStartsObtainabilityPrecalculationOnConnect(bool diagnosticAccess)
    {
        TrackerConnectionState state = new();
        TrackerConnectionOptions options = new(0, _preparationTestTrackerVersion, diagnosticAccess, TimeSpan.FromSeconds(2));
        await using TrackerConnectionService service = new(options, new TrackerDiagnosticsStore(), state, new TrackerRunState(), CreateKnowledgeStore(), CreateAreaDiscoveryStore(), CreateCompletedRunArchive());
        service.Start();

        using TcpClient client = new();
        await client.ConnectAsync(IPAddress.Loopback, service.BoundPort);
        NetworkStream stream = client.GetStream();
        using TrackerMessageReader reader = new(stream, leaveOpen: true);
        await using TrackerMessageWriter writer = new(stream, leaveOpen: true);
        GameHandshakePayload game = new(_preparationTestGameVersion, _preparationTestIronmonVersion, true, diagnosticAccess, TrackerTestPaths.GameRoot, _activeRunId, null);
        await writer.WriteAsync(TrackerMessageFactory.CreateEvent(TrackerEvents.GameConnected, 0, game, _activeRunId));

        _ = await reader.ReadAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(2));
        TrackerMessage currentStateRequest = Assert.IsType<TrackerMessage>(await reader.ReadAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(2)));
        GameCurrentStatePayload currentState = new(true, _activeRunId, null, 0, activeRunPreparationReady: true);
        await writer.WriteAsync(TrackerMessageFactory.CreateResponse(currentStateRequest.RequestId!, currentState, _activeRunId));

        TrackerMessage preparationRequest = Assert.IsType<TrackerMessage>(await reader.ReadAsync().AsTask().WaitAsync(_backgroundRequestTimeout));
        Assert.Equal(TrackerCommands.PrepareRunLookup, preparationRequest.Command);
        Assert.False(TrackerJson.DeserializePayload<RunLookupPreparationRequestPayload>(preparationRequest.Payload).Foreground);
        PokemonObtainabilityResponsePayload completed = new() { BackgroundComplete = true };
        await writer.WriteAsync(TrackerMessageFactory.CreateResponse(preparationRequest.RequestId!, completed, _activeRunId));
    }

    /// <summary>
    /// Verifies the background loop restores active-run readiness when archive activity displaced its local marker.
    /// </summary>
    [Fact]
    public async Task ReadyActiveRunAutomaticallyReconfirmsPreparationAfterArchiveMarkerLoss()
    {
        TrackerConnectionState state = new();
        TrackerConnectionOptions options = new(0, _preparationTestTrackerVersion, false, TimeSpan.FromSeconds(2));
        await using TrackerConnectionService service = new(options, new TrackerDiagnosticsStore(), state, new TrackerRunState(), CreateKnowledgeStore(), CreateAreaDiscoveryStore(), CreateCompletedRunArchive());
        service.Start();

        using TcpClient client = new();
        await client.ConnectAsync(IPAddress.Loopback, service.BoundPort);
        NetworkStream stream = client.GetStream();
        using TrackerMessageReader reader = new(stream, leaveOpen: true);
        await using TrackerMessageWriter writer = new(stream, leaveOpen: true);
        GameHandshakePayload game = new(_preparationTestGameVersion, _preparationTestIronmonVersion, true, false, TrackerTestPaths.GameRoot, _activeRunId, null);
        await writer.WriteAsync(TrackerMessageFactory.CreateEvent(TrackerEvents.GameConnected, 0, game, _activeRunId));

        _ = await reader.ReadAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(2));
        TrackerMessage currentStateRequest = Assert.IsType<TrackerMessage>(await reader.ReadAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(2)));
        GameCurrentStatePayload currentState = new(true, _activeRunId, null, 0, activeRunPreparationReady: true);
        await writer.WriteAsync(TrackerMessageFactory.CreateResponse(currentStateRequest.RequestId!, currentState, _activeRunId));

        TrackerMessage initialPreparation = Assert.IsType<TrackerMessage>(await reader.ReadAsync().AsTask().WaitAsync(_backgroundRequestTimeout));
        Assert.Equal(TrackerCommands.PrepareRunLookup, initialPreparation.Command);
        await writer.WriteAsync(TrackerMessageFactory.CreateResponse(initialPreparation.RequestId!, new PokemonObtainabilityResponsePayload { BackgroundComplete = true }, _activeRunId));
        await WaitForObtainabilityProgressAsync(service.Requests.ObtainabilityProgress, _activeRunId, TrackerObtainabilityProgressStatus.Complete);

        service.Requests.SelectArchiveObtainabilityPrecalculation(_archivedRunId);
        service.Requests.ObtainabilityProgress.Reset();
        service.Requests.ClearArchiveObtainabilityPrecalculation(_archivedRunId);

        TrackerMessage reconfirmation = Assert.IsType<TrackerMessage>(await reader.ReadAsync().AsTask().WaitAsync(_backgroundRequestTimeout));
        Assert.Equal(TrackerCommands.PrepareRunLookup, reconfirmation.Command);
        Assert.Equal(_activeRunId, reconfirmation.RunId);
        await writer.WriteAsync(TrackerMessageFactory.CreateResponse(reconfirmation.RequestId!, new PokemonObtainabilityResponsePayload { BackgroundComplete = true }, _activeRunId));

        TrackerObtainabilityProgressSnapshot restored = await WaitForObtainabilityProgressAsync(service.Requests.ObtainabilityProgress, _activeRunId, TrackerObtainabilityProgressStatus.Complete);
        Assert.Equal(TrackerObtainabilityProgressScope.ActiveRun, restored.Scope);
    }

    /// <summary>
    /// Verifies manual preparation receives the native recipe during an opening battle without diagnostic grants.
    /// </summary>
    /// <returns>The asynchronous connection and native pairing assertions.</returns>
    [Fact]
    public async Task UnreadyActiveRunRemainsIdleOnConnect()
    {
        const string sessionId = "opening-battle-session";
        const string battleId = "opening-battle";
        TrackerConnectionState state = new();
        TrackerConnectionOptions options = new(0, _preparationTestTrackerVersion, false, TimeSpan.FromSeconds(2));
        await using TrackerConnectionService service = new(options, new TrackerDiagnosticsStore(), state, new TrackerRunState(), CreateKnowledgeStore(), CreateAreaDiscoveryStore(), CreateCompletedRunArchive());
        service.Start();

        using TcpClient client = new();
        await client.ConnectAsync(IPAddress.Loopback, service.BoundPort);
        NetworkStream stream = client.GetStream();
        using TrackerMessageReader reader = new(stream, leaveOpen: true);
        await using TrackerMessageWriter writer = new(stream, leaveOpen: true);
        GameHandshakePayload game = new(_preparationTestGameVersion, _preparationTestIronmonVersion, true, true, TrackerTestPaths.GameRoot, _activeRunId, battleId)
        {
            GameplayFusionPairingVersion = GameplayFusionPairingPayload.CurrentVersion,
            SessionId = sessionId
        };
        await writer.WriteAsync(TrackerMessageFactory.CreateEvent(TrackerEvents.GameConnected, 0, game, _activeRunId));

        _ = await reader.ReadAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(2));
        TrackerMessage currentStateRequest = Assert.IsType<TrackerMessage>(await reader.ReadAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(2)));
        GameCurrentStatePayload currentState = new(true, _activeRunId, battleId, 0);
        await writer.WriteAsync(TrackerMessageFactory.CreateResponse(currentStateRequest.RequestId!, currentState, _activeRunId));
        await WaitForSnapshotAsync(state, snapshot => snapshot.CurrentState is not null);
        await Task.Delay(TimeSpan.FromMilliseconds(3_500));

        Assert.False(state.Snapshot.CurrentState?.ActiveRunPreparationReady);
        Assert.Same(TrackerObtainabilityProgressSnapshot.Idle, service.Requests.ObtainabilityProgress.Snapshot);

        Task<PokemonObtainabilityResponsePayload> preparation = service.Requests.AdvanceActiveRunPreparationAsync(foreground: true);
        TrackerMessage preparationRequest = Assert.IsType<TrackerMessage>(await reader.ReadAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(2)));
        Assert.Equal(TrackerCommands.PrepareRunLookup, preparationRequest.Command);
        Assert.Equal(_activeRunId, preparationRequest.RunId);
        Assert.True(TrackerJson.DeserializePayload<RunLookupPreparationRequestPayload>(preparationRequest.Payload).Foreground);
        Assert.Equal(TrackerProtocol.LookupResponseEncodingVersion, preparationRequest.Payload.GetProperty(_lookupResponseEncoding).GetInt32());
        FusionAssignmentRecipePayload recipe = CreateCompatibleFusionAssignmentRecipe();
        GameCurrentStatePayload readyState = new(true, _activeRunId, battleId, 1, fusionAssignments: recipe, activeRunPreparationReady: true);
        await writer.WriteAsync(TrackerMessageFactory.CreateEvent(TrackerEvents.ActiveRunPreparationReady, 1, readyState, _activeRunId));
        await WaitForSnapshotAsync(state, snapshot => snapshot.CurrentState?.ActiveRunPreparationReady == true);
        await writer.WriteAsync(TrackerMessageFactory.CreateResponse(preparationRequest.RequestId!, new PokemonObtainabilityResponsePayload { PlayerFusionPairingReady = false }, _activeRunId));

        TrackerMessage pairingRequest = Assert.IsType<TrackerMessage>(await reader.ReadAsync().AsTask().WaitAsync(_backgroundRequestTimeout));
        Assert.Equal(TrackerCommands.PrepareRunLookup, pairingRequest.Command);
        RunLookupPreparationRequestPayload pairingPayload = TrackerJson.DeserializePayload<RunLookupPreparationRequestPayload>(pairingRequest.Payload);
        Assert.True(pairingPayload.Foreground);
        Assert.Equal(TrackerProtocol.LookupResponseEncodingVersion, pairingRequest.Payload.GetProperty(_lookupResponseEncoding).GetInt32());
        GameplayFusionPairingPayload pairing = Assert.IsType<GameplayFusionPairingPayload>(pairingPayload.PlayerFusionPairing);
        Assert.Equal(sessionId, pairing.SessionId);
        Assert.Equal(recipe.Seed, pairing.Recipe.Seed);
        Assert.NotEmpty(pairing.PackedPairs);
        await writer.WriteAsync(TrackerMessageFactory.CreateResponse(pairingRequest.RequestId!, new PokemonObtainabilityResponsePayload { BackgroundComplete = true }, _activeRunId));
        await preparation;

        Assert.Equal(TrackerObtainabilityProgressStatus.Complete, service.Requests.ObtainabilityProgress.GetActiveRunSnapshot(_activeRunId).Status);
        await Assert.ThrowsAsync<InvalidOperationException>(() => service.Requests.AdvanceDebugPokemonObtainabilityAsync());
    }

    /// <summary>
    /// Verifies that archived and active Debug lookup requests also carry the multipart capability on the wire.
    /// </summary>
    [Fact]
    public void ObtainabilityRequestsAdvertiseMultipartResponses()
    {
        PokemonObtainabilityRequestPayload archived = new() { Recipe = CreateRecipe(_archivedRunId) };
        TrackerMessage archiveRequest = TrackerMessageFactory.CreateRequest("archive-request", TrackerCommands.PokemonObtainability, archived, _archivedRunId);
        TrackerMessage debugRequest = TrackerMessageFactory.CreateRequest("debug-request", TrackerCommands.DebugPokemonObtainability, new DebugPokemonObtainabilityRequestPayload(), _activeRunId);

        Assert.Equal(TrackerProtocol.LookupResponseEncodingVersion, archiveRequest.Payload.GetProperty(_lookupResponseEncoding).GetInt32());
        Assert.Equal(TrackerProtocol.LookupResponseEncodingVersion, debugRequest.Payload.GetProperty(_lookupResponseEncoding).GetInt32());
    }

    /// <summary>
    /// Verifies a deterministic opening-battle error suspends automatic polling while explicit retry and the next run remain usable.
    /// </summary>
    /// <returns>The asynchronous request and progress assertions.</returns>
    [Fact]
    public async Task OversizedForegroundPreparationWaitsForExplicitRetry()
    {
        TrackerConnectionState state = new();
        TrackerConnectionOptions options = new(0, _preparationTestTrackerVersion, false, TimeSpan.FromSeconds(2));
        await using TrackerConnectionService service = new(options, new(), state, new(), CreateKnowledgeStore(), CreateAreaDiscoveryStore(), CreateCompletedRunArchive());
        service.Start();
        using TcpClient client = new();
        await client.ConnectAsync(IPAddress.Loopback, service.BoundPort);
        NetworkStream stream = client.GetStream();
        using TrackerMessageReader reader = new(stream, leaveOpen: true);
        await using TrackerMessageWriter writer = new(stream, leaveOpen: true);
        GameHandshakePayload game = new(_preparationTestGameVersion, _preparationTestIronmonVersion, true, true, TrackerTestPaths.GameRoot, _activeRunId, null);
        await writer.WriteAsync(TrackerMessageFactory.CreateEvent(TrackerEvents.GameConnected, 0, game, _activeRunId));
        _ = await reader.ReadAsync().AsTask().WaitAsync(_backgroundRequestTimeout);
        TrackerMessage recover = Assert.IsType<TrackerMessage>(await reader.ReadAsync().AsTask().WaitAsync(_backgroundRequestTimeout));
        GameCurrentStatePayload unready = new(true, _activeRunId, null, 0);
        await writer.WriteAsync(TrackerMessageFactory.CreateResponse(recover.RequestId!, unready, _activeRunId));
        await WaitForSnapshotAsync(state, snapshot => snapshot.CurrentState is not null);

        Task<PokemonObtainabilityResponsePayload> foreground = service.Requests.AdvanceActiveRunPreparationAsync(foreground: true);
        TrackerMessage first = Assert.IsType<TrackerMessage>(await reader.ReadAsync().AsTask().WaitAsync(_backgroundRequestTimeout));
        GameCurrentStatePayload ready = new(true, _activeRunId, null, 1, activeRunPreparationReady: true);
        await writer.WriteAsync(TrackerMessageFactory.CreateEvent(TrackerEvents.ActiveRunPreparationReady, 1, ready, _activeRunId));
        await WaitForSnapshotAsync(state, snapshot => snapshot.CurrentState?.ActiveRunPreparationReady == true);
        Task<PokemonObtainabilityResponsePayload> queuedBackground = service.Requests.AdvanceActiveRunPreparationAsync();
        TrackerProtocolError error = new(TrackerErrorCodes.ResponseTooLarge, "The tracker response required 2087334 bytes and was not sent.");
        await writer.WriteAsync(TrackerMessageFactory.CreateErrorResponse(first.RequestId!, error, _activeRunId));
        await Assert.ThrowsAsync<TrackerProtocolException>(() => foreground);
        await Assert.ThrowsAsync<InvalidOperationException>(() => queuedBackground);
        Task<TrackerMessage?> next = reader.ReadAsync().AsTask();
        await Task.Delay(TimeSpan.FromMilliseconds(800));
        Assert.False(next.IsCompleted);
        Assert.Equal(error.Message, service.Requests.ObtainabilityProgress.GetActiveRunSnapshot(_activeRunId).Error);

        Task<PokemonObtainabilityResponsePayload> retry = service.Requests.AdvanceActiveRunPreparationAsync(foreground: true);
        TrackerMessage second = Assert.IsType<TrackerMessage>(await next.WaitAsync(_backgroundRequestTimeout));
        Assert.True(TrackerJson.DeserializePayload<RunLookupPreparationRequestPayload>(second.Payload).Foreground);
        await writer.WriteAsync(TrackerMessageFactory.CreateErrorResponse(second.RequestId!, error, _activeRunId));
        await Assert.ThrowsAsync<TrackerProtocolException>(() => retry);

        GameCurrentStatePayload newRun = new(true, _archivedRunId, null, 2, activeRunPreparationReady: true);
        await writer.WriteAsync(TrackerMessageFactory.CreateEvent(TrackerEvents.RunStarted, 2, newRun, _archivedRunId));
        TrackerMessage resumed = Assert.IsType<TrackerMessage>(await reader.ReadAsync().AsTask().WaitAsync(_backgroundRequestTimeout));
        Assert.Equal(_archivedRunId, resumed.RunId);
        Assert.False(TrackerJson.DeserializePayload<RunLookupPreparationRequestPayload>(resumed.Payload).Foreground);
        await writer.WriteAsync(TrackerMessageFactory.CreateResponse(resumed.RequestId!, new PokemonObtainabilityResponsePayload { BackgroundComplete = true }, _archivedRunId));
        await WaitForObtainabilityProgressAsync(service.Requests.ObtainabilityProgress, _archivedRunId, TrackerObtainabilityProgressStatus.Complete);
    }

    /// <summary>
    /// Verifies that ordinary encounter requests reuse unchanged observations and scope large observation lists to the disclosed page.
    /// </summary>
    /// <returns>Completion after the actual area client refreshes the page over the loopback connection.</returns>
    [Fact]
    public async Task EncounterPageRefreshesObservedAbilitiesAndBoundsTheRetry()
    {
        const string area = "area:5";
        const string grass = "grass";
        const string species = "CHINGLING:0";
        const string otherForm = "CHINGLING:1";
        const string partner = "EEVEE:0";
        const string ability = "FRISK";
        const string enemy = "enemy-1";
        TrackerConnectionState state = new();
        TrackerKnowledgeStore knowledge = CreateKnowledgeStore();
        TrackerConnectionOptions options = new(0, _preparationTestTrackerVersion, false, _backgroundRequestTimeout);
        await using TrackerConnectionService service = new(options, new(), state, new(), knowledge, CreateAreaDiscoveryStore(), CreateCompletedRunArchive());
        service.Start();
        using TcpClient client = new();
        await client.ConnectAsync(IPAddress.Loopback, service.BoundPort);
        using TrackerMessageReader reader = new(client.GetStream(), leaveOpen: true);
        await using TrackerMessageWriter writer = new(client.GetStream(), leaveOpen: true);
        GameHandshakePayload game = new(_preparationTestGameVersion, _preparationTestIronmonVersion, true, false, TrackerTestPaths.GameRoot, _activeRunId, null);
        await writer.WriteAsync(TrackerMessageFactory.CreateEvent(TrackerEvents.GameConnected, 0, game, _activeRunId));
        _ = await reader.ReadAsync().AsTask().WaitAsync(_backgroundRequestTimeout);
        TrackerMessage current = Assert.IsType<TrackerMessage>(await reader.ReadAsync().AsTask().WaitAsync(_backgroundRequestTimeout));
        await writer.WriteAsync(TrackerMessageFactory.CreateResponse(current.RequestId!, new GameCurrentStatePayload(true, _activeRunId, null, 0), _activeRunId));
        await WaitForSnapshotAsync(state, snapshot => snapshot.CurrentState?.RunId == _activeRunId);

        AreaLookupDetailResponsePayload page = new()
        {
            AreaId = area, Category = AreaContentCategory.Encounter, Name = "Route 101", EncounterEnvironment = grass,
            Encounters = [new() { EntryId = "encounter:5:0:Land:1", EncounterType = "Land", DetailsRevealed = true, SpeciesId = species }],
            CatchPartners = new Dictionary<string, PokemonRelationSnapshot> { [species] = new() { SpeciesId = partner, SpeciesName = "Eevee", Label = "Combat partner" } }
        };
        AbilitySnapshot frisk = new() { Id = ability, Name = "Frisk", Description = string.Empty };
        knowledge.ObserveEnemyAbility(new() { SpeciesId = species, EnemyId = enemy, Ability = frisk });
        Task<AreaLookupDetailResponsePayload> initial = service.Requests.GetAreaDetailsAsync(area, page.Category, encounterEnvironment: grass);
        var initialEvidence = await AnswerEncounterAbilityRequestAsync(reader, writer, page);
        Assert.Equal([ability], Assert.Single(initialEvidence).Value);
        Assert.Contains(species, initialEvidence.Keys);
        Assert.Same(await initial, await service.Requests.GetAreaDetailsAsync(area, page.Category, encounterEnvironment: grass).WaitAsync(_backgroundRequestTimeout));

        knowledge.ObserveEnemyAbility(new() { SpeciesId = partner, EnemyId = enemy, Ability = frisk });
        knowledge.ObserveEnemyAbility(new() { SpeciesId = otherForm, EnemyId = enemy, Ability = frisk });
        for (int number = 1; number <= 2 * TrackerProtocol.MaximumSearchPageSize; number++)
            knowledge.ObserveEnemyAbility(new() { SpeciesId = $"B1H{number}:0", EnemyId = enemy, Ability = frisk });

        Task<AreaLookupDetailResponsePayload> refreshed = service.Requests.GetAreaDetailsAsync(area, page.Category, encounterEnvironment: grass);
        Assert.Empty(await AnswerEncounterAbilityRequestAsync(reader, writer, page));
        var scoped = await AnswerEncounterAbilityRequestAsync(reader, writer, page);
        Assert.Equal(2, scoped.Count);
        Assert.Equal([ability], scoped[species]);
        Assert.Equal([ability], scoped[partner]);
        Assert.NotSame(await initial, await refreshed);
        Assert.Same(await refreshed, await service.Requests.GetAreaDetailsAsync(area, page.Category, encounterEnvironment: grass).WaitAsync(_backgroundRequestTimeout));
    }

    /// <summary>
    /// Reads and acknowledges one area request and returns the species and ability IDs carried on the wire.
    /// </summary>
    /// <param name="reader">The game's reader on the loopback connection.</param>
    /// <param name="writer">The game's writer on the same connection.</param>
    /// <param name="page">The area page to return to the tracker.</param>
    /// <returns>The encounter observations received by the game.</returns>
    private static async Task<IReadOnlyDictionary<string, string[]>> AnswerEncounterAbilityRequestAsync(TrackerMessageReader reader, TrackerMessageWriter writer, AreaLookupDetailResponsePayload page)
    {
        TrackerMessage request = Assert.IsType<TrackerMessage>(await reader.ReadAsync().AsTask().WaitAsync(_backgroundRequestTimeout));
        Assert.Equal(TrackerCommands.AreaLookupDetail, request.Command);
        Assert.Equal(_activeRunId, request.RunId);
        var detail = TrackerJson.DeserializePayload<AreaLookupDetailRequestPayload>(request.Payload);
        await writer.WriteAsync(TrackerMessageFactory.CreateResponse(request.RequestId!, page, request.RunId));
        return detail.ObservedAbilityIds;
    }

    /// <summary>
    /// Verifies the duplex handshake and current-state recovery request.
    /// </summary>
    [Fact]
    public async Task ServiceCompletesHandshakeAndRecoversCurrentState()
    {
        TrackerConnectionState state = new();
        TrackerDiagnosticsStore diagnostics = new();
        TrackerRunState runState = new();
        TrackerKnowledgeStore knowledge = CreateKnowledgeStore();
        AreaDiscoveryStore areaDiscoveries = CreateAreaDiscoveryStore();
        CompletedRunArchive completedRuns = CreateCompletedRunArchive();
        TrackerConnectionOptions options = new(0, "0.1.0", true, TimeSpan.FromSeconds(2));
        options.AutoSelectStarter = true;
        options.FavoriteSpeciesIds = ["BULBASAUR:0"];
        await using TrackerConnectionService service = new(options, diagnostics, state, runState, knowledge, areaDiscoveries, completedRuns);
        service.Start();

        using TcpClient client = new();
        await client.ConnectAsync(IPAddress.Loopback, service.BoundPort);
        NetworkStream stream = client.GetStream();
        using TrackerMessageReader reader = new(stream, leaveOpen: true);
        await using TrackerMessageWriter writer = new(stream, leaveOpen: true);

        GameHandshakePayload game = new("6.8.0", "0.3.3", true, true, TrackerTestPaths.GameRoot, null, null);
        TrackerMessage gameHandshake = TrackerMessageFactory.CreateEvent("game_connected", 0, game);
        await writer.WriteAsync(gameHandshake);

        TrackerMessage? trackerHandshake = await reader.ReadAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(2));
        TrackerMessage? currentStateRequest = await reader.ReadAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(2));

        Assert.Equal("tracker_connected", trackerHandshake?.Event);
        TrackerHandshakePayload trackerPayload = TrackerJson.DeserializePayload<TrackerHandshakePayload>(trackerHandshake!.Payload);
        Assert.True(trackerPayload.AutoSelectStarter);
        Assert.Equal("BULBASAUR:0", Assert.Single(trackerPayload.FavoriteSpeciesIds));
        Assert.Equal("current_state", currentStateRequest?.Command);
        string requestId = Assert.IsType<string>(currentStateRequest?.RequestId);

        await WaitForSnapshotAsync(state, snapshot => snapshot.Game is not null);
        Task<DebugRunDiagnosticsSnapshot> reconnectDiagnosticsTask = service.Requests.GetDebugRunDiagnosticsAsync();
        TrackerMessage? reconnectDiagnosticsRequest = await reader.ReadAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(2));
        Assert.Equal("debug_run_diagnostics", reconnectDiagnosticsRequest?.Command);
        Assert.Null(reconnectDiagnosticsRequest?.RunId);
        DebugRunDiagnosticsSnapshot reconnectDiagnostics = new()
        {
            Runtime = CreateRuntimeDiagnostics(),
            Configuration = CreateConfiguration(),
            SpeciesGenerator = new SpeciesGeneratorRecipePayload { Version = 1, PoolFingerprint = "species" },
            AbilityGenerator = new AbilityGeneratorRecipePayload { Version = 1, PoolSize = 10, PoolFingerprint = "abilities" },
            PlayerFusionGenerator = new PlayerFusionGeneratorRecipePayload { Version = 3, PoolSize = 10, PoolFingerprint = "fusions" },
            Mappings = new DebugMappingDiagnosticsSnapshot()
        };

        await writer.WriteAsync(TrackerMessageFactory.CreateResponse(reconnectDiagnosticsRequest!.RequestId!, reconnectDiagnostics));
        Assert.Equal("mixed", (await reconnectDiagnosticsTask).Configuration!.WildPolicy);

        Task<DebugRunDiagnosticsSnapshot> rejectedDiagnosticsTask = service.Requests.GetDebugRunDiagnosticsAsync();
        TrackerMessage? rejectedDiagnosticsRequest = await reader.ReadAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(2));
        TrackerProtocolError rejectedError = new("debug_failure", "The debug diagnostic request failed.");
        await writer.WriteAsync(TrackerMessageFactory.CreateErrorResponse(rejectedDiagnosticsRequest!.RequestId!, rejectedError));
        TrackerProtocolException rejectedException = await Assert.ThrowsAsync<TrackerProtocolException>(() => rejectedDiagnosticsTask);
        Assert.Equal(rejectedError.Code, rejectedException.ErrorCode);
        Assert.Equal(rejectedError.Message, rejectedException.Message);
        Assert.Equal($"TrackerProtocolException: {rejectedError.Message}", diagnostics.LastProtocolError);

        Task<DebugPokemonInspectorSnapshot> staleInspectionTask = service.Requests.InspectPokemonAsync(new DebugPokemonInspectionRequestPayload { Target = DebugPokemonTarget.Player });
        TrackerMessage? staleInspectionRequest = await reader.ReadAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(2));
        TrackerProtocolError staleInspectionError = new(TrackerErrorCodes.PokemonNotFound, "The requested Pokemon is not available for inspection.");
        await writer.WriteAsync(TrackerMessageFactory.CreateErrorResponse(staleInspectionRequest!.RequestId!, staleInspectionError));
        TrackerProtocolException staleInspectionException = await Assert.ThrowsAsync<TrackerProtocolException>(() => staleInspectionTask);
        Assert.Equal(TrackerErrorCodes.PokemonNotFound, staleInspectionException.ErrorCode);
        Assert.Equal($"TrackerProtocolException: {staleInspectionError.Message}", diagnostics.LastProtocolError);

        GameCurrentStatePayload currentState = new(true, "run-1", null, 7, fusionAssignments: CreateCompatibleFusionAssignmentRecipe());
        TrackerMessage response = TrackerMessageFactory.CreateResponse(requestId, currentState, "run-1");
        await writer.WriteAsync(response);

        TrackerConnectionSnapshot connected = await WaitForSnapshotAsync(state, snapshot => snapshot.CurrentState is not null);
        Assert.Equal(TrackerConnectionStatus.Connected, connected.Status);
        Assert.Equal("6.8.0", connected.Game?.GameVersion);
        Assert.Equal(7, connected.CurrentState?.Sequence);
        Assert.True(service.DebugAuthorized);
        GameCurrentStatePayload assignmentState = new(true, "run-1", null, 7, fusionAssignments: CreateCompatibleFusionAssignmentRecipe(), activeRunPreparationReady: true);
        service.Requests.PrepareActiveFusionAssignments(assignmentState);
        Assert.Contains(diagnostics.Entries, entry => entry.Direction == TrackerDiagnosticDirection.Incoming && entry.Name == "game_connected");
        Assert.Contains(diagnostics.Entries, entry => entry.Direction == TrackerDiagnosticDirection.Outgoing && entry.Name == "current_state");

        Task<AreaLookupSummaryResponsePayload> areaSummaryTask = service.Requests.GetAreaSummariesAsync(AreaContentCategory.Trainer);
        TrackerMessage? areaSummaryRequest = await reader.ReadAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(2));
        Assert.Equal(TrackerCommands.AreaLookupSummary, areaSummaryRequest?.Command);
        AreaLookupSummaryRequestPayload areaSummaryPayload = TrackerJson.DeserializePayload<AreaLookupSummaryRequestPayload>(areaSummaryRequest!.Payload);
        Assert.Null(areaSummaryPayload.Recipe);
        Assert.Equal(AreaContentCategory.Trainer, areaSummaryPayload.Category);
        AreaLookupSummaryResponsePayload areaSummaryResponse = new()
        {
            Revision = 0,
            Areas =
            [
                new AreaSummaryPayload
                {
                    AreaId = "area:4",
                    Name = "Route 1",
                    MapIds = [4],
                    TrainerTotal = 2,
                    TrainerDefeated = 1
                }
            ]
        };

        await writer.WriteAsync(TrackerMessageFactory.CreateResponse(areaSummaryRequest.RequestId!, areaSummaryResponse, "run-1"));
        AreaLookupSummaryResponsePayload receivedAreaSummary = await areaSummaryTask;
        Assert.Equal("Route 1", Assert.Single(receivedAreaSummary.Areas).Name);
        Assert.Equal(1, Assert.Single(receivedAreaSummary.Areas).TrainerDefeated);
        Assert.Same(receivedAreaSummary, await service.Requests.GetAreaSummariesAsync(AreaContentCategory.Trainer));

        Task<AreaLookupDetailResponsePayload> areaDetailTask = service.Requests.GetAreaDetailsAsync("area:4", AreaContentCategory.Trainer);
        TrackerMessage? areaDetailRequest = await reader.ReadAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(2));
        Assert.Equal(TrackerCommands.AreaLookupDetail, areaDetailRequest?.Command);
        AreaLookupDetailRequestPayload areaDetailPayload = TrackerJson.DeserializePayload<AreaLookupDetailRequestPayload>(areaDetailRequest!.Payload);
        Assert.Equal("area:4", areaDetailPayload.AreaId);
        Assert.Equal(AreaContentCategory.Trainer, areaDetailPayload.Category);
        Assert.Null(areaDetailPayload.Recipe);
        Assert.Equal(0, areaDetailPayload.Offset);
        Assert.Equal(TrackerProtocol.AreaLookupPageSize, areaDetailPayload.Limit);
        AreaLookupDetailResponsePayload areaDetailResponse = new()
        {
            AreaId = "area:4",
            Name = "Route 1",
            Category = AreaContentCategory.Trainer,
            Trainers =
            [
                new AreaTrainerEntryPayload
                {
                    EntryId = "trainer:4:8",
                    MapId = 4,
                    TrainerType = "Youngster",
                    TrainerName = "Ben",
                    PartySize = 2
                }
            ]
        };

        await writer.WriteAsync(TrackerMessageFactory.CreateResponse(areaDetailRequest.RequestId!, areaDetailResponse, "run-1"));
        AreaLookupDetailResponsePayload receivedAreaDetail = await areaDetailTask;
        Assert.Equal("Ben", Assert.Single(receivedAreaDetail.Trainers).TrainerName);
        Assert.Same(receivedAreaDetail, await service.Requests.GetAreaDetailsAsync("area:4", AreaContentCategory.Trainer));

        Task<AreaLookupDetailResponsePayload> encounterPageTask = service.Requests.GetAreaDetailsAsync("area:4", AreaContentCategory.Encounter, cancellationToken: default, encounterEnvironment: "grass", offset: 10);
        TrackerMessage? encounterPageRequest = await reader.ReadAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(2));
        AreaLookupDetailRequestPayload encounterPagePayload = TrackerJson.DeserializePayload<AreaLookupDetailRequestPayload>(encounterPageRequest!.Payload);
        Assert.Equal(AreaContentCategory.Encounter, encounterPagePayload.Category);
        Assert.Equal("grass", encounterPagePayload.EncounterEnvironment);
        Assert.Equal(10, encounterPagePayload.Offset);
        Assert.Equal(TrackerProtocol.AreaLookupPageSize, encounterPagePayload.Limit);
        const string fusionEntry = "encounter_fusion:4:standard_same:0:Land:1:0:Land:2";
        AreaLookupDetailResponsePayload encounterPageResponse = new()
        {
            AreaId = "area:4",
            Name = "Route 1",
            Category = AreaContentCategory.Encounter,
            Offset = 10,
            Limit = TrackerProtocol.AreaLookupPageSize,
            TotalCount = 24,
            EncounterEnvironment = "grass",
            EncounterEnvironments = [new AreaEncounterEnvironmentPayload { Key = "grass" }],
            Encounters =
            [
                new AreaEncounterEntryPayload
                {
                    EntryId = "encounter:4:0:Land:11",
                    MapId = 4,
                    EncounterType = "Land",
                    Slot = 11
                }
            ],
            EncounterFusions = [new() { EntryId = fusionEntry, Origin = "standard_same", Environment = "grass", FirstEncounterType = "Land", SecondEncounterType = "Land", DetailsRevealed = true, SpeciesId = "B1H2:0", MinimumLevel = 3, MaximumLevel = 6 }],
            EncounterBattleSets = new Dictionary<string, AreaEncounterBattleSetsPayload> { [fusionEntry] = new() { Wild = new() { Abilities = [new() { Id = "FRISK", Name = "Frisk", Description = string.Empty }] } } }
        };

        AreaLookupDetailResponsePayload pendingEncounterPage = new()
        {
            AreaId = encounterPageResponse.AreaId,
            Name = encounterPageResponse.Name,
            Category = encounterPageResponse.Category,
            EncounterEnvironment = encounterPageResponse.EncounterEnvironment,
            Offset = encounterPageResponse.Offset,
            Limit = encounterPageResponse.Limit,
            TotalCount = encounterPageResponse.TotalCount,
            Pending = true
        };

        await writer.WriteAsync(TrackerMessageFactory.CreateResponse(encounterPageRequest.RequestId!, pendingEncounterPage, encounterPageRequest.RunId));
        TrackerMessage? encounterPoll = await reader.ReadAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(2));
        Assert.False(encounterPageTask.IsCompleted);
        Assert.Equal(encounterPageRequest.Payload.GetRawText(), encounterPoll!.Payload.GetRawText());
        await writer.WriteAsync(TrackerMessageFactory.CreateResponse(encounterPoll.RequestId!, encounterPageResponse, encounterPoll.RunId));
        AreaLookupDetailResponsePayload receivedEncounterPage = await encounterPageTask;
        Assert.Equal(10, receivedEncounterPage.Offset);
        Assert.Equal(24, receivedEncounterPage.TotalCount);
        Assert.Equal("grass", receivedEncounterPage.EncounterEnvironment);
        Assert.Equal("FRISK", Assert.Single(receivedEncounterPage.EncounterBattleSets[fusionEntry].Wild.Abilities).Id);
        Assert.Same(receivedEncounterPage, await service.Requests.GetAreaDetailsAsync("area:4", AreaContentCategory.Encounter, cancellationToken: default, encounterEnvironment: "grass", offset: 10));

        using CancellationTokenSource encounterCancellation = new();
        Task<AreaLookupDetailResponsePayload> canceledEncounterTask = service.Requests.GetAreaDetailsAsync(encounterPageResponse.AreaId, AreaContentCategory.Encounter, cancellationToken: encounterCancellation.Token, encounterEnvironment: encounterPageResponse.EncounterEnvironment, offset: 20);
        TrackerMessage? canceledEncounterRequest = await reader.ReadAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(2));
        await writer.WriteAsync(TrackerMessageFactory.CreateResponse(canceledEncounterRequest!.RequestId!, pendingEncounterPage, canceledEncounterRequest.RunId));
        TrackerMessage? canceledEncounterPoll = await reader.ReadAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(2));
        encounterCancellation.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => canceledEncounterTask);
        await writer.WriteAsync(TrackerMessageFactory.CreateResponse(canceledEncounterPoll!.RequestId!, pendingEncounterPage, canceledEncounterPoll.RunId));

        Task<AreaLookupDetailResponsePayload> failedEncounterTask = service.Requests.GetAreaDetailsAsync(encounterPageResponse.AreaId, AreaContentCategory.Encounter, encounterEnvironment: encounterPageResponse.EncounterEnvironment, offset: 20);
        TrackerMessage? failedEncounterRequest = await reader.ReadAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(2));
        await writer.WriteAsync(TrackerMessageFactory.CreateResponse(failedEncounterRequest!.RequestId!, pendingEncounterPage, failedEncounterRequest.RunId));
        TrackerMessage? failedEncounterPoll = await reader.ReadAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(2));
        TrackerProtocolError fusionPreparationError = new(_fusionPreparationFailureCode, "Unable to prepare encounter fusions.");
        await writer.WriteAsync(TrackerMessageFactory.CreateErrorResponse(failedEncounterPoll!.RequestId!, fusionPreparationError));
        TrackerProtocolException fusionPreparationException = await Assert.ThrowsAsync<TrackerProtocolException>(() => failedEncounterTask);
        Assert.Equal(_fusionPreparationFailureCode, fusionPreparationException.ErrorCode);

        AreaDiscoveryPackagePayload discovery = new()
        {
            PackageId = "discovery-1",
            AreaId = "area:4",
            Category = AreaContentCategory.Trainer,
            EntryKeys = ["trainer:4:8"]
        };

        await writer.WriteAsync(TrackerMessageFactory.CreateEvent(TrackerEvents.AreaDiscovery, 1, discovery, "run-1"));
        TrackerMessage? acknowledgment = await reader.ReadAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(2));
        Assert.Equal(TrackerEvents.AreaDiscoveryAcknowledged, acknowledgment?.Event);
        Assert.Equal("discovery-1", TrackerJson.DeserializePayload<AreaDiscoveryAcknowledgmentPayload>(acknowledgment!.Payload).PackageId);
        Assert.Equal("trainer:4:8", Assert.Single(areaDiscoveries.GetKeys("run-1", "area:4", AreaContentCategory.Trainer)));

        await writer.WriteAsync(TrackerMessageFactory.CreateEvent(TrackerEvents.AreaDiscovery, 2, discovery, "run-1"));
        TrackerMessage? duplicateAcknowledgment = await reader.ReadAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(2));
        Assert.Equal(TrackerEvents.AreaDiscoveryAcknowledged, duplicateAcknowledgment?.Event);
        Assert.Equal("discovery-1", TrackerJson.DeserializePayload<AreaDiscoveryAcknowledgmentPayload>(duplicateAcknowledgment!.Payload).PackageId);
        Assert.Equal(1, areaDiscoveries.GetRevision("run-1"));

        Task<AreaLookupSummaryResponsePayload> refreshedAreaSummaryTask = service.Requests.GetAreaSummariesAsync(AreaContentCategory.Trainer);
        TrackerMessage? refreshedAreaSummaryRequest = await reader.ReadAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(2));
        Assert.Equal(TrackerCommands.AreaLookupSummary, refreshedAreaSummaryRequest?.Command);
        AreaLookupSummaryResponsePayload refreshedAreaSummaryResponse = new()
        {
            Revision = 1,
            Areas =
            [
                new AreaSummaryPayload
                {
                    AreaId = "area:4",
                    Name = "Route 1",
                    MapIds = [4],
                    TrainerTotal = 2,
                    TrainerDefeated = 2
                }
            ]
        };

        await writer.WriteAsync(TrackerMessageFactory.CreateResponse(refreshedAreaSummaryRequest!.RequestId!, refreshedAreaSummaryResponse, "run-1"));
        Assert.Equal(2, Assert.Single((await refreshedAreaSummaryTask).Areas).TrainerDefeated);

        TrackerSettingsPayload changedSettings = new() { AutoSelectStarter = false, FavoriteSpeciesIds = ["SQUIRTLE:0"] };
        Task<TrackerSettingsPayload> settingsTask = service.Requests.UpdateSettingsAsync(changedSettings);
        TrackerMessage? settingsRequest = await reader.ReadAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(2));
        Assert.Equal(TrackerCommands.UpdateSettings, settingsRequest?.Command);
        TrackerSettingsPayload requestedSettings = TrackerJson.DeserializePayload<TrackerSettingsPayload>(settingsRequest!.Payload);
        Assert.False(requestedSettings.AutoSelectStarter);
        Assert.Equal("SQUIRTLE:0", Assert.Single(requestedSettings.FavoriteSpeciesIds));
        await writer.WriteAsync(TrackerMessageFactory.CreateResponse(settingsRequest.RequestId!, requestedSettings, "run-1"));
        Assert.False((await settingsTask).AutoSelectStarter);
        Assert.False(options.AutoSelectStarter);
        Assert.Equal("SQUIRTLE:0", Assert.Single(options.FavoriteSpeciesIds));

        Task<ResetRunResponsePayload> resetTask = service.Requests.ResetRunAsync();
        TrackerMessage? resetRequest = await reader.ReadAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(2));
        Assert.Equal(TrackerCommands.ResetRun, resetRequest?.Command);
        await writer.WriteAsync(TrackerMessageFactory.CreateResponse(resetRequest!.RequestId!, new ResetRunResponsePayload { Accepted = true }, "run-1"));
        Assert.True((await resetTask).Accepted);

        Task<SeededRunExportPayload> exportTask = service.Requests.ExportSeededRunAsync();
        TrackerMessage? exportRequest = await reader.ReadAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(2));
        Assert.Equal(TrackerCommands.ExportSeededRun, exportRequest?.Command);
        await writer.WriteAsync(TrackerMessageFactory.CreateResponse(exportRequest!.RequestId!, CreateRecipe("run-1"), "run-1"));
        SeededRunExportPayload exportedRun = await exportTask;
        Assert.Equal(12345, exportedRun.Seed);
        Assert.Equal("species", exportedRun.SpeciesGenerator.PoolFingerprint);

        SeededRunImportRequestPayload importPayload = new()
        {
            TokenId = "seed-token-42",
            Seed = 42,
            GameVersion = "6.8.0",
            IronmonVersion = "0.7.7",
            DataMode = "classic",
            Configuration = new RunConfigurationPayload
            {
                SchemaVersion = 1,
                WildPolicy = "mixed",
                TrainerPolicy = "normal_only",
                UnfusionSetting = "player_choice",
                AutomaticReset = false
            },
            CompatibilityFingerprint = new string('a', 64)
        };

        Task<SeededRunImportStatusPayload> importTask = service.Requests.ImportSeededRunAsync(importPayload);
        TrackerMessage? importRequest = await reader.ReadAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(2));
        Assert.Equal(TrackerCommands.ImportSeededRun, importRequest?.Command);
        Assert.Equal(importPayload.TokenId, TrackerJson.DeserializePayload<SeededRunImportRequestPayload>(importRequest!.Payload).TokenId);
        SeededRunImportStatusPayload acceptedImport = new()
        {
            TokenId = importPayload.TokenId,
            Status = SeededRunImportStatus.Accepted,
            Message = "Accepted."
        };

        await writer.WriteAsync(TrackerMessageFactory.CreateResponse(importRequest.RequestId!, acceptedImport, "run-1"));
        Assert.Equal(SeededRunImportStatus.Accepted, (await importTask).Status);

        TaskCompletionSource<SeededRunImportStatusPayload> importStatusSource = new(TaskCreationOptions.RunContinuationsAsynchronously);
        service.Requests.SeededRunImportStatusChanged += status => importStatusSource.TrySetResult(status);
        SeededRunImportStatusPayload queuedImport = new()
        {
            TokenId = importPayload.TokenId,
            Status = SeededRunImportStatus.Queued,
            Message = "Queued."
        };

        await writer.WriteAsync(TrackerMessageFactory.CreateEvent(TrackerEvents.SeededRunImportStatus, 3, queuedImport, "run-1"));
        SeededRunImportStatusPayload publishedImport = await importStatusSource.Task.WaitAsync(TimeSpan.FromSeconds(2));
        Assert.Equal(importPayload.TokenId, publishedImport.TokenId);
        Assert.Equal(SeededRunImportStatus.Queued, publishedImport.Status);

        Task<PokemonSearchResponsePayload> favoriteSearchTask = service.Requests.SearchFavoritePokemonAsync("squirt");
        TrackerMessage? favoriteSearchRequest = await reader.ReadAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(2));
        Assert.Equal(TrackerCommands.FavoritePokemonSearch, favoriteSearchRequest?.Command);
        DebugPokemonSearchRequestPayload favoriteSearchPayload = TrackerJson.DeserializePayload<DebugPokemonSearchRequestPayload>(favoriteSearchRequest!.Payload);
        Assert.True(favoriteSearchPayload.NormalOnly);
        PokemonSearchResponsePayload favoriteSearchResponse = new()
        {
            Matches = [new PokemonSearchMatch { SpeciesId = "SQUIRTLE:0", SpeciesName = "Squirtle" }],
            Total = 1
        };

        await writer.WriteAsync(TrackerMessageFactory.CreateResponse(favoriteSearchRequest.RequestId!, favoriteSearchResponse, "run-1"));
        Assert.Equal("SQUIRTLE:0", Assert.Single((await favoriteSearchTask).Matches).SpeciesId);

        CompletedRunRecipePayload recipe = CreateRecipe("run-1");
        Task<AreaLookupSummaryResponsePayload> archivedAreaSummaryTask = service.Requests.GetAreaSummariesAsync(AreaContentCategory.Trainer, recipe);
        TrackerMessage? archivedAreaSummaryRequest = await reader.ReadAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(2));
        Assert.Equal(TrackerCommands.AreaLookupSummary, archivedAreaSummaryRequest?.Command);
        AreaLookupSummaryRequestPayload archivedAreaSummaryPayload = TrackerJson.DeserializePayload<AreaLookupSummaryRequestPayload>(archivedAreaSummaryRequest!.Payload);
        Assert.Equal("run-1", archivedAreaSummaryPayload.Recipe?.RunId);
        AreaLookupSummaryResponsePayload archivedAreaSummaryResponse = new()
        {
            Revision = 1,
            Areas =
            [
                new AreaSummaryPayload
                {
                    AreaId = "area:4",
                    Name = "Archived Route 1",
                    MapIds = [4],
                    TrainerTotal = 2,
                    TrainerDefeated = 1
                }
            ]
        };

        await writer.WriteAsync(TrackerMessageFactory.CreateResponse(archivedAreaSummaryRequest.RequestId!, archivedAreaSummaryResponse, "run-1"));
        Assert.Equal("Archived Route 1", Assert.Single((await archivedAreaSummaryTask).Areas).Name);
        Assert.Equal(2, Assert.Single((await service.Requests.GetAreaSummariesAsync(AreaContentCategory.Trainer)).Areas).TrainerDefeated);

        Task<AreaLookupDetailResponsePayload> activeRevisionDetailTask = service.Requests.GetAreaDetailsAsync("area:4", AreaContentCategory.Trainer);
        TrackerMessage? activeRevisionDetailRequest = await reader.ReadAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(2));
        AreaLookupDetailResponsePayload activeRevisionDetailResponse = new()
        {
            AreaId = "area:4",
            Name = "Active Route 1",
            Category = AreaContentCategory.Trainer,
            Revision = 1,
            Trainers =
            [
                new AreaTrainerEntryPayload
                {
                    EntryId = "trainer:4:8",
                    MapId = 4,
                    TrainerType = "Youngster",
                    TrainerName = "Active Ben",
                    PartySize = 2
                }
            ]
        };

        await writer.WriteAsync(TrackerMessageFactory.CreateResponse(activeRevisionDetailRequest!.RequestId!, activeRevisionDetailResponse, "run-1"));
        Assert.Equal("Active Ben", Assert.Single((await activeRevisionDetailTask).Trainers).TrainerName);

        Task<AreaLookupDetailResponsePayload> archivedAreaDetailTask = service.Requests.GetAreaDetailsAsync("area:4", AreaContentCategory.Trainer, recipe);
        TrackerMessage? archivedAreaDetailRequest = await reader.ReadAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(2));
        AreaLookupDetailResponsePayload archivedAreaDetailResponse = new()
        {
            AreaId = "area:4",
            Name = "Archived Route 1",
            Category = AreaContentCategory.Trainer,
            Revision = 1,
            Trainers =
            [
                new AreaTrainerEntryPayload
                {
                    EntryId = "trainer:4:8",
                    MapId = 4,
                    TrainerType = "Youngster",
                    TrainerName = "Archived Ben",
                    PartySize = 2
                }
            ]
        };

        await writer.WriteAsync(TrackerMessageFactory.CreateResponse(archivedAreaDetailRequest!.RequestId!, archivedAreaDetailResponse, "run-1"));
        Assert.Equal("Archived Ben", Assert.Single((await archivedAreaDetailTask).Trainers).TrainerName);
        Assert.Equal("Active Ben", Assert.Single((await service.Requests.GetAreaDetailsAsync("area:4", AreaContentCategory.Trainer)).Trainers).TrainerName);

        RunCompletedEventPayload completion = new() { Recipe = recipe };
        TrackerMessage runCompleted = TrackerMessageFactory.CreateEvent("run_completed", 1, completion, "run-1");
        await writer.WriteAsync(runCompleted);
        await WaitForRecipeAsync(completedRuns, "run-1");
        Assert.Equal("run-1", Assert.Single(completedRuns.Recipes).RunId);

        Task<PokemonSearchResponsePayload> searchTask = service.Requests.SearchPokemonAsync(recipe, "char");
        TrackerMessage? searchRequest = await reader.ReadAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(2));
        Assert.Equal("pokemon_search", searchRequest?.Command);
        PokemonSearchRequestPayload searchPayload = TrackerJson.DeserializePayload<PokemonSearchRequestPayload>(searchRequest!.Payload);
        Assert.Equal("char", searchPayload.Query);
        Assert.Equal(0, searchPayload.Offset);
        Assert.Equal(20, searchPayload.Limit);
        Assert.False(searchPayload.NormalOnly);
        PokemonSearchResponsePayload searchResponse = new()
        {
            Matches = [new PokemonSearchMatch { SpeciesId = "CHARMANDER:0", SpeciesName = "Charmander" }],
            Total = 1
        };

        await writer.WriteAsync(TrackerMessageFactory.CreateResponse(searchRequest.RequestId!, searchResponse, "run-1"));
        PokemonSearchResponsePayload receivedSearch = await searchTask;
        Assert.Equal("CHARMANDER:0", Assert.Single(receivedSearch.Matches).SpeciesId);
        Assert.Same(receivedSearch, await service.Requests.SearchPokemonAsync(recipe, "char"));

        Task<PokemonLookupSnapshot> lookupTask = service.Requests.LookupPokemonAsync(recipe, "CHARMANDER:0");
        TrackerMessage? lookupRequest = await reader.ReadAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(2));
        Assert.Equal("pokemon_lookup", lookupRequest?.Command);
        PokemonLookupRequestPayload lookupPayload = TrackerJson.DeserializePayload<PokemonLookupRequestPayload>(lookupRequest!.Payload);
        Assert.Equal("CHARMANDER:0", lookupPayload.SpeciesId);
        Assert.Equal(100, lookupPayload.Level);
        Assert.True(lookupPayload.DeferOccurrences);
        Assert.Equal(PokemonLookupSection.Overview, lookupPayload.Section);
        PokemonLookupSnapshot lookupResponse = new()
        {
            Identity = new PokemonLookupIdentitySnapshot
            {
                SpeciesId = "CHARMANDER:0",
                SpeciesName = "Charmander",
                Types = ["FIRE"],
                Obtainability = new PokemonObtainabilitySnapshot
                {
                    Status = PokemonObtainabilityStatus.Obtainable
                }
            },
            Overview = new PokemonLookupOverviewSnapshot
            {
                WildOccurrences = new WildOccurrenceSearchResponsePayload
                {
                    Matches =
                    [
                        new WildPokemonOccurrenceSnapshot
                        {
                            MapId = 4,
                            RouteName = "Route 1",
                            Mode = "Classic",
                            EncounterType = "Land",
                            Slot = 2,
                            MinimumLevel = 4,
                            MaximumLevel = 6,
                            SourceSpeciesId = "RATTATA:0",
                            SourceSpeciesName = "Rattata",
                            ChancePercent = 20m
                        }
                    ],
                    Total = 1
                },
                TrainerOccurrences = new TrainerOccurrenceSearchResponsePayload
                {
                    Matches =
                    [
                        new TrainerPokemonOccurrenceSnapshot
                        {
                            TrainerId = "YOUNGSTER_BEN_0",
                            TrainerName = "Ben",
                            TrainerType = "Youngster",
                            Slot = 1,
                            Level = 7,
                            MapId = 4,
                            RouteName = "Route 1",
                            SourceSpeciesId = "PIDGEY:0",
                            SourceSpeciesName = "Pidgey"
                        }
                    ],
                    Total = 1
                }
            },
            Stats = new PokemonLookupStatsSnapshot
            {
                Generated = new BaseStatsSnapshot { Hp = 39, Attack = 52, Defense = 43, SpecialAttack = 60, SpecialDefense = 50, Speed = 65 },
                GeneratedTotal = 309
            },
            Abilities = new PokemonLookupAbilitiesSnapshot
            {
                Slots =
                [
                    new DebugAbilitySlotSnapshot
                    {
                        Group = DebugAbilitySlotGroup.Generated,
                        Kind = DebugAbilitySlotKind.Normal,
                        Index = 0,
                        AbilityId = "BLAZE",
                        AbilityName = "Blaze",
                        OriginalAbilityId = "BLAZE",
                        OriginalAbilityName = "Blaze",
                        Eligibility = DebugAbilityEligibility.Universal
                    }
                ],
                Generator = new GeneratorDiagnosticsSnapshot
                {
                    Enabled = true,
                    Entries =
                    [
                        new GeneratorDiagnosticEntrySnapshot { Key = "schema", Value = "3" },
                        new GeneratorDiagnosticEntrySnapshot { Key = "pool_fingerprint", Value = "abilities" }
                    ]
                }
            },
            Evolutions = new PokemonLookupEvolutionsSnapshot
            {
                CurrentStageLevel = 1,
                NativeTargets =
                [
                    new PokemonRelationSnapshot { SpeciesId = "CHARMELEON:0", SpeciesName = "Charmeleon", Label = "Level 16" }
                ],
                GeneratedTargets =
                [
                    new EvolutionTargetSnapshot
                    {
                        SpeciesId = "PYUKUMUKU:0",
                        SpeciesName = "Pyukumuku",
                        SpritePath = "Graphics/Battlers/pyukumuku.png",
                        BaseStatTotal = 410,
                        StageLevel = 2,
                        ComponentSide = EvolutionCandidateSide.Head,
                        EffectiveMethods = ["Level 25", "Moon Stone"]
                    }
                ],
                GeneratedPredecessors = []
            }
        };

        await writer.WriteAsync(TrackerMessageFactory.CreateResponse(lookupRequest.RequestId!, lookupResponse, "run-1"));
        PokemonLookupSnapshot receivedLookup = await lookupTask;
        Assert.Equal(309, receivedLookup.Stats!.GeneratedTotal);
        DebugAbilitySlotSnapshot receivedAbilitySlot = Assert.Single(receivedLookup.Abilities!.Slots);
        Assert.Equal(DebugAbilitySlotGroup.Generated, receivedAbilitySlot.Group);
        Assert.Equal("BLAZE", receivedAbilitySlot.AbilityId);
        Assert.Equal(DebugAbilityEligibility.Universal, receivedAbilitySlot.Eligibility);
        Assert.Equal("3", receivedLookup.Abilities.Generator.Entries[0].Value);
        Assert.Equal("abilities", receivedLookup.Abilities.Generator.Entries[1].Value);
        WildPokemonOccurrenceSnapshot receivedWild = Assert.Single(receivedLookup.Overview!.WildOccurrences.Matches);
        Assert.Equal("Route 1", receivedWild.RouteName);
        Assert.Equal(4, receivedWild.MinimumLevel);
        Assert.Equal(6, receivedWild.MaximumLevel);
        TrainerPokemonOccurrenceSnapshot receivedTrainer = Assert.Single(receivedLookup.Overview.TrainerOccurrences.Matches);
        Assert.Equal("Ben", receivedTrainer.TrainerName);
        Assert.Equal(7, receivedTrainer.Level);
        Assert.Equal("Route 1", receivedTrainer.RouteName);
        EvolutionTargetSnapshot receivedTarget = Assert.Single(receivedLookup.Evolutions!.GeneratedTargets);
        Assert.Equal(1, receivedLookup.Evolutions.CurrentStageLevel);
        Assert.Equal("PYUKUMUKU:0", receivedTarget.SpeciesId);
        Assert.Equal(410, receivedTarget.BaseStatTotal);
        Assert.Equal(2, receivedTarget.StageLevel);
        Assert.Equal(EvolutionCandidateSide.Head, receivedTarget.ComponentSide);
        Assert.Equal(["Level 25", "Moon Stone"], receivedTarget.EffectiveMethods);
        Assert.Empty(receivedLookup.Evolutions.GeneratedPredecessors);
        Assert.Same(receivedLookup, await service.Requests.LookupPokemonAsync(recipe, "CHARMANDER:0"));

        Task<EvolutionCandidateSearchResponsePayload> candidateTask = service.Requests.SearchEvolutionCandidatesAsync(recipe, "CHARMANDER:0", EvolutionCandidateSide.Normal, "saur");
        TrackerMessage? candidateRequest = await reader.ReadAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(2));
        Assert.Equal("evolution_candidate_search", candidateRequest?.Command);
        EvolutionCandidateSearchRequestPayload candidatePayload = TrackerJson.DeserializePayload<EvolutionCandidateSearchRequestPayload>(candidateRequest!.Payload);
        Assert.Equal("CHARMANDER:0", candidatePayload.SpeciesId);
        Assert.Equal(EvolutionCandidateSide.Normal, candidatePayload.Side);
        Assert.Equal("saur", candidatePayload.Query);
        Assert.Equal(TrackerProtocol.EvolutionCandidatePageSize, candidatePayload.Limit);
        EvolutionCandidateSearchResponsePayload candidateResponse = new()
        {
            Matches = [new EvolutionCandidateSnapshot { SpeciesId = "BULBASAUR:0", SpeciesName = "Bulbasaur", BaseStatTotal = 318 }],
            Total = 1
        };

        await writer.WriteAsync(TrackerMessageFactory.CreateResponse(candidateRequest.RequestId!, candidateResponse, "run-1"));
        EvolutionCandidateSearchResponsePayload receivedCandidates = await candidateTask;
        Assert.Equal("BULBASAUR:0", Assert.Single(receivedCandidates.Matches).SpeciesId);
        Assert.Same(receivedCandidates, await service.Requests.SearchEvolutionCandidatesAsync(recipe, "CHARMANDER:0", EvolutionCandidateSide.Normal, "saur"));

        Task<EvolutionPredecessorSearchResponsePayload> predecessorTask = service.Requests.SearchEvolutionPredecessorsAsync(recipe, "CHARMANDER:0");
        TrackerMessage? predecessorRequest = await reader.ReadAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(2));
        Assert.Equal(TrackerCommands.EvolutionPredecessorSearch, predecessorRequest?.Command);
        EvolutionPredecessorSearchRequestPayload predecessorPayload = TrackerJson.DeserializePayload<EvolutionPredecessorSearchRequestPayload>(predecessorRequest!.Payload);
        Assert.Equal("CHARMANDER:0", predecessorPayload.SpeciesId);
        Assert.Equal(0, predecessorPayload.Offset);
        Assert.Equal(TrackerProtocol.EvolutionPredecessorPageSize, predecessorPayload.Limit);
        EvolutionPredecessorSearchResponsePayload predecessorResponse = new()
        {
            Matches = [new EvolutionTargetSnapshot { SpeciesId = "CYNDAQUIL:0", SpeciesName = "Cyndaquil", BaseStatTotal = 309, StageLevel = 1, ComponentSide = EvolutionCandidateSide.Body, EffectiveMethods = ["Level 16"] }],
            Offset = 0,
            Limit = TrackerProtocol.EvolutionPredecessorPageSize,
            Continuation = EvolutionPredecessorContinuation.Unknown,
            NextOffset = TrackerProtocol.EvolutionPredecessorPageSize
        };

        await writer.WriteAsync(TrackerMessageFactory.CreateResponse(predecessorRequest.RequestId!, predecessorResponse, "run-1"));
        EvolutionPredecessorSearchResponsePayload receivedPredecessors = await predecessorTask;
        Assert.Equal(EvolutionPredecessorContinuation.Unknown, receivedPredecessors.Continuation);
        EvolutionTargetSnapshot receivedPredecessor = Assert.Single(receivedPredecessors.Matches);
        Assert.Equal("CYNDAQUIL:0", receivedPredecessor.SpeciesId);
        Assert.Equal(1, receivedPredecessor.StageLevel);
        Assert.Equal(EvolutionCandidateSide.Body, receivedPredecessor.ComponentSide);
        Assert.Same(receivedPredecessors, await service.Requests.SearchEvolutionPredecessorsAsync(recipe, "CHARMANDER:0"));

        Task<FusionMaterialSearchResponsePayload> materialTask = service.Requests.SearchFusionMaterialsAsync(recipe, "B445H175:0", 50);
        TrackerMessage? materialRequest = await reader.ReadAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(2));
        Assert.Equal("fusion_material_search", materialRequest?.Command);
        FusionMaterialSearchRequestPayload materialPayload = TrackerJson.DeserializePayload<FusionMaterialSearchRequestPayload>(materialRequest!.Payload);
        Assert.Equal("B445H175:0", materialPayload.SpeciesId);
        Assert.Equal(50, materialPayload.Offset);
        Assert.Equal(10, materialPayload.Limit);
        FusionMaterialSearchResponsePayload materialResponse = new()
        {
            Matches =
            [
                new FusionMaterialPairSnapshot
                {
                    Body = new PokemonRelationSnapshot { SpeciesId = "MUDKIP:0", SpeciesName = "Mudkip", Label = "Body material" },
                    Head = new PokemonRelationSnapshot { SpeciesId = "TOGEPI:0", SpeciesName = "Togepi", Label = "Head material" }
                }
            ],
            Total = 5_000
        };

        await writer.WriteAsync(TrackerMessageFactory.CreateResponse(materialRequest.RequestId!, materialResponse, "run-1"));
        FusionMaterialSearchResponsePayload receivedMaterials = await materialTask;
        Assert.Equal(5_000, receivedMaterials.Total);
        Assert.Equal("MUDKIP:0", Assert.Single(receivedMaterials.Matches).Body.SpeciesId);
        Assert.Same(receivedMaterials, await service.Requests.SearchFusionMaterialsAsync(recipe, "B445H175:0", 50));

        Task<WildOccurrenceSearchResponsePayload> wildOccurrenceTask = service.Requests.SearchWildOccurrencesAsync(recipe, "B310H310:0", 50);
        TrackerMessage? wildOccurrenceRequest = await reader.ReadAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(2));
        Assert.Equal("wild_occurrence_search", wildOccurrenceRequest?.Command);
        WildOccurrenceSearchRequestPayload wildOccurrencePayload = TrackerJson.DeserializePayload<WildOccurrenceSearchRequestPayload>(wildOccurrenceRequest!.Payload);
        Assert.Equal(50, wildOccurrencePayload.Offset);
        Assert.Equal(TrackerProtocol.OccurrencePageSize, wildOccurrencePayload.Limit);
        await writer.WriteAsync(TrackerMessageFactory.CreateResponse(wildOccurrenceRequest.RequestId!, new WildOccurrenceSearchResponsePayload { Pending = true }, "run-1"));
        wildOccurrenceRequest = await reader.ReadAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(2));
        Assert.NotNull(wildOccurrenceRequest);
        Assert.Equal("wild_occurrence_search", wildOccurrenceRequest?.Command);
        Assert.False(wildOccurrenceTask.IsCompleted);
        WildOccurrenceSearchResponsePayload wildOccurrenceResponse = new() { Matches = lookupResponse.Overview!.WildOccurrences.Matches, Total = 12_000 };
        await writer.WriteAsync(TrackerMessageFactory.CreateResponse(wildOccurrenceRequest!.RequestId!, wildOccurrenceResponse, "run-1"));
        Assert.Equal(12_000, (await wildOccurrenceTask).Total);

        Task<TrainerOccurrenceSearchResponsePayload> trainerOccurrenceTask = service.Requests.SearchTrainerOccurrencesAsync(recipe, "B310H310:0", 100);
        TrackerMessage? trainerOccurrenceRequest = await reader.ReadAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(2));
        Assert.Equal("trainer_occurrence_search", trainerOccurrenceRequest?.Command);
        TrainerOccurrenceSearchRequestPayload trainerOccurrencePayload = TrackerJson.DeserializePayload<TrainerOccurrenceSearchRequestPayload>(trainerOccurrenceRequest!.Payload);
        Assert.Equal(100, trainerOccurrencePayload.Offset);
        Assert.Equal(TrackerProtocol.OccurrencePageSize, trainerOccurrencePayload.Limit);
        TrainerOccurrenceSearchResponsePayload trainerOccurrenceResponse = new() { Matches = lookupResponse.Overview.TrainerOccurrences.Matches, Total = 2_000 };
        await writer.WriteAsync(TrackerMessageFactory.CreateResponse(trainerOccurrenceRequest.RequestId!, trainerOccurrenceResponse, "run-1"));
        Assert.Equal(2_000, (await trainerOccurrenceTask).Total);

        Task<FusionPreviewResponsePayload> fusionTask = service.Requests.PreviewFusionAsync(recipe, "CHARMANDER:0", "ALTARIA:0");
        TrackerMessage? fusionRequest = await reader.ReadAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(2));
        Assert.Equal("fusion_preview", fusionRequest?.Command);
        FusionPreviewRequestPayload fusionPayload = TrackerJson.DeserializePayload<FusionPreviewRequestPayload>(fusionRequest!.Payload);
        Assert.Equal("CHARMANDER:0", fusionPayload.FirstSpeciesId);
        Assert.Equal("ALTARIA:0", fusionPayload.SecondSpeciesId);
        PokemonRelationSnapshot body = new() { SpeciesId = "CHARMANDER:0", SpeciesName = "Charmander", Label = "Body material" };
        PokemonRelationSnapshot head = new() { SpeciesId = "ALTARIA:0", SpeciesName = "Altaria", Label = "Head material" };
        PokemonRelationSnapshot result = new() { SpeciesId = "B6H334:0", SpeciesName = "Charia", Label = "Ironmon result" };
        FusionPreviewResponsePayload fusionResponse = new() { Outcomes = [new FusionOutcomeSnapshot { Body = body, Head = head, Result = result }] };
        await writer.WriteAsync(TrackerMessageFactory.CreateResponse(fusionRequest.RequestId!, fusionResponse, "run-1"));
        FusionPreviewResponsePayload receivedFusion = await fusionTask;
        Assert.Equal("B6H334:0", Assert.Single(receivedFusion.Outcomes).Result.SpeciesId);
        Assert.Same(receivedFusion, await service.Requests.PreviewFusionAsync(recipe, "CHARMANDER:0", "ALTARIA:0"));

        DebugPokemonInspectionRequestPayload inspectPayload = new() { Target = DebugPokemonTarget.Player };
        Task<DebugPokemonInspectorSnapshot> inspectTask = service.Requests.InspectPokemonAsync(inspectPayload);
        TrackerMessage? inspectRequest = await reader.ReadAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(2));
        Assert.Equal("debug_inspect_pokemon", inspectRequest?.Command);
        DebugPokemonInspectionRequestPayload receivedInspectPayload = TrackerJson.DeserializePayload<DebugPokemonInspectionRequestPayload>(inspectRequest!.Payload);
        Assert.Equal(DebugPokemonTarget.Player, receivedInspectPayload.Target);
        Assert.Equal(PokemonLookupSection.Overview, receivedInspectPayload.Section);
        DebugPokemonInspectorSnapshot inspectResponse = new()
        {
            Identity = new DebugPokemonIdentitySnapshot
            {
                PokemonId = "1234",
                Nickname = "Charmander",
                SpeciesId = "CHARMANDER:0",
                SpeciesName = "Charmander",
                Level = 5,
                Gender = "male",
                ActiveAbilitySlot = "Normal 0",
                ActiveAbilityId = "BLAZE",
                ActiveAbilityName = "Blaze"
            }
        };

        await writer.WriteAsync(TrackerMessageFactory.CreateResponse(inspectRequest.RequestId!, inspectResponse, "run-1"));
        Assert.Equal("BLAZE", (await inspectTask).Identity.ActiveAbilityId);

        Task<DebugRunDiagnosticsSnapshot> diagnosticsTask = service.Requests.GetDebugRunDiagnosticsAsync();
        TrackerMessage? diagnosticsRequest = await reader.ReadAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(2));
        Assert.Equal("debug_run_diagnostics", diagnosticsRequest?.Command);
        DebugRunDiagnosticsSnapshot diagnosticsResponse = new()
        {
            Runtime = CreateRuntimeDiagnostics(),
            Configuration = CreateConfiguration(),
            SpeciesGenerator = new SpeciesGeneratorRecipePayload { Version = 1, PoolFingerprint = "species" },
            AbilityGenerator = new AbilityGeneratorRecipePayload { Version = 1, PoolSize = 10, PoolFingerprint = "abilities" },
            PlayerFusionGenerator = new PlayerFusionGeneratorRecipePayload { Version = 3, PoolSize = 10, PoolFingerprint = "fusions" },
            Mappings = new DebugMappingDiagnosticsSnapshot()
        };

        await writer.WriteAsync(TrackerMessageFactory.CreateResponse(diagnosticsRequest!.RequestId!, diagnosticsResponse, "run-1"));
        Assert.Equal("mixed", (await diagnosticsTask).Configuration!.WildPolicy);

        Task<PokemonSearchResponsePayload> debugSearchTask = service.Requests.SearchDebugPokemonAsync("char");
        TrackerMessage? debugSearchRequest = await reader.ReadAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(2));
        Assert.Equal("debug_pokemon_search", debugSearchRequest?.Command);
        DebugPokemonSearchRequestPayload debugSearchPayload = TrackerJson.DeserializePayload<DebugPokemonSearchRequestPayload>(debugSearchRequest!.Payload);
        Assert.Equal("char", debugSearchPayload.Query);
        await writer.WriteAsync(TrackerMessageFactory.CreateResponse(debugSearchRequest.RequestId!, searchResponse, "run-1"));
        Assert.Equal("CHARMANDER:0", Assert.Single((await debugSearchTask).Matches).SpeciesId);

        Task<PokemonLookupSnapshot> debugLookupTask = service.Requests.LookupDebugPokemonAsync("CHARMANDER:0");
        TrackerMessage? debugLookupRequest = await reader.ReadAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(2));
        Assert.Equal("debug_pokemon_lookup", debugLookupRequest?.Command);
        DebugPokemonLookupRequestPayload debugLookupPayload = TrackerJson.DeserializePayload<DebugPokemonLookupRequestPayload>(debugLookupRequest!.Payload);
        Assert.Equal(PokemonLookupSection.Overview, debugLookupPayload.Section);
        Assert.True(debugLookupPayload.DeferOccurrences);
        await writer.WriteAsync(TrackerMessageFactory.CreateResponse(debugLookupRequest!.RequestId!, lookupResponse, "run-1"));
        PokemonLookupSnapshot receivedDebugLookup = await debugLookupTask;
        Assert.Equal(309, receivedDebugLookup.Stats!.GeneratedTotal);
        Assert.Equal("BLAZE", Assert.Single(receivedDebugLookup.Abilities!.Slots).AbilityId);

        Task<EvolutionCandidateSearchResponsePayload> debugCandidateTask = service.Requests.SearchDebugEvolutionCandidatesAsync("CHARMANDER:0", EvolutionCandidateSide.Normal, string.Empty);
        TrackerMessage? debugCandidateRequest = await reader.ReadAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(2));
        Assert.Equal("debug_evolution_candidate_search", debugCandidateRequest?.Command);
        DebugEvolutionCandidateSearchRequestPayload debugCandidatePayload = TrackerJson.DeserializePayload<DebugEvolutionCandidateSearchRequestPayload>(debugCandidateRequest!.Payload);
        Assert.Equal(EvolutionCandidateSide.Normal, debugCandidatePayload.Side);
        await writer.WriteAsync(TrackerMessageFactory.CreateResponse(debugCandidateRequest.RequestId!, candidateResponse, "run-1"));
        Assert.Equal("BULBASAUR:0", Assert.Single((await debugCandidateTask).Matches).SpeciesId);

        Task<EvolutionPredecessorSearchResponsePayload> debugPredecessorTask = service.Requests.SearchDebugEvolutionPredecessorsAsync("CHARMANDER:0", target: DebugPokemonTarget.Player);
        TrackerMessage? debugPredecessorRequest = await reader.ReadAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(2));
        Assert.Equal(TrackerCommands.DebugEvolutionPredecessorSearch, debugPredecessorRequest?.Command);
        DebugEvolutionPredecessorSearchRequestPayload debugPredecessorPayload = TrackerJson.DeserializePayload<DebugEvolutionPredecessorSearchRequestPayload>(debugPredecessorRequest!.Payload);
        Assert.Equal(DebugPokemonTarget.Player, debugPredecessorPayload.Target);
        Assert.Equal(TrackerProtocol.EvolutionPredecessorPageSize, debugPredecessorPayload.Limit);
        await writer.WriteAsync(TrackerMessageFactory.CreateResponse(debugPredecessorRequest.RequestId!, predecessorResponse, "run-1"));
        Assert.Equal("CYNDAQUIL:0", Assert.Single((await debugPredecessorTask).Matches).SpeciesId);

        Task<FusionMaterialSearchResponsePayload> debugMaterialTask = service.Requests.SearchDebugFusionMaterialsAsync("B445H175:0", 100, target: DebugPokemonTarget.Player);
        TrackerMessage? debugMaterialRequest = await reader.ReadAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(30));
        Assert.Equal("debug_fusion_material_search", debugMaterialRequest?.Command);
        DebugFusionMaterialSearchRequestPayload debugMaterialPayload = TrackerJson.DeserializePayload<DebugFusionMaterialSearchRequestPayload>(debugMaterialRequest!.Payload);
        Assert.Equal(100, debugMaterialPayload.Offset);
        Assert.Equal(10, debugMaterialPayload.Limit);
        Assert.Equal(DebugPokemonTarget.Player, debugMaterialPayload.Target);
        Assert.NotNull(debugMaterialPayload.MaterialAssignments);
        Assert.NotNull(debugMaterialPayload.MaterialAssignmentTotal);
        await writer.WriteAsync(TrackerMessageFactory.CreateResponse(debugMaterialRequest.RequestId!, materialResponse, "run-1"));
        Assert.Equal(5_000, (await debugMaterialTask).Total);

        Task<WildOccurrenceSearchResponsePayload> debugWildOccurrenceTask = service.Requests.SearchDebugWildOccurrencesAsync("B310H310:0", 150);
        TrackerMessage? debugWildOccurrenceRequest = await reader.ReadAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(2));
        Assert.Equal("debug_wild_occurrence_search", debugWildOccurrenceRequest?.Command);
        DebugWildOccurrenceSearchRequestPayload debugWildOccurrencePayload = TrackerJson.DeserializePayload<DebugWildOccurrenceSearchRequestPayload>(debugWildOccurrenceRequest!.Payload);
        Assert.Equal(150, debugWildOccurrencePayload.Offset);
        Assert.NotNull(debugWildOccurrencePayload.FusionMaterialMembership);
        await writer.WriteAsync(TrackerMessageFactory.CreateResponse(debugWildOccurrenceRequest.RequestId!, new WildOccurrenceSearchResponsePayload { Pending = true }, "run-1"));
        debugWildOccurrenceRequest = await reader.ReadAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(2));
        Assert.NotNull(debugWildOccurrenceRequest);
        Assert.Equal("debug_wild_occurrence_search", debugWildOccurrenceRequest?.Command);
        Assert.False(debugWildOccurrenceTask.IsCompleted);
        await writer.WriteAsync(TrackerMessageFactory.CreateResponse(debugWildOccurrenceRequest!.RequestId!, wildOccurrenceResponse, "run-1"));
        Assert.Equal(12_000, (await debugWildOccurrenceTask).Total);

        Task<TrainerOccurrenceSearchResponsePayload> debugTrainerOccurrenceTask = service.Requests.SearchDebugTrainerOccurrencesAsync("B310H310:0", 200);
        TrackerMessage? debugTrainerOccurrenceRequest = await reader.ReadAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(2));
        Assert.Equal("debug_trainer_occurrence_search", debugTrainerOccurrenceRequest?.Command);
        DebugTrainerOccurrenceSearchRequestPayload debugTrainerOccurrencePayload = TrackerJson.DeserializePayload<DebugTrainerOccurrenceSearchRequestPayload>(debugTrainerOccurrenceRequest!.Payload);
        Assert.Equal(200, debugTrainerOccurrencePayload.Offset);
        await writer.WriteAsync(TrackerMessageFactory.CreateResponse(debugTrainerOccurrenceRequest.RequestId!, trainerOccurrenceResponse, "run-1"));
        Assert.Equal(2_000, (await debugTrainerOccurrenceTask).Total);

        Task<FusionPreviewResponsePayload> debugFusionTask = service.Requests.PreviewDebugFusionAsync("CHARMANDER:0", "ALTARIA:0");
        TrackerMessage? debugFusionRequest = await reader.ReadAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(2));
        Assert.Equal("debug_fusion_preview", debugFusionRequest?.Command);
        await writer.WriteAsync(TrackerMessageFactory.CreateResponse(debugFusionRequest!.RequestId!, fusionResponse, "run-1"));
        Assert.Equal("B6H334:0", Assert.Single((await debugFusionTask).Outcomes).Result.SpeciesId);

        GameCurrentStatePayload startedState = new(true, "run-2", null, 1);
        TrackerMessage runStarted = TrackerMessageFactory.CreateEvent("run_started", 1, startedState, "run-2");
        await writer.WriteAsync(runStarted);
        TrackerConnectionSnapshot newRun = await WaitForSnapshotAsync(state, snapshot => snapshot.CurrentState?.RunId == "run-2");
        Assert.Equal(1, newRun.CurrentState?.Sequence);
        knowledge.SelectRun(null);

        StarterSelectionSnapshot starterSelection = new()
        {
            Active = true,
            RandomPickIndex = 2,
            Choices =
            [
                new StarterChoiceSnapshot { Index = 0 },
                new StarterChoiceSnapshot { Index = 1 },
                new StarterChoiceSnapshot { Index = 2 }
            ]
        };

        TrackerMessage starterSelectionChanged = TrackerMessageFactory.CreateEvent(TrackerEvents.StarterSelectionChanged, 2, starterSelection, "run-2");
        await writer.WriteAsync(starterSelectionChanged);
        TrackerRunStateSnapshot starterState = await WaitForRunSnapshotAsync(runState, snapshot => snapshot.StarterSelection is not null);
        Assert.Equal(2, starterState.StarterSelection?.RandomPickIndex);

        TrackerMessage starterSelectionEnded = TrackerMessageFactory.CreateEvent(TrackerEvents.StarterSelectionChanged, 3, new StarterSelectionSnapshot(), "run-2");
        await writer.WriteAsync(starterSelectionEnded);
        await WaitForRunSnapshotAsync(runState, snapshot => snapshot.StarterSelection is null);

        BattleSnapshot battle = new() { BattleId = "battle-1" };
        TrackerMessage battleStarted = TrackerMessageFactory.CreateEvent("battle_started", 2, battle, "run-2", "battle-1");
        await writer.WriteAsync(battleStarted);
        await WaitForRunSnapshotAsync(runState, snapshot => snapshot.Battle?.BattleId == "battle-1");
        Assert.Equal("run-2", knowledge.RunId);

        EnemyPokemonSnapshot enemy = new()
        {
            EnemyId = "enemy-1",
            Position = 1,
            PartyIndex = 2,
            SpeciesId = "BELLOSSOM:0",
            SpeciesName = "Bellossom",
            Level = 5,
            Types = ["GRASS"],
            BaseStatTotal = 490,
            LastAbility = new AbilitySnapshot
            {
                Id = "CHLOROPHYLL",
                Name = "Chlorophyll",
                Description = "Boosts Speed in sunshine."
            },
            LastMove = new ObservedMoveSnapshot
            {
                Id = "STUNSPORE",
                Name = "Stun Spore",
                LearnedLevel = 0,
                LearnOrder = 0,
                Source = "unknown",
                Origin = "enemy_use",
                Type = "GRASS",
                Power = 0,
                Accuracy = 75,
                TotalPp = 30,
                PpAfterUse = 29
            }
        };

        TrackerMessage enemySentOut = TrackerMessageFactory.CreateEvent("enemy_sent_out", 3, enemy, "run-2", "battle-1");
        await writer.WriteAsync(enemySentOut);
        TrackerRunStateSnapshot enemyState = await WaitForRunSnapshotAsync(runState, snapshot => snapshot.Enemies.Count == 1);
        Assert.Equal("Bellossom", enemyState.Enemies[0].SpeciesName);
        Assert.Equal(5, knowledge.GetHighestLevel("BELLOSSOM:0"));
        Assert.Equal("CHLOROPHYLL", Assert.Single(knowledge.GetAbilities("BELLOSSOM:0")).Id);
        await WaitForKnowledgeAsync(knowledge, "BELLOSSOM:0", 5);
        Assert.Equal("STUNSPORE", Assert.Single(knowledge.GetDisplayedMoves("BELLOSSOM:0", 5)).Id);

        EnemyMoveUsedPayload moveUsed = new()
        {
            EnemyId = "enemy-1",
            Position = 1,
            PartyIndex = 2,
            SpeciesId = "BELLOSSOM:0",
            EnemyLevel = 5,
            Move = new ObservedMoveSnapshot
            {
                Id = "ABSORB",
                Name = "Absorb",
                LearnedLevel = 0,
                LearnOrder = 0,
                Source = "unknown",
                Origin = "enemy_use",
                Type = "GRASS",
                Power = 20,
                Accuracy = 100,
                TotalPp = 25,
                PpAfterUse = 24
            }
        };
        TrackerMessage enemyMoveUsed = TrackerMessageFactory.CreateEvent("enemy_move_used", 4, moveUsed, "run-2", "battle-1");
        await writer.WriteAsync(enemyMoveUsed);
        await WaitForKnowledgeMoveAsync(knowledge, "BELLOSSOM:0", 5, "ABSORB");
        Assert.Contains(knowledge.GetDisplayedMoves("BELLOSSOM:0", 5), move => move.Id == "ABSORB");
        Assert.Equal(24, knowledge.GetDisplayedMoves("BELLOSSOM:0", 5, "battle-1", "enemy-1", 1, 2).Single(move => move.Id == "ABSORB").PpAfterUse);

        PlayerPokemonSnapshot player = CreatePlayerSnapshot(24, 24, 2);
        TrackerMessage sentOut = TrackerMessageFactory.CreateEvent("player_sent_out", 5, player, "run-2", "battle-1");
        await writer.WriteAsync(sentOut);
        TrackerRunStateSnapshot playerState = await WaitForRunSnapshotAsync(runState, snapshot => snapshot.Player is not null);
        Assert.Equal("Espeon", playerState.Player?.SpeciesName);
        Assert.Equal(2, playerState.Player?.Healing.ItemCount);

        BattleItemUseRequestPayload battleItem = new() { ItemId = "POTION", TargetPosition = 1 };
        Task<BattleItemUseResponsePayload> battleItemTask = service.Requests.UseBattleItemAsync(battleItem, "battle-1");
        TrackerMessage? battleItemRequest = await reader.ReadAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(2));
        Assert.Equal(TrackerCommands.UseBattleItem, battleItemRequest?.Command);
        Assert.Equal("run-2", battleItemRequest?.RunId);
        Assert.Equal("battle-1", battleItemRequest?.BattleId);
        BattleItemUseRequestPayload receivedBattleItem = TrackerJson.DeserializePayload<BattleItemUseRequestPayload>(battleItemRequest!.Payload);
        Assert.Equal("POTION", receivedBattleItem.ItemId);
        await writer.WriteAsync(TrackerMessageFactory.CreateResponse(battleItemRequest.RequestId!, new BattleItemUseResponsePayload { Accepted = true, Message = "Potion selected." }, "run-2", "battle-1"));
        Assert.True((await battleItemTask).Accepted);

        Task<StarterSelectionResponsePayload> starterTask = service.Requests.SelectStarterAsync(new() { SelectionId = _starterScene, Index = 1 });
        TrackerMessage starterRequest = (await reader.ReadAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(2)))!;
        Assert.Equal(TrackerCommands.SelectStarter, starterRequest.Command);
        Assert.Equal(battleItemRequest.RunId, starterRequest.RunId);
        Assert.Null(starterRequest.BattleId);
        StarterSelectionRequestPayload starterPayload = TrackerJson.DeserializePayload<StarterSelectionRequestPayload>(starterRequest.Payload);
        Assert.Equal(_starterScene, starterPayload.SelectionId);
        Assert.Equal(1, starterPayload.Index);
        await writer.WriteAsync(TrackerMessageFactory.CreateResponse(starterRequest.RequestId!, new StarterSelectionResponsePayload { Accepted = true }, starterRequest.RunId));
        Assert.True((await starterTask).Accepted);

        PlayerMoveMenuOpenedPayload moveMenu = new() { PokemonId = "1234" };
        TrackerMessage moveMenuOpened = TrackerMessageFactory.CreateEvent("player_move_menu_opened", 6, moveMenu, "run-2", "battle-1");
        await writer.WriteAsync(moveMenuOpened);
        TrackerRunStateSnapshot moveMenuState = await WaitForRunSnapshotAsync(runState, snapshot => snapshot.MoveMenuPokemonId == "1234");
        Assert.Equal("1234", moveMenuState.MoveMenuPokemonId);

        PlayerPokemonSnapshot damaged = CreatePlayerSnapshot(12, 24, 1);
        TrackerMessage changed = TrackerMessageFactory.CreateEvent("player_state_changed", 6, damaged, "run-2", "battle-1");
        await writer.WriteAsync(changed);
        TrackerRunStateSnapshot damagedState = await WaitForRunSnapshotAsync(runState, snapshot => snapshot.Player?.CurrentHp == 12);
        Assert.Equal(50, damagedState.Player?.Healing.Percentage);

        TrackerMessage battleEnded = TrackerMessageFactory.CreateEvent("battle_ended", 7, battle, "run-2", "battle-1");
        await writer.WriteAsync(battleEnded);
        TrackerRunStateSnapshot endedState = await WaitForRunSnapshotAsync(runState, snapshot => snapshot.Battle is null);
        Assert.NotNull(endedState.Player);
        Assert.Empty(endedState.Enemies);

        client.Dispose();
        TrackerConnectionSnapshot waiting = await WaitForSnapshotAsync(state, snapshot => snapshot.Status == TrackerConnectionStatus.Waiting);
        Assert.Null(waiting.Game);
    }

    /// <summary>
    /// Verifies that tracker launch authorization is required before a debug request is sent.
    /// </summary>
    [Fact]
    public async Task ServiceRejectsUnauthorizedDebugInspection()
    {
        TrackerConnectionState state = new();
        TrackerRunState runState = new();
        TrackerKnowledgeStore knowledge = CreateKnowledgeStore();
        AreaDiscoveryStore areaDiscoveries = CreateAreaDiscoveryStore();
        CompletedRunArchive completedRuns = CreateCompletedRunArchive();
        TrackerConnectionOptions options = new(0, "0.1.0", false, TimeSpan.FromSeconds(2));
        await using TrackerConnectionService service = new(options, new TrackerDiagnosticsStore(), state, runState, knowledge, areaDiscoveries, completedRuns);
        DebugPokemonInspectionRequestPayload request = new() { Target = DebugPokemonTarget.Player };

        await Assert.ThrowsAsync<InvalidOperationException>(() => service.Requests.InspectPokemonAsync(request));
    }

    /// <summary>
    /// Verifies that a non-handshake first message is rejected without stopping the listener.
    /// </summary>
    [Fact]
    public async Task ServiceRejectsInvalidFirstMessageAndKeepsListening()
    {
        TrackerConnectionState state = new();
        TrackerRunState runState = new();
        TrackerKnowledgeStore knowledge = CreateKnowledgeStore();
        TrackerConnectionOptions options = new(0, "0.1.0", false, TimeSpan.FromSeconds(2));
        await using TrackerConnectionService service = new(options, new TrackerDiagnosticsStore(), state, runState, knowledge, CreateAreaDiscoveryStore(), CreateCompletedRunArchive());
        service.Start();

        using TcpClient client = new();
        await client.ConnectAsync(IPAddress.Loopback, service.BoundPort);
        await using TrackerMessageWriter writer = new(client.GetStream());
        Dictionary<string, object?> payload = [];
        TrackerMessage invalid = TrackerMessageFactory.CreateEvent("run_started", 0, payload);
        await writer.WriteAsync(invalid);

        TrackerConnectionSnapshot error = await WaitForSnapshotAsync(state, snapshot => snapshot.Status == TrackerConnectionStatus.Error);
        Assert.Contains("game_connected", error.LastError, StringComparison.Ordinal);
        Assert.True(service.BoundPort > 0);
    }

    /// <summary>
    /// Verifies that a silent client times out without stopping the listener.
    /// </summary>
    [Fact]
    public async Task ServiceRejectsHandshakeTimeoutAndKeepsListening()
    {
        TrackerConnectionState state = new();
        TrackerRunState runState = new();
        TrackerKnowledgeStore knowledge = CreateKnowledgeStore();
        TrackerConnectionOptions options = new(0, "0.1.0", false, TimeSpan.FromMilliseconds(50));
        await using TrackerConnectionService service = new(options, new TrackerDiagnosticsStore(), state, runState, knowledge, CreateAreaDiscoveryStore(), CreateCompletedRunArchive());
        service.Start();

        using TcpClient client = new();
        await client.ConnectAsync(IPAddress.Loopback, service.BoundPort);

        TrackerConnectionSnapshot error = await WaitForSnapshotAsync(state, snapshot => snapshot.Status == TrackerConnectionStatus.Error);
        Assert.Contains("timed out", error.LastError, StringComparison.Ordinal);
        Assert.True(service.BoundPort > 0);
    }

    /// <summary>
    /// Waits for the connection state to satisfy an integration-test condition.
    /// </summary>
    /// <param name="state">The connection state being observed.</param>
    /// <param name="condition">The condition that completes the wait.</param>
    /// <returns>The first matching connection snapshot.</returns>
    /// <exception cref="TimeoutException">Thrown when no matching snapshot arrives.</exception>
    private static async Task<TrackerConnectionSnapshot> WaitForSnapshotAsync(TrackerConnectionState state, Func<TrackerConnectionSnapshot, bool> condition)
    {
        DateTimeOffset deadline = DateTimeOffset.UtcNow.AddSeconds(3);
        while (DateTimeOffset.UtcNow < deadline)
        {
            TrackerConnectionSnapshot snapshot = state.Snapshot;
            if (condition(snapshot))
                return snapshot;

            await Task.Delay(10);
        }

        throw new TimeoutException("The expected tracker connection state was not published.");
    }

    /// <summary>
    /// Waits for one active run to reach the requested obtainability progress state.
    /// </summary>
    /// <param name="state">The shared obtainability progress source.</param>
    /// <param name="runId">The active run being observed.</param>
    /// <param name="status">The expected progress state.</param>
    /// <returns>The first matching progress snapshot.</returns>
    /// <exception cref="TimeoutException">Thrown when the expected progress is not published.</exception>
    private static async Task<TrackerObtainabilityProgressSnapshot> WaitForObtainabilityProgressAsync(TrackerObtainabilityProgressState state, string runId, TrackerObtainabilityProgressStatus status)
    {
        DateTimeOffset deadline = DateTimeOffset.UtcNow.AddSeconds(3);
        while (DateTimeOffset.UtcNow < deadline)
        {
            TrackerObtainabilityProgressSnapshot snapshot = state.GetActiveRunSnapshot(runId);
            if (snapshot.Status == status)
                return snapshot;

            await Task.Delay(10);
        }

        throw new TimeoutException("The expected obtainability progress was not published.");
    }

    /// <summary>
    /// Waits for live run state to satisfy an integration-test condition.
    /// </summary>
    /// <param name="state">The live run state being observed.</param>
    /// <param name="condition">The condition that completes the wait.</param>
    /// <returns>The first matching run-state snapshot.</returns>
    /// <exception cref="TimeoutException">Thrown when no matching snapshot arrives.</exception>
    private static async Task<TrackerRunStateSnapshot> WaitForRunSnapshotAsync(TrackerRunState state, Func<TrackerRunStateSnapshot, bool> condition)
    {
        DateTimeOffset deadline = DateTimeOffset.UtcNow.AddSeconds(3);
        while (DateTimeOffset.UtcNow < deadline)
        {
            TrackerRunStateSnapshot snapshot = state.Snapshot;
            if (condition(snapshot))
                return snapshot;

            await Task.Delay(10);
        }

        throw new TimeoutException("The expected tracker run state was not published.");
    }

    /// <summary>
    /// Waits for a received enemy move to enter tracker-owned knowledge.
    /// </summary>
    /// <param name="knowledge">The knowledge store being observed.</param>
    /// <param name="speciesId">The observed enemy species and form.</param>
    /// <param name="level">The visible enemy level.</param>
    /// <returns>A task representing the wait.</returns>
    /// <exception cref="TimeoutException">Thrown when no displayed move arrives.</exception>
    private static async Task WaitForKnowledgeAsync(TrackerKnowledgeStore knowledge, string speciesId, int level)
    {
        DateTimeOffset deadline = DateTimeOffset.UtcNow.AddSeconds(3);
        while (DateTimeOffset.UtcNow < deadline)
        {
            if (knowledge.GetDisplayedMoves(speciesId, level).Count > 0)
                return;

            await Task.Delay(10);
        }

        throw new TimeoutException("The expected enemy move was not remembered.");
    }

    /// <summary>
    /// Waits for a specific received enemy move to enter tracker-owned knowledge.
    /// </summary>
    /// <param name="knowledge">The knowledge store being observed.</param>
    /// <param name="speciesId">The observed enemy species and form.</param>
    /// <param name="level">The visible enemy level.</param>
    /// <param name="moveId">The expected move identifier.</param>
    /// <returns>A task representing the wait.</returns>
    /// <exception cref="TimeoutException">Thrown when the move does not arrive.</exception>
    private static async Task WaitForKnowledgeMoveAsync(TrackerKnowledgeStore knowledge, string speciesId, int level, string moveId)
    {
        DateTimeOffset deadline = DateTimeOffset.UtcNow.AddSeconds(3);
        while (DateTimeOffset.UtcNow < deadline)
        {
            if (knowledge.GetDisplayedMoves(speciesId, level).Any(move => move.Id == moveId))
                return;

            await Task.Delay(10);
        }

        throw new TimeoutException("The expected specific enemy move was not remembered.");
    }

    /// <summary>
    /// Creates a complete player snapshot for connection integration tests.
    /// </summary>
    /// <param name="currentHp">The current HP.</param>
    /// <param name="maximumHp">The maximum HP.</param>
    /// <param name="healingItems">The number of healing items.</param>
    /// <returns>The test player snapshot.</returns>
    private static PlayerPokemonSnapshot CreatePlayerSnapshot(int currentHp, int maximumHp, int healingItems)
    {
        PlayerMoveSnapshot move = new()
        {
            Id = "PSYCHIC",
            Name = "Psychic",
            Type = "PSYCHIC",
            CurrentPp = 10,
            TotalPp = 10,
            Power = 90,
            Accuracy = 100
        };

        HealingInventorySnapshot healing = new()
        {
            ItemCount = healingItems,
            PotentialHp = 12,
            Percentage = 50
        };

        return new PlayerPokemonSnapshot
        {
            PokemonId = "1234",
            SpeciesId = "ESPEON:0",
            Nickname = "Espeon",
            SpeciesName = "Espeon",
            Gender = "female",
            Level = 5,
            CurrentHp = currentHp,
            MaximumHp = maximumHp,
            Status = "NONE",
            Types = ["PSYCHIC"],
            Ability = "Synchronize",
            Attack = 14,
            Defense = 16,
            SpecialAttack = 21,
            SpecialDefense = 18,
            Speed = 15,
            BaseStatTotal = 525,
            Nature = "Hardy",
            Moves = [move],
            Healing = healing
        };
    }

    /// <summary>
    /// Creates an isolated tracker knowledge store for a connection test.
    /// </summary>
    /// <returns>The isolated tracker knowledge store.</returns>
    private TrackerKnowledgeStore CreateKnowledgeStore()
    {
        string path = Path.Combine(Path.GetTempPath(), "IronmonTrackerTests", Guid.NewGuid().ToString("N"));
        _roots.Add(path);
        return new TrackerKnowledgeStore(new TrackerKnowledgeOptions(path));
    }

    /// <summary>
    /// Creates an isolated tracker-owned area discovery store for a connection test.
    /// </summary>
    /// <returns>The isolated area discovery store.</returns>
    private AreaDiscoveryStore CreateAreaDiscoveryStore()
    {
        string path = Path.Combine(Path.GetTempPath(), "IronmonTrackerTests", Guid.NewGuid().ToString("N"));
        _roots.Add(path);
        return new AreaDiscoveryStore(new TrackerKnowledgeOptions(path));
    }

    /// <summary>
    /// Creates an isolated completed-run archive for a connection test.
    /// </summary>
    /// <returns>The isolated completed-run archive.</returns>
    private CompletedRunArchive CreateCompletedRunArchive()
    {
        string path = Path.Combine(Path.GetTempPath(), "IronmonTrackerTests", Guid.NewGuid().ToString("N"));
        _roots.Add(path);
        return new CompletedRunArchive(new TrackerKnowledgeOptions(path));
    }

    /// <summary>
    /// Creates a valid completed-run recipe for connection tests.
    /// </summary>
    /// <param name="runId">The stable test run identifier.</param>
    /// <returns>The completed-run recipe.</returns>
    private static CompletedRunRecipePayload CreateRecipe(string runId) => new()
    {
        RunId = runId,
        Seed = 12345,
        Result = "lost",
        GenerationProfileId = _testGenerationProfileId,
        GameVersion = "6.8.0",
        IronmonVersion = "0.3.3",
        Configuration = CreateConfiguration(),
        SpeciesGenerator = new SpeciesGeneratorRecipePayload { Version = 1, PoolFingerprint = "species" },
        AbilityGenerator = new AbilityGeneratorRecipePayload { Version = 1, PoolSize = 10, PoolFingerprint = "abilities" },
        PlayerFusionGenerator = new PlayerFusionGeneratorRecipePayload { Version = 3, PoolSize = 10, PoolFingerprint = "fusions" }
    };

    /// <summary>
    /// Creates an active-run fusion assignment recipe matching the embedded worker catalog.
    /// </summary>
    /// <returns>The compatible active-run assignment recipe.</returns>
    private static FusionAssignmentRecipePayload CreateCompatibleFusionAssignmentRecipe()
    {
        PlayerFusionMappingWorkerCatalog catalog = PlayerFusionMappingWorkerCatalog.Load();
        return new FusionAssignmentRecipePayload
        {
            GenerationProfileId = _testGenerationProfileId,
            NormalSpeciesCount = catalog.NormalSpeciesCount,
            BaseStatGeneratorVersion = 1,
            Seed = catalog.VerificationSeed,
            PlayerFusionGeneratorVersion = catalog.PlayerFusionGeneratorVersion,
            GeneratorVersion = catalog.FusionEvolutionGeneratorVersion,
            RulesVersion = catalog.FusionEvolutionRulesVersion,
            SourceFingerprint = catalog.EvolutionSourceFingerprint,
            TaxonomyFingerprint = catalog.EvolutionTaxonomyFingerprint,
            MethodFingerprint = catalog.EvolutionMethodFingerprint,
            BaseStatSourceFingerprint = catalog.BaseStatSourceFingerprint,
            TargetPoolVersion = catalog.CustomFusionPoolVersion,
            TargetPoolSize = catalog.CustomFusionPool.Count,
            TargetPoolFingerprint = catalog.CustomFusionPoolFingerprint
        };
    }

    /// <summary>
    /// Creates a valid typed configuration for connection tests.
    /// </summary>
    /// <returns>The test configuration.</returns>
    private static RunConfigurationPayload CreateConfiguration() => new()
    {
        SchemaVersion = 1,
        WildPolicy = "mixed",
        TrainerPolicy = "mixed",
        UnfusionSetting = "random_component"
    };

    /// <summary>
    /// Creates valid runtime diagnostics for connection tests.
    /// </summary>
    /// <returns>The test runtime diagnostics.</returns>
    private static DebugRuntimeDiagnosticsSnapshot CreateRuntimeDiagnostics() => new()
    {
        GameVersion = "6.8.0",
        IronmonVersion = "0.3.3",
        ProtocolVersion = TrackerProtocol.CurrentSchemaVersion
    };

    /// <summary>
    /// Waits for the archive notification confirming a completed-run recipe was persisted.
    /// </summary>
    /// <param name="archive">The completed-run archive being observed.</param>
    /// <param name="runId">The expected stable run identifier.</param>
    /// <returns>A task representing the wait.</returns>
    /// <exception cref="TimeoutException">Thrown when the recipe does not arrive.</exception>
    private static async Task WaitForRecipeAsync(CompletedRunArchive archive, string runId)
    {
        TaskCompletionSource<bool> persisted = new(TaskCreationOptions.RunContinuationsAsynchronously);
        EventHandler changed = (_, _) =>
        {
            if (archive.Recipes.Any(recipe => recipe.RunId == runId))
                persisted.TrySetResult(true);
        };
        archive.Changed += changed;
        try
        {
            // Cover completion before subscription and allow hosted scheduling/IO
            // without treating this functional assertion as a three-second benchmark.
            changed(null, EventArgs.Empty);
            await persisted.Task.WaitAsync(TimeSpan.FromSeconds(10));
        }
        catch (TimeoutException exception)
        {
            throw new TimeoutException($"The expected completed-run recipe was not persisted. Archive error: {archive.LastError ?? "none reported"}.", exception);
        }
        finally
        {
            archive.Changed -= changed;
        }
    }
}
