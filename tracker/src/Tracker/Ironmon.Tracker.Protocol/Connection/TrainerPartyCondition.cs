namespace Ironmon.Tracker.Protocol.Connection;

/// <summary>
/// Distinguishes visible party ball states without disclosing a trainer's Pokémon or HP totals.
/// </summary>
public enum TrainerPartyCondition
{
    /// <summary>
    /// Full health with no status condition.
    /// </summary>
    Healthy = 0,

    /// <summary>
    /// Missing HP or affected by a status condition.
    /// </summary>
    Damaged = 1,

    /// <summary>
    /// Fainted, regardless of earlier damage or status.
    /// </summary>
    Defeated = 2
}
