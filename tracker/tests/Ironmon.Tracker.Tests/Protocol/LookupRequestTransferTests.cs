using System.Text;

namespace Ironmon.Tracker.Tests.Protocol;

/// <summary>
/// Verifies large obtainability uploads and compatibility with games that only accept single-frame requests.
/// </summary>
public sealed class LookupRequestTransferTests
{
    private const string _request = "archived-availability";
    private const string _run = "completed-run";
    private const string _battle = "first-rival-fight";
    private const string _part = "lookup_request_part";
    private const string _version = "version";
    private const string _index = "index";
    private const string _count = "count";
    private const string _bytes = "uncompressed_bytes";
    private const string _data = "data";
    private const string _text = "Pokémon + \\u002B";

    /// <summary>
    /// Reassembles every authorized lookup command and verifies its exact bytes and routing metadata.
    /// </summary>
    /// <param name="command">The lookup command carrying the worker result.</param>
    /// <returns>The asynchronous wire assertions.</returns>
    [Theory]
    [InlineData(TrackerCommands.PrepareRunLookup)]
    [InlineData(TrackerCommands.DebugPokemonObtainability)]
    [InlineData(TrackerCommands.PokemonObtainability)]
    public async Task LargeLookupReassemblesUnderOriginalRequest(string command)
    {
        TrackerMessage request = TrackerMessageFactory.CreateRequest(_request, command, new { Text = _text, Work = new string('a', TrackerProtocol.MaximumMessageCharacters) }, _run, _battle);
        using MemoryStream wire = new();
        await using TrackerMessageWriter writer = new(wire, leaveOpen: true) { LookupRequestEncoding = TrackerProtocol.LookupRequestEncodingVersion };
        await writer.WriteAsync(request);
        string[] lines = Encoding.UTF8.GetString(wire.ToArray()).Split('\n', StringSplitOptions.RemoveEmptyEntries);
        Assert.True(lines.Length > 1);
        byte[] expected = Encoding.UTF8.GetBytes(request.Payload.GetRawText());
        using MemoryStream restored = new();
        for (int index = 0; index < lines.Length; index++)
        {
            Assert.True(Encoding.UTF8.GetByteCount(lines[index]) <= TrackerProtocol.MaximumMessageCharacters);
            TrackerMessage frame = TrackerMessageCodec.Deserialize(lines[index]);
            Assert.Equal(command, frame.Command);
            Assert.Equal(_run, frame.RunId);
            Assert.Equal(_battle, frame.BattleId);
            Assert.Equal(_request, frame.RequestId);
            JsonElement part = frame.Payload.GetProperty(_part);
            Assert.Equal(TrackerProtocol.LookupRequestEncodingVersion, part.GetProperty(_version).GetInt32());
            Assert.Equal(index, part.GetProperty(_index).GetInt32());
            Assert.Equal(lines.Length, part.GetProperty(_count).GetInt32());
            Assert.Equal(expected.Length, part.GetProperty(_bytes).GetInt32());
            restored.Write(part.GetProperty(_data).GetBytesFromBase64());
        }

        Assert.Equal(expected, restored.ToArray());
    }

    /// <summary>
    /// Sends an escaped lookup result to an older game using equivalent, smaller single-frame JSON.
    /// </summary>
    /// <returns>The asynchronous compatibility assertions.</returns>
    [Fact]
    public async Task OldGameReceivesOneCompactLookupFrame()
    {
        var payload = new { Text = _text, Work = new string('+', 200_000) };
        TrackerMessage request = TrackerMessageFactory.CreateRequest(_request, TrackerCommands.PokemonObtainability, payload, _run);
        Assert.True(TrackerMessageCodec.Serialize(request).Length > TrackerProtocol.MaximumMessageCharacters);
        using MemoryStream wire = new();
        await using TrackerMessageWriter writer = new(wire, leaveOpen: true);
        await writer.WriteAsync(request);
        Assert.True(wire.Length <= TrackerProtocol.MaximumMessageCharacters);
        wire.Position = 0;
        using TrackerMessageReader reader = new(wire, leaveOpen: true);
        TrackerMessage? received = await reader.ReadAsync();
        Assert.NotNull(received);
        Assert.True(JsonElement.DeepEquals(request.Payload, received.Payload));
        Assert.Null(await reader.ReadAsync());
    }

    /// <summary>
    /// Keeps the stream synchronized when a peer cannot receive a particular large request.
    /// </summary>
    /// <param name="command">The request to reject locally.</param>
    /// <param name="encoding">The game-advertised upload encoding.</param>
    /// <returns>The asynchronous framing and recovery assertions.</returns>
    [Theory]
    [InlineData(TrackerCommands.PokemonObtainability, 0)]
    [InlineData(TrackerCommands.CurrentState, TrackerProtocol.LookupRequestEncodingVersion)]
    public async Task OversizedUnsupportedRequestLeavesStreamUsable(string command, int encoding)
    {
        TrackerMessage request = TrackerMessageFactory.CreateRequest(_request, command, new { Work = new string('x', TrackerProtocol.MaximumMessageCharacters) }, _run);
        using MemoryStream wire = new();
        await using TrackerMessageWriter writer = new(wire, leaveOpen: true) { LookupRequestEncoding = encoding };
        TrackerProtocolException error = await Assert.ThrowsAsync<TrackerProtocolException>(() => writer.WriteAsync(request).AsTask());
        Assert.Equal(TrackerErrorCodes.InvalidQuery, error.ErrorCode);
        Assert.Equal(0, wire.Length);
        await writer.WriteAsync(TrackerMessageFactory.CreateRequest(_request, TrackerCommands.CurrentState, new { }, _run));
        wire.Position = 0;
        using TrackerMessageReader reader = new(wire, leaveOpen: true);
        Assert.Equal(TrackerCommands.CurrentState, (await reader.ReadAsync())?.Command);
    }
}
