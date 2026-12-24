using Microsoft.AspNetCore.Components;

namespace Ironmon.Tracker.App.Components.Common.Moves;

/// <summary>
/// Presents the four colored segments of a move disc using the recorded set's types.
/// </summary>
public partial class AdaptiveMachineDisc
{
    /// <summary>
    /// Gets or sets the ordered move identifiers of the set.
    /// </summary>
    [Parameter, EditorRequired]
    public required IReadOnlyList<string> Moves { get; set; }

    /// <summary>
    /// Gets or sets the move types supplied by the game for this snapshot.
    /// </summary>
    [Parameter, EditorRequired]
    public required IReadOnlyDictionary<string, MoveAccessEntrySnapshot> Catalog { get; set; }
}
