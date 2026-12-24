namespace Ironmon.Tracker.Protocol.Lookup;

/// <summary>
/// Describes a single row's effective probability, fallback and legal changes.
/// </summary>
public sealed record EncounterRowOdds
{
    /// <summary>
    /// Gets or initializes the first slot's draw probability in percent.
    /// </summary>
    public double Draw { get; init; }

    /// <summary>
    /// Gets or initializes the probability of this slot or ordered pair per draw, in percent.
    /// </summary>
    public double Chance { get; init; }

    /// <summary>
    /// Gets or initializes the partner's percentage of its roll, or null for an authored slot.
    /// </summary>
    public double? Partner { get; init; }

    /// <summary>
    /// Gets or initializes the effective same-table percentage after an empty roll falls back to a single.
    /// </summary>
    public int Same { get; init; }

    /// <summary>
    /// Gets or initializes the effective mixed-table percentage after fallback.
    /// </summary>
    public int Mixed { get; init; }

    /// <summary>
    /// Gets or initializes whether an initial-slot ban prevents this ordered pair.
    /// </summary>
    public bool BaseBanned { get; init; }

    /// <summary>
    /// Gets or initializes whether this row is banned.
    /// </summary>
    public bool Banned { get; init; }

    /// <summary>
    /// Gets or initializes whether this row is favored.
    /// </summary>
    public bool Boosted { get; init; }

    /// <summary>
    /// Gets or initializes whether the game recognizes this exact sighting and allows edits.
    /// </summary>
    public bool CanEdit { get; init; }

    /// <summary>
    /// Gets or initializes whether a ban would remove the last first draw.
    /// </summary>
    public bool ProtectedSlot { get; init; }

    /// <summary>
    /// Gets or initializes whether the group contains an edit, including on another page.
    /// </summary>
    public bool Modified { get; init; }
}
