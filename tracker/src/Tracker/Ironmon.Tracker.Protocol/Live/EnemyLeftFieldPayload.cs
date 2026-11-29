namespace Ironmon.Tracker.Protocol.Live;

/// <summary>
/// Identifies the opponent whose battlefield position has become vacant.
/// </summary>
public sealed class EnemyLeftFieldPayload
{
    /// <summary>
    /// Gets the native battler index of the vacated field position.
    /// </summary>
    public required int Position { get; init; }

    /// <summary>
    /// Gets the individual identity that previously occupied the position.
    /// </summary>
    public required string EnemyId { get; init; }
}
