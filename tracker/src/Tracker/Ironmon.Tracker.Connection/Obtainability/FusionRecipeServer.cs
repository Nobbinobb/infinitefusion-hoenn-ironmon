using System.Buffers.Binary;
using System.IO.Pipes;
using System.Text;

namespace Ironmon.Tracker.Connection.Obtainability;

/// <summary>
/// Serves game-side fusion recipe requests from the running tracker or a catalogue build.
/// </summary>
public sealed class FusionRecipeServer : IDisposable, IAsyncDisposable
{
    private const string _pipePrefix = "IronmonFusionRecipes-";
    private const int _maximumRequestBytes = 21 * 1024 * 1024;
    private const int _maximumErrorBytes = 4096;
    private const int _maximumClients = 8;
    private static readonly TimeSpan _exchangeTimeout = TimeSpan.FromMinutes(2);
    private readonly PlayerFusionMappingCoordinator _fusionMappings;
    private readonly Lock _sync = new();
    private readonly CancellationTokenSource _stop = new();
    private readonly SemaphoreSlim _calculation = new(1, 1);
    private Task? _run;
    private Task? _shutdown;

    /// <summary>
    /// Creates an independent recipe service for the supplied local pipe.
    /// </summary>
    /// <param name="pipeName">Local pipe name shared with the native game.</param>
    public FusionRecipeServer(string pipeName) : this(pipeName, new PlayerFusionMappingCoordinator())
    {
    }

    /// <summary>
    /// Creates the game service using the same seed tables as live and archived tracker lookups.
    /// </summary>
    /// <param name="pipeName">Local pipe name shared with the native game.</param>
    /// <param name="fusionMappings">The tracker's existing mapping coordinator.</param>
    internal FusionRecipeServer(string pipeName, PlayerFusionMappingCoordinator fusionMappings)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(pipeName);
        PipeName = pipeName;
        _fusionMappings = fusionMappings;
    }

    /// <summary>
    /// Names the optional pipe override supplied to isolated native game sessions.
    /// </summary>
    public const string PipeEnvironmentVariable = "IRONMON_RECIPE_PIPE";

    /// <summary>
    /// Gets the local name of this recipe pipe.
    /// </summary>
    public string PipeName { get; }

    /// <summary>
    /// Derives the recipe pipe name from the running tracker's gameplay endpoint.
    /// </summary>
    /// <param name="port">Bound TCP port of the main tracker listener.</param>
    /// <returns>The local recipe pipe for this tracker instance.</returns>
    public static string PipeNameForPort(int port) => FormattableString.Invariant($"{_pipePrefix}{port}");

    /// <summary>
    /// Makes the pipe available before the game starts or issues its first recipe request.
    /// </summary>
    public void Start()
    {
        lock (_sync)
        {
            ObjectDisposedException.ThrowIf(_shutdown is not null, this);
            if (_run is not null)
                return;

            List<NamedPipeServerStream> pipes = [];
            try
            {
                for (int index = 0; index < _maximumClients; index++)
                    pipes.Add(new(PipeName, PipeDirection.InOut, _maximumClients, PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly));
            }
            catch
            {
                foreach (NamedPipeServerStream pipe in pipes)
                    pipe.Dispose();

                throw;
            }

            _run = Task.WhenAll(pipes.Select(pipe => Task.Run(() => ServeAsync(pipe, _stop.Token))));
        }
    }

    /// <summary>
    /// Closes the local endpoint and waits for any active calculation to finish.
    /// </summary>
    public void Dispose() 
        => DisposeAsync().AsTask().GetAwaiter().GetResult();

    /// <summary>
    /// Cancels outstanding pipe I/O and releases the listener.
    /// </summary>
    /// <returns>Completion after the listener and any in-flight calculation have stopped.</returns>
    public ValueTask DisposeAsync()
    {
        lock (_sync)
            return new ValueTask(_shutdown ??= StopAsync());
    }

    /// <summary>
    /// Signals the listener once and disposes its cancellation source when it exits.
    /// </summary>
    /// <returns>Completion after the server exits.</returns>
    private async Task StopAsync()
    {
        try
        {
            _stop.Cancel();
            if (_run is not null)
                await _run.ConfigureAwait(false);
        }
        finally
        {
            _stop.Dispose();
            _calculation.Dispose();
        }
    }

    /// <summary>
    /// Accepts successive local connections, allowing a reset or failed client to abandon a request.
    /// </summary>
    /// <param name="pipe">The current user's duplex byte pipe.</param>
    /// <param name="stop">Signals listener shutdown.</param>
    /// <returns>Completion when the pipe has closed.</returns>
    private async Task ServeAsync(NamedPipeServerStream pipe, CancellationToken stop)
    {
        using (pipe)
        {
            try
            {
                while (!stop.IsCancellationRequested)
                {
                    await pipe.WaitForConnectionAsync(stop).ConfigureAwait(false);
                    using CancellationTokenSource deadline = CancellationTokenSource.CreateLinkedTokenSource(stop);
                    deadline.CancelAfter(_exchangeTimeout);
                    try
                    {
                        await ExchangeAsync(pipe, deadline.Token).ConfigureAwait(false);
                    }
                    catch (IOException)
                    {
                        // The game can discard an in-flight preparation during a reset.
                    }
                    catch (OperationCanceledException) when (deadline.IsCancellationRequested)
                    {
                    }
                    finally
                    {
                        pipe.Disconnect();
                    }
                }
            }
            catch (OperationCanceledException) when (stop.IsCancellationRequested)
            {
            }
        }
    }

    /// <summary>
    /// Reads one bounded request and returns a positive map length or a negative UTF-8 diagnostic length.
    /// </summary>
    /// <param name="pipe">The connected duplex byte stream.</param>
    /// <param name="token">Cancels stalled transport operations.</param>
    /// <returns>Completion once the client has consumed the response and closed its end.</returns>
    private async Task ExchangeAsync(Stream pipe, CancellationToken token)
    {
        byte[] header = new byte[sizeof(int)];
        await pipe.ReadExactlyAsync(header, token).ConfigureAwait(false);
        int length = BinaryPrimitives.ReadInt32LittleEndian(header);
        byte[] response;
        int responseLength;
        try
        {
            if (length is <= 0 or > _maximumRequestBytes)
                throw new InvalidDataException("The fusion recipe request length is invalid.");

            byte[] request = new byte[length];
            await pipe.ReadExactlyAsync(request, token).ConfigureAwait(false);
            await _calculation.WaitAsync(token).ConfigureAwait(false);
            try
            {
                response = FusionRecipeMap.Generate(request, _fusionMappings);
            }
            finally
            {
                _calculation.Release();
            }
            responseLength = response.Length;
        }
        catch (Exception error) when (error is not OperationCanceledException and not OutOfMemoryException)
        {
            response = Encoding.UTF8.GetBytes(string.IsNullOrWhiteSpace(error.Message) ? "Fusion recipe calculation failed." : error.Message);
            if (response.Length > _maximumErrorBytes)
                response = Encoding.UTF8.GetBytes("Fusion recipe calculation failed. The diagnostic exceeded the maximum length.");

            responseLength = -response.Length;
        }
        BinaryPrimitives.WriteInt32LittleEndian(header, responseLength);
        await pipe.WriteAsync(header, token).ConfigureAwait(false);
        await pipe.WriteAsync(response, token).ConfigureAwait(false);
        await pipe.FlushAsync(token).ConfigureAwait(false);
        // DisconnectNamedPipe discards unread bytes. The game closes after reading the complete reply.
        await pipe.ReadAsync(header.AsMemory(0, 1), token).ConfigureAwait(false);
    }
}
