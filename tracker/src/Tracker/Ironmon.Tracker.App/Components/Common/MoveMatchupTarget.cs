namespace Ironmon.Tracker.App.Components.Common;

/// <summary>
/// Describes the public identity and current types of an active move matchup target.
/// </summary>
/// <remarks>
/// Creates a target from visible live battle information.
/// </remarks>
/// <param name="Position">The native battler index.</param>
/// <param name="Name">The visible name of the individual.</param>
/// <param name="SpritePath">The sprite path, when available.</param>
/// <param name="Types">The currently visible types.</param>
public sealed record MoveMatchupTarget(int Position, string Name, string? SpritePath, IReadOnlyList<string> Types)
{
    /// <summary>
    /// Gets the one-based field slot on the target's side.
    /// </summary>
    public int Slot => Position / 2 + 1;
}
