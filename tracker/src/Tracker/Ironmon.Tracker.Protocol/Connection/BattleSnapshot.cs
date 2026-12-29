namespace Ironmon.Tracker.Protocol.Connection;

/// <summary>
/// Describes the active battle visible to the tracker.
/// </summary>
public sealed class BattleSnapshot
{
    /// <summary>
    /// Initializes an empty battle snapshot for protocol serialization.
    /// </summary>
    public BattleSnapshot()
    {
    }

    /// <summary>
    /// Gets or initializes the stable identifier for this battle.
    /// </summary>
    public required string BattleId { get; init; }

    /// <summary>
    /// Gets or initializes the opposing battler position currently highlighted by the player.
    /// </summary>
    public int? SelectedTargetPosition { get; init; }

    /// <summary>
    /// Gets the occupied party slots of each opposing trainer in native order.
    /// Wild battles and older game builds omit this field.
    /// </summary>
    public IReadOnlyList<IReadOnlyList<TrainerPartyCondition>>? TrainerParties { get; init; }
}
