namespace Ironmon.Tracker.Protocol.Transport;

/// <summary>
/// Defines shared constants for the Ironmon tracker protocol.
/// </summary>
public static class TrackerProtocol
{
    /// <summary>
    /// Gets the IPv4 loopback host used by both protocol peers.
    /// </summary>
    public const string LoopbackHost = "127.0.0.1";

    /// <summary>
    /// Gets the current protocol schema version.
    /// </summary>
    public const int CurrentSchemaVersion = 1;

    /// <summary>
    /// Gets the loopback TCP port reserved for the tracker.
    /// </summary>
    public const int Port = 38_521;

    /// <summary>
    /// Gets the maximum accepted size of one newline-delimited JSON message.
    /// </summary>
    public const int MaximumMessageCharacters = 1_048_576;

    /// <summary>
    /// Identifies support for bounded, Base64-encoded lookup request parts.
    /// </summary>
    public const int LookupRequestEncodingVersion = 1;

    /// <summary>
    /// Identifies support for bounded, zlib-compressed lookup response parts.
    /// </summary>
    public const int LookupResponseEncodingVersion = 1;

    /// <summary>
    /// Gets the newline delimiter used between protocol messages.
    /// </summary>
    public const string MessageDelimiter = "\n";

    /// <summary>
    /// Gets the minimum accepted Pokemon search page size.
    /// </summary>
    public const int MinimumSearchPageSize = 1;

    /// <summary>
    /// Gets the default number of Pokemon search results requested per page.
    /// </summary>
    public const int DefaultSearchPageSize = 20;

    /// <summary>
    /// Gets the maximum number of Pokemon search results accepted per page.
    /// </summary>
    public const int MaximumSearchPageSize = 50;

    /// <summary>
    /// Gets the number of generated evolution candidates returned per page.
    /// </summary>
    public const int EvolutionCandidatePageSize = 12;

    /// <summary>
    /// Gets the number of generated predecessors requested for each progressive graph page.
    /// </summary>
    public const int EvolutionPredecessorPageSize = 8;

    /// <summary>
    /// Gets the number of fusion material pairs returned per page.
    /// </summary>
    public const int FusionMaterialPageSize = 10;

    /// <summary>
    /// Gets the number of wild or trainer occurrences returned per page.
    /// </summary>
    public const int OccurrencePageSize = 50;

    /// <summary>
    /// Gets the number of area entries requested from the game at once.
    /// </summary>
    public const int AreaLookupPageSize = 10;

    /// <summary>
    /// Gets the maximum number of missing recorded sprite hints carried by one archived area request.
    /// </summary>
    public const int MaximumRecordedAreaSpriteHints = 256;

    /// <summary>
    /// Gets the fixed lookup level retained for compatibility with earlier game scripts.
    /// </summary>
    public const int CompatibilityLookupLevel = 100;

    /// <summary>
    /// Gets the sequence number used by tracker-originated lifecycle events.
    /// </summary>
    public const long InitialEventSequence = 0;

    /// <summary>
    /// Gets the compact format used for request identifiers.
    /// </summary>
    public const string RequestIdFormat = "N";

    /// <summary>
    /// Gets the production handshake timeout in seconds.
    /// </summary>
    public const int HandshakeTimeoutSeconds = 5;

    /// <summary>
    /// Gets the correlated game-request timeout in seconds.
    /// </summary>
    public const int RequestTimeoutSeconds = 10;
}
