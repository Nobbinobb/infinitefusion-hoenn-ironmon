using Ironmon.SpriteLibrary;
using System.Text.Json;

namespace Ironmon.Tracker.Connection.Diagnostics;

/// <summary>
/// Retains a bounded tracker-owned history of connection and protocol activity.
/// </summary>
public sealed class TrackerDiagnosticsStore
{
    private static readonly JsonSerializerOptions AutomaticSnapshotJsonOptions = new(TrackerJson.Options) { WriteIndented = true };
    private readonly List<TrackerDiagnosticEntry> _entries = [];
    private readonly string? _automaticErrorPath;
    private readonly Lock _persistenceSync = new();
    private readonly Lock _sync = new();
    private const string _blockedEventsFile = "protocol-blacklist.json";
    private const string _heartbeatAlias = "heartbeat";
    private readonly HashSet<string> _blocked = new(StringComparer.OrdinalIgnoreCase);
    private readonly string? _blockedEventsPath;
    private string? _lastProtocolError;

    /// <summary>
    /// Initializes an empty diagnostic history.
    /// </summary>
    public TrackerDiagnosticsStore()
    {
    }

    /// <summary>
    /// Initializes an empty diagnostic history with automatic error persistence.
    /// </summary>
    /// <param name="options">The tracker-owned persistence options.</param>
    /// <exception cref="ArgumentNullException">Thrown when options is null.</exception>
    public TrackerDiagnosticsStore(TrackerKnowledgeOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        _automaticErrorPath = Path.Combine(options.RootDirectory, TrackerStorageNames.DiagnosticsDirectory, TrackerStorageNames.LatestProtocolErrorFile);
        _blockedEventsPath = Path.Combine(options.RootDirectory, TrackerStorageNames.DiagnosticsDirectory, _blockedEventsFile);
        try
        {
            if (File.Exists(_blockedEventsPath))
            {
                string[] names = JsonSerializer.Deserialize<string[]>(File.ReadAllText(_blockedEventsPath)) ?? [];
                _blocked.UnionWith(names.Where(IsValidEventName));
            }
        }
        catch (Exception exception) when (exception is JsonException or IOException or UnauthorizedAccessException)
        {
            BlacklistPersistenceFailed = true;
        }
    }

    /// <summary>
    /// Gets whether the event filter failed to load or save.
    /// </summary>
    public bool BlacklistPersistenceFailed { get; private set; }

    /// <summary>
    /// Gets a sorted snapshot of names excluded from future history.
    /// </summary>
    public IReadOnlyList<string> BlockedEvents
    {
        get
        {
            lock (_sync)
                return [.. _blocked.Order(StringComparer.OrdinalIgnoreCase)];
        }
    }

    /// <summary>
    /// Occurs after diagnostic history or the last protocol error changes.
    /// </summary>
    public event EventHandler? Changed;

    /// <summary>
    /// Gets the retained entries in observation order.
    /// </summary>
    public IReadOnlyList<TrackerDiagnosticEntry> Entries
    {
        get
        {
            lock (_sync)
                return [.. _entries];
        }
    }

    /// <summary>
    /// Gets the most recent protocol or connection error.
    /// </summary>
    public string? LastProtocolError
    {
        get
        {
            lock (_sync)
                return _lastProtocolError;
        }
    }

    /// <summary>
    /// Gets the automatic diagnostic snapshot path, or null when persistence is disabled.
    /// </summary>
    public string? AutomaticErrorPath => _automaticErrorPath;

    /// <summary>
    /// Checks the protocol ID syntax used by the local filter.
    /// </summary>
    /// <param name="name">The event, command, response or lifecycle ID to check.</param>
    /// <returns>Whether the ID can be added.</returns>
    public static bool IsValidEventName(string? name)
        => name is { Length: > 0 and <= 96 } && name.All(character => char.IsAsciiLetterOrDigit(character) || character is '_' or '.' or '-' or ':');

    /// <summary>
    /// Updates the filter without changing retained entries. An unavailable file leaves the choice active for the session.
    /// </summary>
    /// <param name="name">The ID to change.</param>
    /// <param name="blocked">Whether future events with this ID should be omitted.</param>
    /// <returns>Whether the filter changed.</returns>
    public bool SetBlocked(string name, bool blocked)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        name = name.Trim();
        if (!IsValidEventName(name))
            throw new ArgumentException("Enter a valid event ID.", nameof(name));

        if (name.Equals(_heartbeatAlias, StringComparison.OrdinalIgnoreCase) || name.Equals(RunManagementProtocol.HeartbeatEvent, StringComparison.OrdinalIgnoreCase))
            name = RunManagementProtocol.HeartbeatEvent;

        lock (_persistenceSync)
        {
            lock (_sync)
            {
                if (!(blocked ? _blocked.Add(name) : _blocked.Remove(name)))
                    return false;
            }

            if (_blockedEventsPath is not null)
            {
                try
                {
                    TrackerAtomicFileWriter.WriteAllText(_blockedEventsPath, JsonSerializer.Serialize(BlockedEvents));
                    BlacklistPersistenceFailed = false;
                }
                catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
                {
                    BlacklistPersistenceFailed = true;
                }
            }
        }

        Changed?.Invoke(this, EventArgs.Empty);
        return true;
    }

    /// <summary>
    /// Records one incoming validated protocol message.
    /// </summary>
    /// <param name="message">The received protocol message.</param>
    public void RecordIncoming(TrackerMessage message)
    {
        ArgumentNullException.ThrowIfNull(message);
        if (IsBlocked(GetMessageName(message)))
            return;

        if (message.Event is TrackerEvents.NicknameRequested or TrackerEvents.NicknameCompleted
            or GameplayCollectionProtocol.AchievementOverlayStart or GameplayCollectionProtocol.AchievementOverlayFrame or GameplayCollectionProtocol.AchievementOverlayStop)
            return;

        if (message.Event is GameplayCollectionProtocol.Batch or GameplayCollectionProtocol.CompressedBatch or GameplayCollectionProtocol.Chunk)
        {
            const string CollectionSummary = "Gameplay collection transfer; payload omitted from diagnostics.";
            Add(TrackerDiagnosticDirection.Incoming, GetMessageName(message), CollectionSummary);
            return;
        }

        Add(TrackerDiagnosticDirection.Incoming, GetMessageName(message), TrackerMessageCodec.Serialize(message));
    }

    /// <summary>
    /// Records one outgoing validated protocol message while omitting image-bearing achievement payloads.
    /// </summary>
    /// <param name="message">The sent protocol message.</param>
    public void RecordOutgoing(TrackerMessage message)
    {
        ArgumentNullException.ThrowIfNull(message);
        if (IsBlocked(GetMessageName(message)))
            return;

        if (message.Event is GameplayCollectionProtocol.AchievementOverlayReady or TrackerEvents.NicknameResult)
            return;

        if (message.Event == GameplayCollectionProtocol.AchievementNotifications)
        {
            const string ArtworkSummary = "Achievement artwork transfer; payload omitted from diagnostics.";
            Add(TrackerDiagnosticDirection.Outgoing, GetMessageName(message), ArtworkSummary);
            return;
        }

        Add(TrackerDiagnosticDirection.Outgoing, GetMessageName(message), TrackerMessageCodec.Serialize(message));
    }

    /// <summary>
    /// Records one connection lifecycle transition.
    /// </summary>
    /// <param name="name">The concise transition name.</param>
    /// <param name="detail">The transition detail.</param>
    public void RecordLifecycle(string name, string detail)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentNullException.ThrowIfNull(detail);
        Add(TrackerDiagnosticDirection.Lifecycle, name, detail);
    }

    /// <summary>
    /// Records the most recent non-fatal protocol or connection error.
    /// </summary>
    /// <param name="exception">The observed exception.</param>
    public void RecordError(Exception exception)
    {
        ArgumentNullException.ThrowIfNull(exception);
        string detail = $"{exception.GetType().Name}: {exception.Message}";
        lock (_sync)
            _lastProtocolError = detail;

        Add(TrackerDiagnosticDirection.Lifecycle, TrackerDiagnosticConstants.Error, detail);
        PersistError(exception);
    }

    /// <summary>
    /// Clears retained entries and the last error.
    /// </summary>
    public void Clear()
    {
        lock (_sync)
        {
            _entries.Clear();
            _lastProtocolError = null;
        }

        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>
    /// Tests whether a protocol entry should bypass serialization and retention.
    /// </summary>
    /// <param name="name">The entry ID.</param>
    /// <returns>Whether to skip this event.</returns>
    private bool IsBlocked(string name)
    {
        lock (_sync)
            return _blocked.Contains(name);
    }

    /// <summary>
    /// Adds one bounded history entry.
    /// </summary>
    /// <param name="direction">The entry source and direction.</param>
    /// <param name="name">The concise entry name.</param>
    /// <param name="rawValue">The raw entry value.</param>
    private void Add(TrackerDiagnosticDirection direction, string name, string rawValue)
    {
        TrackerDiagnosticEntry entry = new(DateTimeOffset.UtcNow, direction, name, rawValue);
        lock (_sync)
        {
            if (_blocked.Contains(name))
                return;

            if (_entries.Count >= TrackerDiagnosticConstants.EntryLimit)
                _entries.RemoveAt(0);

            _entries.Add(entry);
        }

        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>
    /// Atomically persists the latest error and retained protocol history without masking the original failure.
    /// </summary>
    /// <param name="exception">The observed exception.</param>
    private void PersistError(Exception exception)
    {
        if (_automaticErrorPath is null)
            return;

        IReadOnlyList<TrackerDiagnosticEntry> entries;
        lock (_sync)
            entries = [.. _entries];

        TrackerAutomaticDiagnosticSnapshot snapshot = new(DateTimeOffset.UtcNow, exception.ToString(), entries);
        lock (_persistenceSync)
        {
            try
            {
                TrackerAtomicFileWriter.WriteAllText(_automaticErrorPath, JsonSerializer.Serialize(snapshot, AutomaticSnapshotJsonOptions));
            }
            catch (Exception)
            {
                // Diagnostic persistence must never replace the protocol failure it is trying to preserve.
            }
        }
    }

    /// <summary>
    /// Gets the stable display name for one protocol message.
    /// </summary>
    /// <param name="message">The protocol message.</param>
    /// <returns>The event, command, or response name.</returns>
    private static string GetMessageName(TrackerMessage message)
    {
        return message.Type switch
        {
            TrackerMessageType.Event => message.Event ?? TrackerDiagnosticConstants.EventFallback,
            TrackerMessageType.Request => message.Command ?? TrackerDiagnosticConstants.RequestFallback,
            TrackerMessageType.Response => message.Success == true ? TrackerDiagnosticConstants.Response : TrackerDiagnosticConstants.ErrorResponse,
            _ => TrackerDiagnosticConstants.MessageFallback
        };
    }
}
