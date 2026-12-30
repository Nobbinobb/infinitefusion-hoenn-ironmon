using System.Net;
using System.Net.Sockets;
using System.Threading.Channels;
using Ironmon.Tracker.Connection.Nicknames;

namespace Ironmon.Tracker.Tests.Connection;

/// <summary>
/// Exercises the live nickname contract across the game's loopback connection.
/// </summary>
public sealed partial class TrackerConnectionServiceTests
{
    private const string _nicknameSession = "nickname-session";
    private const string _nicknameApp = "Breakfast Club";
    private const string _nicknamePair = "pair";
    private const string _nicknameSolo = "solo";
    private const string _nicknameRaw = "Blue_Berry";
    private const string _nicknameValue = "Blueberry";
    private const string _nicknameJam = "Jam";
    private const string _nicknameEdit = "Muffin";
    private const string _nicknameSettingsField = "nickname_settings";
    private const string _nicknameNamesField = "names";
    private const string _nicknameStatusField = "status";
    private const string _nicknameIdField = "id";
    private const string _nicknameGenerationField = "generation";
    private const string _nicknameOnlineField = "online";
    private const string _nicknameOffline = "unavailable";
    private const string _nicknameSuggested = "suggested";
    private const string _nicknamePass = "pass";
    private const string _nicknameInvalid = "invalid";
    private const string _nicknameSettingsKeys = "after_pivot after_starter attempts automatic_apply automatic_request enabled generation individual_rerolls memory online provider reject_invalid response_seconds review_seconds session_id skip_if_unavailable use_replacements";
    private const string _nicknameMemoryValue = "invalid_only";
    private const string _nicknameMemoryField = "memory";

    /// <summary>
    /// Checks the handshake projection, both returned names, partial settlement and a single-slot reroll.
    /// </summary>
    /// <returns>Completion after the paired app receives the two applied decisions.</returns>
    [Fact]
    public async Task NicknamePairPreservesOtherDraftAndLearnsOnlyAppliedSlots()
    {
        TestExchange exchange = new();
        TrackerDiagnosticsStore diagnostics = new();
        await using TrackerConnectionService service = StartNamingService(exchange, diagnostics);
        using TcpClient game = new();
        await game.ConnectAsync(IPAddress.Loopback, service.BoundPort);
        using TrackerMessageReader reader = new(game.GetStream(), leaveOpen: true);
        await using TrackerMessageWriter writer = new(game.GetStream(), leaveOpen: true);
        using CancellationTokenSource deadline = new(_backgroundRequestTimeout);
        JsonElement settings = await ConnectNamingGameAsync(reader, writer, deadline.Token);
        Assert.Equal(_nicknameSettingsKeys, string.Join(' ', settings.EnumerateObject().Select(property => property.Name).Order(StringComparer.Ordinal)));
        Assert.Equal(_nicknameMemoryValue, settings.GetProperty(_nicknameMemoryField).GetString());
        await writer.WriteAsync(NamingRequest(_nicknamePair, [1, 2]), deadline.Token);
        TrackerMessage reply = await NamingEventAsync(reader, TrackerEvents.NicknameResult, deadline.Token);
        NicknameRequest first = await exchange.Requests.Reader.ReadAsync(deadline.Token);
        Assert.NotEqual(_nicknamePair, first.Id);
        Assert.Equal([1, 2], first.Targets);
        Assert.Equal(_activeRunId, reply.RunId);
        Assert.Equal(_nicknamePair, reply.Payload.GetProperty(_nicknameIdField).GetString());
        Assert.Equal(_nicknameSuggested, reply.Payload.GetProperty(_nicknameStatusField).GetString());
        var expected = new[] { new { Slot = 1, Raw = _nicknameRaw, Value = _nicknameValue, Saved = true }, new { Slot = 2, Raw = _nicknameJam, Value = _nicknameJam, Saved = false } };
        Assert.True(JsonElement.DeepEquals(TrackerJson.SerializePayload(expected), reply.Payload.GetProperty(_nicknameNamesField)));
        await writer.WriteAsync(NamingDecision(_nicknamePair, NicknameCompletion.Rerolled, 2, true), deadline.Token);
        NicknameCompletion rerolled = await exchange.Completions.Reader.ReadAsync(deadline.Token);
        Assert.Equal(NicknameCompletion.Rerolled, rerolled.Outcome);
        Assert.Equal([2], Assert.IsType<int[]>(rerolled.Slots));
        Assert.Empty(rerolled.Replacements);
        await writer.WriteAsync(NamingRequest(_nicknameSolo, [2]), deadline.Token);
        await NamingEventAsync(reader, TrackerEvents.NicknameResult, deadline.Token);
        NicknameRequest second = await exchange.Requests.Reader.ReadAsync(deadline.Token);
        Assert.Equal(2, second.Members.GetArrayLength());
        Assert.Equal([2], second.Targets);
        await writer.WriteAsync(NamingDecision(_nicknamePair, NicknameCompletion.Applied, 2, true), deadline.Token);
        await writer.WriteAsync(NamingDecision(_nicknamePair, NicknameCompletion.Applied, 1, true), deadline.Token);
        await writer.WriteAsync(NamingDecision(_nicknameSolo, NicknameCompletion.Applied, 2, false), deadline.Token);
        NicknameCompletion original = await exchange.Completions.Reader.ReadAsync(deadline.Token);
        NicknameCompletion replacement = await exchange.Completions.Reader.ReadAsync(deadline.Token);
        Assert.Equal(first.Id, original.Id);
        Assert.Equal([1], Assert.IsType<int[]>(original.Slots));
        Assert.Equal(new NicknameReplacement(_nicknameRaw, _nicknameEdit), Assert.Single(original.Replacements));
        Assert.Equal(second.Id, replacement.Id);
        Assert.Empty(replacement.Replacements);
        Assert.DoesNotContain(diagnostics.Entries, entry => entry.RawValue.Contains(_nicknameRaw) || entry.RawValue.Contains(_nicknameEdit));
    }

    /// <summary>
    /// Exercises reconnect, generation replacement, stale session and run filtering, and cancellation before a reply.
    /// </summary>
    /// <returns>Completion after the live game confirms the new pairing can accept a fresh request.</returns>
    [Fact]
    public async Task NicknamePairingChangesCannotReuseOrLearnOldSuggestions()
    {
        TestExchange exchange = new();
        await using TrackerConnectionService service = StartNamingService(exchange, new());
        using TcpClient game = new();
        await game.ConnectAsync(IPAddress.Loopback, service.BoundPort);
        using TrackerMessageReader reader = new(game.GetStream(), leaveOpen: true);
        await using TrackerMessageWriter writer = new(game.GetStream(), leaveOpen: true);
        using CancellationTokenSource deadline = new(_backgroundRequestTimeout);
        await ConnectNamingGameAsync(reader, writer, deadline.Token);
        await writer.WriteAsync(NamingRequest(_nicknamePair, [1, 2]), deadline.Token);
        await NamingEventAsync(reader, TrackerEvents.NicknameResult, deadline.Token);
        await exchange.Requests.Reader.ReadAsync(deadline.Token);
        exchange.SetConnection(false, 1);
        TrackerMessage offline = await NamingEventAsync(reader, TrackerEvents.NicknameSettings, deadline.Token);
        Assert.False(offline.Payload.GetProperty(_nicknameOnlineField).GetBoolean());
        exchange.SetConnection(true, 2);
        TrackerMessage online = await NamingEventAsync(reader, TrackerEvents.NicknameSettings, deadline.Token);
        Assert.True(online.Payload.GetProperty(_nicknameOnlineField).GetBoolean());
        Assert.Equal(2, online.Payload.GetProperty(_nicknameGenerationField).GetInt32());
        await writer.WriteAsync(NamingDecision(_nicknamePair, NicknameCompletion.Applied, 1, true), deadline.Token);
        await writer.WriteAsync(NamingDecision(_nicknamePair, NicknameCompletion.Applied, 2, true), deadline.Token);
        await writer.WriteAsync(NamingRequest(_nicknameSolo, [1]), deadline.Token);
        TrackerMessage stale = await NamingEventAsync(reader, TrackerEvents.NicknameResult, deadline.Token);
        Assert.Equal(_nicknameOffline, stale.Payload.GetProperty(_nicknameStatusField).GetString());
        await writer.WriteAsync(NamingDecision(_nicknameSolo, NicknameCompletion.Cancelled, 1, false), deadline.Token);
        await writer.WriteAsync(NamingRequest(_nicknameSolo, [1], 2, _archivedRunId), deadline.Token);
        await writer.WriteAsync(NamingRequest(_nicknameSolo, [1], 2, _activeRunId, _archivedRunId), deadline.Token);
        exchange.Delay = true;
        await writer.WriteAsync(NamingRequest(_nicknamePair, [1, 2], 2), deadline.Token);
        NicknameRequest waiting = await exchange.Requests.Reader.ReadAsync(deadline.Token);
        Assert.Equal([1, 2], waiting.Targets);
        var cancel = new { SessionId = _nicknameSession, Id = _nicknamePair, Outcome = NicknameCompletion.Timeout, Edits = Array.Empty<object>() };
        await writer.WriteAsync(TrackerMessageFactory.CreateEvent(TrackerEvents.NicknameCompleted, 7, cancel, _activeRunId), deadline.Token);
        await exchange.Cancelled.Task.WaitAsync(deadline.Token);
        NicknameCompletion expired = await exchange.Completions.Reader.ReadAsync(deadline.Token);
        Assert.Equal(waiting.Id, expired.Id);
        Assert.Equal(NicknameCompletion.Timeout, expired.Outcome);
        Assert.Equal([1, 2], Assert.IsType<int[]>(expired.Slots));
        exchange.Delay = false;
        await writer.WriteAsync(NamingRequest(_nicknameSolo, [1], 2, count: 1), deadline.Token);
        TrackerMessage reply = await NamingEventAsync(reader, TrackerEvents.NicknameResult, deadline.Token);
        Assert.Equal(_nicknameSolo, reply.Payload.GetProperty(_nicknameIdField).GetString());
        Assert.Equal(1, reply.Payload.GetProperty(_nicknameNamesField).GetArrayLength());
        await writer.WriteAsync(NamingDecision(_nicknameSolo, NicknameCompletion.Skipped, 1, true), deadline.Token);
        NicknameCompletion skipped = await exchange.Completions.Reader.ReadAsync(deadline.Token);
        Assert.Equal(NicknameCompletion.Skipped, skipped.Outcome);
        Assert.Empty(skipped.Replacements);
    }

    /// <summary>
    /// Confirms failures reach the game without leaking a partial pair or ending the session.
    /// </summary>
    /// <param name="status">The provider response for this attempt.</param>
    /// <param name="expected">The exact status consumed by the game.</param>
    /// <returns>Completion after the response has traversed the game socket.</returns>
    [Theory]
    [InlineData(NicknameReplyStatus.Invalid, _nicknameInvalid)]
    [InlineData(NicknameReplyStatus.Passed, _nicknamePass)]
    [InlineData(NicknameReplyStatus.TimedOut, NicknameCompletion.Timeout)]
    [InlineData(NicknameReplyStatus.Unavailable, _nicknameOffline)]
    public async Task NicknameFailureDoesNotReturnNames(NicknameReplyStatus status, string expected)
    {
        TestExchange exchange = new() { Status = status };
        await using TrackerConnectionService service = StartNamingService(exchange, new());
        using TcpClient game = new();
        await game.ConnectAsync(IPAddress.Loopback, service.BoundPort);
        using TrackerMessageReader reader = new(game.GetStream(), leaveOpen: true);
        await using TrackerMessageWriter writer = new(game.GetStream(), leaveOpen: true);
        using CancellationTokenSource deadline = new(_backgroundRequestTimeout);
        await ConnectNamingGameAsync(reader, writer, deadline.Token);
        await writer.WriteAsync(NamingRequest(_nicknamePair, [1, 2]), deadline.Token);
        TrackerMessage reply = await NamingEventAsync(reader, TrackerEvents.NicknameResult, deadline.Token);
        var payload = new { SessionId = _nicknameSession, Id = _nicknamePair, Generation = 1, Status = expected, Names = Array.Empty<object>() };
        Assert.True(JsonElement.DeepEquals(TrackerJson.SerializePayload(payload), reply.Payload));
    }

    /// <summary>
    /// Starts a service with isolated state and a controllable app.
    /// </summary>
    /// <param name="exchange">The paired provider.</param>
    /// <param name="diagnostics">The protocol diagnostics store.</param>
    /// <returns>The test service listening on its own port.</returns>
    private TrackerConnectionService StartNamingService(TestExchange exchange, TrackerDiagnosticsStore diagnostics)
    {
        TrackerConnectionOptions options = new(0, _preparationTestTrackerVersion, false, _backgroundRequestTimeout);
        TrackerConnectionService service = new(options, diagnostics, new(), new(), CreateKnowledgeStore(), CreateAreaDiscoveryStore(), CreateCompletedRunArchive(), nicknames: exchange);
        service.Start();
        return service;
    }

    /// <summary>
    /// Negotiates the feature and reports an active run to the tracker.
    /// </summary>
    /// <param name="reader">Incoming tracker messages.</param>
    /// <param name="writer">Outgoing game messages.</param>
    /// <param name="cancellationToken">The test deadline.</param>
    /// <returns>Initial naming settings as received by the game.</returns>
    private static async Task<JsonElement> ConnectNamingGameAsync(TrackerMessageReader reader, TrackerMessageWriter writer, CancellationToken cancellationToken)
    {
        GameHandshakePayload game = new(_preparationTestGameVersion, _preparationTestIronmonVersion, true, false, TrackerTestPaths.GameRoot, _activeRunId, null)
        {
            ManagementProtocolVersion = RunManagementProtocol.Version,
            SessionId = _nicknameSession,
            NicknameProtocolVersion = 1
        };
        await writer.WriteAsync(TrackerMessageFactory.CreateEvent(TrackerEvents.GameConnected, 0, game, _activeRunId), cancellationToken);
        TrackerMessage handshake = Assert.IsType<TrackerMessage>(await reader.ReadAsync(cancellationToken));
        TrackerMessage initial = Assert.IsType<TrackerMessage>(await reader.ReadAsync(cancellationToken));
        await writer.WriteAsync(TrackerMessageFactory.CreateResponse(initial.RequestId!, new GameCurrentStatePayload(true, _activeRunId, null, 1), _activeRunId), cancellationToken);
        return handshake.Payload.GetProperty(_nicknameSettingsField);
    }

    /// <summary>
    /// Reads the next expected event while permitting tracker heartbeats.
    /// </summary>
    /// <param name="reader">The game reader.</param>
    /// <param name="name">The event name.</param>
    /// <param name="cancellationToken">The test deadline.</param>
    /// <returns>The expected event.</returns>
    private static async Task<TrackerMessage> NamingEventAsync(TrackerMessageReader reader, string name, CancellationToken cancellationToken)
    {
        TrackerMessage message;
        do
        {
            message = Assert.IsType<TrackerMessage>(await reader.ReadAsync(cancellationToken));
        } while (message.Event == RunManagementProtocol.HeartbeatEvent);

        Assert.Equal(name, message.Event);
        return message;
    }

    /// <summary>
    /// Creates a request using the same game payload shape as Ruby.
    /// </summary>
    /// <param name="id">Game attempt identifier.</param>
    /// <param name="targets">One-based slot identifiers.</param>
    /// <param name="generation">The pairing generation.</param>
    /// <param name="run">Originating game run.</param>
    /// <param name="session">Originating game process.</param>
    /// <param name="count">Number of party members.</param>
    /// <returns>A nickname request.</returns>
    private static TrackerMessage NamingRequest(string id, int[] targets, int generation = 1, string run = _activeRunId, string session = _nicknameSession, int count = 2)
    {
        var payload = new { Id = id, Generation = generation, SessionId = session, Members = Enumerable.Range(1, count).Select(slot => new { Slot = slot }), Targets = targets };
        return TrackerMessageFactory.CreateEvent(TrackerEvents.NicknameRequested, 3, payload, run);
    }

    /// <summary>
    /// Encodes a game-side disposition for one member of a pair.
    /// </summary>
    /// <param name="id">The local attempt identifier.</param>
    /// <param name="outcome">The game decision.</param>
    /// <param name="slot">One-based member index.</param>
    /// <param name="remember">Whether this edit was approved for learning.</param>
    /// <returns>The completion event.</returns>
    private static TrackerMessage NamingDecision(string id, string outcome, int slot, bool remember)
    {
        var edits = new[] { new { Slot = slot, Value = _nicknameEdit, Remember = remember } };
        return TrackerMessageFactory.CreateEvent(TrackerEvents.NicknameCompleted, 4, new { SessionId = _nicknameSession, Id = id, Outcome = outcome, Edits = edits }, _activeRunId);
    }

    /// <summary>
    /// Simulates an authenticated provider with an optional cancellable wait.
    /// </summary>
    private sealed class TestExchange : INicknameExchange
    {
        /// <summary>
        /// Gets whether naming is enabled.
        /// </summary>
        public bool Enabled => true;

        /// <summary>
        /// Gets the authenticated app or null while disconnected.
        /// </summary>
        public string? ConnectedApp { get; private set; } = _nicknameApp;

        /// <summary>
        /// Gets the active pairing generation.
        /// </summary>
        public int Generation { get; private set; } = 1;

        /// <summary>
        /// Gets the private provider settings used to exercise the game projection.
        /// </summary>
        public NicknameSettings Settings { get; } = new() { Memory = NicknameMemory.InvalidOnly, Replacements = [new(_nicknameRaw, _nicknameValue)] };

        /// <summary>
        /// Gets the provider status to return on a completed request.
        /// </summary>
        public NicknameReplyStatus Status { get; init; } = NicknameReplyStatus.Suggested;

        /// <summary>
        /// Gets the requests received by the provider.
        /// </summary>
        public Channel<NicknameRequest> Requests { get; } = Channel.CreateUnbounded<NicknameRequest>();

        /// <summary>
        /// Gets the decisions received by the provider.
        /// </summary>
        public Channel<NicknameCompletion> Completions { get; } = Channel.CreateUnbounded<NicknameCompletion>();

        /// <summary>
        /// Gets the signal for a cancelled pending request.
        /// </summary>
        public TaskCompletionSource Cancelled { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        /// <summary>
        /// Gets or sets whether to wait for cancellation.
        /// </summary>
        public bool Delay { get; set; }

        /// <summary>
        /// Signals a live connection change.
        /// </summary>
        public event Action? Changed;

        /// <summary>
        /// Publishes an updated provider status.
        /// </summary>
        /// <param name="online">Whether a provider has connected.</param>
        /// <param name="generation">The new pairing generation.</param>
        public void SetConnection(bool online, int generation)
        {
            ConnectedApp = online ? _nicknameApp : null;
            Generation = generation;
            Changed?.Invoke();
        }

        /// <summary>
        /// Simulates a response or an app which never replies.
        /// </summary>
        /// <param name="request">The attempt received from the bridge.</param>
        /// <param name="cancellationToken">The signal to stop waiting for names.</param>
        /// <returns>The configured response after any delay.</returns>
        public async Task<NicknameReply> RequestAsync(NicknameRequest request, CancellationToken cancellationToken)
        {
            Requests.Writer.TryWrite(request);
            if (Delay)
            {
                try
                {
                    await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                {
                    Cancelled.TrySetResult();
                    throw;
                }
            }

            if (Status != NicknameReplyStatus.Suggested)
                return new(Status, []);

            NicknameSuggestion[] names = [.. request.Targets.Select(slot => slot == 1 ? new NicknameSuggestion(1, _nicknameRaw, _nicknameValue, true) : new NicknameSuggestion(2, _nicknameJam, _nicknameJam, false))];
            return new(NicknameReplyStatus.Suggested, names);
        }

        /// <summary>
        /// Records a final decision for the test to inspect.
        /// </summary>
        /// <param name="completion">The slots, outcome and approved edits.</param>
        /// <param name="cancellationToken">The signal to stop recording decisions.</param>
        /// <returns>Completion when the decision is available.</returns>
        public Task CompleteAsync(NicknameCompletion completion, CancellationToken cancellationToken)
        {
            Completions.Writer.TryWrite(completion);
            return Task.CompletedTask;
        }
    }
}
