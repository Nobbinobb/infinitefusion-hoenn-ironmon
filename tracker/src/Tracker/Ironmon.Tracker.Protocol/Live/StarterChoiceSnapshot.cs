namespace Ironmon.Tracker.Protocol.Live;

/// <summary>
/// Describes one legally visible starter-selection slot.
/// </summary>
public sealed class StarterChoiceSnapshot
{
    /// <summary>
    /// Initializes an empty starter-choice snapshot for protocol serialization.
    /// </summary>
    public StarterChoiceSnapshot()
    {
    }

    /// <summary>
    /// Gets or initializes the zero-based position of the starter choice.
    /// </summary>
    public int Index { get; init; }

    /// <summary>
    /// Gets or initializes whether the player has revealed this choice in the game.
    /// </summary>
    public bool Revealed { get; init; }

    /// <summary>
    /// Gets or initializes the stable species and form identifier after revelation.
    /// </summary>
    public string? SpeciesId { get; init; }

    /// <summary>
    /// Gets or initializes the localized species name after revelation.
    /// </summary>
    public string? SpeciesName { get; init; }

    /// <summary>
    /// Gets or initializes the visible starter types after revelation.
    /// </summary>
    public IReadOnlyList<string> Types { get; init; } = [];

    /// <summary>
    /// Gets or initializes the sprite path relative to the game root after revelation.
    /// </summary>
    public string? SpritePath { get; init; }

    /// <summary>
    /// Gets or initializes the generated base-stat total after revelation.
    /// </summary>
    public int? BaseStatTotal { get; init; }

    /// <summary>
    /// Gets or initializes the combat partner shown with a revealed Experimental Doubles starter.
    /// </summary>
    public StarterPartnerSnapshot? Partner { get; init; }

    /// <summary>
    /// Gets or initializes whether the revealed starter satisfies the configured BST ceiling.
    /// </summary>
    public bool BstEligible { get; init; }

    /// <summary>
    /// Gets or initializes whether the revealed starter is covered by the Favorite Clause.
    /// </summary>
    public bool Favorite { get; init; }

    /// <summary>
    /// Gets or initializes whether the game currently accepts selection of this revealed slot.
    /// </summary>
    public bool CanSelect { get; init; }
}

/// <summary>
/// Describes the species offered alongside a revealed Experimental Doubles starter.
/// </summary>
/// <remarks>
/// Creates the preview from the species and base-stat total reported by the game's seeded partner table.
/// </remarks>
/// <param name="SpeciesId">The stable partner species and form identifier.</param>
/// <param name="SpeciesName">The localized species name.</param>
/// <param name="SpritePath">The game-relative sprite path, or null when the sprite is unavailable.</param>
/// <param name="BaseStatTotal">The partner species' generated base-stat total.</param>
public sealed record StarterPartnerSnapshot(string SpeciesId, string SpeciesName, string? SpritePath, int BaseStatTotal)
{
    /// <summary>
    /// Gets the visible partner's types for its own portrait background.
    /// </summary>
    public IReadOnlyList<string> Types { get; init; } = [];
}
