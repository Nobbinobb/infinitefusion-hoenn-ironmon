namespace Ironmon.Tracker.Protocol.Live;

/// <summary>
/// Describes all retained Experimental Doubles members and the current command window.
/// </summary>
public sealed class PlayerRosterSnapshot
{
    /// <summary>
    /// Gets whether an individual debug swap currently overrides the assigned partner.
    /// </summary>
    public bool DebugOverride { get; init; }

    /// <summary>
    /// Gets the saved revision of catch-confirmed partnerships, or null before the first confirmed pair.
    /// </summary>
    public string? CatchPartnerRevision { get; init; }

    /// <summary>
    /// Gets both owned members in current party order, including benched members.
    /// </summary>
    public IReadOnlyList<PlayerPokemonSnapshot> Members { get; init; } = [];

    /// <summary>
    /// Gets the member whose action the game is currently accepting.
    /// </summary>
    public string? ActorId { get; init; }

    /// <summary>
    /// Gets the game-issued identity of the open battle action menu.
    /// </summary>
    public string? CommandId { get; init; }
}
