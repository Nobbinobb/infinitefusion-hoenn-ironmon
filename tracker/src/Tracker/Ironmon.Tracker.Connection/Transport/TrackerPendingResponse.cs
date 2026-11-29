using System.IO.Compression;
using System.Text.Json;

namespace Ironmon.Tracker.Connection.Transport;

/// <summary>
/// Correlates an ordinary game response or the ordered parts of one oversized lookup response.
/// </summary>
/// <remarks>
/// Initializes the pending response for a single request on the current connection.
/// </remarks>
/// <param name="runId">The run identifier requested by the caller.</param>
/// <param name="acceptsLookupParts">Whether this request negotiated multipart lookup delivery.</param>
internal sealed class TrackerPendingResponse(string? runId, bool acceptsLookupParts) : TaskCompletionSource<TrackerMessage>(TaskCreationOptions.RunContinuationsAsynchronously)
{
    private const string _partKey = "lookup_response_part";
    private const string _versionKey = "version";
    private const string _indexKey = "index";
    private const string _countKey = "count";
    private const string _uncompressedBytesKey = "uncompressed_bytes";
    private const string _dataKey = "data";
    private const int _partBytes = 256 * 1024;
    private const int _maximumBytes = 16 * 1024 * 1024;
    private List<byte[]>? _parts;
    private int _expectedBytes;
    private int _partCount;
    private volatile int _receivedPartCount;

    /// <summary>
    /// Waits for the final response while allowing an active multipart transfer to continue across request timeout intervals.
    /// </summary>
    /// <param name="cancellationToken">The token canceling the requesting operation.</param>
    /// <returns>The successful or rejected response envelope.</returns>
    internal async Task<TrackerMessage> WaitForResponseAsync(CancellationToken cancellationToken)
    {
        int previousCount;
        do
        {
            previousCount = _receivedPartCount;
            try
            {
                return await Task.WaitAsync(TimeSpan.FromSeconds(TrackerProtocol.RequestTimeoutSeconds), cancellationToken).ConfigureAwait(false);
            }
            catch (TimeoutException) when (previousCount != _receivedPartCount)
            {
            }
        } while (true);
    }

    /// <summary>
    /// Accepts the next message from the connection's sequential reader and signals completion when all parts arrive.
    /// </summary>
    /// <param name="response">The envelope correlated to this request.</param>
    /// <returns>Whether the message was accepted by this pending request.</returns>
    internal bool Accept(TrackerMessage response)
    {
        if (Task.IsCompleted)
            return false;

        if (response.Success != true)
            return TrySetResult(response);

        if (response.Payload.ValueKind != JsonValueKind.Object || !response.Payload.TryGetProperty(_partKey, out JsonElement part))
            return _parts is null ? TrySetResult(response) : TrySetException(InvalidParts());

        try
        {
            if (!acceptsLookupParts || response.RunId != runId || part.GetProperty(_versionKey).GetInt32() != TrackerProtocol.LookupResponseEncodingVersion)
                return TrySetException(InvalidParts());

            int index = part.GetProperty(_indexKey).GetInt32();
            int count = part.GetProperty(_countKey).GetInt32();
            int bytes = part.GetProperty(_uncompressedBytesKey).GetInt32();
            if (index != (_parts?.Count ?? 0) || count is < 1 or > _maximumBytes / _partBytes || index >= count || bytes is < 1 or > _maximumBytes)
                return TrySetException(InvalidParts());

            if (_parts is null)
            {
                _parts = [];
                _expectedBytes = bytes;
                _partCount = count;
            }

            byte[] data = part.GetProperty(_dataKey).GetBytesFromBase64();
            if (count != _partCount || bytes != _expectedBytes || data.Length is 0 or > _partBytes || (index + 1 < count && data.Length != _partBytes))
                return TrySetException(InvalidParts());

            _parts.Add(data);
            _receivedPartCount = _parts.Count;
            return _parts.Count < count || TrySetResult(response);
        }
        catch (Exception error) when (error is KeyNotFoundException or InvalidOperationException or FormatException)
        {
            return TrySetException(InvalidParts());
        }
    }

    /// <summary>
    /// Reads the complete response on the requesting task, expanding only its declared bounded byte count.
    /// </summary>
    /// <typeparam name="TResponse">The original response payload type.</typeparam>
    /// <param name="response">The successful single envelope or final lookup part.</param>
    /// <returns>The deserialized game-owned response.</returns>
    internal TResponse ReadPayload<TResponse>(TrackerMessage response)
    {
        if (_parts is null)
            return TrackerJson.DeserializePayload<TResponse>(response.Payload);

        try
        {
            using MemoryStream compressed = new(_parts.Sum(part => part.Length));
            foreach (byte[] part in _parts)
                compressed.Write(part);

            compressed.Position = 0;
            using ZLibStream inflater = new(compressed, CompressionMode.Decompress);
            byte[] json = new byte[_expectedBytes];
            inflater.ReadExactly(json);
            if (inflater.ReadByte() != -1)
                throw InvalidParts();

            return JsonSerializer.Deserialize<TResponse>(json, TrackerJson.Options) ?? throw InvalidParts();
        }
        catch (Exception error) when (error is InvalidDataException or IOException or JsonException)
        {
            throw InvalidParts();
        }
    }

    /// <summary>
    /// Creates the terminal error for an incomplete, malformed, or oversized lookup transfer.
    /// </summary>
    /// <returns>A protocol error that requires explicit retry.</returns>
    private static TrackerProtocolException InvalidParts()
        => new(TrackerErrorCodes.InvalidQuery, "The game sent invalid lookup response parts.");
}
