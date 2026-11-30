namespace Ironmon.Tracker.Protocol.Lookup;

/// <summary>
/// Preserves one completed Doubles run's Adaptive Machine sets and their history.
/// </summary>
public sealed class ArchivedAdaptiveMachineSetsPayload
{
    /// <summary>
    /// Gets or initializes the exact ordered sets drawn at the start of the attempt.
    /// </summary>
    public required IReadOnlyList<IReadOnlyList<string>> StartingSets { get; init; }

    /// <summary>
    /// Gets or initializes the exact ordered sets when the run ended.
    /// </summary>
    public required IReadOnlyList<IReadOnlyList<string>> FinalSets { get; init; }

    /// <summary>
    /// Gets or initializes the replacements in the order they were applied.
    /// </summary>
    public IReadOnlyList<AdaptiveMachineReplacementPayload> Replacements { get; init; } = [];

    /// <summary>
    /// Gets or initializes the Woods reward as granted, or null if unclaimed.
    /// </summary>
    public AdaptiveMachineRewardPayload? Reward { get; init; }

    /// <summary>
    /// Gets or initializes the recorded move details needed for offline inspection.
    /// </summary>
    public required IReadOnlyDictionary<string, MoveAccessEntrySnapshot> Moves { get; init; }
}

/// <summary>
/// Describes one applied change to a recorded set.
/// </summary>
public sealed class AdaptiveMachineReplacementPayload
{
    /// <summary>
    /// Gets or initializes the zero-based set that changed.
    /// </summary>
    public int SetIndex { get; init; }

    /// <summary>
    /// Gets or initializes the name of the Pokémon that contributed moves.
    /// </summary>
    public required string Donor { get; init; }

    /// <summary>
    /// Gets or initializes the area where the pivot took place.
    /// </summary>
    public string? Area { get; init; }

    /// <summary>
    /// Gets or initializes the ordered moves immediately before this replacement.
    /// </summary>
    public required IReadOnlyList<string> PreviousMoves { get; init; }

    /// <summary>
    /// Gets or initializes the ordered moves immediately after this replacement.
    /// </summary>
    public required IReadOnlyList<string> Moves { get; init; }
}

/// <summary>
/// Records the exact Adaptive Machines awarded in Petalburg Woods.
/// </summary>
public sealed class AdaptiveMachineRewardPayload
{
    /// <summary>
    /// Gets or initializes the zero-based index of the claimed set.
    /// </summary>
    public int SetIndex { get; init; }

    /// <summary>
    /// Gets or initializes the area where the reward was claimed.
    /// </summary>
    public string? Area { get; init; }

    /// <summary>
    /// Gets or initializes the ordered moves at the moment of the claim.
    /// </summary>
    public required IReadOnlyList<string> Moves { get; init; }
}
