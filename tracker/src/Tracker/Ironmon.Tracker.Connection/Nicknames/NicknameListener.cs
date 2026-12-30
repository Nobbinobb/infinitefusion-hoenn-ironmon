using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using Ironmon.Tracker.Protocol.Nicknames;

namespace Ironmon.Tracker.Connection.Nicknames;

/// <summary>
/// Accepts a single authenticated nickname app independently of the game connection.
/// </summary>
public sealed class NicknameListener : IAsyncDisposable
{
    private const int _maxClients = 8;
    private readonly SemaphoreSlim _lifecycle = new(1, 1);
    private readonly Lock _admission = new();
    private volatile NicknameSession? _session;
    private TcpListener? _listener;
    private CancellationTokenSource? _shutdown;
    private Task _runTask = Task.CompletedTask;
    private byte[] _key = [];
    private bool _disposed;

    /// <summary>
    /// Initializes a stopped listener without creating a socket.
    /// </summary>
    public NicknameListener()
    {
    }

    /// <summary>
    /// Signals that the listening endpoint or authenticated app has changed.
    /// </summary>
    public event Action? Changed;

    /// <summary>
    /// Gets whether the loopback endpoint is bound.
    /// </summary>
    public bool IsListening => Port is not 0;

    /// <summary>
    /// Gets the bound TCP port, or zero when stopped.
    /// </summary>
    public int Port
    {
        get => Volatile.Read(ref field);
        private set => Volatile.Write(ref field, value);
    }

    /// <summary>
    /// Gets the authenticated app's display name, or null when no app is connected.
    /// </summary>
    public string? ConnectedApp
    {
        get => Volatile.Read(ref field);
        private set => Volatile.Write(ref field, value);
    }

    /// <summary>
    /// Binds a local port or replaces the active setup after the new endpoint binds successfully.
    /// </summary>
    /// <param name="port">The requested loopback port, or zero for a free port.</param>
    /// <param name="key">The private 32-byte pairing key, copied for the listener's lifetime.</param>
    /// <returns>A task that completes after the listener starts and any superseded sessions have ended.</returns>
    /// <exception cref="SocketException">The requested port could not be bound. An existing listener remains active.</exception>
    public async Task StartAsync(int port, byte[] key)
    {
        ArgumentNullException.ThrowIfNull(key);
        ArgumentOutOfRangeException.ThrowIfNotEqual(key.Length, NicknameProtocol.KeySize, nameof(key));
        await _lifecycle.WaitAsync().ConfigureAwait(false);
        try
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            TcpListener? next = _listener;
            if (next is null || port != Port)
            {
                next = new TcpListener(IPAddress.Loopback, port) { ExclusiveAddressUse = true };
                try
                {
                    next.Start(_maxClients);
                }
                catch
                {
                    next.Dispose();
                    throw;
                }
            }
            else if (CryptographicOperations.FixedTimeEquals(_key, key))
            {
                return;
            }

            await EndSessionsAsync(next).ConfigureAwait(false);
            _listener = next;
            _key = [.. key];
            _shutdown = new CancellationTokenSource();
            Port = ((IPEndPoint)next.LocalEndpoint).Port;
            _runTask = RunAsync(next, _shutdown.Token);
        }
        finally
        {
            _lifecycle.Release();
        }

        Changed?.Invoke();
    }

    /// <summary>
    /// Sends one nickname attempt through the currently authenticated connection.
    /// </summary>
    /// <param name="request">The attempt, member data and target slots.</param>
    /// <param name="settings">The privacy and correction preferences for this attempt.</param>
    /// <param name="cancellationToken">Cancels this attempt without closing the listener.</param>
    /// <returns>The provider reply, or an unavailable decision if no session exists.</returns>
    public Task<NicknameReply> RequestAsync(NicknameRequest request, NicknameSettings settings, CancellationToken cancellationToken)
        => _session?.RequestAsync(request, settings, cancellationToken) ?? Task.FromResult(new NicknameReply(NicknameReplyStatus.Unavailable, []));

    /// <summary>
    /// Settles slots from an earlier reply without sharing any local edits.
    /// </summary>
    /// <param name="completion">The disposition of the original request.</param>
    /// <param name="cancellationToken">Cancels the result write.</param>
    /// <returns>Completion of the best-effort notification.</returns>
    public Task CompleteAsync(NicknameCompletion completion, CancellationToken cancellationToken)
        => _session?.CompleteAsync(completion, cancellationToken) ?? Task.CompletedTask;

    /// <summary>
    /// Disconnects the app and releases the loopback port.
    /// </summary>
    /// <returns>A task that completes when all pending sessions have ended.</returns>
    public Task StopAsync() => StopAsync(false);

    /// <summary>
    /// Permanently shuts down the listener.
    /// </summary>
    /// <returns>A task that completes after releasing all sockets.</returns>
    public ValueTask DisposeAsync() => new(StopAsync(true));

    /// <summary>
    /// Serializes shutdown with port and key changes.
    /// </summary>
    /// <param name="dispose">Whether subsequent starts must be rejected.</param>
    /// <returns>A task completing once the listener has stopped.</returns>
    private async Task StopAsync(bool dispose)
    {
        await _lifecycle.WaitAsync().ConfigureAwait(false);
        try
        {
            _disposed |= dispose;
            if (_listener is null)
                return;

            await EndSessionsAsync(null).ConfigureAwait(false);
            _listener = null;
            Port = 0;
        }
        finally
        {
            _lifecycle.Release();
        }

        Changed?.Invoke();
    }

    /// <summary>
    /// Cancels pending greetings and the authenticated connection before clearing the old key.
    /// </summary>
    /// <param name="next">The socket to keep for a key change, a replacement, or null on shutdown.</param>
    /// <returns>A task that completes after all old connections close.</returns>
    private async Task EndSessionsAsync(TcpListener? next)
    {
        _shutdown?.Cancel();
        await _runTask.ConfigureAwait(false);
        if (_listener is { } listener && listener != next)
            listener.Dispose();

        _shutdown?.Dispose();
        _shutdown = null;
        CryptographicOperations.ZeroMemory(_key);
        _key = [];
    }

    /// <summary>
    /// Keeps accepting bounded, independent handshakes while one verified app remains connected.
    /// </summary>
    /// <param name="listener">The bound loopback socket.</param>
    /// <param name="cancellationToken">Cancels all sessions for this setup.</param>
    /// <returns>A task that completes after cancellation and session cleanup.</returns>
    private async Task RunAsync(TcpListener listener, CancellationToken cancellationToken)
    {
        List<Task> clients = [];
        try
        {
            while (!cancellationToken.IsCancellationRequested)
            {
                if (clients is { Count: _maxClients })
                    await Task.WhenAny(clients).ConfigureAwait(false);

                clients.RemoveAll(static task => task.IsCompleted);
                try
                {
                    TcpClient client = await listener.AcceptTcpClientAsync(cancellationToken).ConfigureAwait(false);
                    clients.Add(HandleAsync(client, cancellationToken));
                }
                catch (SocketException exception) when (exception.SocketErrorCode is SocketError.ConnectionAborted or SocketError.ConnectionReset)
                {
                    continue;
                }
            }
        }
        catch (Exception exception) when (cancellationToken.IsCancellationRequested && exception is OperationCanceledException or SocketException or ObjectDisposedException)
        {
        }
        finally
        {
            await Task.WhenAll(clients).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// Accepts one greeting, then reads bounded replies until the session ends.
    /// </summary>
    /// <param name="client">The accepted loopback connection.</param>
    /// <param name="cancellationToken">Cancels the session during a setup change or shutdown.</param>
    /// <returns>A task completing when the app disconnects or its greeting fails.</returns>
    private async Task HandleAsync(TcpClient client, CancellationToken cancellationToken)
    {
        using (client)
        {
            bool admitted = false;
            NicknameSession? session = null;
            try
            {
                NetworkStream stream = client.GetStream();
                session = new(stream);
                if (!await NicknameProtocol.AcceptAsync(stream, _key, name => admitted = TryAdmit(name, session, cancellationToken), cancellationToken).ConfigureAwait(false))
                    return;

                cancellationToken.ThrowIfCancellationRequested();
                Changed?.Invoke();
                await session.RunAsync(cancellationToken).ConfigureAwait(false);
            }
            catch (Exception exception) when (exception is IOException or SocketException or OperationCanceledException or ObjectDisposedException)
            {
            }
            finally
            {
                if (admitted && session is not null)
                {
                    session.Close();
                    lock (_admission)
                    {
                        _session = null;
                        ConnectedApp = null;
                    }

                    Changed?.Invoke();
                }
            }
        }
    }

    /// <summary>
    /// Reserves the authenticated app slot before acknowledging a greeting.
    /// </summary>
    /// <param name="name">The verified app's display name.</param>
    /// <param name="session">The socket session that owns this slot.</param>
    /// <param name="cancellationToken">The lifetime of the setup used to verify this app.</param>
    /// <returns>Whether the setup is current and the slot was available.</returns>
    private bool TryAdmit(string name, NicknameSession session, CancellationToken cancellationToken)
    {
        lock (_admission)
        {
            if (cancellationToken.IsCancellationRequested || ConnectedApp is not null)
                return false;

            _session = session;
            ConnectedApp = name;
            return true;
        }
    }
}
