namespace Ironmon.Tracker.Connection.Transport;

/// <summary>
/// Publishes thread-safe connection snapshots to tracker interface consumers.
/// </summary>
public sealed class TrackerConnectionState
{
    private readonly Lock _sync = new();
    private TrackerConnectionSnapshot _snapshot = new(TrackerConnectionStatus.Stopped, null, null, null);

    /// <summary>
    /// Initializes the shared tracker connection state.
    /// </summary>
    public TrackerConnectionState() : this(null)
    {
    }

    /// <summary>
    /// Initializes a shared connection with optional per-user save previews.
    /// </summary>
    /// <param name="options">The tracker data location, or null for memory-only previews.</param>
    public TrackerConnectionState(TrackerKnowledgeOptions? options)
    {
        SavePreviews = new SavePreviewStore(options);
    }

    /// <summary>
    /// Gets the display-only manual saves remembered across game sessions.
    /// </summary>
    public SavePreviewStore SavePreviews { get; }

    /// <summary>
    /// Occurs after the connection snapshot changes.
    /// </summary>
    public event EventHandler? Changed;

    /// <summary>
    /// Gets startup loading stages independently of recovered run and battle state.
    /// </summary>
    public TrackerStartupPreparationState StartupPreparation { get; } = new();

    /// <summary>
    /// Gets the latest immutable connection snapshot.
    /// </summary>
    public TrackerConnectionSnapshot Snapshot
    {
        get
        {
            lock (_sync)
                return _snapshot;
        }
    }

    /// <summary>
    /// Publishes a connection snapshot.
    /// </summary>
    /// <param name="status">The connection lifecycle state.</param>
    /// <param name="game">The connected game's handshake.</param>
    /// <param name="currentState">The recovered game state.</param>
    /// <param name="lastError">The most recent connection error.</param>
    internal void Publish(TrackerConnectionStatus status, GameHandshakePayload? game = null, GameCurrentStatePayload? currentState = null, string? lastError = null)
    {
        bool resetStartup;
        lock (_sync)
        {
            resetStartup = status != TrackerConnectionStatus.Connected ||
                (game is not null && _snapshot.Game is not null && !string.Equals(game.SessionId, _snapshot.Game.SessionId, StringComparison.Ordinal));
            _snapshot = new TrackerConnectionSnapshot(status, game, currentState, lastError);
        }

        if (resetStartup)
            StartupPreparation.Reset();

        Changed?.Invoke(this, EventArgs.Empty);
    }

}
