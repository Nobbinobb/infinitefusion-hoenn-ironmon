using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;

namespace Ironmon.Tracker.Protocol.Transport;

/// <summary>
/// Writes newline-delimited tracker messages to a persistent stream.
/// </summary>
public sealed class TrackerMessageWriter : IAsyncDisposable
{
    private const int _lookupRequestPartBytes = 96 * 1024;
    private const int _maximumLookupRequestBytes = 16 * 1024 * 1024;
    private const string _frameTooLarge = "The tracker message exceeds the game's size limit.";
    private static readonly JsonSerializerOptions _wireOptions = new(TrackerJson.Options)
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };
    private readonly StreamWriter _writer;

    /// <summary>
    /// Gets or sets the lookup request encoding advertised by the connected game.
    /// </summary>
    public int LookupRequestEncoding { get; set; }

    /// <summary>
    /// Initializes a message writer over a writable stream.
    /// </summary>
    /// <param name="stream">The stream to which messages are written.</param>
    /// <param name="leaveOpen">Whether disposing the writer leaves the stream open.</param>
    /// <exception cref="ArgumentNullException">Thrown when stream is null.</exception>
    /// <exception cref="ArgumentException">Thrown when the stream is not writable.</exception>
    public TrackerMessageWriter(Stream stream, bool leaveOpen = false)
    {
        ArgumentNullException.ThrowIfNull(stream);
        if (!stream.CanWrite)
            throw new ArgumentException("The tracker message stream must be writable.", nameof(stream));

        UTF8Encoding encoding = new(false, true);
        _writer = new StreamWriter(stream, encoding, leaveOpen: leaveOpen)
        {
            NewLine = TrackerProtocol.MessageDelimiter
        };
    }

    /// <summary>
    /// Writes and flushes one complete tracker message.
    /// </summary>
    /// <param name="message">The message to write.</param>
    /// <param name="cancellationToken">The token that cancels the write.</param>
    /// <returns>A task representing the asynchronous write.</returns>
    public async ValueTask WriteAsync(TrackerMessage message, CancellationToken cancellationToken = default)
    {
        string json = TrackerMessageCodec.Serialize(message);
        if (_writer.Encoding.GetByteCount(json) > TrackerProtocol.MaximumMessageCharacters)
        {
            if (message.Type != TrackerMessageType.Request
                || message.Command is not (TrackerCommands.PrepareRunLookup or TrackerCommands.DebugPokemonObtainability or TrackerCommands.PokemonObtainability))
                throw new TrackerProtocolException(TrackerErrorCodes.InvalidQuery, _frameTooLarge);

            if (LookupRequestEncoding == TrackerProtocol.LookupRequestEncodingVersion)
            {
                await WriteLookupPartsAsync(message, cancellationToken).ConfigureAwait(false);
                return;
            }

            // The wire is plain JSON over TCP. Literal Base64 plus signs keep older games within their frame limit.
            json = JsonSerializer.Serialize(message, _wireOptions);
            if (_writer.Encoding.GetByteCount(json) > TrackerProtocol.MaximumMessageCharacters)
                throw new TrackerProtocolException(TrackerErrorCodes.InvalidQuery, _frameTooLarge);
        }

        await _writer.WriteLineAsync(json.AsMemory(), cancellationToken).ConfigureAwait(false);
        await _writer.FlushAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Writes ordered parts of one large lookup payload under the original request and run identifiers.
    /// </summary>
    /// <param name="message">The validated lookup request.</param>
    /// <param name="cancellationToken">The token that stops sending additional parts.</param>
    /// <returns>A task representing the multipart write.</returns>
    private async ValueTask WriteLookupPartsAsync(TrackerMessage message, CancellationToken cancellationToken)
    {
        string payload = message.Payload.GetRawText();
        int length = _writer.Encoding.GetByteCount(payload);
        if (length == 0 || length > _maximumLookupRequestBytes)
            throw new TrackerProtocolException(TrackerErrorCodes.InvalidQuery, _frameTooLarge);

        byte[] bytes = _writer.Encoding.GetBytes(payload);
        int count = (length + _lookupRequestPartBytes - 1) / _lookupRequestPartBytes;
        for (int index = 0; index < count; index++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            int offset = index * _lookupRequestPartBytes;
            string data = Convert.ToBase64String(bytes, offset, Math.Min(length - offset, _lookupRequestPartBytes));
            var partPayload = new
            {
                LookupRequestPart = new
                {
                    Version = TrackerProtocol.LookupRequestEncodingVersion,
                    Index = index,
                    Count = count,
                    UncompressedBytes = length,
                    Data = data
                }
            };

            TrackerMessage part = TrackerMessageFactory.CreateRequest(message.RequestId!, message.Command!, partPayload, message.RunId, message.BattleId);
            string json = JsonSerializer.Serialize(part, _wireOptions);
            if (_writer.Encoding.GetByteCount(json) > TrackerProtocol.MaximumMessageCharacters)
                throw new TrackerProtocolException(TrackerErrorCodes.InvalidQuery, _frameTooLarge);

            // Once started, finish this line so navigation cancellation leaves the next request on a frame boundary.
            await _writer.WriteLineAsync(json.AsMemory(), CancellationToken.None).ConfigureAwait(false);
            await _writer.FlushAsync(CancellationToken.None).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// Releases the underlying text writer and optionally its stream.
    /// </summary>
    /// <returns>A task representing asynchronous disposal.</returns>
    public ValueTask DisposeAsync()
        => _writer.DisposeAsync();
}
