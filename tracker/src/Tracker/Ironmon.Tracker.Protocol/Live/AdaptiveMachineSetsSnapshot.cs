namespace Ironmon.Tracker.Protocol.Live;

/// <summary>
/// Carries the current Doubles run's Adaptive Machine sets and any open game choice.
/// </summary>
public sealed class AdaptiveMachineSetsSnapshot
{
    /// <summary>
    /// Gets or initializes the ordered move identifiers for Set A through Set E.
    /// </summary>
    public required IReadOnlyList<IReadOnlyList<string>> Sets { get; init; }

    /// <summary>
    /// Gets or initializes move details for the sets and any proposed replacement.
    /// </summary>
    public required IReadOnlyDictionary<string, MoveAccessEntrySnapshot> Moves { get; init; }

    /// <summary>
    /// Gets or initializes whether this run has claimed the Petalburg Woods set.
    /// </summary>
    public bool RewardClaimed { get; init; }

    /// <summary>
    /// Gets or initializes the pending in-game selection, or null during ordinary browsing.
    /// </summary>
    public AdaptiveMachineChoiceSnapshot? Choice { get; init; }
}

/// <summary>
/// Identifies the visible cursor and optional replacement in an in-game AM menu.
/// </summary>
public sealed class AdaptiveMachineChoiceSnapshot
{
    /// <summary>
    /// Gets or initializes the unique identifier for this opening of the menu.
    /// </summary>
    public required string Id { get; init; }

    /// <summary>
    /// Gets or initializes the menu's mode.
    /// </summary>
    public required string Kind { get; init; }

    /// <summary>
    /// Gets or initializes the zero-based game cursor. An index after the last set denotes Cancel.
    /// </summary>
    public int SetIndex { get; init; }

    /// <summary>
    /// Gets or initializes the departing Pokémon's name for a pivot offer.
    /// </summary>
    public string? Donor { get; init; }

    /// <summary>
    /// Gets or initializes the ordered move identifiers in the proposed replacement.
    /// </summary>
    public IReadOnlyList<string> OfferedMoves { get; init; } = [];

    /// <summary>
    /// Gets or initializes how many proposed moves came from the departing Pokémon.
    /// </summary>
    public int? DonorMoveCount { get; init; }
}

/// <summary>
/// Requests navigation inside an open AM menu.
/// </summary>
public sealed class AdaptiveMachineSelectionRequestPayload
{
    /// <summary>
    /// Gets or initializes the originating menu identifier.
    /// </summary>
    public required string ChoiceId { get; init; }

    /// <summary>
    /// Gets or initializes the zero-based set to highlight.
    /// </summary>
    public int SetIndex { get; init; }
}

/// <summary>
/// Reports whether the game accepted a menu navigation request.
/// </summary>
public sealed class AdaptiveMachineSelectionResponsePayload
{
    /// <summary>
    /// Gets or initializes whether the addressed menu was still open and the set valid.
    /// </summary>
    public bool Accepted { get; init; }
}
