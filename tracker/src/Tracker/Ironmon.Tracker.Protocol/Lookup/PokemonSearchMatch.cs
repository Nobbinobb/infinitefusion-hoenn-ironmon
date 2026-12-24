namespace Ironmon.Tracker.Protocol.Lookup;

/// <summary>
/// Describes one stable Pokemon search match.
/// </summary>
public sealed class PokemonSearchMatch
{
    /// <summary>
    /// Initializes an empty Pokemon search match for protocol serialization.
    /// </summary>
    public PokemonSearchMatch()
    {
    }

    /// <summary>
    /// Gets visible type identifiers when supplied by the game.
    /// </summary>
    public IReadOnlyList<string> Types { get; init; } = [];

    /// <summary>
    /// Gets or initializes the stable species and form identifier.
    /// </summary>
    public required string SpeciesId { get; init; }

    /// <summary>
    /// Gets or initializes the localized species name.
    /// </summary>
    public required string SpeciesName { get; init; }

    /// <summary>
    /// Gets or initializes whether the match is a fusion species.
    /// </summary>
    public bool Fusion { get; init; }

    /// <summary>
    /// Gets or initializes the passive run-obtainability state when that information domain is available.
    /// </summary>
    public PokemonObtainabilityStatus? ObtainabilityStatus { get; init; }

    /// <summary>
    /// Gets whether the species must first be acquired as the companion of its reciprocal partner.
    /// </summary>
    public bool PartnerOnly { get; init; }
}
