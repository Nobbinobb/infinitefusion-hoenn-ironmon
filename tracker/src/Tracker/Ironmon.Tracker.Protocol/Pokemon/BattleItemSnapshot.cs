namespace Ironmon.Tracker.Protocol.Pokemon;

/// <summary>
/// Describes one stack of battle-usable items in the player's bag.
/// </summary>
public sealed class BattleItemSnapshot
{
    /// <summary>
    /// Initializes an empty battle-item snapshot for protocol serialization.
    /// </summary>
    public BattleItemSnapshot()
    {
    }

    /// <summary>
    /// Gets or initializes the stable game item identifier.
    /// </summary>
    public required string Id { get; init; }

    /// <summary>
    /// Gets or initializes the localized item name.
    /// </summary>
    public required string Name { get; init; }

    /// <summary>
    /// Gets or initializes the localized item description.
    /// </summary>
    public required string Description { get; init; }

    /// <summary>
    /// Gets or initializes the number currently carried.
    /// </summary>
    public int Quantity { get; init; }

    /// <summary>
    /// Gets or initializes the display category.
    /// </summary>
    public BattleItemCategory Category { get; init; }

    /// <summary>
    /// Gets or initializes whether using the item requires choosing a move.
    /// </summary>
    public bool RequiresMove { get; init; }

    /// <summary>
    /// Gets whether the game requires the identity of a visible opponent for this item.
    /// </summary>
    public bool RequiresOpponent { get; init; }

    /// <summary>
    /// Gets whether this stack is a Ball that consumes the team's turn.
    /// </summary>
    public bool PokeBall { get; init; }

    /// <summary>
    /// Gets the game’s estimated HP gain for this recipient, capped at missing HP.
    /// </summary>
    public int RecoveryHp { get; init; }

    /// <summary>
    /// Gets the game reason code for an ineffective item or null if none was supplied.
    /// </summary>
    public string? Unavailable { get; init; }

    /// <summary>
    /// Gets eligible party move slots, or null when the game did not restrict them.
    /// </summary>
    public IReadOnlyList<int>? MoveIndices { get; init; }

    /// <summary>
    /// Gets eligible visible opponent positions, or null when the game did not restrict them.
    /// </summary>
    public IReadOnlyList<int>? TargetPositions { get; init; }
}
