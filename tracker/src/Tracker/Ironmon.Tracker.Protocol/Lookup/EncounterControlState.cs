namespace Ironmon.Tracker.Protocol.Lookup;

/// <summary>
/// Describes confirmed live choices without revealing undiscovered species.
/// </summary>
public sealed record EncounterControlState
{
    /// <summary>
    /// Gets or initializes the game revision protecting edits.
    /// </summary>
    public long Revision { get; init; }

    /// <summary>
    /// Gets or initializes the permitted changes for the active encounter mode.
    /// </summary>
    public IReadOnlyList<EncounterAction> Permissions { get; init; } = [];

    /// <summary>
    /// Gets or initializes the locked period, or null for local time.
    /// </summary>
    public string? Time { get; init; }

    /// <summary>
    /// Gets or initializes the locked weather, or null for local weather.
    /// </summary>
    public string? Weather { get; init; }

    /// <summary>
    /// Gets whether the locked sunshine is currently suspended after daylight hours.
    /// </summary>
    public bool SunshinePaused { get; init; }

    /// <summary>
    /// Gets the zero-based slot offset matching an explicit condition change, or null when browsing.
    /// </summary>
    public int? ConditionOffset { get; init; }

    /// <summary>
    /// Gets or initializes the same-table attempt percentage.
    /// </summary>
    public int Same { get; init; }

    /// <summary>
    /// Gets or initializes the mixed-table attempt percentage.
    /// </summary>
    public int Mixed { get; init; }

    /// <summary>
    /// Gets or initializes the selected page's game-calculated odds, keyed by row.
    /// </summary>
    public IReadOnlyDictionary<string, EncounterRowOdds> Rows { get; init; } = new Dictionary<string, EncounterRowOdds>();
}
