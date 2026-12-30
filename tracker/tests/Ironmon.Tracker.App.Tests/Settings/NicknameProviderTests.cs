using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using Ironmon.Tracker.App.Nicknames;
using Ironmon.Tracker.Connection.Knowledge;
using Ironmon.Tracker.Connection.Nicknames;
using Ironmon.Tracker.Connection.Transport;
using Ironmon.Tracker.Protocol.Connection;
using Ironmon.Tracker.Protocol.Nicknames;
using Ironmon.Tracker.Protocol.Transport;

namespace Ironmon.Tracker.App.Tests.Settings;

/// <summary>
/// Exercises the actual protected profile, listener lifetime and pairing independently of game state.
/// </summary>
public sealed class NicknameProviderTests : IDisposable
{
    private const string Suggestion = "ProfessorPancakes";
    private const string Replacement = "Pancakes";
    private const string AppName = "Breakfast Club";
    private const string Attempt = "pair";
    private const string SuggestionKind = "suggestion";
    private const string Skipped = "skipped";
    private const string _version = "test";
    private const string _run = "pair-run";
    private const string _session = "pair-session";
    private const string _online = "online";
    private const string _provider = "provider";
    private const string _generation = "generation";
    private const string _request = "request";
    private const string _id = "id";
    private const string _result = "result";
    private const string _suggested = "suggested";
    private const string _secondName = "Jam";
    private const string _editedName = "Muffin";
    private readonly DirectoryInfo _root = Directory.CreateTempSubdirectory();

    /// <summary>
    /// Creates an isolated tracker storage directory.
    /// </summary>
    public NicknameProviderTests()
    {
    }

    /// <summary>
    /// Removes only the test's temporary profile after all listeners close.
    /// </summary>
    public void Dispose()
        => _root.Delete(true);

    /// <summary>
    /// Carries a pair from a game socket through the protected provider and back to the game.
    /// </summary>
    /// <returns>Completion after the app receives its receipt and the approved correction is on disk.</returns>
    [Fact]
    public async Task GamePairRoundTripsThroughAuthenticatedProvider()
    {
        using CancellationTokenSource deadline = new(TimeSpan.FromSeconds(15));
        CancellationToken token = deadline.Token;
        TrackerKnowledgeOptions storage = new(_root.FullName);
        await using NicknameProvider provider = new(storage);
        await provider.StartAsync();
        NicknameSettings preferences = new() { Sharing = NicknameFields.Level, Replacements = [new(Suggestion, Replacement)] };
        Assert.True(await provider.SaveSettingsAsync(preferences));
        Assert.True(await provider.SetEnabledAsync(true));
        Assert.True(NicknameProtocol.TryParseSetupCode(provider.GetSetupCode(), out int port, out byte[] key));
        await using TrackerConnectionService tracker = new(new(0, _version, false, TimeSpan.FromSeconds(5)), new(), new(), new(), new(storage), new(storage), new(storage), nicknames: provider);
        tracker.Start();
        using TcpClient game = new();
        await game.ConnectAsync(IPAddress.Loopback, tracker.BoundPort, token);
        using TrackerMessageReader incoming = new(game.GetStream(), leaveOpen: true);
        await using TrackerMessageWriter outgoing = new(game.GetStream(), leaveOpen: true);
        GameHandshakePayload hello = new(_version, _version, true, false, _root.FullName, _run, null)
        {
            ManagementProtocolVersion = RunManagementProtocol.Version,
            SessionId = _session,
            NicknameProtocolVersion = 1
        };

        await outgoing.WriteAsync(TrackerMessageFactory.CreateEvent(TrackerEvents.GameConnected, 0, hello, _run), token);
        TrackerMessage handshake = await ReadGameEventAsync(incoming, TrackerEvents.TrackerConnected, token);
        Assert.False(handshake.Payload.GetProperty(TrackerEvents.NicknameSettings).GetProperty(_online).GetBoolean());
        TrackerMessage initial = Assert.IsType<TrackerMessage>(await incoming.ReadAsync(token));
        await outgoing.WriteAsync(TrackerMessageFactory.CreateResponse(initial.RequestId!, new GameCurrentStatePayload(true, _run, null, 1), _run), token);
        using TcpClient app = new();
        await app.ConnectAsync(IPAddress.Loopback, port, token);
        NetworkStream stream = app.GetStream();
        Assert.Equal(NicknameHandshakeResult.Accepted, await NicknameProtocol.AuthenticateAsync(stream, key, AppName, token));
        using StreamReader reader = new(stream);
        TrackerMessage online = await ReadGameEventAsync(incoming, TrackerEvents.NicknameSettings, token);
        Assert.True(online.Payload.GetProperty(_online).GetBoolean());
        Assert.Equal(AppName, online.Payload.GetProperty(_provider).GetString());
        int generation = online.Payload.GetProperty(_generation).GetInt32();
        int[] targets = [1, 2];
        var members = new[] { new { slot = 1, level = 12, species = Suggestion }, new { slot = 2, level = 15, species = _secondName } };
        var attempt = new { session_id = _session, id = Attempt, generation, targets, members };
        await outgoing.WriteAsync(TrackerMessageFactory.CreateEvent(TrackerEvents.NicknameRequested, 2, attempt, _run), token);
        JsonElement request = JsonElement.Parse(Assert.IsType<string>(await reader.ReadLineAsync(token)));
        string id = Assert.IsType<string>(request.GetProperty(_id).GetString());
        Assert.NotEqual(Attempt, id);
        var shared = new[] { new { slot = 1, level = 12 }, new { slot = 2, level = 15 } };
        var expected = new { type = _request, id, targets, members = shared, max_length = 16, response_seconds = preferences.ResponseSeconds };
        Assert.True(JsonElement.DeepEquals(TrackerJson.SerializePayload(expected), request));
        var suggestions = new[] { new { slot = 2, name = _secondName }, new { slot = 1, name = Suggestion } };
        string reply = JsonSerializer.Serialize(new { type = SuggestionKind, id, names = suggestions });
        await stream.WriteAsync(Encoding.UTF8.GetBytes(reply + '\n'), token);
        TrackerMessage result = await ReadGameEventAsync(incoming, TrackerEvents.NicknameResult, token);
        var names = new[] { new { slot = 1, raw = Suggestion, value = Replacement, saved = true }, new { slot = 2, raw = _secondName, value = _secondName, saved = false } };
        var displayed = new { session_id = _session, id = Attempt, generation, status = _suggested, names };
        Assert.Equal(_run, result.RunId);
        Assert.True(JsonElement.DeepEquals(TrackerJson.SerializePayload(displayed), result.Payload));
        var edits = new[] { new { slot = 1, value = Replacement, remember = false }, new { slot = 2, value = _editedName, remember = true } };
        var applied = new { session_id = _session, id = Attempt, outcome = NicknameCompletion.Applied, edits };
        await outgoing.WriteAsync(TrackerMessageFactory.CreateEvent(TrackerEvents.NicknameCompleted, 3, applied, _run), token);
        JsonElement receipt = JsonElement.Parse(Assert.IsType<string>(await reader.ReadLineAsync(token)));
        var acknowledgement = new { type = _result, id, status = NicknameCompletion.Applied, slots = targets };
        Assert.True(JsonElement.DeepEquals(TrackerJson.SerializePayload(acknowledgement), receipt));
        NicknameProfile saved = await new NicknameProfileStore(storage).LoadAsync();
        Assert.Contains(new NicknameReplacement(_secondName, _editedName), saved.Settings.Replacements);
    }

    /// <summary>
    /// Verifies opt-in setup, real authentication, pause, restoration and revocation without a game.
    /// </summary>
    /// <returns>Completion of the two independent application lifetimes.</returns>
    [Fact]
    public async Task ReopensProtectedSettingsAndRevokesOnlyPairingData()
    {
        TrackerKnowledgeOptions storage = new(_root.FullName);
        NicknameSettings preferences = new()
        {
            AutomaticApply = true,
            ResponseSeconds = 12,
            Sharing = NicknameFields.Basic | NicknameFields.Nature,
            Replacements = [new(Suggestion, Replacement)]
        };
        string code;
        await using (NicknameProvider first = new(storage))
        {
            await first.StartAsync();
            Assert.False(first.Enabled);
            Assert.False(first.Listening);
            Assert.Null(first.GetSetupCode());
            Assert.True(await first.SaveSettingsAsync(preferences));
            Assert.False(first.Listening);
            Assert.True(await first.SetEnabledAsync(true));
            code = Assert.IsType<string>(first.GetSetupCode());
            Assert.True(NicknameProtocol.TryParseSetupCode(code, out int port, out byte[] key));
            using TcpClient app = new();
            await app.ConnectAsync(IPAddress.Loopback, port);
            Assert.Equal(NicknameHandshakeResult.Accepted, await NicknameProtocol.AuthenticateAsync(app.GetStream(), key, AppName));
            using CancellationTokenSource timeout = new(TimeSpan.FromSeconds(5));
            while (first.PairedApp is null)
                await Task.Delay(10, timeout.Token);

            Assert.Equal(AppName, first.ConnectedApp);
            Assert.True(await first.SetEnabledAsync(false));
            Assert.Null(first.ConnectedApp);
            Assert.False(first.Listening);
            Assert.True(await first.SetEnabledAsync(true));
            Assert.Equal(code, first.GetSetupCode());
            byte[] encrypted = await File.ReadAllBytesAsync(Path.Combine(_root.FullName, NicknameProfileStore.FileName));
            Assert.DoesNotContain(Suggestion, Encoding.UTF8.GetString(encrypted));
            Assert.Equal(-1, encrypted.AsSpan().IndexOf(key));
        }

        await using NicknameProvider second = new(storage);
        await second.StartAsync();
        Assert.True(second.Listening);
        Assert.Equal(code, second.GetSetupCode());
        Assert.Equal(AppName, second.PairedApp);
        Assert.Equal(preferences.Sharing, second.Settings.Sharing);
        Assert.Equal(preferences.ResponseSeconds, second.Settings.ResponseSeconds);
        Assert.Equal(preferences.Replacements[0], Assert.Single(second.Settings.Replacements));
        Assert.True(await second.ReplaceCodeAsync());
        Assert.NotEqual(code, second.GetSetupCode());
        Assert.Null(second.PairedApp);
        Assert.Empty(second.Settings.Replacements);
        Assert.True(second.Settings.AutomaticApply);
        Assert.Equal(preferences.Sharing, second.Settings.Sharing);
        Assert.True(NicknameProtocol.TryParseSetupCode(code, out int oldPort, out byte[] oldKey));
        using TcpClient stale = new();
        await stale.ConnectAsync(IPAddress.Loopback, oldPort);
        Assert.Equal(NicknameHandshakeResult.InvalidKey, await NicknameProtocol.AuthenticateAsync(stale.GetStream(), oldKey, AppName));
    }

    /// <summary>
    /// Learns corrections only after application and isolates them from a new pairing.
    /// </summary>
    /// <returns>Completion after the saved correction is verified through the socket and on disk.</returns>
    [Fact]
    public async Task AppliedEditsAreScopedToTheCurrentPairingAndUsedOnlyWhenEnabled()
    {
        TrackerKnowledgeOptions storage = new(_root.FullName);
        await using NicknameProvider provider = new(storage);
        Assert.True(await provider.SetEnabledAsync(true));
        Assert.True(NicknameProtocol.TryParseSetupCode(provider.GetSetupCode(), out int port, out byte[] key));
        using CancellationTokenSource deadline = new(TimeSpan.FromSeconds(15));
        CancellationToken token = deadline.Token;
        using TcpClient app = new();
        await app.ConnectAsync(IPAddress.Loopback, port, token);
        NetworkStream stream = app.GetStream();
        using StreamReader reader = new(stream);
        Assert.Equal(NicknameHandshakeResult.Accepted, await NicknameProtocol.AuthenticateAsync(stream, key, AppName, token));
        NicknameRequest request = new(Attempt, provider.Generation, TrackerJson.SerializePayload(new[] { new { slot = 1 } }), [1]);
        NicknameReplacement edit = new(Suggestion, Replacement);
        NicknameCompletion completion = new(Attempt, provider.Generation, NicknameCompletion.Applied, [edit]);
        NicknameSuggestion original = await RequestNameAsync(provider, request, stream, reader, token);
        Assert.False(original.Replaced);
        await provider.CompleteAsync(completion with { Outcome = Skipped }, token);
        Assert.NotNull(await reader.ReadLineAsync(token));
        Assert.Empty(provider.Settings.Replacements);
        await RequestNameAsync(provider, request, stream, reader, token);
        await provider.CompleteAsync(completion, token);
        Assert.NotNull(await reader.ReadLineAsync(token));
        Assert.Equal(edit, Assert.Single(provider.Settings.Replacements));
        NicknameProfile saved = await new NicknameProfileStore(storage).LoadAsync();
        Assert.Equal(edit, Assert.Single(saved.Settings.Replacements));
        NicknameSuggestion learned = await RequestNameAsync(provider, request, stream, reader, token);
        Assert.Equal(new NicknameSuggestion(1, Suggestion, Replacement, true), learned);
        await provider.CompleteAsync(completion with { Replacements = [] }, token);
        Assert.NotNull(await reader.ReadLineAsync(token));
        Assert.True(await provider.SaveSettingsAsync(provider.Settings with { UseReplacements = false }));
        Assert.Equal(original with { Prior = Replacement }, await RequestNameAsync(provider, request, stream, reader, token));
        Assert.True(await provider.ReplaceCodeAsync());
        await provider.CompleteAsync(completion, token);
        Assert.Empty(provider.Settings.Replacements);
        Assert.Equal(NicknameReplyStatus.Unavailable, (await provider.RequestAsync(request, token)).Status);
    }

    /// <summary>
    /// Merges a stale settings edit with the current pairing's learned names and rejects edits after revocation.
    /// </summary>
    /// <returns>Completion of the settings and profile updates.</returns>
    [Fact]
    public async Task SettingsMergeLearnedRulesWithoutRestoringDeletedOrRevokedRules()
    {
        const string waffles = "Waffles";
        const string toast = "Toast";
        const string syrup = "Syrup";
        await using NicknameProvider provider = new(new(_root.FullName));
        Assert.True(await provider.SetEnabledAsync(true));
        int generation = provider.Generation;
        NicknameSettings previous = new() { Replacements = [new(Suggestion, Replacement), new(waffles, toast)] };
        Assert.True(await provider.SaveSettingsAsync(previous));
        NicknameReplacement changed = new(Suggestion, waffles);
        NicknameReplacement added = new(toast, syrup);
        await provider.CompleteAsync(new(Attempt, generation, NicknameCompletion.Applied, [changed, added]), CancellationToken.None);
        Assert.Equal<NicknameReplacement>([changed, previous.Replacements[1], added], provider.Settings.Replacements);
        NicknameSettings unrelated = previous with { Attempts = 5 };
        Assert.True(await provider.SaveSettingsAsync(unrelated, previous, generation));
        Assert.Equal(5, provider.Settings.Attempts);
        Assert.Equal<NicknameReplacement>([changed, previous.Replacements[1], added], provider.Settings.Replacements);
        NicknameSettings removed = unrelated with { Replacements = [previous.Replacements[0]] };
        Assert.True(await provider.SaveSettingsAsync(removed, unrelated, generation));
        Assert.Equal<NicknameReplacement>([changed, added], provider.Settings.Replacements);
        NicknameReplacement manual = new(Suggestion, syrup);
        Assert.True(await provider.SaveSettingsAsync(removed with { Replacements = [manual] }, removed, generation));
        Assert.Equal<NicknameReplacement>([manual, added], provider.Settings.Replacements);
        Assert.True(await provider.ReplaceCodeAsync());
        Assert.False(await provider.SaveSettingsAsync(unrelated, previous, generation));
        Assert.Empty(provider.Settings.Replacements);
    }

    /// <summary>
    /// Confirms reserved and occupied ports cannot replace a working endpoint and a saved conflict stays visible.
    /// </summary>
    /// <returns>Completion of the binding and recovery checks.</returns>
    [Fact]
    public async Task BusyPortRetainsExistingEndpointAndSavedPort()
    {
        TrackerKnowledgeOptions storage = new(_root.FullName);
        using TcpListener busy = new(IPAddress.Loopback, 0) { ExclusiveAddressUse = true };
        busy.Start();
        int port = ((IPEndPoint)busy.LocalEndpoint).Port;
        await using (NicknameProvider provider = new(storage))
        {
            Assert.True(await provider.SetEnabledAsync(true));
            string? before = provider.GetSetupCode();
            Assert.False(await provider.SetPortAsync(TrackerProtocol.Port));
            Assert.Equal(NicknameProvider.ReservedPort, provider.Error);
            provider.DismissPortError();
            Assert.Null(provider.Error);
            Assert.False(await provider.SetPortAsync(port));
            Assert.Equal(NicknameProvider.PortUnavailable, provider.Error);
            provider.DismissPortError();
            Assert.Null(provider.Error);
            Assert.Equal(before, provider.GetSetupCode());
            busy.Stop();
            Assert.True(await provider.SetPortAsync(port));
            Assert.Null(provider.Error);
        }

        using TcpListener conflict = new(IPAddress.Loopback, port) { ExclusiveAddressUse = true };
        conflict.Start();
        await using NicknameProvider restarted = new(storage);
        await restarted.StartAsync();
        Assert.Equal(port, restarted.Port);
        Assert.False(await restarted.SetPortAsync(0));
        Assert.Equal(NicknameProvider.InvalidPort, restarted.Error);
        restarted.DismissPortError();
        Assert.Equal(NicknameProvider.PortUnavailable, restarted.Error);
        Assert.False(restarted.Listening);
        conflict.Stop();
        Assert.True(await restarted.SetPortAsync(port));
        Assert.True(restarted.Listening);
    }

    /// <summary>
    /// Confirms an unreadable profile stays untouched until explicit replacement.
    /// </summary>
    /// <returns>Completion of corruption recovery and the next launch.</returns>
    [Fact]
    public async Task DamagedProfileRequiresExplicitReset()
    {
        TrackerKnowledgeOptions storage = new(_root.FullName);
        string file = Path.Combine(_root.FullName, NicknameProfileStore.FileName);
        byte[] broken = [3, 5, 9];
        await File.WriteAllBytesAsync(file, broken);
        await using NicknameProvider provider = new(storage);
        await provider.StartAsync();
        Assert.Equal(NicknameProvider.LoadError, provider.Error);
        Assert.False(await provider.SetEnabledAsync(true));
        Assert.False(await provider.SetPortAsync(0));
        Assert.Equal(NicknameProvider.LoadError, provider.Error);
        Assert.Equal(broken, await File.ReadAllBytesAsync(file));
        Assert.True(await provider.ReplaceCodeAsync());
        Assert.Null(provider.Error);
        Assert.False(provider.Enabled);
        Assert.NotEqual(broken, await File.ReadAllBytesAsync(file));
    }

    /// <summary>
    /// Receives the next game event, ignoring the management heartbeat.
    /// </summary>
    /// <param name="reader">Incoming tracker frames on the game socket.</param>
    /// <param name="expected">The expected event name.</param>
    /// <param name="cancellationToken">Limits stalled test traffic.</param>
    /// <returns>The next non-heartbeat event.</returns>
    private static async Task<TrackerMessage> ReadGameEventAsync(TrackerMessageReader reader, string expected, CancellationToken cancellationToken)
    {
        TrackerMessage message;
        do
        {
            message = Assert.IsType<TrackerMessage>(await reader.ReadAsync(cancellationToken));
        } while (message.Event == RunManagementProtocol.HeartbeatEvent);

        Assert.Equal(expected, message.Event);
        return message;
    }

    /// <summary>
    /// Exchanges the same original suggestion over the authenticated socket.
    /// </summary>
    /// <param name="provider">The tracker profile and listener.</param>
    /// <param name="request">A single-slot attempt.</param>
    /// <param name="stream">The authenticated app connection.</param>
    /// <param name="reader">Reader for tracker messages.</param>
    /// <param name="cancellationToken">Limits stalled test traffic.</param>
    /// <returns>The sole proposed name after applying the current edit policy.</returns>
    private static async Task<NicknameSuggestion> RequestNameAsync(NicknameProvider provider, NicknameRequest request, NetworkStream stream, StreamReader reader, CancellationToken cancellationToken)
    {
        Task<NicknameReply> pending = provider.RequestAsync(request, cancellationToken);
        Assert.NotNull(await reader.ReadLineAsync(cancellationToken));
        string reply = JsonSerializer.Serialize(new { type = SuggestionKind, id = request.Id, names = new[] { new { slot = 1, name = Suggestion } } });
        await stream.WriteAsync(Encoding.UTF8.GetBytes(reply + '\n'), cancellationToken);
        return Assert.Single((await pending).Suggestions);
    }
}
