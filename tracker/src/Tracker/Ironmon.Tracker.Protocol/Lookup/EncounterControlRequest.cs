namespace Ironmon.Tracker.Protocol.Lookup;

/// <summary>
/// Requests confirmed odds for one visible page and an optional edit.
/// </summary>
public sealed record EncounterControlRequest
{
    /// <summary>
    /// Gets or initializes the active area identifier.
    /// </summary>
    public string AreaId { get; init; } = string.Empty;

    /// <summary>
    /// Gets or initializes the visible authored or ordered partner keys.
    /// </summary>
    public IReadOnlyList<string> Entries { get; init; } = [];

    /// <summary>
    /// Gets or initializes the revision expected before applying a change.
    /// </summary>
    public long Revision { get; init; }

    /// <summary>
    /// Gets or initializes the change, or null for a read.
    /// </summary>
    public EncounterAction? Action { get; init; }

    /// <summary>
    /// Gets or initializes the selected row for a ban or boost.
    /// </summary>
    public string? EntryId { get; init; }

    /// <summary>
    /// Gets or initializes the selected time or weather, including automatic selection.
    /// </summary>
    public string? Condition { get; init; }

    /// <summary>
    /// Gets or initializes the absolute attempt percentage for one partner category.
    /// </summary>
    public int? Rate { get; init; }
}
