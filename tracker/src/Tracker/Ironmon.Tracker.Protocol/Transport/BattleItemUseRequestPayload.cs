namespace Ironmon.Tracker.Protocol.Transport;

/// <summary>
/// Requests one bag item as the active Pokemon's battle action.
/// </summary>
public sealed class BattleItemUseRequestPayload
{
    /// <summary>
    /// Initializes an empty request payload for protocol serialization.
    /// </summary>
    public BattleItemUseRequestPayload()
    {
    }

    /// <summary>
    /// Gets or initializes the stable game item identifier.
    /// </summary>
    public required string ItemId { get; init; }

    /// <summary>
    /// Gets or initializes the zero-based move index for PP-restoring items.
    /// </summary>
    public int? MoveIndex { get; init; }

    /// <summary>
    /// Gets the original party move identity for rejecting a reordered PP target.
    /// </summary>
    public string? MoveId { get; init; }

    /// <summary>
    /// Gets or initializes the selected opposing battler position when relevant.
    /// </summary>
    public int? TargetPosition { get; init; }

    /// <summary>
    /// Gets the acting member identity for a Doubles battle.
    /// </summary>
    public string? ActorId { get; init; }

    /// <summary>
    /// Gets the game-issued battle command window identity.
    /// </summary>
    public string? CommandId { get; init; }

    /// <summary>
    /// Gets the chosen owned recipient for a party-targeted item.
    /// </summary>
    public string? RecipientId { get; init; }

    /// <summary>
    /// Gets the visible enemy identity for an opponent-targeted item.
    /// </summary>
    public string? EnemyId { get; init; }
}
