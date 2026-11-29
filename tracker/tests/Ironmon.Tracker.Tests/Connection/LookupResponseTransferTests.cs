using System.IO.Compression;
using System.Text;

namespace Ironmon.Tracker.Tests.Connection;

/// <summary>
/// Verifies bounded lookup transfer framing and reconstruction over a correlated request session.
/// </summary>
public sealed class LookupResponseTransferTests
{
    private const string _run = "multipart-run";
    private const string _request = "lookup-transfer-test";
    private const string _encoding = "lookup_response_encoding";
    private const int _partBytes = 256 * 1024;

    /// <summary>
    /// Receives the full lookup result, including proof data whose compressed size can exceed a single frame.
    /// </summary>
    /// <param name="randomBytes">The amount of incompressible data to include in the fixture.</param>
    /// <returns>The request and content assertions.</returns>
    [Theory]
    [InlineData(100)]
    [InlineData(1_200_000)]
    public async Task LookupPartsPreserveCompletePayload(int randomBytes)
    {
        using TrackerRequestSession session = new(new());
        using MemoryStream stream = new();
        await using TrackerMessageWriter writer = new(stream, leaveOpen: true);
        session.Connect(writer);
        Task<PokemonObtainabilityResponsePayload> pending = session.SendAsync<RunLookupPreparationRequestPayload, PokemonObtainabilityResponsePayload>(
            TrackerCommands.PrepareRunLookup, new() { Foreground = true }, _run, CancellationToken.None);
        using CancellationTokenSource timeout = new(TimeSpan.FromSeconds(4));
        while (!Encoding.UTF8.GetString(stream.ToArray()).EndsWith(TrackerProtocol.MessageDelimiter))
            await Task.Delay(10, timeout.Token);

        TrackerMessage request = TrackerMessageCodec.Deserialize(Encoding.UTF8.GetString(stream.ToArray()).TrimEnd());
        Assert.Equal(TrackerProtocol.LookupResponseEncodingVersion, request.Payload.GetProperty(_encoding).GetInt32());
        byte[] source = new byte[randomBytes];
        new Random(123).NextBytes(source);
        string proof = Convert.ToBase64String(source);
        byte[] raw = JsonSerializer.SerializeToUtf8Bytes(new { Phase = proof, TotalPairs = 87_076 }, TrackerJson.Options);
        using MemoryStream compressed = new();
        using (ZLibStream compressor = new(compressed, CompressionLevel.Fastest, leaveOpen: true))
            compressor.Write(raw);

        byte[][] parts = [.. compressed.ToArray().Chunk(_partBytes)];
        Assert.Equal(randomBytes > _partBytes, parts.Length > 1);
        for (int index = 0; index < parts.Length; index++)
        {
            TrackerMessage response = CreatePart(request.RequestId!, index, parts.Length, raw.Length, parts[index]);
            string wire = TrackerMessageCodec.Serialize(response);
            Assert.True(Encoding.UTF8.GetByteCount(wire) < TrackerProtocol.MaximumMessageCharacters);
            Assert.True(session.TryComplete(TrackerMessageCodec.Deserialize(wire)));
            if (index + 1 < parts.Length)
                Assert.False(pending.IsCompleted);
        }

        PokemonObtainabilityResponsePayload result = await pending;
        Assert.Equal(proof, result.Phase);
        Assert.Equal(87_076, result.TotalPairs);
    }

    /// <summary>
    /// Rejects out-of-order, oversized and unnegotiated responses before allocating their claimed size.
    /// </summary>
    /// <param name="acceptsParts">Whether this request can receive multipart data.</param>
    /// <param name="index">The first fragment's declared position.</param>
    /// <param name="count">The claimed number of fragments.</param>
    /// <param name="expectedBytes">The declared expanded JSON length.</param>
    /// <returns>The failure assertion.</returns>
    [Theory]
    [InlineData(false, 0, 1, 1)]
    [InlineData(true, 1, 2, 10)]
    [InlineData(true, 0, 65, 10)]
    [InlineData(true, 0, 1, 16 * 1024 * 1024 + 1)]
    [InlineData(true, 0, 2, 1)]
    public async Task MalformedLookupPartsFailTheirRequest(bool acceptsParts, int index, int count, int expectedBytes)
    {
        TrackerPendingResponse pending = new(_run, acceptsParts);
        Assert.True(pending.Accept(CreatePart(_request, index, count, expectedBytes, [1])));
        TrackerProtocolException error = await Assert.ThrowsAsync<TrackerProtocolException>(() => pending.Task);
        Assert.Equal(TrackerErrorCodes.InvalidQuery, error.ErrorCode);
    }

    /// <summary>
    /// Creates a success response carrying the same part envelope as the game.
    /// </summary>
    /// <param name="requestId">The correlated request.</param>
    /// <param name="index">The fragment position.</param>
    /// <param name="count">The fragment count.</param>
    /// <param name="expectedBytes">The expanded payload byte count.</param>
    /// <param name="data">The compressed bytes in this fragment.</param>
    /// <returns>The correlated game response.</returns>
    private static TrackerMessage CreatePart(string requestId, int index, int count, int expectedBytes, byte[] data)
        => TrackerMessageFactory.CreateResponse(requestId, new { LookupResponsePart = new { Version = TrackerProtocol.LookupResponseEncodingVersion, Index = index, Count = count, UncompressedBytes = expectedBytes, Data = data } }, _run);
}
