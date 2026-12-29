namespace Ironmon.Tracker.Protocol.Lookup;

/// <summary>
/// Identifies the current proof state for one run-specific Pokemon.
/// </summary>
public enum PokemonObtainabilityStatus
{
    /// <summary>
    /// Indicates that the finite shared proof calculation is still running.
    /// </summary>
    Calculating = 0,

    /// <summary>
    /// Indicates that at least one valid permanent acquisition path was proven.
    /// </summary>
    Obtainable = 1,

    /// <summary>
    /// Indicates that the complete calculation found no valid permanent acquisition path.
    /// </summary>
    Unobtainable = 2,

    /// <summary>
    /// Every acquisition route spends a transformation on unfusion.
    /// </summary>
    UnfusionOnly = 3,

    /// <summary>
    /// Every acquisition route requires reversing a caught fusion.
    /// </summary>
    ReversalOnly = 4,

    /// <summary>
    /// Every acquisition route requires a player fusion.
    /// </summary>
    FusionOnly = 5,

    /// <summary>
    /// All acquisition routes require a transformation, but the action can vary.
    /// </summary>
    TransformationRequired = 6
}
