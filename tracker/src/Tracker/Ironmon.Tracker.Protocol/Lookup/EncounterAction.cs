namespace Ironmon.Tracker.Protocol.Lookup;

/// <summary>
/// Identifies one change requested for the active run.
/// </summary>
public enum EncounterAction
{
    /// <summary>
    /// Toggles a ban for a seen species or ordered pair.
    /// </summary>
    Ban = 0,

    /// <summary>
    /// Transfers or releases the group's favored draw.
    /// </summary>
    Boost = 1,

    /// <summary>
    /// Sets or releases the clock lock.
    /// </summary>
    Time = 2,

    /// <summary>
    /// Sets or releases the weather lock.
    /// </summary>
    Weather = 3,

    /// <summary>
    /// Sets the same-table attempt rate.
    /// </summary>
    Same = 4,

    /// <summary>
    /// Sets the mixed-table attempt rate.
    /// </summary>
    Mixed = 5,

    /// <summary>
    /// Removes changes in the displayed groups only.
    /// </summary>
    Reset = 6
}
