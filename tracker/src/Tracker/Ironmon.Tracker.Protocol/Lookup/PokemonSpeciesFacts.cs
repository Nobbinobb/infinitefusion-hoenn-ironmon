namespace Ironmon.Tracker.Protocol.Lookup;

/// <summary>
/// Describes the species attributes displayed on the shared Overview page.
/// </summary>
public sealed class PokemonSpeciesFacts
{
    /// <summary>
    /// Gets the species category in the active game language.
    /// </summary>
    public string Category { get; init; } = string.Empty;

    /// <summary>
    /// Gets the height in decimeters.
    /// </summary>
    public decimal Height { get; init; }

    /// <summary>
    /// Gets the weight in hectograms.
    /// </summary>
    public decimal Weight { get; init; }

    /// <summary>
    /// Gets the base catch rate.
    /// </summary>
    public int CatchRate { get; init; }

    /// <summary>
    /// Gets the experience growth curve.
    /// </summary>
    public string GrowthRate { get; init; } = string.Empty;

    /// <summary>
    /// Gets the species' breeding groups.
    /// </summary>
    public IReadOnlyList<string> EggGroups { get; init; } = [];
}
