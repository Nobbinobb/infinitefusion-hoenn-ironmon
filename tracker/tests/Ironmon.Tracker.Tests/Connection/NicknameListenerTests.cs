using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using Ironmon.Tracker.Connection.Nicknames;
using Ironmon.Tracker.Protocol.Nicknames;

namespace Ironmon.Tracker.Tests.Connection;

/// <summary>
/// Exercises the nickname setup and handshake over real loopback sockets without a game.
/// </summary>
public sealed class NicknameListenerTests
{
    private const string _appName = "Pokémon Names";
    private const string _type = "type";
    private const string _challenge = "challenge";
    private const string _hello = "hello";
    private const string _version = "version";
    private const string _accepted = "accepted";
    private const string _acceptedWithRequest = "{\"type\":\"accepted\"}\n{\"type\":\"request\",\"id\":\"first\"}\n";
    private const string _firstRequest = "{\"type\":\"request\",\"id\":\"first\"}";
    private const string _error = "error";
    private const string _invalidKey = "invalid_key";
    private const string _invalidGreeting = "invalid_greeting";
    private const string _unsupportedVersion = "unsupported_version";
    private const string _futureGreeting = "{\"type\":\"hello\",\"version\":2}\n";
    private const string _invalidName = "{\"type\":\"hello\",\"version\":1,\"name\":\"bad\\nname\"}\n";
    private const string _unexpectedCommand = "{\"type\":\"request\"}\n";
    private const string _oldCode = "IM0-";
    private const string _codePrefix = "IM1-";
    private const string _leadingZero = "0";
    private const string _attempt = "pair";
    private const string _otherAttempt = "next";
    private const string _blueBerry = "Blue_Berry";
    private const string _replacement = "Blueberry";
    private const string _jam = "Jam";
    private const string _species = "Pikachu";
    private const string _private = "private";
    private const string _request = "request";
    private const string _result = "result";
    private const string _suggestion = "suggestion";
    private const string _rerolled = "rerolled";
    private const string _individualReply = "{\"type\":\"suggestion\",\"id\":\"next\",\"names\":[{\"slot\":2,\"name\":\"Jam\"}]}\n";
    private const string _stale = "{\"type\":\"pass\",\"id\":\"pair\"}\n";
    private const string _malformed = "{\"type\":\"suggestion\",\"id\":\"pair\",\"names\":[{\"slot\":1,\"name\":\"Toast\"}]}\n";
    private const string _duplicate = "{\"type\":\"suggestion\",\"id\":\"pair\",\"names\":[{\"slot\":1,\"name\":\"Toast\"},{\"slot\":1,\"name\":\"Toast\"}]}\n";
    private const string _hidden = "{\"type\":\"suggestion\",\"id\":\"pair\",\"names\":[{\"slot\":1,\"name\":\"bad\\nname\"},{\"slot\":2,\"name\":\"Toast\"}]}\n";
    private const string _empty = "{\"type\":\"suggestion\",\"id\":\"pair\",\"names\":[{\"slot\":1,\"name\":\" \"},{\"slot\":2,\"name\":\"Toast\"}]}\n";
    private static readonly JsonElement _members = TrackerJson.SerializePayload(new[]
    {
        new { slot = 1, species = _species, form = 0, level = 12, fusion = false, moves = _private, ability = _private },
        new { slot = 2, species = _species, form = 1, level = 14, fusion = true, moves = _private, ability = _private }
    });
    private static readonly TimeSpan _timeout = TimeSpan.FromSeconds(15);
    private readonly byte[] _key = RandomNumberGenerator.GetBytes(NicknameProtocol.KeySize);

    /// <summary>
    /// Creates an isolated pairing key for the test.
    /// </summary>
    public NicknameListenerTests()
    {
    }

    /// <summary>
    /// Checks the URL-safe credential format, including a key containing the separator character.
    /// </summary>
    [Fact]
    public void SetupCodeRoundTripsAndRejectsUnsupportedOrPartialCredentials()
    {
        byte[] key = [.. Enumerable.Repeat((byte)251, NicknameProtocol.KeySize)];
        string code = NicknameProtocol.CreateSetupCode(IPEndPoint.MaxPort, key);
        Assert.True(NicknameProtocol.TryParseSetupCode(code, out int port, out byte[] decoded));
        Assert.Equal(IPEndPoint.MaxPort, port);
        Assert.Equal(key, decoded);
        Assert.False(NicknameProtocol.IsValidAppName(code));
        Assert.False(NicknameProtocol.IsValidAppName(_appName + '\n'));
        Assert.False(NicknameProtocol.IsValidAppName(new string('A', NicknameProtocol.MaxAppNameLength + 1)));
        Assert.False(NicknameProtocol.TryParseSetupCode(code.Replace(_codePrefix, _oldCode), out _, out _));
        Assert.False(NicknameProtocol.TryParseSetupCode(code[..^1], out _, out _));
        Assert.False(NicknameProtocol.TryParseSetupCode(code + '=', out _, out _));
        Assert.False(NicknameProtocol.TryParseSetupCode(code.Insert(_codePrefix.Length, _leadingZero), out _, out _));
        Assert.Throws<ArgumentOutOfRangeException>(() => NicknameProtocol.CreateSetupCode(0, key));
        Assert.Throws<ArgumentOutOfRangeException>(() => NicknameProtocol.CreateSetupCode(1, key[1..]));
    }

    /// <summary>
    /// Checks that simultaneous valid proofs cannot both claim the single app slot.
    /// </summary>
    /// <returns>Completion after both apps receive their decisions.</returns>
    [Fact]
    public async Task ConcurrentClientsCanOnlyClaimOneSlot()
    {
        using CancellationTokenSource deadline = new(_timeout);
        await using NicknameListener listener = new();
        await listener.StartAsync(0, _key);
        using TcpClient first = new();
        using TcpClient second = new();
        Task<NicknameHandshakeResult> left = ConnectAsync(first, listener.Port, _key, deadline.Token);
        Task<NicknameHandshakeResult> right = ConnectAsync(second, listener.Port, _key, deadline.Token);
        NicknameHandshakeResult[] results = await Task.WhenAll(left, right);
        Assert.Contains(NicknameHandshakeResult.Accepted, results);
        Assert.Contains(NicknameHandshakeResult.Busy, results);
        Assert.Equal(_appName, listener.ConnectedApp);
    }

    /// <summary>
    /// Checks that a caller can cancel a pending server handshake after sending the challenge.
    /// </summary>
    /// <returns>Completion after cancellation interrupts the server's wait for a greeting.</returns>
    [Fact]
    public async Task ServerCanCancelPendingGreetingAfterSendingChallenge()
    {
        using CancellationTokenSource deadline = new(_timeout);
        using CancellationTokenSource cancellation = new();
        using TcpListener server = new(IPAddress.Loopback, 0);
        server.Start();
        using TcpClient client = new();
        await client.ConnectAsync((IPEndPoint)server.LocalEndpoint, deadline.Token);
        using TcpClient peer = await server.AcceptTcpClientAsync(deadline.Token);
        using StreamReader reader = new(client.GetStream());
        Task<bool> handshake = NicknameProtocol.AcceptAsync(peer.GetStream(), _key, _ => true, cancellation.Token);
        Assert.NotNull(await reader.ReadLineAsync(deadline.Token));
        await cancellation.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => handshake);
    }

    /// <summary>
    /// Checks the wire exchange, rejects a competing app and a reused proof, then admits a fresh greeting.
    /// </summary>
    /// <returns>Completion after the second connection is established.</returns>
    [Fact]
    public async Task HandshakeUsesFreshChallengeAndReleasesSlotOnEof()
    {
        using CancellationTokenSource deadline = new(_timeout);
        await using NicknameListener listener = new();
        await listener.StartAsync(0, _key);
        Assert.True(listener.IsListening);
        Assert.Null(listener.ConnectedApp);
        byte[] greeting;
        TaskCompletionSource disconnected = new(TaskCreationOptions.RunContinuationsAsynchronously);
        listener.Changed += () =>
        {
            if (listener.ConnectedApp is null)
                disconnected.TrySetResult();
        };

        using (TcpClient client = new())
        {
            await client.ConnectAsync(IPAddress.Loopback, listener.Port, deadline.Token);
            NetworkStream stream = client.GetStream();
            using StreamReader reader = new(stream);
            string? first = await reader.ReadLineAsync(deadline.Token);
            Assert.NotNull(first);
            using JsonDocument challenge = JsonDocument.Parse(first);
            Assert.Equal(_challenge, challenge.RootElement.GetProperty(_type).GetString());
            Assert.Equal(1, challenge.RootElement.GetProperty(_version).GetInt32());
            byte[] nonce = challenge.RootElement.GetProperty(_challenge).GetBytesFromBase64();
            Assert.Equal(32, nonce.Length);
            byte[] proof = HMACSHA256.HashData(_key, nonce);
            string hello = JsonSerializer.Serialize(new { type = _hello, version = 1, name = _appName, proof });
            greeting = Encoding.UTF8.GetBytes(hello + '\n');
            await stream.WriteAsync(greeting, deadline.Token);
            string? reply = await reader.ReadLineAsync(deadline.Token);
            Assert.NotNull(reply);
            using JsonDocument accepted = JsonDocument.Parse(reply);
            Assert.Equal(_accepted, accepted.RootElement.GetProperty(_type).GetString());
            Assert.Equal(_appName, listener.ConnectedApp);
            Assert.All<string>([first, hello, reply], line => Assert.DoesNotContain(Convert.ToBase64String(_key), line));

            using TcpClient second = new();
            Assert.Equal(NicknameHandshakeResult.Busy, await ConnectAsync(second, listener.Port, _key, deadline.Token));
            Assert.Equal(_appName, listener.ConnectedApp);
        }

        await disconnected.Task.WaitAsync(deadline.Token);
        Assert.Null(listener.ConnectedApp);
        await ExpectErrorAsync(listener.Port, greeting, _invalidKey, deadline.Token);
        using TcpClient reconnect = new();
        Assert.Equal(NicknameHandshakeResult.Accepted, await ConnectAsync(reconnect, listener.Port, _key, deadline.Token));
    }

    /// <summary>
    /// Checks that authentication leaves a request sent with the decision available to the provider.
    /// </summary>
    /// <returns>Completion after the provider reads the intact request.</returns>
    [Fact]
    public async Task ProviderCanReadFirstRequestSentWithAcceptance()
    {
        using CancellationTokenSource deadline = new(_timeout);
        using TcpListener server = new(IPAddress.Loopback, 0);
        server.Start();
        using TcpClient client = new();
        await client.ConnectAsync((IPEndPoint)server.LocalEndpoint, deadline.Token);
        using TcpClient peer = await server.AcceptTcpClientAsync(deadline.Token);
        NetworkStream stream = client.GetStream();
        Task<NicknameHandshakeResult> handshake = NicknameProtocol.AuthenticateAsync(stream, _key, _appName, deadline.Token);
        string challenge = JsonSerializer.Serialize(new { type = _challenge, version = NicknameProtocol.Version, challenge = RandomNumberGenerator.GetBytes(NicknameProtocol.KeySize) });
        await peer.GetStream().WriteAsync(Encoding.UTF8.GetBytes(challenge + '\n'), deadline.Token);
        using StreamReader greetings = new(peer.GetStream());
        Assert.NotNull(await greetings.ReadLineAsync(deadline.Token));
        await peer.GetStream().WriteAsync(Encoding.UTF8.GetBytes(_acceptedWithRequest), deadline.Token);
        Assert.Equal(NicknameHandshakeResult.Accepted, await handshake);
        using StreamReader messages = new(stream);
        Assert.Equal(_firstRequest, await messages.ReadLineAsync(deadline.Token));
    }

    /// <summary>
    /// Checks transactional port binding, idempotent starts, key revocation, pausing and restart.
    /// </summary>
    /// <returns>Completion after a new client authenticates on the saved port.</returns>
    [Fact]
    public async Task BindFailureKeepsCurrentAppWhileRekeyAndPortChangeDisconnectIt()
    {
        using CancellationTokenSource deadline = new(_timeout);
        await using NicknameListener listener = new();
        await listener.StartAsync(0, _key);
        int originalPort = listener.Port;
        using TcpClient initial = new();
        Assert.Equal(NicknameHandshakeResult.Accepted, await ConnectAsync(initial, originalPort, _key, deadline.Token));
        using TcpListener occupied = new(IPAddress.Loopback, 0);
        occupied.Start();
        int unavailable = ((IPEndPoint)occupied.LocalEndpoint).Port;
        await Assert.ThrowsAsync<SocketException>(() => listener.StartAsync(unavailable, _key));
        await listener.StartAsync(originalPort, _key);
        Assert.Equal(originalPort, listener.Port);
        Assert.Equal(_appName, listener.ConnectedApp);

        byte[] replacement = RandomNumberGenerator.GetBytes(NicknameProtocol.KeySize);
        await listener.StartAsync(originalPort, replacement);
        Assert.Equal(0, await initial.GetStream().ReadAsync(new byte[1], deadline.Token));
        Assert.Null(listener.ConnectedApp);
        using TcpClient revoked = new();
        Assert.Equal(NicknameHandshakeResult.InvalidKey, await ConnectAsync(revoked, originalPort, _key, deadline.Token));
        using TcpClient paired = new();
        Assert.Equal(NicknameHandshakeResult.Accepted, await ConnectAsync(paired, originalPort, replacement, deadline.Token));
        await listener.StartAsync(0, replacement);
        Assert.NotEqual(originalPort, listener.Port);
        Assert.Equal(0, await paired.GetStream().ReadAsync(new byte[1], deadline.Token));
        int savedPort = listener.Port;
        using TcpClient moved = new();
        Assert.Equal(NicknameHandshakeResult.Accepted, await ConnectAsync(moved, savedPort, replacement, deadline.Token));
        await listener.StopAsync();
        Assert.False(listener.IsListening);
        Assert.Null(listener.ConnectedApp);
        Assert.Equal(0, await moved.GetStream().ReadAsync(new byte[1], deadline.Token));
        await listener.StartAsync(savedPort, replacement);
        using TcpClient resumed = new();
        Assert.Equal(NicknameHandshakeResult.Accepted, await ConnectAsync(resumed, savedPort, replacement, deadline.Token));
    }

    /// <summary>
    /// Verifies revocation and disposal drain both pending greetings and established sessions.
    /// </summary>
    /// <returns>Completion after the old sockets close and restarting a disposed listener is rejected.</returns>
    [Fact]
    public async Task RekeyAndShutdownClosePendingGreetingsAlongsideTheActiveApp()
    {
        using CancellationTokenSource deadline = new(_timeout);
        await using NicknameListener listener = new();
        await listener.StartAsync(0, _key);
        int port = listener.Port;
        using TcpClient pending = new();
        await pending.ConnectAsync(IPAddress.Loopback, port, deadline.Token);
        using StreamReader reader = new(pending.GetStream());
        Assert.NotNull(await reader.ReadLineAsync(deadline.Token));
        using TcpClient previous = new();
        Assert.Equal(NicknameHandshakeResult.Accepted, await ConnectAsync(previous, port, _key, deadline.Token));

        byte[] replacement = RandomNumberGenerator.GetBytes(NicknameProtocol.KeySize);
        await listener.StartAsync(port, replacement).WaitAsync(deadline.Token);
        using TcpClient current = new();
        Assert.Equal(NicknameHandshakeResult.Accepted, await ConnectAsync(current, port, replacement, deadline.Token));
        Assert.Null(await reader.ReadLineAsync(deadline.Token));
        Assert.Equal(0, await previous.GetStream().ReadAsync(new byte[1], deadline.Token));
        Assert.Equal(_appName, listener.ConnectedApp);

        using TcpClient late = new();
        await late.ConnectAsync(IPAddress.Loopback, port, deadline.Token);
        using StreamReader lateReader = new(late.GetStream());
        Assert.NotNull(await lateReader.ReadLineAsync(deadline.Token));
        await listener.DisposeAsync().AsTask().WaitAsync(deadline.Token);
        Assert.Null(await lateReader.ReadLineAsync(deadline.Token));
        Assert.Equal(0, await current.GetStream().ReadAsync(new byte[1], deadline.Token));
        Assert.Null(listener.ConnectedApp);
        Assert.Equal(0, listener.Port);
        await Assert.ThrowsAsync<ObjectDisposedException>(() => listener.StartAsync(port, replacement));
    }

    /// <summary>
    /// Verifies malformed lines, invalid UTF-8, future versions and excess bytes cannot claim the app slot.
    /// </summary>
    /// <returns>Completion after a valid app connects and an unsolicited command causes a disconnect.</returns>
    [Fact]
    public async Task RejectsMalformedClientsAndClosesOnPostHandshakeCommands()
    {
        using CancellationTokenSource deadline = new(_timeout);
        await using NicknameListener listener = new();
        await listener.StartAsync(0, _key);
        await ExpectErrorAsync(listener.Port, Encoding.UTF8.GetBytes(_futureGreeting), _unsupportedVersion, deadline.Token);
        await ExpectErrorAsync(listener.Port, Encoding.UTF8.GetBytes(_invalidName), _invalidGreeting, deadline.Token);
        await ExpectErrorAsync(listener.Port, [0xff, (byte)'\n'], _invalidGreeting, deadline.Token);
        await ExpectErrorAsync(listener.Port, new byte[NicknameProtocol.MaxLineBytes + 1], _invalidGreeting, deadline.Token);
        Assert.Null(listener.ConnectedApp);

        using TcpClient client = new();
        Assert.Equal(NicknameHandshakeResult.Accepted, await ConnectAsync(client, listener.Port, _key, deadline.Token));
        await client.GetStream().WriteAsync(Encoding.UTF8.GetBytes(_unexpectedCommand), deadline.Token);
        Assert.Equal(0, await client.GetStream().ReadAsync(new byte[1], deadline.Token));
    }

    /// <summary>
    /// Verifies partial greetings time out without blocking an independent valid app.
    /// </summary>
    /// <returns>Completion after the stalled connection times out.</returns>
    [Fact]
    public async Task StalledGreetingExpiresWithoutOccupyingTheAuthenticatedSlot()
    {
        using CancellationTokenSource deadline = new(_timeout);
        await using NicknameListener listener = new();
        await listener.StartAsync(0, _key);
        using TcpClient stalled = new();
        await stalled.ConnectAsync(IPAddress.Loopback, listener.Port, deadline.Token);
        using StreamReader reader = new(stalled.GetStream());
        Assert.NotNull(await reader.ReadLineAsync(deadline.Token));
        using TcpClient valid = new();
        Assert.Equal(NicknameHandshakeResult.Accepted, await ConnectAsync(valid, listener.Port, _key, deadline.Token));
        Assert.Null(await reader.ReadLineAsync(deadline.Token));
        Assert.Equal(_appName, listener.ConnectedApp);
    }

    /// <summary>
    /// Projects every supported field while withholding arbitrary nested data even on full sharing.
    /// </summary>
    [Fact]
    public void FullSharingAllowsOnlyKnownMemberFieldsInTheirExpectedShape()
    {
        const string visible = """
            {"slot":1,"species":"Pikachu","form":1,"level":14,"types":["ELECTRIC"],"fusion":true,
             "gender":"male","nature":"Relaxed","shiny":false,"height":4,"weight":60,
             "egg_groups":["Field","Fairy"],"category":"Mouse","components":["Pikachu","Eevee"]}
            """;
        const string membersField = "members";
        const string malformed = """
            {"slot":2,"types":[{"move":"private"}],"nature":{"ability":"private"},"shiny":1,
             "weight":"private","egg_groups":[["private"]],"components":[null],"moves":[],"ability":"private"}
            """;
        const string input = $"[{visible},{malformed}]";
        const string expected = $"[{visible},{{\"slot\":2}}]";
        using JsonDocument members = JsonDocument.Parse(input);
        NicknameRequest request = new(_attempt, 1, members.RootElement, [1, 2]);
        using JsonDocument result = JsonDocument.Parse(NicknameMessages.Request(request, new() { Sharing = NicknameFields.Full }));
        using JsonDocument permitted = JsonDocument.Parse(expected);
        Assert.True(JsonElement.DeepEquals(permitted.RootElement, result.RootElement.GetProperty(membersField)));
    }

    /// <summary>
    /// Retains only the matching correction for a possible overwrite prompt while automatic replacements are off.
    /// </summary>
    [Fact]
    public void PausedReplacementsPreserveTheOriginalAndProtectSavedEdits()
    {
        NicknameSettings settings = new() { UseReplacements = false, Memory = NicknameMemory.InvalidOnly, Replacements = [new(_blueBerry, _replacement)] };
        JsonElement message = TrackerJson.SerializePayload(new { type = _suggestion, id = _attempt, names = new[] { new { slot = 1, name = _blueBerry } } });
        NicknameSuggestion proposed = Assert.Single(NicknameMessages.Read(message, [1], settings).Suggestions);
        Assert.Equal(new NicknameSuggestion(1, _blueBerry, _blueBerry, false, _replacement), proposed);
        NicknameSuggestion ignored = Assert.Single(NicknameMessages.Read(message, [1], settings with { Memory = NicknameMemory.Never }).Suggestions);
        Assert.Null(ignored.Prior);
    }

    /// <summary>
    /// Sends both members, applies exact replacements and separately settles an individual reroll.
    /// </summary>
    /// <returns>Completion after both requests receive their final results.</returns>
    [Fact]
    public async Task PairAndRerollShareOnlySelectedFieldsAndSettleSlotsExactlyOnce()
    {
        using CancellationTokenSource deadline = new(_timeout);
        CancellationToken token = deadline.Token;
        await using NicknameListener listener = new();
        await listener.StartAsync(0, _key);
        using TcpClient app = new();
        Assert.Equal(NicknameHandshakeResult.Accepted, await ConnectAsync(app, listener.Port, _key, token));
        NetworkStream stream = app.GetStream();
        using StreamReader reader = new(stream);
        NicknameSettings settings = new() { Sharing = NicknameFields.Level, Replacements = [new(_blueBerry, _replacement)] };
        NicknameRequest first = new(_attempt, 1, _members, [1, 2]);
        Task<NicknameReply> pending = listener.RequestAsync(first, settings, token);
        await ExpectLineAsync(reader, new { type = _request, id = _attempt, targets = first.Targets, members = new[] { new { slot = 1, level = 12 }, new { slot = 2, level = 14 } }, max_length = 16, response_seconds = 5 }, token);
        string reply = JsonSerializer.Serialize(new { type = _suggestion, id = _attempt, names = new[] { new { slot = 2, name = _jam }, new { slot = 1, name = _blueBerry } } });
        byte[] line = Encoding.UTF8.GetBytes(reply + '\n');
        await stream.WriteAsync(line.AsMemory(0, 7), token);
        await stream.WriteAsync(line.AsMemory(7), token);
        NicknameReply received = await pending;
        Assert.Equal(NicknameReplyStatus.Suggested, received.Status);
        Assert.Equal(new NicknameSuggestion(1, _blueBerry, _replacement, true), received.Suggestions[0]);
        Assert.Equal(new NicknameSuggestion(2, _jam, _jam, false), received.Suggestions[1]);
        NicknameRequest reroll = first with { Id = _otherAttempt, Targets = [2] };
        Task<NicknameReply> replacement = listener.RequestAsync(reroll, settings with { Sharing = NicknameFields.None }, token);
        await ExpectLineAsync(reader, new { type = _request, id = _otherAttempt, targets = reroll.Targets, members = new[] { new { slot = 1 }, new { slot = 2 } }, max_length = 16, response_seconds = 5 }, token);
        await stream.WriteAsync(Encoding.UTF8.GetBytes(_stale + _individualReply), token);
        Assert.Equal(2, Assert.Single((await replacement).Suggestions).Slot);
        NicknameCompletion settle = new(_attempt, 1, _rerolled, [], [2]);
        await listener.CompleteAsync(settle, token);
        await listener.CompleteAsync(settle, token);
        await listener.CompleteAsync(new(_attempt, 1, NicknameCompletion.Applied, [new(_blueBerry, _replacement)]), token);
        await listener.CompleteAsync(new(_otherAttempt, 1, NicknameCompletion.Applied, []), token);
        await ExpectLineAsync(reader, new { type = _result, id = _attempt, status = _rerolled, slots = new[] { 2 } }, token);
        await ExpectLineAsync(reader, new { type = _result, id = _attempt, status = NicknameCompletion.Applied, slots = new[] { 1 } }, token);
        await ExpectLineAsync(reader, new { type = _result, id = _otherAttempt, status = NicknameCompletion.Applied, slots = new[] { 2 } }, token);
    }

    /// <summary>
    /// Distinguishes a provider pass from incomplete, duplicate, hidden or empty suggestions.
    /// </summary>
    /// <param name="line">One reply for the two-slot attempt.</param>
    /// <param name="expected">Expected game-facing outcome.</param>
    /// <param name="status">Automatic provider notification.</param>
    /// <returns>Completion after the decision reaches the correct provider socket.</returns>
    [Theory]
    [InlineData(_stale, NicknameReplyStatus.Passed, NicknameCompletion.Passed)]
    [InlineData(_malformed, NicknameReplyStatus.Invalid, NicknameCompletion.Rejected)]
    [InlineData(_duplicate, NicknameReplyStatus.Invalid, NicknameCompletion.Rejected)]
    [InlineData(_hidden, NicknameReplyStatus.Invalid, NicknameCompletion.Rejected)]
    [InlineData(_empty, NicknameReplyStatus.Invalid, NicknameCompletion.Rejected)]
    public async Task InvalidOrDeclinedPairDoesNotLeakPartialNames(string line, NicknameReplyStatus expected, string status)
    {
        using CancellationTokenSource deadline = new(_timeout);
        CancellationToken token = deadline.Token;
        await using NicknameListener listener = new();
        await listener.StartAsync(0, _key);
        using TcpClient app = new();
        Assert.Equal(NicknameHandshakeResult.Accepted, await ConnectAsync(app, listener.Port, _key, token));
        NetworkStream stream = app.GetStream();
        using StreamReader reader = new(stream);
        Task<NicknameReply> pending = listener.RequestAsync(new(_attempt, 1, _members, [1, 2]), new(), token);
        string? request = await reader.ReadLineAsync(token);
        Assert.NotNull(request);
        Assert.DoesNotContain(_private, request);
        Assert.Contains(_species, request);
        await stream.WriteAsync(Encoding.UTF8.GetBytes(line), token);
        NicknameReply reply = await pending;
        Assert.Equal(expected, reply.Status);
        Assert.Empty(reply.Suggestions);
        await ExpectLineAsync(reader, new { type = _result, id = _attempt, status, slots = new[] { 1, 2 } }, token);
        Assert.Equal(_appName, listener.ConnectedApp);
    }

    /// <summary>
    /// Releases the active attempt on cancellation, deadline or connection loss.
    /// </summary>
    /// <returns>Completion when all pending callers have been released.</returns>
    [Fact]
    public async Task CancelTimeoutAndDisconnectReleasePendingAttempt()
    {
        using CancellationTokenSource deadline = new(_timeout);
        CancellationToken token = deadline.Token;
        await using NicknameListener listener = new();
        NicknameRequest request = new(_attempt, 1, _members, [2]);
        Assert.Equal(NicknameReplyStatus.Unavailable, (await listener.RequestAsync(request, new(), token)).Status);
        await listener.StartAsync(0, _key);
        using TcpClient app = new();
        Assert.Equal(NicknameHandshakeResult.Accepted, await ConnectAsync(app, listener.Port, _key, token));
        using StreamReader reader = new(app.GetStream());
        using CancellationTokenSource cancel = CancellationTokenSource.CreateLinkedTokenSource(token);
        Task<NicknameReply> first = listener.RequestAsync(request, new(), cancel.Token);
        Assert.NotNull(await reader.ReadLineAsync(token));
        await cancel.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => first);
        await ExpectLineAsync(reader, new { type = _result, id = _attempt, status = NicknameCompletion.Cancelled, slots = new[] { 2 } }, token);
        Task<NicknameReply> timed = listener.RequestAsync(request with { Id = _otherAttempt }, new() { ResponseSeconds = 1 }, token);
        Assert.NotNull(await reader.ReadLineAsync(token));
        await app.GetStream().WriteAsync(Encoding.UTF8.GetBytes(_stale), token);
        Assert.Equal(NicknameReplyStatus.TimedOut, (await timed).Status);
        await ExpectLineAsync(reader, new { type = _result, id = _otherAttempt, status = NicknameCompletion.Timeout, slots = new[] { 2 } }, token);
        Task<NicknameReply> last = listener.RequestAsync(request, new(), token);
        Assert.NotNull(await reader.ReadLineAsync(token));
        await listener.StopAsync();
        Assert.Equal(NicknameReplyStatus.Unavailable, (await last).Status);
    }

    /// <summary>
    /// Checks the exact wire shape without requiring a particular JSON property order.
    /// </summary>
    /// <param name="reader">Reader for the authenticated provider stream.</param>
    /// <param name="expected">Expected JSON fields.</param>
    /// <param name="cancellationToken">Limits a stalled test exchange.</param>
    /// <returns>Completion of the frame assertion.</returns>
    private static async Task ExpectLineAsync(StreamReader reader, object expected, CancellationToken cancellationToken)
    {
        string? line = await reader.ReadLineAsync(cancellationToken);
        Assert.NotNull(line);
        Assert.True(JsonElement.DeepEquals(JsonSerializer.SerializeToElement(expected), JsonElement.Parse(line)), line);
    }

    /// <summary>
    /// Connects an app with the standard client helper.
    /// </summary>
    /// <param name="client">The caller-owned TCP client.</param>
    /// <param name="port">The bound loopback port.</param>
    /// <param name="key">The pairing credential under test.</param>
    /// <param name="cancellationToken">Cancels a stalled connection.</param>
    /// <returns>A task producing the handshake outcome.</returns>
    private static async Task<NicknameHandshakeResult> ConnectAsync(TcpClient client, int port, byte[] key, CancellationToken cancellationToken)
    {
        await client.ConnectAsync(IPAddress.Loopback, port, cancellationToken);
        return await NicknameProtocol.AuthenticateAsync(client.GetStream(), key, _appName, cancellationToken);
    }

    /// <summary>
    /// Sends a raw greeting after the challenge and checks the refusal.
    /// </summary>
    /// <param name="port">The bound loopback port.</param>
    /// <param name="greeting">The complete test input including any terminator.</param>
    /// <param name="error">The expected refusal reason.</param>
    /// <param name="cancellationToken">Cancels stalled I/O.</param>
    /// <returns>A task completing when the rejection is verified.</returns>
    private static async Task ExpectErrorAsync(int port, byte[] greeting, string error, CancellationToken cancellationToken)
    {
        using TcpClient client = new();
        await client.ConnectAsync(IPAddress.Loopback, port, cancellationToken);
        using StreamReader reader = new(client.GetStream());
        Assert.NotNull(await reader.ReadLineAsync(cancellationToken));
        await client.GetStream().WriteAsync(greeting, cancellationToken);
        string? reply = await reader.ReadLineAsync(cancellationToken);
        Assert.NotNull(reply);
        using JsonDocument result = JsonDocument.Parse(reply);
        Assert.Equal(_error, result.RootElement.GetProperty(_type).GetString());
        Assert.Equal(error, result.RootElement.GetProperty(_error).GetString());
    }
}
