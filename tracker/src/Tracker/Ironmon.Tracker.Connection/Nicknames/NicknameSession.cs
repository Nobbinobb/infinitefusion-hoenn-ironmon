using System.Net.Sockets;
using System.Text;
using System.Text.Json;

namespace Ironmon.Tracker.Connection.Nicknames;

/// <summary>
/// Owns the sole reader and serialized writes for one authenticated provider socket.
/// </summary>
/// <remarks>
/// Initializes an exchange before the handshake acknowledgement has finished writing.
/// </remarks>
/// <param name="stream">The listener-owned connection to this app.</param>
internal sealed class NicknameSession(NetworkStream stream)
{
    private const int _maxBytes = 8192;
    private const int _maxOutstanding = 8;
    private static readonly TimeSpan _writeTimeout = TimeSpan.FromSeconds(1);
    private static readonly JsonDocumentOptions _json = new() { AllowDuplicateProperties = false, MaxDepth = 4 };
    private readonly TaskCompletionSource<bool> _ready = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly SemaphoreSlim _writer = new(1, 1);
    private readonly Lock _gate = new();
    private readonly Dictionary<string, int[]> _unsettled = new(StringComparer.Ordinal);
    private Pending? _pending;
    private bool _closed;

    /// <summary>
    /// Reads bounded JSON lines, preserving fragmented messages and ignoring stale replies.
    /// </summary>
    /// <param name="cancellationToken">Stops the reader on shutdown or a change of endpoint.</param>
    /// <returns>Completion when the app disconnects or violates the protocol.</returns>
    internal async Task RunAsync(CancellationToken cancellationToken)
    {
        _ready.TrySetResult(true);
        byte[] buffer = new byte[_maxBytes + 1];
        int used = 0;
        while (used < buffer.Length)
        {
            int read = await stream.ReadAsync(buffer.AsMemory(used), cancellationToken).ConfigureAwait(false);
            if (read == 0)
                return;

            int end = used + read;
            int start = 0;
            int newline;
            while ((newline = Array.IndexOf(buffer, (byte)'\n', start, end - start)) >= 0)
            {
                if (!Receive(buffer.AsMemory(start, newline - start)))
                    return;

                start = newline + 1;
            }

            used = end - start;
            if (start > 0 && used > 0)
                buffer.AsSpan(start, used).CopyTo(buffer);
        }
    }

    /// <summary>
    /// Unblocks any attempt waiting for acknowledgement or a provider reply.
    /// </summary>
    internal void Close()
    {
        lock (_gate)
        {
            _closed = true;
            _ready.TrySetResult(false);
            _pending?.TrySetResult(new(NicknameReplyStatus.Unavailable, []));
            _unsettled.Clear();
        }
    }

    /// <summary>
    /// Sends one attempt and collects the corresponding response, without blocking the game reader.
    /// </summary>
    /// <param name="request">The attempt to send.</param>
    /// <param name="settings">Privacy, timeout and replacement settings at dispatch time.</param>
    /// <param name="cancellationToken">Cancels this attempt independently of the connection.</param>
    /// <returns>The provider reply or a recoverable failure.</returns>
    internal async Task<NicknameReply> RequestAsync(NicknameRequest request, NicknameSettings settings, CancellationToken cancellationToken)
    {
        if (!NicknameMessages.IsValid(request))
            return new(NicknameReplyStatus.Invalid, []);

        if (!await _ready.Task.WaitAsync(cancellationToken).ConfigureAwait(false))
            return new(NicknameReplyStatus.Unavailable, []);

        string message = NicknameMessages.Request(request, settings);
        if (Encoding.UTF8.GetByteCount(message) > _maxBytes)
            return new(NicknameReplyStatus.Invalid, []);

        Pending pending = new(request, settings);
        Task<bool> sending;
        lock (_gate)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (_closed || _pending is not null || _unsettled.Count >= _maxOutstanding || !_unsettled.TryAdd(request.Id, request.Targets))
                return new(NicknameReplyStatus.Unavailable, []);

            _pending = pending;
            sending = SendAsync(message, cancellationToken);
        }

        bool sent = false;
        try
        {
            sent = await sending.ConfigureAwait(false);
            if (!sent)
                return new(NicknameReplyStatus.Unavailable, []);

            TimeSpan timeout = TimeSpan.FromSeconds(Math.Clamp(settings.ResponseSeconds, 1, 600));
            NicknameReply reply = await pending.Task.WaitAsync(timeout, cancellationToken).ConfigureAwait(false);
            string? outcome = reply.Status switch
            {
                NicknameReplyStatus.Invalid => NicknameCompletion.Rejected,
                NicknameReplyStatus.Passed => NicknameCompletion.Passed,
                _ => null
            };

            if (outcome is not null)
                await CompleteAsync(new(request.Id, request.Generation, outcome, []), cancellationToken).ConfigureAwait(false);

            return reply;
        }
        catch (TimeoutException)
        {
            await CompleteAsync(new(request.Id, request.Generation, NicknameCompletion.Timeout, []), cancellationToken).ConfigureAwait(false);
            return new(NicknameReplyStatus.TimedOut, []);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            if (sent)
                await CompleteAsync(new(request.Id, request.Generation, NicknameCompletion.Cancelled, []), CancellationToken.None).ConfigureAwait(false);

            throw;
        }
        finally
        {
            lock (_gate)
            {
                _pending = null;
                if (!sent)
                    _unsettled.Remove(request.Id);
            }
        }
    }

    /// <summary>
    /// Notifies this app only about its own outstanding slots, once per slot.
    /// </summary>
    /// <param name="completion">The disposition of one or more slots.</param>
    /// <param name="cancellationToken">Cancels the result write.</param>
    /// <returns>Completion of the best-effort notification.</returns>
    internal async Task CompleteAsync(NicknameCompletion completion, CancellationToken cancellationToken)
    {
        string? message;
        lock (_gate)
        {
            if (!_unsettled.TryGetValue(completion.Id, out int[]? remaining))
                return;

            int[] slots = completion.Slots ?? remaining;
            if (slots.Length == 0 || remaining.Intersect(slots).Count() != slots.Length)
                return;

            message = NicknameMessages.Result(completion.Id, completion.Outcome, slots);
            if (message is null)
                return;

            if (remaining.Length == slots.Length)
            {
                _unsettled.Remove(completion.Id);
            }
            else
            {
                _unsettled[completion.Id] = [.. remaining.Except(slots)];
            }
        }

        await SendAsync(message, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Dispatches a single supported reply to a matching live attempt.
    /// </summary>
    /// <param name="line">One UTF-8 message without the line terminator.</param>
    /// <returns>Whether the session can continue.</returns>
    private bool Receive(ReadOnlyMemory<byte> line)
    {
        try
        {
            using JsonDocument document = JsonDocument.Parse(line, _json);
            string? id = NicknameMessages.ResponseId(document.RootElement);
            if (string.IsNullOrEmpty(id))
                return false;

            Pending? pending;
            lock (_gate)
                pending = _pending;

            if (pending is not null && pending.Request.Id == id && !pending.Task.IsCompleted)
                pending.TrySetResult(NicknameMessages.Read(document.RootElement, pending.Request.Targets, pending.Settings));

            return true;
        }
        catch (Exception exception) when (exception is JsonException or InvalidOperationException or ArgumentException)
        {
            return false;
        }
    }

    /// <summary>
    /// Serializes complete lines and closes a connection whose write may have been interrupted.
    /// </summary>
    /// <param name="message">One complete JSON object.</param>
    /// <param name="cancellationToken">Cancels the write or its queue wait.</param>
    /// <returns>Whether transmission completed.</returns>
    private async Task<bool> SendAsync(string message, CancellationToken cancellationToken)
    {
        await _writer.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            using CancellationTokenSource deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            deadline.CancelAfter(_writeTimeout);
            await stream.WriteAsync(Encoding.UTF8.GetBytes(message + '\n'), deadline.Token).ConfigureAwait(false);
            return true;
        }
        catch (Exception error) when (error is IOException or SocketException or ObjectDisposedException or OperationCanceledException)
        {
            stream.Dispose();
            cancellationToken.ThrowIfCancellationRequested();
            return false;
        }
        finally
        {
            _writer.Release();
        }
    }

    /// <summary>
    /// Pins an attempt and its replacement policy until a reply arrives.
    /// </summary>
    /// <remarks>
    /// Runs continuations outside the provider reader and lifecycle locks.
    /// </remarks>
    /// <param name="request">Current game request.</param>
    /// <param name="settings">Snapshot of its sharing and replacement options.</param>
    private sealed class Pending(NicknameRequest request, NicknameSettings settings) : TaskCompletionSource<NicknameReply>(TaskCreationOptions.RunContinuationsAsynchronously)
    {
        /// <summary>
        /// Gets the active attempt.
        /// </summary>
        public NicknameRequest Request { get; } = request;

        /// <summary>
        /// Gets the settings used for this attempt.
        /// </summary>
        public NicknameSettings Settings { get; } = settings;
    }
}
