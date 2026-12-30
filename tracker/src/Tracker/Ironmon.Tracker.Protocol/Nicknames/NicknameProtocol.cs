using System.Buffers.Text;
using System.Globalization;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Ironmon.Tracker.Protocol.Nicknames;

/// <summary>
/// Pairs a local nickname app with the tracker using a setup code and a JSON Lines challenge.
/// </summary>
public static class NicknameProtocol
{
    private const string SetupPrefix = "IM1-";
    private const string Challenge = "challenge";
    private const string Hello = "hello";
    private const string Accepted = "accepted";
    private const string Error = "error";
    private const string InvalidKey = "invalid_key";
    private const string UnsupportedVersion = "unsupported_version";
    private const string Busy = "busy";
    private const string InvalidGreeting = "invalid_greeting";
    private static readonly UTF8Encoding _utf8 = new(false, true);
    private static readonly JsonSerializerOptions _json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        AllowDuplicateProperties = false,
        MaxDepth = 2
    };

    /// <summary>
    /// Identifies the handshake version carried by the setup code and both greetings.
    /// </summary>
    public const int Version = 1;

    /// <summary>
    /// Specifies the required setup key length in bytes.
    /// </summary>
    public const int KeySize = 32;

    /// <summary>
    /// Limits a display name to this many UTF-16 code units.
    /// </summary>
    public const int MaxAppNameLength = 64;

    /// <summary>
    /// Limits a handshake line to this many UTF-8 bytes before the newline.
    /// </summary>
    public const int MaxLineBytes = 1024;

    /// <summary>
    /// Limits the entire exchange after connecting to five seconds.
    /// </summary>
    public static readonly TimeSpan HandshakeTimeout = TimeSpan.FromSeconds(5);

    /// <summary>
    /// Encodes the local endpoint and key for transfer to the app.
    /// </summary>
    /// <param name="port">The bound TCP port, from 1 to 65535.</param>
    /// <param name="key">The private 32-byte pairing key.</param>
    /// <returns>The private, versioned setup code.</returns>
    public static string CreateSetupCode(int port, byte[] key)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(port);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(port, IPEndPoint.MaxPort);
        ValidateKey(key);
        return string.Create(CultureInfo.InvariantCulture, $"{SetupPrefix}{port}-{Base64Url.EncodeToString(key)}");
    }

    /// <summary>
    /// Checks the complete setup code before exposing either credential.
    /// </summary>
    /// <param name="code">The pasted setup code.</param>
    /// <param name="port">The local TCP port, or zero on failure.</param>
    /// <param name="key">The private key, or an empty array on failure.</param>
    /// <returns>Whether the code uses the supported version and canonical format.</returns>
    public static bool TryParseSetupCode(string? code, out int port, out byte[] key)
    {
        port = 0;
        key = [];
        ReadOnlySpan<char> value = code.AsSpan().Trim();
        if (!value.StartsWith(SetupPrefix, StringComparison.Ordinal))
            return false;

        int separator = value.Length - Base64Url.GetEncodedLength(KeySize) - 1;
        if (separator <= SetupPrefix.Length || value[separator] != '-'
            || !int.TryParse(value[SetupPrefix.Length..separator], NumberStyles.None, CultureInfo.InvariantCulture, out int parsed)
            || parsed is <= 0 or > IPEndPoint.MaxPort)
        {
            return false;
        }

        byte[] decoded = new byte[KeySize];
        if (!Base64Url.TryDecodeFromChars(value[(separator + 1)..], decoded, out int count) || count != KeySize || !value.SequenceEqual(CreateSetupCode(parsed, decoded)))
            return false;

        port = parsed;
        key = decoded;
        return true;
    }

    /// <summary>
    /// Authenticates an app on an already connected loopback stream, leaving it open for the caller.
    /// </summary>
    /// <param name="stream">The connected, bidirectional stream.</param>
    /// <param name="key">The private key parsed from the setup code.</param>
    /// <param name="appName">The app's display name.</param>
    /// <param name="cancellationToken">Cancels the handshake.</param>
    /// <returns>A task producing the tracker's decision or a protocol mismatch.</returns>
    /// <exception cref="TimeoutException">The peer did not complete the handshake in time.</exception>
    public static async Task<NicknameHandshakeResult> AuthenticateAsync(Stream stream, byte[] key, string appName, CancellationToken cancellationToken = default)
    {
        ValidateKey(key);
        if (!IsValidAppName(appName))
            return NicknameHandshakeResult.InvalidGreeting;

        using CancellationTokenSource deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        deadline.CancelAfter(HandshakeTimeout);
        try
        {
            Frame? first = await ReadAsync(stream, preserveNextFrame: false, deadline.Token).ConfigureAwait(false);
            if (first is not { Type: Challenge, Version: int version })
                return ReadError(first);

            if (version != Version)
                return NicknameHandshakeResult.UnsupportedVersion;

            if (first is not { Challenge: { Length: KeySize } nonce, Proof: null, Name: null, Error: null })
                return NicknameHandshakeResult.InvalidGreeting;

            byte[] proof = HMACSHA256.HashData(key, nonce);
            await WriteAsync(stream, new(Hello, Version, Name: appName.Trim(), Proof: proof), deadline.Token).ConfigureAwait(false);
            Frame? result = await ReadAsync(stream, preserveNextFrame: true, deadline.Token).ConfigureAwait(false);
            return result == new Frame(Accepted) ? NicknameHandshakeResult.Accepted : ReadError(result);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw new TimeoutException("The tracker did not complete the nickname handshake in time.");
        }
    }

    /// <summary>
    /// Challenges an incoming app, verifies its proof and reports the admission decision.
    /// </summary>
    /// <param name="stream">The connected, bidirectional stream.</param>
    /// <param name="key">The tracker's private pairing key.</param>
    /// <param name="tryConnect">Reserves the verified display name before acknowledgement. The caller releases this reservation even if the acknowledgement fails.</param>
    /// <param name="cancellationToken">Cancels the handshake when the listener stops.</param>
    /// <returns>A task completing with true only after a successful acknowledgement.</returns>
    public static async Task<bool> AcceptAsync(Stream stream, byte[] key, Func<string, bool> tryConnect, CancellationToken cancellationToken)
    {
        ValidateKey(key);
        using CancellationTokenSource deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        deadline.CancelAfter(HandshakeTimeout);
        byte[] nonce = RandomNumberGenerator.GetBytes(KeySize);
        await WriteAsync(stream, new(Challenge, Version, nonce), deadline.Token).ConfigureAwait(false);
        Frame? greeting = await ReadAsync(stream, preserveNextFrame: false, deadline.Token).ConfigureAwait(false);
        string? error = greeting switch
        {
            { Type: Hello, Version: not null and not Version } => UnsupportedVersion,
            { Type: Hello, Version: Version, Name: string name, Proof: { Length: KeySize } proof, Challenge: null, Error: null }
                when IsValidAppName(name) => VerifyProvider(name, proof, key, nonce, tryConnect),
            _ => InvalidGreeting
        };

        Frame reply = error is null ? new(Accepted) : new(Error, Error: error);
        await WriteAsync(stream, reply, deadline.Token).ConfigureAwait(false);
        return error is null;
    }

    /// <summary>
    /// Rejects empty or oversized display names, control characters and accidentally pasted setup codes.
    /// </summary>
    /// <param name="name">The supplied app name.</param>
    /// <returns>Whether the name is suitable for display.</returns>
    public static bool IsValidAppName(string? name)
    {
        if (string.IsNullOrWhiteSpace(name) || name.Trim().Length > MaxAppNameLength || name.Any(char.IsControl))
            return false;

        if (!TryParseSetupCode(name, out _, out byte[] key))
            return true;

        CryptographicOperations.ZeroMemory(key);
        return false;
    }

    /// <summary>
    /// Verifies the proof before attempting to reserve the provider slot.
    /// </summary>
    /// <param name="name">The validated display name.</param>
    /// <param name="proof">The proof from the greeting.</param>
    /// <param name="key">The tracker's private pairing key.</param>
    /// <param name="nonce">The challenge issued for this connection.</param>
    /// <param name="tryConnect">Reserves the slot for the authenticated provider.</param>
    /// <returns>The refusal code, or null when the provider was admitted.</returns>
    private static string? VerifyProvider(string name, byte[] proof, byte[] key, byte[] nonce, Func<string, bool> tryConnect)
    {
        if (!CryptographicOperations.FixedTimeEquals(proof, HMACSHA256.HashData(key, nonce)))
            return InvalidKey;

        return tryConnect(name.Trim()) ? null : Busy;
    }

    /// <summary>
    /// Maps the peer's refusal to a client decision.
    /// </summary>
    /// <param name="frame">The received JSON object, or null for a malformed line.</param>
    /// <returns>The refusal reason, defaulting to an invalid greeting.</returns>
    private static NicknameHandshakeResult ReadError(Frame? frame)
    {
        return frame switch
        {
            { Type: Error, Error: InvalidKey } => NicknameHandshakeResult.InvalidKey,
            { Type: Error, Error: UnsupportedVersion } => NicknameHandshakeResult.UnsupportedVersion,
            { Type: Error, Error: Busy } => NicknameHandshakeResult.Busy,
            _ => NicknameHandshakeResult.InvalidGreeting
        };
    }

    /// <summary>
    /// Enforces the fixed key size shared by the app and listener.
    /// </summary>
    /// <param name="key">The private setup key.</param>
    private static void ValidateKey(byte[] key)
    {
        ArgumentNullException.ThrowIfNull(key);
        ArgumentOutOfRangeException.ThrowIfNotEqual(key.Length, KeySize, nameof(key));
    }

    /// <summary>
    /// Reads a bounded UTF-8 handshake message, leaving any request after the decision on the stream.
    /// </summary>
    /// <param name="stream">The connected stream.</param>
    /// <param name="preserveNextFrame">Whether the peer may send another frame immediately after this one.</param>
    /// <param name="cancellationToken">Cancels stalled reads.</param>
    /// <returns>A task producing the parsed message or null for malformed input.</returns>
    private static async Task<Frame?> ReadAsync(Stream stream, bool preserveNextFrame, CancellationToken cancellationToken)
    {
        byte[] buffer = new byte[MaxLineBytes + 1];
        int used = 0;
        while (used < buffer.Length)
        {
            int count = preserveNextFrame ? 1 : buffer.Length - used;
            int read = await stream.ReadAsync(buffer.AsMemory(used, count), cancellationToken).ConfigureAwait(false);
            if (read == 0)
                throw new EndOfStreamException();

            int newline = Array.IndexOf(buffer, (byte)'\n', used, read);
            used += read;
            if (newline < 0)
                continue;

            if (newline != used - 1)
                return null;

            try
            {
                return JsonSerializer.Deserialize<Frame>(_utf8.GetString(buffer, 0, newline), _json);
            }
            catch (Exception exception) when (exception is JsonException or DecoderFallbackException)
            {
                return null;
            }
        }

        return null;
    }

    /// <summary>
    /// Writes one complete handshake line without a byte order mark.
    /// </summary>
    /// <param name="stream">The connected stream.</param>
    /// <param name="frame">The outgoing message.</param>
    /// <param name="cancellationToken">Cancels stalled writes.</param>
    /// <returns>A task that completes after sending the line.</returns>
    private static async Task WriteAsync(Stream stream, Frame frame, CancellationToken cancellationToken)
    {
        string json = JsonSerializer.Serialize(frame, _json);
        await stream.WriteAsync(_utf8.GetBytes(json + '\n'), cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Represents one connection-management message.
    /// </summary>
    /// <remarks>
    /// Initializes a message with only the fields needed for its handshake step.
    /// </remarks>
    /// <param name="Type">The message kind.</param>
    /// <param name="Version">The version for a challenge or greeting.</param>
    /// <param name="Challenge">A fresh server nonce, encoded as Base64.</param>
    /// <param name="Name">The display name supplied by the app.</param>
    /// <param name="Proof">The app's HMAC-SHA256 of the raw nonce, encoded as Base64.</param>
    /// <param name="Error">The reason for rejection.</param>
    private sealed record Frame(string Type, int? Version = null, byte[]? Challenge = null, string? Name = null, byte[]? Proof = null, string? Error = null);
}
